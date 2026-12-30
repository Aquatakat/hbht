using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Finding the way about a map: going to a place by its name, and back to where it was looked at from.
public partial class MapSetView
{
    private const string StartKey = "start";

    private readonly Button _go = new() { Text = "Go to…", TooltipText = "A chunk, someone, a door, where a new game starts, or another map set, by name (Ctrl+G)" };
    private readonly Button _last = new() { Text = "◀", TooltipText = "Where you looked from before you went somewhere (Backspace)", Disabled = true };
    private readonly Label _where = new() { MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(8, 5) };
    private readonly List<(RecordId Set, (Vector3 Target, float Yaw, float Pitch, float Distance) From)> _before = [];
    private (PluginCatalog Of, RecordId Set, List<(PickItem Item, string Words)> All)? _places;
    private RecordId? _whereIs;

    // A place to look at once its chunk is loaded.
    private (RecordId Chunk, System.Numerics.Vector3 At)? _lookAt;

    /// <summary>Another record is asked for, to be shown in the view's tab: a chunk or a map set to go to.</summary>
    public event Action<RecordId>? Went;

    private void MakeGoing(Container bar)
    {
        _go.Pressed += OfferPlaces;
        _last.Pressed += LookBack;
        bar.AddChild(_go);
        bar.AddChild(_last);
        _where.AddThemeConstantOverride("outline_size", 6);
        _where.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
    }

    /// <summary>
    /// Ctrl+G is the map's wherever the keys are, as long as it's in sight and nothing else has a use for it, and so is Ctrl+V with the mouse over it, as one that's just been opened to paste into hasn't
    /// been clicked yet.
    /// </summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, CtrlPressed: true, AltPressed: false, ShiftPressed: false } key || !IsVisibleInTree() || _set is null)
            return;
        if (key.Keycode == Key.G)
            OfferPlaces();
        else if (key.Keycode == Key.V && !_chooses && _container.GetGlobalRect().HasPoint(GetGlobalMousePosition()))
            Paste(_container.GetLocalMousePosition());
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Notes where it's looked at from, to come back to.</summary>
    private void RememberView()
    {
        if (_set is not { } set)
            return;
        _before.RemoveAll(b => b.Set != set.Id);
        if (_before.Count == 0 || _before[^1].From != _orbit.From)
            _before.Add((set.Id, _orbit.From));
        _last.Disabled = false;
    }

    /// <summary>Goes back to where it was looked at from before the last place gone to.</summary>
    private void LookBack()
    {
        if (_before.Count == 0 || _before[^1].Set != _set?.Id)
            return;
        _orbit.From = _before[^1].From;
        _orbit.Apply(_camera);
        _before.RemoveAt(_before.Count - 1);
        _last.Disabled = _before.Count == 0;
    }

    /// <summary>Asks where to go.</summary>
    private void OfferPlaces()
    {
        if (_catalog is not { } catalog || _set is not { } set)
            return;
        if (_places is not { } places || places.Of != catalog || places.Set != set.Id)
            _places = places = (catalog, set.Id, Places(catalog, set));
        Ask(new PickOffer("A chunk such as K08, someone, a door, or a map set", typed =>
        {
            var text = typed.Trim();
            var words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var found = places.All.Where(p => words.All(w => p.Words.Contains(w, StringComparison.Ordinal)))
                .OrderBy(p => words.Length == 0 || p.Item.Name.Equals(text, StringComparison.OrdinalIgnoreCase) ? 0 : p.Item.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 1 : 2).Select(p => p.Item).ToList();
            return ([.. found.Take(PickList.Most(typed))], found.Count);
        }, GoTo), _go);
    }

    /// <summary>Opens a list to pick from, once the click or the key that asked for it is over.</summary>
    private void Ask(PickOffer offer, Control under, string typed = "", bool isModels = false) => Callable.From(() =>
    {
        if (IsInsideTree() && _catalog is { } catalog)
            new PickList(offer, id => catalog.Plugins.FindAsset(id, "png") is { } path ? Png.Texture(path) : null) { Models = isModels ? catalog.Plugins : null }.Open(under, typed);
    }).CallDeferred();

