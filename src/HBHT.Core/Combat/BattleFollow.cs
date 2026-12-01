using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// The battle's follow camera (docs/battle-camera-design.md, section 11), under <see cref="CameraTuning.Planner"/> 1: trek's camera
/// (<see cref="EnhancedTrekCamera"/>), whole, in a party member's turn once they first move, until they aim, take the camera in hand or
/// commit. It writes the drawn camera's <see cref="FollowCamera"/>, which the stick is read against, and keeps the present camera's
/// mover (<see cref="CappedMotion"/>) on the pose shown with its speeds, so whatever takes the picture next goes on from there.
/// Its leans are the pack's and the walkers' (<see cref="BattleLean"/>), in place of trek's bend and nudges.
/// </summary>
public sealed class BattleFollow
{
    private readonly EnhancedTrekCamera _trek = new();
    private readonly BattleLean _pack, _walkers;
    private Combatant? _of;
    private Shot? _shown;

    /// <summary>Where each enemy was last tick, and the tick it was last seen walking.</summary>
    private readonly Dictionary<Combatant, (Vector3 At, int Walked)> _enemies = [];

    private readonly List<(Vector3 At, bool Walking)> _field = [];
    private int _ticks;

    public BattleFollow()
    {
        _pack = new BattleLean(_trek, 1, (player, travel) => PackTarget(player, travel) is { } p ? [p] : []);
        _walkers = new BattleLean(_trek, 1, (_, _) => _field.Where(e => e.Walking).Select(e => e.At));
        _trek.Leans.Add(_pack);
        _trek.Leans.Add(_walkers);
    }

    /// <summary>Whether it had the picture on its last tick.</summary>
    public bool Active { get; private set; }

    /// <summary>Trek's camera it steps, for the log and the tests.</summary>
    public EnhancedTrekCamera Trek => _trek;

    /// <summary>The pack's lean and the walkers' now, degrees.</summary>
    public (float Pack, float Walkers) Leaning => (_pack.Value, _walkers.Value);

    /// <summary>The pack's target as last found, or none.</summary>
    public Vector3? PackAt { get; private set; }

    private CameraTuning _t = CameraTuning.Default;

    /// <summary>
    /// A tick with the picture: <paramref name="who"/>, at <paramref name="centre"/> facing <paramref name="heading"/>, walked by the stick
    /// or not, in <paramref name="scene"/>. Taken up from <paramref name="camera"/> as it is on the first tick of a character's.
    /// </summary>
    public void Step(FollowCamera camera, CappedMotion motion, CameraScene scene, Combatant who, Vector3 centre, Vector2 heading, bool walking,
        CameraTuning t)
    {
        _t = t;
        _ticks++;
        _trek.Tuning = t.FollowTrek();
        _field.Clear();
        var hold = (int)(t.FollowWalkerHold * 60);
        foreach (var b in scene.Bodies)
        {
            if (b.Freed || b.State.HasFlag(BodyState.Dead) || b.Who == who || b.Who.Hostile == who.Hostile)
                continue;
            var walked = _enemies.TryGetValue(b.Who, out var was) && Vector3.Distance(was.At, b.Centre) > 0.2f / 60 ? _ticks
                : was.At == default ? int.MinValue / 2 : was.Walked;
            _enemies[b.Who] = (b.Centre, walked);
            _field.Add((b.Centre, _ticks - walked <= hold));
        }
        _pack.Share = t.FollowPackShare;
        _walkers.Share = t.FollowPackShare * t.FollowWalkerShare;
        if (!Active || who != _of)
        {
            _trek.TakeUp(camera, centre);
            _of = who;
            _shown = null;
        }
        // The range they can still walk this turn, which the point followed ahead of them stays inside (rule 20).
        _trek.Range = who.Body.Field;
        _trek.Step(camera, scene.World, null, centre, heading, interior: false, Vector2.Zero, walking);
        // The mover on the pose shown, at its speeds, so the aim's camera, the hand and the chain's driver go on from it.
        var shot = Shot.Of(camera.Position, camera.Aim, motion.Current.Yaw);
        if (_shown is { } last)
        {
            motion.Take(shot, (shot.Aim - last.Aim) * 60, Shot.Wrap(shot.Yaw - last.Yaw) * 60, (shot.Pitch - last.Pitch) * 60,
                MathF.Log(shot.Distance / MathF.Max(last.Distance, 1e-3f)) * 60);
        }
        else
        {
            motion.Take(shot, Vector3.Zero, 0, 0, 0);
        }
        _shown = shot;
        Active = true;
        Walking = walking;
    }

