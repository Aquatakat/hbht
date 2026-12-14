using System.Globalization;
using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

public sealed class MapObjectImportTests(Na10Import fixture)
{
    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>The chunks that were imported from a Borg9: one, or for the nine the original shares, every cell that uses it (docs/formats/maps.md#chunks-in-the-base-plugin).</summary>
    private IEnumerable<ChunkRecord> ChunksOf(int borg9) => Data.ChunkRecords.Where(c => c.Collision == RecordId.Hex(RecordTypes.Collision, borg9));

    [Fact]
    public void EveryMapObjectOfEveryTypeIsImportedInIndexOrder()
    {
        var maps = Data.ChunkRecords;
        var counts = maps.SelectMany(m => m.Objects).GroupBy(o => o.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<string, int>
        {
            [nameof(ReferencePointObject)] = 9381,
            // Without the 3 scenes in 0x11AF and the sound in 0x0E96 the original has only without the Expansion Pak.
            [nameof(SceneObject)] = 8366,
            [nameof(WanderNodeObject)] = 2052,
            [nameof(EncounterObject)] = 658,
            [nameof(NpcObject)] = 421,
            [nameof(SoundObject)] = 1037,
            [nameof(TeleporterObject)] = 894,
            [nameof(LightObject)] = 777,
            [nameof(ContainerObject)] = 370,
            [nameof(ScriptObject)] = 364,
            [nameof(TripwireObject)] = 302,
            [nameof(CameraObject)] = 244,
            [nameof(SavePointObject)] = 3,
        }, counts);
        Assert.Equal(24869, maps.Sum(m => m.Objects.Count));

        // Code objects are left out, so indices can skip, but never repeat or go backwards.
        foreach (var map in maps)
            Assert.Equal(map.Objects.Select(o => o.Index).Order().Distinct(), map.Objects.Select(o => o.Index));

        // Every object of a chunk's Borg9 that isn't a code object, or there only without the Expansion Pak, is there, with
        // the ROM's own index.
        foreach (var (borg, romObjects) in Data.RomObjects)
        {
            var expected = romObjects.Where(o => o.Type != Maps.VoxelType.Code && !o.Flags.HasFlag(Maps.VoxelFlags.NoExpansionPak))
                .Select(o => o.Index);
            Assert.All(ChunksOf(borg), chunk => Assert.Equal(expected, chunk.Objects.Select(o => o.Index)));
        }
    }

    /// <summary>The ROM's objects of every chunk with the chunk's, by index.</summary>
    private IEnumerable<(Maps.VoxelObject Rom, MapObject Object)> Paired() =>
        from pair in Data.RomObjects
        from chunk in ChunksOf(pair.Key)
        from o in chunk.Objects
        select (pair.Value.First(r => r.Index == o.Index), o);

    /// <summary>The ROM's objects of a chunk's Borg9.</summary>
    private IReadOnlyList<Maps.VoxelObject> RomOf(ChunkRecord chunk) =>
        Data.RomObjects.First(kv => RecordId.Hex(RecordTypes.Collision, kv.Key) == chunk.Collision).Value;

    /// <summary>
    /// A reference point's mark is a script mark only (docs/systems/map-objects.md#reference-points): the points whose ROM id has bit 15
    /// set have none, and every mark a script object's or npc's script names finds in its stage the point the ROM's whole id found.
    /// </summary>
    [Fact]
    public void EveryMarkAScriptNamesFindsThePointTheRomsIdFound()
    {
        var points = Paired().Where(p => p.Object is ReferencePointObject).ToList();
        Assert.Equal(9381, points.Count);
        Assert.All(points, p =>
        {
            int id = ((Maps.ReferencePointData)p.Rom.Data!).Id;
            Assert.Equal(id < 0x8000 ? id : null, ((ReferencePointObject)p.Object).Mark);
        });
        Assert.Equal(2477, points.Count(p => ((ReferencePointObject)p.Object).Mark is null));

        var scripts = Data.Set.All<ScriptRecord>(RecordTypes.Script).ToDictionary(s => s.Id);
        var found = 0;
        var failures = new List<string>();
        foreach (var (chunk, starter) in Data.ChunkRecords.SelectMany(c => c.Objects.Select(o => (c, o))))
        {
            (RecordId Plays, RecordId Stage, int Marks)? start = starter switch
            {
                ScriptObject s => (s.Plays, s.Stage ?? chunk.Id, s.Marks),
                NpcObject { MarksFrom: { } from } n when Data.Objects[from] is ScriptObject s => (n.Script, s.Stage ?? chunk.Id, s.Marks),
                NpcObject n => (n.Script, chunk.Id, 0),
                _ => null,
            };
            if (start is not { } st || !scripts.TryGetValue(st.Plays, out var script))
                continue;
            var stage = Data.Chunk(st.Stage);
            var rom = RomOf(stage);
            foreach (var mark in MapImporter.MarksNamed(script))
            {
                var target = st.Marks + mark;
                // As the port found it before: the first point whose ROM id, bit 15 and all, is the mark.
                var before = rom.FirstOrDefault(o => o.Data is Maps.ReferencePointData p && p.Id == target)?.Index;
                var now = stage.Objects.OfType<ReferencePointObject>().FirstOrDefault(p => p.Mark == target)?.Index;
                if (before != now)
                    failures.Add($"{chunk.ObjectId(starter.Index)}: mark {target} in {stage.Id} found {before}, now {now}");
                found += now is null ? 0 : 1;
            }
        }
        Assert.Empty(failures);
        Assert.True(found > 1000, $"{found} marks found");
    }

    [Fact]
    public void ASoundsWaitsInTicksOverSixtyAreTheRomsSecondsBitForBit()
    {
        var sounds = Paired().Where(p => p.Object is SoundObject).ToList();
        Assert.Equal(1037, sounds.Count);
        Assert.All(sounds, p =>
        {
            var (rom, sound) = ((Maps.AudioData)p.Rom.Data!, (SoundObject)p.Object);
            Assert.Equal(BitConverter.SingleToInt32Bits(rom.MinWait), BitConverter.SingleToInt32Bits(sound.MinWait / 60f));
            Assert.Equal(BitConverter.SingleToInt32Bits(rom.MaxWait), BitConverter.SingleToInt32Bits(sound.MaxWait / 60f));
        });
    }

    [Fact]
    public void ALightsPeriodInTicksOverSixtyIsTheRomsSpeedBitForBit()
    {
        var lights = Paired().Where(p => p.Object is LightObject).ToList();
        Assert.Equal(777, lights.Count);
        Assert.All(lights, p => Assert.Equal(BitConverter.SingleToInt32Bits(((Maps.LightData)p.Rom.Data!).Speed),
            BitConverter.SingleToInt32Bits(((LightObject)p.Object).Period / 60f)));
    }

    [Fact]
    public void LinksStayInTheirMapAndLeadContainersAndAnimatedActorsToTheirScenes()
    {
        var objects = Data.Objects;
        var failures = new List<string>();
        foreach (var (map, o) in Data.ChunkRecords.SelectMany(m => m.Objects.Select(o => (m, o))))
        {
            if (o.Link is { } link && (ChunkRecord.ChunkOf(link) != map.Id || !objects.ContainsKey(link)))
                failures.Add($"{map.ObjectId(o.Index)} links to {link}");
        }
        Assert.Empty(failures);

        // GetVoxelObjectFromLink follows links until it reaches the type it wants, up to 51 steps.
        MapObject? Follow(RecordId voxel, Func<MapObject, bool> wanted)
        {
            var current = objects[voxel];
            for (var step = 0; step < 51 && current.Link is { } next; step++)
            {
                current = objects[next];
                if (wanted(current))
                    return current;
            }
            return wanted(current) ? current : null;
        }

        foreach (var (id, _, _) in Data.Of<ContainerObject>())
        {
            if (Follow(id, o => o is SceneObject) is null)
                failures.Add($"{id}: a container reaches no scene");
        }
        Assert.Empty(failures);

        var animated = Data.Of<TripwireObject>().Where(t => t.Object.Does is AnimateAction).ToList();
        Assert.NotEmpty(animated);
        foreach (var (id, _, _) in animated)
        {
            if (Follow(id, o => o is SceneObject) is not SceneObject scene)
                failures.Add($"{id}: an Animate trigger reaches no scene");
            else if (scene.Models[0].Model.Type != RecordTypes.Actor)
                failures.Add($"{id}: an Animate trigger reaches {scene.Index}, whose first model is {scene.Models[0].Model}");
        }
        Assert.Empty(failures);
    }

    [Fact]
    public void WanderNodesPartiesAndCamerasNameObjectsOfTheRightTypeInTheirMap()
    {
        var objects = Data.Objects;
        var failures = new List<string>();
        foreach (var (id, map, node) in Data.Of<WanderNodeObject>())
        {
            foreach (var next in node.Next)
            {
                if (ChunkRecord.ChunkOf(next) != map.Id || objects[next] is not WanderNodeObject)
                    failures.Add($"{id}: next {next} isn't a wander node in its map");
            }
        }
        foreach (var (id, map, party) in Data.Of<PartyObject>())
        {
            if (party.Home is not { } home || ChunkRecord.ChunkOf(home) != map.Id || objects[home] is not WanderNodeObject { Flags: var flags })
                failures.Add($"{id}: home {party.Home} isn't a wander node in its map");
            // The original crashes if a party's home node doesn't have Move.
            else if (!flags.HasFlag(WanderFlags.Move))
                failures.Add($"{id}: home {home} has {flags}, not Move");
        }
        foreach (var (id, map, camera) in Data.Of<CameraObject>().Where(c => c.Object.ReferencePoint is not null))
        {
            var point = camera.ReferencePoint!.Value;
            if (ChunkRecord.ChunkOf(point) != map.Id || objects[point] is not ReferencePointObject)
                failures.Add($"{id}: reference point {point} isn't in its map");
        }
        Assert.Empty(failures);
    }

    [Fact]
    public void TeleportersArriveAtReferencePointsOfTheirDestinationChunk()
    {
        var failures = new List<string>();
        foreach (var (id, _, teleporter) in Data.Of<TeleporterObject>())
        {
            var chunk = teleporter.Leads is { } leads ? Data.Set.TryGet<ChunkRecord>(leads) : null;
            if (chunk is null)
                failures.Add($"{id}: no chunk {teleporter.Leads}");
            foreach (var point in new[] { teleporter.Arrival, teleporter.CameraPoint }.OfType<RecordId>())
            {
                if (chunk is null || ChunkRecord.ChunkOf(point) != chunk.Id || Data.Objects[point] is not ReferencePointObject)
                    failures.Add($"{id}: {point} isn't a reference point of {teleporter.Leads}");
            }
        }
        foreach (var (id, _, dialogue) in Data.Of<ScriptObject>().Where(d => d.Object.Stage is not null))
        {
            if (!Data.Set.Contains(dialogue.Stage!.Value))
                failures.Add($"{id}: no chunk {dialogue.Stage}");
        }
        foreach (var (id, _, npc) in Data.Of<NpcObject>().Where(n => n.Object.MarksFrom is not null))
        {
            if (Data.Objects.GetValueOrDefault(npc.MarksFrom!.Value) is not ScriptObject { Stage: not null })
                failures.Add($"{id}: its stage {npc.MarksFrom} isn't a script object with a stage");
        }
        Assert.Empty(failures);
    }

    [Fact]
    public void ScriptsEntitiesLootAndItemsNamedByMapObjectsAreRecords()
    {
        var set = Data.Set;
        var failures = new List<string>();
        void Has(RecordId id, RecordId? named, string what)
        {
            if (named is { } record && !set.Contains(record))
                failures.Add($"{id}: {what} {record} isn't a record");
        }

        foreach (var (id, _, dialogue) in Data.Of<ScriptObject>())
        {
            Has(id, dialogue.Plays, "script");
            if (dialogue.Plays.Type != RecordTypes.Script)
                failures.Add($"{id}: script {dialogue.Plays} isn't a script");
        }
        foreach (var (id, _, party) in Data.Of<PartyObject>())
        {
            if (party is NpcObject npc)
            {
                Has(id, npc.Script, "script");
                if (npc.Script.Type != RecordTypes.Script)
                    failures.Add($"{id}: script {npc.Script} isn't a script");
            }
            Has(id, party.Entity, "entity");
            Has(id, party.BonusLoot, "loot");
            foreach (var enemy in party.Fighters)
                Has(id, enemy.Entity, "enemy");
        }
        foreach (var (id, _, container) in Data.Of<ContainerObject>())
        {
            Has(id, container.Loot, "loot");
            Has(id, container.Item, "item");
        }
        Assert.Empty(failures);
        // A container's loot is always a table, even the two whose data names a potion.
        Assert.All(Data.Of<ContainerObject>(), c => Assert.True(c.Object.Loot is null or { Type: RecordTypes.Loot }, $"{c.Id}: {c.Object.Loot}"));
        Assert.Contains(Data.Of<ContainerObject>(), c => c.Object.Item is { Type: RecordTypes.Item } item && item.Key.StartsWith("0x10", StringComparison.Ordinal));

        // Something of each is there to be checked.
        Assert.Contains(Data.Of<NpcObject>(), p => p.Object.Loot is not null);
        Assert.Contains(Data.Of<EncounterObject>(), p => p.Object.Loot is not null);
        Assert.Contains(Data.Of<ContainerObject>(), c => c.Object.Loot is not null);
        Assert.Contains(Data.Of<ContainerObject>(), c => c.Object.Item is not null);
    }

    [Fact]
    public void TheMissingReferencePointsAreExactlyTheKnownOnes()
    {
        // patioL2 (Borg9 6257, object 0) names a point its destination doesn't have, and five teleporters into
        // Jundar's interiors A01 name camera points it doesn't have. (A shared Borg9 has no teleporters, so each is in one chunk.)
        (int Borg9, int Index) patio = (6257, 0);
        HashSet<(int, int)> cameras = [(5278, 0), (5300, 1), (5412, 1), (5432, 0), (6257, 0)];
        var failures = new List<string>();
        var teleporters = 0;
        foreach (var (borg, romObjects) in Data.RomObjects)
        {
            foreach (var map in ChunksOf(borg))
            foreach (var rom in romObjects.Where(o => o.Data is Maps.TeleporterData))
            {
                teleporters++;
                var data = (Maps.TeleporterData)rom.Data!;
                var o = (TeleporterObject)map.Objects.Single(x => x.Index == rom.Index);
                var where = $"{map.ObjectId(rom.Index)}";

                var ownPosition = data.RefPoint == Maps.TeleporterData.OwnPosition;
                var lost = (borg, rom.Index) == patio;
                if ((o.Arrival is null) != (ownPosition || lost))
                    failures.Add($"{where}: arrival {o.Arrival}, ROM point 0x{data.RefPoint:X}");
                if (lost && ownPosition)
                    failures.Add($"{where}: the missing arrival is the teleporter's own position");

                var noCamera = data.CameraRefPoint == 0;
                var lostCamera = cameras.Contains((borg, rom.Index));
                if ((o.CameraPoint is null) != (noCamera || lostCamera))
                    failures.Add($"{where}: camera {o.CameraPoint}, ROM point {data.CameraRefPoint}");
                if (lostCamera && noCamera)
                    failures.Add($"{where}: the missing camera point is 0");

                // A point that's there is the first with the ROM's ID.
                foreach (var (point, id) in new[] { (o.Arrival, data.RefPoint), (o.CameraPoint, data.CameraRefPoint) })
                {
                    if (point is not { } found)
                        continue;
                    var destination = Data.Chunk(o.Leads!.Value);
                    var first = RomOf(destination).First(r => r.Data is Maps.ReferencePointData p && p.Id == id);
                    if (found != destination.ObjectId(first.Index))
                        failures.Add($"{where}: {found} isn't the first point with ID {id}");
                }

                if ((o.Found is null) != (data.SecretFlag is 0 or 1))
                    failures.Add($"{where}: secret flag {o.Found}, ROM flag {data.SecretFlag}");
                else if (o.Found is { } secret && Number(secret) != data.SecretFlag)
                    failures.Add($"{where}: secret flag {secret}, ROM flag {data.SecretFlag}");
            }
        }
        Assert.Empty(failures);
        Assert.Equal(894, teleporters);
    }

    [Fact]
    public void GatesAndFlagsAreOnlyOnTheTypesThatReadThem()
    {
        var failures = new List<string>();
        foreach (var (map, o) in Data.ChunkRecords.SelectMany(m => m.Objects.Select(o => (m, o))))
        {
            var where = map.ObjectId(o.Index);
            var kind = (o as ContainerObject)?.Kind;
            var crate = kind is { } k && Data.Set.Get<ContainerKindRecord>(k).Stays;

            // Parties, dialogues and save points are always there, and so are the plain containers until they're opened.
            // A gate that always holds, flag 0 inverted, is written as none.
            var alwaysThere = o is PartyObject or ScriptObject or SavePointObject || crate;
            if (o.Visible is not null && alwaysThere || o.Visible is { Inverted: true } v && Number(v.Flag) == 0)
                failures.Add($"{where}: a {o.GetType().Name} {kind} has visible gate {o.Visible}");

            var works = o is TeleporterObject or TripwireObject or ScriptObject or PartyObject || (kind is not null && !crate);
            if (o.Enabled is not null && !works || o.Enabled is { Inverted: true } e && Number(e.Flag) == 0)
                failures.Add($"{where}: a {o.GetType().Name} {kind} has enabled gate {o.Enabled}");

            if (o.Used is not null && o is not (ContainerObject or TripwireObject or PartyObject))
                failures.Add($"{where}: a {o.GetType().Name} writes {o.Used}");
            if (o is PartyObject && o.Used is { Clear: true })
                failures.Add($"{where}: a party clears {o.Used.Flag}");

            if (o.Tangible && o is not (TeleporterObject or TripwireObject or ScriptObject))
                failures.Add($"{where}: a {o.GetType().Name} is tangible");
        }
        Assert.Empty(failures);

        // Each gate is used somewhere.
        Assert.Contains(Data.ChunkRecords.SelectMany(m => m.Objects), o => o.Used is { Clear: true });
        Assert.Contains(Data.ChunkRecords.SelectMany(m => m.Objects), o => o.Enabled is { Inverted: true });
        Assert.Contains(Data.ChunkRecords.SelectMany(m => m.Objects), o => o.Tangible);
    }

    [Fact]
    public void TheChunkRecordsWriteBackAsTheFilesTheyCameFrom()
    {
        // A file per chunk, named for its ID (docs/systems/plugins.md#lazy-loading), and no maps or minimaps files any more.
        var records = Path.Combine(Data.Dir, "records");
        Assert.False(Directory.Exists(Path.Combine(records, "maps")));
        Assert.False(File.Exists(Path.Combine(records, "minimaps.json")));
        var files = Directory.GetFiles(Path.Combine(records, "chunks"), "*.json", SearchOption.AllDirectories);
        Assert.Equal(629, files.Length);
        foreach (var chunk in Data.ChunkRecords)
        {
            var written = File.ReadAllBytes(Path.Combine([records, "chunks", .. chunk.Id.Key.Split('/')]) + ".json");
            Assert.Equal(written, JsonSerializer.SerializeToUtf8Bytes(chunk, PluginJson.Options));
        }
    }

    [Fact]
    public void MapObjectsUseFlagsAndStartScripts()
    {
        // The flag uses of map objects.
        var uses = Data.Objects.Keys.SelectMany(v => Data.Index.UsesBy(v)).ToList();
        Assert.Equal(5283, uses.Count);

        // What starts each script: a map object, or another script's RandomLine.
        var starters = Data.Set.All<ScriptRecord>(RecordTypes.Script).SelectMany(s => Data.Index.StartersOf(s.Id)).ToHashSet();
        Assert.Contains(starters, s => s.At is null);
        Assert.Contains(starters, s => s.At is not null);

        // Each way round, the starters agree with what the plugin's objects say they start.
        Assert.All(starters.Where(s => s.At is null), s => Assert.Contains(s, Data.Index.StartedBy(s.By)));
    }

    [Fact]
    public void ScriptsAndShopsGiveAndTakeKeyItems()
    {
        // Every write of a key item's flags by a script or a shop, second effects of a node included.
        var plugin = Data.Set.All<ScriptRecord>(RecordTypes.Script).Select(s => s.Id)
            .Concat(Data.Set.All<ShopRecord>(RecordTypes.Shop).Select(s => s.Id))
            .SelectMany(id => Data.Index.UsesBy(id))
            .Where(u => u.Role is FlagRole.ItemGiven or FlagRole.ItemTaken)
            .Select(u => (u.By, u.At, Flag: Number(u.Flag), Access: u.Access.ToString(), Role: u.Role.ToString()))
            .ToHashSet();
        Assert.Contains(plugin, u => u is { Role: "ItemGiven", By.Type: RecordTypes.Script });
        Assert.Contains(plugin, u => u is { Role: "ItemTaken", By.Type: RecordTypes.Script });
        Assert.Contains(plugin, u => u is { Role: "ItemGiven", By.Type: RecordTypes.Shop });

        // Taking an item clears its held flag and never its region flag, and giving sets both.
        var items = Data.Set.All<ItemRecord>(RecordTypes.Item).Where(i => i.KeyItem is not null).ToDictionary(i => i.KeyItem!.Held);
        var regions = items.Values.Select(i => i.KeyItem!.Region).OfType<RecordId>().ToHashSet();
        Assert.All(plugin.Where(u => u.Role == "ItemTaken"), u => Assert.Equal(("Clear", true), (u.Access, items.ContainsKey(Flag(u.Flag)))));
        Assert.All(plugin.Where(u => u.Role == "ItemGiven"), u => Assert.Equal("Set", u.Access));
        Assert.Contains(plugin, u => u.Role == "ItemGiven" && regions.Contains(Flag(u.Flag)));
    }

    [Fact]
    public void KeyItemsAreGivenByTheKindsOfRecordTheGameGivesThemFrom()
    {
        var items = Data.Set.All<ItemRecord>(RecordTypes.Item).Where(i => i.KeyItem is not null).ToList();
        Assert.Equal(31, items.Count);
        Assert.Equal(18, items.Count(i => i.KeyItem!.Region is not null));

        // Each key item lists its held flag and its region flag, and each flag lists the item.
        foreach (var item in items)
        {
            var key = item.KeyItem!;
            Assert.Contains(new FlagUse(key.Held, item.Id, FlagAccess.Set, FlagRole.KeyItem), Data.Index.UsesOf(key.Held));
            if (key.Region is { } region)
                Assert.Contains(new FlagUse(region, item.Id, FlagAccess.Set, FlagRole.KeyItem), Data.Index.UsesOf(region));
            Assert.Equal(key.Region is null ? 1 : 2, Data.Index.UsesBy(item.Id).Count);
            Assert.All(Data.Index.UsesBy(item.Id), u => Assert.Equal(FlagRole.KeyItem, u.Role));
        }

        // What gives them: scripts, shops, containers and a monster party that's fought.
        var given = Data.Set.All<ScriptRecord>(RecordTypes.Script).Select(s => s.Id)
            .Concat(Data.Set.All<ShopRecord>(RecordTypes.Shop).Select(s => s.Id))
            .Concat(Data.Objects.Keys)
            .SelectMany(id => Data.Index.UsesBy(id))
            .Where(u => u.Role == FlagRole.ItemGiven)
            .ToList();
        Assert.Equal(
            new Dictionary<string, int> { [RecordTypes.Script] = 8, [RecordTypes.Shop] = 2, [RecordTypes.MapObject] = 8 },
            given.GroupBy(u => u.By.Type).ToDictionary(g => g.Key, g => g.Count()));
        var voxels = given.Where(u => u.By.Type == RecordTypes.MapObject).GroupBy(u => Data.Objects[u.By].GetType().Name)
            .ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<string, int> { [nameof(ContainerObject)] = 7, [nameof(EncounterObject)] = 1 }, voxels);
        Assert.All(given, u => Assert.Contains(items, i => i.KeyItem!.Held == u.Flag || i.KeyItem.Region == u.Flag));

        // Map 7 is sold in shop 17, and its held and region flags both come with it.
        var map7 = items.Single(i => i.Name == "Map 7");
        Assert.Equal(Flag(3411), map7.KeyItem!.Held);
        Assert.Equal(Flag(793), map7.KeyItem.Region);
        var shop = Data.Set.Get<ShopRecord>(RecordId.Decimal(RecordTypes.Shop, 17));
        Assert.Contains(shop.Stock, s => s.Item == map7.Id);
        Assert.Equal(
            [new FlagUse(Flag(793), shop.Id, FlagAccess.Set, FlagRole.ItemGiven), new FlagUse(Flag(3411), shop.Id, FlagAccess.Set, FlagRole.ItemGiven)],
            Data.Index.UsesBy(shop.Id));
    }

