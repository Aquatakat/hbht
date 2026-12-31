using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// One row of a form drawn (<see cref="FormRow"/>): what the field's called, what it's changed by, and what else can be done to it, which comes up as the mouse is over it. <see cref="FormView"/> makes
/// one for each row in sight and puts it where <see cref="FormFlow"/> says. All there is to a field is by it: the buttons follow its name, or what a line says, rather than standing at the form's far side.
/// </summary>
public partial class FormRowView : Control
{
    private const int NumberWidth = 46, ButtonWidth = 19;

    private static readonly Color Dim = EditorTheme.Help, LinkColour = new(0.55f, 0.75f, 1);
    public static readonly Color Added = new(0.6f, 0.86f, 0.6f), Changed = new(0.95f, 0.85f, 0.6f), Removed = new(0.95f, 0.62f, 0.58f), Wrong = new(1, 0.6f, 0.45f);

    private readonly FormView _form;
    private readonly Label _label = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
    // What a folded nest comes to, what a note says, or the count of a list that's open.
    private readonly Label _words = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<(FieldEditor Editor, Label? Label)> _editors = [];
    private readonly List<Button> _chips = [];
    private readonly Button _back, _remove, _more;
    // What an element of a list with an order is dragged by, made as it's first wanted.
    private TextureRect? _grip;
    private bool _hovered;
    // Where what it says ends, which its buttons follow, how far they may go, and the label that gives way to them.
    private float _end, _most;
    private Label? _gives;

    public FormRowView(FormView form, FormRow row, FormSpot spot)
    {
        (_form, Row, Spot) = (form, row, spot);
        Signature = SignatureOf(form, row, spot);
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        FocusMode = Folds ? FocusModeEnum.All : FocusModeEnum.None;
        // A name over its box is small and quiet, and a title isn't.
        _label.AddThemeFontSizeOverride("font_size", LabelSize = row.Kind == FormRowKind.Section ? EditorTheme.TitleSize : EditorTheme.SizeOf(spot.IsCell ? FormText.Name : row.Kind == FormRowKind.Unset ? FormText.Help : FormText.Value));
        _words.AddThemeFontSizeOverride("font_size", EditorTheme.SizeOf(row.IsElement ? FormText.Value : FormText.Help));
        AddChild(_label);
        AddChild(_words);
        _back = Small(Icons.Back);
        _back.Pressed += () => _form.SetBack(Row);
        _remove = Small(Icons.Cross);
        _remove.Pressed += () => _form.Remove(Row);
        _more = Small(Icons.More);
        _more.Pressed += () => _form.ShowMenu(Row, _more);
        switch (row.Kind)
        {
            case FormRowKind.Value:
                _editors.Add((FieldEditor.For(form, row.Field, spot.IsLong), null));
                break;
            case FormRowKind.Compact:
                for (var i = 0; i < row.Parts.Count; i++)
                    _editors.Add((FieldEditor.For(form, row.Parts[i], false), row.Table is null && FormFlow.HasName(row, i) ? Part(row.Parts[i]) : null));
                break;
        }
        foreach (var (editor, label) in _editors)
        {
            if (label is not null)
                AddChild(label);
            AddChild(editor.Control);
            foreach (var stop in editor is BoundLinkEditor either ? [either.Link.Name, either.Text.Control] : new[] { StopOf(editor) })
            {
                stop.FocusEntered += Light;
                stop.FocusExited += Light;
                if (editor is TextEditor or LongTextEditor)
                    stop.FocusExited += () => _form.Left(this);
            }
        }
        FocusEntered += Light;
        FocusExited += Light;
    }

    public FormRow Row { get; private set; }

    public FormSpot Spot { get; private set; }

    private int LabelSize { get; }

    /// <summary>Whether it's what folds others out: an object's, a list's or a section's row.</summary>
    private bool Folds => Row.Kind is FormRowKind.Nest or FormRowKind.Section;

    /// <summary>Whether it's a name and a number in a narrow column, as a sheet's skills are.</summary>
    private static bool IsTight(FormRow row) => row is { In.IsTight: true, Kind: FormRowKind.Value };

    /// <summary>What its controls are made for: a row that has the same can be shown by this one.</summary>
    public string Signature { get; }

