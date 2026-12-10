using System;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Economy;
using LunarDominion.Gear;
using LunarDominion.Research;
using LunarDominion.Units;

namespace LunarDominion.Expeditions
{
    public enum ExpeditionStatus
    {
        CanStart,
        TierLocked,
        EmptySquad,
        SquadTooLarge,
        InsufficientEnergy
    }

    public class XpGain
    {
        public string UnitName;
        public int XpGained;
        public int OldLevel;
        public int NewLevel;
    }

    public class BattleResult
    {
        public string EncounterName;
        public bool Victory;
        public bool Timeout;
        public bool Flawless;
        public int Rounds;
        public int EnergySpent;
        public ResourceCost RewardEarned;
        public int XpPool;
        // Leaderboards (2026-11-24): Robot Lair Damage for this
        // fight — damage actually dealt to the boss / his drones,
        // the level fought, and the points banked from them.
        public int BossDamageDealt;
        public int DroneDamageDealt;
        public int BossLevelFought;
        public int LeaderboardPoints;
        // Hero gear (2026-11-28): the piece this fight dropped,
        // if any — already in the inventory when the result is
        // built; the report builders add its line.
        public GearPiece GearDrop;
        // Energy economy (2026-11-28): the win refund credited
        // to the reserve (camps 25% of cost, boss 30%); 0 on a
        // loss. The report builders add its line.
        public int EnergyRefund;
        public List<string> CasualtyNames = new List<string>();
        // Fallen heroes are listed separately (2026-11-10): heroes
        // recover instantly after the fight and are never injured, so
        // they are not Hospital casualties like regular troops.
        public List<string> HeroCasualtyNames = new List<string>();
        public List<XpGain> XpGains = new List<XpGain>();
        // Fight guide (2026-12-08, Patrick): the round-by-round
        // health lines for the chart (copied from the outcome),
        // a one-or-two-sentence verdict, and — on a defeat — the
        // "what would win" recipes computed by AttachGuide.
        public List<int> PlayerHealthByRound;
        public List<int> EnemyHealthByRound;
        public string GuideVerdict = "";
        public List<string> GuideLines = new List<string>();

        /// <summary>Report lines (2026-12-08, Patrick): a casualty
        /// list names every fallen unit, so a big army's report
        /// repeats one name dozens of times. The grouped form keeps
        /// first-appearance order and collapses duplicates into
        /// "Name \u00d7N" (a single entry stays bare).</summary>
        public static string SummarizeNames(List<string> names)
        {
            var order = new List<string>();
            var counts = new List<int>();
            foreach (var name in names)
            {
                int idx = order.IndexOf(name);
                if (idx < 0) { order.Add(name); counts.Add(1); }
                else counts[idx]++;
            }
            var parts = new List<string>();
            for (int i = 0; i < order.Count; i++)
                parts.Add(counts[i] > 1 ? $"{order[i]} \u00d7{counts[i]}" : order[i]);
            return string.Join(", ", parts);
        }
    }

    /// <summary>Expedition rules only: tier gates, squad size, energy
    /// spending, and applying a combat outcome (rewards, XP, level-ups,
    /// casualties). Energy is spent at expedition start and is not
    /// refunded on defeat (GDD §6, provisional). Rewards are paid only
    /// on victory; timeout survivors get half XP, all-dead defeats
    /// get no XP. This service owns no UI.</summary>
    public class ExpeditionService
    {
        // Heroes gain XP at half rate (2026-11-10): a solo hero takes
        // the whole boss XP pool (1000, +25% flawless = 1250), which
        // levelled Reyes Lv 1 -> Lv 10 in a few fights. At 0.5x a solo
        // flawless win gives ~625 XP, so Lv 10 takes ~12 boss wins —
        // a real progression, not a few fights. Regular units are
        // unaffected (their squads split the pool 8 ways anyway).
        public const float HeroXpRate = 0.5f;

        /// <summary>Raised when a non-boss fight (a camp)
        /// resolves, with the finished result. The onboarding
        /// tour listens for its guided camp's outcome
        /// (2026-11-29).</summary>
        public static event System.Action<BattleResult> OnCampFightResolved;

        private readonly GameState _state;
        private readonly EconomyService _economy;
        private readonly EnergyService _energy;
        private readonly BalanceData _balance;
        private readonly List<UnitDefinition> _units;
        private readonly ResearchService _research;
        private readonly GearService _gear;

        public ExpeditionService(GameState state, EconomyService economy, EnergyService energy,
            BalanceData balance, List<UnitDefinition> units, ResearchService research = null,
            GearService gear = null)
        {
            _state = state;
            _economy = economy;
            _energy = energy;
            _balance = balance;
            _units = units;
            _research = research;
            _gear = gear;
        }

