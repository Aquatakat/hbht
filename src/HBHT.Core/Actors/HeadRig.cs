using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>Which way a head is, from facing ahead with its body, in degrees (docs/formats/actors.md#heads).</summary>
/// <param name="Turn">Turned to their right, or to their left under 0.</param>
/// <param name="Nod">Nodded down, or up under 0.</param>
/// <param name="Tilt">Tilted to their right shoulder, or to their left under 0.</param>
public readonly record struct HeadTurn(float Turn, float Nod, float Tilt)
{
    /// <summary>As their body faces.</summary>
    public static readonly HeadTurn Ahead;

    public static HeadTurn operator +(HeadTurn a, HeadTurn b) => new(a.Turn + b.Turn, a.Nod + b.Nod, a.Tilt + b.Tilt);

    public static HeadTurn Mix(HeadTurn from, HeadTurn to, float share) =>
        new(float.Lerp(from.Turn, to.Turn, share), float.Lerp(from.Nod, to.Nod, share), float.Lerp(from.Tilt, to.Tilt, share));

    /// <summary>The turn it is of what faces along Z with Y up, where X is their left.</summary>
    internal Quaternion Rotation => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Turn * Degree) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, Nod * Degree) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Tilt * Degree);

    internal static HeadTurn Of(Quaternion turn)
    {
        var way = Way(Vector3.Transform(Vector3.UnitZ, turn));
        var side = Vector3.Transform(Vector3.UnitX, Quaternion.Inverse(way.Rotation) * turn);
        return way with { Tilt = MathF.Atan2(side.Y, side.X) / Degree };
    }

    /// <summary>The way to look for what's in a direction, with no tilt.</summary>
    internal static HeadTurn Way(Vector3 to) => new(-MathF.Atan2(to.X, to.Z) / Degree, -MathF.Asin(Math.Clamp(to.Y / to.Length(), -1, 1)) / Degree, 0);

    private const float Degree = MathF.PI / 180;
}

/// <summary>Which way an eye is, from ahead of its head, in degrees: to their right, and down. None is as the animation has it.</summary>
public readonly record struct EyeTurn(float Turn, float Nod)
{
    public static EyeTurn Mix(EyeTurn from, EyeTurn to, float share) => new(float.Lerp(from.Turn, to.Turn, share), float.Lerp(from.Nod, to.Nod, share));
}

/// <summary>Which way someone looks, over their animation (docs/formats/actors.md#heads).</summary>
/// <param name="Head">Which way their head is, or null for as the animation has it.</param>
/// <param name="First">Which way the first of their eyes is, of a model whose eyes turn (<see cref="SceneHead.Eyes"/>), and <paramref name="Second"/> the second.</param>
public readonly record struct Gaze(HeadTurn? Head, EyeTurn First = default, EyeTurn Second = default)
{
    public EyeTurn Eye(int which) => which == 0 ? First : Second;

    /// <summary>The same, or null for one that's as the animation has it all.</summary>
    internal Gaze? OrNone => Head is null && First == default && Second == default ? null : this;
}

/// <summary>How a head stands on its body as an animation has it, in its scene's space.</summary>
/// <param name="Pivot">What it turns about.</param>
/// <param name="Eyes">Between its eyes, or about where they are on one whose eyes are painted.</param>
/// <param name="Body">How its body is turned: ahead along Z and up along Y.</param>
/// <param name="Own">Which way the animation itself has it.</param>
public readonly record struct HeadStand(Vector3 Pivot, Vector3 Eyes, Quaternion Body, HeadTurn Own)
{
    /// <summary>What the first of its eyes turns about, where it has any that do, and <see cref="Second"/> the second.</summary>
    public Vector3 First { get; init; }

    public Vector3 Second { get; init; }
}

/// <summary>
/// An actor's head as it's turned over whatever animation plays (docs/formats/actors.md#heads). It works out where the head is by the core's own pose of the scene, and the turn as a move in the scene's space that all the head's
/// parts make as one, which the views make with their nodes and the core with its locators.
/// </summary>
public sealed class HeadRig
{
    private static readonly ConditionalWeakTable<PluginSet, ConcurrentDictionary<ActorRecord, HeadRig?>> Known = [];

    // How upright a body is, by its up's own height, for its head to be kept by the world's up: all of it from the second, and by the body's own under the first, as someone lying down.
    private const float Leant = 0.2f, Upright = 0.6f;

    // From here round to right behind them, someone looked for behind them is given up on, so that a head doesn't go from one shoulder to the other as they cross behind it.
    private const float Behind = 150;

    private readonly ActorRecord _actor;
    private readonly SceneSkeleton _skeleton;
    private readonly int _heldRoot, _body;
    private readonly Vector3 _rootPivot;
    private readonly HashSet<int> _parts;
    private readonly int[] _eyes;
    private readonly int _first;
    private readonly Quaternion _ahead, _bodyAhead;

