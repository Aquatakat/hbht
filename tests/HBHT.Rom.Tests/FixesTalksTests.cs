using HBHT.Core;
using HBHT.Core.Headless;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The bugfix mod's fixes to conversations (<c>Import/Fixes/talks.json</c>, docs/systems/bugfix-mod.md#talks), each played with the mod and without.</summary>
public sealed class FixesTalksTests(Na10Import fixture, ITestOutputHelper output)
{
    private static readonly RecordId Abrecan = Entity(0x023E), Arturo = Entity(0x0240), Baird = Entity(0x0241), Becan = Entity(0x0242), Brenna = Entity(0x0243), Donovan = Entity(0x0246),
        Godric = Entity(0x0248), Golnar = Entity(0x0294), Gotzone = Entity(0x0234), Niesen = Entity(0x024A), Rheda = Entity(0x024C);

    private static readonly RecordId Message = RecordId.Parse("fixes:flag/message_for_becan"), HasMessage = RecordId.Parse("fixes:flag/becan_has_message"), ToldLater = RecordId.Parse("fixes:flag/rheda_told_later");

    private PluginSet Original => fixture.Data.Set;

    private PluginSet Fixed => fixture.Data.Fixed;

    private sealed record Said(int Node, RecordId? Who, string Text);

    private static GameState Game(PluginSet set, IEnumerable<int> flags, params RecordId[] companions)
    {
        var game = GameState.NewGame(set);
        foreach (var companion in companions)
            Assert.True(game.AddMember(companion), companion.ToString());
        foreach (var flag in flags)
            game.Flags.Set(Flag(flag), true);
        return game;
    }

    /// <summary>
    /// Plays a script, taking the choices of these nodes in order, and returns its lines and the choices taken. It stops at the first menu past them. A node that the mod added is numbered
    /// -1 and on, in the order of their names.
    /// </summary>
    private List<Said> Play(GameState game, int script, params int[] choices)
    {
        var record = game.Plugins.Get<ScriptRecord>(Script(script));
        var own = Original.Get<ScriptRecord>(Script(script)).Nodes.Max(n => n.Index);
        var runner = game.RunScript(record, new CueLog());
        runner.Start();
        List<Said> said = [];
        void Says(ScriptLine line) => said.Add(new(line.Node > own && line.Called is null ? own - line.Node : line.Node, line.Speaker, line.Text));
        var taken = 0;
        for (var moves = 0; runner.Status != ScriptStatus.Ended; moves++)
        {
            Assert.True(moves < 1000, "The talk doesn't end.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.Resume();
                continue;
            }
            var page = runner.Page!;
            Says(page.Line);
            if (page.Choices.Count == 0)
            {
                runner.Continue();
                continue;
            }
            if (taken == choices.Length)
                break;
            var choice = page.Choices.ToList().FindIndex(c => c.Node == choices[taken]);
            Assert.True(choice >= 0, $"{choices[taken]} isn't among {string.Join(", ", page.Choices.Select(c => c.Node))}");
            taken++;
            Says(page.Choices[choice]);
            runner.Choose(choice);
        }
        Assert.Equal(choices.Length, taken);
        Assert.Null(runner.Ending?.Fault);
        output.WriteLine($"0x{script:X4}: {string.Join(' ', said.Select(s => s.Node))}");
        return said;
    }

    private static int[] Nodes(IEnumerable<Said> said) => [.. said.Select(s => s.Node)];

    private bool Holds(PluginSet set, int flag, params int[] flags) => Game(set, flags).Flags.IsSet(Flag(flag));

    // ---- Gold ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0x03D7, 10, new[] { 12 })]
    [InlineData(0x03D7, 100, new[] { 16 })]
    [InlineData(0x03D7, 200, new[] { 20 })]
    [InlineData(0x04D2, 2, new[] { 15, 25, 39, 47, 55 })]
    public void WhatIsPaidIsTaken(int script, int amount, int[] choices)
    {
        foreach (var (set, change) in new[] { (Original, amount), (Fixed, -amount) })
        {
            var game = Game(set, []);
            game.Party.Gold = 1000;
            Play(game, script, choices);
            Assert.Equal(1000 + change, (int)game.Party.Gold);
        }
    }

    // ---- Flags --------------------------------------------------------------------------------------------------------------

