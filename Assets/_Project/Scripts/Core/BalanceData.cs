using System;
using UnityEngine;

namespace LunarDominion.Core
{
    /// <summary>All tunable balance numbers from the GDD, in one place.
    /// Create via Assets > Create > Lunar Dominion > Balance Data.
    /// Services read from this asset; they never hard-code these numbers.
    /// If no asset is assigned, BalanceData.Default() returns the GDD values.</summary>
    [CreateAssetMenu(fileName = "BalanceData", menuName = "Lunar Dominion/Balance Data")]
    public class BalanceData : ScriptableObject
    {
        [Header("Progression")]
        public int MaxBuildingLevel = 30;
        public int MaxUnitLevel = 20;
        public int MaxSquadSize = 8;
        public float CostGrowth = 1.22f;
        public float ProductionGrowth = 0.22f;

        [Header("Prototype flags (GDD §7, rule 5)")]
        public bool PrototypeInstantBuild = true;

        [Header("Energy (GDD §6)")]
        // Proof-of-concept early-game abundance (2026-10-31, Patrick's call):
        // was 100, then 1500. Refill at local midnight now gives 5000.
        // SUPERSEDED 2026-11-28 by the energy economy: the daily
        // bar cap is MaxEnergyFor(Nexus) below. This field is kept
        // only so the serialized asset keeps its shape; no code
        // reads it any more.
        public int MaxEnergy = 5000;

        /// <summary>Daily energy bar cap by Nexus level (energy
        /// economy, adopted 2026-11-27, built 2026-11-28):
        /// 500 + 50 per Nexus level — Nexus 1: 550, Nexus 10:
        /// 1,000, Nexus 30: 2,000. Applies to the bar only; the
        /// reserve (GameState.EnergyReserve) is never capped.</summary>
        public int MaxEnergyFor(int nexusLevel)
        {
            return 500 + 50 * Math.Max(1, nexusLevel);
        }

        [Header("Production (GDD §4)")]
        public float OfflineProductionCapHours = 8f;

        [Header("Storage (GDD §4, provisional)")]
        public int StorageBase = 500;
        public int StoragePerNexusLevel = 250;
        // Storage-cap floor (2026-11-05, soft-lock fix): the linear cap
        // above grows slower than Nexus costs (x1.22 per level), so from
        // Nexus 18 the next Nexus upgrade cost more Biomass than the cap
        // could hold. The cap never drops under this multiple of the next
        // Nexus upgrade's Biomass cost, so the next Nexus is always
        // affordable. Early game is unchanged: the floor only takes over
        // from Nexus 15, where the linear cap first falls behind it.
        public float StorageCapNexusCostFactor = 1.5f;

        [Header("Starting resources (GDD §4, provisional)")]
        public int StartingBiomass = 500;
        public int StartingAlloy = 400;
        public int StartingHelium3 = 150;
        // Proof-of-concept early-game abundance (2026-10-31, Patrick's call):
        // was 100, then 1500. A new game starts with 5000.
        public int StartingEnergy = 5000;

        public static BalanceData Default()
        {
            var data = CreateInstance<BalanceData>();
            return data;
        }
    }
}
