using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Views;
using Godot;

namespace HBHT.Game;

/// <summary>
/// Draws the pause menu (<see cref="Core.Ui.PauseMenu"/>, <c>BigAssMenu</c>): the menu used for it, <c>aidyn:menu/pause</c> (<see cref="MenuView"/>, docs/systems/menus.md#the-pause-menu), which has the scroll, the
/// darkened world and where everything goes, and in it the game's own screens: the System tab (<see cref="SystemTabView"/>), the Party tab (<see cref="PartyTabView"/>), and as menus of their own the World tab,
/// the journal and the Theatre's page on the first (<see cref="MenuTab"/>), with the popups over all of it (<see cref="MenusOver"/>). The state and the rules are the core's, which this reads each tick (<see cref="Sync"/>).
/// </summary>
/// <remarks>
/// The world behind the menu isn't a picture: the game stops trek and its scenery's animations, and goes on drawing the
/// world and the HUD as they stand, under a black layer as dark as the tint, which darkens them as multiplying by
/// the tint would. So the window's size and the Menu Style setting redraw them as they change, as they would in
/// trek.
/// </remarks>
public partial class PauseMenuView : CanvasLayer
{
    /// <summary>Above the lens flare and the debug overlay.</summary>
    public const int MenuLayer = 10;

    private readonly PluginSet _plugins;
    private readonly Core.Ui.PauseMenu _menu;
    private readonly UiScreen _screen = new() { ForwardsMouse = true };
    private readonly MenuView _frame;
    private readonly MenuView _theatre;
    /// <summary>The popups over it all.</summary>
    private readonly MenusOver _over;
    private readonly MenuView _world, _journal;
    private readonly MenuTab _worldTab, _journalPage;
    private PartyTabView? _view;
    private SystemTabView? _system;
    /// <summary>The System tab with the Theatre's page over it, which is a menu that's a record.</summary>
    private MenuTab? _systemTab;

    /// <param name="menu">The menu's state, which the session owns and steps.</param>
    /// <param name="prompts">Which buttons its menus' texts show.</param>
    /// <param name="models">What makes the scroll.</param>
    public PauseMenuView(PluginSet plugins, Core.Ui.PauseMenu menu, ButtonPrompts prompts, Models models)
    {
        (_plugins, _menu) = (plugins, menu);
        (Name, Layer, Visible) = ("Pause menu", MenuLayer, false);
        _screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_screen);
        _frame = new MenuView(plugins, new PauseModel(menu), prompts: prompts, models: models);
        _frame.PutAloneOn(_screen);
        _frame.Host("world", _worldTab = new MenuTab(null, (_world = new MenuView(plugins, WorldModel.None, prompts: prompts), _ => Pointed.Row)));
        _frame.Host("journal", _journalPage = new MenuTab(null, (_journal = new MenuView(plugins, JournalModel.None, prompts: prompts), _ => Pointed.Row)));
        _theatre = new MenuView(plugins, TheatreModel.None, prompts: prompts);
        _over = new MenusOver(plugins, _screen, _frame, prompts);
        // What takes longest to make is made as the game loads, and not as the menu first opens.
        _frame.LoadScenes();
        PartyTabView.Load(plugins);
    }

    /// <summary>Whether the menu is drawn: from its opening until the core says it has closed.</summary>
    public bool IsOpen => Visible;

    /// <summary>The UI screen it's on.</summary>
    public UiScreen Screen => _screen;

    /// <summary>The frame on screen when the menu opened, which a save's screenshot is cut from.</summary>
    public Image? Snapshot { get; private set; }

    /// <summary>Has it be as another style has it.</summary>
    public void Restyle(MenuStyleRecord style, UiFilter filter)
    {
        _screen.Filter = filter;
        _over.Restyle(style);
    }

    /// <summary>
    /// The menu has opened (the transition that opens it): the frame before it covers it is kept for a save's screenshot, the
    /// menu starts afresh, and the tabs' views take this opening's models.
    /// </summary>
    public void Open()
    {
        Snapshot = GetViewport().GetTexture().GetImage();
        _frame.Model = new PauseModel(_menu);
        _view = Show("party", _view, _menu.Window, (p, m) => new PartyTabView(p, m) { StepsWindow = false });
        _system = Show("system", _system, _menu.System, (p, m) => new SystemTabView(p, m), v => _systemTab = new MenuTab(v, (_theatre, _ => Pointed.Row)));
        _world.Model = new WorldModel(_menu);
        Visible = true;
        Activate();
        ShowMenus();
    }

    /// <summary>A tab's view on a model: made the first time, for the menu to put where it goes, and after that given the new model.</summary>
    /// <param name="hold">What it's put in, or null for nothing.</param>
    private T Show<T, TModel>(string screen, T? view, TModel model, Func<PluginSet, TModel, T> make, Func<T, Control>? hold = null) where T : Control, IPauseTab<TModel>
    {
        if (view is not null)
            ((IPauseTab<TModel>)view).Model = model;
        else
        {
            view = make(_plugins, model);
            _frame.Host(screen, hold?.Invoke(view) ?? view);
        }
        return view;
    }

    /// <summary>
    /// Draws the menu as the core's tick left it: shown as it opens and hidden once it has closed, the Party tab's window as
    /// it stands, swapped after a battle, and how opaque it is, which tab steps and takes the mouse, and the journal.
    /// </summary>
    public void Sync()
    {
        if (!_menu.IsOpen)
        {
            if (Visible)
                Close();
            return;
        }
        if (!Visible)
            Open();
        var view = _view!;
        if (!ReferenceEquals(view.Window, _menu.Window))
            view.Window = _menu.Window;
        view.WindowAlpha = _menu.WindowAlpha;
        Activate();
        Redraw();
    }

    /// <summary>The menu has closed: nothing of it is drawn.</summary>
    private void Close()
    {
        Visible = false;
        Snapshot = null;
        _journal.Model = JournalModel.None;
        _world.Model = WorldModel.None;
        _theatre.Model = TheatreModel.None;
        _over.Show(null);
        _view?.ProcessMode = ProcessModeEnum.Disabled;
        _system?.ProcessMode = ProcessModeEnum.Disabled;
    }

    /// <summary>Draws the tabs again, after a press.</summary>
    public void Redraw()
    {
        _view?.QueueRedraw();
        _system?.QueueRedraw();
        ShowMenus();
    }

    /// <summary>The menus over the tabs as the core has them: the Theatre's page, the journal, and what's up over whatever tab.</summary>
    private void ShowMenus()
    {
        if (!Visible)
            return;
        if (_menu.System.Theatre is { } theatre && ((TheatreModel)_theatre.Model).Theatre != theatre)
            _theatre.Model = new TheatreModel(theatre);
        _systemTab?.Catch();
        if (((JournalModel)_journal.Model).Journal != _menu.World.Journal)
            _journal.Model = _menu.World.Journal is { } journal ? new JournalModel(journal) : JournalModel.None;
        _journalPage.Catch();
        _over.Show(_menu.Popup);
    }

    /// <summary>Only the tab showing processes, and takes the mouse.</summary>
    private void Activate()
    {
        foreach (var (view, tab) in new (IPauseTab, PauseTab)[] { (_systemTab!, PauseTab.System), (_view!, PauseTab.Party), (_worldTab, PauseTab.World) })
            view.Activate(_menu.Tab == tab);
    }
}
