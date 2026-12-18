using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The battle's own ops (docs/systems/events.md#inside-a-battle, docs/systems/lua.md#the-api), which the base plugin's Goblin Ambush's triggers
/// are written in, as a mod's scripted fight uses them: hand-made plugins over NA 1.0's base, on the rats' battle (<see cref="TestBattles"/>),
/// in a Lua handler and as triggers' written ops.
/// </summary>
public sealed class BattleOpsTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The second member of story save A's party, whom the mod's handler heals and speaks as.</summary>
    private RecordId Hero => StorySaves.Game(PluginSet.Load([fixture.Data.Dir]), 'A').Party.Slots[1]!.Entity;

    /// <summary>The base and a mod with <paramref name="triggers"/> and, if given, its <c>fight.lua</c>, checked clean.</summary>
    private PluginSet Load(string triggers, string? lua = null)
    {
        var mod = _temp.Add("fight", ["aidyn"], ("triggers.json", triggers));
        if (lua is not null)
            TempPlugins.Lua(mod, "fight.lua", lua);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        return set;
    }

    private PluginSet Handled(RecordId hero) => Load($$"""
        [
          { "id": "fight:trigger/round", "on": "round.ended", "if": [{ "op": "check.round", "between": { "min": 1, "max": 1 } }],
            "do": [{ "op": "lua", "file": "fight:fight.lua", "handler": "round", "writes": ["{{hero}}"], "args": { "hero": "{{hero}}" } }] },
          { "id": "fight:trigger/won", "on": "battle.won", "do": [{ "op": "lua", "file": "fight:fight.lua", "handler": "won" }] },
          { "id": "fight:trigger/lost", "on": "battle.lost",
            "do": [{ "op": "lua", "file": "fight:fight.lua", "handler": "lost", "reads": ["{{hero}}"], "args": { "hero": "{{hero}}" } }] }
        ]
        """, """
        local fight = {}
        function fight.round(event) battle.heal(event.args.hero, 5) end
        function fight.won(event) battle.victoryLine('The rats scatter.') end
        function fight.lost(event)
          battle.spare(9)
          battle.hold(30)
          battle.lockLine('We live to fight again.', event.args.hero)
        end
        return fight
        """);

    [Fact]
    public void AHandlerHealsItsHeroMidBattleAndWinsWithItsOwnLine()
    {
        var hero = Hero;
        var built = TestBattles.Plain(Handled(hero));
        var zone = TestBattles.Zone(built);
        var member = Assert.Single(built.Battle.Combatants, c => c.Entity == hero);
        member.Sheet.TakeDamage(10, member);
        var hurt = member.Sheet.Hp;

        // The first round's end heals 5, and the battle's view of him is his sheet's.
        TestBattles.Turn(built, zone, _ => built.Battle.Round >= 2);
        Assert.Equal(hurt + 5, member.Sheet.Hp);

        // Won, its line is the mod's, written where the victory line would be.
        Assert.True(built.Battle.ForceWin());
        Assert.Equal("The rats scatter.", built.Battle.Lines.Shown);
        Assert.DoesNotContain(built.Battle.CombatText(Battle.Victorious), built.Battle.Log);
        Assert.Empty(built.Game.Lua.Problems);
    }

    [Fact]
    public void AHandlerSparesALossHoldsTheFieldUnderItsHerosWordsAndWakesThePartyAtNine()
    {
        var hero = Hero;
        var built = TestBattles.Plain(Handled(hero));
        var zone = TestBattles.Zone(built);
        var game = built.Game;
        var day = game.Clock.Time / Core.Calendar.GameClock.Day;
        TestBattles.Turn(built, zone, _ => true);

        built.Battle.Collapse();
        Assert.True(built.Battle.Skip());
        Assert.Equal((CombatState.DefeatWait, true, 30), (built.Battle.State, built.Battle.Spared, built.Battle.HoldFrames));
        Assert.Equal(("We live to fight again.", hero), (built.Battle.Lines.Text, built.Battle.Lines.LockedPortrait));

        // The hold is 30 frames, 60 ticks, then the fade; once faded, spared, at 9:00 the next day.
        for (var i = 0; i < 59; i++)
            built.Battle.Tick(zone);
        Assert.Equal(CombatState.DefeatWait, built.Battle.State);
        built.Battle.Tick(zone);
        Assert.Equal(CombatState.Defeat, built.Battle.State);
        for (var i = 0; i < 20_000 && !built.Battle.Over; i++)
            built.Battle.Tick(zone);
        Assert.Equal(BattleOutcome.Spared, built.Battle.Outcome);
        Assert.Equal((day + 1) * Core.Calendar.GameClock.Day + 9 * Core.Calendar.GameClock.Hour, game.Clock.Time);
        Assert.Empty(game.Lua.Problems);
    }

    [Fact]
    public void TriggersAloneWinQuietlyAndSpareALossThatFadesAtOnceAndLeavesTheClock()
    {
        var set = Load("""
            [
              { "id": "fight:trigger/won", "on": "battle.won", "do": [{ "op": "battle.victoryLine" }] },
              { "id": "fight:trigger/lost", "on": "battle.lost", "priority": 1, "do": [{ "op": "battle.spare" }] },
              { "id": "fight:trigger/after", "on": "battle.lost", "if": [{ "op": "check.outcome", "outcome": "Spared" }],
                "do": [{ "op": "message.show", "text": "Spared." }] }
            ]
            """);
        var won = TestBattles.Plain(set);
        var zone = TestBattles.Zone(won);
        TestBattles.Turn(won, zone, _ => true);
        var before = won.Battle.Log.Count;
        Assert.True(won.Battle.ForceWin());
        Assert.Equal((CombatState.Victory, before), (won.Battle.State, won.Battle.Log.Count));

        var lost = TestBattles.Plain(set);
        zone = TestBattles.Zone(lost);
        var time = lost.Game.Clock.Time;
        TestBattles.Turn(lost, zone, _ => true);
        lost.Battle.Collapse();
        Assert.True(lost.Battle.Skip());
        // No hold: the fade begins at once. A trigger after the one that spared it reads the loss as spared.
        Assert.Equal((CombatState.Defeat, true), (lost.Battle.State, lost.Battle.Fade.Fading));
        Assert.Equal("Spared.", lost.Battle.Lines.Shown);
        for (var i = 0; i < 20_000 && !lost.Battle.Over; i++)
            lost.Battle.Tick(zone);
        Assert.Equal(BattleOutcome.Spared, lost.Battle.Outcome);
        Assert.InRange(lost.Game.Clock.Time - time, 0u, Core.Calendar.GameClock.Hour);
    }

    [Fact]
    public void AHandlerAskingForABattlesOpWhereItCantRunOrForAnUndeclaredMemberChangesNothing()
    {
        var hero = Hero;
        var set = Load($$"""
            [
              { "id": "fight:trigger/won", "on": "battle.won", "do": [{ "op": "lua", "file": "fight:fight.lua", "handler": "won" }] },
              { "id": "fight:trigger/start", "on": "battle.started",
                "do": [{ "op": "lua", "file": "fight:fight.lua", "handler": "start", "args": { "hero": "{{hero}}" } }] }
            ]
            """, """
            function won(event) battle.victoryLine() battle.spare() end
            function start(event) battle.heal(event.args.hero) end
            """);
        var built = TestBattles.Plain(set);
        var zone = TestBattles.Zone(built);
        Assert.Contains(built.Game.Lua.Problems, p => p.Contains("isn't among the lua op's writes", StringComparison.Ordinal));
        TestBattles.Turn(built, zone, _ => true);
        Assert.True(built.Battle.ForceWin());

        // The spare refused, the handler did nothing: the victory line is written.
        Assert.Contains(built.Game.Lua.Problems, p => p.Contains("battle.spare runs only on battle.lost", StringComparison.Ordinal));
        Assert.Equal(built.Battle.CombatText(Battle.Victorious), built.Battle.Lines.Shown);
        Assert.False(built.Battle.Spared);
    }
}
