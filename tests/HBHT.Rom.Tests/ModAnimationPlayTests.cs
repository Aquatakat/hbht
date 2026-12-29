using System.Collections.Concurrent;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's own animation on NA 1.0's town guard, who has no fall (docs/formats/animation.md#a-mods-animations): his model written out, a fall made for it as an author's file would have it (<see cref="GuardFall"/>),
/// brought back, and played wherever an actor plays.
/// </summary>
public sealed class ModAnimationPlayTests : IDisposable
{
    private static readonly RecordId Guard = RecordId.Parse("aidyn:actor/0x2A58"), GuardScene = RecordId.Parse("aidyn:scene/0x2A46"), TownGuard = RecordId.Parse("aidyn:entity/0x0206"),
        Fall = RecordId.Parse("fallen:animation/fall"), Rise = RecordId.Parse("fallen:animation/rise"), Asleep = RecordId.Parse("fallen:request/asleep"), Sleeper = RecordId.Parse("fallen:actor/sleeper"),
        Stage = RecordId.Parse("fallen:script/stage");

    /// <summary>Two seconds between the first key and the last, both of them shown.</summary>
    private const int FallTicks = (int)(GuardFall.Seconds * 60) + 1;

    // Level ground with no one by, as PoseTests has it.
    private const float X = 40, Y = -20.7f, Z = 79.5f;

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _base, _set;

    public ModAnimationPlayTests(Na10Import fixture)
    {
        _base = fixture.Data.Set;
        var mod = _temp.Add("fallen", ["aidyn"], ("guard.json", """
            [
              { "patch": "aidyn:actor/0x2A58", "states": [
                { "index": "fallen:fall", "animation": "fallen:animation/fall", "branches": [{ "chance": 100, "state": 0 }] },
                { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/9", "chance": 100, "interrupts": true, "state": "fallen:fall" }] } }
              ] },
              { "id": "fallen:request/asleep", "label": "asleep", "onGround": true },
              { "id": "fallen:actor/sleeper", "scene": "aidyn:scene/0x2A70", "rootTransform": 2, "initialState": 0, "states": [
                { "index": 0, "animation": "aidyn:animation/0x2A80", "branches": [{ "request": "fallen:request/asleep", "chance": 100, "interrupts": true, "state": 1 }, { "chance": 100, "state": 0 }] },
                { "index": 1, "animation": "fallen:animation/fall", "branches": [{ "request": "fallen:request/asleep", "chance": 100, "interrupts": false, "state": 1 }, { "chance": 100, "state": 2 }] },
                { "index": 2, "animation": "fallen:animation/rise", "branches": [{ "chance": 100, "state": 0 }] } ] },
              { "patch": "aidyn:entity/0x0206", "combat": { "bystander": false } },
              { "patch": "aidyn:entity/0x0207", "body": { "actor": "fallen:actor/sleeper" } }
            ]
            """), ("i08.json", $$"""
            { "patch": "aidyn:chunk/0/I08", "objects": [
              {{Npc("fallen", 0, "aidyn:entity/0x0206", """ "pose": { "request": "aidyn:request/9" }, """)}},
              {{Npc("standing", 3, "aidyn:entity/0x0206", "")}},
              {{Npc("asleep", -3, "aidyn:entity/0x0207", """ "pose": { "request": "fallen:request/asleep", "start": 0, "stop": 1 }, """)}} ] }
            """), ("stage.json", """
            { "id": "fallen:script/stage", "number": 0, "mode": "Cutscene", "entities": ["aidyn:entity/0x0206"], "nodes": [
              { "index": 0, "kind": "Line", "text": "", "setup": [{ "op": "actor.spawn", "entity": "aidyn:entity/0x0206", "mark": 1 }], "links": [1] },
              { "index": 1, "kind": "Line", "text": "", "effect": { "op": "actor.animate", "entity": "aidyn:entity/0x0206", "request": "aidyn:request/9" }, "links": [2] },
              { "index": 2, "kind": "Line", "text": "He fell.", "effect": { "op": "script.end" } } ] }
            """));
        var file = new BlenderFile(AnimatedModel.Write(_base, Guard, r => _base.Get<RequestRecord>(r).Label)).Without();
        file.Animate("Fall", GuardFall.Channels(file));
        Put("fall", AnimationReader.Read(file.Save(), null, s => SceneJoints.For(_base, s)).Clip);
        // Walks forward by the root as it goes, a unit in a second.
        file = new BlenderFile(AnimatedModel.Write(_base, Guard, _ => "")).Without();
        file.Animate("Rise", [("transform 2", "translation", [0, 1], [0, 0, 0, 0, 0, 1]), ("transform 21", "rotation", [0, 1], [0, 0, 0, 1, 0.5f, 0, 0, 0.8660254f])]);
        Put("rise", AnimationReader.Read(file.Save(), null, s => SceneJoints.For(_base, s)).Clip);
        _set = PluginSet.Load([fixture.Data.Dir, mod]);

        void Put(string name, byte[] clip)
        {
            var path = Path.Combine(mod, "assets", "fallen", "animation", name + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, clip);
        }
    }

    public void Dispose() => _temp.Dispose();

    private static string Npc(string name, float across, string who, string more)
    {
        var at = FormattableString.Invariant($"[{X + across}, {Y}, {Z}]");
        return $$"""
            { "type": "npc", "index": "fallen:{{name}}", "position": {{at}}, "radius": 4, "entity": "{{who}}", "facing": [0, 0, 1], {{more}} "home": "aidyn:mapobject/0/I08/fallen:{{name}}_home", "flags": "Walks", "script": "aidyn:script/0x052C" },
            { "type": "wanderNode", "index": "fallen:{{name}}_home", "position": {{at}}, "wanderRadius": 1, "wait": 240, "flags": "Move", "next": ["aidyn:mapobject/0/I08/fallen:{{name}}_home"] }
            """;
    }

    // ---- The files -------------------------------------------------------------------------------------------------------

    [Fact]
    public void TheModLoadsCleanAndOnlyItsOwnScenesAreAnyDifferent()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        Assert.Equal([Fall], _set.SceneFile(GuardScene)!.Clips.Select(c => c.Id));
        Assert.Equal([Fall, Rise], _set.SceneFile(RecordId.Parse("aidyn:scene/0x2A70"))!.Clips.Select(c => c.Id));
        foreach (var scene in _set.All<ActorRecord>(RecordTypes.Actor).Select(a => a.Scene).Distinct().Where(s => _set.SceneFile(s)!.Clips.Count == 0))
            Assert.Equal(_base.FindAsset(scene, "glb"), _set.SceneFile(scene)!.Path);

        // The guard's own animations have every key they had.
        using var was = SceneAsset.Parse(_base.SceneFile(GuardScene)!.Read());
        using var now = SceneAsset.Parse(_set.SceneFile(GuardScene)!.Read());
        var (before, after) = (was.Reader.Root.GetProperty("animations"), now.Reader.Root.GetProperty("animations"));
        Assert.Equal(before.GetArrayLength() + 1, after.GetArrayLength());
        for (var i = 0; i < before.GetArrayLength(); i++)
        {
            var channels = GlbReader.Channels(before[i]).ToList();
            Assert.Equal(channels, GlbReader.Channels(after[i]).Take(channels.Count));
            Assert.All(channels, c => Assert.Equal(was.Reader.Floats(c.Keys), now.Reader.Floats(c.Keys)));
        }
    }

    /// <summary>A guard without the fall goes tick for tick as one with it does, till he's asked to fall.</summary>
    [Fact]
    public void AGuardWithAFallStandsWalksAndRunsAsOneWithout()
    {
        var (was, now) = (ActorMotion.AsDrawn(_base, _base.Get<ActorRecord>(Guard), new Lcg(5))!, ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(Guard), new Lcg(5))!);
        for (var tick = 0; tick < 3000; tick++)
        {
            var request = (tick / 200 % 5) switch { 1 => Body.Walk, 2 => Body.Run, 3 => Body.Sneak, 4 => 12, _ => Body.Idle };
            Assert.Equal(was.TickMotion(request), now.TickMotion(request));
            Assert.Equal((was.Machine.State, was.Frame, was.StateLength, was.Entered), (now.Machine.State, now.Frame, now.StateLength, now.Entered));
            Assert.Equal(was.Locator(0), now.Locator(0));
        }
    }

    /// <summary>
    /// Every actor's model can be written out and an animation of its own brought back as it was: each node where it was at each tick, but for a root that goes up, down or across, which the game doesn't draw and the parts
    /// under it take instead, so it's the whole that's compared.
    /// </summary>
    [Fact]
    public void EveryActorsModelGoesOutAndItsAnimationComesBack()
    {
        var wrong = new ConcurrentBag<string>();
        var count = 0;
        Parallel.ForEach(_base.All<ActorRecord>(RecordTypes.Actor).Select(a => a.Scene).Distinct(), scene =>
        {
            var glb = _base.SceneFile(scene)!.Read();
            using var was = SceneAsset.Parse(glb);
            var joints = SceneJoints.Read(was.Reader);
            if (!was.Reader.Root.TryGetProperty("animations", out var animations) || joints.All.Count == 0)
                return;
            var animation = GlbReader.AnimationOf(animations[0])!.Value;
            var length = was.Clips(2).Clip(animation)!.Length;
            ReadAnimation read;
            try
            {
                read = AnimationReader.Read(new BlenderFile(AnimatedModel.Write(glb, scene, _ => null)).Save(), $"borg6 {animation.HexValue}", _ => joints);
            }
            catch (InvalidDataException e) when (e.Message.Contains("leaves the model standing", StringComparison.Ordinal))
            {
                return;
            }
            Interlocked.Increment(ref count);
            if (read.Notes.Count > 0)
                wrong.Add($"{scene} {animation}: {string.Join(" ", read.Notes)}");
            using var now = SceneAsset.Parse(ModClip.AddTo(glb, scene, [(Fall, ModClip.Read(read.Clip))]));
            foreach (var key in new[] { 0, length / 3, length - 1 })
            {
                var (a, b) = (Posed(was, animation, key), Posed(now, Fall, key));
                // The root's own node is left out, as its height isn't kept.
                var off = joints.All.Values.Where(j => j.Transform != SceneJoints.Root).Select(j => (j.Transform, Off: Distance(a[j.Node], b[j.Node]))).MaxBy(x => x.Off);
                if (off.Off > 0.002f)
                    wrong.Add($"{scene} {animation} at {key}: transform {off.Transform} is {off.Off} off");
            }
        });
        Assert.True(wrong.IsEmpty, string.Join("\n", wrong.Take(20)));
        Assert.InRange(count, 150, 203);
    }

    private static float Distance(Matrix4x4 a, Matrix4x4 b)
    {
        var most = 0f;
        // A unit along each way from it, against how large it has the model.
        foreach (var at in new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            most = MathF.Max(most, Vector3.Distance(Vector3.Transform(at, a), Vector3.Transform(at, b)) / MathF.Max(1, Vector3.Transform(at, a).Length()));
        return most;
    }

    /// <summary>Every node of a scene in its space, at a key of an animation.</summary>
    private static Matrix4x4[] Posed(SceneAsset scene, RecordId animation, int key)
    {
        var nodes = scene.Reader.Root.GetProperty("nodes");
        var channels = GlbReader.Channels(scene.Reader.Root.GetProperty("animations").EnumerateArray().Single(a => GlbReader.AnimationOf(a) == animation)).ToLookup(c => c.Node);
        var parents = new int?[nodes.GetArrayLength()];
        for (var i = 0; i < parents.Length; i++)
        {
            if (nodes[i].TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                    parents[child.GetInt32()] = i;
            }
        }
        var world = new Matrix4x4?[parents.Length];
        for (var i = 0; i < parents.Length; i++)
            World(i);
        return [.. world.Select(w => w!.Value)];

        Matrix4x4 World(int node)
        {
            if (world[node] is { } known)
                return known;
            var rest = GlbReader.Rest(nodes[node]);
            var (t, r, s) = (rest.Translation, rest.Rotation, rest.Scale);
            foreach (var channel in channels[node])
            {
                var keys = scene.Reader.Floats(channel.Keys);
                var width = channel.Path == GlbReader.Rotation ? 4 : 3;
                var k = Math.Min(key, keys.Length / width - 1) * width;
                if (width == 4)
                    r = Quaternion.Normalize(new Quaternion(keys[k], keys[k + 1], keys[k + 2], keys[k + 3]));
                else if (channel.Path == GlbReader.Scale)
                    s = new Vector3(keys[k], keys[k + 1], keys[k + 2]);
                else
                    t = new Vector3(keys[k], keys[k + 1], keys[k + 2]);
            }
            var local = Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(r) * Matrix4x4.CreateTranslation(t);
            return (world[node] = parents[node] is { } parent ? local * World(parent) : local).Value;
        }
    }

    /// <summary>The three town guards are put together alike, so one's fall is all of theirs.</summary>
    [Fact]
    public void OneGuardsFallIsAllThreeGuards()
    {
        var clip = ModClip.For(_set, Fall)!;
        Assert.Equal((GuardScene, FallTicks), (clip.Scene, clip.Length));
        foreach (var guard in new[] { 0x2A58, 0x2A82, 0x2AAE })
        {
            var scene = _base.Get<ActorRecord>(RecordId.Hex(RecordTypes.Actor, guard)).Scene;
            Assert.Null(clip.Misfit(SceneJoints.For(_base, scene)!, scene));
        }
        var brenna = _base.Get<ActorRecord>(RecordId.Parse("aidyn:actor/0x29E3")).Scene;
        Assert.StartsWith("It was made for aidyn:scene/0x2A46, and", clip.Misfit(SceneJoints.For(_base, brenna)!, brenna), StringComparison.Ordinal);
    }

    // ---- Playing ---------------------------------------------------------------------------------------------------------

    /// <summary>His hips come down and his hand to the ground, over as many ticks as his author gave it, and it's held at its end as a death is.</summary>
    [Fact]
    public void TheFallLastsAsLongAsItsKeysAndIsHeldAtItsEnd()
    {
        var motion = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(Guard), new Lcg(0))!;
        var body = new Body(new Vector3(0, 100, 0), 0.5f) { Request = Body.Dying };
        var mortal = body.Mortal(motion);
        mortal.Tick(Body.Dying);
        Assert.Equal((FallTicks, 1), (motion.StateLength, motion.Frame));
        var standing = motion.Locator(0)!.Value.Translation.Y;
        // The tick after it's entered doesn't move it on, as with any state that has no branch for its own request.
        mortal.Tick(Body.Dying);
        for (var tick = 2; tick <= FallTicks; tick++)
        {
            mortal.Tick(Body.Dying);
            Assert.Equal(tick, motion.Frame);
        }
        Assert.InRange(motion.Locator(0)!.Value.Translation.Y, -0.1f, 0.2f);
        Assert.True(standing > 0.6f, $"{standing}");
        for (var tick = 0; tick < 100; tick++)
            mortal.Tick(Body.Dying);
        Assert.Equal(FallTicks, motion.Frame);
    }

    /// <summary>A walk of a mod's carries its body as the base's do: by its root, to the end of it.</summary>
    [Fact]
    public void ItsRootCarriesTheBody()
    {
        var motion = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(Sleeper), new Lcg(0))!;
        motion.Enter(2);
        Assert.Equal(61, motion.StateLength);
        Assert.All(Enumerable.Range(2, 60).Select(_ => motion.Tick(0)), g => Assert.Equal(1 / 60f, g, 1e-5f));
        // It's over, and he stands where it left him.
        Assert.Equal((0f, 0), (motion.Tick(0), motion.Machine.State));
    }

    private sealed class Host(PluginSet plugins) : NullTrekHost
    {
        private readonly Dictionary<Wanderer, ActorMotion> _motions = [];

        public ActorMotion Of(Wanderer wanderer) => _motions.TryGetValue(wanderer, out var motion) ? motion
            : _motions[wanderer] = ActorMotion.AsDrawn(plugins, plugins.Get<ActorRecord>(wanderer.Look.Actor), new Lcg(), wanderer.Pose)!;

        public override IRootMotion Motion(Wanderer wanderer) => Of(wanderer);
    }

    [Fact]
    public void AGuardLiesHoldingItAndASleeperGoesOnWithARequestThatsOnTheGround()
    {
        var (game, host) = (GameState.NewGame(_set), new Host(_set));
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var trek = GameSession.Start(game, host, new ZoneEngine(game, streamer), GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(X, Y + 1, Z - 6) }).Trek;
        trek.Peaceful = true;
        Wanderer One(string name) => trek.Wanderers.All.Single(w => w.Map.Record.ObjectId(w.Party).ToString().EndsWith($"fallen:{name}", StringComparison.Ordinal));

        var (fallen, asleep, standing) = (One("fallen"), One("asleep"), One("standing"));
        for (var tick = 0; tick < 400; tick++)
        {
            trek.Tick(() => new PlayerInput(Vector2.Zero));
            Assert.Equal((FallTicks, FallTicks), (host.Of(fallen).Frame, host.Of(fallen).StateLength));
        }
        Assert.True(fallen.Pose!.Lies);
        Assert.InRange(host.Of(fallen).Locator(0)!.Value.Translation.Y, -0.1f, 0.2f);
        // One that goes on is on the ground too, as its request says so.
        Assert.Equal((true, true), (asleep.Pose!.Plays, asleep.Pose.Lies));
        Assert.Equal(1, host.Of(asleep).Machine.State);
        Assert.Null(standing.Pose);
        Assert.Contains(Asleep, Poses.For(_set, RecordId.Parse("aidyn:entity/0x0207"))!);
    }

    [Fact]
    public void ACutSceneWaitsForItAndTheBodyLiesThere()
    {
        var corner = new Vector3(100, 0, 100);
        var mapSet = new MapSetRecord(RecordId.Decimal(RecordTypes.MapSet, 99), "Test", 100);
        var chunk = new ChunkRecord(ChunkRecord.IdOf(99, 1, 1), mapSet.Id, 1, 1, RecordId.Decimal(RecordTypes.Terrain, 0), [new ReferencePointObject(1, new(20, 0, 20), 1, null, 1, "point 1", null)]);
        var scene = new CutScene(GameState.NewGame(_set), _set.Get<ScriptRecord>(Stage), new ScriptStart(), new CutSceneStage(mapSet, chunk, Worlds.Ground(0, 100, corner)), new CueLog());
        scene.Start();
        var motions = new Dictionary<CutSceneActor, ActorMotion>();
        ActorMotion Of(CutSceneActor actor) => motions.TryGetValue(actor, out var m) ? m : motions[actor] = ActorMotion.AsDrawn(_set, _set.Get<ActorRecord>(actor.Look.Actor), new Lcg(1))!;
        var guard = scene.Actor(TownGuard)!;
        scene.Camera.Aim = guard.Body.Sphere.Position;
        var ticks = 0;
        for (; scene.Runner.Wait == ScriptWait.Animation; ticks++)
        {
            Assert.True(ticks < 1000);
            scene.Tick(Of);
        }
        // Its length, counted from the tick the actor's asked, as for the game's own.
        Assert.InRange(ticks, FallTicks, FallTicks + 1);
        for (var i = 0; i < 200; i++)
            scene.Tick(Of);
        Assert.Equal((FallTicks, FallTicks), (Of(guard).Frame, Of(guard).StateLength));
        Assert.Empty(scene.Problems);
    }

    /// <summary>A guard who's struck down in a battle, which the game's guards keep out of, falls by it, and lies as long as it takes before he's taken off.</summary>
    [Fact]
    public void AGuardFallsInABattle()
    {
        var built = TestBattles.Plain(_set, enemies: [new PartyEnemy(TownGuard, 2, 2)]);
        var zone = TestBattles.Zone(built);
        TestBattles.Turn(built, zone, _ => true);
        var guard = built.Battle.Combatants.First(c => !c.Party);
        var fall = guard.Actor!.Machine.Actor.StateFor(Battle.DeathRequest);
        Assert.NotNull(fall);
        guard.Damage = guard.Sheet.Hp;
        built.Battle.Land(guard);
        Assert.True(guard.Sheet.IsDead);
        var (falling, last) = (0, 0);
        for (var tick = 0; tick < 1000 && !guard.Fallen; tick++)
        {
            built.Battle.Tick(zone);
            if (guard.Actor.Machine.State == fall)
                (falling, last) = (falling + 1, guard.Actor.Frame);
        }
        Assert.True(guard.Fallen);
        Assert.Equal(FallTicks, last);
        // The tick after it's entered doesn't move it on.
        Assert.Equal(FallTicks + 1, falling);
    }
}
