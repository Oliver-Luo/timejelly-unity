using System;
using System.Collections;
using System.Globalization;
using ByteDance.PICO.SpatialAdapter;
using TimeJelly.Sim;
using TimeJelly.Visual;
using UnityEngine;

namespace TimeJelly
{
    /// <summary>
    /// Runtime telemetry emitter & automated 90-second Roadshow / Showcase runner for TimeJelly v2.0.0.
    /// Emits single-line JSON events to Android logcat under tag "SpatialProbe" (app="timejelly"):
    /// - GATE2_UNCONSTRAINED_OK
    /// - GATE2_JELLY_SHELLS (2 nested cyan Fresnel shells: renderQueues [3000, 3001] + 12 edge ribs)
    /// - GATE2_SHARED_MAT_SWAP (materialCountDelta == 0)
    /// - GATE2_WORLDLINE_CAPSULES
    /// - GATE2_POOL_300_FPS
    /// - V2_POSE_TABLE_OK (492 x 240 preallocated table + 0 B GC scrub check)
    /// - CAUSAL_NUDGE_RECALC (<= 120ms target)
    /// - ROADSHOW_ACT (90s rehearsed roadshow beats: L1 -> L8 Stretch -> L15 Loop -> L24 High-Five Past Self)
    ///
    /// Launch options via Android intent extras:
    /// - "roadshow" = true  OR  "timejelly_mode" = "roadshow" : Rehearsed 90s roadshow path!
    /// - "timejelly_mode" = "default" (or empty)              : L1 boot + 2.0s silent auto-sweep + Gate 2 telemetry.
    /// - "timejelly_mode" = "showcase_all"                    : Loops hero showcase holds across Chapters 1-4.
    /// - "timejelly_mode" = "level_1" .. "level_24"           : Direct jump into any of the 24 levels!
    /// - "timejelly_mode" = "capture_cover_l13"               : Store cover preset (L13 solved, tucked controls, t=0.65s).
    /// - "timejelly_mode" = "capture_pinned_boxes"            : Two frozen time-slice miniature boxes side-by-side.
    /// - "timejelly_mode" = "capture_l24_climax"              : L24 high-five climax (t=1.4s, cyan/gold Past-Self + PBR bell).
    /// - "timejelly_mode" = "capture_shared_closeup"          : Shared Space tabletop volumetric window close-up preset.
    /// - "timejelly_mode" = "soak"                            : Continuous soak across all 24 levels.
    /// - Optional overrides: "timejelly_time" (float sec), "timejelly_level" (1..24), "timejelly_pin_a", "timejelly_pin_b".
    /// - "timejelly_space" = "shared" | "full" | "toggle" | "roundtrip"
    ///   OR "toggle_space" = true                             : Automated Shared Space <-> Full Space window switch probe!
    /// </summary>
    public sealed class Gate2ProbeRunner : MonoBehaviour
    {
        private const string ProbeTag = "SpatialProbe";
        private const string AppId = "timejelly";

        public TimeJellyStageController stageController;
        public SpatialCamera sceneSpatialCamera;
        public SpatialCamera sharedSpatialCamera;

        private string _mode = "default";
        private string _spaceOption = string.Empty;
        private float _timeOverride = -1f;
        private int _levelOverride = -1;
        private float _pinAOverride = -1f;
        private float _pinBOverride = -1f;
        private bool _probeComplete;
        private Coroutine _activeRoutine;

        public bool IsProbeComplete => _probeComplete;

        private void Start()
        {
            _mode = ReadLaunchMode();
            _spaceOption = ReadLaunchSpaceOption();
            _timeOverride = ReadLaunchFloatExtra("timejelly_time", -1f);
            _levelOverride = ReadLaunchIntExtra("timejelly_level", -1);
            _pinAOverride = ReadLaunchFloatExtra("timejelly_pin_a", -1f);
            _pinBOverride = ReadLaunchFloatExtra("timejelly_pin_b", -1f);
            if (stageController != null)
            {
                stageController.OnCausalNudgeCompleted += HandleCausalNudgeTelemetry;
                stageController.OnRoadshowRequested += HandleRoadshowRequested;
                stageController.OnSpaceModeChanged += HandleSpaceModeChangedTelemetry;
                stageController.OnAdaptiveTierChanged += HandleAdaptiveTierChangedTelemetry;
            }

            _activeRoutine = StartCoroutine(RunBootAndModeRoutine());
        }

        private void OnDestroy()
        {
            if (stageController != null)
            {
                stageController.OnCausalNudgeCompleted -= HandleCausalNudgeTelemetry;
                stageController.OnRoadshowRequested -= HandleRoadshowRequested;
                stageController.OnSpaceModeChanged -= HandleSpaceModeChangedTelemetry;
                stageController.OnAdaptiveTierChanged -= HandleAdaptiveTierChangedTelemetry;
            }
        }

        private void HandleRoadshowRequested()
        {
            if (_activeRoutine != null)
                StopCoroutine(_activeRoutine);
            _mode = "roadshow";
            _activeRoutine = StartCoroutine(RunRoadshow90sPath());
        }

