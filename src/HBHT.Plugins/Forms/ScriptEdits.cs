using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What can be done to a script's JSON by the gestures of its page (docs/systems/editor.md#conversations): a line added, a choice, a test, what a line does, where it goes, and each taken out, moved or
/// copied. Nodes' numbers and names, what a line hands on to the one put after it and where a menu's other choices end are kept here, so whoever writes never sees them. Each changes the script
/// handed to it, and what can't be is a <see cref="ModEditException"/>. <see cref="ScriptForm"/> is where they become edits.
/// </summary>
public static class ScriptEdits
{
    private static readonly FieldType Node = FieldType.Of(typeof(ScriptNode));

    /// <summary>The effects that end the script as they're run.</summary>
    public static FrozenSet<string> Enders { get; } = FrozenSet.Create("script.end", "shop.open", "battle.start", "training.open", "party.campHeal");

    /// <summary>Whether an op only stages a scene: cameras, actors, sounds and waits, which change nothing in the game.</summary>
    public static bool IsStaging(string op) => op.StartsWith("camera.", StringComparison.Ordinal) || op.StartsWith("actor.", StringComparison.Ordinal) || op is "script.wait" or "screen.dip" or "sound.play";

    // ---- Nodes ------------------------------------------------------------------------------------------------------------

    private static JsonArray Nodes(JsonObject script)
    {
        if (script["nodes"] is JsonArray nodes)
            return nodes;
        script["nodes"] = nodes = [];
        return nodes;
    }

    private static string KeyOf(JsonNode? node) => (node as JsonObject)?["index"]?.ToString() ?? "";

    private static JsonObject Find(JsonObject script, string key) => Nodes(script).FirstOrDefault(n => KeyOf(n) == key) as JsonObject ?? throw new ModEditException("It isn't there any more.");

    private static ScriptStep Step(JsonObject script, string key) => new(key, Find(script, key));

    private static List<string> Links(JsonObject node) => [.. (node["links"] as JsonArray ?? []).Select(l => l?.ToString() ?? "")];

    private static void Put(JsonObject node, string field, JsonNode? value) => FormEdits.Set(node, Node, FieldPath.Root.Field(field), value);

    // A key's a number where it's the script's definer that gave it, and else a name.
    private static JsonNode Key(string key) => int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : key;

    private static void Link(JsonObject node, IEnumerable<string> to) => Put(node, "links", to.Select(Key).ToArray() is { Length: > 0 } links ? new JsonArray(links) : null);

    private static JsonObject Made(JsonObject script, ScriptNames names, string text, string? speaker, string? near)
    {
        var node = new JsonObject { ["index"] = Key(names.Next(script, text)), ["kind"] = "Line" };
        if (speaker is not null)
            node["speaker"] = speaker;
        node["text"] = text;
        var nodes = Nodes(script);
        var at = near is null ? -1 : nodes.ToList().FindIndex(n => KeyOf(n) == near);
        nodes.Insert(at < 0 ? nodes.Count : at + 1, node);
        return node;
    }

    private static JsonObject End() => new() { ["op"] = "script.end" };

    private static bool Ends(JsonObject node) => (string?)(node["effect"] as JsonObject)?["op"] is { } op && Enders.Contains(op);

    /// <summary>Takes a field out of one node and puts it in another.</summary>
    private static void HandOn(JsonObject from, JsonObject to, string field)
    {
        var value = from[field];
        from.Remove(field);
        if (value is not null)
            Put(to, field, value);
    }

    /// <summary>Has everything that leads to a node lead to another.</summary>
    private static void Lead(JsonObject script, string from, string to)
    {
        foreach (var node in Nodes(script).OfType<JsonObject>())
        {
            if (Links(node) is var links && links.Contains(from))
                // A menu offers a choice once.
                Link(node, links.Contains(to) && (string?)node["kind"] != "If" ? links.Where(l => l != from) : links.Select(l => l == from ? to : l));
        }
    }

