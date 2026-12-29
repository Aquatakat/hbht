using System.Globalization;
using HBHT.Core.Audio;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A sound or a piece of music to hear (docs/systems/editor.md#a-sound): what it is, its shape, and it played as the game plays it, from anywhere in it. Of a mod's own file, how loud it is and what it goes round can be changed too, and the join of
/// that heard by itself.
/// </summary>
public partial class SoundPage : RecordPage
{
    // How long before the end of what it goes round the join is heard from, and how much louder or softer a press has it be.
    private const double BeforeJoin = 2, Louder = 0.1;

    private readonly VBoxContainer _all = new();
    private readonly Label _name = new(), _what = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.7f) }, _clock = new() { Modulate = new Color(1, 1, 1, 0.7f) };
    private readonly SoundCanvas _canvas = new();
    private readonly Button _play = new() { TooltipText = "Hear it as the game plays it (Space)." };
    private readonly CheckBox _round = new() { Text = "Loop", TooltipText = "Go round and round, as a place's music does, or a sound that's there all the time." };
    private readonly Button _join = new() { Text = "Hear the join", TooltipText = "Plays the last two seconds before it goes round, and on past it." };
    private readonly HFlowContainer _changes = new();
    private readonly Label _volume = new();
    private readonly Button _softer = new() { Text = "Softer" }, _louder = new() { Text = "Louder" }, _start = new() { Text = "Loop from here", TooltipText = "Has it come back to where the line is." },
        _end = new() { Text = "Loop to here", TooltipText = "Has it go back once it comes to where the line is." }, _none = new() { Text = "Loop all of it", TooltipText = "Has it go round from its beginning to its end." };
    private readonly CheckBox _high = new() { TooltipText = "The original plays notes this high far too low, often too deep to hear, and so does the game with its own music. Tick it to hear the notes that were written." };
    private readonly Button _bring = new() { Text = "Bring a file in for it…" };

    private RecordId _id;
    private GameAudio? _audio;
    private PluginSet? _audioOf;
    private AudioOutput? _output;
    private SoundHandle _handle;
    private Recording? _recording;
    private double _seconds, _from, _for;
    private bool _isRound, _isPlaying;
    private string _shapeOf = "";
    private CancellationTokenSource? _shaping;

    public SoundPage()
    {
        _all.AddThemeConstantOverride("separation", 10);
        _name.AddThemeFontSizeOverride("font_size", 18);
        AddChild(_all);
        foreach (var part in new Control[] { _name, _what, _canvas })
            _all.AddChild(part);
        var hear = new HBoxContainer();
        hear.AddThemeConstantOverride("separation", 12);
        foreach (var part in new Control[] { _play, _round, _join, _clock })
            hear.AddChild(part);
        _all.AddChild(hear);
        _changes.AddThemeConstantOverride("h_separation", 12);
        foreach (var part in new Control[] { _volume, _softer, _louder, _start, _end, _none, _high, _bring })
            _changes.AddChild(part);
        _all.AddChild(_changes);
        _play.Pressed += Turn;
        _join.Pressed += HearJoin;
        _round.Toggled += _ =>
        {
            if (_isPlaying)
                Play(Now);
        };
        _canvas.Went += at =>
        {
            if (_isPlaying)
                Play(at);
            else
                PutAt(at);
        };
        _softer.Pressed += () => StepVolume(-Louder);
        _louder.Pressed += () => StepVolume(Louder);
        _start.Pressed += () => SetLoop(l => l with { Start = Here });
        _end.Pressed += () => SetLoop(l => l with { End = Here });
        _none.Pressed += () => Do(() => SoundEdits.SetLoop(State.Session, _id, null));
        _high.Toggled += areHigh => Do(() => SoundEdits.SetHighNotes(State.Session, _id, areHigh));
        _bring.Pressed += () => Tab.Press(ModBar.Command.ReplaceFile);
    }

    /// <summary>Whether it's being heard, for a script to tell.</summary>
    public bool IsPlaying => _isPlaying;

    /// <summary>Whether its shape is still being drawn.</summary>
    public bool IsWorking => _shaping is not null;

    /// <summary>Where it's playing, or would from, in seconds.</summary>
    public double Now => _isPlaying && _recording is { } r && _isRound ? (double)r.Wrap((long)((_from + _for) * r.Rate)) / r.Rate : _isRound && _seconds > 0 ? (_from + _for) % _seconds : Math.Min(_seconds, _from + _for);

    private int Here => (int)Math.Round(Now * (_recording?.Rate ?? 1));

    public override Task ShowAsync(Showing showing)
    {
        var isAnother = _id != showing.Record;
        if (isAnother)
            Stop();
        _id = showing.Record;
        var (record, path) = Look(() => (showing.Plugins.TryGet<SequenceRecord>(_id), showing.Plugins.FindRecording(_id)));
        Look(() => _name.Text = RecordNames.Of(showing.Catalog, _id));
        var was = _isPlaying ? Now : isAnother ? 0 : _from;
        Stop();
        // Made again with the plugins, as it's the record that says how it's played.
        (_audioOf, _audio) = (showing.Plugins, new GameAudio(new SoundBank(showing.Plugins), AudioOutput.MixRate));
        var sequence = _audio.Bank.Get(_id);
        _recording = sequence?.Recording;
        _seconds = sequence is null ? 0 : AudioEngine.StopsAfter(sequence) / 1000.0;
        _isRound = _round.ButtonPressed;
        PutAt(Math.Min(was, _seconds));
        var its = record?.Recording;
        _what.Text = Says(sequence, its, path);
        var loop = _recording is { } r && its?.Loop is not null ? ((double)r.Loop.Start / r.Rate, (double)r.Loop.End / r.Rate) : ((double, double)?)null;
        _canvas.Show(_seconds, loop);
        (_play.Disabled, _round.Disabled, _join.Disabled) = (sequence is null, sequence is null, sequence is null);
        var (canChange, isFile) = (State.Session.Mod is not null, _recording is not null);
        _changes.Visible = canChange;
        foreach (var part in new Control[] { _volume, _softer, _louder, _start, _end, _none })
            part.Visible = isFile;
        _none.Disabled = its?.Loop is null;
        // Only a song that has such notes has anything to choose.
        var high = sequence is { Recording: null } notes ? SequenceStream.HighNotes(notes.Stream, notes.Tracks) : 0;
        _high.Visible = high > 0;
        _high.Text = high == 1 ? "Play its 1 very high note as written" : $"Play its {high:N0} very high notes as written";
        _high.SetPressedNoSignal(record?.HighNotes == true);
        _volume.Text = string.Create(CultureInfo.InvariantCulture, $"Volume {its?.Volume ?? 1:0.##}");
        _bring.Text = isFile ? "Put another file in its place…" : sequence is null ? "Bring a file in for it…" : "Put a file of yours in its place…";
        DrawShape(sequence, path);
        return Task.CompletedTask;
    }

    private string Says(Sequence? sequence, SequenceRecording? its, string? path)
    {
        if (sequence is null)
            return "There's nothing for it to play yet. Bring in a WAV, an OGG or an XM, or drop one on the window.";
        if (sequence.Recording is not { } r)
            return $"{(_id.Namespace == RecordId.BaseNamespace && State.Session.Mod?.Asset(_id) is null ? "The game's own, of notes" : "Music as notes")}: {sequence.Tracks} {(sequence.Tracks == 1 ? "track" : "tracks")}, {SoundCanvas.Clock(_seconds)}.";
        var by = 20 * Math.Log10(r.Gain);
        return string.Create(CultureInfo.InvariantCulture, $"{(its?.Music == true ? "Music" : "A sound")}, {SoundCanvas.Clock(_seconds)}, {(r.Channels == 2 ? "stereo" : "mono")}, {r.Rate:N0} Hz, {Path.GetExtension(path)?.TrimStart('.').ToUpperInvariant()}. ")
            + (its?.Loudness is { } loudness ? string.Create(CultureInfo.InvariantCulture, $"The file's loudness is {loudness:0.0} LUFS, and it's played {Math.Abs(by):0} dB {(by < 0 ? "softer" : "louder")}, {(its.Volume == 1 ? "as loud as the game's own" : its.Volume > 1 ? "louder than the game's own" : "softer than the game's own")}.")
                : "How loud it is hasn't been measured: bring the file in again to have it as loud as the game's own.");
    }

    // ---- Its shape -------------------------------------------------------------------------------------------------------

    private void DrawShape(Sequence? sequence, string? path)
    {
        var of = sequence is null ? "" : path is null ? $"{_id} {sequence.HighNotes} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(sequence.Stream))}" : $"{path} {new FileInfo(path).LastWriteTimeUtc.Ticks}";
        if (of == _shapeOf)
            return;
        _shaping?.Cancel();
        (_shapeOf, _shaping) = (of, null);
        _canvas.Shape([]);
        if (sequence is not null)
            _ = BackgroundTask.Report(ShapeAsync(sequence, path, _shaping = new CancellationTokenSource()));
    }

    private async Task ShapeAsync(Sequence sequence, string? path, CancellationTokenSource stop)
    {
        try
        {
            var shape = await Task.Run(() => path is null ? ShapeOf(sequence, stop.Token) : RecordingMeasure.Of(RecordingFile.Read(path), SoundCanvas.Parts, stop.Token).Shape, stop.Token);
            if (IsInstanceValid(this) && _shaping == stop)
                _canvas.Shape(shape);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            if (IsInstanceValid(this) && _shaping == stop)
                Tab.Say(e.Message);
        }
        finally
        {
            if (_shaping == stop)
                _shaping = null;
            stop.Dispose();
        }
    }

    /// <summary>The shape of one of the game's, played through to nobody.</summary>
    private static (float, float)[] ShapeOf(Sequence sequence, CancellationToken stop)
    {
        const int Rate = 22050;
        var engine = new AudioEngine(Rate);
        engine.Play(sequence);
        var part = new short[Math.Max(1, (int)(AudioEngine.StopsAfter(sequence) / 1000.0 * Rate / SoundCanvas.Parts)) * 2];
        var shape = new (float, float)[SoundCanvas.Parts];
        for (var i = 0; i < shape.Length; i++)
        {
            stop.ThrowIfCancellationRequested();
            engine.Render(part);
            shape[i] = (part.Min() / 32768f, part.Max() / 32768f);
        }
        return shape;
    }

    // ---- Hearing it ------------------------------------------------------------------------------------------------------

    private void PutAt(double at)
    {
        (_from, _for) = (Math.Clamp(at, 0, _seconds), 0);
        ShowPlace();
    }

    private void ShowPlace()
    {
        _canvas.At = _seconds > 0 ? Now : null;
        _clock.Text = _seconds > 0 ? $"{SoundCanvas.Clock(Now)} of {SoundCanvas.Clock(_seconds)}" : "";
        _play.Icon = _isPlaying ? Icons.Pause : Icons.Play;
    }

    /// <summary>Plays it, or holds it where it is.</summary>
    public void Turn()
    {
        if (_isPlaying)
            Stop();
        else
            Play(Now >= _seconds ? 0 : Now);
    }

    /// <summary>Plays it from the last two seconds of what it goes round, and on past the join.</summary>
    public void HearJoin()
    {
        _round.SetPressedNoSignal(true);
        var end = _recording is { } r ? (double)r.Loop.End / r.Rate : _seconds;
        Play(Math.Max(0, end - BeforeJoin));
    }

    private void Play(double from)
    {
        if (_audio is null || _seconds <= 0)
            return;
        Stop();
        PutAt(from);
        _isRound = _round.ButtonPressed;
        // As loud as the game has it, with its options as they begin.
        var isMusic = _audioOf?.TryGet<SequenceRecord>(_id)?.Recording?.Music == true;
        _handle = _audio.StartMidway(_id, GameAudio.Volume(isMusic ? _audio.MusicVolume : _audio.SoundVolume), 0x80, (int)Math.Round(_from * 60), _isRound);
        _output ??= Added(new AudioOutput(_audio));
        _isPlaying = true;
        SetProcess(true);
        ShowPlace();
    }

    private AudioOutput Added(AudioOutput output)
    {
        AddChild(output);
        return output;
    }

    /// <summary>Stops it, and what plays it, which is only there meanwhile.</summary>
    private void Stop()
    {
        SetProcess(false);
        if (!_isPlaying)
            return;
        var at = Now;
        _isPlaying = false;
        _audio?.Stop(_handle);
        _output?.QueueFree();
        _output = null;
        PutAt(at);
    }

    public override void _Process(double delta)
    {
        if (!_isPlaying)
            return;
        _for += delta;
        if (!_isRound && _from + _for >= _seconds)
        {
            Stop();
            PutAt(0);
        }
        ShowPlace();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationExitTree)
            _shaping?.Cancel();
        if (what == NotificationExitTree || what == NotificationVisibilityChanged && !IsVisibleInTree())
            Stop();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space, CtrlPressed: false, AltPressed: false } && IsVisibleInTree() && Tab.IsVisibleInTree())
        {
            Turn();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---- Changing it -----------------------------------------------------------------------------------------------------

    private void StepVolume(double by) => Do(() => SoundEdits.SetVolume(State.Session, _id, (State.Plugins.TryGet<SequenceRecord>(_id)?.Recording?.Volume ?? 1) + by));

    private void SetLoop(Func<SampleLoop, SampleLoop> change)
    {
        if (_recording is not { } r)
            return;
        var loop = change(r.Loop);
        if (loop.End <= loop.Start)
        {
            Tab.Say("It goes back from where it goes round to, so that has to be after where it goes round from. Click along it to say where.");
            return;
        }
        Do(() => SoundEdits.SetLoop(State.Session, _id, loop));
    }

    private void Do(Action act)
    {
        try
        {
            act();
        }
        catch (ModEditException e)
        {
            Tab.Say(e.Message);
        }
    }
}
