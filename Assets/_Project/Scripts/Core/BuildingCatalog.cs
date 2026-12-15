using System.Collections.Generic;
using UnityEngine;

namespace LunarDominion.Core
{
    /// <summary>Builds the nine building definitions at runtime when the
    /// project has no BuildingDefinition assets yet. Bases match GDD §4
    /// (unified formula: base x 1.22^(level-2)). Replace with assigned
    /// ScriptableObject assets later without changing any service code.</summary>
    public static class BuildingCatalog
    {
        public static List<BuildingDefinition> CreateDefaultDefinitions()
        {
            var list = new List<BuildingDefinition>();
            list.Add(Make(BuildingId.CommandNexus, "Command Nexus",
                "Main base. Gates every other building: no building may exceed Nexus level.", "MAIN BASE • STRUCTURAL HUB",
                1, 200, 160, 0, 0, 0f));
            list.Add(Make(BuildingId.MarineFoundry, "Marine Foundry",
                "Infantry barracks. Trains Scout Marine, Assault Marine, Elite Vanguard.", "INFANTRY • BARRACKS",
                1, 150, 100, 0, 0, 0f));
            list.Add(Make(BuildingId.NovaArsenal, "Nova Arsenal",
                "Ranged-unit barracks. Trains Pulse Trooper, Railgunner, Nova Sniper.", "RANGED • BARRACKS",
                5, 0, 150, 50, 0, 0f));
            list.Add(Make(BuildingId.AegisMotorPool, "Aegis Motor Pool",
                "Mechanized-unit barracks. Trains Scout Rover, Assault Mech, Titan Walker.", "MECHANIZED • BARRACKS",
                8, 0, 250, 100, 0, 0f));
            list.Add(Make(BuildingId.HydroponicsDome, "Hydroponics Dome",
                "Generates Biomass.", "BIOMASS • PRODUCTION",
                1, 0, 150, 0, 1, 24f));
            list.Add(Make(BuildingId.AlloyExtractor, "Alloy Extractor",
                "Generates Alloy.", "ALLOY • EXTRACTION",
                1, 150, 0, 0, 2, 18f));
            list.Add(Make(BuildingId.HeliumHarvester, "Helium-3 Harvester",
                "Generates Helium-3.", "HELIUM-3 • HARVESTING",
                4, 200, 150, 0, 3, 6f));
            // Research Lab (Research, 2026-11-01): unlocks at Nexus 5
            // (Patrick, 2026-11-27 — moved from Nexus 1 so research is
            // taught by the second onboarding tour when the Lab
            // unlocks; gate changed in code 2026-11-28), first build
            // free like other buildings in the prototype. Its level
            // caps research node levels (see ResearchService).
            list.Add(Make(BuildingId.ResearchLab, "Research Lab",
                "Unlocks research. Research node levels cannot exceed Lab level.", "RESEARCH • TECHNOLOGY",
                5, 150, 150, 0, 0, 0f));
            // Hospital (2026-11-09): units that fall in battle are
            // injured, not dead — they wait here until healed (see
            // HospitalService). Higher level = cheaper healing (-2% per
            // level). Unlocks at Nexus 1, first build free like the
            // other buildings in the prototype.
            list.Add(Make(BuildingId.Hospital, "Hospital",
                "Heals injured units. Fallen soldiers wait here until healed — higher level heals cheaper.", "MEDICAL • RECOVERY",
                1, 150, 150, 0, 0, 0f));
            return list;
        }

        private static BuildingDefinition Make(BuildingId id, string name, string desc, string subtitle,
            int unlock, int baseB, int baseA, int baseH, int produced, float prodPerHour)
        {
            var def = ScriptableObject.CreateInstance<BuildingDefinition>();
            def.Id = id;
            def.DisplayName = name;
            def.Description = desc;
            def.Subtitle = subtitle;
            def.UnlockNexusLevel = unlock;
            def.BaseBiomassCost = baseB;
            def.BaseAlloyCost = baseA;
            def.BaseHelium3Cost = baseH;
            def.ProducedResource = produced;
            def.BaseProductionPerHour = prodPerHour;
            return def;
        }
    }
}
