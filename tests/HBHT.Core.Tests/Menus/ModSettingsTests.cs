using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Lua;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>The settings that mods have for the player (docs/systems/menus.md#a-players-switches): in the options, in the settings file, on a key, and in menus.</summary>
public sealed class ModSettingsTests(MenuWorld world) : IClassFixture<MenuWorld>, IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Hints = """{ "id": "m:setting/hints", "name": "Hints", "control": { "key": "key.h", "button": "pad.rs" } }""",
        Size = """{ "id": "m:setting/size", "name": "Size", "values": [{ "key": "small", "name": "ab" }, { "key": "large", "name": "abc" }], "start": "large" }""";

    private PluginSet With(string records, string mod = "m") => PluginSet.Load([world.Folder, _temp.Mod(mod, $"[{records}]")]);

    private static SettingRecord Setting(PluginSet set, string id) => set.Get<SettingRecord>(RecordId.Parse(id));

    [Fact]
    public void TheOptionsHaveAPageOfThemUnderTheirModsNames()
    {
        var none = new OptionsMenu(new Settings(), inGame: true, mods: ModSettings.For(world.Set));
        Assert.DoesNotContain(none.Rows.Rows, r => r.Label == OptionsMenu.ModsRow);

        var set = PluginSet.Load([world.Folder, _temp.Mod("m", $"[{Hints}, {Size}]"), _temp.Mod("n", """[{ "id": "n:setting/b", "name": "B" }, { "id": "n:setting/a", "name": "A", "order": 5 }]"""), _temp.Mod("o", "[]")]);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var (settings, changes) = (new Settings(), 0);
        settings.Changed += () => changes++;
        var options = new OptionsMenu(settings, inGame: true, mods: ModSettings.For(set));
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == OptionsMenu.ModsRow));
        options.Accept();
        Assert.Equal(OptionsPage.Mods, options.Page);
        Assert.Equal(["Hints", "Size", "A", "B"], options.Rows.Rows.Select(r => r.Label));
        Assert.Equal(["m", null, "n", null], options.Rows.Rows.Select(r => r.Heading));

        // On and off turn round, and one with values goes through them.
        options.Accept();
        options.Point(1);
        options.Change(-1);
        Assert.Equal(("off", "small", 2), (settings.ModSettings["m:setting/hints"], settings.ModSettings["m:setting/size"], changes));
        Assert.True(options.Back());
        Assert.Equal(OptionsMenu.ModsRow, options.Rows.Rows[options.Rows.Cursor].Label);
    }

    [Fact]
    public void WhatOneIsSetToIsKeptWhileItsModIsGone()
    {
        var (path, set) = (Path.Combine(_temp.Root, "settings.json"), With($"{Hints}, {Size}"));
        var settings = new Settings();
        settings.Controls.Offer(ModSettings.For(set).Controls);
        ModSettings.Set(Setting(set, "m:setting/size"), settings, 0);
        Assert.True(settings.Controls.Rebind("setting.m:hints", ControlDevice.Keyboard, "Key:J").Done);
        settings.Save(path);

        // Played without the mod, and something else set.
        var without = Settings.Load(path);
        without.Controls.Offer(ModSettings.For(world.Set).Controls);
        _ = new OptionsMenu(without, inGame: true, mods: ModSettings.For(world.Set));
        without.MusicVolume = 10;
        without.Save(path);

        var again = Settings.Load(path);
        again.Controls.Offer(ModSettings.For(set).Controls);
        Assert.Equal((0, 10), (ModSettings.At(Setting(set, "m:setting/size"), again), again.MusicVolume));
        Assert.Equal(["Key:J", "Joy:RS"], again.Controls.Get("setting.m:hints"));

        // One set to what its mod no longer has is what it begins as.
        again.ModSettings["m:setting/size"] = "huge";
        Assert.Equal(1, ModSettings.At(Setting(set, "m:setting/size"), again));
        // The key has been given to one of the game's while the mod was gone, and it stays that one's.
        without.Controls.Rebind(GameControls.CameraLeft, ControlDevice.Keyboard, "Key:J");
        without.Controls.Offer(ModSettings.For(set).Controls);
        Assert.Equal(["Joy:RS"], without.Controls.Get("setting.m:hints"));
        Assert.Empty(without.Controls.Conflicts());
    }

    [Fact]
    public void AControlIsNothingWhereSomethingElseHasTheKey()
    {
        // W is Move's.
        var set = PluginSet.Load([world.Folder, _temp.Mod("m", """[{ "id": "m:setting/a", "name": "A", "control": { "key": "key.h" } }, { "id": "m:setting/w", "name": "W", "control": { "key": "key.w" } }]"""),
            _temp.Mod("n", """[{ "id": "n:setting/a", "name": "A too", "control": { "key": "key.h" } }]""")]);
        var controls = new ControlBindings();
        var version = controls.Version;
        controls.Offer(ModSettings.For(set).Controls);
        Assert.True(controls.Version > version);
        Assert.Equal(["Key:H"], controls.Get("setting.m:a"));
        Assert.Equal((0, 0), (controls.Get("setting.m:w").Count, controls.Get("setting.n:a").Count));
        Assert.True(controls.IsDefault);
        Assert.Empty(controls.Conflicts());
        Assert.Empty(controls.Changed());

        // Given to the other, the first one's is gone, and a copy has the same.
        Assert.Equal(["A"], controls.Rebind("setting.n:a", ControlDevice.Keyboard, "Key:H").TakenFrom);
        Assert.Equal((0, 1), (controls.Copy().Get("setting.m:a").Count, controls.Copy().Get("setting.n:a").Count));
        controls.Reset();
        Assert.Equal((1, 0), (controls.Get("setting.m:a").Count, controls.Get("setting.n:a").Count));

        // They're on the Controls page, each under its mod.
        var options = new OptionsMenu(new Settings { Controls = controls }, inGame: true, mods: ModSettings.For(set));
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == "Controls"));
        options.Accept();
        Assert.Equal([("A", "m"), ("W", null), ("A too", "n")], options.Rows.Rows.SkipWhile(r => r.Heading != "m").Take(3).Select(r => (r.Label, r.Heading)));
    }

    [Fact]
    public void AMenuShowsOneAndByOneAndItsButton()
    {
        var set = With($$"""
            {{Hints}}, {{Size}},
            { "patch": "aidyn:menu/conversation", "lua": { "file": "m:m.lua", "has": ["Tick"] }, "own": { "text": { "kind": "Text" } },
              "elements": { "a": null, "top": { "stack": "Column" },
                "hint": { "parent": "top", "text": "a", "look": "aidyn:menulook/slow", "visible": { "bind": "setting.m:hints" } },
                "size": { "parent": "top", "text": "{setting.m:size}", "look": "aidyn:menulook/slow" },
                "large": { "parent": "top", "text": "b", "look": "aidyn:menulook/slow", "visible": { "bind": "setting.m:size", "is": "large" } },
                "key": { "parent": "top", "text": "{button.setting.m:hints}", "look": "aidyn:menulook/slow" },
                "own": { "parent": "top", "text": "{text}", "look": "aidyn:menulook/slow" } },
              "styles": { "aidyn:menustyle/original": { "root": "top" } } }
            """);
        TempPlugins.Lua(Path.Combine(_temp.Root, "m"), "m.lua", "function tick() menu.set('text', menu.get('setting.m:size') == 'large' and 'aaaa' or menu.get('setting.m:hints') and 'bbb' or 'cc') end");
        set = PluginSet.Load([world.Folder, Path.Combine(_temp.Root, "m")]);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        var settings = new Settings();
        settings.Controls.Offer(ModSettings.For(set).Controls);
        var prompts = new ButtonPrompts(() => settings.Controls);
        prompts.Ties.Switches = new PlayerSwitches(set, () => settings);
        var (model, asked) = (new TestModel(), 0);
        var run = new MenuRun(set, model, prompts: prompts);
        Step();
        int Glyphs(string element) => run.Pieces.FirstOrDefault(p => p.Element == element)?.Text?.Glyphs.Count ?? 0;
        Assert.Equal((1, 3, 1, 4), (Glyphs("hint"), Glyphs("size"), Glyphs("large"), Glyphs("own")));
        model.Ticks++;
        Assert.False(run.Update());

        // As the key does.
        ModSettings.Set(Setting(set, "m:setting/hints"), settings, ModSettings.At(Setting(set, "m:setting/hints"), settings) + 1);
        settings.Notify();
        Step();
        Assert.Equal((0, 3, 1), (Glyphs("hint"), Glyphs("size"), Glyphs("large")));
        ModSettings.Set(Setting(set, "m:setting/size"), settings, 2);
        settings.Notify();
        Step();
        Assert.Equal((0, 2, 0, 2), (Glyphs("hint"), Glyphs("size"), Glyphs("large"), Glyphs("own")));

        // With no player, as in the editor, each is as it begins.
        var alone = new MenuRun(set, new TestModel { Ticks = 1 });
        alone.Update();
        Assert.Contains(alone.Pieces, p => p.Element == "large");
        Assert.Equal(0, asked);

        void Step()
        {
            model.Ticks++;
            run.Update();
        }
    }

    [Theory]
    [InlineData("""{ "id": "m:setting/a", "name": "" }""", "needs one")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "values": [{ "key": "a", "name": "A" }] }""", "from 2 to 20")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "values": [{ "key": "a", "name": "A" }, { "key": "a", "name": "B" }] }""", "two called a")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "values": [{ "key": "A b", "name": "A" }, { "key": "a", "name": "" }] }""", "small letters")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "start": "yes" }""", "can't be \"yes\"")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "control": { "key": "pad.a" } }""", "that goes in button")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "control": { "key": "key.f3" } }""", "kept for the program")]
    [InlineData("""{ "id": "m:setting/a", "name": "A", "control": { "button": "pad.left_stick" } }""", "no one button")]
    [InlineData("""{ "patch": "aidyn:menu/conversation", "elements": { "a": { "text": "{setting.m:nope}" } } }""", "no such setting")]
    [InlineData("""{ "patch": "aidyn:menu/conversation", "elements": { "a": { "text": "a", "visible": { "bind": "flag.m:nope" } } } }""", "doesn't know the game's flags")]
    [InlineData("""{ "id": "m:setting/a", "name": "A" }, { "patch": "aidyn:menu/conversation", "elements": { "a": { "text": "{button.setting.m:a}" } } }""", "no control for the button")]
    public void WhatIsWrongIsSaid(string records, string says)
    {
        var report = With(records).Validate().Describe();
        Assert.Contains(says, report);
    }

    [Fact]
    public void EveryButtonThatAMenuNamesCanBeAControl()
    {
        foreach (var binding in new[] { "Key:W", "Key:Key4", "Key:Space", "Key:Up", "Mouse:Left", "Mouse:X1", "Mouse:WheelUp", "Joy:A", "Joy:DPadUp", "Joy:RS", "Axis:LeftX-", "Axis:RightTrigger+" })
            Assert.Equal(binding, Binding.Of(Binding.ButtonOf(binding)));
        Assert.All(new[] { "key.wasd", "pad.dpad", "mouse.move", "pad.nope", "" }, b => Assert.Null(Binding.Of(b)));
        Assert.Equal(Binding.Reserved.Order(), SettingRules.Kept.Select(k => Binding.Of(k)!).Order());
    }

    /// <summary>A battle's screen can have menus with it as trek's HUD can, in their order, and they know the game's flags.</summary>
    [Fact]
    public void ABattlesScreenHasOthersAlongsideToo()
    {
        const string Styles = "\"resolution\": \"Lines\", \"styles\": { \"aidyn:menustyle/original\": { \"height\": 240, \"root\": \"a\" } }";
        var set = With($$"""
            { "id": "m:flag/met", "label": "Met" },
            { "id": "m:menu/one", "kind": "Battle", {{Styles}}, "elements": { "a": { "visible": { "bind": "flag.m:met" }, "text": "a", "look": "aidyn:menulook/slow" } } },
            { "id": "m:menu/two", "kind": "Battle", {{Styles}}, "elements": { "a": { } } }, { "id": "m:menu/three", "kind": "TrekHud", {{Styles}}, "elements": { "a": { } } },
            { "patch": "aidyn:game/0", "alongside": { "m:menu/one": { "order": 2 }, "m:menu/two": { "order": 1 }, "m:menu/three": { } } }
            """);
        Assert.True(set.Validate().IsClean, set.Validate().Describe());
        Assert.Equal(["two", "one"], HudsAlongside.Of(set, MenuKind.Battle).Select(m => m.Id.Key));
        Assert.Equal(["three"], HudsAlongside.Of(set, MenuKind.TrekHud).Select(m => m.Id.Key));
        var met = false;
        var run = new MenuRun(set, new BattleModel(set, () => new(new CombatGuiFrame(0, "", null, new(0, 0, 0), [], null), CombatState.Turn, null), () => 0, _ => met), set.Get<MenuRecord>(RecordId.Parse("m:menu/one")));
        run.Update();
        Assert.Empty(run.Pieces);
        met = true;
        run.Update();
        Assert.Single(run.Pieces);
    }

    [Fact]
    public void OnlyHudsAreAlongsideTheGames()
    {
        var set = With("""{ "id": "m:menu/hud", "kind": "TrekHud" }""");
        var game = new GameRecord(RecordId.Parse("aidyn:game/0"), MenuWorld.Look, MenuWorld.Look, MenuWorld.Look) { Alongside = new Dictionary<RecordId, MenuAlongside> { [RecordId.Parse("aidyn:menu/conversation")] = new(), [RecordId.Parse("m:menu/hud")] = new(2) } };
        Assert.Single(SettingRules.Problems(game, set), p => p.Path == "alongside.aidyn:menu/conversation" && p.Message.Contains("only a HUD"));
        var used = game with { Menus = new Dictionary<MenuKind, RecordId> { [MenuKind.TrekHud] = RecordId.Parse("m:menu/hud") } };
        Assert.Contains(SettingRules.Problems(used, set), p => p.Path == "alongside.m:menu/hud" && p.Message.Contains("uses already"));
    }
}
