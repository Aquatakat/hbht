using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>The styles the player picks among, which of a menu's answers to one, and the looks one replaces (docs/systems/menus.md#styles).</summary>
public sealed class MenuStylesTests(MenuWorld world) : IClassFixture<MenuWorld>, IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Id(string id) => RecordId.Parse(id);

    private static MenuStyleRecord Style(string id, int lines, int? order = null, params (RecordId Of, RecordId By)[] looks) =>
        new(Id(id), id, lines, order, looks.Length == 0 ? null : looks.ToDictionary(l => l.Of, l => l.By));

    private static MenuStyleRecord Original => MenuStyles.TheGames.Offered[0];

    // ---- Which answers ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("m:menustyle/b", 999, "m:menustyle/b")] // Itself, whatever size it was.
    [InlineData("m:menustyle/gone", 360, "m:menustyle/z")] // The first of the same size, by its order and not its ID.
    [InlineData("m:menustyle/gone", 400, "m:menustyle/z")] // The nearest, smaller or larger.
    [InlineData("m:menustyle/gone", 450, "m:menustyle/c")]
    [InlineData("m:menustyle/gone", 420, "m:menustyle/z")] // As near one way as the other: fewer lines.
    [InlineData("m:menustyle/gone", 1, "m:menustyle/a")]
    [InlineData(null, 480, "m:menustyle/c")]
    public void AStyleThatIsntThereIsAnsweredByTheOneNearest(string? id, int lines, string expected)
    {
        MenuStyleRecord[] styles = [Style("m:menustyle/c", 480), Style("m:menustyle/b", 360), Style("m:menustyle/a", 240), Style("m:menustyle/z", 360, 5)];
        Assert.Equal(expected, MenuStyles.Match(styles, id is null ? null : Id(id), lines)!.Id.ToString());
        Assert.Equal(expected, MenuStyles.Match(styles.Reverse(), id is null ? null : Id(id), lines)!.Id.ToString());
    }

    [Fact]
    public void ThoseWithAnOrderComeFirstAndTheRestByTheirIds() =>
        Assert.Equal(["m:menustyle/z", "m:menustyle/y", "m:menustyle/a", "m:menustyle/b"],
            new MenuStyles([Style("m:menustyle/b", 1), Style("m:menustyle/y", 1, 2), Style("m:menustyle/a", 1), Style("m:menustyle/z", 1, 1)]).Offered.Select(s => s.Id.ToString()));

    // ---- What's offered ---------------------------------------------------------------------------------------------------

    private const string Three = """
        { "id": "aidyn:menustyle/original", "name": "Original", "lines": 240, "order": 1 }, { "id": "aidyn:menustyle/smaller", "name": "Smaller", "lines": 360, "order": 2 },
        { "id": "aidyn:menustyle/smallest", "name": "Smallest", "lines": 480, "order": 3 },
        { "id": "aidyn:menulook/line", "color": [200, 200, 200, 255] }, { "id": "aidyn:menulook/box", "box": { "fill": [0, 0, 0, 255] } },
        { "id": "aidyn:menu/conversation", "kind": "Conversation", "resolution": "Lines", "styles": {
            "aidyn:menustyle/original": { "height": 240, "root": "box" }, "aidyn:menustyle/smaller": { "height": 360, "root": "box" }, "aidyn:menustyle/smallest": { "height": 480, "root": "box" } },
          "elements": { "box": { "width": 20, "height": 10, "look": "aidyn:menulook/box" } } }
        """;

    private PluginSet Load(params string[] mods)
    {
        var dir = _temp.Add(BasePlugin.Folder, null, ("a.json", $"[{Three}]"));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        return PluginSet.Load([dir, .. mods.Select((m, i) => _temp.Mod($"mod{(char)('a' + i)}", m))]);
    }

    private static IEnumerable<string> Names(MenuStyles styles) => styles.Offered.Select(s => s.Name);

    [Fact]
    public void WhatsOfferedIsWhatDoesSomething()
    {
        var set = Load("""
            [{ "id": "moda:menustyle/idle", "name": "Idle", "lines": 240 }, { "id": "moda:menustyle/night", "name": "Night", "lines": 360, "looks": { "aidyn:menulook/box": "aidyn:menulook/line" } },
             { "id": "moda:menustyle/tall", "name": "Tall", "lines": 240 }, { "patch": "aidyn:menu/conversation", "styles": { "moda:menustyle/tall": { "height": 240, "root": "box" } } }]
            """);
        Assert.Equal(["Original", "Smaller", "Smallest", "Night", "Tall"], Names(MenuStyles.For(set)));
    }

    /// <summary>A mod that has every menu in one style leaves the player nothing to pick, whatever a menu of its own that's the same in any style names.</summary>
    [Fact]
    public void MenusInOneStyleLeaveNoChoice()
    {
        var set = Load("""
            [{ "id": "moda:menustyle/tall", "name": "Tall", "lines": 240 },
             { "patch": "aidyn:menu/conversation", "styles": { "aidyn:menustyle/original": null, "aidyn:menustyle/smaller": null, "aidyn:menustyle/smallest": null, "moda:menustyle/tall": { "height": 240, "root": "box" } } }]
            """, """[{ "id": "modb:menu/own", "kind": "Custom", "resolution": "Lines", "styles": { "aidyn:menustyle/smaller": { "height": 360, "root": "a" } }, "elements": { "a": { } } }]""");
        var alone = MenuStyles.For(set);
        Assert.Equal(["Tall"], Names(alone));

        var settings = new Settings();
        Assert.DoesNotContain(Page(alone).Rows.Rows, r => r.Label == OptionsMenu.MenuStyleLabel);
        Assert.Contains(Page(MenuStyles.For(Load())).Rows.Rows, r => r.Label == OptionsMenu.MenuStyleLabel);
        // One that has two is otherwise by which is picked.
        var two = Load("""
            [{ "id": "moda:menu/own", "kind": "Custom", "resolution": "Lines", "styles": { "moda:menustyle/a": { "height": 360, "root": "a" }, "moda:menustyle/b": { "height": 240, "root": "a" } }, "elements": { "a": { } } },
            { "id": "moda:menustyle/a", "name": "A", "lines": 360 }, { "id": "moda:menustyle/b", "name": "B", "lines": 240 }]
            """);
        Assert.Equal(["Original", "Smaller", "Smallest", "A", "B"], Names(MenuStyles.For(two)));
        // Its presets are still told apart by the rest.
        Assert.Equal(EnhancementPreset.Enhanced, Enhancements.From(settings).PresetIn(alone));
    }

    [Fact]
    public void WithNoPluginToSaySoThereAreTheGamesThree()
    {
        Assert.Equal(["Original", "Smaller", "Smallest"], Names(MenuStyles.TheGames));
        Assert.Equal([(PickedMenuStyle.Original, 1), (PickedMenuStyle.Smaller, 2), (PickedMenuStyle.Smallest, 3)], MenuStyles.TheGames.Offered.Select(s => (MenuStyles.Pick(s), s.Order!.Value)));
    }

    // ---- The setting ------------------------------------------------------------------------------------------------------

    private static OptionsMenu Page(MenuStyles styles, Settings? settings = null)
    {
        var options = new OptionsMenu(settings ?? new Settings(), inGame: true, styles: styles);
        options.Show(OptionsPage.Enhancements, OptionsMenu.MenuStyleLabel);
        return options;
    }

    [Fact]
    public void TheRowGoesThroughTheStylesByName()
    {
        var styles = new MenuStyles([.. MenuStyles.TheGames.Offered, Style("m:menustyle/night", 360, 4)]);
        var settings = new Settings();
        var page = Page(styles, settings);
        Assert.Equal("Smaller", page.Rows.Current!.Values[page.Rows.Current.Value]);
        page.Change(1);
        page.Change(1);
        Assert.Equal(new PickedMenuStyle(Id("m:menustyle/night"), 360), settings.MenuStyle);
        Assert.Equal("m:menustyle/night", page.Rows.Current!.Values[page.Rows.Current.Value]);
        Assert.Equal(EnhancementPreset.Custom, Enhancements.From(settings).PresetIn(styles));
        page.Change(1);
        Assert.Equal(PickedMenuStyle.Original, settings.MenuStyle);
        Assert.Equal(["m:menustyle/night", "Original", "Smaller", "Smallest"], new[] { PickedMenuStyle.Smallest, new(Id("m:menustyle/night"), 0), PickedMenuStyle.Original, PickedMenuStyle.Smaller }.Select(p => styles.After(p).Name));
    }

    /// <summary>A preset's own style may not be there to be picked: what answers to it does as well, so the preset is still told.</summary>
    [Fact]
    public void APresetIsToldWhereItsStyleIsAnsweredByAnother()
    {
        var styles = new MenuStyles([Style("m:menustyle/a", 240), Style("m:menustyle/b", 480)]);
        var settings = new Settings();
        var page = Page(styles, settings);
        Assert.Equal("m:menustyle/a", styles.Of(settings.MenuStyle).Name);
        page.Change(1);
        Assert.Equal(EnhancementPreset.Custom, Enhancements.From(settings).PresetIn(styles));
        page.Change(-1);
        Assert.Equal(EnhancementPreset.Enhanced, Enhancements.From(settings).PresetIn(styles));
    }

    private Settings Read(string json)
    {
        Directory.CreateDirectory(_temp.Root);
        var path = Path.Combine(_temp.Root, "settings.json");
        File.WriteAllText(path, json);
        return Settings.Load(path);
    }

    [Theory]
    [InlineData(240, "original")]
    [InlineData(360, "smaller")]
    [InlineData(480, "smallest")]
    public void AnOldSettingsFilesMenuSizeIsTheStyleOfThatSize(int lines, string name)
    {
        var read = Read($$"""
            { "uiLines": {{lines}}, "customEnhancements": { "uiLines": {{lines}}, "extendedDrawDistance": true, "objectDistance": 2, "nearestDetail": true, "precipitationDensity": 1,
            "uiFilter": "Smooth", "briskPace": true, "movement": "Modern", "trekCamera": "Original", "spellAuras": "Battle", "combatTurns": "Original", "combatCamera": "Original" } }
            """);
        var expected = new PickedMenuStyle(RecordId.Named(RecordTypes.MenuStyle, name), lines);
        Assert.Equal((expected, expected), (read.MenuStyle, read.CustomEnhancements!.MenuStyle));
        Assert.Equal(lines, SessionSettings.From(read, MenuStyles.TheGames).UiLines);
        var path = Path.Combine(_temp.Root, "again.json");
        read.Save(path);
        Assert.DoesNotContain("uiLines", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(expected, Settings.Load(path).MenuStyle);
    }

    [Theory]
    [InlineData("""{ "uiLines": 300 }""", "Original")] // As near one way as the other.
    [InlineData("""{ "uiLines": 2160 }""", "Smallest")]
    [InlineData("""{ "uiLines": "many" }""", "Smaller")] // Not a size, so a new player's.
    [InlineData("""{ }""", "Smaller")]
    [InlineData("""{ "menuStyle": { "style": "gone:menustyle/fancy", "lines": 460 } }""", "Smallest")] // A mod's that's gone.
    [InlineData("""{ "menuStyle": { "style": "gone:menustyle/fancy", "lines": 360 }, "uiLines": 240 }""", "Smaller")]
    public void WhateverASettingsFileHasComesToAStyleThereIs(string json, string name) => Assert.Equal(name, MenuStyles.TheGames.Of(Read(json).MenuStyle).Name);

    /// <summary>A style that's gone is kept in the file, so that it's back with its mod.</summary>
    [Fact]
    public void AStyleThatsGoneIsKept()
    {
        var read = Read("""{ "menuStyle": { "style": "gone:menustyle/fancy", "lines": 460 } }""");
        var path = Path.Combine(_temp.Root, "again.json");
        read.Save(path);
        Assert.Equal(new PickedMenuStyle(Id("gone:menustyle/fancy"), 460), Settings.Load(path).MenuStyle);
    }

    // ---- A menu in a style ------------------------------------------------------------------------------------------------

    private static readonly Dictionary<RecordId, MenuInStyle> Styled = new()
    {
        [PickedMenuStyle.Original.Id!.Value] = new(240, "a"), [PickedMenuStyle.Smallest.Id!.Value] = new(600, "b"),
    };

    private PluginSet Games => field ??= Load();

    private static MenuRecord TwoRoots => new(RecordId.Named(RecordTypes.Menu, "test"), MenuKind.Conversation, MenuResolution.Lines, new Dictionary<string, MenuElement>
    {
        ["a"] = new(At: new(1, 1), Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Look: Id("aidyn:menulook/box")), ["inA"] = new("a", Width: MenuSize.Pixels(5), Height: MenuSize.Pixels(5), Look: Id("aidyn:menulook/box")),
        ["b"] = new(At: new(1, 1), Width: MenuSize.Pixels(20), Height: MenuSize.Pixels(20), Look: Id("aidyn:menulook/box")),
    }, Styles: Styled);

    [Fact]
    public void AMenusRootAndHeightAreThePickedStylesOrTheOneThatAnswersToIt()
    {
        var run = new MenuRun(Games, new TestModel { Ticks = 5 }, TwoRoots, MenuStyles.TheGames.Offered[0]);
        Assert.Equal(["a", "inA"], Drawn());
        Assert.Equal((310, 230), (run.Pieces[0].Box.Left, run.Pieces[0].Box.Top));

        // The menu hasn't got Smaller, and is as near to it one way as the other.
        run.Restyle(MenuStyles.TheGames.Offered[1]);
        Assert.Equal(["a", "inA"], Drawn());
        Assert.Equal(("Smaller", "Original", 240), (run.Picked.Name, run.Style.Name, run.Height));

        run.Restyle(MenuStyles.TheGames.Offered[2]);
        Assert.Equal(["b"], Drawn());
        Assert.Equal((600, 780, 580), (run.Height, run.Pieces[0].Box.Left, run.Pieces[0].Box.Top));

        IEnumerable<string> Drawn()
        {
            Assert.True(run.Update());
            Assert.False(run.Update());
            return run.Pieces.Select(p => p.Element);
        }
    }

    /// <summary>A change of style while a menu is up neither fades it in again nor starts its pulse again.</summary>
    [Fact]
    public void AMenuGoesOnFromWhereItWasInAnotherStyle()
    {
        var model = new TestModel { Line = "a" };
        var run = new MenuRun(Games, model, TwoRoots with { FadeIn = 10 }, Original);
        model.Ticks = 4;
        run.Update();
        run.Restyle(MenuStyles.TheGames.Offered[2]);
        Assert.True(run.Update());
        Assert.Equal(0.4f, run.Opacity, 3);
    }

    /// <summary>The editor shows a menu that the game would refuse: all that's on the screen, where there's no root to go by.</summary>
    [Fact]
    public void AMenuWithNoRootToGoByShowsAllOfIt()
    {
        foreach (var styles in new Dictionary<RecordId, MenuInStyle>?[] { null, new() { [Original.Id] = new(240, "gone") }, new() { [Original.Id] = new(240, "inA") }, new() { [Id("m:menustyle/gone")] = new(240, "a") }, new() { [Original.Id] = null! } })
        {
            var run = new MenuRun(Games, new TestModel(), TwoRoots with { Styles = styles }, Original);
            run.Update();
            Assert.Equal(["a", "inA", "b"], run.Pieces.Select(p => p.Element));
        }
    }

    // ---- Looks ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void AStylesLooksTakeTheOthersPlacesWhicheverOfTheMenusStylesIsShown()
    {
        var (line, slow) = (Look, Slow);
        var menu = Menu(("a", new(Text: "{line}", Look: line)), ("b", new(Text: "{line}", Look: slow)));
        var model = new TestModel { Line = "a" };
        // One look for another, one that gives way to it in its turn, and one for a look that no menu here has.
        Assert.Equal([line, slow], Drawn(Style("m:menustyle/x", 240)));
        Assert.Equal([slow, slow], Drawn(Style("m:menustyle/x", 240, null, (line, slow))));
        Assert.Equal([slow, slow], Drawn(Style("m:menustyle/x", 9999, null, (line, Id("m:menulook/mid")), (Id("m:menulook/mid"), slow))));
        // What isn't there, or goes round in a ring, replaces nothing.
        Assert.Equal([line, slow], Drawn(Style("m:menustyle/x", 240, null, (line, Id("m:menulook/gone")))));
        Assert.Equal([line, slow], Drawn(Style("m:menustyle/x", 240, null, (line, slow), (slow, line))));

        IEnumerable<RecordId> Drawn(MenuStyleRecord picked)
        {
            var run = new MenuRun(world.Set, model, menu, picked);
            run.Update();
            return run.Pieces.Select(p => p.Look!.Id);
        }
    }

    // ---- In the editor ----------------------------------------------------------------------------------------------------

    /// <summary>What a menu can be seen in: its own styles, and a palette that changes a look of its, but not one that changes another's.</summary>
    [Fact]
    public void AMenuIsSeenInItsOwnStylesAndInThoseThatChangeItsLooks()
    {
        var set = Load("""
            [{ "id": "moda:menulook/night", "box": { "fill": [0, 0, 40, 255] } }, { "id": "moda:menulook/ours", "color": [1, 2, 3, 255] }, { "id": "moda:menulook/theirs", "color": [1, 2, 3, 255] },
             { "id": "moda:menustyle/night", "name": "Night", "lines": 360, "looks": { "aidyn:menulook/box": "moda:menulook/night" } },
             { "id": "moda:menustyle/other", "name": "Other", "lines": 480, "looks": { "moda:menulook/ours": "moda:menulook/theirs" } },
             { "id": "moda:menu/two", "kind": "Conversation", "resolution": "Native", "styles": { "moda:menustyle/night": { "height": 720, "root": "a" }, "aidyn:menustyle/smallest": { "height": 480, "root": "b" } },
               "elements": { "a": { "look": "aidyn:menulook/box" }, "b": { "text": "x", "look": "moda:menulook/ours" } } }]
            """);
        var (first, two) = (set.Get<MenuRecord>(RecordId.Named(RecordTypes.Menu, "conversation")), set.Get<MenuRecord>(Id("moda:menu/two")));
        Assert.Equal(["Original", "Smaller", "Smallest", "Night"], MenuStyles.ToSee(set, first).Select(s => s.Name));
        Assert.Equal(["Smallest", "Night", "Other"], MenuStyles.ToSee(set, two).Select(s => s.Name));
        Assert.Equal(["Original"], MenuStyles.ToSee(set, first with { Styles = null, Elements = new Dictionary<string, MenuElement>() }).Select(s => s.Name));

        // A look is seen in the style that has it in place of another, or whose root has it in.
        Assert.Equal("Night", MenuStyles.SeenIn(set, first, Id("moda:menulook/night"))!.Name);
        Assert.Equal("Smallest", MenuStyles.SeenIn(set, two, Id("moda:menulook/ours"))!.Name);
        Assert.Equal("Other", MenuStyles.SeenIn(set, two, Id("moda:menulook/theirs"))!.Name);
        Assert.Null(MenuStyles.SeenIn(set, first, Id("moda:menulook/ours")));

        string Says(MenuRecord menu, string style) => MenuStyles.WordsOn(set, menu, set.Get<MenuStyleRecord>(Id(style)));
        Assert.Equal("Here the menu is 480 lines tall and shows box.", Says(first, "aidyn:menustyle/smallest"));
        Assert.Equal("Here the menu is 720 units tall and shows a. Its looks: moda:menulook/night for box.", Says(two, "moda:menustyle/night"));
        Assert.Equal("The menu hasn't got this style, so it's as it is in Smaller, which has as many lines. Its looks: moda:menulook/night for box.", Says(first, "moda:menustyle/night"));
        Assert.Equal("The menu hasn't got this style, so it's as it is in Night, whose lines are the nearest.", Says(two, "aidyn:menustyle/original"));
    }
}
