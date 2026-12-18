using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace TimeJelly.Editor
{
    /// <summary>
    /// Procedural museum-grade texture atlases and 2-segment chamfered AO meshes for TimeJelly v3.0.0.
    /// Zero external assets, zero custom HLSL shaders — 100% compatible with URP Lit/Unlit + UnityGLTF / SpatialAdapter.
    /// </summary>
    public static class TimeJellyProceduralAssets
    {
        public const int CodexCubeVertexCount = 24;
        public const int CodexCols = 24;
        public const int CodexRows = 3;
        public const int CodexTotalSlots = CodexCols * CodexRows; // 72

        // =========================================================================
        // 1. Procedural Textures (Baked Prop AO, 4-Chapter Atlases, Past-Self Fresnel, Codex Swatch Atlas)
        // =========================================================================

        public static Texture2D BuildOrLoadPropBevelAOTexture(string texturesDir)
        {
            string path = $"{texturesDir}/PropBevelAO.png";
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; ++y)
            {
                float v = (y + 0.5f) / size; // 0 = underside crevice AO, 0.5 = mid face, 1 = top bevel highlight
                float verticalAO = Mathf.Lerp(0.56f, 1.00f, Mathf.SmoothStep(0.0f, 0.92f, v));
                float topRim = Mathf.SmoothStep(0.84f, 1.00f, v) * 0.08f;

                for (int x = 0; x < size; ++x)
                {
                    float u = (x + 0.5f) / size; // 0.5 = face center, 0/1 = chamfer bevel edge
                    float edge = Mathf.Abs(u - 0.5f) * 2f;
                    float bevelSheen = Mathf.SmoothStep(0.70f, 0.96f, edge) * 0.10f;
                    float crevice = (1f - Mathf.SmoothStep(0.0f, 0.14f, v)) * 0.14f;

                    float lum = Mathf.Clamp01(verticalAO + topRim + bevelSheen - crevice);
                    pixels[y * size + x] = new Color(lum, lum, Mathf.Clamp01(lum * 1.01f), 1f);
                }
            }

            return SavePngTexture(path, tex, pixels, alphaIsTransparency: false);
        }

        /// <summary>
        /// Single shared 1024x256 4-chapter gradient floor atlas (4 distinct 256x256 architectural floor themes):
        /// Band 0: Ch.1 Amber Dusk & Walnut Slate (#18141C + warm gold inlay)
        /// Band 1: Ch.2 Glacier Teal & Indigo Slate (#0D1924 + ice-cyan dilation chevrons)
        /// Band 2: Ch.3 Amethyst Twilight & Obsidian Violet (#171022 + violet-gold loop rings)
        /// Band 3: Ch.4 Aurora Midnight & Ceremonial Gold-Cyan Obsidian (#0B121B + aurora inlay)
        /// </summary>
        public static Texture2D BuildOrLoadChapterFloorAtlas(string texturesDir)
        {
            string path = $"{texturesDir}/ChapterGradientAtlas.png";
            const int width = 1024;
            const int height = 256;
            const int bandW = 256;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; ++y)
            {
                float v = (y + 0.5f) / height;
                float dv = (v - 0.5f) * 2f; // -1..+1

                for (int x = 0; x < width; ++x)
                {
                    int chapter = Mathf.Clamp(x / bandW, 0, 3);
                    float u = ((x % bandW) + 0.5f) / bandW;
                    float du = (u - 0.5f) * 2f; // -1..+1
                    float edgeBox = Mathf.Max(Mathf.Abs(du), Mathf.Abs(dv));
                    float rad = Mathf.Sqrt(du * du + dv * dv);

                    Color col = Color.black;

                    if (chapter == 0)
                    {
                        // Ch.1 Foundations: Warm Amber Dusk & Deep Walnut Slate
                        Color baseDark = Hex("#1A1318");
                        Color baseWarm = Hex("#2F1E18");
                        Color goldInlay = Hex("#F59E0B");
                        Color softBronze = Hex("#7C4A22");

                        col = Color.Lerp(baseWarm, baseDark, Mathf.Clamp01(rad * 0.78f));
                        // Subtle architectural brass grid
                        float gx = Mathf.Abs(Mathf.Repeat(u * 8f, 1f) - 0.5f);
                        float gy = Mathf.Abs(Mathf.Repeat(v * 6f, 1f) - 0.5f);
                        float grid = (gx > 0.46f || gy > 0.46f) ? 1f : 0f;
                        col = Color.Lerp(col, softBronze, grid * 0.26f);

                        // Warm concentric gold frame + diamond center medallion
                        float border = SmoothBand(edgeBox, 0.88f, 0.94f, 0.02f);
                        float innerBorder = SmoothBand(edgeBox, 0.76f, 0.79f, 0.015f);
                        float diamond = SmoothBand(Mathf.Abs(du) + Mathf.Abs(dv), 0.42f, 0.48f, 0.025f);
                        col = Color.Lerp(col, goldInlay, Mathf.Clamp01(border * 0.82f + innerBorder * 0.35f + diamond * 0.55f));
                    }
                    else if (chapter == 1)
                    {
                        // Ch.2 Time Stretch: Glacier Teal & Deep Indigo Slate
                        Color baseDeep = Hex("#0B1624");
                        Color baseIce = Hex("#123045");
                        Color cyanLine = Hex("#38BDF8");
                        Color frostWhite = Hex("#A5F3FC");

                        col = Color.Lerp(baseIce, baseDeep, Mathf.Clamp01(Mathf.Abs(dv) * 0.85f));
                        // Crisp diagonal speed-dilation chevrons
                        float chevron = Mathf.Repeat((u * 6f) - Mathf.Abs(dv) * 1.4f, 1f);
                        float stripe = SmoothBand(chevron, 0.42f, 0.54f, 0.04f) * (1f - Mathf.SmoothStep(0.75f, 0.96f, edgeBox));
                        col = Color.Lerp(col, cyanLine, stripe * 0.38f);

                        // Precision ruler ticks + frosted teal perimeter
                        float border = SmoothBand(edgeBox, 0.88f, 0.94f, 0.02f);
                        float centerTrack = SmoothBand(Mathf.Abs(dv), 0.0f, 0.055f, 0.02f);
                        col = Color.Lerp(col, cyanLine, border * 0.85f);
                        col = Color.Lerp(col, frostWhite, centerTrack * 0.28f);
                    }
                    else if (chapter == 2)
                    {
                        // Ch.3 Causal Loops: Amethyst Twilight & Obsidian Violet
                        Color baseObsidian = Hex("#150D22");
                        Color baseViolet = Hex("#2B1646");
                        Color orchidRing = Hex("#C084FC");
                        Color loopGold = Hex("#F5B727");

                        col = Color.Lerp(baseViolet, baseObsidian, Mathf.Clamp01(rad * 0.82f));
                        // Interlocking twin causal loop rings (left Past Gold ring + right Future Violet ring)
                        float rL = Mathf.Sqrt((du + 0.32f) * (du + 0.32f) + dv * dv);
                        float rR = Mathf.Sqrt((du - 0.32f) * (du - 0.32f) + dv * dv);
                        float ringL = SmoothBand(rL, 0.38f, 0.45f, 0.025f);
                        float ringR = SmoothBand(rR, 0.38f, 0.45f, 0.025f);
                        float outerRing = SmoothBand(rad, 0.72f, 0.76f, 0.02f);
                        float border = SmoothBand(edgeBox, 0.88f, 0.94f, 0.02f);

                        col = Color.Lerp(col, loopGold, Mathf.Clamp01(ringL * 0.72f));
                        col = Color.Lerp(col, orchidRing, Mathf.Clamp01(ringR * 0.78f + outerRing * 0.40f + border * 0.82f));
                    }
                    else
                    {
                        // Ch.4 Parallel & Finale: Aurora Midnight & Ceremonial Gold-Cyan Obsidian
                        Color baseMid = Hex("#09111B");
                        Color pastGold = Hex("#F5B727");
                        Color presentCyan = Hex("#0EA5E9");
                        Color auroraMint = Hex("#34D399");
                        Color whiteStar = Hex("#FFFDF4");

                        // Smooth Gold (left / Past) -> Midnight -> Cyan (right / Present) ceremonial gradient
                        float sideT = Mathf.Clamp01(u);
                        Color accent = Color.Lerp(pastGold, presentCyan, Mathf.SmoothStep(0.15f, 0.85f, sideT));
                        col = Color.Lerp(baseMid, accent * 0.42f, Mathf.Clamp01(1f - Mathf.Abs(dv) * 0.85f));

                        // Radiating aurora meridian + central diamond starburst + gold-to-cyan ceremonial border
                        float meridian = SmoothBand(Mathf.Abs(dv), 0.0f, 0.06f, 0.025f);
                        float diagA = SmoothBand(Mathf.Abs(du + dv * 0.65f), 0.0f, 0.035f, 0.015f);
                        float diagB = SmoothBand(Mathf.Abs(du - dv * 0.65f), 0.0f, 0.035f, 0.015f);
                        float centerStar = 1f - Mathf.SmoothStep(0.05f, 0.24f, rad);
                        float border = SmoothBand(edgeBox, 0.87f, 0.94f, 0.02f);

                        col = Color.Lerp(col, accent, Mathf.Clamp01(border * 0.92f + meridian * 0.55f));
                        col = Color.Lerp(col, auroraMint, Mathf.Clamp01((diagA + diagB) * 0.32f));
                        col = Color.Lerp(col, whiteStar, centerStar * 0.52f);
                    }

                    // Baked floor edge AO vignette so chamfered perimeter grounds crisply
                    float edgeAO = 1f - Mathf.SmoothStep(0.92f, 1.0f, edgeBox) * 0.35f;
                    col *= edgeAO;
                    col.a = 1f;
                    pixels[y * width + x] = col;
                }
            }

            return SavePngTexture(path, tex, pixels, alphaIsTransparency: false);
        }

        /// <summary>
        /// Single shared 1024x256 4-chapter atmospheric chamber backdrop atlas (deep dark cinema contrast + distinct chapter aura).
        /// </summary>
        public static Texture2D BuildOrLoadChapterBackdropAtlas(string texturesDir)
        {
            string path = $"{texturesDir}/ChapterBackdropAtlas.png";
            const int width = 1024;
            const int height = 256;
            const int bandW = 256;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; ++y)
            {
                float v = (y + 0.5f) / height;
                float dv = (v - 0.5f) * 2f;

                for (int x = 0; x < width; ++x)
                {
                    int chapter = Mathf.Clamp(x / bandW, 0, 3);
                    float u = ((x % bandW) + 0.5f) / bandW;
                    float du = (u - 0.5f) * 2f;
                    float edgeBox = Mathf.Max(Mathf.Abs(du), Mathf.Abs(dv));

                    Color col;
                    if (chapter == 0)
                    {
                        // Ch.1 Warm Amber Dusk
                        col = Color.Lerp(Hex("#140E13"), Hex("#3B2114"), Mathf.SmoothStep(0.10f, 0.95f, v));
                        float sunArc = Mathf.Exp(-Mathf.Pow(Mathf.Sqrt(du * du + (v - 0.78f) * (v - 0.78f) * 2.2f) * 2.2f, 2f));
                        col = Color.Lerp(col, Hex("#D97706"), sunArc * 0.38f);
                    }
                    else if (chapter == 1)
                    {
                        // Ch.2 Glacier Teal & Indigo
                        col = Color.Lerp(Hex("#09121E"), Hex("#103B52"), Mathf.SmoothStep(0.10f, 0.95f, v));
                        float wave = 0.5f + 0.5f * Mathf.Sin((u * 8f + v * 1.5f) * Mathf.PI);
                        float curtain = wave * Mathf.SmoothStep(0.35f, 0.95f, v);
                        col = Color.Lerp(col, Hex("#38BDF8"), curtain * 0.26f);
                    }
                    else if (chapter == 2)
                    {
                        // Ch.3 Amethyst Twilight
                        col = Color.Lerp(Hex("#10091B"), Hex("#38175A"), Mathf.SmoothStep(0.10f, 0.95f, v));
                        float rad = Mathf.Sqrt(du * du * 0.8f + (v - 0.55f) * (v - 0.55f) * 1.8f);
                        float halo = SmoothBand(rad, 0.42f, 0.52f, 0.08f);
                        col = Color.Lerp(col, Hex("#C084FC"), halo * 0.32f);
                    }
                    else
                    {
                        // Ch.4 Aurora Midnight (sweeping Gold -> Emerald -> Cyan diagonal aurora!)
                        col = Color.Lerp(Hex("#070D17"), Hex("#112238"), Mathf.SmoothStep(0.05f, 0.95f, v));
                        float ribbonDist = Mathf.Abs((v - 0.68f) - 0.14f * Mathf.Sin(u * Mathf.PI * 2.1f));
                        float ribbon = Mathf.Exp(-Mathf.Pow(ribbonDist * 6.5f, 2f));
                        Color auroraColor = u < 0.5f
                            ? Color.Lerp(Hex("#F5B727"), Hex("#34D399"), u * 2f)
                            : Color.Lerp(Hex("#34D399"), Hex("#38BDF8"), (u - 0.5f) * 2f);
                        col = Color.Lerp(col, auroraColor, ribbon * 0.55f);
                    }

                    // Crisp dark bezel vignette
                    float vig = 1f - Mathf.SmoothStep(0.84f, 1.0f, edgeBox) * 0.45f;
                    col *= vig;
                    col.a = 0.84f;
                    pixels[y * width + x] = col;
                }
            }

            return SavePngTexture(path, tex, pixels, alphaIsTransparency: true);
        }

        /// <summary>
        /// Ethereal luminous Fresnel hologram texture for the single-mesh sculpted Past-Self silhouette (ONE material!).
        /// u = silhouette rim factor (0 = front core, 1 = outer Fresnel edge / raised palm),
        /// v = vertical ethereal fade (0 = floating waist fade, 1 = luminous crown & palm glow).
        /// </summary>
        public static Texture2D BuildOrLoadPastSelfFresnelTexture(string texturesDir)
        {
            string path = $"{texturesDir}/PastSelfFresnel.png";
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            Color deepCyan = Hex("#0284C7");
            Color brightCyan = Hex("#38BDF8");
            Color rimIce = Hex("#E0F7FF");
            Color palmGold = Hex("#FDE047");

            for (int y = 0; y < size; ++y)
            {
                float v = (y + 0.5f) / size; // 0 = base fade, 0.80 = crown, 0.84..0.98 = raised golden-cyan palm band!
                float baseFade = Smooth01(0.02f, 0.24f, v);
                float isPalmBand = Smooth01(0.84f, 0.92f, v);

                for (int x = 0; x < size; ++x)
                {
                    float u = (x + 0.5f) / size; // 0 = core, 1 = silhouette rim
                    float rim = Smooth01(0.32f, 0.96f, u);
                    float scan = 0.05f * Mathf.Sin(v * Mathf.PI * 28f);

                    Color c = Color.Lerp(deepCyan, brightCyan, Smooth01(0.15f, 0.70f, u));
                    c = Color.Lerp(c, rimIce, Smooth01(0.68f, 0.98f, u) * 0.85f);
                    // Blend radiant golden-white palm aura cleanly into the sculpted raised-palm UV region!
                    c = Color.Lerp(c, Color.Lerp(palmGold, Color.white, rim * 0.55f), isPalmBand * 0.90f);

                    float alpha = Mathf.Clamp01((0.32f + rim * 0.44f + isPalmBand * 0.16f + scan) * baseFade);
                    c.a = alpha;
                    pixels[y * size + x] = c;
                }
            }

            return SavePngTexture(path, tex, pixels, alphaIsTransparency: true);
        }

        /// <summary>
        /// 256x128 4x2 beveled miniature jelly-cube palette atlas for the 72-Ending Real-Wall Codex Grid (1 draw call!).
        /// Swatches: 0=Locked Smoked Glass, 1=Ch1 Amber, 2=Ch2 Glacier, 3=Ch3 Amethyst,
        ///           4=Ch4 Aurora, 5=Gold Bell Mastered, 6=Paradox Orchid, 7=Miss Coral-Slate.
        /// </summary>
        public static Texture2D BuildOrLoadCodexPaletteAtlas(string texturesDir)
        {
            string path = $"{texturesDir}/CodexPaletteAtlas.png";
            const int width = 256;
            const int height = 128;
            const int cell = 64;

            Color[] swatchBase =
            {
                Hex("#232C3C"), // 0: Locked muted smoked glass
                Hex("#F59E0B"), // 1: Ch1 Amber
                Hex("#38BDF8"), // 2: Ch2 Glacier Cyan
                Hex("#C084FC"), // 3: Ch3 Amethyst Violet
                Hex("#34D399"), // 4: Ch4 Aurora Emerald
                Hex("#FDE047"), // 5: Gold Bell Mastered
                Hex("#E879F9"), // 6: Paradox Electric Orchid
                Hex("#FB7185"), // 7: Miss Coral-Slate
            };

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];

            for (int y = 0; y < height; ++y)
            {
                int row = y / cell; // 0 = bottom (rows 0..1), we map row 0 = indices 0..3, row 1 = indices 4..7
                float v = ((y % cell) + 0.5f) / cell;

                for (int x = 0; x < width; ++x)
                {
                    int col = x / cell;
                    float u = ((x % cell) + 0.5f) / cell;
                    int swatchIdx = Mathf.Clamp(row * 4 + col, 0, 7);

                    Color baseCol = swatchBase[swatchIdx];
                    float edge = Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(v - 0.5f)) * 2f;
                    float bevelRim = Mathf.SmoothStep(0.74f, 0.94f, edge);
                    float outerDark = Mathf.SmoothStep(0.92f, 1.0f, edge);
                    float glassStreak = Mathf.Exp(-Mathf.Pow((u + v - 1.18f) * 4.5f, 2f)) * 0.34f;
                    float vertGrad = Mathf.Lerp(0.76f, 1.10f, v);

                    Color c = baseCol * vertGrad;
                    if (swatchIdx == 0)
                    {
                        // Locked slot: subtle muted smoked-glass sheen with delicate cyan-grey rim
                        c = Color.Lerp(c, Hex("#475569"), bevelRim * 0.55f);
                    }
                    else
                    {
                        c = Color.Lerp(c, Color.white, Mathf.Clamp01(bevelRim * 0.35f + glassStreak));
                    }
                    c *= (1f - outerDark * 0.55f);
                    c.a = 1f;
                    pixels[y * width + x] = c;
                }
            }

            return SavePngTexture(path, tex, pixels, alphaIsTransparency: false);
        }

        public static void GetCodexSwatchUVRect(int swatchIndex, out Vector2 uvMin, out Vector2 uvMax)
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
        // 2. 2-Segment Chamfered Sculpted Meshes with Baked Vertex AO
        // =========================================================================

        /// <summary>
        /// True 2-segment chamfered/beveled unit box ([-0.5..+0.5]) with baked vertex AO + AO-mapped UV0.
        /// Eliminates harsh primitive cube edges on dominoes, wedges, ramps, gates, plinths, and pedestals!
        /// </summary>
        public static Mesh BuildOrLoadChamferedBoxMesh(string meshesDir)
        {
            string path = $"{meshesDir}/ChamferedPropBox.asset";
            // 7-stop symmetric 1D profile per axis: crisp machined 2-segment outer chamfer + subtle recessed inner architectural panel!
            float[] stops = { -0.500f, -0.468f, -0.420f, -0.365f, 0.365f, 0.420f, 0.468f, 0.500f };
            float bevel = 0.088f;
            float inner = 0.5f - bevel;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            Vector3[] faceNormals = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            Vector3[] faceTangents = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, Vector3.right, Vector3.right };
            Vector3[] faceBitangents = { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.back, Vector3.forward };

            int res = stops.Length - 1;
            for (int f = 0; f < 6; ++f)
            {
                int baseVert = verts.Count;
                Vector3 n = faceNormals[f];
                Vector3 t = faceTangents[f];
                Vector3 b = faceBitangents[f];

                for (int j = 0; j <= res; ++j)
                {
                    float sv = stops[j];
                    for (int i = 0; i <= res; ++i)
                    {
                        float su = stops[i];
                        Vector3 cubePt = n * 0.5f + t * su + b * sv;
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(cubePt.x, -inner, inner),
                            Mathf.Clamp(cubePt.y, -inner, inner),
                            Mathf.Clamp(cubePt.z, -inner, inner));

                        Vector3 diff = cubePt - clamped;
                        Vector3 normal = diff.sqrMagnitude > 1e-6f ? diff.normalized : n;
                        Vector3 pos = clamped + normal * bevel;

                        // Subtle architectural panel inset groove on flat inner zone (strictly keeps [-0.5..+0.5] exact symmetric AABB!)
                        float innerDist = Mathf.Max(Mathf.Abs(su), Mathf.Abs(sv));
                        bool isPanelCenter = innerDist <= 0.370f;
                        bool isPanelRim = !isPanelCenter && innerDist <= 0.425f;
                        if (isPanelCenter)
                        {
                            pos -= n * 0.0055f;
                        }
                        else if (isPanelRim && diff.sqrMagnitude <= 1e-6f)
                        {
                            Vector3 rimSlope = (t * Mathf.Sign(su) * (Mathf.Abs(su) >= Mathf.Abs(sv) ? 1f : 0f)
                                              + b * Mathf.Sign(sv) * (Mathf.Abs(sv) > Mathf.Abs(su) ? 1f : 0f));
                            normal = (n - rimSlope * 0.14f).normalized;
                        }

                        // Analytical studio baked AO: grounded underside + delicate panel seam crevice + bright upper bevel catchlight
                        float y01 = Mathf.Clamp01(pos.y + 0.5f);
                        float edgeFactor = Mathf.Clamp01(diff.magnitude / bevel);
                        float ao = Mathf.Lerp(0.52f, 1.00f, Mathf.SmoothStep(0f, 0.92f, y01));
                        if (isPanelRim) ao *= 0.94f;
                        ao = Mathf.Clamp01(ao + edgeFactor * 0.10f * Mathf.Clamp01(normal.y + 0.45f));

                        verts.Add(pos);
                        norms.Add(normal);
                        // Proper per-face planar [0..1]x[0..1] UVs so 512x512 PBR textures (Carrara marble, oiled walnut, slate terrazzo) map cleanly without stretching!
                        float uvU = Mathf.Clamp01(su + 0.5f);
                        float uvV = Mathf.Clamp01(sv + 0.5f);
                        uvs.Add(new Vector2(uvU, uvV));
                        colors.Add(new Color(ao, ao, ao, 1f));
                    }
                }

                int stride = res + 1;
                for (int j = 0; j < res; ++j)
                {
                    for (int i = 0; i < res; ++i)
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

            var mesh = new Mesh { name = "ChamferedPropBox" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// 28-sided lathe-turned unit cylinder with crisp collar bevels + baked underside AO.
        /// </summary>
        public static Mesh BuildOrLoadChamferedCylinderMesh(string meshesDir)
        {
            string path = $"{meshesDir}/ChamferedCylinder.asset";
            const int sides = 28;
            // Profile (y, radius): bottom cap -> turned foot bevel -> waist collar -> shaft -> top crown collar -> top cap
            Vector2[] profile =
            {
                new Vector2(-0.500f, 0.001f),
                new Vector2(-0.500f, 0.425f),
                new Vector2(-0.480f, 0.476f),
                new Vector2(-0.435f, 0.500f),
                new Vector2(-0.390f, 0.486f),
                new Vector2( 0.390f, 0.486f),
                new Vector2( 0.435f, 0.500f),
                new Vector2( 0.480f, 0.476f),
                new Vector2( 0.500f, 0.425f),
                new Vector2( 0.500f, 0.001f)
            };

            return BuildLatheMeshWithAO(path, "ChamferedCylinder", sides, profile, inwardNormal: false);
        }

        /// <summary>
        /// Smooth 32x20 ceramic/glass marble sphere with subtle studio baked AO for luminous marbles & orbs.
        /// </summary>
        public static Mesh BuildOrLoadChamferedSphereMesh(string meshesDir)
        {
            string path = $"{meshesDir}/ChamferedSphere.asset";
            const int lonSegs = 32;
            const int latSegs = 20;
            const float radius = 0.5f;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            for (int lat = 0; lat <= latSegs; ++lat)
            {
                float v = lat / (float)latSegs;
                float phi = (v - 0.5f) * Mathf.PI;
                float y = Mathf.Sin(phi);
                float r = Mathf.Cos(phi);
                float ao = Mathf.Lerp(0.68f, 1.00f, Mathf.SmoothStep(0f, 0.90f, v));

                for (int lon = 0; lon <= lonSegs; ++lon)
                {
                    float u = lon / (float)lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Cos(theta) * r, y, Mathf.Sin(theta) * r);
                    verts.Add(n * radius);
                    norms.Add(n);
                    uvs.Add(new Vector2(u, v));
                    colors.Add(new Color(ao, ao, ao, 1f));
                }
            }

            int stride = lonSegs + 1;
            for (int lat = 0; lat < latSegs; ++lat)
            {
                for (int lon = 0; lon < lonSegs; ++lon)
                {
                    int i00 = lat * stride + lon;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    tris.Add(i00); tris.Add(i01); tris.Add(i10);
                    tris.Add(i10); tris.Add(i01); tris.Add(i11);
                }
            }

            var mesh = new Mesh { name = "ChamferedSphere" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Loads the sculpted hero temple Bell Dome mesh (imported from GLB with origin-symmetric Z AABB),
        /// falling back to the procedural 24-sided flared lathe bell only if the sculpted asset is absent.
        /// </summary>
        public static Mesh BuildOrLoadSculptedBellDomeMesh(string meshesDir)
        {
            string path = $"{meshesDir}/BellDome.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null && existing.vertexCount >= 5000 && existing.triangles.Length >= 30000)
            {
                Bounds b = existing.bounds;
                if (Mathf.Abs(b.min.z + b.max.z) < 0.0005f)
                {
                    Debug.Log($"[TimeJellyProceduralAssets] Using sculpted hero BellDome mesh ({existing.vertexCount} verts, {existing.triangles.Length / 3} tris, bounds={b.min:F4}..{b.max:F4}).");
                    return existing;
                }
            }

            const int sides = 24;
            Vector2[] profile =
            {
                new Vector2(-0.46f, 0.41f), // inner sound-bow return (darker AO!)
                new Vector2(-0.50f, 0.50f), // bottom lip outer edge
                new Vector2(-0.47f, 0.54f), // thick flared sound-bow bead
                new Vector2(-0.38f, 0.48f), // lower flare curve
                new Vector2(-0.20f, 0.39f), // waist
                new Vector2(-0.15f, 0.42f), // decorative lower molding ridge
                new Vector2(-0.10f, 0.38f),
                new Vector2( 0.14f, 0.34f), // upper barrel
                new Vector2( 0.20f, 0.37f), // decorative shoulder molding ridge
                new Vector2( 0.26f, 0.33f),
                new Vector2( 0.40f, 0.27f), // domed shoulder
                new Vector2( 0.47f, 0.16f), // crown collar bevel
                new Vector2( 0.50f, 0.08f),
                new Vector2( 0.51f, 0.001f)
            };

            return BuildLatheMeshWithAO(path, "BellDome", sides, profile, inwardNormal: false);
        }

        /// <summary>
        /// CLI / Menu entry point to convert a glTF 2.0 binary (.glb) sculpted temple bell into Assets/TimeJelly/Generated/Meshes/BellDome.asset.
        /// Pass -bellGlb /abs/path/to/bell.glb on the Unity command line.
        /// </summary>
        public static void ImportSculptedTempleBellFromCli()
        {
            string glbPath = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; ++i)
            {
                if (string.Equals(args[i], "-bellGlb", StringComparison.OrdinalIgnoreCase))
                {
                    glbPath = args[i + 1];
                    break;
                }
            }
            if (string.IsNullOrEmpty(glbPath) || !File.Exists(glbPath))
                throw new FileNotFoundException($"[TimeJellyProceduralAssets] Missing -bellGlb source GLB file: '{glbPath}'");

            const string meshesDir = "Assets/TimeJelly/Generated/Meshes";
            Directory.CreateDirectory(meshesDir);
            Mesh imported = ImportSculptedBellFromGlb(glbPath, meshesDir);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[TimeJellyProceduralAssets] Imported sculpted BellDome cleanly: verts={imported.vertexCount}, tris={imported.triangles.Length / 3}, bounds={imported.bounds.min:F5}..{imported.bounds.max:F5}");
        }

        /// <summary>
        /// CLI entry point to convert a glTF 2.0 binary (.glb) sculpted empty bell stand frame into Assets/TimeJelly/Generated/Meshes/BellStandFrame.asset.
        /// Pass -bellStandGlb /abs/path/to/bell_stand.glb on the Unity command line.
        /// </summary>
        public static void ImportSculptedBellStandFromCli()
        {
            string glbPath = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; ++i)
            {
                if (string.Equals(args[i], "-bellStandGlb", StringComparison.OrdinalIgnoreCase))
                {
                    glbPath = args[i + 1];
                    break;
                }
            }
            if (string.IsNullOrEmpty(glbPath) || !File.Exists(glbPath))
                throw new FileNotFoundException($"[TimeJellyProceduralAssets] Missing -bellStandGlb source GLB file: '{glbPath}'");

            const string meshesDir = "Assets/TimeJelly/Generated/Meshes";
            Directory.CreateDirectory(meshesDir);
            Mesh imported = ImportSculptedBellStandFromGlb(glbPath, meshesDir);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[TimeJellyProceduralAssets] Imported sculpted BellStandFrame cleanly: verts={imported.vertexCount}, tris={imported.triangles.Length / 3}, bounds={imported.bounds.min:F5}..{imported.bounds.max:F5}");
        }

        public static Mesh ImportSculptedBellStandFromGlb(string glbPath, string meshesDir)
        {
            byte[] data = File.ReadAllBytes(glbPath);
            if (data.Length < 20 || Encoding.ASCII.GetString(data, 0, 4) != "glTF")
                throw new InvalidDataException($"Invalid GLB header in {glbPath}");

            string jsonText = null;
            byte[] binChunk = null;
            int offset = 12;
            while (offset + 8 <= data.Length)
            {
                int chunkLen = BitConverter.ToInt32(data, offset);
                string chunkType = Encoding.ASCII.GetString(data, offset + 4, 4);
                int chunkStart = offset + 8;
                if (chunkType == "JSON")
                    jsonText = Encoding.UTF8.GetString(data, chunkStart, chunkLen);
                else if (chunkType == "BIN\0")
                {
                    binChunk = new byte[chunkLen];
                    Buffer.BlockCopy(data, chunkStart, binChunk, 0, chunkLen);
                }
                offset = chunkStart + chunkLen;
            }
            if (string.IsNullOrEmpty(jsonText) || binChunk == null)
                throw new InvalidDataException($"Missing JSON or BIN chunk in {glbPath}");

            JObject root = JObject.Parse(jsonText);
            JToken prim = root["meshes"][0]["primitives"][0];
            JToken attrs = prim["attributes"];
            JArray accessors = (JArray)root["accessors"];
            JArray bufferViews = (JArray)root["bufferViews"];

            Vector3[] rawPos = ReadGlbVec3(accessors[attrs["POSITION"].Value<int>()], bufferViews, binChunk);
            Vector3[] rawNorm = ReadGlbVec3(accessors[attrs["NORMAL"].Value<int>()], bufferViews, binChunk);
            Vector2[] rawUv = ReadGlbVec2(accessors[attrs["TEXCOORD_0"].Value<int>()], bufferViews, binChunk);
            int[] rawIndices = ReadGlbIndices(accessors[prim["indices"].Value<int>()], bufferViews, binChunk);

            int vCount = rawPos.Length;
            var verts = new Vector3[vCount];
            var norms = new Vector3[vCount];
            var uvs = new Vector2[vCount];
            Vector3 minV = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxV = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            // Standard det=-1 RH->LH X-mirror preserving wide arch span along Z and pendulum swing clearance along X
            for (int i = 0; i < vCount; ++i)
            {
                Vector3 p = new Vector3(-rawPos[i].x, rawPos[i].y, rawPos[i].z);
                verts[i] = p;
                if (p.x < minV.x) minV.x = p.x;
                if (p.y < minV.y) minV.y = p.y;
                if (p.z < minV.z) minV.z = p.z;
                if (p.x > maxV.x) maxV.x = p.x;
                if (p.y > maxV.y) maxV.y = p.y;
                if (p.z > maxV.z) maxV.z = p.z;

                Vector3 n = new Vector3(-rawNorm[i].x, rawNorm[i].y, rawNorm[i].z);
                norms[i] = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;
                uvs[i] = new Vector2(rawUv[i].x, 1.0f - rawUv[i].y);
            }

            Vector3 center = (minV + maxV) * 0.5f;
            float invScale = 1.0f / Mathf.Max(1e-5f, maxV.y - minV.y);
            for (int i = 0; i < vCount; ++i)
                verts[i] = (verts[i] - center) * invScale;

            int iCount = rawIndices.Length;
            var tris = new int[iCount];
            int outwardCount = 0;
            int triCount = iCount / 3;
            for (int t = 0; t < triCount; ++t)
            {
                int a = rawIndices[t * 3 + 2];
                int b = rawIndices[t * 3 + 1];
                int c = rawIndices[t * 3 + 0];
                tris[t * 3 + 0] = a;
                tris[t * 3 + 1] = b;
                tris[t * 3 + 2] = c;
                if (Vector3.Dot(Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]), norms[a] + norms[b] + norms[c]) >= 0f)
                    outwardCount++;
            }
            float outwardRatio = triCount > 0 ? (float)outwardCount / triCount : 0f;
            if (outwardRatio < 0.90f)
                throw new Exception($"[TimeJellyProceduralAssets] Imported BellStandFrame winding check failed: outwardRatio={outwardRatio:P1}");

            var mesh = new Mesh
            {
                name = "BellStandFrame",
                indexFormat = vCount > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            Bounds bounds = mesh.bounds;
            if (Mathf.Abs(bounds.min.z + bounds.max.z) >= 1e-4f)
                throw new Exception($"[TimeJellyProceduralAssets] Imported BellStandFrame Z AABB not symmetric: [{bounds.min.z:F6}, {bounds.max.z:F6}]");

            Debug.Log($"[TimeJellyProceduralAssets] GLB->Unity BellStandFrame verified: verts={vCount}, tris={triCount}, outward={outwardRatio:P2}, bounds={bounds.min:F5}..{bounds.max:F5}");
            return SaveOrReplaceMeshAsset($"{meshesDir}/BellStandFrame.asset", mesh);
        }

        /// <summary>
        /// Parses a single-mesh glTF 2.0 .glb into a Unity left-handed Mesh asset with:
        /// - +90 deg Y rotation (lotus crown arch facing player -Z & aligned with Z crossbar/pendulum swing) + RH->LH Z-inversion
        /// - Flipped triangle winding (matching UnityGLTF FlipFaces inverse) & verified outward normals
        /// - Flipped UV0 V-coordinate (v_unity = 1 - v_gltf, exact inverse of UnityGLTF FlipY)
        /// - Strictly origin-symmetric X/Y/Z AABB normalized to height 1.0 (abs(min.z + max.z) < 1e-5)
        /// - Fresh MikkTSpace tangents and no COLOR_0 tinting so bronze-gold PBR albedo renders faithfully.
        /// </summary>
        public static Mesh ImportSculptedBellFromGlb(string glbPath, string meshesDir)
        {
            byte[] data = File.ReadAllBytes(glbPath);
            if (data.Length < 20 || Encoding.ASCII.GetString(data, 0, 4) != "glTF")
                throw new InvalidDataException($"Invalid GLB header in {glbPath}");

            string jsonText = null;
            byte[] binChunk = null;
            int offset = 12;
            while (offset + 8 <= data.Length)
            {
                int chunkLen = BitConverter.ToInt32(data, offset);
                string chunkType = Encoding.ASCII.GetString(data, offset + 4, 4);
                int chunkStart = offset + 8;
                if (chunkType == "JSON")
                    jsonText = Encoding.UTF8.GetString(data, chunkStart, chunkLen);
                else if (chunkType == "BIN\0")
                {
                    binChunk = new byte[chunkLen];
                    Buffer.BlockCopy(data, chunkStart, binChunk, 0, chunkLen);
                }
                offset = chunkStart + chunkLen;
            }

            if (string.IsNullOrEmpty(jsonText) || binChunk == null)
                throw new InvalidDataException($"Missing JSON or BIN chunk in {glbPath}");

            JObject root = JObject.Parse(jsonText);
            JToken prim = root["meshes"][0]["primitives"][0];
            JToken attrs = prim["attributes"];
            JArray accessors = (JArray)root["accessors"];
            JArray bufferViews = (JArray)root["bufferViews"];

            int posAccIdx = attrs["POSITION"].Value<int>();
            int normAccIdx = attrs["NORMAL"].Value<int>();
            int uvAccIdx = attrs["TEXCOORD_0"].Value<int>();
            int idxAccIdx = prim["indices"].Value<int>();

            Vector3[] rawPos = ReadGlbVec3(accessors[posAccIdx], bufferViews, binChunk);
            Vector3[] rawNorm = ReadGlbVec3(accessors[normAccIdx], bufferViews, binChunk);
            Vector2[] rawUv = ReadGlbVec2(accessors[uvAccIdx], bufferViews, binChunk);
            int[] rawIndices = ReadGlbIndices(accessors[idxAccIdx], bufferViews, binChunk);

            int vCount = rawPos.Length;
            var verts = new Vector3[vCount];
            var norms = new Vector3[vCount];
            var uvs = new Vector2[vCount];

            // Coordinate transform T(x, y, z) = (z, y, x) = InvertZ(RotY_RH(+90 deg)(x, y, z)) (det = -1)
            Vector3 minV = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxV = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < vCount; ++i)
            {
                Vector3 p = new Vector3(rawPos[i].z, rawPos[i].y, rawPos[i].x);
                verts[i] = p;
                if (p.x < minV.x) minV.x = p.x;
                if (p.y < minV.y) minV.y = p.y;
                if (p.z < minV.z) minV.z = p.z;
                if (p.x > maxV.x) maxV.x = p.x;
                if (p.y > maxV.y) maxV.y = p.y;
                if (p.z > maxV.z) maxV.z = p.z;

                Vector3 n = new Vector3(rawNorm[i].z, rawNorm[i].y, rawNorm[i].x);
                norms[i] = n.sqrMagnitude > 1e-10f ? n.normalized : Vector3.up;

                // Exact inverse of UnityGLTF FlipY so UV0 aligns 100% upright in both Unity Editor and exported GLB
                uvs[i] = new Vector2(rawUv[i].x, 1.0f - rawUv[i].y);
            }

            // Center strictly on AABB midpoint (guarantees min.z == -max.z) and normalize height to exact 1.0
            Vector3 center = (minV + maxV) * 0.5f;
            float height = Mathf.Max(1e-5f, maxV.y - minV.y);
            float invScale = 1.0f / height;
            for (int i = 0; i < vCount; ++i)
            {
                verts[i] = (verts[i] - center) * invScale;
            }

            // Reverse triangle winding for det=-1 RH->LH reflection (exact inverse of UnityGLTF FlipFaces)
            int iCount = rawIndices.Length;
            var tris = new int[iCount];
            int outwardCount = 0;
            int triCount = iCount / 3;
            for (int t = 0; t < triCount; ++t)
            {
                int a = rawIndices[t * 3 + 2];
                int b = rawIndices[t * 3 + 1];
                int c = rawIndices[t * 3 + 0];
                tris[t * 3 + 0] = a;
                tris[t * 3 + 1] = b;
                tris[t * 3 + 2] = c;

                Vector3 fn = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                Vector3 vn = norms[a] + norms[b] + norms[c];
                if (Vector3.Dot(fn, vn) >= 0f)
                    outwardCount++;
            }

            float outwardRatio = triCount > 0 ? (float)outwardCount / triCount : 0f;
            if (outwardRatio < 0.90f)
                throw new Exception($"[TimeJellyProceduralAssets] Imported BellDome winding check failed: outwardRatio={outwardRatio:P1}");

            var mesh = new Mesh
            {
                name = "BellDome",
                indexFormat = vCount > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            Bounds bounds = mesh.bounds;
            if (Mathf.Abs(bounds.min.z + bounds.max.z) >= 1e-4f)
                throw new Exception($"[TimeJellyProceduralAssets] Imported BellDome Z AABB not symmetric: [{bounds.min.z:F6}, {bounds.max.z:F6}]");

            Debug.Log($"[TimeJellyProceduralAssets] GLB->Unity BellDome verified: verts={vCount}, tris={triCount}, outward={outwardRatio:P2}, Z=[{bounds.min.z:F6}, {bounds.max.z:F6}]");
            return SaveOrReplaceMeshAsset($"{meshesDir}/BellDome.asset", mesh);
        }

        private static Vector3[] ReadGlbVec3(JToken acc, JArray bufferViews, byte[] bin)
        {
            JToken bv = bufferViews[acc["bufferView"].Value<int>()];
            int start = (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            int stride = bv["byteStride"]?.Value<int>() ?? 12;
            int count = acc["count"].Value<int>();
            var arr = new Vector3[count];
            for (int i = 0; i < count; ++i)
            {
                int o = start + i * stride;
                arr[i] = new Vector3(
                    BitConverter.ToSingle(bin, o),
                    BitConverter.ToSingle(bin, o + 4),
                    BitConverter.ToSingle(bin, o + 8));
            }
            return arr;
        }

        private static Vector2[] ReadGlbVec2(JToken acc, JArray bufferViews, byte[] bin)
        {
            JToken bv = bufferViews[acc["bufferView"].Value<int>()];
            int start = (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            int stride = bv["byteStride"]?.Value<int>() ?? 8;
            int count = acc["count"].Value<int>();
            var arr = new Vector2[count];
            for (int i = 0; i < count; ++i)
            {
                int o = start + i * stride;
                arr[i] = new Vector2(
                    BitConverter.ToSingle(bin, o),
                    BitConverter.ToSingle(bin, o + 4));
            }
            return arr;
        }

        private static int[] ReadGlbIndices(JToken acc, JArray bufferViews, byte[] bin)
        {
            JToken bv = bufferViews[acc["bufferView"].Value<int>()];
            int start = (bv["byteOffset"]?.Value<int>() ?? 0) + (acc["byteOffset"]?.Value<int>() ?? 0);
            int compType = acc["componentType"].Value<int>();
            int count = acc["count"].Value<int>();
            var arr = new int[count];
            if (compType == 5123) // UNSIGNED_SHORT
            {
                for (int i = 0; i < count; ++i)
                    arr[i] = BitConverter.ToUInt16(bin, start + i * 2);
            }
            else if (compType == 5125) // UNSIGNED_INT
            {
                for (int i = 0; i < count; ++i)
                    arr[i] = (int)BitConverter.ToUInt32(bin, start + i * 4);
            }
            else
            {
                throw new NotSupportedException($"Unsupported GLB index componentType={compType}");
            }
            return arr;
        }

        /// <summary>
        /// Builds 4 chamfered chapter floor meshes sharing ONE ChapterAtlas material via per-chapter UV offset [c*0.25 .. (c+1)*0.25].
        /// </summary>
        public static Mesh[] BuildOrLoadChapterFloorMeshes(string meshesDir)
        {
            var floors = new Mesh[4];
            for (int c = 0; c < 4; ++c)
            {
                string path = $"{meshesDir}/ChapterFloor_{c}.asset";
                floors[c] = BuildChapterSlabMesh(path, $"ChapterFloor_{c}", c);
            }
            return floors;
        }

        private static Mesh BuildChapterSlabMesh(string path, string meshName, int chapterIndex)
        {
            // 2-segment chamfered rectangular stage floor slab with isotropic tiled PBR UVs (2.0 x 1.4 matching 0.594m x 0.414m slab aspect!)
            float[] stops = { -0.500f, -0.475f, -0.440f, 0.440f, 0.475f, 0.500f };
            float bevel = 0.06f;
            float inner = 0.5f - bevel;

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            Vector3[] faceNormals = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
            Vector3[] faceTangents = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, Vector3.right, Vector3.right };
            Vector3[] faceBitangents = { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.forward, Vector3.back };

            int res = stops.Length - 1;
            for (int f = 0; f < 6; ++f)
            {
                int baseVert = verts.Count;
                Vector3 n = faceNormals[f];
                Vector3 t = faceTangents[f];
                Vector3 b = faceBitangents[f];

                for (int j = 0; j <= res; ++j)
                {
                    float sv = stops[j];
                    for (int i = 0; i <= res; ++i)
                    {
                        float su = stops[i];
                        Vector3 cubePt = n * 0.5f + t * su + b * sv;
                        Vector3 clamped = new Vector3(
                            Mathf.Clamp(cubePt.x, -inner, inner),
                            Mathf.Clamp(cubePt.y, -inner, inner),
                            Mathf.Clamp(cubePt.z, -inner, inner));
                        Vector3 diff = cubePt - clamped;
                        Vector3 normal = diff.sqrMagnitude > 1e-6f ? diff.normalized : n;
                        Vector3 pos = clamped + normal * bevel;

                        // Seamless world-proportioned UVs so terrazzo, oiled walnut, and Carrara marble tile crisply 1:1!
                        float uvU;
                        float uvV;
                        if (f == 4 || f == 5)
                        {
                            // Top/Bottom faces: 0.594m x 0.414m -> 1.80 x 1.26 tiles (exact 1:1 isotropic texel density!)
                            uvU = (pos.x + 0.5f) * 1.80f;
                            uvV = (pos.z + 0.5f) * 1.26f;
                        }
                        else if (f == 0 || f == 1)
                        {
                            // Front/Back edge faces
                            uvU = (su + 0.5f) * 1.80f;
                            uvV = (sv + 0.5f) * 0.14f;
                        }
                        else
                        {
                            // Left/Right edge faces
                            uvU = (su + 0.5f) * 1.26f;
                            uvV = (sv + 0.5f) * 0.14f;
                        }

                        float ao = Mathf.Lerp(0.62f, 1.00f, Mathf.Clamp01(pos.y + 0.5f));
                        verts.Add(pos);
                        norms.Add(normal);
                        uvs.Add(new Vector2(uvU, uvV));
                        colors.Add(new Color(ao, ao, ao, 1f));
                    }
                }

                int stride = res + 1;
                for (int j = 0; j < res; ++j)
                {
                    for (int i = 0; i < res; ++i)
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

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Builds 4 chamber backdrop quads sharing ONE ChapterBackdropAtlas material via per-chapter UV offset!
        /// </summary>
        public static Mesh[] BuildOrLoadChapterBackdropMeshes(string meshesDir)
        {
            var quads = new Mesh[4];
            for (int c = 0; c < 4; ++c)
            {
                string path = $"{meshesDir}/ChapterBackdrop_{c}.asset";
                float uMin = c * 0.25f + 0.005f;
                float uMax = (c + 1) * 0.25f - 0.005f;

                var mesh = new Mesh { name = $"ChapterBackdrop_{c}" };
                mesh.SetVertices(new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3( 0.5f, -0.5f, 0f),
                    new Vector3(-0.5f,  0.5f, 0f),
                    new Vector3( 0.5f,  0.5f, 0f)
                });
                mesh.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
                mesh.SetUVs(0, new[]
                {
                    new Vector2(uMin, 0.01f),
                    new Vector2(uMax, 0.01f),
                    new Vector2(uMin, 0.99f),
                    new Vector2(uMax, 0.99f)
                });
                mesh.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
                mesh.RecalculateBounds();
                quads[c] = SaveOrReplaceMeshAsset(path, mesh);
            }
            return quads;
        }

        // =========================================================================
        // 3. Single-Mesh Sculpted Translucent "Past-Self" Silhouette (ONE Mesh, ONE Material!)
        // =========================================================================

        /// <summary>
        /// Builds a single gracefully lofted human-bust + raised open high-five palm silhouette mesh.
        /// Local bounds: width ~0.25m (x in [-0.125, +0.125]), height ~0.52m (y in [-0.26, +0.26]), depth ~0.18m.
        /// UV0 maps (rim highlight, vertical ethereal gradient + golden-cyan raised palm glow) into PastSelfFresnel.png!
        /// </summary>
        private static Mesh LoadLme1BinaryMesh(string filePath, string meshName)
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            using (var ms = new MemoryStream(bytes))
            using (var br = new BinaryReader(ms))
            {
                if (bytes.Length < 16) return null;
                byte[] magic = br.ReadBytes(4);
                if (magic[0] != (byte)'L' || magic[1] != (byte)'M' || magic[2] != (byte)'E' || magic[3] != (byte)'1')
                    return null;
                int vCount = (int)br.ReadUInt32();
                int iCount = (int)br.ReadUInt32();
                uint _flags = br.ReadUInt32();
                if (vCount <= 0 || iCount <= 0) return null;

                var verts = new Vector3[vCount];
                for (int i = 0; i < vCount; ++i)
                    verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                var norms = new Vector3[vCount];
                for (int i = 0; i < vCount; ++i)
                    norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                var uvs = new Vector2[vCount];
                for (int i = 0; i < vCount; ++i)
                    uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                var tris = new int[iCount];
                for (int i = 0; i < iCount; ++i)
                    tris[i] = (int)br.ReadUInt32();
                var colors = new Color[vCount];
                for (int i = 0; i < vCount; ++i)
                    colors[i] = Color.white;

                var mesh = new Mesh { name = meshName };
                if (vCount > 65535)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetColors(colors);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        public static Mesh BuildOrLoadPastSelfSilhouetteMesh(string meshesDir)
        {
            string path = $"{meshesDir}/PastSelfSilhouette.asset";
            string lmeshPath = $"{meshesDir}/PastSelfSilhouette.lmesh";
            if (File.Exists(lmeshPath))
            {
                Mesh sculpted = LoadLme1BinaryMesh(lmeshPath, "PastSelfSilhouette");
                if (sculpted != null)
                {
                    Bounds sb = sculpted.bounds;
                    if (Mathf.Abs(sb.min.z + sb.max.z) < 0.002f && sculpted.vertexCount > 1000)
                    {
                        Debug.Log($"[TimeJellyProceduralAssets] Loaded sculpted PastSelfSilhouette.lmesh: verts={sculpted.vertexCount}, tris={sculpted.triangles.Length / 3}, min={sb.min:F4}, max={sb.max:F4}");
                        return SaveOrReplaceMeshAsset(path, sculpted);
                    }
                    UnityEngine.Object.DestroyImmediate(sculpted);
                }
            }

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            // Part A: Sculpted ethereal human head -> neck -> broad shoulders -> gently tapering floating bust
            // Profile: (y, rx, rz, zOffset)
            Vector4[] bustProfile =
            {
                new Vector4(-0.255f, 0.008f, 0.008f, 0.000f), // ethereal floating base point
                new Vector4(-0.230f, 0.045f, 0.032f, 0.000f),
                new Vector4(-0.180f, 0.072f, 0.048f, 0.002f), // tapered waist
                new Vector4(-0.115f, 0.088f, 0.056f, 0.004f), // mid torso
                new Vector4(-0.045f, 0.104f, 0.062f, 0.005f), // chest
                new Vector4( 0.015f, 0.118f, 0.058f, 0.002f), // graceful broad shoulders
                new Vector4( 0.052f, 0.095f, 0.050f, 0.000f), // trapezius slope
                new Vector4( 0.078f, 0.040f, 0.038f, 0.004f), // slender neck base
                new Vector4( 0.110f, 0.036f, 0.036f, 0.006f), // upper neck
                new Vector4( 0.132f, 0.052f, 0.058f, 0.010f), // jawline / chin
                new Vector4( 0.168f, 0.064f, 0.074f, 0.012f), // cheekbones / face
                new Vector4( 0.208f, 0.066f, 0.076f, 0.006f), // brow / cranium
                new Vector4( 0.242f, 0.048f, 0.056f, 0.000f), // upper crown
                new Vector4( 0.258f, 0.006f, 0.006f, -0.002f) // crown apex
            };
            AppendLoftedTube(verts, norms, uvs, colors, tris, bustProfile, sides: 24, vMin: 0.0f, vMax: 0.80f);

            // Part B: Smoothly swept Right High-Five Arm rising gracefully forward-right toward Switch A!
            // Spine points in local space (extending gently forward +Z and right +X within half-width <= 0.125m!)
            Vector3[] rArmCenters =
            {
                new Vector3( 0.082f,  0.012f,  0.002f), // tucked inside right shoulder
                new Vector3( 0.104f, -0.025f,  0.024f), // upper arm
                new Vector3( 0.112f, -0.040f,  0.058f), // curved elbow
                new Vector3( 0.106f, -0.005f,  0.088f), // rising forearm
                new Vector3( 0.098f,  0.035f,  0.108f), // wrist
                new Vector3( 0.094f,  0.072f,  0.118f), // open high-five palm center
                new Vector3( 0.092f,  0.108f,  0.122f), // finger tips arch
                new Vector3( 0.092f,  0.116f,  0.122f)  // closed smooth tip
            };
            Vector2[] rArmRadii =
            {
                new Vector2(0.032f, 0.030f),
                new Vector2(0.028f, 0.026f),
                new Vector2(0.024f, 0.024f),
                new Vector2(0.022f, 0.022f),
                new Vector2(0.019f, 0.016f),
                new Vector2(0.036f, 0.016f), // flared sculpted open high-five palm!
                new Vector2(0.030f, 0.012f), // smooth fingers contour
                new Vector2(0.004f, 0.004f)
            };
            AppendSweptLimb(verts, norms, uvs, colors, tris, rArmCenters, rArmRadii, sides: 14, isPalmGlowing: true);

            // Part C: Subtle sculpted Left Arm curved gracefully at the left side (compact, zero wall/UI clash!)
            Vector3[] lArmCenters =
            {
                new Vector3(-0.084f,  0.012f,  0.002f),
                new Vector3(-0.108f, -0.040f,  0.010f),
                new Vector3(-0.106f, -0.100f,  0.024f),
                new Vector3(-0.086f, -0.145f,  0.036f),
                new Vector3(-0.074f, -0.162f,  0.038f)
            };
            Vector2[] lArmRadii =
            {
                new Vector2(0.030f, 0.028f),
                new Vector2(0.025f, 0.024f),
                new Vector2(0.021f, 0.020f),
                new Vector2(0.017f, 0.015f),
                new Vector2(0.004f, 0.004f)
            };
            AppendSweptLimb(verts, norms, uvs, colors, tris, lArmCenters, lArmRadii, sides: 12, isPalmGlowing: false);

            // Enforce strict origin-symmetric Z AABB (Asymmetric Z AABB = 0 for PICO SpatialAdapter right-handed Z-flip!)
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            for (int vIdx = 0; vIdx < verts.Count; ++vIdx)
            {
                float vz = verts[vIdx].z;
                if (vz < minZ) minZ = vz;
                if (vz > maxZ) maxZ = vz;
            }
            float midZ = (minZ + maxZ) * 0.5f;
            for (int vIdx = 0; vIdx < verts.Count; ++vIdx)
            {
                Vector3 p = verts[vIdx];
                verts[vIdx] = new Vector3(p.x, p.y, p.z - midZ);
            }

            var mesh = new Mesh { name = "PastSelfSilhouette" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static void AppendLoftedTube(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> colors, List<int> tris,
            Vector4[] profile, int sides, float vMin, float vMax)
        {
            int startVert = verts.Count;
            int rings = profile.Length;

            for (int r = 0; r < rings; ++r)
            {
                float y = profile[r].x;
                float rx = profile[r].y;
                float rz = profile[r].z;
                float zOff = profile[r].w;
                float v = Mathf.Lerp(vMin, vMax, r / (float)(rings - 1));
                float ao = Mathf.Lerp(0.75f, 1.0f, r / (float)(rings - 1));

                for (int s = 0; s <= sides; ++s)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    Vector3 pos = new Vector3(ca * rx, y, sa * rz + zOff);
                    Vector3 n = new Vector3(ca / Mathf.Max(0.005f, rx), 0f, sa / Mathf.Max(0.005f, rz)).normalized;
                    // Fresnel-style rim coordinate U: 0 at front/back center, 1 at side contour silhouette!
                    float rimU = Mathf.Clamp01(Mathf.Abs(ca) * 0.92f + 0.06f);

                    verts.Add(pos);
                    norms.Add(n);
                    uvs.Add(new Vector2(rimU, v));
                    colors.Add(new Color(ao, ao, ao, 1f));
                }
            }

            int stride = sides + 1;
            for (int r = 0; r < rings - 1; ++r)
            {
                for (int s = 0; s < sides; ++s)
                {
                    int i00 = startVert + r * stride + s;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    tris.Add(i00); tris.Add(i01); tris.Add(i10);
                    tris.Add(i10); tris.Add(i01); tris.Add(i11);
                }
            }
        }

        private static void AppendSweptLimb(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> colors, List<int> tris,
            Vector3[] centers, Vector2[] radii, int sides, bool isPalmGlowing)
        {
            int startVert = verts.Count;
            int rings = centers.Length;

            for (int r = 0; r < rings; ++r)
            {
                Vector3 c = centers[r];
                Vector3 tangent = r == 0
                    ? (centers[1] - centers[0]).normalized
                    : (r == rings - 1 ? (centers[r] - centers[r - 1]).normalized : (centers[r + 1] - centers[r - 1]).normalized);
                Vector3 side = Vector3.Cross(tangent, Vector3.forward);
                if (side.sqrMagnitude < 0.001f) side = Vector3.right;
                side.Normalize();
                Vector3 up = Vector3.Cross(side, tangent).normalized;

                float tFrac = r / (float)(rings - 1);
                // Raised right palm maps into the glowing golden-white upper band (v in [0.85..0.98]) of PastSelfFresnel.png!
                float v = isPalmGlowing
                    ? Mathf.Lerp(0.48f, 0.98f, Mathf.Pow(tFrac, 1.35f))
                    : Mathf.Lerp(0.55f, 0.25f, tFrac);

                float rx = radii[r].x;
                float ry = radii[r].y;

                for (int s = 0; s <= sides; ++s)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    Vector3 offset = side * (ca * rx) + up * (sa * ry);
                    Vector3 n = (side * ca + up * sa).normalized;
                    float rimU = Mathf.Clamp01(Mathf.Abs(ca) * 0.85f + (isPalmGlowing && tFrac > 0.65f ? 0.25f : 0.08f));

                    verts.Add(c + offset);
                    norms.Add(n);
                    uvs.Add(new Vector2(rimU, v));
                    colors.Add(Color.white);
                }
            }

            int stride = sides + 1;
            for (int r = 0; r < rings - 1; ++r)
            {
                for (int s = 0; s < sides; ++s)
                {
                    int i00 = startVert + r * stride + s;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    tris.Add(i00); tris.Add(i01); tris.Add(i10);
                    tris.Add(i10); tris.Add(i01); tris.Add(i11);
                }
            }
        }

        // =========================================================================
        // 4. Real-Wall 72-Ending Holographic Codex Grid (EXACTLY 2 Draw Calls!)
        // =========================================================================

        /// <summary>
        /// Draw Call #1: Combined obsidian wall plaque + beveled frame + 3 chapter divider ribs (1 MeshRenderer!).
        /// </summary>
        public static Mesh BuildOrLoadCodexWallFrameMesh(string meshesDir)
        {
            string path = $"{meshesDir}/CodexWallFrame.asset";
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            // Origin-symmetric Z AABB (shifted by -0.002m in mesh; CodexWallFrame GameObject placed at localZ = +0.002m!)
            // Backing slab (0.78m x 0.165m x 0.012m -> z in [0.000, +0.012])
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0f, 0.006f), new Vector3(0.780f, 0.165f, 0.012f));
            // Top & Bottom sculpted molding bars (z in [-0.011, +0.011])
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f,  0.085f, 0.000f), new Vector3(0.792f, 0.012f, 0.022f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, -0.085f, 0.000f), new Vector3(0.792f, 0.012f, 0.022f));
            // Left & Right side trim pillars (z in [-0.011, +0.011])
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(-0.392f, 0f, 0.000f), new Vector3(0.012f, 0.180f, 0.022f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3( 0.392f, 0f, 0.000f), new Vector3(0.012f, 0.180f, 0.022f));
            // 3 vertical chapter dividers separating Ch.1 | Ch.2 | Ch.3 | Ch.4 cleanly (z in [-0.012, +0.004]) -> total Z strictly [-0.012, +0.012]!
            float[] divX = { -0.186f, 0.0f, 0.186f };
            for (int d = 0; d < divX.Length; ++d)
                AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(divX[d], 0f, -0.004f), new Vector3(0.005f, 0.148f, 0.016f));

            var mesh = new Mesh { name = "CodexWallFrame" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Draw Call #2: Single combined mesh of all 24x3 = 72 miniature jelly cubes (24 verts/cube = 1728 verts!).
        /// Initialized to swatch 0 (muted smoked glass); runtime updates UV0 in-place with 0 B GC + SpatialAdapter SyncMesh!
        /// </summary>
        public static Mesh BuildOrLoadCodexWallGrid72Mesh(string meshesDir)
        {
            string path = $"{meshesDir}/CodexWallGrid72.asset";
            var verts = new List<Vector3>(CodexTotalSlots * CodexCubeVertexCount);
            var norms = new List<Vector3>(CodexTotalSlots * CodexCubeVertexCount);
            var uvs = new List<Vector2>(CodexTotalSlots * CodexCubeVertexCount);
            var colors = new List<Color>(CodexTotalSlots * CodexCubeVertexCount);
            var tris = new List<int>(CodexTotalSlots * 36);

            GetCodexSwatchUVRect(0, out Vector2 uvMin, out Vector2 uvMax);
            Vector3 cubeSize = new Vector3(0.022f, 0.032f, 0.016f);

            // 24 columns (4 chapters of 6 levels with crisp 18mm inter-chapter gap) x 3 rows (0=Bell top, 1=Paradox mid, 2=Miss bot)
            for (int lvl = 0; lvl < CodexCols; ++lvl)
            {
                int ch = lvl / 6;
                int inCh = lvl % 6;
                float chStart = -0.354f + ch * 0.186f;
                float x = chStart + inCh * 0.029f;

                for (int row = 0; row < CodexRows; ++row)
                {
                    // row 0 = Bell (+0.044), row 1 = Paradox (0.000), row 2 = Miss (-0.044)
                    // Centered at local Z = 0.0f for strict origin-symmetric Z AABB (GameObject placed at localZ = -0.005f!)
                    float y = (1 - row) * 0.044f;
                    AppendUVCube(verts, norms, uvs, colors, tris, new Vector3(x, y, 0f), cubeSize, uvMin, uvMax);
                }
            }

            var mesh = new Mesh { name = "CodexWallGrid72" };
            mesh.MarkDynamic();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        // =========================================================================
        // 5. Combined Static Architectural Frame Meshes (Lossless Entity Reduction)
        // =========================================================================

        /// <summary>
        /// Combines the 4 NowStage backing bezel bars (Top/Bot/L/R) into 1 static mesh (-3 MeshRenderers, identical geometry).
        /// </summary>
        public static Mesh BuildOrLoadBackingBezelFrameMesh(string meshesDir)
        {
            string path = $"{meshesDir}/BackingBezelFrame.asset";
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            // Centered at local Z = 0.0f for strict origin-symmetric Z AABB (GameObject placed at localZ = +0.224f!)
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0.252f, 0f), new Vector3(0.616f, 0.012f, 0.012f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, -0.232f, 0f), new Vector3(0.616f, 0.014f, 0.014f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(-0.304f, 0.010f, 0f), new Vector3(0.012f, 0.494f, 0.012f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0.304f, 0.010f, 0f), new Vector3(0.012f, 0.494f, 0.012f));

            var mesh = new Mesh { name = "BackingBezelFrame" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Combines the 4 static obsidian Bell arch stand parts (Base + Front/Back Posts + Crossbar) into 1 mesh
        /// (-3 MeshRenderers per Bell assembly = -6 across NowGoalBell & EndingGoalBell, identical geometry).
        /// </summary>
        public static Mesh BuildOrLoadBellStandFrameMesh(string meshesDir)
        {
            string path = $"{meshesDir}/BellStandFrame.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null && existing.vertexCount >= 5000 && existing.triangles.Length >= 24000)
            {
                Bounds b = existing.bounds;
                if (Mathf.Abs(b.min.z + b.max.z) < 0.0005f)
                {
                    Debug.Log($"[TimeJellyProceduralAssets] Using sculpted hero BellStandFrame mesh ({existing.vertexCount} verts, {existing.triangles.Length / 3} tris, bounds={b.min:F4}..{b.max:F4}).");
                    return existing;
                }
            }
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            // Origin-symmetric walnut temple arch stand sized cleanly for the 51.9mm sculpted bronze temple bell (inner Z clearance 56mm!)
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0.004f, 0f), new Vector3(0.058f, 0.008f, 0.076f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0.060f, -0.032f), new Vector3(0.008f, 0.112f, 0.008f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0.060f, 0.032f), new Vector3(0.008f, 0.112f, 0.008f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, 0.115f, 0f), new Vector3(0.010f, 0.010f, 0.074f));

            var mesh = new Mesh { name = "BellStandFrame" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        /// <summary>
        /// Combines the 5 EndingBox status frame bars (RimBottom + 4 corner pillars) sharing 1 status material
        /// into 1 mesh (-4 MeshRenderers, identical geometry and material swapping).
        /// </summary>
        public static Mesh BuildOrLoadEndingFrameMesh(string meshesDir)
        {
            string path = $"{meshesDir}/EndingStatusFrame.asset";
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0f, -0.081f, 0f), new Vector3(0.212f, 0.005f, 0.172f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(-0.100f, 0.006f, -0.080f), new Vector3(0.006f, 0.176f, 0.006f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0.100f, 0.006f, -0.080f), new Vector3(0.006f, 0.176f, 0.006f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(-0.100f, 0.006f, 0.080f), new Vector3(0.006f, 0.176f, 0.006f));
            AppendBoxPart(verts, norms, uvs, colors, tris, new Vector3(0.100f, 0.006f, 0.080f), new Vector3(0.006f, 0.176f, 0.006f));

            var mesh = new Mesh { name = "EndingStatusFrame" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        // =========================================================================
        // Shared Procedural Mesh & Texture Utilities
        // =========================================================================

        private static void AppendBoxPart(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> colors, List<int> tris,
            Vector3 center, Vector3 size)
        {
            AppendUVCube(verts, norms, uvs, colors, tris, center, size, Vector2.zero, Vector2.one);
        }

        private static void AppendUVCube(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<Color> colors, List<int> tris,
            Vector3 center, Vector3 size, Vector2 uvMin, Vector2 uvMax)
        {
            Vector3 h = size * 0.5f;
            Vector3[] faceN = { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down };
            Vector3[] faceT = { Vector3.right, Vector3.left, Vector3.back, Vector3.forward, Vector3.right, Vector3.right };
            Vector3[] faceB = { Vector3.up, Vector3.up, Vector3.up, Vector3.up, Vector3.forward, Vector3.back };
            float[] faceShade = { 1.00f, 0.85f, 0.88f, 0.92f, 1.00f, 0.62f };

            for (int f = 0; f < 6; ++f)
            {
                int bIdx = verts.Count;
                Vector3 n = faceN[f];
                Vector3 t = faceT[f];
                Vector3 b = faceB[f];
                float sh = faceShade[f];

                Vector3 p0 = center + Vector3.Scale(n - t - b, h);
                Vector3 p1 = center + Vector3.Scale(n + t - b, h);
                Vector3 p2 = center + Vector3.Scale(n - t + b, h);
                Vector3 p3 = center + Vector3.Scale(n + t + b, h);

                verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2(uvMin.x, uvMin.y));
                uvs.Add(new Vector2(uvMax.x, uvMin.y));
                uvs.Add(new Vector2(uvMin.x, uvMax.y));
                uvs.Add(new Vector2(uvMax.x, uvMax.y));
                Color c = new Color(sh, sh, sh, 1f);
                colors.Add(c); colors.Add(c); colors.Add(c); colors.Add(c);

                Vector3 e1 = p2 - p0;
                Vector3 e2 = p1 - p0;
                if (Vector3.Dot(Vector3.Cross(e1, e2), n) >= 0f)
                {
                    tris.Add(bIdx + 0); tris.Add(bIdx + 2); tris.Add(bIdx + 1);
                    tris.Add(bIdx + 1); tris.Add(bIdx + 2); tris.Add(bIdx + 3);
                }
                else
                {
                    tris.Add(bIdx + 0); tris.Add(bIdx + 1); tris.Add(bIdx + 2);
                    tris.Add(bIdx + 1); tris.Add(bIdx + 3); tris.Add(bIdx + 2);
                }
            }
        }

        private static Mesh BuildLatheMeshWithAO(string path, string meshName, int sides, Vector2[] profile, bool inwardNormal)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var tris = new List<int>();

            int rings = profile.Length;
            for (int r = 0; r < rings; ++r)
            {
                float y = profile[r].x;
                float rad = profile[r].y;
                float v = Mathf.Clamp01(y + 0.5f);
                float ao = Mathf.Lerp(0.58f, 1.00f, Mathf.SmoothStep(0f, 0.90f, v));
                if (r == 0) ao *= 0.85f; // darken underside mouth/base slightly

                for (int s = 0; s <= sides; ++s)
                {
                    float u = s / (float)sides;
                    float a = u * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad));
                    uvs.Add(new Vector2(u * 2f, v));
                    colors.Add(new Color(ao, ao, ao, 1f));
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
                    if (!inwardNormal)
                    {
                        tris.Add(i00); tris.Add(i01); tris.Add(i10);
                        tris.Add(i10); tris.Add(i01); tris.Add(i11);
                    }
                    else
                    {
                        tris.Add(i00); tris.Add(i10); tris.Add(i01);
                        tris.Add(i10); tris.Add(i11); tris.Add(i01);
                    }
                }
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return SaveOrReplaceMeshAsset(path, mesh);
        }

        private static float Smooth01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float SmoothBand(float x, float lo, float hi, float feather)
        {
            return Mathf.SmoothStep(lo - feather, lo, x) * (1f - Mathf.SmoothStep(hi, hi + feather, x));
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;

        private static Texture2D SavePngTexture(string path, Texture2D tex, Color32[] pixels, bool alphaIsTransparency)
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
                importer.alphaSource = alphaIsTransparency ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                importer.alphaIsTransparency = alphaIsTransparency;
                importer.isReadable = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
    }
}