        /// <summary>allowLockedTier (2026-11-09): map excursions let the
        /// player attack a camp above their Nexus — the fight proceeds
        /// and (almost certainly) fails, with a warning shown first.
        /// The Expeditions menu keeps the gate (false). Enemy scaling
        /// clamps to 1.0 below the gate, so the fight is at base stats.</summary>
        public ExpeditionStatus CheckExpedition(EncounterDefinition encounter, int squadSize, out string reason, bool allowLockedTier = false)
        {
            reason = "";
            if (!allowLockedTier && _state.NexusLevel < encounter.RequiredNexusLevel)
            {
                reason = $"Unlocks at Command Nexus level {encounter.RequiredNexusLevel} (currently {_state.NexusLevel}).";
                return ExpeditionStatus.TierLocked;
            }
            if (squadSize == 0)
            {
                reason = "Select at least one unit for your squad.";
                return ExpeditionStatus.EmptySquad;
            }
            // Squad cap (2026-11-16): the Nexus-driven army size
            // (GameState.ArmySlotCap: 20/40/80/160), not the old
            // fixed 8 — standing armies field their whole roster.
            if (squadSize > _state.ArmySlotCap)
            {
                reason = $"Squad is capped at {_state.ArmySlotCap} units.";
                return ExpeditionStatus.SquadTooLarge;
            }
            if (_state.TotalEnergy < encounter.EnergyCost)
            {
                reason = $"Not enough energy ({_state.TotalEnergy} / {encounter.EnergyCost}).";
                return ExpeditionStatus.InsufficientEnergy;
            }
            reason = "Ready to launch.";
            return ExpeditionStatus.CanStart;
        }

        /// <summary>squadArmyIndices are positions in State.Army, in the
        /// order the player chose them. Returns false without spending
        /// energy or changing the army if the expedition cannot start.
        /// allowLockedTier: map excursions only — see CheckExpedition.</summary>
        public bool TryStart(EncounterDefinition encounter, List<int> squadArmyIndices,
            out BattleResult result, out string reason, bool allowLockedTier = false)
        {
            result = null;
            var status = CheckExpedition(encounter, squadArmyIndices.Count, out reason, allowLockedTier);
            if (status != ExpeditionStatus.CanStart) return false;

            var squad = new List<SquadCombatant>();
            for (int i = 0; i < squadArmyIndices.Count; i++)
            {
                int armyIndex = squadArmyIndices[i];
                if (armyIndex < 0 || armyIndex >= _state.Army.Count) continue;
                var owned = _state.Army[armyIndex];
                var def = _units.Find(u => u.Id == owned.Id);
                if (def == null) continue;
                squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = i });
            }
            if (squad.Count == 0)
            {
                reason = "Select at least one unit for your squad.";
                return false;
            }
            if (!ResolveFight(encounter, squad, out result, out var outcome, out reason)) return false;

            // Hospital (2026-11-09): casualties are INJURED, not dead.
            // Move the fallen units from the Army to the Injured list
            // (highest army index first so earlier indices stay valid
            // while moving). They keep their level and XP and cannot
            // fight until healed in the Hospital (HospitalService).
            // Future: a permadeath encounter type (e.g. attacking a
            // base) will remove its casualties permanently instead —
            // that branch goes here, gated on an encounter flag.
            var deadArmyIndices = new List<int>();
            foreach (int deadIndex in outcome.DeadSquadIndices)
            {
                deadArmyIndices.Add(squadArmyIndices[deadIndex]);
            }
            deadArmyIndices.Sort((a, b) => b.CompareTo(a));
            foreach (int armyIndex in deadArmyIndices)
            {
                if (armyIndex >= 0 && armyIndex < _state.Army.Count)
                {
                    _state.Injured.Add(_state.Army[armyIndex]);
                    _state.Army.RemoveAt(armyIndex);
                }
            }

