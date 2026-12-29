using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>One of a moving model's animations.</summary>
/// <param name="Name">What its author called it, or null for one that was made here for want of it.</param>
/// <param name="Key">What it's called after the model's name: <c>walk</c>.</param>
/// <param name="For">The requests that it plays for, by number, and by ID for one of a mod's.</param>
/// <param name="Clip">Its file (<see cref="ModClip"/>).</param>
/// <param name="Repeats">Whether it goes on for as long as it's asked for, as a walk does.</param>
/// <param name="Lands">For an attack, when its blow lands, as a share of its length, or null where that can't be told.</param>
/// <param name="Steps">For a walk or a run, where in it a foot comes down, as shares of its length, or null where that can't be told.</param>
public sealed record ModelClip(string? Name, string Key, IReadOnlyList<RecordId> For, byte[] Clip, bool Repeats, float? Lands = null, IReadOnlyList<float>? Steps = null);

/// <summary>A pose of a moving model's fingers on what it holds one way (<see cref="ActorGrip"/>).</summary>
/// <param name="Name">What its author called it, or both of those that pose a hand each.</param>
/// <param name="Key">What it's called after the model's name: <c>grip_hilt</c>.</param>
public sealed record ModelGrip(string Name, string Key, RecordId Grip, byte[] Clip);

/// <summary>A model that moves, taken from an artist's file.</summary>
/// <param name="Scene">Its file, as a mod keeps it.</param>
/// <param name="Clips">Its animations, its standing first.</param>
/// <param name="Height">How tall it stands, and <paramref name="Width"/> how wide it is about its middle.</param>
/// <param name="Says">What was made of it, a sentence each, to be told once.</param>
/// <param name="Notes">What of it isn't as its author may mean, which the file keeps to say again.</param>
/// <param name="Measured">What was found by measuring it, as an actor's record says it (<see cref="Editing.ActorMaking.Measured"/>), which the file keeps too (<see cref="MovingModel.MeasuredIn"/>).</param>
public sealed record ReadModel(byte[] Scene, IReadOnlyList<ModelClip> Clips, float Height, float Width, IReadOnlyList<string> Says, IReadOnlyList<string> Notes, JsonObject Measured)
{
    /// <summary>Its fingers' poses, none for one without.</summary>
    public IReadOnlyList<ModelGrip> Grips { get; init; } = [];
}

/// <summary>
/// Makes an artist's glTF of someone who moves, skinned to an armature or put together of parts, into what the importer writes of one of the game's: a scene of numbered transforms, and an animation of each that it has
/// (docs/formats/animation.md#a-mods-actors). What can't be used is an <see cref="InvalidDataException"/> in words for its author.
/// </summary>
public static class MovingModel
{
    /// <summary>What it signs its scenes with, which are drawn as an ordinary model's are.</summary>
    public const string Generator = "hbht moving model";

    /// <summary>What someone walks and runs at who's as tall as a person, in units a second, where their feet don't say: about what the game's own do.</summary>
    private const float WalkSpeed = 1.3f, RunSpeed = 4;

    /// <summary>How tall a person is.</summary>
    private const float Person = 1.7f;

    /// <summary>The ticks of a clip's loop in which a body isn't moved: the one it starts again on and the two after (<c>ActorStateMachine.RootMoves</c>).</summary>
    private const int Unmoved = 3;

    private const int MostInfluences = 4;

    /// <summary>Whether a file is of something that moves: an armature moves what it draws, or its parts have keyframes.</summary>
    public static bool Moves(byte[] file)
    {
        try
        {
            return OrdinaryModel.Guarded(() =>
            {
                var (root, _) = OrdinaryModel.Open(file);
                if (Text(root["asset"]?["generator"]) is OrdinaryModel.Importer or Generator || ModClip.IsClip(root))
                    return false;
                return (root["nodes"] as JsonArray ?? []).Any(n => n!["skin"] is not null && n["mesh"] is not null)
                    || (root["animations"] as JsonArray ?? []).Any(a => (a!["channels"] as JsonArray ?? []).Any(c => c!["target"]?["node"] is not null));
            });
        }
        catch (InvalidDataException)
        {
            return false;
        }

        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
    }

    /// <param name="file">A binary glTF with everything inside it (<see cref="OrdinaryModel.Pack"/>).</param>
    /// <param name="scene">What it's to be called.</param>
    /// <param name="labels">What every request is called, a mod's among them, for an animation that's named for one, and what mods' expressions are, for one of those.</param>
    /// <param name="grips">What mods' own ways of holding things are called, for a pose of the fingers that's named for one.</param>
    public static ReadModel Read(byte[] file, RecordId scene, IReadOnlyList<(RecordId Request, string Label)> labels, IReadOnlyList<(RecordId Grip, string Label)>? grips = null) => OrdinaryModel.Guarded(() =>
    {
        var (root, bin) = OrdinaryModel.Open(file);
        return new Making(root, bin, scene, labels) { GripLabels = grips ?? [] }.Made();
    });

    private const string MeasuredKey = "measured";

