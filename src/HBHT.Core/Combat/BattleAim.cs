using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>One target's pose in an aim (<see cref="CameraAim.Choose"/>): the pose, its judgement, its round from behind the attacker
/// (degrees, signed by side), whether it's on the menu's side, and how far apart attacker and target stand across the ground.</summary>
public sealed record CameraAimPose(Combatant Target, Shot Pose, CameraJudgement Judgement, float Round, bool OnSide, float Apart = 0);

/// <summary>An aim's poses chosen, one a target, with the side chosen and the work spent.</summary>
public sealed record CameraAimChoice(IReadOnlyDictionary<Combatant, CameraAimPose> Poses, int Side, int Candidates, int SightTests);

/// <summary>
/// Targeting as a menu (docs/battle-camera-design.md, section 12), under <see cref="CameraTuning.Planner"/>: as the menu opens, one pose
/// for each body the cursor could go to, chosen by the one scorer (<see cref="CameraScorer.Judge"/>). It must see the attacker and the
/// target (the one sight test, the arena and other bodies hiding). Its own terms: the view's round from straight behind the attacker at
/// the target, best at <see cref="CameraTuning.PlannerAimRoundBest"/> inside the band (<see cref="Round"/>), and for the body the cursor
/// starts on, the move from the view the player had (<see cref="Entry"/>). Every target's pose is on one side, the side cheapest for the
/// menu as a whole; a target with no pose there takes the other's.
/// </summary>
public static class CameraAim
{
    private const float Deg = MathF.PI / 180;

    // The aim's own terms, by name.
    public const string Round = "round", Entry = "entry";

    public static CameraAimChoice? Choose(Combatant attacker, IReadOnlyList<Combatant> targets, Combatant first, Shot view, int tick, CameraField field,
        IReadOnlyList<Combatant>? alsoAffected = null)
    {
        var t = field.Arena.Tuning;
        var tests = field.Arena.SightTests;
        var bodies = field.BodiesAt(tick);
        if (bodies.FirstOrDefault(b => b.Body == attacker) is not { Body: not null } me)
            return null;
        var made = 0;
        // Each target's best pose on each side: +1 and -1, the way round from behind the attacker.
        var best = new Dictionary<(Combatant, int), CameraAimPose>();
        foreach (var target in targets.Distinct())
        {
            // A spell's: the target and the bodies chosen besides, the caster left out (on themselves, the others chosen alone).
            var others = new List<CameraBody>();
            foreach (var c in (alsoAffected ?? []).Prepend(target).Distinct())
            {
                if (c != attacker && bodies.FirstOrDefault(b => b.Body == c) is { Body: not null } o)
                    others.Add(o);
            }
            if (others.Count == 0 || alsoAffected is null && others[0].Body != target)
                continue;
            foreach (var side in (int[])[1, -1])
            {
                if (Best(me, target, others, side, target == first, view, bodies, field, ref made) is { } p)
                    best[(target, side)] = p;
            }
        }
        var listed = best.Keys.Select(k => k.Item1).Distinct().ToList();
        if (listed.Count == 0)
            return null;
        // The menu's side: the cheaper over every target, one with no pose on a side paying the other side's and the opening's side cost.
        float Total(int side) => listed.Sum(c => best.TryGetValue((c, side), out var p) ? p.Judgement.Cost
            : best[(c, -side)].Judgement.Cost + t.PlannerOpenSide);
        var chosen = Total(1) <= Total(-1) ? 1 : -1;
        var poses = new Dictionary<Combatant, CameraAimPose>();
        foreach (var c in listed)
            poses[c] = best.TryGetValue((c, chosen), out var p) ? p : best[(c, -chosen)] with { OnSide = false };
        return new CameraAimChoice(poses, chosen, made, field.Arena.SightTests - tests);
    }

    /// <summary>The view's round from straight behind <paramref name="from"/> at <paramref name="to"/>, degrees, signed.</summary>
    public static float RoundOf(Shot pose, Vector3 from, Vector3 to)
    {
        var line = new Vector2(to.X - from.X, to.Z - from.Z);
        return line.LengthSquared() < 1e-8f ? 0 : Shot.Wrap(pose.Yaw - Shot.YawOf(Vector2.Normalize(line))) / Deg;
    }

