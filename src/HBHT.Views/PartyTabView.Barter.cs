using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// The menu's barter state (<see cref="BarterMenu"/>): the loot window, or a shop's.
/// </summary>
/// <remarks>
/// As the original's (<c>WidgetDollMenu</c> in its barter state, <c>WidgetBarter</c>): no
/// silhouette and no arrow under the knotwork; the header and the party's inventory list where the Party
/// tab has them, and over the silhouette the details' parchment at (0, 58) with the pile on it. Its title
/// is centred on x 90 with its foot at y 85, the list from (20, 88) to (157, 166) in the slim font, and
/// under it in red, at (30, 169), the gold the loot held, or in a shop, the active row's price. A shop's
/// pile is titled Buy and the party's list Sell, and its stock has no counts.
/// </remarks>
public partial class PartyTabView
{
    /// <summary>The pile's title's centre and foot.</summary>
    private const int PileTitleCentre = 90, PileTitleFoot = 0x55;

    /// <summary>Where the gold the loot held, or a shop's price, is written.</summary>
    private static readonly Vector2I ClassicGoldLine = new(0x1E, 0xA9);

    /// <summary>The help's text on its parchment, and how far it wraps (<c>WidgetMenuPrompt</c>, <c>WidgetMenuPopup</c>).</summary>
    private static readonly Vector2I HelpText = new(23, 70);

    private const int HelpRight = 149;

    /// <summary>The colours of the party's list's cursor and the pile's: the active one pulses, the other is plain.</summary>
    private (Rgba Party, Rgba Pile) Cursors(BarterMenu barter) =>
        barter.OnPile ? (PartyMenu.TextColor, Menu.HighlightNow) : (Menu.HighlightNow, PartyMenu.TextColor);

    private void DrawBarter(BarterMenu barter)
    {
        var (party, pile) = Cursors(barter);
        List(0, _ui.Slim, party);

        _ui.Parchment(_canvas, ClassicParchment.X, ClassicParchment.Y);
        var title = _ui.Size(barter.Title);
        _ui.Image(_canvas, barter.Title, PileTitleCentre - title.X / 2, PileTitleFoot - title.Y);
        Items(barter.Pile, BarterMenu.PileLayout, _ui.Slim, pile);
        _ui.Text(_canvas, _ui.Slim, barter.PileLine, ClassicGoldLine.X, ClassicGoldLine.Y, PartyMenu.TextColor);

        // C-down's details cover the pile, as WidgetItemDetail covers WidgetBarter, on their own layer (DrawDetails).
        if (barter.Help is { } help)
            Help(help);
    }

    /// <summary>
    /// The help on the first potion (<c>WidgetMenuPrompt</c>): the parchment, and the text in the rows'
    /// red, in the main font, 23 in and 12 down, wrapping at 149.
    /// </summary>
    private void Help(string text)
    {
        _ui.Parchment(_canvas, ClassicParchment.X, ClassicParchment.Y);
        _ui.Text(_canvas, _ui.Main, text, HelpText.X, HelpText.Y, new ScreenRect(HelpText.X, HelpText.Y, HelpRight, (int)Size.Y), PartyMenu.TextColor);
    }
}
