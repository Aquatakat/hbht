using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// What a field's value is changed by: a box to type in, a tick, a link. It shows the value it's told to, and hands what's done to the form (<see cref="FormView"/>), which makes the edit and tells
/// it what came of it. It never changes what it shows by itself, so what's on screen is what the record says.
/// </summary>
public abstract class FieldEditor(FormView form)
{
    protected FormView Form => form;

    /// <summary>The field, as it was last shown.</summary>
    protected FormField Field { get; private set; } = null!;

    /// <summary>The control, which takes the focus.</summary>
    public abstract Control Control { get; }

    /// <summary>Whether something's typed that isn't the record's yet.</summary>
    public virtual bool IsTyping => false;

    /// <summary>Makes what's typed the field's, if anything is.</summary>
    public virtual void Commit()
    {
    }

    /// <summary>Puts back what the field has.</summary>
    public virtual void PutBack()
    {
    }

    public void Show(FormField field)
    {
        Field = field;
        Show();
    }

    protected abstract void Show();

    /// <summary>The editor for a field's kind.</summary>
    /// <param name="isLong">Whether a text needs more than a line.</param>
    public static FieldEditor For(FormView form, FormField field, bool isLong)
    {
        var type = field.Type;
        return type?.Kind switch
        {
            FieldKind.Switch => new TickEditor(form),
            FieldKind.Choice => new ChoiceEditor(form),
            FieldKind.Flags => new FlagsEditor(form),
            FieldKind.Link => new LinkEditor(form),
            FieldKind.Bound when type.IsLink => new BoundLinkEditor(form),
            FieldKind.Key when !form.Form.IsKey(field.Path) => new WordEditor(form),
            FieldKind.Text when type.Words is not null => new WordEditor(form),
            FieldKind.Text when LuaEditor.IsFor(form, field) => new LuaEditor(form),
            FieldKind.Text when isLong => new LongTextEditor(form),
            FieldKind.Colour => new ColourEditor(form),
            FieldKind.Number when ShareField.Is(form.Form, field.Path) => new ShareEditor(form),
            _ => new TextEditor(form),
        };
    }
}

/// <summary>A line to type in: numbers, vectors, lists of numbers and short text.</summary>
public sealed class TextEditor : FieldEditor
{
    private readonly LineEdit _box = new() { SelectAllOnFocus = true, ContextMenuEnabled = false, KeepEditingOnTextSubmit = true };
    private string _shown = "";

    public TextEditor(FormView form) : base(form)
    {
        _box.FocusExited += Commit;
        _box.TextSubmitted += _ =>
        {
            Commit();
            _box.SelectAll();
        };
        _box.TextChanged += _ => Form.Typing(Field.Path, _box.Text == _shown ? null : _box.Text);
        _box.GuiInput += e => Form.BoxInput(e, this, _box, isLong: false);
    }

    public override Control Control => _box;

    public override bool IsTyping => _box.Text != _shown;

    /// <summary>Takes the focus with something typed in it already.</summary>
    public void Type(string text)
    {
        _box.GrabFocus();
        _box.Text = text;
        _box.CaretColumn = text.Length;
        Form.Typing(Field.Path, text);
    }

    protected override void Show()
    {
        var (typing, now) = (IsTyping && Form.TypedAt(Field.Path) is not null, FieldText.Shown(Field.Value, Field.Type ?? FieldType.Of(typeof(string))));
        _shown = now;
        if (!typing)
            now = Form.TypedAt(Field.Path) ?? now;
        if (!typing && _box.Text != now)
        {
            var caret = _box.CaretColumn;
            _box.Text = now;
            _box.CaretColumn = Math.Min(caret, now.Length);
        }
        _box.PlaceholderText = Field.Type is null ? "" : Field.Default is { } normal ? FieldText.Shown(normal, Field.Type) : Field.Type.Kind switch
        {
            _ when Field.IsMissing => "",
            _ when Field.Blank is { } blank => blank,
            FieldKind.Whole when Field.Type is { IsTime: true, IsNullable: true } => "default",
            FieldKind.Whole or FieldKind.Number => Field.Type.IsNullable ? "none" : "0",
            _ => "none",
        };
        _box.Editable = Form.CanChange && Field.Type is not null && Field.Type.Kind is not FieldKind.Id && (!Form.Form.IsKey(Field.Path) || Form.Form.CanRename(Field.Path.Parent!));
        _box.FocusMode = _box.Editable ? Control.FocusModeEnum.All : Control.FocusModeEnum.Click;
    }

