using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// Something on a timeline that's held: what's to become of it by where the mouse is (docs/systems/editor.md#a-cinematics-timeline). It goes by the cinematic as it was when it was taken hold of.
/// </summary>
public sealed class CinematicDrag
{
    private readonly CinematicTimeline _timeline;
    private readonly CinematicMark _mark;
    private readonly CinematicTiming _was;
    private readonly IReadOnlyList<int> _snaps;
    private readonly int _from;

    /// <param name="lanes">The timeline as it is.</param>
    /// <param name="hit">What was taken hold of, at <paramref name="x"/>.</param>
    public CinematicDrag(CinematicLanes lanes, CinematicHit hit, float x, int playhead)
    {
        (_timeline, Bar, Part) = (lanes.Timeline!, hit.Bar!.Value, hit.Part);
        _from = lanes.EdgeAt(x);
        _snaps = lanes.Snaps(playhead, Bar.Pick);
        if (Bar.Pick.Lane is CinematicLane.Captions or CinematicLane.Fades)
        {
            _mark = (Bar.Pick.Lane == CinematicLane.Captions ? _timeline.Captions : _timeline.Fades).First(m => (m.Shot, m.At) == Bar.Pick.Place);
            _was = Timing = CinematicEdits.TimingOf(_timeline.Cinematic, Bar.Pick);
        }
        Before = Bar.Pick.Shot;
        (_keys, KeyTick) = (lanes.Camera, Bar.Pick.At);
    }

    private readonly ShotKeys? _keys;

    public CinematicBar Bar { get; }

    public CinematicPart Part { get; }

    /// <summary>For a caption or a fade, when it's to be.</summary>
    public CinematicTiming Timing { get; private set; }

    /// <summary>For a shot, which it's to go before.</summary>
    public int Before { get; private set; }

    /// <summary>For a key of a shot's camera, the tick of the shot it's to be at.</summary>
    public int KeyTick { get; private set; }

    /// <summary>For a key, whether another has the tick it was put on, so that it's beside that.</summary>
    public bool IsBeside { get; private set; }

    /// <summary>What it's been snapped to, a tick, or null for nothing.</summary>
    public int? On { get; private set; }

    /// <summary>Whether letting go now would change anything.</summary>
    public bool IsChange => Bar.Pick.Lane switch
    {
        CinematicLane.Shots => Before != Bar.Pick.Shot && Before != Bar.Pick.Shot + 1,
        CinematicLane.Camera => KeyTick != Bar.Pick.At,
        _ => Timing != _was,
    };

    /// <summary>The mouse is somewhere else.</summary>
    public void To(CinematicLanes lanes, float x, bool snaps)
    {
        On = null;
        if (Bar.Pick.Lane == CinematicLane.Shots)
        {
            Before = lanes.GapAt(x);
            return;
        }
        var by = lanes.EdgeAt(x) - _from;
        if (by == 0)
        {
            (Timing, KeyTick, IsBeside) = (_was, Bar.Pick.At, false);
            return;
        }
        if (Bar.Pick.Lane == CinematicLane.Camera)
        {
            // It stays in its shot, among the ticks that are seen.
            var to = Bar.First + by;
            Snap(ref to, to);
            var want = to - _timeline.Shots[Bar.Pick.Shot].First + 1;
            KeyTick = _keys!.Free(want, Bar.Pick.At);
            IsBeside = KeyTick != Math.Clamp(want, 1, Math.Max(1, _keys.Last));
            if (KeyTick != want)
                On = null;
            return;
        }
        if (Part == CinematicPart.Body)
        {
            var (first, end) = (Bar.First + by, Bar.End + by);
            Snap(ref first, first, Bar.Pick.Lane == CinematicLane.Fades ? Bar.Full + by : end);
            // It's in the shot that it comes on in.
            var last = _timeline.Shots[^1];
            first = Math.Clamp(first, 0, last.First + Math.Max(0, last.Drawn - 1));
            var shot = _timeline.ShotAt(first);
            Timing = _was with { Shot = shot, Start = _timeline.TimeAt(shot, first) };
            return;
        }
        var span = _timeline.Shots[_was.Shot];
        var edge = (Part switch { CinematicPart.Start => Bar.First, CinematicPart.Full => Bar.Full, _ => Bar.End }) + by;
        Snap(ref edge, edge);
        switch (Part)
        {
            case CinematicPart.Start:
                // Its other end stays where it is.
                var gone = Bar.Pick.Lane == CinematicLane.Captions ? _was.Start + _was.Length : _mark.Full;
                edge = Math.Clamp(edge, span.First, Math.Max(span.First, Math.Min(span.First + span.Drawn, Bar.Pick.Lane == CinematicLane.Captions ? Bar.End : Bar.Full) - 1));
                var start = _timeline.TimeAt(_was.Shot, edge);
                Timing = _was with { Start = start, Length = Bar.Pick.Lane == CinematicLane.Captions ? gone - start : _timeline.Between(edge, gone) };
                break;
            case CinematicPart.End when Bar.Pick.Lane == CinematicLane.Fades:
                // How long the colour's held is what's left of it, but for the ticks the game adds.
                var (ramp, stays) = CinematicPlayer.FadeTicks(new CinematicFade(CinematicFadeColor.Black, 0, _was.Length, 0));
                Timing = _was with { Hold = Math.Max(0, _timeline.Between(_mark.From, edge) - ramp - stays) };
                break;
            default:
                Timing = _was with { Length = Math.Max(1, _timeline.Between(_mark.From, Math.Max(edge, _mark.From + 1))) };
                break;
        }

        void Snap(ref int moved, params ReadOnlySpan<int> edges)
        {
            if (!snaps)
                return;
            (var more, On) = lanes.Snap(_snaps, edges);
            moved += more;
        }
    }
}
