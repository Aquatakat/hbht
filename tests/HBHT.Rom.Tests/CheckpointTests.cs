using HBHT.Core.Calendar;
using HBHT.Core.Flags;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Engine;
using HBHT.Rom.Import;
using HBHT.Rom.Quests;
using HBHT.Rom.Rig;

namespace HBHT.Rom.Tests;

/// <summary>
/// Checks the flag network against the user's checkpoints (ares save states next to the ROMs). Each
/// state holds the console's flags, which the port has to reproduce. The tests skip without them.
/// </summary>
public class CheckpointTests
{
    // The flags are the same in 1.0 and the debug ROM, so both are checked against 1.0's records.
    private static readonly Lazy<List<FlagRecord>> Records =
        new(() =>
        {
            var rom = TestRoms.Get(RomVersionId.Na10);
            var db = GameDb.Read(rom);
            return FlagImporter.BuildFlags(db, FlagLabels.Read(rom, db));
        });

    private static FlagNetwork Network() => new(Records.Value, RecordId.Decimal(RecordTypes.Flag, EngineFlags.NewJournalEntry));

    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void TheNetworkReproducesTheDerivedFlags(string name)
    {
        var checkpoint = TestRoms.Checkpoint(name);
        var network = Network();
        // The network holds every flag but the journal triggers, 5556 on, which it keeps as its entries' flags.
        Assert.Equal(checkpoint.Flags.Count, network.Count + 71);

        // The numbers 1.0 keeps in runs of flags, read from the flags themselves: the party's best are 0, since it never writes them.
        network.Numbers = check => Value(checkpoint, EngineFlags.Numbers.Single(r => r.Reads == check));
        network.Restore(h => checkpoint.Flags[h]);

        var wrong = Enumerable.Range(0, network.Count)
            .Where(h => network.IsDerived(h) && network.Peek(h) != checkpoint.Flags[h])
            .Select(h => $"{h} (port {network.Peek(h)}, console {checkpoint.Flags[h]})").ToList();
        // Journal trigger 5556 + i is entry i's flag counted above 0.
        foreach (var listing in Records.Value.Where(f => f.Journal is not null))
        {
            var trigger = EngineFlags.JournalTriggers + int.Parse(listing.Journal!.Value.Key, System.Globalization.CultureInfo.InvariantCulture);
            if (network.Get(listing.Id) != checkpoint.Flags[trigger])
                wrong.Add($"{trigger} (entry flag {listing.Id}: port {network.Get(listing.Id)}, console {checkpoint.Flags[trigger]})");
        }
        Assert.True(wrong.Count == 0,
            $"{wrong.Count} of {Enumerable.Range(0, network.Count).Count(network.IsDerived)} derived flags differ in {name}: {string.Join(", ", wrong)}");
    }

    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void TheCalendarFlagsMatchTheClock(string name)
    {
        var checkpoint = TestRoms.Checkpoint(name);
        // The TerrainPointer: see docs/reference-rig.md.
        var terrain = checkpoint.ReadWord(name.StartsWith("AidynDebug", StringComparison.Ordinal) ? 0x800F1BBC : 0x800E303C);
        var partOfDay = checkpoint.ReadByte(terrain + 2);
        var moonPhases = checkpoint.ReadByte(terrain + 3);
        var dayNightMagic = checkpoint.ReadByte(terrain + 5);
        var rain = checkpoint.ReadByte(terrain + 6);
        var time = checkpoint.ReadWord(terrain + 0x20);
        var terrainType = checkpoint.ReadByte(terrain + 0x24);

        var clock = new GameClock { Time = time };
        var wrong = EngineFlags.Numbers.Except(EngineFlags.Best)
            .Select(r => (Range: r, Console: Value(checkpoint, r), Port: r.Reads switch
            {
                ScriptOp.CheckWorld { Value: WorldValue.Precipitation } => rain,
                ScriptOp.CheckWorld number => clock.Number(number.Value),
                // The terrain's four flags keep the low bits of its 28 types.
                _ => terrainType & 0xF,
            }))
            .Where(n => n.Console != n.Port).Select(n => $"{n.Range.Description} (port {n.Port}, console {n.Console})").ToList();
        Assert.True(wrong.Count == 0,
            $"Numbers differ in {name} (time {time}, part of the day {partOfDay}, moon {moonPhases}, magic {dayNightMagic}, rain {rain}, terrain {terrainType}): {string.Join(", ", wrong)}");
        Assert.All(EngineFlags.Best, r => Assert.Equal(0, Value(checkpoint, r)));

        Assert.Equal(partOfDay, Value(checkpoint, EngineFlags.TimeOfDay));
        Assert.Equal(moonPhases, Value(checkpoint, EngineFlags.MoonPhase));
        Assert.Equal(0, dayNightMagic);
    }

    private static int Value(AresCheckpoint checkpoint, EngineFlagRange range) =>
        Enumerable.Range(0, range.Bits).Sum(i => checkpoint.Flags[range.First + i] ? 1 << i : 0);

    /// <summary>
    /// The runs for the party's best are 1.0's own two tables', <c>Flags.SyncPartyStat</c>'s of five (<c>0x800daf04</c>) and
    /// <c>Flags.SyncPartySkill</c>'s of four (<c>0x800daf2c</c>): the first flag, the last, the number as last written and the stat or skill.
    /// </summary>
    [Fact]
    public void ThePartysBestAreTheRunsItsTablesName()
    {
        var data = CodeSegment.At(TestRoms.Get(RomVersionId.Na10), 0x800daf04);
        var read = new List<(int, int, ScriptOp.Check)>();
        for (var i = 0; i < 9; i++)
        {
            var entry = data[(i * 8)..];
            var first = entry[0] << 8 | entry[1];
            read.Add((first, (entry[2] << 8 | entry[3]) - first + 1, i < 5
                ? new ScriptOp.CheckBestStat(RecordId.Decimal(RecordTypes.Stat, entry[6]))
                : new ScriptOp.CheckBestSkill(RecordId.Decimal(RecordTypes.Skill, entry[6]))));
        }
        Assert.Equal(read, EngineFlags.Best.Select(r => ((int)r.First, r.Bits, r.Reads!)));
    }
}
