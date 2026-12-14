using System;
using UnityEngine;

namespace TimeJelly.Sim
{
    public static class SimConstants
    {
        public const float TotalDuration = 8.0f;
        public const float FixedDt = 0.02f;
        public const int StepCount = 400; // 400 * 0.02s = 8.0s deterministic physics
        public const int CheckpointIntervalSteps = 25; // Every 0.5s
        public const int CheckpointCount = (StepCount / CheckpointIntervalSteps) + 1; // 17 checkpoints

        // Preallocated flat pose table: 492 pooled objects x 240 keyframes @ 30 Hz (~3.15 MB, 0 B GC/frame)
        public const int PoseTableObjectCapacity = 492;
        public const int PoseTableKeyframeCount = 240;
        public const float PoseTableHz = 30.0f;
        public const float PoseTableDt = TotalDuration / PoseTableKeyframeCount; // 0.033333s

        // Level & Codex capacity
        public const int ChapterCount = 4;
        public const int LevelsPerChapter = 6;
        public const int TotalLevelCount = ChapterCount * LevelsPerChapter; // 24 levels
        public const int EndingsPerLevel = 3; // Miss, Bell, Paradox
        public const int TotalEndingCount = TotalLevelCount * EndingsPerLevel; // 72 endings

        // Pooled entity budgets (strictly pre-baked at Editor time; 0 runtime Instantiate)
        public const int MaxBodies = 30;
        public const int MaxHeroBodies = 6;
        public const int MaxWorldlineCapsules = 80;
        public const int LiveWorldlineBudget = 64;
        public const int GhostWorldlineBudget = 16;
        public const int AnalyticGhostArcPoints = 12;
        public const int MaxCollisionBeads = 24;
        public const int TimeBucketCount = 16; // 16 Gold -> White-Gold -> Cyan shared materials (<= 40 total .mat budget)
        public const float TimeBucketDuration = TotalDuration / TimeBucketCount;
        public const int DustMoteCount = 12;
        public const int TetherSegmentCount = 6;
        public const int MaxPinnedBoxes = 2;
        public const int MaxPinnedMiniProps = 20;
        public const int AudioVoicePoolSize = 16;
        public const int CodexWallMaxDrawCalls = 2; // 1 Frame + 1 Batched 24x3 Cube Grid!

        // Unity world layout (+Z is forward in Unity -> exported as -Z in PICO Spatial right-handed stage)
        // Hero jelly block: 0.60m wide at 0.94m in front, tabletop height 1.38m
        public static readonly Vector3 NowStageCenter = new Vector3(0.0f, 1.38f, 0.94f);
        public const float NowStageWidth = 0.60f;
        public const float NowStageHeight = 0.48f;
        public const float NowStageDepth = 0.42f;
        public const float NowStageFloorLocalY = -0.20f;

        // Tabletop 0s-8s rail: 1.20m wide (-0.60m .. +0.60m) so 2s (-0.30m) and 6s (+0.30m)
        // plus Freeze/Ending panels strictly stay INSIDE [0s, 8s]!
        public static readonly Vector3 TimeRailCenter = new Vector3(0.0f, 1.02f, 0.86f);
        public const float TimeRailLength = 1.20f;
        public const float TimeRailHalfLength = 0.60f;

        // Chapter 4 room-scale 3.00m walk timeline (-1.50m .. +1.50m)
        public const float WalkIntoTimeRailLength = 3.00f;
        public const float WalkIntoTimeRailHalfLength = 1.50f;

        // Independently grabbable Freeze Control Panel (left) & Ending/Codex Box (right)
        // Both sit strictly inside [-0.60m, +0.60m] in tabletop mode
        public static readonly Vector3 ControlsPanelCenter = new Vector3(-0.48f, 1.30f, 0.84f);
        public static readonly Vector3 EndingBoxCenter = new Vector3(0.48f, 1.30f, 0.84f);
        public const float EndingBoxWidth = 0.20f;
        public const float EndingBoxScale = EndingBoxWidth / NowStageWidth; // 0.3333

        public const float PinnedBoxY = 0.86f;
        public const float PinnedBoxWalkY = 1.18f;
        public const float PinnedBoxZ = 0.86f;
        public const float PinnedBoxWidth = 0.16f;
        public const float PinnedBoxScale = PinnedBoxWidth / NowStageWidth; // 0.2667

        // L24 Single-Mesh Sculpted Past-Self Silhouette & Twin Switch Anchors:
        // Strictly outside the chamber's left wall (x < -0.312m), clear of the left menu panel, and cleanly above the y=1.02m rail!
        public static readonly Vector3 PastSelfAnchorWorldPos = new Vector3(-0.49f, 1.43f, 1.06f);
        public static readonly Vector3 TwinSwitchAWorldPos = new Vector3(-0.46f, 1.13f, 1.02f);
        public static readonly Vector3 TwinSwitchBWorldPos = new Vector3(0.46f, 1.13f, 1.02f);

