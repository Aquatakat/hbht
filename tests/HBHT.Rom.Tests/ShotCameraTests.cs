using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Headless;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Setting a composed shot's camera from a view, and a shot made from nothing (docs/systems/editor.md#setting-it-from-the-view), over NA 1.0's import.</summary>
public sealed class ShotCameraTests(Na10Import fixture)
{
    private static readonly RecordId Hut = RecordId.Parse("aidyn:chunk/6/E03");

    private ModSession Session() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("cam", "Cam", "1.0.0", ["aidyn"]));

    /// <summary>A cinematic of one shot in the hut, with two in it, and one who's only there with a companion in the party.</summary>
    private (ModSession Session, RecordId Shot) Peopled()
    {
        var s = Session();
        s.Create(RecordId.Parse("cam:cinematic/try"), name: "Try");
        var (_, shot) = new CinematicEdits(s, RecordId.Parse("cam:cinematic/try")).NewShot(0, Hut, ShotOpening.Of(s.Plugins, Hut));
        s.SetJson(shot, $$"""
            { "id": "{{shot}}", "place": { "chunk": "{{Hut}}" },
              "cast": [
                { "key": "oriana", "entity": "aidyn:entity/0x0236", "path": [ { "tick": 0, "position": [3.2, 0, 3.8] } ] },
                { "key": "walker", "entity": "aidyn:entity/0x023E", "path": [ { "tick": 0, "position": [4.6, 0, 8] }, { "tick": 200, "position": [4.4, 0, 5.2] } ] },
                { "key": "friend", "entity": "hbht:who/companion/1", "path": [ { "tick": 0, "position": [5, 0, 4] } ] } ],
              "camera": { "path": [ { "tick": 1, "position": [2, 2, 2], "aim": [4, 1, 6] } ] } }
            """);
        return (s, shot);
    }

    private static ShotPlay Play(ModSession s, RecordId shot) => s.Plugins.Get<ShotRecord>(shot) is var record ? new ShotPlay(s.Plugins, new ShotStage(s.Plugins, GameState.NewGame(s.Plugins).Save(), record), record) : null!;

    /// <summary>Sets the camera to a view, by the shot's own coordinates, and says what it did, having seen that the tick then shows it.</summary>
    private static ShotKeyPlan Set(ModSession s, RecordId shot, int tick, ShotView view, ShotAimChoice choice = default)
    {
        var play = Play(s, shot);
        view = view with { Eye = view.Eye + play.Stage.Origin, Aim = view.Aim + play.Stage.Origin };
        var aimed = ShotSight.Aimed(play, tick, view, choice);
        var plan = ShotSight.PlanOf(play, tick, view, aimed);
        new ShotEdits(s, shot).Set(plan);
        var shown = Play(s, shot).ViewAt(tick);
        Assert.True(ShotSight.IsLike(plan.Shows, shown), $"{plan.Shows} is to be seen, and {shown} is");
        // The spot is right in the middle of the view it was set from, and whoever's aimed at is where they are.
        if (aimed.Who is null)
            Assert.True(ShotSight.IsLike(view, shown), $"{view} was seen, and {shown} is");
        else
            Assert.Equal(play.Cast.First(a => a.Key == aimed.Who).AimAt(tick), shown.Aim);
        Assert.True(Vector3.Distance(view.Eye, shown.Eye) < 1e-3f);
        return plan;
    }

    private static ShotView View(float x, float y, float z, float ax, float ay, float az, float fov = 45, float roll = 0) => new(new Vector3(x, y, z), new Vector3(ax, ay, az), fov, roll);

    /// <summary>Views from all over, on ticks between and on other keys, each then shown to a hair, whatever the keys about it are.</summary>
    [Fact]
    public void ATickShowsTheViewItWasSetFrom()
    {
        var (s, shot) = Peopled();
        var random = new Random(5);
        float Any(float least, float most) => least + (float)random.NextDouble() * (most - least);
        foreach (var tick in new[] { 1, 297, 120, 60, 121, 60, 200, 1, 119 })
        {
            Set(s, shot, tick, View(Any(1, 7), Any(1, 3), Any(1, 7), Any(1, 7), Any(0, 2), Any(1, 7), Any(20, 80), Any(-20, 20)), new ShotAimChoice(IsSpot: true));
            if (tick == 60)
                new ShotEdits(s, shot).SetWay(60, ShotKeyWay.Cut);
            if (tick == 121)
                new ShotEdits(s, shot).SetWay(121, ShotKeyWay.Steady);
        }
        Assert.Equal([1, 60, 119, 120, 121, 200, 297], s.Plugins.Get<ShotRecord>(shot).Camera.Path.Select(k => k.Tick));
        Assert.True(s.Plugins.Get<ShotRecord>(shot).Camera.Path.First(k => k.Tick == 60).Cut);
    }

    /// <summary>A key says only what's another than it was: a change of lens alone leaves the way the camera goes as it was.</summary>
    [Fact]
    public void AKeySaysOnlyWhatChanges()
    {
        var (s, shot) = Peopled();
        Set(s, shot, 200, View(6, 2, 2, 4, 1, 6));
        var before = Play(s, shot);
        var there = before.ViewAt(100);
        var local = there with { Eye = there.Eye - before.Stage.Origin, Aim = there.Aim - before.Stage.Origin };
        var lens = Set(s, shot, 100, local with { Fov = 25 });
        Assert.Equal((null, null, null, 25f, null), (lens.Position, lens.Aim, lens.AimAt, lens.Fov, lens.Roll));
        var after = Play(s, shot);
        Assert.All(Enumerable.Range(1, 250), t => Assert.Equal((before.ViewAt(t).Eye, before.ViewAt(t).Aim), (after.ViewAt(t).Eye, after.ViewAt(t).Aim)));

        // Left as it is, a new key holds it there, and one that's there already is no change.
        var held = Set(s, shot, 150, after.ViewAt(150) is var v ? v with { Eye = v.Eye - after.Stage.Origin, Aim = v.Aim - after.Stage.Origin } : default);
        Assert.True(held is { IsHeld: true, Position: not null, Aim: not null, Fov: not null, Roll: null });
        var now = Play(s, shot).ViewAt(150);
        Assert.False(Set(s, shot, 150, now with { Eye = now.Eye - after.Stage.Origin, Aim = now.Aim - after.Stage.Origin }).IsChange);
    }

    /// <summary>A key at the tick is changed and no other's made, and goes on saying what it did; one at the shot's start, which no picture shows, comes to its first.</summary>
    [Fact]
    public void AKeyThatsThereIsChanged()
    {
        var (s, shot) = Peopled();
        Set(s, shot, 100, View(6, 2, 2, 4, 1, 6, 30));
        var turned = Set(s, shot, 100, View(6, 2, 2, 1, 1, 3, 30), new ShotAimChoice(IsSpot: true));
        Assert.Equal((100, null, null), (turned.Was, turned.Position, turned.Fov));
        var key = s.Plugins.Get<ShotRecord>(shot).Camera.Path.Single(k => k.Tick == 100);
        Assert.Equal((new Vector3(6, 2, 2), 30f), (key.Position!.Value, key.Fov!.Value));

        new ShotEdits(s, shot).Move(1, 0);
        var first = Set(s, shot, 1, View(3, 2, 2, 1, 1, 3));
        Assert.Equal((1, 0), (first.Tick, first.Was));
        Assert.Equal([1, 100], s.Plugins.Get<ShotRecord>(shot).Camera.Path.Select(k => k.Tick));
    }

    /// <summary>Someone near the middle of the view is who it's aimed at, whom it then follows; the author can have the spot, or anyone.</summary>
    [Fact]
    public void ItsAimedAtWhoeverIsInTheMiddle()
    {
        var (s, shot) = Peopled();
        var play = Play(s, shot);
        var eyes = play.Cast[1].AimAt(60) - play.Stage.Origin;
        var view = View(2, 1.7f, 2, eyes.X + 0.05f, eyes.Y - 0.05f, eyes.Z);
        Assert.Equal("walker", Set(s, shot, 60, view).AimAt);
        var after = Play(s, shot);
        Assert.All(new[] { 60, 130, 250 }, t => Assert.Equal(after.Cast[1].AimAt(t), after.ViewAt(t).Aim));

        var spot = Set(s, shot, 60, view, new ShotAimChoice(IsSpot: true));
        Assert.True(spot is { AimAt: null, Aim: not null });
        Assert.Null(s.Plugins.Get<ShotRecord>(shot).Camera.Path.Single(k => k.Tick == 60).AimAt);
        Assert.Equal("oriana", Set(s, shot, 60, view, new ShotAimChoice(Who: "oriana")).AimAt);
        Assert.Null(s.Plugins.Get<ShotRecord>(shot).Camera.Path.Single(k => k.Tick == 60).Aim);
        // As it is, it goes on following her.
        var now = Play(s, shot).ViewAt(90);
        Assert.Equal("oriana", ShotSight.Aimed(Play(s, shot), 90, now).Who);
        Assert.Equal("Changes the key at 1.0 s: place, aimed at Oriana", new ShotKeyPlan(60, 60, Vector3.One, null, "oriana", null, null, false, now).Says(_ => "Oriana"));
    }

    /// <summary>A key that's aimed at someone who isn't there is passed over, and marked; set from a view it's gone by again, and shows it. No one who isn't there is found in the middle.</summary>
    [Fact]
    public void AKeyAimedAtSomeoneAbsentIsSetAgain()
    {
        var (s, shot) = Peopled();
        Set(s, shot, 200, View(6, 2, 2, 4, 1, 6));
        s.Edit("Look at a friend", mod => mod.Change(shot, r => ((JsonArray)r["camera"]!["path"]!).Insert(1,
            JsonNode.Parse("""{ "tick": 100, "position": [7, 1, 7], "aimAt": "friend", "fov": 20, "cut": true }"""))));
        var play = Play(s, shot);
        Assert.False(play.Cast[2].IsThere);
        var keys = new ShotKeys(play.Shot, 0, 297, who => play.Cast.First(a => a.Key == who).IsThere);
        Assert.Equal(ShotKeyFault.PassedOver, keys.At(100)!.Fault);
        Assert.Equal((45f, false), (play.ViewAt(100).Fov, play.Followed.Any(k => k.Tick == 100)));
        var friend = play.Cast[2].AimAt(100) - play.Stage.Origin;
        Assert.Null(ShotSight.Aimed(play, 100, View(2, 1.7f, 2, friend.X, friend.Y, friend.Z) is var v ? v with { Eye = v.Eye + play.Stage.Origin, Aim = v.Aim + play.Stage.Origin } : default).Who);

        Set(s, shot, 100, View(3, 2, 2, 1, 1, 6));
        var key = s.Plugins.Get<ShotRecord>(shot).Camera.Path.Single(k => k.Tick == 100);
        Assert.Equal((null, 45f, true), (key.AimAt, key.Fov!.Value, key.Cut));
    }

    /// <summary>Another camera over the same stage and cast is what the shot made afresh with it is, on every tick, and takes no time to speak of.</summary>
    [Fact]
    public void AnotherCameraNeedsNoOtherStage()
    {
        var (s, shot) = Peopled();
        var play = Play(s, shot);
        Set(s, shot, 100, View(6, 2, 2, 4, 1, 6, 30), new ShotAimChoice(Who: "walker"));
        var again = play.WithCamera(s.Plugins.Get<ShotRecord>(shot).Camera);
        var fresh = Play(s, shot);
        Assert.Same(play.Stage, again.Stage);
        Assert.Same(play.Cast, again.Cast);
        Assert.All(Enumerable.Range(0, 298), t => Assert.Equal(fresh.ViewAt(t), again.ViewAt(t)));
    }

    /// <summary>The way it goes and its handles from outside: cut in two where it's cut, with each key where it is.</summary>
    [Fact]
    public void FromOutsideItsKeysAreHandlesOnItsWay()
    {
        var (s, shot) = Peopled();
        Set(s, shot, 100, View(6, 2, 2, 4, 1, 6));
        Set(s, shot, 150, View(6, 2, 7, 4, 1, 6));
        new ShotEdits(s, shot).SetWay(150, ShotKeyWay.Cut);
        Set(s, shot, 250, View(2, 2, 7, 4, 1, 6));
        var play = Play(s, shot);
        var diagram = new ShotDiagram(play, new ShotKeys(play.Shot, 0, 297, _ => true));
        Assert.Equal([1, 100, 150, 250], diagram.Handles.Select(h => h.Tick));
        Assert.Equal(2, diagram.Ways.Count);
        foreach (var (way, from, to) in new[] { (diagram.Ways[0], 1, 100), (diagram.Ways[1], 150, 250) })
            Assert.Equal((play.ViewAt(from).Eye, play.ViewAt(to).Eye), (way[0], way[^1]));
        // Seen from straight above, a pixel for a hundredth.
        Vector2? Seen(Vector3 at) => new Vector2(at.X - play.Stage.Origin.X, at.Z - play.Stage.Origin.Z) * 100;
        Assert.Equal(100, diagram.At(new Vector2(605, 203), Seen, null, 0)!.Tick);
        Assert.Null(diagram.At(new Vector2(640, 203), Seen, null, 0));
    }

    /// <summary>
    /// Wherever it is, a new shot's camera has something to see from the first moment: things about it, and neither a wall in its face nor nothing at all.
    /// </summary>
    [Theory]
    [InlineData("aidyn:chunk/6/E03")]
    [InlineData("aidyn:chunk/6/E01")]
    [InlineData("aidyn:chunk/0/I08")]
    [InlineData("aidyn:chunk/0/P17")]
    [InlineData("aidyn:chunk/8/C05")]
    [InlineData("aidyn:scene/0x2218")]
    public void ANewShotOpensOnSomething(string place)
    {
        var s = Session();
        var view = ShotOpening.Of(s.Plugins, RecordId.Parse(place));
        Assert.True(Vector3.Distance(view.Eye, view.Aim) is > 0.5f and < 1000, view.ToString());
        if (RecordId.Parse(place).Type == RecordTypes.Scene)
            return;
        s.Create(RecordId.Parse("cam:cinematic/try"), name: "Try");
        var (_, shot) = new CinematicEdits(s, RecordId.Parse("cam:cinematic/try")).NewShot(0, RecordId.Parse(place), view);
        var play = Play(s, shot);
        var seen = play.ViewAt(1);
        var ahead = Vector3.Normalize(seen.Aim - seen.Eye);
        var right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY));
        var off = Enumerable.Range(-2, 5).Select(i => play.Stage.HitFrom(seen.Eye, Vector3.Normalize(ahead + right * 0.2f * i - Vector3.UnitY * 0.15f))).ToList();
        Assert.True(off.Count(f => f is > 1 and < 60) >= 4, $"{view}: {string.Join(" ", off)}");
        // Under the sky there's some of it to see, and no cliff in the way.
        if (play.Stage.HitFrom(seen.Eye, Vector3.UnitY) is null)
            Assert.Contains(Enumerable.Range(-2, 5), i => play.Stage.HitFrom(seen.Eye, Vector3.Normalize(ahead + right * 0.2f * i + Vector3.UnitY * 0.4f)) is null or > 15);
        // Someone could stand there.
        Assert.InRange(play.Stage.HitFrom(seen.Eye, -Vector3.UnitY) ?? 0, 1, 3);
    }

    /// <summary>
    /// A cinematic, its flag and a shot in Oriana's hut made from nothing, its camera set by three keys with a cut among them, plays through in the game's own player, each key showing its view on its tick, and checking finds
    /// nothing wrong with it.
    /// </summary>
    [Fact]
    public void AShotMadeFromNothingPlaysInTheGame()
    {
        var s = Session();
        var id = RecordId.Parse("cam:cinematic/try");
        s.Create(id, name: "Try");
        var edits = new CinematicEdits(s, id);
        edits.MakeFlag();
        var steps = 0;
        s.Changed += _ => steps++;
        var (at, shot) = edits.NewShot(0, Hut, ShotOpening.Of(s.Plugins, Hut));
        Assert.Equal((0, 1), (at, steps));
        Assert.Empty(s.Plugins.Get<ShotRecord>(shot).Cast);
        Assert.Equal(1, s.Plugins.Get<ShotRecord>(shot).Camera.Path.Single().Tick);
        Set(s, shot, 100, View(6, 2, 2, 4, 1, 6));
        Set(s, shot, 180, View(2, 1.5f, 6, 5, 1, 3, 30));
        new ShotEdits(s, shot).SetWay(180, ShotKeyWay.Cut);
        Assert.True(s.CheckRest().IsClean, s.Check.Report.Describe());

        var play = Play(s, shot);
        Assert.True(play.CutsAt(180));
        var host = HeadlessHost.NewGame(s.Plugins, new HeadlessOptions(SkipCinematics: false));
        Assert.Equal(HostRun.Done, host.RunUntilControl(60_000));
        host.Session.PlayCinematic(s.Plugins.Get<CinematicRecord>(id), fromTheatre: false);
        var seen = new HashSet<int>();
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            if (h.Session.Cinematic is not { Player: var player })
                return true;
            if (player.Drew)
                seen.Add(player.Time - 1);
            return false;
        }, 2_000));
        Assert.Equal(Enumerable.Range(1, CinematicEdits.ShotLength - 3), seen.Order());
        Assert.True(host.Session.Game.Flags.IsSet(s.Plugins.Get<CinematicRecord>(id).Done));

        // Undone, there's neither the shot nor its place in the cinematic.
        while (s.Mod!.Undoable is { } what && !what.StartsWith("Add a shot", StringComparison.Ordinal))
            s.Undo();
        s.Undo();
        Assert.False(s.Plugins.Contains(shot));
        Assert.Empty(CinematicEdits.Read(s.Plugins.GetJson(id))!.Shots);
    }
}
