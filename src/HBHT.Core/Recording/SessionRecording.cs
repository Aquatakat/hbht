using System.Buffers;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Recording;

/// <summary>
/// A recording of play (docs/systems/cameras.md, the camera recordings): a folder holding, for each segment (each time the runtime builds
/// its world), the game it started from, the tape of every tick's input (<see cref="SessionTape"/>) and the live camera log
/// (<see cref="CameraLog"/>, ten lines a second), with the player's notes and marks and their screenshots beside them. The runtime owns
/// one while <c>--record</c> is on and calls it at each of the session's doors: <see cref="BeginSegment"/> as it starts a session,
/// <see cref="Event"/> and <see cref="Press"/> for what it asks between ticks, <see cref="Read"/> round the controls' reads and
/// <see cref="Ticked"/> after each tick.
/// </summary>
public sealed class SessionRecording : IDisposable
{
    /// <summary>The environment variable that names where recordings go, over <see cref="DefaultRoot"/>'s own choice.</summary>
    public const string Variable = "HBHT_RECORDINGS";

    /// <summary>Notes and marks, for the whole recording: a JSON line each.</summary>
    public const string NotesFile = "notes.jsonl";

    /// <summary>How many ticks between the camera log's lines while playing: ten a second.</summary>
    public const int LogEvery = 6;

    /// <summary>How many ticks between flushes of the tape, so a crash loses at most this much.</summary>
    private const int FlushEvery = 60;

    private Stream? _tape;
    private StreamWriter? _log;
    private readonly ArrayBufferWriter<byte> _line = new(4096);
    private readonly List<PlayerInput> _reads = [];
    private CameraLog _camera = new();
    private SessionSettings? _settings;
    private long _tick;

    private SessionRecording(string folder) => Folder = folder;