    private static CameraAimPose? Best(CameraBody me, Combatant key, IReadOnlyList<CameraBody> others, int side, bool first, Shot view, IReadOnlyList<CameraBody> bodies,
        CameraField field, ref int made)
    {
        var arena = field.Arena;
        var t = arena.Tuning;
        // The round is from behind the one aiming toward the middle of the others; the aim the middle of them all.
        var middle = others.Aggregate(Vector3.Zero, (a, o) => a + o.At) / others.Count;
        var line = new Vector2(middle.X - me.At.X, middle.Z - me.At.Z);
        if (line.LengthSquared() < 1e-8f)
            return null;
        var behind = Shot.YawOf(Vector2.Normalize(line));
        var aim = (me.At + others.Aggregate(Vector3.Zero, (a, o) => a + o.At)) / (others.Count + 1);
        // A far pair's aim leans toward the one aiming, who stands nearer the lens, so the shot needn't stand as far back to hold them.
        aim = Vector3.Lerp(aim, me.At, t.PlannerAimFarLean * FarShare(line.Length(), t));
        var pair = others.Select(o => o.Sphere).Prepend(me.Sphere).ToArray();
        var instant = new CameraInstant(0, [.. others.Select(o => new CameraBeat(o.Body, me.Body, 0))],
            [new(me.Body, me.At, 1), .. others.Select(o => new CameraSubject(o.Body, o.At, 1))], bodies);
        var band = Band(line.Length(), t);
        var cheap = new List<(Shot Pose, IReadOnlyList<CameraTerm> Own, float Cost, float Round)>();
        for (var round = MathF.Max(0, MathF.Min(25, band.Least - 20)); round <= 115.01f; round += MathF.Max(1, t.PlannerAimStep))
        {
            var yaw = Shot.Wrap(behind + side * round * Deg);
            foreach (var pitch in t.PlannerAimPitches)
            {
                var hold = MathF.Max(t.TakeNearest, ShotFraming.DistanceToHold(pair, aim, yaw, pitch * Deg, arena.Lens));
                var distances = t.PlannerAimDistances.Where(d => d >= hold && d <= t.PlannerAimFarthest).ToList();
                if (distances.Count == 0)
                    distances.Add(hold);
                foreach (var d in distances)
                {
                    made++;
                    var pose = new Shot(aim, yaw, pitch * Deg, d);
                    if (!arena.Framed(pose, me.Sphere))
                        continue;
                    var j = CameraScorer.Judge(pose, instant, arena, sight: false);
                    if (!j.Allowed)
                        continue;
                    var own = Own(round, band, first ? MathF.Abs(Shot.Wrap(yaw - view.Yaw)) / Deg : null, t).ToList();
                    // Rule 21 on the pan in from the view shown, as on the chain's paths (section 9): priced out, not refused.
                    if (first && t.ChainScenery > 0 && arena.FaultBetween(view, pose, end: false) is not null)
                        own.Add(new(CameraChain.ThroughScenery, t.ChainScenery));
                    var terms = j.Terms.Where(x => x.Name != CameraScorer.Angle).Concat(own).ToList();
                    cheap.Add((pose, own, terms.Sum(x => x.Cost), side * round));
                }
            }
        }
        cheap.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        CameraAimPose? won = null;
        foreach (var (pose, own, cost, round) in cheap)
        {
            if (won is { } w && cost >= w.Judgement.Cost)
                break;
            var j = CameraScorer.Judge(pose, instant, arena);
            // Must: the attacker seen too, not only the target the scorer refuses for, and the part of them hidden paid as the target's.
            if (!j.Allowed)
                continue;
            var mine = t.SightGraded == 0 ? new CameraSight(arena.Sees(pose, me.Sphere, bodies) is null ? 1 : 0, null) : arena.Showing(pose, me.Sphere, bodies);
            if (mine.Shows < t.SightShowsLeast)
                continue;
            CameraTerm[] hidden = mine.Shows < 1 ? [new(CameraScorer.StruckHidden, (1 - mine.Shows) * t.TakeStruckHidden)] : [];
            var full = new CameraJudgement(null, [.. j.Terms.Where(x => x.Name != CameraScorer.Angle), .. own, .. hidden]);
            if (won is null || full.Cost < won.Judgement.Cost)
                won = new CameraAimPose(key, pose, full, round, true, line.Length());
        }
        return won;
    }

