using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The title's intro cards (<c>Title.CardsFrame</c>) and its menu (<c>IntroMenu</c>), the System tab's pages in the title's kind, as 1.0's
/// code has them.
/// </summary>
public class TitleMenuTests(BarterPlugins fixture) : IClassFixture<BarterPlugins>
{
    /// <summary>Two pictures about a text and a scene, with 1.0's holds: the first's 30 ticks, the rest's 120.</summary>
    private static readonly IReadOnlyList<TitleCard> Cards =
    [
        new ImageCard(30, RecordIds.Image(1)), new TextCard(120, RecordId.Decimal(RecordTypes.Strings, 1), [1, 3, 7]),
        new SceneCard(120, RecordId.Hex(RecordTypes.Scene, 2), RecordIds.Image(3), Turn: 2, Distance: 40, Height: 15), new ImageCard(120, RecordIds.Image(4)),
        new ImageCard(120, RecordIds.Image(5)),
    ];

    private SystemMenu TitleMenu(Core.Characters.Character alaron) =>
        SystemMenu.ForTitle(fixture.Plugins, new Settings(), TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), alaron), Path.GetTempPath(), _ => []);

    [Fact]
    public void TheCardsFadeIn15ATickHoldAndAreBlack36TicksFromTheirFadeOut()
    {
        var cards = new IntroCards(Cards, skippable: false);
        List<(TitleCard?, int)> ticks = [];
        while (!cards.Ended)
        {
            cards.Step();
            ticks.Add((cards.Card, cards.Alpha));
        }

        // 53 ticks a card and its hold: the Pak's 30, the rest 120 (Title.CardFade, 0x8001b250).
        Assert.Equal(775, ticks.Count);
        Assert.Equal(775, cards.Ticks);
        Assert.Equal(0, cards.Skipped);
        Assert.Equal((Cards[0], 15), ticks[0]);
        Assert.Equal((Cards[0], 255), ticks[16]);
        Assert.Equal((Cards[0], 255), ticks[16 + 30]);
        Assert.Equal((Cards[0], 240), ticks[16 + 31]);
        Assert.Equal((Cards[0], 0), ticks[16 + 30 + 17]);
        Assert.Equal((Cards[1], 15), ticks[83]);
        // Each card's first tick, alpha 15.
        Assert.Equal([0, 83, 256, 429, 602], ticks.Select((t, i) => (t, i)).Where(x => x.t.Item2 == 15 && (x.i == 0 || ticks[x.i - 1].Item2 == 0)).Select(x => x.i));
        // No button skips the original's.
        Assert.False(new IntroCards(Cards, skippable: false).Press(MenuAction.Start));
    }

    [Fact]
    public void AScenesCameraGoesRoundItByItsTurnATick()
    {
        var cards = new IntroCards(Cards, skippable: false);
        while (cards.Card is not SceneCard)
            cards.Step();
        Assert.Equal(0, cards.SceneAngle);
        cards.Step();
        cards.Step();
        Assert.Equal(4, cards.SceneAngle);
    }

    [Theory]
    [InlineData(MenuAction.Accept)]
    [InlineData(MenuAction.Back)]
    [InlineData(MenuAction.Start)]
    public void WithASaveToLoadABOrStartSkipsEveryCard(MenuAction press)
    {
        var cards = new IntroCards(Cards, skippable: true);
        cards.Step();
        Assert.False(cards.Press(MenuAction.Up));
        Assert.True(cards.Press(press));
        Assert.True(cards.Ended);
        // What they had left, which the title's music skips on by.
        Assert.Equal(774, cards.Skipped);
    }

    [Fact]
    public void TheTitlesListIsNewGameLoadGameAndOptionsThenThePortsQuitGame()
    {
        var menu = TitleMenu(Characters.Create(Characters.Alaron()));

        Assert.Equal([SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Quit], menu.Items.Rows);
        Assert.Equal(["L159", "L160", "L161", "Quit Game"], menu.Items.Rows.Select(menu.Label));
        Assert.Equal((SystemPlace.Title, true), (menu.Where, menu.Title));
        // B on the list does nothing: there's no menu to close.
        Assert.False(menu.Back());
        Assert.Equal(SystemPage.List, menu.Page);

        // Its options have no Rename Character, but whether to check for updates, which A turns off and on.
        menu.Items.Point(2);
        menu.Accept();
        Assert.Equal(["Audio", "Video", "Enhancements", "Controls", OptionsMenu.UpdatesRow], menu.Options!.Rows.Rows.Select(r => r.Label));
        menu.Options.Rows.Point(4);
        Assert.Equal("On", menu.Options.Rows.Current!.ValueName);
        menu.Accept();
        Assert.False(menu.Settings.CheckForUpdates);
        Assert.Equal("Off", menu.Options.Rows.Current!.ValueName);
        menu.Accept();
        Assert.True(menu.Settings.CheckForUpdates);
    }

    [Fact]
    public void UpdateJoinsTheListUnderTheVersionOnceANewerReleaseIsFoundAndEndsTheMenu()
    {
        string? newer = null;
        var menu = SystemMenu.ForTitle(fixture.Plugins, new Settings(), TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(),
            Characters.Create(Characters.Alaron())), Path.GetTempPath(), _ => []);
        menu.Version = "HBHT beta 4";
        menu.NewerRelease = () => newer;
        menu.Step();
        Assert.Equal([SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Quit], menu.Items.Rows);

        // The check comes back while the menu is up: Update joins the list, last.
        newer = "beta 5";
        menu.Step();
        Assert.Equal([SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Quit, SystemItem.Update], menu.Items.Rows);
        Assert.Equal("Update to beta 5", menu.Label(SystemItem.Update));
        Assert.Equal(SystemItem.NewGame, menu.Items.Current);

        // The cursor wraps up onto it from New Game, and A ends the menu with it.
        menu.MoveCursor(-1);
        Assert.Equal(SystemItem.Update, menu.Items.Current);
        Assert.Equal(PauseExit.Update, menu.Accept());
        Assert.Equal(PauseExit.Update, menu.Ended);
    }

    /// <summary>Mods is above Quit Game for a program with a page for them, and ends the menu; the pause menu never has it.</summary>
    [Fact]
    public void ModsIsAboveQuitGameAndEndsTheMenu()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var menu = SystemMenu.ForTitle(fixture.Plugins, new Settings(), party, Path.GetTempPath(), _ => []);
        menu.OfferMods();
        menu.OfferMods();
        Assert.Equal([SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Mods, SystemItem.Quit], menu.Items.Rows);
        Assert.Equal("Mods", menu.Label(SystemItem.Mods));
        menu.Items.Point(3);
        Assert.Equal(PauseExit.Mods, menu.Accept());
        Assert.Equal(PauseExit.Mods, menu.Ended);

        var pause = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, Path.GetTempPath(), _ => []);
        pause.OfferMods();
        Assert.DoesNotContain(SystemItem.Mods, pause.Items.Rows);
    }

    [Fact]
    public void ThePauseMenuNeverOffersAnUpdate()
    {
        var menu = SystemMenu.ForTrek(fixture.Plugins, new Settings(), TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(),
            Characters.Create(Characters.Alaron())), Path.GetTempPath(), _ => []);
        menu.NewerRelease = () => "beta 5";
        menu.Step();
        Assert.DoesNotContain(SystemItem.Update, menu.Items.Rows);
    }

    [Fact]
    public void ItsPagesCrossfade20ATick()
    {
        var menu = TitleMenu(Characters.Create(Characters.Alaron()));
        menu.FadeIn();
        Assert.True(menu.Fading);
        var ticks = 0;
        for (; menu.Fading; ticks++)
            menu.Step();

        // IntroMenu.Step (0x80042d0c): 13 ticks.
        Assert.Equal(13, ticks);
    }

    [Fact]
    public void NewGameAsksAlaronsNameAndStartEndsTheMenuWithIt()
    {
        var alaron = Characters.Create(Characters.Alaron());
        var menu = TitleMenu(alaron);
        // Start on the list chooses, as A does (IntroMenu.OnStart).
        Assert.True(menu.Start());
        Assert.Equal(SystemPage.Rename, menu.Page);
        Assert.Equal(alaron.Name, menu.Rename!.Name);

        menu.TypeName('x');
        // The cursor's on OK after typing? Start goes to OK, and again confirms.
        menu.Start();
        Assert.Null(menu.Ended);
        menu.Start();
        Assert.Equal(PauseExit.NewGame(alaron.RecordName + "x"), menu.Ended);
        // The session names him as the game begins; the menu leaves him be.
        Assert.Equal(alaron.RecordName, alaron.Name);
        // Nothing more reaches the name entry.
        Assert.False(menu.TypeName('y'));
    }

    [Fact]
    public void BOnTheNameEntryGoesBackToTheList()
    {
        var menu = TitleMenu(Characters.Create(Characters.Alaron()));
        menu.Accept();
        Assert.True(menu.Back());
        Assert.Equal(SystemPage.List, menu.Page);
        Assert.Null(menu.Rename);
        Assert.Null(menu.Ended);
    }
}
