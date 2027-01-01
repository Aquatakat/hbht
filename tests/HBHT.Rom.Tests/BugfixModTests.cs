using System.Numerics;
using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Movement;
using HBHT.Core.Playthrough;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>The bugfix mod that the importer writes beside the base plugin (docs/systems/bugfix-mod.md), over NA 1.0's import: that it loads clean, and that what it changes plays out.</summary>
public sealed class BugfixModTests(Na10Import fixture, ITestOutputHelper output)
{
    private static readonly RecordId Brenna = Entity(0x0243), Niesen = Entity(0x024A), Rheda = Entity(0x024C), Arturo = Entity(0x0240), Abrecan = Entity(0x023E), Becan = Entity(0x0242), Godric = Entity(0x0248),
        Keelin = Entity(0x0249), MakeRoom = RecordId.Parse("fixes:script/make_room");

    private PluginSet Plugins => fixture.Data.Fixed;

    /// <summary>The recruiting scenes, by who joins.</summary>
    public static TheoryData<int, int> Scenes => new()
    {
        { 0x0382, 0x0249 }, { 0x0383, 0x0240 }, { 0x039F, 0x0242 }, { 0x0404, 0x0240 }, { 0x0410, 0x0249 }, { 0x045E, 0x0241 }, { 0x045F, 0x0246 }, { 0x0472, 0x024A }, { 0x04EA, 0x0247 }, { 0x0518, 0x024C },
        { 0x0527, 0x023E }, { 0x0529, 0x0248 },
    };

    [Fact]
    public void ItLoadsCleanOverTheImport()
    {
        var report = Plugins.Validate(unread: false);
        Assert.True(report.IsClean, report.Describe());
        Assert.Empty(Plugins.Conflicts);
        Assert.Equal("{hitPoints} Total Hit Points", (string?)Plugins.GetJson(RecordId.Parse("aidyn:combat/0"))!["text"]!["aura"]!["hitPoints"]);
    }

    /// <summary>What the importer writes comes before anyone's mods, whatever they're called, so that a mod's change to the same field is the one that holds.</summary>
    [Fact]
    public void ItLoadsBeforeOtherMods()
    {
        using var temp = new TempPlugins();
        var early = temp.Mod("a_mod", """[{ "patch": "aidyn:combat/0", "text": { "aura": { "hitPoints": "{hitPoints} HP" } } }]""");
        var order = PluginSet.LoadOrder([Plugin.Open(early), .. ImporterMods.All.Reverse().Select(id => Plugin.Open(ImporterMods.DirectoryFor(fixture.Data.Dir, id)))], [], new LostRecords());
        Assert.Equal(["fixes", "restored", "a_mod"], order.Select(p => p.Manifest.Id));
    }

    /// <summary>Either goes without the other: each loads clean over the base alone, and what one has is only its own.</summary>
    [Fact]
    public void EachGoesWithoutTheOther()
    {
        foreach (var id in ImporterMods.All)
        {
            var set = PluginSet.Load([fixture.Data.Dir, ImporterMods.DirectoryFor(fixture.Data.Dir, id)]);
            var report = set.Validate(unread: false);
            Assert.True(report.IsClean, report.Describe());
            var other = ImporterMods.All.Single(o => o != id);
            Assert.All(ImporterMods.All, of => Assert.Equal(of == id, set.All<FlagRecord>().Any(f => f.Id.Namespace == of)));
            Assert.DoesNotContain($"{other}:", string.Concat(Directory.GetFiles(ImporterMods.DirectoryFor(fixture.Data.Dir, id), "*.json", SearchOption.AllDirectories).Select(File.ReadAllText)), StringComparison.Ordinal);
        }
    }

