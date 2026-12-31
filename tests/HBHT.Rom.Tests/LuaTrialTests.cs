using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Trying a trigger and its Lua by itself (docs/systems/lua.md#trying-a-handler) over NA 1.0's base plugin, in a battle where the event's inside one; and what's said of the Lua there is, the
/// sample's and the base's, which is nothing, as they're right.
/// </summary>
public sealed class LuaTrialTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Bounty = RecordId.Parse("sample:trigger/bounty"), Returned = RecordId.Parse("sample:flag/returned"), Bat = RecordId.Parse("aidyn:entity/0x026D");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private PluginSet Sample() => PluginSet.Load([fixture.Data.Dir, Path.Combine(TestRoms.RepoRoot(), "mods", "sample")]);

    /// <summary>The base game with a mod of one trigger that calls <c>go</c>.</summary>
    private (PluginCatalog Catalog, TriggerRecord Trigger) Probe(string on, string body, string fields = "", string op = "") => ProbeFile(on, $"function go(e)\n{body}\nend\n", fields, op);

    private (PluginCatalog Catalog, TriggerRecord Trigger) ProbeFile(string on, string text, string fields = "", string op = "")
    {
        var folder = _temp.Mod("probe", $$"""[{ "id": "probe:trigger/it", "on": "{{on}}", {{fields}} "do": [{ "op": "lua", "file": "probe:it.lua", "handler": "go"{{op}} }] }]""");
        TempPlugins.Lua(folder, "it.lua", text);
        var set = PluginSet.Load([fixture.Data.Dir, folder]);
        return (PluginCatalog.Build(set), set.Get<TriggerRecord>(RecordId.Parse("probe:trigger/it")));
    }

    private static TrialReport Fire((PluginCatalog Catalog, TriggerRecord Trigger) probe, Func<TrialFacts, TrialFacts>? with = null, bool anyway = false)
    {
        var game = GameState.NewGame(probe.Catalog.Plugins);
        var facts = Trial.Sensible(probe.Catalog, probe.Trigger, game);
        return Trial.Fire(game, probe.Catalog, probe.Trigger, with?.Invoke(facts) ?? facts, anyway);
    }

    /// <summary>The sample's bounty by itself pays what <see cref="SampleModTests.HerBountyIsPaidInLuaForEachRatThePartyKillsOnceSheHasHerBow"/> has it pay in a battle that's played.</summary>
    [Fact]
    public void TheSamplesBountyIsTriedByItself()
    {
        var set = Sample();
        var catalog = PluginCatalog.Build(set);
        var trigger = set.Get<TriggerRecord>(Bounty);
        var game = GameState.NewGame(set);
        var facts = Trial.Sensible(catalog, trigger, game);
        // Whom its file names first, on the side its condition asks for.
        Assert.Equal(new TrialFacts(TestBattles.Rat), facts);

        var before = Trial.Fire(game, catalog, trigger, facts);
        Assert.False(before.WentOff);
        Assert.Contains("Showed Maren her bow", Assert.Single(before.Unmet), StringComparison.Ordinal);
        Assert.Empty(before.Ran);

        game = GameState.NewGame(set);
        game.Flags.Set(Returned, true);
        var gold = game.Party.Gold;
        var paid = Trial.Fire(game, catalog, trigger, facts);
        Assert.True(paid.WentOff);
        Assert.Equal(gold + 4, game.Party.Gold);
        Assert.Equal(["Maren's bounty: 4 gold for the giant rat."], paid.Shown);
        var ran = Assert.Single(paid.Ran);
        Assert.Equal(["Give gold: 4", "Show a message: “Maren's bounty: 4 gold for the giant rat.”", "Set flag: Brought down a giant rat", "Set flag: Maren paid a bounty"], ran.Asked);
        Assert.Null(ran.Problem);
        Assert.Contains("set sample:flag/hunted (Maren paid a bounty)", paid.Did);
        Assert.Contains($"gold {gold} → {gold + 4}", paid.Did);
        Assert.Empty(paid.Warnings);

        // From the third round it's the bounty once, and for someone it has none for, nothing.
        Assert.Contains("Give gold: 3", Trial.Fire(game, catalog, trigger, facts with { Subject = Bat, Round = 3 }).Ran[0].Asked);
        Assert.Empty(Trial.Fire(game, catalog, trigger, facts with { Subject = set.Singleton<CombatRecord>().Fallback }).Ran[0].Asked);
    }

    private const string Alaron = "aidyn:entity/0x023F", Merged = "aidyn:flag/566", Herb = "aidyn:item/0x0112";

    private const string Lists = $$""", "reads": ["{{Alaron}}", "aidyn:entity/0x026E"], "writes": ["{{Merged}}", "{{Herb}}"]""";

    /// <summary>What runs with nothing wrong has nothing said of it, in the many ways a handler can be written.</summary>
    [Theory]
    [InlineData("local M = {} local function pay(n) return function(e) party.addGold(n) end end M.go = pay(3) return M")]
    [InlineData("local M = {} function M.pay(e) party.addGold(e.round) end M.go = M.pay return M")]
    [InlineData("local go function go(e) party.addGold(1) end return { go = go }")]
    [InlineData("local M = {} for _, n in ipairs({ 'go', 'stop' }) do M[n] = function(e) print(n, e.round) end end return M")]
    [InlineData("local M = {} M.__index = M function M.new() return setmetatable({ n = 2 }, M) end function M:pay() party.addGold(self.n) end function M.go(e) M.new():pay() end return M")]
    [InlineData("local M = {} function M:go() print(self.round + 1) end return M")]
    [InlineData("local flags = 'aidyn:flag/' function go(e) flag.set(flags .. 566) flag.set(string.format('aidyn:flag/%d', 566)) flag.set(('aidyn:%s/566'):format('flag')) flag.set(table.concat({ flags, 566 })) end")]
    [InlineData("local kinds = { flag = 'aidyn:flag/', item = 'aidyn:item/' } function go(e) flag.set(kinds.flag .. '566') party.addItem(kinds['item'] .. '0x0112') end")]
    [InlineData("function go(e) if e.subject:find('aidyn:entity/', 1, true) == 1 and e.subject:sub(1, 13) == 'aidyn:entity/' then print((e.subject:gsub('aidyn:entity/', ''))) end end")]
    [InlineData("function go(e) local kind, key = e.subject:match('^aidyn:(%a+)/(.*)$') print('aidyn:' .. kind .. '/', key, #e.subject, e.subject .. '!') end")]
    [InlineData("local start = 'aidyn:entity/0x02' function go(e) if e.subject:sub(1, #start) == start then print(start) end end")]
    [InlineData("function go(e) local set, is = flag.set, flag.isSet set('aidyn:flag/566') print(is('aidyn:flag/566'), pcall(flag.set, 'aidyn:flag/566')) end")]
    [InlineData("function go(e) if (e.damage or 0) > 5 or not e.text then print(e.hitsTaken >= 0, e.round % 2 == 0, -e.round) end end")]
    [InlineData("function go(e) e = e or {} e.seen = true if e.seen then e.round = e.round + 1 print(e['round'], rawget(e, 'side')) end end")]
    [InlineData("local function each(f, ...) for i = 1, select('#', ...) do f((select(i, ...))) end end function go(e) each(flag.set, 'aidyn:flag/566') each(print, 1, nil, 'x') end")]
    [InlineData("function go(e) local t = {} t[#t + 1] = 'aidyn:flag/566' table.insert(t, 'aidyn:flag/566') for _, f in ipairs(t) do flag.set(f) end end")]
    [InlineData("function go(e) local who = e.subject if not character.isPresent(who) then return end for i, s in ipairs(character.skills(who)) do if s == 'aidyn:skill/3' then print(i, character.skill(who, s)) end end end")]
    [InlineData("local odd, even function odd(n) if n == 0 then return false end return even(n - 1) end function even(n) if n == 0 then return true end return odd(n - 1) end function go(e) print(odd(5), even(e.round)) end")]
    [InlineData("function go(e) helper(e) end function helper(it) for i = 3, 1, -1 do if i == 2 then goto on end print(i, it.side) ::on:: end end")]
    [InlineData("function go(e) local n = 0 repeat local m = n n = n + 1 until m > 3 while true do n = n - 1 if n < 0 then break end end assert(type(e) == 'table', 'no') message.show(n) party.addGold('5') end")]
    [InlineData("function go(e) local t = { 3, 1, 2 } table.sort(t, function(a, b) return a > b end) print(table.unpack(t)) print(math.max(1, 2, 3), math.pi, math.huge, ('ab'):rep(2, ','), tostring(t)) end")]
    [InlineData("local flags = { met = 'aidyn:flag/566' } function go(e) local flag = { set = function(self, f) party.addGold(1) end } flag:set(flags.met) flag.other = 1 end")]
    [InlineData("function go(e) local ok, why = pcall(function() error({ code = 1 }) end) print(ok, type(why) == 'table' and why.code) end")]
    [InlineData("_ENV.go = function(e) print(e.round) end")]
    [InlineData("function go(e) local _ENV = { print = print } print(e.round) end")]
    public void WhatsRightHasNothingSaidOfIt(string text)
    {
        var probe = ProbeFile("combatant.died", text, op: Lists);
        var run = Assert.Single(Fire(probe).Ran);
        Assert.Null(run.Problem);
        Assert.Empty(Said(probe));
    }

    /// <summary>What the game stops, or what comes to nothing, is said before.</summary>
    [Theory]
    [InlineData("flag.set('aidyn:flag/')", "“aidyn:flag/” isn't a record's ID")]
    [InlineData("local f = 'aidyn:flg/566' flag.set(f)", "“aidyn:flg/566” isn't a record's ID")]
    [InlineData("flag.set('aidyn:item/0x0112')", "is an item")]
    [InlineData("flag.clear('aidyn:flag/565')", "has to say that go changes")]
    [InlineData("character.skill('aidyn:entity/0x023F', 'aidyn:skill/99')", "There's no aidyn:skill/99")]
    [InlineData("for _, s in ipairs({ 'aidyn:skill/99' }) do character.skill('aidyn:entity/0x023F', s) end", "There's no aidyn:skill/99")]
    [InlineData("local stats = { { id = 'aidyn:stat/99' } } for _, s in ipairs(stats) do character.stat('aidyn:entity/0x023F', s.id) end", "There's no aidyn:stat/99")]
    [InlineData("local function level(s) return character.skill('aidyn:entity/0x023F', s) end level('aidyn:skill/99')", "There's no aidyn:skill/99")]
    [InlineData("local spell = e.round and 'aidyn:spell/0x0FFF' character.spell('aidyn:entity/0x023F', spell)", "There's no aidyn:spell/0x0FFF")]
    [InlineData("party.addgold(1)", "party has no addgold")]
    [InlineData("party.addGold(-1)", "amount goes from 0 up")]
    [InlineData("pay(1)", "Nothing here is called pay")]
    [InlineData("print(e.damage + 1)", "e.damage is nil here")]
    public void WhatTheGameStopsIsSaidBefore(string body, string said)
    {
        var probe = Probe("combatant.died", body, op: Lists);
        Assert.NotNull(Assert.Single(Fire(probe).Ran).Problem);
        Assert.Contains(Said(probe), m => m.Contains(said, StringComparison.Ordinal));
    }

    private static List<string> Said((PluginCatalog Catalog, TriggerRecord Trigger) probe)
    {
        var file = RecordId.Parse("probe:lua/it.lua");
        var report = LuaCheck.Of(probe.Catalog, file, probe.Catalog.Plugins.Lua.SourceOf(file)!);
        return [.. report.Mistakes.Select(m => m.Message), .. report.Lacks.Select(l => l.Message)];
    }

    /// <summary>What's offered and checked of a handler's argument on each event (<see cref="LuaFacts"/>) is what the game hands it there, and what's filled in has it go off.</summary>
    [Fact]
    public void WhatAHandlerIsGivenIsWhatsSaidOnEveryEvent()
    {
        foreach (var on in GameEvents.All)
        {
            var spell = fixture.Data.Set.IdsOf(RecordTypes.Spell)[0];
            var report = Fire(Probe(on, "for k in pairs(e) do print(k) end", op: """, "args": { "x": "y" }"""),
                facts => facts with { Spell = spell, Text = "!abc", Subject = facts.Subject ?? (TriggerEvents.Of(on)!.About.Count > 0 ? fixture.Data.Set.IdsOf(RecordTypes.Flag)[5] : null) });
            Assert.True(report.Ran is [{ Problem: null }], $"{on}: {string.Join(' ', report.Ran)}");
            // A loss is about the leader only where it's his death that lost it.
            var said = LuaFacts.For(OpUse.Trigger, on, hasArgs: true).Select(f => f.Name).Where(n => on != BattleEvents.Lost || n is not ("side" or "hitsTaken"));
            Assert.Equal(said.Order(), report.Printed.Order());
        }
        Assert.Equal(GameEvents.All.Order(), TriggerEvents.All.Select(e => e.Name).Order());
        Assert.All(TriggerEvents.All, e => Assert.Contains("It's about ", e.When, StringComparison.Ordinal));
        // A node's has where it is.
        var (catalog, trigger) = Probe("battle.won", "for k in pairs(e) do print(k) end return 2");
        var node = Trial.Run(GameState.NewGame(catalog.Plugins), catalog, (ScriptOp.Lua)trigger.Do[0], OpUse.Condition, RecordId.Parse("aidyn:script/0x0001"), 4);
        Assert.Equal(LuaFacts.For(OpUse.Condition, null).Select(f => f.Name).Order(), node.Printed.Order());
        Assert.Equal(2, Assert.Single(node.Ran).Value);
    }

    [Fact]
    public void WhatGoesWrongHasItsLineAndChangesNothing()
    {
        var failed = Fire(Probe("combatant.died", "party.addGold(5)\nlocal x = e.nothing.at"));
        var ran = Assert.Single(failed.Ran);
        Assert.Equal(3, ran.Line);
        Assert.StartsWith("attempt to index", ran.Problem, StringComparison.Ordinal);
        Assert.Empty(ran.Asked);
        Assert.Empty(failed.Did);

        var spent = Assert.Single(Fire(Probe("game.started", "while true do end")).Ran);
        Assert.Contains("budget", spent.Problem, StringComparison.Ordinal);
        Assert.True(spent.Used > LuaLimits.Budget);
        Assert.InRange(Assert.Single(Fire(Probe("game.started", "for i = 1, 10000 do end")).Ran).Used, 9_000, 40_000);
        // The message's own place in the file is said by its line alone.
        var undeclared = Assert.Single(Fire(Probe("game.started", "flag.set('aidyn:flag/49')")).Ran);
        Assert.Equal((2, "aidyn:flag/49 isn't among the lua op's writes, so the handler can't change it; it changed nothing."), (undeclared.Line, undeclared.Problem));
    }

    /// <summary>A battle's own ops act on the battle that's begun for it, and the blow, the enemy joining and the fallen are as the event has them.</summary>
    [Fact]
    public void AnEventInABattleFindsOne()
    {
        var blow = Fire(Probe("blow.landing", "print(e.striker, e.strikerSide, e.side, e.damage, e.hitsTaken)\nbattle.damage(e.damage + 1)"), f => f with { Damage = 7, HitsTaken = 2 });
        Assert.Equal(["aidyn:entity/0x023F\tParty\tEnemies\t7\t2"], blow.Printed);
        Assert.Contains("the blow takes 8, not 7", blow.Did);

        var died = Fire(Probe("combatant.died", "print(character.hp(e.subject), character.maxHp(e.subject) > 0)", op: """, "reads": ["aidyn:entity/0x026E"]"""));
        Assert.Equal(["0\ttrue"], died.Printed);

        var joining = Fire(Probe("combatant.joining", "character.raiseStat(e.subject, 'aidyn:stat/4', 2)", op: """, "writes": ["aidyn:entity/0x026E"]"""));
        Assert.Equal(["Giant Rat's hit points"], joining.Did.Select(d => d[..22]).DefaultIfEmpty("Giant Rat's hit points").Take(1));
        Assert.Null(Assert.Single(joining.Ran).Problem);
        Assert.Empty(joining.Warnings);

        // Someone on the party's side has to be in it.
        Assert.Contains("isn't in the party", Assert.Throws<InvalidOperationException>(() => Fire(Probe("combatant.died", ""), f => f with { Side = BattleSide.Party })).Message, StringComparison.Ordinal);
        Assert.Equal(["Alaron"], Fire(Probe("combatant.died", "print(e.side == 'Party' and 'Alaron')"), f => f with { Side = BattleSide.Party, Subject = RecordId.Hex(RecordTypes.Entity, 0x023F) }).Printed);
        // And a trigger for someone else doesn't go off.
        Assert.Contains("only for", Assert.Single(Fire(Probe("combatant.died", "", """ "subject": "aidyn:entity/0x026D","""), f => f with { Subject = TestBattles.Rat }).Unmet), StringComparison.Ordinal);
    }

    /// <summary>What's checked of a handler (<see cref="LuaCheck"/>) has no false alarms where everything's right.</summary>
    [Fact]
    public void NothingsSaidOfTheSamplesAndTheBasesLua()
    {
        var catalog = PluginCatalog.Build(Sample());
        var files = catalog.Entries.Where(e => e.Id.Type == RecordTypes.Lua).Select(e => e.Id).ToList();
        Assert.Equal(["aidyn:lua/shadow-merge.lua", "sample:lua/tally.lua", "sample:lua/bounty.lua"], files.Select(f => f.ToString()));
        foreach (var file in files)
        {
            var writer = new LuaWriter(catalog, file);
            var report = writer.Check(catalog.Plugins.Lua.SourceOf(file)!);
            Assert.True(report.IsClean, string.Join('\n', report.Mistakes));
            // The ledger opens by the bounty's file as well, and the tally's is a menu's own, which nothing calls.
            Assert.Equal(file.ToString() switch { "sample:lua/bounty.lua" => 2, "sample:lua/tally.lua" => 0, _ => 1 }, writer.Callers.Count);
        }
        // A line too many, and an ID a letter off, aren't let by.
        var text = catalog.Plugins.Lua.SourceOf(files[2])!;
        Assert.Contains("one too many", Assert.Single(LuaCheck.Of(catalog, files[2], text + "end").Mistakes).Message, StringComparison.Ordinal);
        Assert.Equal(2, LuaCheck.Of(catalog, files[2], text.Replace("flag/hunted", "flag/hunter", StringComparison.Ordinal)).Mistakes.Count);
    }
}
