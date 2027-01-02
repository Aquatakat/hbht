using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A field of a record, an element of one of its lists or a value of one of its maps, as a form shows it.</summary>
/// <param name="Value">What it is now, the plugins' own: read it, don't change it. Null where the record leaves it out.</param>
/// <param name="Name">What the JSON calls it: a field's name, an element's key or place, a map's key.</param>
/// <param name="Label">What a person would.</param>
/// <param name="Type">What can go there, or null for a field of the JSON that its type doesn't have, which the game refuses.</param>
/// <param name="Description">What it's for, or null where the records don't say.</param>
/// <param name="IsRequired">Whether the record can't be read without it: only so of what's in an object that's there.</param>
/// <param name="Default">What it reads as where it's left out, if not none, nothing, zero or no.</param>
public sealed record FormField(FieldPath Path, JsonNode? Value, string Name, string Label, FieldType? Type, string? Description = null, bool IsRequired = false, JsonNode? Default = null)
{
    /// <summary>What it's said to be where it isn't set, in place of what its type would say, or null for that.</summary>
    public string? Blank { get; init; }

    public bool IsSet => Value is not null;

    /// <summary>Whether the record can't be read until something's put here.</summary>
    public bool IsMissing => IsRequired && Value is null;
}

/// <summary>What the mod makes of a field.</summary>
/// <param name="Kind">How it differs from what's beneath.</param>
/// <param name="Beneath">What it is without the mod, or null for nothing.</param>
/// <param name="IsWithin">Whether it's only something in the field that differs, or on the other hand something around it, such as an element the mod added, so that there's nothing here to say or set back itself.</param>
public sealed record FormMark(ChangeKind Kind, JsonNode? Beneath, bool IsWithin = false);

/// <summary>A record picked for a link: one there is, or one to make in the same step.</summary>
/// <param name="Name">What the new one is called, or says where it has no name (<see cref="RecordNames.WordsOf"/>), or null for a record there is.</param>
/// <param name="From">What the new one is a copy of, or null to start it with as little as it can have.</param>
public readonly record struct LinkPick(RecordId Id, string? Name = null, RecordId? From = null)
{
    public static implicit operator LinkPick(RecordId id) => new(id);
}

/// <summary>
/// A record, or a part of one, as a form shows and changes it (docs/systems/editor.md#the-form): its fields with what the mod changes of them and what's wrong with them, and every gesture, each one
/// step to undo. It has no Godot in it, so a test or a command line makes the same edits a person does. It shows the session as it is at each moment, and may be kept over any change.
/// </summary>
/// <remarks>What can't be done is a <see cref="ModEditException"/>, worded for whoever tried, and changes nothing.</remarks>
public sealed class RecordForm
{
    private (RecordChange? Of, Dictionary<string, FieldChange> At, HashSet<string> Around) _marks = (null, [], []);
    private (ValidationReport? Of, JsonObject? Record, ILookup<string, string> At) _problems = (null, null, Enumerable.Empty<string>().ToLookup(p => p));
    private (PluginCatalog? Of, ValueWords? Words) _words;
    private (PluginCatalog? Of, ILookup<string, string> At) _contested = (null, Enumerable.Empty<string>().ToLookup(p => p));
    // The objects made only to hold a field that was set in them, in the record as setting it left it. Once anything else changes the record, nothing's known of them.
    private (JsonObject? In, HashSet<string> Paths) _holders = (null, []);

    /// <param name="id">The record, or a map object, which is the part of its chunk's that's its own.</param>
    public RecordForm(ModSession session, RecordId id) : this(session, id.Type == RecordTypes.MapObject ? ChunkRecord.ChunkOf(id) : id,
        PartOf(id))
    {
    }

    /// <summary>Where what an ID names is in its record: for a map object, its place in its chunk, and else all of it.</summary>
    public static FieldPath PartOf(RecordId id) => id.Type == RecordTypes.MapObject ? MapEdits.PathOf(id) : FieldPath.Root;

    /// <summary>A form over a part of a record, such as one node of a script.</summary>
    public RecordForm(ModSession session, RecordId record, FieldPath part)
    {
        (Session, Record, Part) = (session, record, part);
        Type = FieldType.Of(RecordTypes.ClassOf(record.Type) ?? throw new ArgumentException($"{record} has no record to show.", nameof(record)));
    }

    public ModSession Session { get; }

    /// <summary>The record it changes: for a map object, its chunk.</summary>
    public RecordId Record { get; }

    /// <summary>Which part of the record it's of: the root for all of it.</summary>
    public FieldPath Part { get; }

    /// <summary>The record's type.</summary>
    public FieldType Type { get; }

    /// <summary>The record as it is now, the plugins' own, or null where there's none.</summary>
    public JsonObject? Json => Session.Plugins.GetJson(Record);

