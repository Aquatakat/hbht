using System.Reflection;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// The form's model (docs/systems/editor.md#the-form) over a small base: what's typed and what's refused, what a gesture writes, which rows a form has, and what things are called. In Rom.Tests,
/// <c>FormImportTests</c> takes it over every record of the game, and <c>FormSampleTests</c> makes the sample mod by it.
/// </summary>
public sealed class FormTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "Met Keelin" }, { "id": "aidyn:flag/2", "label": "Saw a spirit", "journal": "aidyn:journal/0" },
          { "id": "aidyn:journal/0", "text": "I saw a strange spirit in the forest." },
          { "id": "aidyn:school/0", "name": "None" }, { "id": "aidyn:element/5", "name": "Fire" }, { "id": "aidyn:element/6", "name": "Ice" },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "school": "aidyn:school/0", "stamina": 10, "targeting": { "kind": "Enemy", "targets": "One" }, "special": "None",
            "effects": [{ "type": "damage", "diceCount": { "flat": 2 }, "elements": ["aidyn:element/5"] }, { "type": "charm" }] },
          { "id": "aidyn:entity/0x0001", "name": "Ardra" }, { "id": "aidyn:entity/0x0002", "name": "Old Maren" }, { "id": "aidyn:item/0x1300", "name": "Hat", "icon": "aidyn:image/0x0001", "kind": "Helmet" },
          { "id": "aidyn:item/0x1301", "name": "Ring", "icon": "aidyn:image/0x0001", "kind": "Ring" },
          { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0001", "stock": [{ "item": "aidyn:item/0x1300", "priceMultiplier": 1 }] },
          { "id": "aidyn:mapset/0", "label": "Overworld", "spawns": [{ "portal": 1, "position": [4, 4] }] },
          { "id": "aidyn:skill/9", "name": "Troubadour", "actions": [{ "key": "perform", "name": "Perform", "places": "Battle" }] },
          { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation", "label": "Keelin", "nodes": [
            { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x0001", "text": "Hello.", "effect": { "op": "flag.set", "flag": "aidyn:flag/1" }, "links": [1] }, { "index": 1, "kind": "Line", "text": "Bye." }] }
        ]
        """;

    private const string Chunk = """
        { "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 }
        ] }
        """;

    private readonly ModSession _session;

    public FormTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records), ("chunks/0/I08.json", Chunk));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        _session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
    }

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private RecordForm Form(string id) => new(_session, Id(id));

    private static FieldPath Path(RecordForm form, string path) => FieldPath.Find(path, form.Json!, form.Type.Type);

    private static string? At(RecordForm form, string path) => Path(form, path).In(form.Json)?.ToJsonString(new() { WriteIndented = false });

    private static string Refused(Action action) => Assert.Throws<ModEditException>(action).Message;

    private string Undoable => _session.Mod!.Undoable!;

    // ---- What the records say --------------------------------------------------------------------------------------------

    /// <summary>Every property that holds ops says where they run, and no other does; every op and effect has words, which ask for fields it has.</summary>
    [Fact]
    public void EveryOpHasAPlaceAndWords()
    {
        foreach (var type in typeof(ScriptOp).Assembly.GetTypes().Where(t => t.Namespace == typeof(ScriptOp).Namespace && t is { IsGenericType: false, IsEnum: false, IsInterface: false }))
        {
            foreach (var member in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(p => p.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() is null))
            {
                var holds = member.PropertyType == typeof(ScriptOp) || RecordSchema.ElementType(member.PropertyType) == typeof(ScriptOp);
                Assert.True(holds == member.IsDefined(typeof(OpPlaceAttribute)), $"{type.Name}.{member.Name}");
                if (member.GetCustomAttribute<OneOfAttribute>() is { } of)
                    Assert.NotEmpty(Vocabulary.Of(of.Words));
            }
        }
        foreach (var type in new[] { typeof(ScriptOp), typeof(Effect) })
        {
            var kinds = RecordSchema.DerivedTypes(type);
            Assert.Equal(kinds.Select(k => k.Discriminator).Order(StringComparer.Ordinal), OpWords.Worded(type).Order(StringComparer.Ordinal));
            Assert.Equal(kinds.Count, kinds.Select(k => FieldWords.KindName(type, k.Discriminator)).Distinct().Count());
            foreach (var (kind, field) in OpWords.FieldsOf(type))
                Assert.True(RecordSchema.Find(kinds.First(k => k.Discriminator == kind).Type, field) is not null, $"{kind} has no {field}");
        }
        // Each op can go somewhere.
        Assert.Equal(RecordSchema.DerivedTypes(typeof(ScriptOp)).Count, Enum.GetValues<OpUse>().SelectMany(u => OpWords.Allowed(u)).Distinct().Count());
    }

    [Fact]
    public void AnOpGoesWhereItRuns()
    {
        Assert.Contains("camera.cutTo", OpWords.Allowed(OpUse.Setup));
        Assert.DoesNotContain("camera.cutTo", OpWords.Allowed(OpUse.Trigger));
        Assert.Contains("cinematic.play", OpWords.Allowed(OpUse.Trigger, "script.ended"));
        Assert.DoesNotContain("cinematic.play", OpWords.Allowed(OpUse.Trigger, "combatant.died"));
        Assert.Contains("battle.damage", OpWords.Allowed(OpUse.Trigger, "blow.landing"));
        Assert.DoesNotContain("battle.damage", OpWords.Allowed(OpUse.Trigger, "script.ended"));
    }

    [Theory]
    [InlineData("stopReach", "Stop reach")]
    [InlineData("id", "ID")]
    [InlineData("aiSpread", "AI spread")]
    public void AFieldIsCalledByItsMeaning(string name, string label) => Assert.Equal(label, FieldWords.Label(name));

    [Fact]
    public void ADescriptionIsForWhoeverMakesAMod()
    {
        Assert.Equal("1 if the entity is in the party.", FieldWords.Plain("1 if the entity is in the party (23)."));
        Assert.Equal("How it came, and when.", FieldWords.Plain("How it came (20, the script's byte at 0x1C6, which Setup.Scripted copies to 0x800D947E), and when (docs/systems/a.md#b)."));
        Assert.Equal("Up to 12 (or fewer).", FieldWords.Plain("Up to 12 (or fewer)."));
    }

    /// <summary>Someone's way to face, which none of the game's have: in the form once it's asked for, typed, and cleared.</summary>
    [Theory]
    [InlineData("npc")]
    [InlineData("encounter")]
    public void AWayToFaceIsSetAndCleared(string kind)
    {
        const string There = "aidyn:mapobject/0/I08/mm:her";
        _session.Edit("Put her in", mod => mod.Change(Id("aidyn:chunk/0/I08"), json => json["objects"]!.AsArray().Add(JsonNode.Parse($$"""
            { "type": "{{kind}}", "index": "mm:her", "position": [2, 0, 2], "radius": 4, "entity": "aidyn:entity/0x0001", "flags": "Walks", {{(kind == "npc" ? "\"script\": \"aidyn:script/0x0001\"" : "\"enemies\": [], \"minSize\": 0, \"maxSize\": 0")}} }
            """))));
        var form = Form(There);
        var field = Path(form, "objects[mm:her].facing");
        Assert.Equal("Facing", FieldWords.Label(field.Name));
        Assert.Null(((PartyObject)ChunkRecord.Find(_session.Plugins, Id(There))!).Facing);
        form.Write(field, "[1, 0, 0]");
        Assert.Equal(System.Numerics.Vector3.UnitX, ((PartyObject)ChunkRecord.Find(_session.Plugins, Id(There))!).Facing);
        form.Set(field, null);
        Assert.Null(((PartyObject)ChunkRecord.Find(_session.Plugins, Id(There))!).Facing);
        Assert.Null(At(form, "objects[mm:her].facing"));
    }

    // ---- Typing ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("stamina", "12", "12")]
    [InlineData("stamina", " 7 ", "7")]
    [InlineData("name", "Dragon “Flames”", "\"Dragon \\u0022Flames\\u0022\"")]
    [InlineData("name", "Café", "\"Caf\\u00E9\"")]
    [InlineData("effects[0].diceCount.perLevel", "0.50", "0.50")]
    [InlineData("school", "aidyn:school/0", "\"aidyn:school/0\"")]
    [InlineData("targeting.kind", "area", "\"Area\"")]
    public void WhatsTypedIsTheFieldsValue(string path, string text, string json)
    {
        var form = Form("aidyn:spell/0x0303");
        form.Write(Path(form, path), text);
        Assert.Equal(json, At(form, path));
    }

    [Theory]
    [InlineData("stamina", "abc", "A whole number goes here, such as 12.")]
    [InlineData("stamina", "1.5", "A whole number goes here, such as 12.")]
    [InlineData("stamina", "99999999999", "It's from -2147483648 to 2147483647.")]
    [InlineData("effects[0].diceCount.perLevel", "lots", "A number goes here, such as 1.5.")]
    [InlineData("targeting.kind", "Friend", "It's one of Field, Party, Enemy, Area, All.")]
    [InlineData("school", "aidyn:flag/1", "aidyn:flag/1 is a flag, and this is for a school.")]
    public void WhatCantBeIsRefusedInWords(string path, string text, string why)
    {
        var form = Form("aidyn:spell/0x0303");
        Assert.Equal(why, Refused(() => form.Write(Path(form, path), text)));
        Assert.Empty(_session.Touched);
    }

    [Fact]
    public void AColourIsTypedAnyWay()
    {
        var type = FieldType.Of(RecordSchema.Find(typeof(SkyBody), "color")!);
        Assert.Equal("[255,128,0,255]", FieldText.Read("#FF8000", type)!.ToJsonString());
        Assert.Equal("[1,2,3,4]", FieldText.Read("1, 2, 3, 4", type)!.ToJsonString());
        Assert.Equal("[1,2,3,255]", FieldText.Read("1 2 3", type)!.ToJsonString());
        Assert.StartsWith("A colour goes here", Refused(() => FieldText.Read("1, 2, 300", type)), StringComparison.Ordinal);
    }

    /// <summary>An emptied box clears the field, and what a record leaves out is left out, so a mod says nothing for a tick put on and taken off.</summary>
    [Fact]
    public void ClearingAndPuttingBackLeaveNothing()
    {
        var form = Form("aidyn:spell/0x0303");
        form.Write(Path(form, "stamina"), "");
        Assert.Null(At(form, "stamina"));
        Assert.Equal("Clear Stamina of Flames", Undoable);
        Assert.Equal((ChangeKind.Removed, "10"), (form.Mark(Path(form, "stamina"))!.Kind, form.Mark(Path(form, "stamina"))!.Beneath!.ToJsonString()));
        form.SetBack(Path(form, "stamina"));
        form.Set(Path(form, "targeting.blast"), true);
        Assert.Equal("Set Targeting, blast of Flames", Undoable);
        Assert.True(form.Mark(Path(form, "targeting"))!.IsWithin);
        form.Set(Path(form, "targeting.blast"), false);
        Assert.Empty(_session.Touched);
    }

    /// <summary>A comma that may be a decimal's is refused, rather than read as another number, and one that can't be isn't.</summary>
    [Theory]
    [InlineData("1,5; 2,5")]
    [InlineData("1,5 2,5")]
    [InlineData("1,5, 2,5")]
    public void ADecimalCommaIsRefused(string text)
    {
        foreach (var type in new[] { FieldType.Of(RecordSchema.Find(typeof(SpawnPoint), "position")!), FieldType.Of(RecordSchema.Find(typeof(EnemyCounts), "trim")!) })
            Assert.StartsWith("A decimal has a point", Refused(() => FieldText.Read(text, type)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1, 5", "[1,5]")]
    [InlineData("1 5", "[1,5]")]
    [InlineData("1.5,2", "[1.5,2]")]
    [InlineData("1,-5", "[1,-5]")]
    [InlineData("[1,5]", "[1,5]")]
    [InlineData("1,5,2", "[1,5,2]")]
    [InlineData("17,-20,77", "[17,-20,77]")]
    [InlineData("17,-20.7,77", "[17,-20.7,77]")]
    public void ACommaBetweenNumbersIsRead(string text, string json)
    {
        Assert.Equal(json, FieldText.Read(text, FieldType.Of(RecordSchema.Find(typeof(EnemyCounts), "trim")!))!.ToJsonString());
        if (json.Count(c => c == ',') == 1)
            Assert.Equal(json, FieldText.Read(text, FieldType.Of(RecordSchema.Find(typeof(SpawnPoint), "position")!))!.ToJsonString());
    }

    /// <summary>A comma alone is a decimal's in a list of any length, and between the two where there have to be two.</summary>
    [Theory]
    [InlineData("1,5", "[1,5]")]
    [InlineData("-100,200", "[-100,200]")]
    public void ALoneCommaIsBetweenTwoNumbersWhereThereAreTwo(string text, string json)
    {
        Assert.StartsWith("A decimal has a point", Refused(() => FieldText.Read(text, FieldType.Of(RecordSchema.Find(typeof(EnemyCounts), "trim")!))), StringComparison.Ordinal);
        Assert.Equal(json, FieldText.Read(text, FieldType.Of(RecordSchema.Find(typeof(SpawnPoint), "position")!))!.ToJsonString());
    }

    /// <summary>What was only made to hold a field goes with it, and what was there, or was made for itself, stays.</summary>
    [Fact]
    public void WhatWasMadeToHoldAFieldGoesWithIt()
    {
        var form = Form("aidyn:spell/0x0303");
        var evening = FieldPath.Root.Field("byPartOfDay").Field("evening");
        form.Write(evening, "2");
        form.Write(evening, "");
        Assert.False(form.Json!.ContainsKey("byPartOfDay"));
        Assert.Empty(_session.Touched);

        form.Make(evening.Parent!);
        form.Write(evening, "2");
        form.Write(evening, "");
        Assert.True(form.Json!.ContainsKey("byPartOfDay"));
    }

    // ---- Lists -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AnElementIsAddedCopiedMovedAndTakenOut()
    {
        var form = Form("aidyn:spell/0x0303");
        var effects = Path(form, "effects");
        Assert.Equal("effects[2]", form.Add(effects, "stamina").Text);
        Assert.Equal("""{"type":"stamina","amount":{}}""", At(form, "effects[2]"));
        Assert.Equal("effects[1]", form.Duplicate(effects.Item(0)).Text);
        Assert.Equal(At(form, "effects[0]"), At(form, "effects[1]"));
        Assert.Null(form.CostOfMoving(effects.Item(3)));
        Assert.Contains("whole", form.CostOfMoving(effects.Item(2)), StringComparison.Ordinal);
        Assert.Equal("effects[2]", form.Move(effects.Item(3), -1).Text);
        Assert.Equal("""{"type":"stamina","amount":{}}""", At(form, "effects[2]"));
        form.Remove(effects.Item(2));
        form.Remove(effects.Item(1));
        Assert.Empty(_session.Touched);
    }

    /// <summary>A kind is changed with what both kinds have kept, and one that names something asks for it first.</summary>
    [Fact]
    public void AnOpBecomesAnother()
    {
        var form = Form("aidyn:script/0x0001");
        var effect = Path(form, "nodes[0].effect");
        Assert.Equal("Set flag: Met Keelin", form.Words.Of(form.At(effect)!.Value, form.At(effect)!.Type!));
        form.SetKind(effect, "flag.clear");
        Assert.Equal("""{"op":"flag.clear","flag":"aidyn:flag/1"}""", At(form, "nodes[0].effect"));
        Assert.Equal("flag", FormEdits.AsksFirst(form.At(effect)!.Type!, "flag.set")!.Name);
        Assert.Equal("item", FormEdits.AsksFirst(form.At(effect)!.Type!, "party.addItem")!.Name);
        form.SetKind(effect, "party.addItem", Id("aidyn:item/0x1301"));
        Assert.Equal("""{"op":"party.addItem","item":"aidyn:item/0x1301"}""", At(form, "nodes[0].effect"));
        Assert.Equal(["flag.set", "flag.clear"], form.KindsFor(form.At(effect)!.Type!).Select(k => k.Value).Where(k => k.StartsWith("flag.", StringComparison.Ordinal)));
    }

    /// <summary>A new element of another's keyed list is named in the mod's namespace, for what it names where that's the mod's; the mod's own record numbers its own.</summary>
    [Fact]
    public void ANewElementHasAName()
    {
        var chunk = Form("aidyn:chunk/0/I08");
        _session.Create(Id("mm:entity/maren"), name: "Maren");
        _session.Create(Id("mm:script/talk"), name: "Talk");
        var objects = Path(chunk, "objects");
        Assert.Equal("objects[mm:maren]", chunk.Add(objects, "encounter", Id("mm:entity/maren")).Text);
        Assert.Equal("objects[mm:maren2]", chunk.Add(objects, "encounter", Id("mm:entity/maren")).Text);
        Assert.Equal("objects[mm:savePoint]", chunk.Add(objects, "savePoint").Text);
        Assert.Equal("objects[mm:savePoint2]", chunk.Duplicate(Path(chunk, "objects[mm:savePoint]")).Text);
        Assert.StartsWith("""{"type":"savePoint","index":"mm:savePoint","position":[0,0,0]""", At(chunk, "objects[mm:savePoint]"), StringComparison.Ordinal);

        var script = Form("mm:script/talk");
        // A new script has its first line already.
        Assert.Equal("nodes[1]", script.Add(FieldPath.Root.Field("nodes")).Text);
        Assert.Equal("nodes[2]", script.Add(FieldPath.Root.Field("nodes")).Text);
        Assert.Equal("nodes[mm:node]", Form("aidyn:script/0x0001").Add(FieldPath.Root.Field("nodes")).Text);

        var shop = Form("aidyn:shop/0");
        shop.Add(Path(shop, "stock"), link: Id("aidyn:item/0x1301"));
        Assert.Equal("""{"item":"aidyn:item/0x1301"}""", At(shop, "stock[aidyn:item/0x1301]"));
        Assert.Contains("already", Refused(() => shop.Add(Path(shop, "stock"), link: Id("aidyn:item/0x1300"))), StringComparison.Ordinal);
    }

    /// <summary>An action the mod gives another's skill is in the mod's namespace, so that two mods' are two; one that's found by number alone is numbered. Either can be renamed, and the skill's own can't.</summary>
    [Fact]
    public void WhatTheModAddsIsItsToRename()
    {
        var skill = Form("aidyn:skill/9");
        var actions = Path(skill, "actions");
        var perform = Path(skill, "actions[perform]");
        Assert.Equal("actions[mm:perform]", skill.Duplicate(perform).Text);
        var added = skill.Add(actions);
        Assert.Equal("actions[mm:skill_action]", added.Text);
        Assert.True(skill.CanRename(added));
        Assert.False(skill.CanRename(perform));
        Assert.Contains("isn't the mod's own", Refused(() => skill.Rename(perform, "sing")), StringComparison.Ordinal);
        Assert.Equal("actions[mm:juggle]", skill.Rename(added, "Juggle").Text);
        Assert.Equal("\"mm:juggle\"", At(skill, "actions[mm:juggle].key"));
        Assert.Contains("needs a name", Refused(() => skill.Rename(Path(skill, "actions[mm:juggle]"), " ")), StringComparison.Ordinal);
        Assert.Contains("in the mod's namespace", Refused(() => skill.Rename(Path(skill, "actions[mm:juggle]"), "other:juggle")), StringComparison.Ordinal);

        var set = Form("aidyn:mapset/0");
        var spawn = set.Add(Path(set, "spawns"));
        Assert.Equal("spawns[2]", spawn.Text);
        Assert.True(set.CanRename(spawn));
        Assert.False(set.CanRename(Path(set, "spawns[1]")));
        Assert.Contains("already", Refused(() => set.Rename(spawn, "1")), StringComparison.Ordinal);
        Assert.Equal("spawns[7]", set.Rename(spawn, "07").Text);

        var shop = Form("aidyn:shop/0");
        Assert.False(shop.CanRename(shop.Add(Path(shop, "stock"), link: Id("aidyn:item/0x1301"))));
        // Nor is what's taken offered for another's place, though its own is.
        var item = Path(shop, "stock[aidyn:item/0x1301].item");
        Assert.True(shop.IsTaken(item, Id("aidyn:item/0x1300")));
        Assert.False(shop.IsTaken(item, Id("aidyn:item/0x1301")));
        Assert.False(shop.IsTaken(Path(shop, "shopkeeper"), Id("aidyn:item/0x1300")));
    }

    /// <summary>What a new tripwire lacks is in what it does.</summary>
    [Fact]
    public void ALinkThatsLackingIsFoundInsideWhatsMade()
    {
        var chunk = Form("aidyn:chunk/0/I08");
        var tripwire = chunk.Add(Path(chunk, "objects"), "tripwire");
        if (At(chunk, $"{tripwire}.does") is null)
            chunk.Make(tripwire.Field("does"), "setFlag");
        var lacks = chunk.LacksLink(tripwire);
        Assert.Equal($"{tripwire}.does.flag", lacks?.Path.Text);
        chunk.Link(lacks!.Path, Id("aidyn:flag/1"));
        Assert.Null(chunk.LacksLink(tripwire));
    }

    [Theory]
    [InlineData("nodes.")]
    [InlineData(".")]
    [InlineData("label.")]
    public void APathThatEndsWithADotIsRefused(string text) =>
        Assert.Contains("ends with a dot", Refused(() => TypedPath.Read(text, null, Form("aidyn:script/0x0001").Type)), StringComparison.Ordinal);

    /// <summary>An element's name changes with what names it, in its record and in others.</summary>
    [Fact]
    public void AnElementIsRenamedWithWhatNamesIt()
    {
        var chunk = Form("aidyn:chunk/0/I08");
        var objects = Path(chunk, "objects");
        var node = chunk.Add(objects, "wanderNode");
        chunk.Add(node.Field("next"), link: ChunkRecord.ObjectId(chunk.Record, node.Name));
        var post = chunk.Rename(node, "The Post");
        Assert.Equal("objects[mm:the_post]", post.Text);
        Assert.Equal("""["aidyn:mapobject/0/I08/mm:the_post"]""", At(chunk, "objects[mm:the_post].next"));
        Assert.Contains("isn't the mod's own", Refused(() => chunk.Rename(objects.Element("0", RecordSchema.Find(typeof(ChunkRecord), "objects")!.Keyed!), "x")), StringComparison.Ordinal);

        _session.Create(Id("mm:trigger/t"));
        var trigger = Form("mm:trigger/t");
        trigger.Add(FieldPath.Root.Field("do"), "script.start", ChunkRecord.ObjectId(chunk.Record, "mm:the_post"));
        Assert.Equal("objects[mm:other]", chunk.Rename(post, "other").Text);
        Assert.Equal("aidyn:mapobject/0/I08/mm:other", At(trigger, "do[0].scriptObject")?.Trim('"'));

        _session.Create(Id("mm:script/talk"), Id("aidyn:script/0x0001"));
        var script = Form("mm:script/talk");
        script.Rename(Path(script, "nodes[1]"), "7");
        Assert.Equal("[7]", At(script, "nodes[0].links"));
        Assert.Equal("7", At(script, "nodes[7].index"));
    }

    // ---- Links and new records -------------------------------------------------------------------------------------------

    /// <summary>A record made from a link is one step with it, and Undo takes both back.</summary>
    [Fact]
    public void ALinksTargetIsMadeWithIt()
    {
        var form = Form("aidyn:flag/1");
        form.Link(Path(form, "journal"), new LinkPick(Id("mm:journal/met"), "Met"));
        Assert.Equal("\"mm:journal/met\"", At(form, "journal"));
        Assert.True(_session.Plugins.Contains(Id("mm:journal/met")));
        Assert.Equal("Set Journal of Met Keelin", Undoable);
        _session.Undo();
        Assert.Empty(_session.Touched);

        form.Link(Path(form, "journal"), new LinkPick(Id("mm:journal/copy"), "", Id("aidyn:journal/0")));
        Assert.Equal("I saw a strange spirit in the forest.", (string?)_session.Plugins.GetJson(Id("mm:journal/copy"))!["text"]);
        Assert.Contains("already", Refused(() => form.Link(Path(form, "journal"), new LinkPick(Id("mm:journal/copy"), "Again"))), StringComparison.Ordinal);
        Assert.Contains("is a flag", Refused(() => form.Link(Path(form, "journal"), Id("aidyn:flag/2"))), StringComparison.Ordinal);
    }

    /// <summary>A new record has what it can't be without, what it's called, and what it still needs said at its fields.</summary>
    [Fact]
    public void ANewRecordStartsWithWhatItNeeds()
    {
        _session.Create(Id("mm:item/marens_bow"), name: "Maren's Bow");
        Assert.Equal("""{"id":"mm:item/marens_bow","name":"Maren\u0027s Bow","kind":"Misc"}""", _session.Plugins.GetJson(Id("mm:item/marens_bow"))!.ToJsonString());
        var rows = new FormRows(Form("mm:item/marens_bow")).Build();
        Assert.Equal("It needs an image.", Assert.Single(rows, r => r.Kind == FormRowKind.Note).Text);
        Assert.Equal("It needs its \"icon\".", Assert.Single(_session.Check.Report.Problems).Message);
        _session.Create(Id("mm:item/another"), Id("aidyn:item/0x1301"), "Another");
        Assert.Equal(("Another", "Ring"), ((string?)_session.Plugins.GetJson(Id("mm:item/another"))!["name"], (string?)_session.Plugins.GetJson(Id("mm:item/another"))!["kind"]));
    }

    [Fact]
    public void ANameMakesAKeyThatsFree()
    {
        Assert.Equal("marens_bow", RecordNames.KeyFor(_session.Plugins, "mm", "item", "Maren's Bow"));
        _session.Create(Id("mm:item/marens_bow"));
        Assert.Equal("marens_bow_2", RecordNames.KeyFor(_session.Plugins, "mm", "item", "Maren's Bow"));
        Assert.Equal("marens_bow", RecordNames.KeyFor(_session.Plugins, "mm", "flag", "Maren's Bow"));
        Assert.Equal("", RecordNames.KeyFor(_session.Plugins, "mm", "flag", " ?! "));
    }

    /// <summary>A record with no name that's made for another has its ID by it, and what was typed is what it says, or where it has nowhere for words is only not kept.</summary>
    [Fact]
    public void WhatHasNoNameIsKeyedByWhatItsFor()
    {
        const string Typed = "I agreed to help Maren find her father’s bow, so she’s waiting";
        _session.Create(Id("mm:flag/agreed_to_find_marens_bow"), name: "Agreed to find Maren's bow");
        var form = Form("mm:flag/agreed_to_find_marens_bow");
        string Key(string type, string typed, string of) => RecordNames.KeyFor(_session.Catalog, "mm", type, typed, Id(of));
        var key = Key("journal", Typed, "mm:flag/agreed_to_find_marens_bow");
        Assert.Equal("agreed_to_find_marens_bow", key);
        form.Link(Path(form, "journal"), new LinkPick(Id($"mm:journal/{key}"), Typed));
        Assert.Equal("I agreed to help Maren find her father's bow, so she's waiting", (string?)_session.Plugins.GetJson(Id("mm:journal/agreed_to_find_marens_bow"))!["text"]);
        Assert.Equal("agreed_to_find_marens_bow_2", Key("journal", "Another", "mm:flag/agreed_to_find_marens_bow"));
        _session.Undo();
        Assert.False(_session.Plugins.Contains(Id("mm:journal/agreed_to_find_marens_bow")));
        Assert.Null(At(form, "journal"));

        // One of the base game's goes by what it's called, a type with a name by the name, and one with no words needs none typed.
        Assert.Equal("met_keelin", Key("journal", "", "aidyn:flag/1"));
        Assert.Equal("marens_bow", Key("item", "Maren's Bow", "aidyn:flag/1"));
        Assert.Equal("agreed_to_find_marens_bow", Key("actor", "", "mm:flag/agreed_to_find_marens_bow"));
        // Made by itself, from no field, a text's first words are all there is, and they end where a word does.
        Assert.Equal("i_agreed_to_help_maren_find_her", RecordNames.KeyFor(_session.Plugins, "mm", "journal", Typed));
        _session.Create(Id("mm:journal/alone"), name: Typed);
        Assert.StartsWith("I agreed", (string?)_session.Plugins.GetJson(Id("mm:journal/alone"))!["text"], StringComparison.Ordinal);
    }

    /// <summary>Where each type's words go, for every one that can be made. A new type with no name is one to settle here.</summary>
    [Fact]
    public void EveryTypeHasItsWordsSettled()
    {
        var types = RecordTypes.Registry.Where(t => t is { Class: not null, Singleton: false }).Select(t => t.Name).ToList();
        Assert.Equal(["journal"], types.Where(t => RecordNames.WordsOf(t) == "text"));
        Assert.Equal("actor ai backdrop emitters font footsteps recipe shop strings terrain trigger wanderers", string.Join(" ", types.Where(t => RecordNames.WordsOf(t) is null).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void ThePickerFindsTheLikeliestFirst()
    {
        _session.Create(Id("mm:entity/maren"), name: "Maren");
        IReadOnlyList<string> Names(string text, params string[] types) => [.. new LinkSearch(_session.Catalog, types).Find(text, 10, out _).Select(c => c.Name)];
        Assert.Equal(["Maren", "Old Maren"], Names("maren", "entity"));
        Assert.Equal(["Ardra"], Names("0x0001", "entity"));
        Assert.Equal(["I saw a strange spirit in the forest."], Names("strange forest", "journal"));
        Assert.Equal(["Met Keelin", "Saw a spirit"], Names("", "flag"));
        Assert.Empty(Names("nothing like it", "flag", "entity"));
        // Its own chunk's objects come first, and are all there is until something's typed.
        Assert.Equal("Save point 0", Assert.Single(new LinkSearch(_session.Catalog, ["mapobject"], Id("aidyn:chunk/0/I08")).Find("", 10, out _)).Name);
    }

    /// <summary>What a trigger's subject may be, and its ops, go by its event.</summary>
    [Fact]
    public void ATriggerGoesByItsEvent()
    {
        _session.Create(Id("mm:trigger/t"));
        var form = Form("mm:trigger/t");
        form.Write(FieldPath.Root.Field("on"), "item.gained");
        Assert.Equal(["item"], form.TargetsAt(form.At(FieldPath.Root.Field("subject"))!));
        Assert.Contains("is a flag", Refused(() => form.Link(FieldPath.Root.Field("subject"), Id("aidyn:flag/1"))), StringComparison.Ordinal);
        form.Write(FieldPath.Root.Field("on"), "blow.landing");
        Assert.Equal(["entity"], form.TargetsAt(form.At(FieldPath.Root.Field("subject"))!));
        Assert.Contains("battle.damage", form.KindsFor(form.At(FieldPath.Root.Field("do"))!.Type!.Element!).Select(k => k.Value));
    }

    // ---- The rows ----------------------------------------------------------------------------------------------------------

    private static string Shape(IEnumerable<FormRow> rows) => string.Join(' ', rows.Select(r => $"{new string('.', r.Depth)}{(r.Kind is FormRowKind.Value ? "" : r.Kind + ":")}{(r.Kind == FormRowKind.Unset ? string.Join(',', r.Parts.Select(p => p.Name)) : r.Field.Name)}"));

    /// <summary>A section shows what's set and what there must be, its objects and lists after its other fields, with the rest by name at its end; a field that's had a row keeps it.</summary>
    [Fact]
    public void WhatIsntSetIsNamedAtTheEnd()
    {
        var form = Form("aidyn:spell/0x0303");
        var rows = new FormRows(form);
        Assert.Equal("name school stamina special Nest:targeting Nest:effects Unset:wizard,range,reagent,trainingCost,icon,description,order,duration,aspect,resisted,appeal,strike,needsAspect,notResistedBy,filter,presentation,byPartOfDay",
            Shape(rows.Build()));
        form.Set(Path(form, "stamina"), null);
        Assert.Contains(" stamina ", Shape(rows.Build()), StringComparison.Ordinal);
        rows.Reveal(FieldPath.Root.Field("range"));
        Assert.Contains("special range ", Shape(rows.Build()), StringComparison.Ordinal);
        rows.ShowsAll = true;
        Assert.DoesNotContain(rows.Build(), r => r.Kind == FormRowKind.Unset);
        // A section with few fields shows them all, one small enough in a row.
        rows.ShowsAll = false;
        rows.Open(Path(form, "targeting"));
        Assert.Contains("special range Nest:targeting .kind .targets .placed .blast .Compact:radius .reachesAnyDistance Nest:effects ", Shape(rows.Build()), StringComparison.Ordinal);
    }

    [Fact]
    public void ASearchShowsWhatMatchesAndWhatItsIn()
    {
        var rows = new FormRows(Form("aidyn:spell/0x0303")) { Search = "fire" };
        Assert.Equal("Nest:effects .Nest:0 ..Nest:elements ...0", Shape(rows.Build()));
        rows.Search = "reagent";
        Assert.Equal("reagent", Shape(rows.Build()));
        rows.Search = "nothing like it";
        Assert.Empty(rows.Build());
    }

    /// <summary>What's folded out of an element follows it as another goes.</summary>
    [Fact]
    public void WhatsFoldedOutFollowsItsElement()
    {
        var form = Form("aidyn:spell/0x0303");
        var (rows, effects) = (new FormRows(form), Path(form, "effects"));
        rows.Open(effects);
        rows.Open(effects.Item(1));
        form.Remove(effects.Item(0));
        rows.Follow(PathMoves.Out(effects.Item(0)));
        Assert.True(rows.IsOpen(effects.Item(0)));
        Assert.False(rows.IsOpen(effects.Item(1)));
    }

    /// <summary>A path goes where its element does, whatever's done to the list, and one like it elsewhere stays.</summary>
    [Fact]
    public void APathGoesWithItsElement()
    {
        var list = FieldPath.Root.Field("effects");
        string?[] places = ["effects[0].amount", "effects[1].amount", "effects[2].amount", "effects[3]", "effectsToo[1].amount", "effects"];
        Assert.Equal(["effects[0].amount", null, "effects[1].amount", "effects[2]", "effectsToo[1].amount", "effects"], places.Select(p => PathMoves.Out(list.Item(1))(p!)));
        Assert.Equal(["effects[0].amount", "effects[1].amount", "effects[3].amount", "effects[4]", "effectsToo[1].amount", "effects"], places.Select(p => PathMoves.After(list.Item(1))(p!)));
        Assert.Equal(["effects[2].amount", "effects[0].amount", "effects[1].amount", "effects[3]", "effectsToo[1].amount", "effects"], places.Select(p => PathMoves.To(list.Item(0), list.Item(2))(p!)));
        Assert.Equal(["effects[1].amount", "effects[2].amount", "effects[0].amount", "effects[3]", "effectsToo[1].amount", "effects"], places.Select(p => PathMoves.To(list.Item(2), list.Item(0))(p!)));

        var chunk = Form("aidyn:chunk/0/I08");
        var node = chunk.Add(Path(chunk, "objects"), "wanderNode");
        var post = chunk.Rename(node, "post");
        var renamed = PathMoves.Renamed(node, post);
        Assert.Equal("objects[mm:post].position", renamed($"{node}.position"));
        Assert.Equal("objects[mm:wanderNode2].position", renamed("objects[mm:wanderNode2].position"));
        Assert.Equal("objects[mm:post].position", node.Field("position").Following(node, post).Text);
        Assert.Null(PathMoves.Out(post)("objects[mm:post].position"));
    }

    /// <summary>An element the mod takes out of another's keyed list stays in sight, to put back.</summary>
    [Fact]
    public void WhatsTakenOutCanBePutBack()
    {
        var form = Form("aidyn:shop/0");
        var rows = new FormRows(form);
        rows.Open(Path(form, "stock"));
        form.Remove(Path(form, "stock[aidyn:item/0x1300]"));
        form.Add(FieldPath.Root.Field("stock"), link: Id("aidyn:item/0x1301"));
        var gone = Assert.Single(rows.Build(), r => r.Kind == FormRowKind.Gone);
        form.SetBack(gone.Field.Path);
        Assert.Equal(2, ((JsonArray)form.Json!["stock"]!).Count);
        Assert.DoesNotContain(rows.Build(), r => r.Kind == FormRowKind.Gone);
    }

    /// <summary>A field by a problem's path, a key with dots in it or a field that isn't there among them.</summary>
    [Theory]
    [InlineData("nodes[0].effect.flag", 4)]
    [InlineData("nodes[0].speaker", 3)]
    [InlineData("nodes[9].speaker", 1)]
    [InlineData("done", 1)]
    public void APathIsFoundAsFarAsItGoes(string text, int steps)
    {
        var form = Form("aidyn:script/0x0001");
        var path = Path(form, text);
        Assert.Equal(steps, path.Depth);
        Assert.StartsWith(path.Text, text, StringComparison.Ordinal);
    }

    [Fact]
    public void WithNoModItsOnlyToRead()
    {
        var form = new RecordForm(ModSession.Browse(_temp.Root), Id("aidyn:spell/0x0303"));
        Assert.Equal("Open a mod, or make one, to change this.", form.WhyNot);
        Assert.Equal(form.WhyNot, Refused(() => form.Set(Path(form, "stamina"), 3)));
        Assert.All(new FormRows(form) { ShowsAll = false }.Build(), r => Assert.True(r.Field.IsSet));
    }
}
