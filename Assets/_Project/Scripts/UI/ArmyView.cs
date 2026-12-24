using System;
using System.Collections.Generic;
using System.Text;
using LunarDominion.Core;
using LunarDominion.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Army screen — the Option A formation builder
    /// (Patrick's concept image, picked 2026-11-30): army tabs +
    /// status badge + capacity across the top, a COMMANDER banner
    /// (the army's hero, with a picker), unit-art cards in a
    /// 2-column grid with −/+ steppers, and a footer with army
    /// strength, the capacity bar, and CONFIRM ARMY.
    ///
    /// Steppers and the commander picker STAGE changes — nothing
    /// is written to the roster until CONFIRM ARMY applies them
    /// (assign takes the strongest free unit first, unassign
    /// returns the weakest first — the same order the old live
    /// screen used). Switching army tabs or leaving the screen
    /// discards staged changes.
    ///
    /// The rules underneath are unchanged: up to
    /// GameState.MaxArmies armies unlocked by Nexus level; each
    /// army is a hero pick plus assigned troops, capped at
    /// GameState.ArmySlotCap (20/40/80/160 by Nexus) INCLUDING
    /// the hero; a unit or hero serves in only one army; rosters
    /// are the actual OwnedUnit instances in
    /// GameState.ArmyRosters, saved by serial; while an army is
    /// out its roster is locked (Bootstrap supplies IsArmyOut);
    /// injured troops stay assigned but sit out. Card art loads
    /// from Resources/Textures/Units/{UnitId} and falls back to a
    /// class-coloured tile when the art is not installed.</summary>
    public class ArmyView : MonoBehaviour
    {
        public Func<int, bool> IsArmyOut;

        // Wired by Bootstrap: the bottom nav (the Army screen
        // suppresses the whole bottom chrome while it is up —
        // Patrick 2026-11-30, for operating room — the same
        // pattern as the Map and the lair) and the way back to
        // the Base tab while that chrome is hidden.
        public BottomNavView Nav { get; set; }
        public event Action OnBackToBaseClicked;

        private GameObject _root;
        private GameObject _cardsContent;
        private RectTransform _contentRt;
        // Cards are rebuilt only when the STRUCTURE changes
        // (selection, membership, levels, locks, staged edits) —
        // Refresh() runs on every state tick, and rebuilding
        // every time left the old cards in the layout for a frame
        // (Destroy is deferred), piling two sets on top of each
        // other.
        private string _builtSignature;
        private Text _summaryText;
        private Text _statusText;
        private Text _capacityText;
        private readonly Button[] _armyTabs = new Button[GameState.MaxArmies];
        private readonly Text[] _armyTabLabels = new Text[GameState.MaxArmies];
        private int _selectedArmy;

        // Commander banner widgets.
        private RawImage _cmdrPortrait;
        private Text _cmdrPortraitInitial;
        private Text _cmdrName;
        private Text _cmdrSub;
        private Text _cmdrState;
        private Button _cmdrButton;
        private Text _cmdrButtonLabel;

        // Footer widgets.
        private Text _strengthText;
        private RectTransform _capBarFillRt;
        private Text _capBarText;
        private Button _confirmButton;

        // Staged edits for the selected army (see class summary).
        // _staged maps a unit type to its net count change;
        // _stagedHeroSerial is 0 = no hero change, -1 = remove
        // the current commander, >0 = assign that hero serial.
        private readonly Dictionary<UnitId, int> _staged = new Dictionary<UnitId, int>();
        private int _stagedHeroSerial;

        // Commander picker overlay.
        private GameObject _pickerRoot;
        private GameObject _pickerRows;

        // Tour guidance (step 7, Patrick 2026-11-30): one gold
        // chevron at a time walks the player through building
        // the army — the banner's CHOOSE button, the starter
        // officer's ASSIGN in the picker, the Scout Marine
        // card's + stepper, then CONFIRM ARMY. The
        // TutorialView switches it on for that step only.
        private bool _tourGuidance;
        private RectTransform _guideTarget;
        private Text _guideChevron;
        private RectTransform _scoutPlusRect;
        private RectTransform _starterAssignRect;
        private RectTransform _backRect;
        private RectTransform _army1TabRect;
        private bool _guideFlipped;

        public bool TourGuidanceActive
        {
            get { return _tourGuidance; }
            set { _tourGuidance = value; UpdateGuideTarget(); }
        }

        public bool IsShown { get { return _root != null && _root.activeSelf; } }

        private GameController _controller;
        private readonly Dictionary<UnitId, UnitDefinition> _defs = new Dictionary<UnitId, UnitDefinition>();

        private GameState State => _controller != null ? _controller.State : null;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            if (controller != null && controller.UnitDefinitions != null)
            {
                foreach (var def in controller.UnitDefinitions)
                {
                    if (def != null && !_defs.ContainsKey(def.Id)) _defs[def.Id] = def;
                }
            }
            var safe = SafeArea.Get(canvas);
            // The bottom sits near the screen's bottom edge, not
            // above the nav bar: the nav is suppressed while this
            // screen is up (see Show), so the panel gets the full
            // height — more room for the commander banner and the
            // cards (Patrick, 2026-11-30).
            _root = UIHelpers.Panel(canvas.gameObject, "ArmyPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 24 + safe.Bottom), new Vector2(-20, 920 - safe.Top));

            // Header: army tabs left, status badge, capacity right.
            for (int i = 0; i < GameState.MaxArmies; i++)
            {
                int army = i;
                var btn = UIHelpers.Button(_root, "ArmyTab" + i, "Army " + (i + 1), 26,
                    UIHelpers.Hex("#1A2436"), Color.white);
                var rt = btn.GetComponent<RectTransform>();
                float x0 = 0.03f + i * 0.195f;
                rt.anchorMin = new Vector2(x0, 0.915f);
                rt.anchorMax = new Vector2(x0 + 0.185f, 0.975f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                btn.onClick.AddListener(() => { ClearStaging(); _selectedArmy = army; ClosePicker(); Refresh(); });
                _armyTabs[i] = btn;
                if (i == 0) _army1TabRect = rt;
                _armyTabLabels[i] = btn.GetComponentInChildren<Text>();
            }
            _statusText = UIHelpers.LabelInRect(_root, "Status", "", 24, UIHelpers.Hex("#7CE6A3"),
                new Rect(0.625f, 0.915f, 0.76f, 0.975f), TextAnchor.MiddleLeft);
            _statusText.verticalOverflow = VerticalWrapMode.Overflow;
            _capacityText = UIHelpers.LabelInRect(_root, "Capacity", "", 24, Color.white,
                new Rect(0.765f, 0.915f, 0.885f, 0.975f), TextAnchor.MiddleRight);
            _capacityText.verticalOverflow = VerticalWrapMode.Overflow;
            // The way out while the bottom chrome is suppressed.
            var backBtn = UIHelpers.Button(_root, "BackToBase", "BACK", 24,
                UIHelpers.Hex("#1A2436"), Color.white);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0.89f, 0.915f);
            backRt.anchorMax = new Vector2(0.97f, 0.975f);
            backRt.offsetMin = Vector2.zero;
            backRt.offsetMax = Vector2.zero;
            backBtn.onClick.AddListener(() => { if (OnBackToBaseClicked != null) OnBackToBaseClicked(); });
            _backRect = backRt;

            BuildCommanderBanner();
            BuildFooter();

            _summaryText = UIHelpers.LabelInRect(_root, "Summary", "", 22, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.03f, 0.725f, 0.97f, 0.768f), TextAnchor.MiddleCenter);
            _summaryText.verticalOverflow = VerticalWrapMode.Overflow;

            BuildCardsScroll();
            BuildPicker();
            _root.SetActive(false);
        }

        private void BuildCommanderBanner()
        {
            var banner = UIHelpers.Panel(_root, "CommanderBanner", UIHelpers.Hex("#0D2142"),
                new Vector2(0.03f, 0.775f), new Vector2(0.97f, 0.905f), Vector2.zero, Vector2.zero);

            var portraitHolder = UIHelpers.Panel(banner, "Portrait", UIHelpers.Hex("#12263F"),
                new Vector2(0.015f, 0.08f), new Vector2(0.105f, 0.92f), Vector2.zero, Vector2.zero);
            var portraitGo = new GameObject("PortraitImage", typeof(RectTransform));
            portraitGo.transform.SetParent(portraitHolder.transform, false);
            var portraitRt = portraitGo.GetComponent<RectTransform>();
            portraitRt.anchorMin = Vector2.zero;
            portraitRt.anchorMax = Vector2.one;
            portraitRt.offsetMin = Vector2.zero;
            portraitRt.offsetMax = Vector2.zero;
            _cmdrPortrait = portraitGo.AddComponent<RawImage>();
            _cmdrPortraitInitial = UIHelpers.LabelInRect(portraitHolder, "Initial", "", 44, Color.white,
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);

            _cmdrName = UIHelpers.LabelInRect(banner, "Name", "", 30, Color.white,
                new Rect(0.12f, 0.52f, 0.79f, 0.95f), TextAnchor.MiddleLeft);
            _cmdrName.fontStyle = FontStyle.Bold;
            _cmdrName.verticalOverflow = VerticalWrapMode.Overflow;
            _cmdrSub = UIHelpers.LabelInRect(banner, "Sub", "", 23, UIHelpers.Hex("#8FA3BD"),
                new Rect(0.12f, 0.12f, 0.79f, 0.50f), TextAnchor.MiddleLeft);
            _cmdrSub.verticalOverflow = VerticalWrapMode.Overflow;
            _cmdrState = UIHelpers.LabelInRect(banner, "State", "", 24, UIHelpers.Hex("#7CE6A3"),
                new Rect(0.80f, 0.55f, 0.965f, 0.95f), TextAnchor.MiddleRight);
            _cmdrState.verticalOverflow = VerticalWrapMode.Overflow;

            _cmdrButton = UIHelpers.Button(banner, "CommanderButton", "CHOOSE", 24,
                UIHelpers.Hex("#1A2436"), Color.white);
            var brt = _cmdrButton.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.80f, 0.10f);
            brt.anchorMax = new Vector2(0.965f, 0.48f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _cmdrButtonLabel = _cmdrButton.GetComponentInChildren<Text>();
            _cmdrButton.onClick.AddListener(OpenPicker);
        }

        private void BuildFooter()
        {
            _strengthText = UIHelpers.LabelInRect(_root, "Strength", "", 25, Color.white,
                new Rect(0.03f, 0.03f, 0.315f, 0.12f), TextAnchor.MiddleLeft);
            _strengthText.verticalOverflow = VerticalWrapMode.Overflow;

            UIHelpers.LabelInRect(_root, "CapBarLabel", "Troop capacity", 20, UIHelpers.Hex("#8FA3BD"),
                new Rect(0.325f, 0.098f, 0.55f, 0.135f), TextAnchor.MiddleLeft);
            _capBarText = UIHelpers.LabelInRect(_root, "CapBarText", "", 20, Color.white,
                new Rect(0.55f, 0.098f, 0.685f, 0.135f), TextAnchor.MiddleRight);
            _capBarText.verticalOverflow = VerticalWrapMode.Overflow;
            var barBg = UIHelpers.Panel(_root, "CapBarBg", UIHelpers.Hex("#1A2436"),
                new Vector2(0.325f, 0.055f), new Vector2(0.685f, 0.092f), Vector2.zero, Vector2.zero);
            var fill = UIHelpers.Panel(barBg, "CapBarFill", UIHelpers.Hex("#22B8E6"),
                new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, Vector2.zero);
            _capBarFillRt = fill.GetComponent<RectTransform>();

            _confirmButton = UIHelpers.Button(_root, "ConfirmArmy", "CONFIRM ARMY", 26,
                UIHelpers.Hex("#111111"), Color.white);
            var crt = _confirmButton.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.70f, 0.03f);
            crt.anchorMax = new Vector2(0.97f, 0.12f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            _confirmButton.onClick.AddListener(ConfirmStaged);

            // The tour guide chevron: a gold down-triangle that
            // bobs over the control the player needs next. It
            // never takes a tap (raycast off) and Update keeps
            // it the last sibling, over cards and picker alike.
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
        }

        private void BuildCardsScroll()
        {
            var scrollGo = new GameObject("CardsScroll");
            scrollGo.transform.SetParent(_root.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.02f, 0.145f);
            scrollRt.anchorMax = new Vector2(0.98f, 0.715f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            var scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = UIHelpers.Hex("#0F1724");
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.AddComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = Vector2.zero;
            viewportRt.offsetMax = Vector2.zero;
            var viewportImg = viewportGo.AddComponent<Image>();
            viewportImg.color = UIHelpers.Hex("#0F1724");
            var mask = viewportGo.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            scroll.viewport = viewportRt;

            _cardsContent = new GameObject("Content");
            _cardsContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _cardsContent.AddComponent<RectTransform>();
            _contentRt = contentRt;
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            // NOTE (kept from the 2026-11-12 rows version): no
            // layout group / content size fitter here — cards are
            // positioned explicitly in RebuildCards and the
            // content height is set by hand. The layout-group
            // version of this exact scroll setup positioned
            // rebuilt rows with near-zero heights and piled them
            // on top of each other (Patrick's screenshots).
            // Explicit positions cannot drift.
            scroll.content = contentRt;
        }

        private void BuildPicker()
        {
            _pickerRoot = UIHelpers.Panel(_root, "CommanderPicker", new Color(0.01f, 0.03f, 0.08f, 0.97f),
                new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.98f), Vector2.zero, Vector2.zero);
            UIHelpers.LabelInRect(_pickerRoot, "Title", "CHOOSE COMMANDER", 30, Color.white,
                new Rect(0.05f, 0.885f, 0.95f, 0.965f), TextAnchor.MiddleCenter);
            _pickerRows = new GameObject("PickerRows", typeof(RectTransform));
            _pickerRows.transform.SetParent(_pickerRoot.transform, false);
            var rowsRt = _pickerRows.GetComponent<RectTransform>();
            rowsRt.anchorMin = new Vector2(0.05f, 0.13f);
            rowsRt.anchorMax = new Vector2(0.95f, 0.87f);
            rowsRt.offsetMin = Vector2.zero;
            rowsRt.offsetMax = Vector2.zero;
            var close = UIHelpers.Button(_pickerRoot, "PickerClose", "CLOSE", 24,
                UIHelpers.Hex("#1A2436"), Color.white);
            var crt = close.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.40f, 0.03f);
            crt.anchorMax = new Vector2(0.60f, 0.105f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            close.onClick.AddListener(ClosePicker);
            _pickerRoot.SetActive(false);
        }

        public void Show()
        {
            _root.SetActive(true);
            if (Nav != null) Nav.SetSuppressed(true);
            // Tour 1's army step teaches Army 1 only: while
            // the guidance is on, the screen opens on
            // Army 1 even if a later army was the last tab
            // viewed (Patrick 2026-12-24 — a fresh player
            // landed on the locked Army 3 tab, where
            // CHOOSE and CONFIRM are dead and the tour
            // could not advance).
            if (_tourGuidance && _selectedArmy != 0)
            {
                ClearStaging();
                _selectedArmy = 0;
                ClosePicker();
            }
            Refresh();
        }

        public void Hide()
        {
            // Leaving the screen discards staged changes.
            ClearStaging();
            ClosePicker();
            if (Nav != null) Nav.SetSuppressed(false);
            _root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (visible) Show(); else Hide();
        }

        // ---- roster queries (unchanged semantics) ----

        private int ArmyOfUnit(OwnedUnit unit)
        {
            var state = State;
            if (state == null || unit == null) return -1;
            for (int army = 0; army < GameState.MaxArmies; army++)
            {
                var roster = state.GetRoster(army);
                if (roster != null && roster.Contains(unit)) return army;
            }
            return -1;
        }

        private bool IsHero(OwnedUnit unit)
        {
            return unit != null && (unit.Id == UnitId.HeroReyes || unit.Id == UnitId.HeroVega || unit.Id == UnitId.HeroOkafor
                || unit.Id == UnitId.HeroWard);
        }

        private OwnedUnit RosterHero(int army)
        {
            var roster = State != null ? State.GetRoster(army) : null;
            if (roster == null) return null;
            foreach (var unit in roster) if (IsHero(unit)) return unit;
            return null;
        }

        private OwnedUnit FindHero(int serial)
        {
            var state = State;
            if (state == null || state.Heroes == null) return null;
            foreach (var hero in state.Heroes)
                if (hero != null && hero.Serial == serial) return hero;
            return null;
        }

        private bool ArmyOut(int army)
        {
            return IsArmyOut != null && IsArmyOut(army);
        }

        private bool Editable(int army)
        {
            var state = State;
            return state != null && state.ArmyUnlocked(army) && !ArmyOut(army);
        }

        private List<OwnedUnit> FreeUnitsOfType(UnitId id)
        {
            var result = new List<OwnedUnit>();
            var state = State;
            if (state == null || state.Army == null) return result;
            foreach (var unit in state.Army)
            {
                if (unit != null && unit.Id == id && ArmyOfUnit(unit) < 0) result.Add(unit);
            }
            // Strongest first: assigning takes your best spare.
            result.Sort((a, b) => a.Level != b.Level ? b.Level - a.Level : b.XP - a.XP);
            return result;
        }

        private List<OwnedUnit> AssignedOfType(int army, UnitId id)
        {
            var result = new List<OwnedUnit>();
            var roster = State != null ? State.GetRoster(army) : null;
            if (roster == null) return result;
            foreach (var unit in roster)
            {
                if (unit != null && unit.Id == id) result.Add(unit);
            }
            // Weakest first: unassigning returns your weakest.
            result.Sort((a, b) => a.Level != b.Level ? a.Level - b.Level : a.XP - b.XP);
            return result;
        }

        private string NameOf(UnitId id)
        {
            return _defs.TryGetValue(id, out var def) && def != null ? def.DisplayName : id.ToString();
        }

        // ---- staging ----

        private void ClearStaging()
        {
            _staged.Clear();
            _stagedHeroSerial = 0;
        }

        private bool HasStagedChanges()
        {
            return _staged.Count > 0 || _stagedHeroSerial != 0;
        }

        private int StagedDelta(UnitId id)
        {
            return _staged.TryGetValue(id, out var d) ? d : 0;
        }

        private void StageDelta(UnitDefinition def, int change)
        {
            int army = _selectedArmy;
            if (!Editable(army)) return;
            var assigned = AssignedOfType(army, def.Id);
            var free = FreeUnitsOfType(def.Id);
            int delta = StagedDelta(def.Id);
            int assignedEff = assigned.Count + delta;
            int freeEff = free.Count - delta;
            if (change > 0)
            {
                if (freeEff <= 0) return;
                if (EffectiveCount() >= State.ArmySlotCap) return;
            }
            else
            {
                if (assignedEff <= 0) return;
            }
            delta += change;
            if (delta == 0) _staged.Remove(def.Id); else _staged[def.Id] = delta;
            Refresh();
        }

        // The commander the screen currently shows: the staged
        // pick when there is one, else the roster's hero.
        private OwnedUnit EffectiveHero(int army)
        {
            if (_stagedHeroSerial == -1) return null;
            if (_stagedHeroSerial > 0) return FindHero(_stagedHeroSerial);
            return RosterHero(army);
        }

        private int EffectiveCount()
        {
            var state = State;
            if (state == null) return 0;
            int army = _selectedArmy;
            var roster = state.GetRoster(army);
            int count = roster != null ? roster.Count : 0;
            foreach (var kv in _staged) count += kv.Value;
            var liveHero = RosterHero(army);
            var effHero = EffectiveHero(army);
            if (liveHero != null && effHero == null) count -= 1;
            else if (liveHero == null && effHero != null) count += 1;
            return count;
        }

        // The roster as it will look after CONFIRM: live roster,
        // staged hero swap applied, staged troop removals taken
        // weakest-first, staged additions taken strongest-first.
        private List<OwnedUnit> EffectiveRoster(int army)
        {
            var result = new List<OwnedUnit>();
            var state = State;
            if (state == null) return result;
            var roster = state.GetRoster(army);
            if (roster != null) result.AddRange(roster);
            var liveHero = RosterHero(army);
            var effHero = EffectiveHero(army);
            if (liveHero != null && effHero != liveHero) result.Remove(liveHero);
            if (effHero != null && !result.Contains(effHero)) result.Add(effHero);
            foreach (var kv in _staged)
            {
                if (kv.Value < 0)
                {
                    var list = AssignedOfType(army, kv.Key);
                    int n = Math.Min(-kv.Value, list.Count);
                    for (int i = 0; i < n; i++) result.Remove(list[i]);
                }
                else if (kv.Value > 0)
                {
                    var pool = FreeUnitsOfType(kv.Key);
                    int n = Math.Min(kv.Value, pool.Count);
                    for (int i = 0; i < n; i++) result.Add(pool[i]);
                }
            }
            return result;
        }

        private long UnitPower(OwnedUnit unit)
        {
            if (unit == null || !_defs.TryGetValue(unit.Id, out var def) || def == null) return 0;
            int level = Math.Max(1, unit.Level);
            long basePower = def.BaseHealth + 8L * def.BaseAttack + 4L * def.BaseDefense;
            return (long)Math.Round(basePower * (1.0 + 0.08 * (level - 1)));
        }

        private void ConfirmStaged()
        {
            var state = State;
            int army = _selectedArmy;
            if (state == null || !Editable(army) || !HasStagedChanges()) return;
            var roster = state.GetRoster(army);
            if (roster == null) { ClearStaging(); Refresh(); return; }

            // Removals first (weakest first) — they free capacity
            // for the additions below.
            foreach (var kv in _staged)
            {
                if (kv.Value >= 0) continue;
                var list = AssignedOfType(army, kv.Key);
                int n = Math.Min(-kv.Value, list.Count);
                for (int i = 0; i < n; i++) roster.Remove(list[i]);
            }
            // Commander change.
            if (_stagedHeroSerial == -1)
            {
                var hero = RosterHero(army);
                if (hero != null) roster.Remove(hero);
            }
            else if (_stagedHeroSerial > 0)
            {
                var hero = FindHero(_stagedHeroSerial);
                var current = RosterHero(army);
                if (current != null && current != hero) roster.Remove(current);
                if (hero != null && ArmyOfUnit(hero) < 0 && roster.Count < state.ArmySlotCap)
                    roster.Add(hero);
            }
            // Additions (strongest free first), capacity-clamped.
            foreach (var kv in _staged)
            {
                if (kv.Value <= 0) continue;
                var pool = FreeUnitsOfType(kv.Key);
                int n = Math.Min(kv.Value, Math.Min(pool.Count, state.ArmySlotCap - roster.Count));
                for (int i = 0; i < n; i++) roster.Add(pool[i]);
            }
            ClearStaging();
            ClosePicker();
            AfterEdit();
        }

        private void AfterEdit()
        {
            _controller.SaveGame();
            _controller.NotifyChanged();
            Refresh();
        }

        // ---- refresh ----

        public void Refresh()
        {
            var state = State;
            if (state == null || _root == null) return;
            int army = _selectedArmy;
            bool unlocked = state.ArmyUnlocked(army);
            bool outNow = ArmyOut(army);
            bool editable = Editable(army);
            int cap = state.ArmySlotCap;
            int effCount = EffectiveCount();

            for (int i = 0; i < GameState.MaxArmies; i++)
            {
                var img = _armyTabs[i].GetComponent<Image>();
                if (img != null) img.color = i == army ? UIHelpers.Hex("#2E5E8C") : UIHelpers.Hex("#1A2436");
            }

            if (!unlocked) { _statusText.text = "LOCKED"; _statusText.color = UIHelpers.Hex("#8FA3BD"); }
            else if (outNow) { _statusText.text = "OUT — LOCKED"; _statusText.color = UIHelpers.Hex("#FFB27C"); }
            else { _statusText.text = "READY"; _statusText.color = UIHelpers.Hex("#7CE6A3"); }
            _capacityText.text = effCount + " / " + cap + " capacity";

            RefreshBanner(army, editable);

            if (!unlocked)
                _summaryText.text = "Army " + (army + 1) + " unlocks at Nexus " + GameState.ArmyNexusGates[army]
                    + " (you are Nexus " + state.NexusLevel + ").";
            else if (outNow)
                _summaryText.text = "Army " + (army + 1) + " is out — its roster is locked until it returns.";
            else if (HasStagedChanges())
                _summaryText.text = "Unconfirmed changes — CONFIRM ARMY applies them; switching tabs discards them.";
            else
                _summaryText.text = "Stage changes with + / − and the commander picker, then CONFIRM ARMY.";

            long strength = 0;
            foreach (var unit in EffectiveRoster(army)) strength += UnitPower(unit);
            _strengthText.text = "Army strength  <color=#7CE6A3>" + PowerService.FormatPower(strength) + "</color>";
            _capBarText.text = effCount + " / " + cap;
            if (_capBarFillRt != null)
                _capBarFillRt.anchorMax = new Vector2(cap > 0 ? Mathf.Clamp01((float)effCount / cap) : 0f, 1f);

            bool canConfirm = editable && HasStagedChanges();
            UIHelpers.SetButtonEnabled(_confirmButton, canConfirm);
            var confirmImg = _confirmButton.GetComponent<Image>();
            if (confirmImg != null) confirmImg.color = canConfirm ? UIHelpers.Hex("#111111") : UIHelpers.Hex("#232B38");

            string signature = StructureSignature();
            if (signature != _builtSignature)
            {
                _builtSignature = signature;
                RebuildCards();
            }
            UpdateGuideTarget();
        }

        // Picks the one control the tour chevron should point
        // at, from the screen's EFFECTIVE (staged) state, so
        // the arrow moves on the moment a stage lands — the
        // player never has to guess the order.
        private void UpdateGuideTarget()
        {
            _guideTarget = null;
            if (_tourGuidance && _controller != null && State != null)
            {
                if (_selectedArmy != 0)
                {
                    // The tour builds Army 1. On any other
                    // tab the banner's controls are the
                    // wrong army's — or dead entirely on a
                    // locked tab — so the cue sends the
                    // player back to the Army 1 tab instead
                    // of pointing at CHOOSE (Patrick
                    // 2026-12-24).
                    _guideTarget = _army1TabRect;
                }
                else if (_pickerRoot != null && _pickerRoot.activeSelf)
                {
                    _guideTarget = _starterAssignRect;
                }
                else if (TourRosterComplete() && !HasStagedChanges())
                {
                    // The army is built and confirmed — the
                    // only thing left on this screen is the
                    // way out (Patrick 2026-11-30: after the
                    // army is created, prompt the player to
                    // go back).
                    _guideTarget = _backRect;
                }
                else
                {
                    var effHero = EffectiveHero(_selectedArmy);
                    bool starterIn = effHero != null && State.StarterHeroId != 0
                        && (int)effHero.Id == State.StarterHeroId;
                    if (!starterIn)
                    {
                        _guideTarget = _cmdrButton != null
                            ? _cmdrButton.GetComponent<RectTransform>() : null;
                    }
                    else
                    {
                        int marines = 0;
                        var eff = EffectiveRoster(_selectedArmy);
                        if (eff != null)
                            foreach (var u in eff)
                                if (u != null && u.Id == UnitId.ScoutMarine) marines++;
                        if (marines < 8) _guideTarget = _scoutPlusRect;
                        else if (HasStagedChanges())
                            _guideTarget = _confirmButton != null
                                ? _confirmButton.GetComponent<RectTransform>() : null;
                    }
                }
            }
            if (_guideChevron != null)
                _guideChevron.gameObject.SetActive(_guideTarget != null);
        }

        // The tour's step-7 requirement read on the LIVE
        // roster: the starter officer and eight Scout Marines
        // actually assigned to Army 1 (post-CONFIRM).
        private bool TourRosterComplete()
        {
            if (State == null || State.StarterHeroId == 0) return false;
            var roster = State.GetRoster(0);
            if (roster == null) return false;
            int marines = 0;
            bool hero = false;
            foreach (var u in roster)
            {
                if (u == null) continue;
                if (u.Id == UnitId.ScoutMarine) marines++;
                if ((int)u.Id == State.StarterHeroId) hero = true;
            }
            return marines >= 8 && hero;
        }

        private void Update()
        {
            if (_guideChevron == null || !_guideChevron.gameObject.activeSelf || _guideTarget == null) return;
            var parent = _guideChevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            _guideChevron.transform.SetAsLastSibling();
            var lp = parent.InverseTransformPoint(_guideTarget.position);
            float halfH = _guideTarget.rect.height * 0.5f
                * (_guideTarget.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            // BACK sits in the panel's top strip, hard under
            // the tour's own top bar: an above-target chevron
            // there lands behind the bar and is never seen
            // (Patrick 2026-11-30 — no cue on BACK after the
            // army was set up). For BACK the cue hangs BELOW
            // the button and points up instead. The Army 1
            // tab lives in the same strip, so it gets the
            // same treatment (2026-12-24).
            bool flip = _guideTarget == _backRect || _guideTarget == _army1TabRect;
            if (flip != _guideFlipped)
            {
                _guideFlipped = flip;
                _guideChevron.text = flip ? "▲" : "▼";
            }
            float yOff = flip ? -(halfH + 26f + bob) : (halfH + 30f + bob);
            _guideChevron.rectTransform.anchoredPosition = new Vector2(lp.x, lp.y + yOff);
        }

        private void RefreshBanner(int army, bool editable)
        {
            var effHero = EffectiveHero(army);
            if (effHero != null)
            {
                var tex = Resources.Load<Texture2D>(HeroPortraitPath(effHero.Id));
                _cmdrPortrait.texture = tex;
                _cmdrPortrait.enabled = tex != null;
                string display = NameOf(effHero.Id);
                _cmdrPortraitInitial.text = tex == null && display.Length > 0 ? display.Substring(0, 1) : "";
                _cmdrName.text = display;
                _cmdrSub.text = "Level " + effHero.Level + " · " + ClassOf(effHero.Id);
                bool staged = _stagedHeroSerial != 0;
                _cmdrState.text = staged ? "Staged" : "Assigned";
                _cmdrState.color = staged ? UIHelpers.Hex("#FFD54A") : UIHelpers.Hex("#7CE6A3");
            }
            else
            {
                _cmdrPortrait.texture = null;
                _cmdrPortrait.enabled = false;
                _cmdrPortraitInitial.text = "";
                _cmdrName.text = "No commander assigned";
                _cmdrSub.text = "Choose a hero to lead this army.";
                _cmdrState.text = "";
            }
            _cmdrButtonLabel.text = effHero != null ? "CHANGE" : "CHOOSE";
            UIHelpers.SetButtonEnabled(_cmdrButton, editable);
        }

        // Everything that changes what the cards show: the
        // selected army, Nexus (gates), every roster's
        // membership, the owned pool (type + level), heroes, the
        // injured list, whether the selected army is out, and the
        // staged edits.
        private string StructureSignature()
        {
            var state = State;
            var sb = new StringBuilder();
            // The content width is in the signature: card widths
            // are pixels, and the rect is not laid out yet on the
            // very first Refresh — when it settles, the next tick
            // rebuilds the cards at the true width.
            sb.Append(Mathf.RoundToInt(_contentRt != null ? _contentRt.rect.width : 0f)).Append('|');
            sb.Append(_selectedArmy).Append('|').Append(state.NexusLevel).Append('|');
            for (int a = 0; a < GameState.MaxArmies; a++)
            {
                var roster = state.GetRoster(a);
                if (roster != null) foreach (var u in roster) if (u != null) sb.Append(u.Serial).Append(',');
                sb.Append(';');
            }
            sb.Append('|');
            if (state.Army != null) foreach (var u in state.Army) if (u != null) sb.Append((int)u.Id).Append(':').Append(u.Level).Append(',');
            sb.Append('|');
            if (state.Heroes != null) foreach (var u in state.Heroes) if (u != null) sb.Append(u.Serial).Append(':').Append(u.Level).Append(',');
            sb.Append('|');
            if (state.Injured != null) foreach (var u in state.Injured) if (u != null) sb.Append(u.Serial).Append(',');
            sb.Append('|').Append(ArmyOut(_selectedArmy) ? '1' : '0');
            sb.Append("|H").Append(_stagedHeroSerial);
            var keys = new List<UnitId>(_staged.Keys);
            keys.Sort((a, b) => ((int)a).CompareTo((int)b));
            foreach (var key in keys) sb.Append('|').Append((int)key).Append('=').Append(_staged[key]);
            return sb.ToString();
        }

        // ---- cards ----

        private void RebuildCards()
        {
            _scoutPlusRect = null;
            for (int i = _cardsContent.transform.childCount - 1; i >= 0; i--)
                Destroy(_cardsContent.transform.GetChild(i).gameObject);
            var state = State;
            int army = _selectedArmy;
            float contentW = _contentRt != null ? _contentRt.rect.width : 0f;
            if (contentW < 100f) contentW = 1600f;
            float cardW = (contentW - 30f) / 2f;

            if (!state.ArmyUnlocked(army))
            {
                AddTextRow("Army " + (army + 1) + " unlocks at Nexus " + GameState.ArmyNexusGates[army] + ".", contentW);
                if (_contentRt != null) _contentRt.sizeDelta = new Vector2(0f, 84f);
                return;
            }

            bool editable = Editable(army);
            int index = 0;
            if (_controller != null && _controller.UnitDefinitions != null)
            {
                // Two passes (Patrick, 2026-11-30): types with
                // units in THIS army first, pool-only types last,
                // so the top of the list is the army itself.
                // Grouping reads the live roster, not the staged
                // edits, so cards never jump while stepping.
                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var def in _controller.UnitDefinitions)
                    {
                        if (def == null || def.IsHero) continue;
                        var assigned = AssignedOfType(army, def.Id);
                        var free = FreeUnitsOfType(def.Id);
                        if (assigned.Count == 0 && free.Count == 0) continue;
                        bool inArmy = assigned.Count > 0;
                        if ((pass == 0) != inArmy) continue;
                        AddCard(def, army, assigned, free, editable, index, cardW);
                        index++;
                    }
                }
            }
            if (index == 0)
            {
                AddTextRow("No troops available. Recruit units at the barracks buildings, then assign them here.", contentW);
                if (_contentRt != null) _contentRt.sizeDelta = new Vector2(0f, 84f);
                return;
            }
            int rows = (index + 1) / 2;
            if (_contentRt != null) _contentRt.sizeDelta = new Vector2(0f, rows * 310f + 10f);
        }

        private void AddTextRow(string text, float contentW)
        {
            var row = UIHelpers.Panel(_cardsContent, "TextRow", UIHelpers.Hex("#1A2436"),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -74f), new Vector2(contentW - 10f, -10f));
            var label = UIHelpers.LabelInRect(row, "Text", text, 23, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.02f, 0.05f, 0.98f, 0.95f), TextAnchor.MiddleLeft);
            label.verticalOverflow = VerticalWrapMode.Overflow;
        }

        private void AddCard(UnitDefinition def, int army, List<OwnedUnit> assigned, List<OwnedUnit> free,
            bool editable, int index, float cardW)
        {
            const float cardH = 300f;
            const float artW = 300f;
            int col = index % 2;
            int rowIdx = index / 2;
            float x = 10f + col * (cardW + 10f);
            float y = 10f + rowIdx * (cardH + 10f);

            var card = UIHelpers.Panel(_cardsContent, "Card" + def.Id, UIHelpers.Hex("#0D2142"),
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -y - cardH), new Vector2(x + cardW, -y));
            // No pivot change here: Panel assigned the offsets
            // under the default pivot, and changing the pivot
            // afterwards shifts the rendered rect by half the
            // card height (the 2026-11-30 gap above the cards).

            int delta = StagedDelta(def.Id);
            // Effective membership for this type after staging:
            // removals come off the weakest first (the head of
            // AssignedOfType), additions are the strongest free.
            var effAssigned = new List<OwnedUnit>(assigned);
            var effFree = new List<OwnedUnit>(free);
            if (delta < 0)
            {
                int n = Math.Min(-delta, effAssigned.Count);
                for (int i = 0; i < n; i++) { effFree.Add(effAssigned[0]); effAssigned.RemoveAt(0); }
            }
            else if (delta > 0)
            {
                int n = Math.Min(delta, effFree.Count);
                for (int i = 0; i < n; i++) { effAssigned.Add(effFree[0]); effFree.RemoveAt(0); }
            }

            // Art strip (left). Portrait art (1024x1536) is
            // centre-band cropped by uvRect to the strip's aspect.
            var art = UIHelpers.Panel(card, "Art", ClassColor(def.Class),
                new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(artW, 0f));
            var tex = Resources.Load<Texture2D>("Textures/Units/" + def.Id);
            if (tex != null)
            {
                var artGo = new GameObject("ArtImage", typeof(RectTransform));
                artGo.transform.SetParent(art.transform, false);
                var artRt = artGo.GetComponent<RectTransform>();
                artRt.anchorMin = Vector2.zero;
                artRt.anchorMax = Vector2.one;
                artRt.offsetMin = Vector2.zero;
                artRt.offsetMax = Vector2.zero;
                var raw = artGo.AddComponent<RawImage>();
                raw.texture = tex;
                float texAspect = tex.width / (float)tex.height;
                float visH = Mathf.Clamp01(texAspect / (artW / cardH));
                raw.uvRect = new Rect(0f, (1f - visH) * 0.60f, 1f, visH);
            }
            else
            {
                var glyph = UIHelpers.LabelInRect(art, "Glyph", "T" + def.Tier, 64, Color.white,
                    new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
                glyph.fontStyle = FontStyle.Bold;
            }
            var tierBadge = UIHelpers.Panel(art, "TierBadge", new Color(0.02f, 0.05f, 0.10f, 0.78f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -38f), new Vector2(64f, -8f));
            var tierLabel = UIHelpers.LabelInRect(tierBadge, "Tier", "T" + def.Tier, 22, UIHelpers.Hex("#FFD54A"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            tierLabel.fontStyle = FontStyle.Bold;
            var classChip = UIHelpers.Panel(art, "ClassChip", new Color(0.02f, 0.05f, 0.10f, 0.78f),
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-118f, 8f), new Vector2(-8f, 38f));
            UIHelpers.LabelInRect(classChip, "Class", def.Class.ToString(), 18, UIHelpers.Hex("#AEBCCF"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);

            float rx = (artW + 14f) / cardW;
            var name = UIHelpers.LabelInRect(card, "Name", def.DisplayName, 29, Color.white,
                new Rect(rx, 0.79f, 0.985f, 0.97f), TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold;
            name.verticalOverflow = VerticalWrapMode.Overflow;
            UIHelpers.LabelInRect(card, "TierClass", "TIER " + def.Tier + " · " + def.Class.ToString().ToUpperInvariant(),
                20, UIHelpers.Hex("#90CAF9"), new Rect(rx, 0.645f, 0.985f, 0.79f), TextAnchor.MiddleLeft);

            var count = UIHelpers.LabelInRect(card, "Count", effAssigned.Count.ToString(), 46, Color.white,
                new Rect(rx, 0.36f, rx + 0.20f, 0.64f), TextAnchor.MiddleLeft);
            count.fontStyle = FontStyle.Bold;
            count.verticalOverflow = VerticalWrapMode.Overflow;
            if (delta != 0)
            {
                var chip = UIHelpers.LabelInRect(card, "Delta", (delta > 0 ? "+" : "−") + Math.Abs(delta), 30,
                    UIHelpers.Hex("#FFD54A"), new Rect(rx + 0.20f, 0.36f, rx + 0.36f, 0.64f), TextAnchor.MiddleLeft);
                chip.fontStyle = FontStyle.Bold;
                chip.verticalOverflow = VerticalWrapMode.Overflow;
            }
            UIHelpers.LabelInRect(card, "Available", "Available: " + effFree.Count, 21, UIHelpers.Hex("#8FA3BD"),
                new Rect(rx, 0.225f, 0.775f, 0.36f), TextAnchor.MiddleLeft);

            // Level mix of the effective in-army set (highest
            // first); when nothing is assigned, the pool's mix.
            string levelLine = LevelMixLine(effAssigned.Count > 0 ? effAssigned : effFree, effAssigned.Count == 0);
            int injured = 0;
            if (State.Injured != null)
                foreach (var unit in effAssigned) if (State.Injured.Contains(unit)) injured++;
            if (injured > 0)
                levelLine += (levelLine.Length > 0 ? " · " : "") + "<color=#FFB27C>" + injured + " injured</color>";
            var levelLabel = UIHelpers.LabelInRect(card, "Levels", levelLine, 20, UIHelpers.Hex("#7FD8F7"),
                new Rect(rx, 0.06f, 0.775f, 0.215f), TextAnchor.MiddleLeft);
            levelLabel.verticalOverflow = VerticalWrapMode.Overflow;

            var minus = UIHelpers.Button(card, "Minus", "−", 30, UIHelpers.Hex("#1A2436"), Color.white);
            var mrt = minus.GetComponent<RectTransform>();
            mrt.anchorMin = new Vector2(0.80f, 0.05f);
            mrt.anchorMax = new Vector2(0.885f, 0.295f);
            mrt.offsetMin = Vector2.zero;
            mrt.offsetMax = Vector2.zero;
            bool canMinus = editable && effAssigned.Count > 0;
            UIHelpers.SetButtonEnabled(minus, canMinus);
            if (canMinus) minus.onClick.AddListener(() => StageDelta(def, -1));

            var plus = UIHelpers.Button(card, "Plus", "+", 30, UIHelpers.Hex("#111111"), Color.white);
            var prt = plus.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.895f, 0.05f);
            prt.anchorMax = new Vector2(0.98f, 0.295f);
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;
            if (def.Id == UnitId.ScoutMarine) _scoutPlusRect = prt;
            bool canPlus = editable && effFree.Count > 0 && EffectiveCount() < State.ArmySlotCap;
            UIHelpers.SetButtonEnabled(plus, canPlus);
            if (canPlus) plus.onClick.AddListener(() => StageDelta(def, 1));
        }

        private string LevelMixLine(List<OwnedUnit> units, bool pool)
        {
            if (units == null || units.Count == 0) return "";
            var byLevel = new Dictionary<int, int>();
            foreach (var unit in units)
            {
                if (unit == null) continue;
                byLevel.TryGetValue(unit.Level, out var n);
                byLevel[unit.Level] = n + 1;
            }
            var levels = new List<int>(byLevel.Keys);
            levels.Sort((a, b) => b.CompareTo(a));
            var sb = new StringBuilder();
            if (pool) sb.Append("In pool: ");
            for (int i = 0; i < levels.Count; i++)
            {
                if (i > 0) sb.Append(" · ");
                sb.Append("Lv ").Append(levels[i]).Append(" ×").Append(byLevel[levels[i]]);
            }
            return sb.ToString();
        }

        // ---- commander picker ----

        private void OpenPicker()
        {
            if (!Editable(_selectedArmy)) return;
            RebuildPickerRows();
            _pickerRoot.SetActive(true);
            _pickerRoot.transform.SetAsLastSibling();
            UpdateGuideTarget();
        }

        private void ClosePicker()
        {
            if (_pickerRoot != null) _pickerRoot.SetActive(false);
            UpdateGuideTarget();
        }

        private void RebuildPickerRows()
        {
            _starterAssignRect = null;
            for (int i = _pickerRows.transform.childCount - 1; i >= 0; i--)
                Destroy(_pickerRows.transform.GetChild(i).gameObject);
            var state = State;
            int army = _selectedArmy;
            float cursorY = 6f;

            if (state.Heroes == null || state.Heroes.Count == 0)
            {
                var row = UIHelpers.Panel(_pickerRows, "EmptyRow", UIHelpers.Hex("#0D2142"),
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -70f), new Vector2(0f, -6f));
                var label = UIHelpers.LabelInRect(row, "Text", "No heroes recruited yet — recruit one in the Heroes tab first.",
                    24, UIHelpers.Hex("#C0C8D0"), new Rect(0.02f, 0.05f, 0.98f, 0.95f), TextAnchor.MiddleLeft);
                label.verticalOverflow = VerticalWrapMode.Overflow;
                return;
            }

            var effHero = EffectiveHero(army);
            foreach (var hero in state.Heroes)
            {
                if (hero == null) continue;
                var row = UIHelpers.Panel(_pickerRows, "HeroRow" + hero.Serial, UIHelpers.Hex("#0D2142"),
                    new Vector2(0f, 1f), new Vector2(1f, 1f),
                    new Vector2(0f, -cursorY - 96f), new Vector2(0f, -cursorY));
                cursorY += 106f;

                var holder = UIHelpers.Panel(row, "Portrait", UIHelpers.Hex("#12263F"),
                    new Vector2(0.01f, 0.08f), new Vector2(0.085f, 0.92f), Vector2.zero, Vector2.zero);
                var tex = Resources.Load<Texture2D>(HeroPortraitPath(hero.Id));
                if (tex != null)
                {
                    var imgGo = new GameObject("PortraitImage", typeof(RectTransform));
                    imgGo.transform.SetParent(holder.transform, false);
                    var imgRt = imgGo.GetComponent<RectTransform>();
                    imgRt.anchorMin = Vector2.zero;
                    imgRt.anchorMax = Vector2.one;
                    imgRt.offsetMin = Vector2.zero;
                    imgRt.offsetMax = Vector2.zero;
                    imgGo.AddComponent<RawImage>().texture = tex;
                }
                else
                {
                    string display = NameOf(hero.Id);
                    UIHelpers.LabelInRect(holder, "Initial", display.Length > 0 ? display.Substring(0, 1) : "?",
                        36, Color.white, new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
                }

                var nameLabel = UIHelpers.LabelInRect(row, "Name",
                    NameOf(hero.Id) + " — Lv " + hero.Level + " · " + ClassOf(hero.Id),
                    26, Color.white, new Rect(0.10f, 0.08f, 0.66f, 0.92f), TextAnchor.MiddleLeft);
                nameLabel.verticalOverflow = VerticalWrapMode.Overflow;

                int home = ArmyOfUnit(hero);
                if (effHero == hero)
                {
                    var btn = UIHelpers.Button(row, "Remove", "REMOVE", 24, UIHelpers.Hex("#1A2436"), Color.white);
                    var brt = btn.GetComponent<RectTransform>();
                    brt.anchorMin = new Vector2(0.68f, 0.18f);
                    brt.anchorMax = new Vector2(0.97f, 0.82f);
                    brt.offsetMin = Vector2.zero;
                    brt.offsetMax = Vector2.zero;
                    int serial = hero.Serial;
                    btn.onClick.AddListener(() =>
                    {
                        // Removing a staged-in pick just cancels
                        // the staging; removing the live
                        // commander stages the removal.
                        _stagedHeroSerial = _stagedHeroSerial == serial ? 0 : -1;
                        ClosePicker();
                        Refresh();
                    });
                }
                else if (home >= 0)
                {
                    var tag = UIHelpers.LabelInRect(row, "Tag", "Army " + (home + 1), 24, UIHelpers.Hex("#90CAF9"),
                        new Rect(0.68f, 0.08f, 0.97f, 0.92f), TextAnchor.MiddleCenter);
                    tag.verticalOverflow = VerticalWrapMode.Overflow;
                }
                else
                {
                    bool full = RosterHero(army) == null && EffectiveCount() >= state.ArmySlotCap;
                    var btn = UIHelpers.Button(row, "Assign", full ? "Full" : "ASSIGN", 24,
                        UIHelpers.Hex("#1A2436"), Color.white);
                    var brt = btn.GetComponent<RectTransform>();
                    brt.anchorMin = new Vector2(0.68f, 0.18f);
                    brt.anchorMax = new Vector2(0.97f, 0.82f);
                    brt.offsetMin = Vector2.zero;
                    brt.offsetMax = Vector2.zero;
                    if (state.StarterHeroId != 0 && (int)hero.Id == state.StarterHeroId) _starterAssignRect = brt;
                    UIHelpers.SetButtonEnabled(btn, !full);
                    if (!full)
                    {
                        int serial = hero.Serial;
                        btn.onClick.AddListener(() =>
                        {
                            _stagedHeroSerial = serial;
                            ClosePicker();
                            Refresh();
                        });
                    }
                }
            }
        }

        // ---- shared helpers ----

        private string ClassOf(UnitId id)
        {
            return _defs.TryGetValue(id, out var def) && def != null ? def.Class.ToString() : "";
        }

        private static string HeroPortraitPath(UnitId id)
        {
            switch (id)
            {
                case UnitId.HeroReyes: return "Textures/HeroIcon_Reyes";
                case UnitId.HeroVega: return "Textures/HeroIcon_Vega";
                case UnitId.HeroOkafor: return "Textures/HeroIcon_Okafor";
                case UnitId.HeroWard: return "Textures/HeroIcon_Ward";
                default: return null;
            }
        }

        private static Color ClassColor(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.Infantry: return UIHelpers.Hex("#14532D");
                case UnitClass.Ranged: return UIHelpers.Hex("#155E75");
                case UnitClass.Mechanized: return UIHelpers.Hex("#7C2D12");
                case UnitClass.Support: return UIHelpers.Hex("#4A2D6B");
                default: return UIHelpers.Hex("#1A2436");
            }
        }
    }
}
