using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LunarDominion.Core;
using LunarDominion.Expeditions;
using LunarDominion.Gear;
using UnityEngine;

namespace LunarDominion.Save
{
    /// <summary>Versioned JSON save (GDD §7). Atomic write via temp file + replace.
    /// On load, values are validated and clamped — never a silent corrupt state.</summary>
    [Serializable]
    public class SaveData
    {
        public int SaveVersion = 1;
        public int Biomass;
        public int Alloy;
        public int Helium3;
        public int Energy;
        // Energy reserve (2026-11-28): sits above the daily
        // bar cap, never expires. Old saves without it load 0.
        public int EnergyReserve;
        // Player's chosen name (2026-11-24). Old saves without
        // it load empty and show the default.
        public string Username = "";
        // Save lineage ID (2026-11-26): see GameState.SaveId.
        // Old saves without it load empty; SaveService mints
        // one on load so every save written from now on
        // carries the ID.
        public string SaveId = "";
        public int[] BuildingLevels = new int[9];
        // Research (2026-11-01). Old saves without these fields load
        // as unresearched with no research in progress, which is correct.
        public int[] ResearchLevels = new int[10];
        public int ActiveResearchId = -1;
        public int ActiveResearchTargetLevel;
        public string ActiveResearchFinishUtc = "";
        // Construction, speedup chips and Daily Directives
        // (2026-12-12). Old saves without these fields load as
        // nothing under construction, no chips, and an unstamped
        // directive day (a fresh set on first play) — all correct.
        public int ConstructionBuildingId = -1;
        public int ConstructionTargetLevel;
        public string ConstructionFinishUtc = "";
        public int SpeedupChips5;
        public int SpeedupChips15;
        public string DirectivesDate = "";
        public int[] DirectiveProgress = new int[4];
        public bool[] DirectiveClaimed = new bool[4];
        public bool DirectiveBonusClaimed;
        public int[] SkillRanks = new int[12];
        public List<OwnedUnit> Army = new List<OwnedUnit>();
        // Hospital (2026-11-09): injured units waiting to be healed.
        // Old saves without this field load with an empty list.
        public List<OwnedUnit> Injured = new List<OwnedUnit>();
        // Heroes (2026-11-10): named characters (Reyes, Vega, Okafor).
        // Old saves without this field load with an empty list.
        public List<OwnedUnit> Heroes = new List<OwnedUnit>();
        public string LastEnergyDate = "";
        public string LastSaveTimeUtc = "";
        // Fractional production carry (<1 per resource). Phase 6 fix:
        // previously in GameState only, so it reset to 0 on every load.
        // Old saves without these fields load as 0, which is correct.
        public float ProductionCarryBiomass;
        public float ProductionCarryAlloy;
        public float ProductionCarryHelium3;
        // Map excursions (2026-11-09): node regen timestamps, one per
        // resource node. Old saves without this field load as all "".
        public string[] NodeRegenUtc = new string[18];
        // Resource node levels (2026-11-16): one per node, 0-6.
        // Old saves without this field load as all 0 (never
        // rolled) and MapExcursionService rolls them on first use.
        public int[] NodeLevel = new int[18];
        // Node occupation (2026-11-09): the army farming a node.
        // Old saves load with no occupation (-1). LEGACY singular
        // fields (pre two-armies): still read on load and migrated
        // into slot 0; no longer written.
        public int OccupiedNodeIndex = -1;
        public string OccupationEndUtc = "";
        public int OccupationAmount;
        public int OccupationKind;
        public int OccupationTroops;
        // Node occupations per army slot (two armies, 2026-11-11):
        // slot 0 = Army 1, slot 1 = Army 2.
        public int[] OccupiedNodeIndices;
        public string[] OccupationEndUtcs;
        public int[] OccupationAmounts;
        public int[] OccupationKinds;
        public int[] OccupationTroopCounts;
        // March records (2026-11-26): one leg of an excursion
        // per army slot — see GameState.MarchPhase. Old saves
        // without these fields load with every army home,
        // which is correct for saves written before marches
        // persisted (their in-flight marches were session-only
        // and are simply over).
        public int[] MarchPhases;
        public int[] MarchTargetKinds;
        public int[] MarchTargetIndices;
        public int[] MarchTargetTiers;
        public float[] MarchFromXs;
        public float[] MarchFromZs;
        public float[] MarchToXs;
        public float[] MarchToZs;
        public string[] MarchDepartUtcs;
        public string[] MarchArriveUtcs;
        public RosterSlot[] MarchSquads;
        // Boss lair (2026-11-09, ladder 2026-11-10): highest boss level
        // defeated (0 = none yet, up to 15). Old saves load as 0.
        public string BossRespawnUtc = "";
        public int BossLevelDefeated = 0;
        // Leaderboards (2026-11-24): Robot Lair Damage totals.
        public int LairDamageScore;
        public int LairBossDamage;
        public int LairDroneDamage;
        // Enemy camp field (2026-11-10): 36 slots. CampSlotTier[i] =
        // the tier in slot i (0 = empty); CampSlotRespawnUtc[i] = when
        // an empty slot refills ("" = not waiting). Old saves load
        // with all 0/"" and the field is populated on first sync.
        public int[] CampSlotTier = new int[36];
        public string[] CampSlotRespawnUtc = new string[36];
        // Standing armies (2026-11-12): one entry per army, the
        // roster as unit serials (see OwnedUnit.Serial), plus
        // the next serial to hand out. Old saves without these
        // load with empty rosters and serials assigned on load.
        // The wrapper class matters: JsonUtility silently drops
        // jagged arrays (int[][]), which is exactly what the first
        // version used — rosters saved as nothing and loaded back
        // empty (found by Patrick's restart check 2026-11-12).
        // An array of serializable slots, each holding a flat
        // int[], serializes correctly.
        [Serializable]
        public class RosterSlot
        {
            public int[] Serials = new int[0];
        }
        public RosterSlot[] ArmyRosters;
        public int NextUnitSerial = 1;
        // Inbox (2026-11-15): delivered status messages plus the
        // welcome-seeded flag. Old saves without these fields load
        // with an empty inbox, unseeded — the welcome message is
        // delivered on their next launch.
        public List<InboxMessage> Inbox;
        public bool InboxSeeded;
        // Hero gear (2026-11-28): inventory, Salvage balance and
        // the next piece id. GearPiece is a flat serializable
        // class (parallel int/bool/float arrays), so the list
        // serializes directly — no wrapper needed. Old saves
        // without these fields load empty / 0 / 1.
        public List<GearPiece> GearInventory;
        public int Salvage;
        public int GearNextId = 1;
        // Onboarding (2026-11-28): tour positions + the
        // starter-hero pick. Absent in old saves, where they
        // load -1 / -1 / 0 = tour never applies.
        public int TutorialStep = -1;
        public int ResearchTourStep = -1;
        public int LairTourStep = -1;
        public int StarterHeroId;
        public int IntroState = -1;
        public bool FirstFarmQuickUsed;
        public bool ShopStarterBought;
        public string LastCanisterDate = "";
        public string LastWarChestDate = "";
        public List<int> LairTeamHeroIds;
    }

