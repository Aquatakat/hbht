using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>How someone of a shot's cast is on a tick, for <see cref="ShotModel.Move"/>.</summary>
/// <param name="Animation">The animation their scene is posed by, or null for as it stands.</param>
/// <param name="Key">Which of its keys, from 0.</param>
/// <param name="Head">The move their head makes over that, in their scene's space, where they look at something.</param>
/// <param name="First">The move that the first of their eyes makes after that, and <paramref name="Second"/> the second.</param>
/// <param name="Fingers">How their fingers are on what they hold, over that, or null for as it has them.</param>
public readonly record struct ShotModelPose(Vector3 Place, float Turn, RecordId? Animation, int Key, Matrix4x4? Head = null, Matrix4x4? First = null, Matrix4x4? Second = null, IReadOnlyList<GripLayer>? Fingers = null);

/// <summary>
/// A composed shot written out for an artist's program to move its camera in (docs/systems/cinematics.md#a-move-from-blender): the place as it's drawn, the cast as they move, and the camera as it goes now, 60 keys a
/// second, all under an empty called by the shot's ID, where the shot's coordinates start. <see cref="CameraMoveReader"/> takes the camera alone back out of what's saved.
/// </summary>
/// <remarks>It holds the game's models and textures, so it's for the author's own machine, and never goes in a mod.</remarks>
public sealed class ShotModel
{
    /// <summary>What it signs its files with.</summary>
    public const string Generator = "hbht shot to film";

    /// <summary>What the camera is called, the empty that says which way is up, and what everything that's drawn begins with, by which the game's models are known wherever they come back.</summary>
    public const string Camera = "shot camera", Up = "up", Mesh = "hbht shot ", Animation = "shot move";

    private readonly GlbParts _glb = new(Generator);
    private readonly PluginSet _plugins;
    private readonly JsonArray _nodes;
    private readonly int _place, _cast;
    private readonly Dictionary<string, Source> _sources = [];
    private readonly Dictionary<string, int> _images = [];
    private readonly JsonObject _animation = new() { ["name"] = Animation, ["channels"] = new JsonArray(), ["samplers"] = new JsonArray() };
    private int? _times;

    public ShotModel(PluginSet plugins, RecordId shot)
    {
        _plugins = plugins;
        _nodes = _glb.List("nodes");
        Add(new JsonObject { ["name"] = shot.ToString() }, null);
        Add(new JsonObject { ["name"] = Up, ["translation"] = GlbParts.Json(Vector3.UnitY) }, 0);
        _place = Add(new JsonObject { ["name"] = "place" }, 0);
        _cast = Add(new JsonObject { ["name"] = "cast" }, 0);
    }

    private int Add(JsonObject node, int? under)
    {
        _nodes.Add(node);
        if (under is { } parent)
        {
            if (_nodes[parent]!["children"] is not JsonArray children)
                _nodes[parent]!["children"] = children = [];
            children.Add(_nodes.Count - 1);
        }
        return _nodes.Count - 1;
    }

    /// <summary>Puts a scene in the place, as it stands or as an animation begins.</summary>
    public void Put(string name, SceneFile scene, Vector3 at, Quaternion turn, Vector3 scale, RecordId? animation = null)
    {
        var source = Of(scene);
        var under = Add(new JsonObject { ["name"] = name, ["translation"] = GlbParts.Json(at), ["rotation"] = GlbParts.Json(turn), ["scale"] = GlbParts.Json(scale) }, _place);
        foreach (var (node, mesh) in source.Drawn)
        {
            if (Pose(source.Asset.Skeleton.At(node, animation, 0)) is { } pose)
                Add(Node(name, pose, mesh), under);
        }
    }

