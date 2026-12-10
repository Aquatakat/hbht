using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The chain's costs (docs/systems/battle-camera.md, section 9): a transition between two takes and its terms, from the start and between candidates, and the paths they're priced along.
public static partial class CameraChain
{
    /// <summary>
    /// Prices going from <paramref name="left"/> to <paramref name="reached"/> (section 9): a degree a degree of yaw
    /// (<see cref="CameraTuning.ChainTurn"/>), <see cref="CameraTuning.ChainTravel"/> a unit of the aim's travel, sides
    /// (<see cref="SidesSwap"/>), the same move twice, and time. The time needed is the longest of the yaw's rest-to-rest time
    /// (<see cref="BeatShots.TurnTime"/>), the aim's flight (<see cref="CameraTuning.Flight"/>) and the pitch at
    /// <see cref="CameraTuning.ChainPitchSpeed"/>; the time there is runs from the tick the camera leaves to <paramref name="reached"/>'s.
    /// Short by up to <see cref="CameraTuning.ChainShortMost"/>, <see cref="CameraTuning.ChainShort"/> a second; by more, a cut
    /// (<see cref="CameraTuning.ChainCut"/>) in place of the turn, the travel and the time.
    /// <para>
    /// The camera leaves as soon as it may (section 10's "setting off"): at <paramref name="left"/>'s tick (<c>Ready</c>), unless the next
    /// take's span hasn't begun (<paramref name="begins"/>), then that less the time needed; never later than <paramref name="reached"/>'s
    /// tick (<c>Due</c>) less the time needed, unless that's before <c>Ready</c> (then it leaves at <c>Ready</c>, short), and a free end
    /// has no such limit. A cut lands on <see cref="CutAt"/>. With <paramref name="running"/>, the pose the take left runs on as it's held past its tick; with
    /// <paramref name="into"/>, the camera arrives into the next take's pose for the tick it arrives. The time needed is measured once
    /// from the stored poses, and once more from those two.
    /// </para>
    /// </summary>
    public static CameraTransition Transition(ChainEnd left, ChainEnd reached, CameraTuning t, Func<int, Shot>? running = null,
        Func<int, Shot>? into = null, int begins = int.MinValue, int until = int.MinValue)
    {
        var terms = new List<CameraTerm>();
        return Move(left, reached, reached.Tick, reached.Otherwise, t, running, into, begins, until, terms, null).Made(terms);
    }

    /// <summary>A transition's numbers without its terms (<see cref="CameraTransition"/>'s), which <see cref="Move"/> writes into a list
    /// the caller owns, so the path's search prices one without making anything.</summary>
    private readonly record struct Moved(float Turn, float Travel, float Pitch, int Need, int There, bool Cut, int Leave, int Early,
        (int Due, int Strike, int Until)? Land)
    {
        public int Ticks => Need + Early;

        public int Arrive => Cut ? Leave : Leave + Ticks;

        public CameraTransition Made(IReadOnlyList<CameraTerm> terms) =>
            new(Turn, Travel, Pitch, Need, There, Cut, Leave, terms) { Early = Early, Land = Land };
    }

