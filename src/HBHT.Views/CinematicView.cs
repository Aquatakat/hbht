using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a cinematic's baked shot: its scene in a world of its own, posed by its animation at the shot's time and seen through
/// the scene's own camera with the shot's planes, lit by the scene's own lights as its animation turns them. Its
/// billboards face the camera, and its scrolling textures move a step each picture, as each draw of a scene moves them.
/// </summary>
public partial class CinematicView : SubViewportContainer
{
    private readonly SubViewport _viewport = new() { OwnWorld3D = true, HandleInputLocally = false };
    private readonly Models _models;
    private DrivenNodes? _driven;
    private Node3D? _scene;
    private Camera3D? _camera;
    private ScrollingScene? _scrolling;
    private MirroredMeshes? _mirroring;
    private SkinnedMeshes? _skinned;
    private List<Node3D> _facings = [];
    private AnimationPlayer? _player;
    private string? _animation;
    private OwnLights? _lights;

    public CinematicView(Models models)
    {
        _models = models;
        Name = "Cinematic";
        Stretch = true;
        MouseFilter = MouseFilterEnum.Ignore;
        var environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black };
        // The editor keeps linear light, which needs none of this.
        if (N64Material.OnScreenFramebuffer)
            OnScreenOutput.Apply(environment);
        _viewport.AddChild(new WorldEnvironment { Environment = environment });
        AddChild(_viewport);
    }

    /// <summary>Whether Godot smooths the camera between ticks, where it's drawn more often than they come.</summary>
    public bool IsSmoothed { get; init; } = true;

    /// <summary>The 3D view, whose antialiasing and resolution the game sets as its own.</summary>
    public SubViewport Viewport => _viewport;

    /// <summary>Shows a shot's scene from its first tick.</summary>
    public void Show(CinematicShot shot)
    {
        Clear();
        if (shot is not { Scene: { } its, Animation: { } animation } || _models.Instantiate(its) is not { } scene)
            return;
        _scene = scene;
        // Godot's physics interpolation would blend each node's translation and rotation apart between ticks, which takes a
        // node turning fast about a pivot away from its origin off the pivot on the frames drawn between them: the cube on
        // Ardra's sceptre in the ending's fourth shot turns 100° a tick and circled the sceptre's tip at 120 fps. So the scene
        // stands on its ticks' poses, as the original's frames do, and only its camera is smoothed.
        scene.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _viewport.AddChild(scene);
        _lights = new OwnLights(scene, _models.Glb(its)!.Extras);
        _scrolling = _models.Scrolls.Attach(its, scene);
        _mirroring = MirroredMeshes.For(scene, _models.Glb(its)!.Extras);
        _skinned = SkinnedMeshes.For(scene, _models.Glb(its)!.Extras);
        _driven = _models.Glb(its)!.Driven;
        _facings = Billboards.Facings(scene);
        _camera = Nodes.FindAll<Camera3D>(scene).FirstOrDefault();
        if (_camera is not null)
        {
            (_camera.Near, _camera.Far) = (shot.Near, shot.Far);
            _camera.PhysicsInterpolationMode = IsSmoothed ? PhysicsInterpolationModeEnum.On : PhysicsInterpolationModeEnum.Off;
            _camera.MakeCurrent();
        }
        _player = Nodes.FindAll<AnimationPlayer>(scene).FirstOrDefault();
        _animation = SceneNames.Animation(animation);
        if (_player is not null && _player.HasAnimation(_animation))
        {
            // Posed here by the shot's time, not Godot's clock.
            _player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
            _player.Play(_animation);
        }
        else
        {
            _player = null;
        }
        Pose(1);
    }

    /// <summary>
    /// Poses the scene at a time of its animation, from 1: the clip is baked from time 1, a sample a tick (see
    /// docs/formats/animation.md), so time <paramref name="time"/> is <c>(time − 1) / 60</c> seconds in. A picture
    /// is drawn at each time, so its scrolling textures have been drawn as many times, and any time can come after any other.
    /// </summary>
    public void Pose(int time)
    {
        if (_scene is null)
            return;
        if (_player is not null)
        {
            _player.Seek((time - 1) / 60.0, update: true);
            TransformTracks.Apply(_player, _driven!);
        }
        _mirroring?.Update();
        _skinned?.Update();
        _scrolling?.DrawTo(time);
        if (_camera is not null)
        {
            Billboards.Face(_facings, _camera.GlobalPosition);
        }
        _lights?.Apply();
    }

    public void Clear()
    {
        _scene?.QueueFree();
        _scene = null;
        _camera = null;
        _scrolling = null;
        _mirroring = null;
        _skinned = null;
        _facings = [];
        _player = null;
        _lights = null;
    }
}
