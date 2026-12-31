using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The title screen's model (<see cref="TitleScreen"/>). Its menu has a model of its own (<see cref="SystemModel"/>).</summary>
/// <param name="title">The title, or null for none, which shows nothing.</param>
public sealed class TitleModel(TitleScreen? title) : IMenuModel
{
    /// <summary>No title.</summary>
    public static TitleModel None { get; } = new(null);

    private readonly int _from = title?.Ticks ?? 0;
    private (bool, bool)? _seen;
    private int _version;

    public MenuKind Kind => MenuKind.Title;

    public int Ticks => (Title?.Ticks ?? 0) - _from;

    /// <summary>The title it's of.</summary>
    public TitleScreen? Title { get; } = title;

    public bool Shown => Title is not null;

    public int ShownFrom => 0;

    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            if (Title is { } its && (its.PressStartShown, its.Menu is not null) is var now && _seen != now)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.TitlePressStart => Title!.PressStartShown,
        MenuModels.TitleMenu => Title!.Menu is not null,
        _ => Moving(name),
    };

    public float Moving(string name) => name == MenuModels.TitleLogo ? (Title?.LogoAlpha ?? 0) / 255f : throw new ArgumentException($"Nothing called {name} moves.", nameof(name));

    public int Rows(string list) => throw new ArgumentException($"There's no list called {list}.", nameof(list));

    public int Cursor(string list) => Rows(list);

    public object? Value(string list, int row, string name) => Rows(list);
}