    /// <summary>
    /// The round wanted for a pair <paramref name="apart"/> units apart across the ground: the blow's band at <see cref="CameraTuning.MomentClose"/>
    /// or less, the far pair's (<see cref="CameraTuning.PlannerAimFarLeast"/>) at <see cref="CameraTuning.MomentFar"/> or more, each end in
    /// proportion between, as the scorer's angle by reach goes (section 8).
    /// </summary>
    public static (float Least, float Best, float Most) Band(float apart, CameraTuning t)
    {
        var s = Math.Clamp((apart - t.MomentClose) / MathF.Max(1e-3f, t.MomentFar - t.MomentClose), 0, 1);
        static float Lerp(float a, float b, float s) => a + (b - a) * s;
        return (Lerp(t.PlannerAimRoundLeast, t.PlannerAimFarLeast, s), Lerp(t.PlannerAimRoundBest, t.PlannerAimFarBest, s),
            Lerp(t.PlannerAimRoundMost, t.PlannerAimFarMost, s));
    }

    /// <summary>How far a pair <paramref name="apart"/> units apart is toward a far one: 0 at <see cref="CameraTuning.MomentClose"/> or less, 1 at <see cref="CameraTuning.MomentFar"/> or more.</summary>
    public static float FarShare(float apart, CameraTuning t) => Math.Clamp((apart - t.MomentClose) / MathF.Max(1e-3f, t.MomentFar - t.MomentClose), 0, 1);

    private static IEnumerable<CameraTerm> Own(float round, (float Least, float Best, float Most) band, float? entry, CameraTuning t)
    {
        var outside = MathF.Max(0, MathF.Max(band.Least - round, round - band.Most));
        var inside = MathF.Abs(Math.Clamp(round, band.Least, band.Most) - band.Best);
        var r = inside * t.PlannerAimRound + outside * t.PlannerAimOutside;
        if (r > 0)
            yield return new(Round, r);
        if (entry is { } e)
        {
            var off = MathF.Max(0, MathF.Max(t.PlannerAimEntryLeast - e, e - t.PlannerAimEntryMost));
            if (off > 0)
                yield return new(Entry, off * t.PlannerAimEntry);
        }
    }
}

/// <summary>
/// The aim's camera (section 12), under <see cref="CameraTuning.Planner"/>: it has the picture while a party member aims a blow. The
/// poses are chosen as the menu opens (<see cref="CameraAim.Choose"/>) and fixed till it closes; the cursor moving pans to its body's
/// pose, quick off the mark and landing softly, in about the same short time however far (<see cref="PanTicks"/>, never past
/// <see cref="CameraTuning.PlannerAimPanMost"/>), never cut.
/// Backed out, it pans back to the pose the menu opened from, unless the stick walks first. It keeps the present camera's mover on the
/// pose shown with its speeds, as the follow camera does, so the driver takes a committed blow from there.
/// </summary>
public sealed class BattleAim
{
    private const float Deg = MathF.PI / 180;

    private CameraAimChoice? _choice;
    private (Shot From, Shot To, int Done, int Ticks, Vector3 Aim, float Yaw, float Pitch)? _pan;
    private Shot? _shown, _was;

    /// <summary>Whether it had the picture on its last tick.</summary>
    public bool Active { get; private set; }

    /// <summary>Whether it's panning back to the pose the menu opened from.</summary>
    public bool Returning { get; private set; }

    /// <summary>Whose aim, and the state it's for.</summary>
    public Combatant? Of { get; private set; }

    /// <summary>The targeting state the menu is open in.</summary>
    public CombatState For { get; private set; }