    /// <summary>Puts one of the cast in, as they go through the shot, from its first picture on, tick 1, a pose a tick.</summary>
    /// <param name="root">The transform whose place is held still, as an actor's root is, or null for none.</param>
    /// <param name="head">A head of a scene of its own, with the locator it's on, or null for one that's of a piece.</param>
    /// <param name="parts">The nodes that their head is, which <see cref="ShotModelPose.Head"/> moves with all that's under them.</param>
    /// <param name="eyes">The nodes that are their eyes, one or two.</param>
    public void Move(string name, SceneFile scene, float scale, int? root, IReadOnlyList<ShotModelPose> poses, (SceneFile Scene, int Locator)? head = null, IReadOnlyList<string>? parts = null, IReadOnlyList<string>? eyes = null)
    {
        var source = Of(scene);
        var skeleton = source.Asset.Skeleton;
        var (held, pivot) = root is { } r ? (skeleton.Find(SceneNames.Transform(r)), source.Asset.Clips(r).Pivot) : (-1, default);
        var body = poses.Select(p => new GltfPose(p.Place, Quaternion.CreateFromAxisAngle(Vector3.UnitY, p.Turn), new Vector3(scale))).ToList();
        var under = Add(new JsonObject { ["name"] = name }, _cast);
        Keep(under, body);
        var turned = (parts ?? []).Select(skeleton.Find).Where(n => n >= 0).ToHashSet();
        var looking = (eyes ?? []).Select(skeleton.Find).ToList();
        foreach (var (node, mesh) in source.Drawn)
        {
            var (isHead, eye) = (IsHead(node), EyeOf(node));
            Part(mesh, p => Looking(Turned(skeleton.At(node, p.Animation, p.Key, p.Animation is null ? -1 : held, pivot, p.Fingers), p, isHead), p, eye));
        }
        if (head is var (on, locator) && skeleton.HasLocator(locator))
        {
            var its = Of(on);
            foreach (var (node, mesh) in its.Drawn)
            {
                var at = its.Asset.Skeleton.At(node, null, 0);
                var isHead = IsHead(skeleton.Find(SceneNames.Locator(locator)));
                Part(mesh, p => at * Turned(skeleton.Locator(locator, p.Animation, p.Key, p.Animation is null ? -1 : held, pivot)!.Value, p, isHead));
            }
        }

        bool IsHead(int node)
        {
            while (node >= 0 && !turned.Contains(node))
                node = skeleton.ParentOf(node);
            return node >= 0;
        }

        int EyeOf(int node)
        {
            while (node >= 0 && !looking.Contains(node))
                node = skeleton.ParentOf(node);
            return node < 0 ? -1 : looking.IndexOf(node);
        }

        static Matrix4x4 Looking(Matrix4x4 at, ShotModelPose pose, int eye) => (eye switch { 0 => pose.First, 1 => pose.Second, _ => null }) is { } move ? at * move : at;

        static Matrix4x4 Turned(Matrix4x4 at, ShotModelPose pose, bool isHead) => isHead && pose.Head is { } move ? at * move : at;

        void Part(int mesh, Func<ShotModelPose, Matrix4x4> at)
        {
            // What an animation has at no size at all is as small as can be told apart from it.
            var last = GltfPose.None with { Scale = new Vector3(1e-4f) };
            var parts = poses.Select(p => last = Pose(at(p)) ?? last with { Scale = new Vector3(1e-4f) }).ToList();
            Keep(Add(Node(name, parts[0], mesh), under), parts);
        }
    }

    private static JsonObject Node(string name, GltfPose pose, int mesh) =>
        new() { ["name"] = $"{name} part", ["translation"] = GlbParts.Json(pose.Place), ["rotation"] = GlbParts.Json(pose.Rotation), ["scale"] = GlbParts.Json(pose.Scale), ["mesh"] = mesh };

    private static GltfPose? Pose(Matrix4x4 at) => Matrix4x4.Decompose(at, out var scale, out var turn, out var place) && float.IsFinite(turn.W) ? new GltfPose(place, turn, scale) : null;

