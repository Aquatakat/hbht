using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's recruiting scene over NA 1.0's import (docs/modding.md#a-companion), in three plugins: camp has the scene, in which Ivo would join, and the shared script it runs in a full party, which asks
/// each who's there to leave, in turn, and names no one. Tam's mod and Lil's each add theirs to it, and neither knows of the other.
/// </summary>
public sealed class RecruitingSceneTests(Na10Import fixture, CommandPlugins plugins, ITestOutputHelper output) : IClassFixture<CommandPlugins>, IDisposable
{
    private static readonly RecordId Tam = RecordId.Parse("tam:entity/tam"), Lil = RecordId.Parse("lil:entity/lil"), Ivo = RecordId.Parse("camp:entity/ivo"), Scene = RecordId.Parse("camp:script/ivo_joins"),
        Room = RecordId.Parse("camp:script/make_room");
    private static readonly RecordId Brenna = Entity(0x0243), Other = Entity(0x024C);

    /// <summary>Where it's staged: a script object of the import's in I08, with reference points beside it.</summary>
    private static readonly RecordId Stage = RecordId.Parse("aidyn:chunk/0/I08");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The first five reference points of the stage: the companions', Ivo's and the leader's.</summary>
    private int[] Marks => [.. fixture.Data.Chunk(Stage).Objects.OfType<ReferencePointObject>().Select(p => p.Mark).OfType<int>().Distinct().Take(5)];

    /// <summary>A companion of a mod's, who looks and fights as one of the base game's does.</summary>
    private string Companion(string mod, string key, string name, RecordId like)
    {
        var record = (JsonObject)fixture.Data.Set.GetJson(like)!.DeepClone();
        (record["id"], record["name"]) = ($"{mod}:entity/{key}", name);
        record["member"] = new JsonObject { ["joined"] = $"{mod}:flag/joined", ["left"] = $"{mod}:flag/left", ["died"] = $"{mod}:flag/died" };
        return $$"""{{record.ToJsonString()}}, { "id": "{{mod}}:flag/joined" }, { "id": "{{mod}}:flag/left" }, { "id": "{{mod}}:flag/died" }""";
    }

    private string Camp()
    {
        var marks = Marks;
        return $$"""
            [
              {{Companion("camp", "ivo", "Ivo", Entity(0x0239))}},
              { "id": "camp:script/make_room", "number": 0, "mode": "Conversation", "nodes": [ { "index": 0, "kind": "InTurn", "links": [] } ] },
              { "id": "camp:script/ivo_joins", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "camp:entity/ivo"], "nodes": [
                { "index": 0, "kind": "Case", "speaker": "camp:entity/ivo", "text": "Have you room for one more?", "condition": { "op": "check.partySize" }, "links": [1, 3], "setup": [
                  { "op": "actor.spawn", "entity": "hbht:who/leader", "mark": {{marks[4]}} }, { "op": "actor.spawn", "entity": "camp:entity/ivo", "mark": {{marks[3]}} },
                  { "op": "actor.spawn", "entity": "hbht:who/companion/1", "mark": {{marks[0]}} }, { "op": "actor.spawn", "entity": "hbht:who/companion/2", "mark": {{marks[1]}} },
                  { "op": "actor.spawn", "entity": "hbht:who/companion/3", "mark": {{marks[2]}} }, { "op": "camera.lookAt", "entity": "camp:entity/ivo" } ] },
                { "index": 1, "kind": "Line", "selects": { "min": 0, "max": 3 }, "speaker": "camp:entity/ivo", "text": "Then I'm with you.", "effect": { "op": "party.addMember", "entity": "camp:entity/ivo" }, "links": [2] },
                { "index": 2, "kind": "Line", "effect": { "op": "script.end" } },
                { "index": 3, "kind": "Line", "selects": { "min": 4 }, "effect": { "op": "script.call", "script": "camp:script/make_room", "about": "camp:entity/ivo" }, "links": [4] },
                { "index": 4, "kind": "Case", "speaker": "camp:entity/ivo", "text": "Well?", "condition": { "op": "check.partySize" }, "links": [1, 5] },
                { "index": 5, "kind": "Line", "selects": { "min": 4 }, "speaker": "camp:entity/ivo", "text": "Another time.", "effect": { "op": "script.end" } } ] },
            ]
            """;
    }

    /// <summary>A mod with a companion, and their lines in the shared script.</summary>
    private string Joins(string key, string name, RecordId like) => $$"""
        [
          {{Companion(key, key, name, like)}},
          { "patch": "camp:script/make_room", "nodes": [
            { "index": 0, "links": { "$append": ["{{key}}:here"] } },
            { "index": "{{key}}:here", "kind": "If", "condition": { "op": "check.member", "entity": "{{key}}:entity/{{key}}" }, "links": ["{{key}}:asks"] },
            { "index": "{{key}}:asks", "kind": "Menu", "speaker": "{{key}}:entity/{{key}}", "text": "Shall I make room for {subject}?", "links": ["{{key}}:go", "{{key}}:stay"] },
            { "index": "{{key}}:go", "kind": "Line", "speaker": "hbht:who/leader", "text": "If you would, {{name}}.", "links": ["{{key}}:bye"] },
            { "index": "{{key}}:bye", "kind": "Line", "speaker": "{{key}}:entity/{{key}}", "text": "Goodbye, then.", "effect": { "op": "party.removeMember", "entity": "{{key}}:entity/{{key}}" }, "links": ["{{key}}:gone"] },
            { "index": "{{key}}:gone", "kind": "Line", "effect": { "op": "script.end" } },
            { "index": "{{key}}:stay", "kind": "Line", "speaker": "hbht:who/leader", "text": "No, stay.", "links": [0] } ] }
        ]
        """;

    private PluginSet Three()
    {
        var set = fixture.Data.With(_temp, ("camp", Camp()), ("tam", Joins("tam", "Tam", Entity(0x024D))), ("lil", Joins("lil", "Lil", Entity(0x024D))));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        return set;
    }

    /// <summary>Has those who are to go do so, and the rest stay.</summary>
    private sealed class Take(RecordId? goes) : IConversationPolicy
    {
        public int ReadTicks => 0;

        public int Choose(ChoiceContext page) => page.Page.Line.Speaker == goes ? 0 : 1;
    }

    /// <summary>A new game in trek, with a party, and the scene come to.</summary>
    private (HeadlessHost Host, CutScene Scene, List<(string Script, string Who, string Text)> Said) Cued(PluginSet set, RecordId? goes, params RecordId[] companions)
    {
        var host = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        foreach (var companion in companions)
            Assert.True(host.Game.AddMember(companion), companion.ToString());
        host.Conversations = new Take(goes);
        host.Session.Cue(set.Get<ScriptRecord>(Scene), new ScriptStart(), Stage);
        CutScene? scene = null;
        Assert.Equal(HostRun.Done, host.RunUntil(h => (scene = h.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().LastOrDefault()?.Scene) is { Page: not null } s && s.Runner.Script.Id == Scene, 2_000));
        var said = new List<(string, string, string)>();
        return (host, scene!, said);
    }

    private void PlayOut(HeadlessHost host, CutScene scene, List<(string Script, string Who, string Text)> said)
    {
        ScriptLine? last = null;
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            if (scene.Runner.Page is { } page && page.Line != last)
            {
                last = page.Line;
                said.Add((scene.Runner.Playing.Id.Key, last.Speaker!.Value.ToString(), last.Text));
            }
            return scene.Over && h.PlayerHasControl;
        }, 30_000));
        foreach (var line in said)
            output.WriteLine(line.ToString());
        Assert.Null(scene.Runner.Ending!.Fault);
        Assert.Empty(scene.Problems);
        Assert.Empty(host.Warnings);
    }

    [Fact]
    public void InAFullPartyEachIsAskedOneLeavesAndTheNewOneJoins()
    {
        var (host, scene, said) = Cued(Three(), Lil, Tam, Brenna, Lil);

        // Each at their place's mark, though the script lists none of them.
        foreach (var (who, mark) in new[] { Tam, Brenna, Lil }.Zip(Marks))
        {
            var actor = scene.Actor(who);
            Assert.True(actor is not null, who.ToString());
            var (at, point) = (actor.Body.Sphere.Position, scene.Stage.PointAt(mark)!.Value);
            Assert.InRange(Vector2.Distance(new(at.X, at.Z), new(point.X, point.Z)), 0, 1.5f);
        }
        PlayOut(host, scene, said);
        Assert.Equal(
        [
            ("ivo_joins", Ivo.ToString(), "Have you room for one more?"),
            ("make_room", Tam.ToString(), "Shall I make room for Ivo?"),
            // Brenna has no lines in it, so she isn't asked.
            ("make_room", Lil.ToString(), "Shall I make room for Ivo?"),
            ("make_room", Lil.ToString(), "Goodbye, then."),
            ("ivo_joins", Ivo.ToString(), "Well?"),
            ("ivo_joins", Ivo.ToString(), "Then I'm with you."),
        ], said);
        Assert.Equal([Ids.Alaron, Tam, Brenna, Ivo], host.Game.Party.Members.Select(m => m.Entity));
        Assert.True(host.Game.Flags.IsSet(RecordId.Parse("lil:flag/left")) && host.Game.Flags.IsSet(RecordId.Parse("camp:flag/joined")) && !host.Game.Flags.IsSet(RecordId.Parse("tam:flag/left")));
        // The pages of the shared script's are recorded as its own.
        Assert.Equal([Room, Room], host.Choices.Select(c => c.Script));

        // Once someone goes, no one else is asked.
        (host, scene, said) = Cued(Three(), Tam, Lil, Tam, Brenna);
        PlayOut(host, scene, said);
        Assert.DoesNotContain(said, l => l.Who == Lil.ToString());
        Assert.Equal([Ids.Alaron, Lil, Brenna, Ivo], host.Game.Party.Members.Select(m => m.Entity));
    }

    [Fact]
    public void WhereNoOneGoesThereIsNoRoomAndWithRoomNoOneIsAsked()
    {
        var set = Three();
        var (host, scene, said) = Cued(set, null, Lil, Brenna, Tam);
        PlayOut(host, scene, said);
        Assert.Equal(["Have you room for one more?", "Shall I make room for Ivo?", "Shall I make room for Ivo?", "Well?", "Another time."], said.Select(l => l.Text));
        Assert.Equal([Ids.Alaron, Lil, Brenna, Tam], host.Game.Party.Members.Select(m => m.Entity));

        // Of those that the shared script has no lines for, no one is asked.
        (host, scene, said) = Cued(set, null, Brenna, Other, Entity(0x024D));
        PlayOut(host, scene, said);
        Assert.Equal(["Have you room for one more?", "Well?", "Another time."], said.Select(l => l.Text));

        (host, scene, said) = Cued(set, null, Tam, Lil);
        Assert.Equal(4, scene.Actors.Count);
        PlayOut(host, scene, said);
        Assert.Equal(["Have you room for one more?", "Then I'm with you."], said.Select(l => l.Text));
        Assert.Equal([Ids.Alaron, Tam, Lil, Ivo], host.Game.Party.Members.Select(m => m.Entity));
    }

    [Fact]
    public void TheBotPlansTheSceneThroughWhatItRuns()
    {
        var set = Three();
        var result = new Core.Playthrough.ScriptWays(set, new Core.Playthrough.FlagModel(set), new Core.Events.Triggers(set)).Explore(set.Get<ScriptRecord>(Scene));
        Assert.False(result.Truncated);
        Assert.DoesNotContain(result.Ways, w => w.Fault is not null);
        foreach (var who in new[] { Tam, Lil })
        {
            var goes = result.Ways.Where(w => w.Effects.Any(e => e is Core.Playthrough.Leave { Entity: var left } && left == who)).ToList();
            Assert.NotEmpty(goes);
            Assert.All(goes, w => Assert.Contains(w.Requires, r => r is Core.Playthrough.MemberIs { In: true, Entity: var needed } && needed == who));
            Assert.All(goes, w => Assert.Contains(w.Effects, e => e is Core.Playthrough.Join { Entity: var joins } && joins == Ivo));
            Assert.All(goes, w => Assert.All(w.Choices, c => Assert.Equal(Room, c.Script)));
        }
        // With both there, Lil goes only after Tam has stayed, which is one way with that of Tam not being there.
        var room = set.Get<ScriptRecord>(Room);
        Assert.Contains(result.Ways.SelectMany(w => w.OtherChoices.Prepend(w.Choices)), w => w.Select(c => room.NodeAt(c.Choice)!.Text).SequenceEqual(["No, stay.", "If you would, Lil."]));
    }

    /// <summary>The same made as people make it, in the script page's gestures and the pickers' links, each mod in a session of its own over those that are there.</summary>
    [Fact]
    public void TheSameIsMadeInTheEditorsSession()
    {
        ModSession New(string id, string name, params string[] needs) => ModSession.New(plugins.Folder, new PluginManifest(id, name, "1.0.0", ["aidyn", .. needs]));
        RecordId Made(ModSession session, string id, string name)
        {
            var made = RecordId.Parse(id);
            session.Create(made, name: name);
            return made;
        }
        void Member(ModSession session, string key, string name) => session.Edit($"Make {name}", mod =>
        {
            foreach (var record in JsonNode.Parse($"[{Companion(session.Mod!.Id, key, name, Entity(0x024D))}]")!.AsArray())
                mod.Set(RecordId.Parse((string)record!["id"]!), (JsonObject)record.DeepClone());
        });
        static string Wrong(ModSession session) => string.Join("\n", session.Check.Report.All.Select(p => $"{p.About}: {p.Message}").Concat(ModNotes.Of(session).Select(n => $"{n.Record}: {n.Says}")));

        var camp = New("camp", "Camp");
        Member(camp, "ivo", "Ivo");
        // The shared script is the one node.
        var room = new ScriptForm(camp, Made(camp, Room.ToString(), "Make room"));
        room.Begin();
        Assert.Equal(ScriptGraph.Start, room.AddInTurn(ScriptGraph.Start));
        // Ivo asks, and goes by how many there are.
        var scene = new ScriptForm(camp, Made(camp, Scene.ToString(), "Ivo joins"));
        void Set(string node, string field, JsonNode value) => scene.Form.Set(ScriptForm.PathOf(node).Field(field), value);
        scene.WriteFirst("Have you room for one more?", Ivo.ToString());
        scene.TurnToCase(ScriptGraph.Start, "check.partySize");
        var joins = Assert.Single(scene.Graph[ScriptGraph.Start]!.Links);
        scene.Write(joins, "Then I'm with you.");
        Set(joins, "speaker", Ivo.ToString());
        Set(joins, "selects", new JsonObject { ["min"] = 0, ["max"] = 3 });
        scene.AddEffect(joins, "party.addMember", new LinkPick(Ivo));
        scene.End(joins);
        var full = scene.AddChoice(ScriptGraph.Start, "", null);
        Assert.Equal(full, scene.AddEffect(full, "script.call", new LinkPick(Room)));
        scene.Form.Set(ScriptForm.PathOf(full).Field("effect").Field("about"), Ivo.ToString());
        var well = scene.AddAfter(full, "Well?", Ivo.ToString());
        scene.TurnToCase(well, "check.partySize");
        scene.Go(well, 0, joins);
        var no = scene.AddChoice(well, "Another time.", Ivo.ToString());
        Assert.Equal("4", scene.Graph[no]!.Selects!["min"]!.ToString());
        if (!scene.Graph[no]!.Ends)
            scene.End(no);
        Assert.Equal("", Wrong(camp));
        camp.Save();

        foreach (var (key, name) in new[] { ("tam", "Tam"), ("lil", "Lil") })
        {
            // Neither is made with the other there.
            var session = New(key, name, "camp");
            Member(session, key, name);
            var who = RecordId.Parse($"{key}:entity/{key}");
            var form = new ScriptForm(session, Room);
            var asks = form.AddChoice(ScriptGraph.Start, "Shall I make room for {subject}?", who.ToString());
            var (test, holds) = form.AddTest(asks, "check.member", new LinkPick(who));
            Assert.Equal(asks, holds);
            var goes = form.AddChoice(asks, $"If you would, {name}.", Who.Leader.ToString());
            var stays = form.AddChoice(asks, "No, stay.", Who.Leader.ToString());
            var bye = form.AddAfter(goes, "Goodbye, then.", who.ToString());
            form.AddEffect(bye, "party.removeMember", new LinkPick(who));
            form.End(bye);
            Assert.Equal("“in turn: one so far”", form.Says(form.Graph.MenuOver(form.Graph.CardOf(test)!)!));
            Assert.Equal([ScriptGraph.Start], form.Graph[stays]!.Links);
            Assert.Equal("", Wrong(session));
            session.Save();
            var written = string.Concat(Directory.EnumerateFiles(Path.Combine(plugins.Folder, key), "*.json", SearchOption.AllDirectories).Where(f => !f.EndsWith("plugin.json", StringComparison.Ordinal)).Select(File.ReadAllText));
            output.WriteLine(written[Math.Max(0, written.IndexOf("\"patch\"", StringComparison.Ordinal))..]);
            Assert.Matches(@"""\$append"": \[\s*""" + test, written);
            // Out of the way of the next, and read from there.
            Directory.CreateDirectory(_temp.Root);
            Directory.Move(Path.Combine(plugins.Folder, key), Path.Combine(_temp.Root, key));
        }

        var set = PluginSet.Load([Path.Combine(plugins.Folder, BasePlugin.Folder), Path.Combine(plugins.Folder, "camp"), Path.Combine(_temp.Root, "tam"), Path.Combine(_temp.Root, "lil")]);
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        Assert.Empty(set.Conflicts);
        var game = GameState.NewGame(set);
        foreach (var companion in new[] { Tam, Brenna, Lil })
            Assert.True(game.AddMember(companion));
        var runner = game.RunScript(set.Get<ScriptRecord>(Scene), new CueLog());
        var pages = new List<string>();
        for (runner.Start(); runner.Ending is null;)
        {
            var page = runner.Page!;
            pages.Add(page.Line.Text);
            if (page.Choices.Count > 0)
                runner.Choose(page.Line.Speaker == Tam ? 1 : 0);
            else
                runner.Continue();
        }
        Assert.Null(runner.Ending.Fault);
        Assert.Equal(["Have you room for one more?", "Shall I make room for Ivo?", "Shall I make room for Ivo?", "Goodbye, then.", "Well?", "Then I'm with you."], pages);
        Assert.Equal([Ids.Alaron, Tam, Brenna, Ivo], game.Party.Members.Select(m => m.Entity));
    }
}