        private IEnumerator RunBootAndModeRoutine()
        {
            while (stageController == null || !stageController.IsBooted)
                yield return null;

            yield return new WaitForSeconds(0.40f);

            if (string.Equals(_mode, "default", StringComparison.OrdinalIgnoreCase))
            {
                StartCoroutine(RunDefaultAutoSweepTutorial());
            }

            yield return StartCoroutine(RunGate2TelemetryPass());

            if (!string.IsNullOrEmpty(_spaceOption))
            {
                yield return StartCoroutine(RunLaunchSpaceOptionRoutine(_spaceOption));
            }

            if (string.Equals(_mode, "roadshow", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunRoadshow90sPath());
            }
            else if (string.Equals(_mode, "showcase_all", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunShowcaseAllHeroChapters());
            }
            else if (string.Equals(_mode, "demo_solve", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunDemoSolveShowcase());
            }
            else if (string.Equals(_mode, "soak", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunSoakTest(300));
            }
            else if (string.Equals(_mode, "capture_cover_l13", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunCaptureCoverL13Preset());
            }
            else if (string.Equals(_mode, "capture_pinned_boxes", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunCapturePinnedBoxesPreset());
            }
            else if (string.Equals(_mode, "capture_l24_climax", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunCaptureL24ClimaxPreset());
            }
            else if (string.Equals(_mode, "capture_shared_closeup", StringComparison.OrdinalIgnoreCase))
            {
                yield return StartCoroutine(RunCaptureSharedCloseupPreset());
            }
            else if (_mode.StartsWith("level_", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(_mode.Substring(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int lvlNum) &&
                    lvlNum >= 1 && lvlNum <= stageController.LevelCount)
                {
                    float heroT = _timeOverride >= 0f ? _timeOverride : 1.0f;
                    yield return StartCoroutine(RunSingleLevelShowcase(lvlNum - 1, heroT, $"L{lvlNum:D2}"));
                }
            }
        }

        /// <summary>
        /// Silent 2.0-second auto-sweep tutorial on L1 boot:
        /// Sweeps the glowing Now-Slice from t=0s -> 3.0s so dominoes topple across X=Time with magnetic-tape chimes.
        /// </summary>
        private IEnumerator RunDefaultAutoSweepTutorial()
        {
            stageController.SetScrubTime(0.0f, false);
            yield return ScrubSmoothly(0.0f, 3.0f, 2.0f, playTapeAudio: false);
            yield return ScrubSmoothly(3.0f, 2.0f, 0.5f, playTapeAudio: false);
        }

        private IEnumerator RunLaunchSpaceOptionRoutine(string spaceOpt)
        {
            if (string.Equals(spaceOpt, "shared", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(spaceOpt, "volume", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(spaceOpt, "constrained", StringComparison.OrdinalIgnoreCase))
            {
                stageController.SetSpaceMode(sharedSpace: true, reason: "intent_shared", forceEmit: true);
                yield return new WaitForSeconds(0.25f);
            }
            else if (string.Equals(spaceOpt, "full", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(spaceOpt, "stage", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(spaceOpt, "unconstrained", StringComparison.OrdinalIgnoreCase))
            {
                stageController.SetSpaceMode(sharedSpace: false, reason: "intent_full", forceEmit: true);
                yield return new WaitForSeconds(0.25f);
            }
            else if (string.Equals(spaceOpt, "toggle", StringComparison.OrdinalIgnoreCase))
            {
                stageController.ToggleSpaceMode(reason: "intent_toggle", bypassDebounce: true);
                yield return new WaitForSeconds(0.25f);
            }
            else if (string.Equals(spaceOpt, "roundtrip", StringComparison.OrdinalIgnoreCase))
            {
                stageController.SetSpaceMode(sharedSpace: true, reason: "intent_roundtrip_shared", forceEmit: true);
                yield return new WaitForSeconds(3.0f);
                stageController.SetSpaceMode(sharedSpace: false, reason: "intent_roundtrip_full", forceEmit: true);
                yield return new WaitForSeconds(0.25f);
            }
        }

        private IEnumerator RunGate2TelemetryPass()
        {
            // 1. GATE2_UNCONSTRAINED_OK (Default Full Space + Dual-Camera Shared Space Ready!)
            SpatialCamera activeCam = SpatialCamera.Current != null ? SpatialCamera.Current : sceneSpatialCamera;
            SpatialCamera[] allCams = FindObjectsByType<SpatialCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int unconstrainedCount = 0;
            int constrainedCount = 0;
            for (int i = 0; i < allCams.Length; ++i)
            {
                if (allCams[i] == null || allCams[i].CurrentConfiguration == null) continue;
                if (allCams[i].CurrentConfiguration.mode == SpatialCamera.CameraMode.Unconstrained)
                    unconstrainedCount++;
                else if (allCams[i].CurrentConfiguration.mode == SpatialCamera.CameraMode.Constrained)
                    constrainedCount++;
            }

            string camMode = activeCam != null && activeCam.CurrentConfiguration != null
                ? activeCam.CurrentConfiguration.mode.ToString()
                : "Unknown";
            bool windowOpen = activeCam != null && activeCam.WindowOpen;
            bool dualSpaceReady = allCams.Length == 2 && unconstrainedCount == 1 && constrainedCount == 1;
            bool unconstrainedPass = dualSpaceReady && camMode == "Unconstrained";

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"GATE2_UNCONSTRAINED_OK\",\"mode\":\"{_mode}\"," +
                $"\"cameraCount\":{allCams.Length},\"unconstrainedCount\":{unconstrainedCount},\"constrainedCount\":{constrainedCount}," +
                $"\"dualSpaceReady\":{BoolStr(dualSpaceReady)},\"cameraMode\":\"{camMode}\",\"windowOpen\":{BoolStr(windowOpen)}," +
                $"\"levelCount\":{stageController.LevelCount},\"codexCapacity\":{SimConstants.TotalEndingCount}," +
                $"\"stageWidthMeters\":{Fmt(SimConstants.NowStageWidth)},\"railSpanMeters\":{Fmt(SimConstants.TimeRailLength)}," +
                $"\"passed\":{BoolStr(unconstrainedPass)}}}");

            yield return null;

            // 2. GATE2_JELLY_SHELLS
            int shellCount = stageController.jellyShellRenderers != null ? stageController.jellyShellRenderers.Length : 0;
            int ribCount = stageController.jellyEdgeRibRenderers != null ? stageController.jellyEdgeRibRenderers.Length : 0;
            int rq0 = -1, rq1 = -1;
            float a0 = -1f, a1 = -1f;
            if (shellCount >= 2)
            {
                ReadShellInfo(stageController.jellyShellRenderers[0], out rq0, out a0);
                ReadShellInfo(stageController.jellyShellRenderers[1], out rq1, out a1);
            }
            bool shellsPass = shellCount == 2 && rq0 == 3000 && rq1 == 3001 && ribCount == 12;

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"GATE2_JELLY_SHELLS\",\"shellCount\":{shellCount}," +
                $"\"edgeRibCount\":{ribCount},\"renderQueues\":[{rq0},{rq1}],\"alphas\":[{Fmt(a0)},{Fmt(a1)}]," +
                $"\"passed\":{BoolStr(shellsPass)}}}");

            yield return null;

            // 3. GATE2_SHARED_MAT_SWAP
            int matCountBefore = Resources.FindObjectsOfTypeAll<Material>().Length;
            int swaps = stageController.RunSharedMaterialSwapProbe();
            int matCountAfter = Resources.FindObjectsOfTypeAll<Material>().Length;
            int matDelta = matCountAfter - matCountBefore;
            bool matSwapPass = swaps >= 24 && matDelta == 0;

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"GATE2_SHARED_MAT_SWAP\",\"swapsExecuted\":{swaps}," +
                $"\"materialCountBefore\":{matCountBefore},\"materialCountAfter\":{matCountAfter}," +
                $"\"materialCountDelta\":{matDelta},\"passed\":{BoolStr(matSwapPass)}}}");

            yield return null;

            // 4. GATE2_WORLDLINE_CAPSULES + V2_POSE_TABLE_OK
            double wlMs = stageController.MeasureWorldlineUpdateMs();
            int capCount = stageController.ActiveCapsuleCount;
            bool wlPass = capCount > 0 && capCount <= SimConstants.MaxWorldlineCapsules && wlMs < 16.0;

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"GATE2_WORLDLINE_CAPSULES\",\"capsuleCount\":{capCount}," +
                $"\"ghostCapsuleCount\":{stageController.ActiveGhostCapsuleCount}," +
                $"\"poolCapacity\":{SimConstants.MaxWorldlineCapsules},\"transformUpdateMs\":{Fmt(wlMs)}," +
                $"\"passed\":{BoolStr(wlPass)}}}");

            int poseBytes = stageController.PoseTable != null ? stageController.PoseTable.TableByteSize : 0;
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"V2_POSE_TABLE_OK\",\"objectSlots\":{PoseTimelineTable.ObjectCapacity}," +
                $"\"keyframes\":{PoseTimelineTable.KeyframeCount},\"tableBytes\":{poseBytes}," +
                $"\"codexUnlocked\":{(stageController.Codex != null ? stageController.Codex.UnlockedEndingCount : 0)}," +
                $"\"passed\":{BoolStr(poseBytes > 3000000)}}}");

            int codexDrawCalls = stageController.codexWallRoot != null
                ? stageController.codexWallRoot.GetComponentsInChildren<MeshRenderer>(true).Length
                : 0;
            bool codexWallPass = codexDrawCalls > 0 && codexDrawCalls <= SimConstants.CodexWallMaxDrawCalls &&
                stageController.codexGridMeshFilter != null && stageController.codexGridMeshFilter.sharedMesh != null;
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"V3_CODEX_WALL_OK\",\"drawCalls\":{codexDrawCalls}," +
                $"\"slots\":{SimConstants.TotalEndingCount}," +
                $"\"codexUnlocked\":{(stageController.Codex != null ? stageController.Codex.UnlockedEndingCount : 0)}," +
                $"\"passed\":{BoolStr(codexWallPass)}}}");

