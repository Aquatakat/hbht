using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Saves;

/// <summary>What reading a save from an older format did to it (ADR 0037).</summary>
/// <param name="From">The format it was written in.</param>
/// <param name="Dropped">What couldn't be brought up and was left out, a line each, which loading adds to its problems.</param>
public sealed record SaveUpconversion(int From, IReadOnlyList<string> Dropped);

/// <summary>
/// Brings an older save up to the current format (ADR 0037) by rewriting its JSON before it's read, one format at a time
/// (docs/systems/saves.md#older-formats): format 1 is the save as the port wrote it before the data format overhaul, which renamed the IDs it
/// names and one field; format 2 named a member's stats and skills, and a memory's skill, by the original's names and numbers rather than by record.
/// Nothing is asked of the player: what can't be brought up is left out and said in <see cref="SaveUpconversion.Dropped"/>.
/// </summary>
public static class SaveUpconverter
{
    /// <summary>The four dialogue entities that merged into the entity of the same name (docs/systems/characters.md#the-records), by key.</summary>
    public static IReadOnlyDictionary<string, string> Twins { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["0x1404"] = "0x02DD", // Cadme
        ["0x1406"] = "0x0224", // Pochanargat
        ["0x1418"] = "0x0214", // Tamberlain
        ["0x1419"] = "0x02DB", // Xibid
    };

    /// <summary>
    /// Rewrites a format-1 save's JSON as format 2, in place, and says what it left out. The map objects' chunks come from
    /// <paramref name="plugins"/>, which are asked only if the save names a map object; without them, its memories are left out.
    /// </summary>
    public static IReadOnlyList<string> FromFormat1(JsonObject save, PluginSet? plugins)
    {
        var dropped = new List<string>();
        var place = Place(save);

        if (save["memories"] is JsonArray memories)
        {
            for (var i = memories.Count - 1; i >= 0; i--)
            {
                if (memories[i] is not JsonObject memory || memory["mapObject"] is not JsonValue value || !value.TryGetValue(out string? id))
                    continue;
                if (!IsType(id, "voxel"))
                    continue;
                if (MapObject(id, place, plugins, out var why) is { } moved)
                    memory["mapObject"] = moved;
                else
                {
                    dropped.Add($"Its memory of {id} ({memory["kind"]}) was left out: {why}.");
                    memories.RemoveAt(i);
                }
            }
        }

        if (save["minimaps"] is JsonArray minimaps)
        {
            foreach (var minimap in minimaps.OfType<JsonObject>())
            {
                if (minimap["minimap"] is { } old && minimap["mapSet"] is null)
                {
                    minimap.Remove("minimap");
                    minimap["mapSet"] = old;
                }
            }
        }

        if (save["place"] is JsonObject saved && saved["chunk"] is JsonValue chunk && chunk.TryGetValue(out string? name)
            && name.Split(',') is [var r, var c]
            && int.TryParse(r, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var row)
            && int.TryParse(c, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var column))
            saved["chunk"] = ChunkRecord.NameOf(row, column);

        Rename(save);
        save["format"] = 2;
        return dropped;
    }

    /// <summary>Format 2's names of the original's stats, in 1.0's numbers (<c>aidyn:stat/0</c>–<c>6</c>).</summary>
    private static readonly string[] Format2Stats = ["intelligence", "willpower", "dexterity", "endurance", "strength", "stamina", "level"];

    /// <summary>Format 2's names of the original's skills (<c>aidyn:skill/0</c>–<c>11</c>).</summary>
    private static readonly string[] Format2Skills =
        ["alchemist", "diplomat", "healer", "loremaster", "mechanic", "merchant", "ranger", "stealth", "thief", "troubadour", "warrior", "wizard"];

    /// <summary>Format 2's names of the original's weapon skills (<c>aidyn:weaponskill/0</c>–<c>10</c>); the shield was <c>shieldSkill</c>.</summary>
    private static readonly string[] Format2WeaponSkills =
        ["bite", "breath", "claw", "hafted", "missile", "pole", "spit", "sting", "sword", "thrown", "tusk"];

