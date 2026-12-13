using System;
using System.Collections;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Audio;
using LunarDominion.Expeditions;
using UnityEngine;

namespace LunarDominion.Boss
{
    /// <summary>One hero in the turn-based boss fight: fight-only
    /// state (HP, shields, buffs, cooldowns) layered over the
    /// persistent SquadCombatant. Nothing here is saved — buffs and
    /// cooldowns live and die with the fight.</summary>
    public class TurnHeroState
    {
        public SquadCombatant Member;
        public GameObject Figure;
        public Vector3 Home;
        public Quaternion OrigRot;
        public Transform ModelNormal;
        public Transform ModelSelected;
        public int MaxHp;
        public int Hp;
        public int Atk;
        public int Def;
        public int Speed;
        // Gear (2026-11-28): the hero's Accuracy / Resistance
        // from equipped pieces, set by the view at build time.
        // They scale debuff magnitudes deterministically (the
        // escalation's ACC/RES rule); both are 0 ungeared.
        public int Accuracy;
        public int Resistance;
        // Ladder escalation (2026-11-28): debuffs the boss and
        // its drones lay on this hero. Magnitudes are fractions
        // (0.15 = -15%); EffDef / HeroAtk fold them in, and the
        // SPD-down is a flat cut folded into EffSpeed.
        public int DefDownRounds;
        public float DefDownMag;
        public int AtkDownRounds;
        public float AtkDownMag;
        public int SpdDownRounds;
        public int EffSpeed => Math.Max(1, Speed - (SpdDownRounds > 0 ? TurnBasedBossFight.SpdDownFlat : 0));
        public int Shield;
        public int ShieldRounds;
        public bool Alive = true;
        // Result screen (2026-12-09, Patrick): per-hero fight
        // totals for the post-fight cards — damage dealt to
        // the boss and to his drones, healing performed
        // (Ward), and the round the hero fell (0 = never).
        public int BossDamage;
        public int DroneDamage;
        public int HealingDone;
        public int DownRound;
        public bool Acted;
        public bool Defending;
        public int AtkBuffRounds;
        public int DefBuffRounds;
        public int WardDefBuffRounds;
        public int DeadeyeCharges;
        public int SerumStacks;
        public readonly int[] Cooldowns = new int[3];

        // Skill ranks (2026-12-12): this hero's rank in each
        // skill slot (SkillCatalog.ForHero order), set at
        // combatant creation from SkillProgressService, and
        // the buff magnitudes the casts actually applied —
        // EffDef / HeroAtk / ConsumeDeadeye read the stored
        // magnitude, so a buff keeps the strength it was
        // cast with. Defaults are the Rank 1 numbers.
        public int[] SkillRanks = { 1, 1, 1 };
        public float AtkBuffMult = 1f;
        public float DefBuffMult = 1f;
        public float WardDefBuffMult = 1f;
        public float DeadeyeMultActive = 1.50f;

        public string Name => Member != null ? Member.Definition.DisplayName : "Hero";
        public UnitClass Class => Member.Definition.Class;
        public int Level => Member.Unit.Level;

        /// <summary>Defense with the active DEF buffs applied
        /// (the boss's hits are computed against this): Reyes'
        /// Bulwark and Ward's Nano-Weave are separate counters
        /// and stack multiplicatively while both run.</summary>
        public int EffDef => Mathf.RoundToInt(Def
            * (DefBuffRounds > 0 ? DefBuffMult : 1f)
            * (WardDefBuffRounds > 0 ? WardDefBuffMult : 1f)
            * (DefDownRounds > 0 ? 1f - DefDownMag : 1f));
    }

    /// <summary>Drone roles (ladder escalation, 2026-11-28):
    /// Standard shoots the weakest hero; Suppressor strips DEF
    /// (stage 5+); Support repairs the boss's debuffs or
    /// reinforces its DEF (stage 12+).</summary>
    public enum DroneKind { Standard, Suppressor, Support }

    /// <summary>One sub-drone in the turn-based boss fight
    /// (summoned at Phase 2). Mechanized class for counters, no
    /// DEF — heroes chew through them fast; their job is to soak
    /// actions and chip the weakest hero.</summary>
    public class TurnDroneState
    {
        public GameObject Figure;
        public GameObject BarRoot;
        public Transform BarFill;
        public Vector3 Home;
        public int MaxHp;
        public int Hp;
        public int Atk;
        public int Speed;
        public bool Alive = true;
        public string Name;
        // Escalation (2026-11-28): the drone's role and its
        // Accuracy for the debuff rule (stage - 4; 0 for
        // Standard drones and below stage 5).
        public DroneKind Kind;
        public int Acc;
    }

    /// <summary>One entry of the round's turn order for the
    /// lair's order strip.</summary>
    public class TurnOrderEntry
    {
        public string Label;
        public int Speed;
        public bool Current;
        public bool Done;
    }

    /// <summary>The turn-based A.R.E.S.-09 boss fight
    /// (2026-11-10 spec, replacing the real-time mode as the
    /// arena fight; the real-time classes stay in the project,
    /// dormant). Round structure: a speed-ordered queue — each
    /// round, heroes, the boss and any drones act in Speed order
    /// (heroes gain +2 Speed per level; the boss gains +2 per
    /// ladder level) — the player choosing each hero's action
    /// when their slot comes up (Attack / Defend / 3 skills on
    /// round cooldowns), the boss answering with its skill
    /// rotation (basic strike at the weakest hero, Thermal Sweep
    /// every 3rd boss turn, telegraphed Seismic Slam, drones at
    /// 50% HP, Phase 2 core venting). 20 rounds; the boss still
    /// standing at the cap is a timeout defeat. All damage flows
    /// through CombatService.Damage; buffs scale its inputs.</summary>
    /// <summary>One player order in a turn-based boss fight,
    /// recorded as it is given (fight replay, 2026-12-09).
    /// The fight's combat math is deterministic, so applying
    /// the same orders to the same starting numbers
    /// reproduces the fight exactly.</summary>
    public class FightDecision
    {
        public const int Attack = 0;
        public const int Skill = 1;
        public const int Target = 2;
        public const int Cancel = 3;
        public const int Defend = 4;
        public const int Surrender = 5;

        public int Kind;
        public int Slot;       // skill slot when Kind == Skill
        public int TargetIndex; // 0 = the boss, 1.. = drones when Kind == Target
    }

    /// <summary>One hero's starting stat block in a recording.</summary>
    public class RecordedHeroStats
    {
        public int MaxHp;
        public int Atk;
        public int Def;
        public int Speed;
        public int Accuracy;
        public int Resistance;
    }

    /// <summary>Everything needed to re-run a finished fight:
    /// the boss numbers, each hero's starting stat block, and
    /// the player's orders in the order they were given.</summary>
    public class FightRecording
    {
        public int BossLevel;
        public int BossMaxHp;
        public int BossAtk;
        public int BossDef;
        public float EnemyScale;
        public readonly List<RecordedHeroStats> Heroes = new List<RecordedHeroStats>();
        public readonly List<FightDecision> Decisions = new List<FightDecision>();
    }

    public class TurnBasedBossFight : MonoBehaviour
    {
        // ---- Tuning (the spec's numbers) ----
        // Skill magnitudes live in SkillCatalog's rank
        // tables since the rank feature (2026-12-12); the
        // durations that never scale stay as consts here.
        public const int MaxRounds = 20;
        public const int RallyRounds = 3;
        public const int SuppressRounds = 2;
        public const int AegisRounds = 3;
        public const int ArmorBreakRounds = 2;
        public const int NanoWeaveRounds = 3;

        private const float SweepAtkMult = 0.60f;
        private const float SlamAtkMult = 1.20f;
        private const float VentBurnMult = 0.42f;
        private const float VentVulnMult = 1.25f;
        private const int DroneBaseHp = 170;
        private const float DroneAtkFrac = 0.20f;
        private const int DroneSpeed = 55;
        // Drone figure scale (2026-11-11): the template was
        // sized for the 3x boss; at 6x the drones read as floor
        // clutter, so the turn-based fight summons them doubled
        // (Patrick: 'make the drones bigger with a glow' — the
        // glow ring/eye live in BossLairView's drone template).
        private const float DroneFigureScale = 2f;

        // Lair hero presence (Patrick 2026-12-04, Raid-style):
        // turn-fight hero figures are built at twice their
        // camp size, so the squad reads as champions rather
        // than floor clutter against the 3x boss. The view
        // applies it to the figures and their floating bars;
        // the fight uses it for the hero-side effect heights
        // (chest point, damage numbers) and the target marker.
        public const float HeroFigureScale = 2f;

        // Ladder escalation tuning (2026-11-28 — design doc
        // files/Lunar-Dominion-Ladder-Escalation-Design-2026-11-28.md;
        // magnitudes are the calibration pass-1 placeholders).
        // Stages 1-4 are the original fight; the kit ramps in
        // from stage 5, one ingredient at a time.
        public const float SuppressorDefDownMag = 0.20f;
        public const int SuppressorDefDownRounds = 2;
        public const float SweepAtkDownMag = 0.15f;
        public const int SweepAtkDownRounds = 2;
        public const int SpdDownFlat = 10;
        public const int SpdDownRounds = 2;
        public const float SupportDefBuffMult = 1.20f;
        public const int SupportDefBuffRounds = 2;
        public const float BarrageAtkMult = 1.60f;

        public readonly List<TurnHeroState> Heroes = new List<TurnHeroState>();
        public readonly List<TurnDroneState> Drones = new List<TurnDroneState>();
        public readonly List<string> Log = new List<string>();

        public int BossMaxHp { get; private set; }
        public int BossHp { get; private set; }

        // Leaderboards (2026-11-24): damage actually dealt this
        // fight (HP removed; overkill is not counted), read by
        // the view at fight end for Robot Lair Damage points.
        public int TotalBossDamageDealt { get; private set; }
        public int TotalDroneDamageDealt { get; private set; }
        public int DronesDestroyed { get; private set; }
        /// <summary>This fight's replay recording: built at
        /// Begin from the starting numbers, with the player's
        /// orders appended as they are given. Null before
        /// Begin.</summary>
        public FightRecording Recording { get; private set; }
        /// <summary>True while this fight is a replay: input
        /// from the view is ignored and the recorded orders
        /// drive the heroes.</summary>
        public bool IsReplaying { get; private set; }
        private FightRecording _replaySource;
        private Queue<FightDecision> _replayQueue;
        private bool _drivingReplay;
        public int BossAtk { get; private set; }
        public int BossDef { get; private set; }
        public int BossLevel { get; private set; }

        /// <summary>Turn-order speed of the boss: 45 + 2 per
        /// ladder level (L1 47, L15 75) — early levels act late,
        /// the capstone cuts in ahead of all but the fastest
        /// heroes.</summary>
        public int BossSpeed => 45 + 2 * BossLevel;
        public int Round { get; private set; }
        public bool Finished { get; private set; }
        public bool Busy { get; private set; }
        public bool AwaitingTarget { get; private set; }
        public int SelectedHero { get; private set; } = -1;
        public bool SlamCharged => _slamCharged;
        /// <summary>True while the core is venting (Phase 2 vent
        /// window): the view flares the core material (C2).</summary>
        public bool VentActive => _ventActive;
        public bool Phase2 => _phase2;

        /// <summary>Raised after every state change; the lair
        /// view refreshes its turn panel from it.</summary>
        public event Action OnChanged;
        /// <summary>Raised once when Phase 2 begins (the view
        /// switches the arena ambience / core pulse).</summary>
        public event Action OnPhase2;
        /// <summary>Raised when a hero takes a heavy hit — actual
        /// HP damage of at least 25% of their max HP in one blow;
        /// the payload is the fraction of max HP lost. The view
        /// pulses its red vignette from this (Cinematic C2).</summary>
        public event Action<float> OnHeroHeavyHit;
        /// <summary>(victory, timeout, fallen squad indices) —
        /// raised once, after the outro animation.</summary>
        public event Action<bool, bool, List<int>> OnEnded;

        private Transform _bossRoot;
        private Transform _bossVisual;
        private Vector3 _bossVisualOrigPos;
        private Quaternion _bossVisualOrigRot;

        // ---- Phase 3 (2026-11-11): code-driven posing of the
        // A.R.E.S. pivot rig (the FBX empties: Hips, Torso, Head,
        // ShoulderL/R, knees). Poses are Euler offsets composed
        // on each pivot's captured initial rotation — the rig's
        // own local rotations are safe to pose (unlike the FBX
        // root's). Presentation only: damage, timing of damage
        // application and the economy are untouched. The initial
        // pose is kept in statics because the fight component is
        // recreated per fight while the model persists: a later
        // fight first restores the authored pose, so a victory
        // collapse never leaks into the next fight's "initial".
        private Transform _rigHips, _rigTorso, _rigHead, _rigShoulderL, _rigShoulderR, _rigKneeL, _rigKneeR;
        private bool _rigOk;
        private Vector3 _hipsUpInParent = Vector3.up;
        private float _hipsParentScale = 6f;
        private static bool _rigCaptured;
        private static Quaternion _sHipsRot, _sTorsoRot, _sHeadRot, _sShLRot, _sShRRot, _sKneeLRot, _sKneeRRot;
        private static Vector3 _sHipsPos;
        private static bool _sHasShoulders, _sHasKnees;
        // Pose state: current values ease toward the targets in
        // Update; idle sway/scan and the recoil impulse layer on
        // top at application time; _defeatP is driven directly
        // by FinishRoutine (Update stops once Finished).
        private float _poseTorsoPitch, _poseTorsoPitchT;
        private float _poseTorsoYaw, _poseTorsoYawT;
        private float _poseShoulder, _poseShoulderT;
        private float _poseHipsDip, _poseHipsDipT;   // world units, down is negative-applied
        private float _recoil;
        private float _defeatP;
        private TelegraphRing _slamRing;
        private GameObject _droneTemplate;
        private float _enemyScale = 1f;

        // Set by the view before Begin: the drone template is
        // the mini-walker visual (grounded escorts) rather than
        // the primitive hover drones. Placement and bar height
        // follow the visual; the drone stats never change.
        public bool DroneVisualIsWalker { get; set; }

        // World-space height at which hits, sparks and damage
        // numbers land on a drone figure: mid-body on the tall
        // walker, centre of the little hovering drone otherwise.
        private float DroneBodyHeight => DroneVisualIsWalker ? 4.0f : 2.2f;

