using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// The head of a player whose head is a scene of its own, as Alaron's is, turning in trek toward what catches his eye (<c>ProcessVoxelObjects</c>, <c>0x80083838</c>, and <c>Bodies.Render</c>, <c>0x800142D4</c>;
/// docs/formats/actors.md#alarons-head). It's kept upright, and only turns. So does the head of a model that a mod has in his place, as far as that one goes, and
/// its eyes, where it has any that turn, go ahead of it.
/// </summary>
public sealed class PlayerGaze(PluginSet plugins)
{
    // It comes round by 3° a tick, and goes 80° from the way his neck has it.
    private const float Pace = 3 * 0.017453f, Most = 1.39624f;

    private EntityBody? _look;
    private HeadRig? _rig;
    private Vector2? _way;
    private float _most = Most;

    // How far an eye goes in a tick at the most, in degrees, and what share of the way that's left.
    private const float EyePace = 10, EyeShare = 0.4f;

    private EyeTurn _first, _second;

    /// <summary>Which way he looks: his head, and his eyes where they turn; or null for as his animation has it.</summary>
    public Gaze? Gaze => Turn is { } head ? new Gaze(head, _first, _second) : null;

    /// <summary>Which way his head is turned over his animation, or null for one whose head is of a piece with him.</summary>
    public HeadTurn? Turn { get; private set; }

    /// <summary>What his head is, for whoever draws it.</summary>
    public HeadRig? Rig => _rig;

    /// <summary>Where the nearest is that catches his eye, of the objects that the grid lists where he is and that he's within the radius of (<c>0x800838F8</c>), or null for none. Whether it's there or has been used isn't asked.</summary>
    /// <param name="at">His centre, in the map set.</param>
    public static Vector3? Target(LoadedMap map, Vector3 at)
    {
        var (best, near) = ((Vector3?)null, 100f);
        foreach (var index in map.Record.ListedAt(at - map.Origin))
        {
            if (map[index] is not { CatchesEye: true } o)
                continue;
            var place = map.Origin + o.Position;
            var away = Vector3.Distance(place, at);
            if (away < o.Radius && away < near)
                (best, near) = (place, away);
        }
        return best;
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
            (_look, _rig, _way) = (look, look is not null && plugins.ActorAsWritten(look.Actor) is { Head: not null } ? HeadRig.For(plugins, look) : null, null);
            _most = look is not null && plugins.TryGet<ActorRecord>(look.Actor) is { Head: null } && _rig is { } its ? MathF.Min(Most, its.Head.Reach.Turn * MathF.PI / 180) : Most;
        }
        if (_rig is not { } rig || !rig.Moves(state) && Turn is null || rig.Stand(state, clock) is not { } stand)
        {
            Turn = null;
            (_first, _second) = (default, default);
            return;
        }
        var placed = Matrix4x4.CreateScale(body.Scale) * Matrix4x4.CreateRotationY(MathF.Atan2(body.Heading.X, body.Heading.Y)) * Matrix4x4.CreateTranslation(body.Sphere.Position - new Vector3(0, body.Sphere.Radius, 0));
        var ahead = Vector3.Normalize(Vector3.TransformNormal(Vector3.Transform(Vector3.UnitZ, stand.Body * stand.Own.Rotation), placed));
        var flat = new Vector2(ahead.X, ahead.Z);
        if (flat.LengthSquared() < 1e-6f)
            return;
        var to = target is { } place ? place - Vector3.Transform(stand.Pivot, placed) : ahead;
        var want = new Vector2(to.X, to.Z);
        _way = want.LengthSquared() < 1e-6f ? _way ?? flat : Facing.Turn(_way ?? flat, want, Pace);
        // As the original turns it, what's from 59° to 80° off the way his neck has it takes it the whole 80°.
        var way = Facing.Turn(flat, _way.Value, _most);
        // Back from the world to how his body stands: the heading is all that turns between them, and his size does nothing to a way.
        var drawn = HeadTurn.Way(Vector3.TransformNormal(new Vector3(way.X, ahead.Y, way.Y), Matrix4x4.CreateRotationY(-MathF.Atan2(body.Heading.X, body.Heading.Y))));
        Turn = HeadTurn.Of(Quaternion.Inverse(stand.Body) * drawn.Rotation);
        if (rig.HasEyes)
        {
            var goal = target is { } seen && Matrix4x4.Invert(placed, out var back) ? Vector3.Transform(seen, back) : (Vector3?)null;
            (_first, _second) = (Nearer(_first, 0), Nearer(_second, 1));

            EyeTurn Nearer(EyeTurn eye, int which)
            {
                var to = goal is { } at ? rig.EyeToward(stand, Turn, which, at) : default;
                return new EyeTurn(Pace(eye.Turn, to.Turn), Pace(eye.Nod, to.Nod));
            }

            static float Pace(float from, float to) => MathF.Abs(to - from) < 0.05f ? to : from + Math.Clamp((to - from) * EyeShare, -EyePace, EyePace);
        }
    }
}
