using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Rom.Graphics;

namespace HBHT.Rom.Import;

/// <summary>A fix doesn't know the records it finds.</summary>
internal sealed class DoesntFitException(string what) : Exception(what);

/// <summary>
/// The bug fixes and the restored content that are written as data (<c>Import/Fixes/*.json</c> and <c>Import/Restored/*.json</c>, docs/systems/bugfix-mod.md#adding-a-fix). Each has a name, what it <c>finds</c>, which are parts of the game's
/// records as it expects them, and the <c>records</c> it adds to the mod: patches, and records of the mod's own. The game's own words aren't in them, as they're not ours to carry. Where a fix
/// moves a line or changes a word, it says where the line is, and it's put in as the mod is made:
/// <list type="bullet">
/// <item><c>{ "$text": "aidyn:script/0x0382/110", "$swap": [["old", "new"]] }</c> for a text is that node's, with words of it swapped.</item>
/// <item>A node with <c>"$node": "aidyn:script/0x0382/110"</c> is a copy of that one, with the fields given beside it in place of its own.</item>
/// </list>
/// <c>shapes</c> are what a scene object that blocks the way is as solid as, where its model won't do: an upright block each, by its <c>corners</c> in order round it, x and z, and the height it goes
/// <c>from</c> and <c>to</c>, in its model's own coordinates.
/// In <c>finds</c>, an object holds what's named of it, a list of things with an index has those named, any other list is the same, null is a field that isn't there, and
/// <c>{ "$has": "words" }</c> is a text with those in it.
/// </summary>
internal static class FixFile
{
    internal sealed record Fix(string Name, JsonObject Finds, JsonArray Records, IReadOnlyList<string> Needs, IReadOnlyDictionary<RecordId, byte[]> Shapes);

    private static readonly JsonDocumentOptions Read = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // By the mod's ID, as the project file names them.
    private static string Prefix(string mod) => $"HBHT.Rom.Import.{mod}.";