        private int _bossTurn;
        private bool _slamCharged;
        private bool _phase2;
        private bool _dronesSummoned;
        private bool _pendingSummon;
        private bool _ventActive;
        private int _bossAtkDebuffRounds;
        private float _bossAtkDebuffMag;
        private int _bossDefDebuffRounds;
        private float _bossDefDebuffMag;
        // Escalation state (2026-11-28): the Support drone's
        // boss DEF buff, the stage-10 second drone wave, and
        // the stage-13 Rocket Barrage lock-on.
        private int _bossDefBuffRounds;
        private bool _phase25;
        private bool _pendingSummon2;
        private bool _wave2Summoned;
        private bool _barrageCharged;
        private TurnHeroState _barrageTarget;
        // The barrage's missile model (Patrick 2026-12-01):
        // the Mech pack's guided missile, installed by
        // Patrick as Resources/Models/BossMissile. Loaded
        // once per fight object; a missing install keeps
        // the glowing-slug rockets. The fit (centre, align
        // rotation, uniform scale) is measured from the
        // model's own renderer bounds on first use, so the
        // model's authored size and axis do not matter —
        // only its nose direction is unknowable from
        // bounds: if it ever flies tail-first, flip
        // MissileFlip.
        private GameObject _missilePrefab;
        private bool _missileLoadTried;
        private bool _missileFitDone;
        private Vector3 _missileCentre;
        private Quaternion _missileAlign = Quaternion.identity;
        private float _missileScale = 1f;
        private const bool MissileFlip = false;
        private const float MissileLength = 2.6f;
        private int _tauntRounds;
        private TurnHeroState _tauntHero;
        private bool _pendingAttack;
        private int _pendingSkillSlot = -1;

        // Speed-ordered turn queue (2026-11-10): a round is one
        // pass through the queue — heroes, the boss and drones
        // interleaved by Speed instead of heroes-then-boss.
        private enum ActorKind { Hero, Boss, Drone }

        private struct TurnActor
        {
            public ActorKind Kind;
            public int Index;
            public int Speed;
        }

        private readonly List<TurnActor> _order = new List<TurnActor>();
        private int _orderStep;

        private int BossEffAtk => Mathf.RoundToInt(BossAtk * (_bossAtkDebuffRounds > 0 ? 1f - _bossAtkDebuffMag : 1f));
        private int BossEffDef => Mathf.RoundToInt(BossDef
            * (_bossDefDebuffRounds > 0 ? 1f - _bossDefDebuffMag : 1f)
            * (_bossDefBuffRounds > 0 ? SupportDefBuffMult : 1f));

        /// <summary>The boss's Accuracy / Resistance (escalation,
        /// 2026-11-28): 2 per stage past 4 (stage 5: 2, stage 15:
        /// 22); 0 below stage 5, where no debuffs fly.</summary>
        public int BossAcc => BossLevel >= 5 ? 2 * (BossLevel - 4) : 0;
        public int BossRes => BossAcc;
        public bool BarrageCharged => _barrageCharged;

        /// <summary>The escalation's ACC/RES rule: a debuff's
        /// magnitude scales by 1 - clamp(target RES - attacker
        /// ACC, 0, 50) / 100 — Resistance blunts a debuff by up
        /// to half, Accuracy claws the blunting back. Fully
        /// deterministic; duration is never scaled in v1.</summary>
        public static float DebuffScale(int targetRes, int attackerAcc)
        {
            int net = Mathf.Clamp(targetRes - attackerAcc, 0, 50);
            return 1f - net / 100f;
        }

        /// <summary>Active boss-side status for the lair's
        /// intent line: debuff/buff percentages and, from stage
        /// 5, the boss's ACC/RES. Empty when nothing applies.</summary>
        public string BossStatusSuffix()
        {
            var parts = new List<string>();
            if (_bossAtkDebuffRounds > 0) parts.Add($"boss ATK -{Mathf.RoundToInt(_bossAtkDebuffMag * 100f)}%");
            if (_bossDefDebuffRounds > 0) parts.Add($"boss DEF -{Mathf.RoundToInt(_bossDefDebuffMag * 100f)}%");
            if (_bossDefBuffRounds > 0) parts.Add($"boss DEF +{Mathf.RoundToInt((SupportDefBuffMult - 1f) * 100f)}%");
            if (BossAcc > 0) parts.Add($"ACC {BossAcc} / RES {BossRes}");
            return parts.Count == 0 ? "" : "  •  " + string.Join("  •  ", parts);
        }

        // ================= Camera shake (Phase 5) =================
        // A shake is a temporary positional offset driven from
        // Update: while a shake is active the camera sits at the
        // captured base position plus Perlin-noise jitter scaled
        // by the remaining strength; while idle the base tracks
        // the camera, so any framing the view applies between
        // fights is adopted automatically. Since Cinematic C1 the
        // base pose itself is owned by the BossFightCamera shot
        // director while a fight runs — the shake offsets from
        // the director's pose, unchanged. Strengths: slam landing
        // 0.55, boss collapse 0.45, hero down 0.25, phase 2 onset
        // 0.2, basic blast impact 0.12. One knob: ShakeGain.
        private const float ShakeGain = 1.4f;
        private Camera _cam;
        private Vector3 _camBasePos;
        private float _shake;

        // Cinematic C1: the shot director (created in Begin).
        public BossFightCamera Director { get; private set; }

        /// <summary>Tap-to-skip for camera shots: the lair view
        /// calls this on a non-UI tap while an action plays.</summary>
        public void SkipShot()
        {
            if (Director != null) Director.SnapHome();
        }

        // ================= Cinematic C2: hit-stop =================
        // A 40–70 ms freeze of the whole presentation on the
        // heaviest impacts. Implemented with Time.timeScale, but
        // the expiry is tracked in REAL time and checked at the
        // top of Update, so the freeze always lifts — no routine
        // can deadlock waiting for scaled time. FinishRoutine and
        // OnDestroy restore the scale as safety nets.
        private bool _hitStopActive;
        private float _hitStopEndRealtime;

        private void HitStop(float seconds)
        {
            _hitStopEndRealtime = Mathf.Max(_hitStopEndRealtime,
                Time.realtimeSinceStartup + seconds);
            if (!_hitStopActive)
            {
                _hitStopActive = true;
                Time.timeScale = 0f;
            }
        }

        private void EndHitStop()
        {
            if (!_hitStopActive) return;
            _hitStopActive = false;
            Time.timeScale = 1f;
        }

        private void OnDestroy()
        {
            EndHitStop();
        }

        private void AddShake(float strength)
        {
            _shake = Mathf.Max(_shake, strength);
        }

        /// <summary>Arm this fight as a replay before Begin:
        /// Begin adopts the recording's starting numbers (the
        /// live ones may have moved since — XP from the
        /// original fight can level a hero) and the heroes
        /// are driven by its recorded orders.</summary>
        public void ArmReplay(FightRecording recording)
        {
            _replaySource = recording;
        }

        public void Begin(List<TurnHeroState> heroes, int bossMaxHp, int bossAtk, int bossDef,
            int bossLevel, float enemyScale, Transform bossRoot, Transform bossVisual,
            TelegraphRing slamRing, GameObject droneTemplate)
        {
            Heroes.AddRange(heroes);
            foreach (var hero in Heroes)
            {
                hero.Home = hero.Figure.transform.position;
                hero.OrigRot = hero.Figure.transform.rotation;
                hero.Hp = hero.MaxHp;
                hero.ModelNormal = hero.Figure.transform.Find("HeroModelNormal");
                hero.ModelSelected = hero.Figure.transform.Find("HeroModelSelected");
                if (hero.ModelSelected != null)
                    hero.ModelSelected.gameObject.SetActive(false);
            }
            BossMaxHp = bossMaxHp;
            BossHp = bossMaxHp;
            TotalBossDamageDealt = 0;
            TotalDroneDamageDealt = 0;
            DronesDestroyed = 0;
            BossAtk = bossAtk;
            BossDef = bossDef;
            BossLevel = bossLevel;
            _enemyScale = enemyScale;
            _bossRoot = bossRoot;
            _bossVisual = bossVisual;
            if (bossVisual != null)
            {
                _bossVisualOrigPos = bossVisual.localPosition;
                _bossVisualOrigRot = bossVisual.localRotation;
            }
            _slamRing = slamRing;
            _droneTemplate = droneTemplate;
            _cam = Camera.main;
            if (_cam != null) _camBasePos = _cam.transform.position;
            if (Director == null) Director = gameObject.AddComponent<BossFightCamera>();
            if (_cam != null) Director.CaptureHome(_cam, bossRoot);
            // Result screen + replay (2026-12-09): snapshot
            // the starting numbers. A replay-armed fight
            // adopts the recording's stat blocks instead and
            // queues its orders.
            if (_replaySource != null)
            {
                Recording = _replaySource;
                IsReplaying = true;
                _replayQueue = new Queue<FightDecision>(_replaySource.Decisions);
                for (int i = 0; i < Heroes.Count && i < _replaySource.Heroes.Count; i++)
                {
                    var snap = _replaySource.Heroes[i];
                    var hero = Heroes[i];
                    hero.MaxHp = snap.MaxHp;
                    hero.Atk = snap.Atk;
                    hero.Def = snap.Def;
                    hero.Speed = snap.Speed;
                    hero.Accuracy = snap.Accuracy;
                    hero.Resistance = snap.Resistance;
                    hero.Hp = hero.MaxHp;
                }
            }
            else
            {
                Recording = new FightRecording
                {
                    BossLevel = bossLevel,
                    BossMaxHp = bossMaxHp,
                    BossAtk = bossAtk,
                    BossDef = bossDef,
                    EnemyScale = enemyScale,
                };
                foreach (var hero in Heroes)
                {
                    Recording.Heroes.Add(new RecordedHeroStats
                    {
                        MaxHp = hero.MaxHp,
                        Atk = hero.Atk,
                        Def = hero.Def,
                        Speed = hero.Speed,
                        Accuracy = hero.Accuracy,
                        Resistance = hero.Resistance,
                    });
                }
            }
            SetupRig();
            AddLog($"{EncounterCatalog.BossName} awakens. Choose each hero's action.");
            StartRound();
        }

        // ================= Boss rig posing (Phase 3) =================

