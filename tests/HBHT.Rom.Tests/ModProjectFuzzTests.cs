using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Random edits by the mod writer (docs/systems/mod-writer.md) to NA 1.0's records of every type: fields, nested objects, keyed and plain
/// lists, kinds, removals, and back again, saves on top of saves, over the base game alone and with a mod beneath that edits the same records,
/// with the author's comments and layout put in between. Each save is loaded and compared with what was asked for, and with the same loaded from memory
/// before it was saved. The seeds are fixed;
/// set <c>HBHT_FUZZ</c> to a number of rounds to run that many instead.
/// </summary>
public sealed class ModProjectFuzzTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("HBHT_FUZZ"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 60;

    [Fact]
    public void WhatsAskedForIsWhatLoads()
    {
        // Imported out here, as without a ROM this skips the test, and the rounds would catch the skip as a failure.
        _ = fixture.Data;
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, Rounds, seed =>
        {
            try
            {
                Round(seed);
            }
            catch (Exception e)
            {
                failures.Add($"Seed {seed}: {e}");
            }
        });
        Assert.True(failures.IsEmpty, string.Join("\n\n", failures.Take(3)) + $"\n\n{failures.Count} failed.");
    }

    /// <summary>
    /// A record of any type read as its class, changed or not, and handed back so: one that's the same changes nothing, though reading loses what
    /// the JSON spells otherwise, and one changed says the one thing.
    /// </summary>
    [Fact]
    public void ARecordOfAnyTypeGoesThereAndBackAsItsClass()
    {
        var mod = ModProject.Create(Path.Combine(_temp.Root, "mod"), new PluginManifest("mod", "Mod", "1", ["aidyn"]), [fixture.Data.Dir]);
        foreach (var type in RecordTypes.Registry.Where(t => t.Class is not null))
        {
            var ids = fixture.Data.Set.IdsOf(type.Name);
            var step = Math.Max(1, ids.Count / 12);
            for (var i = 0; i < ids.Count; i += step)
            {
                typeof(ModProjectFuzzTests).GetMethod(nameof(ThereAndBack), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
                    .MakeGenericMethod(type.Class!).Invoke(null, [mod, ids[i]]);
            }
        }
        Assert.Empty(mod.Records);
    }

    private static void ThereAndBack<T>(ModProject mod, RecordId id) where T : class
    {
        Assert.False(mod.Set(id, mod.TryGet<T>(id)!).Changed, $"{id}");
        Assert.False(mod.Set(id, mod.GetJson(id)!).Changed, $"{id}");
    }

    private void Round(int seed)
    {
        var random = new Random(seed);
        var types = RecordTypes.Registry.Where(t => t.Class is not null).ToList();
        var root = Path.Combine(_temp.Root, $"round{seed}");
        // The base game has no composed shots, so docs/modding.md's is beneath, with a way of holding things and an expression, which it has none of either.
        var gate = Path.Combine(root, "gate");
        Directory.CreateDirectory(Path.Combine(gate, "records"));
        File.WriteAllText(Path.Combine(gate, "plugin.json"), TempPlugins.Manifest("gate", "aidyn"));
        File.WriteAllText(Path.Combine(gate, "records", "gate.json"), ComposedShotTests.Guide());
        File.WriteAllText(Path.Combine(gate, "records", "grip.json"), """{ "id": "gate:grip/pinch", "label": "pinch", "near": "hbht:grip/dagger" }""");
        File.WriteAllText(Path.Combine(gate, "records", "smirk.json"), """[{ "id": "gate:expression/smirk", "label": "smirk" }, { "id": "gate:setting/hints", "name": "Hints", "control": { "key": "key.h" } }]""");
        var folders = new List<string> { fixture.Data.Dir, gate };

        // The records this round edits: one of a type the seed says, so that all are, and some others.
        RecordId Pick(string type)
        {
            if (type == RecordTypes.Shot)
                return RecordId.Parse("gate:shot/farewell");
            if (type == RecordTypes.Grip)
                return RecordId.Parse("gate:grip/pinch");
            if (type == RecordTypes.Expression)
                return RecordId.Parse("gate:expression/smirk");
            if (type == RecordTypes.Setting)
                return RecordId.Parse("gate:setting/hints");
            var ids = fixture.Data.Set.IdsOf(type);
            return ids[random.Next(ids.Count)];
        }
        var records = new List<RecordId> { Pick(types[seed % types.Count].Name), Pick(types[random.Next(types.Count)].Name), Pick(RecordTypes.Script), Pick(RecordTypes.Trigger) };

        // A mod beneath, which the edited one needs, on every other round.
        if (random.Next(2) == 0)
        {
            var under = ModProject.Create(Path.Combine(root, "under"), new PluginManifest("under", "Under", "1", ["aidyn", "gate"]), folders);
            foreach (var id in records)
                under.Set(id, new Mutator(random, fixture.Data.Set, "under").Edit(under.GetJson(id)!, id.Type, random.Next(1, 4)));
            under.Save();
            folders.Add(under.Directory);
        }
        var beneath = PluginSet.Load(folders);

        var mod = ModProject.Create(Path.Combine(root, "mod"), new PluginManifest("mod", "Mod", "1", folders.Count > 2 ? ["aidyn", "gate", "under"] : ["aidyn", "gate"]), folders);
        // Some of the records the mod's own.
        for (var i = 0; i < records.Count; i++)
        {
            if (RecordTypes.Info(records[i].Type).Singleton || random.Next(3) > 0)
                continue;
            // With the names the mod beneath gave its elements the mod's own.
            var copy = (JsonObject)JsonNode.Parse(beneath.GetJson(records[i])!.ToJsonString().Replace("under:n", "mod:u", StringComparison.Ordinal))!;
            records[i] = RecordId.Parse($"mod:{records[i].Type}/r{i}");
            copy["id"] = records[i].ToString();
            mod.Set(records[i], copy);
        }
        records = [.. records.Distinct()];
        var wanted = records.ToDictionary(r => r, r => mod.GetJson(r)!);
        var mutator = new Mutator(random, beneath, "mod");
        for (var save = 0; save < 4; save++)
        {
            for (var edit = random.Next(1, 6); edit > 0; edit--)
            {
                var id = records[random.Next(records.Count)];
                var was = mod.GetJson(id)!;
                // Now and then back to what it is without the mod, whole or in part.
                var want = beneath.GetJson(id) is { } before && random.Next(6) == 0 ? random.Next(2) == 0 ? (JsonObject)before.DeepClone() : Back(was, before, random)
                    : mutator.Edit(was, id.Type, random.Next(1, 4));
                want = (JsonObject)JsonNode.Parse(want.ToJsonString())!;
                mod.Set(id, want);
                wanted[id] = want;
                Same(want, mod.GetJson(id)!, id, seed);
                if (random.Next(4) == 0)
                    BackOneByOne(mod, id, random, seed);
                // An edit that changed nothing may be the first since the mod was opened, with nothing to undo.
                if (random.Next(8) == 0 && mod.Undoable is not null)
                {
                    Assert.True(mod.Undo());
                    Assert.True(mod.Redo());
                    Same(want, mod.GetJson(id)!, id, seed);
                }
            }
            // Loaded from memory, over a set that's loaded already and all from nothing, it's what saving it gives.
            var (held, afresh) = (beneath.With(mod.Snapshot()), PluginSet.LoadWithProblems([.. beneath.Plugins, mod.Snapshot()]));
            mod.Save();
            var set = PluginSet.LoadWithProblems([.. folders, mod.Directory]);
            SessionProof.Same(set, held);
            SessionProof.Same(set, afresh);
            Assert.True(set.LoadProblems.Count == 0, string.Join('\n', set.LoadProblems));
            foreach (var (id, want) in wanted)
                Same(want, set.GetJson(id)!, id, seed);
            // A patch says nothing that's so without it.
            foreach (var (id, field) in records.Where(i => i.Namespace != "mod").SelectMany(i => set.Sources(i).Where(s => s.Plugin.Manifest.Id == "mod")
                .SelectMany(s => s.Paths).Select(p => (i, p[..(p.IndexOfAny(['.', '[']) is >= 0 and var end ? end : p.Length)]))).Distinct())
            {
                Assert.False(JsonNode.DeepEquals(beneath.GetJson(id)![field], set.GetJson(id)![field]), $"Seed {seed}: the patch to {id} sets {field} to what it is.");
            }
            if (random.Next(3) == 0)
                Split(mod, random);
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "mod"), "*.json", SearchOption.AllDirectories))
                File.WriteAllBytes(file, ByHand(File.ReadAllBytes(file), random));
            if (random.Next(2) == 0)
                Assert.Empty(mod.Refresh());
            else
                mod = ModProject.Open(mod.Directory, folders);
        }

        // All of it back, and the mod says nothing.
        foreach (var id in records)
        {
            if (id.Namespace == "mod")
                Assert.True(mod.Remove(id));
            else
                mod.Set(id, (JsonObject)beneath.GetJson(id)!.DeepClone());
        }
        Assert.Empty(mod.Records);
        mod.Save();
        var bare = PluginSet.Load([.. folders, mod.Directory]);
        foreach (var id in records.Where(r => r.Namespace != "mod"))
        {
            Same((JsonObject)beneath.GetJson(id)!, bare.GetJson(id)!, id, seed);
            Assert.DoesNotContain(bare.Sources(id), s => s.Plugin.Manifest.Id == "mod");
        }
    }

    /// <summary>
    /// Every change the mod makes to a record set back on its own, in any order: each leaves just the others, and the last leaves the mod saying nothing
    /// of it. Then it's all undone.
    /// </summary>
    private static void BackOneByOne(ModProject mod, RecordId id, Random random, int seed)
    {
        if (ModChanges.Of(mod, id) is not { Kind: ChangeKind.Changed } change)
            return;
        var files = mod.Snapshot().Files!;
        var steps = 0;
        while (change.Fields.Count > 0)
        {
            var back = change.Fields[random.Next(change.Fields.Count)];
            ModChanges.SetBack(mod, id, back.Path);
            steps++;
            var left = ModChanges.Of(mod, id)?.Fields ?? [];
            Assert.True(change.Fields.Where(f => f != back).Select(Line).Order(StringComparer.Ordinal).SequenceEqual(left.Select(Line).Order(StringComparer.Ordinal)),
                $"Seed {seed}, {id}: with {Line(back)} set back,\n{string.Join('\n', change.Fields.Select(Line))}\nbecame\n{string.Join('\n', left.Select(Line))}");
            if (left.Count == 0)
                break;
            change = change with { Fields = left };
        }
        Assert.True(mod.FilesOf(id).Count == 0 || steps == 0, $"Seed {seed}: {id} has nothing left to set back, but {string.Join(", ", mod.FilesOf(id))} still has it.");
        Same(mod.GetJsonBeneath(id)!, mod.GetJson(id)!, id, seed);
        for (; steps > 0; steps--)
            Assert.True(mod.Undo());
        var again = mod.Snapshot().Files!;
        Assert.True(files.Count == again.Count && files.All(f => again[f.Key].AsSpan().SequenceEqual(f.Value)));

        static string Line(FieldChange f) => $"{f.Path} {f.Kind} {f.Beneath?.ToJsonString()} => {f.Now?.ToJsonString()}";
    }

    /// <summary>Some of a record's fields as they were.</summary>
    private static JsonObject Back(JsonObject record, JsonObject before, Random random)
    {
        foreach (var field in record.Select(f => f.Key).Union(before.Select(f => f.Key)).ToList())
        {
            if (random.Next(2) == 0)
                continue;
            if (before[field] is { } was)
                record[field] = was.DeepClone();
            else
                record.Remove(field);
        }
        return record;
    }

    /// <summary>One of the mod's records written in two places, as an author may: some of its fields, or of what's in them, in a patch of their own after the rest.</summary>
    private static void Split(ModProject mod, Random random)
    {
        if (mod.Records is not { Count: > 0 } records || records[random.Next(records.Count)] is var id && mod.FilesOf(id) is not [var file])
            return;
        var path = Path.Combine(mod.Directory, file);
        var root = JsonNode.Parse(File.ReadAllBytes(path) is [0xEF, ..] marked ? marked[3..] : File.ReadAllBytes(path), documentOptions: PluginJson.DocumentOptions)!;
        var record = (root as JsonArray ?? [root.DeepClone()]).OfType<JsonObject>().Single(o => (string?)(o["id"] ?? o["patch"]) == id.ToString());
        var apart = Apart(record, RecordTypes.ClassOf(id.Type), random);
        if (apart.Count == 0 || record.Count == 1)
            return;
        apart.Insert(0, "patch", id.ToString());
        File.WriteAllText(path, (root is JsonArray ? root : record).ToJsonString());
        var late = Path.Combine(mod.Directory, "records", $"zz{random.Next(1_000_000):D6}.json");
        File.WriteAllText(late, new JsonArray(apart).ToJsonString());
    }

    /// <summary>Takes some of an object's fields out of it, such that a patch with them gives them back.</summary>
    private static JsonObject Apart(JsonObject o, Type? type, Random random)
    {
        var apart = new JsonObject();
        foreach (var (name, value) in o.Where(f => f.Key is not ("id" or "patch" or "type" or "op")).ToList())
        {
            var property = RecordSchema.Find(type, name);
            if (value is JsonObject nested && property is not null && RecordSchema.DictionaryTypes(property.Type) is null && !RecordSchema.IsPlainList(property))
            {
                var part = Apart(nested, RecordSchema.Concrete(property.Type, nested), random);
                if (part.Count > 0)
                    apart[name] = part;
            }
            else if (value is JsonArray list && property?.Keyed is not null)
            {
                var part = list.Where(e => e![MergePatch.RemoveField] is null && e[property.Keyed.Keys[0]]!.GetValueKind() == JsonValueKind.String && random.Next(2) == 0).ToList();
                foreach (var e in part)
                    list.Remove(e);
                if (part.Count > 0)
                    apart[name] = new JsonArray([.. part]);
            }
            else if (random.Next(3) == 0 && !(value is JsonValue v && v.GetValueKind() == JsonValueKind.String))
            {
                // Or what it isn't there, for the patch to set right.
                if (value is JsonValue && random.Next(3) == 0)
                    o[name] = 12345;
                else
                    o.Remove(name);
                apart[name] = value?.DeepClone();
            }
        }
        return apart;
    }

    /// <summary>A file as its author leaves it after a while: with comments, blank lines and spacing of their own, and trailing commas.</summary>
    private static byte[] ByHand(byte[] text, Random random)
    {
        var result = new StringBuilder();
        var source = Encoding.UTF8.GetString(text).TrimStart('\uFEFF');
        var newLine = source.Contains("\r\n", StringComparison.Ordinal) || random.Next(4) == 0 ? "\r\n" : "\n";
        var inString = false;
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            var isComment = !inString && c == '/';
            if (isComment)
            {
                // Over what's there already.
                var end = source[i + 1] == '*' ? source.IndexOf("*/", i + 2, StringComparison.Ordinal) + 2 : source.IndexOf('\n', i);
                result.Append(source, i, (end < 0 ? source.Length : end) - i);
                i = (end < 0 ? source.Length : end) - 1;
                continue;
            }
            if (inString && c == '\\')
            {
                result.Append(c).Append(source[++i]);
                continue;
            }
            if (c == '"')
                inString = !inString;
            if (!inString && c is '{' or '[' or '}' or ']' or ',' && random.Next(12) == 0)
            {
                var note = random.Next(6) switch
                {
                    0 => " /* a, \"b\": [c] */ ",
                    1 => " // a } note, here " + newLine,
                    2 => newLine + newLine,
                    3 => $"{newLine}    // on a line{newLine}\t",
                    4 => "  ",
                    _ => $" // one{newLine}  /* and */ // another{newLine}",
                };
                // A trailing comma too, where something comes before the bracket.
                if (c is '}' or ']' && random.Next(3) == 0 && result.ToString().TrimEnd() is [.., not (',' or '{' or '[' or '/')] before && !LastLineHasComment(before))
                    result.Append(',');
                if (c is '}' or ']')
                    result.Append(note).Append(c);
                else
                    result.Append(c).Append(note);
            }
            else
            {
                result.Append(c);
            }
        }
        var bytes = Encoding.UTF8.GetBytes(result.ToString());
        using (JsonDocument.Parse(bytes, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
            return random.Next(4) == 0 ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes;
    }

    private static bool LastLineHasComment(string text) => text[(text.LastIndexOf('\n') + 1)..].Contains("/", StringComparison.Ordinal);

    // ---- Comparing -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Whether a record is what was asked for, not going by the writer's own comparison: alike as JSON but for an empty value where there's
    /// none, and where it reads as its class, the same record.
    /// </summary>
    private static void Same(JsonObject want, JsonObject got, RecordId id, int seed)
    {
        var type = RecordTypes.ClassOf(id.Type)!;
        // A patch to another's keyed list can't order it, and no order of a record's fields means anything.
        var (a, b) = (Plain(want, type), Plain(got, type));
        Assert.True(JsonNode.DeepEquals(a, b), $"Seed {seed}, {id}, wanted\n{want}\ngot\n{got}");
        if (Written(want, type) is { } read)
            Assert.True(JsonNode.DeepEquals(Plain(read, type, all: true), Plain(Written(got, type)!, type, all: true)), $"Seed {seed}, {id} reads otherwise, wanted\n{want}\ngot\n{got}");
    }

    private static JsonObject? Written(JsonObject record, Type type)
    {
        try
        {
            var resolved = PositionalLists.Resolve(record, type, p => p switch { "under" => 1, "mod" => 2, _ => 0 }, out _);
            return (JsonObject)JsonSerializer.SerializeToNode(resolved.Deserialize(type, PluginJson.Options), type, PluginJson.Complete)!;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonObject Plain(JsonObject o, Type? type, bool all = false)
    {
        var map = type is null ? null : RecordSchema.DictionaryTypes(type);
        var concrete = type is null || map is not null ? null : RecordSchema.Concrete(type, o);
        var plain = new JsonObject();
        foreach (var (name, value) in o)
        {
            if (map is null && value is null or JsonArray { Count: 0 }
                || !all && map is null && value is JsonValue v && (v.GetValueKind() == JsonValueKind.False || v.GetValueKind() == JsonValueKind.Number && (double)v == 0))
                continue;
            var property = RecordSchema.Find(concrete, name);
            var of = map?.Value ?? property?.Type;
            of = of is null ? null : Nullable.GetUnderlyingType(of) ?? of;
            if (value is JsonObject { Count: 0 } && of is not null && RecordSchema.DictionaryTypes(of) is not null)
                continue;
            plain[name] = value switch
            {
                JsonObject nested => Plain(nested, of, all),
                JsonArray list => new JsonArray([.. (property?.Keyed is { } keyed ? list.OrderBy(keyed.KeyOf, StringComparer.Ordinal) : (IEnumerable<JsonNode?>)list)
                    .Select(e => e is JsonObject item ? Plain(item, of is null ? null : RecordSchema.ElementType(of), all) : e?.DeepClone())]),
                _ => value?.DeepClone(),
            };
        }
        return plain;
    }

    // ---- Editing ---------------------------------------------------------------------------------------------------------

    /// <summary>Edits a record's JSON at random, by what its type says each field is.</summary>
    private sealed class Mutator(Random random, PluginSet set, string plugin)
    {
        private int _names;

        public JsonObject Edit(JsonObject record, string type, int edits)
        {
            var edited = (JsonObject)record.DeepClone();
            var others = set.IdsOf(type);
            for (; edits > 0; edits--)
            {
                var other = others.Count == 0 ? edited : set.GetJson(others[random.Next(others.Count)])!;
                Object(edited, other, RecordTypes.ClassOf(type)!, own: record["id"]!.ToString().StartsWith(plugin + ":", StringComparison.Ordinal), top: true);
            }
            return edited;
        }

        /// <summary>Edits something in an object, with another of the same type to take values from.</summary>
        private void Object(JsonObject o, JsonObject other, Type type, bool own, bool top = false)
        {
            var kind = RecordSchema.DiscriminatorField(type);
            var concrete = RecordSchema.Concrete(type, o);
            var fields = o.Select(f => f.Key).Concat(RecordSchema.Concrete(type, other) == concrete ? other.Select(f => f.Key) : []).Distinct()
                .Where(f => f != kind && !(top && f == "id") && RecordSchema.Find(concrete, f) is not null).ToList();
            if (fields.Count == 0)
                return;
            var field = fields[random.Next(fields.Count)];
            var property = RecordSchema.Find(concrete, field)!;
            var of = Nullable.GetUnderlyingType(property.Type) ?? property.Type;
            switch (o[field])
            {
                case null:
                    o[field] = other[field]?.DeepClone();
                    if (property.Keyed is { } keyed && o[field] is JsonArray taken)
                        Rename(taken, keyed, own);
                    break;
                case JsonObject map when RecordSchema.DictionaryTypes(of) is not null:
                    Map(map, other[field] as JsonObject);
                    break;
                case JsonObject nested:
                    if (random.Next(6) == 0)
                        o.Remove(field);
                    else if (RecordSchema.DiscriminatorField(of) is not null && other[field] is JsonObject another && random.Next(2) == 0)
                        o[field] = another.DeepClone();
                    else
                        Object(nested, other[field] as JsonObject ?? nested, of, own);
                    break;
                case JsonArray list when property.Keyed is { } key:
                    Keyed(list, other[field] as JsonArray ?? list, key, own);
                    break;
                case JsonArray list when RecordSchema.IsPlainList(property):
                    Plain(list, other[field] as JsonArray ?? list, RecordSchema.ElementType(of)!, own);
                    break;
                case JsonArray vector:
                    vector[random.Next(vector.Count)] = random.Next(-50, 50) / 2.0;
                    break;
                case JsonValue value:
                    if (random.Next(8) == 0)
                        o.Remove(field);
                    else
                        o[field] = Scalar(value);
                    break;
            }
        }

        private JsonNode Scalar(JsonValue value) => value.GetValueKind() switch
        {
            JsonValueKind.True => false,
            JsonValueKind.False => true,
            JsonValueKind.Number => random.Next(4) switch { 0 => 0, 1 => (double)value + 1, 2 => (double)value * 0.5, _ => random.Next(300) },
            _ => (string)value! is var text && RecordId.TryParse(text, out var id) && RecordTypes.ClassOf(id.Type) is not null && set.IdsOf(id.Type) is { Count: > 0 } ids
                ? ids[random.Next(ids.Count)].ToString()
                : random.Next(4) switch { 0 => text + " // not, a \"comment\"", 1 => "é \\ \u2028 /* */ {" + text, 2 => "", _ => text + "!" },
        };

        private void Map(JsonObject map, JsonObject? other)
        {
            if (map.Count > 0 && random.Next(3) == 0)
                map.Remove(map.ElementAt(random.Next(map.Count)).Key);
            else if (other is { Count: > 0 } && random.Next(2) == 0)
            {
                var (key, value) = other.ElementAt(random.Next(other.Count));
                map[key] = value?.DeepClone();
            }
            else if (map.Count > 0 && map.ElementAt(random.Next(map.Count)) is { Value: JsonValue scalar } at)
                map[at.Key] = Scalar(scalar);
        }

        private void Keyed(JsonArray list, JsonArray other, RecordSchema.KeyedList keyed, bool own)
        {
            switch (random.Next(5))
            {
                case 0 when list.Count > 0:
                    list.RemoveAt(random.Next(list.Count));
                    break;
                case 1 when other.Count > 0:
                    var added = new JsonArray(other[random.Next(other.Count)]!.DeepClone());
                    Rename(added, keyed, own);
                    var element = added[0]!.DeepClone();
                    if (list.All(e => keyed.KeyOf(e) != keyed.KeyOf(element)))
                        list.Insert(random.Next(list.Count + 1), element);
                    break;
                case 2 when list.Count > 0 && other.Count > 0:
                    // Another element, maybe of another kind, in one's place.
                    var at = random.Next(list.Count);
                    var replaced = (JsonObject)other[random.Next(other.Count)]!.DeepClone();
                    foreach (var key in keyed.Keys)
                        replaced[key] = list[at]![key]!.DeepClone();
                    list[at] = replaced;
                    break;
                default:
                    if (list.Count > 0)
                    {
                        var edited = (JsonObject)list[random.Next(list.Count)]!;
                        var was = keyed.Keys.Select(k => edited[k]!.DeepClone()).ToList();
                        Object(edited, other.Count > 0 ? (JsonObject)other[random.Next(other.Count)]! : edited, keyed.ElementType, own);
                        for (var k = 0; k < was.Count; k++)
                            edited[keyed.Keys[k]] = was[k];
                    }
                    break;
            }
        }

        /// <summary>Gives elements taken from elsewhere keys of their own, in a positional list by the plugin's names.</summary>
        private void Rename(JsonArray elements, RecordSchema.KeyedList keyed, bool own)
        {
            if (!keyed.Positional)
                return;
            foreach (var element in elements)
                element![keyed.Keys[0]] = own && random.Next(2) == 0 ? 10000 + _names++ : $"{plugin}:n{_names++}_{random.Next(1_000_000)}";
        }

        private void Plain(JsonArray list, JsonArray other, Type elementType, bool own)
        {
            switch (random.Next(6))
            {
                case 0 when list.Count > 0:
                    list.RemoveAt(random.Next(list.Count));
                    break;
                case 1 or 2 when other.Count > 0:
                    list.Insert(random.Next(list.Count + 1), other[random.Next(other.Count)]?.DeepClone());
                    break;
                case 3 when list.Count > 1:
                    var moved = list[random.Next(list.Count)];
                    var copy = moved?.DeepClone();
                    list.Remove(moved);
                    list.Insert(random.Next(list.Count + 1), copy);
                    break;
                default:
                    if (list.Count == 0)
                        break;
                    var at = random.Next(list.Count);
                    if (list[at] is JsonObject o && RecordSchema.DictionaryTypes(elementType) is null)
                        Object(o, other.Count > 0 && other[random.Next(other.Count)] is JsonObject from ? from : o, elementType, own);
                    else if (list[at] is JsonValue v)
                        list[at] = Scalar(v);
                    break;
            }
        }
    }
}
