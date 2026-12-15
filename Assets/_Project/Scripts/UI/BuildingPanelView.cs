using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Progression;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Building selection panel. Display only: it asks
    /// ProgressionService for status/cost/reason and shows the answer.
    /// The Upgrade button is disabled with a reason whenever it cannot be used.
    /// Hospital (2026-11-09): when the Hospital is selected and injured
    /// units are waiting, the info/status area is replaced by the injured
    /// list — one row per injured unit (name, level, heal cost) with a
    /// Heal button that restores it to the army via HospitalService.</summary>
    public class BuildingPanelView : MonoBehaviour
    {
        private class InjuredRow
        {
            public GameObject Root;
            public OwnedUnit Unit;
            public Text Label;
            public Button HealButton;
        }

        // Barracks recruitment (2026-11-10 redesign): one row per
        // regular unit this building recruits, with a Recruit button.
        // Heroes are NOT here — they live in the Heroes tab.
        private class RecruitRow
        {
            public GameObject Root;
            public UnitDefinition Def;
            public Text NameText;
            public Text StatsText;
            public Text OwnedText;
            public Text CostText;
            public Button RecruitButton;
            public Button PromoteButton;
        }

        private GameObject _root;
        private Text _nameText;
        private Text _levelText;
        private Text _infoText;
        private Text _statusText;
        private Button _upgradeButton;
        private Text _upgradeLabel;
        private GameObject _medallionGo;
        private RawImage _medallionImg;
        private GameController _controller;
        private BuildingDefinition _current;

        // Hospital injured list (hidden unless the Hospital is selected
        // and injured units are waiting). Replaces the info/status area.
        private GameObject _injuredRoot;
        private Text _injuredTitle;
        private GameObject _injuredContent;
        private readonly List<InjuredRow> _injuredRows = new List<InjuredRow>();
        private GameObject _healAllRow;
        private string _healFeedback = "";

        // Barracks recruitment list (hidden unless a barracks building
        // is selected). Replaces the info/status area, like the
        // Hospital list does — a building is one or the other, never
        // both, so the two sections never compete for the space.
        private GameObject _recruitRoot;
        private Text _recruitTitle;
        private GameObject _recruitContent;
        private readonly List<RecruitRow> _recruitRows = new List<RecruitRow>();

        // Construction section (2026-12-12): shown when the
        // SELECTED building is the one under construction —
        // the remaining time and the speedup chip buttons.
        // Occupies the info/status area like the two lists.
        private GameObject _constructionRoot;
        private Image _gaugeFill;
        private Text _gaugeNumber;
        private Text _gaugeTime;
        private float _gaugeTick;
        private static Sprite _gaugeRingSprite;
        private Button _chip5Button;
        private Button _chip15Button;

        // Cost chips (2026-12-14, Patrick — building panel
        // spruce, mockup A): the upgrade cost as three icon
        // chips in their own band under the level line
        // (y 0.505-0.60), replacing the cost text that rode
        // the level line's second row. The band sits above
        // the info/status area, so the chips stay visible
        // while the recruit / injured / construction
        // sections own the space below — the same reason
        // the cost moved onto the level line in 2026-11.
        // A chip's amount turns red when the player is
        // short of that resource. The chevron beside the
        // level line shows only when its texture is
        // installed, and the level text shifts right for it.
        private GameObject _chipsRoot;
        private readonly Text[] _chipTexts = new Text[3];
        private readonly bool[] _chipHasIcon = new bool[3];
        private float _levelTextMinX = 0.04f;
        private GameObject _chevronGo;
        private GameObject _trackRoot;
        private Text _trackCurrentNum;
        private Text _trackNextNum;
        private Text _costCaption;
        private static Sprite _discSprite;
        private static Sprite _ringSprite;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            var safe = SafeArea.Get(canvas);
            // 2026-11-06 landscape: right-side panel instead of a bottom
            // sheet, so it never covers the base. Anchored to the right
            // third of the screen (left edge at 0.68 sits at NDC x 0.36,
            // clear of the Nova building's on-screen right edge at
            // 0.33), from above the quick-select row to just below the
            // top bar. The name label stops at 0.53 so long names wrap
            // instead of running under the Upgrade button.
            _root = UIHelpers.Panel(canvas.gameObject, "BuildingPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0.68f, 0), new Vector2(1, 0), new Vector2(20, 320 + safe.Bottom), new Vector2(-20 - safe.Right, 920 - safe.Top));
            _nameText = UIHelpers.LabelInRect(_root, "Name", "Select a building", 36, Color.white,
                new Rect(0.04f, 0.72f, 0.53f, 0.98f));
            _levelText = UIHelpers.LabelInRect(_root, "Level", "", 30, Color.white,
                new Rect(0.04f, 0.50f, 0.96f, 0.72f));
            _infoText = UIHelpers.LabelInRect(_root, "Info", "", 26, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.04f, 0.28f, 0.96f, 0.50f));
            _statusText = UIHelpers.LabelInRect(_root, "Status", "", 24, UIHelpers.Hex("#FFD166"),
                new Rect(0.04f, 0.08f, 0.96f, 0.28f));

            // Upgrade button (2026-12-14, Patrick — mockup
            // C's shape): a compact rounded pill under the
            // title instead of the old tall block. The pill
            // shape is a generated white stadium sprite
            // tinted by the button colour; SetButtonEnabled
            // only fades alpha, so the shape holds in every
            // state.
            _upgradeButton = UIHelpers.Button(_root, "UpgradeBtn", "Upgrade", 28,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var rt = _upgradeButton.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.60f, 0.75f);
            rt.anchorMax = new Vector2(0.96f, 0.855f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var upImg = _upgradeButton.GetComponent<Image>();
            if (upImg != null) upImg.sprite = PillSprite();
            _upgradeButton.onClick.AddListener(OnUpgradeClicked);

            // Building medallion (built hidden; Refresh
            // shows it for buildings whose portrait art is
            // installed — see Refresh).
            _medallionGo = new GameObject("BuildingMedallion");
            _medallionGo.transform.SetParent(_root.transform, false);
            var medRt = _medallionGo.AddComponent<RectTransform>();
            medRt.anchorMin = new Vector2(0.03f, 0.71f);
            medRt.anchorMax = new Vector2(0.292f, 0.978f);
            medRt.offsetMin = Vector2.zero;
            medRt.offsetMax = Vector2.zero;
            _medallionImg = _medallionGo.AddComponent<RawImage>();
            _medallionImg.raycastTarget = false;
            _medallionGo.SetActive(false);

            BuildInjuredSection();
            BuildRecruitSection();
            BuildConstructionSection();
            BuildCostChips();
            BuildLevelTrack();
            _root.SetActive(false);
        }

        // Construction section (2026-12-14, Patrick —
        // mockup B, ring gauge): a ring that fills as the
        // upgrade runs, the target level big in its
        // centre, the remaining time under it, and the
        // two speedup chip buttons stacked at the right
        // with clock icons. Replaces the old yellow
        // status text.
        private void BuildConstructionSection()
        {
            _constructionRoot = new GameObject("ConstructionSection");
            _constructionRoot.transform.SetParent(_root.transform, false);
            var rootRt = _constructionRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.04f, 0.08f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // Gauge: kept square by an AspectRatioFitter
            // inside its box, so the ring stays round at
            // any panel size.
            var gaugeGo = new GameObject("UpgradeGauge");
            gaugeGo.transform.SetParent(_constructionRoot.transform, false);
            var gRt = gaugeGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 0.20f);
            gRt.anchorMax = new Vector2(0.34f, 1f);
            gRt.offsetMin = Vector2.zero;
            gRt.offsetMax = Vector2.zero;
            var fitter = gaugeGo.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;

            var trackGo = new GameObject("GaugeTrack");
            trackGo.transform.SetParent(gaugeGo.transform, false);
            var tRt = trackGo.AddComponent<RectTransform>();
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = Vector2.zero;
            var track = trackGo.AddComponent<Image>();
            track.sprite = GaugeRingSprite();
            track.color = UIHelpers.Hex("#14405A");
            track.raycastTarget = false;

            var fillGo = new GameObject("GaugeFill");
            fillGo.transform.SetParent(gaugeGo.transform, false);
            var fRt = fillGo.AddComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero;
            fRt.anchorMax = Vector2.one;
            fRt.offsetMin = Vector2.zero;
            fRt.offsetMax = Vector2.zero;
            _gaugeFill = fillGo.AddComponent<Image>();
            _gaugeFill.sprite = GaugeRingSprite();
            _gaugeFill.color = UIHelpers.Hex("#37C8F0");
            _gaugeFill.type = Image.Type.Filled;
            _gaugeFill.fillMethod = Image.FillMethod.Radial360;
            _gaugeFill.fillOrigin = 2; // start at the top
            _gaugeFill.fillClockwise = true;
            _gaugeFill.fillAmount = 0f;
            _gaugeFill.raycastTarget = false;

            var caption = UIHelpers.LabelInRect(gaugeGo, "GaugeCaption", "UPGRADING", 13,
                UIHelpers.Hex("#37C8F0"), new Rect(0.10f, 0.62f, 0.90f, 0.76f),
                TextAnchor.MiddleCenter);
            caption.fontStyle = FontStyle.Bold;
            _gaugeNumber = UIHelpers.LabelInRect(gaugeGo, "GaugeNumber", "", 54,
                Color.white, new Rect(0.08f, 0.14f, 0.92f, 0.64f),
                TextAnchor.MiddleCenter);
            _gaugeNumber.fontStyle = FontStyle.Bold;

            _gaugeTime = UIHelpers.LabelInRect(_constructionRoot, "GaugeTime", "", 20,
                Color.white, new Rect(0f, 0.01f, 0.34f, 0.16f),
                TextAnchor.MiddleCenter);
            _gaugeTime.fontStyle = FontStyle.Bold;

            _chip5Button = UIHelpers.Button(_constructionRoot, "Chip5Btn", "-5 MIN", 24,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var c5Rt = _chip5Button.GetComponent<RectTransform>();
            c5Rt.anchorMin = new Vector2(0.38f, 0.53f);
            c5Rt.anchorMax = new Vector2(0.99f, 0.92f);
            c5Rt.offsetMin = Vector2.zero;
            c5Rt.offsetMax = Vector2.zero;
            _chip5Button.onClick.AddListener(() => OnChipClicked(5));
            AddClockIcon(_chip5Button);

            _chip15Button = UIHelpers.Button(_constructionRoot, "Chip15Btn", "-15 MIN", 24,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var c15Rt = _chip15Button.GetComponent<RectTransform>();
            c15Rt.anchorMin = new Vector2(0.38f, 0.08f);
            c15Rt.anchorMax = new Vector2(0.99f, 0.47f);
            c15Rt.offsetMin = Vector2.zero;
            c15Rt.offsetMax = Vector2.zero;
            _chip15Button.onClick.AddListener(() => OnChipClicked(15));
            AddClockIcon(_chip15Button);

            _constructionRoot.SetActive(false);
        }

        // Clock icon at a chip button's left, when the
        // art is installed (Textures/ClockIcon); the
        // label shifts right to clear it. Without the
        // art the buttons keep their centred labels.
        private static void AddClockIcon(Button button)
        {
            var tex = Resources.Load<Texture2D>("Textures/ClockIcon");
            if (tex == null) return;
            var go = new GameObject("ClockIcon");
            go.transform.SetParent(button.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(36f, 36f);
            rt.anchoredPosition = new Vector2(32f, 0f);
            var raw = go.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            var label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                var lrt = label.GetComponent<RectTransform>();
                lrt.offsetMin = new Vector2(56f, 0f);
            }
        }

        // Thicker ring for the construction gauge (the
        // level track's ring is thinner): alpha peaks on
        // a circle inset from the edge, fading both ways.
        private static Sprite GaugeRingSprite()
        {
            if (_gaugeRingSprite != null) return _gaugeRingSprite;
            int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    float a = Mathf.Clamp(1f - Mathf.Abs(d - (c - 8f)) / 7f, 0f, 1f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _gaugeRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _gaugeRingSprite;
        }

        // While the construction section is on screen,
        // refresh it once a second so the gauge ring and
        // the remaining time count down live (a plain
        // Refresh only paints them when the panel opens
        // or the state changes).
        private void Update()
        {
            if (_constructionRoot == null || !_constructionRoot.activeInHierarchy) return;
            _gaugeTick += Time.deltaTime;
            if (_gaugeTick < 1f) return;
            _gaugeTick = 0f;
            RefreshConstructionSection(true);
        }

        // Rounded pill sprite for the Upgrade button: a
        // white stadium shape generated once and tinted
        // by the button's Image colour. Stretching it
        // horizontally only lengthens the middle, which
        // is exactly the pill look at any width.
        private static Sprite _pillSprite;

        private static Sprite PillSprite()
        {
            if (_pillSprite != null) return _pillSprite;
            int w = 128, h = 64, r = 30;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float cx = Mathf.Clamp(x, r, w - 1 - r);
                    float cy = Mathf.Clamp(y, r, h - 1 - r);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    byte a = (byte)Mathf.Clamp((r - d + 0.5f) * 255f, 0f, 255f);
                    pixels[y * w + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _pillSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            return _pillSprite;
        }

        // Level track + cost caption (2026-12-14,
        // Patrick — the reference header layout): the
        // current level in a filled cyan disc, a big
        // double chevron (the UpgradeChevron art, larger),
        // the next level in an outlined cyan ring, and an
        // "UPGRADE COST" caption over the chips. Built
        // hidden; Refresh shows the track in place of the
        // level text line whenever the cost chips show.
        private void BuildLevelTrack()
        {
            _trackRoot = new GameObject("LevelTrack");
            _trackRoot.transform.SetParent(_root.transform, false);
            var trt = _trackRoot.AddComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.04f, 0.622f);
            trt.anchorMax = new Vector2(0.96f, 0.712f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            _trackCurrentNum = BuildDisc(new Vector2(29f, 0f), true);
            _trackNextNum = BuildDisc(new Vector2(165f, 0f), false);

            var chevGo = new GameObject("TrackChevron");
            chevGo.transform.SetParent(_trackRoot.transform, false);
            var crt = chevGo.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 0.5f);
            crt.anchorMax = new Vector2(0f, 0.5f);
            crt.sizeDelta = new Vector2(50f, 50f);
            crt.anchoredPosition = new Vector2(97f, 0f);
            // Patrick (2026-12-14): the chevron between
            // the discs is rotated 90 degrees, so it
            // points down toward the cost row instead of
            // across. A square rect keeps the rotated
            // footprint inside the track band.
            crt.rotation = Quaternion.Euler(0f, 0f, -90f);
            var chevTex = Resources.Load<Texture2D>("Textures/UpgradeChevron");
            if (chevTex != null)
            {
                var raw = chevGo.AddComponent<RawImage>();
                raw.texture = chevTex;
                raw.raycastTarget = false;
            }
            else
            {
                var t = chevGo.AddComponent<Text>();
                t.font = UIHelpers.DefaultFont;
                t.text = "»";
                t.fontSize = 44;
                t.fontStyle = FontStyle.Bold;
                t.color = UIHelpers.Hex("#37C8F0");
                t.alignment = TextAnchor.MiddleCenter;
            }
            _trackRoot.SetActive(false);

            _costCaption = UIHelpers.LabelInRect(_root, "CostCaption", "UPGRADE COST", 15,
                UIHelpers.Hex("#7E97AD"), new Rect(0.04f, 0.595f, 0.96f, 0.632f),
                TextAnchor.MiddleCenter);
            _costCaption.gameObject.SetActive(false);
        }

        private Text BuildDisc(Vector2 center, bool filled)
        {
            var go = new GameObject(filled ? "DiscCurrent" : "DiscNext");
            go.transform.SetParent(_trackRoot.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(58f, 58f);
            rt.anchoredPosition = center;
            var img = go.AddComponent<Image>();
            img.sprite = filled ? DiscSprite() : RingSprite();
            img.color = UIHelpers.Hex("#37C8F0");
            img.raycastTarget = false;
            var num = UIHelpers.LabelInRect(go, "Num", "", 27,
                filled ? UIHelpers.Hex("#06283D") : UIHelpers.Hex("#37C8F0"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            num.fontStyle = FontStyle.Bold;
            return num;
        }

        // Soft-edged white disc (tinted cyan for the
        // current level), generated once — the TopBar
        // badge pattern.
        private static Sprite DiscSprite()
        {
            if (_discSprite != null) return _discSprite;
            int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float r = size * 0.5f - 1f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(r, r));
                    byte a = (byte)Mathf.Clamp((r - d) * 255f, 0f, 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _discSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _discSprite;
        }

        // White ring (tinted cyan for the next level):
        // alpha peaks on a circle a few units in from
        // the edge and fades both ways, so the centre
        // stays transparent.
        private static Sprite RingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                    float a = Mathf.Clamp(1f - Mathf.Abs(d - (c - 4f)) / 3f, 0f, 1f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }

        // Cost chips band + level-line chevron (mockup A).
        // The chips reuse the TopBar's resource icons; a
        // missing texture just leaves the chip text-only,
        // and a missing chevron leaves the level text at
        // its original left edge — a code-only pull is safe.
        private void BuildCostChips()
        {
            var chevronTex = Resources.Load<Texture2D>("Textures/UpgradeChevron");
            if (chevronTex != null)
            {
                var chevGo = new GameObject("UpgradeChevron");
                _chevronGo = chevGo;
                chevGo.transform.SetParent(_root.transform, false);
                var chevRt = chevGo.AddComponent<RectTransform>();
                chevRt.anchorMin = new Vector2(0.04f, 0.628f);
                chevRt.anchorMax = new Vector2(0.115f, 0.708f);
                chevRt.offsetMin = Vector2.zero;
                chevRt.offsetMax = Vector2.zero;
                var chevImg = chevGo.AddComponent<RawImage>();
                chevImg.texture = chevronTex;
                chevImg.raycastTarget = false;
                _levelTextMinX = 0.125f;
            }

            _chipsRoot = new GameObject("CostChips");
            _chipsRoot.transform.SetParent(_root.transform, false);
            var chipsRt = _chipsRoot.AddComponent<RectTransform>();
            chipsRt.anchorMin = new Vector2(0f, 0.505f);
            chipsRt.anchorMax = new Vector2(1f, 0.60f);
            chipsRt.offsetMin = Vector2.zero;
            chipsRt.offsetMax = Vector2.zero;

            string[] icons = { "Textures/BiomassIcon", "Textures/AlloyIcon", "Textures/HeliumIcon" };
            for (int i = 0; i < 3; i++)
            {
                float x0 = 0.04f + i * 0.3067f;
                float x1 = x0 + 0.2933f;
                // Two-panel border: a cyan-tinted outer
                // panel with a dark inner panel inset by
                // 2 units reads as the mockup's thin
                // border without a border sprite.
                var outer = UIHelpers.Panel(_chipsRoot, "ChipBorder" + i,
                    new Color(0.16f, 0.55f, 0.75f, 0.85f),
                    new Vector2(x0, 0f), new Vector2(x1, 1f),
                    Vector2.zero, Vector2.zero);
                var outerImg = outer.GetComponent<Image>();
                if (outerImg != null) outerImg.raycastTarget = false;
                var inner = UIHelpers.Panel(outer, "Chip" + i, UIHelpers.Hex("#0D1626"),
                    Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                var innerImg = inner.GetComponent<Image>();
                if (innerImg != null) innerImg.raycastTarget = false;

                float textLeft = 0.06f;
                var tex = Resources.Load<Texture2D>(icons[i]);
                if (tex != null)
                {
                    _chipHasIcon[i] = true;
                    var iconGo = new GameObject("Icon");
                    iconGo.transform.SetParent(inner.transform, false);
                    var irt = iconGo.AddComponent<RectTransform>();
                    irt.anchorMin = new Vector2(0f, 0.5f);
                    irt.anchorMax = new Vector2(0f, 0.5f);
                    irt.sizeDelta = new Vector2(40f, 40f);
                    irt.anchoredPosition = new Vector2(28f, 0f);
                    var raw = iconGo.AddComponent<RawImage>();
                    raw.texture = tex;
                    raw.raycastTarget = false;
                    // The icon spans x 8-48 units; the
                    // amount starts past it (0.19 put the
                    // first digit behind the wider icons —
                    // "160 Alloy" read as "60 Alloy").
                    textLeft = 0.34f;
                }
                _chipTexts[i] = UIHelpers.LabelInRect(inner, "Amount", "", 22, Color.white,
                    new Rect(textLeft, 0.05f, 0.97f, 0.95f), TextAnchor.MiddleLeft);
                _chipTexts[i].raycastTarget = false;
                _chipTexts[i].horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            _chipsRoot.SetActive(false);
        }

        private void OnChipClicked(int minutes)
        {
            if (_controller.Speedup == null) return;
            if (_controller.Speedup.UseOnConstruction(minutes))
            {
                _controller.SaveGame();
            }
            _controller.NotifyChanged();
            Refresh();
        }

        // Hospital injured list: a title + a vertical ScrollRect (same
        // pattern as the HeroesView rows), occupying the info/status area
        // (y 0.08-0.50) when the Hospital is selected with injured units.
        private void BuildInjuredSection()
        {
            _injuredRoot = new GameObject("InjuredSection");
            _injuredRoot.transform.SetParent(_root.transform, false);
            var rootRt = _injuredRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.04f, 0.08f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _injuredTitle = UIHelpers.LabelInRect(_injuredRoot, "InjuredTitle",
                "INJURED — tap Heal to restore to the army", 24, UIHelpers.Hex("#FF6B6B"),
                new Rect(0f, 0.82f, 1f, 1f), TextAnchor.MiddleLeft);

            var scrollGo = new GameObject("InjuredScroll");
            scrollGo.transform.SetParent(_injuredRoot.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 0.82f);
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

            _injuredContent = new GameObject("Content");
            _injuredContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _injuredContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var layout = _injuredContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _injuredContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            scroll.content = contentRt;
            _injuredRoot.SetActive(false);
        }

        // Barracks recruitment list: a title + a vertical ScrollRect
        // (same pattern as the Hospital injured list), occupying the
        // info/status area (y 0.08-0.50) when a barracks building is
        // selected. One row per regular unit that building recruits.
        private void BuildRecruitSection()
        {
            _recruitRoot = new GameObject("RecruitSection");
            _recruitRoot.transform.SetParent(_root.transform, false);
            var rootRt = _recruitRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.04f, 0.08f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _recruitTitle = UIHelpers.LabelInRect(_recruitRoot, "RecruitTitle",
                "RECRUIT", 24, UIHelpers.Hex("#FFD166"),
                new Rect(0f, 0.82f, 1f, 1f), TextAnchor.MiddleLeft);

            var scrollGo = new GameObject("RecruitScroll");
            scrollGo.transform.SetParent(_recruitRoot.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 0.82f);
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

            _recruitContent = new GameObject("Content");
            _recruitContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _recruitContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var layout = _recruitContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _recruitContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            scroll.content = contentRt;
            _recruitRoot.SetActive(false);
        }

        // Tour lock (2026-12-13, Patrick): while any tour is
        // running, upgrades (level 1 and up) are paused — a
        // mid-tour Nexus upgrade drained the resources Tour 1's
        // recruit step needs, stranding the tour. First builds
        // (level 0) stay live: Tour 2's Lab beat is one.
        public System.Func<bool> UpgradesLockedProvider { get; set; }

        private bool UpgradesLockedByTour(int level)
        {
            return level >= 1 && UpgradesLockedProvider != null && UpgradesLockedProvider();
        }

        public void Show(BuildingDefinition def)
        {
            _current = def;
            _healFeedback = "";
            _root.SetActive(true);
            Refresh();
        }

        public void Hide()
        {
            _root.SetActive(false);
            _current = null;
        }

        public void Refresh()
        {
            if (_current == null || _root == null || !_root.activeSelf) return;
            int level = _controller.State.GetLevel(_current.Id);
            bool locked = level == 0;
            _nameText.text = _current.DisplayName;
            _infoText.text = _current.Description;

            // Building medallion (2026-12-14, Patrick —
            // mockup C's portrait): when this building's
            // medallion art is installed, the header
            // switches to the portrait layout — medallion
            // at the left, name right of it, above the
            // pill button. Buildings without art keep the
            // original header, so the panel stays correct
            // building by building as the art lands.
            // Art path: Textures/Buildings/<BuildingId>.
            var medTex = Resources.Load<Texture2D>("Textures/Buildings/" + _current.Id);
            bool hasMedallion = medTex != null;
            if (_medallionGo != null)
            {
                _medallionGo.SetActive(hasMedallion);
                if (hasMedallion && _medallionImg != null) _medallionImg.texture = medTex;
            }
            var nameRt = _nameText.GetComponent<RectTransform>();
            if (hasMedallion)
            {
                // Reference layout (2026-12-14, Patrick):
                // the name is right-aligned with the pill
                // button (same right edge, x 0.96) and set
                // in the button's own typography (28pt,
                // regular weight) so the pair reads as one
                // header unit.
                nameRt.anchorMin = new Vector2(0.325f, 0.865f);
                nameRt.anchorMax = new Vector2(0.96f, 0.98f);
                _nameText.fontSize = 28;
                _nameText.fontStyle = FontStyle.Normal;
                _nameText.alignment = TextAnchor.MiddleRight;
            }
            else
            {
                nameRt.anchorMin = new Vector2(0.04f, 0.72f);
                nameRt.anchorMax = new Vector2(0.53f, 0.98f);
                _nameText.fontSize = 36;
                _nameText.fontStyle = FontStyle.Normal;
                _nameText.alignment = TextAnchor.MiddleLeft;
            }
            nameRt.offsetMin = Vector2.zero;
            nameRt.offsetMax = Vector2.zero;

            var status = _controller.Progression.CheckUpgrade(_current, out var cost, out var reason);
            // Construction (2026-12-12): an upgrade on a timer
            // changes what this panel says — the level line
            // carries the countdown for the building being
            // built, and the Upgrade button stays shut while
            // ANY build runs (one at a time).
            var construction = _controller.Construction;
            bool busy = construction != null && construction.IsConstructing;
            bool thisBuilding = busy && construction.ActiveBuilding == _current.Id;
            // Upgrade cost (2026-11-16, Patrick): the status
            // text below also carries the cost, but it is
            // hidden whenever the recruit or injured list is
            // showing — which is exactly the barracks and the
            // Hospital — so the cost was invisible for the
            // buildings he upgrades most. It therefore rides
            // the always-visible level area, read straight
            // from Economy (not CheckUpgrade's out cost,
            // which is unset on the Nexus-gate branch).
            // Since 2026-12-14 it renders as the icon chips
            // in the band under the level line (mockup A);
            // the chips block below fills them in.
            if (locked)
            {
                _levelText.text = "Locked";
            }
            else if (thisBuilding)
            {
                _levelText.text = $"Level {level} — upgrading to {construction.ActiveTargetLevel}\n{construction.RemainingText(System.DateTime.UtcNow)} remaining";
            }
            else if (status == UpgradeStatus.MaxLevel)
            {
                _levelText.text = $"Level {level} — max level";
            }
            else
            {
                _levelText.text = $"Level {level}  →  Level {level + 1}";
            }
            if (locked)
            {
                _statusText.text = reason;
            }
            else if (status == UpgradeStatus.MaxLevel)
            {
                _statusText.text = "Max level reached.";
            }
            else
            {
                _statusText.text = $"{reason}  Cost: {cost.Biomass} Biomass, {cost.Alloy} Alloy, {cost.Helium3} Helium-3.";
                if (_current.BaseProductionPerHour > 0f)
                {
                    float rate = _controller.Economy.ProductionPerHour(_current, level);
                    _statusText.text += $"  Produces {rate:0} / hour at current level.";
                }
            }
            if (busy && !locked)
            {
                if (thisBuilding)
                {
                    _statusText.text = $"Under construction — {construction.RemainingText(System.DateTime.UtcNow)} left. The building keeps working at level {level}.";
                }
                else
                {
                    var other = _controller.BuildingDefinitions.Find(d => d.Id == construction.ActiveBuilding);
                    string otherName = other != null ? other.DisplayName : "Another building";
                    _statusText.text = $"Construction in progress: {otherName} to level {construction.ActiveTargetLevel} ({construction.RemainingText(System.DateTime.UtcNow)} left). One build at a time.";
                }
            }
            // Cost chips + level band (2026-12-14): while
            // the chips show, the level track (disc »
            // ring, reference layout) takes the band with
            // the UPGRADE COST caption over the chips, and
            // the level text line hides. During this
            // building's construction the countdown needs
            // the text line, so the text takes the full
            // band and the chips/track hide (the price is
            // already paid). Max level has no next cost —
            // the chips and track hide there too.
            var levelRt = _levelText.GetComponent<RectTransform>();
            bool showChips = !thisBuilding && status != UpgradeStatus.MaxLevel;
            if (showChips)
            {
                var chipCost = _controller.Economy.UpgradeCost(_current, level + 1);
                int[] amounts = { chipCost.Biomass, chipCost.Alloy, chipCost.Helium3 };
                int[] have = { _controller.State.Biomass, _controller.State.Alloy, _controller.State.Helium3 };
                string[] names = { "Biomass", "Alloy", "Helium-3" };
                for (int i = 0; i < 3; i++)
                {
                    if (_chipTexts[i] == null) continue;
                    // With the icon installed the chip
                    // carries the amount only — the icon
                    // is the name (the TopBar chips' rule),
                    // and amount + name at this width hid
                    // the amount's first digit behind the
                    // icon. The status line below still
                    // spells the full cost out in words.
                    _chipTexts[i].text = _chipHasIcon[i]
                        ? $"{amounts[i]}"
                        : $"{amounts[i]} {names[i]}";
                    _chipTexts[i].color = have[i] >= amounts[i] ? Color.white : UIHelpers.Hex("#FF6B6B");
                }
                _levelText.gameObject.SetActive(false);
                if (_chevronGo != null) _chevronGo.SetActive(false);
                if (_trackRoot != null)
                {
                    _trackRoot.SetActive(true);
                    var trt = _trackRoot.GetComponent<RectTransform>();
                    trt.anchorMin = new Vector2(hasMedallion ? 0.33f : 0.04f, 0.622f);
                    trt.anchorMax = new Vector2(0.96f, 0.712f);
                    trt.offsetMin = Vector2.zero;
                    trt.offsetMax = Vector2.zero;
                    if (_trackCurrentNum != null) _trackCurrentNum.text = $"{level}";
                    if (_trackNextNum != null) _trackNextNum.text = $"{level + 1}";
                }
                if (_costCaption != null) _costCaption.gameObject.SetActive(true);
            }
            else
            {
                _levelText.gameObject.SetActive(true);
                if (_chevronGo != null) _chevronGo.SetActive(true);
                if (_trackRoot != null) _trackRoot.SetActive(false);
                if (_costCaption != null) _costCaption.gameObject.SetActive(false);
                levelRt.anchorMin = new Vector2(_levelTextMinX, 0.50f);
                levelRt.anchorMax = new Vector2(0.96f, 0.72f);
            }
            levelRt.offsetMin = Vector2.zero;
            levelRt.offsetMax = Vector2.zero;
            if (_chipsRoot != null) _chipsRoot.SetActive(showChips);
            bool tourLocked = UpgradesLockedByTour(level);
            if (tourLocked && !busy)
            {
                _statusText.text = "Upgrades are paused during the tour — they open up again when it ends.";
            }
            bool canUpgrade = status == UpgradeStatus.CanUpgrade && !busy && !tourLocked;
            UIHelpers.SetButtonEnabled(_upgradeButton, canUpgrade);
            var label = _upgradeButton.GetComponentInChildren<Text>();
            if (label != null) label.text = locked ? "Build" : "Upgrade";

            RefreshInjuredSection();
            RefreshRecruitSection();
            RefreshConstructionSection(thisBuilding);
            // The info/status texts show only when neither the injured
            // list nor the recruit list occupies their area.
            bool listShowing = (_injuredRoot != null && _injuredRoot.activeSelf)
                || (_recruitRoot != null && _recruitRoot.activeSelf)
                || (_constructionRoot != null && _constructionRoot.activeSelf);
            _infoText.gameObject.SetActive(!listShowing);
            _statusText.gameObject.SetActive(!listShowing);
        }

        // Construction section (2026-12-12): visible only
        // when the selected building is the one on the
        // timer. The chip buttons carry their counts and
        // grey out at zero.
        private void RefreshConstructionSection(bool thisBuilding)
        {
            if (_constructionRoot == null) return;
            _constructionRoot.SetActive(thisBuilding);
            if (!thisBuilding) return;
            // The timer takes the info area over the recruit
            // and injured lists: while this building is being
            // built, its countdown and chips are what the
            // player came for.
            if (_recruitRoot != null) _recruitRoot.SetActive(false);
            if (_injuredRoot != null) _injuredRoot.SetActive(false);
            var construction = _controller.Construction;
            var nowUtc = System.DateTime.UtcNow;
            if (_gaugeNumber != null) _gaugeNumber.text = $"{construction.ActiveTargetLevel}";
            if (_gaugeTime != null) _gaugeTime.text = $"{construction.RemainingText(nowUtc)} LEFT";
            if (_gaugeFill != null)
            {
                // Progress = elapsed share of the full
                // timer (1 minute x target level). A
                // speedup chip moves the finish earlier,
                // so the ring jumps forward with it.
                double total = ConstructionService.TimerMinutesForLevel(construction.ActiveTargetLevel) * 60.0;
                double remaining = construction.RemainingSeconds(nowUtc);
                float progress = total > 0 ? (float)(1.0 - remaining / total) : 1f;
                _gaugeFill.fillAmount = Mathf.Clamp01(progress);
            }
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

        // Barracks only: show the recruitment list (one row per regular
        // unit this building recruits). Heroes are NOT listed here —
        // they live in the Heroes tab. The list occupies the info/status
        // area, like the Hospital injured list does.
        private void RefreshRecruitSection()
        {
            bool isBarracks = _current != null
                && (_current.Id == BuildingId.MarineFoundry
                    || _current.Id == BuildingId.NovaArsenal
                    || _current.Id == BuildingId.AegisMotorPool);
            _recruitRoot.SetActive(isBarracks);
            if (!isBarracks)
            {
                foreach (var row in _recruitRows) row.Root.SetActive(false);
                return;
            }

            _recruitTitle.text = $"RECRUIT — {_current.DisplayName}";

            // Rebuild the rows to match the current building. The list
            // is small (3 units per barracks), so a full rebuild is cheap.
            foreach (var row in _recruitRows) Object.Destroy(row.Root);
            _recruitRows.Clear();
            var units = new List<UnitDefinition>();
            foreach (var def in _controller.UnitDefinitions)
            {
                if (def != null && !def.IsHero && def.BarracksBuilding == _current.Id) units.Add(def);
            }
            units.Sort((a, b) => a.Tier.CompareTo(b.Tier));

            // Promotion target (2026-11-23, Patrick): the highest
            // tier this barracks has unlocked. Every lower tier's
            // row offers promotion straight to it — at Aegis 25-27
            // that is T4, so T1-T3 all promote to T4; at barracks
            // 30 it is T6, and T1-T5 all promote to T6.
            int barracksLevel = _controller.State.GetLevel(_current.Id);
            UnitDefinition maxDef = null;
            foreach (var u in units)
            {
                if (RecruitmentService.RequiredBarracksLevel(u.Tier) <= barracksLevel) maxDef = u;
            }

            foreach (var def in units)
            {
                var row = new RecruitRow { Def = def };
                row.Root = new GameObject(def.DisplayName + "Row");
                row.Root.transform.SetParent(_recruitContent.transform, false);
                var rowRt = row.Root.AddComponent<RectTransform>();
                rowRt.anchorMin = Vector2.zero;
                rowRt.anchorMax = Vector2.one;
                bool promotable = maxDef != null && def.Tier < maxDef.Tier;
                var le = row.Root.AddComponent<LayoutElement>();
                // Promotable rows are taller: they carry a Promote
                // button under the Recruit button (2026-11-23).
                le.preferredHeight = promotable ? 150 : 118;
                le.minHeight = le.preferredHeight;
                var rowBg = row.Root.AddComponent<Image>();
                rowBg.color = UIHelpers.Hex("#1A2436");

                row.NameText = UIHelpers.LabelInRect(row.Root, "Name",
                    $"{def.DisplayName} — Tier {def.Tier}", 26, Color.white,
                    new Rect(0.03f, 0.66f, 0.66f, 0.98f), TextAnchor.MiddleLeft);
                row.StatsText = UIHelpers.LabelInRect(row.Root, "Stats", "", 22, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.03f, 0.38f, 0.66f, 0.66f), TextAnchor.MiddleLeft);
                // Owned sits as a caption UNDER the Recruit button:
                // the one patch of row space no text line can grow
                // into. (LabelInRect's Rect is anchor corners —
                // minX, minY, maxX, maxY — not x/y/width/height.)
                row.OwnedText = UIHelpers.LabelInRect(row.Root, "Owned", "", 20, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.68f, 0.02f, 0.97f, 0.28f), TextAnchor.MiddleCenter);
                row.CostText = UIHelpers.LabelInRect(row.Root, "Cost", "", 20, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.03f, 0.03f, 0.66f, 0.38f), TextAnchor.MiddleLeft);

                row.RecruitButton = UIHelpers.Button(row.Root, "RecruitBtn", "Recruit", 24,
                    UIHelpers.Hex("#2E7D32"), Color.white);
                var btnRt = row.RecruitButton.GetComponent<RectTransform>();
                if (promotable)
                {
                    btnRt.anchorMin = new Vector2(0.68f, 0.56f);
                    btnRt.anchorMax = new Vector2(0.97f, 0.90f);
                }
                else
                {
                    btnRt.anchorMin = new Vector2(0.68f, 0.30f);
                    btnRt.anchorMax = new Vector2(0.97f, 0.88f);
                }
                btnRt.offsetMin = Vector2.zero;
                btnRt.offsetMax = Vector2.zero;
                var captured = def;
                row.RecruitButton.onClick.AddListener(() => OnRecruitClicked(captured));

                // Promotion (2026-11-23, Patrick): on every row
                // below the highest unlocked tier, a Promote button
                // under Recruit upgrades the best owned unit OF
                // THIS ROW'S TIER straight to that highest tier,
                // at the difference in recruit costs (stepping
                // tier by tier would total the same). The label
                // names the target tier and the price (or the
                // short blocker); the full reason logic lives in
                // RecruitmentService.CheckPromote, like Recruit.
                if (promotable)
                {
                    var fromDef = def;
                    var toDef = maxDef;
                    row.PromoteButton = UIHelpers.Button(row.Root, "PromoteBtn", "Promote", 20,
                        UIHelpers.Hex("#8D6E00"), Color.white);
                    var pRt = row.PromoteButton.GetComponent<RectTransform>();
                    pRt.anchorMin = new Vector2(0.68f, 0.30f);
                    pRt.anchorMax = new Vector2(0.97f, 0.54f);
                    pRt.offsetMin = Vector2.zero;
                    pRt.offsetMax = Vector2.zero;
                    var capturedFrom = fromDef;
                    var capturedTo = toDef;
                    row.PromoteButton.onClick.AddListener(() => OnPromoteClicked(capturedFrom, capturedTo));
                    var pStatus = _controller.Recruitment.CheckPromote(fromDef, toDef,
                        out _, out var pCost, out _);
                    string pLabel = $"Promote → T{toDef.Tier}";
                    pLabel += "\n" + (pStatus == PromoteStatus.CanPromote
                        ? CostText(pCost)
                        : pStatus == PromoteStatus.NoCandidate ? "None owned"
                        : pStatus == PromoteStatus.InsufficientResources ? "Can't afford"
                        : "Locked");
                    var pText = row.PromoteButton.GetComponentInChildren<Text>();
                    if (pText != null) pText.text = pLabel;
                    UIHelpers.SetButtonEnabled(row.PromoteButton, pStatus == PromoteStatus.CanPromote);
                }

                int owned = _controller.Recruitment.CountOwned(def.Id);
                // Owned gets its own label under the Recruit
                // button (2026-11-20, Patrick): appended to the
                // stats string it overflowed the label's width and
                // clipped off at the bullet — the same failure the
                // cost line had on 2026-11-16 — so the count never
                // showed even though it was always computed. The
                // stats string is single-spaced for width margin
                // (the top tiers' four-digit numbers are the
                // longest strings the label ever holds).
                row.StatsText.text = $"HP {def.BaseHealth} ATK {def.BaseAttack} DEF {def.BaseDefense}";
                row.OwnedText.text = $"Owned: {owned}";
                var status = _controller.Recruitment.CheckRecruit(def, out var cost, out var reason);
                // Cost on its own line (2026-11-16, Patrick): it
                // used to be appended to the name line, where the
                // label's width clipped it off — the name + tier +
                // bullet filled the line and the price never
                // showed. When the unit cannot be recruited, the
                // line carries the reason instead (amber), like
                // the Heroes rows do with their cost line.
                row.CostText.text = status == RecruitStatus.CanRecruit
                    ? $"Cost: {CostText(cost)}"
                    : reason;
                row.CostText.color = status == RecruitStatus.CanRecruit
                    ? UIHelpers.Hex("#C0C8D0")
                    : UIHelpers.Hex("#FFD166");
                UIHelpers.SetButtonEnabled(row.RecruitButton, status == RecruitStatus.CanRecruit);
                _recruitRows.Add(row);
            }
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

        private void OnPromoteClicked(UnitDefinition fromDef, UnitDefinition toDef)
        {
            if (_controller.Recruitment.TryPromote(fromDef, toDef, out _))
            {
                _controller.SaveGame();
            }
            _controller.NotifyChanged();
            Refresh();
        }

        // Hospital only: show the injured list when injured units are
        // waiting. The info/status texts are hidden while EITHER the
        // injured list or the recruit list is shown (handled in
        // Refresh, after both sections are refreshed).
        private void RefreshInjuredSection()
        {
            bool isHospital = _current != null && _current.Id == BuildingId.Hospital;
            bool hasInjured = isHospital && _controller.Hospital != null && _controller.Hospital.HasInjured;
            _injuredRoot.SetActive(hasInjured);
            if (!hasInjured)
            {
                foreach (var row in _injuredRows) row.Root.SetActive(false);
                return;
            }

            _injuredTitle.text = string.IsNullOrEmpty(_healFeedback)
                ? $"INJURED ({_controller.State.Injured.Count}) — tap Heal to restore to the army"
                : _healFeedback;

            // Rebuild the rows to match the current injured list. The
            // list can be long now (80-man armies), but a full rebuild
            // per refresh is still cheap.
            foreach (var row in _injuredRows) Object.Destroy(row.Root);
            _injuredRows.Clear();
            // Mass heal (Patrick 2026-11-16): a Heal All row on top of
            // the list — one tap heals everyone the current resources
            // cover, in list order, skipping any it cannot afford.
            if (_healAllRow != null) Object.Destroy(_healAllRow);
            _healAllRow = new GameObject("HealAllRow");
            _healAllRow.transform.SetParent(_injuredContent.transform, false);
            var haRt = _healAllRow.AddComponent<RectTransform>();
            haRt.anchorMin = Vector2.zero;
            haRt.anchorMax = Vector2.one;
            var haLe = _healAllRow.AddComponent<LayoutElement>();
            haLe.preferredHeight = 64;
            haLe.minHeight = 64;
            var haBg = _healAllRow.AddComponent<Image>();
            haBg.color = UIHelpers.Hex("#1A2436");
            var totalCost = _controller.Hospital.TotalHealCost();
            var healAllBtn = UIHelpers.Button(_healAllRow, "HealAllBtn",
                $"HEAL ALL ({_controller.State.Injured.Count}) — {CostText(totalCost)}", 26,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var habRt = healAllBtn.GetComponent<RectTransform>();
            habRt.anchorMin = new Vector2(0.03f, 0.10f);
            habRt.anchorMax = new Vector2(0.97f, 0.90f);
            habRt.offsetMin = Vector2.zero;
            habRt.offsetMax = Vector2.zero;
            healAllBtn.onClick.AddListener(() => OnHealAllClicked());
            bool anyAffordable = false;
            foreach (var unit in _controller.State.Injured)
            {
                if (_controller.Economy.CanAfford(_controller.Hospital.HealCost(unit)))
                {
                    anyAffordable = true;
                    break;
                }
            }
            UIHelpers.SetButtonEnabled(healAllBtn,
                anyAffordable && _controller.State.GetLevel(BuildingId.Hospital) > 0);
            foreach (var unit in _controller.State.Injured)
            {
                var def = _controller.UnitDefinitions.Find(u => u.Id == unit.Id);
                string name = def != null ? def.DisplayName : unit.Id.ToString();
                var healCost = _controller.Hospital.HealCost(unit);
                string costText = CostText(healCost);
                var row = new InjuredRow { Unit = unit };
                row.Root = new GameObject("InjuredRow");
                row.Root.transform.SetParent(_injuredContent.transform, false);
                var rowRt = row.Root.AddComponent<RectTransform>();
                rowRt.anchorMin = Vector2.zero;
                rowRt.anchorMax = Vector2.one;
                var le = row.Root.AddComponent<LayoutElement>();
                le.preferredHeight = 64;
                le.minHeight = 64;
                var rowBg = row.Root.AddComponent<Image>();
                rowBg.color = UIHelpers.Hex("#1A2436");

                row.Label = UIHelpers.LabelInRect(row.Root, "Label",
                    $"{name}  Lv {unit.Level}  •  Heal: {costText}", 24, Color.white,
                    new Rect(0.03f, 0.05f, 0.68f, 0.95f), TextAnchor.MiddleLeft);

                row.HealButton = UIHelpers.Button(row.Root, "HealBtn", "Heal", 26,
                    UIHelpers.Hex("#2E7D32"), Color.white);
                var btnRt = row.HealButton.GetComponent<RectTransform>();
                btnRt.anchorMin = new Vector2(0.70f, 0.10f);
                btnRt.anchorMax = new Vector2(0.97f, 0.90f);
                btnRt.offsetMin = Vector2.zero;
                btnRt.offsetMax = Vector2.zero;
                var captured = unit;
                row.HealButton.onClick.AddListener(() => OnHealClicked(captured));
                // Disable the Heal button when the player cannot afford it.
                UIHelpers.SetButtonEnabled(row.HealButton,
                    _controller.Economy.CanAfford(healCost) && _controller.State.GetLevel(BuildingId.Hospital) > 0);
                _injuredRows.Add(row);
            }
        }

        private static string CostText(ResourceCost cost)
        {
            var parts = new List<string>();
            if (cost.Biomass > 0) parts.Add($"{cost.Biomass}B");
            if (cost.Alloy > 0) parts.Add($"{cost.Alloy}A");
            if (cost.Helium3 > 0) parts.Add($"{cost.Helium3}H");
            return parts.Count == 0 ? "Free" : string.Join(" + ", parts);
        }

        private void OnHealClicked(OwnedUnit unit)
        {
            if (_controller.Hospital == null) return;
            if (_controller.Hospital.TryHeal(unit, out var reason))
            {
                _healFeedback = reason;
                _controller.SaveGame();
            }
            else
            {
                _healFeedback = reason;
            }
            _controller.NotifyChanged();
            Refresh();
        }

        private void OnHealAllClicked()
        {
            if (_controller.Hospital == null) return;
            int healed = _controller.Hospital.HealAllAffordable(out var summary);
            _healFeedback = summary;
            if (healed > 0) _controller.SaveGame();
            _controller.NotifyChanged();
            Refresh();
        }

        private void OnUpgradeClicked()
        {
            if (_current == null) return;
            if (UpgradesLockedByTour(_controller.State.GetLevel(_current.Id)))
            {
                _statusText.text = "Upgrades are paused during the tour — they open up again when it ends.";
                return;
            }
            // First builds stay instant (2026-12-12): Tour 2's
            // Lab beat completes on the Lab reaching level 1,
            // and a timer there would stall the tour. Upgrades
            // start a construction timer instead — paid now,
            // the level lands when the timer finishes.
            bool ok;
            string reason;
            if (_controller.State.GetLevel(_current.Id) <= 0)
            {
                ok = _controller.Progression.TryUpgrade(_current, out reason);
            }
            else
            {
                ok = _controller.Construction.StartConstruction(_current, out reason);
            }
            if (ok)
            {
                _controller.SaveGame();
            }
            _statusText.text = reason;
            _controller.NotifyChanged();
            Refresh();
        }
    }
}
