using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.TestSupport;

namespace HBHT.Core.Tests;

/// <summary>The scorer, the sight test and candidate takes on small collision worlds (docs/battle-camera-design.md, sections 7 and 8).</summary>
public sealed class CameraScorerTests
{
    private static readonly CameraTuning Tuning = CameraTuning.Default;
    private const float Deg = MathF.PI / 180;
    private static readonly (Vector2, Vector2) Field = (new Vector2(-30, -30), new Vector2(30, 30));

    private static Combatant Body(int slot)
    {
        var entity = Characters.Alaron() with { Id = Entity(0x2000 + slot) };
        var look = new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x33DB), 0.7f, 1, 1);
        return new Combatant(slot, Characters.Create(entity), look, new Body(Vector3.Zero, 0.7f), CombatantFlags.Active);
    }

    private readonly Combatant _source = Body(0), _target = Body(1), _other = Body(2);

    private static Vector3 At(float x, float z) => new(x, 1, z);

    private static CameraArena Arena(CollisionWorld? world = null, CameraTuning? t = null) => new((world ?? Worlds.Ground(-40, 40)).Lens(), Field, t ?? Tuning);

    private static CameraArena Walled()
    {
        var world = Worlds.Ground(-40, 40);
        world.Add(Worlds.Chunk(Worlds.OwnParts + 1), Worlds.Wall(-5, 10), Vector3.Zero);
        return Arena(world);
    }

    /// <summary>The source striking the target, the two (and any others) where given, at tick 100.</summary>
    private CameraInstant Strike(Vector3 source, Vector3 target, float reach, params CameraBody[] others)
    {
        var bodies = new List<CameraBody> { new(_source, source, 0.7f), new(_target, target, 0.7f) };
        bodies.AddRange(others);
        return new CameraInstant(100, [new CameraBeat(_target, _source, reach)],
            [new CameraSubject(_target, target, 1), new CameraSubject(_source, source, 0.5f)], bodies);
    }

    private static Shot Pose(Vector3 aim, float yawDeg, float pitchDeg, float distance) => new(aim, yawDeg * Deg, pitchDeg * Deg, distance);

    private static float Term(CameraJudgement j, string name) => j.Terms.Where(t => t.Name == name).Sum(t => t.Cost);

    [Fact]
    public void AnAttackerHiddenCostsTheStrongRulesShareAtEachTickJudged()
    {
        // Rule 12: the source behind another body from the eye, at a tick carrying half the rule's cost.
        var blocker = Body(5);
        var pose = Pose(At(0, 0), 0, 8, 10);
        var eye = pose.Eye;
        var source = At(2, 0);
        var toEye = Vector3.Normalize(new Vector3(eye.X - source.X, 0, eye.Z - source.Z));
        var mid = source + toEye * 1.6f;
        var at = Strike(source, At(-2, 0), 4, new CameraBody(blocker, mid, 0.7f)) with { Attackers = [new CameraAttacker(_source, source, 0.5f)] };
        var j = CameraScorer.Judge(pose, at, Arena());
        Assert.Equal(0.5f * Tuning.TakeAttackerUnseen, Term(j, CameraScorer.AttackerUnseen), 3);
        // Charged by rule 12's term, not again as a subject unseen.
        Assert.Equal(0, Term(j, CameraScorer.SubjectUnseen));
        // In plain sight, nothing.
        var clear = Strike(source, At(-2, 0), 4) with { Attackers = [new CameraAttacker(_source, source, 0.5f)] };
        Assert.Equal(0, Term(CameraScorer.Judge(pose, clear, Arena()), CameraScorer.AttackerUnseen));
    }

    [Fact]
    public void AResultWithNoLineIsPricedBySideOffTheStrucksFront()
    {
        // A potion drunk at the origin, the drinker facing +X. The angle term has no line to price; the face term prices the eye's
        // bearing from the struck past TakeFaceBand off its front.
        var facing = Vector2.UnitX;
        CameraInstant Drink(Vector2? f) => new(100, [new CameraBeat(_target, _target, 0, f)], [new CameraSubject(_target, At(0, 0), 1)],
            [new CameraBody(_target, At(0, 0), 0.7f)]);
        // Yaw: the eye sits at aim + (sin yaw, cos yaw) * horizontal distance, so yaw 90° puts it on +X, in front; -90° behind.
        var front = Pose(At(0, 0), 90, 10, 8);
        var behind = Pose(At(0, 0), -90, 10, 8);
        var side = Pose(At(0, 0), 0, 10, 8);
        var arena = Arena();
        Assert.Equal(0, Term(CameraScorer.Judge(front, Drink(facing), arena), CameraScorer.Face));
        Assert.Equal(0, Term(CameraScorer.Judge(front, Drink(facing), arena), CameraScorer.Angle));
        var back = CameraScorer.Judge(behind, Drink(facing), arena);
        Assert.Equal((180 - Tuning.TakeFaceBand) * Tuning.TakeFace, Term(back, CameraScorer.Face), 2);
        Assert.True(back.Cost > CameraScorer.Judge(front, Drink(facing), arena).Cost);
        Assert.Equal((90 - Tuning.TakeFaceBand) * Tuning.TakeFace, Term(CameraScorer.Judge(side, Drink(facing), arena), CameraScorer.Face), 2);
        // Inside the band, nothing: 50° off the front.
        Assert.Equal(0, Term(CameraScorer.Judge(Pose(At(0, 0), 40, 10, 8), Drink(facing), arena), CameraScorer.Face));
        // No heading known, or the term off: nothing.
        Assert.Equal(0, Term(CameraScorer.Judge(behind, Drink(null), arena), CameraScorer.Face));
        Assert.Equal(0, Term(CameraScorer.Judge(behind, Drink(facing), Arena(t: Tuning with { TakeFace = 0 })), CameraScorer.Face));

        // A strike with a line is priced exactly as before, whatever heading it's handed.
        var at = Strike(At(2, 0), At(0, 0), 2);
        foreach (var yaw in new[] { -90f, 0, 45, 90 })
        {
            var pose = Pose(At(1, 0), yaw, 10, 9);
            var plain = CameraScorer.Judge(pose, at, arena);
            var faced = CameraScorer.Judge(pose, at with { Beats = [at.Beats[0] with { Facing = -facing }] }, arena);
            Assert.Equal(plain.Refusal, faced.Refusal);
            Assert.Equal(plain.Terms, faced.Terms);
            Assert.Equal(0, Term(faced, CameraScorer.Face));
        }
    }

    [Fact]
    public void DistanceIsMeasuredFromTheStrikesOwnBodies()
    {
        // Two poses the same distance from their aims, one aimed at the pair and one aimed 2.5 units to its side: the second's eye stands
        // farther from the pair, and pays for it.
        var at = Strike(At(1, 0), At(-1, 0), 2);
        var near = CameraScorer.Judge(Pose(At(0, 0), 0, 8, 9), at, Arena());
        var away = CameraScorer.Judge(Pose(At(2.5f, 0), 0, 8, 9), at, Arena());
        Assert.True(away.Allowed);
        Assert.True(Term(away, CameraScorer.Distance) > Term(near, CameraScorer.Distance) + 1);
    }

    [Fact]
    public void ABystanderInFrameCostsOnlyWhenTheTermIsOn()
    {
        var other = Body(5);
        var at = Strike(At(2, 0), At(0, 0), 2, new CameraBody(other, At(1, 1), 0.7f));
        var pose = Pose(At(1, 0), 0, 8, 10);
        Assert.Equal(0, Term(CameraScorer.Judge(pose, at, Arena(t: Tuning with { TakeBystander = 0 })), CameraScorer.Bystander));
        var on = Arena(t: Tuning with { TakeBystander = 4 });
        var share = on.ShareOfPicture(pose, at.Bodies.Single(b => b.Body == other));
        Assert.Equal(4 * share / Tuning.TakeBystanderShare, Term(CameraScorer.Judge(pose, at, on), CameraScorer.Bystander), 3);
        // The flat cost before rule 18.
        Assert.Equal(4, Term(CameraScorer.Judge(pose, at, Arena(t: Tuning with { TakeBystander = 4, SightGraded = 0 })), CameraScorer.Bystander));
    }

    [Fact]
    public void ABystanderNearTheLensCostsManyTimesOneFarOff()
    {
        var near = Body(5);
        var pose = Pose(At(0, 0), 0, 8, 10);
        var eye = pose.Eye;
        CameraBody Along(float share) => new(near, new Vector3(MathF.Round(eye.X + (0 - eye.X) * share, 3), 1, MathF.Round(eye.Z + (0 - eye.Z) * share, 3)), 0.7f);
        var arena = Arena();
        var close = arena.ShareOfPicture(pose, Along(0.3f));
        var far = arena.ShareOfPicture(pose, Along(0.9f));
        Assert.True(close > 5 * far, $"{close} against {far}");
    }

    [Fact]
    public void ABodyHalfBehindAnotherShowsLessThanOneInTheClear()
    {
        var pose = Pose(At(0, 0), 0, 8, 10);
        var target = new CameraBody(_target, At(0, 0), 0.7f);
        var eye = pose.Eye;
        // Another body half across the line from the eye, a third of the way out, its centre off to the lens's right.
        var mid = Vector3.Lerp(eye, target.At, 0.35f) + pose.Right * 0.6f;
        var front = new CameraBody(Body(5), mid, 0.7f);
        var arena = Arena();
        var clear = arena.Showing(pose, target.Sphere, [target]);
        var behind = arena.Showing(pose, target.Sphere, [target, front]);
        Assert.Equal(1, clear.Shows);
        Assert.True(behind.Shows < 1 && behind.Hider == CameraRefusal.TargetHiddenByBody, $"{behind}");
    }

    [Fact]
    public void AStrikesDistanceIsMeasuredAgainstItsOwnBodies()
    {
        // Another subject of the take 10 units off: the pose that holds all three stands far back from the strike, and pays for it.
        var other = Body(5);
        var near = Strike(At(2, 0), At(0, 0), 2);
        var wide = near with { Subjects = [.. near.Subjects, new CameraSubject(other, At(1, 10), 1)], Bodies = [.. near.Bodies, new CameraBody(other, At(1, 10), 0.7f)] };
        var pose = Pose(At(1, 5), 90, 8, 20);
        Assert.True(Term(CameraScorer.Judge(pose, wide, Arena(), sight: false), CameraScorer.Distance) > 0);
        Assert.False(CameraScorer.OfPose(CameraScorer.Distance));
    }

    [Fact]
    public void ATargetBehindAWallIsNotAllowed()
    {
        var at = Strike(At(2, 0), At(0, 0), 2);
        var arena = Walled();
        // A yaw of −90° puts the eye on −X, behind the wall at X = −5.
        var behind = CameraScorer.Judge(Pose(At(1, 0), -90, 8, 10), at, arena);
        Assert.Equal(CameraRefusal.TargetHiddenByTerrain, behind.Refusal);
        Assert.True(CameraScorer.Judge(Pose(At(1, 0), 0, 8, 10), at, arena).Allowed);
    }

    [Fact]
    public void ATargetBehindAnotherBodyIsNotAllowed()
    {
        var at = Strike(At(0, 3), At(0, 0), 3, new CameraBody(_other, At(-4, 0), 0.7f));
        var j = CameraScorer.Judge(Pose(At(0, 0), -90, 0, 10), at, Arena());
        Assert.Equal(CameraRefusal.TargetHiddenByBody, j.Refusal);
        // Without the other body, the same pose sees it.
        Assert.True(CameraScorer.Judge(Pose(At(0, 0), -90, 0, 10), Strike(At(0, 3), At(0, 0), 3), Arena()).Allowed);
    }

    [Fact]
    public void SideOnBeatsEndOnForAClosePair()
    {
        var at = Strike(At(2, 0), At(0, 0), 2);
        var side = CameraScorer.Judge(Pose(At(0.7f, 0), 0, 8, 9), at, Arena());
        // End-on from the target's side: from the source's, the source would hide the target.
        var end = CameraScorer.Judge(Pose(At(0.7f, 0), -90, 8, 9), at, Arena());
        Assert.True(side.Allowed && end.Allowed);
        Assert.Equal(0, Term(side, CameraScorer.Angle), 2);
        Assert.Equal(90 * Tuning.TakeAngle, Term(end, CameraScorer.Angle), 1);
        Assert.True(side.Cost < end.Cost, $"side-on {side.Cost}, end-on {end.Cost}");
    }

    [Fact]
    public void AlongTheLineBeatsSideOnForAFarPair()
    {
        var (source, target) = (At(14, 0), At(0, 0));
        var at = Strike(source, target, 14);
        var aim = (target * 1 + source * 0.5f) / 1.5f;
        var subjects = at.Subjects.Select(s => new ShotSubject(s.At, 0.7f, s.Weight)).ToList();
        Shot Fit(float yaw) => Pose(aim, yaw, 8, MathF.Max(Tuning.StopLeast, ShotFraming.DistanceToHold(subjects, aim, yaw * Deg, 8 * Deg, Tuning.Lens)));
        // The eye on the target's far side from the source (−X) looks along the line with the source behind the target.
        var along = CameraScorer.Judge(Fit(-90), at, Arena());
        var side = CameraScorer.Judge(Fit(0), at, Arena());
        Assert.True(along.Allowed && side.Allowed, $"{along.Refusal} {side.Refusal}");
        Assert.Equal(0, Term(along, CameraScorer.Angle), 1);
        Assert.True(along.Cost < side.Cost, $"along {along.Cost}, side-on {side.Cost}");
    }

    [Fact]
    public void LowBeatsHigh()
    {
        var at = Strike(At(2, 0), At(0, 0), 2);
        var low = CameraScorer.Judge(Pose(At(0.7f, 0), 0, 10, 9), at, Arena());
        var high = CameraScorer.Judge(Pose(At(0.7f, 0), 0, 35, 9), at, Arena());
        Assert.True(low.Allowed && high.Allowed);
        Assert.Equal(8 + 15 * Tuning.TakePitchCost, Term(high, CameraScorer.Pitch), 1);
        Assert.True(low.Cost < high.Cost);
        Assert.Equal(CameraRefusal.TooSteep, CameraScorer.Judge(Pose(At(0.7f, 0), 0, 50, 9), at, Arena()).Refusal);
    }

    [Fact]
    public void ASourceOutOfFrameCostsItsWeightTimesTheTable()
    {
        // The eye at Z ≈ 7.5 looks toward −Z; the source at Z = 9 is behind it.
        var at = Strike(At(0, 9), At(0, 0), 9);
        var j = CameraScorer.Judge(Pose(At(0, 0), 0, 0, 7.5f), at, Arena());
        Assert.True(j.Allowed);
        Assert.Equal(Tuning.TakeSubjectUnseen * 0.5f, Term(j, CameraScorer.SubjectUnseen), 2);
    }

    [Fact]
    public void AnEyeUnderTheGroundAgainstWhatIsDrawnOrTooNearIsNotAllowed()
    {
        var at = Strike(At(2, 0), At(0, 0), 2);
        Assert.Equal(CameraRefusal.EyeUnderGround, CameraScorer.Judge(Pose(At(0, 0), 0, -30, 9), at, Arena()).Refusal);
        Assert.Equal(CameraRefusal.EyeTooNear, CameraScorer.Judge(Pose(At(0, 0), 0, 8, 2), at, Arena()).Refusal);
        // Rule 21: within the clearance of a drawn surface, the wall at X = -5 or the ground; not beyond the battlefield, which holds nothing.
        var walled = Walled();
        Assert.Equal(CameraRefusal.EyeAgainstScenery, walled.EyeFault(new Vector3(-4.5f, 3, 0)));
        Assert.Equal(CameraRefusal.EyeAgainstScenery, walled.EyeFault(new Vector3(10, 0.5f, 0)));
        Assert.Null(walled.EyeFault(new Vector3(-3.5f, 3, 0)));
        Assert.Null(Arena().EyeFault(new Vector3(35, 3, 0)));
        Assert.Null(Arena().EyeFault(Pose(At(25, 0), 90, 8, 12).Eye));
        // Past the wall, where the move from one side to the other would cross it.
        var pose = Pose(At(0, 0), 0, 8, 9);
        var off = pose.Eye.X - pose.Aim.X;
        Assert.Equal(CameraRefusal.EyeAgainstScenery, walled.FaultBetween(pose with { Aim = pose.Aim with { X = -3 - off } }, pose with { Aim = pose.Aim with { X = -7 - off } }));
    }

    // ---- Candidates

    private (CameraMoment Moment, CameraField Field) OneBlow(int strike, CameraTuning? t = null)
    {
        var (s, g) = (At(2, 0), At(0, 0));
        var beat = new Beat(new DrawnAction(0, _source, 0), _target, BeatKind.Damage, strike);
        var result = new ScheduledResult(beat, 0, BeatKind.Damage, _target, _source, strike, g, s, strike + 30, strike + 30);
        var action = new ScheduledAction(0, _source, 0, strike + 30, false, [], [result], [], []);
        var tl = new BattleTimeline(1, 0, 0, [action], true, null, null);
        Vector3? Place(Combatant c, int tick) => c == _source ? s : c == _target ? g : null;
        var m = Assert.Single(CameraMoments.Of(tl, Place, Tuning));
        return (m, new CameraField(Arena(t: t), Place, [_source, _target]));
    }

    [Fact]
    public void EveryCandidateMoves()
    {
        var (m, field) = OneBlow(100);
        var bases = CameraTakes.BasePoses(m, 0, Pose(At(0, 0), 30, 12, 9), CameraDice.For(1, 0), field);
        var takes = CameraTakes.Moves(bases, m, 0, m.End, field);
        Assert.NotEmpty(takes);
        Assert.All(takes, x => Assert.True(x.Moves && x.From != x.To));
        var plan = CameraChain.Plan([m], 0, Pose(At(0, 0), 30, 12, 9), CameraDice.For(1, 0), field);
        Assert.NotEmpty(plan!.Takes);
        Assert.True(plan.SightTests > 0);
    }

    [Fact]
    public void ALongTakesSweepIsCapped()
    {
        var (m, field) = OneBlow(1000);
        var takes = CameraTakes.Moves([Pose(At(0, 0), 0, 12, 9)], m, 0, m.End, field);
        var orbit = takes.First(x => x.Move == TakeMove.OrbitLeft);
        Assert.Equal(Tuning.TakeSweepMost, orbit.Turn / Deg, 1);
        // Shorter, the rate is the table's.
        var (shortM, shortField) = OneBlow(60);
        var brief = CameraTakes.Moves([Pose(At(0, 0), 0, 12, 9)], shortM, 0, shortM.End, shortField).First(x => x.Move == TakeMove.OrbitLeft);
        Assert.Equal(Tuning.WatchTurn * 1 * (90 / 60f), brief.Turn / Deg, 1);
    }

    [Fact]
    public void NoRandomCandidatesWorks()
    {
        var t = Tuning with { TakeRandom = 0 };
        var (m, field) = OneBlow(100, t);
        Assert.NotEmpty(CameraChain.Plan([m], 0, null, CameraDice.For(1, 0), field)!.Takes);
    }

    [Fact]
    public void TheSameSeedGivesTheSameCandidates()
    {
        var (m, field) = OneBlow(100);
        var a = CameraTakes.BasePoses(m, 0, null, CameraDice.For(5, 3), field);
        var b = CameraTakes.BasePoses(m, 0, null, CameraDice.For(5, 3), field);
        var c = CameraTakes.BasePoses(m, 0, null, CameraDice.For(5, 4), field);
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void PitchCostsGentlyAboveTwelveAndSteeplyAboveTwenty()
    {
        Assert.Equal(0, CameraScorer.PitchCost(8, Tuning));
        Assert.Equal(0, CameraScorer.PitchCost(12, Tuning));
        Assert.Equal(2, CameraScorer.PitchCost(14, Tuning), 3);
        Assert.Equal(8, CameraScorer.PitchCost(20, Tuning), 3);
        Assert.Equal(40, CameraScorer.PitchCost(28, Tuning), 3);
    }

    [Fact]
    public void AnUnseenWalkerAtAStrikeCostsItsWeight()
    {
        // A walker behind the eye at the strike: it's a subject, not the strike's target or source.
        var walker = Body(3);
        var at = new CameraInstant(100, [new CameraBeat(_target, _source, 2)],
            [new CameraSubject(_target, At(0, 0), 1), new CameraSubject(_source, At(2, 0), 0.5f), new CameraSubject(walker, At(0, 12), 0.5f)],
            [new CameraBody(_source, At(2, 0), 0.7f), new CameraBody(_target, At(0, 0), 0.7f), new CameraBody(walker, At(0, 12), 0.7f)]);
        var j = CameraScorer.Judge(Pose(At(1, 0), 0, 8, 9), at, Arena());
        Assert.True(j.Allowed);
        Assert.Equal(Tuning.TakeSubjectUnseen * 0.5f, Term(j, CameraScorer.SubjectUnseen), 2);
    }

    [Fact]
    public void AMomentWithNoStrikePrefersThePoseHoldingItsSubjects()
    {
        // A walk alone: the walker's destination and the one it's walked at are its subjects at the walk's end.
        var at = new CameraInstant(100, [], [new CameraSubject(_source, At(0, 0), 0.5f), new CameraSubject(_target, At(3, 0), 0.5f)],
            [new CameraBody(_source, At(0, 0), 0.7f), new CameraBody(_target, At(3, 0), 0.7f)]);
        var holds = CameraScorer.Judge(Pose(At(1.5f, 0), 0, 8, 9), at, Arena());
        // Aimed past them: the eye at Z = −3 has them behind it.
        var away = CameraScorer.Judge(Pose(At(1.5f, -12), 0, 8, 9), at, Arena());
        Assert.True(holds.Allowed && away.Allowed);
        Assert.True(holds.Cost < away.Cost, $"holds {holds.Cost}, away {away.Cost}");
        Assert.True(Term(away, CameraScorer.SubjectUnseen) > 0 || Term(away, CameraScorer.OffMiddle) > 0);
    }

    [Fact]
    public void ATakeHasALeastSpan()
    {
        // A strike whose hold ends a tick after now still gets a take TakeLeast long, with moves.
        var (m, field) = OneBlow(100);
        var take = Assert.Single(CameraChain.Plan([m], m.End - 1, Pose(At(0, 0), 0, 12, 9), CameraDice.For(1, 0), field)!.Takes).Take;
        Assert.Equal(Tuning.TakeLeast, take.End - take.Start);
    }
}