    public static string SignatureOf(FormView form, FormRow row, FormSpot spot) => $"{row.Kind} {row.Field.Type?.Kind} {row.Field.Type?.Type.Name} {row.Field.Type?.Words} {row.Parts.Count} {spot.IsLong} {spot.IsCell} {row.Table is not null} {row.Field.Type?.Kind == FieldKind.Text && LuaEditor.IsFor(form, row.Field)}";

    private Button Small(Texture2D icon)
    {
        var button = new Button { Icon = icon, IconAlignment = HorizontalAlignment.Center, Flat = true, FocusMode = FocusModeEnum.None, Visible = false, Size = new Vector2(ButtonWidth, FormFlow.Name), MouseFilter = MouseFilterEnum.Pass };
        AddChild(button);
        return button;
    }

    private static Label Part(FormField part)
    {
        var label = new Label { Text = part.Label.ToLowerInvariant(), Modulate = Dim, VerticalAlignment = VerticalAlignment.Center, TooltipText = About(part), MouseFilter = MouseFilterEnum.Pass };
        label.AddThemeFontSizeOverride("font_size", EditorTheme.SizeOf(FormText.Name));
        return label;
    }

    // ---- Where things go -------------------------------------------------------------------------------------------------

    /// <summary>Where a name starts in a narrow column: under those of the wider ones, but where there's no room for that.</summary>
    private static float Inset(float width) => width < 185 ? 8 : FormFlow.Bar + FormFlow.Arrow;

