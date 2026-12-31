using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The System tab's list, from its state (<see cref="SystemMenu"/>), wherever it's up. It's there under its own pages too, which its menu goes by.</summary>
/// <param name="menu">The tab, or null for none, which shows nothing.</param>
/// <param name="position">How far the pause menu's tabs have gone from it, or null where there are none.</param>
public sealed class SystemModel(SystemMenu? menu, Func<float>? position = null) : IMenuModel
{
    /// <summary>No tab.</summary>
    public static SystemModel None { get; } = new(null);

    private (IReadOnlyList<SystemItem> Items, int Cursor, SystemPage Page, string? Version)? _seen;
    private int _version;

    /// <summary>The tab it's of.</summary>
    public SystemMenu? System { get; } = menu;

    public MenuKind Kind => MenuKind.System;

    public int Ticks => System?.Clock.Ticks ?? 0;

    public bool Shown => System is not null;

    public int ShownFrom => System?.ShownFrom ?? 0;

    public int StartedFrom => System?.ListFrom ?? 0;

    public int Version
    {
        get
        {
            if (System is { } its && (its.Items.Rows, its.Items.Cursor, its.Page, its.Version) is var now && now != _seen)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.Where => System!.Where.ToString(),
        MenuModels.Page => System!.Page.ToString(),
        MenuModels.Version => System!.Version ?? "",
        _ => Moving(name),
    };

    public float Moving(string name) => name == MenuModels.TabPosition ? position?.Invoke() ?? 0 : throw new ArgumentException($"Nothing called {name} moves.", nameof(name));

    public int Rows(string list) => list == MenuModels.Items ? System?.Items.Rows.Count ?? 0 : throw new ArgumentException($"The System tab has no list called {list}.", nameof(list));

    public int Cursor(string list) => System?.Items.Cursor ?? 0;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Items, MenuModels.ItemIs) => System!.Items.Rows[row].ToString(),
        (MenuModels.Items, MenuModels.ItemText) => System!.Label(System.Items.Rows[row]),
        (MenuModels.Items, MenuModels.ItemNumber) => row + 1,
        _ => throw new ArgumentException($"The System tab has no {name} in {list}.", nameof(name)),
    };
}
