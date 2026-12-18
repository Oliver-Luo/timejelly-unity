using System;
using System.Diagnostics;
using System.Globalization;
using ByteDance.PICO.SpatialAdapter;
using ByteDance.PICO.SpatialAdapter.Component;
using TimeJelly.Input;
using TimeJelly.Sim;
using UnityEngine;

namespace TimeJelly.Visual
{
    [Serializable]
    public struct PropPoolSlot
    {
        public GameObject go;
        public Transform tr;
        public MeshRenderer renderer;
        public Collider collider;
        public TimeJellyInteractable interactable;
    }

    [Serializable]
    public struct CollisionBeadSlot
    {
        public GameObject go;
        public Transform tr;
        public MeshRenderer renderer;
        public TimeJellyInteractable interactable;
    }

    [Serializable]
    public struct BellAssemblyVisual
    {
        public GameObject rootGo;
        public Transform rootTr;
        public Transform pendulumPivot;
        public MeshRenderer domeRenderer;
        public MeshRenderer clapperRenderer;
    }

    [Serializable]
    public struct PinnedBoxVisual
    {
        public GameObject rootGo;
        public Transform rootTr;
        public Transform stemTr;
        public MeshRenderer[] frameRenderers;
        public PropPoolSlot[] boxProps;
        public PropPoolSlot[] sphereProps;
        public PropPoolSlot[] cylinderProps;
        public SpatialAdapterNativeText labelText;
    }

    public struct CausalNudgeTelemetry
    {
        public string levelId;
        public double recalcMs;
        public bool endingBefore;
        public bool endingAfter;
        public EndingType endingType;
        public int collisionCount;
        public int activeCapsuleCount;
        public int ghostCapsuleCount;
        public int postLoadInstantiateCount;
        public int resumeStep;
        public int codexUnlocked;
        public int goldBellCount;
    }

    public struct SpaceModeChangeTelemetry
    {
        public bool isSharedSpace;
        public string modeName;
        public string cameraModeName;
        public string activeCameraName;
        public bool windowOpen;
        public bool codexWallVisible;
        public Vector3 dimensions;
        public Vector3 outputDimensions;
        public string reason;
    }

    public struct AdaptiveTierChangeTelemetry
    {
        public int fromTier;
        public int toTier;
        public float emaFrameMs;
        public bool isSharedSpace;
        public int activeMeshRenderers;
        public int activeTransparentRenderers;
    }

    /// <summary>
    /// Master runtime controller for TimeJelly v2.0.0 on a single Unconstrained spatial stage:
    /// - Preallocated flat PoseTimelineTable (492 objects x 240 keyframes @ 30 Hz = ~3.15 MB, O(1) 0 B GC scrubbing).
    /// - Incremental physics recompute capped at <= 3.8ms/frame with immediate Frame-0 response and Golden->Cyan ripple.
    /// - Translucent pre-edit Ghost Worldline comparing before vs after causal trajectories.
    /// - Space-as-Time spatial alignment: all milestone/freeze indicators and panels stay strictly inside [0s, 8s].
    /// - Independently grabbable Freeze Control Panel, Ending/Codex Box, and Pinned Moment Boxes.
    /// - 24 data-driven levels (4 Chapters x 6) with 72-Ending Codex (Bell / Miss / Paradox + Gold Bell) persisted in JSON.
    /// - Magnetic-tape forward/reverse collision audio via 16 pre-baked pooled AudioSources.
    /// - L24 Signature Moment: 30 Hz 240-slot Past-Self Ghost Avatar built strictly from 12 preallocated pooled capsules.
    /// - ZERO runtime Instantiate(), ZERO renderer.material, ZERO MaterialPropertyBlock, ZERO HLSL, ZERO Cast Shadows.
    /// </summary>
    public sealed class TimeJellyStageController : MonoBehaviour
    {
        [Header("Shared Material Library (<= 40 pre-baked assets, 0 HLSL)")]
        public Material[] timeBucketMaterials; // 16 assets (Gold -> White-Gold -> Cyan)
        public Material[] jellyShellMaterials; // 2 assets (renderQueue 3000, 3001; #7FE3D4 @ 0.14/0.18)
        public Material matChapterAtlas;       // Single 4-chapter gradient floor atlas
        public Material matSmokedBacking;      // Single 4-chapter atmospheric backdrop atlas (rq 2985)
        public Material matCodexAtlas;         // Single 72-ending Codex Wall swatch atlas
        public Material matNowSlice;
        public Material matContactShadow;
        public Material matGhostWorldline;     // Translucent pre-edit worldline & 32-pt Analytic Ghost Arc
        public Material matGhostAvatarCyan;    // Single translucent hologram material for sculpted Past-Self silhouette (L24)
        public Material matStageBase;
        public Material matButtonGlass;
        public Material matButtonBorder;
        public Material matJellyEdgeRib;
        public Material matPropDomino;         // Matte Carrara White Marble / Museum Porcelain
        public Material matPropWalnut;         // Luxury Japanese Oiled Walnut Wood (ramps, chutes, curbs, bell stands, Ch2 stage)
        public Material matPropEditable;       // Gold (#FF9F1C)
        public Material matBellGold;           // Metallic Gold (#F5B727)
        public Material matFailCoral;          // Coral Red (#FF4D42)
        public Material matSolvedMint;         // Emerald Mint (#34D399)
        public Material matSolvedFlashWhite;   // Incandescent White-Gold flash
        public Material matPortalCyan;         // Future Cyan (#0EA5E9)
        public Material matParadoxMagenta;     // Paradox Violet (#D946EF)
        public Material matSwitchActiveGold;   // Twin-Switch High-Five Gold (#FDE047)

        [Header("Now Stage & 4 Distinct Chapter Themes")]
        public Transform nowStageRoot;
        public Transform jellyBodyScaleRoot;
        public GameObject[] chapterFloorObjects;      // 4 chamfered floor decks sharing matChapterAtlas
        public GameObject[] chapterBackdropObjects;   // 4 atmospheric backdrops sharing matSmokedBacking
        public MeshRenderer[] jellyShellRenderers;    // 2 nested cyan Fresnel shells
        public MeshRenderer[] jellyEdgeRibRenderers;  // 12 chapter-tinted edge ribs
        public MeshRenderer smokedBackingRenderer;
        public Transform nowSliceTr;
        public MeshRenderer nowSliceRenderer;
        public BellAssemblyVisual nowBellVisual;
        public PropPoolSlot[] nowBoxProps;            // 24
        public PropPoolSlot[] nowSphereProps;         // 4
        public PropPoolSlot[] nowCylinderProps;       // 2
        public Transform[] contactShadowDiscs;        // 16 (unused & Shared/Tier2 inactive!)
        public MeshRenderer[] worldlineCapsules;      // 80 (0..63 live + 64..79 pre-edit Ghost Worldline!)
        public Transform[] ghostArcSegments;          // 12 pooled analytic ballistic Ghost Trajectory Arc segments!
        public MeshRenderer[] ghostArcRenderers;      // 12
        public Transform[] dustMotes;                 // 12 (pre-baked in PoseTimelineTable; hidden in Shared & Tier >= 1!)
        public MeshRenderer[] dustMoteRenderers;      // 12

        [Header("Time Rail")]
        public Transform timeRailRoot;
        public Transform railBarTr;
        public Transform railGlowLineTr;
        public Transform[] railTickMarks;             // 5 major ticks: 0s, 2s, 4s, 6s, 8s
        public Transform[] railTickLabels;            // 5 NativeText transforms: 0s, 2s, 4s, 6s, 8s
        public SpatialAdapterNativeText[] railTickTextComponents; // 5 NativeText components for Shared Space size boost
        public Transform scrubberBeadTr;
        public MeshRenderer scrubberBeadRenderer;
        public Transform[] tetherSegments;            // 6
        public MeshRenderer[] tetherRenderers;        // 6
        public Transform railPulseOrbTr;
        public MeshRenderer railPulseOrbRenderer;
        public CollisionBeadSlot[] collisionBeads;    // 24

        [Header("Independently Grabbable Ending & Codex Box (t = 8.0s)")]
        public Transform endingBoxRoot;
        public MeshRenderer[] endingFrameRenderers;
        public MeshRenderer endingMiniShellRenderer;  // Mini translucent shell (hidden in Shared Space & Tier >= 2)
        public BellAssemblyVisual endingBellVisual;
        public PropPoolSlot[] endingBoxProps;         // 24
        public PropPoolSlot[] endingSphereProps;      // 4
        public PropPoolSlot[] endingCylinderProps;    // 2

        [Header("Pinned Moment Boxes (max 2) + Ch4 Room-Scale Past Gallery Box")]
        public PinnedBoxVisual[] pinnedBoxes;         // 2
        public PinnedBoxVisual walkGalleryPastBox;

        [Header("L24 High-Five Your Past Self (Single Sculpted Translucent Silhouette + Twin Switches)")]
        public GameObject l24FinaleDecorRoot;
        public GameObject pastSelfGhostRoot;
        public Transform pastSelfSilhouetteTr;        // Single sculpted translucent silhouette mesh
        public MeshRenderer pastSelfSilhouetteRenderer; // Single shared translucent Fresnel material
        public GameObject twinSwitchARoot;
        public MeshRenderer twinSwitchARenderer;
        public GameObject twinSwitchBRoot;
        public MeshRenderer twinSwitchBRenderer;
        public Transform highFiveArcBarTr;
        public MeshRenderer highFiveArcRenderer;
        public Transform highFiveBurstARoot;
        public Transform highFiveBurstBRoot;

        [Header("Real-Wall 72-Ending Holographic Codex Wall (24x3, <= 2 Draw Calls)")]
        public Transform codexWallRoot;
        public MeshFilter codexGridMeshFilter;
        public MeshRenderer codexGridRenderer;
        public SpatialAdapterNativeText codexWallTitleText;

        [Header("Independently Grabbable Freeze Control Panel, HUD & Audio")]
        public Transform controlsRoot;
        public GameObject btnNextLevelGo;
        public SpatialAdapterNativeText levelPillText;
        public SpatialAdapterNativeText stageHeaderText;
        public SpatialAdapterNativeText endingHeaderText;
        public SpatialAdapterNativeText codexSummaryText;
        public TimeJellyAudio audioController;

        [Header("Spatial Camera Mode Switching (Full Space <-> Shared Space)")]
        public SpatialCamera fullSpaceCamera;
        public SpatialCamera sharedSpaceCamera;
        public SpatialAdapterNativeText spaceModeButtonText;
        public MeshRenderer spaceModeButtonBorderRenderer;
        public SpatialAdapterNativeText[] controlButtonTexts;    // All 5 control button labels for Shared readability boost
        public BoxCollider[] controlButtonColliders;             // All 5 button GlassBody colliders (62.4mm <-> 74.0mm)
        public BoxCollider[] panelGrabHandleColliders;           // Panel grab handles (32mm <-> 48mm)

        [Header("Adaptive GPU Frame-Time Governor (Zero-GC 3-Tier EMA)")]
        [Tooltip("Optional synthetic frame time in ms for deterministic CI governor checks (<= 0 uses live Time.unscaledDeltaTime).")]
        public float syntheticFrameTimeMs = 0f;

        // Core simulation, pose table, analytic ghost arc, codex, and L24 recorder (all allocated once)
        private LevelSpec[] _levels;
        private int _currentLevelIndex;
        private LevelEditState _currentEdit;
        private int _editsThisLevel;
        private CausalPhysicsEngine _engine;
        private readonly SimulationSnapshotBuffer _snapshot = new SimulationSnapshotBuffer();
        private readonly PoseTimelineTable _poseTable = new PoseTimelineTable();
        private readonly AnalyticGhostArc _analyticGhostArc = new AnalyticGhostArc();
        private TimeJellyCodex _codex;
        private readonly PastSelfPoseRecorder _pastSelfRecorder = new PastSelfPoseRecorder();

        // Real-Wall 72-Ending Codex preallocated UV buffer (0 B GC per refresh!)
        private const int CodexCubeVertCount = 24;
        private readonly Vector2[] _codexUvs = new Vector2[SimConstants.TotalEndingCount * CodexCubeVertCount];
        private bool _codexMeshDirty = true;
        private int _codexSyncDeferFrames = 2;

        // L24 real-time celebratory Gold Bell swing & radiance timer (<= 4s continuous take!)
        private float _l24BellCelebrationTimer = -1f;
        private const float L24BellCelebrationDuration = 3.6f;

        // Time & rail state
        private float _currentTime = 2.0f;
        private float _activeRailHalfLength = SimConstants.TimeRailHalfLength;
        private bool _freezePanelDetached;
        private bool _endingPanelDetached;
        private readonly bool[] _pinnedBoxDetached = new bool[SimConstants.MaxPinnedBoxes];

        // Drag throttling (10Hz) & incremental amortized rebuild
        private bool _isDraggingEditable;
        private bool _dragDirty;
        private float _lastDragRecalcTime = -10f;
        private const float DragRecalcInterval = 0.10f;
        private bool _endingBeforePendingNudge;
        private double _pendingRebuildWallStartMs;
        private bool _pendingRebuildIsInteractiveDrag;

        // Crisp elastic jelly bounce (1.00 -> 1.06 -> 1.00 over 0.35s)
        private float _wobbleTimer = -1f;
        private const float WobbleDuration = 0.35f;

        // Causal ripple & Ending Box settle + Bell celebratory flash/swing
        private float _rippleTimer = -1f;
        private const float RippleDuration = 0.30f;
        private float _rippleOriginTime;
        private float _endingBounceTimer = -1f;
        private const float EndingBounceDuration = 0.32f;
        private float _endingBellRingTimer = -1f;
        private const float EndingBellRingDuration = 2.6f;

        // L24 Twin-Switch interactive High-Five state
        private bool _switchAPressedByGhost;
        private bool _switchBPressedByPlayer;
        private float _highFiveFlashTimer = -1f;
        private bool _l24HighFiveAchieved;

        // Pinned timestamps (max 2)
        private readonly float[] _pinnedTimes = { -1f, -1f };
        private int _nextPinReplaceSlot;

        // Worldline geometry & hero bindings (zero per-frame alloc)
        private readonly int[] _heroBodyIndices = new int[SimConstants.MaxHeroBodies];
        private int _heroCount;
        private readonly float[] _capsuleTimestamps = new float[SimConstants.MaxWorldlineCapsules];
        private readonly bool[] _capsuleVisible = new bool[SimConstants.MaxWorldlineCapsules];
        private readonly bool[] _capsuleIsLoopArc = new bool[SimConstants.MaxWorldlineCapsules];
        private readonly bool[] _capsuleIsGhost = new bool[SimConstants.MaxWorldlineCapsules];
        private readonly int[] _capsuleLoopOrder = new int[SimConstants.MaxWorldlineCapsules];
        private readonly Vector3[] _capsuleBasePos = new Vector3[SimConstants.MaxWorldlineCapsules];
        private int _activeCapsuleCount;
        private int _activeGhostCapsuleCount;

        // Body -> visual pool slot mappings
        private readonly int[] _bodyToVisualSlot = new int[SimConstants.MaxBodies];
        private readonly BodyShape[] _bodyVisualShape = new BodyShape[SimConstants.MaxBodies];

        // Zero-GC HUD cache (pre-cached time strings "0.0".."8.0" & compact L24 headers, dirty-key gated)
        private string[] _cachedTimeTenths;
        private string[] _cachedL24HeaderByTenths;
        private int _lastHudLevelIdx = -1;
        private int _lastHudTenths = -1;
        private int _lastHudStretchPct = -1;
        private int _lastHudLoopState = -1;
        private EndingType _lastHudEnding = EndingType.None;
        private int _lastHudGoalTenths = -1;
        private int _lastHudCodexUnlocked = -1;
        private int _lastHudGoldCount = -1;
        private bool _booted;

        // Shared Space <-> Full Space state (default Full Space = false)
        private bool _isSharedSpace;
        private float _lastSpaceToggleUnscaledTime = -10f;
        private const float SpaceToggleDebounceSec = 0.45f;

        // Shared Space readability boost constants (restored cleanly to Full Space values on exit)
        private const int FullStageHeaderSize = 32;
        private const int SharedStageHeaderSize = 36;
        private static readonly Vector2 FullStageHeaderBg = new Vector2(0.58f, 0.072f);
        private static readonly Vector2 SharedStageHeaderBg = new Vector2(0.64f, 0.082f);

        private const int FullEndingHeaderSize = 26;
        private const int SharedEndingHeaderSize = 34;
        private static readonly Vector2 FullEndingHeaderBg = new Vector2(0.30f, 0.058f);
        private static readonly Vector2 SharedEndingHeaderBg = new Vector2(0.36f, 0.070f);

        private const int FullCodexSummarySize = 22;
        private const int SharedCodexSummarySize = 32;
        private static readonly Vector2 FullCodexSummaryBg = new Vector2(0.28f, 0.050f);
        private static readonly Vector2 SharedCodexSummaryBg = new Vector2(0.35f, 0.064f);
        // Placed strictly in front of EndingStatusFrame's front lip (localZ = -0.086m) and well below EndingBase (localY = -0.094m)
        private static readonly Vector3 FullCodexSummaryLocalPos = new Vector3(0f, -0.148f, -0.098f);
        private static readonly Vector3 SharedCodexSummaryLocalPos = new Vector3(0f, -0.156f, -0.098f);

        private const int FullControlBtnTextSize = 24;
        private const int SharedControlBtnTextSize = 32;
        private static readonly Vector2 FullControlBtnBg = new Vector2(0.146f, 0.042f);
        private static readonly Vector2 SharedControlBtnBg = new Vector2(0.176f, 0.052f);

