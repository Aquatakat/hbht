using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Audio;

/// <summary>A sample as an instrument plays it, with its loop.</summary>
/// <param name="Samples">16-bit mono PCM.</param>
/// <param name="Loop">Where it loops for ever; null if it plays once.</param>
public sealed record Instrument(short[] Samples, SampleLoop? Loop);

/// <summary>
/// A sequence ready to play: a <see cref="SequenceRecord"/> with its events and samples loaded.
/// </summary>
/// <param name="Stream">The event stream (docs/formats/audio.md).</param>
public sealed record Sequence(int Tracks, IReadOnlyList<Instrument> Instruments, byte[] Stream, int LoopPosition = 0)
{
    /// <summary>What's played in place of all that, for one that's a file of a mod's.</summary>
    public Recording? Recording { get; init; }

    /// <summary>Whether a pitch over 16 bits is played as it's written, and not wrapped round to a low one as the original's player does.</summary>
    public bool HighNotes { get; init; }

    /// <summary>A mod's file, ready to play.</summary>
    public static Sequence Of(Recording recording) => new(0, [], []) { Recording = recording };

    /// <summary>
    /// Loads <paramref name="id"/>'s record, its <c>.dcm</c> events and its instruments' WAVs, or the file that a mod has in their place.
    /// Samples several sequences share are read once per <paramref name="samples"/> cache.
    /// </summary>
    public static Sequence Load(PluginSet plugins, RecordId id, Dictionary<RecordId, short[]>? samples = null)
    {
        var record = plugins.Get<SequenceRecord>(id);
        if (plugins.FindRecording(id) is { } file)
            return Of(new Recording(RecordingFile.Read(file), record.Recording));
        var events = plugins.FindAsset(id, "dcm") ?? throw new FileNotFoundException($"{id} has no .dcm asset.");
        samples ??= [];
        var instruments = (record.Instruments ?? []).Select(i =>
        {
            if (!samples.TryGetValue(i.Sample, out var pcm))
            {
                var wav = plugins.FindAsset(i.Sample, "wav") ?? throw new FileNotFoundException($"{i.Sample} has no .wav asset.");
                samples[i.Sample] = pcm = Wav.Decode(File.ReadAllBytes(wav));
            }
            return new Instrument(pcm, i.Loop);
        }).ToList();
        return new Sequence(record.Tracks, instruments, File.ReadAllBytes(events), record.LoopPosition) { HighNotes = record.HighNotes };
    }
}
