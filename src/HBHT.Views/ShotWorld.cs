using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Movement;
using HBHT.Core.Scenes;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A composed shot's place with its cast (docs/systems/cinematics.md#composed-shots), as they are on any tick of it: what the game draws a cut-scene's by (<see cref="ChunkStreamerView"/>, <see cref="BodyView"/>), but that
/// all of it goes by the tick it's shown at, whichever that is, and everything in the place is drawn, near or far, at its nearest detail.
/// </summary>
/// <remarks>It can be made on another thread, before it's in the tree, as making a place's scenery takes longer than a frame.</remarks>
public partial class ShotWorld : Node3D
{
    private readonly ChunkStreamerView? _chunks;
    private readonly PosedScene? _set;
    private readonly OwnLights? _lights;
    private readonly List<(ActorAnimator Animator, ActorTape Tape)> _placed = [];
    private readonly List<ScrollingScene> _scrolling = [];
    private readonly List<Node3D> _facings = [];
    private readonly Models _models = null!;
    private readonly Texture2D? _shadow;
    private readonly PhysicsInterpolationModeEnum _mode;
    private readonly List<CastView> _cast = [];
    private readonly List<(ShotActor Actor, PosedScene Scene)> _things = [];
    private readonly ShotParticlesView _particles = null!;

    /// <param name="shadow">The texture of bodies' shadows.</param>
    /// <param name="isSmoothed">Whether Godot smooths what moves between ticks, as in play.</param>
    public ShotWorld(PluginSet plugins, Models models, ShotPlay play, Texture2D? shadow, bool isSmoothed)
    {
        Name = "Shot";
        Play = play;
        // Nothing's emitters start by its being drawn: the shot has them by the tick (docs/systems/cinematics.md#particles-by-the-tick).
        models = models.With(null);
        (_models, _shadow, _mode) = (models, shadow, isSmoothed ? PhysicsInterpolationModeEnum.On : PhysicsInterpolationModeEnum.Off);
        var stage = play.Stage;
        if (stage.Zone is { } zone)
        {
            _chunks = new ChunkStreamerView(plugins, models, zone.Chunks, null, shadow);
            _chunks.ShowAll();
            AddChild(_chunks);
            _facings.AddRange(_chunks.BillboardFacings);
            foreach (var scenery in _chunks.LoadedScenery)
            {
                _scrolling.AddRange(scenery.Scrolling());
                foreach (var placed in scenery.Objects)
                {
                    if (placed.Levels.FirstOrDefault(l => l is not null)?.Animator is not { } animator)
                        continue;
                    animator.Driven = true;
                    if (ActorTape.For(plugins, animator.Machine.Actor, (uint)(_placed.Count + 1)) is { } tape)
                    {
                        _placed.Add((animator, tape));
                        var o = placed.Object;
                        stage.Burn(animator.Machine.Actor, tape,
                            System.Numerics.Matrix4x4.CreateScale(o.Scale) * System.Numerics.Matrix4x4.CreateFromQuaternion(o.Orientation()) * System.Numerics.Matrix4x4.CreateTranslation(placed.Origin + o.Position));
                    }
                }
            }
        }
        else if (stage.Scene is { } scene && PosedScene.Of(models, scene) is { } set)
        {
            _set = set;
            _lights = new OwnLights(set.Node, models.Glb(scene)!.Extras);
            set.Node.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
            AddChild(set.Node);
            _facings.AddRange(set.Facings);
        }
        foreach (var actor in play.Cast)
            PutIn(plugins, actor);
        _particles = new ShotParticlesView(plugins, models, isSmoothed);
        _particles.Set(play);
        AddChild(_particles);
    }

    private void PutIn(PluginSet plugins, ShotActor actor)
    {
        if (actor.Look is { } look)
        {
            var view = new CastView(actor, look, plugins, _models, actor.Entity is null || Play.Stage.Zone is null ? null : _shadow) { PhysicsInterpolationMode = _mode };
            _cast.Add(view);
            AddChild(view);
        }
        else if (actor.Scene is { } model && PosedScene.Of(_models, model) is { } thing)
        {
            thing.Node.PhysicsInterpolationMode = _mode;
            _things.Add((actor, thing));
            AddChild(thing.Node);
            _facings.AddRange(thing.Facings);
        }
    }

    public ShotWorld() => Play = null!;

    public ShotPlay Play { get; private set; }

    /// <summary>Whether anything in it is flat and turned to whoever looks, as many trees are.</summary>
    public bool HasFlat => _facings.Count > 0 || _particles.Facings.Any();

