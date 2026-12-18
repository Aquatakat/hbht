using HBHT.Core.Lua;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// The Lua host's API (docs/systems/lua.md#the-api): a handler reads and changes the game only through the ops a trigger runs, only where
/// its op's place allows them, and only the records its op declares; what it asks for is handed back when it returns, all of it or, if
/// it failed, none; and it reads its own writes as it goes.
/// </summary>
public sealed class LuaApiTests : IDisposable
{
    private readonly LuaTestHost _lua = new();

    private static readonly RecordId Sword = RecordId.Hex(RecordTypes.Item, 0x073A);
    private static readonly RecordId Derived = Ids.Flag(5);

    public void Dispose() => _lua.Dispose();

    [Fact]
    public void AHandlersOpsComeBackInOrderWhenItReturns()
    {
        _lua.World.Gold = 10;
        var result = _lua.Run("""
            flag.set('aidyn:flag/2')
            party.addGold(5)
            party.addItem('aidyn:item/0x073A')
            message.show('Well done.')
            flag.clear('aidyn:flag/2')
            party.takeGold(3)
            """, writes: [Ids.Flag(2), Sword]);

        Assert.True(result.Completed, result.Problem);
        Assert.Equal<ScriptOp>([new ScriptOp.FlagSet(Ids.Flag(2)), new ScriptOp.PartyAddGold(5), new ScriptOp.PartyAddItem(Sword),
            new ScriptOp.MessageShow("Well done."), new ScriptOp.FlagClear(Ids.Flag(2)), new ScriptOp.PartyTakeGold(3)], result.Ops);
        // Nothing has happened yet: the caller carries them out.
        Assert.False(_lua.Flags.IsSet(Ids.Flag(2)));
        Assert.Equal(10u, _lua.World.Gold);
    }

    [Fact]
    public void AHandlerReadsItsOwnWrites()
    {
        _lua.World.Gold = 10;
        _lua.World.Items.Add(Sword);
        Assert.Equal("false true true 10 15 15 1 2 0 false", _lua.Print("""
            local before = flag.isSet('aidyn:flag/2')
            flag.set('aidyn:flag/2')
            local gold = party.gold()
            party.addGold(5)
            local more = party.gold()
            party.takeGold(100)
            local count = party.itemCount('aidyn:item/0x073A')
            party.addItem('aidyn:item/0x073A')
            local two = party.itemCount('aidyn:item/0x073A')
            party.takeItem('aidyn:item/0x073A') party.takeItem('aidyn:item/0x073A') party.takeItem('aidyn:item/0x073A')
            print(before, flag.isSet('aidyn:flag/2'), flag.isSet('aidyn:flag/1'), gold, more, party.gold(), count, two,
              party.itemCount('aidyn:item/0x073A'), party.hasItem('aidyn:item/0x073A'))
            """, writes: [Ids.Flag(2), Sword], reads: [Ids.Flag(1)]).Replace('\t', ' '));
    }

    [Fact]
    public void AFailedHandlerAsksForNothing()
    {
        var result = _lua.Run("flag.set('aidyn:flag/2') party.addGold(5) error('changed my mind')", writes: [Ids.Flag(2)]);
        Assert.False(result.Completed);
        Assert.Empty(result.Ops);
        Assert.Contains("changed my mind; it changed nothing.", result.Problem, StringComparison.Ordinal);

        var spent = _lua.Run("flag.set('aidyn:flag/2') while true do end", writes: [Ids.Flag(2)]);
        Assert.Empty(spent.Ops);
    }

