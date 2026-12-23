using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A node that goes to its links in turn, as a record (docs/systems/scripts.md#in-turn): two mods adding to one, what's refused, what the notes say, how the script's page has it and what its gestures do to it.</summary>
public sealed class ScriptInTurnRecordTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string End = "\"effect\": { \"op\": \"script.end\" }";
    private static readonly ScriptNames Own = new("my", true), Others = new("tam", false);

    private static string Json(string mode, params string[] nodes) => $$"""{ "id": "my:script/ask", "number": 0, "mode": "{{mode}}", "nodes": [ {{string.Join(", ", nodes)}} ] }""";

    private static JsonObject Script(params string[] nodes) => (JsonObject)JsonNode.Parse(Json("Conversation", nodes))!;

    private static string Node(int index, string kind, string rest = "") => $$"""{ "index": {{index}}, "kind": "{{kind}}"{{(rest.Length > 0 ? ", " + rest : "")}} }""";

    private static string Line(int index, string text, string rest = "") => Node(index, "Line", $"\"text\": \"{text}\"{(rest.Length > 0 ? ", " + rest : "")}");

    private static string To(params int[] links) => $"\"links\": [{string.Join(',', links)}]";

    private static JsonObject Flag(string op = "flag.set") => new() { ["op"] = op, ["flag"] = "my:flag/met" };

    private static void Text(JsonObject script, string key, string text) => FormEdits.Set(script, FieldType.Of(typeof(ScriptRecord)), ScriptForm.PathOf(key).Field("text"), text);

    private static string Read(JsonObject script) => string.Join(" ", new ScriptGraph(script).Steps.Select(s =>
        $"{s.Key}:{(s.Kind == ScriptNodeKind.Line ? "" : s.Kind.ToString().ToLowerInvariant() + " ")}{s.Text}{(s.Does is { } op ? $"({op})" : "")}{(s.Links.Count > 0 ? $">{string.Join(',', s.Links)}" : "")}{(s.Then is { } then ? $"/{then}" : "")}"));

    private string Mod(string id, string text) => _temp.Mod(id, $$"""
        [{ "patch": "my:script/ask", "nodes": [
          { "index": 0, "links": { "$append": ["{{id}}:asks"] } },
          { "index": "{{id}}:asks", "kind": "Line", "text": "{{text}}", "links": ["{{id}}:more"] }, { "index": "{{id}}:more", "kind": "Line", "text": "Well?", "links": [0] } ] }]
        """);

    [Fact]
    public void TwoModsAddToOneAndNeitherIsLost()
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{Json("Conversation", Node(0, "InTurn", "\"links\": [], \"then\": 1"), Line(1, "So.", End))}]"), Mod("tam", "Tam?"), Mod("lil", "Lil?")]);
        Assert.True(set.ValidateHeld().IsClean, set.ValidateHeld().Describe());
        Assert.Empty(set.Conflicts);
        var script = set.Get<ScriptRecord>(RecordId.Parse("my:script/ask"));
        var asks = script.NodeAt(0)!;
        Assert.Equal((ScriptNodeKind.InTurn, 1), (asks.Kind, asks.Then));
        Assert.Equal(["Tam?", "Lil?"], asks.Links!.Select(l => script.NodeAt(l)!.Text));
        Assert.Equal([.. asks.Links!, 1], asks.Goes);
    }

    [Fact]
    public void WhereItGoesAfterThemIsANodeByNumberOrName()
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{Json("Conversation", Node(0, "InTurn"), Line(1, "So.", End))}]"),
            _temp.Mod("tam", """[{ "patch": "my:script/ask", "nodes": [{ "index": 0, "then": "tam:after" }, { "index": "tam:after", "kind": "Line", "text": "After.", "links": [1] }] }]""")]);
        Assert.True(set.ValidateHeld().IsClean, set.ValidateHeld().Describe());
        var script = set.Get<ScriptRecord>(RecordId.Parse("my:script/ask"));
        Assert.Equal("After.", script.NodeAt(script.NodeAt(0)!.Then!.Value)!.Text);
    }

    [Fact]
    public void WhatItNeverReadsIsRefused()
    {
        _temp.Aidyn();
        var set = PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{Json("Conversation",
            Node(0, "InTurn", $"\"text\": \"Hm.\", \"condition\": {{ \"op\": \"check.gold\" }}, {End}, \"then\": 7"), Line(1, "So.", $"{End}, \"then\": 0"))}]")]);
        var wrong = set.ValidateHeld().Problems.Select(p => $"{p.Path}: {p.Message}").ToList();
        Assert.Contains(wrong, p => p.StartsWith("nodes[0].text: It goes to its links in turn, and says and does nothing itself", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("nodes[0].condition", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("nodes[0].effect", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("nodes[0].then: It names nodes[7], which isn't there", StringComparison.Ordinal));
        Assert.Contains(wrong, p => p.StartsWith("nodes[1].then: Only a node that goes to its links in turn", StringComparison.Ordinal));
        Assert.Equal(5, wrong.Count);
    }

    [Fact]
    public void ASideTrackMayGoInTurnToWhatOnlyStages()
    {
        _temp.Aidyn();
        string Scene(string says) => Json("Cutscene", Line(0, "Hi.", $"\"setup\": [{{ \"op\": \"track.start\", \"track\": \"a\", \"node\": 4 }}], {End}"), Node(4, "InTurn", "\"links\": [5], \"then\": 6"),
            Line(5, "", "\"effect\": { \"op\": \"script.wait\", \"ticks\": 5 }"), Line(6, says));
        string[] Problems(string says) => [.. PluginSet.Load([Path.Combine(_temp.Root, "aidyn"), _temp.Mod("my", $"[{Scene(says)}]")]).ValidateHeld().Problems.Select(p => p.Path)];
        Assert.Empty(Problems(""));
        Assert.Equal(["nodes[6]"], Problems("Hey!"));
    }

    // ---- The page ------------------------------------------------------------------------------------------------------------

    /// <summary>One that asks two in turn, the first by a test and a menu, and goes on.</summary>
    private static JsonObject Asks() => Script(Node(0, "InTurn", $"{To(1, 5)}, \"then\": 9"), Node(1, "If", $"\"condition\": {{ \"op\": \"check.gold\" }}, {To(2)}"), Node(2, "Menu", $"\"text\": \"Go?\", {To(3, 4)}"),
        Line(3, "Yes.", End), Line(4, "Stay.", To(0)), Line(5, "And I?"), Line(9, "Well."));

    [Fact]
    public void ItsWaysAreBesideItOneUnderAnotherAndWhatComesAfterIsUnderThemAll()
    {
        var graph = new ScriptGraph(Asks(), isCalled: true);
        var card = graph.CardOf("0")!;
        Assert.Equal([("1", ScriptHang.Beside), ("5", ScriptHang.Beside), ("9", ScriptHang.Below)], card.Hung.Select(h => (h.Head.Key, h.Hang)));
        Assert.All(card.Exits, e => Assert.True(card.Leads(e)));
        var layout = ScriptLayout.Of(graph, (_, _) => new CardSize(40, 20));
        var (first, second, after) = (layout[graph.CardOf("1")!], layout[graph.CardOf("5")!], layout[graph.CardOf("9")!]);
        Assert.Equal((1, 1, 0), (first.Column, second.Column, after.Column));
        Assert.True(first.Y < second.Y && layout[graph.CardOf("4")!].Bottom < after.Y && second.Bottom < after.Y);

        ScriptExit Exit(string key, int slot = 0) => graph.CardOf(key)!.Exits.Single(e => e.Slot == slot);
        // What has nowhere to go goes back to it, a test's other way too, and what's after it is out of it.
        Assert.Equal((ScriptGoes.Back, "0"), (Exit("5").Goes, Exit("5").To));
        Assert.Equal((ScriptGoes.Back, "0"), (Exit("1", 1).Goes, Exit("1", 1).To));
        Assert.Equal(ScriptGoes.Returns, Exit("9").Goes);
        Assert.Equal([("2", 0), ("0", 1)], graph.Over(graph.CardOf("4")!).Select(o => (o.Step.Key, o.Gone)));
        Assert.Equal([("0", 2)], graph.Over(graph.CardOf("5")!).Select(o => (o.Step.Key, o.Gone)));
        Assert.Equal(["0"], graph.MenusTo("5"));
        Assert.Empty(graph.MenusTo("9"));
        // Without anywhere to go after them it's done there.
        Assert.Equal(ScriptGoes.Returns, new ScriptGraph(Script(Node(0, "InTurn")), isCalled: true).CardOf("0")!.Exits.Single().Goes);
        Assert.Equal(ScriptGoes.Nowhere, new ScriptGraph(Script(Node(0, "InTurn"))).CardOf("0")!.Exits.Single().Goes);
    }

    [Fact]
    public void ItsMadeAndAddedToByTheGestures()
    {
        var script = Script();
        ScriptEdits.Begin(script);
        // A script with nothing in it yet starts with it.
        Assert.Equal("0", ScriptEdits.AddInTurn(script, "0", Own));
        Assert.Equal("0:inturn ", Read(script));
        var tam = ScriptEdits.AddChoice(script, "0", Others, "Shall I go?");
        Assert.Equal("0:inturn >tam:shall_i_go tam:shall_i_go:Shall I go?", Read(script));
        // A test before it is whether it's gone to.
        var (test, holds) = ScriptEdits.AddTest(script, tam, Flag("check.flag"), Others);
        Assert.Equal(tam, holds);
        Assert.Equal($"0:inturn >{test} {test}:if >{tam} {tam}:Shall I go?", Read(script));
        // An answer goes on to the next in turn, where what it answers did, and so does another.
        var yes = ScriptEdits.AddChoice(script, tam, Others, "Yes.");
        var no = ScriptEdits.AddChoice(script, tam, Others, "Stay.");
        Assert.Equal(["0"], new ScriptGraph(script)[yes]!.Links);
        ScriptEdits.AddEffect(script, yes, new JsonObject { ["op"] = "script.end" }, Others);
        Assert.Equal($"0:inturn >{test} {test}:if >{tam} {tam}:menu Shall I go?>{yes},{no} {yes}:Yes.(script.end) {no}:Stay.>0", Read(script));
        // A line after it is after them all, and what it does is done there.
        var after = ScriptEdits.AddAfter(script, "0", Own, "Well.");
        Assert.Equal(after, new ScriptGraph(script)["0"]!.Then);
        var does = ScriptEdits.AddEffect(script, "0", Flag(), Own);
        Assert.Equal([does, after], new ScriptGraph(script).CardOf(does)!.Steps.Select(s => s.Key));
    }

    [Fact]
    public void AfterALineItTakesOverWhereThatWentAndItsEnd()
    {
        var script = Script(Line(0, "Hello.", To(1)), Line(1, "Bye.", End));
        Assert.Equal("2", ScriptEdits.AddInTurn(script, "0", Own));
        Assert.Equal("0:Hello.>2 2:inturn /1 1:Bye.(script.end)", Read(script));
        Assert.Equal("3", ScriptEdits.AddInTurn(script, "1", Own));
        Assert.Equal("0:Hello.>2 2:inturn /1 1:Bye.>3 3:inturn /4 4:(script.end)", Read(script));
        // A menu's ways part there.
        Assert.Contains("by which is taken", Assert.Throws<ModEditException>(() => ScriptEdits.AddInTurn(Asks(), "2", Own)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ItsWaysMoveAndAreTakenOutAndGoElsewhere()
    {
        var script = Asks();
        Assert.Equal("5", ScriptEdits.Move(script, "5", -1, Own));
        Assert.Equal(["5", "1"], new ScriptGraph(script)["0"]!.Links);
        Assert.Null(ScriptEdits.Move(script, "5", -1, Own));
        // The test goes with what it's for, though that ends the script.
        Assert.Equal(["1", "2", "3", "4"], ScriptEdits.Going(new ScriptGraph(script), "1").Select(s => s.Key).Order());
        Assert.Equal("0", ScriptEdits.Remove(script, "1"));
        Assert.Equal("0:inturn >5/9 5:And I? 9:Well.", Read(script));
        // With none left it's there still, to be added to.
        ScriptEdits.Remove(script, "5");
        Assert.Equal("0:inturn /9 9:Well.", Read(script));
        ScriptEdits.Go(script, "0", ScriptStep.After, null);
        ScriptEdits.Go(script, "0", 0, "9");
        Assert.Equal("0:inturn >9 9:Well.", Read(script));
        Assert.Throws<ModEditException>(() => ScriptEdits.Go(script, "0", ScriptStep.After, "0"));

        // Taken out itself, its ways go with it, and what led to it leads on.
        var before = Script(Line(0, "Hello.", To(1)), Node(1, "InTurn", $"{To(2, 3)}, \"then\": 4"), Line(2, "A", To(1)), Line(3, "B"), Line(4, "Bye.", End));
        Assert.Equal("4", ScriptEdits.Remove(before, "1"));
        Assert.Equal("0:Hello.>4 4:Bye.(script.end)", Read(before));
        // A way of one line that names what it goes back to is only taken out of the list.
        var way = Script(Node(0, "InTurn", To(1, 2)), Line(1, "A", To(0)), Line(2, "B"));
        ScriptEdits.Remove(way, "1");
        Assert.Equal("0:inturn >2 2:B", Read(way));
    }

    [Fact]
    public void ALineBeforeItIsPassedByWhatComesBack()
    {
        var script = Asks();
        Assert.Equal("0", ScriptEdits.AddBefore(script, "0", Own, "Listen."));
        Assert.Equal("0:Listen.>10 10:inturn >1,5/9 1:if >2 2:menu Go?>3,4 3:Yes.(script.end) 4:Stay.>10 5:And I? 9:Well.", Read(script));
        // Before what comes after them, the line's what comes after them.
        var made = ScriptEdits.AddBefore(script, "9", Own, "So.");
        Assert.Equal(made, new ScriptGraph(script)["10"]!.Then);
    }

    [Fact]
    public void TheNotesSayWhatWontGoOn()
    {
        var set = _temp.Aidyn();
        string[] Notes(JsonObject script) => [.. ScriptNotes.Of(new ScriptGraph(script, isCalled: true), set).Select(n => $"{n.Key} {n.Says}")];
        Assert.Empty(Notes(Asks()));
        // “Stay” comes back to its own menu, where only “Yes” is left.
        var stuck = Asks();
        ScriptEdits.Go(stuck, "4", 0, null);
        Assert.StartsWith("2 None of its choices leads on to the next in turn", Assert.Single(Notes(stuck)), StringComparison.Ordinal);
        var ways = Script(Node(0, "InTurn", $"{To(1, 9, 2)}, \"then\": 9"), Line(1, "A"), Line(2, "B"), Line(9, "Well."));
        Assert.StartsWith("0 One of those it goes to is also what it goes on to after them", Assert.Single(Notes(ways)), StringComparison.Ordinal);
    }

    [Fact]
    public void ItsWordsSayWhatItDoes()
    {
        Assert.Contains("in turn", RecordSchema.Description(typeof(ScriptNodeKind), ScriptNodeKind.InTurn), StringComparison.Ordinal);
        Assert.Contains("after the last of its links", RecordSchema.Description(typeof(ScriptNode), "then"), StringComparison.Ordinal);
    }
}
