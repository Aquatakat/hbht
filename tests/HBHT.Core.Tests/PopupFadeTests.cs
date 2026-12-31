using HBHT.Plugins;
using HBHT.Core.MapObjects;
using HBHT.Core.Ui;

namespace HBHT.Core.Tests;

public class PopupFadeTests
{
    /// <summary>
    /// A popup's alpha as each update steps it before it's drawn (<c>MenuPopup.FadeIn</c>, <c>0x80032840</c>, and
    /// <c>FadeOut</c>, <c>0x800328ac</c>): in, 60, 120, 180, 240 and 255, where it's open; out, 195, 135, 75, 15, and gone.
    /// </summary>
    [Fact]
    public void APopupFadesInAndOutSixtyAStep()
    {
        var fade = new PopupFade();
        var drawn = new List<(int, PopupFadeState)>();
        for (var i = 0; i < 5; i++)
        {
            fade.Advance();
            drawn.Add((fade.Alpha, fade.State));
        }
        Assert.Equal(
        [
            (60, PopupFadeState.Opening), (120, PopupFadeState.Opening), (180, PopupFadeState.Opening),
            (240, PopupFadeState.Opening), (255, PopupFadeState.Open),
        ], drawn);

        fade.Advance();
        Assert.Equal((255, PopupFadeState.Open), (fade.Alpha, fade.State));

        fade.Close();
        drawn.Clear();
        while (!fade.IsGone)
        {
            fade.Advance();
            drawn.Add((fade.Alpha, fade.State));
        }
        Assert.Equal(
        [
            (195, PopupFadeState.Closing), (135, PopupFadeState.Closing), (75, PopupFadeState.Closing),
            (15, PopupFadeState.Closing), (0, PopupFadeState.Gone),
        ], drawn);
    }

    /// <summary>
    /// A trek popup takes as long to open and to go as the pause menu's messages take to fade, 90 a step, but a trek frame a step: at 90 as it's made, then
    /// 180 and 255, where it's open; closed, 165 at once, then 75, and gone. Its question does as well, where 1.0's has no fade, the user's choice.
    /// </summary>
    [Fact]
    public void ATrekPopupIsOpenAndIsGoneTwoTrekFramesOn()
    {
        foreach (var popup in new[] { TrekPopup.Message("a"), TrekPopup.Damage("a\nb"), TrekPopup.Choice("a", 180, ["b", "c"]) })
        {
            Assert.Equal([false, false, false, true, true], Ticks(() => popup.IsOpen));
            Assert.False(popup.IsClosed || popup.IsGone);
            popup.Close(5);
            Assert.True(popup is { IsClosed: true, IsOpen: false, ClosedFrom: 5 });
            Assert.Equal([false, false, true, true, true], Ticks(() => popup.IsGone));

            IEnumerable<bool> Ticks(Func<bool> now) => [.. Enumerable.Range(0, 5).Select(_ =>
            {
                popup.Step();
                return now();
            })];
        }
    }

    /// <summary>
    /// A menu's question is there for its menu from when it's asked, and takes presses at once. Answered, it's gone from the overlay, and its menu has it still to fade out, by the clock it came up on. A
    /// message is, until the press that closes it.
    /// </summary>
    [Fact]
    public void WhatsUpIsThereForItsMenuUntilItsClosed()
    {
        var overlay = new MenuOverlay();
        overlay.Step();
        overlay.Ask(MenuChoice.Question("a", ["b", "c"], PopupAbout.Warning));
        var question = overlay.Popup!;
        Assert.Equal(("a", PopupAbout.Warning, 1, 0), (question.Text, question.About, question.ShownFrom, question.Cursor));
        Assert.Equal(["b", "c"], question.Answers);
        overlay.MoveCursor(1);
        Assert.Equal(1, question.Cursor);
        overlay.Step();
        overlay.CloseChoice();
        Assert.Equal((true, 2, 2), (question.IsClosed, question.ClosedFrom, question.Clock!.Ticks));
        Assert.Null(overlay.Popup);
        Assert.False(overlay.HasPopup);

        overlay.Say("d");
        var message = overlay.Popup!;
        Assert.Empty(message.Answers);
        // It takes no press till it's open.
        overlay.CloseMessage();
        Assert.False(message.IsClosed);
        for (var i = 0; i < 3; i++)
            overlay.Step();
        overlay.CloseMessage();
        Assert.True(message.IsClosed);
        Assert.Null(overlay.Popup);
        // What was under it waits till it's gone.
        Assert.True(overlay.HasPopup);
    }
}