        private const int FullRailTickTextSize = 24;
        private const int SharedRailTickTextSize = 32;
        private static readonly Vector2 FullRailTickBg = new Vector2(0.088f, 0.044f);
        private static readonly Vector2 SharedRailTickBg = new Vector2(0.112f, 0.056f);

        private const int FullPinLabelTextSize = 22;
        private const int SharedPinLabelTextSize = 30;
        private static readonly Vector2 FullPinLabelBg = new Vector2(0.16f, 0.044f);
        private static readonly Vector2 SharedPinLabelBg = new Vector2(0.20f, 0.056f);

        // Control button GlassBody scale.y = 0.048m: 1.30 -> 62.4mm (Full), 1.542 -> 74.0mm (Shared)
        private static readonly Vector3 FullControlBtnColliderSize = new Vector3(1.15f, 1.30f, 2.0f);
        private static readonly Vector3 SharedControlBtnColliderSize = new Vector3(1.15f, 1.542f, 2.0f);
        // Grab handle scale.y = 0.010m: 3.2 -> 32mm (Full), 4.8 -> 48mm (Shared)
        private static readonly Vector3 FullGrabHandleColliderSize = new Vector3(1.25f, 3.2f, 2.8f);
        private static readonly Vector3 SharedGrabHandleColliderSize = new Vector3(1.25f, 4.8f, 2.8f);

        // Zero-GC 3-Tier EMA Frame-Time Governor (hysteresis 14.5/18.0 ms down, 11.5/14.0 ms up)
        public const int AdaptiveTierCount = 3;
        private static readonly float[] TierDegradeThresholdMs = { 14.5f, 18.0f, float.MaxValue };
        private static readonly float[] TierRecoverThresholdMs = { -1.0f, 11.5f, 14.0f };
        private const float AdaptiveEmaTauSec = 0.50f;
        private const float AdaptiveDegradeSustainSec = 1.5f;
        private const float AdaptiveRecoverSustainSec = 3.0f;
        private int _adaptiveTier;
        private float _emaFrameMs = 11.1f;
        private float _degradeSustainSec;
        private float _recoverSustainSec;

        public event Action<CausalNudgeTelemetry> OnCausalNudgeCompleted;
        public event Action OnRoadshowRequested;
        public event Action<SpaceModeChangeTelemetry> OnSpaceModeChanged;
        public event Action<AdaptiveTierChangeTelemetry> OnAdaptiveTierChanged;

        // Read-only accessors
        public bool IsBooted => _booted;
        public bool IsSharedSpace => _isSharedSpace;
        public int AdaptiveTier => _adaptiveTier;
        public float EmaFrameTimeMs => _emaFrameMs;
        public SpatialCamera ActiveSpaceCamera => _isSharedSpace ? sharedSpaceCamera : fullSpaceCamera;
        public int CurrentLevelIndex => _currentLevelIndex;
        public int LevelCount => _levels != null ? _levels.Length : 0;
        public LevelSpec CurrentLevel => (_levels != null && _currentLevelIndex < _levels.Length) ? _levels[_currentLevelIndex] : null;
        public LevelEditState CurrentEdit => _currentEdit;
        public float CurrentTime => _currentTime;
        public float ActiveRailHalfLength => _activeRailHalfLength;
        public bool IsGoalReached => _snapshot.goalReached;
        public float GoalReachedTime => _snapshot.goalReachedTime;
        public bool IsLoopClosed => _snapshot.loopClosed;
        public bool IsParadoxTriggered => _snapshot.paradoxTriggered;
        public EndingType CurrentEndingType => _snapshot.endingType;
        public int ActiveCollisionCount => _snapshot.collisionCount;
        public int ActiveCapsuleCount => _activeCapsuleCount;
        public int ActiveGhostCapsuleCount => _activeGhostCapsuleCount;
        public int PostLoadInstantiateCount => _engine != null ? _engine.PostLoadInstantiateCount : 0;
        public SimulationSnapshotBuffer Snapshot => _snapshot;
        public PoseTimelineTable PoseTable => _poseTable;
        public TimeJellyCodex Codex => _codex;
        public PastSelfPoseRecorder PastSelfRecorder => _pastSelfRecorder;

        private void Start()
        {
            _levels = TimeJellyLevels.CreateAllLevels();
            _codex = new TimeJellyCodex(_levels);
            _codex.LoadFromFile(null, _levels);

            _engine = new CausalPhysicsEngine();
            _engine.Initialize();

            // Guarantee dual Fresnel jelly shell render queues [3000, 3001] on shared assets (0 material cloning)
            if (jellyShellMaterials != null && jellyShellMaterials.Length >= 2)
            {
                if (jellyShellMaterials[0] != null) jellyShellMaterials[0].renderQueue = 3000;
                if (jellyShellMaterials[1] != null) jellyShellMaterials[1].renderQueue = 3001;
            }
            if (jellyShellRenderers != null && jellyShellRenderers.Length >= 2)
            {
                if (jellyShellRenderers[0] != null && jellyShellRenderers[0].sharedMaterial != null)
                    jellyShellRenderers[0].sharedMaterial.renderQueue = 3000;
                if (jellyShellRenderers[1] != null && jellyShellRenderers[1].sharedMaterial != null)
                    jellyShellRenderers[1].sharedMaterial.renderQueue = 3001;
            }

            PreCacheTimeStrings();
            InitAndBakeDustMotes();

            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
            {
                _pinnedTimes[i] = -1f;
                if (pinnedBoxes != null && i < pinnedBoxes.Length && pinnedBoxes[i].rootGo != null)
                    pinnedBoxes[i].rootGo.SetActive(false);
            }
            if (walkGalleryPastBox.rootGo != null)
                walkGalleryPastBox.rootGo.SetActive(false);
            if (l24FinaleDecorRoot != null)
                l24FinaleDecorRoot.SetActive(false);
            if (pastSelfGhostRoot != null)
                pastSelfGhostRoot.SetActive(false);
            if (twinSwitchARoot != null)
                twinSwitchARoot.SetActive(false);
            if (twinSwitchBRoot != null)
                twinSwitchBRoot.SetActive(false);
            if (highFiveArcBarTr != null)
            {
                highFiveArcBarTr.localScale = Vector3.zero;
                SetActiveIfChanged(highFiveArcBarTr.gameObject, false);
            }
            if (highFiveBurstARoot != null)
                highFiveBurstARoot.gameObject.SetActive(false);
            if (highFiveBurstBRoot != null)
                highFiveBurstBRoot.gameObject.SetActive(false);
            if (railPulseOrbTr != null)
            {
                railPulseOrbTr.localScale = Vector3.zero;
                SetActiveIfChanged(railPulseOrbTr.gameObject, false);
            }

            _adaptiveTier = 0;
            _emaFrameMs = 11.1f;
            _degradeSustainSec = 0f;
            _recoverSustainSec = 0f;
            _isSharedSpace = false;
            ApplySpaceModeVisuals(syncStageLayout: false);
            LoadLevel(0, immediate: true);
            _booted = true;
        }

        private void OnDestroy()
        {
            if (_engine != null)
            {
                _engine.Dispose();
                _engine = null;
            }
        }

        private void PreCacheTimeStrings()
        {
            _cachedTimeTenths = new string[81];
            _cachedL24HeaderByTenths = new string[81];
            for (int i = 0; i <= 80; ++i)
            {
                float t = i * 0.1f;
                string ts = t.ToString("F1", CultureInfo.InvariantCulture);
                _cachedTimeTenths[i] = ts;
                _cachedL24HeaderByTenths[i] = "L24 跨时空击掌 · " + ts + "s";
            }
        }

        private void Update()
        {
            if (!_booted)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // 0. Zero-GC 3-Tier EMA Frame-Time Governor (adaptive GPU load shedding)
            StepAdaptiveGovernor(Time.unscaledDeltaTime, emitTelemetry: true);

            // 1. Throttled 10Hz incremental drag preview (never blocks frame!)
            if (_isDraggingEditable && _dragDirty && (Time.unscaledTime - _lastDragRecalcTime >= DragRecalcInterval))
            {
                _dragDirty = false;
                _lastDragRecalcTime = Time.unscaledTime;
                StartIncrementalRebuild(CurrentLevel, isInteractiveDrag: true);
            }

            // 2. Amortized incremental rebuild strictly capped at <= 3.8ms/frame for locked 60 FPS!
            if (_engine != null && _engine.IsAmortizedRunning)
            {
                bool finished = _engine.StepAmortized(
                    maxBudgetMs: 3.8,
                    minStepsPerFrame: 24,
                    out int startStep,
                    out int endStep,
                    out int highestBucket,
                    out double cpuMs);

                // Bake newly simulated step slice directly into the 30 Hz flat PoseTimelineTable
                int kStart = Mathf.Clamp(Mathf.FloorToInt(startStep * SimConstants.FixedDt * SimConstants.PoseTableHz), 0, PoseTimelineTable.KeyframeCount - 1);
                int kEnd = finished
                    ? PoseTimelineTable.KeyframeCount - 1
                    : Mathf.Clamp(Mathf.CeilToInt(endStep * SimConstants.FixedDt * SimConstants.PoseTableHz), kStart, PoseTimelineTable.KeyframeCount - 1);
                _poseTable.BakeFromSnapshotRange(_snapshot, CurrentLevel, kStart, kEnd);

                // Live 1-frame visible response: update Now Stage + ripple rightward!
                UpdateNowStagePropsAtTime(_currentTime);
                RebuildWorldlineGeometryUpToStep(_engine.CurrentAmortizedStep);
                UpdateWorldlineMaterials(rippleActive: true, rippleCutoffBucket: highestBucket);

                if (finished)
                {
                    double wallMs = Time.realtimeSinceStartupAsDouble * 1000.0 - _pendingRebuildWallStartMs;
                    FinishAmortizedRebuild(Math.Min(wallMs, cpuMs + 16.0), _pendingRebuildIsInteractiveDrag);
                }
            }

            // 3. Elastic jelly bounce + bidirectional Time Stretch horizontal scale
            UpdateJellyScaleAnimation(dt);

            // 4. Causal Ripple wave + Rail Pulse orb zipping to Ending Box
            if (_rippleTimer >= 0f)
            {
                _rippleTimer += dt;
                float u = Mathf.Clamp01(_rippleTimer / RippleDuration);
                float waveTime = Mathf.Lerp(_rippleOriginTime, SimConstants.TotalDuration, u);
                int waveBucket = Mathf.Clamp(
                    Mathf.FloorToInt(waveTime / SimConstants.TimeBucketDuration),
                    0,
                    SimConstants.TimeBucketCount - 1);

                UpdateWorldlineMaterials(rippleActive: u < 1f, rippleCutoffBucket: waveBucket);

                if (railPulseOrbTr != null)
                {
                    bool showPulse = u < 0.96f;
                    SetActiveIfChanged(railPulseOrbTr.gameObject, showPulse);
                    if (showPulse)
                    {
                        float xStart = TimeToRailLocalX(_rippleOriginTime);
                        float xEnd = _activeRailHalfLength;
                        float x = Mathf.Lerp(xStart, xEnd, u);
                        railPulseOrbTr.localPosition = new Vector3(x, 0.020f, 0f);
                        float s = Mathf.Lerp(0.026f, 0.044f, Mathf.Sin(u * Mathf.PI));
                        railPulseOrbTr.localScale = new Vector3(s, s, s);
                    }
                    else
                    {
                        railPulseOrbTr.localScale = Vector3.zero;
                    }
                }

                if (_rippleTimer >= RippleDuration)
                {
                    _rippleTimer = -1f;
                    if (railPulseOrbTr != null)
                    {
                        railPulseOrbTr.localScale = Vector3.zero;
                        SetActiveIfChanged(railPulseOrbTr.gameObject, false);
                    }
                    UpdateWorldlineMaterials(rippleActive: false, rippleCutoffBucket: SimConstants.TimeBucketCount - 1);
                    TriggerEndingBounce();
                }
            }

            // 5. Ending Box overshoot-settle
            if (_endingBounceTimer >= 0f && endingBoxRoot != null)
            {
                _endingBounceTimer += dt;
                if (_endingBounceTimer >= EndingBounceDuration)
                {
                    _endingBounceTimer = -1f;
                    endingBoxRoot.localScale = Vector3.one;
                }
                else
                {
                    float norm = _endingBounceTimer / EndingBounceDuration;
                    float bump = Mathf.Sin(norm * Mathf.PI * 2.5f) * Mathf.Exp(-norm * 4.5f) * 0.14f;
                    float s = 1f + bump;
                    endingBoxRoot.localScale = new Vector3(s, s, s);
                }
            }

            // 6. Celebratory swinging & flash on Ending Box Golden Bell
            if (_endingBellRingTimer >= 0f)
            {
                _endingBellRingTimer += dt;
                UpdateEndingBellSwingAndFlash(_endingBellRingTimer);
                if (_endingBellRingTimer >= EndingBellRingDuration)
                {
                    _endingBellRingTimer = -1f;
                    UpdateEndingBellSwingAndFlash(EndingBellRingDuration);
                }
            }

            // 7. L24 Signature Moment: Single-Mesh Sculpted Past-Self Silhouette & Radiant Gold Bell Celebration!
            LevelSpec level = CurrentLevel;
            if (level != null && level.isPastSelfFinale)
            {
                TickL24PastSelfSystem(dt);
            }

            // 8. Deferred dirty-gated 72-Ending Real-Wall Codex Grid UV sync (0 B GC!)
            if (_codexMeshDirty)
            {
                if (_codexSyncDeferFrames > 0)
                {
                    _codexSyncDeferFrames--;
                }
                else
                {
                    RefreshCodexWallVisuals(syncToSpatialBackend: true);
                }
            }
        }

        public void LoadLevel(int index, bool immediate = true)
        {
            if (_levels == null || _levels.Length == 0)
                return;

            _currentLevelIndex = ((index % _levels.Length) + _levels.Length) % _levels.Length;
            LevelSpec level = _levels[_currentLevelIndex];
            _currentEdit = LevelEditState.None(level.editableBodyIndex);
            _editsThisLevel = 0;
            _currentTime = level.defaultScrubTime;
            _isDraggingEditable = false;
            _dragDirty = false;
            _rippleTimer = -1f;
            _wobbleTimer = -1f;
            _endingBounceTimer = -1f;
            _endingBellRingTimer = -1f;
            _switchAPressedByGhost = false;
            _switchBPressedByPlayer = false;
            _highFiveFlashTimer = -1f;
            _l24HighFiveAchieved = false;
            _l24BellCelebrationTimer = -1f;

            _poseTable.ClearGhost();
            _engine?.InvalidateCheckpoints();
            _pastSelfRecorder.ResetAll();

            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
            {
                _pinnedBoxDetached[i] = false;
                ClearPinnedBox(i);
            }
            _nextPinReplaceSlot = 0;

            ConfigureStageScaleForLevel(level);
            ApplyChapterVisualTheme(level);
            BindLevelVisualSlots(level);
            ConfigureL24PastSelfVisuals(level.isPastSelfFinale);
            UpdateAnalyticGhostArc(level, _currentEdit);

            if (immediate)
            {
                _engine.SimulateFullImmediate(level, _currentEdit, _snapshot, out _);
                _poseTable.BakeFullFromSnapshot(_snapshot, level);
                RecordEndingToCodex(level, _snapshot.endingType);
                ApplyAllVisualsFromSnapshot();
            }
            else
            {
                _endingBeforePendingNudge = _snapshot.goalReached;
                StartIncrementalRebuild(level, isInteractiveDrag: false);
            }
        }

        public void NextLevel()
        {
            LoadLevel(_currentLevelIndex + 1, immediate: true);
            audioController?.PlayPinPop();
        }

        public void ResetCurrentEdit()
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;
            _freezePanelDetached = false;
            _endingPanelDetached = false;
            ConfigureStageScaleForLevel(level);
            _editsThisLevel = 0;
            ApplyScriptedEdit(LevelEditState.None(level.editableBodyIndex), immediate: false);
        }

        public void RequestRoadshowMode()
        {
            audioController?.PlayPinPop();
            OnRoadshowRequested?.Invoke();
        }

        // =========================================================================
        // Shared Space (Constrained Volume) <-> Full Space (Unconstrained Stage)
        // =========================================================================
        public bool ToggleSpaceMode(string reason = "ui_button", bool bypassDebounce = false)
        {
            if (!bypassDebounce && Application.isPlaying &&
                (Time.unscaledTime - _lastSpaceToggleUnscaledTime) < SpaceToggleDebounceSec)
            {
                return false;
            }
            return SetSpaceMode(!_isSharedSpace, reason, forceEmit: false);
        }

        public bool SetSpaceMode(bool sharedSpace, string reason = "script", bool forceEmit = false)
        {
            bool changed = _isSharedSpace != sharedSpace;
            if (!changed && !forceEmit)
                return false;

            _isSharedSpace = sharedSpace;
            if (Application.isPlaying)
                _lastSpaceToggleUnscaledTime = Time.unscaledTime;

            SpatialCamera targetCam = _isSharedSpace ? sharedSpaceCamera : fullSpaceCamera;
            OpenTargetSpatialCamera(targetCam);

            // If user grabbed panels outside the tabletop volume, tuck them cleanly back inside before showing Shared Space
            if (_isSharedSpace)
                ClampDetachedPanelsInsideSharedVolume();

            ApplySpaceModeVisuals(syncStageLayout: _booted);

            if (Application.isPlaying && changed)
                audioController?.PlayPinPop();

            bool windowOpen = false;
            string camModeName = _isSharedSpace ? "Constrained" : "Unconstrained";
            string camName = targetCam != null ? targetCam.gameObject.name : (_isSharedSpace ? "SpatialCamera_Shared" : "SpatialCamera");
            Vector3 dims = _isSharedSpace ? SimConstants.SharedVolumeDimensions : Vector3.one;
            Vector3 outDims = _isSharedSpace ? SimConstants.SharedVolumeOutputDimensions : Vector3.one;

            if (targetCam != null)
            {
                windowOpen = targetCam.WindowOpen;
                dims = targetCam.Dimensions;
                SpatialCameraConfiguration cfg = targetCam.CurrentConfiguration;
                if (cfg != null)
                {
                    camModeName = cfg.mode.ToString();
                    outDims = cfg.outputDimensions;
                }
            }

            OnSpaceModeChanged?.Invoke(new SpaceModeChangeTelemetry
            {
                isSharedSpace = _isSharedSpace,
                modeName = _isSharedSpace ? "Shared" : "Full",
                cameraModeName = camModeName,
                activeCameraName = camName,
                windowOpen = windowOpen,
                codexWallVisible = codexWallRoot != null && codexWallRoot.gameObject.activeSelf,
                dimensions = dims,
                outputDimensions = outDims,
                reason = string.IsNullOrEmpty(reason) ? "script" : reason
            });

            return true;
        }

