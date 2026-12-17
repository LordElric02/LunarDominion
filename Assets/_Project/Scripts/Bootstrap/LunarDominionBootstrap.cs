using System.Collections.Generic;
using LunarDominion.Accounts;
using LunarDominion.Audio;
using LunarDominion.Core;
using LunarDominion.Expeditions;
using LunarDominion.Gear;
using LunarDominion.Inbox;
using LunarDominion.Save;
using LunarDominion.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace LunarDominion.Bootstrap
{
    /// <summary>Single entry point for a blank scene. Add this component to an
    /// empty GameObject, press Play, and the whole Phase 2–4 interface is
    /// built at runtime — no prefabs or scene assets required.
    /// Unity UI (uGUI) was chosen over UI Toolkit: it is the proven choice
    /// for in-game mobile HUDs with dynamic, per-frame resource text, and
    /// its Canvas Scaler handles 1920x1080 landscape scaling directly.</summary>
    public class LunarDominionBootstrap : MonoBehaviour
    {
        private GameController _controller;
        private AccountManager _accountManager;
        private TopBarView _topBar;
        private BaseView _baseView;
        private ExteriorView _exteriorView;
        private MapInfoView _mapInfoView;
        private ArmyView _armyView;
        private BossLairView _lairView;
        // True while the boss lair is on screen, so leaving it
        // (its Back to Map button, or any bottom-nav tab) can land
        // the Map camera outside the lair (Patrick 2026-11-24).
        private bool _lairOpen;
        private MusicDirector _music;
        private MapExcursionService _excursions;
        private InboxService _inbox;
        private InboxView _inboxView;
        private ShopView _shopView;
        private DirectivesView _directivesView;
        private MapPointData _selectedPoint;
        private BuildingPanelView _buildingPanel;
        private HeroesView _heroesView;
        private BottomNavView _bottomNav;
        private SuggestionsRailView _suggestionsRail;
        private ResearchView _researchView;
        private LeaderboardsView _leaderboardsView;
        private DevHUDView _devHud;
        private TutorialView _tutorialView;
        private IntroView _introView;
        private SplashView _splashView;

        private void Awake()
        {
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                // StandaloneInputModule uses the legacy Input API, so it
                // also breaks under Input System Package only. Use the
                // Input System UI module when that system is enabled.
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            var canvas = UIHelpers.CreateCanvas("MainCanvas");

            // Saves are only ever suppressed for the account
            // reload hand-off (ReloadSession); a fresh scene is
            // a fresh session and saves normally.
            GameController.SuppressSaves = false;

            // A cloud save staged last session (account sync)
            // becomes the save file BEFORE the controller loads
            // it — see SaveService.StagePendingSave.
            SaveService.ApplyPendingSave();

            var controllerGo = new GameObject("GameController");
            _controller = controllerGo.AddComponent<GameController>();

            // Accounts (2026-11-24): local stub today — no sign-in,
            // no network, no behaviour change. The Firebase
            // implementation compiles in only when the SDK is
            // imported and FIREBASE_SDK is added to the scripting
            // defines (see Scripts/Accounts and
            // files/Lunar-Dominion-Firebase-Design.md).
            _accountManager = AccountManager.CreateDefault();
            _accountManager.Initialize(_controller);
            _accountManager.OnSessionReload += ReloadSession;

            _topBar = new GameObject("TopBarView").AddComponent<TopBarView>();
            _topBar.Build(canvas, _controller);
            _topBar.AccountManager = _accountManager;

            _baseView = new GameObject("BaseView").AddComponent<BaseView>();
            _baseView.Build(_controller);
            _baseView.OnBuildingSelected += OnBuildingSelected;

            // Exterior map view (Phase 1): the big terrain + camera
            // switch. Built after the base view so its terrain sits
            // under the base ground; starts hidden (Base is default).
            _exteriorView = new GameObject("ExteriorView").AddComponent<ExteriorView>();
            _exteriorView.Build();
            _exteriorView.OnMapPointSelected += OnMapPointSelected;
            _exteriorView.OnEmptyMapTapped += OnEmptyMapTapped;
            _exteriorView.OnBackToBaseClicked += () => OnTabSelected(NavTab.Base);
            // Army recall (2026-12-08): lambdas over the field,
            // so a DEV-reset rebuild of the service stays wired.
            _exteriorView.RecallAvailableFor = slot => _excursions != null && _excursions.CanRecallArmy(slot);
            _exteriorView.OnRecallArmy = slot => _excursions?.RecallArmy(slot);
            // Map search (Phase 3, 2026-11-12): the FIND bar lives
            // on the shared canvas; the view shows/hides it with
            // the Map tab.
            _exteriorView.BuildSearchUi(canvas);

            _mapInfoView = new GameObject("MapInfoView").AddComponent<MapInfoView>();
            _mapInfoView.Build(canvas);

            // Army tab (2026-11-12, standing armies): build and
            // edit the standing armies. The excursion service is
            // created further down, so the out-check is a lazy
            // lambda read at refresh time.
            _armyView = new GameObject("ArmyView").AddComponent<ArmyView>();
            _armyView.Build(canvas, _controller);
            _armyView.IsArmyOut = army => _excursions != null && _excursions.IsArmyOut(army);
            _armyView.OnBackToBaseClicked += () => OnTabSelected(NavTab.Base);

            // Boss lair interior (2026-11-10): a full-screen view inside
            // the War Robot's lair, separate from the exterior map.
            // Tapping the lair on the map opens this view (the map march
            // is not used for bosses); the fight happens here, with the
            // player's heroes. Hidden until a lair is tapped.
            _lairView = new GameObject("BossLairView").AddComponent<BossLairView>();
            _lairView.Build(canvas, _controller);
            _lairView.OnFightComplete += OnLairFightComplete;
            _lairView.OnFightStarted += () => _controller.Directives?.NoteLairAttempt();
            _lairView.OnCloseClicked += OnLairCloseClicked;

            // Map excursions (2026-11-09): the rules for sending the
            // army from the map. Built after the controller, exterior
            // view, and info panel exist.
            BuildExcursions();
            _mapInfoView.OnArmySendClicked += OnArmySendClicked;

            // Inbox (2026-11-15, Patrick): statuses are delivered as
            // messages instead of pop-ups. The service reads the
            // state through the controller so a DEV reset can never
            // strand it; the welcome message seeds here (old saves
            // receive it too). The view hangs off the top bar button.
            _inbox = new InboxService(() => _controller.State,
                () => _controller.SaveGame(), () => _controller.NotifyChanged());
            _inbox.OnChanged += () => _inboxView?.Refresh();
            _inboxView = new GameObject("InboxView").AddComponent<InboxView>();
            _inboxView.Build(canvas, _inbox);
            _topBar.UnreadCountProvider = () => _inbox != null ? _inbox.UnreadCount : 0;
            _topBar.OnInboxClicked += () =>
            {
                // A modal opening closes the building side
                // panel (2026-12-14, Patrick: the Nexus
                // panel stayed up over the Inbox).
                _buildingPanel?.Hide();
                _inboxView?.Show();
            };
            _inbox.EnsureWelcome();

            // Shop (2026-11-30): the view builds its purchase
            // service per use from the live controller, so there
            // is no service field here to go stale on a reset.
            _shopView = new GameObject("ShopView").AddComponent<ShopView>();
            _shopView.Build(canvas, _controller);
            _topBar.OnShopClicked += () =>
            {
                _buildingPanel?.Hide();
                _shopView?.Show();
            };

            // Daily Quests (2026-12-12): the panel reads the
            // controller's service, which reads the live
            // state — nothing here can go stale on a reset.
            // The panel opens from the bottom bar's Quests
            // button (wired after the bar is built, below);
            // the bar pulls the badge count itself.
            _directivesView = new GameObject("DirectivesView").AddComponent<DirectivesView>();
            _directivesView.Build(canvas, _controller);

            _buildingPanel = new GameObject("BuildingPanelView").AddComponent<BuildingPanelView>();
            _buildingPanel.Build(canvas, _controller);
            // Tour lock on upgrades (2026-12-13): same
            // tour-running test the Suggestions Rail uses.
            _buildingPanel.UpgradesLockedProvider = () =>
            {
                var st = _controller.State;
                if (st == null) return false;
                return (st.TutorialStep >= 0 && st.TutorialStep != 99)
                    || (st.ResearchTourStep >= 20 && st.ResearchTourStep != 99)
                    || (st.LairTourStep >= 30 && st.LairTourStep != 99);
            };
            _baseView.OnEmptyBaseTapped += OnEmptyBaseTapped;

            _heroesView = new GameObject("HeroesView").AddComponent<HeroesView>();
            _heroesView.Build(canvas, _controller);
            _heroesView.OnBackToBaseClicked += () => OnTabSelected(NavTab.Base);

            _researchView = new GameObject("ResearchView").AddComponent<ResearchView>();
            _researchView.Build(canvas, _controller);
            _researchView.OnBackToBaseClicked += () => OnTabSelected(NavTab.Base);

            _leaderboardsView = new GameObject("LeaderboardsView").AddComponent<LeaderboardsView>();
            _leaderboardsView.Build(canvas, _controller);
            _leaderboardsView.AccountManager = _accountManager;
            _lairView.AccountManager = _accountManager;

            _bottomNav = new GameObject("BottomNavView").AddComponent<BottomNavView>();
            _bottomNav.Build(canvas);
            _bottomNav.OnTabSelected += OnTabSelected;
            _bottomNav.ClaimableCountProvider = () => _controller.Directives != null
                ? _controller.Directives.ClaimableCount : 0;
            _bottomNav.QuestsRemainingProvider = () => _controller.Directives != null
                ? _controller.Directives.RemainingCount : 0;
            _bottomNav.OnQuestsClicked += () =>
            {
                _buildingPanel?.Hide();
                _directivesView?.Show();
            };

            // Suggestions rail (2026-12-09, Patrick): scored
            // action cards on the left edge of the Base and Map
            // screens. The gates are explicit: never while any
            // tour is running (his call), never in the lair, the
            // intro, or over the Inbox. Army-out reads go through
            // the field lambda so a DEV-reset service rebuild
            // stays wired, like the recall hooks above.
            _suggestionsRail = new GameObject("SuggestionsRailView").AddComponent<SuggestionsRailView>();
            _suggestionsRail.Build(canvas, _controller);
            _suggestionsRail.IsArmyOut = army => _excursions != null && _excursions.IsArmyOut(army);
            _suggestionsRail.IsFarmingResource = kind => _excursions != null && _excursions.IsFarmingResource(kind);
            _suggestionsRail.GoToTab = tab => OnTabSelected(tab);
            _suggestionsRail.OpenBuilding = id =>
            {
                OnTabSelected(NavTab.Base);
                var def = _controller.BuildingDefinitions.Find(d => d.Id == id);
                if (def != null) OnBuildingSelected(def);
            };
            // Card destinations (Patrick 2026-12-09): Energy-full
            // lands on the Map with FIND's camp menu open; the
            // Morbius cards go straight into the lair.
            _suggestionsRail.OpenCampFind = () =>
            {
                OnTabSelected(NavTab.Map);
                _exteriorView.OpenCampFind();
            };
            _suggestionsRail.OpenLair = () => OpenLairView();
            _suggestionsRail.QuestsClaimable = () => _controller.Directives != null
                ? _controller.Directives.ClaimableCount : 0;
            _suggestionsRail.QuestsAnyClaimed = () => _controller.Directives != null
                && _controller.Directives.AnyClaimed();
            _suggestionsRail.QuestsDayStamp = () => _controller.Directives != null
                ? _controller.Directives.DayStamp : "";
            _suggestionsRail.OpenQuests = () =>
            {
                _buildingPanel?.Hide();
                _directivesView?.Show();
            };
            _suggestionsRail.SkillUpAvailable = () => _controller.SkillProgress != null
                && _controller.SkillProgress.AnyUpgradeAvailable();
            _suggestionsRail.CanShow = () =>
            {
                var st = _controller.State;
                if (st == null || _lairOpen) return false;
                if (_inboxView != null && _inboxView.IsShowing) return false;
                bool onBaseOrMap = (_baseView != null && _baseView.IsVisible)
                    || (_exteriorView != null && _exteriorView.IsVisible);
                if (!onBaseOrMap) return false;
                if (st.IntroState == 0) return false;
                bool tourRunning = (st.TutorialStep >= 0 && st.TutorialStep != 99)
                    || (st.ResearchTourStep >= 20 && st.ResearchTourStep != 99)
                    || (st.LairTourStep >= 30 && st.LairTourStep != 99);
                return !tourRunning;
            };

            _devHud = new GameObject("DevHUDView").AddComponent<DevHUDView>();
            _devHud.Build(canvas, _controller);

            // Onboarding tour (2026-11-28): Dr. Mbenga's
            // dialogue box, the step machine and the
            // starter-hero chooser. Built late so its box sits
            // above the tab views; it shows itself only when
            // the save's TutorialStep says a tour is running.
            _tutorialView = new GameObject("TutorialView").AddComponent<TutorialView>();
            _tutorialView.Build(canvas, _controller);
            _tutorialView.BaseView = _baseView;
            _tutorialView.IsMapOpen = () => _exteriorView.IsVisible;
            _tutorialView.Nav = _bottomNav;
            _tutorialView.CloseBuildingPanel = () => { if (_buildingPanel != null) _buildingPanel.Hide(); };
            _tutorialView.SetInboxEnabled = enabled => _topBar.SetInboxEnabled(enabled);
            _tutorialView.SetShopEnabled = enabled => _topBar.SetShopEnabled(enabled);
            _tutorialView.SetDirectivesEnabled = enabled => _bottomNav.SetQuestsEnabled(enabled);
            _tutorialView.SetNameEditorLocked = locked => _topBar.SetNameEditorLocked(locked);
            _tutorialView.SetArmyGuidance = active => { if (_armyView != null) _armyView.TourGuidanceActive = active; };
            _tutorialView.SetHeroesGuidance = mode => { if (_heroesView != null) _heroesView.TourGuideMode = mode; };
            _tutorialView.SetHeroesGuideLine = line => { if (_heroesView != null) _heroesView.GuideLineIndex = line; };
            _tutorialView.SetGearDemoPieces = (scrapId, keeperId) => { if (_heroesView != null) { _heroesView.DemoScrapId = scrapId; _heroesView.DemoKeeperId = keeperId; } };
            _tutorialView.RefreshGearPanel = () => { if (_heroesView != null) _heroesView.RefreshGearPanel(); };
            _tutorialView.SetMapGuidance = mode => { if (_exteriorView != null) _exteriorView.TourGuideMode = mode; };
            _tutorialView.SetMusicDucked = ducked => { if (_music != null) _music.SetDucked(ducked); };
            _tutorialView.SetMapReturnCue = active => { if (_exteriorView != null) _exteriorView.TourReturnCueActive = active; };
            _tutorialView.IsArmyOpen = () => _armyView != null && _armyView.IsShown;
            _tutorialView.IsHeroesOpen = () => _heroesView != null && _heroesView.IsShown;
            _tutorialView.IsSkillsOpen = () => _heroesView != null && _heroesView.IsSkillsOpen;
            _tutorialView.IsResearchOpen = () => _researchView != null && _researchView.IsShown;
            _tutorialView.IsBaseOpen = () => _baseView != null && _baseView.IsVisible;
            _tutorialView.IsGearPanelOpen = () => _heroesView != null && _heroesView.IsGearPanelOpen;
            _tutorialView.IsLairEnterOpen = () => _lairView != null && _lairView.IsSelectMode;
            _tutorialView.IsLairFighting = () => _lairView != null && _lairView.IsFighting;
            _tutorialView.IsStrategyPageOpened = () => _lairView != null && _lairView.StrategyPageOpened;
            _tutorialView.SetLairGuidance = mode => { if (_lairView != null) _lairView.TourGuideStrategy = mode == 1; };
            _exteriorView.SendButtonProvider = () => _mapInfoView != null ? _mapInfoView.TourSendAnchor() : null;
            _armyView.Nav = _bottomNav;
            _heroesView.Nav = _bottomNav;

            // Opening cinematic (2026-11-30): Reyes' briefing
            // cards, played once on a first-ever start between
            // the splash and the tour. The view polls the
            // state's IntroState and starts itself; these hooks
            // handle the splash wait, the music (Exterior theme
            // underneath, ducked per line, Base theme back at
            // the handoff) and the seen-marking + save.
            _introView = new GameObject("IntroView").AddComponent<IntroView>();
            _introView.Build(_controller);
            _introView.SplashGone = () => _splashView == null;
            _introView.SetMusicDucked = ducked => { if (_music != null) _music.SetDucked(ducked); };
            _introView.OnStarted = () => { if (_music != null) _music.PlayExterior(); };
            _introView.OnFinished = () =>
            {
                _controller.State.IntroState = 1;
                _controller.SaveGame();
                if (_music != null) _music.PlayBase();
            };
            // The gate reads the STATE, not the view: IntroState
            // is 0 from the moment a fresh save loads, so the
            // tour is held from the very first frame — checking
            // IsPlaying instead raced the intro's first Update
            // and let Mbenga's first line start (and keep
            // playing) under the cinematic.
            _tutorialView.IntroGate = () => _controller.State != null && _controller.State.IntroState == 0;

            // Background music (2026-11-13): one director, three loops.
            // Starts on the Base theme under the splash; tab switches
            // and the lair hooks below crossfade it from there.
            _music = new GameObject("MusicDirector").AddComponent<MusicDirector>();
            _music.PlayBase();
            // Sound effects (C5): created once here; the boss
            // fight reaches it through SfxDirector.Instance.
            new GameObject("SfxDirector").AddComponent<SfxDirector>();

            _controller.OnStateChanged += RefreshAll;
            _controller.OnReset += OnGameReset;
            // March restore (2026-11-26): replay any excursion
            // leg that was in flight when the app last closed,
            // before the first refresh paints the base state.
            _excursions.RestoreMarches();
            RefreshAll();

            // In-game splash: artwork holds ~2s over the finished base,
            // then fades out. Tap anywhere to skip. Built last so it
            // covers everything, on its own canvas above MainCanvas.
            _splashView = new GameObject("SplashView").AddComponent<SplashView>();
            _splashView.Build();
        }

        private void OnBuildingSelected(Core.BuildingDefinition def)
        {
            // Onboarding tour (2026-11-29, Patrick): while the
            // tour runs, building popups open only for the
            // building the current step teaches.
            if (_tutorialView != null && !_tutorialView.AllowBuildingPanel(def.Id)) return;
            _researchView.Hide();
            _baseView.Highlight(def.Id, _controller.State.GetLevel(def.Id) == 0);
            _buildingPanel.Show(def);
        }

        // Tap on empty base ground (not a building) hides any building
        // panel that is showing. Hide() is a no-op when already hidden.
        private void OnEmptyBaseTapped()
        {
            _buildingPanel.Hide();
        }

        // Tap on a map node or camp shows its info panel, with the Send
        // Excursion button when the point can take the army. A BossLair
        // tap opens the lair interior view instead (2026-11-10): the
        // boss fight happens inside the lair, with heroes, not a map
        // march — so the info panel is not shown for the lair.
        private void OnMapPointSelected(MapPointData point)
        {
            _selectedPoint = point;
            if (point != null && point.Kind == MapPointKind.BossLair)
            {
                OpenLairView();
                return;
            }
            ShowMapPoint(point);
        }

        // Open the lair interior view (full-screen, inside the lair).
        // The map hides underneath; closing returns to the Map. Clear
        // the selected point so nothing refreshes the map info panel
        // over the lair view while it is open (the lair shows its own
        // result; the map refreshes on close). The boss never vanishes
        // now (2026-11-10 ladder), so the lair always opens.
        private void OpenLairView()
        {
            _mapInfoView.Hide();
            _selectedPoint = null;
            _exteriorView.SetVisible(false);
            _topBar.SetInboxVisible(false);
            _topBar.SetShopVisible(false);
            _lairOpen = true;
            _lairView.Show();
            _music?.PlayLair();
        }

        // A boss fight finished in the lair view. The boss never
        // vanishes now (2026-11-10 ladder) — the lair view already
        // unlocked the next level on a victory, and the player taps
        // Back to Map to return. The lair shows its own result
        // screen; a copy also lands in the Inbox (2026-11-15) as
        // the fight's record, then the map refreshes.
        private void OnLairFightComplete(BattleResult result)
        {
            if (_inbox != null && result != null)
            {
                var body = new System.Text.StringBuilder();
                body.AppendLine($"{result.EncounterName}  •  Energy spent: {result.EnergySpent}");
                if (result.Victory)
                {
                    var r = result.RewardEarned;
                    body.AppendLine($"Reward: {r.Biomass} Biomass, {r.Alloy} Alloy, {r.Helium3} Helium-3");
                    if (result.Flawless) body.AppendLine("Flawless victory: +25% XP bonus applied.");
                    if (result.EnergyRefund > 0)
                        body.AppendLine($"Energy refunded: +{result.EnergyRefund} to your reserve.");
                }
                else
                {
                    body.AppendLine("No reward (defeat). Energy is not refunded.");
                }
                if (result.HeroCasualtyNames != null && result.HeroCasualtyNames.Count > 0)
                    body.AppendLine("Heroes down: " + string.Join(", ", result.HeroCasualtyNames) + " — heroes recover after the fight.");
                body.AppendLine($"XP pool: {result.XpPool}");
                if (result.XpGains != null)
                {
                    foreach (var gain in result.XpGains)
                    {
                        if (gain.NewLevel > gain.OldLevel)
                            body.AppendLine($"{gain.UnitName}: Lv {gain.OldLevel} → Lv {gain.NewLevel}");
                    }
                }
                if (result.GearDrop != null)
                    body.AppendLine($"New gear: {GearService.DescribeShort(result.GearDrop)}");
                _inbox.Add(result.Victory ? "Boss Lair — VICTORY!" : (result.Timeout ? "Boss Lair — DEFEAT (TIMEOUT)" : "Boss Lair — DEFEAT"), body.ToString());
            }
            RefreshMapNodeStates();
        }

        // Back to Map tapped in the lair view: hide the lair, re-show
        // the exterior map (which restores the map camera).
        private void OnLairCloseClicked()
        {
            _lairView.Hide();
            _mapInfoView.Hide();
            _selectedPoint = null;
            // Land outside the lair, not back at the base
            // (Patrick 2026-11-24).
            _lairOpen = false;
            _exteriorView.SetReturnFocus(ExteriorView.LairMapPosition);
            _exteriorView.SetVisible(true);
            RefreshMapNodeStates();
            _music?.PlayExterior();
        }

        // Show the selected point's info + Send button state. An occupied
        // node shows who is farming it and the time left, with no button;
        // a depleted node shows its regen countdown and no button; a point
        // that cannot be sent (no army, no energy, or a march/occupation
        // already underway) shows the reason instead of the button.
        private void ShowMapPoint(MapPointData point)
        {
            if (point == null) return;
            string info = point.Info;
            bool sendable = false;
            var armyCanSend = new bool[GameState.MaxArmies];
            if (point.Kind != MapPointKind.Camp && point.Kind != MapPointKind.BossLair && _excursions.IsNodeOccupied(point.Index))
            {
                if (_excursions.OccupationInfo(point.Index, out int army, out int troops, out var remaining))
                {
                    info = $"{point.Info}\nBeing farmed by Army {army} — {troops} troop{(troops == 1 ? "" : "s")} — {MapExcursionService.FormatRemaining(remaining)} left.";
                }
                else
                {
                    info = $"{point.Info}\nBeing farmed.";
                }
            }
            else if (point.Kind != MapPointKind.Camp && point.Kind != MapPointKind.BossLair && _excursions.IsNodeDepleted(point.Index, out var remaining))
            {
                info = $"{point.Info}\nDepleted — regenerates in {MapExcursionService.FormatRemaining(remaining)}.";
            }
            else if (_excursions.CanSendToPoint(point, out var targetReason))
            {
                // Standing armies (2026-11-12): one send button
                // per army; each army's own blocker (locked, out,
                // empty, all injured) is listed under the info.
                sendable = true;
                for (int army = 0; army < GameState.MaxArmies; army++)
                {
                    armyCanSend[army] = _excursions.CanSendArmy(point, army, out var armyReason);
                    if (!armyCanSend[army] && armyReason != "Ready to send.")
                    {
                        info = $"{info}\n{armyReason}";
                    }
                }
            }
            else
            {
                info = $"{point.Info}\n{targetReason}";
            }
            // A camp above the player's Nexus is sendable (the fight
            // proceeds and likely fails) — show the too-strong warning
            // under the info instead of the old tier-lock message.
            string warning = _excursions.WarningFor(point);
            if (!string.IsNullOrEmpty(warning))
            {
                info = $"{info}\n{warning}";
            }
            _mapInfoView.Show(point.Title, info);
            if (sendable)
            {
                for (int army = 0; army < GameState.MaxArmies; army++)
                {
                    _mapInfoView.SetArmyButton(army, $"Army {army + 1}", true, armyCanSend[army]);
                }
            }
        }

        // Tap on empty map ground hides the info panel.
        private void OnEmptyMapTapped()
        {
            _selectedPoint = null;
            _mapInfoView.Hide();
        }

        // An army button tapped in the info panel (standing
        // armies, 2026-11-12): send that standing army as built
        // in the Army tab — no squad picking at send time.
        private void OnArmySendClicked(int army)
        {
            if (_selectedPoint == null) return;
            var point = _selectedPoint;
            // The point's info panel goes away as the army heads
            // out (Patrick 2026-11-12) — hidden BEFORE the start
            // call so a failure result can still pop over it.
            _mapInfoView.Hide();
            _selectedPoint = null;
            _excursions.StartExcursion(point, army);
        }

        // An excursion resolved (harvest / battle) or could not
        // start: the status goes to the Inbox (2026-11-15) — no
        // pop-up panels anymore, on any tab. The map's node states
        // still refresh so the field is current when it is next
        // opened.
        private void OnExcursionResult(string title, string body)
        {
            _inbox?.Add(title, body);
            RefreshMapNodeStates();
        }

        // Camp battle result (2026-12-08): same Inbox delivery,
        // plus the fight-graph health series rides along so the
        // reading view can chart how the fight went.
        private void OnExcursionBattle(string title, string body, BattleResult result)
        {
            _inbox?.Add(title, body,
                result != null ? result.PlayerHealthByRound : null,
                result != null ? result.EnemyHealthByRound : null);
            // Field Sweep (2026-12-12): camp victories feed
            // the Daily Directives. This event is camp-only —
            // lair fights report through OnLairFightComplete.
            if (result != null && result.Victory)
                _controller.Directives?.NoteCampWin();
            RefreshMapNodeStates();
        }

        // Marching started, finished, or cancelled: refresh the panel's
        // Send button — but never overwrite a result the player is
        // reading; tapping the point again refreshes it. And never pop
        // the map info panel over the lair view while it is open: a boss
        // fight finishing triggers this, and the lair shows its own
        // result — the map refreshes when the lair closes.
        private void OnExcursionStateChanged()
        {
            if (_lairView != null && _lairView.IsVisible) return;
            if (_mapInfoView.ShowingResult) return;
            // Refresh ONLY a panel that is actually on screen
            // (Patrick 2026-11-12): this used to resurrect the
            // panel after it had been dismissed — on send, and
            // again when the army got home — popping up a camp
            // the player never tapped.
            if (!_mapInfoView.IsShowing) return;
            if (_selectedPoint != null) ShowMapPoint(_selectedPoint);
        }

        // Node visuals, three states (2026-11-09): occupied nodes are
        // amber and visible; depleted nodes vanish until they regenerate;
        // available nodes are normal and visible. Also restores the
        // marker at an occupied node (the army farming there). Called on
        // Map open, on excursion results, and on state changes while the
        // Map is visible (so a node regenerating or an occupation ending
        // is noticed). Also re-applies camp positions/visibility
        // (2026-11-09): the view's SetVisible re-shows every point, so
        // a defeated camp must be re-hidden and a respawned camp
        // re-placed at its saved spot.
        private void RefreshMapNodeStates()
        {
            if (_exteriorView == null || _excursions == null) return;
            _excursions.SyncCamps();
            _excursions.SyncBoss();
            // FIND targeting (Patrick 2026-12-17): camps and nodes an
            // army is already marching to are left out of FIND's
            // matches and menu counts, so a second army lands on the
            // next available one instead of the same point.
            for (int slot = 0; slot < ExteriorView.CampSlotCount; slot++)
                _exteriorView.SetCampTargeted(slot, _excursions.IsPointTargeted(ExteriorView.CampSlotIndexBase + slot));
            for (int i = 0; i < 18; i++)
                _exteriorView.SetNodeTargeted(i, _excursions.IsPointTargeted(i));
            for (int i = 0; i < 9; i++)
            {
                if (_excursions.IsNodeOccupied(i))
                {
                    _exteriorView.SetNodeVisible(i, true);
                    _exteriorView.SetNodeOccupied(i, true);
                }
                else if (_excursions.IsNodeDepleted(i))
                {
                    _exteriorView.SetNodeOccupied(i, false);
                    _exteriorView.SetNodeVisible(i, false);
                }
                else
                {
                    _exteriorView.SetNodeVisible(i, true);
                    _exteriorView.SetNodeOccupied(i, false);
                }
            }
            _excursions.RefreshMarkerVisual();
        }

        private void OnTabSelected(NavTab tab)
        {
            // Excursions are NOT cancelled by tab switches anymore
            // (2026-11-15): marches run in the background and their
            // results land in the Inbox.
            _selectedPoint = null;
            // Leaving the lair via a tab (Patrick 2026-11-24):
            // remember it before the hides below, so the Map tab
            // can land outside the lair instead of at the base.
            bool wasLairOpen = _lairOpen;
            _lairOpen = false;
            _buildingPanel.Hide();
            _mapInfoView.Hide();
            _armyView.Hide();
            _lairView?.Hide();
            _heroesView.Hide();
            _researchView.Hide();
            _leaderboardsView.Hide();
            _inboxView?.Hide();
            _shopView?.Hide();
            _directivesView?.Hide();
            switch (tab)
            {
                case NavTab.Base:
                    _exteriorView.SetVisible(false);
                    _baseView.SetVisible(true);
                    _baseView.SetEnvironmentVisible(true);
                    _baseView.SetMountainsVisible(true);
                    break;
                case NavTab.Heroes:
                    _exteriorView.SetVisible(false);
                    _baseView.SetVisible(false);
                    _baseView.SetMountainsVisible(true);
                    _heroesView.Show();
                    break;
                case NavTab.Army:
                    _exteriorView.SetVisible(false);
                    _baseView.SetVisible(false);
                    _baseView.SetMountainsVisible(true);
                    _armyView.Show();
                    break;
                case NavTab.Research:
                    _exteriorView.SetVisible(false);
                    _baseView.SetVisible(false);
                    _baseView.SetMountainsVisible(true);
                    _researchView.Show();
                    break;
                case NavTab.Leaderboards:
                    _exteriorView.SetVisible(false);
                    _baseView.SetVisible(false);
                    _baseView.SetMountainsVisible(true);
                    _leaderboardsView.Show();
                    break;
                case NavTab.Map:
                    // The detailed buildings are HIDDEN in the Map view
                    // — at 5x distance they are tiny, and the sci-fi
                    // BaseCastle (shown by ExteriorView) represents the
                    // base instead. The horizon mountains are hidden
                    // too (Patrick 2026-11-09: they crowd the big map);
                    // the ground and planet stay.
                    _baseView.SetVisible(false);
                    _baseView.SetEnvironmentVisible(false);
                    _baseView.SetMountainsVisible(false);
                    if (wasLairOpen) _exteriorView.SetReturnFocus(ExteriorView.LairMapPosition);
                    _exteriorView.SetVisible(true);
                    RefreshMapNodeStates();
                    break;
            }
            // INBOX button is Base-only for now (Patrick
            // 2026-11-25); the lair-close path returns to the Map,
            // where it stays hidden until the Base tab is picked.
            _topBar.SetInboxVisible(tab == NavTab.Base);
            _topBar.SetShopVisible(tab == NavTab.Base);
            // Music follows the area: the Map gets the Exterior theme;
            // every management tab keeps the Base theme. (Entering the
            // lair overrides this via OpenLairView.)
            if (tab == NavTab.Map) _music?.PlayExterior();
            else _music?.PlayBase();
        }

        // Session reload (2026-11-26, Patrick): the account
        // layer replaced this device's game — the player chose
        // the account's save in a conflict, or deleted the
        // account for a fresh start. Instead of asking them to
        // close and reopen the app, reload the scene in place:
        // suppress the outgoing session's saves (its autosaves
        // would overwrite the incoming game, or resurrect the
        // deleted one), swap any staged save in, and rebuild.
        // The Firebase sign-in lives outside the scene and
        // stays signed in, so the game comes back up as the
        // account they just picked.
        private void BuildExcursions()
        {
            _excursions = new MapExcursionService(_controller.State, _controller.Economy, _controller.Expeditions,
                _controller.Balance, _controller.UnitDefinitions, _controller.EncounterDefinitions,
                _exteriorView, () => _controller.SaveGame(), () => _controller.NotifyChanged());
            _excursions.OnExcursionResult += OnExcursionResult;
            _excursions.OnBattleResult += OnExcursionBattle;
            _excursions.OnHarvestComplete += () => _controller.Directives?.NoteHarvest();
            _excursions.OnExcursionStateChanged += OnExcursionStateChanged;
        }

        // DEV reset (2026-11-29): ResetGame replaces the state
        // and every service, but the excursion service was
        // built once from the old instances — without this
        // rebuild, marches and camp fights keep running on the
        // pre-reset game (Patrick's GuideUser3 run: the guided
        // camp's XP and gear drop were paid into the previous
        // account's state, so the tour's weapon never existed
        // in the new one). The account-switch path never hits
        // this — it reloads the whole scene.
        private void OnGameReset()
        {
            BuildExcursions();
            _excursions.RestoreMarches();
        }

        private void ReloadSession()
        {
            GameController.SuppressSaves = true;
            SaveService.ApplyPendingSave();
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        // Focus regain (Patrick, 2026-12-05): on device,
        // losing focus pauses the frame loop, which froze
        // the frame-stepped march markers while the wall
        // clock kept running. Resync the marches to the
        // clock when the app comes back. Device builds
        // only: Patrick settled in 2026-11 that Editor
        // marches may freeze while the Editor is
        // unfocused - only the phone behaviour matters.
        private void OnApplicationPause(bool paused)
        {
            if (paused) return;
#if !UNITY_EDITOR
            if (_excursions != null) _excursions.ResyncMarchesOnResume();
#endif
        }

        private void RefreshAll()
        {
            _baseView?.ApplyGhostStates();
            _topBar?.Refresh();
            _buildingPanel?.Refresh();
            _heroesView?.Refresh();
            _armyView?.Refresh();
            _researchView?.Refresh();
            // An occupation may have ended (its timer is real-time, and
            // it can end while the app was closed — the harvest is
            // granted on the next refresh). A node may also have
            // regenerated while the Map is open. A defeated camp may
            // also have respawned (its timer is real-time too).
            _excursions?.CheckOccupationDue();
            _excursions?.CheckCampRespawns();
            _excursions?.CheckBossRespawn();
            if (_exteriorView != null && _exteriorView.IsVisible) RefreshMapNodeStates();
        }
    }
}
