using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Recording;

/// <summary>
/// Where a segment of a recording starts (<see cref="GameStart"/>), the map set by its record's ID.
/// </summary>
public sealed record TapeStart(string Set, string Chunk, float[] Local, float[] Heading, bool SetDown, CameraMode? Camera)
{
    public static TapeStart Of(GameStart start) => new(start.Set.Id.ToString(), start.Chunk,
        [start.Local.X, start.Local.Y, start.Local.Z], [start.Heading.X, start.Heading.Y], start.SetDown, start.Camera);

    public GameStart For(PluginSet plugins) => new(plugins.Get<MapSetRecord>(RecordId.Parse(Set)), Chunk,
        new Vector3(Local[0], Local[1], Local[2]), new Vector2(Heading[0], Heading[1]), SetDown, Camera);
}

/// <summary>
/// What a segment of a recording starts from: the game as it stood as the runtime built its world (saved beside the tape), where trek
/// started, the settings it played by, and the command line, which says what launch options ran that the replay doesn't carry out.
/// </summary>
/// <param name="Segment">The segment's number in its recording, from 1: the runtime starts one each time it builds its world.</param>
/// <param name="Format">
/// 2 since each drawn tick of a battle says what its budgets came to (<see cref="TapeBattle"/>). A tape of format 1 reads and replays
/// still, but a battle on it under Combat Turns: Start Early parts (<see cref="BattlesTaped"/>). 3 since the pointer in the menus, a direction
/// held and an input bound are on it: an older tape has only the presses, so what the others did in a menu isn't replayed. 4 since what
/// a menu's elements ask for is on it, which no older menu did.
/// </param>
/// <param name="SavesFolder">The folder the pause menu listed saves from, which the replay copies so its menus list the same.</param>
/// <param name="SearchesTaped">
/// Whether the battle camera's plans searched on the worker (<see cref="CameraTuning.PlannerThread"/> 1) are on its ticks as they landed
/// (<see cref="TapeTick.Searches"/>), which a replay lands them by: true for every tape recorded under 1 since they were kept.
/// </param>
/// <param name="SteersTaped">
/// Whether each tick carries the look trek's stick was turned by (<see cref="TapeTick.Steer"/>): a tape recorded while replaying another
/// along its path (<c>--same-path</c>), which a replay then steers by as recorded, so it walks the path the recording walked.
/// </param>
public sealed record TapeHeader(int Format, int Segment, DateTimeOffset Started, string[] Args, TapeStart Start, SessionSettings Playing,
    string[] Plugins, string? SavesFolder, bool SearchesTaped = false, bool SteersTaped = false)
{
    public const int CurrentFormat = 4;

    /// <summary>The first format whose battles' ticks are on the tape (<see cref="TapeBattle"/>).</summary>
    public const int BattlesTaped = 2;
}

/// <summary>What the runtime asked of the session between two ticks, in the order it asked.</summary>
public enum TapeEventKind
{
    /// <summary>A button (<see cref="GameSession.Press"/>), with whether a keyboard key pressed it and what it came to.</summary>
    Press,

    /// <summary>A portrait clicked in the Party windows (<see cref="GameSession.ShowMember"/>).</summary>
    ShowMember,

    /// <summary>A number key in the Party windows (<see cref="GameSession.ShowNthMember"/>).</summary>
    ShowNthMember,

    /// <summary>The title screen shown (<see cref="GameSession.ShowTitle"/>).</summary>
    ShowTitle,

    /// <summary>A new game begun (<see cref="GameSession.StartNewGame"/>).</summary>
    StartNewGame,

    /// <summary>Where the player stands noted for a quick save (<see cref="GameSession.NotePlace"/>).</summary>
    NotePlace,

    /// <summary>The player's note or mark, which the replay passes on to its log and changes nothing.</summary>
    Note,

