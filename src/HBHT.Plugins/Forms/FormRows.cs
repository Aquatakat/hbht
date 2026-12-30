using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What a row of a form is.</summary>
public enum FormRowKind
{
    /// <summary>A field with one value, on one row.</summary>
    Value,
    /// <summary>A small object with each of its fields in the one row (<see cref="FormRow.Parts"/>).</summary>
    Compact,
    /// <summary>An object, a list or a map, which folds out into rows of its own.</summary>
    Nest,
    /// <summary>Which kind an object is, the first row of one that may be of several.</summary>
    Kind,
    /// <summary>The end of an open list or map, for adding to it.</summary>
    Add,
    /// <summary>The fields of an object that aren't set and have no rows, by name (<see cref="FormRow.Parts"/>).</summary>
    Unset,
    /// <summary>An element or a map's value that the mod takes out, as it was.</summary>
    Gone,
    /// <summary>Something to say of the field over it: what's wrong with it, or that another mod has it otherwise.</summary>
    Note,
    /// <summary>The title of a page's section (<see cref="FormSection"/>), which folds.</summary>
    Section,
    /// <summary>The title of a column in a section.</summary>
    Heading,
    /// <summary>What's over a table's columns (<see cref="FormTable"/>), whose rows are <see cref="Compact"/>.</summary>
    TableHead,
    /// <summary>A control of the page's own, by the name in <see cref="FormRow.Text"/>.</summary>
    Panel,
    /// <summary>Something a page has to say (<see cref="FormRow.Text"/>).</summary>
    Hint,
}

/// <summary>A row of a form.</summary>
/// <param name="Field">The field it's of. For an <see cref="FormRowKind.Add"/> or <see cref="FormRowKind.Unset"/> row, what's added to.</param>
/// <param name="Depth">How far in it is.</param>
/// <param name="IsOpen">Whether a nest's own rows follow it.</param>
/// <param name="Text">What a note says, a title is, or a page's control is called.</param>
/// <param name="HasProblems">Whether something in a folded nest is wrong.</param>
public sealed record FormRow(FormRowKind Kind, FormField Field, int Depth, IReadOnlyList<FormField> Parts, bool IsOpen = false, string? Text = null, bool HasProblems = false)
{
    /// <summary>The same for the same row from one time it's made to the next, whatever its value.</summary>
    public string Key => IsField ? Field.Path.Text : Text is null ? $"{Kind} {Field.Path}" : $"{Kind} {Field.Path}: {Text}";

    /// <summary>Whether it's a field itself, rather than something about one or the end of one.</summary>
    public bool IsField => Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest;

    /// <summary>Whether it's an element of a list, whole.</summary>
    public bool IsElement => IsField && Field.Path.IsElement;

    /// <summary>The column of a page it's in, or null for the whole width.</summary>
    public FormColumn? In { get; init; }

    /// <summary>The table it's a row of, or null.</summary>
    public FormTable? Table { get; init; }
}

/// <summary>
/// Which rows a form has: what's folded out, and of the many fields a record could set and doesn't, which are in sight (docs/systems/editor.md#the-form). A section shows what's set and what there must
/// be, and the rest by name at its end, unless it has only a few fields, when all have rows. A field that's had a row keeps it while the form shows the record, so that clearing one moves nothing.
/// The fields with a value come first, in their order, and after them the objects and lists, so that the ones go across in columns together and it's plain what each of the others holds.
/// </summary>
public sealed class FormRows(RecordForm form)
{
    /// <summary>The most fields a section has for each to have a row whether or not it's set.</summary>
    public const int Few = 6;

    // How many rows a record folds out to by itself as it's first shown, and the most a search shows.
    private const int AtFirst = 56, MostFound = 400;

    private static readonly FormField[] None = [];

    private readonly HashSet<string> _open = [], _shown = [];
    // A page's sections that have been folded out or up, by their titles. The others are as the layout has them.
    private readonly Dictionary<string, bool> _sections = [];

    public RecordForm Form => form;

    /// <summary>How the record's page lays it out, as it is now, or null for a form made from its type alone.</summary>
    public Func<RecordForm, FormLayout>? Layout { get; init; }

    /// <summary>Which fields have no row, as whoever shows it shows them another way: only of what it's of, not of what's in that.</summary>
    public Func<FormField, bool>? Without { get; init; }

