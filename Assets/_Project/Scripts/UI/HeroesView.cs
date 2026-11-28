using System.Collections.Generic;
using LunarDominion.Boss;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Heroes screen (2026-11-10 redesign). Heroes ONLY —
    /// no regular army units (those are recruited from their barracks
    /// building panel now). Display only: it asks RecruitmentService
    /// for status/cost/reason and shows the answer. A single scrollable
    /// list, so it scales as more heroes become available over time
    /// (Patrick 2026-11-10) — no class tabs, since heroes span classes
    /// and the roster will grow. Each hero is unique (one of each);
    /// the cap is RecruitmentService.MaxHeroes (4 since the Medic,
    /// 2026-11-15 — raise it when new heroes are added). Heroes fight the War Robot
    /// in the lair and level up from boss-fight XP.</summary>
    public class HeroesView : MonoBehaviour
    {
        private class Row
        {
            public GameObject Root;
            public UnitDefinition Def;
            public Image Bg;
            public Text StatsText;
            public Text CostText;
            public Button RecruitButton;
            public GameObject XpBar;
            public RectTransform XpFill;
            public Image XpFillImg;
            public Text XpLabel;
        }

        private GameObject _root;
        private GameObject _rowsContent;
        private Text _summaryText;
        private Text _footerText;
        private UnitDefinition _selectedDef;
        private Text _detailTitle;
        private Text _detailStats;
        private Text _detailSkills;
        private Button _gearButton;
        private GearPanelView _gearPanel;
        private List<Row> _rows = new List<Row>();
        private GameController _controller;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            var safe = SafeArea.Get(canvas);
            // Same panel geometry as the old ArmyView (full-width panel
            // above the bottom nav), so the layout the player knows
            // stays put — only the content changes.
            _root = UIHelpers.Panel(canvas.gameObject, "HeroesPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 200 + safe.Bottom), new Vector2(-20, 920 - safe.Top));
            UIHelpers.LabelInRect(_root, "Title", "HEROES", 36, Color.white,
                new Rect(0.04f, 0.90f, 0.96f, 0.98f), TextAnchor.MiddleCenter);
            _summaryText = UIHelpers.LabelInRect(_root, "Summary", "", 26, Color.white,
                new Rect(0.04f, 0.83f, 0.96f, 0.90f), TextAnchor.MiddleCenter);

            _footerText = UIHelpers.LabelInRect(_root, "Footer",
                $"Heroes fight {LunarDominion.Expeditions.EncounterCatalog.BossName} in the lair. One of each — each hero can only be recruited once. Heroes level up from boss-fight XP.",
                22, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.04f, 0.01f, 0.96f, 0.06f), TextAnchor.MiddleCenter);

            // Hero detail panel (Patrick 2026-11-11): tapping a
            // hero row selects it and the hero's full information
            // — level-scaled HP/ATK/DEF/SPD, XP, and skills — is
            // displayed here. This is where the information from
            // the removed fight-HUD chips lives now.
            var detail = UIHelpers.Panel(_root, "HeroDetail", UIHelpers.Hex("#101826"),
                new Vector2(0.04f, 0.075f), new Vector2(0.96f, 0.295f), Vector2.zero, Vector2.zero);
            _detailTitle = UIHelpers.LabelInRect(detail, "DetailName", "Tap a hero to see their details", 26, Color.white,
                new Rect(0.03f, 0.64f, 0.70f, 0.97f));
            _detailStats = UIHelpers.LabelInRect(detail, "DetailStats", "", 24, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.03f, 0.34f, 0.97f, 0.64f));
            // The stats line can carry a second "Gear:" line
            // (2026-11-28) — opt out of Legacy Text culling so
            // a two-line value can never vanish whole (the
            // 2026-11-12 row lesson).
            _detailStats.verticalOverflow = VerticalWrapMode.Overflow;
            _detailSkills = UIHelpers.LabelInRect(detail, "DetailSkills", "", 22, UIHelpers.Hex("#90CAF9"),
                new Rect(0.03f, 0.04f, 0.97f, 0.34f));

            // Gear (2026-11-28): opens the gear overlay for the
            // selected hero. Shown only for recruited heroes
            // (Refresh drives it); the label carries the
            // equipped count.
            _gearButton = UIHelpers.Button(detail, "GearButton", "GEAR", 22,
                UIHelpers.Hex("#1D3A5F"), UIHelpers.Hex("#BFE0FF"));
            var gearRt = _gearButton.GetComponent<RectTransform>();
            gearRt.anchorMin = new Vector2(0.72f, 0.68f);
            gearRt.anchorMax = new Vector2(0.97f, 0.93f);
            gearRt.offsetMin = Vector2.zero;
            gearRt.offsetMax = Vector2.zero;
            _gearButton.onClick.AddListener(() =>
            {
                if (_selectedDef != null && _gearPanel != null) _gearPanel.Open(_selectedDef);
            });
            _gearButton.gameObject.SetActive(false);

            BuildRowsScroll();
            BuildRows();

            // The gear overlay parents to the canvas (above
            // this panel) and is closed by Hide().
            _gearPanel = new GearPanelView();
            _gearPanel.Build(canvas.gameObject, _controller, Refresh);
            _root.SetActive(false);
        }

        // Single vertical ScrollRect (same pattern as the old ArmyView's
        // rows), so the list fits and scrolls as the hero roster grows.
        private void BuildRowsScroll()
        {
            var scrollGo = new GameObject("RowsScroll");
            scrollGo.transform.SetParent(_root.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.02f, 0.31f);
            scrollRt.anchorMax = new Vector2(0.98f, 0.80f);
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

            _rowsContent = new GameObject("Content");
            _rowsContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _rowsContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var layout = _rowsContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.padding = new RectOffset(10, 10, 10, 10);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _rowsContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            scroll.content = contentRt;
        }

        public void Show()
        {
            _root.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            if (_gearPanel != null && _gearPanel.IsOpen) _gearPanel.Close();
            _root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (visible) Show(); else Hide();
        }

        public void Refresh()
        {
            if (_root == null || !_root.activeSelf) return;
            int recruited = _controller.Recruitment != null ? _controller.Recruitment.CountHeroes() : 0;
            _summaryText.text = $"Heroes: {recruited} / {RecruitmentService.MaxHeroes} recruited";

            foreach (var row in _rows)
            {
                int owned = _controller.Recruitment.CountOwned(row.Def.Id);
                string levelText = "";
                int heroLevel = 1;
                if (owned > 0)
                {
                    var ownedUnit = _controller.State.Heroes != null
                        ? _controller.State.Heroes.Find(u => u.Id == row.Def.Id)
                        : null;
                    if (ownedUnit != null)
                    {
                        levelText = $"  •  Lv {ownedUnit.Level}";
                        heroLevel = ownedUnit.Level;
                    }
                }
                if (row.Bg != null)
                    row.Bg.color = row.Def == _selectedDef ? UIHelpers.Hex("#24466B") : UIHelpers.Hex("#1A2436");
                // Real level-scaled stats including SPD — the
                // numbers the fight HUD chips used to show
                // (Patrick 2026-11-11: the chips were removed
                // from the fight and this info lives here now).
                // Unrecruited heroes preview at level 1.
                DisplayStats(row.Def, heroLevel, owned > 0, out int rowHp, out int rowAtk, out int rowDef, out int rowSpd, out _);
                row.StatsText.text = $"HP {rowHp}  ATK {rowAtk}  DEF {rowDef}  SPD {rowSpd}{levelText}";
                var status = _controller.Recruitment.CheckRecruit(row.Def, out var cost, out var reason);
                string costText = CostText(cost);
                row.CostText.text = status == RecruitStatus.CanRecruit
                    ? $"Cost: {costText}"
                    : $"{reason}  Cost: {costText}";
                UIHelpers.SetButtonEnabled(row.RecruitButton, status == RecruitStatus.CanRecruit);

                // XP bar state: hidden for unrecruited heroes;
                // otherwise the fraction of XP toward the next
                // level, full and gold at the level cap.
                if (row.XpBar != null)
                {
                    var unit = _controller.State.Heroes != null
                        ? _controller.State.Heroes.Find(u => u.Id == row.Def.Id)
                        : null;
                    if (unit == null)
                    {
                        row.XpBar.SetActive(false);
                    }
                    else
                    {
                        row.XpBar.SetActive(true);
                        bool maxed = unit.Level >= 20;
                        int need = UnitStats.XpToNextLevel(unit.Level);
                        float frac = maxed ? 1f : Mathf.Clamp01(unit.XP / (float)need);
                        row.XpFill.anchorMax = new Vector2(Mathf.Max(frac, 0.003f), 1f);
                        if (row.XpFillImg != null)
                            row.XpFillImg.color = maxed ? UIHelpers.Hex("#C49000") : UIHelpers.Hex("#1E88E5");
                        if (row.XpLabel != null)
                            row.XpLabel.text = maxed ? "MAX LEVEL" : $"XP {unit.XP} / {need}";
                    }
                }
            }

            // Selected hero's detail panel.
            if (_detailTitle != null)
            {
                if (_selectedDef == null)
                {
                    _detailTitle.text = "Tap a hero to see their details";
                    if (_detailStats != null) _detailStats.text = "";
                    if (_detailSkills != null) _detailSkills.text = "";
                }
                else
                {
                    var def = _selectedDef;
                    var ownedUnit = _controller.State.Heroes != null
                        ? _controller.State.Heroes.Find(u => u.Id == def.Id)
                        : null;
                    int lvl = ownedUnit != null ? ownedUnit.Level : 1;
                    _detailTitle.text = ownedUnit != null
                        ? $"{def.DisplayName} — {def.Class} ★ HERO  •  Lv {lvl}"
                        : $"{def.DisplayName} — {def.Class} ★ HERO  •  Not recruited";
                    DisplayStats(def, lvl, ownedUnit != null, out int dHp, out int dAtk, out int dDef, out int dSpd, out var dBonuses);
                    string statsLine = $"HP {dHp}  ATK {dAtk}  DEF {dDef}  SPD {dSpd}";
                    if (ownedUnit != null)
                        statsLine += lvl >= 20 ? "  •  MAX LEVEL" : $"  •  XP {ownedUnit.XP} / {UnitStats.XpToNextLevel(lvl)}";
                    else
                        statsLine += "  •  Lv 1 stats";
                    if (ownedUnit != null && !dBonuses.IsEmpty)
                        statsLine += $"\nGear: {GearSummary(dBonuses)}";
                    if (_detailStats != null) _detailStats.text = statsLine;
                    if (_gearButton != null)
                    {
                        _gearButton.gameObject.SetActive(ownedUnit != null);
                        if (ownedUnit != null && _controller.Gear != null)
                        {
                            int equipped = 0;
                            foreach (var p in _controller.State.GearInventory)
                                if (p != null && p.EquippedHero == (int)def.Id) equipped++;
                            var gearLabel = _gearButton.GetComponentInChildren<Text>();
                            if (gearLabel != null) gearLabel.text = $"GEAR ({equipped}/6)";
                        }
                    }
                    if (_detailSkills != null)
                    {
                        var names = new List<string>();
                        var skills = SkillCatalog.ForHero(def.Id);
                        if (skills != null)
                        {
                            foreach (var s in skills) names.Add(s.Name);
                        }
                        _detailSkills.text = names.Count > 0 ? "Skills: " + string.Join("  •  ", names) : "";
                    }
                }
            }
        }

        private void SelectHero(UnitDefinition def)
        {
            _selectedDef = def;
            Refresh();
        }

        // The stats the menus show (2026-11-28): level-scaled,
        // plus the hero's gear when recruited — the same
        // ApplyBonuses formula the fights use, so what the
        // player reads here is what fights with. (Research
        // multipliers are NOT shown here — a pre-existing gap:
        // the lair applies them on top.)
        private void DisplayStats(UnitDefinition def, int level, bool owned,
            out int hp, out int atk, out int def, out int spd, out GearBonuses bonuses)
        {
            hp = Mathf.RoundToInt(UnitStats.ScaledHealth(def, level));
            atk = Mathf.RoundToInt(UnitStats.ScaledAttack(def, level));
            def = Mathf.RoundToInt(UnitStats.ScaledDefense(def, level));
            spd = UnitStats.ScaledSpeed(def, level);
            bonuses = GearBonuses.None;
            if (owned && _controller.Gear != null)
            {
                bonuses = _controller.Gear.TotalBonuses((int)def.Id);
                GearService.ApplyBonuses(bonuses, ref hp, ref atk, ref def);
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

        private void BuildRows()
        {
            foreach (var row in _rows)
            {
                if (row.Root != null) Destroy(row.Root);
            }
            _rows.Clear();
            if (_root == null || _rowsContent == null) return;

            // Heroes only (IsHero), sorted by class then name. The list
            // grows as new heroes are added — no class tabs, it scrolls.
            var heroes = new List<UnitDefinition>();
            foreach (var def in _controller.UnitDefinitions)
            {
                if (def != null && def.IsHero) heroes.Add(def);
            }
            heroes.Sort((a, b) =>
            {
                int c = a.Class.CompareTo(b.Class);
                return c != 0 ? c : string.Compare(a.DisplayName, b.DisplayName, System.StringComparison.Ordinal);
            });

            for (int i = 0; i < heroes.Count; i++)
            {
                var def = heroes[i];
                var rowGo = new GameObject(def.DisplayName + "Row");
                rowGo.transform.SetParent(_rowsContent.transform, false);
                var rowImg = rowGo.AddComponent<Image>();
                rowImg.color = UIHelpers.Hex("#1A2436");
                var layout = rowGo.AddComponent<LayoutElement>();
                layout.preferredHeight = 140;
                var rowRt = rowGo.GetComponent<RectTransform>();
                rowRt.anchorMin = Vector2.zero;
                rowRt.anchorMax = Vector2.one;
                // Hero portrait (rendered by the hero's Blender
                // build script) when installed; without one the
                // text spans from the left edge as before.
                float textLeft = 0.03f;
                var iconTex = HeroIconTexture(def.Id);
                if (iconTex != null)
                {
                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(rowGo.transform, false);
                    var raw = iconGo.AddComponent<RawImage>();
                    raw.texture = iconTex;
                    raw.raycastTarget = false;
                    var irt = iconGo.GetComponent<RectTransform>();
                    irt.anchorMin = new Vector2(0.015f, 0.08f);
                    irt.anchorMax = new Vector2(0.135f, 0.92f);
                    irt.offsetMin = Vector2.zero;
                    irt.offsetMax = Vector2.zero;
                    textLeft = 0.15f;
                }
                var nameLabel = UIHelpers.LabelInRect(rowGo, "Name", $"{def.DisplayName}  ★ HERO  •  {def.Class}", 28, Color.white,
                    new Rect(textLeft, 0.70f, 0.72f, 0.99f));
                nameLabel.verticalOverflow = VerticalWrapMode.Overflow;
                // NOTE (2026-11-12): UIHelpers.Label sets
                // verticalOverflow = Truncate, and a Legacy Text
                // whose single line is taller than its rect is
                // culled whole — that is why the stats/cost lines
                // vanished when the row bands were tightened for
                // the XP bar. These row texts opt into Overflow
                // so they can never be culled by band height.
                var stats = UIHelpers.LabelInRect(rowGo, "Stats", "", 24, UIHelpers.Hex("#C0C8D0"),
                    new Rect(textLeft, 0.30f, 0.72f, 0.525f));
                stats.verticalOverflow = VerticalWrapMode.Overflow;
                var cost = UIHelpers.LabelInRect(rowGo, "Cost", "", 24, UIHelpers.Hex("#FFD166"),
                    new Rect(textLeft, 0.05f, 0.72f, 0.275f));
                cost.verticalOverflow = VerticalWrapMode.Overflow;
                // XP-to-next-level bar (Patrick 2026-11-12): a
                // thin horizontal bar under the name line, with
                // the stats and cost lines below it, so each
                // hero's progress to the next level is visible at
                // a glance. The fill is driven by anchor (a
                // sprite-less Filled image does not clip in this
                // Unity version — same lesson as the boss bar).
                // Hidden until the hero is recruited.
                var barGo = new GameObject("XpBar");
                barGo.transform.SetParent(rowGo.transform, false);
                var barBg = barGo.AddComponent<Image>();
                barBg.color = UIHelpers.Hex("#0A0F16");
                barBg.raycastTarget = false;
                var barRt = barGo.GetComponent<RectTransform>();
                barRt.anchorMin = new Vector2(textLeft, 0.55f);
                barRt.anchorMax = new Vector2(0.72f, 0.675f);
                barRt.offsetMin = Vector2.zero;
                barRt.offsetMax = Vector2.zero;
                var fillGo = new GameObject("XpFill");
                fillGo.transform.SetParent(barGo.transform, false);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.color = UIHelpers.Hex("#1E88E5");
                fillImg.raycastTarget = false;
                var fillRt = fillGo.GetComponent<RectTransform>();
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = new Vector2(0f, 1f);
                fillRt.offsetMin = Vector2.zero;
                fillRt.offsetMax = Vector2.zero;
                var barLabel = UIHelpers.LabelInRect(barGo, "XpText", "", 16, Color.white,
                    new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
                barLabel.raycastTarget = false;
                barLabel.verticalOverflow = VerticalWrapMode.Overflow;
                var btn = UIHelpers.Button(rowGo, "RecruitBtn", "Recruit", 26,
                    UIHelpers.Hex("#2E7D32"), Color.white);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.74f, 0.15f);
                rt.anchorMax = new Vector2(0.97f, 0.85f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                var heroDef = def;
                btn.onClick.AddListener(() => OnRecruitClicked(heroDef));
                // Tapping the row (anywhere but the Recruit
                // button) selects the hero for the detail panel.
                var rowBtn = rowGo.AddComponent<Button>();
                rowBtn.targetGraphic = rowImg;
                rowBtn.onClick.AddListener(() => SelectHero(heroDef));
                _rows.Add(new Row { Root = rowGo, Def = def, Bg = rowImg, StatsText = stats, CostText = cost, RecruitButton = btn, XpBar = barGo, XpFill = fillRt, XpFillImg = fillImg, XpLabel = barLabel });
            }
            if (_selectedDef == null && heroes.Count > 0) _selectedDef = heroes[0];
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
