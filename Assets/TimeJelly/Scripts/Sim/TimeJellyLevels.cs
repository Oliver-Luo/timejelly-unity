using System.Collections.Generic;
using UnityEngine;

namespace TimeJelly.Sim
{
    /// <summary>
    /// Pure data-driven catalog of all 24 signature TimeJelly v2.0.0 levels (4 Chapters x 6):
    /// - Chapter 1 (L01-L06) Nudge         : Broken Bridge, Twin Paths, Delayed Ramp, Counter-Cascade, Precision Gap, Chain Relay.
    /// - Chapter 2 (L07-L12) Stretch       : Slow-Mo Gate, Twin Arches, Fast-Forward Surge, Falling Arch, Staggered Crossing, Resonance Finale.
    /// - Chapter 3 (L13-L18) Loop          : Bootstrap Loop, Twin-Tier Loop, Echo Breach, Mirrored Loop, Staggered Loop, Mobius Cascade.
    /// - Chapter 4 (L19-L24) Walk&Synthesis: 3.0m Room-Scale Timeline culminating in L24 "High-Five Your Past Self"!
    ///
    /// Every single level:
    /// - Uses strictly <= 16 pooled bodies (<= 24 box, <= 4 sphere, <= 2 cylinder, <= 6 hero).
    /// - Richly fills the 0.60m x 0.48m x 0.42m gelatin volume (left = earlier Gold, right = later Cyan).
    /// - Guarantees all 3 physically reachable endings: Miss (initial), Bell (canonical within par), and Paradox (paradoxEdit).
    /// </summary>
    public static class TimeJellyLevels
    {
        public static LevelSpec[] CreateAllLevels()
        {
            return new[]
            {
                // Chapter 1: Nudge (L01 - L06)
                BuildDominoBridgeLevel(
                    num: 1, id: "L01_BrokenBridge", cn: "L1 断桥骨牌", en: "L1 Broken Bridge",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    dominoCount: 6, editableSlot: 3, reverseParadoxLane: false, dominoH: 0.114f, spacing: 0.075f, startX: -0.245f),

                BuildWedgeDeflectLevel(
                    num: 2, id: "L02_TwinPaths", cn: "L2 双路交汇", en: "L2 Twin Paths",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    marbleVelX: 0.35f, gateDominoCount: 2, chuteZ: -0.055f),

                BuildTiltRampLevel(
                    num: 3, id: "L03_DelayRamp", cn: "L3 延时斜坡", en: "L3 Delay Ramp",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    lowerDominoCount: 2, upperRampY: 0.215f),

                BuildDominoBridgeLevel(
                    num: 4, id: "L04_CounterCascade", cn: "L4 逆向多米诺", en: "L4 Counter-Cascade",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    dominoCount: 6, editableSlot: 2, reverseParadoxLane: true, dominoH: 0.114f, spacing: 0.075f, startX: -0.245f),

                BuildElevatedRelayLevel(
                    num: 5, id: "L05_PrecisionGap", cn: "L5 精确缺口", en: "L5 Precision Gap",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    relayCount: 4, editableRelayIdx: 1, marbleVelX: 0.28f),

                BuildWedgeDeflectLevel(
                    num: 6, id: "L06_ChainRelay", cn: "L6 接力链条", en: "L6 Chain Relay",
                    chapter: 0, verb: ChapterVerb.Nudge, roomScale: false,
                    marbleVelX: 0.36f, gateDominoCount: 3, chuteZ: -0.055f),

                // Chapter 2: Stretch (L07 - L12)
                BuildStretchGateLevel(
                    num: 7, id: "L07_SlowMoGate", cn: "L7 慢门穿行", en: "L7 Slow-Mo Gate",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    twinGates: false, marbleVelX: 0.64f, gateH: 0.118f, finaleDominoCount: 1, withStarterChute: false),

                BuildStretchGateLevel(
                    num: 8, id: "L08_TwinArches", cn: "L8 双门拱廊", en: "L8 Twin Arches",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    twinGates: true, marbleVelX: 0.66f, gateH: 0.120f, finaleDominoCount: 1, withStarterChute: false),

                BuildFastForwardSurgeLevel(
                    num: 9, id: "L09_FastForwardSurge", cn: "L9 加速跃迁", en: "L9 Fast-Forward Surge",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    heroVelX: 0.42f, heroDamping: 1.4f, finaleDominoX: 0.068f),

                BuildStretchGateLevel(
                    num: 10, id: "L10_FallingArch", cn: "L10 慢降天桥", en: "L10 Falling Arch",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    twinGates: false, marbleVelX: 0.65f, gateH: 0.132f, finaleDominoCount: 2, withStarterChute: false),

                BuildStretchGateLevel(
                    num: 11, id: "L11_StaggeredCrossing", cn: "L11 时间错峰", en: "L11 Staggered Crossing",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    twinGates: true, marbleVelX: 0.68f, gateH: 0.122f, finaleDominoCount: 2, withStarterChute: false),

                BuildStretchGateLevel(
                    num: 12, id: "L12_ResonanceFinale", cn: "L12 时空谐振", en: "L12 Temporal Resonance",
                    chapter: 1, verb: ChapterVerb.Stretch, roomScale: false,
                    twinGates: true, marbleVelX: 0.70f, gateH: 0.126f, finaleDominoCount: 2, withStarterChute: true),

                // Chapter 3: Loop (L13 - L18)
                BuildCausalLoopLevel(
                    num: 13, id: "L13_BootstrapLoop", cn: "L13 因果回环", en: "L13 Bootstrap Loop",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: 0.072f, echoZ: -0.044f, portalStartZ: -0.082f, primaryVelX: 0.36f, echoVelX: 0.62f,
                    emitTime: 0.30f, dominoCount: 4, dominoH: 0.102f, dominoSpacing: 0.062f),

                BuildCausalLoopLevel(
                    num: 14, id: "L14_TwinTierLoop", cn: "L14 双阶回传", en: "L14 Twin-Tier Loop",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: 0.076f, echoZ: -0.046f, portalStartZ: -0.086f, primaryVelX: 0.38f, echoVelX: 0.66f,
                    emitTime: 0.28f, dominoCount: 3, dominoH: 0.112f, dominoSpacing: 0.070f),

                BuildCausalLoopLevel(
                    num: 15, id: "L15_EchoBreach", cn: "L15 回声破门", en: "L15 Echo Breach",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: 0.070f, echoZ: -0.042f, portalStartZ: -0.084f, primaryVelX: 0.37f, echoVelX: 0.72f,
                    emitTime: 0.26f, dominoCount: 4, dominoH: 0.108f, dominoSpacing: 0.065f),

                BuildCausalLoopLevel(
                    num: 16, id: "L16_MirroredLoop", cn: "L16 镜像回环", en: "L16 Mirrored Loop",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: -0.070f, echoZ: 0.048f, portalStartZ: 0.082f, primaryVelX: 0.36f, echoVelX: 0.64f,
                    emitTime: 0.30f, dominoCount: 4, dominoH: 0.104f, dominoSpacing: 0.062f),

                BuildCausalLoopLevel(
                    num: 17, id: "L17_StaggeredLoop", cn: "L17 延时回环", en: "L17 Staggered Loop",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: 0.072f, echoZ: -0.044f, portalStartZ: -0.082f, primaryVelX: 0.35f, echoVelX: 0.68f,
                    emitTime: 0.42f, dominoCount: 5, dominoH: 0.098f, dominoSpacing: 0.058f),

                BuildCausalLoopLevel(
                    num: 18, id: "L18_MobiusCascade", cn: "L18 莫比乌斯链", en: "L18 Mobius Cascade",
                    chapter: 2, verb: ChapterVerb.Loop, roomScale: false, isPastSelfFinale: false,
                    primaryZ: 0.074f, echoZ: -0.046f, portalStartZ: -0.088f, primaryVelX: 0.38f, echoVelX: 0.70f,
                    emitTime: 0.32f, dominoCount: 5, dominoH: 0.102f, dominoSpacing: 0.060f),

                // Chapter 4: Walk & Synthesis — 3.0m Room-Scale Timeline (L19 - L24)
                BuildElevatedRelayLevel(
                    num: 19, id: "L19_WalkIntoTime", cn: "L19 步入时间", en: "L19 Walk Into Time",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true,
                    relayCount: 5, editableRelayIdx: 1, marbleVelX: 0.28f),

                BuildStretchGateLevel(
                    num: 20, id: "L20_StretchCorridor", cn: "L20 长廊慢影", en: "L20 Stretch Corridor",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true,
                    twinGates: true, marbleVelX: 0.70f, gateH: 0.122f, finaleDominoCount: 2, withStarterChute: false),

                BuildCausalLoopLevel(
                    num: 21, id: "L21_LoopGallery", cn: "L21 环廊回响", en: "L21 Loop Gallery",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true, isPastSelfFinale: false,
                    primaryZ: 0.072f, echoZ: -0.044f, portalStartZ: -0.082f, primaryVelX: 0.36f, echoVelX: 0.66f,
                    emitTime: 0.30f, dominoCount: 4, dominoH: 0.106f, dominoSpacing: 0.064f),

                BuildTiltRampLevel(
                    num: 22, id: "L22_GrandDualRamp", cn: "L22 双坡跨步", en: "L22 Grand Dual Ramp",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true,
                    lowerDominoCount: 3, upperRampY: 0.215f),

                BuildWedgeDeflectLevel(
                    num: 23, id: "L23_SpatialOverture", cn: "L23 时空合奏", en: "L23 Spatial Overture",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true,
                    marbleVelX: 0.37f, gateDominoCount: 3, chuteZ: -0.055f),

                BuildCausalLoopLevel(
                    num: 24, id: "L24_HighFivePastSelf", cn: "L24 与过去的自己击掌", en: "L24 High-Five Your Past Self",
                    chapter: 3, verb: ChapterVerb.WalkSynthesis, roomScale: true, isPastSelfFinale: true,
                    primaryZ: 0.072f, echoZ: -0.042f, portalStartZ: -0.082f, primaryVelX: 0.36f, echoVelX: 0.68f,
                    emitTime: 0.30f, dominoCount: 4, dominoH: 0.108f, dominoSpacing: 0.064f)
            };
        }

