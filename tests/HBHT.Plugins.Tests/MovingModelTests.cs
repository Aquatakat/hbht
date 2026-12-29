using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A mod's own model that moves (docs/formats/animation.md#a-mods-actors), from what Blender exported of two made here (<see cref="MovingModels"/>) and from small ones by hand: what it looks like at each tick, what its animations
/// are taken for, what it's told of it, and the actor that's made of it.
/// </summary>
public sealed class MovingModelTests : IDisposable
{
    private static readonly RecordId Scene = RecordId.Parse("mymod:scene/person"), Actor = RecordId.Parse("mymod:actor/person");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly (RecordId, string)[] Labels = [(Requests.Id(0), "Idle"), (Requests.Id(2), "Walk"), (Requests.Id(9), "Dying"), (RecordId.Parse("mymod:request/juggle"), "juggling")];

    private static ReadModel Read(byte[] file) => MovingModel.Read(file, Scene, Labels);

    private static ReadModel Read(string name) => Read(MovingModels.Exported(name));

    private static string Refused(byte[] file) => Assert.Throws<InvalidDataException>(() => Read(file)).Message;

    private static MovingModels.Post Stands(MovingModels.Post post) => post.Animate("Idle", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0, 1]);

    private static void Near(Vector3 wanted, Vector3 is_, float by = 1e-4f) => Assert.True(Vector3.Distance(wanted, is_) < by, $"{is_}, not {wanted}");

    // ---- As it's drawn ---------------------------------------------------------------------------------------------------

    /// <summary>Its scene with one of its clips, by which any corner of it can be found at any tick as it's drawn, its root's place left to the body.</summary>
    private sealed class Drawn
    {
        private readonly List<(int Node, Vector3[] At, int[]? Joints, float[]? Weights, SceneSkin? Skin)> _parts = [];
        private readonly int[] _parents;
        private readonly (Vector3[] T, Quaternion[] R, Vector3[] S)[] _keys;
        private readonly Dictionary<string, int> _byName = [];

        public Drawn(ReadModel model, string key)
        {
            var clip = model.Clips.Single(c => c.Key == key);
            using var scene = SceneAsset.Parse(ModClip.AddTo(model.Scene, Scene, [(RecordId.Parse($"mymod:animation/{key}"), ModClip.Read(clip.Clip))]));
            Length = ModClip.Read(clip.Clip).Length;
            var root = scene.Reader.Root;
            var nodes = root.GetProperty("nodes").EnumerateArray().ToList();
            _parents = [.. nodes.Select(_ => -1)];
            _keys = [.. nodes.Select(GlbReader.Rest).Select(r => (new[] { r.Translation }, new[] { r.Rotation }, new[] { r.Scale }))];
            for (var i = 0; i < nodes.Count; i++)
            {
                _byName[nodes[i].GetProperty("name").GetString()!] = i;
                if (nodes[i].TryGetProperty("extras", out var extras) && extras.TryGetProperty(ExtrasKeys.Bone, out var bone))
                    _byName.TryAdd(bone.GetString()!, i);
                foreach (var child in nodes[i].TryGetProperty("children", out var children) ? children.EnumerateArray().Select(c => c.GetInt32()) : [])
                    _parents[child] = i;
                if (!nodes[i].TryGetProperty("mesh", out var mesh))
                    continue;
                foreach (var a in root.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray().Select(p => p.GetProperty("attributes")))
                {
                    var skin = scene.Extras.Skins.SingleOrDefault(s => s.Node == nodes[i].GetProperty("name").GetString());
                    _parts.Add((i, Threes(scene.Reader.Floats(a.GetProperty("POSITION").GetInt32())), skin is null ? null : scene.Reader.Indices(a.GetProperty("JOINTS_0").GetInt32(), 4),
                        skin is null ? null : scene.Reader.Floats(a.GetProperty("WEIGHTS_0").GetInt32()), skin));
                }
            }
            foreach (var channel in GlbReader.Channels(root.GetProperty("animations")[0]))
            {
                var values = scene.Reader.Floats(channel.Keys);
                _keys[channel.Node] = channel.Path switch
                {
                    GlbReader.Translation => _keys[channel.Node] with { T = Threes(values) },
                    GlbReader.Scale => _keys[channel.Node] with { S = Threes(values) },
                    _ => _keys[channel.Node] with { R = [.. values.Chunk(4).Select(q => new Quaternion(q[0], q[1], q[2], q[3]))] },
                };
            }
        }

        public int Length { get; }

        private static Vector3[] Threes(float[] values) => [.. values.Chunk(3).Select(v => new Vector3(v[0], v[1], v[2]))];

        /// <summary>How far forward the body has been moved by a tick.</summary>
        public float Along(int tick) => At(_keys[0].T, tick).Z;

        private static T At<T>(T[] keys, int tick) => keys[Math.Min(tick, keys.Length - 1)];

        public Matrix4x4 World(string name, int tick) => World(_byName[name], tick);

        private Matrix4x4 World(int node, int tick)
        {
            var world = Matrix4x4.Identity;
            for (; node >= 0; node = _parents[node])
                world *= Matrix4x4.CreateScale(At(_keys[node].S, tick)) * Matrix4x4.CreateFromQuaternion(At(_keys[node].R, tick)) * Matrix4x4.CreateTranslation(node == 0 ? Vector3.Zero : At(_keys[node].T, tick));
            return world;
        }

        public Vector3[] Corners(int tick) => [.. _parts.SelectMany(p =>
        {
            if (p.Skin is not { } skin)
                return p.At.Select(v => Vector3.Transform(v, World(p.Node, tick)));
            var by = skin.Joints.Select((j, i) => skin.Binds[i] * World(SceneNames.Transform(j), tick)).ToArray();
            return p.At.Select((v, i) => Enumerable.Range(4 * i, 4).Aggregate(Vector3.Zero, (sum, k) => sum + Vector3.Transform(v, by[p.Joints![k]]) * p.Weights![k]));
        })];
    }

    /// <summary>What it looks like doesn't hang on how the rig was made: the same person on an armature a hundred times too big, shrunk and turned, exported another way, is the same at every tick of everything they do.</summary>
    [Fact]
    public void APersonIsTheSameWhateverTheirArmatureStandsBy()
    {
        var (plain, scaled) = (Read("person"), Read("person_cm"));
        Assert.Equal(plain.Clips.Select(c => c.Key), scaled.Clips.Select(c => c.Key));
        Assert.Equal(1.7f, plain.Height, 0.03f);
        foreach (var key in plain.Clips.Select(c => c.Key))
        {
            var (a, b) = (new Drawn(plain, key), new Drawn(scaled, key));
            Assert.Equal(a.Length, b.Length);
            for (var tick = 0; tick < a.Length; tick += 7)
            {
                foreach (var (x, y) in a.Corners(tick).Zip(b.Corners(tick)))
                    Near(x, y, 2e-3f);
                Assert.Equal(a.Along(tick), b.Along(tick), 0.02f);
                Near(a.World("locator 0", tick).Translation, b.World("locator 0", tick).Translation, 2e-3f);
                Near(Vector3.TransformNormal(Vector3.UnitY, a.World("locator 0", tick)), Vector3.TransformNormal(Vector3.UnitY, b.World("locator 0", tick)), 5e-3f);
            }
        }
    }

    /// <summary>As the body goes forward, the foot that's on the ground stays where it is on it.</summary>
    [Theory]
    [InlineData("person", 0.6f)]
    [InlineData("creature", 0.4f)]
    public void FeetDontSlide(string name, float most)
    {
        var walk = new Drawn(Read(name), "walk");
        var (slid, went, on) = (0f, 0f, 0);
        var ground = Enumerable.Range(0, walk.Length).Min(t => walk.Corners(t).Min(c => c.Y)) + 0.015f;
        Assert.InRange(ground, -0.01f, 0.05f);
        for (var tick = 0; tick + 1 < walk.Length; tick++)
        {
            var (now, next) = (walk.Corners(tick), walk.Corners(tick + 1));
            var step = walk.Along(tick + 1) - walk.Along(tick);
            went += step;
            foreach (var (a, b) in now.Zip(next).Where(p => p.First.Y < ground && p.Second.Y < ground))
                (slid, on) = (slid + MathF.Abs(b.Z + step - a.Z), on + 1);
        }
        Assert.True(on > 0 && went > most, $"It went {went} in a stride.");
        // A little of it is what the body makes up for the ticks it stands still.
        Assert.True(slid / on < 0.2f * went / walk.Length, $"Its feet slid {slid / on} a tick, of {went / walk.Length}.");
    }

    [Fact]
    public void ACreatureInPartsIsTheSameByOneAnimationOrOneToEachPart()
    {
        var (whole, apart) = (Read("creature"), Read("creature_apart"));
        Assert.Equal(["idle", "walk", "die", "bite"], whole.Clips.Select(c => c.Key).OrderBy(k => Array.IndexOf(["idle", "walk", "die", "bite"], k)));
        Assert.Equal(whole.Clips.Select(c => c.Key), apart.Clips.Select(c => c.Key));
        foreach (var key in whole.Clips.Select(c => c.Key))
        {
            var (a, b) = (new Drawn(whole, key), new Drawn(apart, key));
            for (var tick = 0; tick < Math.Min(a.Length, b.Length); tick += 5)
            {
                foreach (var (x, y) in a.Corners(tick).Zip(b.Corners(tick)))
                    Near(x, y, 2e-3f);
            }
        }
        Assert.Empty(SceneAsset.Parse(whole.Scene).Extras.Skins);
    }

    /// <summary>What only pulls the rig about in the author's program isn't kept, and what's kept is known by its name.</summary>
    [Fact]
    public void ControlsAreLeftOutAndBonesKeepTheirNames()
    {
        using var file = GlbReader.Parse(Read("person").Scene);
        var joints = SceneJoints.Read(file);
        Assert.NotNull(joints.Find("hand.R"));
        Assert.Null(joints.Find("ik_foot.L"));
        Assert.Equal("forearm.R", joints.All[joints.Find("hand.R")!.Parent!.Value].Name);
        Assert.Null(SceneNames.TryTransform("transform 2", out var root) ? joints.All[root].Bone : "");
        // Several meshes and materials on one armature, each with its own.
        Assert.True(file.Root.GetProperty("materials").GetArrayLength() > 2);
        Assert.Equal(2, SceneExtras.Read(file).Skins.Count);
    }

    // ---- What a file may have that Blender's doesn't ---------------------------------------------------------------------

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(true, 4)]
    public void JointsOfEitherSizeAndUpToFourToACornerAreAsTheyAre(bool wide, int influences)
    {
        var model = Read(Stands(new MovingModels.Post(wide, influences)).Animate("Attack", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0.70710677f, 0.70710677f]).Save());
        Assert.DoesNotContain(model.Notes, n => n.Contains("four"));
        var attack = new Drawn(model, "attack");
        Assert.Equal(61, attack.Length);
        // Its top is over to the side a quarter turn about where the upper bone begins, and its foot is where it was.
        Near(new Vector3(-0.9f, 0.75f, -0.15f), attack.Corners(60)[4]);
        Near(new Vector3(-0.15f, 0, -0.15f), attack.Corners(60)[0]);
    }

    [Fact]
    public void MoreThanFourBonesToACornerIsSaidAndTheMostOfItKept()
    {
        var model = Read(Stands(new MovingModels.Post(influences: 6)).Save());
        Assert.Contains(model.Notes, n => n.StartsWith("4 of its corners are moved by more than four bones") && n.Contains("Limit Total"));
        Near(new Vector3(-0.15f, 0, -0.15f), new Drawn(model, "idle").Corners(0)[0]);
        // It's kept in the file, for the check.
        Assert.Equal(model.Notes, AssetCheck.Of(RecordTypes.Scene, model.Scene).Notes);
    }

    [Fact]
    public void ACornerNoBoneHasStaysAndIsSaid()
    {
        var model = Read(Stands(new MovingModels.Post(loose: true)).Animate("Attack", "lower", "translation", [0, 1], [0, 0, 0, 0, 1, 0]).Save());
        Assert.Contains(model.Notes, n => n.Contains("isn't weighted to any bone"));
        var corners = new Drawn(model, "attack").Corners(60);
        Near(new Vector3(-0.15f, 0, -0.15f), corners[0]);
        Near(new Vector3(0.15f, 1, -0.15f), corners[1]);
    }

    /// <summary>A mesh is where its bones are, whatever its own object and its armature's say, as glTF has it.</summary>
    [Fact]
    public void AnArmatureThatsTurnedShrunkAndMovedStandsAsItDoes()
    {
        var over = Matrix4x4.CreateScale(0.01f) * Matrix4x4.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 0, 0.1f);
        var post = Stands(new MovingModels.Post(armature: over));
        Assert.Equal(90, (float)post.Json["nodes"]![2]!["translation"]![2]!, 1e-3f);
        var model = Read(post.Save());
        Assert.Equal(1.8f, model.Height, 1e-3f);
        Assert.Equal(new Drawn(model, "idle").Corners(0).Max(c => c.Y), SceneMesh.Read(model.Scene).Max(t => MathF.Max(t.A.Y, MathF.Max(t.B.Y, t.C.Y))), 1e-3f);
    }

    [Fact]
    public void KeysThatStepAndCurveAreFollowed()
    {
        var model = Read(Stands(new MovingModels.Post()).Animate("Hit", "upper", "translation", [0, 0.5f, 1], [0, 0.9f, 0, 0, 1.9f, 0, 0, 0.9f, 0], "STEP")
            .Animate("Cast", "upper", "translation", [0, 1], [0, 0, 0, 0, 0.9f, 0, 0, 0, 0, 0, 0, 0, 0, 1.9f, 0, 0, 0, 0], "CUBICSPLINE").Save());
        var (hit, cast) = (new Drawn(model, "hit"), new Drawn(model, "cast"));
        Assert.Equal([1.8f, 1.8f, 2.8f, 2.8f, 1.8f], new[] { 0, 29, 30, 59, 60 }.Select(t => MathF.Round(hit.Corners(t)[4].Y, 3)));
        // A curve that's flat at both ends is a sixth of the way at a quarter of the time.
        Assert.Equal(1.8f + 0.15625f, cast.Corners(15)[4].Y, 1e-3f);
        Assert.Equal(2.3f, cast.Corners(30)[4].Y, 1e-3f);
    }

    [Fact]
    public void WhatCantBeUsedIsSaidInItsAuthorsWords()
    {
        var inside = Stands(new MovingModels.Post());
        inside.Json["nodes"]![0]!["scale"] = new JsonArray(-1, 1, 1);
        Assert.Contains("negative scale", Refused(inside.Save()));
        Assert.Contains("minutes", Refused(new MovingModels.Post().Animate("Idle", "upper", "rotation", [0, 900], [0, 0, 0, 1, 0, 0, 0, 1]).Save()));
        // The unmoving copy of it is refused too, in words of what to do.
        Assert.Contains("bring it in", AssetCheck.Of(RecordTypes.Scene, Stands(new MovingModels.Post()).Save()).Problem);
        var bad = Stands(new MovingModels.Post());
        bad.Json["skins"]![0]!["joints"] = new JsonArray(1);
        Refused(bad.Save());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoBrokenFileIsAnythingButRefused(bool hasShapes)
    {
        var post = Stands(new MovingModels.Post(wide: true, influences: 3)).Animate("Walk", "lower", "translation", [0, 1], [0, 0, 0, 0, 0, 1]);
        var whole = (hasShapes ? post.Shape("smile", 5, 0.1f).Animate("Talk", "Post", "weights", [0, 1], [0, 1]) : post).Save();
        var random = new Random(8);
        var read = 0;
        for (var i = 0; i < 4000; i++)
        {
            var broken = (byte[])whole.Clone();
            for (var n = random.Next(1, 4); n > 0; n--)
                broken[random.Next(broken.Length)] = (byte)random.Next(256);
            if (!MovingModel.Moves(broken))
                continue;
            try
            {
                Assert.Null(AssetCheck.Of(RecordTypes.Scene, Read(broken).Scene).Problem);
                read++;
            }
            catch (InvalidDataException)
            {
            }
        }
        Assert.True(read > 100);
        // And one that says it's been made ready.
        var ready = Read(whole).Scene;
        for (var i = 0; i < 3000; i++)
        {
            var broken = (byte[])ready.Clone();
            broken[random.Next(broken.Length)] = (byte)random.Next(256);
            AssetCheck.Of(RecordTypes.Scene, broken);
        }
    }

    /// <summary>Blender leaves out a picture it can't find the file of, and says so only in its console.</summary>
    [Fact]
    public void APictureThatWasLeftOutIsSaid()
    {
        static void Lose(JsonObject json)
        {
            json["materials"]![0]!["pbrMetallicRoughness"]!.AsObject().Remove("baseColorTexture");
            json["meshes"]![0]!["primitives"]![0]!["attributes"]!.AsObject().Remove("COLOR_0");
        }
        Assert.Contains(AssetCheck.Of(RecordTypes.Scene, TestArt.Hut(Lose)).Notes, n => n.Contains("is plain white") && n.Contains("Find Missing Files"));
        Assert.DoesNotContain(AssetCheck.Of(RecordTypes.Scene, TestArt.Hut()).Notes, n => n.Contains("white"));
    }

    // ---- What it does ----------------------------------------------------------------------------------------------------

    private static RecordId[] For(ReadModel model, string key) => [.. model.Clips.Single(c => c.Key == key).For];

    [Theory]
    [InlineData("Armature|Walk_Cycle", 2)]
    [InlineData("mixamo.com|Running", 3)]
    [InlineData("standing_idle.001", 0)]
    [InlineData("Run Attack", ModelWords.AnyAttack)]
    [InlineData("SwordSlash", 12)]
    [InlineData("HitReact", 7)]
    [InlineData("DEATH", 9)]
    [InlineData("TalkLoop", 4)]
    [InlineData("Backflip", null)]
    [InlineData("Armature|ArmatureAction", null)]
    public void AnAnimationIsForWhatItsNameSays(string name, int? request) => Assert.Equal(request, ModelWords.For(name, Labels)?.Number);

    [Fact]
    public void AModsOwnRequestIsFoundByWhatItsCalled()
    {
        var found = ModelWords.For("Juggling", Labels)!.Value;
        Assert.Equal((RecordId.Parse("mymod:request/juggle"), "juggling"), (found.Request, found.Key));
    }

    [Theory]
    [InlineData("hand.R", false, 0)]
    [InlineData("mixamorig:RightHand", false, 0)]
    [InlineData("Hand_L", false, 1)]
    [InlineData("forearm.L", false, 2)]
    [InlineData("mixamorig:Head", false, 3)]
    [InlineData("weapon", true, 0)]
    [InlineData("Shield", true, 2)]
    [InlineData("locator 1", true, 1)]
    [InlineData("ik_hand.R", false, -1)]
    [InlineData("RightHandIndex1", false, -1)]
    [InlineData("HeadTop_End", false, -1)]
    [InlineData("weapon", false, -1)]
    public void AHandAndAHeadAreKnownByTheirNames(string name, bool isEmpty, int locator) => Assert.Equal(locator, ModelWords.Places(name, isEmpty).FirstOrDefault(-1));

    [Fact]
    public void WhatsMissingFallsBackAndIsSaid()
    {
        // Idle and walk, which is enough.
        var model = Read(Stands(new MovingModels.Post()).Animate("Walk", "lower", "translation", [0, 1], [0, 0, 0, 0, 0, 1.5f]).Save());
        Assert.Empty(model.Notes);
        Assert.Equal([2, 3, 25], For(model, "walk").Select(Requests.Number));
        Assert.Contains("It has no Run, so it walks.", model.Says);
        Assert.Contains("Walk goes 1.50 units a second, as you have it going.", model.Says);
        Assert.Contains(model.Says, s => s.Contains("no Attack"));
        Assert.Contains(model.Says, s => s.Contains("no Talk and no Hit"));
        Assert.Contains(model.Says, s => s.Contains("no Die, so it topples"));
        // It goes as its author has it, and is drawn where its body is.
        var walk = new Drawn(model, "walk");
        Near(new Vector3(-0.15f, 0, -0.15f), walk.Corners(30)[0], 2e-3f);
        // The body stands for three ticks of each time round and is as far by the end as the feet.
        Assert.Equal(1.5f, walk.Along(walk.Length - 1) / (walk.Length - 1) * (walk.Length - 3), 0.03f);
        // Over on its back, on the ground.
        var die = new Drawn(model, "die");
        foreach (var tick in new[] { 0, 20, 49 })
            Assert.Equal(0, die.Corners(tick).Min(c => c.Y), 1e-3f);
        Assert.Equal(0.3f, die.Corners(49).Max(c => c.Y), 1e-3f);
        Assert.True(die.Corners(49).Max(c => -c.Z) > 1.5f);
    }

    [Fact]
    public void WithNothingButAWalkOrATurnItStillStandsAndGoes()
    {
        var walks = Read(new MovingModels.Post().Animate("Walk", "lower", "translation", [0, 1], [0, 0, 0, 0, 0, 1]).Save());
        Assert.Contains(walks.Notes, n => n.Contains("no animation called Idle"));
        Assert.Equal([Requests.Id(0)], For(walks, "idle"));

        var turns = Read(new MovingModels.Post().Animate("ArmatureAction", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0.5f, 0, 0.8660254f]).Save());
        Assert.Equal("ArmatureAction", turns.Clips.Single(c => c.For.Contains(Requests.Id(0))).Name);
        Assert.Contains(turns.Says, s => s.Contains("gliding"));
        Assert.True(new Drawn(turns, "walk").Along(30) > 0.5f);

        // Two of the same, and one that's for nothing.
        var more = Read(Stands(new MovingModels.Post()).Animate("Idle Bored", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0, 1]).Animate("Backflip", "upper", "rotation", [0, 1], [0, 0, 0, 1, 1, 0, 0, 0]).Save());
        Assert.Equal("Idle", more.Clips.Single(c => c.For.Contains(Requests.Id(0))).Name);
        Assert.Equal(["Backflip", "Idle Bored"], more.Clips.Where(c => c.For.Count == 0).Select(c => c.Name).Order());
    }

    [Fact]
    public void AWrongSizeAndAWrongWayRoundAreSaid()
    {
        var small = new MovingModels.Post();
        small.Json["nodes"]![0]!["scale"] = new JsonArray(0.01f, 0.01f, 0.01f);
        Assert.Contains(Read(Stands(small).Save()).Notes, n => n.Contains("0.018 units tall") && n.Contains("scale the whole of it by 94.4 "));
        var back = Read(Stands(new MovingModels.Post()).Animate("Walk", "lower", "translation", [0, 1], [0, 0, 0, 0, 0, -1.5f]).Save());
        Assert.Contains(back.Notes, n => n.Contains("Walk goes backward") && n.Contains("-Y"));
        var high = new MovingModels.Post();
        high.Json["nodes"]![0]!["translation"] = new JsonArray(0, 0.5f, 0);
        Assert.Contains(Read(Stands(high).Save()).Notes, n => n.Contains("0.5 above the ground"));
    }

    // ---- Bringing in -----------------------------------------------------------------------------------------------------

    private ModSession Session()
    {
        _temp.Add("aidyn", [], ("requests.json", string.Concat("[", string.Join(",", Enumerable.Range(0, 26).Select(i => $$"""{ "id": "aidyn:request/{{i}}", "label": "request {{i}}" }""")), "]")));
        var session = ModSession.New(_temp.Root, new PluginManifest("mymod", "Mine", "1.0.0", ["aidyn"]));
        session.Save();
        return session;
    }

    private string Desktop(string name, byte[] content)
    {
        var path = Path.Combine(_temp.Root, "desktop", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static RecordId Animation(string key) => RecordId.Parse($"mymod:animation/{key}");

    [Fact]
    public void AModelThatMovesComesWithItsAnimationsAndAnActorAsOneStep()
    {
        var session = Session();
        var brought = BringIn.BringAll(session, [Desktop("Person.glb", MovingModels.Exported("person"))]);
        Assert.Equal([Scene, Actor], brought.Made.Take(2));
        Assert.Contains(brought.Says, s => s.Contains("\"height\": 1.7"));
        var actor = session.Plugins.Get<ActorRecord>(Actor);
        Assert.Equal((Scene, 2), (actor.Scene, actor.RootTransform));
        Assert.Equal(["idle", "attack", "die", "hit", "run", "talk", "walk"], actor.States.Select(s => s.Animation.Key["person_".Length..]).Order().OrderBy(k => k != "idle"));
        Assert.Empty(ModNotes.Of(session));
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());
        // It's drawn with all of them.
        Assert.Equal(7, session.Plugins.SceneFile(Scene)!.Clips.Count);
        var clips = ActorClips.For(session.Plugins, Scene, 2)!;
        Assert.True(clips.Animated);
        Assert.NotNull(clips.Clip(Animation("person_walk"))!.Root);

        session.Undo();
        Assert.False(session.Plugins.Contains(Actor));
        Assert.Null(session.Plugins.FindAsset(Scene, "glb"));
        Assert.Null(session.Plugins.FindAsset(Animation("person_walk"), "glb"));
        session.Redo();
        session.Save();
        Assert.True(ModSession.Open(_temp.Root, "mymod").Plugins.Contains(Actor));
    }

    [Fact]
    public void BroughtInAgainItHasWhatsNewAndKeepsWhatItsAuthorChanged()
    {
        var session = Session();
        byte[] With(params string[] names) => names.Aggregate(new MovingModels.Post(), (post, name) => post.Animate(name, "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0.5f, 0.8660254f])).Save();
        BringIn.Bring(session, Desktop("person.glb", With("Idle", "Walk", "Talk")), Scene);
        // Half the time they shift their weight, by a hand's edit.
        session.Edit("Fidget", mod =>
        {
            var record = mod.GetJson(Actor)!;
            var walk = record["states"]!.AsArray().Single(s => (string?)s!["animation"] == "mymod:animation/person_walk")!;
            walk["branches"]!.AsArray().Insert(0, new JsonObject { ["request"] = "aidyn:request/10", ["chance"] = 50, ["interrupts"] = true, ["state"] = 0 });
            mod.Set(Actor, record);
        });
        var again = BringIn.Bring(session, Desktop("person.glb", With("Idle", "Walk", "Attack", "Die")), Scene);
        var actor = session.Plugins.Get<ActorRecord>(Actor);
        Assert.Equal(["attack", "die", "idle", "walk"], actor.States.Select(s => s.Animation.Key["person_".Length..]).Order());
        Assert.Null(session.Plugins.FindAsset(Animation("person_talk"), "glb"));
        Assert.Contains("Updated", again.Says[0]);
        var edited = session.Plugins.GetJson(Actor)!["states"]!.AsArray().Single(s => (string?)s!["animation"] == "mymod:animation/person_walk")!["branches"]!.AsArray();
        Assert.Contains(edited, b => (string?)b!["request"] == "aidyn:request/10");
        foreach (var state in session.Plugins.GetJson(Actor)!["states"]!.AsArray().Where(s => (string?)s!["animation"] is "mymod:animation/person_walk" or "mymod:animation/person_idle"))
            Assert.Contains(state!["branches"]!.AsArray(), b => (string?)b!["request"] == "aidyn:request/12" && (string?)b["state"] == "mymod:attack");
        Assert.True(session.CheckRest().Report.IsClean, session.CheckRest().Report.Describe());

        session.Undo();
        Assert.NotNull(session.Plugins.FindAsset(Animation("person_talk"), "glb"));
    }

    [Fact]
    public void ItCantTakeASceneByItselfOrBeWrittenOut()
    {
        var session = Session();
        var path = Desktop("person.glb", Stands(new MovingModels.Post()).Save());
        Assert.Contains("a model alone", Assert.Throws<ModEditException>(() => BringIn.Bring(session, path, RecordId.Parse("aidyn:scene/0x0100"))).Message);
        Assert.Null(session.Mod!.Undoable);
        BringIn.Bring(session, path, Scene);
        Assert.Contains("the file it was made in", Assert.Throws<InvalidDataException>(() => AnimatedModel.Write(session.Plugins, Actor, _ => "")).Message);
    }

    /// <summary>One with fingers, and 66 bones in all, is as any other: each bone bends the mesh and is moved by the animations, and what it holds goes in its hand.</summary>
    [Fact]
    public void FingersAreBonesAsAnyAre()
    {
        var session = Session();
        BringIn.Bring(session, Desktop("person.glb", MovingModels.Exported("person_hands")), Scene);
        Assert.Empty(ModNotes.Of(session));
        var joints = SceneJoints.For(session.Plugins, Scene)!;
        var idle = ModClip.Read(File.ReadAllBytes(session.Plugins.FindAsset(Animation("person_idle"), "glb")!));
        foreach (var finger in new[] { "thumb", "index", "middle", "ring", "little" })
        {
            for (var n = 1; n <= 3; n++)
            {
                Assert.NotNull(joints.Find($"{finger}{n}.L"));
                // One that never leaves its rest is left out by Blender.
                if (finger != "thumb")
                    Assert.Contains(idle.Tracks.Values, t => t.Rest.Bone == $"{finger}{n}.R");
            }
        }
        Assert.True(SceneHands.Has(session.Plugins.Get<ActorRecord>(Actor), joints, SceneHands.Right));
        Assert.Equal(7, session.Plugins.Get<ActorRecord>(Actor).States.Count);
    }

    /// <summary>An animation is for a model by its bones' names, so it still plays when others have come in between.</summary>
    [Fact]
    public void AClipFindsItsBonesByNameInAModelThatHasMoreSince()
    {
        var walk = ModClip.Read(Read(Stands(new MovingModels.Post()).Animate("Attack", "upper", "rotation", [0, 1], [0, 0, 0, 1, 0, 0, 0.5f, 0.8660254f]).Save()).Clips.Single(c => c.Key == "attack").Clip);
        var more = new MovingModels.Post();
        more.Json["nodes"]![1]!["children"] = new JsonArray(4, 2);
        more.Json["nodes"]!.AsArray().Add(new JsonObject { ["name"] = "head" });
        using var file = GlbReader.Parse(Read(Stands(more).Save()).Scene);
        var joints = SceneJoints.Read(file);
        Assert.NotEqual(walk.Tracks.Values.Single(t => t.Rest.Bone == "upper").Rest.Transform, joints.Find("upper")!.Transform);
        Assert.Null(walk.Misfit(joints, Scene));
        more.Json["nodes"]![2]!["name"] = "top";
        using var other = GlbReader.Parse(Read(more.Save()).Scene);
        Assert.Contains("has no upper", walk.Misfit(SceneJoints.Read(other), Scene));
    }
}
