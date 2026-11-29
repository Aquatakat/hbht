using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;

namespace HBHT.Rom.Tests;

public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The user's 992 and 4769 (Nov 28): beginning to choose a melee target always shows a quick move of the camera, the only sign the
    /// choosing began, and never a severe one. The dwelling player accepts its target the tick the aim opens, so the bandits' fight is
    /// played by one who holds each aim 40 ticks first, and backs out of each turn's first aim to the turn, so leaving shows too.
    /// </summary>
    [Fact]
    public void MeleeAimEntriesAreMeasured()
    {
        var m = Measure((p, b) => Bandits(p, b), player: Aiming(40));
        var c = m.Churn;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"bandits, aims held: {c}");
        output?.WriteLine("entries: " + string.Join("; ", c.Aims.Select(a => string.Create(CultureInfo.InvariantCulture, $"{a.Yaw:F0} deg/{a.Aim:F2}/{a.Distance:P0} peak {a.Peak:F0} in {a.Ticks}{(a.Cut ? " cut" : "")}"))));
        output?.WriteLine("exits: " + string.Join("; ", c.Exits.Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Yaw:F0} deg/{x.Aim:F2}/{x.Distance:P0}"))));
        Assert.True(c.Aims.Count >= 10, $"{c.Aims.Count} melee aims");
        // Every entry moves, quickly, and never at a snap: none unmoved (4 of 21 before), the peak under the pan's cap (300°/s before), the
        // median turn small and the median entry done within about a third of a second, few turning past 60°.
        Assert.True(c.AimsUnmoved == 0, c.ToString());
        Assert.True(c.AimPeak <= 200, c.ToString());
        var turns = c.Aims.Select(a => MathF.Abs(a.Yaw)).Order().ToList();
        var ticks = c.Aims.Select(a => (float)a.Ticks).Order().ToList();
        Assert.True(turns[turns.Count / 2] <= AimTurnMedian, $"median turn {turns[turns.Count / 2]:F0}");
        Assert.True(ticks[ticks.Count / 2] <= AimTicksMedian, $"median ticks {ticks[ticks.Count / 2]}");
        Assert.True(turns.Count(x => x > 60) <= AimsPast60, $"{turns.Count(x => x > 60)} past 60 deg");
        // Searched both ways round and a little higher, none turns past 30° (50° and 45° did, toward the shoulder alone).
        Assert.True(turns.Count(x => x > 30.5f) == 0, $"{turns.Count(x => x > 30.5f)} past 30 deg");
        // Leaving without acting shows a move too, the lean let out, and doesn't turn the view back round.
        Assert.True(c.Exits.Count >= 3, $"{c.Exits.Count} aims left");
        Assert.All(c.Exits, x => Assert.True(MathF.Abs(x.Yaw) >= 3 || x.Aim >= 0.3f || MathF.Abs(x.Distance) >= 0.05f, $"left unmoved: {x}"));
    }

    // The aims held in the bandits' fight: their turns' median 7° (half the entries a lean), the median entry done in 27 ticks, none
    // past 60° (two of 21 were past 60° before, up to 140°).
    private const float AimTurnMedian = 10, AimTicksMedian = 27;
    private const int AimsPast60 = 0;

    /// <summary>
    /// The dwelling player, holding each melee aim <paramref name="hold"/> ticks before accepting its target, and backing out of each
    /// turn's first aim to the turn first.
    /// </summary>
    private static Action<Run> Aiming(int hold)
    {
        var (held, aims, of) = (0, 0, (Combatant?)null);
        var (wasAiming, backed) = (false, 0);
        return run =>
        {
            var battle = run.Battle;
            if (battle.Current != of)
                (of, aims, backed) = (battle.Current, 0, 0);
            // Backed out: the turn stood in for 40 ticks, so leaving is seen, before the next aim.
            if (backed > 0 && battle.State == CombatState.Turn && backed++ < 40)
            {
                run.Input = null;
                return;
            }
            var aiming = battle.State == CombatState.TargetAttack && !battle.Fade.Fading;
            if (aiming && !wasAiming)
                (held, aims) = (0, aims + 1);
            wasAiming = aiming;
            if (aiming)
            {
                if (++held <= hold)
                {
                    run.Input = null;
                    return;
                }
                if (aims == 1)
                {
                    run.Input = null;
                    run.Drawing.Press(HBHT.Core.Ui.MenuAction.Back);
                    backed = 1;
                    return;
                }
            }
            Dwelling(run);
        };
    }

    /// <summary>
    /// The churn's baseline per scripted fight: the camera after the restructure's step 4 (the drift re-based, the incumbent asked first
    /// for a result's stop; docs/systems/cameras.md, "The measures"). These are what the restructure brings down, not what's wanted. They
    /// are small chaotic counts: any change to the camera moves each fight's by one or two either way, so a fight's isn't held exactly
    /// (exact, a change plainly better summed failed ten bounds). What's held is the sum over the five fights (<see cref="AssertChurnSums"/>),
    /// tightened to the new sum as a slice lowers it, so a later change bringing the churn back fails; and each fight only against a gross
    /// rise (<see cref="AssertChurn"/>). What the player sees directly stays hard per fight in the tests that measure it: cuts while
    /// watching, stillness, walkers inside, featured and seen as struck, held, jolts, eye steps, the aim's excess, running past, the pitch
    /// and distance spreads. Goal steps (<see cref="GoalSteps"/>): unneeded watching, control, needed watching, control; their excess over
    /// the least move that served, degrees, watching, control; abandoned watching, control; cuts refound within 3 ticks; drift restarts,
    /// reversed; source changes watching, within 30 ticks; ticks the ground clamp lifted the eye, its most; eye steps. Step 3's sums
    /// (from 89c0876f's camera) were 63, 54, 57, 130; 1322.2°, 3193.7°; 14, 1; 0; 56, 6; 112, 27; 418 lifted. Step 4 brought the drift's
    /// restarts and reversals to none, unneeded steps 63 to 57 and the excess watching 1322 to 1274, at a needed step more in control, an
    /// abandoned goal more watching and two in control (the re-based drift's own, both split fights' and the wolves' watching), and two
    /// source changes more (the wolves' split fight). The old refound still prints beside them.
    /// </summary>
    private static readonly Dictionary<string, (int[] Steps, float[] Excess, int[] Abandoned, int CutRefound, int Drift, int Reversed, int Sources, int Quick, int Lift, float MostLift, int EyeSteps)> ChurnBaseline = new()
    {
        ["wolves"] = ([5, 3, 6, 10], [WolvesExcess0, WolvesExcess1], [1, 0], 0, 0, 0, 12, 2, 0, 0, 0),
        ["bandits"] = ([14, 16, 21, 32], [BanditsExcess0, BanditsExcess1], [4, 0], 0, 0, 0, 34, 10, 0, 0, 0),
        ["rats"] = ([8, 17, 6, 38], [RatsExcess0, RatsExcess1], [1, 1], 0, 0, 0, 15, 5, 21, 0.47f, 0),
        ["wolves split"] = ([15, 2, 6, 15], [WolvesSplitExcess0, WolvesSplitExcess1], [5, 1], 0, 0, 0, 22, 6, 0, 0, 0),
        ["bandits split"] = ([15, 14, 16, 36], [BanditsSplitExcess0, BanditsSplitExcess1], [4, 1], 0, 0, 0, 31, 5, 396, 0.63f, 0),
    };

    /// <summary>
    /// Results joining a stop already begun answered by its shot found afresh, and cuts while watching followed within 30 ticks by the
    /// stop's shot stepping (the user's note 3467 was 14 ticks after), each fight's; held by their sum. Step 5, a stop's subject gathered
    /// over its lifetime, left the fights' as they were (their three joins were all scheduled after their stop began) and took the
    /// tapes' joins refound from 12 of 21 to 9 of 16, seven of results scheduled after their stop began and two on far-source stops.
    /// Third, a walk's distance reversed (<see cref="ChurnMeasure.WalkReversals"/>): taken at step 5's camera, 3, 2, 0, 1 and 2, and
    /// left there by the walk's framing kept (<c>BattleDirector.Lower</c>), which took tape 092559's note 2139 from 12.1, 8.6, 10.4, 7.9
    /// to one way down; the fights' are a walkers' stop handing over to the walk's own shot nearer (seven) and the bandits' 1269, a
    /// walkers' stop widening from a pan at 7.4 to 11.5. Fourth, a quiet's end followed within 3 ticks by a cut while watching
    /// (<see cref="ChurnMeasure.QuietCuts"/>, the user's note 8893): none in the fights at e806d2e6's camera or since; on tape 093806 the
    /// quiet's end at 8646 cut to a reserve wolf 56 units off, which B's shot held off for the stop to come now spares.
    /// </summary>
    private static readonly Dictionary<string, (int JoinsRefound, int CutStepped30, int WalkReversals, int QuietCuts)> JoinBaseline = new()
    {
        ["wolves"] = (0, 0, 3, 0),
        ["bandits"] = (1, 0, 2, 0),
        ["rats"] = (0, 0, 0, 0),
        ["wolves split"] = (0, 0, 1, 0),
        ["bandits split"] = (2, 0, 2, 0),
    };

    // The goal steps' excess over the least move that served, degrees summed (GoalSteps.ExcessSum), watching and control, each fight's to
    // a tenth, rounded up.
    private const float WolvesExcess0 = 114.0f, WolvesExcess1 = 200.7f, BanditsExcess0 = 381.9f, BanditsExcess1 = 232.0f,
        RatsExcess0 = 200.2f, RatsExcess1 = 437.1f, WolvesSplitExcess0 = 325.9f, WolvesSplitExcess1 = 851.8f,
        BanditsSplitExcess0 = 252.5f, BanditsSplitExcess1 = 1459.7f;

    /// <summary>
    /// The most the ground clamp may lift the eye in any fight, units: what it already lifted the eye in the bandits' split fight (0.63)
    /// near rising ground. A lift is smooth (the clamp raising the eye over the ground as the view goes round), not a fault; a step of
    /// it is, and eye steps are held at none. The ticks lifted are bounded by their sum over the five fights. The re-based drift lifts the
    /// eye in the rats' fight too, 21 ticks by 0.47 at most (about 11393 to 11416, and 12760: the view stands about 41° further round the same
    /// shot, near rising ground), where the restarted drift never lifted it there.
    /// </summary>
    private const float LiftMost = 0.65f;

    /// <summary>
    /// A fight's churn not grossly past its baseline: each count no more than a third above it where that's 3 or more (the excess, a third
    /// and 30°). The churn's bound is its sum over the five fights (<see cref="AssertChurnSums"/>); the mover's own measures, the eye's
    /// lift and steps, are hard per fight.
    /// </summary>
    private static void AssertChurn(ChurnMeasure c, string fight)
    {
        var b = ChurnBaseline[fight];
        var g = c.Goals;
        int[] steps = [g.Unneeded[0], g.Unneeded[1], g.Needed[0], g.Needed[1]];
        string Why(string what) => $"{fight}: {what}; {c}: {string.Join("; ", g.Notes.Concat(c.Notes).Take(12))}";
        void Gross(string what, int now, int was) =>
            Assert.True(now <= was * 4 / 3f || now - was < 3, Why($"{what} {now} grossly past its baseline {was}"));
        for (var i = 0; i < 4; i++)
            Gross($"goal steps [{i}]", steps[i], b.Steps[i]);
        for (var i = 0; i < 2; i++)
            Assert.True(g.ExcessSum[i] <= b.Excess[i] * 4 / 3f || g.ExcessSum[i] - b.Excess[i] < 30, Why($"excess over the least move [{i}] {g.ExcessSum[i]:F1} grossly past {b.Excess[i]:F1}"));
        for (var i = 0; i < 2; i++)
            Gross($"abandoned [{i}]", c.Abandoned[i], b.Abandoned[i]);
        Gross("cuts refound", c.CutRefound, b.CutRefound);
        Gross("drift restarts", c.DriftRestarts, b.Drift);
        Gross("drift reversed", c.DriftReversals, b.Reversed);
        Gross("source changes", c.SourceChanges, b.Sources);
        Gross("source changes within 30 ticks", c.SourceQuick, b.Quick);
        Assert.True(c.MostLift <= LiftMost && c.EyeSteps <= b.EyeSteps, Why($"the eye lifted {c.MostLift:F2}, stepped {c.EyeSteps}"));
        // One mover: nothing moves the aim faster than the capped motion's own speed, and nothing runs it past a goal that stands still
        // (the tape's 12802 ran 7.9 past on a carry the channel's brake couldn't see).
        Assert.True(c.AimExcess <= 0.05f, Why($"aim {c.AimExcess:F2}/s past its own speed"));
        Assert.True(c.RunPast <= 0.25f, Why($"run {c.RunPast:F2} past a still goal"));
    }

    /// <summary>Each churn measure summed over the five fights no more than its baseline's sum, each fight's printed.</summary>
    private static void AssertChurnSums(IReadOnlyList<(string Name, ChurnMeasure Churn)> fights)
    {
        Assert.Equal(ChurnBaseline.Count, fights.Count);
        var rows = fights.Select(f => (f.Name, Now: Of(f.Churn), Was: Row(ChurnBaseline[f.Name], JoinBaseline[f.Name]))).ToList();
        string[] names = ["unneeded watching", "unneeded control", "needed watching", "needed control", "excess watching", "excess control",
            "abandoned watching", "abandoned control", "cuts refound", "drift restarts", "drift reversed", "source changes",
            "source changes within 30", "lift ticks", "joins refound", "cuts then the stop's shot stepping within 30", "walk distance reversed", "quiet ends then a cut within 3"];
        var over = new List<string>();
        for (var i = 0; i < names.Length; i++)
        {
            var (now, was) = (rows.Sum(r => r.Now[i]), rows.Sum(r => r.Was[i]));
            if (now > was + 0.05f)
                over.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{names[i]} {now:0.#} > {was:0.#} ({string.Join(", ", rows.Select(r => $"{r.Name} {r.Now[i]:0.#}/{r.Was[i]:0.#}"))})"));
        }
        Assert.True(over.Count == 0, "summed over the five fights, past the baseline: " + string.Join("; ", over));

        static float[] Of(ChurnMeasure c) =>
            [c.Goals.Unneeded[0], c.Goals.Unneeded[1], c.Goals.Needed[0], c.Goals.Needed[1], c.Goals.ExcessSum[0], c.Goals.ExcessSum[1],
                c.Abandoned[0], c.Abandoned[1], c.CutRefound, c.DriftRestarts, c.DriftReversals, c.SourceChanges, c.SourceQuick, c.LiftTicks, c.JoinsRefound, c.CutStepped30, c.WalkReversals, c.QuietCuts];
    }

    private static float[] Row((int[] Steps, float[] Excess, int[] Abandoned, int CutRefound, int Drift, int Reversed, int Sources, int Quick, int Lift, float MostLift, int EyeSteps) b,
        (int JoinsRefound, int CutStepped30, int WalkReversals, int QuietCuts) j) =>
        [b.Steps[0], b.Steps[1], b.Steps[2], b.Steps[3], b.Excess[0], b.Excess[1], b.Abandoned[0], b.Abandoned[1], b.CutRefound, b.Drift,
            b.Reversed, b.Sources, b.Quick, b.Lift, j.JoinsRefound, j.CutStepped30, j.WalkReversals, j.QuietCuts];

    /// <summary>
    /// The camera's churn over one battle: goals swapped though nothing in the scene moved, goals set off toward and given up, cuts whose
    /// shot is found again at once, drift restarts, changes of who frames the shot, melee aims' entries, and the ground clamp lifting the
    /// eye. The definitions are those of the user's five tapes of Nov 28 (docs/systems/cameras.md, "The measures"), so the scripted
    /// fights' numbers can be set beside the tapes'. Index 0 of a pair is watching, 1 control.
    /// </summary>
    private sealed class ChurnMeasure
    {
        /// <summary>The found shot (a stop's own, else the camera's planned) stepping with every body within a unit of where it was at the last step: more than 30° round, and the rest.</summary>
        public int[] RefoundBig = new int[2], RefoundSmall = new int[2];

        /// <summary>A goal the view set off toward replaced within 60 ticks by one more than 10° or 2 units of aim away.</summary>
        public int[] Abandoned = new int[2];

        /// <summary>Cuts while watching, and of them those followed within 3 ticks by the found shot stepping again.</summary>
        public int WatchCuts, CutRefound;

        /// <summary>Cuts while watching followed within 30 ticks by the stop's shot stepping (the user's note 3467: 14 ticks after).</summary>
        public int CutStepped30;

        /// <summary>A quiet's end followed within 3 ticks by a cut while watching.</summary>
        public int QuietCuts;

        /// <summary>B's changed shot held off for a stop known to come (<see cref="BattleDirector.HeldOff"/>), and the ticks held off.</summary>
        public int HeldOff, HeldOffTicks;

        private bool _quietWas;
        private int _quietEnd = int.MinValue / 2, _quietCounted = int.MinValue / 2;

        /// <summary>Results joining a stop already begun answered by its shot found afresh, and all joins (<see cref="BattleDirector.JoinsRefound"/>).</summary>
        public int JoinsRefound, Joins;

        /// <summary>The drift's angle restarting while watching, and of those, the drift turning the other way after.</summary>
        public int DriftRestarts, DriftReversals;

        /// <summary>Changes of what frames the goal while watching, and those within 30 ticks of the one before.</summary>
        public int SourceChanges, SourceQuick;

        /// <summary>Each melee aim's entry (a blow's, not a ranged attack's): its yaw, aim and distance change over the aim, its peak yaw rate, its ticks, and whether it cut.</summary>
        public List<(float Yaw, float Aim, float Distance, float Peak, int Ticks, bool Cut)> Aims { get; } = [];

        /// <summary>Ticks the ground clamp lifted the eye, the largest lift, and ticks the eye's height stepped more than 0.5 outside a cut.</summary>
        public int LiftTicks, EyeSteps;

        public float MostLift;

        /// <summary>
        /// The mover's own: the most the aim drawn moved faster than the capped motion's own aim speed (units a second; anything carrying it
        /// besides the motion's channel shows here), outside cuts and the player's hand; and the farthest the aim ran past a goal that
        /// stood still, from the nearest it came, once it had come within 0.3 of it.
        /// </summary>
        public float AimExcess, RunPast;

        public List<string> Notes { get; } = [];

        /// <summary>No visible move: under 3°, 0.3 of aim and 5% of distance, and no cut.</summary>
        public int AimsUnmoved => Aims.Count(a => !a.Cut && MathF.Abs(a.Yaw) < 3 && a.Aim < 0.3f && MathF.Abs(a.Distance) < 0.05f);

        public float AimPeak => Aims.Select(a => a.Peak).DefaultIfEmpty().Max();

        private Shot? _found, _goal;
        private (string Kind, Beat? Key, int First)? _stopWas;
        private Dictionary<Combatant, Vector3>? _lastFind;
        private (int D, Shot Goal, float Yaw, float Aim, bool SetOff, int Mode)? _candidate;
        private int _cut30Counted = int.MinValue / 2;
        private int _cutAt = int.MinValue / 2, _cutCounted = int.MinValue / 2, _lastSource = int.MinValue / 2, _prevD = int.MinValue / 2;
        private string? _source;
        private float? _driftWas, _eyeWas;
        private readonly List<int> _restarts = [];
        private readonly Dictionary<int, float> _driftRates = [];
        private bool _wasAiming;
        private readonly List<(Shot Shot, bool Cut)> _aim = [];
        private bool _aimBlow;
        private int _modeAt = int.MinValue / 2;
        private List<Shot>? _exit;

        /// <summary>Each aim left back to the turn without acting: the yaw, the distance's share and the aim's change over the 40 ticks after.</summary>
        public List<(float Yaw, float Distance, float Aim)> Exits { get; } = [];

        /// <summary>A run of shots' yaw turned in all, and the ticks from its first moving tick to its last.</summary>
        private static (float Yaw, int Ticks) Turned(List<Shot> shots)
        {
            var (yaw, first, last) = (0f, -1, -1);
            for (var i = 1; i < shots.Count; i++)
            {
                var step = Shot.Wrap(shots[i].Yaw - shots[i - 1].Yaw) * 180 / MathF.PI;
                yaw += step;
                if (MathF.Abs(step) * 60 > 1 || Vector3.Distance(shots[i].Aim, shots[i - 1].Aim) * 60 > 0.3f)
                    (first, last) = (first < 0 ? i : first, i);
            }
            return (yaw, first < 0 ? 0 : last - first + 1);
        }
        private Shot? _shotWas;
        private Vector3? _stillGoal;
        private bool _arrived;
        private float _nearest = float.MaxValue;

        private static bool Steps(Shot a, Shot b) => GoalSteps.Steps(a, b);

        /// <summary>The found shot's steps judged by the keep-question: unneeded, and needed with their excess over the least move.</summary>
        public GoalSteps Goals { get; } = new();

        /// <summary>One drawn tick. <paramref name="mode"/>: 0 watching, 1 control, -1 neither.</summary>
        public void Step(int d, int mode, bool cut, bool opening, BattleFrame frame, BattleDirector director, CombatState state)
        {
            var cam = director.Camera;
            if (cam.Motion is not { } motion)
                return;
            var shot = motion.Current;
            var next = d == _prevD + 1;
            _prevD = d;
            var stop = director.Stop;
            var found = stop?.Shot ?? cam.Planned;
            var bodies = frame.Bodies.ToDictionary(b => b.Combatant, b => b.Centre);
            var foundStep = false;
            // A melee aim's either edge is a change of mode, which moves the shot by rule (the restructure's principle 6): not churn.
            if ((state == CombatState.TargetAttack) != _wasAiming)
                _modeAt = d;
            var modeChange = d - _modeAt <= 2;
            if (next && _found is { } was && mode >= 0 && !cam.Released && !opening && !modeChange && Steps(found, was))
            {
                foundStep = true;
                Goals.Step(d, mode, was, found, cam, director.Framed);
                var moved = _lastFind is null ? float.MaxValue
                    : bodies.Where(b => _lastFind.ContainsKey(b.Key)).Select(b => Vector3.Distance(b.Value, _lastFind[b.Key])).DefaultIfEmpty().Max();
                if (moved < 1)
                {
                    var turn = MathF.Abs(Shot.Wrap(found.Yaw - was.Yaw)) * 180 / MathF.PI;
                    (turn > 30 ? RefoundBig : RefoundSmall)[mode]++;
                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"refound at {d} ({(mode == 0 ? "watching" : "control")}): {turn:F0} deg, distance {found.Distance - was.Distance:F1}, framed {director.Framed}, stop {stop?.Kind}, kind {cam.Kind}"));
                }
            }
            if (foundStep || _lastFind is null || !next)
                _lastFind = bodies;
            _found = found;

            // A cut while watching whose found shot steps again within 3 ticks.
            if (cut && mode == 0)
            {
                WatchCuts++;
                _cutAt = d;
            }
            // A quiet ending, and a cut while watching within 3 ticks of it (the user's note 8893: the quiet ended onto B's shot of a far
            // reserve, a cut, and the camera flew back for a stop due a tick later).
            if (_quietWas && !director.Quiet)
                _quietEnd = d;
            _quietWas = director.Quiet;
            if (cut && mode == 0 && d - _quietEnd <= 3 && _quietCounted != _quietEnd)
            {
                QuietCuts++;
                _quietCounted = _quietEnd;
                Notes.Add($"quiet ended at {_quietEnd}, cut at {d}: framed {director.Framed}, kind {cam.Kind}");
            }
            if (foundStep && d > _cutAt && d - _cutAt <= 3 && _cutCounted != _cutAt)
            {
                CutRefound++;
                _cutCounted = _cutAt;
                Notes.Add($"cut at {_cutAt} refound at {d}: framed {director.Framed}, stop {stop?.Kind}");
            }
            if (foundStep && stop is not null && d > _cutAt && d - _cutAt <= 30 && _cut30Counted != _cutAt)
            {
                CutStepped30++;
                _cut30Counted = _cutAt;
                Notes.Add($"cut at {_cutAt}, the stop's shot stepped at {d}");
            }
            (JoinsRefound, Joins) = (director.JoinsRefound, director.Joins);
            (HeldOff, HeldOffTicks) = (director.HeldOff, director.HeldOffTicks);

            // A goal set off toward and given up within 60 ticks for one far from it.
            var goal = cam.Goal;
            var yawSpeed = MathF.Abs(motion.Speeds.Yaw) * 180 / MathF.PI;
            var aimSpeed = motion.AimSpeed.Length();
            if (next && _goal is { } goalWas && mode >= 0 && !cam.Released && !modeChange && Steps(goal, goalWas))
            {
                if (_candidate is { SetOff: true } c && d - c.D <= 60 && !cut
                    && (MathF.Abs(Shot.Wrap(goal.Yaw - c.Goal.Yaw)) > ShotFinder.Rad(10) || Vector3.Distance(goal.Aim, c.Goal.Aim) > 2))
                {
                    Abandoned[mode]++;
                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"abandoned at {d} the goal of {c.D} ({(mode == 0 ? "watching" : "control")}): {Shot.Wrap(goal.Yaw - c.Goal.Yaw) * 180 / MathF.PI:F0} deg, aim {Vector3.Distance(goal.Aim, c.Goal.Aim):F1}, framed {director.Framed}, kind {cam.Kind}"));
                }
                _candidate = (d, goal, yawSpeed, aimSpeed, false, mode);
            }
            else if (_candidate is { SetOff: false } c && (yawSpeed - c.Yaw > 3 || aimSpeed - c.Aim > 0.5f))
            {
                _candidate = c with { SetOff = true };
            }
            if (mode < 0 || cam.Released)
                _candidate = null;
            _goal = goal;

            WalkDistance(d, next, mode == 0 && !cam.Released && !cut
                && (stop?.Kind == "walkers" || director.Framed == "pan with the walker" || (stop is null && cam.Kind.Contains("walk", StringComparison.Ordinal))), goal.Distance, $"{stop?.Kind ?? "-"}/{director.Framed}/{cam.Kind}");

            if (mode == 0)
            {
                // The drift's restarts, reversals judged once the battle's done.
                if (next && _driftWas is { } a && MathF.Abs(cam.DriftAngle - a) > ShotFinder.Rad(0.6f))
                {
                    DriftRestarts++;
                    _restarts.Add(d);
                }
                _driftWas = cam.DriftAngle;
                _driftRates[d] = cam.DriftRate * 180 / MathF.PI;

                // What frames the goal: the hook's labels.
                var source = Source(director);
                var id = stop is null ? ((string, Beat?, int)?)null : (stop.Kind, stop.Key, stop.First);
                if (_source is not null && next && (source != _source || !Equals(id, _stopWas)))
                {
                    SourceChanges++;
                    if (d - _lastSource <= 30)
                        SourceQuick++;
                    _lastSource = d;
                }
                (_source, _stopWas) = (source, id);
            }
            else
            {
                (_driftWas, _source, _stopWas) = (null, null, null);
            }

            // A melee aim: from the tick before it to its end, at most 90 ticks.
            var aiming = state == CombatState.TargetAttack;
            if (aiming && !_wasAiming && _shotWas is { } before)
            {
                _aim.Clear();
                _aim.Add((before, false));
                _aimBlow = false;
            }
            if (aiming && _aim.Count is > 0 and <= 90)
            {
                _aim.Add((shot, cut));
                // A blow's aim, not a ranged one's, which has a reticle and its own framing.
                _aimBlow |= cam.Kind.StartsWith("aiming a blow", StringComparison.Ordinal);
            }
            if (!aiming && _wasAiming)
            {
                EndAim();
                // Left without acting, back to the turn: the 40 ticks after, for the aim's reverse.
                if (state == CombatState.Turn && _shotWas is { } left && _aimBlow)
                    _exit = [left];
            }
            if (_exit is { } exit)
            {
                exit.Add(shot);
                if (exit.Count > 40 || state != CombatState.Turn || cut)
                {
                    var (yawBack, _) = Turned(exit);
                    Exits.Add((yawBack, exit[^1].Distance / MathF.Max(exit[0].Distance, 1e-3f) - 1, Vector3.Distance(exit[0].Aim, exit[^1].Aim)));
                    _exit = null;
                }
            }
            _wasAiming = aiming;

            // The ground clamp: the eye drawn above the shot's own.
            var eye = cam.Camera.Position.Y;
            var lift = eye - shot.Eye.Y;
            if (mode >= 0 && lift > 0.02f)
            {
                LiftTicks++;
                MostLift = MathF.Max(MostLift, lift);
            }
            if (mode >= 0 && next && !cut && d - _cutAt > 1 && _eyeWas is { } e && MathF.Abs(eye - e) > 0.5f)
            {
                EyeSteps++;
                Notes.Add(string.Create(CultureInfo.InvariantCulture, $"eye stepped {eye - e:F2} at {d}"));
            }
            _eyeWas = eye;

            // The mover: the aim's speed drawn against its own, and a still goal run past.
            if (mode >= 0 && next && !cut && d - _cutAt > 1 && !cam.Released && _shotWas is { } drawnWas)
            {
                var excess = Vector3.Distance(shot.Aim, drawnWas.Aim) * 60 - aimSpeed;
                if (excess > AimExcess + 0.05f)
                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"aim {excess:F2}/s past its own speed at {d}: kind {cam.Kind}, framed {director.Framed}"));
                AimExcess = MathF.Max(AimExcess, excess);
            }
            if (_stillGoal is { } still && Vector3.Distance(still, goal.Aim) < 0.01f && next && !cut)
            {
                var off = Vector3.Distance(shot.Aim, still);
                _arrived |= off < 0.3f;
                _nearest = MathF.Min(_nearest, off);
                if (_arrived && off - _nearest > RunPast)
                {
                    RunPast = off - _nearest;
                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"ran {off:F2} past a still goal at {d}: kind {cam.Kind}, framed {director.Framed}"));
                }
            }
            else
            {
                (_arrived, _nearest) = (false, float.MaxValue);
            }
            _stillGoal = goal.Aim;
            _shotWas = shot;
        }

        /// <summary>
        /// While a walkers' stop or a walk's shot is shown watching: the goal's distance going more than <see cref="WalkSwing"/> out and
        /// then in, or in and then out, within 180 ticks (the user's note 2139: 12.4, 10.0, 8.8, 10.5, 7.9 in 150 ticks).
        /// </summary>
        public int WalkReversals;

        private const float WalkSwing = 0.4f;
        private int _walkDir = int.MinValue, _walkLegAt, _walkExtremeAt;
        private float _walkExtreme;

        private string _walkLabel = "";

        private void WalkDistance(int d, bool next, bool walking, float distance, string label)
        {
            if (!walking || !next)
            {
                _walkDir = walking ? 0 : int.MinValue;
                (_walkExtreme, _walkExtremeAt, _walkLegAt) = (distance, d, d);
                if (walking)
                    _walkDir = 0;
                return;
            }
            if (_walkDir == int.MinValue)
            {
                (_walkDir, _walkExtreme, _walkExtremeAt, _walkLegAt) = (0, distance, d, d);
                return;
            }
            if (_walkDir == 0)
            {
                if (MathF.Abs(distance - _walkExtreme) > WalkSwing)
                    (_walkDir, _walkLegAt, _walkExtreme, _walkExtremeAt) = (MathF.Sign(distance - _walkExtreme), _walkExtremeAt, distance, d);
                return;
            }
            if ((distance - _walkExtreme) * _walkDir > 0)
            {
                (_walkExtreme, _walkExtremeAt, _walkLabel) = (distance, d, label);
                return;
            }
            if (MathF.Abs(distance - _walkExtreme) > WalkSwing)
            {
                if (d - _walkLegAt <= 180)
                {
                    WalkReversals++;
                    Notes.Add(string.Create(CultureInfo.InvariantCulture, $"walk distance reversed at {d}: {_walkExtreme:F1} at {_walkExtremeAt}, now {distance:F1} ({_walkLabel} then {label})"));
                }
                (_walkDir, _walkLegAt, _walkExtreme, _walkExtremeAt) = (-_walkDir, _walkExtremeAt, distance, d);
            }
        }

        /// <summary>Ends the battle's measure.</summary>
        public void Finish()
        {
            if (_wasAiming)
                EndAim();
            foreach (var d in _restarts)
            {
                var before = Enumerable.Range(d - 5, 5).Where(_driftRates.ContainsKey).Select(t => _driftRates[t]).Where(r => MathF.Abs(r) > 1).ToList();
                var after = Enumerable.Range(d + 10, 31).Where(_driftRates.ContainsKey).Select(t => _driftRates[t]).Where(r => MathF.Abs(r) > 1).ToList();
                if (before.Count > 0 && after.Count > 0 && before[^1] * after[^1] < 0)
                    DriftReversals++;
            }
        }

        private void EndAim()
        {
            if (_aim.Count >= 2 && _aimBlow)
            {
                var (yaw, peak) = (0f, 0f);
                for (var i = 1; i < _aim.Count; i++)
                {
                    var step = Shot.Wrap(_aim[i].Shot.Yaw - _aim[i - 1].Shot.Yaw) * 180 / MathF.PI;
                    yaw += step;
                    if (!_aim[i].Cut)
                        peak = MathF.Max(peak, MathF.Abs(step) * 60);
                }
                var (first, last) = (_aim[0].Shot, _aim[^1].Shot);
                var (_, moving) = Turned(_aim.Select(x => x.Shot).ToList());
                Aims.Add((yaw, Vector3.Distance(first.Aim, last.Aim), last.Distance / MathF.Max(first.Distance, 1e-3f) - 1, peak, moving, _aim.Any(x => x.Cut)));
            }
            _aim.Clear();
        }

        /// <summary>The mechanism framing the goal, as the tapes' hook labelled it.</summary>
        private static string Source(BattleDirector director)
        {
            var cam = director.Camera;
            if (director.Stop is { } stop)
                return "stop:" + stop.Kind;
            var f = director.Framed;
            if (f.StartsWith("quiet", StringComparison.Ordinal))
                return "quiet";
            if (f is "pan with the walker" or "hold" or "brace" or "pin" or "own kept" or "own" or "back, walkers" or "back, easing in" or "turned toward its pack")
                return f;
            if (f.StartsWith("back", StringComparison.Ordinal) || f.StartsWith("middle", StringComparison.Ordinal))
                return "back:beats";
            if (f.StartsWith("goal holds", StringComparison.Ordinal))
                return "B+holds";
            var k = cam.Kind.Replace(", the shot shown kept", "", StringComparison.Ordinal);
            foreach (var p in (string[])["over the shoulder", "no enemy ahead", "aiming a blow", "aiming a spell", "the player's action", "an AI's turn", "an AI's walk", "an AI's flight", "loosing", "the hit", "held while", "held", "the turn to come"])
                if (k.StartsWith(p, StringComparison.Ordinal))
                    return "B:" + (p == "an AI's flight" ? "an AI's walk" : p);
            return "B:" + k;
        }

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"churn: refound with nothing moved watching {RefoundBig[0]}+{RefoundSmall[0]}, control {RefoundBig[1]}+{RefoundSmall[1]} (over 30 deg + the rest); " +
            $"goals abandoned watching {Abandoned[0]}, control {Abandoned[1]}; cuts while watching refound within 3 ticks {CutRefound} of {WatchCuts}, the stop's shot stepping within 30 {CutStepped30}; quiet ends then a cut {QuietCuts}; held off {HeldOff} for {HeldOffTicks} ticks; joins refound {JoinsRefound} of {Joins}; " +
            $"drift restarts {DriftRestarts}, reversed {DriftReversals}; source changes watching {SourceChanges}, within 30 ticks {SourceQuick}; " +
            $"melee aims {Aims.Count}: no visible move {AimsUnmoved}, peak yaw rate {AimPeak:F0} deg/s, ticks {string.Join(" ", Aims.Select(a => a.Ticks))}; " +
            $"eye lifted {LiftTicks} ticks, most {MostLift:F2}, stepped {EyeSteps}; aim past its own speed {AimExcess:F2}/s, run past a still goal {RunPast:F2}; {Goals}");
    }
}
