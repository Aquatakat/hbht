using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Cinematics;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.Movement;
using HBHT.Core.Playthrough;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's cut-scene that fades its actors (docs/systems/scripts.md#fading-someone) and hands them things at other sizes, played in the core and filmed for the editor, and its dead whom others go round
/// (docs/systems/wanderers.md#a-pose), all with the game's own people.
/// </summary>
public sealed class FadesAndBodiesPlayTests : IDisposable
{
    private static readonly RecordId Scene = RecordId.Parse("dusk:script/dusk"), Shadow = RecordId.Parse("aidyn:entity/0x0226"), Mace = RecordId.Parse("aidyn:item/0x072C"), Bandit = RecordId.Parse("aidyn:entity/0x021B");

    private static readonly RecordId M07 = RecordId.Parse("aidyn:chunk/0/M07");

    private static string Object(string name) => $"aidyn:mapobject/0/M07/dusk:{name}";

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public FadesAndBodiesPlayTests(Na10Import fixture)
    {
        var mod = _temp.Add("dusk", ["aidyn"], ("scene.json", $$"""
            [ { "id": "{{Scene}}", "number": 0, "mode": "Cutscene", "entities": ["{{Ids.Alaron}}", "{{Shadow}}"], "nodes": [
                { "index": 0, "kind": "Line", "speaker": "{{Ids.Alaron}}", "text": "Who's there?", "links": [1], "setup": [
                  { "op": "actor.spawn", "entity": "{{Ids.Alaron}}", "mark": 3001 }, { "op": "actor.spawn", "entity": "{{Shadow}}", "mark": 3002 }, { "op": "actor.fade", "entity": "{{Shadow}}" },
                  { "op": "camera.cutTo", "mark": 3003 }, { "op": "camera.lookAt", "entity": "{{Ids.Alaron}}" }, { "op": "track.start", "track": "come", "node": 10 } ] },
                { "index": 1, "kind": "Line", "speaker": "{{Shadow}}", "text": "I am.", "links": [2], "effect": { "op": "actor.hold", "entity": "{{Ids.Alaron}}", "item": "{{Mace}}", "scale": 1.5 } },
                { "index": 2, "kind": "Line", "text": "", "links": [3], "setup": [{ "op": "actor.fade", "entity": "{{Shadow}}", "ticks": 40 }], "effect": { "op": "actor.walkTo", "entity": "{{Shadow}}", "mark": 3001 } },
                { "index": 3, "kind": "Line", "speaker": "{{Shadow}}", "text": "And I am yet.", "effect": { "op": "script.end" } },
                { "index": 10, "kind": "Line", "setup": [{ "op": "actor.fade", "entity": "{{Shadow}}", "alpha": 200, "ticks": 60 }], "effect": { "op": "script.wait", "ticks": 60 } } ] },
              { "patch": "{{M07}}", "objects": [
                { "type": "referencePoint", "index": "dusk:a", "position": [40, -26.2, 56], "radius": 1, "mark": 3001, "key": "" },
                { "type": "referencePoint", "index": "dusk:b", "position": [44, -26.2, 58], "radius": 1, "mark": 3002, "key": "" },
                { "type": "referencePoint", "index": "dusk:c", "position": [41, -24.6, 50.6], "radius": 1, "mark": 3003, "key": "" },
                { "type": "npc", "index": "dusk:dead", "position": [38, -26.2, 44.5], "radius": 4, "entity": "{{Bandit}}", "home": "{{Object("home")}}", "flags": "Silent",
                  "script": "{{Scene}}", "facing": [1, 0, 0], "pose": { "request": "aidyn:request/9", "solid": true } },
                { "type": "npc", "index": "dusk:walker", "position": [38, -26.2, 41], "radius": 4, "entity": "aidyn:entity/0x0206", "home": "{{Object("up")}}", "flags": "Walks", "script": "aidyn:script/0x052C" },
                { "type": "wanderNode", "index": "dusk:up", "position": [38, -26.2, 41], "wanderRadius": 0.5, "wait": 30, "flags": "Move", "next": ["{{Object("down")}}"] },
                { "type": "wanderNode", "index": "dusk:down", "position": [38, -26.2, 48.5], "wanderRadius": 0.5, "wait": 30, "flags": "Move", "next": ["{{Object("up")}}"] },
                { "type": "wanderNode", "index": "dusk:home", "position": [38, -26.2, 44.5], "wanderRadius": 1, "wait": 60, "flags": "Move", "next": [] } ] } ]
            """));
        _set = PluginSet.Load([fixture.Data.Dir, mod]);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void TheModLoadsClean()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
    }

