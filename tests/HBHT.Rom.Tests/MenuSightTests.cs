using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The game's own menus changed by hand (docs/systems/editor.md#editing-a-menu-by-sight), over NA 1.0's import, and what a new one can begin with.</summary>
public sealed class MenuSightTests(Na10Import fixture)
{
    private ModSession Session() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("sight", "Sight", "1.0.0", ["aidyn"]));

    /// <summary>
    /// Every element of the game's that's there in some situation, at each style's height: moved, it writes its x and y and nothing else; sized, its width and height, and its x and y where the point it's placed by asks it; and back again there's
    /// nothing left of it.
    /// </summary>
    [Fact]
    public void AnElementOfTheGamesIsDraggedThereAndBack()
    {
        var session = Session();
        var done = 0;
        foreach (var id in session.Plugins.TrySingleton<GameRecord>()!.Menus!.Values)
        {
            var menu = session.Plugins.Get<MenuRecord>(id);
            // Styles that show the same of it differ only in how much room there is.
            foreach (var style in MenuStyles.ToSee(session.Plugins, menu).DistinctBy(s => menu.Styles![s.Id].Root))
            {
                foreach (var name in menu.Elements.Keys)
                {
                    MenuSight Sight(MenuSituation with) =>
                        new(session.Plugins, session.Plugins.Get<MenuRecord>(id), menu, style, with.Make(session.Plugins), (menu.Styles![style.Id].Height * 16 / 9, menu.Styles[style.Id].Height));
                    if (MenuSituations.Of(menu.Kind).FirstOrDefault(s => Sight(s).PlaceOf(name) is not null) is not { } with)
                        continue;
                    void Do(Func<MenuSight, MenuTouch> gesture)
                    {
                        var sight = Sight(with);
                        var touch = gesture(sight);
                        if (touch.IsChange(sight.Menu))
                            new RecordForm(session, id).Change(touch.What, json => touch.Write(json, sight.Menu));
                    }
                    IReadOnlyList<string> Changed() => [.. session.ChangeTo(id)?.Fields.Select(f => f.Path[$"elements.{name}.".Length..].Split('.', '[')[0]).Distinct() ?? []];

                    var was = Sight(with).PlaceOf(name)!.Box;
                    Do(s => s.Move(name, -1, 5, -3));
                    Assert.Subset(new HashSet<string> { "x", "y" }, Changed().ToHashSet());
                    var hold = Sight(with).HoldOf(name);
                    var now = Sight(with).PlaceOf(name)!.Box;
                    Assert.Equal((was.Left + (hold.Across is null ? 5 : 0), was.Top - (hold.Down is null ? 3 : 0)), (now.Left, now.Top));
                    Do(s => s.Move(name, -1, -5, 3));
                    Assert.True(session.ChangeTo(id) is null, $"{id} {style.Id} {name}: moved back, {string.Join(", ", Changed())} is still changed");

                    // What's no size at all is only made to be measured by, and once it has one it isn't dragged to nothing.
                    if (was.Left == was.Right || was.Top == was.Bottom)
                        continue;
                    // What has no room of its own, as a holder of what's at a place of the map's, gets no smaller.
                    if (menu.Elements[name].Width?.Given == MenuSize.Pixels(0))
                        continue;
                    // Smaller first for all of what it's in, which gets no larger.
                    var (across, down) = (IsAll(menu.Elements[name].Width) ? 4 : -4, IsAll(menu.Elements[name].Height) ? -6 : 6);
                    Do(s => s.Size(name, -1, MenuSide.Left | MenuSide.Bottom, across, down));
                    Assert.Subset(new HashSet<string> { "x", "y", "width", "height" }, Changed().ToHashSet());
                    Do(s => s.Size(name, -1, MenuSide.Left | MenuSide.Bottom, -across, -down));
                    Assert.True(session.ChangeTo(id) is null, $"{id} {style.Id} {name}: sized back, {string.Join(", ", Changed())} is still changed");
                    Assert.Empty(session.Check.Report.All);
                    done++;
                }
            }
        }
        // All but the few that nothing made up shows.
        Assert.True(done > 90, $"{done}");
        Assert.Empty(session.Mod!.FilesOf(session.Plugins.TrySingleton<GameRecord>()!.Menus![MenuKind.Conversation]));
    }

    /// <summary>Whether it's, or comes to be, as large as what it's in, as a volume's bar is where it's full and a battle's.</summary>
    private static bool IsAll(MenuValue<MenuSize>? size) => size is { } its && (its.Stops?.Select(s => (MenuSize?)s.Value) ?? [its.Given]).Any(s => s is { Kind: MenuSizeKind.Share, Value: 100 });

    [Fact]
    public void WhatANewMenuBeginsWithIsSoundAndShowsAllThereIsToShow()
    {
        var session = Session();
        Assert.Equal(MenuModels.All.Select(m => m.Kind), MenuBeginnings.All.Select(b => b.Kind).Distinct());
        foreach (var beginning in MenuBeginnings.All)
        {
            var id = RecordId.Parse($"sight:menu/{beginning.Key}");
            session.Create(id, name: beginning.Label, menu: beginning);
            Assert.Empty(session.CheckRest().Report.All);
            var menu = session.Plugins.Get<MenuRecord>(id);
            // The Party tab's lists are open one at a time.
            var isOneAtATime = MenuModels.Of(beginning.Kind).Values.Any(v => v.Name == MenuModels.ShownList);
            HashSet<string> open = [];
            foreach (var situation in MenuSituations.Of(beginning.Kind))
            {
                var model = situation.MakeOf(session.Plugins, menu);
                // The System tab's list isn't there while a page of its is up.
                if (beginning.Kind == MenuKind.System && model.Value(MenuModels.Page) is not nameof(SystemPage.List))
                    continue;
                var run = new MenuRun(session.Plugins, model, menu, keepsPlaces: true);
                run.Update();
                Assert.NotEmpty(run.Pieces);
                if (beginning.Kind == MenuKind.TrekHud)
                    continue;
                Assert.All(run.Pieces, p => Assert.True(p.Box.Left >= 0 && p.Box.Right <= 320 && p.Box.Top >= 0 && p.Box.Bottom <= 240 || p.Row >= 0, $"{beginning.Key}, {situation.Key}: {p.Element} is at {p.Box}"));
                if (beginning.Kind is MenuKind.Conversation or MenuKind.Popup)
                    Assert.Equal(beginning.Kind == MenuKind.Popup || model.Value(MenuModels.Speaking) is true, run.Pieces.Any(p => p.Element is "line" or "words" && p.Text is not null));
                // Every row there is, or in a list that scrolls as many as there's room for.
                foreach (var list in MenuModels.For(menu).Lists.Where(l => l.HasCursor && (beginning.Kind != MenuKind.Custom || MenuModels.Of(MenuKind.Custom).List(l.Name) is null)))
                {
                    var isThere = run.Rows.Any(r => r.List == list.Name);
                    if (isThere)
                        open.Add(list.Name);
                    Assert.True((model.Rows(list.Name) > 0) == isThere || isOneAtATime && !isThere, $"{beginning.Key}, {situation.Key}: {list.Name}");
                }
                // Every command there is can be clicked for, or there's nothing that says it takes any.
                var asked = menu.Elements.Values.Select(e => e.Press).OfType<string>().ToList();
                Assert.True(asked.Count == 0 || MenuModels.For(menu).Commands.All(c => asked.Contains(c.Name)), beginning.Key);
            }
            Assert.All(isOneAtATime ? MenuModels.Of(beginning.Kind).Lists.Where(l => l.HasCursor) : [], l => Assert.Contains(l.Name, open));
        }
    }

    /// <summary>In the preview of a menu that has the game's own screens, each that's a record has its own menu there, and what's in it is picked by where it's seen.</summary>
    [Fact]
    public void TheMenusOnAMenusScreensAreMadeUpToo()
    {
        var plugins = Session().Plugins;
        Assert.Equal(["system-trek", "party-inventory", "world-found"], On(MenuKind.Pause, "party"));
        Assert.Equal(["system-trek", "party-inventory", "world-found", "journal-some-entries"], On(MenuKind.Pause, "journal"));
        Assert.Equal(["system-battle", "party-buying"], On(MenuKind.Pause, "shop"));
        Assert.Equal(["system-battle", "party-paused-battle"], On(MenuKind.Pause, "battle"));
        Assert.Equal(["system-title"], On(MenuKind.Title, "menu"));
        Assert.Equal(["system-short-pause"], On(MenuKind.ShortPause, "up"));

        var run = new MenuRun(plugins, MenuSituations.On(MenuSituations.Of(MenuKind.Title).First(s => s.Key == "menu").Make(plugins), "system")!.Make(plugins), keepsPlaces: true);
        run.Update();
        var item = run.Places.First(p => p is { IsSeen: true, Row: 1 });
        var there = item.On("menu", 100, 50, 2, new MenuRect(0, 0, 4000, 4000))!;
        Assert.Equal(($"menu.{item.Element}", 1, 100 + 2 * item.Box.Left, 50 + 2 * item.Box.Bottom), (there.Element, there.Row, there.Box.Left, there.Box.Bottom));
        Assert.Null(item.On("menu", 100, 50, 2, new MenuRect(0, 0, 60, 60)));

        IEnumerable<string> On(MenuKind kind, string situation)
        {
            var holder = MenuSituations.Of(kind).First(s => s.Key == situation).Make(plugins);
            foreach (var screen in MenuModels.ScreensOf(kind))
            {
                if (MenuSituations.On(holder, screen) is not { } with)
                    continue;
                var on = new MenuRun(plugins, with.Make(plugins), keepsPlaces: true);
                on.Update();
                Assert.NotEmpty(on.Pieces);
                yield return $"{screen}-{with.Key}";
            }
        }
    }

    [Fact]
    public void ACopyOfTheGamesIsTheModsOwnAndWhatTheGameUses()
    {
        var session = Session();
        var id = MenuEdits.MakeOwn(session, HBHT.Rom.Engine.Menus.Popup);
        Assert.Equal("sight:menu/popup", id.ToString());
        Assert.Equal(id, session.Plugins.TrySingleton<GameRecord>()!.Menus![MenuKind.Popup]);
        Assert.Equal(session.Plugins.Get<MenuRecord>(HBHT.Rom.Engine.Menus.Popup).Elements.Keys, session.Plugins.Get<MenuRecord>(id).Elements.Keys);
        Assert.Empty(session.CheckRest().Report.All);
        // Another isn't used, as that one is.
        Assert.Equal("sight:menu/popup_2", MenuEdits.MakeOwn(session, HBHT.Rom.Engine.Menus.Popup).ToString());
        Assert.Equal(id, session.Plugins.TrySingleton<GameRecord>()!.Menus![MenuKind.Popup]);
        session.Undo();
        session.Undo();
        Assert.DoesNotContain(session.Mod!.Unsaved, f => f != "plugin.json");
    }
}
