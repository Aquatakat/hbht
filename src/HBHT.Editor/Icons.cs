using Godot;

namespace HBHT.Editor;

/// <summary>The editor's few small icons, drawn from SVG as they're first asked for.</summary>
public static class Icons
{
    private static Texture2D? _passing, _back, _down, _cross, _more, _grip, _pictures, _picture, _rows, _play, _pause, _shotBack, _shotOn, _tickBack, _tickOn, _snap, _sound, _near, _far, _all;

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

    /// <summary>For a list as a grid of pictures.</summary>
    public static Texture2D Pictures => _pictures ??= Draw("<g fill='none' stroke='#cfd6e6' stroke-width='1.3'><rect x='1.5' y='1.5' width='4.5' height='4.5' rx='.8'/><rect x='8' y='1.5' width='4.5' height='4.5' rx='.8'/><rect x='1.5' y='8' width='4.5' height='4.5' rx='.8'/><rect x='8' y='8' width='4.5' height='4.5' rx='.8'/></g>");

    /// <summary>For how large pictures are.</summary>
    public static Texture2D Picture => _picture ??= Draw("<g fill='none' stroke='#cfd6e6' stroke-width='1.3' stroke-linejoin='round'><rect x='1.5' y='1.5' width='11' height='11' rx='1.5'/><path d='M2 11l3.5-4.5 2.5 3 1.5-1.5 2.5 3'/></g>");

    /// <summary>For a list as rows.</summary>
    public static Texture2D Rows => _rows ??= Draw("<path d='M1.5 3h11M1.5 7h11M1.5 11h11' stroke='#cfd6e6' stroke-width='1.5' stroke-linecap='round'/>");

    /// <summary>For playing something, and holding it.</summary>
    public static Texture2D Play => _play ??= Draw("<path d='M3.5 2l8 5-8 5z' fill='#cfd6e6'/>");

    public static Texture2D Pause => _pause ??= Draw("<path d='M3 2h3v10H3zM8 2h3v10H8z' fill='#cfd6e6'/>");

    /// <summary>For going to where a shot starts, the one before or the next.</summary>
    public static Texture2D ShotBack => _shotBack ??= Draw("<path d='M2 2h1.8v10H2zM12 2v10L4.5 7z' fill='#cfd6e6'/>");

    public static Texture2D ShotOn => _shotOn ??= Draw("<path d='M10.2 2H12v10h-1.8zM2 2v10l7.5-5z' fill='#cfd6e6'/>");

    /// <summary>For going back or on by a tick.</summary>
    public static Texture2D TickBack => _tickBack ??= Draw("<path d='M9 3L5 7l4 4' fill='none' stroke='#cfd6e6' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");

    public static Texture2D TickOn => _tickOn ??= Draw("<path d='M5 3l4 4-4 4' fill='none' stroke='#cfd6e6' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'/>");

    /// <summary>For having what's dragged go to what's near it.</summary>
    public static Texture2D Snap => _snap ??= Draw("<path d='M3 2v5a4 4 0 0 0 8 0V2H8.5v5a1.5 1.5 0 0 1-3 0V2zM3 4.2h2.5M8.5 4.2H11' fill='none' stroke='#cfd6e6' stroke-width='1.1' stroke-linejoin='round'/>");

    public static Texture2D Sound => _sound ??= Draw("<path d='M2 5h2l3-3v10L4 9H2z' fill='#cfd6e6'/><path d='M9 4.5a3.5 3.5 0 0 1 0 5M10.7 2.8a6 6 0 0 1 0 8.4' fill='none' stroke='#cfd6e6' stroke-width='1.2' stroke-linecap='round'/>");

    /// <summary>For looking nearer, further off, and at all of it.</summary>
    public static Texture2D Near => _near ??= Draw("<path d='M7 3v8M3 7h8' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round'/>");

    public static Texture2D Far => _far ??= Draw("<path d='M3 7h8' fill='none' stroke='#cfd6e6' stroke-width='1.6' stroke-linecap='round'/>");

    public static Texture2D All => _all ??= Draw("<path d='M1.5 3v8M12.5 3v8M3.5 7h7M5.5 5l-2 2 2 2M8.5 5l2 2-2 2' fill='none' stroke='#cfd6e6' stroke-width='1.3' stroke-linecap='round' stroke-linejoin='round'/>");

    private static ImageTexture Draw(string shapes)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='14' height='14' viewBox='0 0 14 14'>{shapes}</svg>", 1);
        return ImageTexture.CreateFromImage(image);
    }
}
