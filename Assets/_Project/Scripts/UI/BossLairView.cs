using System;
using System.Collections;
using System.Collections.Generic;
using LunarDominion.Accounts;
using LunarDominion.Boss;
using LunarDominion.Core;
using LunarDominion.Expeditions;
using LunarDominion.Gear;
using LunarDominion.Progression;
using LunarDominion.Units;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LunarDominion.UI
{
    /// <summary>Boss lair interior (2026-11-10): a full-screen view inside
    /// the War Robot's lair, separate from the exterior map. The War
    /// Robot stands large on screen (a big portion of the frame) and the
    /// player's heroes face it from the near side. The player picks 1-3
    /// recruited heroes, taps Fight, and the boss fight runs here (via
    /// ExpeditionService.TryStartHeroes) with a short fight animation,
    /// then the result shows. Tapping the lair on the map opens this
    /// view (the map march is not used for bosses); closing returns to
    /// the Map. The boss's vanish/respawn is owned by
    /// MapExcursionService — this view raises OnFightComplete so the
    /// Bootstrap can mark the boss defeated on victory.</summary>
    public class BossLairView : MonoBehaviour
    {
        // Raised after a fight resolves and the animation finishes,
        // with the battle result. The Bootstrap marks the boss defeated
        // on victory (and saves), then returns to the Map.
        public event Action<BattleResult> OnFightComplete;
        // Raised when a LIVE turn-based fight begins
        // (2026-12-12): the Daily Directives' Lair Probe
        // counts attempts. The replay path does NOT raise
        // it — a replay is a re-watch, not an attempt.
        public event Action OnFightStarted;
        // Raised when the player taps Back to Map.
        public event Action OnCloseClicked;

        public bool IsVisible => _visible;
        // Tour 3 probes (2026-12-06): the enter screen is
        // up (select mode) / a turn fight is running.
        public bool IsSelectMode => _visible && _selectMode;
        public bool IsFighting => _fighting;

        // Injected by the Bootstrap (same pattern as
        // LeaderboardsView): the fight-end leaderboard push.
        public AccountManager AccountManager { get; set; }

        private GameController _controller;
        private GameObject _sceneRoot;
        private GameObject _robotGo;
        private Vector3 _robotOrigPos;
        private Quaternion _robotOrigRot;
        private readonly List<GameObject> _heroFigures = new List<GameObject>();
        private readonly List<Vector3> _heroOrigPos = new List<Vector3>();
        private bool _visible;
        private bool _fighting;
        private bool _selectMode;

        // Boss ladder (2026-11-10): 15 levels of War Robot. The player
        // fights the selected level (1 to the highest unlocked =
        // BossLevelDefeated + 1, capped at 15). Defeating a level
        // unlocks the next; the boss never vanishes.
        private int _selectedBossLevel = 1;
        // DEV test kit (Patrick 2026-11-30): the ladder
        // stage a calibrated gear template is active for,
        // 0 = off. Static so the TopBar can show the code
        // next to the username; session-only, never saved.
        // Release-gated (Patrick 2026-12-01): the kit exists
        // only in the Editor and development builds.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static int DevKitStage;
#endif
        private Button _prevLevelButton;
        private Button _nextLevelButton;

        // UI.
        private GameObject _root;
        private GameObject _headerGo;
        private GameObject _bottomGo;
        private RectTransform _bottomRt;
        private Text _titleText;
        private Text _bossInfoText;
        private Text _energyText;
        private Text _resultText;
        private Button _fightButton;
        private Button _closeButton;
        private Button _strategyButton;
        private GameObject _strategyPage;
        private Text _strategyChevron;
        /// <summary>Latched the first time the player opens
        /// the Boss Strategy page (Tour 3's last beat polls
        /// it, Bootstrap-wired).</summary>
        public bool StrategyPageOpened { get; private set; }
        /// <summary>Tour 3's cue on the BOSS STRATEGY button
        /// (set by TutorialView through Bootstrap).</summary>
        public bool TourGuideStrategy { get; set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Button _devKitButton;
#endif
        private GameObject _heroRowsContent;
        private readonly List<HeroRow> _heroRows = new List<HeroRow>();
        private readonly List<int> _selectedHeroIndices = new List<int>();
        private ScrollRect _heroScroll;
        private GameObject _backdropGo;
        private GameObject _resultGearRow;
        private RawImage _resultGearIcon;
        private Text _resultGearText;
        private GameObject _teamSlotsGo;
        private readonly List<TeamSlot> _teamSlots = new List<TeamSlot>();
        private bool _dragJustEnded;

        // A.R.E.S.-09 real-time fight (2026-11-10): the lava tube
        // arena scene + the real-time controller. The old cave
        // close-up set (ground/rocks/War Robot) now lives under
        // _caveRoot so the two scenes can toggle. Realtime is used
        // per UseRealtime(); everything below stays null/inactive
        // when the arena models are not installed.
        private GameObject _caveRoot;
        private GameObject _arenaRoot;
        private bool _arenaAvailable;
        private GameObject _aresRoot;
        private GameObject _aresVisual;
        private Vector3 _aresVisualOrigPos;
        private Quaternion _aresVisualOrigRot;
        private AresBossController _aresController;
        private TelegraphRing _slamRing;
        private TelegraphRing _ventRing;
        private GameObject _droneTemplate;
        private GameObject _walkerDroneTemplate;
        private LavaTubeAmbience _ambience;
        private Material _coreMaterial;
        private Color _coreBaseEmission = Color.black;

        // Mech boss visual (2026-11-17): when Patrick's assembled
        // Mech Constructor Heavy Robot prefab is installed at
        // Resources/Models/MechHeavyBoss (a paid pack — local-only,
        // never in the repo), it takes over the arena boss visual
        // and A.R.E.S.-09 is not built. Without it, nothing changes.
        private GameObject _mechBossGo;
        private Animator _mechAnimator;
        private string _mechIdleState;
        private string _mechDeathState;
        // Ladder banding (Patrick 2026-12-02): the band the
        // current arena mech was built for — 0 = stages 1-5,
        // 1 = 6-10, 2 = 11-15; -1 while no mech is built.
        private int _mechBandBuilt = -1;
        private const float MechBossTargetHeight = 17.8f;
        // Facing dial: the AresVisual wrapper already yaws -90 to
        // face the FBX's +X forward onto the heroes. A +Z-forward
        // model needs +90 here to end up facing the same way. If
        // the mech ever stands sideways or backwards in the lair,
        // this one constant is the fix (0 / 90 / 180 / 270).
        private const float MechBossYawDegrees = 90f;

        // Mini-walker drone visual (2026-11-17): template-space
        // height for the MechMiniWalker escort; the turn fight
        // scales the template by DroneFigureScale (2), so the
        // escorts stand 7.2 world units — about 40% of the
        // boss's 17.8 (Patrick's pick; at 4.8 they read as set
        // dressing next to him).
        private const float WalkerDroneTargetHeight = 3.6f;

        // Crimson escort livery (Patrick's pick, 2026-11-17):
        // multipliers over the pack materials' own colours — a
        // red-oxide body shift and a hard red glow, so the
        // escorts stop blending into the boss's gunmetal/orange.
        private static readonly Color WalkerTintBase = new Color(1.25f, 0.72f, 0.66f, 1f);
        private static readonly Color WalkerTintEmission = new Color(1.6f, 0.22f, 0.16f, 1f);

        // Lair enter-screen display mech (2026-11-17): when the
        // MechHeavyBoss prefab is installed it replaces the War
        // Robot as the menu display model. Sized to roughly the
        // old robot's framing; the yaw faces it at the heroes
        // (-X), the same treatment the War Robot display got.
        private const float DisplayMechTargetHeight = 7.4f;
        private const float DisplayMechYawDegrees = 180f;
        private Animator _displayMechAnimator;
        private bool _displayIdlePlayed;

        // Cinematic C2: red edge vignette pulsed when a hero
        // takes a heavy hit (the fight raises OnHeroHeavyHit;
        // alpha decays per-frame in Update).
        private readonly List<Image> _vignetteStrips = new List<Image>();
        private float _vignetteAlpha;

        // Cinematic C3 (fight UI dressing, presentation only): the
        // boss bar's phase marker + slam icon, the hero portrait
        // medallions, and the action-bar card state.
        private Image _bossPhaseMarker;
        private Text _slamIcon;
        private readonly Image[] _portraitFrames = new Image[4];
        private readonly RawImage[] _portraitImages = new RawImage[4];
        private readonly Image[] _portraitHpFills = new Image[4];
        private readonly GameObject[] _portraitSlashes = new GameObject[4];
        private readonly Text[] _portraitLevels = new Text[4];
        private readonly UnitId[] _portraitIds = new UnitId[4];
        private int _actingPortrait = -1;
        private readonly Image[] _cardFrames = new Image[4];
        private readonly Image[] _cardCovers = new Image[4];
        private readonly Image[] _fanIcons = new Image[4];
        private readonly Dictionary<string, Sprite> _actionIconCache =
            new Dictionary<string, Sprite>();
        private Sprite _whiteSprite;
        private int _pressAction = -1;
        private float _pressStartedAt;
        private bool _pressTooltipShown;
        private int _suppressAction = -1;
        private const float LongPressSeconds = 0.45f;
        // Anchor points of the radial fan buttons along a
        // quarter arc in the bottom-right corner, Attack at the
        // bottom (Patrick, 2026-11-19).
        private static readonly Vector2[] FanPoints =
        {
            new Vector2(0.797f, 0.078f), new Vector2(0.819f, 0.218f),
            new Vector2(0.880f, 0.326f), new Vector2(0.955f, 0.365f),
        };
        // A bit bigger (Patrick 2026-12-01): buttons were
        // 0.072 x 0.128 of the panel, now 0.084 x 0.150; the
        // end points nudged so the larger buttons stay on the
        // panel at the bottom and right edges.
        private const float FanHalfW = 0.042f;
        private const float FanHalfH = 0.075f;
        private readonly Image[] _skillIcons = new Image[3];
        private readonly Image[] _skillSweeps = new Image[3];
        private readonly Text[] _skillBadges = new Text[3];
        private readonly Color[] _skillIconBase = new Color[3];
        private readonly bool[] _skillHot = new bool[3];
        private float _vignetteApplied = -1f;
        private int _bossPhase = 1;
        private readonly List<Vector4> _coverSpheres = new List<Vector4>();
        private readonly List<AresHeroCombatant> _combatants = new List<AresHeroCombatant>();
        private EncounterDefinition _realtimeEncounter;
        private List<SquadCombatant> _realtimeSquad;
        private float _fightStartTime;
        private bool _realtimeActive;

        // Real-time fight HUD.
        private GameObject _hudRoot;
        private Image _bossHpFill;
        private Text _bossHpText;
        private Text _warningText;
        private float _warningUntil;
        private GameObject _chipsContent;
        private readonly List<HeroChip> _chips = new List<HeroChip>();
        private readonly List<Button> _droneButtons = new List<Button>();
        private Coroutine _hudRoutine;

        // Turn-based boss fight (2026-11-10): the arena fight's
        // interactive mode — the player orders each hero per
        // round by tapping the acting hero, while the fight runs
        // the rounds. The real-time controller above stays in the
        // project but is no longer started (dormant).
        private TurnBasedBossFight _turnFight;
        private GameObject _turnHud;
        private Text _turnIntentText;
        // Boss intent icon row (Patrick 2026-12-01): five
        // ability icons + an info button, replacing the old
        // intent text line. _turnIntentText survives as the
        // smaller boss-status line under the row.
        private RectTransform _intentRowRt;
        private IntentSlot[] _intentSlots;
        private GameObject _intentLegend;
        private static Sprite _intentDisc;

        private sealed class IntentSlot
        {
            public GameObject Root;
            public Image Plate;
            public Image Icon;
            public Text Letter;
            public bool HasSprite;
            public GameObject Badge;
            public Text BadgeText;
        }

        private enum IntentSlotState { Next, Armed, Pending, Cooling, Spent }
        private Text _turnOrderText;
        private GameObject _timeoutBadge;
        private Text _timeoutBadgeText;
        private Image _timeoutBadgeImg;
        private CanvasGroup _timeoutBadgeGroup;
        private Text _turnLogText;
        private Text _turnHintText;
        private GameObject _actionBar;
        private bool _actionBarOpen;
        private int _barForHero = -1;
        private Button _surrenderButton;
        private Text _surrenderLabel;
        private float _surrenderArmUntil;
        private readonly List<Button> _turnActionButtons = new List<Button>();
        private readonly List<Text> _turnActionLabels = new List<Text>();
        private GameObject _actionTooltip;
        private Text _actionTooltipText;
        private bool _turnActive;
        // Drag-rotate (Patrick 2026-11-13): a press tracked
        // across frames by Update; past a small movement
        // threshold it swings the fight camera (the director's
        // user yaw) instead of acting as a tap.
        private bool _dragViewActive;
        private bool _dragViewMoved;
        private bool _dragViewSkipArmed;
        private Vector2 _dragViewStart;
        private float _dragViewLastX;
        private const float DragYawPerPixel = 0.05f;
        private EncounterDefinition _turnEncounter;
        private List<SquadCombatant> _turnSquad;
        // Fight result screen + replay (2026-12-09, Patrick):
        // the last fight's recording and per-hero lines,
        // captured before the fight object is destroyed, plus
        // the result screen's built elements.
        private List<int> _activeHeroIndices;
        private FightRecording _lastRecording;
        private BattleResult _lastResult;
        private EncounterDefinition _lastEncounter;
        private List<int> _lastHeroIndices;
        private List<ResultHeroLine> _lastHeroLines;
        private int _lastBossMaxHp;
        private int _lastDronesDestroyed;
        private bool _replayMode;
        private GameObject _resultScreen;
        private Text _resultHeadline;
        private Text _resultSubline;
        private Text _resultTotals;
        private Text _resultRewards;
        private readonly List<GameObject> _resultCards = new List<GameObject>();
        private readonly List<RawImage> _resultPortraits = new List<RawImage>();
        private readonly List<Text> _resultNames = new List<Text>();
        private readonly List<Text> _resultLevels = new List<Text>();
        private readonly List<Text> _resultDamage = new List<Text>();
        private readonly List<RectTransform> _resultDamageBars = new List<RectTransform>();
        private readonly List<Text> _resultDroneLine = new List<Text>();
        private readonly List<Text> _resultHealing = new List<Text>();
        private readonly List<RectTransform> _resultHealBars = new List<RectTransform>();
        private readonly List<GameObject> _resultHealBlocks = new List<GameObject>();
        private readonly List<Text> _resultStatus = new List<Text>();

        private sealed class ResultHeroLine
        {
            public UnitId Id;
            public string Name;
            public int Level;
            public int BossDamage;
            public int DroneDamage;
            public int HealingDone;
            public bool Alive;
            public int DownRound;
        }
        // Turn-fight hero size (Patrick 2026-12-04): the
        // fight owns the constant; the view applies it to
        // the figures and their floating bars.
        private const float TurnHeroScale = TurnBasedBossFight.HeroFigureScale;
        private readonly List<GameObject> _turnFigures = new List<GameObject>();
        private readonly List<TurnHeroBar> _turnBars = new List<TurnHeroBar>();
        private Coroutine _turnHudRoutine;

        private class HeroChip
        {
            public AresHeroCombatant Combatant;
            public Image HpFill;
            public Image DashFill;
            public Text NameText;
        }

        // A turn hero's floating health bar (scene objects).
        private class TurnHeroBar
        {
            public GameObject Root;
            public GameObject Figure;
            public Transform Fill;
            public Material FillMaterial;
            public GameObject Shield;
            public TextMesh StatusDebuff;
            public TextMesh StatusBuff;
        }

        private class HeroRow
        {
            public GameObject Root;
            public int HeroIndex;
            public Text NameText;
            public Text StatsText;
            public Button ToggleButton;
            public Image RowImage;
            public RawImage Portrait;
            public Color PortraitBase;
        }

        private class TeamSlot
        {
            public GameObject Root;
            public Image BgImage;
            public RawImage Portrait;
            public Text NameText;
            public Text SubText;
            public Button Button;
            public Image[] FrameStrips;
        }

        // Hero figure colours (match the picker rows): Reyes cyan-blue,
        // Vega orange, Okafor green.
        private static readonly Color[] HeroColors =
        {
            new Color(0.25f, 0.65f, 1.0f),
            new Color(1.0f, 0.55f, 0.15f),
            new Color(0.25f, 0.85f, 0.45f),
            new Color(0.45f, 0.92f, 0.85f),
        };

        private static Color HeroColorFor(UnitId id)
        {
            if (id == UnitId.HeroReyes) return HeroColors[0];
            if (id == UnitId.HeroVega) return HeroColors[1];
            if (id == UnitId.HeroWard) return HeroColors[3];
            return HeroColors[2];
        }

        /// <summary>How many heroes may be picked for the
        /// selected boss level (Patrick 2026-11-15): 3 on levels
        /// 1-9, 4 on levels 10-15 — the top of the ladder was
        /// outgrowing a 3-hero team's math.</summary>
        private int TeamCap => _selectedBossLevel >= 10 ? 4 : 3;

        /// <summary>Formation spots by team size: three heroes
        /// stand -5 / 0 / +5; a fourth widens the line to
        /// -9 / -3 / +3 / +9 (spread widened 2026-12-04 at
        /// Patrick's direction — the x2 figures crowded at
        /// 4-unit spacing; the widest spot still sits inside
        /// the platform ring: (9, -14) is r 12.7 from the
        /// ring centre (0, -5) r 13, and on the flat ellipse).</summary>
        private static float[] TeamSpots(int count)
        {
            return count >= 4
                ? new float[] { -9f, -3f, 3f, 9f }
                : new float[] { -5f, 0f, 5f };
        }

        public void Build(Canvas canvas, GameController controller)
        {
            _controller = controller;
            BuildScene();
            BuildUI(canvas);
            _sceneRoot.SetActive(false);
            _root.SetActive(false);
        }

        // Dark cave interior: a dark ground plane, a few rock shapes
        // around the edges, the War Robot large centre-right, and hero
        // figures on the near-left facing it. The camera frames this
        // (see Show): the robot takes up a big portion of the screen.
        private void BuildScene()
        {
            _sceneRoot = new GameObject("BossLairScene");
            // The lair lives FAR from the base (x 500): the base's ground
            // (regolith + paved interior) and mountains are never hidden
            // by BaseView.SetVisible (it only hides buildings), so a lair
            // built at the origin would show the bright paved base floor
            // through/under it. At x 500 the camera sees only the lair —
            // dark cave floor, rocks, robot, heroes — against dark sky.
            _sceneRoot.transform.position = new Vector3(500f, 0f, 0f);
            // The original cave close-up set lives under _caveRoot so
            // it can toggle against the lava tube arena (_arenaRoot).
            _caveRoot = new GameObject("LairCave");
            _caveRoot.transform.SetParent(_sceneRoot.transform, false);
            // Dark ground (60x40, big enough that its edges sit far from
            // the camera and read as cave floor, not a visible rim).
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "LairGround";
            ground.transform.SetParent(_caveRoot.transform, false);
            ground.transform.localPosition = new Vector3(0f, 0f, 0f);
            ground.transform.localScale = new Vector3(6f, 1f, 4f);
            SetColor(ground.GetComponent<Renderer>(), new Color(0.10f, 0.10f, 0.13f));
            Destroy(ground.GetComponent<Collider>());

            // Rock shapes around the edges (dark, so they read as cave
            // walls in the dim light). A few large spheres, squashed.
            AddRock(new Vector3(-9f, 0.5f, -6f), new Vector3(4f, 2.5f, 3f));
            AddRock(new Vector3(-9f, 0.5f, 6f), new Vector3(4f, 2.5f, 3f));
            AddRock(new Vector3(9f, 0.5f, -6f), new Vector3(4f, 2.5f, 3f));
            AddRock(new Vector3(9f, 0.5f, 6f), new Vector3(4f, 2.5f, 3f));
            AddRock(new Vector3(0f, 0.5f, -8f), new Vector3(6f, 2.5f, 3f));

            // The display boss, large, centre-right, facing the
            // heroes (-X). With the MechHeavyBoss prefab installed
            // the display is the mech (Patrick, 2026-11-17 — the
            // enter screen still showed the old War Robot); the
            // War Robot FBX at 2.5x is the fallback, and a big
            // dark primitive the last resort, so the view always
            // works.
            _robotGo = BuildMechDisplay();
            if (_robotGo == null)
            {
                GameObject prefab = null;
                try
                {
                    prefab = Resources.Load<GameObject>("Models/WarRobot");
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("[BossLairView] War Robot failed to load (Models/WarRobot): " + e.Message);
                }
                if (prefab != null)
                {
                    _robotGo = Instantiate(prefab);
                    _robotGo.name = "WarRobot";
                    _robotGo.transform.SetParent(_caveRoot.transform, false);
                    _robotGo.transform.localPosition = new Vector3(4f, 0f, 0f);
                    _robotGo.transform.localScale = Vector3.one * 2.5f;
                    // Face the heroes (-X): the FBX faces +X by default.
                    _robotGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }
                else
                {
                    Debug.LogWarning("[BossLairView] WarRobot.fbx is missing — the boss will be a dark placeholder. Copy WarRobot.fbx + its PNGs into Assets/_Project/Resources/Models/.");
                    _robotGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    _robotGo.name = "WarRobotPlaceholder";
                    _robotGo.transform.SetParent(_caveRoot.transform, false);
                    _robotGo.transform.localPosition = new Vector3(4f, 2.5f, 0f);
                    _robotGo.transform.localScale = new Vector3(2f, 5f, 2f);
                    SetColor(_robotGo.GetComponent<Renderer>(), new Color(0.25f, 0.25f, 0.30f));
                    Destroy(_robotGo.GetComponent<Collider>());
                }
            }
            _robotOrigPos = _robotGo.transform.localPosition;
            _robotOrigRot = _robotGo.transform.localRotation;
            foreach (var collider in _robotGo.GetComponentsInChildren<Collider>())
                Destroy(collider);

            BuildArenaScene();
        }

        // A.R.E.S.-09 real-time routing (2026-11-10): when true,
        // every ladder level is fought in real time against
        // A.R.E.S.-09 in the lava tube arena. Set false to make
        // A.R.E.S. the Level 15 capstone only (levels 1-14 stay
        // turn-based War Robot fights). Falls back to turn-based
        // whenever the arena models are not installed.
        private const bool AresOnWholeLadder = true;

        // The ladder boss stops scaling with Nexus distance at
        // +25% (2026-11-15). EnemyScale's |Nexus - gate| growth is
        // right for map content, but on the ladder it made the
        // capstone 80% harder at Nexus 30 — punishing the exact
        // progression (the Nexus/barracks grind) the endgame
        // requires. The ladder curve in EncounterCatalog is tuned
        // against this capped scale.
        private const float BossScaleCap = 1.25f;

        private static float BossScale(int nexusLevel, int requiredNexusLevel)
        {
            return Mathf.Min(CombatService.EnemyScale(nexusLevel, requiredNexusLevel), BossScaleCap);
        }

        /// <summary>Ladder escalation stat multiplier by stage
        /// (2026-11-28, calibration pass 1 — escalation design
        /// §6). Hand-tuned per stage rather than a compounding
        /// curve: a compounding rate strong enough to wall an
        /// ungeared maxed team at stage 6 made stage 15
        /// unbeatable even fully geared. Stages 1-4: 1.0 (the
        /// original fight, untouched).</summary>
        private static float EscalationMultiplier(int level)
        {
            switch (level)
            {
                case 5: return 1.60f;
                case 6: return 2.30f;
                case 7: return 2.24f;
                case 8: return 2.18f;
                case 9: return 2.11f;
                case 10: return 2.05f;
                case 11: return 1.98f;
                case 12: return 1.91f;
                case 13: return 1.84f;
                case 14: return 1.77f;
                case 15: return 1.70f;
                default: return 1f;
            }
        }

        private bool UseRealtime()
        {
            if (!_arenaAvailable) return false;
            return AresOnWholeLadder || _selectedBossLevel >= EncounterCatalog.MaxBossLevel;
        }

        // Turn-based mode (2026-11-10): the arena fight is now
        // the interactive turn-based fight wherever the arena is
        // presented. Same availability condition as the real-time
        // mode had — the real-time classes stay dormant.
        private bool UseTurnBased()
        {
            return UseRealtime();
        }

        // The chamber arena + A.R.E.S.-09, built once alongside
        // the cave set and toggled by PresentSceneForMode. Arena
        // layout: boss start at local (0, 0, 10), heroes enter
        // from local z -14. The chamber itself is code-built by
        // BuildLairChamber (2026-12-04: the LavaTube model's
        // circular enclosure retired at Patrick's direction —
        // the lair is an Architects-built chamber now, flat
        // facade walls with a blue motif, like his reference).
        private void BuildArenaScene()
        {
            _arenaRoot = new GameObject("LairArena");
            _arenaRoot.transform.SetParent(_sceneRoot.transform, false);
            _arenaRoot.SetActive(false);

            GameObject aresPrefab = null;
            try { aresPrefab = Resources.Load<GameObject>("Models/Ares09"); }
            catch (System.Exception e) { Debug.LogWarning("[BossLairView] Ares09 failed to load (Models/Ares09): " + e.Message); }
            if (aresPrefab == null)
            {
                Debug.LogWarning("[BossLairView] Ares09.fbx missing — real-time boss fights unavailable; the lair stays turn-based. Copy the FBX + its PNGs into Assets/_Project/Resources/Models/.");
                return;
            }

            var chamber = BuildLairChamber();

            // Cover boulders -> world-space spheres for the
            // realtime sweep beam's cover test. They were mined
            // from the LavaTube model's children; the chamber
            // has none, so the list stays empty (the realtime
            // path is uncalled in any case).
            _coverSpheres.Clear();

            // Fight root at the boss start; the controller rotates
            // this root to track heroes. Initial facing -Z (toward
            // the heroes' gate).
            _aresRoot = new GameObject("AresFightRoot");
            _aresRoot.transform.SetParent(_arenaRoot.transform, false);
            _aresRoot.transform.localPosition = new Vector3(0f, 0f, 10f);
            _aresRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            _aresController = _aresRoot.AddComponent<AresBossController>();

            _aresVisual = new GameObject("AresVisual");
            _aresVisual.transform.SetParent(_aresRoot.transform, false);
            // The yaw lives on the WRAPPER, never on the imported
            // instance: the FBX root (the Ares09 empty) carries
            // Blender's axis-conversion rotation, and overwriting
            // the instance's localRotation discards it — the model
            // then lies flat, its height along the ground (the
            // terrain regression lesson: never force rotation on an
            // imported FBX; preserve it). The FBX faces +X as
            // imported; the wrapper's -90 yaw maps that to the
            // fight root's forward. Scale 6x (~17.8 units tall —
            // doubled 2026-11-11 at Patrick's request so the boss
            // towers over the ~3.2-unit heroes; the arena ceiling
            // was raised in LavaTube v3 to fit).
            _aresVisual.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            // The mech visual, when installed, replaces A.R.E.S. as
            // the arena boss model; A.R.E.S. is then not built at
            // all, so the fight's rig search finds no A.R.E.S.
            // empties and its pose system stands down on its own.
            GameObject aresModel = null;
            if (!BuildMechBossVisual())
            {
                aresModel = Instantiate(aresPrefab);
                aresModel.name = "Ares09";
                aresModel.transform.SetParent(_aresVisual.transform, false);
                aresModel.transform.localScale = Vector3.one * 6f;
                foreach (var collider in aresModel.GetComponentsInChildren<Collider>())
                    Destroy(collider);
            }
            _aresVisualOrigPos = _aresVisual.transform.localPosition;
            _aresVisualOrigRot = _aresVisual.transform.localRotation;

            // The chest core's material (instanced) so Phase 2 can
            // pulse it without touching the shared FBX asset. Both
            // A.R.E.S.-only captures below are skipped when the mech
            // visual was built instead (aresModel stays null; the
            // core pulse is null-guarded at every use site).
            if (aresModel != null)
            {
            foreach (var t in aresModel.GetComponentsInChildren<Transform>())
            {
                if (t.name != "CoreChest") continue;
                var coreRenderer = t.GetComponent<Renderer>();
                if (coreRenderer == null) continue;
                _coreMaterial = coreRenderer.material;
                if (_coreMaterial != null && _coreMaterial.HasProperty("_EmissionColor"))
                    _coreBaseEmission = _coreMaterial.GetColor("_EmissionColor");
            }

            // The visor fix (2026-11-13): the imported FBX renders
            // a full blue visor bar in Blender and the fight poses
            // never pitch the head, yet in game the visor reads as
            // a dark plate with two dots — the imported glow is
            // lost on Unity's side of the import. So the visor
            // renderer gets a runtime URP-Unlit material instead:
            // guaranteed bright, the same route as the contact
            // flashes (URP/Unlit is in Always Included Shaders, so
            // it survives phone builds too).
            // The brow stripe (2026-11-14) gets the same treatment:
            // it kept the speckled lit glow texture, and in the dim
            // lair only its two hottest speckles punch through —
            // reading as two dots above the visor. Unlit makes it
            // the clean thin line it is in the model.
            foreach (var t in aresModel.GetComponentsInChildren<Transform>())
            {
                if (t.name != "Visor" && t.name != "AresV4_BrowStripe") continue;
                var visorRenderer = t.GetComponent<Renderer>();
                if (visorRenderer == null) continue;
                var visorShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (visorShader == null) continue;
                var visorMaterial = new Material(visorShader);
                visorMaterial.SetColor("_BaseColor", new Color(0.45f, 0.95f, 1.0f));
                visorRenderer.sharedMaterial = visorMaterial;
            }
            }

            // Boss key light (2026-11-14): the lair's own lights
            // leave the boss's front in flat ambient — the ceiling
            // shafts fall from above/behind and the beacons are
            // amber points — so the panel definition V3-V4 added
            // crushed out at the fight's home view (Patrick, with
            // the V4 model verified installed: "he looks the
            // same"). A warm spotlight from the camera side, aimed
            // at the chest, gives the plating a key light to model
            // against. No shadows: the hero shaft owns the lair's
            // one shadow-casting light (mobile budget).
            var keyGo = new GameObject("BossKeyLight");
            var keyLight = keyGo.AddComponent<Light>();
            keyLight.type = LightType.Spot;
            keyLight.color = new Color(1.0f, 0.93f, 0.82f);
            keyLight.intensity = 5.5f;
            keyLight.range = 55f;
            keyLight.spotAngle = 46f;
            keyLight.innerSpotAngle = 28f;
            Vector3 bossBase = _aresVisual.transform.position;
            Vector3 keyTarget = bossBase + new Vector3(0f, 9f, 0f);
            keyGo.transform.position =
                bossBase + new Vector3(7f, 15f, -14f);
            keyGo.transform.rotation = Quaternion.LookRotation(
                (keyTarget - keyGo.transform.position).normalized,
                Vector3.up);
            keyGo.transform.SetParent(_arenaRoot.transform, true);

            // Telegraph rings at the boss's feet.
            _slamRing = MakeRing(new Color(1f, 0.30f, 0.10f));
            _ventRing = MakeRing(new Color(1f, 0.55f, 0.10f));

            _droneTemplate = BuildDroneTemplate();
            _droneTemplate.transform.SetParent(_arenaRoot.transform, false);
            _droneTemplate.SetActive(false);

            _walkerDroneTemplate = BuildWalkerDroneTemplate();
            if (_walkerDroneTemplate != null)
            {
                _walkerDroneTemplate.transform.SetParent(_arenaRoot.transform, false);
                _walkerDroneTemplate.SetActive(false);
            }

            var ambienceGo = new GameObject("LavaTubeAmbience");
            ambienceGo.transform.SetParent(_arenaRoot.transform, false);
            _ambience = ambienceGo.AddComponent<LavaTubeAmbience>();
            _ambience.Build(chamber.transform);

            BuildLairTerrain();
            BuildFloorChannels(_arenaRoot.transform);

            // Controller events -> HUD / ambience (subscribed once).
            _aresController.OnHealthChanged += (current, max) =>
            {
                SetBossBarFraction(max > 0f ? current / max : 0f);
                if (_bossHpText != null) _bossHpText.text = $"{EncounterCatalog.BossName}  {(int)current} / {(int)max}";
            };
            _aresController.OnTelegraph += (attackName) =>
            {
                ShowWarning(attackName);
                if (attackName == "Core Venting" && _ambience != null && _aresRoot != null)
                    _ambience.BurstSteam(_aresRoot.transform.position, 3f);
            };
            _aresController.OnPhaseChanged += (phase) =>
            {
                _bossPhase = phase;
                if (phase == 2)
                {
                    ShowWarning("PHASE 2 — CORE EXPOSED");
                    if (_ambience != null) _ambience.SetPhase2(true);
                }
            };
            _aresController.OnDefeated += () => { if (_realtimeActive) StartCoroutine(RealtimeEndRoutine(true)); };
            _aresController.OnSquadDefeated += () => { if (_realtimeActive) StartCoroutine(RealtimeEndRoutine(false)); };

            _arenaAvailable = true;
        }

        // The Architects' chamber (2026-12-04, Patrick's
        // direction — the LavaTube's circular enclosure retired
        // for a built chamber like his reference image): a
        // panelled back facade behind the boss with glowing
        // blue seams, a darker stepped-back upper tier, stepped
        // side walls, twin lit pylons flanking the boss, blue
        // crystal clusters at the wall bases and a dark floor
        // skirt under everything. The ambience mines this root
        // BY NAME — Crystal_* roots get its cyan point lights,
        // Beacon_XX domes pulse, Vent_XX housings steam — so
        // the anchor names below are a contract, not
        // decoration. Two low blue point lights at the facade
        // base guarantee the wall's glow rakes across the
        // metallic floor (Patrick: the wall light should show
        // on the floor), on top of the ambience's cluster
        // lights pooling at the same bases.
        private GameObject BuildLairChamber()
        {
            var root = new GameObject("LairChamber");
            root.transform.SetParent(_arenaRoot.transform, false);

            var panelMat = LairLitMat(new Color(0.24f, 0.31f, 0.43f), 0.55f, 0.60f, Color.black);
            var darkMat = LairLitMat(new Color(0.08f, 0.10f, 0.15f), 0.50f, 0.45f, Color.black);
            var trimMat = LairLitMat(new Color(0.38f, 0.48f, 0.62f), 0.60f, 0.65f, Color.black);
            var seamMat = LairUnlitMat(new Color(0.30f, 0.75f, 1.00f));
            var seamDimMat = LairUnlitMat(new Color(0.13f, 0.36f, 0.60f));
            var glowPanelMat = LairLitMat(new Color(0.05f, 0.12f, 0.22f), 0.0f, 0.60f,
                new Color(0.30f, 0.65f, 1.00f));
            var glowDimMat = LairLitMat(new Color(0.05f, 0.10f, 0.18f), 0.0f, 0.60f,
                new Color(0.12f, 0.30f, 0.55f));
            var amberMat = LairUnlitMat(new Color(1.00f, 0.62f, 0.15f));
            var beaconMat = LairLitMat(new Color(0.45f, 0.30f, 0.12f), 0.1f, 0.5f,
                new Color(1.00f, 0.62f, 0.12f));

            // Baked wall / ceiling terrains (Lair Terrain menu
            // steps 3-4) are adopted like the floor: a scene
            // surface with valid data replaces the generated
            // slabs below — its heightfield draws the facade
            // structures (ribs, panels, arch / coffers) and it
            // paints with the floor's metallic layers.
            // The painted backdrop (Patrick's call, 2026-12-04:
            // "draw the walls, like a painting/mat") outranks
            // the baked wall terrain — when the painting is
            // installed, the facade IS the painting.
            var backdropTex = Resources.Load<Texture2D>("Textures/LairWallBackdrop");
            bool wallPainted = backdropTex != null;
            if (!wallPainted)
                Debug.LogWarning("[BossLairView] No LairWallBackdrop texture in Resources/Textures " +
                                 "- the facade falls back to the wall terrain / generated boxes.");
            if (wallPainted) BuildWallBackdrop(root.transform, backdropTex);
            bool wallBaked = !wallPainted && AdoptLairSurface(root.transform, "LairWallBack");

            // Side + ceiling paintings complete the room
            // (Patrick, 2026-12-04: one painted scene/look on
            // every surface, not just the back). Each is
            // optional like the back painting: an absent
            // texture leaves the generated boxes / the baked
            // ceiling terrain standing.
            var sideTex = Resources.Load<Texture2D>("Textures/LairSideBackdrop");
            bool sidePainted = sideTex != null;
            if (sidePainted) BuildSideBackdrops(root.transform, sideTex);
            var ceilingTex = Resources.Load<Texture2D>("Textures/LairCeilingBackdrop");
            bool ceilingPainted = ceilingTex != null;
            if (ceilingPainted) BuildCeilingBackdrop(root.transform, ceilingTex);
            bool ceilingBaked = !ceilingPainted && AdoptLairSurface(root.transform, "LairCeiling");

            // Floor skirt: a dark slab under the whole chamber
            // so the ground beyond the terrain patch (x +-28,
            // z -24..+20) never shows void.
            ChamberBox(root.transform, "ChamberFloorSkirt",
                new Vector3(0f, -0.06f, 0f), new Vector3(84f, 0.1f, 78f), darkMat);

            // Back facade (z +23): side slabs + a taller centre
            // slab stepped forward, glow seams on the centre
            // slab's edges, a light band across each slab. The
            // whole generated facade (slabs, seams, and the
            // wall-pass relief boxes after them) is skipped
            // when the baked wall terrain is adopted — the
            // terrain draws those structures itself.
            if (!wallBaked && !wallPainted)
            {
            ChamberBox(root.transform, "FacadeLeft",
                new Vector3(-19f, 11f, 23f), new Vector3(20f, 22f, 1.6f), panelMat);
            ChamberBox(root.transform, "FacadeRight",
                new Vector3(19f, 11f, 23f), new Vector3(20f, 22f, 1.6f), panelMat);
            ChamberBox(root.transform, "FacadeCentre",
                new Vector3(0f, 12.5f, 22.2f), new Vector3(17f, 25f, 1.8f), panelMat);
            ChamberBox(root.transform, "FacadeSeamL",
                new Vector3(-8.3f, 12.5f, 21.2f), new Vector3(0.35f, 24f, 0.25f), seamMat);
            ChamberBox(root.transform, "FacadeSeamR",
                new Vector3(8.3f, 12.5f, 21.2f), new Vector3(0.35f, 24f, 0.25f), seamMat);
            ChamberBox(root.transform, "FacadeBandCentre",
                new Vector3(0f, 15.5f, 21.15f), new Vector3(17f, 0.4f, 0.25f), seamMat);
            ChamberBox(root.transform, "FacadeBandLeft",
                new Vector3(-19f, 15.5f, 22.05f), new Vector3(20f, 0.4f, 0.25f), seamMat);
            ChamberBox(root.transform, "FacadeBandRight",
                new Vector3(19f, 15.5f, 22.05f), new Vector3(20f, 0.4f, 0.25f), seamMat);

            // WALL PASS (2026-12-04, Patrick: wall first, then
            // lighting): relief so the facade reads as built
            // architecture, not a black slab. Pilasters in the
            // lighter trim stand proud at the slab joints and
            // mid-spans; emissive panels sit on the centre
            // slab's face in two columns, with one hero panel
            // above the boss; dimmer panels on the side slabs;
            // angled shoulder blocks cap the top corners.
            for (int side = -1; side <= 1; side += 2)
            {
                ChamberBox(root.transform, side < 0 ? "FacadePilasterCL" : "FacadePilasterCR",
                    new Vector3(side * 8.6f, 12.5f, 20.9f), new Vector3(1.8f, 25f, 1.0f), trimMat);
                ChamberBox(root.transform, side < 0 ? "FacadePilasterML" : "FacadePilasterMR",
                    new Vector3(side * 19f, 11f, 21.8f), new Vector3(1.8f, 22f, 1.0f), trimMat);
                ChamberBox(root.transform, side < 0 ? "FacadePilasterOL" : "FacadePilasterOR",
                    new Vector3(side * 28.6f, 11f, 21.8f), new Vector3(1.8f, 22f, 1.0f), trimMat);
                for (int row = 0; row < 3; row++)
                {
                    float py = 6.5f + row * 4.5f;
                    if (row == 2) py = 19.8f;
                    ChamberBox(root.transform, (side < 0 ? "FacadeGlowL" : "FacadeGlowR") + row,
                        new Vector3(side * 5.2f, py, 21.2f), new Vector3(2.6f, 3.4f, 0.3f), glowPanelMat);
                }
                ChamberBox(root.transform, side < 0 ? "FacadeGlowDimL" : "FacadeGlowDimR",
                    new Vector3(side * 19f, 8.5f, 22.1f), new Vector3(4.5f, 6f, 0.3f), glowDimMat);
                var shoulder = ChamberBox(root.transform, side < 0 ? "ShoulderBlockL" : "ShoulderBlockR",
                    new Vector3(side * 24f, 24.5f, 22.6f), new Vector3(10f, 3.2f, 1.7f), trimMat);
                shoulder.transform.localRotation = Quaternion.Euler(0f, 0f, -side * 35f);
            }
            ChamberBox(root.transform, "FacadeHeroPanel",
                new Vector3(0f, 20.5f, 21.2f), new Vector3(5.5f, 4.5f, 0.3f), glowPanelMat);
            }

            // Upper tier: stepped back and darker, so the
            // facade's top fades into the dark instead of
            // ending in a hard edge.
            ChamberBox(root.transform, "FacadeUpperTier",
                new Vector3(0f, 28f, 26f), new Vector3(56f, 12f, 1.6f), darkMat);
            ChamberBox(root.transform, "UpperTierBand",
                new Vector3(0f, 23.2f, 25.05f), new Vector3(56f, 0.35f, 0.25f), seamDimMat);

            // Ceiling slab: mostly out of frame; gives the
            // ambience's ceiling shafts a surface to fall from.
            // The generated ceiling slab + beams are skipped
            // when the baked ceiling terrain is adopted (it
            // draws its own coffered grid); the glow spine is
            // kept either way.
            if (!ceilingBaked && !ceilingPainted)
            {
            ChamberBox(root.transform, "ChamberCeiling",
                new Vector3(0f, 38f, -1f), new Vector3(62f, 1.5f, 58f), darkMat);

            float[] beamZ = { -16f, -2f, 12f, 24f };
            for (int b = 0; b < beamZ.Length; b++)
            {
                ChamberBox(root.transform, "CeilingBeam" + b,
                    new Vector3(0f, 36.6f, beamZ[b]), new Vector3(58f, 1.6f, 2.2f), darkMat);
            }
            }
            ChamberBox(root.transform, "CeilingSpine",
                new Vector3(0f, 37.1f, 0f), new Vector3(1.2f, 0.3f, 56f), seamDimMat);

            // Side walls: three panel segments per side,
            // stepping inward toward the back — buttresses, not
            // a box. Glow strips on the inner face at the two
            // joints per side. Skipped when the side paintings
            // are installed (the painted room).
            if (!sidePainted)
            {
            float[] segZ = { -19.5f, -2f, 15.5f };
            float[] segX = { 28.4f, 27.6f, 26.8f };
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 3; i++)
                {
                    ChamberBox(root.transform, (side < 0 ? "WallL" : "WallR") + i,
                        new Vector3(side * segX[i], 12f, segZ[i]),
                        new Vector3(1.6f, 24f, 17f), panelMat);
                    // Horizontal seam strips on the inner face
                    // (wall pass): a panel grid, not one line.
                    for (int strip = 0; strip < 2; strip++)
                    {
                        ChamberBox(root.transform, (side < 0 ? "WallStripL" : "WallStripR") + i + "_" + strip,
                            new Vector3(side * (segX[i] - 0.93f), strip == 0 ? 7.5f : 17f, segZ[i]),
                            new Vector3(0.25f, 0.35f, 16.6f), seamDimMat);
                    }
                }
                for (int j = 0; j < 2; j++)
                {
                    float jointZ = (segZ[j] + segZ[j + 1]) * 0.5f;
                    float jointX = (segX[j] + segX[j + 1]) * 0.5f;
                    ChamberBox(root.transform, (side < 0 ? "WallSeamL" : "WallSeamR") + j,
                        new Vector3(side * (jointX - 0.95f), 12f, jointZ),
                        new Vector3(0.25f, 22f, 0.35f), seamMat);
                }
            }
            }

            // Twin pylons flanking the boss at the ambience's
            // shaft-glow positions (+-10.4, z 15.9): dark towers
            // with amber window strips, a cap, and a beacon
            // dome on top (Beacon_XX is exactly 9 chars — the
            // ambience pulses these domes and puts real point
            // lights on the first two it finds).
            for (int side = -1; side <= 1; side += 2)
            {
                float px = side * 10.4f;
                string tag = side < 0 ? "L" : "R";
                ChamberBox(root.transform, "Pylon" + tag,
                    new Vector3(px, 9.5f, 15.9f), new Vector3(3.2f, 19f, 3.2f), panelMat);
                ChamberBox(root.transform, "PylonCap" + tag,
                    new Vector3(px, 19.3f, 15.9f), new Vector3(3.8f, 0.7f, 3.8f), darkMat);
                for (int w = 0; w < 3; w++)
                {
                    ChamberBox(root.transform, "PylonWindow" + tag + w,
                        new Vector3(px, 6f + w * 4f, 14.2f),
                        new Vector3(0.9f, 2.2f, 0.2f), amberMat);
                }
                var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dome.name = side < 0 ? "Beacon_01" : "Beacon_02";
                dome.transform.SetParent(root.transform, false);
                dome.transform.localPosition = new Vector3(px, 19.85f, 15.9f);
                dome.transform.localScale = new Vector3(0.55f, 0.35f, 0.55f);
                var domeCollider = dome.GetComponent<Collider>();
                if (domeCollider != null) Destroy(domeCollider);
                dome.GetComponent<Renderer>().sharedMaterial = beaconMat;
            }

            // Two more beacons on posts at the side walls.
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = side * 24.5f;
                ChamberBox(root.transform, side < 0 ? "BeaconPostL" : "BeaconPostR",
                    new Vector3(bx, 0.55f, -2f), new Vector3(0.25f, 1.1f, 0.25f), darkMat);
                var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dome.name = side < 0 ? "Beacon_03" : "Beacon_04";
                dome.transform.SetParent(root.transform, false);
                dome.transform.localPosition = new Vector3(bx, 1.3f, -2f);
                dome.transform.localScale = new Vector3(0.55f, 0.35f, 0.55f);
                var domeCollider = dome.GetComponent<Collider>();
                if (domeCollider != null) Destroy(domeCollider);
                dome.GetComponent<Renderer>().sharedMaterial = beaconMat;
            }

            // Steam vents (Vent_XX is exactly 7 chars): three
            // floor housings + the two raised boss vents
            // flanking the mech (Vent_04 / Vent_05 get the
            // ambience's big steam).
            AddChamberVent(root.transform, "Vent_01", new Vector3(-20f, 0f, -18f), 0.5f, darkMat);
            AddChamberVent(root.transform, "Vent_02", new Vector3(20f, 0f, -18f), 0.5f, darkMat);
            AddChamberVent(root.transform, "Vent_03", new Vector3(0f, 0f, 20.6f), 0.5f, darkMat);
            AddChamberVent(root.transform, "Vent_04", new Vector3(-6.5f, 0f, 16.5f), 0.9f, darkMat);
            AddChamberVent(root.transform, "Vent_05", new Vector3(6.5f, 0f, 16.5f), 0.9f, darkMat);

            // Crystal clusters at the wall bases (Crystal_XX
            // roots: the ambience lights the clusters cyan and
            // that light pools on the metallic floor there).
            // Crystals REMOVED (Patrick, 2026-12-04:
            // "remove the crystals all together") — the
            // painted walls are crystal-free and no 3D
            // clusters are built. The ambience's crystal
            // lights find no Crystal_ roots and no-op.
            // AddCrystalCluster and the kit loaders stay
            // in the file, dormant, if they are ever
            // wanted back.

            // Wall-glow floor spill: two low blue point lights
            // at the facade base, raking the wall light across
            // the metallic floor toward the fight. Strengthened
            // in the lighting pass (1.8 -> 2.6, range 17 -> 22,
            // raised to y 2.2 so the wash climbs the facade
            // base as well as pooling on the floor).
            for (int side = -1; side <= 1; side += 2)
            {
                var lightGo = new GameObject(side < 0 ? "WallGlowLightL" : "WallGlowLightR");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(side * 13f, 2.2f, 20.2f);
                var glow = lightGo.AddComponent<Light>();
                glow.type = LightType.Point;
                glow.color = new Color(0.35f, 0.70f, 1.00f);
                glow.intensity = 2.6f;
                glow.range = 22f;
            }

            // LIGHTING PASS (2026-12-04): the chamber's own
            // rig. Facade washes rake the wall relief from
            // inside the room so the pilasters and trim catch
            // light and shadow; the panel glow makes the lit
            // panels feel like sources against the boss's
            // back; the fill is a soft overhead point that
            // lifts the ceiling beams and upper walls.
            for (int side = -1; side <= 1; side += 2)
            {
                var washGo = new GameObject(side < 0 ? "FacadeWashL" : "FacadeWashR");
                washGo.transform.SetParent(root.transform, false);
                washGo.transform.localPosition = new Vector3(side * 13f, 15f, 3f);
                var wash = washGo.AddComponent<Light>();
                wash.type = LightType.Spot;
                wash.color = new Color(0.55f, 0.75f, 1.00f);
                wash.intensity = 3.0f;
                wash.range = 36f;
                wash.spotAngle = 55f;
                wash.innerSpotAngle = 25f;
                // The chamber root sits at the arena origin
                // (world 500, 0, 0) unrotated, so the world
                // aim point is the local target + 500 on x.
                washGo.transform.LookAt(new Vector3(500f + side * 10f, 11f, 23f));
            }
            var panelGlowGo = new GameObject("HeroPanelGlow");
            panelGlowGo.transform.SetParent(root.transform, false);
            panelGlowGo.transform.localPosition = new Vector3(0f, 15f, 17.5f);
            var panelGlow = panelGlowGo.AddComponent<Light>();
            panelGlow.type = LightType.Point;
            panelGlow.color = new Color(0.35f, 0.65f, 1.00f);
            panelGlow.intensity = 1.7f;
            panelGlow.range = 20f;

            var fillGo = new GameObject("ChamberFill");
            fillGo.transform.SetParent(root.transform, false);
            fillGo.transform.localPosition = new Vector3(0f, 25f, -2f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(0.45f, 0.60f, 0.85f);
            fill.intensity = 1.15f;
            fill.range = 58f;

            // Boss floor pool (polish, 2026-12-04): the
            // mid-floor between the ring and the mech read
            // as a black void — a soft cyan pool low over
            // the boss's ground ties the centre together.
            var poolGo = new GameObject("BossFloorPool");
            poolGo.transform.SetParent(root.transform, false);
            poolGo.transform.localPosition = new Vector3(0f, 3.5f, 10f);
            var pool = poolGo.AddComponent<Light>();
            pool.type = LightType.Point;
            pool.color = new Color(0.40f, 0.65f, 1.00f);
            pool.intensity = 1.5f;
            pool.range = 24f;

            return root;
        }

        // The painted room (Patrick, 2026-12-04): unlit
        // quads carrying paintings on the back wall, both
        // side walls and the ceiling, so the chamber reads
        // as one painted scene. The back painting is sized
        // to fill the facade window between the side
        // paintings from the fight camera. The 3D floor,
        // pylons and crystals stay in front of the paint
        // and keep the depth. All paintings are slightly
        // dimmed so the mech pops against them.
        private static void BuildWallBackdrop(Transform parent, Texture2D tex)
        {
            var go = BuildBackdropQuad(parent, "LairWallBackdrop", tex,
                new Vector3(0f, 16.5f, 23.6f), Vector3.zero, new Vector3(92f, 40f, 1f));
            // Crop into the painting's central band (Patrick,
            // 2026-12-04: the full image "shows the entire
            // scene"): the painting's own floor strip and
            // ceiling ring fall outside the sampled region,
            // so the quad reads as the room's back wall
            // continuing past the frame, not a framed
            // picture — and the painted pillars grow to
            // tower over the mech, like the reference.
            var rend = go.GetComponent<Renderer>();
            if (rend != null && rend.sharedMaterial != null)
            {
                rend.sharedMaterial.SetTextureScale("_BaseMap", new Vector2(0.80f, 0.74f));
                rend.sharedMaterial.SetTextureOffset("_BaseMap", new Vector2(0.10f, 0.06f));
            }
        }

        private static void BuildSideBackdrops(Transform parent, Texture2D tex)
        {
            BuildBackdropQuad(parent, "LairSideBackdropL", tex,
                new Vector3(-27.6f, 15f, -3f), new Vector3(0f, 90f, 0f), new Vector3(56f, 32f, 1f));
            BuildBackdropQuad(parent, "LairSideBackdropR", tex,
                new Vector3(27.6f, 15f, -3f), new Vector3(0f, -90f, 0f), new Vector3(56f, 32f, 1f));
        }

        private static void BuildCeilingBackdrop(Transform parent, Texture2D tex)
        {
            BuildBackdropQuad(parent, "LairCeilingBackdrop", tex,
                new Vector3(0f, 35.5f, -2f), new Vector3(90f, 0f, 0f), new Vector3(64f, 60f, 1f));
        }

        private static GameObject BuildBackdropQuad(Transform parent, string name, Texture2D tex,
            Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            // Double-sided: a Unity Quad's front face points
            // -Z, away from the room, so a single-sided quad
            // is culled from the fight camera and the facade
            // stands open (the exterior showed through as a
            // green sheet, 2026-12-04). The paintings are
            // symmetrical enough that a mirrored face reads
            // identically.
            if (mat.HasProperty("_Cull"))
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", new Color(0.92f, 0.95f, 1.0f, 1f));
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // Adopt a baked scene surface (wall / ceiling) into
        // the chamber, mirroring the floor's adoption rule:
        // the object must exist and carry a Terrain with data,
        // otherwise the generated slabs stand.
        private static bool AdoptLairSurface(Transform parent, string name)
        {
            var go = FindSceneTerrain(name);
            if (go == null) return false;
            var terrain = go.GetComponent<Terrain>();
            if (terrain == null || terrain.terrainData == null) return false;
            go.SetActive(true);
            go.transform.SetParent(parent, true);
            return true;
        }

        // Finds a scene terrain by name whether or not it
        // is active (2026-12-05): the baked lair surfaces
        // start inactive in the scene so they stay hidden
        // in the open world until the arena adopts them,
        // and GameObject.Find skips inactive objects -
        // without this the adoption would silently fall
        // back to the generated surfaces.
        private static GameObject FindSceneTerrain(string name)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == name) return t.gameObject;
            }
            return null;
        }

        private static GameObject ChamberBox(Transform parent, string name,
            Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void AddChamberVent(Transform parent, string name,
            Vector3 pos, float height, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            // The cylinder primitive is 2 tall in local units:
            // scale y by height/2 and centre at height/2 puts
            // its base on the floor and its top at height.
            go.transform.localPosition = pos + new Vector3(0f, height * 0.5f, 0f);
            go.transform.localScale = new Vector3(1.5f, height * 0.5f, 1.5f);
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static List<GameObject> _crystalKit;

        // The kit crystal models (SM_Crystal_Type1..6, in
        // Resources/Models). Whichever types are present are
        // used; an empty list keeps the shard-mesh fallback.
        private static List<GameObject> CrystalKitPrefabs()
        {
            if (_crystalKit != null) return _crystalKit;
            _crystalKit = new List<GameObject>();
            for (int t = 1; t <= 6; t++)
            {
                var prefab = Resources.Load<GameObject>("Models/SM_Crystal_Type" + t);
                if (prefab != null) _crystalKit.Add(prefab);
            }
            return _crystalKit;
        }

        private static Material _crystalKitMat;

        // The kit's blue crystal material, built from its
        // own texture set in Resources/Textures/Crystals
        // (BaseColor confirmed; Normal used when present),
        // with a soft cyan emission so the clusters glow
        // like the shard crystals they replace.
        private static Material CrystalKitMaterial()
        {
            if (_crystalKitMat != null) return _crystalKitMat;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var baseTex = Resources.Load<Texture2D>("Textures/Crystals/Crystals_Blue_BaseColor");
            if (baseTex != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", baseTex);
            // Polish (Patrick, 2026-12-04): the first cut
            // read pale ICE under the shaft lights — a
            // saturated blue tint, a stronger cyan emission
            // and glossier facets carry the kit texture's
            // deep blue through the lighting.
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", new Color(0.38f, 0.58f, 1.0f));
            var nrm = Resources.Load<Texture2D>("Textures/Crystals/Crystals_Blue_Normal");
            if (nrm != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.10f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.75f);
            if (mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", new Color(0.16f, 0.42f, 0.80f));
                mat.EnableKeyword("_EMISSION");
            }
            _crystalKitMat = mat;
            return mat;
        }

        // Uniform-scale an instantiated kit crystal so its
        // bounds stand targetH tall, base resting at the
        // cluster's floor (the arena floor is world y 0).
        private static void FitCrystalHeight(GameObject inst, float targetH)
        {
            Bounds b = default(Bounds);
            bool any = false;
            foreach (var rend in inst.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b = rend.bounds; any = true; }
                else b.Encapsulate(rend.bounds);
            }
            if (!any || b.size.y < 0.001f) return;
            inst.transform.localScale *= targetH / b.size.y;

            Bounds b2 = default(Bounds);
            any = false;
            foreach (var rend in inst.GetComponentsInChildren<Renderer>())
            {
                if (!any) { b2 = rend.bounds; any = true; }
                else b2.Encapsulate(rend.bounds);
            }
            if (!any) return;
            var p = inst.transform.localPosition;
            // Seat the base a quarter unit INTO the floor
            // so the cluster sits in the room instead of
            // resting on it (polish, 2026-12-04).
            p.y -= b2.min.y + 0.25f;
            inst.transform.localPosition = p;
        }

        private static void AddCrystalCluster(Transform parent, string name,
            Vector3 pos, int shards, int seed, Mesh shardMesh, Material mat,
            float scale = 1f)
        {
            var cluster = new GameObject(name);
            cluster.transform.SetParent(parent, false);
            cluster.transform.localPosition = pos;

            // Kit crystals (Patrick, 2026-12-04): clusters
            // are built from MIXED kit types at varied yaw
            // and size — no two clusters alike, which the
            // painted crystals could never do. The cluster
            // root keeps its Crystal_XX name, so the
            // ambience's crystal lights keep working.
            var kit = CrystalKitPrefabs();
            if (kit.Count > 0)
            {
                var kitMat = CrystalKitMaterial();
                int pieces = Mathf.Max(3, shards / 2);
                for (int i = 0; i < pieces; i++)
                {
                    var inst = UnityEngine.Object.Instantiate(kit[(seed + i * 2) % kit.Count]);
                    inst.name = "KitCrystal";
                    inst.transform.SetParent(cluster.transform, false);
                    float a = (i / (float)pieces) * Mathf.PI * 2f
                            + ChamberRand(seed + i * 3) * 0.7f;
                    float r = i == 0 ? 0f : (0.5f + ChamberRand(seed + i * 7) * 0.7f) * scale;
                    float targetH = (1.6f + ChamberRand(seed + i * 3 + 2) * 3.2f) * scale;
                    inst.transform.localPosition = new Vector3(
                        Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    inst.transform.localRotation = Quaternion.Euler(
                        0f, ChamberRand(seed + i * 5) * 360f, 0f);
                    FitCrystalHeight(inst, targetH);
                    if (kitMat != null)
                    {
                        foreach (var rend in inst.GetComponentsInChildren<Renderer>())
                            rend.sharedMaterial = kitMat;
                    }
                    foreach (var col in inst.GetComponentsInChildren<Collider>())
                        UnityEngine.Object.Destroy(col);
                }
                return;
            }

            for (int i = 0; i < shards; i++)
            {
                float a = (i / (float)shards) * Mathf.PI * 2f
                        + ChamberRand(seed + i * 3) * 0.7f;
                float tilt = 8f + ChamberRand(seed + i * 3 + 1) * 20f;
                float h = (2.0f + ChamberRand(seed + i * 3 + 2) * 2.4f) * scale;
                float r = i == 0 ? 0f : (0.5f + ChamberRand(seed + i * 7) * 0.7f) * scale;
                var shard = new GameObject("Shard");
                shard.transform.SetParent(cluster.transform, false);
                shard.transform.localPosition = new Vector3(
                    Mathf.Cos(a) * r, h * 0.5f - 0.15f, Mathf.Sin(a) * r);
                // Lean outward along the shard's radial
                // direction: X tips it in z, Z tips it in x.
                shard.transform.localRotation = Quaternion.Euler(
                    Mathf.Sin(a) * tilt, 0f, -Mathf.Cos(a) * tilt);
                // The shard mesh spans y -1..1: scale y by h/2
                // gives a shard h tall. Girth grows with the
                // square root of the cluster scale so the big
                // facade shards read massive, not skinny.
                float girth = 0.55f * Mathf.Sqrt(scale);
                shard.transform.localScale = new Vector3(girth, h * 0.5f, girth);
                var filter = shard.AddComponent<MeshFilter>();
                filter.sharedMesh = shardMesh;
                var renderer = shard.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
            }
        }

        // A faceted octahedron (two pyramids base to base) —
        // the crystal shard. Vertices are duplicated per face
        // so RecalculateNormals yields flat facets.
        private static Mesh CrystalShardMesh()
        {
            var top = new Vector3(0f, 1f, 0f);
            var bottom = new Vector3(0f, -1f, 0f);
            var e0 = new Vector3(1f, 0f, 0f);
            var e1 = new Vector3(0f, 0f, 1f);
            var e2 = new Vector3(-1f, 0f, 0f);
            var e3 = new Vector3(0f, 0f, -1f);
            var verts = new[]
            {
                top, e1, e0, top, e2, e1, top, e3, e2, top, e0, e3,
                bottom, e0, e1, bottom, e1, e2, bottom, e2, e3, bottom, e3, e0,
            };
            var tris = new int[verts.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            var mesh = new Mesh { name = "CrystalShard" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float ChamberRand(int seed)
        {
            float v = Mathf.Sin(seed * 12.9898f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        private static Material LairLitMat(Color baseColor, float metallic,
            float smoothness, Color emission)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0f && mat.HasProperty("_EmissionColor"))
            {
                mat.SetColor("_EmissionColor", emission);
                mat.EnableKeyword("_EMISSION");
            }
            return mat;
        }

        private static Material LairUnlitMat(Color color)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            return mat;
        }

        // Lair Terrain floor (2026-12-04, Patrick's direction —
        // approach the bright reference arena, floor first): a
        // runtime Unity Terrain patch laid over the chamber's
        // floor skirt. Dead flat across the fight area (heroes
        // at z -14, boss at z +10 — nothing in the fight may
        // tilt or sink), rising into a sculpted rock rim at the
        // edges so the chamber reads as ground, not a slab.
        // Painted in three code-generated layers with a
        // metallic finish: dark basalt platform (polished),
        // blue-grey rock, pale dust on the rim. A segmented
        // emissive ring marks the platform's heart, the
        // reference image's signature. The chamber (see
        // BuildLairChamber) provides walls and ceiling.
        // Built by hand (GameObject + components): Unity 6
        // removed Terrain.CreateGameObject, and an explicit URP
        // terrain material is required or it renders magenta —
        // the transplant builder's verified pattern.
        // FLOOR CHANNELS (Patrick, 2026-12-04 — from his
        // reference image: dark metal plates with glowing
        // circuit channels): unlit cyan strips laid on the
        // deck — two rings around the fight-ring centre, a
        // boss medallion ring, the centre lane channel and
        // four diagonal radials. Three rounds of terrain
        // paint could not make a floor pattern read at
        // fight distance; emissive geometry can. The deck
        // went dark gunmetal the same day — glow lines
        // need a dark ground (the silver mirror washed
        // every pattern out).
        private void BuildFloorChannels(Transform parent)
        {
            var root = new GameObject("FloorChannels");
            root.transform.SetParent(parent, false);
            var glow = LairUnlitMat(new Color(0.35f, 0.75f, 1.0f));
            AddChannelRing(root.transform, glow, 0f, -5f, 6.5f);
            AddChannelRing(root.transform, glow, 0f, -5f, 11f);
            AddChannelRing(root.transform, glow, 0f, 10f, 3.6f);
            // Centre lane channel, hero line to the medallion.
            ChannelBox(root.transform, glow,
                new Vector3(0f, 0.05f, -4f), new Vector3(0.26f, 0.03f, 24f), 0f);
            // Diagonal radials between the two rings.
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                float dx = Mathf.Cos(a), dz = Mathf.Sin(a);
                ChannelBox(root.transform, glow,
                    new Vector3(dx * 8.75f, 0.05f, -5f + dz * 8.75f),
                    new Vector3(0.26f, 0.03f, 4.5f),
                    Mathf.Atan2(dx, dz) * Mathf.Rad2Deg);
            }
        }

        private void AddChannelRing(Transform parent, Material mat,
            float cx, float cz, float radius)
        {
            int count = Mathf.Max(12, Mathf.RoundToInt(2f * Mathf.PI * radius / 1.1f));
            float segLen = 2f * Mathf.PI * radius / count;
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                var p = new Vector3(cx + Mathf.Cos(a) * radius, 0.05f,
                    cz + Mathf.Sin(a) * radius);
                float yaw = Mathf.Atan2(-Mathf.Sin(a), Mathf.Cos(a)) * Mathf.Rad2Deg;
                ChannelBox(parent, mat, p,
                    new Vector3(0.26f, 0.03f, segLen * 1.06f), yaw);
            }
        }

        private void ChannelBox(Transform parent, Material mat,
            Vector3 pos, Vector3 scale, float yawDeg)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Channel";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = go.GetComponent<MeshRenderer>();
            if (rend != null) rend.sharedMaterial = mat;
        }

        private void BuildLairTerrain()
        {
            // An Editor-baked terrain wins: the Lunar Dominion/
            // Lair Terrain menu bakes this same recipe into a
            // scene object Patrick can sculpt and paint with the
            // Terrain tools. Adopt it (it keeps its world
            // placement) and skip the generated patch; the ring
            // is built either way. The scene object starts
            // inactive so it stays hidden in the open world
            // until this adoption switches it on (2026-12-05).
            var baked = FindSceneTerrain("LairTerrain");
            var bakedTerrain = baked != null ? baked.GetComponent<Terrain>() : null;
            // A baked terrain whose data reference went
            // missing (an old rebake deleted the asset) must
            // NOT be adopted — fall through and generate, so
            // the fight always has a floor.
            if (bakedTerrain != null && bakedTerrain.terrainData != null)
            {
                baked.SetActive(true);
                baked.transform.SetParent(_arenaRoot.transform, true);
                BuildLairRing();
                return;
            }

            const float patchX = 56f, patchZ = 44f, patchY = 6f;
            var data = new TerrainData();
            data.heightmapResolution = 257;
            data.size = new Vector3(patchX, patchY, patchZ);

            // Heights are [z, x], normalized 0..1. FLAT:
            // every height is 0 (Patrick, 2026-12-04) — the
            // deck is one level plane.
            int res = data.heightmapResolution;
            var heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                for (int i = 0; i < res; i++)
                {
                    float lx = (i / (float)(res - 1) - 0.5f) * patchX;
                    float lz = (j / (float)(res - 1) - 0.5f) * patchZ - 2f;
                    // FLAT deck (Patrick, 2026-12-04: "go back
                    // to the flat surface"): no rim rise, no
                    // noise — one level plane wall to wall.
                    // The deck sits at height 0, so the panel
                    // seams read through their matte inlay
                    // (below) rather than a carved depth.
                    float h = 0f;
                    float groove = LairPanelGroove(lx, lz);
                    if (groove > 0f) h = Mathf.Max(0f, h - groove * 0.12f);
                    heights[j, i] = Mathf.Clamp01(h / patchY);
                }
            }
            data.SetHeights(0, 0, heights);

            data.terrainLayers = new[]
            {
                MakeLairLayer("LairBasalt", new Color(0.30f, 0.34f, 0.42f), 1701, 0.85f, 0.82f, 10f, true),
                MakeLairLayer("LairRock", new Color(0.22f, 0.26f, 0.34f), 1702, 0.35f, 0.45f),
                MakeLairLayer("LairDust", new Color(0.30f, 0.36f, 0.46f), 1703, 0.35f, 0.55f),
            };

            // Splat: basalt across the whole deck; the
            // panel seams inlay matte rock.
            const int alphaRes = 128;
            data.alphamapResolution = alphaRes;
            var alpha = new float[alphaRes, alphaRes, 3];
            for (int j = 0; j < alphaRes; j++)
            {
                for (int i = 0; i < alphaRes; i++)
                {
                    float lx = (i / (float)(alphaRes - 1) - 0.5f) * patchX;
                    float lz = (j / (float)(alphaRes - 1) - 0.5f) * patchZ - 2f;
                    float basalt = 1f;
                    float groove = LairPanelGroove(lx, lz);
                    if (groove > 0f) basalt *= 1f - groove;
                    float dust = 0f;
                    float rock = Mathf.Max(0f, 1f - basalt - dust);
                    float sum = basalt + rock + dust;
                    if (sum <= 0f) { rock = 1f; sum = 1f; }
                    alpha[j, i, 0] = basalt / sum;
                    alpha[j, i, 1] = rock / sum;
                    alpha[j, i, 2] = dust / sum;
                }
            }
            data.SetAlphamaps(0, 0, alpha);

            var go = new GameObject("LairTerrain");
            go.transform.SetParent(_arenaRoot.transform, false);
            go.transform.localPosition = new Vector3(-patchX / 2f, 0.02f, -24f);
            var terrain = go.AddComponent<Terrain>();
            terrain.terrainData = data;
            terrain.drawTreesAndFoliage = false;
            var terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (terrainShader != null)
                terrain.materialTemplate = new Material(terrainShader);
            var terrainCollider = go.AddComponent<TerrainCollider>();
            terrainCollider.terrainData = data;

            BuildLairRing();
        }

        // The platform ring: 40 emissive segments in a circle
        // between the hero line and the boss, URP/Unlit so the
        // glow reads regardless of the lair's dim light (the
        // visor-fix route).
        private void BuildLairRing()
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) return;
            var ringMat = new Material(unlit);
            ringMat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 1.0f));
            // Recentred/grown with the cavernous pass
            // (2026-12-04): centre (0, -5), r 13, so the ring
            // still wraps the hero line at z -14 (back arc at
            // z -18) with the boss just outside its front arc.
            const float ringR = 13f;
            for (int k = 0; k < 40; k++)
            {
                float a = k / 40f * Mathf.PI * 2f;
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = "LairRingSeg";
                seg.transform.SetParent(_arenaRoot.transform, false);
                seg.transform.localPosition = new Vector3(
                    Mathf.Cos(a) * ringR, 0.05f, -5f + Mathf.Sin(a) * ringR);
                seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                seg.transform.localScale = new Vector3(0.28f, 0.05f, 1.8f);
                var segCollider = seg.GetComponent<Collider>();
                if (segCollider != null) Destroy(segCollider);
                seg.GetComponent<Renderer>().sharedMaterial = ringMat;
            }
        }

        private static float LairNoise(float x, float z)
        {
            return Mathf.Sin(x * 1.7f + Mathf.Sin(z * 1.3f) * 2.1f) * 0.5f
                 + Mathf.Sin(z * 2.3f + Mathf.Sin(x * 0.9f) * 1.7f) * 0.5f;
        }

        // PANEL SEAMS (Patrick's pick, 2026-12-04 —
        // Option B, replacing the Arena Sigil, which never
        // read at fight distance): the platform is a
        // constructed deck of 7 x 7 panels. Seams run on x
        // multiples of 7 and on (z + 5) multiples of 7,
        // 0.40 half-width, running across the whole
        // deck. Returns a 0..1 mask.
        private static float LairPanelGroove(float x, float z)
        {
            float fx = ((x % 7f) + 7f) % 7f;
            float dx = Mathf.Min(fx, 7f - fx);
            float fz = (((z + 5f) % 7f) + 7f) % 7f;
            float dz = Mathf.Min(fz, 7f - fz);
            float g = Mathf.Max(
                1f - Mathf.Clamp01(dx / 0.40f),
                1f - Mathf.Clamp01(dz / 0.40f));
            return g;
        }

        // Metallic finish per layer (2026-12-04, Patrick —
        // the floor should be shiny/glinting metal like his
        // reference): the platform layer is polished plate
        // (0.85 / 0.90), the rim rock a duller sheen, the dust
        // near-matte, so the platform's glints stand out. The
        // Editor builder's bake mirrors these exact values.
        private static TerrainLayer MakeLairLayer(string name, Color baseColor, int seed,
            float metallic, float smoothness, float tile = 6f, bool mask = false)
        {
            const int S = 128;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true);
            var pixels = new Color[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    // Surface breakup (2026-12-04, Patrick:
                    // the silver read TOO SMOOTH): fine grain,
                    // broad worn blotches and a faint brushed
                    // streak, so the metal varies like a real
                    // brushed surface instead of a mirror disc.
                    float n = LairNoise(x * 0.11f + seed, y * 0.11f - seed);
                    float b = LairNoise(x * 0.027f + seed * 2f, y * 0.027f - seed);
                    float streak = Mathf.Sin(x * 0.85f + n * 2.5f) * 0.5f;
                    float m = 1f + n * 0.10f + b * 0.12f + streak * 0.05f;
                    pixels[y * S + x] = new Color(
                        baseColor.r * m, baseColor.g * m, baseColor.b * m, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
            var layer = new TerrainLayer
            {
                name = name,
                diffuseTexture = tex,
                tileSize = new Vector2(tile, tile),
                metallic = metallic,
                smoothness = smoothness,
            };
            if (mask)
            {
                // Mask map (Basalt only): R carries the
                // metallic, A varies the gloss with the
                // same blotch field as the diffuse — worn
                // patches sit duller, polished lanes shine.
                var maskTex = new Texture2D(S, S, TextureFormat.RGBA32, true);
                var maskPixels = new Color[S * S];
                for (int y = 0; y < S; y++)
                {
                    for (int x = 0; x < S; x++)
                    {
                        float b = LairNoise(x * 0.027f + seed * 2f, y * 0.027f - seed);
                        float a = 0.80f + 0.20f * Mathf.Clamp01(b * 0.5f + 0.5f);
                        maskPixels[y * S + x] = new Color(0.90f, 1f, 0f, a);
                    }
                }
                maskTex.SetPixels(maskPixels);
                maskTex.Apply();
                maskTex.wrapMode = TextureWrapMode.Repeat;
                layer.maskMapTexture = maskTex;
            }
            return layer;
        }

        // Builds the MechHeavyBoss prefab as the lair ENTER
        // SCREEN's display model (the cave set's centre-right
        // figure the menu camera frames, drag-rotate and all).
        // Returns null when the prefab is not installed, so
        // BuildScene falls back to the War Robot. Mirrors the
        // arena build's discipline: placement zeroed before
        // bounds are measured, bounds converted into the parent
        // frame, only the legs Animator kept (root motion off);
        // the idle itself is requested later, in Show, when the
        // Animator is warm.
        private GameObject BuildMechDisplay()
        {
            GameObject mechPrefab = null;
            try { mechPrefab = Resources.Load<GameObject>("Models/MechHeavyBoss"); }
            catch (System.Exception e) { Debug.LogWarning("[BossLairView] MechHeavyBoss failed to load (Models/MechHeavyBoss): " + e.Message); }
            if (mechPrefab == null) return null;

            var mech = Instantiate(mechPrefab);
            mech.name = "MechDisplay";
            mech.transform.SetParent(_caveRoot.transform, false);
            mech.transform.localPosition = Vector3.zero;
            mech.transform.localRotation = Quaternion.Euler(0f, DisplayMechYawDegrees, 0f);
            mech.transform.localScale = Vector3.one;
            foreach (var collider in mech.GetComponentsInChildren<Collider>())
                Destroy(collider);

            var renderers = mech.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float factor = Mathf.Clamp(DisplayMechTargetHeight / b.size.y, 0.1f, 60f);
                    mech.transform.localScale = Vector3.one * factor;
                    b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    var centerLocal = _caveRoot.transform.InverseTransformPoint(b.center);
                    var floorLocal = _caveRoot.transform.InverseTransformPoint(
                        new Vector3(b.center.x, b.min.y, b.center.z));
                    mech.transform.localPosition = new Vector3(
                        4f - centerLocal.x, -floorLocal.y, -centerLocal.z);
                }
            }

            _displayMechAnimator = mech.GetComponent<Animator>();
            if (_displayMechAnimator == null) _displayMechAnimator = mech.GetComponentInChildren<Animator>();
            foreach (var anim in mech.GetComponentsInChildren<Animator>(true))
                if (anim != _displayMechAnimator) anim.enabled = false;
            if (_displayMechAnimator != null) _displayMechAnimator.applyRootMotion = false;
            Debug.Log("[BossLairView] MechHeavyBoss installed as the lair enter-screen display.");
            return mech;
        }

        // Builds the Mech Constructor Heavy Robot as the arena
        // boss visual when its prefab is installed. Returns false
        // (and builds nothing) when it is not, so the caller falls
        // back to A.R.E.S.-09 exactly as before. The prefab is a
        // paid asset: it lives only on Patrick's machine and is
        // never pushed to the repo, so a fresh checkout takes the
        // fallback path.
        // Ladder banding (Patrick 2026-12-02): Morbius
        // re-arms as the stages climb — legs lvl1 / lvl2 /
        // lvl3 across stages 1-5 / 6-10 / 11-15, each band
        // its own local assembly (BandB / BandC assembled
        // by Patrick from the pack, base band is the
        // original MechHeavyBoss). A band prefab that is
        // not installed yet falls back to the base
        // assembly, so bands can be built and tested in
        // any order.
        private static int MechBand(int level)
        {
            if (level >= 11) return 2;
            if (level >= 6) return 1;
            return 0;
        }

        private static string MechBandPath(int level)
        {
            int band = MechBand(level);
            if (band == 2) return "Models/MechBossBandC";
            if (band == 1) return "Models/MechBossBandB";
            return "Models/MechHeavyBoss";
        }

        private static GameObject LoadMechPrefab(int level)
        {
            string path = MechBandPath(level);
            GameObject prefab = null;
            try { prefab = Resources.Load<GameObject>(path); }
            catch (System.Exception e) { Debug.LogWarning("[BossLairView] Mech prefab failed to load (" + path + "): " + e.Message); }
            if (prefab == null && path != "Models/MechHeavyBoss")
            {
                try { prefab = Resources.Load<GameObject>("Models/MechHeavyBoss"); }
                catch (System.Exception e) { Debug.LogWarning("[BossLairView] MechHeavyBoss failed to load (Models/MechHeavyBoss): " + e.Message); }
            }
            return prefab;
        }

        // The arena scene is built once, but the band
        // follows the stage being fought: when a fight
        // starts in a different band than the standing
        // mech, rebuild the visual from that band's
        // assembly before the pose reset. All three leg
        // levels share the one Legs_Heavy_Ctrl controller,
        // so the probed state names are re-probed against
        // the new Animator and land on the same states.
        private void EnsureMechBand()
        {
            if (_mechBossGo == null) return;
            if (MechBand(_selectedBossLevel) == _mechBandBuilt) return;
            Destroy(_mechBossGo);
            _mechBossGo = null;
            _mechAnimator = null;
            _mechIdleState = null;
            _mechDeathState = null;
            _mechBandBuilt = -1;
            if (!BuildMechBossVisual())
                Debug.LogWarning("[BossLairView] Mech band rebuild found no prefab; the arena boss visual is missing for this fight.");
        }

        private bool BuildMechBossVisual()
        {
            GameObject mechPrefab = LoadMechPrefab(_selectedBossLevel);
            if (mechPrefab == null) return false;

            var mech = Instantiate(mechPrefab);
            mech.name = "MechHeavyBoss";
            mech.transform.SetParent(_aresVisual.transform, false);
            // The prefab root carries whatever placement it had in
            // the MechTest scene; the arena owns the transform, so
            // all three are set explicitly here.
            mech.transform.localPosition = Vector3.zero;
            mech.transform.localRotation = Quaternion.Euler(0f, MechBossYawDegrees, 0f);
            mech.transform.localScale = Vector3.one;
            foreach (var collider in mech.GetComponentsInChildren<Collider>())
                Destroy(collider);

            // Scale to A.R.E.S.'s fighting height so the tuned
            // fight camera and framing work unchanged, then centre
            // the model on the boss spot with its feet on the floor.
            // Every parent rotation is yaw-only, so the Y from the
            // world bounds is exact in visual space.
            var renderers = mech.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float factor = Mathf.Clamp(MechBossTargetHeight / b.size.y, 0.1f, 60f);
                    mech.transform.localScale = Vector3.one * factor;
                    b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                    var centerLocal = _aresVisual.transform.InverseTransformPoint(b.center);
                    var floorLocal = _aresVisual.transform.InverseTransformPoint(
                        new Vector3(b.center.x, b.min.y, b.center.z));
                    mech.transform.localPosition = new Vector3(
                        -centerLocal.x, -floorLocal.y, -centerLocal.z);
                }
            }

            // Animation: only the root (legs) Animator runs, with
            // root motion off — the fight code owns this model's
            // position. Every other Animator in the assembly
            // (cockpit, weapons) is disabled: their free-running
            // clips animate part roots and tear the assembly apart —
            // the MechTest lesson of 2026-11-17. The state names
            // are probed, never assumed: a name the controller does
            // not have is simply skipped. Names verified against
            // the Legs_Heavy_Ctrl graph (Patrick's screenshot,
            // 2026-11-17): the controller's DEFAULT state is
            // Run_Turn_L — a running left turn, which is why the
            // mech circled in MechTest and danced in the lair —
            // and its gameplay idle hub is Idle_Single (a plain
            // "Idle" state also exists but is disconnected and
            // unused by the graph). The fall states are Fall_Back
            // and Fall_Forward.
            _mechAnimator = mech.GetComponent<Animator>();
            if (_mechAnimator == null) _mechAnimator = mech.GetComponentInChildren<Animator>();
            foreach (var anim in mech.GetComponentsInChildren<Animator>(true))
                if (anim != _mechAnimator) anim.enabled = false;
            if (_mechAnimator != null)
            {
                _mechAnimator.applyRootMotion = false;
                EnsureMechStatesProbed();
                if (_mechIdleState != null) _mechAnimator.Play(_mechIdleState, 0, 0f);
            }
            _mechBossGo = mech;
            _mechBandBuilt = MechBand(_selectedBossLevel);
            Debug.Log("[BossLairView] MechHeavyBoss installed as the arena boss visual.");
            return true;
        }

        private static string ProbeAnimatorState(Animator anim, params string[] candidates)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return null;
            foreach (var c in candidates)
                if (!string.IsNullOrEmpty(c) && anim.HasState(0, Animator.StringToHash(c)))
                    return c;
            return null;
        }

        // The state names are probed LAZILY, not only at build.
        // HasState queries issued in the same breath as Instantiate
        // — before the Animator's state machine has evaluated its
        // first frame — can return false for states that plainly
        // exist; on 2026-11-17 the mech sat in its default
        // Run_Turn_L through whole fights while the probe had run
        // only at build (Patrick's live Animator screenshot showed
        // Run_Turn_L active mid-fight, with applyRootMotion already
        // false, proving this method ran but the probe came back
        // empty). By fight start the Animator is warm, so the
        // probe re-runs there until it lands; the build-time
        // attempt stays as a head start.
        private void EnsureMechStatesProbed()
        {
            if (_mechAnimator == null) return;
            if (_mechIdleState == null)
                _mechIdleState = ProbeAnimatorState(_mechAnimator,
                    "Idle_Single", "Idle", "idle", "legs_heavy_idle");
            if (_mechDeathState == null)
                // Fall_Forward leads: Patrick's pick 2026-11-17
                // after Fall_Back read as a rightward crumple.
                // Fall_Back stays as the fallback.
                _mechDeathState = ProbeAnimatorState(_mechAnimator,
                    "Fall_Forward", "Fall_Back",
                    "legs_heavy_fall_forward", "legs_heavy_fall_back",
                    "FallBack", "Death", "death");
        }

        // Back to idle at every fight start, so a mech left fallen
        // by a previous victory stands again for the next fight.
        private void ResetMechBossPose()
        {
            EnsureMechStatesProbed();
            if (_mechAnimator != null && _mechIdleState != null)
                _mechAnimator.Play(_mechIdleState, 0, 0f);
            else if (_mechAnimator != null)
                Debug.LogWarning("[BossLairView] MechHeavyBoss: still no idle state at fight start; the default state will play.");
        }

        private void PlayMechBossDeath()
        {
            EnsureMechStatesProbed();
            if (_mechAnimator != null && _mechDeathState != null)
                _mechAnimator.Play(_mechDeathState, 0, 0f);
        }

        private TelegraphRing MakeRing(Color color)
        {
            var go = new GameObject("TelegraphRing");
            go.transform.SetParent(_arenaRoot.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.06f, 10f);
            var ring = go.AddComponent<TelegraphRing>();
            ring.Build(color);
            return ring;
        }

        private GameObject BuildDroneTemplate()
        {
            var root = new GameObject("SubDroneTemplate");
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "DroneBody";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(1.1f, 0.7f, 1.1f);
            SetColor(body.GetComponent<Renderer>(), new Color(0.16f, 0.17f, 0.20f));
            Destroy(body.GetComponent<Collider>());
            var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = "DroneEye";
            eye.transform.SetParent(root.transform, false);
            eye.transform.localPosition = new Vector3(0f, 0f, 0.45f);
            eye.transform.localScale = Vector3.one * 0.5f;
            SetGlow(eye.GetComponent<Renderer>(), new Color(1f, 0.2f, 0.1f));
            Destroy(eye.GetComponent<Collider>());
            // Glowing under-ring (2026-11-11, with the drone
            // size-up in TurnBasedBossFight): a halo disc under
            // the body, readable from every angle — the front
            // eye alone was easy to miss.
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "DroneGlowRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.30f, 0f);
            ring.transform.localScale = new Vector3(1.5f, 0.07f, 1.5f);
            SetGlow(ring.GetComponent<Renderer>(), new Color(1f, 0.25f, 0.1f));
            Destroy(ring.GetComponent<Collider>());
            for (int i = 0; i < 2; i++)
            {
                var rotor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rotor.name = "DroneRotor";
                rotor.transform.SetParent(root.transform, false);
                rotor.transform.localPosition = new Vector3(i == 0 ? -0.55f : 0.55f, 0.42f, 0f);
                rotor.transform.localScale = new Vector3(0.7f, 0.05f, 0.7f);
                SetColor(rotor.GetComponent<Renderer>(), new Color(0.30f, 0.31f, 0.35f));
                Destroy(rotor.GetComponent<Collider>());
            }
            var collider = root.AddComponent<SphereCollider>();
            collider.radius = 0.9f;
            return root;
        }

        // Mini-walker escort visual (Patrick's pick, 2026-11-17):
        // when his assembled MechMiniWalker prefab (Legs_Heavy
        // lvl1 + Cockpit_Heavy, nothing else) is installed at
        // Resources/Models/MechMiniWalker — a paid pack, local-
        // only like MechHeavyBoss — the turn-based fight's sub-
        // drones wear it instead of the primitive template: the
        // same swap pattern as the boss. The realtime mode keeps
        // the primitive template (its drones orbit the boss at
        // height; walkers must stay grounded). Returns null
        // without the prefab, and the fight then uses the
        // primitive template exactly as before.
        private GameObject BuildWalkerDroneTemplate()
        {
            GameObject walkerPrefab = null;
            try { walkerPrefab = Resources.Load<GameObject>("Models/MechMiniWalker"); }
            catch (System.Exception e) { Debug.LogWarning("[BossLairView] MechMiniWalker failed to load (Models/MechMiniWalker): " + e.Message); }
            if (walkerPrefab == null) return null;

            var root = new GameObject("SubDroneTemplateWalker");
            var wrapper = new GameObject("WalkerFacing");
            wrapper.transform.SetParent(root.transform, false);
            var walker = Instantiate(walkerPrefab);
            walker.name = "MechMiniWalker";
            walker.transform.SetParent(wrapper.transform, false);
            // The saved prefab carries its scratch-scene placement;
            // zero it BEFORE measuring bounds, or the centring
            // offset below subtracts that placement a second time
            // and parks the visual ~20 units off the clone origin
            // (the 2026-11-17 invisible-adds bug — the boss build
            // zeroes first for exactly this reason). Facing: the
            // instance carries NO yaw. The boss's chain is root
            // 180 x AresVisual wrapper -90 x mech instance +90 =
            // 180 net; the walker clone's root already carries
            // the 180 (the fight summons it in the boss root's
            // frame), so the instance must add nothing — copying
            // the boss instance's +90 without its wrapper's -90
            // left the escorts exactly 90 degrees side-on
            // (Patrick's checks, 2026-11-17; the -90 wrapper term
            // was the missing piece, found in BuildArenaScene).
            // Zeroing the rotation also keeps any scratch-scene
            // posing on the variant out of the fight.
            walker.transform.localPosition = Vector3.zero;
            walker.transform.localScale = Vector3.one;
            walker.transform.localRotation = Quaternion.identity;
            foreach (var collider in walker.GetComponentsInChildren<Collider>())
                Destroy(collider);

            // Normalize to a fixed template height (see
            // WalkerDroneTargetHeight), feet on the template
            // origin and centred over it, so the fight's ground
            // placement and offsets stay honest. Bounds are read
            // in wrapper space (the wrapper is identity at the
            // origin here), which is the same frame the centring
            // offset is applied in, so the instance's facing yaw
            // does not disturb the math.
            var renderers = walker.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float factor = Mathf.Clamp(WalkerDroneTargetHeight / b.size.y, 0.05f, 20f);
                    walker.transform.localScale = Vector3.one * factor;
                    walker.transform.localPosition = new Vector3(
                        -b.center.x * factor, -b.min.y * factor, -b.center.z * factor);
                }
            }
            // Animation, same treatment as the boss: only the
            // legs Animator runs, root motion off (the fight owns
            // the position); any other Animator in the assembly
            // is disabled before its clips can move a part root.
            // The idle itself is played per-clone by the fight,
            // lazily — a probe in the same breath as Instantiate
            // can come back empty (the 2026-11-17 boss lesson).
            var legsAnimator = walker.GetComponent<Animator>();
            if (legsAnimator == null) legsAnimator = walker.GetComponentInChildren<Animator>();
            foreach (var anim in walker.GetComponentsInChildren<Animator>(true))
                if (anim != legsAnimator) anim.enabled = false;
            if (legsAnimator != null) legsAnimator.applyRootMotion = false;

            // Crimson livery: instance every material on the
            // template (renderer.materials instances them — the
            // shared pack assets, and so the boss's own colours,
            // are never touched) and multiply in the tint. The
            // fight's clones share these instanced materials, so
            // the treatment is applied once, here.
            foreach (var tintRenderer in walker.GetComponentsInChildren<Renderer>())
            {
                var mats = tintRenderer.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null) continue;
                    if (mat.HasProperty("_BaseColor"))
                        mat.SetColor("_BaseColor", mat.GetColor("_BaseColor") * WalkerTintBase);
                    else if (mat.HasProperty("_Color"))
                        mat.SetColor("_Color", mat.GetColor("_Color") * WalkerTintBase);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.SetColor("_EmissionColor", mat.GetColor("_EmissionColor") * WalkerTintEmission);
                        mat.EnableKeyword("_EMISSION");
                    }
                }
                tintRenderer.materials = mats;
            }

            // Root collider, sized for the taller walker (the
            // primitive template's was r 0.9 at its centre).
            var rootCollider = root.AddComponent<SphereCollider>();
            rootCollider.radius = 1.6f;
            rootCollider.center = new Vector3(0f, 1.8f, 0f);
            Debug.Log("[BossLairView] MechMiniWalker installed as the turn-fight drone visual.");
            return root;
        }

        // SetColor + a matching emissive, so the part glows under
        // the project's Bloom (threshold 0.9).
        private static void SetGlow(Renderer renderer, Color color)
        {
            SetColor(renderer, color);
            if (renderer != null && renderer.material != null)
            {
                renderer.material.SetColor("_EmissionColor", color * 2.5f);
                renderer.material.EnableKeyword("_EMISSION");
            }
        }

        // Show the scene for the selected level's fight mode: cave
        // close-up (turn-based) or lava tube arena (real-time),
        // with the matching camera framing and — for the arena —
        // the lair lighting/fog (restored on the way back, so the
        // base and map keep their own look).
        private void PresentSceneForMode()
        {
            bool realtime = UseRealtime();
            if (_caveRoot != null) _caveRoot.SetActive(!realtime);
            if (_arenaRoot != null) _arenaRoot.SetActive(realtime);
            var cam = Camera.main;
            if (cam != null)
            {
                if (realtime)
                {
                    // INSIDE the tube: the arena is an enclosed set
                    // (walls r~29.5, ceiling ~27 in v3), so the camera
                    // sits within it — south end, above the heroes,
                    // looking down the tube toward the boss. HARD
                    // RULE: the camera must stay INSIDE the wall ring
                    // (r < ~28) — the first 2x framing put it at
                    // z -32, inside the south wall itself, and the
                    // fight view was solid rock (Patrick, 2026-11-11).
                    if (_selectMode)
                    {
                        // Selection framing: a touch higher than
                        // the standard arena framing, so the boss
                        // and the staged heroes read in the band
                        // above the selection panel (2026-11-13).
                        cam.transform.position = new Vector3(500f, 15f, -36f);
                        cam.transform.LookAt(new Vector3(500f, 12.5f, 5f));
                        // Cavernous pass (2026-12-04): the lair
                        // runs at FOV 72 (base camera is 60) so
                        // the chamber opens up; Hide() restores
                        // 60 on the way out.
                        cam.fieldOfView = 72f;
                    }
                    else
                    {
                        cam.transform.position = new Vector3(500f, 14f, -34f);
                        cam.transform.LookAt(new Vector3(500f, 11.5f, 6f));
                    }
                }
                else
                {
                    cam.transform.position = new Vector3(498f, 7f, -16f);
                    cam.transform.LookAt(new Vector3(500f, 0.8f, 0f));
                }
            }
            if (_ambience != null)
            {
                if (realtime) _ambience.ApplyEnvironment();
                else _ambience.ReleaseEnvironment();
            }
        }

        private void AddRock(Vector3 pos, Vector3 size)
        {
            var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rock.name = "LairRock";
            rock.transform.SetParent(_caveRoot.transform, false);
            rock.transform.localPosition = pos;
            rock.transform.localScale = size;
            SetColor(rock.GetComponent<Renderer>(), new Color(0.16f, 0.16f, 0.19f));
            Destroy(rock.GetComponent<Collider>());
        }

        // Explicit URP Lit material (same pattern as BaseView's
        // SetPrimitiveColor / the march marker): a runtime primitive's
        // default material renders magenta on the phone.
        private static void SetColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
            {
                var material = new Material(shader);
                material.color = color;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                renderer.material = material;
            }
            else
            {
                renderer.material.color = color;
            }
        }

        private void BuildUI(Canvas canvas)
        {
            var safe = SafeArea.Get(canvas);
            // Enter-screen backdrop (Patrick 2026-11-30,
            // option A): a styled painting of the mech in
            // his lair behind the picker, replacing the flat
            // dark surround. Select mode only — fights use
            // the 3D scene. Missing texture = no backdrop
            // (the panels keep their flat opaque look).
            var backdropTex = Resources.Load<Texture2D>("Textures/LairBackdrop");
            if (backdropTex != null)
            {
                _backdropGo = new GameObject("LairBackdrop");
                _backdropGo.transform.SetParent(canvas.gameObject.transform, false);
                var bdRt = _backdropGo.AddComponent<RectTransform>();
                bdRt.anchorMin = Vector2.zero;
                bdRt.anchorMax = Vector2.one;
                bdRt.offsetMin = Vector2.zero;
                bdRt.offsetMax = Vector2.zero;
                var bdImg = _backdropGo.AddComponent<RawImage>();
                bdImg.texture = backdropTex;
                bdImg.color = new Color(0.72f, 0.72f, 0.72f, 1f);
                bdImg.raycastTarget = false;
                var fitter = _backdropGo.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = (float)backdropTex.width / backdropTex.height;
                _backdropGo.SetActive(false);
            }
            // The root is a TRANSPARENT container (no opaque background):
            // the 3D lair scene (robot + heroes) shows through the middle
            // of the screen. The header (title/boss info/energy) sits at
            // the top and the hero picker + buttons at the bottom; only
            // those two bands are opaque, so the middle stays open.
            _root = new GameObject("BossLairRoot");
            _root.transform.SetParent(canvas.gameObject.transform, false);
            var rootRt = _root.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0, 0);
            rootRt.anchorMax = new Vector2(1, 0);
            rootRt.offsetMin = new Vector2(20, 200 + safe.Bottom);
            rootRt.offsetMax = new Vector2(-20, 920 - safe.Top);

            // Header band (top ~20%): title (with the boss-level
            // selector), boss info, energy. Opaque dark so the text
            // reads over the 3D scene. The < and > buttons pick any
            // unlocked boss level (1 to the highest unlocked).
            _headerGo = UIHelpers.Panel(_root, "Header", UIHelpers.Hex("#0D1420"),
                new Vector2(0, 0.80f), new Vector2(1, 1f), Vector2.zero, Vector2.zero);
            // With the backdrop installed the bands go
            // translucent so the art reads as the screen's
            // background; without it they stay opaque.
            if (_backdropGo != null)
                _headerGo.GetComponent<Image>().color = new Color(0.051f, 0.078f, 0.125f, 0.80f);
            _titleText = UIHelpers.LabelInRect(_headerGo, "Title", "MORBIUS 3 LAIR", 36, Color.white,
                new Rect(0.12f, 0.62f, 0.88f, 0.98f), TextAnchor.MiddleCenter);
            _prevLevelButton = UIHelpers.Button(_headerGo, "PrevLevelBtn", "<", 30,
                UIHelpers.Hex("#1A2436"), Color.white);
            var prevRt = _prevLevelButton.GetComponent<RectTransform>();
            // Level arrows hug the centred title
            // (Patrick 2026-11-30) instead of sitting at
            // the screen edges.
            prevRt.anchorMin = new Vector2(0.27f, 0.62f);
            prevRt.anchorMax = new Vector2(0.33f, 0.98f);
            prevRt.offsetMin = Vector2.zero;
            prevRt.offsetMax = Vector2.zero;
            _prevLevelButton.onClick.AddListener(() => ChangeBossLevel(-1));
            _nextLevelButton = UIHelpers.Button(_headerGo, "NextLevelBtn", ">", 30,
                UIHelpers.Hex("#1A2436"), Color.white);
            var nextRt = _nextLevelButton.GetComponent<RectTransform>();
            nextRt.anchorMin = new Vector2(0.67f, 0.62f);
            nextRt.anchorMax = new Vector2(0.73f, 0.98f);
            nextRt.offsetMin = Vector2.zero;
            nextRt.offsetMax = Vector2.zero;
            _nextLevelButton.onClick.AddListener(() => ChangeBossLevel(1));
            _bossInfoText = UIHelpers.LabelInRect(_headerGo, "BossInfo", "", 24, UIHelpers.Hex("#FFD166"),
                new Rect(0.04f, 0.30f, 0.96f, 0.62f), TextAnchor.MiddleCenter);
            _energyText = UIHelpers.LabelInRect(_headerGo, "Energy", "", 22, UIHelpers.Hex("#C0C8D0"),
                new Rect(0.04f, 0.02f, 0.96f, 0.30f), TextAnchor.MiddleCenter);

            // Bottom band (bottom ~45%): result text, hero picker, and
            // the Fight / Back buttons. Opaque dark; the 3D scene shows
            // in the open middle band above this.
            _bottomGo = UIHelpers.Panel(_root, "BottomPanel", UIHelpers.Hex("#0D1420"),
                new Vector2(0, 0f), new Vector2(1, 0.45f), Vector2.zero, Vector2.zero);
            if (_backdropGo != null)
                _bottomGo.GetComponent<Image>().color = new Color(0.051f, 0.078f, 0.125f, 0.82f);
            _bottomRt = _bottomGo.GetComponent<RectTransform>();
            _resultText = UIHelpers.LabelInRect(_bottomGo, "Result", "", 30, Color.white,
                new Rect(0.04f, 0.64f, 0.96f, 0.88f), TextAnchor.UpperCenter);
            // The full result (outcome + reward + XP pool + a
            // line per hero) runs ~10 lines — more than the
            // rect fits at full size, which clipped the XP
            // lines (spotted 2026-11-10). Best-fit shrinks as
            // needed; the outcome line itself is emphasised
            // separately (see EmphasizeOutcome).
            _resultText.resizeTextForBestFit = true;
            _resultText.resizeTextMinSize = 14;
            _resultText.resizeTextMaxSize = 30;
            // Victory gear row (Patrick 2026-11-30): the
            // dropped piece, shown with its icon under the
            // result text so the text block itself stays
            // as lean as a defeat's. Hidden unless a
            // victory just dropped gear.
            _resultGearRow = new GameObject("ResultGearRow");
            _resultGearRow.transform.SetParent(_bottomGo.transform, false);
            var gearRowRt = _resultGearRow.AddComponent<RectTransform>();
            gearRowRt.anchorMin = new Vector2(0.30f, 0.645f);
            gearRowRt.anchorMax = new Vector2(0.70f, 0.70f);
            gearRowRt.offsetMin = Vector2.zero;
            gearRowRt.offsetMax = Vector2.zero;
            _resultGearIcon = AddRawImageInRect(_resultGearRow, "GearIcon", new Rect(0.335f, 0.06f, 0.415f, 0.94f));
            _resultGearIcon.raycastTarget = false;
            _resultGearText = UIHelpers.LabelInRect(_resultGearRow, "GearText", "", 20, UIHelpers.Hex("#FFD166"),
                new Rect(0.43f, 0f, 0.98f, 1f), TextAnchor.MiddleLeft);
            _resultGearText.raycastTarget = false;
            _resultGearRow.SetActive(false);
            BuildHeroRowsScroll(_bottomGo);
            BuildTeamSlots(_bottomGo);
            _fightButton = UIHelpers.Button(_bottomGo, "FightButton", "FIGHT", 28,
                UIHelpers.Hex("#B71C1C"), Color.white);
            var fightRt = _fightButton.GetComponent<RectTransform>();
            // Text-hugging pair, centred under the team
            // slots (Patrick 2026-12-10): both buttons the
            // width of the "Back to Map" label plus padding
            // (240 units), anchored on the slots' centre
            // line (panel x 0.65 = slots span 0.32-0.98)
            // with a 20-unit gap between them.
            fightRt.anchorMin = new Vector2(0.65f, 0.02f);
            fightRt.anchorMax = new Vector2(0.65f, 0.14f);
            fightRt.offsetMin = new Vector2(-250f, 0f);
            fightRt.offsetMax = new Vector2(-10f, 0f);
            _fightButton.onClick.AddListener(OnFightClicked);

            _closeButton = UIHelpers.Button(_bottomGo, "CloseButton", "Back to Map", 28,
                UIHelpers.Hex("#1A2436"), Color.white);
            var closeRt = _closeButton.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.65f, 0.02f);
            closeRt.anchorMax = new Vector2(0.65f, 0.14f);
            closeRt.offsetMin = new Vector2(10f, 0f);
            closeRt.offsetMax = new Vector2(250f, 0f);
            _closeButton.onClick.AddListener(() => OnCloseClicked?.Invoke());

            // Boss Strategy (Patrick 2026-12-07): the
            // fight lesson lives on a page off the lair
            // door, not in a spoken briefing — the button
            // sits in the free strip right of Back to Map
            // and is there on every visit. Tour 3's last
            // beat points here and ends when the page is
            // opened.
            // Boss Guide button (Patrick 2026-12-07): a
            // book icon over the words, like the bottom-
            // nav tabs. The icon texture is a local
            // asset; without it the button falls back
            // to plain text.
            _strategyButton = UIHelpers.Button(_bottomGo, "BossGuideButton", "", 20,
                UIHelpers.Hex("#1D4E79"), Color.white);
            var stratRt = _strategyButton.GetComponent<RectTransform>();
            // Above the fourth team slot (Patrick
            // 2026-12-07), shrunk to hug the book icon
            // and the words, and set down from the top
            // (his pass on the first placement: too
            // much blue, too high). Centred over slot
            // 4's column (panel x 0.825-0.98).
            stratRt.anchorMin = new Vector2(0.846f, 0.73f);
            stratRt.anchorMax = new Vector2(0.934f, 0.95f);
            stratRt.offsetMin = Vector2.zero;
            stratRt.offsetMax = Vector2.zero;
            _strategyButton.onClick.AddListener(OpenStrategyPage);
            var guideTex = Resources.Load<Texture2D>("Textures/BossGuideIcon");
            if (guideTex != null)
            {
                var guideIcon = AddRawImageInRect(_strategyButton.gameObject, "GuideIcon",
                    new Rect(0.316f, 0.40f, 0.684f, 0.98f));
                guideIcon.texture = guideTex;
                guideIcon.raycastTarget = false;
                var guideLabel = UIHelpers.LabelInRect(_strategyButton.gameObject, "GuideLabel",
                    "BOSS GUIDE", 19, Color.white,
                    new Rect(0.01f, 0.02f, 0.99f, 0.38f), TextAnchor.MiddleCenter);
                guideLabel.raycastTarget = false;
            }
            else
            {
                var btnText = _strategyButton.GetComponentInChildren<Text>();
                if (btnText != null) btnText.text = "BOSS GUIDE";
            }
            BuildStrategyPage();
            BuildResultScreen();

            // DEV kit toggle (Patrick 2026-11-30): equips
            // the picked team with the calibrated template
            // for the selected level (see DevKit). Sits in
            // the free strip left of the FIGHT button.
            // Release-gated (2026-12-01): never built in a
            // release build.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _devKitButton = UIHelpers.Button(_bottomGo, "DevKitButton", "", 16,
                UIHelpers.Hex("#1A2436"), Color.white);
            var devKitRt = _devKitButton.GetComponent<RectTransform>();
            devKitRt.anchorMin = new Vector2(0.02f, 0.02f);
            devKitRt.anchorMax = new Vector2(0.20f, 0.14f);
            devKitRt.offsetMin = Vector2.zero;
            devKitRt.offsetMax = Vector2.zero;
            _devKitButton.onClick.AddListener(OnDevKitClicked);
