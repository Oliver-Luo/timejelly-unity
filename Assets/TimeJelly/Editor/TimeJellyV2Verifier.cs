using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using ByteDance.PICO.SpatialAdapter;
using TimeJelly.Input;
using TimeJelly.Sim;
using TimeJelly.Visual;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace TimeJelly.Editor
{
    /// <summary>
    /// Automated v2.0.0 CI Verifier for TimeJelly (com.oliverluo.timejelly).
    /// Headless -executeMethod entry points:
    /// - TimeJelly.Editor.TimeJellyV2Verifier.RunAllChecks       (Full CI gate + 1,000-run determinism across all 24 levels)
    /// - TimeJelly.Editor.TimeJellyV2Verifier.RunQuickVerify     (Full CI gate + 25-run determinism smoke)
    /// - TimeJelly.Editor.TimeJellyV2Verifier.RunDeterminism1000 (Dedicated 1,000-run hash verification across all 24 levels)
    /// </summary>
    public static class TimeJellyV2Verifier
    {
        private const string ScenePath = "Assets/Scenes/TimeJellyMain.unity";
        private const string MaterialsDir = "Assets/TimeJelly/Generated/Materials";

        [MenuItem("TimeJelly/4. Run Full v2.0.0 CI Verifier (1000x Determinism)")]
        public static void RunAllChecks()
        {
            int runs = ResolveDeterminismRunCount(defaultRuns: 1000);
            RunSuite(runs);
        }

        [MenuItem("TimeJelly/5. Run Quick v2.0.0 CI Verifier (25x Determinism)")]
        public static void RunQuickVerify()
        {
            RunSuite(determinismRuns: 25);
        }

        public static void RunDeterminism1000()
        {
            var failures = new List<string>();
            VerifyDeterminism(TimeJellyLevels.CreateAllLevels(), runsPerLevel: 1000, failures);
            if (failures.Count > 0)
                throw new Exception("[TimeJellyV2Verifier] Determinism1000 FAILED:\n - " + string.Join("\n - ", failures));
            Debug.Log("[TimeJellyV2Verifier] PASS: All 24 reference solutions yielded bit-identical end-state hashes across 1,000 runs each!");
        }

        private static void RunSuite(int determinismRuns)
        {
            var totalSw = Stopwatch.StartNew();
            var failures = new List<string>();

            // Ensure scene is freshly baked before auditing scene invariants
            TimeJellySceneBuilder.BuildSceneOnly();

            LevelSpec[] levels = TimeJellyLevels.CreateAllLevels();
            VerifySceneAndSpatialInvariants(levels, failures);
            Verify24LevelsAnd72Endings(levels, failures);
            VerifyCodexPersistenceAndCorruptFallback(levels, failures);
            VerifyPoseTableZeroAlloc(levels, failures);
            VerifyPastSelfRingBuffer(failures);
            VerifyAnalyticGhostArcZeroAlloc(levels, failures);
            VerifyDeterminism(levels, determinismRuns, failures);
            VerifySourceHygiene(failures);

            totalSw.Stop();

            if (failures.Count > 0)
            {
                string report = string.Join("\n - ", failures);
                throw new Exception(
                    $"[TimeJellyV2Verifier] FAILED ({failures.Count} issue(s) in {totalSw.Elapsed.TotalSeconds:0.0}s):\n - {report}");
            }

            Debug.Log(
                $"[TimeJellyV2Verifier] ALL V2.0.0 GATES PASSED in {totalSw.Elapsed.TotalSeconds:0.0}s! " +
                $"(24 levels, 72/72 endings, 24 Gold Bells, {determinismRuns}x determinism hash verified, 0 B GC scrub, 0 Instantiate, 0 HLSL, 0 LineRenderer, 2 SpatialCameras [Full+Shared])");
        }

        // =========================================================================
        // Check 1: Scene & SpatialAdapter Invariants + Space-as-Time + v3.0.0 Gates
        // =========================================================================
        private static void VerifySceneAndSpatialInvariants(LevelSpec[] levels, List<string> failures)
        {
            if (!File.Exists(ScenePath))
            {
                failures.Add($"Missing baked scene at {ScenePath}");
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // 1. Dual SpatialCameras: 1 Unconstrained (Full Space, OpenWindowOnLoad=true) + 1 Constrained (Shared Space, OpenWindowOnLoad=false)
            SpatialCamera[] cams = UnityEngine.Object.FindObjectsByType<SpatialCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            SpatialCamera fullCam = null;
            SpatialCamera sharedCam = null;
            if (cams.Length != 2)
            {
                failures.Add($"Expected exactly 2 SpatialCameras (Full + Shared), found {cams.Length}.");
            }
            else
            {
                for (int i = 0; i < cams.Length; ++i)
                {
                    if (cams[i].OutputConfiguration == null)
                    {
                        failures.Add($"SpatialCamera '{cams[i].name}' is missing OutputConfiguration.");
                        continue;
                    }
                    if (cams[i].OutputConfiguration.mode == SpatialCamera.CameraMode.Unconstrained)
                        fullCam = cams[i];
                    else if (cams[i].OutputConfiguration.mode == SpatialCamera.CameraMode.Constrained)
                        sharedCam = cams[i];
                }

                if (fullCam == null)
                    failures.Add("Missing Unconstrained (Full Space) SpatialCamera.");
                else if (!fullCam.OpenWindowOnLoad)
                    failures.Add("Full Space (Unconstrained) SpatialCamera must have OpenWindowOnLoad=true.");

                if (sharedCam == null)
                    failures.Add("Missing Constrained (Shared Space) SpatialCamera.");
                else
                {
                    if (sharedCam.OpenWindowOnLoad)
                        failures.Add("Shared Space (Constrained) SpatialCamera must have OpenWindowOnLoad=false.");

                    Vector3 dims = sharedCam.Dimensions;
                    Vector3 outDims = sharedCam.OutputConfiguration.outputDimensions;
                    if (dims.x <= 0.1f || dims.y <= 0.1f || dims.z <= 0.1f ||
                        outDims.x <= 0.1f || outDims.y <= 0.1f || outDims.z <= 0.1f)
                    {
                        failures.Add($"Shared Space camera dimensions invalid: dims={dims}, outDims={outDims}.");
                    }
                    else
                    {
                        float sx = outDims.x / dims.x;
                        float sy = outDims.y / dims.y;
                        float sz = outDims.z / dims.z;
                        if (Mathf.Abs(sx - sy) > 0.002f || Mathf.Abs(sy - sz) > 0.002f)
                            failures.Add($"Shared Space camera stretches aspect ratio: scale=({sx:0.000}, {sy:0.000}, {sz:0.000}), must be 1:1 uniform.");
                        if (Vector3.Distance(outDims, new Vector3(1.36f, 1.02f, 0.60f)) > 0.002f)
                            failures.Add($"Shared Space outputDimensions expected (1.36, 1.02, 0.60), got {outDims}.");
                    }
                }

                if (fullCam != null && sharedCam != null && fullCam.OutputConfiguration == sharedCam.OutputConfiguration)
                    failures.Add("Full Space and Shared Space cameras must reference distinct SpatialCameraConfiguration assets.");
            }

            // 2. Zero LineRenderer / TrailRenderer
            LineRenderer[] lines = UnityEngine.Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            TrailRenderer[] trails = UnityEngine.Object.FindObjectsByType<TrailRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (lines.Length > 0) failures.Add($"Forbidden LineRenderer count={lines.Length} (must be 0).");
            if (trails.Length > 0) failures.Add($"Forbidden TrailRenderer count={trails.Length} (must be 0).");

            // 3. Zero Cast Shadows & Zero custom HLSL shaders
            MeshRenderer[] renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int shadowViolations = 0;
            int shaderViolations = 0;
            for (int i = 0; i < renderers.Length; ++i)
            {
                MeshRenderer mr = renderers[i];
                if (mr.shadowCastingMode != ShadowCastingMode.Off)
                    shadowViolations++;
                Material mat = mr.sharedMaterial;
                if (mat != null && mat.shader != null)
                {
                    string sn = mat.shader.name;
                    if (sn != "Universal Render Pipeline/Lit" && sn != "Universal Render Pipeline/Unlit")
                        shaderViolations++;
                }
            }
            if (shadowViolations > 0) failures.Add($"Found {shadowViolations} MeshRenderers with Cast Shadows enabled.");
            if (shaderViolations > 0) failures.Add($"Found {shaderViolations} MeshRenderers using non-URP-Lit/Unlit shaders.");

            // 4. Material library count <= 40
            string[] matFiles = Directory.Exists(MaterialsDir)
                ? Directory.GetFiles(MaterialsDir, "*.mat", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();
            if (matFiles.Length == 0 || matFiles.Length > 40)
                failures.Add($"Shared material count must be in [1..40], found {matFiles.Length}.");

            // 5. Stage controller & pooled subsystems (16 AudioSources, Single-Mesh Past-Self Silhouette, 32-pt Ghost Arc, <=2 Draw Call Codex Wall)
            var stage = UnityEngine.Object.FindFirstObjectByType<TimeJellyStageController>();
            var audio = UnityEngine.Object.FindFirstObjectByType<TimeJellyAudio>();
            int codexDrawCalls = 0;
            bool avatarClearAll24 = false;

            if (stage == null)
            {
                failures.Add("Missing TimeJellyStageController in scene.");
            }
            else
            {
                if (stage.worldlineCapsules == null || stage.worldlineCapsules.Length != SimConstants.MaxWorldlineCapsules)
                    failures.Add($"Expected {SimConstants.MaxWorldlineCapsules} pooled worldline capsules.");
                if (stage.ghostArcSegments == null || stage.ghostArcSegments.Length != SimConstants.AnalyticGhostArcPoints)
                    failures.Add($"Expected {SimConstants.AnalyticGhostArcPoints} pooled analytic Ghost Trajectory Arc segments.");
                if (stage.chapterFloorObjects == null || stage.chapterFloorObjects.Length != 4)
                    failures.Add("Expected 4 distinct chapter floor decks sharing ChapterAtlas.");
                if (stage.chapterBackdropObjects == null || stage.chapterBackdropObjects.Length != 4)
                    failures.Add("Expected 4 distinct chapter atmospheric backdrops sharing ChapterBackdropAtlas.");

                // Single-Mesh Translucent Past-Self Silhouette on ONE material (zero multi-part robot seams!)
                if (stage.pastSelfGhostRoot == null || stage.pastSelfSilhouetteRenderer == null || stage.pastSelfSilhouetteRenderer.sharedMaterial == null)
                {
                    failures.Add("Missing single-mesh translucent PastSelfSilhouette or its shared material.");
                }
                else
                {
                    MeshRenderer[] ghostRends = stage.pastSelfGhostRoot.GetComponentsInChildren<MeshRenderer>(true);
                    if (ghostRends.Length != 1)
                        failures.Add($"PastSelfGhostAvatar must be a single sculpted mesh (1 MeshRenderer), found {ghostRends.Length}.");

                    // Automated 24-level start zero-intersection check (Avatar vs Chamber Left Wall, Left Menu Panel & Bottom Rail!)
                    MeshFilter silMf = stage.pastSelfSilhouetteRenderer.GetComponent<MeshFilter>();
                    Bounds localB = silMf != null && silMf.sharedMesh != null
                        ? silMf.sharedMesh.bounds
                        : new Bounds(Vector3.zero, new Vector3(0.26f, 0.52f, 0.18f));
                    Bounds chamberBounds = new Bounds(SimConstants.NowStageCenter, new Vector3(0.624f, 0.500f, 0.440f));
                    Bounds l24MenuBounds = new Bounds(new Vector3(-0.76f, 1.272f, 1.16f), new Vector3(0.186f, 0.344f, 0.044f));

                    int intersections = 0;
                    for (int lv = 0; lv < levels.Length; ++lv)
                    {
                        if (!levels[lv].isPastSelfFinale)
                            continue; // Inactive on L01-L23 -> zero intersection!

                        Vector3 anchor = SimConstants.PastSelfAnchorWorldPos;
                        // Conservative world AABB accounting for 3/4 yaw rotation around Y
                        float maxHoriz = Mathf.Max(localB.extents.x, localB.extents.z);
                        Bounds avatarWorld = new Bounds(
                            anchor + new Vector3(0f, localB.center.y, 0f),
                            new Vector3(maxHoriz * 2.0f, localB.size.y, maxHoriz * 2.0f));

                        if (avatarWorld.Intersects(chamberBounds))
                        {
                            intersections++;
                            failures.Add($"{levels[lv].levelId}: Past-Self silhouette intersects chamber left wall! avatarMaxX={avatarWorld.max.x:0.000} vs chamberMinX={chamberBounds.min.x:0.000}");
                        }
                        if (avatarWorld.Intersects(l24MenuBounds))
                        {
                            intersections++;
                            failures.Add($"{levels[lv].levelId}: Past-Self silhouette intersects left menu panel! avatarMinX={avatarWorld.min.x:0.000} vs menuMaxX={l24MenuBounds.max.x:0.000}");
                        }
                        if (avatarWorld.min.y <= SimConstants.TimeRailCenter.y + 0.03f)
                        {
                            intersections++;
                            failures.Add($"{levels[lv].levelId}: Past-Self silhouette clips bottom time rail! avatarMinY={avatarWorld.min.y:0.000} vs railY={SimConstants.TimeRailCenter.y:0.000}");
                        }
                    }
                    avatarClearAll24 = intersections == 0;
                }

                // Real-Wall 72-Ending Codex Grid draw-call gate (<= 2 draw calls!)
                if (stage.codexWallRoot == null || stage.codexGridMeshFilter == null || stage.codexGridMeshFilter.sharedMesh == null)
                {
                    failures.Add("Missing Real-Wall 72-Ending Codex Wall or batched grid mesh.");
                }
                else
                {
                    codexDrawCalls = stage.codexWallRoot.GetComponentsInChildren<MeshRenderer>(true).Length;
                    if (codexDrawCalls < 1 || codexDrawCalls > SimConstants.CodexWallMaxDrawCalls)
                        failures.Add($"Codex Wall draw calls must be <= {SimConstants.CodexWallMaxDrawCalls}, found {codexDrawCalls}.");
                    int expectedVerts = SimConstants.TotalEndingCount * TimeJellyProceduralAssets.CodexCubeVertexCount;
                    if (stage.codexGridMeshFilter.sharedMesh.vertexCount != expectedVerts)
                        failures.Add($"CodexWallGrid72 expected {expectedVerts} vertices (72 cubes), found {stage.codexGridMeshFilter.sharedMesh.vertexCount}.");
                }

                if (stage.jellyShellRenderers == null || stage.jellyShellRenderers.Length != 2)
                {
                    failures.Add("Expected exactly 2 nested cyan Fresnel jelly shells.");
                }
                else
                {
                    int rq0 = stage.jellyShellRenderers[0]?.sharedMaterial?.renderQueue ?? -1;
                    int rq1 = stage.jellyShellRenderers[1]?.sharedMaterial?.renderQueue ?? -1;
                    if (rq0 != 3000 || rq1 != 3001)
                        failures.Add($"JellyShell renderQueues expected [3000, 3001], got [{rq0}, {rq1}].");
                }
                if (stage.jellyEdgeRibRenderers == null || stage.jellyEdgeRibRenderers.Length != 12)
                    failures.Add("Expected 12 chapter-tinted jelly edge ribs.");

                // Dual-space wiring, Shared readability boost/restore, active renderer budgets, & 3-tier EMA governor!
                if (stage.fullSpaceCamera != fullCam || stage.sharedSpaceCamera != sharedCam)
                    failures.Add("TimeJellyStageController fullSpaceCamera / sharedSpaceCamera references do not match scene cameras.");
                if (stage.spaceModeButtonText == null || stage.spaceModeButtonBorderRenderer == null)
                    failures.Add("Missing spaceModeButtonText or spaceModeButtonBorderRenderer on TimeJellyStageController.");
                if (stage.controlButtonTexts == null || stage.controlButtonTexts.Length != 5)
                    failures.Add($"Expected 5 controlButtonTexts on TimeJellyStageController, found {stage.controlButtonTexts?.Length ?? 0}.");
                if (stage.controlButtonColliders == null || stage.controlButtonColliders.Length != 5)
                    failures.Add($"Expected 5 controlButtonColliders on TimeJellyStageController, found {stage.controlButtonColliders?.Length ?? 0}.");
                if (stage.railTickTextComponents == null || stage.railTickTextComponents.Length != 5)
                    failures.Add($"Expected 5 railTickTextComponents on TimeJellyStageController, found {stage.railTickTextComponents?.Length ?? 0}.");

                CountSceneActiveRenderers(out int fullActiveMR, out int fullActiveTrans, out int totalSceneMR);
                if (fullActiveMR > 120)
                    failures.Add($"Full Space startup active MeshRenderers={fullActiveMR} exceeds <= 120 GPU target.");
                if (fullActiveTrans > 35)
                    failures.Add($"Full Space startup active Transparent Renderers={fullActiveTrans} exceeds <= 35 GPU target.");

                // Verify zero asymmetric Z AABB meshes across entire scene (PICO SpatialAdapter right-handed Z-flip safety!)
                MeshFilter[] allMfs = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var checkedMeshes = new HashSet<Mesh>();
                int asymZCount = 0;
                for (int m = 0; m < allMfs.Length; ++m)
                {
                    Mesh mesh = allMfs[m]?.sharedMesh;
                    if (mesh == null || !checkedMeshes.Add(mesh)) continue;
                    Bounds b = mesh.bounds;
                    if (Mathf.Abs(b.min.z + b.max.z) > 0.002f)
                    {
                        asymZCount++;
                        failures.Add($"Mesh '{mesh.name}' has asymmetric Z AABB [{b.min.z:0.0000}, {b.max.z:0.0000}] (must be origin-symmetric!).");
                    }
                }

                // Verify matched 512x512 PBR maps on every textured URP/Lit material (Metal UnityGLTF parity rule!)
                int pbrLitCount = 0;
                for (int i = 0; i < matFiles.Length; ++i)
                {
                    Material mAsset = AssetDatabase.LoadAssetAtPath<Material>(matFiles[i].Replace("\\", "/"));
                    if (mAsset == null || mAsset.shader == null || mAsset.shader.name != "Universal Render Pipeline/Lit")
                        continue;
                    Texture baseTex = mAsset.GetTexture("_BaseMap");
                    Texture bumpTex = mAsset.GetTexture("_BumpMap");
                    Texture msTex = mAsset.GetTexture("_MetallicGlossMap");
                    if (baseTex == null && bumpTex == null && msTex == null)
                        continue; // Pure scalar emissive status accent (zero texture mismatch risk)
                    pbrLitCount++;
                    if (baseTex == null || bumpTex == null || msTex == null)
                    {
                        failures.Add($"URP/Lit material '{mAsset.name}' partial PBR slots (Base={baseTex != null}, Norm={bumpTex != null}, MS={msTex != null}).");
                    }
                    else if (baseTex.width != 512 || baseTex.height != 512 ||
                             bumpTex.width != 512 || bumpTex.height != 512 ||
                             msTex.width != 512 || msTex.height != 512)
                    {
                        failures.Add($"URP/Lit material '{mAsset.name}' PBR texture sizes mismatch (must all be 512x512).");
                    }
                }
                if (pbrLitCount < 8)
                    failures.Add($"Expected >= 8 full 512x512 PBR Lit materials, found {pbrLitCount}.");

                // Verify sculpted hero BellDome mesh (>= 10,000 tris & strictly origin-symmetric Z AABB!)
                MeshFilter bellDomeMf = stage.nowBellVisual.domeRenderer != null
                    ? stage.nowBellVisual.domeRenderer.GetComponent<MeshFilter>()
                    : null;
                if (bellDomeMf == null || bellDomeMf.sharedMesh == null)
                {
                    failures.Add("Missing sculpted hero BellDome MeshFilter on NowGoalBell.");
                }
                else
                {
                    int bellTris = bellDomeMf.sharedMesh.triangles.Length / 3;
                    Bounds bellB = bellDomeMf.sharedMesh.bounds;
                    if (bellTris < 10000)
                        failures.Add($"Expected sculpted hero BellDome >= 10,000 tris, found {bellTris}.");
                    if (Mathf.Abs(bellB.min.z + bellB.max.z) > 0.0005f)
                        failures.Add($"Sculpted BellDome Z AABB not symmetric: [{bellB.min.z:0.00000}, {bellB.max.z:0.00000}].");
                }

                // Verify CodexSummaryLabel sits cleanly IN FRONT OF and BELOW the EndingBox pink tray in Full Space!
                VerifyCodexSummaryClearance(stage.codexSummaryText, expectedHalfH: 0.025f, "Full", failures);

                // Verify v5.0.0 Smooth01 Fresnel texture fixes (GhostAvatarCyan & JellyFresnelEdge), roadshow label, and version!
                VerifyFresnelTexturesAndV5Polish(stage, failures);

                int sharedActiveMR = -1;
                int sharedActiveTrans = -1;
                int tier1ActiveMR = -1;
                int tier1ActiveTrans = -1;
                int tier2ActiveMR = -1;
                int tier2ActiveTrans = -1;

                int spaceEvents = 0;
                SpaceModeChangeTelemetry lastEvt = default;
                Action<SpaceModeChangeTelemetry> onSpace = evt => { spaceEvents++; lastEvt = evt; };
                stage.OnSpaceModeChanged += onSpace;
                try
                {
                    if (stage.IsSharedSpace)
                        failures.Add("Stage must boot in Full Space (IsSharedSpace == false).");
                    if (stage.codexWallRoot == null || !stage.codexWallRoot.gameObject.activeSelf)
                        failures.Add("CodexWallRoot must be active in initial Full Space mode.");

                    // Verify baseline Full Space text sizes & collider height (62.4 mm)
                    VerifyTextSize(stage.stageHeaderText, 32, "Full StageHeaderLabel", failures);
                    VerifyTextSize(stage.endingHeaderText, 26, "Full EndingHeaderLabel", failures);
                    VerifyTextSize(stage.codexSummaryText, 22, "Full CodexSummaryLabel", failures);
                    if (stage.controlButtonTexts != null && stage.controlButtonTexts.Length > 0)
                        VerifyTextSize(stage.controlButtonTexts[0], 24, "Full ControlBtn[0]", failures);
                    if (stage.controlButtonColliders != null && stage.controlButtonColliders.Length > 0)
                        VerifyColliderHeightMm(stage.controlButtonColliders[0], 62.4f, "Full ControlBtn[0]", failures);

                    bool toShared = stage.ToggleSpaceMode("verifier_to_shared", bypassDebounce: true);
                    if (!toShared || !stage.IsSharedSpace)
                        failures.Add("ToggleSpaceMode() failed to transition Full -> Shared.");
                    if (stage.codexWallRoot != null && stage.codexWallRoot.gameObject.activeSelf)
                        failures.Add("CodexWallRoot must be hidden when switched to Shared Space.");
                    if (stage.spaceModeButtonText != null && ReadNativeText(stage.spaceModeButtonText) != "切回全空间")
                        failures.Add($"Expected space toggle button text '切回全空间' in Shared Space, got '{ReadNativeText(stage.spaceModeButtonText)}'.");
                    if (spaceEvents != 1 || lastEvt.modeName != "Shared" || lastEvt.cameraModeName != "Constrained" || lastEvt.codexWallVisible)
                        failures.Add($"Unexpected SPACE_MODE_CHANGED telemetry on Full->Shared (events={spaceEvents}, mode={lastEvt.modeName}, cam={lastEvt.cameraModeName}).");

                    // Verify Shared Space boosted text sizes, 74mm colliders, shell/dust/shadow simplification, and <= 90 MR!
                    VerifyTextSize(stage.stageHeaderText, 36, "Shared StageHeaderLabel", failures);
                    VerifyTextSize(stage.endingHeaderText, 34, "Shared EndingHeaderLabel", failures);
                    VerifyTextSize(stage.codexSummaryText, 32, "Shared CodexSummaryLabel", failures);
                    VerifyCodexSummaryClearance(stage.codexSummaryText, expectedHalfH: 0.032f, "Shared", failures);
                    if (stage.controlButtonTexts != null)
                        for (int b = 0; b < stage.controlButtonTexts.Length; ++b)
                            VerifyTextSize(stage.controlButtonTexts[b], 32, $"Shared ControlBtn[{b}]", failures);
                    if (stage.railTickTextComponents != null)
                        for (int t = 0; t < stage.railTickTextComponents.Length; ++t)
                            VerifyTextSize(stage.railTickTextComponents[t], 32, $"Shared RailTick[{t}]", failures);
                    if (stage.controlButtonColliders != null)
                        for (int b = 0; b < stage.controlButtonColliders.Length; ++b)
                            VerifyColliderHeightMm(stage.controlButtonColliders[b], 74.0f, $"Shared ControlBtn[{b}]", failures);
                    if (stage.jellyShellRenderers != null && stage.jellyShellRenderers.Length >= 2)
                    {
                        if (!stage.jellyShellRenderers[0].gameObject.activeSelf)
                            failures.Add("Shared Space must keep outer JellyShell_0 active.");
                        if (stage.jellyShellRenderers[1].gameObject.activeSelf)
                            failures.Add("Shared Space must disable inner JellyShell_1.");
                    }
                    if (stage.dustMotes != null)
                        for (int d = 0; d < stage.dustMotes.Length; ++d)
                            if (stage.dustMotes[d] != null && stage.dustMotes[d].gameObject.activeSelf)
                                failures.Add($"Shared Space must disable DustMote[{d}].");

                    CountSceneActiveRenderers(out sharedActiveMR, out sharedActiveTrans, out _);
                    if (sharedActiveMR > 85)
                        failures.Add($"Shared Space active MeshRenderers={sharedActiveMR} exceeds <= 85 GPU target.");
                    if (sharedActiveTrans > 8)
                        failures.Add($"Shared Space active Transparent Renderers={sharedActiveTrans} exceeds <= 8 overdraw target.");

                    bool toFull = stage.ToggleSpaceMode("verifier_to_full", bypassDebounce: true);
                    if (!toFull || stage.IsSharedSpace)
                        failures.Add("ToggleSpaceMode() failed to transition Shared -> Full.");
                    if (stage.codexWallRoot == null || !stage.codexWallRoot.gameObject.activeSelf)
                        failures.Add("CodexWallRoot must be restored cleanly when returning to Full Space.");
                    if (stage.spaceModeButtonText != null && ReadNativeText(stage.spaceModeButtonText) != "切至桌案窗")
                        failures.Add($"Expected space toggle button text '切至桌案窗' in Full Space, got '{ReadNativeText(stage.spaceModeButtonText)}'.");
                    if (spaceEvents != 2 || lastEvt.modeName != "Full" || lastEvt.cameraModeName != "Unconstrained" || !lastEvt.codexWallVisible)
                        failures.Add($"Unexpected SPACE_MODE_CHANGED telemetry on Shared->Full (events={spaceEvents}, mode={lastEvt.modeName}, cam={lastEvt.cameraModeName}).");

                    // Verify clean restore to Full Space readability & collider heights
                    VerifyTextSize(stage.stageHeaderText, 32, "Restored Full StageHeaderLabel", failures);
                    VerifyTextSize(stage.endingHeaderText, 26, "Restored Full EndingHeaderLabel", failures);
                    VerifyTextSize(stage.codexSummaryText, 22, "Restored Full CodexSummaryLabel", failures);
                    VerifyCodexSummaryClearance(stage.codexSummaryText, expectedHalfH: 0.025f, "Restored Full", failures);
                    if (stage.controlButtonTexts != null)
                        for (int b = 0; b < stage.controlButtonTexts.Length; ++b)
                            VerifyTextSize(stage.controlButtonTexts[b], 24, $"Restored Full ControlBtn[{b}]", failures);
                    if (stage.controlButtonColliders != null)
                        for (int b = 0; b < stage.controlButtonColliders.Length; ++b)
                            VerifyColliderHeightMm(stage.controlButtonColliders[b], 62.4f, $"Restored Full ControlBtn[{b}]", failures);
                    if (stage.jellyShellRenderers != null && stage.jellyShellRenderers.Length >= 2 && !stage.jellyShellRenderers[1].gameObject.activeSelf)
                        failures.Add("Inner JellyShell_1 must restore cleanly when returning to Full Space Tier 0.");
                }
                catch (Exception ex)
                {
                    failures.Add($"ToggleSpaceMode() threw exception during Full->Shared->Full transition: {ex.Message}");
                }
                finally
                {
                    stage.OnSpaceModeChanged -= onSpace;
                }

                // Zero-GC 3-Tier EMA Frame-Time Governor deterministic verification (14.5/18.0 down, 11.5/14.0 up)
                VerifyAdaptiveGovernor(stage, out tier1ActiveMR, out tier1ActiveTrans, out tier2ActiveMR, out tier2ActiveTrans, failures);

                Debug.Log(
                    $"[TimeJellyV2Verifier] GPU, PBR & Readability Audit: totalMR={totalSceneMR}, pbrLitMats={pbrLitCount}, asymZMeshes={asymZCount}, " +
                    $"FullT0={fullActiveMR} (trans={fullActiveTrans}), SharedT0={sharedActiveMR} (trans={sharedActiveTrans}), " +
                    $"FullT1={tier1ActiveMR} (trans={tier1ActiveTrans}), FullT2={tier2ActiveMR} (trans={tier2ActiveTrans}) OK");
            }

            if (audio == null || audio.voicePool == null || audio.voicePool.Length != SimConstants.AudioVoicePoolSize)
                failures.Add($"Expected {SimConstants.AudioVoicePoolSize} pre-baked pooled AudioSources on TimeJellyAudio.");

            // 6. Independently grabbable spatial panel handles + Roadshow + Shared/Full Space toggle button
            TimeJellyInteractable[] interactables = UnityEngine.Object.FindObjectsByType<TimeJellyInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            bool hasGrabFreeze = false, hasGrabEnding = false, hasGrabPinned = false, hasRoadshow = false, hasToggleSpace = false;
            for (int i = 0; i < interactables.Length; ++i)
            {
                switch (interactables[i].kind)
                {
                    case InteractableKind.GrabPanelFreeze: hasGrabFreeze = true; break;
                    case InteractableKind.GrabPanelEnding: hasGrabEnding = true; break;
                    case InteractableKind.GrabPanelPinned: hasGrabPinned = true; break;
                    case InteractableKind.ButtonRoadshow: hasRoadshow = true; break;
                    case InteractableKind.ButtonToggleSpace: hasToggleSpace = true; break;
                }
            }
            if (!hasGrabFreeze) failures.Add("Missing GrabPanelFreeze handle for independent multi-panel positioning.");
            if (!hasGrabEnding) failures.Add("Missing GrabPanelEnding handle for independent multi-panel positioning.");
            if (!hasGrabPinned) failures.Add("Missing GrabPanelPinned handle for Pinned Moment Boxes.");
            if (!hasRoadshow) failures.Add("Missing ButtonRoadshow quick trigger.");
            if (!hasToggleSpace) failures.Add("Missing ButtonToggleSpace Shared<->Full Space toggle trigger.");

            // 7. Strict Space-as-Time horizontal bounds: t=2.0s, t=6.0s, Freeze & Ending panels strictly inside [0s, 8s]!
            float railHalf = SimConstants.TimeRailHalfLength; // 0.60m
            float x0 = -railHalf;
            float x2 = Mathf.Lerp(-railHalf, railHalf, 2.0f / 8.0f);
            float x6 = Mathf.Lerp(-railHalf, railHalf, 6.0f / 8.0f);
            float x8 = railHalf;
            if (!(x0 < x2 && x2 < x6 && x6 < x8))
                failures.Add($"Rail ticks out of order: 0s={x0}, 2s={x2}, 6s={x6}, 8s={x8}");

            float endingRightEdge = SimConstants.EndingBoxCenter.x + SimConstants.EndingBoxWidth * 0.5f;
            float controlsLeftEdge = SimConstants.ControlsPanelCenter.x - 0.08f;
            if (endingRightEdge > x8 + 0.001f)
                failures.Add($"EndingBox right edge ({endingRightEdge:0.000}) exceeds 8s tick ({x8:0.000})!");
            if (controlsLeftEdge < x0 - 0.001f)
                failures.Add($"ControlsPanel left edge ({controlsLeftEdge:0.000}) precedes 0s tick ({x0:0.000})!");

            float walkHalf = SimConstants.WalkIntoTimeRailHalfLength; // 1.50m
            float walkX2 = Mathf.Lerp(-walkHalf, walkHalf, 2.0f / 8.0f);
            float walkX6 = Mathf.Lerp(-walkHalf, walkHalf, 6.0f / 8.0f);
            if (!(walkX2 > -walkHalf && walkX6 < walkHalf))
                failures.Add($"Room-scale ticks out of bounds: 2s={walkX2}, 6s={walkX6} vs +/-{walkHalf}");

            // 8. Verify PhysX Enhanced Determinism enabled in DynamicsManager.asset
            string dynPath = "ProjectSettings/DynamicsManager.asset";
            if (!File.Exists(dynPath) || !File.ReadAllText(dynPath).Contains("m_EnableEnhancedDeterminism: 1"))
                failures.Add("ProjectSettings/DynamicsManager.asset must have m_EnableEnhancedDeterminism: 1 for 1000-run determinism.");

            Debug.Log($"[TimeJellyV2Verifier] Check 1 (Scene & Invariants): cams={cams.Length} (Full+Shared), renderers={renderers.Length}, mats={matFiles.Length}, audioVoices={audio?.voicePool?.Length ?? 0}, codexDrawCalls={codexDrawCalls}, avatarClearAll24={avatarClearAll24}, railSpan={railHalf * 2f:0.00}m OK");
        }

        // =========================================================================
        // Check 2: 24 Levels Pool Cap + 72-Ending Reachability + materialCountDelta == 0
        // =========================================================================
        private static void Verify24LevelsAnd72Endings(LevelSpec[] levels, List<string> failures)
        {
            if (levels.Length != SimConstants.TotalLevelCount)
            {
                failures.Add($"Expected {SimConstants.TotalLevelCount} levels, found {levels.Length}.");
                return;
            }

            int[] chapterCounts = new int[SimConstants.ChapterCount];
            int matCountBefore = Resources.FindObjectsOfTypeAll<Material>().Length;

            var engine = new CausalPhysicsEngine();
            var buffer = new SimulationSnapshotBuffer();
            var codex = new TimeJellyCodex(levels);

            try
            {
                engine.Initialize();
                double maxCanonicalMs = 0.0;

                for (int i = 0; i < levels.Length; ++i)
                {
                    LevelSpec lvl = levels[i];
                    if (lvl.chapterIndex >= 0 && lvl.chapterIndex < chapterCounts.Length)
                        chapterCounts[lvl.chapterIndex]++;

                    // Pool budget verification per level
                    int boxes = 0, spheres = 0, cyls = 0, heroes = 0;
                    for (int b = 0; b < lvl.bodies.Length; ++b)
                    {
                        switch (lvl.bodies[b].shape)
                        {
                            case BodyShape.Sphere: spheres++; break;
                            case BodyShape.Cylinder: cyls++; break;
                            default: boxes++; break;
                        }
                        if (lvl.bodies[b].isHero) heroes++;
                    }
                    if (lvl.bodies.Length > SimConstants.MaxBodies || boxes > 24 || spheres > 4 || cyls > 2 || heroes > SimConstants.MaxHeroBodies)
                        failures.Add($"{lvl.levelId}: Exceeded pool bounds (total={lvl.bodies.Length}, box={boxes}, sph={spheres}, cyl={cyls}, hero={heroes}).");

                    // 1) Miss
                    engine.SimulateFullImmediate(lvl, LevelEditState.None(lvl.editableBodyIndex), buffer, out _);
                    codex.RecordEnding(i, lvl.levelId, buffer.endingType, 0, lvl.parEdits, buffer.goalReachedTime);
                    if (buffer.endingType != EndingType.Miss)
                        failures.Add($"{lvl.levelId}: Expected initial EndingType.Miss, got {buffer.endingType}.");

                    // 2) Bell (+ Gold within par)
                    engine.SimulateFullImmediate(lvl, lvl.canonicalEdit, buffer, out double solveMs);
                    if (solveMs > maxCanonicalMs) maxCanonicalMs = solveMs;
                    codex.RecordEnding(i, lvl.levelId, buffer.endingType, 1, lvl.parEdits, buffer.goalReachedTime);
                    if (buffer.endingType != EndingType.Bell || !buffer.goalReached)
                        failures.Add($"{lvl.levelId}: Canonical edit expected EndingType.Bell, got {buffer.endingType} (disp={buffer.maxGoalDisplacement:0.000}, tilt={buffer.maxGoalTiltDeg:0.0}).");
                    if (solveMs >= 120.0)
                        failures.Add($"{lvl.levelId}: Canonical sim time {solveMs:0.00}ms >= 120ms budget.");

                    // 3) Paradox
                    engine.SimulateFullImmediate(lvl, lvl.paradoxEdit, buffer, out _);
                    codex.RecordEnding(i, lvl.levelId, buffer.endingType, 1, lvl.parEdits, buffer.goalReachedTime);
                    if (buffer.endingType != EndingType.Paradox || !buffer.paradoxTriggered)
                        failures.Add($"{lvl.levelId}: Paradox edit expected EndingType.Paradox, got {buffer.endingType}.");
                }

                for (int c = 0; c < chapterCounts.Length; ++c)
                {
                    if (chapterCounts[c] != SimConstants.LevelsPerChapter)
                        failures.Add($"Chapter {c + 1} expected {SimConstants.LevelsPerChapter} levels, found {chapterCounts[c]}.");
                }

                if (engine.PostLoadInstantiateCount != 0)
                    failures.Add($"PostLoadInstantiateCount must be 0, got {engine.PostLoadInstantiateCount}.");
                if (codex.UnlockedEndingCount != SimConstants.TotalEndingCount)
                    failures.Add($"Expected 72/72 reachable endings, got {codex.UnlockedEndingCount}/72.");
                if (codex.GoldBellCount != SimConstants.TotalLevelCount)
                    failures.Add($"Expected 24/24 Gold Bells within par, got {codex.GoldBellCount}/24.");

                int matCountAfter = Resources.FindObjectsOfTypeAll<Material>().Length;
                if (matCountAfter - matCountBefore != 0)
                    failures.Add($"materialCountDelta must be 0, got {matCountAfter - matCountBefore}.");

                Debug.Log($"[TimeJellyV2Verifier] Check 2 (24 Levels & 72 Endings): 72/72 unlocked, 24/24 Gold, maxSimMs={maxCanonicalMs:0.00}ms, matDelta=0, postLoadInstantiate=0 OK");
            }
            finally
            {
                engine.Dispose();
            }
        }

        // =========================================================================
        // Check 3: 72-Ending Codex Save/Load Round-Trip + Corrupt-Save Fallback
        // =========================================================================
        private static void VerifyCodexPersistenceAndCorruptFallback(LevelSpec[] levels, List<string> failures)
        {
            string tmpPath = Path.Combine(Path.GetTempPath(), $"timejelly_codex_ci_{Guid.NewGuid():N}.json");
            try
            {
                var writer = new TimeJellyCodex(levels);
                for (int i = 0; i < levels.Length; ++i)
                {
                    writer.RecordEnding(i, levels[i].levelId, EndingType.Miss, 0, levels[i].parEdits, -1f);
                    writer.RecordEnding(i, levels[i].levelId, EndingType.Bell, 1, levels[i].parEdits, 0.85f);
                    writer.RecordEnding(i, levels[i].levelId, EndingType.Paradox, 1, levels[i].parEdits, -1f);
                }

                if (!writer.SaveToFile(tmpPath))
                    failures.Add("Codex SaveToFile returned false.");

                var reader = new TimeJellyCodex(levels);
                if (!reader.LoadFromFile(tmpPath, levels))
                    failures.Add("Codex LoadFromFile returned false on valid JSON.");
                if (reader.UnlockedEndingCount != SimConstants.TotalEndingCount || reader.GoldBellCount != SimConstants.TotalLevelCount)
                    failures.Add($"Codex round-trip mismatch: endings={reader.UnlockedEndingCount}/72, gold={reader.GoldBellCount}/24.");

                // Corrupt JSON fallback check (must never throw and must fall back cleanly to 0/72!)
                File.WriteAllText(tmpPath, "{corrupt_json:::[[[not_valid");
                var corruptReader = new TimeJellyCodex(levels);
                bool loadedCorrupt = corruptReader.LoadFromFile(tmpPath, levels);
                if (loadedCorrupt || corruptReader.UnlockedEndingCount != 0)
                    failures.Add($"Corrupt-save fallback failed (loaded={loadedCorrupt}, endings={corruptReader.UnlockedEndingCount}).");

                File.WriteAllText(tmpPath, string.Empty);
                bool loadedEmpty = corruptReader.LoadFromFile(tmpPath, levels);
                if (loadedEmpty || corruptReader.UnlockedEndingCount != 0)
                    failures.Add("Empty-save fallback failed.");

                Debug.Log("[TimeJellyV2Verifier] Check 3 (Codex Round-Trip & Corrupt Fallback): 72/72 round-trip + corrupt/empty fallback OK");
            }
            finally
            {
                if (File.Exists(tmpPath)) File.Delete(tmpPath);
            }
        }

        // =========================================================================
        // Check 4: Preallocated Flat Pose Table (492 x 240) + 0 B GC Scrubbing
        // =========================================================================
        private static void VerifyPoseTableZeroAlloc(LevelSpec[] levels, List<string> failures)
        {
            var table = new PoseTimelineTable();
            if (table.TableByteSize < 3000000)
                failures.Add($"PoseTimelineTable byte size too small: {table.TableByteSize} bytes.");

            var engine = new CausalPhysicsEngine();
            var buffer = new SimulationSnapshotBuffer();
            try
            {
                engine.Initialize();
                engine.SimulateFullImmediate(levels[0], levels[0].canonicalEdit, buffer, out _);
                table.BakeFullFromSnapshot(buffer, levels[0]);
                table.CaptureCurrentAsGhost(buffer.bodyCount);

                // Warm up JIT before measuring per-scrub GC allocation
                table.SampleSlot(0, 1.0f, out Vector3 wp, out Quaternion wr);
                table.SampleShadow(0, 1.0f, out Vector3 wsp, out float wrad);

                long allocBefore = GC.GetAllocatedBytesForCurrentThread();
                float sink = wp.x + wr.w + wsp.x + wrad;
                for (int s = 0; s < 1000; ++s)
                {
                    float t = (s / 999f) * SimConstants.TotalDuration;
                    for (int b = 0; b < buffer.bodyCount; ++b)
                    {
                        table.SampleSlot(PoseTimelineTable.BodySlotBase + b, t, out Vector3 p, out Quaternion r);
                        sink += p.x + r.w;
                    }
                    table.SampleShadow(0, t, out Vector3 sp, out float rad);
                    sink += sp.x + rad;
                }
                long allocAfter = GC.GetAllocatedBytesForCurrentThread();
                long allocDelta = allocAfter - allocBefore;

                if (allocDelta != 0)
                    failures.Add($"PoseTimelineTable scrub allocated {allocDelta} bytes (must be 0 B GC!).");
                if (float.IsNaN(sink))
                    failures.Add("PoseTimelineTable produced NaN pose during scrub.");

                Debug.Log($"[TimeJellyV2Verifier] Check 4 (PoseTimelineTable): {PoseTimelineTable.ObjectCapacity}x{PoseTimelineTable.KeyframeCount} ({table.TableByteSize / (1024.0 * 1024.0):0.00} MiB), 1000-step scrub alloc={allocDelta} B OK");
            }
            finally
            {
                engine.Dispose();
            }
        }

        // =========================================================================
        // Check 5: PastSelfPoseRecorder 30 Hz 240-Slot Ring Buffer
        // =========================================================================
        private static void VerifyPastSelfRingBuffer(List<string> failures)
        {
            var rec = new PastSelfPoseRecorder();
            rec.TickRecord(SimConstants.PoseTableDt, Vector3.zero, Quaternion.identity, Vector3.forward);

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; ++i)
            {
                float t = i * SimConstants.PoseTableDt;
                rec.TickRecord(
                    SimConstants.PoseTableDt,
                    new Vector3(Mathf.Lerp(-0.75f, 0.75f, (i % 240) / 239f), 1.55f, 0.5f),
                    Quaternion.identity,
                    new Vector3(-0.75f, 1.18f, 0.80f));
            }
            rec.CommitLiveToPlayback(fallbackRehearsedWalkIfShort: false);
            bool sampledOk = rec.SamplePlayback(2.5f, out PlayerPoseSample sample);
            long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            if (!sampledOk || !sample.valid)
                failures.Add("PastSelfPoseRecorder failed to sample valid playback pose.");
            if (allocDelta != 0)
                failures.Add($"PastSelfPoseRecorder allocated {allocDelta} bytes (must be 0 B GC!).");

            Debug.Log($"[TimeJellyV2Verifier] Check 5 (PastSelf Ring Buffer): 240 slots @ 30Hz, alloc={allocDelta} B OK");
        }

        // =========================================================================
        // Check 5B: 32-Point Analytic Ballistic Ghost Trajectory Arc (0 B GC, 0 PhysX!)
        // =========================================================================
        private static void VerifyAnalyticGhostArcZeroAlloc(LevelSpec[] levels, List<string> failures)
        {
            var arc = new AnalyticGhostArc();
            // Warm up JIT once before measuring allocations
            arc.ComputeArc(levels[0], levels[0].canonicalEdit);

            int minPts = int.MaxValue;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 40; ++iter)
            {
                for (int i = 0; i < levels.Length; ++i)
                {
                    int pts = arc.ComputeArc(levels[i], levels[i].canonicalEdit);
                    if (pts < minPts) minPts = pts;
                }
            }
            long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

            if (allocDelta != 0)
                failures.Add($"AnalyticGhostArc allocated {allocDelta} bytes over 960 invocations (must be 0 B GC!).");
            if (minPts < 4)
                failures.Add($"AnalyticGhostArc produced too few points (minPts={minPts}).");

            Debug.Log($"[TimeJellyV2Verifier] Check 5B (Analytic Ghost Arc): {SimConstants.AnalyticGhostArcPoints}-pt closed-form across 24 levels (960 calls), minPts={minPts}, alloc={allocDelta} B OK");
        }

        // =========================================================================
        // Check 6: 1,000-Run Determinism Hash Gate Across All 24 Reference Solutions (WITH Ghost Arc ON!)
        // =========================================================================
        private static void VerifyDeterminism(LevelSpec[] levels, int runsPerLevel, List<string> failures)
        {
            var engine = new CausalPhysicsEngine();
            var buffer = new SimulationSnapshotBuffer();
            var ghostArc = new AnalyticGhostArc();
            var sw = Stopwatch.StartNew();

            try
            {
                engine.Initialize();
                var refFinalPoses = new BodyPoseSnapshot[SimConstants.MaxBodies];

                for (int i = 0; i < levels.Length; ++i)
                {
                    LevelSpec lvl = levels[i];
                    ulong referenceHash = 0UL;
                    EndingType refEnding = EndingType.None;
                    float refGoalTime = -1f;
                    int refCollisions = 0;
                    int firstMismatchRun = -1;
                    string mismatchDetail = null;

                    for (int r = 0; r < runsPerLevel; ++r)
                    {
                        // Run analytic Ghost Arc concurrently WITH every simulation pass to prove 0 PhysX coupling!
                        ghostArc.ComputeArc(lvl, lvl.canonicalEdit);
                        engine.SimulateFullImmediate(lvl, lvl.canonicalEdit, buffer, out _);
                        ulong h = buffer.ComputeEndStateHash();
                        int finalStep = Mathf.Max(0, buffer.simulatedSteps - 1);

                        if (r == 0)
                        {
                            referenceHash = h;
                            refEnding = buffer.endingType;
                            refGoalTime = buffer.goalReachedTime;
                            refCollisions = buffer.collisionCount;
                            for (int b = 0; b < buffer.bodyCount; ++b)
                                refFinalPoses[b] = buffer.GetPose(finalStep, b);
                        }
                        else if (h != referenceHash)
                        {
                            firstMismatchRun = r;
                            float maxPosDelta = 0f;
                            float maxRotDelta = 0f;
                            int worstBody = -1;
                            for (int b = 0; b < buffer.bodyCount; ++b)
                            {
                                BodyPoseSnapshot cur = buffer.GetPose(finalStep, b);
                                float dp = Vector3.Distance(cur.localPos, refFinalPoses[b].localPos);
                                float dr = Quaternion.Angle(cur.localRot, refFinalPoses[b].localRot);
                                if (dp > maxPosDelta || dr > maxRotDelta)
                                {
                                    if (dp > maxPosDelta) maxPosDelta = dp;
                                    if (dr > maxRotDelta) maxRotDelta = dr;
                                    worstBody = b;
                                }
                            }
                            mismatchDetail =
                                $"run#{r} hash=0x{h:X16} vs ref=0x{referenceHash:X16}, " +
                                $"ending={buffer.endingType}/{refEnding}, goalT={buffer.goalReachedTime:0.00}/{refGoalTime:0.00}, " +
                                $"col={buffer.collisionCount}/{refCollisions}, maxPosDelta={maxPosDelta:0.00000}m, maxRotDelta={maxRotDelta:0.000}deg (body={worstBody})";
                            break;
                        }
                    }

                    if (firstMismatchRun >= 0)
                    {
                        failures.Add($"{lvl.levelId}: Determinism hash diverged across {runsPerLevel} runs ({mismatchDetail})!");
                    }
                    else if ((i + 1) % 6 == 0)
                    {
                        Debug.Log($"[TimeJellyV2Verifier] Determinism Chapter {(i / 6) + 1} verified ({runsPerLevel} runs/level, latest {lvl.levelId} hash=0x{referenceHash:X16}, elapsed={sw.Elapsed.TotalSeconds:0.0}s)");
                    }
                }
            }
            finally
            {
                engine.Dispose();
            }
        }

        // =========================================================================
        // Check 7: Static Source Hygiene (0 HLSL, 0 LineRenderer, 0 runtime Instantiate)
        // =========================================================================
        private static void VerifySourceHygiene(List<string> failures)
        {
            if (Directory.Exists("Assets/TimeJelly"))
            {
                string[] shaders = Directory.GetFiles("Assets/TimeJelly", "*.shader", SearchOption.AllDirectories);
                string[] hlsls = Directory.GetFiles("Assets/TimeJelly", "*.hlsl", SearchOption.AllDirectories);
                if (shaders.Length > 0 || hlsls.Length > 0)
                    failures.Add($"Found custom shader/HLSL files under Assets/TimeJelly: {shaders.Length + hlsls.Length}.");
            }

            string[] runtimeScripts = Directory.Exists("Assets/TimeJelly/Scripts")
                ? Directory.GetFiles("Assets/TimeJelly/Scripts", "*.cs", SearchOption.AllDirectories)
                : Array.Empty<string>();

            string[] forbiddenRuntimeTokens =
            {
                "LineRenderer",
                "TrailRenderer",
                "MaterialPropertyBlock",
                ".Instantiate(",
                "Object.Instantiate(",
                "renderer.material"
            };

            for (int i = 0; i < runtimeScripts.Length; ++i)
            {
                string path = runtimeScripts[i];
                string text = File.ReadAllText(path);
                for (int t = 0; t < forbiddenRuntimeTokens.Length; ++t)
                {
                    string tok = forbiddenRuntimeTokens[t];
                    // Strip single-line comments before matching so documentation notes don't false-trigger
                    if (ContainsTokenOutsideComments(text, tok))
                        failures.Add($"Forbidden runtime token '{tok}' found in {path}.");
                }
            }

            Debug.Log($"[TimeJellyV2Verifier] Check 7 (Source Hygiene): scanned {runtimeScripts.Length} runtime scripts cleanly OK");
        }

        private static string ReadNativeText(ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText nt)
        {
            if (nt == null) return string.Empty;
            var so = new SerializedObject(nt);
            SerializedProperty prop = so.FindProperty("_text");
            return prop != null ? prop.stringValue : string.Empty;
        }

        private static int ReadNativeTextSize(ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText nt)
        {
            if (nt == null) return -1;
            var so = new SerializedObject(nt);
            SerializedProperty prop = so.FindProperty("_textSize");
            if (prop == null) return -1;
            return prop.propertyType == SerializedPropertyType.Float
                ? Mathf.RoundToInt(prop.floatValue)
                : prop.intValue;
        }

        private static void VerifyFresnelTexturesAndV5Polish(TimeJellyStageController stage, List<string> failures)
        {
            // 1. PastSelfFresnel.png: waist fade <= 10%, cyan body core (B > R), strong rim, vibrant golden raised palm!
            const string pastPath = "Assets/TimeJelly/Generated/Textures/PastSelfFresnel.png";
            Texture2D pastTex = AssetDatabase.LoadAssetAtPath<Texture2D>(pastPath);
            if (pastTex == null || pastTex.width != 256 || pastTex.height != 256)
            {
                failures.Add($"Missing or invalid 256x256 {pastPath}.");
            }
            else
            {
                Color32[] px = pastTex.GetPixels32();
                Color32 waist = px[0 * 256 + 128];
                Color32 bodyCore = px[128 * 256 + 30];
                Color32 bodyRim = px[128 * 256 + 245];
                Color32 palmRim = px[245 * 256 + 217];

                if (waist.a > 25)
                    failures.Add($"PastSelfFresnel waist alpha={waist.a} > 25 (Smooth01 baseFade broken!).");
                if (bodyCore.b <= bodyCore.r + 100 || bodyCore.a < 65 || bodyCore.a > 110)
                    failures.Add($"PastSelfFresnel bodyCore RGBA=({bodyCore.r},{bodyCore.g},{bodyCore.b},{bodyCore.a}) failed cyan/alpha gate.");
                if (bodyRim.a < 165 || bodyRim.a > 220)
                    failures.Add($"PastSelfFresnel bodyRim alpha={bodyRim.a} outside [165..220].");
                if (palmRim.r <= palmRim.b + 40 || palmRim.a < 200)
                    failures.Add($"PastSelfFresnel palmRim RGBA=({palmRim.r},{palmRim.g},{palmRim.b},{palmRim.a}) failed golden palm gate.");
            }

            // 2. JellyFresnelEdge.png: crystal-clear center (alpha <= 60) + crisp glowing rim (alpha >= 220, >= 4x contrast)!
            const string jellyPath = "Assets/TimeJelly/Generated/Textures/JellyFresnelEdge.png";
            Texture2D jellyTex = AssetDatabase.LoadAssetAtPath<Texture2D>(jellyPath);
            if (jellyTex == null || jellyTex.width != 256 || jellyTex.height != 256)
            {
                failures.Add($"Missing or invalid 256x256 {jellyPath}.");
            }
            else
            {
                Color32[] px = jellyTex.GetPixels32();
                Color32 center = px[90 * 256 + 90];
                Color32 rim = px[128 * 256 + 252];
                if (center.a > 60)
                    failures.Add($"JellyFresnelEdge center alpha={center.a} > 60 (Smooth01 regression — murky center!).");
                if (rim.a < 220 || rim.a < center.a * 4)
                    failures.Add($"JellyFresnelEdge rim alpha={rim.a} vs center={center.a} failed crisp rim contrast gate.");
            }

            // 3. Roadshow button label updated to "自动路演" & bundleVersion bumped to 5.0.0 / 5
            if (stage.controlButtonTexts != null && stage.controlButtonTexts.Length >= 4)
            {
                string roadshowLabel = ReadNativeText(stage.controlButtonTexts[3]);
                if (roadshowLabel != "自动路演")
                    failures.Add($"Expected BtnRoadshow label '自动路演', got '{roadshowLabel}'.");
            }
            if (PlayerSettings.bundleVersion != "6.0.0" || PlayerSettings.Android.bundleVersionCode != 6)
            {
                failures.Add($"Expected PlayerSettings version 6.0.0/6, got {PlayerSettings.bundleVersion}/{PlayerSettings.Android.bundleVersionCode}.");
            }
        }

        private static void VerifyCodexSummaryClearance(
            ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText nt,
            float expectedHalfH, string modeLabel, List<string> failures)
        {
            if (nt == null)
            {
                failures.Add($"{modeLabel} CodexSummaryLabel: missing SpatialAdapterNativeText.");
                return;
            }
            Vector3 lp = nt.transform.localPosition;
            // EndingStatusFrame front lip is at localZ = -0.086m; EndingBase bottom is at localY = -0.094m
            if (lp.z > -0.090f)
                failures.Add($"{modeLabel} CodexSummaryLabel localZ={lp.z:0.000} must be <= -0.090m (strictly in front of EndingBox tray lip -0.086m)!");
            float topEdgeY = lp.y + expectedHalfH;
            if (topEdgeY > -0.110f)
                failures.Add($"{modeLabel} CodexSummaryLabel topEdgeY={topEdgeY:0.000} must be <= -0.110m (at least 16mm below EndingBase bottom -0.094m)!");
        }

        private static void VerifyTextSize(
            ByteDance.PICO.SpatialAdapter.Component.SpatialAdapterNativeText nt,
            int expectedSize, string label, List<string> failures)
        {
            int actual = ReadNativeTextSize(nt);
            if (actual != expectedSize)
                failures.Add($"{label}: expected TextSize={expectedSize}, got {actual}.");
        }

        private static void VerifyColliderHeightMm(BoxCollider col, float expectedMm, string label, List<string> failures)
        {
            if (col == null)
            {
                failures.Add($"{label}: missing BoxCollider.");
                return;
            }
            float actualMm = col.size.y * col.transform.localScale.y * 1000f;
            if (Mathf.Abs(actualMm - expectedMm) > 0.25f)
                failures.Add($"{label}: expected collider height {expectedMm:0.0}mm, got {actualMm:0.0}mm.");
        }

        private static void CountSceneActiveRenderers(out int activeCount, out int activeTransparentCount, out int totalCount)
        {
            MeshRenderer[] all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            totalCount = all.Length;
            activeCount = 0;
            activeTransparentCount = 0;
            for (int i = 0; i < all.Length; ++i)
            {
                MeshRenderer mr = all[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                activeCount++;
                Material mat = mr.sharedMaterial;
                if (mat != null && (mat.renderQueue >= 2900 || mat.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")))
                    activeTransparentCount++;
            }
        }

        private static void VerifyAdaptiveGovernor(
            TimeJellyStageController stage,
            out int tier1MR, out int tier1Trans,
            out int tier2MR, out int tier2Trans,
            List<string> failures)
        {
            tier1MR = -1;
            tier1Trans = -1;
            tier2MR = -1;
            tier2Trans = -1;

            int events = 0;
            AdaptiveTierChangeTelemetry last = default;
            Action<AdaptiveTierChangeTelemetry> onTier = evt => { events++; last = evt; };
            stage.OnAdaptiveTierChanged += onTier;

            try
            {
                stage.ResetAdaptiveGovernor(0, 11.1f);
                const float dt = 1f / 60f;

                // 1) Sustained 16.0 ms -> downshift Tier 0 -> 1
                stage.syntheticFrameTimeMs = 16.0f;
                for (int i = 0; i < 180; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: true);
                if (stage.AdaptiveTier != 1 || events != 1 || last.fromTier != 0 || last.toTier != 1)
                    failures.Add($"Adaptive governor failed 0->1 downshift on 16.0ms (tier={stage.AdaptiveTier}, events={events}).");
                if (stage.jellyShellRenderers != null && stage.jellyShellRenderers.Length >= 2 && stage.jellyShellRenderers[1].gameObject.activeSelf)
                    failures.Add("Adaptive Tier 1 must hide inner JellyShell_1.");
                CountSceneActiveRenderers(out tier1MR, out tier1Trans, out _);

                // 2) Sustained 20.0 ms -> downshift Tier 1 -> 2
                stage.syntheticFrameTimeMs = 20.0f;
                for (int i = 0; i < 180; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: true);
                if (stage.AdaptiveTier != 2 || events != 2 || last.fromTier != 1 || last.toTier != 2)
                    failures.Add($"Adaptive governor failed 1->2 downshift on 20.0ms (tier={stage.AdaptiveTier}, events={events}).");
                CountSceneActiveRenderers(out tier2MR, out tier2Trans, out _);

                // 3) Deadband hold at 15.5 ms (above 14.0ms recovery, below 18.0ms degrade) -> stays Tier 2
                stage.syntheticFrameTimeMs = 15.5f;
                for (int i = 0; i < 240; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: true);
                if (stage.AdaptiveTier != 2)
                    failures.Add($"Adaptive governor broke deadband at 15.5ms (expected tier 2, got {stage.AdaptiveTier}).");

                // 4) Sustained 12.8 ms -> recover Tier 2 -> 1 (not 0 because 12.8 > 11.5!)
                stage.syntheticFrameTimeMs = 12.8f;
                for (int i = 0; i < 360; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: true);
                if (stage.AdaptiveTier != 1)
                    failures.Add($"Adaptive governor failed 2->1 hysteresis recovery on 12.8ms (tier={stage.AdaptiveTier}).");

                // 5) Sustained 10.0 ms -> recover Tier 1 -> 0
                stage.syntheticFrameTimeMs = 10.0f;
                for (int i = 0; i < 360; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: true);
                if (stage.AdaptiveTier != 0)
                    failures.Add($"Adaptive governor failed 1->0 recovery on 10.0ms (tier={stage.AdaptiveTier}).");

                // 6) Steady-state 0 B GC check over 600 ticks
                stage.syntheticFrameTimeMs = 11.0f;
                stage.StepAdaptiveGovernor(dt, emitTelemetry: false); // JIT warmup
                long allocBefore = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; ++i) stage.StepAdaptiveGovernor(dt, emitTelemetry: false);
                long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
                if (allocDelta != 0)
                    failures.Add($"Adaptive governor steady-state ticks allocated {allocDelta} bytes (must be 0 B GC!).");
            }
            finally
            {
                stage.OnAdaptiveTierChanged -= onTier;
                stage.syntheticFrameTimeMs = 0f;
                stage.ResetAdaptiveGovernor(0, 11.1f);
            }
        }

        private static bool ContainsTokenOutsideComments(string source, string token)
        {
            string[] lines = source.Split('\n');
            for (int i = 0; i < lines.Length; ++i)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("//") || line.StartsWith("*") || line.StartsWith("/*"))
                    continue;
                int commentIdx = line.IndexOf("//", StringComparison.Ordinal);
                string codePart = commentIdx >= 0 ? line.Substring(0, commentIdx) : line;
                if (codePart.Contains(token))
                    return true;
            }
            return false;
        }

        private static int ResolveDeterminismRunCount(int defaultRuns)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; ++i)
            {
                if (string.Equals(args[i], "-determinismRuns", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                    parsed > 0)
                {
                    return parsed;
                }
            }
            return defaultRuns;
        }
    }
}
