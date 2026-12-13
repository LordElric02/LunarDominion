using System;
using System.Collections.Generic;
using System.Globalization;
using LunarDominion.Core;
using LunarDominion.Directives;
using LunarDominion.Economy;
using LunarDominion.Progression;
using LunarDominion.Research;
using LunarDominion.Expeditions;
using LunarDominion.Gear;
using LunarDominion.Boss;
using LunarDominion.Save;
using LunarDominion.Units;
using UnityEngine;

namespace LunarDominion
{
    /// <summary>Thin composition root (GDD §7, rule 3). Wires services together,
    /// ticks production, and saves on pause/quit. Contains no balance formulas
    /// and no UI layout — those live in services and views.</summary>
    public class GameController : MonoBehaviour
    {
        [Header("Assign in Inspector (optional — defaults are created if empty)")]
        public BalanceData Balance;
        public List<BuildingDefinition> BuildingDefinitions;
        public List<UnitDefinition> UnitDefinitions;
        public List<EncounterDefinition> EncounterDefinitions;
        public List<ResearchDefinition> ResearchDefinitions;

        public GameState State { get; private set; }
        public EconomyService Economy { get; private set; }
        public ProductionService Production { get; private set; }
        public EnergyService Energy { get; private set; }
        public ProgressionService Progression { get; private set; }
        public PowerService Power { get; private set; }
        public PlayerLevelService PlayerLevel { get; private set; }
        public RecruitmentService Recruitment { get; private set; }
        public ExpeditionService Expeditions { get; private set; }
        public HospitalService Hospital { get; private set; }
        public ResearchService Research { get; private set; }
        public ConstructionService Construction { get; private set; }
        public SpeedupService Speedup { get; private set; }
        public DirectivesService Directives { get; private set; }
        public GearService Gear { get; private set; }
        public SkillProgressService SkillProgress { get; private set; }
        public SaveService Save { get; private set; }

        public event Action OnStateChanged;

        /// <summary>Raised at the end of ResetGame, after the
        /// state and every service have been replaced — holders
        /// of the OLD service instances (Bootstrap's map
        /// excursion service) rebuild against the new ones
        /// (2026-11-29).</summary>
        public event Action OnReset;

        private float _tickTimer;

        private void Awake()
        {
            if (Balance == null) Balance = BalanceData.Default();
            if (BuildingDefinitions == null || BuildingDefinitions.Count == 0)
                BuildingDefinitions = BuildingCatalog.CreateDefaultDefinitions();
            if (UnitDefinitions == null || UnitDefinitions.Count == 0)
                UnitDefinitions = UnitCatalog.CreateDefaultDefinitions();
            if (EncounterDefinitions == null || EncounterDefinitions.Count == 0)
                EncounterDefinitions = EncounterCatalog.CreateDefaultEncounters();
            if (ResearchDefinitions == null || ResearchDefinitions.Count == 0)
                ResearchDefinitions = ResearchCatalog.CreateDefaultDefinitions();

            Save = new SaveService(Balance);
            if (!Save.TryLoad(out var loaded, out _))
            {
                State = Save.NewGame();
            }
            else
            {
                State = loaded;
            }

            Economy = new EconomyService(State, Balance);
            Economy.NexusDefinition = BuildingDefinitions.Find(d => d.IsCommandNexus);
            Economy.BuildingDefinitions = BuildingDefinitions;
            Research = new ResearchService(State, Economy, Balance, ResearchDefinitions);
            Economy.Research = Research;
            Production = new ProductionService(State, Economy, Balance, Research);
            Energy = new EnergyService(State, Balance);
            Progression = new ProgressionService(State, Economy, Balance);
            Construction = new ConstructionService(State, Economy, Progression);
            Speedup = new SpeedupService(State, Construction, Research);
            Directives = new DirectivesService(State, Economy, Energy);
            Power = new PowerService(State, UnitDefinitions);
            PlayerLevel = new PlayerLevelService(State);
            Recruitment = new RecruitmentService(State, Economy, BuildingDefinitions);
            Gear = new GearService(State);
            SkillProgress = new SkillProgressService(State, Gear);
            Expeditions = new ExpeditionService(State, Economy, Energy, Balance, UnitDefinitions, Research, Gear);
            Hospital = new HospitalService(State, Economy, UnitDefinitions);

            // A research timer may have finished while the game was closed.
            bool researchDone = Research.TryComplete(DateTime.UtcNow, out _);
            // A construction timer may have finished, too
            // (2026-12-12) — the level lands on load, like
            // research, and either completion feeds the Forward
            // Motion directive.
            bool constructionDone = Construction.TryComplete(DateTime.UtcNow, out _);
            Directives.EnsureToday();
            if (researchDone || constructionDone) Directives.NoteTimerFinished();

            // Apply offline production now that Economy exists.
            // RoundtripKind, same UTC pitfall as ResearchService:
            // plain TryParse would shift the last-save time to local
            // time and over-credit offline production by 5-6 hours.
            if (DateTime.TryParse(State.LastSaveTimeUtc, null, DateTimeStyles.RoundtripKind, out var parsedLastSave))
            {
                // Only apply if this was a loaded save, not a fresh game.
                if (!string.IsNullOrEmpty(State.LastSaveTimeUtc))
                    Production.ApplyOfflineProduction(BuildingDefinitions, parsedLastSave, DateTime.UtcNow);
            }

            Energy.RefillIfNewDay(DateTime.Now);
            Economy.ClampResources();
            Debug.Log($"[Lunar Dominion] Started. PrototypeInstantBuild={Balance.PrototypeInstantBuild}, Nexus Lv {State.NexusLevel}");
        }

