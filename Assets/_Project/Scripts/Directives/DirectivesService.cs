using System;
using LunarDominion.Core;
using LunarDominion.Economy;

namespace LunarDominion.Directives
{
    /// <summary>The four daily directives, by save index.
    /// NEVER renumber — the progress/claimed arrays on the
    /// state are indexed by these values.</summary>
    public enum DirectiveId
    {
        SupplyRun = 0,
        FieldSweep = 1,
        LairProbe = 2,
        ForwardMotion = 3
    }

    /// <summary>One directive's fixed definition: what the
    /// player does, and what claiming pays. Rewards use only
    /// currencies that already exist (Patrick's spec,
    /// 2026-12-12) — resources, Salvage, Reserve Energy, and
    /// speedup chips.</summary>
    public sealed class DirectiveDef
    {
        public DirectiveId Id;
        public string Title;
        public string Task;
        public string RewardText;
        public int Target;
    }

    /// <summary>Daily Directives (2026-12-12, Patrick): a
    /// small structured checklist — four goals a day, reset
    /// at local midnight on the same day stamp convention as
    /// the energy refill — with claimable rewards. Distinct
    /// from the Suggestions Rail on purpose: the rail is
    /// real-time contextual nudges, this is the day's fixed
    /// list. Progress arrives from the game's existing event
    /// streams (harvest completions, camp victories, lair
    /// attempts, timer completions); the Bootstrap calls the
    /// Note* methods, this service owns counting, claiming,
    /// and the midnight roll-over.</summary>
    public class DirectivesService
    {
        public static readonly DirectiveDef[] Defs =
        {
            new DirectiveDef
            {
                Id = DirectiveId.SupplyRun, Title = "Supply Run",
                Task = "Complete a node harvest.",
                RewardText = "+100 Biomass, +100 Alloy", Target = 1
            },
            new DirectiveDef
            {
                Id = DirectiveId.FieldSweep, Title = "Field Sweep",
                Task = "Win 5 camp battles on the map.",
                RewardText = "+10 Salvage", Target = 5
            },
            new DirectiveDef
            {
                Id = DirectiveId.LairProbe, Title = "Lair Probe",
                Task = "Attempt a Morbius 3 fight — win or lose.",
                RewardText = "+50 Reserve Energy", Target = 1
            },
            new DirectiveDef
            {
                Id = DirectiveId.ForwardMotion, Title = "Forward Motion",
                Task = "Complete a building upgrade or a research.",
                RewardText = "+1 Speedup Chip (5m)", Target = 1
            }
        };

        private readonly GameState _state;
        private readonly EconomyService _economy;
        private readonly EnergyService _energy;

        public DirectivesService(GameState state, EconomyService economy, EnergyService energy)
        {
            _state = state;
            _economy = economy;
            _energy = energy;
        }

        private static string Today()
        {
            return DateTime.Now.ToString("yyyy-MM-dd");
        }

        /// <summary>Roll the day over when the local date has
        /// moved on: progress and claims zero out, unclaimed
        /// rewards expire. Called on load, on the per-second
        /// tick, and before every progress note, so a session
        /// that crosses midnight starts the new set cleanly.
        /// Returns true when a roll-over happened.</summary>
        public bool EnsureToday()
        {
            string today = Today();
            if (_state.DirectivesDate == today) return false;
            _state.DirectivesDate = today;
            if (_state.DirectiveProgress == null || _state.DirectiveProgress.Length != Defs.Length)
                _state.DirectiveProgress = new int[Defs.Length];
            if (_state.DirectiveClaimed == null || _state.DirectiveClaimed.Length != Defs.Length)
                _state.DirectiveClaimed = new bool[Defs.Length];
            for (int i = 0; i < Defs.Length; i++)
            {
                _state.DirectiveProgress[i] = 0;
                _state.DirectiveClaimed[i] = false;
            }
            _state.DirectiveBonusClaimed = false;
            return true;
        }

        public int ProgressOf(DirectiveId id)
        {
            EnsureToday();
            int i = (int)id;
            if (_state.DirectiveProgress == null || i < 0 || i >= _state.DirectiveProgress.Length) return 0;
            return Math.Min(_state.DirectiveProgress[i], Defs[i].Target);
        }

        public bool IsComplete(DirectiveId id)
        {
            return ProgressOf(id) >= Defs[(int)id].Target;
        }

        public bool IsClaimed(DirectiveId id)
        {
            EnsureToday();
            int i = (int)id;
            return _state.DirectiveClaimed != null && i >= 0
                && i < _state.DirectiveClaimed.Length && _state.DirectiveClaimed[i];
        }

        public bool CanClaim(DirectiveId id)
        {
            return IsComplete(id) && !IsClaimed(id);
        }

