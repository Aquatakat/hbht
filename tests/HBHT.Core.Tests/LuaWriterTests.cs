using HBHT.Core.Lua;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Tests;

/// <summary>What's offered as a Lua file is written, and what's said of what's in it (docs/systems/editor.md#lua).</summary>
public sealed class LuaWriterTests : LuaModTest
{
    private LuaWriter Writer => new(Session.Catalog, Hunt);

    /// <summary>What's offered in a handler where the bar is, by what's shown.</summary>
    private IReadOnlyList<string> Offered(string body, bool asked = false) => [.. (Offers($"function onKill(e)\n{body}\nend\n", asked)?.Items ?? []).Select(i => i.Shown)];

    private LuaOffers? Offers(string text, bool asked = false)
    {
        var at = text.IndexOf('|', StringComparison.Ordinal);
        return Writer.At(text.Remove(at, 1), at, asked);
    }

    /// <summary>The text with the first thing offered at the bar written there, and a bar where the caret is then.</summary>
    private string Taken(string text, string? which = null)
    {
        var offers = Offers(text)!;
        var offer = which is null ? offers.Items[0] : offers.Items.First(i => i.Shown == which);
        text = text.Replace("|", "", StringComparison.Ordinal);
        return (text[..offers.Start] + offer.Inserts + text[offers.End..]).Insert(offers.Start + offer.Inserts.Length - offer.Back, "|");
    }

    /// <summary>The first of what's offered in a dozen places.</summary>
    [Theory]
    [InlineData("flag.|", "isSet(flag)", "set(flag)", "clear(flag)")]
    [InlineData("party.add|", "addGold(amount)", "addItem(item)")]
    [InlineData("battle.|", "heal([member], [amount])")]
    [InlineData("local x = math.fl|(2.5)", "floor(x)")]
    [InlineData("if e.|", "place", "event", "subject", "round", "side", "hitsTaken")]
    [InlineData("if e.si|\nparty.addGold(1)", "side")]
    [InlineData("if e.side == '|' then", "Party", "Enemies")]
    [InlineData("if 'E|' == e.side then", "Enemies")]
    [InlineData("if e.subject == 'rat|", "Giant Rat")]
    [InlineData("flag.set('maren ask|')", "Maren asked for her bow")]
    [InlineData("flag.isSet('|')", "Maren asked for her bow", "The first bounty", "Met the hermit", "Found the cave")]
    [InlineData("flag.set('|')", "The first bounty", "Maren asked for her bow")]
    [InlineData("party.addItem('bow|", "Maren's Bow", "Long Bow")]
    [InlineData("character.stat(e.subject, 'str|')", "Strength")]
    [InlineData("local t = { ['aidyn:entity/0x0001'] = 1, ['|'] = 2 }", "Maren", "Giant Rat", "Alaron")]
    [InlineData("local x = 'm:flag/|'", "Maren asked for her bow", "The first bounty")]
    [InlineData("local gold = 1 party.addGold(go|)", "gold", "goto")]
    [InlineData("local beasts = { rat = { gold = 2, name = 'rat' } } local b = beasts[e.subject] party.addGold(b.|)", "gold", "name")]
    [InlineData("local name = 'x' message.show(name:up|())", "upper()")]
    [InlineData("pr|", "print(…)")]
    [InlineData("el|", "else", "elseif")]
    public void WhatCanBeWrittenIsOffered(string body, params string[] first) => Assert.Equal(first, Offered(body).Take(first.Length));

    /// <summary>And where nothing can, or it would only be in the way.</summary>
    [Theory]
    [InlineData("-- fl|")]
    [InlineData("local fl|")]
    [InlineData("local function pa|")]
    [InlineData("for i|")]
    [InlineData("party.addGold(12|)")]
    [InlineData("message.show('fl|')")]
    [InlineData("message.show('Well met, Mar|')")]
    [InlineData("|")]
    [InlineData("flag.set('m:flag/asked|')")]
    public void NothingIsOfferedWhereThereIsNothingToOffer(string body) => Assert.Empty(Offered(body));

    [Fact]
    public void WhatsTakenIsWrittenWhole()
    {
        // The brackets and quotes come with a function, and then its first argument's records.
        Assert.Equal("flag.isSet('|')", Taken("flag.is|"));
        Assert.Equal("flag.isSet('m:flag/asked'|)", Taken("flag.isSet('asked|')", "Maren asked for her bow").Replace("|'", "'|", StringComparison.Ordinal));
        Assert.Equal("party.addGold(|)", Taken("party.addG|"));
        Assert.Equal("x = party.gold()|", Taken("x = party.gol|"));
        // But not where they're there already.
        Assert.Equal("flag.set|('m:flag/asked')", Taken("flag.s|('m:flag/asked')"));
        // A text that isn't closed yet is closed.
        Assert.Equal("party.addItem('m:item/bow'|", Taken("party.addItem('mar|"));
        Assert.True(Offers("flag.is|")!.Items[0].GoesOn);
        Assert.False(Offers("party.addG|")!.Items[0].GoesOn);
    }

