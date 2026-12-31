using HBHT.Core;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>The popups over trek, a menu of the base game's (<see cref="Menus.PopupMenu"/>), against 1.0's own arithmetic (docs/systems/menus.md#the-popup), and mods of it.</summary>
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

    /// <summary><c>TextBox_Centered</c>: as wide as the text up to its room, wrapping there, and as tall as that plus 5, in a box 8 wider whose middle is 4 to the right, with the text 4 in.</summary>
    [Fact]
    public void AMessageIsWhere10HasIt()
    {
        var font = TextLayout.Main(fixture.Data.Set);
        var use = Stepper;
        foreach (var room in new[] { 150, 120 })
        {
            foreach (var said in Texts())
            {
                var width = Math.Min(font.Width(said), room);
                var height = font.Height(said, 0, width) + 5;
                foreach (var (sx, sy) in Screens.Where(s => s.Height >= height))
                {
                    var run = Show(fixture.Data.Set, use, TrekPopup.Message(said, room), sx, sy);
                    var (x, y) = ((sx - width) / 2, (sy - height) / 2);
                    Assert.Equal(["message", "message_text"], run.Pieces.Select(p => p.Element));
                    Assert.Equal(new ScreenRect(x, y, x + width + 8, y + height), run.Pieces[0].Box);
                    Assert.Equal(BoxStyle.Popup.Fill, run.Pieces[0].Look!.Box!.Fill);
                    Assert.Equal(Letters(font.Print(said, x + 4, y + 4, new ScreenRect(x + 4, y, x + 4 + width, y + height + 4), default)), Letters(run.Pieces[1]));
                    Assert.Equal(new Rgba(225, 225, 225, 255), run.ColorOf(run.Pieces[1]));
                }
            }
        }
    }

    private static MenuRun Show(PluginSet plugins, MapObjectUse use, TrekPopup popup, int width = 320, int height = 240)
    {
        var run = new MenuRun(plugins, new PopupModel(use, popup), style: MenuStyles.For(plugins).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    /// <summary><c>TrapMenu::TakeDamage</c>: 16 wider than the widest line, and as tall for each as a line and 2 more.</summary>
    [Fact]
    public void WhatATrapDidIsWhere10HasIt()
    {
        var (text, font, use) = (MenuText.From(fixture.Data.Set), TextLayout.Main(fixture.Data.Set), Stepper);
        for (var hurt = 1; hurt <= 4; hurt++)
        {
            foreach (var name in new[] { "Al", "Alaron", "Mmmmmmmmmmmmmmm" })
            {
                var lines = Enumerable.Range(0, hurt).Select(i => text.Format(MenuText.TrapDamage, name, 7 + 31 * i)).Prepend(text[MenuText.TrapExploded]).ToList();
                foreach (var (sx, sy) in Screens)
                {
                    var run = Show(fixture.Data.Set, use, TrekPopup.Damage(string.Join('\n', lines)), sx, sy);
                    var width = lines.Max(l => font.Width(l)) + 16;
                    var height = (font.LineHeight() + 2) * lines.Count;
                    var (x, y) = ((sx - width) / 2, (sy - height) / 2);
                    Assert.Equal(["damage", "damage_text"], run.Pieces.Select(p => p.Element));
                    Assert.Equal(new ScreenRect(x, y, x + width + 8, y + height), run.Pieces[0].Box);
                    Assert.Equal(Letters(font.Print(string.Join('\n', lines), x + 4, y + 4, new ScreenRect(x + 4, y, x + 4 + width, y + height + 4), default)), Letters(run.Pieces[1]));
                    Assert.Equal(new Rgba(255, 255, 255, 255), run.ColorOf(run.Pieces[1]));
                }
            }
        }
    }

    /// <summary><c>WidgetChoiceDia::Update</c>: the question in its room, 10 more, then the answers, all in the middle; and where each is pointed at.</summary>
    [Fact]
    public void AQuestionIsWhere10HasItWithAnyNumberOfAnswers()
    {
        var (text, font, use) = (MenuText.From(fixture.Data.Set), TextLayout.Main(fixture.Data.Set), Stepper);
        string[] answers = [text[MenuText.TrapDisarm], text[MenuText.TrapExit], "Ask Again", "Wait", "Run"];
        var asked = new[] { MenuText.TrapSlightly, MenuText.TrapModerately, MenuText.TrapVery }.Select(d => MenuText.Fill(text[MenuText.TrapDanger], text[d])).Concat(Texts());
        foreach (var question in asked)
        {
            for (var n = 1; n <= answers.Length; n++)
            {
                foreach (var (sx, sy) in Screens)
                {
                    var popup = TrekPopup.Choice(question, 180, answers[..n]);
                    popup.Choices.Move(n - 1);
                    var run = Show(fixture.Data.Set, use, popup, sx, sy);
                    var (left, right) = (sx / 2 - 90, sx / 2 + 90);
                    var tall = font.Height(question, left, right);
                    var top = sy / 2 - (n * font.LineHeight() + tall + 10) / 2;
                    var under = top + tall + 10;
                    Assert.Equal(new ScreenRect(left, top, right, under + n * font.LineHeight()), run.Pieces[0].Box);
                    Assert.Equal(Letters(font.Print(question, left, top, new ScreenRect(left, top, right, under), default)), Letters(run.Pieces[1]));
                    Assert.Equal(new Rgba(225, 255, 225, 255), run.ColorOf(run.Pieces[1]));
                    for (var i = 0; i < n; i++)
                    {
                        var y = under + i * font.LineHeight();
                        Assert.Equal(Letters(font.Print(answers[i], left - 1, y, new ScreenRect(left - 1, under, right + 1, 999), default)), Letters(run.Pieces[2 + i]));
                        Assert.Equal(i == n - 1, run.Pieces[2 + i].IsChosen);
                        Assert.Equal(new ScreenRect(left, y, right, y + font.LineHeight()), run.Rows[i].Place);
                    }
                }
            }
        }
    }

    /// <summary>The cursor's answer goes from grey to white and back in 76 ticks, never more than 25 of 255 from 1.0's, which goes by whole 20ths (<c>WidgetScrollMenu.Step</c>).</summary>
    [Fact]
    public void TheCursorsAnswerPulsesInStepWith10s()
    {
        var use = Stepper;
        var run = Show(fixture.Data.Set, use, TrekPopup.Choice("a", 180, ["b", "c"]));
        var its = new MenuPulse(Cadence.FrameTicks);
        for (var i = 0; i < 400; i++)
        {
            var (was, now) = (its.Now(MenuPulse.ScrollFrom, MenuPulse.ScrollTo), run.ColorOf(run.Pieces[2]));
            Assert.InRange(now.R - was.R, -17, 25);
            Assert.InRange(now.A - was.A, -17, 25);
            Assert.Equal(new Rgba(225, 255, 225, 255), run.ColorOf(run.Pieces[3]));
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
        var popup = TrekPopup.Choice("a", 180, ["b", "c"]);
        Assert.Equal(2, Show(fixture.Data.Set, Stepper, popup).Rows.Count);
        Assert.Empty(Show(Load("""{ "patch": "aidyn:menu/popup", "elements": { "answers": null, "answer": null } }"""), Stepper, popup).Rows);
    }

    /// <summary>docs/modding.md's popup, over the game's.</summary>
    [Fact]
    public void TheGuidesPopupIsRecolouredWhereItWas()
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("```jsonc\n", guide.IndexOf("\n### Popups\n", StringComparison.Ordinal), StringComparison.Ordinal) + 9;
        var (was, now) = (Show(fixture.Data.Set, Stepper, TrekPopup.Message("a b")), Show(Load(guide[from..guide.IndexOf("\n```", from, StringComparison.Ordinal)]), Stepper, TrekPopup.Message("a b")));
        Assert.Equal(was.Pieces.Select(p => (p.Element, p.Box)), now.Pieces.Select(p => (p.Element, p.Box)));
        Assert.Equal((new Rgba(20, 30, 70, 220), null, 1f), (now.Pieces[0].Look!.Box!.Fill, now.Pieces[0].Look!.Box!.Feather, now.Pieces[0].Look!.Box!.Border));
        Assert.Equal(new Rgba(255, 225, 150, 255), now.ColorOf(now.Pieces[1]));
    }

    [Fact]
    public void AStillPopupAllocatesNothing()
    {
        var use = Stepper;
        var run = Show(fixture.Data.Set, use, TrekPopup.Message("a b c"));
        Tick(200);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Tick(5000);
        Assert.Equal((1, 0), (run.Layouts, GC.GetAllocatedBytesForCurrentThread() - before));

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