        private static Transform DeepFind(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private void SetupRig()
        {
            _rigOk = false;
            if (_bossVisual == null) return;
            _rigHips = DeepFind(_bossVisual, "Hips");
            _rigTorso = DeepFind(_bossVisual, "Torso");
            _rigHead = DeepFind(_bossVisual, "Head");
            _rigShoulderL = DeepFind(_bossVisual, "ShoulderL");
            _rigShoulderR = DeepFind(_bossVisual, "ShoulderR");
            _rigKneeL = DeepFind(_bossVisual, "LegL_Knee");
            _rigKneeR = DeepFind(_bossVisual, "LegR_Knee");
            if (_rigHips == null || _rigTorso == null || _rigHead == null) return;
            if (_rigCaptured)
            {
                // A previous fight may have left the rig posed
                // (the victory collapse): restore the authored
                // pose before treating anything as initial.
                RestoreRig();
            }
            else
            {
                _sHipsRot = _rigHips.localRotation;
                _sTorsoRot = _rigTorso.localRotation;
                _sHeadRot = _rigHead.localRotation;
                _sHipsPos = _rigHips.localPosition;
                _sHasShoulders = _rigShoulderL != null && _rigShoulderR != null;
                if (_sHasShoulders)
                {
                    _sShLRot = _rigShoulderL.localRotation;
                    _sShRRot = _rigShoulderR.localRotation;
                }
                _sHasKnees = _rigKneeL != null && _rigKneeR != null;
                if (_sHasKnees)
                {
                    _sKneeLRot = _rigKneeL.localRotation;
                    _sKneeRRot = _rigKneeR.localRotation;
                }
                _rigCaptured = true;
            }
            // The hips dip is applied in the hips' parent space:
            // precompute which local direction is world-up there
            // (the FBX frame may not match Unity's) and the
            // parent scale, so dips can be specified in world
            // units. Ancestors only translate during a fight, so
            // this stays valid.
            if (_rigHips.parent != null)
            {
                _hipsUpInParent = _rigHips.parent.InverseTransformDirection(Vector3.up).normalized;
                float s = _rigHips.parent.lossyScale.y;
                if (s > 0.01f) _hipsParentScale = s;
            }
            _rigOk = true;
        }

        private void RestoreRig()
        {
            if (_rigHips != null) { _rigHips.localRotation = _sHipsRot; _rigHips.localPosition = _sHipsPos; }
            if (_rigTorso != null) _rigTorso.localRotation = _sTorsoRot;
            if (_rigHead != null) _rigHead.localRotation = _sHeadRot;
            if (_sHasShoulders)
            {
                if (_rigShoulderL != null) _rigShoulderL.localRotation = _sShLRot;
                if (_rigShoulderR != null) _rigShoulderR.localRotation = _sShRRot;
            }
            if (_sHasKnees)
            {
                if (_rigKneeL != null) _rigKneeL.localRotation = _sKneeLRot;
                if (_rigKneeR != null) _rigKneeR.localRotation = _sKneeRRot;
            }
            _poseTorsoPitch = _poseTorsoPitchT = 0f;
            _poseTorsoYaw = _poseTorsoYawT = 0f;
            _poseShoulder = _poseShoulderT = 0f;
            _poseHipsDip = _poseHipsDipT = 0f;
            _recoil = 0f;
            _defeatP = 0f;
        }

        private void SetPose(float torsoPitch, float torsoYaw, float shoulder)
        {
            _poseTorsoPitchT = torsoPitch;
            _poseTorsoYawT = torsoYaw;
            _poseShoulderT = shoulder;
        }

        private void SetHipsDip(float worldDip)
        {
            _poseHipsDipT = worldDip;
        }

        private void ApplyRigPose()
        {
            if (!_rigOk) return;
            float t = Time.time;
            float idle = 1f - _defeatP;
            float sway = Mathf.Sin(t * 0.9f) * 3.0f * idle;
            float scan = Mathf.Sin(t * 0.7f) * 26f * idle;
            _rigTorso.localRotation = _sTorsoRot * Quaternion.Euler(
                _poseTorsoPitch + sway - _recoil * 10f + _defeatP * 26f,
                _poseTorsoYaw, 0f);
            _rigHead.localRotation = _sHeadRot * Quaternion.Euler(
                _defeatP * 30f - _recoil * 13f,
                scan - _poseTorsoYaw * 0.5f, 0f);
            if (_sHasShoulders)
            {
                var sh = Quaternion.Euler(_poseShoulder + _defeatP * 16f, 0f, 0f);
                _rigShoulderL.localRotation = _sShLRot * sh;
                _rigShoulderR.localRotation = _sShRRot * sh;
            }
            float dipWorld = -_poseHipsDip - _defeatP * 2.6f;
            _rigHips.localPosition = _sHipsPos
                + _hipsUpInParent * (dipWorld / _hipsParentScale);
            if (_sHasKnees)
            {
                _rigKneeL.localRotation = _sKneeLRot * Quaternion.Euler(_defeatP * 16f, 0f, 0f);
                _rigKneeR.localRotation = _sKneeRRot * Quaternion.Euler(_defeatP * 10f, 0f, 0f);
            }
        }

        // ================= Round flow =================

        private void StartRound()
        {
            if (Finished) return;
            Round++;
            if (Round > MaxRounds)
            {
                Round = MaxRounds;
                StartCoroutine(FinishRoutine(false, true));
                return;
            }
            foreach (var hero in Heroes)
            {
                hero.Acted = false;
                // Defending is NOT cleared here: it lasts until
                // the hero's own next turn (AdvanceToNextActor
                // clears it when their slot comes up).
                for (int i = 0; i < hero.Cooldowns.Length; i++)
                {
                    if (hero.Cooldowns[i] > 0) hero.Cooldowns[i]--;
                }
            }
            BuildOrder();
            _orderStep = 0;
            AddLog($"— Round {Round} —");
            OnChanged?.Invoke();
            AdvanceToNextActor();
        }

        // The round's turn order: everyone who will act, fastest
        // first. Ties go heroes, then the boss, then drones;
        // squad order breaks the rest.
        private void BuildOrder()
        {
            _order.Clear();
            for (int i = 0; i < Heroes.Count; i++)
            {
                if (Heroes[i].Alive)
                    _order.Add(new TurnActor { Kind = ActorKind.Hero, Index = i, Speed = Heroes[i].EffSpeed });
            }
            _order.Add(new TurnActor { Kind = ActorKind.Boss, Index = -1, Speed = BossSpeed });
            for (int i = 0; i < Drones.Count; i++)
            {
                if (Drones[i].Alive)
                    _order.Add(new TurnActor { Kind = ActorKind.Drone, Index = i, Speed = Drones[i].Speed });
            }
            _order.Sort((a, b) =>
            {
                int bySpeed = b.Speed.CompareTo(a.Speed);
                if (bySpeed != 0) return bySpeed;
                int byKind = a.Kind.CompareTo(b.Kind);
                if (byKind != 0) return byKind;
                return a.Index.CompareTo(b.Index);
            });
        }

        /// <summary>The current turn order for the lair's order
        /// strip (labels are full names; the view shortens
        /// them).</summary>
        public List<TurnOrderEntry> GetTurnOrder()
        {
            var list = new List<TurnOrderEntry>();
            for (int i = 0; i < _order.Count; i++)
            {
                var actor = _order[i];
                string label = actor.Kind == ActorKind.Hero ? Heroes[actor.Index].Name
                    : actor.Kind == ActorKind.Boss ? EncounterCatalog.BossShortName
                    : Drones[actor.Index].Name;
                list.Add(new TurnOrderEntry
                {
                    Label = label,
                    Speed = actor.Speed,
                    Current = i == _orderStep && !Finished,
                    Done = i < _orderStep,
                });
            }
            return list;
        }

        // Step the queue: hero slots wait for the player's order;
        // boss and drone slots run their actions and step on.
        // Dead heroes are skipped (they may have fallen earlier
        // in the round, before their slot came up).
        private void AdvanceToNextActor()
        {
            if (Finished) return;
            while (_orderStep < _order.Count)
            {
                var actor = _order[_orderStep];
                if (actor.Kind == ActorKind.Hero)
                {
                    var hero = Heroes[actor.Index];
                    if (!hero.Alive)
                    {
                        _orderStep++;
                        continue;
                    }
                    SelectedHero = actor.Index;
                    // A fresh turn ends this hero's Defend.
                    hero.Defending = false;
                    Busy = false;
                    // The player always gives orders from the
                    // home framing (Patrick 2026-12-09, phone
                    // and PC: a boss-side shot — the drone
                    // launch's BossCharge at the Phase-2 cross
                    // is the repeat offender — could still be
                    // holding when the order phase opened,
                    // parking the camera on the boss with the
                    // heroes behind it). Snap home on every
                    // input opening; a return already in flight
                    // makes this a no-op.
                    if (Director != null) Director.SnapHome();
                    OnChanged?.Invoke();
                    if (IsReplaying) DriveReplay();
                    return;
                }
                if (actor.Kind == ActorKind.Boss)
                {
                    SelectedHero = -1;
                    Busy = true;
                    OnChanged?.Invoke();
                    StartCoroutine(BossActionRoutine());
                    return;
                }
                var drone = Drones[actor.Index];
                if (!drone.Alive)
                {
                    _orderStep++;
                    continue;
                }
                SelectedHero = -1;
                Busy = true;
                OnChanged?.Invoke();
                StartCoroutine(DroneTurnRoutine(drone));
                return;
            }
            StartCoroutine(RoundEndRoutine());
        }

        private void CompleteHeroAction()
        {
            _orderStep++;
            AdvanceToNextActor();
        }

        private void RecordDecision(int kind, int slot = 0, int target = 0)
        {
            if (IsReplaying || Recording == null) return;
            Recording.Decisions.Add(new FightDecision { Kind = kind, Slot = slot, TargetIndex = target });
        }

        // Replay driver: while the fight waits on a hero's
        // order, feed it the next recorded decision. A decision
        // that starts an action sets Busy synchronously (the
        // routines set it on their first line), which ends
        // the loop; the next input opening re-enters from
        // AdvanceToNextActor. Running out of decisions hands
        // control back to the player rather than soft-locking.
        private void DriveReplay()
        {
            int guard = 0;
            while (IsReplaying && !Finished && !Busy && guard++ < 64)
            {
                if (_replayQueue == null || _replayQueue.Count == 0)
                {
                    IsReplaying = false;
                    OnChanged?.Invoke();
                    return;
                }
                var d = _replayQueue.Dequeue();
                _drivingReplay = true;
                switch (d.Kind)
                {
                    case FightDecision.Attack: ChooseAttack(); break;
                    case FightDecision.Skill: ChooseSkill(d.Slot); break;
                    case FightDecision.Defend: ChooseDefend(); break;
                    case FightDecision.Target: ChooseTarget(d.TargetIndex); break;
                    case FightDecision.Cancel: CancelTarget(); break;
                    case FightDecision.Surrender: Surrender(); break;
                }
                _drivingReplay = false;
            }
        }

        private bool AllHeroesDown()
        {
            foreach (var hero in Heroes)
            {
                if (hero.Alive) return false;
            }
            return true;
        }

        private bool DronesAlive()
        {
            foreach (var drone in Drones)
            {
                if (drone.Alive) return true;
            }
            return false;
        }

        // ================= Player input (from the view) =================

        public void SelectHero(int index)
        {
            // Turn order is set by Speed now: the acting hero is
            // whoever's slot it is. Chip taps no longer reorder —
            // this stays only so the view's wiring is harmless.
            if (Finished || Busy || AwaitingTarget) return;
            if (index != SelectedHero) return;
            OnChanged?.Invoke();
        }

        public void ChooseAttack()
        {
            if (IsReplaying && !_drivingReplay) return;
            var hero = CurrentHero();
            if (hero == null) return;
            RecordDecision(FightDecision.Attack);
            if (DronesAlive())
            {
                _pendingAttack = true;
                _pendingSkillSlot = -1;
                AwaitingTarget = true;
                if (Director != null) Director.SnapHome();
                OnChanged?.Invoke();
            }
            else
            {
                StartCoroutine(AttackRoutine(hero, null));
            }
        }

        public void ChooseDefend()
        {
            if (IsReplaying && !_drivingReplay) return;
            var hero = CurrentHero();
            if (hero == null) return;
            RecordDecision(FightDecision.Defend);
            hero.Defending = true;
            hero.Acted = true;
            AddLog($"{hero.Name} defends (half damage until their next turn).");
            StartCoroutine(FlashRoutine(hero.Figure.transform, 1.06f));
            OnChanged?.Invoke();
            CompleteHeroAction();
        }

        public void ChooseSkill(int slot)
        {
            if (IsReplaying && !_drivingReplay) return;
            var hero = CurrentHero();
            if (hero == null) return;
            if (slot < 0 || slot > 2) return;
            var skills = SkillCatalog.ForHero(hero.Member.Definition.Id);
            var skill = skills[slot];
            if (skill == null || hero.Cooldowns[slot] > 0) return;
            if (skill.Id == HeroSkillId.VitalitySerum && !HasSerumTarget()) return;
            RecordDecision(FightDecision.Skill, slot);
            if (skill.IsAttack && DronesAlive())
            {
                _pendingAttack = false;
                _pendingSkillSlot = slot;
                AwaitingTarget = true;
                if (Director != null) Director.SnapHome();
                OnChanged?.Invoke();
            }
            else
            {
                StartCoroutine(SkillRoutine(hero, slot, null));
            }
        }

        /// <summary>target: 0 = the boss, 1.. = Drones[target-1].</summary>
        public void ChooseTarget(int target)
        {
            if (IsReplaying && !_drivingReplay) return;
            if (!AwaitingTarget) return;
            // Not CurrentHero(): that guard returns null while
            // AwaitingTarget is set, which deadlocked this
            // method — target clicks silently did nothing and
            // the target row never closed (Patrick, 2026-11-10).
            // Resolve the acting hero directly.
            if (SelectedHero < 0 || SelectedHero >= Heroes.Count) return;
            var hero = Heroes[SelectedHero];
            if (!hero.Alive) return;
            TurnDroneState drone = null;
            if (target > 0)
            {
                if (target - 1 >= Drones.Count) return;
                drone = Drones[target - 1];
                if (!drone.Alive) return;
            }
            RecordDecision(FightDecision.Target, 0, target);
            AwaitingTarget = false;
            if (_pendingAttack) StartCoroutine(AttackRoutine(hero, drone));
            else if (_pendingSkillSlot >= 0) StartCoroutine(SkillRoutine(hero, _pendingSkillSlot, drone));
            _pendingAttack = false;
            _pendingSkillSlot = -1;
        }

        public void CancelTarget()
        {
            if (IsReplaying && !_drivingReplay) return;
            if (!AwaitingTarget) return;
            RecordDecision(FightDecision.Cancel);
            AwaitingTarget = false;
            _pendingAttack = false;
            _pendingSkillSlot = -1;
            OnChanged?.Invoke();
        }

        private TurnHeroState CurrentHero()
        {
            if (Finished || Busy || AwaitingTarget) return null;
            if (SelectedHero < 0 || SelectedHero >= Heroes.Count) return null;
            var hero = Heroes[SelectedHero];
            return hero.Alive && !hero.Acted ? hero : null;
        }

        /// <summary>What the boss will do on its next turn — the
        /// intent line that makes the fight readable.</summary>
        public string IntentText()
        {
            if (Finished) return "—";
            if (_barrageCharged && _barrageTarget != null)
                return $"ROCKET BARRAGE locked on {_barrageTarget.Name} — lands this turn!";
            if (_slamCharged) return "SEISMIC SLAM lands this turn!";
            int next = _bossTurn + 1;
            if (next % 5 == 4) return "strikes, then starts charging SEISMIC SLAM";
            if (next % 3 == 0) return "THERMAL SWEEP (hits all heroes)";
            if (_tauntRounds > 0 && _tauntHero != null && _tauntHero.Alive)
                return $"strikes {_tauntHero.Name} (taunted)";
            return "strikes the weakest hero";
        }

        /// <summary>Structured boss intent for the lair's icon
        /// row (Patrick 2026-12-01): per ability, whether it is
        /// the boss's next action and how many boss turns until
        /// it fires (0 = the next boss action). The countdowns
        /// come from a forward simulation of BossActionRoutine's
        /// exact priority (barrage, then slam, then the %3
        /// sweep, then a basic strike) including the telegraphs
        /// each action sets, so a charged barrage delaying a
        /// slam reads correctly.</summary>
        public sealed class BossIntent
        {
            public bool StrikeNext;
            public int SweepIn = -1;
            public int SlamIn = -1;
            public bool BarragePresent;
            public int BarrageIn = -1;
            public string BarrageTarget;
            public bool DronesImminent;
            public bool DronesSpent;
        }

        public BossIntent GetIntent()
        {
            var r = new BossIntent();
            bool barrage = _barrageCharged, slam = _slamCharged;
            r.BarragePresent = BossLevel >= 13;
            r.BarrageTarget = barrage && _barrageTarget != null ? _barrageTarget.Name : null;
            for (int k = 0; k <= 10; k++)
            {
                int t = _bossTurn + 1 + k;
                int action; // 0 basic, 1 sweep, 2 slam, 3 barrage
                if (barrage) { action = 3; barrage = false; }
                else if (slam) { action = 2; slam = false; }
                else if (t % 3 == 0) action = 1;
                else action = 0;
                if (k == 0) r.StrikeNext = action == 0;
                if (action == 1 && r.SweepIn < 0) r.SweepIn = k;
                if (action == 2 && r.SlamIn < 0) r.SlamIn = k;
                if (action == 3 && r.BarrageIn < 0) r.BarrageIn = k;
                if (t % 5 == 4) slam = true;
                if (BossLevel >= 13 && t % 4 == 3) barrage = true;
            }
            if (!r.BarragePresent) r.BarrageIn = -1;
            r.DronesImminent = _pendingSummon || _pendingSummon2;
            r.DronesSpent = _dronesSummoned && (BossLevel < 10 || _wave2Summoned);
            return r;
        }

        // ================= Hero actions =================

        private int HeroAtk(TurnHeroState hero)
        {
            float mult = hero.AtkBuffRounds > 0 ? hero.AtkBuffMult : 1f;
            if (hero.AtkDownRounds > 0) mult *= 1f - hero.AtkDownMag;
            return Mathf.RoundToInt(hero.Atk * mult);
        }

        /// <summary>Ranged heroes — and Ward (Support) — fight
        /// standing back: bolt presentation instead of a lunge,
        /// and no core-vent burn (the vent checks this too).</summary>
        private static bool FightsAtRange(TurnHeroState hero)
        {
            return hero.Class == UnitClass.Ranged || hero.Class == UnitClass.Support;
        }

        /// <summary>The living hero with the lowest HP fraction
        /// (Ward's heal and serum target; ties go to the earliest
        /// in team order). Includes Ward himself.</summary>
        private TurnHeroState MostWoundedAlly()
        {
            TurnHeroState best = null;
            float bestFrac = float.MaxValue;
            foreach (var ally in Heroes)
            {
                if (!ally.Alive || ally.MaxHp <= 0) continue;
                float frac = ally.Hp / (float)ally.MaxHp;
                if (frac < bestFrac)
                {
                    bestFrac = frac;
                    best = ally;
                }
            }
            return best;
        }

        /// <summary>Most-wounded living ally who has not yet
        /// received Vitality Serum this fight: the serum is
        /// capped at one dose per hero (Ward recalibration,
        /// Patrick 2026-12-04 — the uncapped version compounded
        /// and let his sustain outgrow the boss's damage).
        /// Null when every living hero has had theirs.</summary>
        private TurnHeroState MostWoundedAllyWithoutSerum()
        {
            TurnHeroState best = null;
            float bestFrac = float.MaxValue;
            foreach (var ally in Heroes)
            {
                if (!ally.Alive || ally.MaxHp <= 0) continue;
                if (ally.SerumStacks > 0) continue;
                float frac = ally.Hp / (float)ally.MaxHp;
                if (frac < bestFrac)
                {
                    bestFrac = frac;
                    best = ally;
                }
            }
            return best;
        }

        /// <summary>True while any living hero can still
        /// receive Vitality Serum; drives the skill's
        /// availability in the action fan.</summary>
        public bool HasSerumTarget() => MostWoundedAllyWithoutSerum() != null;

        private IEnumerator AttackRoutine(TurnHeroState hero, TurnDroneState drone)
        {
            Busy = true;
            OnChanged?.Invoke();
            if (Director != null) Director.PlayShot(BossShot.HeroStrike, hero.Figure.transform);
            Vector3 targetPos = drone != null ? drone.Figure.transform.position : _bossRoot.position;
            Vector3 impact = targetPos + Vector3.up * (drone != null ? DroneBodyHeight : 8.5f);
            if (FightsAtRange(hero)) SfxDirector.Play(SfxClip.HeroShoot);
            if (FightsAtRange(hero))
            {
                yield return BoltRoutine(FigureChest(hero.Figure.transform), impact,
                    new Color(0.6f, 0.9f, 1f));
            }
            else
            {
                yield return LungeRoutine(hero.Figure.transform, hero.Home, targetPos,
                    drone != null ? 2.6f : 5.2f);
            }
            if (!FightsAtRange(hero)) SfxDirector.Play(SfxClip.HeroHit);
            StartCoroutine(ContactFlashRoutine(impact, ImpactTint()));
            // Amped impacts (2026-11-14): spark bursts on hero
            // hits. Melee on the boss is the big one (the
            // HeroStrike close-up is playing), ranged and drone
            // hits get smaller sprays.
            if (drone != null)
                SpawnSparks(impact, new Color(1f, 0.85f, 0.55f), 12, 3.5f);
            else if (FightsAtRange(hero))
                SpawnSparks(impact, new Color(0.65f, 0.9f, 1f), 14, 4.5f);
            else
            {
                SpawnSparks(SurfacePoint(hero, impact), SparkTint(), 34, 7f);
                AddShake(0.08f);
            }
            int dmg = CombatService.Damage(HeroAtk(hero), drone != null ? 0 : BossEffDef,
                hero.Class, UnitClass.Mechanized, hero.Level, BossLevel);
            if (hero.DeadeyeCharges > 0)
            {
                dmg = Mathf.RoundToInt(dmg * hero.DeadeyeMultActive);
                hero.DeadeyeCharges--;
            }
            if (drone != null)
            {
                ApplyDroneDamage(hero, drone, dmg, "attacks");
                StartCoroutine(FlashRoutine(drone.Figure.transform, 1.15f));
            }
            else
            {
                ApplyBossDamage(hero, dmg, $"attacks {EncounterCatalog.BossShortName}.");
                StartCoroutine(FlashRoutine(_bossVisual, 1.04f));
            }
            hero.Acted = true;
            OnChanged?.Invoke();
            CompleteHeroAction();
        }

        private IEnumerator SkillRoutine(TurnHeroState hero, int slot, TurnDroneState drone)
        {
            Busy = true;
            OnChanged?.Invoke();
            var skill = SkillCatalog.ForHero(hero.Member.Definition.Id)[slot];
            int rankIdx = Mathf.Clamp(hero.SkillRanks != null && slot >= 0 && slot < hero.SkillRanks.Length
                ? hero.SkillRanks[slot] : 1, 1, 3) - 1;
            hero.Cooldowns[slot] = skill.Cooldown;
            if (Director != null)
                Director.PlayShot(skill.IsAttack ? BossShot.HeroStrike : BossShot.SkillWide, hero.Figure.transform);
            Vector3 bossPos = _bossRoot.position;
            switch (skill.Id)
            {
                case HeroSkillId.Rally:
                    foreach (var ally in Heroes)
                    {
                        if (!ally.Alive) continue;
                        ally.AtkBuffRounds = RallyRounds;
                        ally.AtkBuffMult = SkillCatalog.RallyAtkMultByRank[rankIdx];
                    }
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses RALLY — team ATK up for {RallyRounds} rounds!");
                    yield return PulseAllHeroes();
                    break;

                case HeroSkillId.Bulwark:
                {
                    int bulwarkRounds = SkillCatalog.BulwarkRoundsByRank[rankIdx];
                    foreach (var ally in Heroes)
                    {
                        if (!ally.Alive) continue;
                        ally.DefBuffRounds = bulwarkRounds;
                        ally.DefBuffMult = SkillCatalog.BulwarkDefMultByRank[rankIdx];
                    }
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses BULWARK — team DEF up for {bulwarkRounds} rounds!");
                    yield return PulseAllHeroes();
                    break;
                }

                case HeroSkillId.Deadeye:
                    hero.DeadeyeCharges = SkillCatalog.DeadeyeChargesByRank[rankIdx];
                    hero.DeadeyeMultActive = SkillCatalog.DeadeyeMultByRank[rankIdx];
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses DEADEYE — next {hero.DeadeyeCharges} attacks at x{hero.DeadeyeMultActive} damage.");
                    yield return FlashRoutine(hero.Figure.transform, 1.10f);
                    break;

                case HeroSkillId.PrecisionStrike:
                {
                    yield return LungeRoutine(hero.Figure.transform, hero.Home,
                        drone != null ? drone.Figure.transform.position : bossPos,
                        drone != null ? 2.6f : 5.2f);
                    HitStop(0.06f);
                    SfxDirector.Play(drone != null ? SfxClip.SkillHit : SfxClip.Crit);
                    StartCoroutine(ContactFlashRoutine(
                        (drone != null ? drone.Figure.transform.position : bossPos) + Vector3.up * (drone != null ? DroneBodyHeight : 8.5f),
                        ImpactTint()));
                    if (drone != null)
                        SpawnSparks(drone.Figure.transform.position + Vector3.up * DroneBodyHeight,
                            new Color(1f, 0.85f, 0.55f), 16, 4f);
                    else
                        SpawnSparks(SurfacePoint(hero, bossPos + Vector3.up * 8.5f),
                            new Color(1f, 0.72f, 0.2f), 50, 9f);
                    int dmg = CombatService.Damage(
                        Mathf.RoundToInt(HeroAtk(hero) * SkillCatalog.PrecisionMultByRank[rankIdx]),
                        drone != null ? 0 : BossEffDef / 2,
                        hero.Class, UnitClass.Mechanized, hero.Level, BossLevel);
                    dmg = ConsumeDeadeye(hero, dmg);
                    if (drone != null) ApplyDroneDamage(hero, drone, dmg, "PRECISION STRIKE");
                    else ApplyBossDamage(hero, dmg, "PRECISION STRIKE", true);
                    break;
                }

                case HeroSkillId.PiercingShot:
                {
                    yield return BoltRoutine(FigureChest(hero.Figure.transform),
                        (drone != null ? drone.Figure.transform.position : bossPos) + Vector3.up * (drone != null ? DroneBodyHeight : 8.5f),
                        new Color(1f, 0.75f, 0.35f));
                    HitStop(0.05f);
                    SfxDirector.Play(drone != null ? SfxClip.SkillHit : SfxClip.Crit);
                    StartCoroutine(ContactFlashRoutine(
                        (drone != null ? drone.Figure.transform.position : bossPos) + Vector3.up * (drone != null ? DroneBodyHeight : 8.5f),
                        new Color(0.45f, 0.9f, 1f)));
                    if (drone != null)
                        SpawnSparks(drone.Figure.transform.position + Vector3.up * DroneBodyHeight,
                            new Color(0.65f, 0.9f, 1f), 16, 4f);
                    else
                        SpawnSparks(SurfacePoint(hero, bossPos + Vector3.up * 8.5f),
                            new Color(0.65f, 0.9f, 1f), 30, 8f);
                    int dmg = CombatService.Damage(
                        Mathf.RoundToInt(HeroAtk(hero) * SkillCatalog.PiercingMultByRank[rankIdx]), 0,
                        hero.Class, UnitClass.Mechanized, hero.Level, BossLevel);
                    dmg = ConsumeDeadeye(hero, dmg);
                    if (drone != null) ApplyDroneDamage(hero, drone, dmg, "PIERCING SHOT");
                    else ApplyBossDamage(hero, dmg, "PIERCING SHOT", true);
                    break;
                }

                case HeroSkillId.SuppressingFire:
                    SfxDirector.Play(SfxClip.HeroShoot);
                    yield return BoltRoutine(FigureChest(hero.Figure.transform), bossPos + Vector3.up * 8.5f,
                        new Color(1f, 0.55f, 0.2f));
                    _bossAtkDebuffRounds = SuppressRounds;
                    _bossAtkDebuffMag = (1f - SkillCatalog.SuppressAtkMultByRank[rankIdx]) * DebuffScale(BossRes, hero.Accuracy);
                    AddLog($"{hero.Name} uses SUPPRESSING FIRE — boss ATK -{Mathf.RoundToInt(_bossAtkDebuffMag * 100f)}% for {SuppressRounds} rounds.");
                    StartCoroutine(FlashRoutine(_bossVisual, 1.04f));
                    break;

                case HeroSkillId.AegisProtocol:
                {
                    int shield = Mathf.RoundToInt(hero.MaxHp * SkillCatalog.AegisShieldFracByRank[rankIdx]);
                    foreach (var ally in Heroes)
                    {
                        if (!ally.Alive) continue;
                        ally.Shield = shield;
                        ally.ShieldRounds = AegisRounds;
                    }
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses AEGIS PROTOCOL — team shielded for {shield} HP!");
                    yield return PulseAllHeroes();
                    break;
                }

                case HeroSkillId.GuardianTaunt:
                    _tauntRounds = SkillCatalog.TauntRoundsByRank[rankIdx];
                    _tauntHero = hero;
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses GUARDIAN TAUNT — the boss must attack her for {_tauntRounds} rounds.");
                    yield return FlashRoutine(hero.Figure.transform, 1.12f);
                    break;

                case HeroSkillId.ArmorBreak:
                {
                    yield return LungeRoutine(hero.Figure.transform, hero.Home,
                        drone != null ? drone.Figure.transform.position : bossPos,
                        drone != null ? 2.6f : 5.2f);
                    SfxDirector.Play(SfxClip.SkillHit);
                    StartCoroutine(ContactFlashRoutine(
                        (drone != null ? drone.Figure.transform.position : bossPos) + Vector3.up * (drone != null ? DroneBodyHeight : 8.5f),
                        ImpactTint()));
                    if (drone != null)
                        SpawnSparks(drone.Figure.transform.position + Vector3.up * DroneBodyHeight,
                            new Color(1f, 0.85f, 0.55f), 16, 4f);
                    else
                    {
                        SpawnSparks(SurfacePoint(hero, bossPos + Vector3.up * 8.5f),
                            new Color(1f, 0.72f, 0.2f), 50, 9f);
                        AddShake(0.08f);
                    }
                    int dmg = CombatService.Damage(
                        Mathf.RoundToInt(HeroAtk(hero) * SkillCatalog.ArmorBreakMultByRank[rankIdx]),
                        drone != null ? 0 : BossEffDef,
                        hero.Class, UnitClass.Mechanized, hero.Level, BossLevel);
                    dmg = ConsumeDeadeye(hero, dmg);
                    if (drone != null)
                    {
                        ApplyDroneDamage(hero, drone, dmg, "ARMOR BREAK");
                    }
                    else
                    {
                        ApplyBossDamage(hero, dmg, "ARMOR BREAK");
                        _bossDefDebuffRounds = ArmorBreakRounds;
                        _bossDefDebuffMag = (1f - SkillCatalog.ArmorBreakDefMultByRank[rankIdx]) * DebuffScale(BossRes, hero.Accuracy);
                        AddLog($"{EncounterCatalog.BossShortName}'s armor is cracked — DEF -{Mathf.RoundToInt(_bossDefDebuffMag * 100f)}% for {ArmorBreakRounds} rounds.");
                    }
                    break;
                }

                case HeroSkillId.FieldTreatment:
                {
                    var target = MostWoundedAlly();
                    int before = target.Hp;
                    target.Hp = Mathf.Min(target.MaxHp,
                        target.Hp + Mathf.RoundToInt(target.MaxHp * SkillCatalog.HealFracByRank[rankIdx]));
                    hero.HealingDone += target.Hp - before;
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses FIELD TREATMENT — {target.Name} recovers {target.Hp - before} HP.");
                    StartCoroutine(ContactFlashRoutine(FigureChest(target.Figure.transform),
                        new Color(0.45f, 1f, 0.6f)));
                    yield return FlashRoutine(target.Figure.transform, 1.08f);
                    break;
                }

                case HeroSkillId.NanoWeave:
                    foreach (var ally in Heroes)
                    {
                        if (!ally.Alive) continue;
                        ally.WardDefBuffRounds = NanoWeaveRounds;
                        ally.WardDefBuffMult = SkillCatalog.NanoWeaveDefMultByRank[rankIdx];
                    }
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses NANO-WEAVE — team DEF +{Mathf.RoundToInt((SkillCatalog.NanoWeaveDefMultByRank[rankIdx] - 1f) * 100f)}% for {NanoWeaveRounds} rounds!");
                    yield return PulseAllHeroes();
                    break;

                case HeroSkillId.VitalitySerum:
                {
                    var target = MostWoundedAllyWithoutSerum();
                    if (target == null) break;
                    int boost = Mathf.RoundToInt(target.MaxHp * SkillCatalog.VitalityFracByRank[rankIdx]);
                    target.MaxHp += boost;
                    target.Hp += boost;
                    hero.HealingDone += boost;
                    target.SerumStacks++;
                    SfxDirector.Play(SfxClip.Buff);
                    AddLog($"{hero.Name} uses VITALITY SERUM — {target.Name}'s max HP rises by {boost}!");
                    StartCoroutine(ContactFlashRoutine(FigureChest(target.Figure.transform),
                        new Color(0.45f, 1f, 0.6f)));
                    yield return FlashRoutine(target.Figure.transform, 1.10f);
                    break;
                }
            }
            hero.Acted = true;
            OnChanged?.Invoke();
            CompleteHeroAction();
        }

        private int ConsumeDeadeye(TurnHeroState hero, int dmg)
        {
            if (hero.DeadeyeCharges <= 0) return dmg;
            hero.DeadeyeCharges--;
            return Mathf.RoundToInt(dmg * hero.DeadeyeMultActive);
        }

        // ================= Damage =================

        private void ApplyBossDamage(TurnHeroState hero, int dmg, string label, bool crit = false)
        {
            if (_ventActive) dmg = Mathf.RoundToInt(dmg * VentVulnMult);
            int dealt = Mathf.Min(dmg, BossHp);
            TotalBossDamageDealt += dealt;
            hero.BossDamage += dealt;
            BossHp = Mathf.Max(0, BossHp - dmg);
            _recoil = Mathf.Min(1f, _recoil + 0.55f);
            bool isCrit = crit || _ventActive;
            if (dmg > 0 && _bossRoot != null)
                SpawnDamageNumber(_bossRoot.position + Vector3.up * 12.2f, dmg,
                    isCrit ? new Color(1f, 0.78f, 0.15f) : new Color(1f, 0.95f, 0.6f),
                    isCrit ? 0.95f : 0.7f);
            AddLog($"{hero.Name} — {label}: {dmg} dmg" + (_ventActive ? " (core exposed!)" : "") + ".");
            if (!_phase2 && BossHp > 0 && BossHp <= BossMaxHp / 2)
            {
                _phase2 = true;
                AddShake(0.2f);
                if (!_dronesSummoned) _pendingSummon = true;
                AddLog($"{EncounterCatalog.BossShortName} core exposed — PHASE 2. Drones incoming!");
                OnPhase2?.Invoke();
                SfxDirector.Play(SfxClip.Phase2);
                if (Director != null) Director.PlayShot(BossShot.Phase2Push);
                HitStop(0.06f);
            }
            // Escalation (2026-11-28): the stage-10 second
            // drone wave, triggered at 25% HP like Phase 2 is
            // at 50%.
            if (BossLevel >= 10 && !_phase25 && BossHp > 0 && BossHp <= BossMaxHp / 4)
            {
                _phase25 = true;
                if (!_wave2Summoned) _pendingSummon2 = true;
                AddLog($"{EncounterCatalog.BossShortName} is breaking apart — a second drone wave launches!");
            }
            if (BossHp <= 0 && !Finished)
            {
                StartCoroutine(FinishRoutine(true, false));
            }
            OnChanged?.Invoke();
        }

        private void ApplyDroneDamage(TurnHeroState hero, TurnDroneState drone, int dmg, string label)
        {
            int dealt = Mathf.Min(dmg, drone.Hp);
            TotalDroneDamageDealt += dealt;
            hero.DroneDamage += dealt;
            drone.Hp = Mathf.Max(0, drone.Hp - dmg);
            RefreshDroneBar(drone);
            if (dmg > 0 && drone.Figure != null)
                SpawnDamageNumber(drone.Figure.transform.position + Vector3.up * DroneBodyHeight, dmg,
                    new Color(1f, 0.8f, 0.4f), 0.28f);
            AddLog($"{hero.Name} — {label} {drone.Name}: {dmg} dmg.");
            if (drone.Hp <= 0 && drone.Alive)
            {
                drone.Alive = false;
                DronesDestroyed++;
                SfxDirector.Play(SfxClip.DroneDown);
                if (drone.BarRoot != null) drone.BarRoot.SetActive(false);
                AddLog($"{drone.Name} destroyed!");
                StartCoroutine(DroneFallRoutine(drone));
            }
            OnChanged?.Invoke();
        }

        // ================= Drone health bars =================

        // A small bar riding above each drone (Patrick,
        // 2026-11-10): dark backing + a red fill that shrinks
        // from the right as the drone takes damage. Built here
        // in the controller because drones spawn mid-fight;
        // the heroes' bars live in the view. The bar is a
        // child of the drone figure, so it follows the hover
        // and the flight in; it hides when the drone falls.
        private void BuildDroneBar(TurnDroneState drone)
        {
            var root = new GameObject("DroneBar");
            root.transform.SetParent(drone.Figure.transform, false);
            // 0.85 local rides 1.7 world over the hover drone;
            // the walker stands 4.8 world tall, so its bar rides
            // at 2.65 local (5.3 world) to clear the cockpit.
            root.transform.localPosition = new Vector3(0f,
                DroneVisualIsWalker ? 3.95f : 0.85f, 0f);
            // The figure is scaled (DroneFigureScale); counter-
            // scale the bar so it keeps its original world size
            // instead of doubling with the drone. Its height
            // still benefits: local y 0.85 rides at 1.7 world
            // units over the doubled body.
            root.transform.localScale = Vector3.one * (1f / DroneFigureScale);
            BarBox(root, "DroneBarBg", new Vector3(1.6f, 0.22f, 0.06f), Vector3.zero,
                new Color(0.05f, 0.08f, 0.13f));
            var fill = BarBox(root, "DroneBarFill", new Vector3(1.46f, 0.14f, 0.08f),
                new Vector3(0f, 0f, -0.02f), new Color(0.90f, 0.22f, 0.21f));
            drone.BarRoot = root;
            drone.BarFill = fill.transform;
        }

        private static GameObject BarBox(GameObject parent, string name, Vector3 scale, Vector3 pos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = go.GetComponent<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit);
                mat.color = color;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
                rend.material = mat;
            }
            return go;
        }

