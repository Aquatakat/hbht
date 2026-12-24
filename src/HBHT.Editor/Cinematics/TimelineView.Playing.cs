using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// The picture at the playhead, and playing it (docs/systems/editor.md#a-cinematics-timeline).
public sealed partial class TimelineView
{
    private CinematicScreen? _screen;
    private Models? _models;
    // The shot that the picture has, by what it's drawn from.
    private (RecordId Scene, RecordId Animation, float Near, float Far)? _posed;
    private readonly HashSet<RecordId> _warm = [];
    private RecordId? _warming;
    private int _warmings;
    private bool _isPlaying;
    private double _ticks;

    /// <summary>Whether it's being played.</summary>
    public bool IsPlaying => _isPlaying;

    /// <summary>Whether the shot at the playhead is still being read.</summary>
    public bool IsWorking => _screen is not null && _waitsFor is not null;

    private RecordId? _waitsFor;

    private void MakeScreen(EditorState state)
    {
        if (_screen is not null && _models == state.Models)
            return;
        _screen?.QueueFree();
        _models = state.Models;
        _warm.Clear();
        (_posed, _waitsFor) = (null, null);
        _warmings++;
        _warming = null;
        // Any tick may come after any other, so the camera isn't smoothed from one to the next.
        _screen = new CinematicScreen(state.Plugins, state.Models, isSmoothed: false);
        _screen.Viewport.Msaa3D = Viewport.Msaa.Msaa4X;
        _screen.Screen.IsEven = true;
        _screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _stage.AddChild(_screen);
        _stage.MoveChild(_screen, 1);
    }

    /// <summary>Shows what the game would on the playhead's tick.</summary>
    private void ShowTick() => ShowTick(_canvas.Lanes.Timeline);

    private void ShowTick(CinematicTimeline? timeline)
    {
        if (_screen is null || timeline?.At(_tick) is not { } now)
            return;
        var shot = timeline.ShotAt(_tick);
        _clock.Text = shot < 0 ? "" : $"{CinematicTimeline.Clock(_tick)} of {CinematicTimeline.Clock(timeline.Length)}   Shot {shot + 1}, tick {timeline.TimeAt(shot, _tick)}";
        _canvas.Playhead = _tick;
        // With no scene there's no camera, and so nothing that clears the picture.
        _screen.Visible = now.Shot >= 0;
        if (now.Shot < 0)
        {
            (_posed, _waitsFor) = (null, null);
            _screen.Show(null);
            _waits.Text = timeline.Cinematic.Shots.Count == 0 ? "No shots yet" : "";
            return;
        }
        var its = timeline.Cinematic.Shots[now.Shot];
        if (!_warm.Contains(its.Scene))
        {
            // Till it's there the picture before it stays, and it's said that it's coming.
            _waitsFor = its.Scene;
            _waits.Text = "Reading the shot…";
            WarmAll();
            return;
        }
        (_waitsFor, _waits.Text) = (null, "");
        var drawn = (its.Scene, its.Animation, its.Near, its.Far);
        if (_posed != drawn)
        {
            _screen.Show(its);
            _posed = drawn;
        }
        _screen.Pose(now.Time, now.Caption, now.Fade);
    }

    /// <summary>
    /// Reads the shots' scenes on another thread, one after another, the one at the playhead first and then those after it, so that going from one to the next is quick. It stops as the page goes
    /// out of sight.
    /// </summary>
    private void WarmAll()
    {
        if (_warming is null && _models is { } models)
            _ = BackgroundTask.Report(WarmAsync(models, _warmings));
    }

    private async Task WarmAsync(Models models, int id)
    {
        while (IsInstanceValid(this) && id == _warmings && IsVisibleInTree() && Next() is { } scene)
        {
            _warming = scene;
            try
            {
                await Task.Run(() => models.Warm(scene));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or ObjectDisposedException)
            {
                // It's shown as nothing, as the game would.
                GD.PushWarning($"{scene} can't be read: {e.Message}");
            }
            if (!IsInstanceValid(this) || id != _warmings)
                return;
            _warming = null;
            _warm.Add(scene);
            if (_waitsFor == scene)
                ShowTick();
        }

        RecordId? Next()
        {
            if (_canvas.Lanes.Timeline is not { } timeline || timeline.Shots.Count == 0)
                return null;
            var from = Math.Max(0, timeline.ShotAt(_tick));
            for (var i = 0; i < timeline.Shots.Count; i++)
            {
                if (timeline.Cinematic.Shots[(from + i) % timeline.Shots.Count].Scene is var scene && !_warm.Contains(scene))
                    return scene;
            }
            return null;
        }
    }

    // ---- The shots' pictures --------------------------------------------------------------------------------------------------------------------

    private Pictures? _pictures;

    /// <summary>Asks for a picture of each shot, as a list of models does.</summary>
    private void WantPictures()
    {
        if (!IsVisibleInTree() || _timeline is not { } timeline)
            return;
        if (_pictures is null && Pictures.For(this) is { } pictures)
        {
            _pictures = pictures;
            pictures.Came += OnPicture;
        }
        var scenes = timeline.Cinematic.Shots.Select(s => s.Scene).Distinct().ToList();
        _pictures?.Want(this, scenes, 0, scenes.Count, PictureSizes.Small);
    }

    private void OnPicture(RecordId id) => _canvas.QueueRedraw();

    private void LeavePictures()
    {
        if (_pictures is null)
            return;
        _pictures.Came -= OnPicture;
        _pictures.Leave(this);
        _pictures = null;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationExitTree || what == NotificationVisibilityChanged && !IsVisibleInTree())
            LeavePictures();
        else if (what == NotificationVisibilityChanged && _timeline is not null)
        {
            WantPictures();
            WarmAll();
        }
    }

    // ---- Playing ---------------------------------------------------------------------------------------------------------------------------------

    private void TurnPlay()
    {
        if (_isPlaying)
            Hold();
        else
            Play();
    }

    /// <summary>Plays from the playhead, or once it's over, from the start.</summary>
    public void Play()
    {
        if (_timeline is not { Shots.Count: > 0 } timeline)
            return;
        Leave();
        if (_tick >= timeline.Shots[^1].End - 1)
            GoToTick(0);
        (_isPlaying, _ticks, _play.Icon) = (true, 0, Icons.Pause);
        SetProcess(true);
    }

    /// <summary>Holds it where it is.</summary>
    public void Hold()
    {
        if (!_isPlaying)
            return;
        (_isPlaying, _play.Icon) = (false, Icons.Play);
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        // It waits for a shot that isn't there yet.
        if (!_isPlaying || _waitsFor is not null || _timeline is not { } timeline)
            return;
        // A shot that took a while to come isn't made up for, as the game's isn't.
        _ticks = Math.Min(_ticks + delta * 60, 6);
        var by = (int)_ticks;
        if (by == 0)
            return;
        _ticks -= by;
        _tick = Math.Min(_tick + by, timeline.Length - 1);
        _canvas.Playhead = _tick;
        _canvas.Bring(_tick, isPlayed: true);
        ShowTick();
        if (_tick == timeline.Length - 1)
            Hold();
    }
}
