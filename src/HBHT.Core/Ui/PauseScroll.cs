namespace HBHT.Core.Ui;

/// <summary>Where the pause menu's opening and closing is.</summary>
public enum PauseScrollPhase
{
    /// <summary>The world, frozen, darkening; the menu isn't built yet.</summary>
    Darkening,
    /// <summary>The scroll unrolling, the tabs showing between its rollers; no input yet.</summary>
    Unrolling,
    /// <summary>Open, taking input.</summary>
    Open,
    /// <summary>The scroll rolling up over the tabs.</summary>
    Rolling,
    /// <summary>Rolled up, the world brightening again.</summary>
    Brightening,
    /// <summary>Gone: trek goes on.</summary>
    Closed,
}

/// <summary>What the menu gives the scroll's actor this frame, which <see cref="PauseScroll.Step"/> and <see cref="PauseScroll.Close"/> return.</summary>
/// <param name="Request">The request to step it toward. The original's actors take one for a step and then go back to 0.</param>
/// <param name="Join">
/// Above 0, the frame of the request's state to enter it at instead of stepping, where the port runs one of the
/// scroll's animations on into another (<see cref="Actors.ActorStateMachine.Join"/>).
/// </param>
/// <param name="WorldHeld">Whether the World end's roller stands still this frame, held while the System end's runs on.</param>
/// <param name="WorldJoin">Above 0, the frame the World end's roller enters the request's state at, where it isn't the System end's.</param>
public readonly record struct ScrollCue(int Request, int Join = 0, bool WorldHeld = false, int WorldJoin = 0);

/// <summary>
/// The pause menu's opening and closing, frame by frame: the world darkening behind it, the 3D scroll unrolling and
/// rolling up, and the clip that shows the tabs only between its rollers (1.0's <c>PauseMenu.DarkenStep</c>
/// <c>0x8004847c</c>, <c>OpenStep</c> <c>0x8002f1d0</c>, <c>CloseStep</c> <c>0x8002f4d4</c> and <c>SlideOut</c>
/// <c>0x8002e9d0</c>). The scroll is actor <c>0x0E6B</c>, which the view plays: it gives the actor
/// the cue <see cref="Step"/> returns while <see cref="StepsScroll"/>. When it's open and when it has closed are counted here.
/// </summary>
/// <remarks>
/// <para>
/// The clip is in the 320-pixel frame's columns. The original cuts each tab's image to it, in x only, and draws
/// nothing of the tabs outside it. On the console the TV's overscan hides the frame's outer 16 columns, and the
/// original's clips stop short of the edges, behind it: Party's opens to 17 and 303. The port shows those columns, so
/// a side within a column of <see cref="Overscan"/> of the frame's edge counts as at it. The view also cuts the tabs
/// at the scroll's rollers, where it draws them, so a side at the frame's edge reaches the roller on that side, past
/// the frame on a wider screen.
/// </para>
/// <para>
/// The port's own, for screens wider and taller than the console's frame, where what the original's scroll does
/// beyond it shows. The user asked for these:
/// </para>
/// <list type="bullet">
/// <item>The Party tab's scroll runs on into the System and World tabs' opening, so its rollers go on out to their
/// ends, rather than jumping there as the original's does once it's past the frame. Its opening's last 9 frames are
/// their opening's first 9, so it joins theirs at frame 10. Closing from Party, their closing brings the rollers in to
/// the frame's edges, and then the Party tab's closing runs from its first frame, which is their closing's 31st.</item>
/// <item>The Party tab's scroll fades in as it rises into the frame and out as it drops out of it; the System and
/// World tabs fade out with their scroll as it rolls past the frame's edge, instead of the rolled-up scroll hanging
/// there.</item>
/// <item>Barter and training, which can't change tab, run on only a little way and hold there, the rollers just past
/// what the Party tab draws, its parchment's edges still under them.</item>
/// <item>A battle's pause on a turn has the System and Party tabs but no World tab, so its World end's roller holds where
/// barter's does while the System end's runs on out past the System tab. The view draws each end's
/// roller from a copy of the scroll of its own, so the two can be at different frames.</item>
/// <item>A battle's pause off a turn has the System tab alone, which unrolls and rolls up as barter does, the whole
/// scroll a tab over, centred on it (<see cref="CentredOnSystem"/>).</item>
/// </list>
/// </remarks>
public sealed class PauseScroll
{
    /// <summary>The tint the world darkens to: half (<c>PauseMenu.BackdropTint</c>).</summary>
    public const byte Dark = 0x80;

    /// <summary>How far the tint moves a frame, darkening and brightening.</summary>
    public const int TintStep = 10;

