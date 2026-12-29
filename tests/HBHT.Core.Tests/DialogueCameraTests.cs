using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using static HBHT.TestSupport.ScriptNodes;

namespace HBHT.Core.Tests;

/// <summary>The enhanced conversation camera's shot choice, read from scripts alone (<see cref="DialoguePlanner"/>).</summary>
public class DialoguePlannerTests
{
    private static readonly RecordId Npc = Entity(0x0123);
    private static readonly RecordId Alaron = Ids.Alaron;

    private static ScriptRecord Make(params ScriptNode[] nodes) => new(Script(0x0F00), 1, ScriptMode.Conversation, nodes);

    /// <summary>The pages of a straight run of lines, each shown in turn.</summary>
    private static IEnumerable<DialoguePage> Pages(ScriptRecord script) =>
        script.Nodes.Where(n => n.Text.Length > 0).Select(n => new DialoguePage(n.Index, Talk(n.Speaker), n.Text));

    private static Talker Talk(RecordId? s) => s is null ? Talker.None : s == Alaron ? Talker.Player : Talker.Npc;

    private static ScriptRecord Lines(params (RecordId? Speaker, string Text)[] lines) =>
        Make(lines.Select((l, i) => Line(i, l.Text, i + 1 < lines.Length ? i + 1 : null, l.Speaker)).ToArray());

    private static DialogueShot Ots(Talker t) => new(DialogueShotKind.OverShoulder, t);

    [Fact]
    public void TheFirstPageIsTheTwoShotAndALineGoesOverTheListenersShoulderToItsSpeaker()
    {
        var script = Lines((Npc, "Hello."), (Alaron, "Hi."), (Npc, "Well met."));
        Assert.Equal([DialogueShot.TwoShot, Ots(Talker.Player), Ots(Talker.Npc)], DialoguePlanner.Plan(script, Ids.Alaron, Pages(script)));
    }

    [Fact]
    public void APageOfChoicesLooksAtTheNpc()
    {
        var script = Lines((Npc, "Hello."), (Alaron, "Hi."), (Npc, "What will it be?"));
        var pages = Pages(script).ToList();
        pages[2] = pages[2] with { Choices = 2 };
        pages[1] = pages[1];
        Assert.Equal(Ots(Talker.Npc), DialoguePlanner.Plan(script, Ids.Alaron, pages)[2]);
        // Shouted by the npc, it punches in on him.
        pages[2] = pages[2] with { Text = "Choose, FOOL!" };
        Assert.Equal(new DialogueShot(DialogueShotKind.Punch, Talker.Npc), DialoguePlanner.Plan(script, Ids.Alaron, pages)[2]);
        // Even when Alaron's portrait is on the menu's line, and he shouts, it looks at the npc.
        pages[2] = pages[2] with { Speaker = Talker.Player };
        Assert.Equal(Ots(Talker.Npc), DialoguePlanner.Plan(script, Ids.Alaron, pages)[2]);
    }

    [Fact]
    public void AShoutedLinePunchesInOnItsSpeaker()
    {
        var script = Lines((Npc, "Hello."), (Alaron, "Hi."), (Npc, "Get OUT of here!"), (Alaron, "Fine."), (Npc, "Go!!"));
        var shots = DialoguePlanner.Plan(script, Ids.Alaron, Pages(script));
        Assert.Equal(new DialogueShot(DialogueShotKind.Punch, Talker.Npc), shots[2]);
        Assert.Equal(new DialogueShot(DialogueShotKind.Punch, Talker.Npc), shots[4]);
        Assert.False(DialoguePlanner.Shouted("I am Alaron, of Gwernia."));
        Assert.False(DialoguePlanner.Shouted("Go!"));
    }

    [Fact]
    public void ALongRunGoesWideAtItsThirdLineAndOnceToTheListenerAtItsFifth()
    {
        var lines = Enumerable.Range(0, 12).Select(i => ((RecordId?)Npc, $"Line {i}.")).Prepend((Alaron, "Tell me.")).ToArray();
        var script = Lines(lines);
        var shots = DialoguePlanner.Plan(script, Ids.Alaron, Pages(script));
        // The npc's lines are pages 1 to 12: the run's 1st is page 1.
        Assert.Equal(Ots(Talker.Npc), shots[1]);
        Assert.Equal(Ots(Talker.Npc), shots[2]);
        Assert.Equal(DialogueShot.Wide, shots[3]);
        Assert.Equal(Ots(Talker.Npc), shots[4]);
        Assert.Equal(new DialogueShot(DialogueShotKind.Single, Talker.Player), shots[5]);
        Assert.Single(shots, s => s == DialogueShot.Wide);
        Assert.Single(shots, s => s.Subject == Talker.Player && s.Kind == DialogueShotKind.Single);
        // Past the listener it turns between the single and over the shoulder.
        Assert.Contains(new DialogueShot(DialogueShotKind.Single, Talker.Npc), shots.Skip(6));
        Assert.Contains(Ots(Talker.Npc), shots.Skip(6));
    }

