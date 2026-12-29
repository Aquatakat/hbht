using System.Numerics;
using HBHT.Core.Particles;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// An actor playing its animations: its <see cref="ActorStateMachine"/>, timed by its clips' lengths, and the motion of
/// its root transform, which moves its body (<c>Borg7_TickAnimation</c>). The original draws the root with its position
/// zeroed (<c>Borg7_Render</c>) and moves the body by how far that position moved each tick instead. The runtime's
/// <c>ActorAnimator</c> poses the actor's scene at the state and clock this says.
/// </summary>
public sealed class ActorMotion : IActorMotion
{
    private readonly ActorRecord _actor;
    private readonly ActorClips _clips;
    private readonly SceneSkeleton? _skeleton;
    private readonly int _heldRoot;

    // Each state's clip by its position, and whether it moves the scene, found once, as they're asked for every tick.
    private readonly ActorClip?[] _byState;
    private readonly bool[] _moves;
    private Vector3 _lastRoot;
    private bool _made;
    private ActorParticles? _particles;

    /// <summary>The state and clock the views last posed its scene at: the last a moving animation played, as a still one leaves it be.</summary>
    private (int State, int Clock)? _posed;

    /// <summary>What the views are to pose its scene at for it to be as it stands, whatever they last posed it at, or null where nothing has moved it yet.</summary>
    internal (int State, int Clock)? Pose => _posed;

    /// <param name="rolls">The stream its branches roll on (<see cref="ActorStateMachine"/>).</param>
    /// <param name="skeleton">Its scene's transforms, which its locators are posed by (<see cref="Locator"/>); none for no locators.</param>
    public ActorMotion(ActorRecord actor, ActorClips clips, IRandom rolls, SceneSkeleton? skeleton = null)
    {
        _actor = actor;
        _clips = clips;
        _skeleton = skeleton;
        _heldRoot = skeleton?.Find(SceneNames.Transform(actor.RootTransform)) ?? -1;
        _byState = new ActorClip?[actor.Positions];
        _moves = new bool[actor.Positions];
        for (var i = 0; i < _byState.Length; i++)
        {
            if (actor.StateAt(i) is { } state)
                (_byState[i], _moves[i]) = (clips.Clip(state.Animation), skeleton?.Animates(state.Animation) == true);
        }
        Machine = new ActorStateMachine(actor, Length, rolls);
        _lastRoot = Root;
        Posed();
    }

    /// <summary>
    /// The actor's motion as the views draw it (<c>Models.InstantiateActor</c>), with its locators: for a scene with animations, moving
    /// or still, which the views give an animator; null for one without, or with no asset, which they draw still. The core owns it, and
    /// the views pose its scene where it stands (Start Early).
    /// </summary>
    /// <param name="pose">The pose it's in from the first, or null for one that stands (<see cref="Strike"/>).</param>
    public static ActorMotion? AsDrawn(PluginSet plugins, ActorRecord actor, IRandom rolls, BodyPose? pose = null)
    {
        if (ActorScenes.Of(plugins).Get(actor.Scene) is not { HasAnimator: true } scene)
            return null;
        var motion = new ActorMotion(actor, scene.Clips(actor.RootTransform), rolls, scene.Skeleton);
        if (pose is not null)
            motion.Strike(pose);
        return motion;
    }

    /// <summary>
    /// The middle of an actor in a pose, across the ground from where it's placed, in the scene's space (X to its left, Z ahead): halfway through its joints each way, so that a part that a death flings
    /// off doesn't draw it away. Where it's placed, for a scene that isn't there or has none.
    /// </summary>
    internal static Vector2 MiddleIn(PluginSet plugins, ActorRecord actor, BodyPose pose)
    {
        if (AsDrawn(plugins, actor, new Lcg(), pose) is not { _skeleton: { } skeleton, _posed: var (state, clock) } motion || ActorScenes.Of(plugins).Get(actor.Scene) is not { Joints.All: { Count: > 0 } joints })
            return default;
        var at = joints.Values.Select(j => Vector3.Transform(j.Pivot, skeleton.At(j.Node, actor.StateAt(state)!.Animation, clock - 1, motion._heldRoot, motion._clips.Pivot))).ToList();
        return new Vector2(Half(p => p.X), Half(p => p.Z));

        float Half(Func<Vector3, float> of) => at.Select(of).Order().ElementAt(at.Count / 2);
    }

    public ActorStateMachine Machine { get; }

    public ActorClips Clips => _clips;

