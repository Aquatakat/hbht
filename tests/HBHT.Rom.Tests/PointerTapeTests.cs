using System.IO.Compression;
using HBHT.Core.Menus;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The pointer on a session's tape (docs/systems/recordings.md): what the mouse does in a menu, recorded as it's played, does the same
/// in a replay, which has no view and so nothing laid out.
/// </summary>
public sealed class PointerTapeTests(Na10Import fixture, ITestOutputHelper output)
{
    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>Opens C-down's menu on the first turn whose member has spells enough to scroll, turns the wheel over it, and lets the button go.</summary>
    /// <param name="older">The recording, if its tape is to have the wheel's turn on it, as it did before the view kept how far the list is scrolled.</param>
    private sealed class Wheeler(SessionRecording? older) : IBattlePolicy
    {
        private int _open;

        public int? Chosen { get; private set; }

        public PlayerInput Tick(HeadlessHost host, Battle battle)
        {
            var still = new PlayerInput(Vector2.Zero);
            if (Chosen is not null || battle.Over || battle.Fade.Fading)
                return still;
            if (battle.Menu is { } menu)
            {
                if (++_open == 5)
                {
                    var held = new BattleMenuModel(new MenuClock());
                    held.Show(menu);
                    var run = new MenuRun(host.Session.Game.Plugins, held);
                    run.Update();
                    Assert.True(run.Turn(MenuModels.HeldRows, 4, out var carried));
                    var row = carried!.Value.Row;
                    if (older is not null)
                    {
                        older.Event(TapeEvent.Pointing(Pointed.BattleScroll, 4));
                        menu.Point(row);
                    }
                    else
                    {
                        Assert.True(host.Point(Pointed.BattleMenu, row));
                    }
                }
                else if (_open == 10)
                {
                    Chosen = menu.Cursor;
                    host.Press(MenuAction.DetailsRelease);
                }
            }
            else if (battle is { WaitsOnPlayer: true, State: CombatState.Turn, Current: { } c } && host.Session.Drawing!.TakesPresses)
            {
                host.Press(battle.SpellRows(c).Count > 7 ? MenuAction.Details : MenuAction.TabPrevious);
            }
            return still;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWheelOverABattlesHeldMenuChoosesTheSameRowInAReplay(bool older)
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var game = StorySaves.Game(Data.Set, 'C');
            var wizard = game.Party.Members.First(m => m.Spells.Count > 0);
            foreach (var spell in Data.Set.All<SpellRecord>("spell").Where(s => wizard.FindSpell(s.Id) is null).Take(12))
                wizard.LearnSpell(spell);
            var host = HeadlessHost.From(game, HeadlessOptions.Default, opening: false, recording: recording);
            var wheeler = new Wheeler(older ? recording : null);
            host.Battles = wheeler;
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            // A second of trek first, so the cue falls after a tick on the tape.
            host.RunUntil(_ => false, 60);
            var (objectId, _, party) = Data.Of<PartyObject>().Single(p => p.Id == RecordId.Parse("aidyn:mapobject/0/O17/4"));
            var (place, terrain) = host.Session.Trek.Here();
            host.Session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, objectId, party, place, terrain, ambush: false));
            // The replay has no cue on its tape: it's cued on the same tick below.
            var cued = recording.Tick;
            Assert.Equal(HostRun.Done, host.RunUntil(_ => wheeler.Chosen is not null, 20_000));
            recording.Dispose();
            Assert.True(wheeler.Chosen > 0, "the wheel moved the cursor");

