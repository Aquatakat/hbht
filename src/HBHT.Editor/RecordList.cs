using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Every record and asset there is, by type and by what's searched for, to open. It's the main window's, whatever tabs are open. Scenes, actors, images and textures, which have no names, are a grid of
/// pictures (<see cref="PictureGrid"/>), or rows if that's asked for.
/// </summary>
public partial class RecordList : VBoxContainer
{
    private readonly OptionButton _types = new() { TooltipText = "Type", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2, ClipText = true, FitToLongestItem = false };
    private readonly LineEdit _search = new()
    {
        PlaceholderText = "Find (Ctrl+F)", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 3, ClearButtonEnabled = true,
        TooltipText = "Filters the list by ID, Borg index, summary or scripts' text, and scenes, actors and images by what has them. Enter opens a record ID typed whole, or the only match, and Down goes to the list.",
    };
    private readonly Tree _list = new()
    {
        Columns = 3, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row, SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, HideFolding = true,
        TooltipText = "Choosing a record shows it in the tab that browsing goes on in. Double-click or press Enter to keep it open, and Ctrl+click to open it beside.",
    };
    private readonly PictureGrid _grid;
    private readonly Button _look = new() { FocusMode = FocusModeEnum.None, Visible = false };
    private readonly PictureSizer _sizer;
    private readonly Label _count = new() { HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsHorizontal = SizeFlags.ExpandFill, Modulate = new Color(1, 1, 1, 0.6f), ClipText = true };
    private readonly Button _new = new() { Text = "New…", TooltipText = "Make a record of the type that's listed (Ctrl+Shift+N). Right-click one in the list to copy it." };
    private readonly Dictionary<RecordId, TreeItem> _rows = [];
    private readonly List<string> _typeNames = [];

    // The catalog listed, which an edit's is compared with, and the atlas, which scripts' text is searched by.
    private PluginCatalog? _catalog;
    private QuestIndex? _quests;
    private bool _selecting;

    // A row's height, less what's around its text.
    private const int IconSize = 18;

    // What's listed, in order, and what's said of those with no names, which is worked out on another thread for each catalog.
    private readonly List<RecordId> _shown = [];
    private AssetUses? _uses;
    private PluginCatalog? _asking;

    // The images beside rows, an item's icon or an entity's portrait, small, by their files.
    private readonly Dictionary<string, Texture2D> _icons = [];
    private int _iconsAsked, _fills;

    public RecordList()
    {
        _grid = new PictureGrid { SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false, NameOf = id => NameOf(id) };
        AddThemeConstantOverride("separation", 4);
        CustomMinimumSize = new Vector2(220, 0);
        var bar = new HBoxContainer();
        bar.AddChild(_types);
        bar.AddChild(_search);
        bar.AddChild(_look);
        _new.Pressed += () => NewPressed?.Invoke(PickedType, null);
        bar.AddChild(_new);
        AddChild(bar);
        string[] titles = ["Record", "Borg", "Summary"];
        for (var c = 0; c < titles.Length; c++)
        {
            _list.SetColumnTitle(c, titles[c]);
            _list.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _list.SetColumnExpand(c, c == 2);
            _list.SetColumnClipContent(c, true);
        }
        _list.SetColumnCustomMinimumWidth(0, 175);
        _list.SetColumnCustomMinimumWidth(1, 48);
        _list.ItemSelected += () =>
        {
            // A right-click is for the menu of what it's on, and opens nothing.
            if (_selecting || Input.IsMouseButtonPressed(MouseButton.Right) || Selected is not { } id)
                return;
            var how = Input.IsKeyPressed(Key.Ctrl) ? OpenIn.Beside : OpenIn.Reusable;
            // With the mouse, once it's let go: one that's dragged away opens nothing, as that might take the place of the map it's dragged to.
            if (_isPressed)
                _clicked = (id, how);
            else
                Opened?.Invoke(id, how);
        };
        _list.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
                return;
            (_isPressed, var clicked) = (button.Pressed, _clicked);
            _clicked = null;
            if (!button.Pressed && clicked is var (id, how))
                Opened?.Invoke(id, how);
        };
        _list.ItemActivated += () =>
        {
            if (Selected is { } id)
                Opened?.Invoke(id, OpenIn.Kept);
        };
        // A record is dragged from the list onto a link, and a right-click makes a copy.
        _list.SetDragForwarding(Callable.From((Vector2 at) =>
        {
            if (_list.GetItemAtPosition(at)?.GetMetadata(0).AsString() is not { } text || !RecordId.TryParse(text, out var id))
                return default;
            (_isPressed, _clicked) = (false, null);
            _list.SetDragPreview(RecordButton.Preview(NameOf(id)));
            return RecordButton.DataOf(id);
        }), Callable.From((Vector2 _, Variant _) => false), Callable.From((Vector2 _, Variant _) => { }));
        _list.AllowRmbSelect = true;
        _list.ItemMouseSelected += (_, button) =>
        {
            if (button == (long)MouseButton.Right && Selected is { } id)
                ShowMenu(id);
        };
        AddChild(_list);
        _grid.Picked += (id, isBeside) => Opened?.Invoke(id, isBeside ? OpenIn.Beside : OpenIn.Reusable);
        _grid.Activated += id => Opened?.Invoke(id, OpenIn.Kept);
        _grid.MenuWanted += ShowMenu;
        _grid.Sized += size =>
        {
            Choices = Choices with { Size = size };
            ChoicesChanged?.Invoke();
        };
        AddChild(_grid);
        var foot = new HBoxContainer();
        foot.AddChild(_sizer = new PictureSizer(_grid));
        foot.AddChild(_count);
        AddChild(foot);
        _look.Pressed += () =>
        {
            if (PickedType is not { } type)
                return;
            Choices = Choices with { AsRows = IsGrid ? [.. Choices.AsRows, type] : [.. Choices.AsRows.Where(t => t != type)] };
            Populate();
            ChoicesChanged?.Invoke();
        };

