using Godot;

namespace HBHT.Editor;

/// <summary>A sound drawn as its shape along its length, with what it goes round, and where it's playing. A click goes to a place in it.</summary>
public sealed partial class SoundCanvas : Control
{
    /// <summary>How many stretches of a sound its shape is of.</summary>
    public const int Parts = 1600;

    private static readonly Color Ground = new(0.1f, 0.11f, 0.13f), Wave = new(0.47f, 0.62f, 0.86f), Round = new(0.95f, 0.72f, 0.3f), Line = new(1, 1, 1, 0.12f), Words = new(1, 1, 1, 0.55f), Now = new(1, 1, 1);

    private IReadOnlyList<(float Least, float Most)> _shape = [];
    private double _seconds;
    private (double From, double To)? _loop;
    private double? _at;

    public SoundCanvas() => (CustomMinimumSize, SizeFlagsHorizontal, MouseDefaultCursorShape, TooltipText) = (new Vector2(200, 180), SizeFlags.ExpandFill, CursorShape.PointingHand, "Click to hear it from there.");

    /// <summary>A place in it was clicked, in seconds.</summary>
    public event Action<double>? Went;

    /// <summary>Shows a sound of so many seconds. Its shape may come later.</summary>
    /// <param name="loop">What it goes round, where that isn't all of it.</param>
    public void Show(double seconds, (double From, double To)? loop)
    {
        (_seconds, _loop) = (seconds, loop);
        QueueRedraw();
    }

    public void Shape(IReadOnlyList<(float Least, float Most)> shape)
    {
        _shape = shape;
        QueueRedraw();
    }

    /// <summary>Where it's playing or would play from, in seconds, or null for nowhere.</summary>
    public double? At
    {
        get => _at;
        set
        {
            if (_at == value)
                return;
            _at = value;
            QueueRedraw();
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && _seconds > 0)
        {
            Went?.Invoke(Math.Clamp(click.Position.X / Size.X, 0, 1) * _seconds);
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        const int Foot = 20;
        var (size, high) = (Size, Size.Y - Foot);
        DrawRect(new Rect2(Vector2.Zero, size), Ground);
        if (_seconds <= 0)
            return;
        float X(double seconds) => (float)(seconds / _seconds * size.X);
        if (_loop is var (from, to))
            DrawRect(new Rect2(X(from), 0, X(to) - X(from), high), new Color(Round, 0.12f));
        var (font, small) = (GetThemeDefaultFont(), 11);
        var step = new[] { 0.1, 0.25, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300 }.FirstOrDefault(s => X(s) >= 60, 600);
        for (var n = 0; n * step <= _seconds; n++)
        {
            var x = X(n * step);
            DrawLine(new Vector2(x, 0), new Vector2(x, high), Line);
            if (x + 40 < size.X)
                DrawString(font, new Vector2(x + 3, size.Y - 5), Clock(n * step), fontSize: small, modulate: Words);
        }
        var middle = high / 2;
        // At least a line, where it's silent.
        for (var x = 0; x < (int)size.X && _shape.Count > 0; x++)
        {
            var (first, last) = (x * _shape.Count / (int)size.X, Math.Max(x * _shape.Count / (int)size.X + 1, (x + 1) * _shape.Count / (int)size.X));
            var (least, most) = (0f, 0f);
            for (var i = first; i < last && i < _shape.Count; i++)
                (least, most) = (Math.Min(least, _shape[i].Least), Math.Max(most, _shape[i].Most));
            var (top, bottom) = (middle - Math.Min(1, most) * middle, middle - Math.Max(-1, least) * middle);
            DrawRect(new Rect2(x, top, 1, Math.Max(1, bottom - top)), Wave);
        }
        if (_loop is var (start, end))
        {
            foreach (var (at, way) in new[] { (start, 1), (end, -1) })
            {
                var x = X(at);
                DrawLine(new Vector2(x, 0), new Vector2(x, high), Round, 2);
                DrawPolygon([new Vector2(x, 0), new Vector2(x + way * 9, 0), new Vector2(x, 10)], [Round]);
            }
        }
        if (_at is { } now)
            DrawLine(new Vector2(X(now), 0), new Vector2(X(now), high), Now, 1.5f);
    }

    /// <summary>A time as it's said along it and beside it: "2.5 s", or from a minute on, "1:05".</summary>
    public static string Clock(double seconds) => seconds < 60 ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{seconds:0.##} s") : $"{(int)seconds / 60}:{(int)seconds % 60:00}";
}