    /// <summary>Values in words, with the records' names as they are now.</summary>
    public ValueWords Words
    {
        get
        {
            if (_words.Of != Session.Catalog)
                _words = (Session.Catalog, new ValueWords(Session.Catalog));
            return _words.Words!;
        }
    }

    /// <summary>Why nothing here can be changed, in words, or null where it can be.</summary>
    public string? WhyNot => Session.Mod is not { } mod ? "Open a mod, or make one, to change this."
        : Json is null ? $"There's no {Record}."
        : Record.Namespace != mod.Id && !mod.Beneath.Contains(Record) ? $"{Record} is of a plugin the mod doesn't need." : null;

    // ---- What's in it ----------------------------------------------------------------------------------------------------

    /// <summary>The part it's of, whose fields are <see cref="In"/> it. Null where it isn't there.</summary>
    public FormField? Root => At(Part);

    /// <summary>A field by its path, set or not, or null for one that its type lacks and the record doesn't have.</summary>
    public FormField? At(FieldPath path)
    {
        var record = Json;
        if (path.Parent is not { } parent)
            return record is null ? null : new FormField(path, record, "", RecordNames.Of(Session.Catalog, Record), Type, FieldWords.Plain(RecordSchema.Description(Type.Type)));
        if (record is null || FormEdits.TypeOf(record, Type, parent) is not { } holder)
            return null;
        var value = path.In(record);
        if (holder.Kind != FieldKind.Object)
            return value is null && parent.In(record) is not { } ? null : Held(path, value, holder);
        return Field(path, value, holder.ConcreteOf(parent.In(record)), parent.In(record) is not null);
    }

    private static FormField? Field(FieldPath path, JsonNode? value, Type holder, bool isIn)
    {
        if (FormEdits.FactOf(holder, path.Name) is { } fact)
            return new FormField(path, value, path.Name, fact.Label, fact.Type, fact.Description, isIn && fact.IsRequired, fact.Default);
        return value is null ? null : new FormField(path, value, path.Name, path.Name, null);
    }

    private FormField Held(FieldPath path, JsonNode? value, FieldType holder) =>
        new(path, value, path.Name, holder.Kind == FieldKind.Map ? Words.Key(path.Name, holder.Key!) : path.Name, holder.Element);

    /// <summary>
    /// What's in an object, a list or a map, in order: every field an object of its type may have, set or not, then any it has that its type lacks; a list's elements; a map's values.
    /// </summary>
    public IReadOnlyList<FormField> In(FormField field)
    {
        if (field.Type is not { } type)
            return [];
        var fields = new List<FormField>();
        switch (type.Kind)
        {
            case FieldKind.Object:
                var (concrete, o) = (type.ConcreteOf(field.Value), field.Value as JsonObject);
                foreach (var property in FieldType.PropertiesOf(concrete))
                    fields.Add(Field(field.Path.Field(property.Name), o?[property.Name], concrete, o is not null)!);
                foreach (var (name, value) in o ?? [])
                {
                    if (RecordSchema.Find(concrete, name) is null && name != type.KindField && name != PluginSet.SchemaField)
                        fields.Add(new FormField(field.Path.Field(name), value, name, name, null));
                }
                break;
            case FieldKind.List when field.Value is JsonArray list:
                // One that's found by a link has that link to say which it is, so it goes by its place.
                var byLink = type.Keyed is { } k && FieldType.Of(RecordSchema.Find(k.ElementType, k.Keys[0])!).Kind == FieldKind.Link;
                for (var i = 0; i < list.Count; i++)
                {
                    var element = Held(type.Keyed is { } keyed && keyed.KeyOf(list[i]) is { } key ? field.Path.Element(key, keyed) : field.Path.Item(i), list[i], type);
                    fields.Add(byLink ? element with { Label = $"{i + 1}." } : element);
                }
                break;
            case FieldKind.Map when field.Value is JsonObject map:
                foreach (var (key, value) in map)
                    fields.Add(Held(field.Path.Entry(key), value, type));
                break;
        }
        return fields;
    }

    /// <summary>What a map by records has for each record there is of its types, in their order, set or not, then what it has that names none of those.</summary>
    /// <param name="blank">What one that isn't in the map reads as, where its record doesn't say what it starts as.</param>
    public IReadOnlyList<FormField> EveryEntry(FormField map, string? blank = null)
    {
        var (there, targets) = (map.Value as JsonObject, map.Type!.Key?.Targets ?? []);
        var all = Session.Catalog.Entries.Where(e => e.HasRecord && targets.Contains(e.Id.Type)).Select(e => e.Id.ToString()).ToList();
        return [.. all.Concat(there?.Select(e => e.Key).Except(all) ?? []).Select(key =>
        {
            var record = RecordId.TryParse(key, out var id) ? Session.Plugins.GetJson(id) : null;
            return Held(map.Path.Entry(key), there?[key], map.Type) with { Description = (string?)record?["description"], Blank = record?["starts"]?.ToString() ?? blank };
        })];
    }

