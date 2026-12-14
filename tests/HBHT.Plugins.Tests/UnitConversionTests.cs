using System.Text.Json;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>The original's scales the importer converts give back the original's number, for every value it could hold (ADR 0051).</summary>
public sealed class UnitConversionTests
{
    [Fact]
    public void EveryOneOfTheOriginalsFracsComesBackFromASoundKeysShareWrittenAndRead()
    {
        for (var frac = 0; frac <= ushort.MaxValue; frac++)
        {
            var key = new SoundKey(SoundKey.Share(frac), RecordIds.Request(2), []);
            var read = JsonSerializer.Deserialize<SoundKey>(JsonSerializer.Serialize(key, PluginJson.Options), PluginJson.Options)!;
            Assert.Equal(frac, read.Frac);
        }
    }
}
