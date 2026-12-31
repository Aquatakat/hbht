using HBHT.Core;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>The popups, a menu of the base game's (<see cref="Menus.PopupMenu"/>, docs/systems/menus.md#the-popup), with every text that the game puts in one, and mods of it.</summary>
public sealed class PopupMenuTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly (int Width, int Height)[] Screens = [(320, 240), (427, 240), (640, 360), (853, 480)];

    /// <summary>What steps popups, with nothing for A to reach.</summary>
    private static MapObjectUse Stepper => new(null!, null!, null!);

    /// <summary>What a text draws: every letter where it is on the screen.</summary>
    private static IEnumerable<(int, int, int, int, int, int)> Letters(MenuPiece piece) => Letters(piece.Text!, piece.Inside.Left, piece.Inside.Top);

    private static IEnumerable<(int, int, int, int, int, int)> Letters(TextRun run, int x = 0, int y = 0) => run.Glyphs.Select(g => (g.X + x, g.Y + y, g.SourceX, g.SourceY, g.Width, g.Height));

    /// <summary>Every text the game says in one, the longest and shortest of its own that it might, and some that wrap in every way.</summary>
    private IEnumerable<string> Texts()
    {
        var text = MenuText.From(fixture.Data.Set);
        foreach (var key in new[] { MenuText.SecretDoor, MenuText.TrapDisarmed, MenuText.LockNoOne })
            yield return text[key];
        yield return text.Format(MenuText.PickedUpGold, 1);
        yield return text.Format(MenuText.PickedUpGold, 65535);
        foreach (var name in new[] { "Al", "Alaron", "Mmmmmmmmmmmmmmm" })
        {
            yield return text.Format(MenuText.LockPicked, name);
            yield return text.Format(MenuText.LockTooTired, name);
            foreach (var how in new[] { MenuText.LockALittle, MenuText.LockDefinitely, MenuText.LockFar })
                yield return text.Format(MenuText.LockBeyond, text[how], name);
        }
        yield return "A new journal entry has been added.";
        yield return "a";
        for (var words = 2; words < 50; words++)
            yield return string.Join(' ', Enumerable.Range(0, words).Select(i => new string((char)('a' + i % 26), 1 + i * 7 % 11)));
    }

    /// <summary>What the pause menu's messages say, with the longest and the shortest that go in them, and what a trap did to one or to four.</summary>
    private IEnumerable<string> Said()
    {
        var text = MenuText.From(fixture.Data.Set);
        var hurt = from count in new[] { 1, 4 }
                   from name in new[] { "Al", "Alaron", "Mmmmmmmmmmmmmmm" }
                   select string.Join('\n', Enumerable.Range(0, count).Select(i => text.Format(MenuText.TrapDamage, name, 7 + 31 * i)).Prepend(text[MenuText.TrapExploded]));
        return Enumerable.Range(0, 600).Select(i => text[i]).Where(t => t.Length > 0).Distinct().Concat(Texts()).Concat(hurt);
    }

    private static readonly Rgba OffWhite = new(225, 225, 225, 255), Tan = new(200, 180, 100, 255);

    /// <summary>How wide a popup's words may be, and the room round them.</summary>
    private const int Wide = 180, Round = 4;

    /// <summary>A message is all there, in a box in the middle that's as large as it comes to.</summary>
    [Fact]
    public void AMessagesBoxIsAsLargeAsItComesTo()
    {
        var font = TextLayout.Main(fixture.Data.Set);
        foreach (var said in Said())
        {
            var (width, height) = (Math.Min(said.Split('\n').Max(l => font.Width(l)), Wide), font.Height(said, 0, Wide));
            foreach (var (sx, sy) in Screens.Where(s => s.Height >= height + 2 * Round))
            {
                var run = Show(fixture.Data.Set, Over(said), sx, sy);
                var (x, y) = ((sx - width) / 2, (sy - height) / 2);
                Assert.Equal(["message", "message_text"], run.Pieces.Select(p => p.Element));
                Assert.Equal(new ScreenRect(x - Round, y - Round, x + width + Round, y + height + Round), run.Pieces[0].Box);
                Assert.Equal(BoxStyle.Popup.Fill, run.Pieces[0].Look!.Box!.Fill);
                Assert.Equal(Letters(font.Print(said, x, y, new ScreenRect(x, y, x + width, 999), default)), Letters(run.Pieces[1]));
                Assert.Equal(OffWhite, run.ColorOf(run.Pieces[1]));
            }
        }
    }

    /// <summary>What a trap did has a line for each it hurt, whoever of the game's own they are.</summary>
    [Fact]
    public void WhatATrapDidHasALineForEach()
    {
        var (text, font) = (MenuText.From(fixture.Data.Set), TextLayout.Main(fixture.Data.Set));
        Assert.InRange(font.Width(text[MenuText.TrapExploded]), 1, Wide);
        foreach (var name in new[] { "Alaron", "Abrecan", "Arturo", "Becan", "Brenna", "Donovan", "Dougal", "Farris", "Godric", "Keelin", "Niesen", "Rheda", "Sholeh" })
            Assert.InRange(font.Width(text.Format(MenuText.TrapDamage, name, 100)), 1, Wide);
    }

    /// <summary>A question is over its answers, all in the middle, whatever it's about, and each answer is pointed at where it is. One that asks nothing is its answers alone.</summary>
    [Fact]
    public void AQuestionIsOverItsAnswers()
    {
        var (text, font) = (MenuText.From(fixture.Data.Set), TextLayout.Main(fixture.Data.Set));
        string[] answers = [text[MenuText.LeaveItemsYes], text[MenuText.LeaveItemsNo], SystemMenu.QuitToDesktop, SystemMenu.ReturnToTitle, text[MenuText.TrapDisarm]];
        var asked = new[] { MenuText.TrapSlightly, MenuText.TrapModerately, MenuText.TrapVery }.Select(d => MenuText.Fill(text[MenuText.TrapDanger], text[d]))
            .Concat(["", SystemMenu.Unsaved, SystemMenu.RendererQuestion]).Concat(Said());
        foreach (var question in asked)
        {
            var tall = question == "" ? 0 : font.Height(question, 0, Wide) + 8;
            for (var n = 1; n <= answers.Length; n++)
            {
                var height = tall + n * font.LineHeight();
                foreach (var (sx, sy) in Screens.Where(s => s.Height >= height + 2 * Round))
                {
                    var run = Show(fixture.Data.Set, Over(question, PopupAbout.Question, answers[..n]), sx, sy);
                    var (left, top) = ((sx - Wide) / 2, (sy - height) / 2);
                    Assert.Equal(new ScreenRect(left - Round, top - Round, left + Wide + Round, top + height + Round), run.Pieces[0].Box);
                    var said = run.Pieces.Where(p => p.Row < 0 && p.Text is not null).ToList();
                    Assert.Equal(question == "" ? 0 : 1, said.Count);
                    Assert.Equal(Letters(font.Print(question, left, top, new ScreenRect(left, top, left + Wide, 999), default)), said.SelectMany(Letters));
                    Assert.All(said, p => Assert.Equal(OffWhite, run.ColorOf(p)));
                    var rows = run.Pieces.Where(p => p.Row >= 0).ToList();
                    for (var i = 0; i < n; i++)
                    {
                        var y = top + tall + i * font.LineHeight();
                        Assert.Equal(Letters(font.Print(answers[i], left, y, new ScreenRect(left, y, left + Wide, 999), default)), Letters(rows[i]));
                        Assert.Equal(i == n - 1, rows[i].IsChosen);
                        Assert.Equal(i == n - 1 ? new Rgba(100, 100, 100, 100) : Tan, run.ColorOf(rows[i]));
                        Assert.Equal(new ScreenRect(left, y, left + Wide, y + font.LineHeight()), run.Rows[i].Place);
                    }
                }
            }
        }
    }

    private static MenuPopup Over(string text, PopupAbout about = PopupAbout.Anything, params string[] answers) => new(new MenuClock(), text, about, answers, () => answers.Length - 1);

    private static MenuRun Show(PluginSet plugins, MapObjectUse use, TrekPopup popup, int width = 320, int height = 240)
    {
        // One that using something put up has its clock.
        popup.Clock ??= use;
        return Show(plugins, popup, width, height);
    }

    private static MenuRun Show(PluginSet plugins, IPopup popup, int width, int height)
    {
        var run = new MenuRun(plugins, new PopupModel(popup), style: MenuStyles.For(plugins).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary>The cursor's answer goes from grey to white and back in 76 ticks, never more than 25 of 255 from 1.0's, which goes by whole 20ths (<c>WidgetScrollMenu.Step</c>).</summary>
    [Fact]
    public void TheCursorsAnswerPulsesInStepWith10s()
    {
        var use = Stepper;
        var run = Show(fixture.Data.Set, use, TrekPopup.Choice("a", ["b", "c"]));
        var its = new WidgetPulse(Cadence.FrameTicks);
        for (var i = 0; i < 400; i++)
        {
            var (was, now) = (its.Now(MenuPulse.ScrollFrom, MenuPulse.ScrollTo), run.ColorOf(run.Pieces[2]));
            Assert.InRange(now.R - was.R, -17, 25);
            Assert.InRange(now.A - was.A, -17, 25);
            Assert.Equal(Tan, run.ColorOf(run.Pieces[3]));
            use.Step();
            its.Step();
            run.Update();
        }
    }

    // ---- Coming, going and closing -------------------------------------------------------------------------------------------

    /// <summary>The base game's menu is whole when the core has its popup open, and gone when that is.</summary>
    [Fact]
    public void ItsMenuIsWholeAsItOpensAndGoneAsItIs()
    {
        var use = Stepper;
        use.Tell("a");
        var run = Show(fixture.Data.Set, use, use.Popup!);
        Assert.Equal(0, run.Opacity);
        var popup = use.Popup!;
        for (var i = 1; i <= 8; i++)
        {
            Assert.Equal(popup.IsOpen, use.Press(MenuAction.Down));
            use.Step();
            run.Update();
            Assert.Equal((popup.IsOpen, MathF.Min(i / 4f, 1)), (run.Opacity == 1, run.Opacity));
        }
        Assert.True(use.Press(MenuAction.Accept));
        Assert.Equal((null, popup), (use.Popup, use.Leaving));
        for (var i = 1; i <= 4; i++)
        {
            use.Step();
            run.Update();
            Assert.Equal((popup.IsGone, 1 - i / 4f), (run.Opacity == 0, run.Opacity));
        }
        Assert.Null(use.Leaving);
    }

    private PluginSet Load(string records)
    {
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", records)]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    /// <summary>Whatever a mod's menu takes to come and go, or leaves out, the press that closes a popup is the core's, on the tick it always is.</summary>
    [Theory]
    [InlineData("""{ "patch": "aidyn:menu/popup", "fadeIn": 3600, "fadeOut": 3600 }""")]
    [InlineData("""{ "patch": "aidyn:menu/popup", "elements": { "answers": null, "answer": null } }""")]
    [InlineData("""{ "patch": "aidyn:menu/popup", "elements": { "popup": { "opacity": 0 } } }""")]
    public void AModsPopupIsClosedAsTheGamesIs(string records)
    {
        Assert.Equal(Played(fixture.Data.Set), Played(Load(records)));

        static string Played(PluginSet plugins)
        {
            var (said, use) = (new List<string>(), Stepper);
            foreach (var press in new[] { MenuAction.Accept, MenuAction.Back })
            {
                use.Tell("a");
                var run = Show(plugins, use, use.Popup!);
                for (var i = 0; i < 12; i++)
                {
                    said.Add($"{i} {use.Popup?.IsOpen} {use.Leaving?.IsGone} {use.Press(press)}");
                    use.Step();
                    run.Update();
                }
            }
            return string.Join("; ", said);
        }
    }

    /// <summary>With no list of answers there's nothing to aim at, so the game takes a click anywhere as A (<c>Game.TalkPointer</c>).</summary>
    [Fact]
    public void AMenuWithNoAnswersInItHasNoRowsToPointAt()
    {
        var popup = TrekPopup.Choice("a", ["b", "c"]);
        Assert.Equal(2, Show(fixture.Data.Set, Stepper, popup).Rows.Count);
        Assert.Empty(Show(Load("""{ "patch": "aidyn:menu/popup", "elements": { "answers": null, "answer": null } }"""), Stepper, popup).Rows);
    }

    /// <summary>docs/modding-menus.md's popup, over the game's.</summary>
    [Fact]
    public void TheGuidesPopupIsRecolouredWithRoomInsideItsLine()
    {
        var set = Load(GuideText.Example("Popups"));
        var (was, now) = (Show(fixture.Data.Set, Stepper, TrekPopup.Message("a b")), Show(set, Stepper, TrekPopup.Message("a b")));
        Assert.Equal(was.Pieces.Select(p => p.Element), now.Pieces.Select(p => p.Element));
        Assert.Equal((new Rgba(20, 30, 70, 220), null, 1f), (now.Pieces[0].Look!.Box!.Fill, now.Pieces[0].Look!.Box!.Feather, now.Pieces[0].Look!.Box!.Border));
        Assert.Equal(new Rgba(255, 225, 150, 255), now.ColorOf(now.Pieces[1]));

        // Whatever a popup's about, its words are clear of the line.
        foreach (var situation in MenuSituations.Of(MenuKind.Popup))
        {
            var run = new MenuRun(set, situation.Make(set));
            run.Resize(320, 240);
            run.Update();
            var box = Assert.Single(run.Pieces, p => p.Look?.Id.ToString() == "aidyn:menulook/popup_box").Box;
            Assert.All(run.Pieces.Where(p => p.Text is not null), p => Assert.True(p.Box.Left >= box.Left + 7 && p.Box.Right <= box.Right - 7 && p.Box.Top >= box.Top + 7 && p.Box.Bottom <= box.Bottom - 7, $"{situation.Key}: {p.Element} is at {p.Box}, in {box}"));
        }
    }

    [Fact]
    public void AStillPopupAllocatesNothing()
    {
        var use = Stepper;
        var run = Show(fixture.Data.Set, use, TrekPopup.Message("a b c"));
        Tick(200);
        Assert.Equal(0, Allocations.Of(() => Tick(1000)));
        Assert.Equal(1, run.Layouts);

        void Tick(int ticks)
        {
            for (; ticks > 0; ticks--)
            {
                use.Step();
                run.Update();
            }
        }
    }
}
