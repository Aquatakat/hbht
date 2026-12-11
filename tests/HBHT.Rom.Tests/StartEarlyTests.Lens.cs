using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 25 (docs/systems/battle-camera.md, section 8, rule 21): the watch camera's eye keeps clear of what the arena
/// draws on every tick it draws, in a large arena (the rats' arena 3), the smallest (the octagon M15, a plain floor) and on the boat (I11,
/// the sea all round). Measured against the drawn world itself (<see cref="Battle.Lens"/>), not the camera's own judgement.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>A scripted fight for the lens: four wolves in the arena in chunk <paramref name="chunk"/> of the Battle arenas.</summary>
    private Run LensFight(string chunk, Action<Run> player, Action<Run>? begun) =>
        Play(host => InArena(Set, Battlefield.Number(Ids.Chunk(16, chunk)), [.. Enumerable.Repeat(new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x0279), 1, 1), 4)], host),
            CombatTurns.StartEarly, player, begun: begun);

    private (string Name, Func<Action<Run>, Action<Run>, Run> Play)[] LensFights =>
    [
        ("rats", (p, b) => Play(host => Plain(Set, host), CombatTurns.StartEarly, p, begun: b)),
        ("wolves in the octagon M15", (p, b) => LensFight("M15", p, b)),
        ("wolves on the boat I11", (p, b) => LensFight("I11", p, b)),
    ];

    /// <summary>What a lens fight measured: watched ticks, those against or under what's drawn, beyond the battlefield or beyond its
    /// collision from the aim, the eye's distance from its aim, and strikes whose target or attacker the frame or the drawn arena hides.</summary>
    private sealed record LensMeasure(int Watched, List<string> Against, List<string> Inherited, int OffField, int Beyond, List<float> AimDistance, int Strikes,
        int TargetsUnseen, int AttackersUnseen)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"watched {Watched}, against or under what's drawn {Against.Count} (and {Inherited.Count} from the watch's first tick, inherited), off the battlefield {OffField} ({100f * OffField / Math.Max(1, Watched):F1}%), collision between aim and eye {Beyond} ({100f * Beyond / Math.Max(1, Watched):F1}%), "
            + $"aim distance median {Median(AimDistance):F2} most {AimDistance.DefaultIfEmpty().Max():F2}; strikes {Strikes}, target unseen {TargetsUnseen}, attacker unseen {AttackersUnseen}");

        private static float Median(List<float> xs) => xs.Order().ToList() is { Count: > 0 } l ? l[l.Count / 2] : 0;
    }

    private LensMeasure MeasureLens(Func<Action<Run>, Action<Run>, Run> play, float clearance)
    {
        var m = new LensMeasure(0, [], [], 0, 0, [], 0, 0, 0);
        var (watched, off, beyond, strikes, targets, attackers) = (0, 0, 0, 0, 0, 0);
        var struck = new HashSet<Beat>();
        play(Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = r.Battle.CombatCamera.Tuning.Parse("PlannerThread=2");
            var director = r.Drawing.Director;
            var lens = r.Battle.Lens!;
            var field = CameraScene.FieldOf(r.Battle);
            var lensOf = r.Battle.CombatCamera.Tuning.Lens;
            // Whether every watched tick since the watch last took the picture was against what's drawn, or the driver rode the aim's
            // pan into it: a pose inherited from the follow camera or the aim, which the player had, and left as the watch moves off.
            var (lastWatched, inheriting) = (int.MinValue, false);
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                if (!director.Watching || director.Camera.Motion is not { } motion)
                    return;
                var taken = d != lastWatched + 1;
                lastWatched = d;
                var pose = motion.Current;
                var eye = pose.Eye;
                watched++;
                long tested = 0;
                var near = lens.Nearest(eye, clearance, ref tested);
                var under = lens.Under(eye, ref tested);
                var against = near < clearance - 1e-3f || under;
                inheriting = against && (taken || inheriting || director.Driver is { Active: true, Riding: true });
                if (against)
                    (inheriting ? m.Inherited : m.Against).Add(string.Create(CultureInfo.InvariantCulture, $"{d}: {(under ? "under" : $"{near:F2}")} eye {eye.X:F1},{eye.Y:F1},{eye.Z:F1} ({Drawer(director)})"));
                if (field is var (min, max) && (eye.X < min.X || eye.Z < min.Y || eye.X > max.X || eye.Z > max.Y))
                    off++;
                if (SpherePhysics.Blocked(r.Battle.World, pose.Aim, eye, 0.05f, skipSeeThrough: false))
                    beyond++;
                m.AimDistance.Add(pose.Distance);
                foreach (var res in composer.Timeline().Actions.SelectMany(a => a.Results).Where(x => x.Strike == d && struck.Add(x.Beat)))
                {
                    strikes++;
                    if (Hidden(res.Target, res.TargetAt))
                        targets++;
                    if (res.Source is { } s && s != res.Target && Hidden(s, res.SourceAt))
                        attackers++;
                }

                bool Hidden(Combatant who, Vector3? at)
                {
                    if ((at ?? composer.BodyAt(who, d)) is not { } p)
                        return false;
                    var s = new ShotSubject(p, who.Body.ScaledRadius);
                    if (ShotJudge.Fault(pose, s, new SightQuestion { Lens = lensOf }) is not null)
                        return true;
                    long n = 0;
                    return lens.Blocked(eye, p, ref n) && lens.Blocked(eye, p + new Vector3(0, s.Radius, 0), ref n);
                }
            };
        });
        return m with { Watched = watched, OffField = off, Beyond = beyond, Strikes = strikes, TargetsUnseen = targets, AttackersUnseen = attackers };
    }

    /// <summary>What drew a watched tick: the driver (on a bridge, riding the aim's pan, its line), or the turn's hold.</summary>
    private static string Drawer(BattleDirector director) =>
        director.Driver is { Active: true } d
            ? $"driver{(d.Bridging ? ", bridging" : "")}{(d.Riding ? ", riding" : "")}: {d.Line}" : "neither";

    /// <summary>
    /// Rule 21: in the three lens fights no watched tick's eye is within <see cref="CameraTuning.TakeClearance"/> of a drawn solid surface or
    /// under what's drawn, but where the watch took the picture so or rode the aim's pan there (the follow camera's boom and the aim's
    /// pose and pan, the player's, aren't held to the drawn world): those it leaves, in a few ticks each and at most
    /// <see cref="InheritedMost"/> in all. HBHT_LENS_OUT names a file the
    /// measures are appended to.
    /// </summary>
    private const int InheritedMost = 60;

    [Fact]
    public void TheWatchingEyeKeepsClearOfWhatIsDrawn()
    {
        var misses = new List<string>();
        var clearance = new CameraTuning().TakeClearance;
        foreach (var (name, play) in LensFights)
        {
            var m = MeasureLens(play, clearance);
            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {m}");
            if (Environment.GetEnvironmentVariable("HBHT_LENS_OUT") is { Length: > 0 } file)
                File.AppendAllLines(file, [$"{name}: {m}", .. m.Against.Select(a => "  " + a), .. m.Inherited.Select(a => "  inherited " + a)]);
            if (m.Against.Count > 0)
                misses.Add($"{name}: {m.Against.Count} watched ticks against what's drawn: {string.Join(", ", m.Against.Take(10))}");
            if (m.Inherited.Count > InheritedMost)
                misses.Add($"{name}: {m.Inherited.Count} watched ticks against what's drawn from the watch's first, more than {InheritedMost}");
            if (m.Watched == 0)
                misses.Add($"{name}: nothing watched");
        }
        Assert.True(misses.Count == 0, string.Join("; ", misses));
    }
}