        private void Update()
        {
            // Production tick: once per second, in hours.
            _tickTimer += Time.deltaTime;
            if (_tickTimer >= 1f)
            {
                Production.Tick(_tickTimer / 3600f, BuildingDefinitions);
                _tickTimer = 0f;
                // Research timers complete in real time, checked here
                // once a second, and are saved when they complete.
                // Construction timers ride the same tick (2026-12-12),
                // and either completion feeds the Forward Motion
                // directive. The directives day also rolls here, so a
                // session crossing midnight starts the new set.
                bool changed = false;
                if (Research != null && Research.TryComplete(DateTime.UtcNow, out _))
                {
                    Directives?.NoteTimerFinished();
                    changed = true;
                }
                if (Construction != null && Construction.TryComplete(DateTime.UtcNow, out _))
                {
                    Directives?.NoteTimerFinished();
                    changed = true;
                }
                if (Directives != null && Directives.EnsureToday()) changed = true;
                if (changed) SaveGame();
                OnStateChanged?.Invoke();
            }
        }

        public void NotifyChanged()
        {
            OnStateChanged?.Invoke();
        }

        // Set by the Bootstrap for exactly one hand-off: when
        // the account layer has replaced the local game (the
        // player chose the account save, or deleted the
        // account), the outgoing session must not save again —
        // its pause/quit autosaves would overwrite the
        // incoming game, or resurrect the deleted one, while
        // the scene reloads around it. The new scene's
        // Bootstrap clears the flag before creating its
        // controller, so the new session saves normally.
        public static bool SuppressSaves;

        public void SaveGame()
        {
            if (SuppressSaves) return;
            Save.Save(State);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveGame();
        }

        private void OnApplicationQuit()
        {
            SaveGame();
        }

        // Dev / test helpers. Called only by DevHUDView, never by gameplay UI.
        public void GrantResources(int biomass, int alloy, int helium3)
        {
            Economy.Earn(new ResourceCost(biomass, alloy, helium3));
            NotifyChanged();
        }

        public void GrantEnergy(int amount)
        {
            Energy.Grant(amount);
            NotifyChanged();
        }

        /// <summary>Dev / test helper (2026-11-10): reset the boss ladder
        /// to Level 1 (BossLevelDefeated = 0) so the ladder can be
        /// re-tested from the start. Called only by DevHUDView, never by
        /// gameplay UI. The boss never vanishes now, so there is no
        /// respawn timer to clear — this just resets the level.</summary>
        public void ResetBoss()
        {
            State.BossLevelDefeated = 0;
            State.BossRespawnUtc = "";
            SaveGame();
            NotifyChanged();
        }

        public void ResetGame()
        {
            Save.DeleteSave();
            State = Save.NewGame();
            Economy = new EconomyService(State, Balance);
            Economy.NexusDefinition = BuildingDefinitions.Find(d => d.IsCommandNexus);
            Economy.BuildingDefinitions = BuildingDefinitions;
            Research = new ResearchService(State, Economy, Balance, ResearchDefinitions);
            Economy.Research = Research;
            Production = new ProductionService(State, Economy, Balance, Research);
            Energy = new EnergyService(State, Balance);
            Progression = new ProgressionService(State, Economy, Balance);
            Construction = new ConstructionService(State, Economy, Progression);
            Speedup = new SpeedupService(State, Construction, Research);
            Directives = new DirectivesService(State, Economy, Energy);
            Power = new PowerService(State, UnitDefinitions);
            PlayerLevel = new PlayerLevelService(State);
            Recruitment = new RecruitmentService(State, Economy, BuildingDefinitions);
            Gear = new GearService(State);
            SkillProgress = new SkillProgressService(State, Gear);
            Expeditions = new ExpeditionService(State, Economy, Energy, Balance, UnitDefinitions, Research, Gear);
            Hospital = new HospitalService(State, Economy, UnitDefinitions);
            NotifyChanged();
            OnReset?.Invoke();
        }
    }
}