    /// <summary>One who comes in faded isn't seen for a tick, fades beside the talk and as they walk, and can speak once they've gone. The editor's film has it all, a frame a tick.</summary>
    [Fact]
    public void TheFilmHasTheFadesAndTheSizeOfWhatsHeld()
    {
        var run = new StageRun(new StageGiven(_set, GameState.NewGame(_set).Save() with { Plugins = [] }, new Dictionary<RecordId, int>()), new StageStart(Scene, new ScriptStart(), M07, null), StageRoute.Natural);
        while (run.Step())
            Assert.True(run.Film.Frames.Count < 5000);
        Assert.Empty(run.Film.Problems.ToList());
        var frames = run.Film.Frames.ToList();
        var alphas = frames.Select(f => (int)f.Bodies[1].Alpha).ToList();
        // In over 60 ticks as the first line's up, by a side track.
        Assert.InRange(alphas[0], 0, 4);
        Assert.Equal(100, alphas[29], 5f);
        Assert.Equal(200, alphas[70]);
        // And out over 40, and gone from then on, though they walk where they were sent and speak there.
        var going = alphas.FindLastIndex(a => a == 200);
        Assert.Equal(100, alphas[going + 20]);
        Assert.Equal(0, alphas[going + 40]);
        Assert.All(alphas[(going + 40)..], a => Assert.Equal(0, a));
        Assert.True(Vector3.Distance(frames[going + 40].Bodies[1].Position, frames[^1].Bodies[1].Position) > 1);
        Assert.Contains(frames.Skip(going + 41), f => f.Page?.Line.Text == "And I am yet.");
        // The rest are as they were.
        Assert.All(frames, f => Assert.Equal(byte.MaxValue, f.Bodies[0].Alpha));
        var held = frames.First(f => f.Bodies[0].Held is not null).Bodies[0];
        Assert.Equal((_set.Get<ItemRecord>(Mace).Model, 1.5f), (held.Held, held.HeldScale));

        // As it's drawn at any tick, forward or back.
        var cast = new StageCast(_set);
        foreach (var at in new[] { frames.Count - 1, going + 20, 70 })
        {
            cast.Show(run.Film, at);
            Assert.Equal((frames[at].Bodies[1].Alpha, frames[at].Bodies[0].HeldScale), (cast.All[1].Actor.Alpha, cast.All[0].Actor.HeldScale));
        }
    }

    /// <summary>A composed shot's holds have a size as a scene's do, each its own.</summary>
    [Fact]
    public void AShotsHoldsHaveASize()
    {
        var member = new ShotMember("one", [new ShotPathKey(1, new Vector3(0, 0, 0))], Ids.Alaron) { Holds = [new ShotHold(10, Mace, 1.5f), new ShotHold(20, Mace), new ShotHold(30)] };
        var actor = new ShotActor(_set, member, ScriptCast.Of(GameState.NewGame(_set)), _ => null, default, 1);
        var model = _set.Get<ItemRecord>(Mace).Model;
        Assert.Equal([(null, 1), (model, 1.5f), (model, 1), (null, 1)], new[] { 5, 15, 25, 35 }.Select(t => (actor.At(t).Held, actor.At(t).HeldScale)));
    }

