using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// A loaded chunk's objects gated again by the flags (<see cref="LoadedMap.GateAgain"/>, docs/systems/map-objects.md#gating-again): what a
/// <c>world.regate</c> makes of each kind, and what it leaves as play left it.
/// </summary>
public sealed class GateAgainTests
{
    private static readonly RecordId Map = Chunk(0, "K11");
    private readonly FlagNetwork _flags = ItemData.Flags();
    private readonly MapObjectMemory _memory = new(BattleData.Memory);
    private readonly Lcg _random = new();

    // Every object here is there while flag 2 is set, unless it says otherwise.
    private static readonly FlagGate Gate = new(Flag(2));

    private static SceneObject Scene(int index, FlagGate? visible = null) =>
        new(index, Vector3.Zero, 1, visible, [], Vector3.Zero, Vector3.One, default, SceneObjectFlags.None);

    /// <summary>A container linked to the scene object after it.</summary>
    private static ContainerObject Container(int index, FlagGate? visible, RecordId? opened = null, RecordId? kind = null, int lockLevel = 0) =>
        new(index, Vector3.Zero, 5, visible, kind ?? BaseContainers.Chest, opened, null, lockLevel, 0, null, 5, null) { Link = ChunkRecord.ObjectId(Map, index + 1) };

    private static TeleporterObject Door(int index, FlagGate? visible, RecordId? found = null, int secret = 0) =>
        new(index, Vector3.Zero, 1, visible, null, null, null, 4, null, null, 0, null, null, found, secret, "Door");

    private LoadedMap Load(params MapObject[] objects) =>
        LoadedMap.Activate(TestChunk.Of(Map, objects), Worlds.Chunk(0), _flags, _memory, Kinds.Container, ItemData.NewParty(), _random);

    private GateChanges Again(LoadedMap map) => map.GateAgain(_flags, _memory, ItemData.NewParty(), _random);

    private static int[] Indexes(IEnumerable<MapObject> objects) => [.. objects.Select(o => o.Index)];

    [Fact]
    public void WhatItsFlagsNowHoldForComesAndGoesAgainAsTheyLetGo()
    {
        var map = Load(Container(0, Gate), Scene(1, Gate), Scene(2, Gate), Door(3, Gate), Scene(4), Scene(5, Gate with { Inverted = true }));
        Assert.Equal([4, 5], Enumerable.Range(0, 6).Where(map.IsActive));
        Assert.False(Again(map).Any);

        _flags.Set(Flag(2), true);
        var came = Again(map);
        // The chest's model comes with it and is drawn, but isn't an object come on its own account.
        Assert.Equal([0, 2, 3], Indexes(came.Came));
        Assert.Equal([5], Indexes(came.Went));
        Assert.Equal([1, 2, 5], Indexes(came.Scenery).Order());
        Assert.Equal([0, 1, 2, 3, 4], Enumerable.Range(0, 6).Where(map.IsActive));
        Assert.Equal(ContainerLook.Closed, map.Look(1));
        Assert.False(Again(map).Any);

        _flags.Set(Flag(2), false);
        var went = Again(map);
        Assert.Equal([0, 2, 3], Indexes(went.Went));
        Assert.Equal([5], Indexes(went.Came));
        Assert.Equal([4, 5], Enumerable.Range(0, 6).Where(map.IsActive));
    }

    [Fact]
    public void AnObjectWhoseFlagsHaventChangedStaysAsPlayLeftIt()
    {
        // An emptied chest with no flag, a harvested source and an unlocked door, all ungated, and a secret door the party didn't find.
        var map = Load(Container(0, null), Scene(1), Container(2, null, kind: BaseContainers.Herb), Scene(3), Door(4, null), Door(5, null, Flag(4), secret: 200),
            Scene(6, Gate));
        map.SetActiveInPlay(0, false);
        map.SetLook(1, ContainerLook.Opened);
        map.SetActiveInPlay(2, false);
        map.SetActiveInPlay(3, false);
        map.Teleporter(4)!.LockLevel = 0;
        Assert.False(map.IsActive(5));
        var (share, seed) = (map.HarvestShare, _random.Seed);

        // Nothing remembers that the two were used, so loading the chunk would bring them back; gating again doesn't.
        _flags.Set(Flag(2), true);
        var changes = Again(map);
        Assert.Equal([6], Indexes(changes.Came));
        Assert.Empty(changes.Went);
        Assert.Equal([6], Indexes(changes.Scenery));
        Assert.Equal([1, 4, 6], Enumerable.Range(0, 7).Where(map.IsActive));
        Assert.Equal(ContainerLook.Opened, map.Look(1));
        Assert.Equal(0, map.Teleporter(4)!.LockLevel);
        // And nothing is rolled: neither the Ranger's share nor the secret door's search.
        Assert.Equal((share, seed), (map.HarvestShare, _random.Seed));
    }

    [Fact]
    public void AScriptFillsAnOpenedChestAgainByClearingItsFlagAndEmptiesOneBySettingIt()
    {
        var map = Load(Container(0, null, Flag(3)), Scene(1));
        // Opened in play: its flag is written, then it's no longer active and its model shows it open.
        _flags.Set(Flag(3), true);
        map.SetLook(1, ContainerLook.Opened);
        map.SetActiveInPlay(0, false);
        Assert.False(Again(map).Any);

        _flags.Set(Flag(3), false);
        var filled = Again(map);
        Assert.Equal([0], Indexes(filled.Came));
        Assert.Equal([1], Indexes(filled.Scenery));
        Assert.Equal((true, true, ContainerLook.Closed, 5), (map.IsActive(0), map.IsActive(1), map.Look(1), map.Container(0)!.Gold));

        _flags.Set(Flag(3), true);
        var emptied = Again(map);
        Assert.Equal([0], Indexes(emptied.Went));
        Assert.Equal([1], Indexes(emptied.Scenery));
        Assert.Equal((false, true, ContainerLook.Opened, 0), (map.IsActive(0), map.IsActive(1), map.Look(1), map.Container(0)!.Gold));
    }

    [Fact]
    public void ASecretDoorToldOfIsThere()
    {
        var map = Load(Door(0, null, Flag(4), secret: 200));
        Assert.False(map.IsActive(0));
        _flags.Set(Flag(4), true);
        Assert.Equal([0], Indexes(Again(map).Came));
        Assert.Equal((0, 4), (map.Teleporter(0)!.SecretLevel, map.Teleporter(0)!.LockLevel));
    }

    [Fact]
    public void WhatThePauseMenuBroughtGoesAgainAsItsFlagClears()
    {
        // The menu's closing gates scene objects alone; a regate after it weighs the flags against what the menu saw.
        var map = Load(Scene(0, Gate), Container(1, Gate), Scene(2));
        _flags.Set(Flag(2), true);
        Assert.True(map.Regate(_flags, _memory));
        Assert.True(map.IsActive(0));
        Assert.False(map.IsActive(1));
        _flags.Set(Flag(2), false);
        Assert.Equal([0], Indexes(Again(map).Went));
        Assert.False(map.IsActive(0));
    }

    [Fact]
    public void APathLightPutOutStaysOutThoughItsMemoryHasRunDown()
    {
        var light = Scene(0);
        _memory.Remember(new Memory(ChunkRecord.ObjectId(Map, 0), MemoryKind.PutOut), 0);
        var map = Load(light);
        Assert.False(map.IsActive(0));
        for (var i = 0; i < BattleData.Memory.PutOut; i++)
            _memory.Age();
        Assert.False(Again(map).Any);
        Assert.False(map.IsActive(0));
    }
}