    [Fact]
    public void ALongRunsCycleBringsTheWideAndTheListenerBackButNeverOnItsLastLine()
    {
        var script = Lines(Enumerable.Range(0, 17).Select(i => ((RecordId?)Npc, $"Line {i}.")).Prepend((Alaron, "Tell me.")).ToArray());
        var shots = DialoguePlanner.Plan(script, Ids.Alaron, Pages(script));
        // Run lines 1 to 17 are pages 1 to 17: wide at 3 and 13, Alaron at 5, and the cycle's listener at 17 is the last line.
        Assert.Equal([3, 13], shots.Select((s, i) => (s, i)).Where(x => x.s == DialogueShot.Wide).Select(x => x.i));
        Assert.Equal([5], shots.Select((s, i) => (s, i)).Where(x => x.s == new DialogueShot(DialogueShotKind.Single, Talker.Player)).Select(x => x.i));
        Assert.Equal(Ots(Talker.Npc), shots[17]);
    }

    [Fact]
    public void WhatAScriptWillWantIsReadFromItAlone()
    {
        DialogueShotKind[] plain = [DialogueShotKind.TwoShot, DialogueShotKind.OverShoulder];
        Assert.Equal(plain, DialoguePlanner.WantsOf(Lines((Npc, "Hello."), (Alaron, "Hi.")), Ids.Alaron));
        Assert.Equal([.. plain, DialogueShotKind.Single], DialoguePlanner.WantsOf(Lines((Npc, "Hello."), (Alaron, "GET OUT!")), Ids.Alaron));
        Assert.Equal([.. plain, DialogueShotKind.Wide], DialoguePlanner.WantsOf(Make(Line(0, "Die.", 1, Npc), Line(1, "", null, null, new ScriptOp.BattleStart())), Ids.Alaron));
        var tale = Lines(Enumerable.Range(0, 6).Select(i => ((RecordId?)Npc, $"Line {i}.")).ToArray());
        Assert.Equal([.. plain, DialogueShotKind.Wide, DialogueShotKind.Single], DialoguePlanner.WantsOf(tale, Ids.Alaron));
    }

    [Fact]
    public void AShortRunIsReadAheadAndDoesntGoWide()
    {
        var script = Lines((Alaron, "Tell me."), (Npc, "One."), (Npc, "Two."), (Npc, "Three."), (Alaron, "Thanks."));
        Assert.DoesNotContain(DialogueShot.Wide, DialoguePlanner.Plan(script, Ids.Alaron, Pages(script)));
    }

    [Fact]
    public void OpsAreBeats()
    {
        var battle = Make(Line(0, "Hello.", 1, Npc), Line(1, "Hi.", 2, Alaron), Line(2, "Die!", 3, Npc), Line(3, "", null, null, new ScriptOp.BattleStart()));
        Assert.Equal(DialogueShot.Wide, DialoguePlanner.Plan(battle, Ids.Alaron, Pages(battle))[2]);

        var join = Make(Line(0, "Hello.", 1, Npc), Line(1, "Hi.", 2, Alaron), Line(2, "I'll come along.", 3, Npc),
            Line(3, "", null, null, new ScriptOp.PartyAddMember(Npc)));
        Assert.Equal(DialogueShot.TwoShot, DialoguePlanner.Plan(join, Ids.Alaron, Pages(join))[2]);

        var check = Make(Line(0, "Hello.", 1, Npc), Line(1, "A locked chest.", 2, Npc),
            Node(2, ScriptNodeKind.If, "", [3, 3], null, new ScriptOp.CheckSkill(RecordIds.Skill(3))), Line(3, "Done.", null, Npc));
        Assert.Equal(new DialogueShot(DialogueShotKind.Single, Talker.Player), DialoguePlanner.Plan(check, Ids.Alaron, Pages(check))[1]);
    }

