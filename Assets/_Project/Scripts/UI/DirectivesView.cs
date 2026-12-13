using System.Collections.Generic;
using LunarDominion.Directives;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Daily Directives (2026-12-12, Patrick): the
    /// day's four structured goals as a checklist with
    /// claimable rewards — the structured counterpart to
    /// the Suggestions Rail's real-time nudges. Rows are
    /// fixed (the set is fixed in DirectivesService.Defs);
    /// Refresh re-reads progress/claimed from the service,
    /// which reads the live state, so a DEV reset or account
    /// switch can never strand the panel. Claiming pays
    /// through the service and saves.</summary>
    public class DirectivesView : MonoBehaviour
    {
        private class Row
        {
            public DirectiveDef Def;
            public GameObject Root;
            public Text Progress;
            public Button Claim;
            public Text ClaimLabel;
        }

        private GameController _controller;
        private GameObject _root;
        private Text _chipsText;
        private readonly List<Row> _rows = new List<Row>();

        // Full-clear bonus row (Patrick 2026-12-13): sits
        // in the slot after the last visible quest row.
        private GameObject _bonusRoot;
        private Text _bonusTask;
        private Button _bonusClaim;
        private Text _bonusLabel;

        public bool IsShowing => _root != null && _root.activeSelf;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;

            _root = UIHelpers.Panel(canvas.gameObject, "DirectivesRoot",
                new Color(0f, 0f, 0f, 0.6f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var card = UIHelpers.Panel(_root, "DirectivesCard",
                UIHelpers.Hex("#050D20"),
                new Vector2(0.14f, 0.05f), new Vector2(0.86f, 0.95f),
                Vector2.zero, Vector2.zero);
            // Graphics pass (Patrick 2026-12-12, mockup A):
            // the Research screen's circuit texture under the
            // whole card, at low alpha.
            ResearchView.AddCircuitLayer(card, 0.30f);

            var title = UIHelpers.LabelInRect(card, "Title", "DAILY QUESTS", 34,
                Color.white, new Rect(0.04f, 0.90f, 0.70f, 0.97f),
                TextAnchor.MiddleLeft);
            title.verticalOverflow = VerticalWrapMode.Overflow;

            var sub = UIHelpers.LabelInRect(card, "Subtitle",
                "A fresh set lands at midnight. Unclaimed rewards expire at the reset.",
                18, new Color(0.62f, 0.70f, 0.80f),
                new Rect(0.04f, 0.845f, 0.80f, 0.895f), TextAnchor.MiddleLeft);
            sub.verticalOverflow = VerticalWrapMode.Overflow;

            var close = UIHelpers.Button(card, "Close", "CLOSE", 20,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.86f, 0.905f);
            closeRt.anchorMax = new Vector2(0.97f, 0.965f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            close.onClick.AddListener(Hide);

            // Banner (mockup A): a painted strip under the
            // header. The art is 16:9 and the strip is far
            // wider than it is tall; instead of an envelope
            // fit (which centres on the gas giant and crops
            // the base out — Patrick's first Play shot), the
            // RawImage fills the strip and its uvRect selects
            // the band the base and the landed ship sit in:
            // 20%–45% up from the art's bottom edge.
            var bannerTex = Resources.Load<Texture2D>("Textures/Quests/banner");
            if (bannerTex != null)
            {
                var strip = UIHelpers.Panel(card, "BannerStrip",
                    Color.white,
                    new Vector2(0.04f, 0.672f), new Vector2(0.96f, 0.838f),
                    Vector2.zero, Vector2.zero);
                var stripImg = strip.GetComponent<Image>();
                if (stripImg != null) stripImg.raycastTarget = false;
                var bannerGo = new GameObject("BannerArt");
                bannerGo.transform.SetParent(strip.transform, false);
                var brt = bannerGo.AddComponent<RectTransform>();
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                var bImg = bannerGo.AddComponent<RawImage>();
                bImg.texture = bannerTex;
                bImg.uvRect = new Rect(0f, 0.20f, 1f, 0.25f);
                bImg.raycastTarget = false;
            }

            for (int i = 0; i < DirectivesService.Defs.Length; i++)
            {
                float y0, y1;
                RowSlot(i, out y0, out y1);
                BuildRow(card, DirectivesService.Defs[i], y0, y1);
            }
            BuildBonusRow(card);

            _chipsText = UIHelpers.LabelInRect(card, "Chips",
                "", 19, new Color(0.75f, 0.82f, 0.92f),
                new Rect(0.04f, 0.045f, 0.96f, 0.115f), TextAnchor.MiddleCenter);
            _chipsText.verticalOverflow = VerticalWrapMode.Overflow;

            _root.SetActive(false);
        }

        // Row slot geometry, shared by Build and by the
        // Refresh reflow so a hidden row's slot is computed
        // the same way in both places. Slots run below the
        // banner band. Compact slots (five rows showing —
        // four quests plus the bonus) squeeze the step so
        // the last row still clears the chips footer.
        private static void RowSlot(int slot, out float y0, out float y1)
        {
            RowSlot(slot, false, out y0, out y1);
        }

        private static void RowSlot(int slot, bool compact, out float y0, out float y1)
        {
            float step = compact ? 0.106f : 0.130f;
            float height = compact ? 0.098f : 0.120f;
            y1 = 0.652f - slot * step;
            y0 = y1 - height;
        }

        private static string IconKey(DirectiveId id)
        {
            switch (id)
            {
                case DirectiveId.SupplyRun: return "supply";
                case DirectiveId.FieldSweep: return "sweep";
                case DirectiveId.LairProbe: return "lair";
                case DirectiveId.ForwardMotion: return "motion";
                default: return "";
            }
        }

        private void BuildRow(GameObject card, DirectiveDef def, float y0, float y1)
        {
            var rowPanel = UIHelpers.Panel(card, "Row" + def.Id,
                UIHelpers.Hex("#0A1A30"),
                new Vector2(0.04f, y0), new Vector2(0.96f, y1),
                Vector2.zero, Vector2.zero);

            // Medallion (mockup A): a painted quest icon at
            // the row's left; the labels shift right to make
            // room. Missing art keeps the original layout, so
            // a code-only pull is always safe.
            var iconTex = Resources.Load<Texture2D>("Textures/Quests/icon_" + IconKey(def.Id));
            float textX = 0.02f;
            if (iconTex != null)
            {
                var iconGo = new GameObject("Medallion");
                iconGo.transform.SetParent(rowPanel.transform, false);
                var irt = iconGo.AddComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.008f, 0.06f);
                irt.anchorMax = new Vector2(0.090f, 0.94f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
                var raw = iconGo.AddComponent<RawImage>();
                raw.texture = iconTex;
                raw.raycastTarget = false;
                textX = 0.105f;
            }

            var name = UIHelpers.LabelInRect(rowPanel, "Name", def.Title, 26,
                Color.white, new Rect(textX, 0.52f, 0.74f, 0.96f),
                TextAnchor.MiddleLeft);
            name.verticalOverflow = VerticalWrapMode.Overflow;
            var task = UIHelpers.LabelInRect(rowPanel, "Task", def.Task, 20,
                new Color(0.75f, 0.82f, 0.92f),
                new Rect(textX, 0.06f, 0.74f, 0.50f), TextAnchor.MiddleLeft);
            task.verticalOverflow = VerticalWrapMode.Overflow;

            var claim = UIHelpers.Button(rowPanel, "Claim" + def.Id, "", 22,
                UIHelpers.Hex("#1F6F43"), Color.white);
            var rt = claim.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.78f, 0.16f);
            rt.anchorMax = new Vector2(0.98f, 0.84f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var captured = def;
            claim.onClick.AddListener(() => OnClaim(captured));

            _rows.Add(new Row
            {
                Def = def,
                Root = rowPanel,
                Progress = task,
                Claim = claim,
                ClaimLabel = claim.GetComponentInChildren<Text>()
            });
        }

        private void BuildBonusRow(GameObject card)
        {
            float y0, y1;
            RowSlot(DirectivesService.Defs.Length, out y0, out y1);
            _bonusRoot = UIHelpers.Panel(card, "RowBonus",
                UIHelpers.Hex("#141D33"),
                new Vector2(0.04f, y0), new Vector2(0.96f, y1),
                Vector2.zero, Vector2.zero);

            var name = UIHelpers.LabelInRect(_bonusRoot, "Name", "DAILY BONUS", 26,
                UIHelpers.Hex("#FFD166"), new Rect(0.02f, 0.52f, 0.74f, 0.96f),
                TextAnchor.MiddleLeft);
            name.fontStyle = FontStyle.Bold;
            name.verticalOverflow = VerticalWrapMode.Overflow;
            _bonusTask = UIHelpers.LabelInRect(_bonusRoot, "Task", "", 20,
                new Color(0.75f, 0.82f, 0.92f),
                new Rect(0.02f, 0.06f, 0.74f, 0.50f), TextAnchor.MiddleLeft);
            _bonusTask.verticalOverflow = VerticalWrapMode.Overflow;

            _bonusClaim = UIHelpers.Button(_bonusRoot, "ClaimBonus", "", 22,
                UIHelpers.Hex("#1F6F43"), Color.white);
            var rt = _bonusClaim.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.78f, 0.16f);
            rt.anchorMax = new Vector2(0.98f, 0.84f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _bonusClaim.onClick.AddListener(OnClaimBonus);
            _bonusLabel = _bonusClaim.GetComponentInChildren<Text>();
        }

        private void OnClaimBonus()
        {
            if (_controller.Directives == null) return;
            if (!_controller.Directives.ClaimBonus()) return;
            _controller.SaveGame();
            _controller.NotifyChanged();
            Refresh();
        }

        private void OnClaim(DirectiveDef def)
        {
            if (_controller.Directives == null) return;
            if (!_controller.Directives.Claim(def.Id)) return;
            _controller.SaveGame();
            _controller.NotifyChanged();
            Refresh();
        }

        public void Refresh()
        {
            var svc = _controller.Directives;
            if (svc == null) return;
            svc.EnsureToday();
            // Visibility (Patrick 2026-12-12): a quest shows
            // only when the player can actually do it — Lair
            // Probe waits for the lair's own unlock, Nexus 10
            // (the gate the map node itself states). Hidden
            // rows collapse: visible rows reflow into the
            // freed slots so no gap is left.
            int nexus = _controller.State != null ? _controller.State.NexusLevel : 0;
            bool compact = nexus >= 10;
            int slot = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                var def = row.Def;
                bool visible = def.Id != DirectiveId.LairProbe || nexus >= 10;
                if (row.Root != null)
                {
                    row.Root.SetActive(visible);
                    if (visible)
                    {
                        float y0, y1;
                        RowSlot(slot, compact, out y0, out y1);
                        var rrt = row.Root.GetComponent<RectTransform>();
                        rrt.anchorMin = new Vector2(0.04f, y0);
                        rrt.anchorMax = new Vector2(0.96f, y1);
                        rrt.offsetMin = Vector2.zero;
                        rrt.offsetMax = Vector2.zero;
                    }
                }
                if (!visible) continue;
                slot++;
                int progress = svc.ProgressOf(def.Id);
                bool claimed = svc.IsClaimed(def.Id);
                bool claimable = svc.CanClaim(def.Id);
                // The task line carries the reward and the
                // progress count, so a row reads completely
                // without a second label.
                row.Progress.text = $"{def.Task}  •  {def.RewardText}  •  {progress}/{def.Target}";
                row.Claim.interactable = claimable;
                row.ClaimLabel.text = claimed ? "CLAIMED" : claimable ? "CLAIM" : $"{progress}/{def.Target}";
                var img = row.Claim.GetComponent<Image>();
                if (img != null)
                    img.color = claimable ? UIHelpers.Hex("#8A6D1F") : UIHelpers.Hex("#12161D");
                row.ClaimLabel.color = claimable || claimed
                    ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }
            // Bonus row: the slot after the last visible
            // quest. Locked until every available quest is
            // claimed, then gold like the others.
            if (_bonusRoot != null)
            {
                float by0, by1;
                RowSlot(slot, compact, out by0, out by1);
                var brt = _bonusRoot.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0.04f, by0);
                brt.anchorMax = new Vector2(0.96f, by1);
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                bool bonusClaimed = svc.BonusClaimed;
                bool bonusClaimable = svc.BonusClaimable;
                _bonusTask.text = "Claim every quest today.  •  "
                    + DirectivesService.BonusRewardText;
                _bonusClaim.interactable = bonusClaimable;
                _bonusLabel.text = bonusClaimed ? "CLAIMED" : bonusClaimable ? "CLAIM" : "LOCKED";
                var bimg = _bonusClaim.GetComponent<Image>();
                if (bimg != null)
                    bimg.color = bonusClaimable ? UIHelpers.Hex("#8A6D1F") : UIHelpers.Hex("#12161D");
                _bonusLabel.color = bonusClaimable || bonusClaimed
                    ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }
            if (_chipsText != null)
                _chipsText.text = $"Speedup chips:  5m × {_controller.State.SpeedupChips5}   •   15m × {_controller.State.SpeedupChips15}   —   spend them on a construction or research timer.";
        }

        public void Show()
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            Refresh();
        }

        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }
    }
}
