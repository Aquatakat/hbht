using Godot;

namespace HBHT.Editor;

/// <summary>The editor's few small icons, drawn from SVG as they're first asked for.</summary>
public static class Icons
{
    private static Texture2D? _passing, _back;

    /// <summary>For the tab that the next record opens in.</summary>
    public static Texture2D Passing => _passing ??= Draw("<circle cx='7' cy='7' r='3.5' fill='none' stroke='#cfd6e6' stroke-width='1.5' stroke-dasharray='2.2 1.5'/>");

    /// <summary>For setting something back to what it was.</summary>
    public static Texture2D Back => _back ??= Draw("<path d='M3 6h6a3 3 0 0 1 0 6H6M3 6l3-3M3 6l3 3' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/>");

    private static ImageTexture Draw(string shapes)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='14' height='14' viewBox='0 0 14 14'>{shapes}</svg>", 1);
        return ImageTexture.CreateFromImage(image);
    }
}
