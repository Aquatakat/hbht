using System.Numerics;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Text;

namespace HBHT.Rom.Maps;

/// <summary>Reads the map objects of a Borg9. <see cref="Borg9Map"/> reads the rest.</summary>
public static class Borg9Voxels
{
    private const int HeaderSize = 0x4C;
    private const int PayloadOffset = 0x28;

    public static IReadOnlyList<VoxelObject> Read(byte[] data)
    {
        if (data.Length < HeaderSize)
            throw new InvalidDataException($"A Borg9 is at least 0x{HeaderSize:X} bytes, not 0x{data.Length:X}.");
        var count = Be.U16(data, 0x28);
        var start = Be.U32(data, 0x44);
        var next = Be.U32(data, 0x48);
        // The collision sections follow the objects, 8-byte aligned.
        if (start + count * VoxelObject.Size > next || next - (start + count * VoxelObject.Size) >= 8 || next > data.Length)
            throw new InvalidDataException(
                $"Borg9 map objects at 0x{start:X} ({count}) don't end where its collision starts (0x{next:X}).");

        var objects = new VoxelObject[count];
        for (var i = 0; i < count; i++)
            objects[i] = ReadObject(data.AsSpan((int)start + i * VoxelObject.Size, VoxelObject.Size), i);
        return objects;
    }

    private static VoxelObject ReadObject(ReadOnlySpan<byte> v, int index)
    {
        var type = Be.U16(v, 0x16);
        if (type > (int)VoxelType.Code)
            throw new InvalidDataException($"Map object {index} has unknown type {type}.");
        // A time stamp, padding and a pointer, all set at run time.
        if (Be.U32(v, 0x10) != 0 || Be.U16(v, 0x22) != 0 || Be.U32(v, 0x24) != 0)
            throw new InvalidDataException($"Map object {index} has run-time fields set.");

        var p = v[PayloadOffset..];
        VoxelData? data = (VoxelType)type switch
        {
            VoxelType.Scene => Scene(p),
            VoxelType.Light => new LightData(CodeSegment.Colour(p, 4), CodeSegment.Colour(p, 8), (LightKind)Be.U16(p, 0xC), Be.F32(p, 0x14)),
            VoxelType.Audio => new AudioData((int)Be.U32(p, 0), Be.F32(p, 8), Be.F32(p, 0xC), Be.F32(p, 0x10), (SoundFlags)Be.U16(p, 0x14)),
            VoxelType.WanderNode => new WanderNodeData(Be.F32(p, 8), Be.F32(p, 0xC), Be.F32(p, 0x10), Be.U16(p, 0x14),
                (WanderFlags)Be.U16(p, 0x16), [Be.U16(p, 0x18), Be.U16(p, 0x1A)]),
            VoxelType.Camera => new CameraData(Be.U16(p, 0), (CameraFlags)Be.U16(p, 2), new Vector3(Be.F32(p, 8), Be.F32(p, 0xC), Be.F32(p, 0x10))),
            VoxelType.Container => new ContainerData(Be.U16(p, 0x8), Be.U16(p, 0xA), Be.U16(p, 0xE), new ItemId(Be.U16(p, 0x10)), Be.U16(p, 0x12),
                Be.U16(p, 0x14), Be.U16(p, 0x16), new ItemId(Be.U16(p, 0x18)), Be.F32(p, 0x4)),
            VoxelType.Teleporter => new TeleporterData(((MapSet)Be.U16(p, 0), Be.U16(p, 2), Be.U16(p, 4)), Be.U16(p, 6), Be.U16(p, 0xA), Be.U16(p, 0xC),
                Be.U16(p, 0xE), Be.U16(p, 0x10), Be.U16(p, 0x12), Be.U16(p, 0x14), Be.U16(p, 0x16), Be.U16(p, 0x18), Be.U16(p, 0x1A),
                GameText.Field(p.Slice(0x1C, 16))),
            VoxelType.MonsterParty => new MonsterPartyData(Enemies(p), new ItemId(Be.U16(p, 0x20)), new ItemId(Be.U16(p, 0x22)),
                Be.U16(p, 0x28), Be.U16(p, 0x2A), Be.U16(p, 0x2E), (PartyFlags)Be.U16(p, 0x30), (int)Be.U32(p, 0x34)),
            VoxelType.ReferencePoint => new ReferencePointData(Be.U16(p, 0), GameText.Field(p.Slice(4, 16)),
                new Vector3(Be.F32(p, 0x14), Be.F32(p, 0x18), Be.F32(p, 0x1C))),
            VoxelType.Dialogue => new DialogueData(Be.U16(p, 0), ((MapSet)Be.U16(p, 2), Be.U16(p, 4), Be.U16(p, 6)), Be.U16(p, 8),
                GameText.Field(p.Slice(0xC, 56))),
            VoxelType.Trigger => new TriggerData((TriggerKind)(short)Be.U16(p, 0), Be.U16(p, 4), Be.U16(p, 6), Be.U16(p, 8)),
            _ => null,
        };

        return new VoxelObject(
            index,
            new Vector3(Be.F32(v, 0), Be.F32(v, 4), Be.F32(v, 8)),
            Be.F32(v, 0xC),
            (VoxelType)type,
            (VoxelFlags)Be.U16(v, 0x14),
            [(short)Be.U16(v, 0x18), (short)Be.U16(v, 0x1A)],
            Be.U16(v, 0x1C), Be.U16(v, 0x1E), Be.U16(v, 0x20),
            data);
    }

    private static SceneData Scene(ReadOnlySpan<byte> p)
    {
        // Three model slots, each a draw distance, an index and a run-time pointer.
        var models = new List<RomSceneModel>();
        for (var i = 0; i < 3 && Be.U32(p, i * 12 + 4) is var borg and not 0; i++)
            models.Add(new RomSceneModel((int)borg, Be.F32(p, i * 12)));
        return new SceneData(models, Be.U16(p, 0x40), new Vector3(Be.F32(p, 0x24), Be.F32(p, 0x28), Be.F32(p, 0x2C)),
            new Vector3(Be.F32(p, 0x30), Be.F32(p, 0x34), Be.F32(p, 0x38)), CodeSegment.Colour(p, 0x3C), (RomSceneObjectFlags)Be.U16(p, 0x42));
    }

    private static List<(ItemId, byte, byte)> Enemies(ReadOnlySpan<byte> p)
    {
        var enemies = new List<(ItemId, byte, byte)>();
        for (var i = 0; i < 8; i++)
        {
            var id = Be.U16(p, i * 4);
            if (id != 0)
                enemies.Add((new ItemId(id), p[i * 4 + 2], p[i * 4 + 3]));
        }
        return enemies;
    }

}
