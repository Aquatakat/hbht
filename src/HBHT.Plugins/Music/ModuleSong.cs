using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Music;

/// <summary>A module as a sequence of the game's own kind.</summary>
/// <param name="Stream">Its notes, a <c>.dcm</c>.</param>
/// <param name="Samples">Those of its own, which none of the game's is.</param>
/// <param name="HighNotes">Whether it has notes so high that the original's player would play them low.</param>
/// <param name="Says">What was made of it, a sentence each.</param>
public sealed record ReadSong(byte[] Stream, int Tracks, IReadOnlyList<SequenceInstrument> Instruments, int LoopPosition, bool HighNotes, IReadOnlyList<(RecordId Id, short[] Pcm)> Samples, IReadOnlyList<string> Says);

/// <summary>Makes a sequence of a tracker's module (docs/systems/audio.md#music-from-a-tracker). A sample that's the game's is named and not kept, so that a mod never has it.</summary>
public static class ModuleSong
{
    /// <summary>The highest rate the original's player keeps, over which it wraps round to a low one.</summary>
    public const int MostKept = 0xFFFF;

    /// <param name="plugins">What has the game's samples.</param>
    /// <param name="id">The sequence it's to be, for which its own samples are named.</param>
    /// <param name="mod">The mod they go in.</param>
    public static ReadSong Read(byte[] file, PluginSet plugins, RecordId id, string mod)
    {
        var module = XmFile.Read(file);
        var played = XmPlayer.Play(module);
        var says = new List<string>();

        // A track that never sounds is only bytes.
        var heard = Enumerable.Range(0, played.Song.Tracks).Where(t => played.Song.Ticks.Any(tick => tick[t].Note)).ToArray();
        if (heard.Length == 0)
            throw new InvalidDataException("It has no notes that play a sample, so there's nothing to be heard in it.");
        var song = played.Song with { Tracks = heard.Length, Ticks = [.. played.Song.Ticks.Select(tick => heard.Select(t => tick[t]).ToArray())] };
        var (stream, loop) = SequenceStream.Write(song);

        var games = new GameSamples(plugins);
        var own = new List<(RecordId Id, short[] Pcm)>();
        var instruments = played.Samples.Select(p =>
        {
            var (pcm, start, end) = Unrolled(p.Sample);
            var sample = games.Find(p.Sample, pcm);
            if (sample is null)
            {
                sample = own.Find(s => s.Pcm.AsSpan().SequenceEqual(pcm)) is { Pcm: not null } same ? same.Id : Name(p, own.Count);
                if (own.TrueForAll(s => s.Id != sample))
                    own.Add((sample.Value, pcm));
            }
            return new SequenceInstrument(sample.Value, p.Sample.Loop == XmLoop.None ? null : new SampleLoop(start, end));
        }).ToList();

        var seconds = Seconds(song);
        says.Add($"It's {(int)seconds / 60}:{(int)seconds % 60:00} long, on {heard.Length} tracks, and plays {instruments.Select(i => i.Sample).Distinct().Count() - own.Count} of the game's samples and {own.Count} of its own.");
        if (song.LoopTick > 0 && Seconds(song, song.LoopTick) is var to)
            says.Add($"Where it's played over and over, it goes back to {(int)to / 60}:{to % 60:00.0}, and not to its beginning.");
        if (played.Samples.Where((p, i) => GameSamples.IsNamed(p.Sample) && instruments[i].Sample.Namespace != RecordId.BaseNamespace).Select(p => p.Sample.Name).Distinct().ToList() is { Count: > 0 } changed)
            says.Add($"{string.Join(", ", changed)} {(changed.Count == 1 ? "isn't" : "aren't")} as the game has {(changed.Count == 1 ? "it" : "them")}, so what you made of {(changed.Count == 1 ? "it" : "them")} is in the mod. That's still the game's own recording: don't give the mod to others with it.");
        if (played.LeftOut.Count > 0)
            says.Add($"These effects of its aren't played: {string.Join(", ", played.LeftOut)}.");
        var highest = song.Ticks.Max(tick => tick.Max(t => t.Volume > 0 ? t.Hz : 0));
        if (highest >= SequenceStream.MostHz)
            says.Add("Some of its notes are higher than the game can play, and stop at the highest it can.");
        return new ReadSong(stream, heard.Length, instruments, loop, highest > MostKept, own, says);

        RecordId Name(PlayedSample p, int n)
        {
            // By the sample's name, or the instrument's, and a number where there's neither or it's taken.
            var called = new[] { p.Sample.Name, p.Instrument.Name }.Select(name => Editing.ModSession.IdFor(name.Split('/')[^1])).FirstOrDefault(name => name.Length > 0) ?? $"{n + 1}";
            for (var again = 1; ; again++)
                if (RecordId.Parse($"{mod}:{RecordTypes.Sample}/{Prefix(id)}{called}{(again == 1 ? "" : $"_{again}")}") is var sample && own.TrueForAll(s => s.Id != sample))
                    return sample;
        }
    }

