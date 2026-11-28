using System;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Hero gear overlay (2026-11-28, gear design §7):
    /// opened from a recruited hero's detail panel in the Heroes
    /// menu. Left: the hero's six equipped slots. Middle: the
    /// account inventory (slot filter, scrap-all by star).
    /// Right: the selected piece's card with the stat-delta
    /// preview and the Equip / Level Up / Scrap / Lock actions.
    /// Every mutation saves immediately and notifies, so the
    /// Heroes menu behind shows the new numbers on close.
    /// Presentation only — all rules live in GearService.</summary>
    public class GearPanelView
    {
        private GameController _controller;
        private Action _onChanged;

        private GameObject _root;
        private Text _title;
        private Text _salvage;
        private GameObject _slotsRoot;
        private GameObject _filterRoot;
        private GameObject _listContent;
        private Text _listHeader;
        private Button _scrapAll1;
        private Button _scrapAll2;
        private Text _detailTitle;
        private Text _detailBody;
        private Button _equipBtn;
        private Button _levelBtn;
        private Button _scrapBtn;
        private Button _lockBtn;

        private UnitDefinition _hero;
        private int _selectedPieceId;
        private int _slotFilter = -1;   // -1 = all slots
        private int _scrapArmStar;      // 0 = disarmed; else the armed scrap-all star cap

        private static readonly string[] ShortSlotNames = { "Wpn", "Helm", "Shld", "Gaunt", "Plate", "Shoes" };

        public bool IsOpen => _root != null && _root.activeSelf;

        private static Color StarColor(int star)
        {
            switch (Math.Max(1, Math.Min(4, star)))
            {
                case 2: return UIHelpers.Hex("#4CAF6D");
                case 3: return UIHelpers.Hex("#4A90D9");
                case 4: return UIHelpers.Hex("#9B59D0");
                default: return UIHelpers.Hex("#8A93A3");
            }
        }

        public void Build(GameObject parent, GameController controller, Action onChanged)
        {
            _controller = controller;
            _onChanged = onChanged;

            _root = UIHelpers.Panel(parent, "GearPanel", new Color(0.015f, 0.02f, 0.035f, 0.97f),
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero);

            _title = UIHelpers.LabelInRect(_root, "GearTitle", "GEAR", 30, UIHelpers.Hex("#E8EDF2"),
                new Rect(0.03f, 0.92f, 0.62f, 0.99f));
            _salvage = UIHelpers.LabelInRect(_root, "GearSalvage", "", 26, UIHelpers.Hex("#FFD54A"),
                new Rect(0.55f, 0.92f, 0.85f, 0.99f), TextAnchor.MiddleRight);
            var closeBtn = UIHelpers.Button(_root, "GearClose", "CLOSE", 24,
                UIHelpers.Hex("#3A2226"), UIHelpers.Hex("#FF9A9A"));
            Place(closeBtn, 0.87f, 0.915f, 0.97f, 0.985f);
            closeBtn.onClick.AddListener(Close);

            UIHelpers.LabelInRect(_root, "SlotsHeader", "EQUIPPED", 22, UIHelpers.Hex("#9AA4B0"),
                new Rect(0.03f, 0.86f, 0.32f, 0.915f));
            _slotsRoot = new GameObject("GearSlots", typeof(RectTransform));
            _slotsRoot.transform.SetParent(_root.transform, false);
            var slotsRt = _slotsRoot.GetComponent<RectTransform>();
            slotsRt.anchorMin = new Vector2(0.03f, 0.06f);
            slotsRt.anchorMax = new Vector2(0.32f, 0.86f);
            slotsRt.offsetMin = Vector2.zero;
            slotsRt.offsetMax = Vector2.zero;

            _listHeader = UIHelpers.LabelInRect(_root, "InvHeader", "INVENTORY", 22, UIHelpers.Hex("#9AA4B0"),
                new Rect(0.345f, 0.86f, 0.66f, 0.915f));
            _filterRoot = new GameObject("GearFilters", typeof(RectTransform));
            _filterRoot.transform.SetParent(_root.transform, false);
            var filterRt = _filterRoot.GetComponent<RectTransform>();
            filterRt.anchorMin = new Vector2(0.345f, 0.795f);
            filterRt.anchorMax = new Vector2(0.66f, 0.86f);
            filterRt.offsetMin = Vector2.zero;
            filterRt.offsetMax = Vector2.zero;

            var listPanel = UIHelpers.Panel(_root, "GearListPanel", UIHelpers.Hex("#0D1015"),
                new Vector2(0.345f, 0.14f), new Vector2(0.66f, 0.79f), Vector2.zero, Vector2.zero);
            listPanel.AddComponent<RectMask2D>();
            var scroll = listPanel.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _listContent = new GameObject("GearListContent", typeof(RectTransform));
            _listContent.transform.SetParent(listPanel.transform, false);
            var contentRt = _listContent.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            var layout = _listContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(6, 6, 6, 6);
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _listContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = listPanel.GetComponent<RectTransform>();
            scroll.content = contentRt;

            _scrapAll1 = UIHelpers.Button(_root, "ScrapAll1", "SCRAP ALL 1★", 20,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapAll1, 0.345f, 0.06f, 0.497f, 0.125f);
            _scrapAll1.onClick.AddListener(() => OnScrapAll(1));
            _scrapAll2 = UIHelpers.Button(_root, "ScrapAll2", "SCRAP ALL ≤2★", 20,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapAll2, 0.508f, 0.06f, 0.66f, 0.125f);
            _scrapAll2.onClick.AddListener(() => OnScrapAll(2));

            var detail = UIHelpers.Panel(_root, "GearDetail", UIHelpers.Hex("#10141B"),
                new Vector2(0.675f, 0.06f), new Vector2(0.97f, 0.86f), Vector2.zero, Vector2.zero);
            _detailTitle = UIHelpers.LabelInRect(detail, "PieceTitle", "", 26, UIHelpers.Hex("#E8EDF2"),
                new Rect(0.05f, 0.90f, 0.95f, 0.98f));
            _detailBody = UIHelpers.LabelInRect(detail, "PieceBody", "", 22, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.05f, 0.42f, 0.95f, 0.90f), TextAnchor.UpperLeft);
            _detailBody.verticalOverflow = VerticalWrapMode.Overflow;
            _equipBtn = UIHelpers.Button(detail, "PieceEquip", "EQUIP", 24,
                UIHelpers.Hex("#1D3A5F"), UIHelpers.Hex("#BFE0FF"));
            Place(_equipBtn, 0.05f, 0.315f, 0.95f, 0.405f);
            _equipBtn.onClick.AddListener(OnEquipClicked);
            _levelBtn = UIHelpers.Button(detail, "PieceLevel", "LEVEL UP", 24,
                UIHelpers.Hex("#3A2E14"), UIHelpers.Hex("#FFD54A"));
            Place(_levelBtn, 0.05f, 0.215f, 0.95f, 0.305f);
            _levelBtn.onClick.AddListener(OnLevelClicked);
            _scrapBtn = UIHelpers.Button(detail, "PieceScrap", "SCRAP", 22,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapBtn, 0.05f, 0.115f, 0.47f, 0.205f);
            _scrapBtn.onClick.AddListener(OnScrapClicked);
            _lockBtn = UIHelpers.Button(detail, "PieceLock", "LOCK", 22,
                UIHelpers.Hex("#26303A"), UIHelpers.Hex("#C0C8D0"));
            Place(_lockBtn, 0.53f, 0.115f, 0.95f, 0.205f);
            _lockBtn.onClick.AddListener(OnLockClicked);
            UIHelpers.LabelInRect(detail, "PieceHint",
                "Locked pieces can't be scrapped. Equipping a piece another hero wears moves it.",
                18, UIHelpers.Hex("#69707A"), new Rect(0.05f, 0.02f, 0.95f, 0.10f));

            _root.SetActive(false);
        }

        private static void Place(Button button, float x0, float y0, float x1, float y1)
        {
            var rt = button.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetButtonText(Button button, string text)
        {
            var t = button.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        public void Open(UnitDefinition hero)
        {
            _hero = hero;
            _selectedPieceId = 0;
            _slotFilter = -1;
            _scrapArmStar = 0;
            _root.SetActive(true);
            Rebuild();
        }

        public void Close()
        {
            _root.SetActive(false);
            _onChanged?.Invoke();
        }

        private GearService Gear => _controller != null ? _controller.Gear : null;

        private OwnedUnit HeroUnit()
        {
            if (_hero == null || _controller == null || _controller.State == null) return null;
            return _controller.State.Heroes.Find(h => h.Id == _hero.Id);
        }

        private string HeroName(int unitId)
        {
            var def = _controller != null && _controller.UnitDefinitions != null
                ? _controller.UnitDefinitions.Find(d => (int)d.Id == unitId) : null;
            return def != null ? def.DisplayName : "another hero";
        }

        private void Changed()
        {
            _controller.SaveGame();
            _controller.NotifyChanged();
            Rebuild();
        }

        // ================= Rebuild =================

        private void Rebuild()
        {
            if (_hero == null || Gear == null) return;
            var unit = HeroUnit();
            _title.text = $"GEAR — {_hero.DisplayName}" + (unit != null ? $"  (Lv {unit.Level})" : "");
            _salvage.text = $"Salvage: {Gear.Salvage}";
            BuildSlots(unit);
            BuildFilters();
            BuildList(unit);
            BuildDetail(unit);
            SetButtonText(_scrapAll1, _scrapArmStar == 1 ? "TAP AGAIN TO CONFIRM" : "SCRAP ALL 1★");
            SetButtonText(_scrapAll2, _scrapArmStar == 2 ? "TAP AGAIN TO CONFIRM" : "SCRAP ALL ≤2★");
        }

        private void BuildSlots(OwnedUnit unit)
        {
            for (int i = _slotsRoot.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_slotsRoot.transform.GetChild(i).gameObject);
            int heroId = (int)_hero.Id;
            for (int s = 0; s < 6; s++)
            {
                var slot = (GearSlot)s;
                var piece = Gear.EquippedPiece(heroId, slot);
                var btn = UIHelpers.Button(_slotsRoot, "Slot" + slot,
                    "", 22, UIHelpers.Hex("#232830"), UIHelpers.Hex("#E8EDF2"));
                var rt = btn.GetComponent<RectTransform>();
                float top = 1f - s * (1f / 6f);
                float bottom = 1f - (s + 1) * (1f / 6f);
                rt.anchorMin = new Vector2(0f, bottom);
                rt.anchorMax = new Vector2(1f, top);
                rt.offsetMin = new Vector2(0f, 3f);
                rt.offsetMax = new Vector2(0f, -3f);
                var img = btn.GetComponent<Image>();
                var label = btn.GetComponentInChildren<Text>();
                label.alignment = TextAnchor.MiddleLeft;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                var labelRt = label.GetComponent<RectTransform>();
                labelRt.offsetMin = new Vector2(10f, 0f);
                labelRt.offsetMax = new Vector2(-6f, 0f);
                if (piece != null)
                {
                    var tint = StarColor(piece.Star);
                    tint.a = 0.45f;
                    img.color = tint;
                    label.text = $"{GearService.SlotName(slot)} — {piece.Star}★ +{piece.Level}\n{GearService.PrimaryText(piece)}";
                    int pieceId = piece.Id;
                    btn.onClick.AddListener(() => { _selectedPieceId = pieceId; _scrapArmStar = 0; Rebuild(); });
                }
                else
                {
                    label.text = $"{GearService.SlotName(slot)} — empty";
                    label.color = UIHelpers.Hex("#69707A");
                    int slotIndex = s;
                    btn.onClick.AddListener(() => { _slotFilter = slotIndex; _selectedPieceId = 0; _scrapArmStar = 0; Rebuild(); });
                }
                // Slot icon (delivered separately as a texture
                // ZIP; a coloured plate carries the slot until
                // the art lands, and forever if it never does).
                var tex = Resources.Load<Texture2D>($"Textures/Gear/{slot}");
                if (tex != null)
                {
                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(btn.transform, false);
                    var raw = iconGo.AddComponent<RawImage>();
                    raw.texture = tex;
                    raw.raycastTarget = false;
                    var iconRt = iconGo.GetComponent<RectTransform>();
                    iconRt.anchorMin = new Vector2(0.80f, 0.12f);
                    iconRt.anchorMax = new Vector2(0.98f, 0.88f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                }
            }
        }

        private void BuildFilters()
        {
            for (int i = _filterRoot.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_filterRoot.transform.GetChild(i).gameObject);
            for (int f = -1; f < 6; f++)
            {
                int filter = f;
                string text = f < 0 ? "All" : ShortSlotNames[f];
                var btn = UIHelpers.Button(_filterRoot, "Filter" + text, text, 18,
                    _slotFilter == f ? UIHelpers.Hex("#1D3A5F") : UIHelpers.Hex("#232830"),
                    UIHelpers.Hex("#E8EDF2"));
                var rt = btn.GetComponent<RectTransform>();
                float w = 1f / 7f;
                rt.anchorMin = new Vector2((f + 1) * w, 0f);
                rt.anchorMax = new Vector2((f + 2) * w, 1f);
                rt.offsetMin = new Vector2(2f, 2f);
                rt.offsetMax = new Vector2(-2f, -2f);
                btn.onClick.AddListener(() => { _slotFilter = filter; _scrapArmStar = 0; Rebuild(); });
            }
        }

        private void BuildList(OwnedUnit unit)
        {
            for (int i = _listContent.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_listContent.transform.GetChild(i).gameObject);
            int heroId = (int)_hero.Id;
            var pieces = new List<GearPiece>();
            foreach (var p in Gear.Inventory)
            {
                if (p == null) continue;
                if (p.EquippedHero == heroId) continue;   // shown in the slot grid
                if (_slotFilter >= 0 && p.Slot != _slotFilter) continue;
                pieces.Add(p);
            }
            pieces.Sort((a, b) =>
            {
                int byStar = b.Star.CompareTo(a.Star);
                if (byStar != 0) return byStar;
                int byLevel = b.Level.CompareTo(a.Level);
                if (byLevel != 0) return byLevel;
                int bySlot = a.Slot.CompareTo(b.Slot);
                return bySlot != 0 ? bySlot : a.Id.CompareTo(b.Id);
            });
            _listHeader.text = _slotFilter >= 0
                ? $"INVENTORY — {GearService.SlotName((GearSlot)_slotFilter).ToUpperInvariant()} ({pieces.Count})"
                : $"INVENTORY ({pieces.Count})";
            if (pieces.Count == 0)
            {
                var empty = UIHelpers.Label(_listContent, "EmptyNote",
                    "No gear here yet — win lair fights (and some camp fights) to earn gear.",
                    20, UIHelpers.Hex("#69707A"));
                var ert = empty.GetComponent<RectTransform>();
                ert.anchorMin = new Vector2(0f, 1f);
                ert.anchorMax = new Vector2(1f, 1f);
                var le = empty.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 60f;
                return;
            }
            foreach (var piece in pieces)
            {
                var rowBtn = UIHelpers.Button(_listContent, "Piece" + piece.Id, "", 22,
                    piece.Id == _selectedPieceId ? UIHelpers.Hex("#1D3A5F") : UIHelpers.Hex("#232830"),
                    UIHelpers.Hex("#E8EDF2"));
                var le = rowBtn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 64f;
                var title = UIHelpers.LabelInRect(rowBtn.gameObject, "RowTitle",
                    $"{GearService.Describe(piece)} +{piece.Level} — {GearService.PrimaryText(piece)}",
                    22, StarColor(piece.Star), new Rect(0.02f, 0.48f, 0.98f, 0.97f));
                title.raycastTarget = false;
                var subs = new List<string>();
                for (int i = 0; i < 4; i++) subs.Add(GearService.SubText(piece, i));
                string tag = piece.Locked ? "  ·  LOCKED" : (piece.EquippedHero != 0 ? $"  ·  on {HeroName(piece.EquippedHero)}" : "");
                var sub = UIHelpers.LabelInRect(rowBtn.gameObject, "RowSub",
                    string.Join(" · ", subs) + $"  ·  Scrap {GearService.ScrapValue(piece.Star)}{tag}",
                    19, UIHelpers.Hex("#9AA4B0"), new Rect(0.02f, 0.03f, 0.98f, 0.48f));
                sub.raycastTarget = false;
                int pieceId = piece.Id;
                rowBtn.onClick.AddListener(() => { _selectedPieceId = pieceId; _scrapArmStar = 0; Rebuild(); });
            }
        }

        private void BuildDetail(OwnedUnit unit)
        {
            var piece = _selectedPieceId > 0 ? Gear.Find(_selectedPieceId) : null;
            bool has = piece != null && unit != null;
            _equipBtn.gameObject.SetActive(has);
            _levelBtn.gameObject.SetActive(has);
            _scrapBtn.gameObject.SetActive(has);
            _lockBtn.gameObject.SetActive(has);
            if (!has)
            {
                _detailTitle.text = "NO PIECE SELECTED";
                _detailBody.text = "Tap a slot to see the worn piece, or a piece in the inventory to see its card and what it would change for this hero.";
                return;
            }
            int heroId = (int)_hero.Id;
            _detailTitle.text = $"{GearService.Describe(piece)} +{piece.Level}" + (piece.Locked ? "  [LOCKED]" : "");
            _detailTitle.color = StarColor(piece.Star);

            var lines = new List<string>();
            lines.Add($"Primary: {GearService.PrimaryText(piece)}");
            for (int i = 0; i < 4; i++)
                lines.Add(GearService.SubText(piece, i));
            lines.Add(piece.EquippedHero == 0 ? "In the inventory."
                : piece.EquippedHero == heroId ? "Worn by this hero."
                : $"Worn by {HeroName(piece.EquippedHero)}.");
            lines.Add($"Scrap value: {GearService.ScrapValue(piece.Star)} Salvage");
            lines.Add("");
            lines.Add(DeltaText(piece, unit));
            _detailBody.text = string.Join("\n", lines);

            if (piece.EquippedHero == heroId)
            {
                SetButtonText(_equipBtn, "UNEQUIP");
                UIHelpers.SetButtonEnabled(_equipBtn, true);
            }
            else
            {
                SetButtonText(_equipBtn, piece.EquippedHero != 0 ? $"MOVE FROM {HeroName(piece.EquippedHero).ToUpperInvariant()}" : "EQUIP");
                UIHelpers.SetButtonEnabled(_equipBtn, true);
            }
            if (piece.Level >= GearService.MaxGearLevel)
            {
                SetButtonText(_levelBtn, "MAX LEVEL (+12)");
                UIHelpers.SetButtonEnabled(_levelBtn, false);
            }
            else
            {
                int cost = GearService.LevelUpCost(piece);
                SetButtonText(_levelBtn, $"LEVEL UP — {cost} SALVAGE");
                UIHelpers.SetButtonEnabled(_levelBtn, Gear.Salvage >= cost);
            }
            if (piece.Locked)
            {
                SetButtonText(_scrapBtn, "SCRAP (LOCKED)");
                UIHelpers.SetButtonEnabled(_scrapBtn, false);
            }
            else if (piece.EquippedHero != 0)
            {
                SetButtonText(_scrapBtn, "SCRAP (EQUIPPED)");
                UIHelpers.SetButtonEnabled(_scrapBtn, false);
            }
            else
            {
                SetButtonText(_scrapBtn, $"SCRAP — +{GearService.ScrapValue(piece.Star)}");
                UIHelpers.SetButtonEnabled(_scrapBtn, true);
            }
            SetButtonText(_lockBtn, piece.Locked ? "UNLOCK" : "LOCK");
        }

        // The with/without comparison for the selected hero,
        // in the menu's stat convention (level-scaled + gear;
        // research applies on top in the lair, as elsewhere in
        // this menu).
        private string DeltaText(GearPiece piece, OwnedUnit unit)
        {
            int heroId = (int)_hero.Id;
            int level = Math.Max(1, unit.Level);
            int baseHp = Mathf.RoundToInt(UnitStats.ScaledHealth(_hero, level));
            int baseAtk = Mathf.RoundToInt(UnitStats.ScaledAttack(_hero, level));
            int baseDef = Mathf.RoundToInt(UnitStats.ScaledDefense(_hero, level));
            int baseSpd = UnitStats.ScaledSpeed(_hero, level);

            var current = Gear.TotalBonuses(heroId);
            var next = current;
            if (piece.EquippedHero != heroId)
            {
                var worn = Gear.EquippedPiece(heroId, (GearSlot)piece.Slot);
                if (worn != null) next = Sub(next, GearService.PieceBonuses(worn));
                next = Add(next, GearService.PieceBonuses(piece));
            }

            int curHp = baseHp, curAtk = baseAtk, curDef = baseDef;
            GearService.ApplyBonuses(current, ref curHp, ref curAtk, ref curDef);
            int newHp = baseHp, newAtk = baseAtk, newDef = baseDef;
            GearService.ApplyBonuses(next, ref newHp, ref newAtk, ref newDef);
            int curSpd = baseSpd + current.Speed;
            int newSpd = baseSpd + next.Speed;

            var lines = new List<string> { $"— For {_hero.DisplayName} —" };
            lines.Add(DeltaLine("HP", curHp, newHp));
            lines.Add(DeltaLine("ATK", curAtk, newAtk));
            lines.Add(DeltaLine("DEF", curDef, newDef));
            lines.Add(DeltaLine("SPD", curSpd, newSpd));
            if (next.Accuracy != current.Accuracy) lines.Add(DeltaLine("ACC", current.Accuracy, next.Accuracy));
            if (next.Resistance != current.Resistance) lines.Add(DeltaLine("RES", current.Resistance, next.Resistance));
            return string.Join("\n", lines);
        }

        private static string DeltaLine(string name, int current, int next)
        {
            return next == current
                ? $"{name} {current}"
                : $"{name} {current} → {next} ({(next > current ? "+" : "")}{next - current})";
        }

        private static GearBonuses Add(GearBonuses a, GearBonuses b)
        {
            a.HpFlat += b.HpFlat; a.AtkFlat += b.AtkFlat; a.DefFlat += b.DefFlat;
            a.HpPct += b.HpPct; a.AtkPct += b.AtkPct; a.DefPct += b.DefPct;
            a.Speed += b.Speed; a.Accuracy += b.Accuracy; a.Resistance += b.Resistance;
            return a;
        }

        private static GearBonuses Sub(GearBonuses a, GearBonuses b)
        {
            a.HpFlat -= b.HpFlat; a.AtkFlat -= b.AtkFlat; a.DefFlat -= b.DefFlat;
            a.HpPct -= b.HpPct; a.AtkPct -= b.AtkPct; a.DefPct -= b.DefPct;
            a.Speed -= b.Speed; a.Accuracy -= b.Accuracy; a.Resistance -= b.Resistance;
            return a;
        }

        // ================= Actions =================

        private void OnEquipClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null || _hero == null) return;
            _scrapArmStar = 0;
            if (piece.EquippedHero == (int)_hero.Id) Gear.Unequip(piece.Id);
            else Gear.Equip(piece.Id, (int)_hero.Id);
            Changed();
        }

        private void OnLevelClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            if (Gear.TryLevelUp(piece.Id)) Changed();
            else Rebuild();
        }

        private void OnScrapClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            if (Gear.Scrap(piece.Id) >= 0)
            {
                _selectedPieceId = 0;
                Changed();
            }
            else Rebuild();
        }

        private void OnLockClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            piece.Locked = !piece.Locked;
            Changed();
        }

        private void OnScrapAll(int maxStar)
        {
            if (Gear == null) return;
            if (_scrapArmStar != maxStar)
            {
                _scrapArmStar = maxStar;
                Rebuild();
                return;
            }
            _scrapArmStar = 0;
            var (count, _) = Gear.ScrapAll(maxStar);
            if (count > 0)
            {
                if (Gear.Find(_selectedPieceId) == null) _selectedPieceId = 0;
                Changed();
            }
            else Rebuild();
        }
    }
}
