using System.Diagnostics;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The script page's cards, layout and gestures (docs/systems/editor.md#conversations) over every script of NA 1.0, and the sample mod's conversation written by them from nothing.
/// </summary>
public sealed class ScriptPageTests(Na10Import fixture)
{
    private const string Player = "aidyn:entity/0x023F", Maren = "sample:entity/maren";

    /// <summary>About how tall a card is, by how much it says.</summary>
    private static CardSize SizeOf(ScriptCard card, IReadOnlyDictionary<ScriptExit, WayShown> lined)
    {
        var rows = card.Steps.Select(s => 24f + 18 * (s.Text.Length / 48) + (s.Effect is null ? 0 : 18) + (s.Speaker is null ? 0 : 16) + 18 * s.Setup.Count).ToList();
        return new CardSize(rows.Sum() + 12 + 20 * card.Exits.Count(e => !card.Leads(e) && !lined.ContainsKey(e)), rows.Take(rows.Count - 1).Sum() + 18);
    }

    [Fact]
    public void EveryScriptIsLaidOutWithNothingOverAnything()
    {
        foreach (var id in fixture.Data.Set.IdsOf(RecordTypes.Script))
        {
            var json = fixture.Data.Set.GetJson(id)!;
            var graph = new ScriptGraph(json);
            Assert.Equal(graph.Steps.Select(s => s.Key).Order(), graph.Cards.SelectMany(c => c.Steps).Select(s => s.Key).Order());
            var layout = ScriptLayout.Of(graph, SizeOf);
            foreach (var column in graph.Cards.Select(c => layout[c]).GroupBy(p => p.Column))
            {
                var down = column.OrderBy(p => p.Y).ToList();
                Assert.All(down.Zip(down.Skip(1)), p => Assert.True(p.First.Bottom + layout.Gaps.Down <= p.Second.Y + 0.05f, $"{id}: {p.First} and {p.Second}"));
            }
            foreach (var card in graph.Cards)
            {
                // What a menu offers is beside it in its order, each below the last, and what's beside a card is never above it.
                var beside = card.Hung.Where(h => h.Hang == ScriptHang.Beside).ToList();
                Assert.All(beside, h => Assert.True(layout[h].Column == layout[card].Column + 1 && layout[h].Y >= layout[card].Y, $"{id} {h.Head.Key}"));
                Assert.Equal(beside.OrderBy(h => h.Slot), beside.OrderBy(h => layout[h].Y));
                if (card.Tail.Kind == ScriptNodeKind.Menu)
                    Assert.All(card.Tail.Links.Where(l => graph.Into(l).Count == 1), l => Assert.Contains(graph.CardOf(l), beside));
                // Wherever it goes, either the layout shows it or the card names it.
                Assert.All(card.Exits, e => Assert.Equal(card.Leads(e) ? layout.Shown(card, e) is WayShown.Across or WayShown.Down : layout.Lined.ContainsKey(e), layout.Shown(card, e) != WayShown.Named));
                // And a line that goes round does so beside the cards: on down, from one column to the one before.
                Assert.All(card.Exits.Where(e => layout.Shown(card, e) == WayShown.Round), e => Assert.True(layout[graph.CardOf(e.To)!] is var to && to.Column == layout[card].Column - 1 && to.Y > layout[card].Bottom, $"{id} {card.Head.Key}"));
            }
            var again = ScriptLayout.Of(new ScriptGraph((JsonObject)json.DeepClone()), SizeOf);
            Assert.Equal(graph.Cards.Select(c => layout[c]), again.Graph.Cards.Select(c => again[c]));
        }
    }

