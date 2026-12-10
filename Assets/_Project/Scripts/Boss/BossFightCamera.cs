using UnityEngine;

namespace LunarDominion.Boss
{
    /// <summary>Camera shots for the turn-based boss fight
    /// (Cinematic Boss Fight Spec, Phase C1, 2026-11-13). Shots are
    /// presentation only: they never block a routine, so they add
    /// zero time to the fight's input-locked windows.</summary>
    public enum BossShot
    {
        Home,
        HeroStrike,
        SkillWide,
        BossStrike,
        BossCharge,
        SlamImpact,
        Phase2Push,
        Victory,
        Defeat,
        BarrageWide,
    }

    /// <summary>The C1 shot director. It owns the fight camera's
    /// base pose (position / aim / field of view / roll) while a
    /// fight runs: TurnBasedBossFight ticks it every frame and the
    /// Phase 5 shake keeps offsetting from the base pose exactly as
    /// before. A shot blends in, holds briefly, then returns to the
    /// home framing captured at fight start — orders are always
    /// given from home. Tapping empty space mid-action calls
    /// SnapHome and skips the shot instantly.
    ///
    /// HARD RULE (arena geometry): computed shot positions are
    /// clamped inside the arena — the wall ring sits at r ~29.5
    /// from the arena centre and the ceiling at ~27, so shots stay
    /// within r 25 and below y 23. The captured home framing is
    /// trusted as-is (it is the view's proven framing).</summary>
    public class BossFightCamera : MonoBehaviour
    {
        private struct Pose
        {
            public Vector3 Pos;
            public Vector3 Aim;
            public float Fov;
            public float Roll;

            public Quaternion Rot
            {
                get
                {
                    Vector3 dir = Aim - Pos;
                    if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
                    return Quaternion.LookRotation(dir.normalized, Vector3.up)
                        * Quaternion.AngleAxis(Roll, Vector3.forward);
                }
            }

            public static Pose Blend(Pose a, Pose b, float t)
            {
                Pose p;
                p.Pos = Vector3.Lerp(a.Pos, b.Pos, t);
                p.Aim = Vector3.Lerp(a.Aim, b.Aim, t);
                p.Fov = Mathf.Lerp(a.Fov, b.Fov, t);
                p.Roll = Mathf.Lerp(a.Roll, b.Roll, t);
                return p;
            }
        }

        private const float MaxRadius = 25f;
        private const float MaxHeight = 23f;
        private const float MaxUserYaw = 25f;
        private static readonly Vector2 ArenaCentreXZ = new Vector2(500f, 0f);

        private Transform _bossRoot;
        private Pose _home;
        // The framing exactly as captured at fight start.
        // Phase2Push moves the WORKING home (_home) closer for
        // the rest of its fight, but the camera must be handed
        // back at the true home: restoring the pushed home and
        // letting the next fight capture it ratcheted the
        // framing tighter every fight (Patrick, 2026-11-28 —
        // a long chain of fights in one session zoomed the
        // lair view in to roughly half its field of view).
        private Pose _trueHome;
        private Pose _cur;
        private Pose _from;
        private Pose _to;
        private bool _blending;
        private float _blendT;
        private float _blendDur = 0.25f;
        private float _returnAt = -1f;
        private bool _returning;
        // Player drag-rotate (Patrick 2026-11-13): a yaw offset
        // the view adds to while dragging, eased toward its
        // target in Tick and applied to the base pose on read.
        private float _userYaw;
        private float _userYawTarget;

        public bool Active { get; private set; }
        public Vector3 BasePos => YawAroundCentre(_cur.Pos);
        public Quaternion BaseRot => Mathf.Abs(_userYaw) < 0.01f
            ? _cur.Rot
            : Quaternion.AngleAxis(_userYaw, Vector3.up) * _cur.Rot;
        public float BaseFov => _cur.Fov;
        public Vector3 HomePos => _home.Pos;
        public Quaternion HomeRot => _home.Rot;
        public float HomeFov => _home.Fov;
        public Vector3 TrueHomePos => _trueHome.Pos;
        public Quaternion TrueHomeRot => _trueHome.Rot;
        public float TrueHomeFov => _trueHome.Fov;

        private Vector3 BossPos => _bossRoot != null
            ? _bossRoot.position
            : new Vector3(500f, 0f, 10f);

        /// <summary>Called from the fight's Begin with the camera
        /// exactly as the lair view framed it: that framing becomes
        /// home, and Release hands it back untouched.</summary>
        public void CaptureHome(Camera cam, Transform bossRoot)
        {
            _bossRoot = bossRoot;
            Vector3 aim = cam.transform.position + cam.transform.forward * 30f;
            _home = new Pose
            {
                Pos = cam.transform.position,
                Aim = aim,
                Fov = cam.fieldOfView,
                Roll = 0f,
            };
            _trueHome = _home;
            _cur = _home;
            _from = _home;
            _to = _home;
            _blending = false;
            _returnAt = -1f;
            _returning = false;
            _userYaw = 0f;
            _userYawTarget = 0f;
            Active = true;
        }