            reason = outcome.Victory ? "Victory!" : (outcome.Timeout ? "Defeat — 20-round timeout." : "Defeat.");
            return true;
        }

        /// <summary>Hero boss fight (2026-11-10): same fight as TryStart,
        /// but the squad is heroes (positions in State.Heroes, 1-3) and
        /// the encounter is the boss. Fallen heroes RECOVER INSTANTLY
        /// after the fight (Patrick 2026-11-10): they stay in
        /// State.Heroes, are never injured and never go to the Hospital
        /// — healing applies to troops only. A fallen hero's cost is
        /// the lost fight and the missed XP (XP splits among survivors).
        /// allowLockedTier: the lair view lets the player attack above
        /// their Nexus, like a map camp — the fight proceeds and
        /// (almost certainly) fails, with a warning shown first.</summary>
        public bool TryStartHeroes(EncounterDefinition encounter, List<int> squadHeroIndices,
            out BattleResult result, out string reason, bool allowLockedTier = false)
        {
            result = null;
            var status = CheckExpedition(encounter, squadHeroIndices.Count, out reason, allowLockedTier);
            if (status != ExpeditionStatus.CanStart) return false;

            var squad = new List<SquadCombatant>();
            for (int i = 0; i < squadHeroIndices.Count; i++)
            {
                int heroIndex = squadHeroIndices[i];
                if (_state.Heroes == null || heroIndex < 0 || heroIndex >= _state.Heroes.Count) continue;
                var owned = _state.Heroes[heroIndex];
                var def = _units.Find(u => u.Id == owned.Id);
                if (def == null) continue;
                squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = i });
            }
            if (squad.Count == 0)
            {
                reason = "Select at least one hero for the fight.";
                return false;
            }
            if (!ResolveFight(encounter, squad, out result, out var outcome, out reason)) return false;

            // Heroes recover instantly (Patrick 2026-11-10): fallen
            // heroes stay in State.Heroes — no Injured move, no Hospital.
            // They keep their level and XP (and gained none from this
            // fight: XP splits among survivors only).

            reason = outcome.Victory ? "Victory!" : (outcome.Timeout ? "Defeat — 20-round timeout." : "Defeat.");
            return true;
        }

        /// <summary>Mixed map squad (2026-11-10): heroes go along with
        /// the army when attacking enemy camps on the map, and gain XP
        /// from those fights. squadArmyIndices are positions in
        /// State.Army, squadHeroIndices positions in State.Heroes; the
        /// COMBINED squad is capped at the Nexus-driven army size
        /// (GameState.ArmySlotCap). Fallen army
        /// units move Army -> Injured; fallen heroes recover instantly
        /// and stay in Heroes (healing applies to troops only).
        /// Same combat, energy and reward as TryStart.</summary>
        public bool TryStartMixed(EncounterDefinition encounter, List<int> squadArmyIndices, List<int> squadHeroIndices,
            out BattleResult result, out string reason, bool allowLockedTier = false)
        {
            result = null;
            int total = (squadArmyIndices != null ? squadArmyIndices.Count : 0)
                + (squadHeroIndices != null ? squadHeroIndices.Count : 0);
            var status = CheckExpedition(encounter, total, out reason, allowLockedTier);
            if (status != ExpeditionStatus.CanStart) return false;

            var squad = new List<SquadCombatant>();
            int squadIndex = 0;
            int armyInSquad = 0;
            if (squadArmyIndices != null)
            {
                for (int i = 0; i < squadArmyIndices.Count; i++)
                {
                    int armyIndex = squadArmyIndices[i];
                    if (armyIndex < 0 || armyIndex >= _state.Army.Count) continue;
                    var owned = _state.Army[armyIndex];
                    var def = _units.Find(u => u.Id == owned.Id);
                    if (def == null) continue;
                    squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = squadIndex++ });
                    armyInSquad++;
                }
            }
            if (squadHeroIndices != null)
            {
                for (int i = 0; i < squadHeroIndices.Count; i++)
                {
                    int heroIndex = squadHeroIndices[i];
                    if (_state.Heroes == null || heroIndex < 0 || heroIndex >= _state.Heroes.Count) continue;
                    var owned = _state.Heroes[heroIndex];
                    var def = _units.Find(u => u.Id == owned.Id);
                    if (def == null) continue;
                    squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = squadIndex++ });
                }
            }
            if (squad.Count == 0)
            {
                reason = "Select at least one unit or hero for your squad.";
                return false;
            }
            if (!ResolveFight(encounter, squad, out result, out var outcome, out reason)) return false;

            // Troop casualties are INJURED, not dead (Hospital): army
            // units move Army -> Injured. Fallen HEROES recover
            // instantly and stay in Heroes (Patrick 2026-11-10 —
            // healing applies to troops only), so only the army dead
            // are mapped and moved here, highest-first so earlier
            // indices stay valid.
            var deadArmyIndices = new List<int>();
            foreach (int deadIndex in outcome.DeadSquadIndices)
            {
                if (deadIndex < armyInSquad) deadArmyIndices.Add(squadArmyIndices[deadIndex]);
            }
            deadArmyIndices.Sort((a, b) => b.CompareTo(a));
            foreach (int armyIndex in deadArmyIndices)
            {
                if (armyIndex >= 0 && armyIndex < _state.Army.Count)
                {
                    _state.Injured.Add(_state.Army[armyIndex]);
                    _state.Army.RemoveAt(armyIndex);
                }
            }

            reason = outcome.Victory ? "Victory!" : (outcome.Timeout ? "Defeat — 20-round timeout." : "Defeat.");
            return true;
        }

        /// <summary>Shared fight resolution (2026-11-10): spend energy,
        /// resolve combat, build the result, apply XP to survivors and
        /// the victory reward. TryStart (army) and TryStartHeroes
        /// (heroes) both call this; each moves its own casualties after.
        /// Returns false without spending energy if energy is short.</summary>
        /// <summary>Dry-run a camp fight (2026-11-16): builds the
        /// same squad the real fight would use (troops, then
        /// heroes) and resolves the exact combat — CombatService
        /// is deterministic and state-free — without spending
        /// energy or applying any result. Powers the map panel's
        /// defeat warning, so what the warning predicts is what
        /// the fight will do.</summary>
        public bool PredictVictory(EncounterDefinition encounter, List<OwnedUnit> troops, List<OwnedUnit> heroes)
        {
            if (encounter == null) return false;
            var squad = new List<SquadCombatant>();
            int squadIndex = 0;
            if (troops != null)
            {
                foreach (var owned in troops)
                {
                    if (owned == null) continue;
                    var def = _units.Find(u => u.Id == owned.Id);
                    if (def == null) continue;
                    squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = squadIndex++ });
                }
            }
            if (heroes != null)
            {
                foreach (var owned in heroes)
                {
                    if (owned == null) continue;
                    var def = _units.Find(u => u.Id == owned.Id);
                    if (def == null) continue;
                    squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = squadIndex++ });
                }
            }
            if (squad.Count == 0) return false;
            var outcome = CombatService.Resolve(squad, encounter, _state.NexusLevel, _research, _gear);
            return outcome != null && outcome.Victory;
        }

        private bool ResolveFight(EncounterDefinition encounter, List<SquadCombatant> squad,
            out BattleResult result, out CombatOutcome outcome, out string reason)
        {
            result = null;
            outcome = null;
            reason = "";
            if (!_energy.Spend(encounter.EnergyCost))
            {
                reason = $"Not enough energy ({_state.TotalEnergy} / {encounter.EnergyCost}).";
                return false;
            }

            // Phase 6: pass the player's Nexus level so enemies scale
            // above their gate (1.0 at the gate itself).
            // Research: pass research so class bonuses apply to players.
            outcome = CombatService.Resolve(squad, encounter, _state.NexusLevel, _research, _gear);

            result = new BattleResult
            {
                EncounterName = encounter.DisplayName,
                Victory = outcome.Victory,
                Timeout = outcome.Timeout,
                Rounds = outcome.Rounds,
                EnergySpent = encounter.EnergyCost
            };

            // Casualty names, in squad order, before any removal.
            // Heroes are tracked separately: they recover instantly
            // after the fight (never injured), troops go to the Hospital.
            foreach (int deadIndex in outcome.DeadSquadIndices)
            {
                if (squad[deadIndex].Definition.IsHero) result.HeroCasualtyNames.Add(squad[deadIndex].Definition.DisplayName);
                else result.CasualtyNames.Add(squad[deadIndex].Definition.DisplayName);
            }
            result.Flawless = outcome.Victory && outcome.DeadSquadIndices.Count == 0;

            // XP pool: full on victory (+flawless bonus if flawless),
            // half on a timeout defeat with survivors, none on an
            // all-dead defeat. Research (2026-11-01): Combat Training
            // multiplies the pool, Flawless Drills raises the flawless
            // bonus from its 25% base. No research means 1.25x / 1.0x
            // exactly as before.
            float xpMult = _research != null ? _research.XpMultiplier() : 1f;
            float flawlessBonus = _research != null ? _research.FlawlessBonus() : 0.25f;
            // Big armies (2026-11-16): the camp XP pool scales
            // with the army-size band, like the spawn counts —
            // otherwise 80 survivors would split the old pool and
            // levelling would crawl. The boss pool never scales.
            int xpPool = encounter.IsBoss
                ? encounter.XpPool
                : encounter.XpPool * GameState.ArmyBandFactor(_state.NexusLevel);
            int pool = 0;
            if (outcome.Victory)
            {
                pool = result.Flawless
                    ? (int)Math.Round(xpPool * (1f + flawlessBonus) * xpMult)
                    : (int)Math.Round(xpPool * xpMult);
            }
            else if (outcome.Timeout && outcome.SurvivingSquadIndices.Count > 0)
            {
                pool = (int)Math.Round(xpPool / 2f * xpMult);
            }
            result.XpPool = pool;

            // Apply XP to survivors, split equally (remainder to the
            // first survivor), with level-ups. At the unit level cap,
            // XP is retained but grants no further level.
            if (pool > 0 && outcome.SurvivingSquadIndices.Count > 0)
            {
                int share = pool / outcome.SurvivingSquadIndices.Count;
                int remainder = pool % outcome.SurvivingSquadIndices.Count;
                for (int i = 0; i < outcome.SurvivingSquadIndices.Count; i++)
                {
                    var member = squad[outcome.SurvivingSquadIndices[i]];
                    int gained = share + (i == 0 ? remainder : 0);
                    // Heroes level at half rate from BOSS fights only
                    // (HeroXpRate, IsBoss): a solo hero would otherwise
                    // take the whole 1000+ XP boss pool and rocket to
                    // Lv 10 in a few fights. Map camp fights (Tier 1-6)
                    // give full XP — that is the heroes' steady XP path
                    // now that they march with the army (2026-11-10).
                    if (member.Definition.IsHero && encounter.IsBoss)
                    {
                        gained = (int)Math.Round(gained * HeroXpRate);
                    }
                    int oldLevel = member.Unit.Level;
                    member.Unit.XP += gained;
                    while (member.Unit.Level < _balance.MaxUnitLevel
                        && member.Unit.XP >= UnitStats.XpToNextLevel(member.Unit.Level))
                    {
                        member.Unit.XP -= UnitStats.XpToNextLevel(member.Unit.Level);
                        member.Unit.Level++;
                    }
                    result.XpGains.Add(new XpGain
                    {
                        UnitName = member.Definition.DisplayName,
                        XpGained = gained,
                        OldLevel = oldLevel,
                        NewLevel = member.Unit.Level
                    });
                }
            }

            // Victory reward only. Report what actually landed after
            // the storage cap, not the table value, if the cap clipped it.
            // Research (2026-11-01): Salvage Protocols multiplies the
            // reward before the cap is applied.
            if (outcome.Victory)
            {
                float rewardMult = _research != null ? _research.RewardMultiplier() : 1f;
                var scaledReward = new ResourceCost(
                    (int)Math.Round(encounter.Reward.Biomass * rewardMult),
                    (int)Math.Round(encounter.Reward.Alloy * rewardMult),
                    (int)Math.Round(encounter.Reward.Helium3 * rewardMult));
                int beforeB = _state.Biomass, beforeA = _state.Alloy, beforeH = _state.Helium3;
                _economy.Earn(scaledReward);
                result.RewardEarned = new ResourceCost(
                    _state.Biomass - beforeB, _state.Alloy - beforeA, _state.Helium3 - beforeH);
            }

            // Gear trickle (2026-11-28): a camp victory can
            // drop a low-star piece (design doc §5 — the lair
            // stays the real source). Boss fights drop through
            // CompleteHeroesRealtime instead.
            if (outcome.Victory && !encounter.IsBoss && _gear != null && _gear.RollCampDrop())
            {
                result.GearDrop = _gear.AddToInventory(
                    _gear.Generate(GearService.CampDropStar(encounter.Tier)));
            }

            // Onboarding tour (2026-11-29): the guided camp
            // ALWAYS drops a 1-star Weapon — Beat 8b teaches
            // gear off this drop, and the 25% trickle cannot
            // carry a teaching beat (design doc §7 decision 9).
            if (outcome.Victory && !encounter.IsBoss && _gear != null
                && _state.TutorialStep == 8 && result.GearDrop == null)
            {
                result.GearDrop = _gear.AddToInventory(
                    _gear.GenerateForSlot(GearSlot.Weapon, 1));
            }

            // Energy refund (2026-11-28): a win credits part of
            // the fight's cost to the RESERVE — camps 25%, the
            // instant boss path 30% (the arena paths credit in
            // CompleteHeroesRealtime). Losses pay nothing.
            if (outcome.Victory)
            {
                int pct = encounter.IsBoss ? 30 : 25;
                result.EnergyRefund = (encounter.EnergyCost * pct + 50) / 100;
                _energy.AddReserve(result.EnergyRefund);
            }

            if (!encounter.IsBoss)
            {
                result.PlayerHealthByRound = outcome.PlayerHealthByRound;
                result.EnemyHealthByRound = outcome.EnemyHealthByRound;
                AttachGuide(result, squad, encounter);
                OnCampFightResolved?.Invoke(result);
            }

            return true;
        }

        // ---- Fight guide (2026-12-08, Patrick) ----
        // Every camp report ends with a verdict on the fight;
        // a defeat also gets "what would win" recipes, found by
        // re-running the real combat rules on nearby versions
        // of the squad that fought (levelled up, reinforced, or
        // replaced by the counter class at the camp's own tier).
        // Boss fights are excluded — ResolveFight's hook only
        // runs this for camps.
        private void AttachGuide(BattleResult result, List<SquadCombatant> squad, EncounterDefinition encounter)
        {
            var p = result.PlayerHealthByRound;
            var e = result.EnemyHealthByRound;
            if (p == null || e == null || p.Count == 0 || e.Count == 0 || p[0] <= 0 || e[0] <= 0) return;
            int pPct = 100 * p[p.Count - 1] / p[0];
            int ePct = 100 * e[e.Count - 1] / e[0];
            if (result.Victory)
            {
                result.GuideVerdict = pPct >= 75
                    ? "Comfortable win \u2014 your army's health held while theirs collapsed."
                    : pPct >= 40
                        ? "A solid win \u2014 both sides bled, yours slower."
                        : "A costly win \u2014 the camp is yours, but the Hospital does the rest.";
                return;
            }
            var enemyClass = DominantEnemyClass(encounter);
            var playerClass = DominantPlayerClass(squad);
            if (result.Timeout)
            {
                result.GuideVerdict = $"Out of time: after 20 rounds they held {ePct}% of their health to your {pPct}%. "
                    + "This is a damage problem \u2014 more attack (levels, or the counter class) ends it.";
            }
            else if (result.Rounds <= 5 && ePct >= 70)
            {
                result.GuideVerdict = $"Overwhelmed: your army fell in {result.Rounds} {(result.Rounds == 1 ? "round" : "rounds")} while the {encounter.DisplayName} "
                    + $"kept {ePct}% of its health ({p[0]:N0} vs {e[0]:N0} total).";
                if (enemyClass != UnitClass.Support && playerClass != UnitClass.Support
                    && CombatService.CounterMultiplier(enemyClass, playerClass) >= 1.5f)
                    result.GuideVerdict += $" Their {enemyClass} also counter your {playerClass} \u2014 the matchup was against you.";
            }
            else
            {
                result.GuideVerdict = $"Ground down in {result.Rounds} {(result.Rounds == 1 ? "round" : "rounds")} \u2014 they finished with {ePct}% health. "
                    + "Levels or numbers close this gap.";
            }

            // Recipe 1: the same squad, levelled.
            int cap = _balance != null ? _balance.MaxUnitLevel : 20;
            int firstWin = -1, firstRounds = 0, firstAlive = 0, comfyWin = -1, comfyAlive = 0;
            for (int bonus = 1; bonus <= 12; bonus++)
            {
                bool capped = false;
                foreach (var c in squad) if (c.Unit.Level + bonus > cap) capped = true;
                if (capped) break;
                var o = CombatService.Resolve(CloneSquad(squad, bonus, null, 0), encounter, _state.NexusLevel, _research, _gear);
                if (o == null || !o.Victory) continue;
                if (firstWin < 0) { firstWin = bonus; firstRounds = o.Rounds; firstAlive = o.SurvivingSquadIndices.Count; }
                if (o.SurvivingSquadIndices.Count * 5 >= squad.Count * 3) { comfyWin = bonus; comfyAlive = o.SurvivingSquadIndices.Count; break; }
            }
            if (firstWin > 0)
            {
                result.GuideLines.Add(comfyWin > firstWin
                    ? $"Level the army you have: +{firstWin} level(s) on every unit wins ({firstAlive} of {squad.Count} standing); +{comfyWin} wins comfortably ({comfyAlive} of {squad.Count})."
                    : $"Level the army you have: +{firstWin} level(s) on every unit wins in {firstRounds} rounds ({firstAlive} of {squad.Count} standing).");
            }

            // Recipe 2: the counter class at the camp's own tier.
            var counter = CounterClassOf(enemyClass);
            if (counter != UnitClass.Support && encounter.Tier >= 2
                && RecruitmentService.RequiredBarracksLevel(encounter.Tier) <= _state.NexusLevel)
            {
                UnitDefinition pick = null;
                foreach (var u in _units)
                    if (u != null && !u.IsHero && u.Class == counter && u.Tier == encounter.Tier) { pick = u; break; }
                if (pick != null)
                {
                    int n = Math.Min(squad.Count, GameState.ArmySlotCapForNexus(_state.NexusLevel));
                    for (int lvl = 1; lvl <= 12; lvl++)
                    {
                        var hypo = new List<SquadCombatant>();
                        for (int i = 0; i < n; i++)
                            hypo.Add(new SquadCombatant { Unit = new OwnedUnit { Id = pick.Id, Level = lvl }, Definition = pick, SquadIndex = i });
                        var o = CombatService.Resolve(hypo, encounter, _state.NexusLevel, _research, _gear);
                        if (o != null && o.Victory)
                        {
                            result.GuideLines.Add(lvl <= 1
                                ? $"Tier up: {n}\u00d7 {pick.DisplayName} (Tier {pick.Tier} {pick.Class} \u2014 {BuildingName(pick.BarracksBuilding)} {RecruitmentService.RequiredBarracksLevel(pick.Tier)}) wins even at level 1."
                                : $"Tier up: {n}\u00d7 {pick.DisplayName} (Tier {pick.Tier} {pick.Class} \u2014 {BuildingName(pick.BarracksBuilding)} {RecruitmentService.RequiredBarracksLevel(pick.Tier)}) wins at level {lvl}.");
                            break;
                        }
                    }
                }
            }

            // Recipe 3: more of the squad's most common troop.
            UnitDefinition common = null;
            int commonCount = 0;
            var tally = new Dictionary<UnitId, int>();
            foreach (var c in squad)
            {
                if (c.Definition == null || c.Definition.IsHero) continue;
                tally.TryGetValue(c.Definition.Id, out int n0);
                tally[c.Definition.Id] = n0 + 1;
                if (n0 + 1 > commonCount) { commonCount = n0 + 1; common = c.Definition; }
            }
            if (common != null)
            {
                int slotCap = GameState.ArmySlotCapForNexus(_state.NexusLevel);
                foreach (float frac in new[] { 0.25f, 0.5f, 1.0f })
                {
                    int extra = Math.Max(1, (int)Math.Round(squad.Count * frac));
                    if (squad.Count + extra > slotCap) extra = slotCap - squad.Count;
                    if (extra <= 0) break;
                    var o = CombatService.Resolve(CloneSquad(squad, 0, common, extra), encounter, _state.NexusLevel, _research, _gear);
                    if (o != null && o.Victory)
                    {
                        result.GuideLines.Add($"More numbers: add {extra}\u00d7 {common.DisplayName} \u2014 {squad.Count + extra} units wins in {o.Rounds} rounds.");
                        break;
                    }
                }
            }

            if (result.GuideLines.Count == 0)
                result.GuideLines.Add("No quick fix \u2014 this camp outclasses your current roster. Farm the tier below, grow, and come back.");
        }

        private static List<SquadCombatant> CloneSquad(List<SquadCombatant> squad, int levelBonus, UnitDefinition extraDef, int extraCount)
        {
            var clone = new List<SquadCombatant>();
            foreach (var c in squad)
            {
                clone.Add(new SquadCombatant
                {
                    Unit = new OwnedUnit { Id = c.Unit.Id, Level = c.Unit.Level + levelBonus, XP = c.Unit.XP, Serial = c.Unit.Serial },
                    Definition = c.Definition,
                    SquadIndex = c.SquadIndex
                });
            }
            if (extraDef != null)
            {
                int lvl = 1;
                foreach (var c in squad) if (c.Definition == extraDef) { lvl = c.Unit.Level; break; }
                for (int i = 0; i < extraCount; i++)
                    clone.Add(new SquadCombatant { Unit = new OwnedUnit { Id = extraDef.Id, Level = lvl }, Definition = extraDef, SquadIndex = clone.Count });
            }
            return clone;
        }

        private static UnitClass DominantEnemyClass(EncounterDefinition encounter)
        {
            var best = UnitClass.Infantry;
            int bestCount = -1;
            if (encounter.Spawns != null)
                foreach (var sp in encounter.Spawns)
                    if (sp.Count > bestCount) { bestCount = sp.Count; best = sp.Class; }
            return best;
        }

        private static UnitClass DominantPlayerClass(List<SquadCombatant> squad)
        {
            var counts = new Dictionary<UnitClass, int>();
            var best = UnitClass.Infantry;
            int bestCount = -1;
            foreach (var c in squad)
            {
                if (c.Definition == null) continue;
                counts.TryGetValue(c.Definition.Class, out int n0);
                counts[c.Definition.Class] = n0 + 1;
                if (n0 + 1 > bestCount) { bestCount = n0 + 1; best = c.Definition.Class; }
            }
            return best;
        }

        private static UnitClass CounterClassOf(UnitClass cls)
        {
            // The class that beats cls on the counter wheel.
            switch (cls)
            {
                case UnitClass.Infantry: return UnitClass.Ranged;
                case UnitClass.Ranged: return UnitClass.Mechanized;
                case UnitClass.Mechanized: return UnitClass.Infantry;
                default: return UnitClass.Support;
            }
        }

        private static string BuildingName(BuildingId id)
        {
            switch (id)
            {
                case BuildingId.MarineFoundry: return "Marine Foundry";
                case BuildingId.NovaArsenal: return "Nova Arsenal";
                case BuildingId.AegisMotorPool: return "Aegis Motor Pool";
                default: return "barracks";
            }
        }

        /// <summary>Real-time boss fight, start (2026-11-10): the
        /// A.R.E.S.-09 fight in the lair resolves in real time via
        /// AresBossController instead of CombatService, but the
        /// economy around it is identical to TryStartHeroes — same
        /// gate checks, energy spent up front (never refunded on
        /// defeat) — and CompleteHeroesRealtime applies the same XP
        /// pool / reward rules afterwards. Squad is heroes only
        /// (positions in State.Heroes, 1-3); the returned
        /// SquadCombatants carry the OwnedUnit + definition the
        /// real-time combatants are built from.</summary>
        public bool TryStartHeroesRealtime(EncounterDefinition encounter, List<int> squadHeroIndices,
            out List<SquadCombatant> squad, out string reason, bool allowLockedTier = false)
        {
            squad = null;
            var status = CheckExpedition(encounter, squadHeroIndices.Count, out reason, allowLockedTier);
            if (status != ExpeditionStatus.CanStart) return false;

            squad = new List<SquadCombatant>();
            for (int i = 0; i < squadHeroIndices.Count; i++)
            {
                int heroIndex = squadHeroIndices[i];
                if (_state.Heroes == null || heroIndex < 0 || heroIndex >= _state.Heroes.Count) continue;
                var owned = _state.Heroes[heroIndex];
                var def = _units.Find(u => u.Id == owned.Id);
                if (def == null) continue;
                squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = i });
            }
            if (squad.Count == 0)
            {
                reason = "Select at least one hero for the fight.";
                squad = null;
                return false;
            }
            if (!_energy.Spend(encounter.EnergyCost))
            {
                reason = $"Not enough energy ({_state.TotalEnergy} / {encounter.EnergyCost}).";
                squad = null;
                return false;
            }
            reason = "Fight started.";
            return true;
        }

        /// <summary>Real-time boss fight, completion (2026-11-10):
        /// applies the outcome of an AresBossController fight with
        /// the same rules as ResolveFight's second half — victory
        /// reward (research multiplier, storage-cap aware), XP pool
        /// split among survivors at the hero boss rate (boss
        /// encounters are Tier 4), flawless = victory with no fallen
        /// hero. Fallen heroes recover instantly: they stay in
        /// State.Heroes and never go to the Hospital (healing is
        /// troops only). fallenSquadIndices are SquadIndex values
        /// within the squad from TryStartHeroesRealtime;
        /// fightSeconds is carried in the result's Rounds field
        /// (the lair view formats it as the fight time).</summary>
        public BattleResult CompleteHeroesRealtime(EncounterDefinition encounter, List<SquadCombatant> squad,
            List<int> fallenSquadIndices, bool victory, int fightSeconds, bool timeout = false, int bossLevel = 0)
        {
            var result = new BattleResult
            {
                EncounterName = encounter.DisplayName,
                Victory = victory,
                Timeout = timeout,
                Rounds = fightSeconds,
                EnergySpent = encounter.EnergyCost
            };
            var fallen = new HashSet<int>(fallenSquadIndices ?? new List<int>());
            foreach (int idx in fallen)
            {
                if (idx >= 0 && idx < squad.Count)
                    result.HeroCasualtyNames.Add(squad[idx].Definition.DisplayName);
            }
            result.Flawless = victory && fallen.Count == 0;

            // XP pool: full on victory (+flawless bonus), none on
            // defeat (a real-time defeat means the whole squad fell,
            // so there are no survivors to pay out anyway).
            float xpMult = _research != null ? _research.XpMultiplier() : 1f;
            float flawlessBonus = _research != null ? _research.FlawlessBonus() : 0.25f;
            int pool = 0;
            if (victory)
            {
                pool = result.Flawless
                    ? (int)Math.Round(encounter.XpPool * (1f + flawlessBonus) * xpMult)
                    : (int)Math.Round(encounter.XpPool * xpMult);
            }
            result.XpPool = pool;

            var survivors = new List<SquadCombatant>();
            for (int i = 0; i < squad.Count; i++)
            {
                if (!fallen.Contains(squad[i].SquadIndex)) survivors.Add(squad[i]);
            }
            if (pool > 0 && survivors.Count > 0)
            {
                int share = pool / survivors.Count;
                int remainder = pool % survivors.Count;
                for (int i = 0; i < survivors.Count; i++)
                {
                    var member = survivors[i];
                    int gained = share + (i == 0 ? remainder : 0);
                    // Heroes level at half rate from boss fights
                    // (HeroXpRate — see ResolveFight).
                    if (member.Definition.IsHero && encounter.IsBoss)
                    {
                        gained = (int)Math.Round(gained * HeroXpRate);
                    }
                    int oldLevel = member.Unit.Level;
                    member.Unit.XP += gained;
                    while (member.Unit.Level < _balance.MaxUnitLevel
                        && member.Unit.XP >= UnitStats.XpToNextLevel(member.Unit.Level))
                    {
                        member.Unit.XP -= UnitStats.XpToNextLevel(member.Unit.Level);
                        member.Unit.Level++;
                    }
                    result.XpGains.Add(new XpGain
                    {
                        UnitName = member.Definition.DisplayName,
                        XpGained = gained,
                        OldLevel = oldLevel,
                        NewLevel = member.Unit.Level
                    });
                }
            }

            // Victory reward only, reported after the storage cap.
            if (victory)
            {
                float rewardMult = _research != null ? _research.RewardMultiplier() : 1f;
                var scaledReward = new ResourceCost(
                    (int)Math.Round(encounter.Reward.Biomass * rewardMult),
                    (int)Math.Round(encounter.Reward.Alloy * rewardMult),
                    (int)Math.Round(encounter.Reward.Helium3 * rewardMult));
                int beforeB = _state.Biomass, beforeA = _state.Alloy, beforeH = _state.Helium3;
                _economy.Earn(scaledReward);
                result.RewardEarned = new ResourceCost(
                    _state.Biomass - beforeB, _state.Alloy - beforeA, _state.Helium3 - beforeH);

                // Gear drop (2026-11-28): one piece per lair
                // victory, star band by the ladder level fought
                // (design doc §5). Defeats drop nothing.
                if (encounter.IsBoss && _gear != null && bossLevel > 0)
                {
                    result.GearDrop = _gear.AddToInventory(
                        _gear.Generate(_gear.RollLairDropStar(bossLevel)));
                }

                // Energy refund (2026-11-28): a boss win
                // credits 30% of the fight's cost to the
                // RESERVE. Losses/timeouts/surrenders pay
                // nothing (this block is victory-only).
                if (encounter.IsBoss)
                {
                    result.EnergyRefund = (encounter.EnergyCost * 30 + 50) / 100;
                    _energy.AddReserve(result.EnergyRefund);
                }
            }
            return result;
        }

        /// <summary>Turn-based boss fight, start (2026-11-10): the
        /// arena fight now resolves interactively round by round
        /// (TurnBasedBossFight) instead of in real time. The economy
        /// around it is identical to the real-time path — same gate
        /// checks, energy spent up front (never refunded on
        /// defeat) — so the start is the same call.</summary>
        public bool TryStartHeroesTurnBased(EncounterDefinition encounter, List<int> squadHeroIndices,
            out List<SquadCombatant> squad, out string reason, bool allowLockedTier = false)
        {
            return TryStartHeroesRealtime(encounter, squadHeroIndices, out squad, out reason, allowLockedTier);
        }

        /// <summary>Replay squad build (2026-12-09): the same
        /// squad assembly as a fight start, but with no gate
        /// checks and no energy spend — a replay re-runs a
        /// fight that was already paid for, so nothing about
        /// the player's current state may block it.</summary>
        public bool TryBuildHeroSquadForReplay(List<int> squadHeroIndices,
            out List<SquadCombatant> squad, out string reason)
        {
            squad = new List<SquadCombatant>();
            if (squadHeroIndices != null)
            {
                for (int i = 0; i < squadHeroIndices.Count; i++)
                {
                    int heroIndex = squadHeroIndices[i];
                    if (_state.Heroes == null || heroIndex < 0 || heroIndex >= _state.Heroes.Count) continue;
                    var owned = _state.Heroes[heroIndex];
                    var def = _units.Find(u => u.Id == owned.Id);
                    if (def == null) continue;
                    squad.Add(new SquadCombatant { Unit = owned, Definition = def, SquadIndex = i });
                }
            }
            if (squad.Count == 0)
            {
                reason = "The replay team is no longer available.";
                squad = null;
                return false;
            }
            reason = "Replay started.";
            return true;
        }

        /// <summary>Turn-based boss fight, completion: the same XP
        /// pool / reward / ladder rules as the real-time path (hero
        /// boss rate, flawless bonus, fallen heroes recover
        /// instantly); the result's Rounds field carries the rounds
        /// fought, and a 20-round timeout reports as a timeout
        /// defeat.</summary>
        public BattleResult CompleteHeroesTurnBased(EncounterDefinition encounter, List<SquadCombatant> squad,
            List<int> fallenSquadIndices, bool victory, int rounds, bool timeout, int bossLevel = 0)
        {
            return CompleteHeroesRealtime(encounter, squad, fallenSquadIndices, victory, rounds, timeout, bossLevel);
        }
    }
}
