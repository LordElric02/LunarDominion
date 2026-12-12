using System;
using LunarDominion.Core;
using LunarDominion.Economy;

namespace LunarDominion.Shop
{
    /// <summary>The shop's purchase path (2026-11-30). Until
    /// Unity IAP and the store product lists land, Purchase is
    /// a STUB: it grants the contents immediately, exactly
    /// where the receipt-verified grant will go later — the
    /// call sites (limits, reserve credit, Salvage credit,
    /// save) do not change when real checkout arrives.
    /// Energy lands in the reserve (never expires, spent after
    /// the daily bar); Salvage credits the gear currency.
    /// The service is stateless over the live GameState —
    /// build it per use from GameController so a DEV reset or
    /// account switch can never leave it holding a dead
    /// state.</summary>
    public class ShopService
    {
        private readonly GameState _state;
        private readonly EnergyService _energy;

        public ShopService(GameState state, EnergyService energy)
        {
            _state = state;
            _energy = energy;
        }

        private static string Today()
        {
            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        /// <summary>Null when the item can be bought now;
        /// otherwise the short status the row shows instead of
        /// a buy button ("OWNED", "BACK TOMORROW", "BACK DEC
        /// 7").</summary>
        public string LimitLabel(ShopProduct product)
        {
            switch (product.Limit)
            {
                case ShopLimit.OncePerAccount:
                    return _state.ShopStarterBought ? "OWNED" : null;
                case ShopLimit.Daily:
                    return _state.LastCanisterDate == Today() ? "BACK TOMORROW" : null;
                case ShopLimit.Weekly:
                    DateTime last;
                    if (DateTime.TryParse(_state.LastWarChestDate, out last)
                        && (DateTime.Now.Date - last.Date).Days < 7)
                        return "BACK " + last.Date.AddDays(7).ToString("MMM d").ToUpperInvariant();
                    return null;
                default:
                    return null;
            }
        }

        public bool CanBuy(ShopProduct product)
        {
            return product != null && LimitLabel(product) == null;
        }

        /// <summary>Stub purchase: grant + stamp the limit.
        /// Returns false (and grants nothing) when the limit
        /// is currently hit.</summary>
        public bool Purchase(ShopProduct product)
        {
            if (!CanBuy(product)) return false;
            if (product.Energy > 0 && _energy != null) _energy.AddReserve(product.Energy);
            if (product.Salvage > 0) _state.Salvage += product.Salvage;
            if (product.Chips15 > 0) _state.SpeedupChips15 += product.Chips15;
            switch (product.Limit)
            {
                case ShopLimit.OncePerAccount:
                    _state.ShopStarterBought = true;
                    break;
                case ShopLimit.Daily:
                    _state.LastCanisterDate = Today();
                    break;
                case ShopLimit.Weekly:
                    _state.LastWarChestDate = Today();
                    break;
            }
            return true;
        }
    }
}
