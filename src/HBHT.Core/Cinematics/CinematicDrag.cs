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
        if (Bar.Pick.Lane == CinematicLane.Sounds)
        {
            _was = Timing = CinematicEdits.TimingOf(_timeline.Cinematic, Bar.Pick);
            // One that plays once is over when it is, and one that the cinematic's end cuts off would have gone on.
            _over = Bar.First + (_was.Length > 0 ? _was.Length : lanes.Sounds.First(s => (s.Shot, s.At) == Bar.Pick.Place).Natural ?? 1);
        }
        if (Bar.Pick.Lane is CinematicLane.Captions or CinematicLane.Fades)
        {
            _mark = (Bar.Pick.Lane == CinematicLane.Captions ? _timeline.Captions : _timeline.Fades).First(m => (m.Shot, m.At) == Bar.Pick.Place);
            _was = Timing = CinematicEdits.TimingOf(_timeline.Cinematic, Bar.Pick);
        }
        if (Bar.Pick.IsDissolve)
        {
            (Dissolve, _most) = (_wasDissolve = _timeline.Shots[Bar.Pick.Shot].Dissolve, CinematicEdits.MostDissolve(_timeline.Cinematic.Shots, Bar.Pick.Shot));
            // It ends where the shot before it does, and what's after that moves as it's made longer.
            _snaps = [.. _snaps.Where(t => t != Bar.First && t < Bar.End)];
        }
        Before = Bar.Pick.Shot;
        KeyTick = Bar.Pick.At;
        if (Bar.Pick.IsMove && lanes.Camera is { Move: { } move } of)
        {
            // Anywhere that some of it is seen.
            (KeyTick, _last, _least) = (move.Start, of.Last, 2 - Math.Max(1, move.Length));
            _free = (tick, _) => Math.Clamp(tick, _least, _last);
        }
        else if (Bar.Pick.Lane == CinematicLane.Camera)
            (_free, _last) = (lanes.Camera!.Free, lanes.Camera.Last);
        else if (Bar.Pick.Lane == CinematicLane.Cast && lanes.Cast!.Of(Bar.Pick.Who) is { } lane)
            (_free, _last) = ((tick, moved) => lane.Free(Bar.Pick.Part, tick, moved), lane.Last);
        else if (Bar.Pick.Lane == CinematicLane.Shakes && lanes.Camera is { } shaken)
        {
            // One may begin before the shot does, and be over after it, so long as some of it is seen.
            Length = _wasLength = shaken.Record.Camera.Shakes!.First(s => s.Tick == Bar.Pick.At).Length;
            (_others, _last) = ([.. shaken.Record.Camera.Shakes!.Select(s => s.Tick).Where(t => t != Bar.Pick.At)], shaken.Last);
        }
        else if (Bar.Pick.Lane == CinematicLane.Effects && lanes.Camera is { } burnt)
        {
            var effect = burnt.Record.Effects!.First(e => e.Key == Bar.Pick.Who);
            (KeyTick, Length, _wasLength, _last, _playsOnce) = (effect.Tick, lanes.Extras.EndOf(effect) - effect.Tick, lanes.Extras.EndOf(effect) - effect.Tick, burnt.Last, effect.Length is null);
        }
        else if (Bar.Pick.Lane == CinematicLane.Weather && lanes.Camera is { } under)
        {
            (_others, _last) = ([.. (Bar.Pick.IsLightning ? under.Record.Weather!.Lightning!.Select(s => s.Tick) : under.Record.Weather!.Path.Select(k => k.Tick)).Where(t => t != Bar.Pick.At)], under.Last);
            _free = (tick, moved) =>
            {
                tick = Math.Clamp(tick, 1, Math.Max(1, _last));
                // Beside the one that's there, on the side it came from, or on the other where that's the shot's end.
                var (to, way) = (tick, moved <= tick ? -1 : 1);
                while (_others.Contains(to))
                    to += way;
                if (to < 1 || to > Math.Max(1, _last))
                {
                    to = tick;
                    while (_others.Contains(to))
                        to -= way;
                }
                return to;
            };
        }
        _wasAt = KeyTick;
    }

    private readonly int _over;
    private readonly bool _playsOnce;

    /// <summary>For an effect, how many ticks it's to go on for, or null to play once, as it does till either end of it has been moved.</summary>
    public int? EffectLength => _playsOnce && Length == _wasLength ? null : Length;

    private readonly int _wasLength;
    private readonly HashSet<int> _others = [];

    private readonly int _wasDissolve, _most;
    private readonly Func<int, int, int>? _free;
    private readonly int _wasAt;
    private readonly int _last, _least = 1;

    public CinematicBar Bar { get; }

    public CinematicPart Part { get; }

    /// <summary>For a caption, a fade or a sound, when it's to be.</summary>
    public CinematicTiming Timing { get; private set; }

    /// <summary>For a shot, which it's to go before.</summary>
    public int Before { get; private set; }

    /// <summary>For a dissolve, how many ticks it's to be over: none for a cut.</summary>
    public int Dissolve { get; private set; }

    /// <summary>For a key of a shot's camera or something of its cast's, the tick of the shot it's to be at.</summary>
    public int KeyTick { get; private set; }

    /// <summary>For a shake or an effect, how many ticks it's to last, from <see cref="KeyTick"/>.</summary>
    public int Length { get; private set; }

    /// <summary>For a key, whether another has the tick it was put on, so that it's beside that.</summary>
    public bool IsBeside { get; private set; }

    /// <summary>What it's been snapped to, a tick, or null for nothing.</summary>
    public int? On { get; private set; }

    /// <summary>Whether letting go now would change anything.</summary>
    public bool IsChange => Bar.Pick.Lane switch
    {
        _ when Bar.Pick.IsDissolve => Dissolve != _wasDissolve,
        CinematicLane.Shots => Before != Bar.Pick.Shot && Before != Bar.Pick.Shot + 1,
        CinematicLane.Shakes or CinematicLane.Effects => (KeyTick, Length) != (_wasAt, _wasLength),
        CinematicLane.Camera or CinematicLane.Cast or CinematicLane.Weather => KeyTick != _wasAt,
        _ => Timing != _was,
    };

    /// <summary>The mouse is somewhere else.</summary>
    public void To(CinematicLanes lanes, float x, bool snaps)
    {
        On = null;
        if (Bar.Pick.IsDissolve)
        {
            // Longer as either end's taken away from its middle. Its end stays where the shot before is over.
            var further = lanes.EdgeAt(x) - _from;
            if (Part == CinematicPart.Start && further != 0)
            {
                var start = Bar.First + further;
                Snap(ref start, start);
                further = start - Bar.First;
            }
            Dissolve = Math.Clamp(_wasDissolve + (Part == CinematicPart.End ? further : -further), 0, Math.Max(_most, _wasDissolve));
            return;
        }
        if (Bar.Pick.Lane == CinematicLane.Shots)
        {
            Before = lanes.GapAt(x);
            return;
        }
        var by = lanes.EdgeAt(x) - _from;
        if (by == 0)
        {
            (Timing, KeyTick, Length, IsBeside) = (_was, _wasAt, _wasLength, false);
            return;
        }
        if (Bar.Pick.Lane is CinematicLane.Camera or CinematicLane.Cast or CinematicLane.Weather)
        {
            // It stays in its shot, among the ticks that are seen. A cue may end on something as well as begin on it.
            var to = (Bar.Pick.IsMove ? _timeline.Shots[Bar.Pick.Shot].First + _wasAt - 1 : Bar.First) + by;
            if (Bar.Pick.Part is ShotCastPart.Cue or ShotCastPart.Move && Bar.Full > Bar.First + 1)
                Snap(ref to, to, Bar.Full + by);
            else
                Snap(ref to, to);
            var want = to - _timeline.Shots[Bar.Pick.Shot].First + 1;
            KeyTick = _free!(want, Bar.Pick.At);
            IsBeside = KeyTick != Math.Clamp(want, _least, Math.Max(1, _last));
            if (KeyTick != want)
                On = null;
            return;
        }
        if (Bar.Pick.Lane is CinematicLane.Shakes or CinematicLane.Effects)
        {
            var from = _timeline.Shots[Bar.Pick.Shot].First - 1;
            var (starts, over) = (_wasAt + from, _wasAt + _wasLength + from);
            // Which of its ends goes with the mouse, the other staying where it is, or both.
            var to = Part == CinematicPart.End ? over + by : starts + by;
            if (Part == CinematicPart.Body)
                Snap(ref to, to, to + _wasLength);
            else
                Snap(ref to, to);
            if (Part == CinematicPart.End)
            {
                Length = Math.Max(Math.Max(1, 2 - _wasAt), to - starts);
                return;
            }
            var (least, most) = Part == CinematicPart.Body ? (2 - _wasLength, _last) : (int.MinValue, Math.Min(_last, _wasAt + _wasLength - 1));
            KeyTick = Math.Clamp(to - from, least, Math.Max(least, most));
            // Two can't begin on one tick.
            while (_others.Contains(KeyTick))
                KeyTick += by > 0 ? -1 : 1;
            Length = Part == CinematicPart.Body ? _wasLength : _wasAt + _wasLength - KeyTick;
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
        if (Bar.Pick.Lane == CinematicLane.Sounds)
        {
            // It's heard on every tick, those that draw nothing among them, and may go on after its shot.
            var end = (Part == CinematicPart.Start ? Bar.First : Bar.End) + by;
            Snap(ref end, end);
            if (Part == CinematicPart.Start)
            {
                end = Math.Clamp(end, span.First, Math.Max(span.First, Math.Min(span.First + span.Drawn, _over) - 1));
                Timing = _was with { Start = _timeline.TimeAt(_was.Shot, end), Length = _over - end };
            }
            else
                Timing = _was with { Length = Math.Max(1, end - Bar.First) };
            return;
        }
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
