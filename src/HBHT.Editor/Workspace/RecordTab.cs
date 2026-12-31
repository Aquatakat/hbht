using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// What a tab shows: a record's line, and its pages (<see cref="PageSlot"/>), each made when it's first looked at and left where it was while another is. In sight it keeps
/// up with the editor's state; out of sight it only notes what no longer holds, and does nothing else until it's seen.
/// </summary>
public partial class RecordTab : VBoxContainer
{
    private static readonly Color Dim = new(1, 1, 1, 0.6f);

    /// <summary>A page that's been made, and the last it was asked to show.</summary>
    private sealed class Made(RecordPage page)
    {
        public RecordPage Page => page;
        public Showing? Showing { get; set; }
        public bool IsStale { get; set; }
        /// <summary>What it shows is called now, where that isn't what it was shown as.</summary>
        public RecordId? Now { get; set; }
        public Label? Failure { get; set; }
        // What its viewports did before they were stopped, as it's out of sight.
        public List<(SubViewport Viewport, SubViewport.UpdateMode Mode, Viewport.Msaa Msaa)>? Stopped { get; set; }
    }

    private readonly Workspace _workspace;
    private readonly Label _line = new() { ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
    private readonly Label _by = new() { MouseFilter = MouseFilterEnum.Pass, Modulate = Dim };
    private readonly TabBar _strip = new() { ClipTabs = true };
    private readonly Control _place = new() { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
    private readonly Dictionary<PageKind, Made> _made = [];
    private Made? _front;
    private bool _wasInSight;
    private bool _filling;

    public RecordTab(Workspace workspace, LayoutTab layout, int page)
    {
        (_workspace, Layout) = (workspace, layout);
        (SizeFlagsHorizontal, SizeFlagsVertical) = (SizeFlags.ExpandFill, SizeFlags.ExpandFill);
        AddThemeConstantOverride("separation", 4);
        var line = new HBoxContainer { CustomMinimumSize = new Vector2(0, 22) };
        line.AddThemeConstantOverride("separation", 12);
        line.AddChild(_line);
        line.AddChild(_by);
        AddChild(line);
        foreach (var slot in PageSlot.All)
            _strip.AddTab(slot.Title);
        _strip.CurrentTab = page;
        _strip.TabChanged += _ =>
        {
            if (_filling)
                return;
            CatchUp();
            _workspace.PageChosen(_strip.CurrentTab);
        };
        AddChild(_strip);
        AddChild(_place);
        VisibilityChanged += CatchUp;
    }

    // ---- What pages use --------------------------------------------------------------------------------------------------

    public EditorState State => _workspace.State!;

    /// <summary>The record it shows.</summary>
    public RecordId Record => Layout.Record;

    /// <summary>What's typed as JSON and not applied, the window's, as it outlives the tab.</summary>
    public TypedJson Typed => _workspace.Typed;

    /// <summary>What's typed in forms and not the records' yet, the window's likewise.</summary>
    public TypedFields TypedFields => _workspace.TypedFields;

    /// <summary>
    /// Opens a record, as a link does: in the tab that has it, else in the window's reusable one on its preview, or with Ctrl held, beside this one.
    /// </summary>
    /// <param name="page">The page to open it on (<see cref="PageSlot"/>).</param>
    public void Open(RecordId record, int page = PageSlot.Preview) =>
        _workspace.Open(record, Input.IsKeyPressed(Key.Ctrl) ? OpenIn.Beside : OpenIn.Reusable, this, page);

    /// <summary>Opens a record at a field, as the list of changes does, or a Lua file at a line or a function: beside this one with Ctrl held.</summary>
    public void OpenAt(RecordId record, string path) => _ = BackgroundTask.Report(_workspace.OpenAt(record, path, Input.IsKeyPressed(Key.Ctrl) ? OpenIn.Beside : OpenIn.Reusable, this), e => Say(e.Message));

    /// <summary>What's open now, or null while nothing is: for what's done once this may be over.</summary>
    public EditorState? StateNow => _workspace.State;

    /// <summary>Has the tab stay, as something's typed in it.</summary>
    public void Keep()
    {
        if (!Layout.IsKept)
            _workspace.Keep(Layout);
    }

    /// <summary>Asks for a copy of a Lua file in the mod.</summary>
    internal void CopyLua(RecordId file) => _workspace.CopyLua(file);

    /// <summary>Says something along the bottom of the main window.</summary>
    public void Say(string text) => _workspace.Say(text);

    /// <summary>Does one of the menus' commands, as a page that can't be used without a mod asks for one.</summary>
    internal void Press(ModBar.Command command) => _workspace.Press(command);

    /// <summary>Plays the game from a spot on a map.</summary>
    internal void Play(Core.Playtest.PlaytestSpot spot) => _workspace.Play(spot);

    /// <summary>Plays the game from where the editor's stands, with a menu of the mod's own coming up at once.</summary>
    internal void PlayMenu(RecordId menu) => _workspace.Play(null, menu);

    /// <summary>Whether a record is open, in this tab or another.</summary>
    public bool IsOpen(RecordId record) => _workspace.Layout.Find(record) is not null;

    /// <summary>Has the tab's record put on a map, the one in sight or one opened beside this.</summary>
    public Task PutOnMapAsync() => _workspace.PutOnMapAsync(Record, this);

    /// <summary>Shows another record in this tab, as an object picked on its map, or with null goes back to what it was opened for.</summary>
    public void Pick(RecordId? record) => _workspace.Pick(this, record ?? Layout.Home);

    // ---- The tab ---------------------------------------------------------------------------------------------------------

    public LayoutTab Layout { get; }

    /// <summary>The page in front, or null before it's first seen.</summary>
    public RecordPage? Page => _front?.Page;

    /// <summary>Which page is in front, by its place in <see cref="PageSlot.All"/>.</summary>
    public int PageAt
    {
        get => _strip.CurrentTab;
        set
        {
            _filling = true;
            _strip.CurrentTab = value;
            _filling = false;
            CatchUp();
        }
    }

    /// <summary>Completes once the page in front has shown what it was last asked to.</summary>
    public Task Shown { get; private set; } = Task.CompletedTask;

    /// <summary>Whether it's there to be seen: in front, in a window that isn't minimised.</summary>
    public bool IsInSight => IsInsideTree() && IsVisibleInTree() && GetWindow().Mode != Window.ModeEnum.Minimized;

    /// <summary>Has the pages go on with what's been renamed, before the change that did it is followed.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now)
    {
        foreach (var made in _made.Values.Where(m => m.Showing is not null))
            made.Now = now(made.Now ?? made.Showing!.Record) ?? made.Now;
        foreach (var form in Nodes.FindAll<FormView>(this))
            form.Rename(now);
        _isLineStale = true;
    }

    /// <summary>Notes what a change to the session left as it was, and shows again what it didn't, if it's in sight.</summary>
    public void Follow()
    {
        // What's of these records already has nothing to ask, as when it's only that the checks or the atlas have caught up.
        foreach (var made in _made.Values.Where(m => m.Showing is { } shown && shown.Record == Record && (shown.Catalog != State.Catalog || m.Page.IsOfTheAtlas)))
            made.IsStale |= !made.Page.Stays;
        _isLineStale = true;
        CatchUp();
    }

    /// <summary>Notes what something that happened in the editor's game, on <paramref name="page"/> if any, is to be shown on.</summary>
    public void Follow(GameEvent happened, Node? page)
    {
        foreach (var made in _made.Values)
            made.IsStale |= made.Page.Follows(happened) && !(page is not null && made.Page.IsAncestorOf(page));
        CatchUp();
    }

    private bool _isLineStale = true;

    /// <summary>Undo, or redo, was pressed on a page with nothing of its own to undo: it's the mod's that's meant.</summary>
    public void PressUndo(bool undo) => _workspace.PressUndo(undo);

    /// <summary>The record's line is to be written again, as what's typed of it has changed.</summary>
    public void LineChanged()
    {
        _isLineStale = true;
        CatchUp();
    }

    /// <summary>Brings what's in sight up to date, or stops what no longer is. Called whenever either may have changed.</summary>
    public void CatchUp()
    {
        if (_workspace.State is null || IsQueuedForDeletion())
            return;
        var inSight = IsInSight;
        if (!inSight)
        {
            if (_wasInSight && _front is { } left)
                Stop(left);
            _wasInSight = false;
            return;
        }
        if (_isLineStale || _lineOf != Record)
            ShowLine();
        // A page that the record has none of is left for its first.
        if (!PageSlot.All[_strip.CurrentTab].IsFor(Record))
        {
            _filling = true;
            _strip.CurrentTab = PageSlot.Preview;
            _filling = false;
        }
        var kind = PageSlot.All[_strip.CurrentTab].KindFor(State, Record);
        if (!_made.TryGetValue(kind, out var made))
        {
            made = _made[kind] = new Made(kind.Make());
            made.Page.Tab = this;
            made.Page.Visible = false;
            _place.AddChild(made.Page);
            made.Page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
        if (_front != made)
        {
            if (_front is { } before)
            {
                before.Page.Visible = false;
                Stop(before);
            }
            _front = made;
        }
        // A page of this record's another kind had is done with, but for those that take long to make.
        foreach (var (other, gone) in _made.Where(m => m.Value != made && m.Value.Showing?.Record != Record && !m.Value.Page.IsKeptBehind).ToList())
        {
            if (PageSlot.All.Any(s => s.KindFor(State, Record) == other))
                continue;
            _made.Remove(other);
            Free(gone);
        }
        Start(made);
        made.Page.Visible = made.Failure is null;
        _wasInSight = true;
        if (made.Showing?.Record == Record && !made.IsStale)
            return;
        var isRenamed = made.Showing?.Record != Record && made.Now == Record;
        var showing = new Showing(State.Catalog, Record, again: (made.Showing?.Record == Record || isRenamed) && made.Failure is null, isRenamed);
        if (made.Showing is { } earlier)
            earlier.IsOver = true;
        (made.Showing, made.IsStale, made.Now) = (showing, false, null);
        Shown = ShowAsync(made, showing);
    }

    private async Task ShowAsync(Made made, Showing showing)
    {
        try
        {
            made.Page.LooksAgain(showing.Catalog);
            if (made.Failure is { } failed)
            {
                failed.QueueFree();
                made.Failure = null;
                made.Page.Visible = _front == made;
            }
            await made.Page.ShowAsync(showing);
        }
        catch (Exception e)
        {
            if (showing.IsOver)
                return;
            // A mod's mistake may be in anything a page draws on. The other pages and the problems still show what's there.
            GD.PrintErr(e.ToString());
            made.Failure = new Label { Text = $"This can't be shown: {e.Message}", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsVertical = SizeFlags.ExpandFill };
            made.Page.Visible = false;
            // Whatever it was showing before isn't this record's.
            made.Failure.Visible = _front == made;
            _place.AddChild(made.Failure);
            made.Failure.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }
    }

    private static void Free(Made made)
    {
        if (made.Showing is { } showing)
            showing.IsOver = true;
        made.Failure?.QueueFree();
        made.Page.QueueFree();
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete)
            return;
        foreach (var made in _made.Values)
        {
            if (made.Showing is { } showing)
                showing.IsOver = true;
        }
    }

    // ---- Out of sight ----------------------------------------------------------------------------------------------------

    /// <summary>Stops a page's nodes being processed and its viewports drawing, whatever they are, and gives up most of the video memory those take.</summary>
    private static void Stop(Made made)
    {
        if (made.Failure is { } failure)
            failure.Visible = false;
        if (made.Stopped is not null)
            return;
        made.Page.ProcessMode = ProcessModeEnum.Disabled;
        made.Stopped = [.. Nodes.FindAll<SubViewport>(made.Page).Select(v => (v, v.RenderTargetUpdateMode, v.Msaa3D))];
        foreach (var (viewport, _, _) in made.Stopped)
            (viewport.RenderTargetUpdateMode, viewport.Msaa3D) = (SubViewport.UpdateMode.Disabled, Viewport.Msaa.Disabled);
    }

    private static void Start(Made made)
    {
        if (made.Failure is { } failure)
            failure.Visible = true;
        if (made.Stopped is not { } stopped)
            return;
        made.Page.ProcessMode = ProcessModeEnum.Inherit;
        foreach (var (viewport, mode, msaa) in stopped.Where(s => IsInstanceValid(s.Viewport)))
            (viewport.RenderTargetUpdateMode, viewport.Msaa3D) = (mode, msaa);
        made.Stopped = null;
    }

    // ---- The record's line -----------------------------------------------------------------------------------------------

    private RecordId? _lineOf;

    private void ShowLine()
    {
        (_isLineStale, _lineOf) = (false, Record);
        var lines = Describe(State.Catalog, Record);
        _line.Text = lines.Line;
        _line.TooltipText = string.Join('\n', lines.All);
        _by.Text = lines.By;
        _by.TooltipText = _line.TooltipText;
        _filling = true;
        for (var i = 0; i < PageSlot.All.Count; i++)
        {
            var slot = PageSlot.All[i];
            _strip.SetTabHidden(i, !slot.IsFor(Record));
            if (!slot.IsFor(Record))
                continue;
            var title = slot.Count?.Invoke(State, Record) is > 0 and var count ? $"{slot.TitleFor(Record)} ({count:N0})" : slot.TitleFor(Record);
            _strip.SetTabTitle(i, i == PageSlot.Json && Typed.Of(Record) is not null ? $"{title} (not applied)" : title);
        }
        _filling = false;
    }

    /// <summary>A record in one line, the plugins that make it what it is, as the fields' are said, and everything about it for the tooltip.</summary>
    private static (string Line, string By, IReadOnlyList<string> All) Describe(PluginCatalog catalog, RecordId id)
    {
        var (plugins, all) = (catalog.Plugins, new List<string>());
        if (id.Type == RecordTypes.MapObject)
        {
            var chunk = ChunkRecord.ChunkOf(id);
            if (MapObjects.Json(plugins, id) is null)
                return ($"{id}  ·  No plugin has this map object.", "", [id.ToString()]);
            var what = catalog.Describe(id);
            var setters = plugins.Setters(chunk, MapObjects.PathOf(id));
            all.AddRange([id.ToString(), what, $"Object {ChunkRecord.KeyOf(id)} of {chunk}", By(setters)]);
            return ($"{id}  ·  {what}", string.Join(" → ", setters), all);
        }
        var entry = catalog.Find(id);
        if (id.Type == RecordTypes.Lua)
        {
            all.AddRange([$"lua/{id.Key}, of {id.Namespace}", $"A Call Lua names it {LuaFiles.NameOf(id)}", entry?.Summary ?? "It isn't there."]);
            return ($"{LuaFiles.NameOf(id)}{(entry is null ? "  ·  No plugin has this file." : $"  ·  {entry.Summary}")}", id.Namespace, all);
        }
        all.Add(id + (entry?.Borg is { } borg ? $" · Borg {borg}" : ""));
        if (entry?.Summary is { Length: > 0 } summary)
            all.Add(summary);
        foreach (var asset in entry?.Assets ?? [])
            all.Add($"{asset.Extension} asset from {asset.Plugin}, {(File.Exists(asset.Path) ? new FileInfo(asset.Path).Length : 0):N0} bytes");
        IReadOnlyList<string> makers = plugins.DefinedBy(id) is { } definer ? [definer, .. plugins.Patchers(id)] : [];
        if (makers.Count > 0)
            all.Add(By(makers));
        var by = makers.Count > 0 ? string.Join(" → ", makers) : string.Join(", ", (entry?.Assets ?? []).Select(a => a.Plugin).Distinct());
        var line = entry is not null ? $"{all[0]}{(entry.Summary.Length > 0 ? $"  ·  {entry.Summary.Replace('\n', ' ')}" : "")}"
            : $"{id}  ·  {(catalog.ReferencesTo(id).Count > 0 ? "No plugin has this record yet, but records name it." : "No plugin has this record.")}";
        return (line, by, all);

        static string By(IReadOnlyList<string> plugins) => plugins.Count switch
        {
            0 => "",
            1 => $"Defined by {plugins[0]}",
            _ => $"Defined by {plugins[0]}, patched by {string.Join(", ", plugins.Skip(1))}",
        };
    }

    /// <summary>A record as a tab names it, short: "Flames · spell", "flag 12", "Overworld I08".</summary>
    public static string TitleOf(PluginCatalog catalog, RecordId id)
    {
        if (id.Type == RecordTypes.Chunk && ChunkPlace.Of(catalog.Plugins, id) is { } place)
            return place.ToString();
        if (id.Type == RecordTypes.MapObject)
            return MapObjects.Json(catalog.Plugins, id) is null ? $"object {ChunkRecord.KeyOf(id)}" : catalog.Describe(ChunkRecord.Find(catalog.Plugins, id));
        if (id.Type == RecordTypes.Lua)
            return id.Namespace == RecordId.BaseNamespace ? $"{id.Namespace}: {id.Key}" : id.Key;
        var name = id.Type == RecordTypes.Shop ? RecordNames.Given(catalog, id) : catalog.Plugins.PeekString(id, "name") ?? catalog.Plugins.PeekString(id, "label");
        return string.IsNullOrWhiteSpace(name) ? $"{id.Type} {id.ShortName}" : $"{PluginCatalog.Truncate(name, 28)} · {id.Type}";
    }
}
