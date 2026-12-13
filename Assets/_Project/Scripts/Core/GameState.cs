using System;
using System.Collections.Generic;
using LunarDominion.Gear;

namespace LunarDominion.Core
{
    /// <summary>Runtime game state. Plain data — no UnityEngine dependencies
    /// except through SaveService, so services stay testable.</summary>
    [Serializable]
    public class GameState
    {
        public int Biomass;
        public int Alloy;
        public int Helium3;
        public int Energy;

        // Energy reserve (energy economy, 2026-11-28): earned
        // and bought energy sits ABOVE the daily bar cap here.
        // It never expires, the midnight refill and the clamps
        // never touch it, and it is spent only after the bar
        // runs dry. Old saves load it at 0.
        public int EnergyReserve;

        /// <summary>Everything a fight can draw on: the daily
        /// bar plus the reserve.</summary>
        public int TotalEnergy => Energy + EnergyReserve;

        // The player's chosen name (2026-11-24, ahead of the
        // Firebase account work — this becomes the account
        // display name). Empty until the player sets one from
        // the TopBar; EffectiveUsername is what the UI shows.
        public string Username = "";

        public string EffectiveUsername =>
            string.IsNullOrWhiteSpace(Username) ? "Commander" : Username.Trim();

        // Save lineage ID (2026-11-26): a GUID minted once when
        // a game is created (or when a pre-ID save first loads)
        // and carried in every save of that game forever. The
        // cloud merge safeguard compares IDs, not names, so
        // renaming the player no longer reads as a different
        // game; two games that merely share a name (two fresh
        // "Commander" starts) still read as different games.
        public string SaveId = "";

        // Indexed by (int)BuildingId. All buildings start at level 1 once unlocked;
        // locked buildings are stored as 0 and shown as locked in the UI.
        // Research Lab (2026-11-01) is index 7; Hospital (2026-11-09) is
        // index 8. Old saves with fewer entries load the missing ones at 0.
        public int[] BuildingLevels = new int[9];

        // Research (2026-11-01), indexed by (int)ResearchId. One active
        // research at a time: -1 means none in progress.
        public int[] ResearchLevels = new int[10];
        public int ActiveResearchId = -1;
        public int ActiveResearchTargetLevel;
        public string ActiveResearchFinishUtc = "";

        // Construction (2026-12-12, Patrick): building UPGRADES
        // run on a real-time timer, one at a time, mirroring
        // research — pay at start, the level applies when the
        // finish time passes (ConstructionService). First builds
        // (level 0 -> 1) stay instant: Tour 2's Lab beat waits
        // on the Lab reaching level 1, and a timer there would
        // stall the tour. -1 = nothing under construction.
        public int ConstructionBuildingId = -1;
        public int ConstructionTargetLevel;
        public string ConstructionFinishUtc = "";

        // Speedup chips (2026-12-12, Patrick): consumable
        // time cuts for the two timer systems (construction
        // and research), in 5- and 15-minute denominations.
        // Earned from Daily Directives and bought in the Shop;
        // spent from the building panel / research screen.
        // Old saves load at 0.
        public int SpeedupChips5;
        public int SpeedupChips15;

        // Daily Directives (2026-12-12, Patrick): the day's
        // four structured goals (DirectivesService). The date
        // stamp follows the LastEnergyDate convention (local
        // "yyyy-MM-dd"); a new day zeroes progress and claims.
        // Indexed by (int)DirectiveId. Old saves load with an
        // empty stamp = a fresh set on first play.
        public string DirectivesDate = "";
        public int[] DirectiveProgress = new int[4];
        public bool[] DirectiveClaimed = new bool[4];
        public bool DirectiveBonusClaimed;

        // Hero skill ranks (2026-12-12, Patrick): one entry
        // per HeroSkillId (12), the hero's rank in that
        // skill. 0 means Rank 1 — the value every save
        // written before this feature carries — and
        // SkillProgressService.RankOf is the only reader, so
        // the 0-is-1 convention lives in exactly one place.
        public int[] SkillRanks = new int[12];

