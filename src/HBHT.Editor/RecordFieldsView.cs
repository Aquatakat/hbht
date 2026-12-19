using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A record's merged JSON as a tree, with the plugins that set each top-level field. Branches are
/// filled in when first expanded, a moment after the click, as a Tree makes no items during one, and long lists come in pages. A field naming a record is a link:
/// double-click it to open that record.
/// </summary>
public partial class RecordFieldsView : Tree
{
    private const int PageSize = 256;
    private static readonly Color LinkColor = new(0.5f, 0.72f, 1f);
    private static readonly Color MissingLinkColor = new(0.5f, 0.72f, 1f, 0.6f);

    private readonly Dictionary<TreeItem, Action<TreeItem>> _pending = [];
    private Func<RecordId, bool> _exists = _ => false;

    public RecordFieldsView()
    {
        Columns = 3;
        HideRoot = true;
        ColumnTitlesVisible = true;
        SetColumnTitle(0, "Field");
        SetColumnTitle(1, "Value");
        SetColumnTitle(2, "Set by");
        SetColumnExpandRatio(0, 2);
        SetColumnExpandRatio(1, 3);
        SetColumnExpand(2, false);
        SetColumnCustomMinimumWidth(2, 140);
        SelectMode = SelectModeEnum.Row;
        ItemCollapsed += OnItemCollapsed;
        ItemActivated += () =>
        {
            // Once the click is over, as what it opens may be shown in this tree.
            if (GetSelected()?.GetMetadata(1).AsString() is { Length: > 0 } text && RecordId.TryParse(text, out var id))
                Callable.From(() => Opened?.Invoke(id)).CallDeferred();
        };
    }

    /// <summary>A link was double-clicked.</summary>
    public event Action<RecordId>? Opened;

    /// <param name="setBy">The plugins that set a top-level field, in load order.</param>
    /// <param name="exists">Whether a record or asset is there to open, for how its links are drawn.</param>
    /// <param name="followsEdit">Whether it's what's shown already, after an edit: what's open stays open, and the list where it was scrolled to.</param>
    public void Show(JsonObject? record, Func<string, IReadOnlyList<string>> setBy, Func<RecordId, bool> exists, bool followsEdit = false)
    {
        var open = followsEdit && GetRoot() is { } was ? Expanded(was) : [];
        var selected = followsEdit && GetSelected() is { } picked ? PathOf(picked) : null;
        var scroll = followsEdit ? ScrollBar()?.Value ?? 0 : 0;
        Fill(record, setBy, exists);
        if (!followsEdit)
            return;
        // Outer ones come first.
        foreach (var path in open)
        {
            if (At(path) is { } item)
            {
                Fill(item);
                item.Collapsed = false;
            }
        }
        if (selected is not null && At(selected) is { } again)
            again.Select(0);
        // Once the items have been laid out, which is when the bar knows how far it goes.
        Callable.From(() => ScrollBar()?.SetDeferred(Godot.Range.PropertyName.Value, scroll)).CallDeferred();
    }

    private VScrollBar? ScrollBar() => GetChildren(includeInternal: true).OfType<VScrollBar>().FirstOrDefault();

    /// <summary>The items that are open, by the fields that lead to them.</summary>
    private static List<string[]> Expanded(TreeItem of)
    {
        var open = new List<string[]>();
        foreach (var item in of.GetChildren().Where(i => !i.Collapsed && i.GetFirstChild() is not null))
        {
            open.Add(PathOf(item));
            open.AddRange(Expanded(item));
        }
        return open;
    }

    private static string[] PathOf(TreeItem item)
    {
        var path = new List<string>();
        for (var at = item; at.GetParent() is { } parent; at = parent)
            path.Insert(0, at.GetText(0));
        return [.. path];
    }

    private TreeItem? At(string[] path) => path.Aggregate(GetRoot(), (at, name) => at?.GetChildren().FirstOrDefault(c => c.GetText(0) == name)!);

