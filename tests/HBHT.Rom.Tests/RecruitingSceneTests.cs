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
/// A mod's recruiting scene over NA 1.0's import (docs/modding.md#a-companion): Ivo would join, and the party's full, with Tam, another companion the base game hasn't, in it. The scene names no one but
/// Ivo: the rest are by their places, and each is asked by their own farewell.
/// </summary>
public sealed class RecruitingSceneTests(Na10Import fixture, ITestOutputHelper output) : IDisposable
{
    private static readonly RecordId Tam = RecordId.Parse("band:entity/tam"), Ivo = RecordId.Parse("band:entity/ivo"), Scene = RecordId.Parse("band:script/ivo_joins");
    private static readonly RecordId First = Entity(0x0243), Last = Entity(0x024C);

    /// <summary>Where it's staged: a script object of the import's in I08, with reference points beside it.</summary>
    private static readonly RecordId Stage = RecordId.Parse("aidyn:chunk/0/I08");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The first five reference points of the stage: the companions', Ivo's and the leader's.</summary>
    private int[] Marks => [.. fixture.Data.Chunk(Stage).Objects.OfType<ReferencePointObject>().Select(p => p.Mark).OfType<int>().Distinct().Take(5)];

    /// <summary>A companion of the mod's, who looks and fights as one of the base game's does.</summary>
    private JsonObject Companion(string key, string name, RecordId like)
    {
        var record = (JsonObject)fixture.Data.Set.GetJson(like)!.DeepClone();
        (record["id"], record["name"]) = ($"band:entity/{key}", name);
        record["member"] = new JsonObject { ["joined"] = $"band:flag/{key}_joined", ["left"] = $"band:flag/{key}_left", ["died"] = $"band:flag/{key}_died" };
        return record;
    }

    private string Band()
    {
        var (tam, ivo) = (Companion("tam", "Tam", Entity(0x024D)), Companion("ivo", "Ivo", Entity(0x0239)));
        tam["farewell"] = "band:script/tam_farewell";
        var marks = Marks;
        var flags = string.Concat(new[] { "tam", "ivo" }.SelectMany(k => new[] { "joined", "left", "died" }.Select(f => $$"""{ "id": "band:flag/{{k}}_{{f}}" }, """)));
        return $$"""
            [
              {{tam.ToJsonString()}}, {{ivo.ToJsonString()}}, {{flags}}
              { "id": "band:script/tam_farewell", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Menu", "speaker": "aidyn:who/subject", "text": "Shall I make room, {player}?", "links": [1, 2] },
                { "index": 1, "kind": "Line", "speaker": "aidyn:who/leader", "text": "If you would, {subject}.", "links": [3] },
                { "index": 2, "kind": "Line", "speaker": "aidyn:who/leader", "text": "No, stay.", "effect": { "op": "script.end" } },
                { "index": 3, "kind": "Line", "speaker": "aidyn:who/subject", "text": "Farewell, then.", "effect": { "op": "party.removeMember", "entity": "aidyn:who/subject" }, "links": [4] },
                { "index": 4, "kind": "Line", "effect": { "op": "script.end" } } ] },
              { "id": "band:script/no_farewell", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Line", "speaker": "aidyn:who/subject", "text": "I'd sooner stay." } ] },
              { "id": "band:script/ivo_joins", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x023F", "band:entity/ivo"], "nodes": [
                { "index": 0, "kind": "Line", "speaker": "band:entity/ivo", "text": "I'd come along, {player}, if there's room.", "links": [1], "setup": [
                  { "op": "actor.spawn", "entity": "aidyn:who/leader", "mark": {{marks[4]}} }, { "op": "actor.spawn", "entity": "band:entity/ivo", "mark": {{marks[3]}} },
                  { "op": "actor.spawn", "entity": "aidyn:who/companion1", "mark": {{marks[0]}} }, { "op": "actor.spawn", "entity": "aidyn:who/companion2", "mark": {{marks[1]}} },
                  { "op": "actor.spawn", "entity": "aidyn:who/companion3", "mark": {{marks[2]}} }, { "op": "camera.lookAt", "entity": "band:entity/ivo" } ] },
                { "index": 1, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:who/companion3" }, "links": [2, 9] },
                { "index": 2, "kind": "Line", "effect": { "op": "script.farewell", "entity": "aidyn:who/companion1", "otherwise": "band:script/no_farewell" }, "links": [3] },
                { "index": 3, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:who/companion1" }, "links": [4, 9] },
                { "index": 4, "kind": "Line", "effect": { "op": "script.farewell", "entity": "aidyn:who/companion2", "otherwise": "band:script/no_farewell" }, "links": [5] },
                { "index": 5, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:who/companion2" }, "links": [6, 9] },
                { "index": 6, "kind": "Line", "effect": { "op": "script.farewell", "entity": "aidyn:who/companion3", "otherwise": "band:script/no_farewell" }, "links": [7] },
                { "index": 7, "kind": "If", "condition": { "op": "check.member", "entity": "aidyn:who/companion3" }, "links": [8, 9] },
                { "index": 8, "kind": "Line", "speaker": "band:entity/ivo", "text": "Another time.", "effect": { "op": "script.end" } },
                { "index": 9, "kind": "Line", "speaker": "aidyn:who/companion3", "text": "{companion2} will be missed.", "links": [10] },
                { "index": 10, "kind": "Line", "speaker": "band:entity/ivo", "text": "Then I'm with you.", "effect": { "op": "party.addMember", "entity": "band:entity/ivo" }, "links": [11] },
                { "index": 11, "kind": "Line", "effect": { "op": "script.end" } } ] },
            ]
            """;
    }

