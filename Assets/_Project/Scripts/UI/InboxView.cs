using System;
using System.Collections.Generic;
using System.Globalization;
using LunarDominion.Core;
using LunarDominion.Inbox;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>The Inbox panel (2026-11-15, Patrick): game statuses
    /// delivered as messages instead of pop-ups. Two modes: a
    /// scrollable list (newest first, unread highlighted with a dot)
    /// filling the panel, and a reading mode — tapping a message
    /// marks it read, hides the list, and gives the message the
    /// whole content area, with a BACK TO LIST button to return.
    /// Opened from the top bar's Inbox button; the badge count
    /// lives in TopBarView.</summary>
    public class InboxView : MonoBehaviour
    {
        private GameObject _root;
        private Text _summaryText;
        private GameObject _listScrollGo;
        private GameObject _rowsContent;
        private readonly List<GameObject> _rows = new List<GameObject>();
        private Text _detailTitle;
        private Text _detailText;
        // Small gear icon (2026-11-28): shown at the top of the
        // reading view when the message reports a gear drop —
        // the slot is parsed from the "New gear:" line, so old
        // saved messages get icons too, with no save change.
        private RawImage _detailGearIcon;
        private Text _detailText2;
        private bool _detailText2Visible;
        private RawImage _detailChart;
        private Texture2D _chartTexture;
        private bool _detailChartVisible;
        private const float ChartHeight = 600f;
        private bool _detailIconVisible;
        private ScrollRect _detailScroll;
        private GameObject _detailScrollGo;
        private RectTransform _detailContentRt;
        private Button _markAllButton;
        private Button _backButton;
        private InboxService _inbox;
        private long _selectedId = -1;
        // Two modes (Patrick 2026-11-15): the list fills the panel;
        // opening a message hides the list and the message takes
        // over the whole content area, with a BACK button to return.
        private bool _reading;

        public void Build(Canvas canvas, InboxService inbox)
        {
            _inbox = inbox;
            var safe = SafeArea.Get(canvas);
            // Same panel geometry as the Heroes panel, so the
            // management screens share one shape.
            _root = UIHelpers.Panel(canvas.gameObject, "InboxPanel", UIHelpers.Hex("#16202F"),
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 200 + safe.Bottom), new Vector2(-20, 920 - safe.Top));
            UIHelpers.LabelInRect(_root, "Title", "INBOX", 36, Color.white,
                new Rect(0.04f, 0.90f, 0.96f, 0.98f), TextAnchor.MiddleCenter);
            _summaryText = UIHelpers.LabelInRect(_root, "Summary", "", 26, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.04f, 0.83f, 0.96f, 0.90f), TextAnchor.MiddleCenter);

            BuildRowsScroll();
            BuildDetail();
            ApplyMode();

            _markAllButton = UIHelpers.Button(_root, "MarkAllRead", "MARK ALL READ", 24,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var markRt = _markAllButton.GetComponent<RectTransform>();
            markRt.anchorMin = new Vector2(0.04f, 0.012f);
            markRt.anchorMax = new Vector2(0.49f, 0.062f);
            markRt.offsetMin = Vector2.zero;
            markRt.offsetMax = Vector2.zero;
            _markAllButton.onClick.AddListener(() => _inbox?.MarkAllRead());

            // BACK shares the MARK ALL READ slot — only one of them
            // is visible at a time (list mode vs reading mode).
            _backButton = UIHelpers.Button(_root, "BackToList", "BACK TO LIST", 24,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var backRt = _backButton.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0.04f, 0.012f);
            backRt.anchorMax = new Vector2(0.49f, 0.062f);
            backRt.offsetMin = Vector2.zero;
            backRt.offsetMax = Vector2.zero;
            _backButton.onClick.AddListener(BackToList);

            var close = UIHelpers.Button(_root, "CloseInbox", "CLOSE", 24,
                UIHelpers.Hex("#2A3B52"), Color.white);
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.51f, 0.012f);
            closeRt.anchorMax = new Vector2(0.96f, 0.062f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            close.onClick.AddListener(Hide);

            ApplyMode();
            _root.SetActive(false);
        }

        // Message list (HeroesView scroll pattern): a vertical
        // ScrollRect whose content is a layout group; rows are
        // rebuilt on every Refresh.
        private void BuildRowsScroll()
        {
            var scrollGo = new GameObject("RowsScroll");
            _listScrollGo = scrollGo;
            scrollGo.transform.SetParent(_root.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            // The list owns the whole content area; reading a
            // message hides it entirely (ApplyMode).
            scrollRt.anchorMin = new Vector2(0.02f, 0.075f);
            scrollRt.anchorMax = new Vector2(0.98f, 0.82f);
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

            _rowsContent = new GameObject("Content");
            _rowsContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _rowsContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var layout = _rowsContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _rowsContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            scroll.content = contentRt;
        }

        // Detail reader (MapInfoView scroll pattern): one wrapping
        // Text in a ScrollRect; the content height is set from the
        // text's preferred height whenever the selection changes.
        private void BuildDetail()
        {
            // Reading mode: the message title sits under the summary
            // and the body scroll owns the rest of the panel.
            _detailTitle = UIHelpers.LabelInRect(_root, "DetailTitle", "Select a message", 30, Color.white,
                new Rect(0.04f, 0.735f, 0.96f, 0.815f), TextAnchor.MiddleLeft);

            var scrollGo = new GameObject("DetailScroll");
            _detailScrollGo = scrollGo;
            scrollGo.transform.SetParent(_root.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.02f, 0.075f);
            scrollRt.anchorMax = new Vector2(0.98f, 0.72f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            var scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = UIHelpers.Hex("#0F1724");
            _detailScroll = scrollGo.AddComponent<ScrollRect>();
            _detailScroll.horizontal = false;
            _detailScroll.vertical = true;
            _detailScroll.movementType = ScrollRect.MovementType.Clamped;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.AddComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = Vector2.zero;
            viewportRt.offsetMax = new Vector2(-18, 0);
            var viewportImg = viewportGo.AddComponent<Image>();
            viewportImg.color = UIHelpers.Hex("#0F1724");
            var mask = viewportGo.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            _detailScroll.viewport = viewportRt;

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(viewportGo.transform, false);
            _detailContentRt = contentGo.AddComponent<RectTransform>();
            _detailContentRt.anchorMin = new Vector2(0, 1);
            _detailContentRt.anchorMax = new Vector2(1, 1);
            _detailContentRt.pivot = new Vector2(0.5f, 1);
            _detailContentRt.anchoredPosition = Vector2.zero;
            _detailContentRt.sizeDelta = Vector2.zero;
            _detailScroll.content = _detailContentRt;

            _detailText = UIHelpers.LabelInRect(contentGo, "Detail", "", 25, UIHelpers.Hex("#C0C8D0"),
                new Rect(0, 0, 1, 1), TextAnchor.UpperLeft);
            var textRt = _detailText.GetComponent<RectTransform>();
            textRt.offsetMin = new Vector2(8, 6);
            textRt.offsetMax = new Vector2(-8, -6);

            // Second body text (2026-12-08): for battle reports
            // the report is split at WHAT WOULD WIN (or the gear
            // line) so the fight chart can sit between the
            // verdict and the rest — its position is set per
            // message in PositionDetailText2.
            _detailText2 = UIHelpers.LabelInRect(contentGo, "Detail2", "", 25, UIHelpers.Hex("#C0C8D0"),
                new Rect(0, 0, 1, 1), TextAnchor.UpperLeft);
            var text2Rt = _detailText2.GetComponent<RectTransform>();
            text2Rt.anchorMin = new Vector2(0, 1);
            text2Rt.anchorMax = new Vector2(1, 1);
            text2Rt.pivot = new Vector2(0.5f, 1);
            text2Rt.offsetMin = new Vector2(8, 0);
            text2Rt.offsetMax = new Vector2(-8, 0);
            text2Rt.anchoredPosition = Vector2.zero;
            _detailText2.gameObject.SetActive(false);

            // Gear icon (2026-11-28): a 96px RawImage in the
            // content, shown only when the open message reports
            // a drop. It sits BELOW the body text — its position
            // is set per message in UpdateDetailGearIcon.
            var iconGo = new GameObject("DetailGearIcon", typeof(RectTransform));
            iconGo.transform.SetParent(contentGo.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0, 1);
            iconRt.anchorMax = new Vector2(0, 1);
            iconRt.pivot = new Vector2(0, 1);
            iconRt.anchoredPosition = new Vector2(8, -6);
            iconRt.sizeDelta = new Vector2(96, 96);
            _detailGearIcon = iconGo.AddComponent<RawImage>();
            _detailGearIcon.raycastTarget = false;
            iconGo.SetActive(false);

            // Fight chart (2026-12-08): a RawImage in the
            // content for battle reports, rendered per message
            // in UpdateDetailChart — the round-by-round health
            // lines. It sits below the body text; the gear icon
            // (when a drop also shows) goes below the chart.
            var chartGo = new GameObject("DetailChart", typeof(RectTransform));
            chartGo.transform.SetParent(contentGo.transform, false);
            var chartRt = chartGo.GetComponent<RectTransform>();
            chartRt.anchorMin = new Vector2(0, 1);
            chartRt.anchorMax = new Vector2(0, 1);
            chartRt.pivot = new Vector2(0, 1);
            chartRt.anchoredPosition = new Vector2(8, -6);
            chartRt.sizeDelta = new Vector2(640, ChartHeight);
            _detailChart = chartGo.AddComponent<RawImage>();
            _detailChart.raycastTarget = false;
            chartGo.SetActive(false);

            var barGo = new GameObject("DetailScrollbar");
            barGo.transform.SetParent(scrollGo.transform, false);
            var barRt = barGo.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(1, 0);
            barRt.anchorMax = new Vector2(1, 1);
            barRt.offsetMin = new Vector2(-16, 0);
            barRt.offsetMax = new Vector2(0, 0);
            var barBg = barGo.AddComponent<Image>();
            barBg.color = UIHelpers.Hex("#0F1724");
            var scrollbar = barGo.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var handleGo = new GameObject("Handle");
            handleGo.transform.SetParent(barGo.transform, false);
            var handleRt = handleGo.AddComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = UIHelpers.Hex("#5A6B84");
            scrollbar.handleRect = handleRt;
            scrollbar.targetGraphic = handleImg;
            _detailScroll.verticalScrollbar = scrollbar;
            _detailScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        public void Show()
        {
            // Always open on the list.
            _reading = false;
            ApplyMode();
            _root.SetActive(true);
            Refresh();
        }

        private void BackToList()
        {
            _reading = false;
            ApplyMode();
            Refresh();
        }

        // Toggle the list vs the message reader. The list scroll
        // keeps its full-area anchors either way — in reading mode
        // it is simply inactive.
        private void ApplyMode()
        {
            if (_listScrollGo != null) _listScrollGo.SetActive(!_reading);
            if (_detailTitle != null) _detailTitle.gameObject.SetActive(_reading);
            if (_detailScrollGo != null) _detailScrollGo.SetActive(_reading);
            if (_markAllButton != null) _markAllButton.gameObject.SetActive(!_reading);
            if (_backButton != null) _backButton.gameObject.SetActive(_reading);
        }

        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        public bool IsShowing => _root != null && _root.activeSelf;

        public void Refresh()
        {
            if (_root == null || !_root.activeSelf || _inbox == null) return;
            var messages = _inbox.Messages;
            int total = messages != null ? messages.Count : 0;
            int unread = _inbox.UnreadCount;
            _summaryText.text = total == 0
                ? "No messages yet."
                : unread > 0 ? $"{total} messages — {unread} unread" : $"{total} messages — all read";

            foreach (var row in _rows) if (row != null) Destroy(row);
            _rows.Clear();
            if (messages != null)
            {
                // Newest first; the stored list is chronological.
                for (int i = messages.Count - 1; i >= 0; i--)
                {
                    var m = messages[i];
                    if (m != null) _rows.Add(BuildRow(m));
                }
            }
            RenderDetail();
        }

        private GameObject BuildRow(InboxMessage m)
        {
            var row = new GameObject("MessageRow");
            row.transform.SetParent(_rowsContent.transform, false);
            var img = row.AddComponent<Image>();
            img.color = m.Id == _selectedId ? UIHelpers.Hex("#24344E")
                : !m.Read ? UIHelpers.Hex("#1D2F47") : UIHelpers.Hex("#141E2E");
            var btn = row.AddComponent<Button>();
            btn.targetGraphic = img;
            var layoutEl = row.AddComponent<LayoutElement>();
            layoutEl.preferredHeight = 96;
            long id = m.Id;
            btn.onClick.AddListener(() => Select(id));

            if (!m.Read)
            {
                var dot = UIHelpers.Panel(row, "UnreadDot", UIHelpers.Hex("#FFD166"),
                    new Vector2(0.012f, 0.40f), new Vector2(0.038f, 0.66f), Vector2.zero, Vector2.zero);
                dot.GetComponent<Image>().raycastTarget = false;
            }
            var title = UIHelpers.LabelInRect(row, "Title", m.Title, 26,
                !m.Read ? Color.white : UIHelpers.Hex("#9FB0C3"),
                new Rect(0.055f, 0.34f, 0.76f, 0.95f), TextAnchor.MiddleLeft);
            title.raycastTarget = false;
            var time = UIHelpers.LabelInRect(row, "Time", FormatTime(m.Utc), 22,
                UIHelpers.Hex("#7E93AB"), new Rect(0.77f, 0.34f, 0.985f, 0.95f), TextAnchor.MiddleRight);
            time.raycastTarget = false;
            var preview = UIHelpers.LabelInRect(row, "Preview", FirstLine(m.Body), 22,
                UIHelpers.Hex("#7E93AB"), new Rect(0.055f, 0.05f, 0.985f, 0.34f), TextAnchor.MiddleLeft);
            preview.raycastTarget = false;
            return row;
        }

        private void Select(long id)
        {
            _selectedId = id;
            // Opening a message switches to reading mode: the list
            // hides and the message takes over the panel.
            _reading = true;
            ApplyMode();
            // Marking read raises OnChanged, which refreshes this
            // view (and the top bar badge) through the Bootstrap.
            _inbox?.MarkRead(id);
            RenderDetail();
            Refresh();
        }

        private void RenderDetail()
        {
            var messages = _inbox != null ? _inbox.Messages : null;
            InboxMessage found = null;
            if (messages != null)
            {
                foreach (var m in messages)
                    if (m != null && m.Id == _selectedId) { found = m; break; }
                if (found == null && messages.Count > 0)
                {
                    // Nothing selected yet (or it was trimmed): show
                    // the newest message without selecting it.
                    found = messages[messages.Count - 1];
                }
            }
            if (found == null)
            {
                _detailTitle.text = "Select a message";
                _detailText.text = "";
                _detailText2Visible = false;
                if (_detailText2 != null) _detailText2.gameObject.SetActive(false);
            }
            else
            {
                _detailTitle.text = found.Title;
                string body = found.Body ?? "";
                // Battle reports with a chart (2026-12-08,
                // Patrick's order): HOW THE FIGHT WENT and its
                // verdict stay in the first text, the chart sits
                // directly under them, and WHAT WOULD WIN (or a
                // victory's gear line) continues in the second.
                _detailText2Visible = false;
                bool hasChart = found.ChartPlayerHp != null && found.ChartEnemyHp != null
                    && found.ChartPlayerHp.Count >= 2 && found.ChartEnemyHp.Count >= 2;
                int at = hasChart ? body.IndexOf("\nWHAT WOULD WIN", StringComparison.Ordinal) : -1;
                if (at < 0 && hasChart) at = body.IndexOf("\nNew gear:", StringComparison.Ordinal);
                if (at >= 0 && _detailText2 != null)
                {
                    _detailText.text = body.Substring(0, at);
                    _detailText2.text = body.Substring(at + 1);
                    _detailText2Visible = true;
                }
                else
                {
                    _detailText.text = body;
                    if (_detailText2 != null) _detailText2.text = "";
                }
                if (_detailText2 != null) _detailText2.gameObject.SetActive(_detailText2Visible);
            }
            UpdateDetailChart(found);
            PositionDetailText2();
            UpdateDetailGearIcon(found != null ? found.Body : null);
            ResetDetailScroll();
        }

        // Gear icon for the reading view (2026-11-28): when the
        // body reports a drop, load the small slot icon from
        // Resources (Textures/Gear/Small/{slot}) and place it
        // BELOW the body text (Patrick's placement call); any
        // other message — or a missing texture — leaves the
        // layout exactly as before.
        private void UpdateDetailGearIcon(string body)
        {
            _detailIconVisible = false;
            if (_detailGearIcon != null)
            {
                var slot = GearSlotFromBody(body);
                var tex = slot != null
                    ? Resources.Load<Texture2D>("Textures/Gear/Small/" + slot)
                    : null;
                // Fallback: if the small icon does not resolve,
                // use the large panel icon — the RawImage scales
                // it to the same 96px box.
                if (tex == null && slot != null)
                    tex = Resources.Load<Texture2D>("Textures/Gear/" + slot);
                if (tex != null)
                {
                    _detailGearIcon.texture = tex;
                    _detailIconVisible = true;
                    float textH = _detailText != null ? _detailText.preferredHeight : 0f;
                    var iconRt = _detailGearIcon.GetComponent<RectTransform>();
                    iconRt.anchoredPosition = new Vector2(8f,
                        -((_detailChartVisible ? 30f : 16f) + textH + (_detailChartVisible ? ChartHeight + 30f : 0f)
                            + (_detailText2Visible && _detailText2 != null ? _detailText2.preferredHeight + 12f : 0f)));
                }
                _detailGearIcon.gameObject.SetActive(_detailIconVisible);
            }
        }

        // The slot in a "New gear:" report line. DescribeFull's
        // format is "{star}★ {Slot} +{level} — …": the slot name
        // is the one known slot word appearing just after the
        // marker. Matching the word itself (2026-11-28 fix)
        // instead of stepping over the star glyph, so an
        // encoding quirk in the stored body cannot break it.
        // Returns null for any other body.
        private static readonly string[] GearSlotNames =
            { "Weapon", "Helmet", "Shield", "Gauntlet", "Breastplate", "Shoes" };

        private static string GearSlotFromBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            int at = body.IndexOf("New gear:", StringComparison.Ordinal);
            if (at < 0) return null;
            int from = at + "New gear:".Length;
            int window = Math.Min(body.Length, from + 16);
            foreach (var name in GearSlotNames)
            {
                int hit = body.IndexOf(name, from, StringComparison.Ordinal);
                if (hit >= 0 && hit < window) return name;
            }
            return null;
        }

        // Fight chart (2026-12-08): when the open message
        // carries the health series of a camp fight, render the
        // two lines into a texture — blue for the player's
        // army, red for the enemy — and show it under the body.
        private void UpdateDetailChart(InboxMessage msg)
        {
            _detailChartVisible = false;
            if (_detailChart == null) return;
            var p = msg != null ? msg.ChartPlayerHp : null;
            var e = msg != null ? msg.ChartEnemyHp : null;
            if (p != null && e != null && p.Count >= 2 && e.Count >= 2)
            {
                float textH = _detailText != null ? _detailText.preferredHeight : 0f;
                float panelW = 640f;
                if (_detailScroll != null && _detailScroll.viewport != null
                    && _detailScroll.viewport.rect.width > 40f)
                    panelW = _detailScroll.viewport.rect.width - 16f;
                float w = panelW / 3f;
                var rt = _detailChart.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(w, ChartHeight);
                rt.anchoredPosition = new Vector2(8f, -(30f + textH));
                _detailChart.texture = RenderChartTexture(p, e);
                _detailChartVisible = _detailChart.texture != null;
            }
            _detailChart.gameObject.SetActive(_detailChartVisible);
        }

        private Texture2D RenderChartTexture(List<int> player, List<int> enemy)
        {
            const int W = 1024, H = 1656;
            const int PadL = 110, PadR = 360, PadTop = 24, PadBottom = 64;
            if (_chartTexture == null || _chartTexture.width != W || _chartTexture.height != H)
            {
                if (_chartTexture != null) Destroy(_chartTexture);
                _chartTexture = new Texture2D(W, H, TextureFormat.RGBA32, false);
            }
            var px = new Color[W * H];
            var bg = new Color(0.04f, 0.06f, 0.11f, 1f);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            var playerColor = new Color(0.35f, 0.85f, 1f, 1f);
            var enemyColor = new Color(0.96f, 0.40f, 0.32f, 1f);
            var labelColor = new Color(0.72f, 0.79f, 0.88f, 1f);
            int maxHp = 1;
            if (player.Count > 0) maxHp = Math.Max(maxHp, player[0]);
            if (enemy.Count > 0) maxHp = Math.Max(maxHp, enemy[0]);
            int ceil = NiceCeil(maxHp);
            int plotW = W - PadL - PadR, plotH = H - PadTop - PadBottom;

            // Gridlines + axes.
            var grid = new Color(0.16f, 0.22f, 0.33f, 1f);
            for (int f = 1; f <= 3; f++)
            {
                int y = PadBottom + plotH * f / 4;
                for (int x = PadL; x < W - PadR; x++) px[y * W + x] = grid;
            }
            var axis = new Color(0.38f, 0.48f, 0.62f, 1f);
            for (int y = PadBottom; y <= H - PadTop + 4 && y < H; y++) px[y * W + PadL] = axis;
            for (int x = PadL - 4; x < W - PadR; x++) px[PadBottom * W + x] = axis;

            // Y axis: tick marks + health numbers (top = the
            // scale ceiling, middle, zero).
            foreach (int v in new[] { 0, ceil / 2, ceil })
            {
                int y = PadBottom + plotH * v / ceil;
                for (int x = PadL - 5; x < PadL; x++) px[y * W + x] = axis;
                string label = FormatChartValue(v);
                DrawChartText(px, W, H, PadL - 12 - ChartTextWidth(label, 4), y - 10, label, labelColor, 4);
            }

            // The two health lines.
            DrawSeries(px, W, H, enemy, ceil, PadL, PadBottom, plotW, plotH, enemyColor);
            DrawSeries(px, W, H, player, ceil, PadL, PadBottom, plotW, plotH, playerColor);

            // X axis: round numbers (0 = the start, then the
            // middle and final rounds).
            int n = player.Count;
            if (n >= 2)
            {
                var seen = new List<int>();
                foreach (int idx in new[] { 0, (n - 1) / 2, n - 1 })
                {
                    if (seen.Contains(idx)) continue;
                    seen.Add(idx);
                    int x = PadL + plotW * idx / (n - 1);
                    for (int y = PadBottom - 5; y < PadBottom; y++) px[y * W + x] = axis;
                    string label = idx.ToString();
                    DrawChartText(px, W, H, x - ChartTextWidth(label, 4) / 2, PadBottom - 32, label, labelColor, 4);
                }
            }

            // Axis titles: HEALTH runs up the left edge
            // (letters rotated, reading bottom to top), ROUNDS
            // sits centred under the round numbers.
            DrawChartTextUp(px, W, H, 19, PadBottom + plotH / 2 - ChartTextWidth("HEALTH", 4) / 2,
                "HEALTH", labelColor, 4);
            DrawChartText(px, W, H, PadL + plotW / 2 - ChartTextWidth("ROUNDS", 4) / 2, 4,
                "ROUNDS", labelColor, 4);

            // Legend down the right side of the graph
            // (Patrick 2026-12-08): YOUR ARMY on top,
            // ENEMY below it, in the reserved column.
            // Labels doubled to scale 8 (Patrick
            // 2026-12-09) — PadR grew with them so
            // YOUR ARMY still fits the canvas.
            int legendX = W - PadR + 22;
            DrawLegendSwatch(px, W, H, legendX, H - 44, playerColor);
            DrawChartText(px, W, H, legendX + 44, H - 64, "YOUR ARMY", playerColor, 8);
            DrawLegendSwatch(px, W, H, legendX, H - 92, enemyColor);
            DrawChartText(px, W, H, legendX + 44, H - 112, "ENEMY", enemyColor, 8);

            _chartTexture.SetPixels(px);
            _chartTexture.Apply();
            return _chartTexture;
        }

        private static int NiceCeil(int v)
        {
            if (v <= 1) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            double n = v / p;
            double nice = n <= 1 ? 1 : n <= 2 ? 2 : n <= 2.5 ? 2.5 : n <= 5 ? 5 : 10;
            return (int)(nice * p);
        }

        private static void DrawLegendSwatch(Color[] px, int W, int H, int x, int y, Color color)
        {
            for (int dx = 0; dx < 36; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx >= 0 && xx < W && yy >= 0 && yy < H) px[yy * W + xx] = color;
                }
        }

        private static void DrawSeries(Color[] px, int W, int H, List<int> series, int ceil,
            int padL, int padBottom, int plotW, int plotH, Color color)
        {
            int n = series.Count;
            if (n < 2) return;
            for (int i = 0; i < n - 1; i++)
            {
                float x0 = padL + plotW * (i / (float)(n - 1));
                float x1 = padL + plotW * ((i + 1) / (float)(n - 1));
                float y0 = padBottom + plotH * (Mathf.Clamp(series[i], 0, ceil) / (float)ceil);
                float y1 = padBottom + plotH * (Mathf.Clamp(series[i + 1], 0, ceil) / (float)ceil);
                int steps = Math.Max(Math.Abs((int)(x1 - x0)), Math.Abs((int)(y1 - y0)));
                if (steps < 1) steps = 1;
                for (int st = 0; st <= steps; st++)
                {
                    int cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, st / (float)steps));
                    int cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, st / (float)steps));
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int x = cx + dx, y = cy + dy;
                            if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = color;
                        }
                    }
                }
            }
        }

        // Tiny 3x5 pixel font for the chart's axis numbers and
        // legend — a Texture2D has no text rendering, so the
        // digits and the few legend letters are stamped by hand.
        private static int ChartTextWidth(string text, int scale)
        {
            return text.Length * 4 * scale - scale;
        }

        private static void DrawChartText(Color[] px, int W, int H, int x, int yBottom, string text, Color color, int scale)
        {
            int cx = x;
            foreach (char c in text)
            {
                var glyph = ChartGlyph(c);
                for (int row = 0; row < 5; row++)
                {
                    for (int col = 0; col < 3; col++)
                    {
                        if (glyph[row][col] != '#') continue;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            for (int dy = 0; dy < scale; dy++)
                            {
                                int xx = cx + col * scale + dx;
                                int yy = yBottom + (4 - row) * scale + dy;
                                if (xx >= 0 && xx < W && yy >= 0 && yy < H) px[yy * W + xx] = color;
                            }
                        }
                    }
                }
                cx += 4 * scale;
            }
        }

        // Compact axis values (Patrick's format): 1M, 500K,
        // 1.7K, plain numbers under a thousand.
        private static string FormatChartValue(int v)
        {
            if (v >= 1000000) return (v / 1000000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M";
            if (v >= 1000) return (v / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + "K";
            return v.ToString();
        }

        // Text rotated 90 degrees counter-clockwise, reading
        // bottom to top — for the HEALTH axis title.
        private static void DrawChartTextUp(Color[] px, int W, int H, int xTop, int yBottom, string text, Color color, int scale)
        {
            int cy = yBottom;
            foreach (char c in text)
            {
                var glyph = ChartGlyph(c);
                for (int row = 0; row < 5; row++)
                {
                    for (int col = 0; col < 3; col++)
                    {
                        if (glyph[row][col] != '#') continue;
                        for (int dx = 0; dx < scale; dx++)
                        {
                            for (int dy = 0; dy < scale; dy++)
                            {
                                int xx = xTop - (4 - row) * scale + dx;
                                int yy = cy + col * scale + dy;
                                if (xx >= 0 && xx < W && yy >= 0 && yy < H) px[yy * W + xx] = color;
                            }
                        }
                    }
                }
                cy += 4 * scale;
            }
        }

        private static string[] ChartGlyph(char c)
        {
            switch (c)
            {
                case '0': return new[] { "###", "#.#", "#.#", "#.#", "###" };
                case '1': return new[] { ".#.", "##.", ".#.", ".#.", "###" };
                case '2': return new[] { "##.", "..#", ".#.", "#..", "###" };
                case '3': return new[] { "##.", "..#", ".#.", "..#", "##." };
                case '4': return new[] { "#.#", "#.#", "###", "..#", "..#" };
                case '5': return new[] { "###", "#..", "##.", "..#", "##." };
                case '6': return new[] { ".##", "#..", "##.", "#.#", ".#." };
                case '7': return new[] { "###", "..#", ".#.", ".#.", ".#." };
                case '8': return new[] { ".#.", "#.#", ".#.", "#.#", ".#." };
                case '9': return new[] { ".#.", "#.#", ".##", "..#", "##." };
                case 'A': return new[] { ".#.", "#.#", "###", "#.#", "#.#" };
                case 'D': return new[] { "##.", "#.#", "#.#", "#.#", "##." };
                case 'H': return new[] { "#.#", "#.#", "###", "#.#", "#.#" };
                case 'K': return new[] { "#.#", "#.#", "##.", "#.#", "#.#" };
                case 'L': return new[] { "#..", "#..", "#..", "#..", "###" };
                case 'S': return new[] { ".##", "#..", ".#.", "..#", "##." };
                case 'T': return new[] { "###", ".#.", ".#.", ".#.", ".#." };
                case '.': return new[] { "...", "...", "...", "...", ".#." };
                case 'E': return new[] { "###", "#..", "##.", "#..", "###" };
                case 'M': return new[] { "#.#", "###", "###", "#.#", "#.#" };
                case 'N': return new[] { "#.#", "##.", ".##", "#.#", "#.#" };
                case 'O': return new[] { ".#.", "#.#", "#.#", "#.#", ".#." };
                case 'R': return new[] { "##.", "#.#", "##.", "#.#", "#.#" };
                case 'U': return new[] { "#.#", "#.#", "#.#", "#.#", "###" };
                case 'Y': return new[] { "#.#", "#.#", ".#.", ".#.", ".#." };
                default: return new[] { "...", "...", "...", "...", "..." };
            }
        }

        private void PositionDetailText2()
        {
            if (_detailText2 == null || !_detailText2Visible) return;
            float textH = _detailText != null ? _detailText.preferredHeight : 0f;
            float y = 30f + textH + (_detailChartVisible ? ChartHeight + 30f : 0f);
            var rt = _detailText2.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(0f, -y);
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, _detailText2.preferredHeight);
        }

        private void ResetDetailScroll()
        {
            if (_detailText == null || _detailScroll == null) return;
            float viewportH = _detailScroll.viewport != null ? _detailScroll.viewport.rect.height : 0f;
            // When the gear icon is showing it sits below the
            // text: gap + the 96px icon + bottom slack on top
            // of the usual padding.
            float h = Mathf.Max(viewportH, _detailText.preferredHeight + 14f
                + (_detailChartVisible ? ChartHeight + 54f : 0f)
                + (_detailText2Visible && _detailText2 != null ? _detailText2.preferredHeight + 10f : 0f)
                + (_detailIconVisible ? 118f : 0f));
            _detailContentRt.sizeDelta = new Vector2(0f, h);
            _detailScroll.verticalNormalizedPosition = 1f;
        }

        private static string FirstLine(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            int cut = body.IndexOf('\n');
            return cut >= 0 ? body.Substring(0, cut) : body;
        }

        private static string FormatTime(string utc)
        {
            if (string.IsNullOrEmpty(utc)) return "";
            if (!DateTime.TryParse(utc, null, DateTimeStyles.RoundtripKind, out var t)) return "";
            var local = t.ToLocalTime();
            return local.Date == DateTime.Now.Date
                ? local.ToString("HH:mm")
                : local.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
