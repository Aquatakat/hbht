using System.Numerics;
using HBHT.Core;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's own map objects in a base chunk (docs/formats/maps.md#a-mods-objects-in-a-base-chunk): each named in the mod's namespace, its ID
/// the chunk's with that name, given a position after the base's as the chunk is read, and named by its ID from other objects and saves.
/// The edits are a modder's, as hand-made plugins over the real I08.
/// </summary>
public sealed class ModMapObjectTests(Na10Import fixture)
{
    private const float PlayerRadius = 0.6f;
    private const int BaseObjects = 470;
    private static readonly RecordId I08 = RecordId.Parse("aidyn:chunk/0/I08");

    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>A spot in I08 where A reaches nothing in the base game.</summary>
    private Vector3 QuietSpot()
    {
        var chunk = Data.Set.Get<ChunkRecord>(I08);
        var grid = chunk.Grid!;
        for (var cell = 0; cell < grid.Columns * grid.Rows; cell++)
        {
            var at = new Vector3(grid.Origin.X + (cell % grid.Columns + 0.5f) * grid.CellSize.X, -20.7f,
                grid.Origin.Y + (cell / grid.Columns + 0.5f) * grid.CellSize.Y);
            if (chunk.Objects.All(o => o is not (ContainerObject or TeleporterObject or TripwireObject or ScriptObject or SavePointObject)
                || Vector3.Distance(o.Position, at) > 25))
                return at;
        }
        throw new InvalidOperationException("No quiet spot in I08.");
    }

    private static string V(Vector3 v) => $"[{v.X}, {v.Y}, {v.Z}]";

    private static (string File, string Json) Patch(RecordId chunk, params string[] objects) =>
        ("chunk.json", $$"""[ { "patch": "{{chunk}}", "objects": [ {{string.Join(", ", objects)}} ] } ]""");

    private static string Chest(string key, Vector3 at) =>
        $$"""{ "type": "container", "index": "{{key}}", "position": {{V(at)}}, "radius": 10, "kind": "aidyn:containerkind/0", "gold": 5, "reach": 2 }""";

    private static string Lever(string key, Vector3 at) =>
        $$"""{ "type": "savePoint", "index": "{{key}}", "position": {{V(at)}}, "radius": 1 }""";

