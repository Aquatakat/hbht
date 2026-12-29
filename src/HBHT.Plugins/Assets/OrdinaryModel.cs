using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Assets;

/// <summary>
/// A still model in a glTF that the importer didn't write, such as Blender's export (docs/systems/plugins.md#models). <see cref="Read"/> makes of it a glTF
/// that every reader here and in the views takes, with only what's drawn left in: nodes, faces, and each material's colour, texture and blending.
/// What it can't draw right it refuses, as an <see cref="InvalidDataException"/> in words for the model's author; what it only leaves out,
/// <see cref="Notes"/> says.
/// </summary>
public static class OrdinaryModel
{
    /// <summary>What the importer signs its glTFs with, which are read as they are.</summary>
    public const string Importer = "hbht HBHT.Rom";

    /// <summary>What <see cref="Read"/> signs what it makes with, which the views draw as an ordinary model (<c>N64Material</c>).</summary>
    public const string Generator = "hbht ordinary model";

    private const int Float = 5126, UnsignedByte = 5121, UnsignedShort = 5123, UnsignedInt = 5125, Faces = 4;
    private const uint Magic = 0x46546C67, JsonChunk = 0x4E4F534A, BinaryChunk = 0x004E4942;
    private const int DeepestNode = 200;

    /// <summary>Whether a glTF is the importer's, by its generator.</summary>
    public static bool IsImporters(JsonElement root) => GeneratorOf(root) == Importer;

    /// <summary>Whether a glTF is what's made of an artist's: by <see cref="Read"/>, or by <see cref="MovingModel"/> of one that moves.</summary>
    public static bool IsOrdinary(JsonElement root) => GeneratorOf(root) is Generator or MovingModel.Generator;

    /// <summary>What a glTF says wrote it.</summary>
    internal static string? GeneratorOf(JsonElement root) =>
        root.TryGetProperty("asset", out var asset) && asset.ValueKind == JsonValueKind.Object && asset.TryGetProperty("generator", out var by) && by.ValueKind == JsonValueKind.String ? by.GetString() : null;

    /// <summary>A scene's file as its readers take it: an importer's as it is, and any other's made ready. One that can't be drawn is an <see cref="InvalidDataException"/>.</summary>
    public static byte[] ReadFile(string path) => Read(File.ReadAllBytes(path));

    /// <inheritdoc cref="ReadFile"/>
    public static byte[] Read(byte[] glb) => SaysImporter(glb) ? glb : Guarded(() =>
    {
        var (root, bin) = Open(glb);
        return IsReady(root) ? glb : new Reader(root, bin, []).Made();
    });

    /// <summary>Whether a file is read as it is: the importer's, or a moving model's, which was made ready as it was brought in.</summary>
    private static bool IsReady(JsonObject root) => (string?)root["asset"]?["generator"] is Importer or MovingModel.Generator;

    /// <summary>
    /// What an artist's model draws, for <see cref="MovingModel"/> to put on what moves it: its materials and pictures as <see cref="Read"/> makes them, and the mesh there of each node that has one. Those an armature
    /// moves have its joints and weights still.
    /// </summary>
    internal static (JsonObject Made, IReadOnlyDictionary<int, int> MeshOf, IReadOnlySet<int> Seen) Drawn(JsonObject root, byte[] bin, List<string> notes) => new Reader(root, bin, notes, moves: true).Drawn();

    /// <summary>
    /// Whether a file begins as every one of the importer's does, with who wrote it, so that the base game's thousand and more aren't read twice. One with it elsewhere is found by reading it.
    /// </summary>
    private static bool SaysImporter(ReadOnlySpan<byte> glb) => glb.StartsWith("glTF"u8) && glb.Length > 20 && glb[20..Math.Min(glb.Length, 120)].IndexOf("\"generator\":\"hbht HBHT.Rom\""u8) >= 0;

