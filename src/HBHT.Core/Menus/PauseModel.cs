using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What the pause menu's frame shows (docs/systems/menu-models.md#pause), for one opening of it. The tabs are models of their own.</summary>
public sealed class PauseModel(PauseMenu menu) : IMenuModel
{
    private readonly PauseFrame _frame = menu.Frame;
    private readonly int _from = menu.Ticks;
    private (PauseTab, bool, bool, PauseTab)? _seen;
    private int _version;

    public MenuKind Kind => MenuKind.Pause;

    public int Ticks => menu.Ticks - _from;

    // The world darkens with it, before any of the rest is there.
    public bool Shown => ReferenceEquals(menu.Frame, _frame) && menu.IsOpen;

    public int ShownFrom => 0;

    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            var now = (menu.Tab, _frame.ShowsMenu, menu.TabsLocked, menu.LastTab);
            if (_seen != now)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public MenuTracks Tracks => _frame.Tracks;

    /// <summary>Whether there's a tab: all but the World tab in a battle, and only the Party tab for barter, training and after a battle.</summary>
    private bool Has(PauseTab tab) => tab <= menu.LastTab && (!menu.TabsLocked || tab == PauseTab.Party);

    public object? Value(string name) => name switch
    {
        MenuModels.PauseShown => _frame.ShowsMenu,
        MenuModels.Tab => menu.Tab.ToString(),
        MenuModels.TabSystem => Has(PauseTab.System),
        MenuModels.TabParty => Has(PauseTab.Party),
        MenuModels.TabWorld => Has(PauseTab.World),
        MenuModels.TabAlone => menu.IsAlone,
        _ => Moving(name),
    };

    public float Moving(string name) => name switch
    {
        MenuModels.TabPosition => menu.Position,
        MenuModels.FramePosition => menu.IsAlone ? 1 : menu.Position,
        MenuModels.Dark => (255 - _frame.Tint) / (float)(255 - WorldTint.Dark),
        MenuModels.Journal => menu.World.Journal is { } journal ? journal.Alpha / 255f : 0,
        _ => throw new ArgumentException($"Nothing called {name} moves.", nameof(name)),
    };

    public int Rows(string list) => throw new ArgumentException($"There's no list called {list}.", nameof(list));

    public int Cursor(string list) => Rows(list);

    public object? Value(string list, int row, string name) => Rows(list);
}
