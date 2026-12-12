using LunarDominion.Core;
using LunarDominion.Progression;
using LunarDominion.Research;

namespace LunarDominion.Economy
{
    /// <summary>Speedup chips (2026-12-12, Patrick): the
    /// consumable that makes the timer systems earnable and
    /// buyable. Two denominations live on the state (5- and
    /// 15-minute chips); spending one cuts that many minutes
    /// off whichever timer it is applied to — construction
    /// or research, the same chip works on both. The service
    /// is stateless over the live GameState and built per use
    /// or held by the controller; counts clamp at zero, and a
    /// chip is only consumed when a timer actually takes the
    /// cut.</summary>
    public class SpeedupService
    {
        private readonly GameState _state;
        private readonly ConstructionService _construction;
        private readonly ResearchService _research;

        public SpeedupService(GameState state, ConstructionService construction,
            ResearchService research)
        {
            _state = state;
            _construction = construction;
            _research = research;
        }

        public int Chips5 => _state.SpeedupChips5;
        public int Chips15 => _state.SpeedupChips15;

        public void Grant(int chips5, int chips15)
        {
            if (chips5 > 0) _state.SpeedupChips5 += chips5;
            if (chips15 > 0) _state.SpeedupChips15 += chips15;
        }

        /// <summary>Spend one chip of the given denomination
        /// (5 or 15) on the running construction. True when a
        /// chip was consumed.</summary>
        public bool UseOnConstruction(int minutes)
        {
            if (_construction == null || !_construction.IsConstructing) return false;
            if (!Take(minutes)) return false;
            _construction.ApplySpeedup(minutes);
            return true;
        }

        /// <summary>Spend one chip of the given denomination
        /// (5 or 15) on the running research. True when a
        /// chip was consumed.</summary>
        public bool UseOnResearch(int minutes)
        {
            if (_research == null || !_research.IsResearching) return false;
            if (!Take(minutes)) return false;
            _research.ApplySpeedup(minutes);
            return true;
        }

        private bool Take(int minutes)
        {
            if (minutes == 5 && _state.SpeedupChips5 > 0)
            {
                _state.SpeedupChips5--;
                return true;
            }
            if (minutes == 15 && _state.SpeedupChips15 > 0)
            {
                _state.SpeedupChips15--;
                return true;
            }
            return false;
        }
    }
}