    /// <summary>
    /// Nothing comes in at a card near where anything leaves one, and no line goes along another, but for those from one card or to one, which part or join: so any one can be followed by eye.
    /// </summary>
    [Fact]
    public void EveryLineCanBeFollowed()
    {
        var round = 0;
        foreach (var id in fixture.Data.Set.IdsOf(RecordTypes.Script))
        {
            var layout = ScriptLayout.Of(new ScriptGraph(fixture.Data.Set.GetJson(id)!), SizeOf);
            var lines = layout.Ways.Select(w => (Way: w, Path: layout.Path(w))).ToList();
            round += lines.Count(l => l.Way.Shown == WayShown.Round);
            foreach (var (way, path) in lines)
            {
                var what = $"{id} {way.From.Head.Key} to {way.To.Head.Key}";
                Assert.All(lines, l => Assert.True(Vector2.Distance(l.Path[0], path[^1]) >= 24, $"{what} comes in where {l.Way.From.Head.Key} leaves"));
                // Down, across and in, never back on itself, and between the cards.
                Assert.All(path.Zip(path.Skip(1)), s => Assert.True(s.First.X == s.Second.X || s.First.Y == s.Second.Y, what));
                foreach (var (other, along) in lines.Where(l => l.Way.To != way.To && l.Way.From != way.From))
                    Assert.False(path.Zip(path.Skip(1)).Any(a => along.Zip(along.Skip(1)).Any(b => GoAlong(a, b))), $"{what} goes along {other.From.Head.Key} to {other.To.Head.Key}");
                foreach (var card in layout.Graph.Cards)
                {
                    var at = layout[card];
                    Assert.False(path.Zip(path.Skip(1)).Any(s => Math.Max(s.First.X, s.Second.X) > at.X && Math.Min(s.First.X, s.Second.X) < at.X + layout.Gaps.Width
                        && Math.Max(s.First.Y, s.Second.Y) > at.Y && Math.Min(s.First.Y, s.Second.Y) < at.Bottom), $"{what} goes over {card.Head.Key}");
                }
            }
        }
        Assert.True(round > 500, $"{round}");

        // Whether two pieces of lines go the same way within a few pixels of each other, for longer than a corner.
        static bool GoAlong((Vector2 First, Vector2 Second) a, (Vector2 First, Vector2 Second) b)
        {
            return a.First.X == a.Second.X && b.First.X == b.Second.X ? Are(a.First.X, b.First.X, a.First.Y, a.Second.Y, b.First.Y, b.Second.Y)
                : a.First.Y == a.Second.Y && b.First.Y == b.Second.Y && Are(a.First.Y, b.First.Y, a.First.X, a.Second.X, b.First.X, b.Second.X);

            static bool Are(float at, float other, float from, float to, float otherFrom, float otherTo) =>
                Math.Abs(at - other) < 6 && Math.Min(Math.Max(from, to), Math.Max(otherFrom, otherTo)) - Math.Max(Math.Min(from, to), Math.Min(otherFrom, otherTo)) > 4;
        }
    }