    /// <summary>
    /// Rewrites a format-2 save's JSON as format 3, in place: each member's and kept sheet's <c>trained</c> and <c>current</c> keyed by
    /// stat record, its <c>skills</c>, <c>weaponSkills</c> and <c>shieldSkill</c> one map keyed by skill record, and each memory's skill a record.
    /// Format 2 named the original's alone, so nothing is left out.
    /// </summary>
    public static IReadOnlyList<string> FromFormat2(JsonObject save)
    {
        if (save["party"] is JsonObject party)
        {
            foreach (var list in new[] { party["members"], party["kept"] }.OfType<JsonArray>())
            {
                foreach (var sheet in list.OfType<JsonObject>())
                    Sheet(sheet);
            }
        }
        if (save["memories"] is JsonArray memories)
        {
            foreach (var memory in memories.OfType<JsonObject>())
            {
                if (memory["skill"] is JsonValue skill && skill.TryGetValue(out int n))
                    memory["skill"] = Id(RecordTypes.Skill, n);
            }
        }
        save["format"] = 3;
        return [];

        static void Sheet(JsonObject sheet)
        {
            foreach (var which in new[] { "trained", "current" })
            {
                if (sheet[which] is JsonObject stats)
                    sheet[which] = Keyed(stats, Format2Stats, RecordTypes.Stat);
            }
            var skills = new JsonObject();
            if (sheet["skills"] is JsonObject named)
                Merge(skills, Keyed(named, Format2Skills, RecordTypes.Skill));
            if (sheet["weaponSkills"] is JsonObject weapons)
                Merge(skills, Keyed(weapons, Format2WeaponSkills, RecordTypes.WeaponSkill));
            if (sheet["shieldSkill"] is JsonValue shield)
                skills[Id(RecordTypes.WeaponSkill, 11)] = shield.DeepClone();
            sheet.Remove("weaponSkills");
            sheet.Remove("shieldSkill");
            sheet["skills"] = skills;
        }

        // A name format 2 had, by its place in the original's numbers, as its record; JSON's names are read case-blind, as the save was.
        static JsonObject Keyed(JsonObject named, string[] names, string type)
        {
            var keyed = new JsonObject();
            for (var n = 0; n < names.Length; n++)
            {
                if (named.FirstOrDefault(p => string.Equals(p.Key, names[n], StringComparison.OrdinalIgnoreCase)).Value is { } value)
                    keyed[Id(type, n)] = value.DeepClone();
            }
            return keyed;
        }

        static void Merge(JsonObject into, JsonObject from)
        {
            foreach (var (key, value) in from)
                into[key] = value?.DeepClone();
        }

        static string Id(string type, int n) => RecordId.Decimal(type, n).ToString();
    }

    /// <summary>A record ID as format 2 names it: the renames of items, entities, scripts and minimaps, which need nothing but the ID.</summary>
    public static string Rename(string id)
    {
        if (Split(id) is not (var ns, var type, var key))
            return id;
        return type switch
        {
            "weapon" or "armor" => $"{ns}:{RecordTypes.Item}/{key}",
            "dialogentity" => $"{ns}:{RecordTypes.Entity}/{(ns == RecordId.BaseNamespace && Twins.TryGetValue(key, out var twin) ? twin : key)}",
            "dialogue" => $"{ns}:{RecordTypes.Script}/{key}",
            "minimap" => $"{ns}:{RecordTypes.MapSet}/{key}",
            _ => id,
        };
    }

