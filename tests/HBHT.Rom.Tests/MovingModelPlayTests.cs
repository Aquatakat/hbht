using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Balance;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Actors of a mod's own models (docs/formats/animation.md#a-mods-actors) wherever the game has an actor: a person on an armature and a creature in parts, as Blender exported them, and a post that can do nothing but stand and
/// walk, which has to get through a battle all the same.
/// </summary>
public sealed class MovingModelPlayTests : IDisposable
{
    private static readonly RecordId Person = RecordId.Parse("folk:actor/person"), Creature = RecordId.Parse("folk:actor/creature"), Bare = RecordId.Parse("folk:actor/bare"), Wat = RecordId.Parse("folk:entity/wat"),
        Beetle = RecordId.Parse("folk:entity/beetle");

    // Level ground with no one by, as PoseTests has it.
    private const float X = 40, Y = -20.7f, Z = 79.5f;

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set, _bare;

    public MovingModelPlayTests(Na10Import fixture)
    {
        var folk = Models("folk", """
            [
              { "id": "folk:item/pan", "name": "Pan", "icon": "aidyn:image/0x0108", "price": 0, "kind": "Misc", "model": "aidyn:scene/0x0907" },
              { "id": "folk:entity/wat", "name": "Wat", "portrait": "aidyn:image/0x0116", "body": { "actor": "folk:actor/person", "radius": 0.5, "scale": 1, "height": 1.7 }, "sounds": { "footsteps": "aidyn:footsteps/2" },
                "sheet": { "category": "Named", "aspect": "aidyn:aspect/2", "school": "aidyn:school/0", "level": 1, "attributes": {}, "skills": {}, "weaponSkills": {}, "weapons": {}, "damage": 1 } },
              { "id": "folk:script/wat", "label": "Wat", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Line", "speaker": "folk:entity/wat", "text": "Well met.", "links": [1] },
                { "index": 1, "kind": "Line", "speaker": "folk:entity/wat", "text": "Mind the beetle.", "effect": { "op": "script.end" } } ] },
              { "id": "folk:script/stage", "number": 0, "mode": "Cutscene", "entities": ["folk:entity/wat"], "nodes": [
                { "index": 0, "kind": "Line", "text": "", "setup": [{ "op": "actor.spawn", "entity": "folk:entity/wat", "mark": 1 }], "links": [1] },
                { "index": 1, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "folk:entity/wat", "request": "aidyn:request/12" }, "links": [2] },
                { "index": 2, "kind": "Line", "text": "There.", "effect": { "op": "script.end" } } ] }
            ]
            """, $$"""
            { "patch": "aidyn:chunk/0/I08", "objects": [
              { "type": "npc", "index": "folk:wat", "position": [{{X}}, {{Y}}, {{Z}}], "radius": 4, "entity": "folk:entity/wat", "home": "aidyn:mapobject/0/I08/folk:a", "flags": "Walks", "script": "folk:script/wat" },
              { "type": "wanderNode", "index": "folk:a", "position": [{{X}}, {{Y}}, {{Z}}], "wanderRadius": 0.5, "wait": 60, "flags": "Move", "next": ["aidyn:mapobject/0/I08/folk:b"],
                "errand": [{ "op": "actor.hold", "entity": "hbht:who/subject", "item": "folk:item/pan" }, { "op": "actor.animate", "entity": "hbht:who/subject", "request": "aidyn:request/12" }] },
              { "type": "wanderNode", "index": "folk:b", "position": [{{X + 5}}, {{Y}}, {{Z}}], "wanderRadius": 0.5, "wait": 60, "flags": "Move", "next": ["aidyn:mapobject/0/I08/folk:a"] },
              { "type": "npc", "index": "folk:lying", "position": [{{X - 4}}, {{Y}}, {{Z}}], "radius": 4, "entity": "folk:entity/wat", "pose": { "request": "aidyn:request/9" }, "home": "aidyn:mapobject/0/I08/folk:c", "flags": "Walks", "script": "folk:script/wat" },
              { "type": "wanderNode", "index": "folk:c", "position": [{{X - 4}}, {{Y}}, {{Z}}], "wanderRadius": 1, "wait": 240, "flags": "Move", "next": ["aidyn:mapobject/0/I08/folk:c"] } ] }
            """);
        // A copy, as the import is every test's.
        var beetle = fixture.Data.Set.GetJson(TestBattles.Rat)!.DeepClone();
        beetle["id"] = Beetle.ToString();
        beetle["body"]!["actor"] = Creature.ToString();
        File.WriteAllText(Path.Combine(folk, "records", "beetle.json"), beetle.ToJsonString());
        _set = PluginSet.Load([fixture.Data.Dir, folk]);
        // The story's party, casters among them, with nothing to strike, cast, flinch or fall by.
        var party = StorySaves.Game(fixture.Data.Set, 'A').Party.Members.Select(m => $$"""{ "patch": "{{m.Entity}}", "body": { "actor": "folk:actor/bare" } }""");
        var bare = _temp.Add("bare", ["aidyn", "folk"], ("party.json", $"[{string.Join(",", party)}, {{ \"patch\": \"{Beetle}\", \"body\": {{ \"actor\": \"folk:actor/bare\" }} }}]"));
        _bare = PluginSet.Load([fixture.Data.Dir, folk, bare]);
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>A mod with the three models, as bringing them in leaves it.</summary>
    private string Models(string id, params string[] records)
    {
        var mod = _temp.Add(id, ["aidyn"], [.. records.Select((r, i) => ($"{i}.json", r))]);
        var post = new MovingModels.Post().Animate("Idle", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0, 1]).Animate("Walk", "lower", "translation", [0, 1], [0, 0, 0, 0, 0, 1.2f]);
        foreach (var (name, file) in new[] { ("person", MovingModels.Exported("person")), ("creature", MovingModels.Exported("creature")), ("bare", post.Save()) })
        {
            var scene = RecordId.Parse($"{id}:scene/{name}");
            var model = MovingModel.Read(file, scene, []);
            Put("scene", name, model.Scene);
            foreach (var clip in model.Clips)
                Put("animation", $"{name}_{clip.Key}", clip.Clip);
            var actor = ActorMaking.Make(BringIn.ActorOf(scene), scene, model.Clips, c => RecordId.Parse($"{id}:animation/{name}_{c.Key}"));
            File.WriteAllText(Path.Combine(mod, "records", $"actor_{name}.json"), actor.ToJsonString());
        }
        return mod;

        void Put(string type, string name, byte[] bytes)
        {
            var path = Path.Combine(mod, "assets", id, type, name + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }

    private ActorMotion Motion(RecordId actor) => ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(actor), new Lcg(0))!;

    private static string StateOf(ActorMotion motion) => motion.Machine.Actor.States.Single(s => s.Index == motion.Machine.State).Animation.Key.Split('_')[^1];

    [Fact]
    public void TheModLoadsClean()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
    }

