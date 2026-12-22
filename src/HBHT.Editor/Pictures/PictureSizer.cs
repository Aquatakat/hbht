using Godot;

namespace HBHT.Editor;

/// <summary>The slider that makes a grid's pictures larger and smaller, as Ctrl with the wheel does over them.</summary>
public sealed partial class PictureSizer : HBoxContainer
{
    private readonly HSlider _size = new()
    {
        MinValue = 0, MaxValue = PictureSizes.Shown.Count - 1, Step = 1, TickCount = PictureSizes.Shown.Count, TicksOnBorders = true, CustomMinimumSize = new Vector2(84, 0),
        SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None, Scrollable = false,
    };

    /// <param name="grid">Whose pictures it's for.</param>
    public PictureSizer(PictureGrid grid)
    {
        TooltipText = _size.TooltipText = "How large the pictures are. Ctrl with the wheel over them does the same.";
        AddThemeConstantOverride("separation", 4);
        AddChild(Mark(8));
        AddChild(_size);
        AddChild(Mark(14));
        Follow();
        grid.SizeSet += Follow;
        _size.ValueChanged += at => grid.Resize(PictureSizes.Shown[(int)at]);

        void Follow() => _size.SetValueNoSignal(PictureSizes.Shown.ToList().IndexOf(grid.PictureSize));
    }

    private static TextureRect Mark(int size) => new()
    {
        Texture = Icons.Picture, CustomMinimumSize = new Vector2(size, size), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass,
    };
}