    /// <summary>A node that set someone else's flag sets the one that the talk's other endings do.</summary>
    [Theory]
    [InlineData(0x03B9, 34, 42, 113)]
    [InlineData(0x046F, 86, 426, 408)]
    public void AGoodbyeSetsItsOwnFlag(int script, int node, int was, int now)
    {
        foreach (var (set, sets, leaves) in new[] { (Original, was, now), (Fixed, now, was) })
        {
            var game = Game(set, []);
            var runner = game.RunScript(set.Get<ScriptRecord>(Script(script)), new CueLog());
            runner.StartAt(node);
            while (runner.Status == ScriptStatus.Showing && runner.Page!.Choices.Count == 0)
                runner.Continue();
            Assert.True(game.Flags.IsSet(Flag(sets)));
            Assert.False(game.Flags.IsSet(Flag(leaves)));
        }
    }

    /// <summary>Rheda waits, and has lines for when they come back.</summary>
    [Fact]
    public void RhedaWaitsToBeHeard()
    {
        var was = Game(Original, [250]);
        Play(was, 0x040F, 9);
        Assert.False(was.Flags.IsSet(Flag(5245)));

        var game = Game(Fixed, [250]);
        Assert.Equal([6, 7, 8, 9, 10], Nodes(Play(game, 0x040F, 9)));
        Assert.True(game.Flags.IsSet(ToldLater));
        Assert.True(game.Flags.IsSet(Flag(5245)));
        Assert.Equal([2, 8, 12, 13, 14, 15, 16, 17, 18, 19, 20], Nodes(Play(game, 0x040F, 12)));
        Assert.False(game.Flags.IsSet(Flag(5245)));
    }

    [Fact]
    public void BaldricsNoteComesFromHisTaleOfElisheva()
    {
        foreach (var (set, asked, told) in new[] { (Original, true, false), (Fixed, false, true) })
        {
            foreach (var choice in new[] { 13, 16 })
            {
                var game = Game(set, []);
                Play(game, 0x046A, 5, 9, choice);
                Assert.Equal(asked, game.Flags.IsSet(Flag(398)));
            }
            var hears = Game(set, []);
            Play(hears, 0x046A, 5, 77);
            Assert.Equal(told, hears.Flags.IsSet(Flag(398)));
        }
    }

    /// <summary>The tripwire under the bridge troll counts him as beaten by 5541, which has to be clear after going another way, whoever's there.</summary>
    [Fact]
    public void GoingAnotherWayLeavesTheTrollWhereHeIs()
    {
        foreach (var (set, companions, gone) in new (PluginSet, RecordId[], bool)[] { (Original, [], false), (Original, [Donovan], true), (Fixed, [], false), (Fixed, [Donovan], false), (Fixed, [Donovan, Baird], false) })
        {
            var game = Game(set, [], companions);
            var runner = game.RunScript(set.Get<ScriptRecord>(Script(0x046B)), new CueLog());
            runner.StartAt(87);
            while (runner.Status != ScriptStatus.Ended)
            {
                if (runner.Status == ScriptStatus.Waiting)
                    runner.Resume();
                else
                    runner.Continue();
            }
            Assert.True(game.Flags.IsSet(Flag(401)));
            Assert.Equal(gone, game.Flags.IsSet(Flag(5541)));
        }
    }

    // ---- Who's there, and when ----------------------------------------------------------------------------------------------