    /// <summary>Where a table's columns are, what each row is of first, and how wide each is.</summary>
    private IEnumerable<(TableColumn? Column, float X, float Width)> Cells(FormTable table, float width)
    {
        var there = table.Columns.Where(c => width >= c.From).ToList();
        // Under the other fields where there's room, and with room to drag by in any case, where the order's to be had.
        var x = width >= 420 ? FormFlow.Bar + FormFlow.Arrow : (float)FormFlow.Bar + (_form.IsOrdered(Row.Kind == FormRowKind.TableHead ? Row.Field.Path : Row.Field.Path.Parent!) ? 12 : 0);
        var first = Math.Max(60, width - x - (width < 420 ? 24 : 46) - there.Sum(c => c.Width));
        yield return (null, x, first - 6);
        x += first;
        foreach (var column in there)
        {
            yield return (column, x, column.Width);
            x += column.Width;
        }
    }

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    /// <summary>Shows a row as it is now, at the size it's been given.</summary>
    public void Show(FormRow row, FormSpot spot)
    {
        (Row, Spot) = (row, spot);
        var (field, width, start, body) = (row.Field, Size.X, FormFlow.StartOf(row), spot.Body);
        var mark = MarkOf();
        TooltipText = row.IsField ? About(field) : "";
        _label.Text = FormFlow.NameOf(row);
        _label.Modulate = mark is null || mark is { IsWithin: true, Kind: ChangeKind.Changed } ? !field.IsSet && row.Kind != FormRowKind.Kind ? EditorTheme.Unset : spot.IsCell || row.IsElement || IsTight(row) ? EditorTheme.Name : Colors.White
            : mark.Kind switch { ChangeKind.Added => Added, ChangeKind.Removed => Removed, _ => Changed };
        _words.Visible = false;
        if (spot.IsCell)
            ShowName(row, body);
        else
            Title(start, 0, FormFlow.Line, width - start - 6);
        switch (row.Kind)
        {
            case FormRowKind.Section:
                _label.Text = row.Text;
                _label.Modulate = row.HasProblems ? Wrong : Colors.White;
                Title(start, 4, FormFlow.Section - 8, width - start - 8);
                // What's in one that's folded up, so that it can be told without unfolding it.
                if (!row.IsOpen)
                    Words(string.Join(", ", row.Parts.Where(p => p.IsSet).Select(p => p.Type is { IsNest: false } type ? $"{p.Label.ToLowerInvariant()} {_form.Form.Words.Of(p.Value, type)}" : p.Label.ToLowerInvariant())), _end + 14, width - 8, EditorTheme.Unset, 6);
                break;
            case FormRowKind.Heading:
                _label.Text = row.Text;
                _label.Modulate = mark is null ? Colors.White : mark.Kind == ChangeKind.Added ? Added : Changed;
                Title(Inset(width), 0, FormFlow.Line, width - Inset(width) - 8);
                break;
            case FormRowKind.Hint:
                _label.Visible = false;
                Wrap(row.Text!, start, width - start - 6, Size.Y, Dim);
                break;
            case FormRowKind.TableHead:
                _label.Visible = false;
                ShowHead(row, width);
                break;
            case FormRowKind.Value when IsTight(row):
                var number = width - 24 - NumberWidth;
                Title(Inset(width), 0, FormFlow.Line, number - Inset(width) - 2);
                _editors[0].Editor.Show(field);
                Put(_editors[0].Editor.Control, new Rect2(number, 1, NumberWidth, FormFlow.Inner));
                (_end, _most, _gives) = (number + NumberWidth, width, null);
                break;
            case FormRowKind.Value:
                _editors[0].Editor.Show(field);
                Put(_editors[0].Editor.Control, new Rect2(body.X, body.Y, FormFlow.IsBeside(row) ? FormFlow.Tick : body.Width, body.Height));
                After(row, body.Right);
                break;
            case FormRowKind.Compact when row.Table is { } table:
                _label.Visible = false;
                ShowCells(row, table, width);
                (_end, _most, _gives) = (width - 46, width, null);
                break;
            case FormRowKind.Compact:
                for (var i = 0; i < _editors.Count; i++)
                    _editors[i].Editor.Show(row.Parts[i]);
                var end = 0f;
                FormFlow.Parts(row, body.Width, _form, (i, name, box) =>
                {
                    if (_editors[i].Label is { } l)
                        (l.Position, l.Size) = (new Vector2(body.X + name.X, body.Y + name.Y), new Vector2(name.Width, name.Height));
                    Put(_editors[i].Editor.Control, new Rect2(body.X + box.X, body.Y + box.Y, box.Width, box.Height));
                    end = Math.Max(end, body.X + box.Right);
                });
                After(row, end);
                break;
            case FormRowKind.Nest:
                ShowNest(row, body, width);
                break;
            case FormRowKind.Kind:
                var kind = field.Value?[field.Type!.KindField!]?.ToString() ?? "";
                Chip(0, kind.Length == 0 ? "pick one" : FieldWords.KindName(field.Type!.Type, kind), PickList.Wrapped(FieldWords.Plain(RecordSchema.Description(field.Type!.ConcreteOf(field.Value))) ?? ""),
                    new Rect2(body.X, body.Y, body.Width, body.Height), () => _form.ChangeKind(Row, this), isBox: true);
                break;
            case FormRowKind.Add:
                _label.Visible = false;
                var add = $"+ Add {FieldWords.A(NounOf(field))}";
                Chip(0, add, "", new Rect2(start - 6, 1, Math.Min(width - start, _form.WidthOf(add, FormText.Value) + 13), FormFlow.Inner), () => _form.Add(Row.Field, _chips[0], several: Row.Table is not null));
                break;
            case FormRowKind.Unset:
                _label.Text = FormFlow.NotSet;
                _label.Modulate = EditorTheme.Unset;
                Title(start, 2, 20, width - start);
                FormFlow.Names(row, width, _form, (i, box) =>
                    Chip(i, row.Parts[i].Label, About(row.Parts[i]), new Rect2(box.X, box.Y, box.Width, box.Height), () => _form.Start(Row.Parts[i], _chips[i])));
                break;
            case FormRowKind.Gone:
                _label.Modulate = Removed;
                Words($"taken out: {_form.Form.Words.Of(field.Value, field.Type!)}", _end + 8, width - ButtonWidth - 6, Dim);
                break;
            case FormRowKind.Note:
                _label.Visible = false;
                var fix = _form.FixOf(field);
                Wrap(row.Text!, body.X, body.Width, Size.Y - (fix is null ? 0 : FormFlow.Line), Wrong);
                if (fix is { } way)
                    Chip(0, way.Text, "Add it to the plugins the mod needs, so that its records can be named and changed. The mod can then only be played with it.", new Rect2(body.X - 6, Size.Y - FormFlow.Line, Math.Min(width - body.X + 6, _form.WidthOf(way.Text, FormText.Value) + 14), FormFlow.Inner), () => _form.FixOf(Row.Field)?.Do());
                break;
        }
        if (_openingKey = row is { Kind: FormRowKind.Value, In.IsTight: not true } && _form.KeyOf(field) is not null)
            _label.Modulate = mark is null ? LinkColour : _label.Modulate;
        ShowButtons(mark);
        QueueRedraw();
    }

