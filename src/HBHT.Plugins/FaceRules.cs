using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of what an actor's record says of its face (docs/formats/actors.md#expressions): that its model has the shape keys and the poses that its expressions are made of.</summary>
internal static class FaceRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        // A scene that isn't there is a problem of its own.
        if (record is not ActorRecord { Expressions: { } expressions } actor || SceneJoints.For(set, actor.Scene) is not { } joints)
            yield break;
        var (shapes, poses) = (joints.Face?.Shapes.Select(s => s.Name).ToList() ?? [], joints.Face?.Poses.Select(p => p.Name).ToList() ?? []);
        foreach (var made in expressions)
        {
            var at = $"expressions[{made.Expression}]";
            foreach (var (shape, weight) in made.Shapes ?? new Dictionary<string, float>())
            {
                if (!shapes.Contains(shape))
                    yield return ($"{at}.shapes.{shape}", $"The model has no shape key called {shape}. {Has("shape keys", shapes)}");
                else if (!float.IsFinite(weight))
                    yield return ($"{at}.shapes.{shape}", "How much of a shape key is a number, 1 for all of it.");
            }
            if (made.Pose is { } pose && !poses.Contains(pose))
                yield return ($"{at}.pose", $"The model has no pose of its face called {pose}. {Has("poses", poses)}");
        }

        string Has(string what, List<string> names) => names.Count == 0 ? $"{actor.Scene} has no {what}." : $"{actor.Scene}'s are {string.Join(", ", names)}.";
    }
}
