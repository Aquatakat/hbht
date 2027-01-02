using HBHT.Core;
using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>The System tab's menus (<see cref="SystemMenus"/>), each about where 1.0 has it, or where the user laid out the port's pages, by arithmetic of the test's own, in each place that they're up in.</summary>
public sealed class SystemMenusTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private PluginSet Set => fixture.Data.Set;

    private static readonly (int Width, int Height)[] Screens = [(320, 240), (427, 240), (640, 360), (853, 480)];

    private static MenuRun Show(PluginSet plugins, IMenuModel model, int width = 320, int height = 240)
    {
        var run = new MenuRun(plugins, model, style: MenuStyles.For(plugins).Offered.First(s => s.Lines == height));
        run.Resize(width, height);
        run.Update();
        return run;
    }

    private SystemMenu MenuFor(SystemPlace place, PluginSet? set = null, IReadOnlyList<SaveSlot>? saves = null, Settings? settings = null)
    {
        set ??= Set;
        var (its, party) = (settings ?? new Settings(), GameState.NewGame(set).Party);
        return place switch
        {
            SystemPlace.Trek => SystemMenu.ForTrek(set, its, party, "", _ => saves ?? []),
            SystemPlace.Battle => SystemMenu.ForCombat(set, its, party, "", canFlee: true, _ => saves ?? []),
            SystemPlace.Title => SystemMenu.ForTitle(set, its, party, "", _ => saves ?? []),
            _ => SystemMenu.ForShortPause(set, its, party, "", ShortPause.Rows(ShortPauseOver.Cinematic), _ => saves ?? []),
        };
    }

    private static void Open(SystemMenu menu, SystemItem item)
    {
        menu.Point(menu.Items.Rows.ToList().IndexOf(item));
        menu.Accept();
        for (var i = 0; i < 20; i++)
            menu.Step();
    }

    /// <summary>What's drawn of an element, by its corner in the original's frame.</summary>
    private static (int X, int Y, string Text)[] TextsOf(MenuRun run, int width, int height, params string[] elements)
    {
        var (x, y) = ((width - 320) / 2, (height - 240) / 2);
        return [.. Enumerable.Range(0, run.Pieces.Count).Where(i => elements.Contains(run.Pieces[i].Element) && run.Pieces[i].Text is not null)
            .Select(i => ((int)MathF.Round(run.DrawnOf(i).Inside.Left) - x, (int)MathF.Round(run.DrawnOf(i).Inside.Top) - y, Said(run.Pieces[i].Text!)))];
    }

    /// <summary>A text by its letters' places in the font.</summary>
    private static string Said(TextRun run) => string.Join(' ', run.Glyphs.Select(g => $"{g.SourceX},{g.SourceY}"));

    private string Said(string text) => Said(TextLayout.Main(Set).Print(text, 0, 0, new ScreenRect(0, 0, 999, 999), default));

    /// <summary>The list is in the middle of the frame under its title, its rows 16 apart, on the paper and in a box alike, with the release under them on the title.</summary>
    [Fact]
    public void TheListIsInTheMiddle()
    {
        var font = TextLayout.Main(Set);
        foreach (var place in Enum.GetValues<SystemPlace>())
            foreach (var hasUpdate in place == SystemPlace.Title ? [false, true] : new[] { false })
                foreach (var (width, height) in Screens)
                {
                    var menu = MenuFor(place);
                    var isBoxed = place is SystemPlace.Title or SystemPlace.ShortPause;
                    if (place == SystemPlace.Title)
                    {
                        (menu.Version, menu.NewerRelease) = ("HBHT beta 4", () => hasUpdate ? "beta 5" : null);
                        menu.OfferMods();
                    }
                    menu.Step();
                    var run = Show(Set, new SystemModel(menu), width, height);
                    var (rows, count) = (menu.Items.Rows, menu.Items.Rows.Count);
                    Assert.Equal(hasUpdate, rows.Contains(SystemItem.Update));
                    var texts = TextsOf(run, width, height, "item");
                    Assert.Equal(rows.Select(item => Said(menu.Label(item))), texts.Select(t => t.Text));
                    Assert.All(rows.Zip(texts), t => Assert.InRange(t.Second.X - (160 - font.Width(menu.Label(t.First)) / 2), -1, 1));
                    Assert.Equal(Enumerable.Range(0, count).Select(i => texts[0].Y + 16 * i), texts.Select(t => t.Y));
                    var version = TextsOf(run, width, height, "version");
                    Assert.Equal(place == SystemPlace.Title ? 1 : 0, version.Length);
                    // As far from the top of the title to the middle as from there to the foot of the last of them.
                    var title = run.DrawnOf(Enumerable.Range(0, run.Pieces.Count).Single(i => run.Pieces[i].Element == "title")).Box.Top - (height - 240) / 2;
                    Assert.InRange((title + (version is [var last] ? last.Y + 11 : texts[^1].Y + 14)) / 2, 118, 122);
                    Assert.True(version is not [var under] || under.Y >= texts[^1].Y + 16);
                    Assert.Equal(isBoxed ? [] : [MenuImages.SystemTab], run.Pieces.Where(p => p.Element == "paper").Select(p => p.Image!.Value));
                    Assert.Equal(isBoxed ? 1 : 0, run.Pieces.Count(p => p.Element == "list" && p.Look?.Box is not null));
                    // Every row can be pointed at, and to the pixel above its letters.
                    for (var i = 0; i < count; i++)
                        Assert.Equal(i, run.RowAt((width - 320) / 2 + 160, (height - 240) / 2 + texts[i].Y - 2)?.Row);
                }
    }

    /// <summary>On the paper the options' title stays where it is from page to page, and all of each page is clear of the roller, which covers as far as 66. In a box each is in the middle.</summary>
    [Fact]
    public void EveryPageOfTheOptionsIsInItsPlace()
    {
        foreach (var place in Enum.GetValues<SystemPlace>())
        {
            var menu = MenuFor(place);
            Open(menu, SystemItem.Options);
            var tops = new HashSet<float>();
            foreach (var page in Enum.GetValues<OptionsPage>())
            {
                menu.Options!.Show(page, "");
                var run = Show(Set, new OptionsModel(menu.Options, place));
                var title = run.DrawnOf(Enumerable.Range(0, run.Pieces.Count).Single(i => run.Pieces[i].Element == "title")).Box;
                var texts = Enumerable.Range(0, run.Pieces.Count).Where(i => run.Pieces[i].Element.EndsWith("_label") && run.IsInSight(i)).Select(i => run.DrawnOf(i).Inside).ToList();
                if (place is SystemPlace.Trek or SystemPlace.Battle)
                {
                    tops.Add(title.Top);
                    Assert.All(texts, t => Assert.InRange(t.Left, 67, 320));
                    continue;
                }
                var box = run.DrawnOf(Enumerable.Range(0, run.Pieces.Count).Single(i => run.Pieces[i].Element == "menu")).Box;
                Assert.InRange(box.Left + box.Right, 319, 321);
                Assert.InRange(box.Top + box.Bottom, 239, 241);
                Assert.All(texts, t => Assert.True(t.Left >= box.Left && t.Top >= box.Top));
            }
            Assert.True(tops.Count <= 1);
        }
    }

    /// <summary>Whatever an option can be set to fits beside its name, short of the arrows.</summary>
    [Fact]
    public void WhatAnOptionIsSetToFits()
    {
        var (main, slim) = (TextLayout.Main(Set), TextLayout.Of(Set, Set.Singleton<GameRecord>().SlimFont));
        var options = new OptionsMenu(new Settings(), inGame: true);
        foreach (var page in new[] { OptionsPage.Video, OptionsPage.Enhancements })
        {
            options.Show(page, "");
            Assert.All(options.Rows.Rows, r => Assert.InRange(main.Width(r.Label), 0, 126));
            Assert.All(options.Rows.Rows.SelectMany(r => r.Values), v => Assert.InRange(slim.Width(v), 0, 98));
        }
        options.Show(OptionsPage.Controls, "");
        foreach (var _ in new[] { 1, 2 })
        {
            Assert.All(options.Rows.Rows, r => Assert.InRange(main.Width(r.Label), 0, 111));
            Assert.All(options.Rows.Rows, r => Assert.InRange(slim.Width(r.ValueName ?? ""), 0, 118));
            options.Point(0);
            options.Change(1);
        }
    }

    /// <summary>The controls page: a heading, and what sets the last few off, have a line of their own, nine lines are in sight, and the cursor's is the fifth but near the ends.</summary>
    [Theory]
    [InlineData(SystemPlace.Trek)]
    [InlineData(SystemPlace.Title)]
    public void TheControlsScrollByTheirLines(SystemPlace place)
    {
        var menu = MenuFor(place);
        Open(menu, SystemItem.Options);
        var options = menu.Options!;
        options.Show(OptionsPage.Controls, "");
        var dx = place == SystemPlace.Trek ? 28 : 0;
        var rows = options.Rows.Rows;
        List<int> lines = [];
        for (var i = 1; i < rows.Count; i++)
            lines.AddRange(rows[i].Heading is not null || rows[i].GapBefore ? [-1, i] : [i]);
        for (var cursor = 0; cursor < rows.Count; cursor++)
        {
            options.Point(cursor);
            var run = Show(Set, new OptionsModel(options, place));
            var first = Math.Clamp(lines.IndexOf(cursor) - (rows[cursor].Heading is null ? 4 : 5), 0, lines.Count - 9);
            var expected = lines.Skip(first).Take(9).Select((row, i) => (Row: row, Y: 80 + 12 * i)).Where(l => l.Row >= 0).Select(l => (44 + dx, l.Y, Said(rows[l.Row].Label)));
            Assert.Equal(expected, TextsOf(run, 320, 240, "control_label").Where(t => t.Y is >= 80 and < 188));
            // The device stays where it is.
            Assert.Equal([(44 + dx, 62, Said("Device"))], TextsOf(run, 320, 240, "device_label"));
        }
    }

    /// <summary>The Enhancements page has nine lines in sight, and what sets its first off from the rest is one, so that no row is ever cut in two.</summary>
    [Fact]
    public void TheEnhancementsScrollByTheirLines()
    {
        var menu = MenuFor(SystemPlace.Trek);
        Open(menu, SystemItem.Options);
        var options = menu.Options!;
        options.Show(OptionsPage.Enhancements, "");
        var rows = options.Rows.Rows;
        int[] lines = [0, -1, .. Enumerable.Range(1, rows.Count - 1)];
        var run = Show(Set, new OptionsModel(options));
        // Down and up again, as where it was mustn't tell.
        foreach (var cursor in Enumerable.Range(0, rows.Count).Concat(Enumerable.Range(0, rows.Count).Reverse()))
        {
            options.Point(cursor);
            run.Update();
            var first = Math.Clamp(Array.IndexOf(lines, cursor) - 4, 0, lines.Length - 9);
            Assert.Equal(lines.Skip(first).Take(9).Select((row, i) => (Row: row, Y: 66 + 16 * i)).Where(l => l.Row >= 0).Select(l => (72, l.Y, Said(rows[l.Row].Label))),
                TextsOf(run, 320, 240, "setting_label").Where(t => t.Y is >= 66 and < 210));
        }
    }

    /// <summary>A volume's rope is as long as it's loud, by whole pixels, and pressed anywhere along it, that's what the game is asked for.</summary>
    [Fact]
    public void AVolumesRopeIsAsLongAsItsLoud()
    {
        for (var volume = 0; volume <= Settings.MaxVolume; volume++)
        {
            var menu = MenuFor(SystemPlace.Trek, settings: new Settings { SoundVolume = volume });
            Open(menu, SystemItem.Options);
            menu.Options!.Show(OptionsPage.Audio, "");
            var run = Show(Set, new OptionsModel(menu.Options));
            // Of nothing there's no rope to draw.
            var rope = run.Pieces.SingleOrDefault(p => p.Element == "volume_rope" && p.Row == 0);
            Assert.Equal(152 * volume / Settings.MaxVolume, rope?.ClipInside is { } clip ? Math.Max(0, clip.Right - 112) : 0);
        }
        var audio = MenuFor(SystemPlace.Trek);
        Open(audio, SystemItem.Options);
        audio.Options!.Show(OptionsPage.Audio, "");
        var its = Show(Set, new OptionsModel(audio.Options));
        Assert.Equal((MenuModels.SetVolume, 0, true), its.PressAt(188, 86) is { } press ? (press.Command, press.Row, press.Number is > 490 and < 510) : default);
        // A little beside its ends it's nothing or as loud as it goes, and further off there's no row.
        Assert.Equal([null, 0, 0, MenuCommandInfo.Whole, MenuCommandInfo.Whole, null], new[] { 99, 101, 111, 265, 275, 277 }.Select(x => its.PressAt(x, 86)?.Number));
        // Its name only puts the cursor there.
        Assert.Equal((MenuModels.Choose, 1), its.PressAt(128, 101) is { } label ? (label.Command, label.Row) : default);
    }

    /// <summary>On the paper a page takes 5 ticks to come and to go, and in a box 13, evenly.</summary>
    [Theory]
    [InlineData(SystemPlace.Battle, 5)]
    [InlineData(SystemPlace.ShortPause, 13)]
    public void APageComesAndGoesAsFastAsItsPlaceHasIt(SystemPlace place, int ticks)
    {
        var menu = MenuFor(place);
        menu.Point(menu.Items.Rows.ToList().IndexOf(SystemItem.Options));
        menu.Accept();
        var run = Show(Set, new OptionsModel(menu.Options, place));
        for (var i = 0; i < 16; i++)
        {
            Assert.Equal(255f * Math.Min(i, ticks) / ticks, Alpha(), 0.51f);
            menu.Step();
            run.Update();
        }
        menu.Back();
        run.Update();
        for (var i = 0; i < 16; i++)
        {
            Assert.Equal(255f - 255f * Math.Min(i, ticks) / ticks, Alpha(), 0.51f);
            menu.Step();
            run.Update();
        }

        int Alpha()
        {
            for (var i = 0; i < run.Pieces.Count; i++)
            {
                if (run.Pieces[i].Element == "title")
                    return (int)MathF.Round(run.DrawnOf(i).Opacity * run.Opacity * 255);
            }
            return -1;
        }
    }

    private static SaveSlot Slot(int at, string? label = null, uint time = 0) => new($"save {at}", new SaveGame { Label = label, PlayTime = time, Party = new SaveParty { Members = [] } }, new DateTime(2026, 1, 1).AddMinutes(-at));

    /// <summary>One save is shown, with the arrows for where there are more, and its model has every one of them, by which a menu can show them all.</summary>
    [Fact]
    public void ASaveIsShownAndTheRestAreKnown()
    {
        List<SaveSlot> slots = [Slot(0, "First", 3905657), Slot(1, "Second"), Slot(2, "A name that goes on for much too long for its place")];
        var menu = MenuFor(SystemPlace.Trek, saves: slots);
        Open(menu, SystemItem.SaveGame);
        var saves = menu.Saves!;
        var model = new SavesModel(saves);
        var run = Show(Set, model);
        Assert.Equal(4, model.Rows(MenuModels.Saves));
        Assert.Equal([null, "First", "Second", slots[2].Save.Label], Enumerable.Range(0, 4).Select(i => (bool)model.Value(MenuModels.Saves, i, MenuModels.SaveThere)! ? model.Value(MenuModels.Saves, i, MenuModels.SaveName) : null));
        Assert.Equal(["Hours: 18:04:54"], [model.Value(MenuModels.Saves, 1, MenuModels.SaveHours)]);
        Assert.Equal([MenuImages.SliderRight], Arrows());
        Assert.Equal([Said("Create New Save")], Texts("name").Select(t => t.Text));

        saves.Shift(1);
        for (var i = 0; i <= 30; i++)
        {
            run.Update();
            // It slides on 1.0's curve in half its ticks, and what's shown is what the core has at once.
            var page = Enumerable.Range(0, run.Pieces.Count).Last(p => run.Pieces[p].Element == "name");
            Assert.Equal(183 + 219 * (1 - MenuTween.EaseOut(i, 30)), run.DrawnOf(page).Inside.Left, 1f);
            menu.Step();
        }
        run = Show(Set, model);
        Assert.Equal([MenuImages.SliderRight, MenuImages.SliderLeft], Arrows());
        Assert.Equal((183, 111, Said("First")), Assert.Single(Texts("name")));
        Assert.Equal((183, 122, Said("Hours: 18:04:54")), Assert.Single(Texts("hours")));
        Assert.Equal(MenuModels.SavePrevious, run.PressAt(190, 105)?.Command);
        Assert.Equal(MenuModels.SaveNext, run.PressAt(230, 105)?.Command);
        Assert.Equal([Said("Save"), Said("Delete"), Said("Exit")], Texts("action").Select(t => t.Text));

        saves.Shift(2);
        run = Show(Set, model);
        Assert.Equal([MenuImages.SliderLeft], Arrows());
        // One that's too long for its room is in the slim font and cut short, and stays in the box.
        var name = Enumerable.Range(0, run.Pieces.Count).Single(i => run.Pieces[i].Element == "name");
        Assert.Equal(Set.TrySingleton<GameRecord>()!.SlimFont, run.Pieces[name].Font);
        Assert.InRange(run.DrawnOf(name).Inside.Right, 183, 286);
        saves.Point(1);
        Assert.Equal([1], Chosen());
        saves.Accept();
        // The cursor is the question's for as long as it's up.
        Assert.Empty(Chosen());
        saves.Choice!.Choices.Point(1);
        saves.Accept();

        // One that's saved over is the newest from then on, and what's shown goes there with it without a slide.
        saves.Point(0);
        saves.Accept();
        saves.Accept();
        Assert.Equal((SaveRequest.Save, 3), (saves.Request, saves.Slot));
        slots.Reverse();
        saves.Saved();
        run.Update();
        Assert.Equal(1, saves.Slot);
        Assert.Equal(183, Assert.Single(Texts("name")).X);

        int[] Chosen()
        {
            run.Update();
            return [.. run.Pieces.Where(p => p.Element == "action" && p.IsChosen).Select(p => p.Row)];
        }

        IEnumerable<RecordId> Arrows() => run.Pieces.Where(p => p.Element is "before" or "after").Select(p => p.Image!.Value);
        (int X, int Y, string Text)[] Texts(string of) => TextsOf(run, 320, 240, of);
    }

    /// <summary>A save's picture is a file of the player's, and another one once the game is saved over it.</summary>
    [Fact]
    public void ASavesPictureIsItsFile()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_temp.Root, "saves")).FullName;
        var path = Path.Combine(folder, "one.json");
        File.WriteAllBytes(SaveSlot.ScreenshotPath(path), [1, 2, 3]);
        var save = new SaveGame { Party = new SaveParty { Members = [] } };
        SavesModel Model(DateTime written)
        {
            var menu = MenuFor(SystemPlace.Trek, saves: [new SaveSlot(path, save, written)]);
            Open(menu, SystemItem.LoadGame);
            return new SavesModel(menu.Saves);
        }
        var (first, second) = (Model(new DateTime(2026, 1, 1)), Model(new DateTime(2026, 1, 2)));
        var id = (RecordId)first.Value("save.picture")!;
        Assert.Equal((RecordId.EngineNamespace, SaveSlot.ScreenshotPath(path)), (id.Namespace, first.FileOf(id)));
        Assert.NotEqual(id, second.Value("save.picture"));
        var piece = Show(Set, first).Pieces.Single(p => p.Element == "picture");
        Assert.Equal((id, new ScreenRect(73, 52, 177, 130)), (piece.Image, piece.Inside));
    }

    /// <summary>The keys are 15 square, thirteen in a row, and the name is centred without the line where its next letter goes.</summary>
    [Fact]
    public void TheKeysAreWhere10HasThem()
    {
        var font = TextLayout.Main(Set);
        foreach (var name in new[] { "Alaron", "Al B", "Wwwwwwwwww", "M" })
        {
            var entry = new NameEntry(name, fades: false);
            var run = Show(Set, new NamingModel(entry));
            for (var key = 0; key < NameEntry.Keys.Length; key++)
                Assert.Equal((MenuModels.NameKeys, key), run.RowAt(60 + 15 * (key % 13) + 7, 110 + 15 * (key / 13) + 7) is { } row ? (row.List, row.Row) : default);
            var left = TextsOf(run, 320, 240, "letter")[0].X;
            Assert.InRange(left - (160 - font.Width(name) / 2), -1, 1);
            var isFull = name.Length == NameEntry.MaxLength;
            Assert.Equal(isFull ? 0 : 1, run.Pieces.Count(p => p.Element == "next"));
            if (!isFull)
                Assert.Equal(new ScreenRect(left + font.Width(name) + 1, 94, left + font.Width(name) + 7, 95), run.Pieces.Single(p => p.Element == "next").Box);
        }
    }

    /// <summary>How many keys are in a row is the game record's, which up and down go by, and a menu is told where each is.</summary>
    [Fact]
    public void AModsKeysAreInRowsOfItsOwn()
    {
        var set = fixture.Data.With(_temp, ("mymod", """[{ "patch": "aidyn:game/0", "nameColumns": 10 }]"""));
        var menu = MenuFor(SystemPlace.Title, set);
        Open(menu, SystemItem.NewGame);
        var entry = menu.Rename!;
        entry.Point(3);
        entry.Move(0, 1);
        Assert.Equal(13, entry.Key);
        var model = new NamingModel(entry, SystemPlace.Title);
        Assert.Equal((1, 3), (model.Value(MenuModels.NameKeys, 13, MenuModels.KeyRow), model.Value(MenuModels.NameKeys, 13, MenuModels.KeyColumn)));
    }

    /// <summary>What a mod's options leave out, the game can tell, and has a menu of its own that has it.</summary>
    [Theory]
    [InlineData("\"visible\": { \"bind\": \"row.setting\", \"is\": [\"Audio\", \"Video\"] }")]
    [InlineData("\"height\": { \"bind\": \"row.gap\", \"stops\": [[0, 0], [1, 0]] }")]
    public void WhatAModsMenuLeavesOutIsKnown(string hides)
    {
        var set = fixture.Data.With(_temp, ("mymod", $$"""
            [{ "patch": "aidyn:menu/options", "elements": { "links": { "gap": 4 }, "link": { {{hides}} } } }]
            """));
        var menu = MenuFor(SystemPlace.Trek, set);
        Open(menu, SystemItem.Options);
        var model = new OptionsModel(menu.Options);
        var run = Show(set, model);
        var controls = menu.Options!.Rows.Rows.ToList().FindIndex(r => r.Setting == OptionSetting.Controls);
        Assert.False(run.Has(MenuModels.Options, controls));
        var own = new MenuRun(set, model, set.MenuInBase(SystemMenus.Options));
        own.Update();
        for (var i = 0; i < menu.Options.Rows.Rows.Count; i++)
            Assert.True(own.Has(MenuModels.Options, i));
    }

    /// <summary>Whichever row the cursor is on, on every page and in every place, the game's own menus have it, so that they're never in place of themselves.</summary>
    [Fact]
    public void TheGamesOwnHaveEveryRow()
    {
        foreach (var place in Enum.GetValues<SystemPlace>())
        {
            var menu = MenuFor(place);
            menu.Step();
            var list = Show(Set, new SystemModel(menu));
            Assert.All(Enumerable.Range(0, menu.Items.Rows.Count), i => Assert.True(list.Has(MenuModels.Items, i)));
            Open(menu, SystemItem.Options);
            foreach (var page in Enum.GetValues<OptionsPage>())
            {
                menu.Options!.Show(page, "");
                foreach (var device in Enumerable.Range(0, page == OptionsPage.Controls ? 2 : 1))
                {
                    menu.Options.Point(0);
                    if (device > 0)
                        menu.Options.Change(1);
                    var run = Show(Set, new OptionsModel(menu.Options, place));
                    Assert.All(Enumerable.Range(0, menu.Options.Rows.Rows.Count), i => Assert.True(run.Has(MenuModels.Options, i), $"{place} {page} {i}"));
                }
            }
        }
    }

    /// <summary>The title's logo comes by 20 of 255 a tick, and the short pause's world darkens as the pause menu's does.</summary>
    [Fact]
    public void TheShortPauseDarkensTheWorld()
    {
        var menu = MenuFor(SystemPlace.ShortPause);
        var pause = new ShortPause(ShortPauseOver.Cinematic, _ => menu, GameState.NewGame(Set).Sounds.Menu, _ => { });
        var run = Show(Set, new ShortPauseModel(pause));
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(1 - pause.Tint / 255f, run.DrawnOf(0).Opacity, 0.003f);
            pause.Step(_ => false);
            run.Update();
        }
        Assert.Equal(WorldTint.Dark, pause.Tint);
        Assert.Equal(["darkness", "menu"], run.Pieces.Select(p => p.Element));
    }
}
