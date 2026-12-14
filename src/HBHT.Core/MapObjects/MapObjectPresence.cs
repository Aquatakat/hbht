using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.MapObjects;

/// <summary>
/// Whether a map object is there as its chunk loads, by the flags (the original's
/// <c>gVoxelFuncs2</c>, checked in 1.0's code; see docs/formats/maps.md). Whether it works once
/// there, its <see cref="MapObject.Enabled"/>, is another question, except for npcs and encounters.
/// </summary>
public static class MapObjectPresence
{
    /// <summary>Whether a flag gate holds: whether the flag differs from its <see cref="FlagGate.Inverted"/>.</summary>
    public static bool Holds(FlagGate gate, Func<RecordId, bool> isSet) => isSet(gate.Flag) != gate.Inverted;

    /// <summary>
    /// Whether the object is there. Most types are there while their <see cref="MapObject.Visible"/>
    /// holds, which the types that don't read it leave out. An npc or encounter is there while its
    /// <see cref="MapObject.Enabled"/> holds and, if it has no dialogue, until beating it sets its
    /// <see cref="MapObject.Used"/>. A container is there while its <see cref="MapObject.Enabled"/> holds as well,
    /// until it's opened or destroyed; what its model shows then is its kind's (<see cref="ContainerKindRecord.Stays"/>).
    /// </summary>
    /// <remarks>
    /// 1.0 doesn't test a loose item's opened flag here (<c>0x80010E40</c>), only as it's used (<c>MapObjectUse.Loot</c>,
    /// <c>0x800105EC</c>), so one whose gates don't go by it, such as the Lighthouse Scroll, showed again when its chunk next loaded, and
    /// couldn't be taken. The port fixes it (docs/systems/map-objects.md#a-chunks-objects-at-run-time).
    /// </remarks>
    /// <param name="isSet">Whether a flag is set.</param>
    public static bool There(MapObject o, Func<RecordId, bool> isSet)
    {
        if (o.Visible is { } visible && !Holds(visible, isSet))
            return false;
        return o switch
        {
            PartyObject party => (party.Enabled is not { } enabled || Holds(enabled, isSet))
                && (party is NpcObject || party.Used is not { } used || !isSet(used.Flag)),
            ContainerObject container => Allowed(container, isSet)
                && !(container.Opened is { } opened && isSet(opened)) && !(container.Exploded is { } exploded && isSet(exploded)),
            _ => true,
        };
    }

    /// <summary>Whether a container's gates hold, whether or not it's been opened or destroyed.</summary>
    internal static bool Allowed(ContainerObject o, Func<RecordId, bool> isSet) =>
        (o.Visible is not { } visible || Holds(visible, isSet)) && (o.Enabled is not { } enabled || Holds(enabled, isSet));
}
