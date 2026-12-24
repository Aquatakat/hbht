using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace HBHT.Plugins.Assets;

/// <summary>One channel of a glTF animation: the node it drives, which of the node's <see cref="GlbReader.Translation"/>,
/// <see cref="GlbReader.Rotation"/> or <see cref="GlbReader.Scale"/> it drives, and its sampler's output accessor, its keys
/// (<see cref="GlbReader.Floats"/>).</summary>
public readonly record struct GlbChannel(int Node, string Path, int Keys);

/// <summary>A glTF node's rest transform, each part at glTF's default where the node leaves it out.</summary>
public readonly record struct GlbRest(Vector3 Translation, Quaternion Rotation, Vector3 Scale);

/// <summary>
/// A binary glTF (<c>.glb</c>) the importer wrote, open for reading: the header's chunks, the JSON, and the float and
/// index accessors that point into the binary chunk. Every reader of the importer's glTFs (the collision, scene and
/// actor readers here, and the runtime's and the editor's views) goes through it. The caller disposes it.
/// </summary>
public sealed class GlbReader : IDisposable
{
    // A glb is a 12-byte header, then chunks of (length, type, data): the JSON chunk's length is at 12, its data at 20,
    // and the binary chunk's 8-byte header follows it.
    private const uint Magic = 0x46546C67;
    private const int JsonLengthOffset = 12, JsonOffset = 20, ChunkHeader = 8;
    private const int Float = 5126, UnsignedByte = 5121, UnsignedShort = 5123, UnsignedInt = 5125;

    private readonly byte[] _glb;
    private readonly JsonDocument _json;
    private readonly int _bin;

    private GlbReader(byte[] glb, JsonDocument json, int bin)
    {
        _glb = glb;
        _json = json;
        _bin = bin;
    }

