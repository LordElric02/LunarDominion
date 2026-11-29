using System;
using System.Collections.Generic;
using LunarDominion.Core;

namespace LunarDominion.Gear
{
    /// <summary>Hero gear (Patrick's spec + design, 2026-11-28 —
    /// files/Lunar-Dominion-Hero-Gear-Design-2026-11-28.md).
    /// Owns the value tables, drop generation, Salvage levelling
    /// and scrapping, equipping, and the bonus aggregation the
    /// fight builders consume. All state lives in GameState
    /// (inventory list + Salvage balance + next piece id), so a
    /// DEV reset replaces it wholesale like everything else.
    /// Combat itself never rolls dice: the RNG here is loot
    /// generation only.</summary>
    public class GearService
    {
        public const int MaxGearLevel = 12;
        public const int MaxStar = 4;
        public const float CampDropChance = 0.25f;

        private readonly GameState _state;
        private readonly Random _rng;

        public GearService(GameState state)
        {
            _state = state;
            _rng = new Random(unchecked((int)DateTime.UtcNow.Ticks));
        }

        public int Salvage => _state != null ? _state.Salvage : 0;
        public List<GearPiece> Inventory => _state != null ? _state.GearInventory : null;

        // ================= Value tables (design doc §2/§4) =================

        // Fixed-slot primary ranges by star: (value at drop, value at +12).
        private static readonly int[,] WeaponAtk = { { 8, 20 }, { 14, 34 }, { 22, 52 }, { 32, 75 } };
        private static readonly int[,] HelmetHp = { { 60, 150 }, { 110, 260 }, { 170, 420 }, { 250, 600 } };
        private static readonly int[,] ShieldDef = { { 4, 10 }, { 7, 18 }, { 11, 30 }, { 16, 45 } };
        private static readonly int[,] PercentPrimary = { { 3, 8 }, { 5, 13 }, { 8, 19 }, { 11, 25 } };
        private static readonly int[,] ShoesSpeed = { { 2, 5 }, { 3, 7 }, { 4, 10 }, { 6, 14 } };
        private static readonly int[] ScrapByStar = { 10, 25, 60, 150 };

        private static int LerpRange(int[,] table, int star, int level)
        {
            int s = Math.Max(1, Math.Min(MaxStar, star)) - 1;
            float t = Math.Max(0, Math.Min(MaxGearLevel, level)) / (float)MaxGearLevel;
            return (int)Math.Round(table[s, 0] + (table[s, 1] - table[s, 0]) * t);
        }

        /// <summary>The piece's primary value at its current
        /// level. Percent primaries return whole percent points
        /// (e.g. 19 means +19%).</summary>
        public static float PrimaryValue(GearPiece piece)
        {
            if (piece == null) return 0f;
            var stat = (GearStat)piece.PrimaryStat;
            if (piece.PrimaryPercent)
                return LerpRange(PercentPrimary, piece.Star, piece.Level);
            switch (stat)
            {
                case GearStat.Health: return VariableAwareFlat(HelmetHp, piece);
                case GearStat.Attack: return VariableAwareFlat(WeaponAtk, piece);
                case GearStat.Defense: return VariableAwareFlat(ShieldDef, piece);
                case GearStat.Speed: return LerpRange(ShoesSpeed, piece.Star, piece.Level);
                default: return 0f;
            }
        }

        // A flat primary on a variable slot (Gauntlet /
        // Breastplate / Shoes) is the dedicated slot's value
        // scaled x0.8 (design doc §2); on its dedicated slot it
        // is the full value. Speed only ever rolls on Shoes,
        // which is its dedicated slot.
        private static float VariableAwareFlat(int[,] table, GearPiece piece)
        {
            float v = LerpRange(table, piece.Star, piece.Level);
            var slot = (GearSlot)piece.Slot;
            bool dedicated = (slot == GearSlot.Weapon && (GearStat)piece.PrimaryStat == GearStat.Attack)
                || (slot == GearSlot.Helmet && (GearStat)piece.PrimaryStat == GearStat.Health)
                || (slot == GearSlot.Shield && (GearStat)piece.PrimaryStat == GearStat.Defense)
                || (slot == GearSlot.Shoes && (GearStat)piece.PrimaryStat == GearStat.Speed);
            return dedicated ? v : (int)Math.Round(v * 0.8f);
        }

