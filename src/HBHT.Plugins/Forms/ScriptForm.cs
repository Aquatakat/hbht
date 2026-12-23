using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// A script over a session, as its page writes in it (docs/systems/editor.md#conversations): each gesture of <see cref="ScriptEdits"/> as one step to undo, in words that say which line it's about.
/// It has no Godot in it, so a test or a command line writes a conversation as a person does. What isn't about where nodes are, such as a setup's ops, is a <see cref="RecordForm"/>'s over a node
/// (<see cref="Of"/>).
/// </summary>
/// <remarks>What can't be done is a <see cref="ModEditException"/>, worded for whoever tried, and changes nothing.</remarks>
public sealed class ScriptForm
{
    private static readonly RecordSchema.KeyedList NodeKeys = RecordSchema.Find(typeof(ScriptRecord), "nodes")!.Keyed!;

    private (JsonObject? Of, bool IsCalled, ScriptGraph? Graph) _graph;

    public ScriptForm(ModSession session, RecordId script) => (Session, Script, Form) = (session, script, new RecordForm(session, script));

    public ModSession Session { get; }

    public RecordId Script { get; }

    /// <summary>The script's record as a form has it: its facts, and what's wrong with it.</summary>
    public RecordForm Form { get; }

    /// <summary>Why nothing here can be changed, in words, or null where it can be.</summary>
    public string? WhyNot => Form.WhyNot;

    /// <summary>The script as it is now.</summary>
    public ScriptGraph Graph
    {
        get
        {
            var isCalled = IsCalled;
            if (Form.Json is { } json && (_graph.Of != json || _graph.IsCalled != isCalled))
                _graph = (json, isCalled, new ScriptGraph(json, isCalled));
            return _graph.Graph ?? throw new ModEditException($"There's no {Script}.");
        }
    }

    private (PluginCatalog? Of, bool Is) _isCalled;

    /// <summary>Whether another script runs this one, or it's someone's farewell.</summary>
    public bool IsCalled
    {
        get
        {
            if (Session.Catalog is var catalog && _isCalled.Of != catalog)
                _isCalled = (catalog, CallersOf(catalog, Script).Count > 0);
            return _isCalled.Is;
        }
    }

    /// <summary>Someone a script is about where it's played by itself (<see cref="Who.Subject"/>): the first whose farewell it is, or whom a script runs it about by name. Null for no one known.</summary>
    public static RecordId? AboutOf(PluginCatalog catalog, RecordId script)
    {
        var callers = CallersOf(catalog, script);
        return callers.Where(c => c.Type == RecordTypes.Entity).Cast<RecordId?>().FirstOrDefault() ?? callers.Where(c => c.Type == RecordTypes.Script)
            .SelectMany(c => (catalog.Plugins.GetJson(c)?["nodes"] as JsonArray ?? []).OfType<JsonObject>()).Select(n => n["effect"]).OfType<JsonObject>()
            .Where(e => (string?)e["script"] == script.ToString() || (string?)e["otherwise"] == script.ToString())
            .Select(e => RecordId.TryParse((string?)e["about"] ?? (string?)e["entity"], out var who) && who.Type == RecordTypes.Entity ? who : (RecordId?)null).FirstOrDefault(w => w is not null);
    }

    /// <summary>What runs a script and goes on after it: other scripts, and whoever has it for their farewell. One that only takes a random line from it doesn't.</summary>
    public static IReadOnlyList<RecordId> CallersOf(PluginCatalog catalog, RecordId script)
    {
        return [.. catalog.ReferencesTo(script).Where(r => r.From.Type == RecordTypes.Entity ? r.Path == "farewell" : r.From.Type == RecordTypes.Script).Select(r => r.From).Distinct()
            .Where(from => from.Type == RecordTypes.Entity || Runs(from))];

        // A reference says which record it's in, and one that's a script's may be a random line's.
        bool Runs(RecordId from) => (catalog.Plugins.GetJson(from)?["nodes"] as JsonArray ?? []).OfType<JsonObject>()
            .Any(n => (string?)n["index"]?.ToString() is { } key && new ScriptStep(key, n).Calls == script.ToString());
    }

    /// <summary>The script a node's effect runs, where it's plain which: the one a call names, or the farewell of whoever is asked to leave, or what's run where they have none. Null for none.</summary>
    public RecordId? Called(string key)
    {
        if (Graph[key] is not { Effect: { } effect } step)
            return null;
        if (step.Does == "script.farewell" && RecordId.TryParse((string?)effect["entity"], out var who) && Session.Plugins.Contains(who)
            && Session.Plugins.PeekString(who, "farewell") is { } own && RecordId.TryParse(own, out var farewell))
            return farewell;
        return RecordId.TryParse(step.Calls, out var script) ? script : null;
    }

    /// <summary>Where a node is in the record.</summary>
    public static FieldPath PathOf(string key) => FieldPath.Root.Field("nodes").Element(key, NodeKeys);

    /// <summary>One node as a form: what it does, its setup and the rest of it.</summary>
    public RecordForm Of(string key) => new(Session, Script, PathOf(key));

