using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A record, or a part of one, as a form (docs/systems/editor.md#the-form): <see cref="FormRows"/> drawn, with only the rows in sight made, and every gesture handed to <see cref="RecordForm"/>. What's
/// typed and not yet the record's, what was refused, what's folded out and where it's scrolled stay over any edit, its own, another tab's or an undo.
/// </summary>
public partial class FormView : VBoxContainer
{
    // How far past what's in sight rows are made, so that the next one to go to is always there.
    private const float Margin = 240;

    private static readonly Dictionary<string, Texture2D?> Pictures = [];

    /// <summary>What's kept of a record's form while another is shown.</summary>
    private sealed class Kept(FormRows rows)
    {
        public FormRows Rows => rows;
        public int Scroll { get; set; }
    }

    private readonly HBoxContainer _bar = new(), _closed = new();
    private readonly LineEdit _search = new() { PlaceholderText = "Find a field or a value", ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(90, 0) };
    private readonly CheckBox _all = new() { Text = "Every field", TooltipText = "Show the fields that aren't set with the rest, instead of by name at the end of each section", FocusMode = FocusModeEnum.None };
    private readonly Label _why = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.7f) };
    private readonly Button _new = new() { Text = "New mod…" }, _open = new() { Text = "Open mod…" };
    private readonly ScrollContainer _scroll = new() { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly Control _canvas = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
    private readonly Dictionary<string, FormRowView> _views = [];
    private readonly Dictionary<RecordId, Kept> _kept = [];
    private IReadOnlyList<FormRow> _rows = [];
    // Where each row is, and how wide a page's columns came out.
    private Rect2[] _places = [];
    private readonly Dictionary<FormColumn, float> _wide = new(ReferenceEqualityComparer.Instance);
    private Kept? _now;
    private bool _placing, _trying;
    private FormRowView? _hovered;

    public FormView()
    {
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        Theme = EditorTheme.Form;
        AddThemeConstantOverride("separation", 4);
        _closed.AddChild(_why);
        _closed.AddChild(_new);
        _closed.AddChild(_open);
        _bar.AddChild(_search);
        _bar.AddChild(_all);
        AddChild(_closed);
        AddChild(_bar);
        AddChild(_scroll);
        _scroll.AddChild(_canvas);
        _new.Pressed += () => ModWanted?.Invoke(true);
        _open.Pressed += () => ModWanted?.Invoke(false);
        _search.TextChanged += text =>
        {
            if (_now is null)
                return;
            _now.Rows.Search = text;
            Refresh();
            _scroll.ScrollVertical = 0;
        };
        _search.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Down or Key.Enter or Key.KpEnter })
                return;
            Go(-1, 1, rows: true);
            _search.AcceptEvent();
        };
        _all.Toggled += on =>
        {
            if (_now is null)
                return;
            _now.Rows.ShowsAll = on;
            Refresh();
        };
        _scroll.GetVScrollBar().ValueChanged += _ => Place();
        _canvas.Resized += () =>
        {
            if (Math.Abs(_canvas.Size.X - _laidOut) > 0.5f)
                Measure();
            else
                Place();
        };
        _scroll.Resized += Place;
    }

    private float _laidOut;

    /// <summary>For a page of its own, how it lays a record out; null for a form made from the record's type.</summary>
    public Func<RecordForm, FormLayout>? Layout { get; init; }

    /// <summary>The page's own controls, by what its layout calls them. They're put in the form as it's shown, where there's a place for them.</summary>
    public Dictionary<string, FormPanel> Panels { get; } = [];

    /// <summary>What a table's column that isn't a field says of an element, and more about it for a tooltip, by the column's title.</summary>
    public Func<FormField, string, (string Text, string? Tooltip)>? Facts { get; init; }

    /// <summary>What's typed and not yet the records', the window's.</summary>
    public TypedFields Typed { get; set; } = new();

    private Dictionary<string, (string? Text, string? Error)> TypedHere => Typed.Of(Form.Record);

    /// <summary>A link was followed.</summary>
    public event Action<RecordId>? Opened;

    /// <summary>With no mod open, one's wanted to change this in: a new one, or one there is.</summary>
    public event Action<bool>? ModWanted;

    /// <summary>Undo, or redo, was pressed with nothing typed to take back, so it's the mod's that's meant.</summary>
    public event Action<bool>? UndoPressed;

    /// <summary>Something's to be said of what was just done.</summary>
    public event Action<string>? Said;

    /// <summary>The record's object has another name, as a map object that's been renamed does.</summary>
    public event Action<FieldPath>? ElementRenamed;

    /// <summary>Whether it has the search over it. Without, it's only the rows.</summary>
    public bool HasSearch { get; set; } = true;

    public RecordForm Form => _now!.Rows.Form;

    public bool CanChange => _now is not null && Form.WhyNot is null;

    /// <summary>How wide the form is.</summary>
    public float RowWidth => _canvas.Size.X;

    /// <summary>How wide a row is: all of it, or its column.</summary>
    public float WidthOf(FormRow row) => row.In is { } column ? _wide.GetValueOrDefault(column, RowWidth) : RowWidth;

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    /// <summary>Shows a record, as it was left if it's been shown before, or the one that's shown as it is now.</summary>
    public void Show(ModSession session, RecordId record)
    {
        if (_now is { } was && _shown == record && was.Rows.Form.Session == session)
        {
            Refresh();
            return;
        }
        if (_now is not null)
        {
            CommitTyping();
            _now.Scroll = _scroll.ScrollVertical;
        }
        if (!_kept.TryGetValue(record, out _now) || _now.Rows.Form.Session != session)
        {
            _kept[record] = _now = new Kept(new FormRows(new RecordForm(session, record)) { ShowsAll = _all.ButtonPressed, Layout = Layout });
            _now.Rows.OpenSome();
        }
        _shown = record;
        _search.Text = _now.Rows.Search;
        _all.SetPressedNoSignal(_now.Rows.ShowsAll);
        // What leaving a field does isn't for one that's going with its record.
        _placing = true;
        foreach (var view in _views.Values)
            Free(view);
        _views.Clear();
        _placing = false;
        Refresh();
        Scroll(_now.Scroll);
    }

    private RecordId? _shown;

    /// <summary>Shows the record as it is now, with what's typed, folded out and focused left as it was.</summary>
    public void Refresh()
    {
        if (_now is null)
            return;
        _closed.Visible = Form.WhyNot is not null;
        _why.Text = Form.WhyNot ?? "";
        _new.Visible = _open.Visible = Form.Session.Mod is null;
        _bar.Visible = HasSearch;
        var rows = new List<FormRow>();
        var typed = TypedHere;
        foreach (var row in _now.Rows.Build())
        {
            rows.Add(row);
            if (!row.IsField && row.Kind is not FormRowKind.TableHead and not FormRowKind.Heading)
                continue;
            foreach (var field in row.Kind == FormRowKind.Compact ? row.Parts.Prepend(row.Field) : [row.Field])
            {
                if (typed.GetValueOrDefault(field.Path.Text).Error is { } error)
                    rows.Add(new FormRow(FormRowKind.Note, field, row.Depth, [], Text: error) { In = row.In });
            }
        }
        _rows = rows;
        Measure();
    }

    /// <summary>Works out again how tall each row is, as one that's typed in may have grown.</summary>
    public void Measure()
    {
        if (_now is null)
            return;
        var (width, y) = (_laidOut = RowWidth, 0f);
        _places = new Rect2[_rows.Count];
        _wide.Clear();
        for (var i = 0; i < _rows.Count;)
        {
            if (_rows[i].In is null)
            {
                _places[i] = new Rect2(0, y, width, HeightOf(_rows[i], width));
                y += _places[i++].Size.Y;
                continue;
            }
            var columns = new List<(FormColumn Column, int From, int To)>();
            while (i < _rows.Count && _rows[i].In is { } column)
            {
                var from = i;
                while (i < _rows.Count && ReferenceEquals(_rows[i].In, column))
                    i++;
                columns.Add((column, from, i));
            }
            y = MeasureColumns(columns, width, y);
        }
        _canvas.CustomMinimumSize = new Vector2(0, y + 12);
        Place();
    }

    private const float ColumnGap = 18;

    /// <summary>Puts a section's columns side by side, as many as there's room for, and the rest in lines under those. Returns where the last ends.</summary>
    private float MeasureColumns(List<(FormColumn Column, int From, int To)> columns, float width, float y)
    {
        for (var at = 0; at < columns.Count;)
        {
            var line = new List<(FormColumn Column, int From, int To)> { columns[at++] };
            while (at < columns.Count && line.Sum(c => c.Column.Least + ColumnGap) + columns[at].Column.Least <= width)
                line.Add(columns[at++]);
            // What's left of the width goes to those that have a use for it, as evenly as they can take it.
            var wide = line.Select(c => Math.Min(c.Column.Least, width)).ToArray();
            for (var spare = width - wide.Sum() - ColumnGap * (line.Count - 1); spare > 1;)
            {
                var takers = Enumerable.Range(0, wide.Length).Where(i => wide[i] < Math.Min(line[i].Column.Most, width)).ToList();
                if (takers.Count == 0)
                    break;
                var share = spare / takers.Count;
                foreach (var i in takers)
                {
                    var more = Math.Min(share, Math.Min(line[i].Column.Most, width) - wide[i]);
                    (wide[i], spare) = (wide[i] + more, spare - more);
                }
            }
            var (x, bottom) = (0f, y);
            for (var c = 0; c < line.Count; c++)
            {
                _wide[line[c].Column] = wide[c];
                var down = y;
                for (var r = line[c].From; r < line[c].To; r++)
                {
                    _places[r] = new Rect2(x, down, wide[c], HeightOf(_rows[r], wide[c]));
                    down += _places[r].Size.Y;
                }
                x += wide[c] + ColumnGap;
                bottom = Math.Max(bottom, down);
            }
            y = bottom + 4;
        }
        return y;
    }

    private float HeightOf(FormRow row, float width) => row.Kind == FormRowKind.Panel ? Panels.TryGetValue(row.Text!, out var panel) ? panel.HeightAt(width) : 0 : FormRowView.HeightOf(this, row, width);

    /// <summary>Makes the rows in sight, and a little past it, puts each where it goes, and lets go of the others.</summary>
    private void Place()
    {
        if (_placing || _now is null || RowWidth < 1)
            return;
        _placing = true;
        try
        {
            var (from, to) = (_scroll.ScrollVertical - Margin, _scroll.ScrollVertical + Math.Max(_scroll.Size.Y, 100) + Margin);
            var (there, refocus) = (new HashSet<string>(), (string?)null);
            var focused = _views.FirstOrDefault(v => v.Value.Stops.Any(s => s.HasFocus()));
            for (var i = 0; i < _rows.Count; i++)
            {
                if (_places[i].Position.Y < to && _places[i].End.Y > from && _rows[i].Kind != FormRowKind.Panel)
                    there.Add(_rows[i].Key);
            }
            PlacePanels(from, to);
            // The row that has the keys stays, wherever it's scrolled to, and so does one that a list is open under.
            if (focused.Value is not null)
                there.Add(focused.Key);
            if (_dragged is { } dragged)
                there.Add(dragged.Element.Text);
            if (_list is { } list && IsInstanceValid(list) && _views.FirstOrDefault(v => v.Value.IsAncestorOf(list)).Key is { } under)
                there.Add(under);
            foreach (var (key, view) in _views.Where(v => !there.Contains(v.Key)).ToList())
            {
                _views.Remove(key);
                Free(view);
            }
            for (var i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                if (!there.Contains(row.Key))
                    continue;
                if (_views.TryGetValue(row.Key, out var view) && view.Signature != FormRowView.SignatureOf(this, row))
                {
                    if (view == focused.Value)
                        refocus = row.Key;
                    Free(view);
                    view = null;
                }
                if (view is null)
                {
                    _views[row.Key] = view = new FormRowView(this, row);
                    _canvas.AddChild(view);
                }
                (view.Position, view.Size) = (_places[i].Position, _places[i].Size);
                view.Show(row);
            }
            // One that's gone from the form altogether.
            if (focused.Value is { } left && !_rows.Any(r => r.Key == focused.Key))
            {
                _views.Remove(focused.Key);
                Free(left);
            }
            if (refocus is not null)
                _views[refocus].Stops.FirstOrDefault()?.GrabFocus();
        }
        finally
        {
            _placing = false;
        }
    }

    private void PlacePanels(float from, float to)
    {
        foreach (var (name, panel) in Panels)
        {
            if (panel.Control.GetParent() is null)
                _canvas.AddChild(panel.Control);
            var at = Enumerable.Range(0, _rows.Count).Where(i => _rows[i].Kind == FormRowKind.Panel && _rows[i].Text == name).Cast<int?>().FirstOrDefault();
            panel.Control.Visible = at is { } row && _places[row].Position.Y < to && _places[row].End.Y > from;
            if (at is { } i)
                (panel.Control.Position, panel.Control.Size) = (_places[i].Position, _places[i].Size);
        }
    }

    private void Free(FormRowView view)
    {
        if (_hovered == view)
            _hovered = null;
        // Not at once, as it may be what's telling of what took it away.
        view.Visible = false;
        _canvas.RemoveChild(view);
        view.QueueFree();
    }

    private static readonly Font Font = ThemeDB.FallbackFont;

    /// <summary>How large some text is in the form's font, on one line, or broken to a width.</summary>
    public Vector2 TextSize(string text, float width)
    {
        var (font, size) = (_canvas.GetThemeDefaultFont() ?? Font, EditorTheme.FontSize);
        return width < 0 ? font.GetStringSize(text, HorizontalAlignment.Left, -1, size) : font.GetMultilineStringSize(text, HorizontalAlignment.Left, width, size);
    }

    /// <summary>An image small enough for a row, or null for one no plugin has.</summary>
    public Texture2D? Small(RecordId image) => Picture(image, 20);

    private Texture2D? Picture(RecordId image, int height)
    {
        if (Form.Session.Plugins.FindAsset(image, "png") is not { } file)
            return null;
        var key = $"{height} {file}";
        if (Pictures.TryGetValue(key, out var made))
            return made;
        if (Png.Load(file) is { } picture)
        {
            if (picture.GetHeight() > height)
                picture.Resize(Math.Max(1, picture.GetWidth() * height / picture.GetHeight()), height, Image.Interpolation.Bilinear);
            made = ImageTexture.CreateFromImage(picture);
        }
        return Pictures[key] = made;
    }

    // ---- Going about -----------------------------------------------------------------------------------------------------

    /// <summary>Goes to a field: folds out what it's in, brings it into sight and gives it the keys.</summary>
    public void GoTo(FieldPath path, bool focus = true) => RowTo(path, focus);

    /// <summary><see cref="GoTo"/>, with the row that it went to, or null for none.</summary>
    private FormRowView? RowTo(FieldPath path, bool focus)
    {
        if (_now is null)
            return null;
        _now.Rows.Reveal(path);
        _now.Rows.Search = _search.Text = "";
        Refresh();
        for (var at = path; at is { IsRoot: false }; at = at.Parent)
        {
            // Failing a row of its own, what it was, as it's been taken out, or the title of what it's in.
            if (_rows.ToList().FindIndex(r => r.IsField && r.Field.Path.Equals(at)) is >= 0 and var row
                || (row = _rows.ToList().FindIndex(r => r.Kind is FormRowKind.Gone or FormRowKind.Heading or FormRowKind.Section && r.Field.Path.Equals(at))) >= 0)
            {
                BringIn(row);
                if (focus)
                    Focus(row, 1, path);
                return _views.GetValueOrDefault(_rows[row].Key);
            }
        }
        return null;
    }

    /// <summary>Goes to a field from elsewhere, such as the list of changes, and shows for a moment which it is.</summary>
    /// <param name="path">A setter path in the record the form changes: for a map object, its chunk.</param>
    public void PointAt(string path)
    {
        if (_now is null || Form.Json is not { } json)
            return;
        var field = FieldPath.Find(path, json, Form.Type.Type);
        // An element that's been taken out is found as far as its list, which still says what it was.
        var gone = Form.At(field) is { Type: not null } list ? Form.GoneFrom(list).FirstOrDefault(g => g.Path.Text == path)?.Path : null;
        RowTo(gone ?? field, focus: true)?.Flash();
    }

    private void BringIn(int row)
    {
        var (top, bottom) = (_places[row].Position.Y, _places[row].End.Y);
        // A title is gone to for what's under it.
        if (_rows[row].Kind is FormRowKind.Section or FormRowKind.Heading)
            bottom = Math.Min(Math.Min(top + 220, top + _scroll.Size.Y), _places.Max(p => p.End.Y));
        if (top < _scroll.ScrollVertical)
            Scroll((int)top - 4);
        else if (bottom > _scroll.ScrollVertical + _scroll.Size.Y)
            Scroll((int)(bottom - _scroll.Size.Y) + 4);
        Place();
    }

    private void Scroll(int to)
    {
        // The canvas may be taller than it was, which the bar knows of only once it's laid out, and then it goes by what it knew.
        var bar = _scroll.GetVScrollBar();
        bar.MaxValue = Math.Max(bar.MaxValue, _canvas.CustomMinimumSize.Y);
        _scroll.ScrollVertical = to;
        Callable.From(() => _scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, to)).CallDeferred();
    }

    /// <param name="path">The field in the row that's to have the keys, where the row has several.</param>
    private bool Focus(int row, int direction, FieldPath? path = null)
    {
        BringIn(row);
        if (!_views.TryGetValue(_rows[row].Key, out var view) || view.Stops is not { Count: > 0 } stops)
            return false;
        ((path is null ? null : view.StopFor(path)) ?? stops[direction > 0 ? 0 : stops.Count - 1]).GrabFocus();
        return true;
    }

    /// <summary>Gives the keys to the next row that takes them, or the one before.</summary>
    /// <param name="rows">Whether sections count, as the arrow keys go, or only fields, as Tab does.</param>
    private bool Go(int from, int direction, bool rows)
    {
        // Up and down a table stay in the column.
        var column = rows && from >= 0 && _rows[from].Kind == FormRowKind.Compact && _views.GetValueOrDefault(_rows[from].Key) is { } left
            ? left.Stops.ToList().FindIndex(s => s.HasFocus()) is >= 0 and var stop && stop < _rows[from].Parts.Count ? _rows[from].Parts[stop].Name : null : null;
        for (var i = from + direction; i >= 0 && i < _rows.Count; i += direction)
        {
            if (_rows[i].Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Kind || rows && _rows[i].Kind is FormRowKind.Nest or FormRowKind.Section)
            {
                if (Focus(i, direction, column is null ? null : _rows[i].Parts.FirstOrDefault(p => p.Name == column)?.Path))
                    return true;
            }
        }
        return false;
    }

    private int FocusedRow => _views.FirstOrDefault(v => v.Value.Stops.Any(s => s.HasFocus())).Key is { } key ? _rows.ToList().FindIndex(r => r.Key == key) : -1;

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree())
            return;
        if (e is InputEventMouseMotion motion)
        {
            var at = _scroll.GetGlobalRect().HasPoint(motion.Position) ? _views.Values.FirstOrDefault(v => v.GetGlobalRect().HasPoint(motion.Position)) : null;
            if (at == _hovered)
                return;
            _hovered?.Hover(false);
            (_hovered = at)?.Hover(true);
            return;
        }
        if (_dragged is not null && e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            Drop(false);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is not InputEventKey { Pressed: true } key || key.Keycode is not (Key.Tab or Key.D or Key.Up or Key.Down) || FocusedRow is not (>= 0 and var row))
            return;
        // For the element that has the keys, or the one that the field is in.
        if (key is { Keycode: Key.D, CtrlPressed: true, ShiftPressed: false } or { Keycode: Key.Up or Key.Down, AltPressed: true })
        {
            if (ElementOf(_rows[row].Field.Path) is { } element)
            {
                CommitTyping();
                if (key.Keycode == Key.D)
                    Duplicate(element);
                else
                    MoveElement(element, key.Keycode == Key.Up ? -1 : 1);
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        // The rows are made as they come into sight, so Godot's own order of them isn't theirs.
        if (key is not { Keycode: Key.Tab, CtrlPressed: false, AltPressed: false })
            return;
        var (stops, direction) = (_views[_rows[row].Key].Stops.ToList(), key.ShiftPressed ? -1 : 1);
        var next = stops.FindIndex(s => s.HasFocus()) + direction;
        if (next >= 0 && next < stops.Count)
            stops[next].GrabFocus();
        else if (!Go(row, direction, rows: false) && direction < 0)
            _search.GrabFocus();
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The innermost element of a list that a path is, or is in, or null.</summary>
    private FieldPath? ElementOf(FieldPath path)
    {
        for (var at = path; at.Parent is { } list && !at.Equals(Form.Part); at = list)
        {
            if (Form.At(list)?.Type?.Kind == FieldKind.List)
                return at;
        }
        return null;
    }

    /// <summary>The keys that mean the same in every box.</summary>
    internal void BoxInput(InputEvent e, FieldEditor editor, Control box, bool isLong)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
        {
            if (_views.Values.FirstOrDefault(v => v.IsAncestorOf(box)) is { } view)
                ShowMenu(view.Row, null);
            box.AcceptEvent();
            return;
        }
        if (e is not InputEventKey { Pressed: true } key)
            return;
        var row = FocusedRow;
        switch (key.Keycode)
        {
            case Key.Escape:
                editor.PutBack();
                Refresh();
                break;
            case Key.Z when key.CtrlPressed && !key.ShiftPressed:
                if (editor.IsTyping)
                {
                    editor.PutBack();
                    Refresh();
                }
                else
                {
                    UndoPressed?.Invoke(true);
                }
                break;
            case Key.Y when key.CtrlPressed:
            case Key.Z when key.CtrlPressed:
                UndoPressed?.Invoke(false);
                break;
            case Key.Enter or Key.KpEnter when isLong && key.CtrlPressed:
                editor.Commit();
                break;
            case Key.Up or Key.Down when !key.ShiftPressed && !key.CtrlPressed && (box is not TextEdit text || IsAtEnd(text, key.Keycode == Key.Up)):
                Go(row, key.Keycode == Key.Up ? -1 : 1, rows: true);
                break;
            default:
                return;
        }
        box.AcceptEvent();

        static bool IsAtEnd(TextEdit text, bool first) => first ? text.GetCaretLine() == 0 && text.GetCaretWrapIndex() == 0
            : text.GetCaretLine() == text.GetLineCount() - 1 && text.GetCaretWrapIndex() == text.GetLineWrapCount(text.GetCaretLine());
    }

    /// <summary>The keys a section or an element takes while it's the one picked.</summary>
    internal bool NestKey(InputEventKey key, FormRow row, Control view)
    {
        var at = _rows.ToList().FindIndex(r => r.Key == row.Key);
        switch (key.Keycode)
        {
            case Key.Enter or Key.KpEnter or Key.Space when !row.Field.IsSet:
                Start(row.Field, view);
                return true;
            case Key.Enter or Key.KpEnter or Key.Space:
                Fold(row, !row.IsOpen);
                return true;
            case Key.Right when row.Field.IsSet && !row.IsOpen:
                Fold(row, true);
                return true;
            case Key.Left when row.IsOpen:
                Fold(row, false);
                return true;
            case Key.Up or Key.Down:
                Go(at, key.Keycode == Key.Up ? -1 : 1, rows: true);
                return true;
            case Key.Delete when CanChange && row.Kind != FormRowKind.Section && CanRemove(row.Field):
                Remove(row);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The letter a key types, for what starts a search as it's typed at, or null for any other key.</summary>
    internal string? StartsTyping(InputEvent e) => e is InputEventKey { Pressed: true, CtrlPressed: false, AltPressed: false, Unicode: > 32 and var letter } ? char.ConvertFromUtf32((int)letter) : null;

    // ---- Typing ----------------------------------------------------------------------------------------------------------

    /// <summary>What's typed in a field that isn't the record's yet, or null.</summary>
    internal string? TypedAt(FieldPath path) => _now is null ? null : TypedHere.GetValueOrDefault(path.Text).Text;

    internal void Typing(FieldPath path, string? text)
    {
        if (_placing || _now is null)
            return;
        var typed = TypedHere;
        if (text is null)
            typed.Remove(path.Text);
        else
            // What was wrong with it may not be any more.
            typed[path.Text] = (text, typed.GetValueOrDefault(path.Text).Error);
    }

    /// <summary>Makes what's being typed the record's, as the focus leaving it would: before the mod's saved, say.</summary>
    public void CommitTyping() => _views.Values.FirstOrDefault(v => v.Stops.Any(s => s.HasFocus()))?.Editor?.Commit();

    // ---- Changing --------------------------------------------------------------------------------------------------------

    /// <summary>Does something to the record, and says at the field what's wrong where it can't be done, with what was typed kept.</summary>
    private bool Try(FieldPath path, Action edit, string? typed = null)
    {
        // Nor while one's being made, as what it shows may take the keys from the field it's of, which would make it again.
        if (_placing || _trying || _now is not { } now)
            return false;
        _trying = true;
        var (typedHere, had) = (TypedHere, TypedHere.Remove(path.Text));
        try
        {
            edit();
            // The page shows the change as it hears of it, unless there was none.
            if (had && now == _now)
                Refresh();
            return true;
        }
        catch (ModEditException e)
        {
            typedHere[path.Text] = (typed, e.Message);
            now.Rows.Reveal(path);
            Refresh();
            return false;
        }
        finally
        {
            _trying = false;
        }
    }

    internal void Write(FormField field, string text) => Try(field.Path, () =>
    {
        if (!Form.IsKey(field.Path))
        {
            Form.Write(field.Path, text);
            return;
        }
        var (was, now) = (field.Path.Parent!, Form.Rename(field.Path.Parent!, text));
        _now!.Rows.Open(now, _now.Rows.IsOpen(was));
        if (Form.Part.Equals(was))
            ElementRenamed?.Invoke(now);
        else
            Refresh();
    }, text);

    internal void Set(FormField field, JsonNode? value) => Try(field.Path, () => Form.Set(field.Path, value));

    internal void Link(FormField field, LinkPick link) => Try(field.Path, () => Form.Link(field.Path, link));

    internal bool CanRename(FieldPath element) => element.Name.StartsWith($"{Form.Session.Mod?.Id}:", StringComparison.Ordinal) || Form.Record.Namespace == Form.Session.Mod?.Id;

    internal void Open(RecordId id) => Opened?.Invoke(id);

    internal void Fold(FormRow row, bool open)
    {
        _now!.Rows.Open(row, open);
        Refresh();
    }

    /// <summary>Whether a row has a button that takes it out: an element, or an object or a link that may be none. A list is cleared by its menu alone, as that's much to lose to a click.</summary>
    internal bool CanRemove(FormField field) => field.IsSet && !field.IsRequired && field.Path.Parent is { } parent && !Form.IsKey(field.Path) && !Form.Part.Equals(field.Path)
        && (Form.At(parent)?.Type?.Kind != FieldKind.Object || field.Type is null or { Kind: FieldKind.Object or FieldKind.Link });

    internal void Remove(FormRow row)
    {
        var (path, at) = (row.Field.Path, FocusedRow);
        if (!Try(path, () =>
        {
            Form.Remove(path);
            if (path.At is { } gone)
                _now!.Rows.Follow(path.Parent!, i => i == gone ? null : i > gone ? i - 1 : i);
        }))
            return;
        Refresh();
        if (at >= 0)
            Go(Math.Min(at, _rows.Count) - 1, 1, rows: true);
    }

    internal void SetBack(FormRow row) => Try(row.Field.Path, () => Form.SetBack(row.Field.Path));

    private void Duplicate(FieldPath path)
    {
        if (!CanChange)
            return;
        var copy = (FieldPath?)null;
        Try(path, () => copy = Form.Duplicate(path));
        if (copy is null)
            return;
        if (path.At is { } from)
            _now!.Rows.Follow(path.Parent!, i => i > from ? i + 1 : i);
        GoTo(copy);
    }

    private void MoveElement(FieldPath path, int by)
    {
        if (!CanChange || !Form.CanMove(path))
            return;
        var (cost, to) = (Form.CostOfMoving(path), (FieldPath?)null);
        Try(path, () => to = Form.Move(path, by));
        if (to is null)
            return;
        // Those it's gone past are each a place nearer to where it was.
        if (path.At is { } a && to.At is { } b)
            _now!.Rows.Follow(path.Parent!, i => i == a ? b : a < b && i > a && i <= b ? i - 1 : b < a && i >= b && i < a ? i + 1 : i);
        GoTo(to);
        if (cost is not null)
            Said?.Invoke(cost);
    }

    // ---- Dragging an element to another place in its list ----------------------------------------------------------------

    // Where it would go, made as one's first dragged.
    private ColorRect? _line;
    // The element that's being dragged, and how many places down it goes if it's let go.
    private (FieldPath Element, int By)? _dragged;

    /// <summary>Whether a list's elements can be put in another order to some effect.</summary>
    internal bool IsOrdered(FieldPath list) => CanChange && Form.At(list)?.Type?.Kind == FieldKind.List && Form.CanMove(list.Item(0));

    /// <summary>An element's handle is pressed, to be dragged by.</summary>
    internal void Take(FieldPath element) => _dragged = (element, 0);

    internal bool IsDragged(FieldPath element) => _dragged?.Element.Equals(element) == true;

    /// <summary>Shows where an element would go, with the mouse at a height in the window.</summary>
    internal void Drag(FieldPath element, float at)
    {
        var rows = _rows.Select((r, i) => (Row: r, At: i)).Where(r => r.Row.IsField && r.Row.Field.Path.Parent?.Equals(element.Parent!) == true).ToList();
        var from = rows.FindIndex(r => r.Row.Field.Path.Equals(element));
        if (from < 0)
            return;
        var sight = _scroll.GetGlobalRect();
        if (at < sight.Position.Y + 12 || at > sight.End.Y - 12)
            _scroll.ScrollVertical += at < sight.Position.Y + 12 ? -14 : 14;
        var y = at - _canvas.GlobalPosition.Y;
        // Each reaches down over what's folded out of it, to the next.
        float Top(int i) => i < rows.Count ? _places[rows[i].At].Position.Y : _places[Math.Min(_places.Length - 1, LastOf(rows[^1].At))].End.Y;
        var to = Enumerable.Range(0, rows.Count).Count(i => (Top(i) + Top(i + 1)) / 2 < y);
        _dragged = (element, to > from ? to - 1 - from : to - from);
        if (_line is null)
            _canvas.AddChild(_line = new ColorRect { Color = new Color(0.55f, 0.75f, 1), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 1 });
        _line.Visible = true;
        (_line.Position, _line.Size) = (new Vector2(_places[rows[0].At].Position.X, Top(to) - 1), new Vector2(_places[rows[0].At].Size.X, 2));
    }

    /// <summary>The last row of what's in the same element as a row that starts one.</summary>
    private int LastOf(int row)
    {
        var last = row;
        while (last + 1 < _rows.Count && _rows[last + 1].Kind is not FormRowKind.Add && !_rows[last + 1].Field.Path.IsRoot && _rows[last + 1].Field.Path.IsIn(_rows[row].Field.Path))
            last++;
        return last;
    }

    /// <summary>Lets go of the element that's being dragged, where it is, or with false, leaves it where it was.</summary>
    internal void Drop(bool moves)
    {
        var dragged = _dragged;
        _dragged = null;
        if (_line is not null)
            _line.Visible = false;
        if (moves && dragged is { By: not 0 } to)
            MoveElement(to.Element, to.By);
        else if (dragged is { } still)
            _views.GetValueOrDefault(still.Element.Text)?.Light();
    }

    /// <summary>Starts on a field that isn't set: makes an object with what it can't be without, adds a list's first, turns a switch on, and gives any other its row, to type or pick in.</summary>
    internal void Start(FormField field, Control under)
    {
        switch (field.Type!.Kind)
        {
            case FieldKind.Switch:
                _now!.Rows.Reveal(field.Path);
                Set(field, JsonValue.Create(true));
                break;
            case FieldKind.List or FieldKind.Map:
                Add(field, under);
                break;
            case FieldKind.Object when !FormRows.IsCompact(field.Type):
                WithKind(field.Type, under, (kind, link) =>
                {
                    if (Try(field.Path, () => Form.Make(field.Path, kind, link)))
                        GoIn(field.Path);
                });
                break;
            case FieldKind.Object when FormEdits.AsksFirst(field.Type) is { Targets: { } targets }:
                GoTo(field.Path);
                PickLink(targets, Focused ?? under, pick => Link(field, pick), "", null, null);
                break;
            case FieldKind.Link:
                GoTo(field.Path);
                PickLink(Form.TargetsAt(field), Focused ?? under, pick => Link(field, pick), "", null, null);
                break;
            default:
                GoTo(field.Path);
                break;
        }
    }

    /// <summary>The editor that has the keys, for a list to open under.</summary>
    private Control? Focused => _views.Values.FirstOrDefault(v => v.Stops.Any(s => s.HasFocus()))?.Editor?.Control;

    /// <summary>Goes to the first field in something just made, or with none, to itself.</summary>
    private void GoIn(FieldPath path)
    {
        _now!.Rows.Open(path);
        GoTo(path);
        var at = _rows.ToList().FindIndex(r => r.Kind == FormRowKind.Nest && r.Field.Path.Equals(path));
        for (var i = at + 1; at >= 0 && i < _rows.Count && _rows[i].Field.Path.IsIn(path); i++)
        {
            // What there's still to say comes first.
            if (_rows[i].Kind is FormRowKind.Value or FormRowKind.Compact && !Form.IsKey(_rows[i].Field.Path) && Focus(i, 1))
                break;
        }
    }

    /// <summary>Adds to a list or a map, once what's added is picked where there's something to pick.</summary>
    /// <param name="several">Whether the list to pick from stays up for another, as a shop's stock is filled, until it's left.</param>
    internal void Add(FormField list, Control under, bool several = false)
    {
        if (list.Type is not { } type)
            return;
        if (type.Kind == FieldKind.Map)
        {
            if (type.Key!.Targets is { } keys)
            {
                PickLink(keys, under, pick => Added(() => Form.AddEntry(list.Path, pick.Id.ToString(), pick)), "", null, null, id => list.Value is JsonObject map && map.ContainsKey(id.ToString()));
                return;
            }
            Offer(new PickOffer("What it's under", text => (text.Length == 0 ? [] : [new PickItem(text, text, "")], text.Length == 0 ? 0 : 1), key => Added(() => Form.AddEntry(list.Path, key))), under, "");
            return;
        }
        var element = type.Element!;
        if (several && FormEdits.AsksFirst(element) is { Targets: { } named })
        {
            FieldPath? last = null;
            PickLink(named, under, pick =>
            {
                _now!.Rows.Open(list.Path);
                Try(list.Path, () => last = Form.Add(list.Path, link: pick));
            }, "", null, null, id => type.Keyed is { } keyed && list.Path.Element(id.ToString(), keyed).In(Form.Json) is not null, left: () =>
            {
                // On to what there's to say of the last of them.
                if (last is not null && Form.At(last) is { } added && Form.In(added) is [_, var next, ..])
                    GoTo(next.Path);
            });
            return;
        }
        if (element.Kind == FieldKind.Link)
            PickLink(element.Targets ?? [], under, pick => Added(() => Form.Add(list.Path, link: pick)), "", null, null);
        else
            WithKind(element, under, (kind, link) => Added(() => Form.Add(list.Path, kind, link)));

        void Added(Func<FieldPath> add)
        {
            FieldPath? at = null;
            _now!.Rows.Open(list.Path);
            Try(list.Path, () => at = add());
            if (at is not null)
                GoIn(at);
        }
    }

    internal void ChangeKind(FormRow row, Control under)
    {
        var field = row.Field;
        OfferKinds(field.Type!, under, field.Value?[field.Type!.KindField!]?.ToString(), (kind, link) =>
        {
            if (Try(field.Path, () => Form.SetKind(field.Path, kind!, link)))
                GoIn(field.Path);
        });
    }

    // ---- Picking ---------------------------------------------------------------------------------------------------------

    /// <summary>Asks which kind something new is to be, where it may be several, then for the link it can't be without, where it has one.</summary>
    private void WithKind(FieldType type, Control under, Action<string?, LinkPick?> then)
    {
        if (type.Kinds.Count > 0)
            OfferKinds(type, under, null, then);
        else
            WithLink(type, null, under, then);
    }

    private void OfferKinds(FieldType type, Control under, string? current, Action<string?, LinkPick?> then)
    {
        var items = Form.KindsFor(type).Select(k => new PickItem(k.Value, k.Label, k.Description ?? "")).ToList();
        Offer(new PickOffer("What kind", text => WordEditor.Match(items, text), kind => WithLink(type, kind, under, then)) { Current = current }, under, "");
    }

    private void WithLink(FieldType type, string? kind, Control under, Action<string?, LinkPick?> then)
    {
        if (type.Kind == FieldKind.Object && FormEdits.AsksFirst(type, kind) is { Targets: { } targets })
            PickLink(targets, under, pick => then(kind, pick), "", null, null);
        else
            then(kind, null);
    }

    private (PluginCatalog? Of, string Types, RecordId Near, LinkSearch? Search) _links;

    /// <summary>Offers the records a link may name, and to make one.</summary>
    /// <param name="cleared">What picking none does, or null where there has to be one.</param>
    /// <param name="isTaken">Which can't be picked, as they're there already.</param>
    /// <param name="left">What's done once the list is left, for one that stays up to pick several from; null for one that goes as one's picked.</param>
    internal void PickLink(IReadOnlyList<string> types, Control under, Action<LinkPick> picked, string typed, string? current, Action? cleared, Func<RecordId, bool>? isTaken = null, Action? left = null)
    {
        var session = Form.Session;
        var (key, near) = (string.Join(' ', types), Form.Record);
        // Kept while the records are as they are, as one for thousands of scenes takes a moment to make.
        if (_links.Of != session.Catalog || _links.Types != key || _links.Near != near)
            _links = (session.Catalog, key, near, new LinkSearch(session.Catalog, types, near));
        var search = _links.Search!;
        // What has no name to go by is best seen.
        var isModels = types.All(t => t is RecordTypes.Scene or RecordTypes.Actor);
        var makes = types.FirstOrDefault(t => RecordTypes.TryInfo(t) is { Class: not null, Singleton: false });
        Offer(new PickOffer($"Find {FieldWords.Either(types)} by name, text or ID", text =>
        {
            var found = search.Find(text, PickList.Most(text), out var count);
            return ([.. found.Select(c => new PickItem(c.Id.ToString(), c.Name, c.Detail, isModels ? c.Id : RecordNames.PictureOf(session.Catalog, c.Id), isTaken?.Invoke(c.Id) == true))], count);
        }, id => picked(RecordId.Parse(id)))
        {
            Current = string.IsNullOrEmpty(current) ? null : current,
            Cleared = cleared,
            Left = left,
            Make = makes is null || session.Mod is not { } mod ? null : new MakeOffer(FieldWords.TypeName(makes), $"{mod.Id}:{makes}/", name => RecordNames.KeyFor(session.Plugins, mod.Id, makes, name), (name, id, from) =>
            {
                if (RecordId.TryParse($"{mod.Id}:{makes}/{id}", out var made, out var error))
                    picked(new LinkPick(made, name, from is not null && RecordId.TryParse(from, out var original) && original.Type == makes ? original : null));
                else
                    Said?.Invoke(id.Length == 0 ? "A new record needs an ID, of letters and digits." : $"{id} can't be a record's ID: {error}");
            }),
        }, under, typed, isModels);
    }

    /// <summary>
    /// Opens a list to pick from under a control, once whatever led to it is over: the list before it going away, or the click. Where it was opened from has the keys again once it's gone.
    /// </summary>
    /// <param name="isModels">Whether what it offers is scenes or actors, to show each.</param>
    internal void Offer(PickOffer offer, Control under, string typed, bool isModels = false) =>
        Callable.From(() =>
        {
            // Someone typing on the field goes on typing in the list.
            if (_list is { } open && IsInstanceValid(open) && open.Visible && open.GetParent() == under)
            {
                open.Type(typed);
                return;
            }
            if (!IsInstanceValid(under) || !under.IsInsideTree())
                return;
            _list = new PickList(offer, id => Picture(id, 112)) { Models = isModels ? Form.Session.Plugins : null };
            _list.Open(under, typed);
        }).CallDeferred();

    private PickList? _list;

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete)
            return;
        // A page's controls that never had a place, as its record wasn't there, aren't in the tree to go with it.
        foreach (var panel in Panels.Values.Where(p => IsInstanceValid(p.Control) && p.Control.GetParent() is null))
            panel.Control.Free();
    }

    // ---- The menu --------------------------------------------------------------------------------------------------------

    private enum Pick
    {
        Open,
        OpenKey,
        SetBack,
        Clear,
        Remove,
        Duplicate,
        Up,
        Down,
        Kind,
        Rename,
        CopyPath,
    }

    /// <summary>The record that a map's value is under, as a sheet's level in a skill is, or null.</summary>
    internal RecordId? KeyOf(FormField field) => field.Path.Parent is { } parent && Form.At(parent)?.Type is { Kind: FieldKind.Map, Key.Kind: FieldKind.Link } && RecordId.TryParse(field.Name, out var id) ? id : null;

    /// <summary>What would put a link to nothing right, where needing another mod would: what to call that, and doing it.</summary>
    internal (string Text, Action Do)? FixOf(FormField field)
    {
        if (!CanChange || field.Type?.Kind != FieldKind.Link || !RecordId.TryParse(FieldText.Of(field.Value, field.Type), out var id) || ModDetails.Lacking(Form.Session, id) is not { } mod)
            return null;
        return ($"Have the mod need {mod.Name}", () => Try(field.Path, () => new ModDetails(Form.Session).Need(mod.Id, true)));
    }

    /// <summary>What can be done with a row, at the mouse or under a button.</summary>
    internal void ShowMenu(FormRow row, Control? under)
    {
        var (field, menu) = (row.Field, new PopupMenu());
        // A page's section is the whole of something whose fields are in others too, so it's said what that is.
        var whole = row.Kind == FormRowKind.Section ? $" the whole {field.Label.ToLowerInvariant()}" : null;
        var isElement = field.Path.Parent is { } parent && Form.At(parent)?.Type?.Kind is FieldKind.List or FieldKind.Map;
        void Item(Pick pick, string text, bool enabled = true, string? tooltip = null)
        {
            menu.AddItem(text, (int)pick);
            menu.SetItemDisabled(menu.ItemCount - 1, !enabled);
            menu.SetItemTooltip(menu.ItemCount - 1, tooltip ?? "");
        }
        if (field.Type?.Kind == FieldKind.Link && field.IsSet)
            Item(Pick.Open, $"Open {Form.Words.Link(FieldText.Of(field.Value, field.Type))}");
        else if (KeyOf(field) is { } key)
            Item(Pick.OpenKey, $"Open {Form.Words.Link(key.ToString())}");
        if (CanChange)
        {
            if (Form.Mark(field.Path) is { } mark && field.Path.At is null)
                Item(Pick.SetBack, whole is not null ? $"Set{whole} back" : mark.IsWithin ? "Set everything in it back" : "Set back to what's beneath");
            if (isElement)
            {
                Item(Pick.Remove, "Take out\tDel");
                if (field.Path.Parent is { } list && Form.At(list)!.Type!.Kind == FieldKind.List)
                    Item(Pick.Duplicate, "Duplicate\tCtrl+D");
                if (Form.CanMove(field.Path))
                {
                    var cost = Form.CostOfMoving(field.Path) is null ? "" : ", writing the whole list";
                    const string why = "The list is another plugin's, which a mod edits piece by piece so that other mods' changes to it stay. Moving one of its own pieces can't be said so: the mod says the list whole instead, and what other mods do to it is lost.";
                    Item(Pick.Up, $"Move up{cost}\tAlt+Up", tooltip: cost.Length == 0 ? null : PickList.Wrapped(why));
                    Item(Pick.Down, $"Move down{cost}\tAlt+Down", tooltip: cost.Length == 0 ? null : PickList.Wrapped(why));
                }
                if (field.Path.Parent is { } keyed && Form.At(keyed)!.Type!.Keyed is { Positional: true } && CanRename(field.Path))
                    Item(Pick.Rename, "Rename…", Form.Naming(field.Path).Count == 0, "Only while no other record names it");
            }
            else if (CanRemove(field) || field.IsSet && !field.IsRequired && !Form.IsKey(field.Path) && !Form.Part.Equals(field.Path))
            {
                Item(Pick.Clear, whole is not null ? $"Take out{whole}" : "Clear");
            }
            if (field.Type is { Kinds.Count: > 0 } && field.IsSet)
                Item(Pick.Kind, "Make it another kind…");
        }
        Item(Pick.CopyPath, $"Copy its JSON name, {PluginCatalog.Truncate(field.Path.Text, 60)}");
        menu.IdPressed += id =>
        {
            switch ((Pick)(int)id)
            {
                case Pick.Open when RecordId.TryParse(FieldText.Of(field.Value, field.Type!), out var target):
                    Open(target);
                    break;
                case Pick.OpenKey:
                    Open(KeyOf(field)!.Value);
                    break;
                case Pick.SetBack:
                    SetBack(row);
                    break;
                case Pick.Clear:
                    Set(field, null);
                    break;
                case Pick.Remove:
                    Remove(row);
                    break;
                case Pick.Duplicate:
                    Duplicate(field.Path);
                    break;
                case Pick.Up or Pick.Down:
                    MoveElement(field.Path, (Pick)(int)id == Pick.Up ? -1 : 1);
                    break;
                case Pick.Kind:
                    ChangeKind(row, _views.GetValueOrDefault(row.Key) is { } view ? view : this);
                    break;
                case Pick.Rename:
                    GoTo(field.Path.Field(Form.At(field.Path.Parent!)!.Type!.Keyed!.Keys[0]));
                    break;
                case Pick.CopyPath:
                    DisplayServer.ClipboardSet(field.Path.Text);
                    break;
            }
        };
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I(under is null ? DisplayServer.MouseGetPosition() : (Vector2I)under.GetScreenPosition() + new Vector2I(0, (int)under.Size.Y), Vector2I.Zero));
    }

    // ---- Dropping --------------------------------------------------------------------------------------------------------

    /// <summary>Puts a record in the link at a point in the window, if there's one that takes it: a tab that's dragged here is its record.</summary>
    public bool DropAt(Vector2 inWindow, RecordId record) => LinkAt(inWindow, record)?.Drop(record) == true;

    /// <summary>The link at a point in the window that takes a record, or null.</summary>
    public RecordButton? LinkAt(Vector2 inWindow, RecordId record) => IsVisibleInTree() && _scroll.GetGlobalRect().HasPoint(inWindow)
        ? _views.Values.SelectMany(v => v.Links).FirstOrDefault(l => l.GetGlobalRect().HasPoint(inWindow) && l.Takes(record)) : null;
}
