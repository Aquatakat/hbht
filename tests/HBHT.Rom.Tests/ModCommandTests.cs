using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Cli.Mod;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A plugins folder of its own with NA 1.0's import in it, for what writes mods beside it, which <see cref="Na10Import"/>'s, shared as it is, isn't for.</summary>
public sealed class CommandPlugins(Na10Import import) : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly Lock _lock = new();
    private bool _isCopied;

    public string Folder
    {
        get
        {
            lock (_lock)
            {
                if (!_isCopied)
                {
                    var from = import.Data.Dir;
                    Parallel.ForEach(Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories), file =>
                    {
                        var to = Path.Combine(_temp.Root, BasePlugin.Folder, Path.GetRelativePath(from, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Copy(file, to);
                    });
                    _isCopied = true;
                }
            }
            return _temp.Root;
        }
    }

    public void Dispose() => _temp.Dispose();
}

/// <summary>
/// <c>hbht-cli mod</c> (docs/modding-by-command.md) as it's run: its words in, and what it says, what it ends with and the mod's files out. The sample mod is made by it from nothing, its
/// quest is played, and the map is asked of places known from the sample and the base.
/// </summary>
public sealed partial class ModCommandTests(CommandPlugins plugins, Na10Import import) : IClassFixture<CommandPlugins>
{
    private static string SampleFolder => Path.Combine(TestRoms.RepoRoot(), "mods", "sample");

    private static RecordId Id(string id) => RecordId.Parse(id);

    /// <summary>Runs a command and returns what it ended with, and all it said.</summary>
    private (int Ended, string Said) Run(string input, params string[] args)
    {
        var said = new StringWriter { NewLine = "\n" };
        var ended = ModTool.Run(args, new StringReader(input), said, said, plugins.Folder, AppContext.BaseDirectory);
        return (ended, said.ToString());
    }

    private string Does(params string[] args)
    {
        var (ended, said) = Run("", args);
        Assert.True(ended == ModTool.Fine, $"{string.Join(' ', args)}: {ended}\n{said}");
        return said;
    }

    private string Refuses(params string[] args)
    {
        var (ended, said) = Run("", args);
        Assert.True(ended == ModTool.Refused, $"{string.Join(' ', args)}: {ended}\n{said}");
        return said;
    }

    private void New(string id) => Does("new", id, "A mod");

    private string File(string mod, string file) => System.IO.File.ReadAllText(Path.Combine(plugins.Folder, mod, file));

    // ---- What's installed ------------------------------------------------------------------------------------------------

    /// <summary>A mod is packaged, deleted, installed from its package, turned off and on, and moved, each said.</summary>
    [Fact]
    public void AModIsPackagedAndInstalledAndTurnedOffByCommand()
    {
        New("boxed");
        New("needy");
        Does("about", "--needs", "boxed", "-m", "needy");
        Does("about", "--author", "Maren", "--description", "Bows.", "-m", "boxed");
        Does("make", "boxed:flag/met", "Met", "-m", "boxed");
        var file = Path.Combine(Path.GetTempPath(), $"hbht-test-{Guid.NewGuid():N}.hbhp");
        try
        {
            Assert.Contains("Packaged boxed 1.0.0", Does("package", file, "-m", "boxed"), StringComparison.Ordinal);
            Assert.Contains("installed already", Refuses("install", file), StringComparison.Ordinal);
            Assert.Contains("Turned off with it: needy", Does("uninstall", "boxed"), StringComparison.Ordinal);
            Assert.Contains("Installed boxed", Does("install", file), StringComparison.Ordinal);
        }
        finally
        {
            System.IO.File.Delete(file);
        }
        Assert.Contains("Maren", Does("about", "-m", "boxed"), StringComparison.Ordinal);
        Assert.Matches(@"needy .*\(off\)", Does("list"));
        Assert.Contains("needy is on.", Does("on", "needy"), StringComparison.Ordinal);
        // As far as it can go, which is next to the one it needs. It's there already where no other test's mods are between them.
        Run("", "order", "needy", "-99");
        Assert.Contains("A mod has to load after A mod", Refuses("order", "needy", "-1"), StringComparison.Ordinal);
        Does("uninstall", "needy");
        Does("uninstall", "boxed");
    }

    // ---- The sample ------------------------------------------------------------------------------------------------------

    /// <summary>One of the game's chests that's made to reach further by command is found from there: the cells that listed it go in the same edit.</summary>
    [Fact]
    public void AReachSetByCommandIsFoundFromThere()
    {
        New("reaches");
        Does("set", "aidyn:mapobject/0/I08/105", "reach=30", "-m", "reaches");
        var chest = (ContainerObject)ChunkRecord.Find(PluginSet.LoadInstalled(plugins.Folder), Id("aidyn:mapobject/0/I08/105"))!;
        Assert.Equal((30, null), (chest.Reach, chest.Cells));
        Assert.DoesNotContain("Clear Cells", Does("check", "-m", "reaches"), StringComparison.Ordinal);
    }

    /// <summary>A menu of a mod's own is the only kind that play opens, and one of the game's kinds is said to be the game's to bring up.</summary>
    [Fact]
    public void OnlyAMenuOfAModsOwnIsOpenedByCommand()
    {
        New("opens");
        Assert.Contains("which the game brings up by itself", Refuses("play", "--open", "aidyn:menu/popup", "-m", "opens"), StringComparison.Ordinal);
        Assert.Contains("isn't one that can be read", Refuses("play", "--open", "aidyn:item/0x0100", "-m", "opens"), StringComparison.Ordinal);
    }

    /// <summary>With no mod named each is checked in turn, and then what one changes of a menu that another has put its own in place of, which each by itself can't know.</summary>
    [Fact]
    public void EveryModIsCheckedAndWhatOneHidesOfAnother()
    {
        const string Unseen = "What colours changes of aidyn:menu/conversation isn't seen, as talk has the game use talk:menu/box in its place.";
        try
        {
            New("broken");
            Run("""{ "patch": "aidyn:item/0x0100", "price": "dear" }""", "write", "-m", "broken");
            New("colours");
            Run("""{ "patch": "aidyn:menu/conversation", "elements": { "box": { "y": -24 } } }""", "write", "-m", "colours");
            New("talk");
            Run("""[{ "id": "talk:menu/box", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } }, "elements": { "a": { "text": "{line}", "look": "aidyn:menulook/conversation_line" } } }, { "patch": "aidyn:game/0", "menus": { "Conversation": "talk:menu/box" } }]""", "write", "-m", "talk");

            var (ended, said) = Run("", "check");
            Assert.Equal(ModTool.HasProblems, ended);
            // The class's other tests leave their mods in the folder, so there may be more said between these.
            var parts = said.Split("\n\n");
            Assert.Matches("^broken:\n1 problem, [^\n]*:\n  records/items.json:2: aidyn:item/0x0100 price: [^\n]*$", Assert.Single(parts, p => p.StartsWith("broken:", StringComparison.Ordinal)));
            Assert.Equal(["colours:\nNo problems.", "talk:\nNo problems.", $"With all that's installed:\n  {Unseen}\n"],
                parts.Where(p => p.StartsWith("colours:", StringComparison.Ordinal) || p.StartsWith("talk:", StringComparison.Ordinal) || p == parts[^1]));
            foreach (var mod in new[] { "colours", "talk" })
                Assert.Contains(Unseen, Does("check", "-m", mod), StringComparison.Ordinal);
            Assert.DoesNotContain("isn't seen", Run("", "check", "-m", "broken").Said, StringComparison.Ordinal);
            Assert.Contains("\"isNote\":true", Does("check", "--json", "-m", "talk"), StringComparison.Ordinal);
        }
        finally
        {
            // The rest are checked among what's installed too.
            foreach (var mod in new[] { "broken", "colours", "talk" })
                Directory.Delete(Path.Combine(plugins.Folder, mod), recursive: true);
        }
    }

    /// <summary>What's wrong in a mod's Lua is said with its line as it's written and as it's checked, though the game would find it only as it ran, and a handler that fails says where.</summary>
    [Fact]
    public void AModsLuaIsCheckedAndTried()
    {
        New("hunts");
        var (ended, said) = Run("""[{ "id": "hunts:flag/hunted", "label": "Hunted" }, { "id": "hunts:trigger/kill", "on": "combatant.died", "do": [{ "op": "lua", "file": "hunts:hunt.lua", "handler": "onKill" }] }]""", "write", "--mod", "hunts");
        Assert.Equal(ModTool.HasProblems, ended);
        (ended, said) = Run("function onKill(e)\n  flag.set('hunts:flag/hunted')\n  party.addgold(3)\nend\n", "lua", "hunt.lua", "--mod", "hunts");
        Assert.Equal(ModTool.HasProblems, ended);
        Assert.Contains("lua/hunt.lua:2: trigger hunts:kill, as someone dies in a battle, has to say that onKill changes Hunted", said, StringComparison.Ordinal);
        Assert.Contains("lua/hunt.lua:3: party has no addgold. Did you mean addGold?", said, StringComparison.Ordinal);
        Assert.Equal(ModTool.HasProblems, Run("", "check", "--mod", "hunts").Ended);
        (ended, said) = Run("", "fire", "hunts:trigger/kill", "--mod", "hunts");
        Assert.Equal(ModTool.HasProblems, ended);
        Assert.Contains("Line 2: hunts:flag/hunted isn't among the lua op's writes", said, StringComparison.Ordinal);

        // Put right, there's nothing to say.
        Run("function onKill(e)\n  flag.set('hunts:flag/hunted')\nend\n", "lua", "hunt.lua", "--mod", "hunts");
        Assert.Contains("No problems.", Does("add", "hunts:trigger/kill", "do[0].writes", "hunts:flag/hunted", "--mod", "hunts"), StringComparison.Ordinal);
        Assert.Contains("set hunts:flag/hunted (Hunted)", Does("fire", "hunts:trigger/kill", "--mod", "hunts"), StringComparison.Ordinal);
    }