    /// <summary>Who the player is: whom a new game starts with.</summary>
    public string? Player => Session.Plugins.TrySingleton<NewGameRecord>()?.Leader.ToString();

    /// <summary>The keys that new nodes get.</summary>
    public ScriptNames Names => new(Session.Mod?.Id ?? "", Script.Namespace == Session.Mod?.Id);

    /// <summary>What a node says, or does, to tell which it is.</summary>
    public string Says(string key) => Graph[key] is { } step ? Says(step) : "a line that isn't there";

    public string Says(ScriptStep step) => step.Text.Trim() is { Length: > 0 } text ? $"“{PluginCatalog.Truncate(text.Replace('\n', ' '), 40)}”"
        : step.Kind == ScriptNodeKind.If ? $"“if {Holds(step)}”"
        : step is { Does: "script.end", Setup.Count: 0, Speaker: null } ? "the end" : step.Effect is { } effect ? $"“{PluginCatalog.Truncate(Does(effect), 40)}”" : step.Setup.Count > 0 ? $"“{PluginCatalog.Truncate(Does(step.Setup[0]), 40)}”" : "an empty line";

    /// <summary>An op in words: "Set flag: Maren asked for her bow".</summary>
    public string Does(JsonObject op) => Form.Words.Of(op, FieldType.Of(typeof(ScriptOp)));

    /// <summary>What a test asks, to follow "if": "Flag is set: Maren asked for her bow" is said as "Maren asked for her bow".</summary>
    public string Holds(ScriptStep step) => step.Condition is not { } condition ? "nothing, so never"
        : OpWords.Question((string?)condition["op"] ?? "", field => condition[field]?.ToString() is { } value ? Form.Words.Link(value) : null) ?? Does(condition);

    // ---- Changing it -----------------------------------------------------------------------------------------------------