    /// <summary><see cref="Transition"/>, its terms added to <paramref name="terms"/> in their order; <paramref name="reachedTick"/> and
    /// <paramref name="otherwise"/> stand for <paramref name="reached"/>'s own (an approach's due given way to its strike's), and
    /// <paramref name="xs"/>, where given, is <see cref="SidesSwap"/>'s list to reuse.</summary>
    private static Moved Move(ChainEnd left, ChainEnd reached, int reachedTick, int? otherwise, CameraTuning t, Func<int, Shot>? running,
        Func<int, Shot>? into, int begins, int until, List<CameraTerm> terms, List<(float A, float B)>? xs, (int Stirs, bool On) after = default)
    {
        var l = PathLimits.Of(t);
        var (turn, travel, pitch, need) = Needs(left.Pose, reached.Pose, t, l);
        var leave = Leave(need);
        var pose = running is not null && leave > left.Tick ? running(leave) : left.Pose;
        var goal = into is not null ? into(leave + need) : reached.Pose;
        if (running is not null || into is not null)
        {
            (turn, travel, pitch, need) = Needs(pose, goal, t, l);
            leave = Leave(need);
        }
        // The time each axis needs from rest to rest, longer where the moves either end ask more (a take left turning the other way, a
        // short turn into a quick move): what the path over it (CameraChainPlan.Path) follows within the watch's limits.
        if (into is not null)
        {
            for (var i = 0; i < 12; i++)
            {
                var (a0, b0) = (From(leave), into(leave + need));
                if (CameraPath.Between(a0, PoseAxes.Between(From(leave - 1), a0) * 60, b0, PoseAxes.Between(b0, into(leave + need + 1)) * 60, need, l).Fits)
                    break;
                need += Math.Max(2, need / 6);
                leave = Leave(need);
            }
            pose = running is not null && leave > left.Tick ? running(leave) : left.Pose;
            goal = into(leave + need);
        }
        if (otherwise is { } later && !reached.Free && leave + need > reachedTick)
            return Move(left, reached, later, null, t, running, into, begins, until, terms, xs, after);
        var there = reached.Free ? Math.Max(reachedTick - leave, need) : reachedTick - leave;
        var shortBy = need - Math.Max(0, there);
        var cut = shortBy > t.ChainShortMost;
        var cutAt = CutAt(left, reached, reachedTick);
        if (cut)
        {
            // Rule 7: a cut is priced by what it lands on, as drawn on the tick it's made (a cut's Leave below).
            terms.Add(new(Cut, CutCost(running is not null && cutAt > left.Tick ? running(cutAt) : left.Pose, into is not null ? into(cutAt) : reached.Pose,
                reached.Held, t)));
        }
        else
        {
            if (turn * t.ChainTurn > 0)
                terms.Add(new(Turn, turn * t.ChainTurn));
            if (travel * t.ChainTravel > 0)
                terms.Add(new(Travel, travel * t.ChainTravel));
            if (shortBy > 0)
                terms.Add(new(ShortOfTime, shortBy / 60f * t.ChainShort));
        }
        if (SidesSwap(pose, left.Held, goal, reached.Held, t, xs ?? []))
            terms.Add(new(Sides, t.ChainSides));
        if (left.Move is { } m && m == reached.Move)
            terms.Add(new(SameMove, t.ChainSameMove));
        // A turn against the move it arrives into, or the move it leaves: the picture goes one way and comes back. With hardly a turn
        // between, a move arrived into that turns against the one left.
        if (!cut)
        {
            var way = turn > t.ChainAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
            var against = false;
            if (way == 0)
            {
                // A turn too small to set a way of its own still reads as one against a move either side: the picture goes on one way
                // and comes back by a degree (the five fights' reversals at bandits' 2768, bandits split's 4358 and 5498).
                var small = turn > t.ChainStartAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
                against = small == 0
                    ? left.Move is { } lm0 && reached.Move is { } rm0 && Way(lm0) != Way(rm0)
                    : left.Move is { } lm1 && Way(lm1) != small || reached.Move is { } rm2 && Way(rm2) != small;
            }
            else
            {
                against = reached.Move is { } rm && Way(rm) != way;
                if (left.Move is { } lm && Way(lm) != way)
                    terms.Add(new(AgainstFrom, after.On ? t.ChainAgainstFromApart : t.ChainAgainstFrom));
            }
            // The start with no move, where the camera was moving a moment ago (gap B): a turn back against the way it last turned,
            // however small, or into a take turning back, or a slide back along its last slide, is the picture going one way and
            // coming back, priced as against a take's move (rule 9).
            if (!against && left.Move is null && left.Last is { } last)
            {
                var back = turn > t.ChainStartAgainstLeast ? MathF.Sign(Shot.Wrap(goal.Yaw - pose.Yaw)) : 0;
                if (last.Yaw != 0 && left.Tick - last.YawTick <= t.ChainStartMemory)
                    against = back != 0 ? back != last.Yaw : reached.Move is { } rm1 && Way(rm1) != last.Yaw;
                if (!against && last.Slide != Vector3.Zero && left.Tick - last.SlideTick <= t.ChainStartMemory && travel > t.ChainAgainstAimLeast)
                    against = Vector3.Dot(goal.Aim - pose.Aim, last.Slide) < 0;
            }
            // The aim's slide as the yaw's: arriving into a take whose aim moves back along the way it slid (a truck the other way).
            // Drawn one after another, where that slide is the walker's own (FollowsWalker), the camera has gone out to a walker and comes
            // back with it, following a body (rule 22), not the picture overshooting: each unit the aim carries back is priced as travel.
            if (!against && into is not null && travel > t.ChainAgainstAimLeast)
            {
                var arrive = leave + need;
                var slide = (into(arrive + 1).Aim - into(arrive).Aim) * 60;
                var transit = goal.Aim - pose.Aim;
                if (slide.Length() > 0.05f && Vector3.Dot(slide, transit) < 0)
                {
                    if (FollowsWalker(slide, goal, reached.Walker?.Invoke(arrive), t))
                    {
                        // The aim's travel from its arrival to where it stops, back along the transit.
                        var back = -Vector3.Dot(into(arrive + FollowedLook).Aim - goal.Aim, Vector3.Normalize(transit));
                        if (back * t.ChainTravel > 0)
                            terms.Add(new(FollowedBack, back * t.ChainTravel));
                    }
                    else
                        against = true;
                }
            }
            if (against)
                terms.Add(new(AgainstInto, t.ChainAgainstInto));
        }
        var made = new Moved(turn, travel, pitch, need, there, cut, cut ? cutAt : leave, 0, null);
        if (cut || into is null || need <= 0)
            return made;
        var strike = reached.Free ? int.MaxValue : (otherwise ?? reachedTick) + t.ChainLead;
        // Rule 19: a watched move lands softly, from time the camera has to spare. Where it would wait in the take it's leaving for the
        // next's span to begin, it leaves up to FloatEarly of the time it needs sooner (where the even path still fits from there); and
        // it may land past its arrival as a tail under the next take's move, done by the take's soonest leaving. What it needs is as
        // priced, so the softness changes no plan's feasibility. Drawn one after another, the tail ends before the take's own aim and
        // pitch stir (CameraTake.Stirs), so the tail's slowing and the take's easing in never add (section 16's 22.8 u/s²): a take
        // reached ahead of its span, from a still start or due as its action begins.
        var early = Math.Min(leave - left.Tick, (int)(need * t.FloatEarly));
        if (early > 0 && running is not null)
        {
            var at = leave - early;
            var (a0, b0) = (running(at), into(leave + need));
            if (!CameraPath.Between(a0, PoseAxes.Between(running(at - 1), a0) * 60, b0, PoseAxes.Between(b0, into(leave + need + 1)) * 60, need + early, l).Fits)
                early = 0;
        }
        return made with
        {
            Leave = leave - Math.Max(0, early),
            Early = Math.Max(0, early),
            Land = (reachedTick, strike, after.On ? Math.Max(leave + need, Math.Min(until, after.Stirs)) : Math.Max(until, leave + need)),
        };

        int Leave(int needed)
        {
            var at = Math.Max(left.Tick, begins == int.MinValue ? left.Tick : begins - needed);
            return reached.Free ? at : Math.Max(left.Tick, Math.Min(at, reachedTick - needed));
        }

        Shot From(int tick) => running is null ? left.Pose : running(tick);
    }