    /// <summary>What won't play as it may be meant to in a conversation is told of beside the problems, and isn't one.</summary>
    [Fact]
    public void ACheckTellsOfWhatWontPlayAsMeant()
    {
        New("notes");
        var said = Run("""
            { "id": "notes:script/caf", "mode": "Conversation", "number": 0, "nodes": [{ "index": 0, "kind": "Menu", "text": "Caf\u00E9?", "links": [1] }, { "index": 1, "kind": "Line", "text": "Yes." }] }
            """, "write", "-m", "notes");
        Assert.Equal(ModTool.Fine, said.Ended);
        said = Run("", "check", "-m", "notes");
        Assert.Equal(ModTool.Fine, said.Ended);
        Assert.StartsWith("No problems.\nWorth a look", said.Said, StringComparison.Ordinal);
        Assert.Contains("notes:script/caf nodes[0]: Once each choice is taken", said.Said, StringComparison.Ordinal);
        Assert.Contains("The game's font has no \u00E9", said.Said, StringComparison.Ordinal);
        Assert.Contains("\"isNote\":true", Does("check", "--json", "-m", "notes"), StringComparison.Ordinal);
        said = Run("""
            { "id": "notes:script/caf", "mode": "Conversation", "number": 0, "nodes": [{ "index": 0, "kind": "Menu", "text": "Coffee?", "links": [1] }, { "index": 1, "kind": "Line", "text": "Yes.", "effect": { "op": "script.end" } }] }
            """, "write", "-m", "notes");
        Assert.Contains("No problems.", said.Said, StringComparison.Ordinal);
        Assert.DoesNotContain("Worth a look", said.Said, StringComparison.Ordinal);

        // A journal entry with no words is worth a look once a flag gives it.
        Does("make", "notes:journal/met", "-m", "notes");
        Assert.DoesNotContain("Worth a look", Does("check", "-m", "notes"), StringComparison.Ordinal);
        Does("make", "notes:flag/met", "Met Maren", "journal=notes:journal/met", "-m", "notes");
        Assert.Contains("notes:journal/met text: It has no words, so the journal has an empty entry once Met Maren is set: write its text.", Does("check", "-m", "notes"), StringComparison.Ordinal);
        Does("set", "notes:journal/met", "text=I met Maren.", "-m", "notes");
        Assert.DoesNotContain("Worth a look", Does("check", "-m", "notes"), StringComparison.Ordinal);
    }

    /// <summary>Every entry of the base game's has its words, so none is told of falsely.</summary>
    [Fact]
    public void TheGamesJournalHasNoNotes()
    {
        var catalog = PluginCatalog.Build(import.Data.Set);
        Assert.Empty(import.Data.Set.IdsOf(RecordTypes.Journal).Select(j => ModNotes.OfEntry(catalog, j)).OfType<ModNote>());
    }