    public class SaveService
    {
        private readonly BalanceData _balance;
        private static string SaveFilePath =>
            Path.Combine(Application.persistentDataPath, "lunar-dominion-save.json");

        public string SavePath => SaveFilePath;

        /// <summary>Where a cloud save staged for next launch
        /// waits. It lives BESIDE the save file, never in it:
        /// the running session keeps saving its own state over
        /// SavePath — including the pause/quit autosaves — which
        /// silently undid a staged replacement written straight
        /// to SavePath (hit on device 2026-11-25: choosing USE
        /// ACCOUNT SAVE had no effect, because backgrounding the
        /// app re-saved the old game over the staged one).</summary>
        public static string PendingSavePath => SaveFilePath + ".pending";

        /// <summary>Stage a save JSON for next launch without
        /// touching the live save file.</summary>
        public static void StagePendingSave(string json)
        {
            string temp = PendingSavePath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(PendingSavePath)) File.Replace(temp, PendingSavePath, null);
            else File.Move(temp, PendingSavePath);
        }

        /// <summary>Apply a staged save, if one is waiting:
        /// the staged JSON becomes the save file and the
        /// pending file is consumed. Called once at startup,
        /// BEFORE the game state loads. Safe when nothing is
        /// staged.</summary>
        public static void ApplyPendingSave()
        {
            try
            {
                if (!File.Exists(PendingSavePath)) return;
                string temp = SaveFilePath + ".tmp";
                File.Copy(PendingSavePath, temp, true);
                if (File.Exists(SaveFilePath)) File.Replace(temp, SaveFilePath, null);
                else File.Move(temp, SaveFilePath);
                File.Delete(PendingSavePath);
                Debug.Log("[Lunar Dominion] Staged cloud save applied — loading it now.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Lunar Dominion] Could not apply the staged save: {ex.Message}");
            }
        }

        public SaveService(BalanceData balance) { _balance = balance; }

        public GameState NewGame()
        {
            var state = new GameState
            {
                Biomass = _balance.StartingBiomass,
                Alloy = _balance.StartingAlloy,
                Helium3 = _balance.StartingHelium3,
                // Energy economy (2026-11-28): a new game starts
                // with a full Nexus-1 bar (550), reserve empty.
                Energy = _balance.MaxEnergyFor(1),
                // Speedup chips (2026-12-12, Patrick): a new
                // account starts with three 5-minute chips, so
                // the first timers it meets (the 2-minute first
                // research, the early upgrades) can be cut on
                // sight — the mechanic teaches itself before
                // the directives and the Shop supply more.
                // New games only; existing saves keep what
                // they have earned.
                SpeedupChips5 = 3,
                LastEnergyDate = DateTime.Now.ToString("yyyy-MM-dd"),
                TutorialStep = 0,
                ResearchTourStep = 0,
                IntroState = 0,
                LastSaveTimeUtc = DateTime.UtcNow.ToString("o"),
                SaveId = Guid.NewGuid().ToString()
            };
            state.SetLevel(BuildingId.CommandNexus, 1);
            state.SetLevel(BuildingId.HydroponicsDome, 1);
            state.SetLevel(BuildingId.AlloyExtractor, 1);
            state.SetLevel(BuildingId.MarineFoundry, 1);
            return state;
        }