    /// <summary>
    /// Trek's chunks streamed round a point, which changed what's loaded (<see cref="Chunks.ChunkStreamer.Update"/>): the runtime streams
    /// them each frame, not each tick, round the player or the free camera, so the replay streams where and when it did. The point is
    /// <see cref="TapeEvent.Text"/>, "x,y,z".
    /// </summary>
    Stream,

    /// <summary>
    /// The pointer on something with a cursor, or its wheel (<see cref="GameSession.Point"/>): <see cref="TapeEvent.Text"/> is what it was on,
    /// <see cref="Pointed"/>'s name from a small letter, and <see cref="TapeEvent.Number"/> which of its rows, or how many the wheel turned.
    /// </summary>
    Point,

    /// <summary>A direction pressed and held from then (<see cref="GameSession.Hold"/>), with whether it repeats.</summary>
    Hold,

    /// <summary>A direction let go (<see cref="GameSession.LetGo"/>).</summary>
    LetGo,

    /// <summary>An input bound at the Controls page's prompt (<see cref="GameSession.Bind"/>).</summary>
    Bind,

    /// <summary>
    /// A key typed into a save's name (the System tab's or the title's): <see cref="TapeEvent.Text"/> the character, or "rubout", "confirm"
    /// or "cancel".
    /// </summary>
    Name,

    /// <summary>
    /// What an element of a menu asked for as it was pressed (<see cref="GameSession.Ask"/>), with what it came to: <see cref="TapeEvent.Text"/> is the kind of menu and the command,
    /// <c>popup/accept</c>, and <see cref="TapeEvent.Number"/> the command's number.
    /// </summary>
    Ask,

    /// <summary>Something the runtime did to the game that the replay can't carry out, such as a debug key: the replay warns of it.</summary>
    Unreplayable,
}

/// <summary>
/// One thing the runtime asked of the session between ticks. <see cref="Text"/> is a press's action, a note's words or what couldn't be
/// replayed; <see cref="Number"/> a member's steps or place, or the title's place; <see cref="Flag"/> a press's keyboard or the title's cards;
/// <see cref="Outcome"/> what a press came to.
/// </summary>
public sealed record TapeEvent(TapeEventKind Kind, string? Text = null, int Number = 0, bool Flag = false, bool Flag2 = false,
    string? Outcome = null)
{
    /// <summary>The pointer on something (<see cref="TapeEventKind.Point"/>).</summary>
    public static TapeEvent Pointing(Pointed on, int at) => new(TapeEventKind.Point, JsonNamingPolicy.CamelCase.ConvertName(on.ToString()), at);

    /// <summary>A menu's asking (<see cref="TapeEventKind.Ask"/>).</summary>
    public static TapeEvent Asking(MenuKind menu, string command, int number, PressOutcome outcome) =>
        new(TapeEventKind.Ask, $"{JsonNamingPolicy.CamelCase.ConvertName(menu.ToString())}/{command}", number, Outcome: outcome.ToString());
}

/// <summary>
/// What a tick of the session is checked by: the mode, the player's body's centre and the camera drawn (<see cref="CameraLog.Shown"/>).
/// The replay holds its own to it, to the bit, and says where they first part.
/// </summary>
public readonly record struct TapeCheck(GameMode Mode, Vector3 Player, Vector3 Eye, Vector3 Aim)
{
    public static TapeCheck Of(GameSession session)
    {
        var (eye, aim) = CameraLog.Shown(session) is { } shown ? (shown.Position, shown.Aim) : (default, default);
        return new TapeCheck(session.Mode, session.Trek.Player.Sphere.Position, eye, aim);
    }

    public float Distance(TapeCheck other) => MathF.Max(Vector3.Distance(Player, other.Player),
        MathF.Max(Vector3.Distance(Eye, other.Eye), Vector3.Distance(Aim, other.Aim)));

    public override string ToString() => $"{Mode} player {Player} eye {Eye} aim {Aim}";
}