        private void RefreshDroneBar(TurnDroneState drone)
        {
            if (drone.BarFill == null) return;
            float frac = drone.MaxHp > 0 ? Mathf.Clamp01((float)drone.Hp / drone.MaxHp) : 0f;
            float w = 1.46f * frac;
            drone.BarFill.localScale = new Vector3(Mathf.Max(0.001f, w), 0.14f, 0.08f);
            drone.BarFill.localPosition = new Vector3(-(1.46f - w) / 2f, 0f, -0.02f);
        }

        // Returns the HP damage that actually landed after
        // shields (2026-11-28): the escalation's debuff rule
        // keys on it — a fully absorbed hit applies no debuff.
        private int ApplyHeroDamage(TurnHeroState hero, int dmg, string source)
        {
            if (!hero.Alive) return 0;
            bool defended = hero.Defending;
            if (defended) dmg = Mathf.Max(1, dmg / 2);
            int absorbed = Mathf.Min(hero.Shield, dmg);
            hero.Shield -= absorbed;
            dmg -= absorbed;
            int dealt = dmg;
            hero.Hp = Mathf.Max(0, hero.Hp - dmg);
            AddLog($"{source} hits {hero.Name} for {dmg}"
                + (absorbed > 0 ? $" ({absorbed} absorbed by shield)" : "")
                + (defended ? " (defending)" : "") + ".");
            StartCoroutine(FlashRoutine(hero.Figure.transform, 1.10f));
            if (dmg > 0)
                SpawnDamageNumber(hero.Figure.transform.position + Vector3.up * (4.1f * HeroFigureScale), dmg,
                    new Color(1f, 0.45f, 0.3f), 0.38f);
            if (dmg > 0 && hero.MaxHp > 0 && dmg * 4 >= hero.MaxHp)
                OnHeroHeavyHit?.Invoke(Mathf.Clamp01((float)dmg / hero.MaxHp));
            if (hero.Hp <= 0)
            {
                hero.Alive = false;
                hero.DownRound = Round;
                AddLog($"{hero.Name} is DOWN!");
                AddShake(0.25f);
                SfxDirector.Play(SfxClip.HeroFall);
                HitStop(0.05f);
                StartCoroutine(TipOverRoutine(hero));
            }
            else if (dmg > 0 || absorbed > 0)
            {
                StartCoroutine(FlinchRoutine(hero));
            }
            OnChanged?.Invoke();
            return dealt;
        }

