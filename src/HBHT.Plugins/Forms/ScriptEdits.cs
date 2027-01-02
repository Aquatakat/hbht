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

    /// <summary>Has everything that leads to a node lead to another.</summary>
    private static void Lead(JsonObject script, string from, string to)
    {
        foreach (var node in Nodes(script).OfType<JsonObject>())
        {
            if (Links(node) is var links && links.Contains(from))
                // A menu offers a choice once.
                Link(node, links.Contains(to) && (string?)node["kind"] != "If" ? links.Where(l => l != from) : links.Select(l => l == from ? to : l));
            foreach (var start in Starts(node).Where(s => s["node"]!.ToString() == from))
                start["node"] = Key(to);
        }
    }

    /// <summary>Takes nodes out, and every link to them, and the stops of side tracks that went with them.</summary>
    /// <param name="keepsStops">Whether those stay, for a track that's to come back under its name.</param>
    private static void Take(JsonObject script, IReadOnlyCollection<string> keys, bool keepsStops = false)
    {
        var nodes = Nodes(script);
        var tracks = ScriptTracks.Names(script);
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (keys.Contains(KeyOf(nodes[i])))
                nodes.RemoveAt(i);
        }
        foreach (var node in nodes.OfType<JsonObject>())
        {
            if (Starts(node).Where(s => keys.Contains(s["node"]!.ToString())).ToList() is { Count: > 0 } starts)
                Put(node, "setup", ((JsonArray)node["setup"]!).Where(op => !starts.Contains(op)).Select(op => op?.DeepClone()).ToArray() is { Length: > 0 } stays ? new JsonArray(stays) : null);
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
        if (!keepsStops)
            ScriptTracks.RemoveStrayStops(script, tracks);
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
        return AddOn(script, key, step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case ? step.Links.Count : 0, names, text, speaker);
    }

    /// <summary>Adds a line on one of a node's ways, before what that leads to, and returns its key. A line has one way, and past the last of a menu's or a case's it's another choice (<see cref="AddAfter"/>).</summary>
    public static string AddOn(JsonObject script, string key, int slot, ScriptNames names, string text = "", string? speaker = null)
    {
        var step = Step(script, key);
        if (step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case && slot >= step.Links.Count)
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
        if (slot < links.Count)
        {
            if (Nodes(script).FirstOrDefault(n => KeyOf(n) == links[slot]) is JsonObject next && next["selects"] is not null)
                HandOn(next, node, "selects");
            Link(node, [links[slot]]);
            links[slot] = KeyOf(node);
        }
        else
        {
            // Where a test has no way on it goes back to the choices over it, and so does the line, or else the script is done.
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
            if ((string?)moved["kind"] == "If" && (string?)moved["text"] == "")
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
                Link(from, Links(from).Select(l => l == made ? to : l));
        }
    }

    /// <summary>The nodes that lead back to a menu or a case from what only it leads to. None for any other node.</summary>
    private static List<string> Returning(JsonObject script, string key)
    {
        var graph = new ScriptGraph(script);
        if (graph[key]?.Kind is not (ScriptNodeKind.Menu or ScriptNodeKind.Case))
            return [];
        var card = graph.CardOf(key);
        return [.. graph.Into(key).Select(f => f.From).Distinct().Where(IsUnder)];

        bool IsUnder(string from)
        {
            for (var at = graph.CardOf(from)!.Under; at is not null; at = at.Under)
            {
                if (at == card)
                    return true;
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

    /// <summary>Whether a node is offered as a choice, by a menu or by a case that has another for the same number, whatever else leads to it: so it has to say something, and be left as a line is.</summary>
    private static bool IsOffered(JsonObject script, string key)
    {
        return Nodes(script).OfType<JsonObject>().Any(n => Links(n) is var links && links.Contains(key)
            && ((string?)n["kind"] == "Menu" || (string?)n["kind"] == "Case" && Range(key) is var (least, most) && links.Any(l => l != key && Range(l) is var (min, max) && min <= most && least <= max)));

        (int Min, int Max)? Range(string of) => (Nodes(script).FirstOrDefault(n => KeyOf(n) == of) as JsonObject)?["selects"] is JsonObject range
            ? (range["min"]?.GetValue<int>() ?? 0, range["max"]?.GetValue<int>() ?? int.MaxValue) : null;
    }

    /// <summary>Has the lines after one that go back to the choices over it name the menu they go back to, as it's about to have choices of its own, which they'd go back to instead.</summary>
    private static void NameMenu(JsonObject script, string key)
    {
        var graph = new ScriptGraph(script);
        var (seen, next) = (new HashSet<string>(), new Stack<string>([key]));
        while (next.TryPop(out var at))
        {
            if (!seen.Add(at) || graph[at] is not { Kind: ScriptNodeKind.Line or ScriptNodeKind.If } step)
                continue;
            if (step is { Kind: ScriptNodeKind.Line, Ends: false, Links.Count: 0 } or { Kind: ScriptNodeKind.If, Links.Count: 1 })
            {
                var menus = graph.MenusTo(at);
                if (menus.Count > 1)
                    throw new ModEditException("What comes after it goes back to one line's choices or another's, by how the talk came there, so it can't have choices of its own. Pick where that goes first.");
                Link(step.Json, [.. step.Links, .. menus]);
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
    /// going back to the menu. A line's first choice goes on to where the line did, back to the choices over it say, and what the line did is done before it (<see cref="AddEffect"/>).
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
    /// Adds a test before a node, which is where it goes when the test doesn't hold, with a line that says nothing yet for when it does. Returns the test's key and that line's. Before the first
    /// line that's another talk, which ends by itself; further on it's an aside, which comes back to the node.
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
            throw new ModEditException("Only a line with text can branch on a number.");
        if (IsOffered(script, key))
            throw new ModEditException("A choice can't branch on a number itself. Write the reply to it first, and insert the test there.");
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
    /// says nothing, and what's done where there are choices by one before (<see cref="DoBefore"/>). What ends the script is done last, and where the node went on to isn't gone to any more.
    /// </summary>
    public static string AddEffect(JsonObject script, string key, JsonObject op, ScriptNames names)
    {
        var step = Step(script, key);
        var ends = Enders.Contains((string?)op["op"] ?? "");
        if (step.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test does nothing itself. Have a line after it do it.");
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
    /// Has a node run a script (docs/systems/scripts.md#calling-a-script), and returns the key of the node that does. One that runs some already runs it after those, and any other as something more that it does
    /// (<see cref="AddEffect"/>).
    /// </summary>
    public static string AddCalled(JsonObject script, string key, RecordId called, ScriptNames names)
    {
        if (Step(script, key) is not { IsCall: true } step)
            return AddEffect(script, key, new JsonObject { ["op"] = "script.call", ["scripts"] = new JsonArray(called.ToString()) }, names);
        SetCalled(step, [.. step.Calls, called.ToString()]);
        return key;
    }

    /// <summary>Moves one of the scripts that a node runs so many places down the list, or up it.</summary>
    public static void MoveCalled(JsonObject script, string key, int at, int by)
    {
        var step = Calling(script, key, at);
        var all = step.Calls.ToList();
        if (at + by < 0 || at + by >= all.Count)
            throw new ModEditException(by < 0 ? "It's the first already." : "It's the last already.");
        var moved = all[at];
        all.RemoveAt(at);
        all.Insert(at + by, moved);
        SetCalled(step, all);
    }

    /// <summary>Takes one of the scripts that a node runs off the list. The list stays, empty or not, as another mod may add to it.</summary>
    public static void RemoveCalled(JsonObject script, string key, int at)
    {
        var step = Calling(script, key, at);
        SetCalled(step, [.. step.Calls.Where((_, i) => i != at)]);
    }

    /// <summary>Has a node that runs scripts stop before the last of them once a condition holds, or with null, never.</summary>
    public static void StopWhen(JsonObject script, string key, JsonObject? condition)
    {
        if (Step(script, key) is not { IsCall: true } step)
            throw new ModEditException("It doesn't run a script, so there's nothing to stop.");
        FormEdits.Set(step.Json, Node, FieldPath.Root.Field("effect").Field("stopWhen"), condition);
    }

    private static ScriptStep Calling(JsonObject script, string key, int at) => Step(script, key) is var step && at >= 0 && at < step.Calls.Count ? step : throw new ModEditException("It doesn't run that script any more.");

    private static void SetCalled(ScriptStep step, IEnumerable<string> scripts) => step.Effect!["scripts"] = new JsonArray([.. scripts.Select(s => (JsonNode)s)]);

    /// <summary>
    /// Starts a side track as a node is reached (docs/systems/scripts.md#tracks), at a line made for it that says and does nothing yet, and returns that one's key. With no name given it's the first of
    /// beside, beside2 and so on that the script hasn't.
    /// </summary>
    public static string AddTrack(JsonObject script, string key, ScriptNames names, string? track = null)
    {
        if (ScriptLimits.ModeOf(script) != ScriptMode.Cutscene)
            throw new ModEditException("Only a cut-scene has side tracks, as it has a stage of its own.");
        var node = Find(script, key);
        track ??= FreeTrack(script, "beside");
        var made = Made(script, names, "", null, null);
        var setup = (JsonArray?)node["setup"]?.DeepClone() ?? [];
        setup.Add(new JsonObject { ["op"] = "track.start", ["track"] = track, ["node"] = Key(KeyOf(made)) });
        Put(node, "setup", setup);
        return KeyOf(made);
    }

    /// <summary>A name that none of a script's side tracks has: what's given, or that with the first free number from 2 after it.</summary>
    public static string FreeTrack(JsonObject script, string stem)
    {
        var taken = ScriptTracks.Names(script);
        var name = stem;
        for (var i = 2; taken.Contains(name); i++)
            name = $"{stem}{i}";
        return name;
    }

    /// <summary>What a side track that has a moving shot is called, with a number after the first. None needs stopping, as the last camera move to start has the camera, whichever track it's on.</summary>
    private const string CameraTrack = "camera";

    /// <summary>
    /// The side tracks that a node starts for its camera alone, as a moving shot's is: with which of the setup's ops starts each, and the nodes of it, which only move the camera and wait, and which
    /// nothing else goes to.
    /// </summary>
    public static IReadOnlyList<(int Op, string Track, IReadOnlyList<string> Nodes)> CameraTracks(ScriptGraph graph, string key)
    {
        var found = new List<(int, string, IReadOnlyList<string>)>();
        foreach (var (i, op) in (graph[key]?.Setup ?? []).Index())
        {
            if ((string?)op["op"] != "track.start" || op["loops"]?.ToString() == "true" || op["node"]?.ToString() is not { } first)
                continue;
            var nodes = new List<string>();
            for (var at = graph[first]; at is not null; at = at.Links is [var next] ? graph[next] : null)
            {
                if (nodes.Contains(at.Key) || at is not { Kind: ScriptNodeKind.Line, Text.Length: 0, Note: null, Does: null or "script.wait" or "camera.wait", Links.Count: <= 1 }
                    || !at.Setup.All(o => ((string?)o["op"])?.StartsWith("camera.", StringComparison.Ordinal) == true && (string?)o["op"] != "camera.time") || graph.Into(at.Key).Any(f => !nodes.Contains(f.From) && f.From != key))
                {
                    nodes.Clear();
                    break;
                }
                nodes.Add(at.Key);
            }
            if (nodes.Count > 0 && graph.Steps.SelectMany(s => s.Starts).Count(s => s.Node == first) == 1)
                found.Add((i, op["track"]?.ToString() ?? "", nodes));
        }
        return found;
    }

    /// <summary>Takes out the side tracks that a node starts for its camera alone (<see cref="CameraTracks"/>), and returns what the first was called, or null for none.</summary>
    /// <param name="keepsStops">Whether what stops them stays, for one that's to come back by that name.</param>
    public static string? RemoveCameraTracks(JsonObject script, string key, bool keepsStops = false)
    {
        var tracks = CameraTracks(new ScriptGraph(script), key);
        Take(script, [.. tracks.SelectMany(t => t.Nodes)], keepsStops);
        return tracks.Count > 0 ? tracks[0].Track : null;
    }

    /// <summary>Starts a side track as a node is reached that only moves the camera, in so many steps.</summary>
    /// <param name="track">What it's to be called, if no other is. Otherwise it's the first of camera, camera2 and so on that none is.</param>
    public static void AddCameraTrack(JsonObject script, string key, ScriptNames names, IReadOnlyList<(JsonArray? Setup, JsonObject? Effect)> steps, string? track = null)
    {
        var at = AddTrack(script, key, names, track is null || ScriptTracks.Names(script).Contains(track) ? FreeTrack(script, CameraTrack) : track);
        foreach (var (i, (setup, effect)) in steps.Index())
        {
            if (i > 0)
            {
                var next = Made(script, names, "", null, at);
                Link(Find(script, at), [KeyOf(next)]);
                at = KeyOf(next);
            }
            Put(Find(script, at), "setup", setup);
            Put(Find(script, at), "effect", effect);
        }
    }

    // ---- A line's shot -----------------------------------------------------------------------------------------------------

    /// <summary>Whether an op is part of a line's shot: anything done with the camera, but for how long later moves take by default.</summary>
    public static bool IsOfShot(JsonObject op) => (string?)op["op"] is { } kind && kind.StartsWith("camera.", StringComparison.Ordinal) && kind != "camera.time";

    /// <summary>The line whose shot a node has a part of: for a step of a moving shot's side track, the line that starts it, for a choice, its menu, as it's shown with that, and otherwise itself.</summary>
    public static string ShotLine(ScriptGraph graph, string key)
    {
        if (graph.CardOf(key)?.InTrack is { } track && graph.Steps.FirstOrDefault(s => s.Starts.Any(t => t.Node == track.Head.Key)) is { } starter && CameraTracks(graph, starter.Key).Any(t => t.Nodes.Contains(key)))
            return starter.Key;
        return graph.CardOf(key) is { IsChoice: true } card && card.Head.Key == key ? card.Under!.Tail.Key : key;
    }

    /// <summary>
    /// Gives a line another's shot, still or moving, in place of its own. What's left of a line that had nothing else goes too. A copy is by the same marks.
    /// </summary>
    /// <param name="copies">Whether the line it's from keeps it.</param>
    /// <returns>The key of the line that has it now.</returns>
    public static string MoveShot(JsonObject script, string from, string to, bool copies, ScriptNames names)
    {
        var graph = new ScriptGraph(script);
        (from, to) = (ShotLine(graph, from), ShotLine(graph, to));
        var (source, target) = (graph[from], graph[to]);
        if (source is null || target is null)
            throw new ModEditException("It isn't there any more.");
        if (from == to)
            throw new ModEditException("The shot is on that line already.");
        if (target.Kind == ScriptNodeKind.If)
            throw new ModEditException("A test shows nothing, so it has no shot. Drop it on a line.");
        List<JsonObject> ops = [.. source.Setup.Where(IsOfShot).Select(Copied)];
        var tracks = CameraTracks(graph, from).Select(t => (t.Track, Steps: t.Nodes.Select(n => (Setup: graph[n]!.Json["setup"]?.DeepClone() as JsonArray, Effect: graph[n]!.Effect is { } effect ? Copied(effect) : null)).ToList())).ToList();
        if (ops.Count == 0 && tracks.Count == 0)
            throw new ModEditException("That line has no shot of its own.");
        var were = ScriptTracks.Names(script);
        if (!copies)
            ClearShot(script, from);
        var (at, had) = ClearShot(script, to);
        var setup = (Find(script, to)["setup"] as JsonArray)?.Select(o => o!.DeepClone()).ToList() ?? [];
        // No one can be aimed at before they've come in.
        var who = ops.SelectMany(o => new[] { o["entity"]?.ToString(), o["and"]?.ToString() }).OfType<string>().ToHashSet();
        at = Math.Max(at ?? setup.Count, setup.FindLastIndex(o => (string?)o["op"] == "actor.spawn" && o["entity"]?.ToString() is { } entity && who.Contains(entity)) + 1);
        setup.InsertRange(at.Value, ops);
        Put(Find(script, to), "setup", setup.Count == 0 ? null : new JsonArray([.. setup]));
        foreach (var (track, steps) in tracks)
            AddCameraTrack(script, to, names, steps, copies ? had : track);
        ScriptTracks.RemoveStrayStops(script, were);
        if (!copies && from != ScriptGraph.Start && Step(script, from) is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Setup.Count: 0, Effect: null, Note: null, Selects: null, LineOfAction: null, Links.Count: 1 })
            Remove(script, from);
        return to;

        static JsonObject Copied(JsonObject op) => (JsonObject)op.DeepClone();
    }

    /// <summary>Takes out all that a line does with the camera. Where in its setup that began, if in it at all, and what its side track was called.</summary>
    private static (int? At, string? Track) ClearShot(JsonObject script, string key)
    {
        var track = RemoveCameraTracks(script, key, keepsStops: true);
        var setup = Step(script, key).Setup.ToList();
        var at = setup.FindIndex(IsOfShot);
        if (at >= 0)
            Put(Find(script, key), "setup", setup.Where(o => !IsOfShot(o)).Select(o => o.DeepClone()).ToArray() is { Length: > 0 } left ? new JsonArray(left) : null);
        return (at < 0 ? null : at, track);
    }

    /// <summary>Has a side track stopped as a node is reached, before the rest of its setup, so that what the track moved is free for that.</summary>
    public static void StopTrack(JsonObject script, string key, string track)
    {
        var node = Find(script, key);
        var setup = (JsonArray?)node["setup"]?.DeepClone() ?? [];
        setup.Insert(0, new JsonObject { ["op"] = "track.stop", ["track"] = track });
        Put(node, "setup", setup);
    }

    // ---- Where it goes -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Has one of a node's ways go to another node, or to none, so that a line goes back to the menu. A line that only ended the script no longer does. A line that nothing was written in yet, where it
    /// went before, goes with the way to it.
    /// </summary>
    /// <param name="slot">Which of its links, or past the last for one more.</param>
    /// <param name="isCalled">Whether another script runs this one, so that a test may go nowhere where it isn't so: the script is then done.</param>
    public static void Go(JsonObject script, string key, int slot, string? to, bool isCalled = false)
    {
        var was = Step(script, key).Links.ElementAtOrDefault(slot);
        Relink(script, key, slot, to, isCalled);
        if (was is not null && was != ScriptGraph.Start && was != key && new ScriptGraph(script) is var graph && graph.Into(was).Count == 0
            && graph[was] is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Note: null, Does: null or "script.end" })
            Take(script, [was]);
    }

    private static void Relink(JsonObject script, string key, int slot, string? to, bool isCalled)
    {
        var step = Step(script, key);
        var links = step.Links.ToList();
        var chosen = to is null ? null : Find(script, to);
        if (step.Kind == ScriptNodeKind.Line)
        {
            if (step.Ends && step.Does != "script.end")
                throw new ModEditException($"“{OpWords.Name(step.Does!)}” ends the talk, so nothing comes after it. Remove that action first.");
            if (step.Ends)
                step.Json.Remove("effect");
            Link(step.Json, to is null ? [] : [to]);
            return;
        }
        if (to is null)
        {
            if (step.Kind == ScriptNodeKind.If && (slot == 0 || !isCalled && new ScriptGraph(script) is var graph && graph.MenuOver(graph.CardOf(key)!) is null))
                throw new ModEditException("A test goes somewhere either way. Pick where instead, or delete it.");
            if (slot < links.Count)
                links.RemoveAt(slot);
        }
        else if (step.Kind != ScriptNodeKind.If && links.Contains(to))
        {
            throw new ModEditException("It's one of its choices already.");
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
    /// what it goes to when it holds, and a menu with its choices.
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
        var end = step.Ends ? step.Effect : step.Kind != ScriptNodeKind.Line && gone.Any(g => graph[g]!.Ends) ? End() : null;
        var stays = step.Key == ScriptGraph.Start || from.Any(f => f.Kind == ScriptNodeKind.If) || end is not null && from.Any(f => f is not { Kind: ScriptNodeKind.Line, Effect: null });
        if (!stays)
        {
            foreach (var before in end is null ? [] : from)
                Put(before.Json, "effect", end!.DeepClone());
            Take(script, gone);
            return from.FirstOrDefault()?.Key;
        }
        // It has to be there, as where the script starts, a test goes or the talk ends: so only what it says goes.
        if (step is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Note: null, Setup.Count: 0 } && (step.Effect is null || step.Ends))
            throw new ModEditException(step.Key == ScriptGraph.Start ? "A script has to start somewhere, so its first line stays."
                : from.Any(f => f.Kind == ScriptNodeKind.If) ? "A test goes somewhere either way, so something stays here. Delete the test, or have it go elsewhere." : "The talk ends here. Have what leads here go on to something first.");
        Take(script, [.. gone.Where(g => g != step.Key)]);
        step.Json["kind"] = "Line";
        step.Json["text"] = "";
        foreach (var field in new[] { "speaker", "note", "setup", "lineOfAction", "condition", step.Ends ? "" : "effect", step.Kind == ScriptNodeKind.Line ? "" : "links" })
            step.Json.Remove(field);
        if (end is not null && !step.Ends)
            Put(step.Json, "effect", end);
        return step.Key;
    }

    /// <summary>Takes one op out of a node's setup. A line that then says and does nothing goes itself. Returns the key of the node to go on from.</summary>
    public static string? RemoveSetup(JsonObject script, string key, int at)
    {
        var node = Step(script, key).Json;
        if (node["setup"] is not JsonArray setup || at < 0 || at >= setup.Count)
            throw new ModEditException("It isn't there any more.");
        setup.RemoveAt(at);
        if (setup.Count > 0)
            return key;
        node.Remove("setup");
        return Step(script, key) is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Note: null, Selects: null, Effect: null, Links.Count: > 0 } && key != ScriptGraph.Start ? Remove(script, key) : key;
    }

    /// <summary>
    /// Has a camera move that's new in a node's setup take as long as the one before it on the way there, and say so itself, so that it stays as it is whatever's done to the one before. Where that one goes
    /// by the script's default, it's what the default is there. The default itself starts the same way. Any other op, and a move that says how long it takes, is left as it is.
    /// </summary>
    public static void TimeCamera(JsonObject script, string key, int at)
    {
        if (Step(script, key) is var step && step.Setup.ElementAtOrDefault(at) is { } op && (string?)op["op"] is { } kind && (kind == "camera.time" ? op["ticks"]?.ToString() is null or "0" : IsTimed(kind) && op["ticks"] is null))
            op["ticks"] = CameraTimeBefore(new ScriptGraph(script), key, at);
    }

    internal static bool IsTimed(string? op) => op is "camera.moveTo" or "camera.turnTo" or "camera.goRound";

    /// <summary>How long the last camera move before a place in a node's setup takes, by the shortest way back. One that loops has a pace rather than a length, so it's passed over.</summary>
    private static int CameraTimeBefore(ScriptGraph graph, string key, int at)
    {
        // By way of a move that goes by the default, only what sets that counts.
        var (seen, next) = (new HashSet<(string, bool)>(), new Queue<(string Key, int At, bool IsByDefault)>([(key, at, false)]));
        while (next.TryDequeue(out var from))
        {
            if (graph[from.Key] is not { } step)
                continue;
            var isByDefault = from.IsByDefault;
            for (var i = Math.Min(from.At, step.Setup.Count) - 1; i >= 0; i--)
            {
                var (op, kind) = (step.Setup[i], (string?)step.Setup[i]["op"]);
                if (kind != "camera.time" && (isByDefault || !IsTimed(kind) || op["loops"]?.ToString() == "true"))
                    continue;
                if (int.TryParse(op["ticks"]?.ToString(), out var ticks))
                    return ticks;
                isByDefault = true;
            }
            foreach (var (before, _) in graph.Into(from.Key))
                Go(before, int.MaxValue);
            // A side track begins as things are where it's started.
            foreach (var starter in graph.Steps.Where(s => s.Starts.Any(t => t.Node == from.Key)))
                Go(starter.Key, starter.Setup.ToList().FindIndex(o => (string?)o["op"] == "track.start" && o["node"]?.ToString() == from.Key));

            void Go(string to, int until)
            {
                if (seen.Add((to, isByDefault)))
                    next.Enqueue((to, until, isByDefault));
            }
        }
        return ScriptCameraTimes.First;
    }

    /// <summary>Takes out what a node does. One that then says and does nothing goes itself. Returns the key of the node to go on from.</summary>
    public static string? RemoveEffect(JsonObject script, string key)
    {
        var step = Step(script, key);
        if (step is { Kind: ScriptNodeKind.Line, Text.Length: 0, Setup.Count: 0, Note: null, Ends: false, Links.Count: > 0 } && key != ScriptGraph.Start)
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
        if (to < 0 || to >= card.Steps.Count || Math.Min(place, to) == 0 && (IsOffered(script, card.Head.Key) || ChoiceOf(script, card.Head.Key) is not null) || card.Steps[to].Kind != ScriptNodeKind.Line || card.Steps[place].Kind != ScriptNodeKind.Line)
            return null;
        var (first, second) = by < 0 ? (card.Steps[to], card.Steps[place]) : (card.Steps[place], card.Steps[to]);
        // The end stays last.
        if (second.Ends && first.Effect is not null)
            AddAfter(script, second.Key, names);
        var isEnd = Ends(second.Json);
        foreach (var field in new[] { "speaker", "text", "setup", "lineOfAction", "effect", "note" })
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

    /// <summary>Adds a copy of a node after it, and returns its key: of a choice, another choice that goes where it goes, and else a line after it that says and does the same. A note stays with the one it was written on.</summary>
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
        var words = ModSession.IdFor(ScriptText.WithoutNames(text)).Split('_', StringSplitOptions.RemoveEmptyEntries);
        var name = $"{mod}:{(words.Length == 0 ? "line" : string.Join('_', words.Take(4)))}";
        var free = name;
        for (var n = 2; taken.Contains(free); n++)
            free = string.Create(CultureInfo.InvariantCulture, $"{name}_{n}");
        return free;
    }
}
