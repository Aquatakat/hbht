using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary><see cref="PluginSet.Validate"/>: what it refuses, and whom it blames.</summary>
public sealed class ValidationTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Plugin(string id, string[]? dependencies, params (string File, string Json)[] files) => _temp.Add(id, dependencies, files);

    private const string Map = """
        [{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
          { "type": "savePoint", "index": 1, "position": [2, 0, 2], "radius": 1 },
        ] }]
        """;

    private string Base() => Plugin("aidyn", null, ("chunks.json", Map), ("shops.json", """
        { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0201", "stock": [{ "item": "aidyn:item/0x0801", "priceMultiplier": 1.5 }] }
        """));

    [Fact]
    public void ACleanSetHasNoProblemsAndItsRecordsAreReadOnce()
    {
        var set = PluginSet.Load([Base()]);
        var report = set.Validate();
        Assert.True(report.IsClean, report.Describe());
        Assert.Equal("Every record reads.", report.Describe());
        var map = set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08"));
        Assert.Equal(2, map.Objects.Count);
        Assert.Same(map, set.Get<ChunkRecord>(map.Id));
    }

    [Fact]
    public void AFieldTheTypeLacksIsBlamedOnThePluginThatSetIt()
    {
        var set = PluginSet.Load([
            Base(),
            Plugin("mymod", ["aidyn"], ("shop.json", """{ "patch": "aidyn:shop/0", "shopkeper": "aidyn:entity/0x0202" }""")),
        ]);
        var problem = Assert.Single(set.Validate().Problems);
        Assert.Equal("aidyn:shop/0", problem.Record.ToString());
        Assert.Equal("shopkeper", problem.Path);
        Assert.Equal("mymod", problem.Plugin);
        Assert.Contains("'shopkeper'", problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("HBHT.Plugins.Records", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKindNoDiscriminatorNamesIsBlamedOnWhoeverAddedTheElement()
    {
        var set = PluginSet.Load([
            Base(),
            Plugin("mymod", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "chest", "index": 5, "position": [1, 0, 1], "radius": 1 }] }""")),
        ]);
        var problem = Assert.Single(set.Validate().Problems);
        Assert.Equal("objects[5]", problem.Path);
        Assert.Equal("mymod", problem.Plugin);
        Assert.Contains("'chest'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFieldInAKeyedElementIsBlamedByItsKey()
    {
        var set = PluginSet.Load([
            Base(),
            Plugin("one", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "radius": 2 }] }""")),
            Plugin("two", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "radius": "wide" }] }""")),
        ]);
        var problem = Assert.Single(set.Validate().Problems);
        Assert.Equal("objects[1].radius", problem.Path);
        Assert.Equal("two", problem.Plugin);
    }

    [Fact]
    public void MissingFieldsNullsAndDuplicateKeysAreProblemsOfTheDefiner()
    {
        var set = PluginSet.Load([
            Base(),
            Plugin("mymod", ["aidyn"],
                ("map.json", """{ "id": "mymod:chunk/short", "objects": [{ "type": "savePoint", "index": 0, "position": [1, 0, 1] }] }"""),
                ("shop.json", """{ "id": "mymod:shop/twice", "shopkeeper": null, "stock": [{ "item": "aidyn:item/0x0801" }, { "item": "aidyn:item/0x0801" }] }""")),
        ]);
        var problems = set.Validate().Problems;
        Assert.Equal(3, problems.Count);
        Assert.All(problems, p => Assert.Equal("mymod", p.Plugin));
        var map = Assert.Single(problems, p => p.Record.ToString() == "mymod:chunk/short");
        Assert.Equal("objects[0]", map.Path);
        Assert.Contains("'radius'", map.Message, StringComparison.Ordinal);
        Assert.Contains(problems, p => p.Path == "shopkeeper" && p.Message.Contains("null", StringComparison.Ordinal));
        var twice = Assert.Single(problems, p => p.Path == "stock[aidyn:item/0x0801]");
        Assert.Equal("Two elements of stock are keyed aidyn:item/0x0801.", twice.Message);

        var text = set.Validate().Describe(limit: 2);
        Assert.StartsWith("3 records can't be read. Fix or remove the plugin:\nmymod:\n", text, StringComparison.Ordinal);
        Assert.EndsWith("… and 1 more.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnObjectWithoutItsKindIsRefusedWhereverItSits()
    {
        var set = PluginSet.Load([
            Base(),
            Plugin("mymod", ["aidyn"],
                ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 9, "position": [1, 0, 1], "radius": 1 }] }"""),
                ("spell.json", """
                    { "id": "mymod:spell/zap", "name": "Zap", "school": "Star", "symbol": 0, "level": 1, "stamina": 1, "range": 1, "appeal": 1,
                      "effects": [{ "type": "stamina", "amount": { "flat": 1 } }, { "amount": { "flat": 2 } }] }
                    """)),
        ]);
        var problems = set.Validate().Problems.Where(p => p.Message.Contains("lacks its type", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Record.ToString() == "aidyn:chunk/0/I08" && p.Path == "objects[9]" && p.Plugin == "mymod"
            && p.Message.StartsWith("objects[9] lacks its type: one of scene, container, ", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Record.ToString() == "mymod:spell/zap" && p.Path == "effects[1]" && p.Plugin == "mymod");
    }

    [Fact]
    public void RecordsWithoutAClassArentValidated()
    {
        var set = PluginSet.Load([Plugin("aidyn", null, ("scenes.json", """{ "id": "aidyn:scene/0x0A0E", "whatever": 1 }"""))]);
        Assert.True(set.Validate().IsClean);
    }

    [Fact]
    public void ACheckOfWhatTheEventIsAboutRunsOnlyInATriggersIf()
    {
        var set = PluginSet.Load([Base(), Plugin("mymod", ["aidyn"], ("triggers.json", """
            [
              { "id": "mymod:trigger/0", "on": "item.gained",
                "if": [{ "op": "check.subjectKind", "kind": "Potion" }],
                "do": [{ "op": "message.show", "text": "A potion!" }] },
              { "id": "mymod:trigger/1", "on": "item.gained",
                "do": [{ "op": "check.subjectKind", "kind": "Potion" }] }
            ]
            """))]);

        var problem = Assert.Single(set.Validate().Problems);

        Assert.Equal(("mymod:trigger/1", "do[0]"), (problem.Record.ToString(), problem.Path));
        Assert.Contains("check.subjectKind can't run in a trigger's do", problem.Message, StringComparison.Ordinal);
        var shown = set.Get<TriggerRecord>(RecordId.Parse("mymod:trigger/0"));
        Assert.Equal(new ScriptOp.CheckSubjectKind(ItemKind.Potion), Assert.Single(shown.If!));
        Assert.Equal(new ScriptOp.MessageShow("A potion!"), Assert.Single(shown.Do));
    }

    [Fact]
    public void LoadInstalledCheckedRefusesASetWithProblems()
    {
        var baseDir = Path.Combine(_temp.Root, BasePlugin.Folder);
        Directory.CreateDirectory(Path.Combine(baseDir, "records"));
        File.WriteAllText(Path.Combine(baseDir, "plugin.json"),
            $$"""{ "id": "aidyn", "name": "Base", "version": "1.0.0", "import": { "importer": {{BasePlugin.ImporterVersion}}, "rom": "x", "romVersion": "NA 1.0" } }""");
        File.WriteAllText(Path.Combine(baseDir, "records", "chunks.json"), Map);
        Plugin("mymod", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 0, "radious": 3 }] }"""));

        var error = Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalledChecked(_temp.Root));
        Assert.Contains("mymod:\n  aidyn:chunk/0/I08 objects[0].radious:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASkillsChecksReadAndAPartyCheckThatCostsStaminaIsAProblem()
    {
        var set = PluginSet.Load([Plugin("mymod", null, ("skills.json", """
            [
              { "id": "mymod:skill/0", "name": "Smithing", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "checks": {
                  "script": { "who": "Party", "living": true, "perLevel": 10, "stats": { "aidyn:stat/0": 3 }, "plus": 50, "summed": true,
                    "secondRoll": { "from": 3, "below": 2 } },
                  "trap": { "who": "Able", "perLevel": 10, "stats": { "aidyn:stat/0": 4 }, "stamina": { "from": 10, "least": 1 } },
                  "craft": { "who": "Chosen", "perLevel": 6, "stamina": { "from": 5, "paid": "First" } } } },
              { "id": "mymod:skill/1", "name": "Bad", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "checks": { "script": { "who": "Party", "stamina": { "from": 3 } }, "lock": { "summed": true } } },
            ]
            """), ("progression.json", """
            { "id": "mymod:progression/0", "levels": [0, 500], "expAward": 1.5,
              "training": { "firstLevelGold": 200, "goldPerLevel": 40, "trainerExp": 0.8, "spellMaxLevel": 10 }, "steps": [0, 30, 20] }
            """))]);

        var smithing = set.Get<SkillRecord>(RecordId.Parse("mymod:skill/0")).Checks!;
        Assert.Equal(SkillCheckWho.Party, smithing.Script!.Who);
        Assert.Equal(3, smithing.Script.Stats![RecordId.Parse("aidyn:stat/0")]);
        Assert.Equal(new SkillCheckSecondRoll(3, 2), smithing.Script.SecondRoll);
        Assert.Equal(StaminaPaid.First, smithing.Craft!.Stamina!.Paid);
        Assert.Equal(1, smithing.Trap!.Stamina!.Cost(9));
        Assert.Equal(1, smithing.Trap.Stamina.Cost(12));
        Assert.Equal(7, smithing.Trap.Stamina.Cost(3));
        Assert.Equal(
            [("mymod:progression/0", "steps"), ("mymod:skill/1", "checks.lock.summed"), ("mymod:skill/1", "checks.script.stamina")],
            set.Validate().Problems.Select(p => (p.Record.ToString(), p.Path)).OrderBy(p => p.Item1).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void ASkillsActionsReadAndShapesTheCoreCantCarryAreProblems()
    {
        var set = PluginSet.Load([Plugin("mymod", null, ("skills.json", """
            [
              { "id": "mymod:skill/0", "name": "Herbalism", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "actionsTitle": "Herbalist's Tasks",
                "actions": [
                  { "key": "poultice", "name": "Poultice", "in": "Menu, Battle", "target": "OtherAlly", "uses": [{ "item": "aidyn:item/0x0112", "count": 2 }],
                    "offered": { "from": 8, "least": 1 }, "stamina": { "from": 4, "perLevel": 0, "paid": "First" },
                    "check": { "who": "Chosen", "perLevel": 9, "passesAtTotal": true },
                    "effects": [{ "type": "heal", "amount": { "flat": 3, "perLevel": 2 } }, { "type": "restoreStat", "amount": { "flat": 1 }, "stats": ["aidyn:stat/4"] }] },
                  { "key": "tinctures", "name": "Brew Tinctures", "in": "Menu", "craft": "Potion" },
                  { "key": "song", "name": "Song", "in": "Battle", "target": "Self",
                    "effects": [{ "type": "performance", "allies": { "flat": 1.1, "perLevel": 0.02 }, "opponents": { "flat": 0.9 }, "stamina": 2, "staminaPerRound": 1 }] } ] },
              { "id": "mymod:skill/1", "name": "Bad", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "actions": [
                  { "key": "a", "name": "A", "in": "None", "target": "Ally", "effects": [{ "type": "heal", "low": 1, "high": 2 }],
                    "check": { "who": "Best" }, "stamina": { "from": 3 } },
                  { "key": "b", "name": "B", "in": "Battle", "craft": "Armor", "target": "Ally" },
                  { "key": "c", "name": "C", "in": "Battle", "target": "Ally",
                    "effects": [{ "type": "restoreStat", "amount": { "flat": 1 }, "stats": ["aidyn:stat/0", "aidyn:stat/1"] }] },
                  { "key": "d", "name": "D", "in": "Menu", "target": "Self",
                    "effects": [{ "type": "performance", "allies": {}, "opponents": {} }] },
                  { "key": "d", "name": "E", "in": "Menu", "none": "Nothing." } ] },
            ]
            """))]);

        var herbalism = set.Get<SkillRecord>(RecordId.Parse("mymod:skill/0"))!;
        Assert.Equal("Herbalist's Tasks", herbalism.ActionsTitle);
        var poultice = herbalism.Actions![0];
        Assert.Equal((SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.OtherAlly), (poultice.In, poultice.Target));
        Assert.Equal(new Ingredient(RecordId.Parse("aidyn:item/0x0112"), 2), poultice.Uses![0]);
        Assert.True(poultice.Check!.PassesAtTotal);
        Assert.Equal(new Magnitude(3, 2), Assert.IsType<HealEffect>(poultice.Effects![0]).Amount);
        Assert.Equal(CraftManner.Potion, herbalism.Actions[1].Craft);
        var song = Assert.IsType<PerformanceEffect>(herbalism.Actions[2].Effects![0]);
        Assert.Equal((1.1f + 0.02f * 3, 0.9f), (song.Allies.At(3), song.Opponents.At(3)));
        Assert.Equal(
        [
            "actions[a].check.who", "actions[a].in", "actions[a].stamina.paid", "actions[b].craft", "actions[b].in", "actions[c].in",
            "actions[d]", "actions[d].effects", "actions[d].effects", "actions[d].none", "actions[d].target",
        ],
            set.Validate().Problems.Where(p => p.Record.ToString() == "mymod:skill/1").Select(p => p.Path).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(set.Validate().Problems, p => p.Record.ToString() == "mymod:skill/0");
    }
}
