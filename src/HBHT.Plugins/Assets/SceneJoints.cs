using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json;

namespace HBHT.Plugins.Assets;

/// <summary>One of a scene's transforms as an artist sees it: a joint, which stands where it turns.</summary>
/// <param name="Transform">Its number in the scene.</param>
/// <param name="Parent">The transform it's under, or null for one at the top.</param>
/// <param name="Node">Its node in the scene's glTF.</param>
/// <param name="Pivot">What it turns about, in the coordinates of what it draws.</param>
/// <param name="Place">Where its pivot is at rest, from its parent's pivot. The turn and the size at rest are the node's own.</param>
public sealed record SceneJoint(int Transform, int? Parent, int Node, Vector3 Pivot, Vector3 Place, Quaternion Rotation, Vector3 Scale)
{
    /// <summary>The node's translation that has the joint at <paramref name="place"/>, turned and sized so, given its parent's pivot.</summary>
    public Vector3 Translation(Vector3 place, Quaternion rotation, Vector3 scale, Vector3 parentPivot) =>
        place + parentPivot - Vector3.Transform(Pivot * scale, rotation);

    /// <summary>The other way: where the joint is with its node translated so.</summary>
    public Vector3 PlaceAt(Vector3 translation, Quaternion rotation, Vector3 scale, Vector3 parentPivot) =>
        translation + Vector3.Transform(Pivot * scale, rotation) - parentPivot;
}

/// <summary>
/// The transforms of an importer's scene as joints (docs/formats/animation.md#a-mods-animations). In the glTF a transform's node has its pivot folded into its translation, and what it draws is in
/// the whole model's coordinates, so nearly every node stands at the model's feet: nothing to turn a limb by. As joints they stand at the shoulder and the knee, and an animation told by them fits any
/// scene with the same ones, whatever its proportions.
/// </summary>
public sealed class SceneJoints
{
    /// <summary>The transform that moves the body it's drawn on, in every actor of the game's.</summary>
    public const int Root = 2;

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), SceneJoints> Known = [];

    private SceneJoints(IReadOnlyDictionary<int, SceneJoint> all) => All = all;

    /// <summary>The joints by their transform's number, in its order.</summary>
    public IReadOnlyDictionary<int, SceneJoint> All { get; }

    /// <summary>Whether the scene has a hand to hold something in: locator 0, where weapons and a script's <c>actor.hold</c> put it. Most townsfolk have none.</summary>
    public bool HasHand { get; private init; }

    /// <summary>The pivot of what a joint is under, zero for one at the top.</summary>
    public Vector3 ParentPivot(SceneJoint joint) => joint.Parent is { } parent ? All[parent].Pivot : Vector3.Zero;

    /// <summary>A scene's, read once for a file, or null where no plugin has it or it can't be read. One the importer didn't write has none.</summary>
    public static SceneJoints? For(PluginSet plugins, RecordId scene)
    {
        if (plugins.FindAsset(scene, "glb") is not { } path)
            return null;
        try
        {
            var file = new FileInfo(path);
            var key = (path, file.Length, file.LastWriteTimeUtc);
            if (Known.TryGetValue(key, out var known))
                return known;
            using var glb = GlbReader.Parse(OrdinaryModel.ReadFile(path));
            return Known[key] = Read(glb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    public static SceneJoints Read(GlbReader file)
    {
        var joints = new SortedDictionary<int, SceneJoint>();
        if (OrdinaryModel.IsOrdinary(file.Root) || !file.Root.TryGetProperty("nodes", out var nodes))
            return new SceneJoints(joints);
        var parents = new Dictionary<int, int>();
        var transforms = new Dictionary<int, int>();
        var hasHand = false;
        for (var i = 0; i < nodes.GetArrayLength(); i++)
        {
            if (nodes[i].TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                    parents[child.GetInt32()] = i;
            }
            hasHand |= nodes[i].TryGetProperty("name", out var named) && named.GetString() == SceneNames.Locator(0);
            // A billboard's other nodes are of its transform too, by names of their own.
            if (nodes[i].TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object && extras.TryGetProperty(ExtrasKeys.Transform, out var t)
                && nodes[i].TryGetProperty("name", out var name) && name.GetString() == SceneNames.Transform(t.GetInt32()))
                transforms[i] = t.GetInt32();
        }
        var pivots = SceneExtras.Read(file).Pivots;
        foreach (var (node, t) in transforms)
        {
            int? parent = parents.TryGetValue(node, out var p) && transforms.TryGetValue(p, out var of) ? of : null;
            var rest = GlbReader.Rest(nodes[node]);
            var joint = new SceneJoint(t, parent, node, pivots.GetValueOrDefault(t), Vector3.Zero, rest.Rotation, rest.Scale);
            joints[t] = joint with { Place = joint.PlaceAt(rest.Translation, rest.Rotation, rest.Scale, parent is { } under ? pivots.GetValueOrDefault(under) : Vector3.Zero) };
        }
        return new SceneJoints(joints) { HasHand = hasHand };
    }
}
