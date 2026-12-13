using System;
using LunarDominion.Core;
using UnityEngine;

namespace LunarDominion.Boss
{
    /// <summary>Hero skills for the turn-based boss fight
    /// (2026-11-10 spec): each hero has three, all unlocked from
    /// the start, on round cooldowns — no mana in v1. Skills are a
    /// boss-fight system; map camp fights stay auto-resolved with
    /// basic attacks only.</summary>
    public enum HeroSkillId
    {
        Rally,
        Bulwark,
        PrecisionStrike,
        Deadeye,
        PiercingShot,
        SuppressingFire,
        AegisProtocol,
        GuardianTaunt,
        ArmorBreak,
        FieldTreatment,
        NanoWeave,
        VitalitySerum,
    }

    public class SkillDefinition
    {
        public HeroSkillId Id;
        public UnitId Hero;
        public string Name;
        public int Cooldown;

        /// <summary>True for damage skills: while drones are out
        /// the player picks a target (boss or drone) for them, like
        /// a basic attack. Buffs, debuffs and control skills always
        /// resolve on their fixed targets.</summary>
        public bool IsAttack;

        public string Blurb;
    }

    public static class SkillCatalog
    {
        // Slot order per hero is the button order in the lair's
        // turn panel (ForHero preserves this array's order).
        private static readonly SkillDefinition[] All =
        {
            // Commander Elena Reyes — Infantry: the commander.
            new SkillDefinition
            {
                Id = HeroSkillId.Rally, Hero = UnitId.HeroReyes, Name = "Rally",
                Cooldown = 4, IsAttack = false,
                Blurb = "All heroes +15% ATK for 3 rounds.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.Bulwark, Hero = UnitId.HeroReyes, Name = "Bulwark",
                Cooldown = 4, IsAttack = false,
                Blurb = "All heroes +30% DEF for 2 rounds.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.PrecisionStrike, Hero = UnitId.HeroReyes, Name = "Precision Strike",
                Cooldown = 3, IsAttack = true,
                Blurb = "One hit at 180% damage; the target's DEF counts half.",
            },
            // Sergeant Marcus Vega — Ranged: the damage dealer.
            new SkillDefinition
            {
                Id = HeroSkillId.Deadeye, Hero = UnitId.HeroVega, Name = "Deadeye",
                Cooldown = 4, IsAttack = false,
                Blurb = "Vega's next 2 attacks deal x1.5 damage.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.PiercingShot, Hero = UnitId.HeroVega, Name = "Piercing Shot",
                Cooldown = 3, IsAttack = true,
                Blurb = "One hit at 150% damage, ignoring DEF entirely.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.SuppressingFire, Hero = UnitId.HeroVega, Name = "Suppressing Fire",
                Cooldown = 4, IsAttack = false,
                Blurb = "The boss's ATK -20% for 2 rounds.",
            },
            // Lieutenant Obinna Okafor — Mechanized: the tank.
            new SkillDefinition
            {
                Id = HeroSkillId.AegisProtocol, Hero = UnitId.HeroOkafor, Name = "Aegis Protocol",
                Cooldown = 5, IsAttack = false,
                Blurb = "Every hero gains a shield worth 20% of Okafor's max HP (3 rounds).",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.GuardianTaunt, Hero = UnitId.HeroOkafor, Name = "Guardian Taunt",
                Cooldown = 4, IsAttack = false,
                Blurb = "For 2 rounds the boss's basic attacks must target Okafor.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.ArmorBreak, Hero = UnitId.HeroOkafor, Name = "Armor Break",
                Cooldown = 3, IsAttack = true,
                Blurb = "One hit at 130% damage; the boss's DEF -20% for 2 rounds.",
            },
            // Dr. Elias Ward — Support: the medic. All three skills
            // resolve on fixed targets (the most-wounded ally, or
            // the whole team), so none of them enters target
            // selection even while drones are out.
            new SkillDefinition
            {
                Id = HeroSkillId.FieldTreatment, Hero = UnitId.HeroWard, Name = "Field Treatment",
                Cooldown = 3, IsAttack = false,
                Blurb = "The most-wounded hero recovers 20% of their max HP.",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.NanoWeave, Hero = UnitId.HeroWard, Name = "Nano-Weave",
                Cooldown = 4, IsAttack = false,
                Blurb = "All heroes +20% DEF for 3 rounds (stacks with Bulwark).",
            },
            new SkillDefinition
            {
                Id = HeroSkillId.VitalitySerum, Hero = UnitId.HeroWard, Name = "Vitality Serum",
                Cooldown = 5, IsAttack = false,
                Blurb = "The most-wounded hero's max HP +15% for the rest of the fight, and heals by that much. Each hero can receive it once per fight.",
            },
        };

        public static SkillDefinition Get(HeroSkillId id)
        {
            foreach (var skill in All)
            {
                if (skill.Id == id) return skill;
            }
            return null;
        }

