using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace HBHT.TestSupport;

/// <summary>Models that move, as an artist's programs save them: nothing in them is the game's.</summary>
public static class MovingModels
{
    /// <summary>
    /// What Blender 5.3 exported of the models that <c>Models/make.py</c> builds: <c>person</c> on an armature; <c>person_cm</c>, the same on one a hundred times too big under a hundredth's scale and a turn, as a program that
    /// works in centimetres leaves it, exported by its NLA tracks; <c>creature</c> in parts, all in one animation each; and <c>creature_apart</c>, the same with an animation to each part. <c>person_hands</c> has fingers, and
    /// <c>person_face</c> eyes that turn, lids, brows, a jaw, shape keys, one of which her Talk moves, and poses of her face, an animation of one frame each.
    /// </summary>
    public static byte[] Exported(string name)
    {
        using var file = typeof(MovingModels).Assembly.GetManifestResourceStream(name) ?? throw new ArgumentException($"There's no model {name}.");
        using var bytes = new MemoryStream();
        file.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// What Blender 5.3 had the camera of <c>Models/make_camera.py</c> be on every tick, from its first: where it is, the way it looks and the way that's up to it, in glTF's axes from the shot's empty, and the angle it sees
    /// from top to bottom. It exported it as <c>camera</c>, 24 frames a second with everything in one animation, and <c>camera_apart</c>, with one for each object and one for the lens.
    /// </summary>
    public static float[][] CameraWas() => System.Text.Json.JsonSerializer.Deserialize<float[][]>(Exported("camera.json"))!;

    /// <summary>A post of two bones by code, for what a small file shows best and what Blender doesn't write: 1.8 tall, a square foot across, its foot's four corners the lower bone's and its top's the upper one's.</summary>
    public sealed class Post
    {
        private readonly MemoryStream _bin = new();
        private readonly JsonArray _views = [], _accessors = [];

        /// <param name="wide">Whether its joints are named by 16 bits each.</param>
        /// <param name="influences">How many bones share each of the foot's corners, evenly.</param>
        /// <param name="armature">What its armature object stands by, whose mesh is in it.</param>
        /// <param name="loose">Whether one corner of the foot is nobody's.</param>
        public Post(bool wide = false, int influences = 1, Matrix4x4? armature = null, bool loose = false)
        {
            var over = armature ?? Matrix4x4.Identity;
            Matrix4x4.Decompose(over, out var size, out var turn, out var place);
            Matrix4x4.Invert(over, out var under);
            var knee = Vector3.Transform(new Vector3(0, 0.9f, 0) + place, under);
            // Its corners, bound as they stand.
            Vector3[] at = [.. new[] { 0f, 1.8f }.SelectMany(y => new[] { new Vector3(-0.15f, y, -0.15f), new(0.15f, y, -0.15f), new(0.15f, y, 0.15f), new(-0.15f, y, 0.15f) })];
            int[] corners = [0, 1, 4, 1, 5, 4, 1, 2, 5, 2, 6, 5, 2, 3, 6, 3, 7, 6, 3, 0, 7, 0, 4, 7, 4, 5, 6, 4, 6, 7];
            // Bones that do no more than share the foot's corners stand where the lower one does.
            var bones = 2 + influences - 1;
            var sets = (influences + 3) / 4;
            var (joints, weights) = (new ushort[sets][], new float[sets][]);
            for (var s = 0; s < sets; s++)
            {
                (joints[s], weights[s]) = (new ushort[32], new float[32]);
                for (var v = 0; v < 8; v++)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        var n = 4 * s + i;
                        if (v >= 4)
                            (joints[s][4 * v + i], weights[s][4 * v + i]) = (1, n == 0 ? 1 : 0);
                        else if (n < influences)
                            (joints[s][4 * v + i], weights[s][4 * v + i]) = ((ushort)(n == 0 ? 0 : 1 + n), 1f / influences);
                    }
                }
            }
            if (loose)
                weights[0][0] = 0;
            var attributes = new JsonObject { ["POSITION"] = Add(MemoryMarshal.AsBytes(at.AsSpan()), 5126, "VEC3", 8) };
            // Out from the middle, which is near enough to light it by.
            Vector3[] normals = [.. at.Select(v => Vector3.Normalize(new Vector3(v.X, 0, v.Z)))];
            attributes["NORMAL"] = Add(MemoryMarshal.AsBytes(normals.AsSpan()), 5126, "VEC3", 8);
            for (var s = 0; s < sets; s++)
            {
                attributes[$"JOINTS_{s}"] = wide ? Add(MemoryMarshal.AsBytes(joints[s].AsSpan()), 5123, "VEC4", 8) : Add([.. joints[s].Select(j => (byte)j)], 5121, "VEC4", 8);
                attributes[$"WEIGHTS_{s}"] = Add(MemoryMarshal.AsBytes(weights[s].AsSpan()), 5126, "VEC4", 8);
            }
            var binds = Enumerable.Range(0, bones).Select(b =>
            {
                Matrix4x4.Invert((b == 1 ? Matrix4x4.CreateTranslation(knee) : Matrix4x4.Identity) * over, out var bind);
                return bind;
            }).ToArray();
            Json = new JsonObject
            {
                ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "by hand" }, ["scene"] = 0, ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
                ["nodes"] = new JsonArray([
                    new JsonObject { ["name"] = "Armature", ["children"] = new JsonArray(1, 3), ["translation"] = new JsonArray(place.X, place.Y, place.Z), ["rotation"] = new JsonArray(turn.X, turn.Y, turn.Z, turn.W), ["scale"] = new JsonArray(size.X, size.Y, size.Z) },
                    new JsonObject { ["name"] = "lower", ["children"] = new JsonArray([2, .. Enumerable.Range(4, bones - 2).Select(b => (JsonNode)b)]) },
                    new JsonObject { ["name"] = "upper", ["translation"] = new JsonArray(knee.X, knee.Y, knee.Z) },
                    new JsonObject { ["name"] = "Post", ["mesh"] = 0, ["skin"] = 0 },
                    .. Enumerable.Range(0, bones - 2).Select(b => (JsonNode)new JsonObject { ["name"] = $"more{b}" }) ]),
                ["meshes"] = new JsonArray(new JsonObject { ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = attributes, ["indices"] = Add(MemoryMarshal.AsBytes(corners.AsSpan()), 5125, "SCALAR", corners.Length) }) }),
                ["skins"] = new JsonArray(new JsonObject { ["joints"] = new JsonArray([1, 2, .. Enumerable.Range(4, bones - 2).Select(b => (JsonNode)b)]), ["inverseBindMatrices"] = Add(MemoryMarshal.AsBytes(binds.AsSpan()), 5126, "MAT4", bones) }),
            };
        }

        public JsonObject Json { get; }

        public Post Animate(string name, string part, string path, float[] times, float[] values, string interpolation = "LINEAR")
        {
            var node = Json["nodes"]!.AsArray().ToList().FindIndex(n => (string?)n!["name"] == part);
            if (Json["animations"] is not JsonArray all)
                Json["animations"] = all = [];
            all.Add(new JsonObject
            {
                ["name"] = name, ["channels"] = new JsonArray(new JsonObject { ["sampler"] = 0, ["target"] = new JsonObject { ["node"] = node, ["path"] = path } }),
                ["samplers"] = new JsonArray(new JsonObject { ["input"] = Add(MemoryMarshal.AsBytes(times.AsSpan()), 5126, "SCALAR", times.Length), ["interpolation"] = interpolation, ["output"] = Add(MemoryMarshal.AsBytes(values.AsSpan()), 5126, path switch { "rotation" => "VEC4", "weights" => "SCALAR", _ => "VEC3" }, values.Length / (path switch { "rotation" => 4, "weights" => 1, _ => 3 })) }),
            });
            return this;
        }

        /// <summary>Gives it a shape key that moves one of its corners up, kept as Blender does for only the corner that moves.</summary>
        public Post Shape(string name, int corner, float up, float still = 0)
        {
            var mesh = Json["meshes"]![0]!.AsObject();
            Vector3[] moves = [new(0, up, 0)];
            var (indices, values) = (Add([(byte)corner], 5121, "SCALAR", 1), Add(MemoryMarshal.AsBytes(moves.AsSpan()), 5126, "VEC3", 1));
            _accessors.Add(new JsonObject
            {
                ["componentType"] = 5126, ["count"] = 8, ["type"] = "VEC3",
                ["sparse"] = new JsonObject { ["count"] = 1, ["indices"] = new JsonObject { ["bufferView"] = (int)_accessors[indices]!["bufferView"]!, ["componentType"] = 5121 }, ["values"] = new JsonObject { ["bufferView"] = (int)_accessors[values]!["bufferView"]! } },
            });
            ListOf(mesh["primitives"]![0]!.AsObject(), "targets").Add(new JsonObject { ["POSITION"] = _accessors.Count - 1 });
            ListOf(mesh, "weights").Add(still);
            ListOf((mesh["extras"] ??= new JsonObject()).AsObject(), "targetNames").Add(name);
            return this;

            static JsonArray ListOf(JsonObject of, string list) => (of[list] ??= new JsonArray()).AsArray();
        }

        public byte[] Save()
        {
            var json = Json.DeepClone().AsObject();
            json["accessors"] = _accessors.DeepClone();
            json["bufferViews"] = _views.DeepClone();
            json["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
            return TestArt.Glb(json, _bin.ToArray());
        }

        private int Add(ReadOnlySpan<byte> bytes, int component, string type, int count)
        {
            while (_bin.Length % 4 != 0)
                _bin.WriteByte(0);
            _views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = bytes.Length });
            _bin.Write(bytes);
            _accessors.Add(new JsonObject { ["bufferView"] = _views.Count - 1, ["componentType"] = component, ["count"] = count, ["type"] = type });
            return _accessors.Count - 1;
        }
    }
}