    /// <summary>What the samples of a sequence's own are called from.</summary>
    public static string Prefix(RecordId sequence) => $"{sequence.Key.Replace('/', '_').ToLowerInvariant()}_";

    // The player goes round a loop one way, so one that goes there and back is written out as both.
    private static (short[] Pcm, int Start, int End) Unrolled(XmSample its)
    {
        if (its.Loop != XmLoop.PingPong)
            return (its.Pcm, its.LoopStart, its.LoopEnd);
        var back = its.Pcm[its.LoopStart..its.LoopEnd];
        Array.Reverse(back);
        return ([.. its.Pcm.AsSpan(0, its.LoopEnd), .. back], its.LoopStart, its.LoopEnd + back.Length);
    }

    /// <summary>How long it is up to a tick, as the player times it, in whole milliseconds a tick.</summary>
    private static double Seconds(SongTicks song, int? end = null)
    {
        var (ms, by) = (0, 20);
        for (var i = 0; i < (end ?? song.Ticks.Count); i++)
        {
            if (song.Tempos.TryGetValue(i, out var tempo))
                by = 2500 / tempo;
            ms += by;
        }
        return ms / 1000.0;
    }

    /// <summary>The game's samples, to know one by its name in a module and by its sound.</summary>
    private sealed class GameSamples(PluginSet plugins)
    {
        private readonly Dictionary<RecordId, short[]?> _read = [];
        private IReadOnlyList<RecordId>? _all;

        public RecordId? Find(XmSample sample, short[] pcm)
        {
            if (IsNamed(sample) && RecordId.Parse(sample.Name) is var named && Read(named) is { } same && Is(sample, pcm, same))
                return named;
            _all ??= [.. plugins.Assets().Select(a => a.Id).Where(a => a.Type == RecordTypes.Sample && a.Namespace == RecordId.BaseNamespace).Distinct()];
            foreach (var id in _all)
                if (Read(id) is { } its && Is(sample, pcm, its))
                    return id;
            return null;
        }

        /// <summary>Whether a sample's called what one of the game's is as it's written out.</summary>
        public static bool IsNamed(XmSample sample) => RecordId.TryParse(sample.Name, out var id) && id.Type == RecordTypes.Sample && id.Namespace == RecordId.BaseNamespace;

        // A tracker may cut off what's after a loop, which is never heard.
        private static bool Is(XmSample sample, short[] pcm, short[] its) =>
            pcm.Length > 0 && (its.AsSpan().SequenceEqual(pcm) || sample.Loop == XmLoop.Forward && pcm.Length >= sample.LoopEnd && its.AsSpan().StartsWith(pcm));

        private short[]? Read(RecordId id) =>
            _read.TryGetValue(id, out var its) ? its : _read[id] = plugins.FindAsset(id, "wav") is { } file ? Wav.Decode(File.ReadAllBytes(file)) : null;
    }

    /// <summary>One of the sequences that's notes, written as a module. One that's a recording, or that has no notes, is an <see cref="InvalidDataException"/>.</summary>
    public static WrittenModule Write(PluginSet plugins, RecordId id, string name)
    {
        var record = plugins.Get<SequenceRecord>(id);
        if (plugins.FindRecording(id) is not null || plugins.FindAsset(id, "dcm") is not { } notes)
            throw new InvalidDataException($"{id} is a recording, which has no notes to write.");
        var samples = (record.Instruments ?? []).Select(i => new ModuleSample(i.Sample.ToString(),
            Wav.Decode(File.ReadAllBytes(plugins.FindAsset(i.Sample, "wav") ?? throw new InvalidDataException($"{i.Sample} has no .wav."))), i.Loop?.Start, i.Loop?.End)).ToList();
        return SequenceModule.Make(name, SequenceStream.Read(File.ReadAllBytes(notes), record.Tracks, record.LoopPosition), samples);
    }
}