        // Substat roll ranges by star: (min, max) inclusive.
        private static void SubstatRange(GearStat stat, bool percent, int star, out int min, out int max)
        {
            int s = Math.Max(1, Math.Min(MaxStar, star)) - 1;
            if (percent)
            {
                int[,] t = { { 2, 4 }, { 3, 5 }, { 4, 7 }, { 5, 9 } };
                min = t[s, 0]; max = t[s, 1]; return;
            }
            switch (stat)
            {
                case GearStat.Health:
                    { int[,] t = { { 30, 70 }, { 55, 110 }, { 85, 170 }, { 120, 240 } }; min = t[s, 0]; max = t[s, 1]; return; }
                case GearStat.Speed:
                    { int[,] t = { { 1, 2 }, { 1, 3 }, { 2, 4 }, { 3, 5 } }; min = t[s, 0]; max = t[s, 1]; return; }
                case GearStat.Accuracy:
                case GearStat.Resistance:
                    { int[,] t = { { 2, 4 }, { 3, 6 }, { 4, 8 }, { 6, 10 } }; min = t[s, 0]; max = t[s, 1]; return; }
                default: // Attack / Defense flat
                    { int[,] t = { { 3, 6 }, { 5, 9 }, { 7, 13 }, { 10, 18 } }; min = t[s, 0]; max = t[s, 1]; return; }
            }
        }

        public static int ScrapValue(int star)
        {
            return ScrapByStar[Math.Max(1, Math.Min(MaxStar, star)) - 1];
        }

        /// <summary>Salvage cost of levelling this piece from
        /// its current level to the next (4 x star x (n+1)).</summary>
        public static int LevelUpCost(GearPiece piece)
        {
            if (piece == null || piece.Level >= MaxGearLevel) return 0;
            return 4 * Math.Max(1, piece.Star) * (piece.Level + 1);
        }

        // ================= Generation =================

        /// <summary>Star band for a lair victory (design doc §5).</summary>
        public int RollLairDropStar(int bossLevel)
        {
            if (bossLevel >= 15) return 4;
            if (bossLevel >= 13) return _rng.Next(2) == 0 ? 3 : 4;
            if (bossLevel >= 10) return _rng.NextDouble() < 0.15 ? 4 : 3;
            if (bossLevel >= 5) return _rng.Next(2) == 0 ? 2 : 3;
            return _rng.Next(2) == 0 ? 1 : 2;
        }

        /// <summary>Star for a camp trickle drop (design doc §5).</summary>
        public static int CampDropStar(int campTier)
        {
            return campTier >= 4 ? 2 : 1;
        }

        public bool RollCampDrop()
        {
            return _rng.NextDouble() < CampDropChance;
        }

        /// <summary>Generate a fresh level-0 piece of the given
        /// star: random slot, slot-ruled primary, four distinct
        /// substats that never duplicate the primary's
        /// stat-and-form. The piece is NOT added to the
        /// inventory — AddToInventory does that (and mints the
        /// id), so callers can describe the drop first.</summary>
        public GearPiece Generate(int star)
        {
            return GenerateForSlot((GearSlot)_rng.Next(6), star);
        }

        /// <summary>Generate a fresh level-0 piece for one
        /// specific slot — the onboarding tour's guaranteed
        /// drop is a Weapon (design doc §7 decision 9), and
        /// the random-slot roll cannot promise one.</summary>
        public GearPiece GenerateForSlot(GearSlot slot, int star)
        {
            star = Math.Max(1, Math.Min(MaxStar, star));
            var piece = new GearPiece { Slot = (int)slot, Star = star, Level = 0 };
            RollPrimary(piece);
            RollSubstats(piece);
            return piece;
        }

