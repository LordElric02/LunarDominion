#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace LunarDominion.Editor
{
    /// <summary>
    /// Lair terrain (Patrick 2026-12-04 — the bright reference
    /// arena pass, floor first). At runtime BossLairView builds a
    /// generated terrain patch over the lava tube floor; this
    /// menu bakes the SAME recipe into a TerrainData asset and
    /// places it in the scene, so the floor can be sculpted and
    /// painted with the Terrain tools. At runtime the lair
    /// ADOPTS a scene object named "LairTerrain" when one exists
    /// and only generates its own otherwise — what is sculpted
    /// here is what the fight stands on. Save the scene after
    /// step 2 or the placement is lost.
    ///
    /// Menu:
    ///   Lunar Dominion/Lair Terrain/1. Build Lair Terrain Data
    ///   Lunar Dominion/Lair Terrain/2. Create Lair Terrain In Scene
    ///
    /// The recipe mirrors BossLairView.BuildLairTerrain: a 56x44
    /// patch, dead flat inside an ellipse (rx 21, rz 16) around
    /// arena (0, -2), a smoothstep rock rim outside it, three
    /// layers (basalt platform / blue-grey rock / pale dust).
    /// The arena lives at world x 500, so the scene terrain sits
    /// at (472, 0.02, -24).
    /// </summary>
    public static class LairTerrainBuilder
    {
        private const float PatchX = 56f;
        private const float PatchZ = 44f;
        private const float PatchY = 6f;
        private const int HeightmapResolution = 257;
        private const int AlphamapResolution = 128;

        // Resources/Terrain/, alongside the base terrain's assets.
        private const string TerrainFolder = "Assets/_Project/Resources/Terrain";
        private const string DataPath = TerrainFolder + "/LairTerrain.asset";
        private const string WallDataPath = TerrainFolder + "/LairWallBack.asset";
        private const string CeilingDataPath = TerrainFolder + "/LairCeiling.asset";
        private const string MaterialPath = TerrainFolder + "/LairTerrainMat.mat";

        private static readonly Vector3 ScenePosition =
            new Vector3(472f, 0.02f, -24f);

        [MenuItem("Lunar Dominion/Lair Terrain/1. Build Lair Terrain Data")]
        public static void BuildLairTerrainData()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (existing != null)
            {
                bool ok = EditorUtility.DisplayDialog(
                    "Rebuild lair terrain data?",
                    "LairTerrain.asset already exists. Rebuilding regenerates the heightmap " +
                    "and WIPES any hand-sculpting and paint done on it. Continue?",
                    "Rebuild", "Cancel");
                if (!ok) return;
            }

            if (!AssetDatabase.IsValidFolder(TerrainFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Resources", "Terrain");
            }

            // Bake IN PLACE when the asset already exists.
            // Deleting and recreating it would mint a new GUID
            // and strand the scene terrain's reference as
            // "Missing (Terrain Data)" — the vanishing-floor
            // bug of 2026-12-04. Mutating the loaded asset
            // keeps every reference intact across rebakes.
            var data = existing != null ? existing : new TerrainData();
            data.heightmapResolution = HeightmapResolution;
            data.size = new Vector3(PatchX, PatchY, PatchZ);
            data.alphamapResolution = AlphamapResolution;

            int res = data.heightmapResolution;
            var heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                for (int i = 0; i < res; i++)
                {
                    float lx = (i / (float)(res - 1) - 0.5f) * PatchX;
                    float lz = (j / (float)(res - 1) - 0.5f) * PatchZ - 2f;
                    float r = Mathf.Sqrt((lx / 21f) * (lx / 21f)
                                       + (lz / 16f) * (lz / 16f));
                    float h = 0f;
                    if (r > 1f)
                    {
                        float t = Mathf.Clamp01((r - 1f) / 0.55f);
                        t = t * t * (3f - 2f * t);
                        h = t * (2.3f + Noise(lx * 0.16f, lz * 0.16f) * 0.55f);
                    }
                    float groove = PanelGroove(lx, lz);
                    if (groove > 0f) h = Mathf.Max(0f, h - groove * 0.12f);
                    heights[j, i] = Mathf.Clamp01(h / PatchY);
                }
            }
            data.SetHeights(0, 0, heights);

            data.terrainLayers = new[]
            {
                GetOrCreateLayer("LairBasalt", new Color(0.56f, 0.60f, 0.66f), 1701, 0.90f, 0.96f, 10f, true),
                GetOrCreateLayer("LairRock", new Color(0.45f, 0.52f, 0.60f), 1702, 0.35f, 0.45f),
                GetOrCreateLayer("LairDust", new Color(0.52f, 0.60f, 0.70f), 1703, 0.35f, 0.55f),
            };

            var alpha = new float[AlphamapResolution, AlphamapResolution, 3];
            for (int j = 0; j < AlphamapResolution; j++)
            {
                for (int i = 0; i < AlphamapResolution; i++)
                {
                    float lx = (i / (float)(AlphamapResolution - 1) - 0.5f) * PatchX;
                    float lz = (j / (float)(AlphamapResolution - 1) - 0.5f) * PatchZ - 2f;
                    float r = Mathf.Sqrt((lx / 21f) * (lx / 21f)
                                       + (lz / 16f) * (lz / 16f));
                    float basalt = 1f - Mathf.Clamp01((r - 0.85f) / 0.2f);
                    float groove = PanelGroove(lx, lz);
                    if (groove > 0f) basalt *= 1f - groove;
                    if (r < 1f)
                    {
                        // Panel checker: alternate panels take
                        // a rock wash so the deck reads as
                        // separate plates, not one sheet.
                        int px = Mathf.FloorToInt(lx / 7f);
                        int pz = Mathf.FloorToInt((lz + 5f) / 7f);
                        if (((px + pz) & 1) == 0) basalt *= 0.94f;
                    }
                    float dust = Mathf.Clamp01((r - 1.15f) / 0.5f) * 0.8f;
                    float rock = Mathf.Max(0f, 1f - basalt - dust);
                    float sum = basalt + rock + dust;
                    if (sum <= 0f) { rock = 1f; sum = 1f; }
                    alpha[j, i, 0] = basalt / sum;
                    alpha[j, i, 1] = rock / sum;
                    alpha[j, i, 2] = dust / sum;
                }
            }
            data.SetAlphamaps(0, 0, alpha);

            if (existing != null) EditorUtility.SetDirty(data);
            else AssetDatabase.CreateAsset(data, DataPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[LairTerrain] Terrain data built: " + DataPath +
                      " size " + data.size + " heightmap " + res + "x" + res +
                      " (flat platform ellipse, rock rim; 3 layers).");
            Selection.activeObject = data;
        }

        [MenuItem("Lunar Dominion/Lair Terrain/2. Create Lair Terrain In Scene")]
        public static void CreateLairTerrainInScene()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (data == null)
            {
                EditorUtility.DisplayDialog("No lair terrain data yet",
                    "Run 'Lunar Dominion/Lair Terrain/1. Build Lair Terrain Data' first.", "OK");
                return;
            }

            var existing = GameObject.Find("LairTerrain");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

            // Unity 6 removed Terrain.CreateGameObject — build it by hand.
            var go = new GameObject("LairTerrain");
            var terrain = go.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.drawTreesAndFoliage = false;
            var terrainCollider = go.AddComponent<TerrainCollider>();
            terrainCollider.terrainData = data;

            // An explicit URP terrain material is required: with no
            // materialTemplate this project renders the terrain
            // magenta (the built-in fallback shader fails under URP).
            var mat = GetOrCreateTerrainMaterial();
            if (mat != null) terrain.materialTemplate = mat;

            go.transform.position = ScenePosition;
            Selection.activeGameObject = go;
            Debug.Log("[LairTerrain] Scene terrain placed at " + ScenePosition +
                      ". Save the scene to keep it; at runtime the lair adopts " +
                      "this object instead of generating its own floor.");
        }

        // ---- Wall + ceiling (2026-12-04, Patrick: build the
        // walls with Lair Terrain too, and DRAW STRUCTURES like
        // the reference — relief and paint, not flat colour).
        // The back wall is a rotated terrain whose heightfield
        // draws the architecture: column ribs, panel frames with
        // recessed inners, horizontal rails, and an arch over
        // the centre bay; the ceiling draws a coffered grid with
        // a centre medallion. Both paint with the floor's three
        // metallic layers. At runtime BossLairView adopts scene
        // objects named "LairWallBack" / "LairCeiling" and skips
        // the generated slabs, exactly like the floor.

        [MenuItem("Lunar Dominion/Lair Terrain/3. Build Lair Wall And Ceiling Data")]
        public static void BuildLairWallCeilingData()
        {
            if (AssetDatabase.LoadAssetAtPath<TerrainData>(WallDataPath) != null ||
                AssetDatabase.LoadAssetAtPath<TerrainData>(CeilingDataPath) != null)
            {
                bool ok = EditorUtility.DisplayDialog(
                    "Rebuild lair wall / ceiling data?",
                    "Rebuilding regenerates the drawn structures and WIPES any " +
                    "hand-sculpting and paint on the wall and ceiling terrains. Continue?",
                    "Rebuild", "Cancel");
                if (!ok) return;
            }

            if (!AssetDatabase.IsValidFolder(TerrainFolder))
            {
                AssetDatabase.CreateFolder("Assets/_Project/Resources", "Terrain");
            }

            var layers = new[]
            {
                GetOrCreateLayer("LairBasalt", new Color(0.56f, 0.60f, 0.66f), 1701, 0.90f, 0.96f, 10f, true),
                GetOrCreateLayer("LairRock", new Color(0.45f, 0.52f, 0.60f), 1702, 0.35f, 0.45f),
                GetOrCreateLayer("LairDust", new Color(0.52f, 0.60f, 0.70f), 1703, 0.35f, 0.55f),
            };

            BakeSurface(WallDataPath, new Vector3(58f, 2.2f, 26f), 257, 256, layers,
                WallRelief, WallPaint, "Wall");
            BakeSurface(CeilingDataPath, new Vector3(62f, 1.6f, 58f), 193, 128, layers,
                CeilingRelief, CeilingPaint, "Ceiling");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("Lunar Dominion/Lair Terrain/4. Create Lair Wall And Ceiling In Scene")]
        public static void CreateLairWallCeilingInScene()
        {
            var wallData = AssetDatabase.LoadAssetAtPath<TerrainData>(WallDataPath);
            var ceilingData = AssetDatabase.LoadAssetAtPath<TerrainData>(CeilingDataPath);
            if (wallData == null || ceilingData == null)
            {
                EditorUtility.DisplayDialog("No lair wall / ceiling data yet",
                    "Run 'Lunar Dominion/Lair Terrain/3. Build Lair Wall And Ceiling Data' first.", "OK");
                return;
            }

            // Back wall: rotated -90 about X, so the data's z
            // runs UP the wall and its relief faces the room.
            var wall = PlaceSurface("LairWallBack", wallData,
                new Vector3(471f, 0f, 23.4f), new Vector3(-90f, 0f, 0f));
            // Ceiling: flipped 180 about X, relief hanging down.
            PlaceSurface("LairCeiling", ceilingData,
                new Vector3(469f, 38f, 28f), new Vector3(180f, 0f, 0f));

            Selection.activeGameObject = wall;
            Debug.Log("[LairTerrain] Scene wall + ceiling placed. Save the scene to keep them; " +
                      "at runtime the lair adopts both instead of generating flat slabs.");
        }

        private static GameObject PlaceSurface(string name, TerrainData data,
            Vector3 pos, Vector3 euler)
        {
            var existing = GameObject.Find(name);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

            var go = new GameObject(name);
            var terrain = go.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.drawTreesAndFoliage = false;
            var mat = GetOrCreateTerrainMaterial();
            if (mat != null) terrain.materialTemplate = mat;
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(euler);
            return go;
        }

        private static void BakeSurface(string path, Vector3 size, int hres, int ares,
            TerrainLayer[] layers, System.Func<float, float, float> relief,
            System.Func<float, float, float, float[]> paint, string label)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
            bool fresh = data == null;
            if (fresh) data = new TerrainData();
            data.heightmapResolution = hres;
            data.size = size;
            data.alphamapResolution = ares;

            int res = data.heightmapResolution;
            var heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                for (int i = 0; i < res; i++)
                {
                    float lx = (i / (float)(res - 1) - 0.5f) * size.x;
                    float lz = (j / (float)(res - 1)) * size.z;
                    heights[j, i] = Mathf.Clamp01(relief(lx, lz));
                }
            }
            data.SetHeights(0, 0, heights);
            data.terrainLayers = layers;

            var alpha = new float[ares, ares, 3];
            for (int j = 0; j < ares; j++)
            {
                for (int i = 0; i < ares; i++)
                {
                    float lx = (i / (float)(ares - 1) - 0.5f) * size.x;
                    float lz = (j / (float)(ares - 1)) * size.z;
                    var w = paint(lx, lz, relief(lx, lz));
                    float sum = w[0] + w[1] + w[2];
                    if (sum <= 0f) { w[1] = 1f; sum = 1f; }
                    alpha[j, i, 0] = w[0] / sum;
                    alpha[j, i, 1] = w[1] / sum;
                    alpha[j, i, 2] = w[2] / sum;
                }
            }
            data.SetAlphamaps(0, 0, alpha);

            // Bake IN PLACE when the asset exists (see the
            // floor bake): delete + recreate would mint a new
            // GUID and strand the scene surfaces' references.
            if (fresh) AssetDatabase.CreateAsset(data, path);
            else EditorUtility.SetDirty(data);
            Debug.Log("[LairTerrain] " + label + " data built: " + path +
                      " size " + size + " heightmap " + res + "x" + res + " (drawn structures; 3 layers).");
        }

        // Feathered band mask: 1 inside +-halfWidth of d, easing
        // to 0 across feather beyond it.
        private static float Band(float d, float halfWidth, float feather)
        {
            return 1f - Mathf.SmoothStep(halfWidth, halfWidth + feather, Mathf.Abs(d));
        }

        private static float Raise(float r, float target, float mask)
        {
            return r + (target - r) * Mathf.Clamp01(mask);
        }

        private static float RectMask(float lx, float lz, float cx, float cz,
            float hw, float hh, float feather)
        {
            float outside = Mathf.Max(Mathf.Abs(lx - cx) - hw, Mathf.Abs(lz - cz) - hh);
            return 1f - Mathf.SmoothStep(0f, feather, outside);
        }

        // Back wall relief, drawn like the reference's facade:
        // lx across (-29..29), lz up the wall (0..26). Column
        // ribs, panel frames with recessed inners in three bays,
        // two horizontal rails, and an arch crowning the centre.
        private static float WallRelief(float lx, float lz)
        {
            float r = 0.30f;
            r = Raise(r, 0.46f, Band(lz - 4f, 0.8f, 0.5f));
            r = Raise(r, 0.46f, Band(lz - 15.5f, 0.8f, 0.5f));

            float[] ribs = { -19f, -8.5f, 8.5f, 19f };
            for (int i = 0; i < ribs.Length; i++)
                r = Raise(r, 0.55f, Band(lx - ribs[i], 0.9f, 0.5f));

            float[] bayCx = { -13.75f, 0f, 13.75f };
            float[] bayHw = { 5.0f, 7.6f, 5.0f };
            for (int b = 0; b < 3; b++)
            {
                float outer = RectMask(lx, lz, bayCx[b], 13f, bayHw[b], 7.5f, 0.45f);
                float inner = RectMask(lx, lz, bayCx[b], 13f, bayHw[b] - 1.3f, 6.2f, 0.45f);
                r = Raise(r, 0.44f, Mathf.Clamp01(outer - inner));
                r = Raise(r, 0.17f, inner);
            }

            // The arch over the centre bay: a raised ring on a
            // slightly raised field, springing from y 13.5.
            float dy = lz - 13.5f;
            if (dy > 0f)
            {
                float dist = Mathf.Sqrt(lx * lx + dy * dy);
                r = Raise(r, 0.40f, 1f - Mathf.SmoothStep(7.4f, 8.5f, dist));
                r = Raise(r, 0.52f, Band(dist - 8.5f, 1.0f, 0.5f));
            }

            r += Noise(lx * 0.16f, lz * 0.16f) * 0.045f;
            return Mathf.Clamp(r, 0.05f, 0.62f);
        }

        private static float[] WallPaint(float lx, float lz, float relief)
        {
            // Raised structures read as the blue-grey rock;
            // recessed panels keep the polished basalt so they
            // glint under the facade washes; dust settles at
            // the floor line and in the recesses.
            float rock = Mathf.Clamp01((relief - 0.30f) * 3.0f
                + Noise(lx * 0.35f + 40f, lz * 0.35f) * 0.18f);
            float dust = Mathf.Clamp01(1f - lz / 2.2f) * 0.5f
                + Mathf.Clamp01((0.22f - relief) * 2.0f) * 0.18f;
            float basalt = Mathf.Clamp01(1f - rock);
            return new[] { basalt, rock, Mathf.Clamp01(dust) };
        }

        // Ceiling relief: lx across (-31..31), lz0 along
        // (0..58, centred inside). A coffered grid — beams on a
        // lattice, recessed coffers — with a centre medallion.
        private static float CeilingRelief(float lx, float lz0)
        {
            float lz = lz0 - 29f;
            const float cellX = 10.33f;
            const float cellZ = 9.67f;
            float px = lx + 31f;
            float pz = lz0;
            float ex = Mathf.Min(px % cellX, cellX - (px % cellX));
            float ez = Mathf.Min(pz % cellZ, cellZ - (pz % cellZ));
            float edge = Mathf.Min(ex, ez);

            float r = 0.20f;
            r = Raise(r, 0.52f, 1f - Mathf.SmoothStep(1.1f, 1.8f, edge));
            float dist = Mathf.Sqrt(lx * lx + lz * lz);
            r = Raise(r, 0.30f, 1f - Mathf.SmoothStep(4.4f, 5.2f, dist));
            r = Raise(r, 0.46f, Band(dist - 5.6f, 0.8f, 0.45f));
            r += Noise(lx * 0.14f, lz * 0.14f) * 0.03f;
            return Mathf.Clamp(r, 0.08f, 0.60f);
        }

        private static float[] CeilingPaint(float lx, float lz0, float relief)
        {
            float rock = Mathf.Clamp01((relief - 0.28f) * 3.0f
                + Noise(lx * 0.3f + 80f, lz0 * 0.3f) * 0.15f);
            float basalt = Mathf.Clamp01(1f - rock);
            return new[] { basalt, rock, 0.08f };
        }

        private static TerrainLayer GetOrCreateLayer(string name, Color baseColor, int seed,
            float metallic, float smoothness, float tile = 6f, bool mask = false)
        {
            string layerPath = TerrainFolder + "/" + name + ".asset";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer != null)
            {
                // Re-apply the finish AND the surface on every
                // bake so an existing layer asset picks up
                // changes (2026-12-04: shiny platform, then
                // the brushed breakup + mask map) instead of
                // keeping its first-bake values. Textures are
                // refilled IN PLACE — same assets, same GUIDs,
                // no reference can go missing.
                bool dirty = false;
                if (layer.metallic != metallic || layer.smoothness != smoothness)
                { layer.metallic = metallic; layer.smoothness = smoothness; dirty = true; }
                var wantTile = new Vector2(tile, tile);
                if (layer.tileSize != wantTile) { layer.tileSize = wantTile; dirty = true; }
                var diffuse = layer.diffuseTexture as Texture2D;
                if (diffuse != null)
                {
                    FillNoisePixels(diffuse, baseColor, seed);
                    EditorUtility.SetDirty(diffuse);
                }
                if (mask)
                {
                    var maskTex = GetOrCreateMaskTexture(name, seed);
                    if (layer.maskMapTexture != maskTex)
                    { layer.maskMapTexture = maskTex; dirty = true; }
                }
                if (dirty) EditorUtility.SetDirty(layer);
                return layer;
            }

            string texPath = TerrainFolder + "/" + name + "Tex.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                tex = MakeNoiseTexture(name + "Tex", baseColor, seed);
                AssetDatabase.CreateAsset(tex, texPath);
            }

            layer = new TerrainLayer
            {
                name = name,
                diffuseTexture = tex,
                tileSize = new Vector2(tile, tile),
                metallic = metallic,
                smoothness = smoothness,
            };
            if (mask) layer.maskMapTexture = GetOrCreateMaskTexture(name, seed);
            AssetDatabase.CreateAsset(layer, layerPath);
            return layer;
        }

        private static Texture2D MakeNoiseTexture(string name, Color baseColor, int seed)
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            tex.name = name;
            FillNoisePixels(tex, baseColor, seed);
            return tex;
        }

        // The surface recipe — mirrors BossLairView's
        // MakeLairLayer exactly: fine grain, broad worn
        // blotches and a faint brushed streak (2026-12-04:
        // the silver read too smooth without breakup).
        private static void FillNoisePixels(Texture2D tex, Color baseColor, int seed)
        {
            int S = tex.width;
            var pixels = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float n = Noise(x * 0.11f + seed, y * 0.11f - seed);
                    float b = Noise(x * 0.027f + seed * 2f, y * 0.027f - seed);
                    float streak = Mathf.Sin(x * 0.85f + n * 2.5f) * 0.5f;
                    float m = 1f + n * 0.10f + b * 0.12f + streak * 0.05f;
                    pixels[y * S + x] = new Color(
                        baseColor.r * m, baseColor.g * m, baseColor.b * m, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
        }

        // Mask map for the Basalt layer: R carries the
        // metallic, A varies the gloss with the same
        // blotch field as the diffuse (worn = duller).
        private static void FillMaskPixels(Texture2D tex, int seed)
        {
            int S = tex.width;
            var pixels = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float b = Noise(x * 0.027f + seed * 2f, y * 0.027f - seed);
                    float a = 0.80f + 0.20f * Mathf.Clamp01(b * 0.5f + 0.5f);
                    pixels[y * S + x] = new Color(0.90f, 1f, 0f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
        }

        private static Texture2D GetOrCreateMaskTexture(string name, int seed)
        {
            string maskPath = TerrainFolder + "/" + name + "MaskTex.asset";
            var maskTex = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
            if (maskTex == null)
            {
                maskTex = new Texture2D(128, 128, TextureFormat.RGBA32, true);
                maskTex.name = name + "MaskTex";
                FillMaskPixels(maskTex, seed);
                AssetDatabase.CreateAsset(maskTex, maskPath);
            }
            else
            {
                FillMaskPixels(maskTex, seed);
                EditorUtility.SetDirty(maskTex);
            }
            return maskTex;
        }

        private static Material GetOrCreateTerrainMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing != null) return existing;

            var shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null)
            {
                Debug.LogError("[LairTerrain] Shader 'Universal Render Pipeline/Terrain/Lit' not found — " +
                               "URP terrain shader unavailable in this project; terrain will render magenta.");
                return null;
            }
            var mat = new Material(shader) { name = "LairTerrainMat" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LairTerrain] Terrain material created: " + MaterialPath +
                      " (shader " + shader.name + ")");
            return mat;
        }

        // The same deterministic sin-noise as BossLairView's
        // runtime floor, so the baked and generated terrains match.
        private static float Noise(float x, float z)
        {
            return Mathf.Sin(x * 1.7f + Mathf.Sin(z * 1.3f) * 2.1f) * 0.5f
                 + Mathf.Sin(z * 2.3f + Mathf.Sin(x * 0.9f) * 1.7f) * 0.5f;
        }

        // PANEL SEAMS — mirrors BossLairView.LairPanelGroove
        // exactly (Patrick's pick, 2026-12-04 — Option B,
        // replacing the Arena Sigil, which never
        // read at fight distance): the platform is a
        // constructed deck of 7 x 7 panels. Seams run on x
        // multiples of 7 and on (z + 5) multiples of 7,
        // 0.40 half-width, fading out before the rim so
        // the slope stays clean. Returns a 0..1 mask.
        private static float PanelGroove(float x, float z)
        {
            float ex = x / 21f;
            float ez = (z + 2f) / 16f;
            float r = Mathf.Sqrt(ex * ex + ez * ez);
            float mask = 1f - Mathf.Clamp01((r - 0.92f) / 0.12f);
            if (mask <= 0f) return 0f;
            float fx = ((x % 7f) + 7f) % 7f;
            float dx = Mathf.Min(fx, 7f - fx);
            float fz = (((z + 5f) % 7f) + 7f) % 7f;
            float dz = Mathf.Min(fz, 7f - fz);
            float g = Mathf.Max(
                1f - Mathf.Clamp01(dx / 0.40f),
                1f - Mathf.Clamp01(dz / 0.40f));
            return g * mask;
        }
    }
}
#endif
