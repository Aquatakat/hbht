using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A session (docs/systems/editor.md#the-session) over a small base: what it shows with a mod open and without, what an edit, an undo and a save do to
/// it, and what it says while it hasn't checked everything. <see cref="ModSessionFuzzTests"/> takes one through random edits.
/// </summary>
public sealed class ModSessionTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" }, { "id": "aidyn:flag/2", "label": "two" },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "stamina": 10 },
          { "id": "aidyn:mapset/0", "label": "Overworld" },
          { "id": "aidyn:trigger/0", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] }
        ]
        """;

    private const string Chunk = """
        { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
          { "type": "savePoint", "index": 1, "position": [5, 0, 5], "radius": 1 }
        ] }
        """;

    private static readonly RecordId Flames = Id("aidyn:spell/0x0303"), TheChunk = Id("aidyn:chunk/0/I08"), Met = Id("mm:flag/met");

    public ModSessionTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records), ("chunks/0/I08.json", Chunk));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    private ModSession New(params string[] needs) => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn", .. needs]));

    /// <summary>The session's plugins, catalog and problems are what saving the mod and loading it all from nothing would give.</summary>
    private void Holds(ModSession session)
    {
        var saved = SessionProof.Saved(session.Mod!, Path.Combine(_temp.Root, "saved"));
        SessionProof.Same(saved, session.Plugins);
        SessionProof.Same(PluginCatalog.Build(saved), session.Catalog);
        SessionProof.Same(saved.Validate(), session.Check);
    }

    private static string Refused(Action action) => Assert.Throws<ModEditException>(action).Message;

    // ---- What's open -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AModIsMadeEditedUndoneSavedAndOpenedAgain()
    {
        var session = New();
        Assert.True(session.HasUnsaved);
        Assert.False(Directory.Exists(Path.Combine(_temp.Root, "mm")));
        Assert.True(await session.CatchUpAsync());

        // A new record, and a trigger of the mod's on it, are there unsaved.
        session.Create(Met);
        session.SetJson(Met, """{ "id": "mm:flag/met", "label": "Met someone" }""");
        session.SetJson(Id("mm:trigger/meet"), """{ "id": "mm:trigger/meet", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "mm:flag/met" }] }""");
        var change = session.SetJson(Flames, """{ "id": "aidyn:spell/0x0303", "name": "Flames", "stamina": 7 }""");
        Assert.Equal([Flames], change.Records);
        Assert.Equal("Change Flames (aidyn:spell/0x0303)", change.What);
        Assert.Equal("Met someone", session.Plugins.Get<FlagRecord>(Met).Label);
        Assert.Equal("Met someone", session.Catalog.Find(Met)!.Summary);
        Assert.Equal(7, (int?)session.Plugins.GetJson(Flames)!["stamina"]);
        Assert.Equal(["mm"], session.Plugins.Patchers(Flames));
        Assert.Contains(session.Catalog.ReferencesTo(Met), r => r.From == Id("mm:trigger/meet"));
        Holds(session);
        Assert.False(Directory.Exists(Path.Combine(_temp.Root, "mm")));

        // The atlas comes behind.
        Assert.Empty(session.Quests!.UsesOf(Met));
        Assert.True(await session.CatchUpAsync());
        Assert.Contains(session.Quests!.UsesOf(Met), u => u.By == Id("mm:trigger/meet"));

        Assert.Equal("Change Flames (aidyn:spell/0x0303)", session.Mod!.Undoable);
        Assert.Equal([Flames], session.Undo()!.Records);
        Assert.Equal(10, (int?)session.Plugins.GetJson(Flames)!["stamina"]);
        Holds(session);
        Assert.Equal([Id("mm:trigger/meet")], session.Undo()!.Records);
        Assert.Null(session.Catalog.Find(Id("mm:trigger/meet")));
        Holds(session);
        Assert.Equal([Id("mm:trigger/meet")], session.Redo()!.Records);
        session.Redo();
        Assert.Null(session.Redo());
        Holds(session);

        Assert.Equal(["plugin.json", "records/flags.json", "records/spells.json", "records/triggers.json"], session.Save());
        Assert.False(session.HasUnsaved);
        var again = ModSession.Open(_temp.Root, "mm");
        SessionProof.Same(session.Plugins, again.Plugins);
        SessionProof.Same(session.Catalog, again.Catalog);
        Assert.False(again.HasUnsaved);
        Assert.Equal(["mm"], ModSession.ModsIn(_temp.Root).Select(m => m.Id));
    }

    [Fact]
    public void OnlyWhatTheModNeedsIsOpenWithIt()
    {
        _temp.Add("under", ["aidyn"], ("a.json", """[{ "id": "under:flag/a" }, { "patch": "aidyn:flag/1", "label": "uno" }]"""));
        _temp.Add("needed", ["aidyn", "under"], ("a.json", """{ "id": "needed:flag/a" }"""));
        _temp.Add("other", ["aidyn"], ("a.json", """[{ "id": "other:flag/a" }, { "patch": "aidyn:flag/1", "label": "eins" }]"""));

        var all = ModSession.Browse(_temp.Root);
        Assert.Null(all.Mod);
        Assert.Equal(["aidyn", "other", "under", "needed"], all.Plugins.Plugins.Select(p => p.Manifest.Id));
        Assert.Throws<InvalidOperationException>(() => all.Edit("x", _ => { }));

        var session = New("needed");
        Assert.Equal(["aidyn", "under", "needed", "mm"], session.Plugins.Plugins.Select(p => p.Manifest.Id));
        Assert.Equal("uno", session.Plugins.Get<FlagRecord>(Flag(1)).Label);
        Assert.Null(session.Catalog.Find(Id("other:flag/a")));
        Holds(session);

        // Needing another puts everything over other plugins.
        var change = session.Edit("Need other", m => m.SetManifest(m.Manifest with { Dependencies = ["aidyn", "other"] }));
        Assert.True(change.Everything);
        Assert.Equal("eins", session.Plugins.Get<FlagRecord>(Flag(1)).Label);
        Holds(session);
        Assert.True(session.Undo()!.Everything);
        Assert.NotNull(session.Catalog.Find(Id("needed:flag/a")));
        Holds(session);
    }

    /// <summary>A file saved in Windows' old encoding, there as the mod is opened or arriving while it's open, is a problem to put right, and the rest of the mod goes on.</summary>
    [Fact]
    public void AFileThatIsntUtf8IsAProblemRatherThanTheEnd()
    {
        _temp.Add("mm", ["aidyn"], ("a.json", """{ "id": "mm:flag/met" }"""));
        var cafe = Path.Combine(_temp.Root, "mm", "records", "cafe.json");
        File.WriteAllBytes(cafe, System.Text.Encoding.Latin1.GetBytes("{ \"id\": \"mm:flag/cafe\",\n\"label\": \"caf\u00E9\" }"));
        Assert.Equal("mm records/cafe.json:2", Problem(ModSession.Browse(_temp.Root)));
        var session = ModSession.Open(_temp.Root, "mm");
        Assert.Equal("mm records/cafe.json:2", Problem(session));
        Holds(session);

        // Put right, and then wrong again while it's open.
        var bad = File.ReadAllBytes(cafe);
        File.WriteAllText(cafe, "{ \"id\": \"mm:flag/cafe\",\n\"label\": \"caf\u00E9\" }");
        Assert.Empty(session.Refresh());
        Assert.Equal("caf\u00E9", session.Plugins.Get<FlagRecord>(Id("mm:flag/cafe")).Label);
        File.WriteAllBytes(cafe, bad);
        Assert.Empty(session.Refresh());
        Assert.Equal("mm records/cafe.json:2", Problem(session));
        session.Edit("Label", m => m.Change(Met, r => r["label"] = "Met"));
        Assert.Equal("Met", session.Plugins.Get<FlagRecord>(Met).Label);
        Assert.Contains("save the file as UTF-8", Refused(() => session.Create(Id("mm:flag/cafe"))), StringComparison.Ordinal);
        Holds(session);
        session.Save();
        Assert.Equal(bad, File.ReadAllBytes(cafe));

        static string Problem(ModSession session) => Assert.Single(session.Plugins.LoadProblems) is var p ? $"{p.Plugin} {p.Where}" : "";
    }

    /// <summary>A step that the plugins can't be brought up to, here as the base game's own file is broken meanwhile, isn't taken: neither the mod, nor what can be undone, nor what's shown changes.</summary>
    [Fact]
    public void AStepThatCantBeFollowedIsntTaken()
    {
        _temp.Add("dep", ["aidyn"], ("a.json", """{ "id": "dep:flag/a" }"""));
        var session = New();
        session.Create(Met);
        session.Save();
        session.Edit("Label", m => m.Change(Met, r => r["label"] = "Met"));
        session.Undo();

        void Need() => session.Edit("Need dep", m => m.SetManifest(m.Manifest with { Dependencies = ["aidyn", "dep"] }));
        FailsWhole(Need);
        Need();
        FailsWhole(() => session.Undo());
        Assert.True(session.Undo()!.Everything);
        FailsWhole(() => session.Redo());
        Assert.True(session.Redo()!.Everything);
        session.Undo();
        session.Save();

        // Nor is what's read from the disk, which is there to be read again.
        var details = Path.Combine(_temp.Root, "mm", "plugin.json");
        File.WriteAllText(details, TempPlugins.Manifest("mm", "aidyn", "dep"));
        FailsWhole(() => session.Refresh());
        Assert.Empty(session.Refresh());
        Assert.NotNull(session.Catalog.Find(Id("dep:flag/a")));
        Assert.False(session.HasUnsaved);
        // A file with edits, settled for the disk's.
        session.Edit("Name", m => m.SetManifest(m.Manifest with { Name = "Ours" }));
        File.WriteAllText(details, TempPlugins.Manifest("mm", "aidyn"));
        var both = session.Refresh();
        Assert.Equal(["plugin.json"], both);
        FailsWhole(() => session.Settle(both, keepEdits: false));
        session.Settle(both, keepEdits: false);
        Assert.Null(session.Catalog.Find(Id("dep:flag/a")));
        Holds(session);

        void FailsWhole(Action step)
        {
            var file = Path.Combine(_temp.Root, BasePlugin.Folder, "records", "base.json");
            var was = File.ReadAllText(file);
            var mod = session.Mod!;
            var (files, plugins, catalog, check) = (mod.Snapshot().Files!, session.Plugins, session.Catalog, session.Check);
            var steps = (mod.Undoable, mod.Redoable, mod.Manifest.Name, string.Join(' ', mod.Unsaved));
            var told = 0;
            void Tell(SessionChange change) => told++;
            session.Changed += Tell;
            File.WriteAllText(file, "[");
            try
            {
                Assert.Throws<InvalidDataException>(step);
            }
            finally
            {
                File.WriteAllText(file, was);
                session.Changed -= Tell;
            }
            Assert.Equal(0, told);
            Assert.Equal(steps, (mod.Undoable, mod.Redoable, mod.Manifest.Name, string.Join(' ', mod.Unsaved)));
            var now = mod.Snapshot().Files!;
            Assert.True(files.Count == now.Count && files.All(f => now[f.Key].AsSpan().SequenceEqual(f.Value)));
            Assert.Same(plugins, session.Plugins);
            Assert.Same(catalog, session.Catalog);
            Assert.Same(check, session.Check);
        }
    }

    /// <summary>What's found is asked for while other threads go on checking, and "none left" is never said beside a report from before the last was found.</summary>
    [Fact]
    public async Task AMistakeIsntMissedWhileTheRestIsChecked()
    {
        var flags = Enumerable.Range(100, 300).Select(n => $$"""{ "id": "aidyn:flag/{{n}}" }""");
        File.WriteAllText(Path.Combine(_temp.Root, BasePlugin.Folder, "records", "more.json"), $"[{string.Join(',', flags)}, {{ \"id\": \"aidyn:flag/999\", \"typo\": 1 }}]");
        var set = PluginSet.LoadInstalledWithProblems(_temp.Root);
        var problems = set.Validate().Count;
        for (var round = 0; round < 300; round++)
        {
            var checks = new PluginSet.SetChecks(set);
            var rest = Task.Run(() => checks.CheckRest(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            SessionCheck sofar;
            do
                sofar = SessionCheck.Of(checks);
            while (!sofar.IsWhole);
            Assert.Equal(problems, sofar.Report.Count);
            await rest;
        }
    }

    [Fact]
    public void WhatANeededPluginHasWrongIsSaidOfIt()
    {
        _temp.Add("broken", ["aidyn"], ("a.json", "{ \"id\": \"broken:flag/a\" "));
        Assert.Equal("broken", Assert.Single(New("broken").Check.Report.Load).Plugin);

        _temp.Add("mm", ["aidyn", "gone"]);
        _temp.AddRaw("gone", "{ not json");
        var problem = Assert.Single(ModSession.Open(_temp.Root, "mm").Check.Report.Load);
        Assert.Equal("gone", problem.Plugin);
        Assert.Contains("can't be loaded", problem.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("The Hermit's Isle", "the_hermits_isle")]
    [InlineData("  Zoë's  Quest: 2! ", "zoes_quest_2")]
    [InlineData("__", "")]
    [InlineData("冒険", "")]
    public void AnIdIsMadeFromAName(string name, string id) => Assert.Equal(id, ModSession.IdFor(name));

    // ---- Problems --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AModIsntCalledCleanBeforeEverythingIsChecked()
    {
        var session = New();
        Assert.Equal("Not checked yet", session.Check.ToString());
        Assert.False(session.Check.IsClean);
        await session.CatchUpAsync();
        // The base has its own here, as its records name terrain it lacks.
        Assert.True(session.Check.IsWhole);
        Holds(session);
    }

    [Fact]
    public async Task TakingOutARecordFindsWhatNamesIt()
    {
        var session = New();
        session.Create(Met);
        session.Edit("Trigger", m => m.Change(Id("aidyn:trigger/0"), t => t["do"]![0]!["flag"] = "mm:flag/met"));
        await session.CatchUpAsync();
        var before = session.Check.Report.Count;

        session.Remove(Met);
        Assert.True(session.Check.IsWhole);
        Assert.Equal(before + 1, session.Check.Report.Count);
        var problem = Assert.Single(session.Check.Report.Problems, p => p.Record == Id("aidyn:trigger/0"));
        Assert.Equal((ProblemKind.Dangling, "mm", "records/triggers.json:2"), (problem.Kind, problem.Plugin, problem.Where));
        Holds(session);

        session.Undo();
        Assert.Equal(before, session.Check.Report.Count);
        Holds(session);
    }

    [Fact]
    public async Task AMapObjectTakenOutOfABaseChunkIsMissedWhereItsNamed()
    {
        var session = New();
        var other = Id("mm:chunk/isle");
        session.SetJson(other, """
            { "id": "mm:chunk/isle", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1", "objects": [
              { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1, "link": "aidyn:mapobject/0/I08/1" }
            ] }
            """);
        await session.CatchUpAsync();
        Assert.DoesNotContain(session.Check.Report.Problems, p => p.Path.Contains("link", StringComparison.Ordinal));
        session.Edit("Take it out", m => m.Change(TheChunk, c => ((JsonArray)c["objects"]!).RemoveAt(1)));
        Assert.Contains(session.Check.Report.Problems, p => p.Record == other && p.Path.Contains("link", StringComparison.Ordinal));
        Holds(session);
    }

    [Fact]
    public async Task ALuaFileIsCompiledAsItsEdited()
    {
        var session = New();
        session.SetJson(Id("mm:trigger/kill"), """{ "id": "mm:trigger/kill", "on": "script.ended", "do": [{ "op": "lua", "file": "mm:a.lua", "handler": "go" }] }""");
        await session.CatchUpAsync();
        string? Problem() => session.Check.Report.Problems.SingleOrDefault(p => p.Record == Id("mm:trigger/kill"))?.Message;
        Assert.Contains("isn't there", Problem(), StringComparison.Ordinal);
        session.Edit("Write it", m => m.SetLua("a.lua", "function go( end"));
        Assert.Contains("mm/lua/a.lua", Problem(), StringComparison.Ordinal);
        Holds(session);
        session.Edit("Mend it", m => m.SetLua("a.lua", "function go() end"));
        Assert.Null(Problem());
        Holds(session);
    }

    [Fact]
    public void AnEditMadeWhileItCatchesUpIsCaughtUpWithNext() => OneThread.Run(async () =>
    {
        var session = New();
        var heard = new List<SessionEvent>();
        session.Changed += c => heard.Add(c.Event);
        var first = session.CatchUpAsync();
        session.Create(Met);
        await first;
        Assert.True(await session.CatchUpAsync());
        Assert.True(session.Check.IsWhole);
        Assert.Contains(SessionEvent.Edited, heard);
        Assert.Equal(SessionEvent.CaughtUp, heard[^1]);
        Holds(session);
    });

    /// <summary>One thread that what's awaited goes on on, as the editor's main one is: a session is one thread's.</summary>
    private sealed class OneThread : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Do, object? With)> _left = [];

        public override void Post(SendOrPostCallback d, object? state) => _left.Add((d, state));

        public static void Run(Func<Task> work)
        {
            var (was, thread) = (Current, new OneThread());
            SetSynchronizationContext(thread);
            try
            {
                var done = work();
                done.ContinueWith(_ => thread._left.CompleteAdding(), TaskScheduler.Default);
                foreach (var (act, with) in thread._left.GetConsumingEnumerable())
                    act(with);
                done.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(was);
            }
        }
    }

    // ---- JSON by hand ----------------------------------------------------------------------------------------------------

    [Fact]
    public void JsonThatCantBeAppliedIsRefusedAndChangesNothing()
    {
        var session = New();
        Assert.StartsWith("Line 2:", Refused(() => session.SetJson(Flames, "{\n  \"stamina\": }")), StringComparison.Ordinal);
        Assert.Contains("one object", Refused(() => session.SetJson(Flames, "[]")), StringComparison.Ordinal);
        Assert.Contains("Comments", Refused(() => session.SetJson(Flames, "{ \"stamina\": 7 // half\n}")), StringComparison.Ordinal);
        Assert.Contains("stamina", Refused(() => session.SetJson(Flames, """{ "stamina": 7, "stamina": 8 }""")), StringComparison.Ordinal);
        Assert.Contains("not aidyn:spell/0x0303", Refused(() => session.SetJson(Flames, """{ "id": "aidyn:spell/0x0304" }""")), StringComparison.Ordinal);
        Assert.StartsWith("Line 2:", Refused(() => session.SetJson(Flames, "{\n  \"name\": \"\\uD83D!\" }")), StringComparison.Ordinal);
        Refused(() => session.SetJson(Id("other:flag/a"), "{}"));
        Assert.Null(session.Mod!.Undoable);
        Assert.Equal(10, (int?)session.Plugins.GetJson(Flames)!["stamina"]);

        // What reads as nothing the game can use is applied, and said.
        session.SetJson(Flames, """{ "name": "Flames", "stamna": 7 }""");
        Assert.Contains(session.Check.Report.Problems, p => p.Record == Flames && p.Message.Contains("stamna", StringComparison.Ordinal));
        Holds(session);
    }

    [Fact]
    public void AMapObjectIsChangedInItsChunk()
    {
        var session = New();
        var spot = Id("aidyn:mapobject/0/I08/1");
        var json = session.GetJson(spot)!;
        json["radius"] = 3;
        Assert.Equal([TheChunk], session.SetJson(spot, json.ToJsonString()).Records);
        Assert.Equal("""{"patch":"aidyn:chunk/0/I08","objects":[{"index":1,"radius":3}]}""",
            JsonNode.Parse(session.Mod!.Snapshot().Files!["records/chunks/0/I08.json"])!.ToJsonString());
        json["index"] = 2;
        Assert.Contains("index", Refused(() => session.SetJson(spot, json.ToJsonString())), StringComparison.Ordinal);
        Assert.Contains("no aidyn:mapobject/0/I08/9", Refused(() => session.SetJson(Id("aidyn:mapobject/0/I08/9"), json.ToJsonString())), StringComparison.Ordinal);
        Assert.Null(session.GetText(Id("aidyn:mapobject/0/I08/9")));
        Holds(session);
    }

    [Fact]
    public void ACopyNamesItsElementsForTheMod()
    {
        _temp.Add("under", ["aidyn"], ("a.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "savePoint", "index": "under:spot", "position": [0, 0, 0], "radius": 1 }] }"""));
        var session = New("under");
        session.Create(Id("mm:chunk/copy"), TheChunk);
        Assert.Equal(["0", "1", "mm:spot"], ((JsonArray)session.GetJson(Id("mm:chunk/copy"))!["objects"]!).Select(o => o!["index"]!.ToString()));
        Assert.Equal("Add mm:chunk/copy", session.Mod!.Undoable);
        Refused(() => session.Create(Id("mm:chunk/copy")));
        Refused(() => session.Create(Id("aidyn:flag/77")));
        Refused(() => session.Create(Id("mm:flag/a"), TheChunk));
        Holds(session);
    }

    // ---- The disk --------------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatsChangedOnDiskIsReadOrSettled()
    {
        var session = New();
        session.Create(Met);
        session.Save();
        var heard = 0;
        session.Changed += _ => heard++;
        Assert.Empty(session.Refresh());
        Assert.Equal(0, heard);

        var flags = Path.Combine(_temp.Root, "mm", "records", "flags.json");
        File.WriteAllText(flags, """[{ "id": "mm:flag/met", "label": "by hand" }]""");
        Assert.Empty(session.Refresh());
        Assert.Equal(1, heard);
        Assert.Equal("by hand", session.Plugins.Get<FlagRecord>(Met).Label);
        Holds(session);
        // It's a step as any other is, and the one before it is still there.
        Assert.Equal("Files changed outside: by hand", session.Mod!.Undoable);
        session.Undo();
        Assert.Equal((null, true, "Add mm:flag/met"), (session.Plugins.Get<FlagRecord>(Met).Label, session.HasUnsaved, session.Mod.Undoable));
        session.Redo();
        Assert.Equal(("by hand", false), (session.Plugins.Get<FlagRecord>(Met).Label, session.HasUnsaved));

        // Both ways: the edits stay, and are saved over the other's.
        session.Edit("Here", m => m.Change(Met, f => f["label"] = "here"));
        File.WriteAllText(flags, """[{ "id": "mm:flag/met", "label": "there" }]""");
        Assert.Equal(["records/flags.json"], session.Refresh());
        Refused(() => session.Save());
        session.Settle(["records/flags.json"], keepEdits: true);
        Assert.Equal("here", session.Plugins.Get<FlagRecord>(Met).Label);
        Assert.Equal("Here", session.Mod.Undoable);
        session.Save();
        Assert.Contains("here", File.ReadAllText(flags), StringComparison.Ordinal);

        // Or go, for the other's.
        session.Edit("Here", m => m.Change(Met, f => f["label"] = "here again"));
        File.WriteAllText(flags, """[{ "id": "mm:flag/met", "label": "there" }]""");
        session.Settle(session.Refresh(), keepEdits: false);
        Assert.Equal("there", session.Plugins.Get<FlagRecord>(Met).Label);
        Assert.False(session.HasUnsaved);
        Holds(session);
        session.Undo();
        Assert.Equal("here again", session.Plugins.Get<FlagRecord>(Met).Label);
        Holds(session);
    }

    [Fact]
    public void WhatChangedOutsideIsNamedForWhatItCameTo()
    {
        var session = New();
        session.Save();
        var records = Directory.CreateDirectory(Path.Combine(_temp.Root, "mm", "records")).FullName;
        File.WriteAllText(Path.Combine(records, "all.json"), """
            [{ "id": "mm:flag/a" }, { "id": "mm:flag/b" }, { "patch": "aidyn:spell/0x0303", "stamina": 8 }]
            """);
        session.Refresh();
        Assert.Equal("Files changed outside: 2 flags, Flames", session.Mod!.Undoable);
        // A comment changes no record.
        File.AppendAllText(Path.Combine(records, "all.json"), "// Mine.\n");
        session.Refresh();
        Assert.Equal("Files changed outside: records/all.json", session.Mod.Undoable);
        // What was there before is called what it was.
        File.Delete(Path.Combine(records, "all.json"));
        Directory.CreateDirectory(Path.Combine(_temp.Root, "mm", "lua"));
        File.WriteAllText(Path.Combine(_temp.Root, "mm", "lua", "a.lua"), "function f() end");
        session.Refresh();
        Assert.Equal("Files changed outside: 2 flags taken out, a.lua, Flames", session.Mod.Undoable);
        Assert.False(session.Plugins.Contains(Id("mm:flag/a")));
        while (session.Undo() is not null)
        {
        }
        Assert.Empty(session.Changes);
        Holds(session);
    }

    /// <summary>A folder renamed, or another branch being checked out, isn't the mod emptied.</summary>
    [Fact]
    public void AFolderThatGoesTakesNothingWithIt()
    {
        var session = New();
        session.Create(Met);
        session.Save();
        var (folder, away) = (Path.Combine(_temp.Root, "mm"), Path.Combine(_temp.Root, "elsewhere"));
        Directory.Move(folder, away);
        Assert.Contains("has gone", Refused(() => session.Refresh()), StringComparison.Ordinal);
        session.Edit("Here", m => m.Change(Met, f => f["label"] = "here"));
        Assert.Contains("has gone", Refused(() => session.Save()), StringComparison.Ordinal);
        Assert.False(Directory.Exists(folder));
        Assert.True(session.Plugins.Contains(Met));
        Directory.Move(away, folder);
        Assert.Empty(session.Refresh());
        session.Save();

        // One file that can't be read doesn't keep the rest from being.
        File.WriteAllText(Path.Combine(folder, "plugin.json"), "{ \"id\": \"mm\", ");
        File.WriteAllText(Path.Combine(folder, "records", "more.json"), """{ "id": "mm:flag/more" }""");
        Assert.Contains("plugin.json", Refused(() => session.Refresh()), StringComparison.Ordinal);
        Assert.True(session.Plugins.Contains(Id("mm:flag/more")));
        Assert.Equal("mm", session.Mod!.Id);
        Holds(session);
    }

    [Fact]
    public void ARecordTheEditsLeaveAloneIsTheSameObject()
    {
        var session = New();
        session.Create(Met);
        var (flames, met) = (session.Plugins.Get<SpellRecord>(Flames), session.Plugins.Get<FlagRecord>(Met));
        session.Edit("Another", m => m.Change(Flag(1), f => f["label"] = "uno"));
        Assert.Same(flames, session.Plugins.Get<SpellRecord>(Flames));
        Assert.Same(met, session.Plugins.Get<FlagRecord>(Met));
    }
}