    /// <summary>A field's name over its box, or beside its tick, with what its numbers are where it has three.</summary>
    private void ShowName(FormRow row, FormPlace body)
    {
        if (FormFlow.IsBeside(row))
        {
            Title(body.X + FormFlow.Tick, 0, FormFlow.Inner, Size.X - body.X - FormFlow.Tick);
            return;
        }
        Title(body.X, 0, FormFlow.Name, Size.X - body.X);
        if (row is not { Kind: FormRowKind.Value, Field.Type: { Kind: FieldKind.Vector, Count: 3 } })
            return;
        var most = _most;
        Words("x, y, z", _end + 7, most, EditorTheme.Unset, 0, FormFlow.Name);
        (_most, _gives) = (most, _label);
    }

    /// <summary>Puts the name at a place, as wide as it is and no wider than there's room for. The buttons come after it.</summary>
    private void Title(float x, float y, float height, float room)
    {
        var wide = Math.Min(MathF.Ceiling(LabelSize == EditorTheme.TitleSize ? _label.GetThemeFont("font").GetStringSize(_label.Text, HorizontalAlignment.Left, -1, LabelSize).X
            : _form.WidthOf(_label.Text, LabelSize == EditorTheme.FontSize ? FormText.Value : LabelSize == EditorTheme.SizeOf(FormText.Name) ? FormText.Name : FormText.Help)) + 1, Math.Max(20, room));
        (_label.Position, _label.Size) = (new Vector2(x, y), new Vector2(wide, height));
        (_end, _most, _gives) = (x + wide, x + room, _label);
    }

    /// <summary>For an element, whose box is beside its place in the list, the buttons come after the box. Any other's come after its name.</summary>
    private void After(FormRow row, float end)
    {
        if (!Spot.IsCell && row.Table is null)
            (_end, _most, _gives) = (end, Math.Max(Size.X, end + 3 * ButtonWidth), null);
    }

    // Whether its name is a record's, which a click on it opens.
    private bool _openingKey;

    /// <summary>What the mod makes of what it's about: for a section, of anything in it.</summary>
    private FormMark? MarkOf() => Row.Kind switch
    {
        FormRowKind.Note or FormRowKind.Add or FormRowKind.Unset or FormRowKind.Kind or FormRowKind.TableHead or FormRowKind.Hint => null,
        FormRowKind.Heading when Row.Field.Path.IsRoot => null,
        FormRowKind.Section => Row.Parts.Any(p => _form.Form.Mark(p.Path) is not null) ? new FormMark(ChangeKind.Changed, null, IsWithin: true) : null,
        _ => _form.Form.Mark(Row.Field.Path),
    };

    private readonly List<Label> _cells = [];

    private Label Cell(int at)
    {
        while (_cells.Count <= at)
        {
            var made = new Label { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, ClipText = true, MouseFilter = MouseFilterEnum.Pass };
            _cells.Add(made);
            AddChild(made);
        }
        return _cells[at];
    }

    private void ShowHead(FormRow row, float width)
    {
        var n = 0;
        foreach (var (column, x, wide) in Cells(row.Table!, width))
        {
            var cell = Cell(n++);
            (cell.Text, cell.TooltipText) = (column?.Title ?? FieldWords.Label(FieldType.PropertiesOf(row.Field.Type!.Element!.Type).First().Name), column?.Tooltip ?? "");
            (cell.Visible, cell.Position, cell.Size, cell.Modulate) = (true, new Vector2(x, 0), new Vector2(wide - (column is null ? 0 : 8), Size.Y), Dim);
            if (column is null or { Field: not null })
                (cell.HorizontalAlignment, cell.Position) = (HorizontalAlignment.Left, new Vector2(x + (column is null ? 6 : 10), 0));
        }
        for (; n < _cells.Count; n++)
            _cells[n].Visible = false;
        // A long one is added to from its top as well, as its end may be out of sight.
        var isLong = _form.CanChange && (row.Field.Value as System.Text.Json.Nodes.JsonArray)?.Count > 10;
        if (isLong || _chips.Count > 0)
        {
            var add = $"+ Add {FieldWords.A(NounOf(row.Field))}";
            Chip(0, add, "", new Rect2(64, 0, _form.WidthOf(add, FormText.Value) + 13, Size.Y), () => _form.Add(Row.Field, _chips[0], several: true));
            _chips[0].Visible = isLong;
        }
    }