    /// <summary>Which fields are folded up at first, however much room there is (<see cref="OpenSome"/>).</summary>
    public Func<FormField, bool>? StartsFolded { get; init; }

    /// <summary>Whether every field has a row, set or not.</summary>
    public bool ShowsAll { get; set; }

    /// <summary>What's searched for: only fields with it in their name or their value have rows, with what they're in. Empty for no search.</summary>
    public string Search { get; set; } = "";

    public bool IsOpen(FieldPath path) => _open.Contains(path.Text);

    /// <summary>Folds an object, a list or a map out, or up.</summary>
    public void Open(FieldPath path, bool open = true)
    {
        if (open)
            _open.Add(path.Text);
        else
            _open.Remove(path.Text);
    }

    /// <summary>Folds what a row is of out, or up.</summary>
    public void Open(FormRow row, bool open)
    {
        if (row.Kind == FormRowKind.Section)
            _sections[row.Text!] = open;
        else
            Open(row.Field.Path, open);
    }

    /// <summary>Gives a field a row and folds out everything it's in, so that it can be gone to.</summary>
    public void Reveal(FieldPath path)
    {
        if (Layout?.Invoke(form) is { } layout)
            _sections[layout.Of(path)?.Title ?? layout.Rest] = true;
        _shown.Add(path.Text);
        for (var at = path.Parent; at is not null && !at.IsRoot; at = at.Parent)
        {
            _open.Add(at.Text);
            _shown.Add(at.Text);
        }
    }

    /// <summary>Folds out as much of the record as makes a screenful, the outermost first. A small one is all in sight, and a large one is a list of what's in it.</summary>
    public void OpenSome()
    {
        _open.Clear();
        _shown.Clear();
        _sections.Clear();
        // A page's sections say themselves which are folded.
        if (Layout is not null)
            return;
        var rows = Build();
        var next = new Queue<FormRow>(rows.Where(r => r is { Kind: FormRowKind.Nest, Field.IsSet: true }));
        var count = rows.Count;
        while (next.TryDequeue(out var row))
        {
            if (StartsFolded?.Invoke(row.Field) == true)
                continue;
            var inside = Inside(row.Field, row.Depth + 1);
            if (count + inside.Count > AtFirst)
                continue;
            count += inside.Count;
            _open.Add(row.Field.Path.Text);
            foreach (var r in inside.Where(r => r is { Kind: FormRowKind.Nest, Field.IsSet: true }))
                next.Enqueue(r);
        }
    }

    /// <summary>Follows an element that's been moved in the record (<see cref="PathMoves"/>): what was folded out of it still is.</summary>
    public void Follow(Func<string, string?> moved)
    {
        foreach (var paths in new[] { _open, _shown })
        {
            var now = paths.Select(moved).OfType<string>().ToList();
            paths.Clear();
            paths.UnionWith(now);
        }
    }

    /// <summary>Takes on what's folded out and searched for in another form's rows, as for the same record under another ID.</summary>
    /// <param name="moved">Where each path is in this one, or null for one that isn't.</param>
    public void Take(FormRows other, Func<string, string?> moved)
    {
        _open.UnionWith(other._open);
        _shown.UnionWith(other._shown);
        Follow(moved);
        foreach (var (title, isOpen) in other._sections)
            _sections[title] = isOpen;
        (ShowsAll, Search) = (other.ShowsAll, other.Search);
    }

    /// <summary>The rows, as the record is now.</summary>
    public IReadOnlyList<FormRow> Build()
    {
        if (form.Root is not { } root)
            return [];
        if (Search.Trim() is { Length: > 0 } search)
        {
            var found = new List<FormRow>();
            Find(root, 0, search, found);
            return found;
        }
        var rows = new List<FormRow>();
        Notes(root, 0, rows);
        if (Layout?.Invoke(form) is { } layout && root.Type?.Kind == FieldKind.Object)
            Laid(layout, root, rows);
        else if (root.Type?.Kind == FieldKind.Object && !IsCompact(root.Type))
            Fields(root, 0, rows);
        else
            Row(root, 0, rows);
        return rows;
    }