    /// <summary>Whether the stick walked the character on its last tick.</summary>
    public bool Walking { get; private set; }

    /// <summary>F3's line and the log's: what it follows and what leans it.</summary>
    public string Line => !Active ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"following {_of}{(Walking ? ", walking" : ", standing")}; yaw {_trek.Yaw:F0}° to {_trek.YawGoal:F0}°; reach {_trek.Reach:F1}; lean pack {_pack.Value:F1}°{(PackAt is { } p ? $" at ({p.X:F1}, {p.Z:F1})" : "")}, walkers {_walkers.Value:F1}° ({_field.Count(e => e.Walking)})");

    /// <summary>A tick without the picture: the next is taken up afresh from the camera as it's found.</summary>
    public void End()
    {
        Active = false;
        _shown = null;
        _enemies.Clear();
    }

    /// <summary>
    /// The pack ahead as one target (section 11): the enemy nearest the character's travel inside <see cref="CameraTuning.FollowPackCone"/>,
    /// and every enemy within <see cref="CameraTuning.FollowPackRadius"/> of it; their middle, pulled toward the character by
    /// <see cref="CameraTuning.FollowPackPull"/> of the way, never past the pack's radius. A continuous function of where bodies stand.
    /// </summary>
    private Vector3? PackTarget(Vector3 player, Vector2 travel)
    {
        PackAt = null;
        if (travel.LengthSquared() < 1e-8f)
            return null;
        var way = MathF.Atan2(travel.Y, travel.X);
        (Vector3 At, float Off)? nearest = null;
        foreach (var (at, _) in _field)
        {
            var to = new Vector2(at.X - player.X, at.Z - player.Z);
            if (to.LengthSquared() < 1e-6f)
                continue;
            var off = MathF.Abs(Shot.Wrap(MathF.Atan2(to.Y, to.X) - way)) * 180 / MathF.PI;
            if (off <= _t.FollowPackCone && (nearest is not { } n || off < n.Off))
                nearest = (at, off);
        }
        if (nearest is not { } pick)
            return null;
        var members = _field.Where(e => Vector3.Distance(e.At, pick.At) <= _t.FollowPackRadius).Select(e => e.At).ToList();
        var middle = members.Aggregate(Vector3.Zero, (s, a) => s + a) / members.Count;
        var radius = MathF.Max(1, members.Max(a => Vector3.Distance(a, middle)));
        var pull = (player - middle) * _t.FollowPackPull;
        pull.Y = 0;
        if (pull.Length() > radius)
            pull *= radius / pull.Length();
        PackAt = middle + pull;
        return PackAt;
    }
}

/// <summary>
/// One of the battle's leans of the follow camera's yaw (section 11): trek's nudge toward a hunter (<see cref="NudgeLean.Toward"/>) for
/// each target, times <see cref="Share"/> of trek's hunter's, summed, bounded and eased as trek's nudges are. Nothing for a target
/// already inside the middle of the frame, or beside or behind the character's travel.
/// </summary>
public sealed class BattleLean(EnhancedTrekCamera camera, float share, Func<Vector3, Vector2, IEnumerable<Vector3>> targets) : ITrekCameraLean
{
    private const float Tick = 1f / 60;
    private float _lean;
    private int _last = int.MinValue;

    /// <summary>The share of a target's bearing it leans by (trek's hunter's <see cref="TrekCameraTuning.HunterShare"/>, in its place).</summary>
    public float Share { get; set; } = share;

    public float Bound => camera.Tuning.NudgeBound;

    /// <summary>The lean now, degrees.</summary>
    public float Value => _lean;

    public float Lean(Vector3 player, Vector2 travel, float yaw)
    {
        var t = camera.Tuning;
        var now = camera.Ticks;
        if (now - _last > 15)
            _lean = 0;
        _last = now;
        var look = (yaw + 180) * MathF.PI / 180;
        var goal = 0f;
        foreach (var at in targets(player, travel))
            goal += Share * NudgeLean.Toward(player, travel, at, t.HunterReach, t, look);
        goal = Math.Clamp(goal, -t.NudgeBound, t.NudgeBound);
        var step = (goal - _lean) * (1 - MathF.Exp(-Tick / t.NudgeEase));
        var most = t.NudgeRate * Tick;
        _lean += Math.Clamp(step, -most, most);
        return _lean;
    }
}