        private void RollPrimary(GearPiece piece)
        {
            var slot = (GearSlot)piece.Slot;
            switch (slot)
            {
                case GearSlot.Weapon:
                    piece.PrimaryStat = (int)GearStat.Attack; piece.PrimaryPercent = false; return;
                case GearSlot.Helmet:
                    piece.PrimaryStat = (int)GearStat.Health; piece.PrimaryPercent = false; return;
                case GearSlot.Shield:
                    piece.PrimaryStat = (int)GearStat.Defense; piece.PrimaryPercent = false; return;
            }
            // Variable slots: half flat, half percent. The
            // percent pool is HP% / ATK% / DEF%; the flat pool
            // is HP / ATK / DEF flat — plus Speed on Shoes, the
            // only slot that can roll it.
            if (_rng.Next(2) == 0)
            {
                piece.PrimaryPercent = true;
                piece.PrimaryStat = (int)new[] { GearStat.Health, GearStat.Attack, GearStat.Defense }[_rng.Next(3)];
            }
            else
            {
                piece.PrimaryPercent = false;
                if (slot == GearSlot.Shoes && _rng.Next(4) == 0)
                {
                    piece.PrimaryStat = (int)GearStat.Speed;
                }
                else
                {
                    piece.PrimaryStat = (int)new[] { GearStat.Health, GearStat.Attack, GearStat.Defense }[_rng.Next(3)];
                }
            }
        }

        private void RollSubstats(GearPiece piece)
        {
            // The (stat, form) pool: HP/ATK/DEF in both forms,
            // Speed flat, Accuracy, Resistance.
            var pool = new List<(GearStat Stat, bool Percent)>
            {
                (GearStat.Health, false), (GearStat.Health, true),
                (GearStat.Attack, false), (GearStat.Attack, true),
                (GearStat.Defense, false), (GearStat.Defense, true),
                (GearStat.Speed, false),
                (GearStat.Accuracy, false),
                (GearStat.Resistance, false)
            };
            pool.RemoveAll(p => (int)p.Stat == piece.PrimaryStat && p.Percent == piece.PrimaryPercent);
            for (int i = 0; i < 4; i++)
            {
                int pick = _rng.Next(pool.Count);
                var (stat, percent) = pool[pick];
                pool.RemoveAt(pick);
                SubstatRange(stat, percent, piece.Star, out int min, out int max);
                piece.SubStats[i] = (int)stat;
                piece.SubPercents[i] = percent;
                piece.SubValues[i] = _rng.Next(min, max + 1);
                piece.SubBoosts[i] = 0;
            }
        }

        // ================= Inventory operations =================

        public GearPiece Find(int pieceId)
        {
            if (_state == null || _state.GearInventory == null) return null;
            foreach (var p in _state.GearInventory)
                if (p != null && p.Id == pieceId) return p;
            return null;
        }

        /// <summary>Mint the piece's id and add it to the
        /// inventory. Returns the piece.</summary>
        public GearPiece AddToInventory(GearPiece piece)
        {
            if (piece == null || _state == null) return piece;
            if (_state.GearInventory == null) _state.GearInventory = new List<GearPiece>();
            piece.Id = Math.Max(1, _state.NextGearId);
            _state.NextGearId = piece.Id + 1;
            _state.GearInventory.Add(piece);
            return piece;
        }

        /// <summary>The piece a hero currently wears in a slot,
        /// or null.</summary>
        public GearPiece EquippedPiece(int heroUnitId, GearSlot slot)
        {
            if (_state == null || _state.GearInventory == null) return null;
            foreach (var p in _state.GearInventory)
                if (p != null && p.EquippedHero == heroUnitId && p.Slot == (int)slot) return p;
            return null;
        }

        /// <summary>Equip a piece on a hero. A piece worn by
        /// another hero moves; a piece already in the hero's
        /// slot is swapped back to the inventory (design doc
        /// §7).</summary>
        public void Equip(int pieceId, int heroUnitId)
        {
            var piece = Find(pieceId);
            if (piece == null || heroUnitId == 0) return;
            var current = EquippedPiece(heroUnitId, (GearSlot)piece.Slot);
            if (current != null && current.Id != piece.Id) current.EquippedHero = 0;
            piece.EquippedHero = heroUnitId;
        }

        public void Unequip(int pieceId)
        {
            var piece = Find(pieceId);
            if (piece != null) piece.EquippedHero = 0;
        }

