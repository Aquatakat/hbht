using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Core.Tests;

/// <summary>The chain (docs/battle-camera-design.md, section 9): trucks, takes over several moments, transitions and the path.</summary>
public sealed class CameraChainTests
{
    private static readonly CameraTuning Tuning = CameraTuning.Default;
    private const float Deg = MathF.PI / 180;
    private static readonly (Vector2, Vector2) Bounds = (new Vector2(-40, -40), new Vector2(40, 40));

    private static Combatant Body(int slot)
    {
        var entity = Characters.Alaron() with { Id = Entity(0x2000 + slot) };
        var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1);
        return new Combatant(slot, Characters.Create(entity), look, new Body(Vector3.Zero, 0.7f), CombatantFlags.Active);
    }

    private static Vector3 At(float x, float z) => new(x, 1, z);

    private static Shot Pose(Vector3 aim, float yawDeg, float pitchDeg, float distance) => new(aim, yawDeg * Deg, pitchDeg * Deg, distance);

    private static float Term(IEnumerable<CameraTerm> terms, string name) => terms.Where(t => t.Name == name).Sum(t => t.Cost);

    private readonly Combatant _a = Body(0), _b = Body(1), _c = Body(2), _d = Body(3);
    private readonly Dictionary<Combatant, Vector3> _places = [];

    private CameraField Field(CameraTuning? t = null) =>
        new(new CameraArena(Worlds.Ground(-50, 50), Bounds, t ?? Tuning), (c, _) => _places.TryGetValue(c, out var p) ? p : null, [_a, _b, _c, _d]);

    /// <summary>A blow from <paramref name="source"/> on <paramref name="target"/> striking at <paramref name="tick"/>, as a moment alone.</summary>
    private CameraMoment Blow(Combatant source, Vector3 from, Combatant target, Vector3 to, int tick, int start)
    {
        (_places[source], _places[target]) = (from, to);
        var beat = new Beat(new DrawnAction(0, source, 0), target, BeatKind.Damage, tick);
        var strike = new CameraStrike(beat, tick, BeatKind.Damage, target, source, to, from, tick + 30);
        var arc = new CameraArc(0, source, CameraShape.Close, start, tick, tick + 30, [strike], [], false, Vector2.Distance(new(from.X, from.Z), new(to.X, to.Z)), [to, from]);
        return new CameraMoment(start, tick + 30, CameraShape.Close, [arc], [strike], [],
            [new CameraSubjects(tick, [new CameraSubject(target, to, 1), new CameraSubject(source, from, 0.5f)])]);
    }

    [Fact]
    public void ATruckEndsOnItsBaseAim()
    {
        var walk = new ScheduledWalk(_a, 0, 0, 120, At(-10, 0), At(0, 0), 10, [At(-10, 0), At(0, 0)]);
        var m = new CameraMoment(0, 200, CameraShape.Approach, [], [], [walk], [new CameraSubjects(120, [new CameraSubject(_a, At(0, 0), 0.5f)])]);
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50), Bounds, Tuning),
            (c, tick) => c == _a ? Vector3.Lerp(At(-10, 0), At(0, 0), Math.Clamp(tick / 120f, 0, 1)) : null, [_a]);
        var basePose = Pose(At(0, 0), 0, 12, 9);
        var truck = CameraTakes.Moves([basePose], m, 0, 200, field).First(x => x.Move == TakeMove.TruckLeft);
        // It starts back along the walk by 30% of the 10 units to go, ends on the base aim as the walk does, and stays.
        Assert.Equal(-3, truck.At(0).Aim.X, 3);
        Assert.Equal(0, truck.At(120).Aim.X, 3);
        Assert.Equal(0, truck.At(200).Aim.X, 3);
        Assert.True(truck.At(200).Yaw > truck.At(120).Yaw, "its slight turn runs the whole take");
        // A long walk starts back at most TakeTruckBackMost.
        var far = new ScheduledWalk(_a, 0, 0, 120, At(-40, 0), At(0, 0), 40, []);
        var mf = m with { Approach = [far] };
        var ff = field with { Place = (c, tick) => c == _a ? Vector3.Lerp(At(-40, 0), At(0, 0), Math.Clamp(tick / 120f, 0, 1)) : null };
        Assert.Equal(-Tuning.TakeTruckBackMost, CameraTakes.Moves([basePose], mf, 0, 200, ff).First(x => x.Move == TakeMove.TruckRight).At(0).Aim.X, 3);
    }

    [Fact]
    public void ATakeOverTwoMomentsHoldsBothTargetsAtTheirStrikes()
    {
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 100, 0);
        var two = Blow(_c, At(6, 4), _d, At(6, 2), 200, 140);
        var joined = CameraTakes.Join([one, two]);
        Assert.Equal(2, joined.Strikes.Count);
        Assert.Equal((0, 230), (joined.Start, joined.End));
        var field = Field();
        var bases = CameraTakes.BasePoses(joined, 0, null, null, CameraDice.For(1, 0), field, whole: true);
        var takes = CameraTakes.Moves(bases, joined, 0, 230, field);
        var instants = CameraTakes.Instants(joined, 0, 230, field);
        var best = takes.Select(x => (x, j: CameraTakes.Judge(x, joined, instants, field, true))).Where(x => x.j.Allowed).MinBy(x => x.j.Cost);
        Assert.NotNull(best.x);
        foreach (var s in joined.Strikes)
            Assert.Null(field.Arena.Sees(best.x.At(s.Tick), new ShotSubject(s.TargetAt!.Value, 0.7f), field.BodiesAt(s.Tick)));
    }

    private static ChainEnd End(Shot pose, int tick, TakeMove? move = null, params HeldBody[] held) => new(pose, tick, move, held);

    [Fact]
    public void TheTransitionPricesItsTurnAndTravel()
    {
        var tr = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(Pose(At(2, 0), 30, 12, 9), 600), Tuning);
        Assert.False(tr.Cut);
        Assert.Equal(30, Term(tr.Terms, CameraChain.Turn), 2);
        Assert.Equal(2 * Tuning.ChainTravel, Term(tr.Terms, CameraChain.Travel), 2);
        Assert.Equal(0, Term(tr.Terms, CameraChain.ShortOfTime));
        Assert.Equal(30 + 6, tr.Cost, 2);
        Assert.Equal((int)MathF.Ceiling(BeatShots.TurnTime(30 * Deg, Tuning) * 60), tr.Need);
        Assert.Equal(600 - tr.Need, tr.Leave);
    }

    [Fact]
    public void ATransitionShortOfTimeCostsBySecondAndPastASecondIsACut()
    {
        var need = (int)MathF.Ceiling(BeatShots.TurnTime(120 * Deg, Tuning) * 60);
        var shortBy = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(Pose(At(0, 0), 120, 12, 9), need - 30), Tuning);
        Assert.False(shortBy.Cut);
        Assert.Equal(30, shortBy.Short);
        Assert.Equal(0.5f * Tuning.ChainShort, Term(shortBy.Terms, CameraChain.ShortOfTime), 2);
        var cut = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(Pose(At(0, 0), 120, 12, 9), need - 61), Tuning);
        Assert.True(cut.Cut);
        Assert.Equal(Tuning.ChainCut, cut.Cost, 2);
    }

    [Fact]
    public void SidesFireForASwapAndNotForNearPoses()
    {
        HeldBody[] held = [new(_a, At(-2, 0), 0.7f), new(_b, At(2, 0), 0.7f)];
        // The eye on +Z, then on −Z: the pair swaps across the screen.
        var swap = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 10), 0, null, held), End(Pose(At(0, 0), 180, 12, 10), 900, null, held), Tuning);
        Assert.Equal(Tuning.ChainSides, Term(swap.Terms, CameraChain.Sides));
        var near = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 10), 0, null, held), End(Pose(At(0, 0), 3, 12, 10), 900, null, held), Tuning);
        Assert.Equal(0, Term(near.Terms, CameraChain.Sides));
        // Looking down the pair's line, both are near the middle: the swap from one end to the other isn't counted.
        var along = CameraChain.Transition(End(Pose(At(0, 0), 89, 12, 10), 0, null, held), End(Pose(At(0, 0), 91, 12, 10), 900, null, held), Tuning);
        Assert.Equal(0, Term(along.Terms, CameraChain.Sides));
    }

    [Fact]
    public void TheSameMoveTwiceCosts()
    {
        var same = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0, TakeMove.OrbitLeft), End(Pose(At(0, 0), 0, 12, 9), 300, TakeMove.OrbitLeft), Tuning);
        Assert.Equal(Tuning.ChainSameMove, Term(same.Terms, CameraChain.SameMove));
        var other = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0, TakeMove.OrbitLeft), End(Pose(At(0, 0), 0, 12, 9), 300, TakeMove.OrbitRight), Tuning);
        Assert.Equal(0, Term(other.Terms, CameraChain.SameMove));
    }

    // Two blows at places 14 units apart, the first's pair along X and the second's along Z, so their side-on views are 90° round.
    private (CameraMoment One, CameraMoment Two) Apart(int second)
    {
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 100, 0);
        var two = Blow(_c, At(14, 2), _d, At(14, 0), second, second - 60);
        return (one, two);
    }

    [Fact]
    public void WithTimeTwoMomentsGetTwoTakesAndOneTurn()
    {
        var t = Tuning with { TakeRandom = 0 };
        var (one, two) = Apart(700);
        var plan = CameraChain.Plan([one, two], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(1, 0), Field(t))!;
        Assert.Equal(2, plan.Takes.Count);
        Assert.All(plan.Transitions, x => Assert.False(x.Cut));
        Assert.All(plan.Transitions, x => Assert.Equal(0, x.Short));
    }

    [Fact]
    public void WithNoTimeTwoMomentsGetOneWiderTakeRatherThanACut()
    {
        var t = Tuning with { TakeRandom = 0 };
        var (one, two) = Apart(140);
        var plan = CameraChain.Plan([one, two], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(1, 0), Field(t))!;
        Assert.All(plan.Transitions, x => Assert.False(x.Cut));
        var take = Assert.Single(plan.Takes);
        Assert.Equal((0, 1), (take.First, take.Last));
    }

    [Fact]
    public void APoseALittleWorseForTheFirstMomentAndWellPlacedForTheSecondWins()
    {
        // One take a moment: the first's own best orbits away from where the second needs the view.
        var t = Tuning with { TakeRandom = 0, ChainGroupMost = 1 };
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 100, 0);
        var two = Blow(_c, At(0, 2), _d, At(0, 0), 260, 200);
        var field = Field(t);
        var present = Pose(At(1, 0), 0, 12, 9);
        var alone = CameraTakes.Choose(one, 0, present, null, CameraDice.For(1, 0), field).Best!;
        var plan = CameraChain.Plan([one, two], 0, present, CameraDice.For(1, 0), field)!;
        Assert.Equal(2, plan.Takes.Count);
        Assert.NotEqual(alone.Take, plan.Takes[0].Take);
        Assert.True(plan.Takes[0].Judgement.Cost > alone.Cost, $"chain's first {plan.Takes[0].Judgement.Cost}, alone {alone.Cost}");
    }

    [Fact]
    public void TheSameSeedGivesTheSameChain()
    {
        var (one, two) = Apart(400);
        var a = CameraChain.Plan([one, two], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(3, 1), Field())!;
        var b = CameraChain.Plan([one, two], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(3, 1), Field())!;
        Assert.Equal(a.Takes.Select(x => x.Take), b.Takes.Select(x => x.Take));
        Assert.Equal(a.Cost, b.Cost);
    }

    [Fact]
    public void ThinningKeepsTheAnswerOnHandMadeMoments()
    {
        var (one, two) = Apart(400);
        var three = Blow(_a, At(2, 6), _b, At(0, 6), 600, 540);
        var thin = CameraChain.Plan([one, two, three], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(3, 1), Field())!;
        var all = CameraChain.Plan([one, two, three], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(3, 1), Field(), thin: false)!;
        Assert.True(thin.Kept < all.Kept);
        Assert.Equal(all.Cost, thin.Cost, 1);
    }

    [Fact]
    public void ALullShorterThanTheLeadTakenAloneIsNotShortOfTime()
    {
        var t = Tuning with { TakeRandom = 0, ChainGroupMost = 1 };
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 100, 0);
        var lull = new CameraMoment(131, 140, CameraShape.None, [], [], [], [new CameraSubjects(131, [new CameraSubject(_b, At(0, 0), 1)])], Lull: true);
        var plan = CameraChain.Plan([one, lull], 0, Pose(At(1, 0), 90, 12, 9), CameraDice.For(1, 0), Field(t))!;
        Assert.Equal(2, plan.Takes.Count);
        Assert.Equal(0, plan.Transitions[1].Short);
        Assert.False(plan.Transitions[1].Cut);
        Assert.Equal(0, Term(plan.Transitions[1].Terms, CameraChain.ShortOfTime));
    }
}
