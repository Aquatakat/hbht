using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Core.Tests;

/// <summary>The chain (docs/systems/battle-camera.md, section 9): trucks, takes over several moments, transitions and the path.</summary>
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
        new(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t ?? Tuning), (c, _) => _places.TryGetValue(c, out var p) ? p : null, [_a, _b, _c, _d]);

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
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, Tuning),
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

    /// <summary>
    /// Dec 1's note 858: an archer walks 8 units toward his target and looses from 10 apart, a third body of the party standing near
    /// his walk's end. Before, she was who the walk was at, a subject at weight 1 dragging the aim off the two, and the take chosen, made
    /// on one framing at the strike, pulled out while he walked in: a PullOutLeft, 24.4 from the archer as he sets off and 17.9 at the
    /// blow but 6.8 from his target then and 8.2 at it.
    /// </summary>
    [Fact]
    public void AWalkIntoAnArrowClosesInFromWhereTheTwoStoodToWhereTheyStandAtTheStrike()
    {
        var t = Tuning with { TakeRandom = 0 };
        var archer = new Combatant(9, Characters.Create(Characters.Alaron() with { Id = Entity(0x2109) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active | CombatantFlags.Hostile);
        var (from, to, target, bystander) = (At(-18, 0), At(-10, 0), At(0, 0), At(-9, 4.5f));
        var walk = new ScheduledWalk(archer, 0, 0, 240, from, to, 8, [from, to]);
        var beat = new Beat(new DrawnAction(0, archer, 0), _a, BeatKind.Damage, 340);
        var loose = new ScheduledResult(beat, 0, BeatKind.Damage, _a, archer, 340, target, to, 370, 370);
        var action = new ScheduledAction(0, archer, 0, 370, false, [walk], [loose], [], []);
        Vector3? Place(Combatant c, int tick) =>
            c == archer ? Vector3.Lerp(from, to, Math.Clamp(tick / 240f, 0, 1)) : c == _a ? target : c == _b ? bystander : null;
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t), Place, [archer, _a, _b]);
        var m = Assert.Single(CameraMoments.Of(new BattleTimeline(1, 0, 0, [action], true, null, null), Place, t, [archer, _a, _b]));

        // The walk is at whom the arrow is for; the bystander isn't a subject.
        Assert.DoesNotContain(m.Subjects.SelectMany(s => s.Bodies), b => b.Body == _b);

        var best = CameraChain.Plan([m], 0, Pose(from, 90, 12, 6), CameraDice.For(1, 0), field)!.Takes[0].Take;
        float Eye(int tick, Vector3 body) => Vector3.Distance(best.At(tick).Eye, body);
        Assert.True(Eye(340, to) <= Eye(0, from) && Eye(340, target) <= Eye(0, target),
            $"{best.Move}: the eye {Eye(0, from):F1}/{Eye(0, target):F1} from the archer and his target as he sets off, {Eye(340, to):F1}/{Eye(340, target):F1} at the blow");
        for (var tick = 6; tick <= 240; tick += 6)
            Assert.True(best.At(tick).Distance <= best.At(tick - 6).Distance + 1e-4f, $"{best.Move}: the distance grows at {tick}");
        // No wider at the blow than the two need: within the wider base pose of the nearest that holds them.
        var lens = field.Arena.Lens;
        var pose = best.At(340);
        var need = MathF.Max(t.StopLeast, ShotFraming.DistanceToHold([new(to, 0.7f, 0.5f), new(target, 0.7f, 1)], pose.Aim, pose.Yaw, pose.Pitch, lens));
        Assert.True(pose.Distance <= need * t.TakeWider + 1e-3f, $"{best.Move}: {pose.Distance:F1} at the blow, the two need {need:F1}");
        // Both seen at the blow, the archer along his walk.
        Assert.True(field.Arena.Framed(pose, new ShotSubject(to, 0.7f)) && field.Arena.Framed(pose, new ShotSubject(target, 0.7f)));
        for (var tick = 0; tick <= 240; tick += 12)
            Assert.True(field.Arena.Framed(best.At(tick), new ShotSubject(Place(archer, tick)!.Value, 0.7f)), $"{best.Move}: the archer out of frame at {tick}");
    }

    /// <summary>
    /// Rule 23 (203538 3014, Wolf 5): a wolf walks 9 units at Abrecan and does nothing. Drawn one after another a take can frame the wolf
    /// where it sets off and close on where it stops with Abrecan, arriving as it stops, never passing that framing; the scorer prices
    /// the walker out of frame over the whole walk and as it sets off. Under Start Early no such candidate is made and only the walk's
    /// last stretch is priced.
    /// </summary>
    [Fact]
    public void DrawnOneAfterAnotherAWalkWithNoStrikeHasATakeFromWhereItSetsOffToWhereItStops()
    {
        var t = Tuning with { TakeRandom = 0 };
        var wolf = new Combatant(9, Characters.Create(Characters.Alaron() with { Id = Entity(0x2109) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active | CombatantFlags.Hostile);
        var (from, to, hero) = (At(-20, 0), At(-11, 0), At(-9, 0));
        var walk = new ScheduledWalk(wolf, 0, 0, 380, from, to, 9, [from, to]);
        var action = new ScheduledAction(0, wolf, 0, 380, false, [walk], [], [], []);
        Vector3? Place(Combatant c, int tick) => c == wolf ? Vector3.Lerp(from, to, Math.Clamp(tick / 380f, 0, 1)) : c == _a ? hero : null;
        var tl = new BattleTimeline(1, 0, 0, [action], true, null, null);
        CameraField FieldOf(bool apart) => new(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t) { OneAfterAnother = apart }, Place, [wolf, _a]);

        var apart = FieldOf(true);
        var m = Assert.Single(CameraMoments.Of(tl with { OneAfterAnother = true }, Place, t, [wolf, _a]));
        var bases = CameraTakes.BasePoses(m, 0, null, CameraDice.For(1, 0), apart);
        var takes = CameraTakes.Moves(bases, m, 0, 380, apart);
        var close = takes.Where(k => k.Move is TakeMove.CloseInLeft or TakeMove.CloseInRight).ToList();
        Assert.NotEmpty(close);
        foreach (var k in close)
        {
            Assert.Equal(380, k.By);
            Assert.True(apart.Arena.Framed(k.At(0), new ShotSubject(from, 0.7f)), $"{k.Move}: the wolf out of frame setting off");
            Assert.True(apart.Arena.Framed(k.At(380), new ShotSubject(to, 0.7f)) && apart.Arena.Framed(k.At(380), new ShotSubject(hero, 0.7f)));
            // Rule 9: the aim and the distance arrive and hold; the turn runs on (rule 4).
            Assert.Equal(k.At(380).Aim, k.Running(500).Aim);
            Assert.Equal(k.At(380).Distance, k.Running(500).Distance, 3);
            Assert.NotEqual(k.Running(380).Yaw, k.Running(500).Yaw);
        }
        // A take that frames only where it stops pays for the wolf out of frame as it sets off and through the walk.
        var instants = CameraTakes.Instants(m, 0, 380, apart);
        var held = takes.Where(k => k.Move is TakeMove.OrbitLeft && !apart.Arena.Framed(k.At(0), new ShotSubject(from, 0.7f)))
            .Select(k => CameraTakes.Judge(k, m, instants, apart, false)).FirstOrDefault(j => j.Allowed);
        if (held is not null)
            Assert.True(Term(held.Terms, CameraScorer.WalkerUnseen) >= t.TakeSubjectUnseen, $"{Term(held.Terms, CameraScorer.WalkerUnseen)}");
        var best = CameraChain.Plan([m], 0, Pose(to, 90, 12, 8), CameraDice.For(1, 0), apart)!.Takes[0].Take;
        for (var tick = 0; tick <= 380; tick += 20)
            Assert.True(apart.Arena.Framed(best.At(tick), new ShotSubject(Place(wolf, tick)!.Value, 0.7f)), $"{best.Move}: the wolf out of frame at {tick}");

        // Under Start Early: no such candidate, the moment as it was.
        var early = FieldOf(false);
        var me = Assert.Single(CameraMoments.Of(tl, Place, t, [wolf, _a]));
        Assert.DoesNotContain(me.Subjects, s => s.SetsOff);
        Assert.DoesNotContain(CameraTakes.Moves(CameraTakes.BasePoses(me, 0, null, CameraDice.For(1, 0), early), me, 0, 380, early),
            k => k.Move is TakeMove.CloseInLeft or TakeMove.CloseInRight);
    }

    /// <summary>
    /// Rule 22 against rule 9 (195407 253, Wolf 7): the camera stands on Abrecan, the far end of a wolf's 9-unit walk at him. Drawn one
    /// after another, going out to the wolf and sliding back with it is following a body, not the picture coming back, so the
    /// against-into price isn't charged; each unit the aim carries back is (followed back). Where the slide isn't the walker's own (no
    /// walker given, as under Start Early) it costs <see cref="CameraTuning.ChainAgainstInto"/> as before.
    /// </summary>
    [Fact]
    public void DrawnOneAfterAnotherGoingOutToAWalkerAndBackWithItIsNotAgainstTheMove()
    {
        var t = Tuning with { TakeRandom = 0 };
        var wolf = new Combatant(9, Characters.Create(Characters.Alaron() with { Id = Entity(0x2109) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active | CombatantFlags.Hostile);
        var (from, to, hero) = (At(-20, 0), At(-11, 0), At(-9, 0));
        var walk = new ScheduledWalk(wolf, 0, 90, 470, from, to, 9, [from, to]);
        var action = new ScheduledAction(0, wolf, 90, 470, false, [walk], [], [], []);
        Vector3? Place(Combatant c, int tick) => c == wolf ? Vector3.Lerp(from, to, Math.Clamp((tick - 90) / 380f, 0, 1)) : c == _a ? hero : null;
        var tl = new BattleTimeline(1, 0, 0, [action], true, null, null);
        var apart = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t) { OneAfterAnother = true }, Place, [wolf, _a]);
        var m = Assert.Single(CameraMoments.Of(tl with { OneAfterAnother = true }, Place, t, [wolf, _a]));
        var present = Pose(hero, 90, 12, 8);

        // The transition alone: out from Abrecan to the wolf as it sets off, into a close-in whose aim then comes back with it.
        var close = CameraTakes.Moves(CameraTakes.BasePoses(m, 90, present, CameraDice.For(1, 0), apart), m, 90, 470, apart)
            .First(k => k.Move == TakeMove.CloseInLeft && apart.Arena.Framed(k.At(90), new ShotSubject(from, 0.7f)));
        (Vector3, Vector3, float)? Walker(int tick) => tick < 470 ? (Place(wolf, Math.Max(tick, 90))!.Value, (to - from) / 380 * 60, 0.7f) : null;
        var left = new ChainEnd(present, 0, null, []);
        var reached = new ChainEnd(close.Running(90), 90, close.Move, []);
        var followed = CameraChain.Transition(left, reached with { Walker = Walker }, t, into: close.Running);
        Assert.Equal(0, Term(followed.Terms, CameraChain.AgainstInto));
        Assert.InRange(Term(followed.Terms, CameraChain.FollowedBack), 1, 12);
        var early = CameraChain.Transition(left, reached, t, into: close.Running);
        Assert.Equal(t.ChainAgainstInto, Term(early.Terms, CameraChain.AgainstInto));
        Assert.Equal(0, Term(early.Terms, CameraChain.FollowedBack));

        // Planned: the camera goes out to the wolf and its aim comes back with it, the wolf in frame from its first step.
        var plan = CameraChain.Plan([m], 0, present, CameraDice.For(1, 0), apart)!;
        Assert.All(plan.Transitions, tr => Assert.Equal(0, Term(tr.Terms, CameraChain.AgainstInto)));
        var arrived = plan.Transitions[0].Arrive;
        var aim = Vector3.Distance(plan.At(arrived)!.Value.Aim, plan.At(470)!.Value.Aim);
        Assert.True(aim >= 4, $"{plan.Takes[0].Take.Move}: the aim travels {aim:F1} with the wolf from {arrived}");
        for (var tick = arrived; tick <= 470; tick += 20)
            Assert.True(apart.Arena.Framed(plan.At(tick)!.Value, new ShotSubject(Place(wolf, tick)!.Value, 0.7f)), $"the wolf out of frame at {tick}");
    }

    /// <summary>
    /// Rule 23 (195407 1958, Wolf 6): a wolf walks 8 units into a bite on Abrecan from 1.5 apart. Drawn one after another the walk has
    /// close-ins, from the two where they stand as it sets off to the pair at the bite; under Start Early, a close blow's walk has none.
    /// </summary>
    [Fact]
    public void DrawnOneAfterAnotherAWalkIntoACloseBlowHasACloseIn()
    {
        var t = Tuning with { TakeRandom = 0 };
        var wolf = new Combatant(9, Characters.Create(Characters.Alaron() with { Id = Entity(0x2109) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active | CombatantFlags.Hostile);
        var (from, to, hero) = (At(-9.5f, 0), At(-1.5f, 0), At(0, 0));
        var walk = new ScheduledWalk(wolf, 0, 0, 300, from, to, 8, [from, to]);
        var beat = new Beat(new DrawnAction(0, wolf, 0), _a, BeatKind.Damage, 340);
        var bite = new ScheduledResult(beat, 0, BeatKind.Damage, _a, wolf, 340, hero, to, 370, 370);
        var action = new ScheduledAction(0, wolf, 0, 370, false, [walk], [bite], [], []);
        Vector3? Place(Combatant c, int tick) => c == wolf ? Vector3.Lerp(from, to, Math.Clamp(tick / 300f, 0, 1)) : c == _a ? hero : null;
        var tl = new BattleTimeline(1, 0, 0, [action], true, null, null);
        foreach (var apart in new[] { true, false })
        {
            var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t) { OneAfterAnother = apart }, Place, [wolf, _a]);
            var m = Assert.Single(CameraMoments.Of(tl with { OneAfterAnother = apart }, Place, t, [wolf, _a]));
            var close = CameraTakes.Moves(CameraTakes.BasePoses(m, 0, null, CameraDice.For(1, 0), field), m, 0, m.End, field)
                .Where(k => k.Move is TakeMove.CloseInLeft or TakeMove.CloseInRight).ToList();
            if (!apart)
            {
                Assert.Empty(close);
                continue;
            }
            Assert.NotEmpty(close);
            foreach (var k in close)
            {
                Assert.Equal(300, k.By);
                Assert.True(field.Arena.Framed(k.At(0), new ShotSubject(from, 0.7f)), $"{k.Move}: the wolf out of frame setting off");
                Assert.True(field.Arena.Framed(k.At(340), new ShotSubject(to, 0.7f)) && field.Arena.Framed(k.At(340), new ShotSubject(hero, 0.7f)));
            }
        }
    }

    /// <summary>
    /// Rule 25 (204600 7329, Brenna's potion; 195247 9551 under Start Early): a potion drunk 2.2 s after the plan begins, by a body the
    /// camera stands behind, first in its plan. Under both turn settings the poses round toward her front are candidates and the face is
    /// priced over the turn, so the plan comes round toward her face in one move, no cut, seeing her as it lands.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APotionSeenFromBehindIsPlannedRoundTowardItsFaceUnderEitherTurnSetting(bool apart)
    {
        var at = At(0, 0);
        var beat = new Beat(new DrawnAction(0, _a, 0), _a, BeatKind.Effect, 132);
        var drink = new ScheduledResult(beat, 0, BeatKind.Effect, _a, _a, 132, at, at, 162, 162);
        var action = new ScheduledAction(0, _a, 0, 162, false, [], [drink], [], []);
        Vector3? Place(Combatant c, int tick) => c == _a ? at : null;
        var tl = new BattleTimeline(1, 0, 0, [action], true, null, null);
        // She faces +X; yaw -90° puts the eye on -X, behind her (CameraScorerTests' face test).
        var behind = Pose(at, -90, 12, 8);
        float Off(Shot? pose) => Vector2.Normalize(new Vector2(pose!.Value.Eye.X - at.X, pose.Value.Eye.Z - at.Z)) is var e
            ? MathF.Acos(Math.Clamp(e.X, -1, 1)) * 180 / MathF.PI : 0;
        CameraChainPlan PlanOf(CameraTuning tuning)
        {
            var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, tuning) { OneAfterAnother = apart }, Place, [_a],
                (c, _) => c == _a ? Vector2.UnitX : null);
            var m = Assert.Single(CameraMoments.Of(tl with { OneAfterAnother = apart }, Place, tuning, [_a]));
            return CameraChain.Plan([m], 0, behind, CameraDice.For(1, 0), field)!;
        }

        var plan = PlanOf(Tuning);
        Assert.DoesNotContain(plan.Transitions, x => x.Cut);
        // Round toward her front by the result, past what a first take's near window (15°) could give, seen as it lands.
        Assert.True(Off(plan.At(132)) < 180 - 2 * Tuning.TakeNear, $"{Off(plan.At(132)):F0}° off her front at the result");
        Assert.True(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, Tuning).Framed(plan.At(132)!.Value, new ShotSubject(at, 0.7f)));
        // One move: the bearing never turns back toward her back on the way.
        for (var tick = 6; tick <= 162; tick += 6)
            Assert.True(Off(plan.At(tick)) <= Off(plan.At(tick - 6)) + 0.5f, $"turned back at {tick}: {Off(plan.At(tick - 6)):F1} to {Off(plan.At(tick)):F1}");

        // With the face off, the first take stays within TakeNear of where the camera stands.
        var off = PlanOf(Tuning with { TakeFace = 0 });
        Assert.True(MathF.Abs(Shot.Wrap(off.Takes[0].Take.From.Yaw - behind.Yaw)) <= Tuning.TakeNear * Deg + 1e-3f);
        Assert.True(Off(off.At(132)) > Off(plan.At(132)));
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
        var bases = CameraTakes.BasePoses(joined, 0, null, CameraDice.For(1, 0), field, whole: true);
        var takes = CameraTakes.Moves(bases, joined, 0, 230, field);
        var instants = CameraTakes.Instants(joined, 0, 230, field);
        var best = takes.Select(x => (x, j: CameraTakes.Judge(x, joined, instants, field, true))).Where(x => x.j.Allowed).MinBy(x => x.j.Cost);
        Assert.NotNull(best.x);
        foreach (var s in joined.Strikes)
            Assert.Null(field.Arena.Sees(best.x.At(s.Tick), new ShotSubject(s.TargetAt!.Value, 0.7f), field.BodiesAt(s.Tick)));
    }

    private static ChainEnd End(Shot pose, int tick, TakeMove? move = null, params HeldBody[] held) => new(pose, tick, move, held);

    /// <summary>
    /// A plan's search (section 10) stops at the path, on another thread or this, and finishing on the tick it lands gives the chain made
    /// at once; one cancelled, before or during its search, stops and is never finished.
    /// </summary>
    [Fact]
    public void APlanSearchedApartFinishesAsOneMadeAtOnceAndACancelledOneNever()
    {
        var moments = new[] { Blow(_a, At(2, 0), _b, At(0, 0), 100, 0), Blow(_c, At(6, 4), _d, At(6, 2), 260, 140), Blow(_b, At(0, 0), _a, At(2, 0), 420, 300) };
        var present = Pose(At(1, 0), 30, 12, 8);
        var atOnce = CameraChain.Begin(moments, 0, present, CameraDice.For(1, 0), Field()).Finish(null);
        Assert.NotNull(atOnce);
        foreach (var worker in new[] { false, true })
        {
            var apart = CameraChain.Begin(moments, 0, present, CameraDice.For(1, 0), Field());
            if (worker)
            {
                var thread = new Thread(apart.Search) { IsBackground = true };
                thread.Start();
                Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "the worker's search never returned");
            }
            else
                apart.Search();
            Assert.True(apart.SearchOver && apart.Searched && !apart.Done && apart.Fault is null, $"searched {apart.Searched}, done {apart.Done}, {apart.Fault}");
            Assert.Null(apart.Result);
            var found = apart.Finish(null);
            Assert.NotNull(found);
            Assert.Equal(atOnce!.Cost, found!.Cost);
            Assert.Equal(atOnce.Takes.Select(x => (x.First, x.Last, x.Take.Move, x.Take.From)), found.Takes.Select(x => (x.First, x.Last, x.Take.Move, x.Take.From)));
        }
        // Cancelled before it begins, and while it runs on another thread: it stops at its next check, unsearched, and is never finished.
        var before = CameraChain.Begin(moments, 0, present, CameraDice.For(1, 0), Field());
        before.Cancel();
        before.Search();
        Assert.True(before.SearchOver && before.Cancelled && !before.Searched && before.Fault is null);
        Assert.Throws<InvalidOperationException>(() => before.Finish(null));
        // Tried until one is caught mid-search: a thread held up until the search is over catches nothing.
        var caught = false;
        for (var attempt = 0; attempt < 20 && !caught; attempt++)
        {
            var during = CameraChain.Begin(moments, 0, present, CameraDice.For(1, 0), Field());
            var running = new Thread(during.Search) { IsBackground = true };
            running.Start();
            Thread.Sleep(attempt);
            during.Cancel();
            Assert.True(running.Join(TimeSpan.FromSeconds(60)));
            Assert.True(during.SearchOver && during.Cancelled && during.Result is null);
            Assert.Throws<InvalidOperationException>(() => during.Finish(null));
            caught = !during.Searched;
        }
        Assert.True(caught, "no search of twenty was cancelled before it found its path");
    }

    [Fact]
    public void TheTransitionPricesItsTurnAndTravel()
    {
        var tr = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(Pose(At(2, 0), 30, 12, 9), 600), Tuning);
        Assert.False(tr.Cut);
        Assert.Equal(30, Term(tr.Terms, CameraChain.Turn), 2);
        Assert.Equal(2 * Tuning.ChainTravel, Term(tr.Terms, CameraChain.Travel), 2);
        Assert.Equal(0, Term(tr.Terms, CameraChain.ShortOfTime));
        Assert.Equal(30 * Tuning.ChainTurn + 2 * Tuning.ChainTravel, tr.Cost, 2);
        Assert.Equal((int)MathF.Ceiling(BeatShots.TurnTime(30 * Deg, Tuning) * 60), tr.Need);
        // It leaves as soon as it may: at once, or as the next take's span begins, less the time it needs.
        Assert.Equal(0, tr.Leave);
        var later = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(Pose(At(2, 0), 30, 12, 9), 600), Tuning, begins: 300);
        Assert.Equal(300 - later.Need, later.Leave);
        Assert.Equal(300, later.Arrive);
    }

    /// <summary>
    /// Rule 19: a watched move lands softly. The yaw's speed drawn tick by tick along a 30° turn from rest onto a take orbiting the same
    /// way at 4°/s: soft, it peaks early and spends most of its time slowing, its slowing tapering to nothing as the tail runs out under
    /// the take's move, in substance there by the tick due and within a hair at the strike; even (as before), it peaks at the middle
    /// and brakes hard to its last tick.
    /// </summary>
    [Fact]
    public void AWatchedMoveLandsSoftlyWhereThereIsTime()
    {
        var l = PathLimits.Default;
        var from = Pose(At(0, 0), 0, 12, 9);
        var orbit = 4 * Deg;
        Shot Take(int tick) => Pose(At(2, 0), 30 + 4 * (tick - 90) / 60f, 12, 9);
        var (ticks, due, strike, until) = (90, 90, 120, 400);
        var land = PathLanding.Of(Tuning, 0, due, strike, until);
        Assert.NotNull(land);
        var soft = CameraPath.Between(from, default, Take(90), new PoseAxes(Vector3.Zero, orbit, 0, 0), ticks, l, land: land);
        var even = CameraPath.Between(from, default, Take(90), new PoseAxes(Vector3.Zero, orbit, 0, 0), ticks, l);
        Assert.True(soft.Fits && even.Fits);
        Assert.True(soft.EaseTicks > 20, $"the tail runs {soft.EaseTicks} ticks past the arrival");
        // The yaw relative to the take's own move: the lag behind it, its speed and its slowing.
        float Yaw(CameraPath p, int k) => p.At(k, Take(k)).Yaw;
        float[] Lag(CameraPath p, int n) => [.. Enumerable.Range(0, n).Select(k => Take(k).Yaw - Yaw(p, k))];
        var (s, e) = (Lag(soft, ticks + soft.EaseTicks + 2), Lag(even, ticks + 2));
        int Peak(float[] lag) => Enumerable.Range(1, lag.Length - 2).MaxBy(k => lag[k - 1] - lag[k]);
        float Brake(float[] lag, int k) => (lag[k - 1] - lag[k]) - (lag[k] - lag[k + 1]);
        var (sPeak, ePeak) = (Peak(s), Peak(e));
        Assert.InRange(sPeak / (float)(s.Length - 2), 0.15f, 0.35f);
        Assert.InRange(ePeak / (float)ticks, 0.45f, 0.55f);
        // Slowing: the even path's last tick brakes near its hardest; the soft one's tail has all but stopped braking.
        var sMost = Enumerable.Range(sPeak + 1, s.Length - sPeak - 3).Max(k => Brake(s, k));
        var eMost = Enumerable.Range(ePeak + 1, ticks - ePeak - 2).Max(k => Brake(e, k));
        Assert.True(Brake(e, ticks - 1) > 0.7f * eMost, "the even glide brakes to its last tick");
        Assert.True(Brake(s, s.Length - 3) < 0.1f * sMost, $"the tail's slowing tapers: {Brake(s, s.Length - 3)} against {sMost}");
        // Never past where it's headed, and the lag (what's left) never grows once it closes.
        Assert.All(s, x => Assert.True(x >= -1e-4f, $"passed the take by {x / Deg}°"));
        for (var k = sPeak; k < s.Length - 1; k++)
            Assert.True(s[k + 1] <= s[k] + 1e-5f);
        // In substance there by the tick due, a hair at the strike, within the limits.
        Assert.True(s[due] <= Tuning.FloatShare * 30 * Deg + 1e-4f, $"{s[due] / Deg}° left at due");
        Assert.True(s[strike] <= Tuning.FloatStrikeTurn * Deg + 1e-4f, $"{s[strike] / Deg}° left at the strike");
        for (var k = 1; k < s.Length - 2; k++)
            Assert.True(MathF.Abs(Brake(s, k)) * 3600 <= l.Turn * 1.02f, $"tick {k}: {MathF.Abs(Brake(s, k)) * 3600 / Deg}°/s²");
    }

    [Fact]
    public void AStrikeSoonAfterLeavesNoTailToSee()
    {
        // Due as it arrives and the strike 30 ticks on, as tape 180223's praised move at 5653: what's left at the strike is a hair.
        var l = PathLimits.Default;
        var from = Pose(At(0, 0), 0, 12, 9);
        var to = Pose(At(9.7f, 0), 29.7f, 12, 9);
        var land = PathLanding.Of(Tuning, 0, 85, 115, 400);
        var p = CameraPath.Between(from, default, to, new PoseAxes(Vector3.Zero, 3 * Deg, 0, 0), 85, l, land: land);
        Assert.True(p.Fits);
        Shot Take(int k) => to with { Yaw = to.Yaw + 3 * Deg * (k - 85) / 60f };
        var at = p.At(115, Take(115));
        Assert.True(MathF.Abs(Shot.Wrap(Take(115).Yaw - at.Yaw)) <= Tuning.FloatStrikeTurn * Deg + 1e-4f);
        Assert.True(Vector3.Distance(Take(115).Aim, at.Aim) <= Tuning.FloatStrikeAim + 1e-4f);
        // And at the tick due it's within a tenth of the change.
        var due = p.At(85, Take(85));
        Assert.True(Vector3.Distance(to.Aim, due.Aim) <= 0.1f * 9.7f + 1e-3f);
    }

    [Fact]
    public void WhereItWouldWaitTheCameraLeavesSoonerAndNeedsNoMore()
    {
        Shot Left(int _) => Pose(At(0, 0), 0, 12, 9);
        Shot Into(int _) => Pose(At(2, 0), 30, 12, 9);
        var reached = End(Into(0), 600);
        var soft = CameraChain.Transition(End(Left(0), 0), reached, Tuning, Left, Into, begins: 300, until: 650);
        // With no take's move to land under, the even glide.
        var even = CameraChain.Transition(End(Left(0), 0), reached, Tuning, Left, null, begins: 300, until: 650);
        Assert.Equal(even.Need, soft.Need);
        Assert.Equal(even.Cost, soft.Cost, 3);
        Assert.Equal(even.Arrive, soft.Arrive);
        Assert.Equal((int)(even.Need * Tuning.FloatEarly), soft.Early);
        Assert.Equal(even.Leave - soft.Early, soft.Leave);
        Assert.Null(even.Land);
        Assert.Equal((600, 630, 650), soft.Land);
    }

    [Fact]
    public void ATransitionThatCantBeMadeInTimeLeavesAtOnceAndIsShortAsBefore()
    {
        var need = (int)MathF.Ceiling(BeatShots.TurnTime(120 * Deg, Tuning) * 60);
        var to = Pose(At(0, 0), 120, 12, 9);
        var tr = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0), End(to, need - 30), Tuning, _ => Pose(At(0, 0), 0, 12, 9), _ => to, -100);
        Assert.Equal(0, tr.Leave);
        Assert.False(tr.Cut);
        Assert.Equal(30, tr.Short);
        Assert.Equal(0.5f * Tuning.ChainShort, Term(tr.Terms, CameraChain.ShortOfTime), 2);
    }

    [Fact]
    public void WithTheFirstStrikeFarOffTheCameraSetsOffAtOnce()
    {
        var t = Tuning with { TakeRandom = 0 };
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 900, 0);
        var start = Pose(At(1, 0), 70, 12, 9);
        var plan = CameraChain.Plan([one], 0, start, CameraDice.For(1, 0), Field(t))!;
        var tr = plan.Transitions[0];
        Assert.False(tr.Cut);
        Assert.Equal(0, tr.Leave);
        Assert.NotEqual(start, plan.At(2));
        // In the take's own pose, riding its move, long before the old leaving tick (its due less the time needed).
        var oldLeave = plan.Takes[0].Due - tr.Need;
        Assert.True(tr.Arrive < oldLeave - 300, $"arrives {tr.Arrive}, the old leaving {oldLeave}");
        var landed = tr.Arrive + plan.Path(0).EaseTicks + 10;
        Assert.Equal(plan.Takes[0].Take.Running(landed), plan.At(landed));
    }

    [Fact]
    public void APlanMadeInsideAnApproachsWindowIsNotShortForTheWalk()
    {
        var t = Tuning with { TakeRandom = 0 };
        var walk = new ScheduledWalk(_a, 0, 0, 600, At(-20, 0), At(-1, 0), 19, [At(-20, 0), At(-1, 0)]);
        var blow = Blow(_a, At(-1, 0), _b, At(0, 0), 700, 0) with { Approach = [walk] };
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t),
            (c, tick) => c == _a ? Vector3.Lerp(At(-20, 0), At(-1, 0), Math.Clamp(tick / 600f, 0, 1)) : c == _b ? At(0, 0) : null, [_a, _b]);
        var plan = CameraChain.Plan([blow], 500, Pose(At(-3, 0), 120, 12, 9), CameraDice.For(1, 0), field)!;
        Assert.Equal(700 - t.ChainLead, plan.Takes[0].Due);
        Assert.Equal(0, plan.Transitions[0].Short);
        // Just before the window, with a turn too far to make by its start: the strike's due stands, and it isn't short.
        var before = CameraChain.Plan([blow], 470, Pose(At(-3, 0), 300, 12, 9), CameraDice.For(1, 0), field)!;
        Assert.Equal(0, before.Transitions[0].Short);
    }

    [Fact]
    public void FromTheStartPoseTheCameraLeavesAtOnceEvenBeforeTheFirstTakesSpan()
    {
        var t = Tuning with { TakeRandom = 0 };
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 900, 400);
        var start = Pose(At(1, 0), 70, 12, 9);
        var plan = CameraChain.Plan([one], 0, start, CameraDice.For(1, 0), Field(t))!;
        var tr = plan.Transitions[0];
        Assert.True(plan.Takes[0].Take.Start >= 400);
        Assert.Equal(0, tr.Leave);
        Assert.True(tr.Arrive < 200, $"arrives {tr.Arrive}");
        // In the take's own pose once a soft landing's tail (rule 19) has run out under its move.
        var x = tr.Arrive + plan.Path(0).EaseTicks + 5;
        Assert.Equal(plan.Takes[0].Take.Running(x), plan.At(x));
        Assert.NotEqual(plan.At(x), plan.At(x + 1));
    }

    [Fact]
    public void ATakeReachedLateIsNotLeftBeforeItsReached()
    {
        var t = Tuning with { TakeRandom = 0, ChainGroupMost = 1 };
        // A short hold: the first take may be left at 45, and is due by 10.
        var blow = Blow(_a, At(2, 0), _b, At(0, 0), 40, 0);
        var one = blow with { Strikes = [blow.Strikes[0] with { HoldEnd = 45 }] };
        var two = Blow(_c, At(14, 2), _d, At(14, 0), 400, 20);
        var late = 0;
        for (var yaw = 0; yaw < 360; yaw += 15)
        {
            var plan = CameraChain.Plan([one, two], 0, Pose(At(1, 0), yaw, 12, 9), CameraDice.For(1, 0), Field(t))!;
            if (plan.Takes.Count < 2)
                continue;
            if (!plan.Transitions[0].Cut && plan.Transitions[0].Arrive > plan.Takes[0].Ready)
                late++;
            Assert.True(plan.Transitions[1].Leave >= plan.Transitions[0].Arrive, $"yaw {yaw}: leaves {plan.Transitions[1].Leave}, the one before arrived {plan.Transitions[0].Arrive}");
        }
        Assert.True(late > 0, "no start pose had the first take reached after its Ready");
    }

    [Fact]
    public void ATakeIsLeftAtItsLastHoldsEndWhenTheNextHasBegun()
    {
        var t = Tuning with { TakeRandom = 0, ChainGroupMost = 1 };
        var one = Blow(_a, At(2, 0), _b, At(0, 0), 100, 0);
        var two = Blow(_c, At(14, 2), _d, At(14, 0), 700, 50);
        var plan = CameraChain.Plan([one, two], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(1, 0), Field(t))!;
        Assert.Equal(2, plan.Takes.Count);
        Assert.Equal(plan.Takes[0].Ready, plan.Transitions[1].Leave);
        // Where the next hasn't begun, it's left so as to arrive as the next's span begins.
        var (a, b) = Apart(700);
        var later = CameraChain.Plan([a, b], 0, Pose(At(1, 0), 0, 12, 9), CameraDice.For(1, 0), Field(t))!;
        Assert.Equal(later.Takes[1].Take.Start, later.Transitions[1].Arrive);
    }

    [Fact]
    public void DrawnOneAfterAnotherATakeIsDueAsItsActionBeginsAndLeftAsUnderStartEarly()
    {
        var t = Tuning with { TakeRandom = 0, ChainGroupMost = 1 };
        // The second blow's action begins drawing at 640 and strikes at 700; the first's hold ends at 130.
        var (one, two) = Apart(700);
        var present = Pose(At(1, 0), 0, 12, 9);
        var early = CameraChain.Plan([one, two], 0, present, CameraDice.For(1, 0), Field(t))!;
        var field = Field(t);
        var after = CameraChain.Plan([one, two], 0, present, CameraDice.For(1, 0),
            field with { Arena = new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t) { OneAfterAnother = true } })!;
        Assert.Equal(2, early.Takes.Count);
        Assert.Equal(2, after.Takes.Count);
        // Start Early: due ChainLead before the strike. One after another: due as the action begins drawing (rule 22).
        Assert.Equal(700 - t.ChainLead, early.Takes[1].Due);
        Assert.Equal(640, after.Takes[1].Due);
        // Under both, the take before is held past its hold's end and left so as to arrive as the next span begins: nothing goes on
        // early to wait at the next action.
        foreach (var plan in new[] { early, after })
        {
            var tr = plan.Transitions[1];
            Assert.Equal(plan.Takes[1].Take.Start, tr.Arrive);
            Assert.True(tr.Leave > plan.Takes[0].Ready, $"leaves {tr.Leave}, ready {plan.Takes[0].Ready}");
        }
        Assert.True(after.Transitions[1].Arrive <= 640);
    }

    [Fact]
    public void ATakeWithAnApproachIsReachedBeforeTheWalksLastTwoSeconds()
    {
        var t = Tuning with { TakeRandom = 0 };
        var walk = new ScheduledWalk(_a, 0, 0, 600, At(-20, 0), At(-1, 0), 19, [At(-20, 0), At(-1, 0)]);
        var blow = Blow(_a, At(-1, 0), _b, At(0, 0), 700, 0) with { Approach = [walk] };
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t),
            (c, tick) => c == _a ? Vector3.Lerp(At(-20, 0), At(-1, 0), Math.Clamp(tick / 600f, 0, 1)) : c == _b ? At(0, 0) : null, [_a, _b]);
        var plan = CameraChain.Plan([blow], 0, Pose(At(-10, 0), 120, 12, 9), CameraDice.For(1, 0), field)!;
        Assert.Equal(600 - t.TakeWalkWindow, plan.Takes[0].Due);
        Assert.False(plan.Transitions[0].Cut);
        Assert.True(plan.Transitions[0].Arrive <= 600 - t.TakeWalkWindow, $"arrives {plan.Transitions[0].Arrive}");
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
    public void ACutLandsAfterTheOutcomeHoldItLeavesUnlessTheStrikeItsForFallsInsideIt()
    {
        // Left on the last tick of an outcome hold (bandits and boss, 1763: Rheda's hold, Alaron struck at 1764), a cut's first frame is
        // the new shot's, so it lands the tick after; a move leaving then still draws the take left. A strike inside the hold wins (rule 3).
        var left = End(Pose(At(0, 0), 0, 12, 9), 1763) with { Holds = 1763 };
        CameraTransition Into(int strike, ChainEnd from) =>
            CameraChain.Transition(from, End(Pose(At(30, 0), 160, 12, 9), strike - Tuning.ChainLead) with { Strike = strike }, Tuning);
        var cut = Into(1764, left);
        Assert.True(cut.Cut);
        Assert.Equal(1764, cut.Leave);
        Assert.Equal(1764, cut.Arrive);
        Assert.Equal(1763, Into(1763, left).Leave);
        Assert.Equal(1763, Into(1764, left with { Holds = null }).Leave);
    }

    [Fact]
    public void ACutIsPricedByWhatItLandsOn()
    {
        // Rule 7 (slice 14): a cut to a wider shot holding the aim it left is cheaper than one to a like angle, and one landing on what
        // reads as the turn's opening (a party member centred at about its distance and height) is dearest, wider or not.
        var t = Tuning with { ChainCutWider = 0.5f, ChainCutOpening = 400, ChainOpeningPitch = 18 };
        var need = (int)MathF.Ceiling(BeatShots.TurnTime(120 * Deg, t) * 60);
        var hero = new Combatant(7, Characters.Create(Characters.Alaron() with { Id = Entity(0x2107) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active) { Party = true };
        HeldBody[] foe = [new(_b, At(0, 0), 0.7f)], mine = [new(hero, At(0, 0), 0.7f)];
        var from = End(Pose(At(0, 0), 0, 12, 8), 0);
        float Cut(Shot to, HeldBody[] held, CameraTuning tuning)
        {
            var x = CameraChain.Transition(from, End(to, need - 61, null, held), tuning);
            Assert.True(x.Cut);
            return Term(x.Terms, CameraChain.Cut);
        }
        var wider = Pose(At(0, 0), 120, 12, 12);
        var like = Pose(At(0, 0), 120, 12, 8);
        var widerOff = wider with { Aim = wider.Aim - 40 * wider.Back };
        Assert.Equal(t.ChainCut * 0.5f, Cut(wider, foe, t), 2);
        Assert.Equal(t.ChainCut, Cut(like, foe, t), 2);
        // Wider but no longer holding what was shown is a like angle's price.
        Assert.Equal(t.ChainCut, Cut(widerOff, foe, t), 2);
        Assert.True(CameraChain.ReadsAsOpening(Pose(At(0, 0), 120, 12, 10), mine, t));
        Assert.Equal(t.ChainCut + 400, Cut(Pose(At(0, 0), 120, 12, 10), mine, t), 2);
        Assert.False(CameraChain.ReadsAsOpening(Pose(At(0, 0), 120, 12, 20), mine, t));
        Assert.False(CameraChain.ReadsAsOpening(Pose(At(0, 0), 120, 12, 10), foe, t));
        // The baseline prices every cut as before.
        var b = Tuning with { ChainCutWider = 1, ChainCutOpening = 0 };
        foreach (var (to, held) in new[] { (wider, foe), (like, foe), (widerOff, foe), (Pose(At(0, 0), 120, 12, 10), mine) })
            Assert.Equal(b.ChainCut, Cut(to, held, b), 2);
    }

    [Fact]
    public void ACutForAPartyMembersStrikeDoesNotLandOnWhatReadsAsTheOpening()
    {
        // No time to turn: the chain cuts into the first take. With the opening priced out, it doesn't land centred on the party member
        // struck at the opening's distance and height.
        var hero = new Combatant(7, Characters.Create(Characters.Alaron() with { Id = Entity(0x2107) }),
            new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1), new Body(Vector3.Zero, 0.7f), CombatantFlags.Active) { Party = true };
        // The band at 10°: at 18° every candidate this one-blow scene makes near the struck reads as the opening, so the chain pays for one (priced out, never refused).
        var t = Tuning with { ChainCutWider = 0.5f, ChainCutOpening = 400, ChainOpeningPitch = 10 };
        var blow = Blow(_b, At(-1.5f, 0), hero, At(0, 0), 20, 0);
        var field = new CameraField(new CameraArena(Worlds.Ground(-50, 50).Lens(), Bounds, t), (c, _) => _places.TryGetValue(c, out var p) ? p : null, [_b, hero]);
        var plan = CameraChain.Plan([blow], 0, Pose(At(35, 35), 180, 12, 8), CameraDice.For(1, 0), field)!;
        Assert.True(plan.Transitions[0].Cut);
        var landed = plan.Takes[0].Take.Running(plan.Transitions[0].Leave);
        Assert.False(CameraChain.ReadsAsOpening(landed, [new(hero, At(0, 0), 0.7f)], t), $"landed {landed}");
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

    [Fact]
    public void ATurnAgainstTheMovesEitherSideCosts()
    {
        // A pan of 30° the yaw rising (left), into a take turning right, from one turning right: both terms.
        var against = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0, TakeMove.OrbitRight), End(Pose(At(0, 0), 30, 12, 9), 600, TakeMove.PushInRight), Tuning);
        Assert.Equal(Tuning.ChainAgainstInto, Term(against.Terms, CameraChain.AgainstInto));
        Assert.Equal(Tuning.ChainAgainstFrom, Term(against.Terms, CameraChain.AgainstFrom));
        // The same pan with both moves turning left: neither.
        var with = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0, TakeMove.OrbitLeft), End(Pose(At(0, 0), 30, 12, 9), 600, TakeMove.PushInLeft), Tuning);
        Assert.Equal(0, Term(with.Terms, CameraChain.AgainstInto) + Term(with.Terms, CameraChain.AgainstFrom));
        // Hardly a turn between: the move arrived into reversing the one left.
        var flip = CameraChain.Transition(End(Pose(At(0, 0), 0, 12, 9), 0, TakeMove.OrbitLeft), End(Pose(At(0, 0), 1, 12, 9), 600, TakeMove.PullOutRight), Tuning);
        Assert.Equal(Tuning.ChainAgainstInto, Term(flip.Terms, CameraChain.AgainstInto));
        Assert.Equal(0, Term(flip.Terms, CameraChain.AgainstFrom));
    }

    /// <summary>
    /// Rule 10: the way the camera slid in the player's own turn (the follow camera, the hold slowing onto rest after it) isn't a move
    /// the player watched, so a plan's start doesn't remember it, and a take across it costs no more than from rest. Remembered (as on
    /// Nov 29), the same take was priced as turning back (tape 180223's 5403: every take aimed at Alaron paid 200).
    /// </summary>
    [Fact]
    public void ASlideInThePlayersTurnIsNotRememberedByAPlansStart()
    {
        var t = Tuning;
        var driver = new CameraDriver();
        var motion = new CappedMotion(Pose(At(0, 0), 0, 12, 9), t.Caps);
        // The follow camera slides the aim along +x for half a second, no sequence begun.
        for (var k = 0; k <= 30; k++)
        {
            motion.Take(Pose(At(k * 0.05f, 0), 0, 12, 9), new Vector3(3, 0, 0), 0, 0, 0);
            driver.Saw(motion, k);
        }
        var memory = driver.StartMemory(31);
        var from = new ChainEnd(motion.Current, 40, null, []) { Last = memory };
        // A take back across the slide: the aim to -x and along z, 109° to the way it slid.
        var tr = CameraChain.Transition(from, End(Pose(At(-1.5f, 4.5f), 0, 12, 9), 600), t);
        Assert.Null(memory);
        Assert.Equal(0, Term(tr.Terms, CameraChain.AgainstInto));
    }

    [Theory]
    [InlineData(90, 5, 0.3f)]
    [InlineData(30, 4, 0)]
    [InlineData(12, -6, 0.2f)]
    [InlineData(140, 0, 0)]
    public void ThePathKeepsTheWatchsLimitsAndArrivesOnce(float turn, float takeDeg, float slide)
    {
        // A transition from rest into a take turning takeDeg a second (and its aim sliding), over the time its turn needs at the
        // watch's limits: the yaw's speed and acceleration within them, never past where it's headed, and into the take's own move where
        // it goes on the way the pan came; where it doesn't, at rest and the move eased off from there.
        const float Deg = MathF.PI / 180;
        var l = PathLimits.Of(Tuning);
        var need = (int)MathF.Ceiling(BeatShots.TurnTime(turn * Deg, Tuning) * 60) + 1;
        need = Math.Max(need, Tuning.Flight(slide * 3));
        var from = Pose(At(0, 0), 0, 12, 9);
        var to = Pose(At(slide * 3, 0), turn, 12, 9);
        var v1 = new PoseAxes(new System.Numerics.Vector3(slide, 0, 0), takeDeg * Deg, 0, 0);
        var path = CameraPath.Between(from, default, to, v1, need, l);
        Assert.True(path.Fits);
        Shot Into(int k) => new(to.Aim + v1.Aim * ((k - need) / 60f), to.Yaw + v1.Yaw * (k - need) / 60f, to.Pitch, to.Distance);
        var (was, speed) = (from, 0f);
        var (most, accel, back) = (0f, 0f, 0f);
        for (var k = 1; k <= need + 30; k++)
        {
            var at = path.At(k, Into(k));
            var v = Shot.Wrap(at.Yaw - was.Yaw) * 60;
            most = MathF.Max(most, MathF.Abs(v));
            accel = MathF.Max(accel, MathF.Abs(v - speed) * 60);
            if (k <= need && v < 0)
                back = MathF.Max(back, -v);
            (was, speed) = (at, v);
        }
        Assert.True(most <= l.TurnSpeed * 1.01f, $"yaw speed {most / Deg}°/s");
        Assert.True(accel <= l.Turn * 1.05f, $"yaw acceleration {accel / Deg}°/s²");
        Assert.True(back == 0, $"turned back {back / Deg}°/s on the way");
        Assert.Equal(to.Yaw, path.At(need, Into(need)).Yaw, takeDeg < 0 ? 0.01f : 1e-3f);
        // Arrived, it's on the take's own pose once any ease off is done.
        var late = need + path.EaseTicks;
        Assert.Equal(Into(late).Yaw, path.At(late, Into(late)).Yaw, 1e-3f);
        Assert.Equal(Into(late).Aim.X, path.At(late, Into(late)).Aim.X, 1e-3f);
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
        var alone = CameraChain.Plan([one], 0, present, CameraDice.For(1, 0), field)!.Takes[0];
        var plan = CameraChain.Plan([one, two], 0, present, CameraDice.For(1, 0), field)!;
        Assert.Equal(2, plan.Takes.Count);
        Assert.NotEqual(alone.Take, plan.Takes[0].Take);
        Assert.True(plan.Takes[0].Judgement.Cost > alone.Judgement.Cost, $"chain's first {plan.Takes[0].Judgement.Cost}, alone {alone.Judgement.Cost}");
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

    [Theory]
    // Bandits split's 13441: 0.1° into an orbit at 4.2°/s the same way, too little room to reach its speed from rest; and the move the
    // other way, none, a larger turn, and a fast one.
    [InlineData(0.1f, 4.17f)]
    [InlineData(0.1f, -4.17f)]
    [InlineData(0f, -4.17f)]
    [InlineData(2f, -10f)]
    [InlineData(0.1f, -20f)]
    public void AGlideHandsOntoATakesMoveWithinTheLimitsAndNeverStandsFirst(float turn, float rate)
    {
        // Drawn a tick at a time, from rest over 90 ticks into the take's own turn and 30 ticks on, landing softly by its strike.
        var t = new CameraTuning();
        var l = PathLimits.Of(t);
        const float Deg = MathF.PI / 180;
        var land = PathLanding.Of(t, 0, 60, 90, 149);
        var g = Glide.Make(0, 0, turn * Deg, rate * Deg, 1.5f, l.Turn, l.TurnSpeed, true, false, land, land?.StrikeTurn ?? 0);
        float At(int k) => k <= 90 ? g.At(k / 60f) : turn * Deg + rate * Deg * (k - 90) / 60f + g.After((k - 90) / 60f);
        var still = 0;
        for (var k = 2; k < 120; k++)
        {
            var (v1, v2) = ((At(k - 1) - At(k - 2)) * 60, (At(k) - At(k - 1)) * 60);
            Assert.True(MathF.Abs(v2 - v1) * 60 <= l.Turn * 1.05f, $"tick {k}: {MathF.Abs(v2 - v1) * 60 / Deg:F0}°/s² past {l.Turn / Deg:F0}");
            if (MathF.Abs(v2) < 1e-5f)
                still++;
        }
        Assert.Equal(0, still);
    }
}