        // =========================================================================
        // Archetype 1: Bold Full-Width Domino Bridge + Dual-Lane Paradox Fracture
        // =========================================================================
        private static LevelSpec BuildDominoBridgeLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            int dominoCount, int editableSlot, bool reverseParadoxLane,
            float dominoH, float spacing, float startX)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float dominoW = 0.052f;
            const float dominoT = 0.016f;
            const float parkZ = -0.105f;
            const float paradoxZ = 0.105f;
            float dominoCenterY = floorY + dominoH * 0.5f + 0.0004f;

            var list = new List<BodySpec>(16);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.55f));

            int editableIdx = -1;
            float editableX = 0f;

            for (int d = 0; d < dominoCount; ++d)
            {
                float x = startX + d * spacing;
                bool isEdit = d == editableSlot;
                bool isHero = d == 0 || d == editableSlot || d == dominoCount - 1 || d == editableSlot + 1;
                Vector3 pos = new Vector3(x, dominoCenterY + (d == 0 ? 0.001f : 0f), isEdit ? parkZ : 0f);
                Vector3 euler = d == 0 ? new Vector3(0f, 0f, -12f) : Vector3.zero;
                Vector3 initV = d == 0 ? new Vector3(0.11f, 0f, 0f) : Vector3.zero;
                Vector3 initW = d == 0 ? new Vector3(0f, 0f, -2.0f) : Vector3.zero;

                BodySpec dom = MakeDomino(
                    isEdit ? $"Domino_{d}_Editable" : $"Domino_{d}",
                    pos, euler, new Vector3(dominoT, dominoH, dominoW),
                    isEditable: isEdit, isHero: isHero, initVel: initV, initAngVel: initW);

                if (isEdit)
                {
                    editableIdx = list.Count;
                    editableX = x;
                    dom.role = BodyRole.EditableDomino;
                    dom.editMode = EditMode.TranslateXZ;
                    dom.editMinOffset = new Vector3(-0.04f, 0f, -0.04f);
                    dom.editMaxOffset = new Vector3(0.04f, 0f, 0.24f);
                }
                list.Add(dom);
            }

            float bellX = startX + dominoCount * spacing;
            int goalIdx = list.Count;
            list.Add(MakeGoalBell("GoalBell", new Vector3(bellX, floorY + 0.052f, 0f)));

            // Back-lane Paradox Fracture (z = +0.105m): bridging it knocks ParadoxDomino straight into ParadoxRift!
            float dir = reverseParadoxLane ? -1f : 1f;
            float pStarterX = editableX - dir * spacing;
            float pReceiverX = editableX + dir * spacing;
            float pRiftX = editableX + dir * (spacing + 0.082f);

            list.Add(MakeDomino("ParadoxStarter",
                new Vector3(pStarterX, dominoCenterY + 0.001f, paradoxZ),
                new Vector3(0f, 0f, -12f * dir), new Vector3(dominoT, dominoH, dominoW),
                isEditable: false, isHero: false,
                initVel: new Vector3(0.11f * dir, 0f, 0f),
                initAngVel: new Vector3(0f, 0f, -2.0f * dir)));

            list.Add(MakeDomino("ParadoxReceiver",
                new Vector3(pReceiverX, dominoCenterY, paradoxZ),
                Vector3.zero, new Vector3(dominoT, dominoH, dominoW),
                isEditable: false, isHero: true));

            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(pRiftX, floorY + 0.036f, paradoxZ)));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.272f, floorY + 0.010f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.020f, 0.30f), BodyRole.StaticObstacle, friction: 0.5f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 2.0f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.060f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0f, 0f, -parkZ),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0f, 0f, paradoxZ - parkZ),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                canonicalPinTime = 0.65f
            };
        }

        // =========================================================================
        // Archetype 2: Marble + Guide Wedge (+52 deg ray -> Bell, shifted ray -> Paradox)
        // =========================================================================
        private static LevelSpec BuildWedgeDeflectLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            float marbleVelX, int gateDominoCount, float chuteZ)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.036f;
            const float dominoH = 0.088f;
            const float dominoT = 0.012f;
            float dominoCenterY = floorY + dominoH * 0.5f + 0.0004f;
            float zShift = chuteZ - (-0.055f);

            var list = new List<BodySpec>(14);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.45f));

            list.Add(MakeStaticBox("LaunchChute", new Vector3(-0.155f, floorY + 0.030f, chuteZ),
                new Vector3(0f, 0f, -18f), new Vector3(0.130f, 0.014f, 0.064f),
                BodyRole.StaticObstacle, friction: 0.06f, bounciness: 0.05f));

            list.Add(new BodySpec
            {
                name = "Marble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.190f, floorY + 0.068f, chuteZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.95f,
                linearDamping = 0.02f,
                angularDamping = 0.05f,
                bounciness = 0.0f,
                dynamicFriction = 0.03f,
                staticFriction = 0.03f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                initialVelocity = new Vector3(marbleVelX, 0f, 0f)
            });

            int editableIdx = list.Count;
            list.Add(new BodySpec
            {
                name = "GuideWedge_Editable",
                role = BodyRole.EditableWedge,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(0.020f, floorY + 0.026f, -0.135f + zShift),
                initialLocalEuler = new Vector3(0f, 52f, 0f),
                size = new Vector3(0.018f, 0.052f, 0.140f),
                mass = 5.0f,
                bounciness = 0.0f,
                dynamicFriction = 0.02f,
                staticFriction = 0.02f,
                isKinematic = true,
                isHero = true,
                isEditable = true,
                editMode = EditMode.TranslateXZ,
                editMinOffset = new Vector3(-0.06f, 0f, -0.04f),
                editMaxOffset = new Vector3(0.15f, 0f, 0.16f)
            });

            // Exact zero-bounce tangent guide ray along (+0.788, +0.616) (+38.0 deg from +X)
            // Wedge Canonical (0.020, -0.045) exits tip s=+0.070 at (+0.0586, +0.0194); D1 sits 9mm clear at s=+0.085
            Vector2 rayStart = new Vector2(0.0704f, 0.0286f + zShift);
            Vector2 rayStep = new Vector2(0.0410f, 0.0320f);
            for (int g = 0; g < gateDominoCount; ++g)
            {
                Vector2 pt = rayStart + rayStep * g;
                BodySpec gd = MakeDomino($"GateDomino_{g + 1}",
                    new Vector3(pt.x, dominoCenterY, pt.y),
                    new Vector3(0f, -38f, 0f), new Vector3(dominoT, dominoH, 0.068f),
                    isEditable: false, isHero: g < 2);
                gd.mass = 0.08f;
                list.Add(gd);
            }

            Vector2 bellPt = rayStart + rayStep * gateDominoCount;
            int goalIdx = list.Count;
            BodySpec bell = MakeGoalBell("GoalBell", new Vector3(bellPt.x, floorY + 0.048f, bellPt.y));
            bell.size = new Vector3(0.034f, 0.090f, 0.034f);
            bell.mass = 0.08f;
            list.Add(bell);

            // Paradox Rift sits cleanly on the right-shifted (+0.125m X) tangent guide ray (+0.220, +0.038),
            // 84.8mm perpendicular clear of the Canonical Bell ray (capture radius 38mm) and 93mm clear of Initial!
            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(0.220f, floorY + 0.024f, 0.038f + zShift)));

            list.Add(MakeStaticBox("MissStop", new Vector3(0.245f, floorY + 0.024f, chuteZ), Vector3.zero,
                new Vector3(0.014f, 0.048f, 0.11f), BodyRole.StaticObstacle, friction: 0.6f, bounciness: 0.05f));

            list.Add(MakeStaticBox("BackCurb", new Vector3(0.04f, floorY + 0.014f, 0.180f), Vector3.zero,
                new Vector3(0.44f, 0.028f, 0.012f), BodyRole.StaticObstacle, friction: 0.5f, bounciness: 0.1f));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.270f, floorY + 0.014f, 0.04f), Vector3.zero,
                new Vector3(0.012f, 0.028f, 0.28f), BodyRole.StaticObstacle, friction: 0.5f, bounciness: 0.1f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 2.0f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.038f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0f, 0f, 0.090f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0.125f, 0f, 0.090f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                canonicalPinTime = 0.45f
            };
        }

        // =========================================================================
        // Archetype 3: Two-Stage Tilt Ramp (0 deg = Miss, -20 deg = Bell, +24 deg = Paradox)
        // =========================================================================
        private static LevelSpec BuildTiltRampLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            int lowerDominoCount, float upperRampY)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.038f;
            const float dominoH = 0.094f;
            const float dominoW = 0.048f;
            const float dominoT = 0.014f;
            float dominoCenterY = floorY + dominoH * 0.5f + 0.0004f;

            var list = new List<BodySpec>(14);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.35f));

            // Starts flat (0 deg) so marble rests cleanly (Miss); tilt right (-20) -> Bell; tilt left (+24) -> Paradox!
            int editableIdx = list.Count;
            list.Add(new BodySpec
            {
                name = "UpperRamp_Editable",
                role = BodyRole.EditableRamp,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(-0.125f, floorY + upperRampY, 0f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(0.180f, 0.014f, 0.072f),
                mass = 5.0f,
                bounciness = 0.15f,
                dynamicFriction = 0.05f,
                staticFriction = 0.05f,
                isKinematic = true,
                isHero = true,
                isEditable = true,
                editMode = EditMode.TiltZ,
                editMinOffset = new Vector3(0f, 0f, -36f),
                editMaxOffset = new Vector3(0f, 0f, 34f)
            });

            list.Add(new BodySpec
            {
                name = "DropMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.140f, floorY + upperRampY + 0.028f, 0f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.45f,
                linearDamping = 0.02f,
                angularDamping = 0.05f,
                bounciness = 0.18f,
                dynamicFriction = 0.05f,
                staticFriction = 0.05f,
                isKinematic = false,
                isHero = true,
                isEditable = false
            });

            list.Add(MakeStaticBox("LowerCatchRamp", new Vector3(-0.015f, floorY + 0.062f, 0f),
                new Vector3(0f, 0f, -24f), new Vector3(0.150f, 0.014f, 0.074f),
                BodyRole.StaticObstacle, friction: 0.04f, bounciness: 0.10f));

            float domX = 0.074f;
            float domSpacing = 0.054f;
            for (int d = 0; d < lowerDominoCount; ++d)
            {
                list.Add(MakeDomino($"LowerDomino_{d + 1}",
                    new Vector3(domX + d * domSpacing, dominoCenterY, 0f),
                    Vector3.zero, new Vector3(dominoT, dominoH, dominoW),
                    isEditable: false, isHero: d < 2));
            }

            int goalIdx = list.Count;
            list.Add(MakeGoalBell("GoalBell", new Vector3(domX + lowerDominoCount * domSpacing, floorY + 0.048f, 0f)));

            // Paradox Rift directly under the left lip of UpperRamp when tilted +24 deg
            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(-0.235f, floorY + 0.115f, 0f)));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.272f, floorY + 0.012f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.024f, 0.32f), BodyRole.StaticObstacle, friction: 0.6f, bounciness: 0.05f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 2.0f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.068f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = Vector3.zero,
                    eulerOffset = new Vector3(0f, 0f, -20f),
                    timeStretchFactor = 1.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = Vector3.zero,
                    eulerOffset = new Vector3(0f, 0f, 24f),
                    timeStretchFactor = 1.0f
                },
                canonicalPinTime = 0.50f
            };
        }

        // =========================================================================
        // Archetype 4: Elevated Launch Marble -> Domino Relay + Paradox Lane
        // =========================================================================
        private static LevelSpec BuildElevatedRelayLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            int relayCount, int editableRelayIdx, float marbleVelX)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.038f;
            const float dominoH = 0.104f;
            const float dominoW = 0.048f;
            const float dominoT = 0.014f;
            const float spacing = 0.065f;
            const float parkZ = -0.100f;
            const float paradoxZ = 0.105f;
            float dominoCenterY = floorY + dominoH * 0.5f + 0.0004f;

            var list = new List<BodySpec>(16);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.48f));

            list.Add(MakeStaticBox("GrandLaunchRamp", new Vector3(-0.190f, floorY + 0.068f, 0f),
                new Vector3(0f, 0f, -18f), new Vector3(0.120f, 0.014f, 0.066f),
                BodyRole.StaticObstacle, friction: 0.04f, bounciness: 0.05f));

            list.Add(new BodySpec
            {
                name = "RelayMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.222f, floorY + 0.106f, 0f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.40f,
                linearDamping = 0.01f,
                angularDamping = 0.04f,
                bounciness = 0.18f,
                dynamicFriction = 0.04f,
                staticFriction = 0.04f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                initialVelocity = new Vector3(marbleVelX, 0f, 0f)
            });

            int editableIdx = -1;
            float editableX = 0f;
            float firstX = -0.088f;

            for (int r = 0; r < relayCount; ++r)
            {
                float x = firstX + r * spacing;
                bool isEdit = r == editableRelayIdx;
                BodySpec dom = MakeDomino(
                    isEdit ? "PivotDomino_Editable" : $"RelayDomino_{r + 1}",
                    new Vector3(x, dominoCenterY, isEdit ? parkZ : 0f),
                    Vector3.zero, new Vector3(dominoT, dominoH, dominoW),
                    isEditable: isEdit, isHero: r < 3);
                dom.mass = 0.12f;

                if (isEdit)
                {
                    editableIdx = list.Count;
                    editableX = x;
                    dom.role = BodyRole.EditableDomino;
                    dom.editMode = EditMode.TranslateXZ;
                    dom.editMinOffset = new Vector3(-0.04f, 0f, -0.04f);
                    dom.editMaxOffset = new Vector3(0.04f, 0f, 0.24f);
                }
                list.Add(dom);
            }

            int goalIdx = list.Count;
            list.Add(MakeGoalBell("GoalBell", new Vector3(firstX + relayCount * spacing, floorY + 0.050f, 0f)));

            // Low catch curb prevents falling marble from crossing the domino gap without Domino #2
            list.Add(MakeStaticBox("MarbleCatchCurb", new Vector3(-0.056f, floorY + 0.009f, 0f),
                Vector3.zero, new Vector3(0.010f, 0.018f, 0.088f),
                BodyRole.StaticObstacle, friction: 0.6f, bounciness: 0.05f));

            // Back-lane Paradox fracture
            list.Add(MakeDomino("ParadoxStarter",
                new Vector3(editableX - spacing, dominoCenterY + 0.001f, paradoxZ),
                new Vector3(0f, 0f, -12f), new Vector3(dominoT, dominoH, dominoW),
                isEditable: false, isHero: false,
                initVel: new Vector3(0.11f, 0f, 0f),
                initAngVel: new Vector3(0f, 0f, -2.0f)));

            list.Add(MakeDomino("ParadoxReceiver",
                new Vector3(editableX + spacing, dominoCenterY, paradoxZ),
                Vector3.zero, new Vector3(dominoT, dominoH, dominoW),
                isEditable: false, isHero: false));

            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(editableX + spacing + 0.078f, floorY + 0.036f, paradoxZ)));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.272f, floorY + 0.012f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.024f, 0.30f), BodyRole.StaticObstacle, friction: 0.5f, bounciness: 0.05f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 2.0f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.060f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0f, 0f, -parkZ),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0f, 0f, paradoxZ - parkZ),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                canonicalPinTime = 0.80f
            };
        }

        // =========================================================================
        // Archetype 5: Chapter 2 Time Stretch (0.25x slow gate -> Bell, 2.0x surge -> Paradox)
        // =========================================================================
        private static LevelSpec BuildStretchGateLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            bool twinGates, float marbleVelX, float gateH, int finaleDominoCount, bool withStarterChute)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.038f;
            const float paradoxZ = -0.115f;

            var list = new List<BodySpec>(14);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.35f));

            if (withStarterChute)
            {
                list.Add(MakeStaticBox("StarterGuide", new Vector3(-0.215f, floorY + 0.010f, 0.036f), Vector3.zero,
                    new Vector3(0.110f, 0.020f, 0.012f), BodyRole.StaticObstacle, friction: 0.2f, bounciness: 0.05f));
            }

            // Fast unstretched Hero Marble zipping along z = 0
            list.Add(new BodySpec
            {
                name = "StretchMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.155f, floorY + marbleD * 0.5f + 0.001f, 0f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.55f,
                linearDamping = 0.005f,
                angularDamping = 0.02f,
                bounciness = 0.22f,
                dynamicFriction = 0.02f,
                staticFriction = 0.02f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = false,
                initialVelocity = new Vector3(marbleVelX, 0f, 0f)
            });

            // Primary dilated Falling Gate Barrier (standing on +Z, slamming down across z=0 at 1.0x; clears comfortably at <= 0.48x slow-mo)
            list.Add(new BodySpec
            {
                name = "FallingGateBarrier",
                role = BodyRole.TimeStretchGate,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(twinGates ? -0.035f : 0.000f, floorY + gateH * 0.5f + 0.001f, 0.110f),
                initialLocalEuler = new Vector3(-20f, 0f, 0f),
                size = new Vector3(0.056f, gateH, 0.020f),
                mass = 2.80f,
                linearDamping = 0.02f,
                angularDamping = 0.04f,
                bounciness = 0.08f,
                dynamicFriction = 0.55f,
                staticFriction = 0.60f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = true,
                initialVelocity = new Vector3(0f, 0f, -0.10f),
                initialAngularVelocity = new Vector3(-4.4f, 0f, 0f)
            });

            if (twinGates)
            {
                list.Add(new BodySpec
                {
                    name = "FallingGateBarrier_2",
                    role = BodyRole.TimeStretchGate,
                    shape = BodyShape.Box,
                    initialLocalPos = new Vector3(0.046f, floorY + gateH * 0.5f + 0.001f, 0.114f),
                    initialLocalEuler = new Vector3(-16f, 0f, 0f),
                    size = new Vector3(0.052f, gateH, 0.020f),
                    mass = 2.60f,
                    linearDamping = 0.02f,
                    angularDamping = 0.04f,
                    bounciness = 0.08f,
                    dynamicFriction = 0.55f,
                    staticFriction = 0.60f,
                    isKinematic = false,
                    isHero = true,
                    isEditable = false,
                    affectedByTimeStretch = true,
                    initialVelocity = new Vector3(0f, 0f, -0.08f),
                    initialAngularVelocity = new Vector3(-3.6f, 0f, 0f)
                });
            }

            // Editable Cyan Time-Stretch Handle (+X -> 0.25x slow-mo; -X -> 2.0x fast-forward!)
            int editableIdx = list.Count;
            list.Add(new BodySpec
            {
                name = "TimeStretchHandle_Editable",
                role = BodyRole.EditableStretchHandle,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(0.000f, floorY + 0.220f, 0.000f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(0.046f, 0.046f, 0.046f),
                mass = 5.0f,
                isKinematic = true,
                isHero = false,
                isEditable = true,
                editMode = EditMode.TimeStretchX,
                editMinOffset = new Vector3(-0.14f, 0f, 0f),
                editMaxOffset = new Vector3(0.14f, 0f, 0f)
            });

            float domStartX = finaleDominoCount > 1 ? 0.115f : 0.130f;
            float domStep = 0.056f;
            for (int d = 0; d < finaleDominoCount; ++d)
            {
                BodySpec fd = MakeDomino($"FinaleDomino_{d + 1}",
                    new Vector3(domStartX + d * domStep, floorY + 0.048f, 0f),
                    Vector3.zero, new Vector3(0.014f, 0.096f, 0.048f),
                    isEditable: false, isHero: d == 0);
                fd.mass = 0.10f;
                list.Add(fd);
            }

            int goalIdx = list.Count;
            list.Add(MakeGoalBell("GoalBell", new Vector3(domStartX + finaleDominoCount * domStep, floorY + 0.050f, 0f)));

            // Dilated Paradox Marble on unobstructed -Z lane (z = -0.115):
            // 1.0x max possible x = -0.22 + 0.30/1.4 = -0.006m (0.086m short of ParadoxRift at +0.080!)
            // 2.0x zips cleanly through ParadoxRift at +0.080 -> Paradox!
            list.Add(new BodySpec
            {
                name = "ParadoxSurgeMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.220f, floorY + marbleD * 0.5f + 0.001f, paradoxZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.55f,
                linearDamping = 1.4f,
                angularDamping = 0.05f,
                bounciness = 0.15f,
                dynamicFriction = 0.02f,
                staticFriction = 0.02f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = true,
                initialVelocity = new Vector3(0.30f, 0f, 0f)
            });

            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(0.080f, floorY + 0.028f, paradoxZ)));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.272f, floorY + 0.014f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.028f, 0.30f), BodyRole.StaticObstacle, friction: 0.5f, bounciness: 0.05f));

            list.Add(MakeStaticBox("TrackCurbNegZ", new Vector3(0f, floorY + 0.010f, -0.056f), Vector3.zero,
                new Vector3(0.50f, 0.020f, 0.012f), BodyRole.StaticObstacle, friction: 0.2f, bounciness: 0.05f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 1.4f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.052f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                usesTimeStretch = true,
                stretchWindowStart = 0.0f,
                stretchWindowEnd = 3.0f,
                usesFastForwardSolve = false,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0.14f, 0f, 0f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 0.25f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(-0.14f, 0f, 0f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 2.0f
                },
                canonicalPinTime = 0.65f
            };
        }

        // =========================================================================
        // Archetype 6: Fast-Forward Surge Stretch (2.0x -> Bell, 0.25x -> Paradox)
        // =========================================================================
        private static LevelSpec BuildFastForwardSurgeLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale,
            float heroVelX, float heroDamping, float finaleDominoX)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.038f;
            const float backZ = 0.088f;
            const float gateH = 0.115f;

            var list = new List<BodySpec>(12);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.35f));

            // Dilated HeroMarble on front lane (z = -0.045): 1.0x stops short (x < +0.023); 2.0x smashes FinaleDomino -> Bell!
            const float frontZ = -0.045f;
            list.Add(new BodySpec
            {
                name = "FastSurgeMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.220f, floorY + marbleD * 0.5f + 0.001f, frontZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.85f,
                linearDamping = heroDamping,
                angularDamping = 0.04f,
                bounciness = 0.22f,
                dynamicFriction = 0.02f,
                staticFriction = 0.02f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = true,
                initialVelocity = new Vector3(heroVelX, 0f, 0f)
            });

            BodySpec finDom = MakeDomino("SurgeFinaleDomino",
                new Vector3(finaleDominoX, floorY + 0.046f, frontZ),
                Vector3.zero, new Vector3(0.014f, 0.092f, 0.048f),
                isEditable: false, isHero: true);
            finDom.mass = 0.09f;
            list.Add(finDom);

            int goalIdx = list.Count;
            list.Add(MakeGoalBell("GoalBell", new Vector3(finaleDominoX + 0.068f, floorY + 0.050f, frontZ)));

            // Back lane (z = +0.098): Unstretched ParadoxMarble blocked by dilated FallingGate at 1.0x/2.0x;
            // slips under cleanly at 0.25x -> ParadoxRift!
            list.Add(new BodySpec
            {
                name = "BackParadoxMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.190f, floorY + marbleD * 0.5f + 0.001f, backZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.55f,
                linearDamping = 0.005f,
                angularDamping = 0.02f,
                bounciness = 0.20f,
                dynamicFriction = 0.02f,
                staticFriction = 0.02f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = false,
                initialVelocity = new Vector3(0.80f, 0f, 0f)
            });

            list.Add(new BodySpec
            {
                name = "BackDilatedGate",
                role = BodyRole.TimeStretchGate,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(0.000f, floorY + gateH * 0.5f + 0.001f, backZ + 0.092f),
                initialLocalEuler = new Vector3(-20f, 0f, 0f),
                size = new Vector3(0.056f, gateH, 0.020f),
                mass = 2.80f,
                linearDamping = 0.02f,
                angularDamping = 0.04f,
                bounciness = 0.08f,
                dynamicFriction = 0.55f,
                staticFriction = 0.60f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                affectedByTimeStretch = true,
                initialVelocity = new Vector3(0f, 0f, -0.10f),
                initialAngularVelocity = new Vector3(-4.4f, 0f, 0f)
            });

            int paradoxIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxRift", new Vector3(0.165f, floorY + 0.028f, backZ)));

            int editableIdx = list.Count;
            list.Add(new BodySpec
            {
                name = "TimeStretchHandle_Editable",
                role = BodyRole.EditableStretchHandle,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(0.000f, floorY + 0.220f, 0.000f),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(0.046f, 0.046f, 0.046f),
                mass = 5.0f,
                isKinematic = true,
                isHero = false,
                isEditable = true,
                editMode = EditMode.TimeStretchX,
                editMinOffset = new Vector3(-0.14f, 0f, 0f),
                editMaxOffset = new Vector3(0.14f, 0f, 0f)
            });

            list.Add(MakeStaticBox("LaneDivider", new Vector3(0f, floorY + 0.012f, 0.032f), Vector3.zero,
                new Vector3(0.50f, 0.024f, 0.012f), BodyRole.StaticObstacle, friction: 0.2f, bounciness: 0.05f));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.272f, floorY + 0.014f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.028f, 0.32f), BodyRole.StaticObstacle, friction: 0.5f, bounciness: 0.05f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 1.4f,
                bodies = list.ToArray(),
                editableBodyIndex = editableIdx,
                goalBodyIndex = goalIdx,
                paradoxNodeIndex = paradoxIdx,
                paradoxCaptureRadius = 0.055f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                usesTimeStretch = true,
                stretchWindowStart = 0.0f,
                stretchWindowEnd = 3.0f,
                usesFastForwardSolve = true,
                isRoomScaleWalk = roomScale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(-0.14f, 0f, 0f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 2.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = editableIdx,
                    positionOffset = new Vector3(0.14f, 0f, 0f),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 0.25f
                },
                canonicalPinTime = 0.65f
            };
        }

        // =========================================================================
        // Archetype 7: Causal Loop + Grandfather Paradox Horizon (L13-L18, L21, L24)
        // =========================================================================
        private static LevelSpec BuildCausalLoopLevel(
            int num, string id, string cn, string en,
            int chapter, ChapterVerb verb, bool roomScale, bool isPastSelfFinale,
            float primaryZ, float echoZ, float portalStartZ,
            float primaryVelX, float echoVelX, float emitTime,
            int dominoCount, float dominoH, float dominoSpacing)
        {
            const float floorY = SimConstants.NowStageFloorLocalY;
            const float marbleD = 0.036f;
            const float dominoW = 0.046f;
            const float dominoT = 0.014f;
            float dominoCenterY = floorY + dominoH * 0.5f + 0.0004f;

            var list = new List<BodySpec>(15);
            list.Add(MakeStaticBox("Floor", new Vector3(0f, floorY - 0.012f, 0f), Vector3.zero,
                new Vector3(0.57f, 0.024f, 0.39f), BodyRole.StaticFloor, friction: 0.45f));

            int srcMarbleIdx = list.Count;
            list.Add(new BodySpec
            {
                name = isPastSelfFinale ? "PresentSelfMarble" : "PrimaryMarble",
                role = BodyRole.Marble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.205f, floorY + marbleD * 0.5f + 0.001f, primaryZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.50f,
                linearDamping = 0.01f,
                angularDamping = 0.03f,
                bounciness = 0.2f,
                dynamicFriction = 0.03f,
                staticFriction = 0.03f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                initialVelocity = new Vector3(primaryVelX, 0f, 0f)
            });

            int goldPortalIdx = list.Count;
            BodySpec goldPortal = MakeStaticBox(
                isPastSelfFinale ? "TwinSwitchA_GoldPortal" : "GoldEntryPortal",
                new Vector3(-0.215f, floorY + 0.048f, echoZ),
                Vector3.zero, new Vector3(0.024f, 0.096f, 0.068f),
                BodyRole.PortalGoldEntry, friction: 0.1f);
            list.Add(goldPortal);

            int cyanPortalIdx = list.Count;
            float zDeltaToPrimary = primaryZ - portalStartZ;
            list.Add(new BodySpec
            {
                name = isPastSelfFinale ? "TwinSwitchB_CyanPortal_Editable" : "CyanExitPortal_Editable",
                role = BodyRole.PortalCyanEditable,
                shape = BodyShape.Box,
                initialLocalPos = new Vector3(0.185f, floorY + 0.048f, portalStartZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(0.028f, 0.096f, 0.070f),
                mass = 5.0f,
                isKinematic = true,
                isHero = true,
                isEditable = true,
                editMode = EditMode.TranslateXZ,
                editMinOffset = new Vector3(-0.23f, 0f, Mathf.Min(-0.04f, zDeltaToPrimary - 0.04f)),
                editMaxOffset = new Vector3(0.05f, 0f, Mathf.Max(0.04f, zDeltaToPrimary + 0.04f))
            });

            int echoMarbleIdx = list.Count;
            list.Add(new BodySpec
            {
                name = isPastSelfFinale ? "PastSelfEchoMarble" : "LoopEchoMarble",
                role = BodyRole.LoopEchoMarble,
                shape = BodyShape.Sphere,
                initialLocalPos = new Vector3(-0.180f, floorY + marbleD * 0.5f + 0.001f, echoZ),
                initialLocalEuler = Vector3.zero,
                size = new Vector3(marbleD, marbleD, marbleD),
                mass = 0.90f,
                linearDamping = 0.01f,
                angularDamping = 0.03f,
                bounciness = 0.25f,
                dynamicFriction = 0.03f,
                staticFriction = 0.03f,
                isKinematic = false,
                isHero = true,
                isEditable = false,
                initialVelocity = new Vector3(echoVelX, 0f, 0f)
            });

            // Visual Paradox Horizon marker on primary lane (at x = -0.015 -> captures too early -> Grandfather Paradox!)
            int paradoxMarkerIdx = list.Count;
            list.Add(MakeParadoxNode("ParadoxHorizonMarker", new Vector3(-0.015f, floorY + 0.090f, primaryZ)));

            float firstDomX = -0.112f;
            for (int d = 0; d < dominoCount; ++d)
            {
                BodySpec ld = MakeDomino($"LoopDomino_{d}",
                    new Vector3(firstDomX + d * dominoSpacing, dominoCenterY, echoZ),
                    Vector3.zero, new Vector3(dominoT, dominoH, dominoW),
                    isEditable: false, isHero: d == 0 || d == dominoCount - 1);
                ld.mass = 0.10f;
                list.Add(ld);
            }

            int goalIdx = list.Count;
            list.Add(MakeGoalBell(
                isPastSelfFinale ? "TwinLockGoalBell" : "GoalBell",
                new Vector3(firstDomX + dominoCount * dominoSpacing, floorY + 0.050f, echoZ)));

            list.Add(MakeStaticBox("RightCurb", new Vector3(0.270f, floorY + 0.016f, 0f), Vector3.zero,
                new Vector3(0.012f, 0.032f, 0.30f), BodyRole.StaticObstacle, friction: 0.6f, bounciness: 0.05f));

            return new LevelSpec
            {
                levelId = id,
                levelNumber = num,
                chapterIndex = chapter,
                chapterVerb = verb,
                titleCn = cn,
                titleEn = en,
                parEdits = 1,
                defaultScrubTime = 1.6f,
                bodies = list.ToArray(),
                editableBodyIndex = cyanPortalIdx,
                goalBodyIndex = goalIdx,
                // Note: paradoxMarkerIdx is a visual horizon marker elevated above the marble;
                // Grandfather Paradox is resolved cleanly by loopParadoxMaxCaptureTime (0.65s)!
                paradoxNodeIndex = -1,
                paradoxCaptureRadius = 0.025f,
                goalCondition = GoalConditionType.DisplacedOrTilted,
                goalDisplacementThreshold = 0.028f,
                goalTiltThresholdDeg = 32f,
                usesCausalLoop = true,
                loopSourceMarbleIndex = srcMarbleIdx,
                loopEchoMarbleIndex = echoMarbleIdx,
                loopCyanPortalIndex = cyanPortalIdx,
                loopGoldPortalIndex = goldPortalIdx,
                loopEmitTime = emitTime,
                loopEmitVelocity = new Vector3(echoVelX, 0f, 0f),
                loopCaptureRadius = 0.068f,
                loopParadoxMaxCaptureTime = 0.65f,
                isRoomScaleWalk = roomScale,
                isPastSelfFinale = isPastSelfFinale,
                canonicalEdit = new LevelEditState
                {
                    editableBodyIndex = cyanPortalIdx,
                    positionOffset = new Vector3(0f, 0f, zDeltaToPrimary),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                paradoxEdit = new LevelEditState
                {
                    editableBodyIndex = cyanPortalIdx,
                    positionOffset = new Vector3(-0.200f, 0f, zDeltaToPrimary),
                    eulerOffset = Vector3.zero,
                    timeStretchFactor = 1.0f
                },
                canonicalPinTime = 1.05f
            };
        }

        // =========================================================================
        // Primitive Body Builders
        // =========================================================================
        private static BodySpec MakeStaticBox(string name, Vector3 pos, Vector3 euler, Vector3 size,
            BodyRole role, float friction = 0.5f, float bounciness = 0.05f)
        {
            return new BodySpec
            {
                name = name,
                role = role,
                shape = BodyShape.Box,
                initialLocalPos = pos,
                initialLocalEuler = euler,
                size = size,
                mass = 10f,
                bounciness = bounciness,
                dynamicFriction = friction,
                staticFriction = friction,
                isKinematic = true,
                isHero = false,
                isEditable = false
            };
        }

        private static BodySpec MakeDomino(string name, Vector3 pos, Vector3 euler, Vector3 size,
            bool isEditable, bool isHero, Vector3 initVel = default, Vector3 initAngVel = default)
        {
            return new BodySpec
            {
                name = name,
                role = isEditable ? BodyRole.EditableDomino : BodyRole.Domino,
                shape = BodyShape.Box,
                initialLocalPos = pos,
                initialLocalEuler = euler,
                size = size,
                mass = 0.15f,
                linearDamping = 0.02f,
                angularDamping = 0.05f,
                bounciness = 0.18f,
                dynamicFriction = 0.42f,
                staticFriction = 0.48f,
                isKinematic = false,
                isHero = isHero,
                isEditable = isEditable,
                initialVelocity = initVel,
                initialAngularVelocity = initAngVel
            };
        }

        private static BodySpec MakeGoalBell(string name, Vector3 pos)
        {
            return new BodySpec
            {
                name = name,
                role = BodyRole.GoalBell,
                shape = BodyShape.Cylinder,
                initialLocalPos = pos,
                initialLocalEuler = Vector3.zero,
                size = new Vector3(0.038f, 0.098f, 0.038f),
                mass = 0.10f,
                linearDamping = 0.03f,
                angularDamping = 0.06f,
                bounciness = 0.25f,
                dynamicFriction = 0.35f,
                staticFriction = 0.40f,
                isKinematic = false,
                isHero = true,
                isEditable = false
            };
        }

        private static BodySpec MakeParadoxNode(string name, Vector3 pos)
        {
            return new BodySpec
            {
                name = name,
                role = BodyRole.ParadoxNode,
                shape = BodyShape.Box,
                initialLocalPos = pos,
                initialLocalEuler = new Vector3(45f, 45f, 0f),
                size = new Vector3(0.036f, 0.036f, 0.036f),
                mass = 5.0f,
                isKinematic = true,
                isHero = false,
                isEditable = false
            };
        }
    }
}