    /// <summary>A word that's asked for is offered everywhere, and in a text, any record.</summary>
    [Fact]
    public void AskedForThereIsMore()
    {
        var all = Offered("|", asked: true);
        Assert.Equal(["e", "onKill"], all.Take(2));
        Assert.Superset(new HashSet<string> { "flag", "party", "character", "message", "world", "battle", "string", "table", "math", "bit32" }, all.ToHashSet());
        Assert.Contains("Maren's Bow", Offered("local x = 'maren|'", asked: true));
        Assert.Equal(["nil"], Offered("local x = nil|", asked: true));
    }

    [Fact]
    public void AHandlersFactsGoWithIt()
    {
        Assert.Contains("subject", Offered("helper(1, e) end function helper(n, of) return of.|"));
        Trigger(""" "on": "blow.landing", "do": [{ "op": "lua", "file": "m:hunt.lua", "handler": "onKill", "args": { "flag": "m:flag/asked" } }] """);
        Assert.Contains("damage", Offered("return e.|"));
        Assert.Equal(["flag"], Offered("return e.args.|"));
        // One that nothing calls has them all.
        Assert.Contains("script", (Offers("function other(e) return e.| end")!.Items).Select(i => i.Shown));
    }

    [Theory]
    [InlineData("fl|ag.set('m:flag/asked')", "flag", "The game's flags")]
    [InlineData("flag.se|t('m:flag/asked')", "flag.set(flag)", "Sets a flag.")]
    [InlineData("flag.set('m:fl|ag/asked')", "Maren asked for her bow · m:flag/asked", "")]
    [InlineData("flag.set('m:fl|ag/ask')", "flag m:ask · m:flag/ask", "There's none.")]
    [InlineData("return e.si|de", "e.side", "It's the side they fight on: 'Party', 'Enemies'.")]
    [InlineData("return |e", "e", "What the handler is given: place, event, subject, round, side, hitsTaken.")]
    [InlineData("-- What each is worth.\nlocal worth = 4\nreturn wor|th", "worth", "What each is worth.")]
    [InlineData("return string.fo|rmat('x')", "string.format(format, …) gives text", "Puts values")]
    public void WhatsThereIsToldOf(string body, string title, string more)
    {
        var text = $"function onKill(e)\n{body}\nend\n";
        var at = text.IndexOf('|', StringComparison.Ordinal);
        var about = Writer.About(text.Remove(at, 1), at)!;
        Assert.Equal(title, about.Title);
        Assert.StartsWith(more, about.More, StringComparison.Ordinal);
        Assert.Equal(more.Length == 0 ? "m:flag/asked" : null, about.Record?.ToString());
    }

    [Theory]
    [InlineData("character.raiseSkill(e.subject, '|", "skill")]
    [InlineData("character.raiseSkill(|)", "who")]
    [InlineData("battle.heal(nil, |)", "amount")]
    [InlineData("message.show(string.format('%d', |4))", null)]
    [InlineData("party.addGold(math.max(1, 2)|)", "amount")]
    public void TheArgumentThatsBeingWrittenIsShown(string body, string? argument)
    {
        var at = body.IndexOf('|', StringComparison.Ordinal);
        var about = Writer.CallAt(body.Remove(at, 1), at)!;
        Assert.Equal(argument, about.Argument is var (start, end) ? about.Title[start..end] : null);
    }

    /// <summary>The descriptions are of what the sandbox has, all of it and no more, and an op's of one there is.</summary>
    [Fact]
    public void EverythingAHandlerCanCallIsDescribed()
    {
        var host = new LuaHost(Session.Plugins, new ScriptRunnerTests.World(), ScriptRunnerTests.Flags(), new Lcg());
        var there = host.Names().ToHashSet();
        Assert.Equal(there.Order(StringComparer.Ordinal), LuaApi.All.Select(f => f.FullName).Order(StringComparer.Ordinal));
        Assert.Equal(LuaApi.Tables, there.Where(n => n.Contains('.')).Select(n => n.Split('.')[0]).Distinct().Where(t => !LuaSandbox.Allowed.ContainsKey(t)));
        Assert.All(LuaApi.AllTables, t => Assert.NotEmpty(LuaApi.About(t)));
        Assert.All(LuaApi.All, f =>
        {
            Assert.EndsWith(".", f.Does, StringComparison.Ordinal);
            Assert.Contains(f.FullName, Offers(f.Table.Length == 0 ? $"x = {f.Name[..^1]}|" : $"x = {f.Table}.|")!.Items.Select(i => f.Table.Length == 0 ? i.Shown.Split('(')[0] : $"{f.Table}.{i.Shown.Split('(')[0]}"));
        });
        // What writes is an op of the same name, and what reads isn't.
        Assert.All(LuaApi.All.Where(f => LuaApi.Tables.Contains(f.Table)), f => Assert.Equal(f.Gives is null, f.Op is not null));
    }
}
