using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 7 (docs/battle-camera-design.md, section 11): with <see cref="CameraTuning.Planner"/> 1, trek's camera
/// follows a party member through their free turn (<see cref="BattleFollow"/>). The walked-turn tests restated for it, beside the old
/// camera's numbers on the same stretches (Planner 0, the same predicate for the stretch).
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>One free stretch of a turn, from the character's first move to an aim, the hand or the commit.</summary>
    private sealed record FollowStretch(string Fight, int From, int Ticks, int Cuts, float YawRate, string? Reversal, int RestLate, int StillMoves,
        int StillTicks, int GoalMoves, float OffMiddle, int Unframed, int BelowGround, float Lead, int LeadTicks)
    {
        public override string ToString() =>
            $"{Fight} {From}+{Ticks}: cuts {Cuts}, yaw rate {YawRate:F0}°/s, rest {RestLate} ticks past a second after a stop, " +
            $"yaw moved {StillMoves} and its goal {GoalMoves} of {StillTicks} still ticks, off the middle {OffMiddle:F2}, unframed {Unframed}, below ground {BelowGround}, " +
            $"aim ahead along the way {(LeadTicks > 0 ? Lead / LeadTicks : 0):F2} over {LeadTicks}{(Reversal is { } r ? $"; {r}" : "")}";
    }

    private static List<FollowStretch> MeasureFollow(string fight, Func<Action<Run>, Run> play, int planner)
    {
        var all = new List<FollowStretch>();
        var deg = 180 / MathF.PI;
        var tick = 0;
        Combatant? of = null;
        FollowStretch? cur = null;
        var path = new List<(float Yaw, float Heading)>();
        Shot? last = null;
        float? goalWas = null;
        int cutsWas = 0, stoppedAt = -1, restLate = 0;
        Vector3 meWas = default;
        Dictionary<Combatant, Vector3> bodiesWas = [];
        void Close()
        {
            if (cur is { Ticks: > 60 } c)
                all.Add(c with { Reversal = Reversed(path, c.From), RestLate = restLate });
            (cur, last, stoppedAt, restLate, goalWas) = (null, null, -1, 0, null);
            path.Clear();
        }
        play(r =>
        {
            r.Battle.CombatCamera.Tuning = (r.Battle.CombatCamera.Tuning with { Planner = planner }).Parse(Environment.GetEnvironmentVariable("HBHT_PLANNER_TUNING") ?? "");
            r.Each = run =>
            {
                tick++;
                var director = run.Drawing.Director;
                var cam = director.Camera;
                var composer = run.Drawing.Composer;
                var who = run.Battle.Current;
                var free = director.PlayerHasStick(composer) && run.Drawing.Frame.State == CombatState.Turn && who is { Controlled: false }
                    && cam.TurnOf == who && !cam.Opening && !cam.Released;
                var bodies = run.Drawing.Frame.Bodies;
                if (!free || who != of || bodies.All(b => b.Combatant != who))
                {
                    Close();
                    of = free ? who : null;
                    if (!free)
                    {
                        bodiesWas = bodies.ToDictionary(b => b.Combatant, b => b.Centre);
                        return;
                    }
                }
                var fc = cam.Camera;
                var shot = Shot.Of(fc.Position, fc.Aim, last?.Yaw ?? 0);
                var body = bodies.First(b => b.Combatant == who);
                var me = body.Centre;
                cur ??= new FollowStretch(fight, tick, 0, 0, 0, null, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                var c = cur with { Ticks = cur.Ticks + 1 };
                if (c.Ticks > 1 && cam.Cuts != cutsWas)
                    c = c with { Cuts = c.Cuts + 1 };
                cutsWas = cam.Cuts;
                var heading = MathF.Atan2(body.Heading.X, body.Heading.Y) * deg;
                path.Add(path.Count == 0 ? (shot.Yaw * deg, heading)
                    : (path[^1].Yaw + Unwrap(shot.Yaw * deg - path[^1].Yaw), path[^1].Heading + Unwrap(heading - path[^1].Heading)));
                var yawStep = last is { } l ? MathF.Abs(Shot.Wrap(shot.Yaw - l.Yaw)) * deg : 0;
                if (c.Ticks > 1)
                    c = c with { YawRate = MathF.Max(c.YawRate, yawStep * 60) };
                // Nobody walks and the stick's at rest: the yaw shouldn't move.
                var stick = !run.Battle.StickCentred;
                var anyMoved = bodies.Any(b => bodiesWas.TryGetValue(b.Combatant, out var w) && Vector3.Distance(w, b.Centre) > 0.002f);
                var moving = Vector3.Distance(me, meWas) > 0.002f;
                var goalNow = planner != 0 ? director.Follow.Trek.YawGoal : cam.Goal.Yaw * deg;
                var goalStep = goalWas is { } gw ? MathF.Abs(Unwrap(goalNow - gw)) : 0;
                goalWas = goalNow;
                if (!stick && !anyMoved && c.Ticks > 1)
                    c = c with { StillTicks = c.StillTicks + 1, StillMoves = c.StillMoves + (yawStep > 0.01f ? 1 : 0), GoalMoves = c.GoalMoves + (goalStep > 0.05f ? 1 : 0) };
                // At rest within a second of the character stopping, and still after.
                if (moving || stick)
                    stoppedAt = -1;
                else if (stoppedAt < 0)
                    stoppedAt = tick;
                if (stoppedAt >= 0 && tick - stoppedAt > 60 && yawStep > 0.01f)
                    restLate++;
                // Following where they're going: the aim ahead of the body along a steady heading.
                var steady = path.Count > 30 && path.Skip(path.Count - 30).Max(p => p.Heading) - path.Skip(path.Count - 30).Min(p => p.Heading) < 5 && moving;
                if (steady && Vector2.Distance(new(me.X, me.Z), new(meWas.X, meWas.Z)) > 1e-4f)
                {
                    var way = Vector2.Normalize(new Vector2(me.X - meWas.X, me.Z - meWas.Z));
                    c = c with { Lead = c.Lead + Vector2.Dot(new Vector2(fc.Aim.X - me.X, fc.Aim.Z - me.Z), way), LeadTicks = c.LeadTicks + 1 };
                }
                var (x, y, depth) = ShotFraming.OnScreen(shot, me, director.Tuning.Lens);
                var off = depth <= 0 ? float.PositiveInfinity : MathF.Max(MathF.Abs(x), MathF.Abs(y));
                c = c with { OffMiddle = MathF.Max(c.OffMiddle, off), Unframed = c.Unframed + (off > 1 ? 1 : 0) };
                if (cam.Finder is { } finder && finder.Sight.GroundAt(fc.Position.X, fc.Position.Z, fc.Position.Y + 30) is { } ground && fc.Position.Y < ground + 0.05f)
                    c = c with { BelowGround = c.BelowGround + 1 };
                cur = c;
                (last, meWas) = (shot, me);
                bodiesWas = bodies.ToDictionary(b => b.Combatant, b => b.Centre);
            };
        });
        Close();
        return all;

        static float Unwrap(float d) => d - 360 * MathF.Round(d / 360);
    }

    /// <summary>A turn of the view of more than 10° one way and back more than 10° within two seconds, the heading within 10° meanwhile.</summary>
    private static string? Reversed(List<(float Yaw, float Heading)> path, int from)
    {
        for (var i = 0; i < path.Count; i++)
        {
            var (top, bottom) = (i, i);
            var (hMin, hMax) = (path[i].Heading, path[i].Heading);
            for (var j = i + 1; j < path.Count && j <= i + 120; j++)
            {
                (hMin, hMax) = (MathF.Min(hMin, path[j].Heading), MathF.Max(hMax, path[j].Heading));
                if (hMax - hMin > 10)
                    break;
                if (path[j].Yaw > path[top].Yaw)
                    top = j;
                if (path[j].Yaw < path[bottom].Yaw)
                    bottom = j;
                foreach (var peak in (int[])[top, bottom])
                {
                    if (MathF.Abs(path[peak].Yaw - path[i].Yaw) > 10 && MathF.Abs(path[peak].Yaw - path[j].Yaw) > 10)
                        return $"reversed at {from + i}: {path[i].Yaw:F0}° to {path[peak].Yaw:F0}° and back to {path[j].Yaw:F0}° by {from + j}";
                }
            }
        }
        return null;
    }

    private (string, Func<Action<Run>, Run>)[] FollowFights =>
    [
        ("wolves circling", b => Wolves(Circling(8), b)),
        ("bandits circling", b => Bandits(Circling(8), b)),
        ("rats circling", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Circling(8), begun: b)),
        ("wolves pausing", b => Wolves(Pausing(false, []), b)),
        ("bandits pausing", b => Bandits(Pausing(false, []), b)),
        ("bandits pausing elsewhere", b => Bandits(Pausing(true, []), b)),
    ];

    [Fact]
    public void TheFollowCameraKeepsTheWalkedTurnsGuarantees()
    {
        var output = TestContext.Current.TestOutputHelper;
        var t = CameraTuning.Default;
        var (follow, old) = (new List<FollowStretch>(), new List<FollowStretch>());
        foreach (var (name, play) in FollowFights)
        {
            follow.AddRange(MeasureFollow(name, play, 1));
            old.AddRange(MeasureFollow(name, play, 0));
        }
        foreach (var (label, list) in new[] { ("follow", follow), ("old", old) })
        {
            foreach (var s in list)
                output?.WriteLine($"{label}: {s}");
            output?.WriteLine($"{label}: {list.Count} stretches, {list.Sum(s => s.Ticks)} ticks; cuts {list.Sum(s => s.Cuts)}; yaw rate most {list.Max(s => s.YawRate):F0}°/s; "
                + $"reversals {list.Count(s => s.Reversal is not null)}; rest late {list.Sum(s => s.RestLate)}; yaw moved still {list.Sum(s => s.StillMoves)}, its goal {list.Sum(s => s.GoalMoves)}, of {list.Sum(s => s.StillTicks)}; "
                + $"unframed {list.Sum(s => s.Unframed)}; off the middle most {list.Max(s => s.OffMiddle):F2}; below ground {list.Sum(s => s.BelowGround)}; "
                + $"aim ahead {list.Sum(s => s.Lead) / Math.Max(1, list.Sum(s => s.LeadTicks)):F2} over {list.Sum(s => s.LeadTicks)}");
        }
        Assert.True(follow.Count >= 10, $"{follow.Count} stretches");
        Assert.All(follow, s => Assert.True(s.Cuts == 0, $"{s}"));
        Assert.All(follow, s => Assert.True(s.YawRate <= t.WalkTurnMost + 1, $"{s}"));
        Assert.All(follow, s => Assert.True(s.Reversal is null, $"{s}"));
        Assert.All(follow, s => Assert.True(s.RestLate == 0, $"{s}"));
        Assert.All(follow, s => Assert.True(s.GoalMoves == 0, $"{s}"));
        Assert.All(follow, s => Assert.True(s.Unframed == 0, $"{s}"));
        Assert.All(follow, s => Assert.True(s.BelowGround == 0, $"{s}"));
        Assert.True(follow.Sum(s => s.Lead) > 0, "the aim leads the character along a steady course");
    }
}
