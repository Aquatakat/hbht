using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Tests;

/// <summary>The gestures on a mod's Lua files, each a step with whatever names what it changes (docs/systems/editor.md#lua), and what the keys do by themselves.</summary>
public sealed class LuaEditsTests : LuaModTest
{
    private string? Text(string path = "hunt.lua") => Session.Mod!.Lua(path);

    private LuaCaller Caller => Assert.Single(LuaCaller.In(Session.Plugins, Kill));

    [Fact]
    public void AFileIsInTheCatalogWithWhatCallsIt()
    {
        Assert.Equal("onKill, called by 1 record", Session.Catalog.Find(Hunt)!.Summary);
        Assert.Equal([new RecordReference(Kill, "do[0].file")], Session.Catalog.ReferencesTo(Hunt));
        var change = LuaEdits.Write(Session, Hunt, "function onKill(e) end function other() end");
        Assert.Equal([Hunt], change.Records);
        Assert.Equal("Change hunt.lua", change.What);
        Assert.Equal("onKill, other, called by 1 record", Session.Catalog.Find(Hunt)!.Summary);
        Assert.Contains(Session.Changes, c => c.Id == Hunt);
        Session.Remove(Hunt);
        Assert.Null(Session.Catalog.Find(Hunt));
        Assert.Equal([Hunt], Session.Undo()!.Records);
        Assert.NotNull(Session.Catalog.Find(Hunt));
    }

    [Fact]
    public void RenamingAFileOrAHandlerKeepsWhatCallsIt()
    {
        var pay = LuaEdits.Rename(Session, Hunt, "quests/pay.lua");
        Assert.Equal(("m:lua/quests/pay.lua", "m:quests/pay.lua", null), (pay.ToString(), Caller.File, Text()));
        Assert.DoesNotContain(Session.Check.Report.Problems, p => p.Record == Kill);
        LuaEdits.RenameHandler(Session, pay, "onKill", "payFor");
        Assert.Equal(("payFor", "function payFor(e)\nend\n"), (Caller.Handler, Text("quests/pay.lua")));
        // Each is one step.
        Session.Undo();
        Session.Undo();
        Assert.Equal(("m:hunt.lua", "onKill", "function onKill(e)\nend\n"), (Caller.File, Caller.Handler, Text()));

        Assert.Contains("There's already a hunt.lua", Assert.Throws<ModEditException>(() => LuaEdits.Make(Session, "hunt.lua")).Message, StringComparison.Ordinal);
        Assert.Throws<ModEditException>(() => LuaEdits.RenameHandler(Session, Hunt, "onKill", "end"));
        Assert.Throws<ModEditException>(() => LuaEdits.PathOf("a b/../c"));
        Assert.Equal("quests/the_hunt.lua", LuaEdits.PathOf(" lua\\quests/the hunt "));
    }

    /// <summary>A name that differs only by large and small letters is the same file to Windows, so it isn't given one, nor is a file made beside another so.</summary>
    [Fact]
    public void AFileIsntRenamedByItsLettersCaseAlone()
    {
        Session.Save();
        void Same(Action act) => Assert.Contains("one file to Windows", Assert.Throws<ModEditException>(act).Message, StringComparison.Ordinal);
        Same(() => LuaEdits.Rename(Session, Hunt, "Hunt.lua"));
        Same(() => Session.Edit("Set", m => m.SetLua("Hunt.lua", "x = 1")));
        Assert.Equal(("m:hunt.lua", "function onKill(e)\nend\n", false), (Caller.File, Text(), Session.HasUnsaved));
        // By way of another name, once that's saved.
        var other = LuaEdits.Rename(Session, Hunt, "chase.lua");
        Same(() => LuaEdits.Rename(Session, other, "Hunt.lua"));
        Session.Save();
        LuaEdits.Rename(Session, other, "Hunt.lua");
        Session.Save();
        Assert.Equal("m:Hunt.lua", Caller.File);
        Assert.Equal(["Hunt.lua"], Directory.EnumerateFiles(Path.Combine(Session.Mod!.Directory, "lua")).Select(Path.GetFileName));
    }