    /// <summary>
    /// The drawn tick a cut from <paramref name="left"/> to <paramref name="reached"/> lands on, its first frame on the new shot: the later
    /// of the tick it may leave and the one it's due by (<paramref name="reachedTick"/>, <paramref name="reached"/>'s own or the strike's an
    /// approach gave way to). A move leaving on its <c>Ready</c> still draws the take left there, but a cut draws the new shot, so where
    /// that's a tick an outcome hold still needs (<see cref="ChainEnd.Holds"/>) the cut lands the tick after, unless the strike it's for
    /// falls inside the hold: then rule 3 for the new strike wins.
    /// </summary>
    internal static int CutAt(ChainEnd left, ChainEnd reached, int reachedTick)
    {
        var at = Math.Max(left.Tick, reachedTick);
        return left.Holds is { } h && at <= h && (reached.Strike is not { } s || h < s) ? h + 1 : at;
    }

    /// <summary>
    /// A cut's price by what it lands on (rule 7, slice 14): <see cref="CameraTuning.ChainCut"/>, times
    /// <see cref="CameraTuning.ChainCutWider"/> where <paramref name="landed"/> <see cref="Widens"/> <paramref name="shown"/> and doesn't
    /// read as the turn's opening; <see cref="CameraTuning.ChainCutOpening"/> more where it reads as the opening (<see cref="ReadsAsOpening"/>),
    /// wider or not. At 1 and 0 every cut costs <see cref="CameraTuning.ChainCut"/>, as before.
    /// </summary>
    public static float CutCost(Shot shown, Shot landed, IReadOnlyList<HeldBody> held, CameraTuning t)
    {
        if (t.ChainCutWider == 1 && t.ChainCutOpening == 0)
            return t.ChainCut;
        if (ReadsAsOpening(landed, held, t))
            return t.ChainCut + t.ChainCutOpening;
        return Widens(shown, landed, t) ? t.ChainCut * t.ChainCutWider : t.ChainCut;
    }

