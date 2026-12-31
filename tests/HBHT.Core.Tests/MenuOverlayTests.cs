using HBHT.Core.MapObjects;
using HBHT.Core.Ui;

namespace HBHT.Core.Tests;

public class MenuOverlayTests
{
    private static readonly MenuDetails Something = new(null, null, [], []);

    private static MenuChoice YesNo() => MenuChoice.Question("Sure?", ["Yes", "No"]);

    [Fact]
    public void AnEmptyOverlayTakesNoPresses()
    {
        var overlay = new MenuOverlay();
        Assert.Null(overlay.Top);
        Assert.False(overlay.HasPopup);
        Assert.False(overlay.Dismiss());
        Assert.False(overlay.MoveCursor(1));
    }

    /// <summary>The newest popup takes the press, and closing it reveals the one under it.</summary>
    [Fact]
    public void TheNewestPopupTakesThePressesAndClosingItRevealsTheOneBelow()
    {
        var overlay = new MenuOverlay();
        overlay.Ask(YesNo());
        overlay.ShowHelp("help");
        overlay.Say("message");
        Assert.Equal(MenuPopupLayer.Message, overlay.Top);

        // The stick doesn't reach the question while the message is over it.
        Assert.False(overlay.MoveCursor(1));
        Assert.Equal(0, overlay.Choice!.Choices.Cursor);

        MenuFades.Settle(overlay, overlay.Step);
        Assert.True(overlay.Dismiss());
        MenuFades.Settle(overlay, overlay.Step);
        Assert.Null(overlay.Message);
        Assert.Equal(MenuPopupLayer.Help, overlay.Top);

        Assert.True(overlay.Dismiss());
        Assert.Null(overlay.Help);
        Assert.Equal(MenuPopupLayer.Choice, overlay.Top);

        // Neither is Dismiss's to close: the question is answered by its menu.
        Assert.False(overlay.Dismiss());
        Assert.True(overlay.MoveCursor(1));
        Assert.Equal(1, overlay.Choice!.Choices.Cursor);

        overlay.CloseChoice();
        Assert.Null(overlay.Top);
        Assert.False(overlay.HasPopup);
    }

    [Fact]
    public void TheDetailsAreTheLayerUnderTheOthers()
    {
        var overlay = new MenuOverlay();
        overlay.PressDetails(Something);
        Assert.Equal(MenuPopupLayer.Details, overlay.Top);
        Assert.True(overlay.HasPopup);

        overlay.Say("message");
        Assert.Equal(MenuPopupLayer.Message, overlay.Top);
        MenuFades.Settle(overlay, overlay.Step);
        overlay.CloseMessage();
        MenuFades.Settle(overlay, overlay.Step);
        Assert.Equal(MenuPopupLayer.Details, overlay.Top);

        // A press that isn't to open them opens nothing.
        var other = new MenuOverlay();
        other.PressDetails(null);
        Assert.False(other.HasPopup);
    }

    /// <summary>The details fade in and, once open and not held, out, on the overlay's own steps.</summary>
    [Fact]
    public void StepFadesTheDetailsAsADetailsPaneDoes()
    {
        var overlay = new MenuOverlay();
        overlay.PressDetails(Something);
        var alphas = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            overlay.Step();
            alphas.Add(overlay.Details.Fade?.Alpha ?? 0);
        }
        Assert.Equal([60, 120, 180, 240, 255], alphas);

        // Held, they stay open; let go, they fade out and are gone.
        overlay.Step();
        Assert.Equal(255, overlay.Details.Fade?.Alpha ?? 0);
        overlay.ReleaseDetails();
        overlay.Step();
        Assert.Equal(255, overlay.Details.Fade?.Alpha ?? 0);
        alphas.Clear();
        do
        {
            overlay.Step();
            alphas.Add(overlay.Details.Fade?.Alpha ?? 0);
        }
        while (overlay.Details.Showing);
        Assert.Equal([195, 135, 75, 15, 0], alphas);
        Assert.False(overlay.HasPopup);
    }
}