        // One entry per recruited unit instance (Phase 3). Units are
        // tracked individually so Phase 4 XP/levels can differ per unit.
        public List<OwnedUnit> Army = new List<OwnedUnit>();

        // Hospital (2026-11-09): units that fell in battle are injured,
        // not dead — they move here from the Army and cannot fight until
        // healed in the Hospital (see HospitalService). They keep their
        // level and XP. Old saves load with an empty list. Future: a
        // permadeath encounter type (e.g. attacking a base) will remove
        // its casualties permanently instead of injuring them — that
        // branch lives where casualties are applied (ExpeditionService).
        public List<OwnedUnit> Injured = new List<OwnedUnit>();

        // Heroes (2026-11-10): named characters (Reyes, Vega, Okafor),
        // one of each, max 3. They live here, separate from the Army —
        // they fight bosses in the lair view, and march with the army
        // in map squads (2026-11-10) where they gain XP from camp
        // fights. They keep their level and XP like army units. Old
        // saves load with an empty list. Injured heroes go to the
        // Injured list (shared with army units) and heal back here,
        // not to the Army.
        public List<OwnedUnit> Heroes = new List<OwnedUnit>();

        public string LastEnergyDate = "";
        public string LastSaveTimeUtc = "";

        // Map excursions (2026-11-09): one regen timestamp per resource
        // node (18 nodes, in ExteriorView NodeDefs order, indices 0-17).
        // "" = available. UTC round-trip format, same as
        // ActiveResearchFinishUtc. Old saves load with all "" (available).
        public string[] NodeRegenUtc = new string[18];

        // Resource node levels (2026-11-16): NodeLevel[i] is node
        // i's current level (1-6; 0 = never rolled). Rolled fresh
        // by Nexus level whenever the node regenerates after a
        // harvest (MapExcursionService.RollNodeLevel), so the node
        // field grows with the player like the camp field. The
        // yield multiplier lives in ExteriorView (the view prices
        // the node's Amount from the mirrored level).
        public int[] NodeLevel = new int[18];

        // Enemy camp field (2026-11-10, replaces the 3-camp system):
        // 36 camp slots spread across the map. CampSlotTier[i] is the
        // tier of the camp in slot i (0 = empty, waiting to respawn);
        // CampSlotRespawnUtc[i] is when an empty slot refills ("" =
        // not waiting). A slot's tier is rolled fresh on every spawn,
        // weighted by Nexus level (see MapExcursionService), so the
        // field grows with the player. Old saves load with all 0/""
        // and the whole field is populated on first sync.
        public int[] CampSlotTier = new int[36];
        public string[] CampSlotRespawnUtc = new string[36];

        // Boss lair (2026-11-09, redesigned 2026-11-10): the War Robot
        // boss. BossLevelDefeated = the highest boss level beaten
        // (0 = none yet, up to MaxBossLevel 15). Defeating a level
        // unlocks the next; the boss NEVER vanishes now (2026-11-10) —
        // the player can fight any unlocked level at will, energy
        // permitting. BossRespawnUtc is a leftover from the old
        // vanish/respawn design and is no longer used (always "").
        public string BossRespawnUtc = "";
        public int BossLevelDefeated = 0;

        // Leaderboards (2026-11-24): Robot Lair Damage career
        // totals. LairDamageScore is the ranked number; the two
        // damage totals are its breakdown. Points per fight =
        // (boss damage + drone damage) x boss level — see
        // LeaderboardService.
        public int LairDamageScore;
        public int LairBossDamage;
        public int LairDroneDamage;

        // Node occupation (2026-11-09; per army slot 2026-11-11): an
        // army farms a node for a real-time duration (120 min / troops
        // sent) instead of collecting instantly. Arrays are per army
        // slot (0 = Army 1, 1 = Army 2 — two armies, gated at Nexus
        // 10). -1 = that army is not farming. Kind is the resource
        // (0 Biomass, 1 Alloy, 2 Helium-3 — the MapPointKind order
        // without Camp). End is UTC round-trip. Persisted so an
        // occupation survives an app restart; if the end time passes
        // while the app is closed, the harvest is granted on the
        // next load.
        public int[] OccupiedNodeIndex = { -1, -1, -1 };
        public string[] OccupationEndUtc = { "", "", "" };
        public int[] OccupationAmount = new int[MaxArmies];
        public int[] OccupationKind = new int[MaxArmies];
        public int[] OccupationTroops = new int[MaxArmies];