    /// <summary>Everywhere there is to go: where a new game starts, the mod's own things, this map set's chunks, people and doors, and the other map sets.</summary>
    private List<(PickItem, string)> Places(PluginCatalog catalog, MapSetRecord set)
    {
        var (plugins, all) = (catalog.Plugins, new List<(PickItem, string)>());
        if (MapPlaces.Start(plugins) is { } start)
            Add(StartKey, "Where a new game starts", $"{start.Set.Label} {plugins.Get<ChunkRecord>(start.Chunk).Name}", "");
        var (own, others) = (new List<(string Key, string Name, string Where)>(), new List<(string Key, string Name, string Where)>());
        var chunks = plugins.ChunksIn(set.Id).ToList();
        foreach (var chunk in chunks)
        {
            foreach (var o in chunk.Objects.Where(o => o is PartyObject or TeleporterObject || PositionalLists.NameOf(o) is not null))
            {
                var id = chunk.ObjectId(o);
                if (MapEdits.ThingOf(plugins, id) == id)
                    (MapEdits.IsOwn(Mod, id) ? own : others).Add((id.ToString(), MapEdits.NameOf(catalog, id), $"{set.Label} {chunk.Name}"));
            }
        }
        foreach (var (key, name, where) in own)
            Add(key, name, $"in {where}, this mod's", "");
        foreach (var chunk in chunks)
            Add(chunk.Id.ToString(), chunk.Name, set.Label, "chunk");
        foreach (var (key, name, where) in others.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase))
            Add(key, name, $"in {where}", "");
        foreach (var other in plugins.All<MapSetRecord>(RecordTypes.MapSet).Where(s => s.Id != set.Id))
            Add(other.Id.ToString(), other.Label, "another map set", "");
        return all;

