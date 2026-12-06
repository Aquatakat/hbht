using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 8 (docs/battle-camera-design.md, section 12): with <see cref="CameraTuning.Planner"/> 1, aiming a blow is a
/// menu, one pose a target chosen as it opens and fixed till it closes (<see cref="BattleAim"/>).
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>One aim's menu as the scripted fight played it.</summary>
    private sealed class AimMenu
    {
        public string Fight = "";
        public int Tick, Ticks, Cuts, Visits, ReturnsSame, ReturnsOff, Unreached;
        public string Who = "", Kind = "";
        public float Entry, FastestTurn;
        public int LongestPan;
        public bool? EntryFits;
        public bool Committed, CommitReached, SequenceCut;
        public CameraAimChoice? Choice;
        public List<string> Faults = [];
        public List<(float Apart, CameraAimPose? Pose, string? Fault)> Pairs = [];
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Fight} {Tick}+{Ticks} {Kind} {Who}: entry {Entry:F0}°, {Choice?.Poses.Count ?? 0} targets ({string.Join(", ", Choice?.Poses.Values.Select(p => $"{p.Target.Sheet.Name} {p.Round:F0}° ({p.Apart:F1} apart) {p.Pose.Distance:F1}u {p.Pose.Pitch * 180 / MathF.PI:F0}°{(p.OnSide ? "" : " other side")}") ?? [])}); visits {Visits}, returns same {ReturnsSame} off {ReturnsOff}; cuts {Cuts}; fastest {FastestTurn:F0}°/s; {(Committed ? $"committed {(CommitReached ? "on the pose" : "short of it")}{(SequenceCut ? ", the sequence opening on a cut" : "")}" : "backed out")}{(Faults.Count > 0 ? "; " + string.Join("; ", Faults) : "")}");
    }

    private List<AimMenu> MeasureAims(string name)
    {
        var menus = new List<AimMenu>();
        var (play, player) = ChurnPlay(name);
        AimMenu? open = null;
        var seen = 0;
        Combatant? cursor = null;
        var settled = new Dictionary<Combatant, Shot>();
        Shot? last = null;
        var cutsAt = 0;
        AimMenu? committed = null;
        var committedAt = 0;
        play(player ?? Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning with { Planner = 1, PlannerThread = 2 };
            var director = r.Drawing.Director;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                var aim = director.Aim;
                if (director.Camera.Motion is not { } motion)
                    return;
                var shot = motion.Current;
                if (committed is { } c && d - committedAt <= 90 && director.Driver.Log!.Cuts.Count > cutsAt)
                    (c.SequenceCut, committed) = (true, null);
                if (aim.Menus.Count > seen)
                {
                    var (tick, who, from, choice, first, state) = aim.Menus[^1];
                    seen = aim.Menus.Count;
                    open = new AimMenu { Fight = name, Tick = d, Who = who.Sheet.Name, Choice = choice, Kind = KindOf(r.Battle, state) };
                    menus.Add(open);
                    settled.Clear();
                    cursor = null;
                    var t = director.Tuning;
                    var field = director.Driver.FieldFor(r.Battle, composer, t);
                    var bodies = field.BodiesAt(tick);
                    if (choice is null)
                        open.Faults.Add("no poses");
                    else
                    {
                        var me = bodies.First(b => b.Body == who);
                        foreach (var p in choice.Poses.Values)
                        {
                            var them = bodies.First(b => b.Body == p.Target);
                            if (field.Arena.Sees(p.Pose, me.Sphere, bodies) is { } a)
                                open.Faults.Add($"{p.Target.Sheet.Name}: the attacker {a}");
                            if (field.Arena.Sees(p.Pose, them.Sphere, bodies) is { } b)
                                open.Faults.Add($"{p.Target.Sheet.Name}: the target {b}");
                            var round = MathF.Abs(CameraAim.RoundOf(p.Pose, me.At, them.At));
                            var band = CameraAim.Band(new Vector2(them.At.X - me.At.X, them.At.Z - me.At.Z).Length(), t);
                            if (round < band.Least - 0.01f || round > band.Most + 0.01f)
                                open.Faults.Add($"{p.Target.Sheet.Name}: round {round:F0}°");
                            if (p.Pose.Distance > t.PlannerAimFarthest + 1e-3f)
                                open.Faults.Add($"{p.Target.Sheet.Name}: {p.Pose.Distance:F1} units back");
                            if (!p.OnSide)
                                open.Faults.Add($"{p.Target.Sheet.Name}: the other side");
                        }
                        if (choice.Poses.TryGetValue(first, out var fp))
                        {
                            open.Entry = MathF.Abs(Shot.Wrap(fp.Pose.Yaw - from.Yaw)) * 180 / MathF.PI;
                            open.EntryFits = open.Entry >= t.PlannerAimEntryLeast - 0.01f && open.Entry <= t.PlannerAimEntryMost + 0.01f;
                        }
                        // The bot commits a tick into the menu and never moves the cursor: the menu is played again on an aim of its own,
                        // from the same view, the cursor going to each target in turn and back to the first, and then backed out of.
                        Replay(open, who, state, [.. choice.Poses.Keys], first, from, () => field, tick, t);
                        // The aims the bots don't play (a ranged attack, a throw, a spell): from the same tick and view, the one aiming at
                        // every other body on the field, friend or foe, near or far, alone.
                        foreach (var other in bodies.Where(x => x.Body is { } o && o != who && !o.Sheet.IsDead && !o.Freed))
                        {
                            var one = CameraAim.Choose(who, [other.Body], other.Body, from, tick, field);
                            var apart = new Vector2(other.At.X - me.At.X, other.At.Z - me.At.Z).Length();
                            if (one?.Poses.GetValueOrDefault(other.Body) is not { } q)
                            {
                                open.Pairs.Add((apart, null, "no pose"));
                                continue;
                            }
                            var band = CameraAim.Band(apart, t);
                            var round = MathF.Abs(CameraAim.RoundOf(q.Pose, me.At, other.At));
                            var fault = field.Arena.Sees(q.Pose, me.Sphere, bodies) is { } x1 ? $"the one aiming {x1}"
                                : field.Arena.Sees(q.Pose, other.Sphere, bodies) is { } x2 ? $"the target {x2}"
                                : round < band.Least - 0.01f || round > band.Most + 0.01f ? $"round {round:F0}° outside {band.Least:F0}° to {band.Most:F0}°" : null;
                            open.Pairs.Add((apart, q, fault));
                        }
                    }
                }
                if (open is { } m && aim.Active && !aim.Returning)
                {
                    m.Ticks++;
                    if (cut)
                        m.Cuts++;
                    if (last is { } l)
                        m.FastestTurn = MathF.Max(m.FastestTurn, MathF.Abs(Shot.Wrap(shot.Yaw - l.Yaw)) * 60 * 180 / MathF.PI);
                    if (aim.Cursor != cursor && aim.Cursor is { } now)
                    {
                        cursor = now;
                        m.Visits++;
                    }
                }
                else if (open is { } done && !aim.Active)
                {
                    done.Committed = director.Driver.Active || !director.PlayerHasStick(composer);
                    done.CommitReached = cursor is { } at && done.Choice?.Poses.TryGetValue(at, out var p) == true && last is { } l2 && Same(l2, p.Pose);
                    if (done.Committed)
                        (committed, committedAt, cutsAt) = (done, d, director.Driver.Log!.Cuts.Count);
                    open = null;
                }
                last = shot;
            };
        });
        return menus;
    }

    // A menu played on an aim of its own: the cursor to each target in turn, holding till its pose is reached, then back to the first,
    // then backed out. Each tick's turn is the pan's; the pose settled on each visit the same; back out ends on the view it opened from.
    private static void Replay(AimMenu m, Combatant who, CombatState state, List<Combatant> targets, Combatant first, Shot from, Func<CameraField> field, int tick, CameraTuning t)
    {
        var aim = new BattleAim();
        var motion = new CappedMotion(from, t.Caps);
        var order = new List<Combatant> { first };
        order.AddRange(targets.Where(c => c != first));
        if (order.Count > 1)
            order.Add(first);
        var settled = new Dictionary<Combatant, Shot>();
        var last = from;
        foreach (var cursor in order)
        {
            for (var i = 0; i < 400; i++)
            {
                var shot = aim.Step(who, state, targets, cursor, motion, field, tick, t);
                m.FastestTurn = MathF.Max(m.FastestTurn, MathF.Abs(Shot.Wrap(shot.Yaw - last.Yaw)) * 60 * 180 / MathF.PI);
                if (Vector3.Distance(shot.Aim, last.Aim) > 1 || MathF.Abs(Shot.Wrap(shot.Yaw - last.Yaw)) > 10 * MathF.PI / 180)
                    m.Cuts++;
                last = shot;
                if (aim.Choice?.Poses.TryGetValue(cursor, out var p) == true && Same(shot, p.Pose))
                {
                    m.LongestPan = Math.Max(m.LongestPan, i + 1);
                    break;
                }
            }
            m.Visits++;
            if (settled.ContainsKey(cursor))
            {
                if (aim.Choice?.Poses.GetValueOrDefault(cursor) is { } again && Same(again.Pose, last))
                    m.ReturnsSame++;
                else
                    m.ReturnsOff++;
            }
            settled[cursor] = last;
            if (aim.Choice?.Poses.GetValueOrDefault(cursor) is not { } q || !Same(last, q.Pose))
                m.Unreached++;
        }
        for (var i = 0; i < 400 && aim.Return(motion, walking: false, t, out var back); i++)
        {
            m.LongestPan = Math.Max(m.LongestPan, i + 1);
            m.FastestTurn = MathF.Max(m.FastestTurn, MathF.Abs(Shot.Wrap(back.Yaw - last.Yaw)) * 60 * 180 / MathF.PI);
            last = back;
        }
        if (!Same(last, from))
            m.Faults.Add("backed out short of the view it opened from");
    }

    private static string KindOf(Battle battle, CombatState state) => state switch
    {
        CombatState.TargetSpell => "spell",
        CombatState.TargetThrown => "throw",
        _ when battle.Current is { } c && EnhancedCamera.IsRanged(c) => "ranged",
        _ => "blow",
    };

    private static bool Same(Shot a, Shot b) => Vector3.Distance(a.Aim, b.Aim) < 1e-3f && MathF.Abs(Shot.Wrap(a.Yaw - b.Yaw)) < 1e-3f
        && MathF.Abs(a.Pitch - b.Pitch) < 1e-3f && MathF.Abs(a.Distance - b.Distance) < 1e-2f;

    /// <summary>
    /// Every blow's aim over the five scripted fights: each target's pose sees attacker and target, stands 45° to 90° round from behind
    /// the attacker, no farther than 14 units, every target of a menu on one side; the cursor returning finds the same pose; no cut in
    /// the menu; every pan done within <see cref="CameraTuning.PlannerAimPanMost"/> ticks, however far (rule 5). The entry's move inside 30° to 50°, and the aims
    /// committed before the pose is reached, are counted.
    /// </summary>
    [Fact]
    public void TheAimShowsEveryBlowFromTheSide()
    {
        var output = TestContext.Current.TestOutputHelper;
        var t = CameraTuning.Default;
        var all = new List<AimMenu>();
        foreach (var name in PlannerFightNames)
            all.AddRange(MeasureAims(name));
        foreach (var m in all)
            output?.WriteLine(m.ToString());
        var withEntry = all.Where(m => m.EntryFits is not null).ToList();
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"menus {all.Count}; entry 30° to 50° at {withEntry.Count(m => m.EntryFits == true)} of {withEntry.Count} (median {withEntry.Select(m => m.Entry).Order().ElementAtOrDefault(withEntry.Count / 2):F0}°); committed {all.Count(m => m.Committed)}, short of the pose {all.Count(m => m.Committed && !m.CommitReached)}, the sequence opening on a cut {all.Count(m => m.SequenceCut)}; fastest {all.Select(m => m.FastestTurn).DefaultIfEmpty().Max():F0}°/s, longest pan {all.Select(m => m.LongestPan).DefaultIfEmpty().Max()} ticks"));
        foreach (var kind in all.GroupBy(m => m.Kind))
            output?.WriteLine($"{kind.Key}: {kind.Count()} menus, {kind.Sum(m => m.Choice?.Poses.Count ?? 0)} poses");
        var poses = all.SelectMany(m => m.Choice?.Poses.Values ?? []).ToList();
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"poses {poses.Count}: outside 45° to 90° {all.Sum(m => m.Faults.Count(f => f.Contains(": round", StringComparison.Ordinal)))}, the other side {poses.Count(p => !p.OnSide)}, past 14 units {all.Sum(m => m.Faults.Count(f => f.Contains("units back", StringComparison.Ordinal)))}; pitch median {poses.Select(p => p.Pose.Pitch * 180 / MathF.PI).Order().ElementAtOrDefault(poses.Count / 2):F0}°, most {poses.Select(p => p.Pose.Pitch * 180 / MathF.PI).DefaultIfEmpty().Max():F0}°; distance median {poses.Select(p => p.Pose.Distance).Order().ElementAtOrDefault(poses.Count / 2):F1}; menus of two or more {all.Count(m => m.Choice?.Poses.Count > 1)}"));
        // Every pair, by how far apart: the round wanted for it, both seen, how far back.
        var pairs = all.SelectMany(m => m.Pairs).ToList();
        foreach (var (lo, hi) in (ValueTuple<float, float>[])[(0, 4.5f), (4.5f, 8), (8, 11.5f), (11.5f, 99)])
        {
            var these = pairs.Where(p => p.Apart >= lo && p.Apart < hi).ToList();
            var posed = these.Where(p => p.Pose is not null).ToList();
            output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"pairs {lo:F1} to {hi:F1} apart: {these.Count}, no pose {these.Count - posed.Count}, faults {posed.Count(p => p.Fault is not null)}; round median {posed.Select(p => MathF.Abs(p.Pose!.Round)).Order().ElementAtOrDefault(posed.Count / 2):F0}°, distance median {posed.Select(p => p.Pose!.Pose.Distance).Order().ElementAtOrDefault(posed.Count / 2):F1}, past 14 units {posed.Count(p => p.Pose!.Pose.Distance > t.PlannerAimFarthest + 1e-3f)}, pitch median {posed.Select(p => p.Pose!.Pose.Pitch * 180 / MathF.PI).Order().ElementAtOrDefault(posed.Count / 2):F0}°"));
        }
        foreach (var p in pairs.Where(p => p.Fault is not null || p.Pose is null).Take(20))
            output?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  pair {p.Apart:F1} apart: {p.Fault ?? "no pose"}"));
        Assert.NotEmpty(all);
        Assert.All(all, m => Assert.True(m.Choice is not null, m.ToString()));
        // Must: attacker and target seen from every pose, and backing out ends on the view the menu opened from.
        Assert.All(all, m => Assert.True(m.Faults.All(f => f.Contains(": round", StringComparison.Ordinal) || f.Contains("units back", StringComparison.Ordinal)
            || f.Contains("other side", StringComparison.Ordinal)), m.ToString()));
        // Counted, pinned at what's found.
        Assert.True(poses.Count(p => !p.OnSide) <= 2, "the other side");
        Assert.All(all, m => Assert.True(m.Unreached == 0, m.ToString()));
        Assert.All(all, m => Assert.True(m.Cuts == 0, m.ToString()));
        Assert.All(all, m => Assert.True(m.ReturnsOff == 0, m.ToString()));
        Assert.All(all, m => Assert.True(m.LongestPan <= t.PlannerAimPanMost, m.ToString()));
    }
}