        private TurnHeroState LowestHpHero()
        {
            TurnHeroState best = null;
            foreach (var hero in Heroes)
            {
                if (!hero.Alive) continue;
                if (best == null || hero.Hp < best.Hp) best = hero;
            }
            return best;
        }

        private TurnHeroState BossBasicTarget()
        {
            if (_tauntRounds > 0 && _tauntHero != null && _tauntHero.Alive) return _tauntHero;
            return LowestHpHero();
        }

        // ================= Boss + drone turns =================

        // The boss's slot in the turn order: summon drones first
        // if Phase 2 just triggered, then one action (the
        // telegraphed slam, the every-3rd-turn sweep, or a basic
        // strike), then the next slam starts charging on cadence.
        private IEnumerator BossActionRoutine()
        {
            yield return new WaitForSeconds(0.45f);
            if (Finished) yield break;

            if (_pendingSummon)
            {
                _pendingSummon = false;
                _dronesSummoned = true;
                yield return SummonDronesRoutine(false);
                if (Finished) yield break;
            }
            if (_pendingSummon2)
            {
                _pendingSummon2 = false;
                _wave2Summoned = true;
                yield return SummonDronesRoutine(true);
                if (Finished) yield break;
            }

            _bossTurn++;
            // The vent window closes as the boss acts again.
            _ventActive = false;
            if (_barrageCharged)
            {
                _barrageCharged = false;
                yield return BarrageRoutine();
            }
            else if (_slamCharged)
            {
                _slamCharged = false;
                if (_slamRing != null) _slamRing.Hide();
                yield return SlamRoutine();
            }
            else if (_bossTurn % 3 == 0)
            {
                yield return SweepRoutine();
            }
            else
            {
                yield return BossBasicRoutine();
            }
            if (Finished) yield break;

            // Telegraph: the slam charges on turns 4, 9, 14, 19
            // and lands on 5, 10, 15, 20.
            if (_bossTurn % 5 == 4)
            {
                _slamCharged = true;
                SfxDirector.Play(SfxClip.SlamCharge);
                AddLog($"{EncounterCatalog.BossShortName} is charging SEISMIC SLAM — it lands next turn!");
                OnChanged?.Invoke();
                if (Director != null) Director.PlayShot(BossShot.BossCharge);
            }

            // Rocket Barrage telegraph (escalation, stage 13+):
            // on boss turns 3, 7, 11, 15, 19 the pods lock onto
            // the weakest hero and fire as the boss's next
            // action — interleaved with the slam's cadence so
            // the two telegraphs mostly alternate. Guardian
            // Taunt does NOT redirect the lock-on.
            if (BossLevel >= 13 && _bossTurn % 4 == 3)
            {
                var lockTarget = LowestHpHero();
                if (lockTarget != null)
                {
                    _barrageCharged = true;
                    _barrageTarget = lockTarget;
                    AddLog($"{EncounterCatalog.BossShortName} locks its rocket pods on {lockTarget.Name} — ROCKET BARRAGE lands next turn!");
                    OnChanged?.Invoke();
                }
            }

            _orderStep++;
            if (AllHeroesDown())
            {
                StartCoroutine(FinishRoutine(false, false));
                yield break;
            }
            AdvanceToNextActor();
        }

        // A drone's slot in the turn order: one shot at the
        // weakest hero. Drones summoned this round join the
        // order from the next round.
        private IEnumerator DroneTurnRoutine(TurnDroneState drone)
        {
            yield return DroneShootRoutine(drone);
            _orderStep++;
            if (AllHeroesDown())
            {
                StartCoroutine(FinishRoutine(false, false));
                yield break;
            }
            AdvanceToNextActor();
        }

        // Rocket Barrage (escalation, stage 13+): the
        // telegraphed lock-on fires as the boss's whole action
        // — x1.6 ATK into the marked hero's EffDef. Shields
        // absorb normally; if the marked hero fell before the
        // barrage lands, it fizzles.
        private IEnumerator BarrageRoutine()
        {
            var target = _barrageTarget;
            _barrageTarget = null;
            if (target == null || !target.Alive)
            {
                AddLog("The ROCKET BARRAGE fizzles — its target is already down.");
                yield break;
            }
            AddLog($"ROCKET BARRAGE on {target.Name}!");
            SfxDirector.Play(SfxClip.Sweep);
            OnChanged?.Invoke();
            // Wide shot, not the BossCharge close-up
            // (Patrick 2026-12-01): the barrage is a bolt
            // crossing the arena from the boss's pods to
            // the marked hero — the close-up parked on the
            // boss cropped the flight and the impact out.
            // BarrageWide (Patrick 2026-12-04) is that same
            // framing with a hold that covers the whole
            // volley: SkillWide started home at 0.85 s while
            // the rockets fly until ~1.4 s, so the volley
            // crossed a moving frame and read as not firing.
            // The longer wait lets the blend finish and the
            // framing settle before the first rocket leaves.
            if (Director != null) Director.PlayShot(BossShot.BarrageWide);
            SetPose(0f, 0f, 30f);
            yield return new WaitForSeconds(0.5f);
            // A volley, not a beam (Patrick 2026-12-01):
            // the old single BoltRoutine read as a laser.
            // Seven thick rockets ripple out of the pods,
            // arc across the arena and burst on the marked
            // hero; the damage lands as they arrive.
            Vector3 chest = FigureChest(target.Figure.transform);
            Vector3 pod = _bossRoot.position + Vector3.up * 9.5f;
            Vector3 right = _bossRoot.right;
            right.y = 0f;
            if (right.sqrMagnitude < 0.01f) right = Vector3.right;
            right.Normalize();
            for (int i = 0; i < 7; i++)
            {
                Vector3 origin = pod + right * ((i - 3) * 0.9f)
                    + Vector3.up * ((i % 2) * 0.6f);
                Vector3 aim = chest + new Vector3((i % 3 - 1) * 0.35f,
                    (i % 2) * 0.35f, 0f);
                StartCoroutine(RocketFlightRoutine(origin, aim));
                yield return new WaitForSeconds(0.07f);
            }
            yield return new WaitForSeconds(0.42f);
            int atk = Mathf.RoundToInt(BossEffAtk * BarrageAtkMult);
            int dmg = CombatService.Damage(atk, target.EffDef,
                UnitClass.Mechanized, target.Class, BossLevel, target.Level);
            ApplyHeroDamage(target, dmg, "ROCKET BARRAGE");
            AddShake(0.3f);
            SetPose(0f, 0f, 0f);
            yield return new WaitForSeconds(0.15f);
        }

