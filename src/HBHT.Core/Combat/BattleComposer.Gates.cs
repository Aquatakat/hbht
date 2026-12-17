using System.Numerics;

namespace HBHT.Core.Combat;

public sealed partial class BattleComposer
{
    /// <summary>
    /// Whether the player's turn can open now: every earlier action has started, every body the turn has reached has drawn its
    /// episodes in them, every beat before it has played or can stay in shot with the turn (<see cref="BeatsBefore"/>), and no body
    /// still walking in the drawing could be touched once the turn takes the stick (<see cref="Walkers"/>).
    /// </summary>
    private bool Opens(DrawnAction b) => Started(b) && Reached(b) && BeatsBefore(b, null) && Walkers(b, null) && Unburied(b, null);

    /// <summary>
    /// Whether no body the player's turn <paramref name="b"/> brings on as it opens (a reserve, joining as the round turns) would stand
    /// on one still falling or fading behind it. In 1.0 the dead one had faded before the reserve came; drawn together, the last word
    /// brought the dead one on, and it went at once, without its fade. The last word leaves a body drawn leaving alone now
    /// (<see cref="Resolve"/>), so this is all that keeps the two apart. Those leaving are added to <paramref name="holding"/>, if given.
    /// </summary>
    private bool Unburied(DrawnAction b, List<Combatant>? holding)
    {
        var clear = true;
        foreach (var e in b.Episodes)
        {
            if (e.From > b.First || FadingUnder(e.Body, Math.Min(e.From, _actions.Last)) is not { } under)
                continue;
            clear = false;
            holding?.Add(under);
        }
        return clear;
    }

    /// <summary>Whether every action before <paramref name="b"/> has started drawing.</summary>
    private bool Started(DrawnAction b)
    {
        for (var i = _live; i < b.Index; i++)
        {
            if (_actions.Actions[i].Start is not { } s || s > _drawn)
                return false;
        }
        return true;
    }

