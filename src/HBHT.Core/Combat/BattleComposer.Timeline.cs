using System.Numerics;

namespace HBHT.Core.Combat;

/// <summary>
/// The timeline (Start Early): everything the composer has scheduled from the drawn tick now to the player's next turn, by drawn ticks,
/// read-only (docs/systems/battle-camera.md, section 5). It asks the composer what it already holds and changes nothing it schedules or draws.
/// </summary>
public sealed partial class BattleComposer
{
    /// <summary>Raised by every public call that can change the composer (a frame recorded, a drawn tick, a press), so a query asked twice between them is answered once.</summary>
    private int _stamp;

    private int _askedStamp = -1;
    private int _version;
    private TimelineChange _change;
    private readonly Dictionary<DrawnAction, (int[] Sign, ScheduledAction Entry)> _entries = [];
    private (IReadOnlyList<ScheduledAction> Actions, int Recorded, bool Complete, TimelineEnd? Ending)? _core;
    private readonly List<int> _sign = [];

    /// <summary>Where each body is drawn on the drawn ticks after <see cref="_indexAt"/>, as the drawing would move it with the schedule as it stands.</summary>
    private readonly Dictionary<Combatant, BodyIndex> _index = [];
    private int _indexAt = int.MinValue;

    /// <summary>
    /// A number raised whenever anything the timeline reports changes: an action scheduled or re-timed, a part's shift decided, a
    /// result, walk or flight recorded or lengthened, how the sequence ends, the recording's last tick, or a body drawn other than
    /// <see cref="BodyAt"/> said it would be. It doesn't rise as time passes, nor as an entry the drawing has finished with drops out.
    /// </summary>
    public int TimelineVersion
    {
        get
        {
            Refresh();
            return _version;
        }
    }

    /// <summary>What raised <see cref="TimelineVersion"/> last.</summary>
    public TimelineChange TimelineChanged
    {
        get
        {
            Refresh();
            return _change;
        }
    }

    /// <summary>
    /// The timeline: every action scheduled that the drawing hasn't finished with, in drawn order, with its walks, results, flights and
    /// bodies joining, dying or fleeing, each by the drawn ticks it plays on; whether that's all of it till the player's next turn, how
    /// the sequence ends, and the version (<see cref="TimelineVersion"/>). Not to be confused with an action's own timelines (its own
    /// and its parts' clocks, <see cref="DrawnAction.Timelines"/>), which this reads.
    /// </summary>
    public BattleTimeline Timeline()
    {
        Refresh();
        var core = _core!.Value;
        int? opens = TurnOpensIn(1 << 20) is { } n ? _drawn + n : null;
        return new BattleTimeline(_version, _drawn, core.Recorded, core.Actions, core.Complete, core.Ending, opens, !Overlaps);
    }

    /// <summary>
    /// Where <paramref name="body"/>'s centre is drawn on drawn tick <paramref name="drawnTick"/>, now or to come, with the schedule as
    /// it stands: through its episodes in scheduled actions, and between them by the drawing's own idle rule (a tick of the recording a
    /// drawn tick, no further than its next episode or the newest action). Null for a body not drawn then (not on the field, gone), a
    /// tick passed, or one whose frame the drawing has forgotten. Exact while <see cref="TimelineVersion"/> stands.
    /// </summary>
    public Vector3? BodyAt(Combatant body, int drawnTick)
    {
        if (DrawnTickAt(body, drawnTick) is not { } tick)
            return null;
        return CentreAt(body, Math.Min(tick, _actions.Last));
    }

    /// <summary>
    /// The way <paramref name="body"/> faces on drawn tick <paramref name="drawnTick"/>, as <see cref="BodyAt"/> places it: the recording's
    /// heading on the tick it's drawn from. A caster turned to its targets is drawn otherwise (<c>FaceCasts</c>), but never for a result
    /// on itself alone, which is what this is asked for.
    /// </summary>
    public Vector2? FacingAt(Combatant body, int drawnTick)
    {
        if (DrawnTickAt(body, drawnTick) is not { } tick)
            return null;
        var t = Math.Min(tick, _actions.Last);
        if (t < _actions.Kept)
            return null;
        foreach (var b in _actions[t].Bodies)
        {
            if (b.Combatant == body)
                return b.Heading;
        }
        return null;
    }

