namespace HBHT.Core.Ui;

/// <summary>
/// The menus' widget fade, one step of it (<c>MenuPopup.FadeIn</c>, <c>0x80032840</c>, <c>FadeOut</c>, <c>0x800328ac</c>):
/// a widget's alpha goes up <see cref="Step"/> a frame while it's under <see cref="Opaque"/> − <see cref="Step"/>, and then
/// to 255, and down <see cref="Step"/> a frame until it's that or less, and then to 0. So in it's 60, 120, 180, 240 and
/// 255, and out from 255 it's 195, 135, 75, 15 and 0. The popups (<see cref="PopupFade"/>), the journal, the
/// scripts' backdrop page fade alike, and the title's logo and the short pause by a smaller step. A menu's record has its
/// own fade, in ticks (<c>MenuRun</c>).
/// </summary>
/// <remarks>
/// It steps an alpha that the game waits by, and each owner decides when it starts and when it's done: a popup is gone at 0,
/// and the journal and the backdrop page are closed at 0. <c>ScreenFade</c> and the audio's
/// fades work differently in the original, and aren't this.
/// </remarks>
public static class WidgetFade
{
    /// <summary>How much the alpha changes a frame: 60 in five frames.</summary>
    public const int Step = 60;

    public const int Opaque = 255;

    /// <summary>The alpha one step more of fading in: <paramref name="step"/> more, until that would reach 255.</summary>
    public static int In(int alpha, int step = Step) => alpha < Opaque - step ? alpha + step : Opaque;

    /// <summary>The alpha one step more of fading out: <paramref name="step"/> less, to 0 once it's that or less.</summary>
    public static int Out(int alpha, int step = Step) => alpha <= step ? 0 : alpha - step;
}