    /// <summary>
    /// Whether a cut from <paramref name="shown"/> to <paramref name="landed"/> reads as a pull-back and not the similar angle rule 7
    /// avoids: at least <see cref="CameraTuning.PlannerCutWider"/> times as far back, with the aim it left still in frame, so it holds
    /// what the camera was showing. The chain's pricing and the driver's net both ask this.
    /// </summary>
    public static bool Widens(Shot shown, Shot landed, CameraTuning t) =>
        landed.Distance >= shown.Distance * t.PlannerCutWider
        && ShotJudge.Fault(landed, new ShotSubject(shown.Aim), new SightQuestion { Lens = t.Lens }) is null;

    /// <summary>
    /// Whether <paramref name="pose"/> reads as rule 17's opening, the shot that tells the player a character is theirs (rule 7 as the
    /// user read it, Dec 3): a party member among <paramref name="held"/> in the middle of the frame (across and up within
    /// <see cref="CameraTuning.ChainOpeningMiddle"/> of the margins), the eye within <see cref="CameraTuning.ChainOpeningNear"/> times
    /// either way of <see cref="CameraTuning.PlannerOpenDistance"/> from it, and the pitch at most
    /// <see cref="CameraTuning.ChainOpeningPitch"/> degrees from <see cref="CameraTuning.PlannerOpenPitch"/>.
    /// </summary>
    public static bool ReadsAsOpening(Shot pose, IReadOnlyList<HeldBody> held, CameraTuning t)
    {
        if (MathF.Abs(pose.Pitch / Deg - t.PlannerOpenPitch) > t.ChainOpeningPitch)
            return false;
        for (var i = 0; i < held.Count; i++)
        {
            var h = held[i];
            if (!h.Body.Party)
                continue;
            var (x, y, _) = ShotFraming.OnScreen(pose, h.At, t.Lens);
            var d = Vector3.Distance(pose.Eye, h.At);
            if (MathF.Abs(x) <= t.ChainOpeningMiddle && MathF.Abs(y) <= t.ChainOpeningMiddle
                && d >= t.PlannerOpenDistance / t.ChainOpeningNear && d <= t.PlannerOpenDistance * t.ChainOpeningNear)
                return true;
        }
        return false;
    }

    /// <summary>The way a move turns the yaw: 1 for a left (the yaw rising), -1 for a right.</summary>
    public static int Way(TakeMove m) => (int)m % 2 == 0 ? 1 : -1;

