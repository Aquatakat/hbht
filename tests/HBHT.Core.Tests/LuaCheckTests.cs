using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Tests;

/// <summary>What's said of a Lua file before it runs (docs/systems/editor.md#lua): each mistake where it is, and nothing of what may be meant.</summary>
public sealed class LuaCheckTests : LuaModTest
{
    /// <summary>Each in a handler of its own: what's marked, and some of what's said.</summary>
    [Theory]
    [InlineData("flag.isset('m:flag/asked')", "isset", "flag has no isset. Did you mean isSet?")]
    [InlineData("party.giveGold(5)", "giveGold", "party has no giveGold.")]
    [InlineData("string.split('a b', ' ')", "split", "string has no split.")]
    [InlineData("flag:set('m:flag/hunted')", "flag:set('m:flag/hunted')", "called with a dot")]
    [InlineData("flag.set = nil", "flag.set", "the game's own")]
    [InlineData("flag.set()", "flag.set()", "flag.set(flag) also wants flag")]
    [InlineData("flag.set('m:flag/hunted', true)", "true", "flag.set(flag) takes one thing")]
    [InlineData("party.gold(1)", "1", "party.gold takes nothing")]
    [InlineData("string.rep('a')", "string.rep('a')", "also wants times")]
    [InlineData("flag.set(5)", "5", "flag.set wants a flag's ID here, as text, not a number")]
    [InlineData("flag.set('hunted')", "'hunted'", "isn't a record's ID")]
    [InlineData("flag.isSet('m:item/bow')", "'m:item/bow'", "m:item/bow (Maren's Bow) is an item, and flag.isSet wants a flag")]
    [InlineData("flag.set('m:flag/huntd')", "'m:flag/huntd'", "There's no m:flag/huntd")]
    [InlineData("local bounties = { ['aidyn:entity/0x9999'] = 4 }", "'aidyn:entity/0x9999'", "There's no aidyn:entity/0x9999")]
    [InlineData("local x = 'm:flog/asked' flag.set(x)", "x", "isn't a record's ID")]
    [InlineData("local x = 'm:flag/askd'", "'m:flag/askd'", "There's no m:flag/askd")]
    [InlineData("if e.subject == 'm:entity/marn' then return end", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("local who = e.subject if who ~= 'm:entity/marn' then return end", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("for _, skill in ipairs(character.skills('m:entity/maren')) do if skill == 'aidyn:skill/99' then return end end", "'aidyn:skill/99'", "There's no aidyn:skill/99")]
    [InlineData("local function is(who) return e.subject == who end return is('m:entity/marn')", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("local function is(who) return who == 'm:entity/marn' end return is(e.subject)", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("local all = { { id = 'aidyn:stat/99', say = 'a ' } } for _, stat in ipairs(all) do message.show(stat.say .. 1) character.raiseStat('m:entity/maren', stat.id, 1) end", "'aidyn:stat/99'", "There's no aidyn:stat/99")]
    [InlineData("local gold = {} gold['m:entity/marn'] = 4 return gold[e.subject]", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("local function pick() return 'm:flag/askd' end flag.clear(pick())", "'m:flag/askd'", "There's no m:flag/askd")]
    [InlineData("battle.interrupt({ entity = 'm:entity/marn' })", "'m:entity/marn'", "There's no m:entity/marn")]
    [InlineData("party.addGold(2.5)", "2.5", "whole number")]
    [InlineData("party.addGold(-5)", "-5", "amount goes from 0 up")]
    [InlineData("party.addGold('many')", "'many'", "wants a number here")]
    [InlineData("message.show(nil)", "nil", "message.show wants a text here, not nil")]
    [InlineData("party.addGold(gld)", "gld", "Nothing here is called gld")]
    [InlineData("os.time()", "os", "There's no os. A handler has no clock")]
    [InlineData("require('other')", "require", "A handler can't use another file")]
    [InlineData("local gold = 1 if golld then party.addGold(gold) end", "golld", "Did you mean gold?")]
    [InlineData("if e.subjet == 'aidyn:entity/0x0001' then return end", "subjet", "e has no subjet, so it's nil. Did you mean subject?")]
    [InlineData("if e.side == 'Enemy' then return end", "'Enemy'", "e.side is never “Enemy”. Did you mean Enemies?")]
    [InlineData("if e.subject == 'm:item/bow' then return end", "'m:item/bow'", "e.subject is the ID of an entity")]
    [InlineData("return e.damage > 5", "e.damage", "e.damage is nil here: trigger m:kill, as someone dies in a battle, doesn't give it")]
    [InlineData("party.takeItem('m:item/bow')", "party.takeItem", "can't be asked for as someone dies in a battle")]
    [InlineData("battle.damage(5)", "battle.damage", "can't be asked for as someone dies in a battle")]
    [InlineData("flag.set('m:flag/asked')", "'m:flag/asked'", "has to say that onKill changes Maren asked for her bow")]
    [InlineData("return flag.isSet('aidyn:flag/1')", "'aidyn:flag/1'", "has to say that onKill reads Met the hermit")]
    [InlineData("return character.hp(e.subject)", "e.subject", "lists no entity that onKill reads, so whichever this is, the game stops it here")]
    public void AMistakeIsMarkedWhereItIs(string body, string at, string said)
    {
        var found = InHandler(body);
        Assert.Contains(found, m => m.At == at && m.Message.Contains(said, StringComparison.Ordinal));
        // And is all that's said of it, but what the op lists and where it can be asked for, which some get wrong too.
        Assert.True(found.Count == 1 || found.All(m => m.At == at || m.Message.Contains("has to say that", StringComparison.Ordinal) || m.Message.Contains("can't be asked for", StringComparison.Ordinal) || m.Message.Contains("lists no", StringComparison.Ordinal)), string.Join('\n', found));
    }

    /// <summary>What a handler may well say, with nothing said of it.</summary>
    [Theory]
    [InlineData("flag.set('m:flag/hunted') flag.clear('m:flag/hunted') return flag.isSet('m:flag/hunted') and flag.isSet('m:flag/asked')")]
    [InlineData("local f = 'm:flag/' .. 'x' .. e.round flag.set(f)")]
    [InlineData("flag.set(e.args.flag)")]
    [InlineData("local n = math.floor(e.round / 2) party.addGold(n) party.addGold(math.max(1, n, 3))")]
    [InlineData("if DEBUG then print(e.round, e.side) end")]
    [InlineData("if e.damage and e.damage > 1 then end if e.outcome == nil then end")]
    [InlineData("local s = ('x'):rep(3):upper() local t = { pay = function() party.addGold(1) end } t.pay()")]
    [InlineData("for i, v in ipairs({ 1, 2 }) do for k in pairs({}) do print(i, v, k) end end")]
    [InlineData("helper(1) count = (count or 0) + 1 end function helper(n) party.addGold(n)")]
    [InlineData("local flag = { set = function(x) end } flag.set(5, 6, 7) flag.other()")]
    [InlineData("if e.subject == 'other:entity/wolf' then end")]
    [InlineData("local s = 'say: this/that' local u = 'http://x' message.show(s .. u)")]
    [InlineData("e.mine = 4 party.addGold(e.mine)")]
    [InlineData("if flag.isSet(e.args.flag) then flag.clear(e.args.flag) end")]
    [InlineData("party.addGold('5') message.show(5) battle.heal() battle.heal(nil, 5) battle.lockLine('Run!')")]
    [InlineData("local who if e.round > 1 then who = e.subject end battle.lockLine('Run!', who)")]
    [InlineData("table.insert({}, 1) table.insert({}, 1, 2) return select('#', ...)")]
    // The start of an ID isn't one, and neither is what's joined, cut, searched for or shown, wherever it's kept meanwhile.
    [InlineData("local base = 'm:flag/' local f = base .. 'asked'")]
    [InlineData("local f = string.format('m:flag/%s', e.round) local g = ('m:flag/day_%d'):format(e.round)")]
    [InlineData("local base = 'm:flag/day' print(flag.isSet(base .. e.round))")]
    [InlineData("local f = table.concat({ 'm:flag/day', e.round })")]
    [InlineData("local parts = { 'm:flag/day', e.round } local f = table.concat(parts, '_')")]
    [InlineData("local t = {} t.base = 'm:flag/day' local f = t.base .. e.round")]
    [InlineData("local t = { day = { base = 'm:flag/day' } } for _, v in pairs(t) do print(v.base .. e.round) end")]
    [InlineData("local t = { ['m:flag/day'] = 3 } for base, n in pairs(t) do print(base .. n) end")]
    [InlineData("local function day(base) return base .. e.round end print(day('m:flag/day'))")]
    [InlineData("local function base() return 'm:flag/day' end print(base() .. e.round)")]
    [InlineData("local base base = 'm:flag/day' print(base .. e.round)")]
    [InlineData("base = 'm:flag/day' print(base .. e.round)")]
    [InlineData("local base = e.round > 3 and 'm:flag/day' or 'm:flag/night' print(base .. e.round)")]
    [InlineData("if e.subject:find('aidyn:entity/', 1, true) then end if e.subject:find('m:entity/mar', 1, true) then end")]
    [InlineData("if e.subject:sub(1, 13) == 'aidyn:entity/' then end if e.subject:sub(1, 12) == 'm:entity/mar' then end")]
    [InlineData("local start = e.subject:sub(1, 12) if start == 'm:entity/mar' then end")]
    [InlineData("local s = e.subject:gsub('m:entity/mar', '') print('m:entity/mar', s)")]
    [InlineData("message.show('m:flag/') local t = { 'm:flag/' } local u = { ['m:flag/'] = 1 }")]
    public void WhatMayBeMeantGoesUnremarked(string body) => Assert.Empty(InHandler(body.Replace("...", "e", StringComparison.Ordinal)));

    [Fact]
    public void WhatAHandlerTouchesIsFollowedWhereverItGoes()
    {
        // Through a local, a table, a function and the file's top level, but not into a function nothing here calls.
        var found = Wrong("""
            local met = 'aidyn:flag/1'
            local ids = { bow = 'm:item/bow' }
            local function pay() party.addItem(ids.bow) end
            local function never() flag.set('aidyn:flag/2') end
            local there = flag.isSet(met)
            function onKill(e)
              if there then pay() end
            end
            """);
        Assert.Equal([("met", false), ("ids.bow", true)], found.OrderBy(m => m.At.Length).Select(m => (m.At, m.Fix!.Declares!.Single(d => d.Writes == (m.At == "ids.bow")).Writes)));

        // All that's lacking is said with one press, as one step, and what's changed may be read as well.
        found[0].Fix!.Do(Session);
        var op = Assert.Single(LuaCaller.In(Session.Plugins, Kill));
        Assert.Equal([Id("m:flag/asked"), Id("aidyn:flag/1")], op.Reads);
        Assert.Equal([Id("m:flag/hunted"), Id("m:item/bow")], op.Writes);
        LuaEdits.Declare(Session, op, [(Id("m:flag/asked"), true)]);
        op = Assert.Single(LuaCaller.In(Session.Plugins, Kill));
        Assert.Equal([Id("aidyn:flag/1")], op.Reads);
        Assert.Equal([Id("m:flag/hunted"), Id("m:item/bow"), Id("m:flag/asked")], op.Writes);
        Session.Undo();
        Session.Undo();
        Assert.Equal([Id("m:flag/asked")], Assert.Single(LuaCaller.In(Session.Plugins, Kill)).Reads);
    }

    [Fact]
    public void AHandlerThatSeveralCallMayGoByWhichOne()
    {
        Trigger(""" "on": "journal.added", "do": [{ "op": "lua", "file": "m:hunt.lua", "handler": "onKill", "writes": ["aidyn:flag/2"] }] """, "other");
        Assert.Empty(InHandler("if e.event == 'journal.added' then flag.set('aidyn:flag/2') else flag.set('m:flag/hunted') end"));
        // One that doesn't is wrong for whichever lacks it.
        Assert.Contains("trigger m:other, as a journal entry is added, has to say that onKill changes The first bounty", Assert.Single(InHandler("flag.set('m:flag/hunted')")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AConditionOnlyAsks()
    {
        Trigger(""" "on": "combatant.died", "if": [{ "op": "lua", "file": "m:hunt.lua", "handler": "onKill", "writes": ["m:flag/hunted"] }], "do": [] """);
        Assert.Contains("in a condition, which only asks", Assert.Single(InHandler("flag.set('m:flag/hunted')")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOpThatCallsWhatIsntThereIsTold()
    {
        var lack = Assert.Single(Report("function onKil(e) end").Lacks);
        Assert.Equal(("onKil", "trigger m:kill, as someone dies in a battle, calls onKill, which isn't here: onKil is."), (lack.Nearest, lack.Message));
        LuaEdits.Call(Session, lack.Caller, lack.Nearest!);
        Assert.Empty(Report("function onKil(e) end").Lacks);
        // A file that hands back a table has them there, and one whose table can't be seen is left alone.
        Assert.Single(Report("function onKil(e) end return {}").Lacks);
        Assert.Empty(Report("local M = {} function M.onKil(e) end return M").Lacks);
        Assert.Empty(Report("return setmetatable({}, {})").Lacks);
    }

    /// <summary>A handler that's made by something, or may be, isn't lacking: only what's sure to be there or not is said.</summary>
    [Theory]
    [InlineData("local M = {} function M.pay(e) end M.onKill = M.pay return M", null)]
    [InlineData("local function pay(n) return function(e) end end local M = { onKill = pay(3) } return M", null)]
    [InlineData("local function pay(n) return function(e) end end return { onKill = pay(3) }", null)]
    [InlineData("local function pay(n) return function(e) end end onKill = pay(3)", null)]
    [InlineData("local function wrap(f) return f end function onKill(e) end onKill = wrap(onKill)", null)]
    [InlineData("local function both() return 1, function(e) end end _, onKill = both()", null)]
    [InlineData("local M = {} for _, n in ipairs({ 'onKill' }) do M[n] = function(e) end end return M", null)]
    [InlineData("local n = 'onKill' return { [n] = function(e) end }", null)]
    [InlineData("local M = {} rawset(M, 'onKill', function(e) end) return M", null)]
    [InlineData("local M = {} local function fill(t) t.onKill = function(e) end end fill(M) return M", null)]
    [InlineData("local M = {} local T = M T.onKill = function(e) end return M", null)]
    [InlineData("local M = {} function M:fill() self.onKill = function(e) end end M:fill() return M", null)]
    [InlineData("local M M = { onKill = function(e) end } return M", null)]
    [InlineData("local M = { onKill = function(e) end } if DEBUG then return {} end return M", null)]
    [InlineData("local onKill function onKill(e) end return { onKill = onKill }", true)]
    [InlineData("local M = { onKill = function(e) end } for k in pairs(M) do print(k, #M) end return M", true)]
    [InlineData("local M = { list = { 1, 2 } } M.onKill = nil print(M.list[1]) return M", false)]
    [InlineData("local M = { 1, 2, onKill = 5 } return M", false)]
    [InlineData("local function onKill(e) end", false)]
    [InlineData("count = (count or 0) + 1", false)]
    public void AHandlerThatsMadeSomehowIsntLacking(string text, bool? isThere)
    {
        Assert.Null(LuaSyntax.Wrong(LuaSource.Of(text)));
        Assert.Equal(isThere, LuaSource.Of(text).Has("onKill"));
        Assert.Equal(isThere == false ? 1 : 0, Report(text).Lacks.Count);
    }

    /// <summary>The game calls a handler with one thing, which a method takes for itself.</summary>
    [Fact]
    public void AHandlerWithAColonGetsNothing()
    {
        var (at, message, fix) = Assert.Single(Wrong("local M = {}\nfunction M:onKill(e)\nend\nreturn M\n"));
        Assert.Equal(("M:onKill", "The game hands onKill one thing, which with a : is self, so e is nil. It's to have a dot.", "M.onKill"), (at, message, fix!.With));
        // One that uses self as what it's given is right.
        Assert.Empty(Wrong("local M = {}\nfunction M:onKill()\n  print(self.round)\nend\nfunction M:other(e)\nend\nreturn M\n"));
        Assert.Empty(Wrong("local M = {}\nfunction M:onKill(e)\n  print(self.round)\nend\nreturn M\n"));
        Assert.Contains(Wrong("local M = {}\nfunction M:onKill(e)\n  print(self.round, e)\nend\nreturn M\n"), m => m is { At: "M:onKill", Fix: null });
    }

    /// <summary>What keeps a file from compiling, in a writer's words, at the word it's about.</summary>
    [Theory]
    [InlineData("function f(e)\n  flag.set('a'\nend\n", "(", "This ( isn't closed: there's to be a ) before end on line 3.")]
    [InlineData("function f(e)\n  if e.round then\n  x = 1\nend\n", "if", "This if has no end of its own: the one on line 4 goes with it")]
    [InlineData("function f(e)\n  for i = 1, 2 do\n    x = 1\n  end\n", "function", "This function has no end.")]
    [InlineData("function f(e)\n  local x = \nend\n", "end", "There's something missing before end")]
    [InlineData("x = 'abc\ny = 1", "'abc", "it needs another ' at its end")]
    [InlineData("--[[ abc", "", "never closed")]
    [InlineData("x = 1 +", "+", "The file ends where")]
    [InlineData("if x = 1 then end", "=", "write ==")]
    [InlineData("local function end", "end", "end is a word of Lua's")]
    [InlineData("function f() return 1 x = 2 end", "x", "Nothing can come after a return")]
    [InlineData("x == 1", "==", "does nothing with it")]
    [InlineData("flag.isSet", "isSet", "This isn't something to do")]
    [InlineData("f()\nend\n", "end", "one too many")]
    [InlineData("x = {1, 2\ny = 3", "{", "there's to be a } before y on line 2")]
    [InlineData("break", "break", "no loop")]
    [InlineData("x = 'a\\q'", "'a\\q'", "\\q means nothing")]
    [InlineData("if a != b then end", "!", "it's ~=")]
    [InlineData("x += 1", "+", "x = x + 1")]
    [InlineData("x = 1 // 2", "/", "math.floor")]
    [InlineData("x = a && b", "&", "Write and")]
    [InlineData("x = @", "@", "means nothing in Lua")]
    [InlineData("function f(e) )\nend", ")", "closes nothing")]
    [InlineData("f(1, )", ")", "something missing before )")]
    [InlineData("if x then\n  y = 1\n", "if", "This if has no end")]
    [InlineData("while x do\n  do y = 1 end\nend\nend", "end", "one too many")]
    public void WhatDoesntCompileIsToldInAWritersWords(string text, string at, string said)
    {
        var mistake = Assert.Single(Report(text).Mistakes);
        Assert.True(mistake.StopsAll);
        Assert.Contains(said, mistake.Message, StringComparison.Ordinal);
        Assert.Equal(at, at.Length == 0 ? "" : text[mistake.Start..mistake.End]);
    }

    /// <summary>The checks are for whatever's in the box, so nothing typed may throw: every beginning of a file, and it with each word gone.</summary>
    [Fact]
    public void NothingHalfTypedThrows()
    {
        const string text = "local M = { a = 'm:flag/asked', ['b'] = function(x, ...) return ... end }\nfunction M.go(e) for k, v in pairs(M) do if k ~= 'a' then v(e.round, -1, #k .. 'x') elseif e then goto out end end ::out:: repeat local z = 0x1F until z > 2.5e3 end\nreturn M --[==[ done ]==]";
        var tokens = LuaTokens.Of(text);
        foreach (var part in Enumerable.Range(0, text.Length).Select(i => text[..i]).Concat(tokens.Select(t => text[..t.Start] + text[t.End..])).Concat(tokens.Select(t => text[t.Start..])))
        {
            _ = Report(part);
            var source = LuaSource.Of(part);
            foreach (var at in new[] { 0, part.Length / 2, part.Length })
                _ = (source.VisibleAt(at), source.CallAt(at), source.TokenAt(at), source.CommentOver(at), source.FunctionAt(at));
        }
    }
}