    /// <summary><see cref="FacingAt"/> frozen as <see cref="Frozen"/> freezes <see cref="BodyAt"/>.</summary>
    public BodyFacing FrozenFacing(IReadOnlyList<Combatant> bodies)
    {
        Refresh();
        var from = _drawn;
        var table = new Dictionary<Combatant, Vector2?[]>(bodies.Count, ReferenceEqualityComparer.Instance);
        foreach (var b in bodies)
        {
            var last = from + 1;
            if (_index.TryGetValue(b, out var index))
                last = Math.Max(last, _indexAt + index.Cursors.Count);
            var facings = new Vector2?[last - from + 1];
            for (var d = from; d <= last; d++)
                facings[d - from] = FacingAt(b, d);
            table[b] = facings;
        }
        return (body, tick) => tick < from || !table.TryGetValue(body, out var p) ? null : p[Math.Min(tick - from, p.Length - 1)];
    }

    /// <summary>
    /// <see cref="BodyAt"/> for <paramref name="bodies"/> frozen as it answers on the drawn tick now, for a plan searched on another
    /// thread (<see cref="CameraTuning.PlannerThread"/>): a table a body from now to the last tick its forecast moves, after which it
    /// answers as on that tick (the forecast's cursors stop there), null before now and for a body not among them. It reads nothing of
    /// the composer once made.
    /// </summary>
    public BodyPlace Frozen(IReadOnlyList<Combatant> bodies)
    {
        Refresh();
        var from = _drawn;
        var table = new Dictionary<Combatant, Vector3?[]>(bodies.Count, ReferenceEqualityComparer.Instance);
        foreach (var b in bodies)
        {
            var last = from + 1;
            if (_index.TryGetValue(b, out var index))
                last = Math.Max(last, _indexAt + index.Cursors.Count);
            var places = new Vector3?[last - from + 1];
            for (var d = from; d <= last; d++)
                places[d - from] = BodyAt(b, d);
            table[b] = places;
        }
        return (body, tick) => tick < from || !table.TryGetValue(body, out var p) ? null : p[Math.Min(tick - from, p.Length - 1)];
    }

    /// <summary>The tick of the recording <paramref name="body"/> is drawn from on drawn tick <paramref name="drawnTick"/>, now or to come (<see cref="BodyAt"/>).</summary>
    public int? DrawnTickAt(Combatant body, int drawnTick)
    {
        Refresh();
        if (drawnTick < _drawn)
            return null;
        if (drawnTick == _drawn)
            return DrawnTickOf(body);
        if (!_index.TryGetValue(body, out var index))
            return null;
        var i = drawnTick - _indexAt - 1;
        var cursor = index.Cursors.Count == 0 ? index.From : index.Cursors[Math.Min(i, index.Cursors.Count - 1)];
        return cursor >= index.GoneAt || cursor < _actions.Kept ? null : cursor;
    }