    [Fact]
    public void TheLighthouseKeeperGivesTheLighthouseKeyAtTwoNodes()
    {
        // The Lighthouse Key has a held flag and no region flag.
        var key = Data.Set.Get<ItemRecord>(RecordId.Parse("aidyn:item/0x1205"));
        Assert.Equal("Lighthouse Key", key.Name);
        Assert.Equal(new KeyItemFlags(Flag(3430)), key.KeyItem);

        // The keeper's conversation (Borg13 890) adds it in two nodes, and nothing takes it.
        var keeper = Script(890);
        var held = Data.Index.UsesOf(Flag(3430));
        Assert.Equal(
            [
                new FlagUse(Flag(3430), keeper, FlagAccess.Set, FlagRole.ItemGiven, 15),
                new FlagUse(Flag(3430), keeper, FlagAccess.Set, FlagRole.ItemGiven, 37),
                new FlagUse(Flag(3430), key.Id, FlagAccess.Set, FlagRole.KeyItem),
            ],
            held.Where(u => u.Role is FlagRole.ItemGiven or FlagRole.ItemTaken or FlagRole.KeyItem));
        var nodes = Data.Set.Get<ScriptRecord>(keeper).Nodes;
        Assert.All([15, 37], n => Assert.Contains(nodes[n].Ops, op => op is ScriptOp.PartyAddItem add && add.Item == key.Id));

        // The conversation's own flag 285, which it checks first and sets, is a different flag from the key's.
        Assert.Contains(new FlagUse(Flag(285), keeper, FlagAccess.Set, FlagRole.ScriptOp, 28), Data.Index.UsesOf(Flag(285)));
        Assert.DoesNotContain(Data.Index.UsesOf(Flag(285)), u => u.Role is FlagRole.ItemGiven or FlagRole.KeyItem);

        // The item is upstream of its flag, and its giver is too.
        Assert.Contains(new QuestEdge(key.Id, Flag(3430), FlagRole.KeyItem, FlagAccess.Set), Data.Index.Upstream(Flag(3430)));
        Assert.Contains(new QuestEdge(keeper, Flag(3430), FlagRole.ItemGiven, FlagAccess.Set), Data.Index.Downstream(keeper));
    }