    [Fact]
    public void ASpeakerWithNoBodyHoldsTheTwoShot()
    {
        var script = Lines((Npc, "Hello."), (Alaron, "Hi."), (null, "The wind howls."));
        Assert.Equal(DialogueShot.TwoShot, DialoguePlanner.Plan(script, Ids.Alaron, Pages(script))[2]);
    }

    [Fact]
    public void APageSoonerThanTheMinimumKeepsAShotShowingItsSpeakerElseTakesTheTwoShot()
    {
        var script = Lines((Npc, "Hello."), (Alaron, "Hi."), (Npc, "Well."), (Npc, "Well met."));
        var planner = new DialoguePlanner(script, Ids.Alaron);
        var pages = Pages(script).ToList();
        Assert.Equal(DialogueShot.TwoShot, planner.Next(pages[0], 0));
        Assert.Equal(Ots(Talker.Player), planner.Next(pages[1], 200));
        // 30 ticks later the npc speaks: the shot at Alaron doesn't show him, so the two-shot.
        Assert.Equal(DialogueShot.TwoShot, planner.Next(pages[2], 230));
        // The two-shot shows him: kept.
        Assert.Equal(DialogueShot.TwoShot, planner.Next(pages[3], 250));
    }
}

/// <summary>The enhanced conversation camera's side of the line and its fitting, on small worlds (<see cref="DialogueCamera"/>).</summary>
public class DialogueFittingTests
{
    private static readonly DialogueTuning T = DialogueTuning.Default;

    /// <summary>Alaron at the origin and the npc 2 along +X, so the line's perpendicular is +Z.</summary>
    private static DialogueScene Scene(CollisionWorld world, VisibleWorld? visible = null, params ShotSubject[] others) =>
        new(world, visible, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
            new TalkingBody(new(2, 0.5f, 0), 0.5f, new(1.85f, 1.62f, 0)), others);

    /// <summary>A wall along X at <paramref name="z"/>, facing both ways, 4 high.</summary>
    private static IEnumerable<CollisionTriangle> WallAlongX(float z)
    {
        Vector3 a = new(-20, 0, z), b = new(20, 0, z), c = new(-20, 4, z), d = new(20, 4, z);
        yield return Worlds.Triangle(a, b, c);
        yield return Worlds.Triangle(c, b, d);
        yield return Worlds.Triangle(a, c, b);
        yield return Worlds.Triangle(c, d, b);
    }

    private static CollisionWorld With(params float[] walls)
    {
        var world = Worlds.Flat();
        for (var i = 0; i < walls.Length; i++)
            world.Add(Worlds.Chunk(i), WallAlongX(walls[i]), Vector3.Zero);
        return world;
    }

    [Fact]
    public void TheSideIsTheCamerasUnlessTheOtherHasClearlyMoreRoom()
    {
        var open = Scene(Worlds.Flat());
        Assert.Equal(1, DialogueCamera.ChooseSide(open, new Vector3(1, 3, 5), T));
        Assert.Equal(-1, DialogueCamera.ChooseSide(open, new Vector3(1, 3, -5), T));
        // A wall 1 off on the camera's side: the other is taken.
        var walled = Scene(With(1.2f));
        Assert.Equal(-1, DialogueCamera.ChooseSide(walled, new Vector3(1, 3, 0.8f), T));
        // A wall on the other side doesn't move it.
        Assert.Equal(1, DialogueCamera.ChooseSide(Scene(With(-1.2f)), new Vector3(1, 3, 5), T));
    }

    [Fact]
    public void TheSideIsTheOneWhereMoreOfTheShotsTheScriptWantsFit()
    {
        // A wall 4.6 off on the camera's side (not so near the room alone would leave it): the two-shot and the shoulders fit both sides, the wide only the other.
        var scene = Scene(With(4.6f));
        var camera = new Vector3(1, 3, 2);
        DialogueShotKind[] plain = [DialogueShotKind.TwoShot, DialogueShotKind.OverShoulder];
        Assert.Equal(DialogueCamera.Fitting(scene, 1, T, plain), DialogueCamera.Fitting(scene, -1, T, plain));
        // On a tie the room decides, which here would leave the camera's side only for a margin wider than its own.
        var t = T with { SideMargin = 10 };
        Assert.Equal(1, DialogueCamera.ChooseSide(scene, camera, t, plain));
        Assert.Equal(-1, DialogueCamera.ChooseSide(scene, camera, t, [.. plain, DialogueShotKind.Wide]));
    }

