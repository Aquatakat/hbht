using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>One of a <see cref="PictureGrid"/>.</summary>
/// <param name="Id">What's pictured.</param>
/// <param name="Name">What's written under it: its number, for what has no name.</param>
/// <param name="Use">What it is, under that.</param>
/// <param name="IsTaken">Whether it's shown and can't be chosen.</param>
public sealed record PictureCell(RecordId Id, string Name, AssetUse Use, bool IsTaken = false);

/// <summary>
/// A list as a grid of pictures, with what each is under it. It draws only what's in sight, so it's as quick with thousands, and asks for those pictures first (<see cref="Pictures"/>). One is chosen with
/// the mouse or the arrow keys, opened, dragged and right-clicked, as a row of a list is. Ctrl with the wheel makes the pictures larger and smaller, as does a <see cref="PictureSizer"/>.
/// </summary>
public sealed partial class PictureGrid : Control
{
    private const float Gap = 3, Margin = 4;
    private const int LineSize = 12;

    private static readonly Color Chosen = new(0.45f, 0.66f, 1), Over = new(1, 1, 1, 0.12f), Dim = new(1, 1, 1, 0.55f), Plain = new(0.9f, 0.9f, 0.9f);

    private readonly VScrollBar _bar = new() { Step = 1 };
    private IReadOnlyList<PictureCell> _cells = [];
    private IReadOnlyList<RecordId> _ids = [];
    private int _chosen = -1, _over = -1, _pressed = -1;
    private Pictures? _pictures;
    private int _size = PictureSizes.Default;