        // Real-Wall 72-Ending Holographic Codex Grid (24x3) mounted cleanly above-back-right of the chamber!
        public static readonly Vector3 CodexWallWorldPos = new Vector3(0.24f, 1.88f, 1.48f);

        // Shared Space (Constrained Volumetric WindowContainer) framing around tabletop TimeJelly stage:
        // Covers Unity X [-0.72, +0.72], Y [0.72, 1.80], Z [0.622, 1.258] (NowStage + Header + Controls + EndingBox + 8s Rail + PinnedBoxes)
        // Exact 0.9444x uniform scale (+25.9% linear over 1.08x0.81x0.48m, exact 4:3 aspect & 1:1:1 uniform X/Y/Z — strictly zero distortion!).
        public static readonly Vector3 SharedVolumeCenter = new Vector3(0.0f, 1.26f, 0.94f);
        public static readonly Vector3 SharedVolumeDimensions = new Vector3(1.44f, 1.08f, 0.6353f);
        public static readonly Vector3 SharedVolumeOutputDimensions = new Vector3(1.36f, 1.02f, 0.60f);
    }

    public enum ChapterVerb : byte
    {
        Nudge = 0,
        Stretch = 1,
        Loop = 2,
        WalkSynthesis = 3
    }

    public enum EndingType : byte
    {
        None = 0,
        Miss = 1,
        Bell = 2,
        Paradox = 3
    }

    public enum BodyShape : byte
    {
        Box = 0,
        Sphere = 1,
        Cylinder = 2
    }

    public enum BodyRole : byte
    {
        StaticFloor = 0,
        StaticObstacle = 1,
        Domino = 2,
        EditableDomino = 3,
        Marble = 4,
        EditableWedge = 5,
        EditableRamp = 6,
        GoalBell = 7,
        TimeStretchGate = 8,
        EditableStretchHandle = 9,
        PortalGoldEntry = 10,
        PortalCyanEditable = 11,
        LoopEchoMarble = 12,
        ParadoxNode = 13,
        TwinSwitchA = 14,
        TwinSwitchB = 15
    }

    public enum GoalConditionType : byte
    {
        DisplacedOrTilted = 0
    }

    public enum EditMode : byte
    {
        TranslateXZ = 0,
        TiltZ = 1,
        TimeStretchX = 2
    }

    [Serializable]
    public struct BodySpec
    {
        public string name;
        public BodyRole role;
        public BodyShape shape;
        public Vector3 initialLocalPos;
        public Vector3 initialLocalEuler;
        public Vector3 size; // Full extents for Box; (d,d,d) for Sphere; (d,h,d) for Cylinder/Bell
        public float mass;
        public float linearDamping;
        public float angularDamping;
        public float bounciness;
        public float dynamicFriction;
        public float staticFriction;
        public bool isKinematic;
        public bool isHero;
        public bool isEditable;
        public bool affectedByTimeStretch;
        public EditMode editMode;
        public Vector3 initialVelocity;
        public Vector3 initialAngularVelocity;
        public Vector3 editMinOffset;
        public Vector3 editMaxOffset;
    }

    [Serializable]
    public struct LevelEditState
    {
        public int editableBodyIndex;
        public Vector3 positionOffset;
        public Vector3 eulerOffset;
        public float timeStretchFactor; // 1.0 = normal; 0.25 = slow dilation; 2.0 = fast compression

        public static LevelEditState None(int editableIdx)
        {
            return new LevelEditState
            {
                editableBodyIndex = editableIdx,
                positionOffset = Vector3.zero,
                eulerOffset = Vector3.zero,
                timeStretchFactor = 1.0f
            };
        }

        public bool IsApproximatelyEqual(in LevelEditState other, float eps = 0.0005f)
        {
            return editableBodyIndex == other.editableBodyIndex
                && (positionOffset - other.positionOffset).sqrMagnitude <= eps * eps
                && (eulerOffset - other.eulerOffset).sqrMagnitude <= eps * eps
                && Mathf.Abs(timeStretchFactor - other.timeStretchFactor) <= 0.005f;
        }
    }

    [Serializable]
    public class LevelSpec
    {
        public string levelId;
        public int levelNumber; // 1..24
        public int chapterIndex; // 0..3
        public ChapterVerb chapterVerb;
        public string titleCn;
        public string titleEn;
        public int parEdits = 1;
        public float defaultScrubTime = 2.0f;
        public BodySpec[] bodies;
        public int editableBodyIndex;
        public int goalBodyIndex;
        public GoalConditionType goalCondition;
        public float goalDisplacementThreshold = 0.028f;
        public float goalTiltThresholdDeg = 32f;
        public LevelEditState canonicalEdit;
        public LevelEditState paradoxEdit;
        public float canonicalPinTime = 0.70f;

