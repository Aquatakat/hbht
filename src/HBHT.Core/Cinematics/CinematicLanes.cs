namespace HBHT.Core.Cinematics;

/// <summary>A lane of a timeline, from the top.</summary>
public enum CinematicLane
{
    Ruler,
    Shots,

    /// <summary>The keys of a composed shot's camera, for the one that's chosen or under the playhead.</summary>
    Camera,
    Captions,
    Fades,
    Music,
}

/// <summary>What there is on a timeline to pick, by its shot and, for a caption or a fade, its place in the shot's list; for a key of the shot's camera, <paramref name="At"/> is its tick in the shot.</summary>
public readonly record struct CinematicPick(CinematicLane Lane, int Shot, int At = 0)
{
    public (int, int) Place => (Shot, At);
}

/// <summary>Something on a lane.</summary>
/// <param name="First">The tick it's from, to <paramref name="End"/>.</param>
/// <param name="Full">For a fade, the tick it's all its colour by.</param>
/// <param name="Row">How many rows down its lane it is: those that never show are under the others.</param>
public readonly record struct CinematicBar(CinematicPick Pick, int First, int Full, int End, int Row, CinematicFault Fault = CinematicFault.None);

/// <summary>Where one shot follows another, on the music lane, where the music of the first can go on into the second.</summary>
/// <param name="Shot">The shot after it.</param>
/// <param name="GoesOn">Whether it does.</param>
public readonly record struct CinematicCut(int Shot, int Tick, bool GoesOn);

/// <summary>What part of a bar is at a point.</summary>
public enum CinematicPart
{
    /// <summary>None of one.</summary>
    None,
    Body,
    Start,
    End,

    /// <summary>Where a fade has come to its colour.</summary>
    Full,
}

/// <summary>What's at a point of a timeline.</summary>
/// <param name="Tick">The tick that's over or under it.</param>
public readonly record struct CinematicHit(CinematicLane? Lane, CinematicPart Part, CinematicBar? Bar, int Tick);

/// <summary>
/// Where everything on a cinematic's timeline is drawn, and what's at a point of it (docs/systems/editor.md#a-cinematics-timeline): a ruler with a lane under it for each of the shots, captions, fades and music, zoomed
/// and scrolled along the clock. In pixels from the timeline's top left.
/// </summary>
public sealed class CinematicLanes
{
    public const float RulerHigh = 22, ShotHigh = 60, RowHigh = 24, KeysHigh = 34, MusicHigh = 22, Gap = 4;

    /// <summary>How wide a key's mark is, about its tick.</summary>
    public const float KeyWide = 13;

    /// <summary>As near as a tick is wide enough to see and to put things on.</summary>
    public const double ZoomMost = 8;

    /// <summary>How near something is to be, to be snapped to.</summary>
    public const float Near = 7;

    // How far either side of an edge it's taken hold of, and the most of a bar that each takes.
    private const float Edge = 5, EdgeShare = 0.3f;

    // How much there is to see past the end, where a shot can be put.
    private const float Beyond = 60;

    private CinematicTimeline? _timeline;
    private bool _isFitted = true;
    private int _captionRows = 1, _fadeRows = 1;

    public CinematicTimeline? Timeline => _timeline;

    /// <summary>The keys of the composed shot whose camera has the lane, or null for none.</summary>
    public ShotKeys? Camera { get; private set; }

    /// <summary>Whether there's a lane for a camera, which there is while the cinematic has a composed shot at all, so that nothing moves as the playhead goes from one shot to the next.</summary>
    public bool HasCamera => _timeline?.Cinematic.Shots.Any(s => s.Shot is not null) == true;

    public float Width { get; private set; }

    /// <summary>How many pixels a tick is.</summary>
    public double Zoom { get; private set; } = 0.1;

    /// <summary>The tick at the left edge.</summary>
    public double Scroll { get; private set; }

    /// <summary>Every bar, those drawn over others last.</summary>
    public IReadOnlyList<CinematicBar> Bars { get; private set; } = [];

    /// <summary>How tall all of it is.</summary>
    public float Height => TopOf(CinematicLane.Music) + MusicHigh + Gap;

