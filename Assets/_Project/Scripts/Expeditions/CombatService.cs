using System;
using System.Collections.Generic;
using LunarDominion.Core;
using LunarDominion.Gear;
using LunarDominion.Research;
using LunarDominion.Units;

namespace LunarDominion.Expeditions
{
    /// <summary>Input for one player combatant: an owned unit, with its
    /// position in the squad so results map back to the right unit.</summary>
    public class SquadCombatant
    {
        public OwnedUnit Unit;
        public UnitDefinition Definition;
        public int SquadIndex;
    }

    public class CombatOutcome
    {
        public bool Victory;
        public bool Timeout;
        public int Rounds;
        // SquadIndex values of player units killed in this battle.
        public List<int> DeadSquadIndices = new List<int>();
        // SquadIndex values of player units still alive at the end.
        public List<int> SurvivingSquadIndices = new List<int>();
        // Fight graph (2026-12-08): total health of each side,
        // index 0 = before round 1, then one entry per round —
        // the defeat/victory guide charts these two lines.
        public List<int> PlayerHealthByRound = new List<int>();
        public List<int> EnemyHealthByRound = new List<int>();
    }

    /// <summary>Auto-resolved combat only (GDD §6, C8): no UI, no state
    /// changes here — it reports an outcome and ExpeditionService
    /// applies rewards, XP, and casualties. Enemies are level 1 in
    /// this prototype: the GDD tables give no enemy level, so the
    /// level modifier is computed against 1 for both sides' enemies.
    /// Phase 6: enemy stats scale with Nexus level above the
    /// encounter's gate, so lower tiers stay challenging as the
    /// player grows. At the gate itself the scale is 1.0, so every
    /// Play-verified gate battle is unchanged.</summary>
    public static class CombatService
    {
        private class Fighter
        {
            public string Name;
            public UnitClass Class;
            public int Level;
            public int Attack;
            public int Defense;
            public int Health;
            public int SquadIndex = -1;
            public bool IsPlayer;
            public bool Alive => Health > 0;
        }

        public static float CounterMultiplier(UnitClass attacker, UnitClass defender)
        {
            // Ranged beats Infantry, Infantry beats Mechanized,
            // Mechanized beats Ranged (GDD §5, C10).
            if (attacker == UnitClass.Ranged && defender == UnitClass.Infantry) return 1.5f;
            if (attacker == UnitClass.Infantry && defender == UnitClass.Mechanized) return 1.5f;
            if (attacker == UnitClass.Mechanized && defender == UnitClass.Ranged) return 1.5f;
            if (attacker == UnitClass.Infantry && defender == UnitClass.Ranged) return 0.75f;
            if (attacker == UnitClass.Mechanized && defender == UnitClass.Infantry) return 0.75f;
            if (attacker == UnitClass.Ranged && defender == UnitClass.Mechanized) return 0.75f;
            return 1.0f;
        }

        public static int Damage(int attack, int defense, UnitClass attackerClass, UnitClass defenderClass,
            int attackerLevel, int defenderLevel)
        {
            float levelModifier = 1f + 0.04f * (attackerLevel - defenderLevel);
            levelModifier = Math.Max(0.80f, Math.Min(1.25f, levelModifier));
            int damage = (int)Math.Round(attack * CounterMultiplier(attackerClass, defenderClass) * levelModifier - defense * 0.5f);
            return Math.Max(5, damage);
        }

        public static CombatOutcome Resolve(List<SquadCombatant> squad, EncounterDefinition encounter)
        {
            // Backwards-compatible entry point: scale as if at the gate.
            return Resolve(squad, encounter, encounter.RequiredNexusLevel);
        }

        /// <summary>Enemy scale for a Nexus level: 1.0 at the encounter's
        /// gate, +4% per Nexus level away from it in either direction.
        /// Above the gate this keeps lower tiers challenging as the
        /// player grows; below the gate (only reachable through the
        /// map excursion bypass, since the Expeditions menu blocks
        /// locked tiers) it makes the fight harder the further under
        /// the gate the player is, so a Tier 1 squad cannot beat a
        /// Tier 3 encounter. Applied to HP, Attack and Defense
        /// (rounded). Examples: Tier 1 at Nexus 8 = 1.28 (Spore
        /// Crawler 80 HP / 12 ATK / 5 DEF -> 102 / 15 / 6); Tier 2
        /// at Nexus 15 = 1.28; Tier 3 at Nexus 20 = 1.20; Tier 3 at
        /// Nexus 1 = 1.56. Rewards and XP pools are NOT scaled —
        /// only enemy stats.</summary>
        public static float EnemyScale(int nexusLevel, int requiredNexusLevel)
        {
            int distanceFromGate = Math.Abs(nexusLevel - requiredNexusLevel);
            return 1f + 0.04f * distanceFromGate;
        }

        public static CombatOutcome Resolve(List<SquadCombatant> squad, EncounterDefinition encounter, int nexusLevel)
        {
            return Resolve(squad, encounter, nexusLevel, null);
        }

        /// <summary>Research-aware entry point. Research bonuses multiply
        /// the unit's XP-scaled stats (Research proposal stacking rule),
        /// never replace them. Null research means no bonuses.</summary>
        public static CombatOutcome Resolve(List<SquadCombatant> squad, EncounterDefinition encounter, int nexusLevel,
            ResearchService research)
        {
            return Resolve(squad, encounter, nexusLevel, research, null);
        }