        _types.ItemSelected += _ => Populate();
        _search.TextChanged += _ => Populate();
        _search.TextSubmitted += text =>
        {
            if (RecordId.TryParse(text.Trim(), out var id))
                Opened?.Invoke(id, OpenIn.Reusable);
            else if (_shown.Count == 1)
                Opened?.Invoke(_shown[0], OpenIn.Reusable);
        };
        _search.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Down } || _shown.Count == 0)
                return;
            if (_grid.Visible)
                _grid.GrabFocus();
            else
                _list.GrabFocus();
            _search.AcceptEvent();
        };
    }

    // Whether the mouse is held on the list, and what it chose there.
    private bool _isPressed;
    private (RecordId Id, OpenIn How)? _clicked;

    /// <summary>A new record is wanted, of a type, or null for any, or as a copy of one.</summary>
    public event Action<string?, RecordId?>? NewPressed;

    /// <summary>A record is to be renamed.</summary>
    public event Action<RecordId>? RenamePressed;

    /// <summary>Whether a record can be, which its menu offers then.</summary>
    public Func<RecordId, bool> CanRename { get; set; } = _ => false;

    private void ShowMenu(RecordId id)
    {
        var menu = new PopupMenu();
        menu.AddItem("Open beside", 0);
        if (RecordTypes.TryInfo(id.Type) is { Class: not null, Singleton: false } || id.Type == RecordTypes.Lua)
            menu.AddItem("New, as a copy of this…", 1);
        if (CanRename(id))
            menu.AddItem("Rename…", 3);
        menu.AddItem("Copy its ID", 2);
        menu.IdPressed += pick =>
        {
            if (pick == 0)
                Opened?.Invoke(id, OpenIn.Beside);
            else if (pick == 1)
                NewPressed?.Invoke(id.Type, id);
            else if (pick == 3)
                RenamePressed?.Invoke(id);
            else
                DisplayServer.ClipboardSet(id.ToString());
        };
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }

    /// <summary>A record was chosen, and where to open it.</summary>
    public event Action<RecordId, OpenIn>? Opened;

    /// <summary>How its lists are shown, to be put back as the editor's opened again.</summary>
    /// <param name="AsRows">The types with pictures that are rows all the same.</param>
    /// <param name="Size">How large the pictures are.</param>
    public sealed record ListChoices(IReadOnlyList<string> AsRows, int Size);

    public ListChoices Choices
    {
        get => _choices;
        set
        {
            _choices = value;
            _grid.PictureSize = value.Size;
        }
    }

    private ListChoices _choices = new([], PictureSizes.Default);

    /// <summary>Another way of showing a list was chosen.</summary>
    public event Action? ChoicesChanged;

    /// <summary>Whether the type that's listed is shown as pictures.</summary>
    private bool IsGrid => PickedType is { } type && AssetUses.IsFor(type) && !Choices.AsRows.Contains(type);

    private string NameOf(RecordId id) => _catalog is null ? id.ToString() : RecordNames.Of(_catalog, id);

    private RecordId? Selected => _grid.Visible ? _grid.Current : _list.GetSelected()?.GetMetadata(0).AsString() is { } text && RecordId.TryParse(text, out var id) ? id : null;

    /// <summary>The catalog it lists, until it's told of a change the one before that.</summary>
    public PluginCatalog? Catalog => _catalog;

    /// <summary>Puts the keys in the search box, with what's there picked.</summary>
    public void Find()
    {
        GetWindow().GrabFocus();
        _search.GrabFocus();
        _search.SelectAll();
    }

    /// <summary>Lists another catalog, or nothing. The type and the search stay.</summary>
    public void Show(PluginCatalog? catalog, QuestIndex? quests)
    {
        (_catalog, _quests) = (catalog, quests);
        (_uses, _asking) = (null, null);
        ShowTypes();
        Populate();
    }

    /// <summary>The atlas caught up, so a search through scripts' text goes by it from now on.</summary>
    public void Follow(QuestIndex? quests) => _quests = quests;

    /// <summary>Picks the record that's open, if it's listed.</summary>
    public void Select(RecordId? open)
    {
        _open = open;
        if (open is { } id && Selected == id)
            return;
        if (_grid.Visible)
        {
            _grid.Choose(open);
            return;
        }
        if (open is { } there && _rows.TryGetValue(there, out var row))
            SelectRow(row);
        else
            _list.DeselectAll();
    }

    private RecordId? _open;

    private void SelectRow(TreeItem row)
    {
        _selecting = true;
        row.Select(0);
        _list.ScrollToItem(row, true);
        _selecting = false;
    }

    /// <summary>Fills the list with the entries that match the type and search filters.</summary>
    private void Populate()
    {
        _fills++;
        _list.Clear();
        _rows.Clear();
        _shown.Clear();
        _count.Text = "";
        var type = PickedType;
        _look.Visible = type is not null && AssetUses.IsFor(type);
        (_look.Icon, _look.TooltipText) = IsGrid ? (Icons.Rows, "List them as rows.") : (Icons.Pictures, "List them as pictures.");
        var search = _search.Text.Trim();
        (_grid.Visible, _sizer.Visible, _list.Visible) = (IsGrid, IsGrid, !IsGrid);
        if (_catalog is null)
        {
            _grid.Show([]);
            return;
        }
        AskUses();
        if (_grid.Visible)
        {
            ShowGrid(fromTop: true);
            return;
        }
        _grid.Show([]);
        // Scripts whose text holds the search, with the first line that does.
        var said = new Dictionary<RecordId, string>();
        if (search.Length >= 3 && _quests is { } quests)
        {
            foreach (var (script, node) in quests.FindText(search))
            {
                if (!said.ContainsKey(script) && _catalog.Plugins.TryGet<ScriptRecord>(script) is { } record)
                    said[script] = $"node {node}: {(record.NodeAt(node)?.Text ?? "").Replace('\n', ' ')}";
            }
        }
        var root = _list.CreateItem();
        foreach (var entry in _catalog.Entries)
        {
            var line = said.GetValueOrDefault(entry.Id);
            if ((type is not null && entry.Id.Type != type) || (line is null && !Matches(entry, search)))
                continue;
            var row = _list.CreateItem(root);
            Write(row, entry, line);
            _rows[entry.Id] = row;
            _shown.Add(entry.Id);
        }
        if (_open is { } open && _rows.TryGetValue(open, out var selected))
            SelectRow(selected);
        ShowCount();
        _ = BackgroundTask.Report(ShowIconsAsync(_catalog, [.. _shown]));
    }

    /// <summary>Puts the image each record has beside it, as large as a row is tall, once they've been found and read on another thread.</summary>
    private async Task ShowIconsAsync(PluginCatalog catalog, IReadOnlyList<RecordId> ids)
    {
        var (asked, fill) = (++_iconsAsked, _fills);
        var known = _icons.Keys.ToHashSet();
        var type = PickedType;
        var (files, read, kinds) = await Task.Run(() =>
        {
            var (files, read, kinds) = (new Dictionary<RecordId, string>(), new Dictionary<string, Image>(), new Dictionary<RecordId, Icon>());
            foreach (var id in ids)
            {
                // Among all types what it is, and among scripts which kind of one.
                if (type is null or RecordTypes.Script)
                    kinds[id] = Icons.Of(catalog.Plugins, id);
                // Those that are images themselves have the grid to show them.
                if (AssetUses.IsFor(id.Type) || RecordNames.PictureOf(catalog, id) is not { } picture || catalog.Plugins.FindAsset(picture, "png") is not { } file)
                    continue;
                files[id] = file;
                if (known.Contains(file) || read.ContainsKey(file) || Png.Load(file) is not { } image)
                    continue;
                if (image.GetHeight() > IconSize || image.GetWidth() > IconSize)
                {
                    var by = (float)IconSize / Math.Max(image.GetWidth(), image.GetHeight());
                    image.Resize(Math.Max(1, (int)(image.GetWidth() * by)), Math.Max(1, (int)(image.GetHeight() * by)), Image.Interpolation.Lanczos);
                }
                read[file] = image;
            }
            return (files, read, kinds);
        });
        if (!IsInstanceValid(this))
            return;
        foreach (var (file, image) in read)
            _icons.TryAdd(file, ImageTexture.CreateFromImage(image));
        if (asked != _iconsAsked || _catalog != catalog)
            return;
        foreach (var (n, id) in ids.Index())
        {
            // All types are eleven thousand rows, so it's done over several frames.
            if (n % 1000 == 999)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                // An edit meanwhile sees to the rows it changed, and leaves the rest to this.
                if (!IsInstanceValid(this) || fill != _fills)
                    return;
            }
            if (_rows.TryGetValue(id, out var row) && row.GetIcon(0) is var was && (files.TryGetValue(id, out var file) ? _icons.GetValueOrDefault(file) : kinds.GetValueOrDefault(id)?.At(16)) is var icon && was != icon)
                row.SetIcon(0, icon);
        }
    }

    /// <summary>Fills the grid. What a search finds in what they are comes before what it finds only in all that has them, as a goblin's model does before the trees of its camp.</summary>
    private void ShowGrid(bool fromTop)
    {
        var (type, search) = (PickedType, _search.Text.Trim());
        var cells = new List<(PictureCell Cell, bool IsIt)>();
        foreach (var entry in _catalog!.Entries)
        {
            if (entry.Id.Type != type || !Matches(entry, search))
                continue;
            var use = _uses?[entry.Id] ?? AssetUse.None;
            cells.Add((new PictureCell(entry.Id, entry.Id.ShortName, use), search.Length > 0 && (use.Is(search) || entry.Id.Key.Contains(search, StringComparison.OrdinalIgnoreCase))));
        }
        IReadOnlyList<PictureCell> all = [.. cells.Where(c => c.IsIt).Concat(cells.Where(c => !c.IsIt)).Select(c => c.Cell)];
        _shown.Clear();
        _shown.AddRange(all.Select(c => c.Id));
        _grid.Show(all, fromTop);
        if (fromTop && _open is { } open)
            _grid.Choose(open);
        ShowCount();
    }

    /// <summary>Has what each asset is worked out for the records as they are now, where the list says it, and shows it once it is. Until then it says what it said.</summary>
    private void AskUses()
    {
        if (_catalog is not { } catalog || _asking == catalog)
            return;
        var type = PickedType;
        if (type is null ? _search.Text.Trim().Length == 0 : !AssetUses.IsFor(type))
            return;
        _asking = catalog;
        _ = BackgroundTask.Report(AskAsync(catalog));
    }

    private async Task AskAsync(PluginCatalog catalog)
    {
        // All of them, as it's as well to be ready for the next type.
        var uses = await Task.Run(() =>
        {
            var uses = AssetUses.Of(catalog);
            foreach (var entry in catalog.Entries)
            {
                if (AssetUses.IsFor(entry.Id.Type))
                    _ = uses[entry.Id];
            }
            return uses;
        });
        if (_catalog != catalog || !IsInstanceValid(this))
            return;
        _uses = uses;
        if (_grid.Visible)
        {
            ShowGrid(fromTop: false);
            return;
        }
        var (type, search) = (PickedType, _search.Text.Trim());
        // Filled again only where it's to have others, as that puts it back to the top.
        if (search.Length > 0 && catalog.Entries.Any(e => AssetUses.IsFor(e.Id.Type) && (type is null || e.Id.Type == type) && Matches(e, search) != _rows.ContainsKey(e.Id)))
        {
            Populate();
            return;
        }
        foreach (var (id, row) in _rows)
        {
            if (AssetUses.IsFor(id.Type) && catalog.Find(id) is { } entry)
                Write(row, entry);
        }
    }

    private void ShowCount() => _count.Text = $"{_shown.Count:N0} of {_catalog?.Entries.Count ?? 0:N0} records and assets";

    private void Write(TreeItem row, CatalogEntry entry, string? line = null)
    {
        var id = entry.Id.ToString();
        // What one with no name is tells more than how many name it.
        if (line is null && AssetUses.IsFor(entry.Id.Type) && _uses?[entry.Id].Line is { Length: > 0 } use)
            line = entry.Id.Type is RecordTypes.Scene ? use : $"{use}; {entry.Summary}";
        row.SetText(0, id);
        row.SetTooltipText(0, id);
        row.SetText(1, entry.Borg?.ToString(CultureInfo.InvariantCulture) ?? "");
        row.SetTextAlignment(1, HorizontalAlignment.Right);
        row.SetText(2, line ?? entry.Summary);
        row.SetTooltipText(2, line ?? entry.Summary);
        row.SetMetadata(0, id);
    }

    private bool Matches(CatalogEntry entry, string search) =>
        search.Length == 0
        || entry.Id.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)
        || entry.Summary.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (entry.Borg is { } borg && borg.ToString(CultureInfo.InvariantCulture).StartsWith(search, StringComparison.Ordinal))
        // Among all types, only those that are it: a camp has hundreds of things in it.
        || AssetUses.IsFor(entry.Id.Type) && _uses?[entry.Id] is { } use && (PickedType is null ? use.Is(search) : use.Has(search));

    /// <summary>Brings the list up to the catalog after an edit: only the lines that changed are touched, so it stays where it's scrolled to.</summary>
    public void Follow(PluginCatalog catalog, SessionChange change)
    {
        var before = _catalog;
        _catalog = catalog;
        // A search through scripts' text goes by the atlas, so what it finds may be others now.
        if (before is null || change.Everything || _search.Text.Trim().Length >= 3 && change.Records.Any(r => r.Type == RecordTypes.Script))
        {
            ShowTypes();
            Populate();
            return;
        }
        AskUses();
        if (_grid.Visible)
        {
            if (before.Entries.Count != catalog.Entries.Count)
                ShowTypes();
            ShowGrid(fromTop: false);
            return;
        }
        var (type, search) = (PickedType, _search.Text.Trim());
        var counted = before.Entries.Count != catalog.Entries.Count;
        foreach (var gone in before.Entries.Where(e => catalog.Find(e.Id) is null))
            TakeOut(gone.Id);
        for (var i = 0; i < catalog.Entries.Count; i++)
        {
            var entry = catalog.Entries[i];
            if (before.Find(entry.Id) is { } was)
            {
                if (ReferenceEquals(was, entry))
                    continue;
            }
            else
            {
                counted = true;
            }
            if (type is not null && entry.Id.Type != type || !Matches(entry, search))
            {
                TakeOut(entry.Id);
                continue;
            }
            if (!_rows.TryGetValue(entry.Id, out var row))
            {
                _rows[entry.Id] = row = _list.CreateItem(_list.GetRoot());
                _shown.Add(entry.Id);
                if (catalog.Entries.Skip(i + 1).Select(e => _rows.GetValueOrDefault(e.Id)).FirstOrDefault(r => r is not null) is { } next)
                    row.MoveBefore(next);
            }
            Write(row, entry);
        }
        if (counted)
            ShowTypes();
        ShowCount();
        if (change.Records.Where(r => _rows.ContainsKey(r)).ToList() is { Count: > 0 } changed)
            _ = BackgroundTask.Report(ShowIconsAsync(catalog, changed));

        void TakeOut(RecordId id)
        {
            if (_rows.Remove(id, out var row))
                row.Free();
            _shown.Remove(id);
        }
    }

    /// <summary>The type that's listed, or null for all.</summary>
    public string? PickedType => _types.GetSelectedId() is > 0 and var t && t <= _typeNames.Count ? _typeNames[t - 1] : null;

    /// <summary>Lists the types in their groups with how many there are of each, the one picked still picked.</summary>
    private void ShowTypes()
    {
        var picked = PickedType;
        _typeNames.Clear();
        _types.Clear();
        _types.AddItem("All types", 0);
        var counts = (_catalog?.Entries ?? []).CountBy(e => e.Id.Type).ToDictionary();
        foreach (var (group, types) in TypeGroups.Of(counts.Keys))
        {
            _types.AddSeparator(group);
            foreach (var type in types)
            {
                _typeNames.Add(type);
                _types.AddIconItem(Icons.OfType(type).At(16), $"{FieldWords.Label(FieldWords.TypeName(type))} ({counts[type]:N0})", _typeNames.Count);
                if (type == picked)
                    _types.Select(_types.ItemCount - 1);
            }
        }
    }
}