/// <summary>
/// A drawn tick of a battle on the tape: what its two budgets came to, which in play the clock decides and a replay plays back
/// (<see cref="DrawnBudgets"/>, <see cref="TickBudget"/>), and what the battle is checked by after the tick, beside the camera
/// (<see cref="TapeCheck"/>): how far it has been stepped, and a digest each of its rules and of its schedule.
/// </summary>
/// <param name="Ahead">The tick of running ahead that spent the drawing's budget (<see cref="BattleDrawing.Budget"/>), from 1, or 0 if none did.</param>
/// <param name="Search">The start tried that spent the composer's (<see cref="BattleComposer.SearchBudget"/>), from 1, or 0 if none did.</param>
/// <param name="Present">The battle's own tick, the last it was stepped to (<see cref="BattleActions.Last"/>); -1 on the tick it ended, which has no check.</param>
/// <param name="Rules">A digest of the battle as it stands there: its state, whose turn, and every combatant's hit points and place.</param>
/// <param name="Schedule">A digest of the drawing: the drawn tick and the drawn tick each action starts on.</param>
public readonly record struct TapeBattle(int Ahead, int Search, int Present, int Rules, int Schedule, Vector2? Look = null)
{
    /// <summary>The tick just stepped, if a battle's drawing ticked in it.</summary>
    public static TapeBattle? Of(GameSession session)
    {
        if (session.BattleBudgets is not { } spent)
            return null;
        if (session.Drawing is not { } drawing)
            return new TapeBattle(spent.Ahead, spent.Search, -1, 0, 0);
        var look = drawing.Battle.TakeSteered();
        var battle = drawing.Battle;
        var rules = Fold(Fold(Seed, (int)battle.State), battle.Current?.Slot ?? -1);
        foreach (var c in battle.Combatants)
        {
            if (c.Gone)
                continue;
            var at = c.Body.Sphere.Position;
            rules = Fold(Fold(Fold(Fold(Fold(rules, c.Slot), c.Sheet.Hp), BitConverter.SingleToInt32Bits(at.X)), BitConverter.SingleToInt32Bits(at.Y)),
                BitConverter.SingleToInt32Bits(at.Z));
        }
        var schedule = Fold(Seed, drawing.Drawn);
        foreach (var a in drawing.Actions.Actions)
            schedule = Fold(Fold(schedule, a.Index), a.Start ?? int.MinValue);
        return new TapeBattle(spent.Ahead, spent.Search, drawing.Actions.Last, (int)rules, (int)schedule, look);
    }

    /// <summary>Whether the tick has a check: all but the one the battle ended on.</summary>
    public bool Checked => Present >= 0;

    /// <summary>
    /// How this battle has parted from <paramref name="taped"/>, the tape's, in words, or null if it hasn't: it ended on another tick, it
    /// has been stepped to another, it stands otherwise on the same one, or it's the same battle drawn on another schedule.
    /// </summary>
    public string? Parts(TapeBattle taped) =>
        !Checked || !taped.Checked ? (Checked != taped.Checked ? $"its rules (it {(Checked ? "goes on" : "ended")}, where the tape's {(taped.Checked ? "goes on" : "ended")})" : null)
        : Present != taped.Present ? $"its rules (stepped to its tick {Present}, where the tape's was at {taped.Present})"
        : Rules != taped.Rules ? $"its rules (at its tick {Present}: its state, whose turn, or a combatant's hit points or place)"
        : Schedule != taped.Schedule ? $"its schedule (at its tick {Present}, where its rules are the tape's: when an action starts drawing)" : null;

    // FNV-1a, which is the same in every process, as HashCode isn't.
    private const uint Seed = 2166136261;

    private static uint Fold(uint hash, int value)
    {
        for (var i = 0; i < 4; i++)
            hash = (hash ^ (byte)(value >> (8 * i))) * 16777619;
        return hash;
    }
}