    /// <summary>The animation the actor is asked for.</summary>
    public int Request
    {
        get => Machine.Request;
        set => Machine.Request = value;
    }

    /// <summary>The length in ticks of the state playing, which a cut-scene's animation waits for.</summary>
    public int StateLength => Machine.Length(Machine.State);

    public int Frame => Machine.Clock;

    public int State => Machine.State;

    public bool Entered { get; private set; }

    /// <summary>Whether the last tick took it from the end of the stretch of a pose back to its start, which are seldom alike, so that the views ease from one to the other.</summary>
    public bool Turned { get; private set; }

    /// <summary>The stretch of its state that its pose plays (<see cref="Strike"/>), for as long as it's asked for that, or null for none.</summary>
    private (int Request, int From, int To)? _stretch;

    /// <summary>How many ticks the stretch of its pose is, or 0 for none.</summary>
    public int StretchLength => _stretch is { } s ? s.To - s.From + 1 : 0;

    /// <summary>
    /// Its scene's emitters, which it starts for its request on every state it enters, as <c>ActorStateMachine.Tick</c>
    /// does (<c>ActorParticles.Entered</c>), and once as it's made (<c>0x800960e0</c>), which the port does on its first
    /// tick, once it's in the world. Null when its scene has none.
    /// </summary>
    public ActorParticles? Particles
    {
        get => _particles;
        set => (_particles, _made) = (value, value is not null || _starts is not null);
    }

    /// <summary>
    /// Who hears the requests its emitters start for, where <see cref="Particles"/> would start them: a battle's recording, which the
    /// views start their own emitters from as they draw the tick (Start Early). Heard as it's made and on every state it enters, as
    /// <see cref="Particles"/> is.
    /// </summary>
    public Action<int>? Starts
    {
        get => _starts;
        set => (_starts, _made) = (value, value is not null || _particles is not null);
    }

    private Action<int>? _starts;

    /// <summary>Its emitters start for <paramref name="request"/>: its own, and whoever hears of it.</summary>
    private void Start(int request)
    {
        _particles?.Entered(request);
        _starts?.Invoke(request);
    }

    /// <summary>
    /// Where the root transform stands at the state's clock, in the scene's space. An animation that doesn't drive the
    /// root, or that the scene doesn't have, leaves it at the origin, which moves nothing.
    /// </summary>
    public Vector3 Root =>
        ClipOf(Machine.State)?.Root is { } root ? root[Math.Min(Machine.Clock - 1, root.Count - 1)] : Vector3.Zero;

    /// <summary>How far the root still moves forward to the end of the state it's in, if nothing cuts it short.</summary>
    internal float RootLeft =>
        ClipOf(Machine.State)?.Root is { Count: > 0 } root
            ? root[Math.Min(StateLength, root.Count) - 1].Z - Root.Z
            : 0;

    /// <summary>
    /// One tick toward <paramref name="request"/>, returning how far the root moved forward, along the model's +Z
    /// (<c>Borg7Header.unk2c</c>).
    /// </summary>
    public float Tick(int request) => TickMotion(request).Z;

    /// <summary>
    /// One tick toward <paramref name="request"/>, returning how far the root moved in the scene's space: nothing on a
    /// tick that enters a state or the two after (<see cref="ActorStateMachine.RootMoves"/>). The first tick moves it
    /// from where its initial state starts.
    /// </summary>
    public Vector3 TickMotion(int request)
    {
        Request = request;
        Step();
        var root = Root;
        var moved = Machine.RootMoves ? root - _lastRoot : Vector3.Zero;
        _lastRoot = root;
        return moved;
    }

    /// <summary>
    /// One tick toward the request, starting the emitters on making it and on each state it enters. Returns whether it
    /// entered a state, by a branch or by restarting.
    /// </summary>
    public bool Step()
    {
        if (_made)
        {
            _made = false;
            Start(Machine.Request);
        }
        if (_stretch is { } stretch && Machine.Request == stretch.Request)
        {
            Entered = Turned = Machine.TickWithin(stretch.From, stretch.To);
        }
        else
        {
            _stretch = null;
            Turned = false;
            Entered = Machine.Tick();
        }
        Posed();
        if (!Entered)
            return false;
        Start(Machine.Request);
        return true;
    }

    /// <summary>
    /// Starts the emitters it starts as it's made, for the request it has now (<c>Actor.Create</c>, <c>0x800960e0</c>), rather than on
    /// its first tick: for an actor asked for another request on that tick, as the spells' visuals are.
    /// </summary>
    public void Made()
    {
        if (!_made)
            return;
        _made = false;
        Start(Machine.Request);
    }