    private sealed class Take(int choice) : IConversationPolicy
    {
        public int ReadTicks => 0;

        public int Choose(ChoiceContext page) => Math.Min(choice, page.Page.Choices.Count - 1);
    }

    /// <summary>A new game in trek, with a party, and the scene come to.</summary>
    private (HeadlessHost Host, CutScene Scene, List<(string Script, string Who, string Text)> Said) Cued(PluginSet set, int choice, params RecordId[] companions)
    {
        var host = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        foreach (var companion in companions)
            Assert.True(host.Game.AddMember(companion), companion.ToString());
        host.Conversations = new Take(choice);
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
    public void InAFullPartyOneLeavesByTheirOwnFarewellAndTheNewOneJoins()
    {
        var set = fixture.Data.With(_temp, ("band", Band()));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var (host, scene, said) = Cued(set, 0, First, Tam, Last);

        // Each at their place's mark, though the script lists none of them.
        foreach (var (who, mark) in new[] { First, Tam, Last }.Zip(Marks))
        {
            var actor = scene.Actor(who);
            Assert.True(actor is not null, who.ToString());
            var (at, point) = (actor.Body.Sphere.Position, scene.Stage.PointAt(mark)!.Value);
            Assert.InRange(Vector2.Distance(new(at.X, at.Z), new(point.X, point.Z)), 0, 1.5f);
        }
        PlayOut(host, scene, said);
        var leader = host.Game.PlayerName;
        Assert.Equal(
        [
            ("ivo_joins", Ivo.ToString(), $"I'd come along, {leader}, if there's room."),
            ("no_farewell", First.ToString(), "I'd sooner stay."),
            ("tam_farewell", Tam.ToString(), $"Shall I make room, {leader}?"),
            ("tam_farewell", Tam.ToString(), "Farewell, then."),
            // He's gone and is still companion 2, and who stood after him is still companion 3.
            ("ivo_joins", Last.ToString(), "Tam will be missed."),
            ("ivo_joins", Ivo.ToString(), "Then I'm with you."),
        ], said);
        Assert.Equal([Ids.Alaron, First, Last, Ivo], host.Game.Party.Members.Select(m => m.Entity));
        Assert.True(host.Game.Flags.IsSet(RecordId.Parse("band:flag/tam_left")) && host.Game.Flags.IsSet(RecordId.Parse("band:flag/ivo_joined")));
        Assert.False(host.Game.Flags.IsSet(RecordId.Parse("band:flag/tam_joined")));
        // The page of the farewell's is recorded as that script's.
        var choice = Assert.Single(host.Choices);
        Assert.Equal((RecordId.Parse("band:script/tam_farewell"), 0, 1), (choice.Script, choice.Node, choice.ChoiceNode!.Value));
    }

    [Fact]
    public void WhereNoOneGoesThereIsNoRoomAndWithAPlaceEmptyNoOneIsAsked()
    {
        var set = fixture.Data.With(_temp, ("band", Band()));
        var (host, scene, said) = Cued(set, 1, First, Tam, Last);
        PlayOut(host, scene, said);
        Assert.Equal("Another time.", said[^1].Text);
        Assert.Equal([Ids.Alaron, First, Tam, Last], host.Game.Party.Members.Select(m => m.Entity));

        (host, scene, said) = Cued(set, 0, Tam);
        Assert.Equal(3, scene.Actors.Count);
        PlayOut(host, scene, said);
        // Nor is what companion 3 would say said.
        Assert.Equal(2, said.Count);
        Assert.Equal([Ids.Alaron, Tam, Ivo], host.Game.Party.Members.Select(m => m.Entity));
    }

    [Fact]
    public void TheBotPlansTheSceneThroughWhatItRuns()
    {
        var set = fixture.Data.With(_temp, ("band", Band()), ("asks", """
            { "id": "asks:script/tam", "number": 0, "mode": "Cutscene", "nodes": [
              { "index": 0, "kind": "Line", "effect": { "op": "script.farewell", "entity": "band:entity/tam" }, "links": [1] },
              { "index": 1, "kind": "Line", "text": "So.", "effect": { "op": "script.end" } } ] }
            """));
        var ways = new Core.Playthrough.ScriptWays(set, new Core.Playthrough.FlagModel(set), new Core.Events.Triggers(set)).Explore(set.Get<ScriptRecord>(RecordId.Parse("asks:script/tam"))).Ways;
        // Whoever's named is planned for: with Tam there, he's asked, and goes or stays.
        var goes = Assert.Single(ways, w => w.Effects.Any(e => e is Core.Playthrough.Leave { Entity: var who } && who == Tam));
        Assert.Contains(goes.Requires, r => r is Core.Playthrough.MemberIs { In: true });
        Assert.Equal([1], goes.Choices);
        Assert.DoesNotContain(ways, w => w.Fault is not null);
    }

    /// <summary>The scene made as a person makes it, in the script page's gestures and the pickers' links.</summary>
    [Fact]
    public void TheSameIsMadeInTheEditorsSession()
    {
        var plugins = Path.GetDirectoryName(fixture.Data.Dir)!;
        var session = ModSession.New(plugins, new PluginManifest("maker", "Maker", "1.0.0", ["aidyn"]));
        RecordId Made(string id, string name)
        {
            var made = RecordId.Parse(id);
            session.Create(made, name: name);
            return made;
        }

        var (ivo, farewell, scene) = (Made("maker:entity/ivo", "Ivo"), Made("maker:script/farewell", "Farewell"), Made("maker:script/ivo_joins", "Ivo joins"));
        // The farewell: whoever it's about offers to go, and goes.
        var form = new ScriptForm(session, farewell);
        form.WriteFirst("Shall I make room?", Who.Subject.ToString());
        var yes = form.AddChoice(ScriptGraph.Start, "If you would.", Who.Leader.ToString());
        form.AddEffect(yes, "party.removeMember", new LinkPick(Who.Subject));
        form.End(form.AddChoice(ScriptGraph.Start, "No, stay.", Who.Leader.ToString()));

        // The scene: Ivo asks, whoever's companion 1 is asked, and the talk goes on.
        form = new ScriptForm(session, scene);
        form.WriteFirst("I'd come along, {player}.", ivo.ToString());
        var asked = form.AddEffect(ScriptGraph.Start, "script.farewell", new LinkPick(Who.Companion1));
        form.Form.Set(ScriptForm.PathOf(asked).Field("effect").Field("otherwise"), farewell.ToString());
        var said = form.AddAfter(asked, "So be it, {companion1}.", Who.Companion1.ToString());
        form.AddTest(said, "check.member", new LinkPick(Who.Companion1));
        Assert.Empty(session.Check.Report.All.Select(p => $"{p.About}: {p.Message}"));
        Assert.Equal("Ask to leave: Companion 1", form.Does(form.Graph[asked]!.Effect!));
        Assert.Equal(farewell, form.Called(asked));
        var test = form.Graph.Steps.Single(s => s.Kind == ScriptNodeKind.If);
        Assert.Contains("Companion 1", form.Holds(test), StringComparison.Ordinal);
        Assert.Equal("Companion 1", form.Form.Words.Link(Who.Companion1.ToString()));

        // It's played as it's written, to where she's left.
        var game = GameState.NewGame(session.Plugins);
        Assert.True(game.AddMember(First));
        var runner = game.RunScript(session.Plugins.Get<ScriptRecord>(scene), new CueLog());
        var pages = new List<string>();
        for (runner.Start(); runner.Ending is null;)
        {
            pages.Add(runner.Page!.Line.Text);
            if (runner.Page.Choices.Count > 0)
                runner.Choose(0);
            else
                runner.Continue();
        }
        Assert.Null(runner.Ending.Fault);
        Assert.Equal("Shall I make room?", pages[1]);
        Assert.False(game.Party.Contains(First));
        // The farewell's page knows it's run by another, so that nothing's wrong with where it stops.
        var card = new ScriptForm(session, farewell);
        Assert.True(card.IsCalled);
        Assert.DoesNotContain(ModNotes.Of(session), n => n.Record == farewell);
    }
}