    public override void Commit()
    {
        if (IsTyping && _box.Editable)
            Form.Write(Field, _box.Text);
    }

    public override void PutBack()
    {
        _box.Text = _shown;
        Form.Typing(Field.Path, null);
    }
}

/// <summary>A box for text of several lines, as tall as what's in it.</summary>
public sealed class LongTextEditor : FieldEditor
{
    private readonly TextEdit _box = new() { WrapMode = TextEdit.LineWrappingMode.Boundary, ContextMenuEnabled = false, ScrollFitContentHeight = true, TabInputMode = false };
    private string _shown = "";
    private bool _filling;

    public LongTextEditor(FormView form) : base(form)
    {
        _box.FocusExited += Commit;
        _box.TextChanged += () =>
        {
            if (_filling)
                return;
            Form.Typing(Field.Path, _box.Text == _shown ? null : _box.Text);
            Form.Measure();
        };
        _box.GuiInput += e => Form.BoxInput(e, this, _box, isLong: true);
    }

    public override Control Control => _box;

    public override bool IsTyping => _box.Text != _shown;

    public string Text => _box.Text;

    protected override void Show()
    {
        var (typing, now) = (IsTyping && Form.TypedAt(Field.Path) is not null, FieldText.Of(Field.Value, Field.Type!));
        _shown = now;
        now = Form.TypedAt(Field.Path) ?? now;
        if (!typing && _box.Text != now)
        {
            _filling = true;
            var (line, column) = (_box.GetCaretLine(), _box.GetCaretColumn());
            _box.Text = now;
            _box.SetCaretLine(Math.Min(line, _box.GetLineCount() - 1));
            _box.SetCaretColumn(column);
            _filling = false;
        }
        _box.PlaceholderText = Field.IsMissing ? "" : "none";
        _box.Editable = Form.CanChange;
    }

    public override void Commit()
    {
        if (IsTyping && _box.Editable)
            Form.Write(Field, _box.Text);
    }

    public override void PutBack()
    {
        _filling = true;
        _box.Text = _shown;
        _filling = false;
        Form.Typing(Field.Path, null);
        Form.Measure();
    }
}

/// <summary>Yes or no.</summary>
public sealed class TickEditor : FieldEditor
{
    private readonly CheckBox _box = new() { ActionMode = BaseButton.ActionModeEnum.Press };

    public TickEditor(FormView form) : base(form)
    {
        _box.Toggled += on =>
        {
            if (Form.CanChange)
                Form.Set(Field, on ? JsonValue.Create(true) : Field.Default is null && !Field.Type!.IsNullable ? null : JsonValue.Create(false));
            Show();
        };
    }

    public override Control Control => _box;

    /// <summary>Turns it on or off, as a press on it does.</summary>
    public void Turn()
    {
        if (_box.Disabled)
            return;
        _box.GrabFocus();
        _box.ButtonPressed = !_box.ButtonPressed;
    }

    protected override void Show()
    {
        _box.SetPressedNoSignal((Field.Value ?? Field.Default) is JsonValue v && v.TryGetValue(out bool on) && on);
        _box.Disabled = !Form.CanChange;
    }
}

/// <summary>One of a few, from a menu that drops down.</summary>
public sealed class ChoiceEditor : FieldEditor
{
    private readonly OptionButton _menu = new() { FitToLongestItem = false, ClipText = true, Alignment = HorizontalAlignment.Left };
    private FieldType? _of;

    public ChoiceEditor(FormView form) : base(form)
    {
        _menu.ItemSelected += at =>
        {
            var member = _menu.GetItemMetadata((int)at).AsString();
            Form.Set(Field, member.Length == 0 ? null : JsonValue.Create(member));
            Show();
        };
    }