        /// <summary>Level a piece up by one for Salvage. At
        /// +4 / +8 / +12 one random substat gains an extra roll
        /// of its range (design doc §4). Returns false when the
        /// piece is maxed or Salvage is short.</summary>
        public bool TryLevelUp(int pieceId)
        {
            var piece = Find(pieceId);
            if (piece == null || piece.Level >= MaxGearLevel) return false;
            int cost = LevelUpCost(piece);
            if (_state.Salvage < cost) return false;
            _state.Salvage -= cost;
            piece.Level++;
            if (piece.Level == 4 || piece.Level == 8 || piece.Level == 12)
            {
                int i = _rng.Next(4);
                SubstatRange((GearStat)piece.SubStats[i], piece.SubPercents[i], piece.Star, out int min, out int max);
                piece.SubValues[i] += _rng.Next(min, max + 1);
                piece.SubBoosts[i]++;
            }
            return true;
        }

        /// <summary>Scrap one piece for Salvage. Locked and
        /// equipped pieces refuse. Returns the Salvage gained,
        /// or -1 on refusal.</summary>
        public int Scrap(int pieceId)
        {
            var piece = Find(pieceId);
            if (piece == null || piece.Locked || piece.EquippedHero != 0) return -1;
            int value = ScrapValue(piece.Star);
            _state.GearInventory.Remove(piece);
            _state.Salvage += value;
            return value;
        }

        /// <summary>Scrap every unlocked, unequipped piece at or
        /// below a star (the scrap-all filter, design doc §6).
        /// Returns (count, salvage gained).</summary>
        public (int Count, int Salvage) ScrapAll(int maxStar)
        {
            if (_state == null || _state.GearInventory == null) return (0, 0);
            int count = 0, gained = 0;
            for (int i = _state.GearInventory.Count - 1; i >= 0; i--)
            {
                var p = _state.GearInventory[i];
                if (p == null || p.Locked || p.EquippedHero != 0 || p.Star > maxStar) continue;
                gained += ScrapValue(p.Star);
                _state.GearInventory.RemoveAt(i);
                count++;
            }
            _state.Salvage += gained;
            return (count, gained);
        }

        // ================= Bonuses =================

        /// <summary>Everything a hero's equipped pieces grant,
        /// primary + substats. This is the single feed point for
        /// hero stat building (lair, camps, menus).</summary>
        public GearBonuses TotalBonuses(int heroUnitId)
        {
            var total = GearBonuses.None;
            if (_state == null || _state.GearInventory == null || heroUnitId == 0) return total;
            foreach (var p in _state.GearInventory)
            {
                if (p == null || p.EquippedHero != heroUnitId) continue;
                var pieceBonuses = PieceBonuses(p);
                total.HpFlat += pieceBonuses.HpFlat; total.AtkFlat += pieceBonuses.AtkFlat; total.DefFlat += pieceBonuses.DefFlat;
                total.HpPct += pieceBonuses.HpPct; total.AtkPct += pieceBonuses.AtkPct; total.DefPct += pieceBonuses.DefPct;
                total.Speed += pieceBonuses.Speed; total.Accuracy += pieceBonuses.Accuracy; total.Resistance += pieceBonuses.Resistance;
            }
            return total;
        }

        /// <summary>What ONE piece grants (primary at its
        /// current level + its four substats). The equip delta
        /// preview is built from these: current total, minus
        /// the slot's worn piece, plus the candidate.</summary>
        public static GearBonuses PieceBonuses(GearPiece piece)
        {
            var total = GearBonuses.None;
            if (piece == null) return total;
            AddStat(ref total, (GearStat)piece.PrimaryStat, piece.PrimaryPercent, PrimaryValue(piece));
            for (int i = 0; i < 4; i++)
                AddStat(ref total, (GearStat)piece.SubStats[i], piece.SubPercents[i], piece.SubValues[i]);
            return total;
        }

