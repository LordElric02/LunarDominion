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
        private const int HeightmapResolution = 129;
        private const int AlphamapResolution = 128;

        // Resources/Terrain/, alongside the base terrain's assets.
        private const string TerrainFolder = "Assets/_Project/Resources/Terrain";
        private const string DataPath = TerrainFolder + "/LairTerrain.asset";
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
                    heights[j, i] = Mathf.Clamp01(h / PatchY);
                }
            }
            data.SetHeights(0, 0, heights);

            data.terrainLayers = new[]
            {
                GetOrCreateLayer("LairBasalt", new Color(0.13f, 0.13f, 0.15f), 1701, 0.85f, 0.90f),
                GetOrCreateLayer("LairRock", new Color(0.30f, 0.37f, 0.47f), 1702, 0.45f, 0.55f),
                GetOrCreateLayer("LairDust", new Color(0.52f, 0.60f, 0.70f), 1703, 0.15f, 0.30f),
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

        private static TerrainLayer GetOrCreateLayer(string name, Color baseColor, int seed,
            float metallic, float smoothness)
        {
            string layerPath = TerrainFolder + "/" + name + ".asset";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer != null)
            {
                // Re-apply the metallic finish on every bake so
                // an existing layer asset picks up finish
                // changes (2026-12-04: shiny/glinting platform)
                // instead of keeping its first-bake values.
                if (layer.metallic != metallic || layer.smoothness != smoothness)
                {
                    layer.metallic = metallic;
                    layer.smoothness = smoothness;
                    EditorUtility.SetDirty(layer);
                }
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
                tileSize = new Vector2(6f, 6f),
                metallic = metallic,
                smoothness = smoothness,
            };
            AssetDatabase.CreateAsset(layer, layerPath);
            return layer;
        }

        private static Texture2D MakeNoiseTexture(string name, Color baseColor, int seed)
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            tex.name = name;
            var pixels = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float n = Noise(x * 0.11f + seed, y * 0.11f - seed);
                    float m = 1f + n * 0.16f;
                    pixels[y * S + x] = new Color(
                        baseColor.r * m, baseColor.g * m, baseColor.b * m, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
            return tex;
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
    }
}
#endif
