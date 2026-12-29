using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>What a sound's page does to it (docs/systems/editor.md#a-sound): how loud a mod's file is played, what it goes round, and whether a song's highest notes play as they're written.</summary>
public static class SoundEdits
{
    /// <summary>Has a sound be so loud beside the game's own, kept to what can be.</summary>
    public static SessionChange SetVolume(ModSession session, RecordId id, double volume)
    {
        volume = Math.Round(Math.Clamp(volume, 0.05, SequenceRules.MostVolume), 2);
        return Change(session, id, string.Create(CultureInfo.InvariantCulture, $"Play {Name(session, id)} at {volume:0.##} of its loudness"), r => r["volume"] = volume);
    }

    /// <summary>Has a sound go round from one sample of its file to another, or with null, round all of it.</summary>
    public static SessionChange SetLoop(ModSession session, RecordId id, SampleLoop? loop) =>
        Change(session, id, loop is null ? $"Have {Name(session, id)} go round all of it" : $"Have {Name(session, id)} go round a part of it", r =>
        {
            if (loop is null)
                r.Remove("loop");
            else
                r["loop"] = new JsonObject { ["start"] = loop.Start, ["end"] = loop.End };
        });

    /// <summary>Has a song's notes over 65,535 Hz play as high as they're written, or low, as the original plays its own (docs/systems/audio.md#music-from-a-tracker).</summary>
    public static SessionChange SetHighNotes(ModSession session, RecordId id, bool areHigh) =>
        session.Edit($"Play the high notes of {Name(session, id)} {(areHigh ? "as written" : "low, as the original does")}", mod => mod.Change(id, record =>
        {
            if (areHigh)
                record["highNotes"] = true;
            else
                record.Remove("highNotes");
        }));

    private static string Name(ModSession session, RecordId id) => RecordNames.Of(session.Catalog, id);

    private static SessionChange Change(ModSession session, RecordId id, string what, Action<JsonObject> change) => session.Edit(what, mod => mod.Change(id, record =>
    {
        if (record["recording"] is not JsonObject recording)
            record["recording"] = recording = new JsonObject { ["volume"] = SequenceRecording.Plain.Volume };
        change(recording);
    }));
}