    /// <summary>What <see cref="Read"/> leaves out of a model that it takes, a sentence each.</summary>
    public static IReadOnlyList<string> Notes(byte[] glb)
    {
        try
        {
            return Guarded<IReadOnlyList<string>>(() =>
            {
                var (root, bin) = Open(glb);
                if (IsReady(root))
                    return root["asset"]!["extras"]?["notes"] is JsonArray said ? [.. said.Select(n => (string)n!)] : [];
                var notes = new List<string>();
                new Reader(root, bin, notes).Made();
                return [.. notes.Distinct()];
            });
        }
        catch (InvalidDataException)
        {
            // Its problem says what's wrong with it.
            return [];
        }
    }

    /// <summary>
    /// A glTF, binary or as text with its files beside it, as one binary file that needs no other: its buffers and images are put inside. Nothing else of it is changed.
    /// </summary>
    /// <param name="beside">Reads a file it names, by the path from its own folder, or gives null where there's none.</param>
    public static byte[] Pack(byte[] file, Func<string, byte[]?> beside) => Guarded(() =>
    {
        JsonObject root;
        byte[] bin;
        if (file.AsSpan().StartsWith("glTF"u8))
            (root, bin) = Open(file);
        else
        {
            try
            {
                root = JsonNode.Parse(PluginJson.WithoutMark(file).Span) as JsonObject ?? throw new InvalidDataException("It isn't a glTF.");
            }
            catch (JsonException)
            {
                throw new InvalidDataException("It isn't a glTF: a model is a .glb, or a .gltf with the files it names beside it.");
            }
            CheckVersion(root);
            bin = [];
        }
        var buffers = root["buffers"] as JsonArray ?? [];
        var images = root["images"] as JsonArray ?? [];
        if (file.AsSpan().StartsWith("glTF"u8) && buffers.Skip(1).All(b => b is null) && (buffers.Count == 0 || buffers[0]!["uri"] is null) && images.All(i => i!["uri"] is null))
            return file;

        var made = new MemoryStream();
        var starts = new List<int>();
        foreach (var (buffer, index) in buffers.Select((b, i) => (b!, i)))
        {
            starts.Add(Put(buffer["uri"] is null && index == 0 ? bin : Bytes((string?)buffer["uri"], "geometry")));
        }
        var views = root["bufferViews"] as JsonArray;
        if (views is null)
            root["bufferViews"] = views = [];
        foreach (var view in views)
        {
            view!["byteOffset"] = (Whole(view["byteOffset"]) ?? 0) + starts[Whole(view["buffer"]) ?? 0];
            view["buffer"] = 0;
        }
        foreach (var image in images.Where(i => i!["uri"] is not null))
        {
            var bytes = Bytes((string?)image!["uri"], "image");
            var o = image.AsObject();
            o.Remove("uri");
            o["mimeType"] = ImageHeader.IsJpeg(bytes) ? "image/jpeg" : "image/png";
            var at = Put(bytes);
            o["bufferView"] = views.Count;
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = at, ["byteLength"] = bytes.Length });
        }
        root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = (int)made.Length });
        return Written(root, made.ToArray());

        int Put(byte[] bytes)
        {
            while (made.Length % 4 != 0)
                made.WriteByte(0);
            var at = (int)made.Length;
            made.Write(bytes);
            return at;
        }

        byte[] Bytes(string? uri, string what)
        {
            if (uri is null)
                throw new InvalidDataException($"It has no {what} where it says there is some.");
            if (Data(uri) is { } inside)
                return inside;
            var path = Uri.UnescapeDataString(uri).Replace('\\', '/');
            if (path.Contains(':', StringComparison.Ordinal) || path.StartsWith('/') || path.Split('/').Contains(".."))
                throw new InvalidDataException($"It names \"{path}\", which isn't in its own folder. Put the file beside it, or export it as one .glb.");
            return beside(path) ?? throw new InvalidDataException($"It needs {path} beside it, which isn't there. Export it as one .glb, or bring its files along.");
        }
    });

    /// <summary>What a <c>data:</c> address holds, or null for one that's a file's.</summary>
    private static byte[]? Data(string uri)
    {
        if (!uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return null;
        var comma = uri.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("It has data in it that isn't base64. Export it as one .glb.");
        return Convert.FromBase64String(uri[(comma + 1)..]);
    }

    // ---- The file --------------------------------------------------------------------------------------------------------

    internal static (JsonObject Root, byte[] Bin) Open(byte[] glb)
    {
        if (glb.Length < 20 || BinaryPrimitives.ReadUInt32LittleEndian(glb) != Magic)
        {
            throw new InvalidDataException(glb.AsSpan().TrimStart(" \t\r\n"u8).StartsWith("{"u8)
                ? "It's a glTF as text, which a mod can't have by itself: bring it in with the editor or mod bring, which puts its files in it, or export it as glTF Binary (.glb)."
                : $"It isn't a model: it's {ImageHeader.Kind(glb)}. A model is a glTF Binary (.glb).");
        }
        if (BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(4)) != 2)
            throw new InvalidDataException("It's an old version of glTF. Export it again as glTF 2.0.");
        JsonObject? root = null;
        byte[] bin = [];
        for (var at = 12; at + 8 <= glb.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(at));
            var type = BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(at + 4));
            if (length > glb.Length - at - 8)
                throw new InvalidDataException("It's cut short: its file ends before the model does. Export or copy it again.");
            var chunk = glb.AsSpan(at + 8, (int)length);
            if (type == JsonChunk && root is null)
                root = JsonNode.Parse(chunk) as JsonObject;
            else if (type == BinaryChunk && bin.Length == 0)
                bin = chunk.ToArray();
            at += 8 + (int)length;
        }
        if (root is null)
            throw new InvalidDataException("It has no glTF in it. Export it again.");
        CheckVersion(root);
        return (root, bin);
    }

    private static void CheckVersion(JsonObject root)
    {
        if ((string?)root["asset"]?["version"] is not { } version || !version.StartsWith("2.", StringComparison.Ordinal))
            throw new InvalidDataException("It isn't glTF 2.0. Export it again as glTF 2.0.");
    }

    internal static byte[] Written(JsonObject root, byte[] bin)
    {
        var json = Encoding.UTF8.GetBytes(root.ToJsonString());
        var (jsonLength, binLength) = ((json.Length + 3) & ~3, (bin.Length + 3) & ~3);
        var made = new byte[20 + jsonLength + 8 + binLength];
        BinaryPrimitives.WriteUInt32LittleEndian(made, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(made.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(made.AsSpan(8), made.Length);
        BinaryPrimitives.WriteInt32LittleEndian(made.AsSpan(12), jsonLength);
        BinaryPrimitives.WriteUInt32LittleEndian(made.AsSpan(16), JsonChunk);
        made.AsSpan(20, jsonLength).Fill((byte)' ');
        json.CopyTo(made, 20);
        BinaryPrimitives.WriteInt32LittleEndian(made.AsSpan(20 + jsonLength), binLength);
        BinaryPrimitives.WriteUInt32LittleEndian(made.AsSpan(24 + jsonLength), BinaryChunk);
        bin.CopyTo(made, 28 + jsonLength);
        return made;
    }

    /// <summary>Does something with a file that may be put together in any way at all: what's thrown where it isn't a glTF's way is an <see cref="InvalidDataException"/> too.</summary>
    internal static T Guarded<T>(Func<T> work)
    {
        try
        {
            return work();
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException or NullReferenceException or KeyNotFoundException or IndexOutOfRangeException
            or OverflowException or InvalidCastException)
        {
            throw new InvalidDataException("Its glTF isn't put together as one should be. Export it again.", e);
        }
    }

    internal static int? Whole(JsonNode? number) => number is null ? null
        : number.GetValueKind() == JsonValueKind.Number ? checked((int)double.Parse(number.ToJsonString(), CultureInfo.InvariantCulture)) : throw new FormatException();

    // ---- Making it ready -------------------------------------------------------------------------------------------------

    /// <summary>What refuses a model that says it can't be read without one of these, by how the author gets rid of it.</summary>
    private static string Needs(string extension) => extension switch
    {
        "KHR_draco_mesh_compression" => "It's compressed (Draco). Export it again with Compression off.",
        "EXT_meshopt_compression" or "KHR_meshopt_compression" or "KHR_mesh_quantization" => "It's been made smaller by a tool (gltfpack or the like) in a way the game doesn't read. Use the model as it was before.",
        "EXT_texture_webp" or "KHR_texture_basisu" or "MSFT_texture_dds" or "EXT_texture_avif" => "Its images are of a kind the game doesn't read. Export it with PNG or JPEG images.",
        "EXT_mesh_gpu_instancing" => "Its copies are GPU instances. Export it again with those off.",
        _ => $"It needs {extension}, which the game doesn't have.",
    };

    private static readonly HashSet<string> Unread =
        ["KHR_draco_mesh_compression", "EXT_meshopt_compression", "KHR_meshopt_compression", "KHR_mesh_quantization", "KHR_texture_basisu", "EXT_mesh_gpu_instancing"];

    private sealed class Reader(JsonObject root, byte[] bin, List<string> notes, bool moves = false)
    {
        private readonly JsonArray _nodes = [], _meshes = [], _materials = [], _textures = [], _images = [];
        private readonly Dictionary<int, int> _meshOf = [], _imageOf = [];
        private readonly Dictionary<int, (int Index, int Uv, bool Textured)> _materialOf = [];
        private readonly HashSet<int> _seen = [];
        private readonly Dictionary<int, int> _drawn = [];
        private int? _plain;
        private long _faces;
        private Vector3 _least = new(float.MaxValue), _most = new(float.MinValue);

        public (JsonObject, IReadOnlyDictionary<int, int>, IReadOnlySet<int>) Drawn()
        {
            var made = Root();
            return (made, _drawn, _seen);
        }

        public byte[] Made() => Written(Root(), bin);

        private JsonObject Root()
        {
            foreach (var needed in List(root, "extensionsRequired").Select(e => (string)e!))
            {
                // A material that needs an extension is drawn by the rest of it.
                if (!needed.StartsWith("KHR_materials_", StringComparison.Ordinal) && needed is not ("KHR_texture_transform" or "KHR_lights_punctual"))
                    throw new InvalidDataException(Needs(needed));
            }
            if (List(root, "extensionsUsed").Select(e => (string)e!).FirstOrDefault(Unread.Contains) is { } used)
                throw new InvalidDataException(Needs(used));
            if (List(root, "buffers").Any(b => b!["uri"] is not null) || List(root, "images").Any(i => i!["uri"] is not null))
                throw new InvalidDataException("It has files outside it, which a mod's model can't: bring it in with the editor or mod bring, which puts them in it, or export it as glTF Binary (.glb).");

            var scenes = List(root, "scenes");
            var top = scenes.Count > 0 ? List(scenes[Whole(root["scene"]) ?? 0]!.AsObject(), "nodes").Select(n => Whole(n)!.Value).ToList()
                : [.. Enumerable.Range(0, List(root, "nodes").Count).Except(List(root, "nodes").SelectMany(n => List(n!.AsObject(), "children")).Select(c => Whole(c)!.Value))];
            var roots = new JsonArray([.. top.Select(n => (JsonNode)Node(n, Matrix4x4.Identity, 0))]);
            if (_faces == 0)
                throw new InvalidDataException("There's nothing in it to draw: it has no mesh with faces. Check that what you exported was selected and visible.");

            if (!moves && List(root, "animations").Count > 0)
                notes.Add("Its animations aren't played, as it was copied here as it is. For one that moves, bring it in with the editor or mod bring, which makes it an actor.");
            if (!moves && List(root, "skins").Count > 0)
                notes.Add("It has an armature that moves none of it, which is left out.");
            var size = _most - _least;
            var longest = Math.Max(size.X, Math.Max(size.Y, size.Z));
            if (!moves && longest is (< 0.05f or > 400))
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"It's {longest:0.###} units at its longest, where a person is about 1.7 tall: check its scale."));

            var made = new JsonObject
            {
                ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = Generator },
                ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = roots }), ["nodes"] = _nodes, ["meshes"] = _meshes, ["materials"] = _materials,
                ["accessors"] = root["accessors"]!.DeepClone(), ["bufferViews"] = root["bufferViews"]!.DeepClone(), ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length }),
            };
            if (_textures.Count > 0)
            {
                (made["textures"], made["images"]) = (_textures, _images);
                if (root["samplers"] is { } samplers)
                    made["samplers"] = samplers.DeepClone();
            }
            if (_materials.Any(m => m!["extensions"] is not null))
                made["extensionsUsed"] = new JsonArray("KHR_materials_unlit");
            return made;
        }

        private static JsonArray List(JsonObject of, string name) => of[name] as JsonArray ?? [];

        private int Node(int index, Matrix4x4 parent, int depth)
        {
            var node = root["nodes"]![index]!.AsObject();
            if (!_seen.Add(index) || depth > DeepestNode)
                throw new InvalidDataException("Its objects are inside each other in a way that never ends. Export it again.");
            var made = new JsonObject();
            // The names the importer gives nodes mean something to the game (SceneNames), a locator's to an author too.
            var name = (string?)node["name"] ?? "";
            made["name"] = SceneNames.TryLocator(name, out _) ? name : string.Create(CultureInfo.InvariantCulture, $"node {index}");
            foreach (var part in new[] { "matrix", GlbReader.Translation, GlbReader.Rotation, GlbReader.Scale })
            {
                if (node[part] is not JsonArray values)
                    continue;
                if (values.Count != part switch { "matrix" => 16, GlbReader.Rotation => 4, _ => 3 } || values.Any(v => !float.IsFinite(v!.GetValue<float>())))
                    throw new InvalidDataException("One of its objects isn't anywhere: its place, turn or size isn't a number. Apply its transforms and export it again.");
                made[part] = values.DeepClone();
            }
            using var element = JsonDocument.Parse(made.ToJsonString());
            var world = SceneMesh.Local(element.RootElement) * parent;
            if (Whole(node["mesh"]) is { } mesh)
            {
                if (node["skin"] is not null && !moves)
                    throw new InvalidDataException("It's moved by an armature, so it has to be made ready for the game: bring it in with the editor or mod bring, rather than copying it here.");
                if (Mesh(mesh, world) is { } drawn)
                    made["mesh"] = _drawn[index] = drawn;
            }
            var at = _nodes.Count;
            _nodes.Add(made);
            var children = List(node, "children");
            if (children.Count > 0)
                made["children"] = new JsonArray([.. children.Select(c => (JsonNode)Node(Whole(c)!.Value, world, depth + 1))]);
            if (node["camera"] is not null || node["extensions"]?["KHR_lights_punctual"] is not null)
                notes.Add("Its cameras and lights are left out.");
            return at;
        }

        private int? Mesh(int index, Matrix4x4 world)
        {
            var mesh = root["meshes"]![index]!.AsObject();
            if (!_meshOf.TryGetValue(index, out var at))
            {
                var primitives = new JsonArray();
                foreach (var primitive in List(mesh, "primitives"))
                {
                    if (Primitive(primitive!.AsObject()) is { } drawn)
                        primitives.Add(drawn);
                }
                at = primitives.Count == 0 ? -1 : _meshes.Count;
                if (at >= 0)
                    _meshes.Add(new JsonObject { ["primitives"] = primitives });
                _meshOf[index] = at;
            }
            if (at < 0)
                return null;
            foreach (var primitive in _meshes[at]!["primitives"]!.AsArray())
            {
                var positions = Accessor(Whole(primitive!["attributes"]!["POSITION"])!.Value, "POSITION");
                _faces += (Whole(primitive["indices"]) is { } i ? Accessor(i, "indices").Count : positions.Count) / 3;
                foreach (var corner in Corners(positions))
                {
                    var p = Vector3.Transform(corner, world);
                    (_least, _most) = (Vector3.Min(_least, p), Vector3.Max(_most, p));
                }
            }
            return at;
        }

        private JsonObject? Primitive(JsonObject primitive)
        {
            var mode = Whole(primitive["mode"]) ?? Faces;
            if (mode is >= 0 and < Faces)
            {
                notes.Add("Its loose points and edges aren't drawn.");
                return null;
            }
            if (mode != Faces)
                throw new InvalidDataException("Its faces are in strips or fans. Export it with plain triangles.");
            var attributes = primitive["attributes"]!.AsObject();
            if (Whole(attributes["POSITION"]) is not { } position)
                return null;
            var vertices = Accessor(position, "POSITION");
            if (vertices is not { Type: "VEC3", Component: Float })
                throw new InvalidDataException(Needs("KHR_mesh_quantization"));
            for (var i = 0; i < vertices.Count; i++)
            {
                var v = Vertex(vertices, i);
                if (!float.IsFinite(v.X + v.Y + v.Z))
                    throw new InvalidDataException("Some of its corners aren't anywhere: their places aren't numbers. Export it again.");
            }
            var made = new JsonObject { ["attributes"] = new JsonObject { ["POSITION"] = position }, ["mode"] = Faces };
            if (Whole(primitive["indices"]) is { } indices)
            {
                var list = Accessor(indices, "indices");
                if (list.Type != "SCALAR" || list.Component is not (UnsignedByte or UnsignedShort or UnsignedInt) || list.Count % 3 != 0)
                    throw new InvalidDataException("Its glTF isn't put together as one should be. Export it again.");
                for (var i = 0; i < list.Count; i++)
                {
                    var at = bin.AsSpan(list.Start + i * list.Stride);
                    if (list.Component switch { UnsignedByte => at[0], UnsignedShort => BinaryPrimitives.ReadUInt16LittleEndian(at), _ => BinaryPrimitives.ReadUInt32LittleEndian(at) } >= vertices.Count)
                        throw new InvalidDataException("Its faces name corners it doesn't have. Export it again.");
                }
                made["indices"] = indices;
                if (list.Count == 0)
                    return null;
            }
            else if (vertices.Count % 3 != 0 || vertices.Count == 0)
                return null;

            var (material, uv, textured) = Material(Whole(primitive["material"]));
            made["material"] = material;
            if (!Take("NORMAL", "NORMAL", "VEC3"))
                notes.Add("Part of it has no normals, so light doesn't shade it: export it with them.");
            var painted = Take("COLOR_0", "COLOR_0", "VEC3", "VEC4");
            // Blender leaves a picture out without a word where it can't find its file, and a colour out where it's white.
            if (!textured && !painted && attributes.ContainsKey("TEXCOORD_0") && Whole(primitive["material"]) is { } named && (root["materials"]![named]!["pbrMetallicRoughness"] as JsonObject)?["baseColorFactor"] is null)
                notes.Add($"\"{NameOf(root["materials"]![named]!.AsObject(), named)}\" is plain white, with no picture. If it should have one, Blender couldn't find its file: use File, External Data, Find Missing Files, and export it again.");
            if (textured && !Take($"TEXCOORD_{uv}", "TEXCOORD_0", "VEC2"))
                notes.Add("Part of it has a texture and no UV map, so the texture is one colour there.");
            if (attributes.ContainsKey("COLOR_1"))
                notes.Add("Only the first of its colour attributes is drawn.");
            foreach (var (name, _) in moves ? attributes.Where(a => a.Key.StartsWith("JOINTS_", StringComparison.Ordinal) || a.Key.StartsWith("WEIGHTS_", StringComparison.Ordinal)).ToList() : [])
                Take(name, name, "VEC4");
            if (List(primitive, "targets").Count > 0)
            {
                if (moves)
                    made["targets"] = primitive["targets"]!.DeepClone();
                else
                    notes.Add("Its shape keys are left out, and it's drawn in its basis shape: only what has an animation has them.");
            }
            return made;

            bool Take(string name, string to, params string[] types)
            {
                if (Whole(attributes[name]) is not { } index)
                    return false;
                var accessor = Accessor(index, name);
                if (accessor.Count != vertices.Count || !types.Contains(accessor.Type) || accessor.Component is not (Float or UnsignedByte or UnsignedShort))
                    throw new InvalidDataException("Its glTF isn't put together as one should be. Export it again.");
                made["attributes"]![to] = index;
                return true;
            }
        }

        // ---- Materials ---------------------------------------------------------------------------------------------------

        private (int Index, int Uv, bool Textured) Material(int? index)
        {
            if (index is not { } i)
            {
                if (_plain is null)
                {
                    _plain = _materials.Count;
                    _materials.Add(new JsonObject { ["pbrMetallicRoughness"] = new JsonObject() });
                }
                return (_plain.Value, 0, false);
            }
            if (_materialOf.TryGetValue(i, out var known))
                return known;
            var material = root["materials"]![i]!.AsObject();
            var pbr = material["pbrMetallicRoughness"] as JsonObject ?? [];
            var made = new JsonObject();
            var color = new JsonObject();
            foreach (var plain in new[] { "alphaMode", "alphaCutoff", "doubleSided" })
            {
                if (material[plain] is { } value)
                    made[plain] = value.DeepClone();
            }
            if (material["extensions"]?["KHR_materials_unlit"] is not null)
                made["extensions"] = new JsonObject { ["KHR_materials_unlit"] = new JsonObject() };
            if (pbr["baseColorFactor"] is JsonArray { Count: 4 } factor)
                color["baseColorFactor"] = factor.DeepClone();
            var uv = 0;
            if (pbr["baseColorTexture"] is JsonObject texture)
            {
                uv = Whole(texture["texCoord"]) ?? 0;
                if (texture["extensions"]?["KHR_texture_transform"] is JsonObject moved)
                {
                    if (Moves(moved))
                        throw new InvalidDataException($"The material {NameOf(material, i)} moves, turns or scales its texture (a Mapping node in Blender), which the game doesn't: do it to the UV map instead.");
                    uv = Whole(moved["texCoord"]) ?? uv;
                }
                color["baseColorTexture"] = new JsonObject { ["index"] = Texture(Whole(texture["index"])!.Value, NameOf(material, i)) };
            }
            else if (material["extensions"]?["KHR_materials_pbrSpecularGlossiness"] is not null)
                throw new InvalidDataException($"The material {NameOf(material, i)} is of an old kind (specular and glossiness). Export it with ordinary ones.");
            made["pbrMetallicRoughness"] = color;
            if (material["normalTexture"] is not null || material["occlusionTexture"] is not null || pbr["metallicRoughnessTexture"] is not null)
                notes.Add("Its normal, roughness, metal and occlusion maps aren't drawn: the game has a colour and a texture for each material, and vertex colours.");
            if (material["emissiveTexture"] is not null || material["emissiveFactor"] is JsonArray glow && glow.Any(g => g!.GetValue<float>() > 0))
                notes.Add($"The material {NameOf(material, i)} glows, which isn't drawn. For one that light doesn't shade, plug its texture or colour into a Background or Emission node by itself, or use the exporter's unlit.");
            _materials.Add(made);
            return _materialOf[i] = (_materials.Count - 1, uv, color.ContainsKey("baseColorTexture"));
        }

        private static string NameOf(JsonObject material, int index) => (string?)material["name"] is { Length: > 0 } name ? $"\"{name}\"" : string.Create(CultureInfo.InvariantCulture, $"{index}");

        private static bool Moves(JsonObject moved) => (moved["rotation"]?.GetValue<float>() ?? 0) != 0
            || List(moved, "offset").Any(o => o!.GetValue<float>() != 0) || List(moved, "scale").Any(s => s!.GetValue<float>() != 1);

        private int Texture(int index, string material)
        {
            var texture = root["textures"]![index]!.AsObject();
            if (Whole(texture["source"]) is not { } source)
                throw new InvalidDataException($"The material {material}: {Needs("EXT_texture_webp")}");
            if (!_imageOf.TryGetValue(source, out var image))
            {
                var from = root["images"]![source]!.AsObject();
                var name = (string?)from["name"] is { Length: > 0 } named ? $"\"{named}\"" : $"of the material {material}";
                var view = View(Whole(from["bufferView"])!.Value);
                if (ImageHeader.Problem(bin.AsSpan(view.Start, view.Length)) is { } problem)
                    throw new InvalidDataException($"Its image {name}: {problem}");
                image = _images.Count;
                _images.Add(new JsonObject
                {
                    ["name"] = string.Create(CultureInfo.InvariantCulture, $"image {source}"), ["bufferView"] = Whole(from["bufferView"]),
                    ["mimeType"] = ImageHeader.IsJpeg(bin.AsSpan(view.Start, view.Length)) ? "image/jpeg" : "image/png",
                });
                _imageOf[source] = image;
            }
            var made = new JsonObject { ["source"] = image };
            if (Whole(texture["sampler"]) is { } sampler)
            {
                _ = root["samplers"]![sampler]!.AsObject();
                made["sampler"] = sampler;
            }
            _textures.Add(made);
            return _textures.Count - 1;
        }

        // ---- Numbers -----------------------------------------------------------------------------------------------------

        private readonly record struct Values(int Start, int Stride, int Count, string Type, int Component);

        private (int Start, int Length, int? Stride) View(int index)
        {
            var view = root["bufferViews"]![index]!.AsObject();
            var (start, length) = (Whole(view["byteOffset"]) ?? 0, Whole(view["byteLength"])!.Value);
            if ((Whole(view["buffer"]) ?? 0) != 0 || start < 0 || length < 0 || start > bin.Length - length)
                throw new InvalidDataException("It's cut short: some of what it names isn't in the file. Export or copy it again.");
            return (start, length, Whole(view["byteStride"]));
        }

        /// <summary>Where an accessor's values are, all of them in the file.</summary>
        private Values Accessor(int index, string what)
        {
            var accessor = root["accessors"]![index]!.AsObject();
            if (accessor["sparse"] is not null || accessor["bufferView"] is null)
                throw new InvalidDataException($"Its {(what == "POSITION" ? "corners" : what)} are stored sparsely, which the game doesn't read. Export it again without that.");
            var (type, component, count) = ((string)accessor["type"]!, Whole(accessor["componentType"])!.Value, Whole(accessor["count"])!.Value);
            var size = (type switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => throw new FormatException(type) })
                * (component switch { 5120 or UnsignedByte => 1, 5122 or UnsignedShort => 2, UnsignedInt or Float => 4, _ => throw new FormatException() });
            var view = View(Whole(accessor["bufferView"])!.Value);
            var (offset, stride) = (Whole(accessor["byteOffset"]) ?? 0, view.Stride ?? size);
            if (offset < 0 || count < 0 || stride < size || count > 0 && offset + (long)(count - 1) * stride + size > view.Length)
                throw new InvalidDataException("It's cut short: some of what it names isn't in the file. Export or copy it again.");
            return new Values(view.Start + offset, stride, count, type, component);
        }

        private Vector3 Vertex(Values positions, int i)
        {
            var at = bin.AsSpan(positions.Start + i * positions.Stride);
            return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(at), BinaryPrimitives.ReadSingleLittleEndian(at[4..]), BinaryPrimitives.ReadSingleLittleEndian(at[8..]));
        }

        private readonly Dictionary<int, Vector3[]> _corners = [];

        /// <summary>The corners of the box a mesh's vertices are in.</summary>
        private Vector3[] Corners(Values positions)
        {
            if (_corners.TryGetValue(positions.Start, out var known))
                return known;
            var (least, most) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            for (var i = 0; i < positions.Count; i++)
                (least, most) = (Vector3.Min(least, Vertex(positions, i)), Vector3.Max(most, Vertex(positions, i)));
            return _corners[positions.Start] = positions.Count == 0 ? [] : [.. Enumerable.Range(0, 8).Select(c => new Vector3((c & 1) == 0 ? least.X : most.X, (c & 2) == 0 ? least.Y : most.Y, (c & 4) == 0 ? least.Z : most.Z))];
        }
    }
}
