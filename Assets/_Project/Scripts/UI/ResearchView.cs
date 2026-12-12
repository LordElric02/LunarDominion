using System;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Research;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Research screen, tech-tree layout (Patrick picked the
    /// large-landscape tree design 2026-12-10, replacing the row list):
    /// branch tabs on top, the branch's prerequisite chain drawn as
    /// flat hexagon nodes with connector lines on the left, and the
    /// selected node's detail panel on the right with the RESEARCH
    /// button. Display only: it asks ResearchService for
    /// status/cost/reason and shows the answer. The active timer
    /// counts down once a second via OnStateChanged, which
    /// GameController fires on its production tick. Hexagons are a
    /// runtime-generated white sprite tinted per node state, so the
    /// screen needs no art files; painted node icons can replace the
    /// monogram glyphs later without touching the layout.</summary>
    public class ResearchView : MonoBehaviour
    {
        private class NodeView
        {
            public GameObject Root;
            public ResearchDefinition Def;
            public Image Outer;
            public Image Inner;
            public Image Glow;
            public Image Art;
            public Text Glyph;
            public Text NameText;
            public Text LvText;
            public Image[] Pips;
            public Vector2 Pos;
        }

        private class LineView
        {
            public Image Img;
            public NodeView From;
            public NodeView To;
        }

        private GameObject _root;
        private GameObject _treeRoot;
        private GameObject _detailPanel;
        private Button[] _branchButtons;
        private ResearchBranch[] _branches = { ResearchBranch.Base, ResearchBranch.Combat, ResearchBranch.Expeditions };
        private ResearchBranch _selected = ResearchBranch.Base;
        private ResearchId _selectedId = ResearchId.None;
        private List<NodeView> _nodes = new List<NodeView>();
        private List<LineView> _lines = new List<LineView>();
        private Text _detailName;
        private Text _detailLevel;
        private Text _detailDesc;
        private Text _detailCurrent;
        private Text _detailNext;
        private Text _detailCost;
        private Button _detailButton;
        // Speedup chip buttons (2026-12-12): they take the
        // detail button's row while a research is running —
        // in that state the RESEARCH button only ever shows
        // a disabled RESEARCHING, so the row is free.
        private Button _chip5Button;
        private Button _chip15Button;
        private Image[] _detailPips;
        private Image _detailArt;
        private Text _detailArtGlyph;
        private Dictionary<ResearchId, Sprite> _iconCache = new Dictionary<ResearchId, Sprite>();
        private GameController _controller;
        private static Sprite _hexSprite;
        private static Sprite _sheenSprite;
        private static Sprite _circuitSprite;

        public event Action OnBackToBaseClicked;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            var safe = SafeArea.Get(canvas);
            // 2026-11-09: panel bottom lowered to just above the
            // bottom nav (200 ref px above the bottom, 20 px above
            // the 180 px nav bar). The old 310 px bottom dated from
            // the quick-select row, removed 2026-11-06.
            _root = UIHelpers.Panel(canvas.gameObject, "ResearchPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 200 + safe.Bottom), new Vector2(-20, 920 - safe.Top));
            AddCircuitLayer(_root, 0.35f);
            UIHelpers.LabelInRect(_root, "Title", "RESEARCH", 36, Color.white,
                new Rect(0.04f, 0.90f, 0.96f, 0.98f), TextAnchor.MiddleCenter);
            // BACK to Base, same pattern as the Heroes/Army screens
            // (added 2026-12-10 at Patrick's request — Research was
            // the only main screen with no way out but the nav tabs).
            var backBtn = UIHelpers.Button(_root, "BackToBase", "BACK", 24,
                UIHelpers.Hex("#1A2436"), Color.white);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0.875f, 0.905f);
            backRt.anchorMax = new Vector2(0.97f, 0.975f);
            backRt.offsetMin = Vector2.zero;
            backRt.offsetMax = Vector2.zero;
            backBtn.onClick.AddListener(() => { if (OnBackToBaseClicked != null) OnBackToBaseClicked(); });

            string[] labels = { "Base", "Combat", "Expeditions" };
            _branchButtons = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                var branch = _branches[i];
                var btn = UIHelpers.Button(_root, labels[i] + "Tab", labels[i], 26,
                    UIHelpers.Hex("#1A2436"), Color.white);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(i * 0.333f + 0.01f, 0.80f);
                rt.anchorMax = new Vector2((i + 1) * 0.333f - 0.01f, 0.88f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                btn.onClick.AddListener(() => SelectBranch(branch));
                _branchButtons[i] = btn;
            }

            BuildTreeArea();
            BuildDetailPanel();
            BuildTree();
            _root.SetActive(false);
        }

        private void BuildTreeArea()
        {
            _treeRoot = UIHelpers.Panel(_root, "TreeArea", UIHelpers.Hex("#0F1724"),
                new Vector2(0.02f, 0.02f), new Vector2(0.635f, 0.78f), Vector2.zero, Vector2.zero);
            AddCircuitLayer(_treeRoot, 0.55f);
        }

        private void BuildDetailPanel()
        {
            _detailPanel = UIHelpers.Panel(_root, "DetailPanel", UIHelpers.Hex("#1A2436"),
                new Vector2(0.65f, 0.02f), new Vector2(0.98f, 0.78f), Vector2.zero, Vector2.zero);
            AddCircuitLayer(_detailPanel, 0.25f);

            // Art banner (2026-12-10 gloss pass): the selected
            // node's painted art, cover-filled into the banner by
            // an AspectRatioFitter under a rectangular mask, with a
            // sheen overlay. Falls back to a large monogram when no
            // art is installed for the node.
            var banner = UIHelpers.Panel(_detailPanel, "ArtBanner", UIHelpers.Hex("#0F1724"),
                new Vector2(0.05f, 0.66f), new Vector2(0.95f, 0.97f), Vector2.zero, Vector2.zero);
            var bannerMask = banner.AddComponent<Mask>();
            bannerMask.showMaskGraphic = true;
            var artGo = new GameObject("Art");
            artGo.transform.SetParent(banner.transform, false);
            _detailArt = artGo.AddComponent<Image>();
            _detailArt.raycastTarget = false;
            var artRt = artGo.GetComponent<RectTransform>();
            artRt.anchorMin = Vector2.zero;
            artRt.anchorMax = Vector2.one;
            artRt.offsetMin = Vector2.zero;
            artRt.offsetMax = Vector2.zero;
            var fitter = artGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 1f;
            AddSheen(banner, 0f);
            _detailArtGlyph = UIHelpers.LabelInRect(banner, "ArtGlyph", "", 54, UIHelpers.Hex("#3D5878"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _detailArtGlyph.fontStyle = FontStyle.Bold;
            _detailArtGlyph.raycastTarget = false;

            _detailName = UIHelpers.LabelInRect(_detailPanel, "Name", "", 27, Color.white,
                new Rect(0.05f, 0.565f, 0.95f, 0.65f));
            _detailName.fontStyle = FontStyle.Bold;
            _detailLevel = UIHelpers.LabelInRect(_detailPanel, "Level", "", 21, UIHelpers.Hex("#9FD8FF"),
                new Rect(0.05f, 0.50f, 0.95f, 0.555f));
            _detailPips = new Image[ResearchCatalog.MaxResearchLevel];
            for (int i = 0; i < _detailPips.Length; i++)
            {
                var go = new GameObject("Pip" + i);
                go.transform.SetParent(_detailPanel.transform, false);
                var img = go.AddComponent<Image>();
                img.color = UIHelpers.Hex("#0F1724");
                var rt = go.GetComponent<RectTransform>();
                float minX = 0.05f + i * 0.105f;
                rt.anchorMin = new Vector2(minX, 0.455f);
                rt.anchorMax = new Vector2(minX + 0.085f, 0.485f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                _detailPips[i] = img;
            }
            _detailDesc = UIHelpers.LabelInRect(_detailPanel, "Desc", "", 20, UIHelpers.Hex("#D7E3EF"),
                new Rect(0.05f, 0.365f, 0.95f, 0.45f), TextAnchor.UpperLeft);
            _detailCurrent = UIHelpers.LabelInRect(_detailPanel, "Current", "", 20, Color.white,
                new Rect(0.05f, 0.30f, 0.95f, 0.36f));
            _detailNext = UIHelpers.LabelInRect(_detailPanel, "Next", "", 20, UIHelpers.Hex("#57D95E"),
                new Rect(0.05f, 0.24f, 0.95f, 0.295f));
            _detailCost = UIHelpers.LabelInRect(_detailPanel, "Cost", "", 20, UIHelpers.Hex("#FFD166"),
                new Rect(0.05f, 0.155f, 0.95f, 0.235f), TextAnchor.UpperLeft);
            _detailButton = UIHelpers.Button(_detailPanel, "DetailResearch", "RESEARCH", 24,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var brt = _detailButton.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.05f, 0.03f);
            brt.anchorMax = new Vector2(0.95f, 0.135f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _detailButton.onClick.AddListener(OnDetailResearchClicked);
            AddSheen(_detailButton.gameObject, 0.45f);

            // Speedup chips (2026-12-12): two buttons sharing
            // the detail button's row, shown only while a
            // research is running (RefreshDetail swaps them).
            _chip5Button = UIHelpers.Button(_detailPanel, "Chip5", "-5 MIN", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var c5Rt = _chip5Button.GetComponent<RectTransform>();
            c5Rt.anchorMin = new Vector2(0.05f, 0.03f);
            c5Rt.anchorMax = new Vector2(0.49f, 0.135f);
            c5Rt.offsetMin = Vector2.zero;
            c5Rt.offsetMax = Vector2.zero;
            _chip5Button.onClick.AddListener(() => OnChipClicked(5));
            _chip15Button = UIHelpers.Button(_detailPanel, "Chip15", "-15 MIN", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var c15Rt = _chip15Button.GetComponent<RectTransform>();
            c15Rt.anchorMin = new Vector2(0.51f, 0.03f);
            c15Rt.anchorMax = new Vector2(0.95f, 0.135f);
            c15Rt.offsetMin = Vector2.zero;
            c15Rt.offsetMax = Vector2.zero;
            _chip15Button.onClick.AddListener(() => OnChipClicked(15));
            _chip5Button.gameObject.SetActive(false);
            _chip15Button.gameObject.SetActive(false);
        }

        private void OnChipClicked(int minutes)
        {
            if (_controller.Speedup == null) return;
            if (_controller.Speedup.UseOnResearch(minutes))
            {
                _controller.SaveGame();
            }
            _controller.NotifyChanged();
            Refresh();
        }

        // A soft white gradient sheen over the top of a surface
        // (gloss pass, 2026-12-10). bottomInset trims it to the
        // upper part of the surface. Never raycast-blocking.
        private static void AddSheen(GameObject parent, float bottomInset)
        {
            var go = new GameObject("Sheen");
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = GetSheenSprite();
            img.color = Color.white;
            img.raycastTarget = false;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, bottomInset);
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        // Vertical gradient sprite: clear at the bottom, a soft
        // white wash at the top. Drawn once, shared by every sheen.
        private static Sprite GetSheenSprite()
        {
            if (_sheenSprite != null) return _sheenSprite;
            const int h = 64;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                float a = t < 0.45f ? 0f : (t - 0.45f) / 0.55f * 0.30f;
                pixels[y] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            _sheenSprite = Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f), 100f);
            return _sheenSprite;
        }

        // Circuit-trace background layer (Patrick's request,
        // 2026-12-10, after the mockups' circuit backdrops): a
        // generated trace pattern stretched over the surface at
        // low alpha, always the bottom child, never raycast.
        // Public since 2026-12-12: the Quests panel layers the
        // same texture under its card.
        public static void AddCircuitLayer(GameObject parent, float alpha)
        {
            var go = new GameObject("CircuitBg");
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = GetCircuitSprite();
            img.color = new Color(1f, 1f, 1f, alpha);
            img.raycastTarget = false;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        // One shared circuit-board texture, drawn once with a
        // fixed seed: axis-aligned traces with joint dots and end
        // pads on transparency, dim steel blue so it reads as
        // texture under the content, not decoration over it.
        private static Sprite GetCircuitSprite()
        {
            if (_circuitSprite != null) return _circuitSprite;
            const int w = 1024;
            const int h = 512;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[w * h];
            var clear = new Color(0, 0, 0, 0);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;
            var trace = new Color(0.36f, 0.52f, 0.78f, 0.45f);
            var dot = new Color(0.45f, 0.65f, 0.95f, 0.6f);
            var rand = new System.Random(20261210);

            void SetPx(int x, int y, Color c)
            {
                if (x >= 0 && x < w && y >= 0 && y < h) pixels[y * w + x] = c;
            }
            void HLine(int x0, int x1, int y)
            {
                if (x0 > x1) { int t = x0; x0 = x1; x1 = t; }
                for (int x = x0; x <= x1; x++) { SetPx(x, y, trace); SetPx(x, y + 1, trace); }
            }
            void VLine(int x, int y0, int y1)
            {
                if (y0 > y1) { int t = y0; y0 = y1; y1 = t; }
                for (int y = y0; y <= y1; y++) { SetPx(x, y, trace); SetPx(x + 1, y, trace); }
            }
            void Disc(int cx, int cy, int r, Color c)
            {
                for (int y = cy - r; y <= cy + r; y++)
                {
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        int dx = x - cx;
                        int dy = y - cy;
                        if (dx * dx + dy * dy <= r * r) SetPx(x, y, c);
                    }
                }
            }
            void Pad(int cx, int cy)
            {
                for (int y = cy - 4; y <= cy + 4; y++)
                {
                    for (int x = cx - 4; x <= cx + 4; x++)
                    {
                        bool edge = x == cx - 4 || x == cx + 4 || y == cy - 4 || y == cy + 4;
                        if (edge) SetPx(x, y, dot);
                    }
                }
            }

            for (int i = 0; i < 42; i++)
            {
                int x = rand.Next(20, w - 20);
                int y = rand.Next(20, h - 20);
                int segments = 2 + rand.Next(4);
                bool horizontal = rand.Next(2) == 0;
                Disc(x, y, 3, dot);
                for (int s = 0; s < segments; s++)
                {
                    int len = 40 + rand.Next(180);
                    if (horizontal)
                    {
                        int nx = x + (rand.Next(2) == 0 ? len : -len);
                        nx = Mathf.Clamp(nx, 8, w - 9);
                        HLine(x, nx, y);
                        x = nx;
                    }
                    else
                    {
                        int ny = y + (rand.Next(2) == 0 ? len : -len);
                        ny = Mathf.Clamp(ny, 8, h - 9);
                        VLine(x, y, ny);
                        y = ny;
                    }
                    Disc(x, y, 3, dot);
                    horizontal = !horizontal;
                }
                int cap = rand.Next(3);
                if (cap == 0) Disc(x, y, 5, dot);
                else if (cap == 1) Pad(x, y);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            _circuitSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _circuitSprite;
        }

        // Painted node art from Resources/Icons/Research/<Id>.png,
        // or null when none is installed (callers fall back to the
        // monogram). Loads as a Sprite when the import allows it,
        // otherwise wraps the Texture2D, so the art works either
        // way the PNG was imported.
        private Sprite LoadIconSprite(ResearchId id)
        {
            if (_iconCache.TryGetValue(id, out var cached)) return cached;
            string path = "Icons/Research/" + id.ToString();
            Sprite sprite = Resources.Load<Sprite>(path);
            if (sprite == null)
            {
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), 100f);
                }
            }
            _iconCache[id] = sprite;
            return sprite;
        }

        public bool IsShown => _root != null && _root.activeSelf;

        public void Show()
        {
            _root.SetActive(true);
            Canvas.ForceUpdateCanvases();
            Refresh();
        }

        public void Hide() { _root.SetActive(false); }

        public void SetVisible(bool visible)
        {
            if (visible) Show(); else Hide();
        }

        public void Refresh()
        {
            if (_root == null || !_root.activeSelf) return;
            // The Lab-status and active-research header lines were
            // removed 2026-12-10 at Patrick's direction (the content
            // area took their space); the active countdown still
            // shows in the detail panel when its node is selected.
            for (int i = 0; i < _branchButtons.Length; i++)
            {
                var img = _branchButtons[i].GetComponent<Image>();
                if (img != null) img.color = _branches[i] == _selected
                    ? UIHelpers.Hex("#2E7D32") : UIHelpers.Hex("#1A2436");
            }

            EnsureSelection();
            RefreshNodes();
            UpdateLines();
            RefreshDetail();
        }

        private void EnsureSelection()
        {
            var sel = FindNode(_selectedId);
            if (sel != null) return;
            NodeView fallback = null;
            foreach (var node in _nodes)
            {
                if (fallback == null) fallback = node;
                if (_controller.Research.GetLevel(node.Def.Id) < ResearchCatalog.MaxResearchLevel)
                {
                    _selectedId = node.Def.Id;
                    return;
                }
            }
            if (fallback != null) _selectedId = fallback.Def.Id;
        }

        private NodeView FindNode(ResearchId id)
        {
            foreach (var node in _nodes)
            {
                if (node.Def.Id == id) return node;
            }
            return null;
        }

        private void RefreshNodes()
        {
            foreach (var node in _nodes)
            {
                int level = _controller.Research.GetLevel(node.Def.Id);
                bool selected = node.Def.Id == _selectedId;
                bool researchingThis = _controller.Research.IsResearching
                    && _controller.Research.ActiveDefinition != null
                    && _controller.Research.ActiveDefinition.Id == node.Def.Id;
                bool prereqMet = node.Def.PrerequisiteId == ResearchId.None
                    || _controller.Research.GetLevel(node.Def.PrerequisiteId) >= node.Def.PrerequisiteLevel;

                if (selected) node.Outer.color = UIHelpers.Hex("#FFD166");
                else if (researchingThis) node.Outer.color = UIHelpers.Hex("#35C4B5");
                else if (level > 0) node.Outer.color = UIHelpers.Hex("#2E7D32");
                else if (prereqMet) node.Outer.color = UIHelpers.Hex("#5B84AE");
                else node.Outer.color = UIHelpers.Hex("#33465E");

                if (level > 0) node.Inner.color = UIHelpers.Hex("#1F4023");
                else if (researchingThis) node.Inner.color = UIHelpers.Hex("#173F3A");
                else if (prereqMet) node.Inner.color = UIHelpers.Hex("#1A2436");
                else node.Inner.color = UIHelpers.Hex("#131C2A");

                node.Glyph.color = prereqMet || level > 0 ? Color.white : UIHelpers.Hex("#7E93AB");
                if (node.Art != null)
                {
                    node.Art.color = prereqMet || level > 0
                        ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
                }
                if (node.Glow != null) node.Glow.gameObject.SetActive(selected);
                node.NameText.color = prereqMet || level > 0 ? Color.white : UIHelpers.Hex("#8FA6BD");
                node.LvText.text = researchingThis
                    ? "Researching"
                    : (level > 0 || prereqMet)
                        ? $"Lv {level}/{ResearchCatalog.MaxResearchLevel}"
                        : "Locked";
                node.LvText.color = researchingThis
                    ? UIHelpers.Hex("#35C4B5")
                    : UIHelpers.Hex("#9FD8FF");
                for (int i = 0; i < node.Pips.Length; i++)
                {
                    node.Pips[i].color = i < level
                        ? UIHelpers.Hex("#43A047") : UIHelpers.Hex("#0F1724");
                }
                float scale = selected ? 1.06f : 1f;
                node.Root.transform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void RefreshDetail()
        {
            var node = FindNode(_selectedId);
            if (node == null || _controller.Research == null) return;
            var def = node.Def;
            int level = _controller.Research.GetLevel(def.Id);
            var icon = LoadIconSprite(def.Id);
            _detailArt.sprite = icon;
            _detailArt.gameObject.SetActive(icon != null);
            _detailArtGlyph.text = Monogram(def.Id);
            _detailArtGlyph.gameObject.SetActive(icon == null);
            _detailName.text = def.DisplayName.ToUpperInvariant();
            _detailLevel.text = $"Level {level} / {ResearchCatalog.MaxResearchLevel}";
            for (int i = 0; i < _detailPips.Length; i++)
            {
                _detailPips[i].color = i < level
                    ? UIHelpers.Hex("#43A047") : UIHelpers.Hex("#0F1724");
            }
            _detailDesc.text = def.Description;
            _detailCurrent.text = "Current: " + EffectText(def, level);
            bool maxed = level >= ResearchCatalog.MaxResearchLevel;
            _detailNext.text = maxed
                ? "Max level reached."
                : "Next Level: " + EffectText(def, level + 1);
            _detailNext.color = maxed ? UIHelpers.Hex("#FFD166") : UIHelpers.Hex("#57D95E");

            bool researchingThis = _controller.Research.IsResearching
                && _controller.Research.ActiveDefinition != null
                && _controller.Research.ActiveDefinition.Id == def.Id;
            var status = _controller.Research.CheckResearch(def, out var cost, out var reason);
            var btnText = _detailButton.GetComponentInChildren<Text>();
            if (researchingThis)
            {
                _detailCost.text = $"Researching — {_controller.Research.RemainingText(DateTime.UtcNow)} left";
                UIHelpers.SetButtonEnabled(_detailButton, false);
                if (btnText != null) btnText.text = "RESEARCHING";
            }
            else if (status == ResearchStatus.CanResearch)
            {
                int minutes = ResearchService.TimerMinutesForLevel(level + 1);
                _detailCost.text = $"Cost: {CostText(cost)}  •  {minutes} min";
                UIHelpers.SetButtonEnabled(_detailButton, true);
                if (btnText != null) btnText.text = "RESEARCH";
            }
            else
            {
                _detailCost.text = $"{reason}  Cost: {CostText(cost)}";
                UIHelpers.SetButtonEnabled(_detailButton, false);
                if (btnText != null) btnText.text = maxed ? "MAX" : "RESEARCH";
            }

            // Speedup chips (2026-12-12): while ANY research
            // runs, the chip buttons take the button row (the
            // RESEARCH button is disabled in every branch
            // then); the chips apply to the active research,
            // whichever node is selected.
            bool researching = _controller.Research.IsResearching;
            if (_chip5Button != null && _chip15Button != null)
            {
                _chip5Button.gameObject.SetActive(researching);
                _chip15Button.gameObject.SetActive(researching);
                _detailButton.gameObject.SetActive(!researching);
                if (researching)
                {
                    var speedup = _controller.Speedup;
                    int chips5 = speedup != null ? speedup.Chips5 : 0;
                    int chips15 = speedup != null ? speedup.Chips15 : 0;
                    var l5 = _chip5Button.GetComponentInChildren<Text>();
                    if (l5 != null) l5.text = $"-5 MIN (x{chips5})";
                    UIHelpers.SetButtonEnabled(_chip5Button, chips5 > 0);
                    var l15 = _chip15Button.GetComponentInChildren<Text>();
                    if (l15 != null) l15.text = $"-15 MIN (x{chips15})";
                    UIHelpers.SetButtonEnabled(_chip15Button, chips15 > 0);
                }
            }
        }

        // "Current/Next Level" effect line for a node at a given
        // level, from the definition's real per-level value. The
        // Flawless bonus is a total (25% base + per-level), the rest
        // are plain cumulative percents.
        private static string EffectText(ResearchDefinition def, int level)
        {
            int pct = Mathf.RoundToInt(def.EffectPerLevel * level * 100f);
            if (def.Effect == ResearchEffect.FlawlessBonus)
            {
                return $"{EffectLabel(def.Effect)} {25 + pct}%";
            }
            return $"+{pct}% {EffectLabel(def.Effect)}";
        }

        private static string EffectLabel(ResearchEffect effect)
        {
            switch (effect)
            {
                case ResearchEffect.ProductionBiomass: return "Biomass Production";
                case ResearchEffect.ProductionAlloy: return "Alloy Production";
                case ResearchEffect.ProductionHelium: return "Helium-3 Production";
                case ResearchEffect.StorageCap: return "Storage Cap";
                case ResearchEffect.InfantryStats: return "Infantry HP & ATK";
                case ResearchEffect.RangedStats: return "Ranged HP & ATK";
                case ResearchEffect.MechanizedStats: return "Mechanized HP & DEF";
                case ResearchEffect.ExpeditionReward: return "Expedition Rewards";
                case ResearchEffect.ExpeditionXp: return "Expedition XP Pool";
                case ResearchEffect.FlawlessBonus: return "Flawless XP Bonus";
                default: return "";
            }
        }

        private static string CostText(ResourceCost cost)
        {
            var parts = new List<string>();
            if (cost.Biomass > 0) parts.Add($"{cost.Biomass} Biomass");
            if (cost.Alloy > 0) parts.Add($"{cost.Alloy} Alloy");
            if (cost.Helium3 > 0) parts.Add($"{cost.Helium3} Helium-3");
            return parts.Count > 0 ? string.Join(", ", parts) : "Free";
        }

        private void SelectBranch(ResearchBranch branch)
        {
            _selected = branch;
            _selectedId = ResearchId.None;
            BuildTree();
            Refresh();
        }

        // Rebuilds the node chain for the selected branch. Chain
        // order is definition-id order (the catalog builds each
        // branch as a single prerequisite chain). Node positions are
        // fractions of the tree area, a gentle zigzag down the chain.
        private void BuildTree()
        {
            foreach (var node in _nodes)
            {
                if (node.Root != null) Destroy(node.Root);
            }
            _nodes.Clear();
            foreach (var line in _lines)
            {
                if (line.Img != null) Destroy(line.Img.gameObject);
            }
            _lines.Clear();
            if (_treeRoot == null) return;

            var defs = new List<ResearchDefinition>();
            foreach (var def in _controller.ResearchDefinitions)
            {
                if (def != null && def.Branch == _selected) defs.Add(def);
            }
            defs.Sort((a, b) => ((int)a.Id).CompareTo((int)b.Id));

            Vector2[] spots = defs.Count == 4
                ? new[] { new Vector2(0.14f, 0.60f), new Vector2(0.38f, 0.38f), new Vector2(0.62f, 0.60f), new Vector2(0.86f, 0.38f) }
                : defs.Count == 3
                    ? new[] { new Vector2(0.17f, 0.58f), new Vector2(0.50f, 0.38f), new Vector2(0.83f, 0.58f) }
                    : new Vector2[0];
            if (spots.Length == 0)
            {
                spots = new Vector2[defs.Count];
                for (int i = 0; i < defs.Count; i++)
                {
                    float fx = defs.Count == 1 ? 0.5f : 0.12f + 0.76f * i / (defs.Count - 1);
                    spots[i] = new Vector2(fx, (i % 2 == 0) ? 0.58f : 0.38f);
                }
            }

            // Lines first, so the nodes draw above them.
            var byId = new Dictionary<ResearchId, NodeView>();
            for (int i = 0; i < defs.Count; i++)
            {
                var node = BuildNode(defs[i], spots[i]);
                _nodes.Add(node);
                byId[node.Def.Id] = node;
            }
            foreach (var node in _nodes)
            {
                if (node.Def.PrerequisiteId != ResearchId.None
                    && byId.TryGetValue(node.Def.PrerequisiteId, out var from))
                {
                    var lineGo = new GameObject("Link");
                    lineGo.transform.SetParent(_treeRoot.transform, false);
                    // Sibling 1: above the circuit background layer
                    // (child 0), below the nodes.
                    lineGo.transform.SetSiblingIndex(1);
                    var img = lineGo.AddComponent<Image>();
                    img.color = UIHelpers.Hex("#33465E");
                    img.raycastTarget = false;
                    var rt = lineGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    _lines.Add(new LineView { Img = img, From = from, To = node });
                }
            }
            EnsureSelection();
        }

        private NodeView BuildNode(ResearchDefinition def, Vector2 pos)
        {
            var root = new GameObject(def.DisplayName + "Node");
            root.transform.SetParent(_treeRoot.transform, false);
            var rt = root.AddComponent<RectTransform>();
            rt.anchorMin = pos;
            rt.anchorMax = pos;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(190, 250);
            rt.anchoredPosition = Vector2.zero;

            var glow = AddHexImage(root, "HexGlow", 152, 10);
            glow.color = new Color(1f, 0.82f, 0.4f, 0.35f);
            glow.raycastTarget = false;
            glow.gameObject.SetActive(false);
            var outer = AddHexImage(root, "HexOuter", 124, -4);
            var inner = AddHexImage(root, "HexInner", 106, -13);

            // Painted art inside the hex (gloss pass, 2026-12-10):
            // a hex-masked square showing the node's icon art, or
            // hidden so the monogram glyph shows instead.
            var icon = LoadIconSprite(def.Id);
            var artMaskGo = new GameObject("ArtMask");
            artMaskGo.transform.SetParent(root.transform, false);
            var artMaskRt = artMaskGo.AddComponent<RectTransform>();
            artMaskRt.anchorMin = new Vector2(0.5f, 1f);
            artMaskRt.anchorMax = new Vector2(0.5f, 1f);
            artMaskRt.pivot = new Vector2(0.5f, 1f);
            artMaskRt.sizeDelta = new Vector2(102, 102);
            artMaskRt.anchoredPosition = new Vector2(0, -15);
            var artMaskImg = artMaskGo.AddComponent<Image>();
            artMaskImg.sprite = GetHexSprite();
            artMaskImg.color = Color.white;
            artMaskImg.raycastTarget = false;
            var artMask = artMaskGo.AddComponent<Mask>();
            artMask.showMaskGraphic = false;
            var artGo = new GameObject("Art");
            artGo.transform.SetParent(artMaskGo.transform, false);
            var art = artGo.AddComponent<Image>();
            art.sprite = icon;
            art.raycastTarget = false;
            var artRt = artGo.GetComponent<RectTransform>();
            artRt.anchorMin = Vector2.zero;
            artRt.anchorMax = Vector2.one;
            artRt.offsetMin = Vector2.zero;
            artRt.offsetMax = Vector2.zero;
            artMaskGo.SetActive(icon != null);

            var glyph = UIHelpers.LabelInRect(root, "Glyph", Monogram(def.Id), 30, Color.white,
                new Rect(0.08f, 0.47f, 0.92f, 0.99f), TextAnchor.MiddleCenter);
            glyph.fontStyle = FontStyle.Bold;
            glyph.raycastTarget = false;
            glyph.gameObject.SetActive(icon == null);
            var name = UIHelpers.LabelInRect(root, "Name", def.DisplayName, 21, Color.white,
                new Rect(0f, 0.20f, 1f, 0.47f), TextAnchor.MiddleCenter);
            name.raycastTarget = false;
            var lv = UIHelpers.LabelInRect(root, "Lv", "", 19, UIHelpers.Hex("#9FD8FF"),
                new Rect(0f, 0.10f, 1f, 0.21f), TextAnchor.MiddleCenter);
            lv.raycastTarget = false;

            var pips = new Image[ResearchCatalog.MaxResearchLevel];
            for (int i = 0; i < pips.Length; i++)
            {
                var go = new GameObject("Pip" + i);
                go.transform.SetParent(root.transform, false);
                var img = go.AddComponent<Image>();
                img.color = UIHelpers.Hex("#0F1724");
                img.raycastTarget = false;
                var prt = go.GetComponent<RectTransform>();
                prt.anchorMin = new Vector2(0.5f, 0f);
                prt.anchorMax = new Vector2(0.5f, 0f);
                prt.pivot = new Vector2(0.5f, 0f);
                prt.sizeDelta = new Vector2(20, 7);
                prt.anchoredPosition = new Vector2((i - 2) * 26, 8);
                pips[i] = img;
            }

            var btn = root.AddComponent<Button>();
            btn.targetGraphic = outer;
            var nodeDef = def;
            btn.onClick.AddListener(() => OnNodeClicked(nodeDef));

            return new NodeView
            {
                Root = root,
                Def = def,
                Outer = outer,
                Inner = inner,
                Glow = glow,
                Art = art,
                Glyph = glyph,
                NameText = name,
                LvText = lv,
                Pips = pips,
                Pos = pos
            };
        }

        private static Image AddHexImage(GameObject parent, string name, float size, float topOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = GetHexSprite();
            img.color = Color.white;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2(0, topOffset);
            return img;
        }

        // One shared white pointy-top hexagon sprite, drawn once.
        // Two tinted copies (outer larger, inner smaller) give each
        // node its state-colored ring without any art files.
        private static Sprite GetHexSprite()
        {
            if (_hexSprite != null) return _hexSprite;
            const int size = 200;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            var verts = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float ang = (90f + i * 60f) * Mathf.Deg2Rad;
                verts[i] = new Vector2(size * 0.5f + Mathf.Cos(ang) * 97f,
                    size * 0.5f + Mathf.Sin(ang) * 97f);
            }
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[y * size + x] = InsideConvex(verts, new Vector2(x + 0.5f, y + 0.5f))
                        ? Color.white : new Color(0, 0, 0, 0);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            _hexSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _hexSprite;
        }

        private static bool InsideConvex(Vector2[] verts, Vector2 p)
        {
            int sign = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                var a = verts[i];
                var b = verts[(i + 1) % verts.Length];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (cross == 0f) continue;
                int s = cross > 0f ? 1 : -1;
                if (sign == 0) sign = s;
                else if (s != sign) return false;
            }
            return true;
        }

        // Positions the connector lines between node hex centers.
        // Runs from Refresh (once a second while the screen is up),
        // so it also self-corrects after any layout change. The +59
        // lifts both endpoints from the node root's center to its
        // hex center (hex sits at the top of the 250 px node root).
        private void UpdateLines()
        {
            if (_treeRoot == null || _lines.Count == 0) return;
            var treeRt = _treeRoot.GetComponent<RectTransform>();
            float w = treeRt.rect.width;
            float h = treeRt.rect.height;
            if (w <= 0f || h <= 0f) return;
            foreach (var line in _lines)
            {
                var a = new Vector2((line.From.Pos.x - 0.5f) * w, (line.From.Pos.y - 0.5f) * h + 59f);
                var b = new Vector2((line.To.Pos.x - 0.5f) * w, (line.To.Pos.y - 0.5f) * h + 59f);
                var mid = (a + b) * 0.5f;
                var delta = b - a;
                var rt = line.Img.GetComponent<RectTransform>();
                rt.anchoredPosition = mid;
                rt.sizeDelta = new Vector2(delta.magnitude, 7);
                rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                int prereqLevel = _controller.Research != null
                    ? _controller.Research.GetLevel(line.To.Def.PrerequisiteId) : 0;
                line.Img.color = prereqLevel >= line.To.Def.PrerequisiteLevel
                    ? UIHelpers.Hex("#43A047") : UIHelpers.Hex("#33465E");
            }
        }

        private static string Monogram(ResearchId id)
        {
            switch (id)
            {
                case ResearchId.HydroponicsEfficiency: return "HY";
                case ResearchId.AlloyRefining: return "AL";
                case ResearchId.HeliumExtraction: return "HE";
                case ResearchId.DeepStorage: return "DS";
                case ResearchId.InfantryTactics: return "IT";
                case ResearchId.RangedOptics: return "RO";
                case ResearchId.MechanizedPlating: return "MP";
                case ResearchId.SalvageProtocols: return "SP";
                case ResearchId.CombatTraining: return "CT";
                case ResearchId.FlawlessDrills: return "FD";
                default: return "?";
            }
        }

        private void OnNodeClicked(ResearchDefinition def)
        {
            _selectedId = def.Id;
            Refresh();
        }

        private void OnDetailResearchClicked()
        {
            var node = FindNode(_selectedId);
            if (node == null) return;
            if (_controller.Research.StartResearch(node.Def, out _))
            {
                _controller.SaveGame();
            }
            _controller.NotifyChanged();
            Refresh();
        }
    }
}
