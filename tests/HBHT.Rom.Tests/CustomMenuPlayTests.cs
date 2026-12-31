using HBHT.Core;
using HBHT.Core.Events;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Menus of a mod's own played in trek over NA 1.0 (docs/systems/menus.md#a-menu-of-a-mods-own): opened by a trigger, a script and an item, worked by the pad's buttons and the pointer, one over
/// another, and what careless and hostile ones do.
/// </summary>
public sealed class CustomMenuPlayTests(Na10Import fixture, ITestOutputHelper output) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Took = RecordId.Parse("jobs:flag/took");

    /// <summary>A board of jobs, and a slip that comes up over it.</summary>
    private const string Menus = """
        { "id": "jobs:flag/took", "label": "Took a job" },
        { "id": "jobs:menu/board", "kind": "Custom", "resolution": "Lines", "fadeIn": 6, "fadeOut": 6,
          "values": {
            "title": { "kind": "Text", "start": "Jobs" }, "left": { "kind": "Number", "start": 2 },
            "jobs": { "kind": "List", "cursor": true, "row": { "name": "Text", "pay": "Number", "taken": "Flag" },
              "rows": [{ "name": "Rats", "pay": 10 }, { "name": "Wolves", "pay": 25 }, { "name": "Taken", "pay": 5, "taken": true }] } },
          "commands": {
            "take": { "takes": "Row", "list": "jobs", "button": "Accept", "do": [{ "op": "lua", "file": "jobs:board.lua", "handler": "take", "writes": ["jobs:flag/took"] }] },
            "read": { "button": "Details", "do": [{ "op": "menu.open", "menu": "jobs:menu/slip", "values": { "says": "Read me." } }, { "op": "menu.set", "value": "more", "to": true }] },
            "say": { "button": "Appraise", "if": [{ "op": "check.flag", "flag": "jobs:flag/took" }], "do": [{ "op": "message.show", "text": "You have one." }] },
            "broken": { "do": [{ "op": "lua", "file": "jobs:board.lua", "handler": "broken" }] },
            "bar": { "takes": "Share", "do": [{ "op": "lua", "file": "jobs:board.lua", "handler": "bar" }] } },
          "opens": [{ "op": "menu.set", "value": "title", "to": "Jobs to do" }],
          "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } },
          "elements": { "all": { "stack": "Column", "rows": { "bind": "jobs", "as": "job" } }, "one": { "parent": "all", "text": "{job.name}: {job.pay}", "press": "take", "look": "aidyn:menulook/conversation_choice" } } },
        { "id": "jobs:menu/slip", "kind": "Custom", "resolution": "Lines",
          "values": { "says": { "kind": "Text" }, "more": { "kind": "Flag" } },
          "commands": { "again": { "button": "Accept", "do": [{ "op": "menu.open", "menu": "jobs:menu/slip" }] } },
          "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } }, "elements": { "all": { "text": "{says}", "look": "aidyn:menulook/conversation_choice" } } }
        """;

    private const string Lua = """
        local jobs = {}
        function jobs.take(e)
          if e.values.taken then message.show('Someone has that.') return end
          flag.set('jobs:flag/took')
          local list = menu.get('jobs')
          list[e.row].taken = true
          menu.set('jobs', list)
          menu.set('left', menu.get('left') - 1)
        end
        function jobs.bar(e) menu.set('title', string.format('%.2f of %s', e.share, e.command)) end
        function jobs.broken(e) error('No.') end
        return jobs
        """;

    private PluginSet With(string more = "", string? lua = Lua)
    {
        var folder = _temp.Mod("jobs", $"[{Menus}{(more.Length > 0 ? ", " : "")}{more}]");
        if (lua is not null)
            TempPlugins.Lua(folder, "board.lua", lua);
        return PluginSet.Load([fixture.Data.Dir, folder]);
    }

    /// <summary>A game in trek, that nothing presses in but the test.</summary>
    private static HeadlessHost Play(PluginSet set, SessionRecording? recording = null)
    {
        var host = HeadlessHost.From(StorySaves.Game(set, 'C'), HeadlessOptions.Default with { LeavesMenus = false }, opening: false, recording: recording);
        host.Menus = new HandsOff();
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        return host;
    }

    private static void Run(HeadlessHost host, int ticks)
    {
        for (var i = 0; i < ticks; i++)
            host.Step();
    }

    private sealed class HandsOff : IMenuPolicy
    {
        public MenuAction Press(HeadlessHost host, PauseMenu menu) => MenuAction.None;

        public int? Popup(HeadlessHost host, TrekPopup popup) => null;
    }

    private static List<string> Said(HeadlessHost host) => [.. host.Warnings.Select(n => n.Text)];

    private static CustomMenu? Top(HeadlessHost host) => host.Session.Menus.Top;

    private static string? Ask(HeadlessHost host, params ScriptOp[] ops)
    {
        foreach (var op in ops)
            Assert.True(new HBHT.Core.Scripts.ScriptOps(host.Session.Game.Flags, host.Session.Game, host.Session.Game.Random.World).Effect(op), op.ToString());
        Run(host, 2);
        return Top(host)?.Record.Id.Key;
    }

    private static ScriptOp Open(string menu) => new ScriptOp.MenuOpen(RecordId.Parse(menu));

    private static readonly ScriptOp Board = Open("jobs:menu/board");

    /// <summary>One that the command line or the editor asks for comes up once trek is ready for it, and one that can't is said.</summary>
    [Fact]
    public void AMenuCanBeBroughtUpAsTheGameStarts()
    {
        var host = HeadlessHost.From(StorySaves.Game(With(), 'C'), HeadlessOptions.Default with { LeavesMenus = false }, opening: false);
        host.Menus = new HandsOff();
        host.Session.BringUp(RecordId.Parse("jobs:menu/board"));
        for (var i = 0; i < 600 && Top(host) is null; i++)
            host.Step();
        Assert.Equal(("board", "Jobs to do"), (Top(host)?.Record.Id.Key, Top(host)?.Value("title")));
        Assert.Empty(Said(host));
        host.Session.BringUp(RecordId.Named(RecordTypes.Menu, "popup"));
        Assert.Contains("what opens is a menu whose kind is Custom", Assert.Single(Said(host)), StringComparison.Ordinal);
    }

    /// <summary>Up and down scroll a page in one that has no list with a cursor, for as long as they're held.</summary>
    [Fact]
    public void AModsPageIsScrolledByUpAndDown()
    {
        var rows = string.Join(", ", Enumerable.Range(1, 60).Select(i => $$"""{ "says": "Line {{i}}" }"""));
        var set = With($$"""
            { "id": "jobs:menu/page", "kind": "Custom", "resolution": "Lines",
              "values": { "lines": { "kind": "List", "row": { "says": "Text" }, "rows": [{{rows}}] } },
              "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } },
              "elements": { "all": { "width": 200, "height": 100, "stack": "Column", "rows": { "bind": "lines", "as": "line" }, "scroll": { "pace": 5 } }, "one": { "parent": "all", "text": "{line.says}", "look": "aidyn:menulook/conversation_choice" } } }
            """);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var host = Play(set);
        Assert.Equal("page", Ask(host, Open("jobs:menu/page")));
        var run = new MenuRun(set, new CustomModel(Top(host)!), Top(host)!.Record);
        run.Resize(320, 240);
        run.Update();
        Assert.Equal(0, Down());
        host.Session.Hold(MenuAction.Down, true);
        host.Press(MenuAction.Down);
        Go(60);
        // Up to its pace in six ticks, and at that from then on.
        Assert.InRange(Down(), 5 * 60 - 20, 5 * 60);
        host.Session.LetGo(MenuAction.Down);
        Go(10);
        var stopped = Down();
        Go(10);
        Assert.Equal(stopped, Down());
        host.Press(MenuAction.Up);
        Go(20);
        Assert.Equal(stopped - 30, Down());

        void Go(int ticks)
        {
            for (var i = 0; i < ticks; i++)
            {
                host.Step();
                run.Update();
            }
        }

        // Its lines are 11 tall.
        float Down() => run.Pieces.Index().Where(p => p.Item.Row >= 0).Select(p => 11 * p.Item.Row - run.DrawnOf(p.Index).Box.Top).Distinct().Single();
    }

    [Fact]
    public void AModsMenuIsWorkedByThePadAndByThePointer()
    {
        var set = With();
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var host = Play(set);
        Assert.Equal("board", Ask(host, Board));
        var (session, board) = (host.Session, Top(host)!);
        Assert.Equal((GameMode.Custom, true, false), (session.Mode, session.Held, session.CanSave));
        Assert.Equal(("Jobs to do", 2, 3, 0), (board.Value("title"), board.Value("left"), board.RowsOf("jobs"), board.CursorOf("jobs")));
        // The world stands still under it.
        var time = session.Game.Clock.Time;
        Run(host, 60);
        Assert.Equal(time, session.Game.Clock.Time);

        // The stick goes round the list, and A takes the row.
        host.Press(MenuAction.Up);
        Assert.Equal(2, board.CursorOf("jobs"));
        host.Press(MenuAction.Accept);
        Assert.Equal("Someone has that.", session.Trek.Use.Popup?.Text);
        Assert.Equal(GameMode.Popup, session.Mode);
        // What it says fades in and is closed though the world is held.
        Run(host, 30);
        host.Press(MenuAction.Accept);
        Run(host, 30);
        Assert.Equal((GameMode.Custom, false), (session.Mode, session.Game.Flags.IsSet(Took)));

        // The pointer puts the cursor on a row, and a click asks for its command.
        Assert.True(host.Point(Pointed.Custom, 1, "jobs"));
        Assert.False(host.Point(Pointed.Custom, 3, "jobs"));
        Assert.False(host.Point(Pointed.Custom, 0, "nothing"));
        Assert.Equal(1, board.CursorOf("jobs"));
        Assert.Equal(PressOutcome.Taken, host.Ask(MenuKind.Custom, "take", 1));
        Assert.True(session.Game.Flags.IsSet(Took));
        Assert.Equal((true, 1), (board.Value("jobs", 1, "taken"), board.Value("left")));
        // What there isn't isn't asked for.
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Custom, "take", 3));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Custom, "fly"));
        Assert.Equal(PressOutcome.Ignored, host.Ask(MenuKind.Party, "accept"));
        host.Ask(MenuKind.Custom, "bar", 250);
        Assert.Equal("0.25 of bar", board.Value("title"));

        // Another over it, which is told things, and B takes away one at a time.
        host.Press(MenuAction.Details);
        Assert.Equal(["board", "slip"], session.Menus.Up.Select(m => m.Record.Id.Key));
        Assert.Equal(("Read me.", true), (Top(host)!.Value("says"), Top(host)!.Value("more")));
        host.Press(MenuAction.Back);
        Assert.Equal(board, Top(host));
        host.Press(MenuAction.Back);
        Assert.Equal((GameMode.Trek, true), (session.Mode, board.IsClosed));
        Assert.Contains(board, session.Menus.Leaving);
        // It has gone once it has had time to, and the world goes on.
        Run(host, 700);
        Assert.Empty(session.Menus.Leaving);
        Assert.True(session.Game.Clock.Time > time);
        Assert.True(session.CanSave);
        Assert.Empty(Said(host));
    }

    /// <summary>It sounds as the game's own menus do as it comes up and goes, as the cursor moves and as a command is done or refused, or as it says, or not at all.</summary>
    [Fact]
    public void AMenuSoundsAsTheGamesDoUnlessItSaysOtherwise()
    {
        var set = With();
        var game = set.Singleton<SoundsRecord>().Menu;
        Assert.Equal([[game.TabBack], [game.Cursor], [], [game.CheatRejected], [game.Accept], [game.CheatRejected], [game.Back]], Heard(set));
        var other = game.LevelUp;
        var patched = With($$"""{ "patch": "jobs:menu/board", "sounds": { "opens": { "sound": "{{other}}" }, "cursor": { }, "choice": { "sound": "{{other}}" }, "refused": { } } }""");
        Assert.True(patched.Validate().IsClean, patched.Validate().Describe());
        Assert.Equal([[other], [], [], [], [other], [], [game.Back]], Heard(patched));

        static List<List<RecordId>> Heard(PluginSet set)
        {
            var host = Play(set);
            List<List<RecordId>> all = [];
            host.Heard = sound => all[^1].Add(sound.Sequence);
            Then(() => Ask(host, Board));
            Then(() => host.Press(MenuAction.Down));
            Then(() => host.Point(Pointed.Custom, 0, "jobs"));
            // With no job, it has nothing to say.
            Then(() => host.Press(MenuAction.Appraise));
            Then(() => host.Press(MenuAction.Accept));
            Then(() => host.Ask(MenuKind.Custom, "broken"));
            Then(() => host.Press(MenuAction.Back));
            return all;

            void Then(Action what)
            {
                all.Add([]);
                what();
            }
        }
    }

    [Fact]
    public void ATriggerAScriptAndAnItemOpenOne()
    {
        var set = With("""
            { "id": "jobs:trigger/item", "on": "item.used", "do": [{ "op": "menu.open", "menu": "jobs:menu/slip", "values": { "says": "An item." } }] },
            { "id": "jobs:trigger/journal", "on": "journal.added", "do": [{ "op": "menu.open", "menu": "jobs:menu/slip", "values": { "says": "The journal." } }] },
            { "id": "jobs:script/talk", "number": 0, "mode": "Conversation", "nodes": [
              { "index": 0, "kind": "Line", "speaker": "aidyn:entity/0x022F", "text": "Look.", "effect": { "op": "menu.open", "menu": "jobs:menu/board" }, "links": [1] },
              { "index": 1, "kind": "Line", "text": "More.", "effect": { "op": "script.end" } }] }
            """);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var host = Play(set);
        var session = host.Session;

        session.FireInPlace(GameEvents.JournalAdded, null, _ => { });
        Assert.True(session.Menus.IsWaiting);
        Assert.False(session.CanSave);
        Run(host, 2);
        Assert.Equal("The journal.", Top(host)?.Value("says"));
        host.Press(MenuAction.Start);
        Assert.Null(Top(host));

        session.Trek.ShowBackdrop(set.Get<ScriptRecord>(RecordId.Parse("jobs:script/talk")));
        Assert.Equal(GameMode.Conversation, session.Mode);
        for (var i = 0; i < 2000 && Top(host) is null; i++)
        {
            Run(host, 1);
            Assert.False(Top(host) is not null && session.Trek.Conversation is not null);
        }
        Assert.Equal("board", Top(host)?.Record.Id.Key);
        host.Press(MenuAction.Start);

        UseAnItem(host);
        Assert.Equal("An item.", Top(host)?.Value("says"));
        Assert.False(session.MenuOpen);
        Assert.Empty(Said(host));
    }

    /// <summary>Has the pause menu's Party tab use the first item that can't be worn, by its buttons, and waits for what that opens.</summary>
    internal static void UseAnItem(HeadlessHost host)
    {
        var session = host.Session;
        Assert.Equal(PressOutcome.MenuOpened, host.Press(MenuAction.Start));
        Run(host, 200);
        while (session.Menu.Tab != PauseTab.Party)
        {
            host.Press(session.Menu.Tab == PauseTab.System ? MenuAction.TabNext : MenuAction.TabPrevious);
            Run(host, 60);
        }
        var list = session.Menu.Window.Menu.Inventory;
        var row = list.Rows.ToList().FindIndex(r => r.Item.Kind is ItemKind.Misc or ItemKind.Key);
        Assert.True(row >= 0, "story save C has something that can't be worn");
        Assert.True(host.Point(Pointed.Row, row));
        host.Press(MenuAction.Accept);
        Assert.Null(session.Menu.Window.Menu.Message);
        Run(host, 200);
    }

    /// <summary>The box of a conversation that has just ended is on its way out as the menu it opened comes up, and goes on out under it.</summary>
    [Fact]
    public void WhatWasSaidFadesOutUnderAMenu()
    {
        var host = Play(With());
        Assert.Equal("board", Ask(host, Open("jobs:menu/board")));
        var (session, box) = (host.Session, host.Session.Trek!.Box.Ticks);
        Assert.True(session.Held);
        Run(host, 30);
        Assert.Equal(box + 30, session.Trek.Box.Ticks);
    }

    [Fact]
    public void AMenuThatTheWorldGoesOnUnderHasThePlayerStandStill()
    {
        var set = With("""{ "patch": "jobs:menu/slip", "heldBy": false }""");
        var host = Play(set);
        Assert.Equal("slip", Ask(host, Open("jobs:menu/slip")));
        var (session, time) = (host.Session, host.Session.Game.Clock.Time);
        Run(host, 120);
        Assert.Equal((GameMode.Custom, false), (session.Mode, session.Held));
        Assert.True(session.Game.Clock.Time > time);
        host.Press(MenuAction.Back);
        Assert.Equal(GameMode.Trek, session.Mode);
    }

    [Fact]
    public void ThereIsAlwaysAWayOutOfOne()
    {
        // B does its own thing and nothing closes it; one whose B fails; one that opens itself as it comes up, and one that does as it goes.
        static string Slip(string name, string more) => $$"""
            { "id": "jobs:menu/{{name}}", "kind": "Custom", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "all" } }, "elements": { "all": {} }, {{more}} }
            """;
        var set = With($$"""
            {{Slip("stuck", """ "values": { "n": { "kind": "Number" } }, "commands": { "back": { "do": [{ "op": "menu.set", "value": "n", "to": 1 }] } } """)}},
            {{Slip("broken", """ "commands": { "back": { "do": [{ "op": "lua", "file": "jobs:board.lua", "handler": "loop" }] } } """)}},
            {{Slip("wrong", """ "commands": { "back": { "do": [{ "op": "lua", "file": "jobs:board.lua", "handler": "wrong" }] } } """)}},
            {{Slip("again", """ "opens": [{ "op": "menu.open", "menu": "jobs:menu/again" }] """)}},
            {{Slip("flicker", """ "opens": [{ "op": "menu.close" }, { "op": "menu.open", "menu": "jobs:menu/flicker" }] """)}},
            {{Slip("shut", """ "opens": [{ "op": "menu.close" }] """)}}
            """, """
            function loop() while true do end end
            function wrong() menu.set('nothing', 1) end
            """);
        var host = Play(set);
        Assert.Equal("stuck", Ask(host, Open("jobs:menu/stuck")));
        host.Press(MenuAction.Back);
        Assert.Equal(1, Top(host)!.Value("n"));
        host.Press(MenuAction.Start);
        Assert.Null(Top(host));

        foreach (var name in new[] { "broken", "wrong" })
        {
            Assert.Equal(name, Ask(host, Open($"jobs:menu/{name}")));
            host.Press(MenuAction.Back);
            Assert.Null(Top(host));
        }
        Assert.Contains(Said(host), w => w.Contains("went over its budget", StringComparison.Ordinal));
        Assert.Contains(Said(host), w => w.Contains("has no value called \"nothing\"", StringComparison.Ordinal));

        Assert.Equal("again", Ask(host, Open("jobs:menu/again")));
        Assert.Equal(CustomMenus.MostOver, host.Session.Menus.Up.Count);
        for (var i = 0; i < CustomMenus.MostOver; i++)
            host.Press(MenuAction.Back);
        Assert.Equal(GameMode.Trek, host.Session.Mode);

        Assert.Null(Ask(host, Open("jobs:menu/flicker")));
        Run(host, 10);
        Assert.Equal((GameMode.Trek, false), (host.Session.Mode, host.Session.Menus.IsWaiting));
        Assert.Null(Ask(host, Open("jobs:menu/shut")));
        Assert.True(host.Session.CanSave);
    }

    [Fact]
    public void WhatCantBeDoneIsSaidAndPassedOver()
    {
        var host = Play(With("", """
            function take() local rows = {} for i = 1, 100000 do rows[i] = { name = 'x' } end menu.set('jobs', rows) end
            function bar() menu.open('aidyn:menu/system') end
            """));
        var game = (HBHT.Core.Scripts.IScriptWorld)host.Session.Game;
        Assert.False(game.Menu(new ScriptOp.MenuClose()));
        Assert.False(game.Menu(new ScriptOp.MenuSet("title", "x")));
        Assert.False(game.Menu(Open("jobs:menu/none")));
        Assert.False(game.Menu(Open("aidyn:menu/system")));
        Assert.Equal("board", Ask(host, Board));
        var board = Top(host)!;
        foreach (var (set, why) in new (ScriptOp.MenuSet, string)[]
        {
            (new("titel", "x"), "Did you mean title?"), (new("left", "many"), "left is a whole number"), (new("left", 1.5f), "left is a whole number"), (new("gold", 5), "no value called \"gold\""),
            (new("jobs", "x"), "is given rows"), (new("title", null, []), "not a list"), (new("jobs", null, [new Dictionary<string, MenuGiven> { ["nome"] = "x" }]), "Row 1 of jobs has \"nome\""),
            (new("title", new string('x', 5000)), "4000 is the most"),
            (new("jobs", null, [.. Enumerable.Repeat(new Dictionary<string, MenuGiven>(), 100_000)]), "1000 is the most"),
        })
        {
            Assert.False(game.Menu(set));
            Assert.Contains(why, Said(host)[^1], StringComparison.Ordinal);
        }
        Assert.Equal(("Jobs to do", 2, 3), (board.Value("title"), board.Value("left"), board.RowsOf("jobs")));
        host.Press(MenuAction.Accept);
        Assert.Contains("100000 rows given, and 1000 is the most", Said(host)[^1], StringComparison.Ordinal);
        host.Ask(MenuKind.Custom, "bar", 1000);
        Assert.Contains("what opens is a menu whose kind is Custom", Said(host)[^1], StringComparison.Ordinal);
        Assert.Equal(board, Top(host));
        foreach (var line in Said(host))
            output.WriteLine(line);
    }

    [Fact]
    public void ABattleHasNoneAndWhatTakesOverClosesThem()
    {
        var set = With("""
            { "id": "jobs:trigger/fight", "on": "battle.started", "do": [{ "op": "menu.open", "menu": "jobs:menu/slip" }] },
            { "patch": "jobs:menu/slip", "commands": { "film": { "do": [{ "op": "cinematic.play", "cinematic": "aidyn:cinematic/0" }] } } }
            """);
        Assert.Contains("menu.open can't run on battle.started", set.Validate().Describe(), StringComparison.Ordinal);
        var host = Play(set);
        var said = new List<string>();
        Assert.Null(host.Session.Triggers.Fire(host.Session.Game, "battle.started", null, said.Add));
        Assert.Contains("can't run on battle.started, inside a battle", Assert.Single(said), StringComparison.Ordinal);
        Assert.False(host.Session.Menus.IsWaiting);

        Assert.Equal("slip", Ask(host, Open("jobs:menu/slip")));
        host.Ask(MenuKind.Custom, "film");
        host.Step();
        Assert.Equal((GameMode.Cinematic, 0), (host.Session.Mode, host.Session.Menus.Up.Count));
    }

    /// <summary>A tape with a mod's menu in it, opened by an item and worked by presses, asks and the pointer, plays again to the bit, under another version of the menu's elements too.</summary>
    [Fact]
    public void ATapeWithOneInItPlaysAgain()
    {
        const string Item = """{ "id": "jobs:trigger/item", "on": "item.used", "do": [{ "op": "menu.open", "menu": "jobs:menu/board" }] }""";
        var set = With(Item);
        var root = Path.Combine(_temp.Root, "tapes");
        using var recording = SessionRecording.Start(root);
        var host = Play(set, recording);
        UseAnItem(host);
        Assert.Equal("board", Top(host)?.Record.Id.Key);
        host.Hold(MenuAction.Down);
        Run(host, 40);
        host.LetGo(MenuAction.Down);
        var cursor = Top(host)!.CursorOf("jobs");
        host.Point(Pointed.Custom, 0, "jobs");
        host.Ask(MenuKind.Custom, "take", 0);
        Run(host, 5);
        host.Press(MenuAction.Details);
        Run(host, 5);
        host.Press(MenuAction.Back);
        host.Ask(MenuKind.Custom, "bar", 700);
        Run(host, 5);
        host.Press(MenuAction.Start);
        Run(host, 60);
        Assert.True(host.Session.Game.Flags.IsSet(Took));
        recording.Dispose();
        var tape = Assert.Single(SessionTape.Segments(recording.Folder));

        Again(set);
        // The same by a version of the mod whose menu looks otherwise.
        Again(With(Item + """, { "patch": "jobs:menu/board", "elements": { "one": null, "all": { "rows": null, "stack": null, "text": "None" } } }"""));

        void Again(PluginSet under)
        {
            var seen = new HashSet<string>();
            bool took = false;
            var result = TapeReplay.Run(under, tape, visit: (replay, _) =>
            {
                if (replay.Session.Menus.Top is { } top)
                    seen.Add($"{top.Record.Id.Key} {top.Value("title")}");
                took = replay.Session.Game.Flags.IsSet(Took);
            });
            Assert.Empty(result.Problems);
            Assert.True(result.Matched, result.ToString());
            Assert.Contains("board 0.70 of bar", seen);
            Assert.True(took);
        }
    }

    /// <summary>What a new menu begins with opens as it is, has all it shows on the screen, and chooses a row and closes by the pad and by the pointer.</summary>
    [Fact]
    public void WhatANewOneBeginsWithWorksAtOnce()
    {
        var session = HBHT.Plugins.Editing.ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("mine", "Mine", "1.0.0", ["aidyn"]));
        var id = RecordId.Parse("mine:menu/list");
        session.Create(id, name: "My list", menu: HBHT.Plugins.Forms.MenuBeginnings.All.Single(b => b.Kind == MenuKind.Custom));
        Assert.Empty(session.CheckRest().Report.All);
        foreach (var situation in MenuSituations.Of(MenuKind.Custom))
        {
            var menu = session.Plugins.Get<MenuRecord>(id);
            var run = new MenuRun(session.Plugins, situation.MakeOf(session.Plugins, menu), menu, keepsPlaces: true);
            run.Update();
            Assert.All(run.Pieces, p => Assert.True(p.Box is { Left: >= 0, Right: <= 320, Top: >= 0, Bottom: <= 240 } || p.Row >= 0, $"{situation.Key}: {p.Element}"));
            Assert.Equal(situation.Key != "no-rows", run.Rows.Any(r => r.List == "things"));
            Assert.Equal(["choose", "close"], menu.Elements.Values.Select(e => e.Press).OfType<string>().Order(StringComparer.Ordinal));
        }
        var host = Play(session.Plugins);
        Assert.Equal("list", Ask(host, Open("mine:menu/list")));
        host.Press(MenuAction.Down);
        host.Press(MenuAction.Accept);
        Assert.Equal("You chose one.", host.Session.Trek.Use.Popup?.Text);
        Run(host, 30);
        host.Press(MenuAction.Accept);
        Run(host, 30);
        Assert.Equal(PressOutcome.Taken, host.Ask(MenuKind.Custom, "close"));
        Assert.Equal(GameMode.Trek, host.Session.Mode);
        Assert.Empty(Said(host));
    }
}
