using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Expeditions;
using LunarDominion.Gear;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Onboarding tour 1 (2026-11-28, Patrick; design:
    /// files/Lunar-Dominion-Onboarding-Design-2026-11-27.md).
    /// Dr. Mbenga's dialogue box + the step machine + the
    /// starter-hero chooser. Slice 3 covered the base half of
    /// the tour (steps 0-7: intro, Nexus, production, recruit,
    /// the starter pick, the Hospital build, the locked sweep,
    /// Army assignment); slice 4 (2026-11-29) adds the Map
    /// half (steps 8-11: the guided camp fight, the gear
    /// equip beat, the first node occupation, the sign-off).
    ///
    /// Steps are STATE-BASED: a step completes when the game
    /// state says its lesson happened (8 Marines owned, the
    /// Hospital at level 1, the roster filled), never because
    /// a timer ran out. Progress persists in
    /// GameState.TutorialStep (-1 = the tour never applies to
    /// this save; 99 = finished or skipped). Skip is offered
    /// from the first line; skipping jumps TO the starter
    /// pick, never past it, and skipping after the pick ends
    /// the tour. Nothing is input-locked in this slice — the
    /// box guides, the player plays.</summary>
    public class TutorialView : MonoBehaviour
    {
        private enum StepKind { Tap, Action, Pick }
        private enum Phase { Lines, Objective, After }

        private sealed class StepDef
        {
            public StepKind Kind;
            public string[] Lines;
            public string[] AfterLines;
            // Middle: dock the box mid-screen for this step's
            // dialogue. Top: pin a slim bar to the very top —
            // steps whose work happens in a full-screen panel
            // (Army, later Heroes) need the whole panel clear
            // while Mbenga talks (Patrick, 2026-11-29).
            public bool Middle;
            public bool Top;
        }

        private const int PickStep = 4;
        // Tour 1's last built step is 10 (2026-12-11,
        // Patrick): the tour ends on the first farm's
        // DISPATCH, with the closing words riding as step
        // 10's AfterLines. Step 11's old sign-off def is
        // kept below for saves that still sit on it; the
        // per-frame heal stamps them done like any other
        // out-of-range step.
        private const int LastBuiltStep = 10;
        private const int StepDone = 99;
        // Tour 2 (Research, Nexus 5) runs on the same step
        // machine with its own step range and its own
        // persisted field (GameState.ResearchTourStep):
        // 20 = R1 the return, 21 = R2 build the Lab,
        // 22 = R3 the tree and the first research.
        private const int Tour2FirstStep = 20;
        private const int Tour2LastStep = 22;
        // Tour 3 (the lair, Nexus 10) runs on the same
        // machine again, persisted in GameState.LairTourStep:
        // 30 = L1 the return, 31 = L2 scrap a spare,
        // 32 = L3 level a keeper, 33 = L4 down to the lair,
        // 34 = L5 the strategy briefing — the tour ends
        // when the player opens the Boss Strategy page
        // from the lair door. (The L6 debrief was removed
        // 2026-12-07 at Patrick's direction: the strategy
        // page does all the work.) Script adopted by
        // Patrick 2026-12-06, L5 revised 2026-12-07.
        private const int Tour3FirstStep = 30;
        private const int Tour3LastStep = 34;
        private bool _tour3Active;
        // Tour 3 probes (Bootstrap-wired).
        public System.Func<bool> IsGearPanelOpen { get; set; }
        public System.Func<bool> IsLairEnterOpen { get; set; }
        public System.Func<bool> IsLairFighting { get; set; }
        public System.Func<bool> IsStrategyPageOpened { get; set; }
        public System.Action<int> SetLairGuidance { get; set; }
        // Per-step line overrides: a step whose script
        // branches on the player's facts (a locker with no
        // spares, a short hero bench)
        // swaps its Lines / AfterLines at entry or at the
        // branch moment. Clip overrides name the variant
        // lines' voice clips where the default
        // s{step}_{l|a}{index} naming would load the
        // mainline variant's clip instead.
        private string[] _linesOverride;
        private string[] _afterOverride;
        private string[] _afterClipOverride;
        private GameController _controller;

        /// <summary>The base view, for camera glides to the
        /// building a step is about (set by Bootstrap).</summary>
        public BaseView BaseView { get; set; }

        // Wired by Bootstrap: closes the building popup. Called
        // on every step entry (see EnterStep).
        public System.Action CloseBuildingPanel { get; set; }

        /// <summary>Whether the Map is on screen (set by
        /// Bootstrap; the Map steps word their objectives by
        /// it).</summary>
        public System.Func<bool> IsMapOpen { get; set; }

        // Screen-open probes for the bottom-menu cues
        // (Bootstrap-wired, like IsMapOpen).
        public System.Func<bool> IsArmyOpen { get; set; }
        public System.Func<bool> IsHeroesOpen { get; set; }
        public System.Func<bool> IsSkillsOpen { get; set; }
        private bool _skillsDropApplied;
        private bool _gearDropApplied;

        // Tour 2 wiring (2026-12-06): the Research tab's
        // open state (for step 22's nav chevron, the Army /
        // Heroes pattern) and the Base tab's (Tour 2's
        // trigger only fires while the player stands on
        // the Base, per the design doc).
        public System.Func<bool> IsResearchOpen { get; set; }
        public System.Func<bool> IsBaseOpen { get; set; }

        private Text _navChevron;

        /// <summary>The bottom nav (set by Bootstrap); each
        /// step locks the tabs its lesson does not need
        /// (2026-11-29, Patrick).</summary>
        public BottomNavView Nav { get; set; }

        // Wired by Bootstrap to the TopBar: while the tour
        // runs, the INBOX button is disabled (Patrick
        // 2026-11-30 — it opened over the tour and stayed up
        // across steps). EnterStep drives it.
        public System.Action<bool> SetInboxEnabled { get; set; }

        // The SHOP button follows the INBOX lock exactly
        // (2026-11-30): shut while the tour runs, freed at the
        // sign-off step.
        public System.Action<bool> SetShopEnabled { get; set; }

        // The DIRECTIVES button follows the same lock
        // (2026-12-12): the daily checklist is post-tour
        // content, like the Shop.
        public System.Action<bool> SetDirectivesEnabled { get; set; }

        // The name editor follows the same tour lock
        // (2026-12-05, Patrick): while the tour runs it
        // offers SAVE only — ACCOUNT and CANCEL disabled —
        // so the Step 0 rename can't detour into account
        // management (sign-out / delete) mid-tour.
        public System.Action<bool> SetNameEditorLocked { get; set; }

        // Wired by Bootstrap to the ArmyView: step 7 turns on
        // its gold guide chevron (CHOOSE → ASSIGN → + →
        // CONFIRM); every other step turns it off.
        public System.Action<bool> SetArmyGuidance { get; set; }
        public System.Action<int> SetHeroesGuidance { get; set; }
        // Tour 3's demonstration beats (2026-12-08
        // rework): the current line index and the
        // granted prop piece, fed to the Heroes screen
        // so the gear panel's arrows can walk the
        // scrap / level-up demonstration.
        public System.Action<int> SetHeroesGuideLine { get; set; }
        public System.Action<int, int> SetGearDemoPieces { get; set; }
        public System.Action RefreshGearPanel { get; set; }
        // The demonstration's two practice blades:
        // the first is scrapped by the tour, the
        // second levelled by it (2026-12-08).
        private int _demoScrapId;
        private int _demoKeeperId;

        // Wired by Bootstrap to the ExteriorView: step 8
        // turns on its gold guide chevron (FIND → CAMP →
        // Tier 1 → the camp → Send Army 1 → the tracker
        // row); every other step turns it off.
        public System.Action<int> SetMapGuidance { get; set; }
        public System.Action<bool> SetMusicDucked { get; set; }

        // Opening cinematic (2026-11-30): while the intro is
        // playing, the tour stays hidden — Splash, then the
        // cinematic, then Mbenga. Wired by Bootstrap.
        public System.Func<bool> IntroGate { get; set; }

        // Wired by Bootstrap to the ExteriorView: step 9
        // turns on its BASE return cue (Army 1 home from
        // the camp → head back to Base).
        public System.Action<bool> SetMapReturnCue { get; set; }

        // The guided camp's outcome, fed by
        // ExpeditionService.OnCampFightResolved.
        private bool _tourCampWon;
        private bool _tourCampLost;

        private GameObject _root;
        private GameObject _dialogue;
        private GameObject _portraitZone;
        private Text _nameText;
        private GameObject _namePlate;
        private Text _lineText;
        private AudioSource _voice;
        private bool _voiceDucked;
        private Text _tapHint;
        private Button _skipButton;

        // Two-tap skip (2026-12-06, Patrick): the SKIP
        // button sits in the same top-right corner as the
        // BACK buttons of the screens the tour sends the
        // player into (the Gear panel above all) - one
        // stray tap meant for BACK ended the whole tour a
        // step before the farming beat, twice in one
        // night. The first tap arms the button ("SURE?");
        // only a second tap inside the window skips.
        private bool _skipArmed;
        private float _skipArmUntil;
        private GameObject _chooser;
        private readonly Dictionary<UnitId, Button> _pickButtons = new Dictionary<UnitId, Button>();

        // World-space tap pointer (2026-11-30, Patrick): a big
        // gold chevron bobbing over the building a tour step
        // wants tapped, so a new player can find it.
        private GameObject _pointer;

        // The building Mbenga is currently discussing, as an
        // (int)BuildingId, or -1 for none. The world chevron
        // hovers over it. Set wherever the camera focus is
        // set (FocusForStep / FocusForLine), so the cue
        // follows the conversation — Dome, Lab, Helium,
        // Nova, Aegis included (Patrick 2026-11-30).
        private int _pointerBuilding = -1;

        private int _shownStep = int.MinValue;
        // True while Tour 2 (not Tour 1) is the running
        // tour: the machine then reads and writes
        // ResearchTourStep instead of TutorialStep.
        private bool _tour2Active;
        private int _lineIndex;
        private Phase _phase = Phase.Lines;

        private static readonly Color BoxColor = new Color(0.03f, 0.07f, 0.16f, 0.97f);
        private static readonly Color Accent = new Color(0.35f, 0.85f, 1f, 1f);
        private static readonly Color Gold = new Color(0.95f, 0.76f, 0.31f, 1f);
        private static readonly Color CardColor = new Color(0.05f, 0.11f, 0.24f, 1f);

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;

            _root = new GameObject("TutorialRoot", typeof(RectTransform));
            _root.transform.SetParent(canvas.transform, false);
            var rootRt = _root.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            BuildDialogue();
            BuildChooser();
            BuildPointer();
            _root.transform.SetAsLastSibling();

            ExpeditionService.OnCampFightResolved += OnCampFightResolved;
        }

        private void OnDestroy()
        {
            ExpeditionService.OnCampFightResolved -= OnCampFightResolved;
            if (_pointer != null) Destroy(_pointer);
        }

        private void BuildPointer()
        {
            _pointer = new GameObject("TourPointer");
            // Face the base camera (it sits on the (10,16,10)
            // diagonal, so a 45-degree yaw fronts it).
            _pointer.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            Material mat = null;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                mat = new Material(shader);
                var gold = new Color(1f, 0.78f, 0.08f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", gold);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", gold);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.SetColor("_EmissionColor", new Color(0.85f, 0.55f, 0.02f));
                    mat.EnableKeyword("_EMISSION");
                }
            }
            // A chevron of two angled bars — reads as "tap here"
            // from the base camera, no text needed. Colliders are
            // removed so the pointer never eats a building tap.
            for (int i = 0; i < 2; i++)
            {
                var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.name = i == 0 ? "PointerL" : "PointerR";
                var col = bar.GetComponent<Collider>();
                if (col != null) Destroy(col);
                bar.transform.SetParent(_pointer.transform, false);
                bar.transform.localScale = new Vector3(3.4f, 0.8f, 0.8f);
                bar.transform.localPosition = new Vector3(i == 0 ? -1.18f : 1.18f, 0f, 0f);
                bar.transform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? -42f : 42f);
                if (mat != null) bar.GetComponent<Renderer>().material = mat;
            }
            _pointer.SetActive(false);
        }

        private void UpdatePointer(int step)
        {
            if (_pointer == null) return;
            bool show = IsVisibleStep(step) && _pointerBuilding >= 0;
            if (!show || BaseView == null
                || !BaseView.TryBuildingTop((BuildingId)_pointerBuilding, out var top))
            {
                _pointer.SetActive(false);
                return;
            }
            float bob = Mathf.Sin(Time.time * 2.6f) * 0.9f;
            _pointer.transform.position = top + new Vector3(0f, 3.6f + bob, 0f);
            _pointer.SetActive(true);
        }

        private void OnCampFightResolved(BattleResult result)
        {
            if (result == null) return;
            if (result.Victory) { _tourCampWon = true; _tourCampLost = false; }
            else _tourCampLost = true;
        }

        // ------------------------------------------------ dialogue box

        // Gold frame (Patrick 2026-12-06, option D): four
        // thin strips parented to the box itself, so the
        // frame follows every layout the box takes.
        // Strips, not an Outline - an Outline on a solid
        // panel floods the whole quad.
        private void BuildBoxFrame()
        {
            FrameStrip("FrameTop", new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -3f), Vector2.zero);
            FrameStrip("FrameBottom", Vector2.zero, new Vector2(1f, 0f),
                Vector2.zero, new Vector2(0f, 3f));
            FrameStrip("FrameLeft", Vector2.zero, new Vector2(0f, 1f),
                Vector2.zero, new Vector2(3f, 0f));
            FrameStrip("FrameRight", new Vector2(1f, 0f), Vector2.one,
                new Vector2(-3f, 0f), Vector2.zero);
        }

        private void FrameStrip(string name, Vector2 aMin, Vector2 aMax,
            Vector2 oMin, Vector2 oMax)
        {
            var go = UIHelpers.Panel(_dialogue, name, Gold, aMin, aMax, oMin, oMax);
            var img = go.GetComponent<Image>();
            if (img != null) img.raycastTarget = false;
        }

        private void BuildDialogue()
        {
            _dialogue = UIHelpers.Panel(_root, "MbengaBox", BoxColor,
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.235f),
                Vector2.zero, Vector2.zero);
            BuildBoxFrame();

            // Portrait: Mbenga's picture if it has been dropped
            // into Resources, the initial disc otherwise.
            _portraitZone = UIHelpers.Panel(_dialogue, "PortraitZone", new Color(0.06f, 0.14f, 0.28f, 1f),
                new Vector2(0.008f, 0.07f), new Vector2(0.108f, 0.93f),
                Vector2.zero, Vector2.zero);
            var portraitZone = _portraitZone;
            var tex = Resources.Load<Texture2D>("Textures/Mbenga");
            if (tex != null)
            {
                var imgGo = new GameObject("Portrait", typeof(RectTransform));
                imgGo.transform.SetParent(portraitZone.transform, false);
                var raw = imgGo.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                var rt = imgGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            else
            {
                var initial = UIHelpers.Label(portraitZone, "PortraitInitial", "M", 64,
                    Accent, TextAnchor.MiddleCenter);
                initial.raycastTarget = false;
            }

            // Name plate (Patrick 2026-12-06, option D):
            // the speaker's name rides a gold chip instead
            // of floating as plain text, so the eye lands
            // on who is talking before the line itself.
            _namePlate = UIHelpers.Panel(_dialogue, "NamePlate", Gold,
                new Vector2(0.118f, 0.685f), new Vector2(0.318f, 0.965f),
                Vector2.zero, Vector2.zero);
            var plateImg = _namePlate.GetComponent<Image>();
            if (plateImg != null) plateImg.raycastTarget = false;

            _nameText = UIHelpers.Label(_dialogue, "Name", "DR. MBENGA", 24,
                new Color(0.03f, 0.07f, 0.16f, 1f), TextAnchor.MiddleLeft);
            _nameText.fontStyle = FontStyle.Bold;
            _nameText.raycastTarget = false;
            _nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            Place(_nameText, 0.125f, 0.685f, 0.85f, 0.965f);

            _lineText = UIHelpers.Label(_dialogue, "Line", "", 26,
                Color.white, TextAnchor.UpperLeft);
            _lineText.verticalOverflow = VerticalWrapMode.Overflow;
            _lineText.raycastTarget = false;
            Place(_lineText, 0.125f, 0.10f, 0.97f, 0.62f);

            _tapHint = UIHelpers.Label(_dialogue, "TapHint", "tap ▼", 20,
                Accent, TextAnchor.LowerRight);
            _tapHint.raycastTarget = false;
            Place(_tapHint, 0.88f, 0.04f, 0.99f, 0.22f);

            // The invisible advance button covers the box; the
            // Skip button is added after it so it stays on top.
            var advance = UIHelpers.Button(_dialogue, "Advance", "", 1,
                new Color(0f, 0f, 0f, 0f), Color.clear);
            Place(advance, 0f, 0f, 1f, 1f);
            advance.onClick.AddListener(OnAdvance);

            _skipButton = UIHelpers.Button(_dialogue, "Skip", "SKIP ▸", 20,
                new Color(0.10f, 0.20f, 0.38f, 1f), Color.white);
            Place(_skipButton, 0.905f, 0.72f, 0.992f, 0.95f);
            _skipButton.onClick.AddListener(OnSkip);
            // Mbenga's voice (Patrick 2026-11-30): one
            // AudioSource for the whole tour; PlayLineVoice
            // swaps the clip per displayed line.
            _voice = gameObject.AddComponent<AudioSource>();
            _voice.playOnAwake = false;

            _dialogue.SetActive(false);
        }

        // ------------------------------------------------ starter chooser

        private void BuildChooser()
        {
            _chooser = UIHelpers.Panel(_root, "StarterChooser", new Color(0f, 0f, 0f, 0.65f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var title = UIHelpers.Label(_chooser, "Title", "CHOOSE YOUR OFFICER", 36,
                Color.white, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            title.raycastTarget = false;
            Place(title, 0.1f, 0.86f, 0.9f, 0.97f);

            var heroes = new[]
            {
                new { Id = UnitId.HeroReyes, Pitch = "Steady, hard to kill, first through the door." },
                new { Id = UnitId.HeroVega, Pitch = "Hits like a truck, folds like paper. Keep him behind the line." },
                new { Id = UnitId.HeroOkafor, Pitch = "A wall that shoots back. Nothing gets past him in a hurry." }
            };
            for (int i = 0; i < heroes.Length; i++)
            {
                float left = 0.035f + i * 0.325f;
                BuildPickCard(heroes[i].Id, heroes[i].Pitch, left, left + 0.305f);
            }
            _chooser.SetActive(false);
        }

        private void BuildPickCard(UnitId id, string pitch, float left, float right)
        {
            var def = _controller.UnitDefinitions.Find(d => d.Id == id);
            var card = UIHelpers.Panel(_chooser, "Card_" + id, CardColor,
                new Vector2(left, 0.16f), new Vector2(right, 0.84f),
                Vector2.zero, Vector2.zero);

            var portraitZone = UIHelpers.Panel(card, "PortraitZone", new Color(0.06f, 0.14f, 0.28f, 1f),
                new Vector2(0.28f, 0.58f), new Vector2(0.72f, 0.96f),
                Vector2.zero, Vector2.zero);
            var tex = HeroIconTexture(id);
            if (tex != null)
            {
                var imgGo = new GameObject("Portrait", typeof(RectTransform));
                imgGo.transform.SetParent(portraitZone.transform, false);
                var raw = imgGo.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                var rt = imgGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            var name = UIHelpers.Label(card, "Name", def != null ? def.DisplayName : id.ToString(), 28,
                Color.white, TextAnchor.MiddleCenter);
            name.fontStyle = FontStyle.Bold;
            name.raycastTarget = false;
            Place(name, 0.04f, 0.47f, 0.96f, 0.57f);

            string stats = def != null
                ? def.Class + "\nHP " + def.BaseHealth + " · ATK " + def.BaseAttack +
                  " · DEF " + def.BaseDefense + " · SPD " + def.BaseSpeed
                : "";
            var statText = UIHelpers.Label(card, "Stats", stats, 22,
                Accent, TextAnchor.MiddleCenter);
            statText.raycastTarget = false;
            Place(statText, 0.04f, 0.30f, 0.96f, 0.47f);

            // The hero's role line, read from the same source
            // as the Heroes menu's bio header (2026-12-08) so
            // the pick card and the menu always agree.
            var roleText = UIHelpers.Label(card, "Role", HeroesView.RoleLineFor(id), 19,
                new Color(0.22f, 0.78f, 0.94f), TextAnchor.MiddleCenter);
            roleText.fontStyle = FontStyle.Bold;
            roleText.raycastTarget = false;
            Place(roleText, 0.04f, 0.235f, 0.96f, 0.305f);

            var pitchText = UIHelpers.Label(card, "Pitch", pitch, 21,
                Color.white, TextAnchor.UpperCenter);
            pitchText.verticalOverflow = VerticalWrapMode.Overflow;
            pitchText.raycastTarget = false;
            Place(pitchText, 0.06f, 0.03f, 0.94f, 0.225f);

            var pick = UIHelpers.Button(card, "Pick", "", 1,
                new Color(0f, 0f, 0f, 0f), Color.clear);
            Place(pick, 0f, 0f, 1f, 1f);
            var captured = def;
            pick.onClick.AddListener(() => OnPick(captured));
            _pickButtons[id] = pick;
        }

        private static Texture2D HeroIconTexture(UnitId id)
        {
            string path = null;
            switch (id)
            {
                case UnitId.HeroReyes: path = "Textures/HeroIcon_Reyes"; break;
                case UnitId.HeroVega: path = "Textures/HeroIcon_Vega"; break;
                case UnitId.HeroOkafor: path = "Textures/HeroIcon_Okafor"; break;
                case UnitId.HeroWard: path = "Textures/HeroIcon_Ward"; break;
            }
            return path != null ? Resources.Load<Texture2D>(path) : null;
        }

        // ------------------------------------------------ step machine

        private StepDef CurrentStep()
        {
            switch (_shownStep)
            {
                case 0:
                    return new StepDef
                    {
                        // Action, not Tap (2026-11-30, Patrick): the
                        // intro's last line asks for a name, and the
                        // tour now WAITS for one — the step completes
                        // only once the player has renamed themselves
                        // off the default "Commander" (the same test
                        // the account-binding name gate uses, so a
                        // tour player never meets that gate cold).
                        Kind = StepKind.Action,
                        Lines = new[]
                        {
                            "Welcome to Vesper, Commander. I'm Dr. Mbenga — I'll be your guide for this tour of Lunar Dominion.",
                            "Vesper doesn't coddle anyone, Commander. Air that's poison to us, killing cold, and wildlife with strong opinions about neighbours.",
                            "But the soil is rich: Biomass, Alloy, Helium-3 — everything a base needs to grow.",
                            "Grow the base, feed the Nexus — and mind the lava tubes south of here. The first survey crews swore something sleeps down there: a machine from the Architects' time, a colossus of rust and patience. Rumours, Commander. Probably. We will not be visiting it today.",
                            "This is your base. Or it will be. Four buildings standing, five holograms, and a lot of dust. Let's fix that.",
                            "'Commander' is just what the roster calls you. Tap your name up top, make it your own."
                        }
                    };
                case 1:
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "First, the Command Nexus — the heart of this whole place. Power, fabricators, even my brain runs through it.",
                            "One rule above all: nothing here outgrows the Nexus. It grows — everything grows.",
                            "And hear this early, because it's cheaper learned now: level everything, not just the Nexus. A level-one Dome feeding a level-ten Nexus is a bottleneck with a view. The base grows together, or it limps."
                        }
                    };
                case 2:
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "The Hydroponics Dome — grows our Biomass. Food, feedstock, half of everything we'll ever build.",
                            "And it never sleeps. It'll tick along even while you're away.",
                            "The Alloy Extractor pulls metal straight out of the ground.",
                            "Biomass, Alloy, Helium-3, Energy — those four numbers up top? That's your whole economy, Commander.",
                            "Energy's the fourth — it pays for every march and every fight, and the tank refills at midnight, full, whether you spent it wisely or not.",
                            "Now, fair warning — the Hydroponics Dome and the Extractor pay a wage, not a fortune. Steady work, day and night, but a commander doesn't get rich staying home.",
                            "The real hauls are out on the surface. We'll get there."
                        }
                    };
                case 3:
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Lines = new[]
                        {
                            "The Marine Foundry — your barracks. Everything that fights for you starts here.",
                            "For now it offers one soldier: the Scout Marine. Forty Biomass a head, ready the moment you ask.",
                            "Recruit me a full squad — eight of them. Keep tapping Recruit until we have eight."
                        }
                    };
                case PickStep:
                    return new StepDef
                    {
                        Kind = StepKind.Pick,
                        Lines = new[]
                        {
                            "Now — every commander needs an officer at their side. The program covers your first. Choose well."
                        },
                        AfterLines = new[]
                        {
                            "Good choice, Commander. They report to you now. The other two will cost you — everything does, eventually."
                        }
                    };
                case 5:
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Lines = new[]
                        {
                            "That ghost on the east street is the Hospital — designed, but not built.",
                            "Tap it and hit Build. First construction's free — the fabricators are already paid for."
                        },
                        AfterLines = new[]
                        {
                            "Now the good news. When my Marines fall out there, they're injured — not dead.",
                            "They wait here. Healing's instant and cheap: twenty Biomass brings a Scout Marine back whole.",
                            "Nobody you recruit is ever wasted, Commander. Not on my watch."
                        }
                    };
                case 6:
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "West street: the Research Lab. Still a hologram — it wakes when your Nexus reaches level 5.",
                            "When it does, I'll come back and walk you through it myself. Research is worth the wait.",
                            "The rest stay holograms — for now.",
                            "The Helium-3 Harvester wakes at Nexus 4 — fuel for the good stuff.",
                            "The Nova Arsenal at Nexus 5 — ranged troops. Remember them in about two minutes.",
                            "The Aegis Motor Pool at Nexus 8 — armour, walkers, the heavy end of the argument.",
                            "Every one of those is a Nexus problem. Grow the Nexus, Commander, and the base follows.",
                            "And once they stand — keep them levelled, all of them. A base is only as strong as its weakest building.",
                            // The INBOX mention lives here, right
                            // before step 7's "Open the MENU, then
                            // Army" — moved out of step 2 at
                            // Patrick's direction (2026-11-30).
                            "See the INBOX button up top? Every report lands there — marches, fights, all of it. It's locked while we're on this walk; it'll be open once you're on your own."
                        }
                    };
                case 7:
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "Open the MENU, then Army. One thing the Foundry doesn't tell you: recruits report to a pool.",
                            "A Marine in the pool is a Marine on leave. They only march once you assign them.",
                            "Army 1 — your first, and for now your only. Add all eight Marines — and your officer beside them. One hero per army, and an army is stronger for one.",
                            "Then hit CONFIRM ARMY, bottom right. On this screen nothing is real until you confirm it."
                        },
                        AfterLines = new[]
                        {
                            "At your Nexus level an army holds twenty. Armies 2 and 3 wake at Nexus 10 and 20.",
                            "And when a barracks levels up, new tiers open — your best veteran can be promoted straight into them. Experience is never wasted here, Commander.",
                            "Nine is plenty for today."
                        }
                    };
                case 8:
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "Everything you've built points out there. Open the Map — MENU, then Map.",
                            "Those skull-marked camps hold Biomass, Alloy, and salvage — and they bite. Start with a tier-1 camp. Send Army 1, officer and all.",
                        },
                        AfterLines = new[]
                        {
                            "Clean work. The full report is in your Inbox — spoils, experience, all of it.",
                            "And experience counts: fights are how Marines level up. That army of yours is a little less green than it was this morning.",
                        },
                    };
                case 9:
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "One more thing from that camp: your squad came back with more than a story. Check your Inbox later — there's a piece of gear in the spoils.",
                            "Gear is half of what makes an officer dangerous. Gear in a locker, though, helps nobody.",
                            "Put it on your officer. Heroes menu, their portrait, then GEAR — the rest will make sense when you see it.",
                        },
                        AfterLines = new[]
                        {
                            "There it is. From here on, every camp and every cave can drop gear — keep what makes your officers stronger, scrap what doesn't.",
                            "Scrap becomes Salvage, and Salvage levels gear up. That part I'll teach properly when you're deeper in — Nexus 10, or thereabouts.",
                            "While you're on their page — tap SKILLS, beside the GEAR button. Every skill your officer owns is listed there: what it does, and how long it rests between uses.",
                            "Their record's on the left of that screen, too — who they are, and what they're for. Read it. A commander who knows their officers wins fights before they start.",
                        },
                    };
                case 10:
                    var farmLines = new List<string>
                    {
                        "That's the loop, commander: build, recruit, fight, harvest. One more piece — your army can hold ground, not just take it.",
                        "Back to the Map — MENU, then Map. Tap a green Biomass spring and send Army 1 to occupy it. They'll gather while you do other things.",
                    };
                    if (HasInjuredMarine())
                        farmLines.Add("And if anyone came back hurt from that camp — the Hospital earns its keep today. Wounded Marines heal there. Officers are tougher; they shake it off on their own.");
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = farmLines.ToArray(),
                        // The sign-off (2026-12-11, Patrick):
                        // the tour ends on the dispatch, so
                        // the closing words ride here — the
                        // background-completion and Inbox
                        // lesson, then the old step 11
                        // forward look (Lab at 5, rumours at
                        // 10), folded in. When these lines run
                        // out, NextStep stamps the tour done
                        // and every lock lets go.
                        AfterLines = new[]
                        {
                            "And off they go. Don't wait on them, commander — that march finishes on its own, whether you're watching or not.",
                            "When the harvest's in, the report lands in your INBOX — the button up top, open to you from now on. Every march, every fight, every harvest: it all lands there.",
                            "That's the tour. Base, army, map, gear — you have the shape of it, and from here every screen is yours.",
                            "One last thing before I go. The moment we finish here, a list appears on the left of your screen — my suggestions, commander. Whatever this base needs most, that's where you'll find it.",
                            "Use it. Tap an item on that list and it takes you straight to the work — no hunting through menus. If it's on the list, it's worth doing.",
                            "Grow the Nexus and the rest of Vesper opens up: the Research Lab at Nexus 5, more armies, bigger game. I'll check in when the Lab's ready for you.",
                            "And when your Nexus reaches level 10, come back to me — we'll talk about the rumours under the lava tubes. Questions will keep. The moon won't. Good hunting.",
                        },
                    };
                case 11:
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "That's the tour, commander. Base, army, map, gear — you have the shape of it.",
                            "Grow the Nexus and the rest of Vesper opens up: the Research Lab at Nexus 5, more armies, bigger game. I'll check in when the Lab's ready for you.",
                            "And when your Nexus reaches level 10, come back to me. We'll talk about the rumours under the lava tubes — and what you're going to do about them.",
                            "Questions will keep. The moon won't. Good hunting.",
                        },
                    };
                case 20:
                    // Tour 2, R1 — the return (Tap). Line 1 is
                    // phrased for both audiences (2026-12-06):
                    // a fresh Nexus 5 hears the news; a
                    // catch-up account (LordGarth, Nexus 9
                    // before the tour existed) hears history.
                    // The Nov 27 script's "just hit level 5"
                    // would be stale for the second group.
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "Commander — look at this place. Ever since your Nexus hit level 5, the west street has been open for business.",
                            "Come. Your laboratory is waiting."
                        }
                    };
                case 21:
                    // Tour 2, R2 — build the Lab (Action).
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Lines = new[]
                        {
                            "The Research Lab. Tap it, and hit Build — first construction is free, as always."
                        }
                    };
                case 22:
                    // Tour 2, R3 — the tree and the first
                    // research (Action, TOP layout like Tour
                    // 1's screen steps). One script line was
                    // corrected against the code (2026-12-06):
                    // research completion sends NO Inbox
                    // report in the current game, so the
                    // wrap-up no longer promises one.
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "MENU, then Research. Three branches, Commander.",
                            "Base makes your economy stronger. Combat makes your soldiers stronger. Expeditions makes every trip out there pay better.",
                            "Every node has five levels.",
                            "Start simple: Hydroponics Efficiency. Your Dome grows 3% more Biomass per level — forever.",
                            "A hundred and fifty Biomass, a hundred Alloy. Tap it, then Start Research."
                        },
                        AfterLines = new[]
                        {
                            "Two rules. One research at a time — my lab has one bench, and I guard it jealously.",
                            "And a node can never out-level the Lab itself. A level-3 node needs a level-3 Lab.",
                            "Research keeps working whether you're watching, asleep, or gone. It finishes on its own — and the level is yours to keep.",
                            "That's the lab's promise."
                        }
                    };
                case 30:
                    // Tour 3, L1 — the return, and a rumour
                    // kept (Tap).
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Lines = new[]
                        {
                            "Commander. Nexus level 10. You kept your side of the bargain — so here's mine.",
                            "Remember the rumours I mentioned? Something old, sleeping under the lava tubes. I owe you the truth of it: the rumours undersold it.",
                            "It's a machine, Commander. A war machine from the Architects' time — the one your map calls Morbius 3. It has been down there a very long while, and it does not care for visitors.",
                            "Before we go knocking, though — your officers. What they've been wearing is about to matter a great deal more. Come. The gear locker first."
                        }
                    };
                case 31:
                    // Tour 3, L2 — scrap what doesn't serve
                    // (Tap, TOP layout over the Heroes
                    // screen). HANDS-ON (2026-12-15,
                    // Patrick: the scripted auto-scrap
                    // wasn't teaching — the player never
                    // pressed anything): two practice
                    // blades are granted at entry; the
                    // first selects itself in the gear
                    // panel, and at the directive line the
                    // tour waits for the player's own tap
                    // on SCRAP (Update polls for it). The
                    // chevron points at the button.
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Top = true,
                        Lines = new[]
                        {
                            "Heroes menu. Pick an officer — any officer — and open their GEAR.",
                            "First, a gift from the fabricators: two practice blades, run up for this lesson. Watch what they're really for.",
                            "See the pieces nobody's wearing? Every spare in that list is two things at once: a tool you might use, or Salvage waiting to happen.",
                            "And scrapping is the only way Salvage comes. This one's dust — tap SCRAP on its card, Commander.",
                            "There. Ten Salvage, out of a piece that was gathering dust."
                        }
                    };
                case 32:
                    // Tour 3, L3 — Salvage makes steel
                    // stronger (Tap, TOP). HANDS-ON like
                    // step 31: the second blade selects
                    // itself, and at the directive line
                    // the tour waits for the player's own
                    // tap on LEVEL UP, paid from the
                    // scrap's proceeds. The LOCK beat
                    // keeps its chevron at line 3.
                    return new StepDef
                    {
                        Kind = StepKind.Tap,
                        Top = true,
                        Lines = new[]
                        {
                            "Now spend it. The other blade — watch its card.",
                            "Four Salvage takes a one-star piece to +1. Tap LEVEL UP on its card.",
                            "Every level makes its main strength stronger. Pieces climb to +12, no further — and at +4, +8, and +12, one of its smaller strengths grows too.",
                            "That blade's a keeper now. So: LOCK. A locked piece can't be scrapped — lock the keepers, Commander, and the clutter can go without fear.",
                            "And when the locker fills with one-star clutter, SCRAP ALL 1★ clears it in one go. It asks twice — the first tap arms it. Even I don't scrap in bulk by accident.",
                            "Remember the shape of it: fights drop gear, spares become Salvage, Salvage levels the keepers. Nothing wasted. That's the whole economy of war, Commander.",
                            "And you won't want for material: the lair below pays a piece of gear for every victory. That's your mine, Commander — it just fights back."
                        }
                    };
                case 33:
                    // Tour 3, L4 — down to the lair (Action,
                    // TOP layout like step 8's map work). A
                    // short bench (fewer than three heroes)
                    // appends a fifth line at entry.
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "Now — the map. Open it, tap FIND, then LAIR.",
                            "There. It only shows itself to a Nexus of level 10 or better. It was there all along, Commander. You just weren't ready to see it.",
                            "The ladder, Commander: fifteen stages of that machine, each one meaner than the last. Stage 1 costs 50 energy — and a win pays 30% of the cost back into your reserve.",
                            "One rule above all: officers only. No Marines go down there. Pick up to three of your heroes — a fourth chair unlocks when you reach stage 10 of the ladder itself."
                        }
                    };
                case 34:
                    // Tour 3, L5 — the strategy briefing
                    // (Action, played over the lair enter
                    // screen). Mbenga names the rewards and
                    // the value, then points at the BOSS
                    // STRATEGY button on the lair door; the
                    // beat — and the tour — completes when
                    // the player opens the strategy page.
                    // The page carries the whole fight
                    // lesson (Patrick 2026-12-07: no spoken
                    // mechanics, no post-fight debrief).
                    return new StepDef
                    {
                        Kind = StepKind.Action,
                        Top = true,
                        Lines = new[]
                        {
                            "We're here. Before you knock, know what a victory pays: one piece of gear, every time it falls — experience for your officers, resources for the base, and a third of the energy back.",
                            "And know why it matters: levels make an officer ready, Commander — gear makes them dangerous. And gear like this is won, not found. This ladder is the only mint.",
                            "How the machine fights — its tells, its tricks, its drones — is written up for you. Tap BOSS GUIDE, there on the door. Read it before you knock.",
                            "Then knock when you're ready. I'll be here when it's done — win or lose."
                        }
                    };
                default:
                    return null;
            }
        }

        private bool HasInjuredMarine()
        {
            var s = _controller != null ? _controller.State : null;
            if (s == null || s.Injured == null) return false;
            foreach (var u in s.Injured)
                if (u != null && u.Id == UnitId.ScoutMarine) return true;
            return false;
        }

        /// <summary>The target kind of an army's active march
        /// (a MapPointKind value), or -99 when it is home or
        /// the record is unavailable.</summary>
        private int MarchKind(int slot)
        {
            var s = _controller != null ? _controller.State : null;
            if (s == null || s.MarchPhase == null || s.MarchTargetKind == null) return -99;
            if (slot >= s.MarchPhase.Length || slot >= s.MarchTargetKind.Length) return -99;
            return s.MarchPhase[slot] != 0 ? s.MarchTargetKind[slot] : -99;
        }

        private bool MapOpen() => IsMapOpen != null && IsMapOpen();

        // A step value the dialogue box shows for: Tour 1's
        // 0-10 or Tour 2's 20-22. Everything else (armed,
        // done, not-applicable) keeps the box hidden and the
        // tour locks released.
        private static bool IsVisibleStep(int step)
        {
            return (step >= 0 && step <= LastBuiltStep)
                || (step >= Tour2FirstStep && step <= Tour2LastStep)
                || (step >= Tour3FirstStep && step <= Tour3LastStep);
        }

        private bool PredicateMet()
        {
            var state = _controller.State;
            switch (_shownStep)
            {
                case 0:
                    return state.EffectiveUsername != "Commander";
                case 3:
                    return _controller.Recruitment.CountOwned(UnitId.ScoutMarine) >= 8;
                case 5:
                    return state.GetLevel(BuildingId.Hospital) >= 1;
                case 7:
                    int marines = 0;
                    bool hero = false;
                    var roster = state.GetRoster(0);
                    if (roster != null)
                    {
                        foreach (var unit in roster)
                        {
                            if (unit.Id == UnitId.ScoutMarine) marines++;
                            if (state.StarterHeroId != 0 && (int)unit.Id == state.StarterHeroId) hero = true;
                        }
                    }
                    return marines >= 8 && hero;
                case 8:
                    return _tourCampWon;
                case 9:
                    // Any equipped piece counts (Patrick, 2026-11-30):
                    // the camp's 25% trickle can beat the rigged
                    // Weapon to the spoils and land as another slot
                    // (his run dropped a Helmet) — the beat teaches
                    // equipping, not the slot.
                    if (state.StarterHeroId == 0 || _controller.Gear == null) return false;
                    for (int s = 0; s < 6; s++)
                        if (_controller.Gear.EquippedPiece(state.StarterHeroId, (GearSlot)s) != null) return true;
                    return false;
                case 21:
                    // Tour 2, R2: the Lab stands.
                    return state.GetLevel(BuildingId.ResearchLab) >= 1;
                case 22:
                    // Tour 2, R3: a research is running, or any
                    // node already stands levelled — state-based,
                    // like every other beat, so a catch-up
                    // account that researched long ago completes
                    // on its own facts.
                    if (_controller.Research == null) return false;
                    if (_controller.Research.IsResearching) return true;
                    foreach (ResearchId rid in System.Enum.GetValues(typeof(ResearchId)))
                    {
                        if (rid == ResearchId.None) continue;
                        if (_controller.Research.GetLevel(rid) >= 1) return true;
                    }
                    return false;
                case 10:
                    // Dispatch (Patrick 2026-12-11): the tour
                    // ends when the first farm is SENT — the
                    // march record stands with a resource-node
                    // target. It no longer rides along to the
                    // arrival (the 2026-11-30 rule): Mbenga's
                    // AfterLines explain that the march
                    // finishes in the background with its
                    // report in the Inbox, and the tour lets
                    // go — full navigation and the suggestions
                    // rail unlock the moment he finishes
                    // talking. (The first farm itself runs 5
                    // seconds, so the lesson lands at once.)
                    int mk10 = MarchKind(0);
                    return mk10 >= 0 && mk10 <= 2;
                case 33:
                    // Tour 3, L4: the lair enter screen is
                    // open with at least one hero picked.
                    // (The picker persists every pick into
                    // LairTeamHeroIds as it is made.)
                    return IsLairEnterOpen != null && IsLairEnterOpen()
                        && state.LairTeamHeroIds != null && state.LairTeamHeroIds.Count >= 1;
                case 34:
                    // Tour 3, L5: the player opened the Boss
                    // Strategy page from the lair door. The
                    // tour ends there — no fight is waited
                    // on (Patrick 2026-12-07).
                    return IsStrategyPageOpened != null && IsStrategyPageOpened();
                default:
                    return false;
            }
        }

        private string ObjectiveText()
        {
            var state = _controller.State;
            switch (_shownStep)
            {
                case 0:
                    return "▸ Tap your name up top — where it says Commander — and make it your own.";
                case 3:
                    int owned = _controller.Recruitment.CountOwned(UnitId.ScoutMarine);
                    return owned == 0
                        ? "▸ Tap the Marine Foundry, then recruit Scout Marines: 0 / 8."
                        : "▸ Watch the Biomass drop — every soldier, every building, every idea costs something. Scout Marines: " + owned + " / 8.";
                case 5:
                    return "▸ Build the Hospital: tap its hologram on the east street, then hit Build — it's free.";
                case 7:
                    int marines = 0;
                    bool hero = false;
                    var roster = state.GetRoster(0);
                    if (roster != null)
                    {
                        foreach (var unit in roster)
                        {
                            if (unit.Id == UnitId.ScoutMarine) marines++;
                            if (state.StarterHeroId != 0 && (int)unit.Id == state.StarterHeroId) hero = true;
                        }
                    }
                    return "▸ Follow the gold arrow — Marines: " + marines + " / 8 · Officer: " + (hero ? "assigned." : "not assigned yet.") + " Then tap CONFIRM ARMY.";
                case 8:
                    if (_tourCampLost)
                        return "▸ That camp held. Heal up at the Hospital if anyone's hurt, then send Army 1 at a tier-1 camp again.";
                    if (!MapOpen())
                        return "▸ Open the Map: MENU, then Map.";
                    if (MarchKind(0) == (int)MapPointKind.Camp)
                        return "▸ Army 1 is on the march — tap its row on the right to ride along. The fight is automatic.";
                    return "▸ Follow the gold arrow: tap a tier-1 camp — the skull-marked sites — then send Army 1.";
                case 9:
                    if (MapOpen())
                        return MarchKind(0) != -99
                            ? "▸ Army 1 is on its way home — give it a moment."
                            : "▸ Army 1 is back — tap BASE, bottom left, to head home.";
                    var starterDef = state.StarterHeroId != 0
                        ? _controller.UnitDefinitions.Find(d => d.Id == (UnitId)state.StarterHeroId) : null;
                    string officer = starterDef != null ? starterDef.DisplayName : "your officer";
                    return "▸ Open Heroes, tap " + officer + ", then GEAR — and equip the gear piece from the camp.";
                case 21:
                    return "▸ Tap the Research Lab on the west street — the gold arrow marks it — then hit Build. It's free.";
                case 22:
                    return "▸ MENU, then Research: tap Hydroponics Efficiency, then Start Research — the first one's free.";
                case 10:
                    if (MarchKind(0) != -99)
                        return "▸ Army 1 is on its way — tap its row on the right to ride along.";
                    if (!MapOpen())
                        return "▸ Open the Map again: MENU, then Map.";
                    return "▸ Follow the gold arrow: tap FIND, then BIO, pick a green spring, and send Army 1 to occupy it.";
                case 33:
                    if (IsLairEnterOpen != null && IsLairEnterOpen())
                        return "▸ Pick your team — up to three heroes — from the rail on the left.";
                    if (!MapOpen())
                        return "▸ Open the Map: MENU, then Map.";
                    return "▸ Follow the gold arrow: tap FIND, then LAIR, then tap the lair itself.";
                case 34:
                    return "▸ Tap BOSS GUIDE, there on the lair door — and read how the machine fights.";
                default:
                    return "";
            }
        }

        // ------------------------------------------------ flow

        /// <summary>Three box layouts, chosen by phase and
        /// step: FULL (bottom, while Mbenga talks), SLIM (a thin
        /// objective bar at the bottom while he waits for the
        /// player to act — the first run's full box sat on the
        /// Army view's lower rows), and MIDDLE (mid-screen
        /// dialogue for steps that send the player to the
        /// bottom nav, so the nav stays tappable while he is
        /// still talking — Patrick, 2026-11-29).</summary>
        // Place() resolves through Component; the plate is
        // a plain GameObject, so it gets its own placer.
        private void PlacePlate(float x0, float y0, float x1, float y1)
        {
            if (_namePlate == null) return;
            var rt = _namePlate.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void ApplyBoxLayout()
        {
            var def = CurrentStep();
            bool top = def != null && def.Top;
            bool slim = !top && _phase == Phase.Objective && def != null && def.Kind == StepKind.Action;
            // While the skills overlay is open, the top
            // strip's SKIP sits a finger above the
            // overlay's CLOSE - the pair that already ate
            // one tour (Patrick 2026-12-06). Mbenga drops
            // to the bottom slim bar until it closes.
            // Same drop while the GEAR panel is open
            // (Tour 3 steps 31/32): the panel raises
            // itself over the tour layer on open, so the
            // top strip drowned behind it entirely
            // (Patrick 2026-12-07). The slim bar plus
            // the root raise in Update keep the line
            // readable over the panel's foot.
            if (top && ((IsSkillsOpen != null && IsSkillsOpen())
                || (IsGearPanelOpen != null && IsGearPanelOpen()))) { top = false; slim = true; }
            bool middle = !top && !slim && def != null && def.Middle;
            var rt = _dialogue.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.02f, top ? 0.905f : (middle ? 0.40f : 0.02f));
            rt.anchorMax = new Vector2(0.98f, top ? 0.985f : (slim ? 0.095f : (middle ? 0.615f : 0.235f)));
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _portraitZone.SetActive(!slim && !top);
            // The name plate rides in every layout - the
            // SLIM objective bar included (Patrick
            // 2026-12-06: "add the yellow button here
            // also"). Same left-hand seat in both strips;
            // the line text shifts right to clear it.
            _nameText.gameObject.SetActive(true);
            if (_namePlate != null) _namePlate.SetActive(true);
            if (slim || top)
            {
                // SKIP rides the LEFT end of the strip
                // (Patrick 2026-12-23): at the right end
                // it sat a finger above the Heroes
                // screen's BACK on the phone and the two
                // were one tap apart. The name plate and
                // the line shift right to clear it, and
                // the line now runs to the strip's right
                // edge.
                Place(_skipButton, 0.006f, 0.12f, 0.100f, 0.88f);
                PlacePlate(0.106f, 0.10f, 0.220f, 0.90f);
                Place(_nameText, 0.113f, 0.10f, 0.220f, 0.90f);
                _nameText.fontSize = 19;
                _nameText.alignment = TextAnchor.MiddleLeft;
                Place(_lineText, 0.232f, 0.05f, 0.99f, 0.95f);
                _lineText.fontSize = 22;
                _lineText.alignment = TextAnchor.MiddleLeft;
            }
            else
            {
                PlacePlate(0.118f, 0.685f, 0.318f, 0.965f);
                Place(_nameText, 0.125f, 0.685f, 0.85f, 0.965f);
                _nameText.fontSize = 24;
                _nameText.alignment = TextAnchor.MiddleLeft;
                Place(_lineText, 0.125f, 0.10f, 0.97f, 0.62f);
                _lineText.fontSize = 26;
                _lineText.alignment = TextAnchor.UpperLeft;
                Place(_skipButton, 0.905f, 0.72f, 0.992f, 0.95f);
            }
        }

        private void EnsureNavChevron()
        {
            if (_navChevron != null || _root == null) return;
            _navChevron = UIHelpers.LabelInRect(_root, "NavGuideChevron", "▼", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _navChevron.raycastTarget = false;
            _navChevron.horizontalOverflow = HorizontalWrapMode.Overflow;
            _navChevron.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = _navChevron.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(70f, 50f);
            _navChevron.gameObject.SetActive(false);
        }

        // Bottom-menu cues (Patrick 2026-11-30): when the
        // script names a bottom-menu item, the gold chevron
        // sits over it — the MENU pill while the bar is shut,
        // the tab itself once it opens. It clears the moment
        // the named screen is actually open.
        private void UpdateNavCue(int step)
        {
            RectTransform target = null;
            // No cue in the After phase: the step's work is
            // done and the lines are wrap-up. Without this,
            // closing the Army screen after building the
            // roster re-lit the Army tab cue (Patrick
            // 2026-11-30).
            if (Nav != null && _phase != Phase.After)
            {
                NavTab? want = null;
                if (step == 7 && (IsArmyOpen == null || !IsArmyOpen())) want = NavTab.Army;
                else if ((step == 8 || step == 10) && !MapOpen()) want = NavTab.Map;
                else if (step == 9 && (IsHeroesOpen == null || !IsHeroesOpen())) want = NavTab.Heroes;
                else if (step == 22 && (IsResearchOpen == null || !IsResearchOpen())) want = NavTab.Research;
                else if ((step == 31 || step == 32) && (IsHeroesOpen == null || !IsHeroesOpen())) want = NavTab.Heroes;
                else if (step == 33 && !MapOpen()) want = NavTab.Map;
                if (want.HasValue)
                    target = Nav.IsBarOpen ? Nav.TabRect(want.Value)
                        : (Nav.IsPillVisible ? Nav.MenuPillRect : null);
            }
            EnsureNavChevron();
            if (_navChevron == null) return;
            _navChevron.gameObject.SetActive(target != null);
            if (target == null) return;
            _navChevron.transform.SetAsLastSibling();
            var parent = _navChevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            var lp = parent.InverseTransformPoint(target.position);
            float yOff = target.rect.height * 0.5f
                * (target.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y))
                + 30f + Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            _navChevron.rectTransform.anchoredPosition = new Vector2(lp.x, lp.y + yOff);
        }

        private void Update()
        {
            if (_controller == null || _controller.State == null) return;
            if (_skipArmed && Time.unscaledTime > _skipArmUntil) DisarmSkip();
            // Keep the box layout in step with the skills
            // overlay opening and closing under the tour.
            bool skillsOpenNow = IsSkillsOpen != null && IsSkillsOpen();
            if (skillsOpenNow != _skillsDropApplied)
            {
                _skillsDropApplied = skillsOpenNow;
                ApplyBoxLayout();
            }
            // Same for the gear panel (Tour 3 steps
            // 31/32): the panel raises itself to the top
            // of the canvas when it opens, over the tour
            // layer - so on open the tour root answers in
            // kind, and the layout drops to the slim bar
            // (see ApplyBoxLayout).
            bool gearOpenNow = IsGearPanelOpen != null && IsGearPanelOpen();
            if (gearOpenNow != _gearDropApplied)
            {
                _gearDropApplied = gearOpenNow;
                if (gearOpenNow && _root != null) _root.transform.SetAsLastSibling();
                ApplyBoxLayout();
            }
            // The opening cinematic plays before the tour on a
            // first-ever start; hold the box (and the chooser)
            // hidden until it finishes or is skipped.
            if (IntroGate != null && IntroGate())
            {
                _dialogue.SetActive(false);
                _chooser.SetActive(false);
                return;
            }
            var st = _controller.State;
            if (st.TutorialStep > LastBuiltStep && st.TutorialStep != StepDone)
            {
                // Saves that played Tour 1 out to the end
                // before NextStep learned to stamp StepDone
                // sit on LastBuiltStep + 1 forever — which
                // the suggestions rail's gate reads as
                // "tour still running," so the rail never
                // appeared after Tour 1 (Patrick's Jasper
                // check, 2026-12-10). Count them complete,
                // same as the LairTourStep 35 heal below.
                st.TutorialStep = StepDone;
                _controller.SaveGame();
            }
            // Tour 2 trigger (2026-12-06, Patrick): Mbenga's
            // Nexus 5 return, per the design doc — it fires
            // when the Lab gate is met, Tour 1 is not
            // running, and the player is standing on the
            // Base. ResearchTourStep 0 (armed by NewGame)
            // and -1 (a save that predates the field — his
            // phone account among them; Patrick's catch-up
            // call) both start it; 20-22 resume a run the
            // app closed mid-tour.
            if (!_tour2Active
                && !(st.TutorialStep >= 0 && st.TutorialStep <= LastBuiltStep)
                && st.NexusLevel >= 5
                && (st.ResearchTourStep == 0 || st.ResearchTourStep == -1
                    || (st.ResearchTourStep >= Tour2FirstStep && st.ResearchTourStep <= Tour2LastStep))
                && (IsBaseOpen == null || IsBaseOpen()))
            {
                _tour2Active = true;
                if (st.ResearchTourStep < Tour2FirstStep)
                {
                    st.ResearchTourStep = Tour2FirstStep;
                    _controller.SaveGame();
                }
            }
            // Tour 3 trigger (2026-12-06, Patrick): the
            // Nexus 10 return. It queues behind Tour 2 -
            // ResearchTourStep must stand complete - and
            // its check is state-based, so an account that
            // crossed 10 before the tour existed (or
            // crosses it on the phone before the build
            // arrives) still gets it once, on the Base.
            if (st.LairTourStep == 35)
            {
                // Saves parked on the removed debrief step
                // (pre-2026-12-07 builds) count as complete:
                // the tour now ends at step 34.
                st.LairTourStep = StepDone;
                _controller.SaveGame();
            }
            if (!_tour3Active && !_tour2Active
                && !(st.TutorialStep >= 0 && st.TutorialStep <= LastBuiltStep)
                && st.NexusLevel >= 10
                && st.ResearchTourStep == StepDone
                && (st.LairTourStep == -1
                    || (st.LairTourStep >= Tour3FirstStep && st.LairTourStep <= Tour3LastStep))
                && (IsBaseOpen == null || IsBaseOpen()))
            {
                _tour3Active = true;
                if (st.LairTourStep < Tour3FirstStep)
                {
                    st.LairTourStep = Tour3FirstStep;
                    _controller.SaveGame();
                }
            }
            int step = _tour3Active ? st.LairTourStep : _tour2Active ? st.ResearchTourStep : st.TutorialStep;
            if (step != _shownStep) EnterStep(step);
            UpdatePointer(step);
            UpdateNavCue(step);
            // A line that finishes on its own releases the
            // music duck — the player may sit on the text
            // long after Mbenga stops talking.
            if (_voiceDucked && _voice != null && !_voice.isPlaying)
            {
                _voiceDucked = false;
                if (SetMusicDucked != null) SetMusicDucked(false);
            }

            bool visible = IsVisibleStep(step);
            // While a lair fight runs, the fight owns the
            // screen: Tour 3's strategy briefing hides
            // until it resolves (a player who knocks
            // without reading first).
            if (step == 34 && IsLairFighting != null && IsLairFighting())
                visible = false;
            _dialogue.SetActive(visible);
            if (!visible)
            {
                _chooser.SetActive(false);
                return;
            }

            var def = CurrentStep();
            if (def == null) return;

            // An Action step completes the moment its
            // predicate holds — even while Mbenga's lines
            // are still playing. A player who does the work
            // ahead of the script (Patrick 2026-11-30: the
            // whole army built during step 7's first line)
            // must not have to tap through stale lines to
            // catch the tour up — the step completes, the
            // wrap-up lines still play, and the cues move
            // on with him.
            if (def.Kind == StepKind.Action && _phase != Phase.After)
            {
                if (PredicateMet())
                {
                    if (def.AfterLines != null && def.AfterLines.Length > 0)
                    {
                        // The objective is done and Mbenga is
                        // moving on — close the building popup
                        // the objective used (Patrick
                        // 2026-11-30: the Hospital panel stayed
                        // up through its AfterLines).
                        if (CloseBuildingPanel != null) CloseBuildingPanel();
                        _phase = Phase.After;
                        _lineIndex = 0;
                        ApplyBoxLayout();
                        // Locks follow the phase, not just
                        // the step: step 7's Army tab closes
                        // the moment the roster is confirmed
                        // (Patrick 2026-12-06).
                        ApplyNavLocks();
                        ShowLine();
                    }
                    else NextStep();
                }
                else if (_phase == Phase.Objective) _lineText.text = ObjectiveText();
            }
            else if (_phase == Phase.Objective && def.Kind == StepKind.Pick)
            {
                _chooser.SetActive(_controller.State.StarterHeroId == 0);
            }

            // Tour 3's hands-on beats (2026-12-15): while
            // a directive line is up, the tour waits for
            // the player's own tap on the gear card. The
            // beat completes when the gear state says the
            // thing happened — or when the player took
            // the piece another way (equipped the scrap
            // blade, scrapped the keeper): engaged either
            // way, the tour moves on rather than stall.
            if (_phase == Phase.Lines && _controller.Gear != null)
            {
                if (_shownStep == 31 && _lineIndex == 3 && _demoScrapId > 0)
                {
                    var p = _controller.Gear.Find(_demoScrapId);
                    if (p == null || p.EquippedHero != 0) AdvancePastHandsOnLine();
                }
                else if (_shownStep == 32 && _lineIndex == 1 && _demoKeeperId > 0)
                {
                    var p = _controller.Gear.Find(_demoKeeperId);
                    if (p == null || p.Level >= 1) AdvancePastHandsOnLine();
                }
            }
        }

        // A hands-on beat just landed: move to the
        // reaction line the same way a box tap would.
        private void AdvancePastHandsOnLine()
        {
            var def = CurrentStep();
            if (def == null) return;
            _lineIndex++;
            if (_lineIndex < LinesOf(def).Length) { ShowLine(); return; }
            if (def.Kind == StepKind.Tap) NextStep();
        }

        private void EnterStep(int step)
        {
            _shownStep = step;
            DisarmSkip();
            // Line overrides reset every step; the Tour 3
            // branches below re-arm the ones their step
            // needs from the player's current facts.
            _linesOverride = null;
            _afterOverride = null;
            _afterClipOverride = null;
            if (_controller != null && _controller.State != null)
            {
                var st = _controller.State;
                if (step == 31 && _controller.Gear != null)
                {
                    // The demonstration's material
                    // (2026-12-08): two practice blades.
                    // Both are the tour's own grants, so
                    // the scripted scrap (10 Salvage) and
                    // level (4) always land, whatever the
                    // player's locker holds.
                    var scrapProp = _controller.Gear.AddToInventory(
                        _controller.Gear.GenerateForSlot(GearSlot.Weapon, 1));
                    var keeperProp = _controller.Gear.AddToInventory(
                        _controller.Gear.GenerateForSlot(GearSlot.Weapon, 1));
                    _demoScrapId = scrapProp.Id;
                    _demoKeeperId = keeperProp.Id;
                    _controller.SaveGame();
                    if (SetGearDemoPieces != null) SetGearDemoPieces(_demoScrapId, _demoKeeperId);
                }
                else if (step == 33)
                {
                    int heroes = st.Heroes != null ? st.Heroes.Count : 0;
                    if (heroes > 0 && heroes < 3)
                    {
                        var base33 = CurrentStep();
                        var lines = new System.Collections.Generic.List<string>(base33.Lines);
                        lines.Add("A short bench, Commander. You can knock with who you have — but recruit the rest when the resources allow. Down there, depth is survival.");
                        _linesOverride = lines.ToArray();
                    }
                }
            }
            // A new step means Mbenga has moved the player on —
            // close any building popup the last step left open
            // (Patrick, 2026-11-30: the Marine Foundry popup was
            // still up behind the officer chooser).
            if (CloseBuildingPanel != null) CloseBuildingPanel();
            _lineIndex = 0;
            _phase = Phase.Lines;
            _chooser.SetActive(false);
            bool visible = IsVisibleStep(step);
            _dialogue.SetActive(visible);
            if (!visible)
            {
                // Tour over (or not started): release the camera
                // focus so the zoom eases back to the full base,
                // and the INBOX button is live again.
                StopVoice();
                if (BaseView != null) BaseView.ClearFocus();
                if (SetInboxEnabled != null) SetInboxEnabled(true);
                if (SetShopEnabled != null) SetShopEnabled(true);
                if (SetDirectivesEnabled != null) SetDirectivesEnabled(true);
                if (SetNameEditorLocked != null) SetNameEditorLocked(false);
                if (SetArmyGuidance != null) SetArmyGuidance(false);
                if (SetHeroesGuidance != null) SetHeroesGuidance(0);
                if (SetMapGuidance != null) SetMapGuidance(0);
                if (SetLairGuidance != null) SetLairGuidance(0);
                if (SetMapReturnCue != null) SetMapReturnCue(false);
                // Free the nav tabs too: this branch returns
                // before the ApplyNavLocks below, so without
                // this the tabs keep the last step's locks
                // forever. Tour 1 masked it (its last step
                // allows everything); Tour 2's last step
                // allows only Base + Research, so its tabs
                // stayed locked after the tour ended
                // (Patrick 2026-12-06). _shownStep is
                // already StepDone here, which NavAllowed
                // treats as all-live.
                ApplyNavLocks();
                _tour2Active = false;
                _tour3Active = false;
                return;
            }
            // While the tour runs the INBOX stays shut; the
            // sign-off frees it, like the nav tabs. (The tour
            // now ends at step 10 — the StepDone branch above
            // does the freeing; step == 11 remains for legacy
            // saves that still sit on the old sign-off step.)
            if (SetInboxEnabled != null) SetInboxEnabled(step == 11);
            if (SetShopEnabled != null) SetShopEnabled(step == 11);
            if (SetDirectivesEnabled != null) SetDirectivesEnabled(step == 11);
            if (SetNameEditorLocked != null) SetNameEditorLocked(step != 11);
            // Step 8 keeps the guidance too: the chevron's
            // last job is pointing at BACK until the player
            // leaves the Army screen.
            if (SetArmyGuidance != null) SetArmyGuidance(step == 7 || step == 8);
            // Step 10 keeps it too: step 9 ends the moment
            // the piece is equipped, and the cue's last job
            // is pointing at BACK on the Heroes screen
            // until the player leaves it (the Army pattern).
            DriveHeroesGuidance();
            // Map guidance modes: 1 = step 8's camp chain,
            // 2 = step 10's farming chain (which runs until
            // the dispatch — the tour ends there now, so no
            // ride-along cue lives in step 10 anymore).
            if (SetMapGuidance != null)
                SetMapGuidance(step == 8 ? 1 : step == 10 ? 2 : step == 33 ? 3 : 0);
            if (SetLairGuidance != null) SetLairGuidance(step == 34 ? 1 : 0);
            if (SetMapReturnCue != null) SetMapReturnCue(step == 9);
            // No skipping Tour 1 (Patrick 2026-12-23): it
            // teaches the whole core loop in a few minutes,
            // so every new player walks it. SKIP returns
            // for Tours 2 and 3. The pick keeps its own
            // ban on top of that — the grant is the one
            // step every new player must land on.
            _skipButton.gameObject.SetActive(step != PickStep && step > LastBuiltStep);
            ApplyBoxLayout();
            FocusForStep(step);
            ApplyNavLocks();
            ShowLine();
            // An Action step with no Lines at all (a
            // parked wait) has nothing to tap
            // through: go straight to its objective.
            var enteredDef = CurrentStep();
            if (enteredDef != null && enteredDef.Kind == StepKind.Action
                && _phase == Phase.Lines
                && (LinesOf(enteredDef) == null || LinesOf(enteredDef).Length == 0))
            {
                _phase = Phase.Objective;
                ApplyBoxLayout();
                _lineText.text = ObjectiveText();
                _tapHint.gameObject.SetActive(false);
            }
        }

        private void ApplyNavLocks()
        {
            if (Nav == null) return;
            int step = _shownStep;
            foreach (NavTab tab in System.Enum.GetValues(typeof(NavTab)))
                Nav.SetTabEnabled(tab, NavAllowed(step, tab));
        }

        private bool NavAllowed(int step, NavTab tab)
        {
            // Tour 3: the gear beats live on Heroes, the
            // lair beats on the Map; the last beat (34)
            // leaves every tab live — it plays on the
            // lair door, and the tour ends the moment
            // the strategy page opens.
            if (step >= Tour3FirstStep && step <= Tour3LastStep)
            {
                if (step == Tour3LastStep) return true;
                if (tab == NavTab.Base) return true;
                if (step == 31 || step == 32) return tab == NavTab.Heroes;
                if (step == 33) return tab == NavTab.Map;
                return false;
            }
            // Tour 2: Base is the way out, as always; the
            // Research tab joins it only at R3, the beat
            // that teaches the tree.
            if (step >= Tour2FirstStep && step <= Tour2LastStep)
            {
                if (tab == NavTab.Base) return true;
                return step == Tour2LastStep && tab == NavTab.Research;
            }
            // Off-tour, finished, and the sign-off step leave
            // every tab live. Base is always live — it is the
            // way out of any panel.
            if (step < 0 || step > LastBuiltStep || step == 11) return true;
            if (tab == NavTab.Base) return true;
            switch (step)
            {
                // Step 7: Army is live while the roster is
                // being built; once it is confirmed (the
                // After phase) the tab locks - the tour is
                // heading for the Map, and a detour back
                // into the roster only muddies the flow.
                case 7: return tab == NavTab.Army && _phase != Phase.After;
                case 8:
                case 10: return tab == NavTab.Map;
                case 9: return tab == NavTab.Heroes;
                default: return false;
            }
        }

        /// <summary>While the tour runs, building popups open
        /// only for the building the current step teaches —
        /// stray taps elsewhere do nothing (Patrick,
        /// 2026-11-29). Off-tour, everything opens as usual.</summary>
        public bool AllowBuildingPanel(BuildingId id)
        {
            if (_controller == null || _controller.State == null) return true;
            // Tour 3: no building popups during the beats;
            // the tour ending frees them (off-tour path).
            if (_shownStep >= Tour3FirstStep && _shownStep <= Tour3LastStep)
                return false;
            // Tour 2: only the Lab opens, and only at R2,
            // the beat that builds it.
            if (_shownStep >= Tour2FirstStep && _shownStep <= Tour2LastStep)
                return _shownStep == Tour2FirstStep + 1 && id == BuildingId.ResearchLab;
            int step = _controller.State.TutorialStep;
            if (step < 0 || step > LastBuiltStep) return true;
            switch (step)
            {
                case 1: return id == BuildingId.CommandNexus;
                case 3: return id == BuildingId.MarineFoundry;
                case 5: return id == BuildingId.Hospital;
                default: return false;
            }
        }

        // Focus the camera on a building AND point the
        // chevron at it: the cue follows the discussion.
        private void FocusAndPoint(BuildingId id)
        {
            BaseView.FocusBuilding(id);
            _pointerBuilding = (int)id;
        }

        private void FocusForStep(int step)
        {
            _pointerBuilding = -1;
            if (BaseView == null) return;
            switch (step)
            {
                // Step 0 (intro) holds the wide view — no entry
                // focus. Focusing the Nexus at step 0 spent the
                // move during the welcome lines, so by the time
                // Mbenga actually named the Nexus (step 1) the
                // camera was already sitting on it (Patrick,
                // 2026-11-29: the Dome move reads, the Nexus one
                // should move the same way, on the mention).
                case 1: FocusAndPoint(BuildingId.CommandNexus); break;
                case 2: FocusAndPoint(BuildingId.HydroponicsDome); break;
                case 3: FocusAndPoint(BuildingId.MarineFoundry); break;
                case 5: FocusAndPoint(BuildingId.Hospital); break;
                case 6: FocusAndPoint(BuildingId.ResearchLab); break;
                // Tour 2 opens on the Lab ghost (R1) and
                // stays on it for the build (R2): the camera
                // glide and the gold chevron, the full cue
                // kit (Patrick 2026-12-06).
                case 20: FocusAndPoint(BuildingId.ResearchLab); break;
                case 21: FocusAndPoint(BuildingId.ResearchLab); break;
            }
        }

        private void FocusForLine(int step, int line)
        {
            if (BaseView == null) return;
            // Step 0 camera story: the "soil is rich" line looks
            // at the Hydroponics Dome, "this is your base" pulls
            // back wide — so step 1's move to the Nexus is a real
            // cross-base glide, like the Dome move Patrick praised.
            // Step 0 line 2 ("the soil is rich: Biomass,
            // Alloy, Helium-3") is about every resource at
            // once — the camera still glides to the Dome,
            // but no chevron: no single building is the
            // subject (Patrick 2026-11-30).
            if (step == 0 && line == 2) BaseView.FocusBuilding(BuildingId.HydroponicsDome);
            else if (step == 0 && line == 3) { BaseView.FocusOverview(); _pointerBuilding = -1; }
            else if (step == 2 && line == 2) FocusAndPoint(BuildingId.AlloyExtractor);
            // Step 2 line 3 is the economy line ("those four
            // numbers up top") — the subject is the TopBar,
            // not a building, so the chevron clears. (The
            // Extractor move used to fire on THIS line, one
            // line after its discussion — Patrick
            // 2026-11-30: it should move a bit earlier.)
            else if (step == 2 && line == 3) _pointerBuilding = -1;
            else if (step == 6 && line == 3) FocusAndPoint(BuildingId.HeliumHarvester);
            else if (step == 6 && line == 4) FocusAndPoint(BuildingId.NovaArsenal);
            else if (step == 6 && line == 5) FocusAndPoint(BuildingId.AegisMotorPool);
            else if (step == 6 && line == 6) FocusAndPoint(BuildingId.CommandNexus);
        }

        // Heroes-screen cue modes: 1 is the usual chain
        // for steps 9-10. Step 9's wrap-up runs locked:
        // the skills page is about to be introduced, so
        // BACK stays disabled and uncued for the whole
        // beat (Patrick 2026-12-06) - mode 3 for the
        // opening narration lines (no cue at all), mode 2
        // from the SKILLS line on, pointing at SKILLS.
        private void DriveHeroesGuidance()
        {
            if (SetHeroesGuidance == null) return;
            int mode = 0;
            if (_shownStep == 9 || _shownStep == 10) mode = 1;
            // Tour 3's gear beats are demonstrations
            // (2026-12-08 rework): 4 and 5 walk the Heroes
            // way-in here, and the Heroes screen maps them
            // to the gear panel's demo modes 7 and 8,
            // whose arrows follow the current line.
            if (_shownStep == 31) mode = 4;
            if (_shownStep == 32) mode = 5;
            // Step 33 (the way out): 6 cues the panel's
            // CLOSE, then BACK on the Heroes screen. It
            // arms the moment the step turns - Mbenga's
            // first line here IS the instruction ("Now -
            // the map") - and holds through the objective.
            // First cut armed it only at the objective
            // phase, five lines in: Patrick reached the
            // end of the lines with no arrow in sight and
            // called it missing (2026-12-07). Off again
            // in the wrap-up, when he is already at the
            // lair door.
            if (_shownStep == 33)
                mode = _phase == Phase.After ? 0 : 6;
            if (_shownStep == 9 && _phase == Phase.After)
                mode = _lineIndex >= 2 ? 2 : 3;
            SetHeroesGuidance(mode);
        }

        private string[] LinesOf(StepDef def)
        {
            return _linesOverride ?? (def != null ? def.Lines : null);
        }

        private string[] AfterLinesOf(StepDef def)
        {
            return _afterOverride ?? (def != null ? def.AfterLines : null);
        }

        private void ShowLine()
        {
            if (SetHeroesGuideLine != null) SetHeroesGuideLine(_lineIndex);
            var def = CurrentStep();
            if (def == null) return;
            var lines = _phase == Phase.After ? AfterLinesOf(def) : LinesOf(def);
            if (lines == null || _lineIndex >= lines.Length) return;
            _lineText.text = lines[_lineIndex];
            DriveHeroesGuidance();
            _tapHint.gameObject.SetActive(true);
            if (_phase == Phase.Lines) FocusForLine(_shownStep, _lineIndex);
            PlayLineVoice();
        }

        // Voice clips live in Resources/Audio/Tour, named
        // s{step}_{l|a}{index} for the Lines / AfterLines
        // arrays (Patrick picked the voice 2026-11-30).
        // A missing clip (e.g. the pack not installed)
        // simply leaves the line unvoiced.
        private void PlayLineVoice()
        {
            if (_voice == null) return;
            string path;
            if (_phase == Phase.After && _afterClipOverride != null
                && _lineIndex < _afterClipOverride.Length && _afterClipOverride[_lineIndex] != null)
                path = "Audio/Tour/" + _afterClipOverride[_lineIndex];
            else
                path = "Audio/Tour/s" + _shownStep.ToString("00")
                    + (_phase == Phase.After ? "_a" : "_l") + _lineIndex.ToString("00");
            var clip = Resources.Load<AudioClip>(path);
            if (clip == null) { StopVoice(); return; }
            _voice.clip = clip;
            _voice.Play();
            if (!_voiceDucked)
            {
                _voiceDucked = true;
                if (SetMusicDucked != null) SetMusicDucked(true);
            }
        }

        private void StopVoice()
        {
            if (_voice != null && _voice.isPlaying) _voice.Stop();
            if (_voiceDucked)
            {
                _voiceDucked = false;
                if (SetMusicDucked != null) SetMusicDucked(false);
            }
        }

        private void OnAdvance()
        {
            var def = CurrentStep();
            if (def == null) return;
            if (_phase == Phase.Lines)
            {
                // Tour 3's hands-on beats (2026-12-15):
                // at the two directive lines the box tap
                // does nothing — the tour is waiting for
                // the player's own tap on the gear card,
                // and Update advances the line when the
                // gear state says it happened.
                if ((_shownStep == 31 && _lineIndex == 3)
                    || (_shownStep == 32 && _lineIndex == 1)) return;
                _lineIndex++;
                if (_lineIndex < LinesOf(def).Length) { ShowLine(); return; }
                if (def.Kind == StepKind.Tap) { NextStep(); return; }
                _phase = Phase.Objective;
                StopVoice();
                _tapHint.gameObject.SetActive(false);
                if (def.Kind == StepKind.Action)
                {
                    ApplyBoxLayout();
                    _lineText.text = ObjectiveText();
                    // Cues follow the phase, not just the
                    // step: step 33's way-out cue (mode 6)
                    // arms here, when the objective goes
                    // live - not while Mbenga is still
                    // talking (Patrick 2026-12-07).
                    DriveHeroesGuidance();
                }
            }
            else if (_phase == Phase.After)
            {
                _lineIndex++;
                if (_lineIndex < AfterLinesOf(def).Length) { ShowLine(); return; }
                NextStep();
            }
            // Objective phase: taps do nothing — the game
            // action itself advances the tour.
        }

        private void SetSkipLabel(string text)
        {
            if (_skipButton == null) return;
            var label = _skipButton.GetComponentInChildren<Text>();
            if (label != null) label.text = text;
        }

        private void DisarmSkip()
        {
            _skipArmed = false;
            SetSkipLabel("SKIP \u25b8");
        }

        private void OnSkip()
        {
            if (!_skipArmed || Time.unscaledTime > _skipArmUntil)
            {
                _skipArmed = true;
                _skipArmUntil = Time.unscaledTime + 3f;
                SetSkipLabel("SURE?");
                return;
            }
            DisarmSkip();
            var state = _controller.State;
            if (_tour3Active)
            {
                state.LairTourStep = StepDone;
                _controller.SaveGame();
                EnterStep(StepDone);
                return;
            }
            if (_tour2Active)
            {
                state.ResearchTourStep = StepDone;
                _controller.SaveGame();
                EnterStep(StepDone);
                return;
            }
            if (_shownStep < PickStep)
            {
                // Skip jumps TO the pick, never past it.
                state.TutorialStep = PickStep;
                _controller.SaveGame();
                EnterStep(PickStep);
            }
            else if (_shownStep > PickStep)
            {
                state.TutorialStep = StepDone;
                _controller.SaveGame();
                EnterStep(StepDone);
            }
        }

        private void OnPick(UnitDefinition def)
        {
            if (def == null) return;
            if (!_controller.Recruitment.GrantStarterHero(def)) return;
            _controller.SaveGame();
            _controller.NotifyChanged();
            _chooser.SetActive(false);
            _phase = Phase.After;
            _lineIndex = 0;
            ShowLine();
        }

        private void NextStep()
        {
            var state = _controller.State;
            if (_tour3Active)
            {
                int next = _shownStep >= Tour3LastStep ? StepDone : _shownStep + 1;
                state.LairTourStep = next;
                _controller.SaveGame();
                EnterStep(next);
                return;
            }
            if (_tour2Active)
            {
                int next = _shownStep >= Tour2LastStep ? StepDone : _shownStep + 1;
                // R2 skip (design doc): if the Lab already
                // stands when R1 ends — a catch-up account
                // built it long ago — go straight to the
                // tree; there is nothing to build.
                if (next == Tour2FirstStep + 1
                    && state.GetLevel(BuildingId.ResearchLab) >= 1)
                    next = Tour2FirstStep + 2;
                state.ResearchTourStep = next;
                _controller.SaveGame();
                EnterStep(next);
                return;
            }
            // Tour 1 ends AT LastBuiltStep like the other
            // tours end at theirs (2026-12-10): the old
            // bare increment parked finishers on step 12,
            // which read as "tour running" to the
            // suggestions rail's gate.
            state.TutorialStep = _shownStep >= LastBuiltStep ? StepDone : _shownStep + 1;
            _controller.SaveGame();
            EnterStep(state.TutorialStep);
        }

        // ------------------------------------------------ helpers

        private static void Place(Object obj, float x0, float y0, float x1, float y1)
        {
            RectTransform rt = null;
            if (obj is Component c) rt = c.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