        /// <summary>Gear-aware entry point (2026-11-28): a hero
        /// combatant's stats additionally carry their equipped
        /// gear (Patrick: gear is effective everywhere a hero
        /// fights — camps included). Gear applies after the
        /// research multipliers, percentage first then flat
        /// (GearService.ApplyBonuses). Troops never wear gear.
        /// Null gear means no bonuses.</summary>
        public static CombatOutcome Resolve(List<SquadCombatant> squad, EncounterDefinition encounter, int nexusLevel,
            ResearchService research, GearService gear)
        {
            var players = new List<Fighter>();
            foreach (var member in squad)
            {
                int level = Math.Max(1, member.Unit.Level);
                float hpMult = 1f, atkMult = 1f, defMult = 1f;
                if (research != null) research.ClassMultipliers(member.Definition.Class, out hpMult, out atkMult, out defMult);
                int attack = (int)Math.Round(UnitStats.ScaledAttack(member.Definition, level) * atkMult);
                int defense = (int)Math.Round(UnitStats.ScaledDefense(member.Definition, level) * defMult);
                int health = (int)Math.Round(UnitStats.ScaledHealth(member.Definition, level) * hpMult);
                if (gear != null && member.Definition.IsHero)
                {
                    var bonuses = gear.TotalBonuses((int)member.Definition.Id);
                    GearService.ApplyBonuses(bonuses, ref health, ref attack, ref defense);
                }
                players.Add(new Fighter
                {
                    Name = member.Definition.DisplayName,
                    Class = member.Definition.Class,
                    Level = level,
                    Attack = attack,
                    Defense = defense,
                    Health = health,
                    SquadIndex = member.SquadIndex,
                    IsPlayer = true
                });
            }

            var enemies = new List<Fighter>();
            float scale = EnemyScale(nexusLevel, encounter.RequiredNexusLevel);
            // Camps: the stat scale is capped at x1.10 (2026-11-16) —
            // camp growth now comes from the band spawn counts below.
            // Uncapped, the two multiplied (a T3 camp at Nexus 21 was
            // x4 counts AND x1.24 stats, ~2.3x its tuning case, and
            // old camps would out-muscle fresh higher tiers). The
            // boss keeps the raw scale; its views cap their own.
            if (!encounter.IsBoss) scale = Math.Min(scale, 1.10f);
            // Big armies (2026-11-16): camp spawn counts scale
            // with the player's army-size band (x1/x2/x4/x8 by
            // Nexus) so a camp stays the same fight relative to a
            // 20-, 40-, 80- or 160-unit army. The boss never
            // scales — the lair is a fixed heroes-only ladder.
            int countFactor = encounter.IsBoss ? 1 : GameState.ArmyBandFactor(nexusLevel);
            foreach (var spawn in encounter.Spawns)
            {
                for (int i = 0; i < spawn.Count * countFactor; i++)
                {
                    enemies.Add(new Fighter
                    {
                        Name = spawn.DisplayName,
                        Class = spawn.Class,
                        Level = 1,
                        Attack = (int)Math.Round(spawn.Attack * scale),
                        Defense = (int)Math.Round(spawn.Defense * scale),
                        Health = (int)Math.Round(spawn.Health * scale),
                        IsPlayer = false
                    });
                }
            }

            var outcome = new CombatOutcome();
            RecordHealth(outcome, players, enemies);
            for (int round = 1; round <= 20; round++)
            {
                outcome.Rounds = round;
                // Player attacks first, each alive unit hitting the alive
                // enemy with the lowest current HP (GDD §6).
                foreach (var attacker in players)
                {
                    if (!attacker.Alive) continue;
                    var target = LowestHealth(enemies);
                    if (target == null) break;
                    target.Health -= Damage(attacker.Attack, target.Defense, attacker.Class, target.Class, attacker.Level, target.Level);
                }
                if (AllDead(enemies))
                {
                    RecordHealth(outcome, players, enemies);
                    outcome.Victory = true;
                    break;
                }
                foreach (var attacker in enemies)
                {
                    if (!attacker.Alive) continue;
                    var target = LowestHealth(players);
                    if (target == null) break;
                    target.Health -= Damage(attacker.Attack, target.Defense, attacker.Class, target.Class, attacker.Level, target.Level);
                }
                RecordHealth(outcome, players, enemies);
                if (AllDead(players)) break;
            }

            if (!outcome.Victory && !AllDead(players) && !AllDead(enemies))
            {
                outcome.Timeout = true;
            }
            foreach (var player in players)
            {
                if (player.Alive) outcome.SurvivingSquadIndices.Add(player.SquadIndex);
                else outcome.DeadSquadIndices.Add(player.SquadIndex);
            }
            return outcome;
        }

        private static void RecordHealth(CombatOutcome outcome, List<Fighter> players, List<Fighter> enemies)
        {
            int p = 0, e = 0;
            foreach (var f in players) if (f.Health > 0) p += f.Health;
            foreach (var f in enemies) if (f.Health > 0) e += f.Health;
            outcome.PlayerHealthByRound.Add(p);
            outcome.EnemyHealthByRound.Add(e);
        }

        private static Fighter LowestHealth(List<Fighter> fighters)
        {
            Fighter lowest = null;
            foreach (var fighter in fighters)
            {
                if (!fighter.Alive) continue;
                if (lowest == null || fighter.Health < lowest.Health) lowest = fighter;
            }
            return lowest;
        }

        private static bool AllDead(List<Fighter> fighters)
        {
            foreach (var fighter in fighters)
            {
                if (fighter.Alive) return false;
            }
            return true;
        }
    }
}