    private void ShowCells(FormRow row, FormTable table, float width)
    {
        for (var i = 0; i < _editors.Count; i++)
            _editors[i].Editor.Show(row.Parts[i]);
        var n = 0;
        foreach (var (column, x, wide) in Cells(table, width))
        {
            if (column is null)
            {
                Put(_editors[0].Editor.Control, new Rect2(x, 1, wide, FormFlow.Inner));
                continue;
            }
            if (column.Field is { } name && row.Parts.ToList().FindIndex(p => p.Name == name) is >= 0 and var part)
            {
                Put(_editors[part].Editor.Control, new Rect2(x + 4, 1, wide - 8, FormFlow.Inner));
                continue;
            }
            var (cell, fact) = (Cell(n++), _form.Facts?.Invoke(row.Field, column.Title) ?? ("", null));
            (cell.Text, cell.TooltipText, cell.Visible) = (fact.Text, fact.Tooltip ?? "", true);
            (cell.Position, cell.Size) = (new Vector2(x, 0), new Vector2(wide - 8, FormFlow.Line));
        }
        for (; n < _cells.Count; n++)
            _cells[n].Visible = false;
    }

    private static void Put(Control control, Rect2 box)
    {
        (control.Position, control.Size) = (box.Position, box.Size);
    }

    /// <summary>Says something on one line from a place, up to another, with the buttons after it.</summary>
    private void Words(string text, float x, float most, Color colour, float y = 0, float height = FormFlow.Line)
    {
        text = text.Replace('\n', ' ');
        var wide = Math.Clamp(MathF.Ceiling(_form.WidthOf(text, Row.IsElement ? FormText.Value : FormText.Help)) + 1, 0, Math.Max(0, most - x));
        (_words.Visible, _words.Text, _words.Position, _words.Size, _words.Modulate) = (true, text, new Vector2(x, y), new Vector2(wide, height), colour);
        (_end, _most, _gives) = (x + wide, most, _words);
    }

    private void Wrap(string text, float x, float width, float height, Color colour)
    {
        (_words.AutowrapMode, _words.ClipText, _words.VerticalAlignment) = (TextServer.AutowrapMode.WordSmart, false, VerticalAlignment.Top);
        (_words.Visible, _words.Text, _words.Position, _words.Size, _words.Modulate) = (true, text, new Vector2(x, 1), new Vector2(Math.Max(0, width), height), colour);
    }

    private void ShowNest(FormRow row, FormPlace body, float width)
    {
        var (field, type) = (row.Field, row.Field.Type!);
        var count = field.Value switch { System.Text.Json.Nodes.JsonArray a => a.Count, System.Text.Json.Nodes.JsonObject o when type.Kind == FieldKind.Map => o.Count, _ => -1 };
        if (!field.IsSet)
        {
            // A field among the others, until there's something in it to fold out.
            if (_form.CanChange)
                Chip(0, type.Kind == FieldKind.Object ? "+ Make one" : "+ Add", "", new Rect2(body.X - 6, body.Y, Math.Min(body.Width + 6, 96), body.Height), () => _form.Start(Row.Field, _chips[0]));
            else
                Words("none", body.X, width, EditorTheme.Unset, body.Y, body.Height);
            return;
        }
        // An element is what it says, so the words are as bright as a value.
        var x = _end + 8;
        if (row.IsOpen && type.Kind != FieldKind.Object)
            Words($"{count:N0}", x, width - 6, Dim);
        else if (!row.IsOpen || row.IsElement)
            Words(count >= 0 ? $"{count:N0}: {_form.Form.Words.Of(field.Value, type)}" : _form.Form.Words.Of(field.Value, type), x, width - 6, row.IsElement ? new Color(1, 1, 1, 0.88f) : Dim);
    }

