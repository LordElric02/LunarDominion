using System;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Hero gear overlay. Layout redesigned 2026-11-28
    /// (Patrick's paper-doll reference): deep-space navy with cyan
    /// accents; the hero's portrait sits in a glowing ring at the
    /// centre, three equipped slots down each side (Weapon /
    /// Helmet / Shield left, Gauntlet / Breastplate / Shoes
    /// right), the selected piece's card on the right, and the
    /// inventory as a two-column band underneath with the slot
    /// filter chips above it. Every mutation saves immediately
    /// and notifies, so the Heroes menu behind shows the new
    /// numbers on close. Presentation only — all rules live in
    /// GearService.</summary>
    public class GearPanelView
    {
        private GameController _controller;
        private Action _onChanged;

        private GameObject _root;
        private Text _title;
        private Text _salvage;
        private GameObject _slotsLeft;
        private GameObject _slotsRight;
        private RawImage _portrait;
        private Text _portraitFallback;
        private Text _heroName;
        private Text _heroStats;
        private GameObject _filterRoot;
        private GameObject _listContent;
        private RectTransform _listContentRt;
        private Text _listHeader;
        private Button _scrapAll1;
        private Button _scrapAll2;
        private Text _detailTitle;
        private Text _detailBody;
        private Button _equipBtn;
        private Button _levelBtn;
        private Button _scrapBtn;
        private Button _lockBtn;

        private UnitDefinition _hero;
        private int _portraitForId;
        private int _selectedPieceId;
        private int _slotFilter = -1;   // -1 = all slots, -2 = unequipped only
        private int _scrapArmStar;      // 0 = disarmed; else the armed scrap-all star cap

        private static readonly string[] ShortSlotNames = { "Wpn", "Helm", "Shld", "Gaunt", "Plate", "Shoes" };

        private static Sprite _ringSprite;
        private static Sprite _discSprite;
        private static Sprite _glowSprite;

        public bool IsOpen => _root != null && _root.activeSelf;
        public bool HasSelection => _selectedPieceId > 0;

        private static Color StarColor(int star)
        {
            switch (Math.Max(1, Math.Min(4, star)))
            {
                case 2: return UIHelpers.Hex("#4CAF6D");
                case 3: return UIHelpers.Hex("#4A90D9");
                case 4: return UIHelpers.Hex("#9B59D0");
                default: return UIHelpers.Hex("#8A93A3");
            }
        }

        // The glowing ring and the portrait disc are drawn in
        // code (no shipped art): a 256px texture whose alpha is
        // a ring band / a filled circle, turned into a sprite.
        private static Sprite RingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            float c = (s - 1) / 2f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = d >= 0.90f && d <= 0.995f ? 1f : 0f;
                    px[y * s + x] = new Color(0.22f, 0.78f, 0.94f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }

        private static Sprite DiscSprite()
        {
            if (_discSprite != null) return _discSprite;
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            float c = (s - 1) / 2f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    px[y * s + x] = new Color(1f, 1f, 1f, d <= 0.995f ? 1f : 0f);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _discSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
            return _discSprite;
        }

        // A soft radial glow (bright centre fading out) laid
        // behind icons and the portrait so the dark gear art
        // lifts off its plate — the reference screens Patrick
        // likes all back their items with light. White here;
        // the tint/alpha rides on the Image colour.
        private static Sprite GlowSprite()
        {
            if (_glowSprite != null) return _glowSprite;
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            float c = (s - 1) / 2f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01(1f - d);
                    px[y * s + x] = new Color(1f, 1f, 1f, a * a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _glowSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
            return _glowSprite;
        }

        // One glow layer filling (most of) a parent rect.
        private static void AddGlow(GameObject parent, Rect anchors, Color color)
        {
            var go = new GameObject("Glow", typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = GlowSprite();
            img.color = color;
            img.raycastTarget = false;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(anchors.x, anchors.y);
            rt.anchorMax = new Vector2(anchors.width, anchors.height);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static Texture2D HeroPortraitTexture(UnitId id)
        {
            string path;
            switch (id)
            {
                case UnitId.HeroReyes: path = "Textures/HeroIcon_Reyes"; break;
                case UnitId.HeroVega: path = "Textures/HeroIcon_Vega"; break;
                case UnitId.HeroOkafor: path = "Textures/HeroIcon_Okafor"; break;
                case UnitId.HeroWard: path = "Textures/HeroIcon_Ward"; break;
                default: return null;
            }
            return Resources.Load<Texture2D>(path);
        }

        public void Build(GameObject parent, GameController controller, Action onChanged)
        {
            _controller = controller;
            _onChanged = onChanged;

            _root = UIHelpers.Panel(parent, "GearPanel", UIHelpers.Hex("#050D20"),
                new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.96f), Vector2.zero, Vector2.zero);
            _root.GetComponent<Image>().color = new Color(0.02f, 0.05f, 0.125f, 1f);
            // Fully opaque backdrop: the open stage area has no
            // child panels, and the Heroes list behind must not
            // read through it (seen 2026-11-28).
            var backdrop = UIHelpers.Panel(_root, "GearBackdrop", UIHelpers.Hex("#050D20"),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            backdrop.GetComponent<Image>().raycastTarget = false;

            _title = UIHelpers.LabelInRect(_root, "GearTitle", "GEAR", 30, UIHelpers.Hex("#E8F4FF"),
                new Rect(0.03f, 0.92f, 0.62f, 0.99f));
            _salvage = UIHelpers.LabelInRect(_root, "GearSalvage", "", 26, UIHelpers.Hex("#FFD166"),
                new Rect(0.55f, 0.92f, 0.85f, 0.99f), TextAnchor.MiddleRight);
            var closeBtn = UIHelpers.Button(_root, "GearClose", "CLOSE", 24,
                UIHelpers.Hex("#13294D"), UIHelpers.Hex("#BFE3F5"));
            Place(closeBtn, 0.87f, 0.915f, 0.97f, 0.985f);
            closeBtn.onClick.AddListener(Close);
            _closeBtnRect = closeBtn.GetComponent<RectTransform>();

            // ---- Stage: slot columns + hero centre ----
            _slotsLeft = ColumnRoot("GearSlotsLeft", 0.035f, 0.115f);
            _slotsRight = ColumnRoot("GearSlotsRight", 0.495f, 0.575f);

            // Stage light (2026-11-30): a halo behind the ring
            // plus a flat lit "floor" ellipse under the portrait,
            // the two light shapes the reference hero screens use
            // to make the centre figure pop.
            AddGlow(_root, new Rect(0.180f, 0.530f, 0.430f, 0.920f),
                new Color(0.30f, 0.70f, 0.95f, 0.38f));
            AddGlow(_root, new Rect(0.165f, 0.495f, 0.445f, 0.605f),
                new Color(0.30f, 0.75f, 1.00f, 0.30f));

            var ringGo = new GameObject("HeroRing", typeof(RectTransform));
            ringGo.transform.SetParent(_root.transform, false);
            var ringRt = ringGo.GetComponent<RectTransform>();
            ringRt.anchorMin = new Vector2(0.215f, 0.565f);
            ringRt.anchorMax = new Vector2(0.395f, 0.885f);
            ringRt.offsetMin = Vector2.zero;
            ringRt.offsetMax = Vector2.zero;
            var ringImg = ringGo.AddComponent<Image>();
            ringImg.sprite = RingSprite();
            ringImg.raycastTarget = false;

            var discGo = new GameObject("HeroPortrait", typeof(RectTransform));
            discGo.transform.SetParent(_root.transform, false);
            var discRt = discGo.GetComponent<RectTransform>();
            discRt.anchorMin = new Vector2(0.240f, 0.605f);
            discRt.anchorMax = new Vector2(0.370f, 0.845f);
            discRt.offsetMin = Vector2.zero;
            discRt.offsetMax = Vector2.zero;
            var discImg = discGo.AddComponent<Image>();
            discImg.sprite = DiscSprite();
            discImg.color = UIHelpers.Hex("#0D2142");
            discImg.raycastTarget = false;
            var mask = discGo.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            var portraitGo = new GameObject("PortraitTex", typeof(RectTransform));
            portraitGo.transform.SetParent(discGo.transform, false);
            var portraitRt = portraitGo.GetComponent<RectTransform>();
            portraitRt.anchorMin = Vector2.zero;
            portraitRt.anchorMax = Vector2.one;
            portraitRt.offsetMin = Vector2.zero;
            portraitRt.offsetMax = Vector2.zero;
            _portrait = portraitGo.AddComponent<RawImage>();
            _portrait.raycastTarget = false;
            _portraitFallback = UIHelpers.LabelInRect(discGo, "PortraitInitial", "", 64,
                UIHelpers.Hex("#BFE3F5"), new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _portraitFallback.raycastTarget = false;

            _heroName = UIHelpers.LabelInRect(_root, "GearHeroName", "", 25, UIHelpers.Hex("#E8F4FF"),
                new Rect(0.135f, 0.485f, 0.475f, 0.555f), TextAnchor.MiddleCenter);
            _heroStats = UIHelpers.LabelInRect(_root, "GearHeroStats", "", 21, UIHelpers.Hex("#9CC4E8"),
                new Rect(0.135f, 0.42f, 0.475f, 0.485f), TextAnchor.MiddleCenter);

            // ---- Detail card (right) ----
            var frame = UIHelpers.Panel(_root, "GearDetailFrame", UIHelpers.Hex("#2E7CC4"),
                new Vector2(0.595f, 0.40f), new Vector2(0.97f, 0.90f), Vector2.zero, Vector2.zero);
            var detail = UIHelpers.Panel(frame, "GearDetail", UIHelpers.Hex("#091933"),
                Vector2.zero, Vector2.one, new Vector2(2f, 2f), new Vector2(-2f, -2f));
            _detailTitle = UIHelpers.LabelInRect(detail, "PieceTitle", "", 26, UIHelpers.Hex("#E8F4FF"),
                new Rect(0.05f, 0.90f, 0.95f, 0.98f));
            _detailBody = UIHelpers.LabelInRect(detail, "PieceBody", "", 20, UIHelpers.Hex("#C0D6EE"),
                new Rect(0.05f, 0.43f, 0.95f, 0.90f), TextAnchor.UpperLeft);
            _detailBody.verticalOverflow = VerticalWrapMode.Overflow;
            _equipBtn = UIHelpers.Button(detail, "PieceEquip", "EQUIP", 24,
                UIHelpers.Hex("#2A6FBF"), UIHelpers.Hex("#FFFFFF"));
            Place(_equipBtn, 0.05f, 0.315f, 0.95f, 0.405f);
            _equipBtn.onClick.AddListener(OnEquipClicked);
            _levelBtn = UIHelpers.Button(detail, "PieceLevel", "LEVEL UP", 24,
                UIHelpers.Hex("#3A2E10"), UIHelpers.Hex("#FFD166"));
            Place(_levelBtn, 0.05f, 0.215f, 0.95f, 0.305f);
            _levelBtn.onClick.AddListener(OnLevelClicked);
            _scrapBtn = UIHelpers.Button(detail, "PieceScrap", "SCRAP", 22,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapBtn, 0.05f, 0.115f, 0.47f, 0.205f);
            _scrapBtn.onClick.AddListener(OnScrapClicked);
            _lockBtn = UIHelpers.Button(detail, "PieceLock", "LOCK", 22,
                UIHelpers.Hex("#26303A"), UIHelpers.Hex("#C0C8D0"));
            Place(_lockBtn, 0.53f, 0.115f, 0.95f, 0.205f);
            _lockBtn.onClick.AddListener(OnLockClicked);
            UIHelpers.LabelInRect(detail, "PieceHint",
                "Locked pieces can't be scrapped. Equipping a piece another hero wears moves it.",
                17, UIHelpers.Hex("#5F7A99"), new Rect(0.05f, 0.02f, 0.95f, 0.10f));

            // ---- Inventory band ----
            _listHeader = UIHelpers.LabelInRect(_root, "InvHeader", "INVENTORY", 21, UIHelpers.Hex("#9CC4E8"),
                new Rect(0.03f, 0.325f, 0.20f, 0.385f));
            _filterRoot = new GameObject("GearFilters", typeof(RectTransform));
            _filterRoot.transform.SetParent(_root.transform, false);
            var filterRt = _filterRoot.GetComponent<RectTransform>();
            filterRt.anchorMin = new Vector2(0.21f, 0.325f);
            filterRt.anchorMax = new Vector2(0.66f, 0.385f);
            filterRt.offsetMin = Vector2.zero;
            filterRt.offsetMax = Vector2.zero;

            _scrapAll1 = UIHelpers.Button(_root, "ScrapAll1", "SCRAP ALL 1★", 19,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapAll1, 0.675f, 0.325f, 0.82f, 0.385f);
            _scrapAll1.onClick.AddListener(() => OnScrapAll(1));
            _scrapAll2 = UIHelpers.Button(_root, "ScrapAll2", "SCRAP ALL ≤2★", 19,
                UIHelpers.Hex("#33302A"), UIHelpers.Hex("#D8C58F"));
            Place(_scrapAll2, 0.83f, 0.325f, 0.97f, 0.385f);
            _scrapAll2.onClick.AddListener(() => OnScrapAll(2));

            var listPanel = UIHelpers.Panel(_root, "GearListPanel", UIHelpers.Hex("#081426"),
                new Vector2(0.03f, 0.045f), new Vector2(0.97f, 0.315f), Vector2.zero, Vector2.zero);
            listPanel.AddComponent<RectMask2D>();
            var scroll = listPanel.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _listContent = new GameObject("GearListContent", typeof(RectTransform));
            _listContent.transform.SetParent(listPanel.transform, false);
            _listContentRt = _listContent.GetComponent<RectTransform>();
            _listContentRt.anchorMin = new Vector2(0f, 1f);
            _listContentRt.anchorMax = new Vector2(1f, 1f);
            _listContentRt.pivot = new Vector2(0.5f, 1f);
            _listContentRt.offsetMin = Vector2.zero;
            _listContentRt.offsetMax = Vector2.zero;
            scroll.viewport = listPanel.GetComponent<RectTransform>();
            scroll.content = _listContentRt;

            _guideChevron = UIHelpers.LabelInRect(_root, "TourGuideChevron", "▼", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _guideChevron.raycastTarget = false;
            _guideChevron.horizontalOverflow = HorizontalWrapMode.Overflow;
            _guideChevron.verticalOverflow = VerticalWrapMode.Overflow;
            var ggrt = _guideChevron.GetComponent<RectTransform>();
            ggrt.anchorMin = new Vector2(0.5f, 0.5f);
            ggrt.anchorMax = new Vector2(0.5f, 0.5f);
            ggrt.sizeDelta = new Vector2(70f, 50f);
            _guideChevron.gameObject.SetActive(false);

            // Second chevron (Patrick 2026-12-15): the
            // demo discussion lines point at BOTH
            // practice blades at once, one arrow each.
            _guideChevron2 = UIHelpers.LabelInRect(_root, "TourGuideChevron2", "▼", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _guideChevron2.raycastTarget = false;
            _guideChevron2.horizontalOverflow = HorizontalWrapMode.Overflow;
            _guideChevron2.verticalOverflow = VerticalWrapMode.Overflow;
            var ggrt2 = _guideChevron2.GetComponent<RectTransform>();
            ggrt2.anchorMin = new Vector2(0.5f, 0.5f);
            ggrt2.anchorMax = new Vector2(0.5f, 0.5f);
            ggrt2.sizeDelta = new Vector2(70f, 50f);
            _guideChevron2.gameObject.SetActive(false);

            _root.SetActive(false);
        }

        private GameObject ColumnRoot(string name, float x0, float x1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, 0.40f);
            rt.anchorMax = new Vector2(x1, 0.90f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        private static void Place(Button button, float x0, float y0, float x1, float y1)
        {
            var rt = button.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void Place(Transform t, float x0, float y0, float x1, float y1)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetButtonText(Button button, string text)
        {
            var t = button.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        public void Open(UnitDefinition hero)
        {
            _hero = hero;
            _selectedPieceId = 0;
            _slotFilter = -1;
            _scrapArmStar = 0;
            _portraitForId = 0;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            Rebuild();
            TryAutoSelectDemo();
        }

        public void Close()
        {
            _root.SetActive(false);
            _onChanged?.Invoke();
        }

        private GearService Gear => _controller != null ? _controller.Gear : null;

        private OwnedUnit HeroUnit()
        {
            if (_hero == null || _controller == null || _controller.State == null) return null;
            return _controller.State.Heroes.Find(h => h.Id == _hero.Id);
        }

        private string HeroName(int unitId)
        {
            var def = _controller != null && _controller.UnitDefinitions != null
                ? _controller.UnitDefinitions.Find(d => (int)d.Id == unitId) : null;
            return def != null ? def.DisplayName : "another hero";
        }

        private void Changed()
        {
            _controller.SaveGame();
            _controller.NotifyChanged();
            Rebuild();
        }

        // ================= Rebuild =================

        private void Rebuild()
        {
            if (_hero == null || Gear == null) return;
            var unit = HeroUnit();
            _title.text = $"GEAR — {_hero.DisplayName}";
            _salvage.text = $"Salvage: {Gear.Salvage}";
            BuildHeroCentre(unit);
            BuildSlots(unit);
            BuildFilters();
            BuildList(unit);
            BuildDetail(unit);
            SetButtonText(_scrapAll1, _scrapArmStar == 1 ? "TAP AGAIN TO CONFIRM" : "SCRAP ALL 1★");
            SetButtonText(_scrapAll2, _scrapArmStar == 2 ? "TAP AGAIN TO CONFIRM" : "SCRAP ALL ≤2★");
            UpdateGuideTarget();
        }

        private void BuildHeroCentre(OwnedUnit unit)
        {
            if (_portraitForId != (int)_hero.Id)
            {
                _portraitForId = (int)_hero.Id;
                var tex = HeroPortraitTexture(_hero.Id);
                _portrait.texture = tex;
                _portrait.gameObject.SetActive(tex != null);
                _portraitFallback.gameObject.SetActive(tex == null);
                if (tex == null && _hero.DisplayName.Length > 0)
                    _portraitFallback.text = _hero.DisplayName.Substring(0, 1);
            }
            _heroName.text = _hero.DisplayName + (unit != null ? $" — Lv {unit.Level}" : "");
            if (unit == null)
            {
                _heroStats.text = "";
                return;
            }
            int level = Math.Max(1, unit.Level);
            int hp = Mathf.RoundToInt(UnitStats.ScaledHealth(_hero, level));
            int atk = Mathf.RoundToInt(UnitStats.ScaledAttack(_hero, level));
            int def = Mathf.RoundToInt(UnitStats.ScaledDefense(_hero, level));
            int spd = UnitStats.ScaledSpeed(_hero, level);
            var bonuses = Gear.TotalBonuses((int)_hero.Id);
            GearService.ApplyBonuses(bonuses, ref hp, ref atk, ref def);
            spd += bonuses.Speed;
            _heroStats.text = $"HP {hp} · ATK {atk} · DEF {def} · SPD {spd}";
        }

        private void BuildSlots(OwnedUnit unit)
        {
            BuildSlotColumn(_slotsLeft, 0);
            BuildSlotColumn(_slotsRight, 3);
        }

        // Slots firstSlot..firstSlot+2 stacked in one column.
        // A tile is a framed square: the button's own face is the
        // frame colour, an inset plate carries the icon, and a
        // tag strip along the bottom names the grade or "empty".
        private void BuildSlotColumn(GameObject columnRoot, int firstSlot)
        {
            for (int i = columnRoot.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(columnRoot.transform.GetChild(i).gameObject);
            int heroId = (int)_hero.Id;
            for (int k = 0; k < 3; k++)
            {
                int s = firstSlot + k;
                var slot = (GearSlot)s;
                var piece = Gear.EquippedPiece(heroId, slot);
                bool selected = piece != null && piece.Id == _selectedPieceId;
                Color frame = piece == null ? UIHelpers.Hex("#2E5A84")
                    : selected ? UIHelpers.Hex("#FFD54A")
                    : UIHelpers.Hex("#37E0C8");
                var btn = UIHelpers.Button(columnRoot, "Slot" + slot, "", 18, frame, UIHelpers.Hex("#E8F4FF"));
                var rt = btn.GetComponent<RectTransform>();
                float top = 1f - k * (1f / 3f);
                float bottom = 1f - (k + 1) * (1f / 3f);
                rt.anchorMin = new Vector2(0f, bottom);
                rt.anchorMax = new Vector2(1f, top);
                rt.offsetMin = new Vector2(2f, 4f);
                rt.offsetMax = new Vector2(-2f, -4f);

                var plate = UIHelpers.Panel(btn.gameObject, "Plate",
                    piece != null ? UIHelpers.Hex("#1B3A5F") : UIHelpers.Hex("#12283F"),
                    Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));
                plate.GetComponent<Image>().raycastTarget = false;

                // Equipped slots are backed with light; empty
                // slots get none — the ghost treatment (option A,
                // Patrick 2026-11-30): a dark blue-grey silhouette
                // of the item, so worn gear reads at a glance.
                if (piece != null)
                    AddGlow(plate, new Rect(0.02f, 0.08f, 0.98f, 0.99f),
                        new Color(0.45f, 0.85f, 1.00f, 0.50f));

                var tex = Resources.Load<Texture2D>($"Textures/Gear/{slot}");
                if (tex != null)
                {
                    var iconGo = new GameObject("Icon", typeof(RectTransform));
                    iconGo.transform.SetParent(plate.transform, false);
                    var raw = iconGo.AddComponent<RawImage>();
                    raw.texture = tex;
                    raw.raycastTarget = false;
                    if (piece == null) raw.color = new Color(0.22f, 0.30f, 0.45f, 0.90f);
                    var iconRt = iconGo.GetComponent<RectTransform>();
                    iconRt.anchorMin = new Vector2(0.16f, 0.24f);
                    iconRt.anchorMax = new Vector2(0.84f, 0.94f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                }
                var tag = UIHelpers.LabelInRect(plate, "Tag",
                    piece != null ? $"{piece.Star}★ +{piece.Level}" : "empty",
                    17, piece != null ? StarColor(piece.Star) : UIHelpers.Hex("#7FA8CC"),
                    new Rect(0f, 0.01f, 1f, 0.23f), TextAnchor.MiddleCenter);
                tag.raycastTarget = false;

                if (piece != null)
                {
                    int pieceId = piece.Id;
                    btn.onClick.AddListener(() => { _selectedPieceId = pieceId; _scrapArmStar = 0; Rebuild(); });
                }
                else
                {
                    int slotIndex = s;
                    btn.onClick.AddListener(() => { _slotFilter = slotIndex; _selectedPieceId = 0; _scrapArmStar = 0; Rebuild(); });
                }
            }
        }

        private void BuildFilters()
        {
            for (int i = _filterRoot.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_filterRoot.transform.GetChild(i).gameObject);
            // Chips: All, the six slots, then Unequipped
            // (filter value -2: worn by nobody) — Patrick
            // 2026-11-30.
            for (int c = 0; c < 8; c++)
            {
                int filter = c == 0 ? -1 : c == 7 ? -2 : c - 1;
                string text = filter == -1 ? "All" : filter == -2 ? "Unequipped" : ShortSlotNames[filter];
                bool active = _slotFilter == filter;
                var btn = UIHelpers.Button(_filterRoot, "Filter" + text, text, 18,
                    active ? UIHelpers.Hex("#37C8F0") : UIHelpers.Hex("#0D2142"),
                    active ? UIHelpers.Hex("#06222B") : UIHelpers.Hex("#BFE3F5"));
                var rt = btn.GetComponent<RectTransform>();
                float w = 1f / 8f;
                rt.anchorMin = new Vector2(c * w, 0f);
                rt.anchorMax = new Vector2((c + 1) * w, 1f);
                rt.offsetMin = new Vector2(2f, 2f);
                rt.offsetMax = new Vector2(-2f, -2f);
                if (filter == -2)
                {
                    var lbl = btn.GetComponentInChildren<Text>();
                    if (lbl != null) lbl.fontSize = 15;
                }
                btn.onClick.AddListener(() => { _slotFilter = filter; _scrapArmStar = 0; Rebuild(); });
            }
        }

        private void BuildList(OwnedUnit unit)
        {
            for (int i = _listContent.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_listContent.transform.GetChild(i).gameObject);
            int heroId = (int)_hero.Id;
            _firstFreeRowRect = null;
            _demoScrapRowRect = null;
            _demoKeeperRowRect = null;
            var pieces = new List<GearPiece>();
            foreach (var p in Gear.Inventory)
            {
                if (p == null) continue;
                if (p.EquippedHero == heroId) continue;   // shown in the slot columns
                if (_slotFilter >= 0 && p.Slot != _slotFilter) continue;
                if (_slotFilter == -2 && p.EquippedHero != 0) continue;   // Unequipped chip
                pieces.Add(p);
            }
            pieces.Sort((a, b) =>
            {
                int byStar = b.Star.CompareTo(a.Star);
                if (byStar != 0) return byStar;
                int byLevel = b.Level.CompareTo(a.Level);
                if (byLevel != 0) return byLevel;
                int bySlot = a.Slot.CompareTo(b.Slot);
                return bySlot != 0 ? bySlot : a.Id.CompareTo(b.Id);
            });
            _listHeader.text = _slotFilter >= 0
                ? $"{GearService.SlotName((GearSlot)_slotFilter).ToUpperInvariant()} ({pieces.Count})"
                : _slotFilter == -2
                    ? $"UNEQUIPPED ({pieces.Count})"
                    : $"INVENTORY ({pieces.Count})";
            if (pieces.Count == 0)
            {
                _listContentRt.sizeDelta = new Vector2(0f, 70f);
                var empty = UIHelpers.Label(_listContent, "EmptyNote",
                    "No gear here yet — win lair fights (and some camp fights) to earn gear.",
                    20, UIHelpers.Hex("#7FA8CC"));
                var ert = empty.GetComponent<RectTransform>();
                ert.anchorMin = new Vector2(0f, 1f);
                ert.anchorMax = new Vector2(1f, 1f);
                ert.offsetMin = new Vector2(12f, -58f);
                ert.offsetMax = new Vector2(-12f, -6f);
                empty.alignment = TextAnchor.MiddleCenter;
                return;
            }
            int rows = (pieces.Count + 1) / 2;
            _listContentRt.sizeDelta = new Vector2(0f, rows * 70f + 12f);
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                int col = i % 2;
                int row = i / 2;
                // Worn-by-another-hero rows get a warm
                // bronze shade at the SAME brightness as
                // the free rows' blue (Patrick 2026-11-30:
                // a different colour, not a dim — dimming
                // read as disabled).
                bool worn = piece.EquippedHero != 0;
                var rowBtn = UIHelpers.Button(_listContent, "Piece" + piece.Id, "", 22,
                    piece.Id == _selectedPieceId ? UIHelpers.Hex("#2A4E7A") : worn ? UIHelpers.Hex("#3D2C14") : UIHelpers.Hex("#1A3450"),
                    UIHelpers.Hex("#E8F4FF"));
                var rt = rowBtn.GetComponent<RectTransform>();
                if (_firstFreeRowRect == null && piece.EquippedHero == 0) _firstFreeRowRect = rt;
                if (piece.Id == _demoScrapId) _demoScrapRowRect = rt;
                else if (piece.Id == _demoKeeperId) _demoKeeperRowRect = rt;
                rt.anchorMin = new Vector2(col == 0 ? 0f : 0.505f, 1f);
                rt.anchorMax = new Vector2(col == 0 ? 0.495f : 1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(6f, -(6f + row * 70f + 64f));
                rt.offsetMax = new Vector2(-6f, -(6f + row * 70f));

                var iconTex = Resources.Load<Texture2D>($"Textures/Gear/Small/{(GearSlot)piece.Slot}")
                    ?? Resources.Load<Texture2D>($"Textures/Gear/{(GearSlot)piece.Slot}");
                if (iconTex != null)
                {
                    AddGlow(rowBtn.gameObject, new Rect(0.0f, 0.02f, 0.145f, 0.98f),
                        worn ? new Color(1.00f, 0.72f, 0.30f, 0.35f) : new Color(0.40f, 0.80f, 1.00f, 0.35f));
                    var iconGo = new GameObject("Icon", typeof(RectTransform));
                    iconGo.transform.SetParent(rowBtn.transform, false);
                    var raw = iconGo.AddComponent<RawImage>();
                    raw.texture = iconTex;
                    raw.color = worn ? new Color(1.00f, 0.84f, 0.60f) : Color.white;
                    raw.raycastTarget = false;
                    var iconRt = iconGo.GetComponent<RectTransform>();
                    iconRt.anchorMin = new Vector2(0.01f, 0.10f);
                    iconRt.anchorMax = new Vector2(0.13f, 0.90f);
                    iconRt.offsetMin = Vector2.zero;
                    iconRt.offsetMax = Vector2.zero;
                }
                var title = UIHelpers.LabelInRect(rowBtn.gameObject, "RowTitle",
                    $"{GearService.Describe(piece)} +{piece.Level} — {GearService.PrimaryText(piece)}",
                    22, StarColor(piece.Star), new Rect(0.15f, 0.48f, 0.98f, 0.97f));
                title.raycastTarget = false;
                var subs = new List<string>();
                for (int j = 0; j < 4; j++) subs.Add(GearService.SubText(piece, j));
                string tag = piece.Locked ? "  ·  LOCKED" : (piece.EquippedHero != 0 ? $"  ·  on {HeroName(piece.EquippedHero)}" : "");
                var sub = UIHelpers.LabelInRect(rowBtn.gameObject, "RowSub",
                    string.Join(" · ", subs) + $"  ·  Scrap {GearService.ScrapValue(piece.Star)}{tag}",
                    19, worn ? UIHelpers.Hex("#E0B36A") : UIHelpers.Hex("#9CC4E8"), new Rect(0.15f, 0.03f, 0.98f, 0.48f));
                sub.raycastTarget = false;
                int pieceId = piece.Id;
                rowBtn.onClick.AddListener(() => { _selectedPieceId = pieceId; _scrapArmStar = 0; Rebuild(); });
            }
        }

        private void BuildDetail(OwnedUnit unit)
        {
            var piece = _selectedPieceId > 0 ? Gear.Find(_selectedPieceId) : null;
            bool has = piece != null && unit != null;
            _equipBtn.gameObject.SetActive(has);
            _levelBtn.gameObject.SetActive(has);
            _scrapBtn.gameObject.SetActive(has);
            _lockBtn.gameObject.SetActive(has);
            if (!has)
            {
                _detailTitle.text = "NO PIECE SELECTED";
                _detailBody.text = "Tap a slot to see the worn piece, or a piece in the inventory to see its card and what it would change for this hero.";
                return;
            }
            int heroId = (int)_hero.Id;
            _detailTitle.text = $"{GearService.Describe(piece)} +{piece.Level}" + (piece.Locked ? "  [LOCKED]" : "");
            _detailTitle.color = StarColor(piece.Star);

            var lines = new List<string>();
            lines.Add($"Primary: {GearService.PrimaryText(piece)}");
            lines.Add($"{GearService.SubText(piece, 0)} · {GearService.SubText(piece, 1)}");
            lines.Add($"{GearService.SubText(piece, 2)} · {GearService.SubText(piece, 3)}");
            lines.Add(piece.EquippedHero == 0 ? "In the inventory."
                : piece.EquippedHero == heroId ? "Worn by this hero."
                : $"Worn by {HeroName(piece.EquippedHero)}.");
            lines.Add($"Scrap value: {GearService.ScrapValue(piece.Star)} Salvage");
            lines.Add(DeltaText(piece, unit));
            _detailBody.text = string.Join("\n", lines);

            if (piece.EquippedHero == heroId)
            {
                SetButtonText(_equipBtn, "UNEQUIP");
                UIHelpers.SetButtonEnabled(_equipBtn, true);
            }
            else
            {
                SetButtonText(_equipBtn, piece.EquippedHero != 0 ? $"MOVE FROM {HeroName(piece.EquippedHero).ToUpperInvariant()}" : "EQUIP");
                UIHelpers.SetButtonEnabled(_equipBtn, true);
            }
            if (piece.Level >= GearService.MaxGearLevel)
            {
                SetButtonText(_levelBtn, "MAX LEVEL (+12)");
                UIHelpers.SetButtonEnabled(_levelBtn, false);
            }
            else
            {
                int cost = GearService.LevelUpCost(piece);
                SetButtonText(_levelBtn, $"LEVEL UP — {cost} SALVAGE");
                UIHelpers.SetButtonEnabled(_levelBtn, Gear.Salvage >= cost);
            }
            if (piece.Locked)
            {
                SetButtonText(_scrapBtn, "SCRAP (LOCKED)");
                UIHelpers.SetButtonEnabled(_scrapBtn, false);
            }
            else if (piece.EquippedHero != 0)
            {
                SetButtonText(_scrapBtn, "SCRAP (EQUIPPED)");
                UIHelpers.SetButtonEnabled(_scrapBtn, false);
            }
            else
            {
                SetButtonText(_scrapBtn, $"SCRAP — +{GearService.ScrapValue(piece.Star)}");
                UIHelpers.SetButtonEnabled(_scrapBtn, true);
            }
            SetButtonText(_lockBtn, piece.Locked ? "UNLOCK" : "LOCK");
        }

        // The with/without comparison for the selected hero,
        // in the menu's stat convention (level-scaled + gear;
        // research applies on top in the lair, as elsewhere in
        // this menu).
        private string DeltaText(GearPiece piece, OwnedUnit unit)
        {
            int heroId = (int)_hero.Id;
            int level = Math.Max(1, unit.Level);
            int baseHp = Mathf.RoundToInt(UnitStats.ScaledHealth(_hero, level));
            int baseAtk = Mathf.RoundToInt(UnitStats.ScaledAttack(_hero, level));
            int baseDef = Mathf.RoundToInt(UnitStats.ScaledDefense(_hero, level));
            int baseSpd = UnitStats.ScaledSpeed(_hero, level);

            var current = Gear.TotalBonuses(heroId);
            var next = current;
            if (piece.EquippedHero != heroId)
            {
                var worn = Gear.EquippedPiece(heroId, (GearSlot)piece.Slot);
                if (worn != null) next = Sub(next, GearService.PieceBonuses(worn));
                next = Add(next, GearService.PieceBonuses(piece));
            }

            int curHp = baseHp, curAtk = baseAtk, curDef = baseDef;
            GearService.ApplyBonuses(current, ref curHp, ref curAtk, ref curDef);
            int newHp = baseHp, newAtk = baseAtk, newDef = baseDef;
            GearService.ApplyBonuses(next, ref newHp, ref newAtk, ref newDef);
            int curSpd = baseSpd + current.Speed;
            int newSpd = baseSpd + next.Speed;

            var lines = new List<string> { $"— For {_hero.DisplayName} —" };
            lines.Add($"{DeltaLine("HP", curHp, newHp)} · {DeltaLine("ATK", curAtk, newAtk)}");
            lines.Add($"{DeltaLine("DEF", curDef, newDef)} · {DeltaLine("SPD", curSpd, newSpd)}");
            var accRes = new List<string>();
            if (next.Accuracy != current.Accuracy) accRes.Add(DeltaLine("ACC", current.Accuracy, next.Accuracy));
            if (next.Resistance != current.Resistance) accRes.Add(DeltaLine("RES", current.Resistance, next.Resistance));
            if (accRes.Count > 0) lines.Add(string.Join(" · ", accRes));
            return string.Join("\n", lines);
        }

        private static string DeltaLine(string name, int current, int next)
        {
            return next == current
                ? $"{name} {current}"
                : $"{name} {current} → {next} ({(next > current ? "+" : "")}{next - current})";
        }

        private static GearBonuses Add(GearBonuses a, GearBonuses b)
        {
            a.HpFlat += b.HpFlat; a.AtkFlat += b.AtkFlat; a.DefFlat += b.DefFlat;
            a.HpPct += b.HpPct; a.AtkPct += b.AtkPct; a.DefPct += b.DefPct;
            a.Speed += b.Speed; a.Accuracy += b.Accuracy; a.Resistance += b.Resistance;
            return a;
        }

        private static GearBonuses Sub(GearBonuses a, GearBonuses b)
        {
            a.HpFlat -= b.HpFlat; a.AtkFlat -= b.AtkFlat; a.DefFlat -= b.DefFlat;
            a.HpPct -= b.HpPct; a.AtkPct -= b.AtkPct; a.DefPct -= b.DefPct;
            a.Speed -= b.Speed; a.Accuracy -= b.Accuracy; a.Resistance -= b.Resistance;
            return a;
        }

        // ================= Actions =================

        // ---- tour guidance (step 9) ----
        // While the tour runs, a gold chevron points at the
        // inventory piece to equip, then at EQUIP, and once
        // the piece is worn, at CLOSE — the way out
        // (Patrick 2026-11-30). The panel is not a
        // MonoBehaviour: HeroesView calls TickGuide from
        // its Update while the panel is open.
        private bool _tourGuidanceActive;
        // The setters re-evaluate the cue on the spot:
        // the tour's mode changes under an open panel
        // (Tour 3 steps 31 -> 32 -> 33), and a target
        // computed only on panel events goes stale -
        // the CLOSE arrow that outstayed its step
        // (Patrick 2026-12-07).
        public bool TourGuidanceActive
        {
            get { return _tourGuidanceActive; }
            set { _tourGuidanceActive = value; UpdateGuideTarget(); }
        }
        // Tour 3's gear beats (2026-12-06): 4 = the scrap
        // beat (cue SCRAP on a selected spare), 5 = the
        // level beat (cue LEVEL UP on a selected worn
        // piece), 6 = the way out (cue CLOSE, step 33's
        // objective phase only). 0-3 keep the Tour 1
        // equip chain.
        private int _tourGuideMode;
        public int TourGuideMode
        {
            get { return _tourGuideMode; }
            set { _tourGuideMode = value; UpdateGuideTarget(); TryAutoSelectDemo(); }
        }
        // Tour 3's demonstration walk (2026-12-08
        // rework; hands-on 2026-12-15): the tour's
        // current line, and the practice blade it
        // granted as the arrows' prop. Modes 7 (scrap
        // lesson) and 8 (level lesson) aim the chevron
        // by line, and the tour waits for the player's
        // own tap at the scrap and level lines.
        private int _tourGuideLine;
        public int TourGuideLine
        {
            get { return _tourGuideLine; }
            set { _tourGuideLine = value; TryAutoSelectDemo(); UpdateGuideTarget(); }
        }
        private int _demoScrapId;
        public int DemoScrapId
        {
            get { return _demoScrapId; }
            set { _demoScrapId = value; }
        }
        private int _demoKeeperId;
        public int DemoKeeperId
        {
            get { return _demoKeeperId; }
            set { _demoKeeperId = value; }
        }
        private Text _guideChevron;
        private Text _guideChevron2;
        private RectTransform _guideAnchor;
        private RectTransform _guideAnchor2;
        private RectTransform _demoScrapRowRect;
        private RectTransform _demoKeeperRowRect;
        private RectTransform _firstFreeRowRect;
        private RectTransform _closeBtnRect;
        private bool _guideFlipped;

        private void UpdateGuideTarget()
        {
            _guideAnchor = null;
            _guideAnchor2 = null;
            if (TourGuidanceActive && _root != null && _root.activeSelf && _hero != null && Gear != null)
            {
                var piece = _selectedPieceId > 0 ? Gear.Find(_selectedPieceId) : null;
                if (TourGuideMode == 7 || TourGuideMode == 8)
                {
                    _guideAnchor = DemoGuideTarget(piece);
                    if (_guideAnchor == null) DemoPieceArrows();
                }
                else if (TourGuideMode == 6 && _closeBtnRect != null)
                    _guideAnchor = _closeBtnRect;
                else if (TourGuideMode == 4 && piece != null && piece.EquippedHero == 0
                    && _scrapBtn != null && _scrapBtn.gameObject.activeInHierarchy)
                    _guideAnchor = _scrapBtn.GetComponent<RectTransform>();
                else if (TourGuideMode == 5 && piece != null && piece.EquippedHero != 0
                    && _levelBtn != null && _levelBtn.gameObject.activeInHierarchy)
                    _guideAnchor = _levelBtn.GetComponent<RectTransform>();
                else if (piece != null && piece.EquippedHero == (int)_hero.Id)
                    _guideAnchor = _closeBtnRect;
                else if (piece != null && _equipBtn != null && _equipBtn.gameObject.activeSelf)
                    _guideAnchor = _equipBtn.GetComponent<RectTransform>();
                else if (piece == null)
                    _guideAnchor = _firstFreeRowRect;
            }
            if (_guideChevron != null)
                _guideChevron.gameObject.SetActive(_guideAnchor != null);
            if (_guideChevron2 != null)
                _guideChevron2.gameObject.SetActive(_guideAnchor2 != null);
        }

        // Arrows on the demo pieces themselves
        // (Patrick 2026-12-15): while a line discusses
        // the practice blades, a chevron bobs over each
        // blade's inventory row — both blades on the
        // scrap lesson's pair lines (mode 7, lines
        // 1-2), the keeper alone under the level
        // lesson's opening line (mode 8, line 0: "the
        // other blade"). The button chevrons keep the
        // directive lines (SCRAP / LEVEL UP / LOCK).
        private void DemoPieceArrows()
        {
            bool scrapThere = _demoScrapId > 0 && Gear.Find(_demoScrapId) != null && _demoScrapRowRect != null;
            bool keeperThere = _demoKeeperId > 0 && Gear.Find(_demoKeeperId) != null && _demoKeeperRowRect != null;
            if (TourGuideMode == 7 && (_tourGuideLine == 1 || _tourGuideLine == 2))
            {
                if (scrapThere) _guideAnchor = _demoScrapRowRect;
                if (keeperThere) _guideAnchor2 = _demoKeeperRowRect;
            }
            else if (TourGuideMode == 8 && _tourGuideLine == 0 && keeperThere)
            {
                _guideAnchor = _demoKeeperRowRect;
            }
        }

        // The demonstration's arrows (2026-12-15
        // hands-on rework, Patrick): the chevron aims
        // at the button each directive line names —
        // SCRAP in the scrap lesson (mode 7, line 3),
        // LEVEL UP in the level lesson (mode 8,
        // line 1), LOCK on the keeper's card (mode 8,
        // line 3) — and only while the demo piece
        // itself is the selected one. The tour waits
        // for the player's own tap at the first two.
        private RectTransform DemoGuideTarget(GearPiece selected)
        {
            if (selected == null) return null;
            if (TourGuideMode == 7 && _tourGuideLine == 3 && selected.Id == _demoScrapId
                && _scrapBtn != null && _scrapBtn.gameObject.activeInHierarchy)
                return _scrapBtn.GetComponent<RectTransform>();
            if (TourGuideMode == 8 && _tourGuideLine == 1 && selected.Id == _demoKeeperId
                && _levelBtn != null && _levelBtn.gameObject.activeInHierarchy)
                return _levelBtn.GetComponent<RectTransform>();
            if (TourGuideMode == 8 && _tourGuideLine == 3 && selected.Id == _demoKeeperId
                && !selected.Locked
                && _lockBtn != null && _lockBtn.gameObject.activeInHierarchy)
                return _lockBtn.GetComponent<RectTransform>();
            return null;
        }

        // Select a piece from outside (the tour's
        // scripted demonstration).
        public void SelectPiece(int id)
        {
            if (id <= 0 || Gear == null || Gear.Find(id) == null) return;
            if (_selectedPieceId == id) return;
            _selectedPieceId = id;
            _scrapArmStar = 0;
            Rebuild();
        }

        // In the demo modes, the current demo piece
        // selects itself when the panel opens or the
        // beat changes under an open panel.
        private void TryAutoSelectDemo()
        {
            if (_root == null || !_root.activeSelf) return;
            if (TourGuideMode == 7) SelectPiece(_demoScrapId);
            else if (TourGuideMode == 8) SelectPiece(_demoKeeperId);
        }

        // The tour changed the gear state behind the
        // panel's back (the scripted scrap / level):
        // redraw, dropping a selection that went away.
        public void RefreshExternal()
        {
            if (_selectedPieceId > 0 && (Gear == null || Gear.Find(_selectedPieceId) == null))
                _selectedPieceId = 0;
            if (_root != null && _root.activeSelf) Rebuild();
        }

        public void TickGuide()
        {
            PlaceGuideChevron(_guideChevron, _guideAnchor, true);
            PlaceGuideChevron(_guideChevron2, _guideAnchor2, false);
        }

        private void PlaceGuideChevron(Text chevron, RectTransform anchor, bool allowFlip)
        {
            if (chevron == null || !chevron.gameObject.activeSelf || anchor == null) return;
            var parent = chevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            chevron.transform.SetAsLastSibling();
            var lp = parent.InverseTransformPoint(anchor.position);
            float halfH = anchor.rect.height * 0.5f
                * (anchor.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            // CLOSE sits in the panel's top strip, hard
            // under the tour's top bar — the cue hangs
            // below it and points up.
            bool flip = allowFlip && anchor == _closeBtnRect;
            if (allowFlip && flip != _guideFlipped)
            {
                _guideFlipped = flip;
                chevron.text = flip ? "▲" : "▼";
            }
            float yOff = flip ? -(halfH + 26f + bob) : (halfH + 30f + bob);
            chevron.rectTransform.anchoredPosition = new Vector2(lp.x, lp.y + yOff);
        }

        private void OnEquipClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null || _hero == null) return;
            _scrapArmStar = 0;
            if (piece.EquippedHero == (int)_hero.Id) Gear.Unequip(piece.Id);
            else Gear.Equip(piece.Id, (int)_hero.Id);
            Changed();
        }

        private void OnLevelClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            if (Gear.TryLevelUp(piece.Id)) Changed();
            else Rebuild();
        }

        private void OnScrapClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            if (Gear.Scrap(piece.Id) >= 0)
            {
                _selectedPieceId = 0;
                Changed();
            }
            else Rebuild();
        }

        private void OnLockClicked()
        {
            var piece = Gear != null ? Gear.Find(_selectedPieceId) : null;
            if (piece == null) return;
            _scrapArmStar = 0;
            piece.Locked = !piece.Locked;
            Changed();
        }

        private void OnScrapAll(int maxStar)
        {
            if (Gear == null) return;
            if (_scrapArmStar != maxStar)
            {
                _scrapArmStar = maxStar;
                Rebuild();
                return;
            }
            _scrapArmStar = 0;
            var (count, _) = Gear.ScrapAll(maxStar);
            if (count > 0)
            {
                if (Gear.Find(_selectedPieceId) == null) _selectedPieceId = 0;
                Changed();
            }
            else Rebuild();
        }
    }
}
