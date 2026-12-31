using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// How a page's UI screen is shown, to compare with the console: the filter that scales it up, how
/// large the preview is, the window's shape and the menu style that's picked (docs/systems/menus.md#styles). A screen that fills its
/// place has no size to choose.
/// </summary>
public partial class UiScreenOptions : HFlowContainer
{
    private readonly UiScreen _screen;
    private readonly OptionButton _filter, _aspect, _style;
    private readonly OptionButton? _zoom;
    private int _scale = 1;
    private bool _wide;
    private IReadOnlyList<MenuStyleRecord> _styles = [];

    /// <param name="shape">What the window's shape changes, for its tooltip.</param>
    /// <param name="fills">Whether whatever holds the screen sizes it, by <see cref="Shape"/>.</param>
    public UiScreenOptions(UiScreen screen, string shape, bool fills = false)
    {
        _screen = screen;
        // The screen keeps the shape chosen, rather than the page's.
        if (!fills)
            (_screen.SizeFlagsHorizontal, _screen.SizeFlagsVertical) = (SizeFlags.ShrinkBegin, SizeFlags.ShrinkBegin);
        AddThemeConstantOverride("h_separation", 6);
        AddChild(_filter = Choice("How the UI screen is scaled up to the window.",
            [((int)UiFilter.VideoOut, "As the console outputs it"), ((int)UiFilter.Pixels, "Sharp pixels"), ((int)UiFilter.Smooth, "Smooth")],
            id => _screen.Filter = (UiFilter)id));
        if (!fills)
        {
            AddChild(_zoom = Choice("How large the preview is.", [(1, "1×"), (2, "2×"), (3, "3×")], id =>
            {
                _scale = id;
                Fit();
            }));
        }
        AddChild(_aspect = Choice($"The window's shape: {shape}", [(0, "4:3"), (1, "16:9")], id =>
        {
            _wide = id == 1;
            Fit();
        }));
        AddChild(_style = Choice("The menu style it's shown in, which the player picks in the options.", [], id =>
        {
            Style = _styles[id];
            Restyled?.Invoke(Style);
        }));
        Offer(MenuStyles.TheGames.Offered);
        Fit();
    }

    /// <summary>How wide the window is for its height.</summary>
    public float Shape => _wide ? 16 / 9f : 4 / 3f;

    /// <summary>The menu style that's picked.</summary>
    public MenuStyleRecord Style { get; private set; } = MenuStyles.TheGames.Offered[0];

    /// <summary>Another style was picked, for whoever holds the screen to show it in.</summary>
    public event Action<MenuStyleRecord>? Restyled;

    /// <summary>Has there be other styles to pick. The one that's picked stays, as those have it, or gives way to what answers to it.</summary>
    /// <param name="picks">The one to pick instead.</param>
    public void Offer(IReadOnlyList<MenuStyleRecord> styles, MenuStyleRecord? picks = null)
    {
        _styles = styles;
        Style = picks ?? MenuStyles.Match(styles, Style.Id, Style.Lines)!;
        _style.Clear();
        for (var i = 0; i < styles.Count; i++)
            _style.AddItem(styles[i].Name, i);
        _style.Select(styles.ToList().IndexOf(Style));
        _style.Disabled = styles.Count < 2;
    }

    /// <summary>Another shape was chosen.</summary>
    public event Action? Reshaped;

    /// <summary>Sets the options (<c>--zoom</c>, <c>--ui-filter</c>, <c>--aspect</c>, <c>--menu-style</c>, <c>--ui-lines</c>). Ones not offered are ignored.</summary>
    /// <param name="lines">Picks the style nearest that size.</param>
    public void Set(int? zoom, UiFilter? filter, bool? wide, RecordId? style, int? lines)
    {
        Pick(_zoom, zoom);
        Pick(_filter, (int?)filter);
        Pick(_aspect, wide is { } w ? (w ? 1 : 0) : null);
        if (_styles.ToList().FindIndex(s => s.Id == style) is var named and >= 0)
            Pick(_style, named);
        else if (lines is { } size)
            Pick(_style, _styles.ToList().IndexOf(MenuStyles.Match(_styles, null, size)!));

        static void Pick(OptionButton? choice, int? id)
        {
            if (choice is not null && id is { } value && choice.GetItemIndex(value) is var i and >= 0)
            {
                choice.Select(i);
                choice.EmitSignal(OptionButton.SignalName.ItemSelected, i);
            }
        }
    }

    private void Fit()
    {
        if (_zoom is not null)
            _screen.CustomMinimumSize = new Vector2(MathF.Round(UiScreen.Height * Shape), UiScreen.Height) * _scale;
        Reshaped?.Invoke();
    }

    private static OptionButton Choice(string tooltip, (int Id, string Name)[] items, Action<int> apply)
    {
        var choice = new OptionButton { TooltipText = tooltip };
        foreach (var (id, name) in items)
            choice.AddItem(name, id);
        choice.ItemSelected += i => apply(choice.GetItemId((int)i));
        return choice;
    }
}