        public void Save(GameState state)
        {
            state.LastSaveTimeUtc = DateTime.UtcNow.ToString("o");
            // Every written save carries the lineage ID: mint
            // one here if this state somehow has none (a state
            // built outside NewGame/TryLoad), so the file on
            // disk is never ID-less from this build on.
            if (string.IsNullOrEmpty(state.SaveId))
                state.SaveId = Guid.NewGuid().ToString();
            var data = new SaveData
            {
                Biomass = state.Biomass,
                Alloy = state.Alloy,
                Helium3 = state.Helium3,
                Energy = state.Energy,
                EnergyReserve = state.EnergyReserve,
                BuildingLevels = (int[])state.BuildingLevels.Clone(),
                ResearchLevels = state.ResearchLevels != null ? (int[])state.ResearchLevels.Clone() : new int[10],
                ActiveResearchId = state.ActiveResearchId,
                ActiveResearchTargetLevel = state.ActiveResearchTargetLevel,
                ActiveResearchFinishUtc = state.ActiveResearchFinishUtc ?? "",
                ConstructionBuildingId = state.ConstructionBuildingId,
                ConstructionTargetLevel = state.ConstructionTargetLevel,
                ConstructionFinishUtc = state.ConstructionFinishUtc ?? "",
                SpeedupChips5 = Math.Max(0, state.SpeedupChips5),
                SpeedupChips15 = Math.Max(0, state.SpeedupChips15),
                DirectivesDate = state.DirectivesDate ?? "",
                DirectiveProgress = ValidateDirectiveProgress(state.DirectiveProgress),
                DirectiveClaimed = ValidateDirectiveClaimed(state.DirectiveClaimed),
                DirectiveBonusClaimed = state.DirectiveBonusClaimed,
                SkillRanks = ValidateSkillRanks(state.SkillRanks),
                Army = ValidateArmy(state.Army),
                Injured = ValidateArmy(state.Injured),
                Heroes = ValidateArmy(state.Heroes),
                LastEnergyDate = state.LastEnergyDate,
                LastSaveTimeUtc = state.LastSaveTimeUtc,
                Username = state.Username ?? "",
                SaveId = state.SaveId ?? "",
                ProductionCarryBiomass = state.ProductionCarryBiomass,
                ProductionCarryAlloy = state.ProductionCarryAlloy,
                ProductionCarryHelium3 = state.ProductionCarryHelium3,
                NodeRegenUtc = state.NodeRegenUtc != null ? (string[])state.NodeRegenUtc.Clone() : new string[18],
                NodeLevel = state.NodeLevel != null ? (int[])state.NodeLevel.Clone() : new int[18],
                OccupiedNodeIndices = CopyIntSlots(state.OccupiedNodeIndex, -1),
                OccupationEndUtcs = CopyStringSlots(state.OccupationEndUtc),
                OccupationAmounts = CopyIntSlots(state.OccupationAmount, 0),
                OccupationKinds = CopyIntSlots(state.OccupationKind, 0),
                OccupationTroopCounts = CopyIntSlots(state.OccupationTroops, 0),
                MarchPhases = CopyIntSlots(state.MarchPhase, 0),
                MarchTargetKinds = CopyIntSlots(state.MarchTargetKind, 0),
                MarchTargetIndices = CopyIntSlots(state.MarchTargetIndex, -1),
                MarchTargetTiers = CopyIntSlots(state.MarchTargetTier, 0),
                MarchFromXs = CopyFloatSlots(state.MarchFromX),
                MarchFromZs = CopyFloatSlots(state.MarchFromZ),
                MarchToXs = CopyFloatSlots(state.MarchToX),
                MarchToZs = CopyFloatSlots(state.MarchToZ),
                MarchDepartUtcs = CopyStringSlots(state.MarchDepartUtc),
                MarchArriveUtcs = CopyStringSlots(state.MarchArriveUtc),
                MarchSquads = SerializeMarchSquads(state),
                BossRespawnUtc = state.BossRespawnUtc ?? "",
                BossLevelDefeated = Math.Max(0, Math.Min(state.BossLevelDefeated, EncounterCatalog.MaxBossLevel)),
                LairDamageScore = Math.Max(0, state.LairDamageScore),
                LairBossDamage = Math.Max(0, state.LairBossDamage),
                LairDroneDamage = Math.Max(0, state.LairDroneDamage),
                CampSlotTier = ValidateCampSlotTiers(state.CampSlotTier),
                CampSlotRespawnUtc = ValidateCampSlotRespawns(state.CampSlotRespawnUtc),
                ArmyRosters = SerializeRosters(state),
                NextUnitSerial = Math.Max(1, state.NextUnitSerial),
                Inbox = ValidateInbox(state.Inbox),
                InboxSeeded = state.InboxSeeded,
                GearInventory = ValidateGear(state.GearInventory),
                Salvage = Math.Max(0, state.Salvage),
                GearNextId = Math.Max(1, state.NextGearId),
                TutorialStep = state.TutorialStep,
                ResearchTourStep = state.ResearchTourStep,
                LairTourStep = state.LairTourStep,
                StarterHeroId = state.StarterHeroId,
                IntroState = state.IntroState,
                FirstFarmQuickUsed = state.FirstFarmQuickUsed,
                ShopStarterBought = state.ShopStarterBought,
                LastCanisterDate = state.LastCanisterDate,
                LastWarChestDate = state.LastWarChestDate,
                LairTeamHeroIds = state.LairTeamHeroIds != null ? new List<int>(state.LairTeamHeroIds) : new List<int>()
            };
            string json = JsonUtility.ToJson(data, true);
            string temp = SavePath + ".tmp";
            File.WriteAllText(temp, json);
            // Phase 6 fix (S5): File.Replace swaps the temp file into
            // place atomically. The old delete-then-move had a window
            // where a crash left no save file at all.
            if (File.Exists(SavePath)) File.Replace(temp, SavePath, null);
            else File.Move(temp, SavePath);
        }

