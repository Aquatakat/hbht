using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

public sealed class QuestIndexTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string text) => RecordId.Parse(text);

    /// <summary>
    /// Script 0x0100 checks flag 10 twice and sets flag 20 at node 1 and clears it at node 3; it ends by setting 30, and
    /// winning its battle sets 31. Script 0x0101 sets flag 20, checks 40 and adds gold. Flag 50 is derived
    /// from 10 and 20. Flag 60 lists journal entry 2. Chunk A01 has objects gated
    /// on flag 10, on flag 20 inverted, and on flags 0 and 1. The engine writes 73, and
    /// reads 72.
    /// </summary>
    private QuestIndex Index()
    {
        var plugins = _temp.Aidyn(("quests.json", """
            [
              {
                "id": "aidyn:script/0x0100", "number": 1, "mode": "Cutscene",
                "done": "aidyn:flag/30", "won": "aidyn:flag/31",
                "nodes": [
                  { "index": 0, "kind": "If", "text": "The Lighthouse is dark.",
                    "speaker": "aidyn:entity/0x0001", "condition": { "op": "check.flag", "flag": "aidyn:flag/10" } },
                  { "index": 1, "kind": "Line", "text": "Take the key.",
                    "condition": { "op": "check.flag", "flag": "aidyn:flag/10" },
                    "effect": { "op": "flag.set", "flag": "aidyn:flag/20" } },
                  { "index": 2, "kind": "Line", "text": "" },
                  { "index": 3, "kind": "Line", "text": "", "effect": { "op": "flag.clear", "flag": "aidyn:flag/20" } },
                ],
              },
              {
                "id": "aidyn:script/0x0101", "number": 2, "mode": "Conversation",
                "nodes": [
                  { "index": 0, "kind": "Line", "text": "the LIGHTHOUSE keeper",
                    "condition": { "op": "check.flag", "flag": "aidyn:flag/40" },
                    "effect": { "op": "flag.set", "flag": "aidyn:flag/20" } },
                  { "index": 1, "kind": "Line", "text": "", "effect": { "op": "party.addGold", "amount": 5 } },
                ],
              },
              { "id": "aidyn:flag/10" },
              { "id": "aidyn:flag/20" },
              { "id": "aidyn:flag/50",
                "formula": { "kind": "Logic", "operation": "And", "operand": 0, "inputs": [ "aidyn:flag/10", "aidyn:flag/20" ] } },
              { "id": "aidyn:flag/60", "journal": "aidyn:journal/2" },
              { "id": "aidyn:journal/2", "text": "Find the key." },
              {
                "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1",
                "objects": [
                  { "type": "chest", "index": 0, "position": [0, 0, 0], "radius": 1, "visible": { "flag": "aidyn:flag/10" } },
                  { "type": "chest", "index": 1, "position": [0, 0, 0], "radius": 1, "visible": { "flag": "aidyn:flag/20", "inverted": true } },
                  { "type": "chest", "index": 2, "position": [0, 0, 0], "radius": 1, "visible": { "flag": "aidyn:flag/0" } },
                  { "type": "chest", "index": 3, "position": [0, 0, 0], "radius": 1, "visible": { "flag": "aidyn:flag/1", "inverted": true } },
                ],
              },
              {
                "id": "aidyn:stateflags/0",
                "newJournalEntry": "aidyn:flag/73", "randomSkillChecks": "aidyn:flag/72",
              },
            ]
            """));
        return QuestIndex.Build(plugins);
    }

    private static readonly RecordId ScriptA = Id("aidyn:script/0x0100");
    private static readonly RecordId ScriptB = Id("aidyn:script/0x0101");
    private static readonly RecordId State = Id("aidyn:stateflags/0");

    [Fact]
    public void ScriptOpsAreUsesAtTheirNodes()
    {
        var index = Index();

        Assert.Equal(
            [
                new FlagUse(Flag(10), ScriptA, FlagAccess.Read, FlagRole.ScriptOp, 0),
                new FlagUse(Flag(10), ScriptA, FlagAccess.Read, FlagRole.ScriptOp, 1),
                new FlagUse(Flag(10), Id("aidyn:flag/50"), FlagAccess.Read, FlagRole.DerivedInput),
                new FlagUse(Flag(10), Id("aidyn:mapobject/0/A01/0"), FlagAccess.Read, FlagRole.ObjectVisible),
            ],
            index.UsesOf(Flag(10)));
        Assert.Equal(
            [
                new FlagUse(Flag(20), ScriptA, FlagAccess.Set, FlagRole.ScriptOp, 1),
                new FlagUse(Flag(20), ScriptA, FlagAccess.Clear, FlagRole.ScriptOp, 3),
                new FlagUse(Flag(20), ScriptB, FlagAccess.Set, FlagRole.ScriptOp, 0),
                new FlagUse(Flag(20), Id("aidyn:flag/50"), FlagAccess.Read, FlagRole.DerivedInput),
                new FlagUse(Flag(20), Id("aidyn:mapobject/0/A01/1"), FlagAccess.Read, FlagRole.ObjectVisible, Inverted: true),
            ],
            index.UsesOf(Flag(20)));
    }

    [Fact]
    public void DoneAndBattleFlagsAreSetByTheirScript()
    {
        var index = Index();

        Assert.Equal([new FlagUse(Flag(30), ScriptA, FlagAccess.Set, FlagRole.ScriptDone)], index.UsesOf(Flag(30)));
        Assert.Equal([new FlagUse(Flag(31), ScriptA, FlagAccess.Read, FlagRole.ScriptBattle)], index.UsesOf(Flag(31)));
    }

    [Fact]
    public void AJournalEntryReadsTheFlagThatListsIt()
    {
        var index = Index();
        var entry = Id("aidyn:journal/2");

        Assert.Equal([new FlagUse(Flag(60), entry, FlagAccess.Read, FlagRole.JournalListed)], index.UsesOf(Flag(60)));
        Assert.Equal([new FlagUse(Flag(60), entry, FlagAccess.Read, FlagRole.JournalListed)], index.UsesBy(entry));
    }

    [Fact]
    public void TheEngineSetsItsStateFlagsAndReadsItsOption()
    {
        var index = Index();

        Assert.Equal(
            [
                new FlagUse(Flag(72), State, FlagAccess.Read, FlagRole.Engine),
                new FlagUse(Flag(73), State, FlagAccess.Set, FlagRole.Engine),
            ],
            index.UsesBy(State));
        Assert.Equal([new QuestEdge(State, Flag(73), FlagRole.Engine, FlagAccess.Set)], index.Upstream(Flag(73)));
        Assert.Equal([new QuestEdge(Flag(72), State, FlagRole.Engine, FlagAccess.Read)], index.Downstream(Flag(72)));
    }

    [Fact]
    public void ACheckFlagNeedsACheckAFormulaCanReadAndAComparison()
    {
        var problems = _temp.Aidyn(("flags.json", """
            [
              { "id": "aidyn:flag/0", "formula": { "kind": "Check", "operation": "Greater", "operand": 3, "check": { "op": "check.world", "value": "PartOfDay" } } },
              { "id": "aidyn:flag/1", "formula": { "kind": "Check", "operation": "Greater", "operand": 3 } },
              { "id": "aidyn:flag/2", "formula": { "kind": "Check", "operation": "And", "operand": 3, "check": { "op": "check.world", "value": "Season" } } },
              { "id": "aidyn:flag/3", "formula": { "kind": "Check", "operation": "Equal", "operand": 3, "check": { "op": "check.gold" } } },
              { "id": "aidyn:flag/4", "formula": { "kind": "Check", "operation": "Equal", "operand": 1, "inputs": [ "aidyn:flag/0" ],
                "check": { "op": "check.world", "value": "Season" } } },
              { "id": "aidyn:flag/5", "formula": { "kind": "Logic", "operation": "Not", "operand": 0, "inputs": [ "aidyn:flag/0" ],
                "check": { "op": "check.world", "value": "Season" } } },
            ]
            """)).ValidateHeld().Problems;

        Assert.Equal(["aidyn:flag/1 formula.check", "aidyn:flag/2 formula.op", "aidyn:flag/3 formula.check", "aidyn:flag/4 formula.inputs", "aidyn:flag/5 formula.check"],
            problems.Select(p => $"{p.Record} {p.Path}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WinningABattleWithABossSetsItsFlag()
    {
        var plugins = _temp.Aidyn(("entities.json", """
            [
              { "id": "aidyn:entity/0x0248", "name": "Boss", "combat": { "defeated": "aidyn:flag/90" } },
              { "id": "aidyn:entity/0x0243", "name": "Other", "combat": { "defeated": "aidyn:flag/0" } },
            ]
            """));
        var index = QuestIndex.Build(plugins);

        Assert.Equal([new FlagUse(Flag(90), Id("aidyn:entity/0x0248"), FlagAccess.Set, FlagRole.BossFlag)], index.UsesOf(Flag(90)));
        Assert.Equal([new QuestEdge(Id("aidyn:entity/0x0248"), Flag(90), FlagRole.BossFlag, FlagAccess.Set)], index.Upstream(Flag(90)));
        Assert.Empty(index.UsesOf(Flag(0)));
    }

    [Fact]
    public void GatesOnTheConstantFlagsAreLeftOut()
    {
        var index = Index();

        Assert.Empty(index.UsesOf(Flag(0)));
        Assert.Empty(index.UsesOf(Flag(1)));
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A01/2")));
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A01/3")));
    }

    [Fact]
    public void UsesByListsAScriptsFlagsInNodeOrder()
    {
        var index = Index();

        Assert.Equal(
            [
                new FlagUse(Flag(10), ScriptA, FlagAccess.Read, FlagRole.ScriptOp, 0),
                new FlagUse(Flag(10), ScriptA, FlagAccess.Read, FlagRole.ScriptOp, 1),
                new FlagUse(Flag(20), ScriptA, FlagAccess.Set, FlagRole.ScriptOp, 1),
                new FlagUse(Flag(20), ScriptA, FlagAccess.Clear, FlagRole.ScriptOp, 3),
                new FlagUse(Flag(30), ScriptA, FlagAccess.Set, FlagRole.ScriptDone),
                new FlagUse(Flag(31), ScriptA, FlagAccess.Read, FlagRole.ScriptBattle),
            ],
            index.UsesBy(ScriptA));
        Assert.Empty(index.UsesBy(Id("aidyn:script/0x0999")));
    }

    [Fact]
    public void EdgesPointTheWayThingsHappen()
    {
        var index = Index();

        // A flag's setters come before it, and its derived flag's inputs.
        Assert.Equal(
            [
                new QuestEdge(ScriptA, Flag(20), FlagRole.ScriptOp, FlagAccess.Set),
                new QuestEdge(ScriptA, Flag(20), FlagRole.ScriptOp, FlagAccess.Clear),
                new QuestEdge(ScriptB, Flag(20), FlagRole.ScriptOp, FlagAccess.Set),
            ],
            index.Upstream(Flag(20)));
        Assert.Equal(
            [
                new QuestEdge(Flag(10), Flag(50), FlagRole.DerivedInput, FlagAccess.Read),
                new QuestEdge(Flag(20), Flag(50), FlagRole.DerivedInput, FlagAccess.Read),
            ],
            index.Upstream(Flag(50)));

        // Its readers come after it.
        Assert.Equal(
            [
                new QuestEdge(Flag(20), Flag(50), FlagRole.DerivedInput, FlagAccess.Read),
                new QuestEdge(Flag(20), Id("aidyn:mapobject/0/A01/1"), FlagRole.ObjectVisible, FlagAccess.Read),
            ],
            index.Downstream(Flag(20)));
        Assert.Equal([new QuestEdge(Flag(60), Id("aidyn:journal/2"), FlagRole.JournalListed, FlagAccess.Read)], index.Downstream(Flag(60)));

        // A script is downstream of the flags it checks and upstream of the flags it changes.
        Assert.Equal(
            [
                new QuestEdge(Flag(10), ScriptA, FlagRole.ScriptOp, FlagAccess.Read),
                new QuestEdge(Flag(31), ScriptA, FlagRole.ScriptBattle, FlagAccess.Read),
            ],
            index.Upstream(ScriptA));
        Assert.Equal(
            [
                new QuestEdge(ScriptA, Flag(20), FlagRole.ScriptOp, FlagAccess.Set),
                new QuestEdge(ScriptA, Flag(20), FlagRole.ScriptOp, FlagAccess.Clear),
                new QuestEdge(ScriptA, Flag(30), FlagRole.ScriptDone, FlagAccess.Set),
            ],
            index.Downstream(ScriptA));
        Assert.Equal([new QuestEdge(Flag(10), Id("aidyn:mapobject/0/A01/0"), FlagRole.ObjectVisible, FlagAccess.Read)], index.Upstream(Id("aidyn:mapobject/0/A01/0")));
    }

    [Fact]
    public void RepeatedUsesCollapseToOneEdgeButDifferentAccessesDoNot()
    {
        var index = Index();

        // Script A checks flag 10 in two nodes.
        Assert.Equal(2, index.UsesBy(ScriptA).Count(u => u.Flag == Flag(10)));
        Assert.Single(index.Upstream(ScriptA), e => e.From == Flag(10));
        // It both sets and clears flag 20.
        Assert.Equal(2, index.Downstream(ScriptA).Count(e => e.To == Flag(20)));
        Assert.Empty(index.Upstream(Flag(0)));
        Assert.Empty(index.Downstream(Id("aidyn:flag/999")));
    }

    /// <summary>
    /// Key items 0x1200 (held flag 100, region flag 101), 0x1201 (held 102) and 0x1202 (held 1 and region 0,
    /// the constant flags), and the plain item 0x0010. Loot 0x0800 drops 0x1201 and an empty roll, and loot
    /// 0x0801 drops only 0x0010. Script 0x0100 adds key item 0x1200, takes it and 0x1201, and adds the plain item and 0x1202; script 0x0101 starts a
    /// battle. Chunk A02 has containers, encounters and npcs that give them. Shop 3 sells 0x1200 and 0x0010.
    /// </summary>
    private QuestIndex ItemIndex()
    {
        const string Obj = "\"position\": [0, 0, 0], \"radius\": 1, \"kind\": \"aidyn:containerkind/0\", \"lockLevel\": 0, \"trapLevel\": 0, \"gold\": 0";
        const string Party = "\"position\": [0, 0, 0], \"radius\": 1, \"entity\": \"aidyn:entity/0x0001\"";
        const string Fighters = "\"enemies\": [], \"minSize\": 1, \"maxSize\": 1";
        var plugins = _temp.Aidyn(("items.json", $$"""
            [
              { "id": "aidyn:item/0x1200", "name": "Key A", "icon": "aidyn:image/0x0001", "price": 0, "kind": "Key", "keyItem": { "held": "aidyn:flag/100", "region": "aidyn:flag/101" } },
              { "id": "aidyn:item/0x1201", "name": "Key B", "icon": "aidyn:image/0x0001", "price": 0, "kind": "Key", "keyItem": { "held": "aidyn:flag/102" } },
              { "id": "aidyn:item/0x1202", "name": "Key C", "icon": "aidyn:image/0x0001", "price": 0, "kind": "Key", "keyItem": { "held": "aidyn:flag/1", "region": "aidyn:flag/0" } },
              { "id": "aidyn:item/0x0010", "name": "Ring", "icon": "aidyn:image/0x0001", "price": 5, "kind": "Ring" },
              { "id": "aidyn:loot/0x0800", "label": "Loot A", "goldMin": 0, "goldMax": 0, "armorChance": 0, "shieldChance": 0, "weaponChances": {},
                "reagentChance": 0, "reagentMin": 0, "reagentMax": 0,
                "drops": [ { "item": "aidyn:item/0x1201", "chance": 100 }, { "chance": 50 } ] },
              { "id": "aidyn:loot/0x0801", "label": "Loot B", "goldMin": 0, "goldMax": 0, "armorChance": 0, "shieldChance": 0, "weaponChances": {},
                "reagentChance": 0, "reagentMin": 0, "reagentMax": 0,
                "drops": [ { "item": "aidyn:item/0x0010", "chance": 100 } ] },
              { "id": "aidyn:shop/3", "shopkeeper": "aidyn:entity/0x0001", "stock": [ { "item": "aidyn:item/0x1200" }, { "item": "aidyn:item/0x0010" } ] },
              {
                "id": "aidyn:script/0x0100", "number": 1, "mode": "Conversation",
                "nodes": [
                  { "index": 0, "kind": "Line", "text": "", "effect": { "op": "party.addItem", "item": "aidyn:item/0x1200" } },
                  { "index": 1, "kind": "Line", "text": "", "effect": { "op": "party.takeItem", "item": "aidyn:item/0x1200" } },
                  { "index": 2, "kind": "Line", "text": "", "effect": { "op": "party.takeItem", "item": "aidyn:item/0x1201" } },
                  { "index": 3, "kind": "Line", "text": "", "effect": { "op": "party.addItem", "item": "aidyn:item/0x0010" } },
                  { "index": 4, "kind": "Line", "text": "", "effect": { "op": "party.addItem", "item": "aidyn:item/0x1202" } },
                ],
              },
              {
                "id": "aidyn:script/0x0101", "number": 2, "mode": "Conversation",
                "nodes": [ { "index": 0, "kind": "Line", "text": "", "effect": { "op": "battle.start" } } ],
              },
              {
                "id": "aidyn:script/0x0102", "number": 3, "mode": "Conversation",
                "nodes": [ { "index": 0, "kind": "Line", "text": "" } ],
              },
              {
                "id": "aidyn:chunk/0/A02", "mapSet": "aidyn:mapset/0", "row": 1, "column": 2, "terrain": "aidyn:terrain/1",
                "objects": [
                  { "type": "container", "index": 0, {{Obj}}, "item": "aidyn:item/0x1200" },
                  { "type": "container", "index": 1, {{Obj}}, "loot": "aidyn:loot/0x0800" },
                  { "type": "container", "index": 2, {{Obj}}, "loot": "aidyn:loot/0x0801", "item": "aidyn:item/0x0010" },
                  { "type": "container", "index": 3, {{Obj}}, "loot": "aidyn:loot/0x0800", "item": "aidyn:item/0x1200" },
                  { "type": "container", "index": 4, {{Obj}}, "item": "aidyn:item/0x1202" },
                  { "type": "encounter", "index": 5, {{Party}}, {{Fighters}}, "loot": "aidyn:loot/0x0800" },
                  { "type": "npc", "index": 6, {{Party}}, "loot": "aidyn:loot/0x0800", "script": "aidyn:script/0x0101" },
                  { "type": "npc", "index": 7, {{Party}}, "loot": "aidyn:loot/0x0800", "script": "aidyn:script/0x0102" },
                  { "type": "npc", "index": 8, {{Party}}, "loot": "aidyn:loot/0x0800", "script": "aidyn:script/0x0101", "flags": "Silent" },
                  { "type": "encounter", "index": 9, {{Party}}, {{Fighters}}, "loot": "aidyn:loot/0x0801" },
                ],
              },
            ]
            """));
        return QuestIndex.Build(plugins);
    }

    private static FlagUse Given(int flag, string by, int? at = null) => new(Flag(flag), Id(by), FlagAccess.Set, FlagRole.ItemGiven, at);

    [Fact]
    public void ScriptsThatAddAKeyItemGiveItsHeldAndRegionFlagsAtTheirNode()
    {
        var index = ItemIndex();
        var script = Id("aidyn:script/0x0100");

        // Node 0 adds a key item with a region. Node 1 adds a plain item, node 2 a key item whose flags are constants.
        Assert.Equal([Given(100, script.ToString(), 0), Given(101, script.ToString(), 0)], index.UsesBy(script).Where(u => u.Role == FlagRole.ItemGiven));
        Assert.Contains(Given(100, script.ToString(), 0), index.UsesOf(Flag(100)));
        Assert.Contains(new QuestEdge(script, Flag(101), FlagRole.ItemGiven, FlagAccess.Set), index.Downstream(script));
        Assert.Contains(new QuestEdge(script, Flag(101), FlagRole.ItemGiven, FlagAccess.Set), index.Upstream(Flag(101)));
        Assert.Empty(index.UsesOf(Flag(0)));
        Assert.Empty(index.UsesOf(Flag(1)));
    }

    [Fact]
    public void ScriptsThatTakeAKeyItemClearOnlyItsHeldFlag()
    {
        var index = ItemIndex();
        var script = Id("aidyn:script/0x0100");

        // Node 1 takes the key item with a region, and node 2 takes one nothing gives.
        Assert.Equal(
            [
                new FlagUse(Flag(100), script, FlagAccess.Clear, FlagRole.ItemTaken, 1),
                new FlagUse(Flag(102), script, FlagAccess.Clear, FlagRole.ItemTaken, 2),
            ],
            index.UsesBy(script).Where(u => u.Role == FlagRole.ItemTaken));
        Assert.DoesNotContain(index.UsesOf(Flag(101)), u => u.Role == FlagRole.ItemTaken);
        Assert.Contains(new QuestEdge(script, Flag(100), FlagRole.ItemTaken, FlagAccess.Clear), index.Upstream(Flag(100)));
    }

    [Fact]
    public void ContainersGiveTheKeyItemsOfTheirItemAndTheirLootTable()
    {
        var index = ItemIndex();

        // An item; a loot table, whose empty roll is skipped; both, with the table's key item before the item's.
        Assert.Equal([Given(100, "aidyn:mapobject/0/A02/0"), Given(101, "aidyn:mapobject/0/A02/0")], index.UsesBy(Id("aidyn:mapobject/0/A02/0")));
        Assert.Equal([Given(102, "aidyn:mapobject/0/A02/1")], index.UsesBy(Id("aidyn:mapobject/0/A02/1")));
        Assert.Equal(
            [Given(100, "aidyn:mapobject/0/A02/3"), Given(101, "aidyn:mapobject/0/A02/3"), Given(102, "aidyn:mapobject/0/A02/3")],
            index.UsesBy(Id("aidyn:mapobject/0/A02/3")).OrderBy(u => u.Flag.Key, StringComparer.Ordinal));
        // A plain item and plain loot give nothing, and a key item on the constant flags no use.
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A02/2")));
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A02/4")));
    }

    [Fact]
    public void EncountersAndNpcsGiveTheirLootOnlyWhenTheyAreFought()
    {
        var index = ItemIndex();
        Assert.Equal([Given(102, "aidyn:mapobject/0/A02/5")], index.UsesBy(Id("aidyn:mapobject/0/A02/5")).Where(u => u.Role == FlagRole.ItemGiven));

        // An encounter (no script): a fight. An npc whose script has a battle: a fight. One without, and a silent one: not.
        Assert.Contains(Given(102, "aidyn:mapobject/0/A02/6"), index.UsesBy(Id("aidyn:mapobject/0/A02/6")));
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A02/7")));
        Assert.Empty(index.UsesBy(Id("aidyn:mapobject/0/A02/8")));
        // A fought party with plain loot gives nothing.
        Assert.DoesNotContain(index.UsesBy(Id("aidyn:mapobject/0/A02/9")), u => u.Role == FlagRole.ItemGiven);
    }

    [Fact]
    public void ShopsGiveTheKeyItemsTheyStock()
    {
        var index = ItemIndex();

        Assert.Equal([Given(100, "aidyn:shop/3"), Given(101, "aidyn:shop/3")], index.UsesBy(Id("aidyn:shop/3")));
        Assert.Contains(new QuestEdge(Id("aidyn:shop/3"), Flag(100), FlagRole.ItemGiven, FlagAccess.Set), index.Upstream(Flag(100)));
    }

    [Fact]
    public void KeyItemRecordsListTheirHeldAndRegionFlagsAndAreListedByThem()
    {
        var index = ItemIndex();
        var item = Id("aidyn:item/0x1200");

        Assert.Equal(
            [new FlagUse(Flag(100), item, FlagAccess.Set, FlagRole.KeyItem), new FlagUse(Flag(101), item, FlagAccess.Set, FlagRole.KeyItem)],
            index.UsesBy(item));
        Assert.Contains(new FlagUse(Flag(100), item, FlagAccess.Set, FlagRole.KeyItem), index.UsesOf(Flag(100)));
        Assert.Equal([new FlagUse(Flag(102), Id("aidyn:item/0x1201"), FlagAccess.Set, FlagRole.KeyItem)], index.UsesBy(Id("aidyn:item/0x1201")));
        Assert.Contains(new QuestEdge(item, Flag(101), FlagRole.KeyItem, FlagAccess.Set), index.Downstream(item));
        // A plain item, and a key item on the constant flags, use none.
        Assert.Empty(index.UsesBy(Id("aidyn:item/0x0010")));
        Assert.Empty(index.UsesBy(Id("aidyn:item/0x1202")));
    }

    /// <summary>
    /// Entity 0x0248 is recruitable, with joined flag 90, left flag 686 and died flag 616. Entity 0x0243 is too, but has no left flag
    /// (joined 92, died 613), and entity 0x0239 isn't. Script 0x0100 adds 0x0248 at node 0, removes it at node 1, adds 0x0243 at
    /// node 2, adds 0x0239 at node 3 and removes 0x0243 at node 4; its node 5 adds 0x0248 again and node 6 0x0243.
    /// </summary>
    private QuestIndex MemberIndex()
    {
        var plugins = _temp.Aidyn(("members.json", """
            [
              { "id": "aidyn:entity/0x0248", "name": "Godric", "member": { "joined": "aidyn:flag/90", "left": "aidyn:flag/686", "died": "aidyn:flag/616", "kept": true } },
              { "id": "aidyn:entity/0x0243", "name": "Brenna", "member": { "joined": "aidyn:flag/92", "died": "aidyn:flag/613" } },
              { "id": "aidyn:entity/0x0239", "name": "Trahern" },
              {
                "id": "aidyn:script/0x0100", "number": 1, "mode": "Conversation",
                "nodes": [
                  { "index": 0, "kind": "Line", "text": "", "effect": { "op": "party.addMember", "entity": "aidyn:entity/0x0248" } },
                  { "index": 1, "kind": "Line", "text": "", "effect": { "op": "party.removeMember", "entity": "aidyn:entity/0x0248" } },
                  { "index": 2, "kind": "Line", "text": "", "effect": { "op": "party.addMember", "entity": "aidyn:entity/0x0243" } },
                  { "index": 3, "kind": "Line", "text": "", "effect": { "op": "party.addMember", "entity": "aidyn:entity/0x0239" } },
                  { "index": 4, "kind": "Line", "text": "", "effect": { "op": "party.removeMember", "entity": "aidyn:entity/0x0243" } },
                  { "index": 5, "kind": "Line", "text": "", "effect": { "op": "party.addMember", "entity": "aidyn:entity/0x0248" } },
                  { "index": 6, "kind": "Line", "text": "", "effect": { "op": "party.addMember", "entity": "aidyn:entity/0x0243" } },
                ],
              },
            ]
            """));
        return QuestIndex.Build(plugins);
    }

    private static readonly RecordId Godric = Id("aidyn:entity/0x0248");
    private static readonly RecordId Brenna = Id("aidyn:entity/0x0243");

    [Fact]
    public void ScriptsThatAddAMemberSetTheirJoinedFlagAndClearTheirLeftFlagAtTheirNode()
    {
        var index = MemberIndex();

        Assert.Equal(
            [
                new FlagUse(Flag(90), ScriptA, FlagAccess.Set, FlagRole.MemberAdded, 0),
                new FlagUse(Flag(90), ScriptA, FlagAccess.Set, FlagRole.MemberAdded, 5),
                new FlagUse(Flag(90), Godric, FlagAccess.Set, FlagRole.Member),
            ],
            index.UsesOf(Flag(90)).Where(u => u.Role is FlagRole.MemberAdded or FlagRole.Member));
        Assert.Equal(
            [
                new FlagUse(Flag(686), ScriptA, FlagAccess.Clear, FlagRole.MemberAdded, 0),
                new FlagUse(Flag(686), ScriptA, FlagAccess.Clear, FlagRole.MemberAdded, 5),
            ],
            index.UsesOf(Flag(686)).Where(u => u.Role == FlagRole.MemberAdded));
        Assert.Contains(new QuestEdge(ScriptA, Flag(90), FlagRole.MemberAdded, FlagAccess.Set), index.Downstream(ScriptA));
        Assert.Contains(new QuestEdge(ScriptA, Flag(686), FlagRole.MemberAdded, FlagAccess.Clear), index.Upstream(Flag(686)));
    }

    [Fact]
    public void ScriptsThatRemoveAMemberClearTheirJoinedFlagAndSetTheirLeftFlagAtTheirNode()
    {
        var index = MemberIndex();

        Assert.Equal([new FlagUse(Flag(90), ScriptA, FlagAccess.Clear, FlagRole.MemberRemoved, 1)],
            index.UsesOf(Flag(90)).Where(u => u.Role == FlagRole.MemberRemoved));
        Assert.Equal([new FlagUse(Flag(686), ScriptA, FlagAccess.Set, FlagRole.MemberRemoved, 1)],
            index.UsesOf(Flag(686)).Where(u => u.Role == FlagRole.MemberRemoved));
        Assert.Contains(new QuestEdge(ScriptA, Flag(686), FlagRole.MemberRemoved, FlagAccess.Set), index.Downstream(ScriptA));
        Assert.Contains(new QuestEdge(ScriptA, Flag(90), FlagRole.MemberRemoved, FlagAccess.Clear), index.Upstream(Flag(90)));
    }

    [Fact]
    public void AMemberWithNoLeftFlagOnlyUsesTheirJoinedFlagAndANonMemberUsesNone()
    {
        var index = MemberIndex();

        // Brenna: joined at nodes 2 and 6, cleared at node 4, and nothing on a left flag.
        Assert.Equal(
            [
                new FlagUse(Flag(92), ScriptA, FlagAccess.Set, FlagRole.MemberAdded, 2),
                new FlagUse(Flag(92), ScriptA, FlagAccess.Clear, FlagRole.MemberRemoved, 4),
                new FlagUse(Flag(92), ScriptA, FlagAccess.Set, FlagRole.MemberAdded, 6),
            ],
            index.UsesBy(ScriptA).Where(u => u.Flag == Flag(92)).OrderBy(u => u.At));
        // The script touches only the three flags of Godric's and Brenna's records it names: no left flag for her, nothing for Trahern at node 3.
        Assert.Equal([90, 92, 686], index.UsesBy(ScriptA).Select(u => int.Parse(u.Flag.Key)).Distinct().Order());
        Assert.DoesNotContain(index.UsesBy(ScriptA), u => u.At == 3);
    }

    [Fact]
    public void ARecruitableMembersRecordUsesItsJoinedLeftAndDiedFlagsAndBrennaHasNoLeftFlag()
    {
        var index = MemberIndex();

        Assert.Equal(
            [
                new FlagUse(Flag(90), Godric, FlagAccess.Set, FlagRole.Member),
                new FlagUse(Flag(686), Godric, FlagAccess.Set, FlagRole.Member),
                new FlagUse(Flag(616), Godric, FlagAccess.Set, FlagRole.Member),
            ],
            index.UsesBy(Godric).OrderBy(u => u.Flag == Flag(90) ? 0 : u.Flag == Flag(686) ? 1 : 2));
        Assert.Equal(
            [new FlagUse(Flag(92), Brenna, FlagAccess.Set, FlagRole.Member), new FlagUse(Flag(613), Brenna, FlagAccess.Set, FlagRole.Member)],
            index.UsesBy(Brenna).OrderBy(u => u.Flag == Flag(92) ? 0 : 1));
        Assert.Empty(index.UsesBy(Id("aidyn:entity/0x0239")));
        Assert.Contains(new FlagUse(Flag(616), Godric, FlagAccess.Set, FlagRole.Member), index.UsesOf(Flag(616)));
        Assert.Contains(new QuestEdge(Godric, Flag(90), FlagRole.Member, FlagAccess.Set), index.Upstream(Flag(90)));
        Assert.Contains(new QuestEdge(Godric, Flag(616), FlagRole.Member, FlagAccess.Set), index.Downstream(Godric));
        Assert.DoesNotContain(index.UsesOf(Flag(686)), u => u.By == Brenna);
    }

    // ---- Triggers -------------------------------------------------------------------------------

    /// <summary>An index over one plugin's triggers, with key item 0x0D03 (held 70, region 71), member 0x0248 (joined 90, left 91), and script object 0 of chunk A01, which plays script 0x0100.</summary>
    private PluginSet Triggers(string triggers) => _temp.Aidyn(("triggers.json", $$"""
        [
          { "id": "aidyn:flag/978", "label": "Met a goblin ambusher" },
          { "id": "aidyn:item/0x0D03", "name": "Horn of Kynon", "kind": "Key", "keyItem": { "held": "aidyn:flag/70", "region": "aidyn:flag/71" } },
          { "id": "aidyn:entity/0x0248", "name": "Godric", "member": { "joined": "aidyn:flag/90", "left": "aidyn:flag/91", "died": "aidyn:flag/92" } },
          { "id": "aidyn:script/0x0100", "number": 1, "mode": "Cutscene", "nodes": [] },
          { "id": "aidyn:cinematic/2", "name": "Rooughah Naming", "shots": [], "done": "aidyn:flag/590" },
          {
            "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1",
            "objects": [{ "type": "script", "index": 0, "position": [0, 0, 0], "radius": 1, "plays": "aidyn:script/0x0100", "label": "Campfire" }],
          },
          {{triggers}}
        ]
        """));

    private static readonly RecordId Trigger = Id("aidyn:trigger/0");

    [Fact]
    public void ATriggersOpsAreUsesAsAScriptNodesAre()
    {
        var index = QuestIndex.Build(Triggers("""
            { "id": "aidyn:trigger/0", "on": "battle.ended", "subject": "aidyn:flag/978",
              "if": [{ "op": "check.flag", "flag": "aidyn:flag/10", "between": { "min": 0, "max": 0 } }, { "op": "check.flag", "flag": "aidyn:flag/1" }],
              "do": [
                { "op": "flag.set", "flag": "aidyn:flag/10" },
                { "op": "flag.clear", "flag": "aidyn:flag/11" },
                { "op": "party.addItem", "item": "aidyn:item/0x0D03" },
                { "op": "party.takeItem", "item": "aidyn:item/0x0D03" },
                { "op": "party.addMember", "entity": "aidyn:entity/0x0248" },
                { "op": "party.removeMember", "entity": "aidyn:entity/0x0248" },
                { "op": "lua", "file": "aidyn:x.lua", "handler": "go", "reads": ["aidyn:flag/12"], "writes": ["aidyn:flag/13", "aidyn:item/0x0D03"] }
              ] }
            """));

        FlagUse Use(int flag, FlagAccess access, FlagRole role) => new(Flag(flag), Trigger, access, role);
        Assert.Equal(new HashSet<FlagUse>
        {
            Use(978, FlagAccess.Read, FlagRole.TriggerSubject),
            Use(10, FlagAccess.Read, FlagRole.TriggerOp),
            Use(10, FlagAccess.Set, FlagRole.TriggerOp),
            Use(11, FlagAccess.Clear, FlagRole.TriggerOp),
            Use(70, FlagAccess.Set, FlagRole.ItemGiven),
            Use(71, FlagAccess.Set, FlagRole.ItemGiven),
            Use(70, FlagAccess.Clear, FlagRole.ItemTaken),
            Use(90, FlagAccess.Set, FlagRole.MemberAdded),
            Use(91, FlagAccess.Clear, FlagRole.MemberAdded),
            Use(90, FlagAccess.Clear, FlagRole.MemberRemoved),
            Use(91, FlagAccess.Set, FlagRole.MemberRemoved),
            Use(12, FlagAccess.Read, FlagRole.Lua),
            Use(13, FlagAccess.Set, FlagRole.Lua),
            Use(70, FlagAccess.Set, FlagRole.Lua),
            Use(71, FlagAccess.Set, FlagRole.Lua),
        }, index.UsesBy(Trigger).ToHashSet());
        Assert.Contains(new QuestEdge(Flag(978), Trigger, FlagRole.TriggerSubject, FlagAccess.Read), index.Downstream(Flag(978)));
        Assert.Contains(new QuestEdge(Trigger, Flag(10), FlagRole.TriggerOp, FlagAccess.Set), index.Upstream(Flag(10)));
    }

    [Fact]
    public void ATriggerStartsTheScriptItsObjectPlaysAndPlaysItsCinematic()
    {
        var index = QuestIndex.Build(Triggers("""
            { "id": "aidyn:trigger/0", "on": "camp.started", "do": [{ "op": "script.start", "scriptObject": "aidyn:mapobject/0/A01/0" }] },
            { "id": "aidyn:trigger/1", "on": "script.ended", "do": [{ "op": "cinematic.play", "cinematic": "aidyn:cinematic/2" }] },
            { "id": "aidyn:trigger/2", "on": "camp.started", "do": [{ "op": "script.start", "scriptObject": "aidyn:mapobject/0/A01/9" }] }
            """));

        Assert.Equal([new ScriptStarter(ScriptA, Id("aidyn:mapobject/0/A01/0")), new ScriptStarter(ScriptA, Trigger)], index.StartersOf(ScriptA));
        Assert.Equal([new ScriptStarter(Id("aidyn:cinematic/2"), Id("aidyn:trigger/1"))], index.StartedBy(Id("aidyn:trigger/1")));
        Assert.Equal([new FlagUse(Flag(590), Id("aidyn:cinematic/2"), FlagAccess.Set, FlagRole.CinematicDone)], index.UsesOf(Flag(590)));
        Assert.Empty(index.StartedBy(Id("aidyn:trigger/2")));
    }

    [Fact]
    public void SparingALossSetsTheFlagTheBattleIsFoughtUnder()
    {
        var index = QuestIndex.Build(Triggers("""
            { "id": "aidyn:trigger/0", "on": "battle.lost", "subject": "aidyn:flag/978", "do": [{ "op": "battle.spare" }] },
            { "id": "aidyn:trigger/1", "on": "battle.lost", "if": [{ "op": "check.encounter", "flag": "aidyn:flag/20" }], "do": [{ "op": "battle.spare" }] },
            { "id": "aidyn:trigger/2", "on": "battle.lost", "if": [{ "op": "check.encounter", "flag": "aidyn:flag/20", "between": { "min": 0, "max": 0 } }], "do": [{ "op": "battle.spare" }] },
            { "id": "aidyn:trigger/3", "on": "battle.lost", "do": [{ "op": "battle.spare" }] }
            """));

        Assert.Equal([(978, Trigger)], Spared(978));
        Assert.Equal([(20, Id("aidyn:trigger/1"))], Spared(20));
        Assert.Contains(new FlagUse(Flag(20), Id("aidyn:trigger/2"), FlagAccess.Read, FlagRole.TriggerOp), index.UsesOf(Flag(20)));
        Assert.Empty(index.UsesBy(Id("aidyn:trigger/3")));

        IEnumerable<(int, RecordId)> Spared(int flag) =>
            index.UsesOf(Flag(flag)).Where(u => u is { Role: FlagRole.BattleSpared, Access: FlagAccess.Set }).Select(u => (flag, u.By));
    }

    [Fact]
    public void ADisabledTriggerUsesAndStartsNothing()
    {
        var index = QuestIndex.Build(Triggers("""
            { "id": "aidyn:trigger/0", "on": "battle.ended", "subject": "aidyn:flag/978", "disabled": true,
              "do": [{ "op": "flag.set", "flag": "aidyn:flag/10" }, { "op": "cinematic.play", "cinematic": "aidyn:cinematic/2" }] }
            """));

        Assert.Empty(index.UsesBy(Trigger));
        Assert.Empty(index.StartedBy(Trigger));
    }

    /// <summary>Every op with a parameter that may name a flag, so that a new one can't be left out of the index.</summary>
    public static TheoryData<string, string, bool> OpsNamingFlags()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var derived in typeof(ScriptOp).GetCustomAttributes<JsonDerivedTypeAttribute>())
        {
            foreach (var property in derived.DerivedType.GetProperties())
            {
                if (property.GetCustomAttribute<RefersToAttribute>()?.Types.Contains(RecordTypes.Flag) == true)
                    data.Add((string)derived.TypeDiscriminator!, JsonNamingPolicy.CamelCase.ConvertName(property.Name), property.PropertyType != typeof(RecordId) && property.PropertyType != typeof(RecordId?));
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(OpsNamingFlags))]
    public void EveryOpThatNamesAFlagIsAUseOfIt(string op, string parameter, bool list)
    {
        var json = $$"""{ "op": "{{op}}", "{{parameter}}": {{(list ? "[\"aidyn:flag/10\"]" : "\"aidyn:flag/10\"")}} }""";
        var does = op.StartsWith("check.", StringComparison.Ordinal) ? $"\"if\": [{json}], \"do\": []" : $"\"do\": [{json}]";
        var index = QuestIndex.Build(Triggers($$"""{ "id": "aidyn:trigger/0", "on": "battle.started", {{does}} }"""));

        Assert.Contains(index.UsesOf(Flag(10)), u => u.By == Trigger);
    }

    /// <summary>The catalog's line about a trigger says its event, what that's about and what it does, as the atlas and <c>hbht-cli flag</c> show it.</summary>
    [Fact]
    public void ATriggersSummarySaysItsEventAndWhatItsAbout()
    {
        var catalog = PluginCatalog.Build(Triggers("""
            { "id": "aidyn:trigger/0", "on": "battle.ended", "subject": "aidyn:flag/978", "do": [{ "op": "flag.set", "flag": "aidyn:flag/10" }, { "op": "party.addGold", "amount": 5 }] },
            { "id": "aidyn:trigger/1", "on": "cheat.entered", "disabled": true, "if": [{ "op": "check.name", "text": "!bingo" }], "do": [] },
            { "id": "aidyn:trigger/2", "on": "combatant.joining", "subject": "aidyn:entity/0x0248", "do": [{ "op": "credits.roll" }] }
            """));

        Assert.Equal("A battle is over, about flag 978 (Met a goblin ambusher): set flag, give gold", catalog.Find(Trigger)!.Summary);
        Assert.Equal("A cheat code is entered (“!bingo”), disabled: does nothing", catalog.Find(Id("aidyn:trigger/1"))!.Summary);
        Assert.Equal("An enemy joins a battle, about entity 0x0248 (Godric): roll the credits", catalog.Find(Id("aidyn:trigger/2"))!.Summary);
    }

    [Fact]
    public void FindTextIgnoresCaseAndKeepsScriptThenNodeOrder()
    {
        var index = Index();

        Assert.Equal([(ScriptA, 0), (ScriptB, 0)], index.FindText("lighthouse"));
        Assert.Equal([(ScriptA, 1)], index.FindText("KEY"));
        Assert.Empty(index.FindText("dragon"));
        Assert.Empty(index.FindText(""));
    }
}
