using LunarDominion.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Development HUD / test menu. The whole HUD —
    /// toggle and panel alike — is only built in the Editor or a
    /// development build; a release build compiles Build() to a
    /// no-op, so none of it ships (release gating, Patrick
    /// 2026-12-01).</summary>
    public class DevHUDView : MonoBehaviour
    {
        private GameObject _root;
        private GameController _controller;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var safe = SafeArea.Get(canvas);
            var toggle = UIHelpers.Button(canvas.gameObject, "DevToggle", "DEV", 24,
                UIHelpers.Hex("#7A3B00"), Color.white);
            var trt = toggle.GetComponent<RectTransform>();
            // Under the username (Patrick 2026-11-30): the TopBar
            // strip is 140 units tall from the top edge (plus the
            // safe-area inset), so hang the toggle just below its
            // left end, clear of the SHOP/INBOX corner it used to
            // overlap at top-right.
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.offsetMin = new Vector2(10f + safe.Left, -(140f + safe.Top + 54f));
            trt.offsetMax = new Vector2(140f + safe.Left, -(140f + safe.Top + 6f));
            toggle.onClick.AddListener(() => _root.SetActive(!_root.activeSelf));
            _root = UIHelpers.Panel(canvas.gameObject, "DevHUD", UIHelpers.Hex("#222222"),
                new Vector2(0.05f, 0.55f), new Vector2(0.95f, 0.88f), Vector2.zero, Vector2.zero);
            var title = UIHelpers.LabelInRect(_root, "Title", "DEV — Test menu", 32, Color.white,
                new Rect(0.05f, 0.85f, 0.95f, 0.98f), TextAnchor.MiddleCenter);
            AddButton("Grant +1000 Biomass", 0.752f, () => _controller.GrantResources(1000, 0, 0));
            AddButton("Grant +1000 Alloy", 0.664f, () => _controller.GrantResources(0, 1000, 0));
            AddButton("Grant +1000 Helium-3", 0.576f, () => _controller.GrantResources(0, 0, 1000));
            AddButton("Grant +1000 Energy", 0.488f, () => _controller.GrantEnergy(1000));
            // Grant speedups (2026-12-15, Patrick): fresh
            // test accounts hold no chips, so construction
            // and research timers can't be chip-tested
            // without a DEV grant. +10 of each kind.
            AddButton("Grant speedups: +10 x5 MIN, +10 x15 MIN (DEV)", 0.400f,
                () => { _controller.Speedup.Grant(10, 10); _controller.SaveGame(); });
            // Complete research now (2026-11-27, Patrick's request):
            // skip the active research's timer. The cost was paid
            // when the research started — this never makes it free.
            AddButton("Complete research now (DEV)", 0.312f,
                () => { _controller.Research.CompleteActiveNow(); _controller.SaveGame(); });
            // Reset Boss (2026-11-10; ladder 2026-11-10): reset the boss
            // ladder to Level 1 so it can be re-tested from the start.
            AddButton("Reset Boss (ladder to Lv 1)", 0.224f, () => _controller.ResetBoss());
            AddButton("Reset save (new game)", 0.136f, () => { _controller.ResetGame(); _controller.SaveGame(); });
            AddButton("Save now", 0.048f, () => _controller.SaveGame());
            _root.SetActive(false);
#endif
        }

        private void AddButton(string label, float yMin, System.Action action)
        {
            var btn = UIHelpers.Button(_root, label, label, 26, UIHelpers.Hex("#3A3A3A"), Color.white);
            // Label fix (2026-11-29, Patrick's video): a button row
            // is ~9% of the panel height, so in a small Game view
            // (or a short screen) the 26px label is taller than its
            // rect and legacy Text with vertical Truncate culls it
            // entirely — the rows rendered as blank bars. Overflow
            // lets the label draw regardless of the row height.
            var txt = btn.GetComponentInChildren<Text>();
            if (txt != null) txt.verticalOverflow = VerticalWrapMode.Overflow;
            var rt = btn.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.05f, yMin);
            rt.anchorMax = new Vector2(0.95f, yMin + 0.078f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            btn.onClick.AddListener(() => { action(); _controller.NotifyChanged(); });
        }
    }
}
