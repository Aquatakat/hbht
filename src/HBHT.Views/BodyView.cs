using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Lights;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a body that isn't the player (<c>renderPlayers</c>): its entity's actor at its scale, standing at
/// the body's feet and facing its heading, faded by its distance from the camera's aim, lit by the point lights
/// that reach it, with its shadow. The core steps its animations with the body, as it does the player's.
/// A wanderer's view and a cut-scene actor's derive from it and add what is theirs.
/// </summary>
/// <remarks>
/// A wanderer's actor's scene is built off the main thread (<see cref="ChunkBuilder"/>,
/// docs/adr/0025-chunks-load-off-the-main-thread.md), and drawn once it's built (<see cref="TakeBuilt"/>). Its motion, which the
/// core steps the body by, is made at once, rolling as it would have, and plays from the first tick whether the scene is
/// there or not, so nothing the game does waits on the build.
/// </remarks>
public abstract partial class BodyView : Node3D
{
    private Level? _model;
    private Node3D? _turn;
    private PendingBody? _pending;
    private readonly BodyPose? _pose;
    private readonly ShadowView? _shadow;
    private readonly Models? _models;

    /// <summary>What it holds in each attachment slot, the model drawn for it, and its billboards' facing nodes (body <c>+0x730</c>).</summary>
    private readonly (HeldModel Held, Level Level, List<Node3D> Facings, Sway? Hangs)?[] _held = new (HeldModel, Level, List<Node3D>, Sway?)?[3];

    /// <summary>The nodes made for the hands its scene doesn't mark.</summary>
    private readonly Dictionary<HandPlace, Node3D> _hands = [];

    private readonly PluginSet? _plugins;
    private readonly ActorRecord? _actor;

    /// <summary>What it holds that hangs hangs straight down and doesn't swing, as a swing goes by every tick before it.</summary>
    protected bool HoldsStill { get; init; }

    /// <summary>Its right hand, where that isn't its scene's locator 0, once something's been put in it.</summary>
    private (HandPlace? Place, bool Known) _right;

    /// <summary>The meshes of its actor and of what it holds, made again as what it holds changes.</summary>
    private GeometryInstance3D[]? _meshes;

    /// <summary>
    /// Makes the view of <paramref name="body"/>, which looks like <paramref name="look"/>. A derived view calls
    /// <see cref="Sync"/> when it has made what it adds.
    /// </summary>
    /// <param name="shadow">The shadow texture, or null for a body with no shadow.</param>
    /// <param name="builder">What builds its actor's scene off the main thread; with none, it's built at once.</param>
    /// <param name="owned">
    /// The actor's motion as the core owns and steps it, a combatant's (Start Early), which the view only poses its scene by, as a battle's
    /// recording has it (<see cref="ActorAnimator.Follow(int, int)"/>), with emitters of its own the recording starts; none for a body
    /// whose view makes its motion.
    /// </param>
    /// <param name="pose">The pose it's in from the first time it's drawn, or none (<see cref="Core.Trek.Wanderer.Pose"/>).</param>
    protected BodyView(string name, Body body, EntityBody look, PluginSet plugins, Models models, Texture2D? shadow, ChunkBuilder? builder = null,
        ActorMotion? owned = null, BodyPose? pose = null)
    {
        _pose = pose;
        Body = body;
        Name = name;
        _models = models;
        _plugins = plugins;
        if (plugins.TryGet<ActorRecord>(look.Actor) is { } actor)
        {
            _actor = actor;
            if (owned is not null)
            {
                if (models.InstantiateActor(actor, motion: owned, recorded: true) is var (ownedNode, follower))
                {
                    Attach(ownedNode, follower);
                    _follower = follower;
                }
            }
            else if (builder is not null && models.Glb(actor.Scene) is { } glb)
                Build(actor, glb, models, builder);
            else if (models.InstantiateActor(actor, rolls: models.BodyRolls) is var (node, animator))
            {
                Attach(node, animator);
                if (animator is not null)
                {
                    if (pose is not null)
                    {
                        animator.Motion.Strike(pose);
                        animator.Follow();
                    }
                    Motion = animator;
                }
            }
        }
        if (shadow is not null)
        {
            _shadow = new ShadowView(shadow);
            AddChild(_shadow);
            _shadow.TopLevel = true;
        }
        // It moves with the physics tick, unlike the chunks' scenery it's under.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.On;
    }