        public bool TryLoad(out GameState state, out string message)
        {
            state = null;
            message = "";
            try
            {
                if (!File.Exists(SavePath)) { message = "No save found."; return false; }
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                if (data == null || data.SaveVersion != 1) { message = "Save version not supported."; return false; }
                state = new GameState
                {
                    Biomass = Math.Max(0, data.Biomass),
                    Alloy = Math.Max(0, data.Alloy),
                    Helium3 = Math.Max(0, data.Helium3),
                    Energy = Math.Max(0, data.Energy),
                    EnergyReserve = Math.Max(0, data.EnergyReserve),
                    BuildingLevels = ExpandBuildingLevels(data.BuildingLevels),
                    ResearchLevels = ValidateResearchLevels(data.ResearchLevels),
                    ActiveResearchId = ValidateActiveResearch(data),
                    ActiveResearchTargetLevel = data.ActiveResearchTargetLevel,
                    ActiveResearchFinishUtc = data.ActiveResearchFinishUtc ?? "",
                    ConstructionBuildingId = ValidateConstruction(data),
                    ConstructionTargetLevel = data.ConstructionTargetLevel,
                    ConstructionFinishUtc = data.ConstructionFinishUtc ?? "",
                    SpeedupChips5 = Math.Max(0, data.SpeedupChips5),
                    SpeedupChips15 = Math.Max(0, data.SpeedupChips15),
                    DirectivesDate = data.DirectivesDate ?? "",
                    DirectiveProgress = ValidateDirectiveProgress(data.DirectiveProgress),
                    DirectiveClaimed = ValidateDirectiveClaimed(data.DirectiveClaimed),
                    DirectiveBonusClaimed = data.DirectiveBonusClaimed,
                    SkillRanks = ValidateSkillRanks(data.SkillRanks),
                    Army = ValidateArmy(data.Army),
                    Injured = ValidateArmy(data.Injured),
                    Heroes = ValidateArmy(data.Heroes),
                    LastEnergyDate = data.LastEnergyDate ?? "",
                    LastSaveTimeUtc = data.LastSaveTimeUtc ?? "",
                    Username = data.Username ?? "",
                    SaveId = data.SaveId ?? "",
                    ProductionCarryBiomass = Math.Max(0f, data.ProductionCarryBiomass),
                    ProductionCarryAlloy = Math.Max(0f, data.ProductionCarryAlloy),
                    ProductionCarryHelium3 = Math.Max(0f, data.ProductionCarryHelium3),
                    NodeRegenUtc = ValidateNodeRegenUtc(data.NodeRegenUtc),
                    NodeLevel = ValidateNodeLevel(data.NodeLevel),
                    BossRespawnUtc = data.BossRespawnUtc ?? "",
                    BossLevelDefeated = Math.Max(0, Math.Min(data.BossLevelDefeated, EncounterCatalog.MaxBossLevel)),
                    LairDamageScore = Math.Max(0, data.LairDamageScore),
                    LairBossDamage = Math.Max(0, data.LairBossDamage),
                    LairDroneDamage = Math.Max(0, data.LairDroneDamage),
                    CampSlotTier = ValidateCampSlotTiers(data.CampSlotTier),
                    CampSlotRespawnUtc = ValidateCampSlotRespawns(data.CampSlotRespawnUtc),
                    Inbox = ValidateInbox(data.Inbox),
                    InboxSeeded = data.InboxSeeded,
                    GearInventory = ValidateGear(data.GearInventory),
                    Salvage = Math.Max(0, data.Salvage),
                    NextGearId = Math.Max(1, data.GearNextId),
                    TutorialStep = data.TutorialStep,
                    ResearchTourStep = data.ResearchTourStep,
                    LairTourStep = data.LairTourStep,
                    StarterHeroId = data.StarterHeroId,
                    IntroState = data.IntroState,
                    FirstFarmQuickUsed = data.FirstFarmQuickUsed,
                    ShopStarterBought = data.ShopStarterBought,
                    LastCanisterDate = data.LastCanisterDate ?? "",
                    LastWarChestDate = data.LastWarChestDate ?? "",
                    LairTeamHeroIds = data.LairTeamHeroIds ?? new List<int>()
                };
                // Pre-ID saves adopt a lineage ID on first load;
                // it persists with the next Save().
                if (string.IsNullOrEmpty(state.SaveId))
                    state.SaveId = Guid.NewGuid().ToString();
                // Energy economy (2026-11-28): the bar clamps
                // down to the scaled cap on load (a pre-change
                // save at 5,000 lands on its Nexus cap); the
                // reserve is never clamped.
                state.Energy = Math.Min(state.Energy, _balance.MaxEnergyFor(state.NexusLevel));
                ApplyOccupations(data, state);
                ApplyMarches(data, state);
                if (state.ActiveResearchId < 0)
                {
                    state.ActiveResearchTargetLevel = 0;
                    state.ActiveResearchFinishUtc = "";
                }
                if (state.ConstructionBuildingId < 0)
                {
                    state.ConstructionTargetLevel = 0;
                    state.ConstructionFinishUtc = "";
                }
                // Heroes recover instantly after a fight and are never
                // injured (Patrick 2026-11-10): a hero left in the
                // Injured list by an older save returns to Heroes here.
                for (int i = state.Injured.Count - 1; i >= 0; i--)
                {
                    var id = state.Injured[i].Id;
                    if (id == UnitId.HeroReyes || id == UnitId.HeroVega || id == UnitId.HeroOkafor
                        || id == UnitId.HeroWard)
                    {
                        state.Heroes.Add(state.Injured[i]);
                        state.Injured.RemoveAt(i);
                    }
                }
                // Standing armies (2026-11-12): every unit needs a
                // unique serial before rosters can resolve. Units
                // from older saves arrive with Serial 0 (or, after
                // ValidateArmy, whatever the save carried); assign
                // fresh serials to any missing or duplicated ones,
                // keeping the saved ones stable where possible.
                state.NextUnitSerial = Math.Max(1, data.NextUnitSerial);
                var usedSerials = new System.Collections.Generic.HashSet<int>();
                foreach (var list in new[] { state.Army, state.Injured, state.Heroes })
                {
                    foreach (var unit in list)
                    {
                        if (unit.Serial <= 0 || usedSerials.Contains(unit.Serial))
                        {
                            while (usedSerials.Contains(state.NextUnitSerial)) state.NextUnitSerial++;
                            unit.Serial = state.NextUnitSerial++;
                        }
                        usedSerials.Add(unit.Serial);
                    }
                }
                // Hero gear (2026-11-28): piece ids must be
                // unique — repair any missing or duplicated id
                // from the next-id counter, then keep the
                // counter ahead of every live id.
                var usedGearIds = new System.Collections.Generic.HashSet<int>();
                foreach (var piece in state.GearInventory)
                {
                    if (piece.Id <= 0 || usedGearIds.Contains(piece.Id))
                    {
                        while (usedGearIds.Contains(state.NextGearId)) state.NextGearId++;
                        piece.Id = state.NextGearId++;
                    }
                    usedGearIds.Add(piece.Id);
                }
                foreach (var piece in state.GearInventory)
                    if (piece.Id >= state.NextGearId) state.NextGearId = piece.Id + 1;
                // A piece whose wearer is not in the Heroes
                // list (hand-edited save) returns to the
                // inventory rather than vanishing from the UI.
                foreach (var piece in state.GearInventory)
                {
                    if (piece.EquippedHero == 0) continue;
                    bool owned = false;
                    foreach (var hero in state.Heroes)
                        if ((int)hero.Id == piece.EquippedHero) { owned = true; break; }
                    if (!owned) piece.EquippedHero = 0;
                }
                ResolveRosters(data, state);
                // Clamp levels: 0-30, and no building above the Nexus.
                int nexus = Math.Max(1, Math.Min(state.NexusLevel, _balance.MaxBuildingLevel));
                state.SetLevel(BuildingId.CommandNexus, nexus);
                for (int i = 0; i < 9; i++)
                {
                    int level = Math.Max(0, Math.Min(state.BuildingLevels[i], _balance.MaxBuildingLevel));
                    if (i != (int)BuildingId.CommandNexus) level = Math.Min(level, nexus);
                    state.BuildingLevels[i] = level;
                }
                // A research level may not exceed the Lab level that
                // was needed to start it; clamp defensively on load.
                int lab = state.GetLevel(BuildingId.ResearchLab);
                for (int i = 0; i < state.ResearchLevels.Length; i++)
                {
                    if (state.ResearchLevels[i] > lab && lab < 5)
                        state.ResearchLevels[i] = Math.Min(state.ResearchLevels[i], Math.Max(0, lab));
                }
                message = "Save loaded.";
                return true;
            }
            catch (Exception e)
            {
                message = "Save could not be loaded: " + e.Message;
                return false;
            }
        }