    public PictureGrid()
    {
        ClipContents = true;
        FocusMode = FocusModeEnum.All;
        _bar.ValueChanged += _ => Look();
        _bar.Scrolling += () => IsScrolling = true;
        AddChild(_bar);
        Resized += Fit;
        VisibilityChanged += Look;
        MouseExited += () => Hover(-1);
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    /// <summary>Whether one's bar is held, which isn't something drawing is to wait for, as what it comes to is what's wanted.</summary>
    public static bool IsScrolling { get; private set; }

    /// <summary>One was chosen, with a click once that's over or with the keys, and whether Ctrl was held with it.</summary>
    public event Action<RecordId, bool>? Picked;

    /// <summary>One was double-clicked, or Enter pressed on it.</summary>
    public event Action<RecordId>? Activated;

    /// <summary>One was right-clicked.</summary>
    public event Action<RecordId>? MenuWanted;

    /// <summary>Whoever's at it made the pictures another size.</summary>
    public event Action<int>? Sized;

    /// <summary>The pictures are another size, whoever made them so.</summary>
    public event Action? SizeSet;

    /// <summary>Whether a press that's let go picks what's under it only if it wasn't dragged, and one can be. Off where there's nowhere to drag it to.</summary>
    public bool Drags { get; init; } = true;

    /// <summary>What's called what, for the name a drag has at the mouse.</summary>
    public Func<RecordId, string> NameOf { get; init; } = id => id.ToString();

    public IReadOnlyList<PictureCell> Cells => _cells;

    /// <summary>The one that's chosen, or null.</summary>
    public RecordId? Current => _chosen >= 0 && _chosen < _cells.Count ? _cells[_chosen].Id : null;

    /// <summary>Where the one that's chosen is among them, or -1. It tells two of one picture apart.</summary>
    public int At => _chosen < _cells.Count ? _chosen : -1;

    /// <summary>How large the pictures are, in pixels: one of a few sizes.</summary>
    public int PictureSize
    {
        get => _size;
        set
        {
            value = PictureSizes.Nearest(value);
            if (_size == value)
                return;
            // What's in sight stays so.
            var first = Shape.InSight((float)_bar.Value).First;
            _size = value;
            Fit();
            _bar.Value = Shape.Showing(_chosen >= 0 ? _chosen : first, Shape.At(first).Y);
            SizeSet?.Invoke();
        }
    }

    /// <summary>Makes the pictures another size, as whoever's at it asks.</summary>
    public void Resize(int size)
    {
        PictureSize = size;
        Sized?.Invoke(_size);
    }

    /// <summary>How tall all of it is.</summary>
    public float Tall => Shape.Total;

    /// <summary>Shows others. It stays scrolled where it is, and what's chosen stays while it's there.</summary>
    public void Show(IReadOnlyList<PictureCell> cells, bool fromTop = false)
    {
        var chosen = Current;
        (_cells, _ids) = (cells, [.. cells.Select(c => c.Id)]);
        (_chosen, _over, _pressed) = (chosen is { } id ? IndexOf(id) : -1, -1, -1);
        // A texture of a few pixels is shown larger with them sharp.
        TextureFilter = cells.Any(c => c.Id.Type is RecordTypes.Image or RecordTypes.Texture) ? TextureFilterEnum.Nearest : TextureFilterEnum.Linear;
        Fit();
        if (fromTop)
            _bar.Value = 0;
    }

    /// <summary>Chooses one, or none, without telling of it, and has it in sight.</summary>
    public bool Choose(RecordId? id) => ChooseAt(id is { } one ? IndexOf(one) : -1);

    /// <summary>Chooses the one at a place among them.</summary>
    public bool ChooseAt(int at)
    {
        _chosen = at;
        if (_chosen >= 0)
            _bar.Value = Shape.Showing(_chosen, (float)_bar.Value);
        QueueRedraw();
        return _chosen >= 0;
    }

    /// <summary>Goes a step from the one that's chosen, over any that can't be. Returns whether it went anywhere.</summary>
    public bool Go(GridStep step)
    {
        var (to, shape) = (_chosen, Shape);
        do
        {
            var next = shape.Go(to, step);
            if (next == to || next < 0)
                return false;
            to = next;
        }
        while (_cells[to].IsTaken);
        Choose(_cells[to].Id);
        return true;
    }

    private int IndexOf(RecordId id)
    {
        for (var i = 0; i < _ids.Count; i++)
        {
            if (_ids[i] == id)
                return i;
        }
        return -1;
    }

    // ---- Laying out and drawing ------------------------------------------------------------------------------------------

    private GridShape Shape => new(_cells.Count, Math.Max(1, Size.X - _bar.Size.X), Math.Max(1, Size.Y), Side + 2 * Gap, Side + 2 * Gap + NameHeight + LineHeight + 2);

    /// <summary>How large a picture is here: as it's asked to be, or less where the grid isn't as wide as that.</summary>
    private int Side => Math.Clamp((int)(Size.X - _bar.Size.X - 2 * Gap), 32, _size);

    private Font Font => GetThemeDefaultFont();
    private int NameSize => GetThemeDefaultFontSize();
    private float NameHeight => Font.GetHeight(NameSize);
    private float LineHeight => Font.GetHeight(LineSize);

    private void Fit()
    {
        var width = _bar.GetCombinedMinimumSize().X;
        _bar.Position = new Vector2(Size.X - width, 0);
        _bar.Size = new Vector2(width, Size.Y);
        var shape = Shape;
        _bar.MaxValue = shape.Total;
        _bar.Page = Math.Min(shape.Height, shape.Total);
        _bar.Visible = shape.MostScroll > 0;
        Look();
    }

    /// <summary>Asks for the pictures that are in sight now.</summary>
    private void Look()
    {
        QueueRedraw();
        if (!IsInsideTree() || _pictures is null)
            return;
        if (!IsVisibleInTree() || _cells.Count == 0)
        {
            _pictures.Leave(this);
            return;
        }
        var (first, count) = Shape.InSight((float)_bar.Value);
        _pictures.Want(this, _ids, first, count, _size);
    }

    public override void _EnterTree()
    {
        _pictures = Pictures.For(this);
        if (_pictures is not null)
            _pictures.Came += OnCame;
        Look();
    }

    public override void _ExitTree()
    {
        if (_pictures is null)
            return;
        _pictures.Came -= OnCame;
        _pictures.Leave(this);
        _pictures = null;
    }

    private void OnCame(RecordId id) => QueueRedraw();

    public override void _Process(double delta)
    {
        if (IsScrolling && !Input.IsMouseButtonPressed(MouseButton.Left))
            IsScrolling = false;
    }

    public override void _Draw()
    {
        var (shape, scroll) = (Shape, (float)_bar.Value);
        var (first, count) = shape.InSight(scroll);
        var (font, side) = (Font, Side);
        for (var i = first; i < first + count; i++)
        {
            var cell = _cells[i];
            var (x, y, width) = shape.At(i);
            var at = new Rect2(MathF.Round(x), MathF.Round(y - scroll), MathF.Round(x + width) - MathF.Round(x), shape.CellHeight);
            if (i == _chosen)
                DrawRect(at.Grow(-1), Chosen with { A = HasFocus() ? 0.32f : 0.2f });
            else if (i == _over)
                DrawRect(at.Grow(-1), Over);
            var picture = new Rect2(MathF.Round(at.Position.X + (at.Size.X - side) / 2), at.Position.Y + Gap, side, side);
            DrawRect(picture, PictureStudio.Behind);
            DrawPicture(cell, picture, font);
            if (cell.IsTaken)
                DrawRect(picture, new Color(0.12f, 0.12f, 0.14f, 0.7f));
            if (i == _chosen)
                DrawRect(picture.Grow(0.5f), Chosen, filled: false, width: 1);
            var (left, across) = (at.Position.X + Margin, at.Size.X - 2 * Margin);
            DrawString(font, new Vector2(left, picture.End.Y + 1 + font.GetAscent(NameSize)), Cut(font, cell.Name, across, NameSize), HorizontalAlignment.Center, across, NameSize, cell.Use.What.Length > 0 ? Dim : Plain);
            // How many more it is isn't cut off with what doesn't fit.
            var more = cell.Use.More == 0 ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $" +{cell.Use.More:N0}");
            var line = Cut(font, cell.Use.What, across - font.GetStringSize(more, fontSize: LineSize).X, LineSize) + more;
            DrawString(font, new Vector2(left, picture.End.Y + 1 + NameHeight + font.GetAscent(LineSize)), line, HorizontalAlignment.Center, across, LineSize, cell.IsTaken ? Dim : Plain);
        }
    }

