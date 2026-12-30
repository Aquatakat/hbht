using System.Text;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Plugins.Tests;

/// <summary>Renaming what a mod has (docs/systems/mod-writer.md#renaming): what follows, byte for byte, what's refused, what goes together and what's said to be left behind.</summary>
public sealed class RecordRenameTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private const string Base = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:skill/0", "name": "Sword" },
          { "id": "aidyn:mapset/0", "label": "Overworld" }
        ]
        """;

    private const string Chunk = """
        { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 }
        ] }
        """;

    // Written by hand: comments, its own spacing, a comma after the last.
    private const string Flags = """
        // The mod's flags.
        [
            { "id": "mm:flag/met",   "label": "mm:flag/met is for Maren" }, // mm:flag/met is set as they meet
            { "id": "mm:flag/met_again", "label": "Met again" }, /* and again */
        ]
        """;

    private const string Quest = """
        [
          { "id": "mm:trigger/meet", "on": "script.ended",
            "if": { "op": "flag.test", "flag": "mm:flag/met_again" }, // not this one
            "do": [ {"op":"flag.set","flag":"mm:flag/met"},
              { "op": "lua", "file": "mm:met.lua", "handler": "go", "reads": ["mm:flag/met"], "args": { "which": "mm:flag/met", "say": "not mm:flag/met alone" } } ] }
        ]
        """;

    private const string Lua = "-- Sets mm:flag/met.\r\nfunction go(e)\r\n  flags.set('mm:flag/met'); flags.set(\"mm:flag/met_again\")\r\n  return \"notmm:flag/met\"\r\nend\r\n";

    private string Root => Path.Combine(_temp.Root, "plugins");

    private string Mod => Path.Combine(Root, "mm");

    private void Write(string file, string text) => Write(file, Encoding.UTF8.GetBytes(text));

    private void Write(string file, byte[] content)
    {
        var path = Path.Combine(_temp.Root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    private void Plugin(string id, params string[] needs) => Write($"plugins/{id}/plugin.json", TempPlugins.Manifest(id, needs));

    public RecordRenameTests()
    {
        Write($"plugins/{BasePlugin.Folder}/plugin.json", TempPlugins.Manifest("aidyn"));
        Write($"plugins/{BasePlugin.Folder}/records/base.json", Base);
        Write($"plugins/{BasePlugin.Folder}/records/chunks/0/I08.json", Chunk);
        Plugin("mm", "aidyn");
        Write("plugins/mm/records/flags.json", Flags);
        Write("plugins/mm/records/quest.json", Quest);
        Write("plugins/mm/lua/met.lua", Lua);
    }

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private ModSession Open() => ModSession.Open(Root, "mm");

    private static Dictionary<string, string> Bytes(ModSession session)
    {
        var snapshot = session.Mod!.Snapshot();
        return snapshot.Files!.ToDictionary(f => f.Key, f => Encoding.Latin1.GetString(f.Value)).Concat(snapshot.Assets!.ToDictionary(a => a.Key, a => a.Value.Hash)).ToDictionary();
    }

    private static string Text(ModSession session, string file) => Encoding.UTF8.GetString(session.Mod!.Snapshot().Files![file]);

    private static string WhyNot(ModSession session, string id, string typed) => new RecordRename(session, Id(id)).Called(typed).WhyNot!;

    /// <summary>A rename, which undone and done again gives every byte back, and back by its old name too.</summary>
    private RenameDone Rename(ModSession session, string id, string typed)
    {
        var was = Bytes(session);
        var changes = new List<SessionChange>();
        session.Changed += changes.Add;
        var done = new RecordRename(session, Id(id)).Do(typed);
        var now = Bytes(session);
        Assert.Equal(done.Now, Assert.Single(changes).Renamed!.For(Id(id)));
        session.Undo();
        Assert.Equal(was, Bytes(session));
        Assert.Equal(Id(id), changes[^1].Renamed!.For(done.Now));
        session.Redo();
        Assert.Equal(done.Now, changes[^1].Renamed!.For(Id(id)));
        new RecordRename(session, done.Now).Do(Id(id).ToString());
        foreach (var (file, text) in Bytes(session))
            Assert.Equal(was[file], text);
        Assert.Equal(was.Count, Bytes(session).Count);
        session.Undo();
        Assert.Equal(now, Bytes(session));
        session.Changed -= changes.Add;
        SessionProof.Same(SessionProof.Saved(session.Mod!, Path.Combine(_temp.Root, $"saved-{Guid.NewGuid():N}")), session.Plugins);
        return done;
    }

    // ---- What follows ----------------------------------------------------------------------------------------------------

    [Fact]
    public void EverythingThatNamesItFollowsAndNothingElseChanges()
    {
        var session = Open();
        var done = Rename(session, "mm:flag/met", "Seen Her");
        Assert.Equal(Id("mm:flag/seen_her"), done.Now);
        // What's in words and in comments stays, and is said to.
        Assert.Equal(Flags.Replace("\"id\": \"mm:flag/met\"", "\"id\": \"mm:flag/seen_her\"", StringComparison.Ordinal), Text(session, "records/flags.json"));
        Assert.Equal(Quest.Replace("\"mm:flag/met\"", "\"mm:flag/seen_her\"", StringComparison.Ordinal), Text(session, "records/quest.json"));
        Assert.Equal(Lua.Replace("mm:flag/met.", "mm:flag/seen_her.", StringComparison.Ordinal).Replace("'mm:flag/met'", "'mm:flag/seen_her'", StringComparison.Ordinal), Text(session, "lua/met.lua"));
        Assert.Equal((1, 1), (done.Facts.Records, done.Facts.LuaFiles));
        Assert.Equal("The old ID stays in comments or texts: records/flags.json:3, records/quest.json:5.", Assert.Single(done.Facts.LeftBehind));
        Assert.Equal("Rename mm:flag/met to seen_her", session.Mod!.Undoable);
    }

    [Fact]
    public void AMapsKeysFollowWhereTheyAre()
    {
        Write("plugins/mm/records/people.json", """
            [
              { "id": "mm:skill/juggling", "name": "Juggling" },
              { "id": "mm:entity/bo", "name": "Bo", "sheet": { "skills": { "aidyn:skill/0": 2, "mm:skill/juggling": 3 /* he's good */, "mm:skill/x": 1 } } },
              { "patch": "aidyn:skill/0", "name": "Blade" }
            ]
            """);
        var session = Open();
        var was = Text(session, "records/people.json");
        Rename(session, "mm:skill/juggling", "mm:skill/tricks");
        Assert.Equal(was.Replace("mm:skill/juggling", "mm:skill/tricks", StringComparison.Ordinal), Text(session, "records/people.json"));
        // One list can't have two by one name.
        Assert.Contains("can't become one", Assert.Throws<ModEditException>(() => new RecordRename(session, Id("mm:skill/tricks")).Do("x")).Message, StringComparison.Ordinal);
        Assert.Equal(was.Replace("mm:skill/juggling", "mm:skill/tricks", StringComparison.Ordinal), Text(session, "records/people.json"));
    }

    [Fact]
    public void AFileNamedForItsRecordAloneGoesByTheNewName()
    {
        const string Talk = """
            // Maren's talk.
            { "id": "mm:script/maren", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "Line", "text": "Hello." } ] }
            """;
        Write("plugins/mm/records/scripts/maren.json", Talk);
        Write("plugins/mm/records/hermit-talk.json", Talk.Replace("maren", "hermit", StringComparison.Ordinal));
        Write("plugins/mm/records/scripts/taken.json", "[]");
        var session = Open();
        Rename(session, "mm:script/maren", "maren_first");
        Assert.Contains("records/scripts/maren_first.json", session.Mod!.Files);
        Assert.DoesNotContain("records/scripts/maren.json", session.Mod.Files);
        // One its author named keeps its name, and so does one where another file has the new one's.
        Rename(session, "mm:script/hermit", "sage");
        Assert.Contains("records/hermit-talk.json", session.Mod.Files);
        Rename(session, "mm:script/maren_first", "taken");
        Assert.Contains("records/scripts/maren_first.json", session.Mod.Files);
        Assert.Contains("mm:script/taken", Text(session, "records/scripts/maren_first.json"), StringComparison.Ordinal);
    }

    [Fact]
    public void AnObjectOfAChunkIsRenamedWithWhatNamesIt()
    {
        var session = Open();
        var chunk = new RecordForm(session, Id("aidyn:chunk/0/I08"));
        var post = chunk.Rename(chunk.Add(FieldPath.Root.Field("objects"), "wanderNode"), "post");
        chunk.Add(post.Field("next"), link: Id("aidyn:mapobject/0/I08/mm:post"));
        session.Edit("Name it", mod =>
        {
            mod.Set(Id("mm:trigger/there"), JsonNode.Parse("""{ "id": "mm:trigger/there", "on": "script.ended", "do": [{ "op": "script.start", "scriptObject": "aidyn:mapobject/0/I08/mm:post" }] }""")!.AsObject());
            mod.SetLua("post.lua", "-- aidyn:mapobject/0/I08/mm:post, not aidyn:mapobject/0/I08/mm:post_2\n");
        });
        var done = Rename(session, "aidyn:mapobject/0/I08/mm:post", "Old Shrine");
        Assert.Equal(Id("aidyn:mapobject/0/I08/mm:old_shrine"), done.Now);
        Assert.Equal((2, 1), (done.Facts.Records, done.Facts.LuaFiles));
        Assert.Equal("aidyn:mapobject/0/I08/mm:old_shrine", session.Mod!.GetJson(Id("mm:trigger/there"))!["do"]![0]!["scriptObject"]!.ToString());
        Assert.Equal("-- aidyn:mapobject/0/I08/mm:old_shrine, not aidyn:mapobject/0/I08/mm:post_2\n", session.Mod.Lua("post.lua"));
        Assert.Contains("\"aidyn:mapobject/0/I08/mm:old_shrine\"", session.Mod.GetJson(Id("aidyn:chunk/0/I08"))!.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("isn't the mod's own", new RecordRename(session, Id("aidyn:mapobject/0/I08/0")).WhyNot, StringComparison.Ordinal);
    }

    /// <summary>It keeps its place among the mod's objects, in the file and in the loaded chunk.</summary>
    [Fact]
    public void TheFirstOfTwoObjectsStaysFirst()
    {
        Write("plugins/mm/records/i08.json", """
            { "patch": "aidyn:chunk/0/I08", "objects": [
              // The first.
              { "type": "savePoint", "index": "mm:a", "position": [1, 0, 1], "radius": 1 },
              // The second.
              { "type": "savePoint", "index": "mm:b", "position": [2, 0, 2], "radius": 1 }
            ] }
            """);
        var session = Open();
        var was = Text(session, "records/i08.json");
        Rename(session, "aidyn:mapobject/0/I08/mm:a", "z");
        Assert.Equal(was.Replace("mm:a", "mm:z", StringComparison.Ordinal), Text(session, "records/i08.json"));
    }

    /// <summary>The editor's own game goes on over renamed records, as the player's saves don't.</summary>
    [Fact]
    public void AGameThatGoesOnHasThemByTheirNewIds()
    {
        var ids = new NewIds(new Dictionary<RecordId, RecordId> { [Id("mm:flag/met")] = Id("mm:flag/seen") });
        var save = new SaveGame { Flags = [Id("mm:flag/met"), Id("mm:flag/met_again")] };
        Assert.Equal([Id("mm:flag/seen"), Id("mm:flag/met_again")], SaveFile.Renamed(save, ids).Flags);
        Assert.Equal(Id("mm:flag/met"), save.Flags[0]);
    }

    [Fact]
    public void AChunksObjectsGoByItsNewName()
    {
        Write("plugins/mm/records/isle.json", """
            [
              { "id": "mm:mapset/isle", "label": "Isle" },
              { "id": "mm:chunk/isle", "mapSet": "mm:mapset/isle", "row": 0, "column": 0, "terrain": "aidyn:terrain/1", "objects": [
                { "type": "wanderNode", "index": 0, "position": [1, 0, 1], "next": ["mm:mapobject/isle/1", "mm:mapobject/isle/mm:post"] },
                { "type": "wanderNode", "index": 1, "position": [2, 0, 1] }, { "type": "wanderNode", "index": "mm:post", "position": [2, 0, 1] } ] },
              { "id": "mm:chunk/isle_2", "mapSet": "mm:mapset/isle", "row": 0, "column": 1, "terrain": "aidyn:terrain/1", "objects": [
                { "type": "wanderNode", "index": 0, "position": [1, 0, 1], "next": ["mm:mapobject/isle_2/0"] } ] }
            ]
            """);
        var session = Open();
        var was = Text(session, "records/isle.json");
        Rename(session, "mm:chunk/isle", "rock");
        Assert.Equal(was.Replace("mm:chunk/isle\"", "mm:chunk/rock\"", StringComparison.Ordinal).Replace("mm:mapobject/isle/", "mm:mapobject/rock/", StringComparison.Ordinal), Text(session, "records/isle.json"));
        Rename(session, "mm:mapobject/rock/mm:post", "7");
        Assert.Contains("\"mm:mapobject/rock/mm:7\"", Text(session, "records/isle.json"), StringComparison.Ordinal);
        Rename(session, "mm:mapobject/rock/1", "9");
        Assert.Contains("\"mm:mapobject/rock/9\"", Text(session, "records/isle.json"), StringComparison.Ordinal);
    }

    [Fact]
    public void ALuaFileGoesThroughItsOwnRename()
    {
        var session = Open();
        var done = Rename(session, "mm:lua/met.lua", "quests/meeting");
        Assert.Equal((Id("mm:lua/quests/meeting.lua"), 1), (done.Now, done.Facts.Records));
        Assert.Contains("\"file\": \"mm:quests/meeting.lua\"", Text(session, "records/quest.json"), StringComparison.Ordinal);
        Write("plugins/mm/lua/other.lua", "");
        session = Open();
        Assert.Equal("There's already a other.lua.", WhyNot(session, "mm:lua/met.lua", "other"));
        Assert.Contains("can't be a Lua file's name", WhyNot(session, "mm:lua/met.lua", "a*b"), StringComparison.Ordinal);
    }

    // ---- What's refused --------------------------------------------------------------------------------------------------

    [Fact]
    public void WhatCantBeIsRefusedInWords()
    {
        Write("plugins/mm/assets/mm/image/hat.png", TestArt.Png(4, 4));
        Write("plugins/mm/assets/mm/image/Cap.png", TestArt.Png(4, 4));
        Write("plugins/mm/records/broken.json", "[ { \"id\": \"mm:flag/lost\", ");
        var session = Open();
        Assert.Equal("There's already a mm:flag/met_again.", WhyNot(session, "mm:flag/met", "Met again"));
        Assert.Equal("There's already a mm:image/cap.", WhyNot(session, "mm:image/hat", "cap"));
        Assert.Contains("has mm:flag/lost in it but can't be read", WhyNot(session, "mm:flag/met", "lost"), StringComparison.Ordinal);
        Assert.Contains("can't be read", WhyNot(session, "mm:flag/lost", "found"), StringComparison.Ordinal);
        Assert.Contains("what it's called now", WhyNot(session, "mm:flag/met", " mm:flag/met "), StringComparison.Ordinal);
        Assert.Contains("a letter or a digit", WhyNot(session, "mm:flag/met", " - "), StringComparison.Ordinal);
        Assert.Contains("begin with mm:flag/", WhyNot(session, "mm:flag/met", "mm:item/met"), StringComparison.Ordinal);
        Assert.Contains("the mod's namespace, mm", WhyNot(session, "mm:flag/met", "aidyn:flag/7"), StringComparison.Ordinal);
        Assert.Contains("Windows", WhyNot(session, "mm:image/hat", "con"), StringComparison.Ordinal);
        Assert.Contains("the base game's", WhyNot(session, "aidyn:flag/1", "x"), StringComparison.Ordinal);
        Assert.Contains("part of HBHT", WhyNot(session, "hbht:who/leader", "x"), StringComparison.Ordinal);
        Assert.Contains("has no mm:flag/none", WhyNot(session, "mm:flag/none", "x"), StringComparison.Ordinal);
        Assert.Contains("Open a mod", WhyNot(ModSession.Browse(Root), "mm:flag/met", "x"), StringComparison.Ordinal);
        Assert.Null(session.Mod!.Undoable);
        Assert.Throws<ModEditException>(() => new RecordRename(session, Id("mm:flag/met")).Do("met_again"));
        Assert.Null(session.Mod.Undoable);
        Rename(session, "mm:image/hat", "hood");
        Assert.Contains("assets/mm/image/hood.png", session.Mod.Files);
    }

    // ---- What's left behind ----------------------------------------------------------------------------------------------

    [Fact]
    public void WhatsLeftBehindIsSaidWhereItsSo()
    {
        Assert.Empty(new RecordRename(Open(), Id("mm:flag/met_again")).Facts.LeftBehind);

        Plugin("dusk", "aidyn", "mm");
        Write("plugins/dusk/records/a.json", """[{ "id": "dusk:trigger/t", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "mm:flag/met" }] }]""");
        Plugin("moor", "aidyn");
        Write("plugins/moor/lua/a.lua", "-- mm:flag/met_again\n");
        Write("plugins/mm/lua/parts.lua", """
            local which = "mm:flag/" .. name
            local that = ("mm:flag/m%s"):format(name)
            local other = "mm:item/" .. name
            local one = 'mm:flag/met' .. n
            local met = "mm:flag/me"
            """);
        Write("plugins/mm/lua/latin.lua", [.. "-- mm:flag/met "u8, 0xE9, (byte)'\n']);
        Write("plugins/mm/records/broken.json", "{ \"flag\": \"mm:flag/met\" ");
        Write("saves/a.json", """{ "format": 3, "flags": { "mm:flag/met": 1 } }""");
        Write("saves/b.json", """{ "format": 3, "flags": { "mm:flag/met_again": 1 } }""");
        var session = Open();
        Assert.Equal(["lua/latin.lua", "records/broken.json"], session.Mod!.Files.Where(f => f.Contains("latin", StringComparison.Ordinal) || f.Contains("broken", StringComparison.Ordinal)));
        var done = Rename(session, "mm:flag/met", "seen");
        Assert.Equal(
        [
            "lua/latin.lua, records/broken.json can't be read, so the old ID stays there.",
            "Lua that seems to put the ID together from parts isn't changed: lua/parts.lua:1, lua/parts.lua:2, lua/parts.lua:4.",
            "The old ID stays in comments or texts: records/flags.json:3, records/quest.json:5.",
            "Another installed mod names it and isn't changed: dusk.",
            "1 saved game has the old ID and isn't changed, so it won't find it by the new one.",
        ], done.Facts.LeftBehind);
        Assert.Contains("'mm:flag/met' .. n", Text(session, "lua/parts.lua"), StringComparison.Ordinal);
    }

    // ---- What goes together ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("scene")]
    [InlineData("actor")]
    [InlineData("emitters")]
    public void AModelThatMovesIsRenamedWhole(string by)
    {
        Write("desktop/person.glb", MovingModels.Exported("person"));
        var file = Path.Combine(_temp.Root, "desktop", "person.glb");
        var session = Open();
        BringIn.Bring(session, file, Id("mm:scene/person"));
        session.Edit("Add", mod =>
        {
            mod.Set(Id("mm:emitters/person"), JsonNode.Parse("""{ "id": "mm:emitters/person", "emitters": [] }""")!.AsObject());
            mod.Set(Id("mm:entity/bo"), JsonNode.Parse("""{ "id": "mm:entity/bo", "name": "Bo", "body": { "actor": "mm:actor/person", "radius": 1, "scale": 1, "height": 1 } }""")!.AsObject());
            mod.Set(Id("mm:actor/other"), JsonNode.Parse("""{ "id": "mm:actor/other", "scene": "mm:scene/person", "rootTransform": 0, "initialState": 0, "states": [] }""")!.AsObject());
        });
        var clips = session.Mod!.Assets.Where(a => a.Contains("/animation/", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(clips);
        var made = session.Mod.GetJson(Id("mm:actor/person"))!.ToJsonString();

        var done = Rename(session, $"mm:{by}/person", "Bo The Bold");
        Assert.Equal(3 + clips.Count, done.Renamed.Count);
        Assert.Equal(clips.Select(c => c.Replace("person_", "bo_the_bold_", StringComparison.Ordinal)), session.Mod.Assets.Where(a => a.Contains("/animation/", StringComparison.Ordinal)));
        Assert.Equal(made.Replace("person", "bo_the_bold", StringComparison.Ordinal), session.Mod.GetJson(Id("mm:actor/bo_the_bold"))!.ToJsonString());
        Assert.All(session.Plugins.LastAssetIds.Where(a => a.Type == RecordTypes.Animation), a => Assert.Equal(Id("mm:scene/bo_the_bold"), ModClip.For(session.Plugins, a)!.Scene));
        Assert.Equal("mm:actor/bo_the_bold", session.Mod.GetJson(Id("mm:entity/bo"))!["body"]!["actor"]!.ToString());

        // The same file in its place is what's there already.
        var assets = session.Mod.Assets;
        BringIn.Bring(session, file, Id("mm:scene/bo_the_bold"));
        Assert.Equal(assets, session.Mod.Assets);
        Assert.Contains("named after it", new RecordRename(session, session.Plugins.LastAssetIds.First(a => a.Type == RecordTypes.Animation)).WhyNot, StringComparison.Ordinal);

        // An actor of the same model by another name is by itself, and can't take the first's.
        Assert.Empty(new RecordRename(session, Id("mm:actor/other")).Together);
        Assert.Contains("already a mm:actor/other", WhyNot(session, "mm:scene/bo_the_bold", "other"), StringComparison.Ordinal);
    }

    [Fact]
    public void ASongIsRenamedWithItsSamples()
    {
        var module = new XmFile("test", 1, [0], 0, [[[new XmCell(49, 1, 0, 0, 0)]]], [new XmInstrument("bell", [new XmSample("bell", [.. Enumerable.Range(0, 400).Select(i => (short)(i % 100 * 300 - 15000))])])]);
        Write("desktop/song.xm", module.Write());
        var file = Path.Combine(_temp.Root, "desktop", "song.xm");
        var session = Open();
        BringIn.Bring(session, file, Id("mm:sequence/song"));
        Assert.Contains("named after it", new RecordRename(session, Id("mm:sample/song_bell")).WhyNot, StringComparison.Ordinal);
        var done = Rename(session, "mm:sequence/song", "theme");
        Assert.Equal([Id("mm:sequence/theme"), Id("mm:sample/theme_bell")], done.Renamed.Select(r => r.Now));
        var assets = session.Mod!.Assets;
        BringIn.Bring(session, file, Id("mm:sequence/theme"));
        Assert.Equal(assets, session.Mod.Assets);
        Assert.Equal("mm:sample/theme_bell", session.Plugins.Get<SequenceRecord>(Id("mm:sequence/theme")).Instruments![0].Sample.ToString());
    }

    // ---- A step with more in it ------------------------------------------------------------------------------------------

    [Fact]
    public void TwoCanTradeNamesInAStepAndAFailedOneLeavesNoTrace()
    {
        var session = Open();
        var was = Bytes(session);
        var trade = new NewIds(new Dictionary<RecordId, RecordId> { [Id("mm:flag/met")] = Id("mm:flag/met_again"), [Id("mm:flag/met_again")] = Id("mm:flag/met") });
        var change = session.Edit("Trade", mod => mod.Rename(trade));
        Assert.Equal(Id("mm:flag/met_again"), change.Renamed!.For(Id("mm:flag/met")));
        Assert.Contains("\"flag.test\", \"flag\": \"mm:flag/met\"", Text(session, "records/quest.json"), StringComparison.Ordinal);
        session.Undo();
        Assert.Throws<ModEditException>(() => session.Edit("Fail", mod =>
        {
            mod.Rename(trade);
            throw new ModEditException("No.");
        }));
        Assert.Equal(was, Bytes(session));
        Assert.Null(session.Edit("Label", mod => mod.Change(Id("mm:flag/met"), r => r["label"] = "x")).Renamed);

        // Renamed twice in a step, it's what it was at first that's told.
        change = session.Edit("Twice", mod =>
        {
            mod.Rename(new NewIds(new Dictionary<RecordId, RecordId> { [Id("mm:flag/met")] = Id("mm:flag/a") }));
            mod.Rename(new NewIds(new Dictionary<RecordId, RecordId> { [Id("mm:flag/a")] = Id("mm:flag/b") }));
        });
        Assert.Equal([KeyValuePair.Create(Id("mm:flag/met"), Id("mm:flag/b"))], change.Renamed!.All);
    }

    /// <summary>Records renamed at random and then back, the last first, leave every file as it was.</summary>
    [Fact]
    public void RandomRenamesThereAndBackChangeNothing()
    {
        Write("plugins/mm/records/scripts/met.json", """{ "id": "mm:script/met", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "Line", "text": "mm:flag/met", "effect": { "op": "flag.set", "flag": "mm:flag/met" } } ] }""");
        var session = Open();
        var was = Bytes(session);
        for (var seed = 0; seed < 12; seed++)
        {
            var random = new Random(seed);
            var done = new Stack<(RecordId Was, RecordId Now)>();
            for (var i = 0; i < 12; i++)
            {
                var own = session.Mod!.Records.Where(r => r.Namespace == "mm").ToList();
                var rename = new RecordRename(session, own[random.Next(own.Count)]);
                var typed = $"{new[] { "met", "met_again", "a", "a_b" }[random.Next(4)]}{new[] { "", "_1", "x" }[random.Next(3)]}";
                if (rename.Called(typed).Now is null)
                    continue;
                done.Push((rename.Id, rename.Do(typed).Now));
                Assert.DoesNotContain("mm:flag", session.Check.Report.ToString(), StringComparison.Ordinal);
            }
            Assert.NotEmpty(done);
            foreach (var (first, last) in done)
                new RecordRename(session, last).Do(first.ToString());
            Assert.Equal(was, Bytes(session));
        }
    }
}
