using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>The record as merged, as a tree, with who set each field (<see cref="RecordFieldsView"/>).</summary>
public partial class FieldsPage : RecordPage
{
    private readonly RecordFieldsView _fields = new();

    public FieldsPage()
    {
        _fields.Opened += id => Tab.Open(id);
        AddChild(_fields);
    }

    public override Task ShowAsync(Showing showing)
    {
        Look(() =>
        {
            var (plugins, id) = (showing.Plugins, showing.Record);
            var isObject = id.Type == RecordTypes.MapObject;
            // A map object's fields are its chunk record's.
            var json = isObject ? MapObjects.Json(plugins, id) : plugins.GetJson(id);
            _fields.Show(json, field => isObject ? plugins.Setters(ChunkRecord.ChunkOf(id), $"{MapObjects.PathOf(id)}.{field}") : plugins.Setters(id, field),
                other => showing.Catalog.Find(other) is not null || other.Type == RecordTypes.MapObject, showing.Again);
        });
        return Task.CompletedTask;
    }
}

/// <summary>The record as JSON to change by hand (<see cref="JsonPanel"/>).</summary>
public partial class JsonPage : RecordPage
{
    private JsonPanel? _json;

    public override Task ShowAsync(Showing showing)
    {
        if (_json is null)
        {
            AddChild(_json = new JsonPanel(State.Session, Tab.Typed));
            _json.UndoPressed += Tab.PressUndo;
        }
        // The text of a chunk takes a while to lay out, so it isn't for an edit elsewhere.
        Look(() =>
        {
            _ = showing.Plugins.GetJson(showing.Record.Type == RecordTypes.MapObject ? ChunkRecord.ChunkOf(showing.Record) : showing.Record);
            _json.Show(showing.Record);
        });
        return Task.CompletedTask;
    }
}

/// <summary>Which records name this one, and where.</summary>
public partial class UsedByPage : RecordPage
{
    private readonly Tree _rows = new()
    {
        Columns = 3, HideRoot = true, ColumnTitlesVisible = true, SelectMode = Tree.SelectModeEnum.Row,
    };

    public UsedByPage()
    {
        string[] titles = ["Record", "Fields", "Summary"];
        for (var c = 0; c < titles.Length; c++)
        {
            _rows.SetColumnTitle(c, titles[c]);
            _rows.SetColumnClipContent(c, true);
        }
        _rows.SetColumnExpand(0, false);
        _rows.SetColumnCustomMinimumWidth(0, 190);
        _rows.ItemActivated += () =>
        {
            // Once the click is over, as what it opens fills this list again, and a Tree makes no items during one.
            if (_rows.GetSelected()?.GetMetadata(0).AsString() is { } text && RecordId.TryParse(text, out var id))
                Callable.From(() => Tab.Open(id)).CallDeferred();
        };
        AddChild(_rows);
    }

    public override Task ShowAsync(Showing showing)
    {
        var scroll = showing.Again ? _rows.GetChildren(includeInternal: true).OfType<VScrollBar>().FirstOrDefault() : null;
        var at = scroll?.Value ?? 0;
        Look(() =>
        {
            _rows.Clear();
            var root = _rows.CreateItem();
            foreach (var group in showing.Catalog.ReferencesTo(showing.Record).GroupBy(r => r.From))
            {
                var paths = group.Select(r => r.Path).ToList();
                var row = _rows.CreateItem(root);
                row.SetText(0, group.Key.ToString());
                row.SetMetadata(0, group.Key.ToString());
                row.SetText(1, paths.Count <= 3 ? string.Join(", ", paths) : $"{string.Join(", ", paths.Take(3))} and {paths.Count - 3:N0} more");
                row.SetTooltipText(1, string.Join("\n", paths.Take(40)) + (paths.Count > 40 ? "\n…" : ""));
                row.SetText(2, showing.Catalog.Find(group.Key)?.Summary ?? "");
            }
        });
        if (scroll is not null)
            Callable.From(() => scroll.SetDeferred(Godot.Range.PropertyName.Value, at)).CallDeferred();
        return Task.CompletedTask;
    }
}

/// <summary>What the quest atlas has of the record (<see cref="AtlasView"/>), a moment behind an edit.</summary>
public partial class AtlasPage : RecordPage
{
    private readonly AtlasView _atlas = new();
    private QuestIndex? _shown;

    public AtlasPage() => AddChild(_atlas);

    public override bool IsOfTheAtlas => true;

    /// <summary>After an edit it's shown again only once the atlas has caught up.</summary>
    public override bool Stays => State.Session.Quests == _shown;

    public override Task ShowAsync(Showing showing)
    {
        _shown = State.Session.Quests;
        if (_shown is null)
            _atlas.Clear();
        else
            _atlas.Show(showing.Catalog, _shown, showing.Record, id => Tab.Open(id, PageSlot.Atlas), showing.Again);
        return Task.CompletedTask;
    }
}
