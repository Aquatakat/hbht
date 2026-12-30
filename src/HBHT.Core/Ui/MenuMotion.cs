namespace HBHT.Core.Ui;

/// <summary>
/// The menus' widget fade, one step of it (<c>MenuPopup.FadeIn</c>, <c>0x80032840</c>, <c>FadeOut</c>, <c>0x800328ac</c>):
/// a widget's alpha goes up <see cref="Step"/> a frame while it's under <see cref="Opaque"/> − <see cref="Step"/>, and then
/// to 255, and down <see cref="Step"/> a frame until it's that or less, and then to 0. So in it's 60, 120, 180, 240 and
/// 255, and out from 255 it's 195, 135, 75, 15 and 0. The popups (<see cref="PopupFade"/>), the journal, the
/// scripts' backdrop page and the System tab's pages fade alike, and the journal's arrows by a smaller step.
/// </summary>
/// <remarks>
/// It steps an alpha, and each owner decides when it starts and when it's done: a popup is gone at 0, the journal and the
/// backdrop page are closed at 0, and the System tab's outgoing page is dropped at 0. <c>ScreenFade</c> and the audio's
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

/// <summary>
/// The menu's tweens (<c>Tween.CreateShort</c> at <c>0x800cc880</c>, <c>Tween.CreateByte</c> <c>0x800ccb88</c> in 1.0): a
/// value moved from where it is to an end over so many frames, a step a frame, on a curve, and truncated to a
/// whole number each step. <see cref="MenuBlend{T}"/> counts the frames, and these are the curves.
/// </summary>
public static class MenuTween
{
    /// <summary>
    /// The share of the way a tween has gone after <paramref name="frame"/> of <paramref name="frames"/>, on its curve
    /// (<c>Tween.SineInOut</c>, <c>0x800e6590</c>): 0.5 × sin(π t − π/2) + 0.5, which starts and ends slowly.
    /// </summary>
    public static float Ease(int frame, int frames)
    {
        var t = Math.Clamp((float)frame / frames, 0, 1);
        return 0.5f * MathF.Sin(MathF.PI * t - MathF.PI / 2) + 0.5f;
    }

    /// <summary>
    /// The share of the way a tween on the ease-out curve has gone (<c>MenuTween.EaseOut</c>, <c>0x800e65c0</c>):
    /// sin(π t / 2), which starts quickly and ends slowly.
    /// </summary>
    public static float EaseOut(int frame, int frames) => MathF.Sin(MathF.PI / 2 * Math.Clamp((float)frame / frames, 0, 1));

    /// <summary>A value that far from <paramref name="from"/> to <paramref name="to"/>, truncated as the original's are.</summary>
    public static int Value(int from, int to, float ease) => (int)(from + (to - from) * ease);
}

/// <summary>
/// Changes under way that the menu draws as it was and as it is, by how much of each shows on a curve of
/// <see cref="MenuTween"/>: the Party tab's header changing over to another member, or pages sliding (<see cref="MenuStrip"/>).
/// The owner steps it a frame.
/// </summary>
/// <remarks>
/// <para>
/// A change can start while others are under way, which the original's menus hold off and the user chose. Each goes on its own
/// curve from its own start, and what's shown is their sum: one change alone goes just as the original's, several quicken
/// together with no jump, turning back does too, and it's all done as long after the last change as one takes. The shares
/// always add up to 1, and none is below 0.
/// </para>
/// <para>
/// A tween steps its frames and then finishes on the next, so the widget is busy one frame longer than it moves.
/// </para>
/// </remarks>
/// <typeparam name="T">What it changed from: the page shown before, or whatever the view needs of the old state.</typeparam>
/// <param name="frames">The frames a change takes.</param>
/// <param name="curve">The curve of <see cref="MenuTween"/> it goes on, from a frame and the frames.</param>
public sealed class MenuBlend<T>(int frames, Func<int, int, float> curve)
{
    private readonly List<(T From, int Frame)> _changes = [];

    /// <summary>Whether a change is under way.</summary>
    public bool Moving => _changes.Count > 0;

    /// <summary>How much of what's shown is as it is now, from 0 to 1.</summary>
    public float Now => Moving ? curve(_changes[^1].Frame, frames) : 1;

    /// <summary>What it was before each change under way, the oldest first, and how much of each still shows.</summary>
    public IReadOnlyList<(T From, float Share)> Past
    {
        get
        {
            var past = new (T, float)[_changes.Count];
            var left = 1f;
            for (var i = 0; i < past.Length; i++)
            {
                var gone = curve(_changes[i].Frame, frames);
                past[i] = (_changes[i].From, left - gone);
                left = gone;
            }
            return past;
        }
    }

    /// <summary>Starts a change from what it was.</summary>
    public void Start(T from) => _changes.Add((from, 0));

    /// <summary>Ends every change at once.</summary>
    public void Clear() => _changes.Clear();

    /// <summary>Steps the changes a frame.</summary>
    public void Step()
    {
        for (var i = 0; i < _changes.Count; i++)
            _changes[i] = _changes[i] with { Frame = _changes[i].Frame + 1 };
        _changes.RemoveAll(c => c.Frame > frames);
    }

    /// <summary>A number of each state, blended by how much of it shows: exact where they're all the same, and once it's done.</summary>
    public float Blend(float now, Func<T, float> was)
    {
        var value = now;
        foreach (var (from, share) in Past)
            value += (was(from) - now) * share;
        return value;
    }
}

/// <summary>
/// Pages side by side that slide past a window a page wide, as the saves and the Party tab's lists do. The page shown changes at
/// once and the strip slides to it, further and faster if it's changed again meanwhile (<see cref="MenuBlend{T}"/>).
/// </summary>
public sealed class MenuStrip(int frames, Func<int, int, float> curve)
{
    private readonly MenuBlend<int> _moves = new(frames, curve);

    /// <summary>The page shown, or being slid to.</summary>
    public int Page { get; private set; }

    /// <summary>Whether it's sliding.</summary>
    public bool Moving => _moves.Moving;

    /// <summary>Where the window is along the strip, in pages.</summary>
    public float Position => _moves.Blend(Page, page => page);

    /// <summary>The pages in the window, and how far right of it each is, in pages: the one shown at 0, or two while it slides.</summary>
    public IReadOnlyList<(int Page, float Offset)> InView
    {
        get
        {
            var position = Position;
            var first = (int)MathF.Floor(position);
            return first == position ? [(first, 0)] : [(first, first - position), (first + 1, first + 1 - position)];
        }
    }

    /// <summary>Slides so many pages on from the one shown.</summary>
    public void Move(int by)
    {
        _moves.Start(Page);
        Page += by;
    }

    /// <summary>Shows a page at once.</summary>
    public void Show(int page)
    {
        _moves.Clear();
        Page = page;
    }

    public void Step() => _moves.Step();
}