/// <summary>
/// One tick on the tape: what happened before it (<see cref="Events"/>), the settings if they changed, each time the session read the
/// player's controls and what they were, whether only time passed (the free camera flying), the check after it, and a battle's drawn
/// tick if one's drawing ticked in it (<see cref="TapeBattle"/>).
/// </summary>
/// <param name="Searches">The battle camera's plans searched on the worker that landed in the tick (<see cref="TapeHeader.SearchesTaped"/>).</param>
/// <param name="Steer">The look trek's stick was turned by in the tick, to the bit, on a tape that keeps it (<see cref="TapeHeader.SteersTaped"/>).</param>
public sealed record TapeTick(long Tick, IReadOnlyList<TapeEvent> Events, SessionSettings? Settings, IReadOnlyList<PlayerInput> Reads,
    bool Frozen, TapeCheck Check, TapeBattle? Battle = null, IReadOnlyList<TapedSearch>? Searches = null, Vector2? Steer = null,
    (int Frame, int Length)? Scroll = null);

/// <summary>
/// A segment of a recording of play (docs/systems/cameras.md, the camera recordings): its header, the game it starts from, and every tick's
/// input, gzipped JSON lines. The runtime writes it as it plays (<see cref="TapeWriter"/>); the replay reads it back
/// (<see cref="Read"/>) and plays it again headless (<see cref="TapeReplay"/>).
/// </summary>
public static class SessionTape
{
    public const string TapeSuffix = ".tape.jsonl.gz", StartSuffix = ".start.json", LogSuffix = ".log.jsonl";

    /// <summary>The plugins' JSON on one line, as a tape's lines are.</summary>
    internal static readonly JsonSerializerOptions Compact = new(PluginJson.Options) { WriteIndented = false };

    /// <summary>A point as a tape writes it, "x,y,z", each to the bit.</summary>
    public static string WritePoint(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"{v.X:R},{v.Y:R},{v.Z:R}");

