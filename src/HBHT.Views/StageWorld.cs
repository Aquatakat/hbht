using HBHT.Core;
using HBHT.Core.Scenes;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>
/// A cut-scene's stage with its actors, drawn as a frame of its film has them (<see cref="StageFilm"/>), with what the game draws its own by: the chunks (<see cref="ChunkStreamerView"/>), the
/// actors with what they hold and their shadows (<see cref="CutSceneActorView"/>), and their lights. For whoever looks through the scene's camera it fades and hides what the game does, and for one
/// who looks on from outside all of it's there.
/// </summary>
/// <remarks>It can be made on another thread, before it's in the tree, as making a stage's scenery takes longer than a frame.</remarks>
public partial class StageWorld : Node3D
{
    private readonly PluginSet _plugins;
    private readonly Models _models;
    private readonly StageScene _scene;
    private readonly bool _isOutside;
    private readonly ObjectDistance _range;
    private readonly Texture2D? _shadow;
    private readonly ParticlesView? _particles;
    private readonly ChunkStreamerView _chunks;
    private readonly StageCast _cast;
    private readonly List<CutSceneActorView> _actors = [];
    private readonly FrameGate _textures = new(Cadence.TextureFrameTicks);
    private double _ticks;

    /// <param name="particles">What the stage's emitters are drawn by, or null for none.</param>
    public StageWorld(PluginSet plugins, Models models, StageScene scene, Texture2D? shadow, bool isOutside, ObjectDistance range, ParticlesView? particles = null)
    {
        (_plugins, _models, _scene, _shadow, _isOutside, _range, _particles) = (plugins, models.With(particles), scene, shadow, isOutside, range, particles);
        _cast = new StageCast(plugins);
        Name = "Stage";
        if (particles is not null)
            AddChild(particles);
        _chunks = new ChunkStreamerView(plugins, _models, scene.Zone.Chunks, null, shadow);
        AddChild(_chunks);
        if (isOutside)
            _chunks.ShowAll();
    }

    public StageWorld() : this(null!, null!, null!, null, false, ObjectDistance.Original)
    {
    }

    /// <summary>The actors, in the film's order.</summary>
    public IReadOnlyList<CutSceneActorView> Actors => _actors;

    /// <summary>Has some of the actors so far from where the film has them, from the next frame that's shown.</summary>
    public void Shift(IReadOnlyDictionary<int, System.Numerics.Vector3>? by) => _cast.Shifted = by;

    public System.Numerics.Vector3 ShiftOf(int actor) => _cast.Shifted?.GetValueOrDefault(actor) ?? default;

    /// <summary>The stage without its actors.</summary>
    public ChunkStreamerView Scenery => _chunks;

    /// <summary>Has everyone where a frame has them.</summary>
    /// <param name="seen">The frame as it's to be seen instead, as through another camera, whom nobody's hidden from. Null for as it was.</param>
    public void Show(StageFilm film, int at, StageFrame? seen = null)
    {
        // The original draws a body halfway between two ticks, so the one before counts.
        if (at > 0)
            Place(film, at - 1, seen is not null);
        Place(film, at, seen is not null);
        var frame = seen ?? film.Frames[at];
        var (aim, eye) = (frame.Aim, frame.Eye);
        for (var i = 0; i < _actors.Count; i++)
        {
            var view = _actors[i];
            view.Pose(frame.Bodies[i].State, frame.Bodies[i].Clock);
            view.Draw(_scene.Zone.World, _isOutside ? view.Body.Sphere.Position : aim, _range.Actors, film.Actors[i].IsLeader, eye, _isOutside ? System.Numerics.Vector3.One : _scene.Zone.Sky.Colors.Tint);
        }
        _scene.Show(frame);
        _scene.Zone.BeginLightFrame(frame.Brightness);
        _chunks.LightActors(_scene.Zone.Lights);
        foreach (var view in _actors)
            view.Light(_scene.Zone.Lights, _scene.Zone.Chunks);
        _particles?.Head.Brightness = frame.Brightness;
    }

    private void Place(StageFilm film, int at, bool hasAll)
    {
        _cast.Show(film, at);
        for (var i = 0; i < Math.Max(_cast.All.Count, _actors.Count); i++)
        {
            if (i < _actors.Count && (i >= _cast.All.Count || _cast.All[i].Actor != _actors[i].Actor))
            {
                foreach (var gone in _actors.Skip(i))
                    gone.QueueFree();
                _actors.RemoveRange(i, _actors.Count - i);
            }
            if (i == _cast.All.Count)
                break;
            if (i == _actors.Count)
            {
                var (actor, motion) = _cast.All[i];
                var view = new CutSceneActorView(actor, _plugins, _models, _shadow, motion);
                view.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
                _actors.Add(view);
                AddChild(view);
            }
            if (_isOutside || hasAll)
                _cast.Unhide(i);
            var who = i;
            _actors[i].HeldAgo = ago => film.Frames[Math.Max(0, at - ago)].Bodies is var then && who < then.Length ? then[who].Held : null;
            _actors[i].Sync();
        }
    }

    /// <summary>What goes by the camera, each time it's drawn: what's faded and which way flat things face. What moves by itself goes on, as water and flames.</summary>
    public void Draw(Camera3D camera, float aspect, double delta)
    {
        var eye = camera.GlobalPosition;
        var look = -camera.GlobalBasis.Z;
        // From outside the whole stage is to be seen, at its nearest detail, so the view stands on what it shows.
        if (!_isOutside)
            _chunks.Fade(SceneView.Aimed(_scene.Camera.Aim, _scene.Camera.Position, _scene.Camera.Aim, ViewCone.For(aspect)), _range);
        Billboards.Face(_chunks.BillboardFacings, eye);
        for (_ticks = Math.Min(_ticks + delta * 60, 6); _ticks >= 1; _ticks--)
        {
            _particles?.Step();
            if (!_textures.Tick())
                continue;
            foreach (var scene in _chunks.DrawnScenes(eye, look))
                scene.Draw();
            foreach (var view in _actors)
                view.ScrollHeld();
        }
    }
}