        // Paradox Rift sensor (physical paradox ending reachability across all 24 levels)
        public int paradoxNodeIndex = -1;
        public float paradoxCaptureRadius = 0.055f;

        // Chapter 2 Time Stretch configuration (supports 0.25x slow AND 2.0x fast!)
        public bool usesTimeStretch;
        public float stretchWindowStart;
        public float stretchWindowEnd = 3.0f;
        public bool usesFastForwardSolve;

        // Chapter 3 Causal Loop configuration (Bootstrap + Grandfather Paradox Horizon)
        public bool usesCausalLoop;
        public int loopSourceMarbleIndex = -1;
        public int loopEchoMarbleIndex = -1;
        public int loopCyanPortalIndex = -1;
        public int loopGoldPortalIndex = -1;
        public float loopEmitTime = 0.30f;
        public Vector3 loopEmitVelocity = new Vector3(0.62f, 0f, 0f);
        public float loopCaptureRadius = 0.068f;
        public float loopParadoxMaxCaptureTime = 0.65f;

        // Chapter 4 Room-Scale 3.0m Walk & L24 Past-Self Ghost High-Five
        public bool isRoomScaleWalk;
        public bool isPastSelfFinale;
    }

    [Serializable]
    public struct BodyPoseSnapshot
    {
        public Vector3 localPos;
        public Quaternion localRot;
    }

    [Serializable]
    public struct BodyPhysicsState
    {
        public Vector3 pos;
        public Quaternion rot;
        public Vector3 linearVel;
        public Vector3 angularVel;
        public bool active;
        public bool isSleeping;
    }

    [Serializable]
    public struct CollisionEventRecord
    {
        public float time;
        public int bodyA;
        public int bodyB;
        public float impulse;
        public Vector3 localPos;
    }

    public sealed class SimulationSnapshotBuffer
    {
        public readonly BodyPoseSnapshot[] poses = new BodyPoseSnapshot[SimConstants.StepCount * SimConstants.MaxBodies];
        public readonly CollisionEventRecord[] collisions = new CollisionEventRecord[SimConstants.MaxCollisionBeads];
        public int bodyCount;
        public int simulatedSteps;
        public int collisionCount;
        public bool goalReached;
        public float goalReachedTime;
        public float maxGoalDisplacement;
        public float maxGoalTiltDeg;

        // Causal Loop status
        public bool loopClosed;
        public float loopCaptureTime;
        public Vector3 loopCapturePos;
        public Vector3 loopEmitPos;

        // Paradox & final ending classification
        public bool paradoxTriggered;
        public float paradoxTime;
        public Vector3 paradoxPos;
        public EndingType endingType;

        public void Reset(int bodies)
        {
            bodyCount = Mathf.Clamp(bodies, 0, SimConstants.MaxBodies);
            simulatedSteps = 0;
            collisionCount = 0;
            goalReached = false;
            goalReachedTime = -1f;
            maxGoalDisplacement = 0f;
            maxGoalTiltDeg = 0f;
            loopClosed = false;
            loopCaptureTime = -1f;
            loopCapturePos = Vector3.zero;
            loopEmitPos = Vector3.zero;
            paradoxTriggered = false;
            paradoxTime = -1f;
            paradoxPos = Vector3.zero;
            endingType = EndingType.Miss;
        }

        public void FinalizeEndingType()
        {
            if (paradoxTriggered && (!goalReached || paradoxTime < goalReachedTime))
                endingType = EndingType.Paradox;
            else if (goalReached)
                endingType = EndingType.Bell;
            else
                endingType = EndingType.Miss;
        }

        public void SetPose(int step, int bodyIndex, Vector3 pos, Quaternion rot)
        {
            poses[step * SimConstants.MaxBodies + bodyIndex] = new BodyPoseSnapshot
            {
                localPos = pos,
                localRot = rot
            };
        }

        public BodyPoseSnapshot GetPose(int step, int bodyIndex)
        {
            int clampedStep = Mathf.Clamp(step, 0, Mathf.Max(0, simulatedSteps - 1));
            return poses[clampedStep * SimConstants.MaxBodies + bodyIndex];
        }

