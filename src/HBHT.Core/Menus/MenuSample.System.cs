using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <content>The System tab's, the title's and the short pause's.</content>
public static partial class MenuSituations
{
    private static readonly MenuSituation[] System =
    [
        new("trek", "In the pause menu", _ => Listed(SystemPlace.Trek, SystemItem.LoadGame, SystemItem.SaveGame, SystemItem.Options, SystemItem.Theater, SystemItem.Credits, SystemItem.Help, SystemItem.Quit)),
        new("battle", "In a battle", _ => Listed(SystemPlace.Battle, SystemItem.Options, SystemItem.Flee, SystemItem.Quit)),
        new("title", "On the title", _ => Listed(SystemPlace.Title, SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Mods, SystemItem.Quit)),
        new("update", "On the title, with a newer release", _ => Listed(SystemPlace.Title, SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Mods, SystemItem.Quit, SystemItem.Update)),
        new("short-pause", "In the short pause", _ => Listed(SystemPlace.ShortPause, SystemItem.Skip, SystemItem.Options, SystemItem.Quit)),
        new("page", "Under one of its pages", _ => Listed(SystemPlace.Trek, SystemPage.Options, 0, SystemItem.Options)),
        new("beside", "On the way to the Party tab", _ => Listed(SystemPlace.Trek, SystemPage.List, 0.3f, SystemItem.LoadGame, SystemItem.SaveGame, SystemItem.Options, SystemItem.Theater, SystemItem.Credits, SystemItem.Help, SystemItem.Quit)),
    ];

    private static MenuSample Listed(SystemPlace where, params SystemItem[] items) => Listed(where, SystemPage.List, 0, items);

    private static MenuSample Listed(SystemPlace where, SystemPage page, float veil, params SystemItem[] items) => new(MenuKind.System, new Dictionary<string, object?>
    {
        [MenuModels.Where] = where.ToString(), [MenuModels.Page] = page.ToString(), [MenuModels.Version] = where == SystemPlace.Title ? "HBHT beta 4" : "",
    }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
    {
        [MenuModels.Items] = [.. items.Select((item, i) => new Dictionary<string, object?>
        {
            [MenuModels.ItemIs] = item.ToString(), [MenuModels.ItemNumber] = i + 1,
            [MenuModels.ItemText] = item switch
            {
                SystemItem.LoadGame => "Load Game", SystemItem.SaveGame => "Save Game", SystemItem.NewGame => "New Game", SystemItem.Quit => "Quit Game", SystemItem.Update => "Update to beta 5", _ => item.ToString(),
            },
        })],
    }, (_, _) => veil);

    private static readonly MenuSituation[] Options =
    [
        new("main", "The first page", _ => Page(OptionsPage.Main)),
        new("audio", "The volumes", _ => Page(OptionsPage.Audio)),
        new("video", "Video", _ => Page(OptionsPage.Video)),
        new("enhancements", "Enhancements", _ => Page(OptionsPage.Enhancements)),
        new("enhancements-below", "Further down the enhancements", _ => Page(OptionsPage.Enhancements, does: o => o.Point(6))),
        new("controls", "The controls", _ => Page(OptionsPage.Controls)),
        new("controller", "A controller's", _ => Page(OptionsPage.Controls, does: o => o.Change(1))),
        new("waiting", "A control that waits for a button", _ => Page(OptionsPage.Controls, does: o => { o.Point(6); o.Accept(); })),
        new("changed", "What a change to the controls came to", _ => Page(OptionsPage.Controls, does: o => { o.Point(6); o.Accept(); o.Bind("Key:Space"); })),
        new("mods", "The mods' own settings", p => Page(OptionsPage.Mods, mods: Mods(p))),
        new("main-boxed", "The first page, on the title", _ => Page(OptionsPage.Main, SystemPlace.Title)),
        new("audio-boxed", "The volumes, on the title", _ => Page(OptionsPage.Audio, SystemPlace.Title)),
        new("video-boxed", "Video, on the title", _ => Page(OptionsPage.Video, SystemPlace.Title)),
        new("enhancements-boxed", "Enhancements, on the title", _ => Page(OptionsPage.Enhancements, SystemPlace.Title)),
        new("controls-boxed", "The controls, on the title", _ => Page(OptionsPage.Controls, SystemPlace.Title)),
        new("waiting-boxed", "A control that waits for a button, on the title", _ => Page(OptionsPage.Controls, SystemPlace.Title, o => { o.Point(6); o.Accept(); })),
        new("mods-boxed", "The mods' own settings, on the title", p => Page(OptionsPage.Mods, SystemPlace.Title, mods: Mods(p))),
    ];

