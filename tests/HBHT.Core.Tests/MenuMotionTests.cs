using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The menus' widget fades, pulses and tweens, tick by tick, against the arithmetic each was written with: the fade's
/// 60 a step (<c>MenuPopup.FadeIn</c>, <c>0x80032840</c>, <c>FadeOut</c>, <c>0x800328ac</c>), the dialogue box's 24-step
/// pulse and the frame counter every tween shares.
/// </summary>
public class MenuMotionTests
{
    // The fade as every owner first wrote it.
    private static int In(int alpha) => alpha < 195 ? alpha + 60 : 255;

    private static int Out(int alpha) => alpha < 61 ? 0 : alpha - 60;

    /// <summary>How many steps a fade can have opened for before it closes.</summary>
    private static IEnumerable<int> OpenedFor() => Enumerable.Range(0, 7);

    private static List<int> Expected(int openSteps, int closeSteps)
    {
        List<int> alphas = [];
        var alpha = 0;
        for (var i = 0; i < openSteps; i++)
            alphas.Add(alpha = In(alpha));
        for (var i = 0; i < closeSteps; i++)
            alphas.Add(alpha = Out(alpha));
        return alphas;
    }

    [Fact]
    public void TheJournalsBookFadesAsTheWidgetsDoFromWhereverItCloses()
    {
        var entries = new List<(string, bool)> { ("a", false) };
        foreach (var open in OpenedFor())
        {
            var journal = new JournalMenu(new TextLayout(TextLayoutTests.Font()), entries, "none");
            List<int> alphas = [];
            for (var i = 0; i < open; i++)
            {
                journal.Step();
                alphas.Add(journal.Alpha);
            }
            journal.Close();
            for (var i = 0; i < 8; i++)
            {
                journal.Step();
                alphas.Add(journal.Alpha);
            }
            Assert.Equal(Expected(open, 8), alphas);
            Assert.True(journal.Closed);
        }
    }

    [Fact]
    public void ABackdropPageFadesAsTheWidgetsDoFromWhereverItCloses()
    {
        foreach (var open in OpenedFor())
        {
            var page = new BackdropPage(new TextLayout(TextLayoutTests.Font()), BackdropStyle.Book);
            List<int> alphas = [];
            List<bool> closed = [];
            for (var i = 0; i < open; i++)
            {
                page.Step();
                alphas.Add(page.Alpha);
            }
            page.Close();
            for (var i = 0; i < 8; i++)
            {
                page.Step();
                alphas.Add(page.Alpha);
                closed.Add(page.Closed);
            }
            Assert.Equal(Expected(open, 8), alphas);
            Assert.Equal(alphas.Skip(open).Select(a => a == 0), closed);
        }
    }

    [Fact]
    public void APopupFadesAsTheWidgetsDoFromWhereverItCloses()
    {
        foreach (var open in OpenedFor())
        {
            var fade = new PopupFade();
            List<int> alphas = [];
            for (var i = 0; i < open; i++)
            {
                fade.Advance();
                alphas.Add(fade.Alpha);
            }
            fade.Close();
            for (var i = 0; i < 8; i++)
            {
                fade.Advance();
                alphas.Add(fade.Alpha);
            }
            Assert.Equal(Expected(open, 8), alphas);
            Assert.True(fade.IsGone);
        }
    }

    // The conversation's pulse as it was written: a step every FrameTicks ticks, 0 up to 23 and back, which a new page restarts but not the ticks counting toward the next step.
    [Fact]
    public void APulseWorkedOutFromTheTickIsTheOneThatsStepped()
    {
        const int frames = 24;
        var (from, to) = (new Rgba(200, 180, 100, 255), new Rgba(50, 45, 25, 63));
        var stepped = new MenuPulse(Cadence.FrameTicks, frames);
        int pulse = 0, sign = 1, ticks = 0, started = 0;
        for (var tick = 1; tick <= 5 * frames * Cadence.FrameTicks; tick++)
        {
            if (tick % 37 == 36)
            {
                stepped.Restart();
                (pulse, sign, started) = (0, 1, tick - 1);
            }
            stepped.Step();
            if (++ticks >= Cadence.FrameTicks)
            {
                ticks = 0;
                pulse += sign;
                if (pulse == 0 || pulse >= frames - 1)
                    sign = -sign;
            }
            byte Blend(byte f, byte t) => (byte)(f + (t - f) / frames * pulse);
            var expected = new Rgba(Blend(from.R, to.R), Blend(from.G, to.G), Blend(from.B, to.B), Blend(from.A, to.A));
            Assert.Equal(expected, stepped.Now(from, to));
            Assert.Equal(expected, MenuPulse.At(tick, started, Cadence.FrameTicks, frames, from, to));
        }
    }
}
