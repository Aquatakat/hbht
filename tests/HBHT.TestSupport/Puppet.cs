using System.Numerics;
using System.Text.Json.Nodes;

namespace HBHT.TestSupport;

/// <summary>
/// A scene as the importer writes one, of nothing of the game's: a root, hips under it, and a leg and an arm under those, each drawing a triangle in the whole model's coordinates and turning about a pivot, with a
/// locator at the arm's end. It has two animations, <c>borg6 10</c> that moves the hips and the arm, and one that holds it still, <c>borg6 11</c>.
/// </summary>
public static class Puppet
{
    /// <summary>Its transforms' pivots: the root, the hips, the leg and the arm.</summary>
    public static readonly IReadOnlyDictionary<int, Vector3> Pivots = new Dictionary<int, Vector3> { [2] = Vector3.Zero, [3] = new(0, 1, 0), [4] = new(0.1f, 0.9f, 0), [5] = new(0.2f, 1.5f, 0.1f) };

    public static readonly Quaternion ArmAtRest = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.1f);
    public const float ArmSize = 0.9f;

    /// <summary>How long <c>borg6 10</c> lasts, in ticks.</summary>
    public const int Length = 4;

    /// <param name="tall">How many times as tall its joints are.</param>
    /// <param name="legUnder">What the leg is under: the hips, or the root for a model put together another way.</param>
    /// <param name="hasAnimations">Whether it has any, or nothing to play at all.</param>
    public static byte[] Scene(float tall = 1, int legUnder = 3, bool hasAnimations = true)
    {
        var bin = new List<float>();
        var (views, accessors, nodes, meshes) = (new JsonArray(), new JsonArray(), new JsonArray(), new JsonArray());
        Vector3 Pivot(int t) => Pivots[t] * tall;
        var node = new Dictionary<int, JsonObject>();
        foreach (var t in Pivots.Keys)
        {
            var (rotation, scale) = t == 5 ? (ArmAtRest, new Vector3(ArmSize)) : (Quaternion.Identity, Vector3.One);
            var translation = Translation(t, Vector3.Zero, rotation, scale);
            node[t] = new JsonObject
            {
                ["name"] = $"transform {t}", ["translation"] = Json(translation), ["rotation"] = new JsonArray(rotation.X, rotation.Y, rotation.Z, rotation.W), ["scale"] = Json(scale),
                ["extras"] = new JsonObject { ["transform"] = t, ["op"] = "PivotRotate", ["billboard"] = false },
            };
            if (Pivot(t) != Vector3.Zero)
                node[t]["extras"]!["pivot"] = Json(Pivot(t));
            if (t != 2)
            {
                node[t]["mesh"] = meshes.Count;
                var p = Pivot(t);
                meshes.Add(new JsonObject { ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = new JsonObject { ["POSITION"] = Floats([p.X, p.Y, p.Z, p.X + 0.5f, p.Y, p.Z, p.X, p.Y - 0.3f, p.Z], 3) } }) });
            }
            nodes.Add(node[t]);
        }
        var hand = Pivot(5) + new Vector3(0.5f, 0, 0);
        nodes.Add(new JsonObject { ["name"] = "locator 0", ["translation"] = Json(hand), ["extras"] = new JsonObject { ["locator"] = 0 } });
        node[2]["children"] = legUnder == 2 ? new JsonArray(1, 2) : new JsonArray(1);
        node[3]["children"] = legUnder == 3 ? new JsonArray(2, 3) : new JsonArray(3);
        node[5]["children"] = new JsonArray(4);

        var json = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "hbht HBHT.Rom" }, ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0), ["extras"] = new JsonObject() }), ["nodes"] = nodes, ["meshes"] = meshes, ["accessors"] = accessors, ["bufferViews"] = views,
        };
        if (hasAnimations)
        {
            var times = Floats([.. Enumerable.Range(0, Length + 1).Select(i => i / 60f)], 1);
            var samplers = new JsonArray();
            var channels = new JsonArray();
            // The hips sink and the arm swings, and both are back where they began.
            Channel(1, "translation", [.. Enumerable.Range(0, Length + 1).SelectMany(i => Triple(Translation(3, new Vector3(0, -0.1f * (i % Length), 0), Quaternion.Identity, Vector3.One)))], 3);
            Channel(3, "rotation", [.. Enumerable.Range(0, Length + 1).SelectMany(i => Four(Swing(i)))], 4);
            Channel(3, "translation", [.. Enumerable.Range(0, Length + 1).SelectMany(i => Triple(Translation(5, Vector3.Zero, Swing(i), new Vector3(ArmSize))))], 3);
            json["animations"] = new JsonArray(new JsonObject { ["name"] = "borg6 10", ["channels"] = channels, ["samplers"] = samplers, ["extras"] = new JsonObject { ["borg6"] = 10, ["length"] = Length } });
            json["scenes"]![0]!["extras"]!["stillAnimations"] = new JsonArray(new JsonObject { ["borg6"] = 11, ["length"] = 7 });

            void Channel(int at, string path, float[] values, int width)
            {
                channels.Add(new JsonObject { ["sampler"] = samplers.Count, ["target"] = new JsonObject { ["node"] = at, ["path"] = path } });
                samplers.Add(new JsonObject { ["input"] = times, ["output"] = Floats(values, width), ["interpolation"] = "LINEAR" });
            }
        }
        var bytes = new byte[bin.Count * 4];
        Buffer.BlockCopy(bin.ToArray(), 0, bytes, 0, bytes.Length);
        json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bytes.Length });
        return TestArt.Glb(json, bytes);

        // As the importer folds a pivot in: what's turned about it stays there.
        Vector3 Translation(int t, Vector3 moved, Quaternion rotation, Vector3 scale) => Pivot(t) + moved - Vector3.Transform(Pivot(t) * scale, rotation);

        int Floats(float[] values, int width)
        {
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Count * 4, ["byteLength"] = values.Length * 4 });
            bin.AddRange(values);
            accessors.Add(new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = 5126, ["count"] = values.Length / width, ["type"] = width == 1 ? "SCALAR" : $"VEC{width}" });
            return accessors.Count - 1;
        }
    }

    private static Quaternion Swing(int tick) => ArmAtRest * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f * (tick % Length));

    private static JsonArray Json(Vector3 v) => [v.X, v.Y, v.Z];

    private static float[] Triple(Vector3 v) => [v.X, v.Y, v.Z];

    private static float[] Four(Quaternion q) => [q.X, q.Y, q.Z, q.W];
}
