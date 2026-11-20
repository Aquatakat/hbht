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
                                               a recording made with the runtime's --record (a folder under
                                               Documents\HBHT\Recordings, or one segment's .tape.jsonl.gz) played again
                                               headless, each segment checked against its tape to the bit; --log writes
                                               the camera log beside it as segment-NN.replay.jsonl, a line every tick or
                                               every n ticks
        """;

    public static int Run(PluginSet plugins, string[] args)
    {
        if (args.Length == 0)
            return Fail(Usage);
        var path = args[0];
        int? segment = null;
        var log = false;
        var every = 1;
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
                default:
                    return Fail(Usage);
            }
        }
        IReadOnlyList<string> tapes = File.Exists(path) ? [path]
            : Directory.Exists(path) ? SessionTape.Segments(path)
            : throw new FileNotFoundException($"{path} is neither a recording's folder nor a tape.");
        if (segment is { } only)
            tapes = [.. tapes.Where(t => Path.GetFileName(t) == $"segment-{only:D2}{SessionTape.TapeSuffix}")];
        if (tapes.Count == 0)
            return Fail($"{path} has no tapes{(segment is null ? "" : $" for segment {segment}")}.");
        var parted = false;
        foreach (var tape in tapes)
        {
            var name = Path.GetFileName(tape)[..^SessionTape.TapeSuffix.Length];
            var logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tape))!, name + ".replay.jsonl");
            using var writer = log ? new StreamWriter(logPath, append: false, new UTF8Encoding(false)) : null;
            var result = TapeReplay.Run(plugins, tape, writer, every);
            Console.WriteLine(result);
            if (log)
                Console.WriteLine($"  log: {logPath}");
            parted |= !result.Matched;
        }
        return parted ? 2 : 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
