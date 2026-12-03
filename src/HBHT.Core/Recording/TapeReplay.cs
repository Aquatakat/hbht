using System.Numerics;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Recording;

/// <summary>
/// How a replay of a segment went: how many of the tape's ticks it played, and where it first parted from the tape, if it did: the tick,
/// the tape's check and the replay's, and how many ticks were off and by how much at most. A replay that never parts played what the
/// player saw, to the bit.
/// </summary>
/// <param name="SamePath">
/// The replay was of the same path under another camera, where only the player is held to the tape, and a battle's rules and schedule
/// (<see cref="BattlePartedAt"/>).
/// </param>
/// <param name="PlayerOff">The furthest the player was from the tape's, any tick.</param>
/// <param name="BattleTicks">How many ticks of battles were checked against the tape's (<see cref="TapeBattle"/>).</param>
/// <param name="BattlePartedAt">The tick a battle first parted from the tape's, if one did.</param>
/// <param name="BattleParted">How it parted there: by its rules or its schedule (<see cref="TapeBattle.Parts"/>).</param>
public sealed record TapeReplayResult(int Segment, long Played, long OnTape, long? PartedAt, TapeCheck? Expected, TapeCheck? Actual,
    long TicksOff, float MostOff, HostEnd End, IReadOnlyList<string> Problems, bool SamePath = false, float PlayerOff = 0,
    long BattleTicks = 0, long? BattlePartedAt = null, string? BattleParted = null)
{
    /// <summary>Whether the replay was the tape's throughout: the mode, the player and the camera every tick, and every battle's rules and schedule.</summary>
    public bool Matched => PartedAt is null && BattlePartedAt is null;

    public override string ToString()
    {
        var head = $"segment {Segment}: {Played} of {OnTape} ticks played";
        if (End != HostEnd.None)
            head += $", ended ({End})";
        if (SamePath)
            head += PlayerOff > 0 ? $"; the same path, but the player was off the tape's by {PlayerOff} at most" : "; the player walked the tape's path throughout";
        else
            head += PartedAt is { } at ? $"; parted at tick {at}: tape {Expected}, replay {Actual}; {TicksOff} ticks off, by {MostOff} at most"
                : BattlePartedAt is null ? "; matched the tape throughout" : "; the camera matched the tape throughout";
        if (BattlePartedAt is { } battleAt)
            head += $"; a battle parted from the tape's at tick {battleAt}: {BattleParted}";
        else if (BattleTicks > 0)
            head += $"; {BattleTicks} ticks of battle kept the tape's rules and schedule";
        return Problems.Count == 0 ? head : head + "\n  " + string.Join("\n  ", Problems.Take(20))
            + (Problems.Count > 20 ? $"\n  … and {Problems.Count - 20} more" : "");
    }
}

/// <summary>
/// Plays a segment of a recording again headless (docs/systems/cameras.md, the camera recordings): its start loaded, its session made as
/// the runtime made it, and each tick fed what the runtime's was (<see cref="PlaythroughHost.ReplayTape"/>), checked against the tape
/// after it. Optionally writes the camera log (<see cref="CameraLog"/>) as it goes, as often as asked, with the player's notes in it.
/// </summary>
public static class TapeReplay
{
    /// <param name="tapePath">The segment's tape, <c>segment-NN.tape.jsonl.gz</c>, with its start beside it.</param>
    /// <param name="log">Where to write the camera log, if anywhere.</param>
    /// <param name="logEvery">Ticks between its lines: 1 for every tick.</param>
    /// <param name="visit">Called after each tick with the host, for a measure of one's own.</param>
    /// <param name="retune">What's made of the tape's settings before they're played by: another camera's numbers, to compare.</param>
    /// <param name="samePath">
    /// Trek's stick turned by the look the tape's camera had, so under another camera he walks the path he walked: then only the player
    /// is checked against the tape, the camera being what's compared.
    /// </param>
    public static TapeReplayResult Run(PluginSet plugins, string tapePath, TextWriter? log = null, int logEvery = 1,
        Action<PlaythroughHost, TapeTick>? visit = null, Func<SessionSettings, SessionSettings>? retune = null, bool samePath = false, SessionRecording? recording = null)
    {
        var (header, ticks) = SessionTape.Read(tapePath);
        var folder = Path.GetDirectoryName(Path.GetFullPath(tapePath))!;
        var save = SaveFile.Read(SessionTape.File(folder, header.Segment, SessionTape.StartSuffix), plugins);
        var game = GameState.Load(plugins, save);
        var saves = CopySaves(header.SavesFolder);
        try
        {
            var host = PlaythroughHost.ReplayTape(game, header, saves, retune, samePath, header.SearchesTaped ? SessionTape.Searches(tapePath) : null, recording);
            var playerOff = 0f;
            var camera = new CameraLog();
            if (log is not null)
                host.TapeNoted += (tick, e) => log.WriteLine($"{{\"note\":{{\"t\":{tick},\"text\":{System.Text.Json.JsonSerializer.Serialize(e.Text)}}}}}");
            long played = 0, onTape = 0, off = 0, battleTicks = 0;
            long? partedAt = null, battlePartedAt = null;
            string? battleParted = null;
            TapeCheck? expected = null, actual = null;
            var most = 0f;
            foreach (var tick in ticks)
            {
                onTape++;
                if (host.End != HostEnd.None)
                    continue;
                if (host.StepTape(tick) is null)
                    continue;
                played++;
                var check = TapeCheck.Of(host.Session);
                playerOff = MathF.Max(playerOff, Vector3.Distance(check.Player, tick.Check.Player));
                var distance = check.Distance(tick.Check);
                if (check.Mode != tick.Check.Mode || distance > 0)
                {
                    off++;
                    most = MathF.Max(most, check.Mode != tick.Check.Mode ? float.PositiveInfinity : distance);
                    if (partedAt is null)
                        (partedAt, expected, actual) = (tick.Tick, tick.Check, check);
                }
                if (tick.Battle is { } taped && TapeBattle.Of(host.Session) is { } battle)
                {
                    battleTicks++;
                    if (battlePartedAt is null && battle.Parts(taped) is { } how)
                        (battlePartedAt, battleParted) = (tick.Tick, how);
                }
                camera.Observe(host.Session, tick.Reads.Count > 0 ? tick.Reads[^1] : null);
                if (log is not null && tick.Tick % logEvery == 0)
                    log.WriteLine(camera.Write(host.Session, header.Segment, tick.Tick));
                visit?.Invoke(host, tick);
            }
            return new TapeReplayResult(header.Segment, played, onTape, partedAt, expected, actual, off, most, host.End, [.. host.TapeProblems],
                samePath, playerOff, battleTicks, battlePartedAt, battleParted);
        }
        finally
        {
            if (saves is not null)
                Directory.Delete(saves, recursive: true);
        }
    }

    /// <summary>A copy of the folder the menus listed saves from, so the replay's lists are the same and its saves land in the copy.</summary>
    private static string? CopySaves(string? from)
    {
        var to = Path.Combine(Path.GetTempPath(), "hbht-replay-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(to);
        if (from is not null && Directory.Exists(from))
        {
            foreach (var file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
        return to;
    }
}
