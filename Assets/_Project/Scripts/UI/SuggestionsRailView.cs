using System;
using System.Collections.Generic;
using System.Linq;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Research;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Suggestions rail (Patrick 2026-12-09): a slim
    /// stack of action cards docked on the LEFT edge of the Base
    /// and Map screens — the right edge belongs to the march
    /// tracker. Every second it scores each candidate suggestion
    /// from the live game state and shows the best three; the
    /// order is dynamic (Patrick: the same items must not sit in
    /// the same positions), because each score is computed from
    /// current numbers — energy at 99% outranks an army that just
    /// got home, a fat Salvage bank outranks a quiet Lab.
    /// The top card wears the gold edge. Tapping a card navigates;
    /// the ✕ dismisses that suggestion until its facts change
    /// materially. The header chevron folds the rail to an edge
    /// tab with a count badge; it starts expanded.
    /// Visibility is Bootstrap's call (CanShow): Base or Map only,
    /// never while a tour is running (Patrick 2026-12-09), never
    /// in the lair, the intro, or over the Inbox.</summary>
    public class SuggestionsRailView : MonoBehaviour
    {
        private sealed class Suggestion
        {
            public string RuleId;
            public float Score;
            public string Plate;
            public string Title;
            public string Detail;
            public string FactsKey;
            public Action OnTap;
        }

        private GameController _controller;
        private GameObject _root;
        private GameObject _tabRoot;
        private Text _badgeText;
        private readonly GameObject[] _cards = new GameObject[3];
        private readonly Text[] _cardPlates = new Text[3];
        private readonly Text[] _cardTitles = new Text[3];
        private readonly Text[] _cardDetails = new Text[3];
        private readonly GameObject[] _cardStrips = new GameObject[3];
        private readonly Suggestion[] _shown = new Suggestion[3];
        private readonly Dictionary<string, string> _dismissed =
            new Dictionary<string, string>();
        private bool _expanded = true;
        private bool _evaluated;
        private bool _wasShowing;
        private GameState _evaluatedState;
        private float _timer;
        private int _liveCount;
        private string _signature = "";

        public Func<bool> CanShow;
        public Func<int, bool> IsArmyOut;
        public Func<MapPointKind, bool> IsFarmingResource;
        public Action<NavTab> GoToTab;
        public Action<BuildingId> OpenBuilding;
        public Action OpenCampFind;
        public Action OpenLair;
        public Func<int> QuestsClaimable;
        public Func<bool> QuestsAnyClaimed;
        public Func<string> QuestsDayStamp;
        public Action OpenQuests;
        public Func<bool> SkillUpAvailable;

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            var cardColor = new Color(0.09f, 0.15f, 0.27f, 0.98f);

            _root = UIHelpers.Panel(canvas.gameObject, "SuggestionsRail",
                new Color(0f, 0f, 0f, 0f),
                new Vector2(0.008f, 0.485f), new Vector2(0.228f, 0.815f),
                Vector2.zero, Vector2.zero);
            _root.GetComponent<Image>().raycastTarget = false;
            // A dim backdrop behind the stack (Patrick
            // 2026-12-09: the cards read dim against the
            // bright terrain) — contrast first, then the
            // brighter card colours do the rest.
            var backdrop = UIHelpers.Panel(_root, "RailBackdrop",
                new Color(0.03f, 0.05f, 0.10f, 0.55f),
                new Vector2(-0.04f, -0.03f), new Vector2(1.04f, 1.03f),
                Vector2.zero, Vector2.zero);
            backdrop.GetComponent<Image>().raycastTarget = false;

            var head = UIHelpers.LabelInRect(_root, "RailHead",
                "<b>SUGGESTED</b>", 13, UIHelpers.Hex("#FFD166"),
                new Rect(0.01f, 0.945f, 0.78f, 1f), TextAnchor.MiddleLeft);
            head.raycastTarget = false;
            var collapse = UIHelpers.Button(_root, "RailCollapse", "‹", 17,
                UIHelpers.Hex("#1A3450"), Color.white);
            var crt = collapse.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.84f, 0.94f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            collapse.onClick.AddListener(() => { _expanded = false; ApplyVisibility(); });
            // Collapse icon (Patrick 2026-12-09: the plain
            // glyph was bland) — panel-with-chevron plate
            // when the texture is installed; glyph fallback.
            var collapseTex = Resources.Load<Texture2D>("Textures/RailCollapseIcon");
            if (collapseTex != null)
            {
                var ctext = collapse.GetComponentInChildren<Text>();
                if (ctext != null) ctext.text = "";
                var iconGo = new GameObject("CollapseIcon");
                iconGo.transform.SetParent(collapse.transform, false);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.sprite = Sprite.Create(collapseTex,
                    new Rect(0f, 0f, collapseTex.width, collapseTex.height),
                    new Vector2(0.5f, 0.5f));
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = new Vector2(0.16f, 0.12f);
                irt.anchorMax = new Vector2(0.84f, 0.88f);
                irt.offsetMin = Vector2.zero;
                irt.offsetMax = Vector2.zero;
            }

            for (int i = 0; i < 3; i++)
            {
                float top = 0.935f - i * 0.305f;
                float bottom = top - 0.285f;
                var card = UIHelpers.Panel(_root, "SuggestCard" + i, cardColor,
                    new Vector2(0f, bottom), new Vector2(1f, top),
                    Vector2.zero, Vector2.zero);
                _cards[i] = card;

                var strip = UIHelpers.Panel(card, "TopStrip",
                    UIHelpers.Hex("#FFD166"),
                    new Vector2(0f, 0f), new Vector2(0.024f, 1f),
                    Vector2.zero, Vector2.zero);
                strip.GetComponent<Image>().raycastTarget = false;
                _cardStrips[i] = strip;

                var plate = UIHelpers.Panel(card, "Plate",
                    UIHelpers.Hex("#1B3A5C"),
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(8f, -19f), new Vector2(46f, 19f));
                plate.GetComponent<Image>().raycastTarget = false;
                var plateText = UIHelpers.LabelInRect(plate, "PlateText", "", 14,
                    UIHelpers.Hex("#A8E4FF"), new Rect(0f, 0f, 1f, 1f),
                    TextAnchor.MiddleCenter);
                plateText.raycastTarget = false;
                _cardPlates[i] = plateText;

                var title = UIHelpers.LabelInRect(card, "Title", "", 16,
                    Color.white, new Rect(0.21f, 0.61f, 0.90f, 0.97f),
                    TextAnchor.UpperLeft);
                title.raycastTarget = false;
                _cardTitles[i] = title;
                var detail = UIHelpers.LabelInRect(card, "Detail", "", 17,
                    UIHelpers.Hex("#9FD8FF"), new Rect(0.21f, 0.03f, 0.90f, 0.58f),
                    TextAnchor.UpperLeft);
                detail.raycastTarget = false;
                _cardDetails[i] = detail;
                var go = UIHelpers.LabelInRect(card, "Go", "›", 20,
                    UIHelpers.Hex("#FFD166"), new Rect(0.905f, 0.22f, 0.99f, 0.72f),
                    TextAnchor.MiddleCenter);
                go.raycastTarget = false;

                int idx = i;
                var tap = UIHelpers.Button(card, "Tap", "", 1,
                    new Color(0f, 0f, 0f, 0f), Color.white);
                var trt = tap.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = Vector2.zero;
                trt.offsetMax = Vector2.zero;
                tap.onClick.AddListener(() =>
                {
                    var s = _shown[idx];
                    if (s != null && s.OnTap != null) s.OnTap();
                });
                var dismiss = UIHelpers.Button(card, "Dismiss", "✕", 11,
                    new Color(0.07f, 0.11f, 0.20f, 1f), UIHelpers.Hex("#5F7899"));
                var drt = dismiss.GetComponent<RectTransform>();
                drt.anchorMin = new Vector2(0.90f, 0.70f);
                drt.anchorMax = new Vector2(0.995f, 0.99f);
                drt.offsetMin = Vector2.zero;
                drt.offsetMax = Vector2.zero;
                dismiss.onClick.AddListener(() =>
                {
                    var s = _shown[idx];
                    if (s != null)
                    {
                        _dismissed[s.RuleId] = s.FactsKey;
                        Evaluate();
                        ApplyVisibility();
                    }
                });
            }

            var tab = UIHelpers.Button(canvas.gameObject, "SuggestionsTab", "»", 20,
                cardColor, UIHelpers.Hex("#FFD166"));
            _tabRoot = tab.gameObject;
            var tabRt = tab.GetComponent<RectTransform>();
            tabRt.anchorMin = new Vector2(0f, 0.615f);
            tabRt.anchorMax = new Vector2(0f, 0.815f);
            tabRt.offsetMin = Vector2.zero;
            tabRt.offsetMax = new Vector2(34f, 0f);
            tab.onClick.AddListener(() => { _expanded = true; ApplyVisibility(); });
            var badge = UIHelpers.Panel(_tabRoot, "Badge",
                new Color(0.85f, 0.25f, 0.22f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-17f, -17f), new Vector2(1f, 1f));
            badge.GetComponent<Image>().raycastTarget = false;
            _badgeText = UIHelpers.LabelInRect(badge, "BadgeText", "", 11,
                Color.white, new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _badgeText.raycastTarget = false;

            _root.SetActive(false);
            _tabRoot.SetActive(false);
        }

        private void Update()
        {
            if (_root == null) return;
            bool show = CanShow != null && CanShow();
            if (!show)
            {
                _wasShowing = false;
                if (_root.activeSelf) _root.SetActive(false);
                if (_tabRoot.activeSelf) _tabRoot.SetActive(false);
                return;
            }
            _timer += Time.deltaTime;
            // The first frame back (and the first frame on a
            // new account's state) evaluates BEFORE anything
            // paints: without this, ApplyVisibility below
            // could light the roots on the previous
            // evaluation's cards for up to a second — the
            // stale flash Patrick caught on video at Tour
            // 1's end (2026-12-11), where a fresh account
            // briefly wore the last session's suggestions.
            var st = _controller != null ? _controller.State : null;
            if (!_wasShowing || !_evaluated || _timer >= 1f || st != _evaluatedState)
            {
                _timer = 0f;
                Evaluate();
            }
            _wasShowing = true;
            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            bool any = _liveCount > 0;
            bool rootOn = any && _expanded;
            bool tabOn = any && !_expanded;
            if (_root.activeSelf != rootOn) _root.SetActive(rootOn);
            if (_tabRoot.activeSelf != tabOn) _tabRoot.SetActive(tabOn);
        }

        private void Evaluate()
        {
            _evaluated = true;
            for (int i = 0; i < 3; i++) _shown[i] = null;
            _liveCount = 0;
            var state = _controller != null ? _controller.State : null;
            _evaluatedState = state;
            if (state == null) { _signature = ""; return; }

            var all = new List<Suggestion>();
            AddInjured(all, state);
            AddQuests(all, state);
            // The rail's handoff (Patrick 2026-12-11): an
            // idle army plus a resource worth harvesting
            // earns the specific farming card, which stands
            // in for the generic idle card; with no farm
            // worth naming, the idle card speaks as before.
            int idleSlot = FirstIdleArmySlot(state);
            bool farmShown = AddFarmPrompt(all, state, idleSlot);
            if (!farmShown) AddIdleArmy(all, state, idleSlot);
            AddEnergy(all, state);
            AddLair(all, state);
            AddLab(all, state);
            AddHero(all, state);
            AddMilestoneUpgrade(all, state);
            AddGear(all, state);
            AddSkillUp(all, state);
            AddNexus(all, state);
            AddFirstBuild(all, state);
            AddRecruitHeadroom(all, state);
            AddLowestStock(all, state, all.Exists(s => s.RuleId == "idle" || s.RuleId == "farm"));

            var live = new List<Suggestion>();
            foreach (var s in all)
            {
                string seen;
                if (_dismissed.TryGetValue(s.RuleId, out seen) && seen == s.FactsKey)
                    continue;
                live.Add(s);
            }
            var ordered = live.OrderByDescending(s => s.Score).ToList();
            _liveCount = ordered.Count;

            var sig = new System.Text.StringBuilder();
            for (int i = 0; i < ordered.Count && i < 3; i++)
            {
                var s = ordered[i];
                _shown[i] = s;
                sig.Append(s.RuleId).Append('|').Append(s.Title)
                   .Append('|').Append(s.Detail).Append(';');
            }
            if (_badgeText != null) _badgeText.text = _liveCount.ToString();
            if (sig.ToString() == _signature) return;
            _signature = sig.ToString();
            for (int i = 0; i < 3; i++)
            {
                var s = _shown[i];
                _cards[i].SetActive(s != null);
                if (s == null) continue;
                _cardPlates[i].text = s.Plate;
                _cardTitles[i].text = "<b>" + s.Title + "</b>";
                _cardDetails[i].text = s.Detail;
                _cardStrips[i].SetActive(i == 0);
            }
        }

        private static string CostText(ResourceCost c)
        {
            var parts = new List<string>();
            if (c.Biomass > 0) parts.Add($"{c.Biomass:N0} Biomass");
            if (c.Alloy > 0) parts.Add($"{c.Alloy:N0} Alloy");
            if (c.Helium3 > 0) parts.Add($"{c.Helium3:N0} Helium-3");
            return string.Join(" · ", parts);
        }

        private void AddInjured(List<Suggestion> all, GameState state)
        {
            int n = state.Injured != null ? state.Injured.Count : 0;
            if (n < 5 || _controller.Hospital == null) return;
            var total = ResourceCost.Zero;
            foreach (var unit in state.Injured)
            {
                var c = _controller.Hospital.HealCost(unit);
                total = new ResourceCost(total.Biomass + c.Biomass,
                    total.Alloy + c.Alloy, total.Helium3 + c.Helium3);
            }
            if (!_controller.Economy.CanAfford(total)) return;
            all.Add(new Suggestion
            {
                RuleId = "injured",
                Score = 45f + Math.Min(30f, n * 1.5f),
                Plate = "+",
                Title = $"{n} troops are injured",
                Detail = $"Healing is instant at the Hospital — {CostText(total)}.",
                FactsKey = "inj" + (n / 5),
                OnTap = () => { if (OpenBuilding != null) OpenBuilding(BuildingId.Hospital); }
            });
        }

        // The first unlocked army standing at home with
        // troops assigned, or -1 when there is none.
        private int FirstIdleArmySlot(GameState state)
        {
            if (IsArmyOut == null) return -1;
            for (int slot = 0; slot < GameState.MaxArmies; slot++)
            {
                if (!state.ArmyUnlocked(slot) || IsArmyOut(slot)) continue;
                var roster = state.GetRoster(slot);
                if (roster == null || roster.Count == 0) continue;
                return slot;
            }
            return -1;
        }

        private void AddIdleArmy(List<Suggestion> all, GameState state, int slot)
        {
            if (slot < 0) return;
            int s = slot;
            all.Add(new Suggestion
            {
                RuleId = "idle",
                Score = 58f,
                Plate = "A" + (s + 1),
                Title = $"Army {s + 1} is idle",
                Detail = "Send it to a camp or a node — idle troops earn nothing.",
                FactsKey = "idle" + s,
                // Opens the camp menu, not just the Map
                // (Patrick 2026-12-10): the camp list is
                // where an idle army gets spent.
                OnTap = () =>
                {
                    if (OpenCampFind != null) OpenCampFind();
                    else if (GoToTab != null) GoToTab(NavTab.Map);
                }
            });
        }

        // The farming handoff (Patrick 2026-12-11): when an
        // army stands idle and a resource is low, name the
        // farm instead of speaking generally — the card the
        // player meets right after Tour 1 hands them over.
        // It stands down while any march is running (out or
        // homeward) so it never nags mid-farm, and when an
        // army is already harvesting that resource. Returns
        // true when the card was added, so the generic idle
        // card can stand aside for the same army.
        private bool AddFarmPrompt(List<Suggestion> all, GameState state, int idleSlot)
        {
            if (idleSlot < 0 || _controller.Economy == null) return false;
            if (state.MarchPhase != null)
            {
                for (int i = 0; i < state.MarchPhase.Length; i++)
                    if (state.MarchPhase[i] != 0) return false;
            }
            int cap = _controller.Economy.StorageCap;
            if (cap <= 0) return false;
            string[] names = { "Biomass", "Alloy", "Helium-3" };
            int[] stocks = { state.Biomass, state.Alloy, state.Helium3 };
            int worst = -1;
            float worstRatio = 0.15f;
            for (int i = 0; i < 3; i++)
            {
                float ratio = stocks[i] / (float)cap;
                if (ratio < worstRatio) { worstRatio = ratio; worst = i; }
            }
            if (worst < 0) return false;
            var kinds = new[] { MapPointKind.Biomass, MapPointKind.Alloy, MapPointKind.Helium3 };
            if (IsFarmingResource != null && IsFarmingResource(kinds[worst])) return false;
            all.Add(new Suggestion
            {
                RuleId = "farm",
                Score = 62f,
                Plate = "FM",
                Title = $"{names[worst]} is running low",
                Detail = $"{stocks[worst]:N0} of {cap:N0} stored. Send Army {idleSlot + 1} to farm a {names[worst]} node.",
                FactsKey = "fm" + worst + ":" + (int)(worstRatio * 50f) + ":" + idleSlot,
                OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Map); }
            });
            return true;
        }

        // Quests reminder (Patrick 2026-12-12): two states.
        // A reward sitting unclaimed tops the rail and opens
        // the Quests panel on tap; before anything is
        // claimed today, a starter card announces the fresh
        // set instead — with none done, as on a fresh
        // morning, that card is the only signal quests
        // exist. The starter scores 64: above the Lab card's
        // 62/50 in both its branches (Patrick's call after
        // the first Play video ranked it fourth, unseen),
        // below the hero and lair-first cards. FactsKeys
        // carry the claimable count / the day stamp, so
        // dismissals re-arm when the facts change.
        private void AddQuests(List<Suggestion> all, GameState state)
        {
            if (QuestsClaimable == null || OpenQuests == null) return;
            int n = QuestsClaimable();
            if (n > 0)
            {
                all.Add(new Suggestion
                {
                    RuleId = "quests",
                    Score = 84f,
                    Plate = "Q",
                    Title = n == 1 ? "Quest reward waiting" : n + " quest rewards waiting",
                    Detail = "Open Quests to claim.",
                    FactsKey = "claimable=" + n,
                    OnTap = () => OpenQuests()
                });
                return;
            }
            if (QuestsAnyClaimed == null || QuestsAnyClaimed()) return;
            all.Add(new Suggestion
            {
                RuleId = "quests",
                Score = 64f,
                Plate = "Q",
                Title = "Today's quests are up",
                Detail = "Fresh quests for today — tap to view.",
                FactsKey = "starter=" + (QuestsDayStamp != null ? QuestsDayStamp() : ""),
                OnTap = () => OpenQuests()
            });
        }

        private void AddEnergy(List<Suggestion> all, GameState state)
        {
            int cap = _controller.Balance != null
                ? _controller.Balance.MaxEnergyFor(state.NexusLevel) : 0;
            if (cap <= 0 || state.Energy < cap * 0.9f) return;
            // Spendable check (Patrick 2026-12-10): near-full
            // energy earns a card only when something can
            // actually spend it — a free army with troops for
            // a camp, or the lair (Nexus 10+, a hero standing,
            // stage price in hand). Right after Tour 1 the
            // only army is out farming and the lair is locked,
            // so the old card pointed at a FIND menu the
            // player could not use. The card returns on its
            // own once an army is home — evaluation is live.
            bool campRoute = true; // legacy assumption when unwired
            bool lairRoute = state.NexusLevel >= 10 && state.Heroes != null
                && state.Heroes.Count >= 1 && state.TotalEnergy >= 50;
            if (IsArmyOut != null)
            {
                campRoute = false;
                for (int slot = 0; slot < GameState.MaxArmies; slot++)
                {
                    if (!state.ArmyUnlocked(slot) || IsArmyOut(slot)) continue;
                    var roster = state.GetRoster(slot);
                    if (roster != null && roster.Count > 0) { campRoute = true; break; }
                }
                if (!campRoute && !lairRoute) return;
            }
            float pct = state.Energy / (float)cap;
            all.Add(new Suggestion
            {
                RuleId = "energy",
                Score = Math.Min(82f, 50f + (pct - 0.9f) * 300f),
                Plate = "EN",
                Title = "Energy nearly full",
                Detail = $"{state.Energy:N0} / {cap:N0} — spend it before the midnight refill.",
                FactsKey = "en" + (int)(pct * 20f),
                OnTap = () =>
                {
                    if (campRoute && OpenCampFind != null) OpenCampFind();
                    else if (!campRoute && lairRoute && OpenLair != null) OpenLair();
                    else if (OpenCampFind != null) OpenCampFind();
                    else if (GoToTab != null) GoToTab(NavTab.Map);
                }
            });
        }

        private void AddLair(List<Suggestion> all, GameState state)
        {
            if (state.NexusLevel < 10 || state.Heroes == null) return;
            if (state.BossLevelDefeated <= 0)
            {
                if (state.Heroes.Count < 3) return;
                all.Add(new Suggestion
                {
                    RuleId = "lairfirst",
                    Score = 72f,
                    Plate = "L1",
                    Title = "Ready for Morbius 3",
                    Detail = "Three heroes stand ready. Stage 1 costs 50 energy — a win pays a gear piece.",
                    FactsKey = "lairfirst",
                    OnTap = () =>
                    {
                        if (OpenLair != null) OpenLair();
                        else if (GoToTab != null) GoToTab(NavTab.Map);
                    }
                });
                return;
            }
            int stage = Math.Min(state.BossLevelDefeated, 15);
            int cost = 50 + 15 * (stage - 1);
            if (state.TotalEnergy < cost) return;
            all.Add(new Suggestion
            {
                RuleId = "lairfarm",
                Score = 46f + stage * 1.5f,
                Plate = "L" + stage,
                Title = $"Farm Morbius 3 — stage {stage}",
                Detail = $"Beaten before. Every win pays a gear piece, and 30% of the {cost} energy comes back.",
                FactsKey = "lairfarm" + stage,
                OnTap = () =>
                {
                    if (OpenLair != null) OpenLair();
                    else if (GoToTab != null) GoToTab(NavTab.Map);
                }
            });
        }

        private void AddLab(List<Suggestion> all, GameState state)
        {
            var research = _controller.Research;
            if (research == null || research.IsResearching) return;
            if (state.GetLevel(BuildingId.ResearchLab) < 1) return;
            if (_controller.ResearchDefinitions == null) return;
            ResearchDefinition best = null;
            ResourceCost bestCost = ResourceCost.Zero;
            bool bestInProgress = false;
            foreach (var def in _controller.ResearchDefinitions)
            {
                if (def == null) continue;
                ResourceCost cost; string reason;
                if (research.CheckResearch(def, out cost, out reason)
                    != ResearchStatus.CanResearch) continue;
                bool inProgress = research.GetLevel(def.Id) > 0;
                if (best == null || (inProgress && !bestInProgress))
                {
                    best = def; bestCost = cost; bestInProgress = inProgress;
                }
            }
            if (best == null) return;
            int target = research.GetLevel(best.Id) + 1;
            int timer = ResearchService.TimerMinutesForLevel(target);
            string detail = bestCost.Biomass == 0 && bestCost.Alloy == 0 && bestCost.Helium3 == 0
                ? $"{best.DisplayName} {target} is free — your first research. {timer} min."
                : $"{best.DisplayName} {target} — {CostText(bestCost)}, {timer} min.";
            all.Add(new Suggestion
            {
                RuleId = "lab",
                Score = bestInProgress ? 62f : 50f,
                Plate = "LAB",
                Title = "The Lab is idle",
                Detail = detail,
                FactsKey = "lab" + (int)best.Id + ":" + target,
                OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Research); }
            });
        }

        private void AddHero(List<Suggestion> all, GameState state)
        {
            if (_controller.Recruitment == null || _controller.UnitDefinitions == null) return;
            foreach (var def in _controller.UnitDefinitions)
            {
                if (def == null || !def.IsHero) continue;
                ResourceCost cost; string reason;
                if (_controller.Recruitment.CheckRecruit(def, out cost, out reason)
                    != RecruitStatus.CanRecruit) continue;
                all.Add(new Suggestion
                {
                    RuleId = "hero",
                    Score = 66f,
                    Plate = "★",
                    Title = $"Recruit {ShortHeroName(def.Id)}",
                    Detail = $"{def.DisplayName} — {CostText(cost)}.",
                    FactsKey = "hero" + (int)def.Id,
                    OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Heroes); }
                });
                return;
            }
        }

        // Milestone upgrades (Patrick 2026-12-09): not every
        // affordable upgrade — only the ones that unlock
        // something. One card: the best milestone available.
        private void AddMilestoneUpgrade(List<Suggestion> all, GameState state)
        {
            if (_controller.BuildingDefinitions == null) return;
            var economy = _controller.Economy;

            // Barracks tier gates, highest tier first: the
            // next barracks level IS a tier unlock.
            var barracks = new[] { BuildingId.MarineFoundry, BuildingId.NovaArsenal, BuildingId.AegisMotorPool };
            for (int tier = 6; tier >= 2; tier--)
            {
                int gate = RecruitmentService.RequiredBarracksLevel(tier);
                foreach (var bid in barracks)
                {
                    if (state.GetLevel(bid) != gate - 1) continue;
                    if (state.NexusLevel < gate) continue;
                    var def = _controller.BuildingDefinitions.Find(d => d.Id == bid);
                    if (def == null) continue;
                    var cost = economy.UpgradeCost(def, gate);
                    if (!economy.CanAfford(cost)) continue;
                    string unitName = null;
                    if (_controller.UnitDefinitions != null)
                    {
                        var u = _controller.UnitDefinitions.Find(x => !x.IsHero
                            && x.BarracksBuilding == bid && x.Tier == tier);
                        if (u != null) unitName = u.DisplayName;
                    }
                    var b = bid;
                    all.Add(new Suggestion
                    {
                        RuleId = "upgrade",
                        Score = 64f,
                        Plate = "UP",
                        Title = $"Upgrade the {def.DisplayName}",
                        Detail = unitName != null
                            ? $"Level {gate} unlocks Tier {tier} — the {unitName}. {CostText(cost)}."
                            : $"Level {gate} unlocks Tier {tier} units. {CostText(cost)}.",
                        FactsKey = "up" + (int)b + ":" + gate,
                        OnTap = () => { if (OpenBuilding != null) OpenBuilding(b); }
                    });
                    return;
                }
            }

            // A started research waiting on Lab level.
            var research = _controller.Research;
            if (research != null && _controller.ResearchDefinitions != null
                && state.GetLevel(BuildingId.ResearchLab) >= 1)
            {
                foreach (var def in _controller.ResearchDefinitions)
                {
                    if (def == null || research.GetLevel(def.Id) <= 0) continue;
                    ResourceCost rc; string reason;
                    if (research.CheckResearch(def, out rc, out reason)
                        != ResearchStatus.LabLevelGate) continue;
                    int labLevel = state.GetLevel(BuildingId.ResearchLab);
                    if (labLevel >= state.NexusLevel) break;
                    var labDef = _controller.BuildingDefinitions.Find(
                        d => d.Id == BuildingId.ResearchLab);
                    if (labDef == null) break;
                    var cost = economy.UpgradeCost(labDef, labLevel + 1);
                    if (!economy.CanAfford(cost)) break;
                    all.Add(new Suggestion
                    {
                        RuleId = "upgrade",
                        Score = 64f,
                        Plate = "UP",
                        Title = "Upgrade the Research Lab",
                        Detail = $"{def.DisplayName} {research.GetLevel(def.Id) + 1} waits on Lab level {research.GetLevel(def.Id) + 1}. {CostText(cost)}.",
                        FactsKey = "uplab:" + (labLevel + 1),
                        OnTap = () => { if (OpenBuilding != null) OpenBuilding(BuildingId.ResearchLab); }
                    });
                    return;
                }
            }

            // Hospital 10 unlocks Dr. Ward.
            if (state.GetLevel(BuildingId.Hospital) == RecruitmentService.MedicHospitalLevel - 1
                && state.NexusLevel >= RecruitmentService.MedicHospitalLevel
                && (state.Heroes == null
                    || !state.Heroes.Exists(h => h.Id == UnitId.HeroWard)))
            {
                var hospDef = _controller.BuildingDefinitions.Find(
                    d => d.Id == BuildingId.Hospital);
                if (hospDef != null)
                {
                    var cost = economy.UpgradeCost(hospDef,
                        RecruitmentService.MedicHospitalLevel);
                    if (economy.CanAfford(cost))
                    {
                        all.Add(new Suggestion
                        {
                            RuleId = "upgrade",
                            Score = 64f,
                            Plate = "UP",
                            Title = "Upgrade the Hospital",
                            Detail = $"Level {RecruitmentService.MedicHospitalLevel} unlocks Dr. Ward, your Medic. {CostText(cost)}.",
                            FactsKey = "uphosp:10",
                            OnTap = () => { if (OpenBuilding != null) OpenBuilding(BuildingId.Hospital); }
                        });
                    }
                }
            }
        }

        private void AddGear(List<Suggestion> all, GameState state)
        {
            if (state.Salvage < 40 || state.GearInventory == null) return;
            GearPiece best = null;
            foreach (var piece in state.GearInventory)
            {
                if (piece == null || piece.EquippedHero == 0 || piece.Level >= 4) continue;
                if (best == null || piece.Level < best.Level) best = piece;
            }
            if (best == null) return;
            int cost = GearService.LevelUpCost(best);
            if (state.Salvage < cost) return;
            string hero = ShortHeroName((UnitId)best.EquippedHero);
            string slot = ((GearSlot)best.Slot).ToString();
            all.Add(new Suggestion
            {
                RuleId = "gear",
                Score = 34f + Math.Min(26f, state.Salvage / 10f),
                Plate = "GR",
                Title = $"Level {hero}'s {slot}",
                Detail = $"From +{best.Level} to +{best.Level + 1} costs {cost} Salvage — {state.Salvage:N0} banked.",
                FactsKey = "gear" + best.Id + ":" + best.Level,
                OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Heroes); }
            });
        }

        // Skill ranks (2026-12-12): the service decides
        // whether a rank can actually be bought right now
        // (hero level gate + Salvage + the gear-basics
        // guard); the card just points at the Heroes tab,
        // where the SKILLS screen takes the purchase. The
        // FactsKey buckets Salvage by 50 so the dismissal
        // re-arms as the bank meaningfully grows.
        private void AddSkillUp(List<Suggestion> all, GameState state)
        {
            if (SkillUpAvailable == null || !SkillUpAvailable()) return;
            all.Add(new Suggestion
            {
                RuleId = "skillup",
                Score = 59f,
                Plate = "SK",
                Title = "A hero skill can rank up",
                Detail = "Salvage is ready — open a hero's Skills to spend it.",
                FactsKey = "salvage=" + (state.Salvage / 50),
                OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Heroes); }
            });
        }

        private void AddNexus(List<Suggestion> all, GameState state)
        {
            if (state.NexusLevel >= 30 || _controller.BuildingDefinitions == null) return;
            var nexus = _controller.BuildingDefinitions.Find(d => d.IsCommandNexus);
            if (nexus == null) return;
            var cost = _controller.Economy.UpgradeCost(nexus, state.NexusLevel + 1);
            if (cost.Biomass <= 0 || cost.Alloy <= 0) return;
            float ratioB = state.Biomass / (float)cost.Biomass;
            float ratioA = state.Alloy / (float)cost.Alloy;
            float minRatio = Math.Min(ratioB, ratioA);
            if (minRatio < 1.25f) return;
            all.Add(new Suggestion
            {
                RuleId = "nexus",
                Score = 40f + Math.Min(24f, (minRatio - 1.25f) * 32f),
                Plate = "NX",
                Title = $"Nexus {state.NexusLevel + 1} is affordable",
                Detail = $"{CostText(cost)} — with a surplus left over.",
                FactsKey = "nx" + state.NexusLevel,
                OnTap = () => { if (OpenBuilding != null) OpenBuilding(BuildingId.CommandNexus); }
            });
        }

        private void AddFirstBuild(List<Suggestion> all, GameState state)
        {
            if (_controller.BuildingDefinitions == null) return;
            foreach (var def in _controller.BuildingDefinitions)
            {
                if (def == null || def.IsCommandNexus) continue;
                if (def.UnlockNexusLevel > state.NexusLevel) continue;
                if (state.GetLevel(def.Id) > 0) continue;
                var cost = _controller.Economy.UpgradeCost(def, 1);
                if (!_controller.Economy.CanAfford(cost)) continue;
                var d = def;
                all.Add(new Suggestion
                {
                    RuleId = "build",
                    Score = 60f,
                    Plate = "BLD",
                    Title = $"Build the {d.DisplayName}",
                    Detail = $"Unlocked at Nexus {d.UnlockNexusLevel} — {CostText(cost)}.",
                    FactsKey = "bld" + (int)d.Id,
                    OnTap = () => { if (OpenBuilding != null) OpenBuilding(d.Id); }
                });
                return;
            }
        }

        private void AddRecruitHeadroom(List<Suggestion> all, GameState state)
        {
            if (state.NexusLevel >= 10) return;
            int cap = state.ArmySlotCap;
            for (int slot = 0; slot < GameState.MaxArmies; slot++)
            {
                if (!state.ArmyUnlocked(slot)) continue;
                var roster = state.GetRoster(slot);
                int count = roster != null ? roster.Count : 0;
                if (count >= cap / 2) continue;
                int s = slot;
                // Reserve = owned troops in no roster: the
                // pool the Army tab assigns FROM. The old
                // card always claimed "recruits wait in the
                // Army tab" — but recruiting happens at a
                // barracks, and with an empty reserve the
                // Army tab has nothing to add (Patrick
                // 2026-12-10, the Jasper state: all 9 owned
                // troops already assigned).
                int reserve = 0;
                if (state.Army != null)
                {
                    foreach (var unit in state.Army)
                    {
                        if (unit == null) continue;
                        bool assigned = false;
                        for (int a = 0; a < GameState.MaxArmies && !assigned; a++)
                        {
                            var r = state.GetRoster(a);
                            if (r != null && r.Contains(unit)) assigned = true;
                        }
                        if (!assigned) reserve++;
                    }
                }
                if (reserve > 0)
                {
                    // While that army is out, the card
                    // says so instead of sending the player
                    // in blind (Patrick 2026-12-10, the
                    // Junker state): the roster is locked
                    // until it returns, so the wording —
                    // not the destination — carries the
                    // fact. The Army tab shows the lock and
                    // the reserve count; assignment unlocks
                    // when the army is home. The recruit
                    // variant below needs no such note:
                    // barracks work while armies march.
                    bool outNow = IsArmyOut != null && IsArmyOut(s);
                    all.Add(new Suggestion
                    {
                        RuleId = "recruit",
                        Score = 38f,
                        Plate = "RC",
                        Title = $"Army {s + 1} is under strength",
                        Detail = outNow
                            ? $"{count} of {cap} slots filled — {reserve} in reserve. Army {s + 1} is out; assign them when it returns."
                            : $"{count} of {cap} slots filled — {reserve} in reserve. Assign them in the Army tab.",
                        FactsKey = "rc" + s + ":" + (count / 4) + ":" + (reserve / 4) + (outNow ? ":out" : ""),
                        // While the army is out the card is
                        // information only (Patrick 2026-12-10):
                        // a tap must not carry the player to a
                        // locked screen, so no destination.
                        OnTap = outNow ? (Action)null
                            : () => { if (GoToTab != null) GoToTab(NavTab.Army); }
                    });
                    return;
                }
                // Empty reserve: the bottleneck is recruiting
                // itself. Point at the barracks of the
                // cheapest troop recruitable right now
                // (CheckRecruit covers barracks standing,
                // tier gate and price); if nothing can be
                // recruited, the card has no action — the
                // stock card's farm push is the useful one.
                UnitDefinition best = null;
                ResourceCost bestCost = ResourceCost.Zero;
                int bestTotal = int.MaxValue;
                if (_controller.Recruitment != null && _controller.UnitDefinitions != null)
                {
                    foreach (var def in _controller.UnitDefinitions)
                    {
                        if (def == null || def.IsHero) continue;
                        ResourceCost c; string why;
                        if (_controller.Recruitment.CheckRecruit(def, out c, out why)
                            != RecruitStatus.CanRecruit) continue;
                        int total = c.Biomass + c.Alloy + c.Helium3;
                        if (total < bestTotal) { best = def; bestCost = c; bestTotal = total; }
                    }
                }
                if (best == null) return;
                var bd = best;
                string barracks = "barracks";
                if (_controller.BuildingDefinitions != null)
                {
                    var bdef = _controller.BuildingDefinitions.Find(d => d.Id == bd.BarracksBuilding);
                    if (bdef != null) barracks = bdef.DisplayName;
                }
                all.Add(new Suggestion
                {
                    RuleId = "recruit",
                    Score = 38f,
                    Plate = "RC",
                    Title = $"Army {s + 1} is under strength",
                    Detail = $"{count} of {cap} slots filled, none in reserve. Recruit at the {barracks} — {CostText(bestCost)} a troop.",
                    FactsKey = "rcr" + s + ":" + (int)bd.Id,
                    OnTap = () => { if (OpenBuilding != null) OpenBuilding(bd.BarracksBuilding); }
                });
                return;
            }
        }

        private void AddLowestStock(List<Suggestion> all, GameState state, bool idleArmyShown)
        {
            if (idleArmyShown) return;
            int cap = _controller.Economy.StorageCap;
            if (cap <= 0) return;
            string[] names = { "Biomass", "Alloy", "Helium-3" };
            int[] stocks = { state.Biomass, state.Alloy, state.Helium3 };
            int worst = -1;
            float worstRatio = 0.15f;
            for (int i = 0; i < 3; i++)
            {
                float ratio = stocks[i] / (float)cap;
                if (ratio < worstRatio) { worstRatio = ratio; worst = i; }
            }
            if (worst < 0) return;
            // Already on it (Patrick 2026-12-10): an army out
            // farming exactly this resource is the remedy in
            // motion — don't suggest what is already
            // happening. (The post-Tour-1 state: Army 1
            // farming Biomass while the card cried Biomass.)
            var kinds = new[] { MapPointKind.Biomass, MapPointKind.Alloy, MapPointKind.Helium3 };
            if (IsFarmingResource != null && IsFarmingResource(kinds[worst])) return;
            all.Add(new Suggestion
            {
                RuleId = "stock",
                Score = 30f + (0.15f - worstRatio) / 0.15f * 22f,
                Plate = "RS",
                Title = $"{names[worst]} is running low",
                Detail = $"{stocks[worst]:N0} of {cap:N0} stored. Farm a node from the Map.",
                FactsKey = "rs" + worst + ":" + (int)(worstRatio * 50f),
                OnTap = () => { if (GoToTab != null) GoToTab(NavTab.Map); }
            });
        }

        private static string ShortHeroName(UnitId id)
        {
            switch (id)
            {
                case UnitId.HeroReyes: return "Reyes";
                case UnitId.HeroVega: return "Vega";
                case UnitId.HeroOkafor: return "Okafor";
                case UnitId.HeroWard: return "Ward";
                default: return "Hero";
            }
        }
    }
}
