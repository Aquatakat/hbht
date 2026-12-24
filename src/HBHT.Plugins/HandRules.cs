using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of the hands an actor's record says (docs/formats/actors.md#hands): that each is a part of its model.</summary>
internal static class HandRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        // A scene that isn't there is a problem of its own.
        if (record is not ActorRecord { Hands: { } hands } actor || SceneJoints.For(set, actor.Scene) is not { } joints)
            yield break;
        foreach (var (name, hand, locator) in new[] { ("right", hands.Right, SceneHands.Right), ("left", hands.Left, SceneHands.Left) })
        {
            if (hand is null || SceneHands.For(actor, joints, locator) is not null)
                continue;
            var parts = joints.All.Values.Where(j => j.Transform != SceneJoints.Root).Select(j => j.Name).ToList();
            var are = parts.Count == 0 ? $"{actor.Scene} has no parts that move." : $"{actor.Scene}'s are {string.Join(", ", parts)}.";
            yield return ($"hands.{name}.joint", hand.Joint is { } joint ? $"The model has no part called {joint}. {are}" : $"This model's {name} hand can't be told, so say which part it is. {are}");
        }
    }
}