    public override Control Control => _menu;

    protected override void Show()
    {
        var type = Field.Type!;
        if (_of != type)
        {
            _of = type;
            _menu.Clear();
            if (type.IsNullable)
                Add("", "none", "Leave it out.");
            foreach (var member in type.Members)
                Add(member, FieldWords.Member(member), FieldWords.Plain(RecordSchema.Description(type.Type, (Enum)Enum.Parse(type.Type, member))));
        }
        var now = FieldText.Of(Field.Value ?? Field.Default, type);
        _menu.Select(Enumerable.Range(0, _menu.ItemCount).FirstOrDefault(i => _menu.GetItemMetadata(i).AsString() == now, -1));
        if (_menu.Selected < 0)
            _menu.Text = now.Length > 0 ? now : "pick one";
        _menu.Disabled = !Form.CanChange;

        void Add(string member, string label, string? about)
        {
            _menu.AddItem(label);
            _menu.SetItemMetadata(_menu.ItemCount - 1, member);
            if (about is not null)
                _menu.SetItemTooltip(_menu.ItemCount - 1, PickList.Wrapped(about));
        }
    }
}

/// <summary>Any of a few together, from a menu of ticks that stays up until it's left, which is when they're set.</summary>
public sealed class FlagsEditor : FieldEditor
{
    private readonly Button _button = new()
    {
        ClipText = true, Alignment = HorizontalAlignment.Left, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, Icon = Icons.Down, IconAlignment = HorizontalAlignment.Right,
    };

    public FlagsEditor(FormView form) : base(form) => _button.Pressed += Open;

    public override Control Control => _button;

    protected override void Show()
    {
        var on = FieldText.Flags(Field.Value);
        _button.Text = on.Count == 0 ? "none" : string.Join(", ", on.Select(FieldWords.Member));
        _button.Disabled = !Form.CanChange;
    }

    private void Open()
    {
        var (field, menu, on) = (Field, new PopupMenu { HideOnCheckableItemSelection = false }, FieldText.Flags(Field.Value).ToHashSet());
        foreach (var member in field.Type!.Members)
        {
            menu.AddCheckItem(FieldWords.Member(member));
            menu.SetItemChecked(menu.ItemCount - 1, on.Contains(member));
            if (FieldWords.Plain(RecordSchema.Description(field.Type.Type, (Enum)Enum.Parse(field.Type.Type, member))) is { } about)
                menu.SetItemTooltip(menu.ItemCount - 1, PickList.Wrapped(about));
        }
        menu.IdPressed += at =>
        {
            menu.ToggleItemChecked((int)at);
            if (!on.Remove(field.Type.Members[(int)at]))
                on.Add(field.Type.Members[(int)at]);
        };
        menu.PopupHide += () =>
        {
            menu.QueueFree();
            Form.Set(field, FieldText.Flags(on, field.Type));
        };
        _button.AddChild(menu);
        menu.Popup(new Rect2I((Vector2I)_button.GetScreenPosition() + new Vector2I(0, (int)_button.Size.Y), new Vector2I((int)_button.Size.X, 0)));
    }
}

/// <summary>One of some words or elements, picked from a list that says what each is: an event, the node a script goes on to.</summary>
public sealed class WordEditor : FieldEditor
{
    private readonly Button _button = new()
    {
        ClipText = true, Alignment = HorizontalAlignment.Left, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, Icon = Icons.Down, IconAlignment = HorizontalAlignment.Right,
    };

    public WordEditor(FormView form) : base(form)
    {
        _button.Pressed += () => Open("");
        _button.GuiInput += e =>
        {
            if (Form.StartsTyping(e) is not { } typed || !Form.CanChange)
                return;
            _button.AcceptEvent();
            Open(typed);
        };
    }

    public override Control Control => _button;

    private IReadOnlyList<PickItem> Items => Field.Type!.Words is { } words ? [.. Vocabulary.Of(words).Select(w => new PickItem(w.Value, w.Label, w.Description ?? ""))]
        : [.. Form.Form.KeysFor(Field.Type).Select(k => new PickItem(k.Key, k.Key, k.Words))];