    /// <summary>Whether every body <paramref name="b"/> has reached has drawn its episodes in earlier actions.</summary>
    private bool Reached(DrawnAction b)
    {
        foreach (var e in b.Episodes)
        {
            foreach (var earlier in _actions.EpisodesOf(e.Body))
            {
                if (earlier.Action.Index >= b.Index)
                    break;
                if (!Played(earlier))
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Whether every beat of an action before the player's turn <paramref name="b"/> has played, or those still playing can stay in
    /// one shot with the turn's combatant (<see cref="Framing"/>); a beat yet to strike holds it. Those holding it are added to
    /// <paramref name="holding"/>, if given.
    /// </summary>
    private bool BeatsBefore(DrawnAction b, List<(DrawnAction Action, Beat Beat)>? holding)
    {
        var last = _actions.Last;
        var playing = new List<FramedBeat>();
        var waiting = false;
        for (var i = _live; i < b.Index; i++)
        {
            var a = _actions.Actions[i];
            if (a.Start is not { } s || s > _drawn)
            {
                foreach (var beat in a.Beats)
                    holding?.Add((a, beat));
                waiting |= a.Beats.Count > 0;
                continue;
            }
            foreach (var beat in a.Beats)
            {
                var at = a.TickAt(_drawn, beat.Part);
                // A result is held on the screen a moment once it strikes, ended or not (the outcome hold); once held, it has played.
                if (at >= beat.From && at - beat.From < Pacing.OutcomeHold)
                {
                    waiting = true;
                    holding?.Add((a, beat));
                    continue;
                }
                if (at > Shown(beat))
                    continue;
                if (at < beat.From)
                {
                    waiting = true;
                    holding?.Add((a, beat));
                }
                else if (Framed(beat, at) is { } framed)
                {
                    playing.Add(framed);
                }
            }
        }
        if (waiting)
            return false;
        if (playing.Count == 0)
            return true;
        if (b.Current is { } c && CentreAt(c, last) is { } turn && Framing.CanHold(_drawn, playing, turn))
            return true;
        foreach (var f in playing)
            holding?.Add((f.Beat.Action, f.Beat));
        return false;
    }

    /// <summary>
    /// The last tick of its action a beat must be shown on: its end, or with an outcome hold, the hold's last tick, after which the camera
    /// may go on though its reaction plays on.
    /// </summary>
    private int Shown(Beat beat) =>
        Pacing.OutcomeHold > 0 ? Math.Min(beat.End(_actions.Last), beat.From + Pacing.OutcomeHold - 1) : beat.End(_actions.Last);

    /// <summary>A beat as a shot would hold it at tick <paramref name="tick"/> of its action, or null if its body isn't drawn there.</summary>
    private FramedBeat? Framed(Beat beat, int tick)
    {
        var t = Math.Clamp(tick, beat.From, beat.End(_actions.Last));
        if (CentreAt(beat.Subject, t) is not { } subject)
            return null;
        return new FramedBeat(beat, t, subject, beat.Source is { } source ? CentreAt(source, t) : null);
    }

    /// <summary>
    /// Whether no body still walking in the drawing could be touched by the player's combatant once its turn <paramref name="b"/>,
    /// opening now, takes the stick at drawn tick T, as it reaches the battle's present (Start Early). For each drawn tick t from T
    /// till a body is drawn out to where the core has it, the combatant could have got anywhere within its greatest travel a tick
    /// times t − T + 1 of where it stands, kept in its field; the body, drawn where the recording has it on the tick it's drawn from
    /// then (as the drawing would move it, its speed never asked), must stay farther from all of that than both their radii and
    /// <see cref="StartEarlyPacing.Buffer"/> of its own radius. A body drawn where the core has it can't be walked through, and one
    /// whose path never comes near the field blocks nothing. Those holding it are added to <paramref name="holding"/>, if given.
    /// </summary>
    private bool Walkers(DrawnAction b, List<Combatant>? holding)
    {
        var last = _actions.Last;
        if (b.Current is not { } mover || _actions[last].Field is not { } field || CentreAt(mover, last) is not { } at)
            return true;
        var control = _drawn + Math.Max(0, last - b.First);
        var p = new Vector2(at.X, at.Z);
        var centre = new Vector2(field.Centre.X, field.Centre.Z);
        var clear = true;
        foreach (var (body, track) in _tracks)
        {
            if (body == mover || track.Gone || track.Cursor >= last || CentreAt(body, last) is not { } present)
                continue;
            var need = mover.Body.Sphere.Radius + body.Body.Sphere.Radius * (1 + Pacing.Buffer);
            var episodes = _actions.EpisodesOf(body);
            var (cursor, next) = (track.Cursor, track.Episode);
            for (var d = _drawn; d - _drawn <= Pacing.ReachTicks; d++)
            {
                cursor = Projected(body, b, d, cursor, ref next, episodes);
                if (cursor >= last)
                    break;
                if (d < control || CentreAt(body, cursor) is not { } drawn)
                    continue;
                var e = new Vector2(drawn.X, drawn.Z);
                if (Vector2.DistanceSquared(e, new Vector2(present.X, present.Z)) < Slack * Slack)
                    continue;
                if (Gap(e, p, field.Travel * (d - control + 1), centre, field.Radius) <= need)
                {
                    clear = false;
                    holding?.Add(body);
                    break;
                }
            }
            if (!clear && holding is null)
                return false;
        }
        return clear;
    }

    /// <summary>
    /// The caster of a spell cast at several targets, their hits drawn at once (<see cref="DrawnAction.Parts"/>), faces them all,
    /// the user's choice. In the recording the caster turns to each target as its cast comes, as 1.0 has it, and the action's own
    /// timeline is the first part's and then the last's, so drawn as recorded the caster faced one target while hits landed all round.
    /// While the caster's tick is in the cast (its facing, the cast and its result), it's drawn turned, at a body's facing turn
    /// (<see cref="Body.FaceTurnPerFrame"/>), to the middle of the arc its targets spread over about it, where that's no wider than
    /// <see cref="StartEarlyPacing.CastArc"/>; where they spread wider, surrounding the caster, it stays as it stood before the cast.
    /// Out of the cast, or its action over, it turns back to the way the recording has it, and is drawn from the recording again once
    /// it's there. A target that's the caster counts for nothing, and one target alone is faced as recorded.
    /// </summary>
    private void FaceCasts(List<DrawnBody> bodies)
    {
        var turn = Cadence.PerTick(Movement.Body.FaceTurnPerFrame);
        _facingNow.Clear();
        for (var i = _live; i < _unscheduled; i++)
        {
            var a = _actions.Actions[i];
            if (a.Parts.Count < 2 || a.Current is not { } caster || a.Start is not { } s || s > _drawn
                || !_tracks.TryGetValue(caster, out var track) || track.Cursor < Math.Max(a.First, _actions.Kept) || track.Cursor > a.Last)
                continue;
            var at = bodies.FindIndex(b => b.Combatant == caster);
            if (at < 0)
                continue;
            var frame = _actions[Math.Min(track.Cursor, _actions.Last)];
            var recorded = bodies[at].Heading;
            if (frame.Current != caster || frame.State is not (CombatState.Facing or CombatState.Action or CombatState.Cast or CombatState.Result))
            {
                if (!_facing.ContainsKey(caster))
                    a.Stood = recorded;
                continue;
            }
            var stood = a.Stood ?? recorded;
            _facing[caster] = Facing.Turn(_facing.GetValueOrDefault(caster, stood), CastFacing(a, frame, caster, stood), turn);
            _facingNow.Add(caster);
        }
        // Each caster so turned is drawn that way; one whose cast is over turns back to the recording's way, till it's there.
        foreach (var caster in _facing.Keys.ToList())
        {
            var at = bodies.FindIndex(b => b.Combatant == caster);
            if (at < 0)
            {
                _facing.Remove(caster);
                continue;
            }
            if (!_facingNow.Contains(caster))
            {
                var back = Facing.Turn(_facing[caster], bodies[at].Heading, turn);
                if (Facing.Arrived(back, bodies[at].Heading))
                {
                    _facing.Remove(caster);
                    continue;
                }
                _facing[caster] = back;
            }
            bodies[at] = bodies[at] with { Heading = _facing[caster] };
        }
    }

    /// <summary>
    /// The way the caster of <paramref name="a"/>, a spell cast at several targets, faces through its cast (<see cref="FaceCasts"/>):
    /// the middle of the arc the targets spread over about it, as <paramref name="frame"/> has them; <paramref name="stood"/> where
    /// that's wider than <see cref="StartEarlyPacing.CastArc"/>, or it has no target but itself.
    /// </summary>
    private Vector2 CastFacing(DrawnAction a, BattleFrame frame, Combatant caster, Vector2 stood)
    {
        if (frame.BodyOf(caster)?.Centre is not { } from)
            return stood;
        var ways = new List<float>();
        foreach (var part in a.Parts)
        {
            if (part.Target is not { } target || target == caster)
                continue;
            if (frame.BodyOf(target) is { } b && new Vector2(b.Centre.X - from.X, b.Centre.Z - from.Z) is var way && way.LengthSquared() > 1e-6f)
                ways.Add(MathF.Atan2(way.Y, way.X));
        }
        if (ways.Count == 0)
            return stood;
        ways.Sort();
        // The arc they spread over: all the way round less the widest gap between two neighbours.
        var (gap, after) = (MathF.Tau - (ways[^1] - ways[0]), 0);
        for (var i = 1; i < ways.Count; i++)
        {
            if (ways[i] - ways[i - 1] > gap)
                (gap, after) = (ways[i] - ways[i - 1], i);
        }
        var arc = MathF.Tau - gap;
        if (arc > Pacing.CastArc * MathF.PI / 180 + 1e-4f)
            return stood;
        var middle = ways[after] + arc / 2;
        return new Vector2(MathF.Cos(middle), MathF.Sin(middle));
    }

    /// <summary>
    /// The tick a body would be drawn from on drawn tick <paramref name="d"/>, the player's turn <paramref name="live"/> opened now,
    /// from <paramref name="cursor"/>, where it's drawn on the drawn tick before, by <see cref="Move"/>'s rules: with the episode of
    /// a started action it's in; between them a tick on, no further than its next episode or the turn's tick; and on the present once
    /// it has nothing left to draw before the turn.
    /// </summary>
    private int Projected(Combatant body, DrawnAction live, int d, int cursor, ref int next, IReadOnlyList<Episode> episodes)
    {
        var last = _actions.Last;
        var cap = Math.Min(last, live.First + (d - _drawn));
        var to = -1;
        while (next < episodes.Count)
        {
            var e = episodes[next];
            if (e.Action == live)
                break;
            if (e.Action.Start is { } s && s <= d && e.Action.Decided(e.Part))
            {
                var at = e.Action.TickAt(d, e.Part);
                if (at > e.To && e.To < last)
                {
                    to = Math.Max(to, Math.Min(e.To, last));
                    next++;
                    continue;
                }
                if (at >= e.From && SelfStruck(e, next + 1 < episodes.Count ? episodes[next + 1] : null, d))
                {
                    next++;
                    continue;
                }
                if (at >= e.From)
                {
                    to = Math.Min(at, last);
                    break;
                }
            }
            cap = Math.Min(cap, e.From - 1);
            break;
        }
        if (to < 0 || next >= episodes.Count || to < episodes[next].From)
        {
            var free = next >= episodes.Count || episodes[next].Action == live;
            to = Math.Max(to, free ? last : Math.Min(cursor + 1, cap));
        }
        return Math.Max(cursor, to);
    }

    /// <summary>
    /// How far a point <paramref name="e"/> is, across the ground, from everywhere within <paramref name="reach"/> of
    /// <paramref name="p"/> that's also within <paramref name="radius"/> of <paramref name="centre"/>: a body's reach kept in its field.
    /// </summary>
    internal static float Gap(Vector2 e, Vector2 p, float reach, Vector2 centre, float radius)
    {
        var (dp, dc) = (Vector2.Distance(e, p), Vector2.Distance(e, centre));
        if (dp <= reach && dc <= radius)
            return 0;
        var best = float.PositiveInfinity;
        // The nearest point of either disc, if it's in the other.
        var q = dp <= reach ? e : p + (e - p) / dp * reach;
        if (Vector2.Distance(q, centre) <= radius + 1e-4f)
            best = Vector2.Distance(e, q);
        var r = dc <= radius ? e : centre + (e - centre) / dc * radius;
        if (Vector2.Distance(r, p) <= reach + 1e-4f)
            best = MathF.Min(best, Vector2.Distance(e, r));
        // Else the corners where their edges cross.
        var apart = Vector2.Distance(p, centre);
        if (apart > 1e-6f && apart <= reach + radius && apart >= MathF.Abs(reach - radius))
        {
            var along = (reach * reach - radius * radius + apart * apart) / (2 * apart);
            var half = MathF.Sqrt(MathF.Max(0, reach * reach - along * along));
            var way = (centre - p) / apart;
            var mid = p + way * along;
            var side = new Vector2(-way.Y, way.X) * half;
            best = MathF.Min(best, MathF.Min(Vector2.Distance(e, mid + side), Vector2.Distance(e, mid - side)));
        }
        // A reach that misses the field altogether (it can't: the body stands in it) is the reach alone.
        return float.IsPositiveInfinity(best) ? MathF.Max(0, dp - reach) : best;
    }
}
