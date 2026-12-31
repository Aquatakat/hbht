using System.Text.Json;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary><see cref="PluginSet.Validate"/>: what it refuses, and whom it blames.</summary>
public sealed class ValidationTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Map = """
        [{ "id": "aidyn:chunk/0/I08", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
          { "type": "savePoint", "index": 0, "position": [1, 0, 1], "radius": 1 },
          { "type": "savePoint", "index": 1, "position": [2, 0, 2], "radius": 1 },
        ] }]
        """;

    private string Base() => _temp.Add("aidyn", null, ("chunks.json", Map), ("shops.json", """
        { "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0201", "stock": [{ "item": "aidyn:item/0x0801", "priceMultiplier": 1.5 }] }
        """));

    [Fact]
    public void ACleanSetHasNoProblemsAndItsRecordsAreReadOnce()
    {
        var set = PluginSet.Load([Base()]);
        var report = set.ValidateHeld();
        Assert.True(report.IsClean, report.Describe());
        Assert.Equal("Every record reads.", report.Describe());
        var map = set.Get<ChunkRecord>(RecordId.Parse("aidyn:chunk/0/I08"));
        Assert.Equal(2, map.Objects.Count);
        Assert.Same(map, set.Get<ChunkRecord>(map.Id));
    }

    private const string Keepers = """
        [{ "id": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0201", "stock": [{ "item": "aidyn:item/0x0801", "priceMultiplier": 1.5 }] },
         { "id": "aidyn:shop/2", "shopkeeper": "aidyn:entity/0x0202", "stock": [] },
         { "id": "aidyn:shop/10", "shopkeeper": "aidyn:entity/0x0203", "stock": [] }]
        """;

    /// <summary>The mod's ID is spelled before the base's, so its shop would be the first of their spellings.</summary>
    [Theory]
    [InlineData("aaa")]
    [InlineData("mymod")]
    public void AKeepersSecondShopIsRefusedAndTheEarlierPluginsIsTheirs(string mod)
    {
        var set = PluginSet.Load([
            _temp.Add("aidyn", null, ("shops.json", Keepers)),
            _temp.Mod(mod, $$"""{ "id": "{{mod}}:shop/mine", "shopkeeper": "aidyn:entity/0x0202", "stock": [] }"""),
        ]);
        Assert.Equal("aidyn:shop/2", set.ShopOf(RecordId.Parse("aidyn:entity/0x0202"))!.Id.ToString());
        Assert.Null(set.ShopOf(RecordId.Parse("aidyn:entity/0x0999")));
        var problem = Assert.Single(set.ValidateHeld().Problems);
        Assert.Equal(($"{mod}:shop/mine", "shopkeeper", mod, ProblemKind.Rule), (problem.Record.ToString(), problem.Path, problem.Plugin, problem.Kind));
        Assert.Equal("aidyn:entity/0x0202 already runs aidyn:shop/2, and a keeper runs one shop: patch aidyn:shop/2's stock to change what they sell.", problem.Message);
    }

    [Fact]
    public void APatchThatGivesAShopToAKeeperWithOneIsBlamedAndASwapIsFine()
    {
        var given = PluginSet.Load([
            _temp.Add("aidyn", null, ("shops.json", Keepers)),
            _temp.Mod("mymod", """{ "patch": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0203" }"""),
        ]);
        Assert.Equal("aidyn:shop/10", given.ShopOf(RecordId.Parse("aidyn:entity/0x0203"))!.Id.ToString());
        var problem = Assert.Single(given.ValidateHeld().Problems);
        Assert.Equal(("aidyn:shop/0", "mymod"), (problem.Record.ToString(), problem.Plugin));

        var swapped = PluginSet.Load([
            _temp.Add("aidyn", null, ("shops.json", Keepers)),
            _temp.Mod("swap", """
                [{ "patch": "aidyn:shop/0", "shopkeeper": "aidyn:entity/0x0203" }, { "patch": "aidyn:shop/10", "shopkeeper": "aidyn:entity/0x0201" }]
                """),
        ]);
        Assert.True(swapped.ValidateHeld().IsClean, swapped.ValidateHeld().Describe());
        Assert.Equal("aidyn:shop/10", swapped.ShopOf(RecordId.Parse("aidyn:entity/0x0201"))!.Id.ToString());
    }

    /// <summary>An edited ROM's second shop for a keeper isn't a mod's mistake: the first by number opens, as in 1.0.</summary>
    [Fact]
    public void TheBasesOwnSecondShopIsNoProblemAndTheFirstByNumberOpens()
    {
        var set = _temp.Aidyn(("shops.json", Keepers.Replace("0x0203", "0x0202", StringComparison.Ordinal)));
        Assert.Equal("aidyn:shop/2", set.ShopOf(RecordId.Parse("aidyn:entity/0x0202"))!.Id.ToString());
        Assert.True(set.ValidateHeld().IsClean);
    }

    [Theory]
    [InlineData(2302, "the part of the day", "check.world with value PartOfDay")]
    [InlineData(2319, "the rain", "check.world with value Precipitation")]
    [InlineData(2324, "the terrain", "check.terrain with the terrain")]
    [InlineData(2360, "the party's best Loremaster", "check.bestSkill with skill aidyn:skill/3")]
    public void AFlagThatHeldOneOfTheEnginesNumbersIsRefusedWithWhatToUse(int flag, string number, string use)
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Mod("mymod", $$"""{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 0, "visible": { "flag": "aidyn:flag/{{flag}}" } }] }"""),
        ]);
        var problem = Assert.Single(set.Validate().Problems, p => p.Plugin == "mymod");
        Assert.Equal(ProblemKind.Dangling, problem.Kind);
        Assert.Contains($"1.0 keeps {number} in it", problem.Message, StringComparison.Ordinal);
        Assert.Contains($"Use {use}, in a condition or a flag's Check formula.", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFieldTheTypeLacksIsBlamedOnThePluginThatSetIt()
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Add("mymod", ["aidyn"], ("shop.json", """{ "patch": "aidyn:shop/0", "shopkeper": "aidyn:entity/0x0202" }""")),
        ]);
        var problem = Assert.Single(set.ValidateHeld().Problems);
        Assert.Equal("aidyn:shop/0", problem.Record.ToString());
        Assert.Equal("shopkeper", problem.Path);
        Assert.Equal("mymod", problem.Plugin);
        Assert.Contains("\"shopkeper\"", problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("HBHT.Plugins.Records", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKindNoDiscriminatorNamesIsBlamedOnWhoeverAddedTheElement()
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Add("mymod", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "type": "chest", "index": "mymod:chest", "position": [1, 0, 1], "radius": 1 }] }""")),
        ]);
        var problem = Assert.Single(set.ValidateHeld().Problems);
        Assert.Equal("objects[mymod:chest]", problem.Path);
        Assert.Equal("mymod", problem.Plugin);
        Assert.Contains("'chest'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFieldInAKeyedElementIsBlamedByItsKey()
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Add("one", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "radius": 2 }] }""")),
            _temp.Add("two", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 1, "radius": "wide" }] }""")),
        ]);
        var problem = Assert.Single(set.ValidateHeld().Problems);
        Assert.Equal("objects[1].radius", problem.Path);
        Assert.Equal("two", problem.Plugin);
    }

    [Fact]
    public void MissingFieldsNullsAndDuplicateKeysAreProblemsOfTheDefiner()
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Add("mymod", ["aidyn"],
                ("map.json", """{ "id": "mymod:chunk/short", "objects": [{ "type": "savePoint", "index": 0, "radius": 2 }] }"""),
                ("shop.json", """{ "id": "mymod:shop/twice", "shopkeeper": null, "stock": [{ "item": "aidyn:item/0x0801" }, { "item": "aidyn:item/0x0801" }] }""")),
        ]);
        var problems = set.ValidateHeld().Problems;
        Assert.Equal(3, problems.Count);
        Assert.All(problems, p => Assert.Equal("mymod", p.Plugin));
        var map = Assert.Single(problems, p => p.Record.ToString() == "mymod:chunk/short");
        Assert.Equal("objects[0]", map.Path);
        Assert.Contains("\"position\"", map.Message, StringComparison.Ordinal);
        Assert.Contains(problems, p => p.Path == "shopkeeper" && p.Message.Contains("null", StringComparison.Ordinal));
        var twice = Assert.Single(problems, p => p.Path == "stock[aidyn:item/0x0801]");
        Assert.Equal("Two elements of stock are keyed aidyn:item/0x0801.", twice.Message);

        var text = set.ValidateHeld().Describe(limit: 2);
        Assert.StartsWith("3 problems in the plugins. Fix or remove the plugin:\nmymod:\n", text, StringComparison.Ordinal);
        Assert.EndsWith("… and 1 more.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnObjectWithoutItsKindIsRefusedWhereverItSits()
    {
        var set = PluginSet.Load([
            Base(),
            _temp.Add("mymod", ["aidyn"],
                ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": "mymod:thing", "position": [1, 0, 1], "radius": 1 }] }"""),
                ("spell.json", """
                    { "id": "mymod:spell/zap", "name": "Zap", "school": "Star", "symbol": 0, "level": 1, "stamina": 1, "range": 1, "appeal": 1,
                      "effects": [{ "type": "stamina", "amount": { "flat": 1 } }, { "amount": { "flat": 2 } }] }
                    """)),
        ]);
        var problems = set.ValidateHeld().Problems.Where(p => p.Message.Contains("lacks its type", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Record.ToString() == "aidyn:chunk/0/I08" && p.Path == "objects[mymod:thing]" && p.Plugin == "mymod"
            && p.Message.StartsWith("objects[mymod:thing] lacks its type: one of scene, container, ", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Record.ToString() == "mymod:spell/zap" && p.Path == "effects[1]" && p.Plugin == "mymod");
    }

    [Fact]
    public void RecordsWithoutAClassArentValidated()
    {
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("scenes.json", """{ "id": "aidyn:scene/0x0A0E", "whatever": 1 }"""))]);
        Assert.True(set.ValidateHeld().IsClean);
    }

    [Fact]
    public void ACheckOfWhatTheEventIsAboutRunsOnlyInATriggersIf()
    {
        var set = PluginSet.Load([Base(), _temp.Add("mymod", ["aidyn"], ("triggers.json", """
            [
              { "id": "mymod:trigger/0", "on": "item.gained",
                "if": [{ "op": "check.subjectKind", "kind": "Potion" }],
                "do": [{ "op": "message.show", "text": "A potion!" }] },
              { "id": "mymod:trigger/1", "on": "item.gained",
                "do": [{ "op": "check.subjectKind", "kind": "Potion" }] }
            ]
            """))]);

        var problem = Assert.Single(set.ValidateHeld().Problems);

        Assert.Equal(("mymod:trigger/1", "do[0]"), (problem.Record.ToString(), problem.Path));
        Assert.Contains("check.subjectKind can't run in a trigger's do", problem.Message, StringComparison.Ordinal);
        var shown = set.Get<TriggerRecord>(RecordId.Parse("mymod:trigger/0"));
        Assert.Equal(new ScriptOp.CheckSubjectKind(ItemKind.Potion), Assert.Single(shown.If!));
        Assert.Equal(new ScriptOp.MessageShow("A potion!"), Assert.Single(shown.Do));
    }

    [Fact]
    public void AnOpThatWouldChangeTheBattleIsAProblemOfTheModOnAnEventInsideOne()
    {
        var set = PluginSet.Load([Base(), _temp.Add("mymod", ["aidyn"], ("triggers.json", """
            [
              { "id": "mymod:trigger/0", "on": "combatant.died", "subject": "aidyn:entity/0x026E",
                "if": [{ "op": "check.subjectSide", "side": "Enemies" }, { "op": "check.round", "between": { "min": 1, "max": 3 } }],
                "do": [{ "op": "flag.set", "flag": "aidyn:flag/1" }, { "op": "message.show", "text": "A rat!" }] },
              { "id": "mymod:trigger/1", "on": "battle.won",
                "do": [{ "op": "party.heal", "member": "aidyn:entity/0x0099" }, { "op": "party.addGold", "amount": 5 }] },
              { "id": "mymod:trigger/2", "on": "battle.ended",
                "do": [{ "op": "party.heal", "member": "aidyn:entity/0x0099" }] }
            ]
            """))]);

        var problem = Assert.Single(set.ValidateHeld().Problems);

        Assert.Equal(("mymod:trigger/1", "do[0]", "mymod"), (problem.Record.ToString(), problem.Path, problem.Plugin));
        Assert.Contains("party.heal can't run on battle.won, inside a battle", problem.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The battle's own ops (docs/systems/events.md#inside-a-battle) run only on the events where the battle can still do as they say, with
    /// values it can play: a mod's scripted fight written as triggers alone is clean, and each misplaced or impossible op is its problem.
    /// </summary>
    [Fact]
    public void TheBattlesOwnOpsAreProblemsOffTheEventsWhereTheBattleCanStillDoAsTheySay()
    {
        var set = PluginSet.Load([Base(), _temp.Add("mymod", ["aidyn"], ("triggers.json", """
            [
              { "id": "mymod:trigger/0", "on": "battle.started", "do": [{ "op": "battle.heal" }, { "op": "battle.heal", "member": "aidyn:entity/0x0099", "amount": 5 }] },
              { "id": "mymod:trigger/1", "on": "battle.won", "do": [{ "op": "battle.victoryLine", "text": "Well fought." }] },
              { "id": "mymod:trigger/2", "on": "battle.lost",
                "do": [{ "op": "battle.spare", "wakes": 0 }, { "op": "battle.hold", "frames": 0 }, { "op": "battle.lockLine", "text": "Not yet...", "speaker": "aidyn:entity/0x0099" }] },
              { "id": "mymod:trigger/3", "on": "battle.lost", "do": [{ "op": "battle.spare" }] },
              { "id": "mymod:trigger/4", "on": "battle.won", "do": [{ "op": "battle.spare" }, { "op": "battle.hold", "frames": -1 }, { "op": "party.heal", "member": "aidyn:entity/0x0099" }] },
              { "id": "mymod:trigger/5", "on": "battle.ended",
                "do": [{ "op": "battle.heal", "amount": 0 }, { "op": "battle.victoryLine" }, { "op": "battle.spare", "wakes": 24 }] },
              { "id": "mymod:trigger/6", "on": "blow.landing", "if": [{ "op": "check.hitsTaken", "between": { "min": 1, "max": 1 } }, { "op": "check.damage" },
                  { "op": "check.striker", "entity": "aidyn:entity/0x0099" }, { "op": "check.encounter", "flag": "aidyn:flag/978" }],
                "do": [{ "op": "battle.damage", "amount": 1 }, { "op": "battle.keelOver" }, { "op": "battle.heal" }] },
              { "id": "mymod:trigger/7", "on": "combatant.died", "do": [{ "op": "battle.damage", "amount": 1 }, { "op": "battle.keelOver" }] },
              { "id": "mymod:trigger/8", "on": "blow.landing", "do": [{ "op": "battle.damage", "amount": 0 }, { "op": "battle.damage", "amount": 256 }] }
            ]
            """))]);

        Assert.Equal(
        [
            ("mymod:trigger/4", "do[0]", "battle.spare runs only on battle.lost, where the battle can still do as it says, not on battle.won."),
            ("mymod:trigger/4", "do[1]", "A battle holds its field 0 frames or more."),
            ("mymod:trigger/4", "do[1]", "battle.hold runs only on battle.lost, where the battle can still do as it says, not on battle.won."),
            ("mymod:trigger/4", "do[2]", "party.heal can't run on battle.won, inside a battle: only an op that changes nothing the battle plays with can."),
            ("mymod:trigger/5", "do[0]", "A heal is of 1 hit point or more, or with no amount in full."),
            ("mymod:trigger/5", "do[0]", "battle.heal acts on the battle an event inside one is fired in, and battle.ended isn't one."),
            ("mymod:trigger/5", "do[1]", "battle.victoryLine runs only on battle.won, where the battle can still do as it says, not on battle.ended."),
            ("mymod:trigger/5", "do[2]", "The party wakes at an hour of the day, 0 to 23."),
            ("mymod:trigger/5", "do[2]", "battle.spare runs only on battle.lost, where the battle can still do as it says, not on battle.ended."),
            ("mymod:trigger/7", "do[0]", "battle.damage runs only on blow.landing, where the battle can still do as it says, not on combatant.died."),
            ("mymod:trigger/7", "do[1]", "battle.keelOver runs only on blow.landing, where the battle can still do as it says, not on combatant.died."),
            ("mymod:trigger/8", "do[0]", "A blow takes 1 to 255 hit points."),
            ("mymod:trigger/8", "do[1]", "A blow takes 1 to 255 hit points."),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path, p.Message)).OrderBy(p => p.Item1, StringComparer.Ordinal)
                .ThenBy(p => p.Path, StringComparer.Ordinal).ThenBy(p => p.Message, StringComparer.Ordinal));
        Assert.All(set.ValidateHeld().Problems, p => Assert.Equal("mymod", p.Plugin));
    }

    [Fact]
    public void LoadInstalledCheckedRefusesASetWithProblems()
    {
        var baseDir = Path.Combine(_temp.Root, BasePlugin.Folder);
        Directory.CreateDirectory(Path.Combine(baseDir, "records"));
        File.WriteAllText(Path.Combine(baseDir, "plugin.json"),
            $$"""{ "id": "aidyn", "name": "Base", "version": "1.0.0", "import": { "importer": {{BasePlugin.ImporterVersion}}, "rom": "x", "romVersion": "NA 1.0" } }""");
        File.WriteAllText(Path.Combine(baseDir, "records", "chunks.json"), Map);
        _temp.Add("mymod", ["aidyn"], ("map.json", """{ "patch": "aidyn:chunk/0/I08", "objects": [{ "index": 0, "radious": 3 }] }"""));

        var error = Assert.Throws<InvalidDataException>(() => PluginSet.LoadInstalledChecked(_temp.Root));
        Assert.Contains("mymod:\n  records/map.json:1: aidyn:chunk/0/I08 objects[0].radious:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ASkillsChecksReadAndAPartyCheckThatCostsStaminaIsAProblem()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("skills.json", """
            [
              { "id": "mymod:skill/0", "name": "Smithing", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "checks": {
                  "script": { "who": "Party", "living": true, "perLevel": 10, "stats": { "aidyn:stat/0": 3 }, "plus": 50, "summed": true,
                    "secondRoll": { "from": 3, "below": 2 } },
                  "trap": { "who": "Able", "perLevel": 10, "stats": { "aidyn:stat/0": 4 }, "stamina": { "flat": 10, "least": 1 } },
                  "craft": { "who": "Chosen", "perLevel": 6, "stamina": { "flat": 5, "paid": "First" } } } },
              { "id": "mymod:skill/1", "name": "Bad", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "checks": { "script": { "who": "Party", "stamina": { "flat": 3 } }, "lock": { "summed": true } } },
            ]
            """), ("progression.json", """
            { "id": "mymod:progression/0", "levels": [0, 500], "experienceAward": 1.5,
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
            [
                ("mymod:progression/0", "steps"), ("mymod:skill/1", "checks.lock.summed"), ("mymod:skill/1", "checks.lockLevels"),
                ("mymod:skill/1", "checks.script.stamina"),
            ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).OrderBy(p => p.Item1).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void ASkillsActionsReadAndShapesTheCoreCantCarryAreProblems()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("skills.json", """
            [
              { "id": "mymod:skill/0", "name": "Herbalism", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "actionsTitle": "Herbalist's Tasks",
                "actions": [
                  { "key": "poultice", "name": "Poultice", "places": "Menu, Battle", "target": "OtherAlly", "uses": [{ "item": "aidyn:item/0x0112", "count": 2 }],
                    "offered": { "flat": 8, "least": 1 }, "stamina": { "flat": 4, "perLevel": 0, "paid": "First" },
                    "check": { "who": "Chosen", "perLevel": 9, "passesAtTotal": true },
                    "effects": [{ "type": "heal", "amount": { "flat": 3, "perLevel": 2 } }, { "type": "restoreStat", "amount": { "flat": 1 }, "stats": ["aidyn:stat/4"] }],
                    "text": { "done": "{user} binds {target}'s wounds: {amount} back.", "notNeeded": "{target} is whole.", "failed": "{user} fumbles the poultice.",
                      "battleDone": "{user} binds {target}", "battleFailed": "{user} fumbles" } },
                  { "key": "tinctures", "name": "Brew Tinctures", "places": "Menu", "craft": "Potion",
                    "text": { "done": "{user} brews {product}.", "failed": "The tincture spoils.", "missing": "{user} lacks what {product} needs.",
                      "flask": { "done": "Sealed.", "failed": "Cracked.", "missing": "No glass." } } },
                  { "key": "song", "name": "Song", "places": "Battle", "target": "Self",
                    "effects": [{ "type": "performance", "allies": { "flat": 1.1, "perLevel": 0.02 }, "opponents": { "flat": 0.9 }, "stamina": 2, "staminaPerRound": 1 }],
                    "text": { "battleDone": "{user} sings", "battleFailed": "{user} croaks", "tooWeak": "{user} has no breath",
                      "alreadyPerforming": "{performer} is singing already", "continues": "{user} sings on" } } ] },
              { "id": "mymod:skill/1", "name": "Bad", "description": null, "trainingCost": 500, "baseCap": 10, "cap": 15,
                "actions": [
                  { "key": "a", "name": "A", "places": "None", "target": "Ally", "effects": [{ "type": "heal", "low": 1, "high": 2 }],
                    "check": { "who": "Best" }, "stamina": { "flat": 3 } },
                  { "key": "b", "name": "B", "places": "Battle", "craft": "Armor", "target": "Ally",
                    "text": { "done": "Made.", "failed": "Not made.", "missing": "No hide." } },
                  { "key": "c", "name": "C", "places": "Battle", "target": "Ally",
                    "effects": [{ "type": "restoreStat", "amount": { "flat": 1 }, "stats": ["aidyn:stat/0", "aidyn:stat/1"] }],
                    "text": { "battleDone": "{user} restores {amount}", "battleFailed": "{user} fails {target}" } },
                  { "key": "d", "name": "D", "places": "Menu", "target": "Self",
                    "effects": [{ "type": "performance", "allies": {}, "opponents": {} }] },
                  { "key": "d", "name": "E", "places": "Menu", "text": { "none": "Nothing." } } ] },
            ]
            """))]);

        var herbalism = set.Get<SkillRecord>(RecordId.Parse("mymod:skill/0"))!;
        Assert.Equal("Herbalist's Tasks", herbalism.ActionsTitle);
        var poultice = herbalism.Actions![0];
        Assert.Equal((SkillActionPlaces.Menu | SkillActionPlaces.Battle, ActionTarget.OtherAlly), (poultice.Places, poultice.Target));
        Assert.Equal(new Ingredient(RecordId.Parse("aidyn:item/0x0112"), 2), poultice.Uses![0]);
        Assert.True(poultice.Check!.PassesAtTotal);
        Assert.Equal(new Magnitude(3, 2), Assert.IsType<HealEffect>(poultice.Effects![0]).Amount);
        Assert.Equal(CraftManner.Potion, herbalism.Actions[1].Craft);
        var song = Assert.IsType<PerformanceEffect>(herbalism.Actions[2].Effects![0]);
        Assert.Equal((1.1f + 0.02f * 3, 0.9f), (song.Allies.At(3), song.Opponents.At(3)));
        Assert.Equal(
        [
            "actions[a].check.who", "actions[a].in", "actions[a].stamina.paid", "actions[b].craft", "actions[b].in", "actions[b].text.missing",
            "actions[c].in", "actions[c].text.battleDone", "actions[d]", "actions[d].effects", "actions[d].effects", "actions[d].target",
            "actions[d].text.alreadyPerforming", "actions[d].text.battleDone", "actions[d].text.battleFailed", "actions[d].text.continues",
            "actions[d].text.done", "actions[d].text.failed", "actions[d].text.none", "actions[d].text.notNeeded", "actions[d].text.tooWeak",
        ],
            set.ValidateHeld().Problems.Where(p => p.Record.ToString() == "mymod:skill/1").Select(p => p.Path).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(set.ValidateHeld().Problems, p => p.Record.ToString() == "mymod:skill/0");
    }

    private const string CombatText = """
        "fallback": "aidyn:entity/0x02BB", "defaultArena": "aidyn:chunk/16/A01", "lootGoldMultiplier": 2, "ai": "mymod:ai/0",
        "text": { "noSpells": "", "noItems": "", "aura": { "follower": "", "leader": "", "hitPoints": "", "level": "", "protection": "",
          "immune": "", "resistant": "", "vulnerable": "", "resistantBelow": 2 } },
        "round": { "turnsBy": "aidyn:stat/2", "acting": ["aidyn:stat/0"], "clockTicks": 600 },
        "field": { "by": "aidyn:stat/2", "most": 13, "held": 1, "reach": 0.75, "shootBeyond": 2 },
        "enemies": { "most": 12, "onField": 4, "trim": [0.3] }, "rewards": { "shared": false, "paysWhenFled": true },
        "improvement": { "pivot": 8, "below": 6, "above": 5, "failed": 0.5, "share": 0.1 },
        "spawns": { "keyTemplate": "{side}{set}{letter}", "party": "good", "enemies": "bad", "sets": [4, 3, 2, 1],
          "paces": { "aidyn:request/3": 3, "aidyn:request/2": 2, "aidyn:request/25": 1 }, "reserves": [0, 1, 2, 3, 4],
          "approaches": [{ "party": { "from": 1, "to": 3 }, "enemies": { "from": 5, "to": 7 } },
            { "party": { "from": 1, "to": 3 }, "enemies": { "from": 1, "to": 3 } },
            { "party": { "from": 1, "to": 3 }, "enemies": { "from": 1, "to": 3 }, "ambush": true }],
          "front": 0, "behind": 1, "ambush": 2, "rangerShifts": [2, 1, 0, 0, -1] },
        "fleeing": "Caught, Used, Conversation",
        "visuals": { "flask": "aidyn:scene/0x34C5", "notes": "aidyn:scene/0x1ABB", "notesRaise": 1, "ring": "aidyn:scene/0x0794",
          "aim": "aidyn:scene/0x0797", "digits": ["aidyn:texture/0x0016", "aidyn:texture/0x0011", "aidyn:texture/0x0015", "aidyn:texture/0x0014",
            "aidyn:texture/0x000F", "aidyn:texture/0x000E", "aidyn:texture/0x0013", "aidyn:texture/0x0012", "aidyn:texture/0x000D", "aidyn:texture/0x0010"],
          "locators": { "hand": 0, "arm": 2, "bow": 1, "head": 3 },
          "noBody": { "actor": "aidyn:actor/0x2D4A", "radius": 0.55, "scale": 1, "height": 1 } },
        "flaskSkill": "aidyn:weaponskill/9",
        """;

    [Fact]
    public void ABattlesNumbersTheCoreCantPlayByAreProblems()
    {
        var bad = Combats.Rules(RecordId.Parse("aidyn:entity/0x02BB")) with
        {
            Id = RecordId.Parse("mymod:combat/1"),
            Round = new RoundRules(RecordId.Parse("mymod:stat/1"), [RecordId.Parse("aidyn:skill/0")], -1),
            Field = new FieldRules(RecordId.Parse("aidyn:skill/2"), Most: 3, Held: 4, Reach: -1, ShootBeyond: -1),
            Enemies = new EnemyCounts(Most: 13, OnField: 5, [0.5f, 1.5f]),
            Improvement = new UseImprovement(8, 6, -5, 0.5f, 0.1f),
            Ai = RecordId.Parse("mymod:ai/0"),
        };
        var good = Combats.Rules(bad.Fallback) with { Id = RecordId.Parse("mymod:combat/0"), Ai = bad.Ai };
        var stat = new StatRecord(RecordId.Parse("mymod:stat/0"), "Luck", null, 30, 40, 12, Turns: BattleData.DexterityTurns, Field: BattleData.DexterityField);
        static string Json<T>(params T[] records) => System.Text.Json.JsonSerializer.Serialize(records, PluginJson.Options);
        var set = PluginSet.Load([_temp.Add("mymod", null, ("combat.json", Json(good, bad)), ("ai.json", AiJson), ("stats.json", Json(
            stat, stat with { Id = RecordId.Parse("mymod:stat/1"), Turns = [new TurnBand(5, 1), new TurnBand(5, -1)], Field = [3, 2] })))]);

        Assert.Equal(
        [
            ("mymod:combat/1", "enemies.most"),
            ("mymod:combat/1", "enemies.onField"),
            ("mymod:combat/1", "enemies.trim"),
            ("mymod:combat/1", "field.by"),
            ("mymod:combat/1", "field.held"),
            ("mymod:combat/1", "field.reach"),
            ("mymod:combat/1", "field.shootBeyond"),
            ("mymod:combat/1", "improvement"),
            ("mymod:combat/1", "round.acting[0]"),
            ("mymod:combat/1", "round.clockTicks"),
            ("mymod:combat/1", "round.turnsBy"),
            ("mymod:stat/1", "field"),
            ("mymod:stat/1", "turns"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    /// <summary>
    /// What a battle's spawns, an ally's letter and map objects' memory ask of their fields (docs/systems/combat.md#the-arenas,
    /// saves.md#map-objects-memory).
    /// </summary>
    [Fact]
    public void SpawnsAndMemoriesTheCoreCantPlayAreProblems()
    {
        var bad = Combats.Rules(RecordId.Parse("aidyn:entity/0x02BB")) with
        {
            Id = RecordId.Parse("mymod:combat/1"),
            Spawns = BattleData.Spawns with
            {
                KeyTemplate = "{side}{letter}", Party = "bad",
                Paces = new Dictionary<RecordId, int> { [RecordId.Parse("aidyn:request/3")] = 4, [RecordId.Parse("aidyn:stat/0")] = 1 },
                Approaches = [new(new DirectionRange(3, 1), new DirectionRange(5, 8))],
                Behind = 1,
            },
        };
        var good = Combats.Rules(bad.Fallback);
        static string Json<T>(params T[] records) => System.Text.Json.JsonSerializer.Serialize(records, PluginJson.Options);
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("combat.json", Json(good with { Id = RecordId.Parse("aidyn:combat/0") })), ("ai.json", Json(AiData.Ai)),
            ("records.json", """
            [
              { "id": "aidyn:entity/0x0001", "name": "Ally", "combat": { "spawnLetter": "dd" } },
              { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
              { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": { "box": {} } },
              { "id": "aidyn:menu/trek_hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "hud" } }, "elements": { "hud": {} } },
              { "id": "aidyn:menu/popup", "kind": "Popup", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "popup" } }, "elements": { "popup": {} } },
              { "id": "aidyn:menu/theatre", "kind": "Theatre", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "theatre" } }, "elements": { "theatre": {} } },
              { "id": "aidyn:menu/pause", "kind": "Pause", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "pause" } }, "elements": { "pause": {} } },
              { "id": "aidyn:game/0", "menus": { "Conversation": "aidyn:menu/conversation", "TrekHud": "aidyn:menu/trek_hud", "Popup": "aidyn:menu/popup", "Theatre": "aidyn:menu/theatre", "Pause": "aidyn:menu/pause" }, "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/0",
                "memory": { "slots": 20, "lines": 0, "checks": 10, "opened": 10, "beaten": 128, "putOut": 16 } },
              { "id": "aidyn:script/0x0001", "number": 1, "mode": "Conversation",
                "nodes": [{ "index": 0, "kind": "Line", "setup": [{ "op": "battle.pace", "pace": 4 }] }] }
            ]
            """)), _temp.Add("mymod", ["aidyn"], ("combat.json", Json(bad)))]);

        Assert.Equal(
        [
            ("aidyn:entity/0x0001", "combat"),
            ("aidyn:entity/0x0001", "combat.spawnLetter"),
            ("aidyn:game/0", "memory.beaten"),
            ("aidyn:game/0", "memory.lines"),
            ("aidyn:game/0", "memory.slots"),
            ("aidyn:script/0x0001", "nodes[0].setup[0]"),
            ("mymod:combat/1", "spawns.ambush"),
            ("mymod:combat/1", "spawns.approaches[0].enemies"),
            ("mymod:combat/1", "spawns.approaches[0].party"),
            ("mymod:combat/1", "spawns.behind"),
            ("mymod:combat/1", "spawns.name"),
            ("mymod:combat/1", "spawns.paces.aidyn:request/3"),
            ("mymod:combat/1", "spawns.paces.aidyn:stat/0"),
            ("mymod:combat/1", "spawns.party"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    /// <summary>
    /// What a battle's visuals, a flask's skill and the weapon skills that strike in melee ask of their fields (docs/systems/combat-actions.md#what-the-bodies-hold):
    /// assets of the kind they're drawn as, ten digits, locators an actor has, a body that takes room, a weapon skill, a mod's as well as the original's.
    /// </summary>
    [Fact]
    public void CombatVisualsFlaskSkillsAndMeleeSkillsTheCoreCantPlayAreProblems()
    {
        var good = Combats.Rules(RecordId.Parse("aidyn:entity/0x02BB")) with { Id = RecordId.Parse("mymod:combat/0"), Ai = RecordId.Parse("mymod:ai/0") };
        var bad = good with
        {
            Id = RecordId.Parse("mymod:combat/1"),
            FlaskSkill = RecordId.Parse("aidyn:skill/0"),
            Visuals = BattleData.Visuals with
            {
                Flask = RecordId.Parse("aidyn:texture/0x0016"),
                Aim = RecordId.Parse("aidyn:actor/0x0797"),
                Digits = [.. BattleData.Visuals.Digits.Take(9)],
                Locators = new HeldLocators(Hand: -1, Arm: 2, Bow: 1, Head: 70000),
                NoBody = BattleData.Visuals.NoBody with { Actor = RecordId.Parse("aidyn:scene/0x2D4A"), Radius = 0 },
            },
        };
        var none = good with { Id = RecordId.Parse("mymod:combat/2"), Visuals = null, FlaskSkill = null };
        var modSkill = good with { Id = RecordId.Parse("mymod:combat/3"), FlaskSkill = RecordId.Parse("mymod:weaponskill/0") };
        static string Json<T>(params T[] records) => System.Text.Json.JsonSerializer.Serialize(records, PluginJson.Options);
        var set = PluginSet.Load([_temp.Add("mymod", null, ("combat.json", Json(good, bad, none, modSkill)), ("ai.json", AiJson), ("skills.json", """
            [
              { "id": "mymod:weaponskill/0", "name": "Tail", "description": null, "trainingCost": 0, "baseCap": 10, "cap": 15, "strikesInMelee": true },
              { "id": "mymod:skill/0", "name": "Juggling", "description": null, "trainingCost": 1, "baseCap": 10, "cap": 15, "strikesInMelee": true }
            ]
            """))]);

        Assert.True(set.Get<SkillRecord>(RecordId.Parse("mymod:weaponskill/0"))!.StrikesInMelee);
        Assert.Equal(
        [
            ("mymod:combat/1", "flaskSkill"),
            ("mymod:combat/1", "visuals.aim"),
            ("mymod:combat/1", "visuals.digits"),
            ("mymod:combat/1", "visuals.flask"),
            ("mymod:combat/1", "visuals.locators.hand"),
            ("mymod:combat/1", "visuals.locators.head"),
            ("mymod:combat/1", "visuals.noBody"),
            ("mymod:combat/1", "visuals.noBody.actor"),
            ("mymod:combat/2", "visuals"),
            ("mymod:skill/0", "strikesInMelee"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void HittingFormulasReadAndOnesTheCoreCantEvaluateAreProblems()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("combat.json", $$"""
            [
              { "id": "mymod:combat/0", {{CombatText}}
                "hitting": {
                  "melee": {
                    "toHit": {
                      "terms": [{ "stat": "aidyn:stat/4", "times": 3 }, { "of": "WeaponSkill", "times": 5 }, { "plus": 15, "when": "Behind" },
                        { "of": "Distance", "less": 1, "times": -2, "beyond": 1 }, { "stat": "aidyn:stat/6", "readsBase": true, "readsTarget": true, "times": -1 }],
                      "factors": [{ "times": 1.5, "when": "TargetHeld" }, { "per": 0.01, "stat": "aidyn:stat/2" }, { "share": -0.1, "of": "Rain" }],
                      "least": 1 },
                    "critical": { "skill": "aidyn:skill/7", "share": 0.1 },
                    "damage": { "diceCount": [{ "of": "WeaponDamage" }, { "of": "Tier", "stat": "aidyn:stat/4" }], "sides": 8,
                      "terms": [{ "of": "Step", "times": 2 }, { "of": "Protection", "readsTarget": true, "times": -1 }], "least": 0 } },
                  "ranged": { "toHit": { "terms": [{ "plus": 50 }] }, "damage": { "diceCount": [{ "plus": 1 }], "sides": 6, "terms": [], "frontal": true } },
                  "thrown": { "toHit": { "terms": [{ "plus": 50 }] } },
                  "shieldDefence": [{ "of": "Shield", "weaponSkill": "aidyn:weaponskill/11" }],
                  "protection": { "terms": [{ "of": "ArmorProtection" }, { "skill": "aidyn:skill/10", "over": 4 }],
                    "then": [{ "of": "ShieldDefence", "when": "Front" }] },
                  "behindDot": 0.5 } },
              { "id": "mymod:combat/1", {{CombatText}}
                "hitting": {
                  "melee": {
                    "toHit": {
                      "terms": [{ "stat": "aidyn:stat/4", "skill": "aidyn:skill/1" }, { "times": 2 }, { "of": "Rain" }, { "of": "Step" },
                        { "of": "Tier" }, { "skill": "aidyn:stat/1" }, { "of": "WeaponHit", "readsBase": true }, { "plus": 1, "over": 0 }],
                      "factors": [{ "times": 2, "per": 0.1, "of": "Height" }, { "per": 0.1 }, { "times": 0.5, "of": "Distance" }] },
                    "critical": { "skill": "aidyn:stat/1", "share": -1 } },
                  "ranged": { "toHit": { "terms": [{ "plus": 50 }] }, "damage": { "diceCount": [], "sides": 0, "terms": [] } },
                  "thrown": { "toHit": { "terms": [{ "plus": 50 }] }, "damage": { "diceCount": [{ "plus": 1 }], "sides": 6, "terms": [] } },
                  "shieldDefence": [{ "of": "ShieldDefence" }, { "skill": "aidyn:skill/10", "when": "Behind" }, { "stat": "aidyn:stat/2", "readsTarget": true }],
                  "protection": { "terms": [{ "of": "Protection" }, { "of": "Height" }, { "plus": 1, "when": "Night" }] },
                  "behindDot": 2 } },
              { "id": "mymod:combat/2", {{CombatText}} "gameOver": null }
            ]
            """), ("stats.json", """
            [{ "id": "mymod:stat/0", "name": "Luck", "description": null, "baseCap": 30, "cap": 40, "trainingCost": 12, "tiers": [3, 5, 5] }]
            """), ("ai.json", AiJson))]);

        var good = set.Get<CombatRecord>(RecordId.Parse("mymod:combat/0"))!.Hitting!;
        Assert.Equal(new FormulaTerm(Of: FormulaQuantity.Distance, Less: 1, Times: -2, Beyond: 1), good.Melee.ToHit.Terms[3]);
        Assert.Equal(new FormulaFactor(Share: -0.1f, Of: FormulaQuantity.Rain), good.Melee.ToHit.Factors![2]);
        Assert.Equal(new FormulaTerm(Stat: RecordId.Parse("aidyn:stat/4"), Of: FormulaQuantity.Tier), good.Melee.Damage!.DiceCount[1]);
        Assert.True(good.Ranged.Damage!.Frontal);
        Assert.Equal(HitCondition.Front, good.Protection.Then![0].When);
        Assert.DoesNotContain(set.ValidateHeld().Problems, p => p.Record.ToString() == "mymod:combat/0");
        Assert.Equal(
        [
            ("mymod:combat/1", "hitting.behindDot"),
            ("mymod:combat/1", "hitting.melee.critical.share"),
            ("mymod:combat/1", "hitting.melee.critical.skill"),
            ("mymod:combat/1", "hitting.melee.damage"),
            ("mymod:combat/1", "hitting.melee.toHit.factors[0]"),
            ("mymod:combat/1", "hitting.melee.toHit.factors[1]"),
            ("mymod:combat/1", "hitting.melee.toHit.factors[2]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[0]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[1]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[2]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[3]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[4]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[5].skill"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[6]"),
            ("mymod:combat/1", "hitting.melee.toHit.terms[7]"),
            ("mymod:combat/1", "hitting.protection.terms[0]"),
            ("mymod:combat/1", "hitting.protection.terms[1]"),
            ("mymod:combat/1", "hitting.protection.terms[2]"),
            ("mymod:combat/1", "hitting.ranged.damage.diceCount"),
            ("mymod:combat/1", "hitting.ranged.damage.sides"),
            ("mymod:combat/1", "hitting.shieldDefence[0]"),
            ("mymod:combat/1", "hitting.shieldDefence[1]"),
            ("mymod:combat/1", "hitting.shieldDefence[2]"),
            ("mymod:combat/1", "hitting.thrown.damage"),
            ("mymod:combat/2", "hitting"),
            ("mymod:stat/0", "tiers"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void AnAisMindIsCheckedAndItsLeftOutFieldsAreThePorts()
    {
        AiRecord With(int n, MindRules? mind) => AiData.Ai with { Id = RecordId.Parse($"mymod:ai/{n}"), Mind = mind };
        var set = PluginSet.Load([_temp.Add("mymod", null, ("ai.json", System.Text.Json.JsonSerializer.Serialize(new[]
        {
            With(0, null), With(1, new MindRules()),
            With(2, new MindRules(Dull: 12, Clever: 12, Exposure: -1, Recovery: 1.5f, MostHeld: -1, Blur: float.NegativeZero, Gathers: -0.1f, Heavy: -1, Reel: -1, Craft: -1)),
        }, PluginJson.Options)), ("patch.json", """[{ "patch": "mymod:ai/0", "mind": { "exposure": 2, "lines": { "shaken": "{name} snarls" } } }]"""))]);
        var patched = set.Get<AiRecord>(RecordId.Parse("mymod:ai/0")).Mind!;
        Assert.Equal(new MindRules(Exposure: 2, Lines: new MindLines(Shaken: "{name} snarls")), patched);
        Assert.Equal(new MindLines().Wary, patched.Says.Wary);
        Assert.Equal(["mind.clever", "mind.craft", "mind.exposure", "mind.gathers", "mind.heavy", "mind.mostHeld", "mind.recovery", "mind.reel"],
            set.ValidateHeld().Problems.Where(p => p.Path.StartsWith("mind", StringComparison.Ordinal)).Select(p => p.Path).Order(StringComparer.Ordinal));
        Assert.All(set.ValidateHeld().Problems.Where(p => p.Path.StartsWith("mind", StringComparison.Ordinal)), p => Assert.Equal("mymod:ai/2", p.Record.ToString()));
    }

    /// <summary>1.0's AI (<see cref="AiData"/>) as <c>mymod:ai/0</c>, in a plugin's file.</summary>
    private static string AiJson => System.Text.Json.JsonSerializer.Serialize(
        new[] { AiData.Ai with { Id = RecordId.Parse("mymod:ai/0") } }, PluginJson.Options);

    [Fact]
    public void AnAiReadsAndOnesTheCoreCantPlayByAreProblems()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("combat.json", $$"""
            [
              { "id": "mymod:combat/0", {{CombatText}} "hitting": null },
              { "id": "mymod:combat/1", {{CombatText.Replace("mymod:ai/0", "mymod:ai/9")}} "hitting": null },
              { "id": "mymod:combat/2", {{CombatText.Replace("\"ai\": \"mymod:ai/0\",", "")}} "hitting": null }
            ]
            """), ("ai.json", $$"""
            [
              {
                "id": "mymod:ai/1",
                "styles": { "clever": { "stat": "aidyn:stat/0", "least": 12 }, "table": [{ "style": "Archer", "weapon": "Ranged" }, { "style": "Brute" }] },
                "scores": { "ownCell": 25, "flanking": 40, "above": 50, "hurt": 15, "rangedTarget": 0, "ally": 5, "spellTarget": 10, "spellLevel": 2 },
                "morale": {
                  "rows": [{ "when": "Night", "change": 2 }, { "when": "LeaderMorale", "change": 1, "own": true, "least": 9 }],
                  "arriving": [{ "when": "Day", "change": -1 }],
                  "least": 0, "most": 15, "fearless": 15, "roll": { "diceCount": 3, "sides": 6 },
                  "checks": [{ "when": ["Exhausted", "Night"] }, { "when": [], "unless": ["Fleeing", "CheckDue"] }] },
                "leader": { "stat": "aidyn:stat/6" },
                "flight": { "turns": 2, "leaveWithin": 1, "walkWithin": 3, "points": 4, "keyTemplate": "run{n}" },
                "approach": 1.5,
                "arms": { "wields": ["Joins"] },
                "danger": { "blastRadii": 3 }
              },
              {
                "id": "mymod:ai/2",
                "styles": { "clever": { "stat": "aidyn:skill/0", "least": 12 }, "table": [{ "style": "Archer", "weapon": "Ranged" }] },
                "scores": { "ownCell": -1, "flanking": 40, "above": 300, "hurt": 15, "rangedTarget": 0, "ally": 5, "spellTarget": 10, "spellLevel": 2 },
                "morale": {
                  "rows": [{ "when": "Night", "change": 2, "least": 3 }, { "when": "LeaderMorale", "change": 1 }, { "when": "LeaderGone", "change": -4 },
                    { "when": "LeaderMorale", "change": 1, "own": true, "least": 9, "most": 8 }, { "when": "CheckDue", "change": 1 }],
                  "arriving": [{ "when": "Exhausted", "change": -1 }, { "when": "Day", "change": -1, "own": true }],
                  "least": 5, "most": 4, "fearless": 15, "roll": { "diceCount": 0, "sides": 6 },
                  "checks": [{ "when": ["CheckDue"] }, { "when": ["Exhausted"], "unless": ["LeaderMorale"] }] },
                "leader": { "stat": "aidyn:skill/6" },
                "flight": { "turns": 0, "leaveWithin": -1, "walkWithin": 3, "points": -1, "keyTemplate": "" },
                "approach": -1,
                "arms": { "wields": [] },
                "danger": { "blastRadii": -1 }
              },
              {
                "id": "mymod:ai/3",
                "styles": { "clever": { "stat": "aidyn:stat/0", "least": 12 }, "table": [{ "style": "Brute" }] },
                "scores": { "ownCell": 25, "flanking": 20, "above": 50, "hurt": 15, "rangedTarget": 10, "ally": 5, "spellTarget": 10, "spellLevel": 1 },
                "morale": { "rows": [], "arriving": [], "least": 2, "most": 11, "fearless": 12, "roll": { "diceCount": 2, "sides": 6 }, "checks": [] },
                "leader": { "stat": "aidyn:stat/0" },
                "flight": { "turns": 4, "leaveWithin": 1.5, "walkWithin": 2.25, "points": 8, "keyTemplate": "flee" },
                "approach": 2.25,
                "arms": { "wields": ["Fights", "Fights"], "spare": "Joins" },
                "danger": { "blastRadii": 0 }
              }
            ]
            """), ("more.json", AiJson), ("entities.json", """
            [
              { "id": "mymod:entity/1", "name": "Odd", "combat": { "ai": "mymod:combat/0", "style": "Clever",
                  "restyle": [{ "from": "MeleeCaster", "to": "MeleeBoss" }, { "from": "MeleeCaster", "to": "Brute" }] } }
            ]
            """))]);

        var good = set.Get<AiRecord>(RecordId.Parse("mymod:ai/1"));
        Assert.Equal(new MoraleRow(MoraleCondition.LeaderMorale, 1, Own: true, Least: 9), good.Morale.Rows[1]);
        Assert.Equal([WeaponSlot.Joins], good.Arms.Wields);
        Assert.Null(good.Arms.Spare);
        Assert.Equal(AiStyle.Archer, good.Styles.Table[0].Style);
        Assert.Empty(good.Morale.Checks[1].When);
        Assert.Equal([MoraleCondition.Fleeing, MoraleCondition.CheckDue], good.Morale.Checks[1].Unless!);
        Assert.Equal(["run0", "run1", "run2", "run3"], good.Flight.PointNames);
        Assert.Equal(3, good.Danger.BlastRadii);
        var problems = set.ValidateHeld().Problems;
        Assert.DoesNotContain(problems, p => p.Record.ToString() is "mymod:ai/1" or "mymod:ai/0" || p.Record.ToString() == "mymod:combat/0" && p.Path != "hitting");
        Assert.Equal(
        [
            ("mymod:ai/2", "approach"),
            ("mymod:ai/2", "arms.wields"),
            ("mymod:ai/2", "danger.blastRadii"),
            ("mymod:ai/2", "flight"),
            ("mymod:ai/2", "flight.name"),
            ("mymod:ai/2", "flight.points"),
            ("mymod:ai/2", "flight.turns"),
            ("mymod:ai/2", "leader.stat"),
            ("mymod:ai/2", "morale.arriving[0]"),
            ("mymod:ai/2", "morale.arriving[1]"),
            ("mymod:ai/2", "morale.checks[1]"),
            ("mymod:ai/2", "morale.least"),
            ("mymod:ai/2", "morale.roll"),
            ("mymod:ai/2", "morale.rows[0]"),
            ("mymod:ai/2", "morale.rows[1]"),
            ("mymod:ai/2", "morale.rows[2]"),
            ("mymod:ai/2", "morale.rows[3]"),
            ("mymod:ai/2", "morale.rows[4]"),
            ("mymod:ai/2", "scores.above"),
            ("mymod:ai/2", "scores.ownCell"),
            ("mymod:ai/2", "styles.clever.stat"),
            ("mymod:ai/2", "styles.table"),
            ("mymod:ai/3", "arms.wields"),
            ("mymod:ai/3", "flight.name"),
            ("mymod:combat/2", "ai"),
            ("mymod:entity/1", "combat"),
            ("mymod:entity/1", "combat.ai"),
            ("mymod:entity/1", "combat.restyle"),
        ],
            problems.Where(p => p.Path != "hitting").Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void WanderersReadAndOnesTheCoreCantPlayByAreProblems()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("wanderers.json", """
            [
              {
                "id": "mymod:wanderers/1",
                "notice": { "ahead": 0, "watch": 3, "fog": 0.5, "ranges": [{ "request": "aidyn:request/3", "times": 2 }],
                  "otherwise": { "times": 0.4, "hides": true }, "lose": 2.5, "stat": "aidyn:stat/0" },
                "sneak": { "skill": "aidyn:skill/7", "full": 12, "most": 0.9 },
                "chase": { "within": 1, "ambush": 5, "beyond": 3, "stands": 600, "sight": { "above": 1.5, "radius": 0, "height": 2 } },
                "face": 2
              },
              {
                "id": "mymod:wanderers/2",
                "notice": { "ahead": 0.3, "watch": 2, "fog": 0.75,
                  "ranges": [{ "request": "aidyn:stat/3", "times": 2 }, { "request": "aidyn:request/2", "times": 1 }, { "request": "aidyn:request/2", "times": 1.5 }],
                  "otherwise": { "times": 0.55 }, "lose": 2, "stat": "aidyn:skill/0" },
                "sneak": { "skill": "aidyn:stat/7", "full": 0, "most": 0.8 },
                "chase": { "within": -1, "ambush": 7, "beyond": 2, "stands": 40000, "sight": { "above": 1, "radius": -0.5, "height": 3 } },
                "face": -3
              }
            ]
            """), ("chunks.json", """
            [{ "id": "mymod:chunk/isle", "mapSet": "aidyn:mapset/0", "row": 9, "column": 8, "terrain": "aidyn:terrain/1", "objects": [
              { "type": "encounter", "index": 0, "position": [1, 0, 1], "radius": 10, "entity": "aidyn:entity/0x0301", "flags": "None",
                "enemies": [], "minSize": 0, "maxSize": 0, "wanderers": "mymod:wanderers/1" },
              { "type": "npc", "index": 1, "position": [1, 0, 1], "radius": 10, "entity": "aidyn:entity/0x0301", "flags": "None",
                "script": "aidyn:script/0x0001", "hunts": true, "wanderers": "mymod:wanderers/9" },
              { "type": "encounter", "index": 2, "position": [1, 0, 1], "radius": 10, "entity": "aidyn:entity/0x0301", "flags": "None",
                "enemies": [], "minSize": 0, "maxSize": 0, "hunts": false, "wanderers": "mymod:ai/0" },
              { "type": "npc", "index": 3, "position": [1, 0, 1], "radius": 10, "entity": "aidyn:entity/0x0301", "flags": "None",
                "script": "aidyn:script/0x0001" }
            ] }]
            """))]);

        var good = set.Get<WanderersRecord>(RecordId.Parse("mymod:wanderers/1"));
        Assert.Equal(new NoticeShare(0.4f, Hides: true), good.Notice.Otherwise);
        Assert.Equal(RecordId.Parse("aidyn:stat/0"), good.Notice.Stat);
        var objects = set.Get<ChunkRecord>(RecordId.Parse("mymod:chunk/isle")).Objects.Cast<PartyObject>().ToList();
        // Neither an encounter nor an npc hunts unless it says so.
        Assert.Equal([false, true, false, false], objects.Select(o => o.Hunts));
        Assert.Equal(RecordId.Parse("mymod:wanderers/1"), objects[0].Wanderers);
        Assert.Null(objects[3].Wanderers);
        Assert.Equal(
        [
            ("mymod:chunk/isle", "objects"),
            ("mymod:chunk/isle", "objects[2].wanderers"),
            ("mymod:wanderers/2", "chase"),
            ("mymod:wanderers/2", "chase.sight.radius"),
            ("mymod:wanderers/2", "chase.stands"),
            ("mymod:wanderers/2", "face"),
            ("mymod:wanderers/2", "notice.ranges[aidyn:request/2]"),
            ("mymod:wanderers/2", "notice.ranges[aidyn:stat/3].request"),
            ("mymod:wanderers/2", "notice.stat"),
            ("mymod:wanderers/2", "sneak.full"),
            ("mymod:wanderers/2", "sneak.skill"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void AspectsReadAndWhatNamesNoneOrAFactorBelow0IsAProblem()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("magic.json", """
            [
              { "id": "mymod:aspect/dusk", "name": "Dusk", "needed": "Only dusk will do!", "fighting": { "evening": 1.5, "midday": 0.5 },
                "casting": { "evening": 2 }, "castingByMoon": [1, 1, 1, 2] },
              { "id": "mymod:aspect/bad", "name": "Bad", "needed": "No!", "fighting": { "night": -1 }, "castingByMoon": [1, -1] },
              { "id": "mymod:school/tide", "name": "Tide", "spellbook": ["mymod:school/tide", "mymod:school/none"] },
              { "id": "mymod:element/tide", "name": "Tide", "school": "mymod:school/tide", "aspect": "mymod:aspect/none", "covers": ["mymod:aspect/dusk"] },
              { "id": "mymod:spell/gloam", "name": "Gloam", "school": "mymod:school/tide", "stamina": 5, "targeting": { "kind": "Enemy", "targets": "One" },
                "wizard": 1, "special": "None", "range": 3, "trainingCost": 100, "aspect": "mymod:aspect/dusk", "needsAspect": "mymod:school/tide",
                "byPartOfDay": { "evening": -2 } }
            ]
            """))]);

        var dusk = set.Get<AspectRecord>(RecordId.Parse("mymod:aspect/dusk"));
        Assert.Equal([1f, 0.5f, 1f, 1.5f, 1f], Enumerable.Range(0, 5).Select(dusk.Fighting!.At));
        // The time is against it only where it fights the worse: at midday, and at neither the hours it's neutral in nor its own.
        Assert.Equal([1], Enumerable.Range(0, 5).Where(dusk.Opposed));
        Assert.Equal(
        [
            ("mymod:aspect/bad", "castingByMoon"),
            ("mymod:aspect/bad", "fighting"),
            ("mymod:element/tide", "covers[0]"),
            ("mymod:spell/gloam", "byPartOfDay"),
            ("mymod:spell/gloam", "needsAspect"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    /// <summary>What effects ask of their fields and of the spell or potion that carries them (docs/systems/magic.md#the-effect-vocabulary).</summary>
    [Fact]
    public void EffectsThatCouldDoNothingAndAreasWithNoRadiusAreProblems()
    {
        static string Spell(string id, string targeting, string effects, string more = "") => $$"""
            { "id": "mymod:spell/{{id}}", "name": "{{id}}", "school": "mymod:school/tide", "stamina": 5, "targeting": { {{targeting}} },
              "wizard": 1, "special": "None", "range": 3, "trainingCost": 100, "effects": [ {{effects}} ] {{more}} }
            """;
        const string One = "\"kind\": \"Party\", \"targets\": \"One\"", Placed = "\"kind\": \"Area\", \"targets\": \"All\", \"placed\": true";
        var set = PluginSet.Load([_temp.Add("mymod", null, ("magic.json", $$"""
            [
              { "id": "mymod:school/tide", "name": "Tide" },
              {{Spell("good", One, "{ \"type\": \"healPerRound\", \"amount\": { \"flat\": 2 } }, { \"type\": \"cheatDeath\", \"perMargin\": 1 }")}},
              {{Spell("goodarea", Placed + ", \"radius\": { \"flat\": 3 }", "{ \"type\": \"corrode\", \"strength\": { \"count\": 2 }, \"amount\": { \"perLevel\": -1 } }", ", \"duration\": { \"flat\": 600 }")}},
              {{Spell("noheal", One, "{ \"type\": \"healPerRound\" }, { \"type\": \"cheatDeath\", \"amount\": { \"flat\": -1 } }")}},
              {{Spell("noradius", Placed, "{ \"type\": \"blast\", \"dice\": { \"count\": 2 }, \"reach\": -1 }")}},
              {{Spell("strayradius", One + ", \"radius\": { \"flat\": 3 }", "{ \"type\": \"corrode\", \"strength\": { \"count\": 2 }, \"amount\": { \"perLevel\": -1 } }")}},
              {{Spell("jump", One, "{ \"type\": \"teleport\" }")}}
            ]
            """))]);
        Assert.Equal(
        [
            ("mymod:spell/jump", "targeting"),
            ("mymod:spell/noheal", "effects[0]"),
            ("mymod:spell/noheal", "effects[1]"),
            ("mymod:spell/noradius", "effects[0].reach"),
            ("mymod:spell/noradius", "targeting.radius"),
            ("mymod:spell/strayradius", "effects[0]"),
            ("mymod:spell/strayradius", "targeting.radius"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    /// <summary>What containers' kinds, what an item holds, shops' numbers and traps ask of their fields (docs/systems/items.md).</summary>
    [Fact]
    public void ContainerKindsChargesAndTradeNumbersThatCantPlayAreProblems()
    {
        static string Ring(string id, string bonuses) => $$"""
            { "id": "mymod:item/{{id}}", "name": "{{id}}", "icon": "aidyn:image/0x0001", "price": 1, "kind": "Ring", "bonuses": { {{bonuses}} } }
            """;
        static string Kind(string id, string fields) => $$"""{ "id": "mymod:containerkind/{{id}}", "name": "{{id}}" {{fields}} }""";
        const string Cast = "\"spell\": \"aidyn:spell/0x0305\", \"level\": 1";
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("explosion.json",
            JsonSerializer.Serialize(LookData.Explosion with { Trap = new SprungTrap(Die: 0, ModerateFrom: 6, VeryFrom: 3) }, PluginJson.Options))),
            _temp.Add("mymod", ["aidyn"], ("trade.json", $$"""
            [
              {{Ring("good", "\"battery\": 10, \"spell\": { " + Cast + ", \"charges\": 3, \"spendsCharges\": true, \"goneWhenSpent\": true }")}},
              {{Ring("raises", "\"stats\": { \"aidyn:stat/5\": 10 }")}},
              {{Ring("flat", "\"battery\": 0")}},
              {{Ring("empty", "\"spell\": { " + Cast + ", \"charges\": 0 }")}},
              {{Ring("stuck", "\"spell\": { " + Cast + ", \"charges\": 3, \"goneWhenSpent\": true }")}},
              {{Kind("bush", ", \"harvest\": \"mymod:item/good\"")}},
              {{Kind("cabinet", ", \"stays\": true")}},
              {{Kind("evergreen", ", \"stays\": true, \"harvest\": \"mymod:item/good\"")}},
              {{Kind("nothing", ", \"harvest\": \"mymod:item/none\"")}},
              { "id": "mymod:skill/haggling", "name": "Haggling", "trainingCost": 1, "baseCap": 10, "cap": 15,
                "checks": { "barter": { "who": "Party" }, "appraise": { "who": "Best" } } }
            ]
            """))]);
        Assert.Equal(
        [
            ("aidyn:explosion/0", "trap.die"),
            ("aidyn:explosion/0", "trap.veryFrom"),
            ("mymod:containerkind/evergreen", "stays"),
            ("mymod:item/empty", "bonuses.spell.charges"),
            ("mymod:item/flat", "bonuses.battery"),
            ("mymod:item/raises", "bonuses.stats"),
            ("mymod:item/stuck", "bonuses.spell.goneWhenSpent"),
            ("mymod:skill/haggling", "checks.barter.who"),
        ],
            set.ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path)).Distinct()
                .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Path, StringComparer.Ordinal));
    }

    /// <summary>What the calendar, a new game's date, rests, the title, the help menu and thunder ask of their fields.</summary>
    [Fact]
    public void TimesAndTitlesThatCantPlayAreProblems()
    {
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("world.json", """
            [
              { "id": "aidyn:calendar/0", "timeScale": 0, "daysPerWeek": 7, "weeksPerSeason": 9,
                "seasons": [{ "first": "SPRING", "second": "LATE SPRING" }, { "first": "AUTUMN", "second": "LATE AUTUMN" }],
                "partsOfDay": { "morning": 6, "midday": 12, "afternoon": 12, "evening": 18, "night": 21 },
                "moon": { "days": 28, "turns": [{ "day": 3, "phase": 2, "waxing": true }, { "day": 1, "phase": 4, "waxing": true },
                  { "day": 28, "phase": 0, "waxing": false }] } },
              { "id": "aidyn:weather/0", "seasons": [40] },
              { "id": "aidyn:newgame/0", "chunk": "aidyn:chunk/0/I08", "position": [1, 1], "height": 10, "leader": "aidyn:entity/0x0001", "gold": 1,
                "wind": [0, 0, 0], "date": { "season": 2, "week": 9, "day": 7, "hour": 24 }, "firstWeather": "aidyn:terrain/99" },
              { "id": "aidyn:camping/0", "cannotCamp": "No.", "ambushes": "aidyn:flag/1", "skill": "aidyn:skill/6", "ambushBase": 15, "skillCap": 10,
                "ambushScale": 0.1, "heal": 0.5, "hours": -1, "checking": "aidyn:flag/2", "campsite": "aidyn:mapobject/0/I08/0", "ambushLevels": [5] },
              { "id": "aidyn:title/0",
                "cards": [{ "type": "image", "hold": 0, "image": "aidyn:scene/0x0001" }, { "type": "text", "hold": 1, "strings": "aidyn:strings/99" },
                  { "type": "scene", "hold": 1, "scene": "aidyn:image/0x0001", "captionImage": "aidyn:scene/0x0001", "turn": 1, "distance": 0, "height": 1 }],
                "flycams": [{ "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0001", "length": 100, "chunk": "aidyn:chunk/0/A01",
                  "origin": { "row": 11, "column": 6 } }] },
              { "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/0", "objects": [] },
              { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 },
              { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "box" } }, "elements": { "box": {} } },
              { "id": "aidyn:menu/trek_hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "hud" } }, "elements": { "hud": {} } },
              { "id": "aidyn:menu/popup", "kind": "Popup", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "popup" } }, "elements": { "popup": {} } },
              { "id": "aidyn:menu/theatre", "kind": "Theatre", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "theatre" } }, "elements": { "theatre": {} } },
              { "id": "aidyn:menu/pause", "kind": "Pause", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "pause" } }, "elements": { "pause": {} } },
              { "id": "aidyn:game/0", "menus": { "Conversation": "aidyn:menu/conversation", "TrekHud": "aidyn:menu/trek_hud", "Popup": "aidyn:menu/popup", "Theatre": "aidyn:menu/theatre", "Pause": "aidyn:menu/pause" }, "help": "aidyn:script/0x0001", "mainFont": "aidyn:font/0", "slimFont": "aidyn:font/0" },
              { "id": "aidyn:script/0x0002", "number": 2, "mode": "Conversation", "nodes": [{ "index": 0, "kind": "Line",
                "effect": { "op": "party.campHeal", "heal": 2, "hours": -1 } }] }
            ]
            """))]);
        var problems = set.ValidateHeld().Problems;
        IEnumerable<string> At(string record) => problems.Where(p => p.Record.ToString() == record)
            .Select(p => p.Path).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(["moon.turns[1].day", "moon.turns[1].phase", "moon.turns[2].day", "partsOfDay", "seasons", "timeScale", "weeksPerSeason"], At("aidyn:calendar/0"));
        Assert.Equal(["date.day", "date.hour", "date.season", "date.week"], At("aidyn:newgame/0"));
        Assert.Equal(["hours"], At("aidyn:camping/0"));
        Assert.Equal(["cards[0].hold", "cards[0].image", "cards[2].captionImage", "cards[2].distance", "cards[2].scene",
            ], At("aidyn:title/0"));
        Assert.Equal(["memory"], At("aidyn:game/0"));
        Assert.Equal(["nodes[0].effect.heal", "nodes[0].effect.hours"], At("aidyn:script/0x0002"));

        // A year with seasons the weather record has no chance for, a thunder no one hears, and a card of a kind there isn't.
        Assert.Contains(("aidyn:calendar/0", "seasons"), Problems("""{ "id": "aidyn:weather/0", "seasons": [40] }""", Calendar));
        Assert.DoesNotContain(("aidyn:calendar/0", "seasons"), Problems("""{ "id": "aidyn:weather/0", "seasons": [40, 50] }""", Calendar));
        const string None = "aidyn:sequence/0x0001";
        Assert.Equal([("aidyn:sounds/0", "thunder[0].ticks")], Problems($$"""
            { "id": "aidyn:sounds/0", "menu": { "cursor": "{{None}}", "pageCursor": "{{None}}", "accept": "{{None}}", "back": "{{None}}",
                "tabBack": "{{None}}", "tabForward": "{{None}}", "member": "{{None}}", "levelUp": "{{None}}", "cheatAccepted": "{{None}}",
                "cheatRejected": "{{None}}" }, "experience": "{{None}}", "goldGained": "{{None}}", "goldPaid": "{{None}}",
              "explosions": [], "rain": "{{None}}", "thunder": [{ "sound": "{{None}}", "ticks": 0 }], "titleMusic": "{{None}}", "creditsMusic": "{{None}}" }
            """));
        Assert.Contains(("aidyn:title/0", "cards"), Problems("""{ "id": "aidyn:title/0", "cards": [{ "type": "movie", "hold": 1 }], "flycams": [] }""")
            .Select(p => (p.Record, p.Path.Split('[')[0])));
    }

    /// <summary>
    /// A backdrop's page needs a picture to draw and a record to dress it; a script that isn't a backdrop has none; and a terrain says which
    /// camera its chunks get.
    /// </summary>
    [Fact]
    public void BackdropsThePageCantDressAndTerrainsWithNoCameraAreProblems()
    {
        const string Stone = """
            { "id": "aidyn:backdrop/10", "picture": "aidyn:image/0x3602", "textColor": [30, 26, 0, 255], "pulseFrom": [14, 0, 61, 255],
              "pulseTo": [254, 254, 222, 255], "shadow": { "color": [217, 209, 204, 177], "x": 1, "y": -1 } }
            """;
        static string Script(int n, string mode, string? backdrop)
        {
            var named = backdrop is null ? "" : $"\"backdrop\": \"{backdrop}\", ";
            return $"{{ \"id\": \"aidyn:script/0x000{n}\", \"number\": {n}, \"mode\": \"{mode}\", {named}\"nodes\": [{{ \"index\": 0, \"kind\": \"Line\" }}] }}";
        }

        Assert.Empty(Problems(Stone, Script(1, "Backdrop", "aidyn:backdrop/10"), Script(2, "Conversation", null)));
        Assert.Equal([("aidyn:backdrop/11", "picture"), ("aidyn:script/0x0001", "backdrop"),
            ("aidyn:script/0x0003", "backdrop"), ("aidyn:script/0x0004", "backdrop")],
            Problems(Stone.Replace("backdrop/10", "backdrop/11", StringComparison.Ordinal).Replace("image/0x3602", "scene/0x3602", StringComparison.Ordinal),
                Script(1, "Backdrop", null), Script(2, "Help", "aidyn:backdrop/12"), Script(3, "Conversation", "aidyn:backdrop/11"),
                Script(4, "Backdrop", "aidyn:image/0x3602")).Order());

        const string Terrain = """{ "id": "aidyn:terrain/0", "skyImage": "aidyn:image/0x019F", "skyDrawn": false, "camera": "Interior" }""";
        Assert.Empty(Problems(Terrain));
        // A missing field is the reader's problem, on the record as a whole, naming the field.
        using var temp = new TempPlugins();
        var problem = Assert.Single(temp.Aidyn(("terrains.json", $"[{Terrain.Replace(", \"camera\": \"Interior\"", "", StringComparison.Ordinal)}]"))
            .ValidateHeld().Problems);
        Assert.Equal("aidyn:terrain/0", problem.Record.ToString());
        Assert.Contains("camera", problem.Message, StringComparison.Ordinal);
    }

    /// <summary>What a trapped container's explosion and rain and snow ask of their fields (docs/systems/map-objects.md#containers, docs/systems/weather.md#rain-and-snow).</summary>
    [Fact]
    public void ExplosionsAndRainThatCantPlayAreProblems()
    {
        var look = LookData.Look(RecordId.Hex(RecordTypes.Texture, 2), RecordId.Hex(RecordTypes.Texture, 12), new FloatColor(0.5f, 0.7f, 0.8f, 0.8f),
            splashes: true, 0.075, 0, 6, -4, 240, 0, 2);
        var weather = new WeatherRecord(RecordId.Decimal(RecordTypes.Weather, 0), [40], 75, 70, 0.15f, new(0.1f, 0.35f), new(0.1f, 0.75f), 0.05f, 0.1f,
            new(-0.004f, 0.001f), 0.002f, 0.2f, 1f / 300, 1f / 900, 20, 0.25f, SkyChange: -1, LookData.Area with { Nearest = 30 },
            Rain: look with { SplashLife = 40000 }, Snow: look with { SplashLife = 0 });
        var e = LookData.Explosion;
        var explosion = e with
        {
            Fire = e.Fire with { Ticks = 0, Light = e.Fire.Light with { Radius = -1 } },
            Thrown = e.Thrown with { Count = -1, Ticks = 40000 },
            Flames = e.Flames with { Ticks = 0, PerFrame = 0 },
            Burst = e.Burst with { Ticks = 1, Count = -1, LightTicks = 0, Light = e.Burst.Light with { Period = 0 } },
        };
        var set = PluginSet.Load([_temp.Add("aidyn", null, ("weather.json", JsonSerializer.Serialize(weather, PluginJson.Options)),
            ("explosion.json", JsonSerializer.Serialize(explosion, PluginJson.Options)))]);
        var problems = set.ValidateHeld().Problems;
        IEnumerable<string> At(string record) => problems.Where(p => p.Record.ToString() == record)
            .Select(p => p.Path).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(["area.spread", "rain.splashLife", "skyChange", "snow.splashLife"], At("aidyn:weather/0"));
        Assert.Equal(["burst.count", "burst.light.period", "burst.lightTicks", "burst.ticks", "fire.light.radius", "fire.ticks", "flames.perFrame",
            "flames.ticks", "thrown.count", "thrown.ticks"], At("aidyn:explosion/0"));
        // 1.0's are clean, and a static light needs no period.
        var good = PluginSet.Load([_temp.Add("aidyn", null, ("explosion.json", JsonSerializer.Serialize(
            e with { Burst = e.Burst with { Light = e.Burst.Light with { Kind = LightKind.Static, Period = 0 } } }, PluginJson.Options)))]);
        Assert.DoesNotContain(good.ValidateHeld().Problems, p => p.Record.ToString() == "aidyn:explosion/0");
    }

    private const string Calendar = """
        { "id": "aidyn:calendar/0", "timeScale": 72, "daysPerWeek": 7, "weeksPerSeason": 8,
          "seasons": [{ "first": "SPRING", "second": "LATE SPRING" }, { "first": "AUTUMN", "second": "LATE AUTUMN" }],
          "partsOfDay": { "morning": 6, "midday": 9, "afternoon": 12, "evening": 18, "night": 21 },
          "moon": { "days": 28, "turns": [{ "day": 0, "phase": 3, "waxing": true }] } }
        """;

    /// <summary>The problems a base plugin of these records has alone, by record and path.</summary>
    private static List<(string Record, string Path)> Problems(params string[] records)
    {
        using var temp = new TempPlugins();
        return [.. temp.Aidyn(("records.json", $"[{string.Join(", ", records)}]")).ValidateHeld().Problems.Select(p => (p.Record.ToString(), p.Path))];
    }

    [Fact]
    public void AnAspectsOldNameIsAProblemRatherThanAnAspect()
    {
        var set = PluginSet.Load([_temp.Add("mymod", null, ("items.json", """
            [{ "id": "mymod:item/ring", "name": "Ring", "icon": "aidyn:image/0x0001", "price": 1, "kind": "Ring", "bonuses": { "aspect": "Solar" } }]
            """))]);
        Assert.Contains(set.ValidateHeld().Problems, p => p.Path == "bonuses.aspect");
    }
}