    protected override void Show()
    {
        var now = FieldText.Of(Field.Value, Field.Type!);
        var item = now.Length == 0 ? null : Items.FirstOrDefault(i => i.Key == now);
        _button.Text = item is null ? now.Length == 0 ? "pick one" : now : Field.Type!.Words is null ? $"{item.Name} · {item.Detail}" : item.Name;
        _button.TooltipText = item is null ? "" : PickList.Wrapped(item.Detail);
        _button.Disabled = !Form.CanChange;
    }

    private void Open(string typed)
    {
        var (field, items) = (Field, Items);
        Form.Offer(new PickOffer(field.Type!.Words is null ? "Find by number, text or speaker" : "Find", text => Match(items, text), key => Form.Write(field, key))
        {
            Current = FieldText.Of(field.Value, field.Type!),
        }, _button, typed);
    }

    /// <summary>The items with every word that's typed, those with it in their names first.</summary>
    public static (IReadOnlyList<PickItem> Items, int Found) Match(IReadOnlyList<PickItem> items, string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool Has(string where, string word) => where.Contains(word, StringComparison.OrdinalIgnoreCase);
        var found = items.Where(i => words.All(w => Has(i.Name, w) || Has(i.Detail, w) || Has(i.Key, w))).OrderBy(i => (i.WhyNot is null ? 0 : 2) + (words.All(w => Has(i.Name, w)) ? 0 : 1)).ToList();
        return (found, found.Count);
    }
}

/// <summary>A colour: a patch of it, which opens a picker, and its numbers to type.</summary>
public sealed class ColourEditor : FieldEditor
{
    private readonly HBoxContainer _row = new();
    private readonly Button _patch = new() { CustomMinimumSize = new Vector2(38, 0), TooltipText = "Pick a colour" };
    private readonly TextEditor _text;
    private readonly StyleBoxFlat _fill = new() { BorderColor = new Color(1, 1, 1, 0.35f), BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1 };

    public ColourEditor(FormView form) : base(form)
    {
        _text = new TextEditor(form);
        _text.Control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foreach (var state in new[] { "normal", "hover", "pressed", "focus", "disabled" })
            _patch.AddThemeStyleboxOverride(state, _fill);
        _patch.FocusMode = Control.FocusModeEnum.None;
        _patch.Pressed += Pick;
        _row.AddChild(_patch);
        _row.AddChild(_text.Control);
    }

    public override Control Control => _row;

    /// <summary>The box to type in, which is what takes the focus.</summary>
    public TextEditor Text => _text;

    public override bool IsTyping => _text.IsTyping;

    public override void Commit() => _text.Commit();

    public override void PutBack() => _text.PutBack();

    protected override void Show()
    {
        _text.Show(Field);
        _fill.BgColor = Now;
        _patch.Disabled = !Form.CanChange;
    }

    private Color Now => Field.Value is JsonArray { Count: 4 } a && a.All(n => n is JsonValue v && v.TryGetValue(out int _)) ? Color.Color8((byte)(int)a[0]!, (byte)(int)a[1]!, (byte)(int)a[2]!, (byte)(int)a[3]!) : Colors.White;

    private void Pick()
    {
        var field = Field;
        var picker = new ColorPicker { Color = Now, PresetsVisible = false, SamplerVisible = false, CanAddSwatches = false };
        var popup = new PopupPanel();
        popup.AddChild(picker);
        popup.PopupHide += () =>
        {
            var c = picker.Color;
            popup.QueueFree();
            if (c != Now)
                Form.Set(field, new JsonArray(c.R8, c.G8, c.B8, c.A8));
        };
        _patch.AddChild(popup);
        popup.Popup(new Rect2I((Vector2I)_patch.GetScreenPosition() + new Vector2I(0, (int)_patch.Size.Y), Vector2I.Zero));
    }
}

/// <summary>A link: its record's name, which opens it, and what there is to pick another by, the picker, a record dragged onto it, or typing.</summary>
public sealed class LinkEditor : FieldEditor
{
    private static readonly Color LinkColour = new(0.55f, 0.75f, 1f), BrokenColour = new(1, 0.52f, 0.45f), Dim = new(1, 1, 1, 0.45f);