    /// <summary>The ticks the world takes to darken from 255 to <see cref="Dark"/>, or to brighten back: 13, the last step 7.</summary>
    public const int BrightenTicks = 13;

    /// <summary>The scroll's x in its scene for each tab, System, Party and World (<c>PauseMenu.SectionScrollX</c>, <c>0x800de9c8</c>).</summary>
    public static readonly float[] TabX = [27f, 0f, -26f];

    /// <summary>The scroll's camera: its height over the scene, looking straight down with −Z up the screen.</summary>
    public const float CameraHeight = 27f;

    // How each tab's clip opens, from the scroll's frame: until Start it's (Left, Right), and by End Left has
    // gone to 0 and Right to RightEnd, in a straight line that carries on until the animation ends.
    private readonly record struct Opening(int Request, int Start, int End, int Left, int Right, int RightEnd);

    // How each tab's clip closes: from the whole frame at Start, Left goes to LeftEnd and Right to RightEnd by End.
    // From FadeFrom the tabs and the scroll fade out, gone by the animation's end.
    private readonly record struct Closing(int Request, int Start, int End, int LeftEnd, int RightEnd, int FadeFrom);

    private const int System = 0, Party = 1;

    private static readonly Opening[] Openings =
    [
        new(22, 8, 36, 320, 320, 320),  // System: from the right.
        new(10, 36, 55, 160, 160, 320), // Party: from the middle out.
        new(22, 6, 35, 0, -5, 320),     // World: from the left.
    ];

    private static readonly Closing[] Closings =
    [
        new(11, 1, 31, 320, 320, 29), // System: to the right, fading once its roller reaches the frame's edge.
        new(19, 1, 14, 160, 160, 41), // Party: to the middle, fading as it drops out of the frame.
        new(11, 2, 32, 0, 0, 29),     // World: to the left.
    ];

    /// <summary>The frame of the System and World tabs' opening that the Party tab's runs on into: its last 9 frames are their first 9.</summary>
    private const int PartyRunsOnAt = 10;

    /// <summary>
    /// The frame of the System and World tabs' opening that barter and training hold at, running on as the Party tab's
    /// does: the rollers just past what the Party tab draws, its parchment's edges still under them. A frame sooner, the
    /// right roller covers the edge of Details' button; a frame later, the world shows between the parchment and both
    /// rollers.
    /// </summary>
    private const int HoldsAt = 11;

    /// <summary>The last frame of the System and World tabs' closing before the Party tab's: their frames 31 to 39 are its 1 to 9.</summary>
    private const int PartyClosingFrom = 30;

    /// <summary>The System and World tabs' closing is their opening backwards, two frames longer: its frame i shows about the opening's 40 − i.</summary>
    private const int Reversed = 40;

    /// <summary>The frames the Party tab's scroll fades in over as it rises into the frame.</summary>
    private const int RiseFrames = 12;

    /// <summary>The frame's width, which the clip is in.</summary>
    private const int FrameWidth = UiFrame.Width;

    /// <summary>The columns at each side of the frame that the TV's overscan hides: the captures are black over them.</summary>
    public const int Overscan = 16;

    /// <summary>A side of the clip this near the frame's edge counts as at it: the overscan, and the column more the Party tab's clip stops short of it.</summary>
    private const int ClipOverscan = Overscan + 1;

    /// <summary>The frames of the scroll's animations, by the request that plays each: idle, then the openings and the closings.</summary>
    private static int LengthOf(int request) => request switch { 0 => 11, 22 => 37, 11 => 39, _ => 53 };

    private readonly bool _brightens, _holds, _worldHolds, _systemAlone;
    /// <summary>
    /// What the System end's copy of the scroll plays, by its request, and the frame it's at, from 1: the menu's own count of what its cues come to, by the tick, so that when it takes presses and
    /// when it has closed hang on nothing that's drawn.
    /// </summary>
    private int _playing, _lastRequest;

    /// <summary>The frame of its animation that the System end's copy of the scroll is at, from 1.</summary>
    public int Frame { get; private set; } = 1;
    /// <summary>Whether the Party tab's scroll is running on into the other tabs' opening.</summary>
    private bool _runningOn;
    /// <summary>Closing from Party: the other tabs' closing, before the Party tab's own.</summary>
    private bool _rollingIn;
    /// <summary>Barter and training's scroll, run on as far as it goes and held there.</summary>
    private bool _held;
    /// <summary>The frame the scroll shows while running on or held.</summary>
    private int _shown;
    /// <summary>The World end's roller held while the System end's runs on, and the frame it holds at.</summary>
    private bool _worldHeld;
    private int _worldShown;
    /// <summary>Rolling up, the frame of the closing the World end's roller waits at until the System end's reaches it; 0 for none.</summary>
    private int _worldWaits;

