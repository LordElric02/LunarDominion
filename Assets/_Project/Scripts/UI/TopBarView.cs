using System;
using System.Collections.Generic;
using System.Globalization;
using LunarDominion.Accounts;
using LunarDominion.Core;
using LunarDominion.Progression;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Top resource bar. Display only — it reads GameState, never
    /// computes costs, production, or energy rules.</summary>
    public class TopBarView : MonoBehaviour
    {
        private Text _nameText;
        private GameObject _editorRoot;
        private InputField _nameInput;
        private Text _editorHint;
        private Text _biomassText;
        private Text _alloyText;
        private Text _heliumText;
        private Text _energyText;
        private Text _energySubText;
        private bool _bioHasIcon;
        private bool _alloyHasIcon;
        private bool _heliumHasIcon;
        private bool _energyHasIcon;
        private readonly List<Button> _plusButtons = new List<Button>();
        private GameObject _tooltip;
        private Text _tooltipText;
        private readonly List<Image> _rankPips = new List<Image>();
        private Button _inboxButton;
        private Button _shopButton;
        private Button _quitButton;
        private GameObject _quitRoot;
        private GameObject _inboxBadge;
        private Text _inboxBadgeText;
        private bool _inboxHasIcon;
        private static Sprite _discSprite;
        private GameController _controller;

        // Inbox (2026-11-15): the button sits right of the energy
        // chip. The Bootstrap owns the Inbox service and wires both
        // members; the unread count is pulled at Refresh time (which
        // already runs on every state change).
        public event Action OnInboxClicked;
        public Func<int> UnreadCountProvider;

        // Shop (2026-11-30): the SHOP button sits left of the
        // INBOX button and follows the same rules — Base tab
        // only, locked while the tour runs. The Bootstrap wires
        // the click and drives both setters.
        public event Action OnShopClicked;

        // Daily Directives moved OUT of the TopBar on
        // 2026-12-12 (Patrick): the panel now opens from a
        // Quests button in the bottom menu bar — see
        // BottomNavView, which carries the badge now.

        public void SetShopVisible(bool visible)
        {
            if (_shopButton != null) _shopButton.gameObject.SetActive(visible);
            // The chips' + buttons follow the Shop button:
            // they open the same Shop, so they live and
            // hide with it (Base tab only).
            foreach (var b in _plusButtons)
                if (b != null) b.gameObject.SetActive(visible);
        }

        public void SetShopEnabled(bool enabled)
        {
            if (_shopButton == null) return;
            _shopButton.interactable = enabled;
            var img = _shopButton.GetComponent<Image>();
            if (img != null) img.color = enabled ? UIHelpers.Hex("#2A3B52") : UIHelpers.Hex("#12161D");
            var label = _shopButton.GetComponentInChildren<Text>();
            if (label != null) label.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            foreach (var b in _plusButtons)
                if (b != null) b.interactable = enabled;
        }

        /// <summary>Base view only (Patrick 2026-11-25): the
        /// INBOX button shows on the Base tab and nowhere else
        /// for now — the rest of the TopBar stays shared. The
        /// Bootstrap drives this from its view switching (tab
        /// changes and the lair open path).</summary>
        public void SetInboxVisible(bool visible)
        {
            if (_inboxButton != null) _inboxButton.gameObject.SetActive(visible);
        }

        /// <summary>Tour lock (Patrick 2026-11-30): while the
        /// onboarding tour runs, the INBOX button is disabled —
        /// in his test it opened over the tour and stayed up
        /// across steps. The TutorialView drives this through
        /// the Bootstrap; separate from SetInboxVisible (the
        /// Base-tab visibility), and styled like the bottom
        /// nav's per-step tab locks.</summary>
        public void SetInboxEnabled(bool enabled)
        {
            if (_inboxButton == null) return;
            _inboxButton.interactable = enabled;
            var img = _inboxButton.GetComponent<Image>();
            if (img != null) img.color = enabled ? UIHelpers.Hex("#2A3B52") : UIHelpers.Hex("#12161D");
            var label = _inboxButton.GetComponentInChildren<Text>();
            if (label != null) label.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        // Account panel (2026-11-25): the Bootstrap hands over
        // its AccountManager after Build; the panel itself is
        // built lazily on first open from the name editor's
        // ACCOUNT button, so ordering never matters.
        public AccountManager AccountManager { get; set; }
        private Canvas _canvas;
        private Button _accountBtn;
        private Button _cancelNameBtn;
        private bool _nameEditorLocked;
        private AccountPanelView _accountPanel;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            _canvas = canvas;
            var safe = SafeArea.Get(canvas);
            // Transparent background (Patrick 2026-11-14): the navy
            // band is gone — the level/resource text overlays the 3D
            // view directly. The panel object stays (the Map and the
            // boss fight find "TopBar" by name to hide it), but its
            // image is fully transparent and non-raycasting, so the
            // invisible strip can't eat taps meant for the scene.
            var bar = UIHelpers.Panel(canvas.gameObject, "TopBar", new Color(0f, 0f, 0f, 0f),
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -140 - safe.Top), new Vector2(0, -safe.Top));
            var barImage = bar.GetComponent<Image>();
            if (barImage != null) barImage.raycastTarget = false;

            // Left block (2026-11-07; username 2026-11-24): one
            // line, "Username (Level)" — Patrick's format. The
            // level is derived from progression (see
            // PlayerLevelService). A transparent tap target under
            // the label opens the name editor; the label itself
            // doesn't raycast, so taps land on the button. The
            // name is the local half of the coming Firebase
            // account (its display name).
            var nameTap = UIHelpers.Panel(bar, "NameTap", new Color(0f, 0f, 0f, 0f),
                new Vector2(0.005f, 0.02f), new Vector2(0.245f, 0.98f),
                Vector2.zero, Vector2.zero);
            var nameBtn = nameTap.AddComponent<Button>();
            nameBtn.targetGraphic = nameTap.GetComponent<Image>();
            nameBtn.onClick.AddListener(OpenNameEditor);
            _nameText = UIHelpers.LabelInRect(bar, "Username", "", 28,
                Color.white, new Rect(0.01f, 0.05f, 0.24f, 0.95f), TextAnchor.MiddleCenter);
            _nameText.fontStyle = FontStyle.Bold;
            _nameText.raycastTarget = false;

            // Avatar medallion + rank pips (2026-12-04 HUD
            // pass, Patrick's mockup): the gold-ring
            // commander portrait at the bar's left, the
            // name shifted right of it and left-aligned,
            // and a row of five rank diamonds under the
            // name (gold pips filled by Refresh: one per
            // 10 player levels plus the starting pip).
            // All of it exists only when the medallion
            // texture is installed — without it the name
            // block keeps its centred layout, so a
            // code-only pull changes nothing. The medallion
            // does not raycast: taps land on the name tap
            // panel underneath, as before.
            var avatarTex = Resources.Load<Texture2D>("Textures/AvatarIcon");
            if (avatarTex != null)
            {
                var medGo = new GameObject("AvatarMedallion");
                medGo.transform.SetParent(bar.transform, false);
                var mrt = medGo.AddComponent<RectTransform>();
                mrt.anchorMin = new Vector2(0f, 0.5f);
                mrt.anchorMax = new Vector2(0f, 0.5f);
                mrt.sizeDelta = new Vector2(108f, 108f);
                mrt.anchoredPosition = new Vector2(72f, 0f);
                var med = medGo.AddComponent<RawImage>();
                med.texture = avatarTex;
                med.raycastTarget = false;

                var nrt = _nameText.GetComponent<RectTransform>();
                nrt.anchorMin = new Vector2(0.072f, 0.34f);
                nrt.anchorMax = new Vector2(0.245f, 0.80f);
                nrt.offsetMin = Vector2.zero;
                nrt.offsetMax = Vector2.zero;
                _nameText.alignment = TextAnchor.MiddleLeft;

                for (int i = 0; i < 5; i++)
                {
                    var pip = UIHelpers.Panel(bar, "RankPip" + i,
                        new Color(0.25f, 0.28f, 0.35f, 1f),
                        new Vector2(0.072f, 0.17f), new Vector2(0.072f, 0.17f),
                        new Vector2(1f + i * 26f, -7.5f), new Vector2(16f + i * 26f, 7.5f));
                    var prt = pip.GetComponent<RectTransform>();
                    prt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    var pipImg = pip.GetComponent<Image>();
                    if (pipImg != null) pipImg.raycastTarget = false;
                    _rankPips.Add(pipImg);
                }
            }

            // Resource chips (2026-12-04, Patrick's HUD
            // reference): a dark plate with the resource
            // icon and the NUMBER only — the name moved to
            // the hover tooltip (see Update), and a +
            // button opens the Shop. The energy chip is
            // the widest: its value is "current / cap" and
            // it carries the refill countdown underneath.
            // (The PWR chip was removed 2026-11-07.)
            _biomassText = BuildChip(bar, "BiomassChip", "Textures/BiomassIcon",
                new Rect(0.205f, 0.10f, 0.335f, 0.90f), UIHelpers.Hex("#7ED957"),
                "Biomass", false, out _bioHasIcon, out _);
            _alloyText = BuildChip(bar, "AlloyChip", "Textures/AlloyIcon",
                new Rect(0.340f, 0.10f, 0.470f, 0.90f), UIHelpers.Hex("#C0C8D0"),
                "Alloy", false, out _alloyHasIcon, out _);
            _heliumText = BuildChip(bar, "HeliumChip", "Textures/HeliumIcon",
                new Rect(0.475f, 0.10f, 0.605f, 0.90f), UIHelpers.Hex("#5AD1E6"),
                "Helium-3", false, out _heliumHasIcon, out _);
            _energyText = BuildChip(bar, "EnergyChip", "Textures/EnergyIcon",
                new Rect(0.610f, 0.10f, 0.765f, 0.90f), UIHelpers.Hex("#FFD166"),
                "Energy", true, out _energyHasIcon, out _energySubText);
            _energyText.fontSize = 25;
            // Shop button, right of the energy chip (2026-11-30);
            // the energy chip gave up its right edge for it.
            // Square since 2026-12-04 (Patrick's icon-with-
            // badge reference): side = the buttons' height,
            // 0.72 x 140 = 100.8 units = 0.0525 of the bar.
            _shopButton = UIHelpers.Button(bar, "Shop", "SHOP", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var shopRt = _shopButton.GetComponent<RectTransform>();
            shopRt.anchorMin = new Vector2(0.7725f, 0.14f);
            shopRt.anchorMax = new Vector2(0.825f, 0.86f);
            shopRt.offsetMin = Vector2.zero;
            shopRt.offsetMax = Vector2.zero;
            _shopButton.onClick.AddListener(() => OnShopClicked?.Invoke());
            // Storefront icon (Patrick's pick, 2026-11-30)
            // replaces the SHOP text when installed.
            AddButtonIcon(_shopButton, "Textures/ShopIcon");
            var shopFwd = _shopButton.gameObject.AddComponent<HoverForwarder>();
            shopFwd.OnEnter = () => ShowTip("Shop", shopRt);
            shopFwd.OnExit = HideTip;
            // Inbox button, right of the shop button (Patrick
            // 2026-11-15). The label carries the unread count when
            // there is one; Refresh keeps it current.
            _inboxButton = UIHelpers.Button(bar, "Inbox", "INBOX", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var inboxRt = _inboxButton.GetComponent<RectTransform>();
            inboxRt.anchorMin = new Vector2(0.830f, 0.14f);
            inboxRt.anchorMax = new Vector2(0.8825f, 0.86f);
            inboxRt.offsetMin = Vector2.zero;
            inboxRt.offsetMax = Vector2.zero;
            _inboxButton.onClick.AddListener(() => OnInboxClicked?.Invoke());
            // Silver-envelope icon (Patrick's pick,
            // 2026-11-30) replaces the INBOX text when
            // installed; the unread count moves to a red
            // disc badge on the button's top-right corner.
            _inboxHasIcon = AddButtonIcon(_inboxButton, "Textures/InboxIcon");
            var inboxFwd = _inboxButton.gameObject.AddComponent<HoverForwarder>();
            inboxFwd.OnEnter = () => ShowTip("Inbox", inboxRt);
            inboxFwd.OnExit = HideTip;
            if (_inboxHasIcon)
            {
                _inboxBadge = new GameObject("InboxBadge");
                _inboxBadge.transform.SetParent(_inboxButton.transform, false);
                var badgeRt = _inboxBadge.AddComponent<RectTransform>();
                // Centred on the button's top-right
                // corner, half in / half out (Patrick's
                // reference). Equal fractions on a square
                // button make the disc a true circle —
                // the old (0.78, 0.52)-(1.02, 1.10) rect
                // was 24 x 58 units on the square button,
                // a tall sliver the count barely fit in.
                badgeRt.anchorMin = new Vector2(0.83f, 0.83f);
                badgeRt.anchorMax = new Vector2(1.17f, 1.17f);
                badgeRt.offsetMin = Vector2.zero;
                badgeRt.offsetMax = Vector2.zero;
                var badgeImg = _inboxBadge.AddComponent<Image>();
                badgeImg.sprite = DiscSprite();
                badgeImg.color = UIHelpers.Hex("#D32F2F");
                badgeImg.raycastTarget = false;
                _inboxBadgeText = UIHelpers.LabelInRect(_inboxBadge, "Count", "", 20, Color.white,
                    new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
                _inboxBadgeText.raycastTarget = false;
                _inboxBadge.SetActive(false);
            }
            // Quit button (Patrick 2026-12-14, mockup B):
            // a square power button right of INBOX, same
            // size as SHOP/INBOX. It asks first — the
            // confirm card lives on the canvas (see
            // BuildQuitConfirm) — because a stray tap
            // beside SHOP shouldn't close the game.
            // Unlike SHOP/INBOX it is not Base-only and
            // not tour-locked: leaving is always allowed,
            // and the bar itself is already hidden on the
            // Map and during boss fights.
            _quitButton = UIHelpers.Button(bar, "Quit", "QUIT", 20,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var quitRt = _quitButton.GetComponent<RectTransform>();
            quitRt.anchorMin = new Vector2(0.8875f, 0.14f);
            quitRt.anchorMax = new Vector2(0.94f, 0.86f);
            quitRt.offsetMin = Vector2.zero;
            quitRt.offsetMax = Vector2.zero;
            _quitButton.onClick.AddListener(OpenQuitConfirm);
            // Red power icon (Patrick's pick from the
            // mockup) replaces the QUIT text when
            // installed; without it the text stays.
            AddButtonIcon(_quitButton, "Textures/QuitIcon");
            var quitFwd = _quitButton.gameObject.AddComponent<HoverForwarder>();
            quitFwd.OnEnter = () => ShowTip("Quit", quitRt);
            quitFwd.OnExit = HideTip;
            // Hover name tag (Patrick 2026-12-04): built
            // last so it draws over the bar; Update moves
            // and shows it. Hidden until the first hover.
            _tooltip = UIHelpers.Panel(bar, "HoverTip",
                new Color(0.03f, 0.06f, 0.11f, 0.95f),
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var tipImg = _tooltip.GetComponent<Image>();
            if (tipImg != null) tipImg.raycastTarget = false;
            _tooltipText = UIHelpers.LabelInRect(_tooltip, "TipText", "", 20,
                Color.white, new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _tooltipText.fontStyle = FontStyle.Bold;
            _tooltipText.raycastTarget = false;
            _tooltip.SetActive(false);
            BuildNameEditor(canvas);
            BuildQuitConfirm(canvas);
            Refresh();
        }

        // Puts a square icon on a TopBar button and blanks
        // its text label. Returns false when the texture
        // is not installed — the button then keeps its
        // text, so a code-only pull is always safe.
        private static bool AddButtonIcon(Button button, string resourcePath)
        {
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex == null) return false;
            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(button.transform, false);
            var rt = iconGo.AddComponent<RectTransform>();
            // Fill the whole button. The 2026-12-04 icon
            // art is a full-frame button (blue rounded
            // square, transparent corners, glyph centred),
            // so the image samples the FULL frame — the
            // old central-band crop was tuned for the
            // previous wide art and would clip the glyph.
            // The buttons are square now (100.8 x 100.8
            // units), so the square art is undistorted.
            rt.anchorMin = new Vector2(0.02f, 0.02f);
            rt.anchorMax = new Vector2(0.98f, 0.98f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = iconGo.AddComponent<RawImage>();
            img.texture = tex;
            img.uvRect = new Rect(0f, 0f, 1f, 1f);
            img.raycastTarget = false;
            var label = button.GetComponentInChildren<Text>();
            if (label != null) label.text = "";
            return true;
        }

        // One resource chip: a dark plate holding the
        // resource icon (when installed), the value label,
        // an optional sub-line (the energy refill
        // countdown) and a + button that opens the Shop.
        // The plate registers as a hover target for the
        // name tooltip. Without the icon texture the value
        // keeps its text prefix (see Refresh), so a
        // code-only pull stays safe. The anchors Rect
        // uses the LabelInRect corner convention:
        // (anchorMin.x, anchorMin.y, anchorMax.x,
        // anchorMax.y).
        private Text BuildChip(GameObject parent, string name, string iconPath,
            Rect anchors, Color valueColor, string hoverName, bool withSub,
            out bool hasIcon, out Text subText)
        {
            var plate = UIHelpers.Panel(parent, name,
                new Color(0.05f, 0.09f, 0.16f, 0.88f),
                new Vector2(anchors.x, anchors.y),
                new Vector2(anchors.width, anchors.height),
                Vector2.zero, Vector2.zero);
            // The plate raycasts so it can take pointer-
            // enter/exit for the hover name (the first
            // version polled RectangleContainsScreenPoint
            // from Update and never fired in Play — the
            // EventSystem route is the one the buttons
            // already prove). Cost: a drag starting on a
            // chip no longer pans the base; the buttons
            // already behave that way.
            var plateImg = plate.GetComponent<Image>();
            if (plateImg != null) plateImg.raycastTarget = true;
            var plateRt = plate.GetComponent<RectTransform>();
            var fwd = plate.AddComponent<HoverForwarder>();
            fwd.OnEnter = () => ShowTip(hoverName, plateRt);
            fwd.OnExit = HideTip;

            hasIcon = false;
            var tex = Resources.Load<Texture2D>(iconPath);
            if (tex != null)
            {
                hasIcon = true;
                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(plate.transform, false);
                var irt = iconGo.AddComponent<RectTransform>();
                irt.anchorMin = new Vector2(0f, 0.5f);
                irt.anchorMax = new Vector2(0f, 0.5f);
                irt.sizeDelta = new Vector2(58f, 58f);
                irt.anchoredPosition = new Vector2(38f, 0f);
                var raw = iconGo.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
            }

            float left = hasIcon ? 72f : 10f;
            var value = UIHelpers.Label(plate, "Value", "", 28, valueColor, TextAnchor.MiddleLeft);
            value.raycastTarget = false;
            value.horizontalOverflow = HorizontalWrapMode.Overflow;
            var vrt = value.GetComponent<RectTransform>();
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = new Vector2(left, withSub ? 54f : 4f);
            vrt.offsetMax = new Vector2(-50f, -4f);

            subText = null;
            if (withSub)
            {
                subText = UIHelpers.Label(plate, "Sub", "", 15,
                    new Color(0.72f, 0.78f, 0.90f), TextAnchor.MiddleLeft);
                subText.raycastTarget = false;
                subText.horizontalOverflow = HorizontalWrapMode.Overflow;
                var srt = subText.GetComponent<RectTransform>();
                srt.anchorMin = Vector2.zero;
                srt.anchorMax = Vector2.one;
                srt.offsetMin = new Vector2(left, 6f);
                srt.offsetMax = new Vector2(-50f, -88f);
            }

            var plus = UIHelpers.Button(plate, "Plus", "+", 22,
                UIHelpers.Hex("#1D5FBF"), Color.white);
            var prt = plus.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(1f, 0.5f);
            prt.anchorMax = new Vector2(1f, 0.5f);
            prt.sizeDelta = new Vector2(34f, 34f);
            prt.anchoredPosition = new Vector2(-25f, 0f);
            plus.onClick.AddListener(() => OnShopClicked?.Invoke());
            _plusButtons.Add(plus);
            return value;
        }

        // Hover names (Patrick 2026-12-04): the chips show
        // icons + numbers, so the resource NAME appears in
        // a tag under the bar while the pointer is over the
        // chip (the Shop / Inbox buttons are targets too).
        // v1 polled the mouse rect from Update and never
        // fired in Play; v2 uses pointer enter/exit events
        // forwarded from the plates and buttons.
        private void ShowTip(string name, RectTransform target)
        {
            if (_tooltip == null || target == null) return;
            _tooltipText.text = name;
            float cx = (target.anchorMin.x + target.anchorMax.x) * 0.5f;
            float w = name.Length * 0.0075f + 0.025f;
            var trt = _tooltip.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(cx - w * 0.5f, -0.54f);
            trt.anchorMax = new Vector2(cx + w * 0.5f, -0.08f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            _tooltip.SetActive(true);
        }

        private void HideTip()
        {
            if (_tooltip != null) _tooltip.SetActive(false);
        }

        // Pointer enter/exit forwarded to the view (the
        // plates and buttons call ShowTip / HideTip).
        private class HoverForwarder : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Action OnEnter;
            public Action OnExit;

            public void OnPointerEnter(PointerEventData eventData)
            {
                OnEnter?.Invoke();
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                OnExit?.Invoke();
            }
        }

        private static string Fmt(int v)
        {
            return v.ToString("N0", CultureInfo.InvariantCulture);
        }

        // A soft-edged white disc sprite (tinted red for
        // the unread badge), generated once.
        private static Sprite DiscSprite()
        {
            if (_discSprite != null) return _discSprite;
            int size = 48;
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

        // The name editor: a centred card over a dim backdrop,
        // built once and toggled. It lives on the canvas (not the
        // bar), so it overlays every tab the bar shows on.
        private void BuildNameEditor(Canvas canvas)
        {
            _editorRoot = UIHelpers.Panel(canvas.gameObject, "UsernameEditor",
                new Color(0f, 0f, 0f, 0.55f), new Vector2(0, 0), new Vector2(1, 1),
                Vector2.zero, Vector2.zero);
            var card = UIHelpers.Panel(_editorRoot, "Card", UIHelpers.Hex("#1D2A3D"),
                new Vector2(0.32f, 0.36f), new Vector2(0.68f, 0.64f),
                Vector2.zero, Vector2.zero);
            UIHelpers.LabelInRect(card, "Title", "USERNAME", 30, Color.white,
                new Rect(0.05f, 0.70f, 0.95f, 0.96f), TextAnchor.MiddleCenter);

            var inputGo = new GameObject("NameInput");
            inputGo.transform.SetParent(card.transform, false);
            var inputImg = inputGo.AddComponent<Image>();
            inputImg.color = UIHelpers.Hex("#101A29");
            var inputRt = inputGo.GetComponent<RectTransform>();
            inputRt.anchorMin = new Vector2(0.08f, 0.47f);
            inputRt.anchorMax = new Vector2(0.92f, 0.67f);
            inputRt.offsetMin = Vector2.zero;
            inputRt.offsetMax = Vector2.zero;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(inputGo.transform, false);
            var inputText = textGo.AddComponent<Text>();
            inputText.font = UIHelpers.DefaultFont;
            inputText.fontSize = 28;
            inputText.color = Color.white;
            inputText.alignment = TextAnchor.MiddleLeft;
            var textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(12, 0);
            textRt.offsetMax = new Vector2(-12, 0);

            var phGo = new GameObject("Placeholder");
            phGo.transform.SetParent(inputGo.transform, false);
            var phText = phGo.AddComponent<Text>();
            phText.font = UIHelpers.DefaultFont;
            phText.fontSize = 28;
            phText.color = new Color(1f, 1f, 1f, 0.35f);
            phText.alignment = TextAnchor.MiddleLeft;
            phText.text = "Commander";
            var phRt = phGo.GetComponent<RectTransform>();
            phRt.anchorMin = Vector2.zero;
            phRt.anchorMax = Vector2.one;
            phRt.offsetMin = new Vector2(12, 0);
            phRt.offsetMax = new Vector2(-12, 0);

            _nameInput = inputGo.AddComponent<InputField>();
            _nameInput.textComponent = inputText;
            _nameInput.placeholder = phText;
            _nameInput.targetGraphic = inputImg;
            _nameInput.characterLimit = 16;

            _editorHint = UIHelpers.LabelInRect(card, "Hint", "", 20,
                new Color(1f, 0.62f, 0.62f), new Rect(0.05f, 0.35f, 0.95f, 0.45f),
                TextAnchor.MiddleCenter);
            _editorHint.raycastTarget = false;

            var accountBtn = UIHelpers.Button(card, "Account", "ACCOUNT", 26,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var accountRt = accountBtn.GetComponent<RectTransform>();
            accountRt.anchorMin = new Vector2(0.05f, 0.21f);
            accountRt.anchorMax = new Vector2(0.95f, 0.33f);
            accountRt.offsetMin = Vector2.zero;
            accountRt.offsetMax = Vector2.zero;
            accountBtn.onClick.AddListener(OpenAccountPanel);
            _accountBtn = accountBtn;

            var cancelBtn = UIHelpers.Button(card, "CancelName", "CANCEL", 26,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var cancelRt = cancelBtn.GetComponent<RectTransform>();
            cancelRt.anchorMin = new Vector2(0.05f, 0.04f);
            cancelRt.anchorMax = new Vector2(0.48f, 0.19f);
            cancelRt.offsetMin = Vector2.zero;
            cancelRt.offsetMax = Vector2.zero;
            cancelBtn.onClick.AddListener(CloseNameEditor);
            _cancelNameBtn = cancelBtn;

            var saveBtn = UIHelpers.Button(card, "SaveName", "SAVE", 26,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var saveRt = saveBtn.GetComponent<RectTransform>();
            saveRt.anchorMin = new Vector2(0.52f, 0.04f);
            saveRt.anchorMax = new Vector2(0.95f, 0.19f);
            saveRt.offsetMin = Vector2.zero;
            saveRt.offsetMax = Vector2.zero;
            saveBtn.onClick.AddListener(SaveNameEditor);

            _editorRoot.SetActive(false);
        }

        // The quit confirm: a centred card over a dim
        // backdrop, built once and toggled, on the canvas
        // like the name editor so it overlays every tab
        // the bar shows on. Confirming saves first, then
        // quits — in the Editor it stops Play instead
        // (Application.Quit is a no-op there).
        private void BuildQuitConfirm(Canvas canvas)
        {
            _quitRoot = UIHelpers.Panel(canvas.gameObject, "QuitConfirm",
                new Color(0f, 0f, 0f, 0.55f), new Vector2(0, 0), new Vector2(1, 1),
                Vector2.zero, Vector2.zero);
            var card = UIHelpers.Panel(_quitRoot, "Card", UIHelpers.Hex("#1D2A3D"),
                new Vector2(0.36f, 0.38f), new Vector2(0.64f, 0.62f),
                Vector2.zero, Vector2.zero);
            UIHelpers.LabelInRect(card, "Title", "QUIT GAME?", 30, Color.white,
                new Rect(0.05f, 0.62f, 0.95f, 0.92f), TextAnchor.MiddleCenter);
            var body = UIHelpers.LabelInRect(card, "Body", "Your progress is saved.", 20,
                new Color(0.72f, 0.78f, 0.90f), new Rect(0.05f, 0.42f, 0.95f, 0.62f),
                TextAnchor.MiddleCenter);
            body.raycastTarget = false;

            var cancelBtn = UIHelpers.Button(card, "CancelQuit", "CANCEL", 26,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var cancelRt = cancelBtn.GetComponent<RectTransform>();
            cancelRt.anchorMin = new Vector2(0.05f, 0.08f);
            cancelRt.anchorMax = new Vector2(0.48f, 0.34f);
            cancelRt.offsetMin = Vector2.zero;
            cancelRt.offsetMax = Vector2.zero;
            cancelBtn.onClick.AddListener(CloseQuitConfirm);

            var quitBtn = UIHelpers.Button(card, "ConfirmQuit", "QUIT", 26,
                UIHelpers.Hex("#D32F2F"), Color.white);
            var quitRt2 = quitBtn.GetComponent<RectTransform>();
            quitRt2.anchorMin = new Vector2(0.52f, 0.08f);
            quitRt2.anchorMax = new Vector2(0.95f, 0.34f);
            quitRt2.offsetMin = Vector2.zero;
            quitRt2.offsetMax = Vector2.zero;
            quitBtn.onClick.AddListener(QuitGame);

            _quitRoot.SetActive(false);
        }

        private void OpenQuitConfirm()
        {
            if (_quitRoot != null) _quitRoot.SetActive(true);
        }

        private void CloseQuitConfirm()
        {
            if (_quitRoot != null) _quitRoot.SetActive(false);
        }

        private void QuitGame()
        {
            if (_controller != null) _controller.SaveGame();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Tour lock (Patrick 2026-12-05): while
        /// the onboarding tour runs, the name editor offers
        /// SAVE only — ACCOUNT (which can reach sign-out and
        /// account deletion) and CANCEL are disabled, so a
        /// first-time player at the Step 0 rename can't wander
        /// into account management mid-tour. The TutorialView
        /// drives this through the Bootstrap, on the same
        /// schedule as the INBOX/SHOP locks; SAVE stays live
        /// (the field is pre-filled, so at later steps SAVE is
        /// also the way out of the panel).</summary>
        public void SetNameEditorLocked(bool locked)
        {
            _nameEditorLocked = locked;
            ApplyNameEditorLock();
        }

        private void ApplyNameEditorLock()
        {
            SetEditorButtonEnabled(_accountBtn, !_nameEditorLocked);
            SetEditorButtonEnabled(_cancelNameBtn, !_nameEditorLocked);
        }

        private static void SetEditorButtonEnabled(Button btn, bool enabled)
        {
            if (btn == null) return;
            btn.interactable = enabled;
            var img = btn.GetComponent<Image>();
            if (img != null) img.color = enabled ? UIHelpers.Hex("#2A3B52") : UIHelpers.Hex("#12161D");
            var label = btn.GetComponentInChildren<Text>();
            if (label != null) label.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        private void OpenNameEditor()
        {
            if (_editorRoot == null || _controller == null) return;
            _editorHint.text = "";
            _nameInput.text = _controller.State.Username ?? "";
            _editorRoot.SetActive(true);
            ApplyNameEditorLock();
            _nameInput.ActivateInputField();
        }

        private void CloseNameEditor()
        {
            if (_editorRoot != null) _editorRoot.SetActive(false);
        }

        private void OpenAccountPanel()
        {
            if (AccountManager == null || _canvas == null) return;
            if (_accountPanel == null)
            {
                var go = new GameObject("AccountPanelView");
                _accountPanel = go.AddComponent<AccountPanelView>();
                _accountPanel.Build(_canvas, AccountManager);
            }
            CloseNameEditor();
            _accountPanel.Show();
        }

        private void SaveNameEditor()
        {
            var name = (_nameInput.text ?? "").Trim();
            if (name.Length == 0)
            {
                _editorHint.text = "Name can't be empty.";
                return;
            }
            _controller.State.Username = name;
            _controller.SaveGame();
            _controller.NotifyChanged();
            CloseNameEditor();
            Refresh();
        }

        public void Refresh()
        {
            if (_controller == null || _biomassText == null) return;
            var s = _controller.State;
            _biomassText.text = _bioHasIcon ? Fmt(s.Biomass) : $"BIO {Fmt(s.Biomass)}";
            _alloyText.text = _alloyHasIcon ? Fmt(s.Alloy) : $"ALLOY {Fmt(s.Alloy)}";
            _heliumText.text = _heliumHasIcon ? Fmt(s.Helium3) : $"He-3 {Fmt(s.Helium3)}";
            // Energy (2026-12-04 HUD pass): icon mode shows
            // "current / cap" with the reserve appended when
            // it holds anything (the reserve is spent after
            // the bar); the sub-line counts down to the
            // midnight refill — Refresh runs ~1/second, so
            // the countdown ticks. Text mode keeps the old
            // NRG form.
            int cap = _controller.Balance.MaxEnergyFor(s.NexusLevel);
            if (_energyHasIcon)
            {
                _energyText.text = s.EnergyReserve > 0
                    ? $"{Fmt(s.Energy)} / {Fmt(cap)} +{Fmt(s.EnergyReserve)}"
                    : $"{Fmt(s.Energy)} / {Fmt(cap)}";
            }
            else
            {
                _energyText.text = s.EnergyReserve > 0
                    ? $"NRG {s.Energy} +{s.EnergyReserve}"
                    : $"NRG {s.Energy}";
            }
            if (_energySubText != null)
            {
                if (s.Energy >= cap)
                {
                    _energySubText.text = "Full";
                }
                else
                {
                    var now = DateTime.Now;
                    var span = now.Date.AddDays(1) - now;
                    _energySubText.text = $"Refills {span.Hours:00}:{span.Minutes:00}:{span.Seconds:00}";
                }
            }
            // Refresh() already runs on every OnStateChanged (Bootstrap
            // RefreshAll, once a second plus every NotifyChanged), so
            // the level updates after upgrades and research
            // completions with no new event.
            if (_nameText != null)
            {
                int level = _controller.PlayerLevel != null ? _controller.PlayerLevel.Level() : 0;
                // DEV kit code (Patrick 2026-11-30): while a
                // lair test kit is active, the name carries
                // its stage so it's visible at a glance.
                // Release-gated (2026-12-01): the [DEV n]
                // form exists only in Editor / dev builds.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _nameText.text = BossLairView.DevKitStage > 0
                    ? $"{s.EffectiveUsername} ({level}) [DEV {BossLairView.DevKitStage}]"
                    : $"{s.EffectiveUsername} ({level})";
#else
                _nameText.text = $"{s.EffectiveUsername} ({level})";
#endif
                if (_rankPips.Count > 0)
                {
                    int filled = Mathf.Clamp(level / 10 + 1, 1, 5);
                    for (int i = 0; i < _rankPips.Count; i++)
                        if (_rankPips[i] != null)
                            _rankPips[i].color = i < filled
                                ? new Color(0.95f, 0.78f, 0.30f, 1f)
                                : new Color(0.25f, 0.28f, 0.35f, 1f);
                }
            }
            if (_inboxButton != null)
            {
                int unread = UnreadCountProvider != null ? UnreadCountProvider() : 0;
                if (_inboxHasIcon)
                {
                    // Icon mode: the count rides the badge.
                    if (_inboxBadge != null)
                    {
                        _inboxBadge.SetActive(unread > 0);
                        if (_inboxBadgeText != null)
                            _inboxBadgeText.text = unread > 0 ? unread.ToString() : "";
                    }
                }
                else
                {
                    var t = _inboxButton.GetComponentInChildren<Text>();
                    if (t != null) t.text = unread > 0 ? $"INBOX ({unread})" : "INBOX";
                }
                var img = _inboxButton.GetComponent<Image>();
                if (img != null) img.color = unread > 0 ? UIHelpers.Hex("#8A6D1F") : UIHelpers.Hex("#2A3B52");
            }
        }
    }
}
