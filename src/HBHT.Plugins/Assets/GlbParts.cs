using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Assets;

/// <summary>A binary glTF taken apart to add to: its JSON, and its buffer with room at the end. What's there already keeps its place.</summary>
internal sealed class GlbParts
{
    private const int Float = 5126;
    private readonly MemoryStream _bin = new();

    public GlbParts(byte[] glb)
    {
        (Root, var bin) = OrdinaryModel.Open(glb);
        _bin.Write(bin);
    }

    /// <summary>One with nothing in it yet.</summary>
    public GlbParts(string generator) => Root = new JsonObject { ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = generator } };

    public JsonObject Root { get; }

    /// <summary>One of the file's lists, made where it has none.</summary>
    public JsonArray List(string name)
    {
        if (Root[name] is not JsonArray list)
            Root[name] = list = [];
        return list;
    }

    /// <summary>An accessor of floats, so many to each.</summary>
    /// <param name="bounded">Whether it says its least and most, as a vertex's places and an animation's times have to.</param>
    public int Add(ReadOnlySpan<float> values, int width, bool bounded = false)
    {
        while (_bin.Length % 4 != 0)
            _bin.WriteByte(0);
        var (views, accessors) = (List("bufferViews"), List("accessors"));
        views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = values.Length * 4 });
        _bin.Write(MemoryMarshal.AsBytes(values));
        var accessor = new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = Float, ["count"] = values.Length / width, ["type"] = width switch { 1 => "SCALAR", 3 => "VEC3", _ => "VEC4" } };
        if (bounded)
        {
            var (least, most) = (new JsonArray(), new JsonArray());
            for (var c = 0; c < width; c++)
            {
                var (low, high) = (float.MaxValue, float.MinValue);
                for (var i = c; i < values.Length; i += width)
                    (low, high) = (Math.Min(low, values[i]), Math.Max(high, values[i]));
                least.Add(low);
                most.Add(high);
            }
            (accessor["min"], accessor["max"]) = (least, most);
        }
        accessors.Add(accessor);
        return accessors.Count - 1;
    }

    /// <summary>A view of bytes as they are, such as a picture's file.</summary>
    public int AddView(ReadOnlySpan<byte> bytes)
    {
        while (_bin.Length % 4 != 0)
            _bin.WriteByte(0);
        var views = List("bufferViews");
        views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = bytes.Length });
        _bin.Write(bytes);
        return views.Count - 1;
    }

    /// <summary>An accessor of whole numbers, so many to each: an index, or a vertex's joints.</summary>
    public int Add(ReadOnlySpan<ushort> values, int width)
    {
        var accessors = List("accessors");
        accessors.Add(new JsonObject { ["bufferView"] = AddView(MemoryMarshal.AsBytes(values)), ["componentType"] = 5123, ["count"] = values.Length / width, ["type"] = width == 1 ? "SCALAR" : "VEC4" });
        return accessors.Count - 1;
    }

    /// <summary>The times of so many samples, one a tick from 0.</summary>
    public int AddTicks(int count)
    {
        var times = new float[count];
        for (var i = 0; i < count; i++)
            times[i] = i / (float)SceneNames.AnimationSamplesPerSecond;
        return Add(times, 1, bounded: true);
    }

    /// <summary>Adds a channel to an animation, with its sampler.</summary>
    public static void AddChannel(JsonObject animation, int node, string path, int times, int values)
    {
        var samplers = animation["samplers"]!.AsArray();
        animation["channels"]!.AsArray().Add(new JsonObject { ["sampler"] = samplers.Count, ["target"] = new JsonObject { ["node"] = node, ["path"] = path } });
        samplers.Add(new JsonObject { ["input"] = times, ["output"] = values, ["interpolation"] = "LINEAR" });
    }

    public static JsonArray Json(Vector3 v) => [v.X, v.Y, v.Z];

    public static JsonArray Json(Quaternion q) => [q.X, q.Y, q.Z, q.W];

    public static float[] Floats(IReadOnlyList<Vector3> values)
    {
        var floats = new float[values.Count * 3];
        for (var i = 0; i < values.Count; i++)
            (floats[3 * i], floats[3 * i + 1], floats[3 * i + 2]) = (values[i].X, values[i].Y, values[i].Z);
        return floats;
    }

    /// <summary>Rotations as an animation has them, each on the same side as the one before, so that between two it turns the short way.</summary>
    public static float[] Floats(IReadOnlyList<Quaternion> values)
    {
        var floats = new float[values.Count * 4];
        var last = values.Count > 0 ? values[0] : Quaternion.Identity;
        for (var i = 0; i < values.Count; i++)
        {
            var q = Quaternion.Normalize(values[i]);
            if (Quaternion.Dot(last, q) < 0)
                q = -q;
            last = q;
            (floats[4 * i], floats[4 * i + 1], floats[4 * i + 2], floats[4 * i + 3]) = (q.X, q.Y, q.Z, q.W);
        }
        return floats;
    }

    public byte[] Bytes()
    {
        if (_bin.Length > 0)
            Root["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
        return OrdinaryModel.Written(Root, _bin.ToArray());
    }
}
