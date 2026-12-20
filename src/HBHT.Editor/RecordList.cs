using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Every record and asset there is, by type and by what's searched for, to open. It's the main window's, whatever tabs are open.</summary>
public partial class RecordList : VBoxContainer
{
    private readonly OptionButton _types = new() { TooltipText = "Type", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 2, ClipText = true, FitToLongestItem = false };
    private readonly LineEdit _search = new()
    {
        PlaceholderText = "Find (Ctrl+F)", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 3, ClearButtonEnabled = true,
        TooltipText = "Filters the list by ID, Borg index, summary or scripts' text. Enter opens a record ID typed whole, or the only match, and Down goes to the list.",
    };
    private readonly Tree _list = new()
    {
        Columns = 3, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row, SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, HideFolding = true,
        TooltipText = "Choosing a record shows it in the tab that browsing goes on in. Double-click or press Enter to keep it open, and Ctrl+click to open it beside.",
    };
    private readonly Label _count = new() { HorizontalAlignment = HorizontalAlignment.Right, Modulate = new Color(1, 1, 1, 0.6f), ClipText = true };
    private readonly Button _new = new() { Text = "New…", TooltipText = "Make a record of the type that's listed (Ctrl+Shift+N). Right-click one in the list to copy it." };
    private readonly Dictionary<RecordId, TreeItem> _rows = [];
    private readonly List<string> _typeNames = [];

    // The catalog listed, which an edit's is compared with, and the atlas, which scripts' text is searched by.
    private PluginCatalog? _catalog;
    private QuestIndex? _quests;
    private bool _selecting;

    public RecordList()
    {
        AddThemeConstantOverride("separation", 4);
        CustomMinimumSize = new Vector2(220, 0);
        var bar = new HBoxContainer();
        bar.AddChild(_types);
        bar.AddChild(_search);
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
            _list.SetDragPreview(RecordButton.Preview(_catalog is null ? text : HBHT.Plugins.Forms.RecordNames.Of(_catalog, id)));
            return RecordButton.DataOf(id);
        }), Callable.From((Vector2 _, Variant _) => false), Callable.From((Vector2 _, Variant _) => { }));
        _list.AllowRmbSelect = true;
        _list.ItemMouseSelected += (_, button) =>
        {
            if (button == (long)MouseButton.Right && Selected is { } id)
                ShowMenu(id);
        };
        AddChild(_list);
        AddChild(_count);

        _types.ItemSelected += _ => Populate();
        _search.TextChanged += _ => Populate();
        _search.TextSubmitted += text =>
        {
            if (RecordId.TryParse(text.Trim(), out var id))
                Opened?.Invoke(id, OpenIn.Reusable);
            else if (_rows.Count == 1)
                Opened?.Invoke(_rows.Keys.First(), OpenIn.Reusable);
        };
        _search.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Down } || _list.GetRoot()?.GetFirstChild() is null)
                return;
            _list.GrabFocus();
            _search.AcceptEvent();
        };
    }

    // Whether the mouse is held on the list, and what it chose there.
    private bool _isPressed;
    private (RecordId Id, OpenIn How)? _clicked;

    /// <summary>A new record is wanted, of a type, or null for any, or as a copy of one.</summary>
    public event Action<string?, RecordId?>? NewPressed;

    private void ShowMenu(RecordId id)
    {
        var menu = new PopupMenu();
        menu.AddItem("Open beside", 0);
        if (RecordTypes.TryInfo(id.Type) is { Class: not null, Singleton: false } || id.Type == RecordTypes.Lua)
            menu.AddItem("New, as a copy of this…", 1);
        menu.AddItem("Copy its ID", 2);
        menu.IdPressed += pick =>
        {
            if (pick == 0)
                Opened?.Invoke(id, OpenIn.Beside);
            else if (pick == 1)
                NewPressed?.Invoke(id.Type, id);
            else
                DisplayServer.ClipboardSet(id.ToString());
        };
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }

    /// <summary>A record was chosen, and where to open it.</summary>
    public event Action<RecordId, OpenIn>? Opened;

    private RecordId? Selected => _list.GetSelected()?.GetMetadata(0).AsString() is { } text && RecordId.TryParse(text, out var id) ? id : null;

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
        _list.Clear();
        _rows.Clear();
        _count.Text = "";
        if (_catalog is null)
            return;
        var type = PickedType;
        var search = _search.Text.Trim();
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
        }
        if (_open is { } open && _rows.TryGetValue(open, out var selected))
            SelectRow(selected);
        ShowCount();
    }

    private void ShowCount() => _count.Text = $"{_rows.Count:N0} of {_catalog?.Entries.Count ?? 0:N0} records and assets";

    private static void Write(TreeItem row, CatalogEntry entry, string? line = null)
    {
        var id = entry.Id.ToString();
        row.SetText(0, id);
        row.SetTooltipText(0, id);
        row.SetText(1, entry.Borg?.ToString(CultureInfo.InvariantCulture) ?? "");
        row.SetTextAlignment(1, HorizontalAlignment.Right);
        row.SetText(2, line ?? entry.Summary);
        row.SetTooltipText(2, line ?? entry.Summary);
        row.SetMetadata(0, id);
    }

    private static bool Matches(CatalogEntry entry, string search) =>
        search.Length == 0
        || entry.Id.ToString().Contains(search, StringComparison.OrdinalIgnoreCase)
        || entry.Summary.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (entry.Borg is { } borg && borg.ToString(CultureInfo.InvariantCulture).StartsWith(search, StringComparison.Ordinal));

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
                if (catalog.Entries.Skip(i + 1).Select(e => _rows.GetValueOrDefault(e.Id)).FirstOrDefault(r => r is not null) is { } next)
                    row.MoveBefore(next);
            }
            Write(row, entry);
        }
        if (counted)
            ShowTypes();
        ShowCount();

        void TakeOut(RecordId id)
        {
            if (_rows.Remove(id, out var row))
                row.Free();
        }
    }

    /// <summary>The type that's listed, or null for all.</summary>
    public string? PickedType => _types.GetSelectedId() is > 0 and var t && t <= _typeNames.Count ? _typeNames[t - 1] : null;

    /// <summary>Lists the types with how many there are of each, the one picked still picked.</summary>
    private void ShowTypes()
    {
        var picked = PickedType;
        _typeNames.Clear();
        _types.Clear();
        _types.AddItem("All types", 0);
        foreach (var type in (_catalog?.Entries ?? []).CountBy(e => e.Id.Type))
        {
            _typeNames.Add(type.Key);
            _types.AddItem($"{type.Key} ({type.Value:N0})", _typeNames.Count);
            if (type.Key == picked)
                _types.Select(_typeNames.Count);
        }
    }
}
