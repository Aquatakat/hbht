using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Assets;

/// <summary>What an animation does to one part of a node, by keys at times in seconds.</summary>
internal sealed record GltfChannel(int Node, string Path, float[] Times, float[] Values, string Interpolation);

/// <summary>Where a node is in what it's under.</summary>
internal readonly record struct GltfPose(Vector3 Place, Quaternion Rotation, Vector3 Scale)
{
    public static GltfPose None { get; } = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Place);

    /// <summary>One thing's place in another's, in the other's own: a size that isn't the same every way, turned, is no size and turn at all.</summary>
    public GltfPose In(GltfPose parent) => parent == None ? this
        : Matrix4x4.Decompose(Matrix * parent.Matrix, out var scale, out var rotation, out var place) ? new GltfPose(place, rotation, scale)
        : throw new InvalidDataException("Something between its parts is stretched more one way than another, or to nothing. In Blender, take out what you put between them, or apply its scale.");
}

/// <summary>How the nodes of an artist's glTF stand and move, at any time of any of its animations, for <see cref="AnimationReader"/> and <see cref="MovingModel"/>.</summary>
internal sealed class GltfMotion
{
    private const int DeepestNode = 200;
    private readonly JsonObject root;
    private readonly byte[] bin;
    private readonly List<string> notes;
    private readonly bool hasShapes;
    private readonly Dictionary<int, int> _parents = [];

    /// <param name="notes">Where what an animation has that's left out is said.</param>
    /// <param name="hasShapes">Whether shape keys are moved too (<see cref="Weight"/>), rather than left out.</param>
    public GltfMotion(JsonObject root, byte[] bin, List<string> notes, bool hasShapes = false)
    {
        (this.root, this.bin, this.notes, this.hasShapes) = (root, bin, notes, hasShapes);
        Nodes = root["nodes"] as JsonArray ?? [];
        for (var i = 0; i < Nodes.Count; i++)
        {
            foreach (var child in Nodes[i]!["children"] as JsonArray ?? [])
                _parents[OrdinaryModel.Whole(child)!.Value] = i;
        }
        for (var i = 0; i < Nodes.Count; i++)
        {
            if (Above(i).Take(DeepestNode + 1).Count() > DeepestNode)
                throw new InvalidDataException("Its objects are inside each other in a way that never ends. Export it again.");
        }
    }

    public JsonArray Nodes { get; }

    /// <summary>What's played, by node and what of it.</summary>
    public Dictionary<int, Dictionary<string, GltfChannel>> Channels { get; private set; } = [];

    public string Name(int node) => (string?)Nodes[node]!["name"] ?? "";

    public int? Parent(int node) => _parents.TryGetValue(node, out var parent) ? parent : null;

    /// <summary>What a node is under, nearest first.</summary>
    public IEnumerable<int> Above(int node)
    {
        for (var at = node; _parents.TryGetValue(at, out var parent); at = parent)
            yield return parent;
    }

    /// <summary>Has <see cref="At"/> play these animations together, or none.</summary>
    public void Play(IEnumerable<JsonObject> animations)
    {
        Channels = [];
        foreach (var animation in animations)
            ReadChannels(animation);
    }

    private void ReadChannels(JsonObject animation)
    {
        foreach (var channel in animation["channels"]!.AsArray())
        {
            var target = channel!["target"]!;
            if (OrdinaryModel.Whole(target["node"]) is not { } node)
                continue;
            var path = (string)target["path"]!;
            if (path == Weights && hasShapes)
            {
                if (ShapesOf(node).Count is > 0 and var shapes)
                    (Channels.TryGetValue(node, out var its) ? its : Channels[node] = [])[path] = Channel(animation, channel, shapes);
                continue;
            }
            if (path is not (GlbReader.Translation or GlbReader.Rotation or GlbReader.Scale))
            {
                notes.Add("Its shape keys are left out: only parts move.");
                continue;
            }
            if (!Channels.TryGetValue(node, out var of))
                Channels[node] = of = [];
            of[path] = Channel(animation, channel, path == GlbReader.Rotation ? 4 : 3);
        }
    }

