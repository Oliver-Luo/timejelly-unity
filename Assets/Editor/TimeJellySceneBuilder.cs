using System;
using System.Collections.Generic;
using System.IO;
using ByteDance.PICO.SpatialAdapter;
using ByteDance.PICO.SpatialAdapter.Component;
using ByteDance.PICO.SpatialAdapter.Exporter.Editor;
using TimeJelly;
using TimeJelly.Input;
using TimeJelly.Sim;
using TimeJelly.Visual;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TimeJelly.Editor
{
    /// <summary>
    /// Zero-click headless scene baker, 24-level (72-ending) verifier, and Android APK exporter for TimeJelly v2.0.0.
    /// Entry points for batchmode (-executeMethod):
    /// - TimeJelly.Editor.TimeJellySceneBuilder.VerifyAllLevels
    /// - TimeJelly.Editor.TimeJellySceneBuilder.BuildSceneOnly
    /// - TimeJelly.Editor.TimeJellySceneBuilder.BuildAndExportApk
    /// </summary>
    public static class TimeJellySceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/TimeJellyMain.unity";
        private const string GeneratedRoot = "Assets/TimeJelly/Generated";
        private const string AppIconPath = GeneratedRoot + "/AppIcon_1024.png";
        private const string MaterialsDir = GeneratedRoot + "/Materials";
        private const string TexturesDir = GeneratedRoot + "/Textures";
        private const string PbrTexturesDir = TexturesDir + "/PBR";
        private const string MeshesDir = GeneratedRoot + "/Meshes";
        private const string DefaultApkPath = "Builds/p3-timejelly-debug.apk";

        private const string UnconstrainedCameraConfigPath =
            "Packages/com.bytedance.pico.spatialadapter/Resources/Default Unconstrained Spatial Camera Configuration.asset";
        private const string SharedVolumeCameraConfigPath = GeneratedRoot + "/TimeJellySharedVolumeConfig.asset";

        private const string RuntimeSettingsPath = "Assets/Settings/SpatialAdapterRuntimeSettings.asset";
        private const string ExporterSettingsPath = "Assets/Editor/SpatialAdapterExporterSettings.asset";

        [MenuItem("TimeJelly/1. Verify All 24 Levels (72 Endings)")]
        public static void VerifyAllLevels()
        {
            LevelSpec[] levels = TimeJellyLevels.CreateAllLevels();
            var engine = new CausalPhysicsEngine();
            var buffer = new SimulationSnapshotBuffer();
            var codex = new TimeJellyCodex(levels);
            var failures = new List<string>();

            try
            {
                engine.Initialize();

                if (levels.Length != SimConstants.TotalLevelCount)
                    failures.Add($"Expected {SimConstants.TotalLevelCount} levels, found {levels.Length}.");

                for (int idx = 0; idx < levels.Length; ++idx)
                {
                    LevelSpec level = levels[idx];

                    // 1. Initial state MUST yield Miss
                    LevelEditState initialEdit = LevelEditState.None(level.editableBodyIndex);
                    engine.SimulateFullImmediate(level, initialEdit, buffer, out double initialMs);
                    bool initSolved = buffer.goalReached;
                    int initCollisions = buffer.collisionCount;
                    int initCapsules = CountWorldlineCapsules(level, buffer);
                    codex.RecordEnding(idx, level.levelId, buffer.endingType, 0, level.parEdits, buffer.goalReachedTime);

                    if (buffer.endingType != EndingType.Miss || initSolved)
                    {
                        failures.Add($"{level.levelId}: Initial state MUST yield Miss (got {buffer.endingType}, goalReached={initSolved}, paradox={buffer.paradoxTriggered})!");
                    }

                    // 2. Canonical edit MUST yield Bell within 120ms and respect pool caps
                    engine.SimulateFullImmediate(level, level.canonicalEdit, buffer, out double solveMs);
                    int solveCollisions = buffer.collisionCount;
                    int solveCapsules = CountWorldlineCapsules(level, buffer);
                    codex.RecordEnding(idx, level.levelId, buffer.endingType, 1, level.parEdits, buffer.goalReachedTime);

                    if (buffer.endingType != EndingType.Bell || !buffer.goalReached)
                    {
                        failures.Add($"{level.levelId}: Canonical edit FAILED to yield Bell (got {buffer.endingType}, maxDisp={buffer.maxGoalDisplacement:0.000}m, maxTilt={buffer.maxGoalTiltDeg:0.0}deg, loopClosed={buffer.loopClosed})!");
                        LogLevelDiagnostics(level, buffer);
                    }
                    if (level.usesCausalLoop && !buffer.loopClosed)
                    {
                        failures.Add($"{level.levelId}: Canonical edit FAILED to close causal loop!");
                    }
                    if (solveMs >= 120.0)
                    {
                        failures.Add($"{level.levelId}: Canonical recalc exceeded 120ms budget ({solveMs:0.00}ms)!");
                    }
                    if (solveCapsules > SimConstants.LiveWorldlineBudget)
                    {
                        failures.Add($"{level.levelId}: Worldline capsules {solveCapsules} > {SimConstants.LiveWorldlineBudget}!");
                    }
                    if (solveCollisions > SimConstants.MaxCollisionBeads)
                    {
                        failures.Add($"{level.levelId}: Collision beads {solveCollisions} > {SimConstants.MaxCollisionBeads}!");
                    }

                    // 3. Paradox edit MUST yield Paradox
                    engine.SimulateFullImmediate(level, level.paradoxEdit, buffer, out double paradoxMs);
                    codex.RecordEnding(idx, level.levelId, buffer.endingType, 1, level.parEdits, buffer.goalReachedTime);

                    if (buffer.endingType != EndingType.Paradox || !buffer.paradoxTriggered)
                    {
                        failures.Add($"{level.levelId}: Paradox edit FAILED to yield Paradox (got {buffer.endingType}, paradoxTime={buffer.paradoxTime:0.00}s)!");
                        LogLevelDiagnostics(level, buffer);
                    }

                    Debug.Log(
                        $"[VerifyAllLevels] {level.levelId}: Miss({initialMs:0.0}ms) / Bell({solveMs:0.0}ms, cap={solveCapsules}, col={solveCollisions}) / Paradox({paradoxMs:0.0}ms) OK");
                }

                if (codex.UnlockedEndingCount != SimConstants.TotalEndingCount)
                    failures.Add($"Expected {SimConstants.TotalEndingCount} unlocked endings, got {codex.UnlockedEndingCount}.");
                if (codex.GoldBellCount != SimConstants.TotalLevelCount)
                    failures.Add($"Expected {SimConstants.TotalLevelCount} gold bells, got {codex.GoldBellCount}.");
            }
            finally
            {
                engine.Dispose();
            }

            if (failures.Count > 0)
            {
                string summary = string.Join("\n - ", failures);
                throw new Exception($"[VerifyAllLevels] FAILED ({failures.Count} issues):\n - {summary}");
            }

            Debug.Log($"[VerifyAllLevels] PASS: All {levels.Length} levels & {codex.UnlockedEndingCount}/72 endings ({codex.GoldBellCount} Gold Bells) verified cleanly!");
        }

        private static void LogLevelDiagnostics(LevelSpec level, SimulationSnapshotBuffer buffer)
        {
            for (int b = 0; b < level.bodies.Length; ++b)
            {
                if (level.bodies[b].isKinematic) continue;
                var p0 = buffer.GetPose(0, b);
                var pMid = buffer.GetPose(50, b); // t=1.0s
                var pEnd = buffer.GetPose(399, b);
                Debug.Log(
                    $"[VerifyDiag] {level.levelId} body[{b}] {level.bodies[b].name}: " +
                    $"t0={p0.localPos:F3} -> t1s={pMid.localPos:F3} (tilt={Quaternion.Angle(p0.localRot, pMid.localRot):0.0}deg) -> " +
                    $"t8s={pEnd.localPos:F3} (tilt={Quaternion.Angle(p0.localRot, pEnd.localRot):0.0}deg)");
                if (level.bodies[b].role == BodyRole.Marble || level.bodies[b].role == BodyRole.LoopEchoMarble || level.bodies[b].role == BodyRole.TimeStretchGate)
                {
                    string wp = "";
                    for (int s = 10; s <= 80; s += 10)
                        wp += $" t{s * 0.02f:0.0}s={buffer.GetPose(s, b).localPos:F3}";
                    Debug.Log($"[VerifyDiag] {level.levelId} {level.bodies[b].name} PATH:{wp}");
                }
            }
        }

        private static int CountWorldlineCapsules(LevelSpec level, SimulationSnapshotBuffer buffer)
        {
            int heroCount = 0;
            for (int i = 0; i < level.bodies.Length; ++i)
                if (level.bodies[i].isHero) heroCount++;

            int reservedArc = (level.usesCausalLoop && buffer.loopClosed) ? 10 : 0;
            int budget = SimConstants.LiveWorldlineBudget - reservedArc;
            int segsPerHero = Mathf.Min(24, budget / Mathf.Max(1, heroCount));
            int stepStride = Mathf.Max(1, SimConstants.StepCount / Mathf.Max(1, segsPerHero));
            int visible = reservedArc;
            for (int i = 0; i < level.bodies.Length; ++i)
            {
                if (!level.bodies[i].isHero) continue;
                for (int s = 0; s < segsPerHero; ++s)
                {
                    int a = s * stepStride;
                    int b = Mathf.Min(a + stepStride, SimConstants.StepCount - 1);
                    if (Vector3.Distance(buffer.GetPose(a, i).localPos, buffer.GetPose(b, i).localPos) >= 0.0020f)
                        visible++;
                }
            }
            return visible;
        }

        [MenuItem("TimeJelly/2. Build Scene Only")]
        public static void BuildSceneOnly()
        {
            EnsureDirectories();
            CleanObsoleteGeneratedMaterials();
            ConfigureSpatialAdapterSettings();

            // 0. Sync & configure 512x512 matched PBR texture sets (Honed Slate Terrazzo, Japanese Oiled Walnut, Carrara Porcelain, Sculpted Temple Bell)
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ConfigurePbrTextureImporters();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            LoadPbrTextureSet("P3_SlateTerrazzo", out Texture2D texSlateBase, out Texture2D texSlateNorm, out Texture2D texSlateMS);
            LoadPbrTextureSet("P3_OiledWalnut", out Texture2D texWalnutBase, out Texture2D texWalnutNorm, out Texture2D texWalnutMS);
            LoadPbrTextureSet("P3_CarraraPorcelain", out Texture2D texCarraraBase, out Texture2D texCarraraNorm, out Texture2D texCarraraMS);
            LoadPbrTextureSet("P3_TempleBell", out Texture2D texBellBase, out Texture2D texBellNorm, out Texture2D texBellMS);
            LoadPbrTextureSet("P3_BellStand", out Texture2D texBellStandBase, out Texture2D texBellStandNorm, out Texture2D texBellStandMS);

            // 1. Generate textures, 2-segment chamfered AO meshes, chapter atlases, and <= 40 shared materials
            Texture2D fresnelTex = BuildOrLoadFresnelTexture();
            Texture2D nowSliceTex = BuildOrLoadNowSliceTexture();
            Texture2D shadowTex = BuildOrLoadContactShadowTexture();
            Texture2D chapterBackdropAtlasTex = TimeJellyProceduralAssets.BuildOrLoadChapterBackdropAtlas(TexturesDir);
            Texture2D pastSelfFresnelTex = TimeJellyProceduralAssets.BuildOrLoadPastSelfFresnelTexture(TexturesDir);
            Texture2D codexAtlasTex = TimeJellyProceduralAssets.BuildOrLoadCodexPaletteAtlas(TexturesDir);

            Mesh roundedJellyMesh = BuildOrLoadRoundedBoxMesh();
            Mesh lowPolyCapsuleMesh = BuildOrLoadLowPolyCapsuleMesh();
            Mesh dustDiamondMesh = BuildOrLoadDustDiamondMesh();
            Mesh chamferedBoxMesh = TimeJellyProceduralAssets.BuildOrLoadChamferedBoxMesh(MeshesDir);
            Mesh chamferedCylMesh = TimeJellyProceduralAssets.BuildOrLoadChamferedCylinderMesh(MeshesDir);
            Mesh chamferedSphereMesh = TimeJellyProceduralAssets.BuildOrLoadChamferedSphereMesh(MeshesDir);
            Mesh bellDomeMesh = TimeJellyProceduralAssets.BuildOrLoadSculptedBellDomeMesh(MeshesDir);
            Mesh[] chapterFloorMeshes = TimeJellyProceduralAssets.BuildOrLoadChapterFloorMeshes(MeshesDir);
            Mesh[] chapterBackdropMeshes = TimeJellyProceduralAssets.BuildOrLoadChapterBackdropMeshes(MeshesDir);
            Mesh pastSelfSilhouetteMesh = TimeJellyProceduralAssets.BuildOrLoadPastSelfSilhouetteMesh(MeshesDir);
            Mesh codexWallFrameMesh = TimeJellyProceduralAssets.BuildOrLoadCodexWallFrameMesh(MeshesDir);
            Mesh codexWallGrid72Mesh = TimeJellyProceduralAssets.BuildOrLoadCodexWallGrid72Mesh(MeshesDir);
            Mesh backingBezelFrameMesh = TimeJellyProceduralAssets.BuildOrLoadBackingBezelFrameMesh(MeshesDir);
            Mesh bellStandFrameMesh = TimeJellyProceduralAssets.BuildOrLoadBellStandFrameMesh(MeshesDir);
            Mesh endingStatusFrameMesh = TimeJellyProceduralAssets.BuildOrLoadEndingFrameMesh(MeshesDir);

            // EXACTLY 39 .mat assets (<= 40 hard budget; 0 HLSL — 100% URP Lit PBR & Unlit, all textured Lit maps matched 512x512!)
            Material[] timeBucketMats = BuildTimeBucketMaterials(); // 1..16 (Gold -> White-Gold -> Cyan)
            Material[] jellyShellMats = BuildJellyShellMaterials(fresnelTex); // 17..18 (rq 3000, 3001; #7FE3D4 @ 0.14/0.18)
            Material matChapterAtlas = BuildLitPbrMaterial("ChapterAtlas", HexColor("#B2C6E4"), texSlateBase, texSlateNorm, 0.85f, texSlateMS, 1.0f, 1.0f, new Color(0.025f, 0.032f, 0.048f, 1f)); // 19 (Ch1 Honed Slate-Indigo Terrazzo Floor)
            Material matSmokedBacking = BuildTransparentUnlitMaterial("ChapterBackdropAtlas", Color.white, chapterBackdropAtlasTex, 2985, CullMode.Off); // 20
            Material matCodexAtlas = BuildOpaqueUnlitTexturedMaterial("CodexAtlas", Color.white, codexAtlasTex); // 21
            Material matNowSlice = BuildTransparentUnlitMaterial("NowSlicePlane", new Color(0.72f, 1.00f, 0.96f, 0.26f), nowSliceTex, 3003, CullMode.Off); // 22
            Material matContactShadow = BuildTransparentUnlitMaterial("ContactShadow", new Color(0.02f, 0.03f, 0.05f, 0.62f), shadowTex, 2990, CullMode.Off); // 23
            Material matGhostWorldline = BuildTransparentUnlitMaterial("GhostWorldline", new Color(0.92f, 0.96f, 1.00f, 0.52f), null, 2995, CullMode.Back); // 24
            Material matGhostAvatarCyan = BuildTransparentUnlitMaterial("GhostAvatarCyan", Color.white, pastSelfFresnelTex, 3002, CullMode.Back); // 25 (ONE material for sculpted silhouette!)
            Material matStageBase = BuildLitPbrMaterial("StageBase", HexColor("#9BAAC0"), texSlateBase, texSlateNorm, 0.80f, texSlateMS, 1.0f, 1.0f, new Color(0.018f, 0.022f, 0.030f, 1f)); // 26 (Honed Dark Charcoal Slate Terrazzo plinth, pillars & control dock!)
            Material matButtonGlass = matStageBase; // Unified honed dark slate terrazzo on control dock cards & backing (-2.3 MiB duplicate GLB!)
            Material matButtonBorder = BuildOpaqueUnlitMaterial("ButtonBorder", HexColor("#E5CFA0")); // 27 (Refined warm satin brass dock trim)
            Material matJellyEdgeRib = BuildOpaqueUnlitMaterial("JellyEdgeRib", HexColor("#6EE7DF")); // 28
            Material matPropDomino = BuildLitPbrMaterial("PropDomino", HexColor("#FCF9F4"), texCarraraBase, texCarraraNorm, 0.65f, texCarraraMS, 0.0f, 1.0f, new Color(0.055f, 0.052f, 0.048f, 1f)); // 29 (Matte Carrara White Marble / Museum Porcelain & Ch3 Marble Floor)
            Material matPropEditable = BuildLitPbrMaterial("PropEditable", HexColor("#FFA826"), texCarraraBase, texCarraraNorm, 0.60f, texCarraraMS, 0.0f, 1.0f, new Color(0.36f, 0.19f, 0.01f, 1f)); // 30 (Luminous Amber Porcelain Interactive Cause)
            Material matBellGold = BuildLitPbrMaterial("BellGold", HexColor("#FFF7E6"), texBellBase, texBellNorm, 0.90f, texBellMS, 1.0f, 1.0f, new Color(0.15f, 0.105f, 0.022f, 1f)); // 31 (Sculpted Antique Bronze-Gold Temple Bell)
            Material matFailCoral = BuildLitMaterial("FailCoral", HexColor("#FF574C"), 0.16f, 0.78f, new Color(0.45f, 0.11f, 0.08f, 1f)); // 32 (Coral Glazed Status Accent)
            Material matSolvedMint = BuildLitMaterial("SolvedMint", HexColor("#34D399"), 0.28f, 0.86f, new Color(0.12f, 0.56f, 0.40f, 1f)); // 33 (Celadon Mint Status Accent)
            Material matSolvedFlashWhite = BuildOpaqueUnlitMaterial("SolvedFlashWhite", HexColor("#FFFDF4")); // 34
            Material matPortalCyan = BuildLitPbrMaterial("PortalCyan", HexColor("#18B2F5"), texCarraraBase, texCarraraNorm, 0.55f, texCarraraMS, 0.0f, 1.0f, new Color(0.08f, 0.36f, 0.56f, 1f)); // 35 (Glazed Teal-Cyan Porcelain Gates & Portals)
            Material matParadoxMagenta = BuildLitMaterial("ParadoxMagenta", HexColor("#DF54F5"), 0.24f, 0.86f, new Color(0.48f, 0.11f, 0.64f, 1f)); // 36 (Luminous Amethyst Paradox Rift)
            Material matSwitchActiveGold = BuildOpaqueUnlitMaterial("SwitchActiveGold", HexColor("#FDE047")); // 37
            Material matPropWalnut = BuildLitPbrMaterial("PropWalnut", HexColor("#F7EDE2"), texWalnutBase, texWalnutNorm, 0.85f, texWalnutMS, 0.0f, 1.0f, new Color(0.030f, 0.020f, 0.012f, 1f)); // 38 (Luxury Japanese Oiled Walnut Wood: Ch2 stage, bridges, ramps, curbs, bell stands)
            Material matChapterObsidianGold = BuildLitPbrMaterial("ChapterObsidianGold", HexColor("#E6C892"), texSlateBase, texSlateNorm, 0.85f, texSlateMS, 1.0f, 1.0f, new Color(0.036f, 0.026f, 0.012f, 1f)); // 39 (Ch4 Obsidian-Gold Terrazzo Floor)
            Material matBellStand = BuildLitPbrMaterial("BellStand", HexColor("#F5EDE4"), texBellStandBase, texBellStandNorm, 0.85f, texBellStandMS, 1.0f, 1.0f, new Color(0.032f, 0.024f, 0.016f, 1f)); // 40 (Sculpted Walnut & Brass Temple Bell Stand Frame)

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string[] allMatFiles = Directory.GetFiles(MaterialsDir, "*.mat", SearchOption.TopDirectoryOnly);
            if (allMatFiles.Length > 40)
            {
                throw new Exception($"[TimeJellySceneBuilder] Material budget exceeded: {allMatFiles.Length} > 40 in {MaterialsDir}");
            }
            Debug.Log($"[TimeJellySceneBuilder] Shared material library baked: {allMatFiles.Length} materials (<= 40 budget).");

            // 2. Build clean scene TimeJellyMain.unity
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.46f, 0.54f, 1f);

            // --- Dual SpatialCameras: Default Unconstrained (Full Space) + Constrained (Shared Space Tabletop Volume) ---
            SpatialCameraConfiguration unconstrainedCfg =
                AssetDatabase.LoadAssetAtPath<SpatialCameraConfiguration>(UnconstrainedCameraConfigPath);
            if (unconstrainedCfg == null || unconstrainedCfg.mode != SpatialCamera.CameraMode.Unconstrained)
            {
                throw new Exception($"[TimeJellySceneBuilder] Missing Unconstrained SpatialCameraConfiguration at {UnconstrainedCameraConfigPath}");
            }

            SpatialCameraConfiguration sharedVolumeCfg = BuildOrLoadSharedVolumeCameraConfig();
            if (sharedVolumeCfg == null || sharedVolumeCfg.mode != SpatialCamera.CameraMode.Constrained)
            {
                throw new Exception($"[TimeJellySceneBuilder] Failed to build Constrained SpatialCameraConfiguration at {SharedVolumeCameraConfigPath}");
            }

            // 1) Primary Full Space Camera (Unconstrained / Stage, OpenWindowOnLoad = true -> 100% identical boot!)
            var camHolder = new GameObject("[SpatialAdapter] Spatial Camera Stage");
            var camGo = new GameObject("SpatialCamera");
            camGo.transform.SetParent(camHolder.transform, false);
            camGo.transform.localPosition = Vector3.zero;
            camGo.transform.localRotation = Quaternion.identity;
            camGo.transform.localScale = Vector3.one;
            var spatialCam = camGo.AddComponent<SpatialCamera>();
            spatialCam.Dimensions = Vector3.one;
            spatialCam.OutputConfiguration = unconstrainedCfg;
            spatialCam.OpenWindowOnLoad = true;

            // 2) Secondary Shared Space Camera (Constrained / Tabletop Volume, OpenWindowOnLoad = false, exact 0.9444x 1:1:1 uniform ratio!)
            var sharedCamHolder = new GameObject("[SpatialAdapter] Spatial Camera Volume");
            var sharedCamGo = new GameObject("SpatialCamera_Shared");
            sharedCamGo.transform.SetParent(sharedCamHolder.transform, false);
            sharedCamGo.transform.position = SimConstants.SharedVolumeCenter;
            sharedCamGo.transform.rotation = Quaternion.identity;
            sharedCamGo.transform.localScale = Vector3.one;
            var sharedSpatialCam = sharedCamGo.AddComponent<SpatialCamera>();
            sharedSpatialCam.Dimensions = SimConstants.SharedVolumeDimensions;
            sharedSpatialCam.OutputConfiguration = sharedVolumeCfg;
            sharedSpatialCam.OpenWindowOnLoad = false;

            // --- Audio (1 UI Source + 16 Pre-Baked Spatial Tape-Scrub Voices) & Controllers ---
            var managerGo = new GameObject("TimeJellyManager");
            managerGo.AddComponent<AudioListener>();
            var audioSource = managerGo.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            var audioCtrl = managerGo.AddComponent<TimeJellyAudio>();

            var voicePoolRoot = new GameObject("AudioVoicePool");
            voicePoolRoot.transform.SetParent(managerGo.transform, false);
            audioCtrl.voicePool = new AudioSource[SimConstants.AudioVoicePoolSize];
            for (int v = 0; v < SimConstants.AudioVoicePoolSize; ++v)
            {
                var voiceGo = new GameObject($"AudioVoice_{v:D2}");
                voiceGo.transform.SetParent(voicePoolRoot.transform, false);
                var vs = voiceGo.AddComponent<AudioSource>();
                vs.playOnAwake = false;
                vs.loop = false;
                vs.spatialBlend = 0.80f;
                vs.minDistance = 0.35f;
                vs.maxDistance = 5.0f;
                audioCtrl.voicePool[v] = vs;
            }

            var stageCtrl = managerGo.AddComponent<TimeJellyStageController>();
            var inputCtrl = managerGo.AddComponent<TimeJellyInputController>();
            var probeRunner = managerGo.AddComponent<Gate2ProbeRunner>();

            inputCtrl.stageController = stageCtrl;
            probeRunner.stageController = stageCtrl;
            probeRunner.sceneSpatialCamera = spatialCam;
            probeRunner.sharedSpatialCamera = sharedSpatialCam;
            stageCtrl.fullSpaceCamera = spatialCam;
            stageCtrl.sharedSpaceCamera = sharedSpatialCam;
            stageCtrl.audioController = audioCtrl;

            // Wire all 38 shared materials so SpatialAdapter exports every single one!
            stageCtrl.timeBucketMaterials = timeBucketMats;
            stageCtrl.jellyShellMaterials = jellyShellMats;
            stageCtrl.matChapterAtlas = matChapterAtlas;
            stageCtrl.matSmokedBacking = matSmokedBacking;
            stageCtrl.matCodexAtlas = matCodexAtlas;
            stageCtrl.matNowSlice = matNowSlice;
            stageCtrl.matContactShadow = matContactShadow;
            stageCtrl.matGhostWorldline = matGhostWorldline;
            stageCtrl.matGhostAvatarCyan = matGhostAvatarCyan;
            stageCtrl.matStageBase = matStageBase;
            stageCtrl.matButtonGlass = matButtonGlass;
            stageCtrl.matButtonBorder = matButtonBorder;
            stageCtrl.matJellyEdgeRib = matJellyEdgeRib;
            stageCtrl.matPropDomino = matPropDomino;
            stageCtrl.matPropWalnut = matPropWalnut;
            stageCtrl.matPropEditable = matPropEditable;
            stageCtrl.matBellGold = matBellGold;
            stageCtrl.matFailCoral = matFailCoral;
            stageCtrl.matSolvedMint = matSolvedMint;
            stageCtrl.matSolvedFlashWhite = matSolvedFlashWhite;
            stageCtrl.matPortalCyan = matPortalCyan;
            stageCtrl.matParadoxMagenta = matParadoxMagenta;
            stageCtrl.matSwitchActiveGold = matSwitchActiveGold;

            // Use 2-segment chamfered AO meshes everywhere in place of raw primitives!
            Mesh cubeMesh = chamferedBoxMesh;
            Mesh sphereMesh = chamferedSphereMesh;
            Mesh unitCylinderMesh = chamferedCylMesh;
            Mesh quadMesh = GetBuiltinPrimitiveMesh(PrimitiveType.Quad);

            var stageWorldRoot = new GameObject("TimeJellyStage");

            // =========================================================================
            // 1. NOW STAGE (0.60m hero jelly block at Unity (0, 1.38, +0.94) -> PICO (0, 1.38, -0.94))
            // =========================================================================
            var nowStageGo = new GameObject("NowStage");
            nowStageGo.transform.SetParent(stageWorldRoot.transform, false);
            nowStageGo.transform.position = SimConstants.NowStageCenter;
            stageCtrl.nowStageRoot = nowStageGo.transform;

            var jellyScaleGo = new GameObject("JellyElasticBody");
            jellyScaleGo.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.jellyBodyScaleRoot = jellyScaleGo.transform;

            // Chamfered obsidian plinth sub-base + grounding shadow
            GameObject plinth = CreateMeshChild("NowStagePlinth", jellyScaleGo.transform, cubeMesh, matStageBase,
                new Vector3(0f, -0.236f, 0f), Quaternion.identity, new Vector3(0.610f, 0.022f, 0.430f));
            plinth.AddComponent<SpatialAdapterGroundingShadow>();

            // 4 Distinct Chapter Museum PBR Floor Decks (top flush at y=-0.200=floorY):
            // Ch1 = Slate-Indigo Terrazzo, Ch2 = Japanese Oiled Walnut, Ch3 = Carrara White Marble, Ch4 = Obsidian-Gold Terrazzo
            Material[] chapterFloorMats = { matChapterAtlas, matPropWalnut, matPropDomino, matChapterObsidianGold };
            stageCtrl.chapterFloorObjects = new GameObject[4];
            for (int ch = 0; ch < 4; ++ch)
            {
                GameObject chFloor = CreateMeshChild($"ChapterFloor_{ch}", jellyScaleGo.transform,
                    chapterFloorMeshes[ch], chapterFloorMats[ch],
                    new Vector3(0f, -0.212f, 0f), Quaternion.identity, new Vector3(0.594f, 0.024f, 0.414f));
                chFloor.SetActive(ch == 0);
                stageCtrl.chapterFloorObjects[ch] = chFloor;
            }

            // Thin glowing Gold -> White-Gold -> Cyan time-direction gradient strip along front plinth edge
            int[] plinthBands = { 0, 4, 8, 12, 15 };
            for (int b = 0; b < 5; ++b)
            {
                float segW = 0.612f / 5f;
                float segX = -0.306f + segW * (b + 0.5f);
                CreateMeshChild($"PlinthTimeStrip_{b}", jellyScaleGo.transform, cubeMesh, timeBucketMats[plinthBands[b]],
                    new Vector3(segX, -0.222f, -0.216f), Quaternion.identity, new Vector3(segW - 0.002f, 0.006f, 0.008f));
            }

            // 4 Distinct Chapter Atmospheric Backdrops sharing ONE ChapterBackdropAtlas material + obsidian bezel!
            stageCtrl.chapterBackdropObjects = new GameObject[4];
            for (int ch = 0; ch < 4; ++ch)
            {
                GameObject chBack = CreateMeshChild($"ChapterBackdrop_{ch}", jellyScaleGo.transform,
                    chapterBackdropMeshes[ch], matSmokedBacking,
                    new Vector3(0f, 0.010f, 0.224f), Quaternion.identity, new Vector3(0.608f, 0.484f, 1f));
                chBack.SetActive(ch == 0);
                stageCtrl.chapterBackdropObjects[ch] = chBack;
                if (ch == 0)
                    stageCtrl.smokedBackingRenderer = chBack.GetComponent<MeshRenderer>();
            }
            // Single combined obsidian bezel frame (4 bars -> 1 MeshRenderer; mesh origin-symmetric at Z=0, placed at localZ=+0.224!)
            CreateMeshChild("BackingBezelFrame", jellyScaleGo.transform, backingBezelFrameMesh, matStageBase,
                new Vector3(0f, 0f, 0.224f), Quaternion.identity, Vector3.one);

            // Pre-baked L24 Ceremonial Twin-Gate Sanctuary Interior (active ONLY on L24 for distinct finale identity!)
            GameObject l24Decor = BuildL24FinaleDecor(
                jellyScaleGo.transform, cubeMesh, lowPolyCapsuleMesh,
                matStageBase, matPropEditable, matPortalCyan, matBellGold, matSolvedFlashWhite);
            l24Decor.SetActive(false);
            stageCtrl.l24FinaleDecorRoot = l24Decor;

            // 2 Nested Cyan-Tinted Fresnel Jelly Shells (#7FE3D4 @ 0.14 & 0.18, renderQueue 3000 & 3001)
            var shellsRoot = new GameObject("JellyShells");
            shellsRoot.transform.SetParent(jellyScaleGo.transform, false);
            stageCtrl.jellyShellRenderers = new MeshRenderer[2];
            Vector3[] shellDims =
            {
                new Vector3(0.600f, 0.476f, 0.418f),
                new Vector3(0.618f, 0.492f, 0.434f)
            };
            for (int i = 0; i < 2; ++i)
            {
                GameObject sh = CreateMeshChild($"JellyShell_{i}", shellsRoot.transform, roundedJellyMesh, jellyShellMats[i],
                    new Vector3(0f, 0.010f, 0f), Quaternion.identity, shellDims[i]);
                stageCtrl.jellyShellRenderers[i] = sh.GetComponent<MeshRenderer>();
            }

            // 12 Sleek Glowing Cyan Edge Ribs outlining the gelatin block crisply even in daylight!
            var ribsRoot = new GameObject("JellyEdgeRibs");
            ribsRoot.transform.SetParent(jellyScaleGo.transform, false);
            stageCtrl.jellyEdgeRibRenderers = Build12JellyEdgeRibs(
                ribsRoot.transform, lowPolyCapsuleMesh, matJellyEdgeRib,
                centerY: 0.010f, hx: 0.304f, hy: 0.242f, hz: 0.213f, radius: 0.0022f);

            // Vertical Glowing "Now Slice" Plane (0.004m thin, directly pinch-draggable along X!)
            var sliceGo = new GameObject("NowSlicePlane");
            sliceGo.transform.SetParent(nowStageGo.transform, false);
            sliceGo.transform.localPosition = new Vector3(-0.14f, 0.010f, 0f);
            GameObject sliceQuad = CreateMeshChild("SliceGlass", sliceGo.transform, cubeMesh, matNowSlice,
                Vector3.zero, Quaternion.identity, new Vector3(0.004f, 0.464f, 0.402f));
            // Crisp top & front glowing cyan slice indicator bars
            CreateMeshChild("SliceTopLaser", sliceGo.transform, cubeMesh, matSolvedFlashWhite,
                new Vector3(0f, 0.233f, 0f), Quaternion.identity, new Vector3(0.006f, 0.005f, 0.408f));
            CreateMeshChild("SliceFrontLaser", sliceGo.transform, cubeMesh, matJellyEdgeRib,
                new Vector3(0f, 0f, -0.203f), Quaternion.identity, new Vector3(0.006f, 0.468f, 0.005f));
            var sliceCol = sliceGo.AddComponent<BoxCollider>();
            sliceCol.size = new Vector3(0.042f, 0.46f, 0.41f);
            sliceGo.AddComponent<SpatialAdapterHoverEffect>();
            var sliceInt = sliceGo.AddComponent<TimeJellyInteractable>();
            sliceInt.kind = InteractableKind.NowSlice;
            stageCtrl.nowSliceTr = sliceGo.transform;
            stageCtrl.nowSliceRenderer = sliceQuad.GetComponent<MeshRenderer>();

            // Sculpted 3D Swinging Golden Bell in Now Stage (Japanese Oiled Walnut temple arch + Brushed Brass bell!)
            stageCtrl.nowBellVisual = CreateSculptedBellAssembly(
                "NowGoalBell", nowStageGo.transform, cubeMesh, sphereMesh, bellDomeMesh, bellStandFrameMesh, matBellStand, matBellGold);

            // Pooled Now Stage Props (24 Box + 4 Sphere + 2 Cylinder = 30 slots — all 2-segment chamfered AO!)
            var nowPropsRoot = new GameObject("NowPropsPool");
            nowPropsRoot.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.nowBoxProps = CreatePropPool(nowPropsRoot.transform, "NowBox", 24, cubeMesh, matPropDomino, BodyShape.Box, withInteractable: true);
            // Reference ParadoxMagenta directly on a pooled prop slot so SpatialAdapter guarantees .mat.glb export
            stageCtrl.nowBoxProps[23].renderer.sharedMaterial = matParadoxMagenta;
            stageCtrl.nowSphereProps = CreatePropPool(nowPropsRoot.transform, "NowSphere", 4, sphereMesh, timeBucketMats[13], BodyShape.Sphere, withInteractable: true);
            stageCtrl.nowCylinderProps = CreatePropPool(nowPropsRoot.transform, "NowCyl", 2, unitCylinderMesh, matBellGold, BodyShape.Cylinder, withInteractable: true);

            // Pooled Contact Shadow Discs (16 discs; 8 active at startup for typical stage bodies, spare slots inactive!)
            var shadowsRoot = new GameObject("ContactShadowsPool");
            shadowsRoot.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.contactShadowDiscs = new Transform[16];
            for (int i = 0; i < 16; ++i)
            {
                GameObject disc = CreateMeshChild($"ShadowDisc_{i:D2}", shadowsRoot.transform, quadMesh, matContactShadow,
                    new Vector3(0f, SimConstants.NowStageFloorLocalY + 0.002f, 0f),
                    Quaternion.Euler(90f, 0f, 0f), Vector3.zero);
                if (i >= 8)
                    disc.SetActive(false);
                stageCtrl.contactShadowDiscs[i] = disc.transform;
            }

            // Pooled Worldline Capsules (64 live across all 16 time buckets + 16 translucent Ghost Worldline capsules = 80 total!)
            // Keep first 16 live capsules active at startup (covering all 16 TimeBucket materials); unused & ghost slots start inactive!
            var worldlinesRoot = new GameObject("WorldlineCapsulesPool");
            worldlinesRoot.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.worldlineCapsules = new MeshRenderer[SimConstants.MaxWorldlineCapsules];
            for (int i = 0; i < SimConstants.MaxWorldlineCapsules; ++i)
            {
                Material capMat = i < SimConstants.LiveWorldlineBudget
                    ? timeBucketMats[i % SimConstants.TimeBucketCount]
                    : matGhostWorldline;
                GameObject cap = CreateMeshChild($"WL_{i:D3}", worldlinesRoot.transform, lowPolyCapsuleMesh,
                    capMat, Vector3.zero, Quaternion.identity, new Vector3(0.0065f, 0.0065f, 0.0065f));
                if (i >= SimConstants.TimeBucketCount)
                    cap.SetActive(false);
                stageCtrl.worldlineCapsules[i] = cap.GetComponent<MeshRenderer>();
            }

            // Pre-Allocated 12-Point Analytic Ballistic Ghost Trajectory Arc Pool (11 active dashes; 0 LineRenderer, 0 GC, NEVER touches PhysX!)
            var ghostArcRoot = new GameObject("AnalyticGhostArcPool");
            ghostArcRoot.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.ghostArcSegments = new Transform[SimConstants.AnalyticGhostArcPoints];
            stageCtrl.ghostArcRenderers = new MeshRenderer[SimConstants.AnalyticGhostArcPoints];
            for (int i = 0; i < SimConstants.AnalyticGhostArcPoints; ++i)
            {
                GameObject dot = CreateMeshChild($"ArcPt_{i:D2}", ghostArcRoot.transform, lowPolyCapsuleMesh,
                    matGhostWorldline, Vector3.zero, Quaternion.identity, Vector3.zero);
                if (i >= SimConstants.AnalyticGhostArcPoints - 1)
                    dot.SetActive(false);
                stageCtrl.ghostArcSegments[i] = dot.transform;
                stageCtrl.ghostArcRenderers[i] = dot.GetComponent<MeshRenderer>();
            }

            // Pooled Deterministic Dust Motes (12 softly-scaled well-spaced motes — Gold -> Cyan along X; disabled in Shared Space & Tier >= 1!)
            var dustRoot = new GameObject("DustMotesPool");
            dustRoot.transform.SetParent(nowStageGo.transform, false);
            stageCtrl.dustMotes = new Transform[SimConstants.DustMoteCount];
            stageCtrl.dustMoteRenderers = new MeshRenderer[SimConstants.DustMoteCount];
            int[] dustBands = { 0, 2, 4, 7, 9, 11, 13, 15 };
            for (int i = 0; i < SimConstants.DustMoteCount; ++i)
            {
                Material moteMat = timeBucketMats[dustBands[i % 8]];
                float sz = (i % 3 == 0) ? 0.0054f : 0.0040f;
                GameObject mote = CreateMeshChild($"Dust_{i:D3}", dustRoot.transform, dustDiamondMesh, moteMat,
                    Vector3.zero, Quaternion.identity, new Vector3(sz, sz, sz));
                stageCtrl.dustMotes[i] = mote.transform;
                stageCtrl.dustMoteRenderers[i] = mote.GetComponent<MeshRenderer>();
            }

            // Razor-sharp 1440p Level Title Pill anchored flush on the TOP EDGE of the jelly cube
            stageCtrl.stageHeaderText = CreateNativeTextLabel(
                "StageHeaderLabel", nowStageGo.transform, new Vector3(0f, 0.284f, -0.02f),
                "L1 断桥骨牌  ·  t=2.0s", 32, new Vector2(0.58f, 0.072f),
                new Color(1.00f, 0.99f, 0.96f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            // =========================================================================
            // 2. TIME RAIL (1.06m standard / 2.80m in L6 Walk Into Time)
            // =========================================================================
            var railRoot = new GameObject("TimeRail");
            railRoot.transform.SetParent(stageWorldRoot.transform, false);
            railRoot.transform.position = SimConstants.TimeRailCenter;
            stageCtrl.timeRailRoot = railRoot.transform;

            GameObject railBar = CreateMeshChild("RailBar", railRoot.transform, cubeMesh, matStageBase,
                Vector3.zero, Quaternion.identity, new Vector3(SimConstants.TimeRailLength, 0.012f, 0.022f));
            stageCtrl.railBarTr = railBar.transform;

            GameObject railGlow = CreateMeshChild("RailGlowLine", railRoot.transform, cubeMesh, matJellyEdgeRib,
                new Vector3(0f, 0.0085f, -0.011f), Quaternion.identity, new Vector3(SimConstants.TimeRailLength, 0.004f, 0.008f));
            stageCtrl.railGlowLineTr = railGlow.transform;

            // 5 Major Tick Marks + Crisp Numeral Labels: 0s · 2s · 4s · 6s · 8s
            stageCtrl.railTickMarks = new Transform[5];
            stageCtrl.railTickLabels = new Transform[5];
            stageCtrl.railTickTextComponents = new SpatialAdapterNativeText[5];
            for (int i = 0; i < 5; ++i)
            {
                int sec = i * 2;
                float u = sec / 8.0f;
                float tx = Mathf.Lerp(-SimConstants.TimeRailHalfLength, SimConstants.TimeRailHalfLength, u);
                Material tickMat = (sec == 0) ? matPropEditable : (sec == 8 ? matSolvedMint : matButtonBorder);

                GameObject tick = CreateMeshChild($"Tick_{sec}s", railRoot.transform, cubeMesh, tickMat,
                    new Vector3(tx, -0.012f, 0f), Quaternion.identity, new Vector3(0.004f, 0.018f, 0.024f));
                stageCtrl.railTickMarks[i] = tick.transform;

                SpatialAdapterNativeText tickLbl = CreateNativeTextLabel(
                    $"TickLabel_{sec}s", railRoot.transform, new Vector3(tx, -0.044f, -0.010f),
                    $"{sec}s", 24, new Vector2(0.088f, 0.044f),
                    new Color(0.98f, 0.99f, 1.0f, 1f), new Color(0.05f, 0.07f, 0.12f, 0.92f));
                stageCtrl.railTickLabels[i] = tickLbl.transform;
                stageCtrl.railTickTextComponents[i] = tickLbl;
            }

            // Draggable Now Scrubber Bead
            GameObject scrubberGo = CreateMeshChild("NowScrubberBead", railRoot.transform, sphereMesh, matSolvedFlashWhite,
                new Vector3(-SimConstants.TimeRailHalfLength * 0.5f, 0f, 0f),
                Quaternion.identity, new Vector3(0.044f, 0.044f, 0.044f));
            var scrubCol = scrubberGo.AddComponent<SphereCollider>();
            scrubCol.radius = 0.85f;
            scrubberGo.AddComponent<SpatialAdapterHoverEffect>();
            var scrubInteract = scrubberGo.AddComponent<TimeJellyInteractable>();
            scrubInteract.kind = InteractableKind.ScrubberBead;
            stageCtrl.scrubberBeadTr = scrubberGo.transform;
            stageCtrl.scrubberBeadRenderer = scrubberGo.GetComponent<MeshRenderer>();

            // Luminous Segmented Tether Cable (6 smoothly scaled pooled capsules — -4 MeshRenderers!)
            var tetherRoot = new GameObject("TetherCablePool");
            tetherRoot.transform.SetParent(stageWorldRoot.transform, false);
            stageCtrl.tetherSegments = new Transform[SimConstants.TetherSegmentCount];
            stageCtrl.tetherRenderers = new MeshRenderer[SimConstants.TetherSegmentCount];
            for (int i = 0; i < SimConstants.TetherSegmentCount; ++i)
            {
                GameObject seg = CreateMeshChild($"Tether_{i:D2}", tetherRoot.transform, lowPolyCapsuleMesh, matJellyEdgeRib,
                    SimConstants.TimeRailCenter, Quaternion.identity, new Vector3(0.0058f, 0.02f, 0.0058f));
                stageCtrl.tetherSegments[i] = seg.transform;
                stageCtrl.tetherRenderers[i] = seg.GetComponent<MeshRenderer>();
            }

            // Rail Causal Ripple Pulse Orb (starts inactive until ripple fires!)
            GameObject pulseGo = CreateMeshChild("RailPulseOrb", railRoot.transform, sphereMesh, matSolvedFlashWhite,
                Vector3.zero, Quaternion.identity, Vector3.zero);
            pulseGo.SetActive(false);
            stageCtrl.railPulseOrbTr = pulseGo.transform;
            stageCtrl.railPulseOrbRenderer = pulseGo.GetComponent<MeshRenderer>();

            // 24 Pooled Collision Beads
            var beadsRoot = new GameObject("CollisionBeadsPool");
            beadsRoot.transform.SetParent(railRoot.transform, false);
            stageCtrl.collisionBeads = new CollisionBeadSlot[SimConstants.MaxCollisionBeads];
            for (int i = 0; i < SimConstants.MaxCollisionBeads; ++i)
            {
                GameObject beadGo = CreateMeshChild($"CollisionBead_{i:D2}", beadsRoot.transform, sphereMesh, matPropEditable,
                    Vector3.zero, Quaternion.identity, new Vector3(0.020f, 0.020f, 0.020f));
                var bCol = beadGo.AddComponent<SphereCollider>();
                bCol.radius = 1.15f;
                beadGo.AddComponent<SpatialAdapterHoverEffect>();
                var bInt = beadGo.AddComponent<TimeJellyInteractable>();
                bInt.kind = InteractableKind.CollisionBead;
                bInt.slotIndex = i;
                beadGo.SetActive(false);

                stageCtrl.collisionBeads[i] = new CollisionBeadSlot
                {
                    go = beadGo,
                    tr = beadGo.transform,
                    renderer = beadGo.GetComponent<MeshRenderer>(),
                    interactable = bInt
                };
            }

            // =========================================================================
            // 3. INDEPENDENTLY GRABBABLE ENDING & CODEX BOX (Strictly inside [0s, 8s]!)
            // =========================================================================
            var endingRoot = new GameObject("EndingBox");
            endingRoot.transform.SetParent(stageWorldRoot.transform, false);
            endingRoot.transform.position = SimConstants.EndingBoxCenter;
            endingRoot.transform.rotation = Quaternion.Euler(0f, -12f, 0f);
            stageCtrl.endingBoxRoot = endingRoot.transform;

            // Independently grabbable top handle bar (multi-window spatial panel!)
            var grabHandleColliders = new List<BoxCollider>();
            GameObject endingGrabBar = CreatePanelGrabHandle(endingRoot.transform, "EndingGrabHandle", new Vector3(0f, 0.104f, -0.01f),
                0.13f, InteractableKind.GrabPanelEnding, -1, cubeMesh, matJellyEdgeRib);
            grabHandleColliders.Add(endingGrabBar.GetComponent<BoxCollider>());

            CreateMeshChild("EndingBase", endingRoot.transform, cubeMesh, matStageBase,
                new Vector3(0f, -0.088f, 0f), Quaternion.identity, new Vector3(0.205f, 0.012f, 0.165f));

            // Combined status frame (RimBottom + 4 corner pillars -> 1 MeshRenderer, -4 entities, identical visuals!)
            var endFrames = new MeshRenderer[1];
            endFrames[0] = CreateMeshChild("EndingStatusFrame", endingRoot.transform, endingStatusFrameMesh, matFailCoral,
                Vector3.zero, Quaternion.identity, Vector3.one).GetComponent<MeshRenderer>();
            stageCtrl.endingFrameRenderers = endFrames;

            // Mini chapter-matched smoked backing & mini cyan shell in Ending Box
            CreateMeshChild("EndingSmokedBack", endingRoot.transform, chapterBackdropMeshes[3], matSmokedBacking,
                new Vector3(0f, 0.006f, 0.082f), Quaternion.identity, new Vector3(0.204f, 0.174f, 1f));
            GameObject endingMiniShellGo = CreateMeshChild("EndingMiniShell", endingRoot.transform, roundedJellyMesh, jellyShellMats[0],
                new Vector3(0f, 0.006f, 0f), Quaternion.identity, new Vector3(0.202f, 0.176f, 0.160f));
            stageCtrl.endingMiniShellRenderer = endingMiniShellGo.GetComponent<MeshRenderer>();

            // Real sculpted 3D swinging Golden Bell inside Ending Box (Japanese Oiled Walnut arch + Brushed Brass bell!)
            stageCtrl.endingBellVisual = CreateSculptedBellAssembly(
                "EndingGoalBell", endingRoot.transform, cubeMesh, sphereMesh, bellDomeMesh, bellStandFrameMesh, matBellStand, matBellGold);

            // 30 pooled miniature props in Ending Box
            var endPropsRoot = new GameObject("EndingMiniPropsPool");
            endPropsRoot.transform.SetParent(endingRoot.transform, false);
            stageCtrl.endingBoxProps = CreatePropPool(endPropsRoot.transform, "EndBox", 24, cubeMesh, matPropDomino, BodyShape.Box, withInteractable: false);
            stageCtrl.endingSphereProps = CreatePropPool(endPropsRoot.transform, "EndSphere", 4, sphereMesh, timeBucketMats[13], BodyShape.Sphere, withInteractable: false);
            stageCtrl.endingCylinderProps = CreatePropPool(endPropsRoot.transform, "EndCyl", 2, unitCylinderMesh, matBellGold, BodyShape.Cylinder, withInteractable: false);

            stageCtrl.endingHeaderText = CreateNativeTextLabel(
                "EndingHeaderLabel", endingRoot.transform, new Vector3(0f, 0.152f, -0.012f),
                "t=8.0s  ·  落空", 26, new Vector2(0.30f, 0.058f),
                new Color(1.0f, 0.98f, 0.95f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            // Placed strictly IN FRONT of EndingStatusFrame's front lip (localZ=-0.086m) & cleanly BELOW EndingBase (-0.094m) -> ZERO tray occlusion!
            stageCtrl.codexSummaryText = CreateNativeTextLabel(
                "CodexSummaryLabel", endingRoot.transform, new Vector3(0f, -0.148f, -0.098f),
                "图鉴 0/72 · ★0", 22, new Vector2(0.28f, 0.050f),
                new Color(0.98f, 0.99f, 1.0f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            // =========================================================================
            // 4. PINNED MOMENT BOXES (2, GRABBABLE) + CH4 ROOM-SCALE PAST GALLERY BOX
            // =========================================================================
            var pinnedParent = new GameObject("PinnedMomentBoxesPool");
            pinnedParent.transform.SetParent(stageWorldRoot.transform, false);
            stageCtrl.pinnedBoxes = new PinnedBoxVisual[SimConstants.MaxPinnedBoxes];
            for (int p = 0; p < SimConstants.MaxPinnedBoxes; ++p)
            {
                stageCtrl.pinnedBoxes[p] = CreatePinnedBoxVisual(
                    $"PinnedMomentBox_{p}", pinnedParent.transform,
                    new Vector3(-0.30f + p * 0.60f, SimConstants.PinnedBoxY, SimConstants.PinnedBoxZ),
                    p, cubeMesh, sphereMesh, unitCylinderMesh, lowPolyCapsuleMesh, roundedJellyMesh,
                    matStageBase, matJellyEdgeRib, jellyShellMats[0], matPropDomino, timeBucketMats[13], matBellGold,
                    grabHandleColliders);
            }

            stageCtrl.walkGalleryPastBox = CreatePinnedBoxVisual(
                "WalkGalleryPastBox_t0", pinnedParent.transform,
                new Vector3(-SimConstants.WalkIntoTimeRailHalfLength + 0.14f, SimConstants.PinnedBoxWalkY, SimConstants.PinnedBoxZ),
                -1, cubeMesh, sphereMesh, unitCylinderMesh, lowPolyCapsuleMesh, roundedJellyMesh,
                matStageBase, matPropEditable, jellyShellMats[0], matPropDomino, timeBucketMats[13], matBellGold,
                null);

            // =========================================================================
            // 5. L24 HIGH-FIVE YOUR PAST SELF (Single-Mesh Sculpted Silhouette + Twin Switches + Starbursts)
            // =========================================================================
            var ghostRoot = new GameObject("PastSelfGhostAvatar");
            ghostRoot.transform.SetParent(stageWorldRoot.transform, false);
            ghostRoot.transform.position = SimConstants.PastSelfAnchorWorldPos;
            stageCtrl.pastSelfGhostRoot = ghostRoot;

            // SINGLE sculpted translucent human-bust + raised-palm silhouette on ONE material (zero blocky robot seams!)
            GameObject silhouetteGo = CreateMeshChild(
                "PastSelfSilhouette", ghostRoot.transform,
                pastSelfSilhouetteMesh, matGhostAvatarCyan,
                Vector3.zero, Quaternion.Euler(0f, 152f, 0f), Vector3.one);
            stageCtrl.pastSelfSilhouetteTr = silhouetteGo.transform;
            stageCtrl.pastSelfSilhouetteRenderer = silhouetteGo.GetComponent<MeshRenderer>();
            ghostRoot.SetActive(false);

            GameObject swA = CreateTwinSwitchPodium(
                "TwinSwitchA", stageWorldRoot.transform, SimConstants.TwinSwitchAWorldPos,
                "开关 A · 过去", InteractableKind.TwinSwitchA,
                cubeMesh, unitCylinderMesh, matStageBase, matPropEditable, out MeshRenderer swARend);
            swA.SetActive(false);
            stageCtrl.twinSwitchARoot = swA;
            stageCtrl.twinSwitchARenderer = swARend;

            GameObject swB = CreateTwinSwitchPodium(
                "TwinSwitchB", stageWorldRoot.transform, SimConstants.TwinSwitchBWorldPos,
                "开关 B · 现在", InteractableKind.TwinSwitchB,
                cubeMesh, unitCylinderMesh, matStageBase, matPortalCyan, out MeshRenderer swBRend);
            swB.SetActive(false);
            stageCtrl.twinSwitchBRoot = swB;
            stageCtrl.twinSwitchBRenderer = swBRend;

            GameObject highFiveArc = CreateMeshChild("HighFiveArcBar", stageWorldRoot.transform,
                lowPolyCapsuleMesh, matSwitchActiveGold,
                SimConstants.NowStageCenter, Quaternion.identity, Vector3.zero);
            highFiveArc.SetActive(false);
            stageCtrl.highFiveArcBarTr = highFiveArc.transform;
            stageCtrl.highFiveArcRenderer = highFiveArc.GetComponent<MeshRenderer>();

            // Pre-baked twin golden-cyan palm-contact starburst bursts at Switch A & Switch B (0 runtime Instantiate!)
            GameObject burstA = BuildHighFiveStarburst(
                "HighFiveStarburstA", stageWorldRoot.transform,
                SimConstants.TwinSwitchAWorldPos + new Vector3(0f, 0.08f, 0f),
                sphereMesh, lowPolyCapsuleMesh, matSwitchActiveGold, matSolvedFlashWhite, matPropEditable);
            burstA.SetActive(false);
            stageCtrl.highFiveBurstARoot = burstA.transform;

            GameObject burstB = BuildHighFiveStarburst(
                "HighFiveStarburstB", stageWorldRoot.transform,
                SimConstants.TwinSwitchBWorldPos + new Vector3(0f, 0.08f, 0f),
                sphereMesh, lowPolyCapsuleMesh, matPortalCyan, matSolvedFlashWhite, matSwitchActiveGold);
            burstB.SetActive(false);
            stageCtrl.highFiveBurstBRoot = burstB.transform;

            // =========================================================================
            // 5B. REAL-WALL 72-ENDING HOLOGRAPHIC CODEX GRID (24x3, EXACTLY 2 DRAW CALLS!)
            // =========================================================================
            var codexWallRoot = new GameObject("CodexWallRoot");
            codexWallRoot.transform.SetParent(stageWorldRoot.transform, false);
            codexWallRoot.transform.position = SimConstants.CodexWallWorldPos;
            codexWallRoot.transform.rotation = Quaternion.Euler(8f, -6f, 0f);
            stageCtrl.codexWallRoot = codexWallRoot.transform;

            // Draw Call #1: Combined obsidian wall frame + 3 chapter dividers (mesh origin-symmetric at Z=0, placed at localZ=+0.002!)
            CreateMeshChild("CodexWallFrame", codexWallRoot.transform, codexWallFrameMesh, matStageBase,
                new Vector3(0f, 0f, 0.002f), Quaternion.identity, Vector3.one);

            // Draw Call #2: Single batched mesh of all 24x3 = 72 miniature jelly cubes (mesh origin-symmetric at Z=0, placed at localZ=-0.005!)
            GameObject codexGridGo = CreateMeshChild("CodexWallGrid72", codexWallRoot.transform, codexWallGrid72Mesh, matCodexAtlas,
                new Vector3(0f, 0f, -0.005f), Quaternion.identity, Vector3.one);
            stageCtrl.codexGridMeshFilter = codexGridGo.GetComponent<MeshFilter>();
            stageCtrl.codexGridRenderer = codexGridGo.GetComponent<MeshRenderer>();

            stageCtrl.codexWallTitleText = CreateNativeTextLabel(
                "CodexWallTitleLabel", codexWallRoot.transform, new Vector3(0f, 0.124f, -0.008f),
                "因果图鉴 · 0/72 结局", 26, new Vector2(0.46f, 0.056f),
                new Color(1.00f, 0.99f, 0.96f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            // =========================================================================
            // 6. INDEPENDENTLY GRABBABLE FREEZE CONTROL PANEL (Enlarged 1440p-crisp buttons!)
            // =========================================================================
            var controlsRoot = new GameObject("SpatialControls");
            controlsRoot.transform.SetParent(stageWorldRoot.transform, false);
            controlsRoot.transform.position = SimConstants.ControlsPanelCenter;
            controlsRoot.transform.rotation = Quaternion.Euler(0f, 12f, 0f);
            stageCtrl.controlsRoot = controlsRoot.transform;

            // Sleek chamfered obsidian backing card + independently grabbable top handle bar
            CreateMeshChild("ControlsBacking", controlsRoot.transform, cubeMesh, matStageBase,
                new Vector3(0f, -0.048f, 0.015f), Quaternion.identity, new Vector3(0.184f, 0.340f, 0.014f));
            GameObject controlsGrabBar = CreatePanelGrabHandle(controlsRoot.transform, "ControlsGrabHandle", new Vector3(0f, 0.132f, 0f),
                0.135f, InteractableKind.GrabPanelFreeze, -1, cubeMesh, matJellyEdgeRib);
            grabHandleColliders.Add(controlsGrabBar.GetComponent<BoxCollider>());
            stageCtrl.panelGrabHandleColliders = grabHandleColliders.ToArray();

            var ctrlBtnTexts = new List<SpatialAdapterNativeText>(5);
            var ctrlBtnCols = new List<BoxCollider>(5);

            // "下一关 →" button — HIDDEN until current level is cleared!
            GameObject btnNext = CreateNeutralGlassButton(controlsRoot.transform, "BtnNextLevel", new Vector3(0f, 0.076f, 0f),
                "下一关 →", InteractableKind.ButtonNextLevel, cubeMesh, matButtonGlass, matSolvedMint,
                out SpatialAdapterNativeText nextPill, out BoxCollider nextCol);
            btnNext.SetActive(false);
            stageCtrl.btnNextLevelGo = btnNext;
            ctrlBtnTexts.Add(nextPill);
            ctrlBtnCols.Add(nextCol);

            // Neutral Reset button
            CreateNeutralGlassButton(controlsRoot.transform, "BtnResetEdit", new Vector3(0f, 0.012f, 0f),
                "重置", InteractableKind.ButtonResetEdit, cubeMesh, matButtonGlass, matButtonBorder,
                out SpatialAdapterNativeText resetPill, out BoxCollider resetCol);
            ctrlBtnTexts.Add(resetPill);
            ctrlBtnCols.Add(resetCol);

            // Crisp 24-Level Switcher pill
            CreateNeutralGlassButton(controlsRoot.transform, "BtnCycleLevel", new Vector3(0f, -0.052f, 0f),
                "关卡 1/24", InteractableKind.ButtonCycleLevel, cubeMesh, matButtonGlass, matButtonBorder,
                out SpatialAdapterNativeText lvlPill, out BoxCollider lvlCol);
            stageCtrl.levelPillText = lvlPill;
            ctrlBtnTexts.Add(lvlPill);
            ctrlBtnCols.Add(lvlCol);

            // Automated Roadshow Quick Trigger button (actual rehearsed 4-act loop ~48.8s)
            CreateNeutralGlassButton(controlsRoot.transform, "BtnRoadshow", new Vector3(0f, -0.116f, 0f),
                "自动路演", InteractableKind.ButtonRoadshow, cubeMesh, matButtonGlass, matPropEditable,
                out SpatialAdapterNativeText roadshowPill, out BoxCollider roadshowCol);
            ctrlBtnTexts.Add(roadshowPill);
            ctrlBtnCols.Add(roadshowCol);

            // Shared Space (桌案窗) <-> Full Space (全空间) Mode Toggle button (uses existing shared materials, 0 new .mat!)
            GameObject btnSpace = CreateNeutralGlassButton(controlsRoot.transform, "BtnToggleSpace", new Vector3(0f, -0.180f, 0f),
                "切至桌案窗", InteractableKind.ButtonToggleSpace, cubeMesh, matButtonGlass, matPortalCyan,
                out SpatialAdapterNativeText spacePill, out BoxCollider spaceCol);
            stageCtrl.spaceModeButtonText = spacePill;
            ctrlBtnTexts.Add(spacePill);
            ctrlBtnCols.Add(spaceCol);
            Transform spaceBorderTr = btnSpace.transform.Find("BorderRim");
            if (spaceBorderTr != null)
                stageCtrl.spaceModeButtonBorderRenderer = spaceBorderTr.GetComponent<MeshRenderer>();

            stageCtrl.controlButtonTexts = ctrlBtnTexts.ToArray();
            stageCtrl.controlButtonColliders = ctrlBtnCols.ToArray();

            // 3. Verify Dual SpatialCamera invariant (1 Unconstrained open on load + 1 Constrained closed on load)
            SpatialCamera[] cams = UnityEngine.Object.FindObjectsByType<SpatialCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (cams.Length != 2)
                throw new Exception($"[TimeJellySceneBuilder] Expected exactly 2 SpatialCameras (Full + Shared), found {cams.Length}!");

            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
                throw new Exception($"[TimeJellySceneBuilder] Failed to save scene at {ScenePath}");

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                $"[TimeJellySceneBuilder] Scene baked cleanly to {ScenePath}. Dual SpatialCameras: " +
                $"Full({spatialCam.OutputConfiguration.mode}, openOnLoad={spatialCam.OpenWindowOnLoad}) + " +
                $"Shared({sharedSpatialCam.OutputConfiguration.mode}, openOnLoad={sharedSpatialCam.OpenWindowOnLoad}, " +
                $"dims={sharedSpatialCam.Dimensions}, out={sharedSpatialCam.OutputConfiguration.outputDimensions})");
        }

        [MenuItem("TimeJelly/3. Build And Export Android APK")]
        public static void BuildAndExportApk()
        {
            VerifyAllLevels();
            BuildSceneOnly();
            EnsureAndroidPlayerSettings();

            string apkPath = ResolveBuildOutputPath();
            string apkDir = Path.GetDirectoryName(apkPath);
            if (!string.IsNullOrEmpty(apkDir) && !Directory.Exists(apkDir))
                Directory.CreateDirectory(apkDir);

            var buildOptions = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                // BuildOptions.None -> lean offline debug-signed APK (<= 68 MiB), zero Development profiler bloat!
                options = BuildOptions.None
            };

            Debug.Log($"[TimeJellySceneBuilder] Starting Android APK export to: {apkPath}");
            BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                throw new Exception(
                    $"[TimeJellySceneBuilder] APK Build FAILED: result={summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}");
            }

            if (!File.Exists(apkPath))
                throw new Exception($"[TimeJellySceneBuilder] APK reported Succeeded but file missing at {apkPath}");

            var info = new FileInfo(apkPath);
            Debug.Log(
                $"[TimeJellySceneBuilder] APK BUILD SUCCEEDED! Path={apkPath}, Size={info.Length} bytes, " +
                $"Duration={summary.totalTime.TotalSeconds:0.0}s, Warnings={summary.totalWarnings}, Errors={summary.totalErrors}");
        }

        private static readonly string[] StaleFresnelGlbPaths =
        {
            "Assets/StreamingAssets/SpatialAdapterExport/Assets/TimeJelly/Generated/Materials/GhostAvatarCyan.mat.glb",
            "Assets/StreamingAssets/SpatialAdapterExport/Assets/TimeJelly/Generated/Materials/JellyShell_0.mat.glb",
            "Assets/StreamingAssets/SpatialAdapterExport/Assets/TimeJelly/Generated/Materials/JellyShell_1.mat.glb"
        };

        private static void CleanObsoleteGeneratedMaterials()
        {
            if (Directory.Exists(MaterialsDir))
            {
                foreach (string file in Directory.GetFiles(MaterialsDir, "*.mat", SearchOption.TopDirectoryOnly))
                {
                    string assetPath = file.Replace("\\", "/");
                    AssetDatabase.DeleteAsset(assetPath);
                }
            }

            // Force SpatialAdapter to re-export Fresnel transparent material GLBs from the regenerated PNGs
            for (int i = 0; i < StaleFresnelGlbPaths.Length; ++i)
            {
                if (File.Exists(StaleFresnelGlbPaths[i]))
                    AssetDatabase.DeleteAsset(StaleFresnelGlbPaths[i]);
            }
        }

        private static MeshRenderer[] Build12JellyEdgeRibs(
            Transform parent, Mesh capMesh, Material ribMat,
            float centerY, float hx, float hy, float hz, float radius)
        {
            var ribs = new MeshRenderer[12];
            int idx = 0;

            // 4 horizontal X ribs
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    ribs[idx++] = CreateMeshChild($"RibX_{idx}", parent, capMesh, ribMat,
                        new Vector3(0f, centerY + sy * hy, sz * hz),
                        Quaternion.Euler(0f, 0f, 90f),
                        new Vector3(radius, hx, radius)).GetComponent<MeshRenderer>();
                }

            // 4 vertical Y ribs
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    ribs[idx++] = CreateMeshChild($"RibY_{idx}", parent, capMesh, ribMat,
                        new Vector3(sx * hx, centerY, sz * hz),
                        Quaternion.identity,
                        new Vector3(radius, hy, radius)).GetComponent<MeshRenderer>();
                }

            // 4 depth Z ribs
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    ribs[idx++] = CreateMeshChild($"RibZ_{idx}", parent, capMesh, ribMat,
                        new Vector3(sx * hx, centerY + sy * hy, 0f),
                        Quaternion.Euler(90f, 0f, 0f),
                        new Vector3(radius, hz, radius)).GetComponent<MeshRenderer>();
                }

            return ribs;
        }

        /// <summary>
        /// Pre-bakes a recognizable 3D hanging Golden Bell (obsidian arch frame + pivoting flared bell dome + clapper).
        /// </summary>
        private static BellAssemblyVisual CreateSculptedBellAssembly(
            string name, Transform parent, Mesh cubeMesh, Mesh sphereMesh, Mesh bellDomeMesh, Mesh bellStandFrameMesh,
            Material frameMat, Material bellGoldMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);

            // Sculpted walnut & brass temple arch stand (origin-symmetric normalized height=1.0 -> scaled 128mm tall, 102.5mm base Z span, 62.7mm inner arch clearance for 51.9mm bell mouth)
            bool isSculptedStand = bellStandFrameMesh != null && bellStandFrameMesh.vertexCount >= 5000;
            Vector3 standPos = isSculptedStand ? new Vector3(0f, 0.064f, 0f) : Vector3.zero;
            Vector3 standScale = isSculptedStand ? new Vector3(0.158f, 0.128f, 0.104f) : Vector3.one;
            CreateMeshChild("BellStandFrame", root.transform, bellStandFrameMesh, frameMat,
                standPos, Quaternion.identity, standScale);

            // Pendulum pivot mounted at crossbar (swings around Z when struck along +X!)
            var pivot = new GameObject("BellPendulumPivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 0.110f, 0f);

            // Compact brass hanging shackle joining lotus crown apex into bottom rim of sculpted brass ring without plugging the hollow ring
            CreateMeshChild("BellHanger", pivot.transform, cubeMesh, bellGoldMat,
                isSculptedStand ? new Vector3(0f, -0.00825f, 0f) : new Vector3(0f, -0.0055f, 0f),
                Quaternion.identity,
                isSculptedStand ? new Vector3(0.0025f, 0.0075f, 0.0025f) : new Vector3(0.0045f, 0.013f, 0.0045f));

            // Sculpted Antique Bronze-Gold Temple Bell (uniform 70mm height, 51.9mm flared mouth, 2mm clear of posts, 26mm clear of stand base!)
            GameObject domeGo = CreateMeshChild("BellDome", pivot.transform, bellDomeMesh, bellGoldMat,
                new Vector3(0f, -0.041f, 0f), Quaternion.identity, new Vector3(0.070f, 0.070f, 0.070f));

            // Hanging Golden Clapper sphere protruding cleanly below the flared bell mouth (17mm clear of stand base even at 44 deg swing!)
            GameObject clapperGo = CreateMeshChild("BellClapper", pivot.transform, sphereMesh, bellGoldMat,
                new Vector3(0f, -0.078f, 0f), Quaternion.identity, new Vector3(0.014f, 0.014f, 0.014f));

            return new BellAssemblyVisual
            {
                rootGo = root,
                rootTr = root.transform,
                pendulumPivot = pivot.transform,
                domeRenderer = domeGo.GetComponent<MeshRenderer>(),
                clapperRenderer = clapperGo.GetComponent<MeshRenderer>()
            };
        }

        private static PinnedBoxVisual CreatePinnedBoxVisual(
            string name, Transform parent, Vector3 worldPos, int grabSlotIndex,
            Mesh cubeMesh, Mesh sphereMesh, Mesh cylMesh, Mesh capMesh, Mesh roundedJellyMesh,
            Material baseMat, Material trimMat, Material shellMat, Material dominoMat, Material marbleMat, Material bellMat,
            List<BoxCollider> grabHandleCollector)
        {
            var pRoot = new GameObject(name);
            pRoot.transform.SetParent(parent, false);
            pRoot.transform.position = worldPos;

            GameObject stem = CreateMeshChild("PinStem", pRoot.transform, capMesh, trimMat,
                new Vector3(0f, 0.115f, 0f), Quaternion.identity, new Vector3(0.004f, 0.048f, 0.004f));
            CreateMeshChild("PinBase", pRoot.transform, cubeMesh, baseMat,
                new Vector3(0f, -0.072f, 0f), Quaternion.identity, new Vector3(0.160f, 0.009f, 0.128f));

            if (grabSlotIndex >= 0)
            {
                GameObject pinGrab = CreatePanelGrabHandle(pRoot.transform, "PinGrabHandle", new Vector3(0f, 0.086f, -0.01f),
                    0.095f, InteractableKind.GrabPanelPinned, grabSlotIndex, cubeMesh, trimMat);
                if (grabHandleCollector != null)
                    grabHandleCollector.Add(pinGrab.GetComponent<BoxCollider>());
            }

            var pFrames = new MeshRenderer[2];
            pFrames[0] = CreateMeshChild("PinTrimBottom", pRoot.transform, cubeMesh, trimMat,
                new Vector3(0f, -0.066f, 0f), Quaternion.identity, new Vector3(0.166f, 0.004f, 0.134f)).GetComponent<MeshRenderer>();
            pFrames[1] = CreateMeshChild("PinMiniShell", pRoot.transform, roundedJellyMesh, shellMat,
                new Vector3(0f, 0.004f, 0f), Quaternion.identity, new Vector3(0.158f, 0.134f, 0.122f)).GetComponent<MeshRenderer>();

            var pPropsRoot = new GameObject("MiniProps");
            pPropsRoot.transform.SetParent(pRoot.transform, false);

            // Placed cleanly in front of PinTrimBottom (localZ=-0.067m) and below PinBase (-0.0765m) -> zero tray occlusion!
            var pLabel = CreateNativeTextLabel("PinTimeLabel", pRoot.transform, new Vector3(0f, -0.116f, -0.078f),
                "t=0.0s", 22, new Vector2(0.16f, 0.044f),
                new Color(1.00f, 0.99f, 0.98f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            pRoot.SetActive(false);

            return new PinnedBoxVisual
            {
                rootGo = pRoot,
                rootTr = pRoot.transform,
                stemTr = stem.transform,
                frameRenderers = pFrames,
                boxProps = CreatePropPool(pPropsRoot.transform, $"{name}_Box", 16, cubeMesh, dominoMat, BodyShape.Box, withInteractable: false),
                sphereProps = CreatePropPool(pPropsRoot.transform, $"{name}_Sph", 2, sphereMesh, marbleMat, BodyShape.Sphere, withInteractable: false),
                cylinderProps = CreatePropPool(pPropsRoot.transform, $"{name}_Cyl", 2, cylMesh, bellMat, BodyShape.Cylinder, withInteractable: false),
                labelText = pLabel
            };
        }

        private static GameObject CreatePanelGrabHandle(
            Transform parent, string name, Vector3 localPos, float width,
            InteractableKind kind, int slotIndex, Mesh cubeMesh, Material handleMat)
        {
            GameObject bar = CreateMeshChild(name, parent, cubeMesh, handleMat,
                localPos, Quaternion.identity, new Vector3(width, 0.010f, 0.014f));
            var col = bar.AddComponent<BoxCollider>();
            col.size = new Vector3(1.25f, 3.2f, 2.8f);
            bar.AddComponent<SpatialAdapterHoverEffect>();
            var inter = bar.AddComponent<TimeJellyInteractable>();
            inter.kind = kind;
            inter.slotIndex = slotIndex;
            return bar;
        }

        private static GameObject CreateTwinSwitchPodium(
            string name, Transform parent, Vector3 worldPos, string label, InteractableKind kind,
            Mesh cubeMesh, Mesh cylMesh, Material baseMat, Material padMat, out MeshRenderer padRenderer)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos;

            CreateMeshChild("PodiumBase", root.transform, cubeMesh, baseMat,
                new Vector3(0f, -0.036f, 0f), Quaternion.identity, new Vector3(0.145f, 0.042f, 0.145f));
            CreateMeshChild("PodiumAccentCollar", root.transform, cubeMesh, padMat,
                new Vector3(0f, -0.012f, 0f), Quaternion.identity, new Vector3(0.152f, 0.008f, 0.152f));

            GameObject pad = CreateMeshChild("SwitchPad", root.transform, cylMesh, padMat,
                new Vector3(0f, 0.008f, 0f), Quaternion.identity, new Vector3(0.105f, 0.026f, 0.105f));
            var col = pad.AddComponent<BoxCollider>();
            col.size = new Vector3(1.4f, 2.4f, 1.4f);
            pad.AddComponent<SpatialAdapterHoverEffect>();
            var inter = pad.AddComponent<TimeJellyInteractable>();
            inter.kind = kind;
            padRenderer = pad.GetComponent<MeshRenderer>();

            CreateNativeTextLabel($"{name}_Label", root.transform, new Vector3(0f, -0.070f, -0.086f),
                label, 24, new Vector2(0.22f, 0.050f),
                new Color(1.00f, 0.99f, 0.98f, 1f), new Color(0.05f, 0.07f, 0.11f, 0.94f));

            return root;
        }

        private static GameObject BuildL24FinaleDecor(
            Transform parent, Mesh cubeMesh, Mesh capsuleMesh,
            Material matBase, Material matGold, Material matCyan, Material matBellGold, Material matWhite)
        {
            var root = new GameObject("L24FinaleCeremonialDecor");
            root.transform.SetParent(parent, false);

            // Dual symmetrical ascending crystal pillars framing the Left (Past/Gold) & Right (Present/Cyan) flanks
            float[] stepHeights = { 0.075f, 0.125f, 0.175f };
            float[] stepZ = { -0.172f, 0.0f, 0.172f };
            for (int k = 0; k < 3; ++k)
            {
                float h = stepHeights[k];
                float cy = -0.212f + h * 0.5f;
                // Left (Past / Gold) flank pillars at x = -0.268 (clear of all physics lanes!)
                CreateMeshChild($"PastPillar_{k}", root.transform, cubeMesh, matBase,
                    new Vector3(-0.268f, cy, stepZ[k]), Quaternion.identity, new Vector3(0.024f, h, 0.024f));
                CreateMeshChild($"PastCap_{k}", root.transform, cubeMesh, matGold,
                    new Vector3(-0.268f, -0.212f + h + 0.008f, stepZ[k]), Quaternion.identity, new Vector3(0.028f, 0.014f, 0.028f));

                // Right (Present / Cyan) flank pillars at x = +0.268
                CreateMeshChild($"PresentPillar_{k}", root.transform, cubeMesh, matBase,
                    new Vector3(0.268f, cy, stepZ[k]), Quaternion.identity, new Vector3(0.024f, h, 0.024f));
                CreateMeshChild($"PresentCap_{k}", root.transform, cubeMesh, matCyan,
                    new Vector3(0.268f, -0.212f + h + 0.008f, stepZ[k]), Quaternion.identity, new Vector3(0.028f, 0.014f, 0.028f));
            }

            // Elevated Ceremonial Twin-Gate Archway (high at y=+0.195, clear above all dominoes/marbles!)
            CreateMeshChild("FinaleArchLeftCol", root.transform, capsuleMesh, matBellGold,
                new Vector3(-0.242f, 0.035f, 0.178f), Quaternion.identity, new Vector3(0.009f, 0.185f, 0.009f));
            CreateMeshChild("FinaleArchRightCol", root.transform, capsuleMesh, matCyan,
                new Vector3(0.242f, 0.035f, 0.178f), Quaternion.identity, new Vector3(0.009f, 0.185f, 0.009f));
            CreateMeshChild("FinaleArchCrownL", root.transform, cubeMesh, matGold,
                new Vector3(-0.122f, 0.210f, 0.178f), Quaternion.identity, new Vector3(0.240f, 0.012f, 0.014f));
            CreateMeshChild("FinaleArchCrownR", root.transform, cubeMesh, matCyan,
                new Vector3(0.122f, 0.210f, 0.178f), Quaternion.identity, new Vector3(0.240f, 0.012f, 0.014f));
            CreateMeshChild("FinaleArchKeystone", root.transform, cubeMesh, matWhite,
                new Vector3(0f, 0.212f, 0.174f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.030f, 0.030f, 0.018f));

            // Luminous inlaid Past-to-Present floor runway strip (flush inside baseplate)
            CreateMeshChild("FinaleRunwayGold", root.transform, cubeMesh, matGold,
                new Vector3(-0.132f, -0.217f, 0.015f), Quaternion.identity, new Vector3(0.256f, 0.004f, 0.014f));
            CreateMeshChild("FinaleRunwayCyan", root.transform, cubeMesh, matCyan,
                new Vector3(0.132f, -0.217f, 0.015f), Quaternion.identity, new Vector3(0.256f, 0.004f, 0.014f));

            return root;
        }

        private static GameObject BuildHighFiveStarburst(
            string name, Transform parent, Vector3 worldPos,
            Mesh sphereMesh, Mesh capsuleMesh,
            Material primaryMat, Material coreMat, Material accentMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = worldPos;

            // Luminous twin-palm contact core + outer ring
            CreateMeshChild("PalmCoreOrb", root.transform, sphereMesh, coreMat,
                Vector3.zero, Quaternion.identity, Vector3.one * 0.044f);
            CreateMeshChild("PalmOuterGlow", root.transform, sphereMesh, primaryMat,
                Vector3.zero, Quaternion.identity, new Vector3(0.088f, 0.018f, 0.088f));

            // 8 crisp radial starburst rays (radius <= 0.090m, strictly localized at the switch podium!)
            for (int r = 0; r < 8; ++r)
            {
                float angDeg = r * 45f;
                float rad = angDeg * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad) * 0.72f, 0f).normalized;
                float rayLen = (r % 2 == 0) ? 0.046f : 0.032f;
                Material rayMat = (r % 2 == 0) ? primaryMat : accentMat;
                CreateMeshChild($"BurstRay_{r}", root.transform, capsuleMesh, rayMat,
                    dir * (0.038f + rayLen * 0.45f),
                    Quaternion.FromToRotation(Vector3.up, dir),
                    new Vector3(0.0055f, rayLen * 0.55f, 0.0055f));
            }

            return root;
        }

        private static GameObject CreateNeutralGlassButton(
            Transform parent, string name, Vector3 localPos, string label,
            InteractableKind kind, Mesh cubeMesh, Material glassMat, Material borderMat,
            out SpatialAdapterNativeText textComp, out BoxCollider buttonCollider)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPos;

            // Enlarged chamfered obsidian glass button card for razor-sharp 1440p legibility
            CreateMeshChild("BorderRim", holder.transform, cubeMesh, borderMat,
                new Vector3(0f, 0f, 0.002f), Quaternion.identity, new Vector3(0.160f, 0.054f, 0.014f));

            GameObject body = CreateMeshChild("GlassBody", holder.transform, cubeMesh, glassMat,
                Vector3.zero, Quaternion.identity, new Vector3(0.152f, 0.048f, 0.018f));
            var col = body.AddComponent<BoxCollider>();
            col.size = new Vector3(1.15f, 1.30f, 2.0f);
            buttonCollider = col;
            body.AddComponent<SpatialAdapterHoverEffect>();
            var inter = body.AddComponent<TimeJellyInteractable>();
            inter.kind = kind;

            textComp = CreateNativeTextLabel($"{name}_Label", holder.transform, new Vector3(0f, 0f, -0.016f),
                label, 24, new Vector2(0.146f, 0.042f),
                new Color(1.00f, 1.00f, 1.00f, 1f), new Color(0.06f, 0.08f, 0.12f, 0.18f));

            return holder;
        }

        private static string ResolveBuildOutputPath()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; ++i)
            {
                if (string.Equals(args[i], "-buildOutput", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(args[i], "--output", StringComparison.OrdinalIgnoreCase))
                {
                    string candidate = args[i + 1];
                    if (!string.IsNullOrEmpty(candidate))
                        return Path.GetFullPath(candidate);
                }
            }
            return Path.GetFullPath(DefaultApkPath);
        }

        private static void EnsureAndroidPlayerSettings()
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.oliverluo.timejelly");
            PlayerSettings.companyName = "OliverLuo";
            PlayerSettings.productName = "TimeJelly";
            PlayerSettings.bundleVersion = "6.0.0";
            PlayerSettings.Android.bundleVersionCode = 6;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.SplashScreen.show = false;