    /// <param name="tab">The tab it opens on: 0 System, 1 Party, 2 World.</param>
    /// <param name="brightens">
    /// Whether the world brightens again after rolling up. The loot window and shops snap back (Game.Mode 7).
    /// </param>
    /// <param name="holds">
    /// Whether the scroll runs on only a little way and holds there, for barter and training, which can't change tab.
    /// </param>
    /// <param name="lastTab">
    /// The rightmost tab the menu has: the World tab's, or in a battle the Party tab's on a turn and the System tab's off
    /// one, where the World end's roller holds at that tab's right edge.
    /// </param>
    public PauseScroll(int tab, bool brightens = true, bool holds = false, int lastTab = 2)
    {
        Tab = tab;
        _brightens = brightens;
        _holds = holds;
        _worldHolds = lastTab == Party;
        _systemAlone = lastTab == System;
        _holds |= _systemAlone;
    }

    /// <summary>Whether the scroll is barter's a tab over, centred on the System tab, which it unrolls and rolls up as barter's does.</summary>
    public bool CentredOnSystem => _systemAlone;

    /// <summary>The tab whose opening and closing the scroll plays: the Party tab's for the System tab alone.</summary>
    private int Shape => _systemAlone ? Party : Tab;

    public PauseScrollPhase Phase { get; private set; }

    /// <summary>The tab the scroll opened on or rolls up from.</summary>
    public int Tab { get; set; }

    /// <summary>The world's brightness behind the menu, 255 to <see cref="Dark"/>, as each channel's multiplier.</summary>
    public byte Tint { get; private set; } = 255;

    /// <summary>Whether the tabs and the scroll are built and drawn: once the world has darkened, until the scroll has rolled up.</summary>
    public bool ShowsMenu => Phase is PauseScrollPhase.Unrolling or PauseScrollPhase.Open or PauseScrollPhase.Rolling;

    /// <summary>Whether the scroll's actor steps this frame. It holds still once rolled up, and in barter and training once run on.</summary>
    public bool StepsScroll => Phase is PauseScrollPhase.Unrolling or PauseScrollPhase.Rolling || Phase == PauseScrollPhase.Open && !_held;

    /// <summary>How opaque the tabs and the scroll are, 0 to 1.</summary>
    public float Alpha { get; private set; } = 1;

    /// <summary>
    /// The columns of the frame the tabs show between, or null for all of them. A side at the frame's edge, 0 or 320,
    /// reaches the roller on that side.
    /// </summary>
    public (int Left, int Right)? Clip { get; private set; } = (0, 0);

    /// <summary>
    /// One frame. The scroll starts each opening afresh, in its first state on its first frame, as the original builds it once the world has darkened. Returns what to give
    /// the scroll's actor this frame, if it <see cref="StepsScroll"/>: a new request once, then 0, as the original's actors reset theirs after each step
    /// (ADR 0019: an ending is returned).
    /// </summary>
    public ScrollCue Step()
    {
        var cue = StepPhase(Frame, LengthOf(_playing));
        if (StepsScroll)
            Count(cue);
        return cue.WorldJoin > 0 || !_worldHeld ? cue : cue with { WorldHeld = true };
    }

    /// <summary>
    /// Goes on as the scroll's actor does with a cue: a request enters its state on the first frame, holds it on the next as the request goes back to 0, and then goes on to its end, where it's idle.
    /// </summary>
    private void Count(ScrollCue cue)
    {
        if (cue.Join > 0)
        {
            (_playing, Frame) = (cue.Request, cue.Join);
            return;
        }
        var changed = cue.Request != _lastRequest;
        _lastRequest = cue.Request;
        if (Frame >= LengthOf(_playing) || changed && cue.Request != 0)
            (_playing, Frame) = (cue.Request, 1);
        else if (!changed)
            Frame++;
    }