    /// <summary>A file is given another name as it is, byte for byte, whatever it's written in.</summary>
    [Fact]
    public void AFileThatIsntUtf8IsRenamedAsItIs()
    {
        Session.Save();
        var bytes = System.Text.Encoding.Latin1.GetBytes("-- caf\u00E9\nfunction onKill(e)\nend\n");
        File.WriteAllBytes(Path.Combine(Session.Mod!.Directory, "lua", "hunt.lua"), bytes);
        Session.Refresh();
        Assert.Throws<ModEditException>(() => LuaEdits.RenameHandler(Session, Hunt, "onKill", "go"));
        LuaEdits.Rename(Session, Hunt, "chase.lua");
        Session.Save();
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(Session.Mod.Directory, "lua", "chase.lua")));
    }

    [Theory]
    [InlineData("function onKill(e) onKill(e) local onKill = 1 return onKill end", "function go(e) go(e) local onKill = 1 return onKill end")]
    [InlineData("local M = { onKill = function() end } M.onKill() return M", "local M = { go = function() end } M.go() return M")]
    [InlineData("local function onKill() end return { onKill = onKill }", "local function onKill() end return { go = onKill }")]
    [InlineData("local M = {} function M.onKill() M['onKill']() end return M", "local M = {} function M.go() M['go']() end return M")]
    public void AHandlerIsRenamedWhereverItsMeant(string was, string now)
    {
        LuaEdits.Write(Session, Hunt, was);
        LuaEdits.RenameHandler(Session, Hunt, "onKill", "go");
        Assert.Equal((now, "go"), (Text(), Caller.Handler));
    }

    /// <summary>A global by the name of an argument or a local that's in sight where it's used would be that.</summary>
    [Fact]
    public void AHandlerIsntRenamedToWhatHidesIt()
    {
        const string text = "function onKill(e, more)\n  if e then onKill() end\nend\n";
        LuaEdits.Write(Session, Hunt, text);
        Assert.Contains("onKill is used where more is something else, on line 1", Assert.Throws<ModEditException>(() => LuaEdits.RenameHandler(Session, Hunt, "onKill", "more")).Message, StringComparison.Ordinal);
        Assert.Equal(text, Text());
        // A field is no local, whatever's in sight.
        LuaEdits.Write(Session, Hunt, "local M = {} function M.onKill(e, more) M.onKill() end return M");
        LuaEdits.RenameHandler(Session, Hunt, "onKill", "more");
        Assert.Equal("local M = {} function M.more(e, more) M.more() end return M", Text());
        LuaEdits.Write(Session, Hunt, "local M = {} function M.more(e) end M.go = select(1, print) return M");
        Assert.Contains("may have a go already", Assert.Throws<ModEditException>(() => LuaEdits.RenameHandler(Session, Hunt, "more", "go")).Message, StringComparison.Ordinal);
    }

    /// <summary>A function that may be there, by a way that can't be followed, would be replaced by the empty one that's made.</summary>
    [Theory]
    [InlineData("local M = {}\nfunction M.pay(e)\nend\nM.go = M.pay\nreturn M\n", "may have a go already")]
    [InlineData("local function pay(n) return function(e) end end\ngo = pay(3)\n", "may have a go already")]
    [InlineData("local M = {}\nfor _, n in ipairs({ 'go' }) do M[n] = function(e) end end\nreturn M\n", "may have a go already")]
    [InlineData("return setmetatable({}, {})", "can't be seen")]
    // It would be made the local's, which no op can call.
    [InlineData("local function go(e)\nend\n", "There's no place in hunt.lua")]
    [InlineData("function onKill(e)\nend\nreturn\n", "There's no place in hunt.lua")]
    public void AHandlerThatMayBeThereIsntMadeAgain(string text, string why)
    {
        LuaEdits.Write(Session, Hunt, text);
        Assert.Contains(why, Assert.Throws<ModEditException>(() => LuaEdits.MakeHandler(new RecordForm(Session, Kill), Caller.Op, "go", "hunt.lua")).Message, StringComparison.Ordinal);
        Assert.Equal((text, "onKill"), (Text(), Caller.Handler));
    }

    [Fact]
    public void AnOpWithNoHandlerHasOneMadeForIt()
    {
        Trigger(""" "on": "combatant.died", "do": [{ "op": "lua", "file": "", "handler": "" }] """);
        var form = new RecordForm(Session, Kill);
        var op = Caller.Op;
        var file = LuaEdits.MakeHandler(form, op, "onKill");
        Assert.Equal(("m:lua/kill.lua", "m:kill.lua", "onKill"), (file.ToString(), Caller.File, Caller.Handler));
        Assert.Equal("""
            -- As someone dies in a battle. e.subject is who died. e.round is the battle's round, from 1. e.side is the side they fight
            -- on, 'Party' or 'Enemies'. e.hitsTaken is how many blows have hurt them in this battle.
            function onKill(e)
              
            end

            """.ReplaceLineEndings("\n"), Text("kill.lua"));
        Assert.DoesNotContain(Session.Check.Report.Problems, p => p.Record == Kill);
        Session.Undo();
        Assert.Equal((null, ""), (Text("kill.lua"), Caller.File));

        // One whose trigger has no event yet is made all the same.
        Trigger(""" "on": "", "do": [{ "op": "lua", "file": "", "handler": "" }] """);
        Assert.Equal("trigger m:kill", Caller.InWords(Session.Catalog));
        LuaEdits.MakeHandler(form, op, "onKill");
        Assert.StartsWith("-- For m:trigger/kill.\n", Text("kill.lua"), StringComparison.Ordinal);
        Session.Undo();
        Session.Undo();

        // In a file there is, at its end, or in the table it hands back.
        LuaEdits.MakeHandler(form, op, "go", "hunt.lua");
        Assert.StartsWith("function onKill(e)\nend\n\n-- As someone dies in a battle.", Text(), StringComparison.Ordinal);
        Assert.Equal(["onKill", "go"], LuaSource.Of(Text()!).Handlers!.Keys);
        foreach (var held in new[] { "return { a = 1 }", "return {\n  a = 1,\n}\n", "local M = {}\nreturn M\n", "return {}", "local M = {} return M", "return {\n  a = 1 -- the first\n}\n", "return {\n  a = 1, -- the first\n}\n", "return {\n  -- none yet\n}\n" })
        {
            LuaEdits.Write(Session, Hunt, held);
            LuaEdits.MakeHandler(form, op, "go", "hunt.lua");
            Assert.Null(LuaSyntax.Wrong(LuaSource.Of(Text()!)));
            Assert.Equal(["go"], LuaSource.Of(Text()!).Handlers!.Keys);
        }
        // What's said of the last one stays beside it.
        LuaEdits.Write(Session, Hunt, "return {\n  other = function(e) end -- the other\n}\n");
        LuaEdits.MakeHandler(form, op, "go", "hunt.lua");
        Assert.StartsWith("return {\n  other = function(e) end, -- the other\n-- As someone dies", Text(), StringComparison.Ordinal);
        Assert.Equal(["other", "go"], LuaSource.Of(Text()!).Handlers!.Keys);
        Assert.Contains("has a go already", Assert.Throws<ModEditException>(() => LuaEdits.MakeHandler(form, op, "go", "hunt.lua")).Message, StringComparison.Ordinal);
    }

    /// <summary>A file made from the field that names one has the function the op names, and Undo takes both back.</summary>
    [Fact]
    public void AFileIsMadeForAnOp()
    {
        var form = new RecordForm(Session, Kill);
        Assert.Equal(["kill.lua", "the_bounty.lua", "hunt_2.lua", "what_now.lua"], new[] { "", "the bounty", "hunt", "what now?" }.Select(t => LuaEdits.PathFor(Session, t, Kill)));
        var file = LuaEdits.MakeFor(form, Caller.Op, "bounty.lua");
        Assert.Equal(("m:lua/bounty.lua", "m:bounty.lua", "onKill"), (file.ToString(), Caller.File, Caller.Handler));
        Assert.True(LuaSource.Of(Text("bounty.lua")!).Has("onKill"));
        Session.Undo();
        Assert.Equal((null, "m:hunt.lua"), (Text("bounty.lua"), Caller.File));
        Assert.Contains("already", Assert.Throws<ModEditException>(() => LuaEdits.MakeFor(form, Caller.Op, "hunt.lua")).Message, StringComparison.Ordinal);

        // An op that names no function yet has a file with none, and its own is still to be asked for.
        Trigger(""" "on": "combatant.died", "do": [{ "op": "lua", "file": "", "handler": "" }] """);
        LuaEdits.MakeFor(form, Caller.Op, "kill.lua");
        Assert.Equal(("m:kill.lua", ""), (Caller.File, Caller.Handler));
        Assert.StartsWith("-- A trigger or a conversation calls", Text("kill.lua"), StringComparison.Ordinal);
        Session.Undo();
        Assert.Equal((null, ""), (Text("kill.lua"), Caller.File));
    }

    /// <summary>A text box ends every line the same, and what isn't touched keeps its own.</summary>
    [Theory]
    [InlineData("a\r\nb\r\n", "a\nc\nb\n", "a\r\nc\r\nb\r\n")]
    [InlineData("a\r\nb\nc\r\n", "a\nb\nc\nd\n", "a\r\nb\nc\r\nd\r\n")]
    [InlineData("a\nb\n", "a\nx\nb\n", "a\nx\nb\n")]
    [InlineData("a\r\nb", "a\nb", "a\r\nb")]
    [InlineData("a\r\nb\r\n", "", "")]
    [InlineData("\ta  \r\n\r\n\r\n", "\ta  \n\n\n", "\ta  \r\n\r\n\r\n")]
    public void WhatIsntTouchedKeepsItsBytes(string was, string typed, string now) => Assert.Equal(now, LuaEdits.Keeping(was, typed));

    // ---- The keys --------------------------------------------------------------------------------------------------------

    /// <summary>Enter at the bar, which is where the caret is after.</summary>
    [Theory]
    [InlineData("function f(e)|", "function f(e)\n  |\nend")]
    [InlineData("function f(e)|\nend", "function f(e)\n  |\nend")]
    [InlineData("function f(e)\n  if e.round then|\nend", "function f(e)\n  if e.round then\n    |\n  end\nend")]
    [InlineData("  for i = 1, 2 do|", "  for i = 1, 2 do\n    |\n  end")]
    [InlineData("if x then\n\ty()\nelse|\nend", "if x then\n\ty()\nelse\n\t|\nend")]
    [InlineData("repeat|", "repeat\n  |\nuntil")]
    [InlineData("  party.addGold(1)|", "  party.addGold(1)\n  |")]
    [InlineData("if x then| y() end", "if x then\n  | y() end")]
    [InlineData("-- if x then|", "-- if x then\n|")]
    [InlineData("  |x = 1", "  \n  |x = 1")]
    [InlineData("local t = {|}", "local t = {\n  |\n}")]
    [InlineData("local t = {|", "local t = {\n  |")]
    public void EnterGoesWhereTheNextLineIs(string text, string then)
    {
        var at = text.IndexOf('|', StringComparison.Ordinal);
        text = text.Remove(at, 1);
        var (inserts, caret) = LuaTyping.Enter(text, at);
        Assert.Equal(then, text.Insert(at, inserts).Insert(at + caret, "|"));
    }

    [Theory]
    [InlineData("  if x then\n    y()\n    end", "  ")]
    [InlineData("function f()\n  for i = 1, 2 do\n    x()\n  end\n  end", "")]
    [InlineData("  if x then\n    y()\n    else", "  ")]
    [InlineData("  x = {\n    1,\n    }", "  ")]
    [InlineData("  if x then y() end", null)]
    [InlineData("    friend", null)]
    public void AClosingWordGoesUnderWhatItCloses(string text, string? into) => Assert.Equal(into, LuaTyping.Closing(text, text.Length));

    [Fact]
    public void LinesGoInACommentAndOutAgain()
    {
        string[] lines = ["  a()", "", "    b()"];
        var commented = LuaTyping.Comment(lines);
        Assert.Equal(["  -- a()", "", "  --   b()"], commented);
        Assert.Equal(lines, LuaTyping.Comment(commented));
        Assert.Equal(["x", "y"], LuaTyping.Comment(["--x", "-- y"]));
    }
}
