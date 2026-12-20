using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>The pages of their own (docs/systems/editor.md#pages-of-their-own): where an entity's and a shop's fields are, what hangs on an entity, and the mod's own name, version and needs.</summary>
public sealed class PageTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private const string Records = """
        [
          { "id": "aidyn:school/0", "name": "Chaos" }, { "id": "aidyn:element/3", "name": "Physical" },
          { "id": "aidyn:stat/0", "name": "Intelligence", "baseCap": 30, "cap": 40, "trainingCost": 1 }, { "id": "aidyn:stat/6", "name": "Level", "baseCap": 40, "cap": 40, "trainingCost": 0 },
          { "id": "aidyn:skill/0", "name": "Alchemist", "description": "Brews potions.", "trainingCost": 1, "baseCap": 10, "cap": 15 }, { "id": "aidyn:skill/5", "name": "Merchant", "trainingCost": 1, "baseCap": 10, "cap": 15 },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "school": "aidyn:school/0", "stamina": 10, "targeting": { "kind": "Enemy", "targets": "One" }, "special": "None" },
          { "id": "aidyn:entity/0x0001", "name": "Ardra", "sheet": { "category": "Generic", "school": "aidyn:school/0", "level": 3, "attributes": { "aidyn:stat/0": 12 }, "skills": { "aidyn:skill/5": 4 }, "weapons": {} } },
          { "id": "aidyn:entity/0x0002", "name": "Cow" }, { "id": "aidyn:entity/0x0003", "name": "Passer-by" },
          { "id": "aidyn:item/0x1300", "name": "Hat", "icon": "aidyn:image/0x0001", "kind": "Helmet" }, { "id": "aidyn:item/0x1301", "name": "Ring", "icon": "aidyn:image/0x0001", "kind": "Ring" },
          { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0001", "stock": [{ "item": "aidyn:item/0x1300", "priceMultiplier": 2 }] },
          { "id": "aidyn:mapset/0", "label": "Overworld" }, { "id": "aidyn:flag/1", "label": "Met Ardra" },
          { "id": "aidyn:trigger/1", "on": "battle.ended", "subject": "aidyn:flag/1", "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }, { "op": "party.heal" }] },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "label": "Ardra", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0001", "text": "Buy?", "links": [1] }, { "index": 1, "kind": "Line", "text": "", "effect": { "op": "shop.open", "keeper": "aidyn:entity/0x0003" } }] },
          { "id": "aidyn:script/0x0002", "number": 2, "mode": "Conversation", "label": "A sign", "nodes": [{ "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0001", "text": "Hm." }] }
        ]
        """;

    private const string Chunk = """
        { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
          { "type": "npc", "index": 1, "position": [1, 0, 1], "radius": 1, "entity": "aidyn:entity/0x0001", "script": "aidyn:script/0x0001" }
        ] }
        """;

    private readonly ModSession _session;

    public PageTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records), ("chunks/0/I08.json", Chunk));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        _temp.Add("isle", null, ("isle.json", """[{ "id": "isle:item/pearl", "name": "Pearl", "icon": "aidyn:image/0x0001", "kind": "Ring" }]"""));
        _temp.AddRaw("isle", """{ "id": "isle", "name": "The Isle", "version": "2.1.0", "dependencies": ["aidyn"] }""");
        _temp.Add("later", null);
        _temp.AddRaw("later", """{ "id": "later", "name": "Later", "version": "1.0.0", "dependencies": ["aidyn", "mm"] }""");
        _session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
    }

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private FormRows Page(string id)
    {
        var rows = new FormRows(new RecordForm(_session, Id(id))) { Layout = id.Contains(":shop/", StringComparison.Ordinal) ? FormLayouts.Shop : FormLayouts.Entity };
        rows.OpenSome();
        return rows;
    }

    private static FieldPath At(FormRows rows, string path) => rows.Build().First(r => r.IsField && r.Field.Path.Text == path).Field.Path;

    private static string Refused(Action action) => Assert.Throws<ModEditException>(action).Message;

    // ---- Where the fields are ----------------------------------------------------------------------------------------------

    /// <summary>Every field a form has is somewhere on the page, once each, whatever the entity has.</summary>
    [Theory]
    [InlineData("aidyn:entity/0x0001")]
    [InlineData("aidyn:entity/0x0002")]
    [InlineData("aidyn:shop/0")]
    public void EveryFieldHasAPlace(string id)
    {
        var rows = Page(id);
        foreach (var section in rows.Build().Where(r => r.Kind == FormRowKind.Section).ToList())
            rows.Open(section, true);
        rows.ShowsAll = true;
        var built = rows.Build();
        Assert.Equal(built.Count, built.Select(r => r.Key).Distinct().Count());
        var there = built.Where(r => r.IsField || r.Kind is FormRowKind.Heading or FormRowKind.TableHead).Select(r => r.Field.Path.Text).ToHashSet();
        var form = rows.Form;
        foreach (var field in form.In(form.Root!).Where(f => f.Type!.Kind != FieldKind.Id))
            Covered(field);

        void Covered(FormField field)
        {
            if (there.Contains(field.Path.Text))
                return;
            // An object without a row has each of its fields somewhere.
            Assert.True(field.Type!.Kind == FieldKind.Object, $"{field.Path} isn't on the page of {id}");
            Assert.All(form.In(field), Covered);
        }
    }

    [Fact]
    public void ASheetHasEverySkillThereIs()
    {
        var rows = Page("aidyn:entity/0x0001");
        var built = rows.Build();
        Assert.Equal(["Who they are", "What they're good at", "What they carry and wear", "How they fight", "How they stand and sound", "Joining and training"], built.Where(r => r.Kind == FormRowKind.Section).Select(r => r.Text).Take(6));
        var alchemist = built.Single(r => r.Field.Path.Text == "sheet.skills.aidyn:skill/0").Field;
        Assert.Equal((false, "Alchemist", "can't", "Brews potions."), (alchemist.IsSet, alchemist.Label, alchemist.Blank, alchemist.Description));
        // The level isn't an attribute, though it's a stat.
        Assert.Equal(["Intelligence"], built.Where(r => r.Field.Path.Parent?.Text == "sheet.attributes").Select(r => r.Field.Label));
        // Typed in, it's learnt; cleared, it can't be.
        rows.Form.Write(alchemist.Path, "3");
        Assert.Equal("3", alchemist.Path.In(rows.Form.Json)?.ToJsonString());
        Assert.Equal(ChangeKind.Added, rows.Form.Mark(alchemist.Path)!.Kind);
        rows.Form.Write(alchemist.Path, "");
        Assert.Null(alchemist.Path.In(rows.Form.Json));
        Assert.Null(_session.ChangeTo(Id("aidyn:entity/0x0001")));
    }

    [Fact]
    public void WithNoSheetMakingOneIsOffered()
    {
        var rows = Page("aidyn:entity/0x0002");
        Assert.DoesNotContain(rows.Build(), r => r.Text == "What they're good at");
        rows.Form.Make(At(rows, "sheet"), link: Id("aidyn:school/0"));
        Assert.Contains(rows.Build(), r => r.Field.Path.Text == "sheet.skills.aidyn:skill/5");
    }

    /// <summary>A field in a section that's folded up is gone to, and what's wrong with it is told of while it is.</summary>
    [Fact]
    public void GoingToAFieldUnfoldsItsSection()
    {
        var rows = Page("aidyn:entity/0x0001");
        Assert.DoesNotContain(rows.Build(), r => r.Field.Path.Text == "trainsAs");
        rows.Form.Set(FieldPath.Root.Field("trainsAs"), "aidyn:entity/0x0999");
        Assert.True(rows.Build().Single(r => r.Text == "Joining and training").HasProblems);
        rows.Reveal(FieldPath.Root.Field("trainsAs"));
        Assert.Contains(rows.Build(), r => r.IsField && r.Field.Path.Text == "trainsAs");
    }

    [Fact]
    public void AStockIsATable()
    {
        var rows = Page("aidyn:shop/0");
        var built = rows.Build();
        Assert.Equal(["Price", "×", "Asks", "Pays"], built.Single(r => r.Kind == FormRowKind.TableHead).Table!.Columns.Select(c => c.Title));
        var hat = built.Single(r => r.Kind == FormRowKind.Compact);
        Assert.NotNull(hat.Table);
        Assert.Equal(["item", "priceMultiplier"], hat.Parts.Select(p => p.Name));
        // The order of another's stock can't be kept, so it isn't offered.
        Assert.False(rows.Form.CanMove(hat.Field.Path));
        var ring = rows.Form.Add(FieldPath.Root.Field("stock"), link: Id("aidyn:item/0x1301"));
        Assert.Equal("1", rows.Form.At(ring.Field("priceMultiplier")) is { } price ? (price.Value ?? price.Default)!.ToJsonString() : null);
    }

    // ---- What hangs on an entity -------------------------------------------------------------------------------------------

    [Fact]
    public void WhatHangsOnSomeone()
    {
        var ties = EntityTies.Of(_session.Catalog, Id("aidyn:entity/0x0001"));
        Assert.Equal(Id("aidyn:shop/0"), ties.Shop);
        Assert.Equal([Id("aidyn:mapobject/0/I08/1")], ties.Places);
        // Whoever the player talks to keeps the shop, whomever the op names.
        Assert.Equal([new Conversation(Id("aidyn:script/0x0001"), true, false), new Conversation(Id("aidyn:script/0x0002"), false, false)], ties.Conversations);
        Assert.Equal(1, ties.Own);
        Assert.True(ties.OpensShop);
        Assert.False(EntityTies.Of(_session.Catalog, Id("aidyn:entity/0x0003")).OpensShop);
    }

    [Fact]
    public void AShopIsMadeForAKeeper()
    {
        Assert.Contains("one shop", Refused(() => EntityTies.MakeShop(_session, Id("aidyn:entity/0x0001"))), StringComparison.Ordinal);
        var shop = EntityTies.MakeShop(_session, Id("aidyn:entity/0x0002"));
        Assert.Equal("mm:shop/cow", shop.ToString());
        Assert.Equal("Give Cow a shop", _session.Mod!.Undoable);
        Assert.Equal(shop, EntityTies.Of(_session.Catalog, Id("aidyn:entity/0x0002")).Shop);
        Assert.True(_session.Check.Report.IsClean, string.Join('\n', _session.Check.Report.All));
        Assert.Equal("Cow's shop", RecordNames.Of(_session.Catalog, shop));
    }

    /// <summary>What the list of records says of a shop and a trigger, for someone who's never seen the JSON.</summary>
    [Fact]
    public void TheListSaysWhoseAShopIsAndWhatATriggerDoes()
    {
        string Line(string id) => _session.Catalog.Find(Id(id))!.Summary;
        Assert.Equal("Ardra's shop, 1 item", Line("aidyn:shop/0"));
        Assert.Equal("A battle is over, about flag 1 (Met Ardra): set flag, heal in full", Line("aidyn:trigger/1"));
        new RecordForm(_session, Id("aidyn:entity/0x0001")).Write(FieldPath.Root.Field("name"), "Ardra the Old");
        Assert.Equal("Ardra the Old's shop, 1 item", Line("aidyn:shop/0"));
    }

    // ---- The mod's own page ------------------------------------------------------------------------------------------------

    [Fact]
    public void TheModsNameAndVersionChangeAndUndo()
    {
        var details = new ModDetails(_session);
        details.SetName("  The Hermit ");
        details.SetVersion("1.1.0");
        Assert.Equal(("The Hermit", "1.1.0"), (_session.Mod!.Manifest.Name, _session.Mod.Manifest.Version));
        Assert.Equal("Change the mod's version", _session.Mod.Undoable);
        Refused(() => details.SetName(" "));
        _session.Undo();
        _session.Undo();
        Assert.Equal(("My Mod", "1.0.0"), (_session.Mod.Manifest.Name, _session.Mod.Manifest.Version));
        // The same again is no step.
        details.SetName("My Mod");
        Assert.Null(_session.Mod.Undoable);
    }

    [Fact]
    public void WhatAModNeedsIsTickedAndUnticked()
    {
        var details = new ModDetails(_session);
        Assert.Equal([("aidyn", true), ("later", false), ("isle", false)], details.Needs().Select(n => (n.Id, n.IsNeeded)));
        Assert.Contains("It needs My Mod", details.Needs()[1].WhyNot, StringComparison.Ordinal);
        Refused(() => details.Need("aidyn", false));
        // Its records aren't there until it's needed, and what's of it says what would put that right.
        var (pearl, form) = (Id("isle:item/pearl"), new RecordForm(_session, Id("aidyn:shop/0")));
        Assert.Equal("isle", ModDetails.Lacking(_session, pearl)?.Id);
        Assert.Null(ModDetails.Lacking(_session, Id("nobody:item/pearl")));
        details.Need("isle", true);
        Assert.Equal("Need The Isle", _session.Mod!.Undoable);
        Assert.Null(ModDetails.Lacking(_session, pearl));
        form.Add(FieldPath.Root.Field("stock"), link: pearl);
        Assert.DoesNotContain(_session.Check.Report.All, Amiss);
        Assert.Equal(1, details.Needs().Single(n => n.Id == "isle").Uses);
        // Without it, what the mod says of it is a problem, and undoing puts that right.
        details.Need("isle", false);
        Assert.Contains(_session.Check.Report.All, Amiss);
        Assert.Equal((false, 1), details.Needs().Where(n => n.Id == "isle").Select(n => (n.IsNeeded, n.Uses)).Single());
        _session.Undo();
        Assert.DoesNotContain(_session.Check.Report.All, Amiss);

        static bool Amiss(PluginProblem problem) => problem.About == Id("aidyn:shop/0");
    }
}
