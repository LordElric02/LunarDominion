using System;
using LunarDominion.Accounts;
using LunarDominion.Core;
using LunarDominion.Progression;
using UnityEngine;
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
        private Button _inboxButton;
        private Button _shopButton;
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

        public void SetShopVisible(bool visible)
        {
            if (_shopButton != null) _shopButton.gameObject.SetActive(visible);
        }

        public void SetShopEnabled(bool enabled)
        {
            if (_shopButton == null) return;
            _shopButton.interactable = enabled;
            var img = _shopButton.GetComponent<Image>();
            if (img != null) img.color = enabled ? UIHelpers.Hex("#2A3B52") : UIHelpers.Hex("#12161D");
            var label = _shopButton.GetComponentInChildren<Text>();
            if (label != null) label.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.35f);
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

            // Four chips share the remaining 75% in one row (18.75%
            // each, ~360px per chip — the longest chip, "ALLOY
            // 1,389,000", is ~250px at font 30). The PWR chip was
            // removed 2026-11-07 — power may be shown on a player
            // profile page later, not on this screen.
            _biomassText = UIHelpers.LabelInRect(bar, "Biomass", "", 30,
                UIHelpers.Hex("#7ED957"), new Rect(0.24f, 0.05f, 0.4275f, 0.95f), TextAnchor.MiddleCenter);
            _alloyText = UIHelpers.LabelInRect(bar, "Alloy", "", 30,
                UIHelpers.Hex("#C0C8D0"), new Rect(0.4275f, 0.05f, 0.615f, 0.95f), TextAnchor.MiddleCenter);
            _heliumText = UIHelpers.LabelInRect(bar, "Helium", "", 30,
                UIHelpers.Hex("#5AD1E6"), new Rect(0.615f, 0.05f, 0.8025f, 0.95f), TextAnchor.MiddleCenter);
            _energyText = UIHelpers.LabelInRect(bar, "Energy", "", 30,
                UIHelpers.Hex("#FFD166"), new Rect(0.8025f, 0.05f, 0.8725f, 0.95f), TextAnchor.MiddleCenter);
            // Shop button, right of the energy chip (2026-11-30);
            // the energy chip gave up its right edge for it.
            // Square since 2026-12-04 (Patrick's icon-with-
            // badge reference): side = the buttons' height,
            // 0.72 x 140 = 100.8 units = 0.0525 of the bar.
            _shopButton = UIHelpers.Button(bar, "Shop", "SHOP", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var shopRt = _shopButton.GetComponent<RectTransform>();
            shopRt.anchorMin = new Vector2(0.88f, 0.14f);
            shopRt.anchorMax = new Vector2(0.9325f, 0.86f);
            shopRt.offsetMin = Vector2.zero;
            shopRt.offsetMax = Vector2.zero;
            _shopButton.onClick.AddListener(() => OnShopClicked?.Invoke());
            // Storefront icon (Patrick's pick, 2026-11-30)
            // replaces the SHOP text when installed.
            AddButtonIcon(_shopButton, "Textures/ShopIcon");
            // Inbox button, right of the shop button (Patrick
            // 2026-11-15). The label carries the unread count when
            // there is one; Refresh keeps it current.
            _inboxButton = UIHelpers.Button(bar, "Inbox", "INBOX", 22,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var inboxRt = _inboxButton.GetComponent<RectTransform>();
            inboxRt.anchorMin = new Vector2(0.9375f, 0.14f);
            inboxRt.anchorMax = new Vector2(0.99f, 0.86f);
            inboxRt.offsetMin = Vector2.zero;
            inboxRt.offsetMax = Vector2.zero;
            _inboxButton.onClick.AddListener(() => OnInboxClicked?.Invoke());
            // Silver-envelope icon (Patrick's pick,
            // 2026-11-30) replaces the INBOX text when
            // installed; the unread count moves to a red
            // disc badge on the button's top-right corner.
            _inboxHasIcon = AddButtonIcon(_inboxButton, "Textures/InboxIcon");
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
            BuildNameEditor(canvas);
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

            var cancelBtn = UIHelpers.Button(card, "CancelName", "CANCEL", 26,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var cancelRt = cancelBtn.GetComponent<RectTransform>();
            cancelRt.anchorMin = new Vector2(0.05f, 0.04f);
            cancelRt.anchorMax = new Vector2(0.48f, 0.19f);
            cancelRt.offsetMin = Vector2.zero;
            cancelRt.offsetMax = Vector2.zero;
            cancelBtn.onClick.AddListener(CloseNameEditor);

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

        private void OpenNameEditor()
        {
            if (_editorRoot == null || _controller == null) return;
            _editorHint.text = "";
            _nameInput.text = _controller.State.Username ?? "";
            _editorRoot.SetActive(true);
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
            _biomassText.text = $"BIO {s.Biomass}";
            _alloyText.text = $"ALLOY {s.Alloy}";
            _heliumText.text = $"He-3 {s.Helium3}";
            // Energy economy (2026-11-28): the bar number,
            // with a +reserve suffix when the reserve holds
            // anything — the reserve is spent after the bar.
            _energyText.text = s.EnergyReserve > 0
                ? $"NRG {s.Energy} +{s.EnergyReserve}"
                : $"NRG {s.Energy}";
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