    /// <summary>What was found by measuring a model as it was brought in, from its file as the mod keeps it, or null for a file that says nothing of it.</summary>
    internal static JsonObject? MeasuredIn(byte[] scene)
    {
        try
        {
            return OrdinaryModel.Guarded(() => OrdinaryModel.Open(scene).Root["asset"]?["extras"]?[MeasuredKey]?.DeepClone() as JsonObject);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Refuses a scene whose skins name what isn't there, which would be handed to the renderer.</summary>
    internal static void Check(GlbReader file, SceneExtras extras)
    {
        foreach (var skin in extras.Skins)
        {
            var nodes = file.Root.GetProperty("nodes").EnumerateArray().ToList();
            var names = nodes.Select(n => n.GetProperty("name").GetString()!).ToHashSet();
            var mesh = file.Root.GetProperty("meshes")[nodes.Single(n => n.GetProperty("name").GetString() == skin.Node).GetProperty("mesh").GetInt32()];
            foreach (var attributes in mesh.GetProperty("primitives").EnumerateArray().Select(p => p.GetProperty("attributes")))
            {
                if (file.Indices(attributes.GetProperty("JOINTS_0").GetInt32(), 4).Any(j => j >= skin.Joints.Count) || !file.Floats(attributes.GetProperty("WEIGHTS_0").GetInt32()).All(float.IsFinite)
                    || skin.Joints.Any(j => !names.Contains(SceneNames.Transform(j))))
                    throw new InvalidDataException("It hasn't been put together as a model that moves should be. Bring it in again.");
            }
        }
    }

    /// <summary>A vertex's place and what moves it: up to four joints, by their nodes, and how much of it each has.</summary>
    private readonly record struct Bound(Vector3 Place, int A, int B, int C, int D, Vector4 Weights);

    /// <summary>What an armature moves: a mesh's surfaces, whose vertices are where they stand in the scene, and what takes each to a joint it's bound to.</summary>
    private sealed record Skinned(int Node, List<int> Joints, List<Matrix4x4> Binds, List<JsonObject> Primitives);

    private sealed class Making
    {
        private readonly JsonObject _root, _drawn;
        private readonly byte[] _bin;
        private readonly RecordId _scene;
        private readonly IReadOnlyList<(RecordId Request, string Label)> _labels, _expressions;
        private readonly List<string> _notes = [], _says = [];
        private readonly GltfMotion _motion;
        private readonly IReadOnlyDictionary<int, int> _meshOf;
        private readonly IReadOnlySet<int> _seen;
        private readonly GlbReader _source;
        private readonly GlbParts _glb = new(Generator);
        private readonly Dictionary<int, int> _copied = [];
        private readonly List<Skinned> _skins = [];
        private readonly List<Bound> _vertices = [];
        // The nodes that are kept, by the number of the transform each is, in the order they're put in, and the other way.
        private readonly Dictionary<int, int> _numberOf = [], _nodeOf = [];

        public Making(JsonObject root, byte[] bin, RecordId scene, IReadOnlyList<(RecordId, string)> labels)
        {
            (_root, _bin, _scene, _labels) = (root, bin, scene, [.. labels.Where(l => l.Item1.Type == RecordTypes.Request)]);
            _expressions = [.. Expressions.All.Select(e => (e, Expressions.NameOf(e))), .. labels.Where(l => l.Item1.Type == RecordTypes.Expression)];
            (_drawn, _meshOf, _seen) = OrdinaryModel.Drawn(root, bin, _notes);
            _motion = new GltfMotion(root, bin, _notes, hasShapes: true);
            _source = GlbReader.Parse(OrdinaryModel.Written(root, bin));
        }

        // ---- What it draws -----------------------------------------------------------------------------------------------

        private Matrix4x4 World(int node, float time)
        {
            var world = _motion.At(node, time).Matrix;
            foreach (var above in _motion.Above(node))
                world *= _motion.At(above, time).Matrix;
            return world;
        }

        /// <summary>Where the kept nodes are at a time, by what's played now.</summary>
        private Dictionary<int, Matrix4x4> Worlds(float time)
        {
            var worlds = new Dictionary<int, Matrix4x4>(_numberOf.Count);
            // What each is under comes before it.
            foreach (var node in _numberOf.Keys)
                worlds[node] = _motion.At(node, time).Matrix * (_motion.Parent(node) is { } parent ? worlds[parent] : Matrix4x4.Identity);
            return worlds;
        }

        /// <summary>Copies one of the author's accessors as it is, but packed.</summary>
        private int Copy(int accessor)
        {
            if (_copied.TryGetValue(accessor, out var at))
                return at;
            var from = _root["accessors"]![accessor]!.DeepClone().AsObject();
            var size = (string)from["type"]! switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, _ => 4 } * (OrdinaryModel.Whole(from["componentType"]) switch { 5120 or 5121 => 1, 5122 or 5123 => 2, _ => 4 });
            var view = _root["bufferViews"]![OrdinaryModel.Whole(from["bufferView"])!.Value]!;
            var (start, count) = ((OrdinaryModel.Whole(view["byteOffset"]) ?? 0) + (OrdinaryModel.Whole(from["byteOffset"]) ?? 0), OrdinaryModel.Whole(from["count"])!.Value);
            var stride = OrdinaryModel.Whole(view["byteStride"]) ?? size;
            // A vertex's values start at a multiple of four.
            var step = (string)from["type"]! == "SCALAR" ? size : (size + 3) & ~3;
            var bytes = new byte[count * step];
            for (var i = 0; i < count; i++)
                _bin.AsSpan(start + i * stride, size).CopyTo(bytes.AsSpan(i * step));
            from["bufferView"] = _glb.AddView(bytes);
            if (step != size)
                _glb.List("bufferViews")[^1]!["byteStride"] = step;
            from.Remove("byteOffset");
            _glb.List("accessors").Add(from);
            return _copied[accessor] = _glb.List("accessors").Count - 1;
        }

        private void Skin(int node)
        {
            var skin = _root["skins"]![OrdinaryModel.Whole(_motion.Nodes[node]!["skin"])!.Value]!;
            var joints = skin["joints"]!.AsArray().Select(j => OrdinaryModel.Whole(j)!.Value).ToList();
            if (joints.Any(j => !_seen.Contains(j)))
                throw new InvalidDataException("Its armature isn't in what was exported. Select it with the mesh, or export the whole scene.");
            var binds = OrdinaryModel.Whole(skin["inverseBindMatrices"]) is { } given ? Matrices(given) : [.. joints.Select(_ => Matrix4x4.Identity)];
            if (binds.Count < joints.Count)
                throw new FormatException();

            var primitives = new List<JsonObject>();
            var bound = new List<(Bound[] Vertices, float[]? Normals, JsonObject Primitive)>();
            var used = new Dictionary<int, int>();
            var (many, loose) = (0, 0);
            Span<int> best = stackalloc int[MostInfluences];
            Span<float> share = stackalloc float[MostInfluences];
            foreach (var primitive in _drawn["meshes"]![_meshOf[node]]!["primitives"]!.AsArray().Select(p => p!.AsObject()))
            {
                var attributes = primitive["attributes"]!.AsObject();
                var places = _source.Floats((int)attributes["POSITION"]!);
                var sets = Enumerable.Range(0, 8).TakeWhile(s => attributes.ContainsKey($"JOINTS_{s}") && attributes.ContainsKey($"WEIGHTS_{s}"))
                    .Select(s => (Joints: _source.Indices((int)attributes[$"JOINTS_{s}"]!, 4), Weights: Shares((int)attributes[$"WEIGHTS_{s}"]!))).ToList();
                var vertices = new Bound[places.Length / 3];
                for (var v = 0; v < vertices.Length; v++)
                {
                    best.Fill(-1);
                    share.Clear();
                    var all = 0f;
                    foreach (var (names, weights) in sets)
                    {
                        for (var c = 4 * v; c < 4 * v + 4; c++)
                        {
                            if (!(weights[c] > 0))
                                continue;
                            all += weights[c];
                            if (names[c] >= joints.Count)
                                throw new FormatException();
                            var (joint, weight) = (names[c], weights[c]);
                            for (var i = 0; i < MostInfluences; i++)
                            {
                                if (weight > share[i])
                                    ((best[i], share[i]), (joint, weight)) = ((joint, weight), (best[i], share[i]));
                            }
                        }
                    }
                    var kept = share[0] + share[1] + share[2] + share[3];
                    many += all - kept > 0.02f * all ? 1 : 0;
                    loose += kept > 0 ? 0 : 1;
                    // One that no bone has goes with the whole, as an object without an armature does.
                    int At(int joint) => joint < 0 ? 0 : used.TryGetValue(joint, out var known) ? known : used[joint] = used.Count;
                    var place = new Vector3(places[3 * v], places[3 * v + 1], places[3 * v + 2]);
                    vertices[v] = kept > 0 ? new Bound(place, At(best[0]), At(best[1]), At(best[2]), At(best[3]), new Vector4(share[0], share[1], share[2], share[3]) / kept) : new Bound(place, -1, 0, 0, 0, Vector4.UnitX);
                }
                bound.Add((vertices, OrdinaryModel.Whole(attributes["NORMAL"]) is { } normals ? _source.Floats(normals) : null, primitive));
            }
            if (many > 0)
                _notes.Add($"{many} of its corners {(many == 1 ? "is" : "are")} moved by more than four bones, and the four that move each the most were kept. In Blender's weight painting, use Weights, Limit Total, to choose them yourself.");
            if (loose > 0 || joints.Any(j => _motion.Name(j) == "neutral_bone"))
                _notes.Add("Part of it isn't weighted to any bone, so it stays where it is as the rest moves. In Blender, weight it (Select, Select All by Trait, Ungrouped Vertices, finds it).");

            var order = used.OrderBy(u => u.Value).Select(u => u.Key).ToList();
            // Where its vertices stand in the scene as it rests, so that whoever looks at it without its armature sees it standing. It's the same by any of its bones unless the file rests in another pose than it was bound in.
            var stands = order.Count == 0 ? Matrix4x4.Identity : binds[order[0]] * World(joints[order[0]], 0);
            if (!Matrix4x4.Invert(stands, out var back) || !Matrix4x4.Invert(Matrix4x4.Transpose(stands), out var turned))
                throw new InvalidDataException($"The bone {_motion.Name(joints[order[0]])} is scaled to nothing as it rests, or so is its armature. Give it a size, and export it again.");
            if (stands.GetDeterminant() < 0)
                throw new InvalidDataException("Its armature or its mesh is turned inside out by a negative scale. In Blender, apply it (Ctrl+A, All Transforms), and export it again.");
            var (nodes, matrices) = (order.Select(j => joints[j]).ToList(), order.Select(j => back * binds[j]).ToList());
            var whole = nodes.Count;
            if (loose > 0)
            {
                nodes.Add(-1);
                matrices.Add(Matrix4x4.Identity);
            }
            foreach (var (vertices, normals, primitive) in bound)
            {
                var asDrawn = primitive["targets"] is null ? null : (float[]?)normals?.Clone();
                var (places, bones, weights) = (new float[3 * vertices.Length], new ushort[4 * vertices.Length], new float[4 * vertices.Length]);
                for (var v = 0; v < vertices.Length; v++)
                {
                    var b = vertices[v] = vertices[v] with { Place = Vector3.Transform(vertices[v].Place, stands), A = vertices[v].A < 0 ? whole : vertices[v].A };
                    (places[3 * v], places[3 * v + 1], places[3 * v + 2]) = (b.Place.X, b.Place.Y, b.Place.Z);
                    (bones[4 * v], bones[4 * v + 1], bones[4 * v + 2], bones[4 * v + 3]) = ((ushort)b.A, (ushort)b.B, (ushort)b.C, (ushort)b.D);
                    (weights[4 * v], weights[4 * v + 1], weights[4 * v + 2], weights[4 * v + 3]) = (b.Weights.X, b.Weights.Y, b.Weights.Z, b.Weights.W);
                    if (normals is not null)
                    {
                        var n = Vector3.TransformNormal(new Vector3(normals[3 * v], normals[3 * v + 1], normals[3 * v + 2]), turned);
                        n = n.LengthSquared() > 0 ? Vector3.Normalize(n) : n;
                        (normals[3 * v], normals[3 * v + 1], normals[3 * v + 2]) = (n.X, n.Y, n.Z);
                    }
                }
                var attributes = new JsonObject { ["POSITION"] = _glb.Add(places, 3, bounded: true), ["JOINTS_0"] = _glb.Add(bones, 4), ["WEIGHTS_0"] = _glb.Add(weights, 4) };
                if (normals is not null)
                    attributes["NORMAL"] = _glb.Add(normals, 3);
                foreach (var plain in new[] { "TEXCOORD_0", "COLOR_0" })
                {
                    if (OrdinaryModel.Whole(primitive["attributes"]![plain]) is { } values)
                        attributes[plain] = Copy(values);
                }
                primitives.Add(Surface(primitive, attributes, vertices.Length, asDrawn, stands, turned));
            }
            _skins.Add(new Skinned(node, nodes, matrices, primitives));
            _boundTo.Add([.. bound.SelectMany(b => b.Vertices)]);
        }

        private readonly List<Bound[]> _boundTo = [];

        /// <param name="normals">Its normals as the author has them, which its shape keys turn.</param>
        /// <param name="stands">What takes its vertices to where they are in the file, and <paramref name="turned"/> its normals.</param>
        private JsonObject Surface(JsonObject primitive, JsonObject attributes, int vertices, float[]? normals, Matrix4x4 stands, Matrix4x4 turned)
        {
            var made = new JsonObject { ["attributes"] = attributes, ["mode"] = 4, ["material"] = primitive["material"]!.DeepClone() };
            if (OrdinaryModel.Whole(primitive["indices"]) is { } indices)
                made["indices"] = Copy(indices);
            if (primitive["targets"] is JsonArray targets)
                made["targets"] = new JsonArray([.. targets.Select(t => (JsonNode)Target(t!.AsObject()))]);
            return made;

            JsonObject Target(JsonObject target)
            {
                var moves = Moves("POSITION");
                for (var v = 0; v < vertices; v++)
                    Put(moves, v, Vector3.TransformNormal(At(moves, v), stands));
                var of = new JsonObject { ["POSITION"] = _glb.Add(moves, 3, bounded: true) };
                if (normals is null || target["NORMAL"] is null)
                    return of;
                var turns = Moves("NORMAL");
                for (var v = 0; v < vertices; v++)
                {
                    var was = At(normals, v);
                    Put(turns, v, Turned(was + At(turns, v)) - Turned(was));
                }
                of["NORMAL"] = _glb.Add(turns, 3);
                return of;

                float[] Moves(string what) => OrdinaryModel.Whole(target[what]) is { } accessor ? Deltas(accessor, vertices) : new float[3 * vertices];
            }

            Vector3 Turned(Vector3 normal) => Vector3.TransformNormal(normal, turned) is var n && n.LengthSquared() > 0 ? Vector3.Normalize(n) : default;

            static Vector3 At(float[] of, int v) => new(of[3 * v], of[3 * v + 1], of[3 * v + 2]);

            static void Put(float[] of, int v, Vector3 to) => (of[3 * v], of[3 * v + 1], of[3 * v + 2]) = (to.X, to.Y, to.Z);
        }

        /// <summary>What a shape key does to each vertex, which Blender keeps for only those it moves where that's smaller.</summary>
        private float[] Deltas(int index, int vertices)
        {
            var accessor = _root["accessors"]![index]!;
            if ((string?)accessor["type"] != "VEC3" || OrdinaryModel.Whole(accessor["componentType"]) != 5126)
                throw new InvalidDataException("Its shape keys have been made smaller in a way the game doesn't read. Use the file as Blender exported it.");
            if (OrdinaryModel.Whole(accessor["count"]) != vertices)
                throw new FormatException();
            var values = accessor["bufferView"] is null ? new float[3 * vertices] : _source.Floats(index);
            if (accessor["sparse"] is { } sparse)
            {
                var (count, at, of) = (OrdinaryModel.Whole(sparse["count"])!.Value, sparse["indices"]!, sparse["values"]!);
                var size = OrdinaryModel.Whole(at["componentType"]) switch { 5121 => 1, 5123 => 2, 5125 => 4, _ => throw new FormatException() };
                var (indices, moved) = (Start(at), Start(of));
                if (count < 0 || count > vertices)
                    throw new FormatException();
                for (var i = 0; i < count; i++)
                {
                    var from = _bin.AsSpan(indices + i * size);
                    var v = size switch { 1 => from[0], 2 => BinaryPrimitives.ReadUInt16LittleEndian(from), _ => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(from)) };
                    for (var c = 0; c < 3; c++)
                        values[3 * v + c] = BinaryPrimitives.ReadSingleLittleEndian(_bin.AsSpan(moved + 12 * i + 4 * c));
                }
            }
            return values.All(float.IsFinite) ? values : throw new InvalidDataException("Some of its shape keys aren't anywhere: their places aren't numbers. Export it again.");

            int Start(JsonNode part) => (OrdinaryModel.Whole(_root["bufferViews"]![OrdinaryModel.Whole(part["bufferView"])!.Value]!["byteOffset"]) ?? 0) + (OrdinaryModel.Whole(part["byteOffset"]) ?? 0);
        }

        private List<Matrix4x4> Matrices(int accessor)
        {
            var (view, count) = (_root["accessors"]![accessor]!, OrdinaryModel.Whole(_root["accessors"]![accessor]!["count"])!.Value);
            if ((string)view["type"]! != "MAT4" || OrdinaryModel.Whole(view["componentType"]) != 5126)
                throw new FormatException();
            var buffer = _root["bufferViews"]![OrdinaryModel.Whole(view["bufferView"])!.Value]!;
            var (start, stride) = ((OrdinaryModel.Whole(buffer["byteOffset"]) ?? 0) + (OrdinaryModel.Whole(view["byteOffset"]) ?? 0), OrdinaryModel.Whole(buffer["byteStride"]) ?? 64);
            return [.. Enumerable.Range(0, count).Select(i =>
            {
                float F(int at) => BinaryPrimitives.ReadSingleLittleEndian(_bin.AsSpan(start + i * stride + 4 * at));
                var m = new Matrix4x4(F(0), F(1), F(2), F(3), F(4), F(5), F(6), F(7), F(8), F(9), F(10), F(11), F(12), F(13), F(14), F(15));
                return float.IsFinite(m.GetDeterminant()) ? m : throw new FormatException();
            })];
        }

        /// <summary>Weights as shares, whichever way they're stored.</summary>
        private float[] Shares(int accessor) => OrdinaryModel.Whole(_root["accessors"]![accessor]!["componentType"]) switch
        {
            5121 => [.. _source.Indices(accessor, 4).Select(w => w / 255f)],
            5123 => [.. _source.Indices(accessor, 4).Select(w => w / 65535f)],
            _ => _source.Floats(accessor),
        };

        // ---- What moves it -----------------------------------------------------------------------------------------------

        private readonly Dictionary<int, IReadOnlyList<int>> _places = [];

        /// <summary>Keeps what's drawn, what moves that, what marks a place, and all that those are under. What only pulls the rig about in its author's program goes.</summary>
        private void Keep()
        {
            var bones = (_root["skins"] as JsonArray ?? []).SelectMany(s => s!["joints"]!.AsArray()).Select(j => OrdinaryModel.Whole(j)!.Value).ToHashSet();
            var needed = _skins.SelectMany(s => s.Joints).Where(j => j >= 0).Concat(_meshOf.Keys.Where(n => _motion.Nodes[n]!["skin"] is null)).ToHashSet();
            foreach (var node in _seen.Where(n => _motion.Nodes[n]!["skin"] is null))
            {
                var isEmpty = _motion.Nodes[node]!["mesh"] is null && !bones.Contains(node);
                // A bone that moves nothing is a control, but for one at the end of a hand or a head that's all of one piece with what it's on.
                if (ModelWords.Places(_motion.Name(node), isEmpty) is { Count: > 0 } places)
                    _places[node] = places;
            }
            var kept = needed.Concat(_places.Keys).SelectMany(n => _motion.Above(n).Prepend(n)).ToHashSet();
            var top = _root["scenes"] is JsonArray { Count: > 0 } scenes ? scenes[OrdinaryModel.Whole(_root["scene"]) ?? 0]!["nodes"]!.AsArray().Select(n => OrdinaryModel.Whole(n)!.Value) : _seen.Where(n => _motion.Parent(n) is null);
            foreach (var node in top)
                Number(node);

            void Number(int node)
            {
                if (!kept.Contains(node))
                    return;
                _numberOf[node] = SceneJoints.Root + 1 + _numberOf.Count;
                _nodeOf[_numberOf[node]] = node;
                foreach (var child in _motion.Nodes[node]!["children"] as JsonArray ?? [])
                    Number(OrdinaryModel.Whole(child)!.Value);
            }
        }

        /// <summary>Every vertex, bound to the nodes that move it, for what's told by where it is.</summary>
        private List<(Bound Vertex, IReadOnlyList<int> Nodes, IReadOnlyList<Matrix4x4>? Binds)> _all = [];

        private void Gather()
        {
            const int Enough = 6000;
            for (var s = 0; s < _skins.Count; s++)
                _all.AddRange(_boundTo[s].Select(v => (v, (IReadOnlyList<int>)_skins[s].Joints, (IReadOnlyList<Matrix4x4>?)_skins[s].Binds)));
            foreach (var (node, mesh) in _meshOf.Where(m => _motion.Nodes[m.Key]!["skin"] is null))
            {
                int[] itself = [node];
                foreach (var primitive in _drawn["meshes"]![mesh]!["primitives"]!.AsArray())
                {
                    var places = _source.Floats((int)primitive!["attributes"]!["POSITION"]!);
                    for (var i = 0; i < places.Length; i += 3)
                        _all.Add((new Bound(new Vector3(places[i], places[i + 1], places[i + 2]), 0, 0, 0, 0, Vector4.UnitX), itself, null));
                }
            }
            if (_all.Count > Enough)
                _all = [.. _all.Where((_, i) => i % (_all.Count / Enough + 1) == 0)];
        }

        private Vector3[] Points(Dictionary<int, Matrix4x4> worlds)
        {
            var points = new Vector3[_all.Count];
            for (var i = 0; i < points.Length; i++)
            {
                var (v, nodes, binds) = _all[i];
                Vector3 By(int joint) => nodes[joint] < 0 ? v.Place : Vector3.Transform(binds is null ? v.Place : Vector3.Transform(v.Place, binds[joint]), worlds[nodes[joint]]);
                var at = By(v.A) * v.Weights.X;
                if (v.Weights.Y > 0)
                    at += By(v.B) * v.Weights.Y;
                if (v.Weights.Z > 0)
                    at += By(v.C) * v.Weights.Z;
                if (v.Weights.W > 0)
                    at += By(v.D) * v.Weights.W;
                points[i] = at;
            }
            return points;
        }

        // ---- What it does ------------------------------------------------------------------------------------------------

        /// <summary>An animation as its author has it, which may be in pieces, one for each part.</summary>
        private sealed record Act(string Name, List<JsonObject> Pieces, int Number, RecordId? Request, string Key)
        {
            public bool Repeats => Request is null && Number is ModelWords.Idle or ModelWords.Walk or ModelWords.Run or ModelWords.Sneak;

            public bool Goes => Request is null && Number is ModelWords.Walk or ModelWords.Run or ModelWords.Sneak;
        }

        private List<Act> Acts()
        {
            var all = (_root["animations"] as JsonArray ?? []).Select((a, i) => (Name: (string?)a!["name"] ?? string.Create(CultureInfo.InvariantCulture, $"animation {i + 1}"), Animation: a.AsObject()))
                .Select(a => (a.Name, a.Animation, Moves: a.Animation["channels"]!.AsArray().Select(Moved).OfType<int>().ToHashSet())).ToList();
            foreach (var none in all.Where(a => a.Moves.Count == 0))
                _notes.Add($"Its animation {none.Name} moves nothing that's drawn, so it's left out.");
            all.RemoveAll(a => a.Moves.Count == 0);
            foreach (var pose in all.Where(a => ModelWords.IsGrip(a.Name, GripLabels, out _)).ToList())
            {
                all.Remove(pose);
                _posed.Add((pose.Name, pose.Animation));
            }
            all = OffTheFace(all);
            var acts = new List<Act>();
            var known = all.Select(a => (a.Name, a.Animation, a.Moves, For: ModelWords.For(a.Name, _labels))).ToList();
            foreach (var group in known.Where(k => k.For is not null).GroupBy(k => (k.For!.Value.Number, k.For.Value.Request)))
            {
                // The plainest name is the one that's meant: Walk before Walk Hurt.
                var those = group.OrderBy(k => k.For!.Value.Else).ThenBy(k => k.Name.Length).ThenBy(k => k.Name, StringComparer.Ordinal).ToList();
                var first = those[0].For!.Value;
                if (those.Count > 1 && those.Sum(k => k.Moves.Count) == those.SelectMany(k => k.Moves).Distinct().Count())
                {
                    acts.Add(new Act($"{char.ToUpperInvariant(first.Key[0])}{first.Key[1..]} (in {those.Count} pieces)", [.. those.Select(k => k.Animation)], first.Number, first.Request, first.Key));
                    continue;
                }
                acts.Add(new Act(those[0].Name, [those[0].Animation], first.Number, first.Request, first.Key));
                foreach (var other in those.Skip(1))
                    acts.Add(Other(other.Name, other.Animation));
            }
            var unknown = known.Where(k => k.For is null).ToList();
            // All it has, whatever it's called, is what it does.
            if (acts.Count == 0 && unknown.Count > 0 && unknown.Sum(k => k.Moves.Count) == unknown.SelectMany(k => k.Moves).Distinct().Count())
            {
                acts.Add(new Act(unknown[0].Name, [.. unknown.Select(k => k.Animation)], ModelWords.Idle, null, ModelWords.KeyOf(ModelWords.Idle)));
                _says.Add($"What it does, {unknown[0].Name}, isn't named for anything, so it does that as it stands.");
            }
            else
            {
                acts.AddRange(unknown.Select(k => Other(k.Name, k.Animation)));
            }
            // Each is a file of its own.
            var names = new HashSet<string>();
            return [.. acts.OrderBy(a => a.Number < 0 ? ModelWords.FirstAttack : a.Number).ThenBy(a => a.Request is not null).Select(a =>
            {
                var key = a.Key;
                for (var n = 2; !names.Add(key); n++)
                    key = $"{a.Key}_{n}";
                return a with { Key = key };
            })];

            // The shape keys of a mesh are something of their own that moves, told from the mesh by being under 0.
            int? Moved(JsonNode? channel)
            {
                if (OrdinaryModel.Whole(channel!["target"]!["node"]) is not { } node)
                    return null;
                if ((string?)channel["target"]!["path"] == GltfMotion.Weights)
                    return _meshOf.ContainsKey(node) && _motion.ShapesOf(node).Count > 0 ? -1 - node : null;
                return _numberOf.ContainsKey(node) ? node : null;
            }

            Act Other(string name, JsonObject animation) => new(name, [animation], int.MaxValue, null, Editing.ModSession.IdFor(name) is { Length: > 0 } key ? key : "other");
        }

        public required IReadOnlyList<(RecordId Grip, string Label)> GripLabels { get; init; }

        // The animations that are of how its fingers hold things.
        private readonly List<(string Name, JsonObject Animation)> _posed = [];

        /// <summary>The poses of its fingers: of each grip, a hand's from the plainest named of those that move it, as one may be made for each hand.</summary>
        private List<ModelGrip> MadeGrips(SceneJoints joints)
        {
            const float Moved = 0.9998f;
            var fingers = SceneFingers.Of(joints);
            var made = new List<ModelGrip>();
            var none = new List<string>();
            foreach (var those in _posed.OrderBy(p => p.Name.Length).ThenBy(p => p.Name, StringComparer.Ordinal).GroupBy(p => ModelWords.IsGrip(p.Name, GripLabels, out var grip) ? grip : null))
            {
                if (those.Key is not { } grip)
                {
                    _notes.AddRange(those.Select(p => $"{p.Name} is for no way of holding things that there is, so it's left out. Those there are: {string.Join(", ", Grips.All.Select(g => g.Key).Concat(GripLabels.Select(l => l.Label)))}."));
                    continue;
                }
                var tracks = new Dictionary<int, ClipTrack>();
                var (names, hands) = (new List<string>(), new List<HandFingers>());
                foreach (var (name, animation) in those)
                {
                    _motion.Play([animation]);
                    var last = _motion.Channels.Values.SelectMany(c => c.Values).Max(c => c.Times[^1]);
                    foreach (var hand in (fingers?.Hands ?? []).Except(hands).ToList())
                    {
                        var turns = hand.Joints.Select(j => (Joint: j, Turn: Quaternion.Normalize(_motion.At(_nodeOf[j.Transform], last).Rotation))).ToList();
                        if (turns.All(t => MathF.Abs(Quaternion.Dot(t.Turn, Quaternion.Normalize(t.Joint.Rotation))) > Moved))
                            continue;
                        hands.Add(hand);
                        if (!names.Contains(name))
                            names.Add(name);
                        foreach (var (joint, turn) in turns)
                            tracks[joint.Transform] = new ClipTrack(joint, [joint.Place], [turn], [joint.Scale]);
                    }
                }
                if (hands.Count == 0)
                {
                    none.AddRange(those.Select(p => p.Name));
                    continue;
                }
                var named = string.Join(" and ", names);
                // A bow and a shield are the left hand's, and the engine's others the right's.
                var isLefts = grip == Grips.Bow || grip == Grips.Shield;
                if (Grips.Is(grip) && hands.All(h => h.IsRight == isLefts))
                    _notes.Add($"{named} moves only the {(isLefts ? "right" : "left")} hand's fingers, and {(grip == Grips.Bow ? "a bow" : grip == Grips.Shield ? "a shield" : "what's held so")} is in the {(isLefts ? "left" : "right")}. In Blender, Copy Pose and Paste Pose Flipped take it to the other hand.");
                var label = Grips.Is(grip) ? grip.Key : Editing.ModSession.IdFor(GripLabels.First(l => l.Grip == grip).Label);
                made.Add(new ModelGrip(named, $"grip_{label}", grip, ModClip.Write(_scene, joints, named, 1, tracks)));
            }
            _motion.Play([]);
            if (none.Count > 0)
            {
                _notes.Add(fingers is null ? $"{string.Join(" and ", none)} can't be used, as it has no fingers that can be told: they're the bones under a bone called hand.R or hand.L."
                    : $"{string.Join(" and ", none)} {(none.Count == 1 ? "moves" : "move")} no finger of either hand, so {(none.Count == 1 ? "it's" : "they're")} left out. A finger is a bone under hand.R or hand.L.");
            }
            if (fingers is not null)
                _says.Add(made.Count > 0 ? $"Its fingers have a pose for {string.Join(", ", made.Select(m => m.Name))}." : "It has fingers, and no pose of them for holding things (an animation called Grip Hilt, say), so they're simply closed on what it's given, but where its animations have that hand closed already.");
            return made;
        }

        /// <summary>How an act has each kept node at each tick, in what it's under.</summary>
        /// <param name="shapes">How much there is of each shape key at each tick, but for those it leaves as they are.</param>
        private Dictionary<int, GltfPose[]> Bake(Act act, out int length, out Dictionary<string, float[]> shapes)
        {
            _motion.Play(act.Pieces);
            var channels = _motion.Channels.Values.SelectMany(c => c.Values).ToList();
            var (first, last) = (channels.Min(c => c.Times[0]), channels.Max(c => c.Times[^1]));
            var ticks = Math.Round((last - (double)first) * SceneNames.AnimationSamplesPerSecond) + 1;
            if (ticks > ModClip.MostTicks)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Its animation {act.Name} lasts {(last - first) / 60:0.#} minutes, and an animation may be five at most. Check the scene's end frame."));
            length = (int)ticks;
            var poses = _numberOf.Keys.ToDictionary(n => n, _ => new GltfPose[(int)ticks]);
            foreach (var (node, of) in poses)
            {
                for (var i = 0; i < of.Length; i++)
                    of[i] = _motion.At(node, i == of.Length - 1 ? last : first + i / (float)SceneNames.AnimationSamplesPerSecond);
            }
            // What goes round is made to end on the key it begins with, which would be shown twice.
            if (act.Repeats && length > 2 && poses.Values.All(p => MathF.Abs(Quaternion.Dot(p[0].Rotation, p[^1].Rotation)) > 0.9995f))
            {
                length--;
                foreach (var node in poses.Keys)
                    poses[node] = poses[node][..^1];
            }
            shapes = Shapes([.. Enumerable.Range(0, length).Select(i => i == (int)ticks - 1 ? last : first + i / (float)SceneNames.AnimationSamplesPerSecond)]);
            return poses;
        }

        private Dictionary<int, Matrix4x4> At(Dictionary<int, GltfPose[]> poses, int tick)
        {
            var worlds = new Dictionary<int, Matrix4x4>(poses.Count);
            foreach (var node in _numberOf.Keys)
                worlds[node] = poses[node][tick].Matrix * (_motion.Parent(node) is { } parent ? worlds[parent] : Matrix4x4.Identity);
            return worlds;
        }

        /// <summary>
        /// How fast a walk or a run goes, in units a second. One that its author has going forward goes as far as that has it. One in place goes as fast as its feet go back under it: a foot that's on the ground has to stay
        /// where it is on it, so whatever is lowest says how fast the ground goes by.
        /// </summary>
        /// <returns>Its speed, and how far over the ground its author has it go in a tick, which is taken off how it's drawn, as the body goes instead.</returns>
        private (float Speed, Vector3 Drift, IReadOnlyList<float>? Steps) Speed(Act act, Dictionary<int, GltfPose[]> poses, int length)
        {
            _motion.Play(act.Pieces);
            var keys = _motion.Channels.Values.SelectMany(c => c.Values).ToList();
            var (first, last) = (keys.Min(c => c.Times[0]), keys.Max(c => c.Times[^1]));
            var points = Enumerable.Range(0, length).Select(i => Points(At(poses, i))).ToList();
            var end = Points(Worlds(last));
            var steps = Steps(points);
            var gone = Mean(end) - Mean(points[0]);
            gone.Y = 0;
            if (gone.Length() > 0.15f * _height)
            {
                if (gone.Z < MathF.Abs(gone.X))
                    _notes.Add($"{act.Name} goes {(MathF.Abs(gone.X) > MathF.Abs(gone.Z) ? "to one side" : "backward")}, and here it goes the way it faces, which is Blender's -Y. Turn the whole of it, armature and all, and apply that (Ctrl+A, Rotation).");
                return (gone.Length() / (last - first), gone / ((last - first) * SceneNames.AnimationSamplesPerSecond), steps);
            }

            var ground = points.Min(p => p.Min(v => v.Y));
            var near = ground + 0.025f * _height;
            var speeds = new List<float>();
            for (var i = 0; i < length; i++)
            {
                var (now, next) = (points[i], i + 1 < length ? points[i + 1] : end);
                var (sum, count) = (0f, 0);
                for (var v = 0; v < now.Length; v++)
                {
                    if (now[v].Y < near && next[v].Y < near)
                        (sum, count) = (sum + now[v].Z - next[v].Z, count + 1);
                }
                if (count > 0)
                    speeds.Add(sum / count * SceneNames.AnimationSamplesPerSecond);
            }
            speeds.Sort();
            var speed = speeds.Count >= 0.2f * length ? speeds[speeds.Count / 2] : 0;
            if (speed < -0.1f * _height)
            {
                _notes.Add($"{act.Name} pushes the ground forward with its feet, so it would go backward: the way it faces is Blender's -Y. Turn the whole of it, armature and all, and apply that (Ctrl+A, Rotation).");
                return (-speed, default, steps);
            }
            if (speed > 0.1f * _height)
                return (speed, default, steps);
            speed = Usual(act.Number);
            _says.Add(string.Create(CultureInfo.InvariantCulture, $"{act.Name} has no foot that stays on the ground to go by, so it goes {speed:0.0} units a second. For another speed, move the whole of it forward in the animation as far as it's to go."));
            return (speed, default, steps);
        }

        /// <summary>Where in a walk each foot comes down: the lowest of either side of it touches the ground, having been off it. Null for one whose feet never leave it, or that has none.</summary>
        private IReadOnlyList<float>? Steps(List<Vector3[]> points)
        {
            const float Near = 0.025f, Same = 0.15f;
            var (ground, length) = (points.Min(p => p.Min(v => v.Y)) + Near * _height, points.Count);
            var falls = new List<int>();
            foreach (var isLeft in new[] { false, true })
            {
                var side = Enumerable.Range(0, _stood.Length).Where(v => _stood[v].X > 0 == isLeft).ToList();
                if (side.Count == 0)
                    continue;
                var isDown = points.Select(p => side.Min(v => p[v].Y) < ground).ToList();
                var its = new List<int>();
                for (var i = 0; i < length; i++)
                {
                    // A foot that rocks as it lands comes down once.
                    if (isDown[i] && !isDown[(i + length - 1) % length] && !its.Any(f => Math.Min(Math.Abs(i - f), length - Math.Abs(i - f)) < Same * length))
                        its.Add(i);
                }
                falls.AddRange(its);
            }
            return falls.Count == 0 ? null : [.. falls.Distinct().Order().Select(f => Editing.ActorMaking.Share(f + 1, length))];
        }

        /// <summary>
        /// When a blow lands, as a share of its attack, or null for one that nothing moves in. The hand goes its fastest just before: over the 69 swings and thrusts of the game's own people with a hand marked, the share their
        /// artists gave is a median of 0.03 past that, and within 0.08 for two in three. What has no hand strikes with whatever is foremost of it.
        /// </summary>
        private float? Lands(Dictionary<int, GltfPose[]> poses, int length, int? hand)
        {
            const float After = 0.03f, Least = 0.01f;
            Vector3 At(int tick) => At_(this.At(poses, tick));
            Vector3 At_(Dictionary<int, Matrix4x4> worlds)
            {
                if (hand is { } h)
                    return worlds[h].Translation;
                var points = Points(worlds);
                return _foremost.Count == 0 ? default : _foremost.Aggregate(Vector3.Zero, (sum, v) => sum + points[v]) / _foremost.Count;
            }
            var (most, when, was) = (0f, 0, At(0));
            for (var i = 1; i < length; i++)
            {
                var now = At(i);
                if (Vector3.Distance(now, was) > most)
                    (most, when) = (Vector3.Distance(now, was), i);
                was = now;
            }
            return most < Least * _height ? null : MathF.Round(Math.Clamp((when + 1f) / length + After, 0.05f, 0.95f), 2);
        }

        // As it stands: where each of the points is, and which of them are its front.
        private Vector3[] _stood = [];
        private List<int> _foremost = [];

        private float Usual(int number) => (number == ModelWords.Run ? RunSpeed : WalkSpeed) * Math.Clamp(_height / Person, 0.4f, 2);

        private static Vector3 Mean(Vector3[] points) => points.Aggregate(Vector3.Zero, (a, b) => a + b) / Math.Max(1, points.Length);

        private float _height;

        // ---- All of it ---------------------------------------------------------------------------------------------------

        public ReadModel Made()
        {
            foreach (var node in _meshOf.Keys.Where(n => _motion.Nodes[n]!["skin"] is not null))
                Skin(node);
            Keep();
            Gather();
            var acts = Acts();
            var baked = new List<(Act Act, Dictionary<int, GltfPose[]> Poses, int Length, Dictionary<string, float[]> Shapes)>();
            foreach (var act in acts)
                baked.Add((act, Bake(act, out var length, out var shapes), length, shapes));
            SayFace();

            // As it stands, by which it's measured.
            _motion.Play([]);
            var rest = _numberOf.Keys.ToDictionary(n => n, n => new[] { _motion.At(n, 0) });
            var idle = baked.FirstOrDefault(b => b.Act is { Number: ModelWords.Idle, Request: null });
            var hasIdle = idle.Act is not null;
            var standing = At(hasIdle ? idle.Poses : rest, 0);
            var points = Points(standing);
            var (least, most) = (points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max));
            _height = most.Y - least.Y;
            Measure(least, most);
            (_stood, _foremost) = (points, [.. Enumerable.Range(0, points.Length).Where(v => points[v].Z > most.Z - 0.1f * (most.Z - least.Z))]);

            var nodes = Nodes(standing);
            Fill(nodes);
            using var file = GlbReader.Parse(_glb.Bytes());
            var joints = SceneJoints.Read(file);

            var clips = new List<ModelClip>();
            var still = new ClipTrack(joints.All[SceneJoints.Root], [Vector3.Zero], [Quaternion.Identity], [Vector3.One]);
            if (!hasIdle)
            {
                _notes.Add("It has no animation called Idle, so it stands just as it was exported, which for most rigs is with its arms out. Make one, if only of a single frame.");
                clips.Add(new ModelClip(null, ModelWords.KeyOf(ModelWords.Idle), [Requests.Id(ModelWords.Idle)], Clip("Idle", SceneNames.AnimationSamplesPerSecond, rest, 0, default), true));
            }
            var walks = false;
            var hand = Chosen().Where(c => c.Locator == ModelWords.Hand).Select(c => (int?)c.Node).FirstOrDefault();
            foreach (var (act, poses, length, shapes) in baked)
            {
                var (speed, drift, steps) = act.Goes ? Speed(act, poses, length) : default;
                // What's shot or thrown leaves the hand, and doesn't land by it.
                var lands = act.Request is null && act.Number is ModelWords.AnyAttack or 12 or 13 or 16 or 17 or 18 ? Lands(poses, length, hand) : null;
                walks |= act.Goes;
                var number = act.Number;
                IReadOnlyList<RecordId> requests = act.Request is { } mods ? [mods] : number == int.MaxValue ? [] : number == ModelWords.AnyAttack ? [] : [Requests.Id(number)];
                clips.Add(new ModelClip(act.Name, act.Key, requests, Clip(act.Name, length, poses, speed, drift, shapes), act.Repeats, lands, steps));
                if (act.Goes)
                    _says.Add(string.Create(CultureInfo.InvariantCulture, $"{act.Name} goes {speed:0.00} units a second{(drift != default ? ", as you have it going" : "")}."));
            }
            var (from, long_) = hasIdle ? (idle.Poses, idle.Length) : (rest, SceneNames.AnimationSamplesPerSecond);
            if (!walks)
            {
                _says.Add("It has no Walk and no Run, so it goes about as it stands, gliding.");
                clips.Add(new ModelClip(null, ModelWords.KeyOf(ModelWords.Walk), [Requests.Id(ModelWords.Walk)], Clip("Walk", long_, from, Usual(ModelWords.Walk), default), true));
            }
            if (!acts.Any(a => a is { Number: ModelWords.Die, Request: null }))
            {
                _says.Add("It has no Die, so it topples over stiff.");
                clips.Add(new ModelClip(null, ModelWords.KeyOf(ModelWords.Die), [Requests.Id(ModelWords.Die)], Topple(from, points, most - least), false));
            }
            clips = Shared(clips);
            foreach (var clip in clips.Where(c => c.For.Count == 0))
                _says.Add($"{clip.Name} isn't named for anything the game asks for, so nothing plays it yet.");
            var grips = MadeGrips(joints);
            var measured = Editing.ActorMaking.Measured(clips, _height);
            var extras = new JsonObject { [MeasuredKey] = measured.DeepClone() };
            if (_notes.Count > 0)
                extras["notes"] = new JsonArray([.. _notes.Distinct().Select(n => (JsonNode)n)]);
            _glb.Root["asset"]!["extras"] = extras;
            return new ReadModel(_glb.Bytes(), clips, _height, MathF.Max(MathF.Min(most.X - least.X, most.Z - least.Z), 0.1f), [.. _says.Distinct()], [.. _notes.Distinct()], measured) { Grips = grips };

            byte[] Clip(string name, int length, Dictionary<int, GltfPose[]> poses, float speed, Vector3 drift, Dictionary<string, float[]>? shapes = null)
            {
                var tracks = new Dictionary<int, ClipTrack> { [SceneJoints.Root] = still };
                if (speed > 0)
                {
                    // Its body stands still for some of each time round, and makes up for it in the rest, so that it's as far on as its feet by the end.
                    var a = speed / SceneNames.AnimationSamplesPerSecond * (length > 2 * Unmoved ? length / (float)(length - Unmoved) : 1);
                    tracks[SceneJoints.Root] = still with { Places = [.. Enumerable.Range(0, length).Select(i => new Vector3(0, 0, a * i))] };
                }
                foreach (var (node, of) in poses)
                {
                    var joint = joints.All[_numberOf[node]];
                    var isTop = _motion.Parent(node) is null;
                    Vector3[] places = [.. of.Select((p, i) => isTop ? p.Place - drift * i : p.Place)];
                    var track = new ClipTrack(joint, Once(places, (x, y) => Vector3.Distance(x, y) < 1e-6f), Once([.. of.Select(p => p.Rotation)], (x, y) => MathF.Abs(Quaternion.Dot(x, y)) > 1 - 1e-7f), Once([.. of.Select(p => p.Scale)], (x, y) => Vector3.Distance(x, y) < 1e-6f));
                    if (!track.IsStill || Vector3.Distance(track.Places[0], joint.Place) > 1e-5f * (1 + joint.Place.Length()) || MathF.Abs(Quaternion.Dot(track.Rotations[0], Quaternion.Normalize(joint.Rotation))) < 1 - 1e-7f || Vector3.Distance(track.Scales[0], joint.Scale) > 1e-4f)
                        tracks[joint.Transform] = track;
                }
                return ModClip.Write(_scene, joints, name, length, tracks, shapes: shapes);
            }

            // A pose of one tick is as long as whatever it's in.
            static IReadOnlyList<T> Once<T>(T[] values, Func<T, T, bool> same) => values.All(v => same(v, values[0])) ? [values[0]] : values;

            byte[] Topple(Dictionary<int, GltfPose[]> stands, Vector3[] at, Vector3 size)
            {
                const int Falls = 40, Lies = 10;
                // Someone goes over on their back, and what's longer than it's tall on its side.
                var axis = size.Z > size.Y ? Vector3.UnitZ : -Vector3.UnitX;
                var (turns, rises) = (new Quaternion[Falls + Lies], new float[Falls + Lies]);
                for (var i = 0; i < turns.Length; i++)
                {
                    var u = Math.Min(1, i / (float)Falls);
                    turns[i] = Quaternion.CreateFromAxisAngle(axis, u * u * MathF.PI / 2);
                    rises[i] = least.Y - at.Min(p => Vector3.Transform(p, turns[i]).Y);
                }
                var tracks = new Dictionary<int, ClipTrack> { [SceneJoints.Root] = still with { Rotations = turns } };
                foreach (var (node, of) in stands)
                {
                    var joint = joints.All[_numberOf[node]];
                    var track = new ClipTrack(joint, [of[0].Place], [of[0].Rotation], [of[0].Scale]);
                    // The game puts its root on the ground, so what's under it is raised.
                    if (_motion.Parent(node) is null)
                        track = track with { Places = [.. turns.Select((t, i) => of[0].Place + Vector3.Transform(new Vector3(0, rises[i], 0), Quaternion.Conjugate(t)))] };
                    tracks[joint.Transform] = track;
                }
                return ModClip.Write(_scene, joints, "Die", turns.Length, tracks);
            }
        }

        /// <summary>Has what it has do for what it hasn't, where something near enough does.</summary>
        private List<ModelClip> Shared(List<ModelClip> clips)
        {
            var lacking = new List<string>();
            var any = clips.FindIndex(c => c.Key == ModelWords.KeyOf(ModelWords.AnyAttack) && c.For.Count == 0);
            if (any < 0)
                any = clips.FindIndex(c => c.For.Any(r => IsAttack(r)));
            for (var attack = ModelWords.FirstAttack; attack <= ModelWords.LastAttack && any >= 0; attack++)
                Give(attack, any);
            if (any < 0)
                _says.Add("It has no Attack, so if it fights, it strikes as it stands.");
            Give(ModelWords.Walk, Of(ModelWords.Run), "It has no Walk, so it runs.");
            Give(ModelWords.Run, Of(ModelWords.Walk), "It has no Run, so it walks.");
            Give(ModelWords.Sneak, Of(ModelWords.Walk));
            Give(ModelWords.Cast, new[] { Of(ModelWords.Gesture), Of(ModelWords.Talk), any }.FirstOrDefault(i => i >= 0, -1));
            foreach (var (number, name) in new[] { (ModelWords.Talk, "Talk"), (ModelWords.Hit, "Hit") })
            {
                if (Of(number) < 0)
                    lacking.Add(name);
            }
            if (lacking.Count > 0)
                _says.Add($"It has no {string.Join(" and no ", lacking)}, so it goes on standing then.");
            return clips;

            static bool IsAttack(RecordId request) => request.Namespace == RecordId.BaseNamespace && Requests.Number(request) is >= ModelWords.FirstAttack and <= ModelWords.LastAttack;

            int Of(int number) => clips.FindIndex(c => c.For.Contains(Requests.Id(number)));

            void Give(int number, int to, string? says = null)
            {
                if (to < 0 || Of(number) >= 0)
                    return;
                clips[to] = clips[to] with { For = [.. clips[to].For, Requests.Id(number)] };
                if (says is not null && clips.Any(c => c.Name is not null && c.For.Contains(Requests.Id(number))))
                    _says.Add(says);
            }
        }

        private void Measure(Vector3 least, Vector3 most)
        {
            if (_height is < 0.2f or > 12)
            {
                var by = _height > 0 ? Person / _height : 1;
                _notes.Add(string.Create(CultureInfo.InvariantCulture, $"It's {_height:0.###} units tall, where a person is about {Person}: check its scale. {(_height > 0 ? $"To make it a person's, scale the whole of it by {by:G3} in Blender, armature and all, and apply that (Ctrl+A, Scale)." : "")}").Trim());
            }
            else if (MathF.Abs(least.Y) > 0.06f * _height)
            {
                _notes.Add(string.Create(CultureInfo.InvariantCulture, $"It stands {MathF.Abs(least.Y):0.##} {(least.Y > 0 ? "above" : "in")} the ground, which is at 0 in Blender. Move the whole of it, unless it's meant to."));
            }
        }

        // ---- Its face ----------------------------------------------------------------------------------------------------

        private readonly JsonObject _facePoses = [];

        /// <summary>The nodes whose shape keys are kept, with each one's names and how much of it there is at rest.</summary>
        private IEnumerable<(int Node, IReadOnlyList<(string Name, float Still)> Shapes)> Shaped => _meshOf.Keys.Order().Select(n => (n, _motion.ShapesOf(n))).Where(n => n.Item2.Count > 0);

        private void HaveShapes(JsonNode made, int node)
        {
            if (_motion.ShapesOf(node) is not { Count: > 0 } shapes)
                return;
            var extras = made["extras"]!;
            extras[ExtrasKeys.Shapes] = new JsonArray([.. shapes.Select(s => (JsonNode)s.Name)]);
            extras[ExtrasKeys.ShapeRest] = new JsonArray([.. shapes.Select(s => (JsonNode)s.Still)]);
        }

        /// <summary>How much there is of each shape key at some times of what's played, a value for each or one for all of them, but for those that are at rest all along. Where two meshes have one by the same name it's as the more moved of them.</summary>
        private Dictionary<string, float[]> Shapes(IReadOnlyList<float> times)
        {
            var all = new Dictionary<string, (float Still, float[] Values)>();
            foreach (var (node, shapes) in Shaped)
            {
                for (var s = 0; s < shapes.Count; s++)
                {
                    var (name, rest) = shapes[s];
                    var values = times.Select(t => _motion.Weight(node, s, t)).ToArray();
                    if (!all.TryGetValue(name, out var had) || Most(values, rest) > Most(had.Values, had.Still))
                        all[name] = (had.Values is null ? rest : had.Still, values);
                }
            }
            return all.Where(a => Most(a.Value.Values, a.Value.Still) > 1e-4f).ToDictionary(a => a.Key, a => a.Value.Values.All(v => v == a.Value.Values[0]) ? [a.Value.Values[0]] : a.Value.Values);

            static float Most(float[] values, float rest) => values.Max(v => MathF.Abs(v - rest));
        }

        /// <summary>
        /// Takes the poses of a face out of its animations: what's named for an expression, or for a face, or is a single frame that moves nothing but the face. One that's longer has the pose it's the furthest gone at.
        /// </summary>
        private List<(string Name, JsonObject Animation, HashSet<int> Moves)> OffTheFace(List<(string Name, JsonObject Animation, HashSet<int> Moves)> all)
        {
            var head = _places.Where(p => p.Value.Contains(ModelWords.Head) && !IsEmpty(p.Key)).Select(p => (int?)p.Key).MinBy(n => _numberOf[n!.Value]);
            var face = _numberOf.Keys.Where(n => head is { } h && _motion.Above(n).Contains(h) && !ModelWords.IsEye(_motion.Name(n))).ToHashSet();
            var eyes = _numberOf.Keys.Where(n => ModelWords.IsEye(_motion.Name(n))).ToHashSet();
            var rest = _numberOf.Keys.ToDictionary(n => n, n => _motion.At(n, 0));
            var kept = new List<(string, JsonObject, HashSet<int>)>();
            // One that's for the armature and the mesh's shape keys may be an animation of each.
            foreach (var group in all.GroupBy(a => string.Join(' ', ModelWords.Of(a.Name))))
            {
                var (name, saysFace) = (group.First().Name, Expressions.SaysFace(group.First().Name));
                var isNamed = _expressions.Any(e => Expressions.Named(e.Request, e.Label, [name]).Count > 0);
                var isRequest = ModelWords.For(name, _labels) is not null;
                _motion.Play(group.Select(a => a.Animation));
                var keys = _motion.Channels.Values.SelectMany(c => c.Values).ToList();
                var (first, last) = (keys.Min(c => c.Times[0]), keys.Max(c => c.Times[^1]));
                var isOne = last - first < 1e-3f;
                // Most animations are for something else altogether, and needn't be looked through.
                if (isRequest && !saysFace || !isOne && !isNamed && !saysFace)
                {
                    kept.AddRange(group);
                    continue;
                }
                const int Looks = 600;
                var times = Enumerable.Range(0, (int)Math.Clamp((last - first) * SceneNames.AnimationSamplesPerSecond + 1, 1, Looks)).Select(i => first + i / (float)SceneNames.AnimationSamplesPerSecond).ToList();
                var moved = new HashSet<int>();
                var (most, when) = (-1f, first);
                foreach (var time in times)
                {
                    var far = Shaped.SelectMany(n => n.Shapes.Select((s, i) => MathF.Abs(_motion.Weight(n.Node, i, time) - s.Still))).Sum();
                    foreach (var node in _numberOf.Keys)
                    {
                        if (Off(_motion.At(node, time), rest[node]) is > 1e-3f and var off)
                        {
                            moved.Add(node);
                            far += face.Contains(node) ? off : 0;
                        }
                    }
                    if (far > most + 1e-4f)
                        (most, when) = (far, time);
                }
                var isFace = moved.All(n => face.Contains(n) || eyes.Contains(n));
                if (!(saysFace && (isFace || !isRequest) || isNamed && (isOne || isFace) || isOne && isFace && !isRequest))
                {
                    kept.AddRange(group);
                    continue;
                }
                var bones = new JsonObject();
                foreach (var node in moved.Where(face.Contains).OrderBy(n => _numberOf[n]))
                {
                    var (at, stands) = (_motion.At(node, when), rest[node]);
                    if (Off(at, stands) <= 1e-3f)
                        continue;
                    var turn = Quaternion.Normalize(Quaternion.Inverse(stands.Rotation) * at.Rotation);
                    var size = new Vector3(Ratio(at.Scale.X, stands.Scale.X), Ratio(at.Scale.Y, stands.Scale.Y), Ratio(at.Scale.Z, stands.Scale.Z));
                    bones[SceneNames.Transform(_numberOf[node])] = new JsonArray([.. new[] { at.Place.X - stands.Place.X, at.Place.Y - stands.Place.Y, at.Place.Z - stands.Place.Z, turn.X, turn.Y, turn.Z, turn.W, size.X, size.Y, size.Z }.Select(v => (JsonNode)v)]);
                }
                var shapes = Shapes([when]).ToDictionary(s => s.Key, s => s.Value[0] - Shaped.SelectMany(n => n.Shapes).First(n => n.Name == s.Key).Still);
                if (bones.Count == 0 && shapes.Count == 0)
                {
                    _notes.Add($"Its {name} moves nothing of its face, so it's left out: {(head is null ? "it has no bone called head, which the face's would be under" : $"what's under {_motion.Name(head.Value)}, but for the eyes, and shape keys are its face")}.");
                    continue;
                }
                if (moved.Any(n => !face.Contains(n)))
                    _notes.Add($"Its {name} moves {Listed([.. moved.Where(n => !face.Contains(n)).Select(_motion.Name)])} too, which an expression leaves alone: the head and the eyes go where they're told to look, and the rest does what it's doing.");
                _facePoses[name] = new JsonObject { ["bones"] = bones, ["shapes"] = new JsonObject([.. shapes.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)s.Value))]) };
            }
            _motion.Play([]);
            return kept;

            static float Ratio(float a, float b) => MathF.Abs(b) < 1e-6f ? 1 : a / b;

            static float Off(GltfPose a, GltfPose b) => Vector3.Distance(a.Place, b.Place) + Vector3.Distance(a.Scale, b.Scale) + 2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(a.Rotation, b.Rotation)), 0, 1));
        }

        private static string Listed(IReadOnlyList<string> names)
        {
            const int Most = 6;
            return names.Count <= Most ? string.Join(", ", names) : $"{string.Join(", ", names.Take(Most))} and {names.Count - Most} more";
        }

        /// <summary>Tells what there is of a face: its expressions, by what, what of its shape keys is none, and the eyes it looks with.</summary>
        private void SayFace()
        {
            var shapes = Shaped.SelectMany(n => n.Shapes.Select(s => s.Name)).Distinct().ToList();
            var found = Expressions.Of(_expressions, shapes, [.. _facePoses.Select(p => p.Key)]).ToList();
            if (found.Count > 0)
                _says.Add($"Its face can be told to {string.Join(", ", found.Select(f => $"{_expressions.First(e => e.Request == f.Expression).Label} ({string.Join(", ", f.Shapes.Concat(f.Poses).Distinct())})"))}.{(found.Any(f => f.Expression == Expressions.Blink) ? " It blinks by itself." : "")}");
            var used = found.SelectMany(f => f.Shapes.Concat(f.Poses)).ToHashSet();
            if (shapes.Where(s => !used.Contains(s)).ToList() is { Count: > 0 } others)
                _says.Add($"Its shape {(others.Count == 1 ? "key" : "keys")} {Listed(others)} {(others.Count == 1 ? "isn't" : "aren't")} named for an expression, so only an animation moves {(others.Count == 1 ? "it" : "them")}, or an expression that its actor says is made of {(others.Count == 1 ? "it" : "them")}.");
            foreach (var other in _facePoses.Select(p => p.Key).Where(p => !used.Contains(p)))
                _says.Add($"Its {other} is a pose of its face, and no expression is called that: one of your mod's would be, or its actor can say which it's for.");
            if (_numberOf.Keys.Select(_motion.Name).Where(ModelWords.IsEye).ToList() is { Count: > 0 } eyes)
                _says.Add(_places.Values.Any(p => p.Contains(ModelWords.Head)) ? $"It looks at things with {string.Join(" and ", eyes)}, its head coming after." : $"It has {string.Join(" and ", eyes)}, but no bone called head, so it can't be told to look.");
        }

        // ---- The file ----------------------------------------------------------------------------------------------------

        private JsonArray Nodes(Dictionary<int, Matrix4x4> standing)
        {
            var nodes = new JsonArray { new JsonObject { ["name"] = SceneNames.Transform(SceneJoints.Root), ["extras"] = new JsonObject { [ExtrasKeys.Transform] = SceneJoints.Root } } };
            var children = new Dictionary<int, JsonArray> { [0] = [] };
            foreach (var (node, number) in _numberOf)
            {
                var pose = _motion.At(node, 0);
                var at = number - SceneJoints.Root;
                var made = new JsonObject
                {
                    ["name"] = SceneNames.Transform(number), ["translation"] = GlbParts.Json(pose.Place), ["rotation"] = GlbParts.Json(pose.Rotation), ["scale"] = GlbParts.Json(pose.Scale),
                    ["extras"] = new JsonObject { [ExtrasKeys.Transform] = number, [ExtrasKeys.Bone] = _motion.Name(node) },
                };
                if (_meshOf.TryGetValue(node, out var mesh) && _motion.Nodes[node]!["skin"] is null)
                {
                    made["mesh"] = Mesh([.. _drawn["meshes"]![mesh]!["primitives"]!.AsArray().Select(p => p!.AsObject()).Select(p =>
                    {
                        var attributes = p["attributes"]!.AsObject();
                        return Surface(p, new JsonObject([.. attributes.Where(a => !a.Key.Contains("S_", StringComparison.Ordinal)).Select(a => KeyValuePair.Create(a.Key, (JsonNode?)Copy((int)a.Value!)))]),
                            OrdinaryModel.Whole(_root["accessors"]![(int)attributes["POSITION"]!]!["count"])!.Value, p["targets"] is not null && OrdinaryModel.Whole(attributes["NORMAL"]) is { } normals ? _source.Floats(normals) : null, Matrix4x4.Identity, Matrix4x4.Identity);
                    })]);
                    HaveShapes(made, node);
                }
                nodes.Add(made);
                children[at] = [];
                children[_motion.Parent(node) is { } parent ? _numberOf[parent] - SceneJoints.Root : 0].Add(at);
            }
            foreach (var (locator, node) in Chosen())
            {
                var place = Locator(locator, node, standing);
                children[_numberOf[node] - SceneJoints.Root].Add(nodes.Count);
                nodes.Add(new JsonObject { ["name"] = SceneNames.Locator(locator), ["translation"] = GlbParts.Json(place.Place), ["rotation"] = GlbParts.Json(place.Rotation), ["scale"] = GlbParts.Json(place.Scale) });
            }
            foreach (var (at, under) in children.Where(c => c.Value.Count > 0))
                nodes[at]!["children"] = under;
            for (var s = 0; s < _skins.Count; s++)
            {
                var skin = _skins[s];
                nodes.Add(new JsonObject
                {
                    ["name"] = string.Create(CultureInfo.InvariantCulture, $"skin {s}"), ["mesh"] = Mesh(skin.Primitives),
                    ["extras"] = new JsonObject
                    {
                        [ExtrasKeys.Joints] = new JsonArray([.. skin.Joints.Select(j => (JsonNode)(j < 0 ? SceneJoints.Root : _numberOf[j]))]),
                        [ExtrasKeys.Binds] = new JsonArray([.. skin.Binds.Select(b => (JsonNode)new JsonArray(b.M11, b.M12, b.M13, b.M21, b.M22, b.M23, b.M31, b.M32, b.M33, b.M41, b.M42, b.M43))]),
                    },
                });
                HaveShapes(nodes[^1]!, skin.Node);
            }
            return nodes;
        }

        private int Mesh(List<JsonObject> primitives)
        {
            var meshes = _glb.List("meshes");
            meshes.Add(new JsonObject { ["primitives"] = new JsonArray([.. primitives]) });
            return meshes.Count - 1;
        }

        /// <summary>The node for each place there is, an empty before a bone, and the one nearest the top of those that say the same.</summary>
        private IEnumerable<(int Locator, int Node)> Chosen()
        {
            var found = new List<(int, int)>();
            for (var locator = 0; locator < SceneSkeleton.Locators; locator++)
            {
                var those = _places.Where(p => p.Value.Contains(locator)).Select(p => p.Key).ToList();
                if (those.Count > 0)
                    found.Add((locator, those.OrderBy(n => IsEmpty(n) ? 0 : 1).ThenByDescending(n => _places[n].Count == 1).ThenBy(n => _motion.Above(n).Count()).ThenBy(n => _numberOf[n]).First()));
            }
            var has = found.Select(f => f.Item1).ToHashSet();
            _says.Add(has.Contains(ModelWords.Hand) ? $"What it holds goes at {_motion.Name(found[0].Item2)}." : "It has nowhere to hold anything: an empty called weapon, or a bone called hand.R, would be it.");
            if (!has.Contains(ModelWords.Head))
                _says.Add("It has no head that can be told, where the lasting spells on it show: a bone, a part or an empty called head would be it.");
            return found;
        }

        private bool IsEmpty(int node) => _motion.Nodes[node]!["mesh"] is null && !(_root["skins"] as JsonArray ?? []).Any(s => s!["joints"]!.AsArray().Any(j => OrdinaryModel.Whole(j) == node));

        /// <summary>
        /// Where something is held, in what it's held by. An empty is as its author put it, a weapon's blade up its Z. A bone says only where, as which way it lies is a matter of how it was drawn, so what's held there is turned
        /// as it should be when the model stands: a weapon pointing ahead, a shield facing out, a bow upright.
        /// </summary>
        private GltfPose Locator(int locator, int node, Dictionary<int, Matrix4x4> standing)
        {
            var world = standing[node];
            if (!Matrix4x4.Decompose(world, out var size, out _, out var place) || !Matrix4x4.Invert(world, out var back) || size is { X: 0 } or { Y: 0 } or { Z: 0 })
                return GltfPose.None;
            if (IsEmpty(node))
                return GltfPose.None with { Scale = Vector3.One / size };
            if (locator != ModelWords.Head)
            {
                // The middle of what the bone moves is the fist, where the bone itself is the wrist.
                var points = Points(standing);
                var own = Enumerable.Range(0, points.Length).Where(i => _all[i] is var (v, nodes, _) && nodes[v.A] == node && v.Weights.X > 0.6f).Select(i => points[i]).ToArray();
                if (own.Length > 0)
                    place = Mean(own);
            }
            var held = SceneHands.Standing(locator) * Matrix4x4.CreateTranslation(place) * back;
            return Matrix4x4.Decompose(held, out var scale, out var turn, out var at) ? new GltfPose(at, turn, scale) : GltfPose.None with { Scale = Vector3.One / size };
        }

        private void Fill(JsonArray nodes)
        {
            var root = _glb.Root;
            root["nodes"] = nodes;
            root["scene"] = 0;
            root["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray([0, .. Enumerable.Range(nodes.Count - _skins.Count, _skins.Count).Select(i => (JsonNode)i)]) });
            if (_facePoses.Count > 0)
                root["scenes"]![0]!["extras"] = new JsonObject { [ExtrasKeys.FacePoses] = _facePoses };
            root["materials"] = _drawn["materials"]!.DeepClone();
            foreach (var plain in new[] { "textures", "samplers", "extensionsUsed" })
            {
                if (_drawn[plain] is { } list)
                    root[plain] = list.DeepClone();
            }
            if (_drawn["images"] is JsonArray images)
            {
                root["images"] = new JsonArray([.. images.Select((image, i) =>
                {
                    var made = image!.DeepClone();
                    made["bufferView"] = _glb.AddView(Picture((int)image["bufferView"]!));
                    return made;
                })]);
            }
        }

        private ReadOnlySpan<byte> Picture(int view)
        {
            var from = _root["bufferViews"]![view]!;
            return _bin.AsSpan(OrdinaryModel.Whole(from["byteOffset"]) ?? 0, OrdinaryModel.Whole(from["byteLength"])!.Value);
        }
    }
}
