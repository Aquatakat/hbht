using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Map objects' colours and fields, for the editor's views. Their names and places are <see cref="MapObjectKinds"/>.</summary>
public static class MapObjects
{
    /// <summary>A kind of map object: its name, for the legend, and its marker's colour.</summary>
    public sealed record Kind(string Name, Color Colour);

    private static readonly Dictionary<Type, Color> Colours = new()
    {
        [typeof(SceneObject)] = Color.FromHtml("#8d99ae"),
        [typeof(ContainerObject)] = Color.FromHtml("#f4c542"),
        [typeof(LightObject)] = Color.FromHtml("#fff4a8"),
        [typeof(SoundObject)] = Color.FromHtml("#6ec6ff"),
        [typeof(WanderNodeObject)] = Color.FromHtml("#9be38b"),
        [typeof(NpcObject)] = Color.FromHtml("#ff5c5c"),
        [typeof(EncounterObject)] = Color.FromHtml("#ff5c5c"),
        [typeof(ReferencePointObject)] = Color.FromHtml("#c792ea"),
        [typeof(TeleporterObject)] = Color.FromHtml("#00e5c0"),
        [typeof(CameraObject)] = Color.FromHtml("#ff9f43"),
        [typeof(ScriptObject)] = Color.FromHtml("#ff7ad9"),
        [typeof(TripwireObject)] = Color.FromHtml("#7f8cff"),
        [typeof(SavePointObject)] = Color.FromHtml("#ffffff"),
        [typeof(OpeningObject)] = Color.FromHtml("#ffb3a7"),
    };

    /// <summary>The kinds, in the legend's order, with the map viewer's colours.</summary>
    public static readonly IReadOnlyList<(Type Type, Kind Kind)> Kinds =
        [.. MapObjectKinds.All.Select(k => (k.Type, new Kind(k.Name, Colours.GetValueOrDefault(k.Type, Colors.Gray))))];

    public static Kind KindOf(MapObject o) =>
        Kinds.FirstOrDefault(k => k.Type == o.GetType()).Kind ?? new Kind(o.GetType().Name, Colors.Gray);

    /// <summary>The one thing of a chunk that differs between two sets of plugins, an object with what goes with it (<see cref="MapEdits.With(PluginSet, RecordId)"/>), or null where that's none or several, or more of the chunk does.</summary>
    public static RecordId? OnlyChanged(PluginSet before, PluginSet after, RecordId chunk)
    {
        var (was, now) = (Texts(before, chunk), Texts(after, chunk));
        var changed = was.Keys.Union(now.Keys).Where(k => was.GetValueOrDefault(k) != now.GetValueOrDefault(k)).ToList();
        if (changed.Count == 0 || changed.Contains(""))
            return null;
        var ids = changed.Select(k => ChunkRecord.ObjectId(chunk, k)).ToList();
        // What's gone has nothing to look at but where it was.
        return ids.Where(i => now.ContainsKey(ChunkRecord.KeyOf(i))).Select(i => MapEdits.ThingOf(after, i)).Distinct().Select(i => (RecordId?)i).FirstOrDefault(i => MapEdits.With(after, i!.Value) is var all && ids.All(all.Contains));
    }

    /// <summary>Whether all that differs of a chunk is its reference points, as where a cut-scene's marks were moved.</summary>
    public static bool OnlyMarksChanged(PluginSet before, PluginSet after, RecordId chunk)
    {
        var (was, now) = (Texts(before, chunk), Texts(after, chunk));
        return was.Keys.Union(now.Keys).Where(k => was.GetValueOrDefault(k) != now.GetValueOrDefault(k)).All(k => k.Length > 0
            && new[] { before, after }.Select(p => ChunkRecord.Find(p, ChunkRecord.ObjectId(chunk, k))).All(o => o is null or ReferencePointObject));
    }

    // Each object's text by its key, and the rest of the chunk's under none.
    private static Dictionary<string, string> Texts(PluginSet plugins, RecordId chunk)
    {
        var texts = new Dictionary<string, string>();
        foreach (var (field, value) in plugins.GetJson(chunk) ?? [])
        {
            if (field != "objects" || value is not JsonArray objects)
            {
                texts[""] = $"{texts.GetValueOrDefault("")}{field}:{value?.ToJsonString()},";
                continue;
            }
            foreach (var o in objects.OfType<JsonObject>())
                texts[(o["index"] as JsonValue)?.ToString() ?? ""] = o.ToJsonString();
        }
        return texts;
    }

    /// <summary>An object's place in its chunk record, as a setter path: <c>objects[12]</c>.</summary>
    public static string PathOf(RecordId voxel) => $"objects[{ChunkRecord.KeyOf(voxel)}]";

    /// <summary>The map object a setter path of a chunk is of or in, or null for any other.</summary>
    public static RecordId? At(RecordId chunk, string path) => chunk.Type == RecordTypes.Chunk && path.StartsWith("objects[", StringComparison.Ordinal) && path.IndexOf(']') is > 0 and var end
        ? ChunkRecord.ObjectId(chunk, path["objects[".Length..end]) : null;

    /// <summary>What to open for a setter path of a record: for one in an object of a chunk's, the object, and else the record.</summary>
    public static RecordId Within(RecordId record, string? path) => path is not null && At(record, path) is { } at ? at : record;

    /// <summary>An object's fields as its chunk record holds them.</summary>
    public static JsonObject? Json(PluginSet plugins, RecordId voxel)
    {
        // Keyed as the ID's last segment spells it: a number, or a plugin's name for its object.
        var key = ChunkRecord.KeyOf(voxel);
        return (plugins.GetJson(ChunkRecord.ChunkOf(voxel))?["objects"] as JsonArray)?.OfType<JsonObject>()
            .FirstOrDefault(o => o["index"] is JsonValue v && (v.TryGetValue(out string? name) ? name : v.ToJsonString()) == key);
    }
}