    private void DrawPicture(PictureCell cell, Rect2 into, Font font)
    {
        var (picture, why) = _pictures?.Of(cell.Id, _size) ?? (null, null);
        if (picture is not null)
        {
            var (size, side) = (picture.GetSize(), into.Size.X);
            // A model's is drawn for the place. A texture's pixels are made larger in whole steps, and a large image is made smaller.
            var by = cell.Id.Type is RecordTypes.Scene or RecordTypes.Actor ? side / size.X : Math.Max(size.X, size.Y) is var longest && longest > side ? side / longest : MathF.Floor(side / longest);
            DrawTextureRect(picture, new Rect2((into.Position + (into.Size - size * by) / 2).Round(), size * by), tile: false);
            return;
        }
        if (why is null)
            return;
        var lines = why.Split(' ').Aggregate(new List<string> { "" }, (all, word) =>
        {
            if (all[^1].Length + word.Length > 10)
                all.Add(word);
            else
                all[^1] = $"{all[^1]} {word}".Trim();
            return all;
        });
        for (var n = 0; n < lines.Count; n++)
            DrawString(font, new Vector2(into.Position.X, into.GetCenter().Y + (n - lines.Count / 2f) * LineHeight + font.GetAscent(LineSize)), lines[n], HorizontalAlignment.Center, into.Size.X, LineSize, Dim);
    }

    private static string Cut(Font font, string text, float width, int size)
    {
        if (text.Length == 0 || font.GetStringSize(text, fontSize: size).X <= width)
            return text;
        var (low, high) = (0, text.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (font.GetStringSize(text[..middle].TrimEnd() + "…", fontSize: size).X <= width)
                low = middle;
            else
                high = middle - 1;
        }
        return text[..low].TrimEnd() + "…";
    }

    // ---- The mouse and the keys ------------------------------------------------------------------------------------------

    private int IndexAt(Vector2 at) => at.Y < 0 || at.Y >= Size.Y ? -1 : Shape.Over(at.X, at.Y + (float)_bar.Value);

    private void Hover(int index)
    {
        if (_over == index)
            return;
        _over = index;
        QueueRedraw();
    }

    public override string _GetTooltip(Vector2 atPosition)
    {
        if (IndexAt(atPosition) is not (>= 0 and var i))
            return "";
        var cell = _cells[i];
        return cell.Use.What.Length == 0 ? cell.Id.ToString() : $"{PickList.Wrapped(cell.Use.Line)}\n{cell.Id}";
    }

    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion move:
                Hover(IndexAt(move.Position));
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                var up = wheel.ButtonIndex == MouseButton.WheelUp;
                if (wheel.CtrlPressed)
                {
                    Resize(PictureSizes.Next(_size, up));
                }
                else
                {
                    _bar.Value += (up ? -1 : 1) * Shape.CellHeight / 2 * (wheel.Factor > 0 ? wheel.Factor : 1);
                }
                Hover(IndexAt(wheel.Position));
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
                if (FocusMode != FocusModeEnum.None)
                    GrabFocus();
                _pressed = IndexAt(press.Position);
                if (_pressed < 0 || _cells[_pressed].IsTaken)
                    break;
                ChooseAt(_pressed);
                if (press.DoubleClick)
                {
                    _pressed = -1;
                    Activated?.Invoke(Current!.Value);
                }
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } let:
                // Once it's let go: one that's dragged away opens nothing, as that might take the place of the map it's dragged to.
                var index = _pressed;
                _pressed = -1;
                if (index >= 0 && index == _chosen && !_cells[index].IsTaken)
                    Picked?.Invoke(_cells[index].Id, let.CtrlPressed);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } menu when IndexAt(menu.Position) is >= 0 and var on:
                ChooseAt(on);
                MenuWanted?.Invoke(_cells[on].Id);
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Enter or Key.KpEnter, Echo: false } when Current is { } open:
                Activated?.Invoke(open);
                break;
            case InputEventKey { Pressed: true } key when StepOf(key) is { } step:
                if (Go(step) && Current is { } to)
                    Picked?.Invoke(to, false);
                break;
            default:
                return;
        }
        AcceptEvent();
    }

    /// <summary>Which way a key goes, or null for one that doesn't.</summary>
    public static GridStep? StepOf(InputEventKey key) => key.CtrlPressed || key.AltPressed || key.ShiftPressed ? null : key.Keycode switch
    {
        Key.Left => GridStep.Left,
        Key.Right => GridStep.Right,
        Key.Up => GridStep.Up,
        Key.Down => GridStep.Down,
        Key.Pageup => GridStep.PageUp,
        Key.Pagedown => GridStep.PageDown,
        Key.Home => GridStep.First,
        Key.End => GridStep.Last,
        _ => null,
    };

    public override Variant _GetDragData(Vector2 atPosition)
    {
        if (!Drags || _pressed < 0 || Current is not { } id)
            return default;
        _pressed = -1;
        SetDragPreview(RecordButton.Preview(NameOf(id)));
        return RecordButton.DataOf(id);
    }
}
