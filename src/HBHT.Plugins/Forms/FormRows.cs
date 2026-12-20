using System.Text.Json.Nodes;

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
}

/// <summary>A row of a form.</summary>
/// <param name="Field">The field it's of. For an <see cref="FormRowKind.Add"/> or <see cref="FormRowKind.Unset"/> row, what's added to.</param>
/// <param name="Depth">How far in it is.</param>
/// <param name="IsOpen">Whether a nest's own rows follow it.</param>
/// <param name="Text">What a note says.</param>
/// <param name="HasProblems">Whether something in a folded nest is wrong.</param>
public sealed record FormRow(FormRowKind Kind, FormField Field, int Depth, IReadOnlyList<FormField> Parts, bool IsOpen = false, string? Text = null, bool HasProblems = false)
{
    /// <summary>The same for the same row from one time it's made to the next, whatever its value.</summary>
    public string Key => Kind == FormRowKind.Note ? $"{Kind} {Field.Path}: {Text}" : Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest ? Field.Path.Text : $"{Kind} {Field.Path}";
}

/// <summary>
/// Which rows a form has: what's folded out, and of the many fields a record could set and doesn't, which are in sight (docs/systems/editor.md#the-form). A section shows what's set and what there must
/// be, and the rest by name at its end, unless it has only a few fields, when all have rows. A field that's had a row keeps it while the form shows the record, so that clearing one moves nothing.
/// </summary>
public sealed class FormRows(RecordForm form)
{
    /// <summary>The most fields a section has for each to have a row whether or not it's set.</summary>
    public const int Few = 6;

    // How many rows a record folds out to by itself as it's first shown, and the most a search shows.
    private const int AtFirst = 56, MostFound = 400;

    private static readonly FormField[] None = [];

    private readonly HashSet<string> _open = [], _shown = [];

    public RecordForm Form => form;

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

    /// <summary>Gives a field a row and folds out everything it's in, so that it can be gone to.</summary>
    public void Reveal(FieldPath path)
    {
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
        var rows = Build();
        var next = new Queue<FormRow>(rows.Where(r => r is { Kind: FormRowKind.Nest, Field.IsSet: true }));
        var count = rows.Count;
        while (next.TryDequeue(out var row))
        {
            var inside = Inside(row.Field, row.Depth + 1);
            if (count + inside.Count > AtFirst)
                continue;
            count += inside.Count;
            _open.Add(row.Field.Path.Text);
            foreach (var r in inside.Where(r => r is { Kind: FormRowKind.Nest, Field.IsSet: true }))
                next.Enqueue(r);
        }
    }

    /// <summary>Follows the elements of a plain list, whose paths are their places, as one's put in, taken out or moved: what was folded out of each still is.</summary>
    /// <param name="moved">Where each one goes, or null for one that's gone.</param>
    public void Follow(FieldPath list, Func<int, int?> moved)
    {
        var start = list.Text + "[";
        foreach (var paths in new[] { _open, _shown })
        {
            var inside = paths.Where(p => p.StartsWith(start, StringComparison.Ordinal)).ToList();
            paths.ExceptWith(inside);
            foreach (var path in inside)
            {
                var end = path.IndexOf(']', start.Length);
                if (int.TryParse(path[start.Length..end], out var at) && moved(at) is { } to)
                    paths.Add($"{start}{to}{path[end..]}");
            }
        }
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
        if (root.Type?.Kind == FieldKind.Object && !IsCompact(root.Type))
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
        var fields = form.In(holder).Where(f => f.Type?.Kind != FieldKind.Id).ToList();
        var all = ShowsAll || fields.Count <= Few && form.WhyNot is null;
        var rest = new List<FormField>();
        foreach (var field in fields)
        {
            if (all || field.IsSet || field.IsRequired || _shown.Contains(field.Path.Text) || form.Mark(field.Path) is not null || form.ProblemsAt(field.Path).Count > 0)
                Row(field, depth, rows);
            else
                rest.Add(field);
        }
        // With nothing to change, what isn't set has nothing to say.
        if (rest.Count > 0 && form.WhyNot is null)
            rows.Add(new FormRow(FormRowKind.Unset, holder, depth, rest));
    }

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
            rows.Add(new FormRow(FormRowKind.Nest, field, depth, None, open, HasProblems: !open && form.Problems.Any(p => p.Length > field.Path.Text.Length && PluginSet.IsIn(p, field.Path.Text))));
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