        private GameObject MissilePrefab()
        {
            if (!_missileLoadTried)
            {
                _missileLoadTried = true;
                _missilePrefab = Resources.Load<GameObject>("Models/BossMissile");
            }
            return _missilePrefab;
        }

        // One barrage projectile built from the pack
        // missile: a wrapper the flight loop flies, a
        // holder carrying the alignment rotation, and the
        // model recentred on its measured bounds centre.
        // Returns null when the model is not installed or
        // has no mesh — the caller falls back to the slug.
        private GameObject SpawnMissile()
        {
            var prefab = MissilePrefab();
            if (prefab == null) return null;
            var wrap = new GameObject("TurnRocket");
            var holder = new GameObject("MissileHolder");
            holder.transform.SetParent(wrap.transform, false);
            var model = Instantiate(prefab);
            model.transform.SetParent(holder.transform, false);
            foreach (var anim in model.GetComponentsInChildren<Animator>()) Destroy(anim);
            foreach (var col in model.GetComponentsInChildren<Collider>()) Destroy(col);
            // Renderer, not MeshRenderer: the pack missile
            // is a skinned model (it carries an Avatar), so
            // its mesh may be a SkinnedMeshRenderer — a
            // MeshRenderer-only scan found nothing and the
            // volley silently kept the slug fallback.
            var rends = model.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) { Destroy(wrap); return null; }
            if (!_missileFitDone)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                _missileCentre = b.center;
                Vector3 size = b.size;
                Vector3 axis = Vector3.forward;
                float longest = size.z;
                if (size.x > longest) { longest = size.x; axis = Vector3.right; }
                if (size.y > longest) { longest = size.y; axis = Vector3.up; }
                if (MissileFlip) axis = -axis;
                _missileAlign = Quaternion.FromToRotation(axis, Vector3.forward);
                _missileScale = longest > 0.01f ? MissileLength / longest : 1f;
                _missileFitDone = true;
            }
            // Recentre: shift the model by its measured
            // centre, on top of whatever placement it was
            // authored with (captured, not assumed zero).
            model.transform.localPosition =
                model.transform.localPosition - _missileCentre;
            holder.transform.localRotation = _missileAlign;
            wrap.transform.localScale = Vector3.one * _missileScale;
            return wrap;
        }

        // One rocket of the barrage volley: the pack's
        // guided missile when installed, otherwise a thick
        // glowing slug; either arcs from the boss's pods to
        // the target over ~0.45 s and bursts on arrival.
        private IEnumerator RocketFlightRoutine(Vector3 from, Vector3 to)
        {
            var go = SpawnMissile();
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "TurnRocket";
                Destroy(go.GetComponent<Collider>());
                var rend = go.GetComponent<Renderer>();
                var lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit != null)
                {
                    var mat = new Material(lit);
                    var color = new Color(1f, 0.62f, 0.18f);
                    mat.color = color;
                    if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * 2.4f);
                    rend.material = mat;
                }
                go.transform.localScale = new Vector3(0.34f, 0.34f, 1.5f);
            }
            go.transform.position = from;
            Vector3 mid = (from + to) / 2f + Vector3.up * 5.5f;
            float t = 0f;
            const float dur = 0.45f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                Vector3 a = Vector3.Lerp(from, mid, p);
                Vector3 b = Vector3.Lerp(mid, to, p);
                go.transform.position = Vector3.Lerp(a, b, p);
                Vector3 tangent = b - a;
                if (tangent.sqrMagnitude > 0.001f)
                    go.transform.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
                yield return null;
            }
            go.transform.position = to;
            Destroy(go);
            StartCoroutine(RocketImpactRoutine(to));
        }

        // The burst where a rocket lands: a fast-expanding
        // emissive sphere, gone in ~0.16 s.
        private IEnumerator RocketImpactRoutine(Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "TurnRocketImpact";
            Destroy(go.GetComponent<Collider>());
            var rend = go.GetComponent<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit);
                var color = new Color(1f, 0.55f, 0.15f);
                mat.color = color;
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * 3f);
                rend.material = mat;
            }
            go.transform.position = at;
            float t = 0f;
            const float dur = 0.16f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(0.6f, 2.2f, Mathf.Clamp01(t / dur));
                go.transform.localScale = new Vector3(s, s, s);
                yield return null;
            }
            Destroy(go);
        }

        private IEnumerator BossBasicRoutine()
        {
            var target = BossBasicTarget();
            if (target == null) yield break;
            if (Director != null) Director.PlayShot(BossShot.BossStrike);
            // Wind up (rig), then the boss root lunges toward
            // the target and back, striking at the lunge.
            SetPose(-10f, 0f, -12f);
            yield return new WaitForSeconds(0.28f);
            SetPose(15f, 0f, 14f);
            Vector3 home = _bossRoot.position;
            Vector3 dir = target.Figure.transform.position - home;
            dir.y = 0f;
            Vector3 stop = home + dir.normalized * 2.4f;
            yield return MoveRoutine(_bossRoot, home, stop, 0.18f);
            // Point-blank cannon blast: the shot covers the
            // last stretch into the target; damage lands with it.
            yield return StartCoroutine(BlastRoutine(
                _bossRoot.position + Vector3.up * 7.5f,
                FigureChest(target.Figure.transform)));
            SfxDirector.Play(SfxClip.BossHit);
            StartCoroutine(ContactFlashRoutine(FigureChest(target.Figure.transform),
                new Color(1f, 0.45f, 0.2f)));
            int dmg = CombatService.Damage(BossEffAtk, target.EffDef,
                UnitClass.Mechanized, target.Class, BossLevel, target.Level);
            ApplyHeroDamage(target, dmg, EncounterCatalog.BossShortName);
            SetPose(0f, 0f, 0f);
            yield return MoveRoutine(_bossRoot, stop, home, 0.18f);
        }

        private IEnumerator SweepRoutine()
        {
            AddLog($"{EncounterCatalog.BossShortName} fires THERMAL SWEEP!");
            SfxDirector.Play(SfxClip.Sweep);
            OnChanged?.Invoke();
            if (Director != null) Director.PlayShot(BossShot.BossCharge);
            // Phase 4 presentation: a target marker lights up
            // under every living hero, then a bolt strikes each
            // hero in turn — damage lands with each hero's own
            // bolt (the old single fat beam is gone). The sweep
            // arm pose swings with the shots.
            int atk = Mathf.RoundToInt(BossEffAtk * SweepAtkMult);
            var targets = new List<TurnHeroState>();
            var damages = new List<int>();
            foreach (var hero in Heroes)
            {
                if (!hero.Alive) continue;
                targets.Add(hero);
                damages.Add(CombatService.Damage(atk, hero.EffDef,
                    UnitClass.Mechanized, hero.Class, BossLevel, hero.Level));
            }
            var markers = new List<GameObject>();
            foreach (var hero in targets)
                markers.Add(MakeTargetMarker(hero.Home));
            SetPose(0f, -20f, 26f);
            yield return new WaitForSeconds(0.38f);
            SetPose(0f, 20f, 26f);
            Vector3 origin = _bossRoot.position + Vector3.up * 7.5f;
            var boltColor = new Color(1f, 0.42f, 0.12f);
            for (int i = 0; i < targets.Count; i++)
            {
                StartCoroutine(BoltRoutine(origin,
                    FigureChest(targets[i].Figure.transform), boltColor, 0.14f));
                int dealt = ApplyHeroDamage(targets[i], damages[i], "THERMAL SWEEP");
                // Escalation rider (stage 7+): a hero the sweep
                // actually wounds fights at reduced ATK for 2
                // rounds, blunted by their Resistance against
                // the boss's Accuracy. A fully absorbed hit
                // applies nothing — shield timing is defence.
                if (BossLevel >= 7 && dealt >= 1)
                {
                    float mag = SweepAtkDownMag * DebuffScale(targets[i].Resistance, BossAcc);
                    targets[i].AtkDownMag = mag;
                    targets[i].AtkDownRounds = SweepAtkDownRounds;
                    AddLog($"{targets[i].Name} is suppressed — ATK -{Mathf.RoundToInt(mag * 100f)}% for {SweepAtkDownRounds} rounds.");
                }
                if (i + 1 < targets.Count)
                    yield return new WaitForSeconds(0.09f);
            }
            foreach (var m in markers) Destroy(m);
            SetPose(0f, 0f, 0f);
        }

        private IEnumerator SlamRoutine()
        {
            AddLog("SEISMIC SLAM!");
            OnChanged?.Invoke();
            if (Director != null) Director.PlayShot(BossShot.SlamImpact);
            // The boss rears up (rig leans back, arms raised)
            // and crashes down (rig pitches forward, hips dip).
            SetPose(-18f, 0f, 20f);
            Vector3 orig = _bossVisual.localPosition;
            float t = 0f;
            while (t < 0.18f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.18f);
                _bossVisual.localPosition = orig + Vector3.up * (2.4f * p);
                yield return null;
            }
            SetPose(26f, 0f, -8f);
            SetHipsDip(1.1f);
            t = 0f;
            while (t < 0.10f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.10f);
                _bossVisual.localPosition = orig + Vector3.up * (2.4f * (1f - p));
                yield return null;
            }
            _bossVisual.localPosition = orig;
            // The landing shockwave rolls out across the floor
            // as the damage lands (Phase 4), and the impact
            // shakes the camera (Phase 5).
            AddShake(0.55f);
            HitStop(0.07f);
            SfxDirector.Play(SfxClip.SlamHit);
            StartCoroutine(ShockwaveRoutine(_bossRoot.position));
            int atk = Mathf.RoundToInt(BossEffAtk * SlamAtkMult);
            foreach (var hero in Heroes)
            {
                if (!hero.Alive) continue;
                int dmg = CombatService.Damage(atk, hero.EffDef,
                    UnitClass.Mechanized, hero.Class, BossLevel, hero.Level);
                int dealt = ApplyHeroDamage(hero, dmg, "SEISMIC SLAM");
                // Escalation rider (stage 9+): a hero the slam
                // actually wounds is staggered — SPD -10 for 2
                // rounds, which can drop them behind the boss
                // in the turn order. SPD-down is flat, so
                // Resistance does not blunt it in v1.
                if (BossLevel >= 9 && dealt >= 1)
                {
                    hero.SpdDownRounds = SpdDownRounds;
                    AddLog($"{hero.Name} is staggered — SPD -{SpdDownFlat} for {SpdDownRounds} rounds.");
                }
            }
            SetPose(0f, 0f, 0f);
            SetHipsDip(0f);
        }

        private IEnumerator SummonDronesRoutine(bool secondWave)
        {
            AddLog($"{EncounterCatalog.BossShortName} launches sub-drones!");
            SfxDirector.Play(SfxClip.DroneLaunch);
            OnChanged?.Invoke();
            if (Director != null) Director.PlayShot(BossShot.BossCharge);
            SetPose(0f, 0f, 30f);
            Vector3 bossPos = _bossRoot.position;
            string[] names = secondWave ? new[] { "Drone C", "Drone D" } : new[] { "Drone A", "Drone B" };
            // Wave composition (escalation, 2026-11-28): below
            // stage 5 both waves' ancestors are standard; from
            // 5 the Phase-2 pair gains a Suppressor; from 12
            // one slot becomes a Support drone; the stage-10
            // second wave is standard + Suppressor.
            DroneKind[] kinds;
            if (secondWave) kinds = new[] { DroneKind.Standard, DroneKind.Suppressor };
            else if (BossLevel >= 12) kinds = new[] { DroneKind.Suppressor, DroneKind.Support };
            else if (BossLevel >= 5) kinds = new[] { DroneKind.Standard, DroneKind.Suppressor };
            else kinds = new[] { DroneKind.Standard, DroneKind.Standard };
            for (int i = 0; i < 2; i++)
            {
                var fig = Instantiate(_droneTemplate);
                fig.name = "TurnDrone_" + (i + 1);
                fig.transform.SetParent(transform, false);
                // Fight in the boss's frame: the boss root is
                // yawed 180 and the heroes and boss visual live
                // under it, while this fight object is unrotated.
                // The hovering spheres never showed the mismatch;
                // the directional walkers faced backwards without
                // it (Patrick, 2026-11-17).
                fig.transform.rotation = _bossRoot.rotation;
                fig.SetActive(true);
                fig.transform.localScale = Vector3.one * DroneFigureScale;
                // Spawn a touch wider than the original +-6.8:
                // at double size the drone's radius is ~1.1, and
                // 6.8 left almost no clearance from the boss's
                // 5.6 half-width. The walkers stand wider still
                // (+-11.5): at 7.2 tall, +-7.6 tucked them into
                // the boss's silhouette and his arms hid them
                // (Patrick, 2026-11-17) — out at the arena pads
                // they read as a separate escort line.
                // Walkers stand on the arena floor; the
                // primitive drones hover at 4.2.
                float sideOffset = DroneVisualIsWalker ? 11.5f : 7.6f;
                Vector3 home = bossPos + new Vector3(i == 0 ? -sideOffset : sideOffset,
                    DroneVisualIsWalker ? 0f : 4.2f, secondWave ? -6.5f : -2.6f);
                fig.transform.position = home + Vector3.up * 5f;
                var kind = kinds[i];
                string droneName = kind == DroneKind.Standard ? names[i]
                    : kind == DroneKind.Suppressor ? (secondWave ? "Suppressor Drone II" : "Suppressor Drone")
                    : "Support Drone";
                var drone = new TurnDroneState
                {
                    Figure = fig,
                    Home = home,
                    Name = droneName,
                    MaxHp = Mathf.RoundToInt(DroneBaseHp * Mathf.Pow(EncounterCatalog.BossHpGrowth, BossLevel - 1) * _enemyScale),
                    Atk = Mathf.RoundToInt(BossAtk * DroneAtkFrac),
                    Speed = DroneSpeed,
                    Kind = kind,
                    Acc = kind == DroneKind.Standard ? 0 : Mathf.Max(0, BossLevel - 4),
                };
                drone.Hp = drone.MaxHp;
                Drones.Add(drone);
                BuildDroneBar(drone);
                if (kind != DroneKind.Standard) TintDroneFigure(fig, kind);
                if (DroneVisualIsWalker) StartCoroutine(WalkerIdleRoutine(fig));
                StartCoroutine(MoveRoutine(fig.transform, fig.transform.position, home, 0.55f));
            }
            yield return new WaitForSeconds(0.6f);
            SetPose(0f, 0f, 0f);
            OnChanged?.Invoke();
        }

        // The walker's legs Animator shares the boss's
        // Legs_Heavy_Ctrl, whose default state is a running
        // turn — so each clone is put into the idle hub, one
        // frame after it exists: a HasState probe issued in the
        // same breath as Instantiate can come back empty (the
        // boss's 2026-11-17 dance lesson). The first ENABLED
        // Animator is the legs one — the view disabled every
        // other Animator in the template.
        private IEnumerator WalkerIdleRoutine(GameObject fig)
        {
            yield return null;
            if (fig == null) yield break;
            Animator anim = null;
            foreach (var a in fig.GetComponentsInChildren<Animator>())
                if (a.enabled) { anim = a; break; }
            if (anim == null) yield break;
            foreach (var candidate in new[] { "Idle_Single", "Idle" })
            {
                if (anim.HasState(0, Animator.StringToHash(candidate)))
                {
                    anim.Play(candidate, 0, 0f);
                    yield break;
                }
            }
        }

        // Role tint for the special drones (escalation,
        // 2026-11-28): amber for the Suppressor, teal for the
        // Support drone — per-renderer material copies, so the
        // shared template is never touched (the walker-tint
        // pattern).
        private static void TintDroneFigure(GameObject fig, DroneKind kind)
        {
            var tint = kind == DroneKind.Suppressor
                ? new Color(1.4f, 0.95f, 0.25f)
                : new Color(0.3f, 1.3f, 1.2f);
            foreach (var rend in fig.GetComponentsInChildren<Renderer>())
            {
                var mat = rend.material;
                if (mat == null) continue;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", mat.GetColor("_BaseColor") * tint);
                else if (mat.HasProperty("_Color")) mat.SetColor("_Color", mat.GetColor("_Color") * tint);
            }
        }

        private IEnumerator DroneShootRoutine(TurnDroneState drone)
        {
            if (drone.Kind == DroneKind.Support)
            {
                yield return SupportDroneRoutine(drone);
                yield break;
            }
            var target = LowestHpHero();
            if (target == null) yield break;
            if (drone.Kind == DroneKind.Suppressor)
            {
                // Suppressor (stage 5+): a light chip shot whose
                // real payload is the DEF strip — applied only
                // when the shot actually wounds (the shield
                // rule), blunted by the hero's Resistance
                // against the drone's Accuracy.
                SfxDirector.Play(SfxClip.DroneShoot);
                yield return BoltRoutine(drone.Figure.transform.position,
                    FigureChest(target.Figure.transform), new Color(1f, 0.75f, 0.2f), 0.10f);
                StartCoroutine(ContactFlashRoutine(FigureChest(target.Figure.transform),
                    new Color(1f, 0.75f, 0.2f)));
                int chip = CombatService.Damage(Mathf.RoundToInt(drone.Atk * 0.3f), target.EffDef,
                    UnitClass.Mechanized, target.Class, BossLevel, target.Level);
                int dealt = ApplyHeroDamage(target, chip, drone.Name);
                if (dealt >= 1)
                {
                    float mag = SuppressorDefDownMag * DebuffScale(target.Resistance, drone.Acc);
                    target.DefDownMag = mag;
                    target.DefDownRounds = SuppressorDefDownRounds;
                    AddLog($"{drone.Name} strips {target.Name}'s guard — DEF -{Mathf.RoundToInt(mag * 100f)}% for {SuppressorDefDownRounds} rounds.");
                    OnChanged?.Invoke();
                }
                yield return new WaitForSeconds(0.12f);
                yield break;
            }
            SfxDirector.Play(SfxClip.DroneShoot);
            yield return BoltRoutine(drone.Figure.transform.position,
                FigureChest(target.Figure.transform), new Color(1f, 0.5f, 0.2f), 0.10f);
            StartCoroutine(ContactFlashRoutine(FigureChest(target.Figure.transform),
                new Color(1f, 0.5f, 0.2f)));
            int dmg = CombatService.Damage(drone.Atk, target.EffDef,
                UnitClass.Mechanized, target.Class, BossLevel, target.Level);
            ApplyHeroDamage(target, dmg, drone.Name);
            yield return new WaitForSeconds(0.12f);
        }

        // Support drone (escalation, stage 12+): it never
        // shoots. Each of its turns it cleanses ONE boss
        // debuff — DEF-down first (Armor Break is the heroes'
        // main lever), then ATK-down — or, with nothing to
        // cleanse, reinforces the boss's DEF for 2 rounds.
        private IEnumerator SupportDroneRoutine(TurnDroneState drone)
        {
            SfxDirector.Play(SfxClip.Buff);
            if (_bossDefDebuffRounds > 0)
            {
                _bossDefDebuffRounds = 0;
                _bossDefDebuffMag = 0f;
                AddLog($"{drone.Name} repairs the boss's armor — the DEF debuff is cleansed!");
            }
            else if (_bossAtkDebuffRounds > 0)
            {
                _bossAtkDebuffRounds = 0;
                _bossAtkDebuffMag = 0f;
                AddLog($"{drone.Name} recalibrates the boss's weapons — the ATK debuff is cleansed!");
            }
            else
            {
                _bossDefBuffRounds = SupportDefBuffRounds;
                AddLog($"{drone.Name} reinforces the boss — DEF +{Mathf.RoundToInt((SupportDefBuffMult - 1f) * 100f)}% for {SupportDefBuffRounds} rounds!");
            }
            if (_bossVisual != null) StartCoroutine(FlashRoutine(_bossVisual, 1.06f));
            OnChanged?.Invoke();
            yield return new WaitForSeconds(0.25f);
        }

        private IEnumerator RoundEndRoutine()
        {
            // Core venting (Phase 2): melee heroes burn, and the
            // boss takes +25% damage until its next action.
            if (_phase2 && _bossTurn % 3 == 2)
            {
                _ventActive = true;
                SfxDirector.Play(SfxClip.Vent);
                AddLog($"The core VENTS — searing heat! {EncounterCatalog.BossShortName} takes +25% damage until it acts.");
                OnChanged?.Invoke();
                yield return new WaitForSeconds(0.35f);
                int atk = Mathf.RoundToInt(BossEffAtk * VentBurnMult);
                foreach (var hero in Heroes)
                {
                    if (!hero.Alive || FightsAtRange(hero)) continue;
                    int dmg = CombatService.Damage(atk, hero.EffDef / 2,
                        UnitClass.Mechanized, hero.Class, BossLevel, hero.Level);
                    ApplyHeroDamage(hero, dmg, "CORE VENT");
                }
                if (AllHeroesDown())
                {
                    StartCoroutine(FinishRoutine(false, false));
                    yield break;
                }
            }
            // Countdowns.
            foreach (var hero in Heroes)
            {
                if (hero.AtkBuffRounds > 0) hero.AtkBuffRounds--;
                if (hero.DefBuffRounds > 0) hero.DefBuffRounds--;
                if (hero.WardDefBuffRounds > 0) hero.WardDefBuffRounds--;
                if (hero.DefDownRounds > 0) hero.DefDownRounds--;
                if (hero.AtkDownRounds > 0) hero.AtkDownRounds--;
                if (hero.SpdDownRounds > 0) hero.SpdDownRounds--;
                if (hero.ShieldRounds > 0)
                {
                    hero.ShieldRounds--;
                    if (hero.ShieldRounds == 0) hero.Shield = 0;
                }
            }
            if (_bossAtkDebuffRounds > 0) _bossAtkDebuffRounds--;
            if (_bossDefDebuffRounds > 0) _bossDefDebuffRounds--;
            if (_bossDefBuffRounds > 0) _bossDefBuffRounds--;
            if (_tauntRounds > 0) _tauntRounds--;
            Busy = false;
            StartRound();
        }

        // ================= Finish =================

        // Player surrender (2026-11-10): stops whatever is
        // mid-flight and ends the fight as a defeat through
        // the normal finish path — fallen heroes are the ones
        // already down; the view applies the defeat completion
        // (no rewards, energy not refunded).
        private bool _surrendered;

        public void Surrender()
        {
            if (Finished) return;
            if (IsReplaying && !_drivingReplay) return;
            RecordDecision(FightDecision.Surrender);
            _surrendered = true;
            StopAllCoroutines();
            StartCoroutine(FinishRoutine(false, false));
        }

        private IEnumerator FinishRoutine(bool victory, bool timeout)
        {
            if (Finished) yield break;
            Finished = true;
            Busy = true;
            AwaitingTarget = false;
            if (_slamRing != null) _slamRing.Hide();
            AddLog(victory ? $"{EncounterCatalog.BossName} DESTROYED!" : (timeout ? "Out of time — the boss still stands." : (_surrendered ? "Squad retreats — surrendered." : "Squad down.")));
            OnChanged?.Invoke();
            if (victory && _bossVisual != null)
            {
                AddShake(0.45f);
                SfxDirector.Play(SfxClip.Victory);
                if (Director != null) Director.PlayShot(BossShot.Victory);
                // Defeat collapse (Phase 3): the rig crumples —
                // hips sink, knees bend, torso pitches forward,
                // head droops, shoulders drop — while the wrapper
                // keeps only a gentle lean and sink. (The old
                // 30-degree root slump alone swept the 17.8-unit
                // body too wide; the rig carries the collapse
                // now.) Update() no longer runs once Finished,
                // so this loop drives the pose directly. The
                // collapsed pose stays for the result panel; the
                // next fight's SetupRig restores the authored
                // pose from the statics before capturing.
                float t = 0f;
                while (t < 1.7f)
                {
                    t += Time.deltaTime;
                    float p = Mathf.Clamp01(t / 1.7f);
                    _bossVisual.localRotation = _bossVisualOrigRot * Quaternion.Euler(13f * p, 0f, 0f);
                    Vector3 pos = _bossVisualOrigPos;
                    pos.y = _bossVisualOrigPos.y - 1.4f * p;
                    _bossVisual.localPosition = pos;
                    _defeatP = p;
                    ApplyRigPose();
                    yield return null;
                }
            }
            else
            {
                // The boss still stands: return the rig to its
                // authored pose before handing back to the lair.
                // The defeat shot (C1) gets a beat longer to land.
                SfxDirector.Play(SfxClip.Defeat);
                if (Director != null) Director.PlayShot(BossShot.Defeat);
                RestoreRig();
                yield return new WaitForSeconds(1.1f);
            }
            // Hand the camera back exactly as captured (Phase 5);
            // since C1 the captured pose is the director's home.
            _shake = 0f;
            EndHitStop();
            if (_cam != null && Director != null)
            {
                // Restore the TRUE home captured at Begin, not
                // the working home: Phase2Push moved the working
                // home closer mid-fight, and handing that back
                // made every fight in a session start tighter
                // than the last (camera drift, fixed 2026-11-28).
                _cam.transform.position = Director.TrueHomePos;
                _cam.transform.rotation = Director.TrueHomeRot;
                _cam.fieldOfView = Director.TrueHomeFov;
                Director.Release();
            }
            else if (_cam != null) _cam.transform.position = _camBasePos;
            var fallen = new List<int>();
            foreach (var hero in Heroes)
            {
                if (!hero.Alive) fallen.Add(hero.Member.SquadIndex);
            }
            OnEnded?.Invoke(victory, timeout, fallen);
        }

        // ================= Animation helpers =================

        private static Vector3 FigureChest(Transform fig)
        {
            return fig.position + Vector3.up * (1.8f * HeroFigureScale);
        }

        private IEnumerator MoveRoutine(Transform target, Vector3 from, Vector3 to, float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float p = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
                target.position = Vector3.Lerp(from, to, p);
                yield return null;
            }
            target.position = to;
        }

        private IEnumerator LungeRoutine(Transform fig, Vector3 home, Vector3 targetPos,
            float stopGap = 2.6f)
        {
            Vector3 dir = targetPos - home;
            dir.y = 0f;
            float dist = dir.magnitude;
            if (dist < 0.01f) yield break;
            // stopGap is measured back from the target's centre:
            // 2.6 for drones, 5.2 for the boss — at 6x scale its
            // toes reach ~2.9 units from the root centre, so the
            // old gap put the hero inside the boss's feet.
            Vector3 stop = home + dir.normalized * Mathf.Max(0f, dist - stopGap);
            // Cinematic C2 recoil curves: the approach snaps out
            // (ease-out cubic, slightly faster) and the return is
            // quicker still — the old symmetric SmoothStep read
            // floaty at both ends.
            yield return LungeMoveRoutine(fig, home, stop, 0.16f, true);
            yield return new WaitForSeconds(0.06f);
            yield return LungeMoveRoutine(fig, stop, home, 0.13f, false);
        }

        private IEnumerator LungeMoveRoutine(Transform fig, Vector3 from, Vector3 to,
            float duration, bool snapOut)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / duration);
                float e = snapOut
                    ? 1f - (1f - p) * (1f - p) * (1f - p)
                    : Mathf.SmoothStep(0f, 1f, p);
                fig.position = Vector3.Lerp(from, to, e);
                yield return null;
            }
            fig.position = to;
        }

        private IEnumerator BoltRoutine(Vector3 from, Vector3 to, Color color, float width = 0.16f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "TurnBolt";
            Destroy(go.GetComponent<Collider>());
            var rend = go.GetComponent<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit);
                mat.color = color;
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * 2f);
                rend.material = mat;
            }
            go.transform.position = (from + to) / 2f;
            go.transform.LookAt(to);
            go.transform.localScale = new Vector3(width, width, Vector3.Distance(from, to));
            yield return new WaitForSeconds(0.16f);
            Destroy(go);
        }

        private IEnumerator FlashRoutine(Transform target, float peak)
        {
            if (target == null) yield break;
            Vector3 baseScale = target.localScale;
            float t = 0f;
            while (t < 0.20f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.20f);
                float s = 1f + (peak - 1f) * Mathf.Sin(p * Mathf.PI);
                target.localScale = baseScale * s;
                yield return null;
            }
            target.localScale = baseScale;
        }

        private IEnumerator PulseAllHeroes()
        {
            foreach (var hero in Heroes)
            {
                if (hero.Alive) StartCoroutine(FlashRoutine(hero.Figure.transform, 1.08f));
            }
            yield return new WaitForSeconds(0.25f);
        }

        // ================= Phase 4 presentation =================
        // Traveling/impact effects sequenced so the damage frame
        // is the impact frame. Presentation only.

        /// <summary>A floating damage number: rises and fades
        /// over ~0.9s, facing the (static) fight camera. TextMesh
        /// uses the built-in font material — no runtime shader
        /// lookup, so nothing new can be stripped on Android.
        /// NOTE: characterSize renders ~5x larger than its face
        /// value at fontSize 64 (measured from Patrick's L2
        /// video: 2.6 produced digits a third of the screen
        /// tall), so the sizes at the call sites are small:
        /// boss 0.7, heroes 0.38, drones 0.28.</summary>
        private void SpawnDamageNumber(Vector3 pos, int dmg, Color color, float size)
        {
            var go = new GameObject("DamageNumber");
            go.transform.SetParent(transform, true);
            pos.x += UnityEngine.Random.Range(-0.7f, 0.7f);
            go.transform.position = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = dmg.ToString();
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            if (Camera.main != null)
                go.transform.rotation = Camera.main.transform.rotation;
            StartCoroutine(DamageNumberRoutine(go));
        }

        private IEnumerator DamageNumberRoutine(GameObject go)
        {
            var tm = go.GetComponent<TextMesh>();
            Vector3 start = go.transform.position;
            Color baseColor = tm.color;
            float t = 0f;
            while (t < 0.9f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.9f);
                go.transform.position = start + Vector3.up * (1.7f * p);
                var c = baseColor;
                c.a = 1f - p * p;
                tm.color = c;
                yield return null;
            }
            Destroy(go);
        }

        /// <summary>A hit reaction: the hero rocks back and
        /// recovers. Rotation only, composed on the figure's
        /// original rotation — position and scale belong to the
        /// move/flash routines, so nothing fights them.</summary>
        private IEnumerator FlinchRoutine(TurnHeroState hero)
        {
            var fig = hero.Figure.transform;
            float t = 0f;
            while (t < 0.30f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.30f);
                // Cinematic C2: snap back fast to -12 degrees,
                // then recover with a small forward overshoot
                // that settles at zero (the old symmetric sine
                // rock read soft).
                float angle;
                if (p < 0.35f)
                {
                    angle = -12f * (p / 0.35f);
                }
                else
                {
                    float q = (p - 0.35f) / 0.65f;
                    angle = -12f * Mathf.Cos(q * Mathf.PI * 0.5f)
                        + 3f * Mathf.Sin(q * Mathf.PI) * (1f - q);
                }
                fig.rotation = hero.OrigRot * Quaternion.Euler(angle, 0f, 0f);
                yield return null;
            }
            fig.rotation = hero.OrigRot;
        }

        /// <summary>Contact-flash tint for hits on the boss or a
        /// drone (Cinematic C2): amber while the core is venting,
        /// pale otherwise.</summary>
        private Color ImpactTint()
        {
            return _ventActive ? new Color(1f, 0.62f, 0.15f) : new Color(0.95f, 0.97f, 1f);
        }

        /// <summary>A brief additive flash at the exact impact
        /// point of a hit (Cinematic C2): a small sphere that
        /// swells and fades, using the shockwave's proven URP
        /// Unlit additive recipe. Amped 2026-11-14 (with the
        /// spark bursts below): 0.12s -> 0.16s and the swell
        /// 2.4 -> 3.6 units, so hits land harder in close-up.</summary>
        private IEnumerator ContactFlashRoutine(Vector3 pos, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "ContactFlash";
            go.transform.SetParent(transform, true);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = pos;
            var rend = go.GetComponent<Renderer>();
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var col = color;
            col.a = 0.85f;
            Material mat = null;
            if (sh != null)
            {
                mat = new Material(sh);
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_ZWrite", 0f);
                mat.renderQueue = 3000;
                rend.material = mat;
            }
            float t = 0f;
            while (t < 0.16f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.16f);
                go.transform.localScale = Vector3.one * (0.8f + 2.8f * p);
                if (mat != null)
                {
                    var c = col;
                    c.a = col.a * (1f - p);
                    mat.SetColor("_BaseColor", c);
                }
                yield return null;
            }
            Destroy(go);
        }

        /// <summary>Spark colour for a melee hit on the boss:
        /// gold while the core is venting (matching the crit
        /// damage numbers), hot orange-white otherwise.</summary>
        private Color SparkTint()
        {
            return _ventActive ? new Color(1f, 0.72f, 0.2f) : new Color(1f, 0.8f, 0.45f);
        }

        /// <summary>Moves an impact point (boss centre + 8.5 up)
        /// onto the boss's front surface facing the attacker, so
        /// melee sparks spray off the armour toward the camera
        /// instead of starting inside the torso.</summary>
        private Vector3 SurfacePoint(TurnHeroState hero, Vector3 impact)
        {
            if (hero == null || hero.Figure == null || _bossRoot == null) return impact;
            Vector3 dir = hero.Figure.transform.position - _bossRoot.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return impact;
            return impact + dir.normalized * 2.2f;
        }

        private void SpawnSparks(Vector3 pos, Color color, int count, float speed)
        {
            StartCoroutine(SparksRoutine(pos, color, count, speed));
        }

        /// <summary>A one-shot burst of metal sparks at an
        /// impact point (2026-11-14, Patrick: amp the collision
        /// effects, sparks on melee close-ups). Built on the
        /// lair ambience's proven particle recipe (URP
        /// Particles/Unlit + the soft dot texture, additive
        /// blending like the contact flash); the burst is fired
        /// with ParticleSystem.Emit and the object destroys
        /// itself once the longest spark has lived out, so
        /// nothing lingers between hits. Sparks fly in a sphere
        /// and fall under gravity — the half inside the boss is
        /// hidden by his mesh, the visible half sprays out.</summary>
        private IEnumerator SparksRoutine(Vector3 pos, Color color, int count, float speed)
        {
            var go = new GameObject("ImpactSparks");
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.16f);
            var col = color;
            col.a = 0.95f;
            main.startColor = col;
            main.maxParticles = count;
            main.gravityModifier = 1.2f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && renderer != null)
            {
                var mat = new Material(shader);
                mat.SetTexture("_BaseMap", MakeSparkTexture());
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
                renderer.material = mat;
            }
            ps.Emit(count);
            float t = 0f;
            while (t < 0.8f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Destroy(go);
        }

        // Soft round sprite for the sparks (same recipe as
        // LavaTubeAmbience.MakeDotTexture).
        private static Texture2D MakeSparkTexture()
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 16f;
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }
            tex.Apply();
            return tex;
        }

        /// <summary>A glowing shot that travels from -> to and
        /// is destroyed on arrival; the caller applies damage
        /// right after this completes.</summary>
        private IEnumerator BlastRoutine(Vector3 from, Vector3 to)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BossBlast";
            go.transform.SetParent(transform, true);
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * 0.65f;
            var rend = go.GetComponent<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit);
                var c = new Color(1f, 0.5f, 0.15f);
                mat.color = c;
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", c * 2.6f);
                rend.material = mat;
            }
            float t = 0f;
            while (t < 0.09f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.09f);
                go.transform.position = Vector3.Lerp(from, to, p);
                yield return null;
            }
            Destroy(go);
            // The blast's arrival is the impact frame (Phase 5).
            AddShake(0.12f);
        }

        /// <summary>The slam's ground shockwave: an additive
        /// disc (URP Unlit recipe, the ambience's proven
        /// transparent setup) expanding to ~17 units and fading
        /// over half a second.</summary>
        private IEnumerator ShockwaveRoutine(Vector3 centre)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SlamShockwave";
            go.transform.SetParent(transform, true);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = centre + Vector3.up * 0.18f;
            var rend = go.GetComponent<Renderer>();
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            var col = new Color(1f, 0.52f, 0.18f, 0.38f);
            Material mat = null;
            if (sh != null)
            {
                mat = new Material(sh);
                mat.SetColor("_BaseColor", col);
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_ZWrite", 0f);
                mat.renderQueue = 3000;
                rend.material = mat;
            }
            float t = 0f;
            while (t < 0.5f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.5f);
                float r = 1f + 16f * (1f - (1f - p) * (1f - p));
                go.transform.localScale = new Vector3(2f * r, 0.12f, 2f * r);
                if (mat != null)
                {
                    var c = col;
                    c.a = col.a * (1f - p);
                    mat.SetColor("_BaseColor", c);
                }
                yield return null;
            }
            Destroy(go);
        }

        /// <summary>A red target disc under a hero (Thermal
        /// Sweep's lock-on marker).</summary>
        private GameObject MakeTargetMarker(Vector3 pos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "SweepTargetMarker";
            go.transform.SetParent(transform, true);
            Destroy(go.GetComponent<Collider>());
            go.transform.position = pos + Vector3.up * 0.09f;
            go.transform.localScale = new Vector3(2.2f * HeroFigureScale, 0.07f, 2.2f * HeroFigureScale);
            var rend = go.GetComponent<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit);
                var c = new Color(1f, 0.25f, 0.08f);
                mat.color = c;
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", c * 2.4f);
                rend.material = mat;
            }
            return go;
        }

        private IEnumerator TipOverRoutine(TurnHeroState hero)
        {
            float t = 0f;
            Quaternion target = hero.OrigRot * Quaternion.Euler(0f, 0f, -80f);
            while (t < 0.35f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.35f);
                hero.Figure.transform.rotation = Quaternion.Slerp(hero.OrigRot, target, p);
                yield return null;
            }
        }

        private IEnumerator DroneFallRoutine(TurnDroneState drone)
        {
            float t = 0f;
            Vector3 from = drone.Figure.transform.position;
            Vector3 to = from + Vector3.down * 3.2f;
            Quaternion origRot = drone.Figure.transform.rotation;
            Quaternion target = origRot * Quaternion.Euler(50f, 0f, 40f);
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / 0.45f);
                drone.Figure.transform.position = Vector3.Lerp(from, to, p);
                drone.Figure.transform.rotation = Quaternion.Slerp(origRot, target, p);
                yield return null;
            }
        }

        private void AddLog(string line)
        {
            Log.Add(line);
            while (Log.Count > 8) Log.RemoveAt(0);
        }

        private void Update()
        {
            // Cinematic C2: lift a hit-stop freeze on real time
            // (scaled time is standing still while it is active).
            if (_hitStopActive && Time.realtimeSinceStartup >= _hitStopEndRealtime)
                EndHitStop();
            // Camera shake (Phase 5) — deliberately before the
            // Finished early-out so the victory-collapse shake
            // plays during FinishRoutine.
            if (_cam != null)
            {
                // Cinematic C1: while the shot director is active
                // it owns the base pose and the shake offsets from
                // it; inactive, the base tracks the camera exactly
                // as the pre-C1 code did.
                if (Director != null && Director.Active)
                {
                    Director.Tick(Time.deltaTime);
                    _camBasePos = Director.BasePos;
                    _cam.transform.rotation = Director.BaseRot;
                    _cam.fieldOfView = Director.BaseFov;
                }
                if (_shake > 0.002f)
                {
                    float n = Time.time * 47f;
                    float m = _shake * ShakeGain;
                    _cam.transform.position = _camBasePos + new Vector3(
                        (Mathf.PerlinNoise(n, 3.7f) - 0.5f) * m,
                        (Mathf.PerlinNoise(9.1f, n) - 0.5f) * m,
                        (Mathf.PerlinNoise(n * 0.83f, 7.3f) - 0.5f) * m * 0.6f);
                    _shake = Mathf.MoveTowards(_shake, 0f, Time.deltaTime * 1.5f);
                    if (_shake <= 0.002f) _cam.transform.position = _camBasePos;
                }
                else if (Director != null && Director.Active)
                {
                    _cam.transform.position = _camBasePos;
                }
                else
                {
                    _camBasePos = _cam.transform.position;
                }
            }
            if (Finished) return;
            // Drones hover.
            for (int i = 0; i < Drones.Count; i++)
            {
                var drone = Drones[i];
                if (!drone.Alive || drone.Figure == null) continue;
                Vector3 pos = drone.Home;
                pos.y += Mathf.Sin(Time.time * 2.2f + i * 1.7f) * 0.25f;
                drone.Figure.transform.position = pos;
            }
            // The acting hero's figure swaps to its illuminated
            // "selected" model (Patrick 2026-11-27: the pulsing
            // ground disc was not intuitive, so the disc is now
            // just a static base). Lit means "waiting for your
            // order" — the same window the disc pulse used: the
            // hero un-lights while their own action animates
            // (Busy) and once they have acted. SetActive only
            // fires on an actual change.
            for (int i = 0; i < Heroes.Count; i++)
            {
                var hero = Heroes[i];
                if (hero.ModelSelected == null || hero.ModelNormal == null) continue;
                bool lit = i == SelectedHero && !Busy && hero.Alive && !hero.Acted;
                if (hero.ModelSelected.gameObject.activeSelf != lit)
                {
                    hero.ModelSelected.gameObject.SetActive(lit);
                    hero.ModelNormal.gameObject.SetActive(!lit);
                }
            }
            // The slam telegraph ring breathes at the boss's feet.
            if (_slamRing != null)
            {
                if (_slamCharged && _bossRoot != null)
                {
                    _slamRing.transform.position = _bossRoot.position + Vector3.up * 0.12f;
                    _slamRing.Show(8.5f, 0.72f + 0.28f * Mathf.Sin(Time.time * 4f));
                }
                else if (!_slamCharged)
                {
                    _slamRing.Hide();
                }
            }
            // Boss rig posing (Phase 3): ease the pose values
            // toward their targets, decay the hit recoil, apply.
            if (_rigOk)
            {
                float k = 1f - Mathf.Exp(-7f * Time.deltaTime);
                _poseTorsoPitch += (_poseTorsoPitchT - _poseTorsoPitch) * k;
                _poseTorsoYaw += (_poseTorsoYawT - _poseTorsoYaw) * k;
                _poseShoulder += (_poseShoulderT - _poseShoulder) * k;
                _poseHipsDip += (_poseHipsDipT - _poseHipsDip) * k;
                _recoil = Mathf.MoveTowards(_recoil, 0f, Time.deltaTime * 3.2f);
                ApplyRigPose();
            }
        }
    }
}
