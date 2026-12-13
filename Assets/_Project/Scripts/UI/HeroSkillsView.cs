using System;
using System.Collections.Generic;
using LunarDominion.Boss;
using LunarDominion.Core;
using LunarDominion.Units;
using UnityEngine;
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
        private Text _foot;

        // Skill ranks (2026-12-12): the open hero's context
        // for the UPGRADE buttons — the recruited unit (null
        // while the hero is only being studied) and the
        // progression service. OnUpgraded fires after a
        // purchase so HeroesView can save and refresh.
        private UnitDefinition _def;
        private OwnedUnit _unit;
        private SkillProgressService _progress;
        private readonly Button[] _upgradeBtns = new Button[4];
        private readonly Text[] _upgradeLabels = new Text[4];
        public Action OnUpgraded;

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

            var title = UIHelpers.LabelInRect(_root, "SkillsTitle", "SKILLS", 32,
                UIHelpers.Hex("#E8F4FF"), new Rect(0.30f, 0.875f, 0.70f, 0.96f),
                TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.raycastTarget = false;

            _heroLine = UIHelpers.LabelInRect(_root, "SkillsHero", "", 24,
                UIHelpers.Hex("#9CC4E8"), new Rect(0.20f, 0.805f, 0.80f, 0.87f),
                TextAnchor.MiddleCenter);
            _heroLine.verticalOverflow = VerticalWrapMode.Overflow;
            _heroLine.raycastTarget = false;

            var closeBtn = UIHelpers.Button(_root, "SkillsClose", "CLOSE", 24,
                UIHelpers.Hex("#1D4E79"), Color.white);
            var closeRt = closeBtn.GetComponent<RectTransform>();
            _closeRect = closeRt;
            closeRt.anchorMin = new Vector2(0.865f, 0.885f);
            closeRt.anchorMax = new Vector2(0.975f, 0.955f);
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
                    new Rect(0.80f, 0.58f, 0.975f, 0.95f), TextAnchor.MiddleRight);
                cd.verticalOverflow = VerticalWrapMode.Overflow;
                cd.raycastTarget = false;
                _cds.Add(cd);

                var tag = UIHelpers.LabelInRect(row, "Tag", "", 15, UIHelpers.Hex("#37C8F0"),
                    new Rect(0.095f, 0.365f, 0.97f, 0.56f), TextAnchor.MiddleLeft);
                tag.verticalOverflow = VerticalWrapMode.Overflow;
                tag.raycastTarget = false;
                _tags.Add(tag);

                var blurb = UIHelpers.LabelInRect(row, "Blurb", "", 20, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.095f, 0.04f, i == 0 ? 0.97f : 0.77f, 0.35f), TextAnchor.UpperLeft);
                blurb.verticalOverflow = VerticalWrapMode.Overflow;
                blurb.raycastTarget = false;
                _blurbs.Add(blurb);

                // Skill rows (1-3) carry the rank UPGRADE
                // button in the blurb band's right end; the
                // Attack row (0) has nothing to rank.
                if (i > 0)
                {
                    var upBtn = UIHelpers.Button(row, "Upgrade", "", 17,
                        UIHelpers.Hex("#8A6D1F"), Color.white);
                    var upRt = upBtn.GetComponent<RectTransform>();
                    upRt.anchorMin = new Vector2(0.79f, 0.06f);
                    upRt.anchorMax = new Vector2(0.975f, 0.34f);
                    upRt.offsetMin = Vector2.zero;
                    upRt.offsetMax = Vector2.zero;
                    int rowIdx = i;
                    upBtn.onClick.AddListener(() => OnUpgradeClicked(rowIdx));
                    _upgradeBtns[i] = upBtn;
                    _upgradeLabels[i] = upBtn.GetComponentInChildren<Text>();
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

            _foot = UIHelpers.LabelInRect(_root, "SkillsFoot",
                "Skills are used in the Robot Lair's turn-based fights.",
                17, UIHelpers.Hex("#8FA3B8"), new Rect(0.20f, 0.055f, 0.80f, 0.12f),
                TextAnchor.MiddleCenter);
            _foot.verticalOverflow = VerticalWrapMode.Overflow;
            _foot.raycastTarget = false;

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
            if (_foot != null)
                _foot.text = _progress != null
                    ? "Skills are used in the Robot Lair's turn-based fights.   Salvage: " + _progress.Salvage
                    : "Skills are used in the Robot Lair's turn-based fights.";
        }

        // The button tells the whole story without a second
        // label: what the next rank costs when it can be
        // bought (gold), the hero level it waits on, or MAX.
        // Unrecruited heroes can be studied, not ranked.
        private void RefreshUpgradeButton(int row, SkillDefinition skill)
        {
            var btn = _upgradeBtns[row];
            if (btn == null) return;
            var label = _upgradeLabels[row];
            if (_progress == null || _unit == null)
            {
                btn.gameObject.SetActive(false);
                return;
            }
            btn.gameObject.SetActive(true);
            int rank = _progress.RankOf(skill.Id);
            var img = btn.GetComponent<Image>();
            if (rank >= SkillProgressService.MaxRank)
            {
                if (label != null) label.text = "MAX RANK";
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#2A3648");
                return;
            }
            int next = rank + 1;
            int gate = SkillProgressService.GateFor(next);
            int cost = SkillProgressService.CostToReach(next);
            if (_unit.Level < gate)
            {
                if (label != null) label.text = "RANK " + next + " — HERO LV " + gate;
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#2A3648");
            }
            else if (_progress.Salvage < cost)
            {
                if (label != null) label.text = "UPGRADE — " + cost + " SALVAGE";
                btn.interactable = false;
                if (img != null) img.color = UIHelpers.Hex("#2A3648");
            }
            else
            {
                if (label != null) label.text = "UPGRADE — " + cost + " SALVAGE";
                btn.interactable = true;
                if (img != null) img.color = UIHelpers.Hex("#8A6D1F");
            }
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