    protected BodyView()
    {
        Body = null!;
    }

    public Body Body { get; }

    /// <summary>Its animations, which the core ticks as the body steps.</summary>
    public IActorMotion Motion { get; private set; } = IActorMotion.Still;

    /// <summary>The animator that poses its scene by a motion the core owns, which <see cref="Sync"/> follows; none otherwise.</summary>
    private readonly ActorAnimator? _follower;

    /// <summary>Draws its actor's scene once it's been built off the main thread, if it has. Once a frame.</summary>
    public void TakeBuilt()
    {
        if (_pending is not { Done: true } pending)
            return;
        _pending = null;
        if (pending.Built is not var (node, animator))
            return;
        pending.Taken = true;
        Attach(node, animator);
        // A pose that's held is never ticked, which is what poses the scene.
        if (_pose is not null)
            animator?.Follow();
        Sync();
        // Only an animator of the motion made beforehand: the game never waits on the build for how the body moves.
        if (animator is not null && pending.Plays)
        {
            // Its emitters start on the main thread, which steps the particles.
            animator.Particles = _models!.Particles?.For(pending.Actor, node);
            pending.Animator = animator;
        }
    }

    /// <summary>
    /// Lets go of its actor's scene if it's being built off the main thread and hasn't been drawn, as the view goes: freed now
    /// if it's built, else by the builder once it is.
    /// </summary>
    public void AbandonBuilt()
    {
        _pending?.Abandon();
        _pending = null;
    }

    /// <summary>
    /// Makes the actor's motion now, as building its scene at once would, and builds the scene off the main thread, for
    /// <see cref="TakeBuilt"/> to draw.
    /// </summary>
    private void Build(ActorRecord actor, GlbScene glb, Models models, ChunkBuilder builder)
    {
        var motion = ActorAnimator.Animated(glb) ? ActorAnimator.MotionFor(actor, glb, models.BodyRolls) : null;
        if (_pose is not null)
            motion?.Strike(_pose);
        var pending = _pending = new PendingBody(actor, motion);
        if (motion is not null)
            Motion = pending;
        builder.Build(() =>
        {
            (Node3D, ActorAnimator?)? built = null;
            try
            {
                built = models.InstantiateActor(actor, particles: false, motion: motion);
            }
            finally
            {
                pending.Finish(built);
            }
        });
    }

    private void Attach(Node3D node, ActorAnimator? animator)
    {
        _turn = new Node3D { Scale = Vector3.One * Body.Scale };
        _turn.AddChild(node);
        AddChild(_turn);
        ShadowView.MarkBody(node);
        // Its emitters' particles show and fade with it (Level.Show).
        _model = new Level(node, null) { Animator = animator };
        _meshes = null;
        if (animator is not null)
            animator.Driven = true;
    }

    /// <summary>
    /// A body's motion while its scene builds off the main thread: the core's, played alone, then through the scene's animator,
    /// which poses the scene as it plays the same motion.
    /// </summary>
    private sealed class PendingBody(ActorRecord actor, ActorMotion? motion) : IActorMotion
    {
        private volatile bool _done;
        private bool _abandoned;

        public ActorRecord Actor { get; } = actor;

        public IReadOnlyList<float>? StepsIn(int request) => motion?.StepsIn(request);

        /// <summary>Whether it has a motion of its own, which it is the body's.</summary>
        public bool Plays => motion is not null;

        /// <summary>What the builder made, or null if it couldn't; read once <see cref="Done"/>.</summary>
        public (Node3D Node, ActorAnimator? Animator)? Built { get; set; }

        public bool Done => _done;

        /// <summary>Whether its view drew what was built, on the main thread.</summary>
        public bool Taken { get; set; }

        /// <summary>The builder is done, with what it made: freed at once if the view has gone.</summary>
        public void Finish((Node3D Node, ActorAnimator? Animator)? built)
        {
            lock (this)
            {
                Built = built;
                _done = true;
                if (_abandoned)
                    built?.Node.Free();
            }
        }

        /// <summary>Its view has gone: what's built is freed now, or by the builder once it's done.</summary>
        public void Abandon()
        {
            lock (this)
            {
                _abandoned = true;
                if (_done && !Taken)
                    Built?.Node.Free();
            }
        }

        /// <summary>Its scene's animator, once it's drawn.</summary>
        public ActorAnimator? Animator { get; set; }