    [Fact]
    public void EveryShotFitsInTheOpenOnItsSideAndNeverCrossesTheLine()
    {
        var scene = Scene(Worlds.Flat());
        foreach (var side in new[] { 1, -1 })
        {
            foreach (var shot in new[] { DialogueShot.TwoShot, DialogueShot.Wide, new(DialogueShotKind.OverShoulder, Talker.Npc),
                         new(DialogueShotKind.OverShoulder, Talker.Player), new(DialogueShotKind.Single, Talker.Npc), new(DialogueShotKind.Punch, Talker.Player) })
            {
                var (shown, at) = DialogueCamera.Fit(scene, side, shot, T);
                Assert.Equal(shot, shown);
                // A single is clean: the listener at most a sliver at the edge. Over the shoulder, the listener in a third or so.
                if (shot.Subject != Talker.None)
                {
                    var cover = DialogueCamera.ListenerCover(scene, at!.Value, shot.Subject == Talker.Npc ? Talker.Player : Talker.Npc, T);
                    Assert.True(shot.Kind == DialogueShotKind.OverShoulder ? cover is > 0.1f and < 0.4f : cover <= T.SingleSliver, $"{shot}: {cover}");
                }
                Assert.Equal(side, MathF.Sign(at!.Value.Eye.Z));
                // A medium shot: the face is under a quarter of the frame's height.
                var frame = 2 * Vector3.Distance(at.Value.Eye, at.Value.Aim) * MathF.Tan(T.FieldOfView * MathF.PI / 360);
                Assert.True(0.35f / frame < 0.25f, $"{shot}: frame {frame}");
            }
        }
    }

