namespace LunarDominion.Shop
{
    /// <summary>How often a shop item may be bought.</summary>
    public enum ShopLimit
    {
        None,
        OncePerAccount,
        Daily,
        Weekly
    }

    /// <summary>One shop line-up entry (Option B, adopted by
    /// Patrick 2026-11-30; see the Energy Economy design doc's
    /// Buy section). Energy and Salvage only: both are
    /// fight-axis currencies — they buy attempts and gear
    /// levels, never building levels, so spending speeds the
    /// lair/gear climb without buying the production-gated
    /// Nexus grind. Price is the display label until the real
    /// store products exist; Id is the future store product
    /// id.</summary>
    public sealed class ShopProduct
    {
        public string Id;
        public string Name;
        public string Blurb;
        public int Energy;
        public int Salvage;
        // Speedup chips (2026-12-12): 15-minute chips granted
        // by the Speedup Pack. Chips cut construction and
        // research timers — time, not power, so they sit
        // inside the same fight-axis rule as Energy/Salvage.
        public int Chips15;
        public string Price;
        public ShopLimit Limit;

        public string ContentsText
        {
            get
            {
                if (Chips15 > 0) return Chips15 + " × 15m Speedup Chips";
                if (Energy > 0 && Salvage > 0)
                    return Energy.ToString("N0") + " Energy + " + Salvage + " Salvage";
                if (Salvage > 0) return Salvage + " Salvage";
                return Energy.ToString("N0") + " Energy";
            }
        }
    }

    public static class ShopCatalog
    {
        public const string CanisterId = "energy_canister_daily";

        public static readonly ShopProduct[] Products =
        {
            new ShopProduct
            {
                Id = CanisterId, Name = "Daily Canister",
                Blurb = "A taste of the fast lane — 300 Energy, once a day.",
                Energy = 300, Salvage = 0, Price = "$0.49", Limit = ShopLimit.Daily
            },
            new ShopProduct
            {
                Id = "energy_small", Name = "Energy — Small",
                Blurb = "A couple of extra attempts, right now.",
                Energy = 500, Salvage = 0, Price = "$0.99", Limit = ShopLimit.None
            },
            new ShopProduct
            {
                Id = "energy_medium", Name = "Energy — Medium",
                Blurb = "Roughly a full extra day of play at Nexus 20.",
                Energy = 1500, Salvage = 0, Price = "$2.99", Limit = ShopLimit.None
            },
            new ShopProduct
            {
                Id = "energy_large", Name = "Energy — Large",
                Blurb = "Two full days at Nexus 30 — about 15 lair runs at L15.",
                Energy = 4000, Salvage = 0, Price = "$6.99", Limit = ShopLimit.None
            },
            new ShopProduct
            {
                Id = "starter_pack", Name = "Starter Pack",
                Blurb = "A head start: Energy for the map, Salvage for your first gear levels.",
                Energy = 1200, Salvage = 250, Price = "$1.99", Limit = ShopLimit.OncePerAccount
            },
            new ShopProduct
            {
                Id = "expedition_bundle", Name = "Expedition Bundle",
                Blurb = "Energy for the campaign plus Salvage for the gear it wins.",
                Energy = 2500, Salvage = 500, Price = "$4.99", Limit = ShopLimit.None
            },
            new ShopProduct
            {
                Id = "war_chest", Name = "War Chest",
                Blurb = "The big one — a week of hard campaigning in a single crate.",
                Energy = 6500, Salvage = 0, Price = "$9.99", Limit = ShopLimit.Weekly
            },
            new ShopProduct
            {
                Id = "speedup_pack", Name = "Speedup Pack",
                Blurb = "Three 15-minute chips — cut a construction or research timer.",
                Energy = 0, Salvage = 0, Chips15 = 3, Price = "$1.99", Limit = ShopLimit.None
            }
        };

        public static ShopProduct Find(string id)
        {
            for (int i = 0; i < Products.Length; i++)
                if (Products[i].Id == id) return Products[i];
            return null;
        }
    }
}