    /// <summary>Whether an object's fields are few and small enough to be in a row: an amount and how it grows, a flag and whether it's to be set.</summary>
    public static bool IsCompact(FieldType type)
    {
        if (type.Kind != FieldKind.Object || type.Kinds.Count > 0)
            return false;
        var room = 0;
        foreach (var property in FieldType.PropertiesOf(type.Type))
        {
            room += FieldType.Of(property).Kind switch
            {
                FieldKind.Whole or FieldKind.Number or FieldKind.Switch or FieldKind.Key => 1,
                FieldKind.Link or FieldKind.Choice => 2,
                _ => 5,
            };
        }
        return room <= 4;
    }

    private void Fields(FormField holder, int depth, List<FormRow> rows)
    {
        if (holder.Type!.Kinds.Count > 0)
            rows.Add(new FormRow(FormRowKind.Kind, holder, depth, None));
        // The record's ID is in its tab's line, and can't be changed.
        var fields = NestsLast(form.In(holder).Where(f => f.Type?.Kind != FieldKind.Id && !(depth == 0 && Without?.Invoke(f) == true))).ToList();
        var all = ShowsAll || fields.Count <= Few && form.WhyNot is null;
        var rest = new List<FormField>();
        foreach (var field in fields)
        {
            if (all || HasRow(field))
                Row(field, depth, rows);
            else
                rest.Add(field);
        }
        // With nothing to change, what isn't set has nothing to say.
        if (rest.Count > 0 && form.WhyNot is null)
            rows.Add(new FormRow(FormRowKind.Unset, holder, depth, rest));
    }

    private static IEnumerable<FormField> NestsLast(IEnumerable<FormField> fields) => fields.OrderBy(f => f.Type is { IsNest: true } type && !IsCompact(type));

    /// <summary>Whether a field has a row where those that aren't set don't.</summary>
    private bool HasRow(FormField field) => field.IsSet || field.IsRequired || EasesACamera(field) || _shown.Contains(field.Path.Text) || form.Mark(field.Path) is not null || form.ProblemsAt(field.Path).Count > 0;

    // A camera eases to a key where it says nothing, so "not set" would say the opposite. A mark has none of this, as whoever's on foot only walks to one.
    private static bool EasesACamera(FormField field) => field.Type?.Type == typeof(ShotEasing) && field.Path.Text.StartsWith("camera", StringComparison.Ordinal);

    private bool HasProblemsIn(string path) => form.Problems.Any(p => p.Length > path.Length && PluginSet.IsIn(p, path));

    private void Row(FormField field, int depth, List<FormRow> rows)
    {
        // But not for being among every field, or found, which is over once that is.
        if (!ShowsAll && Search.Length == 0)
            _shown.Add(field.Path.Text);
        if (field.Type is not { IsNest: true } type)
        {
            rows.Add(new FormRow(FormRowKind.Value, field, depth, None));
            Notes(field, depth, rows);
        }
        else if (IsCompact(type))
        {
            var parts = form.In(field);
            rows.Add(new FormRow(FormRowKind.Compact, field, depth, parts));
            Notes(field, depth, rows);
            foreach (var part in field.IsSet ? parts : None)
                Notes(part, depth, rows);
        }
        else
        {
            var open = field.IsSet && IsOpen(field.Path);
            rows.Add(new FormRow(FormRowKind.Nest, field, depth, None, open, HasProblems: !open && HasProblemsIn(field.Path.Text)));
            Notes(field, depth, rows);
            if (open)
                rows.AddRange(Inside(field, depth + 1));
        }
    }

    private List<FormRow> Inside(FormField field, int depth)
    {
        var rows = new List<FormRow>();
        if (field.Type!.Kind == FieldKind.Object)
        {
            Fields(field, depth, rows);
            return rows;
        }
        foreach (var element in form.In(field))
            Row(element, depth, rows);
        foreach (var gone in form.GoneFrom(field))
            rows.Add(new FormRow(FormRowKind.Gone, gone, depth, None));
        if (form.WhyNot is null)
            rows.Add(new FormRow(FormRowKind.Add, field, depth, None));
        return rows;
    }

    // ---- A page's --------------------------------------------------------------------------------------------------------