    [Fact]
    public void AShotThatDoesntFitFallsDownTheLadderToTheOriginalsFraming()
    {
        Assert.Equal([new(DialogueShotKind.OverShoulder, Talker.Npc), new(DialogueShotKind.Single, Talker.Npc), DialogueShot.TwoShot, DialogueShot.Wide],
            DialogueCamera.Ladder(new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc)));
        // A single that can't be clean is an over-the-shoulder; a wide falls to the two-shot.
        Assert.Equal([new(DialogueShotKind.Punch, Talker.Npc), new(DialogueShotKind.Single, Talker.Npc), new(DialogueShotKind.OverShoulder, Talker.Npc),
            DialogueShot.TwoShot, DialogueShot.Wide], DialogueCamera.Ladder(new DialogueShot(DialogueShotKind.Punch, Talker.Npc)));
        Assert.Equal([DialogueShot.Wide, DialogueShot.TwoShot], DialogueCamera.Ladder(DialogueShot.Wide));
        // A corridor 1.2 wide: nothing fits beside the line.
        var (shown, at) = DialogueCamera.Fit(Scene(With(0.6f, -0.6f)), 1, new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc), T);
        Assert.Equal(DialogueShotKind.Original, shown.Kind);
        Assert.Null(at);
        // A wall 3 off: the shoulder fits, the wide doesn't, and falls to the original's framing (it's last on its ladder).
        var room = Scene(With(3f));
        Assert.Equal(DialogueShotKind.OverShoulder, DialogueCamera.Fit(room, 1, new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc), T).Shown.Kind);
        Assert.Equal(DialogueShotKind.TwoShot, DialogueCamera.Fit(room, 1, DialogueShot.Wide, T).Shown.Kind);
    }

    [Fact]
    public void ASingleIsAThreeQuarterWithItsRoomTowardTheListenerAndCleanAtTheWidestFrame()
    {
        // Talkers' centres from 1.5 to 3 apart: every single and punch-in that fits, at either, holds the rules; touching, it falls to
        // over the shoulder rather than a profile.
        foreach (var gap in new[] { 1.5f, 2f, 3f })
        {
            var scene = new DialogueScene(Worlds.Flat(), null, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
                new TalkingBody(new(gap, 0.5f, 0), 0.5f, new(gap - 0.15f, 1.62f, 0)), []);
            foreach (var shot in new DialogueShot[] { new(DialogueShotKind.Single, Talker.Npc), new(DialogueShotKind.Single, Talker.Player),
                         new(DialogueShotKind.Punch, Talker.Npc), new(DialogueShotKind.Punch, Talker.Player) })
            foreach (var side in new[] { 1, -1 })
            {
                Assert.True(DialogueCamera.TryPlace(scene, side, shot, T, out var at), $"{gap} {shot}");
                var (angle, toward, cover) = DialogueCamera.Measure(scene, shot, at, T);
                Assert.True(angle <= T.SingleAngleMost + 0.5f, $"{gap} {shot}: {angle}");
                Assert.True(toward <= 0.02f, $"{gap} {shot}: the subject toward the listener's side by {toward}");
                Assert.True(cover <= T.SingleSliver, $"{gap} {shot}: the listener covers {cover} at 16:9");
            }
        }
        var touching = new DialogueScene(Worlds.Flat(), null, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
            new TalkingBody(new(1.05f, 0.5f, 0), 0.5f, new(0.9f, 1.62f, 0)), []);
        Assert.Equal(new DialogueShot(DialogueShotKind.OverShoulder, Talker.Player),
            DialogueCamera.Fit(touching, 1, new DialogueShot(DialogueShotKind.Single, Talker.Player), T).Shown);
    }

    [Fact]
    public void AShoutAtTouchingDistanceIsANearerOverTheShoulderThanAnOrdinaryLine()
    {
        var touching = new DialogueScene(Worlds.Flat(), null, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
            new TalkingBody(new(1.05f, 0.5f, 0), 0.5f, new(0.9f, 1.62f, 0)), []);
        var (punched, punchAt) = DialogueCamera.Fit(touching, 1, new DialogueShot(DialogueShotKind.Punch, Talker.Npc), T);
        var (ordinary, ordinaryAt) = DialogueCamera.Fit(touching, 1, new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc), T);
        Assert.Equal(new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc), punched);
        Assert.Equal(punched, ordinary);
        var subject = new Vector3(0.9f, 1.62f, 0);
        Assert.True(Vector3.Distance(punchAt!.Value.Eye, subject) < Vector3.Distance(ordinaryAt!.Value.Eye, subject) - 0.5f);
        // An ordinary line keeps the roomy placing first.
        DialogueCamera.TryPlace(touching, 1, ordinary, T, out _, out var placing);
        Assert.Equal(0, placing);
    }

    [Fact]
    public void AWallSeenFromBehindStillStopsAShot()
    {
        // One-sided, facing away from the line: a sweep out from the focus passes it, the sweep back meets it.
        var world = Worlds.Flat();
        Vector3 a = new(-20, 0, 1.5f), b = new(20, 0, 1.5f), c = new(-20, 4, 1.5f), d = new(20, 4, 1.5f);
        world.Add(Worlds.Chunk(0), [Worlds.Triangle(a, b, c), Worlds.Triangle(c, b, d)], Vector3.Zero);
        var (shown, _) = DialogueCamera.Fit(Scene(world), 1, DialogueShot.TwoShot, T);
        Assert.NotEqual(DialogueShotKind.TwoShot, shown.Kind);
    }

    [Fact]
    public void TheDrawnWorldAndOtherBodiesStopAShot()
    {
        var visible = new VisibleWorld();
        visible.Add(Worlds.Chunk(0), WallAlongX(2.5f).Drawn(), Vector3.Zero);
        Assert.NotEqual(DialogueShotKind.Wide, DialogueCamera.Fit(Scene(Worlds.Flat(), visible), 1, DialogueShot.Wide, T).Shown.Kind);

        DialogueCamera.TryPlace(Scene(Worlds.Flat()), 1, new DialogueShot(DialogueShotKind.Single, Talker.Npc), T, out var single);
        var between = Vector3.Lerp(single.Eye, new Vector3(1.85f, 1.62f, 0), 0.5f);
        var crowded = Scene(Worlds.Flat(), null, new ShotSubject(between, 0.5f));
        Assert.NotEqual(single, DialogueCamera.TryPlace(crowded, 1, new DialogueShot(DialogueShotKind.Single, Talker.Npc), T, out var moved) ? moved : default);
    }

    [Fact]
    public void ACutIsTakenOnANewShotAndTheShotDriftsInSlowly()
    {
        var scene = Scene(Worlds.Flat());
        var script = new ScriptRecord(Script(0x0F00), 1, ScriptMode.Conversation,
            [Line(0, "Hello.", 1, Entity(0x0123)), Line(1, "Hi.", null, Ids.Alaron)]);
        var camera = new FollowCamera(new Vector3(1, 0.5f, 5), new Vector2(0, -1));
        var director = new DialogueCamera(new DialoguePlanner(script, Ids.Alaron));
        var first = new DialoguePage(0, Talker.Npc, "Hello.");
        director.Step(camera, scene, first, "a");
        Assert.True(camera.TakeCut());
        Assert.Equal(DialogueShot.TwoShot, director.Shown);
        var start = camera.Position;
        for (var i = 0; i < 120; i++)
            director.Step(camera, scene, first, "a");
        Assert.False(camera.TakeCut());
        var drifted = Vector3.Distance(start, camera.Position);
        Assert.InRange(drifted, 0.05f, T.DriftMost);
        director.Step(camera, scene, new DialoguePage(1, Talker.Player, "Hi."), "b");
        Assert.True(camera.TakeCut());
        Assert.Equal(new DialogueShot(DialogueShotKind.OverShoulder, Talker.Player), director.Shown);
        Assert.Equal(1, director.Side);
    }

    [Fact]
    public void ANewShotThatComesOutAsTheOneShownKeepsItWithItsDriftAndNoCut()
    {
        // At touching distance no single is clean, so the single of Alaron his skill check wants falls to the over the shoulder he's in.
        var scene = new DialogueScene(Worlds.Flat(), null, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
            new TalkingBody(new(1.05f, 0.5f, 0), 0.5f, new(0.9f, 1.62f, 0)), []);
        var npc = Entity(0x0123);
        var script = new ScriptRecord(Script(0x0F00), 1, ScriptMode.Conversation,
            [Line(0, "Hello.", 1, npc), Line(1, "Hi.", 2, Ids.Alaron), Line(2, "Let me look.", 3, Ids.Alaron),
             Node(3, ScriptNodeKind.If, "", [4, 4], null, new ScriptOp.CheckSkill(RecordIds.Skill(3))), Line(4, "Well?", null, npc)]);
        var camera = new FollowCamera(new Vector3(0.5f, 0.5f, 5), new Vector2(0, -1));
        var director = new DialogueCamera(new DialoguePlanner(script, Ids.Alaron));
        DialoguePage Page(int i) => new(i, i is 1 or 2 ? Talker.Player : Talker.Npc, script.Nodes[i].Text);
        void Show(int page, int ticks)
        {
            for (var i = 0; i < ticks; i++)
                director.Step(camera, scene, Page(page), page);
        }
        Show(0, 120);
        Show(1, 120);
        var shoulder = new DialogueShot(DialogueShotKind.OverShoulder, Talker.Player);
        Assert.Equal(shoulder, director.Shown);
        camera.TakeCut();
        var (from, at) = (camera.Position, director.Base);
        Show(2, 1);
        Assert.Equal(new DialogueShot(DialogueShotKind.Single, Talker.Player), director.Wanted);
        Assert.Equal(shoulder, director.Shown);
        Assert.Equal(at, director.Base);
        Assert.False(camera.TakeCut());
        Assert.InRange(Vector3.Distance(from, camera.Position), 0.0001f, T.DriftSpeed / 60 * 1.1f);
        // It's been up since Alaron's line, so an answer that comes at once is still cut to, and isn't too soon for its own shot.
        Show(2, 10);
        Show(4, 1);
        Assert.True(camera.TakeCut());
        Assert.Equal(shoulder with { Subject = Talker.Npc }, director.Shown);
    }

    [Fact]
    public void TheOriginalsFramingWantedAgainIsNoCut()
    {
        // Walled in on both sides, nothing fits, so every shot comes out as the original's framing.
        var scene = Scene(With(0.3f, -0.3f));
        var script = new ScriptRecord(Script(0x0F00), 1, ScriptMode.Conversation,
            [Line(0, "Hello.", 1, Entity(0x0123)), Line(1, "Hi.", null, Ids.Alaron)]);
        var camera = new FollowCamera(new Vector3(1, 0.5f, 0), new Vector2(0, -1));
        var director = new DialogueCamera(new DialoguePlanner(script, Ids.Alaron));
        for (var i = 0; i < 120; i++)
            director.Step(camera, scene, new DialoguePage(0, Talker.Npc, "Hello."), 0);
        Assert.Null(director.Base);
        Assert.True(camera.TakeCut());
        director.Step(camera, scene, new DialoguePage(1, Talker.Player, "Hi."), 1);
        Assert.Equal(DialogueShotKind.OverShoulder, director.Wanted.Kind);
        Assert.Null(director.Base);
        Assert.False(camera.TakeCut());
    }
}

