using HBHT.Core.Scenes;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Core.Sky;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>A cut-scene as the player would see it at a frame of its film: its stage under its sky, through its own camera, as dark as its screen is. The box goes over it.</summary>
public partial class StageScreen : Control
{
    /// <summary>The layer that only this camera sees, by which the material knows whose sky it is (<see cref="N64Material.SkyLayersParameter"/>). Godot's cameras see the first twenty.</summary>
    internal const uint SkyLayer = 1u << 20;

    /// <summary>The layer by which a camera sees the other of two skies at once (<see cref="N64Material.OtherSkyLayersParameter"/>).</summary>
    internal const uint OtherSkyLayer = 1u << 21;

    /// <summary>How much a cut-scene's camera sees from top to bottom, in degrees, whatever shape the screen is.</summary>
    public const float Fov = 45;

    private readonly SubViewportContainer _container = new() { Stretch = true, MouseFilter = MouseFilterEnum.Ignore };
    private readonly SubViewport _viewport = new() { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
    private readonly Camera3D _camera = new() { Fov = Fov, Near = CutScene.Near, Far = CutScene.Far };
    private readonly ColorRect _fade = new() { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private readonly StageWorld _world;
    private readonly SkyView _sky;

    /// <param name="world">The stage as whoever looks through its camera sees it, which may have been made on another thread.</param>
    public StageScreen(PluginSet plugins, StageScene scene, StageWorld world)
    {
        Name = "Stage screen";
        MouseFilter = MouseFilterEnum.Ignore;
        _camera.CullMask |= SkyLayer;
        _container.SetAnchorsPreset(LayoutPreset.FullRect);
        _fade.SetAnchorsPreset(LayoutPreset.FullRect);
        _container.AddChild(_viewport);
        AddChild(_container);
        AddChild(_fade);
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Canvas, BackgroundCanvasMaxLayer = SkyBackdropView.Layer };
        if (N64Material.OnScreenFramebuffer)
            OnScreenOutput.Apply(environment);
        _viewport.AddChild(new WorldEnvironment { Environment = environment });
        // A film's frames are shown as they are, by hand or as they come.
        _viewport.PhysicsInterpolationMode = _camera.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _viewport.AddChild(_camera);
        _viewport.AddChild(_sky = new SkyView(plugins, scene.Zone.Sky));
        _viewport.AddChild(SkyBackdropView.Create(_sky));
        _viewport.AddChild(_world = world);
        Scene = scene;
        N64Material.SetSkyLayers(SkyLayer);
        VisibilityChanged += Rest;
        TreeEntered += Rest;
    }

    public StageScreen() => (_world, _sky, Scene) = (null!, null!, null!);

    public StageScene Scene { get; }

    /// <summary>The camera, as the frame shown has it.</summary>
    public Camera3D Camera => _camera;

    /// <summary>What isn't seen sets no sky for what is, and does nothing.</summary>
    private void Rest() => ProcessMode = IsVisibleInTree() ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;

    /// <param name="seen">The frame as it's to be seen instead, as through another camera, or null for as it was.</param>
    public void Show(StageFilm film, int at, StageFrame? seen = null)
    {
        var frame = seen ?? film.Frames[at];
        _world.Show(film, at, seen);
        var (eye, aim) = (frame.Eye.ToGodot(), frame.Aim.ToGodot());
        if (!eye.IsEqualApprox(aim))
            _camera.LookAtFromPosition(eye, aim, Vector3.Up);
        _fade.Visible = frame.Brightness < 1;
        _fade.Color = new Color(0, 0, 0, 1 - frame.Brightness);
    }

    /// <summary>What was drawn last, without the fade.</summary>
    public Image Picture() => _viewport.GetTexture().GetImage();

    /// <summary>The clouds go on as it's played.</summary>
    public void Step() => Scene.Zone.Sky.Step();

    public override void _Process(double delta) => _world.Draw(_camera, Size.X / Math.Max(1, Size.Y), delta);
}
