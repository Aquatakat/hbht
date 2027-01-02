using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Tests;

/// <summary>
/// The pause menu's System tab (<c>WidgetOptionsMenu</c>): the options with the port's graphics page, the name
/// entry (<c>InputMenu</c>), and the save and load screens (<c>WidgetContPakData</c>), as 1.0's code has them.
/// </summary>
public class SystemMenuTests(BarterPlugins fixture) : IClassFixture<BarterPlugins>, IDisposable
{
    private readonly string _saves = Path.Combine(Path.GetTempPath(), "hbht-saves-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_saves))
            Directory.Delete(_saves, recursive: true);
    }

    // Options.

    [Fact]
    public void TheVolumesStepByAHundredthAndStopAtTheirEnds()
    {
        var settings = new Settings();
        var changes = 0;
        settings.Changed += () => changes++;
        var options = new OptionsMenu(settings, inGame: true);
        options.Accept();

        Assert.Equal(OptionsPage.Audio, options.Page);
        Assert.Equal((100, 65), (settings.SoundVolume, settings.MusicVolume));
        options.Change(1);
        Assert.Equal(100, settings.SoundVolume);
        Assert.Equal(0, changes);
        options.Change(-1);
        options.MoveCursor(1);
        options.Change(1);
        Assert.Equal((99, 66), (settings.SoundVolume, settings.MusicVolume));
        Assert.Equal(2, changes);
        Assert.True(options.Changed);
    }

    [Fact]
    public void TheMainPageIsThePagesThenRenameSetOffByHalfALine()
    {
        var options = new OptionsMenu(new Settings(), inGame: true);

        Assert.Equal(["Audio", "Video", "Enhancements", "Controls", "Rename Character"], options.Rows.Rows.Select(r => r.Label));
        Assert.Equal([false, false, false, false, true], options.Rows.Rows.Select(r => r.GapBefore));
        // The title screen's has no rename, as the original's leaves out its GAME rows, but the port's Check for Updates in its place.
        var title = new OptionsMenu(new Settings(), inGame: false);
        Assert.Equal(["Audio", "Video", "Enhancements", "Controls", OptionsMenu.UpdatesRow], title.Rows.Rows.Select(r => r.Label));
        Assert.True(title.Rows.Rows[^1].GapBefore);
    }

    [Theory]
    [InlineData(0, OptionsPage.Audio)]
    [InlineData(1, OptionsPage.Video)]
    [InlineData(2, OptionsPage.Enhancements)]
    [InlineData(3, OptionsPage.Controls)]
    public void ALinkOpensItsPageAndBReturnsToItsRow(int row, OptionsPage page)
    {
        var options = new OptionsMenu(new Settings(), inGame: true);
        options.Point(row);

        Assert.Null(options.Accept());
        Assert.Equal(page, options.Page);
        Assert.Equal(0, options.Rows.Cursor);
        Assert.True(options.Back());
        Assert.Equal(OptionsPage.Main, options.Page);
        Assert.Equal(row, options.Rows.Cursor);
        Assert.False(options.Back());
    }

    [Fact]
    public void TheVideoAndEnhancementsPagesListTheirSettings()
    {
        var options = new OptionsMenu(new Settings(), inGame: true);
        options.Point(1);
        options.Accept();
        Assert.Equal(["Display", "Window Size", "Render Resolution", "Frame Rate Limit", "V-Sync", "Anti-Aliasing", "Renderer"],
            options.Rows.Rows.Select(r => r.Label));
        options.Back();
        options.Point(2);
        options.Accept();
        Assert.Equal(["Preset", "Draw Distance", "Object Distance", "Model Detail", "Rain and Snow", "Menu Style", "Menu Filter", "Pace",
                "Movement", "Trek Camera", "Status Auras", "Combat Turns", "Combat Camera", "Battle AI"],
            options.Rows.Rows.Select(r => r.Label));
        // A new player's are the Enhanced preset's.
        Assert.Equal(["Enhanced", "Extended", "3x", "Highest", "8x", "Smaller", "Video Out", "Brisk", "Smoother", "Enhanced", "More Often", "Start Early",
                "Enhanced", "Original"],
            options.Rows.Rows.Select(r => r.ValueName));
    }

    /// <summary>Settings at the original's, the Original preset, rather than a new player's.</summary>
    private static Settings OriginalSettings()
    {
        var settings = new Settings();
        Enhancements.Original.ApplyTo(settings);
        return settings;
    }

    private static OptionsMenu EnhancementsPage(Settings settings)
    {
        var options = new OptionsMenu(settings, inGame: true);
        options.Point(2);
        options.Accept();
        return options;
    }

    private static string? ValueOf(OptionsMenu options, string label) => options.Rows.Rows.Single(r => r.Label == label).ValueName;