        private static void OpenTargetSpatialCamera(SpatialCamera targetCam)
        {
            if (targetCam == null)
                return;

            try
            {
                if (SpatialAdapterRuntime.Instance != null)
                {
                    if (SpatialCamera.Current != targetCam)
                        targetCam.OpenWindow();
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[TimeJellyStageController] SpatialCamera.OpenWindow fallback: {ex.Message}");
            }
        }

        private void ClampDetachedPanelsInsideSharedVolume()
        {
            Bounds volBounds = new Bounds(SimConstants.SharedVolumeCenter, SimConstants.SharedVolumeDimensions * 0.92f);
            if (_freezePanelDetached && controlsRoot != null && !volBounds.Contains(controlsRoot.position))
                _freezePanelDetached = false;
            if (_endingPanelDetached && endingBoxRoot != null && !volBounds.Contains(endingBoxRoot.position))
                _endingPanelDetached = false;
        }

        private void ApplySpaceModeVisuals(bool syncStageLayout)
        {
            if (codexWallRoot != null)
                SetActiveIfChanged(codexWallRoot.gameObject, !_isSharedSpace);

            if (spaceModeButtonText != null)
                spaceModeButtonText.Text = _isSharedSpace ? "切回全空间" : "切至桌案窗";

            if (spaceModeButtonBorderRenderer != null)
            {
                Material borderMat = _isSharedSpace
                    ? (matSolvedMint != null ? matSolvedMint : matSwitchActiveGold)
                    : (matPortalCyan != null ? matPortalCyan : matButtonBorder);
                if (borderMat != null)
                    spaceModeButtonBorderRenderer.sharedMaterial = borderMat;
            }

            ApplySpaceReadabilityProfile(_isSharedSpace);
            ApplyAdaptiveAndSpaceVisibility();

            if (!syncStageLayout)
                return;

            LevelSpec level = CurrentLevel;
            if (level == null)
                return;

            ConfigureStageScaleForLevel(level);
            SyncL24RoomScaleFlankVisibility(level.isPastSelfFinale);
            UpdateNowStagePropsAtTime(_currentTime);
            UpdateAnalyticGhostArc(level, _currentEdit);
            UpdateNowSliceAndRail(_currentTime);
            UpdateCollisionBeadVisuals();
            RefreshAllPinnedBoxes();
        }

        private void ApplySpaceReadabilityProfile(bool shared)
        {
            if (stageHeaderText != null)
            {
                stageHeaderText.TextSize = shared ? SharedStageHeaderSize : FullStageHeaderSize;
                stageHeaderText.BackgroundSize = shared ? SharedStageHeaderBg : FullStageHeaderBg;
            }
            if (endingHeaderText != null)
            {
                endingHeaderText.TextSize = shared ? SharedEndingHeaderSize : FullEndingHeaderSize;
                endingHeaderText.BackgroundSize = shared ? SharedEndingHeaderBg : FullEndingHeaderBg;
            }
            if (codexSummaryText != null)
            {
                codexSummaryText.TextSize = shared ? SharedCodexSummarySize : FullCodexSummarySize;
                codexSummaryText.BackgroundSize = shared ? SharedCodexSummaryBg : FullCodexSummaryBg;
                codexSummaryText.transform.localPosition = shared ? SharedCodexSummaryLocalPos : FullCodexSummaryLocalPos;
            }

            int btnTextSize = shared ? SharedControlBtnTextSize : FullControlBtnTextSize;
            Vector2 btnBg = shared ? SharedControlBtnBg : FullControlBtnBg;
            if (controlButtonTexts != null)
            {
                for (int i = 0; i < controlButtonTexts.Length; ++i)
                {
                    SpatialAdapterNativeText txt = controlButtonTexts[i];
                    if (txt == null) continue;
                    txt.TextSize = btnTextSize;
                    txt.BackgroundSize = btnBg;
                }
            }

            int tickTextSize = shared ? SharedRailTickTextSize : FullRailTickTextSize;
            Vector2 tickBg = shared ? SharedRailTickBg : FullRailTickBg;
            if (railTickTextComponents != null)
            {
                for (int i = 0; i < railTickTextComponents.Length; ++i)
                {
                    SpatialAdapterNativeText txt = railTickTextComponents[i];
                    if (txt == null) continue;
                    txt.TextSize = tickTextSize;
                    txt.BackgroundSize = tickBg;
                }
            }

            int pinTextSize = shared ? SharedPinLabelTextSize : FullPinLabelTextSize;
            Vector2 pinBg = shared ? SharedPinLabelBg : FullPinLabelBg;
            if (pinnedBoxes != null)
            {
                for (int i = 0; i < pinnedBoxes.Length; ++i)
                {
                    if (pinnedBoxes[i].labelText == null) continue;
                    pinnedBoxes[i].labelText.TextSize = pinTextSize;
                    pinnedBoxes[i].labelText.BackgroundSize = pinBg;
                }
            }
            if (walkGalleryPastBox.labelText != null)
            {
                walkGalleryPastBox.labelText.TextSize = pinTextSize;
                walkGalleryPastBox.labelText.BackgroundSize = pinBg;
            }

            Vector3 btnColSize = shared ? SharedControlBtnColliderSize : FullControlBtnColliderSize;
            if (controlButtonColliders != null)
            {
                for (int i = 0; i < controlButtonColliders.Length; ++i)
                {
                    if (controlButtonColliders[i] != null)
                        controlButtonColliders[i].size = btnColSize;
                }
            }

            Vector3 grabColSize = shared ? SharedGrabHandleColliderSize : FullGrabHandleColliderSize;
            if (panelGrabHandleColliders != null)
            {
                for (int i = 0; i < panelGrabHandleColliders.Length; ++i)
                {
                    if (panelGrabHandleColliders[i] != null)
                        panelGrabHandleColliders[i].size = grabColSize;
                }
            }
        }

        /// <summary>
        /// Zero-GC 3-Tier EMA Frame-Time Governor with hysteresis:
        /// - Downshift (sustained >= 1.5s): Tier 0 -> 1 (> 14.5ms), Tier 1 -> 2 (> 18.0ms)
        /// - Upshift   (sustained >= 3.0s): Tier 2 -> 1 (< 14.0ms), Tier 1 -> 0 (< 11.5ms)
        /// </summary>
        public bool StepAdaptiveGovernor(float unscaledDt, bool emitTelemetry = true)
        {
            float dt = Mathf.Clamp(unscaledDt, 0.0001f, 0.10f);
            float sampleMs = (syntheticFrameTimeMs > 0f)
                ? Mathf.Clamp(syntheticFrameTimeMs, 0.5f, 200.0f)
                : Mathf.Clamp(unscaledDt * 1000.0f, 1.0f, 100.0f);

            float alpha = 1.0f - Mathf.Exp(-dt / AdaptiveEmaTauSec);
            _emaFrameMs += (sampleMs - _emaFrameMs) * alpha;

            bool changed = false;
            int fromTier = _adaptiveTier;

            if (_adaptiveTier < AdaptiveTierCount - 1 && _emaFrameMs > TierDegradeThresholdMs[_adaptiveTier])
            {
                _recoverSustainSec = 0f;
                _degradeSustainSec += dt;
                if (_degradeSustainSec >= AdaptiveDegradeSustainSec)
                {
                    _adaptiveTier = fromTier + 1;
                    _degradeSustainSec = 0f;
                    _recoverSustainSec = 0f;
                    changed = true;
                }
            }
            else if (_adaptiveTier > 0 && _emaFrameMs < TierRecoverThresholdMs[_adaptiveTier])
            {
                _degradeSustainSec = 0f;
                _recoverSustainSec += dt;
                if (_recoverSustainSec >= AdaptiveRecoverSustainSec)
                {
                    _adaptiveTier = fromTier - 1;
                    _degradeSustainSec = 0f;
                    _recoverSustainSec = 0f;
                    changed = true;
                }
            }
            else
            {
                _degradeSustainSec = 0f;
                _recoverSustainSec = 0f;
            }

            if (changed)
            {
                ApplyAdaptiveAndSpaceVisibility();
                if (_booted)
                {
                    UpdateNowStagePropsAtTime(_currentTime);
                    RebuildWorldlineGeometryUpToStep(_snapshot.simulatedSteps);
                    UpdateAnalyticGhostArc(CurrentLevel, _currentEdit);
                }

                if (emitTelemetry && OnAdaptiveTierChanged != null)
                {
                    CountActiveStageRenderers(out int activeTotal, out int activeTransparent);
                    OnAdaptiveTierChanged.Invoke(new AdaptiveTierChangeTelemetry
                    {
                        fromTier = fromTier,
                        toTier = _adaptiveTier,
                        emaFrameMs = _emaFrameMs,
                        isSharedSpace = _isSharedSpace,
                        activeMeshRenderers = activeTotal,
                        activeTransparentRenderers = activeTransparent
                    });
                }
            }

            return changed;
        }

        public void ResetAdaptiveGovernor(int tier = 0, float initialEmaMs = 11.1f)
        {
            _adaptiveTier = Mathf.Clamp(tier, 0, AdaptiveTierCount - 1);
            _emaFrameMs = Mathf.Clamp(initialEmaMs, 1.0f, 100.0f);
            _degradeSustainSec = 0f;
            _recoverSustainSec = 0f;
            ApplyAdaptiveAndSpaceVisibility();
            if (_booted)
            {
                UpdateNowStagePropsAtTime(_currentTime);
                RebuildWorldlineGeometryUpToStep(_snapshot.simulatedSteps);
                UpdateAnalyticGhostArc(CurrentLevel, _currentEdit);
            }
        }

        private void ApplyAdaptiveAndSpaceVisibility()
        {
            // Tier 0 (Full Space): full visual richness (12 dust motes + outer/inner shells + contact shadows + ghost extras)
            // Tier 1 (Budget) or Shared Space: hides dust motes + inner JellyShell_1 (keeps single crisp outer JellyShell_0!)
            // Tier 2 (Mobile Safety): also hides ghost worldline extras, idle ghost arc, contact shadow discs, & EndingMiniShell
            bool allowDust = !_isSharedSpace && _adaptiveTier == 0;
            bool allowInnerShell = !_isSharedSpace && _adaptiveTier == 0;
            bool allowShadows = !_isSharedSpace && _adaptiveTier < 2;
            bool allowEndingMiniShell = !_isSharedSpace && _adaptiveTier < 2;
            bool allowGhostWorldline = _adaptiveTier < 2;
            bool allowGhostArc = (_adaptiveTier < 2) && (!_isSharedSpace || _isDraggingEditable);

            if (jellyShellRenderers != null && jellyShellRenderers.Length >= 1)
            {
                if (jellyShellRenderers[0] != null)
                    SetActiveIfChanged(jellyShellRenderers[0].gameObject, true);
                if (jellyShellRenderers.Length >= 2 && jellyShellRenderers[1] != null)
                    SetActiveIfChanged(jellyShellRenderers[1].gameObject, allowInnerShell);
            }

            if (endingMiniShellRenderer != null)
                SetActiveIfChanged(endingMiniShellRenderer.gameObject, allowEndingMiniShell);

            if (dustMotes != null)
            {
                for (int i = 0; i < dustMotes.Length; ++i)
                {
                    if (dustMotes[i] != null)
                        SetActiveIfChanged(dustMotes[i].gameObject, allowDust);
                }
            }

            if (contactShadowDiscs != null)
            {
                if (!allowShadows)
                {
                    for (int i = 0; i < contactShadowDiscs.Length; ++i)
                    {
                        if (contactShadowDiscs[i] != null)
                            SetActiveIfChanged(contactShadowDiscs[i].gameObject, false);
                    }
                }
                else if (!_booted)
                {
                    for (int i = 0; i < contactShadowDiscs.Length; ++i)
                    {
                        if (contactShadowDiscs[i] != null)
                            SetActiveIfChanged(contactShadowDiscs[i].gameObject, i < 8);
                    }
                }
            }

            if (ghostArcSegments != null)
            {
                if (!allowGhostArc)
                {
                    for (int i = 0; i < ghostArcSegments.Length; ++i)
                    {
                        if (ghostArcSegments[i] != null)
                            SetActiveIfChanged(ghostArcSegments[i].gameObject, false);
                    }
                }
                else if (!_booted)
                {
                    for (int i = 0; i < ghostArcSegments.Length; ++i)
                    {
                        if (ghostArcSegments[i] != null)
                            SetActiveIfChanged(ghostArcSegments[i].gameObject, i < ghostArcSegments.Length - 1);
                    }
                }
            }

            if (worldlineCapsules != null)
            {
                int ghostStart = Mathf.Min(SimConstants.LiveWorldlineBudget, worldlineCapsules.Length);
                for (int i = ghostStart; i < worldlineCapsules.Length; ++i)
                {
                    MeshRenderer mr = worldlineCapsules[i];
                    if (mr == null) continue;
                    bool vis = allowGhostWorldline && _capsuleVisible[i];
                    SetActiveIfChanged(mr.gameObject, vis);
                }
            }
        }

        private static void SetActiveIfChanged(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private void SyncL24RoomScaleFlankVisibility(bool isFinaleLevel)
        {
            bool showFlanks = isFinaleLevel && !_isSharedSpace;
            if (pastSelfGhostRoot != null)
            {
                pastSelfGhostRoot.SetActive(showFlanks);
                if (showFlanks)
                {
                    pastSelfGhostRoot.transform.position = SimConstants.PastSelfAnchorWorldPos;
                    if (_pastSelfRecorder.HasPlayback)
                        UpdateGhostAvatarVisuals(_currentTime);
                }
            }
            if (twinSwitchARoot != null)
            {
                twinSwitchARoot.SetActive(showFlanks);
                if (showFlanks)
                    twinSwitchARoot.transform.position = SimConstants.TwinSwitchAWorldPos;
            }
            if (twinSwitchBRoot != null)
            {
                twinSwitchBRoot.SetActive(showFlanks);
                if (showFlanks)
                    twinSwitchBRoot.transform.position = SimConstants.TwinSwitchBWorldPos;
            }
            if (!showFlanks)
            {
                if (highFiveArcBarTr != null)
                {
                    highFiveArcBarTr.localScale = Vector3.zero;
                    SetActiveIfChanged(highFiveArcBarTr.gameObject, false);
                }
                if (highFiveBurstARoot != null)
                    highFiveBurstARoot.gameObject.SetActive(false);
                if (highFiveBurstBRoot != null)
                    highFiveBurstBRoot.gameObject.SetActive(false);
            }
            else if (_l24HighFiveAchieved)
            {
                if (highFiveBurstARoot != null)
                    highFiveBurstARoot.gameObject.SetActive(true);
                if (highFiveBurstBRoot != null)
                    highFiveBurstBRoot.gameObject.SetActive(true);
            }
        }

        // =========================================================================
        // O(1) Zero-GC Timeline Scrubbing + Magnetic-Tape Spatial Audio!
        // =========================================================================
        public void SetScrubTime(float time, bool playAudioTicks = true)
        {
            float prevTime = _currentTime;
            _currentTime = Mathf.Clamp(time, 0f, SimConstants.TotalDuration);

            // Instantaneous O(1) PoseTimelineTable lookups (0 B GC!)
            UpdateNowStagePropsAtTime(_currentTime);
            UpdateDustMotesAtTime(_currentTime);
            UpdateNowSliceAndRail(_currentTime);

            if (_rippleTimer < 0f && (_engine == null || !_engine.IsAmortizedRunning))
            {
                UpdateWorldlineMaterials(rippleActive: false, rippleCutoffBucket: SimConstants.TimeBucketCount - 1);
            }

            if (playAudioTicks && audioController != null)
            {
                audioController.PlayTapeScrubCollisions(
                    _snapshot, prevTime, _currentTime, Time.unscaledDeltaTime, nowStageRoot);
            }

            LevelSpec level = CurrentLevel;
            if (level != null && level.isPastSelfFinale && _pastSelfRecorder.HasPlayback)
            {
                _pastSelfRecorder.SetPlaybackTime(_currentTime);
                UpdateGhostAvatarVisuals(_currentTime);
            }

            RefreshHudLabels();
        }

        // =========================================================================
        // Independent Multi-Window Spatial Panel Repositioning
        // =========================================================================
        public void MoveFreezeControlPanel(Vector3 worldPos)
        {
            if (controlsRoot == null) return;
            _freezePanelDetached = true;
            controlsRoot.position = worldPos;
        }

        public void MoveEndingCodexPanel(Vector3 worldPos)
        {
            if (endingBoxRoot == null) return;
            _endingPanelDetached = true;
            endingBoxRoot.position = worldPos;
        }

        public void MovePinnedBoxPanel(int slotIdx, Vector3 worldPos)
        {
            if (pinnedBoxes == null || slotIdx < 0 || slotIdx >= pinnedBoxes.Length) return;
            if (pinnedBoxes[slotIdx].rootTr == null) return;
            _pinnedBoxDetached[slotIdx] = true;
            pinnedBoxes[slotIdx].rootTr.position = worldPos;
            if (pinnedBoxes[slotIdx].stemTr != null)
                pinnedBoxes[slotIdx].stemTr.localScale = Vector3.zero;
        }

        public Vector3 GetPinnedBoxWorldPosition(int slotIdx)
        {
            if (pinnedBoxes != null && slotIdx >= 0 && slotIdx < pinnedBoxes.Length && pinnedBoxes[slotIdx].rootTr != null)
                return pinnedBoxes[slotIdx].rootTr.position;
            return Vector3.zero;
        }

        // =========================================================================
        // Editable Prop Manipulation (TranslateXZ, TiltZ, Bidirectional TimeStretchX)
        // =========================================================================
        public void BeginEditableDrag()
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;
            if (!_isDraggingEditable)
            {
                _poseTable.CaptureCurrentAsGhost(_snapshot.bodyCount);
                _editsThisLevel++;
            }
            _isDraggingEditable = true;
            _dragDirty = false;
            _endingBeforePendingNudge = _snapshot.goalReached;
            UpdateAnalyticGhostArc(level, _currentEdit);
            TriggerJellyWobble();
            audioController?.PlayJellyWobble();
        }

        public void UpdateEditableDragOffset(Vector3 positionOffset, Vector3 eulerOffset)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;

            BodySpec editableSpec = level.bodies[level.editableBodyIndex];
            float stretch = 1.0f;

            if (editableSpec.editMode == EditMode.TranslateXZ)
            {
                positionOffset = new Vector3(
                    Mathf.Clamp(positionOffset.x, editableSpec.editMinOffset.x, editableSpec.editMaxOffset.x),
                    0f,
                    Mathf.Clamp(positionOffset.z, editableSpec.editMinOffset.z, editableSpec.editMaxOffset.z));
                eulerOffset = Vector3.zero;
            }
            else if (editableSpec.editMode == EditMode.TiltZ)
            {
                positionOffset = Vector3.zero;
                float clampedZ = Mathf.Clamp(eulerOffset.z, editableSpec.editMinOffset.z, editableSpec.editMaxOffset.z);
                if (Mathf.Abs(clampedZ) < 3.0f)
                    clampedZ = 0f;
                eulerOffset = new Vector3(0f, 0f, clampedZ);
            }
            else // Bidirectional TimeStretchX: +X -> 0.25x slow-mo; -X -> 2.0x fast-forward!
            {
                float xOff = Mathf.Clamp(positionOffset.x, editableSpec.editMinOffset.x, editableSpec.editMaxOffset.x);
                positionOffset = new Vector3(xOff, 0f, 0f);
                eulerOffset = Vector3.zero;
                float slowSpan = Mathf.Min(0.11f, Mathf.Max(0.01f, editableSpec.editMaxOffset.x));
                float fastSpan = Mathf.Min(0.11f, Mathf.Max(0.01f, -editableSpec.editMinOffset.x));
                if (xOff >= 0f)
                {
                    float uSlow = Mathf.InverseLerp(0f, slowSpan, xOff);
                    stretch = Mathf.Lerp(1.0f, 0.25f, uSlow);
                }
                else
                {
                    float uFast = Mathf.InverseLerp(0f, fastSpan, -xOff);
                    stretch = Mathf.Lerp(1.0f, 2.0f, uFast);
                }
            }

            ApplyEditPreviewState(level, positionOffset, eulerOffset, stretch);
        }