#if UNITY_6000_0_OR_NEWER
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
#endif
#if UNITY_ANDROID
            UnityEditor.Android.UserBuildSettings.DebugSymbols.level = Unity.Android.Types.DebugSymbolLevel.None;
#endif
#pragma warning disable CS0618
            EditorUserBuildSettings.androidCreateSymbols = AndroidCreateSymbols.Disabled;
#pragma warning restore CS0618
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

            ConfigureAndAssignAppIcon();
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureAndAssignAppIcon()
        {
            if (!File.Exists(AppIconPath))
            {
                throw new FileNotFoundException($"[TimeJellySceneBuilder] Missing original 1024x1024 app icon at {AppIconPath}");
            }

            AssetDatabase.ImportAsset(AppIconPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(AppIconPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 1024;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.isReadable = true;
                importer.SaveAndReimport();
            }

            Texture2D appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
            if (appIcon == null)
            {
                throw new Exception($"[TimeJellySceneBuilder] Failed to load Texture2D app icon from {AppIconPath}");
            }

            // 1. Default icon (NamedBuildTarget.Unknown, IconKind.Any)
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { appIcon }, IconKind.Any);

            // 2. Android general icons (NamedBuildTarget.Android, IconKind.Any)
            int[] anySizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Android, IconKind.Any);
            if (anySizes != null && anySizes.Length > 0)
            {
                var androidAny = new Texture2D[anySizes.Length];
                for (int i = 0; i < androidAny.Length; ++i)
                    androidAny[i] = appIcon;
                PlayerSettings.SetIcons(NamedBuildTarget.Android, androidAny, IconKind.Any);
            }

            // 3. Android platform-specific icon slots (Round, Legacy; clear Adaptive or set cleanly)
