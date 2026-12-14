using System;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TimeJelly.Sim
{
    /// <summary>
    /// Isolated 50Hz deterministic causal physics engine running inside a dedicated
    /// LocalPhysicsMode.Physics3D Unity PhysicsScene.
    ///
    /// v2.0.0 Architecture:
    /// - 17 incremental physics checkpoints cached every 0.5s (steps 0, 25, ..., 400).
    /// - Strict <= 3.8ms/frame amortized budget + immediate Frame-0 first slice for 1-frame visual response
    ///   and <= 120ms p95 full recompute at locked 60 FPS.
    /// - Early-rest fast-forward skips idle tail physics after cascades settle.
    /// - Full bidirectional Time Stretch [0.25x slow-mo .. 2.0x fast-forward] via alpha^2 gravity + alpha velocity.
    /// - 2-pass Causal Loop solver supporting both self-consistent Bootstrap Loops (Bell) and
    ///   Grandfather Paradox Horizon captures (Paradox).
    /// - Physical ParadoxNode sensor detection (requires body displacement > 20mm to eliminate false triggers).
    /// - Strict PhysX state reset between runs guaranteeing bit-identical 1,000-run determinism hashes.
    /// - Zero post-boot Instantiate() / AddComponent() / Destroy() / collider-type mutation.
    /// </summary>
    public sealed class CausalPhysicsEngine : IDisposable
    {
        private const int BoxPoolCapacity = 24;
        private const int SpherePoolCapacity = 6;
        private const float SimScale = 5.0f;
        private const int EarlyRestConsecutiveSteps = 10; // 0.20s quiet -> fast-forward remaining steps

        private struct ProxySlot
        {
            public GameObject go;
            public Transform tr;
            public Rigidbody rb;
            public BoxCollider boxCollider;
            public SphereCollider sphereCollider;
            public bool isSphere;
        }

        private Scene _simScene;
        private PhysicsScene _physicsScene;
        private bool _isPreviewScene;
        private bool _initialized;

        private readonly ProxySlot[] _boxPool = new ProxySlot[BoxPoolCapacity];
        private readonly ProxySlot[] _spherePool = new ProxySlot[SpherePoolCapacity];

        // Reusable PhysicsMaterials (allocated once at Initialize)
        private PhysicsMaterial _matDomino;
        private PhysicsMaterial _matFloor;
        private PhysicsMaterial _matLowFriction;
        private PhysicsMaterial _matBouncyWedge;
        private PhysicsMaterial _matGuideMarble;

        // Per-simulation working bindings (zero GC per run)
        private readonly int[] _bodyToPoolIndex = new int[SimConstants.MaxBodies];
        private readonly bool[] _bodyUsesSphere = new bool[SimConstants.MaxBodies];
        private readonly bool[] _bodyActive = new bool[SimConstants.MaxBodies];
        private readonly Vector3[] _prevVelocities = new Vector3[SimConstants.MaxBodies];
        private readonly Vector3[] _bodyInitialPos = new Vector3[SimConstants.MaxBodies];
        private readonly Quaternion[] _bodyInitialRot = new Quaternion[SimConstants.MaxBodies];
        private readonly float[] _bodyRadiusApprox = new float[SimConstants.MaxBodies];

        // 17 incremental checkpoints every 0.5s (17 * 30 structs, zero heap alloc after init)
        private readonly BodyPhysicsState[] _checkpoints = new BodyPhysicsState[SimConstants.CheckpointCount * SimConstants.MaxBodies];
        private readonly int[] _checkpointCollisionCounts = new int[SimConstants.CheckpointCount];
        private readonly bool[] _checkpointGoalReached = new bool[SimConstants.CheckpointCount];
        private readonly float[] _checkpointGoalTime = new float[SimConstants.CheckpointCount];
        private readonly float[] _checkpointMaxDisp = new float[SimConstants.CheckpointCount];
        private readonly float[] _checkpointMaxTilt = new float[SimConstants.CheckpointCount];
        private readonly bool[] _checkpointParadoxTriggered = new bool[SimConstants.CheckpointCount];
        private readonly float[] _checkpointParadoxTime = new float[SimConstants.CheckpointCount];
        private readonly Vector3[] _checkpointParadoxPos = new Vector3[SimConstants.CheckpointCount];
        private readonly int[] _checkpointQuietSteps = new int[SimConstants.CheckpointCount];
        private readonly bool[] _checkpointSettled = new bool[SimConstants.CheckpointCount];
        private string _checkpointLevelId;
        private LevelEditState _checkpointEdit;
        private int _validCheckpoints;

        // Active simulation / amortized state
        private LevelSpec _activeLevel;
        private LevelEditState _activeEdit;
        private SimulationSnapshotBuffer _activeTarget;
        private int _currentStep;
        private int _quietSteps;
        private bool _amortizedActive;
        private double _amortizedAccumulatedMs;
        private readonly Stopwatch _stopwatch = new Stopwatch();

        // Causal Loop 2-pass state
        private bool _loopActiveThisRun;
        private bool _loopIsParadoxThisRun;
        private int _loopCaptureStep = -1;
        private int _loopEmitStep = -1;
        private bool _loopEchoSpawned;
        private bool _loopSourceCaptured;
        private Vector3 _loopPortalWorldPos;
        private Vector3 _loopGoldEmitPos;

        public bool IsInitialized => _initialized;
        public bool IsAmortizedRunning => _amortizedActive;
        public int CurrentAmortizedStep => _currentStep;
        public int LastResumeStep { get; private set; }
        public double LastTotalSimMs { get; private set; }
        public int PostLoadInstantiateCount { get; private set; }

        public void Initialize()
        {
            if (_initialized)
                return;

            if (Application.isPlaying)
            {
                _simScene = SceneManager.CreateScene(
                    "TimeJelly_IsolatedPhysics",
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                _isPreviewScene = false;
            }
            else
            {
#if UNITY_EDITOR
                _simScene = EditorSceneManager.NewPreviewScene();
                _isPreviewScene = true;
#else
                _simScene = SceneManager.CreateScene(
                    "TimeJelly_IsolatedPhysics",
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                _isPreviewScene = false;
#endif
            }

            _physicsScene = _simScene.GetPhysicsScene();

            _matDomino = CreatePhysMat("TJ_Phys_Domino", 0.42f, 0.48f, 0.18f);
            _matFloor = CreatePhysMat("TJ_Phys_Floor", 0.45f, 0.50f, 0.05f);
            _matLowFriction = CreatePhysMat("TJ_Phys_LowFriction", 0.05f, 0.05f, 0.18f);
            _matBouncyWedge = CreatePhysMat("TJ_Phys_Wedge", 0.02f, 0.02f, 0.0f);
            _matBouncyWedge.bounceCombine = PhysicsMaterialCombine.Minimum;
            _matBouncyWedge.frictionCombine = PhysicsMaterialCombine.Minimum;
            _matGuideMarble = CreatePhysMat("TJ_Phys_GuideMarble", 0.03f, 0.03f, 0.0f);
            _matGuideMarble.bounceCombine = PhysicsMaterialCombine.Minimum;
            _matGuideMarble.frictionCombine = PhysicsMaterialCombine.Minimum;

            for (int i = 0; i < BoxPoolCapacity; ++i)
                _boxPool[i] = CreateProxySlot($"TJ_SimBox_{i:D2}", false, GetBoxParkPos(i));

            for (int i = 0; i < SpherePoolCapacity; ++i)
                _spherePool[i] = CreateProxySlot($"TJ_SimSphere_{i:D2}", true, GetSphereParkPos(i));

            // Identical initial park + flush before run#0 so PhysX actor handles & broadphase start in the exact same state as run#1..N
            ParkAllPoolSlots();

            PostLoadInstantiateCount = 0;
            _initialized = true;
        }

        private static Vector3 GetBoxParkPos(int poolIdx) => new Vector3(100f + poolIdx * 5f, -50f, 0f);
        private static Vector3 GetSphereParkPos(int poolIdx) => new Vector3(-100f - poolIdx * 5f, -50f, 0f);

        private PhysicsMaterial CreatePhysMat(string matName, float dynFric, float statFric, float bounce)
        {
            return new PhysicsMaterial(matName)
            {
                dynamicFriction = dynFric,
                staticFriction = statFric,
                bounciness = bounce,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
        }

        private ProxySlot CreateProxySlot(string goName, bool isSphere, Vector3 parkPos)
        {
            var go = new GameObject(goName);
            SceneManager.MoveGameObjectToScene(go, _simScene);
            go.transform.SetPositionAndRotation(parkPos, Quaternion.identity);

            var rb = go.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.sleepThreshold = 0.002f;
            rb.solverIterations = 8;
            rb.solverVelocityIterations = 3;
            rb.maxDepenetrationVelocity = 4.0f;

            BoxCollider boxCol = null;
            SphereCollider sphCol = null;
            if (isSphere)
            {
                sphCol = go.AddComponent<SphereCollider>();
                sphCol.radius = 0.5f;
                sphCol.contactOffset = 0.002f;
                sphCol.sharedMaterial = _matFloor;
                sphCol.enabled = true;
            }
            else
            {
                boxCol = go.AddComponent<BoxCollider>();
                boxCol.size = Vector3.one;
                boxCol.contactOffset = 0.002f;
                boxCol.sharedMaterial = _matFloor;
                boxCol.enabled = true;
            }

            // Permanently active forever: never call SetActive(false/true) so PhysX actor & shape handles never permute!
            return new ProxySlot
            {
                go = go,
                tr = go.transform,
                rb = rb,
                boxCollider = boxCol,
                sphereCollider = sphCol,
                isSphere = isSphere
            };
        }

        private void ParkAllPoolSlots()
        {
            for (int i = 0; i < BoxPoolCapacity; ++i)
            {
                ProxySlot slot = _boxPool[i];
                Rigidbody rb = slot.rb;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                }
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                rb.mass = 1.0f;
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                slot.boxCollider.size = Vector3.one;
                slot.boxCollider.isTrigger = false;
                slot.boxCollider.sharedMaterial = _matFloor;
                Vector3 parkPos = GetBoxParkPos(i);
                slot.tr.SetPositionAndRotation(parkPos, Quaternion.identity);
                rb.position = parkPos;
                rb.rotation = Quaternion.identity;
            }

            for (int i = 0; i < SpherePoolCapacity; ++i)
            {
                ProxySlot slot = _spherePool[i];
                Rigidbody rb = slot.rb;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                }
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                rb.mass = 1.0f;
                rb.linearDamping = 0f;
                rb.angularDamping = 0.05f;
                slot.sphereCollider.radius = 0.5f;
                slot.sphereCollider.isTrigger = false;
                slot.sphereCollider.sharedMaterial = _matFloor;
                Vector3 parkPos = GetSphereParkPos(i);
                slot.tr.SetPositionAndRotation(parkPos, Quaternion.identity);
                rb.position = parkPos;
                rb.rotation = Quaternion.identity;
            }

            for (int i = 0; i < SimConstants.MaxBodies; ++i)
                _bodyActive[i] = false;

            Physics.SyncTransforms();
            _physicsScene.Simulate(SimConstants.FixedDt);
        }

        public void InvalidateCheckpoints()
        {
            _checkpointLevelId = null;
            _validCheckpoints = 0;
        }

        public void SimulateFullImmediate(LevelSpec level, LevelEditState edit, SimulationSnapshotBuffer target, out double elapsedMs)
        {
            if (!_initialized)
                Initialize();

            _amortizedActive = false;
            _stopwatch.Restart();

            ResolveCausalLoopPrepass(level, edit, target);

            LastResumeStep = 0;
            PrepareBodies(level, edit, target);
            RecordStepSnapshot(0);
            SaveCheckpoint(0);

            _quietSteps = 0;
            for (int step = 1; step < SimConstants.StepCount; ++step)
            {
                if (ExecuteSingleStepOrFastForward(step))
                    break;
            }

            target.simulatedSteps = SimConstants.StepCount;
            target.FinalizeEndingType();

            _stopwatch.Stop();
            elapsedMs = _stopwatch.Elapsed.TotalMilliseconds;
            LastTotalSimMs = elapsedMs;
        }

        /// <summary>
        /// Starts an incremental amortized rebuild from the latest clean checkpoint <= editStartTime,
        /// executing an immediate Frame-0 slice (<= 2.5ms) so downstream responses appear within 1 frame.
        /// </summary>
        public void BeginAmortizedRebuild(
            LevelSpec level,
            LevelEditState edit,
            SimulationSnapshotBuffer target,
            float editStartTime = 0f,
            double frameZeroBudgetMs = 2.5)
        {
            if (!_initialized)
                Initialize();

            _stopwatch.Restart();

            int cpIndex = 0;
            bool canResumeFromCheckpoint =
                !level.usesCausalLoop
                && !level.usesTimeStretch
                && editStartTime >= 0.5f
                && _checkpointLevelId == level.levelId
                && _validCheckpoints > 1
                && CanSafelyResumeAtCheckpoint(level, edit, editStartTime, out cpIndex);

            if (canResumeFromCheckpoint)
            {
                _activeLevel = level;
                _activeEdit = edit;
                _activeTarget = target;
                _loopActiveThisRun = false;
                _loopIsParadoxThisRun = false;
                bool settledUnchanged = RestoreFromCheckpoint(cpIndex, level, edit, target);
                LastResumeStep = cpIndex * SimConstants.CheckpointIntervalSteps;
                if (settledUnchanged)
                {
                    FastForwardRemainingSteps(LastResumeStep);
                    _currentStep = SimConstants.StepCount;
                    _activeTarget.FinalizeEndingType();
                    _amortizedActive = false;
                    _stopwatch.Stop();
                    _amortizedAccumulatedMs = _stopwatch.Elapsed.TotalMilliseconds;
                    LastTotalSimMs = _amortizedAccumulatedMs;
                    return;
                }
                _currentStep = LastResumeStep + 1;
            }
            else
            {
                ResolveCausalLoopPrepass(level, edit, target);
                LastResumeStep = 0;
                PrepareBodies(level, edit, target);
                RecordStepSnapshot(0);
                SaveCheckpoint(0);
                _currentStep = 1;
                _quietSteps = 0;
            }

            _amortizedActive = true;

            // Execute an immediate Frame-0 slice so visible movement starts within 1 frame
            if (frameZeroBudgetMs > 0.1)
            {
                int frameZeroSteps = 0;
                while (_currentStep < SimConstants.StepCount)
                {
                    bool fastForwarded = ExecuteSingleStepOrFastForward(_currentStep);
                    frameZeroSteps++;
                    if (fastForwarded)
                    {
                        _currentStep = SimConstants.StepCount;
                        break;
                    }
                    _currentStep++;
                    if (frameZeroSteps >= 12 && _stopwatch.Elapsed.TotalMilliseconds >= frameZeroBudgetMs)
                        break;
                }
                _activeTarget.simulatedSteps = _currentStep;
                if (_currentStep >= SimConstants.StepCount)
                {
                    _activeTarget.FinalizeEndingType();
                    _amortizedActive = false;
                }
            }

            _stopwatch.Stop();
            _amortizedAccumulatedMs = _stopwatch.Elapsed.TotalMilliseconds;
            if (!_amortizedActive)
                LastTotalSimMs = _amortizedAccumulatedMs;
        }

        /// <summary>
        /// Steps amortized simulation strictly capped at maxBudgetMs (<= 3.8ms/frame) so 60 FPS stays locked.
        /// </summary>
        public bool StepAmortized(
            double maxBudgetMs,
            int minStepsPerFrame,
            out int startStepExecuted,
            out int endStepExecuted,
            out int highestBucketCompleted,
            out double totalMsWhenDone)
        {
            totalMsWhenDone = 0;
            startStepExecuted = _currentStep;
            endStepExecuted = _currentStep;

            if (!_amortizedActive || _activeLevel == null || _activeTarget == null)
            {
                highestBucketCompleted = SimConstants.TimeBucketCount - 1;
                totalMsWhenDone = _amortizedAccumulatedMs;
                return true;
            }

            _stopwatch.Restart();
            int stepsThisFrame = 0;
            while (_currentStep < SimConstants.StepCount)
            {
                bool fastForwarded = ExecuteSingleStepOrFastForward(_currentStep);
                stepsThisFrame++;

                if (fastForwarded)
                {
                    _currentStep = SimConstants.StepCount;
                    break;
                }

                _currentStep++;
                if (stepsThisFrame >= minStepsPerFrame && _stopwatch.Elapsed.TotalMilliseconds >= maxBudgetMs)
                    break;
            }
            _stopwatch.Stop();

            _amortizedAccumulatedMs += _stopwatch.Elapsed.TotalMilliseconds;
            _activeTarget.simulatedSteps = _currentStep;
            endStepExecuted = _currentStep - 1;

            float progressTime = Mathf.Max(0, _currentStep - 1) * SimConstants.FixedDt;
            highestBucketCompleted = Mathf.Clamp(
                Mathf.FloorToInt(progressTime / SimConstants.TimeBucketDuration),
                0,
                SimConstants.TimeBucketCount - 1);

            if (_currentStep >= SimConstants.StepCount)
            {
                _activeTarget.FinalizeEndingType();
                _amortizedActive = false;
                LastTotalSimMs = _amortizedAccumulatedMs;
                totalMsWhenDone = _amortizedAccumulatedMs;
                return true;
            }

            return false;
        }

        private bool CanSafelyResumeAtCheckpoint(LevelSpec level, LevelEditState edit, float editStartTime, out int cpIndex)
        {
            cpIndex = Mathf.Clamp(Mathf.FloorToInt(editStartTime / 0.5f), 0, _validCheckpoints - 1);
            if (cpIndex <= 0)
                return false;

            int editIdx = edit.editableBodyIndex;
            if (editIdx < 0 || editIdx >= level.bodies.Length)
                return false;

            int cpStep = cpIndex * SimConstants.CheckpointIntervalSteps;
            Vector3 newPos = level.bodies[editIdx].initialLocalPos + edit.positionOffset;
            Vector3 oldPos = level.bodies[editIdx].initialLocalPos;

            int checkStepStride = 5;
            for (int s = 0; s <= cpStep; s += checkStepStride)
            {
                for (int b = 0; b < level.bodies.Length; ++b)
                {
                    if (b == editIdx || level.bodies[b].isKinematic) continue;
                    Vector3 bp = _activeTarget != null
                        ? _activeTarget.poses[s * SimConstants.MaxBodies + b].localPos
                        : Vector3.zero;
                    if (Vector3.Distance(bp, newPos) < 0.095f ||
                        Vector3.Distance(bp, oldPos) < 0.095f)
                    {
                        int safeCp = Mathf.Max(0, (s / SimConstants.CheckpointIntervalSteps) - 1);
                        cpIndex = safeCp;
                        break;
                    }
                }
                if (cpIndex <= 0)
                    return false;
            }

            if (cpIndex <= 0)
                return false;

            // Mid-collision PhysX contact warm-start caches are not externally serializable;
            // only resume mid-timeline when all active dynamic bodies are already settled/asleep
            // so amortized checkpoint resume achieves strict bit-identical hash parity.
            if (!_checkpointSettled[cpIndex])
            {
                int bodyCount = Mathf.Min(level.bodies.Length, SimConstants.MaxBodies);
                for (int b = 0; b < bodyCount; ++b)
                {
                    if (level.bodies[b].isKinematic) continue;
                    BodyPhysicsState st = _checkpoints[cpIndex * SimConstants.MaxBodies + b];
                    if (st.active && !st.isSleeping)
                    {
                        cpIndex = 0;
                        return false;
                    }
                }
            }

            return true;
        }

        private bool RestoreFromCheckpoint(int cpIndex, LevelSpec level, LevelEditState edit, SimulationSnapshotBuffer target)
        {
            int cpStep = cpIndex * SimConstants.CheckpointIntervalSteps;
            int bodyCount = Mathf.Min(level.bodies.Length, SimConstants.MaxBodies);

            target.collisionCount = _checkpointCollisionCounts[cpIndex];
            target.goalReached = _checkpointGoalReached[cpIndex];
            target.goalReachedTime = _checkpointGoalTime[cpIndex];
            target.maxGoalDisplacement = _checkpointMaxDisp[cpIndex];
            target.maxGoalTiltDeg = _checkpointMaxTilt[cpIndex];
            target.paradoxTriggered = _checkpointParadoxTriggered[cpIndex];
            target.paradoxTime = _checkpointParadoxTime[cpIndex];
            target.paradoxPos = _checkpointParadoxPos[cpIndex];
            _quietSteps = _checkpointQuietSteps[cpIndex];

            bool editChanged = !_checkpointEdit.IsApproximatelyEqual(edit);
            bool anyEditedBodyMoved = false;

            // Pass 1: Update transforms and sync into PhysX BEFORE applying velocities and Sleep/Wake state
            // (Physics.SyncTransforms after rb.Sleep() would otherwise autowake sleeping rigidbodies!)
            for (int i = 0; i < bodyCount; ++i)
            {
                BodyPhysicsState st = _checkpoints[cpIndex * SimConstants.MaxBodies + i];
                ProxySlot slot = GetBoundSlot(i);
                _bodyActive[i] = st.active;

                if (!st.active)
                {
                    if (!slot.rb.isKinematic)
                    {
                        slot.rb.linearVelocity = Vector3.zero;
                        slot.rb.angularVelocity = Vector3.zero;
                        slot.rb.Sleep();
                    }
                    slot.rb.isKinematic = true;
                    slot.rb.useGravity = false;
                    slot.rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    Vector3 parkPos = _bodyUsesSphere[i]
                        ? GetSphereParkPos(_bodyToPoolIndex[i])
                        : GetBoxParkPos(_bodyToPoolIndex[i]);
                    slot.tr.SetPositionAndRotation(parkPos, Quaternion.identity);
                    slot.rb.position = parkPos;
                    slot.rb.rotation = Quaternion.identity;
                    _prevVelocities[i] = Vector3.zero;
                    target.SetPose(cpStep, i, st.pos, st.rot);
                    continue;
                }

                Vector3 pos = st.pos;
                Quaternion rot = st.rot;
                if (editChanged && level.bodies[i].isEditable && edit.editableBodyIndex == i)
                {
                    Vector3 eulOff = edit.eulerOffset;
                    if (level.bodies[i].editMode == EditMode.TiltZ && Mathf.Abs(eulOff.z) < 3.0f)
                        eulOff.z = 0f;
                    pos = level.bodies[i].initialLocalPos + edit.positionOffset;
                    rot = Quaternion.Euler(level.bodies[i].initialLocalEuler + eulOff);
                    anyEditedBodyMoved = true;
                }

                Vector3 scaledPos = pos * SimScale;
                slot.tr.SetPositionAndRotation(scaledPos, rot);
                target.SetPose(cpStep, i, pos, rot);
            }

            Physics.SyncTransforms();

            // Pass 2: Restore exact Rigidbody poses, velocities, and sleep states without subsequent SyncTransforms wake-up
            for (int i = 0; i < bodyCount; ++i)
            {
                if (!_bodyActive[i]) continue;
                BodyPhysicsState st = _checkpoints[cpIndex * SimConstants.MaxBodies + i];
                ProxySlot slot = GetBoundSlot(i);
                BodyPoseSnapshot snap = target.poses[cpStep * SimConstants.MaxBodies + i];
                Vector3 scaledPos = snap.localPos * SimScale;
                slot.rb.position = scaledPos;
                slot.rb.rotation = snap.localRot;

                bool editedBodyMoved = editChanged && level.bodies[i].isEditable && edit.editableBodyIndex == i;

                if (!slot.rb.isKinematic)
                {
                    bool shouldWake = editedBodyMoved
                        || (!st.isSleeping && (st.linearVel.sqrMagnitude > 1e-6f || st.angularVel.sqrMagnitude > 1e-6f));
                    if (shouldWake)
                    {
                        slot.rb.linearVelocity = st.linearVel * SimScale;
                        slot.rb.angularVelocity = st.angularVel;
                        slot.rb.WakeUp();
                        _prevVelocities[i] = st.linearVel;
                    }
                    else
                    {
                        slot.rb.linearVelocity = Vector3.zero;
                        slot.rb.angularVelocity = Vector3.zero;
                        slot.rb.Sleep();
                        _prevVelocities[i] = Vector3.zero;
                    }
                }
                else
                {
                    _prevVelocities[i] = Vector3.zero;
                }
            }

            if (anyEditedBodyMoved)
                _quietSteps = 0;

            return _checkpointSettled[cpIndex] && !anyEditedBodyMoved;
        }

        private void SaveCheckpoint(int step, bool forceSettled = false)
        {
            if (step % SimConstants.CheckpointIntervalSteps != 0)
                return;

            int cpIndex = step / SimConstants.CheckpointIntervalSteps;
            if (cpIndex < 0 || cpIndex >= SimConstants.CheckpointCount)
                return;

            float invScale = 1f / SimScale;
            int bodyCount = _activeTarget.bodyCount;
            for (int i = 0; i < bodyCount; ++i)
            {
                if (!_bodyActive[i])
                {
                    _checkpoints[cpIndex * SimConstants.MaxBodies + i] = new BodyPhysicsState
                    {
                        pos = GetDormantVisualPos(i),
                        rot = _bodyInitialRot[i],
                        linearVel = Vector3.zero,
                        angularVel = Vector3.zero,
                        active = false,
                        isSleeping = true
                    };
                    continue;
                }

                ProxySlot slot = GetBoundSlot(i);
                bool sleeping = forceSettled || slot.rb.isKinematic || slot.rb.IsSleeping();
                BodyPoseSnapshot snap = _activeTarget.poses[step * SimConstants.MaxBodies + i];
                _checkpoints[cpIndex * SimConstants.MaxBodies + i] = new BodyPhysicsState
                {
                    pos = forceSettled ? snap.localPos : slot.tr.position * invScale,
                    rot = forceSettled ? snap.localRot : slot.tr.rotation,
                    linearVel = sleeping ? Vector3.zero : slot.rb.linearVelocity * invScale,
                    angularVel = sleeping ? Vector3.zero : slot.rb.angularVelocity,
                    active = true,
                    isSleeping = sleeping
                };
            }

            _checkpointCollisionCounts[cpIndex] = _activeTarget.collisionCount;
            _checkpointGoalReached[cpIndex] = _activeTarget.goalReached;
            _checkpointGoalTime[cpIndex] = _activeTarget.goalReachedTime;
            _checkpointMaxDisp[cpIndex] = _activeTarget.maxGoalDisplacement;
            _checkpointMaxTilt[cpIndex] = _activeTarget.maxGoalTiltDeg;
            _checkpointParadoxTriggered[cpIndex] = _activeTarget.paradoxTriggered;
            _checkpointParadoxTime[cpIndex] = _activeTarget.paradoxTime;
            _checkpointParadoxPos[cpIndex] = _activeTarget.paradoxPos;
            _checkpointQuietSteps[cpIndex] = forceSettled ? EarlyRestConsecutiveSteps : _quietSteps;
            _checkpointSettled[cpIndex] = forceSettled;
            _checkpointLevelId = _activeLevel.levelId;
            if (cpIndex + 1 > _validCheckpoints)
                _validCheckpoints = cpIndex + 1;
        }

        /// <summary>
        /// Pass 1 for Causal Loop levels: deterministically detects whether PrimaryMarble enters CyanExitPortal
        /// and classifies whether the capture occurred cleanly (Bootstrap Loop) or inside the Grandfather Paradox Horizon.
        /// </summary>
        private void ResolveCausalLoopPrepass(LevelSpec level, LevelEditState edit, SimulationSnapshotBuffer target)
        {
            _loopActiveThisRun = false;
            _loopIsParadoxThisRun = false;
            _loopCaptureStep = -1;
            _loopEmitStep = -1;
            _loopEchoSpawned = false;
            _loopSourceCaptured = false;

            if (!level.usesCausalLoop || level.loopSourceMarbleIndex < 0 || level.loopCyanPortalIndex < 0)
                return;

            BodySpec portalSpec = level.bodies[level.loopCyanPortalIndex];
            _loopPortalWorldPos = portalSpec.initialLocalPos +
                (edit.editableBodyIndex == level.loopCyanPortalIndex ? edit.positionOffset : Vector3.zero);
            _loopGoldEmitPos = level.bodies[level.loopEchoMarbleIndex].initialLocalPos;

            PrepareBodies(level, edit, target, forceLoopDisabled: true);
            int srcIdx = level.loopSourceMarbleIndex;
            float capRadSq = level.loopCaptureRadius * level.loopCaptureRadius;
            float invScale = 1f / SimScale;
            Vector3 extraG = Physics.gravity * (SimScale - 1f);

            for (int step = 1; step <= 130; ++step)
            {
                for (int i = 0; i < level.bodies.Length; ++i)
                {
                    if (level.bodies[i].isKinematic || i == level.loopEchoMarbleIndex) continue;
                    if (!_bodyActive[i]) continue;
                    ProxySlot slot = GetBoundSlot(i);
                    if (slot.rb.isKinematic) continue;
                    slot.rb.AddForce(extraG, ForceMode.Acceleration);
                }
                _physicsScene.Simulate(SimConstants.FixedDt);

                Vector3 mPos = GetBoundSlot(srcIdx).tr.position * invScale;
                if ((mPos - _loopPortalWorldPos).sqrMagnitude <= capRadSq)
                {
                    _loopActiveThisRun = true;
                    _loopCaptureStep = step;
                    float captureTime = step * SimConstants.FixedDt;
                    if (level.loopParadoxMaxCaptureTime > 0f && captureTime <= level.loopParadoxMaxCaptureTime)
                    {
                        _loopIsParadoxThisRun = true;
                        _loopEmitStep = -1;
                    }
                    else
                    {
                        _loopIsParadoxThisRun = false;
                        _loopEmitStep = Mathf.Clamp(Mathf.RoundToInt(level.loopEmitTime / SimConstants.FixedDt), 2, 50);
                    }
                    break;
                }
            }
        }

        private void PrepareBodies(LevelSpec level, LevelEditState edit, SimulationSnapshotBuffer target, bool forceLoopDisabled = false)
        {
            _activeLevel = level;
            _activeEdit = edit;
            _activeTarget = target;
            _loopEchoSpawned = false;
            _loopSourceCaptured = false;
            _quietSteps = 0;
            _validCheckpoints = 0;
            _checkpointLevelId = level.levelId;
            _checkpointEdit = edit;

            // Park all permanent-active slots 5m apart at y=-50m and flush 1 step so PhysX contacts/manifolds
            // reset completely while every PhysX actor & shape handle remains permanently fixed (zero handle churn!)
            ParkAllPoolSlots();

            int bodyCount = Mathf.Min(level.bodies.Length, SimConstants.MaxBodies);
            target.Reset(bodyCount);

            if (!forceLoopDisabled && _loopActiveThisRun)
            {
                target.loopClosed = true;
                target.loopCaptureTime = _loopCaptureStep * SimConstants.FixedDt;
                target.loopCapturePos = _loopPortalWorldPos;
                target.loopEmitPos = _loopGoldEmitPos;

                if (_loopIsParadoxThisRun)
                {
                    target.paradoxTriggered = true;
                    target.paradoxTime = target.loopCaptureTime;
                    target.paradoxPos = _loopPortalWorldPos;
                }
            }

            int nextBox = 0;
            int nextSphere = 0;
            float stretch = level.usesTimeStretch ? Mathf.Clamp(edit.timeStretchFactor, 0.25f, 2.0f) : 1.0f;

            // Pass 1: Bind pool slots and configure active bodies (unused & dormant slots stay parked at y=-50m)
            for (int i = 0; i < bodyCount; ++i)
            {
                BodySpec spec = level.bodies[i];
                bool useSphere = spec.shape == BodyShape.Sphere;
                _bodyUsesSphere[i] = useSphere;

                ProxySlot slot;
                if (useSphere)
                {
                    int idx = nextSphere++;
                    _bodyToPoolIndex[i] = idx;
                    slot = _spherePool[idx];
                }
                else
                {
                    int idx = nextBox++;
                    _bodyToPoolIndex[i] = idx;
                    slot = _boxPool[idx];
                }

                Vector3 pos = spec.initialLocalPos;
                Vector3 euler = spec.initialLocalEuler;
                if (spec.isEditable && edit.editableBodyIndex == i)
                {
                    if (spec.editMode == EditMode.TranslateXZ || spec.editMode == EditMode.TimeStretchX)
                        pos += edit.positionOffset;
                    if (spec.editMode == EditMode.TiltZ)
                    {
                        Vector3 eulOff = edit.eulerOffset;
                        if (Mathf.Abs(eulOff.z) < 3.0f)
                            eulOff.z = 0f;
                        euler += eulOff;
                    }
                }
                Quaternion rot = Quaternion.Euler(euler);

                _bodyInitialPos[i] = pos;
                _bodyInitialRot[i] = rot;

                bool isDormantLoopEcho = level.usesCausalLoop && i == level.loopEchoMarbleIndex;
                if (isDormantLoopEcho)
                {
                    // Keep dormant echo marble parked at y=-50m until _loopEmitStep; store approximate radius for contact lookup
                    _bodyActive[i] = false;
                    _bodyRadiusApprox[i] = Mathf.Max(0.005f, spec.size.x * 0.5f);
                    _prevVelocities[i] = Vector3.zero;
                    continue;
                }

                _bodyActive[i] = true;
                Vector3 scaledPos = pos * SimScale;
                slot.tr.SetPositionAndRotation(scaledPos, rot);
                slot.tr.localScale = Vector3.one;

                PhysicsMaterial pmat = SelectPhysicsMaterial(spec);
                if (useSphere)
                {
                    float radius = Mathf.Max(0.005f, spec.size.x * 0.5f) * SimScale;
                    slot.sphereCollider.radius = radius;
                    slot.sphereCollider.sharedMaterial = pmat;
                    slot.sphereCollider.isTrigger = spec.role == BodyRole.ParadoxNode;
                    _bodyRadiusApprox[i] = radius / SimScale;
                }
                else
                {
                    Vector3 boxSize = new Vector3(
                        Mathf.Max(0.005f, spec.size.x),
                        Mathf.Max(0.005f, spec.size.y),
                        Mathf.Max(0.005f, spec.size.z)) * SimScale;
                    slot.boxCollider.size = boxSize;
                    slot.boxCollider.sharedMaterial = pmat;
                    bool isSensor = spec.role == BodyRole.PortalGoldEntry
                                 || spec.role == BodyRole.PortalCyanEditable
                                 || spec.role == BodyRole.EditableStretchHandle
                                 || spec.role == BodyRole.ParadoxNode
                                 || spec.role == BodyRole.TwinSwitchA
                                 || spec.role == BodyRole.TwinSwitchB;
                    slot.boxCollider.isTrigger = isSensor;
                    _bodyRadiusApprox[i] = (boxSize.magnitude * 0.5f) / SimScale;
                }

                Rigidbody rb = slot.rb;
                bool kinematic = spec.isKinematic;
                rb.mass = Mathf.Max(0.01f, spec.mass);
                rb.linearDamping = spec.linearDamping;
                rb.angularDamping = spec.angularDamping;
                rb.isKinematic = kinematic;
                rb.useGravity = !kinematic;
                rb.collisionDetectionMode = kinematic
                    ? CollisionDetectionMode.Discrete
                    : CollisionDetectionMode.ContinuousSpeculative;
                if (!kinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                }
            }

            // Sync all active transforms and updated collider shapes into PhysX BEFORE assigning inertia/velocities!
            Physics.SyncTransforms();

            // Pass 2: Assign exact analytical centerOfMass + inertiaTensor + initial pose/velocity (100% deterministic from run#0!)
            for (int i = 0; i < bodyCount; ++i)
            {
                if (!_bodyActive[i])
                {
                    _prevVelocities[i] = Vector3.zero;
                    continue;
                }

                BodySpec spec = level.bodies[i];
                ProxySlot slot = GetBoundSlot(i);
                Rigidbody rb = slot.rb;
                Vector3 scaledPos = _bodyInitialPos[i] * SimScale;
                Quaternion rot = _bodyInitialRot[i];

                rb.position = scaledPos;
                rb.rotation = rot;

                if (!rb.isKinematic)
                {
                    rb.centerOfMass = Vector3.zero;
                    rb.inertiaTensorRotation = Quaternion.identity;
                    if (_bodyUsesSphere[i])
                    {
                        float r = slot.sphereCollider.radius;
                        float iSph = Mathf.Max(1e-5f, 0.4f * rb.mass * r * r);
                        rb.inertiaTensor = new Vector3(iSph, iSph, iSph);
                    }
                    else
                    {
                        Vector3 bs = slot.boxCollider.size;
                        float m12 = rb.mass / 12.0f;
                        rb.inertiaTensor = new Vector3(
                            Mathf.Max(1e-5f, m12 * (bs.y * bs.y + bs.z * bs.z)),
                            Mathf.Max(1e-5f, m12 * (bs.x * bs.x + bs.z * bs.z)),
                            Mathf.Max(1e-5f, m12 * (bs.x * bs.x + bs.y * bs.y)));
                    }

                    float bodyTimeScale = (level.usesTimeStretch && spec.affectedByTimeStretch) ? stretch : 1.0f;
                    Vector3 initV = spec.initialVelocity * bodyTimeScale;
                    Vector3 initW = spec.initialAngularVelocity * bodyTimeScale;
                    rb.Sleep();
                    rb.linearVelocity = initV * SimScale;
                    rb.angularVelocity = initW;
                    rb.WakeUp();
                    _prevVelocities[i] = initV;
                }
                else
                {
                    _prevVelocities[i] = Vector3.zero;
                }
            }

            Physics.SyncTransforms();
        }

        private PhysicsMaterial SelectPhysicsMaterial(in BodySpec spec)
        {
            if (spec.role == BodyRole.EditableWedge)
                return _matBouncyWedge;
            if (spec.role == BodyRole.Marble && spec.bounciness <= 0.02f)
                return _matGuideMarble;
            if (spec.role == BodyRole.Marble || spec.role == BodyRole.LoopEchoMarble || spec.role == BodyRole.EditableRamp || spec.dynamicFriction < 0.12f)
                return _matLowFriction;
            if (spec.role == BodyRole.StaticFloor || spec.role == BodyRole.StaticObstacle)
                return _matFloor;
            return _matDomino;
        }

        private bool ExecuteSingleStepOrFastForward(int step)
        {
            float time = step * SimConstants.FixedDt;
            int count = _activeTarget.bodyCount;

            // Causal Loop events: emit echo on Bootstrap Loop, or absorb source at portal capture
            if (_loopActiveThisRun && _activeLevel.usesCausalLoop)
            {
                if (!_loopIsParadoxThisRun && !_loopEchoSpawned && step == _loopEmitStep)
                {
                    _loopEchoSpawned = true;
                    int echoIdx = _activeLevel.loopEchoMarbleIndex;
                    BodySpec echoSpec = _activeLevel.bodies[echoIdx];
                    ProxySlot echoSlot = GetBoundSlot(echoIdx);
                    Vector3 spawnPos = _loopGoldEmitPos * SimScale;
                    float er = Mathf.Max(0.005f, echoSpec.size.x * 0.5f) * SimScale;
                    echoSlot.sphereCollider.radius = er;
                    echoSlot.sphereCollider.sharedMaterial = SelectPhysicsMaterial(echoSpec);
                    echoSlot.sphereCollider.isTrigger = false;
                    echoSlot.tr.SetPositionAndRotation(spawnPos, Quaternion.identity);
                    echoSlot.rb.mass = Mathf.Max(0.01f, echoSpec.mass);
                    echoSlot.rb.linearDamping = echoSpec.linearDamping;
                    echoSlot.rb.angularDamping = echoSpec.angularDamping;
                    echoSlot.rb.isKinematic = false;
                    echoSlot.rb.useGravity = true;
                    echoSlot.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    _bodyActive[echoIdx] = true;
                    Physics.SyncTransforms();
                    echoSlot.rb.centerOfMass = Vector3.zero;
                    echoSlot.rb.inertiaTensorRotation = Quaternion.identity;
                    float ei = Mathf.Max(1e-5f, 0.4f * echoSlot.rb.mass * er * er);
                    echoSlot.rb.inertiaTensor = new Vector3(ei, ei, ei);
                    echoSlot.rb.position = spawnPos;
                    echoSlot.rb.rotation = Quaternion.identity;
                    echoSlot.rb.Sleep();
                    echoSlot.rb.linearVelocity = _activeLevel.loopEmitVelocity * SimScale;
                    echoSlot.rb.angularVelocity = Vector3.zero;
                    echoSlot.rb.WakeUp();
                    _prevVelocities[echoIdx] = _activeLevel.loopEmitVelocity;
                    _activeTarget.TryAddCollision(time, echoIdx, _activeLevel.loopGoldPortalIndex, 0.55f, _loopGoldEmitPos);
                    Physics.SyncTransforms();
                }

                if (!_loopSourceCaptured && step == _loopCaptureStep)
                {
                    _loopSourceCaptured = true;
                    int srcIdx = _activeLevel.loopSourceMarbleIndex;
                    ProxySlot srcSlot = GetBoundSlot(srcIdx);
                    if (!srcSlot.rb.isKinematic)
                    {
                        srcSlot.rb.linearVelocity = Vector3.zero;
                        srcSlot.rb.angularVelocity = Vector3.zero;
                        srcSlot.rb.Sleep();
                    }
                    srcSlot.rb.isKinematic = true;
                    srcSlot.rb.useGravity = false;
                    srcSlot.rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    Vector3 capScaled = _loopPortalWorldPos * SimScale;
                    srcSlot.tr.position = capScaled;
                    srcSlot.rb.position = capScaled;
                    _activeTarget.TryAddCollision(time, srcIdx, _activeLevel.loopCyanPortalIndex, 0.58f, _loopPortalWorldPos);
                }
            }

            // Apply scaled gravity (+ bidirectional Time Stretch alpha^2 dilation/compression!)
            float stretch = _activeLevel.usesTimeStretch
                ? Mathf.Clamp(_activeEdit.timeStretchFactor, 0.25f, 2.0f)
                : 1.0f;
            bool inStretchWindow = _activeLevel.usesTimeStretch
                && Mathf.Abs(stretch - 1.0f) > 0.01f
                && time >= _activeLevel.stretchWindowStart
                && time <= _activeLevel.stretchWindowEnd;

            for (int i = 0; i < count; ++i)
            {
                BodySpec spec = _activeLevel.bodies[i];
                if (spec.isKinematic || !_bodyActive[i]) continue;
                ProxySlot slot = GetBoundSlot(i);
                if (slot.rb.isKinematic) continue;

                if (inStretchWindow && spec.affectedByTimeStretch)
                {
                    float totalGMult = SimScale * stretch * stretch;
                    slot.rb.AddForce(Physics.gravity * (totalGMult - 1f), ForceMode.Acceleration);
                }
                else
                {
                    slot.rb.AddForce(Physics.gravity * (SimScale - 1f), ForceMode.Acceleration);
                }
            }

            _physicsScene.Simulate(SimConstants.FixedDt);
            RecordStepSnapshot(step);
            DetectStepCollisionsGoalAndParadox(step);
            SaveCheckpoint(step);

            bool loopEventsSettled = !_loopActiveThisRun || (_loopSourceCaptured && (_loopIsParadoxThisRun || _loopEchoSpawned));
            bool canCheckRest = step >= 45 && loopEventsSettled;
            if (canCheckRest)
            {
                if (AreAllDynamicBodiesAtRest())
                {
                    _quietSteps++;
                    if (_quietSteps >= EarlyRestConsecutiveSteps)
                    {
                        FastForwardRemainingSteps(step);
                        return true;
                    }
                }
                else
                {
                    _quietSteps = 0;
                }
            }

            return false;
        }

        private bool AreAllDynamicBodiesAtRest()
        {
            int count = _activeTarget.bodyCount;
            float linThreshSq = (0.016f * SimScale) * (0.016f * SimScale);
            float angThreshSq = 0.09f * 0.09f;

            for (int i = 0; i < count; ++i)
            {
                if (_activeLevel.bodies[i].isKinematic || !_bodyActive[i]) continue;
                ProxySlot slot = GetBoundSlot(i);
                if (slot.rb.isKinematic) continue;
                if (slot.rb.linearVelocity.sqrMagnitude > linThreshSq ||
                    slot.rb.angularVelocity.sqrMagnitude > angThreshSq)
                {
                    return false;
                }
            }
            return true;
        }

        private void FastForwardRemainingSteps(int settledStep)
        {
            int count = _activeTarget.bodyCount;
            for (int s = settledStep + 1; s < SimConstants.StepCount; ++s)
            {
                int srcBase = settledStep * SimConstants.MaxBodies;
                int dstBase = s * SimConstants.MaxBodies;
                for (int i = 0; i < count; ++i)
                    _activeTarget.poses[dstBase + i] = _activeTarget.poses[srcBase + i];

                if (s % SimConstants.CheckpointIntervalSteps == 0)
                    SaveCheckpoint(s, forceSettled: true);
            }
            _activeTarget.simulatedSteps = SimConstants.StepCount;
        }

        private Vector3 GetDormantVisualPos(int bodyIndex)
        {
            if (_activeLevel != null && _activeLevel.usesCausalLoop &&
                bodyIndex == _activeLevel.loopEchoMarbleIndex && _activeLevel.loopGoldPortalIndex >= 0)
            {
                return _activeLevel.bodies[_activeLevel.loopGoldPortalIndex].initialLocalPos;
            }
            return _bodyInitialPos[bodyIndex];
        }

        private void RecordStepSnapshot(int step)
        {
            int count = _activeTarget.bodyCount;
            float invScale = 1f / SimScale;
            for (int i = 0; i < count; ++i)
            {
                if (!_bodyActive[i])
                {
                    _activeTarget.SetPose(step, i, GetDormantVisualPos(i), _bodyInitialRot[i]);
                    continue;
                }
                ProxySlot slot = GetBoundSlot(i);
                _activeTarget.SetPose(step, i, slot.tr.position * invScale, slot.tr.rotation);
            }
        }

        private void DetectStepCollisionsGoalAndParadox(int step)
        {
            float time = step * SimConstants.FixedDt;
            int count = _activeTarget.bodyCount;
            float invScale = 1f / SimScale;
            Vector3 gravityDeltaV = Physics.gravity * SimConstants.FixedDt;

            int paradoxIdx = _activeLevel.paradoxNodeIndex;
            bool checkParadoxNode = paradoxIdx >= 0 && paradoxIdx < count && !_activeTarget.paradoxTriggered;
            Vector3 paradoxPos = checkParadoxNode ? _bodyInitialPos[paradoxIdx] : Vector3.zero;
            float paradoxRadSq = _activeLevel.paradoxCaptureRadius * _activeLevel.paradoxCaptureRadius;

            for (int i = 0; i < count; ++i)
            {
                BodySpec spec = _activeLevel.bodies[i];
                if (spec.isKinematic || !_bodyActive[i])
                    continue;

                ProxySlot slot = GetBoundSlot(i);
                if (slot.rb.isKinematic)
                    continue;

                Vector3 posI = slot.tr.position * invScale;
                Vector3 currentVel = slot.rb.linearVelocity * invScale;
                Vector3 expectedFreeFallVel = _prevVelocities[i] + gravityDeltaV;
                float dv = (currentVel - expectedFreeFallVel).magnitude;
                _prevVelocities[i] = currentVel;

                if (dv > 0.24f && step >= 2)
                {
                    int partner = -1;
                    float bestDist = float.MaxValue;

                    for (int j = 0; j < count; ++j)
                    {
                        if (j == i || !_bodyActive[j]) continue;
                        BodyRole roleJ = _activeLevel.bodies[j].role;
                        if (roleJ == BodyRole.StaticFloor || roleJ == BodyRole.ParadoxNode) continue;

                        ProxySlot slotJ = GetBoundSlot(j);
                        float d = Vector3.Distance(posI, slotJ.tr.position * invScale);
                        float contactRange = _bodyRadiusApprox[i] + _bodyRadiusApprox[j] + 0.028f;
                        if (d <= contactRange && d < bestDist)
                        {
                            bestDist = d;
                            partner = j;
                        }
                    }

                    if (partner >= 0)
                    {
                        Vector3 posJ = GetBoundSlot(partner).tr.position * invScale;
                        Vector3 contactMid = (posI + posJ) * 0.5f;
                        float impulse = spec.mass * dv;
                        _activeTarget.TryAddCollision(time, i, partner, impulse, contactMid);
                    }
                }

                // Goal Bell strike check
                if (i == _activeLevel.goalBodyIndex)
                {
                    float disp = Vector3.Distance(posI, _bodyInitialPos[i]);
                    float tilt = Quaternion.Angle(slot.tr.rotation, _bodyInitialRot[i]);

                    if (disp > _activeTarget.maxGoalDisplacement)
                        _activeTarget.maxGoalDisplacement = disp;
                    if (tilt > _activeTarget.maxGoalTiltDeg)
                        _activeTarget.maxGoalTiltDeg = tilt;

                    if (!_activeTarget.goalReached &&
                        (disp >= _activeLevel.goalDisplacementThreshold || tilt >= _activeLevel.goalTiltThresholdDeg))
                    {
                        _activeTarget.goalReached = true;
                        _activeTarget.goalReachedTime = time;
                    }
                }

                // Physical Paradox Rift sensor check (requires genuine motion > 20mm!)
                if (checkParadoxNode && i != paradoxIdx && i != _activeLevel.goalBodyIndex)
                {
                    float movedSq = (posI - _bodyInitialPos[i]).sqrMagnitude;
                    if (movedSq >= 0.020f * 0.020f)
                    {
                        float distSq = (posI - paradoxPos).sqrMagnitude;
                        bool hit = distSq <= paradoxRadSq;
                        if (!hit && (spec.role == BodyRole.Domino || spec.role == BodyRole.EditableDomino))
                        {
                            Vector3 tip = posI + slot.tr.rotation * new Vector3(0f, spec.size.y * 0.42f, 0f);
                            hit = (tip - paradoxPos).sqrMagnitude <= paradoxRadSq;
                        }

                        if (hit)
                        {
                            _activeTarget.paradoxTriggered = true;
                            _activeTarget.paradoxTime = time;
                            _activeTarget.paradoxPos = paradoxPos;
                            _activeTarget.TryAddCollision(time, i, paradoxIdx, 0.65f, paradoxPos);
                            checkParadoxNode = false;
                        }
                    }
                }
            }
        }

        private ProxySlot GetBoundSlot(int bodyIndex)
        {
            int idx = _bodyToPoolIndex[bodyIndex];
            return _bodyUsesSphere[bodyIndex] ? _spherePool[idx] : _boxPool[idx];
        }

        public void Dispose()
        {
            if (!_initialized)
                return;

            _initialized = false;
            _amortizedActive = false;

            if (_simScene.IsValid())
            {
                if (_isPreviewScene)
                {
#if UNITY_EDITOR
                    EditorSceneManager.ClosePreviewScene(_simScene);
#endif
                }
                else if (Application.isPlaying)
                {
                    SceneManager.UnloadSceneAsync(_simScene);
                }
            }

            if (_matDomino != null) UnityEngine.Object.DestroyImmediate(_matDomino);
            if (_matFloor != null) UnityEngine.Object.DestroyImmediate(_matFloor);
            if (_matLowFriction != null) UnityEngine.Object.DestroyImmediate(_matLowFriction);
            if (_matBouncyWedge != null) UnityEngine.Object.DestroyImmediate(_matBouncyWedge);
            if (_matGuideMarble != null) UnityEngine.Object.DestroyImmediate(_matGuideMarble);
        }
    }
}
