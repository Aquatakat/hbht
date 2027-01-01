using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The World tab's model (docs/systems/menu-models.md#world), for one opening of the pause menu.</summary>
/// <param name="menu">The pause menu, or null for none, which shows nothing.</param>
public sealed class WorldModel(PauseMenu? menu) : IMenuModel
{
    /// <summary>No tab.</summary>
    public static WorldModel None { get; } = new(null);

    private readonly WorldMenu? _world = menu?.World;
    private readonly (int Phase, bool Waxing) _moon = menu?.World.Moon ?? default;
    private (bool, bool, WorldChoice)? _seen;
    private int _version;

    private WorldMenu World => _world ?? throw new InvalidOperationException("There's no World tab.");

    public MenuKind Kind => MenuKind.World;

    public int Ticks => _world?.Ticks ?? 0;

    public bool Shown => menu is { IsOpen: true } && ReferenceEquals(menu.World, _world);

    public int ShownFrom => 0;

    public int StartedFrom => _world?.MovedFrom ?? 0;

    private bool IsOpen => menu!.Tab == PauseTab.World;

    public int Version
    {
        get
        {
            if (_world is null)
                return 0;
            var now = (IsOpen, _world.Settled, _world.Cursor);
            if (_seen != now)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.WorldOpen => IsOpen,
        MenuModels.WorldSettled => World.Settled,
        MenuModels.Season => World.SeasonName,
        MenuModels.Day => World.Day,
        MenuModels.DayRow => World.DayRow,
        MenuModels.DayColumn => World.DayColumn,
        MenuModels.DaySquare => World.DayRow * 7 + World.DayColumn,
        MenuModels.MoonPhase => MenuModels.MoonPhaseOf(_moon.Phase),
        MenuModels.MoonWaxing => _moon.Waxing,
        MenuModels.MoonPicture => TrekHudModel.PictureOf(_moon),
        MenuModels.Here => World.Marker is not null,
        MenuModels.HereX => World.Marker?.X ?? 0,
        MenuModels.HereY => World.Marker?.Y ?? 0,
        MenuModels.HerePicture => World.Map.Marker,
        _ => Moving(name),
    };

    /// <summary>How far the tab is faded into its paper, which the pause menu's own menu says.</summary>
    public float Veil { get; set; }

    public float Moving(string name) => name == MenuModels.Veil ? Veil : throw new ArgumentException($"The World tab has nothing called {name}.", nameof(name));

    public int Rows(string list) => list switch
    {
        MenuModels.MapPieces => World.Pieces.Count,
        MenuModels.MapTowns => World.Map.Towns.Count,
        MenuModels.WorldPlaces => 2,
        _ => throw new ArgumentException($"The World tab has no list called {list}.", nameof(list)),
    };

    // Beside another tab nothing on it is chosen.
    public int Cursor(string list) => list == MenuModels.WorldPlaces && IsOpen ? (int)World.Cursor : -1;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.MapPieces, MenuModels.MapPicture) => World.Pieces[row].Image,
        (MenuModels.MapPieces, MenuModels.MapX) => World.Pieces[row].X,
        (MenuModels.MapPieces, MenuModels.MapY) => World.Pieces[row].Y,
        (MenuModels.MapTowns, MenuModels.MapPicture) => World.Map.Towns[row].Image,
        (MenuModels.MapTowns, MenuModels.MapX) => World.Map.Towns[row].X,
        (MenuModels.MapTowns, MenuModels.MapY) => World.Map.Towns[row].Y,
        (MenuModels.WorldPlaces, MenuModels.PlaceWhat or MenuModels.PlaceText) => (WorldChoice)row == WorldChoice.Camp ? MenuModels.Camp : MenuModels.ToJournal,
        (MenuModels.WorldPlaces, MenuModels.PlaceNumber) => row + 1,
        _ => throw new ArgumentException($"The World tab has no {name} in {list}.", nameof(name)),
    };
}
