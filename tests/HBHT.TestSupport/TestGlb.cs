using System.Buffers.Binary;
using System.Text;

namespace HBHT.TestSupport;

/// <summary>Binary glTFs a test writes by hand.</summary>
public static class TestGlb
{
    /// <summary>The file of <paramref name="json"/> and, if given, a binary chunk.</summary>
    public static byte[] Of(string json, byte[]? bin = null)
    {
        var text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        var length = 12 + 8 + text.Length + (bin is null ? 0 : 8 + bin.Length);
        var glb = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(glb, 0x46546C67);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(8), length);
        BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(12), text.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16), 0x4E4F534A);
        text.CopyTo(glb, 20);
        if (bin is not null)
        {
            BinaryPrimitives.WriteInt32LittleEndian(glb.AsSpan(20 + text.Length), bin.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(24 + text.Length), 0x004E4942);
            bin.CopyTo(glb, 28 + text.Length);
        }
        return glb;
    }

    /// <summary>Writes a scene's file into a plugin's assets: <c>aidyn:scene/0x0100</c> for <c>0x0100</c>.</summary>
    public static string Write(string pluginDirectory, string scene, string json, byte[]? bin = null)
    {
        var file = Path.Combine(pluginDirectory, "assets", "aidyn", "scene", scene + ".glb");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, Of(json, bin));
        return file;
    }
}