    [Theory]
    [InlineData("flag.isSet('aidyn:flag/3')", "aidyn:flag/3 isn't among the lua op's reads or writes")]
    [InlineData("flag.set('aidyn:flag/1')", "aidyn:flag/1 isn't among the lua op's writes")]
    [InlineData("party.hasItem('aidyn:item/0x0001')", "aidyn:item/0x0001 isn't among the lua op's reads or writes")]
    [InlineData("party.addItem('aidyn:item/0x073A')", "aidyn:item/0x073A isn't among the lua op's writes")]
    [InlineData("flag.set('aidyn:item/0x073A')", "a flag's ID expected, got aidyn:item/0x073A")]
    [InlineData("flag.set(2)", "a flag's ID expected, got number")]
    [InlineData("flag.set('flag 2')", "isn't a record ID")]
    [InlineData("party.addGold(2.5)", "a whole number expected, got 2.5")]
    [InlineData("party.addGold(-1)", "an amount from 0 to")]
    [InlineData("party.takeGold('lots')", "number expected, got string")]
    public void AHandlerTouchesOnlyWhatItsOpDeclares(string body, string message)
    {
        var result = _lua.Run(body, reads: [Ids.Flag(1)]);
        Assert.False(result.Completed);
        Assert.Contains(message, result.Problem, StringComparison.Ordinal);
        Assert.StartsWith("t: ", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatAHandlerMayDoIsWhatAnOpWhereItIsMay()
    {
        RecordId[] writes = [Ids.Flag(2), Sword];
        // A node's effect: no message, which is a trigger's.
        Assert.True(_lua.Run("flag.set('aidyn:flag/2')", new LuaCall(OpUse.Effect), writes: writes).Completed);
        Assert.Contains("message.show can't run in a node's effect",
            _lua.Run("message.show('hi')", new LuaCall(OpUse.Effect)).Problem, StringComparison.Ordinal);
        // A condition or a setup only reads.
        Assert.Contains("flag.set can't run in a node's condition",
            _lua.Run("flag.set('aidyn:flag/2')", new LuaCall(OpUse.Condition), writes: writes).Problem, StringComparison.Ordinal);
        Assert.Contains("party.addGold can't run in a trigger's if on battle.won",
            _lua.Run("party.addGold(1)", new LuaCall(OpUse.Condition, BattleEvents.Won)).Problem, StringComparison.Ordinal);
        Assert.Contains("flag.set can't run in a node's setup",
            _lua.Run("flag.set('aidyn:flag/2')", new LuaCall(OpUse.Setup), writes: writes).Problem, StringComparison.Ordinal);
        // Inside a battle, only what changes nothing the battle plays with, as for a trigger's own ops.
        var inBattle = new LuaCall(OpUse.Trigger, BattleEvents.CombatantDied);
        Assert.True(_lua.Run("party.addGold(1) party.addItem('aidyn:item/0x073A') message.show('x')", inBattle, writes: writes).Completed);
        Assert.Contains("party.takeItem can't run in a trigger's do on combatant.died, inside a battle: it would change what the battle plays with",
            _lua.Run("party.takeItem('aidyn:item/0x073A')", inBattle, writes: writes).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ADerivedFlagTakesNoWriteAsTheOpFindsAndReadsAsTheNetworkHasIt()
    {
        var flags = new Flags.FlagNetwork([
            new FlagRecord(Ids.Flag(0)), new FlagRecord(Ids.Flag(1), Initial: true), new FlagRecord(Ids.Flag(2)),
            new FlagRecord(Derived, Formula: new FlagFormula(FlagFormulaKind.Logic, FlagOperation.Not, 0, [Ids.Flag(2)])),
            new FlagRecord(Ids.Flag(9)),
        ], Ids.Flag(9));
        var host = new LuaHost(_lua.Set, _lua.World, flags, new Lcg());
        var printed = new List<string>();
        host.Output = printed.Add;
        var op = _lua.Op("flag.set('aidyn:flag/5') flag.set('aidyn:flag/2') print(flag.isSet('aidyn:flag/5'), flag.isSet('aidyn:flag/2'))",
            writes: [Derived, Ids.Flag(2)]);
        var result = host.Run(op, new LuaCall(OpUse.Trigger));
        Assert.True(result.Completed, result.Problem);
        // Set while the handler runs, flag 2 reads set; the derived flag, which no write changes, reads as the network had it.
        Assert.Equal(["true\ttrue"], printed);
    }

    [Fact]
    public void AConditionsValueIsWhatTheHandlerReturns()
    {
        int Value(string body) => _lua.Run(body, new LuaCall(OpUse.Condition)).Value;
        Assert.Equal(1, Value("return true"));
        Assert.Equal(0, Value("return false"));
        Assert.Equal(0, Value("return nil"));
        Assert.Equal(7, Value("return 7"));
        Assert.Equal(-2, Value("return -2"));
        var half = _lua.Run("return 0.5", new LuaCall(OpUse.Condition));
        Assert.Equal(0, half.Value);
        Assert.Contains("isn't a whole number", half.Problem, StringComparison.Ordinal);
        Assert.Contains("a condition is true, false, nil or a whole number", _lua.Run("return 'yes'", new LuaCall(OpUse.Condition)).Problem,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AHandlerIsGivenWhatItsOpRunsOn()
    {
        var call = new LuaCall(OpUse.Trigger, BattleEvents.CombatantDied, RecordId.Hex(RecordTypes.Entity, 0x026E), 3, BattleOutcome.None, BattleSide.Enemies);
        Assert.True(_lua.Run("print(e.place, e.event, e.subject, e.round, e.side, e.outcome, e.script)", call).Completed);
        Assert.Equal("trigger\tcombatant.died\taidyn:entity/0x026E\t3\tEnemies\tnil\tnil", _lua.Printed[^1]);
        Assert.True(_lua.Run("print(e.place, e.event, e.script, e.node)", new LuaCall(OpUse.Effect, Script: Ids.Script(0x0400), Node: 4)).Completed);
        Assert.Equal("effect\tnil\taidyn:script/0x0400\t4", _lua.Printed[^1]);
    }

    [Fact]
    public void AScriptsLuaEffectAndConditionRunOnItsNodes()
    {
        var condition = _lua.Op("return party.gold() >= 5");
        var effect = _lua.Op("party.takeGold(5) flag.set('aidyn:flag/2')", writes: [Ids.Flag(2)]);
        var script = new ScriptRecord(Ids.Script(0x0400), 1, ScriptMode.Conversation, [
            new ScriptNode(0, ScriptNodeKind.If, Condition: condition, Links: [1, 2]),
            new ScriptNode(1, ScriptNodeKind.Line, "Paid.", Effect: effect),
            new ScriptNode(2, ScriptNodeKind.Line, "Too poor."),
        ]);
        _lua.World.Gold = 7;
        var runner = new ScriptRunner(script, _lua.Flags, _lua.World, new ScriptRunnerTests.Host(), new Lcg(), _ => null, lua: _lua.Host);
        runner.Start();
        Assert.Equal("Paid.", runner.Page!.Line.Text);
        runner.Continue();
        Assert.Equal(ScriptStatus.Ended, runner.Status);
        Assert.Equal(2u, _lua.World.Gold);
        Assert.True(_lua.Flags.IsSet(Ids.Flag(2)));
        Assert.Empty(_lua.Host.Problems);
    }
}
