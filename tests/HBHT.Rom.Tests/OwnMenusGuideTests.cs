using HBHT.Core;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Core.Recording;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>docs/modding.md's notice board, its tracker of the jobs alongside the HUD, and the HUD's hints that a key hides, loaded as it has them and played in trek.</summary>
public sealed class OwnMenusGuideTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string Example(string heading, string language) => File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n")
        .Split($"\n### {heading}\n")[1].Split("\n### ")[0].Split($"```{language}\n")[1].Split("\n```")[0];

    /// <summary>The import with all of it in one mod, or without the tracker.</summary>
    private PluginSet With(bool hasTracker = true, string? more = null, string lua = "")
    {
        const string Board = "A menu of your own", Tracker = "Something of yours alongside the HUD";
        var folder = _temp.Add("mymod", ["aidyn"], ("board.json", Example(Board, "jsonc")), ("hud.json", Example("A HUD of your own", "jsonc")), ("hud_hints.json", Example("Hints that a key hides", "jsonc")), ("tracker.json", hasTracker ? Example(Tracker, "jsonc") : "[]"), ("z.json", more ?? "[]"));
        TempPlugins.Lua(folder, "board.lua", Example(Board, "lua"));
        if (more is not null)
            TempPlugins.Lua(folder, "click.lua", lua);
        if (hasTracker)
            TempPlugins.Lua(folder, "tracker.lua", Example(Tracker, "lua"));
        var set = PluginSet.Load([fixture.Data.Dir, folder]);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        return set;
    }

    private static HeadlessHost Play(PluginSet set, SessionRecording? recording = null)
    {
        var host = HeadlessHost.From(StorySaves.Game(set, 'C'), HeadlessOptions.Default with { LeavesMenus = false }, opening: false, recording: recording);
        host.Menus = new HandsOff();
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        return host;
    }

    private sealed class HandsOff : IMenuPolicy
    {
        public MenuAction Press(HeadlessHost host, PauseMenu menu) => MenuAction.None;

        public int? Popup(HeadlessHost host, TrekPopup popup) => null;
    }

    private static void Run(HeadlessHost host, int ticks)
    {
        for (var i = 0; i < ticks; i++)
            host.Step();
    }

    private static CustomMenu Open(HeadlessHost host)
    {
        Assert.True(new ScriptOps(host.Session.Game.Flags, host.Session.Game, host.Session.Game.Random.World).Effect(new ScriptOp.MenuOpen(RecordId.Parse("mymod:menu/board"))));
        Run(host, 2);
        return host.Session.Menus.Top!;
    }

    private static MenuRun Show(PluginSet set, IMenuModel model, MenuRecord? menu = null, ButtonPrompts? prompts = null)
    {
        var run = new MenuRun(set, model, menu, prompts: prompts);
        run.Resize(1920, 1080);
        run.Update();
        return run;
    }

    [Fact]
    public void AJobIsTakenOffTheBoard()
    {
        var host = Play(With());
        var board = Open(host);
        Assert.Equal((3, 3, false), (board.RowsOf("jobs"), board.Value("left"), board.Value("jobs", 1, "taken")));
        var run = Show(host.Session.Game.Plugins, new CustomModel(board, TrekHudModel.For(host.Session.Trek)), board.Record);
        Assert.Equal((3, 1, 3, 0), (Count("name"), Count("picked"), Count("pay"), Count("gone")));

        // Down, and A.
        host.Press(MenuAction.Down);
        host.Press(MenuAction.Accept);
        Assert.Equal("A parcel for Erromon: 25 gold when it's done.", host.Session.Trek.Use.Popup?.Text);
        Assert.True(host.Session.Game.Flags.IsSet(RecordId.Parse("mymod:flag/parcel")));
        run.Update();
        Assert.Equal((2, 1), (Count("pay"), Count("gone")));
        Assert.Equal((2, true), (board.Value("left"), board.Value("jobs", 1, "taken")));
        Run(host, 30);
        host.Press(MenuAction.Accept);
        Run(host, 30);

        // By a click, and once it's taken it's only said so.
        host.Ask(MenuKind.Custom, "take", 1);
        Assert.Equal("You've taken that one.", host.Session.Trek.Use.Popup?.Text);
        Run(host, 30);
        host.Press(MenuAction.Accept);
        Run(host, 30);
        host.Press(MenuAction.Back);
        Run(host, 30);
        Assert.Equal(GameMode.Trek, host.Session.Mode);

        // Another day it's as it was left.
        Assert.Equal((true, 2), (Open(host).Value("jobs", 1, "taken"), host.Session.Menus.Top!.Value("left")));
        Assert.Empty(host.Warnings);

        int Count(string element) => run.Pieces.Count(p => p.Element == element);
    }

    [Fact]
    public void WhatHasBeenTakenIsAlongsideTheHud()
    {
        var set = With();
        var (host, settings) = (Play(set), new Settings());
        settings.Controls.Offer(ModSettings.For(set).Controls);
        var prompts = new ButtonPrompts(() => settings.Controls);
        prompts.Ties.Switches = new PlayerSwitches(set, () => settings);
        var tracker = Assert.Single(HudsAlongside.Of(set, MenuKind.TrekHud));
        Assert.Equal("mymod:menu/tracker", tracker.Id.ToString());
        var run = Show(set, TrekHudModel.For(host.Session.Trek), tracker, prompts);
        Step();
        Assert.Empty(run.Pieces);

        host.Session.Game.Flags.Set(RecordId.Parse("mymod:flag/wolves"), true);
        Step();
        Assert.Equal(["count", "wolves"], Texts());
        host.Session.Game.Flags.Set(RecordId.Parse("mymod:flag/rats"), true);
        Step();
        Assert.Equal(["count", "rats", "wolves"], Texts());

        // J goes through what it can be.
        var setting = ModSettings.For(set).ByControl("setting.mymod:tracker")!;
        Assert.Equal(["Key:J"], settings.Controls.Get("setting.mymod:tracker"));
        Next();
        Assert.Equal(["count"], Texts());
        Next();
        Assert.Empty(run.Pieces);
        Next();
        Assert.Equal(["count", "rats", "wolves"], Texts());
        Assert.Null(run.LuaProblem);

        List<string> Texts() => [.. run.Pieces.Where(p => p.Text is not null).Select(p => p.Element)];

        void Next()
        {
            ModSettings.Set(setting, settings, ModSettings.At(setting, settings) + 1);
            settings.Notify();
            Step();
        }

        void Step()
        {
            Run(host, 2);
            run.Update();
        }
    }

    /// <summary>The world stands still under the board, and the tracker has a job that's taken there at once, without anything else in it going on.</summary>
    [Fact]
    public void TheTrackerShowsAJobAsItsTakenOffTheBoard()
    {
        const string Counted = "local calls = 0 function tick() calls = calls + 1 menu.set('calls', calls) menu.set('any', menu.get('flag.mymod:rats')) end";
        var set = With(more: """[{ "patch": "mymod:menu/tracker", "lua": { "file": "mymod:click.lua" }, "own": { "calls": { "kind": "Number" } } }]""", lua: Counted);
        var host = Play(set);
        var run = Show(set, TrekHudModel.For(host.Session.Trek), Assert.Single(HudsAlongside.Of(set, MenuKind.TrekHud)));
        Open(host);
        run.Update();
        var calls = (int)run.Told.Value("calls")!;
        Idle();
        Assert.Equal((calls, false), (run.Told.Value("calls"), run.Told.Value("any")));
        host.Press(MenuAction.Accept);
        Idle();
        Assert.Equal((calls + 1, true), (run.Told.Value("calls"), run.Told.Value("any")));
        Assert.Contains(run.Pieces, p => p.Element == "rats");
        Assert.Null(run.LuaProblem);

        // One that was hidden, as it is through the talk that brings a board up, reads as much as it comes back beside it.
        var isSeen = false;
        run = Show(set, new TrekHudModel(host.Session.Game, host.Session.Trek.Hud, () => host.Session.Trek.Camera.Look, () => isSeen), run.Menu!);
        host.Press(MenuAction.Back);
        Idle();
        Assert.Empty(run.Pieces);
        Open(host);
        isSeen = true;
        run.Update();
        Assert.Contains(run.Pieces, p => p.Element == "rats");

        void Idle()
        {
            for (var i = 0; i < 20; i++)
            {
                host.Step();
                run.Update();
            }
        }
    }

    [Fact]
    public void TheHintsAreHiddenByTheirKeyAndSayWhichItIs()
    {
        var set = With();
        var (host, settings) = (Play(set), new Settings());
        settings.Controls.Offer(ModSettings.For(set).Controls);
        var prompts = new ButtonPrompts(() => settings.Controls);
        prompts.Ties.Switches = new PlayerSwitches(set, () => settings);
        var run = Show(set, TrekHudModel.For(host.Session.Trek), prompts: prompts);
        Assert.Equal("mymod:menu/hud", run.Menu!.Id.ToString());
        Assert.Contains(run.Pieces, p => p.Element == "hints");
        var setting = ModSettings.For(set).ByControl("setting.mymod:hints")!;
        ModSettings.Set(setting, settings, 1);
        settings.Notify();
        Run(host, 2);
        run.Update();
        Assert.DoesNotContain(run.Pieces, p => p.Element == "hints");
        Assert.Equal(["Key:H", "Joy:RS"], settings.Controls.Get("setting.mymod:hints"));
    }

    /// <summary>Two mods each with a HUD alongside, whose switches are on one key: both are shown, by their order, and the key is the first one's. Their settings are on the options' page.</summary>
    [Theory]
    [InlineData(SystemPlace.Trek)]
    [InlineData(SystemPlace.Title)]
    public void TwoModsEachHaveTheirOwn(SystemPlace place)
    {
        string Mod(string id, int order) => _temp.Mod(id, $$"""
            [{ "id": "{{id}}:setting/shown", "name": "What {{id}} has to show, by a long name", "control": { "key": "key.h" } },
             { "id": "{{id}}:menu/hud", "kind": "TrekHud", "resolution": "Lines", "styles": { "aidyn:menustyle/original": { "height": 240, "root": "a" } },
               "elements": { "a": { "text": "{{id}}", "look": "aidyn:menulook/popup_message", "visible": { "bind": "setting.{{id}}:shown" } } } },
             { "patch": "aidyn:game/0", "alongside": { "{{id}}:menu/hud": { "order": {{order}} } } }]
            """);
        var set = PluginSet.Load([fixture.Data.Dir, Mod("one", 2), Mod("two", 1)]);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        Assert.Equal(["two", "one"], HudsAlongside.Of(set, MenuKind.TrekHud).Select(m => m.Id.Namespace));
        Assert.Empty(HudsAlongside.Of(PluginSet.Load([fixture.Data.Dir]), MenuKind.TrekHud));

        var options = new OptionsMenu(new Settings(), place == SystemPlace.Trek, mods: ModSettings.For(set));
        options.Show(OptionsPage.Mods, "");
        var run = new MenuRun(set, new OptionsModel(options, place));
        run.Resize(320, 240);
        for (var i = 0; i < 30; i++)
            run.Update();
        var prefix = place == SystemPlace.Trek ? "paper" : "boxed";
        foreach (var part in new[] { "label", "value", "heading" })
        {
            var boxes = run.Pieces.Where(p => p.Element == $"{prefix}_mods_{part}").Select(p => p.Box).ToList();
            Assert.Equal(2, boxes.Count);
            Assert.All(boxes, b => Assert.True(b.Left >= 40 && b.Right <= 300 && b.Bottom < 216, $"{part} {b}"));
        }
        Assert.Equal(["Key:H"], options.Settings.Controls.Get("setting.one:shown"));
        Assert.Empty(options.Settings.Controls.Get("setting.two:shown"));
    }

    /// <summary>A tape on which the board's own Lua asked for a job plays again to the bit, and does with no Lua in the menu and none of the tracker.</summary>
    [Fact]
    public void ATapePlaysAgainWithoutTheMenusLua()
    {
        const string Opens = """{ "id": "mymod:trigger/any", "on": "item.used", "do": [{ "op": "menu.open", "menu": "mymod:menu/board" }] }""", Clicks = """{ "patch": "mymod:menu/board", "lua": { "file": "mymod:click.lua", "has": ["Tick", "Pressed"], "presses": { "grab": { "takes": "Row", "list": "jobs" } } }, "own": { "n": { "kind": "Number" } }, "elements": { "job": { "press": "grab" } } }""";
        var set = With(more: $"[{Opens}, {Clicks}]", lua: "function tick() menu.set('n', math.random(1000)) end function pressed(e) menu.ask('take', e.row) end");
        var root = Path.Combine(_temp.Root, "tapes");
        using var recording = SessionRecording.Start(root);
        var host = Play(set, recording);
        CustomMenuPlayTests.UseAnItem(host);
        var board = host.Session.Menus.Top!;
        var prompts = new ButtonPrompts();
        prompts.Ties.Ask = (kind, command, number) => host.Ask(kind, command, number);
        var run = Show(set, new CustomModel(board, TrekHudModel.For(host.Session.Trek)), board.Record, prompts);
        for (var i = 0; i < 20; i++)
        {
            host.Step();
            run.Update();
        }
        var row = run.Pieces.Last(p => p.Element == "job").Box;
        run.TakePress(run.PressAt(row.Left + 5, row.Top + 5)!.Value);
        Assert.True(host.Session.Game.Flags.IsSet(RecordId.Parse("mymod:flag/wolves")));
        Run(host, 40);
        host.Press(MenuAction.Accept);
        Run(host, 40);
        host.Press(MenuAction.Back);
        Run(host, 60);
        recording.Dispose();
        var tape = Assert.Single(SessionTape.Segments(recording.Folder));
        foreach (var under in new[] { set, With(more: Opens), With(hasTracker: false, more: Opens) })
        {
            var took = false;
            var result = TapeReplay.Run(under, tape, visit: (replay, _) => took = replay.Session.Game.Flags.IsSet(RecordId.Parse("mymod:flag/wolves")));
            Assert.Empty(result.Problems);
            Assert.True(result.Matched, result.ToString());
            Assert.True(took);
        }
    }
}