    /// <summary>Has a node go through its poses, or stand where they're all one.</summary>
    private void Keep(int node, IReadOnlyList<GltfPose> poses)
    {
        var (its, first) = (_nodes[node]!.AsObject(), poses[0]);
        (its["translation"], its["rotation"], its["scale"]) = (GlbParts.Json(first.Place), GlbParts.Json(first.Rotation), GlbParts.Json(first.Scale));
        if (poses.Any(p => Vector3.Distance(p.Place, first.Place) > 1e-5f))
            Channel(GlbReader.Translation, GlbParts.Floats([.. poses.Select(p => p.Place)]), 3);
        if (poses.Any(p => MathF.Abs(Quaternion.Dot(p.Rotation, first.Rotation)) < 1 - 1e-7f))
            Channel(GlbReader.Rotation, GlbParts.Floats([.. poses.Select(p => p.Rotation)]), 4);
        if (poses.Any(p => Vector3.Distance(p.Scale, first.Scale) > 1e-4f))
            Channel(GlbReader.Scale, GlbParts.Floats([.. poses.Select(p => p.Scale)]), 3);

        void Channel(string path, float[] values, int width) => GlbParts.AddChannel(_animation, node, path, _times ??= _glb.Add(Enumerable.Range(1, poses.Count).Select(t => t / (float)SceneNames.AnimationSamplesPerSecond).ToArray(), 1, bounded: true), _glb.Add(values, width));
    }

    /// <summary>The whole of it, with the shot's camera.</summary>
    /// <param name="camera">What it has on each of the shot's pictures.</param>
    /// <param name="first">The tick of the first of them.</param>
    public byte[] Bytes(IReadOnlyList<CameraSample> camera, int first)
    {
        var at = _nodes.Count;
        var move = CameraMove.AddCamera(_glb, Camera, camera, first);
        _nodes[0]!["children"]!.AsArray().Add(at);
        // All one animation, as Blender only plays the first of several.
        var (channels, samplers) = (_animation["channels"]!.AsArray(), _animation["samplers"]!.AsArray());
        foreach (var channel in move["channels"]!.AsArray())
        {
            var its = channel!.DeepClone();
            its["sampler"] = samplers.Count;
            samplers.Add(move["samplers"]![(int)channel["sampler"]!]!.DeepClone());
            channels.Add(its);
        }
        _glb.List("animations").Add(_animation);
        var used = (_glb.Root["materials"] as JsonArray ?? []).SelectMany(m => (m!["extensions"] as JsonObject)?.Select(e => e.Key) ?? []).Concat((_glb.Root["extensionsUsed"] as JsonArray ?? []).Select(e => (string)e!)).Distinct().ToList();
        if (used.Count > 0)
            _glb.Root["extensionsUsed"] = new JsonArray([.. used.Select(e => (JsonNode)e)]);
        _glb.Root["scene"] = 0;
        _glb.Root["scenes"] = new JsonArray(new JsonObject { ["name"] = "Scene", ["nodes"] = new JsonArray(0) });
        return _glb.Bytes();
    }

    // ---- What's drawn ------------------------------------------------------------------------------------------------------

    /// <summary>A scene's file that's been read, with its meshes that are drawn as they're numbered here.</summary>
    private sealed record Source(SceneAsset Asset, IReadOnlyList<(int Node, int Mesh)> Drawn);

