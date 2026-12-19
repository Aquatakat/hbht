using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The pieces the Shadow's rules were taken apart into (docs/systems/combat.md#the-special-battles, docs/systems/events.md#inside-a-battle),
/// as a mod's boss of its own uses them: an entity's aura and touch, and <c>combatant.joining</c>, <c>round.ending</c>,
/// <c>combatant.touching</c>, <c>aura.overwhelming</c> and <c>battle.ending</c> with <c>battle.aura</c>, <c>battle.interrupt</c>,
/// <c>battle.seek</c> and the <c>character.*</c> raises, by triggers and by Lua, over NA 1.0's base on story save A's party
/// (<see cref="TestBattles"/>). And that a battle plays draw for draw the same whether or not anything listens on the new events.
/// </summary>
public sealed class PresenceTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Lich = RecordId.Parse("lich:entity/lich"), Merged = RecordId.Parse("lich:flag/merged"),
        Overwhelmed = RecordId.Parse("lich:flag/overwhelmed"), Charmed = RecordId.Parse("lich:flag/charmed");

    /// <summary>A weapon skill the leader in the save is poor at, Missile, and the mod's own spell.</summary>
    private static readonly RecordId Weak = RecordId.Decimal(RecordTypes.WeaponSkill, 3), Spell = RecordId.Parse("lich:spell/chill");

    /// <summary>
    /// The mod: a lich, a giant rat's sheet and body under its own key, with an aura of 6 that harms all but animals, saying so; a touch on
    /// the party's leader. Its rules are <paramref name="rules"/>, triggers (with a
    /// <c>lich.lua</c> of <paramref name="lua"/> if given).
    /// </summary>
    private PluginSet Load(RecordId leader, string rules, string? lua = null)
    {
        var rat = fixture.Data.Set.Get<EntityRecord>(TestBattles.Rat);
        var lich = JsonNode.Parse(JsonSerializer.Serialize(rat with { Id = Lich, Name = "Lich" }, PluginJson.Options))!.AsObject();
        lich["combat"] = JsonNode.Parse($$"""
            {
              "aura": { "radius": 6, "says": "%s is chilled by the Lich", "harms": { "notCategories": ["Natural"] } },
              "touches": { "entity": "{{leader}}", "reach": 0.5 }
            }
            """);
        var chill = JsonSerializer.Serialize(fixture.Data.Set.Get<SpellRecord>(RecordId.Hex(RecordTypes.Spell, 0x0300)) with { Id = Spell }, PluginJson.Options);
        var mod = _temp.Add("lich", ["aidyn"], ("entities.json", $"[{lich.ToJsonString()}]"), ("spells.json", $"[{chill}]"),
            ("records.json", $$"""[{ "id": "{{Merged}}" }, { "id": "{{Overwhelmed}}" }, { "id": "{{Charmed}}" }, {{rules}}]"""));
        if (lua is not null)
            TempPlugins.Lua(mod, "lich.lua", lua);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        return set;
    }

    /// <summary>The lich's rules as triggers: quick and set at the leader while the party is charmed (a flag of its own); its aura at the first two rounds' ends, gone at the third; a touch ends the battle at once, and as it does the leader gains Strength, protection, a skill and a spell; an aura about to fell someone is only noted.</summary>
    private static string Triggers(RecordId leader) => $$"""
        { "id": "lich:trigger/join", "on": "combatant.joining", "subject": "{{Lich}}", "if": [{ "op": "check.flag", "flag": "{{Charmed}}" }],
          "do": [{ "op": "character.raiseStat", "stat": "aidyn:stat/2", "to": 25 }, { "op": "battle.seek", "target": "{{leader}}" }] },
        { "id": "lich:trigger/aura", "on": "round.ending",
          "if": [{ "op": "check.enemy", "entity": "{{Lich}}" }, { "op": "check.round", "between": { "min": 1, "max": 2 } }],
          "do": [{ "op": "battle.aura", "entity": "{{Lich}}" }] },
        { "id": "lich:trigger/fade", "on": "round.ending",
          "if": [{ "op": "check.enemy", "entity": "{{Lich}}" }, { "op": "check.round", "between": { "min": 3 } }],
          "do": [{ "op": "battle.interrupt", "entity": "{{Lich}}", "text": "The Lich fades", "frames": 30 }] },
        { "id": "lich:trigger/touch", "on": "combatant.touching", "subject": "{{Lich}}",
          "do": [{ "op": "battle.interrupt", "entity": "{{Lich}}" }] },
        { "id": "lich:trigger/merge", "on": "battle.ending",
          "if": [{ "op": "check.outcome", "outcome": "Interrupted" }, { "op": "check.flag", "flag": "{{Charmed}}" }, { "op": "check.enemy", "entity": "{{Lich}}" }],
          "do": [{ "op": "character.raiseStat", "stat": "aidyn:stat/4", "by": 2 }, { "op": "character.raiseProtection", "entity": "{{leader}}", "by": 1 },
            { "op": "character.raiseSkill", "skill": "{{Weak}}", "to": 9 }, { "op": "character.raiseSpell", "spell": "{{Spell}}", "to": 4 },
            { "op": "flag.set", "flag": "{{Merged}}" }] },
        { "id": "lich:trigger/overwhelm", "on": "aura.overwhelming", "subject": "{{Lich}}", "do": [{ "op": "flag.set", "flag": "{{Overwhelmed}}" }] }
        """;

    /// <summary>The same rules as one Lua handler on each event.</summary>
    private static string Handlers(RecordId leader) => $$"""
        { "id": "lich:trigger/join", "on": "combatant.joining", "subject": "{{Lich}}",
          "do": [{ "op": "lua", "file": "lich:lich.lua", "handler": "join", "reads": ["{{Charmed}}", "{{leader}}"], "writes": ["{{Lich}}"] }] },
        { "id": "lich:trigger/round", "on": "round.ending", "if": [{ "op": "check.enemy", "entity": "{{Lich}}" }],
          "do": [{ "op": "lua", "file": "lich:lich.lua", "handler": "round", "reads": ["{{Lich}}"] }] },
        { "id": "lich:trigger/touch", "on": "combatant.touching", "subject": "{{Lich}}",
          "do": [{ "op": "lua", "file": "lich:lich.lua", "handler": "touch", "reads": ["{{Lich}}"] }] },
        { "id": "lich:trigger/merge", "on": "battle.ending",
          "do": [{ "op": "lua", "file": "lich:lich.lua", "handler": "merge", "reads": ["{{Lich}}", "{{Charmed}}"], "writes": ["{{leader}}", "{{Merged}}"] }] },
        { "id": "lich:trigger/overwhelm", "on": "aura.overwhelming", "subject": "{{Lich}}",
          "do": [{ "op": "lua", "file": "lich:lich.lua", "handler": "overwhelm", "writes": ["{{Overwhelmed}}"] }] }
        """;

    private static string Lua(RecordId leader) => $$"""
        function join(e)
          if flag.isSet('{{Charmed}}') then
            character.raiseStat(e.subject, 'aidyn:stat/2', 25 - character.baseStat(e.subject, 'aidyn:stat/2'))
            battle.seek('{{leader}}')
          end
        end
        function round(e)
          if e.round <= 2 then battle.aura('{{Lich}}', false) else battle.interrupt({ entity = '{{Lich}}', text = 'The Lich fades', frames = 30 }) end
        end
        function touch(e) battle.interrupt({ entity = '{{Lich}}' }) end
        function merge(e)
          if e.outcome ~= 'Interrupted' or not flag.isSet('{{Charmed}}') or not character.isPresent('{{Lich}}') then return end
          local leader = '{{leader}}'
          character.raiseStat(leader, 'aidyn:stat/4', 2)
          character.raiseProtection(leader, 1)
          character.raiseSkill(leader, '{{Weak}}', math.max(0, 9 - character.baseSkill(leader, '{{Weak}}')))
          character.raiseSpell(leader, '{{Spell}}', math.max(0, 4 - character.spell(leader, '{{Spell}}')))
          flag.set('{{Merged}}')
        end
        function overwhelm(e) flag.set('{{Overwhelmed}}') end
        """;

    private PluginSet Mod(bool lua)
    {
        var leader = StorySaves.Game(fixture.Data.Set, 'A').Party.Leader!.Entity;
        return lua ? Load(leader, Handlers(leader), Lua(leader)) : Load(leader, Triggers(leader));
    }

    private static readonly PartyEnemy[] LichAndRat = [new(Lich, 1, 1), new(TestBattles.Rat, 1, 1)];

    /// <summary>
    /// The lich's aura holds a member near it to a field of 1, with its line as his turn's radius is worked out; at the first two rounds'
    /// ends it takes 6 less the distance from a member within it, and nothing from the rat, an animal; at the third round's end the lich
    /// vanishes with its line, the field held 30 frames less the two rounds its aura worked, and the battle leaves with nothing won.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AModsBossAuraHurtsAtTwoRoundsEndsAndItVanishesAtTheThird(bool lua)
    {
        var built = TestBattles.Plain(Mod(lua), enemies: LichAndRat);
        var battle = built.Battle;
        var lich = Assert.Single(battle.Combatants, c => c.Entity == Lich);
        var rat = Assert.Single(battle.Combatants, c => c.Entity == TestBattles.Rat);
        var member = battle.Combatants.First(c => !c.Hostile);
        // Uncharmed, as made: a rat's.
        Assert.Equal(rat.Sheet.Stats.Base(Stat.Dexterity), lich.Sheet.Stats.Base(Stat.Dexterity));
        Assert.True(lich.Sheet.Stats.Base(Stat.Dexterity) < 25);
        Assert.Null(lich.Seeks);

        for (var round = 1; round <= 2; round++)
        {
            member.Cell = lich.Cell + new Vector2(2, 0);
            rat.Cell = lich.Cell + new Vector2(0, 2);
            Assert.True(battle.NearAura(member) && battle.NearAura(lich));
            var (hp, ratHp) = (member.Sheet.Hp, rat.Sheet.Hp);
            Assert.False(battle.EndRound());
            Assert.Equal((hp - 4, ratHp), (member.Sheet.Hp, rat.Sheet.Hp));
            Assert.Equal(round, lich.AuraRounds);
        }
        Assert.True(battle.EndRound());
        Assert.Equal(CombatState.EndHold, battle.State);
        Assert.Equal("The Lich fades", battle.Lines.Shown);
        var zone = TestBattles.Zone(built);
        var ticks = 0;
        while (battle.State == CombatState.EndHold)
        {
            battle.Tick(zone);
            ticks++;
        }
        Assert.Equal(Cadence.Frames(30 - 2), ticks);
        for (var i = 0; i < 2000 && !battle.Over; i++)
            battle.Tick(zone);
        Assert.Equal(BattleOutcome.Interrupted, battle.Outcome);
        Assert.Empty(battle.Problems);
        Assert.Empty(built.Game.Lua.Problems);
    }

    /// <summary>
    /// With the party charmed the lich joins quick, set at the leader; its body reaching his ends the battle at the next tick, and as it
    /// leaves the mod raises him and sets its flag. An aura that would fell a member is only noted by the mod, and dealt.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AModsBossWithTheCharmJoinsQuickAndSetAtTheLeaderAndTouchingHimMerges(bool lua)
    {
        var set = Mod(lua);
        var built = TestBattles.Plain(set, enemies: LichAndRat, before: game => game.Flags.TrySet(Charmed, true));
        var battle = built.Battle;
        var game = built.Game;
        var lich = Assert.Single(battle.Combatants, c => c.Entity == Lich);
        var leader = game.Party.Leader!;
        Assert.Equal(25, lich.Sheet.Stats.Base(Stat.Dexterity));
        Assert.Equal(leader.Entity, lich.Seeks);

        // A member about to fall to the aura: the mod's trigger only notes it, so the hurt is dealt.
        var member = battle.Combatants.Last(c => !c.Hostile);
        member.Sheet.TakeDamage(member.Sheet.Hp - 1, member);
        member.Cell = lich.Cell + new Vector2(1, 0);
        Assert.False(battle.EndRound());
        Assert.True(game.Flags.IsSet(Overwhelmed));
        Assert.True(member.Sheet.IsDead);

        Assert.True(leader.Skills.Base(SkillId.Of(Weak)) is > 0 and < 9);
        Assert.Null(leader.FindSpell(Spell));
        var (strength, protection) = (leader.Stats.Base(Stat.Strength), leader.Protection);
        var him = Assert.Single(battle.Combatants, c => c.Entity == leader.Entity);
        lich.Body.Field = null;
        lich.Body.Sphere.Position = him.Body.Sphere.Position + new Vector3(0.5f, 0, 0);
        var zone = TestBattles.Zone(built);
        battle.Tick(zone);
        Assert.Equal(CombatState.EndNow, battle.State);
        for (var i = 0; i < 100 && !battle.Over; i++)
            battle.Tick(zone);
        Assert.Equal(BattleOutcome.Interrupted, battle.Outcome);
        Assert.Equal((strength + 2, protection + 1), (leader.Stats.Base(Stat.Strength), leader.Protection));
        Assert.Equal((9, 4), (leader.Skills.Base(SkillId.Of(Weak)), leader.FindSpell(Spell)!.Level));
        Assert.True(game.Flags.IsSet(Merged));
        Assert.Empty(battle.Problems);
        Assert.Empty(game.Lua.Problems);
    }

    private static uint[] Streams(RandomStreams r) =>
        [r.Combat.Seed, r.Loot.Seed, r.World.Seed, r.Wander.Seed, r.Cosmetic.Seed, r.Twinkle.Seed, r.Animation.Seed, r.Sort.Seed];

    private static string State(Battle battle) =>
        $"{battle.State} r{battle.Round} c{battle.Current?.Slot} log {battle.Log.Count}:{battle.Lines.Text} | " + string.Join("; ", battle.Combatants.Select(c =>
            $"{c.Slot} {c.Sheet.Hp} f{c.Radius} d{c.Sheet.Stats.Base(Stat.Dexterity)} {c.Body.Sphere.Position} {c.Body.Heading} {c.Body.Request} {c.Flags} {c.Freed} {c.Sheet.Effects.Count}"));

    /// <summary>
    /// The rats' battle played three times from one seed, the party fighting by the AI: with nothing on the new events (the base plugin's
    /// triggers on them, the Shadow's, switched off), with the base plugin as imported (whose triggers on <c>combatant.joining</c> and
    /// <c>round.ending</c> go off at every rat and every round's end and never hold), and with a mod whose triggers and Lua handlers on all
    /// four read the event and set flags. Every stream and every combatant the same tick for tick.
    /// </summary>
    [Fact]
    public void ABattlePlaysTheSameTickForTickWhetherOrNotTheNewEventsAreListenedFor()
    {
        var plain = PluginSet.Load([fixture.Data.Dir]);
        string[] events = [BattleEvents.Joining, BattleEvents.RoundEnding, BattleEvents.Touching, BattleEvents.AuraOverwhelming, BattleEvents.Ending];
        var shadows = plain.All<TriggerRecord>(RecordTypes.Trigger).Where(t => events.Contains(t.On)).ToList();
        Assert.Equal(9, shadows.Count);
        var unheard = _temp.Add("deaf", ["aidyn"], ("records.json", $"[{string.Join(", ", shadows.Select(t => $$"""{ "patch": "{{t.Id}}", "disabled": true }"""))}]"));
        var heard = _temp.Add("ears", ["aidyn"], ("records.json", """
            [
              { "id": "ears:flag/0" }, { "id": "ears:flag/1" }, { "id": "ears:flag/2" },
              { "id": "ears:trigger/join", "on": "combatant.joining",
                "if": [{ "op": "check.item", "item": "aidyn:item/0x0D03", "between": { "min": 0, "max": 1 } }], "do": [{ "op": "flag.set", "flag": "ears:flag/0" }] },
              { "id": "ears:trigger/round", "on": "round.ending",
                "if": [{ "op": "check.round", "between": { "min": 1 } }, { "op": "check.enemy", "entity": "aidyn:entity/0x026E", "between": { "min": 0 } }],
                "do": [{ "op": "flag.set", "flag": "ears:flag/1" }] },
              { "id": "ears:trigger/touch", "on": "combatant.touching", "do": [{ "op": "flag.set", "flag": "ears:flag/2" }] },
              { "id": "ears:trigger/overwhelm", "on": "aura.overwhelming", "do": [{ "op": "flag.set", "flag": "ears:flag/2" }] },
              { "id": "ears:trigger/lua", "on": "round.ending", "do": [{ "op": "lua", "file": "ears:ears.lua", "handler": "read", "writes": ["ears:flag/2"] }] },
              { "id": "ears:trigger/luajoin", "on": "combatant.joining", "do": [{ "op": "lua", "file": "ears:ears.lua", "handler": "read", "writes": ["ears:flag/2"] }] }
            ]
            """));
        TempPlugins.Lua(heard, "ears.lua", """
            function read(e)
              local said = string.format('%s %s %d', e.event, tostring(e.subject), e.round)
              if #said < 0 then flag.set('ears:flag/2') end
            end
            """);
        var sets = new[] { PluginSet.Load([fixture.Data.Dir, unheard]), plain, PluginSet.Load([fixture.Data.Dir, heard]) };
        var battles = sets.Select(s => TestBattles.Plain(s)).ToArray();
        var zones = battles.Select(TestBattles.Zone).ToArray();
        Assert.False(battles[0].Game.Triggers.Heard(BattleEvents.Ending) || battles[0].Game.Triggers.Heard(BattleEvents.RoundEnding) || battles[0].Game.Triggers.Heard(BattleEvents.Joining));
        Assert.True(battles[1].Game.Triggers.Heard(BattleEvents.RoundEnding) && battles[1].Game.Triggers.Heard(BattleEvents.Joining));
        foreach (var built in battles)
        {
            foreach (var member in built.Battle.Combatants.Where(c => !c.Hostile))
                Assert.True(built.Battle.PlayByAi(member));
        }
        var a = battles[0].Battle;
        var routed = false;
        for (var tick = 0; !a.Over; tick++)
        {
            Assert.True(tick < 200_000, "The battle never ended.");
            Same();
            if (!routed && a.Round >= 12 && a.State == CombatState.AI && !a.Fade.Fading)
            {
                foreach (var built in battles)
                    built.Battle.Rout();
                routed = true;
            }
            for (var i = 0; i < battles.Length; i++)
                battles[i].Battle.Tick(zones[i]);
        }
        Same();
        Assert.True(a.Round > 1);
        // The mod heard the rats join and the rounds end.
        Assert.True(battles[2].Game.Flags.IsSet(RecordId.Parse("ears:flag/0")));
        Assert.True(battles[2].Game.Flags.IsSet(RecordId.Parse("ears:flag/1")));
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
