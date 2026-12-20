using System.Buffers.Binary;
using System.Text.Json;

namespace HBHT.Plugins.Assets;

/// <summary>A scene's glTF made smaller for who needs only a part of it.</summary>
public static class GlbTrim
{
    /// <summary>
    /// The file with one of its animations, or none, for a pose: Godot bakes every animation a file has as it reads it, which for an actor with forty is nearly all of the time it takes.
    /// </summary>
    /// <param name="keep">The animation's name (<see cref="SceneNames.Animation(int)"/>), or null for the first.</param>
    public static byte[] OneAnimation(byte[] glb, string? keep)
    {
        using var file = GlbReader.Parse(glb);
        if (!file.Root.TryGetProperty("animations", out var animations) || animations.GetArrayLength() <= 1)
            return glb;
        var kept = animations.EnumerateArray().FirstOrDefault(a => a.TryGetProperty("name", out var name) && name.GetString() == keep);
        if (kept.ValueKind == JsonValueKind.Undefined)
        {
            if (keep is not null)
                return Written(null);
            kept = animations[0];
        }
        return Written(kept);

        byte[] Written(JsonElement? animation)
        {
            using var json = new MemoryStream();
            using (var writer = new Utf8JsonWriter(json))
            {
                writer.WriteStartObject();
                foreach (var property in file.Root.EnumerateObject())
                {
                    if (!property.NameEquals("animations"))
                    {
                        property.WriteTo(writer);
                    }
                    else if (animation is { } one)
                    {
                        writer.WriteStartArray("animations");
                        one.WriteTo(writer);
                        writer.WriteEndArray();
                    }
                }
                writer.WriteEndObject();
            }
            // Each chunk starts at a multiple of four.
            while (json.Length % 4 != 0)
                json.WriteByte((byte)' ');
            var old = 20 + BinaryPrimitives.ReadInt32LittleEndian(glb.AsSpan(12));
            var made = new byte[20 + json.Length + glb.Length - old];
            glb.AsSpan(0, 20).CopyTo(made);
            BinaryPrimitives.WriteInt32LittleEndian(made.AsSpan(8), made.Length);
            BinaryPrimitives.WriteInt32LittleEndian(made.AsSpan(12), (int)json.Length);
            json.GetBuffer().AsSpan(0, (int)json.Length).CopyTo(made.AsSpan(20));
            glb.AsSpan(old).CopyTo(made.AsSpan(20 + (int)json.Length));
            return made;
        }
    }
}