        /// <summary>Completed-but-unclaimed count — the
        /// claimable signal (gold tint on the Quests button).
        /// Includes the full-clear bonus when it is waiting,
        /// so the button and the rail card speak for it too.</summary>
        public int ClaimableCount
        {
            get
            {
                EnsureToday();
                int n = 0;
                for (int i = 0; i < Defs.Length; i++)
                    if (CanClaim(Defs[i].Id)) n++;
                if (BonusClaimable) n++;
                return n;
            }
        }

        // Full-clear bonus (Patrick 2026-12-13, reversing
        // his "no bonus" call of the night before): claim
        // every quest available to you today — Lair Probe
        // counts only from Nexus 10, its unlock — and the
        // bonus pays a 15m chip plus Salvage (options A+B).
        public const int BonusSalvage = 25;
        public const int BonusChips15 = 1;
        public const string BonusRewardText = "+25 Salvage, +1 Speedup Chip (15m)";

        /// <summary>Every quest this player can attempt
        /// today has been claimed — the bonus's unlock.</summary>
        public bool AllAvailableClaimed
        {
            get
            {
                EnsureToday();
                for (int i = 0; i < Defs.Length; i++)
                {
                    var id = Defs[i].Id;
                    if (id == DirectiveId.LairProbe && _state.NexusLevel < 10) continue;
                    if (!IsClaimed(id)) return false;
                }
                return true;
            }
        }

        public bool BonusClaimed
        {
            get { EnsureToday(); return _state.DirectiveBonusClaimed; }
        }

        public bool BonusClaimable
        {
            get { return AllAvailableClaimed && !_state.DirectiveBonusClaimed; }
        }

        /// <summary>Pay the full-clear bonus. False until
        /// every available quest is claimed, and only once
        /// per day.</summary>
        public bool ClaimBonus()
        {
            if (!BonusClaimable) return false;
            _state.Salvage += BonusSalvage;
            _state.SpeedupChips15 += BonusChips15;
            _state.DirectiveBonusClaimed = true;
            return true;
        }

        /// <summary>True once any of today's quests has been
        /// claimed — the rail's starter card retires then:
        /// the player demonstrably knows quests exist.</summary>
        public bool AnyClaimed()
        {
            EnsureToday();
            if (_state.DirectiveClaimed == null) return false;
            for (int i = 0; i < _state.DirectiveClaimed.Length; i++)
                if (_state.DirectiveClaimed[i]) return true;
            return false;
        }

        /// <summary>Today's stamp (yyyy-MM-dd), for keys
        /// that must re-arm at the midnight reset.</summary>
        public string DayStamp
        {
            get { EnsureToday(); return _state.DirectivesDate ?? ""; }
        }

        /// <summary>Quests still to do today, counting only
        /// the ones this player can actually attempt — Lair
        /// Probe joins at Nexus 10, its unlock. The Quests
        /// button's badge number (Patrick 2026-12-12).</summary>
        public int RemainingCount
        {
            get
            {
                EnsureToday();
                int n = 0;
                for (int i = 0; i < Defs.Length; i++)
                {
                    var id = Defs[i].Id;
                    if (id == DirectiveId.LairProbe && _state.NexusLevel < 10) continue;
                    if (!IsComplete(id)) n++;
                }
                return n;
            }
        }

        private void Note(DirectiveId id)
        {
            EnsureToday();
            int i = (int)id;
            if (_state.DirectiveProgress == null || i < 0 || i >= _state.DirectiveProgress.Length) return;
            if (_state.DirectiveProgress[i] < Defs[i].Target)
                _state.DirectiveProgress[i]++;
        }

        // The four progress sources, called by the Bootstrap
        // and the controller from the game's existing events.
        public void NoteHarvest() { Note(DirectiveId.SupplyRun); }
        public void NoteCampWin() { Note(DirectiveId.FieldSweep); }
        public void NoteLairAttempt() { Note(DirectiveId.LairProbe); }
        public void NoteTimerFinished() { Note(DirectiveId.ForwardMotion); }

        /// <summary>Pay a completed directive's reward and
        /// mark it claimed. False when it is not claimable.</summary>
        public bool Claim(DirectiveId id)
        {
            if (!CanClaim(id)) return false;
            switch (id)
            {
                case DirectiveId.SupplyRun:
                    _economy.Earn(new ResourceCost(100, 100, 0));
                    break;
                case DirectiveId.FieldSweep:
                    _state.Salvage += 10;
                    break;
                case DirectiveId.LairProbe:
                    _energy.AddReserve(50);
                    break;
                case DirectiveId.ForwardMotion:
                    _state.SpeedupChips5 += 1;
                    break;
            }
            _state.DirectiveClaimed[(int)id] = true;
            return true;
        }
    }
}