    /// <summary>The keyed list's elements, or map's values, that the mod takes out, as they are beneath.</summary>
    public IReadOnlyList<FormField> GoneFrom(FormField field)
    {
        if (field.Type is not { Kind: FieldKind.List, Keyed: not null } and not { Kind: FieldKind.Map } || Mark(field.Path) is null || _marks.Of is not { } changes)
            return [];
        var gone = new List<FormField>();
        foreach (var change in changes.Fields.Where(c => c.Kind == ChangeKind.Removed && PluginSet.IsIn(c.Path, field.Path.Text) && c.Path.Length > field.Path.Text.Length))
        {
            var key = change.Path[(field.Path.Text.Length + 1)..].TrimEnd(']');
            var path = field.Type.Keyed is { } keyed ? field.Path.Element(key, keyed) : field.Path.Entry(key);
            if (path.Text == change.Path)
                gone.Add(Held(path, change.Beneath, field.Type) is var held && field.Type.Kind == FieldKind.List && RecordId.TryParse(key, out _) ? held with { Label = "–" } : held);
        }
        return gone;
    }

    // ---- What there is to say of a field ---------------------------------------------------------------------------------

    /// <summary>What the mod makes of a field of another's record, or null where it's as it is beneath. A record of the mod's own has no marks: all of it is the mod's.</summary>
    public FormMark? Mark(FieldPath path)
    {
        var change = Session.ChangeTo(Record);
        if (_marks.Of != change)
        {
            var (at, around) = (new Dictionary<string, FieldChange>(), new HashSet<string>());
            foreach (var field in change is { Kind: ChangeKind.Changed } ? change.Fields : [])
            {
                at[field.Path] = field;
                for (var i = 0; i < field.Path.Length; i++)
                {
                    if (field.Path[i] is '.' or '[')
                        around.Add(field.Path[..i]);
                }
            }
            _marks = (change, at, around);
        }
        if (_marks.At.Count == 0)
            return null;
        if (_marks.At.TryGetValue(path.Text, out var exact))
            return new FormMark(exact.Kind, exact.Beneath);
        if (path.IsRoot || _marks.Around.Contains(path.Text))
            return new FormMark(ChangeKind.Changed, null, IsWithin: true);
        // An element of a plain list goes back with its list, but which it is can be said.
        if (path.At is { } place && _marks.At.TryGetValue(path.Parent!.Text, out var list) && list.Elements.FirstOrDefault(e => e.Is == place) is { } element)
            return new FormMark(element.Kind, element.Beneath, IsWithin: true);
        return null;
    }

    /// <summary>What's wrong with a field, in words: what checking the record found there, or in something that isn't there to say it at.</summary>
    public IReadOnlyList<string> ProblemsAt(FieldPath path)
    {
        var (report, record) = (Session.Check.Report, Json);
        if (_problems.Of != report || _problems.Record != record)
        {
            _problems = (report, record, record is null ? Enumerable.Empty<string>().ToLookup(p => p)
                : report.All.Where(p => p.About == Record).Select(p => (Path: FieldPath.Find(p is RecordProblem r ? r.Path : ((LoadProblem)p).Path, record, Type.Type), p.Message))
                    .ToLookup(p => p.Path.Text, p => p.Message));
        }
        return [.. _problems.At[path.Text].Distinct()];
    }

    /// <summary>The fields that have problems, as <see cref="ProblemsAt"/> says them.</summary>
    public IReadOnlyCollection<string> Problems
    {
        get
        {
            _ = ProblemsAt(FieldPath.Root);
            return [.. _problems.At.Select(p => p.Key)];
        }
    }

    /// <summary>The plugin whose value a player with everything installed here would have, where the mod sets the field and it isn't the mod's; or null.</summary>
    public string? OverriddenBy(FieldPath path)
    {
        if (Session.Mod is not { } mod)
            return null;
        if (_contested.Of != Session.Catalog)
            _contested = (Session.Catalog, mod.Contested(Record).Where(c => c.Winner != mod.Id).ToLookup(c => c.Path, c => c.Winner));
        return _contested.At[path.Text].FirstOrDefault();
    }

    /// <summary>What the game leaves out of a text of the mod's (<see cref="GameText.Unshown"/>), or null for none. A label is the editor's, which shows it all.</summary>
    public string? Unshown(FormField field) => field is { Type: { Kind: FieldKind.Text, Words: null }, Value: { } value } && !IsLabel(field.Path) && IsMods(field.Path)
        ? GameText.Unshown(Session.Plugins, FieldText.Of(value, field.Type)) : null;