        // March record (2026-11-26, Patrick): an army sent out
        // keeps travelling while the app is closed, so each leg
        // of an excursion is persisted as it starts — phase
        // (0 = home, 1 = outbound, 2 = returning), the target
        // point (MapPointKind + Index + camp tier at send time),
        // the leg's endpoints (XZ; Y is terrain), its depart /
        // arrive UTC, and the squad as unit serials (the roster
        // snapshot StartExcursion took, in save-stable form).
        // On load, MapExcursionService.RestoreMarches replays
        // the record against the clock: still travelling →
        // resume mid-route; arrived while closed → the fight
        // or occupation resolves with its true times, chaining
        // into the return leg or home as needed.
        public int[] MarchPhase = new int[MaxArmies];
        public int[] MarchTargetKind = new int[MaxArmies];
        public int[] MarchTargetIndex = { -1, -1, -1 };
        public int[] MarchTargetTier = new int[MaxArmies];
        public float[] MarchFromX = new float[MaxArmies];
        public float[] MarchFromZ = new float[MaxArmies];
        public float[] MarchToX = new float[MaxArmies];
        public float[] MarchToZ = new float[MaxArmies];
        public string[] MarchDepartUtc = { "", "", "" };
        public string[] MarchArriveUtc = { "", "", "" };
        public List<int>[] MarchSquadSerials = new List<int>[MaxArmies];

        // Standing armies (2026-11-12, Patrick — replaces the
        // send-time squads): up to MaxArmies standing armies are
        // built in the Army tab — a hero pick plus assigned
        // troops — and the player picks which army to send from
        // the map. The count is data-driven (gates array) so
        // more armies can be added later by extending the
        // arrays; MaxArmies is the current cap.
        public const int MaxArmies = 3;
        public static readonly int[] ArmyNexusGates = { 1, 10, 20 };
        // Army size by Nexus (2026-11-16, Patrick — the big-armies
        // rebalance): how many units one standing army can field.
        // 20 per army at Nexus 1-9, 40 at 10-19, 80 at 20-29, 160
        // at Nexus 30. Camp encounters scale their spawn counts
        // by the same band (ArmyBandFactor) so the tier balance
        // holds at every size, and camp XP pools scale with it.
        public static int ArmySlotCapForNexus(int nexusLevel)
        {
            if (nexusLevel >= 30) return 160;
            if (nexusLevel >= 20) return 80;
            if (nexusLevel >= 10) return 40;
            return 20;
        }

        /// <summary>How many units each standing army can field
        /// at the current Nexus level.</summary>
        public int ArmySlotCap => ArmySlotCapForNexus(NexusLevel);

        /// <summary>Camp scaling factor for the current army-size
        /// band: 1 at Nexus 1-9, doubling per band to 8 at 30.</summary>
        public static int ArmyBandFactor(int nexusLevel)
        {
            return ArmySlotCapForNexus(nexusLevel) / 20;
        }

        // One roster per army: the actual OwnedUnit instances
        // (troops from Army, at most one hero from Heroes),
        // capped at ArmySlotCap including the hero. Saved as unit
        // serials (see SaveService). Entries may be null until
        // GetRoster.
        public List<OwnedUnit>[] ArmyRosters = new List<OwnedUnit>[MaxArmies];
        public int NextUnitSerial = 1;

        // Inbox (2026-11-15, Patrick): game statuses (battle results,
        // harvests, boss reports) are delivered here instead of
        // pop-ups, so they can land while the player is on any tab.
        // Chronological order (oldest first); the view shows newest
        // first. Capped at MaxInboxMessages — the oldest are dropped.
        // InboxSeeded records that the one-time welcome message has
        // been delivered (old saves load unseeded and receive it on
        // their next launch).
        public const int MaxInboxMessages = 60;
        public List<InboxMessage> Inbox = new List<InboxMessage>();
        public bool InboxSeeded;

