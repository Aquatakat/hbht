using System.Globalization;
using System.Text;
using HBHT.Core.Recording;
using HBHT.Plugins;

using static Cli;

/// <summary>
/// <c>hbht-cli camera replay</c>: a recording made with the runtime's <c>--record</c> played again headless, each segment checked against its
/// tape, and the camera log written as often as asked (docs/systems/recordings.md).
/// </summary>
internal static class ReplayReport
{
    public const string Usage = """
          hbht-cli camera replay <recording> [--segment <n>] [--log] [--every <ticks>] [--same-path] [--record <folder>]
                                               a recording made with the runtime's --record (a folder under
                                               out/recordings, or one segment's .tape.jsonl.gz) played again
                                               headless, each segment checked against its tape to the bit, a battle's
                                               rules and schedule with it; --log writes the camera log beside it as
                                               segment-NN.replay.jsonl, a line every tick or every n ticks.
                                               --same-path turns trek's stick by the look the recording's camera had,
                                               so he walks the recorded path under the camera as it is now, and holds
                                               a battle's rules and schedule to the tape. --record writes a new
                                               recording of the replay in a folder of its own under <folder>, as the
                                               runtime's --record would (with --same-path it keeps the looks it
                                               steered by, so it replays plainly along the same path)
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
        string? record = null;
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
                case "--record" when i + 1 < args.Length:
                    record = args[++i];
                    break;
                default:
                    return Fail(Usage);
            }
        }
        var tapes = Tapes(path, segment);
        if (tapes.Count == 0)
            return Fail($"{path} has no tapes{(segment is null ? "" : $" for segment {segment}")}.");
        var parted = false;
        foreach (var tape in tapes)
        {
            var name = Path.GetFileName(tape)[..^SessionTape.TapeSuffix.Length];
            var logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tape))!, name + ".replay.jsonl");
            using var writer = log ? new StreamWriter(logPath, append: false, new UTF8Encoding(false)) : null;
            using var recording = record is null ? null : SessionRecording.Start(record);
            var result = TapeReplay.Run(plugins, tape, writer, every, samePath: samePath, recording: recording);
            if (recording is not null)
                Console.WriteLine($"  recorded: {recording.Folder}");
            Console.WriteLine(result);
            if (log)
                Console.WriteLine($"  log: {logPath}");
            parted |= samePath ? result.PlayerOff > 0 || result.BattlePartedAt is not null : !result.Matched;
        }
        return parted ? 2 : 0;
    }

    /// <summary>A recording's tapes (a folder, or one tape), or only one segment's.</summary>
    internal static IReadOnlyList<string> Tapes(string path, int? segment)
    {
        IReadOnlyList<string> tapes = File.Exists(path) ? [path]
            : Directory.Exists(path) ? SessionTape.Segments(path)
            : throw new FileNotFoundException($"{path} is neither a recording's folder nor a tape.");
        return segment is { } only ? [.. tapes.Where(t => Path.GetFileName(t) == $"segment-{only:D2}{SessionTape.TapeSuffix}")] : tapes;
    }

}