    private void Laid(FormLayout layout, FormField root, List<FormRow> rows)
    {
        var claimed = layout.Sections.SelectMany(s => s.Columns.SelectMany(c => c.Parts).Where(p => p.IsFields).Select(p => p.Path)).ToHashSet();
        // What's wrong with an object whose fields are here and there is said where the first of them are.
        var noted = new HashSet<string> { "" };
        foreach (var section in layout.Sections)
        {
            if (section.Of is { } of && form.At(PathOf(of)) is { IsSet: false } none)
            {
                Row(none, 0, rows);
                continue;
            }
            var fields = section.Columns.SelectMany(c => c.Parts).Where(p => p.IsFields).Select(Labelled).OfType<FormField>().ToList();
            if (!Titled(section.Title, section.IsFolded, section.Of is { } its ? form.At(PathOf(its))! : root, fields, rows))
                continue;
            if (section.Of is { } whole)
                noted.Add(whole);
            foreach (var holder in fields.Select(f => f.Path.Parent!).Where(p => !claimed.Contains(p.Text) && noted.Add(p.Text)).ToList())
            {
                if (form.At(holder) is { IsSet: true } held)
                    Notes(held, 0, rows);
            }
            for (var i = 0; i < section.Columns.Length; i++)
            {
                var column = section.Columns[i];
                var inside = Column(column, $"{section.Title} {i}", root, claimed);
                rows.AddRange(section.Columns.Length == 1 && column.Most == int.MaxValue ? inside : inside.Select(r => r with { In = column }));
            }
        }
        var rest = NestsLast(Unclaimed(root, claimed)).ToList();
        if (!rest.Any(f => f.IsSet || form.WhyNot is null) || !Titled(layout.Rest, true, root, rest, rows))
            return;
        foreach (var field in rest.Where(f => ShowsAll || HasRow(f)))
            Row(field, 0, rows);
        if (form.WhyNot is null && rest.Where(f => !(ShowsAll || HasRow(f))).ToList() is { Count: > 0 } unset)
            rows.Add(new FormRow(FormRowKind.Unset, root, 0, unset, Text: layout.Rest));
    }

    /// <summary>Adds a section's title, and returns whether it's folded out.</summary>
    private bool Titled(string title, bool isFolded, FormField of, IReadOnlyList<FormField> fields, List<FormRow> rows)
    {
        var open = _sections.GetValueOrDefault(title, !isFolded);
        rows.Add(new FormRow(FormRowKind.Section, of, 0, fields, open, title, !open && fields.Any(f => form.ProblemsAt(f.Path).Count > 0 || HasProblemsIn(f.Path.Text))));
        if (open && !of.Path.IsRoot)
            Notes(of, 0, rows);
        return open;
    }

    private static FieldPath PathOf(string path) => path.Split('.').Aggregate(FieldPath.Root, (at, name) => at.Field(name));

    private FormField? Labelled(FormPart part) => form.At(PathOf(part.Path)) is not { } field ? null : part.Label is { } label ? field with { Label = label } : field;

    private List<FormRow> Column(FormColumn column, string key, FormField root, HashSet<string> claimed)
    {
        var (rows, rest) = (new List<FormRow>(), new List<FormField>());
        if (column.Title is { } title)
        {
            var of = column.Parts is [{ IsFields: true } only] ? Labelled(only) ?? root : root;
            rows.Add(new FormRow(FormRowKind.Heading, of, 0, None, Text: title));
            if (!of.Path.IsRoot)
                Notes(of, 0, rows);
        }
        foreach (var part in column.Parts)
        {
            if (!part.IsFields)
            {
                rows.Add(new FormRow(part.Show == PartShow.Panel ? FormRowKind.Panel : FormRowKind.Hint, root, 0, None, Text: part.Path));
                continue;
            }
            if (Labelled(part) is not { } field)
                continue;
            switch (part.Show)
            {
                case PartShow.Inside when field.Type!.Kind == FieldKind.Object:
                    foreach (var inside in NestsLast(form.In(field).Where(f => !claimed.Contains(f.Path.Text))))
                        Or(inside);
                    break;
                case PartShow.Inside:
                    rows.AddRange(Inside(field, 0));
                    break;
                case PartShow.EveryKey:
                    foreach (var entry in form.EveryEntry(field, part.Blank).Where(e => e.Name != part.Without && (e.IsSet || form.WhyNot is null)))
                        Row(entry, 0, rows);
                    break;
                case PartShow.Table:
                    rows.Add(new FormRow(FormRowKind.TableHead, field, 0, None) { Table = part.Table });
                    Notes(field, 0, rows);
                    rows.AddRange(Inside(field, 0).Select(r => r with { Table = part.Table }));
                    break;
                case PartShow.WhenSet:
                    Or(field);
                    break;
                default:
                    Row(field, 0, rows);
                    break;
            }
        }
        if (rest.Count > 0 && form.WhyNot is null)
            rows.Add(new FormRow(FormRowKind.Unset, root, 0, rest, Text: key));
        return rows;

        void Or(FormField field)
        {
            if (ShowsAll || HasRow(field))
                Row(field, 0, rows);
            else
                rest.Add(field);
        }
    }

