using System;
using LunarDominion.Core;
using LunarDominion.Gear;

namespace LunarDominion.Boss
{
    /// <summary>DEV test kits for the Robot Lair (Patrick
    /// 2026-11-30): calibrated gear-bonus templates, one per
    /// ladder stage, that REPLACE the team's real gear bonuses
    /// in the turn-based lair fight while a kit is active
    /// (BossLairView.DevKitStage). Session-only, never saved,
    /// inventory untouched. Generated from GearService's real
    /// value tables: each stage's kit is the cheapest uniform
    /// team kit (same star/level for every hero, noted below)
    /// that beats its stage under the reference fight
    /// simulator — a win in at most 17 rounds with at most
    /// one hero down, so the stage's mechanics still show.
    /// Kit per stage: Stage 1: 1* +0; Stage 2: 1* +0; Stage 3: 1* +0; Stage 4: 1* +0; Stage 5: 2* +0; Stage 6: 2* +4; Stage 7: 2* +12; Stage 8: 3* +4; Stage 9: 3* +6; Stage 10: 3* +0; Stage 11: 3* +0; Stage 12: 3* +0; Stage 13: 3* +2; Stage 14: 3* +4; Stage 15: 3* +8.</summary>
    public static class DevKit
    {
        // Rows: stages 1-15, heroes in the order Reyes,
        // Vega, Okafor, Ward. Columns: HpFlat, AtkFlat,
        // DefFlat, HpPct, AtkPct, DefPct (fractions),
        // Speed, Accuracy, Resistance.
        private static readonly float[,] Table =
        {
            { 310, 26, 22, 0.09, 0.09, 0.06, 5, 6, 3 }, // Stage 1 Reyes
            { 260, 35, 18, 0.03, 0.15, 0.03, 6, 6, 3 }, // Stage 1 Vega
            { 360, 22, 26, 0.09, 0.03, 0.15, 4, 3, 3 }, // Stage 1 Okafor
            { 310, 22, 22, 0.12, 0.03, 0.12, 5, 3, 6 }, // Stage 1 Ward
            { 310, 26, 22, 0.09, 0.09, 0.06, 5, 6, 3 }, // Stage 2 Reyes
            { 260, 35, 18, 0.03, 0.15, 0.03, 6, 6, 3 }, // Stage 2 Vega
            { 360, 22, 26, 0.09, 0.03, 0.15, 4, 3, 3 }, // Stage 2 Okafor
            { 310, 22, 22, 0.12, 0.03, 0.12, 5, 3, 6 }, // Stage 2 Ward
            { 310, 26, 22, 0.09, 0.09, 0.06, 5, 6, 3 }, // Stage 3 Reyes
            { 260, 35, 18, 0.03, 0.15, 0.03, 6, 6, 3 }, // Stage 3 Vega
            { 360, 22, 26, 0.09, 0.03, 0.15, 4, 3, 3 }, // Stage 3 Okafor
            { 310, 22, 22, 0.12, 0.03, 0.12, 5, 3, 6 }, // Stage 3 Ward
            { 310, 26, 22, 0.09, 0.09, 0.06, 5, 6, 3 }, // Stage 4 Reyes
            { 260, 35, 18, 0.03, 0.15, 0.03, 6, 6, 3 }, // Stage 4 Vega
            { 360, 22, 26, 0.09, 0.03, 0.15, 4, 3, 3 }, // Stage 4 Okafor
            { 310, 22, 22, 0.12, 0.03, 0.12, 5, 3, 6 }, // Stage 4 Ward
            { 520, 42, 35, 0.13, 0.13, 0.08, 7, 9, 4 }, // Stage 5 Reyes
            { 438, 56, 28, 0.04, 0.22, 0.04, 9, 9, 4 }, // Stage 5 Vega
            { 602, 35, 42, 0.12, 0.04, 0.22, 5, 4, 4 }, // Stage 5 Okafor
            { 520, 35, 35, 0.17, 0.04, 0.17, 7, 4, 9 }, // Stage 5 Ward
            { 586, 50, 40, 0.163, 0.163, 0.083, 8, 9, 5 }, // Stage 6 Reyes
            { 501, 65, 33, 0.042, 0.285, 0.042, 10, 9, 5 }, // Stage 6 Vega
            { 672, 43, 47, 0.125, 0.042, 0.285, 6, 5, 5 }, // Stage 6 Okafor
            { 586, 43, 40, 0.205, 0.042, 0.205, 8, 5, 9 }, // Stage 6 Ward
            { 719, 65, 49, 0.22, 0.22, 0.09, 11, 10, 5 }, // Stage 7 Reyes
            { 627, 81, 42, 0.045, 0.394, 0.045, 14, 10, 5 }, // Stage 7 Vega
            { 811, 58, 57, 0.134, 0.045, 0.394, 9, 5, 5 }, // Stage 7 Okafor
            { 719, 58, 49, 0.264, 0.045, 0.264, 11, 5, 10 }, // Stage 7 Ward
            { 913, 74, 59, 0.234, 0.234, 0.114, 12, 12, 6 }, // Stage 8 Reyes
            { 781, 94, 48, 0.057, 0.412, 0.057, 15, 12, 6 }, // Stage 8 Vega
            { 1045, 63, 69, 0.172, 0.057, 0.412, 9, 6, 6 }, // Stage 8 Okafor
            { 913, 63, 59, 0.292, 0.057, 0.292, 12, 6, 12 }, // Stage 8 Ward
            { 955, 79, 62, 0.254, 0.254, 0.114, 13, 12, 6 }, // Stage 9 Reyes
            { 823, 99, 51, 0.057, 0.452, 0.057, 16, 12, 6 }, // Stage 9 Vega
            { 1087, 68, 72, 0.172, 0.057, 0.452, 10, 6, 6 }, // Stage 9 Okafor
            { 955, 68, 62, 0.312, 0.057, 0.312, 13, 6, 12 }, // Stage 9 Ward
            { 805, 62, 51, 0.19, 0.19, 0.11, 10, 12, 6 }, // Stage 10 Reyes
            { 678, 82, 41, 0.055, 0.325, 0.055, 13, 12, 6 }, // Stage 10 Vega
            { 932, 52, 61, 0.165, 0.055, 0.325, 7, 6, 6 }, // Stage 10 Okafor
            { 805, 52, 51, 0.245, 0.055, 0.245, 10, 6, 12 }, // Stage 10 Ward
            { 805, 62, 51, 0.19, 0.19, 0.11, 10, 12, 6 }, // Stage 11 Reyes
            { 678, 82, 41, 0.055, 0.325, 0.055, 13, 12, 6 }, // Stage 11 Vega
            { 932, 52, 61, 0.165, 0.055, 0.325, 7, 6, 6 }, // Stage 11 Okafor
            { 805, 52, 51, 0.245, 0.055, 0.245, 10, 6, 12 }, // Stage 11 Ward
            { 805, 62, 51, 0.19, 0.19, 0.11, 10, 12, 6 }, // Stage 12 Reyes
            { 678, 82, 41, 0.055, 0.325, 0.055, 13, 12, 6 }, // Stage 12 Vega
            { 932, 52, 61, 0.165, 0.055, 0.325, 7, 6, 6 }, // Stage 12 Okafor
            { 805, 52, 51, 0.245, 0.055, 0.245, 10, 6, 12 }, // Stage 12 Ward
            { 847, 67, 54, 0.21, 0.21, 0.11, 11, 12, 6 }, // Stage 13 Reyes
            { 720, 87, 44, 0.055, 0.365, 0.055, 14, 12, 6 }, // Stage 13 Vega
            { 974, 57, 64, 0.165, 0.055, 0.365, 8, 6, 6 }, // Stage 13 Okafor
            { 847, 57, 54, 0.265, 0.055, 0.265, 11, 6, 12 }, // Stage 13 Ward
            { 913, 74, 59, 0.234, 0.234, 0.114, 12, 12, 6 }, // Stage 14 Reyes
            { 781, 94, 48, 0.057, 0.412, 0.057, 15, 12, 6 }, // Stage 14 Vega
            { 1045, 63, 69, 0.172, 0.057, 0.412, 9, 6, 6 }, // Stage 14 Okafor
            { 913, 63, 59, 0.292, 0.057, 0.292, 12, 6, 12 }, // Stage 14 Ward
            { 1023, 85, 67, 0.269, 0.269, 0.119, 14, 13, 6 }, // Stage 15 Reyes
            { 886, 107, 56, 0.059, 0.478, 0.059, 18, 13, 6 }, // Stage 15 Vega
            { 1160, 74, 78, 0.178, 0.059, 0.478, 11, 6, 6 }, // Stage 15 Okafor
            { 1023, 74, 67, 0.328, 0.059, 0.328, 14, 6, 13 }, // Stage 15 Ward
        };

        public static GearBonuses For(int stage, UnitId id)
        {
            int hero = id == UnitId.HeroVega ? 1
                : id == UnitId.HeroOkafor ? 2
                : id == UnitId.HeroWard ? 3 : 0;
            int s = Math.Max(1, Math.Min(15, stage)) - 1;
            int r = s * 4 + hero;
            return new GearBonuses
            {
                HpFlat = Table[r, 0],
                AtkFlat = Table[r, 1],
                DefFlat = Table[r, 2],
                HpPct = Table[r, 3],
                AtkPct = Table[r, 4],
                DefPct = Table[r, 5],
                Speed = (int)Table[r, 6],
                Accuracy = (int)Table[r, 7],
                Resistance = (int)Table[r, 8],
            };
        }
    }
}
