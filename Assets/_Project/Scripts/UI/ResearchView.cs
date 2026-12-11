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
        private Text _labText;
        private Text _activeText;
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
        private Image[] _detailPips;
        private GameController _controller;
        private static Sprite _hexSprite;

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
            _labText = UIHelpers.LabelInRect(_root, "LabStatus", "", 24, Color.white,
                new Rect(0.04f, 0.84f, 0.96f, 0.90f), TextAnchor.MiddleCenter);
            _activeText = UIHelpers.LabelInRect(_root, "Active", "", 24, UIHelpers.Hex("#FFD166"),
                new Rect(0.04f, 0.78f, 0.96f, 0.84f), TextAnchor.MiddleCenter);

            string[] labels = { "Base", "Combat", "Expeditions" };
            _branchButtons = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                var branch = _branches[i];
                var btn = UIHelpers.Button(_root, labels[i] + "Tab", labels[i], 26,
                    UIHelpers.Hex("#1A2436"), Color.white);
                var rt = btn.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(i * 0.333f + 0.01f, 0.69f);
                rt.anchorMax = new Vector2((i + 1) * 0.333f - 0.01f, 0.77f);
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
                new Vector2(0.02f, 0.02f), new Vector2(0.635f, 0.67f), Vector2.zero, Vector2.zero);
        }

        private void BuildDetailPanel()
        {
            _detailPanel = UIHelpers.Panel(_root, "DetailPanel", UIHelpers.Hex("#1A2436"),
                new Vector2(0.65f, 0.02f), new Vector2(0.98f, 0.67f), Vector2.zero, Vector2.zero);
            _detailName = UIHelpers.LabelInRect(_detailPanel, "Name", "", 27, Color.white,
                new Rect(0.05f, 0.86f, 0.95f, 0.97f));
            _detailName.fontStyle = FontStyle.Bold;
            _detailLevel = UIHelpers.LabelInRect(_detailPanel, "Level", "", 21, UIHelpers.Hex("#9FD8FF"),
                new Rect(0.05f, 0.775f, 0.95f, 0.855f));
            _detailPips = new Image[ResearchCatalog.MaxResearchLevel];
            for (int i = 0; i < _detailPips.Length; i++)
            {
                var go = new GameObject("Pip" + i);
                go.transform.SetParent(_detailPanel.transform, false);
                var img = go.AddComponent<Image>();
                img.color = UIHelpers.Hex("#0F1724");
                var rt = go.GetComponent<RectTransform>();
                float minX = 0.05f + i * 0.105f;
                rt.anchorMin = new Vector2(minX, 0.725f);
                rt.anchorMax = new Vector2(minX + 0.085f, 0.76f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                _detailPips[i] = img;
            }
            _detailDesc = UIHelpers.LabelInRect(_detailPanel, "Desc", "", 20, UIHelpers.Hex("#D7E3EF"),
                new Rect(0.05f, 0.60f, 0.95f, 0.72f), TextAnchor.UpperLeft);
            _detailCurrent = UIHelpers.LabelInRect(_detailPanel, "Current", "", 20, Color.white,
                new Rect(0.05f, 0.505f, 0.95f, 0.585f));
            _detailNext = UIHelpers.LabelInRect(_detailPanel, "Next", "", 20, UIHelpers.Hex("#57D95E"),
                new Rect(0.05f, 0.415f, 0.95f, 0.495f));
            _detailCost = UIHelpers.LabelInRect(_detailPanel, "Cost", "", 20, UIHelpers.Hex("#FFD166"),
                new Rect(0.05f, 0.27f, 0.95f, 0.40f), TextAnchor.UpperLeft);
            _detailButton = UIHelpers.Button(_detailPanel, "DetailResearch", "RESEARCH", 24,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var brt = _detailButton.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.05f, 0.04f);
            brt.anchorMax = new Vector2(0.95f, 0.17f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _detailButton.onClick.AddListener(OnDetailResearchClicked);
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
            int labLevel = _controller.State.GetLevel(BuildingId.ResearchLab);
            _labText.text = labLevel == 0
                ? "Research Lab not built — build it on the Base tab first."
                : $"Research Lab level {labLevel}  •  Nexus {_controller.State.NexusLevel}";

            if (_controller.Research != null && _controller.Research.IsResearching)
            {
                var active = _controller.Research.ActiveDefinition;
                string name = active != null ? active.DisplayName : "Research";
                _activeText.text = $"Researching: {name} level {_controller.Research.ActiveTargetLevel} — {_controller.Research.RemainingText(DateTime.UtcNow)} left";
            }
            else
            {
                _activeText.text = "One research at a time. Cost is paid at start; the level applies when the timer finishes.";
            }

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
                    lineGo.transform.SetAsFirstSibling();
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

            var outer = AddHexImage(root, "HexOuter", 124, -4);
            var inner = AddHexImage(root, "HexInner", 106, -13);
            var glyph = UIHelpers.LabelInRect(root, "Glyph", Monogram(def.Id), 30, Color.white,
                new Rect(0.08f, 0.47f, 0.92f, 0.99f), TextAnchor.MiddleCenter);
            glyph.fontStyle = FontStyle.Bold;
            glyph.raycastTarget = false;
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
