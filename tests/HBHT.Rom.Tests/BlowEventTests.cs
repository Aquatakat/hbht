using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// <c>blow.landing</c> and its ops (docs/systems/events.md#inside-a-battle), which the base plugin's Goblin Ambush keels Alaron over by, as a
/// mod's fight of its own uses them: hand-made plugins over NA 1.0's base, on the rats' battle (<see cref="TestBattles"/>), by triggers and by
/// a Lua handler. And that a battle plays draw for draw the same whether or not anything listens for a blow.
/// </summary>
public sealed class BlowEventTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The base and a mod of <paramref name="records"/> and, if given, its <c>brawl.lua</c>, checked clean.</summary>
    private PluginSet Load(string records, string? lua = null)
    {
        var mod = _temp.Add("brawl", ["aidyn"], ("records.json", records));
        if (lua is not null)
            TempPlugins.Lua(mod, "brawl.lua", lua);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        return set;
    }

    private static uint[] Streams(RandomStreams r) =>
        [r.Combat.Seed, r.Loot.Seed, r.World.Seed, r.Wander.Seed, r.Cosmetic.Seed, r.Twinkle.Seed, r.Animation.Seed, r.Sort.Seed];

    private static string State(Battle battle) =>
        $"{battle.State} r{battle.Round} c{battle.Current?.Slot} log {battle.Log.Count}:{battle.Lines.Text} | " + string.Join("; ", battle.Combatants.Select(c =>
            $"{c.Slot} {c.Sheet.Hp} str{c.Sheet.Stats.Modified(Stat.Strength)} h{c.HitsTaken} {c.Body.Sphere.Position} {c.Body.Heading} {c.Body.Request} {c.Flags} {c.Freed} {c.Sheet.Effects.Count}"));

    /// <summary>
    /// A mod's brawl, written once as triggers and once as a Lua handler: every rat's blow on the party takes 1 hit point, saying so, and a
    /// member keels over at the third blow that hurts them, alive. The two play tick for tick the same; the party skips its turns, so only
    /// the rats strike, until one member is down.
    /// </summary>
    [Fact]
    public void AModsBrawlByTriggersAndByLuaHoldsTheRatsToOneAHitAndKeelsAMemberOverAtTheThird()
    {
        var rat = TestBattles.Rat;
        var byTriggers = Load($$"""
            [
              { "id": "brawl:trigger/light", "on": "blow.landing",
                "if": [{ "op": "check.subjectSide", "side": "Party" }, { "op": "check.striker", "entity": "{{rat}}" }],
                "do": [{ "op": "battle.damage", "amount": 1 }] },
              { "id": "brawl:trigger/down", "on": "blow.landing",
                "if": [{ "op": "check.subjectSide", "side": "Party" }, { "op": "check.hitsTaken", "between": { "min": 2, "max": 2 } }],
                "do": [{ "op": "battle.keelOver" }] }
            ]
            """);
        var byLua = Load("""
            [
              { "id": "brawl:trigger/blow", "on": "blow.landing", "do": [{ "op": "lua", "file": "brawl:brawl.lua", "handler": "blow" }] }
            ]
            """, $$"""
            function blow(e)
              if e.side ~= 'Party' then return end
              if e.striker == '{{rat}}' and e.strikerSide == 'Enemies' and e.damage >= 1 and e.round >= 1 then battle.damage(1) end
              if e.hitsTaken == 2 then battle.keelOver() end
            end
            """);
        var a = TestBattles.Plain(byTriggers);
        var b = TestBattles.Plain(byLua);
        var (za, zb) = (TestBattles.Zone(a), TestBattles.Zone(b));
        var start = a.Battle.Combatants.Where(c => !c.Hostile).ToDictionary(c => c.Slot, c => c.Sheet.Hp);

        Combatant? down = null;
        var fell = false;
        for (var tick = 0; ; tick++)
        {
            Assert.True(tick < 100_000, "No member keeled over.");
            Assert.Equal(State(a.Battle), State(b.Battle));
            Assert.Equal(Streams(a.Game.Random), Streams(b.Game.Random));
            down ??= a.Battle.Combatants.FirstOrDefault(c => !c.Hostile && c.HitsTaken == 3);
            fell |= down?.Body.Playing == Battle.DeathRequest;
            if (a.Battle.Current is { Controlled: false } && a.Battle.State == CombatState.Turn && !a.Battle.Fade.Fading && a.Battle.Lines.Hold is null)
            {
                // Once a member is down and the blow has landed, the next turn is someone else's.
                if (down is not null)
                    break;
                Assert.True(a.Battle.Skip());
                Assert.True(b.Battle.Skip());
            }
            else
            {
                a.Battle.Tick(za);
                b.Battle.Tick(zb);
            }
        }

        // Every blow on the party took 1, and the third on the one it downed keeled them over: Strength 0, unable, alive, its fall played.
        foreach (var member in a.Battle.Combatants.Where(c => !c.Hostile))
            Assert.Equal(start[member.Slot] - member.HitsTaken, member.Sheet.Hp);
        Assert.Equal(0, down.Sheet.Stats.Modified(Stat.Strength));
        Assert.False(down.Active);
        Assert.False(down.Sheet.IsDead);
        Assert.True(fell);
        Assert.NotEqual(a.Battle.Current, down);
        Assert.Contains(a.Battle.Log, line => line == $"{down.Sheet.Name} loses 1 hit point");
        Assert.Empty(b.Game.Lua.Problems);
        Assert.Empty(a.Battle.Problems);
    }

    /// <summary>
    /// The rats' battle played three times from one seed, the party skipping its turns until a rat has hurt one of it and then fighting by the
    /// AI, so blows land both ways: with nothing on
    /// <c>blow.landing</c> (the base plugin's ambush triggers switched off), with the base plugin as imported (whose triggers on it are about
    /// Alaron in the Goblin Ambush, and never hold here), and with a mod whose trigger reads the blow's conditions and whose Lua handler reads
    /// the event, each setting a flag. Every stream and every combatant the same tick for tick.
    /// </summary>
    [Fact]
    public void ABattlePlaysTheSameTickForTickWhetherOrNotABlowIsListenedFor()
    {
        var plain = PluginSet.Load([fixture.Data.Dir]);
        var ambush = plain.All<TriggerRecord>(RecordTypes.Trigger).Where(t => t.On == BattleEvents.BlowLanding).ToList();
        Assert.Equal(2, ambush.Count);
        var unheard = Load($"[{string.Join(", ", ambush.Select(t => $$"""{ "patch": "{{t.Id}}", "disabled": true }"""))}]");
        var heard = Load("""
            [
              { "id": "brawl:flag/0" }, { "id": "brawl:flag/1" },
              { "id": "brawl:trigger/seen", "on": "blow.landing",
                "if": [{ "op": "check.damage", "between": { "min": 1, "max": 255 } }, { "op": "check.hitsTaken", "between": { "min": 0, "max": 99 } },
                  { "op": "check.striker", "entity": "aidyn:entity/0x026E", "between": { "min": 0, "max": 1 } },
                  { "op": "check.encounter", "flag": "aidyn:flag/978", "between": { "min": 0, "max": 0 } }],
                "do": [{ "op": "flag.set", "flag": "brawl:flag/0" }] },
              { "id": "brawl:trigger/read", "on": "blow.landing",
                "do": [{ "op": "lua", "file": "brawl:brawl.lua", "handler": "read", "writes": ["brawl:flag/1"] }] }
            ]
            """, """
            function read(e)
              local said = string.format('%s %s %s %d %d %s', e.subject, e.side, e.striker, e.damage, e.hitsTaken, e.spell or '-')
              if #said > 0 then flag.set('brawl:flag/1') end
            end
            """);
        var battles = new[] { TestBattles.Plain(unheard), TestBattles.Plain(plain), TestBattles.Plain(heard) };
        var zones = battles.Select(TestBattles.Zone).ToArray();
        Assert.False(battles[0].Game.Triggers.Heard(BattleEvents.BlowLanding));
        Assert.True(battles[1].Game.Triggers.Heard(BattleEvents.BlowLanding));
        var a = battles[0].Battle;
        var handed = false;
        for (var tick = 0; !a.Over; tick++)
        {
            Assert.True(tick < 200_000, "The battle never ended.");
            Same();
            if (a.Current is { Controlled: false } && a.State == CombatState.Turn && !a.Fade.Fading && a.Lines.Hold is null)
            {
                // The party skips its turns until a rat has hurt one of it, and then fights.
                if (!handed && !a.Combatants.Any(c => !c.Hostile && c.HitsTaken > 0))
                {
                    foreach (var built in battles)
                        Assert.True(built.Battle.Skip());
                    continue;
                }
                if (!handed)
                {
                    foreach (var built in battles)
                    {
                        foreach (var member in built.Battle.Combatants.Where(c => !c.Hostile))
                            Assert.True(built.Battle.PlayByAi(member));
                    }
                    handed = true;
                    continue;
                }
                if (a.Round >= 20)
                {
                    foreach (var built in battles)
                        Assert.True(built.Battle.ForceWin());
                    continue;
                }
            }
            for (var i = 0; i < battles.Length; i++)
                battles[i].Battle.Tick(zones[i]);
        }
        Same();
        Assert.All(battles, built => Assert.True(built.Battle.Over));
        // Blows landed both ways, and the mod heard them.
        Assert.Contains(a.Combatants, c => c.Hostile && c.HitsTaken > 0);
        Assert.Contains(a.Combatants, c => !c.Hostile && c.HitsTaken > 0);
        Assert.True(battles[2].Game.Flags.IsSet(RecordId.Parse("brawl:flag/0")));
        Assert.True(battles[2].Game.Flags.IsSet(RecordId.Parse("brawl:flag/1")));
        Assert.Empty(battles[2].Game.Lua.Problems);

        void Same()
        {
            for (var i = 1; i < battles.Length; i++)
            {
                Assert.Equal(Streams(battles[0].Game.Random), Streams(battles[i].Game.Random));
                Assert.Equal(State(battles[0].Battle), State(battles[i].Battle));
                Assert.Equal(battles[0].Game.Party.Gold, battles[i].Game.Party.Gold);
            }
        }
    }
}