            var rows = new List<int>();
            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            TapeReplay.Run(Data.Set, tape, visit: (replay, tick) =>
            {
                if (tick.Tick == cued - 1)
                    replay.Session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, objectId, party, place, terrain, ambush: false));
                if (replay.Session.Battle?.Menu is { } menu)
                    rows.Add(menu.Cursor);
            });
            output.WriteLine($"chosen {wheeler.Chosen}; replayed {string.Join(' ', rows)}");
            Assert.Equal(wheeler.Chosen, rows[^1]);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Leaves the menus to the test's own presses.</summary>
    private sealed class HandsOff : IMenuPolicy
    {
        public MenuAction Press(HeadlessHost host, PauseMenu menu) => MenuAction.None;

        public int? Popup(HeadlessHost host, TrekPopup popup) => null;
    }

    /// <summary>Every cursor and page of the menu that's up, as the pointer or a press leaves them.</summary>
    private static string Cursors(GameSession session)
    {
        var menu = session.Menu;
        if (!menu.IsOpen)
            return $"{session.Mode}";
        var party = menu.Window.Menu;
        var system = menu.System;
        return string.Join(' ', session.Mode, menu.Tab, party.Member, party.List, party.Inventory.Cursor, party.Skills.Cursor,
            party.Spells.Cursor, party.Stats.Cursor, system.Page, system.Items.Cursor, system.Question?.Choices.Cursor,
            system.Options?.Page, system.Options?.Rows.Cursor, system.Options?.Prompt is not null, system.Rename?.Key,
            system.Saves?.Slot, system.Saves?.Actions.Cursor, menu.World.Cursor, menu.World.Journal is not null);
    }

    /// <summary>
    /// Plays <paramref name="play"/> from story save C with a recording, then its tape: every tick of the replay has the menus' cursors where
    /// they were, and nothing on the tape was refused.
    /// </summary>
    /// <param name="under">What the tape is played again with, or null for what it was recorded with.</param>
    private void PlaysAgain(Action<HeadlessHost, Action<int>> play, Action<string>? onTape = null, PluginSet? under = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            // Not this computer's own saves, which a replay hasn't got.
            var host = HeadlessHost.From(StorySaves.Game(Data.Set, 'C'), HeadlessOptions.Default with { SavesFolder = Path.Combine(root, "saves") }, opening: false, recording: recording);
            host.Menus = new HandsOff();
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            var played = Enumerable.Repeat("", (int)recording.Tick).ToList();
            play(host, ticks =>
            {
                for (var i = 0; i < ticks; i++)
                {
                    host.Step();
                    played.Add(Cursors(host.Session));
                }
            });
            recording.Dispose();
            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            onTape?.Invoke(tape);
            var result = TapeReplay.Run(under ?? Data.Set, tape, visit: (replay, tick) =>
            {
                if (played[(int)tick.Tick] is { Length: > 0 } was)
                    Assert.Equal((tick.Tick, was), (tick.Tick, Cursors(replay.Session)));
            });
            output.WriteLine(result.ToString());
            Assert.Empty(result.Problems);
            Assert.True(result.Matched, result.ToString());
            Assert.Equal(played.Count, result.Played);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Opens the pause menu on its Party tab.</summary>
    private static void OpenMenu(HeadlessHost host, Action<int> run)
    {
        Assert.Equal(PressOutcome.MenuOpened, host.Press(MenuAction.Start));
        run(200);
        host.Press(MenuAction.TabNext);
        run(60);
        Assert.Equal(PauseTab.Party, host.Session.Menu.Tab);
    }

    [Fact]
    public void ThePointerInThePauseMenuPlaysAgainFromTheTape() => PlaysAgain((host, run) =>
    {
        OpenMenu(host, run);
        var menu = host.Session.Menu;
        var party = menu.Window.Menu;

        // The Party tab: the wheel scrolls the list, which is only its menu's to know, and a hover puts the cursor on a row.
        Assert.False(host.Point(Pointed.Scroll, 3));
        Assert.Equal(0, party.Inventory.Cursor);
        run(2);
        Assert.True(host.Point(Pointed.Row, 5));
        Assert.Equal(5, party.Inventory.Cursor);
        run(2);
        Assert.False(host.Point(Pointed.Choice, 1));
        Assert.False(host.Point(Pointed.BattleMenu, 1));

        // The System tab: Options by a hover and A, a key bound on its Controls page at its prompt, and back.
        host.Press(MenuAction.TabPrevious);
        run(60);
        var system = menu.System;
        Assert.True(host.Point(Pointed.Row, system.Items.Rows.ToList().IndexOf(SystemItem.Options)));
        host.Press(MenuAction.Accept);
        run(20);
        Assert.True(host.Point(Pointed.Row, 3));
        host.Press(MenuAction.Accept);
        run(20);
        Assert.Equal(OptionsPage.Controls, system.Options!.Page);
        Assert.True(host.Point(Pointed.Row, 7));
        run(2);
        Assert.Equal(7, system.Options.Rows.Cursor);
        host.Press(MenuAction.Accept);
        run(2);
        Assert.NotNull(system.Options.Prompt);
        Assert.True(host.Session.Bind("Key:P"));
        host.Recording!.Event(new TapeEvent(TapeEventKind.Bind, "Key:P"));
        Assert.False(host.Session.Bind("Key:O"));
        run(2);
        Assert.Null(system.Options.Prompt);
        host.Press(MenuAction.Back);
        run(20);
        host.Press(MenuAction.Back);
        run(20);

        // Quit Game's question, its last choice by a hover, which keeps the game.
        Assert.True(host.Point(Pointed.Row, system.Items.Rows.Count - 1));
        host.Press(MenuAction.Accept);
        run(20);
        Assert.True(host.Point(Pointed.Choice, 2));
        Assert.Equal(2, system.Quitting!.Choices.Cursor);
        host.Press(MenuAction.Accept);
        run(20);
        Assert.Null(system.Quitting);

        // The World tab's Journal.
        host.Press(MenuAction.TabNext);
        run(60);
        host.Press(MenuAction.TabNext);
        run(60);
        Assert.Equal(PauseTab.World, menu.Tab);
        Assert.True(host.Point(Pointed.Row, (int)WorldChoice.Journal));
        host.Press(MenuAction.Accept);
        run(20);
        Assert.NotNull(menu.World.Journal);
    });

    /// <summary>
    /// The stick held repeats on the core's ticks, so the tape has to say when it was pressed and let go. Before it did, a replay moved
    /// the cursor by the press alone.
    /// </summary>
    [Fact]
    public void AStickHeldInAMenuPlaysAgainFromTheTape() => PlaysAgain((host, run) =>
    {
        OpenMenu(host, run);
        var list = host.Session.Menu.Window.Menu.Inventory;
        host.Hold(MenuAction.Down);
        run(StickRepeat.DelayTicks + 3 * StickRepeat.EveryTicks);
        host.LetGo(MenuAction.Down);
        run(40);
        Assert.Equal(5, list.Cursor);
    });

    /// <summary>What a menu asks for is done only while it's up, and only what it can ask for.</summary>
    [Fact]
    public void WhatAMenuAsksForIsRefusedWhereAButtonWouldBe()
    {
        var host = HeadlessHost.From(StorySaves.Game(Data.Set, 'C'), HeadlessOptions.Default, opening: false);
        host.Menus = new HandsOff();
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Popup, MenuModels.Accept));
        var use = host.Session.Trek.Use;
        use.Tell("A message.");
        host.RunUntil(_ => use.Popup!.IsOpen, 20);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Conversation, MenuModels.Accept));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Popup, "volume", 5));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Popup, MenuModels.Accept, 1));
        Assert.NotNull(use.Popup);
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Popup, MenuModels.Back));
        Assert.True(use.Popup is null or { IsClosed: true });
    }

    /// <summary>The pause menu's menus that are records, the Theatre's page and the question over it all, ask for what a button does there, on the tape, and for nothing where they aren't what's up.</summary>
    [Fact]
    public void ThePauseMenusOwnAsksPlayAgainFromTheTape() => PlaysAgain(PlayTheMenus);

    /// <summary>The World tab and the journal over it ask for a tab, the journal's opening and closing on the tape, and for nothing where the other's up.</summary>
    [Fact]
    public void TheWorldTabsAndTheJournalsAsksPlayAgainFromTheTape() => PlaysAgain((host, run) =>
    {
        OpenMenu(host, run);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.World, MenuModels.Accept));
        host.Press(MenuAction.TabNext);
        run(60);
        var menu = host.Session.Menu;
        Assert.Equal(PauseTab.World, menu.Tab);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Journal, MenuModels.Back));
        Assert.True(host.Point(Pointed.Row, (int)WorldChoice.Journal));
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.World, MenuModels.Accept));
        run(20);
        var journal = menu.World.Journal!;
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.World, MenuModels.TabPrevious));
        host.Press(MenuAction.Up);
        run(1);
        Assert.Equal(-1, journal.Scrolling);
        run(20);
        // What a tape from when an entry could be pointed at has.
        Assert.True(host.Point(Pointed.Row, 3));
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Journal, MenuModels.Back));
        run(40);
        Assert.Null(menu.World.Journal);
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.World, MenuModels.TabPrevious));
        run(60);
        Assert.Equal(PauseTab.Party, menu.Tab);
    }, tape =>
    {
        // A click on the entry too, which one from then has as what the journal was asked for.
        const string Point = """{"e":"Point","x":"row","n":3}""", Ask = """{"e":"Ask","x":"journal/read","n":3,"o":"Taken"}""";
        string text;
        using (var read = new StreamReader(new GZipStream(File.OpenRead(tape), CompressionMode.Decompress)))
            text = read.ReadToEnd();
        Assert.Contains(Point, text, StringComparison.Ordinal);
        using (var write = new StreamWriter(new GZipStream(File.Create(tape), CompressionMode.Compress)))
            write.Write(text.Replace(Point, $"{Point}\n{Ask}", StringComparison.Ordinal));
        Assert.Single(SessionTape.Read(tape).Ticks.SelectMany(t => t.Events), e => e.Text == "journal/read");
    });

    /// <summary>The tape says what was asked and which row was pointed at, and nothing of how the menus are drawn, so it plays again under others: the Theatre's in two parts with a list each, whose rows change, and a popup that takes its time to go, both native.</summary>
    [Fact]
    public void ATapePlaysAgainUnderAnotherModsMenus()
    {
        using var temp = new TempPlugins();
        PlaysAgain(PlayTheMenus, under: Data.With(temp, ("other", OtherMenus)));
    }

    private const string OtherMenus = """
        [{ "id": "other:menu/panel", "kind": "Part", "resolution": "Lines", "parameters": { "title": { "kind": "Text" }, "asks": { "kind": "Command" } }, "elements": {
            "whole": { "width": 120, "height": 80, "group": true, "opacity": 0.8 },
            "title": { "parent": "whole", "text": "{title}", "look": "aidyn:menulook/theatre_film", "press": "asks" },
            "room": { "parent": "whole", "y": 20, "width": 120, "height": 48, "slot": true } } },
         { "id": "other:menu/film", "kind": "Part", "resolution": "Lines", "parameters": { "says": { "kind": "Text" }, "lit": { "kind": "Flag" } }, "elements": {
            "film": { "width": "fill", "height": 14, "change": { "on": "lit", "ticks": 16 } },
            "says": { "parent": "film", "text": "{says}", "look": "aidyn:menulook/theatre_film" } } },
         { "patch": "aidyn:menu/popup", "resolution": "Native", "fadeOut": 40 },
         { "patch": "aidyn:menu/theatre", "resolution": "Native", "elements": { "title": null, "films": null, "film": null, "above": null, "below": null,
            "one": { "parent": "page", "menu": "other:menu/panel", "with": { "title": "One", "asks": "back" } },
            "two": { "parent": "page", "x": 170, "menu": "other:menu/panel", "with": { "title": "Two" } },
            "one_list": { "parent": "one", "width": 120, "height": 48, "stack": "Column", "rows": { "bind": "films", "as": "film" }, "scroll": { "ticks": 12 } },
            "two_list": { "parent": "two", "width": 120, "height": 48, "stack": "Column", "rows": { "bind": "films", "as": "film" }, "scroll": {} },
            "one_film": { "parent": "one_list", "width": "fill", "menu": "other:menu/film", "with": { "says": { "bind": "film.text" }, "lit": { "bind": "film.chosen" } } },
            "two_film": { "parent": "two_list", "width": "fill", "menu": "other:menu/film", "with": { "says": { "bind": "film.text" }, "lit": { "bind": "film.chosen" } } } } }]
        """;

    private static void PlayTheMenus(HeadlessHost host, Action<int> run)
    {
        OpenMenu(host, run);
        host.Press(MenuAction.TabPrevious);
        run(60);
        var system = host.Session.Menu.System;
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Theatre, MenuModels.Back));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Popup, MenuModels.Accept));

        Assert.True(host.Point(Pointed.Row, system.Items.Rows.ToList().IndexOf(SystemItem.Theater)));
        host.Press(MenuAction.Accept);
        run(10);
        Assert.Equal(SystemPage.Theatre, system.Page);
        Assert.True(host.Point(Pointed.Row, 2));
        run(3);
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Theatre, MenuModels.Back));
        run(10);
        Assert.Equal(SystemPage.List, system.Page);

        Assert.True(host.Point(Pointed.Row, system.Items.Rows.ToList().IndexOf(SystemItem.Quit)));
        host.Press(MenuAction.Accept);
        run(5);
        var asked = host.Session.Menu.Popup!;
        Assert.Equal(PopupAbout.Warning, asked.About);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Theatre, MenuModels.Back));
        Assert.True(host.Point(Pointed.Choice, 2));
        Assert.Equal(2, asked.Cursor);
        run(3);
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Popup, MenuModels.Accept));
        Assert.Equal((true, (IPopup?)null), (asked.IsClosed, host.Session.Menu.Popup));
        run(5);
        // The menu closes, and trek goes on.
        host.Press(MenuAction.Back);
        run(200);
        Assert.False(host.Session.Menu.IsOpen);
    }

    /// <summary>The Party tab's menus ask for a member, a list and a tab, and the skill's popup and the details for no more than a button does there, all of it on the tape.</summary>
    [Fact]
    public void ThePartyTabsAsksPlayAgainFromTheTape() => PlaysAgain(PlayThePartyTab);

    /// <summary>So they do under another mod's, native, with every member's row at once and no list but the inventory.</summary>
    [Fact]
    public void ThePartyTabsTapePlaysAgainUnderAnotherModsMenu()
    {
        using var temp = new TempPlugins();
        PlaysAgain(PlayThePartyTab, under: Data.With(temp, ("other", """
            [{ "id": "other:menu/party", "kind": "Party", "resolution": "Native", "elements": {
                "all": { "width": "100%", "height": "100%", "stack": "Row", "rows": { "bind": "party", "as": "one" } },
                "one_name": { "parent": "all", "width": "fill", "text": "{one.name}", "look": "aidyn:menulook/party_row", "press": "member" },
                "items": { "at": [0, 1], "width": 300, "height": 90, "stack": "Column", "rows": { "bind": "items", "as": "item" }, "scroll": { "ticks": 9 } },
                "item": { "parent": "items", "text": "{item.name}", "look": "aidyn:menulook/party_row" } } },
             { "patch": "aidyn:menu/crafting", "fadeOut": 40 },
             { "patch": "aidyn:game/0", "menus": { "Party": "other:menu/party" } }]
            """)));
    }

    private static void PlayThePartyTab(HeadlessHost host, Action<int> run)
    {
        OpenMenu(host, run);
        var tab = host.Session.Menu.Window.Menu;
        Assert.True(tab.Party.Members.Count() > 2);
        // Each member by their row, that of the one who's shown doing nothing, sent on before the last have changed places.
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ShowsMember, tab.Member));
        foreach (var row in new[] { 2, 0, 1 })
        {
            Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ShowsMember, row));
            Assert.Equal(row, tab.Member);
            run(4);
        }
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ShowsMember, 9));
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ListPrevious));
        Assert.Equal(PartyList.Stats, tab.List);
        run(5);
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ListPrevious));
        Assert.Equal(PartyList.Skills, tab.List);
        run(30);

        // With the details up, nothing is asked for but by them, who ask for nothing.
        host.Press(MenuAction.Details);
        run(8);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ShowsMember, 0));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Details, MenuModels.Accept));
        Assert.Equal(1, tab.Member);
        host.Press(MenuAction.DetailsRelease);
        run(12);
        Assert.False(tab.HasPopup);

        // No other window's, and what's under a tab that isn't open isn't asked.
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Barter, MenuModels.Accept));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Crafting, MenuModels.Accept));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Hint, MenuModels.Accept));
        Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.TabPrevious));
        run(60);
        Assert.Equal(PauseTab.System, host.Session.Menu.Tab);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ShowsMember, 0));
        host.Press(MenuAction.TabNext);
        run(60);

        // A skill's popup takes what's asked while it's up.
        for (var who = 0; who < tab.Party.Members.Count(); who++)
        {
            if (tab.Skills.Rows.ToList().FindIndex(r => r.Skill == Core.Characters.Skill.Healer || r.Skill == Core.Characters.Skill.Alchemist) is >= 0 and var skill)
            {
                Assert.True(host.Point(Pointed.Row, skill));
                host.Press(MenuAction.Accept);
                run(8);
                if (tab.Crafting is not null)
                {
                    Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, MenuModels.ListNext));
                    Assert.NotEqual(PressOutcome.Ignored, host.Ask(MenuKind.Crafting, MenuModels.Back));
                    run(8);
                    Assert.Null(tab.Crafting);
                    return;
                }
                if (tab.Message is not null)
                    host.Press(MenuAction.Back);
                run(12);
            }
            host.Press(MenuAction.MemberLeft);
            run(20);
        }
        Assert.Fail("No one here has a skill to make or heal with.");
    }

    /// <summary>The System tab's pages ask for what the stick and A do there, by name, and each only while it's up.</summary>
    [Fact]
    public void TheSystemTabsAsksPlayAgainFromTheTape() => PlaysAgain(PlayTheSystemTab);

    /// <summary>And under a mod's that show other rows, in other shapes, at the window's own pixels: what's asked for is of the core's rows.</summary>
    [Fact]
    public void TheSystemTabsTapePlaysAgainUnderAnotherModsMenus()
    {
        using var temp = new TempPlugins();
        PlaysAgain(PlayTheSystemTab, under: Data.With(temp, ("other", """
            [{ "patch": "aidyn:menu/system", "resolution": "Native", "fadeIn": 60, "elements": { "paper_item": { "visible": { "bind": "item.item", "is": "Quit" } } } },
             { "patch": "aidyn:menu/options", "resolution": "Native", "elements": { "paper_main_rows": null, "paper_controls_rows": { "scroll": { "ticks": 50 } } } },
             { "patch": "aidyn:menu/saves", "elements": { "paper_action": null } },
             { "patch": "aidyn:menu/naming", "elements": { "paper_key": { "x": 40 } } }]
            """)));
    }

    private static void PlayTheSystemTab(HeadlessHost host, Action<int> run)
    {
        OpenMenu(host, run);
        // Another tab is up.
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.System, MenuModels.Accept));
        host.Press(MenuAction.TabPrevious);
        run(60);
        var system = host.Session.Menu.System;
        Choose(SystemItem.Options);
        var options = system.Options!;
        Assert.Equal(SystemPage.Options, system.Page);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.System, MenuModels.Accept));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Saves, MenuModels.Back));

        Option(OptionSetting.Audio);
        Asks(MenuKind.Options, MenuModels.Choose, 1);
        Asks(MenuKind.Options, MenuModels.SetVolume, 500);
        // A row that there isn't is nowhere for the cursor to go.
        Asks(MenuKind.Options, MenuModels.Choose, 99);
        Assert.Equal((1, Settings.MaxVolume / 2), (options.Rows.Cursor, options.Rows.Current!.Value));
        Asks(MenuKind.Options, MenuModels.Back);
        Option(OptionSetting.Video);
        var was = options.Rows.Current!.ValueName;
        Asks(MenuKind.Options, MenuModels.StepValue, 900);
        Assert.NotEqual(was, options.Rows.Current!.ValueName);
        Asks(MenuKind.Options, MenuModels.StepValue, 100);
        Assert.Equal(was, options.Rows.Current!.ValueName);
        Asks(MenuKind.Options, MenuModels.Back);

        Option(OptionSetting.RenameCharacter);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Options, MenuModels.Back));
        var name = system.Rename!.Name;
        Assert.True(host.Point(Pointed.Key, 5));
        Asks(MenuKind.Naming, MenuModels.Accept);
        Assert.NotEqual(name, system.Rename!.Name);
        Asks(MenuKind.Naming, MenuModels.Back);
        Asks(MenuKind.Options, MenuModels.Back);
        Assert.Equal(SystemPage.List, system.Page);

        Choose(SystemItem.SaveGame);
        // There's only a new one to make.
        Asks(MenuKind.Saves, MenuModels.ShowSave, 5);
        Assert.Equal((0, 1), (system.Saves!.Slot, system.Saves.Slots.Count));
        Asks(MenuKind.Saves, MenuModels.Back);
        Asks(MenuKind.System, MenuModels.TabNext);
        run(60);
        Assert.Equal(PauseTab.Party, host.Session.Menu.Tab);
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.System, MenuModels.Back));
        host.Press(MenuAction.Back);
        run(200);

        void Choose(SystemItem item)
        {
            Assert.True(host.Point(Pointed.Row, system.Items.Rows.ToList().IndexOf(item)));
            Asks(MenuKind.System, MenuModels.Accept);
        }

        void Option(OptionSetting setting)
        {
            Asks(MenuKind.Options, MenuModels.Choose, options.Rows.Rows.ToList().FindIndex(r => r.Setting == setting));
            Asks(MenuKind.Options, MenuModels.Accept);
        }

        void Asks(MenuKind kind, string command, int number = 0)
        {
            Assert.NotEqual(PressOutcome.Ignored, host.Ask(kind, command, number));
            run(20);
        }
    }

    /// <summary>A tape names what the pointer was on, and reads whatever format it says it is up to the newest.</summary>
    [Fact]
    public void ATapeKeepsWhatThePointerWasOnByItsName() => PlaysAgain((host, run) =>
    {
        OpenMenu(host, run);
        Assert.True(host.Point(Pointed.Row, 2));
        run(2);
    }, tape =>
    {
        var (header, ticks) = SessionTape.Read(tape);
        Assert.Equal(4, header.Format);
        Assert.Equal(("row", 2), ticks.SelectMany(t => t.Events).Where(e => e.Kind == TapeEventKind.Point).Select(e => (e.Text, e.Number)).Single());
        // The names tapes have had since before the menus' own were on them.
        Assert.Equal(["box", "popup", "backdrop", "battleMenu", "battleScroll"],
            new[] { Pointed.Box, Pointed.Popup, Pointed.Backdrop, Pointed.BattleMenu, Pointed.BattleScroll }.Select(p => TapeEvent.Pointing(p, 0).Text));
    });
}
