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
    [InlineData("local x = 'm:flog/asked'", "'m:flog/asked'", "can't be a record's ID")]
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
        // And is all that's said of it, but where an item's taking is refused twice over.
        Assert.True(found.Count == 1 || body.Contains("takeItem", StringComparison.Ordinal), string.Join('\n', found));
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