    private void Chip(int at, string text, string tooltip, Rect2 box, Action pressed, bool isBox = false)
    {
        while (_chips.Count <= at)
        {
            var i = _chips.Count;
            var made = new Button { Flat = !isBox, FocusMode = isBox ? FocusModeEnum.All : FocusModeEnum.None, ClipText = true, Alignment = HorizontalAlignment.Left, MouseDefaultCursorShape = isBox ? CursorShape.Arrow : CursorShape.PointingHand };
            if (!isBox)
            {
                made.AddThemeColorOverride("font_color", new Color(0.62f, 0.76f, 0.95f, 0.85f));
                made.AddThemeColorOverride("font_hover_color", new Color(0.8f, 0.9f, 1));
            }
            else
            {
                (made.Icon, made.IconAlignment) = (Icons.Down, HorizontalAlignment.Right);
            }
            if (Row.Kind == FormRowKind.Unset)
                made.AddThemeFontSizeOverride("font_size", EditorTheme.SizeOf(FormText.Help));
            made.Pressed += () => _chipActions[i]();
            _chips.Add(made);
            AddChild(made);
        }
        var chip = _chips[at];
        (chip.Text, chip.TooltipText) = (text, tooltip);
        chip.Disabled = !_form.CanChange;
        Put(chip, box);
        _chipActions[at] = pressed;
    }

    private readonly Dictionary<int, Action> _chipActions = [];

    /// <summary>What one more of a list's elements, or a map's values, is called.</summary>
    private string NounOf(FormField field)
    {
        var type = field.Type!;
        if (type.Kind == FieldKind.Map)
            return type.Key!.Targets is { } keys ? FieldWords.Names(keys) : "entry";
        var element = type.Element!;
        if (element.Targets is { } targets)
            return FieldWords.Names(targets);
        if (element.Type == typeof(HBHT.Plugins.Records.ScriptOp))
            return (element.Place & HBHT.Plugins.Records.OpUse.Condition) != 0 ? "condition" : "step";
        if (FormEdits.AsksFirst(element) is { Targets: { } first })
            return FieldWords.Names(first);
        var name = FieldWords.Label(field.Name).ToLowerInvariant();
        return name.EndsWith("ies", StringComparison.Ordinal) ? name[..^3] + "y" : name.EndsWith('s') ? name[..^1] : name + " element";
    }

    /// <summary>What a field is for, and what it's called in the JSON.</summary>
    private static string About(FormField field) => field.Name.Length == 0 ? "" : $"{field.Label}\n{(field.Description is { } about ? PickList.Wrapped(about) + "\n" : "")}JSON: {field.Path}";

    public override string _GetTooltip(Vector2 atPosition)
    {
        if (TooltipText.Length == 0)
            return "";
        var text = TooltipText;
        var (form, path) = (_form.Form, Row.Field.Path);
        if (form.Mark(path) is { IsWithin: false } mark)
            text += mark.Kind == ChangeKind.Added ? "\nThe mod adds this." : $"\nThe mod changes this. Without it: {PickList.Wrapped(form.Words.Of(mark.Beneath, Row.Field.Type!))}";
        var setters = form.Session.Plugins.Setters(form.Record, path.Text);
        return setters.Count == 0 ? text : $"{text}\nSet by {string.Join(", then ", setters)}";
    }

    // ---- Buttons ---------------------------------------------------------------------------------------------------------

    private void ShowButtons(FormMark? mark)
    {
        var can = _form.CanChange && (Row.IsField || Row.Kind is FormRowKind.Gone or FormRowKind.Heading or FormRowKind.Section);
        var lit = _hovered || HasFocus() || _editors.Any(e => Holds(e.Editor.Control));
        _back.Visible = can && Row.Kind != FormRowKind.Section && mark is { } m && (!m.IsWithin || Row.Kind is FormRowKind.Nest or FormRowKind.Heading && Row.Field.Path.At is null) && !(m.IsWithin && !lit);
        _back.TooltipText = Row.Kind == FormRowKind.Gone ? "Put it back" : mark?.Kind == ChangeKind.Added ? "Take it out again" : mark is { IsWithin: true } ? "Set everything in it back to what it is without the mod"
            : $"Set it back to what it is without the mod: {PickList.Wrapped(Row.Field.Type is { } type ? _form.Form.Words.Of(mark?.Beneath, type) : "")}";
        var isElement = Row.Field.Path.Parent is { } holder && _form.Form.At(holder)?.Type?.Kind is FieldKind.List or FieldKind.Map;
        _remove.Visible = can && lit && Row.IsField && !IsTight(Row) && _form.CanRemove(Row.Field) && mark is not { Kind: ChangeKind.Added, IsWithin: false } && (Row.In is null || isElement);
        _remove.TooltipText = Row.Field.Path.Parent is { } parent && _form.Form.At(parent)?.Type?.Kind is FieldKind.List or FieldKind.Map ? "Take it out (Delete)" : "Clear it";
        // A table's row has room for two, and it's the menu that gives way, as a right-click has it too.
        _more.Visible = can && lit && Row.Kind != FormRowKind.Gone && !IsTight(Row) && !(Row.Table is not null && _back.Visible && _remove.Visible) && !(Row.Kind is FormRowKind.Section or FormRowKind.Heading && Row.Field.Path.IsRoot);
        _more.TooltipText = "What else can be done with it";
        ShowGrip(lit);
        var there = new[] { _back, _remove, _more }.Where(b => b.Visible).ToList();
        // What they follow is cut short where there'd be no room for them.
        var x = Math.Min(_end + 3, Math.Max(_most - there.Count * ButtonWidth, 0));
        if (_gives is not null)
            _gives.Size = new Vector2(Math.Max(0, (there.Count == 0 ? _end : Math.Min(_end, x)) - _gives.Position.X), _gives.Size.Y);
        foreach (var button in there)
        {
            (button.Position, button.Size) = (new Vector2(x, Row.Kind == FormRowKind.Section ? 5 : Spot.IsCell && !FormFlow.IsBeside(Row) ? 0 : 1), new Vector2(ButtonWidth, Spot.IsCell && !FormFlow.IsBeside(Row) ? FormFlow.Name : FormFlow.Inner));
            x += ButtonWidth;
        }
    }

