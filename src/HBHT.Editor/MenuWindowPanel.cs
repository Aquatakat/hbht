using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A preview of one of the Party tab's windows (<see cref="IPartyWindow"/>) in the runtime's view, against the editor's
/// game: the tab itself, the loot window and shops, and the training window. It holds what they share: the UI screen
/// and the options for how it is shown, a bar of buttons that press the window's controls and redraw the view, the Details
/// checkbox, the buttons <c>--press</c> names, and the line saying the window has closed. A panel makes the window, adds
/// its buttons and calls <see cref="Finish"/>.
/// </summary>
public abstract partial class MenuWindowPanel : VBoxContainer
{
    private readonly UiScreen _screen = new()
    {
        CustomMinimumSize = new Vector2(UiScreen.Width, UiScreen.Height), Backdrop = new Color(0.22f, 0.25f, 0.3f), ForwardsMouse = true,
    };
    private readonly HFlowContainer _bar = new();
    private readonly Label _state = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Dictionary<string, Action> _presses = [];
    private readonly PluginSet _plugins;
    private readonly MenusOver _over;
    // As large as the screen, for a popup with one of its own to be over it.
    private readonly MarginContainer _box = new() { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkBegin };
    private UiScreenOptions? _options;

    protected MenuWindowPanel(PluginSet plugins, IPartyWindow window)
    {
        AddThemeConstantOverride("separation", 6);
        _plugins = plugins;
        View = new PartyTabView(plugins, window);
        var views = new Control { Name = "Views", MouseFilter = MouseFilterEnum.Ignore };
        views.SetAnchorsPreset(LayoutPreset.FullRect);
        views.AddChild(View);
        _box.AddChild(_screen);
        _over = new MenusOver(plugins, _screen, views);
        // The window's clicks press it here (docs/systems/ui.md#input): whichever panel the mouse is over takes them.
        _screen.MouseEntered += () =>
        {
            UiPointer.Host = Press;
            UiPointer.PointHost = (on, at) => View.Window.Point(on, at);
            // What a popup asks for is what its buttons do.
            UiPointer.AskHost = (_, command, _) => (command == MenuModels.Back ? _presses.GetValueOrDefault("b") : () => Press(MenuAction.Accept))?.Invoke();
            UiPointer.MemberHost = steps =>
            {
                View.Window.ChangeMember(steps);
                View.QueueRedraw();
            };
        };
    }

    /// <summary>The runtime's view of the window.</summary>
    protected PartyTabView View { get; }

    /// <summary>The window's popups, as it steps itself.</summary>
    public override void _Process(double delta) => _over.Show(View.Window.Popup);

    /// <summary>The Details checkbox, once <see cref="AddDetails"/> has made it.</summary>
    protected CheckBox? DetailsBox { get; private set; }

    /// <summary>Says what the window is, at the top.</summary>
    protected void Describe(string text) => AddChild(new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart });

    /// <summary>A button in the bar that does something to the window and redraws the view.</summary>
    protected Button AddButton(string text, string tooltip, Action act)
    {
        var button = new Button { Text = text, TooltipText = tooltip };
        button.Pressed += () =>
        {
            act();
            View.QueueRedraw();
        };
        _bar.AddChild(button);
        return button;
    }

    /// <summary>A button on the window, as the game's pause menu sends it (<see cref="IPartyWindow.Press"/>), drawn again.</summary>
    protected void Press(MenuAction action)
    {
        View.Window.Press(action);
        View.QueueRedraw();
    }

    /// <summary>The checkbox that holds C-down, which closes a message first, as C-down does.</summary>
    protected void AddDetails(string tooltip)
    {
        var box = DetailsBox = new CheckBox { Text = "Details (C-down)", TooltipText = tooltip };
        box.Toggled += on =>
        {
            // C-down closes a message first, as in the game: then the details aren't held, and the box shows it.
            Press(on ? MenuAction.Details : MenuAction.DetailsRelease);
            box.SetPressedNoSignal(View.DetailsOpen);
        };
        _bar.AddChild(box);
    }

    /// <summary>Presses C-down if it is up, or lets it go (<c>--press details</c>).</summary>
    protected void ToggleDetails() => DetailsBox!.ButtonPressed = !DetailsBox.ButtonPressed;

    /// <summary>
    /// The names <c>--press</c> takes, in the order the message lists them: <c>a</c> and <c>b</c>, the stick's four ways, the window's
    /// own C buttons (<c>cleft</c>, <c>cright</c>, <c>cup</c>) and <c>details</c>. All but <c>b</c> and <c>details</c> press the window.
    /// </summary>
    protected void Presses(Action accept, Action back, params MenuAction[] buttons)
    {
        _presses["a"] = accept;
        _presses["b"] = back;
        foreach (var (name, action) in new[] { ("up", MenuAction.Up), ("down", MenuAction.Down), ("left", MenuAction.Left), ("right", MenuAction.Right) })
            _presses[name] = () => Press(action);
        foreach (var action in buttons)
        {
            var name = action switch
            {
                MenuAction.MemberLeft => "cleft",
                MenuAction.MemberRight => "cright",
                MenuAction.Appraise => "cup",
                _ => throw new ArgumentOutOfRangeException(nameof(buttons), action, null),
            };
            _presses[name] = () => Press(action);
        }
        _presses["details"] = ToggleDetails;
    }

    /// <summary>Lays out the bar, the screen's options and the screen, and the line for when the window closes if there is one.</summary>
    /// <param name="shape">What the window's shape changes, for the options' tooltip.</param>
    protected void Finish(string shape, bool closes)
    {
        _bar.AddThemeConstantOverride("h_separation", 6);
        AddChild(_bar);
        AddChild(_options = new UiScreenOptions(_screen, shape));
        _options.Offer(MenuStyles.For(_plugins).Offered);
        _options.Restyled += style =>
        {
            _screen.Lines = style.Lines;
            _over.Restyle(style);
        };
        AddChild(_box);
        if (closes)
            AddChild(_state);
    }

    /// <summary>
    /// The original's window is gone once it closes; here it stays, to look at, with nothing more to do: says so, and
    /// disables the buttons.
    /// </summary>
    protected void Leave(string text)
    {
        _state.Text = text;
        foreach (var button in _bar.GetChildren().OfType<BaseButton>())
            button.Disabled = true;
    }

    /// <summary>Sets how the screen is shown (<c>--zoom</c>, <c>--ui-filter</c>, <c>--aspect</c>, <c>--menu-style</c>, <c>--ui-lines</c>).</summary>
    public void SetScreen(int? zoom, UiFilter? filter, bool? wide, RecordId? style, int? lines) => _options?.Set(zoom, filter, wide, style, lines);

    /// <summary>Presses the controls <see cref="Presses"/> names, in turn (<c>--press</c>), for screenshots.</summary>
    public void Press(IEnumerable<string> buttons)
    {
        foreach (var button in buttons)
        {
            if (_presses.TryGetValue(button.Trim().ToLowerInvariant(), out var act))
                act();
            else
                GD.PrintErr($"--press: \"{button}\" isn't {Names()}.");
        }
        View.QueueRedraw();
    }

    // "a, b, up or down".
    private string Names()
    {
        var names = _presses.Keys.ToList();
        return names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names[..^1])} or {names[^1]}";
    }
}
