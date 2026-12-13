using System;
using System.Collections.Generic;
using LunarDominion.Boss;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Heroes screen — STAGE CAROUSEL (2026-11-30 redesign,
    /// Patrick picked Option A from the mockups): one hero large on
    /// stage with their full portrait, arrows and name dots to move
    /// through the roster, and all the details in a band below —
    /// stat tiles, XP bar, and either the gear line + GEAR and
    /// SKILLS buttons (recruited) or the cost + RECRUIT and SKILLS
    /// buttons (not
    /// recruited, gate reason included). Heroes ONLY — no regular
    /// army units. Display only: it asks RecruitmentService for
    /// status/cost/reason and shows the answer. The roster is read
    /// from UnitDefinitions at build, so new heroes join the
    /// carousel automatically (their portrait comes from
    /// Resources/Textures/HeroIcon_&lt;Name&gt; when installed).
    /// Each hero is unique (one of each); the cap is
    /// RecruitmentService.MaxHeroes. Like the Army screen, the
    /// bottom chrome is suppressed while this screen is up and a
    /// BACK button returns to Base. Heroes fight Morbius 3 in the
    /// lair and level up from boss-fight XP.</summary>
    public class HeroesView : MonoBehaviour
    {
        private GameObject _root;

        public bool IsShown { get { return _root != null && _root.activeSelf; } }
        public bool IsSkillsOpen => _skillsPanel != null && _skillsPanel.IsOpen;
        public bool IsGearPanelOpen => _gearPanel != null && _gearPanel.IsOpen;

        // ---- tour guidance (step 9: the gear equip beat) ----
        // A gold chevron walks the player through it: the
        // starter hero's name dot while another hero is on
        // stage, then the GEAR button — and once the piece
        // is equipped, BACK, the way out (Patrick
        // 2026-11-30). Inside the gear panel the panel's
        // own cue takes over (piece row, EQUIP, CLOSE).
        // Tour guidance modes (driven by TutorialView):
        // 0 off, 1 the usual chain (starter dot, GEAR,
        // BACK), 2 step 9's skills moment - the cue
        // points at SKILLS, and while the skills overlay
        // is open its own cue points at its CLOSE;
        // 3 the wrap-up's opening lines - no cue at all.
        // Modes 2 and 3 also lock the BACK button: the
        // skills page is being introduced, and leaving
        // early skips it (Patrick 2026-12-06).
        private int _tourGuideMode;
        private bool _skillsGuideLatch;
        private bool _skillsIntroduced;
        private RectTransform _guideTarget;
        private Text _guideChevron;
        private RectTransform _backRect;
        private bool _guideFlipped;

        public int TourGuideMode
        {
            get { return _tourGuideMode; }
            set
            {
                _tourGuideMode = value;
                if (value != 2 && value != 3) _skillsIntroduced = false;
                UpdateGuideTarget();
                ApplyBackLock();
                // The gear panel takes its guidance from
                // this mode, and a Tour 3 run holds the
                // panel open across whole steps (31 -> 32
                // -> 33): re-feed it on every change, or
                // it keeps cueing the last step's button -
                // the CLOSE arrow that sat up through
                // step 33's lines (Patrick 2026-12-07).
                if (_gearPanel != null)
                {
                    _gearPanel.TourGuidanceActive = value > 0;
                    _gearPanel.TourGuideMode = PanelModeFor(value);
                }
            }
        }

        // Tour 3 demo feed-through (2026-12-08): the
        // tour's current line and its granted prop piece,
        // passed on to the gear panel's demo arrows.
        private int _guideLineIndex;
        private int _demoScrapId;
        private int _demoKeeperId;
        public int GuideLineIndex
        {
            get { return _guideLineIndex; }
            set { _guideLineIndex = value; if (_gearPanel != null) _gearPanel.TourGuideLine = value; }
        }
        public int DemoScrapId
        {
            get { return _demoScrapId; }
            set { _demoScrapId = value; if (_gearPanel != null) _gearPanel.DemoScrapId = value; }
        }
        public int DemoKeeperId
        {
            get { return _demoKeeperId; }
            set { _demoKeeperId = value; if (_gearPanel != null) _gearPanel.DemoKeeperId = value; }
        }
        // The tour changed gear state behind the
        // panel's back (the scripted scrap / level):
        // have the panel redraw.
        public void RefreshGearPanel()
        {
            if (_gearPanel != null) _gearPanel.RefreshExternal();
        }
        private static int PanelModeFor(int heroesMode)
        {
            // The panel's demonstration modes: 7 walks
            // the scrap lesson, 8 the level lesson.
            if (heroesMode == 4) return 7;
            if (heroesMode == 5) return 8;
            return heroesMode;
        }

        private Button _backBtn;

        private void ApplyBackLock()
        {
            if (_backBtn == null) return;
            // Locked through the wrap-up until the skills
            // page has been viewed and closed - the
            // introduction is the gate (Patrick 2026-12-06).
            bool locked = _tourGuideMode == 3
                || (_tourGuideMode == 2 && !_skillsIntroduced);
            _backBtn.interactable = !locked;
        }

        private bool StarterEquipped()
        {
            var state = _controller != null ? _controller.State : null;
            if (state == null || state.StarterHeroId == 0 || _controller.Gear == null) return false;
            for (int s = 0; s < 6; s++)
                if (_controller.Gear.EquippedPiece(state.StarterHeroId, (GearSlot)s) != null) return true;
            return false;
        }

        // The starter's name-dot rect, resolved on demand:
        // the dots are built once in CollectHeroes, which
        // runs at scene start — before a fresh tour's pick
        // exists — so a rect stashed there is null for the
        // whole first session (Patrick 2026-11-30: no cue
        // when his officer wasn't first in the carousel).
        // The dots are _dotsContent's children in _heroes
        // order, so the starter's index finds it live.
        private RectTransform StarterDotRect()
        {
            var state = _controller != null ? _controller.State : null;
            if (state == null || state.StarterHeroId == 0 || _dotsContent == null) return null;
            for (int i = 0; i < _heroes.Count; i++)
                if ((int)_heroes[i].Id == state.StarterHeroId)
                    return i < _dotsContent.transform.childCount
                        ? _dotsContent.transform.GetChild(i) as RectTransform
                        : null;
            return null;
        }

        private void UpdateGuideTarget()
        {
            _guideTarget = null;
            if (_tourGuideMode > 0 && _controller != null && _controller.State != null)
            {
                bool panelOpen = (_gearPanel != null && _gearPanel.IsOpen)
                    || (_skillsPanel != null && _skillsPanel.IsOpen);
                if (!panelOpen && _tourGuideMode != 3)
                {
                    var state = _controller.State;
                    // Tour 3's way out (step 33, objective
                    // live, panel already closed): BACK
                    // takes him to the Base, where the nav
                    // cue is waiting on the Map button.
                    if (_tourGuideMode == 6)
                        _guideTarget = _backRect;
                    else if (_tourGuideMode == 2 && _skillsIntroduced)
                        _guideTarget = _backRect;
                    else if (_tourGuideMode == 2 && _skillsButton != null
                        && _skillsButton.gameObject.activeSelf)
                        _guideTarget = _skillsButton.GetComponent<RectTransform>();
                    else if ((_tourGuideMode == 4 || _tourGuideMode == 5) && _selectedDef != null
                        && _gearButton != null && _gearButton.gameObject.activeSelf)
                        _guideTarget = _gearButton.GetComponent<RectTransform>();
                    else if (StarterEquipped()) _guideTarget = _backRect;
                    else if (_selectedDef == null || state.StarterHeroId == 0
                        || (int)_selectedDef.Id != state.StarterHeroId)
                        _guideTarget = StarterDotRect();
                    else if (_gearButton != null && _gearButton.gameObject.activeSelf)
                        _guideTarget = _gearButton.GetComponent<RectTransform>();
                }
            }
            if (_guideChevron != null)
                _guideChevron.gameObject.SetActive(_guideTarget != null);
        }

        private void Update()
        {
            if (_gearPanel != null && _gearPanel.IsOpen) _gearPanel.TickGuide();
            // The skills overlay's own cue: latched on when
            // the overlay opens during the skills moment,
            // so it survives the narration moving to the
            // next line; clears when the overlay closes.
            if (_skillsPanel != null)
            {
                bool wrapUp = _tourGuideMode == 2 || _tourGuideMode == 3;
                if (_skillsPanel.IsOpen && wrapUp) _skillsGuideLatch = true;
                if (!_skillsPanel.IsOpen)
                {
                    // Viewed and closed during the wrap-up:
                    // the introduction is done - the cue
                    // moves to BACK and BACK unlocks.
                    if (_skillsGuideLatch && !_skillsIntroduced)
                    {
                        _skillsIntroduced = true;
                        UpdateGuideTarget();
                        ApplyBackLock();
                    }
                    _skillsGuideLatch = false;
                }
                _skillsPanel.TourGuide = _skillsGuideLatch;
                if (_skillsPanel.IsOpen) _skillsPanel.TickGuide();
            }
            if (_guideChevron == null || !_guideChevron.gameObject.activeSelf || _guideTarget == null) return;
            var parent = _guideChevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            _guideChevron.transform.SetAsLastSibling();
            var lp = parent.InverseTransformPoint(_guideTarget.position);
            float halfH = _guideTarget.rect.height * 0.5f
                * (_guideTarget.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            // BACK sits in the panel's top strip, hard under
            // the tour's top bar — the cue hangs below it
            // and points up, same as the Army screen.
            bool flip = _guideTarget == _backRect;
            if (flip != _guideFlipped)
            {
                _guideFlipped = flip;
                _guideChevron.text = flip ? "▲" : "▼";
            }
            float yOff = flip ? -(halfH + 26f + bob) : (halfH + 30f + bob);
            _guideChevron.rectTransform.anchoredPosition = new Vector2(lp.x, lp.y + yOff);
        }
        private Text _summaryText;
        private List<UnitDefinition> _heroes = new List<UnitDefinition>();
        private int _selectedIndex;
        private UnitDefinition _selectedDef;

        // Stage
        private RawImage _portraitImg;
        private Text _portraitFallback;
        private Text _chipText;
        private Text _nameText;
        private Text _classText;

        // Details
        private Text[] _statValues = new Text[4];
        private GameObject _xpRow;
        private RectTransform _xpFill;
        private Image _xpFillImg;
        private Text _xpLabel;
        private Text _statusLine;
        private Button _skillsButton;
        private Text _bioText;
        private HeroSkillsView _skillsPanel;
        private Text _actionLeftText;
        private Button _gearButton;
        private Button _recruitButton;

        // Dots nav
        private GameObject _dotsContent;
        private List<Image> _dotSquares = new List<Image>();
        private List<Text> _dotNames = new List<Text>();

        private GearPanelView _gearPanel;
        private GameController _controller;

        // Wired by Bootstrap: the bottom nav (suppressed while
        // this screen is up, the Army/Map pattern) and the way
        // back to the Base tab while that chrome is hidden.
        public BottomNavView Nav { get; set; }
        public event Action OnBackToBaseClicked;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            var safe = SafeArea.Get(canvas);
            // Full-height panel: the bottom chrome is suppressed
            // while the screen is up (see Show), so the panel
            // runs to near the screen's bottom edge, like Army.
            _root = UIHelpers.Panel(canvas.gameObject, "HeroesPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 24 + safe.Bottom), new Vector2(-20, 920 - safe.Top));

            // Header: title, roster count, BACK.
            UIHelpers.LabelInRect(_root, "Title", "HEROES", 34, Color.white,
                new Rect(0.03f, 0.925f, 0.30f, 0.985f), TextAnchor.MiddleLeft);
            _summaryText = UIHelpers.LabelInRect(_root, "Summary", "", 24, Color.white,
                new Rect(0.40f, 0.925f, 0.865f, 0.985f), TextAnchor.MiddleRight);
            _summaryText.verticalOverflow = VerticalWrapMode.Overflow;
            var backBtn = UIHelpers.Button(_root, "BackToBase", "BACK", 24,
                UIHelpers.Hex("#1A2436"), Color.white);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0.875f, 0.925f);
            backRt.anchorMax = new Vector2(0.97f, 0.985f);
            backRt.offsetMin = Vector2.zero;
            backRt.offsetMax = Vector2.zero;
            backBtn.onClick.AddListener(() => { if (OnBackToBaseClicked != null) OnBackToBaseClicked(); });
            _backRect = backRt;
            _backBtn = backBtn;

            BuildStage();
            BuildDetails();
            BuildDots();
            CollectHeroes();

            // The gear overlay parents to the canvas (above
            // this panel) and is closed by Hide().
            _gearPanel = new GearPanelView();
            _gearPanel.Build(canvas.gameObject, _controller, Refresh);
            _skillsPanel = new HeroSkillsView();
            _skillsPanel.Build(canvas.gameObject);
            _skillsPanel.OnUpgraded = () =>
            {
                _controller.SaveGame();
                Refresh();
            };

            _guideChevron = UIHelpers.LabelInRect(_root, "TourGuideChevron", "▼", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _guideChevron.raycastTarget = false;
            _guideChevron.horizontalOverflow = HorizontalWrapMode.Overflow;
            _guideChevron.verticalOverflow = VerticalWrapMode.Overflow;
            var grt = _guideChevron.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.5f, 0.5f);
            grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = new Vector2(70f, 50f);
            _guideChevron.gameObject.SetActive(false);
            _root.SetActive(false);
        }

        private void BuildStage()
        {
            var stage = UIHelpers.Panel(_root, "Stage", UIHelpers.Hex("#050D20"),
                new Vector2(0.02f, 0.475f), new Vector2(0.98f, 0.915f), Vector2.zero, Vector2.zero);

            // Portrait: a cyan-framed square centred on the stage.
            var frame = UIHelpers.Panel(stage, "PortraitFrame", UIHelpers.Hex("#2E7CC4"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-186, -186), new Vector2(186, 186));
            var imgGo = new GameObject("Portrait", typeof(RectTransform));
            imgGo.transform.SetParent(frame.transform, false);
            _portraitImg = imgGo.AddComponent<RawImage>();
            _portraitImg.raycastTarget = false;
            var irt = imgGo.GetComponent<RectTransform>();
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(3, 3);
            irt.offsetMax = new Vector2(-3, -3);
            _portraitFallback = UIHelpers.LabelInRect(frame, "PortraitFallback", "", 130,
                UIHelpers.Hex("#37C8F0"), new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _portraitFallback.raycastTarget = false;

            // Level / status chip, top-left of the portrait.
            var chip = UIHelpers.Panel(frame, "Chip", new Color(0.01f, 0.03f, 0.07f, 0.88f),
                new Vector2(0.03f, 0.885f), new Vector2(0.44f, 0.975f), Vector2.zero, Vector2.zero);
            _chipText = UIHelpers.LabelInRect(chip, "ChipText", "", 21, UIHelpers.Hex("#FFD54A"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _chipText.verticalOverflow = VerticalWrapMode.Overflow;

            // Nameplate across the portrait's bottom edge.
            var plate = UIHelpers.Panel(frame, "Nameplate", new Color(0.01f, 0.03f, 0.07f, 0.86f),
                new Vector2(0f, 0f), new Vector2(1f, 0.235f), Vector2.zero, Vector2.zero);
            _nameText = UIHelpers.LabelInRect(plate, "Name", "", 27, Color.white,
                new Rect(0.045f, 0.36f, 0.97f, 0.97f), TextAnchor.MiddleLeft);
            _nameText.verticalOverflow = VerticalWrapMode.Overflow;
            _classText = UIHelpers.LabelInRect(plate, "Class", "", 19, UIHelpers.Hex("#37C8F0"),
                new Rect(0.045f, 0.03f, 0.97f, 0.38f), TextAnchor.MiddleLeft);
            _classText.verticalOverflow = VerticalWrapMode.Overflow;

            // Hero bio (2026-12-05, Patrick): a plate on
            // the stage's left with the hero's role and a few
            // sentences on what they do in a fight. The
            // portrait keeps the centre, the arrows the edges.
            var bioPlate = UIHelpers.Panel(stage, "HeroBio", UIHelpers.Hex("#0A1830"),
                new Vector2(0.085f, 0.10f), new Vector2(0.375f, 0.90f), Vector2.zero, Vector2.zero);
            _bioText = UIHelpers.LabelInRect(bioPlate, "BioText", "", 20, UIHelpers.Hex("#D7E3F0"),
                new Rect(0.06f, 0.04f, 0.94f, 0.96f), TextAnchor.UpperLeft);
            _bioText.verticalOverflow = VerticalWrapMode.Overflow;
            _bioText.raycastTarget = false;

            // Arrows: cycle the roster with wraparound.
            var prevBtn = UIHelpers.Button(stage, "PrevHero", "‹", 46,
                UIHelpers.Hex("#1A2436"), UIHelpers.Hex("#37C8F0"));
            var prevRt = prevBtn.GetComponent<RectTransform>();
            prevRt.anchorMin = new Vector2(0.045f, 0.5f);
            prevRt.anchorMax = new Vector2(0.045f, 0.5f);
            prevRt.offsetMin = new Vector2(-31, -56);
            prevRt.offsetMax = new Vector2(31, 56);
            prevBtn.onClick.AddListener(() => StepHero(-1));
            var nextBtn = UIHelpers.Button(stage, "NextHero", "›", 46,
                UIHelpers.Hex("#1A2436"), UIHelpers.Hex("#37C8F0"));
            var nextRt = nextBtn.GetComponent<RectTransform>();
            nextRt.anchorMin = new Vector2(0.955f, 0.5f);
            nextRt.anchorMax = new Vector2(0.955f, 0.5f);
            nextRt.offsetMin = new Vector2(-31, -56);
            nextRt.offsetMax = new Vector2(31, 56);
            nextBtn.onClick.AddListener(() => StepHero(1));
        }

        private void BuildDetails()
        {
            var details = UIHelpers.Panel(_root, "HeroDetails", UIHelpers.Hex("#0D2142"),
                new Vector2(0.02f, 0.115f), new Vector2(0.98f, 0.465f), Vector2.zero, Vector2.zero);

            // Stat tiles: HP / ATK / DEF / SPD.
            string[] keys = { "HP", "ATK", "DEF", "SPD" };
            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.03f + i * 0.2425f;
                var tile = UIHelpers.Panel(details, "Stat" + keys[i], UIHelpers.Hex("#091933"),
                    new Vector2(x0, 0.70f), new Vector2(x0 + 0.2275f, 0.97f), Vector2.zero, Vector2.zero);
                _statValues[i] = UIHelpers.LabelInRect(tile, "Value", "", 30, Color.white,
                    new Rect(0f, 0.30f, 1f, 0.97f), TextAnchor.MiddleCenter);
                _statValues[i].verticalOverflow = VerticalWrapMode.Overflow;
                var key = UIHelpers.LabelInRect(tile, "Key", keys[i], 15, UIHelpers.Hex("#8FA3B8"),
                    new Rect(0f, 0.03f, 1f, 0.32f), TextAnchor.MiddleCenter);
                key.verticalOverflow = VerticalWrapMode.Overflow;
            }

            // XP row (recruited): bar + label. The unrecruited
            // status line takes the same slot.
            _xpRow = UIHelpers.Panel(details, "XpRow", UIHelpers.Hex("#091933"),
                new Vector2(0.03f, 0.545f), new Vector2(0.79f, 0.665f), Vector2.zero, Vector2.zero);
            var fillGo = new GameObject("XpFill");
            fillGo.transform.SetParent(_xpRow.transform, false);
            _xpFillImg = fillGo.AddComponent<Image>();
            _xpFillImg.color = UIHelpers.Hex("#1E88E5");
            _xpFillImg.raycastTarget = false;
            _xpFill = fillGo.GetComponent<RectTransform>();
            _xpFill.anchorMin = Vector2.zero;
            _xpFill.anchorMax = new Vector2(0f, 1f);
            _xpFill.offsetMin = Vector2.zero;
            _xpFill.offsetMax = Vector2.zero;
            _xpLabel = UIHelpers.LabelInRect(details, "XpLabel", "", 21, Color.white,
                new Rect(0.805f, 0.545f, 0.97f, 0.665f), TextAnchor.MiddleLeft);
            _xpLabel.verticalOverflow = VerticalWrapMode.Overflow;
            _statusLine = UIHelpers.LabelInRect(details, "StatusLine", "", 21, UIHelpers.Hex("#FFB74D"),
                new Rect(0.03f, 0.545f, 0.97f, 0.665f), TextAnchor.MiddleLeft);
            _statusLine.verticalOverflow = VerticalWrapMode.Overflow;

            // Action row: left text (gear summary when recruited,
            // cost when not) + the GEAR or RECRUIT button.
            _actionLeftText = UIHelpers.LabelInRect(details, "ActionLeft", "", 21, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.03f, 0.16f, 0.685f, 0.42f), TextAnchor.MiddleLeft);
            _actionLeftText.verticalOverflow = VerticalWrapMode.Overflow;
            _gearButton = UIHelpers.Button(details, "GearButton", "GEAR", 22,
                UIHelpers.Hex("#1D4E79"), Color.white);
            var gearRt = _gearButton.GetComponent<RectTransform>();
            gearRt.anchorMin = new Vector2(0.85f, 0.16f);
            gearRt.anchorMax = new Vector2(0.97f, 0.42f);
            gearRt.offsetMin = Vector2.zero;
            gearRt.offsetMax = Vector2.zero;
            _gearButton.onClick.AddListener(() =>
            {
                if (_selectedDef != null && _gearPanel != null)
                {
                    _gearPanel.TourGuidanceActive = _tourGuideMode > 0;
                    _gearPanel.TourGuideMode = PanelModeFor(_tourGuideMode);
                    _gearPanel.TourGuideLine = _guideLineIndex;
                    _gearPanel.DemoScrapId = _demoScrapId;
                    _gearPanel.DemoKeeperId = _demoKeeperId;
                    _gearPanel.Open(_selectedDef);
                }
            });
            _recruitButton = UIHelpers.Button(details, "RecruitButton", "RECRUIT", 22,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var recRt = _recruitButton.GetComponent<RectTransform>();
            recRt.anchorMin = new Vector2(0.85f, 0.16f);
            recRt.anchorMax = new Vector2(0.97f, 0.42f);
            recRt.offsetMin = Vector2.zero;
            recRt.offsetMax = Vector2.zero;
            _recruitButton.onClick.AddListener(() =>
            {
                if (_selectedDef != null) OnRecruitClicked(_selectedDef);
            });

            // SKILLS sits left of GEAR/RECRUIT and is always
            // available — a skillset matters most BEFORE
            // recruiting. Opens the HeroSkillsView overlay.
            _skillsButton = UIHelpers.Button(details, "SkillsButton", "SKILLS", 22,
                UIHelpers.Hex("#1D4E79"), Color.white);
            var skRt = _skillsButton.GetComponent<RectTransform>();
            skRt.anchorMin = new Vector2(0.715f, 0.16f);
            skRt.anchorMax = new Vector2(0.845f, 0.42f);
            skRt.offsetMin = Vector2.zero;
            skRt.offsetMax = Vector2.zero;
            _skillsButton.onClick.AddListener(() =>
            {
                if (_selectedDef != null && _skillsPanel != null)
                {
                    OwnedUnit unit = null;
                    var heroes = _controller != null && _controller.State != null
                        ? _controller.State.Heroes : null;
                    if (heroes != null)
                        foreach (var h in heroes)
                            if (h != null && h.Id == _selectedDef.Id) { unit = h; break; }
                    _skillsPanel.Open(_selectedDef, unit,
                        _controller != null ? _controller.SkillProgress : null);
                }
            });
        }

        private void BuildDots()
        {
            _dotsContent = UIHelpers.Panel(_root, "DotsNav", UIHelpers.Hex("#16202F"),
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.10f), Vector2.zero, Vector2.zero);
        }

        // The roster: heroes only (IsHero), sorted by class then
        // name (the old list's order). Dots are built to match.
        private void CollectHeroes()
        {
            _heroes.Clear();
            foreach (var def in _controller.UnitDefinitions)
            {
                if (def != null && def.IsHero) _heroes.Add(def);
            }
            _heroes.Sort((a, b) =>
            {
                int c = a.Class.CompareTo(b.Class);
                return c != 0 ? c : string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.Ordinal);
            });
            _selectedIndex = 0;
            _selectedDef = _heroes.Count > 0 ? _heroes[0] : null;

            for (int i = _dotsContent.transform.childCount - 1; i >= 0; i--)
                Destroy(_dotsContent.transform.GetChild(i).gameObject);
            _dotSquares.Clear();
            _dotNames.Clear();
            const float entryW = 168f;
            float totalW = _heroes.Count * entryW;
            for (int i = 0; i < _heroes.Count; i++)
            {
                int idx = i;
                var entry = UIHelpers.Button(_dotsContent, "Dot" + _heroes[i].Id, "", 20,
                    UIHelpers.Hex("#16202F"), Color.white);
                var ert = entry.GetComponent<RectTransform>();
                ert.anchorMin = new Vector2(0.5f, 0.5f);
                ert.anchorMax = new Vector2(0.5f, 0.5f);
                ert.offsetMin = new Vector2(-totalW / 2f + idx * entryW + 8f, -26f);
                ert.offsetMax = new Vector2(-totalW / 2f + (idx + 1) * entryW - 8f, 26f);
                // Strip the button's own label; the entry carries
                // a dot square + the hero's short name instead.
                var btnLabel = entry.GetComponentInChildren<Text>();
                if (btnLabel != null) btnLabel.text = "";
                var dot = UIHelpers.Panel(entry.gameObject, "DotSquare", UIHelpers.Hex("#2E4A6B"),
                    new Vector2(0.06f, 0.5f), new Vector2(0.06f, 0.5f),
                    new Vector2(-8, -8), new Vector2(8, 8));
                _dotSquares.Add(dot.GetComponent<Image>());
                var nm = UIHelpers.LabelInRect(entry.gameObject, "DotName", ShortName(_heroes[i]), 21,
                    UIHelpers.Hex("#8FA3B8"), new Rect(0.16f, 0f, 0.97f, 1f), TextAnchor.MiddleLeft);
                nm.verticalOverflow = VerticalWrapMode.Overflow;
                nm.raycastTarget = false;
                _dotNames.Add(nm);
                entry.onClick.AddListener(() => SelectHero(idx));
            }
        }

        public void Show()
        {
            _root.SetActive(true);
            if (Nav != null) Nav.SetSuppressed(true);
            Refresh();
        }

        public void Hide()
        {
            if (_gearPanel != null && _gearPanel.IsOpen) _gearPanel.Close();
            if (Nav != null) Nav.SetSuppressed(false);
            _root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (visible) Show(); else Hide();
        }

        private void StepHero(int dir)
        {
            if (_heroes.Count == 0) return;
            SelectHero((_selectedIndex + dir + _heroes.Count) % _heroes.Count);
        }

        private void SelectHero(int index)
        {
            if (index < 0 || index >= _heroes.Count) return;
            _selectedIndex = index;
            _selectedDef = _heroes[index];
            Refresh();
        }

        public void Refresh()
        {
            if (_root == null || !_root.activeSelf) return;
            int recruited = _controller.Recruitment != null ? _controller.Recruitment.CountHeroes() : 0;
            _summaryText.text = $"Heroes: {recruited} / {RecruitmentService.MaxHeroes} recruited";

            var def = _selectedDef;
            if (def == null) return;
            var ownedUnit = _controller.State.Heroes != null
                ? _controller.State.Heroes.Find(u => u.Id == def.Id)
                : null;
            bool owned = ownedUnit != null;
            int lvl = owned ? ownedUnit.Level : 1;

            // Stage: portrait (dimmed until recruited), chip,
            // nameplate.
            var tex = HeroIconTexture(def.Id);
            _portraitImg.texture = tex;
            _portraitImg.color = owned ? Color.white : new Color(0.42f, 0.42f, 0.48f, 1f);
            _portraitFallback.gameObject.SetActive(tex == null);
            if (tex == null) _portraitFallback.text = ShortName(def).Substring(0, 1);
            _chipText.text = owned ? $"Lv {lvl}" : "NOT RECRUITED";
            _chipText.color = owned ? UIHelpers.Hex("#FFD54A") : UIHelpers.Hex("#FFB74D");
            _nameText.text = def.DisplayName;
            _classText.text = def.Class.ToString().ToUpperInvariant() + " ★ HERO";
            if (_bioText != null) _bioText.text = BioFor(def.Id);

            // Details: geared, level-scaled stats (the same
            // numbers the fights use; unrecruited preview Lv 1).
            DisplayStats(def, lvl, owned, out int hp, out int atk, out int dfn, out int spd, out var bonuses);
            _statValues[0].text = hp.ToString();
            _statValues[1].text = atk.ToString();
            _statValues[2].text = dfn.ToString();
            _statValues[3].text = spd.ToString();

            var recruitStatus = _controller.Recruitment.CheckRecruit(def, out var cost, out var reason);
            if (owned)
            {
                _xpRow.SetActive(true);
                _xpLabel.gameObject.SetActive(true);
                _statusLine.gameObject.SetActive(false);
                bool maxed = lvl >= 20;
                int need = UnitStats.XpToNextLevel(lvl);
                float frac = maxed ? 1f : Mathf.Clamp01(ownedUnit.XP / (float)need);
                _xpFill.anchorMax = new Vector2(Mathf.Max(frac, 0.003f), 1f);
                _xpFillImg.color = maxed ? UIHelpers.Hex("#C49000") : UIHelpers.Hex("#1E88E5");
                _xpLabel.text = maxed ? "MAX LEVEL" : $"XP {ownedUnit.XP} / {need}";
                _xpLabel.color = maxed ? UIHelpers.Hex("#FFD54A") : Color.white;

                _gearButton.gameObject.SetActive(true);
                _recruitButton.gameObject.SetActive(false);
                int equipped = 0;
                if (_controller.State.GearInventory != null)
                {
                    foreach (var p in _controller.State.GearInventory)
                        if (p != null && p.EquippedHero == (int)def.Id) equipped++;
                }
                var gearLabel = _gearButton.GetComponentInChildren<Text>();
                if (gearLabel != null) gearLabel.text = $"GEAR ({equipped}/6)";
                _actionLeftText.text = bonuses.IsEmpty
                    ? "Gear: none equipped"
                    : "Gear: " + GearSummary(bonuses);
                _actionLeftText.color = UIHelpers.Hex("#C0C8D0");
            }
            else
            {
                _xpRow.SetActive(false);
                _xpLabel.gameObject.SetActive(false);
                _statusLine.gameObject.SetActive(true);
                _statusLine.text = recruitStatus == RecruitStatus.CanRecruit
                    ? "Ready to recruit — Lv 1 stats shown"
                    : reason;
                _gearButton.gameObject.SetActive(false);
                _recruitButton.gameObject.SetActive(true);
                UIHelpers.SetButtonEnabled(_recruitButton, recruitStatus == RecruitStatus.CanRecruit);
                _actionLeftText.text = "Cost: " + CostText(cost);
                _actionLeftText.color = UIHelpers.Hex("#FFD166");
            }

            // Dots highlight.
            for (int i = 0; i < _dotSquares.Count; i++)
            {
                bool on = i == _selectedIndex;
                _dotSquares[i].color = on ? UIHelpers.Hex("#37C8F0") : UIHelpers.Hex("#2E4A6B");
                _dotNames[i].color = on ? Color.white : UIHelpers.Hex("#8FA3B8");
            }

            UpdateGuideTarget();
        }

        // Hero bios for the stage's left plate (2026-12-05):
        // a role line plus what the hero actually does,
        // written from the SkillCatalog numbers so the text
        // never promises more than the skills deliver.
        // The one-line role each hero carries (2026-12-08):
        // the Heroes menu's bio header and the tour's starter
        // pick cards both read it from here, so the two
        // screens can never drift apart.
        internal static string RoleLineFor(UnitId id)
        {
            switch (id)
            {
                case UnitId.HeroReyes: return "COMMANDER \u2014 BOSS-KILLER";
                case UnitId.HeroVega: return "MARKSMAN \u2014 DAMAGE DEALER";
                case UnitId.HeroOkafor: return "TANK \u2014 TEAM PROTECTOR";
                case UnitId.HeroWard: return "MEDIC \u2014 TEAM SUPPORT";
                default: return "";
            }
        }

        private static string BioFor(UnitId id)
        {
            switch (id)
            {
                case UnitId.HeroReyes:
                    return "<color=#37C8F0><b>" + RoleLineFor(id) + "</b></color>\n\n"
                        + "Elena leads from the front. Rally raises the whole team's attack and Bulwark its defense, and because infantry counters the mech, her own strikes hit Morbius 3 hardest of all — Precision Strike is the biggest single hit your team can land. If one hero belongs in every lair team, it's her.";
                case UnitId.HeroVega:
                    return "<color=#37C8F0><b>" + RoleLineFor(id) + "</b></color>\n\n"
                        + "Marcus has the highest attack of any hero — and the least health. Deadeye charges his next two shots to 1.5x damage, Piercing Shot ignores the boss's defense entirely, and Suppressing Fire cuts the boss's attack by 20%. Keep him standing and he ends fights.";
                case UnitId.HeroOkafor:
                    return "<color=#37C8F0><b>" + RoleLineFor(id) + "</b></color>\n\n"
                        + "Obinna is the wall: the toughest hero you can field. Aegis Protocol shields the whole team, Guardian Taunt forces the boss's basic attacks onto him instead of your damage dealers, and Armor Break cracks the boss's defense open for everyone. The team's survival plan starts with him.";
                case UnitId.HeroWard:
                    return "<color=#37C8F0><b>" + RoleLineFor(id) + "</b></color>\n\n"
                        + "Elias keeps everyone else standing. Field Treatment heals the most wounded hero, Nano-Weave wraps the team in extra defense, and Vitality Serum raises one hero's health for the rest of the fight — one dose each. He barely scratches the boss himself; what he buys the team is time.";
                default:
                    return "";
            }
        }

        // The stats the menus show (2026-11-28): level-scaled,
        // plus the hero's gear when recruited — the same
        // ApplyBonuses formula the fights use, so what the
        // player reads here is what fights with. (Research
        // multipliers are NOT shown here — a pre-existing gap:
        // the lair applies them on top.)
        private void DisplayStats(UnitDefinition def, int level, bool owned,
            out int hp, out int atk, out int dfn, out int spd, out GearBonuses bonuses)
        {
            hp = Mathf.RoundToInt(UnitStats.ScaledHealth(def, level));
            atk = Mathf.RoundToInt(UnitStats.ScaledAttack(def, level));
            dfn = Mathf.RoundToInt(UnitStats.ScaledDefense(def, level));
            spd = UnitStats.ScaledSpeed(def, level);
            bonuses = GearBonuses.None;
            if (owned && _controller.Gear != null)
            {
                bonuses = _controller.Gear.TotalBonuses((int)def.Id);
                GearService.ApplyBonuses(bonuses, ref hp, ref atk, ref dfn);
                spd += bonuses.Speed;
            }
        }

        private static string GearSummary(GearBonuses b)
        {
            var parts = new List<string>();
            if (b.HpFlat != 0f) parts.Add($"HP +{Mathf.RoundToInt(b.HpFlat)}");
            if (b.HpPct != 0f) parts.Add($"HP +{Mathf.RoundToInt(b.HpPct * 100f)}%");
            if (b.AtkFlat != 0f) parts.Add($"ATK +{Mathf.RoundToInt(b.AtkFlat)}");
            if (b.AtkPct != 0f) parts.Add($"ATK +{Mathf.RoundToInt(b.AtkPct * 100f)}%");
            if (b.DefFlat != 0f) parts.Add($"DEF +{Mathf.RoundToInt(b.DefFlat)}");
            if (b.DefPct != 0f) parts.Add($"DEF +{Mathf.RoundToInt(b.DefPct * 100f)}%");
            if (b.Speed != 0) parts.Add($"SPD +{b.Speed}");
            if (b.Accuracy != 0) parts.Add($"ACC +{b.Accuracy}");
            if (b.Resistance != 0) parts.Add($"RES +{b.Resistance}");
            return string.Join("  ·  ", parts);
        }

        private static string CostText(ResourceCost cost)
        {
            var parts = new List<string>();
            if (cost.Biomass > 0) parts.Add($"{cost.Biomass} Biomass");
            if (cost.Alloy > 0) parts.Add($"{cost.Alloy} Alloy");
            if (cost.Helium3 > 0) parts.Add($"{cost.Helium3} Helium-3");
            return parts.Count > 0 ? string.Join(", ", parts) : "Free";
        }

        private static string ShortName(UnitDefinition def)
        {
            switch (def.Id)
            {
                case UnitId.HeroReyes: return "Reyes";
                case UnitId.HeroVega: return "Vega";
                case UnitId.HeroOkafor: return "Okafor";
                case UnitId.HeroWard: return "Ward";
            }
            // Future heroes: the last word of the display name.
            var name = def.DisplayName ?? "";
            int sp = name.LastIndexOf(' ');
            return sp >= 0 && sp < name.Length - 1 ? name.Substring(sp + 1) : name;
        }

        // The hero's menu portrait (rendered by BuildHero<Name>.py
        // into Resources/Textures), or null when not installed.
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

        private void OnRecruitClicked(UnitDefinition def)
        {
            if (_controller.Recruitment.TryRecruit(def, out _))
            {
                _controller.SaveGame();
            }
            _controller.NotifyChanged();
            Refresh();
        }
    }
}