    /// <summary>Whether the mod gave a field its value: in a record of its own, or in what it changes or adds in another's.</summary>
    private bool IsMods(FieldPath path)
    {
        if (Session.ChangeTo(Record) is not { } change)
            return false;
        if (change.Kind == ChangeKind.Added)
            return true;
        for (var at = path; at is { IsRoot: false }; at = at.Parent)
        {
            if (Mark(at) is { IsWithin: false } or { Kind: ChangeKind.Added })
                return true;
        }
        return false;
    }

    /// <summary>Whether an object lacks a field it can't be without, or has one that its type doesn't: what's said at those fields.</summary>
    public static bool IsAmiss(FormField field) => field is { Type: { Kind: FieldKind.Object } type, Value: JsonObject o } && FormEdits.IsAmiss(type.ConcreteOf(o), type.KindField, o);

    /// <summary>What's wrong with a link, or null for one that names something there is, of a type it may.</summary>
    public string? Broken(FormField field)
    {
        if (field.Type is not { } type || (type.Kind == FieldKind.Link && field.Value is { } value ? FieldText.Of(value, type) : type.LinkOf(field.Value)) is not { } link)
            return null;
        if (!RecordId.TryParse(link, out var id))
            return "This isn't a record's ID.";
        return type.Targets is { } targets && !targets.Contains(id.Type) ? $"This is {FieldWords.A(FieldWords.TypeName(id.Type))}, where {FieldWords.Either(targets)} goes."
            : !RecordNames.IsThere(Session.Catalog, id) ? $"There's no {id}." : null;
    }

    /// <summary>The records that a field itself names: a link's, or each that one that goes by something can be.</summary>
    public static IEnumerable<RecordId> LinksIn(FormField field)
    {
        if (field.Type is not { IsLink: true } type || field.Value is not { } value)
            return [];
        IEnumerable<JsonNode?> all = value is JsonObject by ? [by[MenuValueConverter.Otherwise], .. (by[MenuValueConverter.Stops] as JsonArray ?? []).Select(s => s is JsonArray and [_, var there] ? there : null)] : [value];
        return [.. all.Select(v => RecordId.TryParse(type.LinkOf(v), out var id) ? id : (RecordId?)null).OfType<RecordId>()];
    }

    /// <summary>The first link that something can't be without and hasn't, in it or in an object in it, as a tripwire's flag is in what it does. Null where it lacks none.</summary>
    public FormField? LacksLink(FieldPath path) => At(path) is not { IsSet: true, Type.Kind: FieldKind.Object } held ? null
        : In(held).Select(f => f is { IsMissing: true, Type.Kind: FieldKind.Link } ? f : LacksLink(f.Path)).FirstOrDefault(f => f is not null);

    // ---- What can go in a field ------------------------------------------------------------------------------------------

    private string? Event => Json is { } record && Type.Type == typeof(TriggerRecord) ? (record["on"] as JsonValue)?.ToString() : null;

    /// <summary>The record types a link may name, which for what a trigger's event is about goes by the event.</summary>
    public IReadOnlyList<string> TargetsAt(FormField field) =>
        Type.Type != typeof(TriggerRecord) ? field.Type?.Targets ?? []
            : field.Path.Text == "subject" && TriggerEvents.Of(Event) is { About: { Count: > 0 } about } ? about
            // Only a script knows who has which place in the party.
            : [.. (field.Type?.Targets ?? []).Where(t => t != RecordTypes.Who)];

    /// <summary>
    /// Which records are offered for a link, or for an object that starts with one, where only some would do anything: for an npc's pose, the requests that their model has an animation for, and
    /// for a step of a wander node's errand those that anyone who comes there has, and whoever comes for whom it's about. Null for all of the types it may name.
    /// </summary>
    public IReadOnlyList<RecordId>? OfferedAt(FieldPath path)
    {
        if (path is { IsRoot: false, Parent: { IsRoot: false } step } && FormEdits.TypeOf(Json, Type, step) is { Place: OpUse.Errand, Kind: FieldKind.Object })
            return path.Name == "entity" ? [Who.Subject] : path.Name == "request" ? PlayedAt(step.Parent!) : null;
        var pose = path is { IsRoot: false, Name: "request" } ? path.Parent! : path;
        return pose is { IsRoot: false, Name: "pose", Parent: { } npc } && FormEdits.TypeOf(Json, Type, pose)?.Type == typeof(NpcPose)
            && npc.In(Json)?["entity"]?.ToString() is { } who && RecordId.TryParse(who, out var entity) ? Poses.For(Session.Plugins, entity) : null;
    }

    /// <summary>Which records are offered for what a new element of a list asks for first, as <see cref="OfferedAt"/> says for one that's there.</summary>
    /// <param name="kind">Which of its kinds the element is to be.</param>
    public IReadOnlyList<RecordId>? OfferedFor(FieldPath list, string? kind) =>
        FormEdits.TypeOf(Json, Type, list)?.Element is { Place: OpUse.Errand } step && FormEdits.AsksFirst(step, kind)?.Name == "request" ? PlayedAt(list) : null;

