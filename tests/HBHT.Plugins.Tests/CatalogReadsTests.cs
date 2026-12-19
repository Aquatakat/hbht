using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>What a view looked at, held against the catalog after edits (<see cref="CatalogReads"/>).</summary>
public sealed class CatalogReadsTests : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly ModSession _session;

    private static readonly RecordId Flames = RecordId.Parse("aidyn:spell/0x0303"), TheTrigger = RecordId.Parse("aidyn:trigger/0"), Chunk = RecordId.Parse("aidyn:chunk/0/I08");

    public CatalogReadsTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", """
            [
              { "id": "aidyn:flag/1", "label": "one" }, { "id": "aidyn:flag/2", "label": "two" },
              { "id": "aidyn:spell/0x0303", "name": "Flames", "stamina": 10 },
              { "id": "aidyn:mapset/0", "label": "Overworld" },
              { "id": "aidyn:trigger/0", "on": "script.ended", "subject": "aidyn:flag/1", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }] }
            ]
            """), ("chunks/0/I08.json", """
            { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [{ "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 }] }
            """));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        _session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>Whether what some work looks at holds over an edit.</summary>
    private bool Holds(Action<PluginCatalog> work, Action<ModProject> edit)
    {
        var reads = new CatalogReads(_session.Catalog);
        reads.Note(() => work(_session.Catalog));
        _session.Edit("An edit", edit);
        return reads.Hold(_session.Catalog);
    }

    private static void Stamina(ModProject mod) => mod.Change(Flames, r => r["stamina"] = (int?)r["stamina"] == 7 ? 8 : 7);

    private static void Label(ModProject mod) => mod.Change(Flag(1), r => r["label"] = (string?)r["label"] == "uno" ? "eins" : "uno");

    [Fact]
    public void ARecordThatWasReadHoldsUntilItChanges()
    {
        Assert.False(Holds(c => c.Plugins.Get<SpellRecord>(Flames), Stamina));
        Assert.True(Holds(c => c.Plugins.Get<FlagRecord>(Flag(1)), Stamina));
        Assert.True(Holds(c => c.Plugins.GetJson(Chunk), Stamina));
        Assert.True(Holds(_ => { }, Stamina));
        // Or is gone, or undone.
        Assert.False(Holds(c => c.Plugins.GetJson(Flames), m => m.Remove(Flames)));
    }

    [Fact]
    public void ALineOfTheCatalogHoldsWhileItSaysTheSame()
    {
        // A spell's line is its name.
        Assert.True(Holds(c => c.Find(Flames), Stamina));
        Assert.False(Holds(c => c.Find(Flag(1)), Label));
        // The trigger's line names the flag, though the trigger is as it was.
        Assert.False(Holds(c => c.Find(TheTrigger), Label));
        Assert.True(Holds(c => c.Plugins.GetJson(TheTrigger), Label));
    }

    [Fact]
    public void WhatNamesARecordAndATypesRecordsHoldWhileTheyreTheSame()
    {
        static void Trigger(ModProject mod) => mod.Set(RecordId.Parse("mm:trigger/a"), TestJson("""{ "id": "mm:trigger/a", "on": "script.ended", "do": [{ "op": "flag.set", "flag": "aidyn:flag/2" }] }"""));
        Assert.False(Holds(c => c.ReferencesTo(Flag(2)), Trigger));
        Assert.True(Holds(c => c.ReferencesTo(Flag(1)), Stamina));
        Assert.True(Holds(c => c.Plugins.All<FlagRecord>(RecordTypes.Flag), Stamina));
        Assert.False(Holds(c => c.Plugins.All<FlagRecord>(RecordTypes.Flag), Label));
        Assert.False(Holds(c => c.Plugins.All<FlagRecord>(RecordTypes.Flag), m => m.Set(RecordId.Parse("mm:flag/a"), TestJson("""{ "id": "mm:flag/a" }"""))));
        // One asked after before it's there.
        Assert.False(Holds(c => c.Plugins.Contains(RecordId.Parse("mm:flag/b")), m => m.Set(RecordId.Parse("mm:flag/b"), TestJson("""{ "id": "mm:flag/b" }"""))));
        Assert.False(Holds(c => _ = c.Plugins.Ids.Count(), Stamina));
    }

    [Fact]
    public void ItHoldsOverSeveralEditsAtOnce()
    {
        var reads = new CatalogReads(_session.Catalog);
        Assert.Equal("Flames", reads.Note(() => _session.Catalog.Plugins.Get<SpellRecord>(Flames).Name));
        for (var i = 0; i < 4; i++)
            _session.Edit("The flag", Label);
        Assert.True(reads.Hold(_session.Catalog));
        _session.Edit("The spell", Stamina);
        _session.Edit("The flag", Label);
        Assert.False(reads.Hold(_session.Catalog));
    }

    private static System.Text.Json.Nodes.JsonObject TestJson(string json) => System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
}