    /// <summary>
    /// Where recordings go: <see cref="Variable"/> if set; else, run from a checkout of the repository (found from
    /// <paramref name="from"/> up, by <c>HBHT.slnx</c>), its gitignored <c>out/recordings</c>; else the data folder's <c>recordings</c>.
    /// </summary>
    public static string DefaultRoot(string? from = null)
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } set)
            return set;
        for (var dir = new DirectoryInfo(from ?? Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "HBHT.slnx")))
                return Path.Combine(dir.FullName, "out", "recordings");
        }
        return Path.Combine(DataPaths.Root, "recordings");
    }

    /// <summary>A new recording in a folder of its own under <paramref name="root"/>, named by the time it started.</summary>
    public static SessionRecording Start(string? root = null)
    {
        root ??= DefaultRoot();
        var name = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var folder = Path.Combine(root, name);
        for (var n = 2; Directory.Exists(folder); n++)
            folder = Path.Combine(root, $"{name}-{n}");
        Directory.CreateDirectory(folder);
        return new SessionRecording(folder);
    }

    public string Folder { get; }

    /// <summary>The segment being recorded, from 1; 0 before the first.</summary>
    public int Segment { get; private set; }

    /// <summary>Ticks recorded in this segment.</summary>
    public long Tick => _tick;

    /// <summary>
    /// A new segment, the last closed: the runtime has made a session on <paramref name="start"/>'s game, which is saved beside the tape as
    /// it stood before the session was made (<paramref name="before"/>, taken before anything of the session drew on it).
    /// </summary>
    public void BeginSegment(SaveGame before, GameStart start, SessionSettings playing, PluginSet plugins, string[] args, string? savesFolder,
        bool steers = false)
    {
        Close();
        Segment++;
        _tick = 0;
        _settings = playing;
        _camera = new CameraLog();
        SaveFile.Write(SessionTape.File(Folder, Segment, SessionTape.StartSuffix), before);
        var header = new TapeHeader(TapeHeader.CurrentFormat, Segment, DateTimeOffset.Now, args, TapeStart.Of(start), playing,
            [.. plugins.Plugins.Select(p => $"{p.Manifest.Id} {p.Manifest.Version}")], savesFolder,
            SearchesTaped: (playing.CameraTuning ?? CameraTuning.Default).PlannerThread == 1, SteersTaped: steers);
        _steers = steers;
        _tape = new GZipStream(File.Create(SessionTape.File(Folder, Segment, SessionTape.TapeSuffix)), CompressionLevel.Fastest);
        WriteLine(JsonSerializer.SerializeToUtf8Bytes(header, SessionTape.Compact));
        _tape.Flush();
        _log = new StreamWriter(SessionTape.File(Folder, Segment, SessionTape.LogSuffix), append: false, new UTF8Encoding(false));
    }

    /// <summary>Something the runtime asked of the session between ticks.</summary>
    public void Event(TapeEvent e)
    {
        if (_tape is null)
            return;
        _line.Clear();
        using (var w = new Utf8JsonWriter(_line))
            SessionTape.WriteEvent(w, e);
        WriteLine(_line.WrittenSpan);
    }

    /// <summary>A press and what it came to, which it hands back.</summary>
    public PressOutcome Press(MenuAction action, bool keyboard, PressOutcome outcome)
    {
        if (action != MenuAction.None)
            Event(new TapeEvent(TapeEventKind.Press, action.ToString(), Flag: keyboard, Outcome: outcome.ToString()));
        return outcome;
    }

    /// <summary>The controls' read, recorded as the session reads them.</summary>
    public Func<PlayerInput> Read(Func<PlayerInput> read) => () =>
    {
        var input = read();
        _reads.Add(input);
        return input;
    };

    /// <summary>
    /// The tick just stepped, played by <paramref name="settings"/>: its reads, whether only time passed, the check, and what a
    /// battle's drawing came to in it (<see cref="TapeBattle"/>), and every <see cref="LogEvery"/> ticks a line of the camera log.
    /// </summary>
    private bool _steers;

    public void Ticked(GameSession session, SessionSettings settings, bool frozen)
    {
        if (_tape is null)
            return;
        var changed = settings != _settings ? settings : null;
        _settings = settings;
        _line.Clear();
        using (var w = new Utf8JsonWriter(_line))
        {
            // The plans the battle camera searched on the worker that landed in the tick, which a replay lands by.
            session.Searches.Recording = true;
            SessionTape.WriteTick(w, _tick, changed, _reads, frozen, TapeCheck.Of(session), TapeBattle.Of(session), session.Searches.Take(),
                _steers ? session.Trek.SteerBy : null, session.ScrollRead);
        }
        WriteLine(_line.WrittenSpan);
        _camera.Observe(session, _reads.Count > 0 ? _reads[^1] : null);
        _reads.Clear();
        if (_tick % LogEvery == 0)
        {
            // Each line at once, so a crash or a kill loses none of the log: ten small writes a second.
            _log!.WriteLine(_camera.Write(session, Segment, _tick));
            _log.Flush();
        }
        _tick++;
        if (_tick % FlushEvery == 0)
        {
            _tape.Flush();
            _log!.Flush();
        }
    }

    /// <summary>
    /// The player's note or mark at the tick just stepped: kept in the notes, on the tape (where the replay passes it on to its log) and in
    /// the camera log at once, with the camera's line then. Returns the note's line in the notes.
    /// </summary>
    /// <param name="kind">"note" for words typed, "good" or "bad" for a mark.</param>
    /// <param name="screenshot">The screenshot's file name in the recording's folder, if one was taken.</param>
    public void Note(GameSession session, string kind, string text, string? screenshot)
    {
        Event(new TapeEvent(TapeEventKind.Note, $"{kind}: {text}"));
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("time", DateTimeOffset.Now);
            w.WriteNumber("seg", Segment);
            w.WriteNumber("t", Math.Max(0, _tick - 1));
            w.WriteString("kind", kind);
            w.WriteString("text", text);
            if (screenshot is not null)
                w.WriteString("screenshot", screenshot);
            w.WriteEndObject();
        }
        var line = Encoding.UTF8.GetString(buffer.WrittenSpan);
        File.AppendAllText(Path.Combine(Folder, NotesFile), line + "\n");
        if (_log is not null)
        {
            _log.WriteLine($"{{\"note\":{line}}}");
            _log.WriteLine(_camera.Write(session, Segment, Math.Max(0, _tick - 1)));
            _log.Flush();
            _tape?.Flush();
        }
    }

    /// <summary>A file name in the recording's folder for a screenshot at the tick just stepped.</summary>
    public string ScreenshotName(string kind) => $"segment-{Segment:D2}-{Math.Max(0, _tick - 1):D7}-{kind}.png";

    private void WriteLine(ReadOnlySpan<byte> line)
    {
        _tape!.Write(line);
        _tape.WriteByte((byte)'\n');
    }

    private void Close()
    {
        _tape?.Dispose();
        _tape = null;
        _log?.Dispose();
        _log = null;
    }

    public void Dispose() => Close();
}