        public void UpdateTwoHandTimeStretch(float targetStretchFactor)
        {
            LevelSpec level = CurrentLevel;
            if (level == null || !level.usesTimeStretch) return;

            BodySpec spec = level.bodies[level.editableBodyIndex];
            float stretch = Mathf.Clamp(targetStretchFactor, 0.25f, 2.0f);
            float slowSpan = Mathf.Min(0.11f, Mathf.Max(0.01f, spec.editMaxOffset.x));
            float fastSpan = Mathf.Min(0.11f, Mathf.Max(0.01f, -spec.editMinOffset.x));
            float xOff;
            if (stretch <= 1.0f)
                xOff = Mathf.Lerp(0f, slowSpan, Mathf.InverseLerp(1.0f, 0.25f, stretch));
            else
                xOff = Mathf.Lerp(0f, -fastSpan, Mathf.InverseLerp(1.0f, 2.0f, stretch));

            ApplyEditPreviewState(level, new Vector3(xOff, 0f, 0f), Vector3.zero, stretch);
        }

        private void ApplyEditPreviewState(LevelSpec level, Vector3 positionOffset, Vector3 eulerOffset, float stretch)
        {
            var next = new LevelEditState
            {
                editableBodyIndex = level.editableBodyIndex,
                positionOffset = positionOffset,
                eulerOffset = eulerOffset,
                timeStretchFactor = stretch
            };

            if (!_currentEdit.IsApproximatelyEqual(next))
            {
                _currentEdit = next;
                _dragDirty = true;
                ApplyImmediateEditablePreview(level);
            }
        }

        public void EndEditableDrag()
        {
            if (!_isDraggingEditable) return;
            _isDraggingEditable = false;
            _dragDirty = false;

            LevelSpec level = CurrentLevel;
            if (level == null) return;

            UpdateAnalyticGhostArc(level, _currentEdit);
            TriggerJellyWobble();
            StartIncrementalRebuild(level, isInteractiveDrag: false);
        }

        public void ApplyScriptedEdit(LevelEditState edit, bool immediate)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;

            _poseTable.CaptureCurrentAsGhost(_snapshot.bodyCount);
            _editsThisLevel++;
            _endingBeforePendingNudge = _snapshot.goalReached;
            _currentEdit = edit;
            ApplyImmediateEditablePreview(level);
            TriggerJellyWobble();
            audioController?.PlayJellyWobble();

