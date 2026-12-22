using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>The record's fields to read and change (<see cref="FormView"/>), or for an asset with none, what there is instead.</summary>
public partial class FieldsPage : RecordPage
{
    private readonly FormView _form;
    private readonly VBoxContainer _lacks = new() { Visible = false, Alignment = BoxContainer.AlignmentMode.Center };
    private readonly Button _need = new() { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, TooltipText = "Add it to the plugins the mod needs, so that its records can be named and changed." };
    private readonly Label _none = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.6f),
    };
    private PluginManifest? _lacking;

    public FieldsPage() : this(new FormView())
    {
    }

    /// <summary>A page over a form that's laid out for it.</summary>
    protected FieldsPage(FormView form)
    {
        _form = form;
        _form.Opened += id => Tab.Open(id, id.Type is RecordTypes.Chunk or RecordTypes.MapObject ? PageSlot.Preview : PageSlot.Fields);
        _form.OpenedAt += (file, function) => Tab.OpenAt(file, function);
        _form.ModWanted += isNew => Tab.Press(isNew ? ModBar.Command.New : ModBar.Command.Open);
        _form.UndoPressed += undo => Tab.PressUndo(undo);
        _form.Said += text => Tab.Say(text);
        _form.ElementRenamed += path => Tab.Pick(ChunkRecord.ObjectId(_form.Form.Record, path.Name));
        _need.Pressed += () => Do(() => new ModDetails(State.Session).Need(_lacking!.Id, true));
        AddChild(_form);
        _lacks.AddChild(_none);
        _lacks.AddChild(_need);
        AddChild(_lacks);
    }

    /// <summary>The form, for a page of its own to give it its controls.</summary>
    protected FormView Fields => _form;

    /// <summary>Brings a page's own controls up to the record, before the form is.</summary>
    protected virtual void Fill(Showing showing)
    {
    }

    /// <summary>Does something to the mod, and says along the bottom what's wrong where it can't be.</summary>
    protected void Do(Action act)
    {
        try
        {
            act();
        }
        catch (ModEditException e)
        {
            Tab.Say(e.Message);
        }
    }

    protected static RecordId? Link(System.Text.Json.Nodes.JsonNode? value) => RecordId.TryParse(value?.ToString(), out var id) ? id : null;

    protected static string Count(int n, string one) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n:N0} {one}{(n == 1 ? "" : "s")}");

    /// <inheritdoc/>
    public override void PointAt(string path) => Form?.PointAt(path);

    /// <summary>The form, or null for a record with none.</summary>
    public FormView? Form => _form.Visible ? _form : null;

    /// <summary>Never, as it's quick, and shows what other records say: the names of those it links to, their being there, and what's wrong.</summary>
    public override bool Stays => false;

    /// <summary>What's wrong with a record may be found only as the rest is checked, behind the edit.</summary>
    public override bool IsOfTheAtlas => true;

    public override Task ShowAsync(Showing showing)
    {
        var id = showing.Record;
        var there = id.Type == RecordTypes.MapObject ? MapObjects.Json(showing.Plugins, id) is not null : RecordTypes.ClassOf(id.Type) is not null && showing.Plugins.GetJson(id) is not null;
        (_form.Visible, _lacks.Visible) = (there, !there);
        if (there)
        {
            _form.Typed = Tab.TypedFields;
            Fill(showing);
            _form.Show(State.Session, id);
            return Task.CompletedTask;
        }
        _lacking = showing.Catalog.Find(id) is null ? ModDetails.Lacking(State.Session, id) : null;
        _none.Text = showing.Catalog.Find(id) is not null ? $"{FieldWords.Label(FieldWords.TypeName(id.Type))} {id.ShortName} is a file, with no fields of its own."
            : _lacking is { } mod ? $"{id} is of {mod.Name}, which is installed but which the mod doesn't say it needs." : $"There's no {id}.";
        _need.Visible = _lacking is not null;
        _need.Text = $"Have the mod need {_lacking?.Name}";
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
            // What no record has to name says so, so that it isn't taken for something left out.
            if (MenuImages.Of(showing.Record) is { } drawn)
                Say(root, "The game's own code", $"Draws it by its ID: {drawn}.");
            else if (showing.Record.Type == RecordTypes.Image && root.GetChildCount() == 0)
                Say(root, "Nothing", "Nothing in the game uses it.");
        });
        if (scroll is not null)
            Callable.From(() => scroll.SetDeferred(Godot.Range.PropertyName.Value, at)).CallDeferred();
        return Task.CompletedTask;
    }

    /// <summary>A row that's no record's, and opens nothing.</summary>
    private void Say(TreeItem root, string who, string what)
    {
        var row = _rows.CreateItem(root);
        row.SetText(0, who);
        row.SetMetadata(0, "");
        row.SetText(2, what);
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
