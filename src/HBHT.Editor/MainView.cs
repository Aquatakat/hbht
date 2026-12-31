using HBHT.Core.Playtest;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The main window (docs/systems/editor.md#the-window): the menus, the list of records, the workspace they open in, and the panels about the whole mod. What's
/// open is a mod over the plugins it needs, or everything installed (ADR 0010). Opening, saving and undoing are in MainView.Mod.cs, and playing it in MainView.Play.cs.
/// </summary>
/// <remarks>
/// It reads plugins only. Its one use of the ROM is running the importer, through the import page
/// (<see cref="ImportPage"/>), which is also the game's first run (ADR 0001, ADR 0012).
/// </remarks>
public partial class MainView : Control
{
    private readonly ModBar _bar = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly RecordList _list = new();
    private readonly Dock _dock = new();
    private readonly Pictures _pictures = new() { Name = "Pictures" };
    private readonly Label _message = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Pass, Modulate = new Color(1, 1, 1, 0.8f) };

    private EditorState? _state;
    private string _pluginsDirectory = DataPaths.Plugins;
    private int _generation;

    /// <summary>What was said last along the bottom, for a script that drives the editor.</summary>
    internal string LastSaid => _message.Text;

    public override void _Ready()
    {
        // Before the list, which looks for it as it comes into the tree.
        _pictures.IsBusy = IsBusy;
        AddChild(_pictures);
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "top", "right", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 4);
        AddChild(margin);
        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 4);
        margin.AddChild(root);
        root.AddChild(_bar);

        // The list keeps its width as the window's changes, and the panels their height.
        var split = new HSplitContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SplitOffsets = [420] };
        split.AddChild(_list);
        var right = new VSplitContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SplitOffsets = [-240] };
        right.AddChild(Workspace);
        right.AddChild(_dock);
        split.AddChild(right);
        root.AddChild(split);
        _message.Name = "Said";
        var line = new HBoxContainer();
        _message.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        line.AddChild(_message);
        line.AddChild(_both);
        root.AddChild(line);

        _bar.Chosen += Choose;
        GetWindow().FilesDropped += OnFilesDropped;
        _both.Pressed += AskOfBoth;
        _list.Opened += (id, how) => _ = Report(Workspace.Open(id, how));
        _list.NewPressed += (type, from) => NewRecord(type, from);
        _list.CanRename = id => _state is { } state && RecordRename.IsFor(state.Session, id);
        _list.RenamePressed += Rename;
        _list.ChoicesChanged += KeepListChoices;
        Workspace.RecordChanged += OnRecordChanged;
        Workspace.Said += Say;
        Workspace.UndoPressed += undo => Choose(undo ? ModBar.Command.Undo : ModBar.Command.Redo);
        Workspace.CommandPressed += Choose;
        Workspace.RenamePressed += Rename;
        Workspace.CopyLuaPressed += file => NewLua(file);
        Workspace.KeyPressed += key => _bar.Press(key);
        Workspace.PlayPressed += (spot, opens) => _ = Report(PlayAsync(spot is null ? PlayFrom.Game : PlayFrom.Spot, spot, opens));
        _dock.Play.Opened += id => _ = Report(Workspace.Open(id));
        _ = BackgroundTask.Report(Task.Run(PlaytestFolder.Sweep));
        _dock.Closed += () => OpenPanel(null);
        _dock.Problems.Opened += (id, path) => _ = Report(path is null ? Workspace.Open(id) : Workspace.OpenAt(id, path));
        _dock.Changes.Opened += (id, path) => _ = Report(path is null ? Workspace.Open(id) : Workspace.OpenAt(id, path));
        _dock.Details.ProblemsPressed += () => OpenPanel(ModBar.Command.Problems);
        _dock.Changes.SetBackPressed += (id, path) => _ = Report(SetBackAsync(id, path));
    }

    /// <summary>The records that are open.</summary>
    public Workspace Workspace { get; } = new();

    /// <summary>
    /// The game's sky lights the previews' lit display lists, as the runtime's sky lights trek's,
    /// worked out again each frame for its time of day, which a script played here can move on. The scenery stays untinted and
    /// unfogged.
    /// </summary>
    public override void _Process(double delta)
    {
        LookAtFiles(delta);
        LookAtGame(delta);
        if (_state?.Game?.Sky is not { } sky)
            return;
        sky.Apply();
        N64Material.SetSkyLight(sky);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn)
            OnFocusIn();
        if (what == NotificationPredelete)
            _state?.Dispose();
    }

    /// <summary>Whether whoever's here is in the middle of something: holding a key or a button, as while dragging, or watching a script play.</summary>
    private bool IsBusy() => Input.IsAnythingPressed() && !PictureGrid.IsScrolling || Workspace.IsPlaying;

    private Task Report(Task task) => BackgroundTask.Report(task, e => Say(e.Message));

    /// <summary>Says something along the bottom of the window, until something else is said.</summary>
    private void Say(string text)
    {
        _message.Text = text.Replace("\n", "  ·  ", StringComparison.Ordinal);
        _message.TooltipText = text;
    }

    private void OnRecordChanged()
    {
        _list.Select(Workspace.Record);
        ShowBar();
    }

    private void OpenPanel(ModBar.Command? panel)
    {
        _dock.Open = panel;
        ShowBar();
    }

    public override void _Input(InputEvent e)
    {
        if (IsVisibleInTree() && Workspace.TakeInput(e, GetWindow()))
            GetViewport().SetInputAsHandled();
    }

    /// <summary>The keys the menus don't hear themselves, and those that pick a tab's page.</summary>
    public override void _ShortcutInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } key && IsVisibleInTree() && _bar.Press(key))
            GetViewport().SetInputAsHandled();
    }

    // ---- For scripts -----------------------------------------------------------------------------------------------------

    /// <summary>Opens a record in the tab browsing goes on in. The task completes when it's shown.</summary>
    public Task OpenAsync(RecordId id) => Workspace.Open(id);

    /// <summary>Covers the window with pictures of scenes, actors, images and textures, and returns what they're in once they've all come (<c>--sheet</c>).</summary>
    public async Task<Control?> ShowSheetAsync(IReadOnlyList<RecordId> ids)
    {
        if (_state is not { } state)
            return null;
        var uses = await Task.Run(() => ids.Select(AssetUses.Of(state.Catalog).For).ToList());
        var over = new ColorRect { Color = new Color(0.16f, 0.17f, 0.19f) };
        AddChild(over);
        over.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var grid = new PictureGrid();
        over.AddChild(grid);
        grid.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        grid.Show([.. ids.Select((id, i) => new PictureCell(id, id.ShortName, uses[i]))]);
        while (!_pictures.Has(ids, grid.PictureSize))
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        grid.SetAnchorsPreset(LayoutPreset.TopLeft);
        grid.Size = new Vector2(grid.Size.X, Math.Min(grid.Size.Y, grid.Tall));
        return grid;
    }

    /// <summary>Opens the question of what else to call the open record, with a name typed in it, and returns its window (<c>--rename</c>).</summary>
    public Window? StartRename(string typed)
    {
        if (Workspace.Record is not { } record)
            return null;
        Rename(record);
        return ModDialogs.Type(typed);
    }

    /// <summary>The page in front of the active tab, where it's one of this kind.</summary>
    public T? Page<T>() where T : RecordPage => Workspace.Active?.Page as T;

    /// <summary>Shows the Preview, Fields, JSON, Used by or Atlas page, or the panel of changes, of problems or about the mod (<c>--tab</c>).</summary>
    public void SelectTab(string tab)
    {
        tab = tab.ToLowerInvariant();
        if (tab is "problems" or "changes" or "mod")
            OpenPanel(tab switch { "problems" => ModBar.Command.Problems, "changes" => ModBar.Command.Changes, _ => ModBar.Command.Details });
        else
            Workspace.ShowPage(Math.Max(0, PageSlot.All.ToList().FindIndex(s => s.Option == tab)));
    }

    /// <summary>Loads a checkpoint's game, for scripts (<c>--checkpoint</c>).</summary>
    public void LoadCheckpoint(string path) => _state?.Game?.LoadCheckpoint(path);

    /// <summary>Loads a save's game, for scripts (<c>--save</c>).</summary>
    public void LoadSave(string path) => _state?.Game?.LoadSave(path);

    /// <summary>Plays the script on the preview, if it's showing one, for a number of moves (<c>--play</c>).</summary>
    public void PlayScript(int moves) => Page<GraphPage>()?.Script?.PlayFromStart(moves);

    /// <summary>
    /// Sets how the preview's UI screen is shown, if it has one: a script's conversation box, a menu or the
    /// Party tab (<c>--zoom</c>, <c>--ui-filter</c>, <c>--aspect</c>, <c>--menu-style</c>, <c>--ui-lines</c>).
    /// </summary>
    public void SetUiScreen(int? zoom, HBHT.Core.Ui.UiFilter? filter, bool? wide, RecordId? style, int? lines)
    {
        Page<GraphPage>()?.Script?.ScreenOptions.Set(zoom, filter, wide, style, lines);
        Page<MenuPage>()?.ScreenOptions.Set(zoom, filter, wide, style, lines);
        foreach (var window in MenuWindows)
            window.SetScreen(zoom, filter, wide, style, lines);
    }

    /// <summary>The window of the pause menu on the preview: the Party tab itself, a trainer's, or the barter window a loot table's roll, a shop or a container opened.</summary>
    private IEnumerable<MenuWindowPanel> MenuWindows => new MenuWindowPanel?[]
    {
        Page<PanelPage>()?.Content switch
        {
            MenuWindowPanel window => window,
            CharacterPanel character => character.Window,
            LootPanel loot => loot.Window,
            ShopPanel shop => shop.Window,
            _ => null,
        },
        Page<MapPage>()?.View.LootWindow,
    }.OfType<MenuWindowPanel>();

    /// <summary>
    /// Rolls the loot table, or opens the container picked on the map, in the loot window, if the preview
    /// shows one (<c>--roll</c>).
    /// </summary>
    public void Roll()
    {
        (Page<PanelPage>()?.Content as LootPanel)?.Roll();
        Page<MapPage>()?.View.Roll();
    }

    /// <summary>Shows a member, list, row and the details on the Party tab, if it's showing (<c>--member</c>, <c>--list</c>, <c>--row</c>, <c>--details</c>).</summary>
    public void ShowPartyTab(int? member, HBHT.Core.Ui.PartyList? list, int? row, bool? details) =>
        (Page<PanelPage>()?.Content as PartyTabPanel)?.Show(member, list, row, details);

    /// <summary>Presses buttons on the window the preview shows, if any (<c>--press</c>).</summary>
    public void PressWindow(IEnumerable<string> buttons)
    {
        foreach (var window in MenuWindows)
            window.Press(buttons);
    }
}