#if UNITY_ANDROID
#pragma warning disable CS0618
            AssignAndroidPlatformIcons(UnityEditor.Android.AndroidPlatformIconKind.Round, appIcon);
            AssignAndroidPlatformIcons(UnityEditor.Android.AndroidPlatformIconKind.Legacy, appIcon);
#pragma warning restore CS0618
#endif

            Debug.Log($"[TimeJellySceneBuilder] Assigned original app icon ({appIcon.width}x{appIcon.height}) from {AppIconPath}.");
        }

#if UNITY_ANDROID
        private static void AssignAndroidPlatformIcons(PlatformIconKind kind, Texture2D appIcon)
        {
            PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            if (icons == null || icons.Length == 0) return;
            for (int i = 0; i < icons.Length; ++i)
            {
                icons[i].SetTexture(appIcon);
            }
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }
#endif

        private static SpatialCameraConfiguration BuildOrLoadSharedVolumeCameraConfig()
        {
            SpatialCameraConfiguration cfg =
                AssetDatabase.LoadAssetAtPath<SpatialCameraConfiguration>(SharedVolumeCameraConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<SpatialCameraConfiguration>();
                cfg.mode = SpatialCamera.CameraMode.Constrained;
                cfg.outputDimensions = SimConstants.SharedVolumeOutputDimensions;
                AssetDatabase.CreateAsset(cfg, SharedVolumeCameraConfigPath);
            }
            else
            {
                cfg.mode = SpatialCamera.CameraMode.Constrained;
                cfg.outputDimensions = SimConstants.SharedVolumeOutputDimensions;
                EditorUtility.SetDirty(cfg);
            }
            AssetDatabase.SaveAssets();
            return cfg;
        }

        private static void ConfigureSpatialAdapterSettings()
        {
            SpatialCameraConfiguration unconstrainedCfg =
                AssetDatabase.LoadAssetAtPath<SpatialCameraConfiguration>(UnconstrainedCameraConfigPath);

            var runtimeSettings = AssetDatabase.LoadAssetAtPath<SpatialAdapterRuntimeSettings>(RuntimeSettingsPath);
            if (runtimeSettings != null && unconstrainedCfg != null)
            {
                var so = new SerializedObject(runtimeSettings);
                so.FindProperty("m_enableSpatialAdapter").boolValue = true;
                so.FindProperty("m_defaultSpatialCameraConfiguration").objectReferenceValue = unconstrainedCfg;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(runtimeSettings);
            }

            var exporterSettings = AssetDatabase.LoadAssetAtPath<SpatialAdapterExporterSettings>(ExporterSettingsPath);
            if (exporterSettings != null)
            {
                var so = new SerializedObject(exporterSettings);
                so.FindProperty("m_exportMaterials").boolValue = true;
                so.FindProperty("m_exportShaderGraphs").boolValue = false;
                so.FindProperty("m_exportAssetBundle").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(exporterSettings);
            }

            AssetDatabase.SaveAssets();
        }

        private static void EnsureDirectories()
        {
            Directory.CreateDirectory(MaterialsDir);
            Directory.CreateDirectory(TexturesDir);
            Directory.CreateDirectory(PbrTexturesDir);
            Directory.CreateDirectory(MeshesDir);
            Directory.CreateDirectory("Assets/Scenes");
        }

        private static void ConfigurePbrTextureImporters()
        {
            if (!Directory.Exists(PbrTexturesDir))
                return;

            foreach (string file in Directory.GetFiles(PbrTexturesDir, "*.png", SearchOption.TopDirectoryOnly))
            {
                string assetPath = file.Replace("\\", "/");
                string fname = Path.GetFileName(assetPath);
                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null) continue;

                bool isNormal = fname.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase);
                bool isMS = fname.EndsWith("_MetallicSmoothness.png", StringComparison.OrdinalIgnoreCase)
                         || fname.EndsWith("_MS.png", StringComparison.OrdinalIgnoreCase);

                importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.convertToNormalmap = false;
                importer.sRGBTexture = !(isNormal || isMS);
                importer.alphaSource = isMS
                    ? TextureImporterAlphaSource.FromInput
                    : TextureImporterAlphaSource.None;
                importer.alphaIsTransparency = false;
                importer.mipmapEnabled = false;
                importer.maxTextureSize = 512;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.isReadable = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;

                var androidSettings = new TextureImporterPlatformSettings
                {
                    name = "Android",
                    overridden = true,
                    maxTextureSize = 512,
                    resizeAlgorithm = TextureResizeAlgorithm.Mitchell,
                    compressionQuality = 100,
                    format = isMS
                        ? TextureImporterFormat.RGBA32
                        : (isNormal
                            ? TextureImporterFormat.ASTC_6x6
                            : TextureImporterFormat.ASTC_4x4)
                };
                importer.SetPlatformTextureSettings(androidSettings);
                importer.SaveAndReimport();
            }
        }

        private static void LoadPbrTextureSet(
            string prefix,
            out Texture2D baseMap,
            out Texture2D normalMap,
            out Texture2D metallicSmoothnessMap)
        {
            string basePath = File.Exists($"{PbrTexturesDir}/{prefix}_BaseMap.png")
                ? $"{PbrTexturesDir}/{prefix}_BaseMap.png"
                : $"{PbrTexturesDir}/{prefix}_Base.png";
            string normPath = $"{PbrTexturesDir}/{prefix}_Normal.png";
            string msPath = File.Exists($"{PbrTexturesDir}/{prefix}_MetallicSmoothness.png")
                ? $"{PbrTexturesDir}/{prefix}_MetallicSmoothness.png"
                : $"{PbrTexturesDir}/{prefix}_MS.png";

            baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);
            metallicSmoothnessMap = AssetDatabase.LoadAssetAtPath<Texture2D>(msPath);

            if (baseMap == null || normalMap == null || metallicSmoothnessMap == null)
                throw new Exception($"[TimeJellySceneBuilder] Missing required PBR texture set '{prefix}' under {PbrTexturesDir}");

            if (baseMap.width != 512 || baseMap.height != 512 ||
                normalMap.width != 512 || normalMap.height != 512 ||
                metallicSmoothnessMap.width != 512 || metallicSmoothnessMap.height != 512)
            {
                throw new Exception(
                    $"[TimeJellySceneBuilder] PBR texture resolution mismatch for '{prefix}': " +
                    $"Base={baseMap.width}x{baseMap.height}, Norm={normalMap.width}x{normalMap.height}, MS={metallicSmoothnessMap.width}x{metallicSmoothnessMap.height} (all must be 512x512!)");
            }
        }

        private static PropPoolSlot[] CreatePropPool(
            Transform parent, string prefix, int count, Mesh mesh, Material defaultMat,
            BodyShape shape, bool withInteractable)
        {
            var pool = new PropPoolSlot[count];
            for (int i = 0; i < count; ++i)
            {
                GameObject go = CreateMeshChild($"{prefix}_{i:D2}", parent, mesh, defaultMat,
                    Vector3.zero, Quaternion.identity, Vector3.one * 0.02f);

                Collider col = null;
                TimeJellyInteractable interactable = null;

                if (withInteractable)
                {
                    if (shape == BodyShape.Sphere)
                    {
                        var sc = go.AddComponent<SphereCollider>();
                        sc.radius = 0.65f;
                        col = sc;
                    }
                    else
                    {
                        var bc = go.AddComponent<BoxCollider>();
                        bc.size = new Vector3(1.6f, 1.3f, 1.6f);
                        col = bc;
                    }
                    col.enabled = false;

                    go.AddComponent<SpatialAdapterHoverEffect>();
                    interactable = go.AddComponent<TimeJellyInteractable>();
                    interactable.kind = InteractableKind.EditableProp;
                    interactable.enabled = false;
                }

                go.SetActive(false);

                pool[i] = new PropPoolSlot
                {
                    go = go,
                    tr = go.transform,
                    renderer = go.GetComponent<MeshRenderer>(),
                    collider = col,
                    interactable = interactable
                };
            }
            return pool;
        }

        private static SpatialAdapterNativeText CreateNativeTextLabel(
            string name, Transform parent, Vector3 localPos, string text, int fontSize,
            Vector2 bgSize, Color textColor, Color bgColor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var nt = go.AddComponent<SpatialAdapterNativeText>();
            nt.Text = text;
            nt.TextSize = fontSize;
            nt.TextColor = textColor;
            nt.Justification = TextJustification.Center;
            nt.BackgroundColor = bgColor;
            nt.BackgroundSize = bgSize;
            nt.BackgroundCornerRadius = 10;
            return nt;
        }

        private static GameObject CreateMeshChild(
            string name, Transform parent, Mesh mesh, Material sharedMat,
            Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // =========================================================================
        // Shared Material Library (EXACTLY 40 .mat assets)
        // =========================================================================

        private static Material[] BuildTimeBucketMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) throw new Exception("Missing shader: Universal Render Pipeline/Unlit");

            Color goldPast = HexColor("#FF9B15");
            Color warmGold = HexColor("#FFD257");
            Color presentWhiteGold = HexColor("#FFFDF2");
            Color aquaCyan = HexColor("#3FE0D0");
            Color futureCyan = HexColor("#0EA5E9");

            var mats = new Material[SimConstants.TimeBucketCount];
            int half = SimConstants.TimeBucketCount / 2;
            for (int i = 0; i < SimConstants.TimeBucketCount; ++i)
            {
                Color c;
                if (i < half - 1)
                {
                    float u = i / (float)Mathf.Max(1, half - 2);
                    c = Color.Lerp(goldPast, warmGold, u);
                }
                else if (i <= half)
                {
                    c = presentWhiteGold;
                }
                else
                {
                    float u = (i - (half + 1)) / (float)Mathf.Max(1, SimConstants.TimeBucketCount - half - 2);
                    c = Color.Lerp(aquaCyan, futureCyan, u);
                }

                string path = $"{MaterialsDir}/TimeBucket_{i:D2}.mat";
                mats[i] = CreateOrUpdateMaterial(path, unlit, mat =>
                {
                    mat.SetColor("_BaseColor", c);
                    mat.SetFloat("_Surface", 0f);
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                });
            }
            return mats;
        }

        private static Material[] BuildJellyShellMaterials(Texture2D fresnelTex)
        {
            Color cyanTint = HexColor("#7FE3D4");
            float[] alphas = { 0.14f, 0.18f };
            int[] queues = { 3000, 3001 };

            var mats = new Material[2];
            for (int i = 0; i < 2; ++i)
            {
                Color tint = new Color(cyanTint.r, cyanTint.g, cyanTint.b, alphas[i]);
                mats[i] = BuildTransparentUnlitMaterial($"JellyShell_{i}", tint, fresnelTex, queues[i], CullMode.Back);
            }
            return mats;
        }

        private static Material BuildTransparentUnlitMaterial(string name, Color tint, Texture2D map, int renderQueue, CullMode cull)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) throw new Exception("Missing shader: Universal Render Pipeline/Unlit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, unlit, mat =>
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetFloat("_Cull", (float)cull);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetColor("_BaseColor", tint);
                if (map != null) mat.SetTexture("_BaseMap", map);
                int queueOffset = Mathf.Clamp(renderQueue - (int)RenderQueue.Transparent, -50, 50);
                if (mat.HasProperty("_QueueOffset"))
                    mat.SetFloat("_QueueOffset", queueOffset);
                mat.renderQueue = renderQueue;
            });
        }

        private static Material BuildOpaqueUnlitTexturedMaterial(string name, Color color, Texture2D map)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) throw new Exception("Missing shader: Universal Render Pipeline/Unlit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, unlit, mat =>
            {
                mat.SetFloat("_Surface", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetColor("_BaseColor", color);
                if (map != null) mat.SetTexture("_BaseMap", map);
                mat.renderQueue = (int)RenderQueue.Geometry;
            });
        }

        private static Material BuildLitPbrMaterial(
            string name,
            Color baseColor,
            Texture2D baseMap,
            Texture2D normalMap,
            float bumpScale,
            Texture2D metallicSmoothnessMap,
            float metallic,
            float smoothness,
            Color emission)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new Exception("Missing shader: Universal Render Pipeline/Lit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, lit, mat =>
            {
                mat.SetFloat("_Surface", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.SetColor("_BaseColor", baseColor);
                mat.SetTexture("_BaseMap", baseMap);

                if (normalMap != null)
                {
                    mat.SetTexture("_BumpMap", normalMap);
                    mat.SetFloat("_BumpScale", bumpScale);
                    mat.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    mat.SetTexture("_BumpMap", null);
                    mat.DisableKeyword("_NORMALMAP");
                }

                if (metallicSmoothnessMap != null)
                {
                    mat.SetTexture("_MetallicGlossMap", metallicSmoothnessMap);
                    if (mat.HasProperty("_SmoothnessTextureChannel"))
                        mat.SetFloat("_SmoothnessTextureChannel", 0f); // Metallic Alpha
                    mat.SetFloat("_Metallic", metallic);
                    mat.SetFloat("_Smoothness", smoothness);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                else
                {
                    mat.SetTexture("_MetallicGlossMap", null);
                    mat.SetFloat("_Metallic", metallic);
                    mat.SetFloat("_Smoothness", smoothness);
                    mat.DisableKeyword("_METALLICSPECGLOSSMAP");
                }

                if (emission.maxColorComponent > 0.001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                mat.renderQueue = (int)RenderQueue.Geometry;
            });
        }

        private static Material BuildLitTexturedMaterial(string name, Color baseColor, Texture2D map, float metallic, float smoothness, Color emission)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new Exception("Missing shader: Universal Render Pipeline/Lit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, lit, mat =>
            {
                mat.SetFloat("_Surface", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetColor("_BaseColor", baseColor);
                if (map != null) mat.SetTexture("_BaseMap", map);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission.maxColorComponent > 0.001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                mat.renderQueue = (int)RenderQueue.Geometry;
            });
        }

        private static Material BuildOpaqueUnlitMaterial(string name, Color color)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) throw new Exception("Missing shader: Universal Render Pipeline/Unlit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, unlit, mat =>
            {
                mat.SetFloat("_Surface", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetColor("_BaseColor", color);
                mat.renderQueue = (int)RenderQueue.Geometry;
            });
        }

        private static Material BuildLitMaterial(string name, Color baseColor, float metallic, float smoothness, Color emission)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new Exception("Missing shader: Universal Render Pipeline/Lit");

            string path = $"{MaterialsDir}/{name}.mat";
            return CreateOrUpdateMaterial(path, lit, mat =>
            {
                mat.SetFloat("_Surface", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetColor("_BaseColor", baseColor);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission.maxColorComponent > 0.001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", emission);
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
                mat.renderQueue = (int)RenderQueue.Geometry;
            });
        }

        private static Material CreateOrUpdateMaterial(string assetPath, Shader shader, Action<Material> configure)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                configure(mat);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
                configure(mat);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static Color HexColor(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        // =========================================================================
        // Procedural Textures (Cyan Fresnel Jelly, Glowing Now Slice, Contact Shadow)
        // =========================================================================

        private static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Texture2D BuildOrLoadFresnelTexture()
        {
            string path = $"{TexturesDir}/JellyFresnelEdge.png";
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; ++y)
            {
                float v = (y + 0.5f) / size;
                float dy = Mathf.Abs(v - 0.5f) * 2f;
                for (int x = 0; x < size; ++x)
                {
                    float u = (x + 0.5f) / size;
                    float dx = Mathf.Abs(u - 0.5f) * 2f;

                    float edge = Mathf.Pow(Mathf.Pow(dx, 4f) + Mathf.Pow(dy, 4f), 0.25f);
                    float rim = Smooth01(0.62f, 0.98f, edge);
                    float crispEdge = Smooth01(0.89f, 0.995f, edge);
                    float streak = Mathf.Exp(-Mathf.Pow((u + v - 1.15f) * 5.2f, 2f)) * 0.34f;

                    float alpha = Mathf.Clamp01(0.18f + rim * 0.78f + streak * 0.22f);
                    float r = Mathf.Clamp01(0.54f + crispEdge * 0.44f + streak * 0.32f);
                    float g = Mathf.Clamp01(0.92f + crispEdge * 0.08f + streak * 0.08f);
                    float b = Mathf.Clamp01(0.88f + crispEdge * 0.12f + streak * 0.10f);

                    pixels[y * size + x] = new Color(r, g, b, alpha);
                }
            }

            return SavePngTexture(path, tex, pixels);
        }

        private static Texture2D BuildOrLoadNowSliceTexture()
        {
            string path = $"{TexturesDir}/NowSliceGrad.png";
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; ++y)
            {
                float v = (y + 0.5f) / size;
                float dy = Mathf.Abs(v - 0.5f) * 2f;
                for (int x = 0; x < size; ++x)
                {
                    float u = (x + 0.5f) / size;
                    float dx = Mathf.Abs(u - 0.5f) * 2f;
                    float edge = Mathf.Max(dx, dy);
                    float borderGlow = Mathf.SmoothStep(0.76f, 0.99f, edge);
                    float scanLine = 0.08f * Mathf.Sin(v * Mathf.PI * 16f);
                    float alpha = Mathf.Clamp01(0.42f + borderGlow * 0.58f + scanLine);
                    pixels[y * size + x] = new Color(0.76f + borderGlow * 0.24f, 1.0f, 0.96f, alpha);
                }
            }

            return SavePngTexture(path, tex, pixels);
        }

        private static Texture2D BuildOrLoadContactShadowTexture()
        {
            string path = $"{TexturesDir}/ContactShadowDisc.png";
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; ++y)
            {
                float dy = ((y + 0.5f) / size - 0.5f) * 2f;
                for (int x = 0; x < size; ++x)
                {
                    float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * 0.92f;
                    pixels[y * size + x] = new Color(0.02f, 0.03f, 0.05f, a);
                }
            }

            return SavePngTexture(path, tex, pixels);
        }

        private static Texture2D SavePngTexture(string path, Texture2D tex, Color32[] pixels)
        {
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.isReadable = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // =========================================================================
        // Procedural Low-Poly Meshes (Rounded Jelly, Capsule, Dust, UnitCylinder, BellDome)
        // =========================================================================

        private static Mesh BuildOrLoadRoundedBoxMesh()
        {
            string path = $"{MeshesDir}/RoundedJellyBox.asset";
            Mesh mesh = CreateRoundedCubeMesh(gridRes: 6, bevelRadius: 0.08f);
            mesh.name = "RoundedJellyBox";
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static Mesh CreateRoundedCubeMesh(int gridRes, float bevelRadius)
        {
            float half = 0.5f;
            float inner = half - bevelRadius;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            Vector3[] faceNormals = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            Vector3[] faceTangents = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, Vector3.right, Vector3.right };
            Vector3[] faceBitangents = { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.back, Vector3.forward };

            for (int f = 0; f < 6; ++f)
            {
                int baseVert = verts.Count;
                Vector3 n = faceNormals[f];
                Vector3 t = faceTangents[f];
                Vector3 b = faceBitangents[f];

                for (int j = 0; j <= gridRes; ++j)
                {
                    float v = j / (float)gridRes;
                    float sv = (v - 0.5f) * 2f * half;
                    for (int i = 0; i <= gridRes; ++i)
                    {
                        float u = i / (float)gridRes;
                        float su = (u - 0.5f) * 2f * half;

                        Vector3 cubePt = n * half + t * su + b * sv;
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(cubePt.x, -inner, inner),
                            Mathf.Clamp(cubePt.y, -inner, inner),
                            Mathf.Clamp(cubePt.z, -inner, inner));

                        Vector3 diff = cubePt - clamped;
                        Vector3 normal = diff.sqrMagnitude > 1e-6f ? diff.normalized : n;
                        verts.Add(clamped + normal * bevelRadius);
                        norms.Add(normal);
                        uvs.Add(new Vector2(u, v));
                    }
                }

                int stride = gridRes + 1;
                for (int j = 0; j < gridRes; ++j)
                {
                    for (int i = 0; i < gridRes; ++i)
                    {
                        int v00 = baseVert + j * stride + i;
                        int v10 = v00 + 1;
                        int v01 = v00 + stride;
                        int v11 = v01 + 1;

                        Vector3 e1 = verts[v01] - verts[v00];
                        Vector3 e2 = verts[v10] - verts[v00];
                        if (Vector3.Dot(Vector3.Cross(e1, e2), n) >= 0f)
                        {
                            tris.Add(v00); tris.Add(v01); tris.Add(v10);
                            tris.Add(v10); tris.Add(v01); tris.Add(v11);
                        }
                        else
                        {
                            tris.Add(v00); tris.Add(v10); tris.Add(v01);
                            tris.Add(v10); tris.Add(v11); tris.Add(v01);
                        }
                    }
                }
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildOrLoadLowPolyCapsuleMesh()
        {
            string path = $"{MeshesDir}/LowPolyCapsule.asset";
            const int sides = 8;
            const float halfCyl = 0.72f;
            const float capTip = 1.0f;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            verts.Add(new Vector3(0f, -capTip, 0f));
            norms.Add(Vector3.down);
            uvs.Add(new Vector2(0.5f, 0f));

            for (int i = 0; i < sides; ++i)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float cx = Mathf.Cos(a);
                float sz = Mathf.Sin(a);
                verts.Add(new Vector3(cx, -halfCyl, sz));
                norms.Add(new Vector3(cx, -0.35f, sz).normalized);
                uvs.Add(new Vector2(i / (float)sides, 0.25f));
            }
            for (int i = 0; i < sides; ++i)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float cx = Mathf.Cos(a);
                float sz = Mathf.Sin(a);
                verts.Add(new Vector3(cx, halfCyl, sz));
                norms.Add(new Vector3(cx, 0.35f, sz).normalized);
                uvs.Add(new Vector2(i / (float)sides, 0.75f));
            }

            int topTip = verts.Count;
            verts.Add(new Vector3(0f, capTip, 0f));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 1f));

            for (int i = 0; i < sides; ++i)
            {
                int next = (i + 1) % sides;
                int b0 = 1 + i, b1 = 1 + next;
                int t0 = 1 + sides + i, t1 = 1 + sides + next;
                tris.Add(0); tris.Add(b0); tris.Add(b1);
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(b1); tris.Add(t0); tris.Add(t1);
                tris.Add(topTip); tris.Add(t1); tris.Add(t0);
            }

            var mesh = new Mesh { name = "LowPolyCapsule" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static Mesh BuildOrLoadDustDiamondMesh()
        {
            string path = $"{MeshesDir}/DustDiamond.asset";
            Vector3[] verts =
            {
                new Vector3(0f, 0.5f, 0f),
                new Vector3(0.5f, 0f, 0f),
                new Vector3(0f, 0f, 0.5f),
                new Vector3(-0.5f, 0f, 0f),
                new Vector3(0f, 0f, -0.5f),
                new Vector3(0f, -0.5f, 0f)
            };
            int[] tris =
            {
                0, 2, 1,  0, 3, 2,  0, 4, 3,  0, 1, 4,
                5, 1, 2,  5, 2, 3,  5, 3, 4,  5, 4, 1
            };
            Vector2[] uvs =
            {
                new Vector2(0.5f, 1f), new Vector2(0f, 0.5f), new Vector2(0.25f, 0.5f),
                new Vector2(0.5f, 0.5f), new Vector2(0.75f, 0.5f), new Vector2(0.5f, 0f)
            };
            var mesh = new Mesh { name = "DustDiamond", vertices = verts, uv = uvs, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static Mesh BuildOrLoadUnitCylinderMesh()
        {
            string path = $"{MeshesDir}/UnitCylinder.asset";
            const int sides = 16;
            const float radius = 0.5f;
            const float halfH = 0.5f;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int i = 0; i <= sides; ++i)
            {
                float u = i / (float)sides;
                float a = u * Mathf.PI * 2f;
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                Vector3 n = new Vector3(x, 0f, z);
                verts.Add(new Vector3(x * radius, -halfH, z * radius)); norms.Add(n); uvs.Add(new Vector2(u, 0f));
                verts.Add(new Vector3(x * radius, halfH, z * radius)); norms.Add(n); uvs.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < sides; ++i)
            {
                int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(b1); tris.Add(t0); tris.Add(t1);
            }

            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, halfH, 0f)); norms.Add(Vector3.up); uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; ++i)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                verts.Add(new Vector3(x * radius, halfH, z * radius)); norms.Add(Vector3.up); uvs.Add(new Vector2(0.5f + x * 0.5f, 0.5f + z * 0.5f));
            }
            for (int i = 0; i < sides; ++i)
            {
                int next = (i + 1) % sides;
                tris.Add(topCenter); tris.Add(topCenter + 1 + next); tris.Add(topCenter + 1 + i);
            }

            int botCenter = verts.Count;
            verts.Add(new Vector3(0f, -halfH, 0f)); norms.Add(Vector3.down); uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; ++i)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float x = Mathf.Cos(a), z = Mathf.Sin(a);
                verts.Add(new Vector3(x * radius, -halfH, z * radius)); norms.Add(Vector3.down); uvs.Add(new Vector2(0.5f + x * 0.5f, 0.5f + z * 0.5f));
            }
            for (int i = 0; i < sides; ++i)
            {
                int next = (i + 1) % sides;
                tris.Add(botCenter); tris.Add(botCenter + 1 + i); tris.Add(botCenter + 1 + next);
            }

            var mesh = new Mesh { name = "UnitCylinder" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Real lathe-spun flared temple/desk Bell Dome mesh (unit height [-0.5..+0.5], flared lip radius 0.5)!
        /// </summary>
        private static Mesh BuildOrLoadBellDomeMesh()
        {
            string path = $"{MeshesDir}/BellDome.asset";
            const int sides = 16;
            // Profile (y, radius) from crown (+0.5) down to flared bell mouth (-0.5)
            Vector2[] profile =
            {
                new Vector2( 0.50f, 0.08f),
                new Vector2( 0.44f, 0.24f),
                new Vector2( 0.26f, 0.31f),
                new Vector2( 0.00f, 0.34f),
                new Vector2(-0.26f, 0.40f),
                new Vector2(-0.42f, 0.50f),
                new Vector2(-0.50f, 0.52f),
                new Vector2(-0.50f, 0.44f)
            };

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int rings = profile.Length;
            for (int r = 0; r < rings; ++r)
            {
                float y = profile[r].x;
                float rad = profile[r].y;
                float v = r / (float)(rings - 1);
                for (int s = 0; s <= sides; ++s)
                {
                    float u = s / (float)sides;
                    float a = u * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                    uvs.Add(new Vector2(u, v));
                }
            }

            int stride = sides + 1;
            for (int r = 0; r < rings - 1; ++r)
            {
                for (int s = 0; s < sides; ++s)
                {
                    int i00 = r * stride + s;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    tris.Add(i00); tris.Add(i10); tris.Add(i01);
                    tris.Add(i10); tris.Add(i11); tris.Add(i01);
                }
            }

            // Crown cap
            int topCenter = verts.Count;
            verts.Add(new Vector3(0f, 0.51f, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s < sides; ++s)
            {
                tris.Add(topCenter); tris.Add(s + 1); tris.Add(s);
            }

            var mesh = new Mesh { name = "BellDome" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static Mesh SaveOrReplaceMeshAsset(string assetPath, Mesh freshMesh)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(freshMesh, existing);
                UnityEngine.Object.DestroyImmediate(freshMesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(freshMesh, assetPath);
            return freshMesh;
        }

        private static Mesh GetBuiltinPrimitiveMesh(PrimitiveType type)
        {
            GameObject temp = GameObject.CreatePrimitive(type);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(temp);
            return mesh;
        }
    }
}
