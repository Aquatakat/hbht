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
                             [--battle-camera [<style>,]Name=value,...] [--log-as <name>]
                                               a recording made with the runtime's --record (a folder under
                                               out/recordings, or one segment's .tape.jsonl.gz) played again
                                               headless, each segment checked against its tape to the bit, a battle's
                                               rules and schedule with it; --log writes the camera log beside it as
                                               segment-NN.replay.jsonl (--log-as: .<name>.jsonl), a line every tick or
                                               every n ticks. --same-path turns trek's stick by the look the recording's
                                               camera had, so he walks the recorded path under the camera as it is now,
                                               or with --trek-camera's style and numbers; --battle-camera plays the
                                               battles by other numbers, where --same-path holds only their rules and
                                               schedule to the tape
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
                case "--log-as" when i + 1 < args.Length:
                    (log, logAs) = (true, args[++i]);
                    break;
                case "--trek-camera" when i + 1 < args.Length:
                    var spec = args[++i];
                    var comma = spec.IndexOf(',');
                    var style = Enum.Parse<HBHT.Core.Cameras.CameraStyle>(comma < 0 ? spec : spec[..comma], ignoreCase: true);
                    var numbers = comma < 0 ? null : spec[(comma + 1)..];
                    var trekFirst = retune;
                    retune = settings => (trekFirst?.Invoke(settings) ?? settings) with
                    {
                        TrekCamera = style,
                        TrekTuning = numbers is null ? settings.TrekTuning : (settings.TrekTuning ?? HBHT.Core.Cameras.TrekCameraTuning.Default).Parse(numbers),
                    };
                    break;
                case "--battle-camera" when i + 1 < args.Length:
                    // As the runtime's: a style first, if any, then the numbers by name.
                    var battleSpec = args[++i];
                    var battleComma = battleSpec.IndexOf(',');
                    var battleHead = battleComma < 0 ? battleSpec : battleSpec[..battleComma];
                    HBHT.Core.Cameras.CameraStyle? battleStyle = battleHead.Contains('=') ? null : Enum.Parse<HBHT.Core.Cameras.CameraStyle>(battleHead, ignoreCase: true);
                    var battleNumbers = battleStyle is null ? battleSpec : battleComma < 0 ? "" : battleSpec[(battleComma + 1)..];
                    var battleFirst = retune;
                    retune = settings =>
                    {
                        var played = battleFirst?.Invoke(settings) ?? settings;
                        return played with
                        {
                            Camera = battleStyle ?? played.Camera,
                            CameraTuning = (played.CameraTuning ?? HBHT.Core.Combat.CameraTuning.Default).Parse(battleNumbers),
                        };
                    };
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
            var logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tape))!, name + $".{logAs}.jsonl");
            using var writer = log ? new StreamWriter(logPath, append: false, new UTF8Encoding(false)) : null;
            var result = TapeReplay.Run(plugins, tape, writer, every, retune: retune, samePath: samePath);
            Console.WriteLine(result);
            if (log)
                Console.WriteLine($"  log: {logPath}");
            parted |= samePath ? result.PlayerOff > 0 || result.BattlePartedAt is not null : !result.Matched;
        }
        return parted ? 2 : 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
