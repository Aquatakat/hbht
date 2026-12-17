using HBHT.Core.Audio;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The short pause (<see cref="ShortPause"/>), the port's: the title's menu with what can be done where Start was pressed, over the world
/// darkened, which A chooses in, and B or Start close.
/// </summary>
public class ShortPauseTests(BarterPlugins fixture) : IClassFixture<BarterPlugins>
{
    private static readonly RecordId Cursor = RecordId.Hex(RecordTypes.Sequence, 1), Accept = RecordId.Hex(RecordTypes.Sequence, 2),
        Back = RecordId.Hex(RecordTypes.Sequence, 3), Other = RecordId.Hex(RecordTypes.Sequence, 4);

    private static readonly MenuSounds Sounds = new(Cursor, Other, Accept, Back, Other, Other, Other, Other, Other, Other);

    private (ShortPause Pause, List<RecordId> Played) Make(ShortPauseOver over)
    {
        var alaron = Characters.Create(Characters.Alaron());
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), alaron);
        var played = new List<RecordId>();
        var pause = new ShortPause(over, rows => SystemMenu.ForShortPause(fixture.Plugins, new Settings(), party, Path.GetTempPath(), rows), Sounds,
            s => played.Add(s.Sequence));
        return (pause, played);
    }

    private static void Settle(ShortPause pause)
    {
        for (var i = 0; i < 30; i++)
            pause.Step(_ => false);
    }

    [Theory]
    [InlineData(ShortPauseOver.Battle)]
    [InlineData(ShortPauseOver.CutScene)]
    [InlineData(ShortPauseOver.Cinematic)]
    public void ItsRowsAreWhatCanBeDoneThereDrawnAsTheTitlesWithNoRenderer(ShortPauseOver over)
    {
        var (pause, _) = Make(over);
        var menu = pause.Menu;
        Assert.Equal(over == ShortPauseOver.Cinematic ? [SystemItem.Skip, SystemItem.Options, SystemItem.Quit] : [SystemItem.Options, SystemItem.Quit],
            menu.Items.Rows);
        Assert.Equal(0, menu.Items.Cursor);
        Assert.True(menu.Boxed);
        Assert.False(menu.Title);
        Assert.Same(SystemStyle.Title, menu.Style);
        Assert.Equal("Skip", menu.Label(SystemItem.Skip));
        // Its options are the game's, with Rename Character, but no Renderer: a restart needs a save.
        menu.Items.Point(menu.Items.Rows.ToList().IndexOf(SystemItem.Options));
        menu.Accept();
        Assert.Equal(5, menu.Options!.Rows.Rows.Count);
    }

    [Fact]
    public void TheWorldDarkensAsThePauseMenusDoesAndItTakesNoPressTillItsListHasFadedIn()
    {
        var (pause, played) = Make(ShortPauseOver.Battle);
        Assert.Equal(255, pause.Tint);
        Assert.True(pause.Menu.Fading);
        Assert.True(pause.Press(MenuAction.Back));
        Assert.Null(pause.Ended);
        Assert.Empty(played);
        pause.Step(_ => false);
        Assert.Equal(255 - PauseScroll.TintStep, pause.Tint);
        Settle(pause);
        Assert.Equal(PauseScroll.Dark, pause.Tint);
        Assert.False(pause.Menu.Fading);
        Assert.True(pause.Repeats);
    }

    [Theory]
    [InlineData(MenuAction.Back)]
    [InlineData(MenuAction.Start)]
    public void BOrStartOnTheListCloseIt(MenuAction press)
    {
        var (pause, played) = Make(ShortPauseOver.Battle);
        Settle(pause);
        Assert.True(pause.Press(press));
        Assert.Equal(PauseExit.Close, pause.Ended);
        Assert.Equal([Back], played);
    }

    [Fact]
    public void ClosedTheWorldBrightensBackOverThirteenTicksAsTheListFadesTakingNoPress()
    {
        var (pause, played) = Make(ShortPauseOver.Conversation);
        Settle(pause);
        pause.Press(MenuAction.Start);
        Assert.True(pause.Leaving);
        played.Clear();
        var ticks = 0;
        while (!pause.Left)
        {
            Assert.True(pause.Press(MenuAction.Accept));
            pause.Step(_ => false);
            ticks++;
        }
        Assert.Equal(PauseScroll.BrightenTicks, ticks);
        Assert.Equal((255, 0), (pause.Tint, pause.Alpha));
        Assert.Empty(played);
        Assert.Equal(PauseExit.Close, pause.Ended);
    }

    [Fact]
    public void AChoosesSkipAndStartInTheOptionsGoesBackAStep()
    {
        var (pause, played) = Make(ShortPauseOver.Cinematic);
        Settle(pause);
        pause.Press(MenuAction.Down);
        Assert.Equal(SystemItem.Options, pause.Menu.Items.Current);
        pause.Press(MenuAction.Accept);
        Assert.Equal(SystemPage.Options, pause.Menu.Page);
        Settle(pause);
        // Start in the options is B there: back to the list, not closed.
        pause.Press(MenuAction.Start);
        Assert.Null(pause.Ended);
        Settle(pause);
        Assert.Equal(SystemPage.List, pause.Menu.Page);
        pause.Press(MenuAction.Up);
        pause.Press(MenuAction.Accept);
        Assert.Equal(PauseExit.Skip, pause.Ended);
        Assert.Equal([Cursor, Accept, Back, Cursor, Accept], played);
    }

    [Fact]
    public void QuitGameAsksThePauseMenusQuestion()
    {
        var (pause, _) = Make(ShortPauseOver.Battle);
        Settle(pause);
        pause.Press(MenuAction.Down);
        pause.Press(MenuAction.Accept);
        Assert.Null(pause.Ended);
        Assert.Equal(SystemMenu.QuitToDesktop, pause.Menu.Quitting!.Choices.Rows[0]);
        // B takes the question down, and doesn't close the short pause.
        pause.Press(MenuAction.Back);
        Assert.Null(pause.Menu.Quitting);
        Assert.Null(pause.Ended);
        pause.Press(MenuAction.Accept);
        pause.Press(MenuAction.Down);
        pause.Press(MenuAction.Accept);
        Assert.Equal(PauseExit.ToTitle, pause.Ended);
    }
}