    private HeadRig(ActorRecord actor, SceneHead head, SceneSkeleton skeleton, Vector3 rootPivot)
    {
        (_actor, Head, _skeleton, _rootPivot) = (actor, head, skeleton, rootPivot);
        _heldRoot = skeleton.Find(SceneNames.Transform(actor.RootTransform));
        _first = skeleton.Find(head.Nodes[0]);
        _parts = [.. head.Nodes.Select(skeleton.Find).Where(n => n >= 0)];
        _eyes = [.. head.Eyes.Select(skeleton.Find).Where(n => n >= 0)];
        _body = skeleton.ParentOf(_first);
        (_ahead, _bodyAhead) = head.IsDrawnAhead ? (Quaternion.Identity, Quaternion.Identity) : (Back(_first), Back(_body));

        Quaternion Back(int node) => node >= 0 && TurnOf(skeleton.At(node, null, 0)) is { } rests ? Quaternion.Inverse(rests) : Quaternion.Identity;
    }

    /// <summary>Whether it has eyes that turn by themselves.</summary>
    public bool HasEyes => _eyes.Length > 0;

    /// <summary>Which parts it is, and how far it goes.</summary>
    public SceneHead Head { get; }

    /// <summary>An actor's, or null for one with no head that can be told, or whose scene isn't there.</summary>
    public static HeadRig? For(PluginSet plugins, ActorRecord actor) =>
        Known.GetValue(plugins, _ => []).GetOrAdd(actor, a => SceneHead.For(plugins, a) is { } head && ActorScenes.Of(plugins).Get(a.Scene) is { } scene && scene.Skeleton.Find(head.Nodes[0]) >= 0
            ? new HeadRig(a, head, scene.Skeleton, scene.Clips(a.RootTransform).Pivot) : null);

    /// <summary>An entity's, or null for one with none.</summary>
    public static HeadRig? For(PluginSet plugins, EntityBody look) => plugins.TryGet<ActorRecord>(look.Actor) is { } actor ? For(plugins, actor) : null;

    /// <summary>Whether a state's animation moves the scene, rather than leave it as it was posed last.</summary>
    internal bool Moves(int state) => _actor.StateAt(state) is { } s && _skeleton.Animates(s.Animation);

    /// <summary>How it stands with its scene posed at a state and its clock, or at rest for a state under 0. Null where the animation has it at no size.</summary>
    public HeadStand? Stand(int state, int clock)
    {
        var (head, body) = (At(_first, state, clock), _body >= 0 ? At(_body, state, clock) : Matrix4x4.Identity);
        if (TurnOf(head) is not { } faces || TurnOf(body) is not { } bears)
            return null;
        (faces, bears) = (faces * _ahead, bears * _bodyAhead);
        var (up, ahead) = (Vector3.Transform(Vector3.UnitY, bears), Vector3.Transform(Vector3.UnitZ, bears));
        var share = Math.Clamp((up.Y - Leant) / (Upright - Leant), 0, 1);
        var top = Vector3.Normalize(Vector3.Lerp(up, Vector3.UnitY, share * share * (3 - 2 * share)));
        var front = ahead - top * Vector3.Dot(ahead, top);
        // One bent double over the world's up has their face where their top was.
        front = front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.Normalize(up - top * Vector3.Dot(up, top));
        var side = Vector3.Cross(top, front);
        var stands = Quaternion.CreateFromRotationMatrix(new Matrix4x4(side.X, side.Y, side.Z, 0, top.X, top.Y, top.Z, 0, front.X, front.Y, front.Z, 0, 0, 0, 0, 1));
        var (first, second) = (Eye(0), Eye(1));
        var eyes = _eyes.Length switch { 0 => Vector3.Transform(Head.Middle, head), 1 => first, _ => (first + second) / 2 };
        return new HeadStand(Vector3.Transform(Head.Pivot, head), eyes, stands, HeadTurn.Of(Quaternion.Inverse(stands) * faces)) { First = first, Second = second };

        Vector3 Eye(int which) => which < _eyes.Length ? At(_eyes[which], state, clock).Translation : default;
    }

    /// <summary>How it stands as it comes in, before anything has posed it.</summary>
    public HeadStand? AtFirst => Stand(_actor.InitialState, 1);

    /// <summary>The way for it to look at a place in its scene's space, as far as it goes. The tilt is as the animation has it.</summary>
    public HeadTurn Toward(HeadStand stand, Vector3 place)
    {
        var to = Vector3.Transform(place - stand.Eyes, Quaternion.Inverse(stand.Body));
        if (to.LengthSquared() < 1e-6f)
            return stand.Own;
        var way = HeadTurn.Way(to);
        var back = Math.Clamp((180 - MathF.Abs(way.Turn)) / (180 - Behind), 0, 1);
        var far = Within(stand, way with { Tilt = stand.Own.Tilt });
        return far with { Turn = far.Turn * back, Nod = far.Nod * back };
    }

