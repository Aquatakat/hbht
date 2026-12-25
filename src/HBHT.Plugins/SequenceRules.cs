using System.Globalization;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of a sequence that's a mod's own (docs/systems/audio.md#a-mods-own-sounds): that there's something to play, and that how it's played fits its file.</summary>
internal static class SequenceRules
{
    /// <summary>The loudest a recording may be made, which is 12 dB over the game's own.</summary>
    public const double MostVolume = 2;

    // One that goes round quicker than this is a tone, and a mistake.
    private const double ShortestLoop = 0.05;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        if (record is not SequenceRecord sequence)
            yield break;
        var file = set.FindRecording(sequence.Id);
        if (sequence.Recording is not { } its)
        {
            // A copy of one of the game's has its tracks and none of its notes.
            if (file is null && !set.IsLeftOut(sequence.Id) && (sequence.Tracks == 0 || sequence.Id.Namespace != RecordId.BaseNamespace && set.FindAsset(sequence.Id, "dcm") is null))
                yield return ("", $"There's nothing for it to play: {Wanted(sequence.Id)}.");
            yield break;
        }
        if (file is null && !set.IsLeftOut(sequence.Id))
            yield return ("recording", $"There's no file for it: {Wanted(sequence.Id)}.");
        if (its.Volume is not (> 0 and <= MostVolume))
            yield return ("recording.volume", string.Create(CultureInfo.InvariantCulture, $"A volume is over 0 and at most {MostVolume}, and 1 is as loud as the game's own."));
        if (its.Loudness is { } loudness && loudness is not (>= -70 and <= 20))
            yield return ("recording.loudness", "It's how loud the file is, in LUFS, which is a number below 0 and not under −70. Leave it out, or bring the file in again to have it measured.");
        if (its.Loop is not { } loop)
            yield break;
        if (loop.Start < 0 || loop.End <= loop.Start)
            yield return ("recording.loop", "A loop goes back from its end to its start, which is before it.");
        else if (file is not null && AssetCheck.Recording(file) is { } sound)
        {
            if (loop.End > sound.Frames)
                yield return ("recording.loop.end", string.Create(CultureInfo.InvariantCulture, $"The file is only {sound.Frames:0} samples long, so it never comes to {loop.End:0}."));
            else if ((loop.End - loop.Start) / (double)sound.Rate < ShortestLoop)
                yield return ("recording.loop", "What it goes round is over too soon to be heard as anything but a buzz. A loop is in samples of the file, not seconds.");
        }
    }

    private static string Wanted(RecordId id) => $"put it at assets/{id.Namespace}/sequence/{id.Key}.ogg, or .wav, or bring it in with the editor or mod bring";
}
