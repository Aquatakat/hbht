using System.Numerics;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class MapObjectPresenceTests
{
    private static Func<RecordId, bool> Set(params int[] flags) => id => flags.Any(f => Flag(f) == id);

    private static readonly RecordId Entity = RecordId.Parse("aidyn:entity/0x0001");

    /// <summary>An encounter, or with a script an npc.</summary>
    private static PartyObject Party(RecordId? dialogue) =>
        (dialogue is { } script
            ? (PartyObject)new NpcObject(0, Vector3.Zero, 5, null, Entity, null, PartyFlags.None, script)
            : new EncounterObject(0, Vector3.Zero, 5, null, Entity, null, PartyFlags.None, [], null, 1, 1) { Hunts = true })
        with
        {
            Enabled = new FlagGate(Flag(10)),
            Used = new FlagWrite(Flag(11)),
        };

    private static ContainerObject Container(RecordId kind, bool gated = false) =>
        new(0, Vector3.Zero, 5, gated ? new FlagGate(Flag(12)) : null, kind,
            Flag(13), Flag(14), 0, 0, null, 0, null)
        {
            Enabled = gated ? new FlagGate(Flag(10)) : null,
        };

    [Fact]
    public void MostObjectsAreThereWhileTheirVisibleGateHolds()
    {
        var sound = new SoundObject(0, Vector3.Zero, 5, new FlagGate(Flag(12), Inverted: true),
            RecordId.Parse("aidyn:sample/0x0001"), 1, 0, 0, SoundFlags.None);
        Assert.True(MapObjectPresence.There(sound, Set()));
        Assert.False(MapObjectPresence.There(sound, Set(12)));
        Assert.True(MapObjectPresence.There(new SavePointObject(0, Vector3.Zero, 5, null), Set()));
    }

    [Fact]
    public void AFightIsGoneOnceBeatenButAConversationStays()
    {
        Assert.False(MapObjectPresence.There(Party(null), Set()));
        Assert.True(MapObjectPresence.There(Party(null), Set(10)));
        Assert.False(MapObjectPresence.There(Party(null), Set(10, 11)));
        Assert.True(MapObjectPresence.There(Party(RecordId.Parse("aidyn:script/0x0001")), Set(10, 11)));
    }

    [Fact]
    public void AChestIsGoneOnceOpenedOrDestroyed()
    {
        var chest = Container(BaseContainers.Chest);
        Assert.True(MapObjectPresence.There(chest, Set()));
        Assert.False(MapObjectPresence.There(chest, Set(13)));
        Assert.False(MapObjectPresence.There(chest, Set(14)));
    }

    [Fact]
    public void AHerbSourceNeedsBothGates()
    {
        var herb = Container(BaseContainers.Herb, gated: true);
        Assert.False(MapObjectPresence.There(herb, Set(10)));
        Assert.False(MapObjectPresence.There(herb, Set(12)));
        Assert.True(MapObjectPresence.There(herb, Set(10, 12)));
    }

    /// <summary>1.0 shows it again, to give nothing: the port's fix (docs/systems/map-objects.md#a-chunks-objects-at-run-time).</summary>
    [Fact]
    public void ALooseItemTakenIsGoneWhateverItsGates()
    {
        var item = Container(BaseContainers.LooseItem, gated: true);
        Assert.True(MapObjectPresence.There(item, Set(10, 12)));
        Assert.False(MapObjectPresence.There(item, Set(10, 12, 13)));
        Assert.False(MapObjectPresence.There(item, Set(10, 12, 14)));
    }
}