    [Fact]
    public void ATakenKeyItemClearsOnlyItsHeldFlag()
    {
        // Cradawgh's Body is given by one conversation (0x042D, node 52) and taken by another (0x043F, node 19).
        var body = Data.Set.Get<ItemRecord>(RecordId.Parse("aidyn:item/0x0119"));
        Assert.Equal(new KeyItemFlags(Flag(3417), Flag(799)), body.KeyItem);
        var taker = RecordId.Parse("aidyn:script/0x043F");
        Assert.Equal([new FlagUse(Flag(3417), taker, FlagAccess.Clear, FlagRole.ItemTaken, 19)], Data.Index.UsesBy(taker).Where(u => u.Role == FlagRole.ItemTaken));
        Assert.DoesNotContain(Data.Index.UsesOf(Flag(799)), u => u.Role == FlagRole.ItemTaken);
        Assert.Contains(new FlagUse(Flag(799), RecordId.Parse("aidyn:script/0x042D"), FlagAccess.Set, FlagRole.ItemGiven, 52), Data.Index.UsesOf(Flag(799)));
    }

    [Fact]
    public void TheEhudUndergroundSecretDoorsAreTeleportersInItsMaps()
    {
        var ehud = Data.MapSets.Single(s => s.Label == "EhudUnder");
        var maps = Data.Set.ChunksIn(ehud.Id).Select(c => c.Id).ToHashSet();
        foreach (var n in new[] { 955, 956, 957, 958, 960, 961, 962, 963 })
        {
            var found = Data.Index.UsesOf(Flag(n)).Where(u => u is { Role: FlagRole.SecretFound, Access: FlagAccess.Set }).ToList();
            var door = Assert.Single(found);
            Assert.IsType<TeleporterObject>(Data.Objects[door.By]);
            Assert.Contains(ChunkRecord.ChunkOf(door.By), maps);
        }
    }