        /// <summary>Drag-rotate: swings the view around the
        /// arena centre by up to ±MaxUserYaw degrees. The orbit
        /// rotates the current pose's position around the centre,
        /// so its radius — and with it the wall rule — is
        /// preserved exactly, and the Phase 5 shake keeps riding
        /// on top of the yawed pose.</summary>
        public void AddUserYaw(float deltaDegrees)
        {
            if (!Active) return;
            _userYawTarget = Mathf.Clamp(
                _userYawTarget + deltaDegrees, -MaxUserYaw, MaxUserYaw);
        }

        private Vector3 YawAroundCentre(Vector3 pos)
        {
            if (Mathf.Abs(_userYaw) < 0.01f) return pos;
            Vector3 centre = new Vector3(ArenaCentreXZ.x, pos.y, ArenaCentreXZ.y);
            return centre + Quaternion.AngleAxis(_userYaw, Vector3.up) * (pos - centre);
        }

        public void PlayShot(BossShot shot, Transform heroAnchor = null)
        {
            if (!Active) return;
            Vector3 boss = BossPos;
            Pose target;
            float blend;
            float hold;
            switch (shot)
            {
                case BossShot.HeroStrike:
                {
                    // Over the acting hero's shoulder at the
                    // boss; a slight Dutch roll that the return
                    // home eases back out. Raised 2026-12-04:
                    // the old offset (y 1.9) was shoulder height
                    // on the x1 heroes — at x2 it sat at the
                    // hero's waist and the back filled the frame,
                    // then the lunge left a floor-level camera.
                    Vector3 h = heroAnchor != null
                        ? heroAnchor.position
                        : new Vector3(500f, 0f, -2f);
                    target = new Pose
                    {
                        Pos = h + new Vector3(-3.0f, 5.2f, -6.2f),
                        Aim = boss + Vector3.up * 8.0f,
                        Fov = _home.Fov - 5f,
                        Roll = 4f,
                    };
                    blend = 0.22f;
                    hold = 0.55f;
                    break;
                }
                case BossShot.SkillWide:
                {
                    // A touch lower and closer than home, aimed at
                    // the middle ground so the whole team reads in
                    // frame for buffs and support skills.
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, -2.5f, 2.0f),
                        Aim = new Vector3(500f, 4f, 4f),
                        Fov = _home.Fov + 4f,
                        Roll = 0f,
                    };
                    blend = 0.25f;
                    hold = 0.6f;
                    break;
                }
                case BossShot.BarrageWide:
                {
                    // The Rocket Barrage's locked wide shot
                    // (Patrick 2026-12-04): the same framing as
                    // SkillWide, but the hold covers the whole
                    // volley. SkillWide starts home at 0.85 s
                    // while the rockets fly until ~1.4 s, so the
                    // volley crossed a moving frame and read as
                    // not firing. This shot settles wide and
                    // stays until the damage has landed.
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, -2.5f, 2.0f),
                        Aim = new Vector3(500f, 4f, 4f),
                        Fov = _home.Fov + 4f,
                        Roll = 0f,
                    };
                    blend = 0.25f;
                    hold = 1.6f;
                    break;
                }
                case BossShot.BossStrike:
                {
                    // A mild push-in from home for the boss's basic
                    // attack — the lunge itself does the travelling.
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, -0.5f, 1.0f),
                        Aim = boss + Vector3.up * 8.5f,
                        Fov = _home.Fov - 2f,
                        Roll = 0f,
                    };
                    blend = 0.22f;
                    hold = 0.5f;
                    break;
                }
                case BossShot.BossCharge:
                {
                    // Tracks in toward the boss's core: Thermal
                    // Sweep, the Seismic Slam charge, drone launch.
                    // Pulled back 2026-12-04 (13.5 -> 20 units):
                    // at the old distance the BandC mech
                    // overflowed the frame into a wall of metal
                    // and the sweep itself was unreadable.
                    // Raised and widened the same day (7, 6.5,
                    // -20) -> (10.5, 9, -21): the first pull-back
                    // parked the camera inside the hero line's
                    // airspace, so the heroes' bars and tags
                    // filled the foreground during sweeps.
                    target = new Pose
                    {
                        Pos = boss + new Vector3(10.5f, 9.0f, -21.0f),
                        Aim = boss + Vector3.up * 7.5f,
                        Fov = _home.Fov - 6f,
                        Roll = 0f,
                    };
                    blend = 0.3f;
                    hold = 1.1f;
                    break;
                }
                case BossShot.SlamImpact:
                {
                    // A quick pull up and back as the slam lands;
                    // the Phase 5 shake rides on top of it.
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, 3.5f, -3.0f),
                        Aim = _home.Aim,
                        Fov = _home.Fov,
                        Roll = 0f,
                    };
                    blend = 0.18f;
                    hold = 0.3f;
                    break;
                }
                case BossShot.Phase2Push:
                {
                    // The slow dolly-in when Phase 2 begins. It
                    // used to become the new home for the rest
                    // of the fight, but the closer framing crops
                    // the heroes at the bottom of the frame —
                    // their bars and status tags run off the
                    // screen (Patrick 2026-12-09, twice: the
                    // 11:54 stage-15 shot and the 22:16 stage-6
                    // shot, both Phase 2). Now the push plays as
                    // a moment and the camera comes back to the
                    // captured home for the player's orders
                    // (SnapHome at every input opening).
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, -0.5f, 3.0f),
                        Aim = _home.Aim,
                        Fov = _home.Fov - 3f,
                        Roll = 0f,
                    };
                    blend = 1.6f;
                    hold = -1f;
                    break;
                }
                case BossShot.Victory:
                {
                    // A short, tight drift toward the collapsing
                    // boss, matched to the collapse animation.
                    target = new Pose
                    {
                        Pos = boss + new Vector3(-9f, 3.5f, -11f),
                        Aim = boss + Vector3.up * 6.0f,
                        Fov = _home.Fov - 5f,
                        Roll = 0f,
                    };
                    blend = 1.6f;
                    hold = -1f;
                    break;
                }
                case BossShot.Defeat:
                {
                    // A slow rise and widen over the fallen squad.
                    target = new Pose
                    {
                        Pos = _home.Pos + new Vector3(0f, 6.0f, -6.0f),
                        Aim = new Vector3(500f, 1f, -2f),
                        Fov = _home.Fov + 6f,
                        Roll = 0f,
                    };
                    blend = 1.0f;
                    hold = -1f;
                    break;
                }
                default:
                {
                    target = _home;
                    blend = 0.25f;
                    hold = -1f;
                    break;
                }
            }
            target.Pos = ClampToArena(target.Pos);
            _from = _cur;
            _to = target;
            _blendT = 0f;
            _blendDur = Mathf.Max(0.01f, blend);
            _blending = true;
            _returning = false;
            _returnAt = hold < 0f ? -1f : Time.time + blend + hold;
            // No home rebase on Phase2Push (2026-12-09): the
            // pushed pose becomes the shot's resting pose until
            // the next shot or the input-opening SnapHome, but
            // _home stays the captured framing the heroes fit.
        }

        /// <summary>Tap-to-skip: blend straight back to the home
        /// framing, fast enough to feel instant.</summary>
        public void SnapHome()
        {
            if (!Active || _returning) return;
            _returning = true;
            _from = _cur;
            _to = _home;
            _blendT = 0f;
            _blendDur = 0.12f;
            _blending = true;
            _returnAt = -1f;
        }

        /// <summary>Advances the current shot. Called by the fight
        /// every frame while active; never blocks anything.</summary>
        public void Tick(float dt)
        {
            if (!Active) return;
            // Ease the drag-rotate yaw toward its target so the
            // swing feels weighted, not rigid.
            _userYaw = Mathf.Lerp(_userYaw, _userYawTarget,
                1f - Mathf.Exp(-12f * dt));
            if (_blending)
            {
                _blendT += dt;
                float p = Mathf.Clamp01(_blendT / _blendDur);
                _cur = Pose.Blend(_from, _to, Mathf.SmoothStep(0f, 1f, p));
                if (p >= 1f)
                {
                    _blending = false;
                    _returning = false;
                }
            }
            else if (_returnAt >= 0f && Time.time >= _returnAt)
            {
                _returning = true;
                _from = _cur;
                _to = _home;
                _blendT = 0f;
                _blendDur = 0.3f;
                _blending = true;
                _returnAt = -1f;
            }
        }

        /// <summary>The fight restores the captured home pose
        /// itself, then releases the director; the lair view owns
        /// the camera again from there.</summary>
        public void Release()
        {
            Active = false;
            _userYaw = 0f;
            _userYawTarget = 0f;
        }

        private static Vector3 ClampToArena(Vector3 pos)
        {
            Vector2 xz = new Vector2(pos.x - ArenaCentreXZ.x, pos.z - ArenaCentreXZ.y);
            if (xz.magnitude > MaxRadius)
            {
                xz = xz.normalized * MaxRadius;
                pos.x = ArenaCentreXZ.x + xz.x;
                pos.z = ArenaCentreXZ.y + xz.y;
            }
            pos.y = Mathf.Min(pos.y, MaxHeight);
            return pos;
        }
    }
}
