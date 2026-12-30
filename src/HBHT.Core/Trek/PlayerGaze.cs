using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// The head of a player whose head is a scene of its own, as Alaron's is, turning in trek toward what catches his eye, to hint at what the camera doesn't show (docs/formats/actors.md#alarons-head).
/// The original's is <c>ProcessVoxelObjects</c>, <c>0x80083838</c>, and <c>Bodies.Render</c>, <c>0x800142D4</c>; the port's settles on one thing, turns only as far as his eyes need to have it in view, looks down as well as round, and never jumps.
/// The head of a model that a mod has in his place does the same, as far as that one goes, and its eyes, where it has any that turn, go ahead of it.
/// </summary>
public sealed class PlayerGaze(PluginSet plugins)
{
    // How far he turns from the way he faces, about what a neck does with ease where the original's goes 80°, and how much further it may come to from the way his neck has it. The original's is from his neck alone, which swings by some 15° a stride and his head with it.
    private const float Most = 50, Swing = 10;

    // How far round, and how far down or up, his eyes go before his head does: less than they could, as people's heads begin to help from about there.
    private const float EyesTurn = 20, EyesNod = 10;

    // How much of his nod he has left when he's turned as far as he goes, so that his chin stays off his shoulder.
    private const float TurnedNod = 0.5f;

    // How far round from the way he faces something can be for him to notice it, which is what his neck and his eyes come to with the corner of his eye, and how far before he lets it go.
    private const float Notices = 100, LetsGo = 120;

    // How far past straight behind him something goes before he looks over the other shoulder for it.
    private const float Past = 35;

    // How quickly what's left of a change of what he looks at is made up: about 3° a tick at the most for 80°, the original's pace, but slow at both ends.
    private const float Ease = 0.1f;

    // Nearer than this across the ground, which way something is says nothing.
    private const float Under = 0.3f;

    // He keeps to something for so many ticks before something else, which must then be this much nearer. What he has he keeps a little past its radius, and for so many ticks once it's gone or out of sight.
    private const int Settled = 45, Lingers = 30;
    private const float Nearer = 0.75f, Farther = 1.15f;

    private EntityBody? _look;
    private HeadRig? _rig;
    private float _most = Most;

    private (LoadedMap Map, int Index, Vector3 At)? _seen;
    private int _held, _lost;

    // What Step was last given to look at, and how far round it is from the way he faces, carried on past 180° so that he keeps to one shoulder.
    private Vector3? _target;
    private float _bearing;

    // Which way his head was aimed last, and how far it still is from where it's aimed, turned and nodded, with how fast that's changing.
    private Vector2? _aim;
    private Vector2 _left, _speed;

    // How far an eye goes in a tick at the most, in degrees, and what share of the way that's left.
    private const float EyePace = 10, EyeShare = 0.4f;

    private EyeTurn _first, _second;

    /// <summary>Which way he looks: his head, and his eyes where they turn; or null for as his animation has it.</summary>
    public Gaze? Gaze => Turn is { } head ? new Gaze(head, _first, _second) : null;

    /// <summary>Which way his head is turned over his animation, or null for one whose head is of a piece with him.</summary>
    public HeadTurn? Turn { get; private set; }

    /// <summary>What his head is, for whoever draws it.</summary>
    public HeadRig? Rig => _rig;

    /// <summary>
    /// Settles what he looks at for a tick, and says where it is, or null for nothing: the nearest thing that catches his eye (<see cref="Catches"/>) that he's within the radius of and that isn't behind him,
    /// but for one he has already, which he keeps to unless another is well nearer.
    /// </summary>
    /// <param name="maps">The loaded chunks' objects.</param>
    /// <param name="at">His centre, in the map set.</param>
    /// <param name="heading">The way he faces, in X and Z.</param>
    public Vector3? Choose(IEnumerable<LoadedMap> maps, CollisionWorld world, Vector3 at, Vector2 heading)
    {
        (LoadedMap Map, int Index, Vector3 At)? best = null;
        var (near, kept, loaded) = (float.MaxValue, (float?)null, false);
        foreach (var map in maps)
        {
            loaded |= ReferenceEquals(map, _seen?.Map);
            foreach (var o in map.Record.Objects)
            {
                var place = map.Origin + o.Position;
                var away = Vector3.Distance(place, at);
                var isKept = _seen is { } seen && ReferenceEquals(map, seen.Map) && o.Index == seen.Index;
                if (away >= o.Radius * (isKept ? Farther : 1) || !isKept && away >= near || Round(place - at, heading) > (isKept ? LetsGo : Notices) || !Catches(map, o) || o is ContainerObject && !Sees(world, at, place))
                    continue;
                if (isKept)
                    kept = away;
                if (away < near)
                    (best, near) = ((map, o.Index, place), away);
            }
        }
        _held++;
        _lost = kept is null ? _lost + 1 : 0;
        var lets = _seen is null || !loaded || (kept is { } its ? _held >= Settled && near < its * Nearer : best is not null || _lost > Lingers);
        if (lets && (best?.Map != _seen?.Map || best?.Index != _seen?.Index))
            (_seen, _held, _lost) = (best, 0, 0);
        return _seen?.At;
    }

    /// <summary>
    /// Whether an object is one he looks at: a container that still has something in it, or what's flagged to (<see cref="MapObject.CatchesEye"/>), while it's there.
    /// The original goes by the flag alone, which most of its chests lack, and looks at what has been emptied or isn't there.
    /// </summary>
    public static bool Catches(LoadedMap map, MapObject o) => o switch
    {
        { Unlisted: true } => false,
        ContainerObject => map.IsActive(o.Index) && map.Container(o.Index) is { } c && (!c.Kind.Stays || c.Gold != 0 || c.Loot is not null || c.Record.Item is not null),
        // A container's model is looked at as the container.
        SceneObject => o.CatchesEye && map.IsActive(o.Index) && map.Linked<ContainerObject>(o) is null,
        _ => o.CatchesEye && map.IsActive(o.Index),
    };