    /// <summary>The files there are for one of the <see cref="ImporterMods"/>, by name, such as <c>mushroom.json</c>.</summary>
    public static IReadOnlyList<string> Names(string mod) =>
        [.. typeof(FixFile).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix(mod), StringComparison.Ordinal)).Select(n => n[Prefix(mod).Length..]).Order(StringComparer.Ordinal)];

    public static IReadOnlyList<Fix> Of(string mod, string file)
    {
        using var stream = typeof(FixFile).Assembly.GetManifestResourceStream(Prefix(mod) + file) ?? throw new ArgumentException($"There's no {file}.", nameof(file));
        return Parse(JsonNode.Parse(stream, documentOptions: Read)!.AsArray());
    }

    internal static IReadOnlyList<Fix> Parse(string json) => Parse(JsonNode.Parse(json, documentOptions: Read)!.AsArray());

    private static IReadOnlyList<Fix> Parse(JsonArray fixes) =>
    [
        .. fixes.Select(f => f!.AsObject()).Select(f => f.Select(p => p.Key).Except(["fix", "finds", "records", "needs", "shapes"]).FirstOrDefault() is { } odd
            ? throw new JsonException($"A fix has no \"{odd}\".")
            : new Fix((string)f["fix"]!, f["finds"]!.AsObject(), f["records"]!.AsArray(), [.. (f["needs"] as JsonArray ?? []).Select(n => (string)n!)],
                (f["shapes"] as JsonObject ?? []).ToDictionary(s => RecordId.Parse(s.Key), s => Block(s.Value!.AsObject())))),
    ];

    /// <summary>What a fix adds to the mod for this game, or <see cref="DoesntFitException"/> where the game isn't as it expects.</summary>
    public static JsonArray Make(PluginSet game, Fix fix)
    {
        foreach (var (id, expected) in fix.Finds)
        {
            var found = game.GetJson(RecordId.Parse(id)) ?? throw new DoesntFitException($"there's no {id}");
            if (Differs(found, expected, id) is { } where)
                throw new DoesntFitException(where);
        }
        return [.. fix.Records.Select(r => Filled(game, r))];
    }

    /// <summary>Where what's found isn't as expected, or null.</summary>
    private static string? Differs(JsonNode? found, JsonNode? expected, string at)
    {
        switch (expected)
        {
            case null:
                return found is null ? null : $"{at} is there";
            case JsonObject has when (string?)has["$has"] is { } words:
                return found is JsonValue text && text.TryGetValue(out string? says) && says.Contains(words, StringComparison.Ordinal) ? null : $"{at} doesn't say \"{words}\"";
            case JsonObject parts:
                return found is not JsonObject of ? $"{at} isn't there" : parts.Select(p => Differs(of[p.Key], p.Value, $"{at} {p.Key}")).FirstOrDefault(d => d is not null);
            case JsonArray { Count: > 0 } things when things.All(t => t is JsonObject o && o.ContainsKey("index")):
                return things.Select(t => Differs((found as JsonArray)?.FirstOrDefault(f => f is JsonObject o && JsonNode.DeepEquals(o["index"], t!["index"])), t, $"{at} {t!["index"]}"))
                    .FirstOrDefault(d => d is not null);
            case JsonArray list:
                return found is JsonArray its && its.Count == list.Count
                    ? list.Select((e, i) => Differs(its[i], e, $"{at} {i}")).FirstOrDefault(d => d is not null) : $"{at} is another list";
            default:
                return JsonNode.DeepEquals(found, expected) ? null : $"{at} is {found?.ToJsonString() ?? "nothing"}, not {expected.ToJsonString()}";
        }
    }

    /// <summary>A part of a record with the game's own words and nodes put in where it names them.</summary>
    private static JsonNode? Filled(PluginSet game, JsonNode? part)
    {
        switch (part)
        {
            case JsonArray list:
                return new JsonArray([.. list.Select(e => Filled(game, e))]);
            case JsonObject o when (string?)o["$text"] is { } from:
                var text = (string?)NodeAt(game, from)["text"] ?? throw new DoesntFitException($"{from} says nothing");
                foreach (var swap in o["$swap"] as JsonArray ?? [])
                {
                    var (old, now) = ((string)swap![0]!, (string)swap[1]!);
                    if (!text.Contains(old, StringComparison.Ordinal))
                        throw new DoesntFitException($"{from} doesn't say \"{old}\"");
                    text = text.Replace(old, now, StringComparison.Ordinal);
                }
                return text;
            case JsonObject o:
                var made = (string?)o["$node"] is { } copied ? NodeAt(game, copied).DeepClone().AsObject() : [];
                foreach (var (key, value) in o.Where(p => p.Key != "$node"))
                {
                    if (value is null && o.ContainsKey("$node"))
                        made.Remove(key);
                    else
                        made[key] = Filled(game, value);
                }
                return made;
            default:
                return part?.DeepClone();
        }
    }

    /// <summary>An upright block as a scene, its faces facing out.</summary>
    private static byte[] Block(JsonObject shape)
    {
        var corners = shape["corners"]!.AsArray().Select(c => new Vector2((float)c![0]!, (float)c[1]!)).ToList();
        var (from, to) = ((float)shape["from"]!, (float)shape["to"]!);
        var around = corners.Select((c, i) => (A: c, B: corners[(i + 1) % corners.Count])).ToList();
        // Round the way that has the sides face out, seen from above with z toward the viewer.
        if (around.Sum(s => s.A.X * s.B.Y - s.B.X * s.A.Y) > 0)
            around = [.. around.Select(s => (s.B, s.A)).Reverse()];
        static Vector3 At(Vector2 c, float y) => new(c.X, y, c.Y);
        List<Vector3> faces = [];
        foreach (var (a, b) in around)
            faces.AddRange([At(a, from), At(b, from), At(b, to), At(a, from), At(b, to), At(a, to)]);
        foreach (var (a, b) in around.Skip(1).SkipLast(1))
        {
            faces.AddRange([At(around[0].A, to), At(a, to), At(b, to)]);
            faces.AddRange([At(around[0].A, from), At(b, from), At(a, from)]);
        }
        var gltf = new GltfBuilder();
        var mesh = gltf.AddMesh(new JsonObject { ["primitives"] = new JsonArray(new JsonObject { ["attributes"] = new JsonObject { ["POSITION"] = gltf.AddPositions(faces) } }) });
        return gltf.ToGlb([gltf.AddNode(new JsonObject { ["mesh"] = mesh })]);
    }

    /// <summary>The node that <c>aidyn:script/0x0382/110</c> names.</summary>
    private static JsonObject NodeAt(PluginSet game, string at)
    {
        var slash = at.LastIndexOf('/');
        return (game.GetJson(RecordId.Parse(at[..slash]))?["nodes"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(n => n["index"]!.ToString() == at[(slash + 1)..])
            ?? throw new DoesntFitException($"there's no {at}");
    }
}
