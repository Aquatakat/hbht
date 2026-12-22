using HBHT.Plugins.Forms;

namespace HBHT.Plugins.Tests;

/// <summary>What scenes, actors and the rest are, told by what has them.</summary>
public sealed class AssetUsesTests : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly PluginCatalog _catalog;
    private readonly AssetUses _uses;

    public AssetUsesTests()
    {
        var aidyn = _temp.Add("aidyn", null, ("all.json", """
            [
              { "id": "aidyn:entity/0x0001", "name": "Goblin Scout", "body": { "actor": "aidyn:actor/0x0010" } },
              { "id": "aidyn:entity/0x0002", "name": "Goblin Poisoner", "body": { "actor": "aidyn:actor/0x0010" } },
              { "id": "aidyn:actor/0x0010", "scene": "aidyn:scene/0x0020", "rootTransform": 0, "initialState": 0, "states": [], "head": { "scene": "aidyn:scene/0x0021", "locator": 3 } },
              { "id": "aidyn:actor/0x0011", "scene": "aidyn:scene/0x0027", "rootTransform": 0, "initialState": 0, "states": [] },
              { "id": "aidyn:item/0x0100", "name": "Long Bow", "kind": "Weapon", "model": "aidyn:scene/0x0022", "weapon": { "missile": { "scene": "aidyn:scene/0x0023" } } },
              { "id": "aidyn:spell/0x0300", "name": "Light", "presentation": { "aura": "aidyn:scene/0x0024" } },
              { "id": "aidyn:containerkind/3", "name": "Barrel" },
              { "id": "aidyn:mapset/0", "label": "Overworld" },
              { "id": "aidyn:mapset/1", "label": "GoblinCamp" },
              { "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "scene": "aidyn:scene/0x0026", "objects": [
                { "type": "container", "index": 0, "kind": "aidyn:containerkind/3", "link": "aidyn:mapobject/0/A01/4" },
                { "type": "scene", "index": 4, "models": [{ "model": "aidyn:scene/0x0025" }], "destroyed": { "model": "aidyn:scene/0x0028" } },
                { "type": "scene", "index": 5, "models": [{ "model": "aidyn:scene/0x0029" }] }] },
              { "id": "aidyn:chunk/1/A02", "mapSet": "aidyn:mapset/1", "row": 1, "column": 2, "objects": [{ "type": "scene", "index": 0, "models": [{ "model": "aidyn:scene/0x0029" }] }] },
              { "id": "aidyn:emitters/0x0024", "emitters": [{ "texture": "aidyn:texture/0x0041" }] }
            ]
            """));
        foreach (var n in Enumerable.Range(0x20, 11))
            TestGlb.Write(aidyn, $"0x{n:X4}", n is 0x20 or 0x25 ? """{ "asset": {}, "images": [{ "name": "borg1 64" }, { "name": "borg1 64" }], "nodes": [] }""" : "{}");
        _catalog = PluginCatalog.Build(PluginSet.Load([aidyn]));
        _uses = AssetUses.Of(_catalog);
    }

    public void Dispose() => _temp.Dispose();

    private string Said(string id) => _uses[RecordId.Parse($"aidyn:{id}")].Line;

    [Theory]
    [InlineData("actor/0x0010", "Goblin Scout and 1 more")]
    [InlineData("scene/0x0020", "Goblin Scout and 1 more")]
    [InlineData("scene/0x0021", "head of Goblin Scout and 1 more")]
    [InlineData("scene/0x0022", "Long Bow")]
    [InlineData("scene/0x0023", "missile of Long Bow")]
    [InlineData("scene/0x0024", "effect of Light")]
    [InlineData("scene/0x0025", "Barrel")]
    [InlineData("scene/0x0028", "Barrel, destroyed")]
    [InlineData("scene/0x0026", "in Overworld A01")]
    [InlineData("scene/0x0029", "in Overworld A01 and 1 more")]
    // What has it may have no name, and nothing may have it.
    [InlineData("scene/0x0027", "actor 0x0011")]
    [InlineData("scene/0x002A", "")]
    // A texture is whatever the scenes whose files have it are, and an emitter's what its scene is.
    [InlineData("texture/0x0040", "Goblin Scout and 2 more")]
    [InlineData("texture/0x0041", "effect of Light")]
    public void WhatAnAssetIsIsWhatHasIt(string id, string line) => Assert.Equal(line, Said(id));

    /// <summary>An image that no record names is what the game's own code draws it as, or nothing's.</summary>
    [Fact]
    public void AnImageTheCodeDrawsIsWhatTheCodeSays()
    {
        Assert.Equal("scroll-up arrow", Said("image/0x38D0"));
        Assert.True(_uses[Id("aidyn:image/0x38D0")].Has("menu arrow"));
        Assert.True(_uses[Id("aidyn:image/0x38D0")].Is("Arrow"));
        Assert.False(_uses[Id("aidyn:image/0x38D0")].Is("row"));
        Assert.Equal("nothing uses it", Said("image/0x0043"));
        Assert.True(_uses[Id("aidyn:image/0x0043")].Has("unused"));
        Assert.False(_uses[Id("aidyn:image/0x0043")].Has("menu"));
    }

    [Fact]
    public void ItsFoundByAnythingThatHasIt()
    {
        Assert.True(_uses[Id("aidyn:scene/0x0020")].Has("poisoner"));
        // Every word, in any order, and what sort of thing it is.
        Assert.True(_uses[Id("aidyn:scene/0x0025")].Has("container barrel"));
        Assert.True(_uses[Id("aidyn:scene/0x0025")].Has("overworld"));
        Assert.True(_uses[Id("aidyn:scene/0x0022")].Has("Item bow"));
        Assert.False(_uses[Id("aidyn:scene/0x0022")].Has("bow barrel"));
        Assert.False(_uses[Id("aidyn:scene/0x0022")].Has(""));
        Assert.False(_uses[Id("aidyn:scene/0x002A")].Has("goblin"));
    }

    /// <summary>The picker and <c>mod find</c> have those that are a goblin before what stands in a goblins' camp.</summary>
    [Fact]
    public void ThePickerHasWhatItIsFirst()
    {
        var found = new LinkSearch(_catalog, ["scene"]).Find("goblin", 10, out _);
        Assert.Equal(["0x0020", "0x0021", "0x0029"], found.Select(c => c.Id.Key));
        Assert.Equal("Goblin Scout", found[0].Use?.What);
        Assert.Equal(["0x0025"], new LinkSearch(_catalog, ["scene"]).Find("barrel", 1, out var all).Select(c => c.Id.Key));
        Assert.Equal(2, all);
    }

    private static RecordId Id(string id) => RecordId.Parse(id);
}
