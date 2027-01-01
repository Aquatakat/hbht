using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The bugfix mod's fixes to who joins, who's there and what's said of them (docs/systems/bugfix-mod.md#companions), played over NA 1.0's import with the mod and without.</summary>
public sealed class FixesCompanionsTests(Na10Import fixture)
{
    private static readonly RecordId Brenna = Entity(0x0243), Rheda = Entity(0x024C), Arturo = Entity(0x0240), Abrecan = Entity(0x023E), Becan = Entity(0x0242), Godric = Entity(0x0248),
        Sholeh = Entity(0x024D), Dougal = Entity(0x0247), Baird = Entity(0x0241), Donovan = Entity(0x0246), Lugash = Entity(0x0262);

    private PluginSet Fixed => fixture.Data.Fixed;
    private PluginSet Original => fixture.Data.Set;

    private sealed record Played(GameState Game, List<ScriptLine> Lines, CueLog Cues)
    {
        public IReadOnlyList<int> Nodes => [.. Lines.Select(l => l.Node)];
    }

    /// <summary>Plays a script to its end, taking the choices named, by their nodes, where they're offered, and else the first.</summary>
    private static Played Play(PluginSet set, RecordId script, int[] choices, int[]? flags = null, params RecordId[] companions)
    {
        var game = GameState.NewGame(set);
        foreach (var companion in companions)
            Assert.True(game.AddMember(companion));
        foreach (var flag in flags ?? [])
            game.Flags.Set(Flag(flag), true);
        var cues = new CueLog();
        var runner = game.RunScript(set.Get<ScriptRecord>(script), cues);
        runner.Start();
        List<ScriptLine> lines = [];
        for (var steps = 0; runner.Status != ScriptStatus.Ended; steps++)
        {
            Assert.True(steps < 1000, $"{script} doesn't end.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.Resume();
                continue;
            }
            var page = runner.Page!;
            lines.Add(page.Line);
            if (page.Choices.Count == 0)
            {
                runner.Continue();
                continue;
            }
            var choice = page.Choices.Index().FirstOrDefault(c => choices.Contains(c.Item.Node)).Index;
            lines.Add(page.Choices[choice]);
            runner.Choose(choice);
        }
        Assert.Null(runner.Ending!.Fault);
        return new Played(game, lines, cues);
    }

    // ---- The gates --------------------------------------------------------------------------------------------------------