        public int StateLength => motion!.StateLength;

        public int Frame => motion!.Frame;

        public int State => motion!.State;

        public bool Entered => motion!.Entered;

        public float Tick(int request) => Animator?.Tick(request) ?? motion!.Tick(request);
    }

    /// <summary>The actor's scene, or null for a body whose entity has no actor.</summary>
    protected Node3D? Model => _model?.Node;

    /// <summary>Where its feet were as the last tick was drawn, or null before the first.</summary>
    private System.Numerics.Vector3? _last;

    /// <summary>
    /// Moves the node to where the body is, and turns the model to its heading. Call after each tick. Under the original's
    /// movement the core moves a body once a 30 fps frame, as <c>ProcessPlayers</c> does, so it's drawn at the mean of its last
    /// two ticks' places, as the player is (<see cref="Player.Sync"/>); a jump of more than a unit, as a body put at its goal, is
    /// drawn at once. Modern movement moves it every tick, and it's drawn where it is.
    /// </summary>
    public virtual void Sync()
    {
        Place(Body.Sphere.Position - new System.Numerics.Vector3(0, Body.Sphere.Radius, 0), Body.Heading, Body.Movement);
        _follower?.Follow();
        Express(Shows, BlinkSeed, Age++);
    }

    /// <summary>What's on its face, over its animation, or null for nothing.</summary>
    protected virtual FaceMix? Shows => null;

    /// <summary>What sets its blinking apart from everyone else's (<see cref="Blinking"/>): where it was first.</summary>
    protected virtual uint BlinkSeed => _blinkSeed ??= Blinking.SeedOf(BitConverter.SingleToInt32Bits(Body.Sphere.Position.X), BitConverter.SingleToInt32Bits(Body.Sphere.Position.Z));

    private uint? _blinkSeed;

    /// <summary>The tick it blinks by: how many it has been drawn for.</summary>
    protected virtual int Age { get; set; }

    /// <summary>Has its face show something over its animation, and blink (<see cref="ActorAnimator.Express"/>). Call after each tick, and after it's posed.</summary>
    protected void Express(FaceMix? shows, uint seed, int tick) => _model?.Animator?.Express(shows, seed, tick);

    /// <summary>
    /// Moves the node to feet at <paramref name="feet"/>, smoothed as <see cref="Sync"/> says for <paramref name="movement"/>, and turns
    /// the model to <paramref name="heading"/>.
    /// </summary>
    protected void Place(System.Numerics.Vector3 feet, System.Numerics.Vector2 heading, MovementMode movement)
    {
        var drawn = movement == MovementMode.Modern || _last is not { } last || System.Numerics.Vector3.DistanceSquared(last, feet) > 1
            ? feet
            : (last + feet) / 2;
        _last = feet;
        Position = drawn.ToGodot();
        if (_turn is not null)
            _turn.Scale = Vector3.One * Body.Scale;
        if (Body.HeadScale != _headSize && _model?.Animator is { } animator)
        {
            _head ??= HeadRig.For(_plugins!, _actor!);
            animator.SizeHead(_head, _headSize = Body.HeadScale);
        }
        if (_turn is not null)
            _turn.Rotation = new Vector3(0, Mathf.Atan2(heading.X, heading.Y), 0);
    }

    /// <summary>
    /// Poses the actor the core owns at a battle's recorded <paramref name="state"/> and <paramref name="clock"/>, first starting the
    /// emitters the recording says it started for <paramref name="starts"/>' requests (Start Early).
    /// </summary>
    /// <param name="blend">Ticks to blend from the pose it has, for a recording that jumps (<see cref="ActorAnimator.BlendFrom"/>); 0 for none.</param>
    protected void Follow(int state, int clock, IEnumerable<int> starts, int blend = 0)
    {
        if (_follower is null)
            return;
        foreach (var request in starts)
            _follower.StartEmitters(request);
        if (blend > 0)
            _follower.BlendFrom(blend);
        _follower.Follow(state, clock);
    }

    /// <summary>Has its head and its eyes turned over its animation (<see cref="ActorAnimator.Look"/>), or with null as that has them. Call after each tick.</summary>
    protected void Look(Gaze? to)
    {
        if (to is not null)
            _head ??= HeadRig.For(_plugins!, _actor!);
        _model?.Animator?.Look(_head, to);
    }

    private HeadRig? _head;

    /// <summary>The size its head was last given.</summary>
    private float _headSize = 1;