    /// <summary>One of an animation's channels, whatever it's of, with so many numbers to a key.</summary>
    public GltfChannel Channel(JsonObject animation, JsonNode channel, int width)
    {
        var sampler = animation["samplers"]![OrdinaryModel.Whole(channel["sampler"])!.Value]!;
        var interpolation = (string?)sampler["interpolation"] ?? "LINEAR";
        var (times, values) = (Floats(OrdinaryModel.Whole(sampler["input"])!.Value, 1), Floats(OrdinaryModel.Whole(sampler["output"])!.Value, (string?)channel["target"]!["path"] == Weights ? 1 : width));
        if (times.Length == 0 || values.Length != times.Length * width * (interpolation == "CUBICSPLINE" ? 3 : 1))
            throw new FormatException();
        for (var i = 1; i < times.Length; i++)
        {
            if (times[i] <= times[i - 1])
                throw new FormatException();
        }
        return new GltfChannel(OrdinaryModel.Whole(channel["target"]!["node"]) ?? -1, (string)channel["target"]!["path"]!, times, values, interpolation);
    }

    // ---- Shape keys ---------------------------------------------------------------------------------------------------

    /// <summary>A channel's path that drives a mesh's shape keys, all of them at once.</summary>
    public const string Weights = "weights";

    private readonly Dictionary<int, IReadOnlyList<(string Name, float Still)>> _shapes = [];

    /// <summary>The shape keys of what a node draws, in their order, and how much of each there is where nothing moves it. None for a node without.</summary>
    public IReadOnlyList<(string Name, float Still)> ShapesOf(int node)
    {
        if (_shapes.TryGetValue(node, out var known))
            return known;
        var mesh = OrdinaryModel.Whole(Nodes[node]!["mesh"]) is { } m ? root["meshes"]![m]! : null;
        var count = (mesh?["primitives"] as JsonArray ?? []).Select(p => (p!["targets"] as JsonArray)?.Count ?? 0).DefaultIfEmpty(0).Max();
        var (names, rest) = (mesh?["extras"]?["targetNames"] as JsonArray, (Nodes[node]!["weights"] ?? mesh?["weights"]) as JsonArray);
        return _shapes[node] = [.. Enumerable.Range(0, count).Select(i => (
            names?.Count > i && (string?)names[i] is { Length: > 0 } name ? name : string.Create(CultureInfo.InvariantCulture, $"shape {i + 1}"),
            rest?.Count > i ? (float)double.Parse(rest[i]!.ToJsonString(), CultureInfo.InvariantCulture) : 0))];
    }

    /// <summary>How much there is of one of a node's shape keys at a time.</summary>
    public float Weight(int node, int shape, float time) =>
        Channels.TryGetValue(node, out var channels) && channels.TryGetValue(Weights, out var channel) ? Sample(channel, ShapesOf(node).Count, time)[shape] : ShapesOf(node)[shape].Still;

    /// <summary>What a channel of one number has at a time.</summary>
    public static float Value(GltfChannel channel, float time) => Sample(channel, 1, time)[0];

    private float[] Floats(int index, int width)
    {
        var accessor = root["accessors"]![index]!.AsObject();
        if (OrdinaryModel.Whole(accessor["componentType"]) != 5126 || accessor["sparse"] is not null || accessor["bufferView"] is null || (string?)accessor["type"] != width switch { 1 => "SCALAR", 3 => "VEC3", _ => "VEC4" })
            throw new InvalidDataException("Its keyframes have been made smaller in a way the game doesn't read. Use the file as Blender exported it.");
        var view = root["bufferViews"]![OrdinaryModel.Whole(accessor["bufferView"])!.Value]!;
        var at = (OrdinaryModel.Whole(view["byteOffset"]) ?? 0) + (OrdinaryModel.Whole(accessor["byteOffset"]) ?? 0);
        var stride = OrdinaryModel.Whole(view["byteStride"]) ?? 4 * width;
        var count = OrdinaryModel.Whole(accessor["count"])!.Value;
        if (count < 0 || at < 0 || stride < 4 * width || count > 0 && (long)at + (long)(count - 1) * stride + 4 * width > bin.Length)
            throw new FormatException();
        var values = new float[count * width];
        for (var i = 0; i < count; i++)
        {
            for (var c = 0; c < width; c++)
                values[i * width + c] = BinaryPrimitives.ReadSingleLittleEndian(bin.AsSpan(at + i * stride + 4 * c));
        }
        return values.All(float.IsFinite) ? values : throw new InvalidDataException("Some of its keyframes aren't numbers. Export it again.");
    }