    private ScrollCue StepPhase(int frame, int length)
    {
        ScrollCue cue = default;
        switch (Phase)
        {
            case PauseScrollPhase.Darkening:
                if (Tint > Dark)
                {
                    Tint = (byte)(Tint <= Dark + TintStep ? Dark : Tint - TintStep);
                    return cue;
                }
                Phase = PauseScrollPhase.Unrolling;
                cue = new(Openings[Shape].Request);
                Clip = OpenClip(Openings[Shape], 1);
                Alpha = Rise(1);
                return cue;
            case PauseScrollPhase.Unrolling:
                Clip = OpenClip(Openings[Shape], frame);
                Alpha = Rise(frame);
                if (frame <= Openings[Shape].Start || frame < length)
                    return cue;
                Phase = PauseScrollPhase.Open;
                if (Shape == Party)
                {
                    cue = new(Openings[System].Request, PartyRunsOnAt);
                    _runningOn = true;
                    _shown = PartyRunsOnAt;
                }
                return cue;
            case PauseScrollPhase.Open:
                Clip = null;
                Alpha = 1;
                if (!_runningOn)
                    return cue;
                if (_holds && frame >= HoldsAt)
                {
                    (_runningOn, _held, _shown) = (false, true, frame);
                    return cue;
                }
                if (_worldHolds && !_worldHeld && frame >= HoldsAt)
                    (_worldHeld, _worldShown) = (true, frame);
                _runningOn = frame < length;
                _shown = frame + 1;
                return cue;
            case PauseScrollPhase.Rolling:
                cue = cue with { WorldHeld = frame < _worldWaits };
                if (_rollingIn)
                {
                    Clip = null;
                    if (frame < PartyClosingFrom)
                        return cue;
                    _rollingIn = false;
                    _worldWaits = 0;
                    cue = new(Closings[Party].Request, 1);
                    return cue;
                }
                var closing = Closings[Shape];
                Clip = CloseClip(closing, frame);
                Alpha = frame <= closing.FadeFrom ? 1 : Math.Max(0, (float)(length - frame) / (length - closing.FadeFrom));
                if (frame <= closing.Start || frame < length)
                    return cue;
                // Rolled up: it brightens from this frame on.
                Phase = PauseScrollPhase.Brightening;
                Alpha = 0;
                if (!_brightens)
                    Tint = 255;
                goto case PauseScrollPhase.Brightening;
            case PauseScrollPhase.Brightening:
                if (Tint == 255)
                {
                    Phase = PauseScrollPhase.Closed;
                    return cue;
                }
                Tint = (byte)Math.Min(Tint + TintStep, 255);
                return cue;
        }
        return cue;
    }

    /// <summary>
    /// Starts rolling up from the tab showing (<c>PauseMenu.SlideOut</c>). Returns the cue the scroll's actor takes at once,
    /// as the original steps it once, so its next frame is the closing state's first; nothing while it's already rolling up.
    /// </summary>
    public ScrollCue Close(int tab)
    {
        if (Phase is PauseScrollPhase.Rolling or PauseScrollPhase.Brightening or PauseScrollPhase.Closed)
            return default;
        Tab = tab;
        Tint = Dark;
        Phase = PauseScrollPhase.Rolling;
        Clip = null;
        Alpha = 1;
        ScrollCue cue;
        if (Shape == Party)
        {
            // The other tabs' closing first, from where their opening has got to if it's still running on or held.
            _rollingIn = true;
            cue = _runningOn || _held ? new ScrollCue(Closings[System].Request, Reversed - _shown) : new ScrollCue(Closings[System].Request);
            (_runningOn, _held) = (false, false);
        }
        else
            cue = new ScrollCue(Closings[tab].Request);
        if (_worldHeld)
        {
            // The World end's roller turns back from where it holds, and waits there for the System end's to come to it.
            _worldHeld = false;
            _worldWaits = Reversed - _worldShown;
            cue = cue with { WorldJoin = _worldWaits };
        }
        Count(cue);
        return _worldHeld ? cue with { WorldHeld = true } : cue;
    }

    /// <summary>The Party tab's scroll fades in as it rises into the frame.</summary>
    private float Rise(int frame) => Shape == Party ? Math.Min(1, (float)frame / RiseFrames) : 1;

    private static (int, int)? OpenClip(Opening o, int frame)
    {
        if (frame <= o.Start)
            return Overscanned(o.Left, o.Right);
        var span = (float)(o.End - o.Start);
        var by = frame - o.Start;
        return Overscanned(o.Left + (int)(-o.Left / span * by), o.Right + (int)((o.RightEnd - o.Right) / span * by));
    }

    private static (int, int)? CloseClip(Closing c, int frame)
    {
        if (frame <= c.Start)
            return null;
        var span = (float)(c.End - c.Start);
        var by = frame - c.Start;
        return Overscanned((int)(c.LeftEnd / span * by), FrameWidth + (int)((c.RightEnd - FrameWidth) / span * by));
    }

    /// <summary>The original's clip, with a side in the overscan moved to the frame's edge; null if both are.</summary>
    private static (int, int)? Overscanned(int left, int right)
    {
        // An edge that has crossed the other, closing, keeps its place.
        if (left <= ClipOverscan && left <= right)
            left = 0;
        if (right >= FrameWidth - ClipOverscan && right >= left)
            right = FrameWidth;
        return (left, right) == (0, FrameWidth) ? null : (left, right);
    }
}
