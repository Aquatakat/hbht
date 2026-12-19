using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The quest atlas for one record (<see cref="QuestIndex"/>): what sets and reads a flag, or which
/// flags a script, trigger, map object or journal entry reads and sets, and the graph around it. Edges point
/// the way things happen: from what sets a flag, to the flag, to what reads it.
/// </summary>
public partial class AtlasView : VBoxContainer
{
    private const int NodeLimit = 160;
    private const float NodeWidth = 260, ColumnGap = 110, RowGap = 16;

    private readonly Tree _uses = new()
    {
        Columns = 4,
        HideRoot = true,
        SelectMode = Tree.SelectModeEnum.Row,
        ColumnTitlesVisible = true,
        CustomMinimumSize = new Vector2(0, 200),
    };
    private readonly OptionButton _direction = new() { TooltipText = "Which way to follow the edges" };
    private readonly SpinBox _depth = new() { MinValue = 1, MaxValue = 8, Value = 2, TooltipText = "How many steps to follow" };
    private readonly CheckBox _hideEngine = new() { Text = "Hide engine flags", ButtonPressed = true, TooltipText = "Leave out the flags the engine writes its state into, such as the time of day." };
    private readonly Label _info = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly GraphEdit _graph = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill,
        MinimapEnabled = true,
        ShowGrid = false,
        ZoomMin = 0.1f,
    };
    private readonly Dictionary<RecordId, GraphNode> _nodes = [];

    private bool _centred;
    private PluginCatalog? _catalog;
    private QuestIndex? _index;
    private Action<RecordId>? _open;
    private IReadOnlyList<RecordId> _keys = [];
    private HashSet<RecordId> _engine = [];

    public AtlasView()
    {
        AddThemeConstantOverride("separation", 6);
        string[] titles = ["Does", "Record", "Where", "Summary"];
        for (var c = 0; c < titles.Length; c++)
        {
            _uses.SetColumnTitle(c, titles[c]);
            _uses.SetColumnClipContent(c, true);
            _uses.SetColumnExpand(c, c == 3);
        }
        _uses.SetColumnCustomMinimumWidth(0, 290);
        _uses.SetColumnCustomMinimumWidth(1, 190);
        _uses.SetColumnCustomMinimumWidth(2, 150);
        _uses.ItemActivated += () =>
        {
            if (_uses.GetSelected()?.GetMetadata(1).AsString() is { } text && RecordId.TryParse(text, out var id))
                Callable.From(() => _open?.Invoke(id)).CallDeferred();
        };
        AddChild(_uses);

        var bar = new HBoxContainer();
        _direction.AddItem("Upstream: what leads to it", 0);
        _direction.AddItem("Downstream: what it leads to", 1);
        _direction.AddItem("Both", 2);
        _direction.Selected = 2;
        _direction.ItemSelected += _ => Redraw();
        _depth.ValueChanged += _ => Redraw();
        _hideEngine.Toggled += _ => Redraw();
        bar.AddChild(_direction);
        bar.AddChild(new Label { Text = "Steps" });
        bar.AddChild(_depth);
        bar.AddChild(_hideEngine);
        bar.AddChild(_info);
        AddChild(bar);
        AddChild(_graph);
        // A graph drawn with another tab in front has no size to centre in until it's seen.
        VisibilityChanged += () =>
        {
            if (!_centred && IsVisibleInTree())
                Callable.From(Center).CallDeferred();
        };
        GraphMenu.MoveToBottom(_graph);
    }

    /// <summary>Shows nothing, as where there's no atlas.</summary>
    public void Clear()
    {
        (_catalog, _index, _keys, Count) = (null, null, [], 0);
        _uses.Clear();
        ClearGraph();
        _info.Text = "";
    }

    /// <summary>Shows a record's uses and graph. A map is shown through its objects.</summary>
    /// <param name="followsEdit">Whether it's what's shown already, after an edit, so the graph is looked at where it was.</param>
    public void Show(PluginCatalog catalog, QuestIndex index, RecordId id, Action<RecordId> open, bool followsEdit = false)
    {
        followsEdit &= _index is not null;
        var (zoom, scroll) = (_graph.Zoom, _graph.ScrollOffset);
        (_catalog, _index, _open) = (catalog, index, open);
        _engine = [.. catalog.Plugins.All<StateFlagsRecord>(RecordTypes.StateFlags).SelectMany(s => index.UsesBy(s.Id)).Select(u => u.Flag)];
        _keys = id.Type == RecordTypes.Chunk && catalog.Plugins.TryGet<ChunkRecord>(id) is { } map
            ? [.. map.Objects.Select(map.ObjectId)]
            : [id];
        ListUses();
        DrawGraph();
        if (followsEdit && _centred)
            Callable.From(() => { (_graph.Zoom, _graph.ScrollOffset) = (zoom, scroll); }).CallDeferred();
        else
            Callable.From(Center).CallDeferred();
    }

    /// <summary>How many uses <see cref="Show"/> listed, for the tab's title.</summary>
    public int Count { get; private set; }

    private void ListUses()
    {
        _uses.Clear();
        var root = _uses.CreateItem();
        Count = 0;
        foreach (var key in _keys)
        {
            // A flag's own uses, then what the record does with other flags.
            foreach (var use in _index!.UsesOf(key))
                Row(root, Does(use, flagFirst: true), use.By, use);
            foreach (var use in _index.UsesBy(key))
                Row(root, Does(use, flagFirst: false), use.Flag, use, key == _keys[0] && _keys.Count == 1 ? null : key);
            // What starts a script, and what a map object or a script starts.
            foreach (var starter in _index.StartersOf(key))
                Row(root, starter.At is null ? "started by" : "lines taken by", starter.By, starter.At);
            foreach (var starter in _index.StartedBy(key))
                Row(root, starter.At is null ? "starts" : "takes lines from", starter.Script, starter.At, key == _keys[0] && _keys.Count == 1 ? null : key);
        }
        if (Count == 0)
            _uses.CreateItem(root).SetText(3, "Nothing here reads or sets a flag.");
    }

    private void Row(TreeItem root, string does, RecordId other, FlagUse use, RecordId? of = null) =>
        Row(root, does, other, use.At, of);

    private void Row(TreeItem root, string does, RecordId other, int? at, RecordId? of = null)
    {
        var row = _uses.CreateItem(root);
        row.SetText(0, does);
        row.SetTooltipText(0, does);
        row.SetText(1, other.ToString());
        row.SetMetadata(1, other.ToString());
        row.SetTooltipText(1, other.ToString());
        row.SetText(2, at is { } node ? $"node {node}" : of is { } key ? key.ShortName
            : other.Type == RecordTypes.Trigger ? _catalog!.Plugins.TryGet<TriggerRecord>(other)?.On ?? "" : "");
        var summary = other.Type == RecordTypes.MapObject ? Summary(other) : _catalog!.Find(other)?.Summary ?? "";
        row.SetText(3, summary);
        row.SetTooltipText(3, summary);
        Count++;
    }

    /// <summary>What a use does, said from the flag's side or from the user's.</summary>
    private static string Does(FlagUse use, bool flagFirst)
    {
        var verb = use.Access switch
        {
            FlagAccess.Set => flagFirst ? "set by" : "sets",
            FlagAccess.Clear => flagFirst ? "cleared by" : "clears",
            _ => flagFirst ? "read by" : "reads",
        };
        var how = use.Role switch
        {
            FlagRole.ScriptOp => use.Access == FlagAccess.Read ? "a check" : "an op",
            FlagRole.TriggerOp => use.Access == FlagAccess.Read ? "a trigger's condition" : "a trigger",
            FlagRole.TriggerSubject => "a trigger about its battle",
            FlagRole.BattleSpared => "a trigger sparing the loss",
            FlagRole.ScriptDone => "the end",
            FlagRole.CinematicDone => "the cinematic's end",
            FlagRole.ScriptBattle => "keying its battle's rules",
            FlagRole.ItemGiven => "giving a key item",
            FlagRole.ItemTaken => "taking a key item",
            FlagRole.KeyItem => "the key item, gained",
            FlagRole.MemberAdded => "a member joining",
            FlagRole.MemberRemoved => "a member leaving",
            FlagRole.Member => "the member, joining, leaving or dying",
            FlagRole.DerivedInput => "a formula",
            FlagRole.JournalListed => "the journal entry it lists",
            FlagRole.ObjectVisible => use.Inverted ? "a gate, while clear" : "a gate",
            FlagRole.ObjectEnabled => use.Inverted ? "whether it works, while clear" : "whether it works",
            FlagRole.ObjectUsed => "using it",
            FlagRole.PartyBeaten => use.Access == FlagAccess.Read ? "the party's gone while set" : "beating the party",
            FlagRole.PartyTalkedTo => "talking to it",
            FlagRole.PartyFought => "winning its dialogue's battle",
            FlagRole.ContainerOpened => use.Access == FlagAccess.Read ? "empty while set" : "opening it",
            FlagRole.ContainerExploded => use.Access == FlagAccess.Read ? "destroyed while set" : "its trap going off",
            FlagRole.DoorLocked => "unlocked while set",
            FlagRole.DoorUnlocked => "picking its lock",
            FlagRole.TrapArmed => "disarmed while set",
            FlagRole.TrapDisarmed => "disarming it",
            FlagRole.SecretFound => use.Access == FlagAccess.Read ? "a secret door, found while set" : "finding the secret door",
            FlagRole.TripwireSets => "a tripwire",
            FlagRole.BossFlag => "winning a battle with the boss",
            FlagRole.Engine => "the engine",
            FlagRole.ChunkEntered => "entering a chunk in the region",
            FlagRole.Lua => "a Lua handler",
            _ => use.Role.ToString(),
        };
        return $"{verb} ({how})";
    }

    // ---- The graph ------------------------------------------------------------------------------

    private void Redraw()
    {
        DrawGraph();
        Callable.From(Center).CallDeferred();
    }

    private void ClearGraph()
    {
        _graph.ClearConnections();
        foreach (var node in _nodes.Values)
        {
            _graph.RemoveChild(node);
            node.QueueFree();
        }
        _nodes.Clear();
    }

    private void DrawGraph()
    {
        if (_index is null || _catalog is null)
            return;
        ClearGraph();

        // Each record's column is its signed distance: upstream to the left, downstream to the right.
        var column = _keys.ToDictionary(k => k, _ => 0);
        var edges = new HashSet<QuestEdge>();
        var directions = _direction.Selected switch { 0 => new[] { -1 }, 1 => [1], _ => [-1, 1] };
        foreach (var direction in directions)
        {
            var frontier = _keys.ToList();
            for (var step = 1; step <= (int)_depth.Value && frontier.Count > 0 && column.Count < NodeLimit; step++)
            {
                var next = new List<RecordId>();
                foreach (var key in frontier)
                {
                    foreach (var edge in direction < 0 ? _index.Upstream(key) : _index.Downstream(key))
                    {
                        var other = direction < 0 ? edge.From : edge.To;
                        if (_hideEngine.ButtonPressed && (_engine.Contains(other) || other.Type == RecordTypes.StateFlags))
                            continue;
                        if (!column.ContainsKey(other))
                        {
                            if (column.Count >= NodeLimit)
                                continue;
                            column[other] = direction * step;
                            next.Add(other);
                        }
                        edges.Add(edge);
                    }
                }
                frontier = next;
            }
        }

        var tops = new Dictionary<int, float>();
        foreach (var (key, x) in column.OrderBy(c => c.Value))
        {
            var node = GraphNodeFor(key);
            var top = tops.GetValueOrDefault(x);
            node.PositionOffset = new Vector2(x * (NodeWidth + ColumnGap), top);
            tops[x] = top + 110 + RowGap;
            _nodes[key] = node;
            _graph.AddChild(node);
        }
        foreach (var edge in edges)
        {
            if (_nodes.ContainsKey(edge.From) && _nodes.ContainsKey(edge.To))
                _graph.ConnectNode(_nodes[edge.From].Name, 0, _nodes[edge.To].Name, 0);
        }
        _info.Text = $"{_nodes.Count} records{(column.Count >= NodeLimit ? $" (the limit, {NodeLimit})" : "")}";
    }

    private GraphNode GraphNodeFor(RecordId key)
    {
        var focused = _keys.Contains(key);
        var color = key.Type switch
        {
            RecordTypes.Flag => _catalog!.Plugins.TryGet<FlagRecord>(key)?.Formula is null ? new Color(0.88f, 0.69f, 0.29f) : new Color(0.77f, 0.54f, 0.94f),
            RecordTypes.Script => new Color(0.44f, 0.66f, 1f),
            RecordTypes.MapObject => new Color(0.49f, 0.81f, 0.54f),
            RecordTypes.Journal => new Color(0.9f, 0.9f, 0.9f),
            RecordTypes.Trigger => new Color(0.95f, 0.5f, 0.45f),
            _ => new Color(0.6f, 0.62f, 0.67f),
        };
        var node = new GraphNode
        {
            Name = "r" + _nodes.Count.ToString(CultureInfo.InvariantCulture),
            Title = Title(key),
            Selected = focused,
            TooltipText = key.ToString(),
        };
        var style = new StyleBoxFlat { BgColor = focused ? color : color.Darkened(0.55f), ContentMarginLeft = 8, ContentMarginTop = 4, ContentMarginBottom = 4 };
        node.AddThemeStyleboxOverride("titlebar", style);
        node.AddThemeStyleboxOverride("titlebar_selected", style);
        var open = new Button
        {
            Text = PluginCatalog.Truncate(Summary(key), 90),
            TooltipText = $"Open {key}",
            Flat = true,
            Alignment = HorizontalAlignment.Left,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(NodeWidth, 0),
        };
        open.Pressed += () => _open?.Invoke(key);
        node.AddChild(open);
        node.SetSlot(0, true, 0, color, true, 0, color);
        return node;
    }

    private string Title(RecordId key) => key.Type switch
    {
        RecordTypes.Flag => $"Flag {key.ShortName}",
        RecordTypes.Script => $"Script {key.ShortName}",
        RecordTypes.Trigger => $"Trigger {key.ShortName}",
        RecordTypes.MapObject => $"Object {key.ShortName}",
        RecordTypes.Journal => $"Journal {key.ShortName}",
        _ => key.ToString(),
    };

    private string Summary(RecordId key)
    {
        if (key.Type == RecordTypes.MapObject)
            return _catalog!.Describe(key);
        var summary = _catalog!.Find(key)?.Summary;
        return !string.IsNullOrEmpty(summary) ? summary : key.Type == RecordTypes.Flag ? "Plain flag" : key.ToString();
    }

    /// <summary>Scrolls to the record shown.</summary>
    private void Center()
    {
        _centred = IsVisibleInTree();
        if (_centred && _keys.Count > 0 && _nodes.TryGetValue(_keys[0], out var node) && _graph.Size.X > 0)
            _graph.ScrollOffset = (node.PositionOffset + node.Size / 2) * _graph.Zoom - _graph.Size / 2;
    }
}
