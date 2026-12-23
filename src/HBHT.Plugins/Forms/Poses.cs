using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Which poses someone can be found in (<see cref="NpcObject.Pose"/>, docs/systems/wanderers.md#a-pose).</summary>
public static class Poses
{
    /// <summary>The requests that someone's model has an animation for from standing, in the records' order, or null for someone who has no model to know them by.</summary>
    public static IReadOnlyList<RecordId>? For(PluginSet plugins, RecordId entity) =>
        plugins.TryGet<DbRecord>(entity)?.Body is { } body && plugins.TryGet<ActorRecord>(body.Actor) is { } actor
            ? [.. plugins.IdsOf(RecordTypes.Request).Where(r => actor.StateFor(Requests.Number(r)) is not null).OrderBy(r => r, PluginCatalog.InOrder)] : null;
}
