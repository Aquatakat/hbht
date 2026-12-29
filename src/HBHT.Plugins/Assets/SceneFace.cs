using System.Numerics;
using System.Text.Json;

namespace HBHT.Plugins.Assets;

/// <summary>One of a model's shape keys.</summary>
/// <param name="Name">What its author called it. Meshes that have one of the same name have it together.</param>
/// <param name="Rest">How much of it there is where nothing says.</param>
/// <param name="Meshes">The nodes whose meshes have it, by their names, and which of theirs it is.</param>
public sealed record FaceShape(string Name, float Rest, IReadOnlyList<(string Node, int Index)> Meshes);

/// <summary>What a pose of a face does to a bone, over whatever else has it: a move and a turn in what it's under, and a size.</summary>
/// <param name="Node">The bone's node.</param>
public readonly record struct FaceBone(string Node, Vector3 Move, Quaternion Turn, Vector3 Size);

/// <summary>A pose of a face that its author made as an animation.</summary>
/// <param name="Shapes">The shape keys it has, by <see cref="SceneFace.Shapes"/>' order, and how much more of each.</param>
public sealed record FacePose(string Name, IReadOnlyList<FaceBone> Bones, IReadOnlyList<(int Shape, float More)> Shapes);

/// <summary>
/// The shape keys of a model of a mod's own, what its animations do with them, and the poses of its face (docs/formats/animation.md#shape-keys). The game's own models have none.
/// </summary>
public sealed class SceneFace
{
    private readonly Dictionary<RecordId, float[]?[]> _moved;
    private readonly float[] _rest;

    private SceneFace(IReadOnlyList<FaceShape> shapes, IReadOnlyList<FacePose> poses, Dictionary<RecordId, float[]?[]> moved) =>
        (Shapes, Poses, _moved, _rest) = (shapes, poses, moved, [.. shapes.Select(s => s.Rest)]);

    public IReadOnlyList<FaceShape> Shapes { get; }

    public IReadOnlyList<FacePose> Poses { get; }

    /// <summary>How much there is of each shape key at a key of an animation, or at rest for none.</summary>
    /// <param name="key">From 0, a tick each; past the last, the last.</param>
    public void At(RecordId? animation, int key, Span<float> into)
    {
        _rest.CopyTo(into);
        if (animation is not { } a || !_moved.TryGetValue(a, out var moved))
            return;
        for (var i = 0; i < moved.Length; i++)
        {
            if (moved[i] is { } keys)
                into[i] = keys[Math.Clamp(key, 0, keys.Length - 1)];
        }
    }

    /// <summary>Whether an animation moves any of them.</summary>
    public bool Moves(RecordId animation) => _moved.ContainsKey(animation);

    /// <summary>A scene's, or null for one with neither shape keys nor poses.</summary>
    public static SceneFace? Read(GlbReader file)
    {
        // Only what's made of an artist's file has any.
        if (OrdinaryModel.GeneratorOf(file.Root) != MovingModel.Generator || !file.Root.TryGetProperty("nodes", out var nodes))
            return null;
        var (names, rests, meshes) = (new List<string>(), new List<float>(), new List<List<(string, int)>>());
        var there = new HashSet<string>();
        foreach (var node in nodes.EnumerateArray())
        {
            var name = node.GetProperty("name").GetString()!;
            there.Add(name);
            if (!node.TryGetProperty("extras", out var extras) || !extras.TryGetProperty(ExtrasKeys.Shapes, out var its))
                continue;
            for (var i = 0; i < its.GetArrayLength(); i++)
            {
                var at = names.IndexOf(its[i].GetString()!);
                if (at < 0)
                {
                    at = names.Count;
                    names.Add(its[i].GetString()!);
                    rests.Add(extras.TryGetProperty(ExtrasKeys.ShapeRest, out var rest) ? rest[i].GetSingle() : 0);
                    meshes.Add([]);
                }
                meshes[at].Add((name, i));
            }
        }
        var poses = new List<FacePose>();
        if (file.Scene is { } scene && scene.TryGetProperty("extras", out var said) && said.ValueKind == JsonValueKind.Object && said.TryGetProperty(ExtrasKeys.FacePoses, out var made))
        {
            foreach (var pose in made.EnumerateObject())
            {
                var bones = new List<FaceBone>();
                foreach (var bone in pose.Value.GetProperty("bones").EnumerateObject())
                {
                    if (!there.Contains(bone.Name))
                        continue;
                    var v = bone.Value.EnumerateArray().Select(n => n.GetSingle()).ToArray();
                    bones.Add(new FaceBone(bone.Name, new Vector3(v[0], v[1], v[2]), Quaternion.Normalize(new Quaternion(v[3], v[4], v[5], v[6])), new Vector3(v[7], v[8], v[9])));
                }
                poses.Add(new FacePose(pose.Name, bones, [.. pose.Value.GetProperty("shapes").EnumerateObject().Select(s => (names.IndexOf(s.Name), s.Value.GetSingle())).Where(s => s.Item1 >= 0)]));
            }
        }
        if (names.Count == 0 && poses.Count == 0)
            return null;
        var moved = new Dictionary<RecordId, float[]?[]>();
        if (names.Count > 0 && file.Root.TryGetProperty("animations", out var animations))
        {
            foreach (var animation in animations.EnumerateArray())
            {
                if (GlbReader.AnimationOf(animation) is not { } id || !animation.GetProperty("extras").TryGetProperty(ExtrasKeys.Shapes, out var its))
                    continue;
                var by = new float[]?[names.Count];
                foreach (var shape in its.EnumerateObject())
                {
                    if (names.IndexOf(shape.Name) is >= 0 and var at)
                        by[at] = file.Floats(shape.Value.GetInt32());
                }
                moved[id] = by;
            }
        }
        return new SceneFace([.. names.Select((n, i) => new FaceShape(n, rests[i], meshes[i]))], poses, moved);
    }
}