            if (immediate)
            {
                _engine.SimulateFullImmediate(level, _currentEdit, _snapshot, out double ms);
                _poseTable.BakeFullFromSnapshot(_snapshot, level);
                RecordEndingToCodex(level, _snapshot.endingType);
                ApplyAllVisualsFromSnapshot();
                _rippleOriginTime = 0f;
                _rippleTimer = 0f;
                if (_snapshot.goalReached) _endingBellRingTimer = 0f;
                EmitNudgeTelemetry(level, ms);
            }
            else
            {
                StartIncrementalRebuild(level, isInteractiveDrag: false);
            }
        }

        public void ApplyCanonicalSolve(bool immediate = false)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;
            if (level.isPastSelfFinale && !_pastSelfRecorder.HasPlayback)
                _pastSelfRecorder.SeedRehearsedSwitchAWalk();
            ApplyScriptedEdit(level.canonicalEdit, immediate);
        }

        public void ApplyParadoxSolve(bool immediate = false)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;
            ApplyScriptedEdit(level.paradoxEdit, immediate);
        }

        private void StartIncrementalRebuild(LevelSpec level, bool isInteractiveDrag)
        {
            if (level == null) return;
            _pendingRebuildWallStartMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            _pendingRebuildIsInteractiveDrag = isInteractiveDrag;
            _rippleOriginTime = Mathf.Clamp(_currentTime * 0.35f, 0f, 0.8f);

            _engine.BeginAmortizedRebuild(level, _currentEdit, _snapshot, _currentTime, frameZeroBudgetMs: 2.5);

            // Frame-0 immediate bake so first visible response occurs within 1 frame!
            int kEnd = _engine.IsAmortizedRunning
                ? Mathf.Clamp(Mathf.CeilToInt(_engine.CurrentAmortizedStep * SimConstants.FixedDt * SimConstants.PoseTableHz), 0, PoseTimelineTable.KeyframeCount - 1)
                : PoseTimelineTable.KeyframeCount - 1;
            _poseTable.BakeFromSnapshotRange(_snapshot, level, 0, kEnd);
            UpdateNowStagePropsAtTime(_currentTime);

            if (!_engine.IsAmortizedRunning)
            {
                double wallMs = Time.realtimeSinceStartupAsDouble * 1000.0 - _pendingRebuildWallStartMs;
                FinishAmortizedRebuild(Math.Min(wallMs, _engine.LastTotalSimMs), isInteractiveDrag);
            }
        }

        private void FinishAmortizedRebuild(double totalMs, bool isInteractiveDrag)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;

            _poseTable.BakeFullFromSnapshot(_snapshot, level);
            bool unlockedNew = RecordEndingToCodex(level, _snapshot.endingType);
            ApplyAllVisualsFromSnapshot();

            if (!isInteractiveDrag || unlockedNew || _snapshot.goalReached != _endingBeforePendingNudge)
            {
                _rippleTimer = 0f;
                if (_snapshot.goalReached)
                    _endingBellRingTimer = 0f;

                LevelCodexEntry entry = _codex.GetEntry(_currentLevelIndex);
                audioController?.PlayCausalRipple(_snapshot.endingType, entry.goldBellEarned);
                EmitNudgeTelemetry(level, totalMs);
                _endingBeforePendingNudge = _snapshot.goalReached;
            }
        }

        private bool RecordEndingToCodex(LevelSpec level, EndingType ending)
        {
            if (_codex == null || level == null || ending == EndingType.None)
                return false;

            bool changed = _codex.RecordEnding(
                _currentLevelIndex,
                level.levelId,
                ending,
                Mathf.Max(1, _editsThisLevel),
                level.parEdits,
                _snapshot.goalReachedTime);

            if (changed)
            {
                _codex.SaveToFile();
                _codexMeshDirty = true;
            }

            return changed;
        }

        // =========================================================================
        // 4 Distinct Chapter Visual Palettes / Floors (Single Shared Atlas + Per-Chapter UV)
        // =========================================================================
        private void ApplyChapterVisualTheme(LevelSpec level)
        {
            if (level == null) return;
            int ch = Mathf.Clamp(level.chapterIndex, 0, 3);

            if (chapterFloorObjects != null)
            {
                for (int i = 0; i < chapterFloorObjects.Length; ++i)
                    if (chapterFloorObjects[i] != null)
                        chapterFloorObjects[i].SetActive(i == ch);
            }

            if (chapterBackdropObjects != null)
            {
                for (int i = 0; i < chapterBackdropObjects.Length; ++i)
                {
                    if (chapterBackdropObjects[i] != null)
                    {
                        bool active = i == ch;
                        chapterBackdropObjects[i].SetActive(active);
                        if (active)
                            smokedBackingRenderer = chapterBackdropObjects[i].GetComponent<MeshRenderer>();
                    }
                }
            }

            // Distinct chapter-coded chamber rib trim so all 4 chapters read instantly in stills!
            if (jellyEdgeRibRenderers != null)
            {
                for (int r = 0; r < jellyEdgeRibRenderers.Length; ++r)
                {
                    MeshRenderer rib = jellyEdgeRibRenderers[r];
                    if (rib == null) continue;
                    bool isLeft = rib.transform.localPosition.x < -0.01f;
                    bool isRight = rib.transform.localPosition.x > 0.01f;
                    bool isVertical = Mathf.Abs(rib.transform.localPosition.y - 0.010f) < 0.05f;

                    switch (ch)
                    {
                        case 0: // Ch.1 Amber Dusk
                            rib.sharedMaterial = isVertical
                                ? (matBellGold != null ? matBellGold : matPropEditable)
                                : (matPropEditable != null ? matPropEditable : matJellyEdgeRib);
                            break;
                        case 1: // Ch.2 Glacier Teal
                            rib.sharedMaterial = isVertical
                                ? (matPortalCyan != null ? matPortalCyan : matJellyEdgeRib)
                                : (matJellyEdgeRib != null ? matJellyEdgeRib : matPortalCyan);
                            break;
                        case 2: // Ch.3 Amethyst Twilight
                            rib.sharedMaterial = isVertical
                                ? (matParadoxMagenta != null ? matParadoxMagenta : matJellyEdgeRib)
                                : (matBellGold != null ? matBellGold : matPropEditable);
                            break;
                        default: // Ch.4 Aurora Midnight (Past Gold -> Present Cyan!)
                            rib.sharedMaterial = isLeft
                                ? (matBellGold != null ? matBellGold : matPropEditable)
                                : (isRight
                                    ? (matPortalCyan != null ? matPortalCyan : matJellyEdgeRib)
                                    : (matSolvedMint != null ? matSolvedMint : matJellyEdgeRib));
                            break;
                    }
                }
            }
        }

        // =========================================================================
        // Real-Wall 72-Ending Holographic Codex Grid (24x3, <= 2 Draw Calls, 0 B GC!)
        // =========================================================================
        public void RefreshCodexWallVisuals(bool syncToSpatialBackend)
        {
            _codexMeshDirty = false;
            if (codexGridMeshFilter == null || codexGridMeshFilter.sharedMesh == null || _codex == null)
                return;

            Mesh mesh = codexGridMeshFilter.sharedMesh;
            if (mesh.vertexCount != _codexUvs.Length)
                return;

            for (int lvl = 0; lvl < SimConstants.TotalLevelCount; ++lvl)
            {
                LevelCodexEntry entry = _codex.GetEntry(lvl);
                int ch = Mathf.Clamp(lvl / SimConstants.LevelsPerChapter, 0, 3);

                for (int row = 0; row < SimConstants.EndingsPerLevel; ++row)
                {
                    int swatchIdx = 0; // Locked muted smoked glass
                    if (row == 0 && entry.bellUnlocked)
                        swatchIdx = entry.goldBellEarned ? 5 : (1 + ch); // Radiant Gold Bell or Chapter Jewel!
                    else if (row == 1 && entry.paradoxUnlocked)
                        swatchIdx = 6; // Electric Orchid Paradox!
                    else if (row == 2 && entry.missUnlocked)
                        swatchIdx = 7; // Warm Coral-Slate Miss!

                    GetCodexAtlasSwatchRect(swatchIdx, out Vector2 uvMin, out Vector2 uvMax);
                    int cubeIdx = lvl * SimConstants.EndingsPerLevel + row;
                    int baseV = cubeIdx * CodexCubeVertCount;
                    for (int f = 0; f < 6; ++f)
                    {
                        int v0 = baseV + f * 4;
                        _codexUvs[v0 + 0] = new Vector2(uvMin.x, uvMin.y);
                        _codexUvs[v0 + 1] = new Vector2(uvMax.x, uvMin.y);
                        _codexUvs[v0 + 2] = new Vector2(uvMin.x, uvMax.y);
                        _codexUvs[v0 + 3] = new Vector2(uvMax.x, uvMax.y);
                    }
                }
            }

            mesh.SetUVs(0, _codexUvs);

            if (syncToSpatialBackend && Application.isPlaying)
            {
                try
                {
                    if (SpatialAdapterRuntime.Instance != null)
                    {
                        SpatialAdapterRuntime.Instance.SyncMesh(
                            codexGridMeshFilter,
                            VertexAttributeFlags.POSITION | VertexAttributeFlags.NORMAL | VertexAttributeFlags.UV0);
                    }
                }
                catch
                {
                    // Safe fallback in Editor/headless without native runtime session
                }
            }

            if (codexWallTitleText != null)
                codexWallTitleText.Text = "因果图鉴 · " + _codex.UnlockedEndingCount + "/72 结局";
        }

        private static void GetCodexAtlasSwatchRect(int swatchIndex, out Vector2 uvMin, out Vector2 uvMax)
        {
            int idx = Mathf.Clamp(swatchIndex, 0, 7);
            int col = idx % 4;
            int row = idx / 4;
            const float padU = 0.015f;
            const float padV = 0.030f;
            uvMin = new Vector2(col * 0.25f + padU, row * 0.50f + padV);
            uvMax = new Vector2((col + 1) * 0.25f - padU, (row + 1) * 0.50f - padV);
        }

        // =========================================================================
        // 12-Point Preallocated Analytic Ballistic Ghost Trajectory Arc (0 B GC, 0 PhysX!)
        // =========================================================================
        private void UpdateAnalyticGhostArc(LevelSpec level, LevelEditState edit)
        {
            if (ghostArcSegments == null || ghostArcSegments.Length == 0 || level == null)
                return;

            bool allowGhostArc = (_adaptiveTier < 2) && (!_isSharedSpace || _isDraggingEditable);
            int segCapacity = ghostArcSegments.Length;
            if (!allowGhostArc)
            {
                for (int i = 0; i < segCapacity; ++i)
                {
                    Transform tr = ghostArcSegments[i];
                    if (tr == null) continue;
                    tr.localScale = Vector3.zero;
                    SetActiveIfChanged(tr.gameObject, false);
                }
                return;
            }

            int validPts = _analyticGhostArc.ComputeArc(level, edit);
            Vector3[] pts = _analyticGhostArc.Points;
            int segCount = Mathf.Min(Mathf.Max(0, validPts - 1), segCapacity);
            Material arcMat = _isDraggingEditable
                ? (matSwitchActiveGold != null ? matSwitchActiveGold : matGhostWorldline)
                : (matGhostWorldline != null ? matGhostWorldline : matJellyEdgeRib);

            for (int i = 0; i < segCapacity; ++i)
            {
                Transform tr = ghostArcSegments[i];
                if (tr == null) continue;

                if (i < segCount)
                {
                    Vector3 a = pts[i];
                    Vector3 b = pts[i + 1];
                    Vector3 d = b - a;
                    float dist = d.magnitude;
                    // Skip teleport jumps across causal loop portals & tiny sub-mm segments
                    if (dist >= 0.0020f && dist <= 0.18f)
                    {
                        SetActiveIfChanged(tr.gameObject, true);
                        tr.localPosition = (a + b) * 0.5f + new Vector3(0f, 0.004f, 0f);
                        tr.localRotation = Quaternion.FromToRotation(Vector3.up, d / dist);
                        // Crisp dotted ballistic preview dashes
                        float rad = _isDraggingEditable ? 0.0048f : 0.0036f;
                        tr.localScale = new Vector3(rad, Mathf.Max(0.002f, dist * 0.36f), rad);
                        if (ghostArcRenderers != null && i < ghostArcRenderers.Length && ghostArcRenderers[i] != null && arcMat != null)
                            ghostArcRenderers[i].sharedMaterial = arcMat;
                    }
                    else
                    {
                        tr.localScale = Vector3.zero;
                        SetActiveIfChanged(tr.gameObject, false);
                    }
                }
                else
                {
                    tr.localScale = Vector3.zero;
                    SetActiveIfChanged(tr.gameObject, false);
                }
            }
        }

        // =========================================================================
        // L24 Signature Moment: Single-Mesh Sculpted Past-Self Silhouette & <= 4s High-Five Gold Bell!
        // =========================================================================
        private void ConfigureL24PastSelfVisuals(bool active)
        {
            bool showRoomFlanks = active && !_isSharedSpace;
            if (l24FinaleDecorRoot != null)
                l24FinaleDecorRoot.SetActive(active);
            if (pastSelfGhostRoot != null)
            {
                pastSelfGhostRoot.SetActive(showRoomFlanks);
                pastSelfGhostRoot.transform.position = SimConstants.PastSelfAnchorWorldPos;
            }
            if (twinSwitchARoot != null)
            {
                twinSwitchARoot.SetActive(showRoomFlanks);
                twinSwitchARoot.transform.position = SimConstants.TwinSwitchAWorldPos;
            }
            if (twinSwitchBRoot != null)
            {
                twinSwitchBRoot.SetActive(showRoomFlanks);
                twinSwitchBRoot.transform.position = SimConstants.TwinSwitchBWorldPos;
            }
            if (highFiveArcBarTr != null)
            {
                highFiveArcBarTr.localScale = Vector3.zero;
                SetActiveIfChanged(highFiveArcBarTr.gameObject, false);
            }
            if (highFiveBurstARoot != null)
            {
                highFiveBurstARoot.position = SimConstants.TwinSwitchAWorldPos + new Vector3(0f, 0.085f, 0f);
                highFiveBurstARoot.gameObject.SetActive(false);
            }
            if (highFiveBurstBRoot != null)
            {
                highFiveBurstBRoot.position = SimConstants.TwinSwitchBWorldPos + new Vector3(0f, 0.085f, 0f);
                highFiveBurstBRoot.gameObject.SetActive(false);
            }

            if (active)
            {
                if (twinSwitchARenderer != null) twinSwitchARenderer.sharedMaterial = matPropEditable;
                if (twinSwitchBRenderer != null) twinSwitchBRenderer.sharedMaterial = matPortalCyan;
                _pastSelfRecorder.SeedRehearsedSwitchAWalk();
                UpdateGhostAvatarVisuals(_currentTime);
            }
        }

        public void TriggerTwinSwitchA()
        {
            LevelSpec level = CurrentLevel;
            if (level == null || !level.isPastSelfFinale) return;

            _pastSelfRecorder.CommitLiveToPlayback(fallbackRehearsedWalkIfShort: true);
            _switchAPressedByGhost = true;
            if (twinSwitchARenderer != null && matSwitchActiveGold != null)
                twinSwitchARenderer.sharedMaterial = matSwitchActiveGold;
            audioController?.PlayPinPop();
        }

        public void TriggerTwinSwitchB()
        {
            LevelSpec level = CurrentLevel;
            if (level == null || !level.isPastSelfFinale) return;

            _switchBPressedByPlayer = true;
            if (twinSwitchBRenderer != null && matSwitchActiveGold != null)
                twinSwitchBRenderer.sharedMaterial = matSwitchActiveGold;

            if (_pastSelfRecorder.HasPlayback || _switchAPressedByGhost)
            {
                CompleteL24HighFive();
            }
            else
            {
                audioController?.PlayPinPop();
            }
        }

        public void TriggerRoadshowPastSelfHighFive()
        {
            LevelSpec level = CurrentLevel;
            if (level == null || !level.isPastSelfFinale) return;
            _pastSelfRecorder.SeedRehearsedSwitchAWalk();
            _pastSelfRecorder.SetPlaybackTime(2.6f);
            UpdateGhostAvatarVisuals(2.6f);
            CompleteL24HighFive();
        }

        private void CompleteL24HighFive()
        {
            if (_l24HighFiveAchieved) return;
            _l24HighFiveAchieved = true;
            _switchAPressedByGhost = true;
            _switchBPressedByPlayer = true;
            _highFiveFlashTimer = 0f;
            _l24BellCelebrationTimer = 0f;

            if (twinSwitchARenderer != null && matSwitchActiveGold != null)
                twinSwitchARenderer.sharedMaterial = matSwitchActiveGold;
            if (twinSwitchBRenderer != null && matSwitchActiveGold != null)
                twinSwitchBRenderer.sharedMaterial = matSwitchActiveGold;
            if (!_isSharedSpace)
            {
                if (highFiveBurstARoot != null)
                    highFiveBurstARoot.gameObject.SetActive(true);
                if (highFiveBurstBRoot != null)
                    highFiveBurstBRoot.gameObject.SetActive(true);
            }

            audioController?.PlayHighFiveChord();
            ApplyCanonicalSolve(immediate: false);
        }

        private void TickL24PastSelfSystem(float dt)
        {
            // Sample live player head/hand pose at 30 Hz (0 B GC)
            Transform headTr = Camera.main != null ? Camera.main.transform : null;
            if (headTr != null)
            {
                Vector3 headPos = headTr.position;
                Quaternion headRot = headTr.rotation;
                Vector3 handPos = headPos + headRot * new Vector3(0.18f, -0.22f, 0.34f);
                _pastSelfRecorder.TickRecord(dt, headPos, headRot, handPos);

                if (Vector3.Distance(headPos, SimConstants.TwinSwitchAWorldPos) < 0.55f && _pastSelfRecorder.LiveSampleCount >= 30)
                {
                    if (!_switchAPressedByGhost)
                        TriggerTwinSwitchA();
                }

                if (_pastSelfRecorder.HasPlayback && !_l24HighFiveAchieved)
                {
                    bool playerAtB = Vector3.Distance(headPos, SimConstants.TwinSwitchBWorldPos) < 0.55f;
                    if (playerAtB && _switchAPressedByGhost)
                        CompleteL24HighFive();
                }
            }

            if (_pastSelfRecorder.HasPlayback)
            {
                _pastSelfRecorder.AdvancePlayback(dt);
                UpdateGhostAvatarVisuals(_pastSelfRecorder.PlaybackTime);
            }

            // Twin golden-cyan palm-contact starbursts + radiant swinging Gold Bell celebration (<= 4s!)
            if (_highFiveFlashTimer >= 0f)
            {
                _highFiveFlashTimer += dt;
                if (!_isSharedSpace)
                {
                    float spinDeg = _highFiveFlashTimer * 78f;
                    float burstScale = 0.96f + 0.18f * Mathf.Sin(_highFiveFlashTimer * 8.0f);

                    if (highFiveArcBarTr != null)
                    {
                        SetActiveIfChanged(highFiveArcBarTr.gameObject, true);
                        Vector3 a = SimConstants.TwinSwitchAWorldPos + new Vector3(0f, 0.04f, 0f);
                        Vector3 b = SimConstants.TwinSwitchAWorldPos + new Vector3(0f, 0.16f, 0f);
                        float len = (b - a).magnitude;
                        float pulse = 0.011f + 0.004f * Mathf.Sin(_highFiveFlashTimer * 8f);
                        highFiveArcBarTr.position = (a + b) * 0.5f;
                        highFiveArcBarTr.rotation = Quaternion.identity;
                        highFiveArcBarTr.localScale = new Vector3(pulse, len * 0.50f, pulse);
                        if (highFiveArcRenderer != null && matSwitchActiveGold != null)
                            highFiveArcRenderer.sharedMaterial = matSwitchActiveGold;
                    }

                    if (highFiveBurstARoot != null)
                    {
                        highFiveBurstARoot.gameObject.SetActive(true);
                        highFiveBurstARoot.position = SimConstants.TwinSwitchAWorldPos + new Vector3(0f, 0.085f, 0f);
                        highFiveBurstARoot.localRotation = Quaternion.Euler(0f, 0f, spinDeg);
                        highFiveBurstARoot.localScale = Vector3.one * burstScale;
                    }
                    if (highFiveBurstBRoot != null)
                    {
                        highFiveBurstBRoot.gameObject.SetActive(true);
                        highFiveBurstBRoot.position = SimConstants.TwinSwitchBWorldPos + new Vector3(0f, 0.085f, 0f);
                        highFiveBurstBRoot.localRotation = Quaternion.Euler(0f, 0f, -spinDeg);
                        highFiveBurstBRoot.localScale = Vector3.one * burstScale;
                    }
                }
            }

            // Prominent live swinging Gold Bell celebration synced to High-Five contact (<= 4s climax!)
            if (_l24BellCelebrationTimer >= 0f)
            {
                _l24BellCelebrationTimer += dt;
                float ct = _l24BellCelebrationTimer;
                float swingDeg = Mathf.Sin(ct * 13.5f) * Mathf.Exp(-ct * 0.65f) * 48f;
                if (ct > L24BellCelebrationDuration)
                    swingDeg = Mathf.Sin(ct * 6.0f) * 10f; // Gentle luminous afterglow sway

                if (nowBellVisual.pendulumPivot != null)
                    nowBellVisual.pendulumPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);
                if (nowBellVisual.rootTr != null)
                {
                    float pop = ct < 0.65f
                        ? Mathf.Lerp(1.0f, 1.24f, Mathf.Sin((ct / 0.65f) * Mathf.PI * 0.5f))
                        : Mathf.Lerp(1.24f, 1.12f, Mathf.Clamp01((ct - 0.65f) / 1.2f));
                    nowBellVisual.rootTr.localScale = Vector3.one * pop;
                }
                Material bellMat = ct < 0.08f ? matSolvedFlashWhite : matBellGold;
                if (nowBellVisual.domeRenderer != null && bellMat != null && nowBellVisual.domeRenderer.sharedMaterial != bellMat)
                    nowBellVisual.domeRenderer.sharedMaterial = bellMat;
                if (nowBellVisual.clapperRenderer != null && matSolvedFlashWhite != null && nowBellVisual.clapperRenderer.sharedMaterial != matSolvedFlashWhite)
                    nowBellVisual.clapperRenderer.sharedMaterial = matSolvedFlashWhite;
            }
        }

        /// <summary>
        /// Drives the single-mesh sculpted translucent Past-Self Silhouette cleanly outside the chamber's left wall (0 B GC).
        /// </summary>
        private void UpdateGhostAvatarVisuals(float t)
        {
            if (pastSelfGhostRoot == null || pastSelfSilhouetteTr == null)
                return;

            if (!_pastSelfRecorder.SamplePlayback(t, out PlayerPoseSample s))
                return;

            // Clamp strictly outside chamber left wall (x <= -0.46) and clear of left menu panel (x >= -0.52)
            Vector3 clampedPos = new Vector3(
                Mathf.Clamp(s.headWorldPos.x, -0.52f, -0.46f),
                Mathf.Clamp(s.headWorldPos.y, 1.38f, 1.48f),
                Mathf.Clamp(s.headWorldPos.z, 1.02f, 1.12f));

            pastSelfGhostRoot.transform.position = clampedPos;
            pastSelfSilhouetteTr.localRotation = s.headWorldRot;
            float pulse = _l24HighFiveAchieved ? (1.02f + 0.03f * Mathf.Sin(t * 6.0f)) : 1.0f;
            pastSelfSilhouetteTr.localScale = Vector3.one * pulse;

            bool ghostPressingA = Vector3.Distance(s.reachHandWorldPos, SimConstants.TwinSwitchAWorldPos) < 0.25f;
            if (ghostPressingA && !_switchAPressedByGhost)
            {
                _switchAPressedByGhost = true;
                if (twinSwitchARenderer != null && matSwitchActiveGold != null)
                    twinSwitchARenderer.sharedMaterial = matSwitchActiveGold;
            }
        }

        private static void PlaceCapsuleBetween(Transform tr, Vector3 a, Vector3 b, float radius)
        {
            if (tr == null) return;
            Vector3 diff = b - a;
            float len = diff.magnitude;
            tr.position = (a + b) * 0.5f;
            if (len > 0.001f)
            {
                tr.rotation = Quaternion.FromToRotation(Vector3.up, diff / len);
                tr.localScale = new Vector3(radius, len * 0.52f, radius);
            }
            else
            {
                tr.localScale = Vector3.zero;
            }
        }

        // =========================================================================
        // Pinned Moment Boxes & Strict 0s-8s Spatial Alignment
        // =========================================================================
        public void TogglePinCollisionBead(int beadIndex)
        {
            if (beadIndex < 0 || beadIndex >= _snapshot.collisionCount)
                return;
            TogglePinAtTime(_snapshot.collisions[beadIndex].time);
        }

        public void TogglePinAtTime(float time)
        {
            time = Mathf.Clamp(time, 0f, SimConstants.TotalDuration);

            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
            {
                if (_pinnedTimes[i] >= 0f && Mathf.Abs(_pinnedTimes[i] - time) < 0.25f)
                {
                    ClearPinnedBox(i);
                    UpdateCollisionBeadVisuals();
                    audioController?.PlayPinPop();
                    return;
                }
            }

            int slot = -1;
            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
            {
                if (_pinnedTimes[i] < 0f)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0)
            {
                slot = _nextPinReplaceSlot;
                _nextPinReplaceSlot = (_nextPinReplaceSlot + 1) % SimConstants.MaxPinnedBoxes;
            }

            _pinnedBoxDetached[slot] = false;
            _pinnedTimes[slot] = time;
            RefreshPinnedBox(slot);
            UpdateCollisionBeadVisuals();
            audioController?.PlayPinPop();
        }

        private void ClearPinnedBox(int slot)
        {
            if (slot < 0 || slot >= SimConstants.MaxPinnedBoxes) return;
            _pinnedTimes[slot] = -1f;
            if (pinnedBoxes != null && slot < pinnedBoxes.Length && pinnedBoxes[slot].rootGo != null)
                pinnedBoxes[slot].rootGo.SetActive(false);
        }

        /// <summary>
        /// Enforces strict Space-as-Time horizontal bounds:
        /// - Tabletop: 1.20m rail [-0.60 .. +0.60], 2s at -0.30, 6s at +0.30, Freeze/Ending panels strictly inside [-0.60, +0.60].
        /// - Ch4 Room-Scale Walk: 3.00m rail [-1.50 .. +1.50], 2s at -0.75, 6s at +0.75, all 5 gallery moments inside [-1.50, +1.50].
        /// </summary>
        private void ConfigureStageScaleForLevel(LevelSpec level)
        {
            bool roomScale = !_isSharedSpace && level != null && level.isRoomScaleWalk;
            _activeRailHalfLength = roomScale
                ? SimConstants.WalkIntoTimeRailHalfLength
                : SimConstants.TimeRailHalfLength;
            float fullLen = _activeRailHalfLength * 2f;

            if (railBarTr != null)
                railBarTr.localScale = new Vector3(fullLen, 0.012f, 0.024f);
            if (railGlowLineTr != null)
                railGlowLineTr.localScale = new Vector3(fullLen, 0.004f, 0.008f);

            if (railTickMarks != null)
            {
                for (int i = 0; i < railTickMarks.Length; ++i)
                {
                    float t = i * 2.0f;
                    float x = TimeToRailLocalX(t);
                    if (railTickMarks[i] != null)
                        railTickMarks[i].localPosition = new Vector3(x, -0.012f, 0f);
                    if (railTickLabels != null && i < railTickLabels.Length && railTickLabels[i] != null)
                        railTickLabels[i].localPosition = new Vector3(x, -0.038f, -0.008f);
                }
            }

            bool finaleGhost = !_isSharedSpace && level != null && level.isPastSelfFinale;

            if (endingBoxRoot != null && !_endingPanelDetached)
            {
                // Keep Ending/Codex Box cleanly inside the 90-degree camera FOV AND inside [0s, 8s]!
                float endX = finaleGhost ? 0.74f : (roomScale ? 0.66f : SimConstants.EndingBoxCenter.x);
                float endY = roomScale ? 1.32f : SimConstants.EndingBoxCenter.y;
                float endZ = finaleGhost ? 1.16f : (roomScale ? 1.06f : SimConstants.EndingBoxCenter.z);
                endingBoxRoot.position = new Vector3(endX, endY, endZ);
            }
            if (controlsRoot != null && !_freezePanelDetached)
            {
                // On L24, sit cleanly to the left & slightly lower than Past-Self Silhouette (-0.49m) with >= 4.5 deg angular air gap!
                float ctrlX = finaleGhost ? -0.86f : (roomScale ? -0.66f : SimConstants.ControlsPanelCenter.x);
                float ctrlY = finaleGhost ? 1.24f : (roomScale ? 1.32f : SimConstants.ControlsPanelCenter.y);
                float ctrlZ = finaleGhost ? 1.12f : (roomScale ? 1.06f : SimConstants.ControlsPanelCenter.z);
                controlsRoot.position = new Vector3(ctrlX, ctrlY, ctrlZ);
            }

            bool showWalkGalleryBoxes = roomScale && !finaleGhost;
            if (walkGalleryPastBox.rootGo != null)
            {
                walkGalleryPastBox.rootGo.SetActive(showWalkGalleryBoxes);
                if (showWalkGalleryBoxes)
                {
                    // Framed cleanly inside 90-deg FOV and inside [0s, 8s]
                    walkGalleryPastBox.rootTr.position = new Vector3(-0.68f, SimConstants.PinnedBoxWalkY, 1.04f);
                }
            }

            if (showWalkGalleryBoxes)
            {
                _pinnedTimes[0] = 2.0f;
                _pinnedTimes[1] = 6.0f;
            }
            else if (finaleGhost)
            {
                // Keep L24 flanking spotlight clean & uncropped for Past-Self Ghost + Twin Switch A/B starbursts!
                for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
                    ClearPinnedBox(i);
            }
        }

        private void UpdateJellyScaleAnimation(float dt)
        {
            if (jellyBodyScaleRoot == null) return;

            LevelSpec level = CurrentLevel;
            float baseStretchX = 1.0f;
            if (level != null && level.usesTimeStretch)
            {
                if (_currentEdit.timeStretchFactor <= 1.0f)
                {
                    float uSlow = Mathf.InverseLerp(1.0f, 0.25f, _currentEdit.timeStretchFactor);
                    baseStretchX = Mathf.Lerp(1.0f, 1.18f, uSlow);
                }
                else
                {
                    float uFast = Mathf.InverseLerp(1.0f, 2.0f, _currentEdit.timeStretchFactor);
                    baseStretchX = Mathf.Lerp(1.0f, 0.86f, uFast);
                }
            }

            if (_wobbleTimer >= 0f)
            {
                _wobbleTimer += dt;
                if (_wobbleTimer >= WobbleDuration)
                {
                    _wobbleTimer = -1f;
                    jellyBodyScaleRoot.localScale = new Vector3(baseStretchX, 1f, 1f);
                }
                else
                {
                    float u = _wobbleTimer / WobbleDuration;
                    float bounce = Mathf.Sin(u * Mathf.PI * 3.0f) * Mathf.Exp(-u * 4.2f) * 0.085f;
                    jellyBodyScaleRoot.localScale = new Vector3(
                        baseStretchX * (1f + bounce),
                        1f - bounce * 0.85f,
                        1f + bounce * 0.70f);
                }
            }
            else
            {
                jellyBodyScaleRoot.localScale = new Vector3(baseStretchX, 1f, 1f);
            }
        }

        private void EmitNudgeTelemetry(LevelSpec level, double recalcMs)
        {
            OnCausalNudgeCompleted?.Invoke(new CausalNudgeTelemetry
            {
                levelId = level.levelId,
                recalcMs = recalcMs,
                endingBefore = _endingBeforePendingNudge,
                endingAfter = _snapshot.goalReached,
                endingType = _snapshot.endingType,
                collisionCount = _snapshot.collisionCount,
                activeCapsuleCount = _activeCapsuleCount,
                ghostCapsuleCount = _activeGhostCapsuleCount,
                postLoadInstantiateCount = PostLoadInstantiateCount,
                resumeStep = _engine != null ? _engine.LastResumeStep : 0,
                codexUnlocked = _codex != null ? _codex.UnlockedEndingCount : 0,
                goldBellCount = _codex != null ? _codex.GoldBellCount : 0
            });
        }

        private void TriggerJellyWobble() => _wobbleTimer = 0f;
        private void TriggerEndingBounce() => _endingBounceTimer = 0f;

        private void BindLevelVisualSlots(LevelSpec level)
        {
            DeactivatePropPools(nowBoxProps, nowSphereProps, nowCylinderProps);
            DeactivatePropPools(endingBoxProps, endingSphereProps, endingCylinderProps);

            _heroCount = 0;
            int boxIdx = 0;
            int sphereIdx = 0;
            int cylIdx = 0;

            for (int i = 0; i < level.bodies.Length && i < SimConstants.MaxBodies; ++i)
            {
                BodySpec spec = level.bodies[i];
                _bodyVisualShape[i] = spec.shape;

                bool isGoalBell = (i == level.goalBodyIndex);
                int slotIndex;
                PropPoolSlot nowSlot;
                PropPoolSlot endSlot;

                switch (spec.shape)
                {
                    case BodyShape.Sphere:
                        slotIndex = sphereIdx++;
                        nowSlot = nowSphereProps[slotIndex];
                        endSlot = endingSphereProps[slotIndex];
                        break;
                    case BodyShape.Cylinder:
                        slotIndex = cylIdx++;
                        nowSlot = nowCylinderProps[slotIndex];
                        endSlot = endingCylinderProps[slotIndex];
                        break;
                    default:
                        slotIndex = boxIdx++;
                        nowSlot = nowBoxProps[slotIndex];
                        endSlot = endingBoxProps[slotIndex];
                        break;
                }

                _bodyToVisualSlot[i] = slotIndex;

                if (isGoalBell)
                {
                    PositionBellAssembly(nowBellVisual, spec.initialLocalPos, 1.0f);
                    PositionBellAssembly(endingBellVisual, spec.initialLocalPos * SimConstants.EndingBoxScale, SimConstants.EndingBoxScale);
                }
                else
                {
                    Material propMat = SelectPropMaterial(spec.role, false, level.isPastSelfFinale, i);
                    // Hide the generic dark StaticFloor box on Now Stage so the custom ChapterFloor_{0..3} deck shines unobstructed!
                    if (spec.role == BodyRole.StaticFloor)
                    {
                        if (nowSlot.go != null) nowSlot.go.SetActive(false);
                    }
                    else
                    {
                        ConfigurePropSlot(nowSlot, spec.size, propMat, enableInteractable: spec.isEditable, bodyIndex: i);
                    }
                    ConfigurePropSlot(endSlot, spec.size * SimConstants.EndingBoxScale, propMat, enableInteractable: false, bodyIndex: i);
                }

                if (spec.isHero && _heroCount < SimConstants.MaxHeroBodies)
                {
                    _heroBodyIndices[_heroCount++] = i;
                }
            }
        }

        private void PositionBellAssembly(BellAssemblyVisual bell, Vector3 localPos, float scale)
        {
            if (bell.rootGo == null) return;
            bell.rootGo.SetActive(true);
            bell.rootTr.localPosition = new Vector3(localPos.x, SimConstants.NowStageFloorLocalY * scale, localPos.z);
            bell.rootTr.localRotation = Quaternion.identity;
            bell.rootTr.localScale = Vector3.one * scale;
            if (bell.pendulumPivot != null)
                bell.pendulumPivot.localRotation = Quaternion.identity;
            if (bell.domeRenderer != null && matBellGold != null)
                bell.domeRenderer.sharedMaterial = matBellGold;
            if (bell.clapperRenderer != null && matBellGold != null)
                bell.clapperRenderer.sharedMaterial = matBellGold;
        }

        private void ConfigurePropSlot(PropPoolSlot slot, Vector3 size, Material sharedMat, bool enableInteractable, int bodyIndex)
        {
            if (slot.go == null) return;
            slot.go.SetActive(true);
            slot.tr.localScale = size;
            if (slot.renderer != null && sharedMat != null)
                slot.renderer.sharedMaterial = sharedMat;
            if (slot.collider != null)
                slot.collider.enabled = enableInteractable;
            if (slot.interactable != null)
            {
                slot.interactable.enabled = enableInteractable;
                slot.interactable.kind = InteractableKind.EditableProp;
                slot.interactable.slotIndex = bodyIndex;
            }
        }

        private void DeactivatePropPools(PropPoolSlot[] boxes, PropPoolSlot[] spheres, PropPoolSlot[] cyls)
        {
            DeactivatePoolArray(boxes);
            DeactivatePoolArray(spheres);
            DeactivatePoolArray(cyls);
        }

        private static void DeactivatePoolArray(PropPoolSlot[] pool)
        {
            if (pool == null) return;
            for (int i = 0; i < pool.Length; ++i)
                if (pool[i].go != null) pool[i].go.SetActive(false);
        }

        private Material SelectPropMaterial(BodyRole role, bool goalSolved, bool isFinaleCeremony = false, int bodyIndex = 0)
        {
            switch (role)
            {
                case BodyRole.StaticFloor:
                    return matStageBase;
                case BodyRole.StaticObstacle:
                    return matPropWalnut != null ? matPropWalnut : matStageBase;
                case BodyRole.EditableDomino:
                case BodyRole.EditableWedge:
                case BodyRole.EditableRamp:
                case BodyRole.PortalGoldEntry:
                case BodyRole.TwinSwitchA:
                    return matPropEditable; // Gold (#FF9F1C) = Cause / Past
                case BodyRole.EditableStretchHandle:
                case BodyRole.PortalCyanEditable:
                case BodyRole.TimeStretchGate:
                case BodyRole.TwinSwitchB:
                    return matPortalCyan;   // Cyan (#0EA5E9) = Time / Future
                case BodyRole.ParadoxNode:
                    return matParadoxMagenta != null ? matParadoxMagenta : matFailCoral;
                case BodyRole.Marble:
                case BodyRole.LoopEchoMarble:
                    if (isFinaleCeremony)
                        return role == BodyRole.LoopEchoMarble ? matSwitchActiveGold : matPortalCyan;
                    return timeBucketMaterials != null && timeBucketMaterials.Length > 13
                        ? timeBucketMaterials[13]
                        : matPortalCyan;
                case BodyRole.GoalBell:
                    return goalSolved ? matSolvedMint : matBellGold;
                case BodyRole.Domino:
                    if (isFinaleCeremony)
                        return (bodyIndex % 2 == 0) ? matBellGold : matPortalCyan;
                    return matPropDomino;
                default:
                    return matPropDomino;
            }
        }

        private void ApplyAllVisualsFromSnapshot()
        {
            UpdateNowStagePropsAtTime(_currentTime);
            UpdateDustMotesAtTime(_currentTime);
            UpdateNowSliceAndRail(_currentTime);
            UpdateEndingBoxFromSnapshot();
            UpdateCollisionBeadVisuals();
            RebuildWorldlineGeometryUpToStep(_snapshot.simulatedSteps);
            UpdateWorldlineMaterials(rippleActive: false, rippleCutoffBucket: SimConstants.TimeBucketCount - 1);
            UpdateAnalyticGhostArc(CurrentLevel, _currentEdit);
            RefreshAllPinnedBoxes();
            RefreshHudLabels(force: true);
        }

        private void ApplyImmediateEditablePreview(LevelSpec level)
        {
            int idx = level.editableBodyIndex;
            if (idx < 0 || idx >= level.bodies.Length) return;

            BodySpec spec = level.bodies[idx];
            PropPoolSlot slot = GetPoolSlot(nowBoxProps, nowSphereProps, nowCylinderProps, idx);
            if (slot.tr == null) return;

            slot.tr.localPosition = spec.initialLocalPos + _currentEdit.positionOffset;
            slot.tr.localRotation = Quaternion.Euler(spec.initialLocalEuler + _currentEdit.eulerOffset);
            // Live 0-GC, 0-PhysX analytic Ghost Trajectory Arc preview during interactive drag!
            UpdateAnalyticGhostArc(level, _currentEdit);
        }

        /// <summary>
        /// Instantaneous O(1) pose application from the preallocated PoseTimelineTable (0 B GC!).
        /// </summary>
        private void UpdateNowStagePropsAtTime(float time)
        {
            LevelSpec level = CurrentLevel;
            if (level == null || _poseTable.BakedKeyframes <= 0) return;

            bool bellRungNow = _snapshot.goalReached && time >= _snapshot.goalReachedTime;

            for (int i = 0; i < _snapshot.bodyCount; ++i)
            {
                if (i == level.goalBodyIndex)
                {
                    UpdateNowBellSwingAndFlash(bellRungNow, time - _snapshot.goalReachedTime);
                    continue;
                }

                if (level.usesCausalLoop && i == level.loopEchoMarbleIndex)
                {
                    PropPoolSlot echoSlot = GetPoolSlot(nowBoxProps, nowSphereProps, nowCylinderProps, i);
                    bool echoVisible = _snapshot.loopClosed && !_snapshot.paradoxTriggered && time >= level.loopEmitTime;
                    if (echoSlot.go != null) echoSlot.go.SetActive(echoVisible);
                    if (!echoVisible) continue;
                }

                _poseTable.SampleSlot(PoseTimelineTable.BodySlotBase + i, time, out Vector3 pos, out Quaternion rot);
                PropPoolSlot slot = GetPoolSlot(nowBoxProps, nowSphereProps, nowCylinderProps, i);
                if (slot.tr != null)
                {
                    BodySpec spec = level.bodies[i];
                    bool fallenOffStage = !spec.isKinematic &&
                        (pos.y < -0.235f || Mathf.Abs(pos.x) > 0.34f || Mathf.Abs(pos.z) > 0.25f);
                    slot.tr.localPosition = fallenOffStage ? new Vector3(pos.x, -0.235f, pos.z) : pos;
                    slot.tr.localRotation = rot;
                    slot.tr.localScale = fallenOffStage ? Vector3.zero : spec.size;
                }
            }

            if (contactShadowDiscs != null)
            {
                bool allowShadows = !_isSharedSpace && _adaptiveTier < 2;
                int activeShadows = allowShadows ? Mathf.Min(_poseTable.ActiveShadowCount, contactShadowDiscs.Length) : 0;
                for (int s = 0; s < activeShadows; ++s)
                {
                    Transform disc = contactShadowDiscs[s];
                    if (disc == null) continue;
                    _poseTable.SampleShadow(s, time, out Vector3 sPos, out float rad);
                    bool vis = rad > 0.001f;
                    SetActiveIfChanged(disc.gameObject, vis);
                    if (vis)
                    {
                        disc.localPosition = sPos;
                        disc.localScale = new Vector3(rad, rad, 1f);
                    }
                    else
                    {
                        disc.localScale = Vector3.zero;
                    }
                }
                for (int s = activeShadows; s < contactShadowDiscs.Length; ++s)
                {
                    Transform disc = contactShadowDiscs[s];
                    if (disc == null) continue;
                    disc.localScale = Vector3.zero;
                    SetActiveIfChanged(disc.gameObject, false);
                }
            }
        }

        private void UpdateNowBellSwingAndFlash(bool rung, float sinceHit)
        {
            if (nowBellVisual.pendulumPivot == null) return;
            // During L24 High-Five live celebration, TickL24PastSelfSystem drives the prominent real-time Gold Bell climax!
            if (_l24BellCelebrationTimer >= 0f) return;

            if (!rung || sinceHit < 0f)
            {
                nowBellVisual.pendulumPivot.localRotation = Quaternion.identity;
                if (nowBellVisual.domeRenderer != null) nowBellVisual.domeRenderer.sharedMaterial = matBellGold;
                if (nowBellVisual.clapperRenderer != null) nowBellVisual.clapperRenderer.sharedMaterial = matBellGold;
                return;
            }

            float swingDeg = Mathf.Sin(sinceHit * 15.0f) * Mathf.Exp(-sinceHit * 1.35f) * 44f;
            nowBellVisual.pendulumPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);

            Material bellMat = sinceHit < 0.07f ? matSolvedFlashWhite : matBellGold;
            if (nowBellVisual.domeRenderer != null && bellMat != null && nowBellVisual.domeRenderer.sharedMaterial != bellMat)
                nowBellVisual.domeRenderer.sharedMaterial = bellMat;
            if (nowBellVisual.clapperRenderer != null && matSolvedFlashWhite != null && nowBellVisual.clapperRenderer.sharedMaterial != matSolvedFlashWhite)
                nowBellVisual.clapperRenderer.sharedMaterial = matSolvedFlashWhite;
        }

        private void UpdateEndingBellSwingAndFlash(float elapsedRing)
        {
            if (endingBellVisual.pendulumPivot == null) return;

            if (_snapshot.endingType == EndingType.Paradox)
            {
                float jitter = Mathf.Sin(elapsedRing * 24f) * 14f;
                endingBellVisual.pendulumPivot.localRotation = Quaternion.Euler(0f, 0f, jitter);
                if (endingBellVisual.domeRenderer != null) endingBellVisual.domeRenderer.sharedMaterial = matParadoxMagenta;
                if (endingBellVisual.clapperRenderer != null) endingBellVisual.clapperRenderer.sharedMaterial = matParadoxMagenta;
                return;
            }

            if (!_snapshot.goalReached)
            {
                endingBellVisual.pendulumPivot.localRotation = Quaternion.identity;
                if (endingBellVisual.domeRenderer != null) endingBellVisual.domeRenderer.sharedMaterial = matBellGold;
                if (endingBellVisual.clapperRenderer != null) endingBellVisual.clapperRenderer.sharedMaterial = matFailCoral;
                return;
            }

            float swingDeg = Mathf.Sin(elapsedRing * 14.0f) * Mathf.Exp(-elapsedRing * 0.9f) * 38f;
            endingBellVisual.pendulumPivot.localRotation = Quaternion.Euler(0f, 0f, swingDeg);

            bool flash = elapsedRing < 0.08f;
            Material bellMat = flash ? matSolvedFlashWhite : matBellGold;
            if (endingBellVisual.domeRenderer != null && bellMat != null && endingBellVisual.domeRenderer.sharedMaterial != bellMat)
                endingBellVisual.domeRenderer.sharedMaterial = bellMat;
            if (endingBellVisual.clapperRenderer != null && matSolvedFlashWhite != null && endingBellVisual.clapperRenderer.sharedMaterial != matSolvedFlashWhite)
                endingBellVisual.clapperRenderer.sharedMaterial = matSolvedFlashWhite;
        }

        private void UpdateEndingBoxFromSnapshot()
        {
            LevelSpec level = CurrentLevel;
            if (level == null || _poseTable.BakedKeyframes <= 0) return;

            int finalKey = _poseTable.BakedKeyframes - 1;
            EndingType ending = _snapshot.endingType;
            bool solved = ending == EndingType.Bell;

            for (int i = 0; i < _snapshot.bodyCount; ++i)
            {
                if (i == level.goalBodyIndex) continue;

                if (level.usesCausalLoop && i == level.loopEchoMarbleIndex)
                {
                    PropPoolSlot eSlot = GetPoolSlot(endingBoxProps, endingSphereProps, endingCylinderProps, i);
                    bool showEcho = _snapshot.loopClosed && !_snapshot.paradoxTriggered;
                    if (eSlot.go != null) eSlot.go.SetActive(showEcho);
                    if (!showEcho) continue;
                }

                CompactPose pose = _poseTable.GetBodyPoseAtKeyframe(finalKey, i);
                PropPoolSlot slot = GetPoolSlot(endingBoxProps, endingSphereProps, endingCylinderProps, i);
                if (slot.tr != null)
                {
                    BodySpec spec = level.bodies[i];
                    bool fallenOffStage = !spec.isKinematic &&
                        (pose.localPos.y < -0.235f || Mathf.Abs(pose.localPos.x) > 0.34f || Mathf.Abs(pose.localPos.z) > 0.25f);
                    slot.tr.localPosition = pose.localPos * SimConstants.EndingBoxScale;
                    slot.tr.localRotation = pose.localRot;
                    slot.tr.localScale = fallenOffStage ? Vector3.zero : spec.size * SimConstants.EndingBoxScale;
                }
            }

            Material frameMat = ending == EndingType.Paradox
                ? matParadoxMagenta
                : (solved ? matSolvedMint : matFailCoral);

            if (endingFrameRenderers != null)
            {
                for (int i = 0; i < endingFrameRenderers.Length; ++i)
                    if (endingFrameRenderers[i] != null) endingFrameRenderers[i].sharedMaterial = frameMat;
            }

            UpdateEndingBellSwingAndFlash(solved || ending == EndingType.Paradox
                ? (_endingBellRingTimer >= 0f ? _endingBellRingTimer : 0.20f)
                : 0f);

            if (btnNextLevelGo != null)
                btnNextLevelGo.SetActive(solved);
        }

        private void RefreshAllPinnedBoxes()
        {
            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
            {
                if (_pinnedTimes[i] >= 0f)
                    RefreshPinnedBox(i);
            }

            LevelSpec level = CurrentLevel;
            if (level != null && level.isRoomScaleWalk && walkGalleryPastBox.rootGo != null)
            {
                PopulateMiniatureBox(walkGalleryPastBox, 0.0f);
            }
        }

        private void RefreshPinnedBox(int slotIdx)
        {
            if (pinnedBoxes == null || slotIdx < 0 || slotIdx >= pinnedBoxes.Length)
                return;

            PinnedBoxVisual box = pinnedBoxes[slotIdx];
            float t = _pinnedTimes[slotIdx];
            if (t < 0f || box.rootGo == null)
                return;

            LevelSpec level = CurrentLevel;
            if (level == null) return;

            box.rootGo.SetActive(true);
            if (!_pinnedBoxDetached[slotIdx])
            {
                // Strictly inside [x(0s), x(8s)] horizontal span AND inside 90-degree camera FOV!
                float railX = TimeToRailLocalX(t);
                float maxVisX = level.isRoomScaleWalk ? 0.64f : (_activeRailHalfLength - (SimConstants.PinnedBoxWidth * 0.5f + 0.01f));
                float clampedX = Mathf.Clamp(railX, -maxVisX, maxVisX);
                float y = level.isRoomScaleWalk ? SimConstants.PinnedBoxWalkY : SimConstants.PinnedBoxY;
                float z = level.isRoomScaleWalk ? 1.04f : SimConstants.PinnedBoxZ;
                box.rootTr.position = new Vector3(clampedX, y, z);
            }

            PopulateMiniatureBox(box, t);
        }

        private void PopulateMiniatureBox(PinnedBoxVisual box, float t)
        {
            LevelSpec level = CurrentLevel;
            if (level == null || box.rootGo == null) return;

            DeactivatePropPools(box.boxProps, box.sphereProps, box.cylinderProps);

            int bIdx = 0, sIdx = 0, cIdx = 0;
            bool bellRung = _snapshot.goalReached && t >= _snapshot.goalReachedTime;

            for (int i = 0; i < _snapshot.bodyCount; ++i)
            {
                if (level.usesCausalLoop && i == level.loopEchoMarbleIndex &&
                    (!_snapshot.loopClosed || _snapshot.paradoxTriggered || t < level.loopEmitTime))
                {
                    continue;
                }

                BodySpec spec = level.bodies[i];
                PropPoolSlot mini;
                if (spec.shape == BodyShape.Sphere)
                {
                    if (box.sphereProps == null || sIdx >= box.sphereProps.Length) continue;
                    mini = box.sphereProps[sIdx++];
                }
                else if (spec.shape == BodyShape.Cylinder)
                {
                    if (box.cylinderProps == null || cIdx >= box.cylinderProps.Length) continue;
                    mini = box.cylinderProps[cIdx++];
                }
                else
                {
                    if (box.boxProps == null || bIdx >= box.boxProps.Length) continue;
                    mini = box.boxProps[bIdx++];
                }

                _poseTable.SampleSlot(PoseTimelineTable.BodySlotBase + i, t, out Vector3 pos, out Quaternion rot);
                if (mini.go != null)
                {
                    bool fallenOffStage = !spec.isKinematic &&
                        (pos.y < -0.235f || Mathf.Abs(pos.x) > 0.34f || Mathf.Abs(pos.z) > 0.25f);
                    mini.go.SetActive(!fallenOffStage);
                    mini.tr.localPosition = pos * SimConstants.PinnedBoxScale;
                    mini.tr.localRotation = rot;
                    mini.tr.localScale = fallenOffStage ? Vector3.zero : spec.size * SimConstants.PinnedBoxScale;
                    if (mini.renderer != null)
                        mini.renderer.sharedMaterial = SelectPropMaterial(spec.role, bellRung, level.isPastSelfFinale, i);
                }
            }

            if (box.labelText != null)
            {
                int tenths = Mathf.Clamp(Mathf.RoundToInt(t * 10f), 0, 80);
                box.labelText.Text = "t=" + _cachedTimeTenths[tenths] + "s";
            }
        }

        private void UpdateCollisionBeadVisuals()
        {
            if (collisionBeads == null) return;

            Material goldBeadMat = matPropEditable != null ? matPropEditable : timeBucketMaterials[2];
            Material pinnedBeadMat = matSolvedFlashWhite != null ? matSolvedFlashWhite : timeBucketMaterials[8];

            int count = Mathf.Min(_snapshot.collisionCount, collisionBeads.Length);
            for (int i = 0; i < collisionBeads.Length; ++i)
            {
                CollisionBeadSlot bead = collisionBeads[i];
                if (bead.go == null) continue;

                if (i < count)
                {
                    float t = _snapshot.collisions[i].time;
                    float x = TimeToRailLocalX(t);
                    bool isPinned = IsTimePinned(t);

                    bead.go.SetActive(true);
                    bead.tr.localPosition = new Vector3(x, isPinned ? 0.036f : 0.018f, 0f);
                    float scale = isPinned ? 0.026f : 0.019f;
                    bead.tr.localScale = new Vector3(scale, scale, scale);
                    if (bead.renderer != null)
                        bead.renderer.sharedMaterial = isPinned ? pinnedBeadMat : goldBeadMat;
                    if (bead.interactable != null)
                    {
                        bead.interactable.kind = InteractableKind.CollisionBead;
                        bead.interactable.slotIndex = i;
                    }
                }
                else
                {
                    bead.go.SetActive(false);
                }
            }
        }

        private bool IsTimePinned(float t)
        {
            for (int i = 0; i < SimConstants.MaxPinnedBoxes; ++i)
                if (_pinnedTimes[i] >= 0f && Mathf.Abs(_pinnedTimes[i] - t) < 0.25f) return true;
            return false;
        }

        private void UpdateNowSliceAndRail(float time)
        {
            float u = Mathf.Clamp01(time / SimConstants.TotalDuration);
            float railX = TimeToRailLocalX(time);

            if (scrubberBeadTr != null)
                scrubberBeadTr.localPosition = new Vector3(railX, 0f, 0f);

            float sliceLocalX = Mathf.Lerp(-0.285f, 0.285f, u);
            if (nowSliceTr != null)
                nowSliceTr.localPosition = new Vector3(sliceLocalX, 0.01f, 0f);

            if (tetherSegments == null || tetherSegments.Length == 0 || timeRailRoot == null || nowStageRoot == null)
                return;

            Vector3 startWorld = timeRailRoot.TransformPoint(new Vector3(railX, 0.020f, 0f));
            Vector3 endWorld = nowStageRoot.TransformPoint(new Vector3(sliceLocalX, -0.235f, 0f));
            Vector3 midCtrl = Vector3.Lerp(startWorld, endWorld, 0.5f) + new Vector3(0f, -0.035f, -0.020f);

            int segCount = tetherSegments.Length;
            Vector3 prev = startWorld;
            for (int i = 0; i < segCount; ++i)
            {
                float frac = (i + 1) / (float)segCount;
                float inv = 1f - frac;
                Vector3 next = inv * inv * startWorld + 2f * inv * frac * midCtrl + frac * frac * endWorld;

                Transform seg = tetherSegments[i];
                if (seg != null)
                {
                    Vector3 diff = next - prev;
                    float len = diff.magnitude;
                    seg.position = (prev + next) * 0.5f;
                    if (len > 0.0001f)
                    {
                        seg.rotation = Quaternion.FromToRotation(Vector3.up, diff / len);
                        seg.localScale = new Vector3(0.0058f, len * 0.55f, 0.0058f);
                    }
                    else
                    {
                        seg.localScale = Vector3.zero;
                    }
                }
                prev = next;
            }
        }

        private void InitAndBakeDustMotes()
        {
            int count = dustMotes != null ? dustMotes.Length : 0;
            var basePos = new Vector3[count];
            var freq = new Vector3[count];
            var phase = new Vector3[count];
            var amp = new Vector3[count];

            int[] dustBucketIndices = { 0, 2, 4, 7, 9, 11, 13, 15 };
            var rng = new System.Random(20260630);
            for (int i = 0; i < count; ++i)
            {
                float x = (float)(rng.NextDouble() * 0.52 - 0.26);
                float y = (float)(rng.NextDouble() * 0.38 - 0.16);
                float z = (float)(rng.NextDouble() * 0.32 - 0.16);
                basePos[i] = new Vector3(x, y, z);
                freq[i] = new Vector3(
                    (float)(0.45 + rng.NextDouble() * 0.85),
                    (float)(0.35 + rng.NextDouble() * 0.70),
                    (float)(0.40 + rng.NextDouble() * 0.80));
                phase[i] = new Vector3(
                    (float)(rng.NextDouble() * Math.PI * 2.0),
                    (float)(rng.NextDouble() * Math.PI * 2.0),
                    (float)(rng.NextDouble() * Math.PI * 2.0));
                amp[i] = new Vector3(
                    (float)(0.015 + rng.NextDouble() * 0.020),
                    (float)(0.013 + rng.NextDouble() * 0.018),
                    (float)(0.013 + rng.NextDouble() * 0.018));

                if (dustMoteRenderers != null && i < dustMoteRenderers.Length && dustMoteRenderers[i] != null &&
                    timeBucketMaterials != null && timeBucketMaterials.Length >= SimConstants.TimeBucketCount)
                {
                    float uX = Mathf.InverseLerp(-0.26f, 0.26f, x);
                    int band = Mathf.Clamp(Mathf.FloorToInt(uX * 8f), 0, 7);
                    dustMoteRenderers[i].sharedMaterial = timeBucketMaterials[dustBucketIndices[band]];
                }
            }

            _poseTable.BakeDustMotes(basePos, freq, phase, amp);
        }

        private void UpdateDustMotesAtTime(float t)
        {
            if (dustMotes == null || _isSharedSpace || _adaptiveTier > 0) return;
            int count = Mathf.Min(dustMotes.Length, SimConstants.DustMoteCount);
            for (int i = 0; i < count; ++i)
            {
                Transform mote = dustMotes[i];
                if (mote == null) continue;
                _poseTable.SampleSlot(PoseTimelineTable.DustSlotBase + i, t, out Vector3 p, out Quaternion r);
                mote.localPosition = p;
                mote.localRotation = r;
            }
        }

        public double MeasureWorldlineUpdateMs()
        {
            var sw = Stopwatch.StartNew();
            RebuildWorldlineGeometryUpToStep(_snapshot.simulatedSteps);
            UpdateWorldlineMaterials(rippleActive: false, rippleCutoffBucket: SimConstants.TimeBucketCount - 1);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }

        private static bool IsWorldlineSegmentInJellyBounds(Vector3 a, Vector3 b, float dist, float minDist)
        {
            if (dist < minDist || dist > 0.30f) return false;
            // Strictly clip to the hero jelly volume so bodies rolling off the floor edge or teleporting
            // never draw stray vertical streaks below the stage or rail!
            if (a.y < -0.215f || b.y < -0.215f || a.y > 0.27f || b.y > 0.27f) return false;
            if (Mathf.Abs(a.x) > 0.31f || Mathf.Abs(b.x) > 0.31f) return false;
            if (Mathf.Abs(a.z) > 0.22f || Mathf.Abs(b.z) > 0.22f) return false;
            return true;
        }

        private void RebuildWorldlineGeometryUpToStep(int maxSimulatedStep)
        {
            if (worldlineCapsules == null || worldlineCapsules.Length == 0 || _heroCount <= 0)
                return;

            LevelSpec level = CurrentLevel;
            bool drawLoopArc = level != null && level.usesCausalLoop && _snapshot.loopClosed;
            int reservedArcCapsules = drawLoopArc ? 10 : 0;
            int liveMaxIdx = Mathf.Min(SimConstants.LiveWorldlineBudget, worldlineCapsules.Length);
            int trajectoryBudget = Mathf.Max(0, liveMaxIdx - reservedArcCapsules);

            int segsPerHero = Mathf.Min(24, trajectoryBudget / Mathf.Max(1, _heroCount));
            int stepStride = Mathf.Max(1, SimConstants.StepCount / Mathf.Max(1, segsPerHero));
            int capIdx = 0;
            _activeCapsuleCount = 0;

            for (int h = 0; h < _heroCount; ++h)
            {
                int bodyIdx = _heroBodyIndices[h];
                for (int s = 0; s < segsPerHero && capIdx < trajectoryBudget; ++s)
                {
                    int stepA = s * stepStride;
                    int stepB = Mathf.Min(stepA + stepStride, SimConstants.StepCount - 1);
                    MeshRenderer mr = worldlineCapsules[capIdx];
                    _capsuleIsLoopArc[capIdx] = false;
                    _capsuleIsGhost[capIdx] = false;

                    if (stepB >= maxSimulatedStep || mr == null)
                    {
                        _capsuleVisible[capIdx] = false;
                        if (mr != null)
                        {
                            mr.transform.localScale = Vector3.zero;
                            SetActiveIfChanged(mr.gameObject, false);
                        }
                        capIdx++;
                        continue;
                    }

                    if (level != null && level.usesCausalLoop && bodyIdx == level.loopEchoMarbleIndex)
                    {
                        float tA = stepA * SimConstants.FixedDt;
                        if (!_snapshot.loopClosed || _snapshot.paradoxTriggered || tA < level.loopEmitTime)
                        {
                            _capsuleVisible[capIdx] = false;
                            mr.transform.localScale = Vector3.zero;
                            SetActiveIfChanged(mr.gameObject, false);
                            capIdx++;
                            continue;
                        }
                    }

                    Vector3 posA = _snapshot.GetPose(stepA, bodyIdx).localPos;
                    Vector3 posB = _snapshot.GetPose(stepB, bodyIdx).localPos;
                    Vector3 delta = posB - posA;
                    float dist = delta.magnitude;

                    float midTime = (stepA + stepB) * 0.5f * SimConstants.FixedDt;
                    _capsuleTimestamps[capIdx] = midTime;

                    if (IsWorldlineSegmentInJellyBounds(posA, posB, dist, 0.0020f))
                    {
                        Vector3 mid = (posA + posB) * 0.5f;
                        Quaternion rot = Quaternion.FromToRotation(Vector3.up, delta / dist);
                        Vector3 scl = new Vector3(0.0065f, Mathf.Max(0.0025f, dist * 0.58f), 0.0065f);

                        _capsuleVisible[capIdx] = true;
                        _capsuleBasePos[capIdx] = mid;

                        SetActiveIfChanged(mr.gameObject, true);
                        Transform tr = mr.transform;
                        tr.localPosition = mid;
                        tr.localRotation = rot;
                        tr.localScale = scl;
                        _activeCapsuleCount++;
                    }
                    else
                    {
                        _capsuleVisible[capIdx] = false;
                        mr.transform.localScale = Vector3.zero;
                        SetActiveIfChanged(mr.gameObject, false);
                    }

                    capIdx++;
                }
            }

            for (int i = capIdx; i < trajectoryBudget; ++i)
            {
                _capsuleVisible[i] = false;
                _capsuleIsLoopArc[i] = false;
                _capsuleIsGhost[i] = false;
                if (worldlineCapsules[i] != null)
                {
                    worldlineCapsules[i].transform.localScale = Vector3.zero;
                    SetActiveIfChanged(worldlineCapsules[i].gameObject, false);
                }
            }

            if (drawLoopArc)
            {
                Vector3 pStart = _snapshot.loopCapturePos;
                Vector3 pEnd = _snapshot.loopEmitPos;
                // Raised +3cm arch apex (mid + 0.5*ctrlOffset -> +11.75cm above portals, cleanly clear of dominoes & top shell!)
                Vector3 pCtrl = Vector3.Lerp(pStart, pEnd, 0.5f) + new Vector3(0f, 0.235f, 0.035f);

                Vector3 prev = pStart;
                for (int k = 0; k < reservedArcCapsules; ++k)
                {
                    int idx = trajectoryBudget + k;
                    MeshRenderer mr = worldlineCapsules[idx];
                    float u = (k + 1) / (float)reservedArcCapsules;
                    float inv = 1f - u;
                    Vector3 next = inv * inv * pStart + 2f * inv * u * pCtrl + u * u * pEnd;

                    Vector3 delta = next - prev;
                    float dist = delta.magnitude;
                    Vector3 mid = (prev + next) * 0.5f;

                    _capsuleIsLoopArc[idx] = true;
                    _capsuleIsGhost[idx] = false;
                    _capsuleLoopOrder[idx] = k;
                    _capsuleBasePos[idx] = mid;
                    _capsuleTimestamps[idx] = Mathf.Lerp(_snapshot.loopCaptureTime, level.loopEmitTime, u);

                    if (mr != null && dist > 0.0005f)
                    {
                        _capsuleVisible[idx] = true;
                        SetActiveIfChanged(mr.gameObject, true);
                        Transform tr = mr.transform;
                        tr.localPosition = mid;
                        tr.localRotation = Quaternion.FromToRotation(Vector3.up, delta / dist);
                        tr.localScale = new Vector3(0.0075f, dist * 0.58f, 0.0075f);
                        _activeCapsuleCount++;
                    }
                    else
                    {
                        _capsuleVisible[idx] = false;
                        if (mr != null)
                        {
                            mr.transform.localScale = Vector3.zero;
                            SetActiveIfChanged(mr.gameObject, false);
                        }
                    }
                    prev = next;
                }
            }

            // Pre-Edit Ghost Worldline comparing before vs after trajectories ([64 .. 79], hidden in Tier 2)
            _activeGhostCapsuleCount = 0;
            int ghostStart = liveMaxIdx;
            int ghostEnd = worldlineCapsules.Length;
            int ghostBudget = ghostEnd - ghostStart;
            bool allowGhostWorldline = _adaptiveTier < 2;

            if (allowGhostWorldline && _poseTable.HasGhostTrajectory && ghostBudget > 0)
            {
                int ghostSegsPerHero = Mathf.Max(3, ghostBudget / Mathf.Max(1, _heroCount));
                int keyStride = Mathf.Max(1, PoseTimelineTable.KeyframeCount / ghostSegsPerHero);
                int gIdx = ghostStart;

                for (int h = 0; h < _heroCount && gIdx < ghostEnd; ++h)
                {
                    int bodyIdx = _heroBodyIndices[h];
                    if (bodyIdx >= _poseTable.GhostBodyCount) continue;

                    for (int s = 0; s < ghostSegsPerHero && gIdx < ghostEnd; ++s)
                    {
                        int kA = s * keyStride;
                        int kB = Mathf.Min(kA + keyStride, PoseTimelineTable.KeyframeCount - 1);
                        MeshRenderer mr = worldlineCapsules[gIdx];
                        _capsuleIsGhost[gIdx] = true;
                        _capsuleIsLoopArc[gIdx] = false;

                        Vector3 posA = _poseTable.GetGhostBodyPose(kA, bodyIdx).localPos;
                        Vector3 posB = _poseTable.GetGhostBodyPose(kB, bodyIdx).localPos;
                        Vector3 delta = posB - posA;
                        float dist = delta.magnitude;

                        if (mr != null && IsWorldlineSegmentInJellyBounds(posA, posB, dist, 0.0030f))
                        {
                            Vector3 mid = (posA + posB) * 0.5f + new Vector3(0f, 0.003f, 0f);
                            SetActiveIfChanged(mr.gameObject, true);
                            Transform tr = mr.transform;
                            tr.localPosition = mid;
                            tr.localRotation = Quaternion.FromToRotation(Vector3.up, delta / dist);
                            tr.localScale = new Vector3(0.0042f, Mathf.Max(0.002f, dist * 0.55f), 0.0042f);
                            _capsuleVisible[gIdx] = true;
                            _capsuleBasePos[gIdx] = mid;
                            if (matGhostWorldline != null)
                                mr.sharedMaterial = matGhostWorldline;
                            _activeGhostCapsuleCount++;
                        }
                        else
                        {
                            _capsuleVisible[gIdx] = false;
                            if (mr != null)
                            {
                                mr.transform.localScale = Vector3.zero;
                                SetActiveIfChanged(mr.gameObject, false);
                            }
                        }
                        gIdx++;
                    }
                }

                for (int i = gIdx; i < ghostEnd; ++i)
                {
                    _capsuleVisible[i] = false;
                    _capsuleIsGhost[i] = true;
                    if (worldlineCapsules[i] != null)
                    {
                        worldlineCapsules[i].transform.localScale = Vector3.zero;
                        SetActiveIfChanged(worldlineCapsules[i].gameObject, false);
                    }
                }
            }
            else
            {
                for (int i = ghostStart; i < ghostEnd; ++i)
                {
                    _capsuleVisible[i] = false;
                    _capsuleIsGhost[i] = true;
                    if (worldlineCapsules[i] != null)
                    {
                        worldlineCapsules[i].transform.localScale = Vector3.zero;
                        SetActiveIfChanged(worldlineCapsules[i].gameObject, false);
                    }
                }
            }
        }

        private void UpdateWorldlineMaterials(bool rippleActive, int rippleCutoffBucket)
        {
            if (worldlineCapsules == null || timeBucketMaterials == null || timeBucketMaterials.Length < SimConstants.TimeBucketCount)
                return;

            int bucketCount = SimConstants.TimeBucketCount;
            int presentIdx = bucketCount / 2;

            for (int i = 0; i < worldlineCapsules.Length; ++i)
            {
                if (!_capsuleVisible[i] || _capsuleIsGhost[i])
                    continue;

                MeshRenderer mr = worldlineCapsules[i];
                if (mr == null) continue;

                if (_capsuleIsLoopArc[i])
                {
                    Material targetMat;
                    if (_snapshot.paradoxTriggered && matParadoxMagenta != null)
                    {
                        targetMat = matParadoxMagenta;
                    }
                    else
                    {
                        int arcIdx = Mathf.Clamp((bucketCount - 1) - Mathf.RoundToInt((_capsuleLoopOrder[i] / 9f) * (bucketCount - 1)), 0, bucketCount - 1);
                        targetMat = timeBucketMaterials[arcIdx];

                        // 0.30s reverse white-gold causal pulse sweeping Future (0) -> Past (9) on loop solve (0 new materials!)
                        if (rippleActive && _rippleTimer >= 0f && _snapshot.loopClosed && matSolvedFlashWhite != null)
                        {
                            float pulseU = Mathf.Clamp01(_rippleTimer / RippleDuration);
                            float head = pulseU * 11f - 1f;
                            if (Mathf.Abs(_capsuleLoopOrder[i] - head) < 0.8f)
                                targetMat = matSolvedFlashWhite;
                        }
                    }

                    if (mr.sharedMaterial != targetMat)
                        mr.sharedMaterial = targetMat;
                    mr.transform.localPosition = _capsuleBasePos[i];
                    continue;
                }

                float segT = _capsuleTimestamps[i];
                int absBucket = Mathf.Clamp(
                    Mathf.FloorToInt(segT / SimConstants.TimeBucketDuration),
                    0,
                    bucketCount - 1);

                float rel = (segT - _currentTime) / 3.2f;
                int colorBucket = Mathf.Clamp(Mathf.RoundToInt((bucketCount * 0.5f) + rel * (bucketCount * 0.5f)), 0, bucketCount - 1);

                if (rippleActive && segT >= _rippleOriginTime)
                {
                    if (absBucket > rippleCutoffBucket)
                    {
                        mr.sharedMaterial = matStageBase;
                        mr.transform.localPosition = _capsuleBasePos[i] + new Vector3(0f, -0.008f, 0f);
                        continue;
                    }
                    if (absBucket == rippleCutoffBucket)
                    {
                        mr.sharedMaterial = timeBucketMaterials[presentIdx];
                        mr.transform.localPosition = _capsuleBasePos[i];
                        continue;
                    }
                }

                mr.sharedMaterial = timeBucketMaterials[colorBucket];
                mr.transform.localPosition = _capsuleBasePos[i];
            }
        }

        public int RunSharedMaterialSwapProbe()
        {
            if (worldlineCapsules == null || timeBucketMaterials == null || timeBucketMaterials.Length < SimConstants.TimeBucketCount)
                return 0;

            int swaps = 0;
            for (int i = 0; i < worldlineCapsules.Length && swaps < 32; ++i)
            {
                MeshRenderer mr = worldlineCapsules[i];
                if (mr == null) continue;
                mr.sharedMaterial = timeBucketMaterials[swaps % SimConstants.TimeBucketCount];
                swaps++;
            }

            UpdateWorldlineMaterials(rippleActive: false, rippleCutoffBucket: SimConstants.TimeBucketCount - 1);
            return swaps;
        }

        public void CountActiveStageRenderers(out int activeTotal, out int activeTransparent)
        {
            activeTotal = 0;
            activeTransparent = 0;

            if (jellyShellRenderers != null)
            {
                for (int i = 0; i < jellyShellRenderers.Length; ++i)
                {
                    if (jellyShellRenderers[i] != null && jellyShellRenderers[i].gameObject.activeInHierarchy)
                    {
                        activeTotal++;
                        activeTransparent++;
                    }
                }
            }
            if (jellyEdgeRibRenderers != null)
                for (int i = 0; i < jellyEdgeRibRenderers.Length; ++i)
                    if (jellyEdgeRibRenderers[i] != null && jellyEdgeRibRenderers[i].gameObject.activeInHierarchy) activeTotal++;
            if (smokedBackingRenderer != null && smokedBackingRenderer.gameObject.activeInHierarchy)
            {
                activeTotal++;
                activeTransparent++;
            }
            if (nowSliceRenderer != null && nowSliceRenderer.gameObject.activeInHierarchy)
            {
                activeTotal++;
                activeTransparent++;
            }
            if (endingMiniShellRenderer != null && endingMiniShellRenderer.gameObject.activeInHierarchy)
            {
                activeTotal++;
                activeTransparent++;
            }

            activeTotal += CountActiveSlots(nowBoxProps) + CountActiveSlots(nowSphereProps) + CountActiveSlots(nowCylinderProps);
            activeTotal += CountActiveSlots(endingBoxProps) + CountActiveSlots(endingSphereProps) + CountActiveSlots(endingCylinderProps);

            int ghostStart = SimConstants.LiveWorldlineBudget;
            if (worldlineCapsules != null)
            {
                for (int i = 0; i < worldlineCapsules.Length; ++i)
                {
                    if (worldlineCapsules[i] != null && worldlineCapsules[i].gameObject.activeInHierarchy)
                    {
                        activeTotal++;
                        if (i >= ghostStart) activeTransparent++;
                    }
                }
            }
            if (dustMotes != null)
                for (int i = 0; i < dustMotes.Length; ++i)
                    if (dustMotes[i] != null && dustMotes[i].gameObject.activeInHierarchy) activeTotal++;
            if (contactShadowDiscs != null)
            {
                for (int i = 0; i < contactShadowDiscs.Length; ++i)
                {
                    if (contactShadowDiscs[i] != null && contactShadowDiscs[i].gameObject.activeInHierarchy)
                    {
                        activeTotal++;
                        activeTransparent++;
                    }
                }
            }
            if (tetherSegments != null)
                for (int i = 0; i < tetherSegments.Length; ++i)
                    if (tetherSegments[i] != null && tetherSegments[i].gameObject.activeInHierarchy) activeTotal++;
            if (collisionBeads != null)
                for (int i = 0; i < collisionBeads.Length; ++i)
                    if (collisionBeads[i].go != null && collisionBeads[i].go.activeInHierarchy) activeTotal++;
            if (ghostArcSegments != null)
            {
                for (int i = 0; i < ghostArcSegments.Length; ++i)
                {
                    if (ghostArcSegments[i] != null && ghostArcSegments[i].gameObject.activeInHierarchy)
                    {
                        activeTotal++;
                        activeTransparent++;
                    }
                }
            }
            if (pastSelfSilhouetteTr != null && pastSelfSilhouetteTr.gameObject.activeInHierarchy)
            {
                activeTotal++;
                activeTransparent++;
            }
            if (codexGridRenderer != null && codexGridRenderer.gameObject.activeInHierarchy)
                activeTotal += 2;
        }

        public int CountActivePooledObjects()
        {
            CountActiveStageRenderers(out int activeTotal, out _);
            return activeTotal;
        }

        private static int CountActiveSlots(PropPoolSlot[] pool)
        {
            if (pool == null) return 0;
            int c = 0;
            for (int i = 0; i < pool.Length; ++i)
                if (pool[i].go != null && pool[i].go.activeInHierarchy) c++;
            return c;
        }

        private PropPoolSlot GetPoolSlot(PropPoolSlot[] boxes, PropPoolSlot[] spheres, PropPoolSlot[] cyls, int bodyIndex)
        {
            int idx = _bodyToVisualSlot[bodyIndex];
            switch (_bodyVisualShape[bodyIndex])
            {
                case BodyShape.Sphere: return spheres[idx];
                case BodyShape.Cylinder: return cyls[idx];
                default: return boxes[idx];
            }
        }

        public float TimeToRailLocalX(float time)
        {
            float u = Mathf.Clamp01(time / SimConstants.TotalDuration);
            return Mathf.Lerp(-_activeRailHalfLength, _activeRailHalfLength, u);
        }

        public float RailLocalXToTime(float localX)
        {
            float u = Mathf.InverseLerp(-_activeRailHalfLength, _activeRailHalfLength, localX);
            return u * SimConstants.TotalDuration;
        }

        /// <summary>
        /// Zero-GC dirty-gated HUD text updates: returns immediately with 0 allocations when tenths/state unchanged!
        /// </summary>
        private void RefreshHudLabels(bool force = false)
        {
            LevelSpec level = CurrentLevel;
            if (level == null) return;

            int tenths = Mathf.Clamp(Mathf.RoundToInt(_currentTime * 10f), 0, 80);
            int stretchPct = Mathf.RoundToInt(_currentEdit.timeStretchFactor * 100f);
            int loopState = _snapshot.paradoxTriggered ? 2 : (_snapshot.loopClosed ? 1 : 0);
            int goalTenths = _snapshot.goalReached ? Mathf.Clamp(Mathf.RoundToInt(_snapshot.goalReachedTime * 10f), 0, 80) : -1;
            int codexUnlocked = _codex != null ? _codex.UnlockedEndingCount : 0;
            int goldCount = _codex != null ? _codex.GoldBellCount : 0;

            bool headerDirty = force
                || _currentLevelIndex != _lastHudLevelIdx
                || tenths != _lastHudTenths
                || stretchPct != _lastHudStretchPct
                || loopState != _lastHudLoopState;

            if (headerDirty && stageHeaderText != null)
            {
                if (level.isPastSelfFinale)
                {
                    if (_cachedL24HeaderByTenths == null)
                        PreCacheTimeStrings();
                    stageHeaderText.Text = _snapshot.paradoxTriggered
                        ? "L24 跨时空击掌 · 悖论"
                        : _cachedL24HeaderByTenths[tenths];
                }
                else
                {
                    string tStr = _cachedTimeTenths[tenths];
                    string extra = string.Empty;
                    if (level.usesTimeStretch && Mathf.Abs(_currentEdit.timeStretchFactor - 1.0f) > 0.05f)
                        extra = " · " + _currentEdit.timeStretchFactor.ToString("F2", CultureInfo.InvariantCulture) + "×";
                    else if (level.usesCausalLoop && _snapshot.paradoxTriggered)
                        extra = " · 因果悖论";
                    else if (level.usesCausalLoop && _snapshot.loopClosed)
                        extra = " · 回环闭合";

                    stageHeaderText.Text = level.titleCn + "  ·  t=" + tStr + "s" + extra;
                }
                _lastHudTenths = tenths;
                _lastHudStretchPct = stretchPct;
                _lastHudLoopState = loopState;
            }

            bool endingDirty = force
                || _currentLevelIndex != _lastHudLevelIdx
                || _snapshot.endingType != _lastHudEnding
                || goalTenths != _lastHudGoalTenths;

            if (endingDirty && endingHeaderText != null)
            {
                string endingText;
                if (_snapshot.endingType == EndingType.Paradox)
                {
                    endingText = "t=8.0s  ✦ 因果悖论";
                }
                else if (_snapshot.endingType == EndingType.Bell && goalTenths >= 0)
                {
                    bool gold = _codex != null && _codex.GetEntry(_currentLevelIndex).goldBellEarned;
                    endingText = (gold ? "t=8.0s  ★ " : "t=8.0s  ✓ ") + _cachedTimeTenths[goalTenths] + "s 触铃";
                }
                else
                {
                    endingText = "t=8.0s  ·  落空";
                }
                endingHeaderText.Text = endingText;
                _lastHudEnding = _snapshot.endingType;
                _lastHudGoalTenths = goalTenths;
            }

            bool pillDirty = force || _currentLevelIndex != _lastHudLevelIdx;
            if (pillDirty && levelPillText != null)
            {
                levelPillText.Text = "关卡 " + (_currentLevelIndex + 1) + "/" + LevelCount;
            }
            _lastHudLevelIdx = _currentLevelIndex;

            bool codexDirty = force || codexUnlocked != _lastHudCodexUnlocked || goldCount != _lastHudGoldCount;
            if (codexDirty)
            {
                if (codexSummaryText != null)
                    codexSummaryText.Text = "图鉴 " + codexUnlocked + "/72 · ★" + goldCount;
                if (codexWallTitleText != null)
                    codexWallTitleText.Text = "因果图鉴 · " + codexUnlocked + "/72 结局";
                _lastHudCodexUnlocked = codexUnlocked;
                _lastHudGoldCount = goldCount;
            }
        }
    }
}