    /// <summary>A point a tape wrote (<see cref="WritePoint"/>).</summary>
    public static Vector3 ReadPoint(string text)
    {
        var parts = text.Split(',');
        return new Vector3(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    /// <summary>The files of segment <paramref name="segment"/> of the recording in <paramref name="folder"/>, by their suffix.</summary>
    public static string File(string folder, int segment, string suffix) => Path.Combine(folder, $"segment-{segment:D2}{suffix}");

    /// <summary>The tapes of a recording, in order.</summary>
    public static IReadOnlyList<string> Segments(string folder) =>
        [.. Directory.GetFiles(folder, "segment-*" + TapeSuffix).OrderBy(f => f, StringComparer.Ordinal)];

    /// <summary>The header of a tape, and its ticks as they're read, the file opened again for them.</summary>
    public static (TapeHeader Header, IEnumerable<TapeTick> Ticks) Read(string path)
    {
        string? first;
        using (var reader = Open(path))
            first = ReadWhole(reader);
        if (first is null)
            throw new InvalidDataException($"{path} is empty.");
        var header = JsonSerializer.Deserialize<TapeHeader>(first, PluginJson.Options)
            ?? throw new InvalidDataException($"{path} has no header.");
        if (header.Format is < 1 or > TapeHeader.CurrentFormat)
            throw new InvalidDataException($"{path} is format {header.Format}; this reads 1 to {TapeHeader.CurrentFormat}.");
        return (header, Ticks(path));
    }

    private static StreamReader Open(string path) =>
        new(new GZipStream(System.IO.File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
            CompressionMode.Decompress), Encoding.UTF8);

    /// <summary>
    /// A line, or null at the end: a tape the runtime didn't close (it crashed, or was killed) ends in a partial line or a broken gzip
    /// block, which ends it there.
    /// </summary>
    private static string? ReadWhole(StreamReader reader)
    {
        try
        {
            return reader.ReadLine();
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    private static IEnumerable<TapeTick> Ticks(string path)
    {
        using var reader = Open(path);
        ReadWhole(reader);
        var events = new List<TapeEvent>();
        while (ReadWhole(reader) is { } line)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                yield break;
            }
            using (document)
            {
                var root = document.RootElement;
                if (root.TryGetProperty("e", out _))
                {
                    events.Add(ReadEvent(root));
                    continue;
                }
                yield return ReadTick(root, events);
                events = [];
            }
        }
    }

    private static TapeEvent ReadEvent(JsonElement e) => new(
        Enum.Parse<TapeEventKind>(e.GetProperty("e").GetString()!),
        e.TryGetProperty("x", out var x) ? x.GetString() : null,
        e.TryGetProperty("n", out var n) ? n.GetInt32() : 0,
        e.TryGetProperty("f", out var f) && f.GetBoolean(),
        e.TryGetProperty("g", out var g) && g.GetBoolean(),
        e.TryGetProperty("o", out var o) ? o.GetString() : null);

    private static TapeTick ReadTick(JsonElement e, List<TapeEvent> events)
    {
        var reads = new List<PlayerInput>();
        if (e.TryGetProperty("i", out var inputs))
        {
            foreach (var i in inputs.EnumerateArray())
            {
                var v = i.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                var bits = (int)v[6];
                reads.Add(new PlayerInput(new Vector2(v[0], v[1]), Sneak: (bits & 1) != 0, Orbit: (bits & 2) != 0, OrbitStick: new Vector2(v[2], v[3]),
                    Free: (bits & 4) != 0, Aim: new Vector2(v[4], v[5]), Held: (bits & 8) != 0));
            }
        }
        var settings = e.TryGetProperty("s", out var s) ? s.Deserialize<SessionSettings>(PluginJson.Options) : null;
        var c = e.GetProperty("c").EnumerateArray().Select(x => x.GetSingle()).ToArray();
        var check = new TapeCheck((GameMode)(int)c[0], new Vector3(c[1], c[2], c[3]), new Vector3(c[4], c[5], c[6]), new Vector3(c[7], c[8], c[9]));
        TapeBattle? battle = null;
        if (e.TryGetProperty("b", out var drawn))
        {
            var b = drawn.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            battle = new TapeBattle(b[0], b[1], b[2], b[3], b[4],
                b.Length >= 7 ? new Vector2(BitConverter.Int32BitsToSingle(b[5]), BitConverter.Int32BitsToSingle(b[6])) : null);
        }
        List<TapedSearch>? searches = null;
        if (e.TryGetProperty("l", out var landed))
        {
            searches = [];
            foreach (var l in landed.EnumerateArray())
            {
                var v = l.EnumerateArray().Select(x => x.GetInt32()).ToArray();
                searches.Add(new TapedSearch(v[0], v[1], v[2], v[3] < 0 ? null : v[3]));
            }
        }
        Vector2? steer = null;
        if (e.TryGetProperty("k", out var k))
        {
            var v = k.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            steer = new Vector2(BitConverter.Int32BitsToSingle(v[0]), BitConverter.Int32BitsToSingle(v[1]));
        }
        (int, int)? scroll = null;
        if (e.TryGetProperty("m", out var m))
        {
            var v = m.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            scroll = (v[0], v[1]);
        }
        return new TapeTick(e.GetProperty("t").GetInt64(), events, settings, reads, e.TryGetProperty("z", out var z) && z.GetBoolean(), check, battle,
            searches, steer, scroll);
    }

    /// <summary>Every plan searched on the worker that landed on a tape, by its number (<see cref="TapeHeader.SearchesTaped"/>).</summary>
    public static IReadOnlyDictionary<int, TapedSearch> Searches(string path)
    {
        var all = new Dictionary<int, TapedSearch>();
        foreach (var tick in Read(path).Ticks)
        {
            foreach (var s in tick.Searches ?? [])
            {
                if (!all.TryAdd(s.Plan, s))
                    throw new InvalidDataException($"{path} lands the plan searched on the worker {s.Plan} twice.");
            }
        }
        return all;
    }

    internal static void WriteEvent(Utf8JsonWriter w, TapeEvent e)
    {
        w.WriteStartObject();
        w.WriteString("e", e.Kind.ToString());
        if (e.Text is { } text)
            w.WriteString("x", text);
        if (e.Number != 0)
            w.WriteNumber("n", e.Number);
        if (e.Flag)
            w.WriteBoolean("f", true);
        if (e.Flag2)
            w.WriteBoolean("g", true);
        if (e.Outcome is { } outcome)
            w.WriteString("o", outcome);
        w.WriteEndObject();
    }

    internal static void WriteTick(Utf8JsonWriter w, long tick, SessionSettings? settings, IReadOnlyList<PlayerInput> reads, bool frozen, TapeCheck check,
        TapeBattle? battle, IReadOnlyList<TapedSearch>? searches = null, Vector2? steer = null, (int Frame, int Length)? scroll = null)
    {
        w.WriteStartObject();
        w.WriteNumber("t", tick);
        if (reads.Count > 0)
        {
            w.WriteStartArray("i");
            foreach (var i in reads)
            {
                w.WriteStartArray();
                w.WriteNumberValue(i.Stick.X);
                w.WriteNumberValue(i.Stick.Y);
                w.WriteNumberValue(i.OrbitStick.X);
                w.WriteNumberValue(i.OrbitStick.Y);
                w.WriteNumberValue(i.Aim.X);
                w.WriteNumberValue(i.Aim.Y);
                w.WriteNumberValue((i.Sneak ? 1 : 0) | (i.Orbit ? 2 : 0) | (i.Free ? 4 : 0) | (i.Held ? 8 : 0));
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        if (frozen)
            w.WriteBoolean("z", true);
        if (settings is not null)
        {
            w.WritePropertyName("s");
            JsonSerializer.Serialize(w, settings, PluginJson.Options);
        }
        w.WriteStartArray("c");
        w.WriteNumberValue((int)check.Mode);
        foreach (var v in (Vector3[])[check.Player, check.Eye, check.Aim])
        {
            w.WriteNumberValue(v.X);
            w.WriteNumberValue(v.Y);
            w.WriteNumberValue(v.Z);
        }
        w.WriteEndArray();
        if (battle is { } b)
        {
            w.WriteStartArray("b");
            w.WriteNumberValue(b.Ahead);
            w.WriteNumberValue(b.Search);
            w.WriteNumberValue(b.Present);
            w.WriteNumberValue(b.Rules);
            w.WriteNumberValue(b.Schedule);
            // The look the battle read the stick against this tick, to the bit, so a replay under another camera reads it the same.
            if (b.Look is { } look)
            {
                w.WriteNumberValue(BitConverter.SingleToInt32Bits(look.X));
                w.WriteNumberValue(BitConverter.SingleToInt32Bits(look.Y));
            }
            w.WriteEndArray();
        }
        if (searches is { Count: > 0 })
        {
            w.WriteStartArray("l");
            foreach (var s in searches)
            {
                w.WriteStartArray();
                w.WriteNumberValue(s.Plan);
                w.WriteNumberValue(s.Began);
                w.WriteNumberValue(s.Polls);
                w.WriteNumberValue(s.CapAt ?? -1);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        if (steer is { } turned)
        {
            w.WriteStartArray("k");
            w.WriteNumberValue(BitConverter.SingleToInt32Bits(turned.X));
            w.WriteNumberValue(BitConverter.SingleToInt32Bits(turned.Y));
            w.WriteEndArray();
        }
        if (scroll is { } clock)
        {
            w.WriteStartArray("m");
            w.WriteNumberValue(clock.Frame);
            w.WriteNumberValue(clock.Length);
            w.WriteEndArray();
        }
        w.WriteEndObject();
    }
}
