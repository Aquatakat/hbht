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
/// <param name="Bone">What it's called by the author of a model of a mod's own, whose numbers are only the order its bones came in. Null in the game's.</param>
public sealed record SceneJoint(int Transform, int? Parent, int Node, Vector3 Pivot, Vector3 Place, Quaternion Rotation, Vector3 Scale, string? Bone = null)
{
    /// <summary>What an artist knows it by.</summary>
    public string Name => Bone ?? SceneNames.Transform(Transform);

    /// <summary>The node's translation that has the joint at <paramref name="place"/>, turned and sized so, given its parent's pivot.</summary>
    public Vector3 Translation(Vector3 place, Quaternion rotation, Vector3 scale, Vector3 parentPivot) =>
        place + parentPivot - Vector3.Transform(Pivot * scale, rotation);

    /// <summary>The other way: where the joint is with its node translated so.</summary>
    public Vector3 PlaceAt(Vector3 translation, Quaternion rotation, Vector3 scale, Vector3 parentPivot) =>
        translation + Vector3.Transform(Pivot * scale, rotation) - parentPivot;
}

/// <summary>
/// The transforms of an importer's scene, or of a model of a mod's own that moves, as joints (docs/formats/animation.md#a-mods-animations). In the glTF a transform's node has its pivot folded into its translation, and what it draws is in
/// the whole model's coordinates, so nearly every node stands at the model's feet: nothing to turn a limb by. As joints they stand at the shoulder and the knee, and an animation told by them fits any
/// scene with the same ones, whatever its proportions.
/// </summary>
public sealed class SceneJoints
{
    /// <summary>The transform that moves the body it's drawn on, in every actor of the game's.</summary>
    public const int Root = 2;

    private static readonly ConcurrentDictionary<(string Path, long Size, DateTime Written), SceneJoints> Known = [];

    private readonly Dictionary<string, SceneJoint> _byBone = [];

    private SceneJoints(IReadOnlyDictionary<int, SceneJoint> all)
    {
        All = all;
        foreach (var joint in all.Values.Where(j => j.Bone is not null))
            _byBone.TryAdd(joint.Bone!, joint);
    }

    /// <summary>The joints by their transform's number, in its order.</summary>
    public IReadOnlyDictionary<int, SceneJoint> All { get; }

    /// <summary>Where the scene marks its hands (locators 0 and 1), and where they can be told to be without (<see cref="Hands"/>).</summary>
    public SceneHands Hands { get; private init; } = SceneHands.None;

    /// <summary>Its shape keys and the poses of its face, or null for one with none. Read here, it hasn't what mods' animations do with them (<see cref="SceneAsset.Face"/>).</summary>
    public SceneFace? Face { get; private init; }

    private SceneHead.Finder? _finder;

    /// <summary>The head that's found in it (docs/formats/actors.md#heads), or null for one with none. An actor's is <see cref="SceneHead.For"/>.</summary>
    public SceneHead? Head { get; private init; }

    /// <summary>The middle of all it draws, at rest.</summary>
    internal Vector3 Middle => _finder?.Middle ?? Vector3.Zero;

    /// <summary>The head that some of its parts are, by their author's word.</summary>
    internal SceneHead? HeadOf(IReadOnlyList<int> parts) => _finder?.Of(parts);

    /// <summary>The pivot of what a joint is under, zero for one at the top.</summary>
    public Vector3 ParentPivot(SceneJoint joint) => joint.Parent is { } parent ? All[parent].Pivot : Vector3.Zero;

    /// <summary>Whether it's a model of a mod's own, whose joints are known by what their author called them.</summary>
    public bool HasBones => _byBone.Count > 0;

    /// <summary>The joint that a bone of the author's is, or null for none.</summary>
    public SceneJoint? Find(string bone) => _byBone.GetValueOrDefault(bone);

    /// <summary>The joint that an artist knows by a name (<see cref="SceneJoint.Name"/>), or null for none.</summary>
    public SceneJoint? Named(string name) => Find(name) ?? All.Values.FirstOrDefault(j => j.Name == name);

    /// <summary>A scene's, read once for a file, or null where no plugin has it or it can't be read. A mod's still model has none.</summary>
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
        if (OrdinaryModel.GeneratorOf(file.Root) == OrdinaryModel.Generator || !file.Root.TryGetProperty("nodes", out var nodes))
            return new SceneJoints(joints);
        var parents = new Dictionary<int, int>();
        var transforms = new Dictionary<int, int>();
        var bones = new Dictionary<int, string?>();
        for (var i = 0; i < nodes.GetArrayLength(); i++)
        {
            if (nodes[i].TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                    parents[child.GetInt32()] = i;
            }
            // A billboard's other nodes are of its transform too, by names of their own.
            if (nodes[i].TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object && extras.TryGetProperty(ExtrasKeys.Transform, out var t)
                && nodes[i].TryGetProperty("name", out var name) && name.GetString() == SceneNames.Transform(t.GetInt32()))
            {
                transforms[i] = t.GetInt32();
                bones[i] = extras.TryGetProperty(ExtrasKeys.Bone, out var bone) ? bone.GetString() : null;
            }
        }
        var pivots = SceneExtras.Read(file).Pivots;
        foreach (var (node, t) in transforms)
        {
            int? parent = parents.TryGetValue(node, out var p) && transforms.TryGetValue(p, out var of) ? of : null;
            var rest = GlbReader.Rest(nodes[node]);
            var joint = new SceneJoint(t, parent, node, pivots.GetValueOrDefault(t), Vector3.Zero, rest.Rotation, rest.Scale, bones[node]);
            joints[t] = joint with { Place = joint.PlaceAt(rest.Translation, rest.Rotation, rest.Scale, parent is { } under ? pivots.GetValueOrDefault(under) : Vector3.Zero) };
        }
        var hands = SceneHands.Read(file, joints, parents);
        var finder = new SceneHead.Finder(file, joints, parents, hands);
        // A model of a mod's own has it by its bone's name, the first of them where several say so.
        var head = joints.Values.Where(j => j.Bone is { } bone && ModelWords.Places(bone, isEmpty: false).Contains(ModelWords.Head)).Select(j => j.Transform).Take(1).ToList();
        return new SceneJoints(joints) { Hands = hands, Face = SceneFace.Read(file), _finder = finder, Head = finder.Of(head.Count > 0 ? head : finder.Find()) };
    }
}
