using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Arcs and moments from hand-made timelines (docs/systems/battle-camera.md, section 6).</summary>
public sealed class CameraMomentTests
{
    private static readonly CameraTuning Tuning = CameraTuning.Default;

    private static Combatant Body(int slot)
    {
        var entity = Characters.Alaron() with { Id = Entity(0x2000 + slot) };
        var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1);
        return new Combatant(slot, Characters.Create(entity), look, new Body(Vector3.Zero, 0.7f), CombatantFlags.Active);
    }

    private readonly Combatant _a = Body(0), _b = Body(1), _c = Body(2), _d = Body(3), _e = Body(4);

    private static Vector3 At(float x, float z) => new(x, 0, z);

    private static ScheduledResult Hit(Combatant source, Vector3 from, Combatant target, Vector3 at, int strike, int index = 0)
    {
        var beat = new Beat(new DrawnAction(index, source, 0), target, BeatKind.Damage, strike);
        return new ScheduledResult(beat, 0, BeatKind.Damage, target, source, strike, at, from, strike + 30, strike + 30);
    }

    private static ScheduledWalk Walk(Combatant body, Vector3 from, Vector3 to, int start, int end) =>
        new(body, 0, start, end, from, to, Vector3.Distance(from, to), [from, to]);

    private static ScheduledAction Action(int index, Combatant body, int start, ScheduledResult[]? results = null, ScheduledWalk[]? walks = null,
        bool flies = false) =>
        new(index, body, start, start + 200, false, walks ?? [], results ?? [], flies ? [new ScheduledFlight(new object(), start + 10, start + 40, [])] : [], []);

    private static BattleTimeline Timeline(int? opens, params ScheduledAction[] actions) => new(1, 0, 0, actions, true, null, opens);

    private static ScheduledResult Self(Combatant body, Vector3 at, int strike)
    {
        var beat = new Beat(new DrawnAction(0, body, 0), body, BeatKind.Effect, strike);
        return new ScheduledResult(beat, 0, BeatKind.Effect, body, body, strike, at, at, strike + 30, strike + 30);
    }

    private static Vector3? Nowhere(Combatant body, int tick) => null;

    [Fact]
    public void AStrikeWithinReachAndNoWalkIsClose()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]));
        var m = Assert.Single(CameraMoments.Of(tl, Nowhere, Tuning));
        Assert.Equal(CameraShape.Close, m.Shape);
        var s = Assert.Single(m.Subjects);
        Assert.Equal(50, s.Tick);
        Assert.Equal(1f, s.Bodies.Single(b => b.Body == _b).Weight);
        Assert.Equal(0.5f, s.Bodies.Single(b => b.Body == _a).Weight);
    }

    [Fact]
    public void AWalkEndingInAStrikeIsOneApproachMoment()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Hit(_a, At(9, 0), _b, At(10, 0), 80)], [Walk(_a, At(0, 0), At(9, 0), 5, 60)]));
        var m = Assert.Single(CameraMoments.Of(tl, (b, t) => b == _a ? At(9, 0) : null, Tuning));
        Assert.Equal(CameraShape.Approach | CameraShape.Close, m.Shape);
        Assert.Single(m.Strikes);
        Assert.Single(m.Approach);
        Assert.Equal(0, m.Start);
    }

    [Fact]
    public void AStrikeFromAfarWithAFlightIsFar()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(15, 0), 60)], flies: true));
        Assert.Equal(CameraShape.Far, Assert.Single(CameraMoments.Of(tl, Nowhere, Tuning)).Shape);
    }

    [Fact]
    public void SeveralResultsOnOneTickAreMany()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(15, 0), 60), Hit(_a, At(0, 0), _c, At(15, 2), 60)], flies: true));
        var m = Assert.Single(CameraMoments.Of(tl, Nowhere, Tuning));
        Assert.Equal(CameraShape.Many | CameraShape.Far, m.Shape);
        Assert.Equal(2, m.Strikes.Count);
    }

    [Fact]
    public void TwoArcsAtOnePlaceOverlappingAreOneMomentAndFollowingTwo()
    {
        // Two wolves on one body, the second striking before the first's hold ends.
        var near = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]),
            Action(1, _c, 0, [Hit(_c, At(4, 0), _b, At(2, 0), 52, 1)]));
        var m = Assert.Single(CameraMoments.Of(near, Nowhere, Tuning));
        Assert.Equal(2, m.Arcs.Count);
        // A second apart, one after the other: two moments, which the chain may cover with one take.
        var follow = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]),
            Action(1, _c, 60, [Hit(_c, At(4, 0), _b, At(2, 0), 120, 1)]));
        Assert.Equal(2, CameraMoments.Of(follow, Nowhere, Tuning).Count);
        // Overlapping, the second across the field.
        var apart = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]),
            Action(1, _c, 0, [Hit(_c, At(30, 0), _d, At(32, 0), 52, 1)]));
        Assert.Equal(2, CameraMoments.Of(apart, Nowhere, Tuning).Count);
        // At one place, but long after.
        var later = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]),
            Action(1, _c, 400, [Hit(_c, At(4, 0), _b, At(2, 0), 460, 1)]));
        Assert.Equal(2, CameraMoments.Of(later, Nowhere, Tuning).Count);
    }

    [Fact]
    public void AReservesWalkMakesAMomentOnlyWhereNoneOverlapsIt()
    {
        var strike = Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]);
        var overlapped = Action(1, _e, 10, walks: [Walk(_e, At(40, 0), At(30, 0), 20, 70)]);
        var m = Assert.Single(CameraMoments.Of(Timeline(null, strike, overlapped), Nowhere, Tuning));
        Assert.Single(m.Arcs);
        var alone = Action(1, _e, 300, walks: [Walk(_e, At(40, 0), At(30, 0), 300, 360)]);
        var both = CameraMoments.Of(Timeline(null, strike, alone), Nowhere, Tuning);
        Assert.Equal(2, both.Count);
        Assert.Equal(CameraShape.Approach, both[1].Shape);
        Assert.Empty(both[1].Strikes);
        Assert.Equal(_e, Assert.Single(Assert.Single(both[1].Subjects).Bodies).Body);
    }

    [Fact]
    public void TheLullCoversTheGapToTheTurnWithTheLastMomentsTargets()
    {
        var tl = Timeline(200, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]));
        var moments = CameraMoments.Of(tl, (b, t) => b == _a ? At(0, 0) : b == _b ? At(2, 0) : null, Tuning);
        Assert.Equal(2, moments.Count);
        var lull = moments[1];
        Assert.True(lull.Lull);
        Assert.Equal((81, 200), (lull.Start, lull.End));
        Assert.Empty(lull.Strikes);
        // Only whom the last moment was about, its target at weight 1: not its source at 0.5.
        var held = Assert.Single(Assert.Single(lull.Subjects).Bodies);
        Assert.Equal((_b, 1f), (held.Body, held.Weight));
        // None where the last moment runs past the turn's opening.
        Assert.Single(CameraMoments.Of(Timeline(60, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)])), Nowhere, Tuning));
    }

    [Fact]
    public void DrawnOneAfterAnotherTheWaitMakesNoTakeOfItsOwnButANothingButWaitStillDoes()
    {
        // Section 2's reading of the wait: drawn one after another (the original turns), the last moment's take covers the wait; under Start Early the lull is made.
        var action = Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)]);
        Vector3? Place(Combatant b, int t) => b == _a ? At(0, 0) : b == _b ? At(2, 0) : null;
        var overlapping = CameraMoments.Of(Timeline(200, action), Place, Tuning);
        Assert.Equal(2, overlapping.Count);
        Assert.True(overlapping[1].Lull);
        var drawnInTurn = CameraMoments.Of(Timeline(200, action) with { OneAfterAnother = true }, Place, Tuning);
        Assert.False(Assert.Single(drawnInTurn).Lull);
        Assert.Equal(80, drawnInTurn[0].End);
        // A sequence with nothing in it but the wait still has its lull, so its slow move (rule 4).
        var nothing = CameraMoments.Of(new BattleTimeline(1, 100, 100, [], true, null, 200, OneAfterAnother: true), Place, Tuning);
        Assert.True(Assert.Single(nothing).Lull);
    }

    [Fact]
    public void AStrikeBetweenCloseAndFarIsMidAndAWalkSitsBesideTheClass()
    {
        var mid = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(8, 0), 50)]));
        var arc = Assert.Single(CameraMoments.Of(mid, Nowhere, Tuning)).Arcs.Single();
        Assert.Equal(CameraShape.Mid, arc.Shape);
        Assert.Equal(8f, arc.Reach, 3);
        // The bandit who walks, then hits from 10.9.
        var walked = Timeline(null, Action(0, _a, 0, [Hit(_a, At(5, 0), _b, At(15.9f, 0), 80)], [Walk(_a, At(0, 0), At(5, 0), 5, 60)]));
        Assert.Equal(CameraShape.Approach | CameraShape.Mid, Assert.Single(CameraMoments.Of(walked, Nowhere, Tuning)).Shape);
        // Far needs nothing flying.
        var far = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(15, 0), 50)]));
        Assert.Equal(CameraShape.Far, Assert.Single(CameraMoments.Of(far, Nowhere, Tuning)).Shape);
    }

    [Fact]
    public void ResultsOnTwoTargetsOnDifferentTicksAreMany()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50), Hit(_a, At(0, 0), _c, At(0, 2), 62)]));
        Assert.Equal(CameraShape.Many | CameraShape.Close, Assert.Single(CameraMoments.Of(tl, Nowhere, Tuning)).Shape);
        // Two results on one target are not.
        var one = Timeline(null, Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50), Hit(_a, At(0, 0), _b, At(2, 0), 62)]));
        Assert.Equal(CameraShape.Close, Assert.Single(CameraMoments.Of(one, Nowhere, Tuning)).Shape);
    }

    [Fact]
    public void ASelfCastIsClose()
    {
        var tl = Timeline(null, Action(0, _a, 0, [Self(_a, At(3, 3), 50)]));
        var arc = Assert.Single(CameraMoments.Of(tl, Nowhere, Tuning)).Arcs.Single();
        Assert.Equal(CameraShape.Close, arc.Shape);
        Assert.Equal(0f, arc.Reach);
    }

    [Fact]
    public void APastWalkAndAPastStrikeAreLeftOut()
    {
        // The player walked in their turn, ended at 60; now is 100, the blow to come at 150: not an approach.
        var walkedBefore = new BattleTimeline(1, 100, 100, [Action(0, _a, 0, [Hit(_a, At(9, 0), _b, At(10, 0), 150)], [Walk(_a, At(0, 0), At(9, 0), 5, 60)])],
            true, null, null);
        var m = Assert.Single(CameraMoments.Of(walkedBefore, Nowhere, Tuning));
        Assert.Equal(CameraShape.Close, m.Shape);
        Assert.Empty(m.Approach);
        // A strike whose hold ended (50 + 30) before now is gone; the one to come stays.
        var struck = new BattleTimeline(1, 100, 100, [Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50), Hit(_a, At(0, 0), _c, At(14, 0), 150)])],
            true, null, null);
        var arc = Assert.Single(CameraMoments.Of(struck, Nowhere, Tuning)).Arcs.Single();
        Assert.Equal(_c, Assert.Single(arc.Strikes).Target);
        Assert.Equal(CameraShape.Far, arc.Shape);
        // Nothing left: nothing made.
        var done = new BattleTimeline(1, 100, 100, [Action(0, _a, 0, [Hit(_a, At(0, 0), _b, At(2, 0), 50)])], true, null, null);
        Assert.Empty(CameraMoments.Of(done, Nowhere, Tuning));
    }

    // ---- Who an approach is walked at

    private static Combatant Foe(int slot)
    {
        var entity = Characters.Alaron() with { Id = Entity(0x2100 + slot) };
        var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1);
        return new Combatant(slot, Characters.Create(entity), look, new Body(Vector3.Zero, 0.7f), CombatantFlags.Active | CombatantFlags.Hostile);
    }

    [Fact]
    public void AnApproachWithNoStrikeHoldsWhoItsWalkedAt()
    {
        var wolf = Foe(5);
        var tl = Timeline(null, Action(0, wolf, 0, walks: [Walk(wolf, At(0, 0), At(9, 0), 5, 60)]));
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9, 0) : b == _a ? At(11, 0) : b == _b ? At(15, 0) : null;
        var m = Assert.Single(CameraMoments.Of(tl, Place, Tuning, [wolf, _a, _b]));
        var s = Assert.Single(m.Subjects);
        Assert.Equal(1f, s.Bodies.Single(x => x.Body == _a).Weight);
        Assert.Equal(At(11, 0), s.Bodies.Single(x => x.Body == _a).At);
        // Only the nearest is walked at.
        Assert.DoesNotContain(s.Bodies, x => x.Body == _b);
    }

    [Fact]
    public void AFlightMakesNoMomentAndTheLullHoldsWhomTheLastWasAbout()
    {
        // Rule 13: a body running away isn't an approach. The bandit's blow on _a, then a wolf's flight of 6 units ending 2 from _b, with
        // nothing else overlapping it: no arc, no moment, nobody walked at; the lull covers it with the blow's target.
        var wolf = Foe(5);
        var blow = Action(0, _c, 0, [Hit(_c, At(0, 0), _a, At(2, 0), 50)]);
        var flight = Action(1, wolf, 120, walks: [Walk(wolf, At(3, 0), At(9, 0), 125, 180)]) with { Flight = true };
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9, 0) : b == _a ? At(2, 0) : b == _b ? At(11, 0) : null;
        var tl = Timeline(240, blow, flight);
        Assert.Null(CameraMoments.Arc(flight, Tuning, 0));
        var moments = CameraMoments.Of(tl, Place, Tuning, [wolf, _a, _b, _c]);
        Assert.Equal(2, moments.Count);
        Assert.DoesNotContain(moments, m => m.Arcs.Any(x => x.Action == 1));
        var lull = moments[^1];
        Assert.True(lull.Lull);
        Assert.Equal([_a], lull.Subjects.Single().Bodies.Select(b => b.Body));
        // The same walk, not a flight, is an approach walked at _b.
        var approach = CameraMoments.Of(Timeline(240, blow, flight with { Flight = false }), Place, Tuning, [wolf, _a, _b, _c]);
        Assert.Contains(approach, m => m.Arcs.Any(x => x.Action == 1) && m.Subjects.Single().Bodies.Any(b => b.Body == _b));
    }

    [Fact]
    public void AWalkEndingFarFromAnyoneIsWalkedAtNobody()
    {
        var wolf = Foe(5);
        var tl = Timeline(null, Action(0, wolf, 0, walks: [Walk(wolf, At(0, 0), At(9, 0), 5, 60)]));
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9, 0) : b == _a ? At(30, 0) : null;
        var m = Assert.Single(CameraMoments.Of(tl, Place, Tuning, [wolf, _a]));
        Assert.Equal([wolf], m.Subjects.Single().Bodies.Select(x => x.Body));
    }

    [Fact]
    public void OneWalkedAtWhoIsAlsoTheTargetAppearsOnce()
    {
        var wolf = Foe(5);
        var tl = Timeline(null, Action(0, wolf, 0, [Hit(wolf, At(9, 0), _a, At(10, 0), 80)], [Walk(wolf, At(0, 0), At(9, 0), 5, 60)]));
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9, 0) : b == _a ? At(10, 0) : null;
        var m = Assert.Single(CameraMoments.Of(tl, Place, Tuning, [wolf, _a]));
        var s = Assert.Single(m.Subjects);
        Assert.Single(s.Bodies, x => x.Body == _a);
        Assert.Equal(1f, s.Bodies.Single(x => x.Body == _a).Weight);
    }

    // ---- A walk followed (rules 23 and 24, drawn one after another)

    [Fact]
    public void DrawnOneAfterAnotherAWalkWithNoStrikeIsASubjectFromItsFirstStep()
    {
        // Wolf 5's walk on 203538: 9 units and nothing else. Drawn one after another the walker is a subject at full weight setting off
        // and arriving, beside whom it walked at; under Start Early only its end, the walker at half weight.
        var wolf = Foe(5);
        var tl = Timeline(null, Action(0, wolf, 0, walks: [Walk(wolf, At(0, 0), At(9, 0), 5, 300)]));
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9 * Math.Clamp((t - 5) / 295f, 0, 1), 0) : b == _a ? At(11, 0) : null;

        var apart = Assert.Single(CameraMoments.Of(tl with { OneAfterAnother = true }, Place, Tuning, [wolf, _a]));
        Assert.Equal(2, apart.Subjects.Count);
        var off = apart.Subjects[0];
        Assert.True(off.SetsOff);
        Assert.Equal(5, off.Tick);
        Assert.Equal(At(0, 0), Assert.Single(off.Bodies).At);
        Assert.Equal(CameraMoments.FollowedWeight, off.Bodies[0].Weight);
        var arrives = apart.Subjects[1];
        Assert.False(arrives.SetsOff);
        Assert.Equal(300, arrives.Tick);
        Assert.Equal(1f, arrives.Bodies.Single(x => x.Body == wolf).Weight);
        Assert.Equal(1f, arrives.Bodies.Single(x => x.Body == _a).Weight);

        var early = Assert.Single(CameraMoments.Of(tl, Place, Tuning, [wolf, _a]));
        var s = Assert.Single(early.Subjects);
        Assert.Equal(300, s.Tick);
        Assert.Equal(CameraMoments.WalkerWeight, s.Bodies.Single(x => x.Body == wolf).Weight);
    }

    [Fact]
    public void DrawnOneAfterAnotherAWalkIntoAStrikeIsASubjectSettingOffAndItsStrikeUnchanged()
    {
        var wolf = Foe(5);
        var tl = Timeline(null, Action(0, wolf, 0, [Hit(wolf, At(9, 0), _a, At(10, 0), 380)], [Walk(wolf, At(0, 0), At(9, 0), 5, 300)]))
            with { OneAfterAnother = true };
        Vector3? Place(Combatant b, int t) => b == wolf ? At(9 * Math.Clamp((t - 5) / 295f, 0, 1), 0) : b == _a ? At(10, 0) : null;
        var m = Assert.Single(CameraMoments.Of(tl, Place, Tuning, [wolf, _a]));
        Assert.Equal([5, 380], m.Subjects.Select(s => s.Tick));
        Assert.True(m.Subjects[0].SetsOff);
        // At the strike as under Start Early: the struck 1, the walker his source at half.
        Assert.Equal(CameraMoments.SourceWeight, m.Subjects[1].Bodies.Single(x => x.Body == wolf).Weight);
    }

    [Fact]
    public void AWalkUnderMomentWalkMakesNothingEitherWay()
    {
        // Rule 24: a couple of steps isn't a walk, drawn one after another or not.
        var wolf = Foe(5);
        var steps = Action(0, wolf, 0, walks: [Walk(wolf, At(0, 0), At(2.5f, 0), 5, 160)]);
        Vector3? Place(Combatant b, int t) => b == wolf ? At(2.5f, 0) : b == _a ? At(4, 0) : null;
        Assert.Empty(CameraMoments.Of(Timeline(null, steps), Place, Tuning, [wolf, _a]));
        Assert.Empty(CameraMoments.Of(Timeline(null, steps) with { OneAfterAnother = true }, Place, Tuning, [wolf, _a]));
        // A step before a shot: the shot's own subjects alone, nothing setting off.
        var shot = Action(0, wolf, 0, [Hit(wolf, At(2.5f, 0), _a, At(9, 0), 200)], [Walk(wolf, At(0, 0), At(2.5f, 0), 5, 160)]);
        var m = Assert.Single(CameraMoments.Of(Timeline(null, shot) with { OneAfterAnother = true }, Place, Tuning, [wolf, _a]));
        Assert.Equal([200], m.Subjects.Select(s => s.Tick));
        Assert.Empty(m.Approach);
    }
}