    // The options are the engine's own, so they're what's shown.
    private static MenuSample Page(OptionsPage page, SystemPlace where = SystemPlace.Trek, Action<OptionsMenu>? does = null, ModSettings? mods = null)
    {
        var options = new OptionsMenu(new Settings(), inGame: where != SystemPlace.Title, mods: mods);
        options.Show(page, "");
        does?.Invoke(options);
        return Of(new OptionsModel(options, where));
    }

    // The plugins' own where they have any.
    private static ModSettings Mods(PluginSet plugins) => ModSettings.For(plugins) is { Groups.Count: > 0 } its ? its : ModSettings.Of(
    [
        new("Notice Board", [new(RecordId.Parse("mods:setting/tracker"), "Quest Tracker"), new(RecordId.Parse("mods:setting/corner"), "Tracker's Place", [new("left", "Left"), new("right", "Right")])]),
        new("Hints", [new(RecordId.Parse("mods:setting/hints"), "Hints")]),
    ]);

    private static readonly MenuSituation[] Naming =
    [
        new("name", "A name", _ => Name("Maren")),
        new("empty", "No letters yet", _ => Name("")),
        new("full", "As long as it can be", _ => Name("Theodosia M")),
        new("spaces", "With a space", _ => Name("Odo Mar")),
        new("title", "On the title", _ => Name("Maren", SystemPlace.Title)),
        new("title-empty", "No letters yet, on the title", _ => Name("", SystemPlace.Title)),
    ];

    private static MenuSample Name(string name, SystemPlace where = SystemPlace.Trek)
    {
        var model = new NamingModel(new NameEntry(name), where);
        return Of(model, (_, ticks) => 2f * Math.Min(ticks % NamingModel.PulseTicks, NamingModel.PulseTicks - ticks % NamingModel.PulseTicks) / NamingModel.PulseTicks);
    }

    /// <summary>What a model has to say, as it stands, with its cursors where they are.</summary>
    private static MenuSample Of(IMenuModel model, Func<string, int, float>? moves = null)
    {
        var made = new MenuSample(model.Kind, model.Declared.Values.Where(v => !v.IsMoving).ToDictionary(v => v.Name, v => model.Value(v.Name)),
            model.Declared.Lists.ToDictionary(l => l.Name, l => (IReadOnlyList<IReadOnlyDictionary<string, object?>>)[.. Enumerable.Range(0, model.Rows(l.Name)).Select(i => l.Values.ToDictionary(v => v.Name, v => model.Value(l.Name, i, v.Name)))]), moves);
        foreach (var list in model.Declared.Lists)
            made.PointAt(list.Name, model.Cursor(list.Name));
        return made;
    }

    private static readonly MenuSituation[] Saves =
    [
        new("load", "One to load", p => Saved(p, 6, 3)),
        new("first", "The first of them", p => Saved(p, 6, 1)),
        new("only", "The only one", p => Saved(p, 1, 1)),
        new("long-name", "One with a long name", p => Saved(p, 6, 2)),
        new("none", "None to load", p => Saved(p, 0, 0)),
        new("save", "One to save over", p => Saved(p, 6, 3, isSaving: true)),
        new("new", "A new one", p => Saved(p, 6, 1, isSaving: true)),
        new("asking", "Under a question", p => Saved(p, 6, 3, isSaving: true, isAsking: true)),
        new("title", "On the title", p => Saved(p, 6, 3, where: SystemPlace.Title)),
        new("title-long-name", "One with a long name, on the title", p => Saved(p, 6, 2, where: SystemPlace.Title)),
        new("title-none", "None to load, on the title", p => Saved(p, 0, 0, where: SystemPlace.Title)),
        new("many", "More than anyone has", p => Saved(p, 60, 30, isSaving: true)),
    ];

