using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a composed shot (docs/systems/cinematics.md#composed-shots): its place and cast (<see cref="ShotWorld"/>) in a world of its own, under its own sky, through its camera. Each shot has one, so the next can be ready, hidden,
/// while the last is still on.
/// </summary>
/// <remarks>
/// The sky's colours reach the material as parameters that all of Godot's worlds share, so only one that's shown sets them, and whatever else does so in the game is to rest meanwhile. Of two that are shown, as one dissolves into the
/// other, one has a second set of them (<see cref="IsOther"/>).
/// </remarks>
public partial class ComposedView : SubViewportContainer
{
    private readonly SubViewport _viewport = new() { OwnWorld3D = true, HandleInputLocally = false };
    private readonly Camera3D _camera = new() { Near = ShotPlay.Near, Far = ShotPlay.Far, Fov = ShotPlay.UsualFov };
    private readonly ShotWorld _world;
    private readonly SkyView? _sky;
    private int? _tick;

    /// <param name="world">The shot's place and cast, which may have been made on another thread.</param>
    public ComposedView(PluginSet plugins, ShotWorld world, bool isSmoothed)
    {
        Name = "Composed shot";
        Stretch = true;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        _world = world;
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black };
        if (world.Play.Stage.Zone is { } zone)
        {
            environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Canvas, BackgroundCanvasMaxLayer = SkyBackdropView.Layer };
            _sky = new SkyView(plugins, zone.Sky);
            _viewport.AddChild(_sky);
            _viewport.AddChild(SkyBackdropView.Create(_sky));
        }
        SetLayers();
        // The editor keeps linear light, which needs none of this.
        if (N64Material.OnScreenFramebuffer)
            OnScreenOutput.Apply(environment);
        _viewport.AddChild(new WorldEnvironment { Environment = environment });
        _camera.PhysicsInterpolationMode = isSmoothed ? PhysicsInterpolationModeEnum.On : PhysicsInterpolationModeEnum.Off;
        _viewport.AddChild(_camera);
        _viewport.AddChild(world);
        AddChild(_viewport);
        VisibilityChanged += Rest;
        TreeEntered += Rest;
    }

    public ComposedView() => _world = null!;

    public ShotPlay Play => _world.Play;

    public SubViewport Viewport => _viewport;

    /// <summary>The camera it's seen by.</summary>
    public Camera3D Camera => _camera;

    /// <summary>The shot's place and cast.</summary>
    public ShotWorld World => _world;

    /// <summary>Whom what's flat in it is turned to in place of its own camera, as when it's looked on from outside; null for its own.</summary>
    public Camera3D? Onlooker { get; set; }

    /// <summary>
    /// Goes on with the shot as its record is now, from the next tick that's shown, where its place, hour, weather and what it supposes are as they were: only those of the cast who are otherwise are made again
    /// (<see cref="ShotWorld.Set"/>). The one it has already does nothing.
    /// </summary>
    public void Set(PluginSet plugins, ShotRecord shot)
    {
        if (Play.IsOf(plugins, shot))
            return;
        _world.Set(plugins, shot);
        // Whoever was drawn on the last tick may be elsewhere on this.
        _tick = null;
    }

    /// <summary>Turns what's flat to whoever looks now.</summary>
    public void Face() => _world.Face((Onlooker ?? _camera).GetGlobalTransformInterpolated().Origin);

    /// <summary>Whether another is seen with it, which has the sky's usual colours, so that its own are the others (docs/systems/cinematics.md#two-skies-at-once).</summary>
    public bool IsOther
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            SetLayers();
            PushSky();
        }
    }

    // A scene by itself sees no sky, but as the other its light is still to be told from that of the one it's seen with.
    private void SetLayers()
    {
        _sky?.IsOther = IsOther;
        _camera.CullMask = _camera.CullMask & ~(StageScreen.SkyLayer | StageScreen.OtherSkyLayer) | (IsOther ? StageScreen.OtherSkyLayer : _sky is null ? 0 : StageScreen.SkyLayer);
    }

    private void PushSky()
    {
        if (_sky is null)
            N64Material.SetNoSky(IsOther);
        else
            _sky.Push();
    }

    /// <summary>What isn't seen sets no sky for what is, and does nothing.</summary>
    private void Rest()
    {
        var isSeen = IsVisibleInTree();
        ProcessMode = isSeen ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        if (!isSeen)
            return;
        N64Material.SetSkyLayers(StageScreen.SkyLayer);
        N64Material.SetOtherSkyLayers(StageScreen.OtherSkyLayer);
        PushSky();
    }

    /// <summary>Draws it once though it's hidden, so that what drawing it first costs, its textures and materials reaching the renderer, is spent before its cut.</summary>
    public void DrawAhead()
    {
        Pose(1);
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    /// <summary>Has it drawn as it's shown, from its cut on.</summary>
    public void Begin()
    {
        _tick = null;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible;
        Visible = true;
    }

    /// <summary>Shows a tick of the shot, any after any other.</summary>
    /// <param name="through">What it's seen through in place of the shot's camera, as while that's being set, or null for that.</param>
    public void Pose(int tick, ShotView? through = null)
    {
        var jumps = _tick != tick - 1 || Play.CutsAt(tick);
        _tick = tick;
        var view = _world.Show(tick, jumps, through);
        var (eye, way) = (view.Eye.ToGodot(), (view.Aim - view.Eye).ToGodot().Normalized());
        // Looking straight up or down, north is up.
        var basis = Basis.LookingAt(way, Mathf.Abs(way.Y) > 0.9999f ? Vector3.Forward : Vector3.Up);
        _camera.Transform = new Transform3D(basis * new Basis(Vector3.Back, -Mathf.DegToRad(view.Roll)), eye);
        _camera.Fov = Math.Clamp(view.Fov, 1, 179);
        if (jumps)
            _camera.ResetPhysicsInterpolation();
        if (Onlooker is null)
            _world.Face(eye);
    }

    public override void _Process(double delta)
    {
        Face();
        // Whatever else lights bodies by a sky does so each frame.
        if (_sky is null)
            PushSky();
    }
}
