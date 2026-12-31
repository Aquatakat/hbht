using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>A width for each side of a box, in the menus' pixels.</summary>
/// <param name="Left">The left side's.</param>
/// <param name="Top">The top's.</param>
/// <param name="Right">The right side's.</param>
/// <param name="Bottom">The bottom's.</param>
public readonly record struct BoxSides(float Left = 0, float Top = 0, float Right = 0, float Bottom = 0)
{
    /// <summary>The same on every side.</summary>
    public static BoxSides All(float width) => new(width, width, width, width);
}

/// <summary>A radius for each corner of a box, in the menus' pixels.</summary>
/// <param name="TopLeft">The top left corner's.</param>
/// <param name="TopRight">The top right corner's.</param>
/// <param name="BottomRight">The bottom right corner's.</param>
/// <param name="BottomLeft">The bottom left corner's.</param>
public readonly record struct BoxCorners(float TopLeft = 0, float TopRight = 0, float BottomRight = 0, float BottomLeft = 0)
{
    /// <summary>The same at every corner.</summary>
    public static BoxCorners All(float radius) => new(radius, radius, radius, radius);
}

/// <summary>
/// How a box is drawn without a picture: filled, with a border inside its edge, its corners rounded, and faded out past its edge on
/// each side. The views' one box shader draws it by these numbers alone (docs/systems/ui.md#boxes).
/// </summary>
/// <param name="Fill">Its colour, whose solidity the feather fades from.</param>
/// <param name="Feather">How far past the box each side fades out, or none for clean edges.</param>
/// <param name="Ramp">
/// How the feather fades, from its outside in: up to 16 shares of the fill, from 0 to 1, spread evenly over it with
/// each running into the next, as a picture that many pixels wide would be stretched. None for a smooth one.
/// </param>
/// <param name="Corners">The corners' radii, inside the box, or none for square ones.</param>
/// <param name="Border">How wide its border is, inside its edge, 0 for none.</param>
/// <param name="BorderColor">The border's colour, which the feather fades from where there's a border.</param>
public sealed record BoxStyle(Rgba Fill, BoxSides? Feather = null, IReadOnlyList<float>? Ramp = null, BoxCorners? Corners = null,
    float Border = 0, Rgba? BorderColor = null)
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

/// <summary>
/// How a picture is drawn: its corners rounded, faded out toward its edge on each side, and in another colour. It's drawn by the box's shader (docs/systems/ui.md#boxes), but there's nothing
/// of a picture past its edge, so its feather goes in from that.
/// </summary>
/// <param name="Corners">The corners' radii at the picture's edge, or none for square ones.</param>
/// <param name="Feather">How far in from its edge each side fades, from nothing at the edge, or none for clean edges.</param>
/// <param name="Ramp">How the feather fades, from its outside in, as a box's does: up to 16 shares of the picture, from 0 to 1. None for a smooth one.</param>
/// <param name="Tint">A colour the picture is multiplied by, how solid it is too, or none for as it is.</param>
/// <param name="Pulse">Has that go toward another colour and back, over and over. On a chosen row it starts at <c>tint</c> as the cursor comes to it.</param>
public sealed record PictureStyle(BoxCorners? Corners = null, BoxSides? Feather = null, IReadOnlyList<float>? Ramp = null, Rgba? Tint = null, ColorPulse? Pulse = null)
{
    /// <summary>Whether its edges are any different from the picture's own.</summary>
    [JsonIgnore]
    public bool HasEdges => Corners is not null || Feather is not null;
}

/// <summary>How a piece of a <see cref="NineSlice"/> covers a place larger than it.</summary>
public enum SliceFill
{
    /// <summary>It's stretched over it.</summary>
    Stretch,
    /// <summary>It's repeated at its own size from the left and the top, the last cut off where the place ends.</summary>
    Tile,
}

/// <summary>
/// A box drawn from an image cut in nine: its corners keep their size, its edges run along the sides and its middle fills the rest
/// (docs/systems/ui.md#boxes).
/// </summary>
/// <param name="Image">The picture.</param>
/// <param name="Cuts">How far in from each side the image is cut, in its pixels as it's drawn, or none for a picture that's stretched whole.</param>
/// <param name="Edges">How the four edges cover the sides.</param>
/// <param name="Middle">How the middle covers the rest.</param>
public sealed record NineSlice([property: RefersTo(RecordTypes.Image)] RecordId Image, BoxSides? Cuts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] SliceFill Edges = SliceFill.Stretch,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] SliceFill Middle = SliceFill.Stretch);