        void Add(string key, string name, string detail, string more) => all.Add((new PickItem(key, name, detail), $"{name} {detail} {more}".ToLowerInvariant()));
    }

    private void GoTo(string key)
    {
        RememberView();
        if (key == StartKey)
        {
            GoToStart();
        }
        else if (RecordId.TryParse(key, out var id))
        {
            if (id.Type == RecordTypes.MapObject && _objects.GetValueOrDefault(id) is { } marked)
            {
                if (!_chooses)
                    Pick(id);
                Frame(marked);
            }
            else
            {
                // In sight already it's only looked at, and otherwise it's the tab's to show, with the chunks about it.
                if (id.Type == RecordTypes.Chunk && _chunkOfId.GetValueOrDefault(id) is { } chunk)
                    FrameCells([chunk]);
                Went?.Invoke(id);
            }
        }
        _container.GrabFocus();
    }

    // ---- Choosing a spot --------------------------------------------------------------------------------------------------------

    private readonly bool _chooses;
    private readonly Node3D _chosen = new() { Name = "Chosen" };

    /// <summary>A spot on the ground was chosen, in its chunk's coordinates.</summary>
    public event Action<RecordId, System.Numerics.Vector3>? Chosen;

    /// <summary>Marks a spot as the one that's chosen, and says so.</summary>
    public void Choose(RecordId chunk, System.Numerics.Vector3 local)
    {
        if (_catalog is not { } catalog || ChunkPlace.Of(catalog.Plugins, chunk) is not { } place)
            return;
        if (_chosen.GetParent() is null)
            _viewport.AddChild(_chosen);
        foreach (var child in _chosen.GetChildren())
            child.QueueFree();
        var at = (place.Set.Origin(place.Chunk) + local).ToGodot();
        _chosen.AddChild(Points([at], Loose, MarkerPixels + 5, 0.99f, over: 1));
        _chosen.AddChild(new Label3D
        {
            Text = "The scene is here", Position = at + new Vector3(0, 0.35f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0007f, FontSize = 28, OutlineSize = 8,
            NoDepthTest = true, Modulate = Loose, VerticalAlignment = VerticalAlignment.Bottom,
        });
        Chosen?.Invoke(chunk, local);
    }

    /// <summary>Where a place in a chunk is seen, in the window, for a script that drives the editor.</summary>
    internal Vector2 ScreenOf(RecordId chunk, Vector3 local) => _container.GlobalPosition + _camera.UnprojectPosition(ChunkPlace.Of(_catalog!.Plugins, chunk) is { } place ? place.Set.Origin(place.Chunk).ToGodot() + local : local);

    /// <summary>Goes to where a new game starts, in this map set or its own.</summary>
    public void GoToStart()
    {
        if (_catalog is not { } catalog || MapPlaces.Start(catalog.Plugins) is not { } start)
            return;
        _lookAt = (start.Chunk, start.At);
        if (_chunkOfId.ContainsKey(start.Chunk))
            LookAtWanted();
        else
            Went?.Invoke(start.Chunk);
    }

    /// <summary>Has a new game start on the ground seen at a point.</summary>
    private void StartAt(Vector2 point)
    {
        if (NeedsMod() || SpotAt(point) is not { } spot)
            return;
        // A new game sets the player down from on high.
        if (Ground.HeightsAt(spot.At).DefaultIfEmpty(spot.At.Y).Max() - spot.At.Y is > 0.5f and var over)
        {
            Said?.Invoke(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"A new game can't start there: it puts the player on the highest floor, and there's one {over:0.#} above."));
            return;
        }
        Try(() => Said?.Invoke($"{MapEdits.StartAt(Session!, spot.In).What}: done. The opening plays first, where it always has."));
    }

    private void PutStartBack() => Try(() => Said?.Invoke($"{MapEdits.PutStartBack(Session!).What}: done."));

    private void LookAtWanted()
    {
        if (_lookAt is not var (chunk, at) || !_chunkOfId.ContainsKey(chunk))
            return;
        _lookAt = null;
        at.Y = Ground.HeightsAt(at).Select(h => (float?)h).Max() ?? at.Y;
        _orbit.Pitch = -0.55f;
        _orbit.Frame(_camera, at.ToGodot(), 9);
    }

    /// <summary>Marks where a new game starts.</summary>
    private void MarkStart()
    {
        if (_catalog is not { } catalog || MapPlaces.Start(catalog.Plugins) is not { } start || start.Set.Id != _set?.Id || !_chunkOfId.ContainsKey(start.Chunk))
            return;
        // The highest floor, as the game sets the player down from on high.
        var at = start.At;
        at.Y = Ground.HeightsAt(at).Select(h => (float?)h).Max() ?? at.Y;
        _markerNode.AddChild(Points([at.ToGodot()], new Color(0.45f, 0.8f, 1), MarkerPixels + 3, 0.995f));
        _markerNode.AddChild(new Label3D
        {
            Text = "A new game starts here", Position = at.ToGodot() + new Vector3(0, 0.35f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0007f, FontSize = 28, OutlineSize = 8,
            NoDepthTest = true, Modulate = new Color(0.7f, 0.9f, 1), VerticalAlignment = VerticalAlignment.Bottom,
        });
    }

    /// <summary>Says which chunk is in the middle of the view.</summary>
    private void ShowWhere()
    {
        if (_set is not { } set || _catalog is not { } catalog)
            return;
        var id = ChunkIndex.For(catalog.Plugins).At(set.Id, (int)MathF.Floor(_orbit.Target.X / set.CellSize), (int)MathF.Floor(_orbit.Target.Z / set.CellSize));
        if (id == _whereIs && _where.Text.Length > 0)
            return;
        _whereIs = id;
        _where.Text = id is { } chunk && ChunkPlace.Of(catalog.Plugins, chunk) is { } at ? at.ToString() : set.Label;
    }
}
