using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Making a composed shot's cast (docs/systems/editor.md#a-composed-shots-cast) with actors that walk and gesture, over NA 1.0's import: what each edit has the shot show.</summary>
public sealed class ShotCastPlayTests(Na10Import fixture)
{
    private const int Last = 297;

    private static readonly RecordId Hut = RecordId.Parse("aidyn:chunk/6/E03"), Shamsuk = RecordId.Parse("aidyn:entity/0x023E"), Oriana = RecordId.Parse("aidyn:entity/0x0236"), Talk = RecordId.Parse("aidyn:request/4"),
        Leader = RecordId.Parse("hbht:who/leader"), Second = RecordId.Parse("hbht:who/companion/1"), Lamp = RecordId.Parse("aidyn:scene/0x2218");

    private static readonly Vector3 Door = new(4.6f, 0, 7.5f), Table = new(4.4f, 0, 5.2f), Floor = new(4.4f, 0, 6.4f);

    /// <summary>A shot of the hut with nobody in it, whose camera is still.</summary>
    private (ModSession Session, ShotEdits Edits) Empty()
    {
        var s = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("cast", "Cast", "1.0.0", ["aidyn"]));
        s.Create(RecordId.Parse("cast:cinematic/try"), name: "Try");
        var (_, shot) = new CinematicEdits(s, RecordId.Parse("cast:cinematic/try")).NewShot(0, Hut, ShotOpening.Of(s.Plugins, Hut));
        return (s, new ShotEdits(s, shot));
    }

    private static ShotRecord Record(ModSession s, ShotEdits edits) => s.Plugins.Get<ShotRecord>(edits.Shot);

    private static ShotPlay Play(ModSession s, ShotEdits edits) => Record(s, edits) is var record ? new ShotPlay(s.Plugins, new ShotStage(s.Plugins, GameState.NewGame(s.Plugins).Save(), record), record) : null!;

    private static ShotCast Lanes(ModSession s, ShotEdits edits) => new(s.Plugins, Record(s, edits), 0, Last, ScriptCast.Of(GameState.NewGame(s.Plugins)));

    private static string Look(ShotPlay play, int tick) => $"{play.ViewAt(tick)}\n{string.Join("\n", play.Cast.Where(a => a.IsThere).Select(a => $"{a.Key} {a.At(tick)}"))}";

    /// <summary>The shot brought up to date is the one made afresh, and any tick of it gone straight to is what playing to it shows. Whoever wasn't changed is who they were.</summary>
    private static ShotPlay IsAsMadeAfresh(ModSession s, ShotEdits edits, ShotPlay before, params string[] changed)
    {
        var (now, afresh) = (before.With(s.Plugins, Record(s, edits)), Play(s, edits));
        var played = Enumerable.Range(0, Last + 1).Select(t => Look(afresh, t)).ToList();
        foreach (var tick in new Random(4).GetItems(Enumerable.Range(0, Last + 1).ToArray(), 40))
            Assert.Equal(played[tick], Look(now, tick));
        Assert.All(now.Cast.Where(a => !changed.Contains(a.Key)), a => Assert.Same(before.Cast.Single(b => b.Key == a.Key), a));
        Assert.All(now.Cast.Where(a => changed.Contains(a.Key)), a => Assert.DoesNotContain(a, before.Cast));
        return now;
    }

    private static Vector3 At(ShotPlay play, string who, int tick) => play.Cast.Single(a => a.Key == who).At(tick).Feet - play.Stage.Origin;

    private static bool IsNear(Vector3 a, Vector3 b, float by = 0.01f) => new Vector2(a.X - b.X, a.Z - b.Z).Length() <= by;

    private static ShotGoPlan Go(ShotEdits edits, ShotPlay play, string who, int tick, Vector3 to, ShotGoWay way)
    {
        var plan = ShotGo.PlanOf(play, who, tick, to + play.Stage.Origin, way, Last);
        edits.Go([plan]);
        return plan;
    }

    [Fact]
    public void SomeonePutInIsThereAndFacesTheCamera()
    {
        var (s, edits) = Empty();
        var play = Play(s, edits);
        foreach (var (what, at) in new[] { (Oriana, new Vector3(3.2f, 0, 3.8f)), (Leader, Table), (Lamp, new Vector3(2, 0, 2)), (Second, Door) })
        {
            var who = edits.Add(what, at, -Vector2.UnitY);
            play = IsAsMadeAfresh(s, edits, play, who);
        }
        Assert.Equal(["oriana", "leader"], play.Cast.Take(2).Select(a => a.Key));
        var there = play.Cast[0].At(1);
        Assert.True(IsNear(there.Feet - play.Stage.Origin, new Vector3(3.2f, 0, 3.8f)) && Vector2.Distance(there.Heading, -Vector2.UnitY) < 1e-4f);
        // A new game's party is of one, so whoever's second isn't there, and their lane says so.
        var lane = Lanes(s, edits).Of("companion_1")!;
        Assert.False(play.Cast[3].IsThere || lane.IsThere);
        Assert.True(lane.Says(ShotCastPart.Member, 0, "Companion", id => "").IsWrong);
        Assert.DoesNotContain("cast:shot", s.Plugins.ValidateHeld(unread: false) is { IsClean: false } report ? report.Describe() : "", StringComparison.Ordinal);
    }

    /// <summary>Sent somewhere, they stand till the tick, walk at their own pace and are there when it says; and sent elsewhere on the way, they go on from where they've got to.</summary>
    [Fact]
    public void TheySetOffAndGetThere()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Shamsuk, Door, Vector2.UnitY);
        edits.Add(Oriana, new Vector3(3.2f, 0, 3.8f), Vector2.UnitY);
        var play = Play(s, edits);
        var plan = Go(edits, play, who, 60, Table, ShotGoWay.SetOff);
        Assert.Equal((ShotPace.Own, false), (plan.Walk!.Fit, plan.Walk.IsRun));
        play = IsAsMadeAfresh(s, edits, play, who);
        Assert.True(IsNear(At(play, who, 60), Door) && IsNear(At(play, who, plan.Mark), Table) && !IsNear(At(play, who, plan.Mark - 20), Table, 0.05f));
        var walk = Assert.Single(Lanes(s, edits).Of(who)!.Actor.Walks);
        Assert.Equal((60, plan.Mark), (walk.From, walk.To));
        Assert.InRange(walk.Pace, walk.Walk * 0.95f, walk.Walk * 1.05f);

        var half = (60 + plan.Mark) / 2;
        var on = At(play, who, half);
        var turned = Go(edits, play, who, half, new Vector3(3, 0, 7), ShotGoWay.SetOff);
        Assert.Equal([plan.Mark], turned.Gone);
        play = IsAsMadeAfresh(s, edits, play, who);
        Assert.True(IsNear(At(play, who, half), on, 0.05f) && IsNear(At(play, who, turned.Mark), new Vector3(3, 0, 7)));
        Assert.Equal([1, 60, half, turned.Mark], Record(s, edits).Cast[0].Path.Select(k => k.Tick));
    }

    [Fact]
    public void TheyreThereByATickOrAtOnce()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Shamsuk, Door, Vector2.UnitY);
        var play = Play(s, edits);
        var by = Go(edits, play, who, 250, Table, ShotGoWay.ThereBy);
        play = IsAsMadeAfresh(s, edits, play, who);
        Assert.True(by.Walk!.From > 1 && by.Walk.Fit == ShotPace.Own);
        Assert.True(IsNear(At(play, who, by.Walk.From), Door) && IsNear(At(play, who, 250), Table));

        // In the middle of that way: they go as far as they'd have come, and on from the new place.
        var middle = (by.Walk.From + 250) / 2;
        var till = At(play, who, middle - 1);
        Go(edits, play, who, middle, new Vector3(3, 0, 7), ShotGoWay.AtOnce);
        play = IsAsMadeAfresh(s, edits, play, who);
        Assert.True(IsNear(At(play, who, middle - 1), till, 0.05f) && IsNear(At(play, who, middle), new Vector3(3, 0, 7)) && IsNear(At(play, who, 250), Table));

        // On the first picture it's where they are from the start.
        Assert.True(Go(edits, play, who, 1, new Vector3(5, 0, 7.5f), ShotGoWay.AtOnce).IsStart);
        Assert.True(IsNear(At(Play(s, edits), who, 1), new Vector3(5, 0, 7.5f)));
        Assert.False(ShotGo.PlanOf(Play(s, edits), who, 1, new Vector3(5, 0, 7.5f) + play.Stage.Origin, ShotGoWay.AtOnce, Last).IsChange);
    }

    /// <summary>Wherever and whenever they're sent, one after another, each does what it said.</summary>
    [Fact]
    public void EachPlanDoesWhatItSays()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Shamsuk, Door, Vector2.UnitY);
        var random = new Random(8);
        for (var i = 0; i < 60; i++)
        {
            var play = Play(s, edits);
            var (tick, to, way) = (random.Next(1, Last), new Vector3(3 + random.NextSingle() * 2.5f, 0, 5 + random.NextSingle() * 3), (ShotGoWay)random.Next(3));
            var plan = Go(edits, play, who, tick, to, way);
            var now = Play(s, edits);
            if (!plan.IsChange)
                continue;
            Assert.True(IsNear(At(now, who, plan.Mark), to), $"{i}: {way} at {tick}: {plan.Says("They")}");
            // Till then, or till they'd have to set off for it, nothing's otherwise.
            var same = way == ShotGoWay.ThereBy ? 0 : tick - 1;
            if (!plan.IsStart && same > 0)
                Assert.True(IsNear(At(now, who, same), At(play, who, same), 0.1f), $"{i}: {way} at {tick}: before it, {At(now, who, same)} for {At(play, who, same)}, by {plan}");
            Assert.Equal(Record(s, edits).Cast[0].Path.Select(k => k.Tick).Distinct().Order(), Record(s, edits).Cast[0].Path.Select(k => k.Tick));
        }
    }

    [Fact]
    public void AWalkThatSuitsNeitherPaceIsSaidAndSet()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Leader, Door, Vector2.UnitY);
        Go(edits, Play(s, edits), who, 10, Table, ShotGoWay.SetOff);
        var mark = Record(s, edits).Cast[0].Path[^1].Tick;
        edits.SetCue(who, mark + 10, Talk, ShotCueMode.Once);
        edits.Move(who, ShotCastPart.Mark, mark, 290);
        var lane = Lanes(s, edits).Of(who)!;
        var walk = lane.Mark(290)!.Walk!;
        Assert.Equal(ShotPace.Slow, walk.Fit);
        var (says, isWrong) = lane.Says(ShotCastPart.Mark, 290, "Alaron", id => "");
        Assert.True(isWrong);
        Assert.Contains($"a walk takes {CinematicTimeline.Seconds(walk.TicksAt(walk.Walk))}", says, StringComparison.Ordinal);
        var to = edits.SetPace(who, walk, walk.Walk);
        Assert.InRange(to, mark - 2, mark + 2);
        Assert.Equal(ShotPace.Own, Lanes(s, edits).Of(who)!.Mark(to)!.Walk!.Fit);
        // And at a run, which they then have the steps of.
        edits.SetPace(who, Lanes(s, edits).Of(who)!.Mark(to)!.Walk!, walk.Run);
        Assert.True(Assert.Single(Lanes(s, edits).Of(who)!.Marks, m => m.Walk is not null).Walk is { IsRun: true, Fit: ShotPace.Own });
    }

    /// <summary>A cue that the next cuts short says by how much, one that goes on over a walk says so, and one they've no animation for is told of.</summary>
    [Fact]
    public void ACueSaysWhatsInItsWay()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Leader, Door, Vector2.UnitY);
        edits.SetCue(who, 20, Talk, ShotCueMode.Once);
        var length = Assert.Single(Lanes(s, edits).Of(who)!.Cues).Length!.Value;
        Assert.InRange(length, 10, 250);
        Assert.Equal(ShotCueFault.None, Lanes(s, edits).Of(who)!.Cues[0].Fault);
        edits.SetCue(who, 20 + length / 2, RecordId.Parse("aidyn:request/6"), ShotCueMode.Once);
        var cut = Lanes(s, edits).Of(who)!.Cues[0];
        Assert.Equal((ShotCueFault.Short, 20 + length / 2, 20 + length / 2), (cut.Fault, cut.By, cut.End));
        edits.Remove(who, ShotCastPart.Cue, 20 + length / 2);
        // One that the shot ends before the end of says so, and its bar stops there.
        edits.SetCue(who, Last - 5, Talk, ShotCueMode.Once);
        var late = Lanes(s, edits).Of(who)!;
        Assert.True(late.Cues[^1].End <= Last + 1);
        Assert.Contains("before it's over", late.Says(ShotCastPart.Cue, Last - 5, "Alaron", id => "Talk").Text, StringComparison.Ordinal);
        edits.Remove(who, ShotCastPart.Cue, Last - 5);
        edits.SetMode(who, 20, ShotCueMode.Repeated);
        Go(edits, Play(s, edits), who, 200, Table, ShotGoWay.SetOff);
        Assert.Equal((ShotCueFault.OnTheWay, 200), (Lanes(s, edits).Of(who)!.Cues[0].Fault, Lanes(s, edits).Of(who)!.Cues[0].By));
        // Standing again before it ends it.
        edits.SetCue(who, 190, RecordId.Parse("aidyn:request/0"), ShotCueMode.Once);
        Assert.All(Lanes(s, edits).Of(who)!.Cues, c => Assert.Equal(ShotCueFault.None, c.Fault));
    }

    /// <summary>What's offered to do is what the actor has an animation for, each with its own words, and all of it plays.</summary>
    [Fact]
    public void WhatsOfferedIsWhatTheyCanDo()
    {
        var (s, edits) = Empty();
        foreach (var what in new[] { Leader, Shamsuk, Oriana, Lamp })
        {
            var who = edits.Add(what, Table, Vector2.UnitY);
            var lane = Lanes(s, edits).Of(who)!;
            var choices = ShotCues.Of(s.Catalog, lane);
            Assert.NotEmpty(choices);
            Assert.All(choices, c => Assert.True(c.Name.Length > 0 && c.What.Length > 0 && (c.Length > 0 || c.Id.ToString() == "aidyn:request/0"), $"{who}: {c}"));
            Assert.Equal(choices.Count, choices.Select(c => c.Id).Distinct().Count());
            edits.SetCue(who, 50, choices[0].Id, choices[0].Mode);
            Assert.Equal(ShotCueFault.None, Assert.Single(Lanes(s, edits).Of(who)!.Cues).Fault);
            var play = Play(s, edits);
            Assert.NotEqual(play.Cast[^1].At(49) with { Clock = 0 }, play.Cast[^1].At(60) with { Clock = 0 });
        }
        Assert.Contains(ShotCues.Of(s.Catalog, Lanes(s, edits).Of("leader")!), c => c.Id == Talk);
    }

    /// <summary>What they'd do is looked at from somewhere they're seen from, in the hut as well, whose walls are near.</summary>
    [Fact]
    public void TheyreSeenFromInFront()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Leader, Floor, Vector2.UnitY);
        var play = Play(s, edits);
        var view = ShotCues.InFront(play, who, 20);
        var way = view.Aim - view.Eye;
        Assert.InRange(way.Length(), 0.8f, 8);
        Assert.True((play.Stage.HitFrom(view.Eye, Vector3.Normalize(way)) ?? 99) is var hit && hit > way.Length() - 0.05f, $"{view.Eye - play.Stage.Origin} {view.Aim - play.Stage.Origin} {hit}");
    }

    /// <summary>Several go together as they stand, each by a walk of their own, in one step.</summary>
    [Fact]
    public void SeveralKeepAsTheyStand()
    {
        var (s, edits) = Empty();
        var whos = new[] { edits.Add(Shamsuk, new Vector3(4.2f, 0, 7.4f), Vector2.UnitY), edits.Add(Oriana, new Vector3(5, 0, 7.6f), Vector2.UnitY) };
        var play = Play(s, edits);
        var plans = ShotGo.PlanOf(play, whos, 30, new Vector3(4.2f, 0, 5.6f) + play.Stage.Origin, ShotGoWay.SetOff, Last);
        edits.Go(plans);
        play = IsAsMadeAfresh(s, edits, play, whos);
        Assert.True(IsNear(At(play, whos[0], plans[0].Mark), new Vector3(4.2f, 0, 5.6f)) && IsNear(At(play, whos[1], plans[1].Mark), new Vector3(5, 0, 5.8f)));

        // By their marks from outside, over the floor.
        var ground = new HBHT.Core.Movement.MapGround(s.Plugins, s.Plugins.Get<MapSetRecord>(RecordId.Parse("aidyn:mapset/6")));
        ground.AddAbout(play.Stage.Origin + Table);
        var diagram = new ShotDiagram(play, new ShotKeys(Record(s, edits), 0, Last, _ => true));
        var move = new ShotCastMove(ground, [.. whos.Select((w, i) => diagram.Of(w).Handles.Single(h => h.Tick == plans[i].Mark))], _ => true);
        move.Across(Vector3.UnitZ, 0.3f, 0);
        Assert.Equal((true, null), (move.HasMoved, move.Held));
        edits.Put(move.Puts(play.Stage.Origin));
        s.Undo();
        Assert.True(IsNear(At(Play(s, edits), whos[1], plans[1].Mark), new Vector3(5, 0, 5.8f)));
        s.Redo();
        play = IsAsMadeAfresh(s, edits, play, whos);
        Assert.True(IsNear(At(play, whos[0], plans[0].Mark) - At(play, whos[1], plans[1].Mark), new Vector3(-0.8f, 0, -0.2f)));
        Assert.Equal(0.3f, Vector3.Distance(At(play, whos[0], plans[0].Mark), new Vector3(4.2f, 0, 5.6f)), 0.02f);
    }

    /// <summary>The way that's drawn is the way they go.</summary>
    [Fact]
    public void TheWayThatsDrawnIsTheWayTheyGo()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Shamsuk, Door, Vector2.UnitY);
        var plan = Go(edits, Play(s, edits), who, 30, Table, ShotGoWay.SetOff);
        var play = Play(s, edits);
        var way = Assert.Single(play.Cast[0].Ways(Last));
        for (var tick = 30; tick <= plan.Mark; tick += 7)
        {
            var at = play.Cast[0].At(tick).Feet;
            Assert.True(way.Zip(way.Skip(1)).Min(p => Off(at, p.First, p.Second)) < 0.12f, $"{tick}");
        }

        static float Off(Vector3 at, Vector3 a, Vector3 b) => Vector3.Distance(at, Vector3.Lerp(a, b, Math.Clamp(Vector3.Dot(at - a, b - a) / Math.Max(1e-6f, (b - a).LengthSquared()), 0, 1)));
    }

    /// <summary>What's looked at on the floor is the spot, and at a wall, the floor before it, clear of whoever stands there.</summary>
    [Fact]
    public void ASpotIsOnTheFloor()
    {
        var (s, edits) = Empty();
        edits.Add(Oriana, Floor, Vector2.UnitY);
        var play = Play(s, edits);
        var eye = play.Stage.Origin + new Vector3(4.4f, 1.8f, 8);
        var spot = ShotGo.SpotOf(play.Stage, eye, play.Stage.Origin + Floor - eye, 0)!.Value;
        Assert.True(IsNear(spot - play.Stage.Origin, Floor, 0.05f), $"{spot - play.Stage.Origin}");
        Assert.True(MathF.Abs(spot.Y - play.Stage.Origin.Y) < 0.1f);
        var clear = ShotGo.ClearOf(play, 1, spot, eye);
        Assert.InRange(Vector3.Distance(clear, spot), 0.7f, 1.5f);
        foreach (var way in new[] { new Vector3(0, 0.05f, 1), new Vector3(1, 0.1f, 0), new Vector3(-1, 0, -0.3f) })
        {
            if (ShotGo.SpotOf(play.Stage, eye, way, 0) is { } before)
                Assert.True(MathF.Abs(before.Y - play.Stage.GroundAt(before)!.Value) < 0.01f);
        }
    }

    [Fact]
    public void WhatsHeldIsInTheHand()
    {
        var (s, edits) = Empty();
        var who = edits.Add(Shamsuk, Table, Vector2.UnitY);
        var play = Play(s, edits);
        edits.SetHold(who, 40, RecordId.Parse("aidyn:item/0x0710"));
        edits.SetHold(who, 90, null);
        play = IsAsMadeAfresh(s, edits, play, who);
        Assert.Equal([false, true, true, false], new[] { 39, 40, 89, 90 }.Select(t => play.Cast[0].At(t).Held is not null));
    }
}