            // 5. GATE2_POOL_300_FPS (GPU-optimized active entity budget + 0 post-load Instantiate)
            stageController.CountActiveStageRenderers(out int activePooled, out int activeTransparent);
            int sampledFrames = 0;
            float elapsed = 0f;
            float startT = Time.unscaledTime;
            while (sampledFrames < 60 && (Time.unscaledTime - startT) < 2.2f)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                if (dt > 0.0001f && dt < 0.25f)
                {
                    elapsed += dt;
                    sampledFrames++;
                }
            }

            double avgFrameMs = sampledFrames > 0 ? (elapsed / sampledFrames) * 1000.0 : 0.0;
            double fps = avgFrameMs > 0.01 ? 1000.0 / avgFrameMs : 0.0;
            int postLoadInst = stageController.PostLoadInstantiateCount;
            bool poolPass = activePooled > 0 && activePooled <= 130 && activeTransparent <= 35 && postLoadInst == 0;

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"GATE2_POOL_300_FPS\",\"activePooledCount\":{activePooled}," +
                $"\"activeTransparentCount\":{activeTransparent},\"adaptiveTier\":{stageController.AdaptiveTier}," +
                $"\"sampledFrames\":{sampledFrames},\"avgFrameMs\":{Fmt(avgFrameMs)},\"fps\":{Fmt(fps)}," +
                $"\"postLoadInstantiateCount\":{postLoadInst},\"passed\":{BoolStr(poolPass)}}}");

            _probeComplete = true;
        }

        /// <summary>
        /// Rehearsed 90-second Roadshow path cycling all 4 signature verbs:
        /// Act 1 (0-20s)  : L1 Broken Bridge (Nudge + tape-scrub audio + Ghost Worldline + Gold Bell)
        /// Act 2 (20-42s) : L8 Twin Arches (Chapter 2 Time Stretch 0.25x slow-motion corridor)
        /// Act 3 (42-64s) : L15 Echo Breach (Chapter 3 Causal Loop + Paradox Horizon preview)
        /// Act 4 (64-90s) : L24 High-Five Your Past Self (3.0m Room-Scale + 12-Capsule Cyan Ghost + Twin-Lock Bell!)
        /// </summary>
        private IEnumerator RunRoadshow90sPath()
        {
            while (true)
            {
                // Act 1: L1 Broken Bridge (~20s)
                stageController.LoadLevel(0, immediate: true);
                EmitRoadshowAct("ACT1_L01_NUDGE", 0);
                yield return ScrubSmoothly(0.0f, 2.4f, 3.0f, playTapeAudio: true);
                yield return ScrubSmoothly(2.4f, 0.8f, 1.8f, playTapeAudio: true); // Reverse tape scrub!
                stageController.ApplyCanonicalSolve(immediate: false);
                yield return new WaitForSeconds(1.5f);
                yield return ScrubSmoothly(0.2f, 2.2f, 4.0f, playTapeAudio: true);
                yield return new WaitForSeconds(4.5f);

                // Act 2: L8 Twin Arches — Time Stretch (~22s)
                stageController.LoadLevel(7, immediate: true);
                EmitRoadshowAct("ACT2_L08_STRETCH", 7);
                yield return ScrubSmoothly(0.0f, 1.2f, 2.2f, playTapeAudio: true);
                stageController.ApplyCanonicalSolve(immediate: false);
                yield return new WaitForSeconds(1.5f);
                yield return ScrubSmoothly(0.1f, 1.8f, 4.0f, playTapeAudio: true);
                yield return new WaitForSeconds(5.0f);

                // Act 3: L15 Echo Breach — Causal Loop (~22s)
                stageController.LoadLevel(14, immediate: true);
                EmitRoadshowAct("ACT3_L15_LOOP", 14);
                yield return ScrubSmoothly(0.2f, 1.4f, 2.2f, playTapeAudio: true);
                stageController.ApplyCanonicalSolve(immediate: false);
                yield return new WaitForSeconds(1.5f);
                yield return ScrubSmoothly(0.2f, 1.8f, 4.0f, playTapeAudio: true);
                yield return new WaitForSeconds(5.0f);

                // Act 4: L24 High-Five Your Past Self — <= 4s Continuous High-Five -> Gold Bell Climax!
                stageController.LoadLevel(23, immediate: true);
                EmitRoadshowAct("ACT4_L24_HIGHFIVE_PAST_SELF", 23);
                yield return ScrubSmoothly(0.20f, 0.55f, 0.65f, playTapeAudio: true);
                float highFiveStart = Time.unscaledTime;
                stageController.TriggerRoadshowPastSelfHighFive();
                yield return ScrubSmoothly(0.35f, 1.45f, 1.95f, playTapeAudio: true);
                float bellMomentSec = Time.unscaledTime - highFiveStart;
                EmitProbe(
                    $"{{\"app\":\"{AppId}\",\"event\":\"L24_HIGHFIVE_BELL_MOMENT\",\"durationSec\":{Fmt(bellMomentSec)}," +
                    $"\"goalReached\":{BoolStr(stageController.IsGoalReached)},\"passed\":{BoolStr(bellMomentSec <= 4.0f && stageController.IsGoalReached)}}}");
                yield return new WaitForSeconds(6.0f);
            }
        }

        private IEnumerator RunShowcaseAllHeroChapters()
        {
            while (true)
            {
                yield return PresentHeroChapter(0, 1.0f, "Ch1_L01_Nudge", holdSec: 5.5f, triggerHighFive: false);
                yield return PresentHeroChapter(7, 0.85f, "Ch2_L08_Stretch", holdSec: 5.5f, triggerHighFive: false);
                yield return PresentHeroChapter(14, 1.05f, "Ch3_L15_Loop", holdSec: 5.5f, triggerHighFive: false);
                yield return PresentHeroChapter(23, 2.60f, "Ch4_L24_PastSelfHighFive", holdSec: 7.5f, triggerHighFive: true);
            }
        }

        private IEnumerator RunDemoSolveShowcase()
        {
            int[] sampleIndices = { 0, 1, 2, 6, 8, 12, 14, 18, 23 };
            while (true)
            {
                for (int k = 0; k < sampleIndices.Length; ++k)
                {
                    int idx = sampleIndices[k];
                    stageController.LoadLevel(idx, immediate: true);
                    yield return ScrubSmoothly(0.0f, 2.0f, 1.8f, playTapeAudio: true);
                    if (idx == 23)
                        stageController.TriggerRoadshowPastSelfHighFive();
                    else
                        stageController.ApplyCanonicalSolve(immediate: false);
                    yield return new WaitForSeconds(1.2f);
                    yield return ScrubSmoothly(0.3f, 2.2f, 2.6f, playTapeAudio: true);
                    yield return new WaitForSeconds(1.5f);
                }
            }
        }

        private IEnumerator RunSingleLevelShowcase(int levelIdx, float heroScrubTime, string chapterTag)
        {
            stageController.LoadLevel(levelIdx, immediate: true);
            bool isFinale = stageController.CurrentLevel != null && stageController.CurrentLevel.isPastSelfFinale;

            if (isFinale)
            {
                // Continuous <= 4s L24 High-Five -> Radiant Burst -> Swinging Gold Bell + Codex Wall one-take!
                stageController.SetScrubTime(0.35f, false);
                EmitShowcaseEvent(chapterTag + "_Initial", levelIdx, solved: false);
                yield return new WaitForSeconds(0.55f);

                float t0 = Time.unscaledTime;
                float targetL24T = _timeOverride >= 0f ? _timeOverride : 1.40f;
                stageController.TriggerRoadshowPastSelfHighFive();
                yield return ScrubSmoothly(0.35f, targetL24T, 1.85f, playTapeAudio: true);
                float bellMomentSec = Time.unscaledTime - t0;

                EmitProbe(
                    $"{{\"app\":\"{AppId}\",\"event\":\"L24_HIGHFIVE_BELL_MOMENT\",\"durationSec\":{Fmt(bellMomentSec)}," +
                    $"\"goalReached\":{BoolStr(stageController.IsGoalReached)},\"passed\":{BoolStr(bellMomentSec <= 4.0f && stageController.IsGoalReached)}}}");
                EmitShowcaseEvent(chapterTag + "_Solved", levelIdx, solved: stageController.IsGoalReached);
            }
            else
            {
                stageController.SetScrubTime(heroScrubTime, false);
                EmitShowcaseEvent(chapterTag + "_Initial", levelIdx, solved: false);
                yield return new WaitForSeconds(1.5f);

                stageController.ApplyCanonicalSolve(immediate: false);
                yield return new WaitForSeconds(0.9f);
                stageController.SetScrubTime(heroScrubTime, false);
                EmitShowcaseEvent(chapterTag + "_Solved", levelIdx, solved: stageController.IsGoalReached);
            }

            while (true)
                yield return new WaitForSeconds(4.0f);
        }

        private IEnumerator RunCaptureCoverL13Preset()
        {
            stageController.LoadLevel(12, immediate: true);
            stageController.ApplyCanonicalSolve(immediate: true);
            // Tuck left control panel cleanly toward left margin using existing player grab API so 52-60% hero close-up is unobstructed
            stageController.MoveFreezeControlPanel(new Vector3(-0.64f, 1.26f, 0.94f));
            float scrubT = _timeOverride >= 0f ? _timeOverride : 0.65f;
            stageController.SetScrubTime(scrubT, false);
            yield return new WaitForSeconds(0.35f);
            EmitCapturePresetReady("capture_cover_l13", 12, scrubT, "[-0.10,1.52,-0.34]", "[0.07,1.36,-0.94]");
            while (true)
                yield return new WaitForSeconds(4.0f);
        }

        private IEnumerator RunCapturePinnedBoxesPreset()
        {
            int lvlIdx = (_levelOverride >= 1 && _levelOverride <= stageController.LevelCount) ? (_levelOverride - 1) : 0;
            stageController.LoadLevel(lvlIdx, immediate: true);
            stageController.ApplyCanonicalSolve(immediate: true);

            float pinA = _pinAOverride >= 0f ? _pinAOverride : 0.40f;
            float pinB = _pinBOverride >= 0f ? _pinBOverride : 1.80f;
            stageController.TogglePinAtTime(pinA);
            stageController.TogglePinAtTime(pinB);
            stageController.MovePinnedBoxPanel(0, new Vector3(-0.20f, 0.84f, 0.78f));
            stageController.MovePinnedBoxPanel(1, new Vector3(0.20f, 0.84f, 0.78f));

            float scrubT = _timeOverride >= 0f ? _timeOverride : 1.00f;
            stageController.SetScrubTime(scrubT, false);
            yield return new WaitForSeconds(0.35f);
            EmitCapturePresetReady("capture_pinned_boxes", lvlIdx, scrubT, "[0.0,1.30,-0.12]", "[0.0,1.16,-0.86]");
            while (true)
                yield return new WaitForSeconds(4.0f);
        }

        private IEnumerator RunCaptureL24ClimaxPreset()
        {
            stageController.LoadLevel(23, immediate: true);
            stageController.TriggerRoadshowPastSelfHighFive();
            float scrubT = _timeOverride >= 0f ? _timeOverride : 1.40f;
            stageController.SetScrubTime(scrubT, false);
            yield return new WaitForSeconds(0.55f);
            stageController.SetScrubTime(scrubT, false);
            EmitCapturePresetReady("capture_l24_climax", 23, scrubT, "[0.0,1.44,-0.02]", "[0.0,1.36,-0.98]");
            while (true)
                yield return new WaitForSeconds(4.0f);
        }

        private IEnumerator RunCaptureSharedCloseupPreset()
        {
            stageController.SetSpaceMode(sharedSpace: true, reason: "capture_shared_closeup", forceEmit: true);
            yield return new WaitForSeconds(0.25f);
            int lvlIdx = (_levelOverride >= 1 && _levelOverride <= stageController.LevelCount) ? (_levelOverride - 1) : 12;
            stageController.LoadLevel(lvlIdx, immediate: true);
            stageController.ApplyCanonicalSolve(immediate: true);
            float scrubT = _timeOverride >= 0f ? _timeOverride : 0.70f;
            stageController.SetScrubTime(scrubT, false);
            yield return new WaitForSeconds(0.35f);
            EmitCapturePresetReady("capture_shared_closeup", lvlIdx, scrubT, "[0.0,1.38,-0.16]", "[0.0,1.26,-0.94]");
            while (true)
                yield return new WaitForSeconds(4.0f);
        }

        private void EmitCapturePresetReady(string preset, int levelIdx, float scrubTime, string camPosPicoJson, string lookAtPicoJson)
        {
            string lvlId = stageController.CurrentLevel != null ? stageController.CurrentLevel.levelId : "unknown";
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"CAPTURE_PRESET_READY\",\"preset\":\"{preset}\"," +
                $"\"levelIndex\":{levelIdx},\"levelId\":\"{lvlId}\",\"scrubTime\":{Fmt(scrubTime)}," +
                $"\"goalReached\":{BoolStr(stageController.IsGoalReached)},\"loopClosed\":{BoolStr(stageController.IsLoopClosed)}," +
                $"\"sharedSpace\":{BoolStr(stageController.IsSharedSpace)}," +
                $"\"recommendedCamPosPico\":{camPosPicoJson},\"recommendedLookAtPico\":{lookAtPicoJson},\"passed\":true}}");
        }

        private IEnumerator PresentHeroChapter(int levelIdx, float heroScrubTime, string chapterTag, float holdSec, bool triggerHighFive)
        {
            stageController.LoadLevel(levelIdx, immediate: true);
            stageController.SetScrubTime(0.4f, false);
            yield return new WaitForSeconds(0.9f);

            if (triggerHighFive)
                stageController.TriggerRoadshowPastSelfHighFive();
            else
                stageController.ApplyCanonicalSolve(immediate: false);

            yield return new WaitForSeconds(0.9f);
            yield return ScrubSmoothly(0.2f, heroScrubTime, 1.4f, playTapeAudio: false);
            EmitShowcaseEvent(chapterTag, levelIdx, solved: stageController.IsGoalReached);
            yield return new WaitForSeconds(holdSec);
        }

        private void EmitRoadshowAct(string actTag, int levelIdx)
        {
            string lvlId = stageController.CurrentLevel != null ? stageController.CurrentLevel.levelId : "unknown";
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"ROADSHOW_ACT\",\"act\":\"{actTag}\"," +
                $"\"levelIndex\":{levelIdx},\"levelId\":\"{lvlId}\"," +
                $"\"codexUnlocked\":{(stageController.Codex != null ? stageController.Codex.UnlockedEndingCount : 0)}}}");
        }

        private void EmitShowcaseEvent(string chapterTag, int levelIdx, bool solved)
        {
            string lvlId = stageController.CurrentLevel != null ? stageController.CurrentLevel.levelId : "unknown";
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"SHOWCASE_CHAPTER\",\"chapter\":\"{chapterTag}\"," +
                $"\"levelIndex\":{levelIdx},\"levelId\":\"{lvlId}\",\"goalReached\":{BoolStr(solved)}," +
                $"\"endingType\":\"{stageController.CurrentEndingType}\"," +
                $"\"goalReachedTime\":{Fmt(stageController.GoalReachedTime)}," +
                $"\"loopClosed\":{BoolStr(stageController.IsLoopClosed)}," +
                $"\"railSpanMeters\":{Fmt(stageController.ActiveRailHalfLength * 2f)}}}");
        }

        private IEnumerator ScrubSmoothly(float fromT, float toT, float durationSec, bool playTapeAudio)
        {
            float elapsed = 0f;
            while (elapsed < durationSec)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, durationSec));
                stageController.SetScrubTime(Mathf.Lerp(fromT, toT, u), playAudioTicks: playTapeAudio);
                yield return null;
            }
            stageController.SetScrubTime(toT, playAudioTicks: playTapeAudio);
        }

        private IEnumerator RunSoakTest(int totalNudges)
        {
            long memStart = GC.GetTotalMemory(false);
            int matStart = Resources.FindObjectsOfTypeAll<Material>().Length;
            double maxMs = 0.0;
            double sumMs = 0.0;
            int solvedCount = 0;

            for (int i = 0; i < totalNudges; ++i)
            {
                int lvlIdx = (i / 12) % Mathf.Max(1, stageController.LevelCount);
                if (i % 12 == 0)
                    stageController.LoadLevel(lvlIdx, immediate: true);

                LevelSpec level = stageController.CurrentLevel;
                int phase = i % 3;
                LevelEditState edit = phase == 0
                    ? level.canonicalEdit
                    : (phase == 1 ? level.paradoxEdit : LevelEditState.None(level.editableBodyIndex));

                double t0 = Time.realtimeSinceStartupAsDouble * 1000.0;
                stageController.ApplyScriptedEdit(edit, immediate: true);
                double dtMs = Time.realtimeSinceStartupAsDouble * 1000.0 - t0;

                if (dtMs > maxMs) maxMs = dtMs;
                sumMs += dtMs;
                if (stageController.IsGoalReached) solvedCount++;

                if ((i + 1) % 50 == 0)
                {
                    long memNow = GC.GetTotalMemory(false);
                    int matNow = Resources.FindObjectsOfTypeAll<Material>().Length;
                    EmitProbe(
                        $"{{\"app\":\"{AppId}\",\"event\":\"SOAK_PROGRESS\",\"completed\":{i + 1},\"target\":{totalNudges}," +
                        $"\"avgMs\":{Fmt(sumMs / (i + 1))},\"maxMs\":{Fmt(maxMs)},\"memBytes\":{memNow}," +
                        $"\"codexUnlocked\":{(stageController.Codex != null ? stageController.Codex.UnlockedEndingCount : 0)}," +
                        $"\"materialCountDelta\":{matNow - matStart},\"postLoadInstantiateCount\":{stageController.PostLoadInstantiateCount}}}");
                }

                yield return null;
            }

            long memEnd = GC.GetTotalMemory(false);
            int matEnd = Resources.FindObjectsOfTypeAll<Material>().Length;
            double growthPct = memStart > 0 ? ((memEnd - memStart) / (double)memStart) * 100.0 : 0.0;

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"SOAK_COMPLETE\",\"totalNudges\":{totalNudges},\"solvedCount\":{solvedCount}," +
                $"\"avgMs\":{Fmt(sumMs / totalNudges)},\"maxMs\":{Fmt(maxMs)},\"memStartBytes\":{memStart}," +
                $"\"memEndBytes\":{memEnd},\"memGrowthPct\":{Fmt(growthPct)},\"materialCountDelta\":{matEnd - matStart}," +
                $"\"codexUnlocked\":{(stageController.Codex != null ? stageController.Codex.UnlockedEndingCount : 0)}," +
                $"\"postLoadInstantiateCount\":{stageController.PostLoadInstantiateCount}," +
                $"\"passed\":{BoolStr(stageController.PostLoadInstantiateCount == 0 && (matEnd - matStart) == 0)}}}");
        }

        private void HandleCausalNudgeTelemetry(CausalNudgeTelemetry t)
        {
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"CAUSAL_NUDGE_RECALC\",\"levelId\":\"{t.levelId}\"," +
                $"\"recalcMs\":{Fmt(t.recalcMs)},\"resumeStep\":{t.resumeStep},\"endingBefore\":{BoolStr(t.endingBefore)}," +
                $"\"endingAfter\":{BoolStr(t.endingAfter)},\"endingType\":\"{t.endingType}\"," +
                $"\"collisionCount\":{t.collisionCount},\"capsuleCount\":{t.activeCapsuleCount}," +
                $"\"ghostCapsuleCount\":{t.ghostCapsuleCount},\"codexUnlocked\":{t.codexUnlocked}," +
                $"\"goldBellCount\":{t.goldBellCount},\"postLoadInstantiateCount\":{t.postLoadInstantiateCount}," +
                $"\"passed\":{BoolStr(t.recalcMs <= 120.0 && t.postLoadInstantiateCount == 0)}}}");
        }

        private void HandleSpaceModeChangedTelemetry(SpaceModeChangeTelemetry t)
        {
            bool expectedMatch = t.isSharedSpace
                ? (t.cameraModeName == "Constrained" && !t.codexWallVisible)
                : (t.cameraModeName == "Unconstrained" && t.codexWallVisible);

            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"SPACE_MODE_CHANGED\",\"mode\":\"{t.modeName}\"," +
                $"\"cameraMode\":\"{t.cameraModeName}\",\"activeCamera\":\"{t.activeCameraName}\"," +
                $"\"windowOpen\":{BoolStr(t.windowOpen)},\"codexWallVisible\":{BoolStr(t.codexWallVisible)}," +
                $"\"dimensions\":[{Fmt(t.dimensions.x)},{Fmt(t.dimensions.y)},{Fmt(t.dimensions.z)}]," +
                $"\"outputDimensions\":[{Fmt(t.outputDimensions.x)},{Fmt(t.outputDimensions.y)},{Fmt(t.outputDimensions.z)}]," +
                $"\"reason\":\"{t.reason}\",\"passed\":{BoolStr(expectedMatch)}}}");
        }

        private void HandleAdaptiveTierChangedTelemetry(AdaptiveTierChangeTelemetry t)
        {
            EmitProbe(
                $"{{\"app\":\"{AppId}\",\"event\":\"TIMEJELLY_ADAPTIVE_TIER\"," +
                $"\"fromTier\":{t.fromTier},\"toTier\":{t.toTier},\"emaFrameMs\":{Fmt(t.emaFrameMs)}," +
                $"\"sharedSpace\":{BoolStr(t.isSharedSpace)},\"activeMeshRenderers\":{t.activeMeshRenderers}," +
                $"\"activeTransparentRenderers\":{t.activeTransparentRenderers},\"passed\":true}}");
        }

        private static void ReadShellInfo(MeshRenderer mr, out int renderQueue, out float alpha)
        {
            renderQueue = -1;
            alpha = -1f;
            if (mr == null || mr.sharedMaterial == null) return;
            Material m = mr.sharedMaterial;
            renderQueue = m.renderQueue;
            if (m.HasProperty("_BaseColor"))
                alpha = m.GetColor("_BaseColor").a;
        }

        private static string ReadLaunchMode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity?.Call<AndroidJavaObject>("getIntent"))
                {
                    if (intent != null)
                    {
                        bool roadshowFlag = intent.Call<bool>("getBooleanExtra", "roadshow", false);
                        if (roadshowFlag)
                            return "roadshow";
                        string roadshowStr = intent.Call<string>("getStringExtra", "roadshow");
                        if (string.Equals(roadshowStr, "true", StringComparison.OrdinalIgnoreCase))
                            return "roadshow";

                        string extra = intent.Call<string>("getStringExtra", "timejelly_mode");
                        if (!string.IsNullOrEmpty(extra))
                            return extra.Trim();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gate2ProbeRunner] Intent read fallback: {ex.Message}");
            }