        // Hero gear (2026-11-28, Patrick): the gear inventory
        // (GearPiece list — equipment is a field on the piece,
        // not per-hero lists), the Salvage balance (the gear
        // currency, earned only by scrapping pieces and spent
        // only on gear levels), and the next piece id to mint.
        // Old saves load with an empty inventory and 0 Salvage.
        public List<GearPiece> GearInventory = new List<GearPiece>();
        public int Salvage;
        public int NextGearId = 1;

        // Onboarding (2026-11-28, Patrick): TutorialStep is
        // tour 1's position in the step machine. -1 = not
        // applicable — every save that predates the tour loads
        // -1, so no existing player is ever forced through it;
        // NewGame sets 0. ResearchTourStep is Tour 2's field
        // (Nexus 5): 0 = armed, 20-22 = the beats, 99 = done.
        // -1 = the save predates the field — Tour 2's trigger
        // treats it as armed anyway (Patrick 2026-12-06: his
        // phone account predates the field, and he wants the
        // tour to reach it when it crosses the gate).
        // StarterHeroId is the free starter hero picked in the
        // tour (0 = not picked yet); the pick is a new-game
        // grant, and skipping the tour jumps to it, never past.
        public int TutorialStep = -1;
        public int ResearchTourStep = -1;
        // Tour 3's field (Nexus 10, the lair): -1 = armed
        // (every save that predates the field loads -1, and
        // NewGame leaves it there too - the gate is the
        // Nexus, not the account's age), 30-35 = the beats,
        // 99 = done.
        public int LairTourStep = -1;
        public int StarterHeroId = 0;

        // Opening cinematic (2026-11-30, Patrick): -1 = the
        // cinematic never applies (every save that predates
        // it loads -1), 0 = pending (NewGame), 1 = seen or
        // skipped. Same arming pattern as TutorialStep.
        public int IntroState = -1;

        // First farm (2026-12-11, Patrick): an account's
        // first-ever node occupation runs quick (see
        // MapExcursionService.FirstFarmMinutes) so Tour 1's
        // closing beat pays its harvest inside the first
        // session instead of asking a new player to wait
        // ~13 minutes with nothing to do. False = the quick
        // farm is still waiting; BeginOccupation flips it
        // when the first farm starts.
        public bool FirstFarmQuickUsed;

        // Shop purchase limits (2026-11-30): the Starter
        // Pack's once-per-account flag and the Daily Canister
        // / War Chest stamps. Dates are local "yyyy-MM-dd"
        // strings, the LastEnergyDate convention; "" = never
        // bought. Old saves load the defaults = never bought.
        public bool ShopStarterBought;
        public string LastCanisterDate = "";
        public string LastWarChestDate = "";

        // Lair team picker (2026-11-30, Patrick): the hero
        // ids (UnitId values) of the last team picked on the
        // lair enter screen, restored on the next visit and
        // freely overridable. Empty = never picked. Old
        // saves load empty.
        public List<int> LairTeamHeroIds = new List<int>();

        /// <summary>The roster list for an army (created on first
        /// use). Null for an out-of-range army index.</summary>
        public List<OwnedUnit> GetRoster(int army)
        {
            if (army < 0 || army >= MaxArmies) return null;
            if (ArmyRosters == null) ArmyRosters = new List<OwnedUnit>[MaxArmies];
            if (ArmyRosters[army] == null) ArmyRosters[army] = new List<OwnedUnit>();
            return ArmyRosters[army];
        }

        /// <summary>True when this Nexus level unlocks the army.</summary>
        public bool ArmyUnlocked(int army)
        {
            return army >= 0 && army < MaxArmies && NexusLevel >= ArmyNexusGates[army];
        }
        public float ProductionCarryBiomass;
        public float ProductionCarryAlloy;
        public float ProductionCarryHelium3;

        public int GetLevel(BuildingId id)
        {
            int i = (int)id;
            return i >= 0 && i < BuildingLevels.Length ? BuildingLevels[i] : 0;
        }

        public void SetLevel(BuildingId id, int level)
        {
            BuildingLevels[(int)id] = level;
        }

        public int NexusLevel => GetLevel(BuildingId.CommandNexus);
    }
}