    // How far round something is from the way he faces, in degrees to either side.
    private static float Round(Vector3 to, Vector2 heading)
    {
        var flat = new Vector2(to.X, to.Z);
        return flat.Length() <= Under ? 0 : MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(flat), Vector2.Normalize(heading)), -1, 1)) * 180 / MathF.PI;
    }

    // From about his eyes to just over it, stopping short of what it's in itself.
    private static bool Sees(CollisionWorld world, Vector3 at, Vector3 place)
    {
        var (from, to) = (at + new Vector3(0, 0.7f, 0), place + new Vector3(0, 0.5f, 0));
        var away = Vector3.Distance(from, to);
        return away <= 1.5f || !SpherePhysics.Blocked(world, from, Vector3.Lerp(from, to, 1 - 1 / away), 0.05f, skipSeeThrough: true);
    }

    /// <summary>A tick of it, after he has moved.</summary>
    /// <param name="look">How he's drawn.</param>
    /// <param name="state">The state and the clock his animation is at.</param>
    /// <param name="target">What he looks at, or null to look ahead.</param>
    public void Step(EntityBody? look, int state, int clock, Movement.Body body, Vector3? target)
    {
        if (look != _look)
        {
            (_first, _second) = (default, default);
            (_look, _rig, _aim, _left, _speed) = (look, look is not null && plugins.ActorAsWritten(look.Actor) is { Head: not null } ? HeadRig.For(plugins, look) : null, null, default, default);
            _most = look is not null && plugins.TryGet<ActorRecord>(look.Actor) is { Head: null } && _rig is { } its ? MathF.Min(Most, its.Head.Reach.Turn) : Most;
        }
        if (_rig is not { } rig || !rig.Moves(state) && Turn is null || rig.Stand(state, clock) is not { } stand)
        {
            (Turn, _aim, _left, _speed) = (null, null, default, default);
            (_first, _second) = (default, default);
            return;
        }
        var placed = Matrix4x4.CreateScale(body.Scale) * Matrix4x4.CreateRotationY(MathF.Atan2(body.Heading.X, body.Heading.Y)) * Matrix4x4.CreateTranslation(body.Sphere.Position - new Vector3(0, body.Sphere.Radius, 0));
        var goal = target is { } seen && Matrix4x4.Invert(placed, out var back) ? Vector3.Transform(seen, back) : (Vector3?)null;
        // The way his neck has it, in his scene's space, which all of this is in.
        var neck = HeadTurn.Way(Vector3.Transform(Vector3.UnitZ, stand.Body * stand.Own.Rotation));
        var aim = new Vector2(neck.Turn, neck.Nod);
        var jumps = target != _target;
        if (goal is { } place)
        {
            var to = place - stand.Eyes;
            var way = HeadTurn.Way(to);
            if (new Vector2(to.X, to.Z).Length() > Under)
                _bearing = Around(way.Turn, jumps ? 0 : _bearing);
            else if (jumps)
                _bearing = 0;
            if (MathF.Abs(_bearing) > 180 + Past)
                (_bearing, jumps) = (_bearing - MathF.CopySign(360, _bearing), true);
            // The least his head goes from straight ahead for his eyes to do the rest. Not from how his neck has it, which as he stands is to one side, and so away from what's to the other.
            var turn = Math.Clamp(Math.Clamp(0, _bearing - EyesTurn, _bearing + EyesTurn), -_most, _most);
            var nod = rig.Head.Reach.Nod * (1 - (1 - TurnedNod) * (turn / _most) * (turn / _most));
            aim = new Vector2(neck.Turn + Math.Clamp(turn - neck.Turn, -_most - Swing, _most + Swing),
                Math.Clamp(Math.Clamp(neck.Nod, way.Nod - EyesNod, way.Nod + EyesNod), MathF.Min(-nod, neck.Nod), MathF.Max(nod, neck.Nod)));
        }
        // What he looks at he follows exactly. A change of what that is, or of shoulder, is made up from where his head is.
        if (jumps && _aim is { } was)
            _left += was - aim;
        (_aim, _target) = (aim, target);
        // A critically damped spring to none left, worked out exactly over a tick.
        var (pull, fade) = (_speed + Ease * _left, MathF.Exp(-Ease));
        (_left, _speed) = ((_left + pull) * fade, (_speed - Ease * pull) * fade);
        var drawn = new HeadTurn(aim.X + _left.X, aim.Y + _left.Y, 0);
        Turn = HeadTurn.Of(Quaternion.Inverse(stand.Body) * drawn.Rotation);
        if (rig.HasEyes)
        {
            (_first, _second) = (Nearer(_first, 0), Nearer(_second, 1));

            EyeTurn Nearer(EyeTurn eye, int which)
            {
                var to = goal is { } at ? rig.EyeToward(stand, Turn, which, at) : default;
                return new EyeTurn(Pace(eye.Turn, to.Turn), Pace(eye.Nod, to.Nod));
            }

            static float Pace(float from, float to) => MathF.Abs(to - from) < 0.05f ? to : from + Math.Clamp((to - from) * EyeShare, -EyePace, EyePace);
        }
    }

    // An angle as the turn of it nearest another.
    private static float Around(float angle, float near) => angle - 360 * MathF.Round((angle - near) / 360);
}