    /// <summary>Someone solid is in the way about the middle of where they lie, by the game's own deaths, which leave some of them a good way from where they stood.</summary>
    [Fact]
    public void TheMiddleOfTheDeadIsWhereTheyLie()
    {
        var pose = new BodyPose(Body.Dying, false, Solid: true);
        var far = 0;
        foreach (var look in _set.All<DbRecord>(RecordTypes.Entity).Select(e => e.Body).OfType<EntityBody>().DistinctBy(b => b.Actor))
        {
            if (_set.TryGet<ActorRecord>(look.Actor) is not { } actor || actor.StateFor(Body.Dying) is null)
                continue;
            var middle = ActorMotion.MiddleIn(_set, actor, pose) * look.Scale;
            Assert.True(middle.Length() < 2, $"{look.Actor}: {middle}");
            far += middle.Length() > 0.3f ? 1 : 0;
        }
        Assert.True(far > 5, $"{far}");
    }

    /// <summary>The player walking to a place, wherever that takes him.</summary>
    private sealed class Goes(Vector3 to) : IInputPolicy
    {
        public TickInput Next(HeadlessHost host)
        {
            var trek = host.Session.Trek;
            var way = to - trek.Player.Sphere.Position;
            return new TickInput(new PlayerInput(Pilot.StickFor(Vector2.Normalize(new Vector2(way.X, way.Z)), trek.Camera.LookXZ)), []);
        }
    }

    /// <summary>
    /// The player walking straight at someone solid is stopped at their side, and never stands on them, where he walks over anyone else who's dead. Somebody whose round goes over them goes on with it.
    /// </summary>
    [Theory]
    [InlineData(MovementMode.Original)]
    [InlineData(MovementMode.Modern)]
    public void NobodyStandsOnThemAndEveryoneGetsPast(MovementMode movement)
    {
        var game = GameState.NewGame(_set);
        // The opening's over.
        game.Flags.Set(Flag(5), true);
        game.Flags.Set(Flag(11), true);
        var host = HeadlessHost.From(game, HeadlessOptions.Default with { Settings = SessionSettings.Original with { Movement = movement, Peaceful = true } },
            GameStart.OfNewGame(_set) with { Set = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0)), Chunk = "M07", Local = new Vector3(38, -25, 48) }, opening: false);
        Wanderer One(string name) => host.Session.Trek.Wanderers.All.Single(w => w.Map.Record.ObjectId(w.Party).ToString().EndsWith($"dusk:{name}", StringComparison.Ordinal));
        host.Step();
        var (dead, walker) = (One("dead"), One("walker"));
        var place = dead.InTheWay;
        Assert.NotEqual(dead.Body.Sphere.Position, place.Position);
        host.Input = new Goes(place.Position);
        var (player, other, turns) = (float.MaxValue, float.MaxValue, 0);
        var node = walker.Node;
        float Apart(Vector3 at) => new Vector2(place.Position.X - at.X, place.Position.Z - at.Z).Length();
        for (var i = 0; i < 7200; i++)
        {
            // He's out of the walker's way after a while.
            if (i == 300)
                host.Input = new Goes(place.Position + new Vector3(12, 0, 8));
            host.Step();
            player = MathF.Min(player, Apart(host.Session.Trek.Player.Sphere.Position));
            other = MathF.Min(other, Apart(walker.Body.Sphere.Position));
            if (walker.Node != node)
                (node, turns) = (walker.Node, turns + 1);
        }
        var least = place.Radius * dead.Body.Scale - 0.05f;
        Assert.InRange(player, least + 0.5f, 2.5f);
        Assert.InRange(other, least + walker.Body.ScaledRadius, 2.5f);
        Assert.True(turns >= 6, $"{turns} at {walker.Body.Sphere.Position - walker.Map.Origin}");
    }
}