        public void SamplePoseAtTime(float time, int bodyIndex, out Vector3 pos, out Quaternion rot)
        {
            if (simulatedSteps <= 0)
            {
                pos = Vector3.zero;
                rot = Quaternion.identity;
                return;
            }

            float fStep = Mathf.Clamp(time / SimConstants.FixedDt, 0f, simulatedSteps - 1);
            int s0 = Mathf.FloorToInt(fStep);
            int s1 = Mathf.Min(s0 + 1, simulatedSteps - 1);
            float frac = fStep - s0;

            BodyPoseSnapshot a = poses[s0 * SimConstants.MaxBodies + bodyIndex];
            if (s0 == s1 || frac <= 0.0001f)
            {
                pos = a.localPos;
                rot = a.localRot;
                return;
            }

            BodyPoseSnapshot b = poses[s1 * SimConstants.MaxBodies + bodyIndex];
            pos = Vector3.Lerp(a.localPos, b.localPos, frac);
            rot = Quaternion.Slerp(a.localRot, b.localRot, frac);
        }

        public bool TryAddCollision(float time, int bodyA, int bodyB, float impulse, Vector3 localPos)
        {
            if (collisionCount >= SimConstants.MaxCollisionBeads)
                return false;

            int a = Mathf.Min(bodyA, bodyB);
            int b = Mathf.Max(bodyA, bodyB);
            for (int i = collisionCount - 1; i >= 0; --i)
            {
                ref readonly CollisionEventRecord prev = ref collisions[i];
                if (time - prev.time > 0.25f)
                    break;
                int pa = Mathf.Min(prev.bodyA, prev.bodyB);
                int pb = Mathf.Max(prev.bodyA, prev.bodyB);
                if (pa == a && pb == b && time - prev.time < 0.22f)
                    return false;
            }

            collisions[collisionCount++] = new CollisionEventRecord
            {
                time = time,
                bodyA = a,
                bodyB = b,
                impulse = impulse,
                localPos = localPos
            };
            return true;
        }

        /// <summary>
        /// Deterministic 64-bit FNV-1a end-state hash used by the 1,000-run determinism CI gate.
        /// Quantizes poses to 0.1mm and canonicalizes quaternion sign to guarantee exact bit stability.
        /// </summary>
        public ulong ComputeEndStateHash()
        {
            const ulong fnvOffset = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;

            ulong hash = fnvOffset;
            hash = MixInt(hash, (int)endingType, fnvPrime);
            hash = MixInt(hash, goalReached ? 1 : 0, fnvPrime);
            hash = MixInt(hash, paradoxTriggered ? 1 : 0, fnvPrime);
            hash = MixInt(hash, loopClosed ? 1 : 0, fnvPrime);
            hash = MixInt(hash, collisionCount, fnvPrime);
            hash = MixInt(hash, Mathf.RoundToInt(goalReachedTime * 1000f), fnvPrime);
            hash = MixInt(hash, Mathf.RoundToInt(paradoxTime * 1000f), fnvPrime);

            int finalStep = Mathf.Max(0, simulatedSteps - 1);
            int midStep = finalStep / 2;
            for (int b = 0; b < bodyCount; ++b)
            {
                HashPose(ref hash, GetPose(midStep, b), fnvPrime);
                HashPose(ref hash, GetPose(finalStep, b), fnvPrime);
            }

            return hash;
        }

        private static void HashPose(ref ulong hash, in BodyPoseSnapshot pose, ulong prime)
        {
            hash = MixInt(hash, Mathf.RoundToInt(pose.localPos.x * 10000f), prime);
            hash = MixInt(hash, Mathf.RoundToInt(pose.localPos.y * 10000f), prime);
            hash = MixInt(hash, Mathf.RoundToInt(pose.localPos.z * 10000f), prime);

            Quaternion q = pose.localRot;
            // Canonical hemisphere sign so q and -q produce identical hashes
            if (q.w < 0f || (q.w == 0f && (q.x < 0f || (q.x == 0f && (q.y < 0f || (q.y == 0f && q.z < 0f))))))
            {
                q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w;
            }
            hash = MixInt(hash, Mathf.RoundToInt(q.x * 10000f), prime);
            hash = MixInt(hash, Mathf.RoundToInt(q.y * 10000f), prime);
            hash = MixInt(hash, Mathf.RoundToInt(q.z * 10000f), prime);
            hash = MixInt(hash, Mathf.RoundToInt(q.w * 10000f), prime);
        }

        private static ulong MixInt(ulong hash, int value, ulong prime)
        {
            unchecked
            {
                uint u = (uint)value;
                hash ^= (byte)(u & 0xFF); hash *= prime;
                hash ^= (byte)((u >> 8) & 0xFF); hash *= prime;
                hash ^= (byte)((u >> 16) & 0xFF); hash *= prime;
                hash ^= (byte)((u >> 24) & 0xFF); hash *= prime;
                return hash;
            }
        }
    }
}