#endif

            BuildFightHud();
            BuildTurnUi();
        }

        private void BuildHeroRowsScroll(GameObject parent)
        {
            var scrollGo = new GameObject("HeroRowsScroll");
            scrollGo.transform.SetParent(parent.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            // Content pushed toward the bottom of the
            // screen (Patrick 2026-12-01): the rail, team
            // slots, result text and gear row all sit
            // 0.10 lower than the original layout.
            scrollRt.anchorMin = new Vector2(0.02f, 0.06f);
            scrollRt.anchorMax = new Vector2(0.30f, 0.62f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            var scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = _backdropGo != null
                ? new Color(0.059f, 0.090f, 0.141f, 0.45f)
                : UIHelpers.Hex("#0F1724");
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _heroScroll = scroll;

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

            _heroRowsContent = new GameObject("Content");
            _heroRowsContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _heroRowsContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            // VerticalLayoutGroup (same as Army/SquadPicker): stacks the
            // hero rows vertically and forces them to the content width.
            // Without it the rows all overlap at the same spot and clip.
            var layout = _heroRowsContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.padding = new RectOffset(10, 10, 10, 10);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _heroRowsContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            scroll.content = contentRt;
        }

        // Team picker, Option A (Patrick 2026-11-30): the
        // roster is the narrow scroll rail on the left of the
        // bottom panel (BuildHeroRowsScroll's anchors); the
        // picked team shows as portrait slots here, right of
        // the rail. Tap a roster card to add, tap a filled
        // slot (or the card again) to remove, or drag a card
        // onto a slot. The pick is remembered
        // (GameState.LairTeamHeroIds) and restored on open.
        private void BuildTeamSlots(GameObject parent)
        {
            _teamSlotsGo = new GameObject("TeamSlots");
            _teamSlotsGo.transform.SetParent(parent.transform, false);
            var rootRt = _teamSlotsGo.AddComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.32f, 0.06f);
            rootRt.anchorMax = new Vector2(0.98f, 0.62f);
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            var title = UIHelpers.LabelInRect(_teamSlotsGo, "TeamTitle", "FIGHT TEAM", 20, UIHelpers.Hex("#9FB6CC"),
                new Rect(0f, 0.88f, 1f, 1f), TextAnchor.MiddleLeft);
            title.raycastTarget = false;
            // Hint rides on the title line, right of
            // "FIGHT TEAM" (Patrick 2026-12-10): at the
            // bottom of the slots block it hid behind the
            // FIGHT / Back to Map buttons.
            var hint = UIHelpers.LabelInRect(_teamSlotsGo, "TeamHint",
                "Tap a hero to add — tap a filled slot to remove. Your team is remembered for next time.", 17, UIHelpers.Hex("#7E97AD"),
                new Rect(0.13f, 0.88f, 1f, 1f), TextAnchor.MiddleLeft);
            hint.raycastTarget = false;
            for (int i = 0; i < 4; i++)
            {
                int slotIndex = i;
                float x0 = i * 0.255f;
                var slotGo = new GameObject("TeamSlot" + (i + 1));
                slotGo.transform.SetParent(_teamSlotsGo.transform, false);
                var slotRt = slotGo.AddComponent<RectTransform>();
                slotRt.anchorMin = new Vector2(x0, 0.16f);
                slotRt.anchorMax = new Vector2(x0 + 0.235f, 0.86f);
                slotRt.offsetMin = Vector2.zero;
                slotRt.offsetMax = Vector2.zero;
                var bg = slotGo.AddComponent<Image>();
                // Translucent fill + a very thin border
                // (Patrick 2026-11-30): the backdrop art
                // shows through the slots; four 2px strips
                // frame them. (An Outline component was
                // tried first — on a solid quad its offset
                // copies paint the whole slot teal.)
                bg.color = new Color(0.051f, 0.094f, 0.188f, 0.30f);
                var frameStrips = new Image[4];
                var stripRects = new[]
                {
                    new Rect(0f, 1f, 1f, 1f), // top (handled below via offsets)
                    new Rect(0f, 0f, 1f, 0f),
                    new Rect(0f, 0f, 0f, 1f),
                    new Rect(1f, 0f, 1f, 1f),
                };
                for (int s = 0; s < 4; s++)
                {
                    var stripGo = new GameObject("FrameStrip" + s);
                    stripGo.transform.SetParent(slotGo.transform, false);
                    var stripRt = stripGo.AddComponent<RectTransform>();
                    var r = stripRects[s];
                    stripRt.anchorMin = new Vector2(r.x, r.y);
                    stripRt.anchorMax = new Vector2(r.width, r.height);
                    // 2px thick, hugging the slot's edge.
                    if (s == 0) { stripRt.offsetMin = new Vector2(0f, -2f); stripRt.offsetMax = Vector2.zero; }
                    else if (s == 1) { stripRt.offsetMin = Vector2.zero; stripRt.offsetMax = new Vector2(0f, 2f); }
                    else if (s == 2) { stripRt.offsetMin = Vector2.zero; stripRt.offsetMax = new Vector2(2f, 0f); }
                    else { stripRt.offsetMin = new Vector2(-2f, 0f); stripRt.offsetMax = Vector2.zero; }
                    var stripImg = stripGo.AddComponent<Image>();
                    stripImg.color = new Color(0.18f, 0.35f, 0.52f, 0.85f);
                    stripImg.raycastTarget = false;
                    frameStrips[s] = stripImg;
                }
                var btn = slotGo.AddComponent<Button>();
                btn.targetGraphic = bg;
                var portrait = AddRawImageInRect(slotGo, "Portrait", new Rect(0.28f, 0.46f, 0.72f, 0.94f));
                portrait.raycastTarget = false;
                var nameText = UIHelpers.LabelInRect(slotGo, "Name", "", 19, Color.white,
                    new Rect(0.02f, 0.22f, 0.98f, 0.44f), TextAnchor.MiddleCenter);
                nameText.raycastTarget = false;
                var subText = UIHelpers.LabelInRect(slotGo, "Sub", "", 16, UIHelpers.Hex("#9FB6CC"),
                    new Rect(0.02f, 0.02f, 0.98f, 0.22f), TextAnchor.MiddleCenter);
                subText.raycastTarget = false;
                var slot = new TeamSlot { Root = slotGo, BgImage = bg, Portrait = portrait, NameText = nameText, SubText = subText, Button = btn, FrameStrips = frameStrips };
                btn.onClick.AddListener(() => OnSlotClicked(slotIndex));
                _teamSlots.Add(slot);
            }
        }

        private static RawImage AddRawImageInRect(GameObject parent, string name, Rect rect)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(rect.x, rect.y);
            rt.anchorMax = new Vector2(rect.width, rect.height);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<RawImage>();
        }

        private static void SetSlotFrame(TeamSlot slot, Color color)
        {
            if (slot.FrameStrips == null) return;
            foreach (var strip in slot.FrameStrips)
            {
                if (strip != null) strip.color = color;
            }
        }

        private void RefreshTeamSlots()
        {
            if (_teamSlots.Count == 0) return;
            int cap = TeamCap;
            for (int i = 0; i < _teamSlots.Count; i++)
            {
                var slot = _teamSlots[i];
                if (slot.Root == null) continue;
                if (i >= cap)
                {
                    slot.BgImage.color = new Color(0.039f, 0.075f, 0.133f, 0.30f);
                    SetSlotFrame(slot, new Color(0.14f, 0.20f, 0.29f, 0.8f));
                    slot.Portrait.texture = null;
                    slot.Portrait.color = new Color(1f, 1f, 1f, 0f);
                    slot.NameText.text = "LOCKED";
                    slot.SubText.text = "Opens at Lv 10";
                    continue;
                }
                bool filled = false;
                if (i < _selectedHeroIndices.Count && _controller != null && _controller.State != null)
                {
                    var heroes = _controller.State.Heroes;
                    int heroIndex = _selectedHeroIndices[i];
                    var hero = heroes != null && heroIndex >= 0 && heroIndex < heroes.Count ? heroes[heroIndex] : null;
                    var def = hero != null ? _controller.UnitDefinitions.Find(u => u.Id == hero.Id) : null;
                    if (hero != null && def != null)
                    {
                        filled = true;
                        slot.BgImage.color = new Color(0.070f, 0.192f, 0.290f, 0.38f);
                        SetSlotFrame(slot, new Color(0.216f, 0.784f, 0.851f, 0.95f));
                        var tex = HeroPortraitTexture(hero.Id);
                        slot.Portrait.texture = tex;
                        slot.Portrait.color = tex != null ? Color.white : HeroColorFor(hero.Id);
                        slot.NameText.text = def.DisplayName;
                        slot.SubText.text = "Lv " + hero.Level;
                    }
                }
                if (!filled)
                {
                    slot.BgImage.color = new Color(0.051f, 0.094f, 0.188f, 0.30f);
                    SetSlotFrame(slot, new Color(0.18f, 0.35f, 0.52f, 0.85f));
                    slot.Portrait.texture = null;
                    slot.Portrait.color = new Color(1f, 1f, 1f, 0f);
                    slot.NameText.text = "EMPTY SLOT";
                    slot.SubText.text = "tap a hero to fill";
                }
            }
        }

        private void OnSlotClicked(int slotIndex)
        {
            if (_fighting) return;
            if (slotIndex < 0 || slotIndex >= _selectedHeroIndices.Count) return;
            _selectedHeroIndices.RemoveAt(slotIndex);
            AfterSelectionChanged();
        }

        private void OnHeroCardClicked(HeroRow row)
        {
            // A drag that just ended over the card also
            // raises a click — swallow that one.
            if (_dragJustEnded)
            {
                _dragJustEnded = false;
                return;
            }
            OnHeroToggle(row);
        }

        private void OnHeroDropAttempt(int heroIndex, Vector2 screenPos, Camera cam)
        {
            if (_fighting) return;
            if (_selectedHeroIndices.Contains(heroIndex)) return;
            if (_selectedHeroIndices.Count >= TeamCap) return;
            foreach (var slot in _teamSlots)
            {
                if (slot.Root == null) continue;
                var rt = slot.Root.GetComponent<RectTransform>();
                if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam))
                {
                    _selectedHeroIndices.Add(heroIndex);
                    AfterSelectionChanged();
                    return;
                }
            }
        }

        private void AfterSelectionChanged()
        {
            PersistTeam();
            UpdateRowHighlights();
            RefreshHeroFigures();
            RefreshFightButton();
        }

        // Remember the current pick (hero ids, in slot
        // order) so the next visit opens with it.
        private void PersistTeam()
        {
            if (_controller == null || _controller.State == null) return;
            var heroes = _controller.State.Heroes;
            var ids = _controller.State.LairTeamHeroIds;
            if (heroes == null || ids == null) return;
            ids.Clear();
            foreach (int idx in _selectedHeroIndices)
            {
                if (idx >= 0 && idx < heroes.Count && heroes[idx] != null)
                    ids.Add((int)heroes[idx].Id);
            }
            _controller.SaveGame();
        }

        // Restore the remembered pick (filtered to heroes
        // still recruited, capped at this level's team cap).
        private void LoadRememberedTeam()
        {
            _selectedHeroIndices.Clear();
            if (_controller == null || _controller.State == null) return;
            var heroes = _controller.State.Heroes;
            var saved = _controller.State.LairTeamHeroIds;
            if (heroes == null || saved == null) return;
            foreach (int id in saved)
            {
                if (_selectedHeroIndices.Count >= TeamCap) break;
                for (int i = 0; i < heroes.Count; i++)
                {
                    if (heroes[i] != null && (int)heroes[i].Id == id && !_selectedHeroIndices.Contains(i))
                    {
                        _selectedHeroIndices.Add(i);
                        break;
                    }
                }
            }
        }

        public void Show()
        {
            _visible = true;
            _fighting = false;
            _selectedHeroIndices.Clear();
            _resultText.text = "";
            SetResultGear(null);
            // Open on the last victory stage (Patrick
            // 2026-11-30) — the player steps forward to
            // the frontier with > when they're ready.
            _selectedBossLevel = LastVictoryBossLevel();
            _root.SetActive(true);
            SuppressNav(true);
            // Hero selection is menu-only: the 3D scene stays
            // hidden until the fight starts (Patrick 2026-11-13 —
            // "we shouldn't be seeing this boss, since we are
            // just picking the boss level at this point").
            SetSelectMode(true);
            // A fresh open always shows the header + bottom panel (they
            // are hidden during a fight — see OnFightClicked).
            if (_headerGo != null) _headerGo.SetActive(true);
            if (_bottomGo != null) _bottomGo.SetActive(true);
            LoadRememberedTeam();
            RefreshHeroRows();
            RefreshHeroFigures();
            RefreshBossInfo();
            // Camera + scene set for the selected level's mode
            // (cave close-up or lava tube arena).
            PresentSceneForMode();
            // The enter-screen mech idles. The probe + Play happen
            // here, at Show time, when its Animator has long since
            // warmed up — build-time probes can miss states (the
            // Run_Turn_L dance lesson, 2026-11-17).
            if (!_displayIdlePlayed && _displayMechAnimator != null)
            {
                var idle = ProbeAnimatorState(_displayMechAnimator, "Idle_Single", "Idle", "idle");
                if (idle != null)
                {
                    _displayMechAnimator.Play(idle, 0, 0f);
                    _displayIdlePlayed = true;
                }
            }
        }

        public void Hide()
        {
            _visible = false;
            // Leaving mid-fight abandons the fight (energy already
            // spent is not refunded — same as a defeat).
            if (_realtimeActive) EndRealtimeFightImmediate();
            if (_turnActive) EndTurnFightImmediate();
            if (_ambience != null) _ambience.ReleaseEnvironment();
            if (_sceneRoot != null) _sceneRoot.SetActive(false);
            if (_backdropGo != null) _backdropGo.SetActive(false);
            if (_root != null) _root.SetActive(false);
            // The lair widens the camera to FOV 72 (cavernous
            // pass, 2026-12-04); hand the base 60 back so the
            // widening never leaks into the base or the map.
            var mainCam = Camera.main;
            if (mainCam != null) mainCam.fieldOfView = 60f;
            SuppressNav(false);
        }

        // Bottom-nav suppression for the whole lair visit
        // (Patrick 2026-11-24: the base's bottom bar should not
        // show on this view at all — previously only the fight
        // itself suppressed it, so the enter screen showed the
        // bar). Resolves the nav view lazily, like SetFightChrome
        // always did.
        private void SuppressNav(bool suppressed)
        {
            if (_bottomNav == null)
            {
                var navHost = GameObject.Find("BottomNavView");
                if (navHost != null) _bottomNav = navHost.GetComponent<BottomNavView>();
            }
            if (_bottomNav != null) _bottomNav.SetSuppressed(suppressed);
        }

        // Hero selection mode: while the player is picking the
        // boss level and heroes, the 3D lair scene is HIDDEN and
        // the bottom panel expands to 0.80 so all hero rows show
        // without scrolling — picking is a menu, and the boss
        // only appears when the fight starts (the 2026-11-10
        // design, restored 2026-11-13 at Patrick's direction
        // after the follow-up pass's visible-scene experiment:
        // "we shouldn't be seeing this boss, since we are just
        // picking the boss level at this point"). Leaving select
        // mode (fight start) shows the scene again and returns
        // the panel to its normal size. Hide() also turns the
        // scene root off when the view closes entirely.
        private void SetSelectMode(bool select)
        {
            _selectMode = select;
            if (_backdropGo != null) _backdropGo.SetActive(select);
            if (_sceneRoot != null) _sceneRoot.SetActive(!select);
            if (_bottomRt != null)
            {
                _bottomRt.anchorMax = select ? new Vector2(1, 0.80f) : new Vector2(1, 0.45f);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // DEV kit toggle: equip the calibrated template
        // for the currently selected level, or clear it.
        // The TopBar name code updates via NotifyChanged.
        private void OnDevKitClicked()
        {
            DevKitStage = DevKitStage > 0 ? 0 : _selectedBossLevel;
            RefreshDevKitButton();
            if (_controller != null) _controller.NotifyChanged();
        }

        private void RefreshDevKitButton()
        {
            if (_devKitButton == null) return;
            bool on = DevKitStage > 0;
            var label = _devKitButton.GetComponentInChildren<Text>();
            if (label != null)
                label.text = on ? $"DEV KIT {DevKitStage}: ON" : $"DEV KIT FOR LV {_selectedBossLevel}";
            var img = _devKitButton.GetComponent<Image>();
            if (img != null) img.color = on ? UIHelpers.Hex("#8A6D1F") : UIHelpers.Hex("#1A2436");
        }
#endif

        // The gear bonuses a hero fights with in the turn
        // fight: the real gear total, except while a DEV
        // kit is active (Editor / development builds only),
        // when the kit's calibrated template replaces it.
        private GearBonuses BonusesForHero(UnitId id)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DevKitStage > 0) return DevKit.For(DevKitStage, id);
#endif
            return _controller.Gear != null
                ? _controller.Gear.TotalBonuses((int)id)
                : GearBonuses.None;
        }

        private void RefreshBossInfo()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RefreshDevKitButton();