    // Every string value in the save, wherever it is: format 1's IDs are renamed wherever they're named.
    private static void Rename(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var name in o.Select(p => p.Key).ToList())
                {
                    if (o[name] is JsonValue v && v.TryGetValue(out string? text))
                    {
                        var renamed = Rename(text);
                        if (!ReferenceEquals(renamed, text))
                            o[name] = renamed;
                    }
                    else
                        Rename(o[name]);
                }
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (a[i] is JsonValue v && v.TryGetValue(out string? text))
                    {
                        var renamed = Rename(text);
                        if (!ReferenceEquals(renamed, text))
                            a[i] = renamed;
                    }
                    else
                        Rename(a[i]);
                }
                break;
        }
    }

    /// <summary>
    /// A format-1 map object's ID, <c>aidyn:voxel/&lt;borg&gt;/&lt;n&gt;</c>, as format 2's, <c>aidyn:mapobject/&lt;set&gt;/&lt;name&gt;/&lt;n&gt;</c>:
    /// the one chunk that came from that Borg9, or, of several, the one the save stands in. Null, with why, for none.
    /// </summary>
    public static string? MapObject(string voxel, RecordId? place, PluginSet? plugins, out string why)
    {
        why = "";
        if (Split(voxel) is not (var ns, _, var key) || key.Split('/') is not [var borg, var index]
            || !int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            why = "it isn't a map object's ID";
            return null;
        }
        if (ns != RecordId.BaseNamespace)
        {
            why = "it's a mod's, which format 1 named by a map no chunk records";
            return null;
        }
        if (plugins is null)
        {
            why = "no plugins were given to find its chunk by";
            return null;
        }
        var chunks = Borg9Chunks.For(plugins).Of(borg);
        RecordId? chunk = chunks.Count switch
        {
            0 => null,
            1 => chunks[0],
            _ => place is { } p && chunks.Contains(p) ? p : null,
        };
        if (chunk is not { } found)
        {
            why = chunks.Count == 0
                ? $"no chunk any plugin has came from Borg9 {borg}"
                : $"Borg9 {borg} is {chunks.Count} chunks', and the save doesn't stand in one of them";
            return null;
        }
        return ChunkRecord.ObjectId(found, n).ToString();
    }

    // The base chunk the save's place is in, if it names one.
    private static RecordId? Place(JsonObject save)
    {
        if (save["place"] is not JsonObject place || place["mapSet"] is not JsonValue set || !set.TryGetValue(out string? mapSet)
            || place["chunk"] is not JsonValue chunk || !chunk.TryGetValue(out string? name))
            return null;
        if (Split(mapSet) is not (RecordId.BaseNamespace, RecordTypes.MapSet, var key)
            || !int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return null;
        var cell = name.Split(',') is [var r, var c]
            && int.TryParse(r, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var row)
            && int.TryParse(c, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var column)
                ? (row, column)
                : ChunkRecord.CellOf(name);
        return cell is (var rr, var cc) ? ChunkRecord.IdOf(number, rr, cc) : null;
    }

    private static bool IsType(string id, string type) => Split(id) is (_, var t, _) && t == type;

    // namespace:type/key, without asking whether the type is one: format 1's types aren't all.
    private static (string Namespace, string Type, string Key)? Split(string text)
    {
        var colon = text.IndexOf(':', StringComparison.Ordinal);
        var slash = colon < 0 ? -1 : text.IndexOf('/', colon + 1);
        return colon > 0 && slash > colon + 1 && slash < text.Length - 1 && !text.Contains(' ', StringComparison.Ordinal)
            ? (text[..colon], text[(colon + 1)..slash], text[(slash + 1)..])
            : null;
    }

    /// <summary>
    /// Which base chunks came from each Borg9, by the Borg9 that keys each chunk's <c>collision</c>, made once a plugin set and only when a format-1 save
    /// names a map object, so reading a format-2 save never pays for it. Finding it scans the chunks' files without keeping them.
    /// </summary>
    private sealed class Borg9Chunks
    {
        private static readonly ConditionalWeakTable<PluginSet, Borg9Chunks> Cache = [];

        private readonly Dictionary<int, List<RecordId>> _chunks = [];

        private Borg9Chunks(PluginSet plugins)
        {
            foreach (var id in plugins.IdsOf(RecordTypes.Chunk))
            {
                if (id.Namespace == RecordId.BaseNamespace && plugins.PeekString(id, "collision") is { } collision
                    && RecordId.TryParse(collision, out var asset) && Number(asset.Key) is { } borg)
                {
                    if (!_chunks.TryGetValue(borg, out var list))
                        _chunks[borg] = list = [];
                    list.Add(id);
                }
            }
        }

        public static Borg9Chunks For(PluginSet plugins) => Cache.GetValue(plugins, p => new Borg9Chunks(p));

        public IReadOnlyList<RecordId> Of(string borg) => Number(borg) is { } n && _chunks.TryGetValue(n, out var list) ? list : [];

        private static int? Number(string? hex) =>
            hex is { Length: > 2 } && hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(hex.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n)
                ? n
                : null;
    }
}