    /// <summary>
    /// Lights the body by the moon and the point lights that reach its centre this frame (<see cref="WorldLights.ForBody"/>).
    /// <paramref name="tint"/> is its tint's level, which the moon's light is scaled by: 0 but in combat.
    /// </summary>
    /// <param name="at">Where its sphere's centre is drawn; the body's own by default.</param>
    public void Light(WorldLights lights, ChunkStreamer chunks, float tint = 0, System.Numerics.Vector3? at = null)
    {
        if (_model is null)
            return;
        var centre = at ?? Body.Sphere.Position;
        N64Material.SetLights(Meshes, lights.ForBody(centre, chunks.MapAt(centre), tint));
    }

    /// <summary>Whether it was last drawn at all, rather than faded out (<see cref="Fade"/>).</summary>
    public bool Shown => _model is { Alpha: > 0 };

    /// <summary>The meshes of its actor's scene and of what it holds, none for a body without an actor.</summary>
    protected IReadOnlyList<GeometryInstance3D> Meshes =>
        _meshes ??= _model is null ? [] : [.. _model.Meshes, .. _held.Where(h => h is not null).SelectMany(h => h!.Value.Level.Meshes)];

    /// <summary>A model in its right hand, as a script or an errand puts one there: at its scene's locator 0, or where its record says the hand is or it's found (<see cref="SceneHands.For"/>).</summary>
    /// <param name="scale">How many times its own size it is, about where it's held.</param>
    protected HeldModel InHand(RecordId scene, float scale = 1)
    {
        if (!_right.Known)
            _right = (_actor is { } actor ? SceneHands.For(actor, _models!.Glb(actor.Scene)?.Joints, SceneHands.Right) : null, true);
        return new HeldModel(scene, SceneHands.Right, Place: _right.Place, Scale: scale);
    }

    /// <summary>
    /// Puts in its actor's hands what it holds, slot by slot (<c>RenderPlayers</c>, <c>0x80013DCC</c>): each model on its locator's
    /// attachment node, turned by the locator model's rotation and moved and scaled with the transform it's on as the animation
    /// poses it, lit and faded as the body. A locator the actor doesn't have draws nothing, as the original's
    /// <c>Scene.HasLocator</c> skips it. Each held scene has its own copy of its scrolling textures, which <see cref="ScrollHeld"/>
    /// moves on, and its billboards, which <see cref="FaceHeld"/> turns to the camera, as the Troubadour's notes need. A model that hangs
    /// (<see cref="HangingItems"/>, the port's own) goes with the hand and stays upright, facing as the body does. Call after each tick.
    /// </summary>
    protected void Hold(IReadOnlyList<HeldModel?> held)
    {
        Grip(held);
        for (var slot = 0; slot < _held.Length; slot++)
        {
            var want = slot < held.Count ? held[slot] : null;
            if (want is { } own && Body.HeldScale != 1)
                want = own with { Scale = own.Scale * Body.HeldScale };
            if (_held[slot]?.Held != want)
            {
                if (_held[slot] is { } old)
                    old.Level.Node.QueueFree();
                _held[slot] = null;
                _meshes = null;
                if (want is { } h && (h.Place is { } place ? HandNode(place) : Attachment(h.Locator)) is { } parent && _models!.Instantiate(h.Scene) is { } item)
                {
                    N64Material.SetLighting(item, N64Material.Lighting.Body);
                    ShadowView.MarkBody(item);
                    item.Scale *= h.Scale;
                    parent.AddChild(item);
                    var level = new Level(item, _models.Scrolls.Attach(h.Scene, item));
                    level.Show(_model!.Alpha, _model.Layer);
                    _held[slot] = (h, level, Billboards.Facings(item), HangingItems.Hangs(_plugins!, h.Scene) ? new Sway() : null);
                }
            }
            // Only the Troubadour's notes are raised, in the world's Y, after they're placed on their locator.
            if (_held[slot] is ({ Raise: not 0 } raised, var shown, _, _) && shown.Node.IsInsideTree() && shown.Node.GetParent() is Node3D on)
                shown.Node.GlobalPosition = on.GlobalPosition + new Vector3(0, raised.Raise, 0);
            if (_held[slot] is (var size, var hung, _, { } sway) && hung.Node.IsInsideTree() && hung.Node.GetParent() is Node3D hand)
            {
                hung.Node.TopLevel = true;
                var at = hand.GlobalPosition;
                hung.Node.GlobalTransform = new Transform3D(new Basis(HoldsStill ? Quaternion.Identity : sway.Step(at.ToNumerics()).ToGodot()) * _turn!.GlobalBasis * Basis.FromScale(Vector3.One * size.Scale), at);
            }
        }
    }

