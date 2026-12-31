using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The sample mod (<c>mods/sample</c>) made and changed by the mod writer (docs/systems/mod-writer.md) over NA 1.0's base plugin: made from an
/// empty folder by handing over each record as it should be, as the editor will, and changed a value at a time with everything else in its files,
/// comments mostly, left as it was.
/// </summary>
public sealed class ModProjectSampleTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static string SampleFolder => Path.Combine(TestRoms.RepoRoot(), "mods", "sample");

    private string Base => fixture.Data.Dir;

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    /// <summary>
    /// Every record and patch, as someone making the mod thinks of them: the quest's records whole, the chunks with their new objects in, the
    /// spell as it plays now.
    /// </summary>
    private ModProject Make()
    {
        var sample = PluginSet.Load([Base, SampleFolder]);
        var mod = ModProject.Create(Path.Combine(_temp.Root, "sample"),
            new PluginManifest("sample", "Maren the Ranger (sample mod)", "1.0.0", ["aidyn"]), [Base]);

        // New records, in a file for the quest or wherever the mod puts them.
        foreach (var id in sample.Ids.Where(i => i.Namespace == "sample").OrderBy(i => i.ToString(), StringComparer.Ordinal))
            mod.Set(id, sample.GetJson(id)!, id.Type is "flag" or "journal" or "item" ? "records/quest.json" : null);

        // The spell, as its class.
        var flames = Id("aidyn:spell/0x0303");
        var spell = mod.TryGet<SpellRecord>(flames)!;
        mod.Set(flames, spell with
        {
            Stamina = 7,
            Description = sample.Get<SpellRecord>(flames).Description,
            Effects = [((DamageEffect)spell.Effects![0]) with { DiceCount = new Magnitude(2, 0.5f) }],
        });

        // Maren and her post, each put in the chunk as a page of the editor would, and her chest, all undone as one.
        mod.Change(Id("aidyn:chunk/0/I08"), chunk => Objects(chunk).Add(Object(sample, "aidyn:chunk/0/I08", "sample:maren")));
        mod.Change(Id("aidyn:chunk/0/I08"), chunk => Objects(chunk).Add(Object(sample, "aidyn:chunk/0/I08", "sample:post")));
        mod.Together("Add the chest", () =>
        {
            mod.Change(Id("aidyn:chunk/0/K08"), chunk => Objects(chunk).Add(Object(sample, "aidyn:chunk/0/K08", "sample:chest")));
            mod.Change(Id("aidyn:chunk/0/K08"), chunk => Objects(chunk).Add(Object(sample, "aidyn:chunk/0/K08", "sample:chest_look")));
        });
        // Her tally beside the game's HUD.
        mod.Change(Id("aidyn:game/0"), game => game["alongside"] = sample.GetJson(Id("aidyn:game/0"))!["alongside"]!.DeepClone());
        foreach (var lua in new[] { "bounty.lua", "tally.lua" })
            mod.SetLua(lua, File.ReadAllText(Path.Combine(SampleFolder, "lua", lua)));
        return mod;
    }

    private static JsonArray Objects(JsonObject chunk) => (JsonArray)chunk["objects"]!;

    private static JsonNode Object(PluginSet set, string chunk, string name) =>
        Objects(set.GetJson(Id(chunk))!).Single(o => o!["index"] is JsonValue v && v.TryGetValue(out string? key) && key == name)!.DeepClone();

    /// <summary>Each thing the sample has, renamed and back: the mod is whole under the new name, and every byte is what it was once it has the old one again (docs/systems/mod-writer.md#renaming).</summary>
    [Fact]
    public void WhateverTheSampleHasCanBeRenamedAndBack()
    {
        var folder = Path.Combine(_temp.Root, "sample");
        foreach (var file in Directory.EnumerateFiles(SampleFolder, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(folder, Path.GetRelativePath(SampleFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        var session = ModSession.Over(_temp.Root, ModProject.Open(folder, [Base]));
        Dictionary<string, string> Files() => session.Mod!.Snapshot().Files!.ToDictionary(f => f.Key, f => Encoding.UTF8.GetString(f.Value));
        var was = Files();
        List<RecordId> all = [.. session.Touched.Where(r => r.Namespace == "sample"), .. new[] { "0/I08/sample:maren", "0/I08/sample:post", "0/K08/sample:chest", "0/K08/sample:chest_look" }.Select(o => Id($"aidyn:mapobject/{o}"))];
        Assert.True(all.Count > 12);
        foreach (var id in all)
        {
            var now = new RecordRename(session, id).Do("Something Else").Now;
            Assert.NotEqual(was, Files());
            Assert.All(Files().Where(f => f.Key != "plugin.json"), f => Assert.DoesNotMatch($"{Regex.Escape(id.ToString())}(?![a-z_])", f.Value));
            var report = session.CheckRest().Report;
            Assert.True(report.IsClean, $"{id}: {report.Describe()}");
            new RecordRename(session, now).Do(id.ToString());
            var back = Files();
            Assert.Equal(was.Keys.Order(StringComparer.Ordinal), back.Keys.Order(StringComparer.Ordinal));
            foreach (var (file, text) in was)
                Assert.True(text == back[file], $"{id} there and back changes {file}:\n{back[file]}");
        }
    }

    [Fact]
    public void TheSampleModIsMadeFromNothing()
    {
        var mod = Make();
        Assert.False(Directory.Exists(mod.Directory));
        mod.Save();
        Assert.Empty(mod.Unsaved);

        var (made, sample) = (PluginSet.Load([Base, mod.Directory]), PluginSet.Load([Base, SampleFolder]));
        var report = made.Validate(unread: false);
        Assert.True(report.IsClean, report.Describe());
        Assert.Empty(made.Conflicts);
        Assert.Equal(sample.Ids.ToHashSet(), made.Ids.ToHashSet());
        var touched = sample.Ids.Where(i => sample.Sources(i).Count > 0).ToList();
        Assert.Equal(44, touched.Count);
        foreach (var id in touched)
        {
            Assert.True(JsonNode.DeepEquals(sample.GetJson(id), made.GetJson(id)), $"{id}\n{made.GetJson(id)}");
            // The same patch, too: the paths it sets are the sample's.
            Assert.Equal(sample.Sources(id).SelectMany(s => s.Paths).Order(), made.Sources(id).SelectMany(s => s.Paths).Order());
        }
        var manifest = PluginSet.Load([Base, mod.Directory]).Plugins[1].Manifest;
        Assert.Equal(("sample", "Maren the Ranger (sample mod)", "1.0.0", "aidyn"), (manifest.Id, manifest.Name, manifest.Version, Assert.Single(manifest.Dependencies!)));
        Assert.Equal(File.ReadAllBytes(Path.Combine(SampleFolder, "lua", "bounty.lua")), File.ReadAllBytes(Path.Combine(mod.Directory, "lua", "bounty.lua")));
    }

    /// <summary>The spell's patch is the sample's, which takes the base's effect out and leaves one that another mod adds.</summary>
    [Fact]
    public void DragonFlamesKeepsAnotherModsEffect()
    {
        var mod = Make();
        mod.Save();
        var other = _temp.Mod("other", """{ "patch": "aidyn:spell/0x0303", "effects": { "$append": [{ "type": "lua", "script": "x", "handler": "burn" }] } }""");
        foreach (var order in new[] { new[] { mod.Directory, other }, [other, mod.Directory] })
        {
            var set = PluginSet.Load([Base, .. order]);
            var effects = set.Get<SpellRecord>(Id("aidyn:spell/0x0303")).Effects!;
            Assert.Equal([typeof(DamageEffect), typeof(LuaEffect)], effects.Select(e => e.GetType()));
            Assert.Equal(0.5f, ((DamageEffect)effects[0]).DiceCount.PerLevel);
            Assert.Empty(set.Conflicts);
        }
    }

    /// <summary>New text looks as the sample's files do: a conversation's nodes a line each, a person's objects over lines, short values on one.</summary>
    [Fact]
    public void NewFilesAreLaidOutAsTheSamplesAre()
    {
        var mod = Make();
        mod.Save();
        string Text(string file) => File.ReadAllText(Path.Combine(mod.Directory, file));
        string Sample(string file) => Regex.Replace(File.ReadAllText(Path.Combine(SampleFolder, file)), @"^\s*//.*\r?\n", "", RegexOptions.Multiline).ReplaceLineEndings("\n");

        Assert.Equal(Sample("plugin.json"), Text("plugin.json"));
        // But for its short maps, which the writer keeps on a line.
        static string Flat(string text) => Regex.Replace(text, @"\s+", " ");
        Assert.Equal(Flat(Sample("records/maren.json")), Flat(Text("records/entities/maren.json")));
        Assert.Equal(Regex.Replace(Sample("records/maren-talk.json"), @"\n\n+", "\n"), Text("records/scripts/maren.json"));
        Assert.Equal(Sample("records/i08.json"), Text("records/chunks/0/I08.json"));
        Assert.Contains("\n    \"effects\": {\n      \"$remove\": [0],\n      \"$after\": {\n        \"0\": [{ \"type\": \"damage\", ", Text("records/spells.json"), StringComparison.Ordinal);
    }

    /// <summary>One value changed in each of the sample's files: only that value's text differs.</summary>
    [Theory]
    [InlineData("plugin.json", "\"1.0.0\"", "\"1.1.0\"")]
    [InlineData("records/bounty.json", "\"sample:flag/returned\"", "\"sample:flag/asked\"")]
    [InlineData("records/dragon-flames.json", "0.5", "0.25")]
    [InlineData("records/i08.json", "240", "120")]
    [InlineData("records/k08.json", "30", "25")]
    [InlineData("records/maren-talk.json", "\"You're not one of the Mirari.\"", "\"You aren't one of the Mirari.\"")]
    [InlineData("records/maren.json", "1.7", "1.65")]
    [InlineData("records/quest.json", "900", "850")]
    public void OneValueChangedChangesOnlyItsText(string file, string was, string now)
    {
        var folder = Copy();
        var before = File.ReadAllText(Path.Combine(folder, file));
        // The last place it's written, which is the value's and not a comment's.
        var at = before.LastIndexOf(was, StringComparison.Ordinal);
        var after = before[..at] + now + before[(at + was.Length)..];

        var mod = ModProject.Open(folder, [Base]);
        JsonNode Value(string json) => JsonNode.Parse(json)!;
        switch (file)
        {
            case "plugin.json":
                mod.SetManifest(mod.Manifest with { Version = "1.1.0" });
                break;
            case "records/bounty.json":
                mod.Change(Id("sample:trigger/bounty"), r => r["if"]![1]!["flag"] = Value(now));
                break;
            case "records/dragon-flames.json":
                mod.Change(Id("aidyn:spell/0x0303"), r => r["effects"]![0]!["diceCount"]!["perLevel"] = Value(now));
                break;
            case "records/i08.json":
                mod.Change(Id("aidyn:chunk/0/I08"), r => Objects(r)[^1]!["wait"] = Value(now));
                break;
            case "records/k08.json":
                mod.Change(Id("aidyn:chunk/0/K08"), r => Objects(r)[^1]!["radius"] = Value(now));
                break;
            case "records/maren-talk.json":
                mod.Change(Id("sample:script/maren"), r => r["nodes"]![4]!["text"] = Value(now));
                break;
            case "records/maren.json":
                var maren = mod.TryGet<EntityRecord>(Id("sample:entity/maren"))!;
                mod.Set(Id("sample:entity/maren"), maren with { Body = maren.Body! with { Height = 1.65f } });
                break;
            default:
                var bow = mod.TryGet<ItemRecord>(Id("sample:item/marens_bow"))!;
                mod.Set(Id("sample:item/marens_bow"), bow with { Price = 850 });
                break;
        }
        Assert.Equal([file], mod.Save());
        Assert.Equal(after, File.ReadAllText(Path.Combine(folder, file)));
        foreach (var other in Directory.EnumerateFiles(SampleFolder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(SampleFolder, f)).Where(f => f.Replace('\\', '/') != file))
            Assert.Equal(File.ReadAllBytes(Path.Combine(SampleFolder, other)), File.ReadAllBytes(Path.Combine(folder, other)));
    }

    /// <summary>Every record of the sample's handed back as it is, as JSON and as its class, changes nothing.</summary>
    [Fact]
    public void HandingBackWhatWasReadChangesNothing()
    {
        var mod = ModProject.Open(Copy(), [Base]);
        Assert.Equal(44, mod.Records.Count);
        foreach (var id in mod.Records)
        {
            Assert.False(mod.Set(id, mod.GetJson(id)!).Changed, $"{id}");
            typeof(ModProjectSampleTests).GetMethod(nameof(HandBack), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
                .MakeGenericMethod(RecordTypes.ClassOf(id.Type)!).Invoke(null, [mod, id]);
        }
        Assert.Empty(mod.Unsaved);
        Assert.Null(mod.Undoable);
    }

    private static void HandBack<T>(ModProject mod, RecordId id) where T : class => Assert.False(mod.Set(id, mod.TryGet<T>(id)!).Changed, $"{id} as a {typeof(T).Name}");

    /// <summary>The spell set back to the base's leaves its patch field by field, and then the patch goes, its file's comments staying.</summary>
    [Fact]
    public void SettingBackTakesTheFieldOutOfThePatch()
    {
        var mod = ModProject.Open(Copy(), [Base]);
        var id = Id("aidyn:spell/0x0303");
        var file = Path.Combine(mod.Directory, "records", "dragon-flames.json");
        mod.Change(id, r => r["stamina"] = mod.GetJsonBeneath(id)!["stamina"]!.DeepClone());
        mod.Save();
        var text = File.ReadAllText(file);
        Assert.DoesNotContain("stamina", text, StringComparison.Ordinal);
        Assert.Contains("\"$remove\": [0],", text, StringComparison.Ordinal);
        Assert.Contains("// take out the first effect", text, StringComparison.Ordinal);

        mod.Set(id, mod.GetJsonBeneath(id)!);
        Assert.Empty(mod.FilesOf(id));
        mod.Save();
        Assert.Contains("// A rebalanced spell.", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Empty(PluginSet.Load([Base, mod.Directory]).Sources(id));

        // And every step back again.
        while (mod.Undo())
        {
        }
        mod.Save();
        Assert.Equal(File.ReadAllText(Path.Combine(SampleFolder, "records", "dragon-flames.json")), File.ReadAllText(file));
    }

    /// <summary>The sample in a folder of the test's.</summary>
    private string Copy()
    {
        var folder = Path.Combine(_temp.Root, "sample");
        foreach (var file in Directory.EnumerateFiles(SampleFolder, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(folder, Path.GetRelativePath(SampleFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        return folder;
    }
}