    /// <summary>Asked for each thing in turn, they do it at once, or once they've done what they're at, and go back to standing.</summary>
    [Fact]
    public void TheyDoAsTheyreAsked()
    {
        var motion = Motion(Person);
        string After(int request, int ticks)
        {
            for (var i = 0; i < ticks; i++)
                motion.TickMotion(request);
            return StateOf(motion);
        }
        Assert.Equal("idle", After(Body.Idle, 5));
        Assert.Equal("walk", After(Body.Walk, 200));
        Assert.Equal("run", After(Body.Run, 200));
        Assert.Equal("walk", After(Body.Sneak, 3));
        Assert.Equal("talk", After(ModelWords.Talk, 3));
        Assert.Equal("walk", After(Body.Walk, 3));
        Assert.Equal("idle", After(Body.Idle, 3));
        Assert.Equal("attack", After(12, 3));
        // A blow is struck to its end.
        Assert.Equal("attack", After(Body.Idle, 20));
        Assert.Equal("idle", After(Body.Idle, 200));
        Assert.Equal("bite", ((Func<string>)(() =>
        {
            motion = Motion(Creature);
            return After(12, 3);
        }))());
    }

    /// <summary>However long they walk, the body has gone as far as the feet have, which is what keeps them from sliding.</summary>
    [Fact]
    public void TheBodyGoesAsFastAsTheFeet()
    {
        var motion = Motion(Bare);
        for (var i = 0; i < 10; i++)
            motion.TickMotion(Body.Idle);
        var gone = 0f;
        for (var i = 0; i < 600; i++)
            gone += motion.TickMotion(Body.Walk).Z;
        Assert.Equal(12f, gone, 0.6f);
    }