    /// <summary>The body whose pose it shows or pans to.</summary>
    public Combatant? Cursor { get; private set; }

    /// <summary>The menu's poses, fixed while it's open.</summary>
    public CameraAimChoice? Choice => _choice;

    /// <summary>The pose shown as the menu opened, which backing out returns to.</summary>
    public Shot? Back { get; private set; }

    /// <summary>Every menu opened (for the tests): who, the view it opened from, the poses chosen, the body the cursor started on.</summary>
    public List<(int Tick, Combatant Who, Shot From, CameraAimChoice? Choice, Combatant First, CombatState State)> Menus { get; } = [];

    /// <summary>The fastest yaw the aim's pans reached, degrees a second.</summary>
    public float FastestTurn { get; private set; }

    /// <summary>F3's line and the log's.</summary>
    public string Line { get; private set; } = "";

    /// <summary>
    /// Opens or goes on with the aim of <paramref name="who"/> over <paramref name="targets"/>, the cursor on <paramref name="cursor"/>:
    /// returns the pose to show this tick, and keeps <paramref name="motion"/> on it.
    /// </summary>
    public Shot Step(Combatant who, CombatState state, IReadOnlyList<Combatant> targets, Combatant cursor, CappedMotion motion, Func<CameraField> field,
        int tick, CameraTuning t, IReadOnlyList<Combatant>? alsoAffected = null)
    {
        if (!Active || Returning || Of != who || For != state)
        {
            var from = motion.Current;
            if (!Active || Of != who)
                Back = from;
            Returning = false;
            Of = who;
            For = state;
            var f = field();
            _choice = CameraAim.Choose(who, targets, cursor, from, tick, f, alsoAffected);
            Menus.Add((tick, who, from, _choice, cursor, state));
            Cursor = null;
            _shown = from;
        }
        Active = true;
        if (cursor != Cursor)
        {
            Cursor = cursor;
            if (_choice?.Poses.TryGetValue(cursor, out var p) == true)
                PanTo(p.Pose, t);
        }
        Line = _choice?.Poses.TryGetValue(cursor, out var at) == true
            ? string.Create(CultureInfo.InvariantCulture, $"aiming {who} at {cursor}: {at.Round:F0}° round{(at.OnSide ? "" : ", the other side")}, cost {at.Judgement.Cost:F0}")
            : $"aiming {who} at {cursor}: no pose sees them both";
        return Show(motion);
    }

    /// <summary>Backed out to the turn: pans back to the pose the menu opened from. Whether it still has the picture.</summary>
    public bool Return(CappedMotion motion, bool walking, CameraTuning t, out Shot shown)
    {
        shown = motion.Current;
        if (!Active || Back is not { } back || walking)
        {
            End();
            return false;
        }
        if (!Returning)
        {
            Returning = true;
            Cursor = null;
            PanTo(back, t);
            Line = "back from the aim";
        }
        if (_pan is null)
        {
            End();
            return false;
        }
        shown = Show(motion);
        return true;
    }

    /// <summary>A tick without the picture.</summary>
    public void End()
    {
        (Active, Returning, Of, Cursor, _choice, _pan, _shown, _was, Back) = (false, false, null, null, null, null, null, null, null);
        Line = "";
    }

    /// <summary>
    /// The pan in flight, if it has one, as the rest of its course: its pose <c>j</c> ticks after the last shown (1 the next), and the
    /// ticks till it ends. Committed mid-pan, the driver rides it to its end and plans from the pose chosen (section 12).
    /// </summary>
    public (Func<int, Shot> At, int Left)? Lead()
    {
        if (_pan is not { } p)
            return null;
        return (j => PanPose(p, Math.Min(p.Ticks, p.Done + Math.Max(0, j))), p.Ticks - p.Done);
    }