    /// <summary>
    /// Goes on with the shot as its record is now, its place staying as it is (<see cref="ShotPlay.With"/>). Whoever of the cast is otherwise is only posed by what they do now, and drawn anew only where they look otherwise.
    /// </summary>
    public void Set(PluginSet plugins, ShotRecord shot)
    {
        var was = Play.Cast;
        Play = Play.With(plugins, shot);
        _particles.Set(Play);
        if (Play.Cast == was)
            return;
        var gone = was.Except(Play.Cast).ToList();
        foreach (var actor in Play.Cast.Except(was))
        {
            // Under another name they're the same to look at.
            if (gone.OrderBy(a => a.Key != actor.Key).FirstOrDefault(a => LooksLike(a, actor)) is { } before)
            {
                gone.Remove(before);
                if (_cast.Find(v => v.Actor == before) is { } view)
                    view.Actor = actor;
                else if (_things.FindIndex(t => t.Actor == before) is >= 0 and var at)
                    _things[at] = (actor, _things[at].Scene);
                continue;
            }
            PutIn(plugins, actor);
        }
        foreach (var actor in gone)
        {
            if (_cast.Find(v => v.Actor == actor) is { } view)
            {
                _cast.Remove(view);
                view.QueueFree();
            }
            else if (_things.FindIndex(t => t.Actor == actor) is >= 0 and var at)
            {
                _facings.RemoveAll(_things[at].Scene.Facings.Contains);
                _things[at].Scene.Node.QueueFree();
                _things.RemoveAt(at);
            }
        }
    }

    private static bool LooksLike(ShotActor a, ShotActor b) => (a.Look?.HeadScale, a.Look?.HeldScale) == (b.Look?.HeadScale, b.Look?.HeldScale) && (a.Entity, a.Member.Model, a.Scale, a.Look?.Actor, a.Look?.Radius, a.Look?.Alpha) == (b.Entity, b.Member.Model, b.Scale, b.Look?.Actor, b.Look?.Radius, b.Look?.Alpha);

    /// <summary>Has everything as it is on a tick, and says what the camera sees.</summary>
    /// <param name="through">What it's seen through in place of the shot's camera, or null for that.</param>
    /// <param name="jumps">Whether it isn't gone on to from the tick before, so that nothing is to be smoothed on the way.</param>
    public ShotView Show(int tick, bool jumps, ShotView? through = null)
    {
        var view = Play.Show(tick, through);
        var since = Math.Max(0, tick);
        var draws = since / Cadence.TextureFrameTicks;
        foreach (var scene in _scrolling)
            scene.DrawTo(draws);
        foreach (var (animator, tape) in _placed)
        {
            if (tape.At(since) is { State: >= 0 } at)
                animator.Follow(at.State, at.Clock);
        }
        _set?.Scroll(draws);
        _set?.Pose(null, 0);
        if (IsInsideTree())
            _lights?.Apply();
        var stage = Play.Stage;
        if (stage.Zone is { } zone)
            _chunks!.LightActors(zone.Lights);
        foreach (var body in _cast)
        {
            body.Show(stage, tick, view.Eye);
            if (jumps)
                body.ResetPhysicsInterpolation();
        }
        foreach (var (actor, thing) in _things)
        {
            var pose = actor.At(tick);
            thing.Node.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(pose.Heading.X, pose.Heading.Y)).Scaled(Vector3.One * actor.Scale), pose.Feet.ToGodot());
            thing.Pose(pose.Animation, pose.Clock);
            thing.Scroll(draws);
            if (jumps)
                thing.Node.ResetPhysicsInterpolation();
        }
        _particles.Show(tick, draws, view.Eye.ToGodot());
        return view;
    }

    /// <summary>Turns what faces the camera to it, each time it's drawn.</summary>
    public void Face(Vector3 eye)
    {
        Billboards.Face(_facings, eye);
        Billboards.Face(_particles.Facings, eye);
    }

    /// <summary>One of the cast, drawn as a cut-scene's actor is.</summary>
    private sealed partial class CastView : BodyView
    {
        /// <summary>Whom it's posed as.</summary>
        public ShotActor Actor { get; set; }

        public CastView(ShotActor actor, EntityBody look, PluginSet plugins, Models models, Texture2D? shadow)
            : base($"Cast {actor.Key}", new Body(default, look.Radius, actor.Scale) { HeadScale = look.HeadScale ?? 1, HeldScale = look.HeldScale ?? 1 }, look, plugins, models, shadow, owned: actor.Motion)
        {
            Actor = actor;
            HoldsStill = true;
        }

        public CastView() => Actor = null!;

        private int _tick;

        public void Show(ShotStage stage, int tick, System.Numerics.Vector3 eye)
        {
            var pose = Actor.At(tick);
            Place(pose.Feet, pose.Heading, MovementMode.Modern);
            Body.Sphere.Position = pose.Feet + new System.Numerics.Vector3(0, Body.Sphere.Radius + 0.01f, 0);
            Body.Heading = pose.Heading;
            if (pose.State >= 0)
                Follow(pose.State, pose.Clock, []);
            Look(Actor.GazeAt(tick));
            Express(Actor.ShowsAt(tick), Actor.Seed, tick);
            HeldAgo ??= ago => Actor.At(Math.Max(0, _tick - ago)).Held;
            _tick = tick;
            Hold(pose.Held is { } held ? [InHand(held, pose.HeldScale)] : []);
            // Whole, however far from what the camera looks at.
            Fade(Body.Sphere.Position, bodyAlpha: Actor.Look!.Alpha);
            FaceHeld(eye.ToGodot());
            if (stage.Zone is not { } zone)
                return;
            PlaceShadow(zone.World, stage.HasGroundUnder(pose.Feet) ? BodyShadow.DrawAlpha(BodyShadow.TrekDistance, 0, player: true) : null);
            TintHeld(new Color(zone.Sky.Colors.Tint.X, zone.Sky.Colors.Tint.Y, zone.Sky.Colors.Tint.Z));
            Light(zone.Lights, zone.Chunks);
        }
    }
}
