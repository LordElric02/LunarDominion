using System;
using System.Globalization;
using LunarDominion.Core;
using LunarDominion.Economy;

namespace LunarDominion.Progression
{
    /// <summary>Construction timers (2026-12-12, Patrick):
    /// building UPGRADES run on a real-time timer, one at a
    /// time, exactly the research pattern — pay at start, the
    /// level applies when the finish time passes, whether the
    /// game was open or closed, and TryComplete is what turns
    /// a finished timer into a level. First builds (level
    /// 0 -> 1) stay INSTANT through ProgressionService: Tour
    /// 2's Lab beat completes on the Lab reaching level 1, and
    /// a timer there would stall the tour for its whole
    /// duration. While an upgrade runs, the building keeps
    /// working at its current level; gates in
    /// ProgressionService.CheckUpgrade read the current level,
    /// so nothing else needs to know a timer is running.
    /// Durations: 1 minute x target level (L10 = 10 min,
    /// L30 = 30 min).</summary>
    public class ConstructionService
    {
        private readonly GameState _state;
        private readonly EconomyService _economy;
        private readonly ProgressionService _progression;

        public ConstructionService(GameState state, EconomyService economy,
            ProgressionService progression)
        {
            _state = state;
            _economy = economy;
            _progression = progression;
        }

        public bool IsConstructing => _state.ConstructionBuildingId >= 0;

        public BuildingId ActiveBuilding => (BuildingId)_state.ConstructionBuildingId;

        public int ActiveTargetLevel => _state.ConstructionTargetLevel;

        public static int TimerMinutesForLevel(int targetLevel)
        {
            return Math.Max(1, targetLevel);
        }

        // Same UTC round-trip rule as ResearchService: plain
        // TryParse would shift the finish to local time and
        // complete the build hours early.
        public static bool TryParseFinishUtc(string text, out DateTime finish)
        {
            return DateTime.TryParse(text, null, DateTimeStyles.RoundtripKind, out finish);
        }

        public double RemainingSeconds(DateTime nowUtc)
        {
            if (!IsConstructing) return 0;
            if (!TryParseFinishUtc(_state.ConstructionFinishUtc, out var finish)) return 0;
            return Math.Max(0, (finish - nowUtc).TotalSeconds);
        }

        public string RemainingText(DateTime nowUtc)
        {
            int seconds = (int)Math.Ceiling(RemainingSeconds(nowUtc));
            return $"{seconds / 60:D2}:{seconds % 60:D2}";
        }

        /// <summary>Start an upgrade timer. First builds do
        /// NOT come through here — the panel routes level 0
        /// to ProgressionService.TryUpgrade, which is instant.
        /// Returns false with a reason when the upgrade cannot
        /// start (gates, resources, or another build running).</summary>
        public bool StartConstruction(BuildingDefinition def, out string reason)
        {
            reason = "";
            if (def == null) { reason = "No building selected."; return false; }
            if (IsConstructing)
            {
                reason = "Construction already in progress — one build at a time.";
                return false;
            }
            int level = _state.GetLevel(def.Id);
            if (level <= 0)
            {
                reason = "First builds are instant — use the build action.";
                return false;
            }
            var status = _progression.CheckUpgrade(def, out var cost, out reason);
            if (status != UpgradeStatus.CanUpgrade) return false;
            if (!_economy.Spend(cost)) { reason = "Not enough resources."; return false; }
            int target = level + 1;
            _state.ConstructionBuildingId = (int)def.Id;
            _state.ConstructionTargetLevel = target;
            _state.ConstructionFinishUtc = DateTime.UtcNow
                .AddMinutes(TimerMinutesForLevel(target)).ToString("o");
            reason = $"{def.DisplayName} upgrading to level {target} — {TimerMinutesForLevel(target)} min.";
            return true;
        }

        /// <summary>Apply a finished timer. Returns true only
        /// when a level was actually granted by this call.</summary>
        public bool TryComplete(DateTime nowUtc, out BuildingId completed)
        {
            completed = BuildingId.CommandNexus;
            if (!IsConstructing) return false;
            if (!TryParseFinishUtc(_state.ConstructionFinishUtc, out var finish))
            {
                // Corrupt finish time: drop the build rather
                // than blocking construction forever (the cost
                // stays spent, same rule as research).
                ClearActive();
                return false;
            }
            if (nowUtc < finish) return false;
            var id = ActiveBuilding;
            int target = _state.ConstructionTargetLevel;
            ClearActive();
            if (target < 2 || target > 30) return false;
            // The level only ever moves UP to the target: a
            // build started before a DEV reset could otherwise
            // drag a higher level back down.
            if (_state.GetLevel(id) < target) _state.SetLevel(id, target);
            completed = id;
            return true;
        }

        /// <summary>Cut minutes off the running build
        /// (speedup chips). Overshooting is fine — the next
        /// TryComplete grants the level. Returns false when
        /// nothing is under construction.</summary>
        public bool ApplySpeedup(int minutes)
        {
            if (!IsConstructing || minutes <= 0) return false;
            if (!TryParseFinishUtc(_state.ConstructionFinishUtc, out var finish)) return false;
            _state.ConstructionFinishUtc = finish.AddMinutes(-minutes).ToString("o");
            return true;
        }

        private void ClearActive()
        {
            _state.ConstructionBuildingId = -1;
            _state.ConstructionTargetLevel = 0;
            _state.ConstructionFinishUtc = "";
        }
    }
}
