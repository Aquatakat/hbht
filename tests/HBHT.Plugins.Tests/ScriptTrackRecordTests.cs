using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>Side tracks as records (docs/systems/scripts.md#tracks): what's refused, what the notes say, how the script's page has them, and what its gestures do to them.</summary>
public sealed class ScriptTrackRecordTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Start = """{ "op": "track.start", "track": "a", "node": 5 }""";

    private static string Script(string nodes, string mode = "Cutscene", string id = "scene") => $$"""{ "id": "my:script/{{id}}", "number": 0, "mode": "{{mode}}", "nodes": [ {{nodes}} ] }""";

    private static string Line(string index, string text = "", string? setup = null, string? effect = null, string? links = null) =>
        $$"""{ "index": {{index}}, "kind": "Line", "text": "{{text}}"{{(setup is null ? "" : $", \"setup\": [ {setup} ]")}}{{(effect is null ? "" : $", \"effect\": {effect}")}}{{(links is null ? "" : $", \"links\": [ {links} ]")}} }""";

    private const string End = """{ "op": "script.end" }""", Wait = """{ "op": "script.wait", "ticks": 5 }""";

    private PluginSet Load(params string[] records)
    {
        _temp.Aidyn();
        return PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{string.Join(", ", records)}]")]);
    }

    private string[] Problems(params string[] records) => [.. Load(records).ValidateHeld().Problems.Select(p => $"{p.Record.Key} {p.Path}: {p.Message}")];

    private static ScriptGraph Graph(string script) => new((JsonObject)JsonNode.Parse(script)!);

    [Fact]
    public void ATrackIsWrittenByANodesNumberOrNameOrAnotherCutScene()
    {
        Assert.Empty(Problems(Script($"{Line("0", "Hi.", Start, End)}, {Line("5", effect: Wait)}")));
        var set = Load(Script($$"""{{Line("0", "Hi.", """{ "op": "track.start", "track": "a", "node": "my:orbit" }, { "op": "track.start", "track": "b", "script": "my:script/other", "marks": 5, "loops": true }""", End)}}, {{Line("\"my:orbit\"", effect: Wait)}}"""),
            Script(Line("0", effect: Wait), id: "other"));
        Assert.True(set.ValidateHeld().IsClean, set.ValidateHeld().Describe());
        var script = set.Get<ScriptRecord>(RecordId.Parse("my:script/scene"));
        var starts = script.NodeAt(0)!.Setup!.Cast<ScriptOp.TrackStart>().ToList();
        // A name is the node's place, as a link's is.
        Assert.Equal((1, true, 5), (starts[0].Node, starts[1].Loops, starts[1].Marks));
        Assert.Contains(QuestIndex.Build(set).StartersOf(RecordId.Parse("my:script/other")), s => s.By.Key == "scene" && s.At == 0);
    }

    [Fact]
    public void WhatOnlyTheMainLineCanDoIsRefusedWhereItIs()
    {
        var wrong = Problems(Script(string.Join(", ",
            Line("0", "Hi.", Start, End), Line("5", effect: Wait, links: "6"), Line("6", "Hey!", links: "7"), Line("7", effect: """{ "op": "party.addGold", "amount": 5 }""", links: "8"),
            """{ "index": 8, "kind": "If", "condition": { "op": "check.gold" }, "links": [9, 0] }""", Line("9", effect: """{ "op": "script.call", "scripts": ["my:script/talk"] }"""))),
            Script(Line("0", "Hm.", effect: End), "Conversation", "talk"));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[6]: The track “a” comes here, and a side track says nothing", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[7]: The track “a” comes here, and party.addGold is the main line's", StringComparison.Ordinal));
        // Where it runs on into the main line, and in what it runs.
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0]: The track", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0].setup[0]: It comes to node 0 of my:script/talk", StringComparison.Ordinal));
        Assert.Equal(4, wrong.Length);
    }

    [Fact]
    public void AFadeNeedsAStageAndWhatsHeldASize()
    {
        const string Fade = """{ "op": "actor.fade", "entity": "hbht:who/leader", "ticks": 60 }""";
        Assert.Empty(Problems(Script(Line("0", "Hi.", $$"""{{Fade}}, {{Fade.Replace("60", "0, \"alpha\": 200")}}""", End))));
        Assert.Contains("Only a cut-scene can fade someone", Assert.Single(Problems(Script(Line("0", "Hi.", Fade, End), "Conversation"))));
        Assert.Contains("A fade takes 0 ticks or more", Assert.Single(Problems(Script(Line("0", "Hi.", Fade.Replace("60", "-1"), End)))));
        Assert.Contains(Problems(Script(Line("0", "Hi.", null, """{ "op": "actor.hold", "entity": "hbht:who/leader", "item": "aidyn:item/0x0900", "scale": 0 }"""))),
            p => p.StartsWith("scene nodes[0].effect: What's held is more than 0 times", StringComparison.Ordinal));
    }

    [Fact]
    public void OnlyACutSceneHasAStage()
    {
        var wrong = Problems(Script(string.Join(", ",
            Line("0", "Hi.", $$"""{{Start}}, { "op": "camera.goRound", "mark": 1, "degrees": 90, "ticks": 60 }""", """{ "op": "track.wait", "track": "a" }""", "1"),
            Line("1", "Bye.", """{ "op": "camera.lookAt", "entity": "hbht:who/leader", "and": "hbht:who/companion/1" }""", End), Line("5", effect: Wait)), "Conversation"));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0].setup[0]: Only a cut-scene has side tracks: a conversation plays with the world going on round it", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0].setup[1]: Only a cut-scene's camera can go round something", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[0].effect: Only a cut-scene has side tracks", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("scene nodes[1].setup[0]: Only a cut-scene's camera can be aimed at two", StringComparison.Ordinal));
        Assert.Equal(4, wrong.Length);
    }

    [Theory]
    [InlineData("""{ "op": "track.start", "track": "a" }""", "one of the two")]
    [InlineData("""{ "op": "track.start", "track": "a", "node": 5, "script": "my:script/talk" }""", "one of the two")]
    [InlineData("""{ "op": "track.start", "track": "a", "node": 5, "marks": 5 }""", "another script's to be told")]
    [InlineData("""{ "op": "track.start", "track": "a", "script": "my:script/talk" }""", "is a conversation")]
    [InlineData("""{ "op": "track.start", "track": "", "node": 5 }""", "has a name")]
    [InlineData("""{ "op": "camera.goRound", "mark": 1, "entity": "hbht:who/leader", "ticks": 60 }""", "a mark or an entity")]
    [InlineData("""{ "op": "camera.goRound", "mark": 1, "and": "hbht:who/leader", "ticks": 60 }""", "needs an entity")]
    [InlineData("""{ "op": "camera.goRound", "mark": 1, "ticks": 0 }""", "a tick or more")]
    [InlineData("""{ "op": "camera.goRound", "mark": 1, "distance": 0 }""", "more than 0")]
    [InlineData("""{ "op": "track.wait", "track": "a" }""", "can't run in a node's setup")]
    [InlineData("""{ "op": "actor.look", "entity": "hbht:who/leader", "at": "hbht:who/companion/1", "mark": 3 }""", "one of the two")]
    [InlineData("""{ "op": "actor.look", "entity": "hbht:who/leader", "turn": 3, "ticks": -1 }""", "0 ticks or more")]
    [InlineData("""{ "op": "actor.look", "entity": "hbht:who/leader", "tilt": 3, "eyesOnly": true }""", "Eyes don't tilt")]
    [InlineData("""{ "op": "actor.express", "entity": "hbht:who/leader", "expression": "hbht:expression/smile", "strength": 1.5 }""", "from 0 to 1")]
    [InlineData("""{ "op": "actor.express", "entity": "hbht:who/leader", "ticks": -1 }""", "0 ticks or more")]
    [InlineData("""{ "op": "camera.lookAt", "mark": 3, "face": true }""", "needs an entity")]
    public void AnOpThatDoesntSayEnoughIsRefused(string op, string says) =>
        Assert.Contains(Problems(Script($"{Line("0", "Hi.", op, End)}, {Line("5", effect: Wait)}"), Script(Line("0", "Hm.", effect: End), "Conversation", "talk")),
            p => p.StartsWith("scene nodes[0].setup[0]", StringComparison.Ordinal) && p.Contains(says, StringComparison.Ordinal));

    [Fact]
    public void ATrackHangsBesideTheLineThatStartsIt()
    {
        var graph = Graph(Script(string.Join(", ", Line("0", "One.", links: "1"), Line("1", "Two.", Start, links: "2"), """{ "index": 2, "kind": "Menu", "text": "Well?", "links": [3, 4] }""", Line("3", "So."), Line("4", "Bye.", effect: End),
            Line("5", effect: Wait, links: "6"), Line("6", effect: Wait), Line("7", "Lost."))));
        var (main, track) = (graph.CardOf("0")!, graph.CardOf("5")!);
        Assert.Equal(["0", "1", "2"], main.Steps.Select(s => s.Key));
        Assert.Equal(["5", "6"], track.Steps.Select(s => s.Key));
        Assert.Equal((main, ScriptHang.Track, ("a", false), true), (track.Under, track.Hang, track.Track!.Value, track.IsReached));
        // It's done at its end, and has no choices to go back to, though it's started over a menu's.
        Assert.Equal(ScriptGoes.TrackDone, Assert.Single(track.Exits).Goes);
        Assert.Null(graph.MenuOver(track));
        Assert.Equal(ScriptGoes.Back, Assert.Single(graph.CardOf("3")!.Exits).Goes);
        Assert.False(graph.CardOf("7")!.IsReached);
        Assert.Null(graph.CardOf("3")!.InTrack);

        // To the right of the card, under what's beside it there, and over nothing.
        var layout = ScriptLayout.Of(graph, (_, _) => new CardSize(60, 10));
        Assert.Equal(1, layout[track].Column);
        Assert.True(layout[track].Y >= layout[graph.CardOf("4")!].Bottom);
        Assert.Equal([.. graph.Cards], graph.Cards.OrderBy(c => c.Place));
    }

    private static ScriptNames Names => new("my", true);

    [Fact]
    public void ATrackIsStartedMovedAndTakenOutWithItsLine()
    {
        var script = (JsonObject)JsonNode.Parse(Script(string.Join(", ", Line("0", "One.", links: "1"), Line("1", "Two.", links: "2"), Line("2", "Three.", effect: End))))!;
        var first = ScriptEdits.AddTrack(script, "1", Names);
        ScriptEdits.AddEffect(script, first, (JsonObject)JsonNode.Parse(Wait)!, Names);
        var second = ScriptEdits.AddTrack(script, "1", Names, "camera");
        var next = ScriptEdits.AddAfter(script, first, Names);
        var graph = new ScriptGraph(script);
        Assert.Equal([("beside", first, false), ("camera", second, false)], graph["1"]!.Starts);
        Assert.Equal(first, graph.CardOf(next)!.InTrack!.Head.Key);
        Assert.Equal("beside2", new ScriptGraph(Other()).Steps.SelectMany(s => s.Starts).Last().Track);

        // A line before a track's first is where it starts, and one taken out leaves its next.
        var before = ScriptEdits.AddBefore(script, first, Names);
        Assert.Equal(before, new ScriptGraph(script)["1"]!.Starts[0].Node);
        ScriptEdits.Remove(script, before);
        Assert.Equal(first, new ScriptGraph(script)["1"]!.Starts[0].Node);
        // With all of a track taken out nothing starts it.
        ScriptEdits.Remove(script, second);
        Assert.Equal(["beside"], new ScriptGraph(script)["1"]!.Starts.Select(s => s.Track));
        // And it goes with the line that does.
        Assert.Equal(["1", first, next], ScriptEdits.Going(new ScriptGraph(script), "1").Select(s => s.Key));
        ScriptEdits.Remove(script, "1");
        Assert.Equal(["0", "2"], new ScriptGraph(script).Steps.Select(s => s.Key));

        JsonObject Other()
        {
            var copy = (JsonObject)script.DeepClone();
            ScriptEdits.AddTrack(copy, "2", Names);
            return copy;
        }
    }

    [Fact]
    public void AConversationsLineStartsNone() =>
        Assert.Contains("Only a cut-scene", Assert.Throws<ModEditException>(() => ScriptEdits.AddTrack((JsonObject)JsonNode.Parse(Script(Line("0", "One."), "Conversation"))!, "0", Names)).Message);

    [Fact]
    public void TheNotesSayWhatWontPlayAsItMayBeMeantTo()
    {
        var set = _temp.Aidyn();
        string[] Notes(params string[] nodes) => [.. ScriptNotes.Of(Graph(Script(string.Join(", ", nodes))), set).Select(n => $"{n.Key} {n.Says}")];
        Assert.Empty(Notes(Line("0", "Hi.", Start + """, { "op": "camera.goRound", "mark": 1, "degrees": 90, "ticks": 60, "loops": true }""", """{ "op": "track.wait", "track": "a" }""", "1"), Line("1", "Bye.", """{ "op": "track.stop", "track": "a" }""", End), Line("5", effect: Wait)));
        Assert.Contains("0 A does nothing until the camera has gone round", Assert.Single(Notes(Line("0", "Hi.", """{ "op": "camera.goRound", "mark": 1, "degrees": 90, "ticks": 60 }""", End))));
        Assert.Contains("0 The track “a” goes round and round and waits for nothing", Assert.Single(Notes(Line("0", "Hi.", """{ "op": "track.start", "track": "a", "node": 5, "loops": true }""", End), Line("5", "", """{ "op": "actor.face", "entity": "hbht:who/leader", "mark": 1 }"""))));
        Assert.Contains("called “b”", Assert.Single(Notes(Line("0", "Hi.", Start, """{ "op": "track.wait", "track": "b" }""", "1"), Line("1", "Bye.", effect: End), Line("5", effect: Wait))));
        Assert.Contains("gives the signal “go”", Assert.Single(Notes(Line("0", "Hi.", null, """{ "op": "track.wait", "signal": "go" }""", "1"), Line("1", "Bye.", effect: End))));
        Assert.Contains("1 It starts its side track as the choices show", Assert.Single(Notes("""{ "index": 0, "kind": "Menu", "text": "Well?", "links": [1] }""", Line("1", "So.", Start, End), Line("5", effect: Wait))));
    }

    /// <summary>What's in the schema, for an editor that has no page for them.</summary>
    [Fact]
    public void TheirWordsSayWhatTheyDo()
    {
        var catalog = PluginCatalog.Build(Load(Script($"{Line("0", "Hi.", Start, End)}, {Line("5", effect: Wait)}")));
        var words = new ValueWords(catalog);
        string Does(string op) => words.Of((JsonObject)JsonNode.Parse(op)!, FieldType.Of(typeof(ScriptOp)));
        Assert.Equal("Start a side track: “a”", Does(Start));
        Assert.Equal("Wait for the signal “go”", Does("""{ "op": "track.wait", "signal": "go" }"""));
        Assert.Equal("Take the camera round The party's leader and Companion 1, by 90°, over 1 second", Does("""{ "op": "camera.goRound", "entity": "hbht:who/leader", "and": "hbht:who/companion/1", "degrees": 90, "ticks": 60 }"""));
        Assert.Contains("track.start", OpWords.Allowed(OpUse.Setup));
        Assert.Contains("track.wait", OpWords.Allowed(OpUse.Effect));
    }
}
