using HBHT.Core;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// The base plugin's flags (docs/systems/flags.md#the-records): a record only for a flag with something to say, the network's numbers
/// skipping the rest, and none of those set in any of the user's checkpoints or saves, which hold real play's bits.
/// </summary>
public sealed class FlagRecordTests(Na10Import fixture)
{
    private Na10Import.Loaded Data => fixture.Data;

    private static int Number(RecordId id) => int.Parse(id.Key, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void EveryFlagRecordHasSomethingToSayAndTheRestAreNoFlags()
    {
        var flags = Data.Set.All<FlagRecord>(RecordTypes.Flag).ToList();
        var others = Data.Set.Ids.Where(id => id.Type != RecordTypes.Flag)
            .Select(id => new KeyValuePair<RecordId, System.Text.Json.Nodes.JsonObject>(id, Data.Set.GetJson(id)!));
        var named = FlagImporter.Named(others, flags);
        Assert.All(flags, f => Assert.True(FlagImporter.Says(f, named), $"{f.Id}"));
        // Every flag a record names has one.
        Assert.DoesNotContain(named, id => id.Namespace == RecordId.BaseNamespace && !Data.Set.Contains(id));
        Assert.Equal(2750, flags.Count);
        var network = Core.Flags.FlagNetwork.Load(Data.Set);
        Assert.Equal(5556, network.Count);
        Assert.Equal(5556 - 2750, Enumerable.Range(0, network.Count).Count(h => !network.IsFlag(h)));
    }

    /// <summary>The flags real play set, in a checkpoint's RAM, which no record lacks.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void EveryFlagACheckpointHasSetHasARecord(string name)
    {
        var checkpoint = TestRoms.Checkpoint(name);
        var missing = Enumerable.Range(0, Rig.PakSave.FlagBits).Where(n => checkpoint.Flags[n] && !Data.Set.Contains(Ids.Flag(n))).ToList();
        Assert.Empty(missing);
    }

    /// <summary>The story pak's four saves, from 1.0, and the port's saves of the checkpoints and of the user's play beside the ROMs.</summary>
    [Fact]
    public void EveryFlagTheUsersSavesHaveSetHasARecord()
    {
        var missing = new List<string>();
        foreach (var slot in "ABCD")
            missing.AddRange(StorySaves.Save(Data.Set, slot).Flags.Where(f => !Data.Set.Contains(f)).Select(f => $"{slot}: {f}"));
        var folder = Path.Combine(TestRoms.Folder, "checkpoints");
        foreach (var path in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.json") : [])
        {
            var save = SaveFile.Read(path, Data.Set);
            missing.AddRange(save.Flags.Where(f => !Data.Set.Contains(f)).Select(f => $"{Path.GetFileName(path)}: {f}"));
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void ASaveNamingANumberWithNoRecordLoadsWithoutIt()
    {
        var network = Core.Flags.FlagNetwork.Load(Data.Set);
        var gap = Enumerable.Range(2, network.Count).First(h => !network.IsFlag(h));
        var save = StorySaves.Save(Data.Set, 'A');
        var game = GameState.Load(Data.Set, save with { Flags = [.. save.Flags, Ids.Flag(gap)] });
        Assert.Equal([$"{Ids.Flag(gap)} isn't a plain flag any plugin has."], game.Problems);
        Assert.False(game.Flags.IsSet(Ids.Flag(gap)));
        Assert.All(save.Flags.Where(f => !game.Flags.IsDerived(game.Flags.Handle(f)) && Number(f) != 3617), f => Assert.True(game.Flags.IsSet(f), $"{f}"));
    }
}