    /// <summary>Opens a binary glTF. Throws <see cref="InvalidDataException"/> if it isn't one.</summary>
    public static GlbReader Parse(byte[] glb)
    {
        if (glb.Length < JsonOffset || BinaryPrimitives.ReadUInt32LittleEndian(glb) != Magic)
            throw new InvalidDataException("Not a binary glTF file.");
        var jsonLength = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(JsonLengthOffset));
        if (jsonLength < 0 || JsonOffset + jsonLength > glb.Length)
            throw new InvalidDataException("The glTF's JSON chunk runs past its end.");
        return new GlbReader(glb, JsonDocument.Parse(glb.AsMemory(JsonOffset, jsonLength)), JsonOffset + jsonLength + ChunkHeader);
    }

    /// <summary>The JSON chunk's root.</summary>
    public JsonElement Root => _json.RootElement;

    /// <summary>Whether the file has a binary chunk after its JSON, which a scene with no geometry doesn't.</summary>
    public bool HasBinaryChunk => _glb.Length > _bin - ChunkHeader;

    /// <summary>The glTF scene the file shows: its <c>scene</c>, else the first.</summary>
    public JsonElement? Scene =>
        Root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0
            ? scenes[Root.TryGetProperty("scene", out var index) ? index.GetInt32() : 0] : null;

    /// <summary>An animation channel's paths, the transform parts it can drive.</summary>
    public const string Translation = "translation", Rotation = "rotation", Scale = "scale";

    /// <summary>The channels of one of the file's animations that drive a node, in the file's order.</summary>
    public static IEnumerable<GlbChannel> Channels(JsonElement animation)
    {
        var samplers = animation.GetProperty("samplers");
        foreach (var channel in animation.GetProperty("channels").EnumerateArray())
        {
            var target = channel.GetProperty("target");
            if (!target.TryGetProperty("node", out var node))
                continue;
            yield return new GlbChannel(node.GetInt32(), target.GetProperty("path").GetString()!,
                samplers[channel.GetProperty("sampler").GetInt32()].GetProperty("output").GetInt32());
        }
    }

    /// <summary>Which animation one of the file's is, by its extras: one of the game's by its Borg6, or a mod's by its ID; null for one that says neither.</summary>
    public static RecordId? AnimationOf(JsonElement animation)
    {
        if (!animation.TryGetProperty("extras", out var extras) || extras.ValueKind != JsonValueKind.Object)
            return null;
        if (extras.TryGetProperty(ExtrasKeys.Borg6, out var borg6))
            return RecordId.Hex(RecordTypes.Animation, borg6.GetInt32());
        return extras.TryGetProperty(ExtrasKeys.Animation, out var id) && RecordId.TryParse(id.GetString(), out var mods) ? mods : null;
    }

    /// <summary>A node's rest transform, from its <c>translation</c>, <c>rotation</c> and <c>scale</c>.</summary>
    public static GlbRest Rest(JsonElement node) => new(
        node.TryGetProperty(Translation, out var t) ? Vec3(t) : Vector3.Zero,
        node.TryGetProperty(Rotation, out var r) ? new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle()) : Quaternion.Identity,
        node.TryGetProperty(Scale, out var s) ? Vec3(s) : Vector3.One);

    private static Vector3 Vec3(JsonElement v) => new(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());

    /// <summary>A float accessor's values, a vertex or sample at a time (the accessor's type gives the width: 1, 2, 3 or 4), honouring its view's stride.</summary>
    public float[] Floats(int accessorIndex)
    {
        var accessor = Root.GetProperty("accessors")[accessorIndex];
        if (accessor.GetProperty("componentType").GetInt32() != Float)
            throw new InvalidDataException("The importer's accessors are floats.");
        var width = accessor.GetProperty("type").GetString() switch
        {
            "SCALAR" => 1,
            "VEC2" => 2,
            "VEC3" => 3,
            "VEC4" => 4,
            var t => throw new InvalidDataException($"Unexpected accessor type {t}."),
        };
        var (offset, stride) = Locate(accessor, 4 * width);
        var count = accessor.GetProperty("count").GetInt32();
        var values = new float[count * width];
        for (var i = 0; i < count; i++)
        {
            for (var c = 0; c < width; c++)
                values[i * width + c] = BinaryPrimitives.ReadSingleLittleEndian(_glb.AsSpan(offset + i * stride + 4 * c));
        }
        return values;
    }

    /// <summary>A whole-number accessor's values, whichever unsigned size they have: an index's, or with <paramref name="width"/> to each vertex, its joints.</summary>
    public int[] Indices(int accessorIndex, int width = 1)
    {
        var accessor = Root.GetProperty("accessors")[accessorIndex];
        var type = accessor.GetProperty("componentType").GetInt32();
        var size = type switch { UnsignedByte => 1, UnsignedShort => 2, UnsignedInt => 4, _ => throw new InvalidDataException($"Unexpected index type {type}.") };
        var (offset, stride) = Locate(accessor, size * width);
        var values = new int[accessor.GetProperty("count").GetInt32() * width];
        for (var i = 0; i < values.Length; i++)
        {
            var at = _glb.AsSpan(offset + i / width * stride + i % width * size);
            values[i] = size switch { 1 => at[0], 2 => BinaryPrimitives.ReadUInt16LittleEndian(at), _ => (int)BinaryPrimitives.ReadUInt32LittleEndian(at) };
        }
        return values;
    }

    /// <summary>An image's file, which the importer keeps in the binary chunk, a PNG.</summary>
    public byte[] Image(int index)
    {
        var view = Root.GetProperty("bufferViews")[Root.GetProperty("images")[index].GetProperty("bufferView").GetInt32()];
        return _glb.AsSpan(_bin + (view.TryGetProperty("byteOffset", out var offset) ? offset.GetInt32() : 0), view.GetProperty("byteLength").GetInt32()).ToArray();
    }

    public void Dispose() => _json.Dispose();

    /// <summary>Where an accessor's first element is in the file, and the step between elements (<paramref name="packed"/> when its view has no stride).</summary>
    private (int Offset, int Stride) Locate(JsonElement accessor, int packed)
    {
        var view = Root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        var offset = _bin + (view.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0) +
            (accessor.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
        return (offset, view.TryGetProperty("byteStride", out var stride) ? stride.GetInt32() : packed);
    }
}