    [Fact]
    public void ACheckedChestAndDoorHaveTheFieldsThePlayerSees()
    {
        // A chest with a lock, a trap and gold, which links to its model.
        var chest = Assert.IsType<ContainerObject>(Assert.Single(Data.Chunk(Ids.Chunk(0, "B09")).Objects, o => o.Index == 10));
        Assert.Equal(
            (BaseContainers.Chest, Flag(3378), Flag(3379), 2, 1, RecordId.Parse("aidyn:loot/0x0803"), 1000),
            (chest.Kind, chest.Opened!.Value, chest.Exploded!.Value, chest.LockLevel, chest.TrapLevel, chest.Loot!.Value, chest.Gold));
        Assert.Equal(Ids.MapObject(0, "B09", 11), chest.Link);
        Assert.IsType<SceneObject>(Data.Objects[chest.Link!.Value]);
        Assert.False(string.IsNullOrEmpty(Data.Set.Get<LootRecord>(chest.Loot.Value).Label));

        var door = Assert.IsType<TeleporterObject>(Assert.Single(Data.Chunk(Ids.Chunk(0, "A15")).Objects, o => o.Index == 4));
        Assert.Equal("Front_enter", door.Label);
        Assert.Equal(Ids.Chunk(3, "A03"), door.Leads);
        Assert.Null(door.Destination);
        Assert.Equal(Ids.MapObject(3, "A03", 26), door.Arrival);
        Assert.Equal(
            (4, Flag(5221), Flag(976), 4, Flag(975), Flag(975)),
            (door.LockLevel, door.Unlocked!.Value, door.Picked!.Value, door.TrapLevel, door.TrapDisarmed!.Value, door.Disarmed!.Value));
    }

