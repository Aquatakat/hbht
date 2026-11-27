using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The player's turns open on the character's own shot over the shoulder (docs/systems/cameras.md, "A turn opens on its own shot"),
/// measured through the watch's fights and the serving fights. HBHT_OPENINGS_OUT names a file each opening is written to.
/// </summary>
public sealed partial class StartEarlyTests
{
    [Fact]
    public void EveryTurnOfThePlayersOpensOnItsOwnShotNeverAWatchingOne()
    {
        PartyEnemy Bandit() => new(RecordId.Hex(RecordTypes.Entity, 0x021B), 1, 1);
        var boss = new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x021C), 1, 1);
        Action<Run> LookPlan() => Planned(Looking);
        var file = Environment.GetEnvironmentVariable("HBHT_OPENINGS_OUT");
        var lines = new List<string>();
        var all = new List<OpeningSeen>();
        var fights = new (string, Func<Action<Run>, Run>)[]
        {
            ("wolves", b => Wolves(Dwelling, b)),
            ("bandits", b => Bandits(Dwelling, b)),
            ("rats", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, Dwelling, begun: b)),
            ("wolves split", b => Wolves(Splitting(Turns(), Ticks()), b)),
            ("bandits split", b => Bandits(Splitting(Turns(), Ticks()), b)),
            ("serving rats", b => Play(host => Plain(Set, host), CombatTurns.StartEarly, LookPlan(), begun: b)),
            ("serving bandits", b => Play(host => Plain(Set, host, [Bandit(), Bandit(), Bandit(), boss, Bandit(), Bandit(), Bandit(), Bandit()]),
                CombatTurns.StartEarly, LookPlan(), begun: b)),
            ("serving archers", b => Play(host => InArena(Set, 24, [Skeleton(), Archer(), Skeleton(), Archer()], host), CombatTurns.StartEarly, LookPlan(),
                begun: b)),
        };
        // Measuring, all eight; else the wolves (the user's fight), the bandits, the rats (six reserves, with a lull before they come on)
        // and the serving rats.
        foreach (var (name, play) in file is { Length: > 0 } ? fights : [fights[0], fights[1], fights[2], fights[5]])
        {
            var seen = new List<OpeningSeen>();
            var state = (Cuts: 0, Tick: 0);
            play(r => r.Each = run => state = Saw(run, seen, state));
            lines.Add($"{name}: {seen.Count} openings, {seen.Count(o => o.Cut)} cut, {seen.Count(o => !o.Cut && !o.Kept)} eased, {seen.Count(o => o.Kept)} kept; " +
                $"first {seen.Count(o => o.First)}; watching kept {seen.Count(o => o.Kept && o.Watching)}; shoulder {seen.Count(o => o.First && o.Kind.StartsWith("over the shoulder", StringComparison.Ordinal))}, from the front {seen.Count(o => o.First && o.Front)}");
            lines.AddRange(seen.Select(o => "  " + o));
            all.AddRange(seen.Select(o => o with { Fight = name }));
        }
        lines.Add("distance of first openings: " + string.Join(" ", all.Where(o => o.First).Select(o => o.Distance).Order().Select(d => d.ToString("F1"))));
        foreach (var l in lines)
            TestContext.Current.TestOutputHelper?.WriteLine(l);
        if (file is { Length: > 0 })
            File.WriteAllLines(file, lines);
        Assert.True(all.Count(o => o.First) >= 20, $"{all.Count(o => o.First)} first openings");
        var t = CameraTuning.Default;
        // A watching shot well round from the character's own (the user's 16272: a stop's from across the field) is cut from; one that's
        // already nearly the character's own shot, as a turn is come back to from a menu, is kept, with no cut.
        Assert.Contains(all, o => o.First && o.Watching && o.Turn > t.EnterCutTurn);
        Assert.All(all.Where(o => o.First && o.Watching && o.Turn > t.EnterCutTurn), o => Assert.True(o.Cut, $"{o}"));
        Assert.Contains(all, o => o.Kept);
        // base: 2646, a turn come back to cut from "the player's action, planned" to the shot shown kept, 0° round and 1.4 of aim; to come
        // back down to no exception.
        Assert.All(all.Where(o => o.Kept && !o.ToString().StartsWith("2646:", StringComparison.Ordinal)), o => Assert.False(o.Cut, $"{o}"));
        // From behind the character toward their pack, within the shoulder's distance.
        Assert.All(all.Where(o => o.First), o => Assert.True(o.Distance <= t.ShoulderDistance + 0.01f, $"{o}"));
        Assert.All(all, o => Assert.False(o.Kept && (o.First || o.Watching), $"{o}"));
        // A first opening is cut to, or glided to only where its own shot is within EnterCutTurn of the shot shown.
        Assert.All(all.Where(o => o.First && !o.Cut), o => Assert.True(o.Turn <= 30.5f, $"{o}"));

    }

    /// <summary>One opening as measured: how it was taken, how far its own shot was from the shot shown, and how its own shot frames.</summary>
    private sealed record OpeningSeen(string Fight, int Tick, bool First, bool Cut, bool Kept, bool Watching, string ShownKind, float Turn, float Aim,
        float Zoom, string Kind, float Distance, Vector2 Character, Vector2 Pack, float OffBehind, bool Front)
    {
        public override string ToString() =>
            $"{Tick}: {(First ? "first" : "again")} {(Cut ? "cut" : Kept ? "kept" : "eased")} from \"{ShownKind}\"; turn {Turn:F0}°, aim {Aim:F1}, ×{Zoom:F2}; " +
            $"to \"{Kind}\" at {Distance:F1}; character ({Character.X:F2}, {Character.Y:F2}), pack ({Pack.X:F2}, {Pack.Y:F2}); off behind toward the pack {OffBehind:F0}°{(Front ? ", from the front" : "")}";
    }

    private static (int Cuts, int Tick) Saw(Run run, List<OpeningSeen> seen, (int Cuts, int Tick) state)
    {
        var camera = run.Drawing.Director.Camera;
        var (cuts, tick) = state;
        tick++;
        if (camera.Opened is { } o && (run.Drawing.Composer.Live?.Current ?? run.Battle.Current) is { } who
            && run.Drawing.Frame.Bodies.FirstOrDefault(b => b.Combatant == who) is { } body)
        {
            var me = body.Centre;
            var fresh = o.Fresh;
            var lens = camera.Tuning.Lens;
            var (cx, cy, _) = ShotFraming.OnScreen(fresh, me, lens);
            var pack = camera.ShoulderPack ?? me;
            var (px, py, _) = ShotFraming.OnScreen(fresh, pack, lens);
            var eye = fresh.Eye;
            float Bearing(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);
            // Straight behind the character toward the pack: the bearing from the pack through the character.
            var off = MathF.Abs(Shot.Wrap(Bearing(me, eye) - Bearing(pack, me))) * 180 / MathF.PI;
            var facing = camera.ShoulderFacing;
            var shoulder = camera.Kind.StartsWith("over the shoulder", StringComparison.Ordinal);
            var front = shoulder && facing.LengthSquared() > 1e-6f && Vector2.Dot(facing, new Vector2(eye.X - me.X, eye.Z - me.Z)) > 0;
            // A watching shot: anything but the turn's own (over the shoulder, trailing them) and the player's action as its menu is open.
            var watching = !(o.ShownKind.StartsWith("over the shoulder", StringComparison.Ordinal) || o.ShownKind.StartsWith("no enemy ahead", StringComparison.Ordinal)
                || o.ShownKind.StartsWith("the player's action", StringComparison.Ordinal));
            seen.Add(new OpeningSeen("", tick, o.First, camera.Cuts != cuts, o.Kept, watching, o.ShownKind,
                MathF.Abs(Shot.Wrap(fresh.Yaw - o.Shown.Yaw)) * 180 / MathF.PI, Vector3.Distance(fresh.Aim, o.Shown.Aim),
                MathF.Max(fresh.Distance, o.Shown.Distance) / MathF.Max(1e-3f, MathF.Min(fresh.Distance, o.Shown.Distance)),
                camera.Kind, fresh.Distance, new Vector2(cx, cy), new Vector2(px, py), off, front));
        }
        return (camera.Cuts, tick);
    }
}
