using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// What a mod's mistakes cost as it loads (docs/systems/plugins.md#when-a-mod-is-broken): the plugin, the file or the object they're in, and no
/// more, each a problem with its place, while everything else is there for the editor to fix them in. The game and the tools refuse such a set,
/// with everything that's wrong.
/// </summary>
public sealed class BrokenModTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A map with an object, a script of two lines, flags 1 and 2, and a trigger.</summary>
    private const string Base = """
        [
          { "id": "aidyn:flag/1", "label": "one" }, { "id": "aidyn:flag/2", "label": "two" },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "nodes": [
            { "index": 0, "kind": "Menu", "text": "Well?", "links": [1] },
            { "index": 1, "kind": "Line", "text": "Bye.", "setup": [{ "op": "camera.time", "ticks": 10 }], "effect": { "op": "script.end" } }
          ] },
          { "id": "aidyn:trigger/0", "on": "script.ended", "subject": "aidyn:script/0x0001", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] },
          { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
            { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1, "cells": [0] }
          ], "grid": { "origin": [0, 0], "cellSize": [10, 10], "columns": 1, "rows": 1 } }
        ]
        """;

    private const string Import = """{ "importer": IMPORTER, "rom": "x", "romVersion": "NA 1.0" }""";

    private static readonly RecordId TheScript = Script(0x0001), One = Flag(1), Two = Flag(2), Trigger = RecordId.Parse("aidyn:trigger/0"),
        TheChunk = RecordId.Parse("aidyn:chunk/0/I08");

    private void Installed()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Base));
        _temp.AddRaw(BasePlugin.Folder, $$"""
            { "id": "aidyn", "name": "Base", "version": "1.0.0", "import": {{Import.Replace("IMPORTER", BasePlugin.ImporterVersion.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)}} }
            """);
    }

    /// <summary>The base and these files of a mod, <c>mm</c>, loaded past their mistakes.</summary>
    private PluginSet WithMod(params (string File, string Json)[] files)
    {
        Installed();
        _temp.Add("mm", ["aidyn"], files);
        return PluginSet.LoadInstalledWithProblems(_temp.Root);
    }

    private static string Where(PluginProblem p) => $"{p.Plugin} {p.Where} {p.About}".TrimEnd();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static string Label(PluginSet set, RecordId flag) => set.Get<FlagRecord>(flag).Label!;

    [Fact]
    public void AnUnreadableFileCostsThatFileAndSaysItsLine()
    {
        var set = WithMod(("a.json", "[\n  { \"id\": \"mm:flag/a\" },\n  { \"id\": \"mm:flag/b\" \"label\": \"no comma\" }\n]"), ("b.json", """{ "id": "mm:flag/c" }"""));

        var problem = Assert.Single(set.LoadProblems);
        Assert.Equal("mm records/a.json:3", Where(problem));
        Assert.DoesNotContain("LineNumber", problem.Message, StringComparison.Ordinal);
        Assert.Equal(["aidyn:flag/1", "aidyn:flag/2", "mm:flag/c"], set.IdsOf(RecordTypes.Flag).Select(i => i.ToString()));
    }

    /// <summary>
    /// A file that parses but whose text can't all be read, saved in Windows' old encoding or with half a character spelt out, costs that file and stops the game,
    /// where it was once found only as something read the string.
    /// </summary>
    [Theory]
    [InlineData("caf\u00E9", "save the file as UTF-8")]
    [InlineData("\\uD83D!", "half of a character")]
    [InlineData("ok\", // caf\u00E9\n\"journal\": \"mm:journal/a", "save the file as UTF-8")]
    public void AFileWhoseTextCantBeReadCostsThatFileAndSaysItsLine(string label, string message)
    {
        Installed();
        _temp.Add("mm", ["aidyn"], ("b.json", """{ "id": "mm:flag/c" }"""));
        File.WriteAllBytes(Path.Combine(_temp.Root, "mm", "records", "a.json"),
            System.Text.Encoding.Latin1.GetBytes($"[\r\n  {{ \"id\": \"mm:flag/a\" }},\r\n  {{ \"id\": \"mm:flag/b\", \"label\": \"{label}\" }}\r\n]"));
        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);

        var problem = Assert.Single(set.LoadProblems);
        Assert.Equal("mm records/a.json:3", Where(problem));
        Assert.Contains(message, problem.Message, StringComparison.Ordinal);
        Assert.Equal(["aidyn:flag/1", "aidyn:flag/2", "mm:flag/c"], set.IdsOf(RecordTypes.Flag).Select(i => i.ToString()));
        Assert.NotNull(PluginCatalog.Build(set).Find(Id("mm:flag/c")));
        Assert.Contains("records/a.json:3: ", Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalledChecked(_temp.Root)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "id": "mm:flg/a" }""", "\"flg\" isn't a record type", "")]
    [InlineData("""{ "id": "mm:flag/A name" }""", "isn't a record ID", "")]
    [InlineData("""{ "id": 5 }""", "5 isn't a record ID", "")]
    [InlineData("""{ "id": null }""", "isn't a record ID", "")]
    [InlineData("""{ "label": "neither" }""", "exactly one of", "")]
    [InlineData("""{ "id": "mm:flag/a", "patch": "aidyn:flag/1" }""", "exactly one of", "")]
    [InlineData("\"text\"", "holds objects", "")]
    [InlineData("null", "holds objects", "")]
    [InlineData("""{ "id": "mm:flag/x", "label": "a", "label": "b" }""", "'label'", "")]
    [InlineData("""{ "patch": "aidyn:flag/1", "formula": { "operand": 1, "operand": 2 } }""", "'operand'", "")]
    [InlineData("""{ "patch": "aidyn:flag/77", "label": "x" }""", "no earlier plugin defines", "aidyn:flag/77")]
    [InlineData("""{ "id": "aidyn:flag/77", "label": "x" }""", "own namespace", "aidyn:flag/77")]
    [InlineData("""{ "id": "mm:flag/first" }""", "defined twice, in records/a.json", "mm:flag/first")]
    [InlineData("""{ "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "npc", "index": 900 }] }""", "only the record's definer numbers", "aidyn:chunk/0/I08")]
    [InlineData("""{ "patch": "aidyn:trigger/0", "do": { "$insert": [] } }""", "isn't one", "aidyn:trigger/0")]
    public void ABadObjectCostsThatObject(string bad, string message, string record)
    {
        var set = WithMod(("a.json", $$"""
            [
              { "id": "mm:flag/first" },
              {{bad}},
              { "patch": "aidyn:flag/2", "label": "patched" },
            ]
            """));

        var problem = Assert.Single(set.LoadProblems);
        Assert.Equal($"mm records/a.json:3 {record}".TrimEnd(), Where(problem));
        Assert.Contains(message, problem.Message, StringComparison.Ordinal);
        Assert.True(set.Contains(Id("mm:flag/first")));
        Assert.Equal(("one", "patched"), (Label(set, One), Label(set, Two)));
        Assert.Equal(problem.ToString(), Assert.Single(set.Validate(unread: false).Load).ToString());
    }

    [Fact]
    public void APatchThatFailsPartwayLeavesTheRecordItsSettersAndItsListsAsTheyWere()
    {
        // The first patch is sound, and later ones' operations and the conflict report must see it alone.
        var set = WithMod(("a.json", """
            [
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "setup": { "$append": [{ "op": "camera.time", "ticks": 20 }] } }] },
              { "patch": "aidyn:script/0x0001", "mode": "Cutscene", "nodes": [
                { "index": 1, "text": "Changed.", "setup": { "$prepend": [{ "op": "camera.time", "ticks": 5 }], "$remove": [0, 9] } },
                { "index": "mm:new", "kind": "Line", "text": "New." },
                { "index": 7, "kind": "Line" } ] },
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "setup": { "$append": [{ "op": "camera.time", "ticks": 30 }] } }] }
            ]
            """));

        Assert.Equal(["nodes[1].setup", "nodes[7]"], set.LoadProblems.Select(p => p.Path));
        Assert.All(set.LoadProblems, p => Assert.Equal("mm records/a.json:3 aidyn:script/0x0001", Where(p)));
        var script = set.Get<ScriptRecord>(TheScript);
        Assert.Equal(2, script.Nodes.Count);
        Assert.Equal("Bye.", script.NodeAt(1)!.Text);
        Assert.Equal([10, 20, 30], script.NodeAt(1)!.Setup!.Cast<ScriptOp.CameraTime>().Select(o => o.Ticks));
        Assert.Equal(["aidyn"], set.Setters(TheScript, "mode"));
        Assert.Equal(["aidyn"], set.Setters(TheScript, "nodes[1].text"));
        Assert.Equal(["aidyn", "mm"], set.Setters(TheScript, "nodes[1].setup"));
        Assert.True(set.ValidateHeld().Problems.Count == 0, set.ValidateHeld().Describe());
    }

    [Fact]
    public void WhatFollowsFromASkippedObjectIsCountedRatherThanListed()
    {
        var set = WithMod(("a.json", """
            [
              { "id": "mm:flag/lost" "label": "a comma short" },
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": "mm:lostNode", "kind": "Line", "text": "Gone." }] }
            ]
            """), ("b.json", """
            [
              { "id": "mm:flg/misspelt" },
              { "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "savePoint", "index": "mm:shrine", "position": [1, 0, 1], "radius": 1 }, { "index": "shrine" }] }
            ]
            """), ("c.json", """
            [
              { "patch": "mm:flag/lost", "label": "x" },
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": 0, "links": { "$append": ["mm:lostNode"] } }] },
              { "patch": "aidyn:chunk/0/I08", "objects": [{ "index": "mm:shrine", "radius": 2 }] },
              { "id": "mm:trigger/t", "on": "script.ended", "subject": "aidyn:script/0x0001", "do": [
                { "op": "flag.set", "flag": "mm:flag/lost" }, { "op": "flag.set", "flag": "mm:flag/misspelt" }, { "op": "flag.set", "flag": "mm:flag/typo" } ] }
            ]
            """));
        var report = set.Validate(unread: false);

        Assert.Equal(["mm records/a.json:2", "mm records/b.json:2", "mm records/b.json:3 aidyn:chunk/0/I08"], report.Load.Select(Where));
        // The base's terrain, shown only once the chunk is patched, isn't in this base; the trigger's typo is the mod's own.
        var problem = Assert.Single(report.Problems, p => p.Plugin == "mm");
        Assert.Equal("records/c.json:5: mm:trigger/t do[2].flag: mm:flag/typo names a record no plugin has.", problem.ToString());
        // The patch to the lost flag, the link to the lost node, the two references to the lost flags, and the piece of a shrine, which has
        // neither a type nor a position.
        Assert.InRange(report.Following, 5, 6);
        Assert.Contains($"{report.Following} more only follow", report.Describe(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARecordAModMakesUnreadableReadsAsItWasBeforeAndAModsOwnAsIfItWerentThere(bool validatedFirst)
    {
        var set = WithMod(("a.json", """
            [
              { "patch": "aidyn:trigger/0", "priority": 3 },
              { "patch": "aidyn:trigger/0", "do": "no" },
              { "patch": "aidyn:flag/1", "label": null, "lable": "typo" },
              { "id": "mm:trigger/bad", "on": 5, "do": [] },
              { "id": "mm:trigger/nulls", "on": "script.ended", "do": [null] },
              { "id": "mm:trigger/fine", "on": "script.ended", "do": [] }
            ]
            """));
        Assert.Empty(set.LoadProblems);

        // Whichever reads the records first.
        if (validatedFirst)
            set.Validate();
        for (var i = 0; i < 2; i++)
        {
            var trigger = set.Get<TriggerRecord>(Trigger);
            Assert.Equal(3, trigger.Priority);
            Assert.Single(trigger.Do);
            Assert.Null(set.TryGet<TriggerRecord>(Id("mm:trigger/bad")));
            Assert.Contains("can't be read", Assert.Throws<KeyNotFoundException>(() => set.Get<TriggerRecord>(Id("mm:trigger/bad"))).Message, StringComparison.Ordinal);
            Assert.Equal(["aidyn:trigger/0", "mm:trigger/fine"], set.All<TriggerRecord>().Select(t => t.Id.ToString()));
            // A field it doesn't know is only skipped, as any read does.
            Assert.Null(set.Get<FlagRecord>(One).Label);
            Assert.Equal([("aidyn:flag/1", "lable"), ("aidyn:trigger/0", "do"), ("mm:trigger/bad", "on"), ("mm:trigger/nulls", "do[0]")],
                set.ValidateHeld(unread: false).Problems.Select(p => (p.Record.ToString(), p.Path)));
        }
        // What's shown to be fixed is what the mod wrote.
        Assert.Equal("no", (string?)set.GetJson(Trigger)!["do"]);
        Assert.Equal("mm records/a.json:3 aidyn:trigger/0", Where(set.ValidateHeld(unread: false).Problems.Single(p => p.Record == Trigger)));
    }

    [Fact]
    public void AModThatTakesOutAFieldIsBlamedForTheRecordThatNeedsIt()
    {
        var set = WithMod(("a.json", """[{ "patch": "aidyn:flag/2", "label": "x" }, { "patch": "aidyn:trigger/0", "on": null }]"""));

        Assert.Equal("mm records/a.json:1 aidyn:trigger/0", Where(Assert.Single(set.ValidateHeld(unread: false).Problems)));
        Assert.Equal("script.ended", set.Get<TriggerRecord>(Trigger).On);
    }

    [Fact]
    public void AModThatBreaksARuleByAnotherFieldIsBlamedForIt()
    {
        // The object's cells are the base's, and the grid they're in is what the mod took.
        var set = WithMod(("a.json", """{ "patch": "aidyn:chunk/0/I08", "grid": null }"""));

        var problem = Assert.Single(set.ValidateHeld(unread: false).Problems);
        Assert.Equal(("objects[0].cells", ProblemKind.Rule), (problem.Path, problem.Kind));
        Assert.Equal("mm records/a.json:1 aidyn:chunk/0/I08", Where(problem));
    }

    [Fact]
    public void AManifestThatCantBeReadCostsItsPluginAndWhatNeedsItOnlyFollows()
    {
        Installed();
        _temp.AddRaw("broken", "{ \"id\": \"broken\",\n \"name\" }");
        _temp.Add("needs", ["aidyn", "broken"], ("a.json", """
            [{ "id": "needs:flag/a", "label": "here" }, { "patch": "broken:flag/b", "label": "x" },
             { "id": "needs:trigger/t", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "broken:flag/b" }] }]
            """));

        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);
        var report = set.Validate(unread: false);

        Assert.Equal("broken plugin.json:2", Where(Assert.Single(report.All)));
        Assert.Equal(3, report.Following);
        Assert.Equal("here", Label(set, Id("needs:flag/a")));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("""{ "name": "no ID" }""")]
    [InlineData("""{ "id": "Not An ID" }""")]
    [InlineData("""{ "id": "mm", "dependencies": "aidyn" }""")]
    [InlineData("""{ "id": "mm", "loadAfter": [null] }""")]
    public void AManifestThatIsntOneIsAProblemOfItsFolder(string manifest)
    {
        Installed();
        _temp.AddRaw("mm", manifest);

        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);

        Assert.Equal("mm plugin.json", $"{Assert.Single(set.LoadProblems).Plugin} {set.LoadProblems[0].File}");
        Assert.Equal(["aidyn"], set.Plugins.Select(p => p.Manifest.Id));
    }

    [Fact]
    public void AMissingDependencyIsAProblemAndItsModStillLoads()
    {
        Installed();
        _temp.Add("mm", ["aidyn", "gone"], ("a.json", """[{ "id": "mm:flag/a", "label": "here" }, { "patch": "gone:flag/b", "label": "x" }]"""));

        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);

        Assert.Equal("Plugin mm needs gone, which isn't installed.", Assert.Single(set.LoadProblems).Message);
        Assert.Equal("here", Label(set, Id("mm:flag/a")));
        Assert.Equal(1, set.Validate(unread: false).Following);
    }

    [Fact]
    public void ACycleIsOneProblemAndItsPluginsLoad()
    {
        Installed();
        _temp.Add("one", ["two"], ("a.json", """[{ "id": "one:flag/a" }, { "patch": "two:flag/b", "label": "x" }]"""));
        _temp.Add("two", ["one"], ("a.json", """[{ "id": "two:flag/b" }, { "patch": "one:flag/a", "label": "x" }]"""));

        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);

        Assert.Contains("in a cycle: one, two", Assert.Single(set.LoadProblems).Message, StringComparison.Ordinal);
        Assert.Equal(["aidyn", "one", "two"], set.Plugins.Select(p => p.Manifest.Id));
        Assert.Equal("x", Label(set, Id("one:flag/a")));
        // One needing two, and its patch to what two defines.
        Assert.Equal(2, set.Validate(unread: false).Following);
    }

    [Fact]
    public void AFolderNotNamedForItsIdLoadsUnlessAnotherPluginHasTheId()
    {
        Installed();
        _temp.Add("mm", ["aidyn"], ("a.json", """{ "id": "mm:flag/a", "label": "the mod" }"""));
        // "mm - copy" sorts after mm, and "a copy" before it.
        foreach (var copy in new[] { "mm - copy", "a copy" })
        {
            _temp.Add(copy, ["aidyn"], ("a.json", """{ "id": "mm:flag/a", "label": "a copy" }"""));
            _temp.AddRaw(copy, TempPlugins.Manifest("mm", "aidyn"));
        }
        _temp.AddRaw("renamed", TempPlugins.Manifest("other"));
        _temp.AddRaw("impostor", TempPlugins.Manifest("aidyn"));

        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);

        Assert.Equal(["a copy", "impostor", "mm - copy", "other"], set.LoadProblems.Select(p => p.Plugin).Order(StringComparer.Ordinal));
        Assert.Equal(["aidyn", "mm", "other"], set.Plugins.Select(p => p.Manifest.Id));
        Assert.Equal("the mod", Label(set, Id("mm:flag/a")));
    }

    [Fact]
    public void APatchToAPluginThatLoadsLaterSaysSo()
    {
        Installed();
        _temp.Add("mm", ["aidyn"], ("a.json", """{ "patch": "zz:flag/a", "label": "x" }"""));
        _temp.Add("zz", ["aidyn"], ("a.json", """{ "id": "zz:flag/a" }"""));

        Assert.Contains("zz loads after mm", Assert.Single(PluginSet.LoadInstalledWithProblems(_temp.Root).LoadProblems).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGameRefusesTheSetWithEverythingThatsWrong()
    {
        Installed();
        _temp.Add("amod", ["aidyn"], ("a.json", "{ nope"));
        _temp.Add("mm", ["aidyn", "gone"], ("a.json", """[{ "id": "mm:flg/a" }, { "patch": "aidyn:flag/1", "lable": "typo" }]"""));

        var strict = Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalledChecked(_temp.Root));
        Assert.StartsWith("4 problems in the plugins.", strict.Message, StringComparison.Ordinal);
        foreach (var part in new[] { "records/a.json:1: The file can't be read", "mm needs gone", "\"mm:flg/a\" isn't a record ID", "aidyn:flag/1 lable" })
            Assert.Contains(part, strict.Message, StringComparison.Ordinal);
        // Loading alone refuses what it finds too, and says it all.
        var loading = Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalled(_temp.Root));
        Assert.StartsWith("3 problems in the plugins.", loading.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[{ nope", "base.json")]
    [InlineData("""[{ "id": "aidyn:flg/1" }]""", "base.json")]
    [InlineData("""[{ "id": "aidyn:flag/1" }, { "id": "aidyn:flag/1" }]""", "aidyn:flag/1")]
    public void TheBasePluginsOwnFaultsStillThrow(string json, string message)
    {
        Installed();
        File.WriteAllText(Path.Combine(_temp.Root, BasePlugin.Folder, "records", "base.json"), json);

        Assert.Contains(message, Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalledWithProblems(_temp.Root)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileWithAByteOrderMarkReads()
    {
        var set = WithMod(("a.json", "\uFEFF{ \"id\": \"mm:flag/a\", \"label\": \"marked\" }"));

        Assert.Empty(set.LoadProblems);
        Assert.Equal("marked", Label(set, Id("mm:flag/a")));
    }

    [Fact]
    public void ARecordsSourcesAreTheObjectsThatWriteIt()
    {
        var set = WithMod(("a.json", """
            [
              { "id": "mm:flag/a", "label": "x" },
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "text": "Goodbye." }] }
            ]
            """), ("more/b.json", """{ "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "setup": { "$append": [] } }] }"""),
            ("more/c.json", """{ "patch": "mm:flag/a", "label": "y" }"""));

        Assert.Equal([("records/a.json", (int?)1, true), ("records/more/b.json", null, true)], set.Sources(TheScript).Select(s => (s.File, s.Index, s.IsPatch)));
        Assert.Equal([("records/a.json", (int?)0, false), ("records/more/c.json", null, true)], set.Sources(Id("mm:flag/a")).Select(s => (s.File, s.Index, s.IsPatch)));
        Assert.Equal(["nodes[1].text"], set.Sources(TheScript)[0].Paths);
        Assert.Equal("records/a.json", set.SourceOf(TheScript, "nodes[1].text", "mm")!.File);
        Assert.Equal("records/more/b.json", set.SourceOf(TheScript, "nodes[1].setup[0]", "mm")!.File);
        Assert.True(File.Exists(set.Sources(TheScript)[1].FullPath));
        Assert.Empty(set.Sources(One));
        Assert.Null(set.SourceOf(TheScript, "mode", "aidyn"));
    }

    [Fact]
    public void AnEditorsViewsOfASetWithMistakesAreBuilt()
    {
        var set = WithMod(("a.json", """
            [
              { "id": "mm:chunk/isle", "mapSet": "aidyn:flag/1", "row": 1, "column": 1, "terrain": "aidyn:terrain/1", "objects": [] },
              { "id": "mm:chunk/other", "mapSet": "aidyn:mapset/0", "row": 2, "column": 2, "terrain": 5, "objects": "no" },
              { "id": "mm:flag/f", "formula": 5, "label": 7 },
              { "patch": "aidyn:script/0x0001", "nodes": [{ "index": 1, "links": "no" }] },
              { "id": "mm:script/s", "nodes": [5, null, { "index": "mm:a" }] },
              { "patch": "aidyn:chunk/0/I08", "objects": null, "mapSet": 3 }
            ]
            """));

        Assert.False(set.Validate().IsClean);
        Assert.NotNull(PluginCatalog.Build(set).Find(Id("mm:chunk/isle")));
        _ = QuestIndex.Build(set);
        Assert.Single(set.Get<ChunkRecord>(TheChunk).Objects);
        Assert.Empty(ChunkIndex.For(set).In(Id("aidyn:flag/1")));
        Assert.Null(set.TryGet<MapSetRecord>(One));
    }

    [Fact]
    public void ASetWithoutAModLeavesOutWhatDependsOnIt()
    {
        Installed();
        _temp.Add("mm", ["aidyn"], ("a.json", """{ "id": "mm:flag/a" }"""));
        _temp.Add("needs", ["mm"]);
        _temp.Add("wants", ["needs"]);
        _temp.Add("alone", ["aidyn"]);

        var without = PluginSet.LoadInstalledWithProblems(_temp.Root).Without(["mm"]);

        Assert.Equal(["aidyn", "alone"], without.Plugins.Select(p => p.Manifest.Id));
        Assert.Empty(without.LoadProblems);
    }
}