    /// <summary>The fields that no section has, out of an object some of whose fields one does.</summary>
    private List<FormField> Unclaimed(FormField holder, HashSet<string> claimed)
    {
        var rest = new List<FormField>();
        foreach (var field in form.In(holder).Where(f => f.Type?.Kind != FieldKind.Id && !claimed.Contains(f.Path.Text)))
        {
            if (field.Type?.Kind == FieldKind.Object && claimed.Any(c => c.StartsWith(field.Path.Text + ".", StringComparison.Ordinal)))
                rest.AddRange(Unclaimed(field, claimed));
            else
                rest.Add(field);
        }
        return rest;
    }

    private void Notes(FormField field, int depth, List<FormRow> rows)
    {
        var said = form.ProblemsAt(field.Path);
        // That it's missing is said here, in the same words wherever it is; the check says it once for all an object lacks, at the object.
        if (field.IsMissing)
            rows.Add(Note(field.Type?.Kind == FieldKind.Link ? $"It needs {FieldWords.Either(form.TargetsAt(field))}." : "It needs a value."));
        else if (field.Type is null)
            rows.Add(Note($"The game knows no “{field.Name}” here, so it refuses the record."));
        else if (said.Count == 0 && form.WhyNot is null && form.Broken(field) is { } broken)
            rows.Add(Note(broken));
        else if (form.Unshown(field) is { } unshown)
            rows.Add(Note(unshown));
        var lacks = said.Count > 0 && RecordForm.IsAmiss(field);
        foreach (var problem in said)
        {
            if (!(lacks && (problem.StartsWith("It needs its ", StringComparison.Ordinal) || problem.StartsWith("There's no field called", StringComparison.Ordinal))) && field.Type is not null && !field.IsMissing)
                rows.Add(Note(problem));
        }
        if (form.OverriddenBy(field.Path) is { } other)
            rows.Add(Note($"{other}, which is installed too, sets this after your mod, so with both it's as {other} has it."));

        FormRow Note(string text) => new(FormRowKind.Note, field, depth, None, Text: text);
    }

    /// <summary>The rows of everything that matches in a field, each with what it's in over it. Returns whether there's any.</summary>
    private bool Find(FormField holder, int depth, string search, List<FormRow> rows)
    {
        var any = false;
        foreach (var field in form.In(holder).Where(f => f.Type?.Kind != FieldKind.Id))
        {
            if (rows.Count >= MostFound)
                return any;
            var isNest = field.Type is { IsNest: true } type && !IsCompact(type);
            if (Matches(field, search, isNest))
            {
                any = true;
                Row(field, depth, rows);
                // What's in one that's folded out is all there, what matches among it.
                if (isNest && IsOpen(field.Path))
                    continue;
            }
            if (!isNest || !field.IsSet)
                continue;
            var inside = new List<FormRow>();
            if (!Find(field, depth + 1, search, inside))
                continue;
            if (rows.LastOrDefault()?.Field.Path.Equals(field.Path) == true)
                rows.RemoveAt(rows.Count - 1);
            rows.Add(new FormRow(FormRowKind.Nest, field, depth, None, IsOpen: true));
            rows.AddRange(inside);
            any = true;
        }
        return any;
    }

    private bool Matches(FormField field, string search, bool isNest)
    {
        if (Has(field.Label) || Has(field.Name))
            return true;
        if (isNest || field.Value is not { } value)
            return false;
        return Has(field.Type is { } type ? form.Words.Of(value, type) : value.ToString()) || value is JsonValue v && v.TryGetValue(out string? text) && Has(text);

        bool Has(string text) => text.Contains(search, StringComparison.OrdinalIgnoreCase);
    }
}