    private void Fill(JsonObject? record, Func<string, IReadOnlyList<string>> setBy, Func<RecordId, bool> exists)
    {
        Clear();
        _pending.Clear();
        _exists = exists;
        var root = CreateItem();
        if (record is null)
            return;
        foreach (var (field, value) in record)
        {
            // The record's own ID isn't a link.
            var item = field == "id" ? Add(root, field, value?.ToString()) : Add(root, field, value);
            item.SetText(2, string.Join(" → ", setBy(field)));
        }
    }

    private TreeItem Add(TreeItem parent, string name, string? text)
    {
        var item = CreateItem(parent);
        item.SetText(0, name);
        item.SetText(1, text ?? "");
        return item;
    }

    private TreeItem Add(TreeItem parent, string name, JsonNode? node)
    {
        var item = CreateItem(parent);
        item.SetText(0, name);
        item.SetText(1, Value(node));
        item.SetTooltipText(1, item.GetText(1));
        switch (node)
        {
            case JsonObject o when o.Count > 0:
                Defer(item, i =>
                {
                    foreach (var (key, value) in o)
                        Add(i, key, value);
                });
                break;
            case JsonArray a when a.Count > 0 && !IsInline(a):
                Defer(item, i => AddItems(i, a, 0, a.Count));
                break;
            case JsonValue v when v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id):
                item.SetMetadata(1, text);
                item.SetCustomColor(1, _exists(id) ? LinkColor : MissingLinkColor);
                item.SetTooltipText(1, _exists(id) ? "Double-click to open." : "No plugin has this yet. Double-click to see what names it.");
                break;
        }
        return item;
    }

    private void AddItems(TreeItem parent, JsonArray array, int start, int count)
    {
        if (count <= PageSize)
        {
            for (var i = start; i < start + count; i++)
                Add(parent, $"[{i}]", array[i]);
            return;
        }
        var step = PageSize;
        while (count > step * PageSize)
            step *= PageSize;
        for (var s = start; s < start + count; s += step)
        {
            var (first, n) = (s, Math.Min(step, start + count - s));
            var page = CreateItem(parent);
            page.SetText(0, $"[{first}…{first + n - 1}]");
            Defer(page, i => AddItems(i, array, first, n));
        }
    }

    /// <summary>Makes an item expandable, filling it in when first expanded.</summary>
    private void Defer(TreeItem item, Action<TreeItem> fill)
    {
        // A placeholder child makes the item expandable until it's filled in.
        CreateItem(item);
        _pending[item] = fill;
        item.Collapsed = true;
    }

    private void OnItemCollapsed(TreeItem item)
    {
        if (!item.Collapsed && _pending.ContainsKey(item))
            Callable.From(() => Fill(item)).CallDeferred();
    }

    private void Fill(TreeItem item)
    {
        // Another record may be shown by now, which clears what was to be filled in with its items.
        if (!_pending.Remove(item, out var fill))
            return;
        item.GetFirstChild()?.Free();
        fill(item);
    }

    /// <summary>Short lists of numbers, such as vectors and colours, go on one line.</summary>
    private static bool IsInline(JsonArray a) => a.Count <= 4 && a.All(n => n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number);

    private static string Value(JsonNode? node) => node switch
    {
        null => "null",
        JsonArray a when IsInline(a) => "[" + string.Join(", ", a.Select(n => n!.ToJsonString())) + "]",
        JsonArray a => string.Create(CultureInfo.InvariantCulture, $"{a.Count:N0} items"),
        // A map object reads as its type and index.
        JsonObject o when o["type"] is JsonValue t && o["index"] is JsonValue i => $"{t} {i}",
        JsonObject o => o.Count == 1 ? "1 field" : $"{o.Count} fields",
        JsonValue v when v.TryGetValue(out string? s) => s,
        _ => node.ToJsonString(),
    };
}
