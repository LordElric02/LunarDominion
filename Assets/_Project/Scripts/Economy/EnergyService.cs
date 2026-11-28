using System;
using LunarDominion.Core;

namespace LunarDominion.Economy
{
    /// <summary>Daily energy budget (GDD §6, contradiction C2):
    /// refills to full at local midnight, not continuous regen.
    /// Energy economy (2026-11-28): the bar cap scales with the
    /// Nexus level (BalanceData.MaxEnergyFor), and a reserve
    /// sits above the cap — earned/bought energy that never
    /// expires, is never refilled or clamped away, and is spent
    /// only after the bar runs dry.</summary>
    public class EnergyService
    {
        private readonly GameState _state;
        private readonly BalanceData _balance;

        public EnergyService(GameState state, BalanceData balance)
        {
            _state = state;
            _balance = balance;
        }

        /// <summary>Today's bar cap for the current Nexus level.</summary>
        public int Cap => _balance.MaxEnergyFor(_state.NexusLevel);

        /// <summary>Bar + reserve: what a fight can draw on.</summary>
        public int Available => _state.TotalEnergy;

        public void RefillIfNewDay(DateTime todayLocal)
        {
            string today = todayLocal.ToString("yyyy-MM-dd");
            if (_state.LastEnergyDate != today)
            {
                // Bar only, to the scaled cap. Unspent bar energy
                // does not roll over; the reserve is untouched.
                _state.Energy = Cap;
                _state.LastEnergyDate = today;
            }
        }

        /// <summary>Spends the bar first, then the reserve.
        /// Returns false (and spends nothing) when the total
        /// cannot cover the amount.</summary>
        public bool Spend(int amount)
        {
            if (amount <= 0) return true;
            if (Available < amount) return false;
            int fromBar = Math.Min(_state.Energy, amount);
            _state.Energy -= fromBar;
            _state.EnergyReserve -= amount - fromBar;
            return true;
        }

        /// <summary>Credits the reserve: fight refunds, and
        /// later the rewarded-ad and IAP pack hooks (Phase 5).</summary>
        public void AddReserve(int amount)
        {
            if (amount > 0) _state.EnergyReserve += amount;
        }

        // Dev / test helper only, called via GameController.GrantEnergy.
        // Credits the RESERVE (2026-11-28): under the scaled cap
        // a bar grant would clamp away, the reserve never does.
        public void Grant(int amount)
        {
            AddReserve(amount);
        }
    }
}
