using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// An actor's face, over whatever animation plays (docs/formats/actors.md#expressions): how much there is of each of its model's shape keys, by the animation, what's on its face and a blink, and what its bones do besides. Only a
/// model of a mod's own has one. The views put it on the scene.
/// </summary>
public sealed class FaceRig
{
    private static readonly ConditionalWeakTable<PluginSet, ConcurrentDictionary<ActorRecord, FaceRig?>> Known = [];

    private readonly ActorRecord _actor;
    private readonly SceneFace _scene;
    private readonly HashSet<int> _asleep;

    private FaceRig(PluginSet plugins, ActorRecord actor, ActorFace face, SceneFace scene)
    {
        (_actor, Face, _scene) = (actor, face, scene);
        Blinks = !actor.Unblinking && face.Expressions.ContainsKey(Expressions.Blink);
        _asleep = Blinks ? Asleep(plugins, actor) : [];
    }

    public ActorFace Face { get; }

    /// <summary>The shape keys there are, in the order of <see cref="Weigh"/>.</summary>
    public IReadOnlyList<FaceShape> Shapes => _scene.Shapes;

    /// <summary>Whether it blinks by itself.</summary>
    public bool Blinks { get; }

    /// <summary>An actor's, or null for one with none, as all of the game's are.</summary>
    public static FaceRig? For(PluginSet plugins, ActorRecord actor) =>
        Known.GetValue(plugins, _ => []).GetOrAdd(actor, a => ActorFace.For(plugins, a) is { } face && ActorScenes.Of(plugins).Get(a.Scene)?.Face is { } scene ? new FaceRig(plugins, a, face, scene) : null);

    /// <summary>How far shut its eyes are by themselves on a tick: never in a state that someone dead or lying down is in.</summary>
    public float BlinkAt(int state, uint seed, int tick) => Blinks && !_asleep.Contains(state) ? Blinking.At(seed, tick) : 0;

    /// <summary>Whether a state's animation moves any shape key.</summary>
    public bool Moves(int state) => _actor.StateAt(state) is { } its && _scene.Moves(its.Animation);

    /// <summary>How much there is of each shape key.</summary>
    /// <param name="state">The state whose animation has it posed, or under 0 for at rest, and <paramref name="clock"/> how far into it, from 1.</param>
    public void Weigh(int state, int clock, FaceMix? shows, float blink, Span<float> into)
    {
        _scene.At(state < 0 ? null : _actor.StateAt(state)?.Animation, clock - 1, into);
        if (shows is null && blink <= 0)
            return;
        Span<float> most = stackalloc float[into.Length];
        for (var i = 0; i < into.Length; i++)
            most[i] = MathF.Max(1, into[i]);
        foreach (var (make, share) in Made(shows, blink))
        {
            foreach (var (shape, more) in make.Shapes)
            {
                into[shape] += more * share;
                most[shape] = MathF.Max(most[shape], more);
            }
            foreach (var pose in make.Poses)
            {
                foreach (var (shape, more) in pose.Shapes)
                {
                    into[shape] += more * share;
                    most[shape] = MathF.Max(most[shape], more);
                }
            }
        }
        // A smile that shuts the eyes some and a blink come to no more than shut.
        for (var i = 0; i < into.Length; i++)
            into[i] = MathF.Min(into[i], most[i]);
    }

    /// <summary>What its bones do over the animation, each by its share, the later over the earlier.</summary>
    public IEnumerable<FaceBone> Bones(FaceMix? shows, float blink)
    {
        foreach (var (make, share) in Made(shows, blink))
        {
            foreach (var pose in make.Poses)
            {
                foreach (var bone in pose.Bones)
                    yield return new FaceBone(bone.Node, bone.Move * share, Quaternion.Slerp(Quaternion.Identity, bone.Turn, share), Vector3.Lerp(Vector3.One, bone.Size, share));
            }
        }
    }

    /// <summary>Whether any expression of it moves bones, rather than shape keys alone.</summary>
    public bool HasBones => Face.Expressions.Values.Any(e => e.Poses.Any(p => p.Bones.Count > 0));

    private IEnumerable<(FaceMake Make, float Share)> Made(FaceMix? shows, float blink)
    {
        var isShut = false;
        foreach (var (expression, strength) in shows?.Parts ?? [])
        {
            // Eyes that are shut by being told to don't blink further.
            var share = expression == Expressions.Blink ? MathF.Max(strength, blink) : strength;
            isShut |= expression == Expressions.Blink;
            if (share > 0 && Face.Expressions.TryGetValue(expression, out var make))
                yield return (make, share);
        }
        if (!isShut && blink > 0 && Face.Expressions.TryGetValue(Expressions.Blink, out var shut))
            yield return (shut, blink);
    }

    /// <summary>The states that a death or a request that's on the ground leads to, and what goes on from them by itself.</summary>
    private static HashSet<int> Asleep(PluginSet plugins, ActorRecord actor)
    {
        var lying = plugins.All<RequestRecord>(RecordTypes.Request).Where(r => r.OnGround).Select(r => Requests.Number(r.Id)).Append(Body.Dying).ToHashSet();
        var found = new HashSet<int>();
        var on = new Queue<(int State, int Request)>(actor.States.SelectMany(s => s.Branches).Where(b => lying.Contains(b.Number)).Select(b => (b.State, b.Number)));
        while (on.TryDequeue(out var at))
        {
            if (at.State == actor.InitialState || !found.Add(at.State) || actor.StateAt(at.State) is not { } state)
                continue;
            foreach (var branch in state.Branches)
            {
                if (branch.Number == at.Request || branch.Number == Requests.Any && state.Branches.Count == 1)
                    on.Enqueue((branch.State, at.Request));
            }
        }
        return found;
    }
}