/// <summary>The enhanced conversation camera's variety by its cosmetic seed (<see cref="DialoguePlanner"/>, the user's ask of Nov 14, 2026).</summary>
public class DialogueVarietyTests
{
    private static readonly RecordId Npc = Entity(0x0123);
    private static readonly RecordId Alaron = Ids.Alaron;
    private static readonly RecordId Who = Ids.MapObject(8, "G01", 3);
    private static readonly ulong[] Seeds = Enumerable.Range(0, 300).Select(i => DialoguePlanner.SeedOf(Who, Script(0x0F00), i)).ToArray();

    private static ScriptRecord Make(params ScriptNode[] nodes) => new(Script(0x0F00), 1, ScriptMode.Conversation, nodes);

    private static List<DialoguePage> Pages(ScriptRecord script) =>
        script.Nodes.Where(n => n.Text.Length > 0).Select(n => new DialoguePage(n.Index, DialoguePlanner.TalkerOf(n.Speaker, Ids.Alaron), n.Text)).ToList();

    private static ScriptRecord Lines(params (RecordId? Speaker, string Text)[] lines) =>
        Make(lines.Select((l, i) => Line(i, l.Text, i + 1 < lines.Length ? i + 1 : null, l.Speaker)).ToArray());

    /// <summary>A town's chatter: two-way talk, short lines and long.</summary>
    private static ScriptRecord Chatter() => Lines((Npc, "Good day to you, traveller, and welcome to our town."), (Alaron, "Thanks."),
        (Npc, "Have you come far?"), (Alaron, "From Gwernia, by the coast road."), (Npc, "A long way."), (Alaron, "It was."),
        (Npc, "Mind the guards at the gate; they're in a foul temper since the raids began."), (Alaron, "I will."), (Npc, "Farewell."));

