using System;
using System.Collections.Generic;
using LunarDominion.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LunarDominion.UI
{
    /// <summary>Central lunar base scene, built from primitives only.
    /// Isometric-style camera, lunar ground, and one placeholder building
    /// per GDD building. Tapping a building opens the building panel.
    /// No rules live here.</summary>
    public class BaseView : MonoBehaviour
    {
        public event Action<BuildingDefinition> OnBuildingSelected;
        // Raised when a tap lands on the base but not on a building —
        // empty ground, or a ray that hits nothing at all.
        public event Action OnEmptyBaseTapped;

        private readonly Dictionary<BuildingId, GameObject> _buildingObjects = new Dictionary<BuildingId, GameObject>();
        private readonly Dictionary<BuildingId, Color> _baseColors = new Dictionary<BuildingId, Color>();
        // Blender-model buildings (Command Nexus, Hydroponics Dome, Alloy
        // Extractor, Helium-3 Harvester, Marine Foundry, Nova Arsenal,
        // Aegis Motor Pool and Research Lab — all eight buildings): the
        // renderers and each part's original colour, so Highlight() can
        // brighten/dim each part from its own colour instead of flattening
        // the whole model to one colour. Primitives keep the old path.
        private readonly Dictionary<BuildingId, List<Renderer>> _modelRenderers = new Dictionary<BuildingId, List<Renderer>>();
        private readonly Dictionary<Renderer, Color> _modelBaseColors = new Dictionary<Renderer, Color>();
        // Building ghosts (2026-11-28, Patrick): an unbuilt
        // building (level 0) renders as a translucent cyan
        // hologram — permanently, not just during the tour —
        // and resolves to its real materials the moment it is
        // built. The swap stores each renderer's original
        // shared materials and shadow mode, so Highlight's
        // colour bookkeeping (which lives on those material
        // instances) survives the round trip untouched.
        private Material _ghostMaterial;
        private readonly Dictionary<Renderer, Material[]> _ghostSavedMaterials = new Dictionary<Renderer, Material[]>();
        private readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> _ghostSavedShadows = new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
        private readonly HashSet<BuildingId> _ghostedBuildings = new HashSet<BuildingId>();
        // Horizon mountains (2026-11-09): the 13 HorizonA/B/C models
        // that frame the base view. Tracked so the Map tab can hide them
        // (they crowd the big map) while the Base tab keeps them.
        private readonly List<GameObject> _mountains = new List<GameObject>();
        private GameController _controller;
        // Rotated layout root (2026-11-06): buildings, wall and decor
        // are children of this object, so the whole base turns 45 degrees
        // while the ground plane and mountains stay unrotated.
        private GameObject _layoutRoot;
        // Base-only post grade (ACES + colour + bloom), enabled
        // only while the Base tab is open - see
        // BuildBasePostProcessing / SetVisible.
        private Volume _basePostVolume;
        // Base environment pieces the Map tab hides (see
        // SetEnvironmentVisible): the paved interior plane and
        // every wall piece. (The ground mesh is not among them —
        // since 2026-11-14 it never shows at all; see BuildGround.)
        private GameObject _pavedGo;
        private GameObject _terrainGo;
        private static TerrainData s_baseTerrainData;
        private readonly System.Collections.Generic.List<GameObject> _wallPieces =
            new System.Collections.Generic.List<GameObject>();
        // Reactor animation (2026-11-06): the Nexus FBX keeps the reactor
        // sphere and each containment ring as separate named objects, so
        // they can move independently. Collected after the model loads;
        // empty when the model is missing or is the primitive fallback.
        private Transform _reactorCore;
        private Vector3 _reactorCoreBaseScale = Vector3.one;
        private readonly List<Transform> _reactorRings = new List<Transform>();
        private readonly List<float> _reactorRingSpeeds = new List<float>();
        private float _reactorAnimTime;

        // Base ambient life (Patrick, 2026-11-20: "make the base
        // come alive"): the kit Nexus's radar dish sweeps and a
        // support vehicle works the road circuit. All driven from
        // AnimateBaseLife in Update; every piece no-ops when its
        // object is missing (primitive/FBX fallbacks). (A code-
        // built holo globe above the Nexus was tried the same day
        // and removed at Patrick's direction — it never read
        // right in the Bright Day scene.)
        private Transform _dishPivot;
        private Quaternion _dishBaseRot = Quaternion.identity;
        private GameObject _vehicle;
        private int _vehicleTarget;
        private Vector3 _vehicleFrom;
        private Vector3 _vehicleTo;
        private float _vehicleLegT;
        private float _vehicleLegDur = 1f;
        private float _vehicleDwell;
        private bool _vehicleIsKit;
        private readonly List<Transform> _vehicleWheels = new List<Transform>();
        private float _vehicleWheelRadius = 0.35f;
        private Vector3 _vehiclePrevPos;

        // Hospital alert (2026-11-09; light panel 2026-11-23,
        // Patrick — Open Issues item 20): the material of the roof
        // light panel built with the sign (EnsureHospitalSign).
        // UpdateHospitalAlert drives it: lit bright red and pulsing
        // while injured units are waiting to be healed, dark when
        // the Hospital is empty. The panel replaces the floating
        // red sphere the alert used to be.
        private Material _hospitalAlertMat;

        // Hospital sign (2026-11-21, Patrick; painted cross
        // 2026-11-23 — Open Issues item 19): the old Blender
        // hospital model carried red crosses; the Vol 2 kit room
        // does not, so the cross is code-built on the roof — a
        // white pad with the red cross painted flat on it — sized
        // and placed from the building's measured bounds, so it
        // fits whichever hospital visual is installed.
        private GameObject _hospitalSign;

        // Base camera pan (2026-11-09, expanded base): the base is now
        // wider than the screen, so the camera can be panned across it
        // — arrow keys on PC, touch/mouse drag on the phone (and in the
        // Editor). Same pattern as the Map view (ExteriorView): the pan
        // offset moves both the camera position and its look-at point,
        // so the 48.5-degree pitch never changes. Clamped so the camera
        // cannot leave the ground.
        private Vector3 _panOffset = Vector3.zero;
        // Tour camera glide (2026-11-29, Patrick): FocusBuilding
        // sets a pan target and Update eases the offset to it;
        // any manual pan (AddPan) cancels the glide.
        private Vector3 _panTarget = Vector3.zero;
        private bool _panGliding;
        private static readonly float PanSpeed = 40f; // units/second, arrow keys
        private static readonly float PanLimitX = 45f;
        private static readonly float PanLimitZ = 45f;
        private static readonly float DragTapThresholdPx = 15f; // below this, a press is a tap, not a drag
        // The Base camera sits at (23.2,43.5,23.2) on the x=z diagonal, so
        // screen-right is world (0.707,0,-0.707) and screen-up on the
        // ground is (-0.707,0,-0.707) — same as the Map camera.
        private static readonly Vector3 CamRight = new Vector3(0.7071f, 0f, -0.7071f);
        private static readonly Vector3 CamGroundForward = new Vector3(-0.7071f, 0f, -0.7071f);
        private static readonly Vector3 BaseCameraPosition = new Vector3(10f, 16f, 10f);
        // Base camera zoom (2026-11-18, Patrick: the player should be
        // able to scroll in and see the Command Center/Nexus detail —
        // this lifts the earlier deferral of player-controlled base
        // zoom at his direction). Same machinery as the Map view: the
        // wheel/pinch set a target distance and the current distance
        // eases toward it; pan and zoom stay independent (pan moves
        // the look-at point, zoom only changes the distance along the
        // fixed (10,16,10) direction, so panning never changes zoom).
        private const float CamDistDefault = 52f; // 2026-11-20, Patrick: pull the opening framing back until every building is in frame (was 40 from 2026-11-19, which still cropped the edge buildings; before that 21.35 = |(10,16,10)|, the tight Nexus framing)
        private const float CamDistMin = 7f;
        private const float CamDistMax = 64f;
        private const float NexusFocusDist = 30f; // tour focus distance for the Nexus (2026-11-29): close enough to read as "move to the Nexus" against the 52 full-base default
        private float _camDist = CamDistDefault;
        private float _camDistTarget = CamDistDefault;
        private float _pinchPrevDist = -1f;
        // Drag state: a press that moves past the threshold becomes a
        // drag (pan) and must NOT also fire as a tap on release.
        // True while the Base tab is the view on screen. Set by
        // SetVisible; Update() ignores keyboard/pointer input while
        // false (see the gate in Update).
        private bool _visible = true;

        /// <summary>Whether the Base tab is the one on
        /// screen (Tour 2's trigger reads it through the
        /// TutorialView's IsBaseOpen delegate).</summary>
        public bool IsVisible => _visible;
        private bool _pointerDown;
        private bool _isDrag;
        private Vector2 _pointerStartPos;
        private Vector2 _pointerLastPos;

        public void Build(GameController controller)
        {
            _controller = controller;
            // 2026-11-06: rotate the base 45 degrees so the wall perimeter
            // reads parallel to the screen's horizontal borders. The camera
            // sits at (23.2,43.5,23.2), so screen-right is world (0.707,0,-0.707);
            // a +45-degree Y rotation maps the layout's local X axis onto
            // screen-right and its local Z axis onto screen-depth, so the
            // wall's north/south edges run horizontal on screen and its
            // east/west edges run vertical. Buildings, wall and decor are
            // parented under this root (see ParentToLayout); the ground
            // plane and mountains are NOT rotated — the ground is a flat
            // plane that still covers the frame, and the mountains are the
            // horizon fixed to the far edges.
            _layoutRoot = new GameObject("BaseLayout");
            _layoutRoot.transform.position = Vector3.zero;
            _layoutRoot.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            BuildGroundAndCamera();
            BuildBuildings();
            BuildSupportVehicle();
            ApplyGhostStates();
        }

        private void BuildGroundAndCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                cam = camGo.AddComponent<Camera>();
                camGo.tag = "MainCamera";
            }
            // 2026-11-13 base redesign (Patrick's call: the concept
            // image's wider framing): camera (17, 31.9, 17), pitch
            // 53 degrees, over the 132x132 ground. Checked with real
            // camera math (60-degree vertical FOV, 16:9; the
            // projection was calibrated against the old layout,
            // reproducing Lab / Hospital at NDC x -0.947 / +0.947).
            // First cut (23.2, 43.5, 23.2) framed the whole 72x44
            // wall (corners at max |NDC x| 0.85); Patrick's Play
            // check read it as too far out, so the camera moved in
            // to distance 40 (from 54.5) at his direction — the wall
            // corners now crop out of frame (max |NDC x| ~1.16),
            // which he explicitly accepted ('don't worry about the
            // outside wall'); every building stays in frame
            // (max |NDC x| ~0.73).
            // 2026-11-14: after the hexagonal wall went in, that
            // same distance-40 framing fit the whole (narrower)
            // hexagon in frame and read as a far 'default view'.
            // A distance-31 pass (13.2, 24.8, 13.2) still read too
            // far in Patrick's Play check — and his video showed
            // why the framing he kept approving looked different:
            // ExteriorView still held a stale copy of the ORIGINAL
            // base camera (10, 16, 10) and reset the shared camera
            // to it every time the Map hid, so the 'correct' view
            // he saw after clicking away and back WAS (10, 16, 10),
            // while startup and the first drag used this view's own
            // newer values. That pose is now the real default here
            // (distance ~21.4, 48.5-degree pitch — the pre-redesign
            // prominence framing, over the new layout; the wall
            // crops out of frame, buildings and plaza large), and
            // ExteriorView's copy + reset are removed: this view is
            // the single owner of the base camera. Its
            // SetVisible(true) re-applies this pose (pan recentred)
            // so the Base tab always opens at this framing, and
            // panning moves camera and look-at together, so
            // scrolling can never change the zoom (a player zoom
            // control is a later feature, per Patrick).
            // 2026-11-19: player zoom shipped 2026-11-18; the
            // opening distance is now CamDistDefault at
            // Patrick's direction (his screenshot: the whole
            // 108x78 compound readable at load, north wall in
            // frame, Lab/Hospital just cropped at the edges).
            // 2026-11-20: 40 still cropped the edge buildings,
            // so the default pulled back to 52 (max 64).
            // The (10,16,10) direction and 48.5-degree pitch
            // are unchanged.
            // 2026-11-09 expanded base: the camera position is now
            // ApplyCamera() (base position + pan offset), so the player
            // can scroll across the wider base.
            ApplyCamera();
            // 2026-11-18 (Patrick): hazy-green horizon backdrop,
            // replacing the near-black space colour — the old
            // earth-like moon perimeter is retired (see the
            // BuildWall call site below).
            cam.backgroundColor = new Color(0.36f, 0.50f, 0.38f);
            cam.clearFlags = CameraClearFlags.SolidColor;

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            // 2026-11-09 lighting upgrade: brighter, slightly warm sun
            // (was 1.25 white) so the base reads vivid and the shadows
            // have definition, and a stronger cool fill (was 0.35) so
            // the faces turned away from the sun stay readable.
            light.intensity = 1.8f;
            light.color = new Color(1.0f, 0.96f, 0.88f);
            lightGo.transform.position = new Vector3(5f, 10f, 0f);
            lightGo.transform.LookAt(Vector3.zero);

            // Phase 5 fill light: a soft cool light from the opposite
            // side, so buildings are readable from the isometric camera
            // instead of having one fully dark face. Primitives only —
            // no final art, no new models.
            var fillGo = new GameObject("Fill Light");
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.35f;
            fill.color = new Color(0.8f, 0.85f, 1f);
            fillGo.transform.position = new Vector3(-5f, 8f, -5f);
            fillGo.transform.LookAt(Vector3.zero);

            // 2026-11-09 lighting upgrade: ambient + bloom.
            // Ambient: brighten the scene's trilight ambient (sky /
            // equator / ground) to a cool moonlight/earthshine so the
            // shadowed faces are lifted without going flat. The scene
            // (Main.unity) already uses Trilight ambient; these values
            // replace its dark defaults. (AmbientMode.Trilight, not
            // "Gradient" — Gradient is not an AmbientMode value;
            // Trilight is the sky/equator/ground mode.)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.30f, 0.33f, 0.40f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.24f, 0.29f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.13f, 0.16f);
            // Bloom: a global Volume with a Bloom override, so the
            // emissive materials (reactor rings, glowing windows,
            // hazard bars, bollard tips, snow caps) glow instead of
            // rendering as flat bright colour. The DefaultVolumeProfile
            // in the project already has a Bloom override but its
            // intensity is 0 (effectively off); this runtime Volume
            // (priority 10) overrides it. Threshold 0.9 keeps the
            // lit (non-emissive) surfaces from blooming — only the
            // emissive parts (strength 1.0-3.0 in HDR) exceed it.
            // Post-processing is enabled on the camera explicitly,
            // since the camera is created here in code.
            var camData = cam.GetUniversalAdditionalCameraData();
            if (camData != null) camData.renderPostProcessing = true;
            var bloomGo = new GameObject("Bloom Volume");
            var bloomVolume = bloomGo.AddComponent<Volume>();
            bloomVolume.isGlobal = true;
            bloomVolume.priority = 10f;
            var bloomProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = bloomProfile.Add<Bloom>();
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.9f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.5f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.7f;
            bloomVolume.profile = bloomProfile;
            BuildBasePostProcessing();

            // Ground 132 wide by 132 deep (2026-11-13 redesign;
            // was 56x48), so it runs past all four frame edges from
            // the (23.2, 43.5, 23.2) camera — the whole screen is
            // terrain, with no black bars around it. The wall sits
            // at layout x +/-36, z +/-22 and the mountains ring the
            // far edges, all on this ground.
            // 2026-11-07: the ground is the sculpted terrain mesh
            // (TerrainMesh.fbx), flat plane as fallback — see
            // BuildGround() below.
            BuildGround();

            // 2026-11-05: moon-like surface. The ground now has scattered
            // boulders. All decor is low, fixed-position (no randomness at
            // runtime), clear of every building, and has its collider
            // stripped so a tap ray can never be swallowed by a rock in
            // front of a building.
            // 2026-11-06 full-bleed: decor re-spread onto the 56x48
            // ground — two rocks inside the compound, eight more rocks
            // in the outer band between the wall and the ground edge, so
            // the wider ground does not read empty. Every item is clear
            // of every building (>= 0.6 edge gap, checked), clear of the
            // wall, and inside the ground edges. Positions are fixed (no
            // randomness at runtime), colliders stripped so a tap ray can
            // never be swallowed by a rock in front of a building.
            // 2026-11-06 rotation: the decor turns 45 degrees with the
            // layout root, so three outer rocks that would have landed
            // outside the ground or inside a mountain after the rotation
            // now sit in the +X/+Z outer band, clear of the wall,
            // buildings and mountains.
            // 2026-11-07: the flat tonal patch discs are removed — the
            // regolith texture now gives the ground its tonal variation,
            // and the flat circles read as stains on top of it. The
            // darker crater discs are removed too — the regolith texture
            // and the debris carry the ground detail now, and the flat
            // dark circles read the same way. The rocks stay.
            // 2026-11-13 redesign: two rocks on the plaza aprons
            // inside the wall, eight in the outer band beyond the
            // new wall (layout x +/-36, z +/-22) — the outer eight
            // have matching flat pads in BuildTerrain.py (world
            // conversions of these layout spots).
            // 2026-11-19 (Patrick): re-scattered inside the x1.5
            // compound (there is no ground outside the wall any
            // more, and one old rock sat on the new wall line).
            // Every position below was verified numerically:
            // >= 3 inside every wall edge, clear of every painted
            // road and every building plot.
            AddRock(new Vector3(-17f, 0f, 6f), 0.4f, new Color(0.35f, 0.37f, 0.41f));
            AddRock(new Vector3(17f, 0f, -6f), 0.45f, new Color(0.3f, 0.32f, 0.36f));
            AddRock(new Vector3(40f, 0f, 10f), 0.5f, new Color(0.38f, 0.4f, 0.44f));
            AddRock(new Vector3(20f, 0f, 26f), 0.45f, new Color(0.3f, 0.32f, 0.36f));
            AddRock(new Vector3(16f, 0f, 27f), 0.5f, new Color(0.35f, 0.37f, 0.41f));
            AddRock(new Vector3(44f, 0f, 14f), 0.4f, new Color(0.33f, 0.35f, 0.39f));
            AddRock(new Vector3(18f, 0f, -27f), 0.5f, new Color(0.38f, 0.4f, 0.44f));
            AddRock(new Vector3(8f, 0f, 31f), 0.45f, new Color(0.3f, 0.32f, 0.36f));
            AddRock(new Vector3(-20f, 0f, 28f), 0.5f, new Color(0.35f, 0.37f, 0.41f));
            AddRock(new Vector3(49f, 0f, -9f), 0.5f, new Color(0.33f, 0.35f, 0.39f));

            // 2026-11-07: Blender debris models (rubble / rocks /
            // shards), placed in world space like the ground plane.
            AddDebris();

            // 2026-11-07: Blender props, placed in world space
            // like the debris. The gate needs the wall gap (BuildWall).
            // (Roads removed 2026-11-09 — see AddProps.)
            AddProps();

            BuildWall();
            // 2026-11-18 (Patrick): the horizon composition is
            // retired — with no ground outside the wall, the
            // mountain ring read as floating rocks over the void,
            // and the banded planet belonged to the same old
            // earth-like moon concept. The horizon is the plain
            // hazy-green backdrop for now. BuildMountains() and
            // BuildAlienPlanet() stay in this file, uncalled, so
            // either can be restored with one line.
        }

        // 2026-11-06: planet-and-stars sky removed from the base view —
        // it is reserved for a future exterior view. The code lives in
        // git history (commits 69011168, 899f63a5).

        // Parent an object under the rotated layout root. SetParent with
        // worldPositionStays=false keeps the local transform, so callers
        // must set localPosition (not position) afterwards — setting
        // position would place the object in world space and undo the
        // rotation. The ground plane and mountains never call this.
        private void ParentToLayout(GameObject go)
        {
            go.transform.SetParent(_layoutRoot.transform, false);
        }

        // A single boulder, squashed slightly so it reads as a rock.
        private void AddRock(Vector3 pos, float size, Color color)
        {
            var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rock.name = "Rock";
            ParentToLayout(rock);
            rock.transform.localPosition = new Vector3(pos.x, size * 0.25f, pos.z);
            rock.transform.localScale = new Vector3(size, size * 0.6f, size * 0.85f);
            SetPrimitiveColor(rock.GetComponent<Renderer>(), color);
            StripCollider(rock);
        }

        // 2026-11-07: ground debris — Blender rubble/rock/shard models
        // (DebrisRubble / DebrisRocks / DebrisShards in Resources/Models/).
        // Placed in world space (like the ground plane, not under the
        // rotated layout root) at fixed positions checked against the
        // rotated building/wall/decor layout. No colliders and no tap
        // registration: debris is scenery, like the rocks. If an FBX
        // is missing, that spot stays empty — the ground texture and
        // the existing decor still show.
        private void AddDebris()
        {
            // 2026-11-19: re-scattered for the x1.5 compound —
            // world conversions of verified layout spots (four on
            // the plaza aprons, four filling the outer bands),
            // clear of the wall, roads and building plots.
            AddDebrisAt("Models/DebrisRubble", new Vector3(0.35f, 0f, -15.2f), 0f);
            AddDebrisAt("Models/DebrisRocks", new Vector3(-0.35f, 0f, 15.2f), 40f);
            AddDebrisAt("Models/DebrisShards", new Vector3(15.56f, 0f, -1.41f), 80f);
            AddDebrisAt("Models/DebrisRubble", new Vector3(-15.56f, 0f, 1.41f), 130f);
            AddDebrisAt("Models/DebrisRocks", new Vector3(-16.97f, 0f, 36.77f), 200f);
            AddDebrisAt("Models/DebrisShards", new Vector3(18.38f, 0f, -38.18f), 260f);
            AddDebrisAt("Models/DebrisRubble", new Vector3(15.56f, 0f, 26.87f), 310f);
            AddDebrisAt("Models/DebrisRubble", new Vector3(-13.44f, 0f, -27.58f), 25f);
        }

        private void AddDebrisAt(string resourcePath, Vector3 position, float rotationY)
        {
            GameObject prefab = null;
            try
            {
                prefab = Resources.Load<GameObject>(resourcePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Debris model failed to load (" + resourcePath + "): " + e.Message);
                return;
            }
            if (prefab == null) return;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "Debris";
                go.transform.position = position;
                go.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
                go.transform.localScale = Vector3.one;
                foreach (var collider in go.GetComponentsInChildren<Collider>())
                    Destroy(collider);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Debris model failed to place (" + resourcePath + "): " + e.Message);
                if (go != null) Destroy(go);
            }
        }

        // 2026-11-07: props — Blender prop models (PropSolarPanel /
        // PropCrates / PropStorageTank / PropRover / PropGate) in
        // Resources/Models/. Placed in world space (like the debris,
        // not under the rotated layout root) at fixed positions from
        // the layout plan. No colliders and no tap registration:
        // props are scenery. If an FBX is missing, that spot stays
        // empty. 2026-11-09 expanded base: props re-spread for the
        // 2.5x spread, clear of the buildings; the gate moves to the
        // new north wall gap (local (0,13.5) -> world (9.55,9.55)).
        // 2026-11-09: the ROADS are gone (removed at Patrick's
        // request — the black low-res road ring/spine/spur clashed
        // with the new paved interior, and the painted walkways in
        // the paving already connect the buildings; the outer wall
        // is the boundary now). Only the props remain.
        private void AddProps()
        {
            // Props, re-spread for the redesigned base (world
            // space, clear of the buildings and roads).
            // 2026-11-13 redesign: props re-spread for the new
            // layout (world conversions of layout spots on the
            // aprons, clear of the roads and buildings); the gate
            // moves to the new EAST wall gap (layout (36, 0) ->
            // world (25.46, -25.46)), rotated to span the gap.
            // 2026-11-19: re-spread for the x1.5 compound (world
            // conversions of verified layout spots), and the gate
            // moves to the NEW east wall gap — layout (54, 0) ->
            // world (38.18, -38.18); it had been stranded at the
            // old wall line, mid-compound on the main street.
            AddSceneryAt("Models/PropSolarPanel", new Vector3(-5.66f, 0f, 19.8f), 30f, "Prop");
            AddSceneryAt("Models/PropSolarPanel", new Vector3(5.66f, 0f, -19.8f), -20f, "Prop");
            AddSceneryAt("Models/PropSolarPanel", new Vector3(22.63f, 0f, -8.49f), -30f, "Prop");
            AddSceneryAt("Models/PropCrates", new Vector3(20.51f, 0f, -14.85f), 15f, "Prop");
            AddSceneryAt("Models/PropCrates", new Vector3(-20.51f, 0f, 14.85f), 70f, "Prop");
            AddSceneryAt("Models/PropStorageTank", new Vector3(-15.91f, 0f, 22.27f), 0f, "Prop");
            AddSceneryAt("Models/PropStorageTank", new Vector3(15.91f, 0f, -22.27f), 0f, "Prop");
            AddSceneryAt("Models/PropRover", new Vector3(-9.55f, 0f, 4.6f), -45f, "Prop");
            AddSceneryAt("Models/PropGate", new Vector3(38.18f, 0f, -38.18f), -45f, "Prop");
            // PropShip (the Vol 2 Spaceship_01 fighter) is NOT
            // placed for now: it sat outside the gate 2026-11-20
            // and Patrick pulled it the same day. Future plan,
            // recorded in Open Issues: it returns INSIDE the base
            // on its own dedicated platform. The prefab stays in
            // Resources/Models, ready for that build.
        }

        private void AddSceneryAt(string resourcePath, Vector3 position, float rotationY, string name)
        {
            GameObject prefab = null;
            try
            {
                prefab = Resources.Load<GameObject>(resourcePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Scenery model failed to load (" + resourcePath + "): " + e.Message);
                return;
            }
            if (prefab == null) return;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = name;
                go.transform.position = position;
                go.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
                go.transform.localScale = Vector3.one;
                foreach (var collider in go.GetComponentsInChildren<Collider>())
                    Destroy(collider);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Scenery model failed to place (" + resourcePath + "): " + e.Message);
                if (go != null) Destroy(go);
            }
        }

        // Route 2 (2026-11-27): build the base's Unity Terrain
        // (BaseTerrainBuilder's data) in WORLD space — a Terrain
        // cannot live under the 45-degree layout root, so it is
        // unparented and toggled by SetEnvironmentVisible like
        // the paved floor it replaces. No TerrainCollider: the
        // old grounds had none either, and a collider would
        // swallow building taps. Returns false when the data is
        // missing so BuildGround falls back to the legacy floor.
        private bool TryBuildBaseTerrain()
        {
            TerrainData data = null;
            Material mat = null;
            try
            {
                data = Resources.Load<TerrainData>("Terrain/BaseTerrain");
                mat = Resources.Load<Material>("Terrain/BaseTerrainMat");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Base terrain failed to load: " + e.Message);
            }
            if (data == null) return false;

            var go = new GameObject("BaseTerrain");
            go.transform.position = new Vector3(-256f, 0f, -256f);
            var terrain = go.AddComponent<Terrain>();
            terrain.terrainData = data;
            if (mat != null) terrain.materialTemplate = mat;
            _terrainGo = go;
            s_baseTerrainData = data;
            return true;
        }

        /// <summary>Height of the base terrain at a world
        /// position (0 on the building pad and wherever the
        /// terrain data is absent). Mirrors ExteriorView's
        /// TerrainHeight for the base's own ground.</summary>
        public static float BaseGroundHeight(float worldX, float worldZ)
        {
            var data = s_baseTerrainData;
            if (data == null) return 0f;
            float u = Mathf.Clamp01((worldX + 256f) / 512f);
            float v = Mathf.Clamp01((worldZ + 256f) / 512f);
            return data.GetInterpolatedHeight(u, v);
        }

        // 2026-11-07: sculpted terrain — a Blender heightfield mesh
        // (TerrainMesh.fbx in Resources/Models/) that replaces the
        // flat ground plane. Flat (height 0) inside the wall, gentle
        // dunes outside, rising toward the mountains. Its planar UVs
        // span 0-1 across the 56x48, so the regolith texture tiles
        // exactly as on the flat plane (8,7) — but the FBX material's
        // own tiling is (1,1), so the code must set (8,7) here or the
        // texture would stretch across the whole ground instead of
        // tiling. If the FBX is missing, the flat plane below is the
        // fallback, so the game still works. The mesh has no collider
        // (like the debris and roads) — taps on it hit nothing, which
        // the tap logic already treats as an empty tap.
        private void BuildGround()
        {
            // Route 2 (2026-11-27): the Unity Terrain built by
            // BaseTerrainBuilder is the base floor when its data
            // loads — it replaces the paved hex below (the old
            // LunarGround has been inactive since 2026-11-14).
            // The terrain assets are untracked binaries like the
            // exterior's, so a checkout without them falls back
            // to the legacy ground + paving exactly as before;
            // the legacy path retires only after the new floor
            // passes Patrick's Play checks.
            if (TryBuildBaseTerrain()) return;

            GameObject terrainPrefab = null;
            try
            {
                terrainPrefab = Resources.Load<GameObject>("Models/TerrainMesh");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Terrain mesh failed to load (Models/TerrainMesh): " + e.Message);
            }

            Renderer groundRenderer;
            if (terrainPrefab != null)
            {
                var terrain = Instantiate(terrainPrefab);
                terrain.name = "LunarGround";
                // Moon sand removed from the base (2026-11-14,
                // Patrick): the terrain never shows in the base
                // view — the compound sits on the black paving
                // over the dark backdrop. (The Map tab has its own
                // exterior terrain; this mesh was only ever the
                // base's own ground.)
                terrain.SetActive(false);
                terrain.transform.position = Vector3.zero;
                // Do NOT set the rotation here. The FBX carries a -90 deg X
                // axis conversion (Blender Z-up to Unity Y-up). When the
                // import's "Bake Axis Conversion" is off, that conversion
                // lives on this object's transform; forcing identity here
                // strips it and the flat heightfield renders as a 48-tall
                // vertical slab that blocks the camera's view of the base.
                // Leaving the imported rotation alone is correct whether
                // Bake is on (rotation already baked into the vertices,
                // transform is identity) or off (transform carries -90 X).
                terrain.transform.localScale = Vector3.one;
                groundRenderer = terrain.GetComponentInChildren<Renderer>();
            }
            else
            {
                // Flat-plane fallback (the pre-terrain ground).
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "LunarGround";
                ground.SetActive(false); // moon sand removed — see above
                ground.transform.localScale = new Vector3(13.2f, 1f, 13.2f);
                SetPrimitiveColor(ground.GetComponent<Renderer>(), new Color(0.27f, 0.29f, 0.33f));
                groundRenderer = ground.GetComponent<Renderer>();
            }

            // Regolith texture (GroundRegolith.png in
            // Resources/Textures/). If it loads, it replaces the flat
            // colour. The material colour was white while the PNG
            // carried the full colour; since 2026-11-27 it is the
            // dirt-darkening tint below (Patrick's reference: the
            // ground reads a deeper warm brown-grey), applied to
            // both ground materials so the dirt inside and outside
            // the walls darkens together. Tiled (19,19) across
            // the 132x132 ground (2026-11-13; was (8,7) across
            // 56x48 — same texel density), Wrap Mode Repeat. If the
            // PNG is missing,
            // the flat colour above stays (plane) or the FBX material
            // keeps its own texture reference (terrain).
            var regolith = Resources.Load<Texture2D>("Textures/GroundRegolith");
            if (regolith != null && groundRenderer != null)
            {
                regolith.wrapMode = TextureWrapMode.Repeat;
                groundRenderer.material.mainTexture = regolith;
                groundRenderer.material.mainTextureScale = new Vector2(19f, 19f);
                groundRenderer.material.color = new Color(0.60f, 0.56f, 0.52f);
            }
            // Ground normal map (GroundRegolith_Normal.png in
            // Resources/Textures/, from BuildGroundTextureV2.py). Same
            // (19,19) tiling as the colour texture so the relief stays
            // in register with the pebbles/pocks. URP Lit reads it
            // from _BumpMap. The PNG must be imported as Texture Type
            // "Normal Map" in Unity or it unpacks wrong. If the PNG
            // is missing (v1 ground), the ground just stays flat —
            // the colour texture above still applies.
            var regolithNormal = Resources.Load<Texture2D>("Textures/GroundRegolith_Normal");
            if (regolithNormal != null && groundRenderer != null)
            {
                regolithNormal.wrapMode = TextureWrapMode.Repeat;
                groundRenderer.material.SetTexture("_BumpMap", regolithNormal);
                groundRenderer.material.SetTextureScale("_BumpMap", new Vector2(19f, 19f));
            }
            BuildPavedInterior();
        }

        // Paved interior: the ground inside the base walls is a
        // paved spaceport floor (concrete plates, Nexus plaza, a
        // painted road network, gate hazard stripes), while the
        // ground outside the walls stays the normal moon regolith.
        // A flat plane (48x27 originally; 69x42 since the 2026-11-13
        // redesign), child of the layout root (so it rotates with
        // the base), at local y 0.02 — just above the terrain's flat
        // interior, so it covers the regolith inside the walls without
        // z-fighting. The paved texture (GroundPaved.png, from
        // BuildGroundPaved.py) is one tile stretched across the whole
        // interior, with the markings positioned to line up with the
        // building spots. The normal map (GroundPaved_Normal.png)
        // gives the plate seams real relief. If either PNG is missing
        // the interior just stays regolith — no error, no crash.
        // No collider: the plane is visual only; taps go to buildings.
        private void BuildPavedInterior()
        {
            Texture2D paved = null;
            try
            {
                paved = Resources.Load<Texture2D>("Textures/GroundPaved");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Paved interior texture failed to load (Textures/GroundPaved): " + e.Message);
                return;
            }
            if (paved == null) return;
            // Clamp, don't wrap: the hexagonal paving mesh's UVs run
            // past the texture's z edges at the hexagon's north /
            // south points, and clamping stretches the black edge
            // rows there instead of wrapping road texels in.
            paved.wrapMode = TextureWrapMode.Clamp;
            try
            {
                var plane = new GameObject("PavedInterior");
                _pavedGo = plane;
                plane.transform.SetParent(_layoutRoot.transform, false);
                plane.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                // 2026-11-14: the paving is a hexagonal mesh now,
                // matching the hexagonal wall (BuildWall) — the old
                // rectangular plane's corners would poke outside the
                // wall's diagonal sides. The hexagon is the wall
                // hexagon scaled out by 1.04 (a small apron past the
                // wall's outer face). UVs keep the layout-space
                // mapping the scaled plane produced (u = (lx + 34.5)
                // / 69, v = (lz + 21) / 42), so the painted roads,
                // plaza and hazard panel land exactly where they
                // did. Normals are set to up by hand (the floor is
                // flat) and the material is set double-sided below,
                // so the fan's winding cannot hide or darken it.
                var corners = new[]
                {
                    new Vector2(54f, 19.5f), new Vector2(0f, 39f),
                    new Vector2(-54f, 19.5f), new Vector2(-54f, -23f),
                    new Vector2(0f, -46f), new Vector2(54f, -23f),
                };
                var verts = new Vector3[7];
                var uvs = new Vector2[7];
                var normals = new Vector3[7];
                verts[0] = Vector3.zero;
                uvs[0] = new Vector2(0.5f, 0.5f);
                normals[0] = Vector3.up;
                for (int i = 0; i < 6; i++)
                {
                    var c = corners[i] * 1.04f;
                    verts[i + 1] = new Vector3(c.x, 0f, c.y);
                    uvs[i + 1] = new Vector2((c.x + 51.75f) / 103.5f, (c.y + 31.5f) / 63f);
                    normals[i + 1] = Vector3.up;
                }
                var tris = new int[18];
                for (int i = 0; i < 6; i++)
                {
                    tris[i * 3] = 0;
                    tris[i * 3 + 1] = i + 1;
                    tris[i * 3 + 2] = (i + 1) % 6 + 1;
                }
                var mesh = new Mesh { name = "PavedInteriorMesh" };
                mesh.vertices = verts;
                mesh.uv = uvs;
                mesh.normals = normals;
                mesh.triangles = tris;
                plane.AddComponent<MeshFilter>().mesh = mesh;
                var rend = plane.AddComponent<MeshRenderer>();
                // Explicit URP Lit material (2026-11-10, phone magenta
                // fix): a fresh renderer's default material
                // uses the Standard shader, which renders magenta in a
                // URP build (the phone) even though it looks fine in
                // the Editor. SetPrimitiveColor creates the URP Lit
                // material (same as the ground plane above and the
                // march marker), then the texture goes on that material.
                // White so the paving shows at full brightness.
                SetPrimitiveColor(rend, Color.white);
                // URP Lit, texture as _BaseMap. One tile across the
                // whole plane (no repeat): the markings are
                // positioned, not tiled. The material colour is the
                // dirt-darkening tint (2026-11-27, matching the
                // regolith outside): the diffuse - sand and painted
                // roads alike - goes deeper, while the emission
                // markings ride on their own map and stay bright.
                rend.material.mainTexture = paved;
                rend.material.mainTextureScale = Vector2.one;
                rend.material.color = new Color(0.60f, 0.56f, 0.52f);
                var pavedNormal = Resources.Load<Texture2D>("Textures/GroundPaved_Normal");
                if (pavedNormal != null)
                {
                    rend.material.SetTexture("_BumpMap", pavedNormal);
                    rend.material.SetTextureScale("_BumpMap", Vector2.one);
                }
                // Jet-black glass pass (2026-11-14, Patrick's trial):
                // a separate emission texture carries the glowing
                // markings — cyan road-edge strips, amber dashes,
                // plaza rings, and clusters of illuminated streaks
                // in the open areas — while the diffuse stays jet
                // black, and the surface goes glossy (smoothness
                // 0.55, a touch of metalness) so the plates throw a
                // sheen under the sun. (Tuned down in steps from
                // 0.9: Patrick's Play checks showed the sun's
                // specular as a bright wash travelling with the pan;
                // 0.75 spread it rather than dimming it, so 0.55
                // keeps just a dim sheen.) Emission is optional: without
                // the PNG the floor is plain glossy black.
                var pavedEmission = Resources.Load<Texture2D>("Textures/GroundPaved_Emission");
                if (pavedEmission != null)
                {
                    pavedEmission.wrapMode = TextureWrapMode.Clamp;
                    rend.material.SetTexture("_EmissionMap", pavedEmission);
                    rend.material.SetTextureScale("_EmissionMap", Vector2.one);
                    rend.material.SetColor("_EmissionColor", Color.white);
                    rend.material.EnableKeyword("_EMISSION");
                }
                // Matte since the 2026-11-18 sand floor
                // (Option C): dry regolith takes almost no
                // sheen — the 0.55 / 0.1 values were tuned for
                // the jet-black glass pass this replaced.
                rend.material.SetFloat("_Smoothness", 0.15f);
                rend.material.SetFloat("_Metallic", 0.0f);
                // Double-sided (URP Lit _Cull = Off): the
                // hand-built fan's winding is not relied on.
                rend.material.SetInt("_Cull", 0);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Paved interior failed to place: " + e.Message);
            }
        }

        // Perimeter wall palette (2026-11-14 hexagonal rebuild).
        private static readonly Color WallBaseColor = new Color(0.32f, 0.35f, 0.42f);
        private static readonly Color WallBandColor = new Color(0.27f, 0.30f, 0.37f);
        private static readonly Color WallTowerColor = new Color(0.25f, 0.28f, 0.36f);
        private static readonly Color WallCapColor = new Color(0.30f, 0.33f, 0.40f);
        private static readonly Color WallStripColor = new Color(0.38f, 0.85f, 1.0f);
        private static readonly Color LampHeadColor = new Color(1.0f, 0.93f, 0.80f);
        private static readonly Color LampPostColor = new Color(0.16f, 0.17f, 0.20f);

        // Perimeter wall around the building area.
        // 2026-11-14 (Patrick: "the square wall is not realistic in
        // this setting"): the perimeter is a HEXAGON — flat east /
        // west sides at x +/-36 spanning z -13..13 (so the gate and
        // the main street stay exactly where the 2026-11-13 redesign
        // put them) and points north / south at z +/-26, joined by
        // four diagonal sides. The diagonals clear the corner
        // buildings: at layout x +/-21 the diagonal line sits at
        // |z| 18.4, the buildings at (+/-21, +/-14). Each run is
        // built in three stepped layers for depth (see AddWallRun),
        // with a tower + glowing beacon at each of the six vertices
        // and lamp posts inside the wall (two flanking the gate).
        // Before this the wall was a rectangle x +/-36, z +/-22 of
        // single 0.35-thick boxes with a cyan strip.
        // No colliders, same as the decor, so taps are never swallowed.
        private void BuildWall()
        {
            // The east side is split into two runs for the 3.4-wide
            // gate gap at local z 0. (Hexagon growth, 2026-11-18:
            // x1.25 first, then x1.5 the same night at Patrick's
            // call — vertices (+/-54, +/-19.5), (0, +/-39).
            // South side grown again 2026-11-26 at Patrick's
            // call, to move the military row off the ring road:
            // south corners (+/-54, -23), south vertex (0, -46);
            // the north side is unchanged.)
            // 2026-11-19 (Patrick): the perimeter is built from
            // the Vol 2 kit piece saved as Models/WallKit when it
            // is installed (local-only asset); without it, the
            // stepped box runs below build exactly as before.
            bool kitWall = TryBuildKitWall();
            if (!kitWall)
            {
                AddWallRun(54f, -23f, 54f, -1.7f);
                AddWallRun(54f, 1.7f, 54f, 19.5f);
                AddWallRun(54f, 19.5f, 0f, 39f);
                AddWallRun(0f, 39f, -54f, 19.5f);
                AddWallRun(-54f, 19.5f, -54f, -23f);
                AddWallRun(-54f, -23f, 0f, -46f);
                AddWallRun(0f, -46f, 54f, -23f);
            }

            // Vertex towers, each capped and topped with a glowing
            // cyan beacon.
            foreach (var v in new[]
            {
                new Vector2(54f, 19.5f), new Vector2(0f, 39f),
                new Vector2(-54f, 19.5f), new Vector2(-54f, -23f),
                new Vector2(0f, -46f), new Vector2(54f, -23f),
            })
            {
                AddWallBox(new Vector3(v.x, 1.3f, v.y), new Vector3(2.2f, 2.6f, 2.2f), WallTowerColor);
                AddWallBox(new Vector3(v.x, 2.75f, v.y), new Vector3(2.7f, 0.3f, 2.7f), WallCapColor);
                AddWallBox(new Vector3(v.x, 3.05f, v.y), new Vector3(0.5f, 0.3f, 0.5f), WallStripColor);
            }

            // Lamp posts inside the wall: one at each side's
            // midpoint, and one in each east half-run so two lamps
            // flank the gate.
            AddLampForRun(54f, -23f, 54f, -1.7f);
            AddLampForRun(54f, 1.7f, 54f, 19.5f);
            AddLampForRun(54f, 19.5f, 0f, 39f);
            AddLampForRun(0f, 39f, -54f, 19.5f);
            AddLampForRun(-54f, 19.5f, -54f, -23f);
            AddLampForRun(-54f, -23f, 0f, -46f);
            AddLampForRun(0f, -46f, 54f, -23f);
        }

        // Kit wall widening across the run (see AddKitWallPiece).
        private const float KitWallThickness = 1.5f;

        // The kit perimeter (2026-11-19, Patrick): tiles the
        // WallKit piece (Vol 2 Wall_Separator_01 — a hollow trough,
        // measured at runtime) along the seven wall runs. Each
        // segment is TWO pieces: one upright, one rotated 180
        // degrees about its long axis and seated mouth-to-mouth
        // on the first, closing the pair into a solid beam with
        // the slatted detail on both faces. The segment count per
        // run rounds to the piece's measured length; the small
        // remainder is absorbed by scaling each segment along the
        // run only. Returns false (and the box wall builds) when
        // the prefab is missing or has no meshes.
        private bool TryBuildKitWall()
        {
            var prefab = Resources.Load<GameObject>("Models/WallKit");
            if (prefab == null) return false;

            // Measure one probe instance in its own space: the
            // matrix product cancels the world frame, exactly as
            // in the building kits.
            var probe = Instantiate(prefab);
            probe.transform.SetParent(_layoutRoot.transform, false);
            probe.transform.localPosition = Vector3.zero;
            probe.transform.localRotation = Quaternion.identity;
            probe.transform.localScale = Vector3.one;
            Bounds b;
            bool ok = TryMeasureBoundsIn(probe, probe.transform, out b);
            Destroy(probe);
            if (!ok) return false;

            bool alongX = b.size.x >= b.size.z;
            float segLen = alongX ? b.size.x : b.size.z;
            float pieceH = b.size.y;
            if (segLen < 0.5f || pieceH < 0.1f) return false;

            AddKitWallRun(prefab, alongX, segLen, pieceH, 54f, -23f, 54f, -1.7f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, 54f, 1.7f, 54f, 19.5f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, 54f, 19.5f, 0f, 39f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, 0f, 39f, -54f, 19.5f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, -54f, 19.5f, -54f, -23f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, -54f, -23f, 0f, -46f);
            AddKitWallRun(prefab, alongX, segLen, pieceH, 0f, -46f, 54f, -23f);
            return true;
        }

        // Mesh bounds of a whole hierarchy, expressed in the
        // given transform's local space.
        private static bool TryMeasureBoundsIn(GameObject go, Transform space, out Bounds bounds)
        {
            bounds = new Bounds();
            var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
            if (meshFilters.Length == 0) return false;
            var toSpace = space.worldToLocalMatrix;
            bool has = false;
            foreach (var mf in meshFilters)
            {
                if (mf.sharedMesh == null) continue;
                var m = toSpace * mf.transform.localToWorldMatrix;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? mb.min.x : mb.max.x,
                        (i & 2) == 0 ? mb.min.y : mb.max.y,
                        (i & 4) == 0 ? mb.min.z : mb.max.z);
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has)
                    {
                        bounds = new Bounds(p, Vector3.zero);
                        has = true;
                    }
                    else bounds.Encapsulate(p);
                }
            }
            return has;
        }

        // One kit wall run: segment holders along the run, each
        // holding the upright + flipped piece pair.
        private void AddKitWallRun(GameObject prefab, bool alongX, float segLen, float pieceH,
            float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float runLen = Mathf.Sqrt(dx * dx + dz * dz);
            int n = Mathf.Max(1, Mathf.RoundToInt(runLen / segLen));
            float stretch = (runLen / n) / segLen;
            // Holder +Z points along the run direction.
            float yaw = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n;
                var holder = new GameObject("WallKitSegment");
                _wallPieces.Add(holder);
                ParentToLayout(holder);
                holder.transform.localPosition = new Vector3(ax + dx * t, 0f, az + dz * t);
                holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                AddKitWallPiece(prefab, holder, alongX, stretch, false, 0f);
                AddKitWallPiece(prefab, holder, alongX, stretch, true, pieceH);
            }
        }

        // One WallKit piece inside a segment holder: its long
        // axis aligned to the holder's +Z, centred on the holder
        // origin, base seated at baseY (holder space). When
        // flipped, the piece is first rotated 180 degrees about
        // its own long axis (mouth down), so the pair closes
        // into a beam. The seat is computed from the piece's
        // measured bounds in holder space, so the prefab's own
        // pivot placement does not matter. The piece is widened
        // across the run by KitWallThickness (2026-11-19,
        // Patrick: the raw separator read too thin — the old box
        // wall's base was 1.7 thick, and 1.5x lands the kit beam
        // at about the same substance).
        private void AddKitWallPiece(GameObject prefab, GameObject holder, bool alongX,
            float stretch, bool flipped, float baseY)
        {
            var go = Instantiate(prefab);
            go.name = "WallKitPiece";
            go.transform.SetParent(holder.transform, false);

            // Strip kit lights and colliders, as in the building
            // kits (the light data component goes before its
            // Light — URP dependency).
            foreach (var light in go.GetComponentsInChildren<Light>(true))
            {
                var extra = light.GetComponent<UniversalAdditionalLightData>();
                if (extra != null) Destroy(extra);
                Destroy(light);
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                Destroy(col);

            var rot = Quaternion.identity;
            if (flipped)
                rot = Quaternion.AngleAxis(180f, alongX ? Vector3.right : Vector3.forward) * rot;
            if (alongX)
                rot = Quaternion.Euler(0f, -90f, 0f) * rot;
            go.transform.localRotation = rot;
            go.transform.localScale = alongX
                ? new Vector3(stretch, 1f, KitWallThickness)
                : new Vector3(KitWallThickness, 1f, stretch);
            go.transform.localPosition = Vector3.zero;

            Bounds hb;
            if (!TryMeasureBoundsIn(go, holder.transform, out hb))
            {
                Destroy(go);
                return;
            }
            go.transform.localPosition = new Vector3(
                -hb.center.x, baseY - hb.min.y, -hb.center.z);
        }

        // One hexagonal wall run from (ax, az) to (bx, bz), in
        // three stepped layers for depth: a thick base (1.7 thick,
        // 0.85 high), a recessed upper band (1.05 thick, 0.75 high)
        // and an overhanging cap (2.0 thick, 0.22 high — total wall
        // height 1.82), plus the cyan strip light along the crest
        // and buttresses standing proud of the outer face.
        private void AddWallRun(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            // Box local +X must align with the run direction; a
            // Unity Y-rotation maps +X to (cos, 0, -sin).
            float yaw = Mathf.Atan2(-dz, dx) * Mathf.Rad2Deg;
            var mid = new Vector3((ax + bx) * 0.5f, 0f, (az + bz) * 0.5f);
            AddWallBox(mid + new Vector3(0f, 0.425f, 0f), new Vector3(len, 0.85f, 1.7f), WallBaseColor, yaw);
            AddWallBox(mid + new Vector3(0f, 1.225f, 0f), new Vector3(len, 0.75f, 1.05f), WallBandColor, yaw);
            AddWallBox(mid + new Vector3(0f, 1.71f, 0f), new Vector3(len, 0.22f, 2.0f), WallCapColor, yaw);
            AddWallBox(mid + new Vector3(0f, 1.85f, 0f), new Vector3(len - 0.4f, 0.06f, 0.18f), WallStripColor, yaw);
            // Buttresses on the outer face, evenly spaced.
            var outward = new Vector3(-dz, 0f, dx).normalized;
            if (Vector3.Dot(outward, mid) < 0f) outward = -outward;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 12f));
            for (int i = 1; i <= n; i++)
            {
                float t = i / (n + 1f);
                var c = new Vector3(ax + dx * t, 0f, az + dz * t) + outward * 1.3f;
                AddWallBox(c + new Vector3(0f, 0.55f, 0f), new Vector3(1.1f, 1.1f, 1.5f), WallTowerColor, yaw);
            }
        }

        // A lamp post just inside a wall run, at the run's
        // midpoint: a slim dark post with a warm-white head — the
        // light structures on the wall (2026-11-14). It stands
        // 1.65 inside the wall centreline, clear of the roads (the
        // ring road's outer edge is 2.5+ from every wall line).
        private void AddLampForRun(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            var mid = new Vector3((ax + bx) * 0.5f, 0f, (az + bz) * 0.5f);
            var inward = new Vector3(-dz, 0f, dx).normalized;
            if (Vector3.Dot(inward, mid) > 0f) inward = -inward;
            var p = mid + inward * 1.65f;
            AddWallBox(new Vector3(p.x, 1.15f, p.z), new Vector3(0.16f, 2.3f, 0.16f), LampPostColor);
            AddWallBox(new Vector3(p.x, 2.38f, p.z), new Vector3(0.46f, 0.16f, 0.46f), LampHeadColor);
        }

        // One wall piece: a plain box, coloured, collider stripped.
        // Cubes are 1x1x1, so localScale is the world size.
        private void AddWallBox(Vector3 pos, Vector3 size, Color color)
        {
            AddWallBox(pos, size, color, 0f);
        }

        private void AddWallBox(Vector3 pos, Vector3 size, Color color, float yawDeg)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Wall";
            _wallPieces.Add(box);
            ParentToLayout(box);
            box.transform.localPosition = pos;
            box.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            box.transform.localScale = size;
            SetPrimitiveColor(box.GetComponent<Renderer>(), color);
            StripCollider(box);
        }

        // 2026-11-06 full-bleed: low-poly mountain ridge around the
        // far (-X and -Z) edges of the ground, outside the wall — the
        // lunar horizon that fills the top and side edges of the
        // frame. No colliders. The +X and +Z edges need no mountains:
        // the ground plane itself covers those frame edges from this
        // camera (checked: 0 uncovered boundary samples). Mountain
        // tops project to NDC y 0.85..1.18, so they rise behind the
        // top bar, as in the reference.
        // 2026-11-07: the stacked-cylinder primitives are replaced by
        // three detailed Blender mountains (MountainA "Broad Twin",
        // MountainB "Sharp Spire", MountainC "Craggy Dome" in
        // Resources/Models/), cycled A/B/C so no two adjacent spots
        // share a variant, each with its own Y rotation and a scale
        // that maps the nominal r3.5 / h7.0 model to the spot's
        // radius/height. Same 13 spots as before. If an FBX is
        // missing, that spot stays empty.
        private void BuildMountains()
        {
            // 2026-11-08 horizon models (hidden_files/mountains-horizon/):
            // the old MountainA/B/C were tall peaks (h 5.5-8.0) that
            // read as a ridgeline even in a ring. The new HorizonA/B/C
            // are LOW rugged ridges by design — 3-4 sub-peaks, wide,
            // h 2.80-3.60 at scale 1, wider than tall (ratio ~1.8).
            // Same 13-spot ring/bowl positions and rotations as the
            // redesign (MOUNTAINS-PLANET-REDESIGN.md), but wired to
            // the Horizon models. Scale divisors are the Horizon
            // nominal envelope (radius 2.5, height 4.0) — do NOT reuse
            // the old tall-mountain divisors (3.5 / 7.0). Y scale
            // tapers 1.00 (top-left) to 0.80 (right edge) so the
            // horizon stays low and the planet clears it. 13-spot
            // ring = 4,252 tris total.
            // 2026-11-08 refine (PLANET-REFINE.md): spots 1 and 3
            // are lowered (Y 1.00 -> 0.50 / 0.60) because their
            // peaks landed on the planet disc's visible cap and
            // split it — lowering them makes the arc continuous.
            // All other spots unchanged.
            AddMountain("Models/HorizonB", new Vector3(-60f, 0f, 26f), 20f, new Vector3(3.1f, 0.7f, 3.1f));
            AddMountain("Models/HorizonC", new Vector3(-55f, 0f, 39f), 310f, new Vector3(2.9f, 1.4f, 2.9f));
            AddMountain("Models/HorizonA", new Vector3(-52f, 0f, 13f), 140f, new Vector3(3.1f, 0.8f, 3.1f));
            AddMountain("Models/HorizonB", new Vector3(-55f, 0f, -10f), 260f, new Vector3(3.1f, 1.4f, 3.1f));
            AddMountain("Models/HorizonC", new Vector3(-49f, 0f, -34f), 90f, new Vector3(3.1f, 1.3f, 3.1f));
            AddMountain("Models/HorizonA", new Vector3(-36f, 0f, -52f), 200f, new Vector3(2.9f, 1.3f, 2.9f));
            AddMountain("Models/HorizonB", new Vector3(-13f, 0f, -60f), 170f, new Vector3(2.9f, 1.3f, 2.9f));
            AddMountain("Models/HorizonC", new Vector3(13f, 0f, -60f), 15f, new Vector3(2.9f, 1.3f, 2.9f));
            AddMountain("Models/HorizonA", new Vector3(34f, 0f, -52f), 230f, new Vector3(2.8f, 1.2f, 2.8f));
            AddMountain("Models/HorizonB", new Vector3(49f, 0f, -42f), 120f, new Vector3(2.8f, 1.2f, 2.8f));
            AddMountain("Models/HorizonC", new Vector3(60f, 0f, -21f), 45f, new Vector3(2.6f, 1.1f, 2.6f));
            AddMountain("Models/HorizonA", new Vector3(62f, 0f, 3f), 280f, new Vector3(2.6f, 1.1f, 2.6f));
            AddMountain("Models/HorizonB", new Vector3(-44f, 0f, 42f), 180f, new Vector3(2.8f, 1.3f, 2.8f));
        }

        private void AddMountain(string resourcePath, Vector3 position, float rotationY, Vector3 scale)
        {
            GameObject prefab = null;
            try
            {
                prefab = Resources.Load<GameObject>(resourcePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Mountain model failed to load (" + resourcePath + "): " + e.Message);
                return;
            }
            if (prefab == null) return;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "Mountain";
                go.transform.position = position;
                // Y rotation only, like the buildings/debris/roads: the
                // FBX import has Bake Axis Conversion on, so the -90 deg
                // X axis conversion is baked into the vertices and a Y
                // rotation here is safe. Do not force the rotation to
                // identity (terrain lesson, commit 4186124e).
                go.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
                go.transform.localScale = scale;
                foreach (var collider in go.GetComponentsInChildren<Collider>())
                    Destroy(collider);
                _mountains.Add(go);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Mountain model failed to place (" + resourcePath + "): " + e.Message);
                if (go != null) Destroy(go);
            }
        }

        // 2026-11-07: alien planet on the horizon — a large banded
        // world (AlienPlanet.fbx in Resources/Models/), low on the
        // -X/-Z horizon so only its top arc shows above the mountains.
        // Centre (-47, -20, -47), radius 26: the centre sits below
        // ground level on purpose — the camera looks down 48.5 deg,
        // so a planet centred on the true horizon would be out of
        // frame. No collider, untappable, no animation. If the FBX is
        // missing, no planet shows.
        // Do NOT set the rotation here: the FBX carries a -90 deg X
        // axis conversion, and the texture's poles are not rotation-
        // invariant — forcing identity while Bake Axis Conversion is
        // off would turn the bands vertical. Leaving the imported
        // rotation alone keeps the bands horizontal (terrain lesson,
        // commit 4186124e).
        private void BuildAlienPlanet()
        {
            GameObject prefab = null;
            try
            {
                prefab = Resources.Load<GameObject>("Models/AlienPlanet");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Alien planet failed to load (Models/AlienPlanet): " + e.Message);
                return;
            }
            if (prefab == null) return;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "AlienPlanet";
                // 2026-11-08 refine (PLANET-REFINE.md): V3 showed
                // only ~6% of the disc (a thin sliver). Refined:
                // planet moved further out and scaled DOWN to 0.70
                // (narrower disc, 15.6% wide) so more of it fits
                // the thin sky band — 21.5% visible, a broad
                // continuous banded arc, +53% visible pixels vs V3.
                // Camera then unchanged (10,16,10). NOTE 2026-11-13:
                // the base camera has since moved to (23.2,43.5,23.2)
                // for the layout redesign — this planet position was
                // tuned for the old framing and needs a Play re-check
                // against the new one (position left as-is for now).
                // Top edge y 15.7% — only ~5 px below the top bar,
                // check it clears in Play.
                go.transform.position = new Vector3(-170.6f, -70.0f, 7.9f);
                go.transform.localScale = Vector3.one * 0.7f;
                // 2026-11-07: assign the texture at runtime. The FBX
                // import never linked AlienPlanet.png to the material's
                // Base Map (the slot stays empty, and the embedded
                // material reads as read-only in the Inspector, so the
                // texture cannot be assigned by hand). Resources.Load
                // finds the PNG under Resources/Models/, and setting
                // _BaseMap on the instance material bypasses the
                // import entirely.
                // 2026-11-10 (phone magenta fix): the FBX's embedded
                // material can come in with a shader that renders
                // magenta in a URP build (the phone) even though it
                // looks fine in the Editor — same class as the
                // CreatePrimitive default-material bug (see
                // SetPrimitiveColor). Assign a fresh URP Lit material
                // first (the march-marker pattern), then the texture
                // on that material, so the planet uses the same
                // shader the buildings use.
                var planetRenderer = go.GetComponentInChildren<MeshRenderer>();
                if (planetRenderer != null)
                {
                    var lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (lit != null) planetRenderer.material = new Material(lit);
                    Texture2D planetTex = Resources.Load<Texture2D>("Models/AlienPlanet");
                    if (planetTex != null)
                        planetRenderer.material.SetTexture("_BaseMap", planetTex);
                    else
                        Debug.LogWarning("[BaseView] Alien planet texture not found (Models/AlienPlanet).");
                }
                foreach (var collider in go.GetComponentsInChildren<Collider>())
                    Destroy(collider);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Alien planet failed to place (Models/AlienPlanet): " + e.Message);
                if (go != null) Destroy(go);
            }
        }

        // Ground decor must never block a building tap: the tap raycast
        // takes the first hit, so decor colliders are removed on creation.
        // (The ground plane itself keeps its original collider.)
        private static void StripCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
        }

        private void BuildBuildings()
        {
            // Layout (2026-11-13 redesign): Nexus centre on its
            // plaza, the four production buildings at the ring-road
            // corners (+/-21, +/-14), He-3 / Aegis on the north /
            // south spines (0, +/-16), Lab / Hospital out on the
            // main street (+/-30, 0) — every building fronts the
            // road network painted in GroundPaved. Before that:
            // Nexus centre, generators top, barracks bottom — readable
            // from the isometric camera and tappable on a phone screen.
            // 2026-11-18 (Patrick): the whole layout grew for the
            // kit buildings — x1.25 first, then x1.5 the same night
            // (the Marine Foundry's long room still clipped the
            // diagonal wall at x1.25): corners (+/-31.5, +/-21),
            // spines (0, +/-24), Lab / Hospital (+/-45, 0), wall
            // hexagon (+/-54, +/-19.5) / (0, +/-39); the road
            // network in BuildGroundPavedSand.py grew with it.
            // 2026-11-05: positions tightened to 0.75x toward the centre so
            // the base fills the portrait frame better (was spread over 13
            // units wide with a lot of empty ground); ground plane and
            // craters shrunk to match. Building sizes unchanged.
            // 2026-11-06 landscape: spread horizontally again — X positions
            // x1.7 (Hydro/Alloy/Marine/Nova at +/-5.1, Lab at -8.3), Z
            // unchanged — so the wider base fills a 16:9 frame the way
            // high-quality games in the genre lay out. Worst
            // building-to-building edge gap is 1.7 (Nexus-Aegis); Lab
            // stays clear of Hydro/Marine (2.0). Ground widened to
            // 56x48 and the camera moved to (10,16,10) to match.
            // 2026-11-09 expanded base: positions x2.5 (Nexus 1.75x, so
            // it dominates) for room for realistic roads. The base is
            // now wider than the screen — the Base view pans (arrow
            // keys / drag), like the Map view. Ground stays 56x48; the
            // spread buildings still fit inside it.
            // Command Nexus: prefer the Scifi-Kit prefab (2026-11-18)
            // when Patrick has it installed, then the Blender FBX model
            // (2026-11-05), otherwise fall back to the old blue cylinder
            // so the base still builds when the files are missing.
            if (!TryAddKitNexus() && !TryAddModelNexus())
                AddBuilding(BuildingId.CommandNexus, new Vector3(0f, 0f, 0f), PrimitiveType.Cylinder, new Vector3(2f, 3f, 2f), new Color(0.15f, 0.35f, 0.75f), "Nexus");
            // Hydroponics: prefer the Vol 2 kit drum (2026-11-18)
            // when Patrick has it installed, then the Blender FBX
            // dome (2026-11-05), otherwise fall back to the old
            // green sphere so the base still builds when the files
            // are missing.
            if (!TryAddKitHydroponics() && !TryAddModelHydroponicsDome())
                AddBuilding(BuildingId.HydroponicsDome, new Vector3(-31.5f, 0f, 21f), PrimitiveType.Sphere, new Vector3(2f, 1.2f, 2f), new Color(0.25f, 0.75f, 0.35f), "Hydro");
            // Alloy Extractor: prefer the Vol 2 kit reactor
            // (2026-11-18) when Patrick has it installed, then the
            // Blender FBX model (2026-11-05), otherwise fall back
            // to the old grey cube so the base still builds when
            // the files are missing.
            if (!TryAddKitAlloy() && !TryAddModelAlloyExtractor())
                AddBuilding(BuildingId.AlloyExtractor, new Vector3(31.5f, 0f, 21f), PrimitiveType.Cube, new Vector3(1.8f, 1.6f, 1.8f), new Color(0.65f, 0.68f, 0.72f), "Alloy");
            // Helium-3 Harvester: prefer the Vol 2 kit tank
            // (2026-11-18) when Patrick has it installed, then the
            // Blender FBX model (2026-11-05), otherwise fall back
            // to the old cyan cylinder so the base still builds
            // when the files are missing.
            if (!TryAddKitHelium() && !TryAddModelHeliumHarvester())
                AddBuilding(BuildingId.HeliumHarvester, new Vector3(0f, 0f, 24f), PrimitiveType.Cylinder, new Vector3(1.4f, 2.4f, 1.4f), new Color(0.35f, 0.82f, 0.90f), "He-3");
            // Marine Foundry: prefer the Scifi-Kit prefab (2026-11-18,
            // Patrick's pick as the second kit conversion) when installed,
            // then the Blender model (2026-11-05), otherwise fall back to
            // the old green-grey cube so the base still builds when the
            // files are missing.
            if (!TryAddKitMarineFoundry() && !TryAddModelMarineFoundry())
                AddBuilding(BuildingId.MarineFoundry, new Vector3(-28.5f, 0f, -22f), PrimitiveType.Cube, new Vector3(2f, 1.4f, 2f), new Color(0.35f, 0.65f, 0.25f), "Marine");
            // Nova Arsenal: prefer the Scifi-Kit prefab (2026-11-18,
            // the kit's Room_Small_01 — a compact room whose central
            // chamber reads as a weapons core) when installed, then
            // the Blender model (2026-11-05), otherwise fall back to
            // the old red cube so the base still builds when the
            // model file is missing.
            if (!TryAddKitNovaArsenal() && !TryAddModelNovaArsenal())
                AddBuilding(BuildingId.NovaArsenal, new Vector3(28.5f, 0f, -22f), PrimitiveType.Cube, new Vector3(2f, 1.4f, 2f), new Color(0.85f, 0.35f, 0.20f), "Nova");
            // Aegis Motor Pool: prefer the Scifi-Kit prefab (2026-11-18,
            // Patrick re-picked the kit's Room_Large_02 complex for
            // Aegis over Nova — its open sprawl suits a motor pool)
            // when installed, then the Blender model (2026-11-05),
            // otherwise fall back to the old grey cube so the base
            // still builds when the model file is missing.
            if (!TryAddKitAegisMotorPool() && !TryAddModelAegisMotorPool())
                AddBuilding(BuildingId.AegisMotorPool, new Vector3(0f, 0f, -28f), PrimitiveType.Cube, new Vector3(2.4f, 1.2f, 2f), new Color(0.55f, 0.55f, 0.60f), "Aegis");
            // Research Lab: prefer the Vol 2 kit room (2026-11-18)
            // when Patrick has it installed, then the Blender FBX
            // model (2026-11-05), otherwise fall back to the old
            // purple cylinder so the base still builds when the
            // files are missing.
            // (2026-11-01 note: west side, clear of the other buildings,
            // so it stays tappable at phone size.)
            if (!TryAddKitLab() && !TryAddModelResearchLab())
                AddBuilding(BuildingId.ResearchLab, new Vector3(-45f, 0f, 0f), PrimitiveType.Cylinder, new Vector3(1.8f, 2.2f, 1.8f), new Color(0.55f, 0.30f, 0.85f), "Lab");
            // Hospital (2026-11-09): east side at (30, 0) since the
            // 2026-11-13 redesign (was (20.75, 0)), mirroring
            // the Research Lab on the west, clear of the other buildings
            // so it stays tappable at phone size. Use the FBX model if
            // it loads, otherwise fall back to a white cube so the base
            // still builds when the model file is missing (the Blender
            // model is built separately, like the other v5 buildings).
            if (!TryAddKitHospital() && !TryAddModelHospital())
                AddBuilding(BuildingId.Hospital, new Vector3(45f, 0f, 0f), PrimitiveType.Cube, new Vector3(2f, 1.8f, 2f), new Color(0.95f, 0.95f, 0.95f), "Hospital");
        }

        private void AddBuilding(BuildingId id, Vector3 pos, PrimitiveType shape, Vector3 scale, Color color, string shortName)
        {
            var go = GameObject.CreatePrimitive(shape);
            go.name = shortName + "Building";
            ParentToLayout(go);
            go.transform.localPosition = new Vector3(pos.x, scale.y / 2f, pos.z);
            go.transform.localScale = scale;
            SetPrimitiveColor(go.GetComponent<Renderer>(), color);
            _buildingObjects[id] = go;
            _baseColors[id] = color;

            // A small marker on top so the building reads at phone size.
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = shortName + "Marker";
            marker.transform.SetParent(go.transform, false);
            marker.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            marker.transform.localScale = new Vector3(0.30f, 0.30f, 0.30f);
            SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);
        }

        // Kit Nexus instance scale: native kit size (1.0) filled the
        // whole base camera view at the 2026-11-18 Play check; the
        // dial toured 0.25 (small), 0.5 and 0.75 before Patrick
        // halved the 0.75 to settle at 0.375; raised to 0.5 on
        // 2026-11-20 (Patrick: the Nexus should stand out as the
        // centrepiece). One-line tuning knob.
        private const float KitNexusScale = 0.5f;

        // Treatment dials for the kit Nexus: metalness and gloss
        // applied to the instanced kit materials at load. Silver era
        // (Patrick, 2026-11-18/20): metallic 0.75, smoothness 0.8,
        // the brightest, cleanest metal in the base. Blue experiment
        // (Patrick, 2026-11-26): the first look at metallic 0.9 with
        // a 0.75 tint blend crushed the Nexus to a dark navy slab -
        // corrected same night to metallic 0.8 and a 0.45 blend
        // toward a brighter blue, so the pale panels stay pale
        // (two-tone, like Patrick's reference image). Second
        // correction: the 0.45 blend still read powdery, so the
        // blend went to 0.6 toward a deeper blue and metallic
        // dropped to 0.6 - high metalness greys the tint, since
        // metal takes its colour from reflections, not the albedo.
        // Sharper-hue pass (Patrick, 2026-11-27, against a vivid
        // cobalt reference): metallic down to 0.35 and the blue
        // blend up to 0.8 toward (0.02, 0.25, 1.0) - saturation
        // carried by the albedo, gloss kept by smoothness 0.9.
        private const float KitNexusMetallic = 0.45f; // 2026-11-29: shinier for the burnt-orange pass (was 0.35; stay under ~0.6 or the metal greys the colour out)
        private const float KitNexusSmoothness = 0.95f; // 2026-11-29 (was 0.9)

        // Two-tone core fraction (Patrick, 2026-11-27): pieces
        // whose origin sits within this fraction of the assembly's
        // bounding-sphere radius from its centre get the white
        // treatment; the rest get the blue. His reference: white
        // hub, blue outskirts. One-line tuning knob.
        private const float KitNexusCoreFraction = 0.38f;

        // Kit Marine instance scale: 0.7 (Patrick, 2026-11-20).
        // The 2026-11-20 barracks assembly is built from Small
        // parts, so the shared 0.375 (calibrated on the Large
        // assemblies) read small at the Play check, and 0.5 still
        // read smaller than the Research Lab; Patrick: the Marine
        // building should be bigger than the Lab. Was 0.375 for
        // the Starter Room_Large_01 prefab. One-line tuning knob.
        private const float KitMarineScale = 0.7f;

        // Green treatment dials for the kit Marine (Patrick,
        // 2026-11-20: "greenish with a shine"): metalness and
        // gloss applied to the instanced kit materials at load.
        private const float KitMarineMetallic = 0.55f;
        private const float KitMarineSmoothness = 0.85f;

        // Kit Aegis instance scale: 0.5 for the 2026-11-20 Vol 2
        // rebuild (Circular_Room_01 drum + one corridor connector
        // + the Big_Turn T crossbar as the front). Was 0.25 for
        // the lost Starter Room_Large_02 prefab. One-line tuning
        // knob.
        private const float KitAegisScale = 0.5f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitAegisMetallic = 0.55f;
        private const float KitAegisSmoothness = 0.85f;

        // Kit Nova instance scale: the shared 0.375 (Room_Small_01
        // is a compact assembly). One-line tuning knob.
        // 0.375 was the Starter Room_Small_01. Patrick's Vol 2
        // room (2026-11-20) is a Small-family piece like the Lab's,
        // so it starts at the Lab's end of the dial; the Play
        // check judges it against the Marine across the street.
        private const float KitNovaScale = 0.9f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitNovaMetallic = 0.6f;
        private const float KitNovaSmoothness = 0.8f;

        // Kit Hospital instance scale: 0.75, double the shared
        // 0.375 — at 0.375 the hand-built 6x12 flat-stack read
        // dwarfed next to the kit room assemblies (Patrick,
        // 2026-11-18). One-line tuning knob.
        private const float KitHospitalScale = 0.75f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitHospitalMetallic = 0.4f;
        private const float KitHospitalSmoothness = 0.85f;

        // Kit Hydroponics instance scale: the Vol 2 Circular_Room_01
        // drum is natively ~12 units across and ~10 tall (measured
        // against the KitTest grid, 2026-11-18). Play checks at
        // 0.625 and then 0.5 both read too big — the drum's height
        // crowds its neighbours — so Patrick settled the shared
        // kit scale 0.375 (~4.5 across) the same evening. One-line
        // tuning knob.
        private const float KitHydroponicsScale = 0.375f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitHydroponicsMetallic = 0.4f;
        private const float KitHydroponicsSmoothness = 0.8f;

        // Kit Helium instance scale: the Vol 2 Pillar_Tank_01 silo
        // is natively ~6.5 units across its feet and ~8 tall
        // (measured against the KitTest grid, 2026-11-18), but the
        // tank BODY is much narrower than the feet spread, so at
        // the first-wired 0.625 it read dwarfed next to the Hydro
        // drum; Patrick settled full native 1.0 the same evening.
        // One-line tuning knob.
        private const float KitHeliumScale = 1.0f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitHeliumMetallic = 0.55f;
        private const float KitHeliumSmoothness = 0.85f;

        // Kit Alloy instance scale (NON-uniform): the Vol 2
        // Geo_Reactor_01 processing tower is natively ~2 units
        // wide and ~5.5 tall (measured in its prefab view,
        // 2026-11-18). Dialled 1.5 -> 1.1 -> 0.44 uniform across
        // the evening's Play checks: its glass chamber barely
        // renders against the dark base, so at large scales the
        // tower read as two separate stacked units, while 0.44
        // uniform was simply too small. Patrick's settle: widen
        // the footprint to 0.8 and keep the height at 0.55 (25%
        // taller than the 0.44 pass) — ~1.6 across, ~3.0 tall.
        // One-line tuning knobs.
        private const float KitAlloyScaleXZ = 0.8f;
        private const float KitAlloyScaleY = 0.55f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitAlloyMetallic = 0.6f;
        private const float KitAlloySmoothness = 0.85f;

        // Kit Lab instance scale: the Vol 2 Room_Small_2_Window_01
        // is natively SMALLER than its sibling rooms (~6.5 across
        // against Room_Small_01's ~12), so the shared 0.375 landed
        // it only ~2.4 across — too small at the first Play check.
        // Dialled 0.375 -> 0.75 -> 0.9: at 0.75 it still read a
        // bit smaller than the Hospital (whose room is natively
        // bigger at the same 0.75), so Patrick settled 0.9
        // (~5.9 across, roughly the Hospital's size). One-line
        // tuning knob.
        private const float KitLabScale = 0.9f;

        // Treatment dials for the kit building (base colour
        // scheme, Patrick, 2026-11-20): metalness and gloss
        // applied to the instanced kit materials at load.
        private const float KitLabMetallic = 0.5f;
        private const float KitLabSmoothness = 0.85f;

        /// <summary>Instantiate the Scifi-Kit Nexus (Resources/Models/
        /// NexusKit — a local-only prefab) at the Nexus plot if it can
        /// be loaded. Returns false (caller falls back to the FBX
        /// model, then the primitive) when the prefab is missing or
        /// has no meshes. Since 2026-11-20 the prefab is the Vol 2
        /// Example_01 central cluster (Room_Large_Windows hub,
        /// Big_Turn pieces, Corridor_Simple tail, Station_Radar_01
        /// dish), assembled by Patrick in the AegisCandidate scene
        /// with the example's under-deck support structure stripped;
        /// it replaces the Starter Control Room assembly (parked
        /// locally as NexusKitOld). The instance is recentred and
        /// grounded from its measured mesh bounds at KitNexusScale,
        /// with a 180-degree yaw so the ramp front and the dish face
        /// the camera side. The kit's own lights and per-piece
        /// colliders are stripped: the base scene lights the
        /// building, and one bounds-fitted box collider serves taps.
        /// No reactor animation: CollectReactorAnimation is not
        /// called, so the tick's empty check returns early exactly
        /// as it does for a model without named parts.</summary>
        private bool TryAddKitNexus()
        {
            var prefab = Resources.Load<GameObject>("Models/NexusKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "NexusBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitNexusScale;
                // The cluster's front (ramp side, dish face) points
                // away from the base camera as saved; a half-turn
                // fronts it to the camera side (Patrick, 2026-11-20).
                // The recentring offset below is rotated by the
                // same yaw.
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                // Strip the demo lighting and per-piece colliders first:
                // neither belongs in the game scene. URP hangs a
                // UniversalAdditionalLightData on every Light and Unity
                // refuses to destroy a component another depends on
                // ("Can't remove Light because UniversalAdditional-
                // LightData depends on it", 2026-11-18 Play check), so
                // the data component goes first, then the Light itself.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                // Per-piece geometry centres in the same root-local
                // frame, captured for the two-tone classification
                // in the treatment loop below.
                var pieceCenters = new Dictionary<Renderer, Vector3>();
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    Bounds pieceBounds = new Bounds();
                    bool pieceHas = false;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!pieceHas)
                        {
                            pieceBounds = new Bounds(p, Vector3.zero);
                            pieceHas = true;
                        }
                        else pieceBounds.Encapsulate(p);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                    if (pieceHas)
                    {
                        var pieceRend = mf.GetComponent<Renderer>();
                        if (pieceRend != null) pieceCenters[pieceRend] = pieceBounds.center;
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space (the matrix product cancels the root
                // scale), so the offset that centres the footprint on
                // the plot and grounds the float is the bounds offset
                // multiplied by the instance scale.
                go.transform.localPosition = go.transform.localRotation * (new Vector3(
                    -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitNexusScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Blue treatment (Patrick, 2026-11-26,
                    // experiment; silver 2026-11-18 before it): blend
                    // the tint strongly toward a cobalt blue and
                    // raise metalness/gloss (the KitNexus dials),
                    // THEN capture the colour, so Highlight() restores
                    // the treated base, not the kit's original paint.
                    // Alpha is preserved so the glass stays glass.
                    // The hologram's particle/additive materials have
                    // no _Color property: reading or writing .color on
                    // them logs an error per material (2026-11-20 Play
                    // check), so they skip the tint and the capture
                    // and keep their own animated look; Highlight()
                    // skips renderers with no captured colour.
                    if (mat.HasProperty("_Color"))
                    {
                        // One tint for the whole Nexus: the
                        // Marine Foundry's olive green, same
                        // colour and blend strength (Patrick,
                        // 2026-11-29). This retires the 2026-11-27
                        // two-tone scheme (white core / coloured
                        // outer shell — cobalt, then burnt orange
                        // for an hour) and with it the geometry-
                        // centre classification that split the
                        // pieces; KitNexusCoreFraction is unused
                        // while this stands.
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.38f, 0.48f, 0.31f, mat.color.a), 0.55f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitNexusMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitNexusSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the canopy, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "NexusMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.CommandNexus] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.CommandNexus] = go;
                _baseColors[BuildingId.CommandNexus] = new Color(0.15f, 0.35f, 0.75f);
                CollectNexusAmbient(go);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Nexus kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Marine Foundry (Resources/
        /// Models/MarineKit — a local-only prefab) at the Marine plot
        /// (-28.5, -18) if it can be loaded. Returns false (caller
        /// falls back to the FBX model, then the primitive) when the
        /// prefab is missing or has no meshes. Since 2026-11-20 the
        /// prefab is the Vol 2 Example_01 far group (Big_Turn_01 hub,
        /// Corridor_Window_00 with the door piece, Room_Small_1_
        /// Window_01, and the coloured pipe cluster), copied by
        /// Patrick in KitTest as a barracks; it replaces the Starter
        /// Room_Large_01 prefab (parked locally as MarineKitOld).
        /// Same treatment as the kit Nexus: the demo lights (data
        /// component first, then the Light) and per-piece colliders
        /// are stripped, the assembly is recentred on the plot and
        /// grounded from its measured mesh bounds, and one bounds-
        /// fitted box collider serves taps. The kit paint gets a
        /// green treatment (olive tint plus raised metalness/gloss;
        /// Patrick, 2026-11-20) instead of the Nexus's silver.
        /// Scale is 0.7: the assembly is
        /// built from Small parts, so the shared 0.375 read small
        /// and 0.5 still read smaller than the Research Lab;
        /// Patrick: the Marine building should be bigger than
        /// the Lab.</summary>
        private bool TryAddKitMarineFoundry()
        {
            var prefab = Resources.Load<GameObject>("Models/MarineKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "MarineBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitMarineScale;

                // Strip the demo lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Marine plot and grounds the float
                // is the plot position plus the bounds offset
                // multiplied by the instance scale.
                go.transform.localPosition = new Vector3(-28.5f, 0f, -22f)
                    + new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitMarineScale;

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Green treatment (Patrick, 2026-11-20: "greenish
                    // with a shine"): tint toward olive green and
                    // raise metalness/gloss, THEN capture the colour,
                    // so Highlight() restores the treated base, not
                    // the kit's original paint. Alpha is preserved so
                    // the glass stays glass. _Color-less particle
                    // materials skip the tint and the capture (see
                    // the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.38f, 0.48f, 0.31f, mat.color.a), 0.55f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitMarineMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitMarineSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "MarineMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.MarineFoundry] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.MarineFoundry] = go;
                _baseColors[BuildingId.MarineFoundry] = new Color(0.35f, 0.65f, 0.25f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Marine kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Aegis Motor Pool
        /// (Resources/Models/AegisKit — a local-only prefab Patrick
        /// saved in KitTest from the Creepy Cat Room_Large_02
        /// assembly, 2026-11-18) at the Aegis plot (0, -28) if it
        /// can be loaded. Returns false (caller falls back to the
        /// FBX model, then the primitive) when the prefab is missing
        /// or has no meshes. Patrick re-picked this assembly for
        /// Aegis over Nova: it is a sprawling, mostly open-topped
        /// complex — a big hall joined to a wing of small chambers —
        /// whose open yards suit a motor pool. Same treatment as
        /// the other kit buildings: demo lights (data component
        /// first, then the Light) and per-piece colliders stripped,
        /// recentred on the plot and grounded from mesh bounds
        /// measured in prefab space, one bounds-fitted tap
        /// collider, white marker, kit paint kept as-is. Scale is
        /// 0.25 (the assembly is natively ~30 units long; the
        /// shared 0.375 sprawled it across the roads).</summary>
        private bool TryAddKitAegisMotorPool()
        {
            var prefab = Resources.Load<GameObject>("Models/AegisKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "AegisBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitAegisScale;
                // As saved, the drum fronts the base camera and the
                // T crossbar (the building's face, with the door and
                // the open bay ends) sits behind it; a half-turn
                // fronts the T to the camera side (Patrick,
                // 2026-11-20). The recentring offset below is
                // rotated by the same yaw.
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                // Strip the demo lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Aegis plot and grounds the float
                // is the plot position plus the bounds offset
                // multiplied by the instance scale and rotated by
                // the instance yaw.
                go.transform.localPosition = new Vector3(0f, 0f, -28f)
                    + go.transform.localRotation * (new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitAegisScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Slate olive treatment (base colour scheme, Patrick,
                    // 2026-11-20): the military family — the Marine olive
                    // taken darker and greyer for the vehicle pool. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.30f, 0.36f, 0.28f, mat.color.a), 0.50f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitAegisMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitAegisSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "AegisMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.AegisMotorPool] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.AegisMotorPool] = go;
                _baseColors[BuildingId.AegisMotorPool] = new Color(0.55f, 0.55f, 0.60f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Aegis kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Nova Arsenal (Resources/
        /// Models/NovaKit — a local-only prefab Patrick saved in
        /// KitTest from the Creepy Cat Room_Small_01 assembly,
        /// 2026-11-18) at the Nova plot (28.5, -22) if it can be
        /// loaded. Returns false (caller falls back to the FBX
        /// model, then the primitive) when the prefab is missing or
        /// has no meshes. Room_Small_01 is a compact open-topped
        /// room with a raised central chamber that reads as a
        /// weapons core — the Nova source after Room_Large_02 went
        /// to Aegis. Same treatment as the other kit buildings:
        /// demo lights (data component first, then the Light) and
        /// per-piece colliders stripped, recentred on the plot and
        /// grounded from mesh bounds measured in prefab space, one
        /// bounds-fitted tap collider, white marker, kit paint kept
        /// as-is, shared kit scale 0.375.</summary>
        private bool TryAddKitNovaArsenal()
        {
            var prefab = Resources.Load<GameObject>("Models/NovaKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "NovaBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitNovaScale;

                // Strip the demo lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Nova plot and grounds the float
                // is the plot position plus the bounds offset
                // multiplied by the instance scale.
                go.transform.localPosition = new Vector3(28.5f, 0f, -22f)
                    + new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitNovaScale;

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Charcoal treatment (base colour scheme, Patrick,
                    // 2026-11-20): the arsenal goes dark graphite, the
                    // darkest finish in the base. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.30f, 0.32f, 0.36f, mat.color.a), 0.40f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitNovaMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitNovaSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "NovaMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.NovaArsenal] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.NovaArsenal] = go;
                _baseColors[BuildingId.NovaArsenal] = new Color(0.85f, 0.35f, 0.20f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Nova kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Hospital (Resources/
        /// Models/HospitalKit — a local-only prefab Patrick built
        /// by hand in KitTest, 2026-11-18) at the Hospital plot
        /// (30, 0) if it can be loaded. Returns false (caller falls
        /// back to the FBX model, then the primitive) when the
        /// prefab is missing or has no meshes. The assembly is not
        /// a demo room: sixteen Wall_Cube_01_Flat slabs (two full
        /// 3x2 layers plus a raised centre spine) form a stepped
        /// white/red block, a cross improvised from two scaled
        /// flats stands on the spine (the kit's Symbols folder has
        /// no medical mark — checked 2026-11-18), and a
        /// Door_Vert_01 entrance at 0.6 scale fronts the long
        /// side. Same treatment as the other kit buildings: demo
        /// lights (data component first, then the Light) and
        /// per-piece colliders stripped, recentred on the plot and
        /// grounded from mesh bounds measured in prefab space, one
        /// bounds-fitted tap collider, white marker, kit paint
        /// kept as-is, kit scale 0.75 (doubled at Patrick's
        /// direction — it read dwarfed at the shared 0.375) and a
        /// 180-degree yaw so the door fronts the camera side. The
        /// door carries an
        /// Audio Source (Play On Awake off) and whatever door
        /// controller the kit ships; with its colliders stripped
        /// it has no trigger and stays shut.</summary>
        private bool TryAddKitHospital()
        {
            var prefab = Resources.Load<GameObject>("Models/HospitalKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "HospitalBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitHospitalScale;
                // The door fronts the prefab's far long side, away
                // from the base camera; a half-turn puts the
                // entrance on the visible side. The recentring
                // offset below is rotated by the same yaw.
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                // Strip the demo lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Hospital plot and grounds the
                // assembly is the plot position plus the bounds
                // offset multiplied by the instance scale.
                go.transform.localPosition = new Vector3(45f, 0f, 0f)
                    + go.transform.localRotation * (new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitHospitalScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Clinical treatment (base colour scheme, Patrick,
                    // 2026-11-20): a pale wash of the Lab’s teal family
                    // with a glossier, cleaner finish. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.75f, 0.85f, 0.85f, mat.color.a), 0.25f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitHospitalMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitHospitalSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "HospitalMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.Hospital] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.Hospital] = go;
                _baseColors[BuildingId.Hospital] = new Color(0.95f, 0.95f, 0.95f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Hospital kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Vol 2 Hydroponics drum
        /// (Resources/Models/HydroponicsKit — a local-only prefab
        /// Patrick saved in KitTest from Vol 2's Circular_Room_01,
        /// 2026-11-18) at the Hydroponics plot (-21, 0, 14) if it
        /// can be loaded. Returns false (caller falls back to the
        /// FBX dome, then the primitive) when the prefab is missing
        /// or has no meshes. The drum is a rounded-square tower:
        /// three stacked panel bands with orange stripes, slit
        /// windows and a glass skylight grid on the roof — the
        /// greenhouse read comes from that roof at the base camera's
        /// downward angle. Unlike Vol 2's Room_Small pieces it sits
        /// flat on the ground with no lower storey (checked in
        /// KitTest), so the standard treatment applies unchanged:
        /// the kit's Point light child and per-piece colliders are
        /// stripped (light data component first), the instance is
        /// recentred on the plot and grounded from mesh bounds
        /// measured in prefab space, one bounds-fitted tap
        /// collider, white marker, kit paint kept as-is, kit scale
        /// 0.375. No yaw: the drum is near-symmetrical.</summary>
        private bool TryAddKitHydroponics()
        {
            var prefab = Resources.Load<GameObject>("Models/HydroponicsKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "HydroponicsBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitHydroponicsScale;

                // Strip the kit lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Hydroponics plot and grounds the
                // assembly is the plot position plus the bounds
                // offset multiplied by the instance scale.
                go.transform.localPosition = new Vector3(-31.5f, 0f, 21f)
                    + go.transform.localRotation * (new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitHydroponicsScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Leaf treatment (base colour scheme, Patrick,
                    // 2026-11-20): a soft living green, brighter than the
                    // Marine olive so the two greens don’t fight. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    // The dome’s bubble/smoke particle materials are
                    // exactly that _Color-less case (2026-11-20 Play
                    // check), so they keep their own look.
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.45f, 0.60f, 0.35f, mat.color.a), 0.35f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitHydroponicsMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitHydroponicsSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "HydroponicsMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.HydroponicsDome] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.HydroponicsDome] = go;
                _baseColors[BuildingId.HydroponicsDome] = new Color(0.25f, 0.75f, 0.35f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Hydroponics kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Vol 2 Helium-3 tank
        /// (Resources/Models/HeliumKit — a local-only prefab Patrick
        /// saved in KitTest from Vol 2's Pillar_Tank_01, 2026-11-18)
        /// at the Helium plot (0, 0, 16) if it can be loaded.
        /// Returns false (caller falls back to the FBX model, then
        /// the primitive) when the prefab is missing or has no
        /// meshes. The piece is a ribbed storage silo — orange
        /// accents, red pipework down one side, a green ring on the
        /// cap — standing on three legs with flat feet; it sits
        /// directly on the ground with no platform or lower storey
        /// (checked in KitTest). Same treatment as the other kit
        /// buildings: kit lights (data component first) and
        /// per-piece colliders stripped, recentred on the plot and
        /// grounded from mesh bounds measured in prefab space, one
        /// bounds-fitted tap collider, white marker, kit paint kept
        /// as-is, kit scale 1.0 (native). No yaw: the tank is radial, the
        /// pipework faces where it faces.</summary>
        private bool TryAddKitHelium()
        {
            var prefab = Resources.Load<GameObject>("Models/HeliumKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "HeliumBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitHeliumScale;

                // Strip the kit lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Helium plot and grounds the
                // assembly is the plot position plus the bounds
                // offset multiplied by the instance scale.
                go.transform.localPosition = new Vector3(0f, 0f, 24f)
                    + go.transform.localRotation * (new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitHeliumScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Ice treatment (base colour scheme, Patrick,
                    // 2026-11-20): a cold cyan for the cryogenic gas
                    // harvester, the coldest colour in the base. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.55f, 0.75f, 0.80f, mat.color.a), 0.40f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitHeliumMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitHeliumSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "HeliumMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.HeliumHarvester] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.HeliumHarvester] = go;
                _baseColors[BuildingId.HeliumHarvester] = new Color(0.35f, 0.82f, 0.90f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Helium kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Vol 2 Alloy reactor
        /// (Resources/Models/AlloyKit — a local-only prefab Patrick
        /// saved in KitTest from Vol 2's Geo_Reactor_01 prop,
        /// 2026-11-18) at the Alloy plot (21, 0, 14) if it can be
        /// loaded. Returns false (caller falls back to the FBX
        /// model, then the primitive) when the prefab is missing or
        /// has no meshes. The piece is a processing tower: a metal
        /// base with a green glow ring, a glass reaction chamber
        /// around a glowing core, a vent housing on top and a fat
        /// green pipe running down its side into the ground. It
        /// stands flat on its base ring (checked in its prefab
        /// view). Same treatment as the other kit buildings: kit
        /// lights (data component first) and per-piece colliders
        /// stripped, recentred on the plot and grounded from mesh
        /// bounds measured in prefab space, one bounds-fitted tap
        /// collider, white marker, kit paint kept as-is, kit scale
        /// 0.8 wide / 0.55 tall (non-uniform). The reactor's
        /// Particle System child (steam) is
        /// deliberately NOT stripped — a live wisp over the
        /// extractor is a feature; judged at the Play check. No
        /// yaw: the pipe side faces where it faces.</summary>
        private bool TryAddKitAlloy()
        {
            var prefab = Resources.Load<GameObject>("Models/AlloyKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "AlloyBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = new Vector3(KitAlloyScaleXZ, KitAlloyScaleY, KitAlloyScaleXZ);

                // Strip the kit lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Alloy plot and grounds the
                // assembly is the plot position plus the bounds
                // offset multiplied per-axis by the (non-uniform)
                // instance scale.
                go.transform.localPosition = new Vector3(31.5f, 0f, 21f)
                    + go.transform.localRotation * new Vector3(
                        -bounds.center.x * KitAlloyScaleXZ,
                        -bounds.min.y * KitAlloyScaleY,
                        -bounds.center.z * KitAlloyScaleXZ);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Rust treatment (base colour scheme, Patrick,
                    // 2026-11-20): an ochre leaning into the orange
                    // already in the reactor’s own textures. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.60f, 0.38f, 0.22f, mat.color.a), 0.40f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitAlloyMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitAlloySmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "AlloyMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                // Y compensated for the non-uniform root scale so
                // the marker stays a sphere, not a squashed disc.
                marker.transform.localScale = new Vector3(
                    0.6f, 0.6f * KitAlloyScaleXZ / KitAlloyScaleY, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.AlloyExtractor] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.AlloyExtractor] = go;
                _baseColors[BuildingId.AlloyExtractor] = new Color(0.65f, 0.68f, 0.72f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Alloy kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Scifi-Kit Vol 2 Research Lab
        /// (Resources/Models/LabKit — a local-only prefab Patrick
        /// saved in KitTest from Vol 2's Room_Small_2_Window_01,
        /// 2026-11-18) at the Lab plot (-30, 0, 0) if it can be
        /// loaded. Returns false (caller falls back to the FBX
        /// model, then the primitive) when the prefab is missing or
        /// has no meshes. The piece is a compact square room with
        /// rounded corners, big glass walls with lit consoles
        /// visible inside, orange accents and a roof unit with a
        /// green light. Like the Hospital's room it hid a lower
        /// storey (Floor_Normal_Bottom_01, Floor_Normal_Bottom_End_01
        /// x2, Corridor_Coin_Small_Bottom_02 x4) that Patrick
        /// stripped from the saved prefab before wiring; the
        /// Wall_Simple_Bottom_01 skirts stay, and Wall_Simple_Bottom_02
        /// turned out to be roofline eave trim (checked in KitTest),
        /// not part of the storey. Same treatment as the other kit
        /// buildings: kit lights (data component first) and
        /// per-piece colliders stripped, recentred on the plot and
        /// grounded from mesh bounds measured in prefab space, one
        /// bounds-fitted tap collider, white marker, kit paint kept
        /// as-is, kit scale 0.9. No yaw.</summary>
        private bool TryAddKitLab()
        {
            var prefab = Resources.Load<GameObject>("Models/LabKit");
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "LabBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localScale = Vector3.one * KitLabScale;

                // Strip the kit lighting and per-piece colliders:
                // the UniversalAdditionalLightData goes before its
                // Light, the order the Nexus strip proved necessary.
                foreach (var light in go.GetComponentsInChildren<Light>(true))
                {
                    var extra = light.GetComponent<UniversalAdditionalLightData>();
                    if (extra != null) Destroy(extra);
                    Destroy(light);
                }
                foreach (var col in go.GetComponentsInChildren<Collider>(true))
                    Destroy(col);

                // Captured BEFORE the marker is added, so Highlight()
                // recolours the building parts but not the marker.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }

                // Measure the assembly in its own (prefab) space: the
                // matrix product cancels the world frame, so the result
                // is independent of the layout root's 45-degree yaw.
                var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
                if (meshFilters.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                Bounds bounds = new Bounds();
                bool hasBounds = false;
                var toLocal = go.transform.worldToLocalMatrix;
                foreach (var mf in meshFilters)
                {
                    if (mf.sharedMesh == null) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix;
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            (i & 1) == 0 ? mb.min.x : mb.max.x,
                            (i & 2) == 0 ? mb.min.y : mb.max.y,
                            (i & 4) == 0 ? mb.min.z : mb.max.z);
                        var p = m.MultiplyPoint3x4(corner);
                        if (!hasBounds)
                        {
                            bounds = new Bounds(p, Vector3.zero);
                            hasBounds = true;
                        }
                        else bounds.Encapsulate(p);
                    }
                }
                if (!hasBounds)
                {
                    Destroy(go);
                    return false;
                }

                // Recentring: the measured bounds are in unscaled
                // prefab space, so the offset that centres the
                // footprint on the Lab plot and grounds the assembly
                // is the plot position plus the bounds offset
                // multiplied by the instance scale.
                go.transform.localPosition = new Vector3(-45f, 0f, 0f)
                    + go.transform.localRotation * (new Vector3(
                        -bounds.center.x, -bounds.min.y, -bounds.center.z) * KitLabScale);

                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // the treatment below and Highlight() never touch
                    // the shared kit materials.
                    var mat = rend.material;
                    // Teal treatment (base colour scheme, Patrick,
                    // 2026-11-20): muted science teal; the Hospital wears
                    // a pale wash of the same family. The
                    // treatment is applied THEN captured, so Highlight()
                    // restores the treated base, not the kit’s original
                    // paint. Alpha is preserved so the glass stays glass.
                    // _Color-less particle materials skip the tint and
                    // the capture (see the Nexus guard).
                    if (mat.HasProperty("_Color"))
                    {
                        mat.color = Color.Lerp(mat.color,
                            new Color(0.30f, 0.48f, 0.50f, mat.color.a), 0.45f);
                        partColors[rend] = mat.color;
                    }
                    if (mat.HasProperty("_Metallic"))
                        mat.SetFloat("_Metallic", KitLabMetallic);
                    if (mat.HasProperty("_Smoothness"))
                        mat.SetFloat("_Smoothness", KitLabSmoothness);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        // Glow push (Patrick, 2026-11-26): the kit's lit
                        // windows and rings carry real emission - boost what
                        // is already there (never invent it on black) so more
                        // of it crosses the bloom threshold, like the glowing
                        // windows in his reference image.
                        var emission = mat.GetColor("_EmissionColor");
                        if (emission.r > 0.01f || emission.g > 0.01f || emission.b > 0.01f)
                        {
                            mat.SetColor("_EmissionColor", emission * 1.6f);
                            mat.EnableKeyword("_EMISSION");
                        }
                    }
                }

                // One tap collider wrapping the whole assembly, in the
                // root's own space (the bounds were measured there).
                var box = go.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;

                // Same white marker as the other buildings, just above
                // the roofline, over the footprint centre.
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "LabMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(
                    bounds.center.x, bounds.max.y + 0.45f, bounds.center.z);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.ResearchLab] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.ResearchLab] = go;
                _baseColors[BuildingId.ResearchLab] = new Color(0.55f, 0.30f, 0.85f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Lab kit prefab failed to load, using model/primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Instantiate the Blender Command Nexus FBX at (0,0,0) if it
        /// can be loaded. Returns false (caller falls back to the primitive)
        /// when the model is missing, has no meshes, or fails to instantiate.
        /// The model is built at ground level, ~2 units wide and ~2.9 tall,
        /// so it drops into the exact spot and scale of the old cylinder.
        /// Its imported materials are used as-is (URP Lit on import); only
        /// the white marker sphere still gets the runtime URP Lit material.</summary>
        private bool TryAddModelNexus()
        {
            var prefab = LoadNexusModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "NexusBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = Vector3.zero;
                // 2026-11-09: the Nexus is the centrepiece — scaled 1.75x
                // so it towers over the other buildings (footprint 2.0 ->
                // 3.5, height 2.90 -> ~5.08). The model is built at 1.0 in
                // Blender; Unity scales it. The reactor rings animate by
                // rotating the ring objects, so scaling the parent does
                // not affect the animation.
                go.transform.localScale = Vector3.one * 1.75f;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one matching the scaled
                // footprint (1.75x: 3.5 wide, 5.25 tall, centred at
                // y = 2.625, in WORLD space). NOTE: the collider lives
                // on the 1.75x-scaled Nexus, so its local centre/size
                // are divided by 1.75 — otherwise the collider renders
                // 6.13 wide, 9.19 tall, centred at 4.59.
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 2.625f / 1.75f, 0f);
                    box.size = new Vector3(3.5f / 1.75f, 5.25f / 1.75f, 3.5f / 1.75f);
                }

                // Same white marker as the primitives, just above the
                // antenna tip (model top ~2.9 x 1.75 = ~5.08, so 5.51
                // sits on it, in WORLD space). NOTE: the marker is a
                // child of the 1.75x-scaled Nexus, so its local
                // position/scale are divided by 1.75 — otherwise it
                // floats at 9.64 and renders 1.84 wide (the "floating
                // globe" Patrick reported 2026-11-09). Local 3.15 ->
                // world 5.51; local 0.6 -> world 1.05 (proportionally
                // bigger than the 0.6 markers on unscaled buildings).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "NexusMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 5.51f / 1.75f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.CommandNexus] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.CommandNexus] = go;
                CollectReactorAnimation(go);
                _baseColors[BuildingId.CommandNexus] = new Color(0.15f, 0.35f, 0.75f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Command Nexus model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Find the reactor sphere and containment rings inside
        /// the loaded Nexus model, for the idle animation. Names match the
        /// v3/v4 Blender scripts (Reactor_Core, Containment_Ring_01..04).
        /// Missing parts are simply skipped, so the primitive fallback and
        /// older models animate nothing instead of erroring.</summary>
        private void CollectReactorAnimation(GameObject nexusGo)
        {
            _reactorCore = FindDeep(nexusGo.transform, "Reactor_Core");
            if (_reactorCore != null) _reactorCoreBaseScale = _reactorCore.localScale;
            // Ring speeds in degrees/second: alternating directions, slow.
            float[] speeds = { 12f, -10f, 8f, -14f };
            _reactorRings.Clear();
            _reactorRingSpeeds.Clear();
            for (int i = 0; i < speeds.Length; i++)
            {
                var ring = FindDeep(nexusGo.transform, "Containment_Ring_0" + (i + 1));
                if (ring != null)
                {
                    _reactorRings.Add(ring);
                    _reactorRingSpeeds.Add(speeds[i]);
                }
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Idle reactor motion: the containment rings sweep slowly
        /// around the reactor (gyroscopic — each tilted ring turns about the
        /// world vertical through the reactor centre, alternating
        /// directions), and the core breathes subtly. Runs every frame; a
        /// few transform rotations, and a no-op when the model has no
        /// reactor parts.</summary>
        private void AnimateReactor()
        {
            if (_reactorRings.Count == 0 && _reactorCore == null) return;
            _reactorAnimTime += Time.deltaTime;
            for (int i = 0; i < _reactorRings.Count; i++)
                _reactorRings[i].Rotate(Vector3.up, _reactorRingSpeeds[i] * Time.deltaTime, Space.World);
            if (_reactorCore != null)
            {
                float s = 1f + 0.03f * Mathf.Sin(_reactorAnimTime * 1.5f);
                _reactorCore.localScale = _reactorCoreBaseScale * s;
            }
        }

        /// <summary>Collect the kit Nexus's moving piece for the
        /// ambient animation: the radar dish (the prefab piece is
        /// Station_Radar_01, found by name PREFIX like the reactor
        /// parts — an exact match missed it at the first Play
        /// check, the assembled piece carries a suffix). A missing
        /// dish is simply skipped, as in CollectReactorAnimation.</summary>
        private void CollectNexusAmbient(GameObject nexusGo)
        {
            _dishPivot = FindDeepPrefix(nexusGo.transform, "Station_Radar");
            if (_dishPivot != null) _dishBaseRot = _dishPivot.localRotation;
        }

        /// <summary>FindDeep variant matching the first transform
        /// whose name STARTS WITH the given prefix, for kit pieces
        /// whose assembled names carry a suffix.</summary>
        private static Transform FindDeepPrefix(Transform root, string prefix)
        {
            if (root.name.StartsWith(prefix)) return root;
            foreach (Transform child in root)
            {
                var found = FindDeepPrefix(child, prefix);
                if (found != null) return found;
            }
            return null;
        }

        // The support vehicle's road circuit (layout space). The
        // painted ring roads run at x +/-31.5 and z +/-14.25; the
        // loop sits a touch inside them so the vehicle never grazes
        // a building frontage (the Marine/Nova fronts reached
        // z -14.5 until the 2026-11-26 south expansion moved
        // the row back to z -22, fronts at -18.5, clear of the
        // road). Dwell is the pause ON ARRIVAL at each point:
        // delivery stops on the four cardinal straights, outside
        // the Helium, Lab, Aegis and Hospital plots.
        private static readonly Vector3[] VehicleRoute =
        {
            new Vector3(30.8f, 0f, 13.4f),
            new Vector3(0f, 0f, 13.4f),
            new Vector3(-30.8f, 0f, 13.4f),
            new Vector3(-30.8f, 0f, 0f),
            new Vector3(-30.8f, 0f, -13.4f),
            new Vector3(0f, 0f, -13.4f),
            new Vector3(30.8f, 0f, -13.4f),
            new Vector3(30.8f, 0f, 0f),
        };
        private static readonly float[] VehicleDwell = { 0f, 3f, 0f, 3f, 0f, 3f, 0f, 3f };
        private const float VehicleSpeed = 5f;
        // The kit rover (Models/VehicleKit) is scaled so its
        // longest side is KitVehicleLength; KitVehicleYaw corrects
        // its authored facing against the +Z the steering expects
        // (a Play-check dial, like the buildings' 180-degree yaws).
        private const float KitVehicleLength = 2.6f;
        // -90: the rover's authored nose points +X, not the +Z the
        // steering expects (Patrick's first Play check, 2026-11-20:
        // it drove the circuit sideways). If it ever drives
        // backwards instead, the nose was -X and this flips to +90.
        private const float KitVehicleYaw = -90f;

        /// <summary>Build the support vehicle (Patrick, 2026-11-20):
        /// the kit rover (Models/VehicleKit) when Patrick has saved
        /// it locally, otherwise a hover hauler built from
        /// primitives — a utility-yellow body with a glass cab,
        /// cargo block, light bar, four hover pads and a cyan
        /// under-glow disc. Built facing +Z; AnimateVehicle steers
        /// it. Every collider is stripped — it is scenery and must
        /// never block a building tap.</summary>
        private void BuildSupportVehicle()
        {
            if (_layoutRoot == null) return;
            if (_vehicle != null) Destroy(_vehicle);
            var root = new GameObject("SupportVehicle");
            root.transform.SetParent(_layoutRoot.transform, false);
            _vehicle = root;
            _vehicleWheels.Clear();
            _vehicleIsKit = TryBuildKitVehicle(root);
            if (!_vehicleIsKit)
            {
                AddVehiclePart(root, "Body", PrimitiveType.Cube,
                    new Vector3(0f, 0.62f, 0f), new Vector3(1.5f, 0.5f, 2.4f),
                    new Color(0.85f, 0.60f, 0.12f));
                AddVehiclePart(root, "Cab", PrimitiveType.Cube,
                    new Vector3(0f, 0.98f, 0.72f), new Vector3(1.2f, 0.36f, 0.8f),
                    new Color(0.12f, 0.17f, 0.22f));
                AddVehiclePart(root, "Cargo", PrimitiveType.Cube,
                    new Vector3(0f, 1.08f, -0.55f), new Vector3(1.3f, 0.55f, 1.0f),
                    new Color(0.60f, 0.63f, 0.66f));
                AddVehiclePart(root, "LightBar", PrimitiveType.Cube,
                    new Vector3(0f, 1.22f, 0.72f), new Vector3(0.9f, 0.12f, 0.14f),
                    new Color(1f, 0.93f, 0.75f));
                AddVehiclePart(root, "PadFL", PrimitiveType.Cylinder,
                    new Vector3(-0.6f, 0.22f, 0.85f), new Vector3(0.52f, 0.08f, 0.52f),
                    new Color(0.20f, 0.21f, 0.23f));
                AddVehiclePart(root, "PadFR", PrimitiveType.Cylinder,
                    new Vector3(0.6f, 0.22f, 0.85f), new Vector3(0.52f, 0.08f, 0.52f),
                    new Color(0.20f, 0.21f, 0.23f));
                AddVehiclePart(root, "PadRL", PrimitiveType.Cylinder,
                    new Vector3(-0.6f, 0.22f, -0.85f), new Vector3(0.52f, 0.08f, 0.52f),
                    new Color(0.20f, 0.21f, 0.23f));
                AddVehiclePart(root, "PadRR", PrimitiveType.Cylinder,
                    new Vector3(0.6f, 0.22f, -0.85f), new Vector3(0.52f, 0.08f, 0.52f),
                    new Color(0.20f, 0.21f, 0.23f));
                AddVehiclePart(root, "Glow", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.05f, 0f), new Vector3(1.7f, 0.025f, 1.7f),
                    new Color(0.40f, 0.90f, 1f));
            }

            _vehicleTarget = 1;
            _vehicleFrom = VehicleRoute[0];
            _vehicleTo = VehicleRoute[1];
            _vehicleLegT = 0f;
            _vehicleLegDur = Vector3.Distance(_vehicleFrom, _vehicleTo) / VehicleSpeed;
            _vehicleDwell = 0f;
            root.transform.localPosition = _vehicleFrom;
            _vehiclePrevPos = _vehicleFrom;
            root.transform.localRotation = Quaternion.LookRotation(
                (_vehicleTo - _vehicleFrom).normalized, Vector3.up);
        }

        /// <summary>Try to dress the support vehicle in the kit
        /// rover (Patrick, 2026-11-20): Models/VehicleKit is his
        /// local copy of the Starter Kit's PropRover (local-only
        /// like the other kit assets, so a repo build without it
        /// falls back to the primitive hauler). The model is
        /// measured like the kit buildings, scaled so its longest
        /// side is KitVehicleLength, recentred and grounded on its
        /// wheels inside a yaw wrapper — KitVehicleYaw corrects the
        /// model's authored facing against the +Z the steering
        /// expects. Wheel-named children are collected so
        /// AnimateVehicle can roll them. False when the model is
        /// missing or has no meshes.</summary>
        private bool TryBuildKitVehicle(GameObject root)
        {
            var prefab = Resources.Load<GameObject>("Models/VehicleKit");
            if (prefab == null) return false;
            var go = Instantiate(prefab);
            go.name = "VehicleKit";
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            // Strip any authored lights and colliders, the
            // building loaders' way (the additional-light data
            // before its Light).
            foreach (var light in go.GetComponentsInChildren<Light>(true))
            {
                var extra = light.GetComponent<UniversalAdditionalLightData>();
                if (extra != null) Destroy(extra);
                Destroy(light);
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                Destroy(col);

            // Measure in the model's own space, the loaders'
            // matrix way.
            var meshFilters = go.GetComponentsInChildren<MeshFilter>(true);
            Bounds bounds = new Bounds();
            bool hasBounds = false;
            var toLocal = go.transform.worldToLocalMatrix;
            foreach (var mf in meshFilters)
            {
                if (mf.sharedMesh == null) continue;
                var m = toLocal * mf.transform.localToWorldMatrix;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? mb.min.x : mb.max.x,
                        (i & 2) == 0 ? mb.min.y : mb.max.y,
                        (i & 4) == 0 ? mb.min.z : mb.max.z);
                    var p = m.MultiplyPoint3x4(corner);
                    if (!hasBounds)
                    {
                        bounds = new Bounds(p, Vector3.zero);
                        hasBounds = true;
                    }
                    else bounds.Encapsulate(p);
                }
            }
            float longest = Mathf.Max(bounds.size.x, bounds.size.z);
            if (!hasBounds || longest < 0.01f)
            {
                Destroy(go);
                return false;
            }
            float scale = KitVehicleLength / longest;

            var yaw = new GameObject("VehicleKitYaw");
            yaw.transform.SetParent(root.transform, false);
            yaw.transform.localRotation = Quaternion.Euler(0f, KitVehicleYaw, 0f);
            go.transform.SetParent(yaw.transform, false);
            go.transform.localPosition = new Vector3(
                -bounds.center.x * scale, -bounds.min.y * scale,
                -bounds.center.z * scale);
            go.transform.localScale = Vector3.one * scale;

            // The wheels, for the rolling animation; the roll rate
            // comes from the first wheel's measured height.
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("Wheel")) _vehicleWheels.Add(t);
            if (_vehicleWheels.Count > 0)
            {
                var wf = _vehicleWheels[0].GetComponent<MeshFilter>();
                if (wf != null && wf.sharedMesh != null)
                    _vehicleWheelRadius = Mathf.Max(0.05f,
                        wf.sharedMesh.bounds.size.y * scale * 0.5f);
            }
            return true;
        }

        private static void AddVehiclePart(GameObject root, string name, PrimitiveType type,
            Vector3 pos, Vector3 scale, Color color)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(root.transform, false);
            part.transform.localPosition = pos;
            part.transform.localScale = scale;
            StripCollider(part);
            SetPrimitiveColor(part.GetComponent<Renderer>(), color);
        }

        /// <summary>Ambient life, run every frame from Update like
        /// AnimateReactor: the Nexus dish sweeps +/-52 degrees on a
        /// slow sine, and the support vehicle works its circuit.
        /// Each piece no-ops when its object is missing.</summary>
        private void AnimateBaseLife()
        {
            if (_dishPivot != null)
            {
                float sweep = Mathf.Sin(Time.time * 0.45f) * 52f;
                _dishPivot.localRotation = Quaternion.Euler(0f, sweep, 0f) * _dishBaseRot;
            }
            AnimateVehicle();
        }

        /// <summary>The support vehicle's circuit: legs between the
        /// route points at VehicleSpeed with a smoothstep ease (it
        /// slows into each stop and corner), a dwell on arrival
        /// where the route asks for one, a gentle hover bob, and a
        /// smoothed turn toward the leg direction while moving.</summary>
        private void AnimateVehicle()
        {
            if (_vehicle == null) return;
            float dt = Time.deltaTime;
            if (_vehicleDwell > 0f)
            {
                _vehicleDwell -= dt;
            }
            else
            {
                _vehicleLegT += dt / _vehicleLegDur;
                if (_vehicleLegT >= 1f)
                {
                    _vehicleFrom = _vehicleTo;
                    _vehicleDwell = VehicleDwell[_vehicleTarget];
                    _vehicleTarget = (_vehicleTarget + 1) % VehicleRoute.Length;
                    _vehicleTo = VehicleRoute[_vehicleTarget];
                    _vehicleLegT = 0f;
                    _vehicleLegDur = Mathf.Max(0.1f,
                        Vector3.Distance(_vehicleFrom, _vehicleTo) / VehicleSpeed);
                }
            }
            var pos = Vector3.Lerp(_vehicleFrom, _vehicleTo,
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_vehicleLegT)));
            // The primitive hovers (bob); the wheeled kit rover
            // rides on the road.
            pos.y = _vehicleIsKit ? 0f : Mathf.Sin(Time.time * 2.3f) * 0.08f;
            _vehicle.transform.localPosition = pos;
            if (_vehicleIsKit && _vehicleWheels.Count > 0)
            {
                float moved = Vector3.Distance(pos, _vehiclePrevPos);
                if (moved > 0.0001f)
                {
                    float roll = moved / _vehicleWheelRadius * Mathf.Rad2Deg;
                    foreach (var wheel in _vehicleWheels)
                        if (wheel != null)
                            wheel.Rotate(Vector3.right, roll, Space.Self);
                }
            }
            _vehiclePrevPos = pos;
            if (_vehicleDwell <= 0f)
            {
                var dir = _vehicleTo - _vehicleFrom;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.001f)
                {
                    var target = Quaternion.LookRotation(dir.normalized, Vector3.up);
                    _vehicle.transform.localRotation = Quaternion.Slerp(
                        _vehicle.transform.localRotation, target,
                        1f - Mathf.Exp(-5f * dt));
                }
            }
        }

        /// <summary>Hospital roof sign (2026-11-21, Patrick; painted
        /// cross + light panel 2026-11-23 — Open Issues items 19/20):
        /// a white pad with the red cross painted flat on it, plus
        /// the alert light panel on a short post behind the pad. The
        /// old Blender hospital model had red crosses modelled in;
        /// the Vol 2 kit room does not. Built once, as a child of the
        /// building root (so it hides with the building), from the
        /// building's measured world bounds: the group is anchored at
        /// the roof centre and counter-scaled against the root's
        /// lossy scale, so the sign comes out at the same world
        /// size on the kit, model and primitive hospitals alike.</summary>
        private void EnsureHospitalSign(GameObject hospital)
        {
            if (_hospitalSign != null) return;
            // Measure BEFORE the sign exists, so it never measures
            // itself. Measure the ROOF, not the whole building
            // (2026-11-23 fix): the kit hospital carries a ground-
            // level annex and entrance section whose renderers drag
            // the whole-building bounds centre off the roof slab,
            // which parked the sign at the roof's edge (Patrick's
            // Play check). Roof-level parts — tops within 0.75 of
            // the building's highest point — give the roof's own
            // centre and top.
            var renderers = hospital.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            float topY = float.NegativeInfinity;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i].bounds.max.y > topY) topY = renderers[i].bounds.max.y;
            Bounds bounds = new Bounds();
            bool hasBounds = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].bounds.max.y < topY - 0.75f) continue;
                if (!hasBounds) { bounds = renderers[i].bounds; hasBounds = true; }
                else bounds.Encapsulate(renderers[i].bounds);
            }
            if (!hasBounds) return;
            var lossy = hospital.transform.lossyScale;
            var group = new GameObject("HospitalSign");
            group.transform.SetParent(hospital.transform, false);
            group.transform.position = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            group.transform.localScale = new Vector3(
                1f / Mathf.Max(0.01f, lossy.x),
                1f / Mathf.Max(0.01f, lossy.y),
                1f / Mathf.Max(0.01f, lossy.z));
            // The group inherits the root's yaw; the cross is
            // symmetric, so the yaw is invisible.

            // The pad and cross sit shifted toward the north end
            // of the roof (Patrick, 2026-11-23): in the sign group's
            // local frame north is +Z. (First attempt used -0.7 and
            // the cross went south — Patrick's Play check caught it;
            // the alert panel at -1.75 Z therefore stands at the
            // roof's south side.) +0.9 puts the pad in the roof's
            // north half, well clear of the panel post.
            const float signZ = 0.9f;

            // White pad on the roof (the cylinder primitive is 2
            // units tall and 2 across, hence the half scales).
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "HospitalSignPad";
            pad.transform.SetParent(group.transform, false);
            pad.transform.localPosition = new Vector3(0f, 0.07f, signZ);
            pad.transform.localScale = new Vector3(1.15f, 0.07f, 1.15f);
            var padCol = pad.GetComponent<Collider>();
            if (padCol != null) Destroy(padCol);
            SetPrimitiveColor(pad.GetComponent<Renderer>(), new Color(0.95f, 0.95f, 0.97f));

            // Painted red cross (item 19): two FLAT bars lying on
            // the pad (pad top = 0.14), like paint on the roof —
            // they replace the standing cross that stood here.
            var vBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            vBar.name = "HospitalSignCrossV";
            vBar.transform.SetParent(group.transform, false);
            vBar.transform.localPosition = new Vector3(0f, 0.17f, signZ);
            vBar.transform.localScale = new Vector3(0.55f, 0.06f, 1.7f);
            var vCol = vBar.GetComponent<Collider>();
            if (vCol != null) Destroy(vCol);
            SetPrimitiveColor(vBar.GetComponent<Renderer>(), new Color(0.92f, 0.08f, 0.08f));

            var hBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hBar.name = "HospitalSignCrossH";
            hBar.transform.SetParent(group.transform, false);
            hBar.transform.localPosition = new Vector3(0f, 0.17f, signZ);
            hBar.transform.localScale = new Vector3(1.7f, 0.06f, 0.55f);
            var hCol = hBar.GetComponent<Collider>();
            if (hCol != null) Destroy(hCol);
            SetPrimitiveColor(hBar.GetComponent<Renderer>(), new Color(0.92f, 0.08f, 0.08f));

            // Alert light panel (item 20): a thin panel on a short
            // post behind the pad. UpdateHospitalAlert drives its
            // material: bright pulsing red while injured wait, dark
            // when the Hospital is empty. It replaces the floating
            // alert sphere. The panel is a fixture — always present,
            // only its light changes.
            var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "HospitalAlertPost";
            post.transform.SetParent(group.transform, false);
            post.transform.localPosition = new Vector3(0f, 0.28f, -1.75f);
            post.transform.localScale = new Vector3(0.12f, 0.56f, 0.12f);
            var postCol = post.GetComponent<Collider>();
            if (postCol != null) Destroy(postCol);
            SetPrimitiveColor(post.GetComponent<Renderer>(), new Color(0.25f, 0.25f, 0.28f));

            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "HospitalAlert";
            panel.transform.SetParent(group.transform, false);
            panel.transform.localPosition = new Vector3(0f, 0.94f, -1.75f);
            panel.transform.localScale = new Vector3(1.3f, 0.75f, 0.08f);
            var panelCol = panel.GetComponent<Collider>();
            if (panelCol != null) Destroy(panelCol);
            var panelRend = panel.GetComponent<Renderer>();
            SetPrimitiveColor(panelRend, new Color(0.30f, 0.05f, 0.05f));
            _hospitalAlertMat = panelRend != null ? panelRend.material : null;
            if (_hospitalAlertMat != null)
            {
                // URP Lit only renders emission with the keyword on.
                _hospitalAlertMat.EnableKeyword("_EMISSION");
                if (_hospitalAlertMat.HasProperty("_EmissionColor"))
                    _hospitalAlertMat.SetColor("_EmissionColor", new Color(0.06f, 0.005f, 0.005f));
            }

            _hospitalSign = group;
        }

        /// <summary>Hospital alert (2026-11-09; light panel 2026-11-23
        /// — Open Issues item 20): drives the roof light panel built
        /// by EnsureHospitalSign. While injured units are waiting to
        /// be healed the panel is lit bright red and its emission
        /// pulses; when the Hospital is empty it sits dark. The panel
        /// replaces the floating red sphere this used to be.
        /// Runs every frame, like AnimateReactor.</summary>
        private void UpdateHospitalAlert()
        {
            if (_controller == null || _controller.Hospital == null) return;
            bool hasInjured = _controller.Hospital.HasInjured;
            if (!_buildingObjects.TryGetValue(BuildingId.Hospital, out var hospital) || hospital == null) return;
            EnsureHospitalSign(hospital);
            if (_hospitalAlertMat == null) return;
            if (hasInjured)
            {
                float pulse = 0.8f + 0.45f * Mathf.Sin(Time.time * 4f);
                SetMaterialColor(_hospitalAlertMat, new Color(0.85f, 0.10f, 0.10f));
                if (_hospitalAlertMat.HasProperty("_EmissionColor"))
                    _hospitalAlertMat.SetColor("_EmissionColor",
                        new Color(1f, 0.10f, 0.10f) * pulse);
            }
            else
            {
                SetMaterialColor(_hospitalAlertMat, new Color(0.30f, 0.05f, 0.05f));
                if (_hospitalAlertMat.HasProperty("_EmissionColor"))
                    _hospitalAlertMat.SetColor("_EmissionColor", new Color(0.06f, 0.005f, 0.005f));
            }
        }

        /// <summary>Load the Nexus FBX as a prefab. In a built player only
        /// assets under a Resources folder can be loaded by path, so for
        /// Android/iOS builds the FBX must also live at
        /// Assets/_Project/Resources/Models/CommandNexus.fbx. In the Editor
        /// it loads straight from Assets/_Project/Models/, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadNexusModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/CommandNexus");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/CommandNexus.fbx");
#else
            return null;
#endif
        }

        /// <summary>Instantiate the Blender Hydroponics Dome FBX at
        /// (-5.1,0,2.6) if it can be loaded. Returns false (caller falls back
        /// to the primitive) when the model is missing, has no meshes, or
        /// fails to instantiate. The model is built at ground level, ~2
        /// units wide and ~1.24 tall, so it drops into the exact spot and
        /// scale of the old sphere. Its imported materials are used as-is
        /// (URP Lit on import); only the white marker sphere still gets
        /// the runtime URP Lit material.</summary>
        private bool TryAddModelHydroponicsDome()
        {
            var prefab = LoadHydroponicsDomeModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "HydroBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(-8.4f, 0f, 5.6f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one matching the old primitive's
                // footprint (2 wide, 1.2 tall, centred at y = 0.6).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.6f, 0f);
                    box.size = new Vector3(2f, 1.2f, 2f);
                }

                // Same white marker as the primitives, just above the vent
                // (model top is ~1.24, so 1.5 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "HydroMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.HydroponicsDome] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.HydroponicsDome] = go;
                _baseColors[BuildingId.HydroponicsDome] = new Color(0.25f, 0.75f, 0.35f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Hydroponics Dome model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Hydroponics Dome FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/HydroponicsDome.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadHydroponicsDomeModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/HydroponicsDome");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/HydroponicsDome.fbx");
#else
            return null;
#endif
        }

        /// <summary>Instantiate the Blender Alloy Extractor FBX at
        /// (5.1,0,2.6) if it can be loaded. Returns false (caller falls back
        /// to the primitive) when the model is missing, has no meshes, or
        /// fails to instantiate. The model is built at ground level, ~1.8
        /// units wide and ~1.6 tall, so it drops into the exact spot and
        /// scale of the old cube. Its imported materials are used as-is
        /// (URP Lit on import); only the white marker sphere still gets
        /// the runtime URP Lit material.</summary>
        private bool TryAddModelAlloyExtractor()
        {
            var prefab = LoadAlloyExtractorModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "AlloyBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(8.4f, 0f, 5.6f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one matching the old primitive's
                // footprint (1.8 wide, 1.6 tall, centred at y = 0.8).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.8f, 0f);
                    box.size = new Vector3(1.8f, 1.6f, 1.8f);
                }

                // Same white marker as the primitives, just above the stack
                // tip (model top is ~1.6, so 1.9 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "AlloyMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 1.9f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.AlloyExtractor] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.AlloyExtractor] = go;
                _baseColors[BuildingId.AlloyExtractor] = new Color(0.65f, 0.68f, 0.72f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Alloy Extractor model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Alloy Extractor FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/AlloyExtractor.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadAlloyExtractorModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/AlloyExtractor");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/AlloyExtractor.fbx");
#else
            return null;
#endif
        }

        /// <summary>Instantiate the Blender Helium-3 Harvester FBX at
        /// (0,0,4.1) if it can be loaded. Returns false (caller falls back
        /// to the primitive) when the model is missing, has no meshes, or
        /// fails to instantiate. The model is built at ground level, ~1.4
        /// units wide and ~2.4 tall, so it drops into the exact spot and
        /// scale of the old cylinder. Its imported materials are used as-is
        /// (URP Lit on import); only the white marker sphere still gets
        /// the runtime URP Lit material.</summary>
        private bool TryAddModelHeliumHarvester()
        {
            var prefab = LoadHeliumHarvesterModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "He3Building";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, 6.4f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one matching the old primitive's
                // footprint (1.4 wide, 2.4 tall, centred at y = 1.2).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1.2f, 0f);
                    box.size = new Vector3(1.4f, 2.4f, 1.4f);
                }

                // Same white marker as the primitives, just above the glowing
                // orb (model top is ~2.42, so 2.7 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "He3Marker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 2.7f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.HeliumHarvester] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.HeliumHarvester] = go;
                _baseColors[BuildingId.HeliumHarvester] = new Color(0.35f, 0.82f, 0.90f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Helium-3 Harvester model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Helium-3 Harvester FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/HeliumHarvester.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadHeliumHarvesterModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/HeliumHarvester");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/HeliumHarvester.fbx");
#else
            return null;
#endif
        }

        /// <summary>Instantiate the Blender Marine Foundry FBX at (-5.1,0,-2.6)
        /// if it can be loaded. Returns false (caller falls back to the
        /// primitive) when the model is missing, has no meshes, or fails to
        /// instantiate. The model is built at ground level, ~2 units wide
        /// and ~1.47 tall, so it drops into the exact spot and scale of the
        /// old cube. Its imported materials are used as-is (URP Lit on
        /// import); only the white marker sphere still gets the runtime URP
        /// Lit material.</summary>
        private bool TryAddModelMarineFoundry()
        {
            var prefab = LoadMarineFoundryModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "MarineBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(-8.4f, 0f, -5.6f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one matching the old primitive's
                // footprint (2 wide, 1.4 tall, centred at y = 0.7).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.7f, 0f);
                    box.size = new Vector3(2f, 1.4f, 2f);
                }

                // Same white marker as the primitives, just above the flag
                // (model top is ~1.47, so 1.7 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "MarineMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 1.7f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.MarineFoundry] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.MarineFoundry] = go;
                _baseColors[BuildingId.MarineFoundry] = new Color(0.35f, 0.65f, 0.25f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Marine Foundry model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Marine Foundry FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/MarineFoundry.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadMarineFoundryModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/MarineFoundry");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/MarineFoundry.fbx");
#else
            return null;
#endif
        }

        /// <summary>Instantiate the Blender Nova Arsenal FBX at (5.1,0,-2.6)
        /// if it can be loaded. Returns false (caller falls back to the
        /// primitive) when the model is missing, has no meshes, or fails to
        /// instantiate. The model is built at ground level, ~2 units wide
        /// and ~1.86 tall (spire tip and barrel muzzle clear the 1.4 block),
        /// so it drops into the exact spot and scale of the old cube. Its
        /// imported materials are used as-is (URP Lit on import); only the
        /// white marker sphere still gets the runtime URP Lit material.</summary>
        private bool TryAddModelNovaArsenal()
        {
            var prefab = LoadNovaArsenalModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "NovaBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(8.4f, 0f, -5.6f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one covering the block and the
                // spire/barrel above it (2 wide, 1.9 tall, centred at
                // y = 0.95).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.95f, 0f);
                    box.size = new Vector3(2f, 1.9f, 2f);
                }

                // Same white marker as the primitives, just above the spire
                // tip (model top is ~1.86, so 2.1 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "NovaMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 2.1f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.NovaArsenal] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.NovaArsenal] = go;
                _baseColors[BuildingId.NovaArsenal] = new Color(0.85f, 0.35f, 0.20f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Nova Arsenal model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Nova Arsenal FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/NovaArsenal.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadNovaArsenalModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/NovaArsenal");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/NovaArsenal.fbx");
#else
            return null;
#endif
        }

        private bool TryAddModelAegisMotorPool()
        {
            var prefab = LoadAegisMotorPoolModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "AegisBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, -6.4f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one covering the garage block,
                // the antenna above it, and the rover parked out front on
                // the camera-facing side (2.4 wide, 1.7 tall, 2.8 deep,
                // centred at y = 0.85, z = 0.2 toward the rover).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.85f, 0.2f);
                    box.size = new Vector3(2.4f, 1.7f, 2.8f);
                }

                // Same white marker as the primitives, just above the antenna
                // tip (model top is ~1.67, so 1.9 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "AegisMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 1.9f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.AegisMotorPool] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.AegisMotorPool] = go;
                _baseColors[BuildingId.AegisMotorPool] = new Color(0.55f, 0.55f, 0.60f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Aegis Motor Pool model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Aegis Motor Pool FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/AegisMotorPool.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadAegisMotorPoolModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/AegisMotorPool");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/AegisMotorPool.fbx");
#else
            return null;
#endif
        }

        private bool TryAddModelResearchLab()
        {
            var prefab = LoadResearchLabModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "LabBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(-12f, 0f, 0f);
                go.transform.localScale = Vector3.one;

                // Capture the model's part renderers BEFORE adding the marker,
                // so Highlight() recolours the model parts but not the marker.
                // Held in locals until the end: if anything below fails, the
                // fallback primitive must not inherit a half-built model entry.
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    // Accessing .material makes a per-renderer copy, so
                    // Highlight() never touches the shared imported material.
                    partColors[rend] = rend.material.color;
                }

                // The FBX has no collider, and tapping raycasts against
                // colliders — give the model one covering the tower, dome
                // and antenna above it (2.2 wide, 2.3 tall, 2.2 deep,
                // centred at y = 1.15).
                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1.15f, 0f);
                    box.size = new Vector3(2.2f, 2.3f, 2.2f);
                }

                // Same white marker as the primitives, just above the
                // antenna tip (model top is ~2.24, so 2.5 sits on it).
                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "LabMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 2.5f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.ResearchLab] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.ResearchLab] = go;
                _baseColors[BuildingId.ResearchLab] = new Color(0.55f, 0.30f, 0.85f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Research Lab model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Research Lab FBX as a prefab. In a built
        /// player only assets under a Resources folder can be loaded by
        /// path, so for Android/iOS builds the FBX lives at
        /// Assets/_Project/Resources/Models/ResearchLab.fbx. In the
        /// Editor it loads straight from that same path, so Editor Play
        /// shows the model without moving the file.</summary>
        private static GameObject LoadResearchLabModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/ResearchLab");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/ResearchLab.fbx");
#else
            return null;
#endif
        }

        // Hospital (2026-11-09): same pattern as the Research Lab.
        // The model position (12, 0, 0) is the layout position
        // (30, 0) / 2.5, matching the other buildings' model
        // positions (see TryAddModelResearchLab). The marker is white
        // like the other buildings; the hospital's injured alert is
        // the roof light panel (see UpdateHospitalAlert), so the
        // two never conflict.
        private bool TryAddModelHospital()
        {
            var prefab = LoadHospitalModelPrefab();
            if (prefab == null) return false;

            GameObject go = null;
            try
            {
                go = Instantiate(prefab);
                go.name = "HospitalBuilding";
                go.transform.SetParent(_layoutRoot.transform, false);
                go.transform.localPosition = new Vector3(12f, 0f, 0f);
                go.transform.localScale = Vector3.one;

                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0)
                {
                    Destroy(go);
                    return false;
                }
                var list = new List<Renderer>();
                var partColors = new Dictionary<Renderer, Color>();
                foreach (var rend in renderers)
                {
                    list.Add(rend);
                    partColors[rend] = rend.material.color;
                }

                if (go.GetComponentInChildren<Collider>() == null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 1f, 0f);
                    box.size = new Vector3(2.2f, 2.1f, 2.2f);
                }

                var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                marker.name = "HospitalMarker";
                marker.transform.SetParent(go.transform, false);
                marker.transform.localPosition = new Vector3(0f, 2.5f, 0f);
                marker.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
                SetPrimitiveColor(marker.GetComponent<Renderer>(), Color.white);

                _modelRenderers[BuildingId.Hospital] = list;
                foreach (var pair in partColors)
                    _modelBaseColors[pair.Key] = pair.Value;
                _buildingObjects[BuildingId.Hospital] = go;
                _baseColors[BuildingId.Hospital] = new Color(0.95f, 0.95f, 0.95f);
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[BaseView] Hospital model failed to load, using primitive: " + e.Message);
                if (go != null) Destroy(go);
                return false;
            }
        }

        /// <summary>Load the Hospital FBX as a prefab. Same Resources /
        /// Editor pattern as the other buildings: in a built player the
        /// FBX lives at Assets/_Project/Resources/Models/Hospital.fbx.</summary>
        private static GameObject LoadHospitalModelPrefab()
        {
            var fromResources = Resources.Load<GameObject>("Models/Hospital");
            if (fromResources != null) return fromResources;
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Resources/Models/Hospital.fbx");
#else
            return null;
#endif
        }

        // Android magenta fix (2026-11-02): CreatePrimitive's default
        // material rendered as Unity's missing-shader magenta on the
        // phone, even though it looked coloured in the Editor. Assign an
        // explicit URP Lit material to every runtime primitive instead,
        // so the intended colour is carried by a shader that is present
        // in the URP Android build. Fall back to the primitive's own
        // material if URP Lit cannot be found (e.g. a Built-in project).
        private static void SetPrimitiveColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                var material = new Material(shader);
                SetMaterialColor(material, color);
                renderer.material = material;
            }
            else
            {
                SetMaterialColor(renderer.material, color);
            }
        }

        private static void SetMaterialColor(Material material, Color color)
        {
            if (material == null) return;
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        }

        private void Update()
        {
            // The reactor animation runs every frame, unlike the tap
            // handling below, which returns early when nothing is tapped.
            AnimateReactor();
            // Ambient life (2026-11-20): dish sweep, holo, vehicle.
            AnimateBaseLife();
            // Hospital alert (2026-11-09): the red pulsing sphere above
            // the Hospital when injured units are waiting to be healed.
            UpdateHospitalAlert();
            // Input gate (2026-11-13): the base's keyboard/pointer
            // handling must only run while the Base tab is showing.
            // This component lives on an always-active host, so
            // without the gate it kept answering drags on other
            // screens — in the boss lair, a drag on empty screen space
            // panned the hidden base camera, snapping the fight
            // camera back to the base. Same pattern as
            // ExteriorView._visible.
            if (!_visible) { _pointerDown = false; return; }
            // Arrow keys pan the base camera (PC). Same pattern as the
            // Map view: Keyboard when the Input System is enabled,
            // legacy Input otherwise.
            Vector3 keyPan = Vector3.zero;
#if ENABLE_INPUT_SYSTEM
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.rightArrowKey.isPressed) keyPan += CamRight;
                if (keyboard.leftArrowKey.isPressed) keyPan -= CamRight;
                if (keyboard.upArrowKey.isPressed) keyPan += CamGroundForward;
                if (keyboard.downArrowKey.isPressed) keyPan -= CamGroundForward;
            }
#else
            if (Input.GetKey(KeyCode.RightArrow)) keyPan += CamRight;
            if (Input.GetKey(KeyCode.LeftArrow)) keyPan -= CamRight;
            if (Input.GetKey(KeyCode.UpArrow)) keyPan += CamGroundForward;
            if (Input.GetKey(KeyCode.DownArrow)) keyPan -= CamGroundForward;
#endif
            if (keyPan != Vector3.zero)
            {
                keyPan.Normalize();
                AddPan(keyPan * PanSpeed * Time.deltaTime);
            }

            // Zoom (2026-11-18): mouse wheel in the Editor, two-finger
            // pinch on the phone — the Map view's block with its steps
            // scaled to the base's distances (default ~21 vs the Map's
            // ~107). While a pinch is in progress the one-finger press
            // is cancelled, so the gesture never pans or fires as a tap.
            bool pinching = false;
#if ENABLE_INPUT_SYSTEM
            var zoomMouse = UnityEngine.InputSystem.Mouse.current;
            if (zoomMouse != null)
            {
                // Step by SIGN, not magnitude (wheel units vary by
                // device/host — the Map view's 2026-11-15 lesson).
                float wheel = zoomMouse.scroll.ReadValue().y;
                if (wheel != 0f)
                    _camDistTarget = Mathf.Clamp(_camDistTarget - Mathf.Sign(wheel) * 2f, CamDistMin, CamDistMax);
            }
            var zoomTouch = UnityEngine.InputSystem.Touchscreen.current;
            if (zoomTouch != null)
            {
                Vector2 pinchA = Vector2.zero, pinchB = Vector2.zero;
                int pinchCount = 0;
                var allTouches = zoomTouch.touches;
                for (int i = 0; i < allTouches.Count && pinchCount < 2; i++)
                {
                    if (!allTouches[i].press.isPressed) continue;
                    if (pinchCount == 0) pinchA = allTouches[i].position.ReadValue();
                    else pinchB = allTouches[i].position.ReadValue();
                    pinchCount++;
                }
                if (pinchCount == 2)
                {
                    pinching = true;
                    float pinchDist = Vector2.Distance(pinchA, pinchB);
                    if (_pinchPrevDist > 0f)
                        _camDistTarget = Mathf.Clamp(_camDistTarget + (_pinchPrevDist - pinchDist) * 0.025f, CamDistMin, CamDistMax);
                    _pinchPrevDist = pinchDist;
                }
                else _pinchPrevDist = -1f;
            }
#else
            float wheelLegacy = Input.GetAxis("Mouse ScrollWheel");
            if (wheelLegacy != 0f)
                _camDistTarget = Mathf.Clamp(_camDistTarget - Mathf.Sign(wheelLegacy) * 2f, CamDistMin, CamDistMax);
            if (Input.touchCount == 2)
            {
                pinching = true;
                float pinchDist = Vector2.Distance(Input.GetTouch(0).position, Input.GetTouch(1).position);
                if (_pinchPrevDist > 0f)
                    _camDistTarget = Mathf.Clamp(_camDistTarget + (_pinchPrevDist - pinchDist) * 0.025f, CamDistMin, CamDistMax);
                _pinchPrevDist = pinchDist;
            }
            else _pinchPrevDist = -1f;
#endif
            // Keyboard zoom (PageUp / + and PageDown / - held): a
            // wheel-independent way to drive the same target.
#if ENABLE_INPUT_SYSTEM
            var zoomKeys = UnityEngine.InputSystem.Keyboard.current;
            if (zoomKeys != null)
            {
                if (zoomKeys.pageUpKey.isPressed || zoomKeys.equalsKey.isPressed)
                    _camDistTarget = Mathf.Clamp(_camDistTarget - 11f * Time.deltaTime, CamDistMin, CamDistMax);
                if (zoomKeys.pageDownKey.isPressed || zoomKeys.minusKey.isPressed)
                    _camDistTarget = Mathf.Clamp(_camDistTarget + 11f * Time.deltaTime, CamDistMin, CamDistMax);
            }
#else
            if (Input.GetKey(KeyCode.PageUp) || Input.GetKey(KeyCode.Equals))
                _camDistTarget = Mathf.Clamp(_camDistTarget - 11f * Time.deltaTime, CamDistMin, CamDistMax);
            if (Input.GetKey(KeyCode.PageDown) || Input.GetKey(KeyCode.Minus))
                _camDistTarget = Mathf.Clamp(_camDistTarget + 11f * Time.deltaTime, CamDistMin, CamDistMax);
#endif
            if (pinching)
            {
                _pointerDown = false;
                _isDrag = true; // a pinch release must not fire as a tap
            }
            TickZoom(Time.deltaTime);
            TickPanGlide(Time.deltaTime);

            // Pointer input: a press that barely moves is a TAP (select
            // a building or hide the panel); a press that moves past
            // the threshold is a DRAG (pan the camera) and must not
            // also fire as a tap on release. Input System note: Unity
            // throws InvalidOperationException if the legacy
            // UnityEngine.Input API is read while Player Settings >
            // Active Input Handler is set to Input System Package only.
            // Same pattern as the Map view: read Mouse/Touchscreen
            // when the new Input System is enabled, legacy Input
            // otherwise.
            bool pressed = false;   // pointer went down this frame
            bool released = false;  // pointer went up this frame
            bool held = false;      // pointer is down right now
            Vector2 screenPos = Vector2.zero;
            int touchPointerId = -1;
#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var touchscreen = UnityEngine.InputSystem.Touchscreen.current;
            // Touch takes precedence on the phone; mouse in the Editor.
            if (touchscreen != null && (touchscreen.primaryTouch.press.isPressed || touchscreen.primaryTouch.press.wasPressedThisFrame || touchscreen.primaryTouch.press.wasReleasedThisFrame))
            {
                pressed = touchscreen.primaryTouch.press.wasPressedThisFrame;
                released = touchscreen.primaryTouch.press.wasReleasedThisFrame;
                held = touchscreen.primaryTouch.press.isPressed;
                screenPos = touchscreen.primaryTouch.position.ReadValue();
                touchPointerId = (int)touchscreen.primaryTouch.touchId.ReadValue();
            }
            else if (mouse != null)
            {
                pressed = mouse.leftButton.wasPressedThisFrame;
                released = mouse.leftButton.wasReleasedThisFrame;
                held = mouse.leftButton.isPressed;
                screenPos = mouse.position.ReadValue();
            }
#else
            if (Input.touchCount > 0)
            {
                var touch = Input.GetTouch(0);
                pressed = touch.phase == TouchPhase.Began;
                released = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
                held = touch.phase == TouchPhase.Began || touch.phase == TouchPhase.Moved || touch.phase == TouchPhase.Stationary;
                screenPos = touch.position;
            }
            else
            {
                pressed = Input.GetMouseButtonDown(0);
                released = Input.GetMouseButtonUp(0);
                held = Input.GetMouseButton(0);
                screenPos = Input.mousePosition;
            }
#endif
            // UI taps never reach here — EventSystem filters them out.
            if (pressed && EventSystem.current != null)
            {
#if ENABLE_INPUT_SYSTEM
                if (touchPointerId >= 0 ? EventSystem.current.IsPointerOverGameObject(touchPointerId) : EventSystem.current.IsPointerOverGameObject()) { _pointerDown = false; return; }
#else
                if (Input.touchCount > 0 && EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId)) { _pointerDown = false; return; }
                if (Input.touchCount == 0 && EventSystem.current.IsPointerOverGameObject()) { _pointerDown = false; return; }
#endif
            }

            if (pressed)
            {
                _pointerDown = true;
                _isDrag = false;
                _pointerStartPos = screenPos;
                _pointerLastPos = screenPos;
            }
            else if (held && _pointerDown)
            {
                // Dragging: once the pointer has moved past the tap
                // threshold, pan the camera with the finger/mouse so
                // the ground follows the pointer (like dragging a map).
                Vector2 delta = screenPos - _pointerLastPos;
                _pointerLastPos = screenPos;
                if (!_isDrag && Vector2.Distance(screenPos, _pointerStartPos) > DragTapThresholdPx)
                {
                    _isDrag = true;
                }
                if (_isDrag && delta != Vector2.zero)
                {
                    AddPan(ScreenDeltaToWorld(delta));
                }
            }
            else if (released && _pointerDown)
            {
                _pointerDown = false;
                // A drag never fires as a tap — only a press that stayed
                // within the threshold selects a building or hides the
                // panel.
                if (_isDrag) return;
                HandleTap(screenPos);
            }
        }

        private Vector3 ScreenDeltaToWorld(Vector2 pixelDelta)
        {
            var cam = Camera.main;
            if (cam == null) return Vector3.zero;
            // Distance from the camera to the point it looks at (the
            // pan offset cancels out — the camera and its look-at move
            // together, so the distance is constant).
            float distance = Vector3.Distance(cam.transform.position, Vector3.zero + _panOffset);
            float worldPerPixel = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, (float)Screen.height);
            return CamRight * (-pixelDelta.x * worldPerPixel) + CamGroundForward * (pixelDelta.y * worldPerPixel);
        }

        private void AddPan(Vector3 delta)
        {
            _panGliding = false;
            _panOffset += delta;
            _panOffset.x = Mathf.Clamp(_panOffset.x, -PanLimitX, PanLimitX);
            _panOffset.z = Mathf.Clamp(_panOffset.z, -PanLimitZ, PanLimitZ);
            _panOffset.y = 0f;
            ApplyCamera();
        }

        private void ApplyCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.transform.position = _panOffset + BaseCameraPosition.normalized * _camDist;
            cam.transform.LookAt(Vector3.zero + _panOffset);
        }

        /// <summary>Glide the base camera so the given building
        /// sits at the look-at point — the onboarding tour calls
        /// this when Mbenga talks about a building. Manual pan
        /// input cancels the glide (see AddPan).</summary>
        public void FocusBuilding(BuildingId id)
        {
            if (!_buildingObjects.TryGetValue(id, out var root) || root == null) return;
            // Pan to the building's RENDERED centre, not the
            // root's transform position: the kit loaders recentre
            // each assembly by shifting the wrapper opposite its
            // authored bounds centre, so the root can sit a whole
            // building away from the visual — the Nexus root reads
            // down at the extractor tower, which is where the tour
            // camera went on "First, the Command Nexus" (Patrick's
            // video, 2026-11-30).
            // MESH renderers only: the Nexus kit also carries
            // effect renderers (its hologram particles), whose
            // bounds sprawl well past the building and dragged
            // this centre up toward the Foundry (Patrick's video,
            // 2026-11-30). The loaders' own bounds are mesh-based;
            // the aim must be too.
            var p = root.transform.position;
            var rends = root.GetComponentsInChildren<MeshRenderer>();
            if (rends.Length > 0)
            {
                var b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                p = b.center;
            }
            _panTarget = new Vector3(
                Mathf.Clamp(p.x, -PanLimitX, PanLimitX), 0f,
                Mathf.Clamp(p.z, -PanLimitZ, PanLimitZ));
            _panGliding = true;
            // The Nexus sits at the base centre, where the camera
            // already looks — a pan alone reads as no move at all
            // (Patrick's tour video, 2026-11-29: "when Dr. Mbenga
            // mentions the Nexus, move to the Nexus"). So a focus
            // also sets the zoom: close on the Nexus, the full-base
            // distance for every other building, which eases the
            // camera back out as the tour moves on.
            _camDistTarget = id == BuildingId.CommandNexus
                ? NexusFocusDist : CamDistDefault;
        }

        // Tour focus released (tour finished or skipped): ease
        // the zoom back to the full-base distance.
        public void ClearFocus()
        {
            _panGliding = false;
            _camDistTarget = CamDistDefault;
        }

        // Glide back to the wide full-base framing (centre, the
        // default distance) — the tour's "this is your base" beat.
        public void FocusOverview()
        {
            _panTarget = Vector3.zero;
            _panGliding = true;
            _camDistTarget = CamDistDefault;
        }

        // World position of the top centre of a building's
        // rendered bounds — where the tour's tap pointer hovers.
        public bool TryBuildingTop(BuildingId id, out Vector3 top)
        {
            top = Vector3.zero;
            if (!_buildingObjects.TryGetValue(id, out var root) || root == null) return false;
            var rends = root.GetComponentsInChildren<MeshRenderer>();
            if (rends.Length == 0) { top = root.transform.position; return true; }
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            top = new Vector3(b.center.x, b.max.y, b.center.z);
            return true;
        }

        // Pan glide easing, same shape as TickZoom.
        private void TickPanGlide(float dt)
        {
            if (!_panGliding) return;
            if ((_panOffset - _panTarget).sqrMagnitude < 0.0025f)
            {
                _panOffset = _panTarget;
                _panGliding = false;
                ApplyCamera();
                return;
            }
            _panOffset = Vector3.Lerp(_panOffset, _panTarget, 1f - Mathf.Exp(-6f * dt));
            _panOffset.y = 0f;
            ApplyCamera();
        }

        // Zoom easing (same as the Map view's TickZoom): glide the
        // current distance to the target, snapping the last hair.
        private void TickZoom(float dt)
        {
            if (Mathf.Abs(_camDistTarget - _camDist) < 0.05f)
            {
                if (_camDist != _camDistTarget)
                {
                    _camDist = _camDistTarget;
                    ApplyCamera();
                }
                return;
            }
            _camDist = Mathf.Lerp(_camDist, _camDistTarget, 1f - Mathf.Exp(-10f * dt));
            ApplyCamera();
        }

        private void HandleTap(Vector2 screenPos)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var ray = cam.ScreenPointToRay(screenPos);
            // Tap on a building opens its panel; a tap anywhere else on
            // the base (empty ground, or a ray that hits nothing) hides
            // any building panel that is showing. UI taps never reach
            // here — EventSystem filters them out above.
            bool hitBuilding = false;
            if (Physics.Raycast(ray, out var hit, 100f))
            {
                foreach (var pair in _buildingObjects)
                {
                    if (hit.transform == pair.Value.transform || hit.transform.IsChildOf(pair.Value.transform))
                    {
                        var def = _controller.BuildingDefinitions.Find(d => d.Id == pair.Key);
                        if (def != null) OnBuildingSelected?.Invoke(def);
                        hitBuilding = true;
                        break;
                    }
                }
            }
            if (!hitBuilding) OnEmptyBaseTapped?.Invoke();
        }

        /// <summary>Base grade pass (Patrick 2026-11-26, matching
        /// his AI-polished base reference): a global Volume that
        /// lives only while the Base tab is open - SetVisible
        /// enables it, so the Map (priority 15) and the lair (20)
        /// keep their own grades and nothing leaks (the item 8
        /// lesson). Priority 12 sits above this view's always-on
        /// Bloom volume (10), so while the base is open this
        /// profile's Bloom replaces it. ACES for the filmic
        /// highlight roll-off, a warm colour filter, and a stronger
        /// contrast / saturation lift than the Map's gentle grade -
        /// the reference look is warm, punchy and glossy. Tune the
        /// numbers here, one line each.</summary>
        private void BuildBasePostProcessing()
        {
            if (_basePostVolume != null) return;
            var postGo = new GameObject("Base Post Volume");
            _basePostVolume = postGo.AddComponent<Volume>();
            _basePostVolume.isGlobal = true;
            _basePostVolume.priority = 12f;
            _basePostVolume.enabled = false;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();

            var tonemapping = profile.Add<Tonemapping>();
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            var bloom = profile.Add<Bloom>();
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.85f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.6f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.7f;

            var color = profile.Add<ColorAdjustments>();
            color.active = true;
            color.postExposure.overrideState = true;
            // 0.35 while the grade was new (compensating ACES);
            // Patrick found the base still too bright against his
            // reference (2026-11-27), so exposure drops to 0.10 -
            // the whole Base view dims, dirt tint compounding on
            // the ground only.
            color.postExposure.value = 0.10f;
            color.contrast.overrideState = true;
            color.contrast.value = 13f;
            color.saturation.overrideState = true;
            color.saturation.value = 25f;
            color.colorFilter.overrideState = true;
            color.colorFilter.value = new Color(1.06f, 0.98f, 0.89f);

            _basePostVolume.profile = profile;
            // The volume starts (and stays) disabled: Patrick
            // prefers the ungraded, less-warm look (2026-11-27,
            // after seeing both on the new terrain). SetVisible
            // keeps it off; the profile above is preserved so
            // the grade can be revived in one line there.
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            // The base grade stays OFF (Patrick, 2026-11-27):
            // he prefers the ungraded, less-warm look — the
            // view a session used to open with before the grade
            // kicked in after a tab round-trip. The volume is
            // still built (BuildBasePostProcessing) so the
            // grade can return with a one-line change here.
            if (_basePostVolume != null) _basePostVolume.enabled = false;
            foreach (var go in _buildingObjects.Values) go.SetActive(visible);
            // The support vehicle hides with the buildings (fix
            // 2026-11-20): it is in neither the building list nor
            // the environment toggle, and this component's Update
            // runs on an always-active host, so on the Map tab it
            // kept driving its circuit around the castle in the
            // open (Patrick: "the rover is visible outside the
            // base"). SetVisible is called on every tab switch, so
            // it is the single choke point.
            if (_vehicle != null) _vehicle.SetActive(visible);
            // Becoming visible re-applies the base camera with the
            // pan recentred (2026-11-14): the camera is shared, and
            // the Map and lair leave it at their own poses, so the
            // Base tab must claim it back — otherwise the first
            // view of a session and every return kept whatever pose
            // was left over (the 'first view is off, click away and
            // back fixes it' bug). Mirrors the Map, which also
            // recentres on open.
            if (visible)
            {
                _panOffset = Vector3.zero;
                _camDist = CamDistDefault;
                _camDistTarget = CamDistDefault;
                ApplyCamera();
            }
        }

        /// <summary>Show or hide the base environment: the paved
        /// interior and the perimeter wall. The Map tab hides them
        /// (2026-11-13, Patrick: the Map view should stay as it was
        /// before the base redesign): on the Map the base is
        /// represented by ExteriorView's BaseMarker castle, which
        /// sits on the exterior terrain's flat base disc (r 42 — the
        /// whole compound footprint fits inside it); the base's wall
        /// and road paving would otherwise show around the castle.
        /// The ground mesh is not toggled here — since 2026-11-14
        /// it never shows at all (moon sand removed, BuildGround).
        /// The Route 2 base terrain IS toggled here, with the
        /// paving it replaces (2026-11-27).
        /// Buildings are toggled separately by SetVisible; rocks,
        /// props, debris and the planet stay as they were.</summary>
        public void SetEnvironmentVisible(bool visible)
        {
            if (_pavedGo != null) _pavedGo.SetActive(visible);
            if (_terrainGo != null) _terrainGo.SetActive(visible);
            foreach (var go in _wallPieces)
            {
                if (go != null) go.SetActive(visible);
            }
        }

        /// <summary>Show or hide the 13 horizon mountains. The Map tab
        /// hides them (they crowd the big map and take space the nodes,
        /// camps and future bases need); the Base tab shows them again
        /// (they frame the base view). The planet is untouched — it
        /// stays in the sky in both views.</summary>
        public void SetMountainsVisible(bool visible)
        {
            foreach (var go in _mountains)
            {
                if (go != null) go.SetActive(visible);
            }
        }

        private Material GhostMaterial()
        {
            if (_ghostMaterial != null) return _ghostMaterial;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return null;
            var mat = new Material(unlit);
            mat.name = "BuildingGhost";
            mat.color = new Color(0.35f, 0.85f, 1f, 0.32f);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            _ghostMaterial = mat;
            return mat;
        }

        private List<Renderer> RenderersFor(BuildingId id)
        {
            if (_modelRenderers.TryGetValue(id, out var list)) return list;
            var result = new List<Renderer>();
            if (_buildingObjects.TryGetValue(id, out var root) && root != null)
                result.AddRange(root.GetComponentsInChildren<Renderer>(true));
            return result;
        }

        private void SetGhost(BuildingId id, bool ghost)
        {
            if (ghost == _ghostedBuildings.Contains(id)) return;
            var rends = RenderersFor(id);
            if (ghost)
            {
                var mat = GhostMaterial();
                if (mat == null) return;
                foreach (var rend in rends)
                {
                    if (rend == null) continue;
                    if (!_ghostSavedMaterials.ContainsKey(rend))
                    {
                        _ghostSavedMaterials[rend] = rend.sharedMaterials;
                        _ghostSavedShadows[rend] = rend.shadowCastingMode;
                    }
                    var mats = new Material[rend.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    rend.sharedMaterials = mats;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _ghostedBuildings.Add(id);
            }
            else
            {
                foreach (var rend in rends)
                {
                    if (rend == null) continue;
                    if (_ghostSavedMaterials.TryGetValue(rend, out var mats))
                    {
                        rend.sharedMaterials = mats;
                        _ghostSavedMaterials.Remove(rend);
                    }
                    if (_ghostSavedShadows.TryGetValue(rend, out var mode))
                    {
                        rend.shadowCastingMode = mode;
                        _ghostSavedShadows.Remove(rend);
                    }
                }
                _ghostedBuildings.Remove(id);
            }
        }

        /// <summary>Sync every building's ghost state to its
        /// level: level 0 shows the hologram, a built building
        /// shows its real materials. Called at the end of Build
        /// and on every state refresh (Bootstrap.RefreshAll), so
        /// a building resolves the moment it is built.</summary>
        public void ApplyGhostStates()
        {
            if (_controller == null) return;
            foreach (var pair in _buildingObjects)
                SetGhost(pair.Key, _controller.State.GetLevel(pair.Key) == 0);
        }

        /// <summary>Highlight the selected building; locked buildings stay dim.</summary>
        public void Highlight(BuildingId selected, bool isLocked)
        {
            foreach (var pair in _buildingObjects)
            {
                // Ghosted (unbuilt) buildings keep their hologram
                // material — Highlight's colour writes live on
                // the real materials, which return on build.
                if (_ghostedBuildings.Contains(pair.Key)) continue;
                // Blender-model building: recolour each part from its own
                // stored colour, so the dome, ring and tower keep their own
                // colours instead of all flattening to the Nexus blue.
                if (_modelRenderers.TryGetValue(pair.Key, out var modelRends))
                {
                    foreach (var rend in modelRends)
                    {
                        if (rend == null) continue;
                        if (!_modelBaseColors.TryGetValue(rend, out var partColor)) continue;
                        if (pair.Key == selected)
                            SetMaterialColor(rend.material, isLocked ? new Color(0.4f, 0.4f, 0.4f) : partColor * 1.4f);
                        else
                            SetMaterialColor(rend.material, partColor);
                    }
                    continue;
                }

                var rend0 = pair.Value.GetComponent<Renderer>();
                if (rend0 == null) continue;
                if (pair.Key == selected)
                    SetMaterialColor(rend0.material, isLocked ? new Color(0.4f, 0.4f, 0.4f) : _baseColors[pair.Key] * 1.4f);
                else
                    SetMaterialColor(rend0.material, _baseColors[pair.Key]);
            }
        }
    }
}