    /// <summary>Shows a cinematic, or the same one after a change, from where it's zoomed and scrolled to; all of it is in sight until it's been zoomed.</summary>
    /// <param name="camera">The keys of the composed shot that's worked on.</param>
    public void Show(CinematicTimeline timeline, ShotKeys? camera = null)
    {
        (_timeline, Camera) = (timeline, camera);
        var bars = new List<CinematicBar>();
        for (var i = 0; i < timeline.Shots.Count; i++)
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Shots, i), timeline.Shots[i].First, timeline.Shots[i].End, timeline.Shots[i].End, 0));
        foreach (var mark in camera?.Marks ?? [])
        {
            var tick = TickOf(timeline, camera!.Shot, mark.Tick);
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Camera, camera.Shot, mark.Tick), tick, tick, tick + 1, 0, mark.Fault == ShotKeyFault.None ? CinematicFault.None : CinematicFault.Never));
        }
        _captionRows = Put(CinematicLane.Captions, timeline.Captions);
        _fadeRows = Put(CinematicLane.Fades, timeline.Fades);
        foreach (var piece in timeline.Music)
            bars.Add(new CinematicBar(new CinematicPick(CinematicLane.Music, piece.Shot), piece.First, piece.End, piece.End, 0));
        Bars = bars;
        Refit();

        int Put(CinematicLane lane, IReadOnlyList<CinematicMark> marks)
        {
            // Those that show come one after another. The others are under them, clear of each other.
            var ends = new List<int>();
            foreach (var m in marks.OrderBy(m => m.From))
            {
                var row = 0;
                var (first, end) = m.Fault == CinematicFault.Never ? (m.From, Math.Max(m.To, m.From + 1)) : (m.First, m.End);
                if (m.Fault == CinematicFault.Never)
                {
                    var free = ends.FindIndex(e => e <= first);
                    if (free < 0)
                    {
                        ends.Add(0);
                        free = ends.Count - 1;
                    }
                    (ends[free], row) = (end, free + 1);
                }
                bars.Add(new CinematicBar(new CinematicPick(lane, m.Shot, m.At), first, Math.Clamp(m.Full, first, end), end, row, m.Fault));
            }
            return ends.Count + 1;
        }
    }

    /// <summary>The tick of the timeline that a composed shot's tick is at: its first for one before its first picture, and after its last, past its end.</summary>
    public static int TickOf(CinematicTimeline timeline, int shot, int tick) => timeline.Shots[shot].First + Math.Max(tick, 1) - 1;

    public CinematicBar? BarOf(CinematicPick pick)
    {
        foreach (var bar in Bars)
        {
            if (bar.Pick == pick)
                return bar;
        }
        return null;
    }

    // ---- Along it -----------------------------------------------------------------------------------------------------------

    public float X(double tick) => (float)((tick - Scroll) * Zoom);

    /// <summary>The tick at a place across, which may be before the first or after the last.</summary>
    public int TickAt(float x) => (int)Math.Floor(x / Zoom + Scroll + 1e-6);

    /// <summary>The edge between two ticks that's nearest to a place across: that before the tick it's told by.</summary>
    public int EdgeAt(float x) => (int)Math.Round(x / Zoom + Scroll);

    // Half a minute where there's nothing yet.
    private int Length => _timeline is { Shots.Count: > 0 } ? Math.Max(_timeline.Length, 60) : 1800;

    private double ZoomLeast => Math.Max(1e-4, Math.Max(40, Width - Beyond) / Length);

    // With what never shows past the end, if there's any.
    private double ScrollMost => Math.Max(0, Math.Max(Length, Bars.Count == 0 ? 0 : Bars.Max(b => b.End)) + Beyond / Zoom - Width / Zoom);

    public void SetWidth(float width)
    {
        Width = width;
        Refit();
    }

    /// <summary>Has all of it in sight, and goes on having it as it grows.</summary>
    public void Fit()
    {
        _isFitted = true;
        Refit();
    }

    private void Refit()
    {
        if (_isFitted)
            (Zoom, Scroll) = (Math.Min(ZoomLeast, ZoomMost), 0);
        else
            SetScroll(Scroll);
    }

    /// <summary>Zooms by a factor, with what's at a place across staying there.</summary>
    public void ZoomBy(double factor, float x)
    {
        var at = x / Zoom + Scroll;
        var least = Math.Min(ZoomLeast, ZoomMost);
        Zoom = Math.Clamp(Zoom * factor, least, ZoomMost);
        _isFitted = Zoom <= least;
        SetScroll(at - x / Zoom);
    }

    public void SetScroll(double tick) => Scroll = Math.Clamp(tick, 0, ScrollMost);

    /// <summary>Scrolls by pixels.</summary>
    public void ScrollBy(double pixels) => SetScroll(Scroll + pixels / Zoom);

    /// <summary>Has a tick in sight, scrolling no more than it must, or as it's played, a page at a time.</summary>
    public void Bring(int tick, bool isPlayed = false)
    {
        var x = X(tick);
        var margin = Math.Min(24, Width / 4);
        if (x > Width - margin)
            SetScroll(isPlayed ? tick - margin / Zoom : tick - (Width - margin) / Zoom);
        else if (x < margin && (x < 0 || !isPlayed))
            SetScroll(tick - margin / Zoom);
    }

    /// <summary>The ticks the ruler has a line at, and which of them say their time: a round number of seconds or ticks apart, by how near it's looked at.</summary>
    public IEnumerable<(int Tick, bool IsMain)> Lines()
    {
        const float Apart = 64;
        var (main, small) = Steps.FirstOrDefault(s => s.Main * Zoom >= Apart, Steps[^1]);
        for (var tick = (long)Math.Floor(Scroll / small) * small; X(tick) <= Width; tick += small)
        {
            if (tick >= 0)
                yield return ((int)tick, tick % main == 0);
        }
    }

    private static readonly (int Main, int Small)[] Steps = [(10, 1), (30, 5), (60, 10), (120, 30), (300, 60), (600, 120), (900, 300), (1800, 300), (3600, 600), (7200, 1800), (18000, 3600), (36000, 7200)];

    // ---- Down it -----------------------------------------------------------------------------------------------------------

    public float TopOf(CinematicLane lane) => lane switch
    {
        CinematicLane.Ruler => 0,
        CinematicLane.Shots => RulerHigh + Gap,
        CinematicLane.Camera => TopOf(CinematicLane.Shots) + ShotHigh + Gap,
        CinematicLane.Captions => TopOf(CinematicLane.Camera) + (HasCamera ? KeysHigh + Gap : 0),
        CinematicLane.Fades => TopOf(CinematicLane.Captions) + _captionRows * RowHigh + Gap,
        _ => TopOf(CinematicLane.Fades) + _fadeRows * RowHigh + Gap,
    };

    public float HeightOf(CinematicLane lane) => lane switch
    {
        CinematicLane.Ruler => RulerHigh,
        CinematicLane.Shots => ShotHigh,
        CinematicLane.Camera => HasCamera ? KeysHigh : 0,
        CinematicLane.Captions => _captionRows * RowHigh,
        CinematicLane.Fades => _fadeRows * RowHigh,
        _ => MusicHigh,
    };

    /// <summary>Where the middle of a key's mark is, on a tick of the timeline: in the middle of that, once it's wide enough to tell, and where all of the first of them can be seen.</summary>
    public float KeyX(int tick) => X(tick) + (float)Math.Min(Zoom / 2, 4) is var x && tick == 0 && Scroll <= 0 ? Math.Max(x, KeyWide / 2) : x;

    /// <summary>Where a bar is: its left, top, width and height.</summary>
    public (float X, float Y, float Width, float Height) PlaceOf(CinematicBar bar)
    {
        var (x, end) = (X(bar.First), X(bar.End));
        var lane = bar.Pick.Lane;
        // A key is a moment, so its mark is about it.
        if (lane == CinematicLane.Camera)
            return (KeyX(bar.First) - KeyWide / 2, TopOf(lane), KeyWide, KeysHigh);
        return (x, TopOf(lane) + bar.Row * RowHigh, Math.Max(end - x, 2), lane is CinematicLane.Captions or CinematicLane.Fades ? RowHigh - 2 : HeightOf(lane));
    }

    /// <summary>The cuts that music can go on through or does: those after a shot that has any. Where they're too near each other to press, only the first is one.</summary>
    public IEnumerable<CinematicCut> Cuts()
    {
        if (_timeline is not { } timeline)
            yield break;
        var last = float.MinValue;
        for (var i = 1; i < timeline.Shots.Count; i++)
        {
            var (tick, shot) = (timeline.Shots[i].First, timeline.Cinematic.Shots[i]);
            var x = X(tick);
            // What's heard till the cut, but for the tick before it, which draws nothing.
            if (x - last < 2 * CutNear || !shot.MusicGoesOn && CinematicMusic.At(timeline.Cinematic, i - 1, 2).Sequence is null)
                continue;
            last = x;
            yield return new CinematicCut(i, tick, shot is { MusicGoesOn: true, Music: null });
        }
    }

    /// <summary>The cut that a point on the music lane is on, or null.</summary>
    public CinematicCut? CutAt(float x, float y)
    {
        if (y < TopOf(CinematicLane.Music) || y >= TopOf(CinematicLane.Music) + MusicHigh)
            return null;
        foreach (var cut in Cuts())
        {
            if (Math.Abs(x - X(cut.Tick)) <= CutNear)
                return cut;
        }
        return null;
    }

    /// <summary>How far either side of a cut is taken as on it.</summary>
    public const float CutNear = 8;

    /// <summary>What's at a point. Near an edge it's the edge, though never so much of a short bar that it couldn't be moved.</summary>
    /// <param name="chosen">What's chosen, whose edges come before those of what's beside it.</param>
    public CinematicHit At(float x, float y, CinematicPick? chosen = null)
    {
        CinematicLane? lane = null;
        foreach (var l in Enum.GetValues<CinematicLane>())
        {
            if (y >= TopOf(l) && y < TopOf(l) + HeightOf(l))
                lane = l;
        }
        var tick = TickAt(x);
        var best = new CinematicHit(lane, CinematicPart.None, null, tick);
        var (nearest, isChosen) = (float.MaxValue, false);
        foreach (var bar in Bars)
        {
            var (left, top, width, height) = PlaceOf(bar);
            if (y < top || y >= top + height || x < left - Edge || x > left + width + Edge)
                continue;
            var (part, off) = PartAt(bar, x, left, width);
            // Of two that meet, the one the point is in.
            off += x >= left && x < left + width ? 0 : 0.5f;
            var its = bar.Pick == chosen;
            if (part == CinematicPart.None || isChosen && !its || isChosen == its && off >= nearest)
                continue;
            (best, nearest, isChosen) = (best with { Part = part, Bar = bar }, off, its);
        }
        return best;
    }

    // Shots aren't stretched: a shot is as long as its length says.
    private (CinematicPart Part, float Off) PartAt(CinematicBar bar, float x, float left, float width)
    {
        if (bar.Pick.Lane == CinematicLane.Camera)
            return (CinematicPart.Body, Math.Abs(x - left - width / 2));
        var isIn = x >= left && x < left + width;
        if (bar.Pick.Lane is CinematicLane.Captions or CinematicLane.Fades)
        {
            var inside = Math.Min(Edge, width * EdgeShare);
            var full = X(bar.Full);
            // Where a fade is gone as it comes to its colour, it's how long it takes that's changed.
            if (bar.Pick.Lane == CinematicLane.Fades && Math.Abs(x - full) <= inside && full > left + inside && width >= 4 * Edge)
                return (CinematicPart.Full, Math.Abs(x - full));
            if (x >= left + width - inside)
                return (CinematicPart.End, Math.Abs(x - left - width));
            if (x < left + inside)
                return (CinematicPart.Start, Math.Abs(x - left));
        }
        // What's in it comes before the edge of what's beside it, but not by much.
        return isIn ? (CinematicPart.Body, Edge) : (CinematicPart.None, 0);
    }

    /// <summary>Where among the shots one let go at a place across would come: before the shot of that number, or after them all.</summary>
    public int GapAt(float x)
    {
        if (_timeline is not { } timeline)
            return 0;
        var at = x / Zoom + Scroll;
        var gap = 0;
        while (gap < timeline.Shots.Count && at > (timeline.Shots[gap].First + timeline.Shots[gap].End) / 2.0)
            gap++;
        return gap;
    }

    // ---- Snapping -----------------------------------------------------------------------------------------------------------

    /// <summary>What there is to snap to: the playhead, where shots begin, and where the other captions and fades come and go.</summary>
    /// <param name="moved">What's being moved, which isn't snapped to itself.</param>
    public IReadOnlyList<int> Snaps(int playhead, CinematicPick? moved)
    {
        var ticks = new HashSet<int> { playhead };
        foreach (var bar in Bars)
        {
            // One that never shows is where nothing else is.
            if (bar.Pick == moved || bar.Fault == CinematicFault.Never)
                continue;
            // Two keys can't be on one tick.
            if (bar.Pick.Lane == CinematicLane.Camera && moved?.Lane == CinematicLane.Camera)
                continue;
            ticks.Add(bar.First);
            if (bar.Pick.Lane == CinematicLane.Camera)
                continue;
            if (bar.Pick.Lane == CinematicLane.Fades)
                ticks.Add(bar.Full);
            else
                ticks.Add(bar.End);
        }
        return [.. ticks.Order()];
    }

    /// <summary>How far to shift something so that one of its edges is on something near by, with what that is; or none.</summary>
    /// <param name="edges">Where its edges are.</param>
    public (int By, int? On) Snap(IReadOnlyList<int> to, params ReadOnlySpan<int> edges)
    {
        (int By, int? On) best = (0, null);
        foreach (var edge in edges)
        {
            foreach (var tick in to)
            {
                if (Math.Abs(tick - edge) * Zoom <= Near && (best.On is null || Math.Abs(tick - edge) < Math.Abs(best.By)))
                    best = (tick - edge, tick);
            }
        }
        return best;
    }
}