    private static (float Turn, float Travel, float Pitch, int Need) Needs(Shot a, Shot b, CameraTuning t, PathLimits l)
    {
        var turn = MathF.Abs(Shot.Wrap(b.Yaw - a.Yaw)) / Deg;
        var travel = Vector3.Distance(a.Aim, b.Aim);
        var pitch = MathF.Abs(b.Pitch - a.Pitch) / Deg;
        // The pitch and the distance from rest to rest under the watch's limits too, so the path over the time can keep every axis within them.
        var zoom = MathF.Abs(MathF.Log(MathF.Max(b.Distance, 1e-3f) / MathF.Max(a.Distance, 1e-3f)));
        var need = Math.Max(Math.Max((int)MathF.Ceiling(BeatShots.TurnTime(turn * Deg, t) * 60), t.Flight(travel)),
            Math.Max((int)MathF.Ceiling(PathLimits.RestToRest(pitch * Deg, l.Pitch, l.PitchSpeed) * 60),
                (int)MathF.Ceiling(PathLimits.RestToRest(zoom, l.Zoom, float.PositiveInfinity) * 60)));
        return (turn, travel, pitch, need);
    }

    /// <summary>
    /// Whether the 180° rule is broken (rule 15): two bodies both ends hold, each in frame in both poses, stand in one order across the
    /// screen in one and the other order in the other, at least <see cref="CameraTuning.ChainSidesApart"/> of the half-width apart in
    /// both. Two near poses can't swap a pair that far apart, and a body alone has no side.
    /// </summary>
    public static bool SidesSwap(ChainEnd a, ChainEnd b, CameraTuning t) => SidesSwap(a.Pose, a.Held, b.Pose, b.Held, t, []);

    /// <summary><see cref="SidesSwap(ChainEnd, ChainEnd, CameraTuning)"/> over two poses and what each end holds, with
    /// <paramref name="xs"/> a list to reuse.</summary>
    private static bool SidesSwap(Shot poseA, IReadOnlyList<HeldBody> heldA, Shot poseB, IReadOnlyList<HeldBody> heldB, CameraTuning t,
        List<(float A, float B)> xs)
    {
        var lens = t.Lens;
        xs.Clear();
        for (var i = 0; i < heldA.Count; i++)
        {
            var h = heldA[i];
            var other = default(HeldBody);
            for (var k = 0; k < heldB.Count; k++)
            {
                if (heldB[k].Body == h.Body)
                {
                    other = heldB[k];
                    break;
                }
            }
            if (other.Body is null || !Framed(poseA, h, lens) || !Framed(poseB, other, lens))
                continue;
            var (xa, _, _) = ShotFraming.OnScreen(poseA, h.At, lens);
            var (xb, _, _) = ShotFraming.OnScreen(poseB, other.At, lens);
            xs.Add((xa, xb));
        }
        for (var i = 0; i < xs.Count; i++)
        {
            for (var j = i + 1; j < xs.Count; j++)
            {
                var (da, db) = (xs[i].A - xs[j].A, xs[i].B - xs[j].B);
                if (MathF.Abs(da) >= t.ChainSidesApart && MathF.Abs(db) >= t.ChainSidesApart && MathF.Sign(da) != MathF.Sign(db))
                    return true;
            }
        }
        return false;
    }

    /// <summary>The term for the aim carried back with a walker the camera went out to (<see cref="CameraTuning.ChainFollowAlong"/>).</summary>
    public const string FollowedBack = "followed back";

    /// <summary>Drawn ticks past its arrival a take's aim is read at for where it stops: a take's aim holds from its walk's end on, and
    /// no take is longer.</summary>
    private const int FollowedLook = 60 * 60;