    private void ShowGrip(bool lit)
    {
        // It stays while it's dragged, wherever the mouse is, as Godot tells one that's hidden nothing more of it.
        var there = (lit || _form.IsDragged(Row.Field.Path)) && Row.IsField && Row.Field.Path.Parent is { } list && _form.IsOrdered(list);
        if (!there && _grip is null)
            return;
        if (_grip is null)
        {
            _grip = new TextureRect
            {
                Texture = Icons.Grip, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.Vsize,
                TooltipText = "Drag it to another place in the list (Alt+Up and Alt+Down)", Size = new Vector2(13, FormFlow.Inner),
            };
            _grip.GuiInput += e =>
            {
                if (e is InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag)
                    _form.Drag(Row.Field.Path, drag.GlobalPosition.Y);
                else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
                    _form.Drop(true);
                else if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
                    _form.Take(Row.Field.Path);
                else
                    return;
                _grip.AcceptEvent();
            };
            AddChild(_grip);
        }
        _grip.Visible = there;
        // In the space that the level above is indented by, beside the arrow of one that folds.
        _grip.Position = new Vector2(Math.Max(FormFlow.Bar - 1, FormFlow.StartOf(Row) - FormFlow.Arrow - FormFlow.Indent + (Row.Kind == FormRowKind.Nest ? 1 : 10)), 1);
    }

    private static bool Holds(Control control) => control.HasFocus() || control.GetChildren().OfType<Control>().Any(c => c.HasFocus());

    /// <summary>Whether the mouse is over it, or anything in it, which the form watches for.</summary>
    public void Hover(bool on)
    {
        if (_hovered == on)
            return;
        _hovered = on;
        Light();
    }

    /// <summary>Brings the buttons up, or puts them away, as the mouse or the keys come to the row or leave it.</summary>
    internal void Light()
    {
        ShowButtons(MarkOf());
        QueueRedraw();
    }

    // ---- The keys --------------------------------------------------------------------------------------------------------

    /// <summary>The controls that take the focus, in order.</summary>
    public IReadOnlyList<Control> Stops => [.. Folds ? [this] : Row.Kind is FormRowKind.Kind ? _chips : _editors.Select(e => StopOf(e.Editor)).Where(c => c.FocusMode == FocusModeEnum.All)];

    /// <summary>What takes the focus for one of the fields in the row, or null for a field that isn't one of several.</summary>
    public Control? StopFor(FieldPath path) => Row.Kind == FormRowKind.Compact && Row.Parts.ToList().FindIndex(p => p.Path.Equals(path)) is >= 0 and var at && StopOf(_editors[at].Editor) is { FocusMode: FocusModeEnum.All } stop ? stop : null;

    private static Control StopOf(FieldEditor editor) => editor switch { LinkEditor link => link.Name, BoundLinkEditor bound => bound.Stop, LuaEditor lua => lua.Name, ColourEditor colour => colour.Text.Control, ShareEditor share => share.Text.Control, _ => editor.Control };