    [Fact]
    public void OrianasPathLightsAreTheSceneObjectsThatGoOut()
    {
        // RenderVoxelScenes puts out an object whose second model is BORG5_OrianaLight (0x374A).
        var lights = Data.Of<SceneObject>().Where(o => o.Object.GoesOut).ToList();
        Assert.Equal(new Dictionary<string, int> { ["I08"] = 15, ["J08"] = 7, ["K08"] = 1 },
            lights.CountBy(l => l.Map.Name).ToDictionary());
        Assert.All(lights, l =>
        {
            Assert.Equal([RecordId.Hex(RecordTypes.Scene, 0x1910), RecordId.Hex(RecordTypes.Scene, 0x374A)], l.Object.Models.Select(m => m.Model));
            Assert.Equal((2, 5f, 24f), (l.Object.Models.Count, l.Object.Models[0].DrawDistance, l.Object.Models[1].DrawDistance));
        });
        Assert.Equal(lights.Count, Data.Of<SceneObject>().Count(o => o.Object.Models.Any(m => m.Model == RecordId.Hex(RecordTypes.Scene, 0x374A))));
    }

    [Fact]
    public void OnlyThePathLightsFirstLevelDrawsNothing()
    {
        // 0x1910 is a grey quad whose Borg2 (0x190F) is hidden, so the game skips its only draw.
        var empty = Data.Of<SceneObject>().SelectMany(o => o.Object.Models).Where(m => m.Empty).Select(m => m.Model).Distinct();
        Assert.Equal([RecordId.Hex(RecordTypes.Scene, 0x1910)], empty);
        Assert.All(Data.Of<SceneObject>().Where(o => o.Object.GoesOut), l => Assert.Equal([true, false], l.Object.Models.Select(m => m.Empty)));
    }

