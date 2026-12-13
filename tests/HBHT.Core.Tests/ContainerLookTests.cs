using System.Numerics;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Which model a container's linked scene object shows by the flags (<see cref="LoadedMap.LookOf"/>, <see cref="LoadedMap.Looks"/>).</summary>
public class ContainerLookTests
{
    private static readonly RecordId Map = Chunk(0, "K11");

    private static Func<RecordId, bool> Set(params int[] flags) => id => flags.Any(f => Flag(f) == id);

    private static SceneObject Scene(int index) =>
        new(index, Vector3.Zero, 1, new FlagGate(Flag(0)), [], Vector3.Zero, Vector3.One, default, SceneObjectFlags.None);

    // A container whose opened flag is 13 and exploded flag 14, linked to the scene object after it.
    private static ContainerObject Container(int index, RecordId? kind = null) =>
        new(index, Vector3.Zero, 5, null, kind ?? BaseContainers.Chest, Flag(13), Flag(14), 0, 0, null, 0, null) { Link = ChunkRecord.ObjectId(Map, index + 1) };

    [Fact]
    public void AnOpenedFlagShowsTheOpenedModelAndAnExplodedOneTheDestroyed()
    {
        var chest = Container(0);
        var memory = new MapObjectMemory(BattleData.Memory);

        Assert.Equal(ContainerLook.Closed, LoadedMap.LookOf(Map, chest, Kinds.Container(chest.Kind), Set(), memory));
        Assert.Equal(ContainerLook.Opened, LoadedMap.LookOf(Map, chest, Kinds.Container(chest.Kind), Set(13), memory));
        Assert.Equal(ContainerLook.Destroyed, LoadedMap.LookOf(Map, chest, Kinds.Container(chest.Kind), Set(14), memory));
        // Opening is looked at first.
        Assert.Equal(ContainerLook.Opened, LoadedMap.LookOf(Map, chest, Kinds.Container(chest.Kind), Set(13, 14), memory));
    }

    [Fact]
    public void AnEmptiedContainerRememberedByTheMapObjectsShowsOpenedToo()
    {
        var memory = new MapObjectMemory(BattleData.Memory);
        memory.Remember(new Memory(ChunkRecord.ObjectId(Map, 0), MemoryKind.Opened), 0);

        Assert.Equal(ContainerLook.Opened, LoadedMap.LookOf(Map, Container(0), Kinds.Container(BaseContainers.Chest), Set(), memory));
        Assert.Equal(ContainerLook.Closed, LoadedMap.LookOf(Map, Container(2), Kinds.Container(BaseContainers.Chest), Set(), memory));
    }

    [Fact]
    public void AHerbSourceHasNoLook()
    {
        Assert.Null(LoadedMap.LookOf(Map, Container(0, BaseContainers.Herb), Kinds.Container(BaseContainers.Herb), Set(13, 14), new MapObjectMemory(BattleData.Memory)));
    }

    [Fact]
    public void LooksNameTheLinkedSceneObjectsOfTheChangedContainers()
    {
        var record = TestChunk.Of(Map, [Container(0), Scene(1), Container(2), Scene(3), Container(4, BaseContainers.Herb), Scene(5)]);

        Assert.Empty(LoadedMap.Looks(record, Set(), new MapObjectMemory(BattleData.Memory), Kinds.Container));
        Assert.Equal(new Dictionary<int, ContainerLook> { [1] = ContainerLook.Opened, [3] = ContainerLook.Opened },
            LoadedMap.Looks(record, Set(13), new MapObjectMemory(BattleData.Memory), Kinds.Container));
        Assert.Equal(new Dictionary<int, ContainerLook> { [1] = ContainerLook.Destroyed, [3] = ContainerLook.Destroyed },
            LoadedMap.Looks(record, Set(14), new MapObjectMemory(BattleData.Memory), Kinds.Container));
        // Container 0 alone is remembered as emptied.
        Assert.Equal(new Dictionary<int, ContainerLook> { [1] = ContainerLook.Opened }, LoadedMap.Looks(record, Set(), Remembered(0), Kinds.Container));
    }

    private static MapObjectMemory Remembered(int index)
    {
        var memory = new MapObjectMemory(BattleData.Memory);
        memory.Remember(new Memory(ChunkRecord.ObjectId(Map, index), MemoryKind.Opened), 0);
        return memory;
    }
}
