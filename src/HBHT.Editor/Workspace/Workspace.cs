using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The records that are open, in tabs that split side by side and tear off into windows (docs/systems/editor.md#the-workspace). What's open where is
/// <see cref="Layout"/>'s; this keeps Godot's controls and windows to it, turns what's done to the tabs into changes of it, and brings the tabs in sight up to the editor's
/// state.
/// </summary>
public partial class Workspace : MarginContainer
{
    private readonly Dictionary<TabGroup, TabGroupView> _groups = [];
    private readonly Dictionary<LayoutTab, RecordTab> _views = [];
    private readonly Dictionary<LayoutWindow, WorkspaceWindow> _windows = [];
    // Each window's tree as it was last made, so that it's made again only where that has changed.
    private readonly Dictionary<LayoutWindow, string> _shapes = [];
    private readonly Dictionary<LayoutWindow, Rect2I> _places = [];
    private readonly RecordHistory _history = new();
    // The page that tabs opened from the list start on: the one last picked.
    private int _page;
    private string _intro = "";
    private (LayoutTab Tab, TabGroupView? Over)? _drag;

    public Workspace()
    {
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        Typed.Changed += (record, by) =>
        {
            foreach (var (tab, view) in _views.Where(v => v.Key.Record == record).ToList())
            {
                // One that's being typed in stays.
                if (Typed.Of(record) is not null && !tab.IsKept)
                {
                    Layout.Keep(tab);
                    Arrange();
                }
                view.LineChanged();
            }
        };
    }

    public override void _Ready()
    {
        GetWindow().FocusEntered += () => Use(Layout.Main);
        Arrange();
    }

    public WorkspaceLayout Layout { get; } = new();

    /// <summary>What's open, or null while nothing is.</summary>
    public EditorState? State { get; private set; }

    /// <summary>What's typed as JSON and not applied, whatever tabs are open.</summary>
    public TypedJson Typed { get; } = new();

    /// <summary>What's typed in forms and not the records' yet. Once what's being typed is taken (<see cref="CommitTyping"/>), it's what was refused.</summary>
    public TypedFields TypedFields { get; } = new();

    /// <summary>The tab in front that was last used, or null.</summary>
    public RecordTab? Active => Layout.ActiveTab is { } tab ? _views.GetValueOrDefault(tab) : null;

    /// <summary>The record that commands are about, the active tab's.</summary>
    public RecordId? Record => Layout.ActiveTab?.Record;

    /// <summary>The record commands are about, or the tab it's in, is another.</summary>
    public event Action? RecordChanged;

    /// <summary>Undo, or with false redo, was pressed where there's nothing of its own to undo, so it's the mod's that's meant.</summary>
    public event Action<bool>? UndoPressed;

    /// <summary>A key was pressed in a window torn off, for the main window's menus.</summary>
    public event Action<InputEventKey>? KeyPressed;

    /// <summary>Something to say along the bottom of the main window.</summary>
    public event Action<string>? Said;

    public void PressUndo(bool undo) => UndoPressed?.Invoke(undo);

    /// <summary>One of the menus' commands was asked for on a page.</summary>
    internal event Action<ModBar.Command>? CommandPressed;

    internal void Press(ModBar.Command command) => CommandPressed?.Invoke(command);

    /// <summary>A tab's record is to be renamed.</summary>
    public event Action<RecordId>? RenamePressed;

    /// <summary>The game is to be played from a spot on a map, or with none from where the editor's stands, and with a menu that comes up at once or none.</summary>
    internal event Action<Core.Playtest.PlaytestSpot?, RecordId?>? PlayPressed;

    /// <summary>Plays from a spot, or a menu, once what's being typed or nudged is taken.</summary>
    internal void Play(Core.Playtest.PlaytestSpot? spot, RecordId? opens = null)
    {
        CommitTyping();
        PlayPressed?.Invoke(spot, opens);
    }

    public void Say(string text) => Said?.Invoke(text);

    /// <summary>Makes what's being typed in a form, in any window, the record's, as leaving the field would: before anything that goes by what the records are, such as saving.</summary>
    public void CommitTyping()
    {
        // Those out of sight too: a window that's minimised keeps what was being typed in it.
        foreach (var script in _views.Values.SelectMany(Nodes.FindAll<ScriptView>).ToList())
            script.CommitTyping();
        foreach (var timeline in _views.Values.SelectMany(Nodes.FindAll<TimelineView>).ToList())
            timeline.CommitTyping();
        // What's typed there has no refusing, and may have been left a moment ago.
        TakeLua();
        foreach (var form in _views.Values.SelectMany(Nodes.FindAll<FormView>).ToList())
            form.CommitTyping();
        // What the arrow keys have moved on a map is as good as typed.
        foreach (var map in _views.Values.SelectMany(Nodes.FindAll<MapSetView>).ToList())
            map.FinishNudging();
    }

    /// <summary>Whether what's changing the mod now is a Lua file's own typing being taken in.</summary>
    public bool IsTakingLua => _views.Values.SelectMany(Nodes.FindAll<LuaView>).Any(l => l.IsTaking);

    /// <summary>Makes what's typed in Lua files the mod's, whether or not they're in sight.</summary>
    public void TakeLua()
    {
        foreach (var lua in _views.Values.SelectMany(Nodes.FindAll<LuaView>).ToList())
            lua.Take();
    }

    // ---- What's open -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Goes on over another state, or with null over none. The tabs stay, where their records are still there, with everything in them made afresh. With none open,
    /// <paramref name="intro"/> is said in their place.
    /// </summary>
    public void Show(EditorState? state, string intro)
    {
        if (State?.Game is { } was)
            was.Changed -= OnGame;
        foreach (var view in _views.Values)
            Free(view);
        _views.Clear();
        (State, _intro) = (state, intro);
        if (state is null)
        {
            Arrange();
            return;
        }
        if (state.Game is { } game)
            game.Changed += OnGame;
        Layout.Close(Layout.Tabs.Where(t => !IsThere(t.Record)));
        Arrange();
    }

    /// <summary>Whether there's a record or asset to open, or a map object in one.</summary>
    private bool IsThere(RecordId id) => State is { } state
        && (id.Type == RecordTypes.MapObject ? MapObjects.Json(state.Plugins, id) is not null : state.Catalog.Find(id) is not null);

    /// <summary>The session changed: what's in sight follows, and the rest once it's seen. Tabs of the records an edit changed stay from now on.</summary>
    public void Follow(SessionChange change)
    {
        if (change.Renamed is { } renamed)
            Follow(renamed);
        if (change.Event == SessionEvent.Edited)
        {
            foreach (var tab in Layout.Tabs.Where(t => !t.IsKept && change.Records.Contains(PlaceOf(t.Record))).ToList())
                Layout.Keep(tab);
        }
        foreach (var view in _views.Values)
            view.Follow();
        Arrange();
    }

    private void OnGame(GameEvent happened, Node? page)
    {
        // Once what did it is done, as it may be one of the pages.
        Callable.From(() =>
        {
            foreach (var view in _views.Values)
                view.Follow(happened, page);
        }).CallDeferred();
    }

    /// <summary>Opens a record at a field, by its setter path in it (a map object's chunk's), on the page in front where that has it, as a map has its picked object's, on a script's page, and else on its fields'.</summary>
    /// <param name="path">For a Lua file, a line's number or a function's name.</param>
    public async Task OpenAt(RecordId record, string path, OpenIn how = OpenIn.Reusable, RecordTab? from = null)
    {
        // An object that the mod has taken out of its chunk is told of by the chunk.
        if (record.Type == RecordTypes.MapObject && !IsThere(record))
            record = PlaceOf(record);
        // A script's lines are gone to where they're written, but for one the mod takes out, which only its fields have. A menu's fields are beside it.
        var at = record.Type is RecordTypes.Lua or RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook || State is { } state && ScriptView.Has(state.Session, record, path) ? PageSlot.Preview : PageSlot.Fields;
        await Open(record, how, from, at);
        if (Active is not { } tab || tab.Record != record)
            return;
        if (tab.PageAt != at && !(tab.PageAt == PageSlot.Preview && record.Type == RecordTypes.MapObject && tab.Page is MapPage))
        {
            tab.PageAt = at;
            await tab.Shown;
        }
        // Once the double-click that came here is over, as its end gives the keys to what it was on.
        if (tab.Page is { } page)
            Callable.From(() => Callable.From(() => page.PointAt(path)).CallDeferred()).CallDeferred();
    }

    /// <summary>
    /// Opens a record and shows it, in the tab that has it, else where <paramref name="how"/> says. The task completes once its page is shown.
    /// </summary>
    /// <param name="from">The tab with the link that was followed, or null for the list and the rest of the main window.</param>
    /// <param name="page">The page to open it on, or null for the one last picked. A tab that has it already stays on its own.</param>
    public Task Open(RecordId record, OpenIn how = OpenIn.Reusable, RecordTab? from = null, int? page = null)
    {
        if (State is null)
            return Task.CompletedTask;
        var was = Layout.Find(record, from?.Layout);
        var tab = Layout.Open(record, how, from?.Layout);
        if (was is null)
        {
            if (_views.TryGetValue(tab, out var view))
                view.PageAt = page ?? view.PageAt;
            else
                _views[tab] = new RecordTab(this, tab, page ?? _page);
        }
        Arrange();
        // Where the tab is in another window than what was clicked.
        if (from is not null && from.Layout.Group.Window != tab.Group.Window)
            WindowOf(tab.Group.Window).GrabFocus();
        return _views[tab].Shown;
    }

    /// <summary>Shows another record in a tab, as an object picked on its map.</summary>
    public void Pick(RecordTab tab, RecordId record)
    {
        Layout.Pick(tab.Layout, record);
        Layout.Front(tab.Layout);
        Arrange();
    }

    /// <summary>Has everything here go on with what a change renamed, or undoing gave its old ID back.</summary>
    private void Follow(NewIds renamed)
    {
        // An object that's gone into another chunk is followed by its map (MapSetView.NowCalled).
        RecordId? Now(RecordId id) => renamed.For(id) is { } now && now != id && !(id.Type == RecordTypes.MapObject && ChunkRecord.ChunkOf(id) is var chunk && (renamed.For(chunk) ?? chunk) != ChunkRecord.ChunkOf(now)) ? now : null;
        Layout.Rename(Now);
        _history.Rename(Now);
        Typed.Rename(Now);
        TypedFields.Rename(Now);
        foreach (var (was, now) in renamed.All)
        {
            if (was.Type == RecordTypes.MapObject && Now(was) is not null)
                TypedFields.Follow(ChunkRecord.ChunkOf(now), PathMoves.Renamed(RecordForm.PartOf(was), RecordForm.PartOf(now)));
        }
        State?.Spots.Rename(Now);
        foreach (var view in _views.Values)
            view.Rename(Now);
    }

    /// <summary>A copy of a Lua file is wanted in the mod.</summary>
    public event Action<RecordId>? CopyLuaPressed;

    internal void CopyLua(RecordId file) => CopyLuaPressed?.Invoke(file);

    /// <summary>Goes back (-1) or forward (1) over the records gone to.</summary>
    public void Go(int by)
    {
        // With every tab closed, back is the last one there was.
        if ((by < 0 && Record is null && _history.Current is { } last && IsThere(last) ? last : _history.Go(by, IsThere)) is not { } record)
            return;
        // From a window torn off, it opens there if no tab has it.
        _ = Open(record, OpenIn.Reusable, Layout.ActiveWindow.IsMain ? null : Active);
    }

    public bool CanGoBack => _history.Next(-1, IsThere) is not null || Record is null && _history.Current is { } last && IsThere(last);

    public bool CanGoForward => _history.Next(1, IsThere) is not null;

    /// <summary>Whether a script in sight is playing something that moves.</summary>
    public bool IsPlaying => _views.Values.Any(v => v.Page is GraphPage { Script.IsMoving: true } && v.IsInSight);

    /// <summary>Whether a record, or the chunk of one that's an object, is in a tab in sight.</summary>
    public bool IsInSight(RecordId record) => _views.Any(v => PlaceOf(v.Key.Record) == PlaceOf(record) && v.Value.IsInSight);

    /// <summary>Whether a cut-scene is in sight on a chunk, with its marks.</summary>
    public bool IsStageInSight(RecordId chunk) => _views.Values.Any(v => v.IsInSight && v.Page is GraphPage { Script.Stage: { IsStaged: true } stage } && stage.On == chunk);

    /// <summary>Whether a cinematic is in sight, on its timeline, that plays a composed shot.</summary>
    public bool IsShotInSight(RecordId shot) => _views.Values.Any(v => v.IsInSight && v.Page is TimelinePage { View: { } timeline } && timeline.Plays(shot));

    private static RecordId PlaceOf(RecordId id) => id.Type == RecordTypes.MapObject ? ChunkRecord.ChunkOf(id) : id;

    /// <summary>Completes once every tab in sight has shown what it's to.</summary>
    public async Task SettledAsync()
    {
        while (_views.Values.FirstOrDefault(v => !v.Shown.IsCompleted) is { } view)
            await view.Shown;
    }

    /// <summary>A page was picked in a tab, which the next that's opened from the list starts on.</summary>
    public void PageChosen(int page) => _page = page;

    /// <summary>Picks a page in the active tab, and for those opened from now on.</summary>
    public void ShowPage(int page)
    {
        _page = page;
        if (Active is { } active)
            active.PageAt = page;
    }

    // ---- The tabs --------------------------------------------------------------------------------------------------------

    public void Front(LayoutTab tab) => Do(() => Layout.Front(tab), tab);

    public void Keep(LayoutTab tab) => Do(() => Layout.Keep(tab), tab);

    public void Close(IEnumerable<LayoutTab> tabs)
    {
        // A line that's being written goes with its page, where a form's fields are kept.
        CommitTyping();
        Layout.Close(tabs.Where(Layout.Tabs.Contains));
        Arrange();
    }

    public void CloseActive()
    {
        if (Layout.ActiveTab is { } tab)
            Close([tab]);
    }

    /// <summary>Puts the active tab in a group of its own on a side of where it is.</summary>
    public void SplitActive(Side side)
    {
        if (Layout.ActiveTab is not { } tab)
            return;
        // Alone in its group there's nothing to leave behind, so it goes beside the next.
        Layout.Split(tab, tab.Group, side);
        Arrange();
    }

    /// <summary>Puts the active tab in a window of its own.</summary>
    public void TearOffActive()
    {
        if (Layout.ActiveTab is { } tab)
            TearOff(tab, null);
    }

    public void Next(int by)
    {
        Layout.Next(by);
        Arrange();
    }

    public void NextGroup(int by)
    {
        Layout.NextGroup(by);
        Arrange();
        WindowOf(Layout.ActiveWindow).GrabFocus();
    }

    private void TearOff(LayoutTab tab, Vector2? at)
    {
        var size = _groups.TryGetValue(tab.Group, out var view) ? (Vector2I)view.Size : new Vector2I(900, 700);
        var from = view is null ? GetWindow().Position : (Vector2I)view.GetScreenPosition();
        var window = Layout.TearOff(tab);
        if (!_windows.ContainsKey(window))
            _places[window] = new Rect2I(at is { } point ? (Vector2I)point - new Vector2I(60, 12) : from + new Vector2I(40, 40), size.Max(new Vector2I(640, 480)));
        Arrange();
    }

    /// <summary>Does something about a tab, unless it's gone by now.</summary>
    private void Do(Action act, LayoutTab tab)
    {
        if (!Layout.Tabs.Contains(tab))
            return;
        act();
        Arrange();
    }

    /// <summary>The menu of a tab that was right-clicked.</summary>
    public void ShowMenu(LayoutTab tab, TabGroupView over)
    {
        if (!Layout.Tabs.Contains(tab))
            return;
        var menu = new PopupMenu();
        var acts = new List<Action>();
        void Add(string text, Action act, bool enabled = true)
        {
            menu.AddItem(text, acts.Count);
            menu.SetItemDisabled(menu.ItemCount - 1, !enabled);
            acts.Add(act);
        }
        var alone = tab.Group.Tabs.Count == 1;
        Add("Close", () => Close([tab]));
        Add("Close the others", () => Close(tab.Group.Tabs.Where(t => t != tab)), !alone);
        Add("Close all of these", () => Close(tab.Group.Tabs));
        menu.AddSeparator();
        Add("Keep open", () => Keep(tab), !tab.IsKept);
        menu.AddSeparator();
        Add("Split right", () => Do(() => Layout.Split(tab, tab.Group, Side.Right), tab), !alone);
        Add("Split down", () => Do(() => Layout.Split(tab, tab.Group, Side.Bottom), tab), !alone);
        Add("Move to a window of its own", () => TearOff(tab, null), tab.Group.Window.IsMain || tab.Group.Window.Tabs.Count() > 1);
        if (!tab.Group.Window.IsMain)
            Add("Move to the main window", () => Do(() => Layout.Move(tab, Layout.Main.Active), tab));
        menu.AddSeparator();
        Add("Rename…", () => RenamePressed?.Invoke(tab.Record), State is { } state && RecordRename.IsFor(state.Session, tab.Record));
        Add("Copy the ID", () => DisplayServer.ClipboardSet(tab.Record.ToString()));
        menu.IdPressed += id => Callable.From(acts[(int)id]).CallDeferred();
        menu.PopupHide += menu.QueueFree;
        over.AddChild(menu);
        menu.Position = (Vector2I)(over.GetScreenPosition() + over.GetLocalMousePosition());
        menu.Popup();
    }

    // ---- Dragging --------------------------------------------------------------------------------------------------------

    /// <summary>Shows where a tab that's being dragged would go, with the mouse at a point of the screen.</summary>
    public void Drag(LayoutTab tab, Vector2 at)
    {
        var (group, spot) = Under(at);
        if (_drag?.Over is { } before && before != group && IsInstanceValid(before))
            before.Shade(null);
        if (_drag is null)
            Said?.Invoke("Let go over a tab, a group or a side of one to move it there, or outside the window to give it a window of its own. Escape leaves it.");
        _drag = (tab, group);
        var link = group is null || LinkAt(at, tab.Record) is null && MapAt(at, tab) is null ? null : group;
        if (link is not null)
            Said?.Invoke(LinkAt(at, tab.Record) is not null ? "Let go to name the tab's record here." : "Let go to put the tab's record on the map here.");
        group?.Shade(link is null && CanDrop(tab, group, spot) ? spot : null);
    }

    /// <summary>Puts a tab where it's let go: among others, on a side of a group, or outside every window, in one of its own.</summary>
    public void Drop(LayoutTab tab, Vector2 at)
    {
        if (!EndDrag() || !Layout.Tabs.Contains(tab))
            return;
        if (LinkAt(at, tab.Record) is { } link)
        {
            link.Drop(tab.Record);
            return;
        }
        var (group, spot) = Under(at);
        if (MapAt(at, tab) is { } map)
        {
            map.DropAt(at - map.GetWindow().Position - map.Seen.Position, tab.Record);
            return;
        }
        if (group is null)
        {
            // Let go over the rest of a window of ours, such as the list, it stays where it was.
            if (WindowAt(at) is null)
                TearOff(tab, at);
            return;
        }
        if (!CanDrop(tab, group, spot))
            return;
        if (spot!.Side is { } side)
            Layout.Split(tab, group.Group, side);
        else
            Layout.Move(tab, group.Group, spot.At ?? int.MaxValue);
        Arrange();
    }

    private static bool CanDrop(LayoutTab tab, TabGroupView group, DropSpot? spot) =>
        spot is not null && !(tab.Group == group.Group && (spot.Side is null && spot.At is null || group.Group.Tabs.Count == 1));

    /// <summary>Leaves off dragging, and returns whether a tab was being.</summary>
    private bool EndDrag()
    {
        var was = _drag is not null;
        foreach (var group in _groups.Values)
            group.Shade(null);
        _drag = null;
        if (was)
            Said?.Invoke("");
        return was;
    }

    /// <summary>The group at a point of the screen, in whichever window is in front there, and where in it that is.</summary>
    private (TabGroupView? Group, DropSpot? Spot) Under(Vector2 at)
    {
        if (WindowAt(at) is not { } window)
            return (null, null);
        foreach (var group in WindowLayout(window)?.Root.Groups ?? [])
        {
            if (_groups.GetValueOrDefault(group) is { } view && view.SpotAt(at - window.Position) is { } spot)
                return (view, spot);
        }
        return (null, null);
    }

    /// <summary>The link of a form at a point on the screen that takes a record, or null.</summary>
    private RecordButton? LinkAt(Vector2 at, RecordId record) => WindowAt(at) is not { } window ? null
        : _views.Values.Where(v => v.IsInSight && v.GetWindow() == window).SelectMany(Nodes.FindAll<FormView>).Select(f => f.LinkAt(at - window.Position, record)).FirstOrDefault(l => l is not null);

    /// <summary>The map at a point on the screen that a tab's record can be put on, or null: not at its edges, where the tab splits its group, nor in the tab's own.</summary>
    private MapSetView? MapAt(Vector2 at, LayoutTab tab) => WindowAt(at) is not { } window ? null
        : _views.Where(v => v.Key != tab && v.Value.IsInSight && v.Value.GetWindow() == window).SelectMany(v => Nodes.FindAll<MapSetView>(v.Value))
            .FirstOrDefault(m => m.IsVisibleInTree() && m.Seen.Grow(-Math.Min(60, m.Seen.Size.X / 8)).HasPoint(at - window.Position) && m.TakesRecord(tab.Record) is null);

    /// <summary>Has a record put on a map: the one that's in sight, else one that's opened beside, of the chunk that was last looked at or where a new game starts. It's put where it's clicked there.</summary>
    public async Task PutOnMapAsync(RecordId record, RecordTab from)
    {
        var tab = _views.Values.FirstOrDefault(v => v != from && v.IsInSight && v.Page is MapPage);
        if (tab is null)
        {
            var chunk = _history.Last(r => r.Type is RecordTypes.Chunk or RecordTypes.MapObject && IsThere(r)) ?? (State is { } state ? MapPlaces.Start(state.Plugins)?.Chunk : null);
            if (chunk is null)
                return;
            await Open(chunk.Value, OpenIn.Beside, from, PageSlot.Preview);
            tab = _views.Values.FirstOrDefault(v => v != from && v.IsInSight && v.Page is MapPage);
        }
        if (tab is null)
            return;
        await tab.Shown;
        (tab.Page as MapPage)?.View.Put(record);
    }

    private Window? WindowAt(Vector2 at)
    {
        var id = DisplayServer.GetWindowAtScreenPosition((Vector2I)at);
        return id < 0 ? null : Layout.Windows.Select(WindowOf).FirstOrDefault(w => w.GetWindowId() == id);
    }

    private LayoutWindow? WindowLayout(Window window) => Layout.Windows.FirstOrDefault(w => WindowOf(w) == window);

    // ---- The windows -----------------------------------------------------------------------------------------------------

    private Window WindowOf(LayoutWindow window) => window.IsMain ? GetWindow() : _windows[window];

    /// <summary>The window in use, for a question to come up over: the one with the keys, else the main one.</summary>
    public Window WindowInUse => _windows.Values.FirstOrDefault(w => w.HasFocus() || HasFocusWithin(w)) ?? GetWindow();

    // A menu or a question of its own has the keys.
    private static bool HasFocusWithin(Node node) => node.GetChildren().Any(c => c is Window { Visible: true } window && window.HasFocus() || HasFocusWithin(c));

    /// <summary>Takes a mouse click or key in one of the windows before its controls do. Returns whether it's been dealt with.</summary>
    public bool TakeInput(InputEvent e, Window window)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton1 } or InputEventKey { Pressed: true, AltPressed: true, CtrlPressed: false, Keycode: Key.Left }:
                Go(-1);
                return true;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Xbutton2 } or InputEventKey { Pressed: true, AltPressed: true, CtrlPressed: false, Keycode: Key.Right }:
                Go(1);
                return true;
            case InputEventKey { Pressed: true, Keycode: Key.Escape } when _drag is not null:
                EndDrag();
                foreach (var view in _groups.Values)
                    view.StopDragging();
                return true;
            case InputEventMouseButton { Pressed: true } press:
                // Working in a group makes it the active one.
                foreach (var group in WindowLayout(window)?.Root.Groups ?? [])
                {
                    if (group != Layout.ActiveGroup && _groups.GetValueOrDefault(group) is { } view && view.GetGlobalRect().HasPoint(press.Position))
                    {
                        Layout.Activate(group);
                        Arrange();
                        break;
                    }
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>Takes a key that nothing in a window torn off did.</summary>
    internal void PressKey(InputEventKey key, LayoutWindow window)
    {
        Use(window);
        KeyPressed?.Invoke(key);
    }

    /// <summary>Makes a window the one commands are about, as it comes to the front.</summary>
    internal void Use(LayoutWindow window)
    {
        if (Layout.ActiveWindow == window || !Layout.Windows.Contains(window))
            return;
        Layout.Activate(window.Active);
        Arrange();
    }

    /// <summary>A window torn off was closed, and its tabs with it. What was typed in them is kept.</summary>
    internal void CloseWindow(LayoutWindow window) => Close(window.Tabs);

    /// <summary>A window was minimised or brought back, so what's in it is out of sight or in it again.</summary>
    internal void SightChanged()
    {
        foreach (var view in _views.Values)
            view.CatchUp();
    }

    private Window.ModeEnum _mode;

    public override void _Process(double delta)
    {
        // Godot doesn't say when a window is minimised.
        if (GetWindow().Mode is var mode && mode != _mode)
        {
            _mode = mode;
            SightChanged();
        }
    }

    // ---- Keeping Godot to the layout -------------------------------------------------------------------------------------

    /// <summary>Makes the windows, the splits and the tabs what the layout says, and shows the tabs in front.</summary>
    private void Arrange()
    {
        if (!IsInsideTree())
            return;
        foreach (var gone in _views.Keys.Except(Layout.Tabs).ToList())
        {
            _views.Remove(gone, out var view);
            Free(view!);
        }
        foreach (var window in Layout.Windows.Where(w => !w.IsMain && !_windows.ContainsKey(w)).ToList())
        {
            var made = _windows[window] = new WorkspaceWindow(this, window);
            if (_places.Remove(window, out var place))
                made.Place(place);
            AddChild(made);
            made.Show();
        }
        var changed = Layout.Windows.Where(w => _shapes.GetValueOrDefault(w) != ShapeOf(w.Root)).ToList();
        // Everything out first, as a group may go from one window to another.
        foreach (var window in changed)
        {
            foreach (var group in window.Root.Groups)
            {
                if (_groups.TryGetValue(group, out var view))
                    TabGroupView.Detach(view);
            }
        }
        foreach (var window in changed)
        {
            var host = HostOf(window);
            foreach (var old in host.GetChildren().OfType<SplitContainer>().ToList())
            {
                foreach (var view in Nodes.FindAll<TabGroupView>(old).ToList())
                    TabGroupView.Detach(view);
                host.RemoveChild(old);
                old.QueueFree();
            }
            host.AddChild(Make(window.Root));
            _shapes[window] = ShapeOf(window.Root);
        }
        var several = Layout.Windows.Sum(w => w.Root.Groups.Count()) > 1;
        foreach (var group in Layout.Windows.SelectMany(w => w.Root.Groups).ToList())
        {
            var front = group.Front is { } tab ? _views.TryGetValue(tab, out var made) ? made : _views[tab] = new RecordTab(this, tab, PageSlot.Preview) : null;
            _groups[group].Show(NameOf, State is null ? null : front, !several || group == Layout.ActiveGroup, _intro);
        }
        foreach (var gone in _groups.Keys.Except(Layout.Windows.SelectMany(w => w.Root.Groups)).ToList())
        {
            _groups.Remove(gone, out var view);
            view!.GetParent()?.RemoveChild(view);
            view.QueueFree();
        }
        foreach (var gone in _windows.Keys.Except(Layout.Windows).ToList())
        {
            _windows.Remove(gone, out var window);
            _shapes.Remove(gone);
            window!.Hide();
            window.QueueFree();
        }
        foreach (var (layout, window) in _windows)
            window.Title = $"{(layout.Active.Front is { } front ? NameOf(front).Title : "")} - {(State?.Session.Mod is { } mod ? $"{mod.Manifest.Name} - " : "")}HBHT Editor";
        foreach (var view in _views.Values)
            view.CatchUp();
        if (Record is { } record)
            _history.Visit(record);
        RecordChanged?.Invoke();
    }

    private Container HostOf(LayoutWindow window) => window.IsMain ? this : _windows[window].Host;

    private (string Title, string Tooltip) NameOf(LayoutTab tab)
    {
        if (State is not { Catalog: var catalog })
            return (tab.Record.ToString(), "");
        var title = RecordTab.TitleOf(catalog, tab.Record);
        // A copy of a record has its name, as two commoners do.
        if (Layout.Tabs.Any(t => t != tab && t.Record != tab.Record && t.Record.Type == tab.Record.Type && RecordTab.TitleOf(catalog, t.Record) == title))
            title = $"{tab.Record.ShortName} · {title}";
        return (title, $"{tab.Record}\n{(tab.Record.Type == RecordTypes.MapObject ? "" : catalog.Find(tab.Record)?.Summary)}".Trim());
    }

    private static string ShapeOf(LayoutNode node) => node switch
    {
        LayoutSplit split => $"({(split.IsStacked ? "-" : "|")} {string.Join(' ', split.Children.Select(ShapeOf))})",
        _ => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(node).ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private Control Make(LayoutNode node)
    {
        if (node is TabGroup group)
        {
            if (!_groups.TryGetValue(group, out var view))
                view = _groups[group] = new TabGroupView(this, group);
            TabGroupView.Detach(view);
            view.SizeFlagsStretchRatio = 1;
            return view;
        }
        var split = (LayoutSplit)node;
        SplitContainer made = split.IsStacked ? new VSplitContainer() : new HSplitContainer();
        (made.SizeFlagsHorizontal, made.SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        for (var i = 0; i < split.Children.Count; i++)
        {
            var child = Make(split.Children[i]);
            child.SizeFlagsStretchRatio = (float)split.Shares[i];
            made.AddChild(child);
        }
        // The room is shared by ratios, so it's shared as well once the window is another size. A drag is told in pixels, which are put back into those.
        made.DragEnded += () => Callable.From(() =>
        {
            if (!IsInstanceValid(made) || made.IsQueuedForDeletion())
                return;
            var children = made.GetChildren().OfType<Control>().ToList();
            var sizes = children.Select(c => (double)(split.IsStacked ? c.Size.Y : c.Size.X)).ToList();
            if (sizes.Count != split.Children.Count)
                return;
            Layout.SetShares(split, [.. sizes.Select(s => s / sizes.Sum())]);
            for (var i = 0; i < children.Count; i++)
                children[i].SizeFlagsStretchRatio = (float)split.Shares[i];
            made.SplitOffsets = new int[made.SplitOffsets.Length];
        }).CallDeferred();
        return made;
    }

    private static void Free(RecordTab view)
    {
        view.GetParent()?.RemoveChild(view);
        view.QueueFree();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete)
            return;
        // One that was never in front isn't in the tree, so nothing else frees it.
        foreach (var view in _views.Values.Where(v => IsInstanceValid(v) && v.GetParent() is null))
            view.Free();
    }

    // ---- From one day to the next ----------------------------------------------------------------------------------------

    /// <summary>The layout to keep, or null with nothing open.</summary>
    public SavedWorkspace? Save() => Layout.Save(w => _windows.TryGetValue(w, out var window) ? [window.Position.X, window.Position.Y, window.Size.X, window.Size.Y] : null);

    /// <summary>Opens what was open, where it was. Windows come back on a screen that's there.</summary>
    public void Restore(SavedWorkspace saved)
    {
        Layout.Restore(saved, IsThere, (window, at) =>
        {
            if (!window.IsMain)
                _places[window] = at is [var x, var y, var width, var height] ? new Rect2I(x, y, width, height) : new Rect2I(GetWindow().Position + new Vector2I(40, 40), new Vector2I(900, 700));
        });
        Arrange();
    }
}