    /// <summary>By the flags that are set, whether an object is there in the original, and with the fixes.</summary>
    public static TheoryData<string, string, int[], bool, bool> Gates => new()
    {
        // Brenna's scene outside the castle: for her to join as before, and for one who has. Not again, nor dead, nor later on. Only the first has her standing there.
        { "Brenna would join", "0/M06/4", [89, 90], true, true },
        { "Brenna has joined", "0/M06/4", [89, 90, 92], false, true },
        { "Brenna has talked", "0/M06/4", [89, 90, 92, 93], false, false },
        { "Brenna is dead", "0/M06/4", [89, 90, 92, 613], false, false },
        { "Brenna in a later game", "0/M06/4", [89, 90, 92, 122], false, false },
        { "Brenna stands there", "0/M06/9", [89, 90, 92], false, false },
        // Gabrion's goodbye.
        { "Gabrion seen first", "4/C03/5", [63, 89, 90, 32], true, true },
        { "Gabrion not yet seen", "4/C03/5", [63, 89, 90], false, true },
        { "Gabrion after the last look", "4/C03/5", [63, 89, 90, 98], false, false },
        { "Gabrion before the party is gathered", "4/C03/5", [63, 89], false, false },
        // Sholeh in the desert.
        { "Sholeh saved", "0/S26/1", [490], true, true },
        { "Sholeh in the party", "0/S26/1", [490, 523], true, false },
        // The Shadow.
        { "The Shadow after Zaratas", "0/J09/6", [560], true, true },
        { "The Shadow fled from", "0/J09/6", [560, 563], false, true },
        { "The Shadow merged with", "0/J09/6", [560, 563, 566], false, false },
        // Godric and Rheda's camp.
        { "The camp before Talewok", "0/H10/3", [90, 91, 194], true, true },
        { "The camp after Talewok", "0/H10/3", [90, 91, 194, 204], true, false },
        // Under the tower, the tripwire for a party without Becan and Abrecan's scene.
        { "Neither Becan nor Abrecan", "12/G17/2", [], true, true },
        { "Becan alone", "12/G17/2", [375], false, true },
        { "Becan, and Abrecan left", "12/G17/2", [375, 89, 685], false, true },
        { "Becan, and Abrecan dead", "12/G17/2", [375, 89, 615], false, true },
        { "Becan and Abrecan", "12/G17/2", [375, 89], false, false },
        // By Oisin's portal.
        { "Farris with the tower only seen", "0/I08/14", [438], true, false },
        { "Farris with the tower gone through", "0/I08/14", [438, 2133], true, true },
        { "Rheda with the tower only seen", "0/I08/12", [438, 91], true, false },
        { "Rheda with the tower gone through", "0/I08/12", [438, 2133, 91], true, true },
        { "Becan with the tower only seen", "0/I08/15", [438, 375, 89], true, false },
        { "Becan with the tower gone through", "0/I08/15", [438, 2133, 375, 89], true, true },
        { "Becan after Shamsuk", "0/I08/15", [438, 2133, 375, 89, 458], false, false },
        // Farris and the Staff, after Shamsuk: confronted once Alaron has the sword and has seen him use it on the zombies and once more, and not about after that, nor dead.
        { "The Staff without the sword", "0/Q20/2", [458, 462], false, false },
        { "The Staff with the sword, never seen used", "0/Q20/2", [458, 462, 548], false, false },
        { "The Staff with the sword, used on the zombies alone", "0/Q20/2", [458, 462, 548, 564], false, false },
        { "The Staff with the sword, used by the tower alone", "0/Q20/2", [458, 462, 548, 461], false, false },
        { "The Staff with the sword, used by the tower", "0/Q20/2", [458, 462, 548, 564, 461], false, true },
        { "The Staff with the sword, used after the mutiny", "0/Q20/2", [458, 462, 548, 564, 464], false, true },
        { "The Staff with the sword, used on the road", "0/Q20/2", [458, 462, 548, 564, 526], false, true },
        { "The Staff with the sword, used by Ugarit", "0/Q20/2", [458, 462, 548, 564, 555], false, true },
        { "The Staff destroyed", "0/Q20/2", [458, 462, 548, 564, 461, 565], false, false },
        { "The Staff and a dead Farris", "0/Q20/2", [458, 462, 548, 564, 461, 450], false, false },
        { "Farris by the tower", "0/Q19/0", [458, 460], true, true },
        { "Farris by the tower, dead", "0/Q19/0", [458, 460, 450], true, false },
        { "Farris by the tower, without the Staff", "0/Q19/0", [458, 460, 565], true, false },
        { "Farris after the mutiny, without the Staff", "0/Q19/1", [458, 565], true, false },
        { "Farris on the road, without the Staff", "0/Q27/1", [458, 565], true, false },
        { "Farris and a zombie", "0/R27/1", [538], true, true },
        { "Farris and a zombie, dead", "0/R27/1", [538, 450], true, false },
        { "Farris and a zombie, without the Staff", "0/R27/1", [538, 565], true, false },
        { "Farris by Ugarit, without the Staff", "0/R27/2", [554, 565], true, false },
        { "Farris and his zombies", "0/M21/6", [458], true, true },
        { "Farris and his zombies, dead", "0/M21/6", [458, 450], true, false },
        { "Farris and his zombies, without the Staff", "0/M21/6", [458, 565], true, false },
        { "Farris faces Shamsuk, even so", "0/I08/13", [2133, 450], true, true },
        // Farris on the dock.
        { "Farris on the dock", "0/C15/36", [266], true, true },
        { "Farris on the dock after the tower", "0/C15/36", [266, 449], true, false },
    };

    [Theory]
    [MemberData(nameof(Gates))]
    public void WhoIsThere(string when, string place, int[] flags, bool was, bool now)
    {
        bool There(PluginSet set)
        {
            var game = GameState.NewGame(set);
            foreach (var flag in flags)
                game.Flags.Set(Flag(flag), true);
            var slash = place.LastIndexOf('/');
            var gate = set.GetJson(RecordId.Parse($"aidyn:chunk/{place[..slash]}"))!["objects"]!.AsArray().Single(o => o!["index"]!.ToString() == place[(slash + 1)..])!["enabled"]!;
            return game.Flags.IsSet(RecordId.Parse((string)gate["flag"]!)) != ((bool?)gate["inverted"] ?? false);
        }
        Assert.Equal((when, was, now), (when, There(Original), There(Fixed)));
    }

    // ---- Who joins --------------------------------------------------------------------------------------------------------

    /// <summary>Abrecan, asked and then told of Gabrion, joins, and Gabrion's goodbye is still to be had.</summary>
    [Fact]
    public void AbrecanJoinsThoughGabrionComesFirst()
    {
        var (was, now) = (Play(Original, Script(0x03A9), [29, 31, 38], [72]), Play(Fixed, Script(0x03A9), [29, 31, 38], [72]));
        Assert.Equal(was.Nodes, now.Nodes);
        Assert.Contains(39, now.Nodes);
        Assert.Equal((false, true, false), (was.Game.Party.Contains(Abrecan), was.Game.Flags.IsSet(Flag(83)), was.Game.Flags.IsSet(Flag(89))));
        Assert.Equal((true, false, true), (now.Game.Party.Contains(Abrecan), now.Game.Flags.IsSet(Flag(83)), now.Game.Flags.IsSet(Flag(89))));
    }

