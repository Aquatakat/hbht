using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Everything the mod says against what's beneath it (<see cref="ModSession.Changes"/>): each record, and in it each field, what it is without the mod and what it is now.
/// Each can be set back. Activating one opens its record at the field.
/// </summary>
public partial class ChangesView : VBoxContainer
{
    // A record with more than this says how many more there are, as one made by hand never has.
    private const int MostFields = 400;

    private static readonly Color Added = new(0.6f, 0.86f, 0.6f), Changed = new(0.95f, 0.85f, 0.6f), Removed = new(0.95f, 0.62f, 0.58f), Dim = new(1, 1, 1, 0.6f);

    private readonly Tree _rows = new()
    {
        Columns = 4, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row, SizeFlagsVertical = SizeFlags.ExpandFill,
    };
    private readonly Label _empty = new() { Text = "The mod doesn't say anything yet.", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ExpandFill, Modulate = Dim };
    // What's folded up, so that it stays so over an edit. A record of the mod's own starts that way, as it's all its own.
    private readonly Dictionary<RecordId, bool> _folded = [];
    private readonly Dictionary<TreeItem, (RecordChange Record, string? Path)> _about = [];
    private ModSession? _session;
    private bool _isStale;
    private ValueWords? _words;

    public ChangesView()
    {
        string[] titles = ["Record and field", "Beneath", "Now", ""];
        for (var c = 0; c < titles.Length; c++)
        {
            _rows.SetColumnTitle(c, titles[c]);
            _rows.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            _rows.SetColumnClipContent(c, true);
            _rows.SetColumnExpand(c, c < 3);
        }
        _rows.SetColumnCustomMinimumWidth(3, 34);
        _rows.ItemActivated += () =>
        {
            if (_rows.GetSelected() is { } item && _about.TryGetValue(item, out var about))
                Callable.From(() => Opened?.Invoke(MapObjects.Within(about.Record.Id, about.Path), about.Path)).CallDeferred();
        };
        _rows.ButtonClicked += (item, _, _, button) =>
        {
            if (button == (long)MouseButton.Left)
                SetBack(item);
        };
        _rows.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Delete } || _rows.GetSelected() is not { } item)
                return;
            // One of a list's elements isn't set back alone, and has no button that says it would be.
            if (!(item.GetParent() is { } over && _about.TryGetValue(over, out var list) && list.Path is not null))
                SetBack(item);
            _rows.AcceptEvent();
        };
        _rows.ItemCollapsed += item =>
        {
            if (_about.TryGetValue(item, out var about) && about.Path is null)
                _folded[about.Record.Id] = item.Collapsed;
        };
        AddChild(_empty);
        AddChild(_rows);
        VisibilityChanged += CatchUp;
    }

    /// <summary>A record, or an object of a chunk's, was double-clicked, with the field's setter path in the record where it was a field.</summary>
    public event Action<RecordId, string?>? Opened;

    /// <summary>A record, or a field of it, is to be set back, once whatever was clicked is done.</summary>
    public event Action<RecordId, string?>? SetBackPressed;

    /// <summary>Shows a session's changes, or those it has now, once it's in sight.</summary>
    public void Show(ModSession? session)
    {
        if (_session != session)
            _folded.Clear();
        (_session, _isStale) = (session, true);
        CatchUp();
    }

    private void SetBack(TreeItem item)
    {
        if (_about.TryGetValue(item, out var about) && (about.Path is null || about.Record.Kind != ChangeKind.Added))
            Callable.From(() => SetBackPressed?.Invoke(about.Record.Id, about.Path)).CallDeferred();
    }

    private void CatchUp()
    {
        if (!_isStale || !IsVisibleInTree())
            return;
        _isStale = false;
        var bar = _rows.GetChildren(includeInternal: true).OfType<VScrollBar>().FirstOrDefault();
        var at = bar?.Value ?? 0;
        (RecordId, string?)? selected = _rows.GetSelected() is { } was && _about.TryGetValue(was, out var picked) ? (picked.Record.Id, picked.Path) : null;
        _about.Clear();
        _rows.Clear();
        _words = null;
        var changes = _session?.Changes ?? [];
        _rows.Visible = changes.Count > 0;
        _empty.Visible = changes.Count == 0;
        var root = _rows.CreateItem();
        foreach (var change in changes)
            Add(root, change);
        if (selected is { } again && _about.FirstOrDefault(a => a.Value.Record.Id == again.Item1 && a.Value.Path == again.Item2).Key is { } row)
            row.Select(0);
        if (bar is not null)
            Callable.From(() => bar.SetDeferred(Godot.Range.PropertyName.Value, at)).CallDeferred();
    }

    private void Add(TreeItem root, RecordChange change)
    {
        var own = change.Kind == ChangeKind.Added;
        _words ??= new ValueWords(_session!.Catalog);
        var type = change.Id.Type;
        var isAsset = AssetCheck.ExtensionOf(type) is not null;
        var row = Row(root, change.Kind, $"{RecordTab.TitleOf(_session!.Catalog, change.Id)}  ({change.Id})", own || isAsset ? "" : $"{change.Fields.Count:N0} {(change.Fields.Count == 1 ? "change" : "changes")}",
            type == RecordTypes.Lua ? "a Lua file of the mod's own" : isAsset ? own ? "a file of the mod's own" : "the mod's file in its place" : own ? "a record of the mod's own" : "");
        if (type == RecordTypes.Lua)
            row.SetTooltipText(2, _session.Catalog.Find(change.Id)?.Summary ?? "");
        if (!own && !isAsset && change.Fields.Count == 0)
            row.SetText(2, "a patch that says only what's so without it");
        _about[row] = (change, null);
        row.AddButton(3, Icons.Back, tooltipText: own ? $"Take {change.Id} out of the mod" : $"Take out every change to {change.Id}");
        foreach (var field in change.Fields.Take(MostFields))
        {
            var line = Row(row, field.Kind, _words.Path(type, field.Path), own ? "" : _words.Of(field.Beneath, type, field.Path), _words.Of(field.Now, type, field.Path));
            line.SetTooltipText(0, $"{field.Path}: {field.Kind.ToString().ToLowerInvariant()}");
            _about[line] = (change, field.Path);
            line.SetTooltipText(1, Whole(field.Beneath));
            line.SetTooltipText(2, Whole(field.Now));
            if (!own)
                line.AddButton(3, Icons.Back, tooltipText: field.Kind == ChangeKind.Added ? $"Take {field.Path} out again" : $"Set {field.Path} back to what it is beneath (Delete)");
            foreach (var element in field.Elements)
            {
                var part = Row(line, element.Kind, $"{(element.Is ?? element.Was) + 1}.", _words.Of(element.Beneath, type, $"{field.Path}[0]"), _words.Of(element.Now, type, $"{field.Path}[0]"));
                _about[part] = (change, field.Path);
                part.SetTooltipText(1, Whole(element.Beneath));
                part.SetTooltipText(2, Whole(element.Now));
            }
        }
        if (change.Fields.Count > MostFields)
            _rows.CreateItem(row).SetText(0, $"and {change.Fields.Count - MostFields:N0} more");
        row.Collapsed = _folded.GetValueOrDefault(change.Id, own);
    }

    private TreeItem Row(TreeItem parent, ChangeKind kind, string what, string beneath, string now)
    {
        var row = _rows.CreateItem(parent);
        var (sign, colour) = kind switch { ChangeKind.Added => ("+", Added), ChangeKind.Removed => ("−", Removed), _ => ("~", Changed) };
        row.SetText(0, $"{sign} {what}");
        row.SetTooltipText(0, $"{what}: {kind.ToString().ToLowerInvariant()}");
        row.SetText(1, beneath);
        row.SetText(2, now);
        row.SetCustomColor(0, colour);
        row.SetCustomColor(1, Dim);
        return row;
    }

    private static string Whole(JsonNode? value)
    {
        if (value is null)
            return "Nothing";
        var text = value is JsonValue v && v.TryGetValue(out string? said) ? said : value.ToJsonString(PluginJson.Options);
        return text.Length <= 2000 ? text : string.Create(CultureInfo.InvariantCulture, $"{text[..2000]}\n… {text.Length - 2000:N0} more characters");
    }
}
