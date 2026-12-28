using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// The picture at the playhead, and playing it (docs/systems/editor.md#a-cinematics-timeline).
public sealed partial class TimelineView
{
    private CinematicScreen? _screen;
    private Models? _models;
    // The shot that the picture has, by what it's drawn from.
    private (Drawn Shot, Drawn? Leaving)? _posed;

    private readonly record struct Drawn(RecordId? Scene, RecordId? Animation, float Near, float Far, string? Shot);
    // What the composed shots that are made were made from, as text: once it's otherwise they're made again.
    private readonly Dictionary<RecordId, string> _made = [];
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
        (_models, _assets, _ground, _times) = (state.Models, state.Plugins, null, null);
        _warm.Clear();
        _made.Clear();
        (_posed, _waitsFor) = (null, null);
        _warmings++;
        _warming = null;
        // Any tick may come after any other, so the camera isn't smoothed from one to the next.
        _screen = new CinematicScreen(() => _tab.State.Plugins, state.Models, () => (_tab.State.Game?.Game ?? GameState.NewGame(_tab.State.Plugins)).Save(), isSmoothed: false);
        _screen.Viewport.Msaa3D = Viewport.Msaa.Msaa4X;
        _screen.Screen.IsEven = true;
        _pane.Use(_screen);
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
            ShowCamera(null, 0);
            _waits.Text = timeline.Cinematic.Shots.Count == 0 ? "No shots yet" : "";
            return;
        }
        var its = timeline.Cinematic.Shots[now.Shot];
        var from = now.Leaving is { } leaving ? timeline.Cinematic.Shots[leaving.Shot] : null;
        (Drawn Shot, Drawn? Leaving) drawn = (DrawnOf(its), from is null ? null : DrawnOf(from));
        if ((_posed == drawn ? null : new[] { its, from }.FirstOrDefault(IsToCome) ?? (_screen.AreReady(its, from) ? null : its)) is { } wants)
        {
            // Till it's there the picture before it stays, and it's said that it's coming.
            _waitsFor = wants.Shot ?? wants.Scene;
            _waits.Text = "Reading the shot…";
            if (wants.Shot is { } wanted)
                _ = BackgroundTask.Report(MakeAsync(wanted, _warmings));
            else
                WarmAll();
            ShowPlan();
            return;
        }
        (_waitsFor, _waits.Text) = (null, "");
        if (_posed != drawn)
        {
            _screen.Show(its, from);
            _posed = drawn;
        }
        BeforePose(timeline, now, WorkedOn(timeline, now));
        _screen.Pose(now.Time, now.Caption, now.Fade, now.Leaving, now.GameSeen);
        _screen.MakeReady(timeline.Cinematic, now.Shot);
        ShowCamera(timeline, WorkedOn(timeline, now));
    }

    private Drawn DrawnOf(CinematicShot shot) => new(shot.Scene, shot.Animation, shot.Near, shot.Far, shot.Shot is { } composed ? MadeFrom(composed) : null);

    /// <summary>Whether a shot that isn't in the picture yet is still to be read.</summary>
    private bool IsToCome(CinematicShot? shot) =>
        shot is not null && (shot.Shot is { } ? !_screen!.AreReady(shot) : shot.Scene is { } scene && !_warm.Contains(scene));

    /// <summary>Which of the shots in the picture is worked on: of two that dissolve, the one that the lanes are of, if it's either, or else the one that's more to be seen.</summary>
    private int WorkedOn(CinematicTimeline timeline, CinematicMoment now) =>
        now.Leaving is not { } leaving ? now.Shot : ShotOfLanes(timeline, Here) is var of && (of == now.Shot || of == leaving.Shot) ? of : timeline.ShotAt(_tick);

    /// <summary>
    /// What a composed shot is made from, as text: its record, and the chunk it's in. Not its camera, its cast, its effects, how its weather goes or what of it is silent, of which only what's otherwise is made again, nor its label. It's asked for at every tick, so it's kept
    /// while the records are the same.
    /// </summary>
    private string MadeFrom(RecordId shot)
    {
        var plugins = _tab.State.Plugins;
        var json = plugins.GetJson(shot);
        var chunk = (string?)json?["place"]?["chunk"] is { } text && RecordId.TryParse(text, out var id) ? plugins.GetJson(id) : null;
        if (_madeOf.TryGetValue(shot, out var was) && was.Shot == json && was.Chunk == chunk)
            return was.Text;
        var parts = json?.Where(f => f.Key is not ("camera" or "cast" or "label" or "effects" or "weather" or "silent")).Select(f => $"{f.Key} {f.Value?.ToJsonString()}") ?? [];
        var made = $"{shot} {string.Join(" ", parts)} {chunk?.ToJsonString()}";
        _madeOf[shot] = (json, chunk, made);
        return made;
    }

    private readonly Dictionary<RecordId, (System.Text.Json.Nodes.JsonObject? Shot, System.Text.Json.Nodes.JsonObject? Chunk, string Text)> _madeOf = [];

    /// <summary>Lets go of the composed shots that are made if any of them would be made otherwise now, by an edit to it or by another game.</summary>
    private void ForgetChanged(CinematicTimeline? timeline)
    {
        var now = (timeline?.Cinematic.Shots ?? []).Select(s => s.Shot).OfType<RecordId>().Distinct().ToDictionary(s => s, MadeFrom);
        if (_madeIn == _tab.State.Game && _made.All(m => !now.TryGetValue(m.Key, out var from) || from == m.Value))
        {
            foreach (var (shot, from) in now)
                _made[shot] = from;
            return;
        }
        _screen?.Forget();
        _made.Clear();
        foreach (var (shot, from) in now)
            _made[shot] = from;
        if (_madeIn != _tab.State.Game && _posed?.Shot is not null)
            _posed = null;
        _madeIn = _tab.State.Game;
    }

    private object? _madeIn;

    private async Task MakeAsync(RecordId shot, int id)
    {
        await _screen!.Shots.Making(shot);
        if (IsInstanceValid(this) && id == _warmings && _waitsFor == shot)
            ShowTick();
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
                if (timeline.Cinematic.Shots[(from + i) % timeline.Shots.Count].Scene is { } scene && !_warm.Contains(scene))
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
        var scenes = timeline.Cinematic.Shots.Select(PlaceOf).OfType<RecordId>().Distinct().ToList();
        _pictures?.Want(this, scenes, 0, scenes.Count, PictureSizes.Small);
    }

    /// <summary>The scene that stands for a shot in a small picture: a baked one's, or a composed one's place.</summary>
    private RecordId? PlaceOf(CinematicShot shot)
    {
        if (shot.Shot is not { } its)
            return shot.Scene;
        var place = _tab.State.Plugins.TryGet<ShotRecord>(its)?.Place;
        return place?.Chunk is { } chunk ? _tab.State.Plugins.TryGet<ChunkRecord>(chunk)?.Scene : place?.Scene;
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
        _pane.Return();
        if (_tick >= timeline.Shots[^1].End - 1)
            GoToTick(0);
        (_isPlaying, _ticks, _play.Icon) = (true, 0, Icons.Pause);
        Hear();
        SetProcess(true);
    }

    /// <summary>Holds it where it is.</summary>
    public void Hold()
    {
        if (!_isPlaying)
            return;
        (_isPlaying, _play.Icon) = (false, Icons.Play);
        Silence();
        SetProcess(false);
    }

    public override void _Process(double delta)
    {
        if (!_isPlaying)
            StepShown(delta);
        // It waits for a shot that isn't there yet.
        if (!_isPlaying || _timeline is not { } timeline)
            return;
        if (_waitsFor is not null)
        {
            Hush();
            return;
        }
        // A shot that took a while to come isn't made up for, as the game's isn't. Its music isn't left ahead of it, though.
        _ticks += delta * 60;
        if (_ticks > Most)
        {
            _ahead += _ticks - Most;
            _ticks = Most;
        }
        var by = (int)_ticks;
        if (by == 0)
            return;
        _ticks -= by;
        _tick = Math.Min(_tick + by, timeline.Length - 1);
        _canvas.Playhead = _tick;
        _canvas.Bring(_tick, isPlayed: true);
        FollowLane();
        ShowTick();
        Hear();
        if (_tick == timeline.Length - 1)
            Hold();
    }

    // The most ticks that one frame shows, and how many the music may be ahead of the picture by before it's put right.
    private const double Most = 6, Loose = 6;

    // ---- Its music -------------------------------------------------------------------------------------------------------------------------------

    private GameAudio? _audio;
    private PluginSet? _audioOf;
    private AudioOutput? _output;
    private SoundHandle _music;
    // What's sounding, by the tick it began on, or null for nothing.
    private (RecordId Sequence, int Began)? _sounds;
    private bool _isHeard = true;
    private double _ahead;

    /// <summary>What's sounding, for a script to tell.</summary>
    internal RecordId? Sounds => _sounds?.Sequence;

    private CinematicSoundMixer? _mixer;
    private (CinematicTimeline Of, PluginSet Plugins, CinematicSounds Sounds)? _heard;

    /// <summary>Has what sounds be what the game would play on the playhead's tick, starting it as far in as it would be. What's sounding already goes on.</summary>
    private void Hear()
    {
        if (!_isPlaying || !_isHeard || _timeline is not { } timeline)
        {
            Hush();
            return;
        }
        // What has gone on while the picture waited is begun again from where that is.
        if (_ahead > Loose)
            Hush();
        HearSounds(timeline);
        if (timeline.MusicAt(_tick) is not { Sequence: { } sequence, Ticks: var ticks })
        {
            HushMusic();
            return;
        }
        var now = (sequence, _tick - ticks);
        if (_sounds == now)
            return;
        HushMusic();
        MakeAudio();
        // As loud as the game has it (CinematicLayer).
        _music = _audio!.StartMidway(sequence, Math.Max(GameAudio.Volume(_audio.SoundVolume), GameAudio.Volume(_audio.MusicVolume)), 0x80, ticks);
        _sounds = now;
    }

    /// <summary>What's heard beside the music.</summary>
    private void HearSounds(CinematicTimeline timeline)
    {
        if (!CinematicSounds.HasAny(timeline.Cinematic))
        {
            _mixer?.Stop();
            return;
        }
        MakeAudio();
        var plugins = _tab.State.Plugins;
        if (_heard is not { } heard || heard.Of != timeline || heard.Plugins != plugins)
            _heard = heard = (timeline, plugins, new CinematicSounds(plugins, timeline, LengthOf));
        _mixer!.Hear(_tick, heard.Sounds.At(_tick, shot => timeline.Cinematic.Shots[shot].Shot is { } its ? _screen!.PlayOf(its) : null));
    }

    private void MakeAudio()
    {
        if (_audio is null || _audioOf != _tab.State.Plugins)
        {
            Silence();
            _audioOf = _tab.State.Plugins;
            _audio = new GameAudio(new SoundBank(_audioOf), AudioOutput.MixRate);
            _mixer = new CinematicSoundMixer(_audio);
        }
        if (_output is null)
            AddChild(_output = new AudioOutput(_audio));
    }

    // How long the plugins' sounds are, by the plugins as they were when that was asked first: an edit of the timeline's changes no sound.
    private (ModSession Of, Func<RecordId, int?> Lengths)? _lengths;

    private int? LengthOf(RecordId sound)
    {
        if (_lengths is not { } known || known.Of != _of!.Session)
            _lengths = known = (_of!.Session, CinematicSounds.LengthsOf(new SoundBank(_tab.State.Plugins)));
        return known.Lengths(sound);
    }

    private void HushMusic()
    {
        if (_sounds is not null)
            _audio?.Stop(_music);
        _sounds = null;
    }

    private void Hush()
    {
        HushMusic();
        _mixer?.Stop();
        _ahead = 0;
    }

    /// <summary>Stops the sound and what plays it, which is only there while the cinematic's played.</summary>
    private void Silence()
    {
        Hush();
        _output?.QueueFree();
        _output = null;
    }
}