        /// <summary>Apply aggregated bonuses to a hero's grown
        /// stats: percentage first, then flat (the calibration
        /// model's order). The single formula every stat
        /// builder (lair, camps, menus) uses, so the numbers a
        /// player sees are the numbers that fight.</summary>
        public static void ApplyBonuses(GearBonuses bonuses, ref int hp, ref int atk, ref int def)
        {
            hp = (int)Math.Round(hp * (1f + bonuses.HpPct)) + (int)Math.Round(bonuses.HpFlat);
            atk = (int)Math.Round(atk * (1f + bonuses.AtkPct)) + (int)Math.Round(bonuses.AtkFlat);
            def = (int)Math.Round(def * (1f + bonuses.DefPct)) + (int)Math.Round(bonuses.DefFlat);
        }

        private static void AddStat(ref GearBonuses total, GearStat stat, bool percent, float value)
        {
            switch (stat)
            {
                case GearStat.Health:
                    if (percent) total.HpPct += value / 100f; else total.HpFlat += value; break;
                case GearStat.Attack:
                    if (percent) total.AtkPct += value / 100f; else total.AtkFlat += value; break;
                case GearStat.Defense:
                    if (percent) total.DefPct += value / 100f; else total.DefFlat += value; break;
                case GearStat.Speed:
                    total.Speed += (int)Math.Round(value); break;
                case GearStat.Accuracy:
                    total.Accuracy += (int)Math.Round(value); break;
                case GearStat.Resistance:
                    total.Resistance += (int)Math.Round(value); break;
            }
        }

        // ================= Display =================

        public static string SlotName(GearSlot slot)
        {
            switch (slot)
            {
                case GearSlot.Weapon: return "Weapon";
                case GearSlot.Helmet: return "Helmet";
                case GearSlot.Shield: return "Shield";
                case GearSlot.Gauntlet: return "Gauntlet";
                case GearSlot.Breastplate: return "Breastplate";
                case GearSlot.Shoes: return "Shoes";
                default: return "Gear";
            }
        }

        public static string StatName(GearStat stat)
        {
            switch (stat)
            {
                case GearStat.Health: return "HP";
                case GearStat.Attack: return "ATK";
                case GearStat.Defense: return "DEF";
                case GearStat.Speed: return "SPD";
                case GearStat.Accuracy: return "ACC";
                case GearStat.Resistance: return "RES";
                default: return "?";
            }
        }

        /// <summary>One stat as display text: "ATK +42" or
        /// "HP +15%".</summary>
        public static string StatText(GearStat stat, bool percent, float value)
        {
            return percent
                ? $"{StatName(stat)} +{(int)Math.Round(value)}%"
                : $"{StatName(stat)} +{(int)Math.Round(value)}";
        }

        public static string PrimaryText(GearPiece piece)
        {
            return piece == null ? "" : StatText((GearStat)piece.PrimaryStat, piece.PrimaryPercent, PrimaryValue(piece));
        }

        public static string SubText(GearPiece piece, int index)
        {
            if (piece == null || index < 0 || index >= 4) return "";
            string text = StatText((GearStat)piece.SubStats[index], piece.SubPercents[index], piece.SubValues[index]);
            int boosts = piece.SubBoosts != null && index < piece.SubBoosts.Length ? piece.SubBoosts[index] : 0;
            return boosts > 0 ? text + new string('+', boosts) : text;
        }

        /// <summary>Short drop/inventory name: "3★ Gauntlet".</summary>
        public static string Describe(GearPiece piece)
        {
            return piece == null ? "gear" : $"{piece.Star}★ {SlotName((GearSlot)piece.Slot)}";
        }

        /// <summary>Full one-line card summary for the Inbox and
        /// the piece detail: "3★ Gauntlet +8 — ATK +42 · HP +120, SPD +3, RES +6, DEF +9%".</summary>
        // Short form for report lines (Patrick 2026-11-28):
        // slot and grade/level only, no stat list.
        public static string DescribeShort(GearPiece piece)
        {
            return piece == null ? "gear" : $"{Describe(piece)} +{piece.Level}";
        }

        public static string DescribeFull(GearPiece piece)
        {
            if (piece == null) return "";
            var subs = new List<string>();
            for (int i = 0; i < 4; i++) subs.Add(SubText(piece, i));
            return $"{Describe(piece)} +{piece.Level} — {PrimaryText(piece)} · {string.Join(", ", subs)}";
        }
    }
}
