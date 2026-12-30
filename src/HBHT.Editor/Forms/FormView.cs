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
public partial class FormView : VBoxContainer, IFormRuler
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

    private readonly HBoxContainer _bar = new();
    private readonly HFlowContainer _closed = new();
    private readonly LineEdit _search = new() { PlaceholderText = "Find a field or a value", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(90, 0) };
    private readonly CheckBox _all = new() { Text = "Every field", TooltipText = "Show the fields that aren't set with the rest, instead of by name at the end of each section", FocusMode = FocusModeEnum.None };
    private readonly Label _why = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(100, 0), Modulate = new Color(1, 1, 1, 0.7f) };
    private readonly Button _new = new() { Text = "New mod…" }, _open = new() { Text = "Open mod…" };
    private readonly ScrollContainer _scroll = new() { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly Control _canvas = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
    private readonly Dictionary<string, FormRowView> _views = [];
    private readonly Dictionary<(RecordId Record, string? Part), Kept> _kept = [];
    private IReadOnlyList<FormRow> _rows = [];
    // Where each of them goes.
    private FormFlow _flow;
    private Kept? _now;
    private bool _placing, _trying;
    private FormRowView? _hovered;

    public FormView()
    {
        _flow = new FormFlow([], 0, this);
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
        _canvas.Draw += DrawGuides;
        _scroll.Resized += Place;
        // The search is as wide as what's typed in it needs, with its tick beside it.
        Resized += () => _search.CustomMinimumSize = new Vector2(Math.Clamp(Size.X - _all.GetCombinedMinimumSize().X - 8, 90, FormColumns.Widest), 0);
    }

    private float _laidOut;

    /// <summary>For a page of its own, how it lays a record out; null for a form made from the record's type.</summary>
    public Func<RecordForm, FormLayout>? Layout { get; init; }

    /// <summary>Which fields of what it's of it leaves out: those its page shows another way.</summary>
    public Func<FormField, bool>? Without { get; init; }

    /// <summary>Which fields are folded up as a record is first shown, however much room there is: those its page shows another way as well.</summary>
    public Func<FormField, bool>? StartsFolded { get; init; }

    /// <summary>For a page that shows some of what's in the record by itself: goes to what's just been added, and says whether it does.</summary>
    public Func<FieldPath, bool>? GoesTo { get; set; }

    /// <summary>The page's own controls, by what its layout calls them. They're put in the form as it's shown, where there's a place for them.</summary>
    public Dictionary<string, FormPanel> Panels { get; } = [];

    /// <summary>What a table's column that isn't a field says of an element, and more about it for a tooltip, by the column's title.</summary>
    public Func<FormField, string, (string Text, string? Tooltip)>? Facts { get; init; }

    /// <summary>What's typed and not yet the records', the window's.</summary>
    public TypedFields Typed { get; set; } = new();

    private Dictionary<string, (string? Text, string? Error)> TypedHere => Typed.Of(Form.Record);

    /// <summary>A link was followed.</summary>
    public event Action<RecordId>? Opened;

    /// <summary>A Lua file was to be opened at a function of it.</summary>
    public event Action<RecordId, string>? OpenedAt;

    /// <summary>With no mod open, one's wanted to change this in: a new one, or one there is.</summary>
    public event Action<bool>? ModWanted;

    /// <summary>Undo, or redo, was pressed with nothing typed to take back, so it's the mod's that's meant.</summary>
    public event Action<bool>? UndoPressed;

    /// <summary>Escape was pressed with nothing typed to put back: for a page that has somewhere else for the keys to go.</summary>
    public event Action? Done;

    /// <summary>Something's to be said of what was just done.</summary>
    public event Action<string>? Said;

    /// <summary>The record's object has another name, as a map object that's been renamed does.</summary>
    public event Action<FieldPath>? ElementRenamed;

    /// <summary>Whether it has the search over it. Without, it's only the rows.</summary>
    public bool HasSearch { get; set; } = true;

    public RecordForm Form => _now!.Rows.Form;

    public bool CanChange => _now is not null && Form.WhyNot is null;

    private float RowWidth => _canvas.Size.X;

    private FormPlace PlaceOf(int row) => _flow.Spots[row].Place;

    // ---- Showing ---------------------------------------------------------------------------------------------------------

    /// <summary>Shows a record, as it was left if it's been shown before, or the one that's shown as it is now.</summary>
    /// <param name="part">For a part of the record, a node of a script say, where it is.</param>
    public void Show(ModSession session, RecordId record, FieldPath? part = null)
    {
        var shows = (record, part?.Text);
        if (_now is { } was && _shown == shows && was.Rows.Form.Session == session)
        {
            Refresh();
            return;
        }
        if (_now is not null)
        {
            CommitTyping();
            Typed.ForgetSaid();
            _now.Scroll = _scroll.ScrollVertical;
        }
        if (!_kept.TryGetValue(shows, out _now) || _now.Rows.Form.Session != session)
        {
            var form = part is null ? new RecordForm(session, record) : new RecordForm(session, record, part);
            _kept[shows] = _now = new Kept(new FormRows(form) { ShowsAll = _all.ButtonPressed, Layout = Layout, Without = Without, StartsFolded = StartsFolded });
            _now.Rows.OpenSome();
        }
        _shown = shows;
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

    private (RecordId Record, string? Part)? _shown;

    /// <summary>Has the forms of what's been renamed be of what it's called now, folded out and scrolled as they were.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    internal void Rename(Func<RecordId, RecordId?> now)
    {
        var renamed = _kept.Where(k => now(k.Key.Record) is not null).ToList();
        foreach (var (key, _) in renamed)
            _kept.Remove(key);
        foreach (var (key, kept) in renamed)
        {
            var (record, was) = (now(key.Record)!.Value, kept.Rows.Form);
            var form = key.Part is null ? new RecordForm(was.Session, record) : new RecordForm(was.Session, record, was.Part);
            var rows = new FormRows(form) { Layout = Layout, Without = Without, StartsFolded = StartsFolded };
            rows.Take(kept.Rows, key.Part is null && !was.Part.IsRoot ? PathMoves.Renamed(was.Part, form.Part) : path => path);
            var made = _kept[(record, key.Part)] = new Kept(rows) { Scroll = kept.Scroll };
            if (_now == kept)
                (_now, _shown) = (made, (record, key.Part));
        }
    }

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

    /// <summary>Works out again where each row goes, as one that's typed in may have grown.</summary>
    public void Measure()
    {
        if (_now is null)
            return;
        _flow = new FormFlow(_rows, _laidOut = RowWidth, this);
        _canvas.CustomMinimumSize = new Vector2(0, _flow.Height + 12);
        _canvas.QueueRedraw();
        Place();
    }

    private void DrawGuides()
    {
        foreach (var (x, top, bottom) in _flow.Guides)
            _canvas.DrawLine(new Vector2(x, top), new Vector2(x, bottom), new Color(1, 1, 1, 0.08f));
    }

    /// <summary>A row's box has been left, which may have waited for that to become one of another size.</summary>
    internal void Left(FormRowView view) => Callable.From(() =>
    {
        if (IsInstanceValid(this) && IsInstanceValid(view) && _views.GetValueOrDefault(view.Row.Key) == view)
            Measure();
    }).CallDeferred();

    // ---- What the layout asks (IFormRuler) -------------------------------------------------------------------------------

    private static readonly Font Font = ThemeDB.FallbackFont;

    // How wide the texts are that a form has over and over: names, members and what's short.
    private static readonly Dictionary<(string, FormText), float> Widths = [];

    private Font TextFont => _canvas.GetThemeDefaultFont() ?? Font;

    public float WidthOf(string text, FormText kind)
    {
        if (Widths.TryGetValue((text, kind), out var wide))
            return wide;
        wide = TextFont.GetStringSize(text, HorizontalAlignment.Left, -1, EditorTheme.SizeOf(kind)).X;
        if (text.Length > 40)
            return wide;
        if (Widths.Count > 20000)
            Widths.Clear();
        return Widths[(text, kind)] = wide;
    }

    public float HeightOf(string text, float width, FormText kind) => TextFont.GetMultilineStringSize(text, HorizontalAlignment.Left, width, EditorTheme.SizeOf(kind)).Y;

    string? IFormRuler.TypedIn(FormField field) => TypedAt(field.Path);

    FormSpot? IFormRuler.Held(FormRow row) => _views.GetValueOrDefault(row.Key) is { Editor: TextEditor or LongTextEditor } view && view.Stops.Any(s => s.HasFocus()) ? view.Spot : null;

    float IFormRuler.PanelHeight(string name, float width) => Panels.TryGetValue(name, out var panel) ? panel.HeightAt(width) : 0;

    bool IFormRuler.HasFix(FormRow note) => FixOf(note.Field) is not null;

    // ---- Making the rows in sight ----------------------------------------------------------------------------------------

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
                if (PlaceOf(i).Y < to && PlaceOf(i).Bottom > from && _rows[i].Kind != FormRowKind.Panel)
                    there.Add(_rows[i].Key);
            }
            PlacePanels(from, to);
            // The row that has the keys stays, wherever it's scrolled to, and so does one that a list is open under.
            if (focused.Value is not null)
                there.Add(focused.Key);
            if (_dragged is { } dragged)
                there.Add(dragged.Element.Text);
            if (_picks?.Up is { } list && _views.FirstOrDefault(v => v.Value.IsAncestorOf(list)).Key is { } under)
                there.Add(under);
            foreach (var (key, view) in _views.Where(v => !there.Contains(v.Key)).ToList())
            {
                _views.Remove(key);
                Free(view);
            }
            for (var i = 0; i < _rows.Count; i++)
            {
                var (row, spot) = (_rows[i], _flow.Spots[i]);
                if (!there.Contains(row.Key))
                    continue;
                if (_views.TryGetValue(row.Key, out var view) && view.Signature != FormRowView.SignatureOf(this, row, spot))
                {
                    if (view == focused.Value)
                        refocus = row.Key;
                    Free(view);
                    view = null;
                }
                if (view is null)
                {
                    _views[row.Key] = view = new FormRowView(this, row, spot);
                    _canvas.AddChild(view);
                }
                (view.Position, view.Size) = (new Vector2(spot.Place.X, spot.Place.Y), new Vector2(spot.Place.Width, spot.Place.Height));
                view.Show(row, spot);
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
            panel.Control.Visible = at is { } row && PlaceOf(row).Y < to && PlaceOf(row).Bottom > from;
            if (at is { } i)
                (panel.Control.Position, panel.Control.Size) = (new Vector2(PlaceOf(i).X, PlaceOf(i).Y), new Vector2(PlaceOf(i).Width, PlaceOf(i).Height));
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

    /// <summary>An image small enough for a row, or null for one no plugin has.</summary>
    public Texture2D? Small(RecordId image) => Picture(image, 20);

    public Texture2D? Picture(RecordId image, int height)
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

    /// <summary>What a field that's a place in an animation is changed by, brought into sight, or null for any other field.</summary>
    internal ShareEditor? ShareAt(FieldPath path) => RowTo(path, focus: false)?.Editor as ShareEditor;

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
        var (top, bottom) = (PlaceOf(row).Y, PlaceOf(row).Bottom);
        // With what's said of it under it.
        for (var i = row + 1; i < _rows.Count && _rows[i].Kind == FormRowKind.Note; i++)
            bottom = Math.Max(bottom, PlaceOf(i).Bottom);
        // A title is gone to for what's under it.
        if (_rows[row].Kind is FormRowKind.Section or FormRowKind.Heading)
            bottom = Math.Min(Math.Min(top + 220, top + _scroll.Size.Y), _flow.Height);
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
        // Tab goes as it's read, along a line and on to the next, and the arrows to what's over or under.
        foreach (var i in rows ? _flow.Along(from, direction) : direction > 0 ? Enumerable.Range(from + 1, _rows.Count - from - 1) : Enumerable.Range(0, from).Reverse())
        {
            if (_rows[i].Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Kind || rows && _rows[i].Kind is FormRowKind.Nest or FormRowKind.Section)
            {
                if (Focus(i, direction, column is null ? null : _rows[i].Parts.FirstOrDefault(p => p.Name == column)?.Path))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Gives the keys to the first row that takes them from a place on, sections among them.</summary>
    private void GoOn(int from)
    {
        for (var i = Math.Min(from, _rows.Count); i < _rows.Count; i++)
        {
            if (_rows[i].Kind is FormRowKind.Value or FormRowKind.Compact or FormRowKind.Kind or FormRowKind.Nest or FormRowKind.Section && Focus(i, 1))
                return;
        }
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
                if (!editor.IsTyping)
                    Done?.Invoke();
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
                    Undo(true);
                }
                break;
            case Key.Y when key.CtrlPressed:
            case Key.Z when key.CtrlPressed:
                Undo(false);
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

        void Undo(bool back)
        {
            if (Typed.ForgetSaid())
                Refresh();
            UndoPressed?.Invoke(back);
        }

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
                // Once for a press, or holding it down would empty the list.
                if (!key.Echo)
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

    // What the last key that was typed for an element was, and is now.
    private (FieldPath Was, FieldPath Now)? _renamed;

    /// <summary>
    /// Does something to the record that isn't typing, once what's being typed is taken in: it's kept by its path, which in a plain list is a place, and the gesture may be what puts another element there.
    /// </summary>
    /// <param name="edit">Does it, given where the path is by then, as what was typed may have been another key for what it's in.</param>
    private bool Try(FieldPath path, Action<FieldPath> edit)
    {
        _renamed = null;
        CommitTyping();
        var at = _renamed is var (was, now) ? path.Following(was, now) : path;
        return Edit(at, () => edit(at));
    }

    /// <summary>Does something to the record, and says at the field what's wrong where it can't be done, with what was typed kept.</summary>
    private bool Edit(FieldPath path, Action edit, string? typed = null)
    {
        // Nor while one's being made, as what it shows may take the keys from the field it's of, which would make it again.
        if (_placing || _trying || _now is not { } now)
            return false;
        _trying = true;
        var (typedHere, had) = (TypedHere, Typed.ForgetSaid() | TypedHere.Remove(path.Text));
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

    /// <summary>What's kept by path, what's folded out and what's typed, goes where its element has.</summary>
    private void Follow(Func<string, string?> moved)
    {
        _now!.Rows.Follow(moved);
        Typed.Follow(Form.Record, moved);
    }

    internal void Write(FormField field, string text) => Edit(field.Path, () =>
    {
        if (!Form.IsKey(field.Path))
        {
            Form.Write(field.Path, text);
            return;
        }
        var (was, now) = (field.Path.Parent!, Form.Rename(field.Path.Parent!, text));
        _renamed = (was, now);
        Follow(PathMoves.Renamed(was, now));
        if (Form.Part.Equals(was))
            ElementRenamed?.Invoke(now);
        else
            Refresh();
    }, text);

    internal void Set(FormField field, JsonNode? value) => Try(field.Path, at => Form.Set(at, value));

    internal void Link(FormField field, LinkPick link) => Try(field.Path, at => Form.Link(at, link));

    internal void Open(RecordId id) => Opened?.Invoke(id);

    internal void OpenAt(RecordId file, string function) => OpenedAt?.Invoke(file, function);

    /// <summary>Makes an edit that's of a field and of more besides, as a function made for an op is.</summary>
    internal void Change(FieldPath at, Action edit) => Try(at, _ => edit());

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
        var at = -1;
        if (!Try(row.Field.Path, path =>
        {
            at = FocusedRow;
            Form.Remove(path);
            Follow(PathMoves.Out(path));
        }))
            return;
        Refresh();
        if (at >= 0)
            GoOn(at);
    }

    internal void SetBack(FormRow row) => Try(row.Field.Path, path =>
    {
        // What was being typed may have been what it is beneath.
        if (Form.Mark(path) is not null)
            Form.SetBack(path);
    });

    private void Duplicate(FieldPath path)
    {
        if (!CanChange)
            return;
        var copy = (FieldPath?)null;
        Try(path, at =>
        {
            copy = Form.Duplicate(at);
            if (at.At is not null)
                Follow(PathMoves.After(at));
        });
        if (copy is not null)
            GoTo(copy);
    }

    private void MoveElement(FieldPath path, int by)
    {
        if (!CanChange || !Form.CanMove(path))
            return;
        var (cost, to) = ((string?)null, (FieldPath?)null);
        Try(path, at =>
        {
            cost = Form.CostOfMoving(at);
            to = Form.Move(at, by);
            Follow(PathMoves.To(at, to));
        });
        if (to is null)
            return;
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
        float Top(int i) => i < rows.Count ? PlaceOf(rows[i].At).Y : PlaceOf(LastOf(rows[^1].At)).Bottom;
        var to = Enumerable.Range(0, rows.Count).Count(i => (Top(i) + Top(i + 1)) / 2 < y);
        _dragged = (element, to > from ? to - 1 - from : to - from);
        if (_line is null)
            _canvas.AddChild(_line = new ColorRect { Color = new Color(0.55f, 0.75f, 1), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 1 });
        _line.Visible = true;
        (_line.Position, _line.Size) = (new Vector2(PlaceOf(rows[0].At).X, Top(to) - 1), new Vector2(PlaceOf(rows[0].At).Width, 2));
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
                    FieldPath? made = null;
                    if (!Try(field.Path, at => Form.Make(made = at, kind, link)))
                        return;
                    GoIn(made!);
                    AskForLua(made!);
                }, only: Form.OfferedAt(field.Path));
                break;
            case FieldKind.Object when FormEdits.AsksFirst(field.Type) is { Targets: { } targets }:
                GoTo(field.Path);
                PickLink(targets, Focused ?? under, pick => Link(field, pick), "", null, null, only: Form.OfferedAt(field.Path));
                break;
            case FieldKind.Link:
                GoTo(field.Path);
                PickLink(Form.TargetsAt(field), Focused ?? under, pick => Link(field, pick), "", null, null, only: Form.OfferedAt(field.Path));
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
        if (AskRest(path))
            return;
        var at = _rows.ToList().FindIndex(r => r.Kind == FormRowKind.Nest && r.Field.Path.Equals(path));
        for (var i = at + 1; at >= 0 && i < _rows.Count && _rows[i].Field.Path.IsIn(path); i++)
        {
            // What there's still to say comes first.
            if (_rows[i].Kind is FormRowKind.Value or FormRowKind.Compact && !Form.IsKey(_rows[i].Field.Path) && Focus(i, 1))
                break;
        }
    }

    /// <summary>
    /// Asks for each link that something just made can't be without and hasn't yet, one after another, as an animation is of someone and one of theirs, and a tripwire is made with a flag to set in what it
    /// does: until it has them the game can't read what it's in.
    /// Returns false where it lacks none.
    /// </summary>
    /// <param name="then">What's done once the last is picked.</param>
    public bool AskRest(FieldPath path, Action? then = null)
    {
        if (_now is null || Form.LacksLink(path) is not { } lacks)
            return false;
        GoTo(lacks.Path);
        PickLink(Form.TargetsAt(lacks), Focused ?? this, pick =>
        {
            Link(lacks, pick);
            if (!AskRest(path, then))
                then?.Invoke();
        }, "", null, null, only: Form.OfferedAt(lacks.Path));
        return true;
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
                PickLink(keys, under, pick => Put(at => Form.AddEntry(at, pick.Id.ToString(), pick)), "", null, null, id => list.Value is JsonObject map && map.ContainsKey(id.ToString()));
                return;
            }
            Offer(new PickOffer(type.Element!.Kind == FieldKind.Object ? "What it's called" : "What it's under", text => (text.Length == 0 ? [] : [new PickItem(text, text, "")], text.Length == 0 ? 0 : 1), key => Put(at => Form.AddEntry(at, key))), under, "");
            return;
        }
        var element = type.Element!;
        if (several && FormEdits.AsksFirst(element) is { Targets: { } named })
        {
            FieldPath? last = null;
            PickLink(named, under, pick =>
            {
                _now!.Rows.Open(list.Path);
                Try(list.Path, at => last = Form.Add(at, link: pick));
            }, "", null, null, id => Form.IsInList(list.Path, id), left: () =>
            {
                // On to what there's to say of the last of them.
                if (last is not null && Form.At(last) is { } added && Form.In(added) is [_, var next, ..])
                    GoTo(next.Path);
            });
            return;
        }
        if (element.Kind == FieldKind.Link)
            PickLink(element.Targets ?? [], under, pick => Put(at => Form.Add(at, link: pick)), "", null, null);
        else
            WithKind(element, under, (kind, link) => Put(at => Form.Add(at, kind, link)), id => Form.IsInList(list.Path, id), into: list.Path);

        void Put(Func<FieldPath, FieldPath> add)
        {
            FieldPath? added = null;
            Try(list.Path, at =>
            {
                _now!.Rows.Open(at);
                added = add(at);
            });
            if (added is null)
                return;
            if (GoesTo?.Invoke(added) == true)
                return;
            GoIn(added);
            AskForLua(added);
        }
    }

    internal void ChangeKind(FormRow row, Control under)
    {
        var field = row.Field;
        OfferKinds(field.Type!, under, field.Value?[field.Type!.KindField!]?.ToString(), at: field.Path, then: (kind, link) =>
        {
            FieldPath? changed = null;
            if (!Try(field.Path, at => Form.SetKind(changed = at, kind!, link)))
                return;
            GoIn(changed!);
            AskForLua(changed!);
        });
    }

    /// <summary>Asks a new “Call Lua” which function it's to call, or to make it, as a link's asked for where there has to be one.</summary>
    internal void AskForLua(FieldPath op)
    {
        if (op.In(Form.Json) is JsonObject json && json["op"]?.ToString() == "lua" && json["handler"]?.ToString() is null or "" && _views.GetValueOrDefault(op.Field("handler").Text) is { } row)
            LuaEditor.Pick(this, op, row, "");
    }

    // ---- Picking ---------------------------------------------------------------------------------------------------------

    /// <summary>Asks which kind something new is to be, where it may be several, then for the link it can't be without, where it has one.</summary>
    /// <param name="into">The list it's to go in, if it's to.</param>
    private void WithKind(FieldType type, Control under, Action<string?, LinkPick?> then, Func<RecordId, bool>? isTaken = null, IReadOnlyList<RecordId>? only = null, FieldPath? into = null)
    {
        if (type.Kinds.Count > 0)
            OfferKinds(type, under, null, then, into);
        else
            Picks.WithLink(type, null, under, then, isTaken: isTaken, only: only);
    }

    private void OfferKinds(FieldType type, Control under, string? current, Action<string?, LinkPick?> then, FieldPath? into = null, FieldPath? at = null) =>
        Picks.Kind(type, under, current, (kind, link) => then(kind, link), only: into is null ? null : kind => Form.OfferedFor(into, kind), at: into ?? at);

    private RecordPicks? _picks;

    private RecordPicks Picks => _picks ??= new RecordPicks(() => Form, id => Picture(id, 112), text => Said?.Invoke(text));

    /// <inheritdoc cref="RecordPicks.Link"/>
    internal void PickLink(IReadOnlyList<string> types, Control under, Action<LinkPick> picked, string typed, string? current, Action? cleared, Func<RecordId, bool>? isTaken = null, Action? left = null,
        IReadOnlyList<RecordId>? only = null) => Picks.Link(types, under, picked, typed, current, cleared, isTaken, left, only: only);

    /// <inheritdoc cref="RecordPicks.Offer"/>
    internal void Offer(PickOffer offer, Control under, string typed, bool isModels = false) => Picks.Offer(offer, under, typed, isModels);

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
        return ($"Have the mod need {mod.Name}", () => Try(field.Path, _ => new ModDetails(Form.Session).Need(mod.Id, true)));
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
                if (Form.CanRename(field.Path))
                    Item(Pick.Rename, "Rename…");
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
