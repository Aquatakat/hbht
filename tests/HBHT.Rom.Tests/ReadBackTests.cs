using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;

namespace HBHT.Rom.Tests;

/// <summary>
/// The import reads back as it was built (<see cref="BaseImporter.ReadBackDiffers"/>), which every import checks: a field left out
/// reads back as what it was (docs/systems/plugins.md#how-records-are-written).
/// </summary>
public sealed class ReadBackTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void ARecordThatReadsBackAsSomethingElseIsFound()
    {
        var chaos = RecordId.Decimal(RecordTypes.School, 0);
        var written = _temp.Aidyn(("schools.json", JsonSerializer.Serialize(new[] { new SchoolRecord(chaos, "Chaos", Spellbook: []) }, PluginJson.Options)));
        JsonObject Built(SchoolRecord school) => JsonSerializer.SerializeToNode(school, PluginJson.Complete)!.AsObject();

        // A nullable list built empty is left out, and reads back as none, which isn't what was built.
        Assert.Equal([chaos], BaseImporter.ReadBackDiffers(written, new Dictionary<RecordId, JsonObject> { [chaos] = Built(new SchoolRecord(chaos, "Chaos", Spellbook: [])) }));
        Assert.Empty(BaseImporter.ReadBackDiffers(written, new Dictionary<RecordId, JsonObject> { [chaos] = Built(new SchoolRecord(chaos, "Chaos")) }));
    }
}