    [Fact]
    public void SholehJoinsAfterHerAdvice()
    {
        var (was, now) = (Play(Original, Script(0x04C4), [10], [522]), Play(Fixed, Script(0x04C4), [10], [522]));
        Assert.Equal(12, now.Nodes[^1]);
        Assert.False(was.Game.Party.Contains(Sholeh));
        Assert.True(now.Game.Party.Contains(Sholeh));
        Assert.True(now.Game.Flags.IsSet(Flag(523)));
    }

    // ---- What's said ------------------------------------------------------------------------------------------------------

    /// <summary>The line after one in a script, by their nodes, in the original and with the fixes. One that isn't said, or that the scene ends with, has none after it.</summary>
    public static TheoryData<int, int[], int[], int[], int[], int?, int> Lines => new()
    {
        // script, flags, companions, choices, the line before, and what follows it in each: null or -1 is nothing
        { 0x04E9, [], [0x024D, 0x0243], [], [51], null, 55 },
        { 0x04ED, [], [], [], [11], 25, 20 },
        { 0x04ED, [], [0x0243], [], [18, 17], 19, 19 },
        { 0x049C, [461], [0x0248, 0x0242], [79], [82], null, 83 },
        { 0x045A, [], [0x0243, 0x024C], [52, 125], [124], 51, 126 },
        { 0x0426, [192], [], [], [104], 126, 124 },
        { 0x0426, [192], [0x0248], [], [121], 126, 124 },
        { 0x04C3, [507], [], [79], [79], 80, -1 },
        { 0x04C3, [507, 491], [], [79], [79], 80, 80 },
        { 0x04C3, [507, 522], [], [79], [79], 80, 80 },
        { 0x0460, [], [], [21], [23], 24, 24 },
        { 0x0401, [], [], [4, 11], [5], 7, 7 },
        { 0x0401, [91], [], [4, 11], [5], 44, 44 },
        { 0x041D, [], [], [18], [11], 34, 16 },
        { 0x041D, [], [], [18], [21], null, 34 },
        { 0x041D, [], [], [24], [28], null, 34 },
        { 0x041D, [], [], [31], [33], null, 34 },
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void WhatFollows(int script, int[] flags, int[] companions, int[] choices, int[] after, int? was, int now)
    {
        int? Next(PluginSet set)
        {
            var nodes = Play(set, Script(script), choices, flags, [.. companions.Select(Entity)]).Nodes;
            var at = Enumerable.Range(0, nodes.Count).LastOrDefault(i => after.Contains(nodes[i]), -1);
            return at < 0 || at + 1 == nodes.Count ? null : nodes[at + 1];
        }
        Assert.Equal((was, now < 0 ? null : now), (Next(Original), Next(Fixed)));
    }

    /// <summary>Told that Rheda is dead, Niesen has no more to say of her, and there's no talk of her cure. By every way through.</summary>
    [Theory]
    [InlineData(new[] { 4, 11 })]
    [InlineData(new[] { 4, 31 })]
    [InlineData(new[] { 48, 62, 11 })]
    [InlineData(new[] { 48, 62, 31 })]
    public void NiesenHearsThatRhedaIsDead(int[] choices)
    {
        var now = Play(Fixed, Script(0x0401), choices, [91, 617]);
        Assert.Equal(choices.Contains(4), now.Lines.Any(l => l.Text.Contains("She died", StringComparison.Ordinal)));
        Assert.Contains(choices[^1], now.Nodes);
        Assert.DoesNotContain(now.Nodes, n => n is 16 or 40 or 45);
        Assert.DoesNotContain(now.Lines, l => l.Text.Contains("tell her", StringComparison.Ordinal));
    }

    [Fact]
    public void NiesenSpeaksOfHerCurseWithNoOneAtTheCure()
    {
        var now = Play(Fixed, Script(0x0460), [21, 40], [91, 617]);
        Assert.DoesNotContain(now.Nodes, n => n is 24 or 25);
        Assert.Contains(now.Lines, l => l.Text.StartsWith("The more I die", StringComparison.Ordinal));
    }

    /// <summary>Only those who are there are brought on to face Lugash.</summary>
    [Fact]
    public void OnlyThoseWhoAreThereFaceLugash()
    {
        static IEnumerable<RecordId> On(Played played) => played.Cues.Seen.OfType<SpawnCue>().Select(c => c.Actor);
        Assert.Equal([Lugash, Dougal, Sholeh, Baird, Donovan, Ids.Alaron], On(Play(Original, Script(0x04D1), [39])));
        Assert.Equal([Lugash, Ids.Alaron], On(Play(Fixed, Script(0x04D1), [39])));
        Assert.Equal([Lugash, Brenna, Sholeh, Donovan, Ids.Alaron], On(Play(Fixed, Script(0x04D1), [39], null, Brenna, Sholeh, Donovan)));
    }

    /// <summary>Dougal's death is in the journal as the thief's only if he was one.</summary>
    [Fact]
    public void DougalDiesForTheHornOnlyIfHeDid()
    {
        var journal = RecordId.Parse("aidyn:journal/70");
        bool Told(PluginSet set, params int[] flags)
        {
            var game = GameState.NewGame(set);
            foreach (var flag in flags)
                game.Flags.Set(Flag(flag), true);
            _ = game.Flags.IsSet(Flag(5001));
            return game.Flags.JournalOrder.Contains(journal);
        }
        Assert.True(Told(Original, 582));
        Assert.False(Told(Fixed, 582));
        Assert.True(Told(Fixed, 581, 582));
        var scene = Play(Fixed, Script(0x04EF), [], null, Dougal);
        Assert.True(scene.Game.Flags.IsSet(RecordId.Parse("fixes:flag/dougal_died_for_the_horn")));
    }

    /// <summary>Arturo says he'll be by the bridge until Terminor is reached, and Godric, asked to stay behind by Niesen's scene, is sent to Talewok, where he waits.</summary>
    [Fact]
    public void WhereTheySayTheyllWait()
    {
        Assert.Contains(Play(Fixed, RecordId.Parse("fixes:script/ask_arturo"), [], null, Arturo).Lines, l => l.Text.Contains("bridge near Port Saiid", StringComparison.Ordinal));
        Assert.Contains(Play(Fixed, RecordId.Parse("fixes:script/ask_arturo"), [], [363], Arturo).Lines, l => l.Text.Contains("inn at Terminor", StringComparison.Ordinal));
        var game = GameState.NewGame(Fixed);
        Assert.True(game.AddMember(Godric));
        game.Flags.Set(RecordId.Parse("fixes:flag/asked_for_niesen"), true);
        var runner = game.RunScript(Fixed.Get<ScriptRecord>(RecordId.Parse("fixes:script/ask_godric")), new CueLog());
        runner.Start();
        List<string> said = [];
        while (runner.Status != ScriptStatus.Ended)
        {
            said.Add(runner.Page!.Line.Text);
            if (runner.Page.Choices.Count == 0)
                runner.Continue();
            else
                runner.Choose(0);
        }
        Assert.Contains(said, l => l.Contains("wait in Talewok", StringComparison.Ordinal));
        Assert.DoesNotContain(said, l => l.Contains("Terminor", StringComparison.Ordinal));
        Assert.False(game.Party.Contains(Godric));
    }

    // ---- On their stages --------------------------------------------------------------------------------------------------

    /// <summary>Scenes that the original never plays go through where they're staged, with everyone finding their marks: Farris and the Staff in all three places, and Brenna with her axe and armor.</summary>
    [Theory]
    [InlineData("0/M20/3", 565)]
    [InlineData("0/Q20/2", 565)]
    [InlineData("0/R20/2", 565)]
    [InlineData("0/M06/4", 93)]
    public void TheScenesPlayOnTheirStages(string place, int done)
    {
        var slash = place.LastIndexOf('/');
        var chunk = Fixed.Get<ChunkRecord>(RecordId.Parse($"aidyn:chunk/{place[..slash]}"));
        var staged = chunk.Objects.OfType<ScriptObject>().Single(o => o.Index.ToString() == place[(slash + 1)..]);
        var host = HeadlessHost.NewGame(Fixed);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        if (done == 93)
        {
            foreach (var companion in new[] { Brenna, Abrecan, Rheda })
                Assert.True(host.Game.AddMember(companion));
            host.Conversations = new Takes(61);
        }
        host.Session.Cue(Fixed.Get<ScriptRecord>(staged.Plays!), new ScriptStart(staged.Marks), staged.Stage ?? chunk.Id);
        CutScene? scene = null;
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            scene ??= h.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().LastOrDefault()?.Scene is { } s && s.Runner.Script.Id == staged.Plays ? s : null;
            return scene is { Over: true };
        }, 120_000));
        Assert.Null(scene!.Runner.Ending!.Fault);
        Assert.Empty(scene.Problems);
        Assert.Empty(host.Warnings);
        Assert.True(host.Game.Flags.IsSet(Flag(done)));
        if (done == 93)
            Assert.Equal([1, 1], new[] { 0x070F, 0x0502 }.Select(i => host.Game.Party.Inventory.Count(RecordIds.Item(i))));
    }

    private sealed class Takes(int node) : IConversationPolicy
    {
        public int ReadTicks => 0;

        public int Choose(ChoiceContext page) => page.Page.Choices.Index().FirstOrDefault(c => c.Item.Node == node).Index;
    }
}