    /// <summary>What they hold is in the hand, its blade ahead of them, and the hand goes with the arm.</summary>
    [Fact]
    public void ThePersonHasAHandAndTheGamesOwnSoDo()
    {
        var motion = Motion(Person);
        motion.TickMotion(Body.Idle);
        var hand = motion.Locator(0)!.Value;
        Assert.InRange(hand.Translation.Y, 0.7f, 1.1f);
        Assert.True(Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, hand)).Z > 0.8f);
        Assert.Equal(1, Vector3.TransformNormal(Vector3.UnitY, hand).Length(), 0.02f);
        Assert.NotNull(motion.Locator(1));
        Assert.NotNull(motion.Locator(2));
        Assert.InRange(motion.Locator(3)!.Value.Translation.Y, 1.3f, 1.7f);
        for (var i = 0; i < 25; i++)
            motion.TickMotion(12);
        Assert.True(Vector3.Distance(motion.Locator(0)!.Value.Translation, hand.Translation) > 0.2f);
    }

    private sealed class Host(PluginSet plugins) : NullTrekHost
    {
        private readonly Dictionary<Wanderer, ActorMotion> _motions = [];

        public ActorMotion Of(Wanderer wanderer) => _motions.TryGetValue(wanderer, out var motion) ? motion
            : _motions[wanderer] = ActorMotion.AsDrawn(plugins, plugins.Get<ActorRecord>(wanderer.Look.Actor), new Lcg(), wanderer.Pose)!;

        public override IRootMotion Motion(Wanderer wanderer) => Of(wanderer);
    }

    /// <summary>On a map they walk their round, do what they've an errand for with something in their hand, lie in a pose, and stop to talk.</summary>
    [Fact]
    public void InTrekTheyWalkHoldLieAndTalk()
    {
        var (game, host) = (GameState.NewGame(_set), new Host(_set));
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var trek = GameSession.Start(game, host, new ZoneEngine(game, new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld())),
            GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(X, Y + 1, Z - 6) }).Trek;
        trek.Peaceful = true;
        Wanderer One(string name) => trek.Wanderers.All.Single(w => w.Map.Record.ObjectId(w.Party).ToString().EndsWith($"folk:{name}", StringComparison.Ordinal));
        var (wat, lying) = (One("wat"), One("lying"));
        var (states, most) = (new HashSet<string>(), 0f);
        for (var tick = 0; tick < 2400; tick++)
        {
            trek.Tick(() => new PlayerInput(Vector2.Zero));
            states.Add(StateOf(host.Of(wat)));
            most = MathF.Max(most, wat.Body.Sphere.Position.X - wat.Map.Origin.X);
        }
        Assert.Superset(new HashSet<string> { "idle", "walk", "attack" }, states);
        Assert.True(most > X + 4);
        Assert.Equal(RecordId.Parse("aidyn:scene/0x0907"), wat.Held);
        Assert.Equal((true, "die"), (lying.Pose!.Lies, StateOf(host.Of(lying))));
        Assert.Equal(host.Of(lying).StateLength, host.Of(lying).Frame);

        ((IMapObjectHost)trek).Talk(wat.Map, wat.Party);
        Assert.Equal("Well met.", trek.Conversation?.Runner.Page?.Line.Text);
        states.Clear();
        for (var tick = 0; tick < 300; tick++)
        {
            // They speak with their hands at each line that comes up, once they've finished what they were at.
            if (tick == 150)
                trek.Press(MenuAction.Accept);
            trek.Tick(() => new PlayerInput(Vector2.Zero));
            states.Add(StateOf(host.Of(wat)));
        }
        Assert.Contains("talk", states);
    }

    [Fact]
    public void ACutSceneWaitsForWhatTheyDo()
    {
        var mapSet = new MapSetRecord(RecordId.Decimal(RecordTypes.MapSet, 99), "Test", 100);
        var chunk = new ChunkRecord(ChunkRecord.IdOf(99, 1, 1), mapSet.Id, 1, 1, RecordId.Decimal(RecordTypes.Terrain, 0), [new ReferencePointObject(1, new(20, 0, 20), 1, null, 1, "point 1", null)]);
        var scene = new CutScene(GameState.NewGame(_set), _set.Get<ScriptRecord>(RecordId.Parse("folk:script/stage")), new ScriptStart(), new CutSceneStage(mapSet, chunk, Worlds.Ground(0, 100, new Vector3(100, 0, 100))), new CueLog());
        scene.Start();
        var motion = Motion(Person);
        scene.Camera.Aim = scene.Actor(Wat)!.Body.Sphere.Position;
        var ticks = 0;
        for (; scene.Runner.Wait == ScriptWait.Animation; ticks++)
        {
            Assert.True(ticks < 1000);
            scene.Tick(_ => motion);
        }
        Assert.InRange(ticks, 70, 80);
        Assert.Empty(scene.Problems);
    }

    /// <summary>Battles come to an end with a creature of the mod's to fight, and with a whole party that has nothing but a walk and an idle, its casters among them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BattlesArePlayedThrough(bool bare)
    {
        var set = bare ? _bare : _set;
        var save = StorySaves.Game(set, 'A').Save();
        Parallel.For(1, 5, seed =>
        {
            var setup = FightSetup.Of(new BattleSetup(BattleSource.Wanderer, null, null, null, [new PartyEnemy(Beetle, 4, 4), new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x0269), 2, 2)], Arena: Battlefield.Chunk(3), Ambush: false,
                CutScene: false, EncounterFlag: null, Approach: 0, Pace: 2) { Size = (6, 6) });
            var spells = 0;
            var result = FightRunner.Play(set, save, setup, (uint)seed, PartyPolicies.All["player"](), SessionSettings.Original, end: b => spells = b.Combatants.Count(c => c.Party));
            Assert.NotEqual(FightEnd.Stalemate, result.End);
            Assert.True(result.Dealt > 0 && spells > 1);
        });
    }

    /// <summary>One that's struck down falls by its own death, or by the one that's made for want of it, and then is gone.</summary>
    [Fact]
    public void TheStruckDownFall()
    {
        foreach (var set in new[] { _set, _bare })
        {
            var built = TestBattles.Plain(set, enemies: [new PartyEnemy(Beetle, 2, 2)]);
            var zone = TestBattles.Zone(built);
            TestBattles.Turn(built, zone, _ => true);
            var beetle = built.Battle.Combatants.First(c => !c.Party);
            var fall = beetle.Actor!.Machine.Actor.StateFor(Battle.DeathRequest);
            Assert.NotNull(fall);
            beetle.Damage = beetle.Sheet.Hp;
            built.Battle.Land(beetle);
            var fell = false;
            for (var tick = 0; tick < 1000 && !beetle.Fallen; tick++)
            {
                built.Battle.Tick(zone);
                fell |= beetle.Actor.Machine.State == fall;
            }
            Assert.True(fell && beetle.Fallen);
        }
    }
}