    private ActorGrips? _grips;
    private bool _isGripped;

    /// <summary>How each hand has been on what it held, now and up to <see cref="GripLayer.Ticks"/> calls ago.</summary>
    private readonly Dictionary<HandFingers, HandPose?[]> _gripped = [];

    /// <summary>
    /// What it had in its right hand so many ticks ago, for a view that may be put at any tick, whose fingers are then as they'd be had it come there (docs/formats/actors.md#grips). With none they go by what it held at each call.
    /// </summary>
    internal Func<int, HBHT.Plugins.RecordId?>? HeldAgo { get; set; }

    /// <summary>Closes the fingers of a model that has them on what it holds, and lets them go.</summary>
    private void Grip(IReadOnlyList<HeldModel?> held)
    {
        if (_model?.Animator is not { } animator)
            return;
        if (!_isGripped)
            (_grips, _isGripped) = (_actor is { } actor ? ActorGrips.For(_plugins!, actor) : null, true);
        if (_grips is not { } grips)
            return;
        var layers = new List<GripLayer>();
        foreach (var hand in grips.Hands)
        {
            if (HeldAgo is { } then)
            {
                GripLayer.Add(layers, hand, ago => then(ago) is { } model && grips.InHand(model) is { } pose && pose.Hand == hand ? pose : null);
                continue;
            }
            var now = held.Select(h => h is { } model ? grips.On(model.Scene, model.Locator, model.Place) : null).FirstOrDefault(p => p?.Hand == hand);
            // What it's first seen with it has had all along.
            if (!_gripped.TryGetValue(hand, out var past))
                Array.Fill(_gripped[hand] = past = new HandPose?[GripLayer.Ticks + 1], now);
            Array.Copy(past, 0, past, 1, GripLayer.Ticks);
            past[0] = now;
            GripLayer.Add(layers, hand, ago => past[ago]);
        }
        animator.Grip(layers);
    }

    /// <summary>
    /// Turns the billboards of what it holds to face <paramref name="eye"/>, as <c>Scene.Draw</c> draws an attachment as it does any scene
    /// (<c>BorgAnimDrawSceneRaw</c>): at the billboard's place, sized by its own scale alone, as <c>RenderPlayers</c> leaves the scene's
    /// scalar at 1 and the body's scale only moves where it's placed. Call after <see cref="Hold"/>.
    /// </summary>
    public void FaceHeld(Vector3 eye)
    {
        foreach (var held in _held)
        {
            if (held is { Facings.Count: > 0 } h && h.Level.Node.IsInsideTree())
                Billboards.Face(h.Facings, eye, sceneScale: Vector3.One * h.Held.Scale);
        }
    }

    /// <summary>One draw of what it holds, which moves its scrolling textures on (<c>Scene.LoadTextureOp</c>), while it's shown.</summary>
    public void ScrollHeld()
    {
        foreach (var held in _held)
        {
            if (held is { } h && h.Level.Node.Visible)
                h.Level.Scrolling?.Draw();
        }
    }

    /// <summary>
    /// The prim colour of what it holds (<c>RenderPlayers</c>' <c>Scene.SetTint</c>, <c>0x80014254</c>): the scenery's tint, in on-screen
    /// values, where the body's own scene is white. The screen's fade, which the original multiplies in too, is the runtime's overlay.
    /// </summary>
    public void TintHeld(Color scenery)
    {
        foreach (var held in _held)
        {
            if (held is { } h)
                N64Material.SetSceneTint(h.Level.Node, scenery);
        }
    }

    /// <summary>
    /// The node what's held at locator <paramref name="locator"/> hangs from: the body's actor's own, not its head's, whose scene hangs
    /// from another locator. A plugin from before importer 51 has only the locator's node, which leaves out the locator model's rotation.
    /// </summary>
    private Node3D? Attachment(int locator)
    {
        return Model is { } model ? Attachment(model, locator) : null;
    }

