using System;
using System.Collections.Generic;
using LunarDominion.Boss;
using LunarDominion.Core;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Hero skills overlay (2026-12-05, Patrick):
    /// opened from the Heroes screen's SKILLS button. One big
    /// row per action on the hero's fight fan — Attack first —
    /// with the fan icon, the name, the cooldown, a targeting
    /// note and the SkillCatalog blurb, so a player can study
    /// a skillset on its own screen. (Replaces the details-
    /// band skill cards of the same evening: Patrick wanted
    /// the band clean and the skills on their own screen.)
    /// Built once, refilled per hero on Open.</summary>
    public class HeroSkillsView
    {
        private GameObject _root;
        private Text _heroLine;
        private readonly List<GameObject> _rows = new List<GameObject>();
        private readonly List<RawImage> _icons = new List<RawImage>();
        private readonly List<Text> _names = new List<Text>();
        private readonly List<Text> _cds = new List<Text>();
        private readonly List<Text> _tags = new List<Text>();
        private readonly List<Text> _blurbs = new List<Text>();
        private Text _guideChevron;
        private RectTransform _closeRect;

        // Skill ranks (2026-12-12): the open hero's context
        // for the UPGRADE buttons — the recruited unit (null
        // while the hero is only being studied) and the
        // progression service. OnUpgraded fires after a
        // purchase so HeroesView can save and refresh.
        private UnitDefinition _def;
        private OwnedUnit _unit;
        private SkillProgressService _progress;
        private readonly Button[] _upgradeBtns = new Button[4];
        private readonly Text[] _chipArrows = new Text[4];
        private readonly RawImage[] _chipIcons = new RawImage[4];
        private readonly Text[] _chipMax = new Text[4];
        private readonly string[] _tooltipTexts = new string[4];
        public Action OnUpgraded;

        // Hover tooltip (arrow chip, Patrick 2026-12-12): one
        // shared bubble on the root; a chip's PointerEnter /
        // PointerDown shows it with that row's text,
        // PointerExit / PointerUp hides it.
        private GameObject _tooltip;
        private Text _tooltipText;

        // Command frame (Panel B, Patrick 2026-12-12): the
        // balance lives in a pill inside the frame's header
        // band, drawn with the Salvage icon texture
        // (Resources/Textures/Salvage); without the texture
        // the pill and buttons fall back to plain text.
        private Text _balanceText;
        private Texture2D _salvageTex;

        // Tour guidance (step 9): set by HeroesView while
        // the tour's skills moment runs; the chevron then
        // hangs under CLOSE - the way out - for as long as
        // the overlay is open (Patrick 2026-12-06).
        public bool TourGuide { get; set; }

        public bool IsOpen => _root != null && _root.activeSelf;

        public void Build(GameObject parent)
        {
            _root = UIHelpers.Panel(parent, "HeroSkills", UIHelpers.Hex("#050D20"),
                new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            _root.GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.125f, 0.98f);

            _salvageTex = Resources.Load<Texture2D>("Textures/Salvage");

            // Command frame (Panel B): a filled board with a
            // cyan border and brighter corner brackets, drawn
            // first so every element below renders inside it.
            // The header band across its top carries SKILLS
            // (left) and the Salvage balance pill (right).
            UIHelpers.Panel(_root, "SkillsFrame", UIHelpers.Hex("#0A1728"),
                new Vector2(0.115f, 0.04f), new Vector2(0.885f, 0.97f),
                Vector2.zero, Vector2.zero);
            var edge = UIHelpers.Hex("#37C8F0");
            UIHelpers.Panel(_root, "FrameTop", edge,
                new Vector2(0.115f, 0.9665f), new Vector2(0.885f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "FrameBottom", edge,
                new Vector2(0.115f, 0.04f), new Vector2(0.885f, 0.0435f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "FrameLeft", edge,
                new Vector2(0.115f, 0.04f), new Vector2(0.1172f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "FrameRight", edge,
                new Vector2(0.8828f, 0.04f), new Vector2(0.885f, 0.97f),
                Vector2.zero, Vector2.zero);
            var corner = UIHelpers.Hex("#9FE8FF");
            UIHelpers.Panel(_root, "CornerTLh", corner,
                new Vector2(0.115f, 0.964f), new Vector2(0.16f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerTLv", corner,
                new Vector2(0.115f, 0.915f), new Vector2(0.1182f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerTRh", corner,
                new Vector2(0.84f, 0.964f), new Vector2(0.885f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerTRv", corner,
                new Vector2(0.8818f, 0.915f), new Vector2(0.885f, 0.97f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerBLh", corner,
                new Vector2(0.115f, 0.04f), new Vector2(0.16f, 0.046f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerBLv", corner,
                new Vector2(0.115f, 0.04f), new Vector2(0.1182f, 0.095f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerBRh", corner,
                new Vector2(0.84f, 0.04f), new Vector2(0.885f, 0.046f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "CornerBRv", corner,
                new Vector2(0.8818f, 0.04f), new Vector2(0.885f, 0.095f),
                Vector2.zero, Vector2.zero);
            UIHelpers.Panel(_root, "SkillsBand", UIHelpers.Hex("#12263F"),
                new Vector2(0.132f, 0.878f), new Vector2(0.868f, 0.953f),
                Vector2.zero, Vector2.zero);

            var title = UIHelpers.LabelInRect(_root, "SkillsTitle", "SKILLS", 32,
                UIHelpers.Hex("#E8F4FF"), new Rect(0.148f, 0.878f, 0.50f, 0.953f),
                TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.raycastTarget = false;

            // Balance pill inside the band: icon + amount.
            var pill = UIHelpers.Panel(_root, "SalvagePill", UIHelpers.Hex("#050D20"),
                new Vector2(0.615f, 0.888f), new Vector2(0.785f, 0.943f),
                Vector2.zero, Vector2.zero);
            var pillIconGo = new GameObject("SalvageIcon");
            pillIconGo.transform.SetParent(pill.transform, false);
            var pirt = pillIconGo.AddComponent<RectTransform>();
            pirt.anchorMin = new Vector2(0.03f, 0.12f);
            pirt.anchorMax = new Vector2(0.19f, 0.88f);
            pirt.offsetMin = Vector2.zero;
            pirt.offsetMax = Vector2.zero;
            var pillIcon = pillIconGo.AddComponent<RawImage>();
            pillIcon.texture = _salvageTex;
            pillIcon.enabled = _salvageTex != null;
            pillIcon.raycastTarget = false;
            // Alt text beside the icon: the word SALVAGE, so
            // the pill reads as a labelled balance, not a
            // bare number (Patrick 2026-12-13).
            var pillWord = UIHelpers.LabelInRect(pill, "SalvageWord", "SALVAGE", 13,
                UIHelpers.Hex("#C8A24A"), new Rect(0.21f, 0.05f, 0.62f, 0.95f),
                TextAnchor.MiddleLeft);
            pillWord.verticalOverflow = VerticalWrapMode.Overflow;
            pillWord.raycastTarget = false;
            _balanceText = UIHelpers.LabelInRect(pill, "SalvageAmount", "", 22,
                UIHelpers.Hex("#FFD166"), new Rect(0.60f, 0.05f, 0.96f, 0.95f),
                TextAnchor.MiddleRight);
            _balanceText.fontStyle = FontStyle.Bold;
            _balanceText.verticalOverflow = VerticalWrapMode.Overflow;
            _balanceText.raycastTarget = false;

            _heroLine = UIHelpers.LabelInRect(_root, "SkillsHero", "", 24,
                UIHelpers.Hex("#9CC4E8"), new Rect(0.20f, 0.805f, 0.80f, 0.87f),
                TextAnchor.MiddleCenter);
            _heroLine.verticalOverflow = VerticalWrapMode.Overflow;
            _heroLine.raycastTarget = false;

            // CLOSE: small, inside the frame at the header
            // band's right end (Patrick 2026-12-12).
            var closeBtn = UIHelpers.Button(_root, "SkillsClose", "CLOSE", 16,
                UIHelpers.Hex("#1D4E79"), Color.white);
            var closeRt = closeBtn.GetComponent<RectTransform>();
            _closeRect = closeRt;
            closeRt.anchorMin = new Vector2(0.792f, 0.89f);
            closeRt.anchorMax = new Vector2(0.862f, 0.941f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            closeBtn.onClick.AddListener(Close);

            // Four rows, Attack at the top. Row height 0.135 of
            // the screen, 0.02 gaps, first row under the header.
            float[] tops = { 0.775f, 0.62f, 0.465f, 0.31f };
            for (int i = 0; i < 4; i++)
            {
                float top = tops[i];
                var row = UIHelpers.Panel(_root, "SkillRow" + i, UIHelpers.Hex("#12263F"),
                    new Vector2(0.16f, top - 0.135f), new Vector2(0.84f, top),
                    Vector2.zero, Vector2.zero);
                _rows.Add(row);

                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(row.transform, false);
                var irt = iconGo.AddComponent<RectTransform>();
                irt.anchorMin = new Vector2(0f, 0.5f);
                irt.anchorMax = new Vector2(0f, 0.5f);
                irt.sizeDelta = new Vector2(104f, 104f);
                irt.anchoredPosition = new Vector2(62f, 0f);
                var raw = iconGo.AddComponent<RawImage>();
                raw.raycastTarget = false;
                _icons.Add(raw);

                var name = UIHelpers.LabelInRect(row, "Name", "", 27, Color.white,
                    new Rect(0.095f, 0.58f, 0.78f, 0.95f), TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold;
                name.verticalOverflow = VerticalWrapMode.Overflow;
                name.raycastTarget = false;
                _names.Add(name);

                var cd = UIHelpers.LabelInRect(row, "Cd", "", 20, UIHelpers.Hex("#8FA3B8"),
                    new Rect(0.80f, 0.58f, 0.92f, 0.95f), TextAnchor.MiddleRight);
                cd.verticalOverflow = VerticalWrapMode.Overflow;
                cd.raycastTarget = false;
                _cds.Add(cd);

                var tag = UIHelpers.LabelInRect(row, "Tag", "", 15, UIHelpers.Hex("#37C8F0"),
                    new Rect(0.095f, 0.365f, 0.97f, 0.56f), TextAnchor.MiddleLeft);
                tag.verticalOverflow = VerticalWrapMode.Overflow;
                tag.raycastTarget = false;
                _tags.Add(tag);

                var blurb = UIHelpers.LabelInRect(row, "Blurb", "", 20, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.095f, 0.04f, i == 0 ? 0.97f : 0.885f, 0.35f), TextAnchor.UpperLeft);
                blurb.verticalOverflow = VerticalWrapMode.Overflow;
                blurb.raycastTarget = false;
                _blurbs.Add(blurb);

                // Skill rows (1-3) carry the rank-up arrow
                // chip (Button B, Patrick 2026-12-12): a
                // compact square at the row's right end —
                // cyan up-arrow over the Salvage icon — whose
                // hover tooltip carries the cost text. The
                // Attack row (0) has nothing to rank.
                if (i > 0)
                {
                    var chip = UIHelpers.Button(row, "RankUpChip", "", 17,
                        UIHelpers.Hex("#1B3A5C"), Color.white);
                    var chipRt = chip.GetComponent<RectTransform>();
                    chipRt.anchorMin = new Vector2(1f, 0.42f);
                    chipRt.anchorMax = new Vector2(1f, 0.42f);
                    chipRt.pivot = new Vector2(1f, 0.5f);
                    chipRt.sizeDelta = new Vector2(76f, 76f);
                    chipRt.anchoredPosition = new Vector2(-12f, 0f);
                    int rowIdx = i;
                    chip.onClick.AddListener(() => OnUpgradeClicked(rowIdx));
                    _upgradeBtns[i] = chip;
                    // UIHelpers.Button adds its own centred
                    // Text child; the chip uses glyphs instead.
                    var btnLabel = chip.GetComponentInChildren<Text>();
                    if (btnLabel != null) btnLabel.gameObject.SetActive(false);

                    var arrow = UIHelpers.LabelInRect(chip.gameObject, "ChipArrow",
                        "▲", 27, UIHelpers.Hex("#37C8F0"),
                        new Rect(0.06f, 0.50f, 0.94f, 0.97f), TextAnchor.MiddleCenter);
                    arrow.fontStyle = FontStyle.Bold;
                    arrow.raycastTarget = false;
                    _chipArrows[i] = arrow;

                    var chipIconGo = new GameObject("ChipSalvageIcon");
                    chipIconGo.transform.SetParent(chip.transform, false);
                    var cirt = chipIconGo.AddComponent<RectTransform>();
                    cirt.anchorMin = new Vector2(0.27f, 0.06f);
                    cirt.anchorMax = new Vector2(0.73f, 0.46f);
                    cirt.offsetMin = Vector2.zero;
                    cirt.offsetMax = Vector2.zero;
                    var chipIcon = chipIconGo.AddComponent<RawImage>();
                    chipIcon.texture = _salvageTex;
                    chipIcon.enabled = _salvageTex != null;
                    chipIcon.raycastTarget = false;
                    _chipIcons[i] = chipIcon;

                    var maxLabel = UIHelpers.LabelInRect(chip.gameObject, "ChipMax",
                        "MAX", 18, UIHelpers.Hex("#FFD166"),
                        new Rect(0.04f, 0.30f, 0.96f, 0.70f), TextAnchor.MiddleCenter);
                    maxLabel.fontStyle = FontStyle.Bold;
                    maxLabel.raycastTarget = false;
                    maxLabel.gameObject.SetActive(false);
                    _chipMax[i] = maxLabel;

                    var trigger = chip.gameObject.AddComponent<EventTrigger>();
                    var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                    enter.callback.AddListener(_ => ShowTooltip(rowIdx));
                    trigger.triggers.Add(enter);
                    var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
                    down.callback.AddListener(_ => ShowTooltip(rowIdx));
                    trigger.triggers.Add(down);
                    var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                    exit.callback.AddListener(_ => HideTooltip());
                    trigger.triggers.Add(exit);
                    var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
                    up.callback.AddListener(_ => HideTooltip());
                    trigger.triggers.Add(up);
                }
            }

            _guideChevron = UIHelpers.LabelInRect(_root, "TourGuideChevron", "\u25b2", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _guideChevron.raycastTarget = false;
            _guideChevron.horizontalOverflow = HorizontalWrapMode.Overflow;
            _guideChevron.verticalOverflow = VerticalWrapMode.Overflow;
            var grt = _guideChevron.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.5f, 0.5f);
            grt.anchorMax = new Vector2(0.5f, 0.5f);
            grt.sizeDelta = new Vector2(70f, 50f);
            _guideChevron.gameObject.SetActive(false);

            // Shared hover tooltip bubble: a dark panel with
            // a gold top edge, sized once, moved per chip.
            _tooltip = UIHelpers.Panel(_root, "SkillTooltip", UIHelpers.Hex("#0A1728"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            var tipRt = _tooltip.GetComponent<RectTransform>();
            tipRt.pivot = new Vector2(1f, 0f);
            tipRt.sizeDelta = new Vector2(320f, 46f);
            UIHelpers.Panel(_tooltip, "TipEdge", UIHelpers.Hex("#FFD166"),
                new Vector2(0f, 0.93f), new Vector2(1f, 1f),
                Vector2.zero, Vector2.zero);
            _tooltipText = UIHelpers.LabelInRect(_tooltip, "TipText", "", 16,
                Color.white, new Rect(0.04f, 0.06f, 0.96f, 0.90f),
                TextAnchor.MiddleRight);
            _tooltipText.raycastTarget = false;
            _tooltip.SetActive(false);

            _root.SetActive(false);
        }

        public void Open(UnitDefinition def)
        {
            Open(def, null, null);
        }

        public void Open(UnitDefinition def, OwnedUnit unit, SkillProgressService progress)
        {
            if (_root == null || def == null) return;
            _def = def;
            _unit = unit;
            _progress = progress;
            RefreshRows();
            _root.SetActive(true);
        }

        private void RefreshRows()
        {
            var def = _def;
            if (def == null) return;
            _heroLine.text = def.DisplayName + " — "
                + def.Class.ToString().ToUpperInvariant() + " ★ HERO";
            int row = 0;
            FillRow(row++, "Attack", "Attack", 0, true,
                "A standard hit. Always available.");
            var skills = SkillCatalog.ForHero(def.Id);
            if (skills != null)
            {
                foreach (var s in skills)
                {
                    int rank = _progress != null ? _progress.RankOf(s.Id) : 1;
                    FillRow(row, s.Id.ToString(),
                        s.Name + " — RANK " + rank, s.Cooldown,
                        s.IsAttack, SkillCatalog.BlurbFor(s.Id, rank));
                    RefreshUpgradeButton(row, s);
                    row++;
                }
            }
            for (; row < _rows.Count; row++)
                _rows[row].SetActive(false);
            // The balance now lives in the header band's
            // pill (Panel B); the old footer line is gone.
            if (_balanceText != null)
                _balanceText.text = _progress != null
                    ? _progress.Salvage.ToString()
                    : "—";
        }

        // The chip shows its state graphically — bright
        // cyan arrow when the rank can be bought, greyed
        // when it waits on hero level or Salvage, MAX at
        // Rank 3 — and its tooltip text carries the words:
        // the cost, the gate, or MAX RANK. Unrecruited
        // heroes can be studied, not ranked.
        private void RefreshUpgradeButton(int row, SkillDefinition skill)
        {
            var btn = _upgradeBtns[row];
            if (btn == null) return;
            if (_progress == null || _unit == null)
            {
                btn.gameObject.SetActive(false);
                _tooltipTexts[row] = null;
                return;
            }
            btn.gameObject.SetActive(true);
            var arrow = _chipArrows[row];
            var icon = _chipIcons[row];
            var maxLabel = _chipMax[row];
            var img = btn.GetComponent<Image>();
            int rank = _progress.RankOf(skill.Id);
            if (rank >= SkillProgressService.MaxRank)
            {
                if (arrow != null) arrow.gameObject.SetActive(false);
                if (icon != null) icon.gameObject.SetActive(false);
                if (maxLabel != null) maxLabel.gameObject.SetActive(true);
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#2A3648");
                _tooltipTexts[row] = "MAX RANK";
                return;
            }
            if (arrow != null) arrow.gameObject.SetActive(true);
            if (icon != null) icon.gameObject.SetActive(true);
            if (maxLabel != null) maxLabel.gameObject.SetActive(false);
            int next = rank + 1;
            int gate = SkillProgressService.GateFor(next);
            int cost = SkillProgressService.CostToReach(next);
            if (_unit.Level < gate)
            {
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#232E3D");
                if (arrow != null) arrow.color = UIHelpers.Hex("#5A6B7D");
                _tooltipTexts[row] = "RANK " + next + " — NEEDS HERO LV " + gate;
            }
            else if (_progress.Salvage < cost)
            {
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#232E3D");
                if (arrow != null) arrow.color = UIHelpers.Hex("#5A6B7D");
                _tooltipTexts[row] = "UPGRADE — " + cost + " SALVAGE";
            }
            else
            {
                btn.interactable = true;
                if (img != null) img.color = UIHelpers.Hex("#1B3A5C");
                if (arrow != null) arrow.color = UIHelpers.Hex("#37C8F0");
                _tooltipTexts[row] = "UPGRADE — " + cost + " SALVAGE";
            }
        }

        private void ShowTooltip(int row)
        {
            if (_tooltip == null || _tooltipText == null) return;
            var text = row >= 0 && row < _tooltipTexts.Length ? _tooltipTexts[row] : null;
            var btn = row >= 0 && row < _upgradeBtns.Length ? _upgradeBtns[row] : null;
            if (string.IsNullOrEmpty(text) || btn == null) return;
            _tooltipText.text = text;
            var parent = _tooltip.transform.parent as RectTransform;
            if (parent == null) return;
            _tooltip.transform.SetAsLastSibling();
            var rt = btn.GetComponent<RectTransform>();
            var lp = parent.InverseTransformPoint(rt.position);
            float halfW = rt.rect.width * 0.5f
                * (rt.lossyScale.x / Mathf.Max(0.0001f, parent.lossyScale.x));
            float halfH = rt.rect.height * 0.5f
                * (rt.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            var tipRt = _tooltip.GetComponent<RectTransform>();
            // Pivot is (1, 0): the bubble's bottom-right
            // corner sits just above the chip.
            tipRt.anchoredPosition = new Vector2(lp.x + halfW, lp.y + halfH + 8f);
            _tooltip.SetActive(true);
        }

        private void HideTooltip()
        {
            if (_tooltip != null) _tooltip.SetActive(false);
        }

        private void OnUpgradeClicked(int row)
        {
            if (_progress == null || _def == null || _unit == null) return;
            var skills = SkillCatalog.ForHero(_def.Id);
            int idx = row - 1;
            if (skills == null || idx < 0 || idx >= skills.Length || skills[idx] == null) return;
            if (!_progress.TryUpgrade(_def.Id, skills[idx].Id)) return;
            if (OnUpgraded != null) OnUpgraded();
            RefreshRows();
        }

        // Not a MonoBehaviour: HeroesView calls TickGuide
        // from its Update while the overlay is open.
        public void TickGuide()
        {
            if (_guideChevron == null) return;
            bool show = TourGuide && IsOpen && _closeRect != null;
            _guideChevron.gameObject.SetActive(show);
            if (!show) return;
            var parent = _guideChevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            _guideChevron.transform.SetAsLastSibling();
            var lp = parent.InverseTransformPoint(_closeRect.position);
            float halfH = _closeRect.rect.height * 0.5f
                * (_closeRect.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            // CLOSE sits in the overlay's top strip, hard
            // under the tour's top bar - the cue hangs
            // below it and points up, same as the Heroes
            // screen's BACK cue.
            _guideChevron.rectTransform.anchoredPosition =
                new Vector2(lp.x, lp.y - (halfH + 26f + bob));
        }

        public void Close()
        {
            HideTooltip();
            if (_root != null) _root.SetActive(false);
        }

        private void FillRow(int i, string iconKey, string name, int cd,
            bool targeted, string blurb)
        {
            if (i < 0 || i >= _rows.Count) return;
            _rows[i].SetActive(true);
            var tex = Resources.Load<Texture2D>("UI/ActionIcons/" + iconKey);
            _icons[i].texture = tex;
            _icons[i].enabled = tex != null;
            _names[i].text = name;
            _cds[i].text = cd > 0 ? "CD " + cd : "";
            _tags[i].text = targeted
                ? "TARGETED — you pick the boss or a drone"
                : "AUTO — resolves on its fixed target";
            _blurbs[i].text = blurb;
        }
    }
}
