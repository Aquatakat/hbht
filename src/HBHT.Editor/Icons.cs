using Godot;

namespace HBHT.Editor;

/// <summary>The editor's few small icons, drawn from SVG as they're first asked for.</summary>
public static class Icons
{
    private static Texture2D? _passing, _back, _down, _cross, _more, _grip;

    /// <summary>For the tab that the next record opens in.</summary>
    public static Texture2D Passing => _passing ??= Draw("<circle cx='7' cy='7' r='3.5' fill='none' stroke='#cfd6e6' stroke-width='1.5' stroke-dasharray='2.2 1.5'/>");

    /// <summary>For setting something back to what it was.</summary>
    public static Texture2D Back => _back ??= Draw("<path d='M3 6h6a3 3 0 0 1 0 6H6M3 6l3-3M3 6l3 3' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For a button that a list drops down from.</summary>
    public static Texture2D Down => _down ??= Draw("<path d='M3.5 5.5l3.5 3.5 3.5-3.5' fill='none' stroke='#cfd6e6' stroke-opacity='.75' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For taking something out.</summary>
    public static Texture2D Cross => _cross ??= Draw("<path d='M4 4l6 6M10 4l-6 6' fill='none' stroke='#cfd6e6' stroke-width='1.5' stroke-linecap='round'/>");

    /// <summary>For what else there is to do.</summary>
    public static Texture2D More => _more ??= Draw("<g fill='#cfd6e6'><circle cx='7' cy='3' r='1.2'/><circle cx='7' cy='7' r='1.2'/><circle cx='7' cy='11' r='1.2'/></g>");

    /// <summary>For dragging something to another place in its list.</summary>
    public static Texture2D Grip => _grip ??= Draw("<g fill='#cfd6e6' fill-opacity='.8'><circle cx='5' cy='3' r='1.1'/><circle cx='9' cy='3' r='1.1'/><circle cx='5' cy='7' r='1.1'/><circle cx='9' cy='7' r='1.1'/><circle cx='5' cy='11' r='1.1'/><circle cx='9' cy='11' r='1.1'/></g>");

    private static ImageTexture Draw(string shapes)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='14' height='14' viewBox='0 0 14 14'>{shapes}</svg>", 1);
        return ImageTexture.CreateFromImage(image);
    }
}