#endif
            var boss = BossEncounter();
            if (boss == null)
            {
                _bossInfoText.text = "Boss encounter not found.";
                _energyText.text = "";
                return;
            }
            int highest = HighestUnlockedBossLevel();
            bool turnBased = UseTurnBased();
            _titleText.text = turnBased
                ? $"{EncounterCatalog.BossName} — LEVEL {_selectedBossLevel}"
                : $"{EncounterCatalog.BossName} — LEVEL {_selectedBossLevel}";
            if (turnBased && boss.Spawns.Count > 0)
            {
                // The numbers the turn fight actually uses:
                // ladder stats x the Nexus scale, no real-time
                // inflation (the header still showed the dormant
                // real-time x8 HP until 2026-11-10).
                float scale = BossScale(_controller.State.NexusLevel, boss.RequiredNexusLevel);
                int hp = Mathf.RoundToInt(boss.Spawns[0].Health * scale);
                int atk = Mathf.RoundToInt(boss.Spawns[0].Attack * scale);
                int def = Mathf.RoundToInt(boss.Spawns[0].Defense * scale);
                _bossInfoText.text = $"HP {hp}  ATK {atk}  DEF {def}  •  Reward {boss.Reward.Biomass}B {boss.Reward.Alloy}A {boss.Reward.Helium3}H  •  {boss.XpPool} XP";
            }
            else
            {
                _bossInfoText.text = $"HP {(boss.Spawns.Count > 0 ? boss.Spawns[0].Health : 0)}  ATK {(boss.Spawns.Count > 0 ? boss.Spawns[0].Attack : 0)}  DEF {(boss.Spawns.Count > 0 ? boss.Spawns[0].Defense : 0)}  •  Reward {boss.Reward.Biomass}B {boss.Reward.Alloy}A {boss.Reward.Helium3}H  •  {boss.XpPool} XP";
            }
            bool energyShort = _controller.State.TotalEnergy < boss.EnergyCost;
            _energyText.text = $"Energy: {_controller.State.TotalEnergy} / {boss.EnergyCost}  •  Unlocks at Nexus {boss.RequiredNexusLevel} (you are Nexus {_controller.State.NexusLevel})"
                + (energyShort ? "  •  NOT ENOUGH ENERGY" : "")
                + $"  •  Team up to {TeamCap} heroes" + (TeamCap < 4 ? " (4 from level 10)" : "");
            _energyText.color = energyShort ? UIHelpers.Hex("#FF7043") : UIHelpers.Hex("#C0C8D0");
            UIHelpers.SetButtonEnabled(_prevLevelButton, _selectedBossLevel > 1);
            UIHelpers.SetButtonEnabled(_nextLevelButton, _selectedBossLevel < highest);
            RefreshFightButton();
        }

        // Highest boss level the player may fight: one past the highest
        // defeated, capped at 15. Defeating a level unlocks the next.
        private int HighestUnlockedBossLevel()
        {
            int defeated = _controller != null && _controller.State != null
                ? _controller.State.BossLevelDefeated : 0;
            return Math.Max(1, Math.Min(defeated + 1, EncounterCatalog.MaxBossLevel));
        }

        // Where the picker resumes (Patrick 2026-11-30):
        // the highest stage actually beaten — 1 when the
        // ladder is untouched.
        private int LastVictoryBossLevel()
        {
            int defeated = _controller != null && _controller.State != null
                ? _controller.State.BossLevelDefeated : 0;
            return Math.Max(1, Math.Min(defeated, EncounterCatalog.MaxBossLevel));
        }

        private void ChangeBossLevel(int delta)
        {
            int next = _selectedBossLevel + delta;
            int highest = HighestUnlockedBossLevel();
            if (next < 1 || next > highest) return;
            _selectedBossLevel = next;
            _resultText.text = "";
            SetResultGear(null);
            // The team cap follows the selected level: stepping
            // back below 10 with a 4-hero pick drops the most
            // recent selections.
            while (_selectedHeroIndices.Count > TeamCap)
                _selectedHeroIndices.RemoveAt(_selectedHeroIndices.Count - 1);
            PersistTeam();
            RefreshBossInfo();
            UpdateRowHighlights();
            RefreshHeroFigures();
            RefreshFightButton();
        }

        private EncounterDefinition BossEncounter()
        {
            if (_controller == null) return null;
            return EncounterCatalog.CreateBossEncounter(_selectedBossLevel);
        }

        private void RefreshHeroRows()
        {
            foreach (var row in _heroRows)
            {
                if (row.Root != null) Destroy(row.Root);
            }
            _heroRows.Clear();
            if (_controller == null || _controller.State == null || _heroRowsContent == null) return;
            var heroes = _controller.State.Heroes;
            if (heroes == null || heroes.Count == 0)
            {
                var emptyGo = new GameObject("NoHeroesRow");
                emptyGo.transform.SetParent(_heroRowsContent.transform, false);
                var emptyImg = emptyGo.AddComponent<Image>();
                emptyImg.color = UIHelpers.Hex("#1A2436");
                var layout = emptyGo.AddComponent<LayoutElement>();
                layout.preferredHeight = 88;
                var rt = emptyGo.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                UIHelpers.LabelInRect(emptyGo, "Empty", "No heroes recruited yet — recruit one from the Heroes tab.", 20, UIHelpers.Hex("#C0C8D0"),
                    new Rect(0.03f, 0.10f, 0.97f, 0.90f));
                RefreshFightButton();
                return;
            }
            for (int i = 0; i < heroes.Count; i++)
            {
                var hero = heroes[i];
                if (hero == null) continue;
                var def = _controller.UnitDefinitions.Find(u => u.Id == hero.Id);
                if (def == null) continue;
                int heroIndex = i;
                // Roster card (Option A rail): portrait +
                // name + stats, the whole card is the pick
                // button, and a horizontal drag lifts the
                // hero toward the team slots (LairHeroDrag).
                var cardGo = new GameObject(def.DisplayName + "Card");
                cardGo.transform.SetParent(_heroRowsContent.transform, false);
                var cardImg = cardGo.AddComponent<Image>();
                // No rectangular panel behind the hero
                // (Patrick 2026-11-30): the image stays as
                // the button's raycast target, fully
                // transparent; selection tints the portrait.
                cardImg.color = new Color(0f, 0f, 0f, 0f);
                var cardLayout = cardGo.AddComponent<LayoutElement>();
                cardLayout.preferredHeight = 96;
                var cardRt = cardGo.GetComponent<RectTransform>();
                cardRt.anchorMin = Vector2.zero;
                cardRt.anchorMax = Vector2.one;
                // Portrait only on the card (Patrick
                // 2026-11-30): no name or stats text — the
                // picked hero's NAME shows in their team
                // slot instead.
                var portrait = AddRawImageInRect(cardGo, "Portrait", new Rect(0.34f, 0.05f, 0.66f, 0.95f));
                portrait.raycastTarget = false;
                var tex = HeroPortraitTexture(hero.Id);
                var portraitBase = tex != null ? Color.white : HeroColorFor(hero.Id);
                if (tex != null) portrait.texture = tex;
                portrait.color = portraitBase;
                // Level chip on the portrait's top-left
                // corner (Patrick 2026-11-30), matching
                // the portrait medallion badge elsewhere.
                var chip = UIHelpers.Panel(cardGo, "LevelChip", new Color(0.03f, 0.05f, 0.09f, 0.88f),
                    new Vector2(0.345f, 0.755f), new Vector2(0.53f, 0.945f), Vector2.zero, Vector2.zero);
                var chipImg = chip.GetComponent<Image>();
                if (chipImg != null) chipImg.raycastTarget = false;
                var chipText = UIHelpers.LabelInRect(chip, "Level", "Lv " + hero.Level, 14, Color.white,
                    new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
                chipText.raycastTarget = false;
                var cardButton = cardGo.AddComponent<Button>();
                cardButton.targetGraphic = cardImg;
                var row = new HeroRow { Root = cardGo, HeroIndex = heroIndex, NameText = null, StatsText = null, ToggleButton = cardButton, RowImage = cardImg, Portrait = portrait, PortraitBase = portraitBase };
                cardButton.onClick.AddListener(() => OnHeroCardClicked(row));
                var drag = cardGo.AddComponent<LairHeroDrag>();
                drag.HeroIndex = heroIndex;
                drag.Scroll = _heroScroll;
                drag.Portrait = tex;
                drag.FallbackColor = HeroColorFor(hero.Id);
                drag.DropAttempt = OnHeroDropAttempt;
                drag.DragFinished = () => { _dragJustEnded = true; };
                _heroRows.Add(row);
            }
            UpdateRowHighlights();
            RefreshFightButton();
        }

        private void OnHeroToggle(HeroRow row)
        {
            if (_fighting) return;
            if (_selectedHeroIndices.Contains(row.HeroIndex))
            {
                _selectedHeroIndices.Remove(row.HeroIndex);
            }
            else
            {
                if (_selectedHeroIndices.Count >= TeamCap) return;
                _selectedHeroIndices.Add(row.HeroIndex);
            }
            AfterSelectionChanged();
        }

        private void UpdateRowHighlights()
        {
            foreach (var row in _heroRows)
            {
                bool selected = _selectedHeroIndices.Contains(row.HeroIndex);
                // No card panel to tint anymore: a picked
                // hero's portrait itself goes green.
                if (row.Portrait != null)
                {
                    var b = row.PortraitBase;
                    row.Portrait.color = selected ? new Color(b.r * 0.45f, b.g, b.b * 0.45f) : b;
                }
            }
            RefreshTeamSlots();
        }

        private void RefreshFightButton()
        {
            if (_fightButton == null) return;
            var boss = BossEncounter();
            // Energy is deliberately NOT a gate here: a
            // disabled button click says nothing (Patrick hit
            // exactly that at 90/110 energy, 2026-11-10). The
            // button stays live and the failed start shows
            // "Not enough energy (90 / 110)." as the reason.
            bool canFight = !_fighting && boss != null
                && _selectedHeroIndices.Count >= 1
                && _selectedHeroIndices.Count <= TeamCap
                && _controller != null && _controller.State != null;
            UIHelpers.SetButtonEnabled(_fightButton, canFight);
        }

        // Hero figures in the 3D scene: one per SELECTED hero, so the
        // player sees who is fighting. A capsule body + sphere head,
        // colour-coded to the picker row. (Proper hero FBX models are a
        // later step — the figures read clearly at this scale, and the
        // boss is the focus.) Unselected heroes have no figure.
        // The hero's built model (Blender), if installed: the FBX
        // lives at Resources/Models/Hero<Name>. Null when the hero
        // has no model — callers fall back to the primitive figure.
        private static string HeroModelPath(UnitId id)
        {
            switch (id)
            {
                case UnitId.HeroReyes: return "Models/HeroReyes";
                case UnitId.HeroVega: return "Models/HeroVega";
                case UnitId.HeroOkafor: return "Models/HeroOkafor";
                case UnitId.HeroWard: return "Models/HeroWard";
                default: return null;
            }
        }

        // Add the hero's real model under `fig`. The facing yaw
        // lives on a wrapper, never on the imported instance (the
        // A.R.E.S. lesson: the FBX root carries Blender's axis
        // conversion — overwrite it and the model lies flat). The
        // wrapper's +90 yaw maps the model's imported facing to
        // the figure root's +Z, the direction both lair views
        // face their targets (verified in the arena 2026-11-10:
        // with -90 the heroes faced the camera instead).
        private bool TryAddHeroModel(GameObject fig, UnitDefinition def)
        {
            var path = HeroModelPath(def.Id);
            if (path == null) return false;
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) return false;
            var wrap = new GameObject("HeroModel");
            wrap.transform.SetParent(fig.transform, false);
            wrap.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var model = Instantiate(prefab);
            model.name = "HeroModelInstance";
            model.transform.SetParent(wrap.transform, false);
            foreach (var col in model.GetComponentsInChildren<Collider>(true))
                Destroy(col);
            return true;
        }

        private void RefreshHeroFigures()
        {
            foreach (var go in _heroFigures)
            {
                if (go != null) Destroy(go);
            }
            _heroFigures.Clear();
            _heroOrigPos.Clear();
            if (_controller == null || _controller.State == null || _controller.State.Heroes == null) return;
            // A fight builds its own figures at these same spots;
            // the staged heroes stand down while one is running.
            if (_fighting || _turnActive || _realtimeActive) return;
            // The selected heroes, staged in the arena at the
            // fight's own spots (Patrick 2026-11-13: the heroes
            // stand in the lair while you pick them). Built with
            // the fight's figure builder, so what you see while
            // picking is what fights. (This replaces the old
            // cave-layout preview figures, which the arena
            // presentation made unreachable.)
            var xSpots = TeamSpots(_selectedHeroIndices.Count);
            for (int s = 0; s < _selectedHeroIndices.Count && s < xSpots.Length; s++)
            {
                int heroIndex = _selectedHeroIndices[s];
                if (heroIndex < 0 || heroIndex >= _controller.State.Heroes.Count) continue;
                var hero = _controller.State.Heroes[heroIndex];
                if (hero == null) continue;
                var def = _controller.UnitDefinitions != null
                    ? _controller.UnitDefinitions.Find(d => d.Id == hero.Id)
                    : null;
                if (def == null) continue;
                var fig = BuildCombatFigure(def, HeroColorFor(hero.Id));
                fig.transform.SetParent(_sceneRoot.transform, false);
                fig.transform.position = new Vector3(500f + xSpots[s], 0f, -14f);
                _heroFigures.Add(fig);
                _heroOrigPos.Add(fig.transform.localPosition);
            }
        }

        private void OnFightClicked()
        {
            if (_fighting) return;
            SetResultGear(null);
            var boss = BossEncounter();
            if (boss == null) return;
            if (_selectedHeroIndices.Count < 1 || _selectedHeroIndices.Count > TeamCap) return;
            if (UseTurnBased())
            {
                StartTurnBasedFight(boss);
                return;
            }
            var heroIndices = new List<int>(_selectedHeroIndices);
            _fighting = true;
            RefreshFightButton();
            // The fight builds its own figures at the same
            // spots — stand the staged heroes down.
            RefreshHeroFigures();
            // Present the cave set (in case the level selection
            // crossed fight modes) and leave hero-selection mode:
            // show the 3D lair for the fight (the panel returns to
            // normal size; the UI then hides for the ~2s fight so
            // the full 3D fight is visible).
            PresentSceneForMode();
            SetSelectMode(false);
            if (_headerGo != null) _headerGo.SetActive(false);
            if (_bottomGo != null) _bottomGo.SetActive(false);
            // Resolve the fight immediately (combat is instant); the
            // animation below is purely visual, then the result shows.
            if (_controller.Expeditions.TryStartHeroes(boss, heroIndices, out var result, out var reason, allowLockedTier: true))
            {
                _controller.SaveGame();
                _controller.NotifyChanged();
                StartCoroutine(FightAnimationRoutine(result));
            }
            else
            {
                _fighting = false;
                // Fight could not start (e.g. not enough energy): back
                // to hero-selection mode (3D hidden, panel expanded).
                SetSelectMode(true);
                if (_headerGo != null) _headerGo.SetActive(true);
                if (_bottomGo != null) _bottomGo.SetActive(true);
                _resultText.text = reason;
                RefreshFightButton();
            }
        }

        // Fight animation (~2s, same shape as the map fight animation):
        // the robot lunges and shakes, the heroes lunge forward, then
        // victory = the robot tips over and sinks, the heroes bounce;
        // defeat = the heroes shake and shrink, the robot hops.
        private IEnumerator FightAnimationRoutine(BattleResult result)
        {
            float clashTime = 0.9f;
            float t = 0f;
            while (t < clashTime)
            {
                while (!_visible) yield return null;
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / clashTime);
                if (_robotGo != null)
                {
                    Vector3 jitter = new Vector3(
                        UnityEngine.Random.Range(-0.4f, 0.4f), 0f,
                        UnityEngine.Random.Range(-0.4f, 0.4f));
                    _robotGo.transform.localPosition = _robotOrigPos + jitter;
                    // Lunge toward the heroes.
                    _robotGo.transform.localPosition += new Vector3(-Mathf.Sin(p * Mathf.PI) * 1.2f, 0f, 0f);
                }
                for (int i = 0; i < _heroFigures.Count; i++)
                {
                    var fig = _heroFigures[i];
                    if (fig == null) continue;
                    Vector3 jitter = new Vector3(
                        UnityEngine.Random.Range(-0.2f, 0.2f), 0f,
                        UnityEngine.Random.Range(-0.2f, 0.2f));
                    fig.transform.localPosition = _heroOrigPos[i] + jitter;
                    // Heroes lunge toward the robot.
                    fig.transform.localPosition += new Vector3(Mathf.Sin(p * Mathf.PI) * 0.8f, 0f, 0f);
                }
                yield return null;
            }

            float outcomeTime = 1.1f;
            t = 0f;
            while (t < outcomeTime)
            {
                while (!_visible) yield return null;
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / outcomeTime);
                if (result.Victory)
                {
                    // Robot tips over and sinks; heroes bounce.
                    if (_robotGo != null)
                    {
                        _robotGo.transform.localRotation = _robotOrigRot * Quaternion.Euler(80f * p, 0f, 0f);
                        Vector3 pos = _robotOrigPos;
                        pos.y = _robotOrigPos.y - 2f * p;
                        _robotGo.transform.localPosition = pos;
                    }
                    for (int i = 0; i < _heroFigures.Count; i++)
                    {
                        var fig = _heroFigures[i];
                        if (fig == null) continue;
                        Vector3 pos = _heroOrigPos[i];
                        pos.y = _heroOrigPos[i].y + Mathf.Sin(p * Mathf.PI) * 0.6f;
                        fig.transform.localPosition = pos;
                    }
                }
                else
                {
                    // Heroes shake and shrink; robot hops (it won).
                    for (int i = 0; i < _heroFigures.Count; i++)
                    {
                        var fig = _heroFigures[i];
                        if (fig == null) continue;
                        Vector3 jitter = new Vector3(
                            UnityEngine.Random.Range(-0.4f, 0.4f), 0f,
                            UnityEngine.Random.Range(-0.4f, 0.4f));
                        fig.transform.localPosition = _heroOrigPos[i] + jitter;
                        fig.transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, p);
                    }
                    if (_robotGo != null)
                    {
                        Vector3 pos = _robotOrigPos;
                        pos.y = _robotOrigPos.y + Mathf.Sin(p * Mathf.PI) * 0.8f;
                        _robotGo.transform.localPosition = pos;
                        _robotGo.transform.localRotation = _robotOrigRot;
                    }
                }
                yield return null;
            }

            // Restore transforms, then bring the UI back and show the
            // result. The header + bottom panel were hidden for the
            // fight; they return now with the result text.
            if (_robotGo != null)
            {
                _robotGo.transform.localPosition = _robotOrigPos;
                _robotGo.transform.localRotation = _robotOrigRot;
            }
            for (int i = 0; i < _heroFigures.Count; i++)
            {
                var fig = _heroFigures[i];
                if (fig == null) continue;
                fig.transform.localPosition = _heroOrigPos[i];
                fig.transform.localScale = Vector3.one;
            }
            if (_headerGo != null) _headerGo.SetActive(true);
            if (_bottomGo != null) _bottomGo.SetActive(true);
            // Back to hero-selection mode: hide the 3D lair and expand
            // the panel so all heroes show without scrolling, with the
            // result at the top.
            SetSelectMode(true);
            _fighting = false;
            // Boss ladder: a victory at the frontier unlocks the next
            // level. The boss never vanishes — it stays, and the player
            // can fight any unlocked level at will, energy permitting.
            if (result.Victory && _selectedBossLevel > _controller.State.BossLevelDefeated)
            {
                _controller.State.BossLevelDefeated = _selectedBossLevel;
                _controller.SaveGame();
                // Stay on the stage just beaten for the
                // next fight (Patrick 2026-11-30).
                _selectedBossLevel = LastVictoryBossLevel();
            }
            ShowResult(result);
            RefreshHeroRows();
            RefreshHeroFigures();
            RefreshBossInfo();
            OnFightComplete?.Invoke(result);
        }

        // ================= Real-time A.R.E.S.-09 fight =================

        private void StartRealtimeFight(EncounterDefinition boss)
        {
            var heroIndices = new List<int>(_selectedHeroIndices);
            _fighting = true;
            RefreshFightButton();
            // Stand the staged heroes down (the fight builds
            // its own combatants).
            RefreshHeroFigures();
            // Leave hero-selection mode and present the arena (the
            // header + bottom panel hide, as in the turn-based flow;
            // the fight HUD takes over).
            SetSelectMode(false);
            if (_headerGo != null) _headerGo.SetActive(false);
            if (_bottomGo != null) _bottomGo.SetActive(false);
            PresentSceneForMode();

            if (!_controller.Expeditions.TryStartHeroesRealtime(boss, heroIndices, out var squad, out var reason, allowLockedTier: true))
            {
                _fighting = false;
                SetSelectMode(true);
                if (_headerGo != null) _headerGo.SetActive(true);
                if (_bottomGo != null) _bottomGo.SetActive(true);
                _resultText.text = reason;
                RefreshFightButton();
                RefreshHeroFigures();
                return;
            }
            _controller.SaveGame();
            _controller.NotifyChanged();

            _realtimeEncounter = boss;
            _realtimeSquad = squad;
            _bossPhase = 1;
            BuildRealtimeCombatants(squad);

            var spawn = boss.Spawns[0];
            var stats = AresStats.FromLadder(spawn.Health, spawn.Attack, spawn.Defense,
                BossScale(_controller.State.NexusLevel, boss.RequiredNexusLevel));
            var fighters = new List<IHeroCombatant>();
            foreach (var combatant in _combatants) fighters.Add(combatant);
            _aresController.Setup(stats, fighters, _droneTemplate, _aresVisual.transform,
                _slamRing, _ventRing, _coverSpheres);
            if (_bossHpText != null) _bossHpText.text = $"{EncounterCatalog.BossName}  {(int)stats.MaxHealth} / {(int)stats.MaxHealth}";
            SetBossBarFraction(1f);
            _fightStartTime = Time.time;
            _realtimeActive = true;
            foreach (var combatant in _combatants) combatant.SetActive(true);
            _aresController.BeginFight();
            BuildFightChips();
            if (_hudRoot != null) _hudRoot.SetActive(true);
            if (_hudRoutine != null) StopCoroutine(_hudRoutine);
            _hudRoutine = StartCoroutine(FightHudRoutine());
        }

        // Spawn the hero combatants: the same colour-coded figures
        // as the cave view, entering from the arena's south gate
        // (local z -14, spread across x). Each gets an
        // AresHeroCombatant with its range band by class.
        private void BuildRealtimeCombatants(List<SquadCombatant> squad)
        {
            CleanupRealtimeCombatants();
            var xSpots = new float[] { -4f, 0f, 4f };
            Vector3 bossPos = _aresRoot.transform.position;
            for (int s = 0; s < squad.Count && s < 3; s++)
            {
                var member = squad[s];
                var color = HeroColorFor(member.Definition.Id);
                var fig = BuildCombatFigure(member.Definition, color);
                fig.transform.SetParent(_sceneRoot.transform, false);
                Vector3 spawnPos = new Vector3(500f + xSpots[s], 0f, -14f);
                fig.transform.position = spawnPos;
                var combatant = fig.AddComponent<AresHeroCombatant>();
                Vector3 dir = spawnPos - bossPos;
                dir.y = 0f;
                float bearing = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float range = member.Definition.Class == UnitClass.Ranged ? 12f : 4.5f;
                float hpMult = 1f, atkMult = 1f, defMult = 1f;
                if (_controller.Research != null)
                    _controller.Research.ClassMultipliers(member.Definition.Class, out hpMult, out atkMult, out defMult);
                var spawn = _realtimeEncounter.Spawns[0];
                float bossDefense = spawn.Defense * BossScale(
                    _controller.State.NexusLevel, _realtimeEncounter.RequiredNexusLevel);
                combatant.Setup(member.Unit, member.Definition, _aresRoot.transform,
                    bearing, range, bossDefense, _selectedBossLevel, hpMult, atkMult, defMult);
                _combatants.Add(combatant);
            }
        }

        // The hero figure build (same shapes as RefreshHeroFigures:
        // capsule body, sphere head) as a standalone root the
        // combatant can move and tip over. The visual lives under
        // a "HeroModelNormal" container and gets an illuminated
        // twin under "HeroModelSelected" (Patrick 2026-11-27):
        // the turn fight lights the acting hero by swapping
        // models. (The coloured ground disc the figures used to
        // stand on was removed 2026-11-28 at Patrick's direction:
        // the lit model made it redundant.)
        private GameObject BuildCombatFigure(UnitDefinition def, Color color)
        {
            var fig = new GameObject("HeroFigure_" + def.DisplayName);
            var normal = new GameObject("HeroModelNormal");
            normal.transform.SetParent(fig.transform, false);
            if (!TryAddHeroModel(normal, def))
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "HeroBody";
                body.transform.SetParent(normal.transform, false);
                body.transform.localPosition = new Vector3(0f, 1.3f, 0f);
                body.transform.localScale = new Vector3(1.0f, 1.3f, 1.0f);
                SetColor(body.GetComponent<Renderer>(), color);
                Destroy(body.GetComponent<Collider>());
                var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                head.name = "HeroHead";
                head.transform.SetParent(normal.transform, false);
                head.transform.localPosition = new Vector3(0f, 2.9f, 0f);
                head.transform.localScale = Vector3.one * 0.8f;
                SetColor(head.GetComponent<Renderer>(), new Color(0.85f, 0.75f, 0.65f));
                Destroy(head.GetComponent<Collider>());
            }
            AddSelectedTwin(fig, normal, color);
            return fig;
        }

        // The illuminated "selected" twin of a hero figure
        // (Patrick 2026-11-27): a full copy of the normal model
        // with brightened base colours and an emissive in the
        // hero's colour, parked inactive under the figure.
        // (Glow halved the same evening: Patrick found the first
        // pass — base x1.5, emission x2.2 — very bright.)
        // TurnBasedBossFight swaps it in for the acting hero.
        // Materials follow the walker-tint pattern — per-renderer
        // instantiated copies, so the shared model assets and the
        // normal model's materials are never touched. The clone
        // inherits the normal model's collider-stripped state.
        private static void AddSelectedTwin(GameObject fig, GameObject normal, Color color)
        {
            var twin = Instantiate(normal);
            twin.name = "HeroModelSelected";
            twin.transform.SetParent(fig.transform, false);
            twin.transform.localPosition = normal.transform.localPosition;
            twin.transform.localRotation = normal.transform.localRotation;
            twin.transform.localScale = normal.transform.localScale;
            foreach (var renderer in twin.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null) continue;
                var mats = renderer.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null) continue;
                    if (mat.HasProperty("_BaseColor"))
                        mat.SetColor("_BaseColor", mat.GetColor("_BaseColor") * 1.25f);
                    else if (mat.HasProperty("_Color"))
                        mat.SetColor("_Color", mat.GetColor("_Color") * 1.25f);
                    if (mat.HasProperty("_EmissionColor"))
                    {
                        mat.SetColor("_EmissionColor", color * 1.1f);
                        mat.EnableKeyword("_EMISSION");
                    }
                }
                renderer.materials = mats;
            }
            twin.SetActive(false);
        }

        private void CleanupRealtimeCombatants()
        {
            foreach (var combatant in _combatants)
            {
                if (combatant != null) Destroy(combatant.gameObject);
            }
            _combatants.Clear();
            if (_aresController != null)
            {
                foreach (var drone in _aresController.Drones)
                {
                    if (drone != null) Destroy(drone.gameObject);
                }
            }
        }

        // Force-stop (the view is hiding mid-fight): no completion
        // is applied — the fight is abandoned.
        private void EndRealtimeFightImmediate()
        {
            _realtimeActive = false;
            _fighting = false;
            if (_hudRoutine != null) { StopCoroutine(_hudRoutine); _hudRoutine = null; }
            if (_hudRoot != null) _hudRoot.SetActive(false);
            if (_aresController != null) _aresController.EndFight();
            foreach (var combatant in _combatants) combatant.SetActive(false);
            CleanupRealtimeCombatants();
            ResetAresVisual();
            if (_ambience != null) _ambience.SetPhase2(false);
        }

        private void ResetAresVisual()
        {
            if (_aresVisual == null) return;
            _aresVisual.transform.localPosition = _aresVisualOrigPos;
            _aresVisual.transform.localRotation = _aresVisualOrigRot;
            if (_aresRoot != null)
                _aresRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            if (_coreMaterial != null && _coreMaterial.HasProperty("_EmissionColor"))
                _coreMaterial.SetColor("_EmissionColor", _coreBaseEmission);
        }

        // Outro + completion: victory tips the boss over (the
        // model's wrapper, same trick as the War Robot), then the
        // outcome is applied through ExpeditionService with the
        // usual boss rules (reward, hero XP at boss rate, ladder
        // unlock) and the result panel returns.
        private IEnumerator RealtimeEndRoutine(bool victory)
        {
            float outroTime = victory ? 1.6f : 1.2f;
            float t = 0f;
            while (t < outroTime)
            {
                while (!_visible) yield return null;
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / outroTime);
                if (victory && _aresVisual != null)
                {
                    _aresVisual.transform.localRotation = _aresVisualOrigRot * Quaternion.Euler(75f * p, 0f, 0f);
                    Vector3 pos = _aresVisualOrigPos;
                    pos.y = _aresVisualOrigPos.y - 1.6f * p;
                    _aresVisual.transform.localPosition = pos;
                }
                yield return null;
            }

            int fightSeconds = Mathf.Max(1, (int)(Time.time - _fightStartTime));
            var fallen = new List<int>();
            for (int i = 0; i < _combatants.Count; i++)
            {
                if (!_combatants[i].IsAlive) fallen.Add(_realtimeSquad[i].SquadIndex);
            }
            var result = _controller.Expeditions.CompleteHeroesRealtime(
                _realtimeEncounter, _realtimeSquad, fallen, victory, fightSeconds, bossLevel: _selectedBossLevel);

            _realtimeActive = false;
            if (_hudRoutine != null) { StopCoroutine(_hudRoutine); _hudRoutine = null; }
            if (_hudRoot != null) _hudRoot.SetActive(false);
            if (_aresController != null) _aresController.EndFight();
            foreach (var combatant in _combatants) combatant.SetActive(false);
            CleanupRealtimeCombatants();
            ResetAresVisual();
            if (_ambience != null) _ambience.SetPhase2(false);

            if (_headerGo != null) _headerGo.SetActive(true);
            if (_bottomGo != null) _bottomGo.SetActive(true);
            SetSelectMode(true);
            _fighting = false;
            // Boss ladder: a victory at the frontier unlocks the
            // next level (same rule as the turn-based path);
            // the picker stays on the stage just beaten.
            if (result.Victory && _selectedBossLevel > _controller.State.BossLevelDefeated)
            {
                _controller.State.BossLevelDefeated = _selectedBossLevel;
                _selectedBossLevel = LastVictoryBossLevel();
            }
            _controller.SaveGame();
            _controller.NotifyChanged();
            ShowRealtimeResult(result);
            RefreshHeroRows();
            RefreshHeroFigures();
            RefreshBossInfo();
            OnFightComplete?.Invoke(result);
        }

        private void ShowRealtimeResult(BattleResult result)
        {
            var body = new System.Text.StringBuilder();
            body.AppendLine(result.Victory ? "VICTORY!" : "DEFEAT — SQUAD DOWN");
            body.AppendLine($"{result.EncounterName}  •  Energy spent: {result.EnergySpent}");
            if (result.Victory)
            {
                body.AppendLine($"Reward: {CostText(result.RewardEarned)}");
                if (result.Flawless) body.AppendLine("Flawless victory: +25% XP bonus applied.");
                if (result.EnergyRefund > 0)
                    body.AppendLine($"Energy refunded: +{result.EnergyRefund} to your reserve.");
            }
            else
            {
                body.AppendLine("No reward (defeat). Energy is not refunded.");
            }
            if (result.HeroCasualtyNames.Count == 0)
            {
                body.AppendLine("Heroes down: none");
            }
            else
            {
                body.AppendLine("Heroes down: " + string.Join(", ", result.HeroCasualtyNames) + " — heroes recover after the fight.");
            }
            body.AppendLine($"XP pool: {result.XpPool}");
            if (result.XpGains.Count == 0)
            {
                body.AppendLine("No XP gained.");
            }
            else
            {
                foreach (var gain in result.XpGains)
                {
                    if (gain.NewLevel > gain.OldLevel)
                        body.AppendLine($"{gain.UnitName}: Lv {gain.OldLevel} → Lv {gain.NewLevel}");
                }
            }
            MapExcursionService.AppendGuide(body, result);
            if (result.GearDrop != null)
                body.AppendLine($"New gear: {GearService.DescribeShort(result.GearDrop)}");
            _resultText.text = EmphasizeOutcome(body.ToString());
        }

        // ================= Turn-based fight =================

        // A layout-friendly button (panel Image + Button + centred
        // label), the same construction as the fight chips.
        private static Button MakePanelButton(GameObject parent, string name, string text,
            int fontSize, Color bg, out Text label)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.color = bg;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            label = UIHelpers.LabelInRect(go, "Label", text, fontSize, Color.white,
                new Rect(0.02f, 0.03f, 0.98f, 0.97f), TextAnchor.MiddleCenter);
            return btn;
        }

        // Patrick's flow (2026-11-10 22:44): no turn panel —
        // the fight is driven from the scene itself. The hero
        // whose slot it is (Speed order) is selected
        // automatically; tapping that hero (the 3D figure or
        // their chip) opens their action bar; acting closes it
        // and the next slot is selected. The boss and the
        // drones take their turns at their own Speed slots.
        // The only HUD: the shared boss bar, a slim status
        // group (round + order + intent + recent events), the
        // hero chips along the bottom, and the on-demand bar.
        private void BuildVignetteStrip(string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_turnHud.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = new Color(0.85f, 0.08f, 0.05f, 0f);
            img.raycastTarget = false;
            _vignetteStrips.Add(img);
        }

        private void BuildTurnUi()
        {
            _turnHud = new GameObject("TurnHud");
            _turnHud.transform.SetParent(_hudRoot.transform, false);
            var turnHudRt = _turnHud.AddComponent<RectTransform>();
            turnHudRt.anchorMin = Vector2.zero;
            turnHudRt.anchorMax = Vector2.one;
            turnHudRt.offsetMin = Vector2.zero;
            turnHudRt.offsetMax = Vector2.zero;

            // Cinematic C2 vignette: four red edge strips, the
            // first children of the turn HUD so every label and
            // button draws above them. Raycast off — they must
            // never eat a tap.
            BuildVignetteStrip("VignetteTop", new Vector2(0f, 0.92f), Vector2.one);
            BuildVignetteStrip("VignetteBottom", Vector2.zero, new Vector2(1f, 0.08f));
            BuildVignetteStrip("VignetteLeft", Vector2.zero, new Vector2(0.045f, 1f));
            BuildVignetteStrip("VignetteRight", new Vector2(0.955f, 0f), Vector2.one);

            _turnOrderText = UIHelpers.LabelInRect(_turnHud, "TurnOrder", "", 21, UIHelpers.Hex("#90CAF9"),
                new Rect(0.22f, 0.78f, 0.78f, 0.84f), TextAnchor.MiddleCenter);
            _turnIntentText = UIHelpers.LabelInRect(_turnHud, "TurnIntent", "", 15, UIHelpers.Hex("#FFB74D"),
                new Rect(0.22f, 0.6925f, 0.78f, 0.71f), TextAnchor.MiddleCenter);
            BuildIntentRow();

            // Timeout warning badge (Patrick 2026-12-04):
            // a flashing pill centred under the intent line
            // for the last three rounds — orange "N ROUNDS
            // LEFT", red "FINAL ROUND". RefreshTurnUi sets
            // its text, colour and visibility; Update()
            // blinks it through the CanvasGroup.
            _timeoutBadge = UIHelpers.Panel(_turnHud, "TimeoutBadge",
                new Color(0.45f, 0.22f, 0.04f, 0.95f),
                new Vector2(0.35f, 0.645f), new Vector2(0.615f, 0.685f),
                Vector2.zero, Vector2.zero);
            _timeoutBadgeImg = _timeoutBadge.GetComponent<Image>();
            if (_timeoutBadgeImg != null) _timeoutBadgeImg.raycastTarget = false;
            _timeoutBadgeGroup = _timeoutBadge.AddComponent<CanvasGroup>();
            _timeoutBadgeText = UIHelpers.LabelInRect(_timeoutBadge, "TimeoutBadgeText", "", 22,
                Color.white, new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            _timeoutBadgeText.fontStyle = FontStyle.Bold;
            _timeoutBadgeText.raycastTarget = false;
            _timeoutBadge.SetActive(false);
            _turnLogText = UIHelpers.LabelInRect(_turnHud, "TurnLog", "", 19, UIHelpers.Hex("#B0BEC5"),
                new Rect(0.015f, 0.19f, 0.30f, 0.325f), TextAnchor.UpperLeft);
            _turnHintText = UIHelpers.LabelInRect(_turnHud, "TurnHint", "", 22, Color.white,
                new Rect(0.28f, 0.19f, 0.72f, 0.235f), TextAnchor.MiddleCenter);

            // The hero chips that used to sit along the bottom
            // (name + HP + SPD, acting hero tappable) were removed
            // 2026-11-11 at Patrick's request: that information
            // lives in the Heroes screen now, in-fight HP reads
            // from the floating bars over the figures, and the
            // acting hero is tapped on their 3D figure instead.
            // The action bar below took over the chips' band.

            // Cinematic C3: hero portrait medallions, bottom-left
            // below the log and clear of the action bar (which
            // starts at x 0.24). Built once; RefreshPortraits
            // updates them. Turn state and a second HP read only —
            // the detail still lives in the Heroes screen.
            // Enlarged 2026-12-04 (Patrick, with a Raid-style
            // reference: "make the hero portraits larger,
            // they're too small"): each card ~167x243 px at
            // 1080p. Moved the same day (Patrick): the row
            // now sits UPPER RIGHT, under and right of the
            // boss intent icons (x 0.625-0.985, y
            // 0.615-0.845) — clear of the action fan below
            // it (fan tops out around y 0.52).
            var portraits = new GameObject("TurnPortraits");
            portraits.transform.SetParent(_turnHud.transform, false);
            var portraitsRt = portraits.AddComponent<RectTransform>();
            portraitsRt.anchorMin = new Vector2(0.625f, 0.615f);
            portraitsRt.anchorMax = new Vector2(0.985f, 0.845f);
            portraitsRt.offsetMin = Vector2.zero;
            portraitsRt.offsetMax = Vector2.zero;
            for (int i = 0; i < 4; i++)
            {
                float x0 = i / 4f, x1 = (i + 1) / 4f;
                var frame = PlatePiece(portraits.transform, "PortraitFrame" + i,
                    Color.gray,
                    new Vector2(x0 + 0.006f, 0.04f), new Vector2(x1 - 0.006f, 0.96f),
                    Vector2.zero, Vector2.zero);
                _portraitFrames[i] = frame;
                var portraitGo = new GameObject("Portrait" + i);
                portraitGo.transform.SetParent(frame.transform, false);
                var prt = portraitGo.AddComponent<RectTransform>();
                prt.anchorMin = new Vector2(0.035f, 0.145f);
                prt.anchorMax = new Vector2(0.965f, 0.965f);
                prt.offsetMin = Vector2.zero;
                prt.offsetMax = Vector2.zero;
                var raw = portraitGo.AddComponent<RawImage>();
                raw.raycastTarget = false;
                // Face zoom (Patrick, 2026-12-04): the
                // portraits are head-and-shoulders paintings;
                // sample the face band only (UV x 0.24-0.76,
                // y 0.30-0.98) so the faces read at card size.
                // The frame border is halved the same day:
                // portrait inset 7% -> 3.5% of the card.
                raw.uvRect = new Rect(0.24f, 0.30f, 0.52f, 0.68f);
                _portraitImages[i] = raw;
                PlatePiece(frame.transform, "PortraitHpBg" + i,
                    new Color(0f, 0f, 0f, 0.55f),
                    new Vector2(0.035f, 0.045f), new Vector2(0.965f, 0.13f),
                    Vector2.zero, Vector2.zero);
                _portraitHpFills[i] = PlatePiece(frame.transform, "PortraitHp" + i,
                    UIHelpers.Hex("#66BB6A"),
                    new Vector2(0.035f, 0.045f), new Vector2(0.965f, 0.13f),
                    Vector2.zero, Vector2.zero);
                var slash = PlatePiece(frame.transform, "PortraitSlash" + i,
                    new Color(0.85f, 0.1f, 0.08f, 0.85f),
                    new Vector2(0.28f, 0.45f), new Vector2(0.72f, 0.55f),
                    Vector2.zero, Vector2.zero);
                slash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -32f);
                slash.gameObject.SetActive(false);
                _portraitSlashes[i] = slash.gameObject;
                // Level badge (Patrick, 2026-11-28): a small
                // dark plate in the frame's top-left corner, in
                // the same translucent style as the HP bar's
                // backing plate, carrying the hero's level.
                PlatePiece(frame.transform, "PortraitLevelBg" + i,
                    new Color(0f, 0f, 0f, 0.55f),
                    new Vector2(0.035f, 0.795f), new Vector2(0.665f, 0.955f),
                    Vector2.zero, Vector2.zero);
                _portraitLevels[i] = UIHelpers.LabelInRect(frame.gameObject,
                    "PortraitLevel" + i, "Lv 1", 22, Color.white,
                    new Rect(0.075f, 0.795f, 0.665f, 0.955f), TextAnchor.MiddleLeft);
                _portraitLevels[i].raycastTarget = false;
            }

            // The action fan: hidden until the acting hero is
            // tapped; Attack / the hero's 3 skills, arranged in a
            // radial fan in the bottom-right corner (Patrick,
            // 2026-11-19 — the container spans the HUD and each
            // button is anchored on the arc, see FanPoints).
            // Defend is gone as a universal action (Patrick: it
            // is something certain heroes do, through their
            // skills), so the fan has four buttons.
            _actionBar = new GameObject("TurnActions");
            _actionBar.transform.SetParent(_turnHud.transform, false);
            var actionsRt = _actionBar.AddComponent<RectTransform>();
            actionsRt.anchorMin = Vector2.zero;
            actionsRt.anchorMax = Vector2.one;
            actionsRt.offsetMin = Vector2.zero;
            actionsRt.offsetMax = Vector2.zero;
            string[] actionNames = { "Attack", "Skill 1", "Skill 2", "Skill 3" };
            for (int i = 0; i < actionNames.Length; i++)
            {
                int actionIndex = i;
                var btn = MakePanelButton(_actionBar, "TurnAction" + i, actionNames[i], 22,
                    UIHelpers.Hex("#1A2436"), out var label);
                // Fan placement: anchored on the arc; the button's
                // own plate goes transparent — the medallion (or
                // the card dressing, in fallback) is the face.
                var btnRt = btn.GetComponent<RectTransform>();
                btnRt.anchorMin = FanPoints[actionIndex] - new Vector2(FanHalfW, FanHalfH);
                btnRt.anchorMax = FanPoints[actionIndex] + new Vector2(FanHalfW, FanHalfH);
                btnRt.offsetMin = Vector2.zero;
                btnRt.offsetMax = Vector2.zero;
                btn.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);
                btn.onClick.AddListener(() =>
                {
                    // A release that ends a long-press preview is
                    // swallowed (see OnActionPointerUp).
                    if (_suppressAction == actionIndex)
                    {
                        _suppressAction = -1;
                        return;
                    }
                    if (_turnFight == null) return;
                    if (actionIndex == 0) _turnFight.ChooseAttack();
                    else _turnFight.ChooseSkill(actionIndex - 1);
                });
                // Hover tooltip (Patrick 2026-11-11): the
                // description shows while the mouse is over the
                // button and disappears when it leaves — it
                // never stays on screen.
                var trigger = btn.gameObject.AddComponent<EventTrigger>();
                var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ => ShowActionTooltip(actionIndex));
                trigger.triggers.Add(enter);
                var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exit.callback.AddListener(_ => HideActionTooltip());
                trigger.triggers.Add(exit);
                // Long-press preview on touch (Patrick,
                // 2026-11-19): a normal tap fires the action; a
                // hold shows the tooltip instead and swallows the
                // release click.
                var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
                down.callback.AddListener(_ => OnActionPointerDown(actionIndex));
                trigger.triggers.Add(down);
                var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
                up.callback.AddListener(_ => OnActionPointerUp(actionIndex));
                trigger.triggers.Add(up);
                var exitPress = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exitPress.callback.AddListener(_ => OnActionPointerExit(actionIndex));
                trigger.triggers.Add(exitPress);
                _turnActionButtons.Add(btn);
                _turnActionLabels.Add(label);

                // Cinematic C3: card dressing. Children render
                // above the button's own graphic, so a slightly
                // larger frame plus an inset cover in the button
                // colour reads as a coloured border; both are
                // non-raycast, so clicks still land on the button.
                var cardFrame = PlatePiece(btn.transform, "CardFrame",
                    UIHelpers.Hex("#546E7A"),
                    new Vector2(-0.045f, -0.07f), new Vector2(1.045f, 1.07f),
                    Vector2.zero, Vector2.zero);
                cardFrame.transform.SetSiblingIndex(0);
                var cardCover = PlatePiece(btn.transform, "CardCover",
                    UIHelpers.Hex("#1A2436"),
                    Vector2.zero, Vector2.one,
                    new Vector2(3f, 3f), new Vector2(-3f, -3f));
                cardCover.transform.SetSiblingIndex(1);
                _cardFrames[actionIndex] = cardFrame;
                _cardCovers[actionIndex] = cardCover;
                if (actionIndex >= 1)
                {
                    int slot = actionIndex - 1;
                    // Keep the skill's name clear of the diamond.
                    label.rectTransform.anchorMin =
                        new Vector2(0.17f, label.rectTransform.anchorMin.y);
                    var icon = PlatePiece(btn.transform, "SkillIcon", Color.white,
                        new Vector2(0.045f, 0.30f), new Vector2(0.155f, 0.70f),
                        Vector2.zero, Vector2.zero);
                    icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    _skillIcons[slot] = icon;
                    var sweep = PlatePiece(btn.transform, "SkillSweep",
                        new Color(0f, 0f, 0f, 0.62f),
                        Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                    // Radial cooldown (2026-11-19): the dark sweep
                    // fills the medallion by the fraction of the
                    // cooldown still to run (the refresh sets
                    // fillAmount); a filled image needs a sprite.
                    sweep.type = Image.Type.Filled;
                    sweep.fillMethod = Image.FillMethod.Radial360;
                    sweep.fillOrigin = (int)Image.Origin360.Top;
                    sweep.fillClockwise = false;
                    sweep.sprite = SharedWhiteSprite();
                    sweep.gameObject.SetActive(false);
                    _skillSweeps[slot] = sweep;
                    _skillBadges[slot] = UIHelpers.LabelInRect(btn.gameObject,
                        "SkillBadge", "", 34, UIHelpers.Hex("#FFD54F"),
                        new Rect(0.15f, 0.2f, 0.85f, 0.8f), TextAnchor.MiddleCenter);
                    _skillBadges[slot].verticalOverflow = VerticalWrapMode.Overflow;
                }
                // The generated medallion (installed under
                // Resources/UI/ActionIcons): the refresh shows it
                // when present, with the card + label as the
                // fallback. It renders above the cover but below
                // the sweep and the badge.
                var fanIcon = PlatePiece(btn.transform, "ActionIcon", Color.white,
                    new Vector2(0.04f, 0.04f), new Vector2(0.96f, 0.96f),
                    Vector2.zero, Vector2.zero);
                fanIcon.transform.SetSiblingIndex(2);
                fanIcon.gameObject.SetActive(false);
                _fanIcons[actionIndex] = fanIcon;
            }

            // Action tooltip: a slim strip above the action
            // fan. Visible while the mouse hovers an action
            // button, or while a touch long-press holds one. It
            // never intercepts clicks (raycast targets off).
            _actionTooltip = UIHelpers.Panel(_turnHud, "TurnTooltip", UIHelpers.Hex("#0D1420"),
                new Vector2(0.56f, 0.45f), new Vector2(0.985f, 0.515f), Vector2.zero, Vector2.zero);
            var tipImg = _actionTooltip.GetComponent<Image>();
            if (tipImg != null) tipImg.raycastTarget = false;
            _actionTooltipText = UIHelpers.LabelInRect(_actionTooltip, "TurnTooltipText", "", 20, Color.white,
                new Rect(0.02f, 0.05f, 0.98f, 0.95f), TextAnchor.MiddleCenter);
            _actionTooltipText.raycastTarget = false;
            _actionTooltip.SetActive(false);

            // Surrender: upper-left corner (the radial action
            // fan owns the bottom-right since 2026-11-19). The
            // first tap arms it ("Sure?"); a second tap inside
            // the window ends the fight as a defeat.
            _surrenderButton = MakePanelButton(_turnHud, "SurrenderButton", "Surrender", 20,
                UIHelpers.Hex("#4A1420"), out _surrenderLabel);
            var surrenderRt = _surrenderButton.GetComponent<RectTransform>();
            surrenderRt.anchorMin = new Vector2(0.012f, 0.915f);
            surrenderRt.anchorMax = new Vector2(0.135f, 0.978f);
            surrenderRt.offsetMin = Vector2.zero;
            surrenderRt.offsetMax = Vector2.zero;
            _surrenderButton.onClick.AddListener(OnSurrenderClicked);

            _turnHud.SetActive(false);
            _actionBar.SetActive(false);
        }

        private GameObject _topBarGo;
        private BottomNavView _bottomNav;

        // Fight chrome (Patrick 2026-11-11): during a turn fight
        // the TopBar and BottomNav hide — the tabs can't be used
        // mid-fight anyway, and their bands were dead space
        // squeezing the arena view top and bottom. The fight
        // stack (boss bar, order, intent, warning) shifts up
        // into the freed band while they are gone and drops
        // back to its normal anchors when they return.
        private void SetFightChrome(bool fight)
        {
            // The panels are named "TopBar"/"BottomNav" and are
            // children of the CANVAS — the "TopBarView"/
            // "BottomNavView" objects are empty component hosts
            // (both views parent their UI to the canvas in Build).
            // The first version of this method hid the hosts and
            // changed nothing on screen (Patrick, 2026-11-11).
            if (_topBarGo == null) _topBarGo = GameObject.Find("TopBar");
            if (_topBarGo != null) _topBarGo.SetActive(!fight);
            // The BottomNav routes through its own view (2026-11-18):
            // the bar is player-toggled now, so suppression only
            // hides it (and its MENU button) — the player's
            // open/closed choice survives. The whole lair visit
            // suppresses it (Patrick 2026-11-24), so a fight
            // ending back at the enter screen keeps it suppressed
            // while the lair stays open.
            SuppressNav(fight || _visible);
            if (_bossHpText != null && _bossHpText.transform.parent is RectTransform barRt)
            {
                // Fight height: level with the DEV button (Patrick
                // 2026-11-11). DEV is a canvas child at canvas
                // y 0.88-0.93, but this HUD lives inside the lair
                // panel, which spans only part of the canvas — so
                // in fight mode the stack is placed by CANVAS
                // fraction, converted to panel anchors at runtime
                // (FightAnchorY). The fixed panel fractions tuned
                // in the Editor (bar 1.04-1.12) assumed a 1080-unit
                // canvas; on the phone the canvas is ~978 units
                // tall, the panel top sits at ~0.94 of the screen,
                // and those fractions pushed the bar off the top
                // edge, clipping it (Patrick's phone screenshot,
                // 2026-11-12). The fallback values are the old
                // Editor fractions, used only if geometry is
                // somehow unavailable.
                barRt.anchorMin = fight
                    ? new Vector2(0.22f, FightAnchorY(0.8785f, 1.04f))
                    : new Vector2(0.22f, 0.845f);
                barRt.anchorMax = fight
                    ? new Vector2(0.78f, FightAnchorY(0.9319f, 1.12f))
                    : new Vector2(0.78f, 0.90f);
            }
            SetHudRect(_turnOrderText,
                fight ? new Vector2(0.22f, FightAnchorY(0.8319f, 0.97f)) : new Vector2(0.22f, 0.78f),
                fight ? new Vector2(0.78f, FightAnchorY(0.8719f, 1.03f)) : new Vector2(0.78f, 0.84f));
            // The intent icon row took the old intent line's
            // band (2026-12-01); _turnIntentText is now the
            // smaller boss-status line just under the row.
            SetHudRect(_turnIntentText,
                fight ? new Vector2(0.22f, FightAnchorY(0.7335f, 0.6575f)) : new Vector2(0.22f, 0.6575f),
                fight ? new Vector2(0.78f, FightAnchorY(0.7650f, 0.69f)) : new Vector2(0.78f, 0.69f));
            if (_intentRowRt != null)
            {
                _intentRowRt.anchorMin = fight
                    ? new Vector2(0.305f, FightAnchorY(0.7665f, 0.6925f))
                    : new Vector2(0.305f, 0.6925f);
                _intentRowRt.anchorMax = fight
                    ? new Vector2(0.695f, FightAnchorY(0.8270f, 0.775f))
                    : new Vector2(0.695f, 0.775f);
                _intentRowRt.offsetMin = Vector2.zero;
                _intentRowRt.offsetMax = Vector2.zero;
            }
            SetHudRect(_warningText,
                fight ? new Vector2(0.25f, FightAnchorY(0.7185f, 0.80f)) : new Vector2(0.25f, 0.605f),
                fight ? new Vector2(0.75f, FightAnchorY(0.7985f, 0.92f)) : new Vector2(0.75f, 0.725f));
        }

        // Converts a canvas-height fraction (0 = screen bottom,
        // 1 = screen top) into a panel-relative anchor Y for the
        // fight HUD, measured from the lair panel's real rect:
        // anchorY = (fraction * canvasHeight - panelBottom) /
        // panelHeight. On the Editor's 1080-unit canvas this
        // reproduces the hand-tuned panel fractions exactly
        // (bar 1.04-1.12 etc.); on the phone's shorter canvas it
        // keeps the stack at the same SCREEN height instead of
        // overshooting the top. Falls back to the given
        // Editor-tuned panel fraction when geometry is missing.
        private float FightAnchorY(float canvasFraction, float fallback)
        {
            if (_root == null) return fallback;
            var panelRt = _root.GetComponent<RectTransform>();
            if (panelRt == null) return fallback;
            var canvas = _root.GetComponentInParent<Canvas>();
            if (canvas == null) return fallback;
            var canvasRt = canvas.GetComponent<RectTransform>();
            if (canvasRt == null) return fallback;
            float panelHeight = panelRt.rect.height;
            float canvasHeight = canvasRt.rect.height;
            if (panelHeight <= 0f || canvasHeight <= 0f) return fallback;
            var corners = new Vector3[4];
            panelRt.GetWorldCorners(corners);
            return (canvasFraction * canvasHeight - corners[0].y) / panelHeight;
        }

        private static void SetHudRect(Text label, Vector2 min, Vector2 max)
        {
            if (label == null) return;
            var rt = label.GetComponent<RectTransform>();
            if (rt == null) return;
            rt.anchorMin = min;
            rt.anchorMax = max;
        }

        // ============ Boss intent icon row (2026-12-01) ============
        // Five ability icons in a horizontal row where the
        // intent text line used to sit, plus an info button
        // that opens a legend. States: gold plate = the boss's
        // next action is a basic strike; red plate = the
        // ability lands this turn; a number badge = boss turns
        // until it fires; dimmed = counting down; near-black =
        // spent (drone waves). Icons load from
        // Resources/Textures/BossIntent — a letter on the plate
        // stands in until the icon pack is installed, so a
        // code-only pull is always safe.

        private static Sprite IntentIconSprite(string texture)
        {
            var tex = Resources.Load<Texture2D>("Textures/BossIntent/" + texture);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f));
        }

        private static Sprite IntentDiscSprite()
        {
            if (_intentDisc != null) return _intentDisc;
            int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var center = new Vector2(size / 2f, size / 2f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center) / (size / 2f);
                    float a = Mathf.Clamp01(1.15f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            tex.Apply();
            _intentDisc = Sprite.Create(tex, new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f));
            return _intentDisc;
        }

        private IntentSlot BuildIntentSlot(Transform parent, string name,
            string texture, string letter, int cell)
        {
            var slot = new IntentSlot();
            var root = new GameObject("Intent" + name);
            root.transform.SetParent(parent, false);
            var rt = root.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(cell / 6f, 0f);
            rt.anchorMax = new Vector2((cell + 1) / 6f, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            slot.Root = root;
            slot.Plate = PlatePiece(root.transform, "Plate", UIHelpers.Hex("#12283F"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(-42f, -42f), new Vector2(42f, 42f));
            slot.Icon = PlatePiece(slot.Plate.transform, "Icon", Color.white,
                Vector2.zero, Vector2.one,
                new Vector2(3f, 3f), new Vector2(-3f, -3f));
            var sprite = IntentIconSprite(texture);
            slot.HasSprite = sprite != null;
            if (slot.HasSprite) slot.Icon.sprite = sprite;
            else
            {
                slot.Icon.color = new Color(1f, 1f, 1f, 0f);
                slot.Letter = UIHelpers.LabelInRect(slot.Plate.gameObject, "Letter",
                    letter, 27, Color.white, new Rect(0f, 0f, 1f, 1f),
                    TextAnchor.MiddleCenter);
                slot.Letter.raycastTarget = false;
            }
            var badge = new GameObject("Badge");
            badge.transform.SetParent(slot.Plate.transform, false);
            var badgeRt = badge.AddComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(0.66f, -0.04f);
            badgeRt.anchorMax = new Vector2(1.08f, 0.38f);
            badgeRt.offsetMin = Vector2.zero;
            badgeRt.offsetMax = Vector2.zero;
            var badgeImg = badge.AddComponent<Image>();
            badgeImg.sprite = IntentDiscSprite();
            badgeImg.color = UIHelpers.Hex("#10203A");
            badgeImg.raycastTarget = false;
            slot.Badge = badge;
            slot.BadgeText = UIHelpers.LabelInRect(badge, "N", "", 18, Color.white,
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            slot.BadgeText.fontStyle = FontStyle.Bold;
            slot.BadgeText.raycastTarget = false;
            badge.SetActive(false);
            return slot;
        }

        private void BuildIntentRow()
        {
            var row = new GameObject("IntentRow");
            row.transform.SetParent(_turnHud.transform, false);
            _intentRowRt = row.AddComponent<RectTransform>();
            _intentRowRt.anchorMin = new Vector2(0.305f, 0.6925f);
            _intentRowRt.anchorMax = new Vector2(0.695f, 0.775f);
            _intentRowRt.offsetMin = Vector2.zero;
            _intentRowRt.offsetMax = Vector2.zero;

            _intentSlots = new IntentSlot[5];
            _intentSlots[0] = BuildIntentSlot(row.transform, "Strike", "Strike", "S", 0);
            _intentSlots[1] = BuildIntentSlot(row.transform, "Sweep", "Sweep", "W", 1);
            _intentSlots[2] = BuildIntentSlot(row.transform, "Slam", "Slam", "G", 2);
            _intentSlots[3] = BuildIntentSlot(row.transform, "Barrage", "Barrage", "R", 3);
            _intentSlots[4] = BuildIntentSlot(row.transform, "Drones", "Drones", "D", 4);

            // Info button in the last cell: the slot builder
            // gives the plate and icon; add the Button on top.
            var info = BuildIntentSlot(row.transform, "Info", "Info", "i", 5);
            info.Plate.raycastTarget = true;
            var infoBtn = info.Plate.gameObject.AddComponent<Button>();
            infoBtn.targetGraphic = info.Plate;
            infoBtn.onClick.AddListener(OnIntentInfoClicked);

            BuildIntentLegend();
        }

        private void BuildIntentLegend()
        {
            _intentLegend = UIHelpers.Panel(_turnHud, "IntentLegend",
                new Color(0.03f, 0.07f, 0.13f, 0.97f),
                new Vector2(0.26f, 0.28f), new Vector2(0.74f, 0.70f),
                Vector2.zero, Vector2.zero);
            var header = UIHelpers.LabelInRect(_intentLegend, "Header",
                "BOSS INTENT — what Morbius 3 will do", 18, Color.white,
                new Rect(0.04f, 0.90f, 0.90f, 0.97f), TextAnchor.UpperLeft);
            header.raycastTarget = false;
            var close = UIHelpers.Button(_intentLegend, "LegendClose", "X", 16,
                UIHelpers.Hex("#1A3450"), Color.white);
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.925f, 0.895f);
            closeRt.anchorMax = new Vector2(0.98f, 0.965f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            close.onClick.AddListener(OnIntentInfoClicked);

            string[,] rows =
            {
                { "Strike", "S", "<b>Basic Strike</b> — hits the weakest hero, or the hero Taunting it." },
                { "Sweep", "W", "<b>Thermal Sweep</b> — hits ALL heroes at reduced damage. Every 3rd boss turn." },
                { "Slam", "G", "<b>Seismic Slam</b> — telegraphed one turn, then lands on ALL heroes. Every 5th boss turn." },
                { "Barrage", "R", "<b>Rocket Barrage</b> — locks onto the weakest hero and fires next turn for heavy damage. Taunt can't redirect it. Stage 13+." },
                { "Drones", "D", "<b>Drone Waves</b> — at 50% HP the boss launches two drones. Stage 10+: a second wave at 25% HP." },
            };
            for (int i = 0; i < 5; i++)
            {
                float top = 0.885f - i * 0.145f;
                float bottom = top - 0.135f;
                float mid = (top + bottom) / 2f;
                var mini = PlatePiece(_intentLegend.transform, "LegendIcon" + i,
                    UIHelpers.Hex("#12283F"),
                    new Vector2(0.055f, mid), new Vector2(0.055f, mid),
                    new Vector2(-20f, -20f), new Vector2(20f, 20f));
                var sprite = IntentIconSprite(rows[i, 0]);
                if (sprite != null)
                {
                    var icon = PlatePiece(mini.transform, "Icon", Color.white,
                        Vector2.zero, Vector2.one,
                        new Vector2(3f, 3f), new Vector2(-3f, -3f));
                    icon.sprite = sprite;
                }
                else
                {
                    var letter = UIHelpers.LabelInRect(mini.gameObject, "Letter",
                        rows[i, 1], 18, Color.white, new Rect(0f, 0f, 1f, 1f),
                        TextAnchor.MiddleCenter);
                    letter.raycastTarget = false;
                }
                var text = UIHelpers.LabelInRect(_intentLegend, "LegendRow" + i,
                    rows[i, 2], 15, UIHelpers.Hex("#D6EAF8"),
                    new Rect(0.11f, bottom, 0.97f, top), TextAnchor.UpperLeft);
                text.raycastTarget = false;
                text.verticalOverflow = VerticalWrapMode.Overflow;
            }
            var footer = UIHelpers.LabelInRect(_intentLegend, "Footer",
                "The number on an icon = boss turns until it fires. A red frame = it lands this turn.",
                14, UIHelpers.Hex("#90CAF9"),
                new Rect(0.04f, 0.02f, 0.96f, 0.09f), TextAnchor.MiddleCenter);
            footer.raycastTarget = false;
            _intentLegend.SetActive(false);
        }

        private void OnIntentInfoClicked()
        {
            if (_intentLegend != null)
                _intentLegend.SetActive(!_intentLegend.activeSelf);
        }

        // ------------------------------------------------
        // Boss Strategy page (Patrick 2026-12-07): a
        // standing reference off the lair door — how the
        // fight flows, the intent icons, the machine's
        // tricks, the climb, and what victory pays. It
        // carries the whole fight lesson: Tour 3's last
        // beat points here and ends when the page opens,
        // and there is no post-fight debrief.

        private GameObject _strategyContent;
        private ScrollRect _strategyScroll;

        private void BuildStrategyPage()
        {
            _strategyPage = UIHelpers.Panel(_root, "BossGuidePage",
                new Color(0.03f, 0.07f, 0.16f, 0.97f),
                new Vector2(0.10f, 0.03f), new Vector2(0.90f, 0.97f),
                Vector2.zero, Vector2.zero);
            var header = UIHelpers.LabelInRect(_strategyPage, "GuideHeader",
                "BOSS GUIDE — MORBIUS 3", 34, UIHelpers.Hex("#FFD166"),
                new Rect(0.035f, 0.925f, 0.80f, 0.985f), TextAnchor.UpperLeft);
            header.raycastTarget = false;
            var close = UIHelpers.Button(_strategyPage, "GuideClose", "CLOSE", 20,
                UIHelpers.Hex("#1A3450"), Color.white);
            var closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(0.855f, 0.915f);
            closeRt.anchorMax = new Vector2(0.965f, 0.98f);
            closeRt.offsetMin = Vector2.zero;
            closeRt.offsetMax = Vector2.zero;
            close.onClick.AddListener(CloseStrategyPage);

            // Scrollable body (Patrick 2026-12-07): the
            // fixed grid's print was too small, so the
            // page now runs at reading size and scrolls
            // (the hero rail's ScrollRect pattern).
            var scrollGo = new GameObject("GuideScroll");
            scrollGo.transform.SetParent(_strategyPage.transform, false);
            var scrollRt = scrollGo.AddComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.02f, 0.025f);
            scrollRt.anchorMax = new Vector2(0.98f, 0.905f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _strategyScroll = scroll;

            var viewportGo = new GameObject("Viewport");
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewportRt = viewportGo.AddComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = Vector2.zero;
            viewportRt.offsetMax = Vector2.zero;
            var viewportImg = viewportGo.AddComponent<Image>();
            // Opaque, page-coloured: the Mask's stencil
            // follows this graphic's alpha, so a
            // transparent viewport would clip the whole
            // body away (the hero rail uses alpha 1).
            viewportImg.color = new Color(0.03f, 0.07f, 0.16f, 1f);
            var mask = viewportGo.AddComponent<Mask>();
            mask.showMaskGraphic = false;
            scroll.viewport = viewportRt;

            _strategyContent = new GameObject("Content");
            _strategyContent.transform.SetParent(viewportGo.transform, false);
            var contentRt = _strategyContent.AddComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0, 1);
            contentRt.anchorMax = new Vector2(1, 1);
            contentRt.pivot = new Vector2(0.5f, 1);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var layout = _strategyContent.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10;
            layout.padding = new RectOffset(16, 16, 14, 14);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = _strategyContent.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = contentRt;

            StrategyTitle("HOW THE FIGHT FLOWS");
            StrategyCard(140f, null, null, 24,
                "<b>1 · YOUR ORDERS</b> — Each round, every living officer gets one order: a plain Attack, or one of their skills (each skill has a cooldown). Tap the machine — or a drone — to pick a target.");
            StrategyCard(125f, null, null, 24,
                "<b>2 · THE ROUND PLAYS</b> — Officers and the machine act in speed order. Fallen officers earn no XP — keep everyone standing.");
            StrategyCard(125f, null, null, 24,
                "<b>3 · TWENTY ROUNDS</b> — Drop it within 20 rounds. Run out and the fight is lost — and a loss costs nothing but the energy.");

            // The intent cards run two to a row
            // (Patrick 2026-12-09): the single column
            // was mostly air at reading size.
            StrategyTitle("READING ITS INTENT");
            var intentRow1 = StrategyRow(230f);
            StrategyCardInto(intentRow1.transform, 0f, "Strike", "S", 24,
                "<b>BASIC ATTACK</b> — Strikes your lowest-health officer. A Taunt can pull it onto the tank.", 0.20f);
            StrategyCardInto(intentRow1.transform, 0f, "Slam", "G", 24,
                "<b>SEISMIC SLAM</b> — It charges one turn, then slams EVERY hero. See it charging: shields up, heals ready.", 0.20f);
            var intentRow2 = StrategyRow(285f);
            StrategyCardInto(intentRow2.transform, 0f, "Sweep", "W", 24,
                "<b>THERMAL SWEEP</b> — Every third boss turn it sweeps the whole line at reduced damage. Out-heal it, or end the fight first.", 0.20f);
            StrategyCardInto(intentRow2.transform, 0f, "Barrage", "R", 24,
                "<b>ROCKET BARRAGE · STAGE 13+</b> — Locks onto your lowest-health officer and fires next turn for heavy damage. Taunt can't move it — but if the marked officer falls first, it fizzles.", 0.20f);
            var intentRow3 = StrategyRow(335f);
            StrategyCardInto(intentRow3.transform, 0f, "Drones", "D", 24,
                "<b>DRONE WAVES</b> — At half health it launches two drones; stage 10+, a second wave at quarter health. Standard shoots the weakest, Suppressor strips DEF, Support (stage 12+) cleanses and armours the machine — kill it first.", 0.20f);
            StrategyCardInto(intentRow3.transform, 0f, null, "V", 24,
                "<b>CORE VENT</b> — After the drones launch, its core vents: the machine takes +25% damage until it acts. Melee officers standing in the vent take burn.", 0.20f);

            StrategyCard(175f, null, null, 24,
                "<b>THE CLIMB</b> — The machine hardens as you climb: from stage 5 it fights dirtier, and around stage 6 it becomes a wall for officers without real gear. The road up is a loop: farm the stages you can beat, scrap the spares, level the keepers, climb again.");
            StrategyCard(175f, null, null, 24,
                "<b>WHAT VICTORY PAYS</b> — One piece of gear, every time (stage 15: a 4★ piece, guaranteed) · experience for every officer left standing · Biomass, Alloy and Helium-3, scaling with the stage · 30% of the entry energy back. Defeat pays nothing and costs only the energy.");

            var foot = UIHelpers.LabelInRect(_strategyContent, "GuideFooter",
                "Levels make an officer ready. Gear makes them dangerous.",
                21, UIHelpers.Hex("#FFD166"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleCenter);
            foot.raycastTarget = false;
            var footLe = foot.gameObject.AddComponent<LayoutElement>();
            footLe.preferredHeight = 44f;
            _strategyPage.SetActive(false);

            // Tour 3's cue on the BOSS GUIDE button:
            // the gear panel's chevron pattern (a point-
            // anchored label Update moves each frame).
            _strategyChevron = UIHelpers.LabelInRect(_root, "StrategyGuideChevron", "▼", 44,
                UIHelpers.Hex("#FFD54A"), new Rect(0.5f, 0.5f, 0.5f, 0.5f), TextAnchor.MiddleCenter);
            _strategyChevron.raycastTarget = false;
            _strategyChevron.horizontalOverflow = HorizontalWrapMode.Overflow;
            _strategyChevron.verticalOverflow = VerticalWrapMode.Overflow;
            var srt = _strategyChevron.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.sizeDelta = new Vector2(70f, 50f);
            _strategyChevron.gameObject.SetActive(false);
        }

        private void StrategyTitle(string text)
        {
            var t = UIHelpers.LabelInRect(_strategyContent, "GuideSection",
                text, 28, UIHelpers.Hex("#7FD4FF"),
                new Rect(0f, 0f, 1f, 1f), TextAnchor.MiddleLeft);
            t.raycastTarget = false;
            var le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;
        }

        private void StrategyCard(float height, string iconKey, string iconLetter,
            int fontSize, string text)
        {
            StrategyCardInto(_strategyContent.transform, height, iconKey,
                iconLetter, fontSize, text, -1f);
        }

        private GameObject StrategyRow(float height)
        {
            var row = new GameObject("GuideRow");
            row.transform.SetParent(_strategyContent.transform, false);
            row.AddComponent<RectTransform>();
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            var le = row.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.flexibleWidth = 1f;
            return row;
        }

        private void StrategyCardInto(Transform parent, float height, string iconKey, string iconLetter,
            int fontSize, string text, float labelX)
        {
            var card = new GameObject("GuideCard");
            card.transform.SetParent(parent, false);
            card.AddComponent<RectTransform>();
            var cardImg = card.AddComponent<Image>();
            cardImg.color = UIHelpers.Hex("#131F38");
            cardImg.raycastTarget = false;
            var cardLe = card.AddComponent<LayoutElement>();
            if (height > 0f) cardLe.preferredHeight = height;
            cardLe.flexibleWidth = 1f;
            bool hasIcon = iconKey != null || iconLetter != null;
            if (hasIcon)
            {
                var plate = PlatePiece(card.transform, "IconPlate",
                    UIHelpers.Hex("#12283F"),
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(10f, -34f), new Vector2(74f, 34f));
                var sprite = iconKey != null ? IntentIconSprite(iconKey) : null;
                if (sprite != null)
                {
                    var icon = PlatePiece(plate.transform, "Icon", Color.white,
                        Vector2.zero, Vector2.one,
                        new Vector2(4f, 4f), new Vector2(-4f, -4f));
                    icon.sprite = sprite;
                }
                else
                {
                    var letter = UIHelpers.LabelInRect(plate.gameObject, "Letter",
                        iconLetter, 30, Color.white, new Rect(0f, 0f, 1f, 1f),
                        TextAnchor.MiddleCenter);
                    letter.raycastTarget = false;
                }
            }
            float textX = labelX >= 0f ? labelX : (hasIcon ? 0.085f : 0.03f);
            var label = UIHelpers.LabelInRect(card, "Text", text, fontSize,
                UIHelpers.Hex("#D6EAF8"),
                new Rect(textX, 0.05f, 0.975f, 0.95f),
                TextAnchor.UpperLeft);
            label.raycastTarget = false;
            label.verticalOverflow = VerticalWrapMode.Overflow;
        }

        private void OpenStrategyPage()
        {
            if (_strategyPage == null) return;
            StrategyPageOpened = true;
            _strategyPage.SetActive(true);
            _strategyPage.transform.SetAsLastSibling();
            if (_strategyContent != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(
                    _strategyContent.GetComponent<RectTransform>());
            if (_strategyScroll != null)
                _strategyScroll.verticalNormalizedPosition = 1f;
        }

        private void CloseStrategyPage()
        {
            if (_strategyPage != null) _strategyPage.SetActive(false);
        }

        private void TickStrategyGuide()
        {
            if (_strategyChevron == null) return;
            bool show = TourGuideStrategy && _visible && _selectMode
                && _strategyButton != null
                && (_strategyPage == null || !_strategyPage.activeSelf);
            _strategyChevron.gameObject.SetActive(show);
            if (!show) return;
            _strategyChevron.transform.SetAsLastSibling();
            var parent = _strategyChevron.rectTransform.parent as RectTransform;
            if (parent == null) return;
            var btnRt = _strategyButton.GetComponent<RectTransform>();
            var lp = parent.InverseTransformPoint(btnRt.position);
            float halfH = btnRt.rect.height * 0.5f
                * (btnRt.lossyScale.y / Mathf.Max(0.0001f, parent.lossyScale.y));
            float bob = Mathf.Sin(Time.unscaledTime * 3.2f) * 5f;
            _strategyChevron.rectTransform.anchoredPosition =
                new Vector2(lp.x, lp.y + halfH + 30f + bob);
        }

        private void SetIntentSlot(IntentSlot slot, IntentSlotState state, int badge)
        {
            if (slot == null) return;
            switch (state)
            {
                case IntentSlotState.Next: slot.Plate.color = UIHelpers.Hex("#8A6D1F"); break;
                case IntentSlotState.Armed: slot.Plate.color = UIHelpers.Hex("#B71C1C"); break;
                case IntentSlotState.Pending: slot.Plate.color = UIHelpers.Hex("#1A3450"); break;
                case IntentSlotState.Spent: slot.Plate.color = UIHelpers.Hex("#0A0F16"); break;
                default: slot.Plate.color = UIHelpers.Hex("#12283F"); break;
            }
            Color tint = state == IntentSlotState.Cooling
                ? new Color(0.38f, 0.45f, 0.60f, 1f)
                : state == IntentSlotState.Spent
                    ? new Color(0.16f, 0.18f, 0.22f, 1f)
                    : Color.white;
            if (slot.HasSprite) slot.Icon.color = tint;
            else if (slot.Letter != null) slot.Letter.color = tint;
            bool showBadge = badge >= 1;
            slot.Badge.SetActive(showBadge);
            if (showBadge) slot.BadgeText.text = badge.ToString();
        }

        private void RefreshIntentIcons(TurnBasedBossFight.BossIntent it)
        {
            if (_intentSlots == null || it == null) return;
            SetIntentSlot(_intentSlots[0],
                it.StrikeNext ? IntentSlotState.Next : IntentSlotState.Cooling, -1);
            SetIntentSlot(_intentSlots[1],
                it.SweepIn == 0 ? IntentSlotState.Armed : IntentSlotState.Cooling, it.SweepIn);
            SetIntentSlot(_intentSlots[2],
                it.SlamIn == 0 ? IntentSlotState.Armed : IntentSlotState.Cooling, it.SlamIn);
            var barrage = _intentSlots[3];
            barrage.Root.SetActive(it.BarragePresent);
            if (it.BarragePresent)
                SetIntentSlot(barrage,
                    it.BarrageIn == 0 ? IntentSlotState.Armed : IntentSlotState.Cooling,
                    it.BarrageIn);
            SetIntentSlot(_intentSlots[4],
                it.DronesSpent ? IntentSlotState.Spent
                : it.DronesImminent ? IntentSlotState.Armed
                : IntentSlotState.Pending, -1);
        }

        private void OnSurrenderClicked()
        {
            if (_turnFight == null || _turnFight.Finished) return;
            if (Time.time <= _surrenderArmUntil)
            {
                _surrenderArmUntil = 0f;
                if (_surrenderLabel != null) _surrenderLabel.text = "Surrender";
                _turnFight.Surrender();
            }
            else
            {
                _surrenderArmUntil = Time.time + 4f;
                if (_surrenderLabel != null) _surrenderLabel.text = "Sure?";
            }
        }

        private void StartTurnBasedFight(EncounterDefinition boss)
        {
            var heroIndices = new List<int>(_selectedHeroIndices);
            _activeHeroIndices = heroIndices;
            _fighting = true;
            RefreshFightButton();
            // Stand the staged heroes down (the fight builds
            // its own figures at the same spots).
            RefreshHeroFigures();
            SetSelectMode(false);
            if (_headerGo != null) _headerGo.SetActive(false);
            if (_bottomGo != null) _bottomGo.SetActive(false);
            PresentSceneForMode();

            if (!_controller.Expeditions.TryStartHeroesTurnBased(boss, heroIndices, out var squad, out var reason, allowLockedTier: true))
            {
                _fighting = false;
                SetSelectMode(true);
                if (_headerGo != null) _headerGo.SetActive(true);
                if (_bottomGo != null) _bottomGo.SetActive(true);
                _resultText.text = reason;
                RefreshFightButton();
                RefreshHeroFigures();
                return;
            }
            _controller.SaveGame();
            _controller.NotifyChanged();

            _turnEncounter = boss;
            _turnSquad = squad;
            _bossPhase = 1;
            var heroes = BuildTurnHeroes(squad);

            var spawn = boss.Spawns[0];
            float scale = BossScale(_controller.State.NexusLevel, boss.RequiredNexusLevel);
            int bossHp = Mathf.RoundToInt(spawn.Health * scale);
            int bossAtk = Mathf.RoundToInt(spawn.Attack * scale);
            int bossDef = Mathf.RoundToInt(spawn.Defense * scale);
            // Ladder escalation (2026-11-28): from stage 5 the
            // calibrated per-stage stat multiplier applies on
            // top of the Nexus scale (escalation design §6 —
            // hand-tuned per stage: the ungeared wall lands at
            // stage 6, and a fully geared team still faces a
            // real stage 15; absolute stats rise every stage
            // because the base growth outruns the table's
            // gentle decline).
            float escMult = EscalationMultiplier(_selectedBossLevel);
            if (escMult != 1f)
            {
                bossHp = Mathf.RoundToInt(bossHp * escMult);
                bossAtk = Mathf.RoundToInt(bossAtk * escMult);
                bossDef = Mathf.RoundToInt(bossDef * escMult);
            }

            var fightGo = new GameObject("TurnBasedBossFight");
            fightGo.transform.SetParent(_sceneRoot.transform, false);
            _turnFight = fightGo.AddComponent<TurnBasedBossFight>();
            _turnFight.OnChanged += RefreshTurnPanel;
            _turnFight.OnPhase2 += OnTurnPhase2;
            _turnFight.OnHeroHeavyHit += OnHeroHeavyHit;
            _turnFight.OnEnded += OnTurnFightEnded;
            _turnActive = true;
            OnFightStarted?.Invoke();
            // Turn-fight framing: the realtime camera leaves the
            // heroes at the very bottom of the frame — pull the
            // camera up and back a little and aim it down the
            // tube so the whole squad reads clearly above the
            // slim HUD. PresentSceneForMode restores the
            // standard framings on the next Show. Raised and
            // re-aimed in the 2x boss package (2026-11-11) so the
            // 17.8-unit boss stays in frame — but the camera stays
            // at z -26, INSIDE the wall ring: z -40 put it inside
            // the south wall and the view was solid rock. Aimed a
            // touch higher again the same evening: at 6x the boss's
            // head reached into the boss HP bar's screen band, so
            // the aim point rose (y 6.5) and the boss sits ~4%
            // lower in frame, head clear of the bar. Aim 7.2 with
            // the fight-chrome change: the bar stack rides higher
            // while the menus are hidden, so the boss drops a
            // touch more to stay clear of it.
            var cam = Camera.main;
            if (cam != null)
            {
                // Cavernous pass (2026-12-04, Patrick):
                // widened to FOV 72 (set here, before the
                // fight camera captures its home, so every
                // shot inherits the wider framing), then
                // Framing history (2026-12-04): y 13 / aim 8
                // at z -30 (~9 degrees down) for the chamber
                // passes; the polish pass tilted up (y 14 /
                // aim 10.5 at z -32, ~5 degrees down), and
                // Patrick then asked for MORE tilt ("needs
                // more tilting to see the roof") — now
                // y 15 / aim 13 at z -36, ~3 degrees down:
                // the ceiling dome's core (35.6 degrees up
                // from the old pose, out of frame) sits at
                // ~31 degrees here, inside the ~33-degree
                // top edge, and the deeper pull-back keeps
                // the x2 heroes' feet (~34 degrees below
                // axis) inside the ~39-degree lower edge.
                cam.transform.position = new Vector3(500f, 15f, -36f);
                cam.transform.LookAt(new Vector3(500f, 13f, 6f));
                cam.fieldOfView = 72f;
            }
            if (_bossHpText != null) _bossHpText.text = $"STAGE {_selectedBossLevel}  •  {EncounterCatalog.BossName}  {bossHp} / {bossHp}";
            SetBossBarFraction(1f);
            if (_hudRoot != null) _hudRoot.SetActive(true);
            if (_turnHud != null) _turnHud.SetActive(true);
            if (_intentLegend != null) _intentLegend.SetActive(false);
            SetFightChrome(true);
            _actionBarOpen = false;
            _barForHero = -1;
            _surrenderArmUntil = 0f;
            if (_surrenderLabel != null) _surrenderLabel.text = "Surrender";
            if (_turnHudRoutine != null) StopCoroutine(_turnHudRoutine);
            _turnHudRoutine = StartCoroutine(TurnHudRoutine());
            EnsureMechBand();
            ResetMechBossPose();
            _turnFight.DroneVisualIsWalker = _walkerDroneTemplate != null;
            _turnFight.Begin(heroes, bossHp, bossAtk, bossDef, _selectedBossLevel, scale,
                _aresRoot.transform, _aresVisual.transform, _slamRing,
                _walkerDroneTemplate != null ? _walkerDroneTemplate : _droneTemplate);
        }

        // The turn-based combatants: the same figures as the
        // real-time fight (hero models when installed), entering
        // from the arena's south gate — but no real-time combatant
        // component; TurnBasedBossFight moves them.
        private List<TurnHeroState> BuildTurnHeroes(List<SquadCombatant> squad)
        {
            CleanupTurnFigures();
            var heroes = new List<TurnHeroState>();
            var xSpots = TeamSpots(squad.Count);
            for (int s = 0; s < squad.Count && s < xSpots.Length; s++)
            {
                var member = squad[s];
                var color = HeroColorFor(member.Definition.Id);
                var fig = BuildCombatFigure(member.Definition, color);
                fig.transform.localScale = Vector3.one * TurnHeroScale;
                fig.transform.SetParent(_sceneRoot.transform, false);
                // Hero line at z -14 (cavernous pass,
                // 2026-12-04, Patrick): 24 units of floor
                // between the squad and the mech at z +10, so
                // the chamber reads as a cavern, not a room.
                // The line moved -2 -> -8 -> -14 across the
                // day's passes; the terrain's flat zone covers
                // z -18..+14 and the platform ring was
                // recentred to (0, -5) r 13 to keep wrapping it.
                fig.transform.position = new Vector3(500f + xSpots[s], 0f, -14f);
                _turnFigures.Add(fig);
                // Invisible tap target: tapping the acting hero
                // opens their action bar (Update raycasts these).
                var hitArea = new GameObject("HeroHitArea");
                hitArea.transform.SetParent(fig.transform, false);
                hitArea.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                var hitCollider = hitArea.AddComponent<BoxCollider>();
                hitCollider.size = new Vector3(2.4f, 3.4f, 2.4f);
                BuildTurnBar(fig, member.Unit.Level);
                float hpMult = 1f, atkMult = 1f, defMult = 1f;
                if (_controller.Research != null)
                    _controller.Research.ClassMultipliers(member.Definition.Class, out hpMult, out atkMult, out defMult);
                int level = member.Unit.Level;
                int maxHp = Mathf.RoundToInt(UnitStats.ScaledHealth(member.Definition, level) * hpMult);
                int atk = Mathf.RoundToInt(UnitStats.ScaledAttack(member.Definition, level) * atkMult);
                int def = Mathf.RoundToInt(UnitStats.ScaledDefense(member.Definition, level) * defMult);
                // Gear (2026-11-28): equipped pieces apply
                // after research — percentage first, then flat
                // (GearService.ApplyBonuses, the same formula
                // camps and the Heroes menu use) — and Speed /
                // ACC / RES ride along for the turn order and
                // the escalation's debuff math.
                // DEV kit (Patrick 2026-11-30): while a kit
                // is active its calibrated template REPLACES
                // the hero's real gear bonuses for this
                // fight — inventory and save untouched.
                // (BonusesForHero holds the gate.)
                var gearBonuses = BonusesForHero(member.Definition.Id);
                GearService.ApplyBonuses(gearBonuses, ref maxHp, ref atk, ref def);
                heroes.Add(new TurnHeroState
                {
                    Member = member,
                    Figure = fig,
                    MaxHp = maxHp,
                    Atk = atk,
                    Def = def,
                    Speed = UnitStats.ScaledSpeed(member.Definition, level) + gearBonuses.Speed,
                    Accuracy = gearBonuses.Accuracy,
                    Resistance = gearBonuses.Resistance,
                    SkillRanks = BuildSkillRanks(member.Definition.Id),
                });
            }
            return heroes;
        }

        // Skill ranks (2026-12-12): the hero's rank per
        // skill slot, in SkillCatalog.ForHero order, read
        // live at combatant creation — a replay therefore
        // re-runs with the ranks the account holds NOW, the
        // same live-state property gear already had.
        private int[] BuildSkillRanks(UnitId heroId)
        {
            var ranks = new[] { 1, 1, 1 };
            if (_controller == null || _controller.SkillProgress == null) return ranks;
            var skills = SkillCatalog.ForHero(heroId);
            if (skills == null) return ranks;
            for (int i = 0; i < skills.Length && i < ranks.Length; i++)
                if (skills[i] != null) ranks[i] = _controller.SkillProgress.RankOf(skills[i].Id);
            return ranks;
        }

        // Floating health bar above a turn hero (Patrick,
        // 2026-11-10): a dark backing box + a fill that shrinks
        // from the right as HP drops (green -> yellow -> red),
        // plus a pale shield segment while a shield is up.
        // Parented to the scene, not the figure, so it stays
        // level when a hero lunges or falls; Update() keeps it
        // hovering over the figure.
        private void BuildTurnBar(GameObject fig, int level)
        {
            var root = new GameObject("HeroBar");
            root.transform.SetParent(_sceneRoot.transform, false);
            root.transform.position = fig.transform.position + new Vector3(0f, 3.55f * TurnHeroScale, 0f);
            root.transform.localScale = Vector3.one * TurnHeroScale;

            var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bg.name = "BarBg";
            bg.transform.SetParent(root.transform, false);
            bg.transform.localScale = new Vector3(2.2f, 0.30f, 0.08f);
            var bgCol = bg.GetComponent<Collider>();
            if (bgCol != null) Destroy(bgCol);
            SetColor(bg.GetComponent<Renderer>(), UIHelpers.Hex("#0D1420"));

            var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fill.name = "BarFill";
            fill.transform.SetParent(root.transform, false);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.03f);
            fill.transform.localScale = new Vector3(2.04f, 0.20f, 0.10f);
            var fillCol = fill.GetComponent<Collider>();
            if (fillCol != null) Destroy(fillCol);
            var fillRenderer = fill.GetComponent<Renderer>();
            SetColor(fillRenderer, UIHelpers.Hex("#4CAF50"));

            var shield = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shield.name = "BarShield";
            shield.transform.SetParent(root.transform, false);
            shield.transform.localPosition = new Vector3(0f, 0f, -0.07f);
            shield.transform.localScale = new Vector3(2.04f, 0.20f, 0.04f);
            var shieldCol = shield.GetComponent<Collider>();
            if (shieldCol != null) Destroy(shieldCol);
            SetColor(shield.GetComponent<Renderer>(), UIHelpers.Hex("#B3E5FC"));
            shield.SetActive(false);

            // Level tag (Patrick 2026-11-30): the bare level
            // number just left of the bar, about the bar's own
            // height — TextMesh characterSize renders ~5x its
            // face value at fontSize 64 (the damage-number
            // lesson), so the face value stays small. Same
            // recipe as the damage numbers (built-in font,
            // nothing strippable).
            var lvGo = new GameObject("BarLevel");
            lvGo.transform.SetParent(root.transform, false);
            lvGo.transform.localPosition = new Vector3(-1.22f, 0f, -0.05f);
            var lvText = lvGo.AddComponent<TextMesh>();
            lvText.text = level.ToString();
            lvText.fontSize = 64;
            lvText.characterSize = 0.09f;
            lvText.anchor = TextAnchor.MiddleRight;
            lvText.alignment = TextAlignment.Right;
            lvText.fontStyle = FontStyle.Bold;
            lvText.color = UIHelpers.Hex("#BFE3F5");
            if (Camera.main != null)
                lvGo.transform.rotation = Camera.main.transform.rotation;

            // Status tags (Patrick 2026-11-30): two
            // TextMesh lines under the bar — debuffs in
            // red, buffs in teal — refreshed with the bar.
            var statusDebuff = MakeBarTag(root, "BarStatusDebuff", -0.40f, UIHelpers.Hex("#FF8A80"));
            var statusBuff = MakeBarTag(root, "BarStatusBuff", -0.76f, UIHelpers.Hex("#4FE3C1"));

            _turnBars.Add(new TurnHeroBar
            {
                Root = root,
                Figure = fig,
                Fill = fill.transform,
                FillMaterial = fillRenderer.material,
                Shield = shield,
                StatusDebuff = statusDebuff,
                StatusBuff = statusBuff,
            });
        }

        // One centred status line in the level tag's
        // recipe; starts hidden, RefreshTurnBar fills it.
        private static TextMesh MakeBarTag(GameObject parent, string name, float y, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = new Vector3(0f, y, -0.05f);
            var t = go.AddComponent<TextMesh>();
            t.text = "";
            t.fontSize = 64;
            // The bar root rides at TurnHeroScale, but the
            // status text keeps its original absolute size:
            // at full scale the "DEF 3" tags of neighbouring
            // heroes ran together into one strip (Patrick's
            // check video, 2026-12-04).
            t.characterSize = 0.09f / TurnHeroScale;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.fontStyle = FontStyle.Bold;
            t.color = color;
            if (Camera.main != null)
                go.transform.rotation = Camera.main.transform.rotation;
            go.SetActive(false);
            return t;
        }

        private static string JoinStatusTag(string line, string tag)
        {
            return line.Length == 0 ? tag : line + " · " + tag;
        }

        private void RefreshTurnBar(int index, TurnHeroState hero)
        {
            if (index < 0 || index >= _turnBars.Count || hero == null) return;
            var bar = _turnBars[index];
            float frac = hero.MaxHp > 0 ? Mathf.Clamp01((float)hero.Hp / hero.MaxHp) : 0f;
            float w = 2.04f * frac;
            bar.Fill.localScale = new Vector3(Mathf.Max(0.001f, w), 0.20f, 0.10f);
            bar.Fill.localPosition = new Vector3(-(2.04f - w) / 2f, 0f, -0.03f);
            if (bar.FillMaterial != null)
            {
                Color c = frac > 0.5f
                    ? Color.Lerp(UIHelpers.Hex("#F9C74F"), UIHelpers.Hex("#4CAF50"), (frac - 0.5f) * 2f)
                    : Color.Lerp(UIHelpers.Hex("#C62828"), UIHelpers.Hex("#F9C74F"), frac * 2f);
                bar.FillMaterial.color = c;
                if (bar.FillMaterial.HasProperty("_BaseColor")) bar.FillMaterial.SetColor("_BaseColor", c);
            }
            bool showShield = hero.Shield > 0 && hero.Alive;
            bar.Shield.SetActive(showShield);
            if (showShield)
            {
                float sw = 2.04f * Mathf.Clamp01((float)hero.Shield / hero.MaxHp);
                bar.Shield.transform.localScale = new Vector3(Mathf.Max(0.001f, sw), 0.20f, 0.04f);
                bar.Shield.transform.localPosition = new Vector3(-(2.04f - sw) / 2f, 0f, -0.07f);
            }
            // Status tags: debuffs red, buffs teal, each
            // with its rounds remaining (Patrick
            // 2026-11-30). The buff line rides directly
            // under the bar when no debuff line shows.
            if (bar.StatusDebuff != null)
            {
                string line = "";
                if (hero.AtkDownRounds > 0) line = JoinStatusTag(line, "▼ATK " + hero.AtkDownRounds);
                if (hero.DefDownRounds > 0) line = JoinStatusTag(line, "▼DEF " + hero.DefDownRounds);
                if (hero.SpdDownRounds > 0) line = JoinStatusTag(line, "▼SPD " + hero.SpdDownRounds);
                bar.StatusDebuff.text = line;
                bar.StatusDebuff.gameObject.SetActive(line.Length > 0 && hero.Alive);
            }
            if (bar.StatusBuff != null)
            {
                string line = "";
                if (hero.AtkBuffRounds > 0) line = JoinStatusTag(line, "▲ATK " + hero.AtkBuffRounds);
                int defBuff = Mathf.Max(hero.DefBuffRounds, hero.WardDefBuffRounds);
                if (defBuff > 0) line = JoinStatusTag(line, "▲DEF " + defBuff);
                bar.StatusBuff.text = line;
                bool show = line.Length > 0 && hero.Alive;
                bar.StatusBuff.gameObject.SetActive(show);
                if (show)
                {
                    bool debuffShown = bar.StatusDebuff != null && bar.StatusDebuff.gameObject.activeSelf;
                    bar.StatusBuff.transform.localPosition = new Vector3(0f, debuffShown ? -0.76f : -0.40f, -0.05f);
                }
            }
        }

        private void CleanupTurnFigures()
        {
            foreach (var fig in _turnFigures)
            {
                if (fig != null) Destroy(fig);
            }
            _turnFigures.Clear();
            foreach (var bar in _turnBars)
            {
                if (bar.Root != null) Destroy(bar.Root);
            }
            _turnBars.Clear();
        }

        private TurnHeroState SelectedHeroState()
        {
            if (_turnFight == null) return null;
            int idx = _turnFight.SelectedHero;
            if (idx < 0 || idx >= _turnFight.Heroes.Count) return null;
            return _turnFight.Heroes[idx];
        }

        // "Commander Elena Reyes" -> "Reyes" for the order strip;
        // drones and the boss keep their short names as-is.
        private static string ShortHeroName(string full)
        {
            if (string.IsNullOrEmpty(full)) return full;
            if (full.StartsWith("Drone") || full == EncounterCatalog.BossShortName) return full;
            int idx = full.LastIndexOf(' ');
            return idx >= 0 ? full.Substring(idx + 1) : full;
        }

        // Tapping a hero (the 3D figure or their chip) used
        // to open and close the action bar; the fan opens for
        // the acting hero on its own now (Patrick, 2026-11-19),
        // so a tap just refreshes the panel.
        private void OnHeroTapped(int heroIndex)
        {
            RefreshTurnPanel();
        }

        // Enemy targeting by tapping the figures themselves
        // (Patrick 2026-12-04 — replaces the target button
        // row): while an attack waits for a target, a tap that
        // lands on the boss or a living drone chooses it; a
        // tap that lands on a hero or on empty ground cancels
        // back to the action fan. The tap resolves on release
        // (a press that drags still orbits the camera and
        // cancels nothing). Drones win over the boss (see
        // PickEnemyTarget), and a hero in front blocks the
        // enemy behind them. Every living drone is tappable —
        // the old row only ever offered the first two, so
        // wave-2 drones could not be targeted by attacks at
        // all.
        private void ResolveTargetTap(Vector2 screenPos)
        {
            if (_turnFight == null || !_turnFight.AwaitingTarget) return;
            int target = PickEnemyTarget(screenPos);
            if (target >= 0) _turnFight.ChooseTarget(target);
            else _turnFight.CancelTarget();
        }

        private int PickEnemyTarget(Vector2 screenPos)
        {
            var cam = Camera.main;
            if (cam == null) return -1;
            var ray = cam.ScreenPointToRay(screenPos);
            float heroDist = float.MaxValue;
            for (int i = 0; i < _turnFigures.Count; i++)
            {
                if (_turnFigures[i] == null) continue;
                if (FigureBounds(_turnFigures[i], out var hb)
                    && hb.IntersectRay(ray, out float hd) && hd < heroDist)
                    heroDist = hd;
            }
            // Drones before the boss (fix 2026-12-04): the
            // boss's whole-assembly bounds are so wide that
            // their front face sits closer to the camera than
            // a drone standing at his feet, so a nearest-hit
            // contest let the boss steal taps aimed at a
            // drone. A drone is a small, deliberate target in
            // front of him — a tap that touches a drone's
            // bounds at all means the drone.
            int bestDrone = -1;
            float bestDroneDist = float.MaxValue;
            for (int i = 0; i < _turnFight.Drones.Count; i++)
            {
                var drone = _turnFight.Drones[i];
                if (!drone.Alive || drone.Figure == null) continue;
                if (FigureBounds(drone.Figure, out var db)
                    && db.IntersectRay(ray, out float dd) && dd < bestDroneDist)
                {
                    bestDrone = i + 1;
                    bestDroneDist = dd;
                }
            }
            if (bestDrone >= 0) return heroDist < bestDroneDist ? -1 : bestDrone;
            if (_aresVisual != null && FigureBounds(_aresVisual, out var bb))
            {
                // Contract the assembly bounds toward the
                // mech's core, so the box's empty corners stop
                // swallowing taps meant for empty ground.
                bb.Expand(new Vector3(-bb.size.x * 0.15f, 0f, -bb.size.z * 0.15f));
                if (bb.IntersectRay(ray, out float bd))
                {
                    // A ray starting inside the box reports
                    // distance 0; measure to the centre plane
                    // instead, so a nearer hero can still
                    // block the tap.
                    if (bd <= 0f)
                        bd = Mathf.Max(0f, Vector3.Dot(bb.center - ray.origin, ray.direction));
                    return heroDist < bd ? -1 : 0;
                }
            }
            return -1;
        }

        private static bool FigureBounds(GameObject root, out Bounds bounds)
        {
            bounds = default;
            bool found = false;
            foreach (var rend in root.GetComponentsInChildren<Renderer>())
            {
                if (!rend.enabled) continue;
                if (!found) { bounds = rend.bounds; found = true; }
                else bounds.Encapsulate(rend.bounds);
            }
            return found;
        }

        // Hover tooltips for the action bar (Patrick
        // 2026-11-11): the description shows while the mouse is
        // over a button and disappears when the mouse leaves or
        // the bar closes — it never stays on screen. Skill text
        // comes from SkillCatalog's Blurb, so it cannot drift
        // from the real effect.
        // The generated medallion for an action, loaded once
        // from Resources/UI/ActionIcons (installed by Patrick
        // from the icon ZIP) and cached — including misses, so
        // an uninstalled icon falls back quietly every frame.
        private Sprite ActionIconSprite(string key)
        {
            if (_actionIconCache.TryGetValue(key, out var cached)) return cached;
            Sprite created = null;
            var tex = Resources.Load<Texture2D>("UI/ActionIcons/" + key);
            if (tex != null)
                created = Sprite.Create(tex,
                    new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f));
            _actionIconCache[key] = created;
            return created;
        }

        private Sprite SharedWhiteSprite()
        {
            if (_whiteSprite == null)
                _whiteSprite = Sprite.Create(Texture2D.whiteTexture,
                    new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            return _whiteSprite;
        }

        // Show a button's medallion, or restore its card +
        // label fallback when the icon is not installed. The
        // action's name lives in the tooltip in medallion mode.
        private void ApplyFanIcon(int index, Sprite sprite)
        {
            var icon = _fanIcons[index];
            if (icon == null) return;
            bool has = sprite != null;
            icon.gameObject.SetActive(has);
            if (has) icon.sprite = sprite;
            if (_cardFrames[index] != null)
                _cardFrames[index].gameObject.SetActive(!has);
            if (_cardCovers[index] != null)
                _cardCovers[index].gameObject.SetActive(!has);
            if (index < _turnActionLabels.Count && _turnActionLabels[index] != null)
                _turnActionLabels[index].gameObject.SetActive(!has);
        }

        // Long-press preview (Patrick, 2026-11-19): touch only —
        // on desktop the hover tooltip already does this job and
        // mouse clicks must never be swallowed. A press that
        // lasts LongPressSeconds (checked in Update) shows the
        // tooltip; the release that ends the preview is marked
        // so the button's click handler ignores it.
        private void OnActionPointerDown(int actionIndex)
        {
            _suppressAction = -1;
            if (!IsTouchPointerActive()) return;
            _pressAction = actionIndex;
            _pressStartedAt = Time.unscaledTime;
            _pressTooltipShown = false;
        }

        private void OnActionPointerUp(int actionIndex)
        {
            if (_pressAction != actionIndex) return;
            if (_pressTooltipShown)
            {
                HideActionTooltip();
                _suppressAction = actionIndex;
            }
            _pressAction = -1;
        }

        private void OnActionPointerExit(int actionIndex)
        {
            if (_pressAction != actionIndex) return;
            if (_pressTooltipShown) HideActionTooltip();
            _pressAction = -1;
        }

        private static bool IsTouchPointerActive()
        {
#if ENABLE_INPUT_SYSTEM
            var ts = UnityEngine.InputSystem.Touchscreen.current;
            return ts != null && ts.primaryTouch.press.isPressed;
#else
            return Input.touchCount > 0;
#endif
        }

        private void ShowActionTooltip(int actionIndex)
        {
            if (_actionTooltip == null || _actionTooltipText == null) return;
            var selected = SelectedHeroState();
            if (_turnFight == null || selected == null || !_actionBarOpen)
            {
                HideActionTooltip();
                return;
            }
            string text;
            if (actionIndex == 0)
            {
                text = "Attack — a basic strike: this hero's ATK against the target's DEF.";
            }
            else
            {
                int slot = actionIndex - 1;
                var skills = SkillCatalog.ForHero(selected.Member.Definition.Id);
                var skill = skills != null && slot < skills.Length ? skills[slot] : null;
                if (skill == null)
                {
                    HideActionTooltip();
                    return;
                }
                int cd = slot < selected.Cooldowns.Length ? selected.Cooldowns[slot] : 0;
                text = cd > 0
                    ? $"{skill.Name} — {skill.Blurb} (ready in {cd} {(cd == 1 ? "round" : "rounds")})"
                    : $"{skill.Name} — {skill.Blurb}";
            }
            _actionTooltipText.text = text;
            _actionTooltip.SetActive(true);
        }

        private void HideActionTooltip()
        {
            if (_actionTooltip != null) _actionTooltip.SetActive(false);
        }

        // World taps during a turn fight: raycast the hero
        // figures' hit areas (the same pointer pattern as
        // ExteriorView; UI taps are filtered by the EventSystem).
        private void Update()
        {
            TickStrategyGuide();
            // Floating hero bars hover over their figures
            // (following lunges and falls).
            if (_turnActive)
            {
                for (int i = 0; i < _turnBars.Count; i++)
                {
                    var bar = _turnBars[i];
                    if (bar.Root != null && bar.Figure != null)
                        bar.Root.transform.position = bar.Figure.transform.position + new Vector3(0f, 3.55f * TurnHeroScale, 0f);
                }
                // Timeout badge blink (2026-12-04): a
                // square-wave flash, on ~60% of each cycle.
                if (_timeoutBadge != null && _timeoutBadge.activeSelf && _timeoutBadgeGroup != null)
                    _timeoutBadgeGroup.alpha = (Time.time * 1.5f % 1f) < 0.62f ? 1f : 0.30f;
                // Cinematic C2: decay the heavy-hit vignette.
                if (_vignetteAlpha > 0f)
                    _vignetteAlpha = Mathf.MoveTowards(_vignetteAlpha, 0f, Time.deltaTime * 1.3f);
                if (Mathf.Abs(_vignetteAlpha - _vignetteApplied) > 0.005f)
                {
                    _vignetteApplied = _vignetteAlpha;
                    foreach (var strip in _vignetteStrips)
                    {
                        var c = strip.color;
                        c.a = _vignetteApplied;
                        strip.color = c;
                    }
                }
                // Cinematic C3 pulses: the acting hero's portrait
                // frame breathes gold (RefreshPortraits repaints
                // the steady colours each tick; this overrides the
                // acting frame between ticks), and a ready damage
                // skill's diamond throbs.
                if (_actingPortrait >= 0 && _portraitFrames[_actingPortrait] != null)
                {
                    float t = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                    _portraitFrames[_actingPortrait].color = Color.Lerp(
                        new Color(0.80f, 0.60f, 0.12f, 1f),
                        new Color(1f, 0.85f, 0.25f, 1f), t);
                }
                for (int s = 0; s < 3; s++)
                {
                    if (_skillIcons[s] == null || !_skillHot[s]) continue;
                    float t = 0.72f + 0.28f * Mathf.Sin(Time.time * 6f);
                    var bc = _skillIconBase[s];
                    var pulse = new Color(
                        bc.r * t + 0.15f, bc.g * t + 0.15f, bc.b * t + 0.15f, 1f);
                    _skillIcons[s].color = pulse;
                    if (_fanIcons[s + 1] != null) _fanIcons[s + 1].color = pulse;
                }
                // Long-press preview: a held touch on an action
                // button shows its tooltip (and marks the coming
                // release to be swallowed).
                if (_pressAction >= 0 && !_pressTooltipShown
                    && Time.unscaledTime - _pressStartedAt >= LongPressSeconds)
                {
                    _pressTooltipShown = true;
                    ShowActionTooltip(_pressAction);
                }
            }
            if (!_turnActive || _turnFight == null || _turnFight.Finished)
            {
                _dragViewActive = false;
                _dragViewMoved = false;
                return;
            }
            bool pressed = false;
            bool held = false;
            bool released = false;
            Vector2 screenPos = Vector2.zero;
            int touchPointerId = -1;
#if ENABLE_INPUT_SYSTEM
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var touchscreen = UnityEngine.InputSystem.Touchscreen.current;
            if (touchscreen != null && (touchscreen.primaryTouch.press.isPressed || touchscreen.primaryTouch.press.wasPressedThisFrame || touchscreen.primaryTouch.press.wasReleasedThisFrame))
            {
                pressed = touchscreen.primaryTouch.press.wasPressedThisFrame;
                held = touchscreen.primaryTouch.press.isPressed;
                released = touchscreen.primaryTouch.press.wasReleasedThisFrame;
                screenPos = touchscreen.primaryTouch.position.ReadValue();
                touchPointerId = (int)touchscreen.primaryTouch.touchId.ReadValue();
            }
            else if (mouse != null)
            {
                pressed = mouse.leftButton.wasPressedThisFrame;
                held = mouse.leftButton.isPressed;
                released = mouse.leftButton.wasReleasedThisFrame;
                screenPos = mouse.position.ReadValue();
            }
#else
            if (Input.touchCount > 0)
            {
                var touch = Input.GetTouch(0);
                pressed = touch.phase == TouchPhase.Began;
                held = touch.phase == TouchPhase.Began || touch.phase == TouchPhase.Moved || touch.phase == TouchPhase.Stationary;
                released = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled;
                screenPos = touch.position;
            }
            else
            {
                pressed = Input.GetMouseButtonDown(0);
                held = Input.GetMouseButton(0);
                released = Input.GetMouseButtonUp(0);
                screenPos = Input.mousePosition;
            }
#endif
            // Drag-rotate (Patrick 2026-11-13): a press is
            // tracked across frames; if it moves past a small
            // threshold it becomes a camera drag (the director's
            // user yaw), and a press that stays a tap keeps the
            // exact behaviour it had before — hero taps fire on
            // the press, and the C1 tap-to-skip now resolves on
            // the release so a drag never triggers it.
            if (pressed)
            {
                bool overUi = false;
                if (EventSystem.current != null)
                {
#if ENABLE_INPUT_SYSTEM
                    overUi = touchPointerId >= 0 ? EventSystem.current.IsPointerOverGameObject(touchPointerId) : EventSystem.current.IsPointerOverGameObject();
#else
                    if (Input.touchCount > 0) overUi = EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
                    else overUi = EventSystem.current.IsPointerOverGameObject();
#endif
                }
                if (overUi) return;
                _dragViewActive = true;
                _dragViewMoved = false;
                _dragViewSkipArmed = _turnFight.Busy;
                _dragViewStart = screenPos;
                _dragViewLastX = screenPos.x;
                if (!_turnFight.Busy && !_turnFight.AwaitingTarget)
                {
                    var cam = Camera.main;
                    if (cam == null) return;
                    var ray = cam.ScreenPointToRay(screenPos);
                    var hits = Physics.RaycastAll(ray, 200f);
                    for (int i = 0; i < hits.Length; i++)
                    {
                        var node = hits[i].collider.transform;
                        while (node != null)
                        {
                            int figIndex = _turnFigures.IndexOf(node.gameObject);
                            if (figIndex >= 0)
                            {
                                OnHeroTapped(figIndex);
                                return;
                            }
                            node = node.parent;
                        }
                    }
                }
                return;
            }
            if (_dragViewActive && held)
            {
                float dx = screenPos.x - _dragViewLastX;
                _dragViewLastX = screenPos.x;
                if (!_dragViewMoved && (screenPos - _dragViewStart).sqrMagnitude > 100f)
                    _dragViewMoved = true;
                if (_dragViewMoved && dx != 0f && _turnFight.Director != null)
                    _turnFight.Director.AddUserYaw(dx * DragYawPerPixel);
                return;
            }
            if (_dragViewActive && released)
            {
                _dragViewActive = false;
                // Cinematic C1: a tap on empty space while an
                // action plays skips the camera shot back to
                // home framing.
                if (!_dragViewMoved && _dragViewSkipArmed && _turnFight.Busy)
                    _turnFight.SkipShot();
                else if (!_dragViewMoved && _turnFight.AwaitingTarget)
                    ResolveTargetTap(screenPos);
                _dragViewMoved = false;
                return;
            }
            if (_dragViewActive && !held)
            {
                // The press vanished without a release (fight
                // state changed under it): drop the tracking.
                _dragViewActive = false;
                _dragViewMoved = false;
            }
        }

        private void RefreshTurnPanel()
        {
            // If a replay ran out of recorded orders it hands
            // control back (fight-side IsReplaying goes false);
            // follow it, so a player-finished fight completes
            // normally instead of as a replay.
            if (_replayMode && _turnFight != null && !_turnFight.IsReplaying)
                _replayMode = false;
            if (_turnFight == null) return;
            if (_bossHpFill != null)
                SetBossBarFraction(_turnFight.BossMaxHp > 0
                    ? (float)_turnFight.BossHp / _turnFight.BossMaxHp : 0f);
            if (_bossHpText != null)
                _bossHpText.text = $"STAGE {_turnFight.BossLevel}  •  {EncounterCatalog.BossName}  {_turnFight.BossHp} / {_turnFight.BossMaxHp}";
            var intent = _turnFight.GetIntent();
            if (_turnIntentText != null)
            {
                // The status line under the icon row: boss
                // buffs/debuffs and ACC/RES, plus the barrage
                // target while one is locked (the row shows
                // the red frame; this names the hero).
                string suffix = _turnFight.BossStatusSuffix().Trim();
                if (intent.BarragePresent && intent.BarrageIn == 0
                    && intent.BarrageTarget != null)
                {
                    string tgt = "Rocket Barrage → " + ShortHeroName(intent.BarrageTarget);
                    suffix = suffix.Length == 0 ? tgt : suffix + "  •  " + tgt;
                }
                _turnIntentText.text = suffix;
            }
            RefreshIntentIcons(intent);
            if (_turnOrderText != null)
            {
                var order = _turnFight.GetTurnOrder();
                var orderSb = new System.Text.StringBuilder($"R{_turnFight.Round}/{TurnBasedBossFight.MaxRounds} — Order: ");
                for (int i = 0; i < order.Count; i++)
                {
                    var entry = order[i];
                    if (i > 0) orderSb.Append("  ▸  ");
                    string entryLabel = ShortHeroName(entry.Label) + " " + entry.Speed;
                    if (entry.Current) orderSb.Append($"<color=#FFD54F><b>{entryLabel}</b></color>");
                    else if (entry.Done) orderSb.Append($"<color=#607D8B>{entryLabel}</color>");
                    else orderSb.Append(entryLabel);
                }
                // Rounds-left countdown (Patrick 2026-12-01):
                // the 20-round cap used to arrive unannounced —
                // from round 17 the line ends with the rounds
                // remaining, and round 20 is flagged FINAL.
                int roundsLeft = TurnBasedBossFight.MaxRounds - _turnFight.Round;
                if (!_turnFight.Finished && roundsLeft <= 0)
                    orderSb.Append("   <color=#FF5252><b>FINAL ROUND</b></color>");
                else if (!_turnFight.Finished && roundsLeft <= 3)
                    orderSb.Append($"   <color=#FFB74D><b>{roundsLeft} round{(roundsLeft == 1 ? "" : "s")} left</b></color>");
                _turnOrderText.text = orderSb.ToString();
                // The flashing badge mirrors the suffix
                // above, big and impossible to miss.
                if (_timeoutBadge != null)
                {
                    bool showBadge = !_turnFight.Finished && roundsLeft <= 3;
                    _timeoutBadge.SetActive(showBadge);
                    if (showBadge)
                    {
                        bool finalRound = roundsLeft <= 0;
                        _timeoutBadgeText.text = finalRound
                            ? "⚠ FINAL ROUND"
                            : $"⚠ {roundsLeft} ROUND{(roundsLeft == 1 ? "" : "S")} LEFT";
                        if (_timeoutBadgeImg != null)
                            _timeoutBadgeImg.color = finalRound
                                ? new Color(0.55f, 0.07f, 0.07f, 0.95f)
                                : new Color(0.45f, 0.22f, 0.04f, 0.95f);
                    }
                }
            }
            if (_turnFight.SlamCharged) ShowWarning("⚠ SEISMIC SLAM INCOMING");
            if (_turnLogText != null)
            {
                int start = Mathf.Max(0, _turnFight.Log.Count - 3);
                var lines = new List<string>();
                for (int i = start; i < _turnFight.Log.Count; i++) lines.Add(_turnFight.Log[i]);
                _turnLogText.text = string.Join("\n", lines);
            }

            // The action fan belongs to the acting hero and
            // opens for them on its own (Patrick, 2026-11-19 —
            // no need to tap the hero first); any other state
            // (busy, targeting, the fight over, the selected
            // hero already ordered or down) closes it.
            bool inputReady = !_turnFight.Busy && !_turnFight.AwaitingTarget && !_turnFight.Finished
                && _turnFight.SelectedHero >= 0;
            var acting = SelectedHeroState();
            bool canOpen = inputReady && acting != null && acting.Alive && !acting.Acted && !_replayMode;
            _actionBarOpen = canOpen;
            if (canOpen) _barForHero = _turnFight.SelectedHero;
            if (_actionBar != null) _actionBar.SetActive(_actionBarOpen && inputReady);

            // Hint line: the one thing to do right now. (The
            // fan opens on its own for the acting hero, so the
            // old "Tap X to act" prompt is retired.)
            string hintText;
            if (_replayMode && !_turnFight.Finished) hintText = "REPLAY — your orders, played back";
            else if (_turnFight.Finished) hintText = "";
            else if (_turnFight.AwaitingTarget) hintText = "Tap an enemy to target it — tap elsewhere to cancel";
            else hintText = "";
            if (_turnHintText != null) _turnHintText.text = hintText;

            // An armed surrender lapses back to its idle label.
            if (_surrenderLabel != null && _surrenderArmUntil > 0f && Time.time > _surrenderArmUntil)
            {
                _surrenderArmUntil = 0f;
                _surrenderLabel.text = "Surrender";
            }

            // Floating hero bars (refreshed here each tick).
            for (int i = 0; i < _turnFight.Heroes.Count; i++)
            {
                RefreshTurnBar(i, _turnFight.Heroes[i]);
            }

            // Action buttons for the selected hero.
            var selected = SelectedHeroState();
            bool canAct = selected != null && selected.Alive && !selected.Acted
                && !_turnFight.Busy && !_turnFight.AwaitingTarget && !_turnFight.Finished
                && _actionBarOpen;
            // The hover tooltip only lives while the player can
            // act; the moment an action resolves (Busy) or the
            // bar closes, it goes away.
            if (!canAct) HideActionTooltip();
            var skills = selected != null ? SkillCatalog.ForHero(selected.Member.Definition.Id) : null;
            for (int i = 0; i < _turnActionButtons.Count; i++)
            {
                var btn = _turnActionButtons[i];
                if (i == 0)
                {
                    _turnActionLabels[i].text = "Attack";
                    btn.interactable = canAct;
                    if (_cardFrames[i] != null && selected != null)
                        _cardFrames[i].color = ClassColour(selected.Member.Definition.Class);
                    ApplyFanIcon(i, ActionIconSprite("Attack"));
                }
                else
                {
                    int slot = i - 1;
                    var skill = skills != null ? skills[slot] : null;
                    if (skill == null || selected == null)
                    {
                        _turnActionLabels[i].text = "—";
                        btn.interactable = false;
                        ApplyFanIcon(i, null);
                        if (_skillSweeps[slot] != null)
                            _skillSweeps[slot].gameObject.SetActive(false);
                        if (_skillBadges[slot] != null) _skillBadges[slot].text = "";
                        _skillHot[slot] = false;
                    }
                    else
                    {
                        int cd = selected.Cooldowns[slot];
                        _turnActionLabels[i].text = skill.Name;
                        btn.interactable = canAct && cd == 0
                            && (skill.Id != HeroSkillId.VitalitySerum
                                || (_turnFight != null && _turnFight.HasSerumTarget()));
                        // Cinematic C3 card state: the border takes
                        // the acting hero's class colour, the
                        // diamond takes the skill's role colour, the
                        // sweep drains from the top as the cooldown
                        // ticks, and the badge carries the rounds
                        // left (the label no longer appends "(cd)").
                        if (_cardFrames[i] != null)
                            _cardFrames[i].color = ClassColour(selected.Member.Definition.Class);
                        var medallion = ActionIconSprite(skill.Id.ToString());
                        ApplyFanIcon(i, medallion);
                        if (medallion != null)
                        {
                            // Medallion mode: the generated art is
                            // the icon — white base, dimmed while
                            // cooling, the diamond hidden; the hot
                            // pulse runs on the medallion (Update
                            // reads _skillIconBase, set to white).
                            _skillIconBase[slot] = Color.white;
                            if (_fanIcons[i] != null)
                                _fanIcons[i].color = cd > 0
                                    ? new Color(0.45f, 0.45f, 0.45f, 1f)
                                    : Color.white;
                            if (_skillIcons[slot] != null)
                                _skillIcons[slot].gameObject.SetActive(false);
                        }
                        else if (_skillIcons[slot] != null)
                        {
                            _skillIcons[slot].gameObject.SetActive(true);
                            _skillIconBase[slot] = SkillIconColour(skill);
                            _skillIcons[slot].color = _skillIconBase[slot];
                        }
                        _skillHot[slot] = canAct && cd == 0 && skill.IsAttack;
                        if (_skillSweeps[slot] != null)
                        {
                            bool cooling = cd > 0 && skill.Cooldown > 0;
                            _skillSweeps[slot].gameObject.SetActive(cooling);
                            if (cooling)
                                _skillSweeps[slot].fillAmount =
                                    (float)cd / skill.Cooldown;
                        }
                        if (_skillBadges[slot] != null)
                            _skillBadges[slot].text = cd > 0 ? cd.ToString() : "";
                    }
                }
            }

            // Cinematic C3: portrait medallions track the fight.
            RefreshPortraits();
        }

        private void OnTurnPhase2()
        {
            _bossPhase = 2;
            if (_ambience != null) _ambience.SetPhase2(true);
        }

        private void OnHeroHeavyHit(float fraction)
        {
            _vignetteAlpha = Mathf.Max(_vignetteAlpha,
                0.3f + 0.55f * Mathf.Clamp01(fraction));
        }

        private IEnumerator TurnHudRoutine()
        {
            while (_turnActive)
            {
                if (_warningText != null && _warningText.gameObject.activeSelf && Time.time > _warningUntil)
                    _warningText.gameObject.SetActive(false);
                if (_coreMaterial != null && _coreMaterial.HasProperty("_EmissionColor"))
                {
                    // Phase 2 pulse (existing) plus Cinematic C2:
                    // the core burns steady-bright while venting
                    // and throbs faster while the slam is charged;
                    // otherwise it rests at its authored emission.
                    float pulse = -1f;
                    if (_turnFight != null && _turnFight.VentActive) pulse = 2.3f;
                    else if (_bossPhase == 2) pulse = 1.6f + Mathf.Sin(Time.time * 6f) * 0.9f;
                    else if (_turnFight != null && _turnFight.SlamCharged) pulse = 1.3f + Mathf.Sin(Time.time * 10f) * 0.7f;
                    _coreMaterial.SetColor("_EmissionColor",
                        pulse > 0f ? _coreBaseEmission * pulse : _coreBaseEmission);
                }
                // Cinematic C3: the bar's 50% phase marker glows
                // while the core vents; the slam icon beside the
                // bar pulses for as long as a slam is charged.
                if (_bossPhaseMarker != null)
                {
                    var mc = _bossPhaseMarker.color;
                    mc.a = _turnFight != null && _turnFight.VentActive
                        ? 0.65f + 0.35f * Mathf.Sin(Time.time * 7f) : 0.9f;
                    _bossPhaseMarker.color = mc;
                }
                if (_slamIcon != null)
                {
                    bool charged = _turnFight != null && _turnFight.SlamCharged;
                    if (_slamIcon.gameObject.activeSelf != charged)
                        _slamIcon.gameObject.SetActive(charged);
                    if (charged)
                    {
                        var sc = _slamIcon.color;
                        sc.a = 0.6f + 0.4f * Mathf.Sin(Time.time * 8f);
                        _slamIcon.color = sc;
                    }
                }
                yield return new WaitForSeconds(0.1f);
            }
        }

        private void OnTurnFightEnded(bool victory, bool timeout, List<int> fallen)
        {
            if (_turnEncounter == null || _turnSquad == null) return;
            // Result screen + replay (2026-12-09): capture the
            // recording and the per-hero stats NOW — the
            // cleanup below destroys the fight object.
            CaptureFightRecord();
            if (_replayMode)
            {
                // A replay changes nothing: no completion, no
                // rewards, no leaderboard, no save. Clean up
                // and put the original result screen back.
                _replayMode = false;
                if (victory) PlayMechBossDeath();
                EndTurnUiCleanup();
                if (_headerGo != null) _headerGo.SetActive(true);
                if (_bottomGo != null) _bottomGo.SetActive(true);
                SetSelectMode(true);
                _fighting = false;
                RefreshHeroRows();
                RefreshHeroFigures();
                RefreshBossInfo();
                if (_lastResult != null) ShowFightResultScreen(_lastResult);
                return;
            }
            if (victory) PlayMechBossDeath();
            int rounds = _turnFight != null ? _turnFight.Round : 0;
            var result = _controller.Expeditions.CompleteHeroesTurnBased(
                _turnEncounter, _turnSquad, fallen, victory, rounds, timeout, bossLevel: _selectedBossLevel);
            // Leaderboards (2026-11-24): bank this fight's Robot
            // Lair Damage before the save below, and carry the
            // numbers on the result for the panel + Inbox lines.
            if (_turnFight != null)
            {
                result.BossDamageDealt = _turnFight.TotalBossDamageDealt;
                result.DroneDamageDealt = _turnFight.TotalDroneDamageDealt;
                result.BossLevelFought = _selectedBossLevel;
                result.LeaderboardPoints = LeaderboardService.AwardLairDamage(
                    _controller.State, _selectedBossLevel,
                    result.BossDamageDealt, result.DroneDamageDealt);
                // The ONLY leaderboard push (2026-12-05,
                // Patrick): a finished fight banks points, then
                // the career goes up. Fire-and-forget — the
                // result flow never waits on the network, and
                // AccountManager refuses a zero career.
                if (AccountManager != null)
                    _ = AccountManager.PushLairDamageAsync();
            }
            EndTurnUiCleanup();
            if (_headerGo != null) _headerGo.SetActive(true);
            if (_bottomGo != null) _bottomGo.SetActive(true);
            SetSelectMode(true);
            _fighting = false;
            // Boss ladder: a victory at the frontier unlocks the
            // next level (same rule as the other fight paths);
            // the picker stays on the stage just beaten.
            if (result.Victory && _selectedBossLevel > _controller.State.BossLevelDefeated)
            {
                _controller.State.BossLevelDefeated = _selectedBossLevel;
                _selectedBossLevel = LastVictoryBossLevel();
            }
            _controller.SaveGame();
            _controller.NotifyChanged();
            _lastResult = result;
            ShowFightResultScreen(result);
            RefreshHeroRows();
            RefreshHeroFigures();
            RefreshBossInfo();
            OnFightComplete?.Invoke(result);
        }

        // The outcome line of a fight result (VICTORY! /
        // DEFEAT — …) rendered much larger than the body
        // (Patrick 2026-11-30): a rich-text size tag on the
        // first line only; the rest keeps the label's
        // best-fit size. Screen-only — the Inbox copy of a
        // result is composed separately (Bootstrap).
        private static string EmphasizeOutcome(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            int nl = text.IndexOf('\n');
            string first = nl >= 0 ? text.Substring(0, nl).TrimEnd('\r') : text;
            string rest = nl >= 0 ? text.Substring(nl + 1) : "";
            // The word DEFEAT itself in red (Patrick
            // 2026-11-30).
            if (first.StartsWith("DEFEAT"))
                first = "<color=#FF5252>DEFEAT</color>" + first.Substring("DEFEAT".Length);
            return "<size=46>" + first + "</size>" + (rest.Length > 0 ? "\n" + rest : "");
        }

        // Shows or hides the victory gear row under the
        // result text (the piece's icon + short name).
        private void SetResultGear(GearPiece drop)
        {
            if (_resultGearRow == null) return;
            if (drop == null)
            {
                _resultGearRow.SetActive(false);
                return;
            }
            string slotName = ((GearSlot)drop.Slot).ToString();
            var tex = Resources.Load<Texture2D>("Textures/Gear/Small/" + slotName)
                ?? Resources.Load<Texture2D>("Textures/Gear/" + slotName);
            if (tex == null)
            {
                _resultGearRow.SetActive(false);
                return;
            }
            _resultGearIcon.texture = tex;
            _resultGearText.text = "New gear: " + GearService.DescribeShort(drop);
            _resultGearRow.SetActive(true);
        }

        private void ShowTurnResult(BattleResult result)
        {
            var body = new System.Text.StringBuilder();
            body.AppendLine(result.Victory ? "VICTORY!" : (result.Timeout ? "DEFEAT — TIMEOUT" : "DEFEAT — SQUAD DOWN"));
            string heroesDown = result.HeroCasualtyNames.Count == 0
                ? "Heroes down: none"
                : "Heroes down: " + string.Join(", ", result.HeroCasualtyNames) + " — heroes recover after the fight.";
            // Both outcomes (Patrick 2026-11-30): the
            // outcome line and who went down, nothing else
            // — so VICTORY! renders at the same large size
            // as DEFEAT. A victory's gear shows in the icon
            // row below; the full reward / XP record still
            // goes to the Inbox copy.
            body.AppendLine(heroesDown);
            _resultText.text = EmphasizeOutcome(body.ToString());
            SetResultGear(result.Victory ? result.GearDrop : null);
        }

        // ================= Fight result screen + replay (2026-12-09, Patrick) =================
        // Option A of the mockups: one card per hero with the
        // real portrait, damage to the boss as the big number,
        // healing for the healer, and STANDING / DOWN — ROUND N
        // status. WATCH REPLAY re-runs the fight from its
        // recording (the combat math is deterministic, so the
        // same orders reproduce it); BACK TO MATCHMAKING
        // returns to the team picker.

        private void CaptureFightRecord()
        {
            if (_turnFight == null) return;
            _lastRecording = _turnFight.Recording;
            _lastEncounter = _turnEncounter;
            _lastHeroIndices = _activeHeroIndices;
            _lastBossMaxHp = _turnFight.BossMaxHp;
            _lastDronesDestroyed = _turnFight.DronesDestroyed;
            _lastHeroLines = new List<ResultHeroLine>();
            foreach (var hero in _turnFight.Heroes)
            {
                _lastHeroLines.Add(new ResultHeroLine
                {
                    Id = hero.Member.Definition.Id,
                    Name = hero.Name,
                    Level = hero.Level,
                    BossDamage = hero.BossDamage,
                    DroneDamage = hero.DroneDamage,
                    HealingDone = hero.HealingDone,
                    Alive = hero.Alive,
                    DownRound = hero.DownRound,
                });
            }
        }

        private void BuildResultScreen()
        {
            _resultScreen = UIHelpers.Panel(_root, "FightResultScreen",
                new Color(0.03f, 0.07f, 0.16f, 0.97f),
                new Vector2(0.02f, 0.03f), new Vector2(0.98f, 0.97f),
                Vector2.zero, Vector2.zero);
            _resultHeadline = UIHelpers.LabelInRect(_resultScreen, "ResultHeadline", "", 36,
                Color.white, new Rect(0.06f, 0.885f, 0.94f, 0.965f), TextAnchor.MiddleCenter);
            _resultHeadline.raycastTarget = false;
            _resultSubline = UIHelpers.LabelInRect(_resultScreen, "ResultSubline", "", 17,
                UIHelpers.Hex("#C8D8EC"), new Rect(0.06f, 0.83f, 0.94f, 0.885f), TextAnchor.MiddleCenter);
            _resultSubline.raycastTarget = false;
            _resultTotals = UIHelpers.LabelInRect(_resultScreen, "ResultTotals", "", 15,
                UIHelpers.Hex("#8FA8C4"), new Rect(0.06f, 0.775f, 0.94f, 0.83f), TextAnchor.MiddleCenter);
            _resultTotals.raycastTarget = false;
            _resultRewards = UIHelpers.LabelInRect(_resultScreen, "ResultRewards", "", 15,
                UIHelpers.Hex("#FFD76A"), new Rect(0.06f, 0.72f, 0.94f, 0.775f), TextAnchor.MiddleCenter);
            _resultRewards.raycastTarget = false;

            for (int i = 0; i < 4; i++)
            {
                float x0 = 0.04f + i * 0.235f;
                var card = UIHelpers.Panel(_resultScreen, "ResultCard" + i,
                    new Color(0.065f, 0.12f, 0.21f, 0.98f),
                    new Vector2(x0, 0.145f), new Vector2(x0 + 0.22f, 0.715f),
                    Vector2.zero, Vector2.zero);
                card.GetComponent<Image>().raycastTarget = false;
                _resultCards.Add(card);
                var portrait = AddRawImageInRect(card, "Portrait", new Rect(0.22f, 0.615f, 0.78f, 0.97f));
                portrait.raycastTarget = false;
                _resultPortraits.Add(portrait);
                var heroName = UIHelpers.LabelInRect(card, "Name", "", 15, Color.white,
                    new Rect(0.04f, 0.52f, 0.96f, 0.615f), TextAnchor.MiddleCenter);
                heroName.raycastTarget = false;
                _resultNames.Add(heroName);
                var heroLevel = UIHelpers.LabelInRect(card, "Level", "", 13, UIHelpers.Hex("#8FA8C4"),
                    new Rect(0.04f, 0.465f, 0.96f, 0.52f), TextAnchor.MiddleCenter);
                heroLevel.raycastTarget = false;
                _resultLevels.Add(heroLevel);
                var dmgCap = UIHelpers.LabelInRect(card, "DmgCap", "DAMAGE TO BOSS", 15, Color.white,
                    new Rect(0.04f, 0.40f, 0.96f, 0.465f), TextAnchor.MiddleCenter);
                dmgCap.raycastTarget = false;
                var dmg = UIHelpers.LabelInRect(card, "Damage", "", 26, UIHelpers.Hex("#FFD76A"),
                    new Rect(0.04f, 0.29f, 0.96f, 0.40f), TextAnchor.MiddleCenter);
                dmg.raycastTarget = false;
                _resultDamage.Add(dmg);
                var barBg = UIHelpers.Panel(card, "DmgBarBg", UIHelpers.Hex("#12233C"),
                    new Vector2(0.08f, 0.25f), new Vector2(0.92f, 0.285f), Vector2.zero, Vector2.zero);
                barBg.GetComponent<Image>().raycastTarget = false;
                var barFill = UIHelpers.Panel(barBg, "DmgBarFill", UIHelpers.Hex("#35A7E8"),
                    new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
                barFill.GetComponent<Image>().raycastTarget = false;
                _resultDamageBars.Add(barFill.GetComponent<RectTransform>());
                var drone = UIHelpers.LabelInRect(card, "DroneLine", "", 12, UIHelpers.Hex("#8FA8C4"),
                    new Rect(0.04f, 0.195f, 0.96f, 0.25f), TextAnchor.MiddleCenter);
                drone.raycastTarget = false;
                _resultDroneLine.Add(drone);
                var heal = UIHelpers.LabelInRect(card, "Healing", "", 14, UIHelpers.Hex("#3FE0A0"),
                    new Rect(0.04f, 0.125f, 0.96f, 0.19f), TextAnchor.MiddleCenter);
                heal.raycastTarget = false;
                _resultHealing.Add(heal);
                var healBg = UIHelpers.Panel(card, "HealBarBg", UIHelpers.Hex("#12233C"),
                    new Vector2(0.08f, 0.09f), new Vector2(0.92f, 0.12f), Vector2.zero, Vector2.zero);
                healBg.GetComponent<Image>().raycastTarget = false;
                var healFill = UIHelpers.Panel(healBg, "HealBarFill", UIHelpers.Hex("#2BB673"),
                    new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
                healFill.GetComponent<Image>().raycastTarget = false;
                _resultHealBars.Add(healFill.GetComponent<RectTransform>());
                _resultHealBlocks.Add(healBg);
                var status = UIHelpers.LabelInRect(card, "Status", "", 13, Color.white,
                    new Rect(0.04f, 0.02f, 0.96f, 0.085f), TextAnchor.MiddleCenter);
                status.raycastTarget = false;
                _resultStatus.Add(status);
            }

            var replayBtn = UIHelpers.Button(_resultScreen, "ResultReplay", "▸ WATCH REPLAY", 17,
                UIHelpers.Hex("#7A1F1F"), Color.white);
            var replayRt = replayBtn.GetComponent<RectTransform>();
            replayRt.anchorMin = new Vector2(0.295f, 0.035f);
            replayRt.anchorMax = new Vector2(0.49f, 0.125f);
            replayRt.offsetMin = Vector2.zero;
            replayRt.offsetMax = Vector2.zero;
            replayBtn.onClick.AddListener(OnResultReplayClicked);
            var backBtn = UIHelpers.Button(_resultScreen, "ResultBack", "BACK TO MATCHMAKING", 17,
                UIHelpers.Hex("#1A3450"), Color.white);
            var backRt = backBtn.GetComponent<RectTransform>();
            backRt.anchorMin = new Vector2(0.51f, 0.035f);
            backRt.anchorMax = new Vector2(0.705f, 0.125f);
            backRt.offsetMin = Vector2.zero;
            backRt.offsetMax = Vector2.zero;
            backBtn.onClick.AddListener(OnResultBackClicked);
            _resultScreen.SetActive(false);
        }

        private void ShowFightResultScreen(BattleResult result)
        {
            if (_resultScreen == null || result == null) return;
            // The picker banner is superseded by this screen.
            if (_resultText != null) _resultText.text = "";
            SetResultGear(null);
            _resultHeadline.text = result.Victory ? "VICTORY — MORBIUS 3 DOWN"
                : (result.Timeout ? "DEFEAT — TIMEOUT" : "DEFEAT — SQUAD DOWN");
            _resultHeadline.color = result.Victory ? UIHelpers.Hex("#3FE0A0") : UIHelpers.Hex("#FF5347");
            _resultSubline.text = "Morbius 3 — Level " + result.BossLevelFought;
            int totalBoss = 0;
            int maxDmg = 1;
            if (_lastHeroLines != null)
            {
                foreach (var line in _lastHeroLines)
                {
                    totalBoss += line.BossDamage;
                    if (line.BossDamage > maxDmg) maxDmg = line.BossDamage;
                }
            }
            int pct = _lastBossMaxHp > 0 ? Mathf.RoundToInt(100f * totalBoss / _lastBossMaxHp) : 0;
            _resultTotals.text = "Boss damage " + totalBoss.ToString("N0") + " of " + _lastBossMaxHp.ToString("N0")
                + " (" + pct + "%)  •  " + result.Rounds + (result.Rounds == 1 ? " round" : " rounds")
                + "  •  " + _lastDronesDestroyed + (_lastDronesDestroyed == 1 ? " drone" : " drones") + " destroyed";
            if (result.Victory)
            {
                var r = result.RewardEarned;
                string rewards = "Rewards " + r.Biomass.ToString("N0") + "B  " + r.Alloy.ToString("N0") + "A  "
                    + r.Helium3.ToString("N0") + "H  •  " + result.XpPool.ToString("N0") + " XP";
                if (result.GearDrop != null)
                    rewards += "  •  Gear: " + GearService.DescribeShort(result.GearDrop);
                _resultRewards.text = rewards;
                _resultRewards.gameObject.SetActive(true);
            }
            else
            {
                _resultRewards.gameObject.SetActive(false);
            }
            for (int i = 0; i < _resultCards.Count; i++)
            {
                var card = _resultCards[i];
                if (_lastHeroLines == null || i >= _lastHeroLines.Count)
                {
                    card.SetActive(false);
                    continue;
                }
                card.SetActive(true);
                var line = _lastHeroLines[i];
                var tex = HeroPortraitTexture(line.Id);
                _resultPortraits[i].texture = tex;
                _resultPortraits[i].gameObject.SetActive(tex != null);
                _resultNames[i].text = line.Name;
                _resultLevels[i].text = "Lv " + line.Level;
                _resultDamage[i].text = line.BossDamage.ToString("N0");
                var dmgRt = _resultDamageBars[i];
                dmgRt.anchorMax = new Vector2(Mathf.Clamp01((float)line.BossDamage / maxDmg), dmgRt.anchorMax.y);
                _resultDroneLine[i].text = line.DroneDamage > 0
                    ? "+" + line.DroneDamage.ToString("N0") + " vs drones" : "";
                bool hasHeal = line.HealingDone > 0;
                _resultHealing[i].gameObject.SetActive(hasHeal);
                _resultHealBlocks[i].SetActive(hasHeal);
                if (hasHeal)
                {
                    _resultHealing[i].text = "HEALING DONE " + line.HealingDone.ToString("N0");
                    var healRt = _resultHealBars[i];
                    healRt.anchorMax = new Vector2(Mathf.Clamp01((float)line.HealingDone / maxDmg), healRt.anchorMax.y);
                }
                var status = _resultStatus[i];
                if (line.Alive)
                {
                    status.text = "STANDING";
                    status.color = UIHelpers.Hex("#3FE0A0");
                }
                else
                {
                    status.text = line.DownRound > 0 ? "DOWN — ROUND " + line.DownRound : "DOWN";
                    status.color = UIHelpers.Hex("#FF7A6E");
                }
                var cardImg = card.GetComponent<Image>();
                if (cardImg != null)
                    cardImg.color = line.Alive
                        ? new Color(0.065f, 0.12f, 0.21f, 0.98f)
                        : new Color(0.14f, 0.09f, 0.13f, 0.98f);
            }
            _resultScreen.transform.SetAsLastSibling();
            _resultScreen.SetActive(true);
        }

        private void OnResultBackClicked()
        {
            if (_resultScreen != null) _resultScreen.SetActive(false);
        }

        private void OnResultReplayClicked()
        {
            if (_lastRecording == null || _lastEncounter == null || _lastHeroIndices == null) return;
            if (_resultScreen != null) _resultScreen.SetActive(false);
            StartReplayFight();
        }

        // Re-runs the last fight from its recording: same
        // team, same boss numbers, same hero stat blocks (the
        // fight adopts them at Begin), no energy, no gates —
        // and OnTurnFightEnded's replay branch applies no
        // completion when it ends.
        private void StartReplayFight()
        {
            _replayMode = true;
            _activeHeroIndices = _lastHeroIndices;
            _fighting = true;
            RefreshFightButton();
            RefreshHeroFigures();
            SetSelectMode(false);
            if (_headerGo != null) _headerGo.SetActive(false);
            if (_bottomGo != null) _bottomGo.SetActive(false);
            PresentSceneForMode();

            if (!_controller.Expeditions.TryBuildHeroSquadForReplay(_lastHeroIndices, out var squad, out var reason))
            {
                _replayMode = false;
                _fighting = false;
                SetSelectMode(true);
                if (_headerGo != null) _headerGo.SetActive(true);
                if (_bottomGo != null) _bottomGo.SetActive(true);
                RefreshFightButton();
                RefreshHeroFigures();
                if (_lastResult != null) ShowFightResultScreen(_lastResult);
                return;
            }

            _turnEncounter = _lastEncounter;
            _turnSquad = squad;
            _bossPhase = 1;
            var heroes = BuildTurnHeroes(squad);

            var fightGo = new GameObject("TurnBasedBossFight");
            fightGo.transform.SetParent(_sceneRoot.transform, false);
            _turnFight = fightGo.AddComponent<TurnBasedBossFight>();
            _turnFight.OnChanged += RefreshTurnPanel;
            _turnFight.OnPhase2 += OnTurnPhase2;
            _turnFight.OnHeroHeavyHit += OnHeroHeavyHit;
            _turnFight.OnEnded += OnTurnFightEnded;
            _turnActive = true;
            var cam = Camera.main;
            if (cam != null)
            {
                // Same framing as a live fight (see
                // StartTurnBasedFight): FOV 72 at (500, 15,
                // -36) aiming at (500, 13, 6), set before the
                // fight camera captures its home.
                cam.transform.position = new Vector3(500f, 15f, -36f);
                cam.transform.LookAt(new Vector3(500f, 13f, 6f));
                cam.fieldOfView = 72f;
            }
            if (_bossHpText != null) _bossHpText.text = $"STAGE {_lastRecording.BossLevel}  •  {EncounterCatalog.BossName}  {_lastRecording.BossMaxHp} / {_lastRecording.BossMaxHp}";
            SetBossBarFraction(1f);
            if (_hudRoot != null) _hudRoot.SetActive(true);
            if (_turnHud != null) _turnHud.SetActive(true);
            if (_intentLegend != null) _intentLegend.SetActive(false);
            SetFightChrome(true);
            _actionBarOpen = false;
            _barForHero = -1;
            _surrenderArmUntil = 0f;
            if (_surrenderLabel != null) _surrenderLabel.text = "Surrender";
            if (_turnHudRoutine != null) StopCoroutine(_turnHudRoutine);
            _turnHudRoutine = StartCoroutine(TurnHudRoutine());
            EnsureMechBand();
            ResetMechBossPose();
            _turnFight.DroneVisualIsWalker = _walkerDroneTemplate != null;
            _turnFight.ArmReplay(_lastRecording);
            _turnFight.Begin(heroes, _lastRecording.BossMaxHp, _lastRecording.BossAtk,
                _lastRecording.BossDef, _lastRecording.BossLevel, _lastRecording.EnemyScale,
                _aresRoot.transform, _aresVisual.transform, _slamRing,
                _walkerDroneTemplate != null ? _walkerDroneTemplate : _droneTemplate);
        }

        // Force-stop (the view is hiding mid-fight): no completion
        // is applied — the fight is abandoned.
        private void EndTurnFightImmediate()
        {
            EndTurnUiCleanup();
        }

        private void EndTurnUiCleanup()
        {
            _turnActive = false;
            SetFightChrome(false);
            _actionBarOpen = false;
            _barForHero = -1;
            _surrenderArmUntil = 0f;
            if (_surrenderLabel != null) _surrenderLabel.text = "Surrender";
            if (_turnHudRoutine != null) { StopCoroutine(_turnHudRoutine); _turnHudRoutine = null; }
            if (_hudRoot != null) _hudRoot.SetActive(false);
            if (_turnHud != null) _turnHud.SetActive(false);
            if (_turnFight != null)
            {
                _turnFight.OnChanged -= RefreshTurnPanel;
                _turnFight.OnPhase2 -= OnTurnPhase2;
                _turnFight.OnHeroHeavyHit -= OnHeroHeavyHit;
                _turnFight.OnEnded -= OnTurnFightEnded;
                Destroy(_turnFight.gameObject);
                _turnFight = null;
            }
            CleanupTurnFigures();
            // Cinematic C2: never carry a vignette pulse into the
            // next fight.
            _vignetteAlpha = 0f;
            _vignetteApplied = 0f;
            foreach (var strip in _vignetteStrips)
            {
                var c = strip.color;
                c.a = 0f;
                strip.color = c;
            }
            ResetAresVisual();
            if (_ambience != null) _ambience.SetPhase2(false);
            _bossPhase = 1;
            _turnEncounter = null;
            _turnSquad = null;
        }

        // ================= Real-time fight HUD =================

        // Drives the boss HP bar: the fill rect's right anchor
        // carries the fraction (the fill spans anchors
        // 0.01..0.99 of the bar background at full HP).
        private void SetBossBarFraction(float fraction)
        {
            if (_bossHpFill == null) return;
            var rt = _bossHpFill.rectTransform;
            float f = Mathf.Clamp01(fraction);
            rt.anchorMax = new Vector2(0.01f + 0.98f * f, rt.anchorMax.y);
        }

        // Cinematic C3 helpers. PlatePiece builds one flat,
        // non-interactive UI quad; every C3 dressing element is
        // built once and only recoloured / re-anchored on refresh.
        private static Image PlatePiece(Transform parent, string name, Color color,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        // The project's class colours (same values as the map's
        // ClassColor): Infantry steel blue, Ranged orange,
        // Mechanized green.
        private static Color ClassColour(UnitClass cls)
        {
            switch (cls)
            {
                case UnitClass.Ranged: return new Color(0.95f, 0.50f, 0.15f);
                case UnitClass.Mechanized: return new Color(0.40f, 0.60f, 0.35f);
                case UnitClass.Support: return new Color(0.45f, 0.92f, 0.85f);
                default: return new Color(0.40f, 0.55f, 0.80f);
            }
        }

        // Skill-card diamond colour by role: damage burns orange,
        // enemy-affecting control is violet, ally support is blue.
        private static Color SkillIconColour(SkillDefinition skill)
        {
            if (skill.IsAttack) return UIHelpers.Hex("#FF7043");
            if (skill.Id == HeroSkillId.SuppressingFire
                || skill.Id == HeroSkillId.GuardianTaunt)
                return UIHelpers.Hex("#BA68C8");
            return UIHelpers.Hex("#42A5F5");
        }

        // The hero's headshot (same Resources path as HeroesView),
        // or null when not installed.
        private static Texture2D HeroPortraitTexture(UnitId id)
        {
            string path = null;
            switch (id)
            {
                case UnitId.HeroReyes: path = "Textures/HeroIcon_Reyes"; break;
                case UnitId.HeroVega: path = "Textures/HeroIcon_Vega"; break;
                case UnitId.HeroOkafor: path = "Textures/HeroIcon_Okafor"; break;
                case UnitId.HeroWard: path = "Textures/HeroIcon_Ward"; break;
            }
            return path != null ? Resources.Load<Texture2D>(path) : null;
        }

        // Cinematic C3: industrial plating for the shared boss
        // bar — steel lips and corner blocks, amber end caps,
        // segment ticks every 10% across the fill band (the D1
        // cosmetic segmentation), a brighter phase marker at 50%
        // that glows while the core vents, and a warning icon
        // beside the bar that pulses while a slam is charged.
        // Everything is a child of the bar background, so the
        // canvas-fraction fight chrome carries it unchanged.
        private void BuildBarPlating(GameObject barBg)
        {
            var parent = barBg.transform;
            var steel = UIHelpers.Hex("#2A3444");
            var corner = UIHelpers.Hex("#546E7A");
            // Lips (pixel overhang past the bar's edges).
            PlatePiece(parent, "PlateTop", steel,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, 5f));
            PlatePiece(parent, "PlateBottom", steel,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, -5f), new Vector2(0f, 0f));
            PlatePiece(parent, "PlateLeft", steel,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-5f, 0f), new Vector2(0f, 0f));
            PlatePiece(parent, "PlateRight", steel,
                new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(5f, 0f));
            // Corner blocks.
            PlatePiece(parent, "PlateCornerBL", corner,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(-7f, -7f), new Vector2(3f, 3f));
            PlatePiece(parent, "PlateCornerBR", corner,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-3f, -7f), new Vector2(7f, 3f));
            PlatePiece(parent, "PlateCornerTL", corner,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-7f, -3f), new Vector2(3f, 7f));
            PlatePiece(parent, "PlateCornerTR", corner,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-3f, -3f), new Vector2(7f, 7f));
            // Hazard end caps.
            var amber = UIHelpers.Hex("#FF8F00");
            PlatePiece(parent, "PlateCapL", amber,
                new Vector2(0f, 0.06f), new Vector2(0.014f, 0.94f), Vector2.zero, Vector2.zero);
            PlatePiece(parent, "PlateCapR", amber,
                new Vector2(0.986f, 0.06f), new Vector2(1f, 0.94f), Vector2.zero, Vector2.zero);
            // Segment ticks across the fill band (fill spans
            // x 0.01–0.99, y 0.45–0.95 of the bar).
            var tick = new Color(0f, 0f, 0f, 0.45f);
            for (int k = 1; k <= 9; k++)
            {
                float x = 0.01f + 0.098f * k;
                PlatePiece(parent, "PlateTick" + k, tick,
                    new Vector2(x, 0.45f), new Vector2(x, 0.95f),
                    new Vector2(-1f, 0f), new Vector2(1f, 0f));
            }
            _bossPhaseMarker = PlatePiece(parent, "PlatePhaseMarker",
                UIHelpers.Hex("#FFB300"),
                new Vector2(0.5f, 0.06f), new Vector2(0.5f, 0.94f),
                new Vector2(-2f, 0f), new Vector2(2f, 0f));
            // Slam warning icon just past the bar's right end.
            _slamIcon = UIHelpers.LabelInRect(barBg, "SlamIcon", "⚠", 30,
                UIHelpers.Hex("#FF7043"), new Rect(1.01f, 0.05f, 1.08f, 0.95f),
                TextAnchor.MiddleCenter);
            _slamIcon.raycastTarget = false;
            _slamIcon.verticalOverflow = VerticalWrapMode.Overflow;
            _slamIcon.gameObject.SetActive(false);
        }

        // Cinematic C3: portrait medallion state — texture set
        // once per hero, HP sliver and frame colour per refresh,
        // downed heroes greyed with a red slash. The acting
        // hero's frame is repainted gold every frame in Update.
        private void RefreshPortraits()
        {
            if (_turnFight == null) return;
            _actingPortrait = -1;
            for (int i = 0; i < 4; i++)
            {
                if (_portraitFrames[i] == null) continue;
                bool has = i < _turnFight.Heroes.Count;
                _portraitFrames[i].gameObject.SetActive(has);
                if (!has) continue;
                var hero = _turnFight.Heroes[i];
                if (_portraitIds[i] != hero.Member.Definition.Id)
                {
                    _portraitIds[i] = hero.Member.Definition.Id;
                    _portraitImages[i].texture =
                        HeroPortraitTexture(hero.Member.Definition.Id);
                }
                var rt = _portraitHpFills[i].rectTransform;
                float f = hero.MaxHp > 0
                    ? Mathf.Clamp01((float)hero.Hp / hero.MaxHp) : 0f;
                rt.anchorMax = new Vector2(0.07f + 0.86f * f, rt.anchorMax.y);
                _portraitImages[i].color = hero.Alive
                    ? Color.white : new Color(0.35f, 0.35f, 0.35f, 1f);
                _portraitSlashes[i].SetActive(!hero.Alive);
                if (_portraitLevels[i] != null)
                    _portraitLevels[i].text = "Lv " + hero.Level;
                if (hero.Alive && !hero.Acted && !_turnFight.Finished
                    && _turnFight.SelectedHero == i)
                    _actingPortrait = i;
                _portraitFrames[i].color = !hero.Alive
                    ? new Color(0.25f, 0.25f, 0.28f, 1f)
                    : ClassColour(hero.Member.Definition.Class);
            }
        }

        private void BuildFightHud()
        {
            _hudRoot = new GameObject("FightHud");
            _hudRoot.transform.SetParent(_root.transform, false);
            var hudRt = _hudRoot.AddComponent<RectTransform>();
            hudRt.anchorMin = Vector2.zero;
            hudRt.anchorMax = Vector2.one;
            hudRt.offsetMin = Vector2.zero;
            hudRt.offsetMax = Vector2.zero;

            // Boss HP bar across the top — BELOW the resource row
            // (restack 2026-11-11): at its old height (0.93–0.985)
            // the bar sat on top of the TopBar's chip texts (they
            // are vertically centred in the 140px bar, glyphs
            // reaching ~0.92), hiding the BIO/ALLOY/He-3 amounts on
            // the phone. The whole fight stack (bar, order, intent,
            // warning) shifted down together; the fill and text are
            // children of the background, so they move with it.
            var barBg = UIHelpers.Panel(_hudRoot, "BossHpBg", UIHelpers.Hex("#0D1420"),
                new Vector2(0.22f, 0.845f), new Vector2(0.78f, 0.90f), Vector2.zero, Vector2.zero);
            var fillGo = new GameObject("BossHpFill");
            fillGo.transform.SetParent(barBg.transform, false);
            var fillRt = fillGo.AddComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0.01f, 0.45f);
            fillRt.anchorMax = new Vector2(0.99f, 0.95f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            _bossHpFill = fillGo.AddComponent<Image>();
            _bossHpFill.color = UIHelpers.Hex("#C62828");
            // Plain (Simple) image: the bar's fraction is driven
            // by the fill rect's anchors (SetBossBarFraction).
            // A sprite-less Filled image does not clip in this
            // Unity version — the bar sat at full width while
            // the boss lost HP (spotted by Patrick 2026-11-10).
            _bossHpFill.type = Image.Type.Simple;
            // Cinematic C3: plating, segment ticks, phase marker
            // and the slam icon dress the bar (children of the
            // background, so they ride the fight chrome).
            BuildBarPlating(barBg);
            _bossHpText = UIHelpers.LabelInRect(barBg, "BossHpText", EncounterCatalog.BossName, 22, Color.white,
                new Rect(0.02f, 0.02f, 0.98f, 0.98f), TextAnchor.MiddleCenter);

            // Telegraph warning, big and centre-top (moved down
            // with the 2026-11-11 restack, clear of the intent line).
            _warningText = UIHelpers.LabelInRect(_hudRoot, "Warning", "", 44, UIHelpers.Hex("#FF7043"),
                new Rect(0.25f, 0.605f, 0.75f, 0.725f), TextAnchor.MiddleCenter);
            _warningText.gameObject.SetActive(false);

            // Hero chips along the bottom: tap a chip to dash that
            // hero. Built per fight by BuildFightChips.
            _chipsContent = new GameObject("HeroChips");
            _chipsContent.transform.SetParent(_hudRoot.transform, false);
            var chipsRt = _chipsContent.AddComponent<RectTransform>();
            chipsRt.anchorMin = new Vector2(0.24f, 0.015f);
            chipsRt.anchorMax = new Vector2(0.76f, 0.115f);
            chipsRt.offsetMin = Vector2.zero;
            chipsRt.offsetMax = Vector2.zero;
            var chipsLayout = _chipsContent.AddComponent<HorizontalLayoutGroup>();
            chipsLayout.spacing = 12;
            chipsLayout.childAlignment = TextAnchor.MiddleCenter;
            chipsLayout.childControlWidth = true;
            chipsLayout.childControlHeight = true;
            chipsLayout.childForceExpandWidth = true;
            chipsLayout.childForceExpandHeight = true;

            // Drone focus buttons (shown by the HUD tick while
            // drones live): tap to set squad focus fire.
            for (int i = 0; i < 3; i++)
            {
                int droneIndex = i;
                var btn = UIHelpers.Button(_hudRoot, "DroneBtn" + (i + 1), "DRONE " + (i + 1), 22,
                    UIHelpers.Hex("#4A1420"), Color.white);
                var btnRt = btn.GetComponent<RectTransform>();
                btnRt.anchorMin = new Vector2(0.845f, 0.86f - i * 0.075f);
                btnRt.anchorMax = new Vector2(0.99f, 0.925f - i * 0.075f);
                btnRt.offsetMin = Vector2.zero;
                btnRt.offsetMax = Vector2.zero;
                btn.onClick.AddListener(() =>
                {
                    if (_aresController != null && droneIndex < _aresController.Drones.Count)
                        _aresController.SetFocusDrone(_aresController.Drones[droneIndex]);
                });
                btn.gameObject.SetActive(false);
                _droneButtons.Add(btn);
            }

            _hudRoot.SetActive(false);
        }

        private void BuildFightChips()
        {
            _chips.Clear();
            for (int i = _chipsContent.transform.childCount - 1; i >= 0; i--)
                Destroy(_chipsContent.transform.GetChild(i).gameObject);

            foreach (var combatant in _combatants)
            {
                var captured = combatant;
                var chipGo = new GameObject("Chip_" + combatant.DisplayName);
                chipGo.transform.SetParent(_chipsContent.transform, false);
                var chipImg = chipGo.AddComponent<Image>();
                chipImg.color = UIHelpers.Hex("#14202F");
                var btn = chipGo.AddComponent<Button>();
                btn.targetGraphic = chipImg;
                btn.onClick.AddListener(() => captured.TryDash());
                var nameText = UIHelpers.LabelInRect(chipGo, "ChipName",
                    combatant.DisplayName + " — TAP TO DASH", 20, Color.white,
                    new Rect(0.04f, 0.52f, 0.96f, 0.97f), TextAnchor.MiddleCenter);
                var hpBg = new GameObject("ChipHpBg");
                hpBg.transform.SetParent(chipGo.transform, false);
                var hpBgRt = hpBg.AddComponent<RectTransform>();
                hpBgRt.anchorMin = new Vector2(0.05f, 0.30f);
                hpBgRt.anchorMax = new Vector2(0.95f, 0.48f);
                hpBgRt.offsetMin = Vector2.zero;
                hpBgRt.offsetMax = Vector2.zero;
                var hpBgImg = hpBg.AddComponent<Image>();
                hpBgImg.color = UIHelpers.Hex("#0A0F16");
                var hpGo = new GameObject("ChipHpFill");
                hpGo.transform.SetParent(hpBg.transform, false);
                var hpRt = hpGo.AddComponent<RectTransform>();
                hpRt.anchorMin = Vector2.zero;
                hpRt.anchorMax = Vector2.one;
                hpRt.offsetMin = Vector2.zero;
                hpRt.offsetMax = Vector2.zero;
                var hpFill = hpGo.AddComponent<Image>();
                hpFill.color = UIHelpers.Hex("#43A047");
                hpFill.type = Image.Type.Filled;
                hpFill.fillMethod = Image.FillMethod.Horizontal;
                hpFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                hpFill.fillAmount = 1f;
                var dashGo = new GameObject("ChipDashFill");
                dashGo.transform.SetParent(chipGo.transform, false);
                var dashRt = dashGo.AddComponent<RectTransform>();
                dashRt.anchorMin = new Vector2(0.05f, 0.08f);
                dashRt.anchorMax = new Vector2(0.95f, 0.22f);
                dashRt.offsetMin = Vector2.zero;
                dashRt.offsetMax = Vector2.zero;
                var dashFill = dashGo.AddComponent<Image>();
                dashFill.color = UIHelpers.Hex("#29B6F6");
                dashFill.type = Image.Type.Filled;
                dashFill.fillMethod = Image.FillMethod.Horizontal;
                dashFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                dashFill.fillAmount = 1f;
                _chips.Add(new HeroChip { Combatant = combatant, HpFill = hpFill, DashFill = dashFill, NameText = nameText });
            }
        }

        private void ShowWarning(string text)
        {
            if (_warningText == null) return;
            _warningText.text = text;
            _warningText.gameObject.SetActive(true);
            _warningUntil = Time.time + 1.4f;
        }

        private IEnumerator FightHudRoutine()
        {
            while (_realtimeActive)
            {
                RefreshFightHud();
                yield return new WaitForSeconds(0.1f);
            }
        }

        private void RefreshFightHud()
        {
            if (_warningText != null && _warningText.gameObject.activeSelf && Time.time > _warningUntil)
                _warningText.gameObject.SetActive(false);
            foreach (var chip in _chips)
            {
                if (chip.Combatant == null) continue;
                if (chip.HpFill != null) chip.HpFill.fillAmount = chip.Combatant.HealthFraction;
                if (chip.DashFill != null) chip.DashFill.fillAmount = chip.Combatant.DashCooldownFraction;
                if (chip.NameText != null)
                    chip.NameText.text = chip.Combatant.IsAlive
                        ? chip.Combatant.DisplayName + " — TAP TO DASH"
                        : chip.Combatant.DisplayName + " — DOWN";
            }
            // Drone focus buttons: visible while that drone lives.
            if (_aresController != null)
            {
                for (int i = 0; i < _droneButtons.Count; i++)
                {
                    var drone = i < _aresController.Drones.Count ? _aresController.Drones[i] : null;
                    bool show = drone != null && drone.IsAlive;
                    _droneButtons[i].gameObject.SetActive(show);
                    if (show)
                    {
                        var label = _droneButtons[i].GetComponentInChildren<Text>();
                        if (label != null)
                        {
                            string focus = _aresController.HeroTarget() == drone ? " ◄ FOCUS" : "";
                            label.text = $"DRONE {i + 1}  {(int)(drone.HealthFraction * 100f)}%{focus}";
                        }
                    }
                }
            }
            // Phase 2: the exposed core pulses.
            if (_bossPhase == 2 && _coreMaterial != null && _coreMaterial.HasProperty("_EmissionColor"))
            {
                float pulse = 1.6f + Mathf.Sin(Time.time * 6f) * 0.9f;
                _coreMaterial.SetColor("_EmissionColor", _coreBaseEmission * pulse);
            }
        }

        private void ShowResult(BattleResult result)
        {
            var body = new System.Text.StringBuilder();
            body.AppendLine(result.Victory ? "VICTORY!" : (result.Timeout ? "DEFEAT — TIMEOUT" : "DEFEAT"));
            body.AppendLine($"{result.EncounterName}  •  Energy spent: {result.EnergySpent}");
            if (result.Victory)
            {
                body.AppendLine($"Reward: {CostText(result.RewardEarned)}");
                if (result.Flawless) body.AppendLine("Flawless victory: +25% XP bonus applied.");
                if (result.EnergyRefund > 0)
                    body.AppendLine($"Energy refunded: +{result.EnergyRefund} to your reserve.");
            }
            else
            {
                body.AppendLine("No reward (defeat). Energy is not refunded.");
            }
            if (result.CasualtyNames.Count == 0 && result.HeroCasualtyNames.Count == 0)
            {
                body.AppendLine("Casualties: none");
            }
            else
            {
                if (result.CasualtyNames.Count > 0)
                    body.AppendLine("Injured: " + BattleResult.SummarizeNames(result.CasualtyNames) + " — heal them at the Hospital.");
                if (result.HeroCasualtyNames.Count > 0)
                    body.AppendLine("Heroes down: " + string.Join(", ", result.HeroCasualtyNames) + " — heroes recover after the fight.");
            }
            body.AppendLine($"XP pool: {result.XpPool}");
            if (result.XpGains.Count == 0)
            {
                body.AppendLine("No XP gained.");
            }
            else
            {
                foreach (var gain in result.XpGains)
                {
                    if (gain.NewLevel > gain.OldLevel)
                        body.AppendLine($"{gain.UnitName}: Lv {gain.OldLevel} → Lv {gain.NewLevel}");
                }
            }
            MapExcursionService.AppendGuide(body, result);
            if (result.GearDrop != null)
                body.AppendLine($"New gear: {GearService.DescribeShort(result.GearDrop)}");
            _resultText.text = EmphasizeOutcome(body.ToString());
        }

        private static string CostText(ResourceCost cost)
        {
            var parts = new List<string>();
            if (cost.Biomass > 0) parts.Add($"{cost.Biomass} Biomass");
            if (cost.Alloy > 0) parts.Add($"{cost.Alloy} Alloy");
            if (cost.Helium3 > 0) parts.Add($"{cost.Helium3} Helium-3");
            return parts.Count > 0 ? string.Join(", ", parts) : "None";
        }
    }

    /// <summary>Drag source for lair roster cards (2026-11-30):
    /// a mostly-horizontal drag lifts a portrait ghost toward
    /// the team slots, while a mostly-vertical drag belongs to
    /// the roster's ScrollRect (scrolling wins). A plain tap
    /// still goes through the card's Button; DragFinished lets
    /// the view swallow the click a finished drag raises.</summary>
    public class LairHeroDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public int HeroIndex;
        public ScrollRect Scroll;
        public Texture2D Portrait;
        public Color FallbackColor = Color.gray;
        public System.Action<int, Vector2, Camera> DropAttempt;
        public System.Action DragFinished;

        private bool _decided;
        private bool _owned;
        private bool _forwarding;
        private Vector2 _start;
        private GameObject _ghost;
        private RectTransform _ghostRt;
        private Canvas _canvas;

        public void OnBeginDrag(PointerEventData eventData)
        {
            _decided = false;
            _owned = false;
            _forwarding = false;
            _start = eventData.position;
        }

        public void OnDrag(PointerEventData eventData)
        {
            // This component sits on the card, so it wins
            // the drag ahead of the roster's ScrollRect —
            // vertical gestures are forwarded to the scroll
            // by hand, or the list could never scroll.
            if (_forwarding)
            {
                if (Scroll != null) Scroll.OnDrag(eventData);
                return;
            }
            if (!_decided)
            {
                Vector2 d = eventData.position - _start;
                if (d.magnitude < 24f) return;
                _decided = true;
                _owned = Mathf.Abs(d.x) > Mathf.Abs(d.y);
                if (_owned)
                {
                    if (Scroll != null) Scroll.enabled = false;
                    MakeGhost(eventData);
                }
                else
                {
                    _forwarding = true;
                    if (Scroll != null)
                    {
                        Scroll.OnBeginDrag(eventData);
                        Scroll.OnDrag(eventData);
                    }
                }
                return;
            }
            if (_owned && _ghostRt != null && _canvas != null)
            {
                var canvasRt = _canvas.GetComponent<RectTransform>();
                Vector2 local;
                if (canvasRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        canvasRt, eventData.position, eventData.pressEventCamera, out local))
                    _ghostRt.localPosition = local;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_forwarding)
            {
                _forwarding = false;
                if (Scroll != null) Scroll.OnEndDrag(eventData);
                return;
            }
            bool wasOwned = _owned;
            if (wasOwned && DropAttempt != null)
                DropAttempt(HeroIndex, eventData.position, eventData.pressEventCamera);
            Cleanup();
            if (wasOwned && DragFinished != null) DragFinished();
        }

        private void MakeGhost(PointerEventData eventData)
        {
            _canvas = GetComponentInParent<Canvas>();
            if (_canvas == null) return;
            _ghost = new GameObject("HeroDragGhost");
            _ghost.transform.SetParent(_canvas.transform, false);
            _ghostRt = _ghost.AddComponent<RectTransform>();
            _ghostRt.sizeDelta = new Vector2(84f, 84f);
            if (Portrait != null)
            {
                var raw = _ghost.AddComponent<RawImage>();
                raw.texture = Portrait;
                raw.color = new Color(1f, 1f, 1f, 0.85f);
                raw.raycastTarget = false;
            }
            else
            {
                var img = _ghost.AddComponent<Image>();
                img.color = new Color(FallbackColor.r, FallbackColor.g, FallbackColor.b, 0.85f);
                img.raycastTarget = false;
            }
            _ghost.transform.SetAsLastSibling();
            var canvasRt = _canvas.GetComponent<RectTransform>();
            Vector2 local;
            if (canvasRt != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRt, eventData.position, eventData.pressEventCamera, out local))
                _ghostRt.localPosition = local;
        }

        private void Cleanup()
        {
            if (_ghost != null) Destroy(_ghost);
            _ghost = null;
            _ghostRt = null;
            if (Scroll != null) Scroll.enabled = true;
            _owned = false;
        }

        private void OnDisable()
        {
            Cleanup();
        }
    }
}