        // Research Lab (2026-11-01) grew the array 7 -> 8; Hospital
        // (2026-11-09) grew it 8 -> 9. Old saves copy their entries and
        // load with the new building at 0 (locked).
        private int[] ExpandBuildingLevels(int[] saved)
        {
            var result = new int[9];
            if (saved == null) return result;
            int count = Math.Min(saved.Length, 9);
            for (int i = 0; i < count; i++) result[i] = saved[i];
            return result;
        }

        private int[] ValidateCampSlotTiers(int[] saved)
        {
            var result = new int[36];
            if (saved == null) return result;
            for (int i = 0; i < result.Length && i < saved.Length; i++)
            {
                // Camp tiers run 1-6 since 2026-11-16 (was 1-3 —
                // this clamp silently downgraded T4-T6 camps to
                // T3 on load until it was raised with the tiers).
                result[i] = Math.Max(0, Math.Min(saved[i], 6));
            }
            return result;
        }

        private int[] ValidateNodeLevel(int[] saved)
        {
            var result = new int[18];
            if (saved == null) return result;
            for (int i = 0; i < result.Length && i < saved.Length; i++)
            {
                result[i] = Math.Max(0, Math.Min(saved[i], 6));
            }
            return result;
        }

        private string[] ValidateCampSlotRespawns(string[] saved)
        {
            var result = new string[36];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = saved != null && i < saved.Length && saved[i] != null ? saved[i] : "";
            }
            return result;
        }

        // Inbox (2026-11-15): drop null entries, repair null strings,
        // and keep only the newest MaxInboxMessages. A fresh list is
        // returned so the save DTO and the live state never alias.
        private List<InboxMessage> ValidateInbox(List<InboxMessage> saved)
        {
            var result = new List<InboxMessage>();
            if (saved == null) return result;
            foreach (var m in saved)
            {
                if (m == null) continue;
                result.Add(new InboxMessage
                {
                    Id = m.Id,
                    Utc = m.Utc ?? "",
                    Title = m.Title ?? "",
                    Body = m.Body ?? "",
                    Read = m.Read
                });
            }
            while (result.Count > GameState.MaxInboxMessages) result.RemoveAt(0);
            return result;
        }

        // Hero gear (2026-11-28): copy each piece with its
        // fields clamped to the design's ranges and its
        // parallel substat arrays normalized to length 4, so a
        // hand-edited or partial save can never produce a piece
        // the gear UI or the bonus aggregation chokes on. (The
        // wearer-exists check lives in TryLoad, which has the
        // loaded Heroes list.)
        private List<GearPiece> ValidateGear(List<GearPiece> saved)
        {
            var result = new List<GearPiece>();
            if (saved == null) return result;
            foreach (var p in saved)
            {
                if (p == null) continue;
                var piece = new GearPiece
                {
                    Id = p.Id,
                    Slot = Math.Max(0, Math.Min(5, p.Slot)),
                    Star = Math.Max(1, Math.Min(4, p.Star)),
                    Level = Math.Max(0, Math.Min(GearService.MaxGearLevel, p.Level)),
                    SetId = Math.Max(0, p.SetId),
                    Locked = p.Locked,
                    EquippedHero = p.EquippedHero,
                    PrimaryStat = Math.Max(0, Math.Min(5, p.PrimaryStat)),
                    PrimaryPercent = p.PrimaryPercent,
                    SubStats = new int[4],
                    SubPercents = new bool[4],
                    SubValues = new float[4],
                    SubBoosts = new int[4]
                };
                for (int i = 0; i < 4; i++)
                {
                    if (p.SubStats != null && i < p.SubStats.Length)
                        piece.SubStats[i] = Math.Max(0, Math.Min(5, p.SubStats[i]));
                    if (p.SubPercents != null && i < p.SubPercents.Length)
                        piece.SubPercents[i] = p.SubPercents[i];
                    if (p.SubValues != null && i < p.SubValues.Length)
                        piece.SubValues[i] = Math.Max(0f, p.SubValues[i]);
                    if (p.SubBoosts != null && i < p.SubBoosts.Length)
                        piece.SubBoosts[i] = Math.Max(0, Math.Min(3, p.SubBoosts[i]));
                }
                result.Add(piece);
            }
            return result;
        }

        private int[] ValidateResearchLevels(int[] saved)
        {
            var result = new int[10];
            if (saved == null) return result;
            int count = Math.Min(saved.Length, 10);
            for (int i = 0; i < count; i++) result[i] = Math.Max(0, Math.Min(saved[i], 5));
            return result;
        }

        // Map excursions (2026-11-09): one regen timestamp per resource
        // node. Old saves have no field (null) and load as all available.
        // Only keep parseable UTC timestamps; anything else means available.
        private string[] ValidateNodeRegenUtc(string[] saved)
        {
            var result = new string[18];
            if (saved == null) return result;
            int count = Math.Min(saved.Length, 18);
            for (int i = 0; i < count; i++)
            {
                string s = saved[i];
                if (string.IsNullOrEmpty(s)) { result[i] = ""; continue; }
                result[i] = DateTime.TryParse(s, null, DateTimeStyles.RoundtripKind, out _)
                    ? s
                    : "";
            }
            return result;
        }

        // Node occupation (2026-11-09): -1 means no occupation. A
        // claimed node needs a parseable UTC end time, otherwise the
        // occupation is dropped (the node reads as available).
        private int ValidateOccupiedNode(int index, string endUtc)
        {
            if (index < 0 || index > 17) return -1;
            if (string.IsNullOrEmpty(endUtc)) return -1;
            if (!DateTime.TryParse(endUtc, null, DateTimeStyles.RoundtripKind, out _)) return -1;
            return index;
        }

        // Per-slot occupation arrays (one per standing army —
        // 3 since 2026-11-12): copy a GameState array into a
        // SaveData array of exactly MaxArmies slots, padding
        // with the slot's empty value.
        private static int[] CopyIntSlots(int[] source, int emptyValue)
        {
            var result = new int[GameState.MaxArmies];
            for (int i = 0; i < GameState.MaxArmies; i++)
                result[i] = source != null && i < source.Length ? source[i] : emptyValue;
            return result;
        }

        private static string[] CopyStringSlots(string[] source)
        {
            var result = new string[GameState.MaxArmies];
            for (int i = 0; i < GameState.MaxArmies; i++)
                result[i] = source != null && i < source.Length && source[i] != null ? source[i] : "";
            return result;
        }

        private static float[] CopyFloatSlots(float[] source)
        {
            var result = new float[GameState.MaxArmies];
            for (int i = 0; i < GameState.MaxArmies; i++)
                result[i] = source != null && i < source.Length ? source[i] : 0f;
            return result;
        }

        private static float SlotValue(float[] values, int slot, float fallback)
        {
            return values != null && slot < values.Length ? values[slot] : fallback;
        }

        private static int SlotValue(int[] values, int slot, int fallback)
        {
            return values != null && slot < values.Length ? values[slot] : fallback;
        }

        private static string SlotValue(string[] values, int slot, string fallback)
        {
            return values != null && slot < values.Length && values[slot] != null
                ? values[slot]
                : (fallback ?? "");
        }

        // Fill the state's per-slot occupations from a save: prefer
        // the two-armies arrays; slot 0 falls back to the legacy
        // singular fields so a farm in progress in an older save is
        // migrated, not lost.
        private void ApplyOccupations(SaveData data, GameState state)
        {
            // One slot per standing army (3 since 2026-11-12);
            // legacy singular fields still feed slot 0.
            for (int slot = 0; slot < GameState.MaxArmies; slot++)
            {
                int index = SlotValue(data.OccupiedNodeIndices, slot, slot == 0 ? data.OccupiedNodeIndex : -1);
                string end = SlotValue(data.OccupationEndUtcs, slot, slot == 0 ? data.OccupationEndUtc : "");
                int amount = SlotValue(data.OccupationAmounts, slot, slot == 0 ? data.OccupationAmount : 0);
                int kind = SlotValue(data.OccupationKinds, slot, slot == 0 ? data.OccupationKind : 0);
                int troops = SlotValue(data.OccupationTroopCounts, slot, slot == 0 ? data.OccupationTroops : 0);
                state.OccupiedNodeIndex[slot] = ValidateOccupiedNode(index, end);
                state.OccupationEndUtc[slot] = end ?? "";
                state.OccupationAmount[slot] = Math.Max(0, amount);
                state.OccupationKind[slot] = Math.Max(0, Math.Min(kind, 2));
                state.OccupationTroops[slot] = Math.Max(0, Math.Min(troops, 8));
            }
        }

        // March records (2026-11-26): fill the state's per-slot
        // march fields from a save. A slot whose phase reads 0
        // (or whose save predates march persistence) is home.
        private void ApplyMarches(SaveData data, GameState state)
        {
            for (int slot = 0; slot < GameState.MaxArmies; slot++)
            {
                state.MarchPhase[slot] = Math.Max(0, Math.Min(SlotValue(data.MarchPhases, slot, 0), 2));
                state.MarchTargetKind[slot] = SlotValue(data.MarchTargetKinds, slot, 0);
                state.MarchTargetIndex[slot] = SlotValue(data.MarchTargetIndices, slot, -1);
                state.MarchTargetTier[slot] = SlotValue(data.MarchTargetTiers, slot, 0);
                state.MarchFromX[slot] = SlotValue(data.MarchFromXs, slot, 0f);
                state.MarchFromZ[slot] = SlotValue(data.MarchFromZs, slot, 0f);
                state.MarchToX[slot] = SlotValue(data.MarchToXs, slot, 0f);
                state.MarchToZ[slot] = SlotValue(data.MarchToZs, slot, 0f);
                state.MarchDepartUtc[slot] = SlotValue(data.MarchDepartUtcs, slot, "");
                state.MarchArriveUtc[slot] = SlotValue(data.MarchArriveUtcs, slot, "");
                state.MarchSquadSerials[slot] = new List<int>();
                if (data.MarchSquads != null && slot < data.MarchSquads.Length
                    && data.MarchSquads[slot] != null && data.MarchSquads[slot].Serials != null)
                {
                    foreach (int serial in data.MarchSquads[slot].Serials)
                        if (serial > 0) state.MarchSquadSerials[slot].Add(serial);
                }
            }
        }

        private int ValidateActiveResearch(SaveData data)
        {
            if (data.ActiveResearchId < 0 || data.ActiveResearchId > 9) return -1;
            if (data.ActiveResearchTargetLevel < 1 || data.ActiveResearchTargetLevel > 5) return -1;
            if (string.IsNullOrEmpty(data.ActiveResearchFinishUtc)) return -1;
            // Same UTC round-trip pitfall as ResearchService: plain
            // TryParse would shift the finish to local time.
            if (!DateTime.TryParse(data.ActiveResearchFinishUtc, null, DateTimeStyles.RoundtripKind, out _)) return -1;
            return data.ActiveResearchId;
        }

        // Construction validation (2026-12-12), mirroring
        // ValidateActiveResearch: a corrupt in-progress build
        // drops to "nothing under construction" rather than
        // blocking upgrades forever.
        private int ValidateConstruction(SaveData data)
        {
            if (data.ConstructionBuildingId < 0 || data.ConstructionBuildingId > 8) return -1;
            if (data.ConstructionTargetLevel < 2 || data.ConstructionTargetLevel > 30) return -1;
            if (string.IsNullOrEmpty(data.ConstructionFinishUtc)) return -1;
            if (!DateTime.TryParse(data.ConstructionFinishUtc, null, DateTimeStyles.RoundtripKind, out _)) return -1;
            return data.ConstructionBuildingId;
        }

        // Daily Directives (2026-12-12): fixed four slots;
        // missing or short arrays load zeroed, values clamp.
        private int[] ValidateDirectiveProgress(int[] progress)
        {
            var result = new int[4];
            if (progress == null) return result;
            for (int i = 0; i < result.Length && i < progress.Length; i++)
                result[i] = Math.Max(0, Math.Min(progress[i], 99));
            return result;
        }

        private bool[] ValidateDirectiveClaimed(bool[] claimed)
        {
            var result = new bool[4];
            if (claimed == null) return result;
            for (int i = 0; i < result.Length && i < claimed.Length; i++)
                result[i] = claimed[i];
            return result;
        }

        // Hero skill ranks (2026-12-12): fixed twelve slots
        // by HeroSkillId; missing or short arrays load
        // zeroed (all Rank 1), values clamp to 0..3 where
        // 0 itself means Rank 1 (see GameState.SkillRanks).
        private int[] ValidateSkillRanks(int[] ranks)
        {
            var result = new int[12];
            if (ranks == null) return result;
            for (int i = 0; i < result.Length && i < ranks.Length; i++)
                result[i] = Math.Max(0, Math.Min(ranks[i], 3));
            return result;
        }

        // Phase 2 saves have no Army field (null after JSON load), which
        // correctly loads as an empty army. Drop invalid entries, never
        // a whole save, and clamp levels/XP into valid ranges.
        private List<OwnedUnit> ValidateArmy(List<OwnedUnit> army)
        {
            var result = new List<OwnedUnit>();
            if (army == null) return result;
            foreach (var unit in army)
            {
                if (unit == null) continue;
                int id = (int)unit.Id;
                // Valid UnitIds: 0-8 regular units, 9-11 heroes,
                // 12-20 the tier 4-6 units (2026-11-10), 21 the
                // Medic hero (2026-11-15). Anything else is
                // dropped, never a whole save.
                if (id < 0 || id > 21)
                {
                    // Phase 6 fix (S4): §9 asks for a warning on drop.
                    Debug.LogWarning($"[Lunar Dominion] Dropped unknown unit ID {id} from save.");
                    continue;
                }
                result.Add(new OwnedUnit
                {
                    Id = unit.Id,
                    Level = Math.Max(1, Math.Min(unit.Level, _balance.MaxUnitLevel)),
                    XP = Math.Max(0, unit.XP),
                    Serial = unit.Serial
                });
            }
            return result;
        }

        // Standing armies (2026-11-12): rosters persist as unit
        // serials. A roster entry whose unit no longer exists is
        // dropped on load, never the whole save.
        private static SaveData.RosterSlot[] SerializeRosters(GameState state)
        {
            var result = new SaveData.RosterSlot[GameState.MaxArmies];
            for (int army = 0; army < GameState.MaxArmies; army++)
            {
                var roster = state.GetRoster(army);
                var serials = new System.Collections.Generic.List<int>();
                if (roster != null)
                {
                    foreach (var unit in roster)
                    {
                        if (unit != null && unit.Serial > 0) serials.Add(unit.Serial);
                    }
                }
                result[army] = new SaveData.RosterSlot { Serials = serials.ToArray() };
            }
            return result;
        }

        // March squads (2026-11-26): the per-slot serial lists
        // ride in RosterSlot wrappers for the same JsonUtility
        // reason as the army rosters above.
        private static SaveData.RosterSlot[] SerializeMarchSquads(GameState state)
        {
            var result = new SaveData.RosterSlot[GameState.MaxArmies];
            for (int slot = 0; slot < GameState.MaxArmies; slot++)
            {
                var serials = state.MarchSquadSerials != null && slot < state.MarchSquadSerials.Length
                    && state.MarchSquadSerials[slot] != null
                    ? state.MarchSquadSerials[slot].ToArray()
                    : new int[0];
                result[slot] = new SaveData.RosterSlot { Serials = serials };
            }
            return result;
        }

        private static void ResolveRosters(SaveData data, GameState state)
        {
            state.ArmyRosters = new System.Collections.Generic.List<OwnedUnit>[GameState.MaxArmies];
            if (data.ArmyRosters == null) return;
            var bySerial = new System.Collections.Generic.Dictionary<int, OwnedUnit>();
            foreach (var list in new[] { state.Army, state.Injured, state.Heroes })
            {
                foreach (var unit in list)
                {
                    if (unit.Serial > 0 && !bySerial.ContainsKey(unit.Serial))
                        bySerial[unit.Serial] = unit;
                }
            }
            var claimed = new System.Collections.Generic.HashSet<int>();
            for (int army = 0; army < GameState.MaxArmies && army < data.ArmyRosters.Length; army++)
            {
                var roster = state.GetRoster(army);
                var slot = data.ArmyRosters[army];
                if (slot == null || slot.Serials == null) continue;
                var serials = slot.Serials;
                int heroes = 0;
                foreach (int serial in serials)
                {
                    if (roster.Count >= state.ArmySlotCap) break;
                    if (claimed.Contains(serial)) continue;
                    if (!bySerial.TryGetValue(serial, out var unit)) continue;
                    bool isHero = unit.Id == UnitId.HeroReyes || unit.Id == UnitId.HeroVega || unit.Id == UnitId.HeroOkafor
                        || unit.Id == UnitId.HeroWard;
                    if (isHero && heroes >= 1) continue;
                    roster.Add(unit);
                    claimed.Add(serial);
                    if (isHero) heroes++;
                }
            }
        }

        public void DeleteSave()
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
            if (File.Exists(PendingSavePath)) File.Delete(PendingSavePath);
        }
    }
}