    /// <summary>The way for one of its eyes to look at a place in its scene's space with the head some way, as far as an eye goes.</summary>
    /// <param name="head">Which way the head is, or null for as the animation has it.</param>
    public EyeTurn EyeToward(HeadStand stand, HeadTurn? head, int eye, Vector3 place)
    {
        var turned = head ?? stand.Own;
        var pivot = Vector3.Transform(eye == 0 ? stand.First : stand.Second, Move(stand, turned));
        var to = place - pivot;
        if (to.LengthSquared() < 1e-6f)
            return default;
        var way = HeadTurn.Way(Vector3.Transform(to, Quaternion.Inverse(stand.Body * turned.Rotation)));
        var about = HeadTurn.Way(Vector3.Transform(to, Quaternion.Inverse(stand.Body)));
        // As the head gives up on what goes round behind, and as an eye does for a head that's turned from it.
        var back = Math.Clamp((180 - MathF.Max(MathF.Abs(way.Turn), MathF.Abs(about.Turn))) / (180 - Behind), 0, 1);
        var far = EyesWithin(new EyeTurn(way.Turn, way.Nod));
        return new EyeTurn(far.Turn * back, far.Nod * back);
    }

    /// <summary>A turn kept to how far an eye goes.</summary>
    public EyeTurn EyesWithin(EyeTurn turn) => new(Math.Clamp(turn.Turn, -Head.EyeReach.Turn, Head.EyeReach.Turn), Math.Clamp(turn.Nod, -Head.EyeReach.Nod, Head.EyeReach.Nod));

    /// <summary>The move that has one of its eyes some way, in its scene's space, once the head has made its own: about where it is, from how the head faces.</summary>
    public static Matrix4x4 EyeMove(HeadStand stand, HeadTurn? head, int eye, EyeTurn to)
    {
        var turned = head ?? stand.Own;
        var pivot = Vector3.Transform(eye == 0 ? stand.First : stand.Second, Move(stand, turned));
        var faces = stand.Body * turned.Rotation;
        var turn = faces * new HeadTurn(to.Turn, to.Nod, 0).Rotation * Quaternion.Inverse(faces);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(turn)) * Matrix4x4.CreateTranslation(pivot);
    }

    /// <summary>A turn kept to how far the head goes. An animation that has it further is let be.</summary>
    public HeadTurn Within(HeadStand stand, HeadTurn turn)
    {
        return new HeadTurn(Kept(turn.Turn, Head.Reach.Turn, stand.Own.Turn), Kept(turn.Nod, Head.Reach.Nod, stand.Own.Nod), Kept(turn.Tilt, Head.Reach.Tilt, stand.Own.Tilt));

        static float Kept(float to, float reach, float own) => Math.Clamp(to, MathF.Min(-reach, own), MathF.Max(reach, own));
    }

    /// <summary>The move that has it some way, in its scene's space, for the scene as it's posed there: every part of the head makes it.</summary>
    public static Matrix4x4 Move(HeadStand stand, HeadTurn to)
    {
        var turn = stand.Body * to.Rotation * Quaternion.Inverse(stand.Own.Rotation) * Quaternion.Inverse(stand.Body);
        return Matrix4x4.CreateTranslation(-stand.Pivot) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(turn)) * Matrix4x4.CreateTranslation(stand.Pivot);
    }

    /// <summary><see cref="Move(HeadStand, HeadTurn)"/> at a state and its clock, or null where there's nothing to turn.</summary>
    public Matrix4x4? Move(int state, int clock, HeadTurn to) => Stand(state, clock) is { } stand ? Move(stand, to) : null;

    /// <summary>Whether a node of the scene is part of the head, so that it goes where that does.</summary>
    internal bool Has(int node)
    {
        for (var at = node; at >= 0; at = _skeleton.ParentOf(at))
        {
            if (_parts.Contains(at))
                return true;
        }
        return false;
    }

    /// <summary>The move that a node of the scene makes with the head turned, or none for one that's no part of it.</summary>
    internal Matrix4x4 MoveOf(int node, int state, int clock, HeadTurn? to) => to is { } turn && Has(node) && Move(state, clock, turn) is { } move ? move : Matrix4x4.Identity;

    private Matrix4x4 At(int node, int state, int clock) =>
        state < 0 ? _skeleton.At(node, null, 0) : _skeleton.At(node, _actor.StateAt(state)!.Animation, clock - 1, _heldRoot, _rootPivot);

    private static Quaternion? TurnOf(Matrix4x4 at) => Matrix4x4.Decompose(at, out _, out var turn, out _) && float.IsFinite(turn.W) ? Quaternion.Normalize(turn) : null;
}
