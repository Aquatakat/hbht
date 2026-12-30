using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Placing things on the real maps and moving them (docs/systems/editor.md#placing-on-the-map): what the map's gestures come to, without a map drawn.</summary>
public sealed class MapEditsTests(Na10Import fixture)
{
    private static readonly RecordId Overworld = Id("aidyn:mapset/0"), I08 = Id("aidyn:chunk/0/I08"), J08 = Id("aidyn:chunk/0/J08"), K08 = Id("aidyn:chunk/0/K08");

    private static RecordId Id(string id) => RecordId.Parse(id);

    private ModSession New() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("sample", "Maren the Ranger (sample mod)", "1.0.0", ["aidyn"]));

    private static MapSetRecord Set(ModSession s) => s.Plugins.Get<MapSetRecord>(Overworld);

    private static Vector3 At(ModSession s, RecordId id) => ChunkPlace.Of(s.Plugins, ChunkRecord.ChunkOf(id)) is { } place ? place.Set.Origin(place.Chunk) + place.Chunk.Object(id)!.Position : throw new KeyNotFoundException(id.ToString());

    private static void IsFine(ModSession s) => Assert.Empty(s.CheckRest().Report.Problems);

    /// <summary>Someone the mod makes, with a body and something to say.</summary>
    private static (RecordId Who, LinkPick Says) Maren(ModSession s)
    {
        var (who, says) = (Id("sample:entity/maren"), Id("sample:script/maren"));
        s.Create(who, Id("aidyn:entity/0x023F"), "Maren");
        s.Edit("Say hello", mod => mod.Set(says, JsonNode.Parse("""{ "id": "sample:script/maren", "label": "Maren", "number": 0, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line", "speaker": "sample:entity/maren", "text": "Hello." }] }""")!.AsObject()));
        return (who, says);
    }

    /// <summary>Drags something with what goes with it, as the map does: the pointer held over a place, and let go of there.</summary>
    private static MapEdits.Moved Drag(ModSession s, RecordId id, Vector3 to)
    {
        var all = MapEdits.With(s.Plugins, id);
        var ground = new MapGround(s.Plugins, Set(s));
        ground.AddAbout(to);
        var stays = MapEdits.Stays(s.Catalog, "sample", all);
        var drag = new MapDrag(ground, [.. all.Select(i => new Dragged(At(s, i), ChunkRecord.Find(s.Plugins, i) is PartyObject or WanderNodeObject, Stays: stays))]);
        var eye = to + new Vector3(3, 40, 8);
        drag.Point(eye, to - eye);
        return MapEdits.Move(s, all.Zip(drag.Places).ToDictionary(p => p.First, p => new MapPlace(p.Second)));
    }

    // ---- Where the game has them -----------------------------------------------------------------------------------------

    /// <summary>
    /// The editor stands each npc and encounter where trek makes its body as the chunk loads. Where the game's sweep down misses, at a crease or over a hole, it tries a little to the side, as a roll
    /// has it, so there it's only near.
    /// </summary>
    [Fact]
    public void TheyStandWhereTheGameStartsThem()
    {
        var plugins = fixture.Data.Set;
        var (all, rolled) = (0, 0);
        Parallel.ForEach(plugins.All<MapSetRecord>(RecordTypes.MapSet).ToList(), set =>
        {
            var ground = new MapGround(plugins, set);
            foreach (var chunk in plugins.ChunksIn(set.Id).Where(c => c.Objects.OfType<PartyObject>().Any()).ToList())
            {
                var (game, world, wanderers) = (GameState.NewGame(plugins), new CollisionWorld(), new Wanderers(plugins));
                var chunks = new ChunkStreamer(plugins, game, world, set);
                chunks.Loaded += (_, map) => wanderers.Load(map, set.CellSize, world, game.Memory, game.Random.Wander);
                chunks.Update(set.Origin(chunk) + new Vector3(set.CellSize / 2, 0, set.CellSize / 2));
                foreach (var w in wanderers.All.Where(w => w.Map.Record.Id == chunk.Id))
                {
                    Interlocked.Increment(ref all);
                    var at = set.Origin(chunk) + w.Party.Position;
                    var feet = w.Body.Sphere.Position with { Y = w.Body.Sphere.Position.Y - w.Body.Sphere.Radius };
                    var (stands, _) = ground.Stands(at, w.Look);
                    if (Vector3.Distance(stands, feet) < 0.01f)
                        continue;
                    Interlocked.Increment(ref rolled);
                    Assert.False(Body.SetDown(world, at, w.Look.Radius, null, at.Y).Grounded, $"{chunk.ObjectId(w.Party)} stands at {stands}, and starts at {feet}.");
                    Assert.True(Vector2.Distance(new(stands.X, stands.Z), new(feet.X, feet.Z)) < 1, $"{chunk.ObjectId(w.Party)} stands at {stands}, and starts at {feet}.");
                }
            }
        });
        Assert.InRange(all, 700, 800);
        Assert.InRange(rolled, 1, 25);
    }

    // ---- The sample ------------------------------------------------------------------------------------------------------

    /// <summary>Maren by the start and her chest in K08, put there by pointing at the ground, are what the sample mod has.</summary>
    [Fact]
    public void TheSamplesObjectsArePlacedByPointing()
    {
        var s = New();
        var (maren, says) = Maren(s);
        s.Create(Id("sample:item/marens_bow"), Id("aidyn:item/0x0700"), "Maren's Bow");
        var ground = new MapGround(s.Plugins, Set(s));
        var person = MapEdits.Person(s, Pointed(I08, 17, 77), maren, says);
        var chest = MapEdits.Container(s, Pointed(K08, 76, 48), Id("aidyn:containerkind/0"), Id("sample:item/marens_bow"));
        Assert.Equal("aidyn:mapobject/0/I08/sample:maren", person.ToString());
        Assert.Equal("aidyn:mapobject/0/K08/sample:chest", chest.ToString());
        IsFine(s);
        Assert.Equal("Opened the chest with Maren's Bow", s.Plugins.PeekString(Id("sample:flag/chest_opened"), "label"));

        // Then the one thing that's the quest's: both are there once she's asked.
        s.Create(Id("sample:flag/asked"), name: "Maren asked for her bow");
        new RecordForm(s, chest).Make(new RecordForm(s, chest).Part.Field("visible"), link: Id("sample:flag/asked"));
        Assert.True(MapEdits.LookIsLeft(s.Plugins, "sample", chest));
        MapEdits.GateLook(s, chest);
        Assert.False(MapEdits.LookIsLeft(s.Plugins, "sample", chest));

        foreach (var (file, chunk) in new[] { ("i08.json", I08), ("k08.json", K08) })
        {
            var sample = JsonNode.Parse(File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "mods", "sample", "records", file)), documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!["objects"]!.AsArray();
            var made = s.ChangeTo(chunk)!.Fields.Where(f => f.Kind == ChangeKind.Added).Select(f => f.Now!).ToDictionary(o => (string)o["index"]!);
            Assert.Equal(sample.Select(o => (string)o!["index"]!).Order(), made.Keys.Order());
            foreach (var o in sample)
            {
                var now = made[(string)o!["index"]!];
                var (a, b) = (o["position"]!.AsArray(), now["position"]!.AsArray());
                Assert.All(Enumerable.Range(0, 3), i => Assert.Equal((double)a[i]!, (double)b[i]!, i == 1 ? 0.05 : 0.011));
                (o["position"], now["position"]) = (0, 0);
                // Read as the game reads them, so that what's left out is what it's read as.
                Assert.Equal(Read(o), Read(now));
            }
        }

        MapSpot Pointed(RecordId chunk, float x, float z)
        {
            var origin = Set(s).Origin(s.Plugins.Get<ChunkRecord>(chunk));
            var eye = origin + new Vector3(x + 10, 30, z + 12);
            var over = origin + new Vector3(x, ground.HeightsAt(origin + new Vector3(x, 0, z)).Max(), z);
            var at = ground.Pointed(over, eye, over - eye)!.Value;
            return new MapSpot(chunk, at - origin);
        }

        static string Read(JsonNode o)
        {
            o = o.DeepClone();
            o["position"] = new JsonArray(0, 0, 0);
            var key = (string)o["index"]!;
            o["index"] = 0;
            return key + System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonSerializer.Deserialize<MapObject>(o, PluginJson.Options), PluginJson.Options);
        }
    }

    /// <summary>Under the jungle's arch in K17 and on top of it, where one's twelve over the other: what's dragged stays on the one it's on.</summary>
    [Fact]
    public void ThingsStayOnTheirFloorUnderAnArch()
    {
        var s = New();
        var ground = new MapGround(s.Plugins, Set(s));
        var chunk = s.Plugins.ChunkAt(Overworld, 11, 17)!;
        Vector3 On(float x, float z, bool over) => Set(s).Origin(chunk) + new Vector3(x, 0, z) is var at ? at with { Y = over ? ground.HeightsAt(at).Max() : ground.HeightsAt(at).Min() } : default;
        Assert.InRange(On(19, 47, true).Y - On(19, 47, false).Y, 12, 14);
        foreach (var over in new[] { true, false })
        {
            var drag = new MapDrag(ground, [new Dragged(On(15, 47, over))]);
            foreach (var (x, z) in new[] { (17f, 47f), (19f, 47f), (21f, 43f), (25f, 37f), (27f, 33f) })
            {
                var eye = On(x, z, true) + new Vector3(6, 20, 14);
                Assert.True(drag.Point(eye, On(x, z, over) - eye), $"{x}, {z}: {drag.Held}");
                Assert.True(Vector3.Distance(drag.Places[0], On(x, z, over)) < 0.05f, $"{drag.Places[0]}, not {On(x, z, over)}");
            }
        }
    }

    /// <summary>What goes along with the game's own: every container's look, and a home node only where no one else goes to it.</summary>
    [Fact]
    public void OnlyWhatsTheirsGoesWithThem()
    {
        var plugins = fixture.Data.Set;
        var (looks, homes, left) = (0, 0, 0);
        foreach (var chunk in plugins.All<ChunkRecord>(RecordTypes.Chunk))
        {
            foreach (var o in chunk.Objects)
            {
                var with = o is PartyObject or ContainerObject ? MapEdits.With(plugins, chunk.ObjectId(o)).Skip(1).ToList() : [];
                if (o is ContainerObject)
                    looks += Assert.IsType<SceneObject>(chunk.Object(Assert.Single(with))) is not null ? 1 : 0;
                if (o is not PartyObject party)
                    continue;
                (homes, left) = with.Count > 0 ? (homes + 1, left) : (homes, left + 1);
                var others = chunk.Objects.Where(x => x != o && !with.Contains(chunk.ObjectId(x)));
                if (with.Count > 0)
                    Assert.Equal(party.Home, with[0]);
                Assert.DoesNotContain(others.OfType<PartyObject>(), p => with.Contains(p.Home!.Value));
                Assert.DoesNotContain(others.OfType<WanderNodeObject>(), n => n.Next.Any(with.Contains));
            }
        }
        Assert.Equal(370, looks);
        Assert.True(homes > 300 && left > 100, $"{homes} have nodes of their own, and {left} share");
    }

    // ---- Crossing --------------------------------------------------------------------------------------------------------

    [Fact]
    public void OverAChunksEdgeEverythingFollows()
    {
        var s = New();
        var (maren, says) = Maren(s);
        var person = MapEdits.Person(s, new MapSpot(I08, new(97, -20.7f, 90)), maren, says);
        var post = Id("aidyn:mapobject/0/I08/sample:post");
        s.Edit("Name her", mod =>
        {
            mod.SetLua("maren.lua", $"local her = \"{person}\"\nlocal other = \"{person}_2\"\n");
            mod.Change(I08, json => json["objects"]!.AsArray().Add(JsonNode.Parse($$"""{ "type": "teleporter", "index": "sample:door", "position": [50, -20, 50], "radius": 2, "label": "x", "arrival": "aidyn:mapobject/0/I08/443" }""")));
        });
        var before = s.GetText(I08);
        var moved = Drag(s, person, Set(s).Origin(10, 8) + new Vector3(6, Ground(s, 10, 8, 6, 90), 90));
        var (now, nowPost) = (Id("aidyn:mapobject/0/J08/sample:maren"), Id("aidyn:mapobject/0/J08/sample:post"));
        Assert.Equal(new Dictionary<RecordId, RecordId> { [person] = now, [post] = nowPost }, moved.Now);
        Assert.Equal("Move Maren", moved.Change.What);
        var npc = Assert.IsType<NpcObject>(ChunkRecord.Find(s.Plugins, now));
        Assert.Equal((nowPost, 6f, 90f), (npc.Home!.Value, npc.Position.X, npc.Position.Z));
        Assert.Equal([nowPost], Assert.IsType<WanderNodeObject>(ChunkRecord.Find(s.Plugins, nowPost)).Next);
        Assert.Null(ChunkRecord.Find(s.Plugins, person));
        Assert.Equal($"local her = \"{now}\"\nlocal other = \"{person}_2\"\n", s.Mod!.Lua("maren.lua"));
        IsFine(s);

        Assert.Equal("Move Maren", s.Undo()!.What);
        Assert.Equal(before, s.GetText(I08));
        Assert.Null(ChunkRecord.Find(s.Plugins, now));
        s.Redo();
        // And back, where she's called what she was.
        var back = Drag(s, now, Set(s).Origin(9, 8) + new Vector3(90, Ground(s, 9, 8, 90, 90), 90));
        Assert.Equal(person, back.Now[now]);
        IsFine(s);
        Assert.DoesNotContain(J08, s.Changes.Select(c => c.Id));
    }

    private static float Ground(ModSession s, int row, int column, float x, float z) => new MapGround(s.Plugins, Set(s)).HeightsAt(Set(s).Origin(row, column) + new Vector3(x, 0, z)).Max();

    [Fact]
    public void WhatNamesItFromElsewhereFollowsToo()
    {
        var s = New();
        var (door, arrival) = MapEdits.Door(s, new MapSpot(I08, new(17, -20.7f, 70)), new(19, -20.7f, 70), Vector3.UnitX);
        IsFine(s);
        // The point it leads to is cut and put down in another map set, and the door leads there.
        var castle = s.Plugins.Get<MapSetRecord>(Id("aidyn:mapset/8"));
        var moved = MapEdits.Move(s, new Dictionary<RecordId, MapPlace> { [arrival] = new(castle.Origin(3, 5) + new Vector3(20, 0, 20), 0, castle) });
        Assert.Equal("aidyn:mapobject/8/C05/sample:arrival", moved.Now[arrival].ToString());
        Assert.Equal(moved.Now[arrival], Assert.IsType<TeleporterObject>(ChunkRecord.Find(s.Plugins, door)).Arrival);
        IsFine(s);
    }

    [Fact]
    public void WhatWorksTogetherGoesTogetherOrNotAtAll()
    {
        var s = New();
        var (maren, says) = Maren(s);
        var one = MapEdits.Person(s, new MapSpot(I08, new(97, -20.7f, 90)), maren, says);
        var other = MapEdits.Person(s, new MapSpot(I08, new(95, -20.7f, 77)), maren, says);
        Assert.Equal("aidyn:mapobject/0/I08/sample:maren2", other.ToString());
        new RecordForm(s, other).Link(new RecordForm(s, other).Part.Field("home"), Id("aidyn:mapobject/0/I08/sample:post"));
        Assert.Equal([one], MapEdits.With(s.Plugins, one));
        var why = MapEdits.Stays(s.Catalog, "sample", MapEdits.With(s.Plugins, one));
        Assert.Contains("pick both", why);
        var to = Set(s).Origin(10, 8) + new Vector3(6, -20, 77);
        Assert.Equal(why, Assert.Throws<ModEditException>(() => MapEdits.Move(s, new Dictionary<RecordId, MapPlace> { [one] = new(to) })).Message);
        RecordId[] all = [one, other, Id("aidyn:mapobject/0/I08/sample:post")];
        Assert.Null(MapEdits.Stays(s.Catalog, "sample", all));
        Assert.Equal(3, MapEdits.Move(s, all.ToDictionary(i => i, _ => new MapPlace(to))).Now.Count);
        Assert.Equal("Move 3 things", s.Mod!.Undoable);
        IsFine(s);
    }

    /// <summary>Two that go over an edge at once, where the second takes the name the first had: the mod's Lua goes on naming each.</summary>
    [Fact]
    public void LuaFollowsEachOfThoseThatChangeNames()
    {
        var s = New();
        var (a, b) = (MapEdits.Other(s, new MapSpot(I08, new(50, -20, 50)), "savePoint"), MapEdits.Other(s, new MapSpot(J08, new(50, -20, 50)), "savePoint"));
        s.Edit("Name them", mod => mod.SetLua("both.lua", $"local a = \"{a}\"\nlocal b = \"{b}\"\n"));
        var now = MapEdits.Move(s, new[] { a, b }.ToDictionary(i => i, i => new MapPlace(At(s, i) + new Vector3(100, 0, 0)))).Now;
        Assert.Equal(b, now[a]);
        Assert.Equal($"local a = \"{now[a]}\"\nlocal b = \"{now[b]}\"\n", s.Mod!.Lua("both.lua"));
        IsFine(s);
    }

    /// <summary>A cut-scene looks for its marks in the chunk it's staged in alone, and nothing names them by ID to follow: so it's said.</summary>
    [Fact]
    public void AMarkThatLeavesItsChunkIsSaid()
    {
        var s = New();
        var point = MapEdits.Other(s, new MapSpot(I08, new(50, -20, 50)), "referencePoint");
        MapEdits.Moved Over(RecordId id, float x) => MapEdits.Move(s, new Dictionary<RecordId, MapPlace> { [id] = new(At(s, id) + new Vector3(x, 0, 0)) });
        Assert.Null(Over(point, 100).Lost);
        s.Undo();
        s.Edit("Mark it", mod => mod.Change(I08, json => json["objects"]!.AsArray().Single(o => o!["index"]!.ToString() == ChunkRecord.KeyOf(point))!["mark"] = 900));
        Assert.Null(Over(point, 5).Lost);
        var moved = Over(point, 100);
        Assert.Contains("I08 won't find mark 900 there", moved.Lost);
        Assert.Equal(J08, ChunkRecord.ChunkOf(moved.Now[point]));
    }

    // ---- The base game's -------------------------------------------------------------------------------------------------

    /// <summary>Moving one of the game's is a patch to its chunk, which putting it back leaves nothing of.</summary>
    [Fact]
    public void OneOfTheGamesIsMovedInItsChunkAndPutBack()
    {
        var s = New();
        var chunk = s.Plugins.Get<ChunkRecord>(I08);
        var id = chunk.ObjectId(chunk.Objects.OfType<PartyObject>().First(p => MapEdits.With(s.Plugins, chunk.ObjectId(p)).Count > 1));
        var all = MapEdits.With(s.Plugins, id);
        var was = At(s, id);
        Assert.Contains("the base game's", MapEdits.Stays(s.Catalog, "sample", all));
        MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i) + new Vector3(2, 0, 1))));
        Assert.Equal(was + new Vector3(2, 0, 1), At(s, id), (a, b) => Vector3.Distance(a, b) < 0.011f);
        Assert.True(MapEdits.IsMoved(s, id));
        IsFine(s);
        Assert.Throws<ModEditException>(() => MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i) + new Vector3(100, 0, 0)))));
        MapEdits.PutBack(s, all);
        Assert.False(MapEdits.IsMoved(s, id));
        Assert.Null(s.ChangeTo(I08));
    }

    /// <summary>A chest is found by the cells of where it was, so one that's moved is found by its own place, and its look and its turn go with it.</summary>
    [Fact]
    public void AChestIsStillFoundOnceItsMoved()
    {
        var s = New();
        var chunk = s.Plugins.ChunksIn(Overworld).First(c => c.Objects.OfType<ContainerObject>().Any(o => o.Cells is not null && o.Position is { X: > 20 and < 80, Z: > 20 and < 80 }));
        var chest = chunk.Objects.OfType<ContainerObject>().First(o => o.Cells is not null && o.Position is { X: > 20 and < 80, Z: > 20 and < 80 });
        var id = chunk.ObjectId(chest);
        var all = MapEdits.With(s.Plugins, id);
        Assert.Equal([id, chest.Link!.Value], all);
        Assert.Equal(id, MapEdits.ThingOf(s.Plugins, chest.Link!.Value));
        MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i) + new Vector3(15, 0, 10), MathF.PI / 2)), "Turn");
        var now = s.Plugins.Get<ChunkRecord>(chunk.Id);
        Assert.Null(now.Object(id)!.Cells);
        Assert.Contains(now.Object(id)!.Index, now.ListedAt(now.Object(id)!.Position));
        var (a, b) = ((SceneObject)chunk.Object(chest.Link!.Value)!, (SceneObject)now.Object(chest.Link!.Value)!);
        Assert.True(MathF.Abs(MathF.IEEERemainder(b.Rotation.Y - a.Rotation.Y - MathF.PI / 2, MathF.Tau)) < 1e-3f);
        IsFine(s);
        MapEdits.PutBack(s, all);
        Assert.Null(s.ChangeTo(chunk.Id));
    }

    // ---- How big an opening is ---------------------------------------------------------------------------------------------

    /// <summary>The side of an opening that's pulled goes where it's pulled to, turned as it is, and the one across from it stays. It's one step, which undoing takes back.</summary>
    [Theory]
    [InlineData(BoxSide.Right, 4.5f, 3, 2)]
    [InlineData(BoxSide.Left, 4.5f, 3, 2)]
    [InlineData(BoxSide.Back, 2, 3, 4.5f)]
    [InlineData(BoxSide.Front, 2, 3, 4.5f)]
    [InlineData(BoxSide.Top, 2, 5.5f, 2)]
    public void ASideOfAnOpeningIsPulledAndTheOneAcrossStays(BoxSide side, float width, float height, float depth)
    {
        var s = New();
        var id = ChunkRecord.ObjectId(I08, "sample:gap");
        s.Edit("Place", mod => mod.Change(I08, json => ((JsonArray)json["objects"]!).Add(JsonNode.Parse(
            """{ "type": "opening", "index": "sample:gap", "position": [40, 2, 60], "size": [2, 3, 2], "rotation": [0, 0.7, 0] }"""))));
        OpeningObject Now() => (OpeningObject)ChunkRecord.Find(s.Plugins, id)!;
        var was = Now();
        var other = side switch { BoxSide.Right => BoxSide.Left, BoxSide.Left => BoxSide.Right, BoxSide.Back => BoxSide.Front, BoxSide.Front => BoxSide.Back, _ => BoxSide.Top };
        var ((at, way), stays) = (MapEdits.SideOf(was, side), MapEdits.SideOf(was, other).At);

        // The mouse, looking down at the side's middle and then 2.52 further out.
        var eye = at + new Vector3(3, 20, 5);
        var out1 = MapEdits.Along(at, way, eye, at + way * 2.52f - eye)!.Value;
        Assert.Equal(2.52f, out1, 0.01f);
        MapEdits.SetSize(s, id, MapEdits.Sized(was, side, out1));

        Assert.Equal(new Vector3(width, height, depth), Now().Size);
        Assert.True((MapEdits.SideOf(Now(), side).At - (at + way * 2.5f)).Length() is var off && off < 0.02f, $"{off} off");
        if (side == BoxSide.Top)
            Assert.Equal(was.Position, Now().Position);
        else
            Assert.True((MapEdits.SideOf(Now(), other).At - stays).Length() < 0.02f);
        s.Undo();
        Assert.Equal((was.Size, was.Position), (Now().Size, Now().Position));
    }

    /// <summary>A side pushed in past the one across stops short of it, and Ctrl has whole numbers.</summary>
    [Fact]
    public void AnOpeningStaysABox()
    {
        var o = new OpeningObject(0, default, 0, null, new Vector3(2, 3, 2));
        Assert.Equal((0.5f, new Vector3(-0.75f, 0, 0)), (MapEdits.Sized(o, BoxSide.Right, -9).Size.X, MapEdits.Sized(o, BoxSide.Right, -9).Position));
        Assert.Equal((1f, 4f), (MapEdits.Sized(o, BoxSide.Right, -9, isWhole: true).Size.X, MapEdits.Sized(o, BoxSide.Top, 0.6f, isWhole: true).Size.Y));
        Assert.Null(MapEdits.Along(default, Vector3.UnitX, new Vector3(9, 0, 0), -Vector3.UnitX));
    }

    // ---- How far things reach ----------------------------------------------------------------------------------------------

    /// <summary>
    /// One of the game's chests that's made to reach further is opened from there: the cells that listed it, about how far it reached, would have the game not look for it. Reaching less far it keeps them,
    /// and put back it has all it had.
    /// </summary>
    [Fact]
    public void AChestThatReachesFurtherIsOpenedFromThere()
    {
        var s = New();
        const float Far = 30;
        // One with somewhere within its new reach whose cell doesn't list it, and nothing else to use from there.
        var (chunk, chest, from) = s.Plugins.ChunksIn(Overworld).SelectMany(c => c.Objects.OfType<ContainerObject>().Where(o => o is { Cells: not null, Tangible: false, Visible: null, LockLevel: 0 }).SelectMany(o =>
            new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ }.Select(w => (c, o, At: o.Position + w * (Far - 5))))).First(p => p.c.Grid is not null && !p.c.ListedAt(p.At).Contains(p.o.Index)
                && p.At is { X: > 0 and < 100, Z: > 0 and < 100 } && Used(s.Plugins, p.c.Id, p.At) is null);
        var id = chunk.ObjectId(chest);
        var reach = MapEdits.ReachOf(id, chest)!;
        Assert.Equal((MapReachKind.Near, "reach", chest.Reach), (reach.Kind, reach.Field, reach.Far));
        MapEdits.SetReach(s, reach.To(1));
        Assert.Equal((1, chest.Cells!.Count), (((ContainerObject)ChunkRecord.Find(s.Plugins, id)!).Reach, ChunkRecord.Find(s.Plugins, id)!.Cells!.Count));
        MapEdits.SetReach(s, reach.To(Far));
        Assert.Null(ChunkRecord.Find(s.Plugins, id)!.Cells);
        Assert.Equal(id, Used(s.Plugins, chunk.Id, from));
        IsFine(s);
        Assert.True(MapEdits.IsMoved(s, id));
        Assert.False(MapEdits.IsElsewhere(s, id));
        MapEdits.PutBack(s, MapEdits.With(s.Plugins, id));
        Assert.Null(s.ChangeTo(chunk.Id));

        // What A would use, of a chunk's things, from a place in it.
        static RecordId? Used(PluginSet plugins, RecordId chunk, Vector3 at)
        {
            var game = GameState.NewGame(plugins);
            var map = LoadedMap.Activate(plugins.Get<ChunkRecord>(chunk), Worlds.Chunk(), game.Flags, game.Memory, plugins.Get<ContainerKindRecord>, game.Party, new Lcg());
            return new MapObjectUse(game, MenuText.From(plugins), new RecordingMapObjectHost()).Reach(map, at, Vector2.UnitX, PlayerMotion.Radius) is { } o ? map.Record.ObjectId(o) : null;
        }
    }

    /// <summary>
    /// A chest that's moved, or made to reach further, by its fields is found there as one that's dragged is, and set back a field at a time it's as it was. A file written by hand that leaves its cells is
    /// told of.
    /// </summary>
    [Theory]
    [InlineData("reach", "30")]
    [InlineData("position", "1, 2, 3")]
    public void WhatsTypedIsFoundWhereItIsToo(string name, string value)
    {
        var s = New();
        var chunk = s.Plugins.Get<ChunkRecord>(I08);
        var chest = chunk.Objects.OfType<ContainerObject>().First(o => o.Cells is not null);
        var id = chunk.ObjectId(chest);
        var form = new RecordForm(s, id);
        FieldPath Field(string of) => FieldPath.Find($"objects[{ChunkRecord.KeyOf(id)}].{of}", form.Json!, form.Type.Type);
        ContainerObject Now() => (ContainerObject)ChunkRecord.Find(s.Plugins, id)!;
        // A field that says nothing of where it's found leaves them, and so does reaching less far.
        form.Write(Field("gold"), "7");
        form.Write(Field("reach"), "1");
        Assert.Equal(chest.Cells, Now().Cells);
        s.Undo();
        s.Undo();

        form.Write(Field(name), value);
        Assert.Null(Now().Cells);
        Assert.Empty(ModNotes.Of(s));
        IsFine(s);
        // One step, the cells with it.
        s.Undo();
        Assert.Null(s.ChangeTo(I08));
        s.Redo();
        form.SetBack(Field(name));
        Assert.Null(s.ChangeTo(I08));

        s.Edit("By hand", mod => mod.Change(I08, json => FormEdits.Set(json, FieldType.Of(typeof(ChunkRecord)), Field(name), FieldText.Read(value, FormEdits.TypeOf(json, FieldType.Of(typeof(ChunkRecord)), Field(name))!))));
        Assert.Equal(chest.Cells, Now().Cells);
        var note = Assert.Single(ModNotes.Of(s));
        Assert.Equal((I08, Field(name).Text), (note.Record, note.Path));
        Assert.Contains("Clear Cells", note.Says);
        // As it says to.
        form.Set(Field("cells"), null);
        Assert.Empty(ModNotes.Of(s));
    }

    /// <summary>How far someone goes from a node is its scatter and how near they come to where they're bound, of which only the first is changed; a hunter's is its radius.</summary>
    [Fact]
    public void AnEncounterHuntsAndWandersAsFarAsItsGiven()
    {
        var s = New();
        var (chunk, party) = s.Plugins.ChunksIn(Overworld).SelectMany(c => c.Objects.OfType<EncounterObject>().Select(o => (c, o))).First(p => p.o.Hunts && MapEdits.With(s.Plugins, p.c.ObjectId(p.o)).Count > 1);
        var (id, home) = (chunk.ObjectId(party), party.Home!.Value);
        var node = (WanderNodeObject)chunk.Object(home)!;
        var (hunts, wanders) = (MapEdits.ReachOf(id, party)!, MapEdits.ReachOf(home, node)!);
        Assert.Equal((party.Radius, node.Scatter + node.WanderRadius), (hunts.Far, wanders.Far));
        MapEdits.SetReach(s, hunts.To(12.34f));
        MapEdits.SetReach(s, wanders.To(8.04f));
        var now = s.Plugins.Get<ChunkRecord>(chunk.Id);
        Assert.Equal(12.3f, now.Object(id)!.Radius);
        Assert.Equal((8 - node.WanderRadius, node.WanderRadius), (((WanderNodeObject)now.Object(home)!).Scatter, ((WanderNodeObject)now.Object(home)!).WanderRadius), (a, b) => MathF.Abs(a.Item1 - b.Item1) < 0.011f && a.Item2 == b.Item2);
        // No nearer than they'd come to it anyway.
        Assert.Equal(node.WanderRadius, wanders.To(0.2f).Far);
        IsFine(s);
        Assert.True(MapEdits.IsMoved(s, id));
        MapEdits.PutBack(s, MapEdits.With(s.Plugins, id));
        Assert.Null(s.ChangeTo(chunk.Id));
    }

    /// <summary>What has no reach to change: scenery, whose radius is how far off it's drawn, someone who doesn't hunt, a node that's only turned to, and what only a trigger triangle sets off.</summary>
    [Fact]
    public void WhatDoesntReachHasNone()
    {
        var all = fixture.Data.Set.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.Select(o => (Id: c.ObjectId(o), Object: o))).ToList();
        Assert.Contains(all, p => p.Object is CameraObject { Unlisted: true });
        Assert.All(all, p => Assert.Equal(p.Object is SceneObject or ReferencePointObject or PartyObject { Hunts: false } or { Unlisted: true } || p.Object is WanderNodeObject n && (n.Flags & WanderFlags.Move) == 0, MapEdits.ReachOf(p.Id, p.Object) is null));
    }

    // ---- Where a new game starts -------------------------------------------------------------------------------------------

    /// <summary>A new game that's to start somewhere else plays its opening and leaves the player there.</summary>
    [Fact]
    public void ANewGameStartsWhereItsPut()
    {
        var s = New();
        Assert.False(MapEdits.StartIsMoved(s));
        var ground = new MapGround(s.Plugins, Set(s));
        var at = Set(s).Origin(s.Plugins.Get<ChunkRecord>(K08)) + new Vector3(72, 0, 40);
        ground.AddAbout(at);
        MapEdits.StartAt(s, new MapSpot(K08, new Vector3(72, 0, 40)));
        Assert.True(MapEdits.StartIsMoved(s));
        IsFine(s);
        var host = HeadlessHost.NewGame(s.Plugins);
        Assert.Equal(HostRun.Done, host.RunUntilControl(60 * 60 * 10));
        var stands = host.Session.Trek.Player.Sphere.Position;
        Assert.True(Vector2.Distance(new(stands.X, stands.Z), new(at.X, at.Z)) < 1, $"He stands at {stands}, and was to at {at}.");
        Assert.Equal(ground.HeightsAt(at).Max(), stands.Y - PlayerMotion.Radius, 0.3f);
        MapEdits.PutStartBack(s);
        Assert.Empty(s.Changes);
    }

    /// <summary>What's only turned or lifted is where it was to the last digit, and found by the cells it was.</summary>
    [Fact]
    public void ATurnOrALiftLeavesItWhereItIs()
    {
        var s = New();
        var chunk = s.Plugins.ChunksIn(Overworld).First(c => c.Objects.OfType<ContainerObject>().Any(IsFiner));
        var (id, was) = (chunk.ObjectId(chunk.Objects.OfType<ContainerObject>().First(IsFiner)), chunk.Objects.OfType<ContainerObject>().First(IsFiner));
        var all = MapEdits.With(s.Plugins, id);
        MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i), MathF.PI / 2)), "Turn");
        Assert.All(s.ChangeTo(chunk.Id)!.Fields, f => Assert.Contains("rotation", f.Path));
        Assert.Equal((was.Position, true), (ChunkRecord.Find(s.Plugins, id)!.Position, was.Cells!.SequenceEqual(ChunkRecord.Find(s.Plugins, id)!.Cells!)));
        MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i) + Vector3.UnitY)), "Lift");
        var now = ChunkRecord.Find(s.Plugins, id)!;
        Assert.Equal((was.Position.X, was.Position.Z), (now.Position.X, now.Position.Z));
        Assert.Equal(was.Position.Y + 1, now.Position.Y, 0.011f);
        Assert.Equal(was.Cells, now.Cells);
        IsFine(s);

        // One whose place says more than hundredths.
        static bool IsFiner(ContainerObject o) => o.Cells is not null && Math.Abs(o.Position.X - Math.Round(o.Position.X, 2)) > 0.001 && Math.Abs(o.Position.Z - Math.Round(o.Position.Z, 2)) > 0.001;
    }

    /// <summary>
    /// Someone's pose, from their form: made by picking its animation, of which only those their model has are offered, and kept by a copy. One that a change of who they are leaves them without
    /// is worth a look, and no problem.
    /// </summary>
    [Fact]
    public void APoseIsPickedOfWhatTheirModelHas()
    {
        var s = New();
        var (dying, talk) = (Id("aidyn:request/9"), Id("aidyn:request/4"));
        s.Create(Id("sample:entity/guard"), Id("aidyn:entity/0x021B"), "Fallen Guard");
        var (_, says) = Maren(s);
        var guard = MapEdits.Person(s, new MapSpot(I08, new Vector3(17, -20.7f, 77)), Id("sample:entity/guard"), says);
        var form = new RecordForm(s, guard);
        var pose = form.Part.Field("pose");
        Assert.Contains(dying, form.OfferedAt(pose)!);
        Assert.DoesNotContain(Id("aidyn:request/19"), form.OfferedAt(pose)!);
        Assert.Null(form.OfferedAt(form.Part.Field("entity")));
        form.Make(pose, link: dying);
        Assert.Equal(new NpcPose(dying), Npc(guard).Pose);
        Assert.Equal("Dying", form.Words.Of(pose.In(form.Json), RecordTypes.Chunk, pose.Text));
        Assert.Equal(form.OfferedAt(pose), form.OfferedAt(pose.Field("request")));
        IsFine(s);
        Assert.Empty(ModNotes.Of(s));
        var copy = MapEdits.Paste(s, MapEdits.Copy(s, [guard]), Set(s), At(s, guard) + new Vector3(2, 0, 0))[0];
        Assert.Equal(new NpcPose(dying), Npc(copy).Pose);

        // Where it starts and stops is dialled in on the model, and what can't be is said.
        var dialled = ShareField.Of(form, pose.Field("start"))!;
        Assert.Equal((pose, 9), (dialled.Stretch, Assert.Single(dialled.Clips).Request));
        form.Set(pose.Field("stop"), 0.5);
        IsFine(s);
        form.Set(pose.Field("start"), 0.5);
        Assert.EndsWith("pose.stop", Assert.Single(s.CheckRest().Report.Problems).Path, StringComparison.Ordinal);
        form.Set(pose.Field("stop"), 1.5);
        Assert.EndsWith("pose.stop", Assert.Single(s.CheckRest().Report.Problems).Path, StringComparison.Ordinal);
        form.Set(pose.Field("start"), null);
        form.Set(pose.Field("stop"), null);
        IsFine(s);

        form.Link(form.Part.Field("entity"), Id("aidyn:entity/0x0206"));
        Assert.DoesNotContain(dying, form.OfferedAt(pose)!);
        Assert.Contains(talk, form.OfferedAt(pose)!);
        IsFine(s);
        var note = Assert.Single(ModNotes.Of(s));
        Assert.Equal((I08, "objects[sample:guard].pose"), (note.Record, note.Path));
        Assert.StartsWith("Town Guard's model has no Dying, so they stand", note.Says, StringComparison.Ordinal);
        form.Set(pose, null);
        Assert.Null(Npc(guard).Pose);
        Assert.Empty(ModNotes.Of(s));

        NpcObject Npc(RecordId id) => (NpcObject)ChunkRecord.Find(s.Plugins, id)!;
    }

    /// <summary>
    /// A round is laid out a node at a time, each after the last, and what's done at a node is picked in its form: whose it is goes without saying, and only what those who come can play is offered. A copy of
    /// someone has their round and its errands.
    /// </summary>
    [Fact]
    public void ARoundIsLaidOutANodeAtATimeWithWhatsDoneThere()
    {
        var s = New();
        var maren = MapEdits.Person(s, new MapSpot(I08, new Vector3(17, -20.7f, 77)), Id("aidyn:entity/0x020E"), Maren(s).Says);
        var home = MapEdits.With(s.Plugins, maren)[1];
        var up = MapEdits.GoOn(s, new MapSpot(I08, new Vector3(20, -20.7f, 77)), maren);
        var top = MapEdits.GoOn(s, new MapSpot(I08, new Vector3(23, -20.7f, 77)), up);
        Assert.Equal([home, up, top], Round());
        Assert.Equal([home], Node(top).Next);
        Assert.Equal([maren, home, up, top], MapEdits.With(s.Plugins, maren));
        // One laid in after the first goes between it and the next.
        var between = MapEdits.GoOn(s, new MapSpot(I08, new Vector3(18, -20.7f, 77)), maren);
        Assert.Equal([home, between, up, top], Round());
        Assert.Contains("in another", Assert.Throws<ModEditException>(() => MapEdits.GoOn(s, new MapSpot(Id("aidyn:chunk/0/M07"), new Vector3(44, -26, 45)), maren)).Message, StringComparison.Ordinal);
        Assert.Contains("nobody goes on", Assert.Throws<ModEditException>(() => MapEdits.GoOn(s, new MapSpot(I08, new Vector3(20, -20.7f, 77)),
            MapEdits.Other(s, new MapSpot(I08, new Vector3(20, -20.7f, 77)), "light"))).Message, StringComparison.Ordinal);
        IsFine(s);

        var form = new RecordForm(s, top);
        var errand = form.Part.Field("errand");
        Assert.Equal(["actor.animate", "actor.face", "actor.hold", "actor.putAway", "flag.clear", "flag.set", "script.wait", "sound.play", "world.regate"],
            form.KindsFor(form.At(errand)!.Type!.Element!).Select(k => k.Value).Order(StringComparer.Ordinal));
        var talk = Id("aidyn:request/4");
        Assert.Contains(talk, form.OfferedFor(errand, "actor.animate")!);
        Assert.DoesNotContain(Id("aidyn:request/9"), form.OfferedFor(errand, "actor.animate")!);
        Assert.Null(form.OfferedFor(errand, "actor.hold"));
        var plays = form.Add(errand, "actor.animate", talk);
        Assert.Equal([Who.Subject], form.OfferedAt(plays.Field("entity")));
        Assert.Equal(form.OfferedFor(errand, "actor.animate"), form.OfferedAt(plays.Field("request")));
        form.Add(errand, "actor.putAway");
        Assert.Equal([new ScriptOp.ActorAnimate(Who.Subject, talk), new ScriptOp.ActorPutAway(Who.Subject)], Node(top).Errand!);
        IsFine(s);
        Assert.Empty(ModNotes.Of(s));
        Assert.Equal("Wander node with an errand", s.Catalog.Describe(Node(top)));

        // What they've none of, and what they'd come back to without.
        form.Link(plays.Field("request"), Id("aidyn:request/9"));
        form.Add(errand, "actor.hold", s.Plugins.All<ItemRecord>(RecordTypes.Item).First(i => i.Model is not null).Id);
        form.Add(errand, "actor.face");
        var notes = ModNotes.Of(s).ToDictionary(n => n.Path, n => n.Says);
        var at = $"objects[{ChunkRecord.KeyOf(top)}].errand";
        Assert.Equal([$"{at}[0].request", $"{at}[3].mark", $"objects[{ChunkRecord.KeyOf(home)}].errand"], notes.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("has no Dying", notes[$"{at}[0].request"], StringComparison.Ordinal);
        IsFine(s);

        var copy = MapEdits.Paste(s, MapEdits.Copy(s, [maren]), Set(s), At(s, maren) + new Vector3(0, 0, 2));
        Assert.Equal(5, copy.Count);
        var copied = copy.Select(i => ChunkRecord.Find(s.Plugins, i)).OfType<WanderNodeObject>().ToList();
        Assert.Equal(Node(top).Errand!, Assert.Single(copied, n => n.Errand is not null).Errand!);
        Assert.Empty(copied.SelectMany(n => n.Next).Intersect(Round()));

        WanderNodeObject Node(RecordId id) => (WanderNodeObject)ChunkRecord.Find(s.Plugins, id)!;
        List<RecordId> Round()
        {
            var chunk = s.Plugins.Get<ChunkRecord>(I08);
            return [.. Errands.Round(chunk, (PartyObject)chunk.Object(maren)!).Select(chunk.ObjectId)];
        }
    }

    /// <summary>Someone of the game's has no way to face until they're turned: from the one they appear with, as one step that changes nothing else. A copy keeps it.</summary>
    [Fact]
    public void SomeoneTurnedHasAWayToFace()
    {
        var s = New();
        var parties = s.Plugins.ChunksIn(Overworld).SelectMany(c => c.Objects.OfType<PartyObject>().Select(p => (Id: c.ObjectId(p), Party: p))).ToList();
        Assert.All(parties, p => Assert.Null(p.Party.Facing));
        foreach (var id in new[] { parties.First(p => p.Party is NpcObject).Id, parties.First(p => p.Party is EncounterObject).Id })
        {
            var all = MapEdits.With(s.Plugins, id);
            void Turn(float by) => MapEdits.Move(s, all.ToDictionary(i => i, i => new MapPlace(At(s, i), by)), "Turn");
            Turn(MathF.PI / 4);
            Assert.StartsWith("Turn ", s.Mod!.Undoable, StringComparison.Ordinal);
            Assert.EndsWith(".facing", Assert.Single(s.ChangeTo(ChunkRecord.ChunkOf(id))!.Fields).Path, StringComparison.Ordinal);
            Vector2? Faces(RecordId who) => ((PartyObject)ChunkRecord.Find(s.Plugins, who)!).Faces;
            // From toward -x and -z, an eighth round counterclockwise is toward -x.
            Assert.True(Vector2.Distance(-Vector2.UnitX, Faces(id)!.Value) < 1e-3f, $"{Faces(id)}");
            Turn(MathF.PI / 2);
            Assert.True(Vector2.Distance(Vector2.UnitY, Faces(id)!.Value) < 1e-3f, $"{Faces(id)}");
            Assert.True(MapEdits.IsMoved(s, id));
            var copy = MapEdits.Paste(s, MapEdits.Copy(s, [id]), Set(s), At(s, id) + new Vector3(2, 0, 0))[0];
            Assert.Equal(Faces(id), Faces(copy));
            IsFine(s);
            s.Undo();
            MapEdits.PutBack(s, all);
            Assert.Null(Faces(id));
            Assert.Null(s.ChangeTo(ChunkRecord.ChunkOf(id)));
        }
    }

    [Fact]
    public void ATurnAboutTheVerticalIsThatWhateverTheRotation()
    {
        foreach (var rotation in new Vector3[] { new(0, 0.5f, 0), new(0.3f, -0.8f, 1.2f), new(-2, 1.1f, 0), new(MathF.PI, 0.4f, MathF.PI) })
        {
            var (a, b) = (Turned(MapEdits.Turned(rotation, 0.7f)), Turned(rotation) * Matrix4x4.CreateRotationY(0.7f));
            foreach (var v in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
                Assert.True(Vector3.Distance(Vector3.Transform(v, a), Vector3.Transform(v, b)) < 1e-3f, $"{rotation}");
        }

        static Matrix4x4 Turned(Vector3 r) => Matrix4x4.CreateRotationX(r.X) * Matrix4x4.CreateRotationY(r.Y) * Matrix4x4.CreateRotationZ(r.Z);
    }

    // ---- Making, copying and taking out ----------------------------------------------------------------------------------

    /// <summary>Whatever's put in is whole: the game takes it as it is, and it's all gone with one undo.</summary>
    [Fact]
    public void WhateverIsPutInIsWhole()
    {
        var s = New();
        var (maren, _) = Maren(s);
        var spot = new MapSpot(I08, new(17, -20.7f, 77));
        var before = s.Changes.Count;
        RecordId[] links = [Id("aidyn:sequence/0x0729"), Id("aidyn:script/0x0364")];
        foreach (var make in new Func<RecordId>[]
        {
            () => MapEdits.Person(s, spot, maren, new LinkPick(Id("sample:script/new"), "New words")), () => MapEdits.Enemy(s, spot, Id("aidyn:entity/0x026E")), () => MapEdits.Container(s, spot, Id("aidyn:containerkind/7"), Id("aidyn:item/0x0700")),
            () => MapEdits.Container(s, spot, Id("aidyn:containerkind/4")), () => MapEdits.Container(s, spot, Id("aidyn:containerkind/1"), s.Plugins.IdsOf(RecordTypes.Loot).First()), () => MapEdits.Scenery(s, spot, Id("aidyn:scene/0x0B5C")),
            () => MapEdits.Scenery(s, spot, Id("aidyn:scene/0x0907")), () => MapEdits.Door(s, spot, spot.At + Vector3.UnitX, Vector3.UnitX).Door,
            () => MapEdits.Other(s, spot, "light"), () => MapEdits.Other(s, spot, "sound", links[0]), () => MapEdits.Other(s, spot, "savePoint"), () => MapEdits.Other(s, spot, "tripwire", new LinkPick(Id("sample:flag/tripped"), "Tripped")),
            () => MapEdits.Other(s, spot, "script", links[1]), () => MapEdits.Other(s, spot, "referencePoint"), () => MapEdits.Other(s, spot, "wanderNode"), () => MapEdits.Other(s, spot, "opening"),
        })
        {
            var id = make();
            Assert.NotNull(ChunkRecord.Find(s.Plugins, id));
            // A conversation with nothing said is the one thing left to do.
            Assert.DoesNotContain(s.CheckRest().Report.Problems, p => p.Record.Type != RecordTypes.Script);
            s.Undo();
            Assert.Equal(before, s.Changes.Count);
        }
        Assert.Throws<ModEditException>(() => MapEdits.Other(s, spot, "sound"));
    }

    /// <summary>
    /// A cut-scene that's put on the map is started there: on a stage, as the player walks up to it, and once, by the flag that its end sets. It's one step, and one with such a flag already keeps it.
    /// </summary>
    [Fact]
    public void ACutSceneThatsPutInPlaysThereOnce()
    {
        var s = New();
        var (spot, meeting) = (new MapSpot(I08, new(17, -20.7f, 77)), Id("sample:script/meeting"));
        s.Edit("Write it", mod => mod.Set(meeting, (JsonObject)JsonNode.Parse("""
            { "id": "sample:script/meeting", "label": "The meeting", "number": 0, "mode": "Cutscene", "nodes": [ { "index": 0, "kind": "Line", "text": "There you are.", "effect": { "op": "script.end" } } ] }
            """)!));
        var before = s.Changes.Count;

        var id = MapEdits.CutScene(s, spot, meeting);
        var made = Assert.IsType<ScriptObject>(ChunkRecord.Find(s.Plugins, id));
        var done = s.Plugins.Get<ScriptRecord>(meeting).Done;
        Assert.Equal((meeting, I08, 0, true), (made.Plays, made.Stage!.Value, made.Marks, made.Tangible));
        Assert.Equal(new FlagGate(done!.Value, Inverted: true), made.Enabled);
        Assert.Equal(I08, HBHT.Core.Scripts.CutSceneLaunch.Of(s.Plugins, made, id)!.Value.Stage);
        Assert.Empty(s.CheckRest().Report.Problems);
        s.Undo();
        Assert.Equal(before, s.Changes.Count);
        Assert.Null(s.Plugins.Get<ScriptRecord>(meeting).Done);

        // Placed from the map's own list it's the same, and a second start goes by the same flag.
        var (one, two) = (MapEdits.Other(s, spot, "script", meeting), MapEdits.CutScene(s, spot, meeting));
        var (first, second) = ((ScriptObject)ChunkRecord.Find(s.Plugins, one)!, (ScriptObject)ChunkRecord.Find(s.Plugins, two)!);
        Assert.Equal(I08, first.Stage);
        Assert.Equal(first.Enabled, second.Enabled);
        Assert.Throws<ModEditException>(() => MapEdits.CutScene(s, spot, Id("aidyn:script/0x038F")));
    }

    [Fact]
    public void ACopyIsOneOfItsOwn()
    {
        var s = New();
        var chest = MapEdits.Container(s, new MapSpot(I08, new(17, -20.7f, 77)), Id("aidyn:containerkind/0"), Id("aidyn:item/0x0700"));
        var at = At(s, chest) + new Vector3(3, 0, 0);
        var copies = MapEdits.Paste(s, MapEdits.Copy(s, [chest]), Set(s), at, "Copy");
        Assert.Equal(["sample:chest2", "sample:chest_look2"], copies.Select(ChunkRecord.KeyOf));
        var (a, b) = ((ContainerObject)ChunkRecord.Find(s.Plugins, chest)!, (ContainerObject)ChunkRecord.Find(s.Plugins, copies[0])!);
        Assert.Equal(copies[1], b.Link);
        Assert.Equal(copies[0], ChunkRecord.Find(s.Plugins, copies[1])!.Link);
        Assert.NotEqual(a.Opened, b.Opened);
        Assert.True(s.Plugins.Contains(b.Opened!.Value));
        IsFine(s);
        // One of the game's people, whose home is others' too, into another chunk.
        var chunk = s.Plugins.ChunksIn(Overworld).First(c => c.Objects.OfType<EncounterObject>().Any(p => MapEdits.With(s.Plugins, c.ObjectId(p)).Count == 1 && p.Used is not null));
        var enemy = chunk.Objects.OfType<EncounterObject>().First(p => MapEdits.With(s.Plugins, chunk.ObjectId(p)).Count == 1 && p.Used is not null);
        copies = MapEdits.Paste(s, MapEdits.Copy(s, [chunk.ObjectId(enemy)]), Set(s), at);
        var copy = (EncounterObject)ChunkRecord.Find(s.Plugins, copies[0])!;
        Assert.Equal(copies[1], copy.Home);
        Assert.NotEqual(enemy.Used!.Flag, copy.Used!.Flag);
        IsFine(s);
    }

    // ---- As they're played ------------------------------------------------------------------------------------------------

    /// <summary>Takes a container, as pressing A by it does.</summary>
    private static void Take(MapObjectPlay play, RecordId id) => play.Use.Use(Load(play, id), ChunkRecord.Find(play.Game.Plugins, id)!);

    private static LoadedMap Load(MapObjectPlay play, RecordId id) => play.Load(play.Game.Plugins.Get<ChunkRecord>(ChunkRecord.ChunkOf(id)));

    /// <summary>Whether a container is there, and its look, as its chunk is loaded again.</summary>
    private static (bool It, bool Look) IsThere(MapObjectPlay play, RecordId id)
    {
        var map = Load(play, id);
        return (map.IsActive(map.Record.PositionOf(id)!.Value), map.IsActive(map.Record.PositionOf(map.Record.Object(id)!.Link!.Value)!.Value));
    }

    /// <summary>The game's gems and its loose items are gone by the flag that taking them sets: a copy goes by its own.</summary>
    [Theory]
    [InlineData("aidyn:mapobject/0/B06/14")]
    [InlineData("aidyn:mapobject/0/B06/18")]
    public void TakingACopyLeavesTheOther(string of)
    {
        var s = New();
        var id = Id(of);
        var copy = MapEdits.Paste(s, MapEdits.Copy(s, [id]), Set(s), At(s, id) + new Vector3(3, 0, 0))[0];
        IsFine(s);
        foreach (var (taken, left) in new[] { (copy, id), (id, copy) })
        {
            var play = MapObjectPlay.NewGame(s.Plugins);
            Assert.Equal(((true, true), (true, true)), (IsThere(play, taken), IsThere(play, left)));
            Take(play, taken);
            Assert.Equal(((false, false), (true, true)), (IsThere(play, taken), IsThere(play, left)));
        }
    }

    /// <summary>Someone who's gone once beaten goes by the copy's flag too, but one who's only there once a flag is set, which beating them sets as well, waits for the game's.</summary>
    [Theory]
    [InlineData("aidyn:mapobject/0/A05/10", true)]
    [InlineData("aidyn:mapobject/0/E22/9", false)]
    public void BeatingACopyLeavesTheOther(string of, bool isGoneByIt)
    {
        var s = New();
        var was = (NpcObject)ChunkRecord.Find(s.Plugins, Id(of))!;
        Assert.Equal((was.Won!.Value, isGoneByIt), (was.Enabled!.Flag, was.Enabled.Inverted));
        var made = MapEdits.Paste(s, MapEdits.Copy(s, [Id(of)]), Set(s), At(s, Id(of)) + new Vector3(3, 0, 0));
        var copy = (NpcObject)ChunkRecord.Find(s.Plugins, made[0])!;
        Assert.Equal((copy.Won!.Value, isGoneByIt), (copy.Enabled!.Flag, copy.Won != was.Won));
        IsFine(s);
    }

    /// <summary>A door that's picked, found or disarmed leaves its copy as it was, but one that only a quest unlocks is unlocked with its copy.</summary>
    [Fact]
    public void OpeningACopiedDoorLeavesTheOther()
    {
        var s = New();
        var doors = s.Plugins.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.OfType<TeleporterObject>().Select(d => (Id: c.ObjectId(d), Door: d))).ToList();
        TeleporterObject CopyOf((RecordId Id, TeleporterObject Door) of)
        {
            var made = MapEdits.Paste(s, MapEdits.Copy(s, [of.Id]), Set(s), Set(s).Origin(s.Plugins.Get<ChunkRecord>(I08)) + new Vector3(17, -20.7f, 77));
            return (TeleporterObject)ChunkRecord.Find(s.Plugins, made[0])!;
        }
        var picked = doors.First(d => d.Door.Picked is not null && d.Door.Picked == d.Door.Unlocked);
        var copy = CopyOf(picked);
        Assert.NotEqual(picked.Door.Picked, copy.Picked);
        Assert.Equal(copy.Picked, copy.Unlocked);
        var hidden = doors.First(d => d.Door.Found is not null);
        Assert.NotEqual(hidden.Door.Found, CopyOf(hidden).Found);
        var trapped = doors.First(d => d.Door.Disarmed is not null && d.Door.Disarmed == d.Door.TrapDisarmed);
        copy = CopyOf(trapped);
        Assert.NotEqual(trapped.Door.Disarmed, copy.Disarmed);
        Assert.Equal(copy.Disarmed, copy.TrapDisarmed);
        var waiting = doors.First(d => d.Door is { Unlocked: not null, Picked: null });
        Assert.Equal(waiting.Door.Unlocked, CopyOf(waiting).Unlocked);
        IsFine(s);
    }

    /// <summary>A copied npc hasn't been talked to because the first has, unless their conversation asks, which is one that both have.</summary>
    [Theory]
    [InlineData("aidyn:mapobject/0/I19/4", false)]
    [InlineData("aidyn:mapobject/0/C08/34", false)]
    [InlineData("aidyn:mapobject/0/H08/8", true)]
    public void TalkingToACopyLeavesTheOther(string of, bool isAsked)
    {
        var s = New();
        var was = (NpcObject)ChunkRecord.Find(s.Plugins, Id(of))!;
        Assert.Equal(isAsked, s.Catalog.ReferencesTo(was.Used!.Flag).Any(r => r.From == was.Script));
        var made = MapEdits.Paste(s, MapEdits.Copy(s, [Id(of)]), Set(s), At(s, Id(of)) + new Vector3(3, 0, 0));
        var copy = (NpcObject)ChunkRecord.Find(s.Plugins, made[0])!;
        Assert.Equal((was.Script, isAsked), (copy.Script, copy.Used!.Flag == was.Used.Flag));
        IsFine(s);
    }

    /// <summary>Herbs, spices and gems that a mod puts in are gone for good once they're gathered, as the game's are.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void WhatsGatheredDoesntGrowBack(int kind)
    {
        var s = New();
        var id = MapEdits.Container(s, new MapSpot(I08, new(17, -20.7f, 77)), RecordId.Decimal(RecordTypes.ContainerKind, kind));
        IsFine(s);
        Assert.False(MapEdits.LookIsLeft(s.Plugins, "sample", id));
        var play = MapObjectPlay.NewGame(s.Plugins);
        Assert.Equal((true, true), IsThere(play, id));
        Take(play, id);
        Assert.True(play.Game.Flags.IsSet(Assert.Single(s.Plugins.IdsOf(RecordTypes.Flag), f => f.Namespace == "sample")));
        // What's only remembered as emptied is forgotten after ten loads.
        for (var i = 0; i < 14; i++)
            play.Game.Memory.Age();
        Assert.Equal((false, false), IsThere(play, id));
    }

    /// <summary>Of several pasted by an edge, each is one of the chunk that it's in with what it works with, where the game finds it.</summary>
    [Fact]
    public void WhatsPastedOverAnEdgeIsInTheChunkThatsThere()
    {
        var s = New();
        var chests = new[] { 17, 21 }.Select(x => MapEdits.Container(s, new MapSpot(I08, new(x, -20.7f, 77)), Id("aidyn:containerkind/0"), Id("aidyn:item/0x0700"))).ToList();
        var copy = MapEdits.Copy(s, chests);
        var made = MapEdits.Paste(s, copy, Set(s), Set(s).Origin(9, 8) + new Vector3(98, -20.7f, 90));
        Assert.Equal([I08, I08, J08, J08], made.Select(ChunkRecord.ChunkOf));
        Assert.Equal((98f, 2f), (ChunkRecord.Find(s.Plugins, made[0])!.Position.X, ChunkRecord.Find(s.Plugins, made[2])!.Position.X));
        Assert.Equal([made[1], made[0], made[3], made[2]], made.Select(m => ChunkRecord.Find(s.Plugins, m)!.Link!.Value));
        IsFine(s);
        // Where there's no chunk for one of them, nothing is pasted.
        var edge = s.Plugins.ChunksIn(Overworld).First(c => s.Plugins.ChunkAt(Overworld, c.Row, c.Column) == c && MapEdits.ChunkAt(s.Plugins, Set(s), Set(s).Origin(c) + new Vector3(102, 0, 50)) is null);
        var before = s.GetText(edge.Id);
        Assert.Contains("no chunk", Assert.Throws<ModEditException>(() => MapEdits.Paste(s, copy, Set(s), Set(s).Origin(edge) + new Vector3(98, 0, 50))).Message);
        Assert.Equal(before, s.GetText(edge.Id));
    }

    /// <summary>The home of someone who goes on to nodes that others use leads a copy nowhere else, in its chunk as in another, so it can be taken over the edge.</summary>
    [Fact]
    public void ACopysNodesLeadToOnesCopiedWithIt()
    {
        var s = New();
        var id = Id("aidyn:mapobject/0/I08/22");
        var home = ((PartyObject)ChunkRecord.Find(s.Plugins, id)!).Home!.Value;
        Assert.Contains(((WanderNodeObject)ChunkRecord.Find(s.Plugins, home)!).Next, n => n != home);
        var copy = MapEdits.Copy(s, [id]);
        foreach (var at in new[] { At(s, id) + new Vector3(3, 0, 0), Set(s).Origin(10, 8) + new Vector3(50, -20, 50) })
        {
            var made = MapEdits.Paste(s, copy, Set(s), at);
            Assert.Equal(2, made.Count);
            Assert.Equal([made[1]], ((WanderNodeObject)ChunkRecord.Find(s.Plugins, made[1])!).Next);
            Assert.Equal(made, MapEdits.With(s.Plugins, made[0]));
            Assert.Null(MapEdits.Stays(s.Catalog, "sample", made));
        }
        IsFine(s);
    }

    [Fact]
    public void TakingOutTakesWhatWentWithItAndSaysWhatNamesIt()
    {
        var s = New();
        var before = s.Changes.Count;
        var chest = MapEdits.Container(s, new MapSpot(I08, new(17, -20.7f, 77)), Id("aidyn:containerkind/0"));
        var flag = ((ContainerObject)ChunkRecord.Find(s.Plugins, chest)!).Opened!.Value;
        Assert.Empty(MapEdits.Remove(s, [chest]));
        Assert.Equal("Take out chest, and the flag nothing else names", s.Mod!.Undoable);
        Assert.Equal(before, s.Changes.Count);
        // One that the mod's Lua names is still of use.
        s.Undo();
        s.Edit("Name it", mod => mod.SetLua("chest.lua", $"local opened = \"{flag}\"\n"));
        MapEdits.Remove(s, [chest]);
        Assert.Equal("Take out chest", s.Mod.Undoable);
        Assert.True(s.Plugins.Contains(flag));
        s.Edit("Take the rest out", mod => { mod.SetLua("chest.lua", null); mod.Remove(flag); });
        var (door, arrival) = MapEdits.Door(s, new MapSpot(I08, new(17, -20.7f, 77)), new(20, -20.7f, 77), Vector3.UnitX);
        Assert.Equal([I08], MapEdits.Remove(s, [arrival]));
        s.Undo();
        Assert.Empty(MapEdits.Remove(s, [door, arrival]));
        Assert.Equal(before, s.Changes.Count);
    }
}
