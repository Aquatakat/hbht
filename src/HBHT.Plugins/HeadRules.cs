using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of how an actor's record says it looks (docs/formats/actors.md#heads): that its head is made of parts of its model, and that it goes some way.</summary>
internal static class HeadRules
{
    // More than this and a face is past the shoulder, or on its side.
    private const float MostTurn = 120, MostNod = 80, MostEye = 60;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        if (record is not ActorRecord { Look: { } look } actor)
            yield break;
        foreach (var (name, value, most) in new[] { ("turn", look.Turn, MostTurn), ("nod", look.Nod, MostNod), ("tilt", look.Tilt, MostNod) })
        {
            if (value is < 0 || value > most)
                yield return ($"look.{name}", $"A head goes from 0 to {most} degrees this way.");
        }
        foreach (var (name, value) in new[] { ("eyesTurn", look.EyesTurn), ("eyesNod", look.EyesNod) })
        {
            if (value is < 0 or > MostEye)
                yield return ($"look.{name}", $"An eye goes from 0 to {MostEye} degrees this way.");
        }
        if (look.Eyes?.Count > SceneHead.MostEyes)
            yield return ("look.eyes", $"No more than {SceneHead.MostEyes} eyes go where someone looks. Make the rest go with those, in the model.");
        // A scene that isn't there is a problem of its own.
        if (SceneJoints.For(set, actor.Scene) is not { } joints)
            yield break;
        foreach (var (at, part) in (look.Head ?? []).Select((p, i) => ($"look.head[{i}]", p)).Concat((look.Eyes ?? []).Select((p, i) => ($"look.eyes[{i}]", p))))
        {
            if (joints.Named(part) is not null)
                continue;
            var parts = joints.All.Values.Where(j => j.Transform != SceneJoints.Root).Select(j => j.Name).ToList();
            yield return (at, $"The model has no part called {part}. {(parts.Count == 0 ? $"{actor.Scene} has no parts that move." : $"{actor.Scene}'s are {string.Join(", ", parts)}.")}");
        }
    }

    /// <summary>Whether an entity's model is there, and has no head that can be told.</summary>
    public static bool HasNone(PluginSet plugins, RecordId entity) =>
        plugins.TryGet<DbRecord>(entity)?.Body is { } body && plugins.TryGet<ActorRecord>(body.Actor) is { } actor && plugins.FindAsset(actor.Scene, "glb") is not null && SceneHead.For(plugins, actor) is null;

    /// <summary>Whether an entity's model is there with a head, and has no eyes that turn.</summary>
    public static bool HasNoEyes(PluginSet plugins, RecordId entity) =>
        plugins.TryGet<DbRecord>(entity)?.Body is { } body && plugins.TryGet<ActorRecord>(body.Actor) is { } actor && SceneHead.For(plugins, actor) is { Eyes.Count: 0 };
}
