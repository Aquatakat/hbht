using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Cinematics;
using HBHT.Core.Headless;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>Composed shots over NA 1.0's import (docs/systems/cinematics.md#composed-shots): docs/modding.md's, and a few more made here.</summary>
public sealed class ComposedShotTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Of(string id) => RecordId.Parse(id);

    /// <summary>docs/modding.md's example, as it has it.</summary>
    internal static string Guide()
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("```jsonc\n", guide.IndexOf("## A shot of your own", StringComparison.Ordinal), StringComparison.Ordinal) + "```jsonc\n".Length;
        return guide[from..guide.IndexOf("```", from, StringComparison.Ordinal)];
    }

    /// <summary>
    /// A room with two lamps, where someone's there from before the start, stops, talks, turns, drops down and holds something up, and something flies; the ship, with whoever's in the party; the swamp where the tower was; and
    /// a cinematic of these about one of the game's own shots.
    /// </summary>
    private const string Reel = """
        [
          { "id": "reel:flag/seen" },
          { "id": "reel:cinematic/all", "name": "All of them", "done": "reel:flag/seen", "shots": [
            { "shot": "reel:shot/room", "length": 300, "music": "aidyn:sequence/0x0601", "captions": [ { "start": 30, "end": 90, "text": "Two lamps, and a draught." } ] },
            { "scene": "aidyn:scene/0x2218", "animation": "aidyn:animation/0x2219", "length": 60, "near": 0.1, "far": 35, "musicGoesOn": true },
            { "shot": "reel:shot/deck", "length": 200 } ] },
          { "id": "reel:shot/room", "label": "A room", "place": { "chunk": "aidyn:chunk/6/E03", "hour": 21, "weather": "Rain" },
            "cast": [
              { "key": "walker", "entity": "aidyn:entity/0x023E",
                "path": [ { "tick": -45, "position": [4.6, 0, 8] }, { "tick": 60, "position": [4.6, 0, 5.6], "facing": [1, 0, 0] }, { "tick": 100, "facing": [0, 0, 1] },
                  { "tick": 200, "position": [6, 0, 6.4], "cut": true } ],
                "cues": [ { "tick": 110, "request": "aidyn:request/4", "mode": "Repeated" }, { "tick": 170, "request": "aidyn:request/0" }, { "tick": 210, "request": "aidyn:request/9", "mode": "Held" } ],
                "holds": [ { "tick": 20, "item": "aidyn:item/0x0710" }, { "tick": 205 } ] },
              { "key": "bat", "entity": "aidyn:entity/0x0200", "flies": true, "scale": 0.3, "path": [ { "tick": 0, "position": [2, 2, 2] }, { "tick": 150, "position": [6, 2.5, 3] }, { "tick": 290, "position": [3, 2, 7] } ] },
              { "key": "set", "model": "aidyn:scene/0x2218", "path": [ { "tick": 0, "position": [0, -20, 0] } ], "cues": [ { "tick": 10, "animation": "aidyn:animation/0x2219" } ] } ],
            "camera": { "path": [ { "tick": 0, "position": [2, 2, 2], "aimAt": "walker" }, { "tick": 120, "position": [2, 1.7, 5.6], "aimAt": "walker", "roll": 5 },
              { "tick": 200, "position": [6, 1.6, 4], "aim": [5, 1, 6], "fov": 30, "cut": true }, { "tick": 280, "aimAt": "bat", "easing": "None" } ] } },
          { "id": "reel:shot/deck", "place": { "chunk": "aidyn:chunk/6/E01" },
            "cast": [
              { "key": "leader", "entity": "hbht:who/leader", "path": [ { "tick": 0, "position": [21.8, 4.7, 52] } ] },
              { "key": "third", "entity": "hbht:who/companion/3", "path": [ { "tick": 0, "position": [24.4, 4.7, 53] } ] } ],
            "camera": { "path": [ { "tick": 0, "position": [18.5, 7, 41], "aimAt": "leader" }, { "tick": 100, "position": [21, 6.6, 48], "aimAt": "third", "cut": true } ] } },
          { "id": "reel:shot/alone", "place": { "chunk": "aidyn:chunk/6/E01" },
            "cast": [ { "key": "third", "entity": "hbht:who/companion/3", "path": [ { "tick": 0, "position": [24.4, 4.7, 53] } ] } ],
            "camera": { "path": [ { "tick": 0, "position": [18.5, 7, 41], "aimAt": "third" } ] } },
          { "id": "reel:shot/swamp", "place": { "chunk": "aidyn:chunk/0/P17", "hour": 9 }, "supposes": { "aidyn:flag/458": false }, "cast": [],
            "camera": { "path": [ { "tick": 0, "position": [40, -18, 50], "aim": [80, -20, 47] } ] } },
          { "id": "reel:shot/after", "place": { "chunk": "aidyn:chunk/0/P17", "hour": 9 }, "cast": [], "camera": { "path": [ { "tick": 0, "position": [40, -18, 50], "aim": [80, -20, 47] } ] } }
        ]
        """;

    private PluginSet Set() => fixture.Data.With(_temp, ("gate", Guide()), ("reel", Reel));

    private static ShotPlay Play(PluginSet set, SaveGame game, string shot) => Play(set, game, set.Get<ShotRecord>(Of(shot)));

    private static ShotPlay Play(PluginSet set, SaveGame game, ShotRecord shot) => new(set, new ShotStage(set, game, shot), shot);

    /// <summary>All that's to be seen of a tick: the camera, everyone, the clouds and how the lamps light someone in the middle of the room.</summary>
    private static string Look(ShotPlay play, int tick)
    {
        var view = play.Show(tick);
        var zone = play.Stage.Zone!;
        var lit = zone.Chunks.MapAt(play.Stage.Origin + new Vector3(4, 0, 4)) is { } map ? zone.Lights.ForActor(play.Stage.Origin + new Vector3(4, 1, 4), map) : [];
        return $"{view}\n{string.Join("\n", play.Cast.Where(a => a.IsThere).Select(a => $"{a.Key} {a.At(tick)}"))}\n{string.Join(" ", zone.Sky.Clouds.Positions)}\n{string.Join(" ", lit)}";
    }

    [Fact]
    public void TheyreAllRight() => Assert.Equal("", Set().ValidateHeld(unread: false) is { IsClean: false } report ? report.Describe() : "");

    /// <summary>Any tick gone straight to, in any order, is what it is once every tick before it has been played, in the camera, the cast and their animations, the clouds and the lamps.</summary>
    [Theory]
    [InlineData("reel:shot/room", 300)]
    [InlineData("gate:shot/farewell", 420)]
    [InlineData("reel:shot/deck", 200)]
    public void AnyTickIsWhatPlayingToItShows(string shot, int length)
    {
        var set = Set();
        var game = GameState.NewGame(set).Save();
        var played = Play(set, game, shot);
        var ticks = Enumerable.Range(0, length).Select(t => Look(played, t)).ToList();
        Assert.True(ticks.Distinct().Count() > length / 2);

        var scrubbed = Play(set, game, shot);
        foreach (var tick in new Random(3).GetItems(Enumerable.Range(0, length).ToArray(), 60))
            Assert.Equal(ticks[tick], Look(scrubbed, tick));
        foreach (var tick in new[] { 7, length / 2, length - 1 })
            Assert.Equal(ticks[tick], Look(Play(set, game, shot), tick));
    }

    [Fact]
    public void TheCastDoWhatTheirKeysSay()
    {
        var set = Set();
        var play = Play(set, GameState.NewGame(set).Save(), "reel:shot/room");
        var (walker, bat, thing) = (play.Cast[0], play.Cast[1], play.Cast[2]);
        var origin = play.Stage.Origin;
        // Under way in the first picture, there on the tick, and turned to where they're to face.
        Assert.InRange(walker.At(0).Feet.Z - origin.Z, 6.2f, 7.8f);
        Assert.True(Vector2.Distance(new Vector2(4.6f, 5.6f), new Vector2(walker.At(60).Feet.X - origin.X, walker.At(60).Feet.Z - origin.Z)) < 1e-3f);
        Assert.True(Vector2.Distance(Vector2.UnitX, walker.At(100).Heading) > 1);
        Assert.True(Vector2.Distance(Vector2.UnitY, walker.At(108).Heading) < 0.01f);
        // On the floor all along, whatever height was said.
        Assert.All(Enumerable.Range(0, 300), t => Assert.InRange(walker.At(t).Feet.Y - origin.Y, -0.2f, 0.2f));
        // The animation asked for starts on its tick, the one that's held stays at its end, and what's in the hand comes and goes.
        var actor = walker.Motion!.Machine.Actor;
        Assert.Equal((actor.StateFor(4), 1), (walker.At(110).State, walker.At(110).Clock));
        Assert.Equal((actor.StateFor(9), 1), (walker.At(210).State, walker.At(210).Clock));
        Assert.Equal((walker.At(599).State, walker.At(599).Clock), (walker.At(600).State, walker.At(600).Clock));
        Assert.Equal([null, Of("aidyn:scene/0x34B6"), Of("aidyn:scene/0x34B6"), null], new[] { 19, 20, 204, 205 }.Select(t => walker.At(t).Held));
        // The cut puts them elsewhere at once.
        Assert.True(Vector3.Distance(walker.At(199).Feet, walker.At(200).Feet) > 1);
        // What flies isn't put on the floor, and faces the way it goes.
        Assert.Equal(2.5f, bat.At(150).Feet.Y - origin.Y, 1e-4f);
        Assert.True(bat.At(75).Heading.X > 0.8f);
        Assert.Equal((null, 0), (thing.At(9).Animation, thing.At(9).Clock));
        Assert.Equal((Of("aidyn:animation/0x2219"), 6), (thing.At(15).Animation, thing.At(15).Clock));
        // The camera sees as much as ever till the cut, which is the first to say otherwise.
        Assert.Equal((45f, 30f), (play.ViewAt(199).Fov, play.ViewAt(200).Fov));
        Assert.Equal((false, true, false), (play.CutsAt(199), play.CutsAt(200), play.CutsAt(201)));
    }

    /// <summary>Everyone who walks or runs has their steps go as far as they do, and is on their last as they get there.</summary>
    [Theory]
    [InlineData("0x023F", 1f, 0.35f)]
    [InlineData("0x0243", 1.3f, 0.35f)]
    [InlineData("0x0213", 0.8f, 0.35f)]
    [InlineData("0x0243", 3f, 1.35f)]
    public void NobodysFeetSlide(string who, float by, float allowed)
    {
        var set = Set();
        var entity = Of($"aidyn:entity/{who}");
        const float Far = 8;
        var ticks = (int)(Far / (ShotActor.PacesOf(set, entity).Walk * by) * 60);
        var shot = new ShotRecord(Of("reel:shot/way"), new ShotPlace(Of("aidyn:chunk/6/E01")),
            [new ShotMember("a", [new ShotPathKey(0, new Vector3(21.8f, 4.7f, 54)), new ShotPathKey(ticks, new Vector3(21.8f, 4.7f, 54 - Far))], entity)],
            new ShotCamera([new ShotCameraKey(0, new Vector3(18, 7, 41), AimAt: "a")]));
        var actor = Play(set, GameState.NewGame(set).Save(), shot).Cast[0];
        var (record, clips) = (actor.Motion!.Machine.Actor, actor.Motion.Clips);
        var (most, slid) = (0f, 0f);
        for (var t = 1; t <= ticks; t++)
        {
            var (was, now) = (actor.At(t - 1), actor.At(t));
            slid += Vector3.Distance(was.Feet, now.Feet) - Stepped(was, now);
            most = MathF.Max(most, MathF.Abs(slid));
        }
        // Over the whole way, no further out than a third of a unit as they set off and half a step by the time the last ends where they stop: a run's is two units, and there are four of them here.
        Assert.True(most < allowed, $"{most} out over {ticks} ticks");
        // No longer walking by a moment after, but coming to rest or standing.
        Assert.Equal(record.InitialState, actor.At(ticks + 75).State);

        float Stepped(ShotPose was, ShotPose now)
        {
            if (was.State != now.State)
                return Vector3.Distance(was.Feet, now.Feet);
            var root = clips.Clip(record.StateAt(now.State)!.Animation)!.Root;
            return root is null ? 0 : (root[Math.Min(now.Clock, root.Count) - 1].Z - root[Math.Min(was.Clock, root.Count) - 1].Z) * actor.Scale;
        }
    }

    /// <summary>A shot of the party with one in it: whoever isn't there isn't seen, and neither is the look at them. With no other look, it's at where they'd be.</summary>
    [Fact]
    public void WhoeverIsntInThePartyIsPassedOver()
    {
        var set = Set();
        var one = GameState.NewGame(set);
        var four = GameState.NewGame(set);
        foreach (var companion in new[] { 0x0243, 0x023E, 0x0244 })
            four.AddMember(Entity(companion));
        Assert.Equal((1, 4), (one.Party.Count, four.Party.Count));

        var (alone, together) = (Play(set, one.Save(), "reel:shot/deck"), Play(set, four.Save(), "reel:shot/deck"));
        Assert.Equal([true, false], alone.Cast.Select(a => a.IsThere));
        Assert.Equal([true, true], together.Cast.Select(a => a.IsThere));
        Assert.Equal((Ids.Alaron, (RecordId?)Entity(0x0244)), (alone.Cast[0].Entity!.Value, together.Cast[1].Entity));
        Assert.Equal(alone.ViewAt(0), alone.ViewAt(150));
        Assert.Equal(new Vector3(21, 6.6f, 48) + together.Stage.Origin, together.ViewAt(150).Eye);
        var empty = Play(set, one.Save(), "reel:shot/alone").ViewAt(0);
        Assert.True(Vector2.Distance(new Vector2(24.4f, 53), new Vector2(empty.Aim.X - alone.Stage.Origin.X, empty.Aim.Z - alone.Stage.Origin.Z)) < 1e-3f);
    }

    /// <summary>The tower's there where the shot supposes it hasn't come down, though it has in the game, and isn't where it doesn't.</summary>
    [Fact]
    public void WhatsSupposedIsSoInTheShotAlone()
    {
        var set = Set();
        var (before, after) = (GameState.NewGame(set), GameState.NewGame(set));
        after.Flags.Set(Of("aidyn:flag/458"), true);
        string There(GameState game, string shot) => string.Join(" ", Play(set, game.Save(), shot).Stage.Zone!.Chunks.All
            .Select(c => $"{c.Chunk.Id} {c.Chunk.Scene} {string.Join(",", c.Chunk.Objects.Where(o => c.Map.IsActive(o.Index)).Select(o => o.Index))}"));

        Assert.Equal(There(before, "reel:shot/swamp"), There(after, "reel:shot/swamp"));
        Assert.Equal(There(before, "reel:shot/swamp"), There(before, "reel:shot/after"));
        Assert.NotEqual(There(before, "reel:shot/swamp"), There(after, "reel:shot/after"));
        Assert.True(after.Flags.IsSet(Of("aidyn:flag/458")));

        // One that's computed is what's supposed, too, whatever it's computed from.
        var derived = set.All<FlagRecord>(RecordTypes.Flag).First(f => f.Formula is not null && !after.Flags.IsSet(f.Id)).Id;
        var shot = set.Get<ShotRecord>(Of("reel:shot/after")) with { Supposes = new Dictionary<RecordId, bool> { [derived] = true } };
        Assert.True(Play(set, after.Save(), shot).Stage.Game.Flags.IsSet(derived));
    }

    /// <summary>Shown all through, in any order, they leave the game as it was: its flags, its clock and weather, its party and what its random numbers come to.</summary>
    [Fact]
    public void ShowingThemChangesNothing()
    {
        var set = Set();
        var game = GameState.NewGame(set);
        for (var i = 0; i < 5; i++)
            _ = game.Random.World.Next();
        var before = SaveFile.Serialize(game.Save());
        var animation = game.Random.Animation.Seed;
        foreach (var shot in new[] { "reel:shot/room", "reel:shot/deck", "reel:shot/swamp", "gate:shot/farewell" })
        {
            var play = Play(set, game.Save(), shot);
            foreach (var tick in new[] { 0, 299, 5, 150 })
                Look(play, tick);
        }
        Assert.Equal((before, animation), (SaveFile.Serialize(game.Save()), game.Random.Animation.Seed));
    }

    /// <summary>One that's made in the editor starts as a place, no one and a camera to fill in, and says what it lacks rather than breaking anything.</summary>
    [Fact]
    public void ANewOneSaysWhatItLacks()
    {
        var plugins = Path.GetDirectoryName(fixture.Data.Dir)!;
        var mod = Path.Combine(plugins, "fresh");
        try
        {
            var session = ModSession.New(plugins, new PluginManifest("fresh", "Fresh", "1", ["aidyn"]));
            var id = Of("fresh:shot/first");
            session.Create(id, name: "The first");
            Assert.Equal("The first", session.Plugins.Get<ShotRecord>(id).Label);
            Assert.NotEmpty(session.Plugins.ValidateHeld(unread: false).Problems);
            Assert.All(session.Plugins.ValidateHeld(unread: false).Problems, p => Assert.Equal(id, p.Record));
        }
        finally
        {
            if (Directory.Exists(mod))
                Directory.Delete(mod, recursive: true);
        }
    }

    /// <summary>In play, composed and baked shots follow one another on the same clock, and the game's the same after but for the cinematic's own flag.</summary>
    [Fact]
    public void ACinematicHasBothKinds()
    {
        var set = Set();
        var cinematic = set.Get<CinematicRecord>(Of("reel:cinematic/all"));
        Assert.Equal([true, false, true], cinematic.Shots.Select(s => s.Shot is not null));
        var timeline = new CinematicTimeline(cinematic, "Ada");
        Assert.True(timeline.IsWhole);
        Assert.Equal([(298, 297), (58, 57), (198, 197)], timeline.Shots.Select(s => (s.Ticks, s.Drawn)));

        var host = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        var before = host.Session.Game.Save();
        host.Session.PlayCinematic(cinematic, fromTheatre: false);
        var random = (0u, 0u);
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            if (h.Session.Cinematic is null)
                return true;
            random = (h.Session.Game.Random.World.Seed, h.Session.Game.Random.Combat.Seed);
            return false;
        }, 2_000));
        var after = host.Session.Game.Save();
        Assert.Equal([Of("reel:flag/seen")], after.Flags.Except(before.Flags));
        Assert.Empty(before.Flags.Except(after.Flags));
        Assert.Equal((before.Random!.World, before.Random.Combat), random);
    }

    /// <summary>The timeline's edits have a composed shot as any other: offered once, put in, copied and moved, with its music and captions, and what's in it is left as it is.</summary>
    [Fact]
    public void TheTimelineEditsThemAsAnyOther()
    {
        var plugins = Path.GetDirectoryName(fixture.Data.Dir)!;
        var mod = Path.Combine(plugins, "reel");
        try
        {
            Directory.CreateDirectory(Path.Combine(mod, "records"));
            File.WriteAllText(Path.Combine(mod, "plugin.json"), TempPlugins.Manifest("reel", "aidyn"));
            File.WriteAllText(Path.Combine(mod, "records", "reel.json"), Reel);
            var session = ModSession.Open(plugins, "reel");
            var edits = new CinematicEdits(session, Of("reel:cinematic/all"));
            var sources = CinematicEdits.Sources(session.Catalog);
            var composed = sources.Where(s => s.Record.Shot is not null).ToList();
            Assert.Equal(["alone", "after", "deck", "room", "swamp"], composed.Select(s => s.Record.Shot!.Value.Key).OrderBy(k => k == "alone" ? "" : k, StringComparer.Ordinal));
            Assert.Null(composed.Single(s => s.Record.Shot!.Value.Key == "swamp").Cinematic);
            var was = session.Plugins.GetJson(Of("reel:shot/room"))!.ToJsonString();

            edits.AddShot(1, composed.Single(s => s.Record.Shot!.Value.Key == "swamp"));
            edits.CopyShot(0);
            edits.MoveShot(0, 5);
            var now = session.Plugins.Get<CinematicRecord>(Of("reel:cinematic/all")).Shots;
            Assert.Equal(["room", "swamp", null, "deck", "room"], now.Select(s => s.Shot?.Key));
            Assert.Equal((CinematicEdits.ShotLength, 0f, null), (now[1].Length, now[1].Near, now[1].Scene));
            Assert.Equal(was, session.Plugins.GetJson(Of("reel:shot/room"))!.ToJsonString());
        }
        finally
        {
            Directory.Delete(mod, recursive: true);
        }
    }
}