    /// <summary>What can be played at a wander node, by its errand's path.</summary>
    private IReadOnlyList<RecordId>? PlayedAt(FieldPath errand) => Session.Plugins.TryGet<ChunkRecord>(Record.Type == RecordTypes.Chunk ? Record : ChunkRecord.ChunkOf(Record)) is { } chunk
        && errand.Parent!.In(Json)?["index"]?.ToString() is { } key && chunk.Object(ChunkRecord.ObjectId(chunk.Id, key)) is WanderNodeObject node ? Errands.Playable(Session.Plugins, chunk, node) : null;

    /// <summary>The kinds an object here may be, the ones that make sense here: an op that runs here, on a trigger's event.</summary>
    /// <param name="type">The object's type: a field's, or a list's elements'.</param>
    public IReadOnlyList<Word> KindsFor(FieldType type)
    {
        var allowed = type.Type == typeof(ScriptOp) ? OpWords.Allowed(type.Place, Event).ToHashSet() : null;
        return [.. type.Kinds.Where(k => allowed?.Contains(k.Discriminator) != false)
            .Select(k => new Word(k.Discriminator, FieldWords.KindName(type.Type, k.Discriminator), FieldWords.Plain(RecordSchema.Description(k.Type))))];
    }

    /// <summary>
    /// What limits the ops of a script's field (<see cref="ScriptLimits"/>), or null for a field of anything else. An op that's limited can be picked all the same by a command: it's for a list that shows
    /// why not.
    /// </summary>
    /// <param name="at">Where the op is or is to go, or null for anywhere in the form.</param>
    public Func<string, string?>? LimitsOf(FieldType type, FieldPath? at = null)
    {
        if (type.Type != typeof(ScriptOp) || Record.Type != RecordTypes.Script || Json is not { } json)
            return null;
        var node = at ?? Part;
        while (node.Depth > 2)
            node = node.Parent!;
        var key = node.Depth == 2 && node.Parent!.Name == "nodes" ? node.Name : null;
        var graph = new ScriptGraph(json);
        var limits = ScriptLimits.Of(Session.Catalog, Record, graph, key);
        return op => limits.WhyNot(op, type.Place, graph[key]);
    }

    /// <summary>The elements a key may be of, each as its key with what the element is.</summary>
    public IReadOnlyList<(string Key, string Words)> KeysFor(FieldType type) => type.KeyOf is { } list && RecordSchema.Find(Type.Type, list) is { } property && Json?[list] is JsonArray elements
        ? [.. elements.Select(e => (property.Keyed!.KeyOf(e) ?? "", Words.Of(e, FieldType.Of(property).Element!)))] : [];

    /// <summary>Whether the field is the number or the name its element is found by, which changes only by <see cref="Rename"/>.</summary>
    public bool IsKey(FieldPath path) => !path.IsRoot && path.Parent is { Parent: { } list } && FormEdits.TypeOf(Json, Type, list)?.Keyed?.Keys.Contains(path.Name) == true
        && At(path)?.Type?.Kind != FieldKind.Link;

    /// <summary>Whether a list that has one of each, as a shop's stock does, has one for a record already.</summary>
    public bool IsInList(FieldPath list, RecordId id) => FormEdits.TypeOf(Json, Type, list)?.Keyed is { } keyed && list.Element(id.ToString(), keyed).In(Json) is not null;

    /// <summary>Whether a link can't name a record because it's what its element is found by, in a list that has another for that record.</summary>
    public bool IsTaken(FieldPath link, RecordId id) => link.Parent is { Parent: { } list } element && FormEdits.TypeOf(Json, Type, list)?.Keyed?.Keys.Contains(link.Name) == true
        && id.ToString() != element.Name && IsInList(list, id);

    /// <summary>Whether an element's key can be another (<see cref="Rename"/>).</summary>
    public bool CanRename(FieldPath element) => WhyCantRename(element) is null;

    /// <summary>Why an element can't have another key whatever it is, or null where it can.</summary>
    internal string? WhyCantRename(FieldPath element) => WhyNot ?? WhyNotRename(element);

    private string? WhyNotRename(FieldPath element) => element.Parent is not { } parent || FormEdits.TypeOf(Json, Type, parent) is not { Keyed: { } keyed } list ? $"{element} has no name."
        : FieldType.Of(RecordSchema.Find(list.Element!.ConcreteOf(element.In(Json)), keyed.Keys[0])!).Kind == FieldKind.Link ? "What an element is of is what it's found by: take it out and add another."
        : !IsOwn && !IsAdded(element) ? "It isn't the mod's own, and everything that names it goes by what it's called." : null;

    private bool IsOwn => Record.Namespace == Session.Mod?.Id;