    /// <summary>Takes nodes out, and every link to them.</summary>
    private static void Take(JsonObject script, IReadOnlyCollection<string> keys)
    {
        var nodes = Nodes(script);
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (keys.Contains(KeyOf(nodes[i])))
                nodes.RemoveAt(i);
        }
        foreach (var node in nodes.OfType<JsonObject>())
        {
            if (Links(node) is not { Count: > 0 } links || !links.Any(keys.Contains))
                continue;
            var left = links.Where(l => !keys.Contains(l)).ToList();
            // A test goes somewhere either way, and with nowhere left to go it's no test, nor a menu a menu.
            Link(node, (string?)node["kind"] == "If" && left.Count > 0 ? [left[0], left[0]] : left);
            if (left.Count > 0 || (string?)node["kind"] == "Line")
                continue;
            node["kind"] = "Line";
            node.Remove("condition");
            node["text"] ??= "";
        }
    }

    // ---- Adding -----------------------------------------------------------------------------------------------------------

    /// <summary>Makes a script with nothing in it start with a line that says nothing yet, after which it ends.</summary>
    public static void Begin(JsonObject script, string? speaker = null)
    {
        if (Nodes(script).Count > 0)
            return;
        var node = new JsonObject { ["index"] = 0, ["kind"] = "Line" };
        if (speaker is not null)
            node["speaker"] = speaker;
        node["text"] = "";
        node["effect"] = End();
        Nodes(script).Add(node);
    }

    /// <summary>
    /// Adds a line after a node, and returns its key. After a line it takes over where that one went, and what ended the script there, so a talk's end is always after its last line. After a menu
    /// or a case it's another choice, and after a test it's where it goes when the test holds.
    /// </summary>
    public static string AddAfter(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null)
    {
        var step = Step(script, key);
        if (step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
            return AddChoice(script, key, names, text, speaker);
        if (step.Kind == ScriptNodeKind.If)
            return AddOn(script, key, 0, names, text, speaker);
        var node = Made(script, names, text, speaker, key);
        HandOn(step.Json, node, "links");
        if (step.Ends)
            HandOn(step.Json, node, "effect");
        Link(step.Json, [KeyOf(node)]);
        return KeyOf(node);
    }

    /// <summary>Adds a line on one of a node's ways, before what that leads to, and returns its key.</summary>
    public static string AddOn(JsonObject script, string key, int slot, ScriptNames names, string text = "", string? speaker = null)
    {
        var from = Find(script, key);
        var links = Links(from);
        var node = Made(script, names, text, speaker, key);
        if (slot < links.Count)
        {
            if (Nodes(script).FirstOrDefault(n => KeyOf(n) == links[slot]) is JsonObject next && next["selects"] is not null)
                HandOn(next, node, "selects");
            Link(node, [links[slot]]);
            links[slot] = KeyOf(node);
        }
        else
        {
            Put(node, "effect", End());
            links.Add(KeyOf(node));
        }
        Link(from, links);
        return KeyOf(node);
    }

    /// <summary>Adds a line before a node, which everything that led there leads to, and returns its key. Before a choice it's another choice.</summary>
    /// <remarks>The script's first node is the one it starts at, so what it says moves on to a new one.</remarks>
    public static string AddBefore(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null)
    {
        if (ChoiceOf(script, key) is var (menu, slot) && Step(script, menu).Kind == ScriptNodeKind.Menu)
            return AddChoice(script, menu, names, text, speaker, slot);
        var there = Find(script, key);
        if (key == ScriptGraph.Start)
        {
            var moved = Made(script, names, Step(script, key).Text, null, key);
            foreach (var field in there.Select(f => f.Key).Where(f => f != "index").ToList())
                HandOn(there, moved, field);
            if ((string?)moved["kind"] == "If" && (string?)moved["text"] == "")
                moved.Remove("text");
            there["kind"] = "Line";
            Put(there, "speaker", speaker);
            Put(there, "text", text);
            Link(there, [KeyOf(moved)]);
            return key;
        }
        var node = Made(script, names, text, speaker, null);
        Nodes(script).Remove(node);
        Nodes(script).Insert(Nodes(script).IndexOf(there), node);
        Lead(script, key, KeyOf(node));
        if (there["selects"] is not null)
            HandOn(there, node, "selects");
        Link(node, [key]);
        return KeyOf(node);
    }

    /// <summary>The menu or case that a node is a choice of, and which of its choices, where that's the only way to it; else null.</summary>
    public static (string Menu, int Slot)? ChoiceOf(JsonObject script, string key)
    {
        (string, int)? only = null;
        foreach (var node in Nodes(script).OfType<JsonObject>())
        {
            if (Links(node).IndexOf(key) is >= 0 and var slot)
            {
                if (only is not null || (string?)node["kind"] is not ("Menu" or "Case"))
                    return null;
                only = (KeyOf(node), slot);
            }
        }
        return only;
    }

    /// <summary>
    /// Adds a choice to a menu, or to a line, which that makes a menu, and returns its key. It ends as the choice before it does: going on to where that goes, ending the talk, or
    /// going back to the menu. A line's first choice goes on to where the line did.
    /// </summary>
    /// <param name="at">Where among the choices it goes, or null for last.</param>
    public static string AddChoice(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null, int? at = null)
    {
        var step = Step(script, key);
        if (step.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test goes one way or the other by itself. Add the choice to a line.");
        if (step.Kind == ScriptNodeKind.Line && step.Text.Length == 0)
            throw new ModEditException("Choices go under something that's said. Write its text first.");
        if (step.Kind == ScriptNodeKind.Line)
        {
            var first = Made(script, names, text, speaker, key);
            Put(step.Json, "kind", "Menu");
            HandOn(step.Json, first, "links");
            if (step.Ends)
                HandOn(step.Json, first, "effect");
            Link(step.Json, [KeyOf(first)]);
            return KeyOf(first);
        }
        var like = at is { } place && place < step.Links.Count ? step.Links[place] : step.Links.LastOrDefault();
        var graph = new ScriptGraph(script);
        // Where the choice beside it comes to in the end, if it isn't parted again and it's nowhere that it alone leads to.
        var exit = graph.CardOf(like) is { Tail.Kind: ScriptNodeKind.Line, Exits: [var only] } card && !card.Leads(only) ? only : null;
        var node = Made(script, names, text, speaker, like ?? key);
        var links = step.Links.ToList();
        links.Insert(at ?? links.Count, KeyOf(node));
        Link(step.Json, links);
        if (step.Kind == ScriptNodeKind.Case)
            Put(node, "selects", NextRange(script, step));
        if (exit is { Goes: ScriptGoes.Ends } || like is null)
            Put(node, "effect", End());
        else if (exit is { Goes: ScriptGoes.On, IsBroken: false, To: { } to })
            Link(node, [to]);
        return KeyOf(node);
    }

    /// <summary>The value after those that a case's ways hold, for another.</summary>
    private static JsonObject NextRange(JsonObject script, ScriptStep @case)
    {
        var most = @case.Links.Select(l => (Nodes(script).FirstOrDefault(n => KeyOf(n) == l) as JsonObject)?["selects"] as JsonObject).OfType<JsonObject>()
            .Select(r => r["max"]?.GetValue<int>() ?? r["min"]?.GetValue<int>() ?? 0).DefaultIfEmpty(-1).Max();
        return new JsonObject { ["min"] = most + 1, ["max"] = most + 1 };
    }

    /// <summary>
    /// Adds a test before a node, which is where it goes when the test doesn't hold, with a line that says nothing yet for when it does. Returns the test's key and that line's. Before the first
    /// line that's another talk, which ends by itself; further on it's an aside, which comes back to the node.
    /// </summary>
    public static (string Test, string Holds) AddTest(JsonObject script, string key, JsonObject condition, ScriptNames names, string? speaker = null)
    {
        if (ChoiceOf(script, key) is var (menu, _) && Step(script, menu).Kind == ScriptNodeKind.Menu)
            throw new ModEditException("A choice is always offered. Put the test before the menu, or after the choice.");
        var test = AddBefore(script, key, names);
        var node = Find(script, test);
        node.Remove("text");
        node["kind"] = "If";
        Put(node, "condition", condition);
        var otherwise = Links(node)[0];
        var holds = Made(script, names, "", speaker, test);
        if (key == ScriptGraph.Start)
            Put(holds, "effect", End());
        else
            Link(holds, [otherwise]);
        Link(node, [KeyOf(holds), otherwise]);
        return (test, KeyOf(holds));
    }

    /// <summary>Has a line that's said go on by a number, the party's gold say: where it went, for every number until there are ways for others (<see cref="AddChoice"/>).</summary>
    public static void TurnToCase(JsonObject script, string key, JsonObject condition, ScriptNames names)
    {
        var step = Step(script, key);
        if (step.Kind != ScriptNodeKind.Line || step.Text.Length == 0)
            throw new ModEditException("It's a line that's said that goes on by a number.");
        if (step.Links.Count == 0 || new ScriptGraph(script).Into(step.Links[0]).Count > 1)
            AddAfter(script, key, names);
        var next = Find(script, Links(step.Json)[0]);
        Put(step.Json, "kind", "Case");
        Put(step.Json, "condition", condition);
        Put(next, "selects", new JsonObject { ["min"] = 0 });
    }

    /// <summary>
    /// Has something done as a node is left, after what's done there already, and returns the key of the node that does it. A node does one thing, so another is done by one after it that
    /// says nothing. What ends the script is done last, and where the node went on to isn't gone to any more.
    /// </summary>
    public static string AddEffect(JsonObject script, string key, JsonObject op, ScriptNames names)
    {
        var step = Step(script, key);
        var ends = Enders.Contains((string?)op["op"] ?? "");
        if (step.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test does nothing itself. Have a line after it do it.");
        if (step.Kind != ScriptNodeKind.Line)
        {
            if (step.Effect is not null)
                throw new ModEditException("It does something already as it's shown. Have the line before it do this.");
            Put(step.Json, "effect", op);
            return key;
        }
        var (graph, last) = (new ScriptGraph(script), step);
        // After those that follow it and only do something.
        while (last is { Effect: not null, Ends: false, Links: [var next] } && graph.Into(next).Count == 1
            && graph[next] is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Selects: null, Effect: not null } after)
            last = after;
        if (last.Effect is null || last.Ends && ends)
        {
            Put(last.Json, "effect", op);
            if (ends)
                Put(last.Json, "links", null);
            return last.Key;
        }
        var made = AddAfter(script, last.Key, names);
        if (last.Ends)
        {
            Put(last.Json, "effect", op);
            return last.Key;
        }
        Put(Find(script, made), "effect", op);
        if (ends)
            Put(Find(script, made), "links", null);
        return made;
    }

    // ---- Where it goes -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Has one of a node's ways go to another node, or to none, so that a line goes back to the menu. A line that ended the script no longer does. A line that nothing was written in yet, where it
    /// went before, goes with the way to it.
    /// </summary>
    /// <param name="slot">Which of its links, or past the last for one more.</param>
    public static void Go(JsonObject script, string key, int slot, string? to)
    {
        var was = Step(script, key).Links.ElementAtOrDefault(slot);
        Relink(script, key, slot, to);
        if (was is not null && was != ScriptGraph.Start && was != key && new ScriptGraph(script) is var graph && graph.Into(was).Count == 0
            && graph[was] is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Does: null or "script.end" })
            Take(script, [was]);
    }

    private static void Relink(JsonObject script, string key, int slot, string? to)
    {
        var step = Step(script, key);
        var links = step.Links.ToList();
        var chosen = to is null ? null : Find(script, to);
        if (step.Kind == ScriptNodeKind.Line)
        {
            if (step.Ends)
                step.Json.Remove("effect");
            Link(step.Json, to is null ? [] : [to]);
            return;
        }
        if (to is null)
        {
            if (step.Kind == ScriptNodeKind.If)
                throw new ModEditException("A test goes somewhere either way. Pick where instead, or take it out.");
            if (slot < links.Count)
                links.RemoveAt(slot);
        }
        else if (step.Kind != ScriptNodeKind.If && links.Contains(to))
        {
            throw new ModEditException("It's one of its choices already.");
        }
        else if (slot < links.Count)
        {
            links[slot] = to;
        }
        else
        {
            links.Add(to);
        }
        if (step.Kind == ScriptNodeKind.Case && chosen is not null && chosen["selects"] is null)
            Put(chosen, "selects", NextRange(script, step));
        Link(step.Json, links);
    }

    // ---- Taking out --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What <see cref="Remove"/> would take out: the node alone, or with what only it leads to. A line goes alone, as what led to it then leads on. A choice goes with its answer, a test with
    /// what it goes to when it holds, and a menu with its choices.
    /// </summary>
    public static IReadOnlyList<ScriptStep> Going(ScriptGraph graph, string key)
    {
        if (graph[key] is not { } step || graph.CardOf(key) is not { } card)
            return [];
        if (card.Head == step && card.Hang == ScriptHang.Beside && card.Under!.Tail.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
            return graph.Only(key);
        return step.Kind == ScriptNodeKind.Line ? [step] : [step, .. card.Hung.Where(h => h is { Hang: ScriptHang.Beside, IsShared: false }).SelectMany(h => graph.Only(h.Head.Key))];
    }

    /// <summary>Takes a node out, with what <see cref="Going"/> says goes with it, and has what led to it lead on. Returns the key of the node to go on from, or null for none.</summary>
    public static string? Remove(JsonObject script, string key)
    {
        var graph = new ScriptGraph(script);
        var step = graph[key] ?? throw new ModEditException("It isn't there any more.");
        var card = graph.CardOf(key)!;
        var going = Going(graph, key);
        var gone = going.Select(s => s.Key).ToHashSet();

        // A choice goes, and its menu is left with the others.
        if (card.Head == step && card.Hang == ScriptHang.Beside && card.Under!.Tail is { Kind: ScriptNodeKind.Menu or ScriptNodeKind.Case } menu)
        {
            var others = menu.Links.Where(l => l != key).ToList();
            Take(script, gone);
            if (others.Count > 0)
                return others[Math.Min(card.Slot!.Value, others.Count - 1)];
            var last = Find(script, menu.Key);
            // Where it came together with the ways back to the menu, the talk goes on.
            if (card.Under.Hung.FirstOrDefault(h => h.Hang == ScriptHang.Below) is { } on)
                Link(last, [on.Head.Key]);
            else if (last["effect"] is null && going.Any(s => s.Ends))
                Put(last, "effect", End());
            return menu.Key;
        }

        // Where it leads: a line's next, where a test goes otherwise, and where the choices of a menu come together again.
        var next = step.Kind switch
        {
            ScriptNodeKind.Line => step.Links.FirstOrDefault(),
            ScriptNodeKind.If => step.Links.ElementAtOrDefault(1),
            _ => card.Hung.FirstOrDefault(h => h.Hang == ScriptHang.Below)?.Head.Key,
        };
        if (next is null || gone.Contains(next) || graph[next] is null)
            return RemoveLast(script, graph, step, gone);

        if (key == ScriptGraph.Start)
        {
            // What's next is where it starts now.
            Take(script, [.. gone.Where(g => g != key)]);
            var (first, second) = (Find(script, key), Find(script, next));
            foreach (var field in first.Select(f => f.Key).Where(f => f != "index").ToList())
                first.Remove(field);
            foreach (var field in second.Select(f => f.Key).Where(f => f != "index").ToList())
                HandOn(second, first, field);
            Lead(script, next, key);
            Nodes(script).Remove(second);
            return key;
        }
        if (step.Selects is not null && graph[next]!.Selects is null)
            HandOn(step.Json, Find(script, next), "selects");
        Lead(script, key, next);
        Take(script, gone);
        return next;
    }

    /// <summary>Takes out a node that nothing comes after. Where the script ends there, what led to it ends it.</summary>
    private static string? RemoveLast(JsonObject script, ScriptGraph graph, ScriptStep step, HashSet<string> gone)
    {
        var from = graph.Into(step.Key).Select(f => graph[f.From]!).Where(f => !gone.Contains(f.Key)).Distinct().ToList();
        var stays = step.Key == ScriptGraph.Start || from.Any(f => f.Kind == ScriptNodeKind.If) || step.Ends && from.Any(f => f is not { Kind: ScriptNodeKind.Line, Effect: null });
        if (!stays)
        {
            foreach (var before in step.Ends ? from : [])
                Put(before.Json, "effect", step.Effect!.DeepClone());
            Take(script, gone);
            return from.FirstOrDefault()?.Key;
        }
        // It has to be there, as where the script starts, a test goes or the talk ends: so only what it says goes.
        if (step is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Setup.Count: 0 } && (step.Effect is null || step.Ends))
            throw new ModEditException(step.Key == ScriptGraph.Start ? "A script has to start somewhere, so its first line stays."
                : from.Any(f => f.Kind == ScriptNodeKind.If) ? "A test goes somewhere either way, so something stays here. Take out the test, or have it go elsewhere." : "The talk ends here. Have what leads here go on to something first.");
        Take(script, [.. gone.Where(g => g != step.Key)]);
        step.Json["kind"] = "Line";
        step.Json["text"] = "";
        foreach (var field in new[] { "speaker", "setup", "condition", step.Ends ? "" : "effect", step.Kind == ScriptNodeKind.Line ? "" : "links" })
            step.Json.Remove(field);
        return step.Key;
    }

    /// <summary>Takes out what a node does. One that then says and does nothing goes itself. Returns the key of the node to go on from.</summary>
    public static string? RemoveEffect(JsonObject script, string key)
    {
        var step = Step(script, key);
        if (step is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Ends: false, Links.Count: > 0 } && key != ScriptGraph.Start)
            return Remove(script, key);
        step.Json.Remove("effect");
        return key;
    }

    // ---- Moving and copying ------------------------------------------------------------------------------------------------

    /// <summary>Moves a choice among its menu's, or a line among those it's read with, one place up or down. Returns the key it has then, or null where there's no place that way.</summary>
    public static string? Move(JsonObject script, string key, int by, ScriptNames names)
    {
        var graph = new ScriptGraph(script);
        var card = graph.CardOf(key) ?? throw new ModEditException("It isn't there any more.");
        var place = card.Steps.ToList().FindIndex(s => s.Key == key);
        if (place == 0 && ChoiceOf(script, key) is var (menu, slot))
        {
            var links = graph[menu]!.Links.ToList();
            if (slot + by < 0 || slot + by >= links.Count)
                return null;
            (links[slot], links[slot + by]) = (links[slot + by], links[slot]);
            Link(Find(script, menu), links);
            return key;
        }
        // What's said changes places and the nodes stay, so that all that leads to them and on from them does still. A choice stays first in its answer.
        var to = place + by;
        if (to < 0 || to >= card.Steps.Count || to == 0 && ChoiceOf(script, card.Head.Key) is not null || card.Steps[to].Kind != ScriptNodeKind.Line || card.Steps[place].Kind != ScriptNodeKind.Line)
            return null;
        var (first, second) = by < 0 ? (card.Steps[to], card.Steps[place]) : (card.Steps[place], card.Steps[to]);
        // The end stays last.
        if (second.Ends && first.Effect is not null)
            AddAfter(script, second.Key, names);
        var isEnd = Ends(second.Json);
        foreach (var field in new[] { "speaker", "text", "setup", "effect" })
        {
            if (field == "effect" && isEnd)
                continue;
            var (was, now) = (first.Json[field]?.DeepClone(), second.Json[field]?.DeepClone());
            if (field == "text")
                (first.Json[field], second.Json[field]) = (now ?? "", was ?? "");
            else
            {
                Put(first.Json, field, now);
                Put(second.Json, field, was);
            }
        }
        return card.Steps[to].Key;
    }

    /// <summary>Adds a copy of a node after it, and returns its key: of a choice, another choice that goes where it goes, and else a line after it that says and does the same.</summary>
    public static string Duplicate(JsonObject script, string key, ScriptNames names)
    {
        var step = Step(script, key);
        if (step.Kind != ScriptNodeKind.Line)
            throw new ModEditException("Only a line can be copied, not where the talk parts.");
        JsonObject copy;
        if (ChoiceOf(script, key) is var (menu, slot))
        {
            copy = Made(script, names, step.Text, step.Speaker, key);
            foreach (var field in new[] { "effect", "links", "selects" })
                Put(copy, field, step.Json[field]?.DeepClone());
            var links = Links(Find(script, menu));
            links.Insert(slot + 1, KeyOf(copy));
            Link(Find(script, menu), links);
        }
        else
        {
            copy = Find(script, AddAfter(script, key, names, step.Text, step.Speaker));
            if (!step.Ends)
                Put(copy, "effect", step.Effect?.DeepClone());
        }
        Put(copy, "setup", step.Json["setup"]?.DeepClone());
        return KeyOf(copy);
    }

    // ---- Who speaks ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Who's likeliest to say a line put after a node: the other of the two who are talking, as the lines that lead there tell, or after one who speaks alone the one other who talks here, else the
    /// player.
    /// </summary>
    /// <param name="player">Who the player is, who says what's chosen.</param>
    public static string? NextSpeaker(ScriptGraph graph, string key, string? player)
    {
        var said = new List<string>();
        var seen = new HashSet<string>();
        for (var at = graph[key]; at is not null && seen.Add(at.Key) && said.Count < 2;)
        {
            if (at.Speaker is { } speaker && !said.Contains(speaker))
                said.Add(speaker);
            at = graph.Before(at.Key) ?? (graph.CardOf(at.Key) is { } card && card.Head == at ? card.Under?.Tail : null);
        }
        if (said.Count != 1)
            return said.ElementAtOrDefault(1) ?? (graph.Speakers is [var alone] ? alone : null);
        var others = graph.Speakers.Where(s => s != said[0]).ToList();
        return others.Count == 1 ? others[0] : others.Contains(player!) || others.Count == 0 && player != said[0] ? player : said[0];
    }

    /// <summary>Who's likeliest to say a choice: whoever says the menu's others, else the player.</summary>
    public static string? ChoiceSpeaker(ScriptGraph graph, string key, string? player) =>
        graph[key] is { Kind: not ScriptNodeKind.Line } menu ? menu.Links.Select(l => graph[l]?.Speaker).LastOrDefault(s => s is not null) ?? player : player;
}

/// <summary>The keys that new nodes of a script are given: the next number in the mod's own, and in another's a name in the mod's namespace, made from what's said.</summary>
/// <param name="mod">The mod whose nodes they are.</param>
/// <param name="isOwn">Whether the script is the mod's own.</param>
public sealed class ScriptNames(string mod, bool isOwn)
{
    /// <summary>A key no node has.</summary>
    public string Next(JsonObject script, string text)
    {
        var taken = (script["nodes"] as JsonArray ?? []).Select(n => (n as JsonObject)?["index"]?.ToString()).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (isOwn)
            return (taken.Select(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).DefaultIfEmpty(-1).Max() + 1).ToString(CultureInfo.InvariantCulture);
        var words = ModSession.IdFor(text.Replace("{player}", "", StringComparison.Ordinal)).Split('_', StringSplitOptions.RemoveEmptyEntries);
        var name = $"{mod}:{(words.Length == 0 ? "line" : string.Join('_', words.Take(4)))}";
        var free = name;
        for (var n = 2; taken.Contains(free); n++)
            free = string.Create(CultureInfo.InvariantCulture, $"{name}_{n}");
        return free;
    }
}
