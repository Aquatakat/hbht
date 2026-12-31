using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <content>What a menu of a mod's own is shown with, which its own record says.</content>
public static partial class MenuSituations
{
    /// <summary>How many rows a list is made up with, and how many of one that has more than there's room for.</summary>
    private const int SomeRows = 3, ManyRows = 24;

    private static readonly MenuSituation[] Custom =
    [
        Own("opened", "As it opens", null),
        Own("rows", "Some rows in its lists", SomeRows),
        Own("many-rows", "Many rows in its lists", ManyRows),
        Own("no-rows", "No rows in its lists", 0),
    ];

    private static MenuSituation Own(string key, string label, int? rows) => new(key, label, p => OwnOf(p, null, rows)) { OfMenu = (p, menu) => OwnOf(p, menu, rows) };

    /// <param name="rows">How many rows its lists have, or null for those it opens with, and some made up where it opens with none.</param>
    private static MenuSample OwnOf(PluginSet plugins, MenuRecord? menu, int? rows)
    {
        menu ??= new MenuRecord(RecordId.Named(RecordTypes.Menu, "plain"), MenuKind.Custom, MenuResolution.Lines, new Dictionary<string, MenuElement>());
        var its = new CustomMenu(menu);
        // What it opens with that's said outright. The rest of what it does is the game's, which there's none of here.
        foreach (var op in (menu.Opens ?? []).OfType<ScriptOp.MenuSet>())
            its.Set(op);
        var hud = Trek(plugins);
        var model = MenuModels.For(menu);
        var every = MenuModels.Of(MenuKind.Custom);
        return new MenuSample(MenuKind.Custom,
            model.Values.ToDictionary(v => v.Name, v => v.Name == MenuModels.Focus ? its.Focus : every.Value(v.Name) is null ? its.Value(v.Name) : v.IsMoving ? null : hud.Value(v.Name)),
            model.Lists.ToDictionary(l => l.Name, l =>
            {
                var isGames = every.List(l.Name) is not null;
                var there = isGames ? hud.Rows(l.Name) : its.RowsOf(l.Name);
                if (isGames || rows is null && there > 0)
                    return (IReadOnlyList<IReadOnlyDictionary<string, object?>>)[.. Enumerable.Range(0, there).Select(i => l.Values.ToDictionary(v => v.Name, v => isGames ? hud.Value(l.Name, i, v.Name) : its.Value(l.Name, i, v.Name)))];
                return [.. Enumerable.Range(0, rows ?? SomeRows).Select(i => l.Values.ToDictionary(v => v.Name, v => MadeUp(v, i)))];
            }), hud._moves, model: model)
        {
            Of = menu,
        };
    }

    private static object? MadeUp(MenuValueInfo value, int row) => value.Kind switch
    {
        MenuValueKind.Text => Answers[row % Answers.Length],
        MenuValueKind.Number => (row + 1) * 10,
        MenuValueKind.Measure => (row % SomeRows + 1) / (float)SomeRows,
        MenuValueKind.Flag => row % SomeRows == 1,
        _ => null,
    };
}

/// <content>One that's a menu of a mod's own.</content>
public sealed partial class MenuSample
{
    /// <summary>The menu whose values it has, for one of a mod's own, or null.</summary>
    internal MenuRecord? Of { get; init; }

    /// <summary>Whether what it shows is still what a menu declares, so that it can go on while the rest of that is changed.</summary>
    public bool IsStillOf(MenuRecord menu) => Of is not { } of || of == menu || Told(of) == Told(menu);

    private static string Told(MenuRecord menu) => JsonSerializer.Serialize(new { menu.Values, menu.Opens }, PluginJson.Options);

    // The flags that are shown set.
    private readonly HashSet<RecordId> _flags = [];

    public bool? Flag(RecordId flag) => _flags.Contains(flag);

    /// <summary>Has a flag of the game's be set in it, or not.</summary>
    public void Show(RecordId flag, bool isSet)
    {
        if (isSet)
            _flags.Add(flag);
        else
            _flags.Remove(flag);
    }

    /// <summary>What it's asked to show instead of one of its values, for an author to see the menu with, or null where it has none by that name.</summary>
    public bool Show(string name, object? value)
    {
        if (_model.Value(name) is not { IsMoving: false })
            return false;
        _values = new Dictionary<string, object?>(_values) { [name] = value };
        Version++;
        return true;
    }
}