    private static Shot PanPose((Shot From, Shot To, int Done, int Ticks, Vector3 Aim, float Yaw, float Pitch) p, int done)
    {
        var s = (float)done / p.Ticks;
        // Quick off the mark and landing softly: the speed s(1-s)³, at its peak a quarter of the way, at rest at the end with no
        // acceleration left. Smootherstep's slow start read as lag after the press.
        var e = s * s * (10 + s * (-20 + s * (15 - 4 * s)));
        var lead = s * (1 + s * s * (-6 + s * (8 - 3 * s))) * p.Ticks / 60f;
        return new Shot(Vector3.Lerp(p.From.Aim, p.To.Aim, e) + p.Aim * lead, Shot.Wrap(p.From.Yaw + Shot.Wrap(p.To.Yaw - p.From.Yaw) * e + p.Yaw * lead),
            p.From.Pitch + (p.To.Pitch - p.From.Pitch) * e + p.Pitch * lead, p.From.Distance * MathF.Pow(p.To.Distance / p.From.Distance, e));
    }

    // A pan from the pose shown, setting off at the speed it has, over a time that grows only gently with how far it goes (rule 5):
    // PanTicks of the turn and the travel, as before for a short pan, eased toward PlannerAimPanMost and never past it, the rate whatever
    // that takes.
    private void PanTo(Shot to, CameraTuning t)
    {
        var from = _shown ?? to;
        var (aim, yaw, pitch) = _was is { } w && _shown is { } s
            ? ((s.Aim - w.Aim) * 60, Shot.Wrap(s.Yaw - w.Yaw) * 60, (s.Pitch - w.Pitch) * 60) : (Vector3.Zero, 0f, 0f);
        _pan = (from, to, 0, PanTicks(from, to, t), aim, yaw, pitch);
    }

    /// <summary>
    /// The ticks a pan in the menu takes from <paramref name="from"/> to <paramref name="to"/>: <see cref="CameraTuning.PlannerAimPanTicks"/>
    /// and <see cref="CameraTuning.PlannerAimPanPerUnit"/> a unit of aim, or <see cref="CameraTuning.PlannerAimPanPerDegree"/> a degree
    /// of yaw or pitch, whichever is more, eased under <see cref="CameraTuning.PlannerAimPanMost"/> (n/(1 + (n/most)³)^⅓).
    /// </summary>
    public static int PanTicks(Shot from, Shot to, CameraTuning t)
    {
        var turn = MathF.Max(MathF.Abs(Shot.Wrap(to.Yaw - from.Yaw)), MathF.Abs(to.Pitch - from.Pitch)) / Deg;
        var travel = Vector3.Distance(from.Aim, to.Aim);
        var n = MathF.Max(t.PlannerAimPanTicks, MathF.Max(turn * t.PlannerAimPanPerDegree,t.PlannerAimPanTicks + travel * t.PlannerAimPanPerUnit));
        var most = MathF.Max(t.PlannerAimPanTicks, t.PlannerAimPanMost);
        return Math.Clamp((int)MathF.Round(n / MathF.Cbrt(1 + MathF.Pow(n / most, 3))), 1, (int)most);
    }

    private Shot Show(CappedMotion motion)
    {
        var shot = _shown ?? motion.Current;
        var ended = false;
        if (_pan is { } p)
        {
            var done = p.Done + 1;
            // Eased, with the quintic's start tangent, gone by its end, so the speed it set off with isn't dropped.
            shot = PanPose(p, done);
            ended = done >= p.Ticks;
            _pan = ended ? null : p with { Done = done };
        }
        var last = _shown ?? shot;
        FastestTurn = MathF.Max(FastestTurn, MathF.Abs(Shot.Wrap(shot.Yaw - last.Yaw)) * 60 / Deg);
        // A pan's end is at rest (smootherstep's, and its lead's): the mover is handed none of the last tick's step as a speed.
        var speedOf = ended ? shot : last;
        last = speedOf;
        motion.Take(shot, (shot.Aim - last.Aim) * 60, Shot.Wrap(shot.Yaw - last.Yaw) * 60, (shot.Pitch - last.Pitch) * 60,
            MathF.Log(shot.Distance / MathF.Max(last.Distance, 1e-3f)) * 60);
        (_was, _shown) = (_shown, shot);
        return shot;
    }
}
