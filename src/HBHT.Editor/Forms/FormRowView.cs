using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// One row of a form drawn (<see cref="FormRow"/>): what the field's called, what it's changed by, and what else can be done to it, which comes up as the mouse is over it. <see cref="FormView"/> makes
/// one for each row in sight and puts it where it goes.
/// </summary>
public partial class FormRowView : Control
{
    /// <summary>How tall a row of one line is, and the control in it.</summary>
    public const int Line = 27, Inner = 25;

    // The bar that says what the mod changes, the arrow that folds, how far each level goes in, and what the buttons at the end take.
    private const int Bar = 4, Arrow = 16, Indent = 14, Buttons = 70, Gap = 6;

    private static readonly Color Dim = new(1, 1, 1, 0.55f), Faint = new(1, 1, 1, 0.35f);
    public static readonly Color Added = new(0.6f, 0.86f, 0.6f), Changed = new(0.95f, 0.85f, 0.6f), Removed = new(0.95f, 0.62f, 0.58f), Wrong = new(1, 0.6f, 0.45f);

    private readonly FormView _form;
    private readonly Label _label = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
    // What a folded nest comes to, what a note says, or the count of a list that's open.
    private readonly Label _words = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<(FieldEditor Editor, Label? Label)> _editors = [];
    private readonly List<Button> _chips = [];
    private readonly Button _back, _remove, _more;
    private bool _hovered;