        // ---- Skill ranks (2026-12-12, Patrick: "All
        // recommended" on the analysis) ----
        // Three ranks; Rank 1 is today's values, and every
        // delta is a magnitude, a duration or a count —
        // cooldowns never change, so combat stays
        // deterministic. Index is rank-1. The boss fight and
        // the skills screen both read these tables, so a
        // number lives in exactly one place.
        public static readonly float[] RallyAtkMultByRank = { 1.15f, 1.20f, 1.25f };
        public static readonly float[] BulwarkDefMultByRank = { 1.30f, 1.35f, 1.40f };
        public static readonly int[] BulwarkRoundsByRank = { 2, 2, 3 };
        public static readonly float[] PrecisionMultByRank = { 1.80f, 2.00f, 2.20f };
        public static readonly float[] DeadeyeMultByRank = { 1.50f, 1.60f, 1.70f };
        public static readonly int[] DeadeyeChargesByRank = { 2, 2, 3 };
        public static readonly float[] PiercingMultByRank = { 1.50f, 1.65f, 1.80f };
        public static readonly float[] SuppressAtkMultByRank = { 0.80f, 0.75f, 0.70f };
        public static readonly float[] AegisShieldFracByRank = { 0.20f, 0.25f, 0.30f };
        public static readonly int[] TauntRoundsByRank = { 2, 2, 3 };
        public static readonly float[] ArmorBreakMultByRank = { 1.30f, 1.45f, 1.60f };
        public static readonly float[] ArmorBreakDefMultByRank = { 0.80f, 0.80f, 0.75f };
        public static readonly float[] HealFracByRank = { 0.20f, 0.25f, 0.30f };
        public static readonly float[] NanoWeaveDefMultByRank = { 1.20f, 1.25f, 1.30f };
        public static readonly float[] VitalityFracByRank = { 0.15f, 0.18f, 0.20f };

        private static int Ri(int rank) => Math.Max(1, Math.Min(3, rank)) - 1;

        private static int Pct(float mult) => Mathf.RoundToInt((mult - 1f) * 100f);

        /// <summary>The skill's effect line at the given
        /// rank, worded like the Rank 1 blurbs in the
        /// catalog. The skills screen shows this so the
        /// numbers a player reads are the numbers the fight
        /// uses.</summary>
        public static string BlurbFor(HeroSkillId id, int rank)
        {
            int i = Ri(rank);
            switch (id)
            {
                case HeroSkillId.Rally:
                    return $"All heroes +{Pct(RallyAtkMultByRank[i])}% ATK for 3 rounds.";
                case HeroSkillId.Bulwark:
                    return $"All heroes +{Pct(BulwarkDefMultByRank[i])}% DEF for {BulwarkRoundsByRank[i]} rounds.";
                case HeroSkillId.PrecisionStrike:
                    return $"One hit at {Mathf.RoundToInt(PrecisionMultByRank[i] * 100f)}% damage; the target's DEF counts half.";
                case HeroSkillId.Deadeye:
                    return $"Vega's next {DeadeyeChargesByRank[i]} attacks deal x{DeadeyeMultByRank[i]:0.0} damage.";
                case HeroSkillId.PiercingShot:
                    return $"One hit at {Mathf.RoundToInt(PiercingMultByRank[i] * 100f)}% damage, ignoring DEF entirely.";
                case HeroSkillId.SuppressingFire:
                    return $"The boss's ATK -{Mathf.RoundToInt((1f - SuppressAtkMultByRank[i]) * 100f)}% for 2 rounds.";
                case HeroSkillId.AegisProtocol:
                    return $"Every hero gains a shield worth {Mathf.RoundToInt(AegisShieldFracByRank[i] * 100f)}% of Okafor's max HP (3 rounds).";
                case HeroSkillId.GuardianTaunt:
                    return $"For {TauntRoundsByRank[i]} rounds the boss's basic attacks must target Okafor.";
                case HeroSkillId.ArmorBreak:
                    return $"One hit at {Mathf.RoundToInt(ArmorBreakMultByRank[i] * 100f)}% damage; the boss's DEF -{Mathf.RoundToInt((1f - ArmorBreakDefMultByRank[i]) * 100f)}% for 2 rounds.";
                case HeroSkillId.FieldTreatment:
                    return $"The most-wounded hero recovers {Mathf.RoundToInt(HealFracByRank[i] * 100f)}% of their max HP.";
                case HeroSkillId.NanoWeave:
                    return $"All heroes +{Pct(NanoWeaveDefMultByRank[i])}% DEF for 3 rounds (stacks with Bulwark).";
                case HeroSkillId.VitalitySerum:
                    return $"The most-wounded hero's max HP +{Mathf.RoundToInt(VitalityFracByRank[i] * 100f)}% for the rest of the fight, and heals by that much. Each hero can receive it once per fight.";
                default:
                    return "";
            }
        }

        /// <summary>The hero's three skills in button (slot)
        /// order; the turn panel indexes cooldowns by this
        /// order.</summary>
        public static SkillDefinition[] ForHero(UnitId hero)
        {
            var result = new SkillDefinition[3];
            int slot = 0;
            foreach (var skill in All)
            {
                if (skill.Hero != hero) continue;
                if (slot < result.Length) result[slot++] = skill;
            }
            return result;
        }
    }
}
