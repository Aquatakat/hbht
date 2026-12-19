using HBHT.Core;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// The base plugin's flags (docs/systems/flags.md#the-records): a record only for a flag with something to say, the network's numbers
/// skipping the rest, and none of those set in any of the user's checkpoints or saves, which hold real play's bits, but the runs 1.0 keeps
/// its numbers in (<see cref="EngineNumbers"/>).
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
        Assert.Equal(2724, flags.Count);
        var network = Core.Flags.FlagNetwork.Load(Data.Set);
        Assert.Equal(5556, network.Count);
        Assert.Equal(5556 - 2724, Enumerable.Range(0, network.Count).Count(h => !network.IsFlag(h)));
    }

    /// <summary>The flags real play set, in a checkpoint's RAM, which no record lacks but the numbers'.</summary>
    [Theory]
    [MemberData(nameof(TestRoms.Checkpoints), MemberType = typeof(TestRoms))]
    public void EveryFlagACheckpointHasSetHasARecord(string name)
    {
        var checkpoint = TestRoms.Checkpoint(name);
        var missing = Enumerable.Range(0, Rig.PakSave.FlagBits).Where(n => checkpoint.Flags[n] && Lacks(Ids.Flag(n))).ToList();
        Assert.Empty(missing);
    }

    /// <summary>The story pak's four saves, from 1.0, and the port's saves of the checkpoints and of the user's play beside the ROMs.</summary>
    [Fact]
    public void EveryFlagTheUsersSavesHaveSetHasARecord()
    {
        var missing = new List<string>();
        foreach (var slot in "ABCD")
            missing.AddRange(StorySaves.Save(Data.Set, slot).Flags.Where(Lacks).Select(f => $"{slot}: {f}"));
        var folder = Path.Combine(TestRoms.Folder, "checkpoints");
        foreach (var path in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.json") : [])
        {
            var save = SaveFile.Read(path, Data.Set);
            missing.AddRange(save.Flags.Where(Lacks).Select(f => $"{Path.GetFileName(path)}: {f}"));
        }
        Assert.Empty(missing);
    }

    /// <summary>Whether a set flag has no record and isn't a bit of one of 1.0's numbers.</summary>
    private bool Lacks(RecordId flag) => !Data.Set.Contains(flag) && EngineNumbers.Of(flag) is null;

    [Fact]
    public void TheNumbersFlagsAreNoFlagsAndAnOldSavesBitsOfThemGoQuietly()
    {
        Assert.Equal(26, EngineNumbers.Written.Sum(n => n.Bits));
        var numbers = EngineNumbers.All.SelectMany(n => Enumerable.Range(n.First, n.Bits)).Select(Ids.Flag).ToList();
        Assert.Equal(Enumerable.Range(2299, 71).Select(Ids.Flag), numbers);
        Assert.DoesNotContain(numbers, Data.Set.Contains);
        Assert.DoesNotContain(Data.Set.All<FlagRecord>(RecordTypes.Flag), f => EngineNumbers.Of(f.Id) is not null);

        // The story save has the bits 1.0 left in it, and the port loads it with no problem and saves it without them.
        var save = StorySaves.Save(Data.Set, 'A');
        Assert.Contains(save.Flags, f => EngineNumbers.Of(f) is not null);
        var game = GameState.Load(Data.Set, save);
        Assert.Empty(game.Problems);
        Assert.DoesNotContain(game.Save().Flags, f => EngineNumbers.Of(f) is not null);
    }

    /// <summary>Nothing in the port writes them back: two days of a new game, through the weather and every terrain.</summary>
    [Fact]
    public void TimeWeatherAndTerrainSetNoneOfTheNumbersFlags()
    {
        var game = GameState.NewGame(Data.Set);
        var terrains = Data.Set.IdsOf(RecordTypes.Terrain).ToList();
        var (parts, falls) = (new HashSet<int>(), new HashSet<string>());
        for (var tick = 0; tick < 2 * 72_000; tick++)
        {
            if (tick % 2_000 == 0)
                game.EnterTerrain(terrains[tick / 2_000 % terrains.Count]);
            game.PassTime(1);
            parts.Add(game.Clock.Number(WorldValue.PartOfDay));
            falls.Add(game.Weather.Precipitation.ToString());
        }
        Assert.Equal(5, parts.Count);
        Assert.True(falls.Count > 1, "The weather never changed.");
        Assert.DoesNotContain(game.Save().Flags, f => EngineNumbers.Of(f) is not null);
    }

    [Fact]
    public void ASaveNamingANumberWithNoRecordLoadsWithoutIt()
    {
        var network = Core.Flags.FlagNetwork.Load(Data.Set);
        var gap = Enumerable.Range(2, network.Count).First(h => !network.IsFlag(h) && EngineNumbers.Of(Ids.Flag(h)) is null);
        var save = StorySaves.Save(Data.Set, 'A');
        var game = GameState.Load(Data.Set, save with { Flags = [.. save.Flags, Ids.Flag(gap)] });
        Assert.Equal([$"{Ids.Flag(gap)} isn't a plain flag any plugin has."], game.Problems);
        Assert.False(game.Flags.IsSet(Ids.Flag(gap)));
        Assert.All(save.Flags.Where(f => EngineNumbers.Of(f) is null && !game.Flags.IsDerived(game.Flags.Handle(f)) && Number(f) != 3617), f => Assert.True(game.Flags.IsSet(f), $"{f}"));
    }
}
