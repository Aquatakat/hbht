using System.Numerics;
using HBHT.Core.Physics;

namespace HBHT.Core.Cameras;

/// <summary>
/// The sight lean (the user's design of Nov 21, 2026, the fourth round): outdoors, in a sustained bend, while the lens can't see
/// the reach's point (a hill on the inside of the bend hides where he's going), the boom comes round him toward the outside of
/// the bend until it can. A slow closed loop on the eye itself, with hysteresis: it grows while the point is hidden and seen
/// from a place further out, comes back while it would still be seen from <see cref="TrekCameraTuning.SightInside"/> further
/// in, and otherwise holds. It's a lean of the yaw's goal beside the path's bend and the nudges, and the follow's curve sees it
/// with the rest of the error; what's bounded is how much faster the yaw may turn for it (<see cref="TrekCameraTuning.SightTurn"/>).
/// </summary>
public sealed partial class EnhancedTrekCamera
{
    /// <summary>The sight lean's size (degrees, never negative), its speed, and the side of the bend it's on (±1, 0 for none).</summary>
    private float _sight, _sightSpeed;
    private int _sightSide, _sightWant;

    /// <summary>How long the reach's point has been hidden from the eye, seconds.</summary>
    private float _hiddenFor;

    private bool _interior;

    /// <summary>Whether the lens couldn't see the reach's point at the last look, against collision.</summary>
    public bool ReachHidden { get; private set; }

    /// <summary>The sight lean now, degrees, signed as the yaw.</summary>
    public float SightLean => _sight * _sightSide;

    /// <summary>A tick of the sight lean; <paramref name="moving"/> is the stick moving him with the view the camera's own.</summary>
    private float StepSight(CollisionWorld world, bool moving)
    {
        var t = Tuning;
        var bend = _turnSlow / Degree;
        var side = MathF.Sign(bend);
        var asked = moving && !_interior && Sneak.Weight <= 0 && _reach > t.SightReach
            && MathF.Abs(bend) > t.SightBend && (_sightSide == 0 || _sightSide == side || _sight <= 0);
        var eye = _pivot + Direction * _arm;
        if (Ticks % 4 == 0 || !asked)
        {
            ReachHidden = _reach > 0.05f && SpherePhysics.Blocked(world, eye, _reachPoint, 0.05f, skipSeeThrough: true);
            _sightWant = 0;
            if (!asked)
            {
                _sightWant = -1;
            }
            else
            {
                if (_sight <= 0)
                    _sightSide = (int)side;
                if (ReachHidden && _hiddenFor >= t.SightWait)
                {
                    // Out from where the eye is, a step at a time, until the point is seen; a place behind something from the
                    // pivot is one the boom can't reach, and ends the scan.
                    for (var off = t.SightStep; off <= t.SightScan + 1e-3f; off += t.SightStep)
                    {
                        var at = Round(_sightSide * off);
                        if (SpherePhysics.Blocked(world, _pivot, at, 0.05f, skipSeeThrough: true))
                            break;
                        if (!SpherePhysics.Blocked(world, at, _reachPoint, 0.05f, skipSeeThrough: true))
                        {
                            _sightWant = 1;
                            break;
                        }
                    }
                }
                else if (!ReachHidden && _sight > 0)
                {
                    // Seen still from a margin further in: it isn't needed so far out.
                    var at = Round(-_sightSide * MathF.Min(t.SightInside, _sight));
                    if (!SpherePhysics.Blocked(world, _pivot, at, 0.05f, skipSeeThrough: true)
                        && !SpherePhysics.Blocked(world, at, _reachPoint, 0.05f, skipSeeThrough: true))
                        _sightWant = -1;
                }
            }
        }
        _hiddenFor = asked && ReachHidden ? _hiddenFor + Tick : 0;
        // Its speed toward the one it wants, eased by SightAccel, no faster than lets it stop at its bound or at nothing.
        var a = MathF.Max(t.SightAccel, 1e-3f);
        var want = _sightWant * t.SightRate;
        want = Math.Clamp(want, -MathF.Sqrt(2 * a * MathF.Max(_sight, 0)), MathF.Sqrt(2 * a * MathF.Max(t.SightBound - _sight, 0)));
        _sightSpeed += Math.Clamp(want - _sightSpeed, -a * Tick, a * Tick);
        _sight += _sightSpeed * Tick;
        if (_sight <= 0)
            (_sight, _sightSpeed, _sightSide) = (0, MathF.Max(_sightSpeed, 0), _sightWant > 0 ? _sightSide : 0);
        else if (_sight >= t.SightBound)
            (_sight, _sightSpeed) = (t.SightBound, MathF.Min(_sightSpeed, 0));
        return _sight * _sightSide;
    }

    /// <summary>Where the eye would be with the boom <paramref name="degrees"/> further round, at the arm and pitch it has.</summary>
    private Vector3 Round(float degrees)
    {
        var yaw = _yaw + degrees * Degree;
        var (sinPitch, cosPitch) = MathF.SinCos(_pitch * Degree);
        return _pivot + new Vector3(MathF.Cos(yaw) * cosPitch, sinPitch, MathF.Sin(yaw) * cosPitch) * _arm;
    }
}