    /// <param name="shown">Which is shown, from 1.</param>
    private static MenuSample Saved(PluginSet plugins, int count, int shown, bool isSaving = false, bool isAsking = false, SystemPlace where = SystemPlace.Trek)
    {
        var faces = plugins.IdsOf(RecordTypes.Entity).Select(e => PortraitOf(plugins, e)).OfType<RecordId>().Distinct().Take(MenuModels.SavePortraits).ToList();
        string[] names = ["Maren", "Theodosia Marchbanks of the Lower Meadows", "Odo", "Will", "Before the snow"];
        var saves = Enumerable.Range(0, count).Select(i => isSaving && i == 0 ? Said("Create New Save") : Said(names[i % names.Length], i)).ToList();
        SaveAction[] can = count == 0 ? [SaveAction.Exit] : isSaving && shown == 1 ? [SaveAction.Save, SaveAction.Exit] : [isSaving ? SaveAction.Save : SaveAction.Load, SaveAction.Delete, SaveAction.Exit];
        var values = new Dictionary<string, object?>
        {
            [MenuModels.Where] = where.ToString(), [MenuModels.Saving] = isSaving, [MenuModels.SaveCount] = count, [MenuModels.SaveSlotShown] = shown, [MenuModels.SavesTurned] = shown, [MenuModels.Asking] = isAsking,
            [MenuModels.SaveBefore] = shown > 1, [MenuModels.SaveAfter] = shown < count,
        };
        foreach (var (name, value) in saves.ElementAtOrDefault(shown - 1) ?? Said(SaveMenu.NoSaves))
            values[$"{MenuModels.ShownSave}.{name}"] = value;
        for (var i = 0; i < saves.Count; i++)
            saves[i][MenuModels.SaveNumber] = i + 1;
        var made = new MenuSample(MenuKind.Saves, values, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Saves] = saves,
            [MenuModels.Actions] = [.. can.Select((action, i) => new Dictionary<string, object?> { [MenuModels.ActionIs] = action.ToString(), [MenuModels.ActionText] = action.ToString(), [MenuModels.ActionNumber] = i + 1 })],
        });
        made.PointAt(MenuModels.Saves, shown - 1);
        made.Beside = isAsking ? MenuModels.Actions : null;
        return made;

        // The World tab's paper stands in for a picture of the game.
        Dictionary<string, object?> Said(string name, int? at = null)
        {
            var its = new Dictionary<string, object?>
            {
                [MenuModels.SaveThere] = at is not null, [MenuModels.SaveName] = name, [MenuModels.SaveHours] = at is { } n ? $"Hours: {40 - n % 40}:{n * 7 % 60:D2}:{n * 13 % 60:D2}" : "",
                [MenuModels.SavePicture] = at is not null ? MenuImages.WorldTab : null,
            };
            for (var i = 0; i < MenuModels.SavePortraits; i++)
                its[MenuModels.PortraitOf(i + 1)] = at is { } k && i <= k % 4 && i < faces.Count ? faces[i] : null;
            return its;
        }
    }

    private static readonly MenuSituation[] Title =
    [
        new("logo", "The logo", _ => Titled(1, isMenu: false)),
        new("coming", "The logo as it comes", _ => Titled(0.5f, isMenu: false)),
        new("menu", "With the menu up", _ => Titled(0, isMenu: true)),
    ];

    private static MenuSample Titled(float logo, bool isMenu) => new(MenuKind.Title, new Dictionary<string, object?> { [MenuModels.TitlePressStart] = !isMenu, [MenuModels.TitleMenu] = isMenu },
        new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(), (_, _) => logo);

    private static readonly MenuSituation[] ShortPause =
    [
        new("up", "Up", _ => Over(1)),
        new("leaving", "On its way out", _ => Over(0.5f)),
    ];

    private static MenuSample Over(float share) => new(MenuKind.ShortPause, new Dictionary<string, object?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(), (_, _) => share);
}