    /// <summary>Plays a state from its first tick, as a branch does.</summary>
    public void Enter(int state)
    {
        _stretch = null;
        Machine.Enter(state);
        Posed();
    }

    /// <inheritdoc/>
    public IReadOnlyList<float>? StepsIn(int request) => _actor.Steps is { Count: > 0 } steps ? steps.GetValueOrDefault(Requests.Id(request)) : null;

    /// <inheritdoc/>
    public void Restart() => Enter(_actor.InitialState);

    /// <summary>Enters the state a request leads to partway through, at <paramref name="clock"/> (<see cref="ActorStateMachine.Join"/>).</summary>
    public void Join(int request, int clock)
    {
        _stretch = null;
        Machine.Join(request, clock);
        Posed();
    }

    /// <summary>
    /// Puts it in a pose at once, with nothing played on the way there: where in its state the pose starts, which is held by not ticking it, or gone on with by ticking it
    /// toward the pose's request. All of an animation goes on by the actor's own states, and a stretch of one within its state. It rolls nothing and starts no emitters (docs/systems/wanderers.md#a-pose).
    /// </summary>
    public void Strike(BodyPose pose)
    {
        if (Machine.Actor.StateFor(pose.Request) is not { } state)
            return;
        Request = pose.Request;
        var from = AnimationShare.Tick(pose.Start, Machine.Length(state));
        Machine.Enter(state, from);
        _stretch = pose is { Stop: { } stop, PlaysAll: false } ? (pose.Request, from, Math.Max(from, AnimationShare.Tick(stop, Machine.Length(state)))) : null;
        _lastRoot = Root;
        Posed();
    }

    /// <summary>
    /// Where its locator <paramref name="locator"/> is in its scene's space, as the views pose the scene where the motion stands
    /// (<c>SceneGetLocatorPos</c>, <c>0x8009ECD0</c>, before the body's place, turn and scale): a matrix whose translation is the
    /// locator's place. Null if its scene has no such locator, or no transforms were given.
    /// </summary>
    public Matrix4x4? Locator(int locator)
    {
        if (_skeleton is null)
            return null;
        if (_posed is not var (state, clock))
            return _skeleton.Locator(locator, null, 0);
        return _skeleton.Locator(locator, _actor.StateAt(state)!.Animation, clock - 1, _heldRoot, _clips.Pivot);
    }

    /// <summary>Where a locator is with the scene posed at a state and its clock that were kept (<see cref="Pose"/>), or at rest for a state under 0.</summary>
    /// <param name="head">Which way its head is turned over that, by <paramref name="rig"/>, or null for as the animation has it.</param>
    internal Matrix4x4? LocatorAt(int locator, int state, int clock, HeadRig? rig = null, HeadTurn? head = null)
    {
        var at = state < 0 ? _skeleton?.Locator(locator, null, 0) : _skeleton?.Locator(locator, _actor.StateAt(state)!.Animation, clock - 1, _heldRoot, _clips.Pivot);
        return at is { } stands && rig is not null ? stands * rig.MoveOf(_skeleton!.Find(SceneNames.Locator(locator)), state, clock, head) : at;
    }

    /// <summary>Where a hand is that isn't one of its scene's locators (<see cref="SceneHands"/>), as <see cref="Locator"/> has one that is.</summary>
    public Matrix4x4? At(HandPlace hand)
    {
        if (_skeleton?.Find(SceneNames.Transform(hand.Transform)) is not (>= 0 and var node))
            return null;
        return hand.Matrix * (_posed is var (state, clock) ? _skeleton.At(node, _actor.StateAt(state)!.Animation, clock - 1, _heldRoot, _clips.Pivot) : _skeleton.At(node, null, 0));
    }

    /// <summary>Whether its scene has locator <paramref name="locator"/>.</summary>
    public bool HasLocator(int locator) => _skeleton?.HasLocator(locator) == true;

    /// <summary>The views pose the scene where it stands now if its state's animation moves it; a still one leaves the last pose.</summary>
    private void Posed()
    {
        if (_moves[Machine.State])
            _posed = (Machine.State, Machine.Clock);
    }

    private ActorClip? ClipOf(int state) => state >= 0 && state < _byState.Length ? _byState[state] : null;

    /// <summary>A state's length in ticks: its clip's, or 1 for an animation the scene doesn't have.</summary>
    private int Length(int state) => ClipOf(state)?.Length ?? 1;
}