    /// <summary>Whether something in another's record is there only by the mod, by itself or with what it's in.</summary>
    private bool IsAdded(FieldPath path)
    {
        // Which has the mod's changes looked up.
        if (Mark(path) is null && _marks.At.Count == 0)
            return false;
        for (var at = path; at is { IsRoot: false }; at = at.Parent)
        {
            if (_marks.At.TryGetValue(at.Text, out var change))
                return change.Kind == ChangeKind.Added;
        }
        return false;
    }

    /// <summary>Whether an element can go elsewhere in its list to some effect: in a plain list, or in one of the mod's own record that isn't found by number.</summary>
    public bool CanMove(FieldPath path) => !path.IsRoot && FormEdits.TypeOf(Json, Type, path.Parent!) is { Kind: FieldKind.List } list
        && (list.Keyed is null || Record.Namespace == Session.Mod?.Id && !list.Keyed.Positional);

    /// <summary>What moving an element would cost, in words, or null for nothing: an element of another's plain list can't be moved but by writing the list whole.</summary>
    public string? CostOfMoving(FieldPath path)
    {
        if (path.At is null || Record.Namespace == Session.Mod?.Id || path.In(Json) is not { } element)
            return null;
        var beneath = path.Parent!.In(Session.Mod?.GetJsonBeneath(Record)) as JsonArray;
        return beneath?.Any(e => FieldText.Same(e, element)) == true ? "The mod now says this list whole, so what other mods add to it is lost." : null;
    }

    // ---- Changing it -----------------------------------------------------------------------------------------------------

    /// <summary>What a path is in, in a step's words: the record, or one of a chunk's objects.</summary>
    private string HolderOf(FieldPath path)
    {
        var record = RecordNames.Of(Session.Catalog, Record);
        for (var at = path.Parent; at is not null; at = at.Parent)
        {
            if (IsObject(at) && At(at) is { Type: { } type, Value: { } value })
                return $"{Words.Of(value, type)}, in {record}";
        }
        return record;
    }

    /// <summary>A field by its label and what it's in, the record among that.</summary>
    public string InWords(FieldPath path, bool whole) => whole ? $"{InWords(path)} of {HolderOf(path)}" : InWords(path);

    /// <summary>A field in a step's words: its label, and what it's in where that's not the record.</summary>
    private string InWords(FieldPath path)
    {
        var labels = new List<string>();
        for (var at = path; !at.IsRoot && labels.Count < 2; at = at.Parent!)
        {
            var holder = FormEdits.TypeOf(Json, Type, at.Parent!);
            if (holder?.Kind != FieldKind.List)
                labels.Insert(0, holder?.Kind == FieldKind.Map ? Words.Key(at.Name, holder.Key!) : FieldWords.Label(holder?.Type, at.Name) + (labels.Count == 0 ? "" : ","));
        }
        return labels.Count == 2 ? $"{labels[0]} {labels[1].ToLowerInvariant()}" : labels.FirstOrDefault() ?? "";
    }