    /// <summary>Brings the timeline up to the composer as it is now, raising the version if what it reports changed.</summary>
    private void Refresh()
    {
        if (_askedStamp == _stamp)
            return;
        _askedStamp = _stamp;
        var change = TimelineChange.None;
        var all = _actions.Actions;
        var last = _actions.Last;

        TimelineEnd? ending = null;
        DrawnAction? turn = null;
        if (_actions[last].Step is BattleStep.Ended)
        {
            ending = new TimelineEnd(null);
        }
        else if (PlayersTurn(all[^1]))
        {
            turn = all[^1];
            ending = new TimelineEnd(turn.Current);
        }
        var complete = ending is not null;
        var listed = new List<ScheduledAction>();
        var seen = new HashSet<DrawnAction>();
        // The player's turn is no entry, but a turn of theirs opened before and not yet drawn up to the present is: a character's turn
        // straight after their own is the same action (an action ends as its combatant changes), and what the first drew is still to show.
        var reopened = turn is { Opened: true, Start: not null } && !AtPresent;
        for (var i = _live; i < all.Count; i++)
        {
            var a = all[i];
            if (a == turn && !reopened)
                continue;
            if (a.Start is null)
            {
                complete = false;
                continue;
            }
            seen.Add(a);
            if (a.Parts.Any(p => p.Shift is null))
                complete = false;
            _sign.Clear();
            Sign(a, last);
            if (_entries.TryGetValue(a, out var had) && had.Sign.AsSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sign)))
            {
                listed.Add(had.Entry);
                continue;
            }
            var entry = Entry(a);
            if (had.Entry is not { } old)
                change |= TimelineChange.Scheduled;
            else if (old.Start != entry.Start)
                change |= TimelineChange.Started;
            else if (!old.Equals(entry))
                change |= TimelineChange.Recorded;
            _entries[a] = ([.. _sign], entry);
            listed.Add(entry);
        }
        foreach (var gone in _entries.Keys.Where(a => !seen.Contains(a)).ToList())
            _entries.Remove(gone);
        listed.Sort((x, y) => x.Start != y.Start ? x.Start.CompareTo(y.Start) : x.Index.CompareTo(y.Index));

        if (_core is { } core)
        {
            if (core.Recorded != last)
                change |= TimelineChange.Recorded;
            if (core.Complete != complete || !Equals(core.Ending, ending))
                change |= TimelineChange.Ending;
        }
        // The drawing moved a body other than the index said: a press, or a catch-up the idle rule doesn't foresee.
        if (_indexAt != int.MinValue && DrawnElsewhere())
            change |= TimelineChange.Departed;
        _core = (new Items<ScheduledAction>(listed), last, complete, ending);
        if (change != TimelineChange.None || _indexAt == int.MinValue)
        {
            if (_indexAt != int.MinValue)
            {
                _version++;
                _change = change;
            }
            Index();
        }
    }

    /// <summary>What an action's entry is made of, as numbers: a change to any of them may change the entry.</summary>
    private void Sign(DrawnAction a, int last)
    {
        _sign.Add(a.Start ?? int.MinValue);
        _sign.Add(a.Closed ? 1 : 0);
        _sign.Add(a.Last);
        _sign.Add(last);
        foreach (var p in a.Parts)
        {
            _sign.Add(p.Shift ?? int.MinValue);
            _sign.Add(p.Strike ?? int.MinValue);
        }
        _sign.Add(a.Episodes.Count);
        foreach (var e in a.Episodes)
            _sign.Add(e.To);
        _sign.Add(a.Beats.Count);
        foreach (var b in a.Beats)
        {
            _sign.Add((int)b.Kind);
            _sign.Add(b.To ?? int.MinValue);
        }
        _sign.Add(a.Things.Count);
        foreach (var (_, ended) in a.Things)
            _sign.Add(ended ?? int.MinValue);
    }

    /// <summary>The drawn ticks between the points of a walk's or a flight's path.</summary>
    public const int PathStep = 4;

    /// <summary>An action scheduled, as the timeline reports it.</summary>
    private ScheduledAction Entry(DrawnAction a)
    {
        var last = _actions.Last;
        var start = a.Start!.Value;
        var walks = new List<ScheduledWalk>();
        var standing = new List<ScheduledStanding>();
        foreach (var e in a.Episodes)
        {
            if (!a.Decided(e.Part))
                continue;
            Walks(a, e, walks);
            foreach (var m in _actions.OneOffsOf(e.Body))
            {
                if (m.Tick < e.From || m.Tick > e.To)
                    continue;
                StandingChange? change = m.Payload switch
                {
                    CombatantJoined j when j.Combatant == e.Body => StandingChange.Joined,
                    CombatantDied d when d.Combatant == e.Body => StandingChange.Died,
                    CombatantGone { Fled: true } g when g.Combatant == e.Body => StandingChange.Fled,
                    CombatantGone g when g.Combatant == e.Body => StandingChange.Gone,
                    _ => null,
                };
                if (change is { } c)
                    standing.Add(new ScheduledStanding(e.Body, c, a.DrawnAt(m.Tick, e.Part)));
            }
        }
        walks.Sort((x, y) => x.Start.CompareTo(y.Start));
        standing.Sort((x, y) => x.At.CompareTo(y.At));

        var results = new List<ScheduledResult>();
        foreach (var beat in a.Beats)
        {
            if (!a.Decided(beat.Part))
                continue;
            var framed = Framed(beat, beat.From);
            results.Add(new ScheduledResult(beat, beat.Part, beat.Kind, beat.Subject, beat.Source, a.DrawnAt(beat.From, beat.Part), framed?.Subject,
                framed?.Source, a.DrawnAt(Shown(beat), beat.Part), beat.To is { } to ? a.DrawnAt(to, beat.Part) : null));
        }

        var flights = new List<ScheduledFlight>();
        foreach (var (thing, ended) in a.Things)
        {
            if (thing is not (MissileFlight or SpellFxVisual { IsActor: true }))
                continue;
            var part = a.PartOf(thing);
            if (!a.Decided(part) || Born(a, part, thing) is not { } born)
                continue;
            var end = Math.Min(ended ?? last, last);
            var path = new List<Vector3>();
            for (var t = born; t <= end; t += PathStep)
            {
                if (FlightAt(thing, t) is { } p)
                    path.Add(p);
                if (t < end && t + PathStep > end && FlightAt(thing, end) is { } q)
                    path.Add(q);
            }
            flights.Add(new ScheduledFlight(thing, a.DrawnAt(born, part), ended is { } at ? a.DrawnAt(at, part) : null, new Items<Vector3>(path)));
        }

        return new ScheduledAction(a.Index, a.Current, start, a.EndOffset is { } o ? start + o : null, a.Opened, new Items<ScheduledWalk>(walks),
            new Items<ScheduledResult>(results), new Items<ScheduledFlight>(flights), new Items<ScheduledStanding>(standing), a.Flight);
    }

    /// <summary>
    /// The walks in an episode: each run of ticks its body moves on (more than <see cref="BattleActions.MoveEpsilon"/> a tick), stills of
    /// up to <see cref="BattleActions.Gap"/> ticks bridged.
    /// </summary>
    private void Walks(DrawnAction a, Episode e, List<ScheduledWalk> walks)
    {
        var to = Math.Min(e.To, _actions.Last);
        var prev = CentreAt(e.Body, e.From - 1);
        int? first = null;
        var lastMoved = 0;
        var points = new List<(int Tick, Vector3 At)>();
        for (var t = e.From; t <= to + 1; t++)
        {
            var at = t <= to ? CentreAt(e.Body, t) : null;
            var moved = at is { } p && prev is { } q && Vector3.Distance(p, q) > BattleActions.MoveEpsilon;
            if (moved)
            {
                if (first is null)
                {
                    first = t;
                    points.Clear();
                    points.Add((t - 1, prev!.Value));
                }
                lastMoved = t;
                points.Add((t, at!.Value));
            }
            else if (first is not null && (at is null || t - lastMoved > BattleActions.Gap))
            {
                Add();
            }
            else if (first is not null && at is { } still)
            {
                points.Add((t, still));
            }
            prev = at;
        }
        if (first is not null)
            Add();

        void Add()
        {
            var run = points.Where(x => x.Tick <= lastMoved).ToList();
            var length = 0f;
            for (var i = 1; i < run.Count; i++)
                length += Vector3.Distance(run[i - 1].At, run[i].At);
            var path = new List<Vector3>();
            for (var i = 0; i < run.Count; i += PathStep)
                path.Add(run[i].At);
            if ((run.Count - 1) % PathStep != 0)
                path.Add(run[^1].At);
            walks.Add(new ScheduledWalk(e.Body, e.Part, a.DrawnAt(run[0].Tick, e.Part), a.DrawnAt(run[^1].Tick, e.Part), run[0].At, run[^1].At, length,
                new Items<Vector3>(path)));
            first = null;
        }
    }

    /// <summary>The tick a missile or spell's actor an action began was begun on.</summary>
    private static int? Born(DrawnAction a, int part, object thing)
    {
        foreach (var m in a.Parts[part].OneOffs)
        {
            if (m.Payload is MissileLaunched l && ReferenceEquals(l.Flight, thing) || m.Payload is SpellVisualStarted v && ReferenceEquals(v.Visual, thing))
                return m.Tick;
        }
        return null;
    }

    /// <summary>Where a missile or spell's actor is on a tick recorded, or null if it isn't there or the frame is forgotten.</summary>
    private Vector3? FlightAt(object thing, int t)
    {
        if (t < _actions.Kept || t > _actions.Last)
            return null;
        var frame = _actions[t];
        if (thing is MissileFlight && frame.Missile is { } m && ReferenceEquals(m.Flight, thing))
            return m.Drawn;
        foreach (var v in frame.Visuals)
        {
            if (ReferenceEquals(v.Visual, thing))
                return v.Position;
        }
        return null;
    }

    // ---------------------------------------------------------------------------------------------------------------------------
    // Where bodies are drawn to come

    /// <summary>A body's drawn ticks to come: the tick it's drawn from on each drawn tick after the index's, and the tick it goes on.</summary>
    private sealed record BodyIndex(int From, List<int> Cursors, int GoneAt);

    /// <summary>The body drawn last other than <see cref="BodyAt"/> foretold (<see cref="TimelineChange.Departed"/>): who, from which tick, and what was foretold.</summary>
    public string? TimelineDeparture { get; private set; }

    /// <summary>Whether a body is drawn now other than the index has it.</summary>
    private bool DrawnElsewhere()
    {
        foreach (var (body, track) in _tracks)
        {
            if (!_index.TryGetValue(body, out var index))
            {
                TimelineDeparture = $"{body} new";
                return true;
            }
            var i = _drawn - _indexAt - 1;
            var cursor = i < 0 || index.Cursors.Count == 0 ? index.From : index.Cursors[Math.Min(i, index.Cursors.Count - 1)];
            if (track.Gone != cursor >= index.GoneAt || !track.Gone && cursor != track.Cursor)
            {
                TimelineDeparture = $"{body} drawn from {(track.Gone ? "gone" : track.Cursor)}, foretold {(cursor >= index.GoneAt ? "gone" : cursor)} (index of drawn tick {_indexAt})";
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Steps every body's timeline from the drawn tick now to where it rests, by <see cref="Move"/>'s rules and the snap once the newest
    /// action reaches the present, with the schedule as it stands: what the drawing will do unless something re-times it.
    /// </summary>
    private void Index()
    {
        _index.Clear();
        _indexAt = _drawn;
        var all = _actions.Actions;
        var last = _actions.Last;
        var live = Live;
        var ends = _drawn;
        for (var i = _live; i < all.Count; i++)
        {
            if (all[i].Start is { } s)
                ends = Math.Max(ends, s + (all[i].EndOffset ?? last - all[i].First) + 1);
        }
        var sims = new List<(Combatant Body, int Cursor, int Episode, int GoneAt, List<int> Cursors)>();
        foreach (var (body, track) in _tracks)
        {
            var goneAt = int.MaxValue;
            var oneOffs = _actions.OneOffsOf(body);
            for (var m = track.OneOffsPlayed; m < oneOffs.Count; m++)
            {
                if (oneOffs[m].Payload is CombatantGone)
                {
                    goneAt = oneOffs[m].Tick;
                    break;
                }
            }
            if (track.Gone)
                goneAt = int.MinValue;
            sims.Add((body, track.Cursor, track.Episode, goneAt, []));
        }
        for (var d = _drawn + 1; d < _drawn + 50_000; d++)
        {
            var newest = NewestAt(d);
            var newestTick = newest is null ? last : Math.Min(newest.TickAt(d), last);
            var snap = SnapsAt(newest, live, d);
            var moved = false;
            for (var k = 0; k < sims.Count; k++)
            {
                var (body, cursor, episode, goneAt, cursors) = sims[k];
                if (cursor < goneAt)
                {
                    var to = Idle(body, d, cursor, ref episode, newestTick, live);
                    if (snap)
                    {
                        var episodes = _actions.EpisodesOf(body);
                        while (episode < episodes.Count && episodes[episode].To <= last)
                            episode++;
                        to = Math.Max(to, last);
                    }
                    moved |= to != cursor;
                    cursor = to;
                }
                cursors.Add(cursor);
                sims[k] = (body, cursor, episode, goneAt, cursors);
            }
            if (!moved && d > ends)
                break;
        }
        foreach (var (body, _, _, goneAt, cursors) in sims)
            _index[body] = new BodyIndex(_tracks[body].Cursor, cursors, goneAt);
    }

}

/// <summary>What raised the timeline's version (<see cref="BattleComposer.TimelineVersion"/>).</summary>
[Flags]
public enum TimelineChange
{
    None = 0,

    /// <summary>An action was given its drawn start.</summary>
    Scheduled = 1,

    /// <summary>An action's drawn start moved: a press (A or Start), a catch-up, or the player's turn held.</summary>
    Started = 2,

    /// <summary>The recording lengthened, or something in a scheduled action was recorded, ended or decided (a part's shift).</summary>
    Recorded = 4,

    /// <summary>Whether the timeline is complete, or how its sequence ends.</summary>
    Ending = 8,

    /// <summary>A body was drawn other than <see cref="BattleComposer.BodyAt"/> said it would be.</summary>
    Departed = 16,
}

/// <summary>
/// The composer's timeline as asked on one drawn tick (<see cref="BattleComposer.Timeline"/>): the actions scheduled that the drawing
/// hasn't finished with, in drawn order, all by drawn ticks.
/// </summary>
/// <param name="Version">Raised whenever anything here but <paramref name="Now"/> and <paramref name="TurnOpensBy"/> changes.</param>
/// <param name="Now">The drawn tick it was asked on.</param>
/// <param name="Recorded">The recording's last tick.</param>
/// <param name="Complete">
/// Whether the recording has reached the player's next turn or the battle's end, every action before it has a drawn start, and every
/// part of those has its shift decided (a part undecided has its results and walks left out).
/// </param>
/// <param name="Ending">How the sequence ends, once the recording has reached it: the player's next turn, or the battle over.</param>
/// <param name="TurnOpensBy">
/// The drawn tick the player's next turn opens on at the soonest (<see cref="BattleComposer.TurnOpensIn"/>): from results alone, so it can open
/// later. Null while one isn't waiting or an action before it has no start.
/// </param>
/// <param name="OneAfterAnother">
/// Whether the actions are drawn one after another, each beginning as the one before ends, every part on the ticks it was recorded: the
/// original turns (<see cref="BattleComposer.Overlaps"/> false). False under Start Early, where they overlap. The one fact the camera
/// branches on for the original turns (battle-camera.md, sections 5 and 13).
/// </param>
public sealed record BattleTimeline(int Version, int Now, int Recorded, IReadOnlyList<ScheduledAction> Actions, bool Complete, TimelineEnd? Ending,
    int? TurnOpensBy, bool OneAfterAnother = false);

/// <summary>How a timeline's sequence ends: the player's next turn, whose, or the battle over (<see cref="Turn"/> none).</summary>
public sealed record TimelineEnd(Combatant? Turn)
{
    public bool BattleOver => Turn is null;
}

/// <summary>An action with its drawn start, as the timeline reports it (<see cref="DrawnAction"/>).</summary>
/// <param name="Index">Its place among the battle's actions (<see cref="DrawnAction.Index"/>).</param>
/// <param name="Body">Whose turn it is, or none for the intro.</param>
/// <param name="Start">The drawn tick it starts drawing on.</param>
/// <param name="End">The drawn tick its last timeline plays its last tick on; null while a number, missile or spell's actor it began lives on in the recording.</param>
/// <param name="Opened">Whether it's a turn the player played, opened early (<see cref="DrawnAction.Opened"/>).</param>
/// <param name="Flight">Whether it's its body's flight (<see cref="DrawnAction.Flight"/>): its walks are away from the fight.</param>
public sealed record ScheduledAction(int Index, Combatant? Body, int Start, int? End, bool Opened, IReadOnlyList<ScheduledWalk> Walks,
    IReadOnlyList<ScheduledResult> Results, IReadOnlyList<ScheduledFlight> Flights, IReadOnlyList<ScheduledStanding> Standing, bool Flight = false);

/// <summary>
/// A walk: a run of an episode's ticks its body moves on, stills of up to <see cref="BattleActions.Gap"/> ticks bridged, from the drawn
/// tick before its first step to its last.
/// </summary>
/// <param name="Part">The timeline its episode is drawn on: its action's part, or the action's own (<see cref="DrawnAction.OwnPart"/>).</param>
/// <param name="Length">How far it goes along its path.</param>
/// <param name="Path">Where it is every <see cref="BattleComposer.PathStep"/> drawn ticks from its start, and at its end.</param>
public sealed record ScheduledWalk(Combatant Body, int Part, int Start, int End, Vector3 From, Vector3 To, float Length, IReadOnlyList<Vector3> Path);

/// <summary>A result (<see cref="Combat.Beat"/>), as the timeline reports it.</summary>
/// <param name="Part">The part of its action it struck in, whose timeline it plays on (<see cref="DrawnAction.Parts"/>).</param>
/// <param name="Strike">The drawn tick it strikes on.</param>
/// <param name="TargetAt">Where its target is drawn as it strikes, if it's on the field then.</param>
/// <param name="SourceAt">Where its source is drawn as it strikes, if it has one on the field then.</param>
/// <param name="HoldEnd">The last drawn tick it must be shown on: its end, or with an outcome hold, the hold's last.</param>
/// <param name="End">The drawn tick its reaction ends on; null while it plays on in the recording.</param>
public sealed record ScheduledResult(Beat Beat, int Part, BeatKind Kind, Combatant Target, Combatant? Source, int Strike, Vector3? TargetAt, Vector3? SourceAt,
    int HoldEnd, int? End);

/// <summary>A missile's or spell's actor's flight, as the timeline reports it.</summary>
/// <param name="Thing">The <see cref="MissileFlight"/> or <see cref="SpellFxVisual"/>.</param>
/// <param name="Start">The drawn tick it's begun on.</param>
/// <param name="Landing">The drawn tick it lands or ends on; null while it lives on in the recording.</param>
/// <param name="Path">Where it is every <see cref="BattleComposer.PathStep"/> drawn ticks from its start, and at its end, where recorded.</param>
public sealed record ScheduledFlight(object Thing, int Start, int? Landing, IReadOnlyList<Vector3> Path);

/// <summary>A body joining, dying or leaving, on the drawn tick it's drawn.</summary>
public sealed record ScheduledStanding(Combatant Body, StandingChange Change, int At);

/// <summary>What a <see cref="ScheduledStanding"/> is.</summary>
public enum StandingChange
{
    /// <summary>A reserve coming on (<see cref="CombatantJoined"/>).</summary>
    Joined,

    /// <summary>Its death (<see cref="CombatantDied"/>).</summary>
    Died,

    /// <summary>Gone after fleeing (<see cref="CombatantGone"/>).</summary>
    Fled,

    /// <summary>Gone after its fade (<see cref="CombatantGone"/>).</summary>
    Gone,
}

/// <summary>A read-only list compared by its items, so the timeline's records compare by what they hold.</summary>
internal sealed class Items<T>(List<T> items) : IReadOnlyList<T>, IEquatable<Items<T>>
{
    public T this[int index] => items[index];

    public int Count => items.Count;

    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(Items<T>? other) => other is not null && items.SequenceEqual(other);

    public override bool Equals(object? obj) => obj is Items<T> other && Equals(other);

    public override int GetHashCode() => items.Count;
}