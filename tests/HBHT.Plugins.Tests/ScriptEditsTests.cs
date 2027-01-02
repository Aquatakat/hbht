using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>The gestures of a script's page on its JSON (<see cref="ScriptEdits"/>), the cards it makes of them (<see cref="ScriptGraph"/>) and where those go (<see cref="ScriptLayout"/>).</summary>
public sealed class ScriptEditsTests
{
    private const string End = """ "effect": { "op": "script.end" } """;
    private static readonly ScriptNames Own = new("mine", true), Others = new("mine", false);

    private static JsonObject Script(params string[] nodes) => (JsonObject)JsonNode.Parse($$"""{ "id": "mine:script/talk", "number": 0, "mode": "Conversation", "nodes": [{{string.Join(",", nodes)}}] }""")!;

    private static string Line(int key, string text, string rest = "", string kind = "Line") =>
        $$"""{ "index": {{key}}, "kind": "{{kind}}", "speaker": "aidyn:entity/0x0001", "text": "{{text}}"{{(rest.Length > 0 ? ", " + rest : "")}} }""";

    private static string To(params int[] links) => $"\"links\": [{string.Join(',', links)}]";

    private static JsonObject Op(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static JsonObject Flag(string op = "flag.set") => Op($$"""{ "op": "{{op}}", "flag": "mine:flag/met" }""");

    private static void Text(JsonObject script, string key, string text) => FormEdits.Set(script, FieldType.Of(typeof(ScriptRecord)), ScriptForm.PathOf(key).Field("text"), text);

    /// <summary>The script as it reads: each node's text or kind with what it does, and where it goes.</summary>
    private static string Read(JsonObject script) => string.Join(" ", new ScriptGraph(script).Steps.Select(s =>
        $"{s.Key}:{(s.Kind == ScriptNodeKind.If ? "if" : s.Kind == ScriptNodeKind.Line ? "" : s.Kind.ToString().ToLowerInvariant() + " ")}{s.Text}{(s.Does is { } op ? $"({op})" : "")}{(s.Links.Count > 0 ? $">{string.Join(',', s.Links)}" : "")}"));

    private static string Refused(Action act) => Assert.Throws<ModEditException>(act).Message;

    [Fact]
    public void TheEndOfATalkIsAfterItsLastLine()
    {
        var script = Script();
        ScriptEdits.Begin(script);
        Assert.Equal("0:(script.end)", Read(script));
        Text(script, "0", "Hello.");
        var second = ScriptEdits.AddAfter(script, "0", Own, "Well met.");
        ScriptEdits.AddAfter(script, second, Own, "Goodbye.");
        Assert.Equal("0:Hello.>1 1:Well met.>2 2:Goodbye.(script.end)", Read(script));
        // One between two leads where the first did.
        ScriptEdits.AddAfter(script, "0", Own, "So.");
        Assert.Equal("0:Hello.>3 3:So.>1 1:Well met.>2 2:Goodbye.(script.end)", Read(script));
    }

    [Fact]
    public void ALineWithAChoiceIsAMenuAndItsChoicesEndAlike()
    {
        var script = Script(Line(0, "Will you?", End));
        var yes = ScriptEdits.AddChoice(script, "0", Own, "I will.");
        var no = ScriptEdits.AddChoice(script, "0", Own, "No.");
        ScriptEdits.AddAfter(script, yes, Own, "Bless you.");
        Assert.Equal($"0:menu Will you?>{yes},{no} 1:I will.>3 3:Bless you.(script.end) 2:No.(script.end)", Read(script));
        // In a menu whose answers go back to it, so does another.
        var asks = Script(Line(0, "Ask away.", To(1), "Menu"), Line(1, "Who are you?", To(2)), Line(2, "No one."));
        var what = ScriptEdits.AddChoice(asks, "0", Own, "Where is this?");
        Assert.Empty(new ScriptGraph(asks)[what]!.Links);
        Assert.Null(new ScriptGraph(asks)[what]!.Effect);
        Assert.Equal(ScriptGoes.Back, Assert.Single(new ScriptGraph(asks).CardOf("2")!.Exits).Goes);
        // And where they go on to one place, so does another, in its place among them.
        var joins = Script(Line(0, "Which?", To(1, 2), "Menu"), Line(1, "This.", To(3)), Line(2, "That.", To(3)), Line(3, "Good.", End));
        var between = ScriptEdits.AddChoice(joins, "0", Own, "Both.", at: 1);
        Assert.Equal(["1", between, "2"], new ScriptGraph(joins)["0"]!.Links);
        Assert.Equal(["3"], new ScriptGraph(joins)[between]!.Links);
    }

    [Fact]
    public void ATestBeforeTheStartIsWhereItStarts()
    {
        var script = Script(Line(0, "Well met.", To(1)), Line(1, "Again?", To(0)));
        var (test, holds) = ScriptEdits.AddTest(script, "0", Flag("check.flag"), Own, "aidyn:entity/0x0001");
        Assert.Equal("0", test);
        // What led back to the start leads to the test, which goes on to what was there where it doesn't hold.
        Assert.Equal($"0:if>{holds},2 3:(script.end) 2:Well met.>1 1:Again?>0", Read(script));
        // Further on it's an aside.
        var (aside, then) = ScriptEdits.AddTest(script, "1", Flag("check.flag"), Own);
        var graph = new ScriptGraph(script);
        Assert.Equal([then, "1"], graph[aside]!.Links);
        Assert.Equal(["1"], graph[then]!.Links);
        Assert.Equal([aside], graph["2"]!.Links);
        // Where it goes to something there is instead, what was to be written goes.
        ScriptEdits.Go(script, test, 0, "1");
        Assert.Null(new ScriptGraph(script)[holds]);
        // One test before another: the first is where it starts now.
        ScriptEdits.AddTest(script, "0", Flag("check.flag"), Own);
        Assert.False(new ScriptGraph(script).Steps.Single(s => s.Key != "0" && s.Links.Contains("2")).Json.ContainsKey("text"));
    }

    [Fact]
    public void ANodeDoesOneThingSoAnotherIsDoneAfterIt()
    {
        var script = Script(Line(0, "Take this.", End));
        Assert.Equal("0", ScriptEdits.AddEffect(script, "0", Flag(), Own));
        ScriptEdits.AddEffect(script, "0", Op("""{ "op": "party.addGold", "amount": 50 }"""), Own);
        Assert.Equal("0:Take this.(flag.set)>1 1:(party.addGold)>2 2:(script.end)", Read(script));
        // Another end is in place of the one there.
        Assert.Equal("2", ScriptEdits.AddEffect(script, "0", Op("""{ "op": "training.open", "trainer": "aidyn:entity/0x0001" }"""), Own));
        Assert.Equal("0:Take this.(flag.set)>1 1:(party.addGold)>2 2:(training.open)", Read(script));
        ScriptEdits.RemoveEffect(script, "1");
        Assert.Equal("0:Take this.(flag.set)>2 2:(training.open)", Read(script));
    }

    private static JsonObject Talk() => Script(Line(0, "One.", To(1)), Line(1, "Two.", To(2)), Line(2, "Three?", To(3, 4), "Menu"), Line(3, "Yes.", To(5)), Line(4, "No.", To(6)), Line(5, "Good.", To(6)),
        Line(6, "Bye.", End));

    [Fact]
    public void WhatLedToALineThatsTakenOutLeadsOn()
    {
        var script = Talk();
        Assert.Equal("2", ScriptEdits.Remove(script, "1"));
        Assert.Equal(["2"], new ScriptGraph(script)["0"]!.Links);
        // The first: what's next is where it starts.
        Assert.Equal("0", ScriptEdits.Remove(script, "0"));
        Assert.Equal("0:menu Three?>3,4 3:Yes.>5 4:No.>6 5:Good.>6 6:Bye.(script.end)", Read(script));
        // A choice goes with its answer, and with the last of them the talk goes on where they came together.
        Assert.Equal(["3", "5"], ScriptEdits.Going(new ScriptGraph(script), "3").Select(s => s.Key));
        Assert.Equal("4", ScriptEdits.Remove(script, "3"));
    }

    [Fact]
    public void AMenuThatsTakenOutGoesWithItsChoices()
    {
        var script = Talk();
        Assert.Equal("6", ScriptEdits.Remove(script, "2"));
        Assert.Equal("0:One.>1 1:Two.>6 6:Bye.(script.end)", Read(script));
        // The last line's end is the one before's.
        Assert.Equal("1", ScriptEdits.Remove(script, "6"));
        Assert.Equal("0:One.>1 1:Two.(script.end)", Read(script));
        ScriptEdits.Remove(script, "0");
        Assert.Equal("0", ScriptEdits.Remove(script, "0"));
        Assert.Equal("0:(script.end)", Read(script));
        Assert.Contains("start somewhere", Refused(() => ScriptEdits.Remove(script, "0")), StringComparison.Ordinal);
    }

    [Fact]
    public void ATestThatsTakenOutGoesWithWhatItHeldFor()
    {
        var script = Script("""{ "index": 0, "kind": "If", "condition": { "op": "check.flag", "flag": "mine:flag/met" }, "links": [1, 2] }""", Line(1, "Again.", End), Line(2, "Well met.", End));
        Assert.Contains("either way", Refused(() => ScriptEdits.Go((JsonObject)script.DeepClone(), "0", 0, null)), StringComparison.Ordinal);
        Assert.Equal("0", ScriptEdits.Remove(script, "0"));
        Assert.Equal("0:Well met.(script.end)", Read(script));
    }

    [Fact]
    public void LinesAndChoicesChangePlaces()
    {
        var script = Script(Line(0, "One.", """ "effect": { "op": "flag.set", "flag": "mine:flag/met" }, "links": [1] """), Line(1, "Two.", End));
        Assert.Null(ScriptEdits.Move(script, "0", -1, Own));
        Assert.Equal("1", ScriptEdits.Move(script, "0", 1, Own));
        // The end is still last, and what each does goes with it.
        Assert.Equal("0:Two.>1 1:One.(flag.set)>2 2:(script.end)", Read(script));
        var menu = Script(Line(0, "Which?", To(1, 2), "Menu"), Line(1, "This.", End), Line(2, "That.", End));
        Assert.Equal("2", ScriptEdits.Move(menu, "2", -1, Own));
        Assert.Equal(["2", "1"], new ScriptGraph(menu)["0"]!.Links);
        Assert.Null(ScriptEdits.Move(menu, "2", -1, Own));
    }

    [Fact]
    public void ACasesWaysEachHaveTheirNumbers()
    {
        var script = Script(Line(0, "How rich are you?", End));
        ScriptEdits.TurnToCase(script, "0", Op("""{ "op": "check.gold" }"""), Own);
        string? Selects(string key) => new ScriptGraph(script)[key]!.Selects?.ToJsonString(new() { WriteIndented = false });
        var first = Assert.Single(new ScriptGraph(script)["0"]!.Links);
        Assert.Equal("""{"min":0}""", Selects(first));
        FormEdits.Set(script, FieldType.Of(typeof(ScriptRecord)), ScriptForm.PathOf(first).Field("selects"), Op("""{ "min": 0, "max": 99 }"""));
        var more = ScriptEdits.AddChoice(script, "0", Own, "Well off.");
        Assert.Equal("""{"min":100,"max":100}""", Selects(more));
        // A line put before one of them is the one that's chosen.
        var before = ScriptEdits.AddBefore(script, more, Own, "Oh!");
        Assert.Null(Selects(more));
        Assert.NotNull(Selects(before));
    }

    [Fact]
    public void AnothersScriptHasNodesNamedForWhatTheySay()
    {
        var script = Script(Line(0, "Yes?", To(1), "Menu"), Line(1, "Nothing.", End));
        Assert.Equal("mine:any_work_for_me", ScriptEdits.AddChoice(script, "0", Others, "Any work for me, sir?"));
        Assert.Equal("mine:any_work_for_me_2", ScriptEdits.AddChoice(script, "0", Others, "Any work for me?"));
        Assert.Equal("mine:line", ScriptEdits.AddAfter(script, "mine:any_work_for_me", Others, "…"));
        Assert.All(new ScriptGraph(script).Steps.Select(s => s.Key).Where(k => k is not "0" and not "1"), k => Assert.True(PositionalLists.IsName(k, out _), k));
    }

    [Fact]
    public void TheOtherOfTheTwoAnswers()
    {
        const string maren = "mine:entity/maren", player = "aidyn:entity/0x023F";
        var script = Script();
        ScriptEdits.Begin(script, maren);
        Text(script, "0", "Well met.");
        string Next(string key) => ScriptEdits.NextSpeaker(new ScriptGraph(script), key, player)!;
        Assert.Equal(player, Next("0"));
        var second = ScriptEdits.AddAfter(script, "0", Own, "Hello.", player);
        Assert.Equal(maren, Next(second));
        var choice = ScriptEdits.AddChoice(script, second, Own, "Bye.", ScriptEdits.ChoiceSpeaker(new ScriptGraph(script), second, player));
        Assert.Equal(maren, Next(choice));
    }

    // ---- What a gesture leaves as it was ---------------------------------------------------------------------------------

    [Fact]
    public void ALinesWayTakesItsEndWithIt()
    {
        // Where it goes on to a new line is as a line after it, whether it ended the talk or went back to the choices.
        var script = Script(Line(0, "Hello.", End));
        ScriptEdits.AddOn(script, "0", 0, Own, "And another thing.");
        Assert.Equal("0:Hello.>1 1:And another thing.(script.end)", Read(script));
        var hub = Hub();
        var answer = ScriptEdits.AddOn(hub, "2", 0, Own, "Truly.");
        Assert.Equal($"0:menu Ask away.>1,3 1:Who are you?>2 2:No one.>{answer} {answer}:Truly. 3:Bye.(script.end)", Read(hub));
        // Past a menu's last way it's another choice.
        ScriptEdits.AddOn(hub, "0", 2, Own, "Farewell.");
        Assert.Equal(3, new ScriptGraph(hub)["0"]!.Links.Count);
    }

    /// <summary>A line with choices, one of whose answers goes back to them.</summary>
    private static JsonObject Hub(string rest = "") => Script(Line(0, "Ask away.", To(1, 3) + rest, "Menu"), Line(1, "Who are you?", To(2)), Line(2, "No one."), Line(3, "Bye.", End));

    [Fact]
    public void WhatWentBackToTheChoicesOverALineStillDoes()
    {
        var script = Hub();
        var really = ScriptEdits.AddChoice(script, "2", Own, "Really?");
        ScriptEdits.AddAfter(script, really, Own, "Really.");
        Assert.Equal("0:menu Ask away.>1,3 1:Who are you?>2 2:menu No one.>4 4:Really?>5 5:Really.>0 3:Bye.(script.end)", Read(script));
        // Another choice goes where the first does, and a test or something done before the menu isn't gone through again from under it.
        var (test, _) = ScriptEdits.AddTest(script, "0", Flag("check.flag"), Own);
        var menu = new ScriptGraph(script)[test]!.Links[1];
        Assert.Equal([menu], new ScriptGraph(script)["5"]!.Links);

        var number = Hub();
        ScriptEdits.TurnToCase(number, "2", Op("""{ "op": "check.gold" }"""), Own);
        Assert.Equal("0:menu Ask away.>1,3 1:Who are you?>2 2:case No one.>4 4:>0 3:Bye.(script.end)", Read(number));

        // An answer to either of two menus goes back to whichever it was, which no link can say.
        var two = Script(Line(0, "One?", To(1, 4), "Menu"), Line(1, "Yes.", To(2)), Line(2, "Two?", To(3, 5), "Menu"), Line(3, "Yes.", To(6)), Line(4, "No.", To(6)), Line(5, "No.", End), Line(6, "Well."));
        Assert.Contains("one line's choices or another's", Refused(() => ScriptEdits.AddChoice(two, "6", Own, "Well what?")), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatsDoneWhereThereAreChoicesIsDoneOnceBeforeThem()
    {
        const string gold = """{ "op": "party.addGold", "amount": 50 }""";
        var script = Hub();
        Assert.Equal("0", ScriptEdits.AddEffect(script, "0", Op(gold), Own));
        Assert.Equal("0:(party.addGold)>4 4:menu Ask away.>1,3 1:Who are you?>2 2:No one. 3:Bye.(script.end)", Read(script));
        // Further on, what comes back to the choices by a link goes past it.
        var later = Script(Line(0, "Well met.", To(1)), Line(1, "Anything else?", To(2, 3), "Menu"), Line(2, "Who are you?", To(1)), Line(3, "Bye.", End));
        var does = ScriptEdits.AddEffect(later, "1", Op(gold), Own);
        ScriptEdits.AddEffect(later, "1", Flag(), Own);
        Assert.Equal($"0:Well met.>{does} {does}:(party.addGold)>5 5:(flag.set)>1 1:menu Anything else?>2,3 2:Who are you?>1 3:Bye.(script.end)", Read(later));

        // And a line that does something, once it has choices or goes on by a number.
        var pays = Script(Line(0, "Well met.", To(1)), Line(1, "Here's 50 gold.", $"\"effect\": {gold}, {To(2)}"), Line(2, "Bye.", End));
        var number = (JsonObject)pays.DeepClone();
        ScriptEdits.AddChoice(pays, "1", Own, "Thanks.");
        Assert.Equal("0:Well met.>4 4:(party.addGold)>1 1:menu Here's 50 gold.>3 3:Thanks.>2 2:Bye.(script.end)", Read(pays));
        Assert.Equal("1", ScriptEdits.TurnToCase(number, "1", Op("""{ "op": "check.gold" }"""), Own));
        Assert.Equal("0:Well met.>3 3:(party.addGold)>1 1:case Here's 50 gold.>2 2:Bye.(script.end)", Read(number));

        // An end there would hide the choices.
        Assert.Contains("can't end here", Refused(() => ScriptEdits.AddEffect(Hub(), "0", Op("""{ "op": "script.end" }"""), Own)), StringComparison.Ordinal);
    }

    [Fact]
    public void AChoiceIsSaidAndHasNoChoicesItself()
    {
        var script = Script(Line(0, "Ask away.", To(1, 2), "Menu"), Line(1, "Who are you?", To(3)), Line(2, "Bye.", End), Line(3, "No one. And you?", To(4), "Menu"), Line(4, "Me?", To(5)),
            """{ "index": 5, "kind": "If", "condition": { "op": "check.flag", "flag": "mine:flag/met" }, "links": [2, 6] }""", Line(6, "", To(2)));
        Assert.Contains("choices of its own", Refused(() => ScriptEdits.Go(script, "0", 2, "3")), StringComparison.Ordinal);
        Assert.Contains("says nothing", Refused(() => ScriptEdits.Go(script, "0", 2, "5")), StringComparison.Ordinal);
        Assert.Contains("says nothing", Refused(() => ScriptEdits.Go(script, "0", 2, "6")), StringComparison.Ordinal);
        Assert.Contains("choices of its own", Refused(() => ScriptEdits.AddChoice(script, "1", Own, "Tell me.")), StringComparison.Ordinal);
        Assert.Contains("branch on a number", Refused(() => ScriptEdits.TurnToCase(script, "1", Op("""{ "op": "check.gold" }"""), Own)), StringComparison.Ordinal);
        // Two of a case's that hold the same number are choices too.
        string Way(int key, int min) => Line(key, "So.", $$""" "selects": { "min": {{min}} }, {{End}} """);
        var number = Script(Line(0, "How rich?", $$"""{{To(1, 2, 3)}}, "condition": { "op": "check.gold" }""", "Case"), Line(1, "Not.", $$""" "selects": { "min": 0, "max": 9 }, {{End}} """), Way(2, 10), Way(3, 20));
        Assert.Contains("choices of its own", Refused(() => ScriptEdits.AddChoice(number, "2", Own, "Well?")), StringComparison.Ordinal);
        ScriptEdits.AddChoice(number, "1", Own, "Well?");
    }

    [Fact]
    public void WhatElseEndsATalkIsntDroppedUnsaid()
    {
        var script = Script(Line(0, "Look at my wares.", """ "effect": { "op": "shop.open", "keeper": "aidyn:entity/0x0001" } """), Line(1, "Bye.", End));
        Assert.Contains("ends the talk", Refused(() => ScriptEdits.Go(script, "0", 0, "1")), StringComparison.Ordinal);
        // It ends the talk already.
        Assert.Equal("0", ScriptEdits.AddEffect(script, "0", Op("""{ "op": "script.end" }"""), Own));
        Assert.Equal("shop.open", new ScriptGraph(script)["0"]!.Does);
    }

    [Fact]
    public void TheEndOfWhatsTakenOutIsKept()
    {
        // A line that ends has a link that's never gone by, as some of the base game's do.
        var script = Script(Line(0, "One.", To(1)), Line(1, "Two.", $"{End}, {To(2)}"), Line(2, "Never said.", End));
        Assert.Equal("0", ScriptEdits.Remove(script, "1"));
        Assert.Equal("0:One.(script.end) 2:Never said.(script.end)", Read(script));
        // A menu whose choices each end the talk, after a line, a test and nothing.
        var menu = Script(Line(0, "Hi.", To(1)), Line(1, "Shall we?", To(2, 3), "Menu"), Line(2, "Yes.", End), Line(3, "No.", End));
        ScriptEdits.Remove(menu, "1");
        Assert.Equal("0:Hi.(script.end)", Read(menu));
        var test = Script("""{ "index": 0, "kind": "If", "condition": { "op": "check.flag", "flag": "mine:flag/met" }, "links": [1, 3] }""", Line(1, "Shall we?", To(2), "Menu"), Line(2, "Yes.", End), Line(3, "Hi.", End));
        ScriptEdits.Remove(test, "1");
        Assert.Equal("0:if>1,3 1:(script.end) 3:Hi.(script.end)", Read(test));
        var first = Script(Line(0, "Shall we?", To(1), "Menu"), Line(1, "Yes.", End));
        ScriptEdits.Remove(first, "0");
        Assert.Equal("0:(script.end)", Read(first));
    }

    [Fact]
    public void ACardSaysWhatWontPlay()
    {
        using var temp = new TempPlugins();
        temp.Add("aidyn", null);
        var plugins = PluginSet.Load([.. Directory.GetDirectories(temp.Root)]);
        string[] Notes(JsonObject script) => [.. ScriptNotes.Of(new ScriptGraph(script), plugins).Select(n => $"{n.Key}: {n.Says}")];
        Assert.Empty(Notes(Hub()));
        // With no goodbye the choices run out, but for where they're offered again.
        var stuck = Hub();
        ScriptEdits.Remove(stuck, "3");
        Assert.StartsWith("0: Once each choice is taken", Assert.Single(Notes(stuck)), StringComparison.Ordinal);
        stuck["mode"] = "Backdrop";
        Assert.Empty(Notes(stuck));
        // One that leads on to other choices with an end is none.
        Assert.Empty(Notes(Script(Line(0, "One?", To(1), "Menu"), Line(1, "Yes.", To(2)), Line(2, "Two?", To(3), "Menu"), Line(3, "Yes.", End))));

        var many = Script(Line(0, "Pick.", End));
        for (var i = 0; i < 8; i++)
            ScriptEdits.AddChoice(many, "0", Own, $"Number {i}.");
        Assert.Empty(Notes(many));
        ScriptEdits.AddChoice(many, "0", Own, "One more.");
        Assert.Contains("room for 8 choices, so the last isn't", Assert.Single(Notes(many)), StringComparison.Ordinal);

        var silent = Hub();
        Text(silent, "0", "");
        Assert.Contains("write its text", Assert.Single(Notes(silent)), StringComparison.Ordinal);
        silent = Hub();
        Text(silent, "3", "");
        Assert.Contains("says nothing", Assert.Single(Notes(silent)), StringComparison.Ordinal);
    }

    // ---- The cards and where they go -------------------------------------------------------------------------------------

    [Fact]
    public void ATalkReadsDownWithWhatPartsBesideIt()
    {
        // A test, with one talk for when it holds; then lines down to a menu, whose choices come together again and go back to it; and a line that nothing leads to.
        var script = Script("""{ "index": 0, "kind": "If", "condition": { "op": "check.flag", "flag": "mine:flag/met" }, "links": [1, 2] }""", Line(1, "Again.", End), Line(2, "Well met.", To(3)),
            Line(3, "Which?", To(4, 5), "Menu"), Line(4, "This.", To(6)), Line(5, "That.", To(6)), Line(6, "So.", To(3)), Line(7, "Never said.", End));
        var graph = new ScriptGraph(script);
        // What leads back to the menu makes it a card of its own.
        Assert.Equal(["0", "1", "2", "3", "4", "5", "6", "7"], graph.Cards.Select(c => string.Join(',', c.Steps.Select(s => s.Key))));
        var layout = ScriptLayout.Of(graph, (_, _) => new CardSize(40, 20));
        CardPlace At(string key) => layout[graph.CardOf(key)!];
        Assert.Equal([0, 1, 0, 0, 1, 1, 0, 0], graph.Cards.Select(c => layout[c].Column));
        foreach (var (above, below) in new[] { ("0", "2"), ("2", "3"), ("4", "5"), ("5", "6"), ("6", "7") })
            Assert.True(At(above).Bottom < At(below).Y, $"{above} is above {below}");
        Assert.False(graph.CardOf("7")!.IsReached);
        // A choice goes round to where they come together, which goes back up by name.
        Assert.Equal([WayShown.Across, WayShown.Round, WayShown.Round, WayShown.Named],
            new[] { "0", "4", "5", "6" }.Select(k => layout.Shown(graph.CardOf(k)!, graph.CardOf(k)!.Exits[0])));
    }

    /// <summary>
    /// A way leaves by a card's right side or its foot and comes in at its left side or its top. Ways to the same card share a lane, and those to different ones that are side by side for a while have
    /// one each, clear of where the choices part.
    /// </summary>
    [Fact]
    public void WaysThatGoDownSideBySideHaveALaneEach()
    {
        // The choices of a menu: the first and the last go to one place, and the others to another above it.
        var script = Script(Line(0, "Which?", To(1, 2, 6, 3), "Menu"), Line(1, "This.", To(5)), Line(2, "That.", To(4)), Line(6, "Or that.", To(4)), Line(3, "The other.", To(5)), Line(4, "So.", To(5)),
            Line(5, "Well, then.", End));
        var graph = new ScriptGraph(script);
        var layout = ScriptLayout.Of(graph, (_, _) => new CardSize(40, 20));
        ScriptWay From(string key) => Assert.Single(layout.Ways, w => w.From.Head.Key == key);
        Assert.Equal([WayShown.Round, WayShown.Round, WayShown.Round, WayShown.Down], new[] { "1", "2", "3", "4" }.Select(k => From(k).Shown));
        Assert.Equal(From("1").Aside, From("3").Aside);
        Assert.Equal(From("2").Aside, From("6").Aside);
        Assert.Equal(From("1").Aside + layout.Gaps.Lane, From("2").Aside, 0.01f);
        Assert.True(From("2").Aside < layout.Gaps.Across - layout.Gaps.Fork);

        CardPlace At(string key) => layout[graph.CardOf(key)!];
        var path = layout.Path(From("1"));
        Assert.Equal((At("1").X + layout.Gaps.Foot, At("1").Bottom), (path[0].X, path[0].Y));
        Assert.Equal((At("5").X + layout.Gaps.Width - layout.Gaps.Side, At("5").Y), (path[^1].X, path[^1].Y));
        // And what's straight above comes in apart from it.
        Assert.Equal(At("5").X + layout.Gaps.Foot, layout.Path(From("4"))[^1].X);
    }

    /// <summary>A goodbye that two tests go to where they hold, and nothing else does, is beside the first, with a line from each, not left over at the end. Either test goes without it.</summary>
    [Fact]
    public void WhatOnlyTestsGoToIsBesideThem()
    {
        static string If(int index, string flag, int so, int otherwise) =>
            $$"""{ "index": {{index}}, "kind": "If", "condition": { "op": "check.flag", "flag": "mine:flag/{{flag}}" }, "links": [{{so}}, {{otherwise}}] }""";
        JsonObject Talk() => Script(If(0, "talewok", 5, 1), If(1, "saiid", 5, 2), Line(2, "Well who have we here?", To(3)), Line(3, "Where could you fish?", To(4, 6), "Menu"), Line(4, "By Talewok.", End),
            Line(5, "I'm heading out soon, thanks again.", End), Line(6, "I don't know.", End));
        var graph = new ScriptGraph(Talk());
        var layout = ScriptLayout.Of(graph, (_, _) => new CardSize(40, 20));
        CardPlace At(string key) => layout[graph.CardOf(key)!];
        Assert.Equal((1, At("0").Y + 2), (At("5").Column, At("5").Y));
        Assert.Equal([WayShown.Across, WayShown.Across], new[] { "0", "1" }.Select(k => layout.Shown(graph.CardOf(k)!, graph.CardOf(k)!.Exits[0])));
        Assert.True(At("0").Bottom < At("1").Y && At("1").Bottom < At("2").Y);

        foreach (var test in new[] { "0", "1" })
        {
            var script = Talk();
            ScriptEdits.Remove(script, test);
            var left = new ScriptGraph(script);
            Assert.Equal("I'm heading out soon, thanks again.", left["5"]!.Text);
            Assert.All(left.Cards, c => Assert.True(c.IsReached));
        }

        // Where a line goes on into it, it's where the talk comes together, and below.
        var joined = Talk();
        ScriptEdits.Go(joined, "4", 0, "5");
        var below = new ScriptGraph(joined);
        Assert.Equal((ScriptHang.Below, false), (below.CardOf("5")!.Hang, below.CardOf("5")!.IsShared));
    }

    /// <summary>A new camera move takes as long as the last one before it, or what the default is where that one goes by it, and says so itself.</summary>
    [Theory]
    [InlineData("0", 60)]
    [InlineData("1", 180)]
    [InlineData("2", 40)]
    [InlineData("3", 90)]
    [InlineData("4", 90)]
    [InlineData("6", 180)]
    public void ANewCameraMoveTakesAsLongAsTheOneBefore(string key, int ticks)
    {
        string Setup(int index, string ops, string rest) => Line(index, "Hm.", $"\"setup\": [{ops}], {rest}");
        var script = Script(
            Setup(0, """{ "op": "camera.cutTo", "mark": 9 }, { "op": "camera.moveTo", "mark": 1 }""", To(1)),
            Setup(1, """{ "op": "camera.time", "ticks": 180 }, { "op": "camera.turnTo", "mark": 2 }, { "op": "track.start", "track": "a", "node": 6 }""", To(2)),
            Setup(2, """{ "op": "camera.moveTo", "mark": 3, "ticks": 40 }, { "op": "camera.goRound", "mark": 3, "ticks": 2400, "loops": true }""", To(3)),
            Setup(3, """{ "op": "camera.time", "ticks": 90 }""", To(4)),
            Setup(4, """{ "op": "camera.wait" }""", To(3)),
            Setup(6, """{ "op": "sound.play" }""", End));
        var setup = (JsonArray)ScriptForm.PathOf(key).Field("setup").In(script)!;
        foreach (var kind in new[] { "camera.moveTo", "camera.turnTo", "camera.goRound", "camera.time" })
        {
            setup.Add(Op($$"""{ "op": "{{kind}}", "mark": 5 }"""));
            ScriptEdits.TimeCamera(script, key, setup.Count - 1);
            Assert.Equal(ticks, (int)setup[^1]!["ticks"]!);
            setup.RemoveAt(setup.Count - 1);
        }
        // A cut takes no time, and one that says its own keeps it.
        setup.Add(Op("""{ "op": "camera.cutTo", "mark": 5 }"""));
        setup.Add(Op("""{ "op": "camera.moveTo", "mark": 5, "ticks": 7 }"""));
        ScriptEdits.TimeCamera(script, key, setup.Count - 2);
        ScriptEdits.TimeCamera(script, key, setup.Count - 1);
        Assert.Null(setup[^2]!["ticks"]);
        Assert.Equal(7, (int)setup[^1]!["ticks"]!);
    }

    [Fact]
    public void AnOpOfTheSetupIsRemovedByItselfAndALineWithNothingLeftGoes()
    {
        var script = Script(Line(0, "Hm.", $$"""{{To(1)}}, "setup": [{ "op": "camera.time", "ticks": 90 }, { "op": "camera.wait" }]"""),
            $$"""{ "index": 1, "kind": "Line", "setup": [{ "op": "camera.time", "ticks": 30 }], {{To(2)}} }""", Line(2, "Bye.", End));
        Assert.Equal("0", ScriptEdits.RemoveSetup(script, "0", 0));
        Assert.Equal("camera.wait", (string?)Assert.Single(new ScriptGraph(script)["0"]!.Setup)["op"]);
        _ = ScriptEdits.RemoveSetup(script, "1", 0);
        Assert.Equal("0:Hm.>2 2:Bye.(script.end)", Read(script));
        Assert.Throws<ModEditException>(() => ScriptEdits.RemoveSetup(script, "0", 4));
    }
}