    /// <summary>The sample mod's records, conversation, map objects and Lua made by commands load as mods/sample does, and its quest plays by them.</summary>
    [Fact]
    public void TheSampleModIsMadeByCommandsAndPlayedByThem()
    {
        Does("new", "sample", "Maren the Ranger (sample mod)");
        // The flag it sets isn't there yet, which is said.
        Assert.Contains("There's no sample:flag/hunted", Run("", "lua", "bounty.lua", Path.Combine(SampleFolder, "lua", "bounty.lua"), "--mod", "sample").Said, StringComparison.Ordinal);
        // Her ledger and her tally, as they were drawn in the editor. The flags they go by are made next.
        foreach (var (lua, records) in new[] { ("bounty.lua", "ledger.json"), ("tally.lua", "tally.json") })
        {
            Run("", "lua", lua, Path.Combine(SampleFolder, "lua", lua), "--mod", "sample");
            Run("", "write", Path.Combine(SampleFolder, "records", records), "--mod", "sample");
        }
        var said = Does("run", Path.Combine(AppContext.BaseDirectory, "Mods", "sample.txt"), "--mod", "sample");
        Assert.Contains("No problems.", said, StringComparison.Ordinal);

        var folder = Path.Combine(plugins.Folder, "sample");
        var basePlugin = Path.Combine(plugins.Folder, BasePlugin.Folder);
        var (made, sample) = (PluginSet.Load([basePlugin, folder]), PluginSet.Load([basePlugin, SampleFolder]));
        Assert.True(made.Validate(unread: false).IsClean);
        Assert.Equal(sample.Ids.ToHashSet(), made.Ids.ToHashSet());
        foreach (var id in sample.Ids.Where(i => sample.Sources(i).Count > 0))
        {
            // As read, whatever order the objects were added in and whether a node with no text says so.
            Assert.Equal(Said(sample, id), Said(made, id));
            Assert.Equal(sample.Sources(id).SelectMany(s => s.Paths).Where(p => !p.EndsWith(".text", StringComparison.Ordinal)).Order(),
                made.Sources(id).SelectMany(s => s.Paths).Where(p => !p.EndsWith(".text", StringComparison.Ordinal)).Order());
        }

        // Her bounty, tried by itself.
        var paid = Does("fire", "combatant.died", "--mod", "sample", "--set", "sample:flag/returned", "--round", "3");
        Assert.Contains("sample:trigger/bounty, on combatant.died, about aidyn:entity/0x026E (Giant Rat), --round 3", paid, StringComparison.Ordinal);
        Assert.Contains("gold 1 → 3", paid, StringComparison.Ordinal);
        Assert.Contains("doesn't go off", Does("fire", "sample:trigger/bounty", "--mod", "sample"), StringComparison.Ordinal);

        // Her quest, from talk to talk with the game kept between them.
        var game = Path.Combine(plugins.Folder, "quest.json");
        var first = Does("talk", "sample:entity/maren", "--mod", "sample", "--keep", game);
        Assert.Contains("[9] Maren: Would you look for it?\n    1. [10] I'll find it.\n    2. [12] Not now.\nIt waits for a choice: --choose <number> goes on.\n", first, StringComparison.Ordinal);
        Assert.Contains("set sample:flag/met_maren (Met Maren)", first, StringComparison.Ordinal);
        var asked = Does("talk", "sample:script/maren", "--mod", "sample", "--game", game, "--choose", "1", "--keep", game);
        Assert.StartsWith("[8] Maren: I lost my father's bow.", asked, StringComparison.Ordinal);
        Assert.Contains("set sample:flag/asked", asked, StringComparison.Ordinal);
        Assert.Contains("added to the journal: “Maren, an old ranger", asked, StringComparison.Ordinal);
        Assert.Contains("No luck yet?", Does("talk", "sample:script/maren", "--mod", "sample", "--game", game), StringComparison.Ordinal);
        var back = Does("talk", "aidyn:mapobject/0/I08/sample:maren", "--mod", "sample", "--game", game, "--have", "sample:item/marens_bow", "--choose", "1");
        Assert.Contains("training with Maren opens", back, StringComparison.Ordinal);
        Assert.Contains("gold 1 → 51", back, StringComparison.Ordinal);

        // What it all comes to, and who's where.
        Assert.Contains("~ stamina: 10 → 7", Does("changes", "--mod", "sample"), StringComparison.Ordinal);
        Assert.Contains("started from Npc: Maren, in Overworld I08", Does("links", "sample:flag/asked", "--mod", "sample"), StringComparison.Ordinal);
        Assert.Contains("aidyn:mapobject/0/I08/sample:maren", Does("near", "I08", "16,76", "--type", "npc", "--mod", "sample"), StringComparison.Ordinal);

        // It's told of nothing it does as it's meant to.
        Assert.DoesNotContain("Worth a look", Does("check", "--mod", "sample"), StringComparison.Ordinal);
        // The same again changes nothing.
        Assert.Contains("Nothing changed", Does("write", Path.Combine(SampleFolder, "records", "quest.json"), "--mod", "sample"), StringComparison.Ordinal);

        static string Said(PluginSet set, RecordId id)
        {
            var record = (JsonObject)set.GetJson(id)!.DeepClone();
            foreach (var node in record["nodes"] as JsonArray ?? [])
            {
                if (node!["text"]?.ToString().Length == 0)
                    node.AsObject().Remove("text");
            }
            if (record["objects"] is JsonArray objects)
                record["objects"] = new JsonArray([.. objects.Select(o => o!.DeepClone()).OrderBy(o => o["index"]!.ToString(), StringComparer.Ordinal).Select(InOrder)]);
            return InOrder(record).ToJsonString();
        }

        static JsonNode InOrder(JsonNode? node) => node switch
        {
            JsonObject o => new JsonObject(o.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => KeyValuePair.Create(f.Key, f.Value is null ? null : InOrder(f.Value)))!),
            JsonArray a => new JsonArray([.. a.Select(InOrder)]),
            _ => Number().Replace(node!.ToJsonString(), "$1") is var text ? JsonNode.Parse(text)! : node,
        };
    }

    [GeneratedRegex(@"^(-?\d+)\.0+$")]
    private static partial Regex Number();

    /// <summary>A scene's camera and marks are set by commands, which say what they made, and refuse to move what others use till they're told how (docs/systems/editor.md#changing-it-there).</summary>
    [Fact]
    public void AScenesCameraAndMarksAreSetByCommands()
    {
        New("stand");
        var (ended, said) = Run("""
            [ { "patch": "aidyn:chunk/0/I08", "objects": [
                { "type": "referencePoint", "index": "stand:a", "position": [17, -20.7, 77], "radius": 1, "mark": 2001, "key": "" },
                { "type": "referencePoint", "index": "stand:eye", "position": [17, -18.6, 72.4], "radius": 1, "mark": 2002, "key": "" },
                { "type": "script", "index": "stand:one", "position": [17, -20.7, 77], "radius": 4, "tangible": true, "plays": "stand:script/talk", "stage": "aidyn:chunk/0/I08", "marks": 0, "label": "One" } ] },
              { "id": "stand:script/talk", "label": "Talk", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x0243"], "nodes": [
                { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "One.", "links": [1], "setup": [
                  { "op": "actor.spawn", "entity": "aidyn:entity/0x0243", "mark": 2001 }, { "op": "camera.cutTo", "mark": 2002 }, { "op": "camera.lookAt", "entity": "aidyn:entity/0x0243" } ] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0243", "text": "Two.", "setup": [ { "op": "camera.cutTo", "mark": 2002 } ] } ] } ]
            """, "write", "-", "--mod", "stand");
        Assert.True(ended == ModTool.Fine, said);

        Assert.Contains("--shared new", Refuses("--mod", "stand", "shot", "stand:script/talk", "1", "--from", "20,-18,71", "--at", "aidyn:entity/0x0243"), StringComparison.Ordinal);
        Assert.Contains("new mark 2003", Does("--mod", "stand", "shot", "stand:script/talk", "1", "--from", "20,-18,71", "--at", "aidyn:entity/0x0243", "--shared", "new"), StringComparison.Ordinal);
        Assert.Contains("needs its height", Refuses("--mod", "stand", "shot", "stand:script/talk", "1", "--from", "20,71", "--at", "17,77"), StringComparison.Ordinal);
        Assert.Contains("isn't there", Refuses("--mod", "stand", "shot", "stand:script/talk", "1", "--from", "20,-18,71", "--at", "aidyn:entity/0x023F"), StringComparison.Ordinal);
        // By whoever stands there, by its number, and one that isn't there yet.
        Assert.Contains("moved mark 2001", Does("--mod", "stand", "mark", "stand:script/talk", "aidyn:entity/0x0243", "18,78", "--line", "1"), StringComparison.Ordinal);
        Assert.Contains("moved mark 2003", Does("--mod", "stand", "mark", "stand:script/talk", "2003", "20,-17,71"), StringComparison.Ordinal);
        Assert.Contains("new mark 2050", Does("--mod", "stand", "mark", "stand:script/talk", "2050", "19,79"), StringComparison.Ordinal);
        Refuses("--mod", "stand", "mark", "aidyn:script/0x0548", "1", "19,79");

        // Staged in a second chunk, it's told of there, and a place that names the chunk is on that stage.
        (ended, said) = Run("""
            { "patch": "aidyn:chunk/0/K08", "objects": [
                { "type": "referencePoint", "index": "stand:b", "position": [76, -27, 48], "radius": 1, "mark": 2001, "key": "" },
                { "type": "script", "index": "stand:two", "position": [76, -27, 48], "radius": 4, "tangible": true, "plays": "stand:script/talk", "stage": "aidyn:chunk/0/K08", "marks": 0, "label": "Two" } ] }
            """, "write", "-", "--mod", "stand");
        Assert.True(ended == ModTool.Fine, said);
        Assert.Contains("Overworld K08 too, which has no mark 2004 yet: mark stand:script/talk 2004 \"K08 17,77\" makes one there.",
            Does("--mod", "stand", "shot", "stand:script/talk", "0", "--from", "I08 20,-18,71", "--at", "17,-20,77"), StringComparison.Ordinal);
        Assert.Contains("new mark 2004", Does("--mod", "stand", "mark", "stand:script/talk", "2004", "K08 76,-25,43"), StringComparison.Ordinal);
        Assert.Contains("nobody leaves Overworld I08", Refuses("--mod", "stand", "mark", "stand:script/talk", "2001", "-9,-20.7,52", "--shared", "all"), StringComparison.Ordinal);
    }

    // ---- The map ---------------------------------------------------------------------------------------------------------

    /// <summary>The sample's places, which its author found by playing: where she stands and where the chest is, the ground there, and the way between.</summary>
    [Fact]
    public void TheMapAnswersForPlacesThatAreKnown()
    {
        Assert.Contains("aidyn:chunk/0/I08 [17, -20.7, 77] is on the ground.\nSomeone can stand there.", Does("ground", "I08", "17,77"), StringComparison.Ordinal);
        Assert.Contains("aidyn:chunk/0/K08 [76, -27, 48] is on the ground.\nSomeone can stand there.", Does("ground", "K08 76,48"), StringComparison.Ordinal);
        // A place past a chunk's edge is the next one's.
        Assert.Contains("aidyn:chunk/0/K08 [76, -27, 48]", Does("ground", "J08", "176,48"), StringComparison.Ordinal);
        Assert.Contains("on foot", Does("walk", "I08 17,77", "I08 27,87"), StringComparison.Ordinal);
        // In the first's chunk, where it says none.
        Assert.Equal(Does("walk", "I08 17,77", "I08 27,87"), Does("walk", "I08", "17,77", "27,87"));

        // In a room of Port Saiid's, through its door to someone in it, and behind the wall.
        Assert.Contains("Someone can stand there", Does("ground", "aidyn:chunk/2/A07", "5,0,10"), StringComparison.Ordinal);
        Assert.Contains("has no ground under it", Does("ground", "2/A07", "40,40"), StringComparison.Ordinal);
        // Off the map there's nothing to say of it.
        Assert.Equal("Overworld has no chunk there.\n", Refuses("ground", "I08", "5000,77"));
        Refuses("ground", "I08", "5000,77", "--json");
        Assert.Contains("on foot", Does("walk", "aidyn:mapobject/2/A07/4", "aidyn:mapobject/2/A07/9"), StringComparison.Ordinal);

        var near = Does("near", "aidyn:mapobject/2/A07/9", "--within", "8", "--type", "npc,teleporter", "--json").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!).ToList();
        Assert.Equal(4, near.Count);
        Assert.Equal(near.Select(n => (double)n["distance"]!).Order(), near.Select(n => (double)n["distance"]!));
        Assert.Contains(near, n => (string?)n["what"] == "Teleporter: InnExit");
    }

    /// <summary>Everything the base puts on the ground is said to be on it: the height a new object is to have is what the game's own objects have.</summary>
    [Fact]
    public void TheGroundIsWhereTheBasePutsPeople()
    {
        var set = PluginSet.Load([Path.Combine(plugins.Folder, BasePlugin.Folder)]);
        var overworld = set.Get<MapSetRecord>(Id("aidyn:mapset/0"));
        var footing = new HBHT.Core.Movement.Footing(set, overworld);
        var (near, all) = (0, 0);
        foreach (var (chunk, npc) in set.ChunksIn(overworld.Id).SelectMany(c => c.Objects.OfType<NpcObject>().Select(o => (c, o))).Take(80))
        {
            var at = footing.At(chunk, npc.Position);
            var stand = footing.Under(at, at.Y);
            all++;
            if (stand.Feet is { } feet && MathF.Abs(feet.Y - at.Y) < 0.75f)
                near++;
        }
        Assert.True(near >= all * 0.9, $"{near} of {all}");
    }

    // ---- Finding and showing ---------------------------------------------------------------------------------------------

    [Fact]
    public void WhatAPersonWouldLookForIsFound()
    {
        // From a mod of its own, as with none what the other tests have made by then is in it too.
        New("looks");
        string Looks(params string[] args) => Does([.. args, "-m", "looks"]);
        Assert.StartsWith("aidyn:item/0x0112 ", Looks("find", "herb", "--type", "item"), StringComparison.Ordinal);
        Assert.Contains("aidyn:actor/0x279C", Looks("find", "female", "commoner", "--type", "actor"), StringComparison.Ordinal);
        Assert.Contains("aidyn:shop/1 ", Looks("links", "aidyn:item/0x0112", "--type", "shop"), StringComparison.Ordinal);
        Assert.Contains("Gabrion's", Looks("links", "aidyn:item/0x0112", "--type", "shop"), StringComparison.Ordinal);
        Assert.Contains("nodes[", Looks("find", "shop.open", "--type", "script"), StringComparison.Ordinal);
        Assert.Contains("Set or cleared by:", Looks("links", "aidyn:flag/978"), StringComparison.Ordinal);
        Assert.Contains("// Elemental", Looks("show", "aidyn:spell/0x0303"), StringComparison.Ordinal);
        Assert.Equal("7.5", Looks("show", "aidyn:mapobject/0/I08/20", "radius").Trim());
        // A long one is told in words, and a whole one is JSON that reads.
        var long_ = Looks("show", "aidyn:chunk/0/I08");
        Assert.Contains("objects, 470 of them:", long_, StringComparison.Ordinal);
        Assert.True(long_.Length < 15_000, $"{long_.Length}");
        Assert.Equal(470, JsonNode.Parse(Looks("show", "aidyn:chunk/0/I08", "--all", "--plain"))!["objects"]!.AsArray().Count);
        Assert.Contains("flag.set ", Looks("fields", "trigger", "do"), StringComparison.Ordinal);
        Assert.DoesNotContain("camera.cutTo", Looks("fields", "trigger", "do"), StringComparison.Ordinal);
        Assert.Contains("the ID of a flag, needed", Looks("fields", "script", "nodes", "effect", "flag.set"), StringComparison.Ordinal);
        Assert.Contains("now 10", Looks("fields", "aidyn:spell/0x0303"), StringComparison.Ordinal);
    }

    [Fact]
    public void ASlipIsToldWithWhatWouldDo()
    {
        New("slips");
        // What can't be read is said with what goes there.
        Assert.Contains("It takes a whole number.", Run("""{ "patch": "aidyn:spell/0x0303", "effects": { "$append": [{ "type": "heal", "low": "much" }] } }""", "write", "--dry", "-m", "slips").Said, StringComparison.Ordinal);
        Assert.Contains("Did you mean stamina?", Refuses("set", "aidyn:spell/0x0303", "stamna=7", "-m", "slips"), StringComparison.Ordinal);
        Assert.Contains("A whole number goes here", Refuses("set", "aidyn:spell/0x0303", "stamina=lots", "-m", "slips"), StringComparison.Ordinal);
        Assert.Contains("There's no aidyn:spell/0x0FFF", Refuses("set", "aidyn:spell/0x0FFF", "stamina=7", "-m", "slips"), StringComparison.Ordinal);
        Assert.Contains("Did you mean show?", Refuses("shwo", "aidyn:spell/0x0303"), StringComparison.Ordinal);
        Assert.Contains("Say which mod", Refuses("set", "aidyn:spell/0x0303", "stamina=7"), StringComparison.Ordinal);
        Assert.Contains("it has 0.", Refuses("set", "aidyn:spell/0x0303", "effects[3].for=Any", "-m", "slips"), StringComparison.Ordinal);
        Assert.Contains("There's no --frm here", Refuses("make", "slips:flag/a", "A", "--frm", "aidyn:flag/1", "-m", "slips"), StringComparison.Ordinal);
        Assert.Contains("can't run there", Refuses("add", "aidyn:trigger/0", "do", "camera.cutTo", "-m", "slips"), StringComparison.Ordinal);
        // One of many that's refused leaves none of them.
        var (ended, said) = Run("make slips:flag/a \"A\"\nset aidyn:spell/0x0303 stamna=7\n", "run", "-m", "slips");
        Assert.Equal(ModTool.Refused, ended);
        Assert.Contains("Line 2, set aidyn:spell/0x0303 stamna=7", said, StringComparison.Ordinal);
        Assert.Contains("says nothing yet", Does("changes", "-m", "slips"), StringComparison.Ordinal);
    }

    /// <summary>What has no fields is refused by every command that goes by them, and what should never happen is said in a line, with an ending of its own.</summary>
    [Fact]
    public void WhatHasNoFieldsIsRefused()
    {
        New("odd");
        Assert.Equal(ModTool.Fine, Run("function onKill(e)\nend\n", "lua", "hunt.lua", "-m", "odd").Ended);
        Assert.Contains("There's no type spel. Did you mean spell?", Refuses("fields", "spel"), StringComparison.Ordinal);
        Assert.Contains("A file of Lua has no fields", Refuses("fields", "lua"), StringComparison.Ordinal);
        Assert.Contains("A scene is an asset, a file with no fields.", Refuses("fields", "scene"), StringComparison.Ordinal);
        const string byLua = "odd:lua/hunt.lua is a file of Lua, which has no fields. mod lua hunt.lua writes it, and mod lua hunt.lua --remove takes it out.";
        foreach (var words in (string[][])[["set", "a=b"], ["add", "do", "flag.set"], ["move", "do[0]", "1"], ["rename", "do[0]", "x"]])
        {
            Assert.Equal(byLua, Refuses([words[0], "odd:lua/hunt.lua", .. words[1..], "-m", "odd"]).Trim());
            Assert.Equal("aidyn:scene/0x07CC is an asset, a file with no fields: mod bring takes another in its place.", Refuses([words[0], "aidyn:scene/0x07CC", .. words[1..], "-m", "odd"]).Trim());
        }
        Assert.Equal(byLua, Refuses("fields", "odd:lua/hunt.lua", "-m", "odd").Trim());
        Assert.Contains("It needs an element's path, such as nodes[3]", Refuses("rename", "aidyn:spell/0x0303", "", "x", "-m", "odd"), StringComparison.Ordinal);
        Assert.Contains("needs a command", Run("hbht-cli", "run", "-m", "odd").Said, StringComparison.Ordinal);
        Assert.Contains("isn't a record", Run("""{ "id": null }""", "write", "-m", "odd").Said, StringComparison.Ordinal);

        // A file of Lua is taken out by the command that writes it, which is said whether it's there or not.
        Assert.Contains("mod lua hunt.lua --remove takes it out", Refuses("remove", "odd:lua/hunt.lua", "-m", "odd"), StringComparison.Ordinal);
        Assert.Contains("mod lua hnt.lua --remove takes it out", Refuses("remove", "odd:lua/hnt.lua", "-m", "odd"), StringComparison.Ordinal);
        Assert.Contains("There's no lua/hnt.lua", Refuses("lua", "hnt.lua", "--remove", "-m", "odd"), StringComparison.Ordinal);
        Assert.DoesNotContain("an op calls", Does("lua", "hunt.lua", "--remove", "-m", "odd"), StringComparison.Ordinal);

        var said = new StringWriter { NewLine = "\n" };
        Assert.Equal(ModTool.Broke, ModTool.Run(["write", "-m", "odd"], new Torn(), said, said, plugins.Folder, AppContext.BaseDirectory));
        Assert.Equal("This went wrong in a way it shouldn't, which is a mistake of HBHT's own: InvalidOperationException, One and two.\n", said.ToString());
    }

    private sealed class Torn : StringReader
    {
        public Torn() : base("") { }

        public override string ReadToEnd() => throw new InvalidOperationException("One\r\nand two.");
    }

    /// <summary>A Lua file has a name an op can call it by, as one the editor makes has.</summary>
    [Fact]
    public void ALuaFileIsNamedAsAnOpCallsIt()
    {
        New("named");
        Assert.Contains("lua/a_b.lua, which an op calls by \"file\": \"named:a_b.lua\".", Run("x = 1", "lua", "a b.lua", "-m", "named").Said, StringComparison.Ordinal);
        Assert.Contains("lua/fights/two.lua", Run("x = 1", "lua", "lua/fights/two", "-m", "named").Said, StringComparison.Ordinal);
        Assert.Contains("can't be a Lua file's name", Run("x = 1", "lua", "é.lua", "-m", "named").Said, StringComparison.Ordinal);
        // One that was put there by hand can still be taken out.
        System.IO.File.WriteAllText(Path.Combine(plugins.Folder, "named", "lua", "c d.lua"), "x = 1");
        Does("lua", "c d.lua", "--remove", "-m", "named");
        Assert.Equal(["a_b.lua", "two.lua"], Directory.EnumerateFiles(Path.Combine(plugins.Folder, "named", "lua"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }

    /// <summary>Some programs begin what they write with a mark that says it's in UTF-8, which is no part of it.</summary>
    [Fact]
    public void AMarkAtTheBeginningIsDropped()
    {
        New("marked");
        Assert.Equal(ModTool.Fine, Run("\uFEFF{ \"id\": \"marked:flag/a\", \"label\": \"Café\" }", "write", "-m", "marked").Ended);
        Assert.Equal(ModTool.Fine, Run("\uFEFFmake marked:flag/b \"B\"\n", "run", "-m", "marked").Ended);
        Assert.Equal(ModTool.Fine, Run("\uFEFFfunction go(e)\nend\n", "lua", "a.lua", "-m", "marked").Ended);
        Assert.Contains("Café", File("marked", "records/flags.json"), StringComparison.Ordinal);
        Assert.Equal("function go(e)\nend\n", File("marked", "lua/a.lua"));
    }

    // ---- Trying ----------------------------------------------------------------------------------------------------------

    /// <summary>What's tried and fails ends as a mod with problems does, and a mod's own nodes have the names it gave them.</summary>
    [Fact]
    public void ATalkThatFailsEndsSo()
    {
        New("fails");
        Run("""
            [{ "id": "fails:script/torn", "mode": "Conversation", "number": 0, "nodes": [
                { "index": 0, "kind": "Line", "text": "Well?", "effect": { "op": "lua", "file": "fails:a.lua", "handler": "go" }, "links": [1] },
                { "index": 1, "kind": "Line", "text": "Well.", "effect": { "op": "script.end" } }] },
              { "id": "fails:script/bare", "mode": "Conversation", "number": 0, "nodes": [{ "index": 0, "kind": "Menu", "text": "", "links": [1] }, { "index": 1, "kind": "Line", "text": "Well.", "effect": { "op": "script.end" } }] },
              { "patch": "aidyn:script/0x0372", "nodes": [{ "index": 1, "links": ["fails:aside"] }, { "index": "fails:aside", "kind": "Line", "text": "Hm.", "links": [2] }] }]
            """, "write", "-m", "fails");
        Run("function go(e)\n  e.nothing.at = 1\nend\n", "lua", "a.lua", "-m", "fails");
        var (ended, said) = Run("", "talk", "fails:script/torn", "-m", "fails");
        Assert.Contains("Lua went wrong", said, StringComparison.Ordinal);
        Assert.Equal(ModTool.HasProblems, ended);
        (ended, said) = Run("", "talk", "fails:script/bare", "-m", "fails");
        Assert.True(ended == ModTool.HasProblems, said);
        Assert.Contains("[fails:aside] ", Does("talk", "aidyn:script/0x0372", "-m", "fails"), StringComparison.Ordinal);
    }

    /// <summary>docs/modding.md's shared script, the scene that runs it and a companion's lines in it, as it has them, in two mods, and another's beside them, played with a full party.</summary>
    [Fact]
    public void TheGuidesCompanionIsAskedInTheSharedScript()
    {
        var guide = System.IO.File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("## A companion", StringComparison.Ordinal);
        var blocks = JsonBlock().Matches(guide[from..guide.IndexOf("\n## ", from + 1, StringComparison.Ordinal)]).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(2, blocks.Count);
        New("camp");
        void Written(string mod, string records)
        {
            var (ended, said) = Run(records, "write", "-m", mod);
            Assert.True(ended == ModTool.Fine, said);
        }
        Written("camp", """[{ "id": "camp:entity/ivo", "$from": "aidyn:entity/0x0239", "name": "Ivo" }]""");
        Written("camp", blocks[0]);
        // She looks and fights as someone of the game's does, where the guide leaves that out.
        var tams = blocks[1].Replace("\"id\": \"tam:entity/tam\",", "\"id\": \"tam:entity/tam\", \"$from\": \"aidyn:entity/0x024D\",", StringComparison.Ordinal);
        Does("new", "tam", "Tam", "--needs", "camp");
        Written("tam", tams);
        Does("new", "lil", "Lil", "--needs", "camp");
        Written("lil", tams.Replace("Tam", "Lil", StringComparison.Ordinal).Replace("tam", "lil", StringComparison.Ordinal));

        // One mod is opened with what it needs alone, so one that needs both has them both.
        Does("new", "trio", "Trio", "--needs", "tam,lil");
        string[] party = ["talk", "camp:script/ivo_joins", "-m", "trio", "--join", "aidyn:entity/0x0243,tam:entity/tam,lil:entity/lil"];
        // Each is asked, by whichever mod's lines come first, until one goes.
        var stay = Does([.. party, "--choose", "2,2"]);
        Assert.Contains("Tam: Shall I make room for Ivo?", stay, StringComparison.Ordinal);
        Assert.Contains("Lil: Shall I make room for Ivo?", stay, StringComparison.Ordinal);
        Assert.Contains("[4] Ivo: What's it to be?\n[5] Ivo: Another time, then.", stay, StringComparison.Ordinal);
        var goes = Does([.. party, "--choose", "2,1"]);
        Assert.Contains("[1] Ivo: Then I'm with you.", goes, StringComparison.Ordinal);
        Assert.Contains("left the party", goes, StringComparison.Ordinal);
        Assert.Contains("[tam:script/ask_tam 3] Tam: Until next time, then.", Does("talk", "camp:script/ivo_joins", "-m", "tam", "--join", "aidyn:entity/0x0243,tam:entity/tam,aidyn:entity/0x024C", "--choose", "1"), StringComparison.Ordinal);
        Assert.Contains("[0] Ivo: I'd come along, Alaron, if you've room.\n[1] Ivo: Then I'm with you.", Does("talk", "camp:script/ivo_joins", "-m", "tam", "--join", "tam:entity/tam"), StringComparison.Ordinal);
        // By itself, it's about whom a scene runs it about, or whom it's said to be, and is done after the last.
        Assert.Contains("room for Ivo?", Does("talk", "tam:script/ask_tam", "-m", "tam", "--join", "tam:entity/tam"), StringComparison.Ordinal);
        Assert.Contains("room for Brenna?", Does("talk", "tam:script/ask_tam", "-m", "tam", "--join", "tam:entity/tam", "--about", "aidyn:entity/0x0243"), StringComparison.Ordinal);
    }

    /// <summary>docs/modding.md's cut-scene with side tracks, as text. <see cref="CutSceneTrackTests"/> plays it on its stage.</summary>
    [Fact]
    public void TheGuidesSideTracksAreSaidBesideTheTalk()
    {
        New("road");
        var (ended, said) = Run(CutSceneTrackTests.Guide(), "write", "-m", "road");
        Assert.True(ended == ModTool.Fine, said);
        var talk = Does("talk", "road:script/talk", "-m", "road");
        Assert.Contains("[2] Brenna: And if they won't have us in?\n[3] Alaron: They will.\nIt ends.", talk, StringComparison.Ordinal);
        Assert.Contains("Beside it ran the side tracks camera, folk.", talk, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"```jsonc\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex JsonBlock();

    /// <summary>What the game says comes as it says it, though it hasn't ended, and one that crashes ends as what's tried and fails does.</summary>
    [Fact]
    public void WhatTheGameSaysComesAsItPlays()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "What stands in for the game is a batch file.");
        var heard = Path.Combine(plugins.Folder, "heard.txt");
        // It says something, and crashes once that's been heard: if it's not, it ends well.
        var said = As("""
            @echo off
            :next
            if "%~1"=="--log-file" goto log
            shift
            goto next
            :log
            >>"%~2" echo WARNING: The lamp is out.
            >>"%~2" echo    at: HBHT.Game.Lamps (Lamps.cs:1)
            for /l %%i in (1,1,20) do (
              if exist "%HEARD%" exit 5
              ping -n 2 127.0.0.1 >nul
            )
            exit 0
            """, ("HEARD", heard), () =>
        {
            var to = new Heard("The lamp is out.", () => System.IO.File.WriteAllText(heard, ""));
            Assert.Equal(ModTool.HasProblems, ModTool.Run(["play", "I08", "17,77"], new StringReader(""), to, to, plugins.Folder, AppContext.BaseDirectory));
            return to.ToString();
        });
        Assert.Equal(1, Regex.Count(said, "Playing it"));
        Assert.Contains("It stopped by itself, with error 5.", said, StringComparison.Ordinal);
    }

    [Fact]
    public void AMenusPictureIsWithSomethingThatItsKindHas()
    {
        var help = Does("help", "picture").ReplaceLineEndings(" ");
        Assert.All(Enum.GetValues<MenuKind>().SelectMany(MenuSituations.Of), s => Assert.Contains(s.Key, help, StringComparison.Ordinal));
        Assert.Contains("most-choices (the most choices)", Refuses("picture", "aidyn:menu/conversation", "a.png", "--situation", "many"), StringComparison.Ordinal);
        Assert.Contains("of a menu", Refuses("picture", "aidyn:item/0x0701", "a.png", "--situation", "sign"), StringComparison.Ordinal);
        Assert.Contains("There's aidyn:menustyle/original (Original), aidyn:menustyle/smaller (Smaller), aidyn:menustyle/smallest (Smallest).", Refuses("picture", "aidyn:menu/conversation", "a.png", "--style", "tiny"), StringComparison.Ordinal);
        Assert.Contains("is in it already", Refuses("picture", "aidyn:menustyle/smaller", "a.png", "--style", "smaller"), StringComparison.Ordinal);
    }

    /// <summary>A picture that isn't drawn leaves the one that's there.</summary>
    [Fact]
    public void APictureIsReplacedOnceThereIsOne()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "What stands in for the editor is a batch file.");
        var folder = Directory.CreateDirectory(Path.Combine(plugins.Folder, "..", $"drawn-{Guid.NewGuid():N}")).FullName;
        try
        {
            var file = Path.Combine(folder, "bow.png");
            System.IO.File.WriteAllText(file, "old");
            string[][] all = [["picture", "aidyn:item/0x0701", file], ["pictures", "goblin", file], ["play", "I08", "17,77", "--picture", file]];
            foreach (var words in all)
            {
                Assert.Contains("drew nothing", As("@exit 0", ("DRAWN", ""), () => Refuses(words)), StringComparison.Ordinal);
                Assert.Equal("old", System.IO.File.ReadAllText(file));
            }
            foreach (var words in all)
            {
                System.IO.File.WriteAllText(file, "old");
                As("""
                    @echo off
                    :next
                    if "%~1"=="--screenshot" goto draw
                    shift
                    goto next
                    :draw
                    >"%~2" echo %DRAWN%
                    exit 0
                    """, ("DRAWN", "new"), () => Does(words));
                Assert.Equal("new", System.IO.File.ReadAllText(file).Trim());
                Assert.Equal([file], Directory.EnumerateFiles(folder));
            }
            Assert.Contains("no folder", As("@exit 0", ("DRAWN", ""), () => Refuses("picture", "aidyn:item/0x0701", Path.Combine(folder, "none", "bow.png"))), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Runs something with a batch file for Godot.</summary>
    private string As(string batch, (string Name, string Value) variable, Func<string> run)
    {
        var program = Path.Combine(plugins.Folder, "..", $"godot-{Guid.NewGuid():N}.cmd");
        System.IO.File.WriteAllText(program, batch.ReplaceLineEndings("\r\n"));
        lock (Godot)
        {
            Environment.SetEnvironmentVariable("HBHT_GODOT", program);
            Environment.SetEnvironmentVariable(variable.Name, variable.Value);
            try
            {
                return run();
            }
            finally
            {
                Environment.SetEnvironmentVariable("HBHT_GODOT", null);
                Environment.SetEnvironmentVariable(variable.Name, null);
                System.IO.File.Delete(program);
            }
        }
    }

    private static readonly Lock Godot = new();

    /// <summary>What's said, with something done as a part of it is.</summary>
    private sealed class Heard(string part, Action act) : StringWriter
    {
        public override void Write(string? value)
        {
            base.Write(value);
            Hear();
        }

        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            Hear();
        }

        private void Hear()
        {
            if (ToString().Contains(part, StringComparison.Ordinal))
                act();
        }
    }

    // ---- Changing --------------------------------------------------------------------------------------------------------

    [Fact]
    public void RecordsAndPatchesAreTakenAsAModsFilesHaveThem()
    {
        New("taken");
        var (ended, said) = Run("""
            // A shop in an inn, with someone to run it.
            [
              { "id": "taken:entity/odo", "$from": "aidyn:entity/0x0205", "name": "Odo" },
              { "id": "taken:shop/odo", "shopkeeper": "taken:entity/odo", "stock": [{ "item": "aidyn:item/0x0112" }, { "item": "taken:item/pin" }] },
              { "patch": "aidyn:spell/0x0303", "stamina": 7, "effects": { "$append": [{ "type": "heal", "low": 1 }] } },
            ]
            """, "write", "--to", "records/odo.json", "-m", "taken");
        // It's made, and says what it's still without.
        Assert.Equal(ModTool.HasProblems, ended);
        Assert.Contains("taken:item/pin names a record no plugin has", said, StringComparison.Ordinal);
        Does("make", "taken:item/pin", "Odo's Pin", "--from", "aidyn:item/0x0719", "price=5", "-m", "taken");
        Assert.Contains("\"$append\"", File("taken", "records/odo.json"), StringComparison.Ordinal);
        Assert.Contains("taken:shop/odo", File("taken", "records/odo.json"), StringComparison.Ordinal);

        // A patch of a patch changes only what it says, and is merged into what the mod has.
        Assert.Equal(ModTool.Fine, Run("""{ "patch": "aidyn:spell/0x0303", "stamina": 8 }""", "write", "-", "-m", "taken").Ended);
        Assert.Matches("""(?s)^.*"stamina": 8.*\$append.*$""", File("taken", "records/odo.json"));
        Does("remove", "aidyn:spell/0x0303", "effects[1]", "-m", "taken");
        Does("revert", "aidyn:spell/0x0303", "stamina", "-m", "taken");
        Assert.DoesNotContain("0x0303", File("taken", "records/odo.json"), StringComparison.Ordinal);

        Does("set", "taken:entity/odo", "body.scale=1.1", "name=Odo the Tinker", "-m", "taken");
        Assert.Contains("\"name\": \"Odo the Tinker\"", File("taken", "records/odo.json"), StringComparison.Ordinal);
        Assert.Contains("Not saved", Does("set", "taken:item/pin", "price=6", "--dry", "-m", "taken"), StringComparison.Ordinal);
        Assert.Contains("price", File("taken", "records/items.json"), StringComparison.Ordinal);
        Assert.Contains("\"price\": 5", File("taken", "records/items.json"), StringComparison.Ordinal);

        // What's handed over can't be another's record whole, or no record at all.
        Assert.Contains("say \"patch\"", Run("""{ "id": "aidyn:spell/0x0303", "stamina": 8 }""", "write", "-m", "taken").Said, StringComparison.Ordinal);
        Assert.Contains("The 2nd object", Run("""[{ "id": "taken:flag/a" }, { "label": "b" }]""", "write", "-m", "taken").Said, StringComparison.Ordinal);
        Assert.Contains("Line 1", Run("""{ "id": }""", "write", "-m", "taken").Said, StringComparison.Ordinal);
    }

    [Fact]
    public void ElementsAreAddedMovedRenamedAndTakenOut()
    {
        New("parts");
        // An element that's found by a number is given the next, and what it's called is said even by one line of many.
        var said = Run("""
            make parts:script/hello Hello mode=Conversation
            add parts:script/hello nodes Line text="--Who's there?" links=1
            add parts:script/hello nodes Line effect={
              "op": "script.end" # not a comment, as it's in a text
            }
            """.Replace(" # not a comment, as it's in a text", "", StringComparison.Ordinal), "run", "-m", "parts").Said;
        Assert.Contains("Added nodes[1]: Line → End the script\nDid all 3.\n", said, StringComparison.Ordinal);
        Assert.Contains("No problems.", said, StringComparison.Ordinal);
        Assert.Contains("[0] --Who's there?\nIt ends.", Does("talk", "parts:script/hello", "-m", "parts"), StringComparison.Ordinal);
        Does("rename", "parts:script/hello", "nodes[1]", "40", "-m", "parts");
        Assert.Equal("[40]", Does("show", "parts:script/hello", "nodes[0].links", "-m", "parts").Trim());

        // A list whose order counts.
        Does("make", "parts:trigger/start", "on=game.started", "-m", "parts");
        Does("add", "parts:trigger/start", "do", "party.addGold", "amount=5", "-m", "parts");
        Does("add", "parts:trigger/start", "do", """{ "op": "message.show", "text": "Off we go" }""", "--after", "first", "-m", "parts");
        Assert.Equal("message.show", JsonNode.Parse(Does("show", "parts:trigger/start", "do[0]", "--plain", "-m", "parts"))!["op"]!.ToString());
        Does("move", "parts:trigger/start", "do[0]", "1", "-m", "parts");
        Does("remove", "parts:trigger/start", "do[0]", "-m", "parts");
        Assert.Contains("message.show", Does("show", "parts:trigger/start", "-m", "parts"), StringComparison.Ordinal);

        // Someone else's chunk: what's added has a name of the mod's, and can be gone to by the end of it.
        var added = Does("add", "aidyn:chunk/0/I08", "objects", "savePoint", "position=20,-20.7,70", "radius=2", "-m", "parts");
        Assert.Contains("Added objects[parts:savePoint]", added, StringComparison.Ordinal);
        Does("rename", "aidyn:mapobject/0/I08/parts:savePoint", "shrine", "-m", "parts");
        Does("set", "aidyn:chunk/0/I08", "objects[shrine].radius=3", "-m", "parts");
        Assert.Contains("objects[parts:shrine]", Does("changes", "aidyn:chunk/0/I08", "-m", "parts"), StringComparison.Ordinal);
        Does("remove", "aidyn:mapobject/0/I08/parts:shrine", "-m", "parts");
        Assert.DoesNotContain("I08", Does("changes", "-m", "parts"), StringComparison.Ordinal);
        Assert.Contains("means nothing", Refuses("add", "parts:script/hello", "nodes", "Line", "text=x", "--after", "0", "-m", "parts"), StringComparison.Ordinal);
    }

    [Fact]
    public void ARecordIsRenamedWithWhatNamesIt()
    {
        New("names");
        Does("make", "names:flag/met", "Met", "-m", "names");
        Does("make", "names:trigger/start", "on=game.started", "-m", "names");
        Does("add", "names:trigger/start", "do", "flag.set", "flag=names:flag/met", "-m", "names");
        var said = Does("rename", "names:flag/met", "Seen", "-m", "names");
        Assert.Contains("Rename names:flag/met to seen. It's names:flag/seen.\n1 record that named it was changed too.", said, StringComparison.Ordinal);
        Assert.Contains("No problems.", said, StringComparison.Ordinal);
        Assert.Equal("names:flag/seen", JsonNode.Parse(Does("show", "names:trigger/start", "do[0]", "--plain", "-m", "names"))!["flag"]!.ToString());
        Assert.Contains("begin with names:flag/", Refuses("rename", "names:flag/seen", "names:item/seen", "-m", "names"), StringComparison.Ordinal);
        Assert.Contains("the base game's", Refuses("rename", "aidyn:flag/1", "one", "-m", "names"), StringComparison.Ordinal);
        Assert.Contains("needs an element's path", Refuses("rename", "names:flag/seen", "", "x", "-m", "names"), StringComparison.Ordinal);
    }

    /// <summary>Someone saves the same file while a command is at work, which is while it reads what it's handed: theirs stays, and it says what to do.</summary>
    [Fact]
    public void WhatSomeoneSavedMeanwhileIsntWrittenOver()
    {
        New("both");
        Does("make", "both:flag/a", "A", "-m", "both");
        var flags = Path.Combine(plugins.Folder, "both", "records", "flags.json");
        var said = new StringWriter { NewLine = "\n" };
        var ended = ModTool.Run(["run", "-m", "both"], new Meanwhile("set both:flag/a label=Mine", () => System.IO.File.WriteAllText(flags, """[{ "id": "both:flag/a", "label": "Theirs" }]""")),
            said, said, plugins.Folder, AppContext.BaseDirectory);
        Assert.Equal(ModTool.Refused, ended);
        Assert.Contains("Nothing was saved, as something else has changed records/flags.json", said.ToString(), StringComparison.Ordinal);
        Assert.Contains("Run it again", said.ToString(), StringComparison.Ordinal);
        Assert.Contains("Theirs", System.IO.File.ReadAllText(flags), StringComparison.Ordinal);
        Does("set", "both:flag/a", "label=Mine", "-m", "both");
        Assert.Contains("Mine", System.IO.File.ReadAllText(flags), StringComparison.Ordinal);
    }

    private sealed class Meanwhile(string text, Action act) : StringReader(text)
    {
        public override string ReadToEnd()
        {
            act();
            return base.ReadToEnd();
        }
    }

    /// <summary>What the editor's map puts down and moves, by command: whole, on the ground, and into another chunk with what names it.</summary>
    [Fact]
    public void ThingsArePlacedOnTheMapAndMoved()
    {
        New("placer");
        string Placed(params string[] args) => Does([.. args, "--mod", "placer"]);
        Placed("make", "placer:entity/odo", "Odo", "--from", "aidyn:entity/0x022F");
        Assert.Contains("--says", Refuses("place", "placer:entity/odo", "I08", "17,77", "--mod", "placer"), StringComparison.Ordinal);
        Assert.Contains("aidyn:mapobject/0/I08/placer:odo", Placed("place", "placer:entity/odo", "I08", "17,77", "--says", "aidyn:script/0x0372"), StringComparison.Ordinal);
        Assert.Contains("[17, -20.7, 77]", Placed("near", "aidyn:mapobject/0/I08/placer:post", "--within", "1"), StringComparison.Ordinal);
        var said = Placed("put", "aidyn:mapobject/0/I08/placer:odo", "J08", "8,90");
        Assert.Contains("aidyn:mapobject/0/J08/placer:odo now", said, StringComparison.Ordinal);
        Assert.Contains("\"home\": \"aidyn:mapobject/0/J08/placer:post\"", Placed("show", "aidyn:mapobject/0/J08/placer:odo", "--plain"), StringComparison.Ordinal);
        Assert.Contains("placer:chest_look", Placed("place", "aidyn:item/0x0700", "K08", "76,48"), StringComparison.Ordinal);
        Placed("put", "aidyn:mapobject/0/K08/placer:chest", "--turn", "90");
        Placed("put", "aidyn:mapobject/0/J08/placer:odo", "--turn", "45");
        Assert.Contains("\"facing\": [-1, 0, 0]", Placed("show", "aidyn:mapobject/0/J08/placer:odo", "--plain"), StringComparison.Ordinal);
        Placed("set", "aidyn:mapobject/0/J08/placer:odo", "pose.request=aidyn:request/4", "pose.start=0.2", "pose.stop=0.7");
        Assert.Contains("\"pose\": { \"request\": \"aidyn:request/4\", \"start\": 0.2, \"stop\": 0.7 }", Placed("show", "aidyn:mapobject/0/J08/placer:odo", "--plain"), StringComparison.Ordinal);
        Assert.DoesNotContain("Worth a look", Placed("check"), StringComparison.Ordinal);
        Assert.Contains("model has no Dying", Placed("set", "aidyn:mapobject/0/J08/placer:odo", "pose={ \"request\": \"aidyn:request/9\" }"), StringComparison.Ordinal);
        Assert.Contains("no way to face", Refuses("put", "aidyn:mapobject/0/J08/placer:post", "--turn", "90", "--mod", "placer"), StringComparison.Ordinal);
        Placed("place", "aidyn:entity/0x026E", "I08", "20,74", "--fights");
        Assert.Contains("stays in", Refuses("put", "aidyn:mapobject/0/I08/18", "J08", "8,90", "--mod", "placer"), StringComparison.Ordinal);
        Assert.Contains("isn't a record's ID", Refuses("place", "lamp", "I08", "20,74", "--mod", "placer"), StringComparison.Ordinal);
        // A refusal is all that's said, whatever had been done by then.
        var before = File("placer", "records/chunks/0/K08.json");
        Assert.StartsWith("There's more than it takes: too many", Refuses("place", "placer:entity/odo", "K08", "70,48", "too", "many", "--says", "aidyn:script/0x0372", "--mod", "placer"), StringComparison.Ordinal);
        Assert.Equal(before, File("placer", "records/chunks/0/K08.json"));
    }

    /// <summary>Pictures and models are brought in by command, as new ones and in place of the base's, used, and taken out again.</summary>
    [Fact]
    public void PicturesAndModelsAreBroughtIn()
    {
        New("artful");
        var art = Path.Combine(plugins.Folder, "artful", "art");
        Directory.CreateDirectory(art);
        System.IO.File.WriteAllBytes(Path.Combine(art, "Red Hat.png"), TestArt.Png(64, 64));
        System.IO.File.WriteAllBytes(Path.Combine(art, "hut.glb"), TestArt.Hut());
        System.IO.File.WriteAllBytes(Path.Combine(art, "torn.png"), TestArt.Png(64, 64)[..90]);
        string Assets(string name) => Path.Combine(plugins.Folder, "artful", "assets", name);

        Assert.Contains("artful:image/red_hat", Does("bring", Path.Combine(art, "Red Hat.png"), "-m", "artful"), StringComparison.Ordinal);
        Does("bring", Path.Combine(art, "hut.glb"), "artful:scene/hut", "-m", "artful");
        Does("make", "artful:item/hat", "Red Hat", "--from", "aidyn:item/0x0719", "icon=artful:image/red_hat", "model=artful:scene/hut", "-m", "artful");
        Assert.Contains("artful:item/hat", Does("links", "artful:scene/hut", "-m", "artful"), StringComparison.Ordinal);
        Assert.Contains("No problems", Does("check", "-m", "artful"), StringComparison.Ordinal);

        // One of the base's is put back by reverting it.
        Does("bring", Path.Combine(art, "Red Hat.png"), "aidyn:image/0x0108", "-m", "artful");
        Assert.True(System.IO.File.Exists(Assets("aidyn/image/0x0108.png")));
        Assert.Contains("assets/aidyn/image/0x0108.png", Does("changes", "-m", "artful"), StringComparison.Ordinal);
        Does("revert", "aidyn:image/0x0108", "-m", "artful");
        Assert.False(System.IO.File.Exists(Assets("aidyn/image/0x0108.png")));

        Assert.Contains("cut short", Refuses("bring", Path.Combine(art, "torn.png"), "-m", "artful"), StringComparison.Ordinal);
        Refuses("bring", Path.Combine(art, "hut.glb"), "artful:image/hut", "-m", "artful");
        // One that's still named is taken out, and the check says what misses it.
        var (ended, said) = Run("", "remove", "artful:scene/hut", "-m", "artful");
        Assert.Equal(ModTool.HasProblems, ended);
        Assert.Contains("artful:scene/hut names an asset no plugin has", said, StringComparison.Ordinal);
        Assert.Contains("No problems", Does("remove", "artful:item/hat", "-m", "artful"), StringComparison.Ordinal);
    }

    /// <summary>A model of the mod's own is placed solid, moved along the ground and not onto itself, and is ground for what's placed on it.</summary>
    [Fact]
    public void AModelOfTheModsOwnIsPlacedSolid()
    {
        New("solid");
        var file = Path.Combine(plugins.Folder, "solid", "hut.glb");
        System.IO.File.WriteAllBytes(file, TestArt.Hut());
        Does("bring", file, "solid:scene/hut", "-m", "solid");
        float Height(string id)
        {
            var objects = JsonNode.Parse(File("solid", "records/chunks/0/I08.json"))!["objects"]!.AsArray();
            return objects.Single(o => o!["index"]!.ToString() == id)!["position"]![1]!.GetValue<float>();
        }

        var said = Does("place", "solid:scene/hut", "I08", "17,77", "-m", "solid");
        Assert.Contains("It's solid.", said, StringComparison.Ordinal);
        var hut = ObjectId().Match(said).Value;
        var key = hut.Split('/')[^1];
        var ground = Height(key);
        Does("put", hut, "I08", "17.5,77", "-m", "solid");
        Assert.Equal(ground, Height(key), 0.5);
        var point = ObjectId().Match(Does("place", "savePoint", "I08", "17.5,77", "-m", "solid")).Value.Split('/')[^1];
        Assert.Equal(Height(key) + 4, Height(point), 0.1);
        Assert.DoesNotContain("It's solid", Does("place", "aidyn:scene/0x0B5C", "I08", "22,80", "-m", "solid"), StringComparison.Ordinal);
        Assert.Contains("No problems", Does("check", "-m", "solid"), StringComparison.Ordinal);
        // The other tests ask about the ground with everything here installed.
        Directory.Delete(Path.Combine(plugins.Folder, "solid"), recursive: true);
    }

    [GeneratedRegex(@"aidyn:mapobject/0/I08/solid:\w+")]
    private static partial Regex ObjectId();

    /// <summary>A composed shot goes out with everything in it and never into the mod, and its camera's move comes back by itself, for the shot it was written out of or the one that's said.</summary>
    [Fact]
    public void AShotsCameraIsMovedInBlender()
    {
        New("filmed");
        var (ended, said) = Run("""
            [ { "id": "filmed:shot/hut", "place": { "chunk": "aidyn:chunk/6/E03" }, "cast": [ { "key": "guard", "entity": "aidyn:entity/0x0206", "path": [ { "tick": 0, "position": [4.4, 0, 7] } ] } ],
                "camera": { "path": [ { "tick": 1, "position": [2, 1, 7], "aimAt": "guard" } ] } },
              { "id": "filmed:flag/seen", "label": "seen" },
              { "id": "filmed:cinematic/hut", "name": "Hut", "done": "filmed:flag/seen", "shots": [ { "shot": "filmed:shot/hut", "length": 123 } ] } ]
            """, "write", "-m", "filmed");
        Assert.True(ended == ModTool.Fine, said);
        var art = Path.Combine(Path.GetDirectoryName(plugins.Folder)!, "art-" + Path.GetFileName(plugins.Folder));
        Directory.CreateDirectory(art);
        try
        {
            string At(string name) => Path.Combine(art, name);
            Assert.Contains("which a mod must never have", Refuses("model", "filmed:shot/hut", Path.Combine(plugins.Folder, "filmed", "hut.glb"), "-m", "filmed"), StringComparison.Ordinal);
            Assert.Contains("for 120 ticks", Does("model", "filmed:shot/hut", At("hut.glb"), "-m", "filmed"), StringComparison.Ordinal);
            Refuses("bring", At("hut.glb"), "filmed:scene/hut", "-m", "filmed");

            var made = new BlenderFile(System.IO.File.ReadAllBytes(At("hut.glb"))).Without();
            made.Animate("Crane", [(ShotModel.Camera, "translation", [1 / 60f, 2], [2, 1, 7, 2, 3, 7])]);
            System.IO.File.WriteAllBytes(At("crane.glb"), made.Save());
            Assert.Contains("which the camera of filmed:shot/hut goes by", Does("bring", At("crane.glb"), "-m", "filmed"), StringComparison.Ordinal);
            Assert.Contains("filmed:cameramove/crane", Does("show", "filmed:shot/hut", "camera", "-m", "filmed"), StringComparison.Ordinal);
            Assert.Contains("Changed filmed:cameramove/crane", Does("bring", At("crane.glb"), "filmed:cameramove/crane", "--shot", "filmed:shot/hut", "-m", "filmed"), StringComparison.Ordinal);
            Refuses("bring", At("crane.glb"), "--camera", "other", "-m", "filmed");
            Refuses("bring", At("crane.glb"), "--shot", "filmed:cinematic/hut", "-m", "filmed");
            Assert.Contains("No problems", Does("check", "-m", "filmed"), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(art, true);
        }
    }

    /// <summary>The town guard is written out, a fall made for him is brought back, and he's given it and lies there by it.</summary>
    [Fact]
    public void AnAnimationIsMadeForOneOfTheGamesModels()
    {
        New("moves");
        var art = Path.Combine(plugins.Folder, "moves", "art");
        Directory.CreateDirectory(art);
        string At(string name) => Path.Combine(art, name);

        Assert.Contains("never goes in a mod", Does("help", "model"), StringComparison.Ordinal);
        Does("model", "aidyn:entity/0x0206", At("guard.glb"));
        Refuses("model", "aidyn:item/0x0719", At("hat.glb"));
        // As it was written out there's nothing new in it, and it's no model for the mod to have.
        Refuses("bring", At("guard.glb"), "-m", "moves");
        Refuses("bring", At("guard.glb"), "moves:scene/guard", "-m", "moves");

        var made = new BlenderFile(System.IO.File.ReadAllBytes(At("guard.glb")));
        made.Animate("Fall", GuardFall.Channels(made));
        System.IO.File.WriteAllBytes(At("fall.glb"), made.Save());
        Assert.Contains("moves:animation/fall", Does("bring", At("fall.glb"), "-m", "moves"), StringComparison.Ordinal);
        made.Animate("Sway", [("transform 21", "rotation", [0, 1], [0, 0, 0, 1, 0.5f, 0, 0, 0.8660254f])]);
        System.IO.File.WriteAllBytes(At("two.glb"), made.Save());
        var which = Refuses("bring", At("two.glb"), "-m", "moves");
        Assert.Contains("Fall", which, StringComparison.Ordinal);
        Assert.Contains("Sway", which, StringComparison.Ordinal);
        Assert.Contains("moves:animation/sway", Does("bring", At("two.glb"), "moves:animation/sway", "--animation", "Sway", "-m", "moves"), StringComparison.Ordinal);

        var (ended, said) = Run("""
            { "patch": "aidyn:actor/0x2A58", "states": [
              { "index": "moves:fall", "animation": "moves:animation/fall", "branches": [{ "chance": 100, "state": 0 }] },
              { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": "moves:fall" }] } } ] }
            """, "write", "-m", "moves");
        Assert.True(ended == ModTool.Fine, said);
        Assert.Contains("aidyn:actor/0x2A58", Does("links", "moves:animation/fall", "-m", "moves"), StringComparison.Ordinal);
        Assert.Contains("No problems", Does("check", "-m", "moves"), StringComparison.Ordinal);
    }

    /// <summary>The guide that help prints is the doc, and the commands it and the docs name are there.</summary>
    [Fact]
    public void TheGuideNamesCommandsThereAre()
    {
        var help = Does("help");
        Assert.Contains("# Making a mod by command", help, StringComparison.Ordinal);
        var names = ModTool.Verbs.Select(v => v.Name).ToHashSet();
        Assert.Empty(CommandIn().Matches(help).Select(m => m.Groups[1].Value).Where(n => !names.Contains(n)).Distinct());
        foreach (var verb in ModTool.Verbs)
        {
            Assert.Contains($"  {verb.Name}", help, StringComparison.Ordinal);
            var more = Does("help", verb.Name);
            Assert.Empty(CommandIn().Matches(more).Select(m => m.Groups[1].Value).Where(n => !names.Contains(n)).Distinct());
        }
        // The examples of what's in records are of records there are.
        var set = PluginSet.Load([Path.Combine(plugins.Folder, BasePlugin.Folder)]);
        foreach (Match id in BaseIds().Matches(help + string.Join('\n', ModTool.Verbs.Select(v => v.More))))
            Assert.True(id.Value.StartsWith("aidyn:mapobject/", StringComparison.Ordinal) || Who.Is(Id(id.Value)) || set.Contains(Id(id.Value)) || AssetCheck.ExtensionOf(Id(id.Value).Type) is { } file && set.FindAsset(Id(id.Value), file) is not null, id.Value);
    }

    /// <summary>A horn from its file to a script that blows it, and a theme in place of the title's.</summary>
    [Fact]
    public void AHornIsBroughtInCheckedChangedAndGivenBack()
    {
        New("horns");
        var from = Directory.CreateDirectory(Path.Combine(plugins.Folder, "horns", "art")).FullName;
        System.IO.File.WriteAllBytes(Path.Combine(from, "horn.wav"), TestSound.Wav(44100, 1, 44100, TestSound.Tone(440, 44100)));
        System.IO.File.WriteAllBytes(Path.Combine(from, "theme.ogg"), TestSound.Ogg("loop"));
        System.IO.File.WriteAllBytes(Path.Combine(from, "horn.mp3"), [1]);
        Assert.Contains("horns:sequence/horn", Does("bring", Path.Combine(from, "horn.wav"), "-m", "horns"), StringComparison.Ordinal);
        Does("bring", Path.Combine(from, "theme.ogg"), "aidyn:sequence/0x0632", "-m", "horns");
        Assert.Contains("OGG Vorbis", Refuses("bring", Path.Combine(from, "horn.mp3"), "-m", "horns"), StringComparison.Ordinal);
        Assert.Contains("horns:sequence/horn", Does("find", "horn", "--type", "sequence", "-m", "horns"), StringComparison.Ordinal);
        Assert.Contains("No problems.", Does("check", "-m", "horns"), StringComparison.Ordinal);
        Does("set", "horns:sequence/horn", "recording.volume=0.5", "-m", "horns");
        // Saved over by hand, and quieter: it's heard, and said.
        System.IO.File.WriteAllBytes(Path.Combine(plugins.Folder, "horns", "assets", "horns", "sequence", "horn.wav"), TestSound.Wav(44100, 1, 44100, TestSound.Tone(440, 44100, 0.05)));
        Assert.Contains("horns:sequence/horn", Does("check", "-m", "horns"), StringComparison.Ordinal);
        Does("revert", "aidyn:sequence/0x0632", "-m", "horns");
        Assert.False(System.IO.File.Exists(Path.Combine(plugins.Folder, "horns", "assets", "aidyn", "sequence", "0x0632.ogg")));
    }

    [GeneratedRegex(@"(?:hbht-cli mod|^ +mod|`mod) ([a-z]+)", RegexOptions.Multiline)]
    private static partial Regex CommandIn();

    [GeneratedRegex(@"aidyn:[a-z]+/[0-9A-Za-z_/]+")]
    private static partial Regex BaseIds();
}
