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
        private Text _levelLineText;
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
        private readonly Image[] _chipBorders = new Image[3];
        private Text _subtitleText;
        private GameObject _statusBanner;
        private GameObject _overviewRoot;
        private readonly Text[] _overviewLevelTexts = new Text[8];
        private static readonly BuildingId[] OverviewIds =
        {
            BuildingId.MarineFoundry, BuildingId.NovaArsenal, BuildingId.AegisMotorPool,
            BuildingId.HydroponicsDome, BuildingId.AlloyExtractor, BuildingId.HeliumHarvester,
            BuildingId.ResearchLab, BuildingId.Hospital
        };
        private GameObject _trackRoot;
        private Text _trackCurrentNum;
        private Text _trackNextNum;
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
            BuildFrame();
            // Header (2026-12-14 redesign, Patrick's
            // reference card): the building name centred
            // in caps at the top, its tagline under it,
            // the description beside the medallion, and
            // the status line in a gold banner at the
            // bottom of the panel.
            _nameText = UIHelpers.LabelInRect(_root, "Name", "Select a building", 30, Color.white,
                new Rect(0.04f, 0.918f, 0.96f, 0.972f), TextAnchor.MiddleCenter);
            _nameText.fontStyle = FontStyle.Bold;
            _subtitleText = UIHelpers.LabelInRect(_root, "Subtitle", "", 13, UIHelpers.Hex("#7E97AD"),
                new Rect(0.04f, 0.878f, 0.96f, 0.914f), TextAnchor.MiddleCenter);
            _levelText = UIHelpers.LabelInRect(_root, "Level", "", 22, Color.white,
                new Rect(0.04f, 0.512f, 0.96f, 0.598f), TextAnchor.MiddleCenter);
            _infoText = UIHelpers.LabelInRect(_root, "Info", "", 20, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.415f, 0.605f, 0.96f, 0.87f));
            // Explicit level line (2026-12-15, Patrick):
            // the track's discs imply the level, but the
            // panel should also STATE it — "Level n of 30"
            // under the description, in every state.
            _levelLineText = UIHelpers.LabelInRect(_root, "LevelLine", "", 16, UIHelpers.Hex("#9FD8FF"),
                new Rect(0.415f, 0.612f, 0.96f, 0.655f), TextAnchor.MiddleLeft);
            _statusBanner = UIHelpers.Panel(_root, "StatusBanner", UIHelpers.Hex("#D9A62E"),
                new Vector2(0.04f, 0.024f), new Vector2(0.96f, 0.104f), Vector2.zero, Vector2.zero);
            var bannerImg = _statusBanner.GetComponent<Image>();
            if (bannerImg != null)
            {
                bannerImg.raycastTarget = false;
                // Chamfered frame like the reference
                // card's bottom bar (Patrick 2026-12-15):
                // clipped corners and a rim, 9-sliced so
                // the corners keep their shape.
                bannerImg.sprite = BannerSprite();
                bannerImg.type = Image.Type.Sliced;
            }
            _statusText = UIHelpers.LabelInRect(_root, "Status", "", 18, UIHelpers.Hex("#120D04"),
                new Rect(0.055f, 0.024f, 0.945f, 0.104f), TextAnchor.MiddleCenter);
            _statusText.fontStyle = FontStyle.Bold;
            _statusText.lineSpacing = 0.82f;

            // Upgrade button (2026-12-14 redesign): a
            // wide pill centred over the status banner,
            // the reference card's big call to action.
            // The shape is a generated white chamfered
            // frame sprite (Patrick 2026-12-15: the
            // stadium oval read wrong against the
            // reference — clipped corners and a rim
            // instead), tinted by the button colour;
            // SetButtonEnabled only fades alpha, so the
            // shape holds in every state.
            _upgradeButton = UIHelpers.Button(_root, "UpgradeBtn", "Upgrade", 26,
                UIHelpers.Hex("#2E7D32"), Color.white);
            var rt = _upgradeButton.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.10f, 0.124f);
            rt.anchorMax = new Vector2(0.90f, 0.190f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var upImg = _upgradeButton.GetComponent<Image>();
            if (upImg != null)
            {
                upImg.sprite = PillSprite();
                upImg.type = Image.Type.Sliced;
            }
            _upgradeButton.onClick.AddListener(OnUpgradeClicked);

            // Building medallion (built hidden; Refresh
            // shows it for buildings whose portrait art is
            // installed — see Refresh). Sized in plain
            // units from a point anchor so it stays round:
            // an AspectRatioFitter here fitted the whole
            // PANEL instead of the anchor box and blew the
            // medallion up over the panel (Patrick's
            // screenshot, 2026-12-14).
            _medallionGo = new GameObject("BuildingMedallion");
            _medallionGo.transform.SetParent(_root.transform, false);
            var medRt = _medallionGo.AddComponent<RectTransform>();
            medRt.anchorMin = new Vector2(0.045f, 0.598f);
            medRt.anchorMax = new Vector2(0.045f, 0.598f);
            medRt.pivot = new Vector2(0f, 0f);
            medRt.sizeDelta = new Vector2(160f, 160f);
            _medallionImg = _medallionGo.AddComponent<RawImage>();
            _medallionImg.raycastTarget = false;
            _medallionGo.SetActive(false);

            BuildInjuredSection();
            BuildRecruitSection();
            BuildConstructionSection();
            BuildOverviewSection();
            BuildCostChips();
            BuildLevelTrack();
            _root.SetActive(false);
        }

        // HUD frame (2026-12-14 redesign): a thin inner
        // border in deep cyan with brighter corner
        // brackets — the reference card's sci-fi edging.
        // Built first so every other element draws over
        // it.
        private void BuildFrame()
        {
            var border = UIHelpers.Hex("#2A6E8F");
            var bright = UIHelpers.Hex("#37C8F0");
            AddFrameBar("FrameTop", border, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(6f, -8f), new Vector2(-6f, -6f));
            AddFrameBar("FrameBottom", border, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(6f, 6f), new Vector2(-6f, 8f));
            AddFrameBar("FrameLeft", border, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(6f, 6f), new Vector2(8f, -6f));
            AddFrameBar("FrameRight", border, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-8f, 6f), new Vector2(-6f, -6f));
            // Corner brackets: an L at each corner, two
            // 26-unit arms, 4 thick, inset 4.
            AddFrameBar("CornerTLH", bright, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -8f), new Vector2(30f, -4f));
            AddFrameBar("CornerTLV", bright, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -30f), new Vector2(8f, -4f));
            AddFrameBar("CornerTRH", bright, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -8f), new Vector2(-4f, -4f));
            AddFrameBar("CornerTRV", bright, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -30f), new Vector2(-4f, -4f));
            AddFrameBar("CornerBLH", bright, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 4f), new Vector2(30f, 8f));
            AddFrameBar("CornerBLV", bright, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(4f, 4f), new Vector2(8f, 30f));
            AddFrameBar("CornerBRH", bright, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30f, 4f), new Vector2(-4f, 8f));
            AddFrameBar("CornerBRV", bright, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-8f, 4f), new Vector2(-4f, 30f));
        }

        private void AddFrameBar(string name, Color color, Vector2 aMin, Vector2 aMax, Vector2 oMin, Vector2 oMax)
        {
            var bar = UIHelpers.Panel(_root, name, color, aMin, aMax, oMin, oMax);
            var img = bar.GetComponent<Image>();
            if (img != null) img.raycastTarget = false;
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
            rootRt.anchorMin = new Vector2(0.04f, 0.196f);
            rootRt.anchorMax = new Vector2(0.96f, 0.495f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // Gauge: a fixed 150-unit square on a point
            // anchor, so the ring stays round at any
            // panel size (an AspectRatioFitter fitted
            // the whole section instead — see the
            // medallion note in Build).
            var gaugeGo = new GameObject("UpgradeGauge");
            gaugeGo.transform.SetParent(_constructionRoot.transform, false);
            var gRt = gaugeGo.AddComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0.02f, 0.5f);
            gRt.anchorMax = new Vector2(0.02f, 0.5f);
            gRt.pivot = new Vector2(0f, 0.5f);
            gRt.sizeDelta = new Vector2(150f, 150f);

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

        // Chamfered frame sprites for the panel's two
        // bottom bars (Patrick 2026-12-15, against his
        // reference card): a rectangle with the four
        // corners cut diagonally and a bright rim —
        // generated white and tinted by each Image's
        // colour, 9-sliced so the corners keep their
        // shape at any width. The fill is baked dimmer
        // than the rim with a slight top-light gradient,
        // which is what makes the frame read under a
        // single tint.
        private static Sprite _pillSprite;
        private static Sprite _bannerSprite;

        private static Sprite PillSprite()
        {
            if (_pillSprite == null)
                _pillSprite = MakeChamferSprite(256, 80, 24f, 5f, 0.80f, new Vector4(30, 30, 30, 30));
            return _pillSprite;
        }

        private static Sprite BannerSprite()
        {
            if (_bannerSprite == null)
                _bannerSprite = MakeChamferSprite(256, 48, 12f, 3f, 0.90f, new Vector4(16, 16, 16, 16));
            return _bannerSprite;
        }

        private static Sprite MakeChamferSprite(int w, int h, float cut, float rim, float fillShade, Vector4 sliceBorder)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var pixels = new Color32[w * h];
            float bx = w / 2f, by = h / 2f;
            float diagK = bx + by - cut;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - bx);
                    float py = Mathf.Abs(y + 0.5f - by);
                    // Rect SDF (negative inside).
                    float qx = px - bx, qy = py - by;
                    float boxD = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude
                        + Mathf.Min(Mathf.Max(qx, qy), 0f);
                    // Corner-cut half-plane (same in every
                    // quadrant under abs).
                    float diagD = (px + py - diagK) * 0.7071f;
                    float d = Mathf.Max(boxD, diagD);
                    byte a = (byte)Mathf.Clamp((0.5f - d) * 255f, 0f, 255f);
                    float shade = 1f;
                    if (d < -rim)
                        shade = fillShade * (0.92f + 0.13f * (y / (float)h));
                    byte v = (byte)Mathf.Clamp(shade * 255f, 0f, 255f);
                    pixels[y * w + x] = new Color32(v, v, v, a);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, sliceBorder);
        }

        // Level track (2026-12-14 redesign, Patrick's
        // reference card): centred in its band — a dim
        // rail with a bright segment on each side, the
        // current level in a filled cyan disc, a double
        // chevron rotated to point down, and the next
        // level in a cyan ring; each disc carries a
        // small LEVEL caption over its number. Built
        // hidden; Refresh shows the track in place of
        // the level text line whenever the cost band
        // shows.
        private void BuildLevelTrack()
        {
            _trackRoot = new GameObject("LevelTrack");
            _trackRoot.transform.SetParent(_root.transform, false);
            var trt = _trackRoot.AddComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 0.512f);
            trt.anchorMax = new Vector2(1f, 0.598f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            AddRail(-1);
            AddRail(1);
            _trackCurrentNum = BuildDisc(new Vector2(-89f, 0f), true);
            _trackNextNum = BuildDisc(new Vector2(89f, 0f), false);

            var chevGo = new GameObject("TrackChevron");
            chevGo.transform.SetParent(_trackRoot.transform, false);
            var crt = chevGo.AddComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(40f, 40f);
            crt.anchoredPosition = Vector2.zero;
            // Patrick (2026-12-14): the chevron between
            // the discs is rotated 90 degrees, pointing
            // down toward the cost band. The rect is
            // square, so the rotated footprint is the
            // same size.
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
                t.fontSize = 36;
                t.fontStyle = FontStyle.Bold;
                t.color = UIHelpers.Hex("#37C8F0");
                t.alignment = TextAnchor.MiddleCenter;
            }
            _trackRoot.SetActive(false);
        }

        // One decorative rail: a dim line running out
        // from the track with a bright segment next to
        // the disc (the reference card's side rails).
        private void AddRail(int dir)
        {
            var lineGo = new GameObject(dir < 0 ? "RailL" : "RailR");
            lineGo.transform.SetParent(_trackRoot.transform, false);
            var lrt = lineGo.AddComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.5f, 0.5f);
            lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.sizeDelta = new Vector2(120f, 3f);
            lrt.anchoredPosition = new Vector2(dir * 205f, 0f);
            var line = lineGo.AddComponent<Image>();
            line.color = UIHelpers.Hex("#2A6E8F");
            line.raycastTarget = false;

            var segGo = new GameObject(dir < 0 ? "RailSegL" : "RailSegR");
            segGo.transform.SetParent(_trackRoot.transform, false);
            var srt = segGo.AddComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.sizeDelta = new Vector2(30f, 5f);
            srt.anchoredPosition = new Vector2(dir * 140f, 0f);
            var seg = segGo.AddComponent<Image>();
            seg.color = UIHelpers.Hex("#37C8F0");
            seg.raycastTarget = false;
        }

        private Text BuildDisc(Vector2 center, bool filled)
        {
            var go = new GameObject(filled ? "DiscCurrent" : "DiscNext");
            go.transform.SetParent(_trackRoot.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(54f, 54f);
            rt.anchoredPosition = center;
            var img = go.AddComponent<Image>();
            img.sprite = filled ? DiscSprite() : RingSprite();
            img.color = UIHelpers.Hex("#37C8F0");
            img.raycastTarget = false;
            var cap = UIHelpers.LabelInRect(go, "Cap", "LEVEL", 10,
                filled ? UIHelpers.Hex("#0B3D55") : UIHelpers.Hex("#7E97AD"),
                new Rect(0.12f, 0.60f, 0.88f, 0.82f), TextAnchor.MiddleCenter);
            cap.raycastTarget = false;
            var num = UIHelpers.LabelInRect(go, "Num", "", 24,
                filled ? UIHelpers.Hex("#06283D") : UIHelpers.Hex("#37C8F0"),
                new Rect(0.05f, 0.06f, 0.95f, 0.58f), TextAnchor.MiddleCenter);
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

        // Upgrade cost band (2026-12-14 redesign,
        // Patrick's reference card): a framed inset
        // panel with an UPGRADE COST tab on its top
        // edge, three cost tiles inside, and each
        // resource's name under its tile. Tile borders
        // carry the affordability signal (green when
        // affordable, red when short — set in Refresh);
        // the tiles reuse the TopBar's resource icons,
        // and a missing texture just leaves a tile
        // text-only, so a code-only pull is safe.
        private void BuildCostChips()
        {
            _chipsRoot = new GameObject("CostBand");
            _chipsRoot.transform.SetParent(_root.transform, false);
            var chipsRt = _chipsRoot.AddComponent<RectTransform>();
            chipsRt.anchorMin = new Vector2(0.04f, 0.35f);
            chipsRt.anchorMax = new Vector2(0.96f, 0.50f);
            chipsRt.offsetMin = Vector2.zero;
            chipsRt.offsetMax = Vector2.zero;

            // Band frame: the two-panel border trick at
            // band scale (cyan-tinted outer, dark inner
            // inset by 2 units).
            var frame = UIHelpers.Panel(_chipsRoot, "BandFrame", UIHelpers.Hex("#2A6E8F"),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var frameImg = frame.GetComponent<Image>();
            if (frameImg != null) frameImg.raycastTarget = false;
            var bandInner = UIHelpers.Panel(frame, "BandInner", UIHelpers.Hex("#0B1524"),
                Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            var bandInnerImg = bandInner.GetComponent<Image>();
            if (bandInnerImg != null) bandInnerImg.raycastTarget = false;

            // Tab centred on the band's top edge.
            var tab = UIHelpers.Panel(_chipsRoot, "CostTab", UIHelpers.Hex("#12263F"),
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(-95f, -13f), new Vector2(95f, 13f));
            var tabLabel = UIHelpers.LabelInRect(tab, "CostTabText", "UPGRADE COST", 13,
                UIHelpers.Hex("#9FD8FF"), new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            tabLabel.raycastTarget = false;

            string[] icons = { "Textures/BiomassIcon", "Textures/AlloyIcon", "Textures/HeliumIcon" };
            string[] names = { "BIOMASS", "ALLOY", "HELIUM-3" };
            for (int i = 0; i < 3; i++)
            {
                float x0 = 0.03f + i * 0.3233f;
                float x1 = x0 + 0.30f;
                var outer = UIHelpers.Panel(_chipsRoot, "ChipBorder" + i,
                    UIHelpers.Hex("#2F9E57"),
                    new Vector2(x0, 0.34f), new Vector2(x1, 0.90f),
                    Vector2.zero, Vector2.zero);
                _chipBorders[i] = outer.GetComponent<Image>();
                if (_chipBorders[i] != null) _chipBorders[i].raycastTarget = false;
                var inner = UIHelpers.Panel(outer, "Chip" + i, UIHelpers.Hex("#0D1626"),
                    Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
                var innerImg = inner.GetComponent<Image>();
                if (innerImg != null) innerImg.raycastTarget = false;

                float textLeft = 0.06f;
                var tex = Resources.Load<Texture2D>(icons[i]);
                if (tex != null)
                {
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
                _chipTexts[i] = UIHelpers.LabelInRect(inner, "Amount", "", 24, Color.white,
                    new Rect(textLeft, 0.05f, 0.97f, 0.95f), TextAnchor.MiddleLeft);
                _chipTexts[i].raycastTarget = false;
                _chipTexts[i].horizontalOverflow = HorizontalWrapMode.Overflow;

                var nameLabel = UIHelpers.LabelInRect(_chipsRoot, "ChipName" + i, names[i], 12,
                    UIHelpers.Hex("#7E97AD"), new Rect(x0, 0.05f, x1, 0.30f), TextAnchor.MiddleCenter);
                nameLabel.raycastTarget = false;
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
            rootRt.anchorMin = new Vector2(0.04f, 0.196f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _injuredTitle = UIHelpers.LabelInRect(_injuredRoot, "InjuredTitle",
                "INJURED — tap Heal to restore to the army", 18, UIHelpers.Hex("#FF6B6B"),
                new Rect(0f, 0.86f, 1f, 1f), TextAnchor.MiddleLeft);

            var scrollGo = new GameObject("InjuredScroll");
            scrollGo.transform.SetParent(_injuredRoot.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 0.84f);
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
            rootRt.anchorMin = new Vector2(0.04f, 0.196f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            _recruitTitle = UIHelpers.LabelInRect(_recruitRoot, "RecruitTitle",
                "RECRUIT", 18, UIHelpers.Hex("#FFD166"),
                new Rect(0f, 0.86f, 1f, 1f), TextAnchor.MiddleLeft);

            var scrollGo = new GameObject("RecruitScroll");
            scrollGo.transform.SetParent(_recruitRoot.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 0.84f);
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
            // Redesign header: the name in caps and the
            // building's tagline, both centred at Build.
            // The description sits beside the medallion —
            // or across the full band when this building
            // has no medallion art yet, so the panel stays
            // correct building by building as the art
            // lands. Art path: Textures/Buildings/<Id>.
            _nameText.text = _current.DisplayName.ToUpperInvariant();
            if (_subtitleText != null)
            {
                _subtitleText.text = _current.Subtitle;
                _subtitleText.gameObject.SetActive(!System.String.IsNullOrEmpty(_current.Subtitle));
            }
            _infoText.text = _current.Description;
            var medTex = Resources.Load<Texture2D>("Textures/Buildings/" + _current.Id);
            bool hasMedallion = medTex != null;
            if (_medallionGo != null)
            {
                _medallionGo.SetActive(hasMedallion);
                if (hasMedallion && _medallionImg != null) _medallionImg.texture = medTex;
            }
            var infoRt = _infoText.GetComponent<RectTransform>();
            infoRt.anchorMin = new Vector2(hasMedallion ? 0.415f : 0.04f, 0.605f);
            infoRt.anchorMax = new Vector2(0.96f, 0.87f);
            infoRt.offsetMin = Vector2.zero;
            infoRt.offsetMax = Vector2.zero;
            if (_levelLineText != null)
            {
                var llRt = _levelLineText.GetComponent<RectTransform>();
                llRt.anchorMin = new Vector2(hasMedallion ? 0.415f : 0.04f, 0.612f);
                llRt.anchorMax = new Vector2(0.96f, 0.655f);
                llRt.offsetMin = Vector2.zero;
                llRt.offsetMax = Vector2.zero;
                _levelLineText.gameObject.SetActive(level >= 1);
                _levelLineText.text = $"Level {level} of {_controller.Balance.MaxBuildingLevel}";
            }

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
                _levelText.text = $"Level {level} → Level {construction.ActiveTargetLevel} • {construction.RemainingText(System.DateTime.UtcNow)} left";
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
            // Cost band + level track (2026-12-14
            // redesign): while the band shows, the level
            // track takes its band and the level text line
            // hides. During this building's construction
            // the countdown needs the text line, so the
            // text shows and the band/track hide (the
            // price is already paid). Max level has no
            // next cost — the band and track hide there
            // too.
            var levelRt = _levelText.GetComponent<RectTransform>();
            bool showChips = !thisBuilding && status != UpgradeStatus.MaxLevel;
            if (showChips)
            {
                var chipCost = _controller.Economy.UpgradeCost(_current, level + 1);
                int[] amounts = { chipCost.Biomass, chipCost.Alloy, chipCost.Helium3 };
                int[] have = { _controller.State.Biomass, _controller.State.Alloy, _controller.State.Helium3 };
                for (int i = 0; i < 3; i++)
                {
                    if (_chipTexts[i] == null) continue;
                    // The tile carries the amount only —
                    // the icon and the name under the tile
                    // say which resource it is. Border and
                    // amount read green when affordable,
                    // red when short (the reference card's
                    // signal).
                    bool afford = have[i] >= amounts[i];
                    _chipTexts[i].text = $"{amounts[i]}";
                    _chipTexts[i].color = afford ? UIHelpers.Hex("#4ADE80") : UIHelpers.Hex("#FF6B6B");
                    if (_chipBorders[i] != null)
                        _chipBorders[i].color = afford ? UIHelpers.Hex("#2F9E57") : UIHelpers.Hex("#B03A3A");
                }
                _levelText.gameObject.SetActive(false);
                if (_trackRoot != null)
                {
                    _trackRoot.SetActive(true);
                    if (_trackCurrentNum != null) _trackCurrentNum.text = $"{level}";
                    if (_trackNextNum != null) _trackNextNum.text = $"{level + 1}";
                }
            }
            else
            {
                _levelText.gameObject.SetActive(true);
                if (_trackRoot != null) _trackRoot.SetActive(false);
                levelRt.anchorMin = new Vector2(0.04f, 0.512f);
                levelRt.anchorMax = new Vector2(0.96f, 0.598f);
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
            if (label != null) label.text = locked ? "Build »" : "Upgrade »";

            RefreshInjuredSection();
            RefreshRecruitSection();
            RefreshConstructionSection(thisBuilding);
            RefreshOverviewSection();
            // Redesign: the description (medallion band)
            // and the status banner (bottom) have their
            // own areas now, so both stay visible while a
            // list or the construction gauge shows — the
            // sections no longer share their space.
            //
            // Bottom group placement (2026-12-14,
            // Patrick): with no section showing, the
            // pill + banner group rides up — half the
            // empty gap under the cost band. While a list
            // or the gauge owns the middle zone, the
            // group stays low, clear of the rows.
            bool sectionShowing = (_injuredRoot != null && _injuredRoot.activeSelf)
                || (_recruitRoot != null && _recruitRoot.activeSelf)
                || (_constructionRoot != null && _constructionRoot.activeSelf)
                || (_overviewRoot != null && _overviewRoot.activeSelf);
            // While a list shows, its zone reaches up to
            // the level track so full rows fit (cost line
            // and Owned count included) — the cost band
            // hides underneath it; the upgrade cost still
            // shows in the status banner. (2026-12-14:
            // the slim zone had cut the rows' bottoms
            // off, hiding the cost and Owned lines.)
            bool listShowing = (_injuredRoot != null && _injuredRoot.activeSelf)
                || (_recruitRoot != null && _recruitRoot.activeSelf)
                || (_overviewRoot != null && _overviewRoot.activeSelf);
            if (listShowing && _chipsRoot != null) _chipsRoot.SetActive(false);
            // The banner is 0.080 tall (room for the
            // larger status font) and the pill floats
            // 0.020 above it (Patrick: clear spacing
            // between the pill and the banner).
            float groupBottom = sectionShowing ? 0.024f : 0.120f;
            if (_statusBanner != null)
            {
                var bRt = _statusBanner.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0.04f, groupBottom);
                bRt.anchorMax = new Vector2(0.96f, groupBottom + 0.080f);
                bRt.offsetMin = Vector2.zero;
                bRt.offsetMax = Vector2.zero;
            }
            var sRt = _statusText.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.055f, groupBottom);
            sRt.anchorMax = new Vector2(0.945f, groupBottom + 0.080f);
            sRt.offsetMin = Vector2.zero;
            sRt.offsetMax = Vector2.zero;
            var pillRt = _upgradeButton.GetComponent<RectTransform>();
            pillRt.anchorMin = new Vector2(0.10f, groupBottom + 0.100f);
            pillRt.anchorMax = new Vector2(0.90f, groupBottom + 0.166f);
            pillRt.offsetMin = Vector2.zero;
            pillRt.offsetMax = Vector2.zero;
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
                    // Taller buttons (2026-12-15, Patrick:
                    // on the phone the Promote button was
                    // too short to tap reliably at 36 units;
                    // it gets 51 now, Recruit keeps 49).
                    btnRt.anchorMin = new Vector2(0.68f, 0.62f);
                    btnRt.anchorMax = new Vector2(0.97f, 0.95f);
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
                    row.PromoteButton = UIHelpers.Button(row.Root, "PromoteBtn", "Promote", 18,
                        UIHelpers.Hex("#8D6E00"), Color.white);
                    var pRt = row.PromoteButton.GetComponent<RectTransform>();
                    pRt.anchorMin = new Vector2(0.68f, 0.26f);
                    pRt.anchorMax = new Vector2(0.97f, 0.60f);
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
        // Base overview (2026-12-15, Patrick): on the
        // Command Nexus panel, the other eight buildings
        // with their levels — the Nexus gates them all,
        // so their levels belong on its panel. It takes
        // the same tall zone the lists use and yields to
        // the construction gauge.
        private void BuildOverviewSection()
        {
            _overviewRoot = new GameObject("OverviewSection");
            _overviewRoot.transform.SetParent(_root.transform, false);
            var rootRt = _overviewRoot.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.04f, 0.196f);
            rootRt.anchorMax = new Vector2(0.96f, 0.50f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var bg = _overviewRoot.AddComponent<Image>();
            bg.color = UIHelpers.Hex("#0F1724");
            bg.raycastTarget = false;

            UIHelpers.LabelInRect(_overviewRoot, "OverviewTitle",
                "BASE BUILDINGS", 18, UIHelpers.Hex("#FFD166"),
                new Rect(0.02f, 0.86f, 0.98f, 1f), TextAnchor.MiddleLeft);

            for (int i = 0; i < OverviewIds.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x0 = col == 0 ? 0.02f : 0.51f;
                float x1 = col == 0 ? 0.49f : 0.98f;
                float y1 = 0.845f - row * 0.20f;
                float y0 = y1 - 0.20f;
                var def = _controller.BuildingDefinitions.Find(d => d.Id == OverviewIds[i]);
                string displayName = def != null ? def.DisplayName : OverviewIds[i].ToString();
                UIHelpers.LabelInRect(_overviewRoot, "OverviewName" + i,
                    displayName, 15, UIHelpers.Hex("#C0C8D0"),
                    new Rect(x0, y0, x0 + (x1 - x0) * 0.70f, y1), TextAnchor.MiddleLeft);
                _overviewLevelTexts[i] = UIHelpers.LabelInRect(_overviewRoot, "OverviewLevel" + i,
                    "", 14, UIHelpers.Hex("#37C8F0"),
                    new Rect(x0 + (x1 - x0) * 0.70f, y0, x1, y1), TextAnchor.MiddleRight);
            }
            _overviewRoot.SetActive(false);
        }

        private void RefreshOverviewSection()
        {
            bool show = _current != null && _current.Id == BuildingId.CommandNexus
                && !(_constructionRoot != null && _constructionRoot.activeSelf);
            _overviewRoot.SetActive(show);
            if (!show) return;
            for (int i = 0; i < OverviewIds.Length; i++)
            {
                int lvl = _controller.State.GetLevel(OverviewIds[i]);
                _overviewLevelTexts[i].text = lvl > 0 ? $"Lv {lvl}" : "Not built";
            }
        }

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
