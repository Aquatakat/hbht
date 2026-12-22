using HBHT.Plugins;
using HBHT.Plugins.Editing;
using Godot;

namespace HBHT.Editor;

/// <summary>The panels about the whole mod, along the bottom of the main window: what it changes, what's wrong, what it says of itself, and what the game says of it. It can be closed and brought back.</summary>
public partial class Dock : VBoxContainer
{
    private readonly TabBar _bar = new() { ClipTabs = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private static readonly ModBar.Command[] Commands = [ModBar.Command.Changes, ModBar.Command.Problems, ModBar.Command.Details, ModBar.Command.GameSaid];

    private readonly Control[] _panels;

    public Dock()
    {
        _panels = [Changes, Problems, Details, Play];
        CustomMinimumSize = new Vector2(0, 90);
        AddThemeConstantOverride("separation", 4);
        var bar = new HBoxContainer();
        _bar.AddTab("Changes");
        _bar.AddTab("Problems");
        _bar.AddTab("The mod");
        _bar.AddTab("The game");
        _bar.TabChanged += _ => ShowPanel();
        bar.AddChild(_bar);
        var close = new Button { Text = "×", Flat = true, TooltipText = "Close the panel", FocusMode = FocusModeEnum.None };
        close.Pressed += () => Closed?.Invoke();
        bar.AddChild(close);
        AddChild(bar);
        foreach (var panel in _panels)
        {
            panel.SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(panel);
        }
        Visible = false;
        ShowPanel();
    }

    public ChangesView Changes { get; } = new();

    public ProblemsView Problems { get; } = new();

    public ModView Details { get; } = new();

    public PlayView Play { get; } = new();

    /// <summary>Its close button was pressed.</summary>
    public event Action? Closed;

    /// <summary>The panel that's open, as the menu's line for it, or null where none is.</summary>
    public ModBar.Command? Open
    {
        get => Visible ? Commands[_bar.CurrentTab] : null;
        set
        {
            if (value is { } panel)
                _bar.CurrentTab = Array.IndexOf(Commands, panel);
            Visible = value is not null;
        }
    }

    /// <summary>Brings each up to what's open, or to what it has now.</summary>
    public void Show(EditorState? state)
    {
        var session = state?.Session;
        Changes.Show(session);
        Problems.Show(session?.Check, state?.WrongInLua ?? [], state?.Notes ?? []);
        Details.Show(session);
        _bar.SetTabDisabled(0, session?.Mod is null);
        _bar.SetTabDisabled(2, session?.Mod is null);
        if (session?.Mod is null)
            _bar.CurrentTab = Math.Max(1, _bar.CurrentTab == 2 ? 1 : _bar.CurrentTab);
        var changed = session?.Touched.Count ?? 0;
        _bar.SetTabTitle(0, changed == 0 ? "Changes" : $"Changes ({changed:N0})");
        var problems = (session?.Check.Report.Count ?? 0) + (state?.WrongInLua.Count ?? 0);
        _bar.SetTabTitle(1, problems == 0 ? "Problems" : $"Problems ({problems:N0})");
    }

    /// <summary>Says on its tab how much the game has said.</summary>
    public void CountSaid() => _bar.SetTabTitle(3, Play.Count == 0 ? "The game" : $"The game ({Play.Count:N0})");

    private void ShowPanel()
    {
        for (var i = 0; i < _panels.Length; i++)
            _panels[i].Visible = i == _bar.CurrentTab;
    }
}