    [Fact]
    public void APathLightInI08GoesOutAsThePlayerReachesItAndStaysOut()
    {
        var game = Core.GameState.NewGame(Data.Set);
        game.Flags.Set(Flag(50), true);
        var record = Data.Chunk(Ids.Chunk(0, "I08"));
        Core.MapObjects.LoadedMap Load() => Core.MapObjects.LoadedMap.Activate(record, Worlds.Chunk(), game.Flags, game.Memory, Kinds.Container, game.Party, new Core.Rng.Lcg());
        var map = Load();
        var light = Assert.IsType<SceneObject>(map[104]);
        Assert.True(map.IsActive(104));

        // The player 2 south of it, the camera behind him, looking north.
        var at = light.Position + new System.Numerics.Vector3(0, 0.5f, 2);
        var view = new Core.Scenes.SceneView(at, new(at.X, at.Z + 5), new(0, -1), 5, Core.Scenes.ViewCone.Original);
        Assert.Equal([104], map.PutOut(view, game.Memory, record.Id).Select(o => o.Index));
        Assert.False(Load().IsActive(104));
        Assert.True(Load().IsActive(103));
    }

    [Fact]
    public void AtHighestDetailAPathLightFadesOutAsThePlayerNearsItAndATreeShowsItsNearestLevel()
    {
        var map = Data.Chunk(Ids.Chunk(0, "I08"));
        var light = Assert.IsType<SceneObject>(map.Objects.Single(o => o.Index == 104));
        var highest = new Core.Scenes.ObjectDistance(NearestDetail: true);

        // The player south of it, the camera 5 behind him, looking north at it.
        byte[] At(SceneObject o, float distance, Core.Scenes.ObjectDistance range)
        {
            var at = o.Position + new System.Numerics.Vector3(0, 0, distance);
            var view = new Core.Scenes.SceneView(at, new(at.X, at.Z + 5), new(0, -1), 5, Core.Scenes.ViewCone.Original);
            var alphas = new byte[o.Models.Count];
            Core.Scenes.SceneObjectFade.Alphas(o, System.Numerics.Vector3.Zero, view, alphas, range);
            return alphas;
        }

        // The billboard, the second level, shows as the original's does, and fades out as the empty first fades in.
        foreach (var d in new[] { 20f, 10f, 4.5f, 3.5f, 2.5f })
            Assert.Equal(At(light, d, Core.Scenes.ObjectDistance.Original)[1], At(light, d, highest)[1]);
        Assert.Equal([0, 255], At(light, 10, highest));
        Assert.Equal([0, 127], At(light, 3.5f, highest));
        Assert.Equal([0, 0], At(light, 2.5f, highest));

        // A tree near the lights: past its first level's distance the original draws its second, Highest still its first.
        var tree = map.Objects.OfType<SceneObject>().First(o => o.Models.Count == 2 && o.Models.Take(2).All(m => !m.Empty) && !o.GoesOut);
        var past = tree.Models[0].DrawDistance + 1;
        Assert.Equal([0, 255], At(tree, past, Core.Scenes.ObjectDistance.Original));
        Assert.Equal([255, 0], At(tree, past, highest));
        Assert.Equal([255, 0], At(tree, 1, highest));
    }

    [Fact]
    public void TwentyOneOverworldMapsDrawNeighboursWhateverTheView()
    {
        var chunks = Data.MapSets.SelectMany(s => Data.Set.ChunksIn(s.Id).Select(c => (Set: s.Label, Chunk: c))).ToList();
        var forcing = chunks.Where(c => c.Chunk.DrawnNeighbours is not null).ToList();
        Assert.Equal(21, forcing.Count);
        Assert.All(forcing, c => Assert.Equal("Overworld", c.Set));
        Assert.Equal("A15 B08 B15 G14 G19 H14 H19 I14 I17 I18 I19 J15 J16 J17 J19 K19 K20 L20 M20 M21 M22",
            string.Join(' ', forcing.Select(c => c.Chunk.Name).Order()));
        // I18 draws its four corners; I19 its north-east, south-east, south, west and east: 0xEA.
        Assert.Equal(Neighbours.NorthWest | Neighbours.NorthEast | Neighbours.SouthWest | Neighbours.SouthEast,
            Data.Chunk(Ids.Chunk(0, "I18")).DrawnNeighbours);
        Assert.Equal((Neighbours)0xEA, Data.Chunk(Ids.Chunk(0, "I19")).DrawnNeighbours);
    }
}