    public FormRowView(FormView form, FormRow row)
    {
        (_form, Row) = (form, row);
        Signature = SignatureOf(form, row);
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        FocusMode = row.Kind == FormRowKind.Nest ? FocusModeEnum.All : FocusModeEnum.None;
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
                _editors.Add((FieldEditor.For(form, row.Field, IsLong(form, row)), null));
                break;
            case FormRowKind.Compact:
                foreach (var part in row.Parts)
                    _editors.Add((FieldEditor.For(form, part, false), Part(part, part == row.Parts[0])));
                break;
        }
        foreach (var (editor, label) in _editors)
        {
            if (label is not null)
                AddChild(label);
            AddChild(editor.Control);
            var stop = StopOf(editor);
            stop.FocusEntered += Light;
            stop.FocusExited += Light;
        }
        FocusEntered += Light;
        FocusExited += Light;
    }

    public FormRow Row { get; private set; }

    /// <summary>What its controls are made for: a row that has the same can be shown by this one.</summary>
    public string Signature { get; }

    public static string SignatureOf(FormView form, FormRow row) => $"{row.Kind} {row.Field.Type?.Kind} {row.Field.Type?.Type.Name} {row.Field.Type?.Words} {row.Parts.Count} {row.Kind == FormRowKind.Value && IsLong(form, row)}";

    private Button Small(Texture2D icon)
    {
        var button = new Button { Icon = icon, IconAlignment = HorizontalAlignment.Center, Flat = true, FocusMode = FocusModeEnum.None, Visible = false, Size = new Vector2(20, Inner), MouseFilter = MouseFilterEnum.Pass };
        AddChild(button);
        return button;
    }

    /// <summary>A part's own label in a compact row, but for a link that comes first, which says what the rest are of.</summary>
    private static Label? Part(FormField part, bool isFirst) => isFirst && part.Type!.Kind is FieldKind.Link or FieldKind.Choice ? null
        : new Label { Text = part.Label.ToLowerInvariant(), Modulate = Dim, VerticalAlignment = VerticalAlignment.Center, TooltipText = About(part), MouseFilter = MouseFilterEnum.Pass };

    // ---- Where things go -------------------------------------------------------------------------------------------------

    private static float Start(FormRow row) => Bar + row.Depth * Indent;

    /// <summary>Where a row's value starts, the same down a form but for what's far in.</summary>
    private static float ValueAt(FormRow row, float width) => Mathf.Clamp(width * 0.32f, 116, 230) + Math.Max(0, row.Depth - 1) * Indent;

    private static bool IsLong(FormView form, FormRow row)
    {
        if (row.Field.Type is not { Kind: FieldKind.Text, Words: null })
            return false;
        var text = form.TypedAt(row.Field.Path) ?? FieldText.Of(row.Field.Value, row.Field.Type);
        return row.Field.Name is "text" or "description" || text.Contains('\n') || form.TextSize(text, -1).X > form.RowWidth - ValueAt(row, form.RowWidth) - Buttons - 24;
    }

    /// <summary>How tall a row is at a width.</summary>
    public static float HeightOf(FormView form, FormRow row, float width)
    {
        switch (row.Kind)
        {
            case FormRowKind.Value when IsLong(form, row):
                var text = form.TypedAt(row.Field.Path) ?? FieldText.Of(row.Field.Value, row.Field.Type!);
                return Math.Max(Line, form.TextSize(text + " ", Math.Max(60, Math.Min(900, width - ValueAt(row, width) - Buttons) - 17)).Y + 7);
            case FormRowKind.Note:
                return form.TextSize(row.Text!, Math.Max(60, width - ValueAt(row, width) - 14)).Y + 6;
            case FormRowKind.Compact:
                return Lines(form, row, width, null) * Line;
            case FormRowKind.Unset:
                return Flow(form, row, width, null) + 6;
            default:
                return Line;
        }
    }

    /// <summary>Puts a compact row's parts in lines, and returns how many it takes.</summary>
    private static int Lines(FormView form, FormRow row, float width, Action<int, Rect2, Rect2>? place)
    {
        var (start, end) = (ValueAt(row, width), width - Buttons);
        var (x, line, first) = (start, 0, 0);
        var parts = row.Parts.Select((p, i) =>
        {
            var kind = p.Type!.Kind;
            var label = i == 0 && kind is FieldKind.Link or FieldKind.Choice ? 0 : form.TextSize(p.Label.ToLowerInvariant(), -1).X + 5;
            return (Label: label, Least: kind switch { FieldKind.Link => 130f, FieldKind.Choice => 100f, FieldKind.Switch => 26f, _ => 54f }, Most: kind switch { FieldKind.Link => 300f, FieldKind.Choice => 160f, FieldKind.Switch => 26f, _ => 76f });
        }).ToList();
        for (var i = 0; i <= parts.Count; i++)
        {
            if (i < parts.Count && (i == first || x + parts[i].Label + parts[i].Least <= end))
            {
                x += parts[i].Label + parts[i].Least + 10;
                continue;
            }
            // What's left of the line goes to those with a use for it.
            var (spare, at) = (Math.Max(0, end - x + 10), start);
            for (var j = first; j < i; j++)
            {
                var wide = Math.Min(parts[j].Most, parts[j].Least + spare);
                if (j == first && i == first + 1)
                    wide = Math.Min(wide, Math.Max(26, end - start - parts[j].Label));
                spare -= wide - parts[j].Least;
                place?.Invoke(j, new Rect2(at, line * Line + 1, parts[j].Label, Inner), new Rect2(at + parts[j].Label, line * Line + 1, wide, Inner));
                at += parts[j].Label + wide + 10;
            }
            if (i == parts.Count)
                break;
            (first, x) = (i, start);
            line++;
            i--;
        }
        return line + 1;
    }

    /// <summary>Puts the names of the fields that aren't set in lines, and returns how tall they are.</summary>
    private static float Flow(FormView form, FormRow row, float width, Action<int, Rect2>? place)
    {
        const int height = 20;
        var (start, x, y) = (Start(row) + Arrow, Start(row) + Arrow + form.TextSize("Not set:", -1).X + 8, 2f);
        for (var i = 0; i < row.Parts.Count; i++)
        {
            var wide = form.TextSize(row.Parts[i].Label, -1).X + 12;
            if (x + wide > width - 6 && x > start)
                (x, y) = (start, y + height);
            place?.Invoke(i, new Rect2(x, y, wide, height));
            x += wide;
        }
        return y + height;
    }

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    /// <summary>Shows a row as it is now, at the size it's been given.</summary>
    public void Show(FormRow row)
    {
        Row = row;
        var (field, width) = (row.Field, Size.X);
        var (start, value) = (Start(row) + Arrow, ValueAt(row, width));
        var mark = row.Kind is FormRowKind.Note or FormRowKind.Add or FormRowKind.Unset or FormRowKind.Kind ? null : _form.Form.Mark(field.Path);
        TooltipText = row.Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest ? About(field) : "";
        _label.Text = field.Path.At is { } at ? $"{at + 1}." : field.Label;
        _label.Modulate = mark is null ? field.IsSet || row.Kind == FormRowKind.Kind ? Colors.White : Dim : mark.Kind switch { ChangeKind.Added => Added, ChangeKind.Removed => Removed, _ => mark.IsWithin ? Colors.White : Changed };
        _label.Position = new Vector2(start, 0);
        _label.Size = new Vector2(Math.Max(20, value - start - Gap), Line);
        _words.Visible = false;
        switch (row.Kind)
        {
            case FormRowKind.Value:
                _editors[0].Editor.Show(field);
                var (least, most) = _editors[0].Editor.Width;
                Put(_editors[0].Editor.Control, new Rect2(value, 1, Mathf.Clamp(width - value - Buttons, least, most), Size.Y - 2));
                break;
            case FormRowKind.Compact:
                for (var i = 0; i < _editors.Count; i++)
                    _editors[i].Editor.Show(row.Parts[i]);
                Lines(_form, row, width, (i, label, box) =>
                {
                    if (_editors[i].Label is { } l)
                        (l.Position, l.Size) = (label.Position, label.Size);
                    Put(_editors[i].Editor.Control, box);
                });
                break;
            case FormRowKind.Nest:
                ShowNest(row, start, value, width);
                break;
            case FormRowKind.Kind:
                _label.Text = "Kind";
                var kind = field.Value?[field.Type!.KindField!]?.ToString() ?? "";
                Chip(0, kind.Length == 0 ? "pick one" : FieldWords.KindName(field.Type!.Type, kind), PickList.Wrapped(FieldWords.Plain(RecordSchema.Description(field.Type!.ConcreteOf(field.Value))) ?? ""),
                    new Rect2(value, 1, Math.Min(300, width - value - Buttons), Inner), () => _form.ChangeKind(Row, this), isBox: true);
                break;
            case FormRowKind.Add:
                _label.Visible = false;
                Chip(0, $"+ Add {FieldWords.A(NounOf(field))}", "", new Rect2(start - 4, 1, Math.Min(width - start, _form.TextSize($"+ Add {FieldWords.A(NounOf(field))}", -1).X + 12), Inner), () => _form.Add(Row.Field, _chips[0]));
                break;
            case FormRowKind.Unset:
                _label.Text = "Not set:";
                _label.Modulate = Faint;
                _label.Size = new Vector2(width, 22);
                Flow(_form, row, width, (i, box) => Chip(i, row.Parts[i].Label, About(row.Parts[i]), box, () => _form.Start(Row.Parts[i], _chips[i])));
                break;
            case FormRowKind.Gone:
                _label.Modulate = Removed;
                Words($"taken out: {_form.Form.Words.Of(field.Value, field.Type!)}", value, width - value - Buttons, Dim);
                break;
            case FormRowKind.Note:
                _label.Visible = false;
                _words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                _words.ClipText = false;
                Words(row.Text!, value, width - value - 8, Wrong);
                _words.Size = new Vector2(width - value - 8, Size.Y);
                _words.VerticalAlignment = VerticalAlignment.Top;
                break;
        }
        ShowButtons(mark);
        QueueRedraw();
    }

    private static void Put(Control control, Rect2 box)
    {
        (control.Position, control.Size) = (box.Position, box.Size);
    }

    private void Words(string text, float x, float width, Color colour)
    {
        (_words.Visible, _words.Text, _words.Position, _words.Size, _words.Modulate) = (true, text, new Vector2(x, 0), new Vector2(Math.Max(0, width), Line), colour);
    }

    private void ShowNest(FormRow row, float start, float value, float width)
    {
        var (field, type) = (row.Field, row.Field.Type!);
        var isElement = _form.Form.At(field.Path.Parent ?? field.Path)?.Type?.Kind == FieldKind.List;
        var count = field.Value switch { System.Text.Json.Nodes.JsonArray a => a.Count, System.Text.Json.Nodes.JsonObject o when type.Kind == FieldKind.Map => o.Count, _ => -1 };
        if (!field.IsSet)
        {
            Words("none", value, 60, Faint);
            if (_form.CanChange)
                Chip(0, type.Kind == FieldKind.Object ? "+ Make one" : "+ Add", "", new Rect2(value + 44, 1, 96, Inner), () => _form.Start(Row.Field, _chips[0]));
            return;
        }
        // An element is what it says, so the words have the row.
        var x = isElement ? start + Math.Min(_form.TextSize(_label.Text, -1).X + 8, 190) : value;
        _label.Size = new Vector2(x - start - Gap, Line);
        if (row.IsOpen && type.Kind != FieldKind.Object)
            Words($"{count:N0}", x, width - x - Buttons, Dim);
        else if (!row.IsOpen || isElement)
            Words(count >= 0 ? $"{count:N0}: {_form.Form.Words.Of(field.Value, type)}" : _form.Form.Words.Of(field.Value, type), x, width - x - Buttons, isElement ? new Color(1, 1, 1, 0.85f) : Dim);
        _words.Text = _words.Text.Replace('\n', ' ');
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
        var can = _form.CanChange && Row.Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest or FormRowKind.Gone;
        var lit = _hovered || HasFocus() || _editors.Any(e => Holds(e.Editor.Control));
        _back.Visible = can && _form.Form.Mark(Row.Field.Path) is { } m && (!m.IsWithin || Row.Kind == FormRowKind.Nest && Row.Field.Path.At is null) && !(m.IsWithin && !lit);
        _back.TooltipText = Row.Kind == FormRowKind.Gone ? "Put it back" : mark?.Kind == ChangeKind.Added ? "Take it out again" : mark is { IsWithin: true } ? "Set everything in it back to what it is without the mod"
            : $"Set it back to what it is without the mod: {PickList.Wrapped(Row.Field.Type is { } type ? _form.Form.Words.Of(mark?.Beneath, type) : "")}";
        _remove.Visible = can && lit && Row.Kind != FormRowKind.Gone && _form.CanRemove(Row.Field) && mark is not { Kind: ChangeKind.Added, IsWithin: false };
        _remove.TooltipText = Row.Field.Path.Parent is { } parent && _form.Form.At(parent)?.Type?.Kind is FieldKind.List or FieldKind.Map ? "Take it out (Delete)" : "Clear it";
        _more.Visible = can && lit && Row.Kind != FormRowKind.Gone;
        _more.TooltipText = "What else can be done with it";
        var x = Size.X - 22;
        foreach (var button in new[] { _more, _remove, _back })
        {
            button.Position = new Vector2(x, 1);
            x -= 22;
        }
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
    private void Light()
    {
        ShowButtons(Row.Kind is FormRowKind.Note or FormRowKind.Add or FormRowKind.Unset or FormRowKind.Kind ? null : _form.Form.Mark(Row.Field.Path));
        QueueRedraw();
    }

    // ---- The keys --------------------------------------------------------------------------------------------------------

    /// <summary>The controls that take the focus, in order.</summary>
    public IReadOnlyList<Control> Stops => [.. Row.Kind == FormRowKind.Nest ? [this] : Row.Kind is FormRowKind.Kind ? _chips : _editors.Select(e => StopOf(e.Editor)).Where(c => c.FocusMode == FocusModeEnum.All)];

    private static Control StopOf(FieldEditor editor) => editor switch { LinkEditor link => link.Name, ColourEditor colour => colour.Text.Control, _ => editor.Control };

    /// <summary>The editor with the focus, or the first.</summary>
    public FieldEditor? Editor => _editors.FirstOrDefault(e => Holds(e.Editor.Control)).Editor ?? _editors.FirstOrDefault().Editor;

    /// <summary>The links in it, for a record that's dropped.</summary>
    public IEnumerable<RecordButton> Links => _editors.Select(e => e.Editor).OfType<LinkEditor>().Select(l => l.Name);

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } when Row.Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest:
                _form.ShowMenu(Row, null);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when Row.Kind == FormRowKind.Nest && Row.Field.IsSet:
                GrabFocus();
                _form.Fold(Row, !Row.IsOpen);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } when Stops.Count > 0:
                Stops[0].GrabFocus();
                break;
            case InputEventKey { Pressed: true } key when Row.Kind == FormRowKind.Nest && _form.NestKey(key, Row, this):
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    public override void _Draw()
    {
        if (_hovered && Row.Kind is not FormRowKind.Note and not FormRowKind.Unset)
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(1, 1, 1, 0.035f));
        if (HasFocus())
            DrawRect(new Rect2(Vector2.One, Size - new Vector2(2, 2)), new Color(0.55f, 0.75f, 1, 0.8f), filled: false);
        if (Row.Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Nest or FormRowKind.Gone && _form.Form.Mark(Row.Field.Path) is { } mark)
        {
            var colour = mark.Kind switch { ChangeKind.Added => Added, ChangeKind.Removed => Removed, _ => Changed };
            DrawRect(new Rect2(0, 2, Bar - 1, Size.Y - 4), mark.IsWithin ? new Color(colour, 0.35f) : colour);
        }
        for (var d = 0; d < Row.Depth; d++)
            DrawLine(new Vector2(Bar + d * Indent + 5.5f, 0), new Vector2(Bar + d * Indent + 5.5f, Size.Y), new Color(1, 1, 1, 0.06f));
        if (Row.Kind != FormRowKind.Nest || !Row.Field.IsSet)
            return;
        var c = new Vector2(Start(Row) + 6, Line / 2f);
        var shape = Row.IsOpen ? new[] { c + new Vector2(-4, -2.5f), c + new Vector2(4, -2.5f), c + new Vector2(0, 3) } : [c + new Vector2(-2.5f, -4), c + new Vector2(3, 0), c + new Vector2(-2.5f, 4)];
        DrawColoredPolygon(shape, Row.HasProblems ? Wrong : Dim);
    }
}
