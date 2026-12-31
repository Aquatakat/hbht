using HBHT.Core.Menus;
using Godot;

namespace HBHT.Editor;

/// <summary>A small square with nine points to pick from: its corners, the middles of its sides, and its middle.</summary>
internal sealed partial class NinePoints : Control
{
    private const float Side = 30, Edge = 5;

    private static readonly Color Line = new(1, 1, 1, 0.25f), Dot = new(1, 1, 1, 0.45f), Chosen = new(0.55f, 0.85f, 1);

    private int? _over;

    public NinePoints()
    {
        CustomMinimumSize = new Vector2(Side, Side);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseExited += () =>
        {
            _over = null;
            QueueRedraw();
        };
    }

    /// <summary>What a point does, by its words: "top left".</summary>
    public required Func<string, string> Does { get; init; }

    /// <summary>The point that's picked now, which may be none of the nine.</summary>
    public System.Numerics.Vector2? Point
    {
        get;
        set
        {
            field = value;
            QueueRedraw();
        }
    }

    public bool IsOff
    {
        get;
        set
        {
            field = value;
            Modulate = new Color(1, 1, 1, value ? 0.4f : 1);
        }
    }

    public event Action<System.Numerics.Vector2>? Picked;

    private static System.Numerics.Vector2 Of(int i) => new(i % 3 / 2f, i / 3 / 2f);

    private static Vector2 At(System.Numerics.Vector2 point) => new Vector2(Edge, Edge) + new Vector2(point.X, point.Y) * (Side - 2 * Edge);

    private static int Nearest(Vector2 at) => (int)Math.Clamp(at.X / Side * 3, 0, 2) + 3 * (int)Math.Clamp(at.Y / Side * 3, 0, 2);

    public override string _GetTooltip(Vector2 atPosition) => Does(MenuSight.WordsOf(Of(Nearest(atPosition))));

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseMotion motion)
        {
            _over = IsOff ? null : Nearest(motion.Position);
            QueueRedraw();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press)
        {
            if (!IsOff)
                Picked?.Invoke(Of(Nearest(press.Position)));
            AcceptEvent();
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Edge, Edge, Side - 2 * Edge, Side - 2 * Edge), Line, filled: false, width: 1);
        for (var i = 0; i < 9; i++)
            DrawCircle(At(Of(i)), _over == i ? 3 : 2, _over == i ? Chosen with { A = 0.7f } : Dot);
        if (Point is { } point)
            DrawCircle(At(point), 3.5f, Chosen);
    }
}