    // 1. A mod adds a chest and a door to a base chunk by name; each is reached or touched.
    [Fact]
    public void AModsChestAndDoorAddedByNameAreReachedAndTouched()
    {
        var at = QuietSpot();
        var door = at + new Vector3(-6, 0, 4);
        using var temp = new TempPlugins();
        var mod = temp.Add("mymod", ["aidyn"], Patch(I08, Chest("mymod:chest", at + new Vector3(1.5f, 0, 0)),
            $$"""{ "type": "teleporter", "index": "mymod:door", "position": {{V(door)}}, "radius": 2, "tangible": true, "destination": "aidyn:chunk/0/I08", "label": "ModDoor" }"""));
        var set = PluginSet.Load([Data.Dir, mod]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var chunk = set.Get<ChunkRecord>(I08);
        var chest = chunk.Object(RecordId.Parse("aidyn:mapobject/0/I08/mymod:chest"));
        var doorObject = chunk.Object(RecordId.Parse("aidyn:mapobject/0/I08/mymod:door"));
        Assert.IsType<ContainerObject>(chest);
        Assert.IsType<TeleporterObject>(doorObject);
        // Positions follow the base's, by name; the IDs carry the names.
        Assert.Equal([BaseObjects, BaseObjects + 1], new[] { chest!.Index, doorObject!.Index });
        Assert.Equal("aidyn:mapobject/0/I08/mymod:chest", chunk.ObjectId(chest).ToString());
        Assert.Equal("aidyn:mapobject/0/I08/mymod:door", chunk.ObjectId(BaseObjects + 1).ToString());
        // A cell's list has them after the base's.
        Assert.Equal([BaseObjects, BaseObjects + 1], chunk.ListedAt(at).Where(i => i >= BaseObjects));
        Assert.True(chunk.ListedAt(at).SkipLast(2).All(i => i < BaseObjects));

        var play = NewGame(set);
        var map = Load(play, chunk);
        Assert.Same(chest, play.Use.Reach(map, at, Vector2.UnitX, PlayerRadius));
        play.Use.Touch(map, door + new Vector3(0.5f, 0, 0));
        Assert.Same(doorObject, Assert.Single(play.Host.Teleports));
    }

    // 2. Two mods each add an object of the same name part, in either load order: both are there, neither folds into the other.
    [Fact]
    public void TwoModsLeversOfOneNameAreTwoObjectsInEitherLoadOrder()
    {
        var at = QuietSpot();
        using var temp = new TempPlugins();
        var a = temp.Add("a", ["aidyn"], Patch(I08, Lever("a:lever", at)));
        var b = temp.Add("b", ["aidyn"], Patch(I08, Lever("b:lever", at + Vector3.UnitX)));
        foreach (var (order, first) in new[] { (new[] { a, b }, "a:lever"), (new[] { b, a }, "b:lever") })
        {
            var set = PluginSet.Load([Data.Dir, .. order]);
            Assert.Empty(set.Validate(unread: false).Problems);
            var chunk = set.Get<ChunkRecord>(I08);
            Assert.Equal(BaseObjects + 2, chunk.Objects.Count);
            var levers = new[] { "a:lever", "b:lever" }.Select(k => chunk.Object(RecordId.Parse($"aidyn:mapobject/0/I08/{k}"))!).ToList();
            Assert.Equal([at, at + Vector3.UnitX], levers.Select(l => l.Position));
            // The first plugin loaded has the first position after the base's.
            Assert.Equal(BaseObjects, chunk.Object(RecordId.Parse($"aidyn:mapobject/0/I08/{first}"))!.Index);
            Assert.Equal([$"aidyn:mapobject/0/I08/a:lever", "aidyn:mapobject/0/I08/b:lever"], levers.Select(l => chunk.ObjectId(l).ToString()));
        }
    }

    // 3. A mod's objects name its own by ID, a mod's object names a base object, and a mod points a base teleporter at its own point.
    [Fact]
    public void AModsObjectsNameEachOtherAndTheBasesByIdAndABaseTeleporterArrivesAtAModsPoint()
    {
        var at = QuietSpot();
        // A base teleporter with an arrival point, and the chunk it leads to.
        var (portalChunk, portal) = Data.ChunkRecords.SelectMany(c => c.Objects.OfType<TeleporterObject>().Select(t => (c, t)))
            .First(p => p.t.Arrival is not null && p.t.Destination is null);
        var there = ChunkRecord.ChunkOf(portal.Arrival!.Value);
        var basePoint = Data.Chunk(I08).Objects.OfType<ReferencePointObject>().First();
        using var temp = new TempPlugins();
        var mod = temp.Add("mymod", ["aidyn"],
            Patch(I08,
                $$"""{ "type": "referencePoint", "index": "mymod:landing", "position": {{V(at)}}, "radius": 1, "key": "", "facing": [1, 0, 0] }""",
                $$"""{ "type": "teleporter", "index": "mymod:door", "position": {{V(at + Vector3.UnitZ)}}, "radius": 2, "arrival": "aidyn:mapobject/0/I08/mymod:landing", "label": "In" }""",
                $$"""{ "type": "teleporter", "index": "mymod:back", "position": {{V(at - Vector3.UnitZ)}}, "radius": 2, "arrival": "{{Data.Chunk(I08).ObjectId(basePoint)}}", "label": "Back" }""",
                $$"""{ "type": "wanderNode", "index": "mymod:w1", "position": {{V(at)}}, "radius": 1, "wanderRadius": 5, "scatter": 0, "chance": 0, "wait": 0, "flags": "Move", "next": ["aidyn:mapobject/0/I08/mymod:w2"] }""",
                $$"""{ "type": "wanderNode", "index": "mymod:w2", "position": {{V(at + Vector3.UnitX)}}, "radius": 1, "wanderRadius": 5, "scatter": 0, "chance": 0, "wait": 0, "flags": "Move", "next": ["aidyn:mapobject/0/I08/mymod:w1"] }"""),
            ("points.json", $$"""
                [ { "patch": "{{there}}", "objects": [ { "type": "referencePoint", "index": "mymod:porch", "position": [1, 2, 3], "radius": 1, "key": "" } ] },
                  { "patch": "{{portalChunk.Id}}", "objects": [ { "index": {{portal.Index}}, "arrival": "{{there.ToString().Replace("chunk/", "mapobject/", StringComparison.Ordinal)}}/mymod:porch" } ] } ]
                """));
        var set = PluginSet.Load([Data.Dir, mod]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var chunk = set.Get<ChunkRecord>(I08);
        TeleporterObject Door(string key) => (TeleporterObject)chunk.Object(RecordId.Parse($"aidyn:mapobject/0/I08/{key}"))!;

        Assert.Equal(at, TeleportArrival.For(set, Door("mymod:door"))!.Position);
        Assert.Equal(basePoint.Position, TeleportArrival.For(set, Door("mymod:back"))!.Position);
        var patched = (TeleporterObject)set.Get<ChunkRecord>(portalChunk.Id).Object(portal.Index)!;
        Assert.Equal(new Vector3(1, 2, 3), TeleportArrival.For(set, patched)!.Position);

        var play = NewGame(set);
        var map = Load(play, chunk);
        var w1 = (WanderNodeObject)map[RecordId.Parse("aidyn:mapobject/0/I08/mymod:w1")]!;
        var w2 = (WanderNodeObject)map[w1.Next[0]]!;
        Assert.Same(w1, map[w2.Next[0]]);
        Assert.NotSame(w1, w2);
    }

    // 4. A save taken after opening a mod's chest names it, and reloads it opened with another mod added before it, and without the mod drops it.
    [Fact]
    public void ASaveNamesAModsChestOpenedWhateverModsComeAndGo()
    {
        var at = QuietSpot();
        using var temp = new TempPlugins();
        var chests = temp.Add("chests", ["aidyn"], Patch(I08, Chest("chests:chest", at + new Vector3(1.5f, 0, 0))));
        var earlier = temp.Add("earlier", ["aidyn"], Patch(I08, Lever("earlier:lever", at - Vector3.UnitX)));
        var chestId = RecordId.Parse("aidyn:mapobject/0/I08/chests:chest");

        var set = PluginSet.Load([Data.Dir, chests]);
        var play = NewGame(set);
        var map = Load(play, set.Get<ChunkRecord>(I08));
        var chest = (ContainerObject)map[chestId]!;
        Assert.Equal(BaseObjects, chest.Index);
        Assert.True(map.IsActive(chest.Index));
        play.Use.Use(map, chest);
        Assert.False(map.IsActive(chest.Index));
        var save = play.Game.Save();
        Assert.Contains(save.Memories, m => m.MapObject == chestId);

        // The same mod: opened.
        Assert.True(Opened(set, save, out _));
        // Another mod loaded first takes the chest's position, and the chest is still opened.
        var shifted = PluginSet.Load([Data.Dir, earlier, chests]);
        Assert.Equal(BaseObjects + 1, shifted.Get<ChunkRecord>(I08).Object(chestId)!.Index);
        Assert.True(Opened(shifted, save, out var game));
        Assert.DoesNotContain(game.Problems, p => p.Contains("chests:chest", StringComparison.Ordinal));
        // Without the mod, the memory is left out, said in the problems, and the rest loads.
        var without = GameState.Load(Data.Set, save);
        Assert.DoesNotContain(without.Memory.Entries, e => e.Key.MapObject == chestId);
        Assert.Contains(without.Problems, p => p.Contains("aidyn:mapobject/0/I08/chests:chest", StringComparison.Ordinal) && p.Contains("left out", StringComparison.Ordinal));
        Assert.DoesNotContain(without.Save().Memories, m => m.MapObject == chestId);

        bool Opened(PluginSet plugins, HBHT.Plugins.Saves.SaveGame saved, out GameState loaded)
        {
            loaded = GameState.Load(plugins, saved);
            var reloaded = new Play(loaded, new Host(), new MapObjectUse(loaded, MenuText.From(plugins), new Host()));
            var m = Load(reloaded, plugins.Get<ChunkRecord>(I08));
            var c = (ContainerObject)m[chestId]!;
            return !m.IsActive(c.Index) && m.Remembered(loaded.Memory, c);
        }
    }

    // 5. What the loader and validation refuse, each naming the mod and the path.
    [Fact]
    public void ABareNumberOrAnotherPluginsNameForANewObjectIsRefusedAsTheModLoads()
    {
        using var temp = new TempPlugins();
        var number = temp.Add("numbers", ["aidyn"], Patch(I08, $$"""{ "type": "savePoint", "index": {{BaseObjects}}, "position": [0, 0, 0], "radius": 1 }"""));
        var e = Assert.Throws<InvalidDataException>(() => PluginSet.Load([Data.Dir, number]));
        Assert.Contains("numbers", e.Message, StringComparison.Ordinal);
        Assert.Contains($"objects[{BaseObjects}]", e.Message, StringComparison.Ordinal);
        Assert.Contains("\"numbers:shrine\"", e.Message, StringComparison.Ordinal);

        var other = temp.Add("thief", ["aidyn"], Patch(I08, Lever("owner:lever", Vector3.Zero)));
        e = Assert.Throws<InvalidDataException>(() => PluginSet.Load([Data.Dir, other]));
        Assert.Contains("thief", e.Message, StringComparison.Ordinal);
        Assert.Contains("objects[owner:lever]", e.Message, StringComparison.Ordinal);
        Assert.Contains("owner's namespace", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReferenceToAModsObjectThatIsntThereOrAMalformedKeyIsAProblemOfTheModThatWroteIt()
    {
        using var temp = new TempPlugins();
        var mod = temp.Add("mymod", ["aidyn"], Patch(I08,
            $$"""{ "type": "teleporter", "index": "mymod:door", "position": [0, 0, 0], "radius": 2, "arrival": "aidyn:mapobject/0/I08/mymod:nowhere", "label": "Door" }""",
            $$"""{ "type": "teleporter", "index": "mymod:bad", "position": [0, 0, 0], "radius": 2, "arrival": "aidyn:mapobject/0/I08/nowhere", "label": "Door" }"""));
        var set = PluginSet.Load([Data.Dir, mod]);
        var problems = set.Validate(unread: false).Problems;
        var dangling = Assert.Single(problems, p => p.Kind == ProblemKind.Dangling);
        Assert.Equal((I08, "objects[mymod:door].arrival", "mymod"), (dangling.Record, dangling.Path, dangling.Plugin));
        Assert.Contains("aidyn:mapobject/0/I08/mymod:nowhere", dangling.Message, StringComparison.Ordinal);
        var malformed = Assert.Single(problems, p => p.Kind != ProblemKind.Dangling);
        Assert.Equal((I08, "objects[mymod:bad].arrival", "mymod"), (malformed.Record, malformed.Path, malformed.Plugin));
        Assert.Contains("a plugin's name for its object", malformed.Message, StringComparison.Ordinal);
    }

    // 6. The base alone: every object is numbered, at its own number, and named by it.
    [Fact]
    public void EveryBaseObjectIsAtItsIndexAndItsIdIsItsNumber()
    {
        var objects = 0;
        foreach (var chunk in Data.ChunkRecords)
        {
            foreach (var o in chunk.Objects)
            {
                Assert.Null(PositionalLists.NameOf(o));
                var id = chunk.ObjectId(o);
                Assert.Equal(ChunkRecord.ObjectId(chunk.Id, o.Index), id);
                Assert.Equal(o.Index, chunk.PositionOf(id));
                Assert.Same(o, chunk.Object(id));
                objects++;
            }
            Assert.Equal(chunk.Objects.Select(o => o.Index).Order(), chunk.Objects.Select(o => o.Index));
        }
        Assert.True(objects > 20_000, $"{objects} objects");
    }

    private sealed class Host : IMapObjectHost
    {
        public List<TeleporterObject> Teleports { get; } = [];

        public void Teleport(LoadedMap from, TeleporterObject teleporter) => Teleports.Add(teleporter);

        public void OpenLoot(ItemPile loot, int gold) { }

        public void StartScript(LoadedMap map, ScriptObject dialogue) { }

        public void Animate(LoadedMap map, SceneObject actor, int request) { }

        public void Changed(LoadedMap map, SceneObject scene) { }

        public void Sound(HBHT.Core.Audio.OneShot sound) { }
    }

    private sealed record Play(GameState Game, Host Host, MapObjectUse Use);

    private static Play NewGame(PluginSet set)
    {
        var game = GameState.NewGame(set);
        var host = new Host();
        return new Play(game, host, new MapObjectUse(game, MenuText.From(set), host));
    }

    private static LoadedMap Load(Play play, ChunkRecord map) =>
        LoadedMap.Activate(map, Worlds.Chunk(), play.Game.Flags, play.Game.Memory, Kinds.Container, play.Game.Party, new Lcg());
}
