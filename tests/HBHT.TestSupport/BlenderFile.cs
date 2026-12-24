using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;

namespace HBHT.TestSupport;

/// <summary>
/// A glTF opened, changed and saved again as Blender's exporter would write it: its generator, the nodes children first, nobody's extras, keyframes at the scene's frame rate from its frame 1, and names kept. Made by
/// code, so what it does is what Blender's exporter is known to do and no proof of it. What it did export is in <see cref="MovingModels"/>.
/// </summary>
public sealed class BlenderFile
{
    private readonly MemoryStream _bin = new();

    public BlenderFile(byte[] glb)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12));
        Json = JsonNode.Parse(glb.AsSpan(20, length))!.AsObject();
        if (glb.Length > 28 + length)
            _bin.Write(glb.AsSpan(28 + length));
    }

    public JsonObject Json { get; }

    public JsonArray Nodes => Json["nodes"]!.AsArray();

    public JsonObject Node(string name) => Nodes.Single(n => (string?)n!["name"] == name)!.AsObject();

    /// <summary>A part's place, turn or size as it stands.</summary>
    public float[] Stands(string part, string path) => Node(part)[path] is JsonArray values ? [.. values.Select(v => (float)v!)] : path == "rotation" ? [0, 0, 0, 1] : path == "scale" ? [1, 1, 1] : [0, 0, 0];

    public void Rename(string from, string to) => Node(from)["name"] = to;

    /// <summary>Takes out the animations it came with, as an export of the new one alone has none of them.</summary>
    public BlenderFile Without()
    {
        Json.Remove("animations");
        return this;
    }

    /// <summary>Puts an object over the one that's at the top, as a program's unit or axis change is, or an author's empty.</summary>
    public void Wrap(string name, Vector3 place = default, Quaternion? turn = null, float scale = 1)
    {
        var top = Json["scenes"]![0]!["nodes"]!.AsArray();
        var q = turn ?? Quaternion.Identity;
        Nodes.Add(new JsonObject { ["name"] = name, ["children"] = top.DeepClone(), ["translation"] = new JsonArray(place.X, place.Y, place.Z), ["rotation"] = new JsonArray(q.X, q.Y, q.Z, q.W), ["scale"] = new JsonArray(scale, scale, scale) });
        Json["scenes"]![0]!["nodes"] = new JsonArray(Nodes.Count - 1);
    }

    /// <summary>Adds an animation of channels, each a part's place, turn or size at times in seconds.</summary>
    /// <param name="interpolation">Between keys: LINEAR, STEP, or CUBICSPLINE with a tangent in and one out to each value.</param>
    public BlenderFile Animate(string name, IEnumerable<(string Part, string Path, float[] Times, float[] Values)> channels, string interpolation = "LINEAR")
    {
        var (made, samplers) = (new JsonArray(), new JsonArray());
        foreach (var (part, path, times, values) in channels)
        {
            made.Add(new JsonObject { ["sampler"] = samplers.Count, ["target"] = new JsonObject { ["node"] = Nodes.IndexOf(Node(part)), ["path"] = path } });
            samplers.Add(new JsonObject { ["input"] = Floats(times, "SCALAR", 1), ["interpolation"] = interpolation, ["output"] = Floats(values, path == "rotation" ? "VEC4" : "VEC3", path == "rotation" ? 4 : 3) });
        }
        if (Json["animations"] is not JsonArray list)
            Json["animations"] = list = [];
        list.Add(new JsonObject { ["channels"] = made, ["name"] = name, ["samplers"] = samplers });
        return this;
    }

    private int Floats(float[] values, string type, int width)
    {
        while (_bin.Length % 4 != 0)
            _bin.WriteByte(0);
        var bytes = new byte[values.Length * 4];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        var (views, accessors) = (Json["bufferViews"]!.AsArray(), Json["accessors"]!.AsArray());
        views.Add(new JsonObject { ["buffer"] = 0, ["byteLength"] = bytes.Length, ["byteOffset"] = _bin.Length });
        _bin.Write(bytes);
        var accessor = new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = 5126, ["count"] = values.Length / width, ["type"] = type };
        if (width == 1)
            (accessor["max"], accessor["min"]) = (new JsonArray(values.Max()), new JsonArray(values.Min()));
        accessors.Add(accessor);
        return accessors.Count - 1;
    }

    /// <summary>The file, as an export of the scene.</summary>
    public byte[] Save()
    {
        var json = Json.DeepClone().AsObject();
        json["asset"] = new JsonObject { ["generator"] = "Khronos glTF Blender I/O v4.2.57", ["version"] = "2.0" };
        Forget(json);
        // Children before what they're under.
        var (nodes, order, at) = (json["nodes"]!.AsArray(), new List<int>(), new Dictionary<int, int>());
        foreach (var top in json["scenes"]![0]!["nodes"]!.AsArray())
            Visit((int)top!);
        json["scenes"]![0]!["nodes"] = new JsonArray([.. json["scenes"]![0]!["nodes"]!.AsArray().Select(n => (JsonNode)at[(int)n!])]);
        var made = new JsonArray();
        foreach (var n in order)
        {
            var node = nodes[n]!.DeepClone().AsObject();
            if (node["children"] is JsonArray children)
                node["children"] = new JsonArray([.. children.Select(c => (JsonNode)at[(int)c!])]);
            made.Add(node);
        }
        json["nodes"] = made;
        foreach (var target in (json["animations"] as JsonArray ?? []).SelectMany(a => a!["channels"]!.AsArray()).Select(c => c!["target"]!))
            target["node"] = at[(int)target["node"]!];
        json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
        return TestArt.Glb(json, _bin.ToArray());

        void Visit(int node)
        {
            foreach (var child in nodes[node]!["children"] as JsonArray ?? [])
                Visit((int)child!);
            at[node] = order.Count;
            order.Add(node);
        }

        static void Forget(JsonNode? node)
        {
            if (node is JsonObject o)
            {
                o.Remove("extras");
                foreach (var (_, value) in o.ToList())
                    Forget(value);
            }
            else if (node is JsonArray list)
            {
                foreach (var element in list)
                    Forget(element);
            }
        }
    }
}