    // ---- At a time ---------------------------------------------------------------------------------------------------

    private readonly Dictionary<int, GltfPose> _still = [];

    public GltfPose At(int node, float time)
    {
        if (!_still.TryGetValue(node, out var pose))
            _still[node] = pose = Stands(Nodes[node]!.AsObject());
        if (!Channels.TryGetValue(node, out var channels))
            return pose;
        if (channels.TryGetValue(GlbReader.Translation, out var place))
            pose = pose with { Place = Vector(Sample(place, 3, time)) };
        if (channels.TryGetValue(GlbReader.Rotation, out var rotation))
            pose = pose with { Rotation = Turn(Sample(rotation, 4, time)) };
        if (channels.TryGetValue(GlbReader.Scale, out var scale))
            pose = pose with { Scale = Vector(Sample(scale, 3, time)) };
        return pose;
    }

    public static GltfPose Stands(JsonObject node)
    {
        if (Numbers("matrix", 16) is { } m)
        {
            return Matrix4x4.Decompose(new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]), out var s, out var r, out var t)
                ? new GltfPose(t, r, s) : throw new FormatException();
        }
        return new GltfPose(Numbers(GlbReader.Translation, 3) is { } place ? Vector(place) : Vector3.Zero, Numbers(GlbReader.Rotation, 4) is { } turn ? Turn(turn) : Quaternion.Identity,
            Numbers(GlbReader.Scale, 3) is { } scale ? Vector(scale) : Vector3.One);

        float[]? Numbers(string name, int count) => node[name] is not JsonArray values ? null
            : values.Select(v => (float)double.Parse(v!.ToJsonString(), CultureInfo.InvariantCulture)).ToArray() is var f && f.Length == count && f.All(float.IsFinite) ? f : throw new FormatException();
    }

    private static Vector3 Vector(float[] v) => new(v[0], v[1], v[2]);

    private static Quaternion Turn(float[] v) => new Quaternion(v[0], v[1], v[2], v[3]) is var q && q.LengthSquared() > 1e-8f ? Quaternion.Normalize(q) : throw new FormatException();

    /// <summary>A channel's value at a time, held before its first key and after its last, by glTF's three ways between keys.</summary>
    private static float[] Sample(GltfChannel channel, int width, float time)
    {
        var (times, values) = (channel.Times, channel.Values);
        var isCubic = channel.Interpolation == "CUBICSPLINE";
        float[] Key(int key, int part = 1) => values.AsSpan(isCubic ? (key * 3 + part) * width : key * width, width).ToArray();
        // A tick that's a hair off a key's time, by its rounding, is that key's.
        var next = Array.FindIndex(times, t => t > time + 1e-4f);
        if (next < 0)
            return Key(times.Length - 1);
        if (next == 0)
            return Key(0);
        var (from, to) = (times[next - 1], times[next]);
        var u = Math.Clamp((time - from) / (to - from), 0, 1);
        var (a, b) = (Key(next - 1), Key(next));
        if (channel.Interpolation == "STEP")
            return a;
        if (isCubic)
        {
            var (outOf, into, span, u2, u3) = (Key(next - 1, 2), Key(next, 0), to - from, u * u, u * u * u);
            return [.. Enumerable.Range(0, width).Select(c => (2 * u3 - 3 * u2 + 1) * a[c] + (u3 - 2 * u2 + u) * span * outOf[c] + (3 * u2 - 2 * u3) * b[c] + (u3 - u2) * span * into[c])];
        }
        if (width == 4 && channel.Path != Weights)
        {
            var q = Quaternion.Slerp(Turn(a), Turn(b), u);
            return [q.X, q.Y, q.Z, q.W];
        }
        return [.. Enumerable.Range(0, width).Select(c => a[c] + (b[c] - a[c]) * u)];
    }
}
