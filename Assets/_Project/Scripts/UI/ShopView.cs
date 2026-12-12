using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Shop;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>The supply shop (2026-11-30, Patrick — Option B
    /// line-up in ShopCatalog). The Daily Canister leads the
    /// screen as the featured daily deal: the cheap first
    /// purchase that whets the appetite. Purchases run through
    /// ShopService, which is a stub until Unity IAP lands — it
    /// grants instantly, and the footer says so. The service is
    /// built per use from the live controller, so a DEV reset
    /// or account switch can never strand it on a dead
    /// state.</summary>
    public class ShopView : MonoBehaviour
    {
        private class Row
        {
            public ShopProduct Product;
            public Button Buy;
            public Text BuyLabel;
        }

        private GameController _controller;
        private GameObject _root;
        private readonly List<Row> _rows = new List<Row>();

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;

            _root = UIHelpers.Panel(canvas.gameObject, "ShopRoot",
                new Color(0f, 0f, 0f, 0.6f),
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            var card = UIHelpers.Panel(_root, "ShopCard",
                UIHelpers.Hex("#050D20"),
                new Vector2(0.14f, 0.05f), new Vector2(0.86f, 0.95f),
                Vector2.zero, Vector2.zero);

            var title = UIHelpers.LabelInRect(card, "Title", "SUPPLY SHOP", 34,
                Color.white, new Rect(0.04f, 0.90f, 0.70f, 0.97f),
                TextAnchor.MiddleLeft);
            title.verticalOverflow = VerticalWrapMode.Overflow;

            var close = UIHelpers.Button(card, "Close", "CLOSE", 20,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.86f, 0.905f);
            closeRt.anchorMax = new Vector2(0.97f, 0.965f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            close.onClick.AddListener(Hide);

            BuildFeatured(card);
            BuildSection(card, "ENERGY PACKS", 0.705f,
                new[] { "energy_small", "energy_medium", "energy_large" },
                0.700f);
            BuildSection(card, "BUNDLES", 0.402f,
                new[] { "starter_pack", "expedition_bundle", "war_chest", "speedup_pack" },
                0.397f);

            var footer = UIHelpers.LabelInRect(card, "Footer",
                "Test build — purchases grant instantly while store checkout is being built. Energy lands in your reserve.",
                16, new Color(0.62f, 0.70f, 0.80f),
                new Rect(0.04f, 0.002f, 0.96f, 0.040f), TextAnchor.MiddleCenter);
            footer.verticalOverflow = VerticalWrapMode.Overflow;

            _root.SetActive(false);
        }

        // The Daily Canister, featured across the top with a
        // gold frame and the DAILY DEAL tag (Patrick
        // 2026-11-30: push the canister to whet their
        // appetite for buying).
        private void BuildFeatured(GameObject card)
        {
            var frame = UIHelpers.Panel(card, "FeaturedFrame",
                UIHelpers.Hex("#8A6D1F"),
                new Vector2(0.04f, 0.745f), new Vector2(0.96f, 0.885f),
                Vector2.zero, Vector2.zero);
            var inner = UIHelpers.Panel(frame, "FeaturedInner",
                UIHelpers.Hex("#0D2142"),
                new Vector2(0.012f, 0.05f), new Vector2(0.988f, 0.95f),
                Vector2.zero, Vector2.zero);

            var tag = UIHelpers.LabelInRect(inner, "Tag", "DAILY DEAL", 18,
                UIHelpers.Hex("#FFD54A"), new Rect(0.03f, 0.68f, 0.40f, 0.97f),
                TextAnchor.MiddleLeft);
            tag.verticalOverflow = VerticalWrapMode.Overflow;
            var name = UIHelpers.LabelInRect(inner, "Name", "Daily Canister", 30,
                Color.white, new Rect(0.03f, 0.30f, 0.62f, 0.70f),
                TextAnchor.MiddleLeft);
            name.verticalOverflow = VerticalWrapMode.Overflow;
            var blurb = UIHelpers.LabelInRect(inner, "Blurb",
                "300 Energy — a taste of the fast lane.", 19,
                new Color(0.75f, 0.82f, 0.92f),
                new Rect(0.03f, 0.02f, 0.62f, 0.32f), TextAnchor.MiddleLeft);
            blurb.verticalOverflow = VerticalWrapMode.Overflow;

            var product = ShopCatalog.Find(ShopCatalog.CanisterId);
            AddRow(inner, product, new Vector2(0.78f, 0.22f), new Vector2(0.97f, 0.78f));
        }

        private void BuildSection(GameObject card, string label, float labelY,
            string[] productIds, float topRowY)
        {
            var lab = UIHelpers.LabelInRect(card, "Section" + label, label, 20,
                UIHelpers.Hex("#37C8F0"), new Rect(0.04f, labelY, 0.60f, labelY + 0.035f),
                TextAnchor.MiddleLeft);
            lab.verticalOverflow = VerticalWrapMode.Overflow;

            for (int i = 0; i < productIds.Length; i++)
            {
                float y1 = topRowY - i * 0.088f;
                float y0 = y1 - 0.082f;
                var rowPanel = UIHelpers.Panel(card, "Row" + productIds[i],
                    UIHelpers.Hex("#0A1A30"),
                    new Vector2(0.04f, y0), new Vector2(0.96f, y1),
                    Vector2.zero, Vector2.zero);
                var product = ShopCatalog.Find(productIds[i]);
                var name = UIHelpers.LabelInRect(rowPanel, "Name", product.Name, 24,
                    Color.white, new Rect(0.02f, 0.44f, 0.72f, 0.96f),
                    TextAnchor.MiddleLeft);
                name.verticalOverflow = VerticalWrapMode.Overflow;
                var contents = UIHelpers.LabelInRect(rowPanel, "Contents",
                    product.ContentsText, 19, new Color(0.75f, 0.82f, 0.92f),
                    new Rect(0.02f, 0.04f, 0.72f, 0.44f), TextAnchor.MiddleLeft);
                contents.verticalOverflow = VerticalWrapMode.Overflow;
                AddRow(rowPanel, product, new Vector2(0.80f, 0.18f), new Vector2(0.98f, 0.82f));
            }
        }

        private void AddRow(GameObject parent, ShopProduct product,
            Vector2 anchorMin, Vector2 anchorMax)
        {
            var buy = UIHelpers.Button(parent, "Buy" + product.Id, product.Price, 22,
                UIHelpers.Hex("#1F6F43"), Color.white);
            var rt = buy.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var captured = product;
            buy.onClick.AddListener(() => OnBuy(captured));
            _rows.Add(new Row
            {
                Product = product,
                Buy = buy,
                BuyLabel = buy.GetComponentInChildren<Text>()
            });
        }

        private void OnBuy(ShopProduct product)
        {
            var shop = new ShopService(_controller.State, _controller.Energy);
            if (!shop.Purchase(product)) return;
            _controller.SaveGame();
            _controller.NotifyChanged();
            Refresh();
        }

        public void Refresh()
        {
            var shop = new ShopService(_controller.State, _controller.Energy);
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                string limit = shop.LimitLabel(row.Product);
                bool buyable = limit == null;
                row.Buy.interactable = buyable;
                row.BuyLabel.text = buyable ? row.Product.Price : limit;
                var img = row.Buy.GetComponent<Image>();
                if (img != null)
                    img.color = buyable ? UIHelpers.Hex("#1F6F43") : UIHelpers.Hex("#12161D");
                row.BuyLabel.color = buyable ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }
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
