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
    public static bool IsStaging(string op) => ScriptOp.Stages(op);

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

    /// <summary>The ops of a node that start a side track at another node.</summary>
    private static IEnumerable<JsonObject> Starts(JsonObject node) => (node["setup"] as JsonArray ?? []).OfType<JsonObject>().Where(op => (string?)op["op"] == "track.start" && op["node"] is not null);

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

    private static void SetThen(JsonObject node, string? to) => Put(node, "then", to is null ? null : Key(to));

    /// <summary>Has everything that leads to a node lead to another.</summary>
    private static void Lead(JsonObject script, string from, string to)
    {
        foreach (var node in Nodes(script).OfType<JsonObject>())
        {
            if (node["then"]?.ToString() == from)
                SetThen(node, to);
            if (Links(node) is var links && links.Contains(from))
                // A menu offers a choice once.
                Link(node, links.Contains(to) && (string?)node["kind"] != "If" ? links.Where(l => l != from) : links.Select(l => l == from ? to : l));
            foreach (var start in Starts(node).Where(s => s["node"]!.ToString() == from))
                start["node"] = Key(to);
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
            if (Starts(node).Where(s => keys.Contains(s["node"]!.ToString())).ToList() is { Count: > 0 } starts)
                Put(node, "setup", ((JsonArray)node["setup"]!).Where(op => !starts.Contains(op)).Select(op => op?.DeepClone()).ToArray() is { Length: > 0 } stays ? new JsonArray(stays) : null);
            if (node["then"]?.ToString() is { } then && keys.Contains(then))
                SetThen(node, null);
            if (Links(node) is not { Count: > 0 } links || !links.Any(keys.Contains))
                continue;
            var left = links.Where(l => !keys.Contains(l)).ToList();
            // A test goes somewhere either way, and with nowhere left to go it's no test, nor a menu a menu.
            Link(node, (string?)node["kind"] == "If" && left.Count > 0 ? [left[0], left[0]] : left);
            if (left.Count > 0 || (string?)node["kind"] is "Line" or "InTurn")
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
    /// or a case it's another choice, after a test it's where it goes when the test holds, and after a node that goes to its links in turn it's what comes after them all.
    /// </summary>
    public static string AddAfter(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null)
    {
        var step = Step(script, key);
        return AddOn(script, key, step.Kind switch { ScriptNodeKind.Menu or ScriptNodeKind.Case => step.Links.Count, ScriptNodeKind.InTurn => ScriptStep.After, _ => 0 }, names, text, speaker);
    }

    /// <summary>Adds a line on one of a node's ways, before what that leads to, and returns its key. A line has one way, and past the last of a menu's, a case's or those gone to in turn it's another (<see cref="AddChoice"/>).</summary>
    public static string AddOn(JsonObject script, string key, int slot, ScriptNames names, string text = "", string? speaker = null)
    {
        var step = Step(script, key);
        if (step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case or ScriptNodeKind.InTurn && slot >= step.Links.Count)
            return AddChoice(script, key, names, text, speaker);
        var from = step.Json;
        var links = Links(from);
        var node = Made(script, names, text, speaker, key);
        if (step.Kind == ScriptNodeKind.Line)
        {
            HandOn(from, node, "links");
            if (step.Ends)
                HandOn(from, node, "effect");
            Link(from, [KeyOf(node)]);
            return KeyOf(node);
        }
        if (slot == ScriptStep.After)
        {
            Link(node, step.Then is { } then ? [then] : []);
            SetThen(from, KeyOf(node));
            return KeyOf(node);
        }
        if (slot < links.Count)
        {
            if (Nodes(script).FirstOrDefault(n => KeyOf(n) == links[slot]) is JsonObject next && next["selects"] is not null)
                HandOn(next, node, "selects");
            Link(node, [links[slot]]);
            links[slot] = KeyOf(node);
        }
        else
        {
            // Where a test isn't so, with something to go back to, it did that.
            if (new ScriptGraph(script) is var graph && graph.MenuOver(graph.CardOf(key)!) is null)
                Put(node, "effect", End());
            links.Add(KeyOf(node));
        }
        Link(from, links);
        return KeyOf(node);
    }

    /// <summary>
    /// Adds a line before a node, which everything that led there leads to, and returns its key. Before a choice it's another choice. What comes back to a line's choices from under them goes past it, as
    /// going back with no link does.
    /// </summary>
    /// <remarks>The script's first node is the one it starts at, so what it says moves on to a new one.</remarks>
    public static string AddBefore(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null)
    {
        if (ChoiceOf(script, key) is var (menu, slot) && Step(script, menu).Kind == ScriptNodeKind.Menu)
            return AddChoice(script, menu, names, text, speaker, slot);
        var there = Find(script, key);
        var back = Returning(script, key);
        if (key == ScriptGraph.Start)
        {
            var moved = Made(script, names, Step(script, key).Text, null, key);
            foreach (var field in there.Select(f => f.Key).Where(f => f != "index").ToList())
                HandOn(there, moved, field);
            if ((string?)moved["kind"] is "If" or "InTurn" && (string?)moved["text"] == "")
                moved.Remove("text");
            there["kind"] = "Line";
            Put(there, "speaker", speaker);
            Put(there, "text", text);
            Link(there, [KeyOf(moved)]);
            GoPast(key, KeyOf(moved));
            return key;
        }
        var node = Made(script, names, text, speaker, null);
        Nodes(script).Remove(node);
        Nodes(script).Insert(Nodes(script).IndexOf(there), node);
        Lead(script, key, KeyOf(node));
        GoPast(KeyOf(node), key);
        if (there["selects"] is not null)
            HandOn(there, node, "selects");
        Link(node, [key]);
        return KeyOf(node);

        void GoPast(string made, string to)
        {
            foreach (var from in back.Select(f => Find(script, f)))
            {
                Link(from, Links(from).Select(l => l == made ? to : l));
                if (from["then"]?.ToString() == made)
                    SetThen(from, to);
            }
        }
    }

    /// <summary>The nodes that lead back to a menu, a case or an in-turn node from what only it leads to. None for any other node.</summary>
    private static List<string> Returning(JsonObject script, string key)
    {
        var graph = new ScriptGraph(script);
        if (graph[key]?.Kind is not (ScriptNodeKind.Menu or ScriptNodeKind.Case or ScriptNodeKind.InTurn))
            return [];
        var card = graph.CardOf(key);
        return [.. graph.Into(key).Select(f => f.From).Distinct().Where(IsUnder)];

        bool IsUnder(string from)
        {
            for (var at = graph.CardOf(from)!; at.Under is { } under; at = under)
            {
                // From what comes after those gone to in turn it's to begin them again.
                if (under == card)
                    return at.Slot != ScriptStep.After;
            }
            return false;
        }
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

    /// <summary>The node that goes to this one as one of its links in turn, and which of them it is, where that's the only way to it; else null.</summary>
    public static (string InTurn, int Slot)? WayOf(JsonObject script, string key)
    {
        var from = Nodes(script).OfType<JsonObject>().Where(n => Links(n).Contains(key) || n["then"]?.ToString() == key).ToList();
        return from is [var only] && (string?)only["kind"] == "InTurn" && Links(only).IndexOf(key) is >= 0 and var slot && only["then"]?.ToString() != key ? (KeyOf(only), slot) : null;
    }

    /// <summary>Whether a node is offered as a choice, by a menu or by a case that has another for the same number, whatever else leads to it: so it has to say something, and be left as a line is.</summary>
    private static bool IsOffered(JsonObject script, string key)
    {
        return Nodes(script).OfType<JsonObject>().Any(n => Links(n) is var links && links.Contains(key)
            && ((string?)n["kind"] == "Menu" || (string?)n["kind"] == "Case" && Range(key) is var (least, most) && links.Any(l => l != key && Range(l) is var (min, max) && min <= most && least <= max)));

        (int Min, int Max)? Range(string of) => (Nodes(script).FirstOrDefault(n => KeyOf(n) == of) as JsonObject)?["selects"] is JsonObject range
            ? (range["min"]?.GetValue<int>() ?? 0, range["max"]?.GetValue<int>() ?? int.MaxValue) : null;
    }

    /// <summary>Has the lines after one that go back to what's over it, a menu's choices or the next in turn, name what they go back to, as it's about to have choices of its own, which they'd go back to instead.</summary>
    private static void NameMenu(JsonObject script, string key)
    {
        var graph = new ScriptGraph(script);
        var (seen, next) = (new HashSet<string>(), new Stack<string>([key]));
        while (next.TryPop(out var at))
        {
            if (!seen.Add(at) || graph[at] is not { Kind: ScriptNodeKind.Line or ScriptNodeKind.If or ScriptNodeKind.InTurn } step)
                continue;
            if (step.Kind == ScriptNodeKind.InTurn)
            {
                // Its links come back to it itself, and it's after them that it goes back to what's over it.
                if (step.Then is { } then)
                    next.Push(then);
                else if (graph.MenuOver(graph.CardOf(at)!) is { } over)
                    SetThen(step.Json, over.Key);
                continue;
            }
            if (step is { Kind: ScriptNodeKind.If, Links: [var only] } && graph.MenuOver(graph.CardOf(at)!) is { } otherwise)
                Link(step.Json, [only, otherwise.Key]);
            if (step is { Kind: ScriptNodeKind.Line, Ends: false, Links.Count: 0 })
            {
                var menus = graph.MenusTo(at);
                if (menus.Count > 1)
                    throw new ModEditException("What comes after it goes back to one line's choices or another's, by how the talk came there, so it can't have choices of its own. Pick where that goes first.");
                Link(step.Json, menus);
            }
            foreach (var to in step.Goes)
                next.Push(to);
        }
    }

    /// <summary>
    /// Has something done before a line with choices, by a line that says nothing, and returns that one's key. Were it the line's own it would be done again each time the talk comes back to the
    /// choices, which goes past what's before them (<see cref="AddBefore"/>).
    /// </summary>
    private static string DoBefore(JsonObject script, string key, JsonObject op, ScriptNames names)
    {
        if (IsOffered(script, key))
            throw new ModEditException("It's a choice with choices of its own, and nothing can be done between them. Put a line after the choice, and the choices under that.");
        var made = AddBefore(script, key, names);
        Put(Find(script, made), "effect", op);
        return made;
    }

    /// <summary>
    /// Adds a choice to a menu, or to a line, which that makes a menu, and returns its key. It ends as the choice before it does: going on to where that goes, ending the talk, or
    /// going back to the menu. To a node that goes to its links in turn it adds another of those, which comes back to it. A line's first choice goes on to where the line did, back to the choices over it say, and what the line did is done before it (<see cref="AddEffect"/>).
    /// </summary>
    /// <param name="at">Where among the choices it goes, or null for last.</param>
    public static string AddChoice(JsonObject script, string key, ScriptNames names, string text = "", string? speaker = null, int? at = null)
    {
        var step = Step(script, key);
        if (step.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test goes one way or the other by itself. Add the choice to a line.");
        if (step.Kind == ScriptNodeKind.InTurn)
        {
            var way = Made(script, names, text, speaker, step.Links.ElementAtOrDefault((at ?? step.Links.Count) - 1) ?? key);
            var ways = step.Links.ToList();
            ways.Insert(at ?? ways.Count, KeyOf(way));
            Link(step.Json, ways);
            return KeyOf(way);
        }
        if (step.Kind == ScriptNodeKind.Line && step.Text.Length == 0)
            throw new ModEditException("Choices go under something that's said. Write its text first.");
        if (step.Kind == ScriptNodeKind.Line)
        {
            if (IsOffered(script, key))
                throw new ModEditException("A choice can't have choices of its own. Write what's said to it first, and put them under that.");
            NameMenu(script, key);
            var first = AddAfter(script, key, names, text, speaker);
            Put(step.Json, "kind", "Menu");
            if (step is { Ends: false, Effect: { } does })
            {
                step.Json.Remove("effect");
                DoBefore(script, key, does, names);
            }
            return first;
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
    /// Has the script go to several places in turn after a node (docs/systems/scripts.md#in-turn), by a node made for it with nothing in it yet, and returns that one's key: where the script went is where it
    /// goes after them all. A line that neither says nor does anything, as a new script has, becomes it.
    /// </summary>
    public static string AddInTurn(JsonObject script, string key, ScriptNames names)
    {
        var step = Step(script, key);
        if (step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
            throw new ModEditException("What comes after it goes by which is taken. Have what a choice leads to go to several in turn.");
        var made = step is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Setup.Count: 0, Selects: null, Does: null or "script.end" } && !IsOffered(script, key) ? step.Json
            : Find(script, AddAfter(script, key, names));
        // An end that's no more than an end is only for a talk that has to be told, and one that others run needn't be.
        var ends = made["effect"] is JsonObject end && (made != step.Json || Links(made).Count > 0) ? end.DeepClone() : null;
        var on = Links(made).FirstOrDefault();
        foreach (var field in new[] { "effect", "links", "text", "speaker" })
            made.Remove(field);
        made["kind"] = "InTurn";
        if (ends is not null)
        {
            var last = Made(script, names, "", null, KeyOf(made));
            Put(last, "effect", ends);
            on = KeyOf(last);
        }
        SetThen(made, on);
        return KeyOf(made);
    }

    /// <summary>
    /// Adds a test before a node, which is where it goes when the test doesn't hold, with a line that says nothing yet for when it does. Returns the test's key and that line's. Before the first
    /// line that's another talk, which ends by itself; further on it's an aside, which comes back to the node. Before one of those gone to in turn it's whether that one's gone to at all, so that's
    /// where it goes when it holds, and otherwise it's on to the next.
    /// </summary>
    public static (string Test, string Holds) AddTest(JsonObject script, string key, JsonObject condition, ScriptNames names, string? speaker = null)
    {
        if (IsOffered(script, key))
            throw new ModEditException("A choice is always offered. Put the test before the menu, or after the choice.");
        var test = AddBefore(script, key, names);
        var node = Find(script, test);
        node.Remove("text");
        node["kind"] = "If";
        Put(node, "condition", condition);
        var otherwise = Links(node)[0];
        if (WayOf(script, test) is not null)
            return (test, key);
        var holds = Made(script, names, "", speaker, test);
        if (key == ScriptGraph.Start)
            Put(holds, "effect", End());
        else
            Link(holds, [otherwise]);
        Link(node, [KeyOf(holds), otherwise]);
        return (test, KeyOf(holds));
    }

    /// <summary>
    /// Has a line that's said go on by a number, the party's gold say: where it went, for every number until there are ways for others (<see cref="AddChoice"/>). What it did is done before it
    /// (<see cref="AddEffect"/>). Returns the key it has then.
    /// </summary>
    public static string TurnToCase(JsonObject script, string key, JsonObject condition, ScriptNames names)
    {
        var step = Step(script, key);
        if (step.Kind != ScriptNodeKind.Line || step.Text.Length == 0)
            throw new ModEditException("It's a line that's said that goes on by a number.");
        if (IsOffered(script, key))
            throw new ModEditException("A choice doesn't go on by a number itself. Write what's said to it first, and have that do it.");
        var graph = new ScriptGraph(script);
        NameMenu(script, key);
        // What only it leads to is its way for every number. Anything else has other ways to it, which go by none.
        if (step.Goes is not [var on] || on == ScriptGraph.Start || graph[on] is null || graph.Into(on).Count > 1)
            on = AddAfter(script, key, names);
        Put(step.Json, "kind", "Case");
        Put(step.Json, "condition", condition);
        Put(Find(script, on), "selects", new JsonObject { ["min"] = 0 });
        if (step is not { Ends: false, Effect: { } does })
            return key;
        step.Json.Remove("effect");
        return Links(Find(script, DoBefore(script, key, does, names)))[0];
    }

    /// <summary>
    /// Has something done as a node is left, after what's done there already, and returns the key of the node that does it. A node does one thing, so another is done by one after it that
    /// says nothing, what's done where there are choices by one before (<see cref="DoBefore"/>), and what's done where several are gone to in turn by one after them all. What ends the script is done last, and where the node went on to isn't gone to any more.
    /// </summary>
    public static string AddEffect(JsonObject script, string key, JsonObject op, ScriptNames names)
    {
        var step = Step(script, key);
        var ends = Enders.Contains((string?)op["op"] ?? "");
        if (step.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test does nothing itself. Have a line after it do it.");
        if (step.Kind == ScriptNodeKind.InTurn)
            return AddEffect(script, AddAfter(script, key, names), op, names);
        if (step.Kind != ScriptNodeKind.Line)
            return ends ? throw new ModEditException("The talk goes on from here, so it can't end here. Have what it goes on to do this.") : DoBefore(script, key, op, names);
        var (graph, last) = (new ScriptGraph(script), step);
        // After those that follow it and only do something.
        while (last is { Effect: not null, Ends: false, Links: [var next] } && graph.Into(next).Count == 1
            && graph[next] is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Selects: null, Effect: not null } after)
            last = after;
        if (last.Ends && (string?)op["op"] == "script.end")
            return last.Key;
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

    /// <summary>
    /// Starts a side track as a node is reached (docs/systems/scripts.md#tracks), at a line made for it that says and does nothing yet, and returns that one's key. With no name given it's the first of
    /// beside, beside2 and so on that the script hasn't.
    /// </summary>
    public static string AddTrack(JsonObject script, string key, ScriptNames names, string? track = null)
    {
        if ((string?)script["mode"] != "Cutscene")
            throw new ModEditException("Only a cut-scene has side tracks, as it has a stage of its own.");
        var node = Find(script, key);
        var taken = Nodes(script).OfType<JsonObject>().SelectMany(Starts).Select(s => s["track"]?.ToString()).ToHashSet();
        for (var i = 1; track is null; i++)
            track = (i == 1 ? "beside" : $"beside{i}") is var name && !taken.Contains(name) ? name : null;
        var made = Made(script, names, "", null, null);
        var setup = (JsonArray?)node["setup"]?.DeepClone() ?? [];
        setup.Add(new JsonObject { ["op"] = "track.start", ["track"] = track, ["node"] = Key(KeyOf(made)) });
        Put(node, "setup", setup);
        return KeyOf(made);
    }

    // ---- Where it goes -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Has one of a node's ways go to another node, or to none, so that a line goes back to the menu. A line that only ended the script no longer does. A line that nothing was written in yet, where it
    /// went before, goes with the way to it.
    /// </summary>
    /// <param name="slot">Which of its links, or past the last for one more, or <see cref="ScriptStep.After"/>.</param>
    public static void Go(JsonObject script, string key, int slot, string? to)
    {
        var was = slot == ScriptStep.After ? Step(script, key).Then : Step(script, key).Links.ElementAtOrDefault(slot);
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
        if (slot == ScriptStep.After)
        {
            if (to == key)
                throw new ModEditException("It would begin again for ever. Have it go on to something.");
            SetThen(step.Json, to);
            return;
        }
        if (step.Kind == ScriptNodeKind.Line)
        {
            if (step.Ends && step.Does != "script.end")
                throw new ModEditException($"“{OpWords.Name(step.Does!)}” ends the talk, so nothing comes after it. Take that out first.");
            if (step.Ends)
                step.Json.Remove("effect");
            Link(step.Json, to is null ? [] : [to]);
            return;
        }
        if (to is null)
        {
            if (step.Kind == ScriptNodeKind.If && (slot == 0 || new ScriptGraph(script) is var graph && graph.MenuOver(graph.CardOf(key)!) is null))
                throw new ModEditException("A test goes somewhere either way. Pick where instead, or take it out.");
            if (slot < links.Count)
                links.RemoveAt(slot);
        }
        else if (step.Kind != ScriptNodeKind.If && links.Contains(to))
        {
            throw new ModEditException(step.Kind == ScriptNodeKind.InTurn ? "It goes there already." : "It's one of its choices already.");
        }
        else if (step.Kind == ScriptNodeKind.Menu && new ScriptStep(to, chosen!) is not { Kind: ScriptNodeKind.Line, Text.Length: > 0 })
        {
            throw new ModEditException((string?)chosen!["kind"] is "Menu" or "Case" ? "That goes on to choices of its own, which a choice can't have. Have a choice that leads there."
                : "A choice is something that's said, and that says nothing. Have a choice that leads there.");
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
    /// What <see cref="Remove"/> would take out: the node alone, or with what only it leads to. A line goes alone, as what led to it then leads on, but for a side track that it starts. A choice goes with its answer, a test with
    /// what it goes to when it holds, a menu with its choices, and one that goes to its links in turn with them.
    /// </summary>
    public static IReadOnlyList<ScriptStep> Going(ScriptGraph graph, string key)
    {
        if (graph[key] is not { } step || graph.CardOf(key) is not { } card)
            return [];
        if (card.Head == step && card.Hang == ScriptHang.Beside && card.Under!.Tail.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
            return graph.Only(key);
        // A side track goes with the line that starts it, where nothing else does.
        if (step.Kind == ScriptNodeKind.Line)
            return [step, .. card.Hung.Where(h => h.Hang == ScriptHang.Track && step.Starts.Any(s => s.Node == h.Head.Key) && !graph.Steps.Any(s => s != step && s.Starts.Any(t => t.Node == h.Head.Key))).SelectMany(h => graph.Only(h.Head.Key))];
        return [step, .. card.Hung.Where(h => h is { Hang: ScriptHang.Beside, IsShared: false }).SelectMany(h => graph.Only(h.Head.Key))];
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
            ScriptNodeKind.Line => step.Goes.FirstOrDefault(),
            ScriptNodeKind.If => step.Links.ElementAtOrDefault(1),
            ScriptNodeKind.InTurn => step.Then,
            _ => card.Hung.FirstOrDefault(h => h.Hang == ScriptHang.Below)?.Head.Key,
        };
        // What's gone to in turn may name what it goes back to, which isn't what's gone to in its place.
        if (next is null || gone.Contains(next) || graph[next] is null || WayOf(script, key)?.InTurn == next)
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
        if (IsOffered(script, key) && graph[next] is not { Kind: ScriptNodeKind.Line, Text.Length: > 0 })
            Withdraw(script, key, next);
        Lead(script, key, next);
        Take(script, gone);
        return next;
    }

    /// <summary>Has no menu offer a node, where what's after it can't be a choice in its place. A menu left with nothing to offer is a line that goes on to that.</summary>
    private static void Withdraw(JsonObject script, string key, string next)
    {
        foreach (var menu in Nodes(script).OfType<JsonObject>().Where(n => (string?)n["kind"] == "Menu" && Links(n).Contains(key)))
        {
            var others = Links(menu).Where(l => l != key).ToList();
            Link(menu, others.Count > 0 ? others : [next]);
            if (others.Count == 0)
                menu["kind"] = "Line";
        }
    }

    /// <summary>Takes out a node that nothing comes after. Where the script ends there, or by the choices that go with it, what led to it ends it.</summary>
    private static string? RemoveLast(JsonObject script, ScriptGraph graph, ScriptStep step, HashSet<string> gone)
    {
        var from = graph.Into(step.Key).Select(f => graph[f.From]!).Where(f => !gone.Contains(f.Key)).Distinct().ToList();
        // What was gone to in turn by itself isn't any more, and that's all.
        if (from.Count > 0 && from.All(f => f.Kind == ScriptNodeKind.InTurn))
        {
            Take(script, gone);
            return from[0].Key;
        }
        var end = step.Ends ? step.Effect : step.Kind is not (ScriptNodeKind.Line or ScriptNodeKind.InTurn) && gone.Any(g => graph[g]!.Ends) ? End() : null;
        var stays = step.Key == ScriptGraph.Start || from.Any(f => f.Kind == ScriptNodeKind.If) || end is not null && from.Any(f => f is not { Kind: ScriptNodeKind.Line, Effect: null });
        if (!stays)
        {
            foreach (var before in end is null ? [] : from)
                Put(before.Json, "effect", end!.DeepClone());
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
        foreach (var field in new[] { "speaker", "setup", "condition", step.Ends ? "" : "effect", step.Kind == ScriptNodeKind.Line ? "" : "links", "then" })
            step.Json.Remove(field);
        if (end is not null && !step.Ends)
            Put(step.Json, "effect", end);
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

    /// <summary>Moves a choice among its menu's, or one of those gone to in turn among them, or a line among those it's read with, one place up or down. Returns the key it has then, or null where there's no place that way.</summary>
    public static string? Move(JsonObject script, string key, int by, ScriptNames names)
    {
        var graph = new ScriptGraph(script);
        var card = graph.CardOf(key) ?? throw new ModEditException("It isn't there any more.");
        var place = card.Steps.ToList().FindIndex(s => s.Key == key);
        if (place == 0 && (ChoiceOf(script, key) ?? WayOf(script, key)) is var (menu, slot))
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
        if (to < 0 || to >= card.Steps.Count || Math.Min(place, to) == 0 && (IsOffered(script, card.Head.Key) || ChoiceOf(script, card.Head.Key) is not null) || card.Steps[to].Kind != ScriptNodeKind.Line || card.Steps[place].Kind != ScriptNodeKind.Line)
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

    /// <summary>Who's likeliest to say a choice: whoever says the menu's others, else the player. One of those gone to in turn is someone's of its own, so no one's until it's said whose.</summary>
    public static string? ChoiceSpeaker(ScriptGraph graph, string key, string? player) =>
        graph[key] is { Kind: ScriptNodeKind.InTurn } ? null : graph[key] is { Kind: not ScriptNodeKind.Line } menu ? menu.Links.Select(l => graph[l]?.Speaker).LastOrDefault(s => s is not null) ?? player : player;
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
        var words = ModSession.IdFor(ScriptText.WithoutNames(text)).Split('_', StringSplitOptions.RemoveEmptyEntries);
        var name = $"{mod}:{(words.Length == 0 ? "line" : string.Join('_', words.Take(4)))}";
        var free = name;
        for (var n = 2; taken.Contains(free); n++)
            free = string.Create(CultureInfo.InvariantCulture, $"{name}_{n}");
        return free;
    }
}