    private static void ChangeRow(OptionsMenu options, string label, int by)
    {
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == label));
        options.Change(by);
    }

    [Fact]
    public void ThePresetSetsTheEnhancementsTogether()
    {
        var settings = OriginalSettings();
        var options = EnhancementsPage(settings);
        // Before there's a Custom mix of the player's, the preset steps between Original and Enhanced.
        Assert.Equal(["Original", "Enhanced"], options.Rows.Rows[0].Values);
        ChangeRow(options, OptionsMenu.PresetLabel, 1);
        Assert.True(options.Changed);
        Assert.Equal(["Enhanced", "Extended", "3x", "Highest", "8x", "Smaller", "Video Out", "Brisk", "Smoother", "Enhanced", "More Often", "Start Early",
                "Enhanced", "Original"],
            options.Rows.Rows.Select(r => r.ValueName));
        ChangeRow(options, OptionsMenu.PresetLabel, 1);
        Assert.Equal(Enhancements.Original, Enhancements.From(settings));
    }

    [Fact]
    public void ChangingARowTurnsThePresetToCustomAndBack()
    {
        var settings = new Settings();
        var options = EnhancementsPage(settings);
        Assert.Equal("Enhanced", ValueOf(options, OptionsMenu.PresetLabel));
        ChangeRow(options, "Rain and Snow", -1);
        Assert.Equal("Custom", ValueOf(options, OptionsMenu.PresetLabel));
        ChangeRow(options, "Rain and Snow", 1);
        Assert.Equal("Enhanced", ValueOf(options, OptionsMenu.PresetLabel));

        // Every row back to the original's, one at a time, makes it Original; the Menu Filter is the video out's under both.
        ChangeRow(options, "Draw Distance", 1);
        ChangeRow(options, "Object Distance", 1);
        ChangeRow(options, "Model Detail", 1);
        ChangeRow(options, "Rain and Snow", 1);
        ChangeRow(options, "Menu Style", -1);
        ChangeRow(options, "Pace", 1);
        ChangeRow(options, "Movement", 1);
        ChangeRow(options, "Trek Camera", 1);
        ChangeRow(options, "Status Auras", 1);
        Assert.Equal("Custom", ValueOf(options, OptionsMenu.PresetLabel));
        ChangeRow(options, "Combat Turns", 1);
        // Under Start Early the combat camera was Enhanced, which it's kept as: one row left.
        Assert.Equal("Custom", ValueOf(options, OptionsMenu.PresetLabel));
        ChangeRow(options, "Combat Camera", 1);
        Assert.Equal("Original", ValueOf(options, OptionsMenu.PresetLabel));
        Assert.Equal(Enhancements.Original, Enhancements.From(settings));
    }

    [Fact]
    public void ThePresetCountsTheCombatCameraAsStartEarlyShowsIt()
    {
        var settings = new Settings();
        // Combat Camera kept as Original for when Combat Turns is Original again: the row shows Enhanced, so the preset is too.
        settings.CombatCamera = HBHT.Core.Cameras.CameraStyle.Original;
        Assert.Equal(EnhancementPreset.Enhanced, Enhancements.From(settings).Preset);
        // Trek's is the player's under either, so it's a mix of their own.
        settings.TrekCamera = HBHT.Core.Cameras.CameraStyle.Original;
        Assert.Equal(EnhancementPreset.Custom, Enhancements.From(settings).Preset);
    }

    [Fact]
    public void ThePresetStepsBackToThePlayersCustomMix()
    {
        var settings = OriginalSettings();
        var options = EnhancementsPage(settings);
        ChangeRow(options, "Pace", 1);
        ChangeRow(options, "Movement", 1);
        var mix = Enhancements.From(settings);
        Assert.Equal(["Original", "Enhanced", "Custom"], options.Rows.Rows[0].Values);
        Assert.Equal("Custom", ValueOf(options, OptionsMenu.PresetLabel));

        // Off Custom to Original, then Enhanced, then back round to the mix as it was.
        ChangeRow(options, OptionsMenu.PresetLabel, 1);
        Assert.Equal("Original", ValueOf(options, OptionsMenu.PresetLabel));
        Assert.Equal(mix, settings.CustomEnhancements);
        ChangeRow(options, OptionsMenu.PresetLabel, 1);
        Assert.Equal("Enhanced", ValueOf(options, OptionsMenu.PresetLabel));
        ChangeRow(options, OptionsMenu.PresetLabel, 1);
        Assert.Equal("Custom", ValueOf(options, OptionsMenu.PresetLabel));
        Assert.Equal(mix, Enhancements.From(settings));
    }

    [Fact]
    public void ThePlayersCustomMixIsKeptInTheSettingsFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "hbht-preset-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(folder, "settings.json");
            var settings = new Settings { CustomEnhancements = Enhancements.Original with { BriskPace = true, UiFilter = UiFilter.Smooth } };
            // No file yet: a new player's, at the Enhanced preset.
            Assert.Equal(EnhancementPreset.Enhanced, Enhancements.From(Settings.Load(path)).Preset);
            settings.Save(path);
            Assert.Equal(settings.CustomEnhancements, Settings.Load(path).CustomEnhancements);
            // A player at the original's stays there: every setting is written, so none reads back as a new player's.
            var original = new Settings();
            Enhancements.Original.ApplyTo(original);
            original.Save(path);
            Assert.Equal(Enhancements.Original, Enhancements.From(Settings.Load(path)));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheCombatCameraRowSaysEnhancedUnderStartEarly()
    {
        var settings = OriginalSettings();
        var options = new OptionsMenu(settings, inGame: true);
        options.Point(2);
        options.Accept();
        var labels = options.Rows.Rows.Select(r => r.Label).ToList();
        options.Point(labels.IndexOf("Combat Camera"));
        options.Change(1);
        Assert.Equal(HBHT.Core.Cameras.CameraStyle.Enhanced, settings.CombatCamera);
        Assert.Equal("Enhanced", options.Rows.Rows[labels.IndexOf("Combat Camera")].ValueName);
        // Combat Turns to Start Early: the Combat Camera row is Enhanced, which Start Early's director always is, and can't be changed; the
        // setting is kept for when it's Original again.
        options.Point(labels.IndexOf("Combat Turns"));
        options.Change(1);
        Assert.Equal(["Enhanced"], options.Rows.Rows[labels.IndexOf("Combat Camera")].Values);
        options.Point(labels.IndexOf("Combat Camera"));
        options.Change(1);
        Assert.Equal(HBHT.Core.Cameras.CameraStyle.Enhanced, settings.CombatCamera);
        options.Point(labels.IndexOf("Combat Turns"));
        options.Change(1);
        Assert.Equal("Enhanced", options.Rows.Rows[labels.IndexOf("Combat Camera")].ValueName);
    }

    [Fact]
    public void TrekAndConversationsKeepTheirOwnCameraUnderStartEarly()
    {
        var settings = new Settings();
        var options = EnhancementsPage(settings);
        Assert.Equal("Start Early", ValueOf(options, "Combat Turns"));
        ChangeRow(options, "Trek Camera", 1);
        Assert.Equal(("Original", "Enhanced"), (ValueOf(options, "Trek Camera"), ValueOf(options, "Combat Camera")));
        var playing = SessionSettings.From(settings);
        Assert.Equal((Cameras.CameraStyle.Original, Cameras.CameraStyle.Original, Cameras.CameraStyle.Enhanced),
            (playing.TrekCamera, playing.DialogueCamera, playing.Camera));
    }

    [Fact]
    public void AnOlderFilesOneCameraIsBothOfTheSettingsItBecame()
    {
        var path = Path.Combine(_saves, "camera.json");
        Directory.CreateDirectory(_saves);
        File.WriteAllText(path, """{"camera": "Original", "combatTurns": "StartEarly", "customEnhancements": {"combatTurns": "Original", "camera": "Enhanced"}}""");
        var read = Settings.Load(path);
        Assert.Equal((Cameras.CameraStyle.Original, Cameras.CameraStyle.Original), (read.TrekCamera, read.CombatCamera));
        Assert.Equal((Cameras.CameraStyle.Enhanced, Cameras.CameraStyle.Enhanced),
            (read.CustomEnhancements!.TrekCamera, read.CustomEnhancements.CombatCamera));
        // Saved, it has the two, which are then the player's each.
        read.TrekCamera = Cameras.CameraStyle.Enhanced;
        read.Save(path);
        Assert.DoesNotContain("\"camera\": \"", File.ReadAllText(path), StringComparison.Ordinal);
        read = Settings.Load(path);
        Assert.Equal((Cameras.CameraStyle.Enhanced, Cameras.CameraStyle.Original), (read.TrekCamera, read.CombatCamera));
    }

    [Fact]
    public void TheVideoPageListsSizesForTheScreen()
    {
        var settings = new Settings();
        // A 1080p screen whose taskbar leaves 1040 lines for a window, with the window at 1280 × 960.
        var options = new OptionsMenu(settings, inGame: true, ScreenInfo.Default);
        options.Point(1);
        options.Accept();
        OptionRow Row(string label) => options.Rows.Rows.Single(r => r.Label == label);

        Assert.Equal(["640x480", "960x720", "1280x720", "1280x960", "1600x900", "Maximized"], Row("Window Size").Values);
        Assert.Equal("1280x960", Row("Window Size").ValueName);
        // The original's line counts, then parts of the window's size.
        Assert.Equal(["240p", "480p", "50%", "75%", "100%", "150%", "200%"], Row("Render Resolution").Values);
        Assert.Equal("100%", Row("Render Resolution").ValueName);
        Assert.Equal(["Display", "30 FPS", "60 FPS", "90 FPS", "120 FPS", "144 FPS", "Unlimited"], Row("Frame Rate Limit").Values);
        Assert.Equal("Display", Row("Frame Rate Limit").ValueName);

        options.Point(1);
        options.Change(1);
        Assert.Equal((1600, 900), (settings.WindowWidth, settings.WindowHeight));
        options.Point(2);
        options.Change(1);
        Assert.Equal((0, 1.5f), (settings.WorldLines, settings.RenderScale));
        options.Change(2);
        Assert.Equal((240, 1f), (settings.WorldLines, settings.RenderScale));
        Assert.Equal("240p", Row("Render Resolution").ValueName);

        // Fullscreen is the screen's own size, which the stick can't change.
        options.Point(0);
        options.Change(1);
        Assert.True(settings.Fullscreen);
        Assert.Equal(["1920x1080"], Row("Window Size").Values);
        Assert.Equal("240p", Row("Render Resolution").ValueName);
    }

    [Fact]
    public void OlderRenderSettingsReadAsTheirScale()
    {
        using var folder = new TempPlugins();
        Directory.CreateDirectory(folder.Root);
        var path = Path.Combine(folder.Root, "settings.json");
        File.WriteAllText(path, """{ "worldLines": 0, "supersampled": true }""");
        Assert.Equal((0, 2f), (Settings.Load(path).WorldLines, Settings.Load(path).RenderScale));
        File.WriteAllText(path, """{ "worldLines": 1080, "supersampled": false }""");
        Assert.Equal((0, 1f), (Settings.Load(path).WorldLines, Settings.Load(path).RenderScale));
        File.WriteAllText(path, """{ "worldLines": 480 }""");
        Assert.Equal(480, Settings.Load(path).WorldLines);

        // And the old name isn't written again.
        Settings.Load(path).Save(path);
        Assert.DoesNotContain("supersampled", File.ReadAllText(path));
    }

    [Fact]
    public void WindowSizeIsTheWindowAsItIs()
    {
        var settings = new Settings { WindowWidth = 1280, WindowHeight = 960 };
        var options = new OptionsMenu(settings, inGame: true, ScreenInfo.Default);
        options.Point(1);
        options.Accept();
        OptionRow Row(string label) => options.Rows.Rows.Single(r => r.Label == label);

        // Maximized is the last size.
        options.Point(1);
        Assert.Equal("1280x960", Row("Window Size").ValueName);
        options.Change(1);
        options.Change(1);
        Assert.True(settings.Maximized);
        Assert.Equal("Maximized", Row("Window Size").ValueName);
        // A size restores it.
        options.Change(1);
        Assert.False(settings.Maximized);
        Assert.Equal("640x480", Row("Window Size").ValueName);

        // A size the player dragged the window to is listed among them, as the runtime sets it.
        (settings.WindowWidth, settings.WindowHeight) = (1111, 777);
        options.Refresh(ScreenInfo.Default with { WindowWidth = 1111, WindowHeight = 777 });
        Assert.Equal("1111x777", Row("Window Size").ValueName);
        Assert.Contains("1111x777", Row("Window Size").Values);
    }

    [Fact]
    public void AnEnhancementWrapsRoundItsValues()
    {
        var settings = OriginalSettings();
        var options = new OptionsMenu(settings, inGame: true);
        options.Point(2);
        options.Accept();
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == "Menu Style"));

        Assert.Equal("Original", options.Rows.Current!.ValueName);
        options.Change(1);
        Assert.Equal(PickedMenuStyle.Smaller, settings.MenuStyle);
        options.Accept();
        Assert.Equal(PickedMenuStyle.Smallest, settings.MenuStyle);
        options.Change(1);
        Assert.Equal(PickedMenuStyle.Original, settings.MenuStyle);
        options.Change(-1);
        Assert.Equal(PickedMenuStyle.Smallest, settings.MenuStyle);

        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == "Object Distance"));
        options.Change(-1);
        Assert.Equal(3, settings.ObjectDistance);
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Label == "Menu Filter"));
        Assert.Equal("Video Out", options.Rows.Current!.ValueName);
    }

    [Fact]
    public void RenameCharacterLeadsOutOfTheOptions()
    {
        var options = new OptionsMenu(new Settings(), inGame: true);
        options.Point(4);

        Assert.Equal(OptionLink.RenameCharacter, options.Accept());
    }

    [Fact]
    public void SettingsKeepInTheirFile()
    {
        Directory.CreateDirectory(_saves);
        var path = Path.Combine(_saves, "settings.json");
        new Settings
        {
            MusicVolume = 30, MenuStyle = PickedMenuStyle.Smallest, UiFilter = UiFilter.Smooth, BriskPace = true, ObjectDistance = 3, ExtendedDrawDistance = true,
            Movement = Movement.MovementMode.Modern, Renderer = Renderer.Compatibility,
        }.Save(path);

        var read = Settings.Load(path);

        Assert.Equal((30, PickedMenuStyle.Smallest, UiFilter.Smooth, true, 3f, true), (read.MusicVolume, read.MenuStyle, read.UiFilter, read.BriskPace, read.ObjectDistance, read.ExtendedDrawDistance));
        Assert.Equal(Movement.MovementMode.Modern, read.Movement);
        Assert.Equal(Renderer.Compatibility, read.Renderer);
        Assert.Contains("\"renderer\": \"Compatibility\"", File.ReadAllText(path));
        Assert.Equal(Renderer.ForwardPlus, Settings.Load(Path.Combine(_saves, "none.json")).Renderer);
        Assert.Equal(100, Settings.Load(Path.Combine(_saves, "none.json")).SoundVolume);
    }

    // The name entry.

    [Fact]
    public void TheFirstLetterAndAnyAfterASpaceAreCapitalsTheRestSmall()
    {
        var entry = new NameEntry("");
        foreach (var c in "BOB the")
            entry.Type(c);

        Assert.Equal("Bob The", entry.Name);
        entry.Confirm();
        Assert.Equal("Bob The", entry.Chosen);
    }

    [Fact]
    public void ANameIsAtMostTenLettersAndTheLastSlotTakesEachInTurn()
    {
        var entry = new NameEntry("");
        foreach (var c in "abcdefghijkl")
            entry.Type(c);

        Assert.Equal("Abcdefghil", entry.Name);
        Assert.Equal(9, entry.Slot);
    }

    [Fact]
    public void MovingOverTheKeysWritesIntoTheSlotAndATypesIt()
    {
        var entry = new NameEntry("Al");

        // The cursor starts on OK, which writes nothing.
        Assert.Equal(NameEntry.OkKey, NameEntry.Keys[entry.Key]);
        entry.Point(NameEntry.Keys.IndexOf('X'));
        Assert.Equal("Alx", entry.Name);
        entry.Move(1, 0);
        Assert.Equal("Aly", entry.Name);
        entry.Accept();
        Assert.Equal(3, entry.Slot);
        // Down a row, 13 keys on.
        entry.Move(0, 1);
        Assert.Equal('>', NameEntry.Keys[entry.Key]);
        Assert.Equal("Aly>", entry.Name);
    }

    [Fact]
    public void StartGoesToOkThenConfirmsAndBCancels()
    {
        var entry = new NameEntry("Alaron");
        entry.Point(0);
        entry.Start();
        Assert.Equal(NameEntry.OkKey, NameEntry.Keys[entry.Key]);
        Assert.Null(entry.Chosen);
        entry.Start();
        // The letter the cursor only showed isn't kept.
        Assert.Equal("Alaron", entry.Chosen);

        var cancelled = new NameEntry("Alaron");
        cancelled.Type('x');
        cancelled.Back();
        Assert.True(cancelled.Cancelled);
        Assert.Null(cancelled.Chosen);
    }

    [Fact]
    public void TheLastThreeKeysPutTheSlotBack()
    {
        var entry = new NameEntry("Alaron");
        entry.Point(NameEntry.Keys.IndexOf('B'));
        entry.Accept();
        entry.Point(NameEntry.Keys.IndexOf(' '));
        Assert.Equal("Alaronb ", entry.Name);
        // Onto Rub Out: the slot is empty again, its underscore shown, and A rubs out the b typed.
        entry.Move(1, 0);
        Assert.Equal("Alaronb", entry.Name);
        Assert.Equal(7, entry.Slot);
        entry.Accept();
        Assert.Equal("Alaron", entry.Name);
        // Onto OK from a letter, then confirmed.
        entry.Point(NameEntry.Keys.IndexOf('Z'));
        entry.Point(NameEntry.Keys.IndexOf(NameEntry.OkKey));
        Assert.Equal("Alaron", entry.Name);
        entry.Accept();
        Assert.Equal("Alaron", entry.Chosen);

        // A full name's last slot gets its own letter back.
        var full = new NameEntry("Abcdefghij");
        full.Point(NameEntry.Keys.IndexOf('X'));
        Assert.Equal("Abcdefghix", full.Name);
        full.Point(NameEntry.Keys.IndexOf(NameEntry.CancelKey));
        Assert.Equal("Abcdefghij", full.Name);
    }

    [Fact]
    public void RubbingOutTakesTheLastLetter()
    {
        var entry = new NameEntry("Ann");
        entry.RubOut();
        entry.RubOut();

        Assert.Equal("A", entry.Name);
        Assert.Equal(1, entry.Slot);
    }

    [Fact]
    public void TheSystemTabRenamesAlaronFromTheOptions()
    {
        var alaron = Characters.Create(Characters.Alaron());
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), alaron);
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);

        Assert.True(system.OnList);
        system.Items.Point((int)SystemItem.Options);
        system.Accept();
        Assert.Equal(SystemPage.Options, system.Page);
        Assert.False(system.OnList);
        system.Options!.Point(4);
        system.Accept();
        Assert.Equal(SystemPage.Rename, system.Page);
        system.Rename!.Type('o');
        Assert.True(system.Start());
        Assert.True(system.Start());

        Assert.Equal(SystemPage.Options, system.Page);
        Assert.Equal(alaron.RecordName + "o", alaron.Name);
        Assert.True(system.Back());
        Assert.True(system.OnList);
        Assert.False(system.Back());
    }

    [Fact]
    public void ACheatCodeTypedAsTheNameIsntTakenAndTheEntryStaysOpenOnTheOldName()
    {
        var alaron = Characters.Create(Characters.Alaron());
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), alaron);
        var asked = new List<string>();
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
        system.Cheat = (name, show) =>
        {
            asked.Add(name);
            if (name != "Keepbusy")
                return false;
            show("Enter Imadoofus.");
            return true;
        };
        system.Items.Point((int)SystemItem.Options);
        system.Accept();
        system.Options!.Point(4);
        system.Accept();
        var was = alaron.Name;
        while (system.Rename!.Name.Length > 0)
            Assert.True(system.RubOutName());
        foreach (var c in "keepbusy")
            Assert.True(system.TypeName(c));
        Assert.True(system.ConfirmName());

        // Cheats.Check: the code isn't the name, the entry goes on with the old one, and the code's message is up, taking the next press.
        Assert.Equal(["Keepbusy"], asked);
        Assert.Equal(was, alaron.Name);
        Assert.Equal(SystemPage.Rename, system.Page);
        Assert.Equal(was, system.Rename!.Name);
        Assert.Equal("Enter Imadoofus.", system.Overlay.Message!.Text);
        Assert.True(system.TypeName('x'));
        Assert.Equal(was, system.Rename.Name);

        // A name that's no code is taken.
        for (var i = 0; i < 30 && system.Overlay.Message is not null; i++)
        {
            system.Step();
            system.Overlay.Dismiss();
        }
        Assert.True(system.TypeName('o'));
        Assert.True(system.ConfirmName());
        Assert.Equal(was + "o", alaron.Name);
        Assert.Equal(SystemPage.Options, system.Page);
    }

    /// <summary>A page fades by the menu's clock, 60 of 255 a tick (<c>0x8003f81c</c>), and each says when it came up and went. That it fades is drawn; that it's still fading is the core's.</summary>
    [Fact]
    public void EachPageCrossfadesWithTheOneBeforeIn5Ticks()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
        Assert.False(system.Fading);

        system.Step();
        system.Items.Point((int)SystemItem.Options);
        system.Accept();
        var options = system.Options!;
        Assert.Equal((SystemPage.Options, true, 1), (system.Page, system.Fading, options.ShownFrom));
        for (var i = 0; i < 5; i++)
        {
            Assert.True(system.Fading);
            system.Step();
        }
        Assert.False(system.Fading);

        // The options have gone back to their main page, on the way there.
        options.Point(2);
        system.Accept();
        Assert.Equal((OptionsPage.Enhancements, true), (options.Page, system.Fading));
        system.Back();
        Assert.Equal((OptionsPage.Main, 2), (options.Page, options.Rows.Cursor));
        // Back to the list, which the options fade out over.
        system.Back();
        Assert.Equal((SystemPage.List, true, 6, 6), (system.Page, options.IsLeft, options.ShownFrom, system.ListFrom));
        // The Theatre's page as the menu reopens on it after a cinematic shows at once.
        system.ShowTheatre(fade: false);
        Assert.False(system.Fading);
    }

    /// <summary>The name entry comes up in place of the options, which come back as they were.</summary>
    [Fact]
    public void TheOptionsGoWhileANameIsEnteredAndComeBack()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
        system.Items.Point((int)SystemItem.Options);
        system.Accept();
        var options = system.Options!;
        options.Point(options.Rows.Rows.ToList().FindIndex(r => r.Setting == OptionSetting.RenameCharacter));
        system.Accept();
        var entry = system.Rename!;
        Assert.Equal((true, false), (options.IsLeft, entry.IsLeft));
        // The letters aren't rows that a pointer puts the cursor on, and the keys are.
        Assert.False(system.Point(Pointed.Row, 0));
        Assert.True(system.Point(Pointed.Key, 3));
        Assert.Equal(3, entry.Key);
        system.Back();
        Assert.Equal((false, true, SystemPage.Options), (options.IsLeft, entry.IsLeft, system.Page));
        Assert.Same(options, system.Options);
    }

    /// <summary>Where a page was scrolled to was in the core once, and on tapes. One of those still plays.</summary>
    [Fact]
    public void AnOldTapesScrollIsHeardAndDoesNothing()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
        system.Items.Point((int)SystemItem.Options);
        system.Accept();
        system.Options!.Point(3);
        var was = system.Options.Revision;
        Assert.True(system.Point(Pointed.View, 4));
        Assert.Equal((3, was), (system.Options.Rows.Cursor, system.Options.Revision));
    }

    [Fact]
    public void CreditsAndHelpCloseTheMenuForWhatTheyStart()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);

        Assert.Equal(Enum.GetValues<SystemItem>().Where(i => i is not (SystemItem.Flee or SystemItem.NewGame or SystemItem.Skip or SystemItem.Update or SystemItem.Mods)), system.Items.Rows);
        Assert.Equal("L160", system.Label(SystemItem.LoadGame));
        Assert.Equal("L377", system.Label(SystemItem.SaveGame));
        Assert.Equal("Credits", system.Label(SystemItem.Credits));
        // Each ends the menu with its exit code: 5 for the credits and 3 for help (PauseMenu.Exit).
        system.Items.Point((int)SystemItem.Credits);
        Assert.Equal(PauseExit.Credits, system.Accept());
        Assert.Equal(5, (int)PauseExitCode.Credits);
        system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
        system.Items.Point((int)SystemItem.Help);
        Assert.Equal(PauseExit.Help, system.Accept());
        Assert.Equal(3, (int)PauseExitCode.Help);
        // The other rows open their screens, and the menu stays open.
        foreach (var item in new[] { SystemItem.LoadGame, SystemItem.SaveGame, SystemItem.Options, SystemItem.Theater })
        {
            system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves);
            system.Items.Point((int)item);
            Assert.Null(system.Accept());
            Assert.False(system.OnList);
        }
    }

    [Fact]
    public void CombatsListIsOptionsAndFleeWhenThePartyCanFlee()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        // OptionsMenu's combat branch: Options (161) and, while the party can flee from a turn's pause, Flee (378).
        var system = SystemMenu.ForCombat(fixture.Plugins, new Settings(), party, _saves, canFlee: true);
        Assert.Equal([SystemItem.Options, SystemItem.Flee, SystemItem.Quit], system.Items.Rows);
        Assert.Equal("L378", system.Label(SystemItem.Flee));
        system.Items.Point(1);
        Assert.Equal(PauseExit.Flee, system.Accept());
        Assert.Equal([SystemItem.Options, SystemItem.Quit], SystemMenu.ForCombat(fixture.Plugins, new Settings(), party, _saves, canFlee: false).Items.Rows);
    }

    // The renderer, which restarts the game to change.

    /// <summary>Opens the System tab's Options at the Video page's Renderer, as the stick and A would.</summary>
    private static OptionRow OpenRenderer(SystemMenu system)
    {
        system.Items.Point(system.Items.Rows.ToList().IndexOf(SystemItem.Options));
        system.Accept();
        system.Point(1);
        system.Accept();
        var rows = system.Options!.Rows.Rows.ToList();
        system.Point(rows.FindIndex(r => r.Label == OptionsMenu.RendererRow));
        return system.Options.Rows.Current!;
    }

    [Fact]
    public void TheRendererAsksWhetherToRestartOnAnother()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var settings = new Settings();
        var system = SystemMenu.ForTrek(fixture.Plugins, settings, party, _saves, screen: () => ScreenInfo.Default with { Renderer = Renderer.Mobile });

        // The row shows the renderer running; the stick doesn't change it.
        var row = OpenRenderer(system);
        Assert.Equal("Mobile", row.ValueName);
        system.Sideways(1);
        Assert.Equal(Renderer.ForwardPlus, settings.Renderer);

        // A asks, its cursor on staying, then the other two in the options' order.
        Assert.Null(system.Accept());
        var box = Assert.IsType<MenuChoice>(system.Overlay.Choice);
        Assert.Equal(SystemMenu.RendererQuestion, box.Text);
        Assert.Equal(["Remain on Mobile", "Change to Forward+", "Change to Compatibility"], box.Choices.Rows);
        Assert.Equal(0, box.Choices.Cursor);
        // Staying, or B, takes it down with nothing changed; the options' cursor stays put under it.
        Assert.Null(system.Accept());
        Assert.Null(system.Overlay.Choice);
        system.Accept();
        Assert.True(system.Back());
        Assert.Null(system.Overlay.Choice);
        Assert.Equal(OptionsMenu.RendererRow, system.Options!.Rows.Current!.Label);

        // Another ends the menu to restart on it, and leaves the setting to the run that starts on it.
        system.Accept();
        system.MoveCursor(2);
        Assert.Equal(PauseExit.Restart(Renderer.Compatibility), system.Accept());
        Assert.Equal(Renderer.ForwardPlus, settings.Renderer);
        Assert.Null(system.Ended);
    }

    [Fact]
    public void TheTitlesRendererEndsItsMenuAtOnce()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTitle(fixture.Plugins, new Settings(), party, _saves);
        OpenRenderer(system);
        system.Accept();
        system.MoveCursor(1);

        Assert.Equal(PauseExit.Restart(Renderer.Mobile), system.Accept());
        Assert.Equal(PauseExit.Restart(Renderer.Mobile), system.Ended);
    }

    [Fact]
    public void CombatsOptionsLeaveTheRendererOut()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForCombat(fixture.Plugins, new Settings(), party, _saves, canFlee: true);
        OpenRenderer(system);

        Assert.DoesNotContain(system.Options!.Rows.Rows, r => r.Label == OptionsMenu.RendererRow);
        Assert.Contains(system.Options.Rows.Rows, r => r.Label == "Anti-Aliasing");
    }

    [Theory]
    [InlineData(Renderer.Mobile, Renderer.Mobile, "Renderer changed to Mobile.")]
    [InlineData(Renderer.Mobile, Renderer.Compatibility, "Renderer failed to change to Mobile and is on Compatibility.")]
    public void ComingBackSaysHowTheRestartWent(Renderer asked, Renderer running, string said)
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves, screen: () => ScreenInfo.Default with { Renderer = running });

        system.ShowRestarted(asked, running);

        Assert.Equal(SystemPage.Options, system.Page);
        Assert.Equal(OptionsPage.Video, system.Options!.Page);
        Assert.Equal(OptionsMenu.RendererRow, system.Options.Rows.Current!.Label);
        Assert.Equal(running.Name(), system.Options.Rows.Current.ValueName);
        Assert.Equal(said, system.Overlay.Message!.Text);
        // A press closes it once it has faded in, and the options take the presses again.
        for (var i = 0; i < 5; i++)
            system.Step();
        Assert.Null(system.Accept());
        Assert.Null(system.Overlay.Choice);
        // Back goes to the main page on Video, then the list on Options.
        for (var i = 0; i < 10; i++)
            system.Step();
        Assert.True(system.Back());
        Assert.Equal(OptionsPage.Main, system.Options.Page);
        Assert.True(system.Back());
        Assert.Equal(SystemItem.Options, system.Items.Current);
    }

    // Quit Game, the port's.

    [Fact]
    public void QuitGameIsLastInEveryList()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));

        Assert.Equal(SystemItem.Quit, SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves).Items.Rows[^1]);
        Assert.Equal([SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Quit],
            SystemMenu.ForTitle(fixture.Plugins, new Settings(), party, _saves).Items.Rows);
        Assert.Equal("Quit Game", SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves).Label(SystemItem.Quit));
    }

    [Fact]
    public void TheTitlesQuitGameQuitsAtOnce()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var system = SystemMenu.ForTitle(fixture.Plugins, new Settings(), party, _saves);
        system.Items.Point(3);

        Assert.Equal(PauseExit.Quit, system.Accept());
        Assert.Equal(PauseExit.Quit, system.Ended);
        Assert.Null(system.Quitting);
    }

    [Fact]
    public void ThePauseMenusQuitGameAsksWhereToGoAndWarnsOfUnsavedProgress()
    {
        var party = TradeData.PartyOf(TradeData.Catalog(), ItemData.Flags(), Characters.Create(Characters.Alaron()));
        var unsaved = true;
        var system = SystemMenu.ForTrek(fixture.Plugins, new Settings(), party, _saves, unsaved: () => unsaved);
        system.Items.Point(system.Items.Rows.Count - 1);

        Assert.Null(system.Accept());
        var box = Assert.IsType<MenuChoice>(system.Quitting);
        Assert.Equal(SystemMenu.Unsaved, box.Text);
        Assert.Equal([SystemMenu.QuitToDesktop, SystemMenu.ReturnToTitle, $"L{SaveMenu.Cancel}"], box.Choices.Rows);
        // The tab can't be left while it's up, and the list's cursor stays put under it.
        Assert.False(system.OnList);
        system.Point(0);
        system.MoveCursor(1);
        Assert.Equal((system.Items.Rows.Count - 1, 1), (system.Items.Cursor, box.Choices.Cursor));
        Assert.Equal(PauseExit.ToTitle, system.Accept());
        Assert.Null(system.Quitting);

        // B takes it down, and so does Cancel; the menu stays open.
        system.Accept();
        Assert.True(system.Back());
        Assert.Null(system.Quitting);
        Assert.True(system.OnList);
        system.Accept();
        system.Point(Pointed.Choice, 2);
        Assert.Null(system.Accept());
        Assert.True(system.OnList);

        // Saved and unchanged since, it asks only where to go.
        unsaved = false;
        system.Accept();
        Assert.Equal(("", PopupAbout.Question), (system.Quitting!.Text, system.Quitting.About));
        Assert.Equal(PauseExit.Quit, system.Accept());
    }

    // The save and load screens.

    private static readonly IReadOnlyList<string> Lines =
        [.. Enumerable.Range(0, 560).Select(i => i == SaveMenu.HoursLine ? "Hours: %u:%u:%u" : $"L{i}")];

    private SaveMenu Screen(bool saving) =>
        new(saving, _saves, new MenuText(Lines), _ => "Alaron", id => RecordId.Hex(RecordTypes.Image, 0x100 + int.Parse(id.Key[2..], System.Globalization.NumberStyles.HexNumber) % 0x100));

    private string Write(string name, uint playTime, string? label = null, string? alaronName = null, int minutesAgo = 0)
    {
        Directory.CreateDirectory(_saves);
        var path = Path.Combine(_saves, name + SaveFile.Extension);
        var save = new SaveGame
        {
            Label = label,
            PlayTime = playTime,
            Party = new SaveParty
            {
                Members =
                [
                    new SaveCharacter(Ids.Alaron) { Name = alaronName, Trained = Stats(), Current = Stats() },
                    new SaveCharacter(RecordId.Hex(RecordTypes.Entity, 0x0240)) { Trained = Stats(), Current = Stats() },
                ],
            },
        };
        SaveFile.Write(path, save);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-minutesAgo));
        return path;

        static IReadOnlyDictionary<RecordId, int> Stats() => SaveStats.From([10, 10, 10, 10, 10, 10, 1]);
    }

    [Fact]
    public void LoadingListsTheSavesNewestFirst()
    {
        var old = Write("old", 3905657, minutesAgo: 10);
        var recent = Write("recent", 100);
        var screen = Screen(saving: false);

        Assert.Equal([recent, old], screen.Slots.Select(s => s!.Path));
        Assert.Equal([SaveAction.Load, SaveAction.Delete, SaveAction.Exit], screen.Actions.Rows);
        screen.Shift(1);
        screen.Shift(1);
        Assert.Equal(1, screen.Slot);
        // 3,905,657 ticks is 18 hours, 4 minutes and 54 seconds, which the original prints unpadded and the port pads.
        Assert.Equal("Hours: 18:04:54", screen.Hours(screen.Current!));
        Assert.Equal("Alaron", screen.Name(screen.Current!));
        Assert.Equal(2, screen.Portraits(screen.Current!).Count);
    }

    /// <summary>The save that's shown is another at once, however it slides there, and that's what the actions are for.</summary>
    [Fact]
    public void ThePressesActOnTheSaveThatsShownAtOnce()
    {
        for (var i = 0; i < 6; i++)
            Write($"save{i}", 0, minutesAgo: i);
        var screen = Screen(saving: false);
        screen.Point(1);
        screen.Shift(1);
        screen.Shift(1);
        Assert.Equal((2, 0), (screen.Slot, screen.Actions.Cursor));
        // There's none past the last.
        screen.Shift(9);
        screen.Shift(1);
        screen.Accept();
        Assert.Equal((SaveRequest.Load, screen.Slots[5]!.Path), (screen.Request, screen.Target));
    }

    [Fact]
    public void ASlotShowsItsLabelOrAlaronsName()
    {
        Write("labelled", 0, label: "Before final encounter", minutesAgo: 5);
        Write("renamed", 0, alaronName: "Bob");
        var screen = Screen(saving: false);

        Assert.Equal("Bob", screen.Name(screen.Slots[0]!));
        Assert.Equal("Before final encounter", screen.Name(screen.Slots[1]!));
    }

    [Fact]
    public void LoadingAsksTheRuntimeAtOnce()
    {
        var path = Write("one", 0);
        var screen = Screen(saving: false);
        screen.Accept();

        Assert.Equal((SaveRequest.Load, path), (screen.Request, screen.Target));
        Assert.Null(screen.Choice);
    }

    /// <summary>A game saved with a mod that isn't loaded is loaded only once the player has said to, as what came from the mod is left out.</summary>
    [Fact]
    public void LoadingAGameSavedWithAModThatIsntOnAsksFirst()
    {
        var path = Write("one", 0);
        IReadOnlyList<string> lacks = ["better_bows"];
        var screen = new SaveMenu(false, _saves, new MenuText(Lines), _ => null, _ => null, lacks: _ => lacks);
        screen.Accept();
        Assert.Equal(SaveRequest.None, screen.Request);
        Assert.Equal("Saved with a mod that isn't on: better bows. What it added will be lost.", screen.Choice!.Text);
        Assert.Equal([SaveMenu.LoadAnyway, $"L{SaveMenu.Cancel}"], screen.Choice.Choices.Rows);
        screen.MoveCursor(1);
        screen.Accept();
        Assert.Equal((SaveRequest.None, null), (screen.Request, screen.Choice));
        screen.Accept();
        screen.Accept();
        Assert.Equal((SaveRequest.Load, path), (screen.Request, screen.Target));

        Assert.Contains("2 mods that aren't on", SaveMenu.WithoutMods(["a", "b"]), StringComparison.Ordinal);
    }

    [Fact]
    public void WithNothingSavedLoadingOffersOnlyExit()
    {
        var screen = Screen(saving: false);

        Assert.Empty(screen.Slots);
        Assert.Equal(SaveMenu.NoSaves, screen.Blank);
        Assert.Equal([SaveAction.Exit], screen.Actions.Rows);
        screen.Accept();
        Assert.True(screen.Closed);
    }

    [Fact]
    public void SavingOffersANewSaveFirstWhichWritesWithoutAsking()
    {
        Write("Save 1", 0);
        var screen = Screen(saving: true);

        Assert.Null(screen.Slots[0]);
        Assert.Equal("L553", screen.Blank);
        Assert.Equal([SaveAction.Save, SaveAction.Exit], screen.Actions.Rows);
        screen.Accept();
        Assert.Equal((SaveRequest.Save, Path.Combine(_saves, "Save 2.json")), (screen.Request, screen.Target));

        // The runtime writes it; the screen says so, on the slot just written, and Continue goes back to the list.
        Write("Save 2", 0);
        screen.Saved();
        Assert.Equal(SaveRequest.None, screen.Request);
        Assert.Equal(Path.Combine(_saves, "Save 2.json"), screen.Current!.Path);
        Assert.Equal("L422", screen.Choice!.Text);
        Assert.Equal(["L176"], screen.Choice.Choices.Rows);
        screen.Accept();
        Assert.True(screen.Closed);
    }

    [Fact]
    public void SavingOverAGameAsksFirst()
    {
        var path = Write("one", 0);
        var screen = Screen(saving: true);
        screen.Shift(1);
        screen.Accept();

        Assert.Equal("L410", screen.Choice!.Text);
        Assert.Equal(["L411", "L374"], screen.Choice.Choices.Rows);
        Assert.Equal(SaveRequest.None, screen.Request);
        // A question has no B.
        screen.Back();
        Assert.False(screen.Closed);
        screen.MoveCursor(1);
        screen.Accept();
        Assert.Equal(SaveRequest.None, screen.Request);
        screen.Accept();
        screen.Accept();
        Assert.Equal((SaveRequest.Save, path), (screen.Request, screen.Target));
    }

    [Fact]
    public void DeletingAsksAndStartsAgainFromTheFirstSlot()
    {
        Write("a", 0, minutesAgo: 5);
        var b = Write("b", 0);
        File.WriteAllBytes(SaveSlot.ScreenshotPath(b), [1, 2, 3]);
        var screen = Screen(saving: false);
        screen.Shift(1);
        screen.Shift(-1);
        screen.Point(1);
        screen.Accept();

        Assert.Equal("L372", screen.Choice!.Text);
        Assert.Equal(["L373", "L374"], screen.Choice.Choices.Rows);
        screen.Accept();
        Assert.False(File.Exists(b));
        Assert.False(File.Exists(SaveSlot.ScreenshotPath(b)));
        Assert.Single(screen.Slots);
        Assert.Equal(0, screen.Slot);
    }

    [Fact]
    public void TheNewSlotHasNoDelete()
    {
        var screen = Screen(saving: true);

        Assert.DoesNotContain(SaveAction.Delete, screen.Actions.Rows);
    }
}