    private void Edit(string what, Action<JsonObject> change, LinkPick? link = null)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        var made = link is { Name: { } name } pick ? Session.Starting(pick.Id, pick.From, name) : null;
        Session.Edit($"{what}, in {RecordNames.Of(Session.Catalog, Script)}", mod =>
        {
            if (made is not null)
                mod.Set(link!.Value.Id, made);
            mod.Change(Script, change);
        });
    }

    private T Edit<T>(string what, Func<JsonObject, T> change, LinkPick? link = null)
    {
        T result = default!;
        Edit(what, (JsonObject r) => { result = change(r); }, link);
        return result;
    }

    /// <summary>An op of a kind, with the link it can't be without.</summary>
    private static JsonObject Op(string kind, LinkPick? link) => (JsonObject)FormEdits.Starting(FieldType.Of(typeof(ScriptOp)), kind, link?.Id)!;

    /// <summary>Starts a script that has nothing in it.</summary>
    public void Begin(string? speaker = null) => Edit("Start it", r => ScriptEdits.Begin(r, speaker));

    /// <summary>Writes what a node says.</summary>
    public void Write(string key, string text) => Edit(text.Trim().Length == 0 ? $"Clear {Says(key)}" : Graph[key]?.Text.Length > 0 ? $"Rewrite {Says(key)}" : $"Write “{PluginCatalog.Truncate(text.Trim(), 40)}”",
        r => FormEdits.Set(r, Form.Type, PathOf(key).Field("text"), text));

    /// <summary>Writes the first line of a script that has none, with who says it.</summary>
    public string WriteFirst(string text, string? speaker) => Edit($"Write {Quoted(text)}", r =>
    {
        ScriptEdits.Begin(r);
        FormEdits.Set(r, Form.Type, PathOf(ScriptGraph.Start).Field("speaker"), speaker);
        FormEdits.Set(r, Form.Type, PathOf(ScriptGraph.Start).Field("text"), text);
        return ScriptGraph.Start;
    });

    /// <summary>Whoever on the map has this for a conversation, so that it's likeliest theirs to open, or null where no one has it yet.</summary>
    public string? Talker => Session.Catalog.ReferencesTo(Script).Where(r => r.From.Type == RecordTypes.Chunk).SelectMany(r => (Session.Plugins.GetJson(r.From)?["objects"] as JsonArray ?? []).OfType<JsonObject>())
        .FirstOrDefault(o => (string?)o["script"] == Script.ToString() && o["entity"] is not null)?["entity"]?.ToString();

    /// <summary>Says who speaks, or with null that no one does.</summary>
    public void Speak(string key, LinkPick? speaker) => Edit(speaker is { } who ? $"Have {who.Name ?? RecordNames.Of(Session.Catalog, who.Id)} say {Says(key)}" : $"Have no one say {Says(key)}",
        r => FormEdits.Set(r, Form.Type, PathOf(key).Field("speaker"), speaker?.Id.ToString()), speaker);

    /// <summary>Adds a line after a node (<see cref="ScriptEdits.AddAfter"/>) and returns its key.</summary>
    public string AddAfter(string key, string text, string? speaker) => Edit($"Add {Quoted(text)} after {Says(key)}", r => ScriptEdits.AddAfter(r, key, Names, text, speaker));

    /// <summary>Adds a line on one of a node's ways (<see cref="ScriptEdits.AddOn"/>) and returns its key.</summary>
    public string AddOn(string key, int slot, string text, string? speaker) => Edit($"Add {Quoted(text)} after {Says(key)}", r => ScriptEdits.AddOn(r, key, slot, Names, text, speaker));

    /// <summary>Adds a line before a node (<see cref="ScriptEdits.AddBefore"/>) and returns its key.</summary>
    public string AddBefore(string key, string text, string? speaker) => Edit($"Add {Quoted(text)} before {Says(key)}", r => ScriptEdits.AddBefore(r, key, Names, text, speaker));

    /// <summary>Adds a choice to a menu or a line (<see cref="ScriptEdits.AddChoice"/>) and returns its key.</summary>
    public string AddChoice(string key, string text, string? speaker, int? at = null) => Edit($"Add the choice {Quoted(text)} to {Says(key)}", r => ScriptEdits.AddChoice(r, key, Names, text, speaker, at));

    /// <summary>Adds a test before a node (<see cref="ScriptEdits.AddTest"/>) and returns its key and that of the line for when it holds.</summary>
    public (string Test, string Holds) AddTest(string key, string kind, LinkPick? link = null) =>
        Edit($"Add a test before {Says(key)}", r => ScriptEdits.AddTest(r, key, Op(kind, link), Names, Speaks(key)), link);

    /// <summary>Who speaks at a node, or where no one does, first after it, or whoever has the script on the map.</summary>
    private string? Speaks(string key)
    {
        var seen = new HashSet<string>();
        for (var at = Graph[key]; at is not null && seen.Add(at.Key); at = Graph[at.Links.LastOrDefault()])
        {
            if (at.Speaker is { } speaker)
                return speaker;
        }
        return Talker;
    }

    /// <summary>Has a line go on by a number (<see cref="ScriptEdits.TurnToCase"/>) and returns the key it has then.</summary>
    public string TurnToCase(string key, string kind, LinkPick? link = null) => Edit($"Have {Says(key)} go on by a number", r => ScriptEdits.TurnToCase(r, key, Op(kind, link), Names), link);

    /// <summary>Has something done as a node is left (<see cref="ScriptEdits.AddEffect"/>) and returns the key of the node that does it.</summary>
    public string AddEffect(string key, string kind, LinkPick? link = null) => Edit($"“{OpWords.Name(kind)}” after {Says(key)}", r => ScriptEdits.AddEffect(r, key, Op(kind, link), Names), link);

    /// <summary>Starts a side track as a node is reached (<see cref="ScriptEdits.AddTrack"/>) and returns the key of its first line.</summary>
    public string AddTrack(string key, string? track = null) => Edit($"Start a side track at {Says(key)}", r => ScriptEdits.AddTrack(r, key, Names, track));

    /// <summary>Takes out what a node does (<see cref="ScriptEdits.RemoveEffect"/>).</summary>
    public string? RemoveEffect(string key) => Edit($"Take out {(Graph[key]?.Effect is { } op ? $"“{Does(op)}”" : "nothing")}", r => ScriptEdits.RemoveEffect(r, key));

    /// <summary>Has one of a node's ways go elsewhere, or with null nowhere (<see cref="ScriptEdits.Go"/>).</summary>
    public void Go(string key, int slot, string? to) => Edit(to is null ? $"Have {Says(key)} go no further" : $"Have {Says(key)} go on to {Says(to)}", r => ScriptEdits.Go(r, key, slot, to));

    /// <summary>Has the script end after a node.</summary>
    public string End(string key) => Edit($"End after {Says(key)}", r => ScriptEdits.AddEffect(r, key, Op("script.end", null), Names));

    /// <summary>What <see cref="Remove"/> would take out.</summary>
    public IReadOnlyList<ScriptStep> Going(string key) => ScriptEdits.Going(Graph, key);

    /// <summary>Takes a node out, with what goes with it (<see cref="ScriptEdits.Remove"/>), and returns the key of the one to go on from.</summary>
    public string? Remove(string key) => Edit($"Take out {Says(key)}{(Going(key).Count - 1 is > 0 and var more ? $" and {more} that only it leads to" : "")}", r => ScriptEdits.Remove(r, key));

    /// <summary>Moves a choice or a line one place up or down (<see cref="ScriptEdits.Move"/>). Null where there's no place that way, and nothing's done.</summary>
    public string? Move(string key, int by) =>
        ScriptEdits.Move((JsonObject)Graph.Json.DeepClone(), key, by, Names) is null ? null : Edit($"Move {Says(key)} {(by < 0 ? "up" : "down")}", r => ScriptEdits.Move(r, key, by, Names));

    /// <summary>Adds a copy of a line after it (<see cref="ScriptEdits.Duplicate"/>) and returns its key.</summary>
    public string Duplicate(string key) => Edit($"Copy {Says(key)}", r => ScriptEdits.Duplicate(r, key, Names));

    private static string Quoted(string text) => text.Trim().Length == 0 ? "a line" : $"“{PluginCatalog.Truncate(text.Trim().Replace('\n', ' '), 30)}”";
}
