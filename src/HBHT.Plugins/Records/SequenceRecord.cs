namespace HBHT.Plugins.Records;

/// <summary>
/// A piece of music or a sound effect. The game's (<c>aidyn:sequence/0xHHHH</c>, a Borg12) are rows of events over
/// its tracks, which play its instruments. The events are the asset <c>sequence/0xHHHH.dcm</c>, in
/// the original's encoding (docs/formats/audio.md#in-the-base-plugin); docs/formats/audio.md has it. A mod's own is a recorded file,
/// <c>sequence/horn.ogg</c> or <c>.wav</c>, with <paramref name="Recording"/> for how it's played (docs/systems/audio.md#a-mods-own-sounds).
/// </summary>
/// <param name="Tracks">How many tracks each row has an event for.</param>
/// <param name="Instruments">The samples its tracks play.</param>
/// <param name="LoopPosition">Where in the events a looping play starts again, in bytes. Whether it loops is up to whatever plays it.</param>
/// <param name="HighNotes">Whether notes over 65,535 Hz are played as high as they're written. The original's player keeps 16 bits of a pitch, so without this they wrap round and play low, as the game's own do.</param>
/// <param name="Recording">How a recorded file is played, in place of the tracks. The game's own have none.</param>
/// <param name="Label">What tools call it. The game never reads it.</param>
public sealed record SequenceRecord(
    RecordId Id,
    int Tracks = 0,
    IReadOnlyList<SequenceInstrument>? Instruments = null,
    [property: KeepZero] int LoopPosition = 0,
    bool HighNotes = false,
    SequenceRecording? Recording = null,
    string? Label = null);

/// <summary>How a recorded file, a WAV or an OGG Vorbis, is played wherever its sequence is.</summary>
/// <param name="Volume">How loud it is beside the game's own, 1 being as loud as those are. It's as every volume is: at a half it's a quarter as strong.</param>
/// <param name="Loudness">How loud the file itself is, in LUFS, measured as it was brought in, which is how it comes to be as loud as the game's own. Left out, it hasn't been measured, and is played as though it were as loud as most music is made.</param>
/// <param name="Loop">
/// What it goes round, in samples of the file, when what plays it plays it over and over: from its beginning to <c>end</c>, then from <c>start</c> to <c>end</c>. Left out, it goes round all of it.
/// </param>
/// <param name="Music">Whether it's a piece of music, which is played a little louder than a sound is, and is offered with the music.</param>
public sealed record SequenceRecording([property: KeepZero] double Volume, double? Loudness = null, SampleLoop? Loop = null, bool Music = false)
{
    /// <summary>How a file is played that no record says anything of, as one that's only put in place of one of the game's.</summary>
    public static SequenceRecording Plain { get; } = new(1);
}

/// <summary>A sample a sequence plays, and its loop.</summary>
/// <param name="Sample">An <c>aidyn:sample/…</c>, a mono WAV asset.</param>
/// <param name="Loop">Null if it plays once.</param>
public sealed record SequenceInstrument([property: RefersTo(RecordTypes.Sample)] RecordId Sample, SampleLoop? Loop = null);

/// <summary>
/// Where a sample or a recording loops, in samples: on reaching <paramref name="End"/> it goes back to
/// <paramref name="Start"/>, for ever, until the note stops.
/// </summary>
/// <param name="Start">The sample where the loop starts again.</param>
/// <param name="End">The sample where it goes back to <paramref name="Start"/>.</param>
public sealed record SampleLoop([property: KeepZero] int Start, [property: KeepZero] int End);
