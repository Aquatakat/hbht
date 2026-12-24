using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>What a composed shot's shakes do to what's seen, and what they stay out of (docs/systems/cinematics.md#a-camera-that-shakes), over NA 1.0's import.</summary>
public sealed class ShotShakePlayTests(Na10Import fixture)
{
    private static readonly RecordId Hut = RecordId.Parse("aidyn:chunk/6/E03"), Shot = RecordId.Parse("cam:shot/hut"), Crane = RecordId.Parse("cam:cameramove/crane");

    private const string Path = """{ "tick": 1, "position": [2, 2, 2], "aim": [4, 1, 6] }, { "tick": 100, "position": [6, 1.2, 4], "fov": 25, "roll": 12 }, { "tick": 150, "position": [3, 1, 9], "aim": [4, 1, 6], "cut": true }""";

    private ModSession Session(string shakes = """{ "tick": 20, "length": 180, "strength": 5, "speed": 2 }""", string path = Path)
    {
        var s = ModSession.New(System.IO.Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("cam", "Cam", "1.0.0", ["aidyn"]));
        s.Create(Shot);
        s.SetJson(Shot, $$"""{ "id": "{{Shot}}", "place": { "chunk": "{{Hut}}" }, "camera": { "path": [ {{path}} ], "shakes": [ {{shakes}} ] } }""");
        return s;
    }

    private static ShotPlay Play(ModSession s) => s.Plugins.Get<ShotRecord>(Shot) is var record ? new ShotPlay(s.Plugins, new ShotStage(s.Plugins, GameState.NewGame(s.Plugins).Save(), record), record) : null!;

    private static float Between(ShotView a, ShotView b) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a.Aim - a.Eye), Vector3.Normalize(b.Aim - b.Eye)), -1, 1)) * 180 / MathF.PI;

    /// <summary>What's seen is the camera's own view, turned by no more than the strength and hardly moved, on the ticks it's on alone; a tick that's gone straight to is what playing to it shows; and it's no cut.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItsOverWhateverTheCameraDoes(bool byMove)
    {
        var s = Session();
        if (byMove)
            new ShotEdits(s, Shot).Bring(Crane, new ReadMove(CameraMove.Write(1, [.. Enumerable.Range(0, 240).Select(i => new CameraSample(new Vector3(3 + 0.01f * i, 2, 5), Quaternion.CreateFromYawPitchRoll(0.01f * i, -0.3f, 0.002f * i), 40))]), Shot, ""), 240);
        var play = Play(s);
        var still = play.WithCamera(play.Shot.Camera with { Shakes = null });
        var seen = Enumerable.Range(0, 241).Select(play.SeenAt).ToList();
        var furthest = 0f;
        foreach (var tick in Enumerable.Range(0, 241).OrderBy(t => t * 7919 % 241))
        {
            Assert.Equal(seen[tick], (tick % 60 == 0 ? Play(s) : play).SeenAt(tick));
            Assert.Equal(still.ViewAt(tick), play.ViewAt(tick));
            Assert.Equal(still.CutsAt(tick), play.CutsAt(tick));
            var (view, its) = (seen[tick], play.ViewAt(tick));
            if (tick is < 20 or >= 200)
                Assert.Equal(its, view);
            Assert.InRange(Between(its, view), 0, 5.05f);
            Assert.InRange(Vector3.Distance(its.Eye, view.Eye), 0, 0.06f);
            Assert.InRange(MathF.Abs(its.Roll - view.Roll), 0, 5.5f);
            Assert.Equal(its.Fov, view.Fov, 0.001f);
            furthest = Math.Max(furthest, Between(its, view));
            Assert.Equal(view, play.Show(tick));
            Assert.Equal(its, play.Show(tick, its));
        }
        Assert.InRange(furthest, 3, 5.05f);
    }

    /// <summary>Beside a wall, on the floor and under the roof it never goes through, though it shakes as hard as it may.</summary>
    [Fact]
    public void ItGoesThroughNothing()
    {
        var stage = Play(Session()).Stage;
        var held = 0;
        foreach (var (eye, way) in from at in new[] { new Vector3(4, 1.5f, 6), new Vector3(3, 1, 5), new Vector3(5, 2, 5) }
                 from w in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ, -Vector3.UnitY, Vector3.UnitY }
                 select (at, w))
        {
            if (stage.HitFrom(stage.Origin + eye, way) is not { } hit)
                continue;
            var near = eye + way * (hit - 0.1f);
            var aim = near + new Vector3(way.Z, 0.2f, way.X + way.Y);
            string At(Vector3 v) => FormattableString.Invariant($"[{v.X}, {v.Y}, {v.Z}]");
            var play = Play(Session("""{ "tick": 1, "length": 200, "strength": 30, "speed": 3 }""", $$"""{ "tick": 1, "position": {{At(near)}}, "aim": {{At(aim)}} }"""));
            foreach (var tick in Enumerable.Range(1, 200))
            {
                var (from, to) = (play.ViewAt(tick).Eye, play.SeenAt(tick).Eye);
                // By less than a place in the map set can tell the way of.
                if (Vector3.Distance(from, to) < 2e-3f)
                {
                    held += from == to ? 1 : 0;
                    continue;
                }
                var far = Vector3.Distance(from, to);
                Assert.True(!(play.Stage.HitFrom(from, to - from) < far + 0.14f), $"{near} {tick}: {far} of {play.Stage.HitFrom(from, to - from)}");
            }
        }
        // It's moved towards none that it's so near to.
        Assert.True(held > 0);
    }

    /// <summary>F4 takes the view without it, so setting the camera again from what's there changes nothing; and the file for Blender has none of it, so bringing that back has it shake once.</summary>
    [Fact]
    public void WhatReadsTheViewBackHasNoneOfIt()
    {
        var s = Session();
        var play = Play(s);
        const int Tick = 100;
        Assert.True(Between(play.ViewAt(Tick), play.SeenAt(Tick)) > 0.3f);
        var view = play.ViewAt(Tick);
        Assert.False(ShotSight.PlanOf(play, Tick, view, ShotSight.Aimed(play, Tick, view, new ShotAimChoice(IsSpot: true))).IsChange);
        var plan = ShotSight.PlanOf(play, 60, play.ViewAt(60) with { Fov = 33 }, ShotSight.Aimed(play, 60, play.ViewAt(60), new ShotAimChoice(IsSpot: true)));
        new ShotEdits(s, Shot).Set(plan);
        Assert.Single(s.Plugins.Get<ShotRecord>(Shot).Camera.Shakes!);
        Assert.Equal(33, Play(s).ViewAt(60).Fov, 0.01f);

        play = Play(s);
        var before = Enumerable.Range(1, 240).Select(t => (play.ViewAt(t), play.SeenAt(t))).ToList();
        var read = CameraMoveReader.Read(ShotOut.Write(s.Plugins, play, 240, key => key));
        new ShotEdits(s, Shot).Bring(Crane, read, 240);
        var after = Play(s);
        foreach (var tick in Enumerable.Range(1, 240))
        {
            Assert.True(ShotSight.IsLike(before[tick - 1].Item1, after.ViewAt(tick)), $"{tick}");
            Assert.True(Between(before[tick - 1].Item2, after.SeenAt(tick)) < 0.1f, $"{tick}");
        }
        Assert.True(s.CheckRest().Report.IsClean, s.CheckRest().Report.Describe());
    }

    /// <summary>The game's own four have no dissolves: each picture of each shot is by itself, in its order, with a tick between two shots that draws nothing.</summary>
    [Fact]
    public void TheGamesOwnFourOnlyCut()
    {
        var all = fixture.Data.Set.All<CinematicRecord>(RecordTypes.Cinematic).ToList();
        Assert.Equal(4, all.Count);
        foreach (var cinematic in all)
        {
            Assert.All(CinematicShot.Dissolves(cinematic.Shots), over => Assert.Equal(0, over));
            var wants = cinematic.Shots.SelectMany((shot, i) => Enumerable.Range(2, shot.Length - 3).Select(time => (Shot: i, Time: time, Drew: true)).Append((i, shot.Length - 2, false)));
            var player = new CinematicPlayer(cinematic, "Alaron");
            foreach (var (shot, time, drew) in wants)
            {
                player.Step();
                Assert.Equal((shot, time, drew, null, 0f), (player.ShotIndex, player.Time, player.Drew, player.Leaving, player.GameSeen));
            }
            player.Step();
            Assert.False(player.Drew);
        }
    }
}
