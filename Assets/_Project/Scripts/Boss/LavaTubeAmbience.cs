using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LunarDominion.Boss
{
    /// <summary>The lava tube arena's atmosphere (design doc Part
    /// 2.3), built at runtime under the lair's arena root and toggled
    /// with the lair view: deep-blue Trilight ambient + exponential
    /// fog (captured on apply, restored on release — the lair shares
    /// the scene with the base and map, so nothing may leak), three
    /// white light shafts through the ceiling cracks (spotlights +
    /// fake volumetric cones; only one casts shadows), pulsing
    /// amber beacons (2 real point lights; the domes' shared
    /// emissive does the rest), drifting micro-dust, and steam at
    /// the vent grates (idle wisps; BurstSteam answers the
    /// boss's core venting). All materials are explicit URP shaders
    /// (project magenta rule).</summary>
    public class LavaTubeAmbience : MonoBehaviour
    {
        // Ceiling cracks in arena-local coords (Unity x, z) — the
        // LavaTube model's ceiling slabs keep these points open.
        private static readonly Vector2[] CrackXZ =
        {
            new Vector2(-8f, 4f), new Vector2(10f, -8f), new Vector2(0f, 16f),
        };

        private readonly List<Light> _beaconLights = new List<Light>();
        private readonly List<Material> _beaconMaterials = new List<Material>();
        private readonly List<Color> _beaconBaseEmission = new List<Color>();
        private readonly List<ParticleSystem> _steamSystems = new List<ParticleSystem>();
        private readonly List<float> _steamBurstTimers = new List<float>();
        private readonly List<float> _steamIdleRates = new List<float>();
        private readonly List<float> _steamBurstRates = new List<float>();
        private bool _phase2;
        private float _time;

        // Captured RenderSettings (restored in ReleaseEnvironment).
        private bool _captured;
        private AmbientMode _prevAmbientMode;
        private Color _prevSky, _prevEquator, _prevGround;
        private bool _prevFog;
        private Color _prevFogColor;
        private FogMode _prevFogMode;
        private float _prevFogDensity;
        private DefaultReflectionMode _prevReflectionMode;
        private Cubemap _prevCustomReflection;
        private float _prevReflectionIntensity;
        private Cubemap _lairReflection;

        // Lair post-processing volume (built once, toggled by
        // Apply/ReleaseEnvironment like the RenderSettings above).
        private Volume _postVolume;

        /// <summary>Build the rig under the arena root. tubeInstance
        /// is the instantiated LavaTube model (beacon domes and vent
        /// grates are found by name).</summary>
        public void Build(Transform tubeInstance)
        {
            BuildShafts();
            BuildBeacons(tubeInstance);
            BuildCrystalLights(tubeInstance);
            BuildFloorFinish(tubeInstance);
            BuildShaftLights();
            BuildDust();
            BuildHeroDust();
            BuildSteam(tubeInstance);
            BuildPostProcessing();
        }

        /// <summary>Post-processing pass (2026-11-14, the first
        /// step toward the Watcher-of-Realms presentation): a
        /// global Volume that lives only while the lair
        /// environment is applied — ApplyEnvironment enables it,
        /// ReleaseEnvironment disables it, so the base and map
        /// keep their current look untouched. Priority 20 sits
        /// above BaseView's always-on Bloom volume (10), so the
        /// lair's Bloom values replace the base ones in here.
        /// ACES tonemapping is the filmic curve those games use:
        /// highlights roll off instead of clipping, and the HDR
        /// emissives (visor, chest bar, lava glow) grade instead
        /// of blowing out. The grade adds a little contrast and
        /// saturation back, which ACES tends to flatten, plus a
        /// small exposure lift; the vignette is a gentle constant
        /// darkening at the edges (separate from BossLairView's
        /// red hit-pulse strips, which are UI). Every value is a
        /// starting point for Patrick's eyes — tune the numbers
        /// here, one line each.</summary>
        private void BuildPostProcessing()
        {
            if (_postVolume != null) return;
            var postGo = new GameObject("Lair Post Volume");
            _postVolume = postGo.AddComponent<Volume>();
            _postVolume.isGlobal = true;
            _postVolume.priority = 20f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();

            var tonemapping = profile.Add<Tonemapping>();
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            var bloom = profile.Add<Bloom>();
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.75f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.6f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.7f;

            // Tuned 2026-11-15 (Patrick: "tune the grade
            // more" after the first check read "looking
            // better"): moodier and richer — exposure down so
            // the shadows deepen, contrast / saturation up so
            // the cyan and amber accents carry, vignette a
            // touch stronger. Bloom unchanged: the shafts
            // already bloom well and more risks haze.
            // Lighting pass (2026-12-04, after the chamber
            // and wall passes): exposure 0.02 -> 0.32 and the
            // vignette eased 0.42 -> 0.30 — ACES was eating
            // the chamber and the vignette darkened exactly
            // where the walls stand. Contrast / saturation
            // keep the 2026-11-15 tuning.
            var grade = profile.Add<ColorAdjustments>();
            grade.active = true;
            grade.postExposure.overrideState = true;
            grade.postExposure.value = 0.32f;
            grade.contrast.overrideState = true;
            grade.contrast.value = 24f;
            grade.saturation.overrideState = true;
            grade.saturation.value = 20f;

            var vignette = profile.Add<Vignette>();
            vignette.active = true;
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.30f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.55f;

            _postVolume.profile = profile;
            _postVolume.enabled = false;
        }

        /// <summary>V7: the floor's metallic finish. The V7 set's
        /// floor arrives with the silver plate texture; instance
        /// its material (never touch the shared FBX asset) and
        /// drive metallic / smoothness directly, so the plates
        /// take glossy streaks from the shaft spots, the crystal
        /// lights and the lift-shaft glow.</summary>
        private void BuildFloorFinish(Transform tubeInstance)
        {
            if (tubeInstance == null) return;
            foreach (var t in tubeInstance.GetComponentsInChildren<Transform>())
            {
                if (t.name != "Lava_Floor") continue;
                var renderer = t.GetComponent<Renderer>();
                if (renderer == null) return;
                var mat = renderer.material;
                if (mat == null) return;
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.9f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.85f);
                return;
            }
        }

        /// <summary>V7: one warm point light inside each lift
        /// shaft (positions match BuildLavaTubeV7's LiftShaft
        /// towers, arena-local), so the lit interiors spill onto
        /// the boss's flanks and pool on the metallic floor.</summary>
        private void BuildShaftLights()
        {
            for (int i = 0; i < 2; i++)
            {
                float sx = i == 0 ? -10.4f : 10.4f;
                var go = new GameObject("ShaftGlowLight_" + (i + 1));
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(sx, 9f, 15.9f);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1.0f, 0.72f, 0.38f);
                light.intensity = 2.4f;
                light.range = 18f;
            }
        }

        private void BuildShafts()
        {
            var gradient = MakeGradientTexture();
            for (int i = 0; i < CrackXZ.Length; i++)
            {
                // Cinematic C4: the ceiling rose to ~40, so the
                // shafts lengthen with it. Shaft 3 (the crack
                // behind the boss start) becomes the HERO shaft:
                // wider, harsher, and angled onto the boss.
                bool hero = i == 2;
                Vector3 top = new Vector3(CrackXZ[i].x, 37.0f, CrackXZ[i].y);
                // Spotlight at the crack, aimed down the shaft
                // (the hero light tilts ~9 degrees to land on the
                // boss at arena (0, 10) instead of straight down).
                var lightGo = new GameObject("ShaftLight_" + (i + 1));
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = top;
                var spot = lightGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = new Color(0.96f, 0.97f, 1.0f);
                spot.intensity = hero ? 4.6f : 3.2f;
                spot.range = 62f;
                spot.spotAngle = hero ? 23f : 17f;
                spot.innerSpotAngle = hero ? 12f : 9f;
                // A spotlight shines along its transform's +Z —
                // rotate the light to point down the shaft.
                lightGo.transform.localRotation =
                    Quaternion.Euler(hero ? 99.2f : 90f, 0f, 0f);
                if (hero)
                {
                    // One shadow-casting light only (mobile budget).
                    spot.shadows = LightShadows.Soft;
                }
                // Fake volumetric cone: additive, gradient alpha.
                var cone = MakeCone(hero ? 9.5f : 6.5f, 35.0f, 12);
                cone.name = "ShaftCone_" + (i + 1);
                cone.transform.SetParent(transform, false);
                cone.transform.localPosition = hero
                    ? new Vector3(CrackXZ[i].x, 18.6f, CrackXZ[i].y - 1.5f)
                    : new Vector3(CrackXZ[i].x, 18.6f, CrackXZ[i].y);
                if (hero)
                    cone.transform.localRotation = Quaternion.Euler(9f, 0f, 0f);
                var renderer = cone.GetComponent<MeshRenderer>();
                var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                if (unlit != null && renderer != null)
                {
                    var mat = new Material(unlit);
                    mat.SetTexture("_BaseMap", gradient);
                    // Alpha 0.09 (was 0.16, 2026-11-11): at 0.16 the
                    // cones read as solid floating objects; lighter
                    // plus the stronger gradient fade below makes
                    // them read as light falling through the cracks.
                    // The hero shaft runs hotter (0.14) — it is the
                    // one shaft meant to read as a spotlight.
                    mat.SetColor("_BaseColor", new Color(0.85f, 0.90f, 1.0f, hero ? 0.14f : 0.09f));
                    mat.SetFloat("_Surface", 1f);          // transparent
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One); // additive
                    mat.SetInt("_ZWrite", 0);
                    mat.renderQueue = 3000;
                    renderer.material = mat;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            // Cool rim light so the boss silhouette never merges
            // with the black walls + a warm key over the hero side.
            var rimGo = new GameObject("BossRimLight");
            rimGo.transform.SetParent(transform, false);
            rimGo.transform.localPosition = new Vector3(0f, 17f, 26f);
            var rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = new Color(0.22f, 0.33f, 0.55f);
            rim.intensity = 0.9f;
            rim.range = 44f;
            var heroGo = new GameObject("HeroKeyLight");
            heroGo.transform.SetParent(transform, false);
            heroGo.transform.localPosition = new Vector3(0f, 6f, -12f);
            var heroLight = heroGo.AddComponent<Light>();
            heroLight.type = LightType.Point;
            heroLight.color = new Color(1.0f, 0.85f, 0.63f);
            heroLight.intensity = 0.8f;
            heroLight.range = 18f;
        }

        private void BuildBeacons(Transform tubeInstance)
        {
            if (tubeInstance == null) return;
            var beaconPositions = new List<Vector3>();
            foreach (var t in tubeInstance.GetComponentsInChildren<Transform>())
            {
                if (t.name.Length == 9 && t.name.StartsWith("Beacon_"))
                {
                    beaconPositions.Add(t.position);
                    var renderer = t.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        // Instance the dome material so pulsing it
                        // does not touch the shared FBX asset.
                        var mat = renderer.material;
                        _beaconMaterials.Add(mat);
                        _beaconBaseEmission.Add(mat != null && mat.HasProperty("_EmissionColor")
                            ? mat.GetColor("_EmissionColor") : new Color(1f, 0.62f, 0.12f));
                    }
                }
            }
            // Two real point lights on two of the domes; the other
            // two read via their emissive pulse alone.
            for (int i = 0; i < beaconPositions.Count && i < 2; i++)
            {
                var go = new GameObject("BeaconLight_" + (i + 1));
                go.transform.SetParent(transform, false);
                go.transform.position = beaconPositions[i] + Vector3.up * 0.4f;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1.0f, 0.58f, 0.12f);
                light.range = 12f;
                light.intensity = 1.2f;
                _beaconLights.Add(light);
            }
        }

        /// <summary>Cyan point lights at the crystal clusters
        /// (2026-11-11, concept-art pass): the shards glow via
        /// their emissive material but cast no light; a real
        /// light at each big cluster throws the cool rim light
        /// across the nearby rocks. Shards are grouped greedily
        /// (within 6 units = one cluster), the six largest
        /// clusters get lights — a bounded count for mobile.</summary>
        private void BuildCrystalLights(Transform tubeInstance)
        {
            if (tubeInstance == null) return;
            var points = new List<Vector3>();
            foreach (var t in tubeInstance.GetComponentsInChildren<Transform>())
            {
                if (t.name.StartsWith("Crystal_")) points.Add(t.position);
            }
            var clusters = new List<List<Vector3>>();
            foreach (var p in points)
            {
                List<Vector3> home = null;
                foreach (var c in clusters)
                {
                    if (Vector3.Distance(p, c[0]) < 6f) { home = c; break; }
                }
                if (home == null) { home = new List<Vector3>(); clusters.Add(home); }
                home.Add(p);
            }
            clusters.Sort((a, b) => b.Count.CompareTo(a.Count));
            int made = 0;
            foreach (var c in clusters)
            {
                if (made >= 6) break;
                Vector3 centroid = Vector3.zero;
                foreach (var p in c) centroid += p;
                centroid /= c.Count;
                var go = new GameObject("CrystalLight_" + (made + 1));
                go.transform.SetParent(transform, false);
                go.transform.position = centroid + Vector3.up * 0.6f;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(0.25f, 0.85f, 1.0f);
                light.range = 11f;
                light.intensity = 2.4f;
                made++;
            }
        }

        private void BuildDust()
        {
            var go = new GameObject("LairDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 10f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new Color(0.8f, 0.85f, 1.0f, 0.16f);
            main.maxParticles = 220;
            var emission = ps.emission;
            emission.rateOverTime = 24f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 20f, 50f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && renderer != null)
            {
                var mat = new Material(shader);
                mat.SetTexture("_BaseMap", MakeDotTexture());
                mat.SetColor("_BaseColor", new Color(0.8f, 0.85f, 1.0f, 0.5f));
                // Transparent setup (2026-11-11 fix): without it
                // the material stays OPAQUE, the dot texture's
                // alpha is ignored, and every particle renders as
                // a solid pale SQUARE (the texture's RGB is white
                // everywhere; all the softness lives in alpha).
                // Mirrors the shaft-cone recipe that works.
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One); // additive
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                renderer.material = mat;
            }
        }

        /// <summary>Cinematic C4: a denser dust drift inside the
        /// hero shaft only — the falling light gets visible motes,
        /// the rest of the cavern keeps the sparse global dust.
        /// Particle budget: 220 global + 80 here + steam
        /// (3 vents x 40 + the 2 boss vents x 90 = 300, V11)
        /// = 600 alive max in the lair.</summary>
        private void BuildHeroDust()
        {
            var go = new GameObject("HeroShaftDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 18f, 13f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.startColor = new Color(0.85f, 0.9f, 1.0f, 0.22f);
            main.maxParticles = 80;
            main.gravityModifier = 0.02f;
            var emission = ps.emission;
            emission.rateOverTime = 16f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(11f, 32f, 11f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && renderer != null)
            {
                var mat = new Material(shader);
                mat.SetTexture("_BaseMap", MakeDotTexture());
                mat.SetColor("_BaseColor", new Color(0.85f, 0.9f, 1.0f, 0.5f));
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                renderer.material = mat;
            }
        }

        private void BuildSteam(Transform tubeInstance)
        {
            if (tubeInstance == null) return;
            foreach (var t in tubeInstance.GetComponentsInChildren<Transform>())
            {
                if (!(t.name.Length == 7 && t.name.StartsWith("Vent_"))) continue;
                // V11: Vent_04/05 are the prominent raised vents
                // flanking the boss — their steam is bigger,
                // faster and denser so the housings read as the
                // lair's main vents. The other three vents drop
                // to 40 max so the steam total is unchanged
                // (3 x 40 + 2 x 90 = 300, as in C4's 5 x 60),
                // and the lair's ~600 alive cap still holds.
                bool bossVent = (t.name == "Vent_04" || t.name == "Vent_05");
                var go = new GameObject("Steam_" + t.name);
                go.transform.SetParent(transform, false);
                go.transform.position = t.position + Vector3.up * (bossVent ? 0.45f : 0.15f);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
                main.startSpeed = bossVent
                    ? new ParticleSystem.MinMaxCurve(1.8f, 3.0f)
                    : new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
                main.startSize = bossVent
                    ? new ParticleSystem.MinMaxCurve(0.9f, 1.7f)
                    : new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
                main.startColor = new Color(0.75f, 0.8f, 0.85f, 0.20f);
                main.maxParticles = bossVent ? 90 : 40;
                var emission = ps.emission;
                emission.rateOverTime = bossVent ? 14f : 6f;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = bossVent ? 1.5f : 0.9f;
                _steamIdleRates.Add(bossVent ? 14f : 6f);
                _steamBurstRates.Add(bossVent ? 60f : 42f);
                var sizeOver = ps.sizeOverLifetime;
                sizeOver.enabled = true;
                sizeOver.size = new ParticleSystem.MinMaxCurve(1f,
                    AnimationCurve.Linear(0f, 0.6f, 1f, 2.4f));
                var renderer = go.GetComponent<ParticleSystemRenderer>();
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader != null && renderer != null)
                {
                    var mat = new Material(shader);
                    mat.SetTexture("_BaseMap", MakeDotTexture());
                    mat.SetColor("_BaseColor", new Color(0.75f, 0.8f, 0.85f, 1.0f));
                    // Transparent setup (2026-11-11 fix, same as
                    // the dust): normal alpha blending for steam,
                    // so the soft dot texture reads as mist puffs
                    // instead of solid squares.
                    mat.SetFloat("_Surface", 1f);
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.renderQueue = 3000;
                    renderer.material = mat;
                }
                _steamSystems.Add(ps);
                _steamBurstTimers.Add(0f);
            }
        }

        /// <summary>The boss is venting: the nearest room vent
        /// bursts in sympathy for the duration.</summary>
        public void BurstSteam(Vector3 worldPos, float duration)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _steamSystems.Count; i++)
            {
                float d = Vector3.Distance(worldPos, _steamSystems[i].transform.position);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            if (best >= 0) _steamBurstTimers[best] = duration;
        }

        public void SetPhase2(bool phase2) { _phase2 = phase2; }

        /// <summary>Apply the lair's ambient + fog, capturing the
        /// scene's current values first (Hide restores them).</summary>
        public void ApplyEnvironment()
        {
            if (!_captured)
            {
                _prevAmbientMode = RenderSettings.ambientMode;
                _prevSky = RenderSettings.ambientSkyColor;
                _prevEquator = RenderSettings.ambientEquatorColor;
                _prevGround = RenderSettings.ambientGroundColor;
                _prevFog = RenderSettings.fog;
                _prevFogColor = RenderSettings.fogColor;
                _prevFogMode = RenderSettings.fogMode;
                _prevFogDensity = RenderSettings.fogDensity;
                _prevReflectionMode = RenderSettings.defaultReflectionMode;
                // The customReflection GETTER throws an
                // ArgumentException when no cubemap is assigned
                // (the project's default Skybox mode) — guard the
                // read, or the whole capture (and every set after
                // it) dies on lair entry.
                _prevCustomReflection = null;
                try { _prevCustomReflection = RenderSettings.customReflection; }
                catch (System.ArgumentException) { _prevCustomReflection = null; }
                _prevReflectionIntensity = RenderSettings.reflectionIntensity;
                _captured = true;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // Colour grade (2026-11-11, toward the lair concept
            // art): space-blue sky, obsidian-purple ground and
            // fog, and slightly denser fog so the far walls fall
            // off into haze. The fight area stays readable via
            // the shaft spots, the hero key light and the rim
            // light, which are unchanged. Cinematic C4 deepens
            // the shadows further toward space-blue now that the
            // cavern is taller — the hero shaft carries the boss.
            // Lighting pass (2026-12-04): the Trilight roughly
            // doubles and the fog thins (0.0135 -> 0.0105) —
            // the tube-era values left the chamber's walls
            // living on near-black ambient 50+ units away
            // through fog that ate ~40% of them.
            RenderSettings.ambientSkyColor = new Color(0.21f, 0.24f, 0.46f);
            RenderSettings.ambientEquatorColor = new Color(0.09f, 0.11f, 0.22f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.04f, 0.09f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.038f, 0.042f, 0.115f);
            RenderSettings.fogDensity = 0.0105f;
            // V8: give the metallic floor (and the boss's
            // gunmetal) something to reflect — a generated
            // gradient cubemap: dark space-blue above, a
            // steel-blue horizon band (the chamber's glow —
            // warm amber in the tube era, shifted blue with
            // the chamber's motif in the 2026-12-04 lighting
            // pass), near-black below. Without an environment reflection a metal
            // surface in URP reflects almost nothing and reads
            // matte no matter how high the smoothness goes.
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflection = GetLairReflection();
            RenderSettings.reflectionIntensity = 1.50f;
            // Post-processing pass: on with the lair, off with
            // ReleaseEnvironment below.
            if (_postVolume != null) _postVolume.enabled = true;
        }

        private Cubemap GetLairReflection()
        {
            if (_lairReflection != null) return _lairReflection;
            const int S = 64;
            var cube = new Cubemap(S, TextureFormat.RGBA32, false);
            var cols = new Color[S * S];
            var top = new Color(0.05f, 0.06f, 0.16f);
            var horizon = new Color(0.45f, 0.55f, 0.80f);
            var bottom = new Color(0.02f, 0.02f, 0.03f);
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < S; y++)
                {
                    float v = y / (float)(S - 1);
                    Color c = v < 0.5f
                        ? Color.Lerp(bottom, horizon, Mathf.SmoothStep(0f, 1f, v * 2f))
                        : Color.Lerp(horizon, top, Mathf.SmoothStep(0f, 1f, (v - 0.5f) * 2f));
                    for (int x = 0; x < S; x++) cols[y * S + x] = c;
                }
                cube.SetPixels(cols, (CubemapFace)face);
            }
            cube.Apply();
            _lairReflection = cube;
            return cube;
        }

        public void ReleaseEnvironment()
        {
            // Off first, before the capture guard: disabling an
            // already-off volume is harmless, and the grade must
            // never leak into the base or map views.
            if (_postVolume != null) _postVolume.enabled = false;
            if (!_captured) return;
            RenderSettings.ambientMode = _prevAmbientMode;
            RenderSettings.ambientSkyColor = _prevSky;
            RenderSettings.ambientEquatorColor = _prevEquator;
            RenderSettings.ambientGroundColor = _prevGround;
            RenderSettings.fog = _prevFog;
            RenderSettings.fogColor = _prevFogColor;
            RenderSettings.fogMode = _prevFogMode;
            RenderSettings.fogDensity = _prevFogDensity;
            RenderSettings.defaultReflectionMode = _prevReflectionMode;
            if (_prevCustomReflection != null)
                RenderSettings.customReflection = _prevCustomReflection;
            RenderSettings.reflectionIntensity = _prevReflectionIntensity;
            _captured = false;
        }

        private void Update()
        {
            _time += Time.deltaTime;
            float speed = _phase2 ? 2.6f : 1.0f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * speed * Mathf.PI);
            for (int i = 0; i < _beaconLights.Count; i++)
            {
                float phase = i * 1.7f;
                float p = 0.5f + 0.5f * Mathf.Sin(_time * speed * Mathf.PI + phase);
                _beaconLights[i].intensity = Mathf.Lerp(0.6f, 2.2f, p);
                if (_phase2) _beaconLights[i].color = new Color(1.0f, 0.25f, 0.10f);
            }
            for (int i = 0; i < _beaconMaterials.Count; i++)
            {
                var mat = _beaconMaterials[i];
                if (mat == null) continue;
                float p = 0.5f + 0.5f * Mathf.Sin(_time * speed * Mathf.PI + i * 1.3f);
                Color baseColor = _phase2 ? new Color(1f, 0.2f, 0.08f) : _beaconBaseEmission[i];
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", baseColor * Mathf.Lerp(0.8f, 2.4f, p));
            }
            for (int i = 0; i < _steamSystems.Count; i++)
            {
                if (_steamBurstTimers[i] <= 0f) continue;
                _steamBurstTimers[i] -= Time.deltaTime;
                var emission = _steamSystems[i].emission;
                emission.rateOverTime = _steamBurstTimers[i] > 0f
                    ? _steamBurstRates[i] : _steamIdleRates[i];
            }
        }

        // A cone mesh (open, no caps) with v running 0 at the wide
        // base to 1 at the apex, for the gradient texture.
        private static GameObject MakeCone(float baseRadius, float height, int segments)
        {
            var mesh = new Mesh();
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = (i % segments) / (float)segments * Mathf.PI * 2f;
                // Base ring (v=0) then apex ring collapsed (v=1).
                verts.Add(new Vector3(Mathf.Cos(a) * baseRadius, -height * 0.5f, Mathf.Sin(a) * baseRadius));
                uvs.Add(new Vector2(0f, 0f));
                verts.Add(new Vector3(Mathf.Cos(a) * 0.6f, height * 0.5f, Mathf.Sin(a) * 0.6f));
                uvs.Add(new Vector2(0f, 1f));
            }
            for (int i = 0; i < segments; i++)
            {
                int b0 = i * 2, t0 = i * 2 + 1, b1 = i * 2 + 2, t1 = i * 2 + 3;
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(t0); tris.Add(t1); tris.Add(b1);
            }
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var go = new GameObject("Cone");
            go.AddComponent<MeshFilter>().mesh = mesh;
            go.AddComponent<MeshRenderer>();
            return go;
        }

        // Vertical gradient: bright at the top (v=1, the crack),
        // fading to clear at the floor — the fake light shaft.
        private static Texture2D MakeGradientTexture()
        {
            var tex = new Texture2D(1, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            {
                float t = y / 63f;
                float a = Mathf.Pow(t, 2.4f);
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        // Soft round sprite for particles.
        private static Texture2D MakeDotTexture()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 16f;
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
