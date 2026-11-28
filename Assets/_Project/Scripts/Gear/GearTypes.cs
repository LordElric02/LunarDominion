using System;

namespace LunarDominion.Gear
{
    /// <summary>The six gear slots (Patrick's spec, 2026-11-28 —
    /// the Raid-style layout). Values are stored in saves; never
    /// renumber.</summary>
    public enum GearSlot
    {
        Weapon = 0,
        Helmet = 1,
        Shield = 2,
        Gauntlet = 3,
        Breastplate = 4,
        Shoes = 5
    }

    /// <summary>The v1 gear stat pool (Patrick, 2026-11-28: crit
    /// stats are OUT — combat stays deterministic). Speed is flat
    /// only; Accuracy / Resistance are flat points that scale
    /// debuff magnitudes deterministically (see the ladder
    /// escalation design). Values are stored in saves; never
    /// renumber.</summary>
    public enum GearStat
    {
        Health = 0,
        Attack = 1,
        Defense = 2,
        Speed = 3,
        Accuracy = 4,
        Resistance = 5
    }

    /// <summary>One gear piece. Plain serializable data — the
    /// primary's VALUE is not stored: it is a pure function of
    /// (primary stat, form, star, level) in GearService, so it
    /// can never drift from the tables. Substat values ARE
    /// stored (rolled at drop; boosts add extra rolls onto
    /// them). EquippedHero is a (int)UnitId of the wearing hero,
    /// or 0 when the piece sits in the inventory (no hero has
    /// UnitId 0, so 0 is unambiguous).</summary>
    [Serializable]
    public class GearPiece
    {
        public int Id;
        public int Slot;            // (int)GearSlot
        public int Star;            // 1-4
        public int Level;           // 0-12 (shown as +N)
        public int SetId;           // reserved for phase-2 set bonuses; always 0 in v1
        public bool Locked;
        public int EquippedHero;    // (int)UnitId, 0 = inventory
        public int PrimaryStat;     // (int)GearStat
        public bool PrimaryPercent;
        // Four substats, parallel arrays. SubValues holds the
        // CURRENT value (drop roll + any boost rolls); percent
        // substats are stored as whole percent points (e.g. 7
        // means +7%). SubBoosts counts the boosts each substat
        // has received (0-3, from levels +4/+8/+12).
        public int[] SubStats = new int[4];
        public bool[] SubPercents = new bool[4];
        public float[] SubValues = new float[4];
        public int[] SubBoosts = new int[4];
    }

    /// <summary>Aggregated bonuses from one hero's equipped
    /// pieces, in the shape the stat builders consume: flats add
    /// after the percentage is applied to the hero's grown stat
    /// (the calibration model's order: stat x (1 + pct) + flat).
    /// Pcts are fractions (0.15 = +15%).</summary>
    public struct GearBonuses
    {
        public float HpFlat;
        public float AtkFlat;
        public float DefFlat;
        public float HpPct;
        public float AtkPct;
        public float DefPct;
        public int Speed;
        public int Accuracy;
        public int Resistance;

        public static GearBonuses None => new GearBonuses();
        public bool IsEmpty => HpFlat == 0f && AtkFlat == 0f && DefFlat == 0f
            && HpPct == 0f && AtkPct == 0f && DefPct == 0f
            && Speed == 0 && Accuracy == 0 && Resistance == 0;
    }
}
