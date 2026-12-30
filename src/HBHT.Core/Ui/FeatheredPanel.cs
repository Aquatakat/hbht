namespace HBHT.Core.Ui;

/// <summary>
/// A translucent black panel with feathered edges, as the original's popups draw it
/// (<c>WidgetChoiceDia::SetImages</c>): a band, and how far it fades outward along each side, with the
/// corners round. It's drawn in <see cref="BoxStyle.Popup"/>.
/// </summary>
/// <param name="Band">The panel's solid part.</param>
/// <param name="Top">How far the feathering reaches above the band. The others are below it and beside it.</param>
public readonly record struct FeatheredPanel(ScreenRect Band, int Top, int Bottom, int Left, int Right)
{
    /// <summary>
    /// A band feathered by the original's pieces at their own size, 16 pixels each, as a message's box is (<c>IntroMenu_ShadowBG</c>).
    /// </summary>
    public static FeatheredPanel Around(ScreenRect band) => new(band, 16, 16, 16, 16);

    public FeatheredPanel Offset(int x, int y) =>
        this with { Band = new ScreenRect(Band.Left + x, Band.Top + y, Band.Right + x, Band.Bottom + y) };
}
