using LunarDominion.Core;
using LunarDominion.Gear;

namespace LunarDominion.Boss
{
    /// <summary>Hero skill ranks (2026-12-12, Patrick —
    /// approved as "All recommended" on the analysis):
    /// three ranks per skill, bought with Salvage, gated by
    /// hero level (Rank 2 at level 10, Rank 3 at level 20)
    /// so the power lands after the gear loop and the
    /// stage-6 wall keeps its meaning. Ranks are account
    /// progression: DEV kits do not alter them, and the
    /// ladder was deliberately NOT rescaled for them
    /// (balance revisit parked by Patrick 2026-12-12).
    /// Storage is GameState.SkillRanks, where 0 means
    /// Rank 1; RankOf is the only reader of the raw array.</summary>
    public class SkillProgressService
    {
        public const int MaxRank = 3;

        private readonly GameState _state;
        private readonly GearService _gear;

        public SkillProgressService(GameState state, GearService gear)
        {
            _state = state;
            _gear = gear;
        }

        public int Salvage => _state != null ? _state.Salvage : 0;

        public static int CostToReach(int rank)
        {
            if (rank == 2) return 150;
            if (rank == 3) return 400;
            return 0;
        }

        public static int GateFor(int rank)
        {
            if (rank == 2) return 10;
            if (rank == 3) return 20;
            return 0;
        }

        public int RankOf(HeroSkillId id)
        {
            if (_state == null || _state.SkillRanks == null) return 1;
            int i = (int)id;
            if (i < 0 || i >= _state.SkillRanks.Length) return 1;
            int stored = _state.SkillRanks[i];
            return stored <= 0 ? 1 : (stored > MaxRank ? MaxRank : stored);
        }

        /// <summary>The recruited hero's level, or 0 when
        /// the hero is not on the roster yet (skills can be
        /// studied before recruiting, never ranked).</summary>
        public int HeroLevel(UnitId hero)
        {
            if (_state == null || _state.Heroes == null) return 0;
            foreach (var unit in _state.Heroes)
                if (unit != null && unit.Id == hero) return unit.Level;
            return 0;
        }

        public bool CanUpgrade(UnitId hero, HeroSkillId skill)
        {
            int rank = RankOf(skill);
            if (rank >= MaxRank) return false;
            int next = rank + 1;
            if (HeroLevel(hero) < GateFor(next)) return false;
            return Salvage >= CostToReach(next);
        }

        public bool TryUpgrade(UnitId hero, HeroSkillId skill)
        {
            if (!CanUpgrade(hero, skill)) return false;
            int next = RankOf(skill) + 1;
            _state.Salvage -= CostToReach(next);
            _state.SkillRanks[(int)skill] = next;
            return true;
        }

        /// <summary>The rail's nudge test: some recruited
        /// hero has a rank they can buy right now — with one
        /// guard from the analysis: while an equipped piece
        /// still sits below +4 and the player can afford to
        /// level it, gear basics come first and the nudge
        /// stays quiet.</summary>
        public bool AnyUpgradeAvailable()
        {
            if (_state == null || _state.Heroes == null) return false;
            bool any = false;
            foreach (var unit in _state.Heroes)
            {
                if (unit == null) continue;
                var skills = SkillCatalog.ForHero(unit.Id);
                if (skills == null) continue;
                foreach (var skill in skills)
                {
                    if (skill != null && CanUpgrade(unit.Id, skill.Id)) { any = true; break; }
                }
                if (any) break;
            }
            if (!any) return false;
            if (_gear != null && _gear.Inventory != null)
            {
                foreach (var piece in _gear.Inventory)
                {
                    if (piece == null || piece.EquippedHero == 0) continue;
                    if (piece.Level < 4 && GearService.LevelUpCost(piece) <= Salvage)
                        return false;
                }
            }
            return true;
        }
    }
}
