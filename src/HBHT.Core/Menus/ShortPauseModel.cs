using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The short pause's model (<see cref="ShortPause"/>): how dark the world is behind it, and how much of it there is. Its menu has a model of its own (<see cref="SystemModel"/>).</summary>
/// <param name="pause">The short pause, or null for none, which shows nothing.</param>
public sealed class ShortPauseModel(ShortPause? pause) : IMenuModel
{
    /// <summary>No short pause.</summary>
    public static ShortPauseModel None { get; } = new(null);

    /// <summary>The short pause it's of.</summary>
    public ShortPause? Pause { get; } = pause;

    public MenuKind Kind => MenuKind.ShortPause;

    public int Ticks => Pause?.Ticks ?? 0;

    public bool Shown => Pause is not null;

    public int ShownFrom => 0;

    public int StartedFrom => 0;

    public int Version => Pause is null ? 0 : 1;

    public object? Value(string name) => Moving(name);

    public float Moving(string name) => name switch
    {
        MenuModels.Dark => (255 - (Pause?.Tint ?? 255)) / (float)(255 - WorldTint.Dark),
        MenuModels.PauseHere => (Pause?.Alpha ?? 0) / 255f,
        _ => throw new ArgumentException($"Nothing called {name} moves.", nameof(name)),
    };

    public int Rows(string list) => throw new ArgumentException($"There's no list called {list}.", nameof(list));

    public int Cursor(string list) => Rows(list);

    public object? Value(string list, int row, string name) => Rows(list);
}