    [Fact]
    public void TheSameSeedGivesTheSamePlanAndDifferentSeedsDiffer()
    {
        var script = Chatter();
        string Of(ulong s) => string.Join(" ", DialoguePlanner.PlanStyled(script, Ids.Alaron, Pages(script), seed: s));
        var plans = Seeds.Select(Of).ToList();
        Assert.Equal(plans, Seeds.Select(Of));
        Assert.True(plans.Distinct().Count() > 100, $"{plans.Distinct().Count()}");
        // No seed, or variety off, is the unvaried plan.
        var plain = DialoguePlanner.Plan(script, Ids.Alaron, Pages(script));
        Assert.All(Seeds.Take(20), s => Assert.Equal(plain, DialoguePlanner.Plan(script, Ids.Alaron, Pages(script), DialogueTuning.Default.Plain, seed: s)));
        Assert.NotEqual(DialoguePlanner.SeedOf(Who, Script(0x0F00), 0), DialoguePlanner.SeedOf(Who, Script(0x0F00), 1));
    }

    [Fact]
    public void TheDefaultLookIsTheMostLikely()
    {
        var script = Chatter();
        var plans = Seeds.Select(s => DialoguePlanner.Plan(script, Ids.Alaron, Pages(script), seed: s)).ToList();
        var openings = plans.GroupBy(p => p[0]).OrderByDescending(g => g.Count()).ToList();
        Assert.Equal(DialogueShot.TwoShot, openings[0].Key);
        Assert.Contains(openings, g => g.Key == new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc));
        Assert.Contains(openings, g => g.Key == DialogueShot.Wide);
        // The wide opens only a long script.
        var brief = Lines((Npc, "Hello."), (Alaron, "Hi."));
        Assert.DoesNotContain(Seeds.Select(s => DialoguePlanner.Plan(brief, Ids.Alaron, Pages(brief), seed: s)[0]), s => s == DialogueShot.Wide);
        var later = plans.SelectMany(p => p.Skip(1)).ToList();
        Assert.True(later.Count(s => s.Kind == DialogueShotKind.OverShoulder) > later.Count / 2, "over the shoulder stays the usual line");
        Assert.Contains(later, s => s.Kind == DialogueShotKind.Single);
    }

    [Fact]
    public void TheLastOpeningIsntRepeated()
    {
        var script = Chatter();
        foreach (var s in Seeds)
        {
            var planner = new DialoguePlanner(script, Ids.Alaron, seed: s);
            var opening = planner.Openings[0];
            var next = new DialoguePlanner(script, Ids.Alaron, seed: s, last: opening);
            Assert.NotEqual(opening, next.Openings[0]);
            Assert.Equal(planner.Openings.ToHashSet(), next.Openings.ToHashSet());
        }
    }

    [Fact]
    public void TheBeatsShoutsAndRunsHoldUnderEverySeed()
    {
        var battle = Make(Line(0, "Hello.", 1, Npc), Line(1, "Hi.", 2, Alaron), Line(2, "Die.", 3, Npc), Line(3, "", null, null, new ScriptOp.BattleStart()));
        var join = Make(Line(0, "Hello.", 1, Npc), Line(1, "Hi.", 2, Alaron), Line(2, "I'll come along.", 3, Npc),
            Line(3, "", null, null, new ScriptOp.PartyAddMember(Npc)));
        var check = Make(Line(0, "Hello.", 1, Npc), Line(1, "A locked chest.", 2, Npc),
            Node(2, ScriptNodeKind.If, "", [3, 3], null, new ScriptOp.CheckSkill(RecordIds.Skill(3))), Line(3, "Done.", null, Npc));
        var shout = Lines((Npc, "Hello."), (Alaron, "Hi."), (Npc, "Get OUT of here!"), (Alaron, "Fine."), (Npc, "Go!!"));
        var narrator = Lines((Npc, "Hello."), (Alaron, "Hi."), (null, "The wind howls."));
        var tale = Lines(Enumerable.Range(0, 17).Select(i => ((RecordId?)Npc, $"Line {i}.")).Prepend((Alaron, "Tell me.")).ToArray());
        var listener = new DialogueShot(DialogueShotKind.Single, Talker.Player);
        foreach (var s in Seeds)
        {
            Assert.Equal(DialogueShot.Wide, DialoguePlanner.Plan(battle, Ids.Alaron, Pages(battle), seed: s)[2]);
            Assert.Equal(DialogueShot.TwoShot, DialoguePlanner.Plan(join, Ids.Alaron, Pages(join), seed: s)[2]);
            Assert.Equal(listener, DialoguePlanner.Plan(check, Ids.Alaron, Pages(check), seed: s)[1]);
            var shouted = DialoguePlanner.Plan(shout, Ids.Alaron, Pages(shout), seed: s);
            Assert.Equal(new DialogueShot(DialogueShotKind.Punch, Talker.Npc), shouted[2]);
            Assert.Equal(new DialogueShot(DialogueShotKind.Punch, Talker.Npc), shouted[4]);
            Assert.Equal(DialogueShot.TwoShot, DialoguePlanner.Plan(narrator, Ids.Alaron, Pages(narrator), seed: s)[2]);
            // A run's wide at its 3rd line and the listener at its 5th, and the listener never on its last.
            var run = DialoguePlanner.Plan(tale, Ids.Alaron, Pages(tale), seed: s);
            Assert.Equal(DialogueShot.Wide, run[3]);
            Assert.Equal(listener, run[5]);
            Assert.NotEqual(listener, run[17]);
            Assert.Contains(DialogueShot.Wide, run.Skip(6));
            // A page of choices looks at the npc.
            var menu = Pages(shout);
            menu[3] = menu[3] with { Speaker = Talker.Npc, Text = "What will it be?", Choices = 2 };
            Assert.Equal(new DialogueShot(DialogueShotKind.OverShoulder, Talker.Npc), DialoguePlanner.Plan(shout, Ids.Alaron, menu, seed: s)[3]);
        }
    }

    [Fact]
    public void TheMinimumShotHoldsUnderEverySeed()
    {
        var script = Chatter();
        foreach (var s in Seeds)
        {
            // Pages every 30 ticks: within 90 of a cut, a change is only to the two-shot.
            var shots = DialoguePlanner.Plan(script, Ids.Alaron, Pages(script), ticksPerPage: 30, seed: s);
            var cutAt = 0;
            for (var i = 1; i < shots.Count; i++)
            {
                if (shots[i] == shots[i - 1])
                    continue;
                Assert.True((i - cutAt) * 30 >= 90 || shots[i] == DialogueShot.TwoShot, $"seed {s}, page {i}: {shots[i - 1]} to {shots[i]}");
                cutAt = i;
            }
        }
    }

    [Fact]
    public void TheCameraDoesntOpenAsTheLastConversationDidWhereAnotherFits()
    {
        var scene = new DialogueScene(Worlds.Flat(), null, new TalkingBody(new(0, 0.5f, 0), 0.5f, new(0.15f, 1.62f, 0)),
            new TalkingBody(new(2, 0.5f, 0), 0.5f, new(1.85f, 1.62f, 0)), []);
        var script = Chatter();
        DialogueOpening? last = null;
        foreach (var s in Seeds.Take(60))
        {
            var director = new DialogueCamera(new DialoguePlanner(script, Ids.Alaron, seed: s, last: last));
            director.Step(new FollowCamera(new Vector3(1, 0.5f, 5), new Vector2(0, -1)), scene, Pages(script)[0], "a");
            Assert.NotNull(director.Opening);
            Assert.NotEqual(last, director.Opening);
            Assert.Equal(director.Shown, director.Opening!.Value.Shot);
            last = director.Opening;
        }
    }
}
