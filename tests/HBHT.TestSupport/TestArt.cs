using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace HBHT.TestSupport;

/// <summary>Pictures and models made here, as an artist's programs would save them: nothing in them is the game's.</summary>
public static class TestArt
{
    // ---- Pictures --------------------------------------------------------------------------------------------------------

    /// <summary>An 8-bit RGBA PNG, its pixels as 0xRRGGBBAA by column and row.</summary>
    public static byte[] Png(int width, int height, Func<int, int, uint> pixel)
    {
        var rows = new byte[(width * 4 + 1) * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
                BinaryPrimitives.WriteUInt32BigEndian(rows.AsSpan(y * (width * 4 + 1) + 1 + x * 4), pixel(x, y));
        }
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal))
            zlib.Write(rows);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        return [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", header), .. Chunk("IDAT", packed.ToArray()), .. Chunk("IEND", [])];
    }

    /// <summary>A PNG of one colour, 0xRRGGBBAA.</summary>
    public static byte[] Png(int width, int height, uint color = 0xC04020FF) => Png(width, height, (_, _) => color);

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        data.CopyTo(chunk, 8);
        var crc = uint.MaxValue;
        foreach (var b in chunk.AsSpan(4, 4 + data.Length))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc >> 1) ^ (0xEDB88320 & (0 - (crc & 1)));
        }
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), ~crc);
        return chunk;
    }

    // ---- Models ----------------------------------------------------------------------------------------------------------

    /// <summary>A hut as Blender 4 exports one: textured walls with painted colours and a plain roof, each a material, 4 units across and 4 tall, standing at its middle.</summary>
    /// <param name="change">Changes the glTF before it's written.</param>
    /// <param name="image">The walls' picture, a PNG or a JPEG, or null for planks.</param>
    public static byte[] Hut(Action<JsonObject>? change = null, byte[]? image = null)
    {
        var (json, bin) = HutParts(image);
        change?.Invoke(json);
        return Glb(json, bin);
    }

    /// <summary>The hut's glTF and its buffer, apart, as a <c>.gltf</c> with its <c>.bin</c> has them.</summary>
    public static (JsonObject Json, byte[] Bin) HutParts(byte[]? image = null)
    {
        image ??= Png(64, 64, (x, y) => x % 16 == 0 || (y + x / 16 * 20) % 40 == 0 ? 0x3A2412FFu : 0xA8763EFFu + (uint)((x * 7 + y * 3) % 5) * 0x04030200u);
        var bin = new MemoryStream();
        var (views, accessors) = (new JsonArray(), new JsonArray());

        // Four walls, each its own four corners so that its normal is its own.
        var (p, n, u, c, t) = (new List<float>(), new List<float>(), new List<float>(), new List<ushort>(), new List<ushort>());
        (float X, float Z)[] corners = [(-2, 2), (2, 2), (2, -2), (-2, -2)];
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % 4]);
            var first = (ushort)(p.Count / 3);
            p.AddRange([a.X, 0, a.Z, b.X, 0, b.Z, b.X, 2.5f, b.Z, a.X, 2.5f, a.Z]);
            for (var corner = 0; corner < 4; corner++)
            {
                n.AddRange([(a.X + b.X) / 4, 0, (a.Z + b.Z) / 4]);
                // Darker at the ground.
                var shade = corner < 2 ? (ushort)20000 : ushort.MaxValue;
                c.AddRange([shade, shade, shade, ushort.MaxValue]);
            }
            u.AddRange([0, 1, 2, 1, 2, 0, 0, 0]);
            t.AddRange([first, (ushort)(first + 1), (ushort)(first + 2), first, (ushort)(first + 2), (ushort)(first + 3)]);
        }
        var walls = new JsonObject
        {
            ["attributes"] = new JsonObject { ["POSITION"] = Floats(p, 3), ["NORMAL"] = Floats(n, 3), ["TEXCOORD_0"] = Floats(u, 2), ["COLOR_0"] = Shorts(c, "VEC4", true) },
            ["indices"] = Shorts(t, "SCALAR", false), ["material"] = 0,
        };
        // A roof of four sides to a point.
        (p, n) = ([], []);
        corners = [(-2.5f, 2.5f), (2.5f, 2.5f), (2.5f, -2.5f), (-2.5f, -2.5f)];
        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % 4]);
            p.AddRange([a.X, 2.4f, a.Z, b.X, 2.4f, b.Z, 0, 4, 0]);
            for (var corner = 0; corner < 3; corner++)
                n.AddRange([(a.X + b.X) / 5 * 0.539f, 0.842f, (a.Z + b.Z) / 5 * 0.539f]);
        }
        var roof = new JsonObject { ["attributes"] = new JsonObject { ["POSITION"] = Floats(p, 3), ["NORMAL"] = Floats(n, 3) }, ["material"] = 1 };

        var picture = View(image);
        var json = new JsonObject
        {
            ["asset"] = new JsonObject { ["generator"] = "Khronos glTF Blender I/O v4.2.57", ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["name"] = "Scene", ["nodes"] = new JsonArray(0) }),
            ["nodes"] = new JsonArray(new JsonObject { ["name"] = "Hut", ["children"] = new JsonArray(1), ["mesh"] = 0 }, new JsonObject { ["name"] = "Roof", ["mesh"] = 1 }),
            ["materials"] = new JsonArray(
                new JsonObject { ["doubleSided"] = true, ["name"] = "Planks", ["pbrMetallicRoughness"] = new JsonObject { ["baseColorTexture"] = new JsonObject { ["index"] = 0 }, ["metallicFactor"] = 0, ["roughnessFactor"] = 0.5 } },
                new JsonObject { ["doubleSided"] = true, ["name"] = "Thatch", ["pbrMetallicRoughness"] = new JsonObject { ["baseColorFactor"] = new JsonArray(0.5, 0.35, 0.05, 1), ["metallicFactor"] = 0, ["roughnessFactor"] = 0.5 } }),
            ["meshes"] = new JsonArray(new JsonObject { ["name"] = "Cube.001", ["primitives"] = new JsonArray(walls) }, new JsonObject { ["name"] = "Cone", ["primitives"] = new JsonArray(roof) }),
            ["textures"] = new JsonArray(new JsonObject { ["sampler"] = 0, ["source"] = 0 }),
            ["images"] = new JsonArray(new JsonObject { ["bufferView"] = picture, ["mimeType"] = image[0] == 0xFF ? "image/jpeg" : "image/png", ["name"] = "planks" }),
            ["accessors"] = accessors, ["bufferViews"] = views,
            ["samplers"] = new JsonArray(new JsonObject { ["magFilter"] = 9729, ["minFilter"] = 9987 }),
            ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length }),
        };
        return (json, bin.ToArray());

        int View(byte[] bytes)
        {
            while (bin.Length % 4 != 0)
                bin.WriteByte(0);
            views.Add(new JsonObject { ["buffer"] = 0, ["byteLength"] = bytes.Length, ["byteOffset"] = bin.Length });
            bin.Write(bytes);
            return views.Count - 1;
        }

        int Floats(List<float> values, int width)
        {
            var bytes = new byte[values.Count * 4];
            Buffer.BlockCopy(values.ToArray(), 0, bytes, 0, bytes.Length);
            accessors.Add(new JsonObject { ["bufferView"] = View(bytes), ["componentType"] = 5126, ["count"] = values.Count / width, ["type"] = $"VEC{width}" });
            return accessors.Count - 1;
        }

        int Shorts(List<ushort> values, string type, bool normalized)
        {
            var bytes = new byte[values.Count * 2];
            Buffer.BlockCopy(values.ToArray(), 0, bytes, 0, bytes.Length);
            var made = new JsonObject { ["bufferView"] = View(bytes), ["componentType"] = 5123, ["count"] = values.Count / (type == "VEC4" ? 4 : 1), ["type"] = type };
            if (normalized)
                made["normalized"] = true;
            accessors.Add(made);
            return accessors.Count - 1;
        }
    }

    /// <summary>A binary glTF of its two parts.</summary>
    public static byte[] Glb(JsonObject json, byte[] bin)
    {
        var text = Encoding.UTF8.GetBytes(json.ToJsonString());
        var glb = new MemoryStream();
        using var writer = new BinaryWriter(glb);
        var (textLength, binLength) = ((text.Length + 3) & ~3, (bin.Length + 3) & ~3);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(28 + textLength + binLength);
        writer.Write(textLength);
        writer.Write("JSON"u8);
        writer.Write(text);
        writer.Write(Enumerable.Repeat((byte)' ', textLength - text.Length).ToArray());
        writer.Write(binLength);
        writer.Write("BIN\0"u8);
        writer.Write(bin);
        writer.Write(new byte[binLength - bin.Length]);
        writer.Flush();
        return glb.ToArray();
    }
}
