using System.Globalization;
using System.Text;
using HBHT.Core.Recording;
using HBHT.Plugins;

/// <summary>
/// <c>hbht camera replay</c>: a recording made with the runtime's <c>--record</c> played again headless, each segment checked against its
/// tape, and the camera log written as often as asked (docs/systems/cameras.md#the-camera-recordings).
/// </summary>
internal static class ReplayReport
{
    public const string Usage = """
          hbht camera replay <recording> [--segment <n>] [--log] [--every <ticks>]
                             [--same-path] [--trek-camera <style>[,Name=value,...]]
                             [--battle-camera [<style>,]Name=value,...] [--log-as <name>] [--record <folder>]
                             [--times <file>] [--repeat <n>]
                                               a recording made with the runtime's --record (a folder under
                                               out/recordings, or one segment's .tape.jsonl.gz) played again
                                               headless, each segment checked against its tape to the bit, a battle's
                                               rules and schedule with it; --log writes the camera log beside it as
                                               segment-NN.replay.jsonl (--log-as: .<name>.jsonl), a line every tick or
                                               every n ticks. --same-path turns trek's stick by the look the recording's
                                               camera had, so he walks the recorded path under the camera as it is now,
                                               or with --trek-camera's style and numbers; --battle-camera plays the
                                               battles by other numbers, where --same-path holds only their rules and
                                               schedule to the tape. --record writes a new recording of the replay
                                               in a folder of its own under <folder>, as the runtime's --record would
                                               (with --same-path it keeps the looks it steered by, so it replays plainly
                                               along the same path); under PlannerThread=1 with HBHT_REPLAY_PACE set,
                                               its plans land when the worker got to them, and it keeps each landing.
                                               --times writes the main thread's wall time for every drawn tick of a
                                               battle by part, each plan's search and the battle's one-offs, tab-separated
                                               (docs/systems/battle-camera.md, section 15); --repeat plays the tapes n times
                                               in the one process, for the code run warm
        """;

    public static int Run(PluginSet plugins, string[] args)
    {
        if (args.Length == 0)
            return Fail(Usage);
        var path = args[0];
        int? segment = null;
        var log = false;
        var every = 1;
        var samePath = false;
        var logAs = "replay";
        string? record = null;
        string? times = null;
        var repeat = 1;
        Func<HBHT.Core.SessionSettings, HBHT.Core.SessionSettings>? retune = null;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--segment" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var n):
                    segment = n;
                    i++;
                    break;
                case "--every" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var n) && n > 0:
                    every = n;
                    i++;
                    break;
                case "--log":
                    log = true;
                    break;
                case "--same-path":
                    samePath = true;
                    break;
                case "--times" when i + 1 < args.Length:
                    times = args[++i];
                    break;
                case "--repeat" when i + 1 < args.Length && int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var n) && n > 0:
                    repeat = n;
                    i++;
                    break;
                case "--record" when i + 1 < args.Length:
                    record = args[++i];
                    break;
                case "--log-as" when i + 1 < args.Length:
                    (log, logAs) = (true, args[++i]);
                    break;
                case "--trek-camera" or "--battle-camera" when i + 1 < args.Length:
                    retune = Retune(retune, args[i], args[++i]);
                    break;
                default:
                    return Fail(Usage);
            }
        }
        var tapes = Tapes(path, segment);
        if (tapes.Count == 0)
            return Fail($"{path} has no tapes{(segment is null ? "" : $" for segment {segment}")}.");
        var parted = false;
        using var timesOut = times is null ? null : new StreamWriter(times, append: false, new UTF8Encoding(false));
        for (var run = 1; run <= repeat; run++)
        foreach (var tape in tapes)
        {
            WallTimes.On = timesOut is null ? null : new WallTimes();
            var name = Path.GetFileName(tape)[..^SessionTape.TapeSuffix.Length];
            var logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tape))!, name + $".{logAs}.jsonl");
            using var writer = log ? new StreamWriter(logPath, append: false, new UTF8Encoding(false)) : null;
            using var recording = record is null ? null : SessionRecording.Start(record);
            var result = TapeReplay.Run(plugins, tape, writer, every, ReplayPace.Wrap(null), retune: retune, samePath: samePath, recording: recording);
            WallTimes.On?.Write(timesOut!, $"{run}	{tape}");
            WallTimes.On = null;
            if (recording is not null)
                Console.WriteLine($"  recorded: {recording.Folder}");
            Console.WriteLine(result);
            if (log)
                Console.WriteLine($"  log: {logPath}");
            parted |= samePath ? result.PlayerOff > 0 || result.BattlePartedAt is not null : !result.Matched;
        }
        return parted ? 2 : 0;
    }

    /// <summary>The settings a tape is replayed by, with <c>--trek-camera</c>'s or <c>--battle-camera</c>'s spec applied over <paramref name="first"/>.</summary>
    internal static Func<HBHT.Core.SessionSettings, HBHT.Core.SessionSettings> Retune(Func<HBHT.Core.SessionSettings, HBHT.Core.SessionSettings>? first,
        string flag, string spec)
    {
        if (flag == "--trek-camera")
        {
            var comma = spec.IndexOf(',');
            var style = Enum.Parse<HBHT.Core.Cameras.CameraStyle>(comma < 0 ? spec : spec[..comma], ignoreCase: true);
            var numbers = comma < 0 ? null : spec[(comma + 1)..];
            return settings => (first?.Invoke(settings) ?? settings) with
            {
                TrekCamera = style,
                TrekTuning = numbers is null ? settings.TrekTuning : (settings.TrekTuning ?? HBHT.Core.Cameras.TrekCameraTuning.Default).Parse(numbers),
            };
        }
        // As the runtime's: a style first, if any, then the numbers by name.
        var (battleStyle, battleNumbers) = BattleSpec(spec);
        return settings =>
        {
            var played = first?.Invoke(settings) ?? settings;
            return played with
            {
                Camera = battleStyle ?? played.Camera,
                CameraTuning = (played.CameraTuning ?? HBHT.Core.Combat.CameraTuning.Default).Parse(battleNumbers),
            };
        };
    }

    /// <summary><c>--battle-camera</c>'s style, if it names one, and its numbers.</summary>
    internal static (HBHT.Core.Cameras.CameraStyle? Style, string Numbers) BattleSpec(string spec)
    {
        var comma = spec.IndexOf(',');
        var head = comma < 0 ? spec : spec[..comma];
        HBHT.Core.Cameras.CameraStyle? style = head.Contains('=') ? null : Enum.Parse<HBHT.Core.Cameras.CameraStyle>(head, ignoreCase: true);
        return (style, style is null ? spec : comma < 0 ? "" : spec[(comma + 1)..]);
    }

    /// <summary>A recording's tapes (a folder, or one tape), or only one segment's.</summary>
    internal static IReadOnlyList<string> Tapes(string path, int? segment)
    {
        IReadOnlyList<string> tapes = File.Exists(path) ? [path]
            : Directory.Exists(path) ? SessionTape.Segments(path)
            : throw new FileNotFoundException($"{path} is neither a recording's folder nor a tape.");
        return segment is { } only ? [.. tapes.Where(t => Path.GetFileName(t) == $"segment-{only:D2}{SessionTape.TapeSuffix}")] : tapes;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