    private Source Of(SceneFile scene)
    {
        if (_sources.TryGetValue(scene.Path, out var known))
            return known;
        var bytes = scene.Read();
        var (root, bin) = OrdinaryModel.Open(bytes);
        var (meshes, views, accessors, materials, textures) = (new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, int>());
        var drawn = new List<(int, int)>();
        foreach (var (node, i) in (root["nodes"] as JsonArray ?? []).Select((n, i) => (n!, i)))
        {
            if (OrdinaryModel.Whole(node["mesh"]) is { } mesh)
                drawn.Add((i, Once(meshes, mesh, Mesh_)));
        }
        return _sources[scene.Path] = new Source(SceneAsset.Parse(bytes), drawn);

        static int Once(Dictionary<int, int> done, int from, Func<int, int> copy) => done.TryGetValue(from, out var to) ? to : done[from] = copy(from);

        int Put(string list, JsonObject what)
        {
            var into = _glb.List(list);
            into.Add(what);
            return into.Count - 1;
        }

        JsonObject From(string list, int i) => root[list]![i]!.DeepClone().AsObject();

        int Mesh_(int i)
        {
            var mesh = From("meshes", i);
            foreach (var primitive in mesh["primitives"]!.AsArray().Select(p => p!.AsObject()))
            {
                primitive.Remove("targets");
                primitive.Remove("extras");
                var attributes = primitive["attributes"]!.AsObject();
                foreach (var name in attributes.Select(a => a.Key).ToList())
                {
                    if (name.StartsWith("JOINTS", StringComparison.Ordinal) || name.StartsWith("WEIGHTS", StringComparison.Ordinal) || name.StartsWith('_'))
                        attributes.Remove(name);
                    else
                        attributes[name] = Once(accessors, OrdinaryModel.Whole(attributes[name])!.Value, Accessor);
                }
                if (OrdinaryModel.Whole(primitive["indices"]) is { } indices)
                    primitive["indices"] = Once(accessors, indices, Accessor);
                if (OrdinaryModel.Whole(primitive["material"]) is { } material)
                    primitive["material"] = Once(materials, material, Material);
            }
            return Put("meshes", new JsonObject { ["name"] = $"{Mesh}{scene.Scene.Key}", ["primitives"] = mesh["primitives"]!.DeepClone() });
        }

        int Accessor(int i)
        {
            var accessor = From("accessors", i);
            if (OrdinaryModel.Whole(accessor["bufferView"]) is { } view)
                accessor["bufferView"] = Once(views, view, View);
            return Put("accessors", accessor);
        }

        int View(int i)
        {
            var view = From("bufferViews", i);
            var at = _glb.AddView(bin.AsSpan(OrdinaryModel.Whole(view["byteOffset"]) ?? 0, OrdinaryModel.Whole(view["byteLength"])!.Value));
            if (view["byteStride"] is { } stride)
                _glb.List("bufferViews")[at]!["byteStride"] = stride.DeepClone();
            return at;
        }

        int Material(int i)
        {
            var material = From("materials", i);
            material.Remove("extras");
            Textures(material);
            return Put("materials", material);
        }

        void Textures(JsonObject of)
        {
            foreach (var (name, value) in of.ToList())
            {
                if (value is not JsonObject inner)
                    continue;
                if (name.EndsWith("Texture", StringComparison.Ordinal) && OrdinaryModel.Whole(inner["index"]) is { } texture)
                    inner["index"] = Once(textures, texture, Texture);
                Textures(inner);
            }
        }

        int Texture(int i)
        {
            var texture = From("textures", i);
            if (OrdinaryModel.Whole(texture["sampler"]) is { } sampler)
                texture["sampler"] = Put("samplers", From("samplers", sampler));
            if (OrdinaryModel.Whole(texture["source"]) is { } image)
                texture["source"] = Image(image);
            return Put("textures", texture);
        }

        int Image(int i)
        {
            var image = From("images", i);
            var name = (string?)image["name"];
            // The game's have one name wherever they are, and a mod's may be anything.
            var key = SceneNames.TryImage(name ?? "", out _) ? name! : $"{scene.Path} {i}";
            if (_images.TryGetValue(key, out var there))
                return there;
            var view = root["bufferViews"]![OrdinaryModel.Whole(image["bufferView"])!.Value]!;
            var picture = _plugins.ReplacedTextures.For(name) is { } file ? File.ReadAllBytes(file) : bin.AsSpan(OrdinaryModel.Whole(view["byteOffset"]) ?? 0, OrdinaryModel.Whole(view["byteLength"])!.Value).ToArray();
            return _images[key] = Put("images", new JsonObject { ["name"] = name, ["mimeType"] = image["mimeType"]?.DeepClone() ?? "image/png", ["bufferView"] = _glb.AddView(picture) });
        }
    }
}
