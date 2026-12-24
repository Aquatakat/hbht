using HBHT.Core.Cinematics;
using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a composed shot (docs/systems/cinematics.md#composed-shots): its place and cast (<see cref="ShotWorld"/>) in a world of its own, under its own sky, through its camera. Each shot has one, so the next can be ready, hidden,
/// while the last is still on.
/// </summary>
/// <remarks>The sky's colours reach the material as parameters that all of Godot's worlds share, so only one that's shown sets them, and whatever else does so in the game is to rest meanwhile.</remarks>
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
            _camera.CullMask |= StageScreen.SkyLayer;
        }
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

    /// <summary>What isn't seen sets no sky for what is, and does nothing.</summary>
    private void Rest()
    {
        var isSeen = IsVisibleInTree();
        ProcessMode = isSeen ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        if (!isSeen)
            return;
        N64Material.SetSkyLayers(StageScreen.SkyLayer);
        _sky?.Push();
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
    public void Pose(int tick)
    {
        var jumps = _tick != tick - 1 || Play.CutsAt(tick);
        _tick = tick;
        var view = _world.Show(tick, jumps);
        var (eye, way) = (view.Eye.ToGodot(), (view.Aim - view.Eye).ToGodot().Normalized());
        // Looking straight up or down, north is up.
        var basis = Basis.LookingAt(way, Mathf.Abs(way.Y) > 0.9999f ? Vector3.Forward : Vector3.Up);
        _camera.Transform = new Transform3D(basis * new Basis(Vector3.Back, -Mathf.DegToRad(view.Roll)), eye);
        _camera.Fov = Math.Clamp(view.Fov, 1, 179);
        if (jumps)
            _camera.ResetPhysicsInterpolation();
        _world.Face(eye);
    }

    public override void _Process(double delta) => _world.Face(_camera.GetGlobalTransformInterpolated().Origin);
}