    /// <summary>Speaking of Ardra leads to what Tamberlain knows, with the trolls among it unless they're beaten.</summary>
    [Fact]
    public void SpeakingOfArdraLeadsToWhatTamberlainKnows()
    {
        Assert.Equal(19, Play(Game(Original, []), 0x0459, 27)[^1].Node);

        var game = Game(Fixed, []);
        Assert.Equal([13, 14, 15, 53, 54, 55, 56], Nodes(Play(game, 0x0459, 27))[^7..]);
        Assert.True(game.Flags.IsSet(Flag(372)));
        Play(game = Game(Fixed, []), 0x0459, 27, 68);
        Assert.True(game.Flags.IsSet(Flag(391)));
        Play(game = Game(Fixed, []), 0x0459, 27, 76, 94);
        Assert.True(game.Flags.IsSet(Flag(400)));

        var beaten = Play(Game(Fixed, [399]), 0x0459, 27, 76, 104);
        Assert.Equal(Fixed.Get<ScriptRecord>(Script(0x0459)).NodeAt(93)!.Text, beaten[^1].Text);
        Assert.True(beaten[^1].Node < 0);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Play(Game(Fixed, [399]), 0x0459, 27, 76, 94));
    }

    /// <summary>There's one of him in the inn at a time, whether or not the trolls were beaten before he was met.</summary>
    [Fact]
    public void TheresOneTamberlainAtATime()
    {
        Assert.False(Holds(Original, 5397, 399));
        Assert.True(Holds(Fixed, 5397, 399));
        foreach (var flags in new int[][] { [], [399], [372], [372, 399], [399, 548, 551], [548, 551] })
            Assert.Equal(1, new[] { 5397, 5398, 5399 }.Count(f => Holds(Fixed, f, flags)));
        Assert.False(Holds(Fixed, 5397, 372));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheShadowAsksIfAlaronIsReady(bool crossed)
    {
        int[] flags = crossed ? [544] : [];
        Assert.Equal(crossed ? 1 : 16, Play(Game(Original, flags), 0x04E1)[0].Node);
        Assert.Equal([1, 2], Nodes(Play(Game(Fixed, flags), 0x04E1)));
    }

    [Theory]
    [InlineData(5537, new[] { 639, 320 }, true, true)]
    [InlineData(5537, new[] { 639, 320, 658 }, true, false)]
    // Brenna at the bog: there, had already, and without her.
    [InlineData(5130, new[] { 92, 414 }, false, true)]
    [InlineData(5130, new[] { 92, 414, 418 }, false, false)]
    [InlineData(5130, new[] { 92, 414, 613 }, false, false)]
    [InlineData(5130, new[] { 414 }, false, false)]
    [InlineData(5130, new[] { 92 }, false, false)]
    // Becan's shop: after supper, once he has joined, once he has left again, and once the party is back in Gwernia.
    [InlineData(5551, new int[0], true, true)]
    [InlineData(5551, new[] { 71 }, false, true)]
    [InlineData(5551, new[] { 375 }, true, false)]
    [InlineData(5551, new[] { 697 }, true, false)]
    [InlineData(5551, new[] { 71, 194 }, false, false)]
    public void AGateOpensWhenItShould(int gate, int[] flags, bool was, bool now)
    {
        Assert.Equal(was, Holds(Original, gate, flags));
        Assert.Equal(now, Holds(Fixed, gate, flags));
    }

    /// <summary>Brenna's talk, which has never been played, plays to its end where it's staged, and is had once.</summary>
    [Fact]
    public void BrennasTalkInTheBogPlays()
    {
        var (_, map, staged) = fixture.Data.Of<ScriptObject>().Single(s => s.Object.Plays == Script(0x0476));
        var host = HeadlessHost.NewGame(Fixed);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        Assert.True(host.Game.AddMember(Brenna));
        host.Game.Flags.Set(Flag(414), true);
        Assert.Equal(Flag(5130), staged.Enabled!.Flag);
        Assert.True(host.Game.Flags.IsSet(Flag(5130)));
        host.Session.Cue(Fixed.Get<ScriptRecord>(Script(0x0476)), new ScriptStart(staged.Marks), staged.Stage ?? map.Id);
        CutScene? scene = null;
        HashSet<int> lines = [];
        Assert.Equal(HostRun.Done, host.RunUntil(h =>
        {
            scene ??= h.Transitions.Select(t => t.Transition).OfType<Transition.StartCutScene>().LastOrDefault()?.Scene is { } s && s.Runner.Script.Id == Script(0x0476) ? s : null;
            if (scene?.Runner.Page is { } page)
                lines.Add(page.Line.Node);
            return scene is { Over: true };
        }, 120_000));
        Assert.Null(scene!.Runner.Ending!.Fault);
        Assert.Empty(scene.Problems);
        Assert.Empty(host.Warnings);
        Assert.Equal(Fixed.Get<ScriptRecord>(Script(0x0476)).Nodes.Where(n => !string.IsNullOrWhiteSpace(n.Text)).Select(n => n.Index).Order(), lines.Order());
        Assert.False(host.Game.Flags.IsSet(Flag(5130)));
    }

    /// <summary>Becan is never both in his shop and at the inn in Terminor.</summary>
    [Fact]
    public void BecanIsInOnePlace()
    {
        var game = Game(Fixed, [71, 131]);
        Assert.True(game.Flags.IsSet(Flag(5551)));
        Assert.True(game.AddMember(Becan));
        Assert.False(game.Flags.IsSet(Flag(5551)));
        game.RemoveMember(Becan);
        game.Flags.Set(Flag(458), true);
        Assert.True(game.Flags.IsSet(RecordId.Parse("fixes:flag/becan_waits")));
        Assert.False(game.Flags.IsSet(Flag(5551)));
    }

    // ---- Phelan's message ---------------------------------------------------------------------------------------------------

    /// <summary>Asking Phelan about Lonely Mountain, in either of his talks, is what gives Alaron the message.</summary>
    [Fact]
    public void PhelanGivesTheMessageWhenHeIsAsked()
    {
        var game = Game(Fixed, []);
        Play(game, 0x03C0, 113, 13, 15);
        Assert.False(game.Flags.IsSet(Message));
        Play(game, 0x03C0, 113, 13, 19);
        Assert.True(game.Flags.IsSet(Message));

        game = Game(Fixed, [], Abrecan, Godric);
        Play(game, 0x03A4, 27);
        Assert.True(game.Flags.IsSet(Message));
    }

    // From Becan's first words to his name.
    private static readonly int[] ToHisName = [31, 43, 53, 61];

    /// <summary>He's told he's remembered only by someone who was asked to, and once.</summary>
    [Fact]
    public void BecanIsToldWhatPhelanSaidOnce()
    {
        Assert.Equal([83, 85, 86, 87, 88, 89, 90, 91, 92], Nodes(Play(Game(Original, [28]), 0x039F, [.. ToHisName, 83]))[^9..]);

        var game = Game(Fixed, [28]);
        Assert.Equal([83, 85, 86], Nodes(Play(game, 0x039F, [.. ToHisName, 83]))[^3..]);
        Assert.True(game.Flags.IsSet(Flag(71)));

        game.Flags.Set(Message, true);
        Assert.Equal([83, 85, 86, 87, 88, 89, 90, 91, 92], Nodes(Play(game, 0x039F, [.. ToHisName, 83]))[^9..]);
        Assert.True(game.Flags.IsSet(HasMessage));
        Assert.Equal([83, 85, 86], Nodes(Play(game, 0x039F, [.. ToHisName, 83]))[^3..]);
    }

    /// <summary>He joins whether or not there's a message, and speaks of it only if there is, once he has heard it.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BecanJoinsForWhatHeHasHeard(bool message, bool told)
    {
        foreach (var full in new[] { false, true })
        {
            var game = full ? Game(Fixed, [28], Brenna, Abrecan, Godric) : Game(Fixed, [28]);
            game.Flags.Set(Message, message);
            game.Flags.Set(HasMessage, told);
            // With a full party, it stops where the first of them is asked to leave.
            var said = Play(game, 0x039F, full ? [.. ToHisName, 95, 107] : [.. ToHisName, 95]);
            var from = said.FindIndex(s => s.Node == (full ? 107 : 97)) + 1;
            var answer = said[from..].FindIndex(s => s.Who == Becan && s.Text.EndsWith("I'm in.", StringComparison.Ordinal));
            Assert.Equal(message && !told ? 4 : 0, answer);
            Assert.Equal(message, said[from + answer].Text.Contains("Phelan", StringComparison.Ordinal));
            Assert.Equal(message, game.Flags.IsSet(HasMessage));
            Assert.Equal(!full, game.Party.Contains(Becan));
        }
    }

    [Fact]
    public void AlaronSpeaksOfTheRollIfHeHasReadIt()
    {
        foreach (var read in new[] { false, true })
        {
            var last = Play(Game(Fixed, read ? [28] : []), 0x039F, ToHisName)[^1];
            Assert.Equal(read, last.Text.Contains("the roll", StringComparison.Ordinal));
            Assert.Equal(read ? 78 : last.Node, last.Node);
            // The same choices follow either way.
            Play(Game(Fixed, read ? [28] : []), 0x039F, [.. ToHisName, 79]);
        }
    }

    // ---- Lines that go by what hasn't happened ------------------------------------------------------------------------------

    /// <summary>What's said from a node on, by who's there and what has happened. A node the mod adds is below 0.</summary>
    [Theory]
    // The dryad: won over, and won over and fought since.
    [InlineData(0x03FA, new[] { 218, 228 }, new int[0], new int[0], new[] { 38, 39, 40 }, new[] { -2 })]
    [InlineData(0x03FA, new[] { 218, 228, 229 }, new int[0], new int[0], new[] { 38, 39, 40 }, new[] { 38, 39, 40 })]
    // Gotzone's: before the King, and after him, without Oriana's news.
    [InlineData(0x03BB, new int[0], new int[0], new int[0], new[] { 7, 8, 9, 50 }, new[] { 7, 8, 9, 50 })]
    [InlineData(0x03BB, new[] { 140 }, new int[0], new int[0], new[] { 7, 8, 9, 50 }, new[] { 7, 8, 9, -3, 77, 78 })]
    // With it: the King told him of the goblins or didn't.
    [InlineData(0x03BB, new[] { 101, 140, 145 }, new int[0], new[] { 42 }, new[] { 7, 8, 9, 13, 15, 17, 42, 43, 44, 45, 46, 70, 71, 72, 73, 77, 78 }, new[] { 7, 8, 9, 13, 15, 17, 42, 43, 44, 45, 46, 70, 71, 72, 77, 78 })]
    [InlineData(0x03BB, new[] { 101, 140 }, new int[0], new[] { 42 }, new[] { 7, 8, 9, 13, 15, 17, 42, 43, 44, 45, 46, 49, 50 }, new[] { 7, 8, 9, 13, 15, 17, 42, 43, 44, 45, 46, 77, 78 })]
    // Godric, having owned up to the gold and not.
    [InlineData(0x044B, new[] { 331 }, new int[0], new[] { 13 }, new[] { 8, 11, 12, 13, 14 }, new[] { 8, 11, 12, 13, 14 })]
    [InlineData(0x044B, new int[0], new int[0], new[] { 13 }, new[] { 8, 11, 12, 13, 14 }, new[] { 8, 11, 12, 13, -2, 29, 30, 31, 33, 35, 37 })]
    // The campfire with Arturo and without.
    [InlineData(0x0432, new int[0], new[] { 0x0240 }, new[] { 42 }, null, new[] { 42, 44, 45, 46, 47, 48, 49, 50, 51, 52, 54, 56, 58, 59, 40 })]
    [InlineData(0x0432, new int[0], new int[0], new[] { 42 }, new[] { 42, 44, 45, 46, 47, 48, 49, 50, 51, 52, 54, 56, 58, 59, 30, 31, 32, 33, 34, 35, 37, 38, 40 }, new[] { 42, 44, 45, 46, 47, 48, 49, -2, 58, 59, 40 })]
    public void ALineGoesByWhatHasHappened(int script, int[] flags, int[] companions, int[] choices, int[]? was, int[] now)
    {
        RecordId[] party = [.. companions.Select(Entity)];
        // The campfire's talk before the choice is the same whatever follows.
        int[] From(List<Said> said) => script == 0x0432 ? Nodes(said.SkipWhile(s => s.Node != choices[0])) : Nodes(said);
        if (was is not null)
            Assert.Equal(was, From(Play(Game(Original, flags, party), script, choices)));
        Assert.Equal(now, From(Play(Game(Fixed, flags, party), script, choices)));
    }

    /// <summary>Pandara says nothing of where the Amaranth is, and names it where she speaks of it next.</summary>
    [Fact]
    public void PandaraKnowsTheAmaranthIsFound()
    {
        Assert.Contains(Play(Game(Original, [222]), 0x03FC, 26, 43), s => s.Node == 53);
        var said = Play(Game(Fixed, [222]), 0x03FC, 26, 43);
        Assert.DoesNotContain(said, s => s.Node == 53);
        Assert.Contains("the Amaranth", said.Single(s => s.Node == 56).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AmannSpeaksOfTheIsland()
    {
        foreach (var (choice, node) in new[] { (5, 9), (12, 16) })
        {
            Assert.Matches("port|town", Play(Game(Original, []), 0x0423, choice).Single(s => s.Node == node).Text);
            Assert.DoesNotMatch("port|town", Play(Game(Fixed, []), 0x0423, choice).Single(s => s.Node == node).Text);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BecanShowsTheBannerIfItWasFound(bool found)
    {
        int[] flags = found ? [155] : [];
        bool Shows(PluginSet set) => Play(Game(set, flags, Becan), 0x03D2).Exists(s => s.Node == 60);
        Assert.True(Shows(Original));
        Assert.Equal(found, Shows(Fixed));
    }

    // ---- Links --------------------------------------------------------------------------------------------------------------

    /// <summary>Each of the subjects that Alaron can tell Brenna of ends without running on into the next.</summary>
    [Theory]
    [InlineData(34, 67, new[] { 34, 49, 50, 39, 40, 41, 43, 44, 46 })]
    [InlineData(66, 81, new[] { 66, 77 })]
    public void TheTalkAboutPandaraKeepsToItsSubject(int subject, int next, int[] now)
    {
        Assert.Contains(Play(Game(Original, [], Brenna), 0x03FD, subject), s => s.Node >= next);
        Assert.Equal(now, Nodes(Play(Game(Fixed, [], Brenna), 0x03FD, subject))[^now.Length..]);
    }

    [Fact]
    public void AlaronsAnswersAfterRooughahHaveTheirFirstLines()
    {
        Assert.DoesNotContain(Play(Game(Original, [], Brenna), 0x04F7), s => s.Node is 70 or 96);
        foreach (var party in new RecordId[][] { [], [Brenna], [Entity(0x024D)], [Brenna, Entity(0x024D), Baird] })
        {
            var nodes = Nodes(Play(Game(Fixed, [], party), 0x04F7)).ToList();
            Assert.Equal(nodes.IndexOf(70) + 1, nodes.IndexOf(71));
            Assert.Equal(nodes.IndexOf(96) + 1, nodes.IndexOf(97));
            Assert.True(nodes.Contains(70) && nodes.Contains(96));
        }
    }

    [Fact]
    public void NiesenAsksAlaronWithoutRheda()
    {
        static bool Asks(List<Said> said) => said.Exists(s => s.Node == 19) && said.Exists(s => s.Node == 21);
        Assert.False(Asks(Play(Game(Original, [], Niesen), 0x048F)));
        Assert.True(Asks(Play(Game(Fixed, [], Niesen), 0x048F)));
        Assert.True(Asks(Play(Game(Fixed, [], Niesen, Rheda), 0x048F)));
    }

    // ---- Who says it --------------------------------------------------------------------------------------------------------

    /// <summary>Who says a line, and that the line and the choices beside it are still told apart.</summary>
    [Fact]
    public void LinesAreSaidByWhoSaysThem()
    {
        RecordId? By(PluginSet set, int script, int node) => set.Get<ScriptRecord>(Script(script)).NodeAt(node)!.Speaker;
        foreach (var (script, node, who) in new[] { (0x04CB, 20, Golnar), (0x04CB, 25, Golnar), (0x045E, 49, Baird) })
        {
            Assert.NotEqual(who, By(Original, script, node));
            Assert.Equal(who, By(Fixed, script, node));
        }
        // Every choice of these talks is Alaron's.
        foreach (var script in new[] { 0x0375, 0x038E, 0x03AC, 0x03BB, 0x03DB })
        {
            bool Others(PluginSet set) => set.Get<ScriptRecord>(Script(script)) is var s
                && s.Nodes.Where(n => n.Kind == ScriptNodeKind.Menu).SelectMany(n => n.Links ?? []).Any(l => s.NodeAt(l) is { Text: not null, Speaker: { } by } && by != Ids.Alaron);
            Assert.True(Others(Original), $"0x{script:X4}");
            Assert.False(Others(Fixed), $"0x{script:X4}");
        }
        Assert.Contains(Play(Game(Fixed, []), 0x03BB, 51), s => s.Who == Gotzone);
    }

    [Fact]
    public void WordsArePutRight()
    {
        foreach (var (script, node, wrong, right) in new[]
        {
            (0x03B8, 45, "Lloyd", "Phelan"), (0x0475, 27, "or with you", "or without you"), (0x0477, 24, "Are saying", "Are you saying"), (0x0487, 41, "it though", "it through"),
            (0x048F, 132, "it's own", "its own"), (0x0490, 90, "I  in", "I be in"),
        })
        {
            Assert.Contains(wrong, Original.Get<ScriptRecord>(Script(script)).NodeAt(node)!.Text, StringComparison.Ordinal);
            Assert.Contains(right, Fixed.Get<ScriptRecord>(Script(script)).NodeAt(node)!.Text, StringComparison.Ordinal);
        }
    }
}
