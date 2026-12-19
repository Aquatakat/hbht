using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The events inside a battle (docs/systems/events.md#inside-a-battle) as a modder uses them: hand-made plugins over NA 1.0's base,
/// on the rats' battle (<see cref="TestBattles"/>). And that a battle with a trigger listening plays draw for draw as one without.
/// </summary>
public sealed class BattleEventTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId ModFlag(int n) => RecordId.Parse($"watch:flag/{n}");

    /// <summary>The base and a mod of the triggers given, with a flag of its own for each battle event, checked.</summary>
    private PluginSet Load(string triggers)
    {
        var flags = string.Join(", ", Enumerable.Range(0, BattleEvents.All.Count).Select(n => $$"""{ "id": "watch:flag/{{n}}" }"""));
        var mod = _temp.Add("watch", ["aidyn"], ("flags.json", $"[{flags}]"), ("triggers.json", triggers));
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        return set;
    }

    /// <summary>Skips every turn the party plays until <paramref name="until"/> holds on one; the AI's turns play.</summary>
    private static Combatant SkipUntil(TestBattles.Built built, Core.Chunks.ZoneEngine zone, Func<Battle, bool> until) =>
        TestBattles.Turn(built, zone, _ => until(built.Battle));

    /// <summary>Plays on until the battle has left.</summary>
    private static void ToTheEnd(TestBattles.Built built, Core.Chunks.ZoneEngine zone)
    {
        for (var i = 0; i < 20_000 && !built.Battle.Over; i++)
            built.Battle.Tick(zone);
        Assert.True(built.Battle.Over);
    }

    [Fact]
    public void ATriggerSetsAFlagWhenANamedEnemyFallsAndNotWhenAMemberDoes()
    {
        var set = Load("""
            [
              { "id": "watch:trigger/rat", "on": "combatant.died", "subject": "aidyn:entity/0x026E",
                "do": [{ "op": "flag.set", "flag": "watch:flag/1" }] },
              { "id": "watch:trigger/member", "on": "combatant.died",
                "if": [{ "op": "check.subjectSide", "side": "Party" }], "do": [{ "op": "flag.set", "flag": "watch:flag/2" }] },
              { "id": "watch:trigger/two", "on": "combatant.died",
                "if": [{ "op": "check.enemy", "entity": "aidyn:entity/0x026E", "between": { "min": 0, "max": 0 } }],
                "do": [{ "op": "flag.set", "flag": "watch:flag/3" }] }
            ]
            """);
        var built = TestBattles.Plain(set);
        var zone = TestBattles.Zone(built);
        Assert.False(built.Game.Flags.IsSet(ModFlag(1)));

        SkipUntil(built, zone, _ => true);
        Assert.True(built.Battle.ForceWin());

        Assert.True(built.Game.Flags.IsSet(ModFlag(1)));
        Assert.False(built.Game.Flags.IsSet(ModFlag(2)));
        // The last rat's death leaves none standing.
        Assert.True(built.Game.Flags.IsSet(ModFlag(3)));
        Assert.Empty(built.Battle.Problems);
    }

    [Fact]
    public void ATriggerOnTheBattlesStartFiresOnceAndItsMessageTakesTheLogBox()
    {
        var set = Load("""
            [{ "id": "watch:trigger/start", "on": "battle.started", "if": [{ "op": "check.enemy", "entity": "aidyn:entity/0x026E", "between": { "min": 1 } }],
               "do": [{ "op": "party.addGold", "amount": 1 }, { "op": "message.show", "text": "Rats!" }] }]
            """);
        var game = StorySaves.Game(set, 'A');
        var gold = game.Party.Gold;

        var built = TestBattles.Plain(set);
        var zone = TestBattles.Zone(built);

        Assert.Equal(gold + 1, built.Game.Party.Gold);
        Assert.Equal("Rats!", built.Battle.Lines.Shown);
        SkipUntil(built, zone, b => b.Round >= 2);
        Assert.Equal(gold + 1, built.Game.Party.Gold);
    }

    [Fact]
    public void ATriggerCountsRoundsWithAFlagEach()
    {
        var set = Load($"[{string.Join(", ", Enumerable.Range(1, 3).Select(n => $$"""
            { "id": "watch:trigger/round{{n}}", "on": "round.ended", "if": [{ "op": "check.round", "between": { "min": {{n}}, "max": {{n}} } }],
              "do": [{ "op": "flag.set", "flag": "watch:flag/{{n}}" }] }
            """))}]");
        var built = TestBattles.Plain(set);
        var zone = TestBattles.Zone(built);

        SkipUntil(built, zone, b => b.Round == 3);

        Assert.True(built.Game.Flags.IsSet(ModFlag(1)));
        Assert.True(built.Game.Flags.IsSet(ModFlag(2)));
        Assert.False(built.Game.Flags.IsSet(ModFlag(3)));
    }

    [Fact]
    public void ATriggerActsOnAWinAndNotOnAFlight()
    {
        var set = Load("""
            [
              { "id": "watch:trigger/won", "on": "battle.won", "if": [{ "op": "check.outcome", "outcome": "Won" }], "do": [{ "op": "flag.set", "flag": "watch:flag/1" }] },
              { "id": "watch:trigger/fled", "on": "battle.fled", "do": [{ "op": "flag.set", "flag": "watch:flag/2" }] }
            ]
            """);
        var won = TestBattles.Plain(set);
        var zone = TestBattles.Zone(won);
        SkipUntil(won, zone, _ => true);
        Assert.True(won.Battle.ForceWin());
        Assert.True(won.Game.Flags.IsSet(ModFlag(1)));
        ToTheEnd(won, zone);
        Assert.Equal(BattleOutcome.Won, won.Battle.Outcome);
        Assert.False(won.Game.Flags.IsSet(ModFlag(2)));

        var fled = TestBattles.Plain(set);
        zone = TestBattles.Zone(fled);
        SkipUntil(fled, zone, _ => true);
        Assert.True(fled.Battle.CanFlee);
        Assert.True(fled.Battle.Pause());
        fled.Battle.Unpause(flee: true);
        Assert.Equal(BattleOutcome.Fled, fled.Battle.Outcome);
        Assert.True(fled.Game.Flags.IsSet(ModFlag(2)));
        Assert.False(fled.Game.Flags.IsSet(ModFlag(1)));
    }

    [Fact]
    public void ALossIsToldFromASparedOne()
    {
        var set = Load("""
            [
              { "id": "watch:trigger/lost", "on": "battle.lost", "if": [{ "op": "check.outcome", "outcome": "Lost" }], "do": [{ "op": "flag.set", "flag": "watch:flag/1" }] },
              { "id": "watch:trigger/spared", "on": "battle.lost", "if": [{ "op": "check.outcome", "outcome": "Spared" }], "do": [{ "op": "flag.set", "flag": "watch:flag/2" }] }
            ]
            """);
        var built = TestBattles.Plain(set);
        var zone = TestBattles.Zone(built);
        SkipUntil(built, zone, _ => true);
        built.Battle.Collapse();
        Assert.True(built.Battle.Skip());
        Assert.True(built.Game.Flags.IsSet(ModFlag(1)));
        Assert.False(built.Game.Flags.IsSet(ModFlag(2)));
    }

    [Fact]
    public void AHigherPriorityTriggerGoesFirstOnABattleEvent()
    {
        // The later sets the flag the earlier clears: which goes first decides what's left.
        var set = Load("""
            [
              { "id": "watch:trigger/a", "on": "battle.started", "do": [{ "op": "flag.clear", "flag": "watch:flag/1" }] },
              { "id": "watch:trigger/b", "on": "battle.started", "priority": 5, "do": [{ "op": "flag.set", "flag": "watch:flag/1" }] }
            ]
            """);
        var built = TestBattles.Plain(set);
        Assert.False(built.Game.Flags.IsSet(ModFlag(1)));
    }

    [Fact]
    public void AnOpThatWouldChangeTheBattleIsALoadProblemNamingTheModAndIsPassedOver()
    {
        var mod = _temp.Add("watch", ["aidyn"], ("triggers.json", """
            [{ "id": "watch:trigger/start", "on": "battle.started",
               "do": [{ "op": "party.heal", "member": "aidyn:entity/0x0099" }, { "op": "script.start", "scriptObject": "aidyn:mapobject/0/I08/7" }] }]
            """));
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var problems = set.ValidateHeld(unread: false).Problems;
        var heal = Assert.Single(problems, p => p.Path == "do[0]");
        Assert.Equal(("watch:trigger/start", "watch"), (heal.Record.ToString(), heal.Plugin));
        Assert.Contains("party.heal can't run on battle.started, inside a battle", heal.Message, StringComparison.Ordinal);
        Assert.Contains(problems, p => p.Path == "do[1]" && p.Plugin == "watch");

        var built = TestBattles.Plain(set);
        Assert.Equal(2, built.Game.Triggers.Problems.Count(p => p.StartsWith("watch:trigger/start", StringComparison.Ordinal)));
        Assert.Equal(2, built.Battle.Problems.Count(p => p.Contains("is passed over", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The rats' battle played twice from one seed, with and without a mod whose triggers set a flag on every battle event, the party skipping
    /// its turns for three rounds and then routing the rats: every random stream and every combatant's state the same tick for tick.
    /// </summary>
    [Fact]
    public void ABattlePlaysTheSameTickForTickWithATriggerListening()
    {
        var plain = PluginSet.Load([fixture.Data.Dir]);
        var heard = Load($"[{string.Join(", ", Core.Events.GameEvents.InBattle.Select((e, i) => $$"""
            { "id": "watch:trigger/{{i}}", "on": "{{e}}", "do": [{ "op": "flag.set", "flag": "watch:flag/{{i}}" }] }
            """))}]");
        var a = TestBattles.Plain(plain);
        var b = TestBattles.Plain(heard);
        var (za, zb) = (TestBattles.Zone(a), TestBattles.Zone(b));
        var ticks = 0;
        var routed = false;

        Same();
        while (!a.Battle.Over)
        {
            Assert.True(++ticks < 100_000, "The battle never ended.");
            if (a.Battle.Current is { Controlled: false } && a.Battle.State == CombatState.Turn && !a.Battle.Fade.Fading && a.Battle.Lines.Hold is null)
            {
                if (a.Battle.Round >= 4 && !routed)
                {
                    Assert.True(a.Battle.ForceWin());
                    Assert.True(b.Battle.ForceWin());
                    routed = true;
                }
                else
                {
                    Assert.True(a.Battle.Skip());
                    Assert.True(b.Battle.Skip());
                }
            }
            else
            {
                a.Battle.Tick(za);
                b.Battle.Tick(zb);
            }
            Same();
        }
        Assert.True(b.Battle.Over);
        Assert.Equal(BattleOutcome.Won, b.Battle.Outcome);
        // Every event but a loss, a flight, a touch and an aura's went off in the one with the triggers (no one in the rats' battle has an
        // aura or a touch), and a blow landing if one hurt anyone.
        var fired = Core.Events.GameEvents.InBattle.Select((e, i) => (e, b.Game.Flags.IsSet(ModFlag(i)))).ToList();
        var hurt = b.Battle.Combatants.Any(c => c.HitsTaken > 0);
        Assert.Equal(Core.Events.GameEvents.InBattle.Select(e => (e, e == BattleEvents.BlowLanding ? hurt
            : e is not (BattleEvents.Lost or BattleEvents.Fled or BattleEvents.Touching or BattleEvents.AuraOverwhelming))), fired);

        void Same()
        {
            Assert.Equal(Streams(a.Game.Random), Streams(b.Game.Random));
            Assert.Equal((a.Battle.State, a.Battle.Round, a.Battle.Current?.Slot, a.Battle.Log.Count, a.Battle.Lines.Text),
                (b.Battle.State, b.Battle.Round, b.Battle.Current?.Slot, b.Battle.Log.Count, b.Battle.Lines.Text));
            Assert.Equal(Bodies(a.Battle), Bodies(b.Battle));
            Assert.Equal(a.Game.Party.Gold, b.Game.Party.Gold);
        }
    }

    private static uint[] Streams(RandomStreams r) =>
        [r.Combat.Seed, r.Loot.Seed, r.World.Seed, r.Wander.Seed, r.Cosmetic.Seed, r.Twinkle.Seed, r.Animation.Seed, r.Sort.Seed];

    private static string Bodies(Battle battle) => string.Join("; ", battle.Combatants.Select(c =>
        $"{c.Slot} {c.Sheet.Hp} {c.Body.Sphere.Position} {c.Body.Heading} {c.Body.Request} {c.Flags} {c.Freed} {c.Sheet.Effects.Count}"));
}
