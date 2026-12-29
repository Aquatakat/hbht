using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of an actor that has another in its place (docs/formats/actors.md#one-in-place-of-another): that there's one in the end.</summary>
internal static class ReplacedRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        // One that no plugin has, or that isn't an actor, is a problem of its own.
        if (record is ActorRecord { ReplacedBy: { Type: RecordTypes.Actor } by } actor && set.ActorAsWritten(by) is not null && set.InPlaceOf(actor) is null)
            yield return ("replacedBy", by == actor.Id ? "It can't be in its own place." : $"{by} has another in its place in turn, and that comes round to where it began, so there's none to draw.");
    }
}