    /// <summary>The node of a model on its own, in no body, that what's held at a locator hangs from, or at a place in its stead, or null for a model without.</summary>
    public static Node3D? HoldingNode(Node3D model, int locator, HandPlace? place) => place is { } at ? HandNode(model, at) : Attachment(model, locator);

    private static Node3D? Attachment(Node3D model, int locator)
    {
        var nodes = Nodes.FindAll<Node3D>(model);
        return Own(SceneNames.Attachment(locator)) ?? Own(SceneNames.Locator(locator));

        Node3D? Own(string name) => nodes.FirstOrDefault(n => n.Name == name && LocatorsAbove(n, model) <= 1);
    }

    /// <summary>A node for a hand its scene has no locator for, made once and gone with the scene.</summary>
    private Node3D? HandNode(HandPlace place)
    {
        if (_hands.TryGetValue(place, out var made))
            return made;
        return Model is { } model && HandNode(model, place) is { } node ? _hands[place] = node : null;
    }

    private static Node3D? HandNode(Node3D model, HandPlace place)
    {
        if (Nodes.FindAll<Node3D>(model).FirstOrDefault(n => n.Name == SceneNames.Transform(place.Transform) && LocatorsAbove(n, model) == 0) is not { } joint)
            return null;
        var node = new Node3D { Position = place.Position.ToGodot(), Quaternion = place.Rotation.ToGodot(), Scale = place.Scale.ToGodot() };
        joint.AddChild(node);
        return node;
    }

    /// <summary>How many locators <paramref name="node"/> is or is under, up to <paramref name="root"/>: more than one is in a scene hung from another.</summary>
    private static int LocatorsAbove(Node node, Node root)
    {
        var count = 0;
        for (var n = node; n is not null && n != root; n = n.GetParent())
        {
            if (SceneNames.TryLocator(n.Name.ToString(), out _))
                count++;
        }
        return count;
    }

    /// <summary>
    /// Fades the body by its distance from the camera's aim (<c>PlayerShadowAlpha</c>), over trek's distance or
    /// <paramref name="distance"/>, capped at its own alpha, <paramref name="bodyAlpha"/> (<c>+0x70C</c>), and hiding it when
    /// <paramref name="hidden"/>. Returns that alpha, and its distance from the aim.
    /// </summary>
    /// <param name="layer">Where it's drawn as one thing while it's faded (<see cref="N64Material.LayerAt"/>), or 0 to blend each of its surfaces, as the original does.</param>
    protected (byte Alpha, float FromAim) Fade(System.Numerics.Vector3 aim, bool hidden = false, float distance = BodyShadow.TrekDistance, byte bodyAlpha = 0xFF,
        System.Numerics.Vector3? at = null, int layer = 0)
    {
        var fromAim = System.Numerics.Vector3.Distance(aim, at ?? Body.Sphere.Position);
        var alpha = BodyShadow.BodyAlpha(distance, fromAim, bodyAlpha) ?? 0;
        var shown = hidden ? (byte)0 : alpha;
        _model?.Show(shown, layer);
        foreach (var held in _held)
            held?.Level.Show(shown, layer);
        return (alpha, fromAim);
    }

    /// <summary>
    /// Leaves its scene unposed while it isn't drawn, and poses it as it's drawn again (<see cref="ActorAnimator.Unseen"/>): call
    /// after <see cref="Fade"/>, before the frame is drawn.
    /// </summary>
    protected void PoseOnlyWhenSeen(byte alpha)
    {
        if (_model?.Animator is { } animator)
            animator.Unseen = alpha == 0;
    }

    /// <summary>Whether its actor starts its emitters as it enters a state (<see cref="Core.Particles.ActorParticles.Starting"/>).</summary>
    protected void StartsEmitters(bool starting)
    {
        if (_model?.Animator?.Particles is { } particles)
            particles.Starting = starting;
    }

    /// <summary>Places its shadow with the alpha <see cref="BodyShadow.DrawAlpha"/> gave, or hides it for none.</summary>
    protected void PlaceShadow(CollisionWorld world, byte? alpha) => _shadow?.Place(world, Body.Sphere, alpha);

    /// <summary>Places its shadow under a sphere drawn at <paramref name="centre"/>, with the alpha <see cref="BodyShadow.DrawAlpha"/> gave, or hides it.</summary>
    protected void PlaceShadow(CollisionWorld world, System.Numerics.Vector3 centre, byte? alpha) => _shadow?.Place(world, centre, Body.Sphere.Radius, alpha);
}