    [Fact]
    public void TheLongestScriptIsLaidOutInAMoment()
    {
        var json = fixture.Data.Set.GetJson(Script(0x0452))!;
        ScriptLayout.Of(new ScriptGraph(json), SizeOf);
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++)
            ScriptLayout.Of(new ScriptGraph(json), SizeOf);
        Assert.True(watch.ElapsedMilliseconds < 20 * 50, $"{watch.ElapsedMilliseconds / 20.0} ms each");
    }

    // ---- Gestures at random ---------------------------------------------------------------------------------------------

    /// <summary>What every gesture keeps: the script starts, its nodes' keys are their own, and whatever goes somewhere goes to something there.</summary>
    private static void AssertSound(JsonObject script, string what)
    {
        var graph = new ScriptGraph(script);
        Assert.True(graph[ScriptGraph.Start] is not null, what);
        Assert.True(((JsonArray)script["nodes"]!).Count == graph.Steps.Count, $"{what}: a key twice");
        foreach (var step in graph.Steps)
        {
            Assert.True(step.Links.All(l => graph[l] is not null), $"{what}: {step.Key} goes to {string.Join(',', step.Links)}");
            Assert.True(step.Kind switch
            {
                ScriptNodeKind.If => step.Links.Count == 2,
                ScriptNodeKind.Menu or ScriptNodeKind.Case => step.Links.Count > 0 && step.Links.Distinct().Count() == step.Links.Count,
                _ => step.Links.Count < 2,
            }, $"{what}: {step.Key} is a {step.Kind} with {step.Links.Count}");
            // What a menu offers is said, and is a line, as nothing else can be left once it's chosen.
            if (step.Kind == ScriptNodeKind.Menu)
                Assert.True(step.Links.All(l => graph[l] is { Kind: ScriptNodeKind.Line, Text.Length: > 0 }), $"{what}: {step.Key} offers something that isn't said");
        }
    }

    private static int Unled(JsonObject script) => new ScriptGraph(script).Cards.Where(c => !c.IsReached).Sum(c => c.Steps.Count);

    /// <summary>One gesture somewhere in the script, and whether it's one that may leave something with nothing that leads to it.</summary>
    private static string? Gesture(Random random, JsonObject script, ScriptNames names, out bool mayLeave)
    {
        var graph = new ScriptGraph(script);
        string Any() => graph.Steps[random.Next(graph.Steps.Count)].Key;
        var (key, what) = (Any(), random.Next(14));
        mayLeave = what is 8 or 9;
        var step = graph[key]!;
        switch (what)
        {
            case 0 or 1:
                return ScriptEdits.AddAfter(script, key, names, "After.");
            case 2:
                return ScriptEdits.AddBefore(script, key, names, "Before.");
            case 3 or 4:
                return ScriptEdits.AddChoice(script, key, names, "Choose me.", at: random.Next(3) == 0 && step.Kind != ScriptNodeKind.Line ? random.Next(step.Links.Count) : null);
            case 5:
                return ScriptEdits.AddTest(script, key, new JsonObject { ["op"] = "check.flag", ["flag"] = "aidyn:flag/365" }, names).Test;
            case 6:
                return ScriptEdits.AddEffect(script, key, new JsonObject { ["op"] = "flag.set", ["flag"] = "aidyn:flag/365" }, names);
            case 7:
                return ScriptEdits.Remove(script, key);
            case 8:
                return ScriptEdits.AddEffect(script, key, new JsonObject { ["op"] = "script.end" }, names);
            case 9:
                ScriptEdits.Go(script, key, random.Next(Math.Max(1, step.Links.Count)), Any());
                return key;
            case 10:
                return ScriptEdits.RemoveEffect(script, key);
            case 11:
                return ScriptEdits.AddOn(script, key, random.Next(step.Kind == ScriptNodeKind.If ? 2 : step.Links.Count + 1), names, "On the way.");
            case 12:
                return ScriptEdits.TurnToCase(script, key, new JsonObject { ["op"] = "check.gold" }, names);
            default:
                return random.Next(2) == 0 ? ScriptEdits.Move(script, key, random.Next(2) * 2 - 1, names) : ScriptEdits.Duplicate(script, key, names);
        }
    }

    [Fact]
    public void RandomGesturesKeepAScriptSound()
    {
        var ids = fixture.Data.Set.IdsOf(RecordTypes.Script).ToList();
        var done = 0;
        for (var seed = 0; seed < 120; seed++)
        {
            var random = new Random(seed);
            var id = ids[random.Next(ids.Count)];
            var script = (JsonObject)fixture.Data.Set.GetJson(id)!.DeepClone();
            var names = new ScriptNames(seed % 2 == 0 ? "sample" : "aidyn", seed % 2 == 1);
            AssertSound(script, id.ToString());
            for (var i = 0; i < 40; i++)
            {
                var (before, unled) = ((JsonObject)script.DeepClone(), Unled(script));
                try
                {
                    var key = Gesture(random, script, names, out var mayLeave);
                    var what = $"{id}, seed {seed}, gesture {i}, at {key}";
                    AssertSound(script, what);
                    Assert.True(key is null || new ScriptGraph(script)[key] is not null, $"{what} isn't there");
                    Assert.True(mayLeave || unled > 0 || Unled(script) == 0, $"{what}: {Unled(script)} that nothing leads to");
                    done++;
                }
                catch (ModEditException)
                {
                    // A session's edit that's refused is dropped whole.
                    script = before;
                }
            }
        }
        Assert.True(done > 3000, $"{done} were done");
    }

    /// <summary>
    /// A gesture leaves the rest of how a script plays as it was: it's played before and after, with the same answers to its tests and the same choices, and but for what the gesture added or took out, the
    /// same is said and done in the same order.
    /// </summary>
    [Fact]
    public void AGestureLeavesTheRestOfAScriptPlayingAsItDid()
    {
        var (set, game) = (fixture.Data.Set, GameState.NewGame(fixture.Data.Set));
        var ids = set.IdsOf(RecordTypes.Script).ToList();
        var tried = new Dictionary<string, int>();
        for (var seed = 0; seed < 3000; seed++)
        {
            if (ScriptReplay.Gesture(set, game, ids, seed) is not { } gesture)
                continue;
            Assert.True(gesture.Difference is null, $"seed {seed}, {gesture.What}: {gesture.Difference}");
            tried[gesture.What] = tried.GetValueOrDefault(gesture.What) + 1;
        }
        Assert.All(new[] { "AddAfter", "AddBefore", "AddTest", "AddChoice", "AddEffect", "AddOn", "TurnToCase", "Remove" }, what => Assert.True(tried.GetValueOrDefault(what) > 150, $"{what}: {tried.GetValueOrDefault(what)}"));
    }

    [Fact]
    public void AStepUndoesToExactlyWhatWas()
    {
        var session = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("gestures", "Gestures", "1.0.0", ["aidyn"]));
        foreach (var id in new[] { Script(0x0384), Script(0x039F) })
        {
            var (random, form) = (new Random(7), new ScriptForm(session, id));
            var was = new Stack<string>([form.Graph.Json.ToJsonString()]);
            for (var i = 0; i < 25; i++)
            {
                try
                {
                    session.Edit("Something", mod => mod.Change(id, r => Gesture(random, r, form.Names, out _)));
                }
                catch (ModEditException)
                {
                    continue;
                }
                AssertSound(form.Graph.Json, $"{id} {i}");
                // What the game reads is sound too.
                Assert.DoesNotContain(session.Check.Report.All, p => p.About == id);
                if (form.Graph.Json.ToJsonString() != was.Peek())
                    was.Push(form.Graph.Json.ToJsonString());
            }
            Assert.True(was.Count > 10);
            while (was.Count > 1)
            {
                was.Pop();
                session.Undo();
                Assert.Equal(was.Peek(), form.Graph.Json.ToJsonString());
            }
        }
    }

    [Fact]
    public void AReplyInABaseConversationIsAPatchOfItAlone()
    {
        var session = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("work", "Work", "1.0.0", ["aidyn"]));
        var form = new ScriptForm(session, Script(0x0384));
        var asks = form.AddChoice(ScriptGraph.Start, "Any work for me?", ScriptEdits.ChoiceSpeaker(form.Graph, ScriptGraph.Start, form.Player));
        form.AddAfter(asks, "Not today.", ScriptEdits.NextSpeaker(form.Graph, asks, form.Player));
        Assert.Empty(session.Check.Report.All.Where(p => p.About == form.Script).Select(p => p.Message));
        var file = Assert.Single(session.Mod!.FilesOf(form.Script));
        var patch = (JsonObject)JsonNode.Parse(session.Mod.Snapshot().Files![file])!;
        Assert.Equal(["patch", "nodes"], patch.Select(f => f.Key));
        var nodes = ((JsonArray)patch["nodes"]!).OfType<JsonObject>().ToDictionary(n => n["index"]!.ToString());
        Assert.Equal(["0", "work:any_work_for_me", "work:not_today"], nodes.Keys.Order(StringComparer.Ordinal));
        // The menu keeps its replies, and those that other mods add.
        Assert.Equal(["index", "links"], nodes["0"].Select(f => f.Key));
        Assert.Equal("""{"$append":["work:any_work_for_me"]}""", nodes["0"]["links"]!.ToJsonString(new() { WriteIndented = false }));
        Assert.Equal((Player, "aidyn:entity/0x023E"), ((string?)nodes["work:any_work_for_me"]["speaker"], (string?)nodes["work:not_today"]["speaker"]));
        Assert.Equal("script.end", (string?)nodes["work:not_today"]["effect"]!["op"]);
    }

    [Fact]
    public void WhatTheFontHasntIsAsItHasItOrIsSaidAndNoProblem()
    {
        var session = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("work", "Work", "1.0.0", ["aidyn"]));
        var id = RecordId.Parse("work:script/talk");
        session.Create(id, name: "Talk");
        var form = new ScriptForm(session, id);
        form.WriteFirst(ScriptText.Read("“It’s an inn—the best…” {A}"), null);
        Assert.Equal("\"It's an inn--the best...\" \u007F", form.Graph[ScriptGraph.Start]!.Text);
        Assert.Empty(ScriptNotes.Of(form.Graph, session.Plugins));
        form.Write(ScriptGraph.Start, ScriptText.Read("The Café Ünique"));
        Assert.Equal((ScriptGraph.Start, "The game's font has no é, Ü, so they're left out."), Assert.Single(ScriptNotes.Of(form.Graph, session.Plugins)));

        // A field of any other record is read alike, and says it in its form.
        var inn = RecordId.Parse("work:entity/keeper");
        session.Create(inn, name: "Keeper");
        var fields = new RecordForm(session, inn);
        var name = FieldPath.Root.Field("name");
        fields.Write(name, "André’s wife");
        Assert.Equal("André's wife", (string?)fields.Json!["name"]);
        Assert.Contains("no é,", fields.Unshown(fields.At(name)!), StringComparison.Ordinal);
        Assert.Contains(new FormRows(fields).Build(), r => r.Kind == FormRowKind.Note && r.Text!.Contains("no é,", StringComparison.Ordinal));
        // A label is the editor's, and stays as it's typed.
        var flag = RecordId.Parse("work:flag/met");
        session.Create(flag, name: "Met");
        var (met, label) = (new RecordForm(session, flag), FieldPath.Root.Field("label"));
        met.Write(label, "Met André’s “wife”");
        Assert.Equal("Met André’s “wife”", (string?)met.Json!["label"]);
        Assert.Null(met.Unshown(met.At(label)!));
        // So does a line put in a base conversation, and the rest of that says nothing.
        var talk = new ScriptForm(session, Script(0x0384));
        var said = ScriptForm.PathOf(talk.AddChoice(ScriptGraph.Start, "Café?", null)).Field("text");
        Assert.NotNull(talk.Form.Unshown(talk.Form.At(said)!));
        Assert.Null(talk.Form.Unshown(talk.Form.At(ScriptForm.PathOf(ScriptGraph.Start).Field("text"))!));
        Assert.Empty(session.Check.Report.All.Where(p => p.About is { Namespace: "work" } || p.About == talk.Script).Select(p => p.Message));

        // The base game's scripts have nothing to say of them.
        Assert.Empty(fixture.Data.Set.IdsOf(RecordTypes.Script).SelectMany(s => ScriptNotes.Of(new ScriptGraph(fixture.Data.Set.GetJson(s)!), fixture.Data.Set).Select(n => $"{s} {n}")));
    }

    // ---- The sample's, by hand ------------------------------------------------------------------------------------------

    /// <summary>A talk written as a person does at the page: a line, Enter, the next, a choice.</summary>
    private sealed class Writer(ScriptForm form)
    {
        public string At { get; set; } = ScriptGraph.Start;

        public string Line(string text, string? by = null) => At = form.AddAfter(At, text, by ?? ScriptEdits.NextSpeaker(form.Graph, At, Player));

        public string Choice(string to, string text) => At = form.AddChoice(to, text, ScriptEdits.ChoiceSpeaker(form.Graph, to, Player));

        public void Does(string kind, string? link, Action<RecordForm, FieldPath>? with = null)
        {
            var at = form.AddEffect(At, kind, link is null ? null : RecordId.Parse(link));
            with?.Invoke(form.Of(at), ScriptForm.PathOf(at).Field("effect"));
            At = at;
        }
    }

    [Fact]
    public void TheSamplesConversationIsWrittenFromNothingAndPlaysAsItDoes()
    {
        using var temp = new TempPlugins();
        var sample = Path.Combine(TestRoms.RepoRoot(), "mods", "sample");
        var mine = Path.Combine(temp.Root, "sample");
        foreach (var file in Directory.EnumerateFiles(sample, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith("maren-talk.json", StringComparison.Ordinal)))
        {
            var to = Path.Combine(mine, Path.GetRelativePath(sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        var plugins = Path.GetDirectoryName(fixture.Data.Dir)!;
        var session = ModSession.Over(plugins, ModProject.Open(mine, [fixture.Data.Dir]));
        var id = RecordId.Parse("sample:script/maren");
        session.Create(id, name: "Maren");
        var form = new ScriptForm(session, id);
        var by = new Writer(form);

        // The first meeting, from the line a new script has.
        form.Speak(ScriptGraph.Start, RecordId.Parse(Maren));
        form.Write(ScriptGraph.Start, "Well met, young one. Mind the goblins on the road. They've grown bold this season.");
        by.Line("You're not one of the Mirari.");
        by.Line("No. I ranged these woods for thirty years, before my knees gave out. Now I camp here, and teach whoever has the patience.");
        by.Does("flag.set", "sample:flag/met_maren");
        by.Line("But I've no heart for teaching today.", Maren);
        var lost = by.Line("I lost my father's bow. I dropped it running from a goblin band, on past the Mirari houses where the land drops away, and I'm too slow to go back for it.", Maren);
        var asks = by.Line("Would you look for it?", Maren);
        var yes = by.Choice(asks, "I'll find it.");
        by.Choice(asks, "Not now.");
        by.At = yes;
        by.Does("flag.set", "sample:flag/asked");
        by.Line("Bless you. Someone will have shut it in a chest for safekeeping, if the goblins didn't take it.", Maren);

        // Before it, where the quest stands: each test goes before all that's said when it doesn't hold.
        var (met, _) = form.AddTest(ScriptGraph.Start, "check.flag", RecordId.Parse("sample:flag/met_maren"));
        form.Go(met, 0, lost);
        var (_, waits) = form.AddTest(ScriptGraph.Start, "check.flag", RecordId.Parse("sample:flag/asked"));
        form.Speak(waits, RecordId.Parse(Maren));
        form.Write(waits, "No luck yet? Look on past the Mirari houses, where the land drops away.");
        var (has, found) = form.AddTest(waits, "check.item", RecordId.Parse("sample:item/marens_bow"));
        Assert.Equal([found, waits], form.Graph[has]!.Links);
        form.Speak(found, RecordId.Parse(Player));
        form.Write(found, "Is this it?");
        by.At = found;
        by.Line("It is! I'd know that grip anywhere.", Maren);
        by.Line("Keep it, {player}. My arms can't draw it anymore, and it ought to be used.", Maren);
        by.Does("party.addGold", null, (f, at) => f.Write(at.Field("amount"), "50"));
        by.Does("party.addExperience", null, (f, at) =>
        {
            f.Link(at.Field("member"), RecordId.Parse(Player));
            f.Write(at.Field("amount"), "150");
        });
        by.Does("flag.set", "sample:flag/returned");
        by.Line("And come to me when you want to learn the bow, or the ways of the woods. I'll pay for every beast you bring down, too: the Mirari have lost enough goats.", Maren);
        var lesson = by.Line("Shall we begin a lesson?", Maren);
        form.End(lesson);
        var teach = by.Choice(lesson, "Yes, teach me.");
        var hunt = by.Choice(lesson, "How does the hunt go?");
        by.Choice(lesson, "Another time.");
        by.At = teach;
        by.Does("training.open", Maren);
        by.At = hunt;
        by.Line("It's all in my ledger. See for yourself.", Maren);
        by.Does("menu.open", "sample:menu/ledger");
        var (_, back) = form.AddTest(ScriptGraph.Start, "check.flag", RecordId.Parse("sample:flag/returned"));
        form.Speak(back, RecordId.Parse(Maren));
        form.Write(back, "Back again? Good.");
        form.Go(back, 0, lesson);

        AssertSound(form.Graph.Json, "the talk");
        Assert.Empty(session.Check.Report.All.Where(p => p.About == id).Select(p => p.Message));
        session.Save();
        var (made, original) = (PluginSet.Load([fixture.Data.Dir, mine]), PluginSet.Load([fixture.Data.Dir, sample]));
        var told = Plays(original, id);
        Assert.Equal(told, Plays(made, id));
        Assert.Contains(told, t => t.Contains("Is this it?", StringComparison.Ordinal) && t.Contains("= Train", StringComparison.Ordinal));
        Assert.True(told.Count >= 10, $"{told.Count} ways");
    }

    /// <summary>Every way through a conversation, wherever the quest stands, as what's said and by whom, and what came of it.</summary>
    private static List<string> Plays(PluginSet set, RecordId id)
    {
        string[] flags = ["sample:flag/met_maren", "sample:flag/asked", "sample:flag/returned"];
        var plays = new List<string>();
        foreach (var (stands, hasBow) in Enumerable.Range(0, 8).Select(n => (n / 2, n % 2 == 1)))
        {
            var ways = new Queue<int[]>([[]]);
            while (ways.TryDequeue(out var way))
            {
                var game = GameState.NewGame(set);
                foreach (var flag in flags.Take(stands))
                    game.Flags.Set(RecordId.Parse(flag), true);
                if (hasBow)
                    game.Party.Inventory.Add(RecordId.Parse("sample:item/marens_bow"));
                var runner = game.RunScript(set.Get<ScriptRecord>(id), new CueLog());
                runner.Start();
                var (said, taken, isOver) = (new List<string>(), 0, true);
                while (runner.Page is { } page)
                {
                    said.Add($"{page.Line.Speaker}: {page.Line.Text}");
                    if (page.Choices.Count == 0)
                    {
                        runner.Continue();
                        continue;
                    }
                    if (taken == way.Length)
                    {
                        for (var c = 0; c < page.Choices.Count; c++)
                            ways.Enqueue([.. way, c]);
                        isOver = false;
                        break;
                    }
                    said.Add($"> {page.Choices[way[taken]].Speaker}: {page.Choices[way[taken]].Text}");
                    runner.Choose(way[taken++]);
                }
                if (isOver)
                    plays.Add($"{string.Join("\n", said)}\n= {runner.Ending!.Kind} {runner.Ending.Fault} gold {game.Party.Gold} experience {game.Party.Members.First().TotalExp} {string.Join(' ', flags.Where(f => game.Flags.Get(RecordId.Parse(f))))}");
            }
        }
        return plays;
    }
}
