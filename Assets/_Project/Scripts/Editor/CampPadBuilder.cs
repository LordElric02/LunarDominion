#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
using UnityEngine;
using LunarDominion.UI;

namespace LunarDominion.Editor
{
    /// <summary>
    /// Camp pads (Patrick 2026-12-05): a camp structure is
    /// seated on the terrain height at its slot's CENTRE
    /// point, but the fortresses are 46-78 units across and
    /// the sculpted terrain rises above the centre height
    /// under their footprints on sloped slots - the uphill
    /// half of the building sank into the ground (his phone
    /// screenshot of a tier 1 camp half-buried on a hillside).
    /// The pre-transplant world had flat discs under camps;
    /// this menu restores that in the baked transplant data:
    /// a level pad under every camp slot, flat out to
    /// PadRadius, smoothstepping back into the sculpt by
    /// BlendRadius.
    ///
    /// The edit is SURGICAL and IN PLACE: the existing
    /// LunarTerrain.asset is loaded, only the height samples
    /// inside the pads change, and the asset is saved back -
    /// never deleted and recreated (a recreate would mint a
    /// new GUID and strand every reference). Pad heights are
    /// read from the untouched data first, so running the
    /// menu twice produces the same terrain (idempotent).
    /// Everything else conforms on its own: camp roots, nodes,
    /// scatter and march markers all sample the same data at
    /// runtime, and terrain trees ride the heightmap.
    ///
    /// Menu:
    ///   Lunar Dominion/Terrain Transplant/5. Flatten Camp Pads
    /// </summary>
    public static class CampPadBuilder
    {
        private const string TerrainAssetPath = "Assets/_Project/Resources/Terrain/LunarTerrain.asset";

        // World extents of the exterior terrain, mirroring
        // ExteriorView (WorldHalfX / WorldHalfZ).
        private const float WorldHalfX = 1680f;
        private const float WorldHalfZ = 1440f;

        // Flat disc radius: the widest camp footprint is the
        // tier 6 fortress at 78 units (39 half), so 42 seats
        // every tier with a small apron. The blend ring then
        // eases the pad back into the sculpt over 16 units.
        private const float PadRadius = 42f;
        private const float BlendRadius = 58f;

        [MenuItem("Lunar Dominion/Terrain Transplant/5. Flatten Camp Pads")]
        public static void FlattenCampPads()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainAssetPath);
            if (data == null)
            {
                EditorUtility.DisplayDialog("Camp pads",
                    "No terrain data at " + TerrainAssetPath + " - run the Terrain Transplant steps first.", "OK");
                return;
            }
            var slots = ReadCampSlotPositions();
            if (slots == null || slots.Length == 0)
            {
                EditorUtility.DisplayDialog("Camp pads",
                    "Could not read ExteriorView.CampSlotPositions - no pads were written.", "OK");
                return;
            }
            bool ok = EditorUtility.DisplayDialog("Flatten camp pads",
                "Flatten a level pad under each of the " + slots.Length + " camp slots in LunarTerrain.asset?\n\n" +
                "The asset is edited in place (never recreated); only height samples within " + BlendRadius +
                " units of a camp slot change. This is safe to run again - the result is the same.",
                "Flatten", "Cancel");
            if (!ok) return;

            int res = data.heightmapResolution;
            var heights = data.GetHeights(0, 0, res, res);
            float sampleX = (WorldHalfX * 2f) / (res - 1);
            float sampleZ = (WorldHalfZ * 2f) / (res - 1);

            // Pad heights first, from the untouched data: the
            // terrain height at each slot's centre, which is
            // the height the camp root already seats on.
            var padH = new float[slots.Length];
            for (int s = 0; s < slots.Length; s++)
                padH[s] = SampleHeight(heights, res, slots[s].x, slots[s].z);

            int changed = 0;
            for (int s = 0; s < slots.Length; s++)
            {
                int cx = Mathf.RoundToInt((slots[s].x + WorldHalfX) / sampleX);
                int cz = Mathf.RoundToInt((slots[s].z + WorldHalfZ) / sampleZ);
                int r = Mathf.CeilToInt(BlendRadius / Mathf.Min(sampleX, sampleZ)) + 1;
                int i0 = Mathf.Max(0, cx - r), i1 = Mathf.Min(res - 1, cx + r);
                int j0 = Mathf.Max(0, cz - r), j1 = Mathf.Min(res - 1, cz + r);
                for (int j = j0; j <= j1; j++)
                {
                    for (int i = i0; i <= i1; i++)
                    {
                        float wx = i * sampleX - WorldHalfX;
                        float wz = j * sampleZ - WorldHalfZ;
                        float dx = wx - slots[s].x;
                        float dz = wz - slots[s].z;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d >= BlendRadius) continue;
                        float w = d <= PadRadius
                            ? 1f
                            : Smooth01((BlendRadius - d) / (BlendRadius - PadRadius));
                        float old = heights[j, i];
                        float blended = Mathf.Lerp(old, padH[s], w);
                        if (blended != old)
                        {
                            heights[j, i] = blended;
                            changed++;
                        }
                    }
                }
            }

            data.SetHeights(0, 0, heights);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log("[CampPadBuilder] Flattened pads under " + slots.Length +
                " camp slots (" + changed + " height samples adjusted) in " + TerrainAssetPath + ".");
        }

        // The slot table is a private field on the runtime
        // view; reflection keeps this Editor tool decoupled
        // from it (no runtime change, no duplicated table to
        // drift out of sync).
        private static Vector3[] ReadCampSlotPositions()
        {
            var field = typeof(ExteriorView).GetField("CampSlotPositions",
                BindingFlags.NonPublic | BindingFlags.Static);
            return field != null ? field.GetValue(null) as Vector3[] : null;
        }

        // Bilinear sample of the height array at a world
        // position, in the array's normalized height units.
        private static float SampleHeight(float[,] heights, int res, float x, float z)
        {
            float fx = Mathf.Clamp((x + WorldHalfX) / (WorldHalfX * 2f), 0f, 1f) * (res - 1);
            float fz = Mathf.Clamp((z + WorldHalfZ) / (WorldHalfZ * 2f), 0f, 1f) * (res - 1);
            int i0 = Mathf.Min((int)fx, res - 2);
            int j0 = Mathf.Min((int)fz, res - 2);
            float tx = fx - i0;
            float tz = fz - j0;
            float a = Mathf.Lerp(heights[j0, i0], heights[j0, i0 + 1], tx);
            float b = Mathf.Lerp(heights[j0 + 1, i0], heights[j0 + 1, i0 + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        private static float Smooth01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
#endif
