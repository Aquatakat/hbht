using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>A width for each side of a box, in the screen's pixels.</summary>
public readonly record struct BoxSides(float Left, float Top, float Right, float Bottom)
{
    /// <summary>The same on every side.</summary>
    public static BoxSides All(float width) => new(width, width, width, width);
}

/// <summary>A radius for each corner of a box, in the screen's pixels.</summary>
public readonly record struct BoxCorners(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    /// <summary>The same at every corner.</summary>
    public static BoxCorners All(float radius) => new(radius, radius, radius, radius);
}

/// <summary>
/// How a box is drawn without a picture: filled, with a border inside its edge, its corners rounded, and faded out past its edge on
/// each side. The views' one box shader draws it by these numbers alone (docs/systems/ui.md#boxes).
/// </summary>
/// <param name="Fill">Its colour, whose alpha the feather fades from.</param>
/// <param name="Feather">How far past the box each side fades out, 0 for a clean edge.</param>
/// <param name="Ramp">
/// How the feather fades, from its outside in: up to <see cref="MostSteps"/> shares of the fill, from 0 to 1, spread evenly over it with
/// each running into the next, as a picture that many pixels wide would be stretched. None for a smooth one.
/// </param>
/// <param name="Corners">The corners' radii, inside the box.</param>
/// <param name="Border">How wide its border is, inside its edge, 0 for none.</param>
/// <param name="BorderColor">The border's colour, which the feather fades from where there's a border.</param>
public sealed record BoxStyle(Rgba Fill, BoxSides Feather = default, IReadOnlyList<float>? Ramp = null, BoxCorners Corners = default,
    float Border = 0, Rgba BorderColor = default)
{
    /// <summary>How many values a ramp can have.</summary>
    public const int MostSteps = 16;

    /// <summary>
    /// The original's popup (<c>IntroMenu_ShadowBG</c>, <c>WidgetChoiceDia::SetImages</c>): black at an alpha of 136, the middle's
    /// (<c>0x1C4</c>), fading out over 16 pixels by its left edge's (<c>0x1C0</c>), which goes up by eighths of that and eases out.
    /// </summary>
    public static readonly BoxStyle Popup = new(new Rgba(0, 0, 0, 136), BoxSides.All(16),
        [0, 0.125f, 0.25f, 0.375f, 0.375f, 0.5f, 0.625f, 0.75f, 0.75f, 0.875f, 0.875f, 0.875f, 0.875f, 0.875f, 1, 1]);
}