    /// <summary>
    /// Whether a take's aim slide <paramref name="slide"/> as the camera arrives into <paramref name="goal"/> is its walker's own: a walker
    /// walking then (<paramref name="walker"/>, given only drawn one after another), the slide within
    /// <see cref="CameraTuning.ChainFollowAlong"/> degrees of its way, level, and the walker in <paramref name="goal"/>'s frame.
    /// </summary>
    internal static bool FollowsWalker(Vector3 slide, Shot goal, (Vector3 At, Vector3 Velocity, float Radius)? walker, CameraTuning t)
    {
        if (walker is not { } w)
            return false;
        var (a, b) = (new Vector2(slide.X, slide.Z), new Vector2(w.Velocity.X, w.Velocity.Z));
        if (a.LengthSquared() < 1e-6f || b.LengthSquared() < 1e-6f)
            return false;
        if (Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)) < MathF.Cos(t.ChainFollowAlong * Deg))
            return false;
        return ShotJudge.Fault(goal, new ShotSubject(w.At, w.Radius), new SightQuestion { Lens = t.Lens }) is null;
    }

    private static bool Framed(Shot pose, HeldBody h, Lens lens) =>
        ShotJudge.Fault(pose, new ShotSubject(h.At, h.Radius), new SightQuestion { Lens = lens }) is null;

    /// <summary>Rule 12's term for a take reached after its wind-up began (<see cref="LateWindUp"/>).</summary>
    public const string WindUpMissed = "wind-up missed";

    private static CameraTransition Link(Candidate a, Candidate b, CameraArena arena)
    {
        var terms = new List<CameraTerm>();
        return Link(a.Exit, a, b, arena, terms, null).Made(terms);
    }

    /// <summary><see cref="Link"/>'s cost alone, its terms summed as <see cref="CameraTransition.Cost"/> sums them, written into the
    /// plan's own lists (<paramref name="s"/>) and nothing made.</summary>
    private static float LinkCost(Candidate a, Candidate b, CameraArena arena, LinkScratch s)
    {
        s.Terms.Clear();
        Link(a.Exit, a, b, arena, s.Terms, s.Xs);
        return CameraScorer.Total(s.Terms);
    }

    /// <summary>The transition from <paramref name="a"/>, left at <paramref name="exit"/>, into <paramref name="b"/>, a late wind-up's
    /// term (<see cref="LateWindUp"/>) added to <paramref name="terms"/> last.</summary>
    private static Moved Link(ChainEnd exit, Candidate a, Candidate b, CameraArena arena, List<CameraTerm> terms, List<(float A, float B)>? xs)
    {
        // It leaves to arrive as the next span begins (less FloatEarly), under either setting; they differ only in when a take is due.
        var tr = Move(exit, b.Entry, b.Entry.Tick, b.Entry.Otherwise, arena.Tuning, a.Running, b.Running, b.Take.Start, b.Exit.Tick, terms, xs,
            (b.Take.Stirs, arena.OneAfterAnother));
        var extra = LateWindUp(tr, b, a.Running, default, a, arena);
        if (extra > 0)
            terms.Add(new CameraTerm(WindUpMissed, extra));
        var off = LateSetOff(tr, b, a.Running, default, arena);
        if (off > 0)
            terms.Add(new CameraTerm(SetOffMissed, off));
        Scenery(tr, a.Running(tr.Leave), b, arena, terms);
        return tr;
    }

    /// <summary>A plan's own lists, which pricing a transition for the path's search writes into and clears: never shared between plans.</summary>
    private sealed class LinkScratch
    {
        public readonly List<CameraTerm> Terms = new(8);
        public readonly List<(float A, float B)> Xs = new(8);
    }

    /// <summary>
    /// A take is charged at each tick for what the chain really shows then (rule 12): at a wind-up tick before the camera is in
    /// <paramref name="b"/>, the attacker is judged from where the chain is instead: the pose left (<paramref name="before"/>, as
    /// <paramref name="was"/> runs) until the transition leaves it, and the path between from then (<see cref="CameraChainPlan.Path"/>,
    /// made the same way), so a late arrival, a cut among them, pays for a wind-up it isn't there for. What the take was charged there
    /// from its own pose is taken back, never more than the chain is charged, so a transition never costs less than nothing.
    /// </summary>
    /// <returns>The term's cost: nothing, where no wind-up is missed.</returns>
    /// <param name="was">The pose left as it runs; null, <paramref name="still"/> standing.</param>
    /// <param name="left">The candidate left, whose rule 12 cost as it runs is cached on it (<see cref="Candidate.AsLeft"/>); null, the
    /// cost from <paramref name="still"/>, uncached.</param>
    private static float LateWindUp(in Moved tr, Candidate b, Func<int, Shot>? was, Shot still, Candidate? left, CameraArena arena)
    {
        var extra = 0f;
        CameraPath? path = null;
        // A soft landing's tail runs on past the arrival, and the pose there is the chain's too.
        var soft = tr.Land is not null ? arena.Tuning : null;
        var windUps = b.WindUps;
        for (var k = 0; k < windUps.Count; k++)
        {
            var i = windUps[k];
            if (i.Tick >= tr.Arrive && (soft is null || tr.Cut))
                break;
            float chain;
            if (i.Tick < tr.Leave)
                chain = left is not null ? Cached(left.AsLeft, i, left.Running, arena) : CameraScorer.AttackerCost(still, i, arena);
            else
            {
                path ??= PathOf(tr.Leave, tr.Ticks, tr.Land, was, still, b.Running, PathLimits.Of(arena.Tuning), soft);
                if (i.Tick - tr.Leave >= path.Value.Ticks + path.Value.EaseTicks)
                    break;
                chain = CameraScorer.AttackerCost(path.Value.At(i.Tick - tr.Leave, b.Take.Running(i.Tick)), i, arena, sight: false);
            }
            // Its own cost as its judgement with sight found it; not yet judged (a hurried plan's), by the frame alone, as its cheap judgement.
            var own = b.Own.TryGetValue(i, out var o) ? o : CameraScorer.AttackerCost(b.Take.At(i.Tick), i, arena, sight: false);
            extra += MathF.Max(0, chain - own);
        }
        return extra;
    }

    /// <summary>Rule 23's term for a take reached after its walker set off out of the chain's frame (<see cref="LateSetOff"/>).</summary>
    public const string SetOffMissed = "set-off missed";

    /// <summary>
    /// Drawn one after another (rule 23), a walker setting off is judged in frame or not from the take's own pose
    /// (<see cref="CameraScorer.WalkerUnseen"/>); where the chain isn't in the take yet as it sets off, it's judged from where the chain is
    /// (the pose left, running, until the transition leaves it, then the path), as <see cref="LateWindUp"/> judges a wind-up. Out of the
    /// chain's frame where the take's own pose holds it, <see cref="CameraTuning.TakeSubjectUnseen"/> by its weight: a take reached late
    /// gets no credit for a setting off it shows only on paper.
    /// </summary>
    private static float LateSetOff(in Moved tr, Candidate b, Func<int, Shot>? was, Shot still, CameraArena arena)
    {
        var offs = b.SetsOff;
        if (offs.Count == 0)
            return 0;
        var extra = 0f;
        CameraPath? path = null;
        var soft = tr.Land is not null ? arena.Tuning : null;
        for (var k = 0; k < offs.Count; k++)
        {
            var s = offs[k];
            if (s.Tick >= tr.Arrive)
                break;
            Shot chain;
            if (tr.Cut || s.Tick < tr.Leave)
                chain = was is null ? still : was(s.Tick);
            else
            {
                path ??= PathOf(tr.Leave, tr.Ticks, tr.Land, was, still, b.Running, PathLimits.Of(arena.Tuning), soft);
                chain = path.Value.At(s.Tick - tr.Leave, b.Take.Running(s.Tick));
            }
            var own = b.Take.At(s.Tick);
            foreach (var body in s.Bodies)
            {
                var subject = new ShotSubject(body.At, body.Body.Body.ScaledRadius);
                if (!arena.Framed(chain, subject) && arena.Framed(own, subject))
                    extra += arena.Tuning.TakeSubjectUnseen * body.Weight;
            }
        }
        return extra;
    }

    /// <summary>The path of a transition (not a cut) from a pose running as <paramref name="was"/> to one as <paramref name="into"/>,
    /// as <see cref="CameraChainPlan.Path"/> makes it.</summary>
    internal static CameraPath PathOf(CameraTransition tr, Func<int, Shot> was, Func<int, Shot> into, PathLimits limits, CameraTuning? soft) =>
        PathOf(tr.Leave, tr.Ticks, tr.Land, was, default, into, limits, soft);

    /// <summary><see cref="PathOf(CameraTransition, Func{int, Shot}, Func{int, Shot}, PathLimits, CameraTuning?)"/> by the transition's
    /// numbers, from <paramref name="still"/> where <paramref name="was"/> is null.</summary>
    private static CameraPath PathOf(int leave, int ticks, (int Due, int Strike, int Until)? landAt, Func<int, Shot>? was, Shot still,
        Func<int, Shot> into, PathLimits limits, CameraTuning? soft)
    {
        var (a, a0) = was is null ? (still, still) : (was(leave - 1), was(leave));
        var arrive = leave + ticks;
        var (b0, b1) = (into(arrive), into(arrive + 1));
        var land = soft is not null && landAt is { } l ? PathLanding.Of(soft, leave, l.Due, l.Strike, l.Until) : null;
        return CameraPath.Between(a0, PoseAxes.Between(a, a0) * 60, b0, PoseAxes.Between(b0, b1) * 60, ticks, limits, land: land);
    }

    private static float Cached(Dictionary<CameraInstant, float> cache, CameraInstant i, Func<int, Shot> running, CameraArena arena)
    {
        if (!cache.TryGetValue(i, out var v))
            cache[i] = v = CameraScorer.AttackerCost(running(i.Tick), i, arena);
        return v;
    }

    /// <summary>The transition from the plan's start pose into candidate <paramref name="c"/> of the first group.</summary>
    private static CameraTransition StartOf(Group g, Candidate c, int now, Shot? present, ChainStart? from, CameraArena arena)
    {
        if (present is null)
            return new CameraTransition(0, 0, 0, 0, c.Entry.Tick - now, false, now, []);
        var terms = new List<CameraTerm>();
        return StartOf(g, c, now, present.Value, from, arena, terms, null).Made(terms);
    }

    /// <summary><see cref="StartOf(Group, Candidate, int, Shot?, ChainStart?, CameraArena)"/>'s cost alone, written into the plan's own
    /// lists (<paramref name="s"/>).</summary>
    private static float StartCost(Group g, Candidate c, int now, Shot? present, ChainStart? from, CameraArena arena, LinkScratch s)
    {
        if (present is null)
            return 0;
        s.Terms.Clear();
        StartOf(g, c, now, present.Value, from, arena, s.Terms, s.Xs);
        return CameraScorer.Total(s.Terms);
    }

    private static Moved StartOf(Group g, Candidate c, int now, Shot p, ChainStart? from, CameraArena arena, List<CameraTerm> terms,
        List<(float A, float B)>? xs)
    {
        var t = arena.Tuning;
        var tick = from?.Tick ?? now;
        var start = new ChainEnd(p, tick, from?.Move, g.AtNow) { Last = from?.Last is { } w && tick - w.Tick <= t.ChainStartMemory ? w : null, Holds = from?.Holds };
        var running = from?.Running;
        // Drawn, the start pose stands till the plan leaves it (CameraChainPlan.At).
        var tr = Move(start, c.Entry, c.Entry.Tick, c.Entry.Otherwise, t, running, c.Running, int.MinValue, c.Exit.Tick, terms, xs,
            (c.Take.Stirs, arena.OneAfterAnother));
        var extra = LateWindUp(tr, c, null, p, null, arena);
        if (extra > 0)
            terms.Add(new CameraTerm(WindUpMissed, extra));
        var off = LateSetOff(tr, c, null, p, arena);
        if (off > 0)
            terms.Add(new CameraTerm(SetOffMissed, off));
        Scenery(tr, p, c, arena, terms);
        return tr;
    }

    /// <summary>Rule 21's term for a path between takes that would carry the eye against what's drawn (<see cref="Scenery"/>).</summary>
    public const string ThroughScenery = "through scenery";

    /// <summary>
    /// Rule 21 on the way between two takes: where the eye, going from <paramref name="left"/> as the transition leaves to the take's pose
    /// as it arrives, each axis evenly (<see cref="CameraArena.FaultBetween"/>, the path's own shape near enough: each of its axes goes
    /// one way), would come within the clearance of what's drawn or under it, <see cref="CameraTuning.ChainScenery"/>. Priced out rather
    /// than refused, as a cut onto the opening is: a refused transition can leave a sequence with no path. A cut has no way between.
    /// </summary>
    private static void Scenery(in Moved tr, Shot left, Candidate into, CameraArena arena, List<CameraTerm> terms)
    {
        if (!tr.Cut && arena.Tuning.ChainScenery > 0 && arena.FaultBetween(left, into.Take.Running(tr.Arrive), end: false) is not null)
            terms.Add(new CameraTerm(ThroughScenery, arena.Tuning.ChainScenery));
    }
}