    private readonly HBoxContainer _row = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly RecordButton _name;
    private readonly Button _pick = new() { Icon = Icons.Down, FocusMode = Control.FocusModeEnum.None, TooltipText = "Pick another (Enter)", CustomMinimumSize = new Vector2(22, 0) };

    public LinkEditor(FormView form) : base(form)
    {
        _name = new RecordButton
        {
            ClipText = true, Alignment = HorizontalAlignment.Left, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        _name.Takes = id => Form.CanChange && Form.Form.TargetsAt(Field).Contains(id.Type);
        _name.Dropped += id => Form.Link(Field, id);
        _name.Pressed += () =>
        {
            // What the engine has itself, a place in the party, a grip or an expression, is no record to open, only one to pick.
            if (Target is { } id && id.Namespace != RecordId.EngineNamespace)
                Form.Open(id);
            else if (Form.CanChange)
                Open("");
        };
        _name.GuiInput += OnInput;
        _pick.Pressed += () => Open("");
        _row.AddThemeConstantOverride("separation", 0);
        _row.AddChild(_name);
        _row.AddChild(_pick);
    }

    public override Control Control => _row;

    /// <summary>What takes the focus, and a record that's dropped.</summary>
    public RecordButton Name => _name;

    /// <summary>Takes what's typed on it, rather than looking for that, where it says it does.</summary>
    public Func<string, bool>? Typed { get; set; }

    private RecordId? Target => RecordId.TryParse(FieldText.Of(Field.Value, Field.Type!), out var id) ? id : null;

    protected override void Show()
    {
        var (target, broken) = (Target, Form.Form.Broken(Field));
        var picture = target is { } id ? RecordNames.PictureOf(Form.Form.Session.Catalog, id) : null;
        _name.Record = target;
        _name.Icon = picture is { } p ? Form.Small(p) : null;
        _name.Text = target is { } to ? Form.Form.Words.Link(to.ToString()) : Field.IsSet ? FieldText.Of(Field.Value, Field.Type!) : Field.IsMissing ? $"pick {FieldWords.Either(Form.Form.TargetsAt(Field))}" : "none";
        var colour = broken is not null ? BrokenColour : target is null ? Dim : LinkColour;
        foreach (var state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" })
            _name.AddThemeColorOverride(state, state == "font_hover_color" ? colour.Lightened(0.35f) : colour);
        _name.TooltipText = target is { } there
            ? $"{Form.Form.Words.Link(there.ToString())}\n{there}{(broken is null ? there.Namespace == RecordId.EngineNamespace ? $"\n{(Who.Is(there) ? Who.Means(there) : Grips.Is(there) ? Grips.Means(there) : Expressions.Means(there))}" : "\nClick to open it, or Ctrl+click beside." : $"\n{broken}")}{(Form.CanChange ? "\nType or press Enter to pick another, Delete to clear it, or drop a record here." : "")}"
            : $"Names {FieldWords.Either(Form.Form.TargetsAt(Field) is { Count: > 0 } t ? t : ["record"])}.{(Form.CanChange ? " Click or type to pick one, or drop one here." : "")}";
        _pick.Visible = Form.CanChange;
        // With nothing to pick, it's only a link.
        _name.Flat = !Form.CanChange;
    }

    private void OnInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key || !Form.CanChange)
            return;
        if (key.Keycode is Key.Enter or Key.KpEnter || key.GetKeycodeWithModifiers() == Key.F4)
        {
            _name.AcceptEvent();
            if (key.CtrlPressed && Target is { } id && id.Namespace != RecordId.EngineNamespace)
                Form.Open(id);
            else
                Open("");
        }
        else if (key.Keycode is Key.Delete or Key.Backspace && Field is { IsSet: true, IsRequired: false })
        {
            _name.AcceptEvent();
            Form.Set(Field, null);
        }
        else if (Form.StartsTyping(e) is { } typed)
        {
            _name.AcceptEvent();
            if (Typed?.Invoke(typed) != true)
                Open(typed);
        }
    }

