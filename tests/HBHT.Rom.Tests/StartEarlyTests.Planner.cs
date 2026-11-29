using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle camera's slice 5 (docs/battle-camera-design.md, sections 10 and 13): with <see cref="CameraTuning.Planner"/> 1, the chain
/// drives the picture while the player watches. What the player sees, which any camera must pass, held over the scripted fights.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>What the driven camera is measured by over one battle.</summary>
    private sealed class PlannerMeasure
    {
        public int Watching, Struck, Seen, RestLongest, CutsWatching, BelowGround, Openings, OpeningsCut, OpeningsKept, OpeningsOther;
        public float YawRate, PitchRate, YawAccel, PitchAccel, AimAccel;
        public readonly Dictionary<string, int> Unseen = [];
        public readonly List<string> Notes = [];
        public (long Planned, int Sight) MostWork;
        public List<int> FirstLate = [];
        public int Capped;
        public double Slowest;
        public int Plans, Replans, Repairs;
        public List<string> Digest = [];

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"watching {Watching} ticks; struck {Struck}, seen {Seen}, unseen {string.Join(", ", Unseen.Select(k => $"{k.Key} {k.Value}"))}; "
            + $"longest rest {RestLongest}; cuts watching {CutsWatching}; yaw rate {YawRate:F1}°/s, pitch rate {PitchRate:F1}°/s, yaw accel {YawAccel:F0}°/s², "
            + $"pitch accel {PitchAccel:F0}°/s², aim accel {AimAccel:F1} u/s²; eye below ground {BelowGround}; openings {Openings} (cut {OpeningsCut}, kept {OpeningsKept}, glided {OpeningsOther}); "
            + $"plans {Plans}, replans {Replans}, repairs {Repairs}; most work a tick {MostWork.Planned} work, {MostWork.Sight} sight tests; slowest tick {Slowest:F1} ms; first plans late {string.Join(" ", FirstLate.Order())}; capped {Capped}");
    }

    private static readonly Dictionary<string, PlannerMeasure> PlannerFights = [];

    /// <summary>The scripted fights the driven camera is measured over; HBHT_PLANNER_FIGHTS (comma-separated) narrows them while surveying.</summary>
    private static string[] PlannerFightNames => Environment.GetEnvironmentVariable("HBHT_PLANNER_FIGHTS") is { Length: > 0 } only
        ? only.Split(',') : ["wolves", "bandits", "rats", "wolves split", "bandits split"];

    private PlannerMeasure PlannerFight(string name)
    {
        lock (PlannerFights)
        {
            if (!PlannerFights.TryGetValue(name, out var m))
                PlannerFights[name] = m = MeasurePlanner(name);
            return m;
        }
    }

    private PlannerMeasure MeasurePlanner(string name)
    {
        var m = new PlannerMeasure();
        var (play, player) = ChurnPlay(name);
        CameraArena? arena = null;
        Shot? last = null;
        (float Yaw, float Pitch, Vector3 Aim)? speed = null;
        var (run0, wasDriving, wasLive) = (0, false, false);
        Shot? beforeOpen = null;
        var run = play(player ?? Dwelling, r =>
        {
            r.Battle.CombatCamera.Tuning = (r.Battle.CombatCamera.Tuning with { Planner = 1 }).Parse(Environment.GetEnvironmentVariable("HBHT_PLANNER_TUNING") ?? "");
            var director = r.Drawing.Director;
            r.Watch!.Trace = (f, composer, d, cut) =>
            {
                var cam = director.Camera;
                if (cam.Motion is not { } motion || cam.Finder is not { } finder)
                    return;
                var shot = motion.Current;
                var driving = director.Driver.Active;
                var live = composer.Live is not null;
                if (live && !wasLive && beforeOpen is { } b)
                {
                    m.Openings++;
                    if (cut)
                        m.OpeningsCut++;
                    else if (Near(shot, b))
                        m.OpeningsKept++;
                    else
                        m.OpeningsOther++;
                }
                wasLive = live;
                beforeOpen = shot;
                if (driving)
                {
                    m.Watching++;
                    if (cut)
                    {
                        m.CutsWatching++;
                        m.Notes.Add($"cut while watching at {d}: {director.Driver.CutNotes.LastOrDefault()}");
                    }
                    if (last is { } p && wasDriving && !cut)
                    {
                        var still = MathF.Abs(Shot.Wrap(shot.Yaw - p.Yaw)) < 1e-4f && MathF.Abs(shot.Pitch - p.Pitch) < 1e-4f
                            && MathF.Abs(shot.Distance - p.Distance) < 1e-3f && Vector3.Distance(shot.Aim, p.Aim) < 1e-3f;
                        run0 = still ? run0 + 1 : 0;
                        m.RestLongest = Math.Max(m.RestLongest, run0);
                        var ys = Shot.Wrap(shot.Yaw - p.Yaw) * 60 / (MathF.PI / 180);
                        var ps = (shot.Pitch - p.Pitch) * 60 / (MathF.PI / 180);
                        var aims = (shot.Aim - p.Aim) * 60;
                        m.YawRate = MathF.Max(m.YawRate, MathF.Abs(ys));
                        m.PitchRate = MathF.Max(m.PitchRate, MathF.Abs(ps));
                        if (speed is { } s)
                        {
                            m.YawAccel = MathF.Max(m.YawAccel, MathF.Abs(ys - s.Yaw) * 60);
                            m.PitchAccel = MathF.Max(m.PitchAccel, MathF.Abs(ps - s.Pitch) * 60);
                            m.AimAccel = MathF.Max(m.AimAccel, (aims - s.Aim).Length() * 60);
                        }
                        speed = (ys, ps, aims);
                    }
                    else
                        speed = null;
                    var eye = shot.Eye;
                    if (finder.Sight.GroundAt(eye.X, eye.Z, MathF.Max(eye.Y, shot.Aim.Y) + 30) is { } ground && f.Camera.Position.Y < ground + 0.05f)
                        m.BelowGround++;
                }
                else
                {
                    speed = null;
                    run0 = 0;
                }
                wasDriving = driving;
                last = shot;
                // Every result as it strikes, by the one sight test: seen, or why not, and whose camera had it.
                arena ??= new CameraArena(r.Battle.World, CameraScene.FieldOf(r.Battle), director.Tuning);
                var field = new CameraField(arena, composer.BodyAt, r.Battle.Combatants);
                var drawn = Shot.Of(f.Camera.Position, f.Camera.Aim, shot.Yaw);
                foreach (var res in composer.Timeline().Actions.SelectMany(a => a.Results).Where(x => x.Strike == d))
                {
                    if ((res.TargetAt ?? composer.BodyAt(res.Target, d)) is not { } at)
                        continue;
                    m.Struck++;
                    var why = arena.Sees(drawn, new ShotSubject(at, res.Target.Body.ScaledRadius), field.BodiesAt(d));
                    if (why is null)
                    {
                        m.Seen++;
                        continue;
                    }
                    var bin = $"{(driving ? "driven" : live ? "in a turn" : "present camera")}: {why}";
                    m.Unseen[bin] = m.Unseen.GetValueOrDefault(bin) + 1;
                    m.Notes.Add($"struck unseen at {d}: {res.Target.Sheet.Name} ({bin}); {director.Driver.Line}");
                }
            };
        });
        var dr = run.Drawing.Director.Driver;
        (m.MostWork, m.Slowest, m.Plans, m.Replans, m.Repairs) = (dr.MostWork, run.Slowest, dr.Plans, dr.Replans, dr.Repairs);
        m.Digest = run.Recorded;
        (m.FirstLate, m.Capped) = (dr.FirstLate, dr.Capped);
        var phases = string.Join(", ", dr.Slowest.Phases.Select((x, i) => CameraProfile.Names[i] + " " + x.ToString("F1", CultureInfo.InvariantCulture)));
        m.Notes.Add($"slowest driver tick {dr.Slowest.Tick}: {dr.Slowest.Ms.ToString("F1", CultureInfo.InvariantCulture)} ms; {phases}");
        m.Notes.Add("planning ticks slowest: " + string.Join(", ", dr.PlanningTicks.OrderByDescending(x => x.Ms).Take(8).Select(x => $"{x.Tick} {x.Ms.ToString("F1", CultureInfo.InvariantCulture)} ms {x.Work} pump {x.Pump.ToString("F1", CultureInfo.InvariantCulture)} check {x.Check.ToString("F1", CultureInfo.InvariantCulture)}"))
            + $"; {dr.PlanningTicks.Count} ticks, work over 6000 {dr.PlanningTicks.Count(x => x.Work > 6000)}");
        m.Notes.AddRange(dr.Events.Select(e => "event " + e));
        return m;

        static bool Near(Shot a, Shot b) => Vector3.Distance(a.Aim, b.Aim) <= 8 && MathF.Abs(Shot.Wrap(a.Yaw - b.Yaw)) <= 30 * MathF.PI / 180;
    }

    [Fact]
    public void TheChainDrivesWatchingInTheScriptedFights()
    {
        var output = TestContext.Current.TestOutputHelper;
        var file = Environment.GetEnvironmentVariable("HBHT_PLANNER_OUT");
        CameraChain.Planning.Calibration.Clear();
        foreach (var name in PlannerFightNames)
        {
            var m = PlannerFight(name);
            output?.WriteLine($"{name}: {m}");
            if (file is { Length: > 0 })
                File.AppendAllLines(file, [$"{name}: {m}", .. m.Notes.Select(n => "  " + n)]);
        }
        if (file is { Length: > 0 })
            File.AppendAllLines(file, [.. CameraChain.Planning.Calibration.Select(x => $"calibration {x.Key}: {x.Value.Ms:F0} ms, {x.Value.Work} work")]);
    }
}