    /// <summary>The editor with the focus, or the first.</summary>
    public FieldEditor? Editor => _editors.FirstOrDefault(e => Holds(e.Editor.Control)).Editor ?? _editors.FirstOrDefault().Editor;

    /// <summary>The links in it, for a record that's dropped.</summary>
    public IEnumerable<RecordButton> Links => _editors.Select(e => e.Editor is BoundLinkEditor bound ? bound.Link : e.Editor as LinkEditor).OfType<LinkEditor>().Where(l => l.Control.Visible).Select(l => l.Name);

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when Row.IsField || Row.Kind is FormRowKind.Section or FormRowKind.Heading && !Row.Field.Path.IsRoot:
                _form.ShowMenu(Row, null);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click when _openingKey && _label.GetRect().HasPoint(click.Position):
                _form.Open(_form.KeyOf(Row.Field)!.Value);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click when Folds && Row.Field.IsSet && !IsOnButton(click.Position):
                GrabFocus();
                _form.Fold(Row, !Row.IsOpen);
                break;
            // A tick's name is as good as its box to press.
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click when Row.Kind == FormRowKind.Value && Editor is TickEditor tick && _label.GetRect().HasPoint(click.Position):
                tick.Turn();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when Stops.Count > 0:
                Stops[0].GrabFocus();
                break;
            case InputEventKey { Pressed: true } key when Folds && _form.NestKey(key, Row, this):
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    /// <summary>Whether a press is on one of its own buttons, which let it through so that the mouse is still over the row: it's the button's, and doesn't fold the row as well.</summary>
    private bool IsOnButton(Vector2 at) => new[] { _back, _remove, _more }.Any(b => b.Visible && b.GetRect().HasPoint(at));

    private float _flash;

    /// <summary>Lights it for a moment, as it's been gone to from elsewhere.</summary>
    public void Flash()
    {
        var fading = CreateTween();
        fading.TweenMethod(Callable.From<float>(lit =>
        {
            _flash = lit;
            QueueRedraw();
        }), 1f, 0f, 1.2);
    }

    public override void _Draw()
    {
        if (Row.Kind == FormRowKind.Section)
            DrawLine(new Vector2(FormFlow.Bar, FormFlow.Section - 5), new Vector2(Size.X, FormFlow.Section - 5), new Color(1, 1, 1, 0.13f));
        if (Row.Kind == FormRowKind.Heading)
            DrawLine(new Vector2(Inset(Size.X), FormFlow.Line - 2), new Vector2(Size.X - 8, FormFlow.Line - 2), new Color(1, 1, 1, 0.07f));
        if (_hovered && (Row.IsField || Row.Kind is FormRowKind.Gone or FormRowKind.Add or FormRowKind.Kind or FormRowKind.Section))
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.035f));
        if (_flash > 0)
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.55f, 0.75f, 1, 0.3f * _flash));
        if (HasFocus())
            DrawRect(new Rect2(Vector2.One, Size - new Vector2(2, 2)), new Color(0.55f, 0.75f, 1, 0.8f), filled: false);
        if (MarkOf() is { } mark)
        {
            var colour = mark.Kind switch { ChangeKind.Added => Added, ChangeKind.Removed => Removed, _ => Changed };
            // By what it's of, however far in that is.
            DrawRect(new Rect2(Spot.IsCell ? 0 : Row.Depth * FormFlow.Indent, 2, FormFlow.Bar - 1, Size.Y - (Row.Kind == FormRowKind.Section ? 8 : 4)), mark.IsWithin ? new Color(colour, 0.35f) : colour);
        }
        if (!Folds || !Row.Field.IsSet)
            return;
        var c = new Vector2(FormFlow.StartOf(Row) - FormFlow.Arrow + 6, Row.Kind == FormRowKind.Section ? FormFlow.Section / 2f : FormFlow.Line / 2f);
        var shape = Row.IsOpen ? new[] { c + new Vector2(-4, -2.5f), c + new Vector2(4, -2.5f), c + new Vector2(0, 3) } : [c + new Vector2(-2.5f, -4), c + new Vector2(3, 0), c + new Vector2(-2.5f, 4)];
        DrawColoredPolygon(shape, Row.HasProblems ? Wrong : Dim);
    }
}