    private void Open(string typed)
    {
        var field = Field;
        Form.PickLink(Form.Form.TargetsAt(field), _row, pick => Form.Link(field, pick), typed, FieldText.Of(field.Value, field.Type!), field.IsSet && !field.IsRequired ? () => Form.Set(field, null) : null,
            id => Form.Form.IsTaken(field.Path, id), only: Form.Form.OfferedAt(field.Path));
    }
}

/// <summary>A link that may go by what a menu knows: the record it names, picked as any other is, or a box with what it goes by, which a brace typed on the link opens.</summary>
public sealed class BoundLinkEditor : FieldEditor
{
    private readonly HBoxContainer _row = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly Button _bind = new() { Text = "{ }", FocusMode = Control.FocusModeEnum.None, TooltipText = "Have it go by something the menu knows ({)" };

    public BoundLinkEditor(FormView form) : base(form)
    {
        (Link, Text) = (new LinkEditor(form) { Typed = typed => typed == "{" && Bind() }, new TextEditor(form));
        foreach (var control in new[] { Link.Control, Text.Control })
        {
            control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _row.AddChild(control);
        }
        _bind.Pressed += () => Bind();
        _row.AddThemeConstantOverride("separation", 0);
        _row.AddChild(_bind);
        // Left with nothing in it, it's the link again.
        Text.Control.FocusExited += () => Callable.From(Show).CallDeferred();
    }

    public override Control Control => _row;

    public LinkEditor Link { get; }

    public TextEditor Text { get; }

    /// <summary>What takes the focus of the two.</summary>
    public Control Stop => Text.Control.Visible ? Text.Control : Link.Name;

    public override bool IsTyping => Text.Control.Visible && Text.IsTyping;

    public override void Commit()
    {
        if (IsTyping)
            Text.Commit();
    }

    public override void PutBack() => Text.PutBack();

    protected override void Show()
    {
        if (!GodotObject.IsInstanceValid(_row))
            return;
        Link.Show(Field);
        Text.Show(Field);
        // What can't be read as a link is in the box too, to be put right.
        var isTyped = Field.Value is JsonObject || Form.TypedAt(Field.Path) is not null || Text.Control.HasFocus();
        (Text.Control.Visible, Link.Control.Visible, _bind.Visible) = (isTyped, !isTyped, !isTyped && Form.CanChange);
    }

    private bool Bind()
    {
        (Text.Control.Visible, Link.Control.Visible, _bind.Visible) = (true, false, false);
        Text.Type("{");
        return true;
    }
}

/// <summary>A button that names a record: it can be dragged to a link elsewhere, and takes one that's dropped on it.</summary>
public sealed partial class RecordButton : Button
{
    /// <summary>What a dragged record is, as Godot's drags carry it.</summary>
    public const string Dragged = "hbht-record";

    public RecordId? Record { get; set; }

    /// <summary>Whether it takes a record.</summary>
    public Func<RecordId, bool> Takes { get; set; } = _ => false;

    public event Action<RecordId>? Dropped;

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (Record is not { } id)
            return default;
        SetDragPreview(Preview(Text));
        return DataOf(id);
    }

    public override bool _CanDropData(Vector2 atPosition, Variant data) => RecordOf(data) is { } id && Takes(id);

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (RecordOf(data) is { } id)
            Dropped?.Invoke(id);
    }

    /// <summary>Takes a record that's dropped some other way, as a tab is, if it's one of those it takes.</summary>
    public bool Drop(RecordId id)
    {
        if (!Takes(id))
            return false;
        Dropped?.Invoke(id);
        return true;
    }

    public static Variant DataOf(RecordId id) => new Godot.Collections.Dictionary { [Dragged] = id.ToString() };

    public static RecordId? RecordOf(Variant data) => data.VariantType == Variant.Type.Dictionary && data.AsGodotDictionary().TryGetValue(Dragged, out var text) && RecordId.TryParse(text.AsString(), out var id) ? id : null;

    public static Control Preview(string text) => new Label { Text = text, Modulate = new Color(1, 1, 1, 0.85f) };
}