    private SessionChange Edit(string what, FieldPath path, Action<JsonObject> change, LinkPick? link = null, Action<ModProject>? then = null)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        // Worked out before the step, so that a record that can't be made leaves no trace of one.
        var made = link is { Name: { } name } pick ? Session.Starting(pick.Id, pick.From, name) : null;
        return Session.Edit($"{what} of {HolderOf(path)}", mod =>
        {
            if (made is not null)
                mod.Set(link!.Value.Id, made);
            mod.Change(Record, change);
            then?.Invoke(mod);
        });
    }

    /// <summary>Changes the record by a gesture of a page's own, as one step.</summary>
    /// <param name="what">What it does, for the step's words: "Move box".</param>
    public SessionChange Change(string what, Action<JsonObject> change) => WhyNot is { } why ? throw new ModEditException(why)
        : Session.Edit($"{what}, in {RecordNames.Of(Session.Catalog, Record)}", mod => mod.Change(Record, change));

    private ElementNames Names => new(Session.Mod!.Id, IsOwn);

    /// <summary>
    /// Puts a value in a field, or with none, clears it. An object that was made only for a field to be set in it goes with the last of them. Text is kept in what the game's font has
    /// (<see cref="GameText.Plain"/>), but for a label or a note.
    /// </summary>
    public SessionChange Set(FieldPath path, JsonNode? value) => Put($"{(value is null ? "Clear" : "Set")} {InWords(path)}", path,
        value is JsonValue said && said.TryGetValue(out string? text) && !IsLabel(path) && FormEdits.TypeOf(Json, Type, path) is { Kind: FieldKind.Text } ? JsonValue.Create(GameText.Plain(text)) : value);

    // The editor's own, which shows any character.
    private static bool IsLabel(FieldPath path) => !path.IsRoot && path.Name is "label" or "note";

    private SessionChange Put(string what, FieldPath path, JsonNode? value, LinkPick? link = null)
    {
        HashSet<string> holders = _holders.In == Json ? [.. _holders.Paths] : [];
        var change = Edit(what, path, r =>
        {
            var lacking = new List<string>();
            for (var at = path.Parent; at is { IsRoot: false } && at.In(r) is null; at = at.Parent)
                lacking.Add(at.Text);
            FormEdits.Set(r, Type, path, value);
            holders.UnionWith(lacking);
            for (var at = path; at.In(r) is null && at.Parent is { } holder && holders.Contains(holder.Text); at = holder)
            {
                if (holder.In(r) is JsonObject { Count: > 0 } left && !FieldText.Same(left, FormEdits.Starting(FormEdits.TypeOf(r, Type, holder)!)))
                    break;
                FormEdits.Set(r, Type, holder, null);
                holders.Remove(holder.Text);
            }
        }, link, mod => MapEdits.FollowCells(mod, Record, path));
        _holders = (Json, holders);
        return change;
    }

    /// <summary>Puts what's typed in a field (<see cref="FieldText.ReadShown"/>).</summary>
    public SessionChange Write(FieldPath path, string text) => Set(path, FieldText.ReadShown(text, FormEdits.TypeOf(Json, Type, path) ?? throw new ModEditException($"There's no field {path}.")));

    /// <summary>Names a record in a link, making it first where it's a new one.</summary>
    public SessionChange Link(FieldPath path, LinkPick link)
    {
        var field = At(path) ?? throw new ModEditException($"There's no field {path}.");
        if (field.Type!.Kind == FieldKind.Object)
            return Put($"Set {InWords(path)}", path, FormEdits.Starting(field.Type, link: link.Id), link);
        if (TargetsAt(field) is { Count: > 0 } targets && !targets.Contains(link.Id.Type))
            throw new ModEditException($"{link.Id} is {FieldWords.A(FieldWords.TypeName(link.Id.Type))}, and this is for {FieldWords.Either(targets)}.");
        if (IsTaken(path, link.Id))
            throw new ModEditException($"{RecordNames.Of(Session.Catalog, link.Id)} is in the list already.");
        return Put($"Set {InWords(path)}", path, FieldText.Link(link.Id, field.Type), link);
    }

    /// <summary>Makes an object that isn't there, with what it can't be without (<see cref="FormEdits.AsksFirst"/> says whether that's a link), or a list or map with nothing in it.</summary>
    public SessionChange Make(FieldPath path, string? kind = null, LinkPick? link = null) =>
        Edit($"Add {InWords(path)}", path, r => FormEdits.Set(r, Type, path, FormEdits.Starting(FormEdits.TypeOf(r, Type, path)!, kind, link?.Id)), link);

    /// <summary>Adds an element to a list, and returns where it is.</summary>
    /// <param name="kind">Which of its kinds it is, for a list of ops, effects or map objects.</param>
    /// <param name="link">What it names, for a list of links, or one whose elements start with one (<see cref="FormEdits.AsksFirst"/>).</param>
    public FieldPath Add(FieldPath list, string? kind = null, LinkPick? link = null)
    {
        var at = list;
        Edit($"Add to {InWords(list)}", list, r =>
        {
            at = FormEdits.Add(r, Type, list, Names, kind, link?.Id);
            TimeCamera(r, at);
        }, link);
        return at;
    }

    /// <summary>Adds a value to a map, under a record's ID or any other key, and returns where it is.</summary>
    public FieldPath AddEntry(FieldPath map, string key, LinkPick? link = null)
    {
        var at = map;
        Edit($"Add to {InWords(map)}", map, r =>
        {
            at = FormEdits.AddEntry(r, Type, map, key);
            if (Type.Type == typeof(MenuRecord))
                MenuEdits.Added(r, at, Session.Plugins);
        }, link);
        return at;
    }

    /// <summary>Adds a copy of an element after it, and returns where it is.</summary>
    public FieldPath Duplicate(FieldPath path)
    {
        var at = path;
        Edit($"Copy one in {InWords(path.Parent!)}", path, r =>
        {
            at = FormEdits.Duplicate(r, Type, path, Names);
            // A map object that names itself, as a wander node that's its own next does, has a copy that names itself.
            if (IsObject(path) && at.In(r) is { } copy)
                Called(path.Name, at.Name).Rename(copy, FormEdits.TypeOf(r, Type, at));
        });
        return at;
    }

    /// <summary>Takes an element, a map's value or a field out.</summary>
    public SessionChange Remove(FieldPath path) => path.Parent is { } parent && FormEdits.TypeOf(Json, Type, parent)?.Kind is FieldKind.List or FieldKind.Map
        ? Edit($"Take one out {(parent.IsRoot ? "" : $"of {InWords(parent)}")}", path, r => FormEdits.Remove(r, Type, path))
        : Edit($"Clear {InWords(path)}", path, r => FormEdits.Remove(r, Type, path));

    /// <summary>Moves an element so many places down its list, or up, and returns where it is.</summary>
    public FieldPath Move(FieldPath path, int by)
    {
        var at = path;
        Edit($"Move one in {InWords(path.Parent!)}", path, r => at = FormEdits.Move(r, Type, path, by));
        return at;
    }

    /// <summary>Makes an object another of its type's kinds, with what both have kept.</summary>
    public SessionChange SetKind(FieldPath path, string kind, LinkPick? link = null) =>
        Edit($"Change {(At(path)?.Type is { } t && t.Kinds.Count > 0 ? InWords(path) : "")}", path, r =>
        {
            FormEdits.SetKind(r, Type, path, kind, link?.Id);
            TimeCamera(r, path);
        }, link);

    /// <summary>Has a camera move that's new in a script's setup say how long it takes (<see cref="ScriptEdits.TimeCamera"/>).</summary>
    private void TimeCamera(JsonObject record, FieldPath op)
    {
        if (Type.Type == typeof(ScriptRecord) && op is { At: { } at, Parent: { Name: "setup", Parent: { } node } })
            ScriptEdits.TimeCamera(record, node.Name, at);
    }

    /// <summary>Sets a field, or a section with everything in it, back to what it is without the mod.</summary>
    public SessionChange SetBack(FieldPath path) => path.IsRoot ? Session.Remove(Record) : Session.SetBack(Record, path.Text, mod => MapEdits.PutCellsBack(mod, Record, path));

    private bool IsObject(FieldPath path) => Type.Type == typeof(ChunkRecord) && path.Parent?.Text == "objects";

    /// <summary>
    /// Gives an element of a keyed list another key, and whatever names it in the record with it, or for a map object, anywhere in the mod, and returns where it is. Only one the mod added can have another,
    /// or any in its own record. In another's record a name is in the mod's namespace, which goes before it by itself.
    /// </summary>
    public FieldPath Rename(FieldPath element, string key)
    {
        var (at, name, value) = Renaming(element, key);
        if (at.Name == element.Name)
            return element;
        key = at.Name;
        var keyed = FormEdits.TypeOf(Json, Type, element.Parent!)!.Keyed!;
        Edit($"Rename {element.Name} to {key}, one in {InWords(element.Parent!)}", element, r =>
        {
            var was = element.In(r)![name.Name]!.DeepClone();
            if (keyed.Positional)
            {
                foreach (var reference in PositionalLists.Refs(r, Type.Type).Where(k => k.List == element.Parent!.Name && FieldText.Same(k.Value, was)))
                    reference.Set(value.DeepClone());
            }
            else
            {
                element.In(r)![name.Name] = value.DeepClone();
                if (Type.Type == typeof(ShotRecord) && element.Parent!.Text == "cast")
                    ShotNames.Follow(r, element.Name, key);
            }
        }, then: !IsObject(element) ? null : mod => mod.Rename(Called(element.Name, key)));
        return at;
    }

    /// <summary>What an element would be called by a key as it's typed (<see cref="Rename"/>). One that it can't have is a <see cref="ModEditException"/>.</summary>
    internal string KeyFor(FieldPath element, string key) => Renaming(element, key).At.Name;

    private (FieldPath At, RecordSchema.Property Name, JsonNode Value) Renaming(FieldPath element, string key)
    {
        if (WhyCantRename(element) is { } why)
            throw new ModEditException(why);
        var list = FormEdits.TypeOf(Json, Type, element.Parent!)!;
        key = key.Trim();
        if (key.Length == 0)
            throw new ModEditException("It needs a name.");
        var name = RecordSchema.Find(list.Element!.ConcreteOf(element.In(Json)), list.Keyed!.Keys[0])!;
        var type = FieldType.Of(name);
        // What only a number can find has no name to put the mod's before.
        if ((!IsOwn || IsObject(element) && !key.All(char.IsAsciiDigit)) && type.Kind != FieldKind.Whole)
        {
            if (!key.Contains(':', StringComparison.Ordinal))
                key = $"{Session.Mod!.Id}:{ModSession.IdFor(key)}";
            if (!PositionalLists.IsName(key, out var by) || by != Session.Mod!.Id)
                throw new ModEditException($"It's named in the mod's namespace, such as {Session.Mod!.Id}:shrine.");
        }
        var value = FieldText.Read(key, type)!;
        // As the list spells it: 7 for 07.
        key = FieldText.Of(value, type);
        var at = element.Parent!.Element(key, list.Keyed);
        if (key != element.Name && at.In(Json) is not null)
            throw new ModEditException($"There's already {key} in the list.");
        return (at, name, value);
    }

    /// <summary>The ID that a chunk's object has by another key.</summary>
    private NewIds Called(string was, string now) => new(new Dictionary<RecordId, RecordId> { [ChunkRecord.ObjectId(Record, was)] = ChunkRecord.ObjectId(Record, now) });
}