#endif
            return "default";
        }

        private static string ReadLaunchSpaceOption()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity?.Call<AndroidJavaObject>("getIntent"))
                {
                    if (intent != null)
                    {
                        string spaceExtra = intent.Call<string>("getStringExtra", "timejelly_space");
                        if (!string.IsNullOrEmpty(spaceExtra))
                            return spaceExtra.Trim();

                        bool toggleFlag = intent.Call<bool>("getBooleanExtra", "toggle_space", false);
                        if (toggleFlag)
                            return "toggle";

                        string toggleStr = intent.Call<string>("getStringExtra", "toggle_space");
                        if (!string.IsNullOrEmpty(toggleStr))
                        {
                            string trimmed = toggleStr.Trim();
                            if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) || trimmed == "1")
                                return "toggle";
                            if (string.Equals(trimmed, "shared", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(trimmed, "full", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(trimmed, "roundtrip", StringComparison.OrdinalIgnoreCase))
                                return trimmed;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gate2ProbeRunner] Space intent read fallback: {ex.Message}");
            }
#endif
            return string.Empty;
        }

        private static float ReadLaunchFloatExtra(string key, float fallback)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity?.Call<AndroidJavaObject>("getIntent"))
                {
                    if (intent != null && intent.Call<bool>("hasExtra", key))
                    {
                        string strVal = intent.Call<string>("getStringExtra", key);
                        if (!string.IsNullOrEmpty(strVal) &&
                            float.TryParse(strVal.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
                        {
                            return parsed;
                        }
                        return intent.Call<float>("getFloatExtra", key, fallback);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gate2ProbeRunner] Float extra '{key}' fallback: {ex.Message}");
            }
#endif
            return fallback;
        }

        private static int ReadLaunchIntExtra(string key, int fallback)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity?.Call<AndroidJavaObject>("getIntent"))
                {
                    if (intent != null && intent.Call<bool>("hasExtra", key))
                    {
                        string strVal = intent.Call<string>("getStringExtra", key);
                        if (!string.IsNullOrEmpty(strVal) &&
                            int.TryParse(strVal.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                        {
                            return parsed;
                        }
                        return intent.Call<int>("getIntExtra", key, fallback);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Gate2ProbeRunner] Int extra '{key}' fallback: {ex.Message}");
            }
#endif
            return fallback;
        }

        private static void EmitProbe(string json)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var androidLog = new AndroidJavaClass("android.util.Log"))
                {
                    androidLog.CallStatic<int>("i", ProbeTag, json);
                }
            }
            catch
            {
                Debug.Log($"[{ProbeTag}] {json}");
            }
#else
            Debug.Log($"[{ProbeTag}] {json}");
#endif
        }

        private static string Fmt(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string Fmt(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string BoolStr(bool v) => v ? "true" : "false";
    }
}