    /// <summary>A folder called fixes or restored that the importer didn't write is someone's mod, and an import leaves it and the base plugin there as they are.</summary>
    [Theory]
    [InlineData("fixes")]
    [InlineData("restored")]
    public void AModOfSomeonesInItsPlaceIsntTaken(string id)
    {
        using var temp = new TempPlugins();
        var theirs = temp.Mod(id, "[]");
        var thrown = Assert.Throws<InvalidDataException>(() => BaseImporter.Import(TestRoms.Get(RomVersionId.Na10), Path.Combine(temp.Root, BasePlugin.Folder)));
        Assert.Contains("didn't write", thrown.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(theirs, "records", "mod.json")));
        Assert.False(Directory.Exists(Path.Combine(temp.Root, BasePlugin.Folder)));
    }

    /// <summary>Goes the way through a scene that has the party asked to make room, and then has one of those asked leave, or none.</summary>
    private sealed class Asked(ScriptRecord scene, RecordId? goes) : IConversationPolicy
    {
        private readonly Dictionary<int, int> _far = Far(scene);

        public int ReadTicks => 0;

        public int Choose(ChoiceContext page)
        {
            if (page.Script.Id != scene.Id)
                return page.Script.NodeAt(0)!.Condition is ScriptOp.CheckMember { Entity: var asked } && asked == goes ? 0 : 1;
            var choices = page.Page.Choices;
            return Enumerable.Range(0, choices.Count).MinBy(i => _far.GetValueOrDefault(choices[i].Node, int.MaxValue));
        }

        // How far each node is from the line that runs the shared script.
        private static Dictionary<int, int> Far(ScriptRecord scene)
        {
            var asks = scene.Nodes.Single(n => n.Effect is ScriptOp.ScriptCall).Index;
            var far = new Dictionary<int, int> { [asks] = 0 };
            for (var waiting = new Queue<int>([asks]); waiting.TryDequeue(out var at);)
            {
                foreach (var from in scene.Nodes.Where(n => (n.Links ?? []).Contains(at) && far.TryAdd(n.Index, far[at] + 1)))
                    waiting.Enqueue(from.Index);
            }
            return far;
        }
    }

    private (HeadlessHost Host, List<(string Script, string Who, string Text)> Said) Play(int script, RecordId? goes, params RecordId[] companions)
    {
        var record = Plugins.Get<ScriptRecord>(Script(script));
        var (_, map, staged) = fixture.Data.Of<ScriptObject>().First(s => s.Object.Plays == record.Id);
        var host = HeadlessHost.NewGame(Plugins);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        foreach (var companion in companions)
            Assert.True(host.Game.AddMember(companion), companion.ToString());
        host.Conversations = new Asked(record, goes);
        host.Session.Cue(record, new ScriptStart(staged.Marks), staged.Stage ?? map.Id);
        List<(string, string, string)> said = [];
        CutScene? scene = null;
        ScriptLine? last = null;
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            scene ??= h.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().LastOrDefault()?.Scene is { } s && s.Runner.Script.Id == record.Id ? s : null;
            if (scene?.Runner.Page is { } page && page.Line != last)
            {
                last = page.Line;
                said.Add((scene.Runner.Playing.Id.Key, last.Speaker?.Key ?? "", last.Text));
            }
            return scene is { Over: true };
        }, 120_000));
        foreach (var line in said)
            output.WriteLine(line.ToString());
        Assert.Null(scene!.Runner.Ending!.Fault);
        Assert.Empty(scene.Problems);
        Assert.Empty(host.Warnings);
        return (host, said);
    }

    /// <summary>In every recruiting scene a full party is asked by the one script, the one who goes makes room, and who it's about joins. Only those who are there come on.</summary>
    [Theory]
    [MemberData(nameof(Scenes))]
    public void InEverySceneWhoeverGoesMakesRoom(int script, int joins)
    {
        var joiner = Entity(joins);
        // Arturo or Keelin stands in where the joiner is one of them.
        RecordId[] party = [Brenna, joiner == Abrecan ? Keelin : Abrecan, joiner == Godric ? Arturo : Godric];
        var (host, said) = Play(script, party[2], party);
        Assert.Equal([Ids.Alaron, Brenna, party[1], joiner], host.Game.Party.Members.Select(m => m.Entity));
        Assert.Contains(said, l => l.Script.StartsWith("ask_", StringComparison.Ordinal) && l.Who == party[2].Key);
        // Dougal and Niesen are asked for with words of their own, by flags that are only up while they are.
        Assert.All(new[] { "asked_for_dougal", "asked_for_niesen" }, f => Assert.False(host.Game.Flags.IsSet(RecordId.Parse($"fixes:flag/{f}"))));
    }

    /// <summary>If no one goes, no one joins. Niesen's asks again until someone does, as the original's does.</summary>
    [Theory]
    [MemberData(nameof(Scenes))]
    public void InEverySceneWhereNoOneGoesNoOneJoins(int script, int joins)
    {
        var joiner = Entity(joins);
        if (joiner == Niesen)
            return;
        RecordId[] party = [Brenna, joiner == Abrecan ? Keelin : Abrecan, joiner == Godric ? Arturo : Godric];
        var (host, said) = Play(script, null, party);
        Assert.Equal([Ids.Alaron, .. party], host.Game.Party.Members.Select(m => m.Entity));
        Assert.Equal(3, said.Where(l => l.Script.StartsWith("ask_", StringComparison.Ordinal)).Select(l => l.Script).Distinct().Count());
    }

    /// <summary>A mod's companion is asked in the base game's own scenes, by adding the script that asks them to the list.</summary>
    [Fact]
    public void AModsCompanionIsAskedInTheGamesOwnScenes()
    {
        using var temp = new TempPlugins();
        var mod = temp.Add("tam", ["aidyn", "fixes"], ("mod.json", """
            [{ "id": "tam:script/ask_tam", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:entity/0x0239" }, "links": [1] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:entity/0x0239", "text": "For {subject}? Gladly.", "effect": { "op": "script.end" } } ] },
             { "patch": "fixes:script/make_room", "nodes": [{ "index": 0, "effect": { "scripts": { "$append": ["tam:script/ask_tam"] } } }] }]
            """));
        var set = PluginSet.Load([fixture.Data.Dir, ImporterMods.DirectoryFor(fixture.Data.Dir, ImporterMods.Fixes), mod]);
        Assert.True(set.Validate(unread: false).IsClean, set.Validate(unread: false).Describe());
        Assert.Empty(set.Conflicts);
        var call = Assert.IsType<ScriptOp.ScriptCall>(set.Get<ScriptRecord>(MakeRoom).NodeAt(0)!.Effect);
        Assert.Equal((12, "tam:script/ask_tam"), (call.Scripts.Count, call.Scripts[^1].ToString()));
    }

    /// <summary>Whoever the original's scenes could have leave still can, in every scene, and none of the ways through one ends in a fault, nor are there so many that the bot can't see them all where it could.</summary>
    [Fact]
    public void NoWayThroughASceneIsLost()
    {
        static (HashSet<string> Leavers, List<string> Faults, bool Truncated) Ways(PluginSet set, int script)
        {
            var found = new ScriptWays(set, new FlagModel(set), new Core.Events.Triggers(set)).Explore(set.Get<ScriptRecord>(Script(script)));
            return ([.. found.Ways.Where(w => w.Effects.Any(e => e is Join)).SelectMany(w => w.Effects.OfType<Leave>()).Select(l => l.Entity.Key)], [.. found.Ways.Select(w => w.Fault).OfType<string>()], found.Truncated);
        }
        var scenes = Scenes.Select(s => s.Data.Item1).ToList();
        var said = new string[scenes.Count];
        Parallel.For(0, scenes.Count, i =>
        {
            var (was, now) = (Ways(fixture.Data.Set, scenes[i]), Ways(Plugins, scenes[i]));
            said[i] = $"0x{scenes[i]:X4}: {string.Join(' ', was.Leavers.Except(now.Leavers))}|{string.Join(' ', now.Faults)}{(now.Truncated && !was.Truncated ? " too many" : "")}";
            Assert.NotEmpty(was.Leavers);
        });
        Assert.Equal(scenes.Select(s => $"0x{s:X4}: |"), said);
    }

    // ---- Becan ------------------------------------------------------------------------------------------------------------

    private static readonly RecordId Waits = RecordId.Parse("fixes:flag/becan_waits"), Inn = RecordId.Parse("aidyn:chunk/8/C05");

    /// <summary>Becan waits at the inn only once he has joined, left, and Shamsuk is beaten, and never while he's with the party or dead.</summary>
    [Fact]
    public void BecanWaitsAtTheInnOnceHeHasLeft()
    {
        var game = GameState.NewGame(Plugins);
        Assert.False(game.Flags.IsSet(Waits));
        Assert.True(game.AddMember(Becan));
        game.RemoveMember(Becan);
        Assert.False(game.Flags.IsSet(Waits));
        game.Flags.Set(Flag(458), true);
        Assert.True(game.Flags.IsSet(Waits));
        Assert.True(game.AddMember(Becan));
        Assert.False(game.Flags.IsSet(Waits));
        game.RemoveMember(Becan);
        Assert.True(game.Flags.IsSet(Waits));
        game.Flags.Set(Flag(618), true);
        Assert.False(game.Flags.IsSet(Waits));
    }

    /// <summary>He joins again each time he's asked, with room or once someone makes it, and waits on where no one does.</summary>
    [Fact]
    public void BecanJoinsAgainEachTimeAtTheInn()
    {
        var game = GameState.NewGame(Plugins);
        game.Flags.Set(Flag(458), true);
        for (var time = 0; time < 3; time++)
        {
            game.AddMember(Becan);
            game.RemoveMember(Becan);
            var said = Talk(game, null);
            Assert.True(game.Party.Contains(Becan), $"time {time}: {string.Join(" / ", said)}");
        }
        game.RemoveMember(Becan);
        foreach (var companion in new[] { Brenna, Abrecan, Godric })
            Assert.True(game.AddMember(companion));
        Assert.Contains(Talk(game, null), l => l.Contains("wait here a bit longer", StringComparison.Ordinal));
        Assert.False(game.Party.Contains(Becan));
        Talk(game, Godric);
        Assert.Equal([Ids.Alaron, Brenna, Abrecan, Becan], game.Party.Members.Select(m => m.Entity));
    }

    private List<string> Talk(GameState game, RecordId? goes)
    {
        var script = Plugins.Get<ChunkRecord>(Inn).Objects.OfType<NpcObject>().Single(n => n.Entity == Becan && n.Enabled?.Flag == Waits).Script!;
        var runner = game.RunScript(Plugins.Get<ScriptRecord>(script), new CueLog());
        runner.Start();
        List<string> said = [];
        for (var pages = 0; runner.Status != ScriptStatus.Ended; pages++)
        {
            Assert.True(pages < 200, "The talk doesn't end.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.Resume();
                continue;
            }
            said.Add(runner.Page!.Line.Text);
            if (runner.Page.Choices.Count == 0)
                runner.Continue();
            else
                runner.Choose(runner.Playing.NodeAt(0)!.Condition is ScriptOp.CheckMember { Entity: var asked } && asked != goes ? 1 : 0);
        }
        Assert.Null(runner.Ending!.Fault);
        foreach (var line in said)
            output.WriteLine(line);
        return said;
    }

    /// <summary>There's floor under him, with room for a body, and no one else's place is on it.</summary>
    [Fact]
    public void BecanHasAPlaceToStand()
    {
        var chunk = Plugins.Get<ChunkRecord>(Inn);
        var becan = chunk.Objects.OfType<NpcObject>().Single(n => n.Enabled?.Flag == Waits);
        Assert.All(chunk.Objects.OfType<NpcObject>().Where(n => n != becan), n => Assert.True(Vector3.Distance(n.Position, becan.Position) > 2, $"{n.Index}"));
        var set = Plugins.Get<MapSetRecord>(chunk.MapSet);
        var at = set.Origin(chunk) + becan.Position;
        Assert.True(new Footing(Plugins, set).Under(at, at.Y).Holds);
        Assert.Contains(chunk.Objects.OfType<WanderNodeObject>(), n => chunk.ObjectId(n.Index) == becan.Home && n.Position == becan.Position);
    }
}
