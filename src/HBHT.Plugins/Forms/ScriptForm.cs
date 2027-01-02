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

    /// <summary>Whether another script runs this one.</summary>
    public bool IsCalled
    {
        get
        {
            if (Session.Catalog is var catalog && _isCalled.Of != catalog)
                _isCalled = (catalog, CallersOf(catalog, Script).Count > 0);
            return _isCalled.Is;
        }
    }

    private (PluginCatalog? Of, bool Is) _isStaged;

    /// <summary>What the script can't do where it plays, or one of its lines (docs/systems/editor.md#what-cant-be-done-here).</summary>
    public ScriptLimits LimitsAt(string? key = null)
    {
        if (Session.Catalog is var catalog && _isStaged.Of != catalog)
            _isStaged = (catalog, ScriptLimits.IsStaged(catalog, Script));
        return new ScriptLimits(Mode, _isStaged.Is, Graph.CardOf(key)?.InTrack is not null);
    }

    /// <summary>What it is: a conversation, a cut-scene or another kind.</summary>
    public ScriptMode Mode => ScriptLimits.ModeOf(Form.Json);

    /// <summary>What wouldn't work any more were it of another kind (<see cref="ScriptLimits.LossesOf"/>).</summary>
    public IReadOnlyList<ScriptLoss> LossesAs(ScriptMode mode) => ScriptLimits.LossesOf(Session.Catalog, Script, Graph, mode);

    /// <summary>What's noted on the script for whoever changes it next, or null for nothing.</summary>
    public string? Note => (string?)Form.Json?["note"] is { Length: > 0 } note ? note : null;

    /// <summary>Whether the script is the mod's own rather than one it changes.</summary>
    public bool IsOwn => Script.Namespace == Session.Mod?.Id;

    /// <summary>
    /// Someone a script is about where it's played by itself (<see cref="Who.Subject"/>): the first whom a script runs it about by name, or runs what runs it about, however many scripts that's through. Null
    /// for no one known.
    /// </summary>
    public static RecordId? AboutOf(PluginCatalog catalog, RecordId script)
    {
        var all = new List<RecordId> { script };
        for (var i = 0; i < all.Count; i++)
        {
            foreach (var from in CallersOf(catalog, all[i]))
            {
                foreach (var about in StepsOf(catalog, from).Where(s => s.Calls.Contains(all[i].ToString())).Select(s => (string?)s.Effect!["about"] ?? Who.Subject.ToString()))
                {
                    if (RecordId.TryParse(about, out var who) && who.Type == RecordTypes.Entity)
                        return who;
                    if (who == Who.Subject && !all.Contains(from))
                        all.Add(from);
                }
            }
        }
        return null;
    }

    /// <summary>The scripts that run a script and go on after it. One that only takes a random line from it doesn't.</summary>
    // A reference says which record it's in, and one that's a script's may be a random line's.
    public static IReadOnlyList<RecordId> CallersOf(PluginCatalog catalog, RecordId script) =>
        [.. catalog.ReferencesTo(script).Select(r => r.From).Where(from => from.Type == RecordTypes.Script).Distinct().Where(from => StepsOf(catalog, from).Any(s => s.Calls.Contains(script.ToString())))];

    private static IEnumerable<ScriptStep> StepsOf(PluginCatalog catalog, RecordId script) =>
        (catalog.Plugins.GetJson(script)?["nodes"] as JsonArray ?? []).OfType<JsonObject>().Where(n => n["index"] is not null).Select(n => new ScriptStep(n["index"]!.ToString(), n));

    /// <summary>What stops a call early, to follow "when": "there's room in the party". Null where nothing does.</summary>
    public string? StopsWhen(ScriptStep step) => step.StopWhen is { } stop ? Asks(stop) : null;

    // What a condition asks, in words that follow "if" or "when".
    private string Asks(JsonObject condition)
    {
        var (op, between) = ((string?)condition["op"] ?? "", condition["between"] as JsonObject);
        if (between is null)
            return OpWords.Question(op, field => condition[field]?.ToString() is { } value ? Form.Words.Link(value) : null) ?? Does(condition);
        return op == "check.partySize" && between["max"]?.ToString() == RoomAt.ToString(System.Globalization.CultureInfo.InvariantCulture) && between["min"]?.ToString() is null or "0" or "1" ? "there's room in the party" : Does(condition);
    }

    // The most who can be in the party with room for one more, of the four it holds.
    private const int RoomAt = 3;

    /// <summary>Where a node is in the record.</summary>
    public static FieldPath PathOf(string key) => FieldPath.Root.Field("nodes").Element(key, NodeKeys);

    /// <summary>One node as a form: what it does, its setup and the rest of it.</summary>
    public RecordForm Of(string key) => new(Session, Script, PathOf(key));

    /// <summary>Who the player is: whom a new game starts with.</summary>
    public string? Player => Session.Plugins.TrySingleton<NewGameRecord>()?.Leader.ToString();

    /// <summary>The keys that new nodes get.</summary>
    public ScriptNames Names => new(Session.Mod?.Id ?? "", IsOwn);

    /// <summary>What a node says, or does, to tell which it is.</summary>
    public string Says(string key) => Graph[key] is { } step ? Says(step) : "a line that isn't there";

    public string Says(ScriptStep step) => step.Text.Trim() is { Length: > 0 } text ? $"“{PluginCatalog.Truncate(text.Replace('\n', ' '), 40)}”"
        : step.Kind == ScriptNodeKind.If ? $"“if {Holds(step)}”"
        : step is { Does: "script.end", Setup.Count: 0, Speaker: null } ? "the end" : step.Effect is { } effect ? $"“{PluginCatalog.Truncate(Does(effect), 40)}”" : step.Setup.Count > 0 ? $"“{PluginCatalog.Truncate(Does(step.Setup[0]), 40)}”" : "an empty line";

    /// <summary>An op in words: "Set flag: Maren asked for her bow".</summary>
    public string Does(JsonObject op) => Form.Words.Of(op, FieldType.Of(typeof(ScriptOp)));

    /// <summary>An op of a node's setup in words. A camera move with no time of its own is said with the script's default there: "Move the camera to mark 39, over 2.33 s (default)".</summary>
    public string DoesInSetup(ScriptStep step, int at)
    {
        var op = step.Setup[at];
        if (!ScriptEdits.IsTimed((string?)op["op"]) || op["ticks"] is not null || CameraTimes.At(step, at) is not { Count: > 0 } times)
            return Does(op);
        var said = times.Select(t => FieldText.Seconds(t)).ToList();
        return $"{Does(op)}, over {(said.Count == 1 ? said[0] : $"{string.Join(", ", said.SkipLast(1))} or {said[^1]}")} s (default)";
    }

    private (ScriptGraph? Of, PluginCatalog? In, ScriptCameraTimes? Times) _cameraTimes;

    private ScriptCameraTimes CameraTimes
    {
        get
        {
            var (graph, catalog) = (Graph, Session.Catalog);
            if (_cameraTimes.Of != graph || _cameraTimes.In != catalog)
                _cameraTimes = (graph, catalog, new ScriptCameraTimes(graph, IsCalled || IsTrackOfAnother(catalog), script => RecordId.TryParse(script, out var id) && SetsCameraTime(catalog, id, [])));
            return _cameraTimes.Times!;
        }
    }

    private bool IsTrackOfAnother(PluginCatalog catalog) => catalog.ReferencesTo(Script).Select(r => r.From).Where(from => from.Type == RecordTypes.Script).Distinct()
        .Any(from => StepsOf(catalog, from).SelectMany(s => s.Setup).Any(op => (string?)op["op"] == "track.start" && op["script"]?.ToString() == Script.ToString()));

    private static bool SetsCameraTime(PluginCatalog catalog, RecordId script, HashSet<RecordId> seen) => seen.Add(script)
        && StepsOf(catalog, script).Any(s => s.Setup.Any(op => ScriptCameraTimes.Sets(op) is not null) || s.Calls.Any(c => RecordId.TryParse(c, out var id) && SetsCameraTime(catalog, id, seen)));

    /// <summary>What a test asks, to follow "if": "Flag is set: Maren asked for her bow" is said as "Maren asked for her bow".</summary>
    public string Holds(ScriptStep step) => step.Condition is not { } condition ? "nothing, so never"
        : Asks(condition);

    // ---- Changing it -----------------------------------------------------------------------------------------------------

    private void Edit(string what, Action<JsonObject> change, LinkPick? link = null)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        var made = link is { Name: { } name } pick ? Session.Starting(pick.Id, pick.From, name) : null;
        // One that's made to be run here is of the same kind, to do what this one can.
        if (made is not null && link!.Value is { From: null, Id.Type: RecordTypes.Script })
            ScriptLimits.SetMode(made, Mode, ScriptLimits.HasBackdrop(Mode) ? BackdropHere : null);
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

    private RecordId? BackdropHere => RecordId.TryParse((string?)Form.Json?["backdrop"] ?? "", out var backdrop) ? backdrop : ScriptLimits.FirstBackdrop(Session.Catalog);

    /// <summary>Makes the script of another kind. One whose words are over a picture gets the first backdrop there is, where it has none, and any other has none.</summary>
    public void SetMode(ScriptMode mode) => Edit($"Make it {FieldWords.A(ScriptLimits.NameOf(mode))}", r => ScriptLimits.SetMode(r, mode, BackdropHere));

    /// <summary>Writes a note for whoever changes the script next, on a line, or with no key on the whole script. With nothing in it, takes it out.</summary>
    public void WriteNote(string? key, string text)
    {
        var (on, was) = (key is null ? "the script" : Says(key), key is null ? Note : Graph[key]?.Note);
        Edit(text.Trim().Length == 0 ? $"Delete note on {on}" : was is null ? $"Add note on {on}" : $"Edit note on {on}",
            r => FormEdits.Set(r, Form.Type, (key is null ? FieldPath.Root : PathOf(key)).Field("note"), text.Trim() is { Length: > 0 } note ? note : null));
    }

    /// <summary>Has the 180° line be between two from a line on, or with no two, not hold from there on. Null has the line say nothing of it, so that what held before goes on.</summary>
    public void SetLineOfAction(string key, LineOfAction? line) => Edit(line is null ? $"Take the 180° line off {Says(key)}" : line.Off ? $"End the 180° line at {Says(key)}" : $"Set the 180° line at {Says(key)}", r =>
    {
        var json = line is null ? null : line.Off ? new JsonObject { ["off"] = true } : new JsonObject { ["left"] = line.Left?.ToString(), ["right"] = line.Right?.ToString() };
        // What's set now is all of it, whatever it was.
        FormEdits.Set(r, Form.Type, PathOf(key).Field("lineOfAction"), json);
    });

    /// <summary>What a line says of the 180° line, in words, or null for nothing.</summary>
    public string? SaysLineOfAction(ScriptStep step) => step.LineOfAction is not { } line ? null : line["off"]?.ToString() == "true" ? "180° line ends" : $"180° line: {Form.Words.Link((string?)line["left"])} left, {Form.Words.Link((string?)line["right"])} right";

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
    public string TurnToCase(string key, string kind, LinkPick? link = null) => Edit($"Branch on a number at {Says(key)}", r => ScriptEdits.TurnToCase(r, key, Op(kind, link), Names), link);

    /// <summary>Has something done as a node is left (<see cref="ScriptEdits.AddEffect"/>) and returns the key of the node that does it.</summary>
    public string AddEffect(string key, string kind, LinkPick? link = null) => Edit($"“{OpWords.Name(kind)}” after {Says(key)}", r => ScriptEdits.AddEffect(r, key, Op(kind, link), Names), link);

    /// <summary>Has a line run a script, after those it runs already (<see cref="ScriptEdits.AddCalled"/>), and returns the key of the node that does.</summary>
    public string AddCalled(string key, LinkPick script) => Edit($"Run {script.Name ?? RecordNames.Of(Session.Catalog, script.Id)} at {Says(key)}", r => ScriptEdits.AddCalled(r, key, script.Id, Names), script);

    /// <summary>Moves one of the scripts that a line runs up or down the list (<see cref="ScriptEdits.MoveCalled"/>).</summary>
    public void MoveCalled(string key, int at, int by) => Edit($"Move {NameOfCalled(key, at)} {(by < 0 ? "up" : "down")}", r => ScriptEdits.MoveCalled(r, key, at, by));

    /// <summary>Takes one of the scripts that a line runs off the list (<see cref="ScriptEdits.RemoveCalled"/>).</summary>
    public void RemoveCalled(string key, int at) => Edit($"Stop running {NameOfCalled(key, at)}", r => ScriptEdits.RemoveCalled(r, key, at));

    private string NameOfCalled(string key, int at) => Graph[key]?.Calls.ElementAtOrDefault(at) is { } script ? Form.Words.Link(script) : "a script";

    /// <summary>Has a line that runs scripts stop before the last of them once something is so, or with null, never. How many are in the party starts as there being room for one more.</summary>
    public void StopWhen(string key, string? kind, LinkPick? link = null) => Edit(kind is null ? $"Run all of the scripts at {Says(key)}" : $"Stop early at {Says(key)}", r =>
    {
        var op = kind is null ? null : Op(kind, link);
        if (kind == "check.partySize")
            op!["between"] = new JsonObject { ["min"] = 0, ["max"] = RoomAt };
        ScriptEdits.StopWhen(r, key, op);
    }, link);

    /// <summary>Starts a side track as a node is reached (<see cref="ScriptEdits.AddTrack"/>) and returns the key of its first line.</summary>
    public string AddTrack(string key, string? track = null) => Edit($"Start a side track at {Says(key)}", r => ScriptEdits.AddTrack(r, key, Names, track));

    /// <summary>The side tracks that a node may stop: the script's, but for one that it starts itself, is in, or stops already.</summary>
    public IReadOnlyList<string> TracksToStop(string key)
    {
        static IEnumerable<string> Named(ScriptStep step, string kind) => step.Setup.Where(op => (string?)op["op"] == kind).Select(op => op["track"]?.ToString()).OfType<string>();
        return Graph[key] is not { } step ? [] : [.. Graph.Steps.SelectMany(s => Named(s, "track.start")).Distinct()
            .Except([.. Named(step, "track.start"), .. Named(step, "track.stop"), Graph.CardOf(key)?.InTrack?.Track?.Name ?? ""])];
    }

    /// <summary>Has a side track stopped as a node is reached (<see cref="ScriptEdits.StopTrack"/>).</summary>
    public void StopTrack(string key, string track) => Edit($"Stop the side track “{track}” at {Says(key)}", r => ScriptEdits.StopTrack(r, key, track));

    /// <summary>Has a side track stop at a node in place of where it did (<see cref="ScriptTracks.StopAt"/>).</summary>
    /// <param name="head">The track's first node.</param>
    public void StopTrackAt(string head, string key) => Edit($"Stop the side track “{Graph.CardOf(head)?.Track?.Name}” at {Says(key)}", r => ScriptTracks.StopAt(r, head, key));

    /// <summary>Gives a line another's shot (<see cref="ScriptEdits.MoveShot"/>), and returns the key of the one that has it.</summary>
    public string MoveShot(string from, string to, bool copies) => Edit($"{(copies ? "Copy" : "Move")} a shot to {Says(to)}", r => ScriptEdits.MoveShot(r, from, to, copies, Names));

    /// <summary>Takes one op out of a node's setup (<see cref="ScriptEdits.RemoveSetup"/>).</summary>
    public string? RemoveSetup(string key, int at) => Edit($"Remove action {(Graph[key]?.Setup.ElementAtOrDefault(at) is { } op ? $"“{Does(op)}”" : "nothing")}", r => ScriptEdits.RemoveSetup(r, key, at));

    /// <summary>Takes out what a node does (<see cref="ScriptEdits.RemoveEffect"/>).</summary>
    public string? RemoveEffect(string key) => Edit($"Remove action {(Graph[key]?.Effect is { } op ? $"“{Does(op)}”" : "nothing")}", r => ScriptEdits.RemoveEffect(r, key));

    /// <summary>Has one of a node's ways go elsewhere, or with null nowhere (<see cref="ScriptEdits.Go"/>).</summary>
    public void Go(string key, int slot, string? to) => Edit(to is null ? $"Have {Says(key)} go no further" : $"Have {Says(key)} go on to {Says(to)}", r => ScriptEdits.Go(r, key, slot, to, IsCalled));

    /// <summary>Has the script end after a node.</summary>
    public string End(string key) => Edit($"End after {Says(key)}", r => ScriptEdits.AddEffect(r, key, Op("script.end", null), Names));

    /// <summary>What <see cref="Remove"/> would take out.</summary>
    public IReadOnlyList<ScriptStep> Going(string key) => ScriptEdits.Going(Graph, key);

    /// <summary>Takes a node out, with what goes with it (<see cref="ScriptEdits.Remove"/>), and returns the key of the one to go on from.</summary>
    public string? Remove(string key) => Edit($"Delete {Says(key)}{(Going(key).Count - 1 is > 0 and var more ? $" and {more} that only it leads to" : "")}", r => ScriptEdits.Remove(r, key));

    /// <summary>Moves a choice or a line one place up or down (<see cref="ScriptEdits.Move"/>). Null where there's no place that way, and nothing's done.</summary>
    public string? Move(string key, int by) =>
        ScriptEdits.Move((JsonObject)Graph.Json.DeepClone(), key, by, Names) is null ? null : Edit($"Move {Says(key)} {(by < 0 ? "up" : "down")}", r => ScriptEdits.Move(r, key, by, Names));

    /// <summary>Adds a copy of a line after it (<see cref="ScriptEdits.Duplicate"/>) and returns its key.</summary>
    public string Duplicate(string key) => Edit($"Copy {Says(key)}", r => ScriptEdits.Duplicate(r, key, Names));

    private static string Quoted(string text) => text.Trim().Length == 0 ? "a line" : $"“{PluginCatalog.Truncate(text.Trim().Replace('\n', ' '), 30)}”";
}
