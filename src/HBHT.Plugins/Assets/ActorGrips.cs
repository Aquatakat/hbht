using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>A hand's fingers as they are on something held: how each node is turned in what it's under.</summary>
/// <param name="grip">Whose pose it is, which may be another's than was asked for, or null for a closed hand that was made up.</param>
public sealed class HandPose(HandFingers hand, IReadOnlyDictionary<string, Quaternion> turns, RecordId? grip)
{
    public HandFingers Hand { get; } = hand;
    public IReadOnlyDictionary<string, Quaternion> Turns { get; } = turns;
    public RecordId? Grip { get; } = grip;
}

/// <summary>
/// How an actor's fingers close on what it holds (docs/formats/actors.md#grips), for one whose model has any.
/// </summary>
public sealed class ActorGrips
{
    private static readonly ConditionalWeakTable<PluginSet, ConcurrentDictionary<ActorRecord, ActorGrips?>> Sets = [];

    private readonly PluginSet _plugins;
    private readonly ActorRecord _actor;
    private readonly SceneJoints _joints;
    private readonly SceneFingers _fingers;
    private readonly ConcurrentDictionary<(RecordId Grip, bool IsRight), HandPose?> _poses = new();

    private ActorGrips(PluginSet plugins, ActorRecord actor, SceneJoints joints, SceneFingers fingers) => (_plugins, _actor, _joints, _fingers) = (plugins, actor, joints, fingers);

    /// <summary>An actor's, or null for one with no fingers, as all of the game's own are.</summary>
    public static ActorGrips? For(PluginSet plugins, ActorRecord actor) => Sets.GetValue(plugins, static _ => new(ReferenceEqualityComparer.Instance)).GetOrAdd(actor,
        a => SceneJoints.For(plugins, a.Scene) is { } joints && SceneFingers.Of(joints, a) is { } fingers ? new ActorGrips(plugins, a, joints, fingers) : null);

    /// <summary>The hands that have fingers, the right first.</summary>
    public IEnumerable<HandFingers> Hands => _fingers.Hands;

    /// <summary>How a hand is on a model that's held at a locator, or at a place in its stead, or null for one that's in no hand, or whose hand is as the animation has it.</summary>
    public HandPose? On(RecordId model, int locator, HandPlace? place) =>
        (place ?? _joints.Hands.Marked(locator)) is { } at && _fingers.On(at.Transform) is { } hand ? In(hand, Grips.For(_plugins, model)) : null;

    /// <summary>How a hand is on a model that a script, an errand or a shot has them hold, which is in the right hand.</summary>
    public HandPose? InHand(RecordId model) => On(model, SceneHands.Right, SceneHands.For(_actor, _joints, SceneHands.Right));

    /// <summary>A hand's pose for a grip: the model's own for it, or for the nearest it has one for, or a closed hand, or null where the animations have it closed already or it can't be told how.</summary>
    public HandPose? In(HandFingers hand, RecordId grip) => _poses.GetOrAdd((grip, hand.IsRight), _ =>
    {
        foreach (var near in Grips.InTurn(_plugins, grip))
        {
            if (_actor.Grips?.FirstOrDefault(g => g.Grip == near) is { } its && ModClip.For(_plugins, its.Animation) is { } clip && Pose(clip, hand) is { Count: > 0 } turns)
                return new HandPose(hand, turns, near);
        }
        return !StandsClosed(hand) && _fingers.Close(hand) is { } closed ? new HandPose(hand, closed, null) : null;
    });

    /// <summary>How a clip has a hand's fingers at its end, by their nodes: those it moves.</summary>
    private Dictionary<string, Quaternion> Pose(ModClip clip, HandFingers hand)
    {
        var its = hand.Joints.Select(j => j.Transform).ToHashSet();
        return clip.TurnsAt(_joints, clip.Length - 1).Where(t => its.Contains(t.Transform)).ToDictionary(t => SceneNames.Transform(t.Transform), t => t.Turn);
    }

    /// <summary>Whether they stand with a hand closed, as where an author closed it in the animations themselves.</summary>
    internal bool StandsClosed(HandFingers hand) => _actor.StateAt(_actor.InitialState) is { } stands && ModClip.For(_plugins, stands.Animation) is { } clip && _fingers.IsClosed(hand, clip.TurnsAt(_joints, 0).ToDictionary(t => t.Transform, t => t.Turn));
}

/// <summary>
/// One step of how a hand goes from what its animation has to what's held and back: by a share toward a pose, or toward the animation's own for none, from all that the steps before it come to.
/// </summary>
public readonly record struct GripLayer(HandFingers Hand, HandPose? Pose, float Share)
{
    /// <summary>How many ticks a hand takes to close on something or let it go.</summary>
    public const int Ticks = 10;

    /// <summary>Adds the steps of one hand to a list, none where it's all as the animation has it.</summary>
    /// <param name="ago">What the hand had so many ticks ago, 0 for now, up to <see cref="Ticks"/>.</param>
    public static void Add(List<GripLayer> to, HandFingers hand, Func<int, HandPose?> ago)
    {
        var was = ago(Ticks);
        if (was is not null)
            to.Add(new GripLayer(hand, was, 1));
        for (var ticks = Ticks - 1; ticks >= 0; ticks--)
        {
            var now = ago(ticks);
            if (now == was)
                continue;
            var share = (ticks + 1f) / (Ticks + 1);
            to.Add(new GripLayer(hand, now, share * share * (3 - 2 * share)));
            was = now;
        }
    }

    /// <summary>How a node is turned with the steps laid over how its animation has it.</summary>
    public static Quaternion Turn(IReadOnlyList<GripLayer> layers, string node, Quaternion animated)
    {
        var turn = animated;
        foreach (var layer in layers)
        {
            if (layer.Hand.Nodes.Contains(node))
                turn = Quaternion.Slerp(turn, layer.Pose?.Turns.GetValueOrDefault(node, animated) ?? animated, layer.Share);
        }
        return turn;
    }
}
