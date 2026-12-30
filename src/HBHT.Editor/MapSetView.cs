using System.Diagnostics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Items;
using HBHT.Core.Chunks;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A map set, or the chunks of one, drawn whole with the runtime's code (ADR 0010): each chunk's
/// scenes and scene objects as <see cref="ChunkScenery"/> builds them, with their billboards
/// turned and textures scrolled, the collision coloured by surface or role, and a marker for
/// every other map object. Npcs and encounters stand where the game first has them (<c>MapSetView.People.cs</c>).
/// Anything there is picked by a click (<c>.Picking</c>), and what's picked is moved by hand (<c>.Moving</c>) and
/// more put in (<c>.Adding</c>), through <see cref="MapEdits"/>; docs/systems/editor.md#placing-on-the-map has the gestures.
/// Hovering names what's under the cursor. Double-click the ground to orbit about that point.
/// </summary>
public partial class MapSetView : VBoxContainer
{
    /// <summary>What to show: chunks of a set, framing a chunk, an object, or the chunks.</summary>
    public sealed record Focus(MapSetRecord Set, IReadOnlyList<ChunkRecord> Chunks, ChunkRecord? Chunk = null, RecordId? Object = null);

    /// <summary>A map object with a marker, where it is in the map set.</summary>
    private sealed record Marked(RecordId Id, MapObject Object, ChunkRecord Chunk, Vector3 Position);

    private const float MarkerPixels = 10;

    private static readonly Shader MarkerShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, skip_vertex_transform;
            uniform vec4 colour : source_color;
            uniform float size = 10.0;
            uniform float pull = 0.995;
            void vertex() {
                // Pulled toward the camera, so a marker on the ground isn't half buried.
                VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz * pull;
                POINT_SIZE = size;
            }
            void fragment() {
                float r = length(POINT_COORD * 2.0 - 1.0);
                if (r > 1.0) discard;
                ALBEDO = r > 0.72 ? vec3(0.0) : colour.rgb;
            }
            """,
    };

    // What's picked is seen through whatever is in front of it, as it may have been dragged behind a tree.
    private static readonly Shader OverShader = new() { Code = MarkerShader.Code.Replace("cull_disabled,", "cull_disabled, depth_test_disabled,", StringComparison.Ordinal) };

    private static readonly StandardMaterial3D LineMaterial = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        NoDepthTest = true,
        RenderPriority = 2,
    };

    // The switches persist from one map to the next.
    private static readonly HashSet<Type> HiddenKinds = [typeof(SceneObject), typeof(ReferencePointObject)];

    private readonly Label _status = new() { ClipText = true, CustomMinimumSize = new Vector2(0, 20) };
    private readonly CheckBox _terrain = new() { Text = "Terrain", ButtonPressed = true, TooltipText = "Each chunk's scenes" };
    private readonly CheckBox _scenery = new() { Text = "Scenery", ButtonPressed = true, TooltipText = "The models scene objects place, each at its nearest level of detail" };
    private readonly OptionButton _collision = new() { TooltipText = "Collision" };
    private readonly CheckBox _markers = new() { Text = "Objects", ButtonPressed = true, TooltipText = "A marker for each map object, by type. Click one to pick it." };
    private readonly CheckBox _pak = new() { Text = "Expansion Pak", ButtonPressed = true, TooltipText = "Collision for playing with the Expansion Pak, as the runtime does, or without it" };
    private readonly CheckBox _gate = new()
    {
        Text = "Flags",
        TooltipText = "Leave out what isn't there with the editor's flags, as a chunk loads in the game: a new game's, or a checkpoint's or save's loaded on a flag page",
    };
    private readonly CheckBox _grid = new() { Text = "Chunk grid" };
    private readonly Button _all = new() { Text = "Whole map set", TooltipText = "Load every chunk of the map set, not just those around this one" };
    private readonly HFlowContainer _legend = new();
    private readonly SplitContainer _split = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly SubViewportContainer _container = new()
    {
        Stretch = true, MouseFilter = MouseFilterEnum.Stop, FocusMode = FocusModeEnum.All,
        SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill,
    };
    private readonly SubViewport _viewport = new() { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
    private readonly Camera3D _camera = new() { Fov = 50 };
    private readonly Orbit _orbit = new();
    private readonly Node3D _world = new() { Name = "Chunks" };
    private readonly Node3D _markerNode = new() { Name = "Markers" };
    private readonly Node3D _gridNode = new() { Name = "Grid", Visible = false };
    private readonly Node3D _selection = new() { Name = "Selection" };
    private readonly Node3D _peopleNode = new() { Name = "People" };
    private readonly CollisionLayer _collisionLayer = new();
    private readonly VBoxContainer _panel = new() { Visible = false, CustomMinimumSize = new Vector2(380, 200), SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly Label _title = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Button _open = new()
    {
        Text = "Open it in the loot window",
        TooltipText = "Roll what it holds, as opening it does, and show the loot window against the editor's game, without setting its flags.",
    };
    private readonly Label _opened = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Button _lookThrough = new()
    {
        Text = "Look through it",
        TooltipText = "Put the view where this camera object puts the camera, aimed at where the player stands to trigger it: " +
            "the middle of its reach, or of the trigger triangles that name it, at the player's height.",
    };
    private readonly Lcg _random = new((uint)System.Random.Shared.Next());
    private Window? _lootWindow;
    private readonly FormView _fields = new() { HasSearch = false };

    private readonly Dictionary<(int Row, int Column), ChunkScenery> _chunks = [];
    // The model each container's scene object was built showing, by chunk: only those not as placed.
    private readonly Dictionary<(int Row, int Column), IReadOnlyDictionary<int, ContainerLook>> _looks = [];
    private readonly Dictionary<RecordId, Marked> _objects = [];
    // The scenery of the scene objects, by their IDs, as a place in a chunk's list is another after an edit.
    private readonly Dictionary<RecordId, PlacedObject> _placed = [];
    private readonly List<Marked> _shown = [];
    private readonly Dictionary<RecordId, ChunkRecord> _chunkOfId = [];

    /// <summary>How many chunks the map set shown has.</summary>
    private int _setChunks;

    private PluginCatalog? _catalog;
    private Models? _models;
    private EditorGame? _game;
    private MapSetRecord? _set;
    private int _generation;
    // Whether the last showing finished, so that what's loaded is all there is to see.
    private bool _isWhole;
    private readonly FrameGate _textureFrame = new(Cadence.TextureFrameTicks);
    private double _ticks;
    private Vector2? _pointer;
    private string _summary = "", _hover = "";
    private Vector3 _facedFrom;
    private int _facedChunks;

    public MapSetView() : this(false)
    {
    }

    /// <param name="chooses">Whether it's only for choosing a spot on the ground (<see cref="Chosen"/>): nothing on the map is picked or changed.</param>
    public MapSetView(bool chooses)
    {
        _chooses = chooses;
        var bar = new HFlowContainer();
        bar.AddChild(_terrain);
        bar.AddChild(_scenery);
        bar.AddChild(_people);
        bar.AddChild(new Label { Text = "Collision" });
        _collision.AddItem("off", (int)CollisionLayer.Colouring.Off);
        _collision.AddItem("by surface", (int)CollisionLayer.Colouring.Surface);
        _collision.AddItem("by role", (int)CollisionLayer.Colouring.Role);
        bar.AddChild(_collision);
        bar.AddChild(_markers);
        bar.AddChild(_pak);
        bar.AddChild(_gate);
        bar.AddChild(_grid);
        bar.AddChild(_all);
        MakeGoing(bar);
        MakeAdding(bar);
        AddChild(bar);

        _container.AddChild(_viewport);
        _container.AddChild(_where);
        _container.GuiInput += OnViewInput;
        _container.MouseExited += () =>
        {
            _pointer = null;
            SetStatus(hover: "");
        };
        _split.AddChild(_container);
        _panel.AddChild(_title);
        MakePlace();
        _open.Pressed += Roll;
        _panel.AddChild(_open);
        _lookThrough.Pressed += LookThrough;
        _panel.AddChild(_lookThrough);
        _panel.AddChild(_opened);
        _panel.AddChild(_fields);
        _split.AddChild(_panel);
        AddChild(_split);
        // The picked object's panel goes under the view where there isn't room beside it.
        Resized += () =>
        {
            if (_split.Vertical == Size.X < 800)
                return;
            _split.Vertical = !_split.Vertical;
            _split.SplitOffsets = [0];
        };
        // Two rows of it at most, as in a narrow tab it has many.
        _legend.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var legend = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        legend.AddChild(_legend);
        _legend.Resized += () => legend.CustomMinimumSize = new Vector2(0, Math.Min(_legend.Size.Y, 64));
        _legend.MinimumSizeChanged += () => legend.CustomMinimumSize = new Vector2(0, Math.Min(_legend.GetCombinedMinimumSize().Y, 64));
        AddChild(legend);
        AddChild(_status);
        if (chooses)
        {
            foreach (var control in bar.GetChildren().OfType<Control>().Where(c => c != _go && c != _last && c != _all && c != _grid).Append(legend))
                control.Visible = false;
        }

        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.125f, 0.133f, 0.165f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.45f, 0.45f),
            },
        });
        _viewport.AddChild(new DirectionalLight3D { LightEnergy = 0.8f, RotationDegrees = new Vector3(-50, 35, 0) });
        _viewport.AddChild(_camera);
        _viewport.AddChild(_world);
        _viewport.AddChild(_collisionLayer.Node);
        _viewport.AddChild(_markerNode);
        _viewport.AddChild(_gridNode);
        _viewport.AddChild(_selection);
        _viewport.AddChild(_peopleNode);
        _viewport.AddChild(_overlay);
        _collisionLayer.Node.Visible = false;

        _terrain.Toggled += _ => ApplyFilters();
        _scenery.Toggled += _ => ApplyFilters();
        _people.Toggled += _ => ShowPeople();
        _markers.Toggled += _ => ApplyFilters();
        _gate.Toggled += _ => ApplyFilters();
        _pak.Toggled += _ => Recolour();
        _collision.ItemSelected += _ => Recolour();
        _grid.Toggled += on => _gridNode.Visible = on;
        _all.Pressed += () =>
        {
            if (_set is { } set && _catalog is { } catalog && _models is { } models)
                _ = BackgroundTask.Report(ShowAsync(catalog, models, _game, new Focus(set, [.. catalog.Plugins.ChunksIn(set.Id)])));
        };
        _orbit.PointUnder = point => Cast(point)?.Point;
        _orbit.Near = 0.05f;
    }

    /// <summary>The picked object's fields, which its page listens to.</summary>
    public FormView Fields => _fields;

    /// <summary>What the picked object is changed in.</summary>
    public HBHT.Plugins.Editing.ModSession? Session { get; set; }

    /// <summary>An object was picked, or with null let go of, for the view's tab to show that.</summary>
    public event Action<RecordId?>? Picked;

    /// <summary>Colours the collision, for scripts (<c>--collision surface|role</c>).</summary>
    public void SetCollision(string mode)
    {
        _collision.Select(mode switch { "surface" => 1, "role" => 2, _ => 0 });
        Recolour();
    }

    /// <summary>Forgets what's loaded, as when the plugins are reloaded.</summary>
    public void Clear()
    {
        _generation++;
        _isWhole = false;
        foreach (var chunk in _chunks.Values)
            chunk.Root.QueueFree();
        _chunks.Clear();
        _looks.Clear();
        _collisionLayer.Clear();
        ClearPeople();
        _ground = null;
        _objects.Clear();
        _placed.Clear();
        _boxes.Clear();
        _chunkOfId.Clear();
        _setChunks = 0;
        SetStatus("", "");
        _set = null;
        _catalog = null;
        _models = null;
        LetGo();
        _picks.Clear();
        Select();
        RebuildMarkers();
        foreach (var child in _gridNode.GetChildren())
            child.QueueFree();
    }

    /// <summary>
    /// Shows chunks of a map set, loading those not loaded yet, nearest the focus first, a few a
    /// frame. Chunks already loaded from the same set stay. Completes once they're all loaded.
    /// </summary>
    /// <param name="followsEdit">Whether it's what's shown already, after an edit: the view stays where it is, and what's the same as it was isn't loaded again.</param>
    /// <param name="isRenamed">Whether what's to be picked was, by the ID it had: the view stays where it is.</param>
    public async Task ShowAsync(PluginCatalog catalog, Models models, EditorGame? game, Focus focus, bool followsEdit = false, bool isRenamed = false)
    {
        followsEdit &= _set?.Id == focus.Set.Id;
        var keepsView = (followsEdit || isRenamed || _keepsView) && _set?.Id == focus.Set.Id;
        if (followsEdit && _isWhole && _models == models && _set == focus.Set && _game == game && _catalog is { } was && IsAsLoaded(was, catalog, focus))
        {
            // An edit to something else: what's loaded is still so, but for what the game's flags let be seen.
            _catalog = catalog;
            // A model's file may have changed.
            if (FollowGround() is { Count: > 0 } changed)
                StandAgain(changed);
            if (ShowSolids())
                Recolour();
            if (_gate.ButtonPressed)
                ApplyFilters();
            FollowPeople();
            ShowPlace();
            if (MapPlaces.Start(was.Plugins) != MapPlaces.Start(catalog.Plugins))
                RebuildMarkers();
            return;
        }
        _isWhole = false;
        if (_models == models && _set == focus.Set && _catalog is not null)
        {
            if (_catalog != catalog)
                focus = Follow(catalog, models, game, focus);
        }
        else
        {
            Clear();
        }
        var generation = ++_generation;
        (_catalog, _models, _game, _set) = (catalog, models, game, focus.Set);
        Ground.Follow(catalog.Plugins);
        _gate.Disabled = game is null;
        _setChunks = ChunkIndex.For(catalog.Plugins).In(focus.Set.Id).Count;
        foreach (var chunk in focus.Chunks)
            _chunkOfId.TryAdd(chunk.Id, chunk);

        var centre = focus.Object is { } voxel && _chunkOfId.GetValueOrDefault(ChunkRecord.ChunkOf(voxel)) is { } objectChunk
            ? objectChunk
            : focus.Chunk;
        var missing = focus.Chunks.Where(c => !_chunks.ContainsKey((c.Row, c.Column)))
            .OrderBy(c => centre is null ? 0 : Math.Max(Math.Abs(c.Row - centre.Row), Math.Abs(c.Column - centre.Column)))
            .ToList();
        var plugins = catalog.Plugins;
        var reading = Task.Run(() => missing.ToDictionary(c => c, c => c.Collision is { } asset && plugins.FindAsset(asset, "glb") is { } path
            ? CollisionMesh.Read(File.ReadAllBytes(path)) : (IReadOnlyList<CollisionTriangle>)[]));

        var collision = await reading;
        if (generation != _generation)
            return;
        // The collision first, which is quick, so the view can be framed on it before the scenery loads.
        foreach (var chunk in missing.Where(c => !_collisionLayer.Contains(c)))
        {
            var origin = focus.Set.Origin(chunk.Row, chunk.Column).ToGodot();
            _collisionLayer.Add(chunk, collision[chunk], origin, Colouring, _pak.ButtonPressed);
            AddGridCell(chunk, origin);
        }
        ShowSolids();
        // A picked object is framed once it's selected, if it's out of view.
        if (keepsView)
        {
        }
        else if (focus.Object is null && focus.Chunk is not null)
            FrameCells([focus.Chunk]);
        else if (focus.Object is not null ? missing.Count > 0 && centre is not null : missing.Count == focus.Chunks.Count)
            FrameCells(focus.Object is not null ? [centre!] : focus.Chunks);
        _all.Visible = _chunks.Count + missing.Count < _setChunks;

        var clock = Stopwatch.StartNew();
        for (var i = 0; i < missing.Count; i++)
        {
            Build(plugins, models, focus.Set, missing[i]);
            if (clock.ElapsedMilliseconds > 30 && i < missing.Count - 1)
            {
                SetStatus(summary: $"Loading {focus.Set.Label}: {i + 1:N0} of {missing.Count:N0} chunks…");
                ApplySceneFilters();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (generation != _generation)
                    return;
                clock.Restart();
            }
        }

        // Each chunk's collision was coloured as it came in.
        _collisionLayer.Node.Visible = Colouring != CollisionLayer.Colouring.Off;
        ApplyFilters();
        _all.Visible = _chunks.Count < _setChunks;
        SetStatus(summary: Summary());
        _isWhole = true;
        // An object opened from elsewhere is framed; one picked here only if it's out of view.
        Follow(focus.Object, keepsView ? Framing.None : missing.Count > 0 ? Framing.Always : Framing.OutOfView);
        LookAtWanted();
    }

    /// <summary>Whether an edit left every chunk that's loaded as it was, with no other to load, and everything the picked object's panel says.</summary>
    private bool IsAsLoaded(PluginCatalog was, PluginCatalog now, Focus focus) =>
        _setChunks == ChunkIndex.For(now.Plugins).In(focus.Set.Id).Count
        && focus.Chunks.All(c => _chunkOfId.GetValueOrDefault(c.Id) == c) && _chunkOfId.All(c => now.Plugins.TryGet<ChunkRecord>(c.Key) == c.Value)
        && _picks.All(p => _objects.GetValueOrDefault(p) is { } picked && was.Describe(picked.Object) == now.Describe(picked.Object));

    /// <summary>
    /// Takes what an edit changed out of what's loaded, and returns what to load in its place, with the rest of what was loaded. A chunk that's still
    /// where it was, with the same collision, has what's changed in it made again at once, so that nothing flickers as something in it is moved.
    /// </summary>
    private Focus Follow(PluginCatalog catalog, Models models, EditorGame? game, Focus focus)
    {
        var before = _catalog!.Plugins;
        (_catalog, _game) = (catalog, game);
        var ground = FollowGround();
        var loaded = new List<ChunkRecord>();
        foreach (var was in _chunkOfId.Values.ToList())
        {
            var now = ChunkIndex.For(catalog.Plugins).CellOf(was.Id) is null ? null : catalog.Plugins.TryGet<ChunkRecord>(was.Id);
            if (now is not null)
                loaded.Add(now);
            if (now == was)
                continue;
            var key = (was.Row, was.Column);
            _chunkOfId.Remove(was.Id);
            var stays = now is not null && now.MapSet == was.MapSet && (now.Row, now.Column, now.Collision) == (was.Row, was.Column, was.Collision) && _chunks.ContainsKey(key);
            if (stays && !_gate.ButtonPressed && (now!.Scene, now.AlternateScene, now.Fill) == (was.Scene, was.AlternateScene, was.Fill))
            {
                _chunkOfId[now.Id] = now;
                _collisionLayer.Follow(now);
                Rebuild(before, catalog.Plugins, models, now);
                continue;
            }
            foreach (var gone in _objects.Where(o => o.Value.Chunk.Id == was.Id).Select(o => o.Key).ToList())
                Forget(gone);
            if (_chunks.Remove(key, out var scenery))
                scenery.Root.QueueFree();
            _looks.Remove(key);
            if (stays)
            {
                _chunkOfId[now!.Id] = now;
                _collisionLayer.Follow(now);
                Build(catalog.Plugins, models, _set!, now);
            }
            else
            {
                _collisionLayer.Remove(was);
                _gridNode.GetNodeOrNull(CellName(key))?.Free();
            }
        }
        FollowPeople();
        StandAgain(ground);
        ShowSolids();
        KeepHold();
        return focus with { Chunks = [.. focus.Chunks.UnionBy(loaded.Where(c => c.MapSet == focus.Set.Id), c => c.Id)] };
    }

    private IReadOnlyList<ChunkKey> FollowGround() => Ground.Follow(_catalog!.Plugins);

    /// <summary>Has the loaded chunks' openings, all but those that are hidden by <b>Flags</b>, cut out of the collision as it's shown, and those that hide the wall out of the scenery.</summary>
    private bool ShowOpenings()
    {
        if (_set is not { } set)
            return false;
        // Its neighbours' scenes reach over a chunk's border, as in the game (ChunkStreamer.Undrawn).
        var hiding = _chunkOfId.Values.OrderBy(c => c.Row).ThenBy(c => c.Column)
            .Select(c => (Chunk: c, Boxes: OpeningBox.In(c, o => o.Hides && Shown(o)).Select(b => b.Moved(set.Origin(c))).ToArray())).Where(c => c.Boxes.Length > 0).ToList();
        foreach (var scenery in _chunks.Values)
        {
            var its = scenery.Chunk;
            if (hiding.Count == 0 && scenery.Undrawn.Count == 0)
                continue;
            scenery.Open([.. hiding.Where(c => Math.Abs(c.Chunk.Row - its.Row) <= 1 && Math.Abs(c.Chunk.Column - its.Column) <= 1)
                .SelectMany(c => c.Boxes).Select(b => b.Moved(-set.Origin(its)))]);
        }
        return _collisionLayer.Open([.. _chunkOfId.Values.OrderBy(c => c.Row).ThenBy(c => c.Column)
            .SelectMany(c => OpeningBox.In(c, Shown).Select(b => b.Moved(set.Origin(c))))], set, Colouring, _pak.ButtonPressed);
    }

    /// <summary>Has the loaded chunks' scene objects that block the way among the collision as they are now. Returns whether any changed.</summary>
    private bool ShowSolids()
    {
        var changed = false;
        foreach (var chunk in _chunkOfId.Values)
        {
            if (!_collisionLayer.Contains(chunk))
                continue;
            changed |= _collisionLayer.Place(chunk, [.. SolidObjects.AsPlaced(_catalog!.Plugins, chunk)], _set!.Origin(chunk.Row, chunk.Column).ToGodot());
        }
        changed |= ShowOpenings();
        _collisionLayer.ShowSolids(Shown);
        return changed;
    }

    /// <summary>Builds a chunk's scenery and lists its objects.</summary>
    private void Build(PluginSet plugins, Models models, MapSetRecord set, ChunkRecord chunk)
    {
        BuildScenery(plugins, models, set, chunk);
        foreach (var o in chunk.Objects)
            List(chunk, o);
    }

    /// <summary>Lists an object of a chunk, and has whoever it is stand there.</summary>
    private void List(ChunkRecord chunk, MapObject o)
    {
        var marked = new Marked(chunk.ObjectId(o), o, chunk, (_set!.Origin(chunk) + o.Position).ToGodot());
        _objects[marked.Id] = marked;
        if (o is PartyObject party)
            Stand(marked, party);
    }

    private void Forget(RecordId id)
    {
        _objects.Remove(id);
        if (_placed.Remove(id, out var placed))
            _boxes.Remove(placed);
        TakeAway(id);
    }

    /// <summary>Makes again what an edit changed in a chunk that's otherwise the same: the objects it added, took out and changed.</summary>
    private void Rebuild(PluginSet before, PluginSet plugins, Models models, ChunkRecord now)
    {
        var scenery = _chunks[(now.Row, now.Column)];
        var (was, texts) = (Texts(before), Texts(plugins));
        foreach (var gone in was.Keys.Where(k => !texts.ContainsKey(k)).ToList())
            Take(ChunkRecord.ObjectId(now.Id, gone));
        foreach (var o in now.Objects)
        {
            var key = ChunkRecord.KeyOf(o);
            var id = ChunkRecord.ObjectId(now.Id, key);
            if (was.TryGetValue(key, out var text) && JsonNode.DeepEquals(text, texts[key]))
            {
                // The same, though it may have another place in the list.
                if (_objects.TryGetValue(id, out var there))
                    _objects[id] = there with { Object = o, Chunk = now };
                continue;
            }
            Take(id);
            List(now, o);
            if (o is not SceneObject scene)
                continue;
            scenery.Add(plugins, models, scene, scene.Nearest(opened: false, destroyed: false));
            _placed[id] = scenery.Objects[^1];
            scenery.Objects[^1].Levels.FirstOrDefault(l => l is not null)?.Show(0xFF);
            _facedChunks = -1;
        }

        void Take(RecordId id)
        {
            if (_placed.TryGetValue(id, out var placed))
                scenery.Remove(placed);
            Forget(id);
        }

        Dictionary<string, JsonNode> Texts(PluginSet of) => (of.GetJson(now.Id)?["objects"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(o => o["index"] is not null).ToDictionary(o => o["index"]!.ToString(), o => (JsonNode)o);
    }

    /// <summary>
    /// A chunk's scenery, with its containers' scene objects showing the model the editor's game's flags give them while the
    /// <b>Flags</b> switch is on (<see cref="LoadedMap.Looks"/>, as the runtime loads them), else as placed.
    /// </summary>
    private void BuildScenery(PluginSet plugins, Models models, MapSetRecord set, ChunkRecord chunk)
    {
        var looks = ContainerLooks(chunk);
        var scenery = _chunks[(chunk.Row, chunk.Column)] = ChunkScenery.Load(plugins, models, set, chunk, _ => true,
            o => LoadedMap.Nearest(o, looks.GetValueOrDefault(o.Index)));
        _looks[(chunk.Row, chunk.Column)] = looks;
        // A chunk built again has billboards to turn.
        _facedChunks = -1;
        _world.AddChild(scenery.Root);
        foreach (var placed in scenery.Objects)
        {
            _placed[chunk.ObjectId(placed.Object)] = placed;
            placed.Levels.FirstOrDefault(l => l is not null)?.Show(0xFF);
        }
    }

    private IReadOnlyDictionary<int, ContainerLook> ContainerLooks(ChunkRecord chunk) =>
        _gate.ButtonPressed && _game is { } game
            ? LoadedMap.Looks(chunk, game.Network.IsSet, game.Game.Memory, game.Game.Plugins.Get<ContainerKindRecord>)
            : new Dictionary<int, ContainerLook>();

    /// <summary>Builds again the chunks whose containers should show other models than they were built with.</summary>
    private void RefreshContainerLooks()
    {
        if (_catalog is not { } catalog || _models is not { } models || _set is not { } set)
            return;
        foreach (var chunk in _chunkOfId.Values.Where(c => _chunks.ContainsKey((c.Row, c.Column))).ToList())
        {
            var key = (chunk.Row, chunk.Column);
            var looks = ContainerLooks(chunk);
            if (looks.Count == _looks[key].Count && looks.All(l => _looks[key].TryGetValue(l.Key, out var built) && built == l.Value))
                continue;
            _chunks[key].Root.QueueFree();
            BuildScenery(catalog.Plugins, models, set, chunk);
        }
    }

    private CollisionLayer.Colouring Colouring => (CollisionLayer.Colouring)_collision.GetSelectedId();

    private string Summary()
    {
        var shown = _objects.Values.Count(m => Shown(m.Object));
        return $"{_set!.Label}: {_chunks.Count:N0} of {_setChunks:N0} chunks, cells {_set.CellSize:0.##} apart, " +
            $"{_collisionLayer.Triangles:N0} triangles, {shown:N0} objects";
    }

    public override void _Notification(int what)
    {
        // What's still loading finds it's too late.
        if (what == NotificationPredelete)
            _generation++;
        else if (what == NotificationDragBegin || what == NotificationDragEnd)
            _drops.MouseFilter = what == NotificationDragBegin ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _chunks.Count == 0)
            return;
        // Billboards only turn when the camera moves, or chunks come in: there can be thousands.
        if (_camera.GlobalPosition != _facedFrom || _chunks.Count != _facedChunks)
        {
            (_facedFrom, _facedChunks) = (_camera.GlobalPosition, _chunks.Count);
            Billboards.Face(_chunks.Values.SelectMany(c => c.Billboards), _facedFrom);
        }
        // Every scene in view is drawn each frame at the console's average 20 fps, which scrolls its textures.
        _ticks += delta * 60;
        var whole = (int)_ticks;
        _ticks -= whole;
        if (_textureFrame.Tick(whole) > 0)
        {
            if (_terrain.ButtonPressed || _scenery.ButtonPressed)
            {
                foreach (var scene in _chunks.Values.SelectMany(c => c.Scrolling()))
                    scene.Draw();
            }
        }
        Fly(delta);
        StepPeople();
        StepMoving(delta);
        ShowWhere();
        if (_pointer is { } pointer)
        {
            _pointer = null;
            // What's held says where it's got to.
            if (_hold is not { IsMoving: true } && _stretch is not { IsMoving: true } && _pull is not { IsMoving: true })
                ShowHover(pointer);
        }
    }

    /// <summary>
    /// W, A, S and D fly the camera forward, left, back and right, and E and Q up and down, faster
    /// with Shift, at a pace that suits how far away what it's looking at is.
    /// </summary>
    private void Fly(double delta)
    {
        // Each window has a focus of its own, and Ctrl with one of these is a command.
        if (!_container.HasFocus() || !GetWindow().HasFocus() || Input.IsKeyPressed(Key.Ctrl))
            return;
        float Held(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
        var move = FreeFly.Direction(_camera.GlobalBasis, Held(Key.D) - Held(Key.A), Held(Key.E) - Held(Key.Q), Held(Key.S) - Held(Key.W));
        if (move == Vector3.Zero)
            return;
        var speed = Mathf.Clamp(_orbit.Distance, 5, 2000) * (Input.IsKeyPressed(Key.Shift) ? 3 : 1);
        _orbit.Fly(_camera, move.Normalized() * speed * (float)delta);
    }

    // ---- Filters --------------------------------------------------------------------------------

    /// <summary>Whether an object is there with the flags as they are, if the gate switch is on.</summary>
    private bool Shown(MapObject o)
    {
        return !_gate.ButtonPressed || _game is not { Network: var network }
            || MapObjectPresence.There(o, network.IsSet);
    }

    private void ApplyFilters()
    {
        RefreshContainerLooks();
        ApplySceneFilters();
        ShowPeople();
        RebuildMarkers();
        if (_set is not null && _chunks.Count > 0)
            SetStatus(summary: Summary());
        Select();
    }

    private void ApplySceneFilters()
    {
        foreach (var chunk in _chunks.Values)
        {
            foreach (var child in chunk.Root.GetChildren().OfType<Node3D>())
                child.Visible = child.Name == "Scenery" ? _scenery.ButtonPressed : _terrain.ButtonPressed;
            foreach (var placed in chunk.Objects)
                placed.Node.Visible = Shown(placed.Object);
        }
        ShowOpenings();
        _collisionLayer.ShowSolids(Shown);
    }

    private void Recolour()
    {
        _collisionLayer.Recolour(Colouring, _pak.ButtonPressed);
        RebuildLegend();
    }

    // ---- Markers and the legend -----------------------------------------------------------------

    private void RebuildMarkers()
    {
        foreach (var child in _markerNode.GetChildren())
            child.QueueFree();
        _shown.Clear();
        _markerNode.Visible = _markers.ButtonPressed;
        foreach (var (type, kind) in MapObjects.Kinds)
        {
            if (HiddenKinds.Contains(type))
                continue;
            // What's being moved is marked where it is by then.
            var marked = _objects.Values.Where(m => m.Object.GetType() == type && Shown(m.Object) && !_live.ContainsKey(m.Id)).ToList();
            if (marked.Count == 0)
                continue;
            _shown.AddRange(marked);
            _markerNode.AddChild(Points(marked.Select(MarkerOf).ToArray(), kind.Colour, MarkerPixels, 0.995f));
            // A node where there's something to do has a light middle.
            if (type == typeof(WanderNodeObject) && marked.Where(m => m.Object is WanderNodeObject { Errand.Count: > 0 }).Select(MarkerOf).ToArray() is { Length: > 0 } errands)
                _markerNode.AddChild(Points(errands, Colors.White, MarkerPixels * 0.5f, 0.99f));
        }
        MarkStart();
        RebuildLegend();
    }

    /// <summary>Round dots at places, as big from near as from far.</summary>
    /// <param name="over">More than 0 to be seen through whatever is in front, and over those with less.</param>
    private static MeshInstance3D Points(Vector3[] positions, Color colour, float size, float pull, int over = 0)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Points, arrays);
        var material = new ShaderMaterial { Shader = over > 0 ? OverShader : MarkerShader, RenderPriority = 1 + over };
        material.SetShaderParameter("colour", colour);
        material.SetShaderParameter("size", size);
        material.SetShaderParameter("pull", pull);
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private void RebuildLegend()
    {
        foreach (var child in _legend.GetChildren())
            child.QueueFree();
        var counts = _objects.Values.Where(m => Shown(m.Object)).GroupBy(m => m.Object.GetType()).ToDictionary(g => g.Key, g => g.Count());
        foreach (var (type, kind) in MapObjects.Kinds)
        {
            if (!counts.TryGetValue(type, out var count))
                continue;
            var box = new CheckBox { Text = $"{kind.Name} {count:N0}", ButtonPressed = !HiddenKinds.Contains(type), Icon = Swatch(kind.Colour) };
            box.Toggled += on =>
            {
                if (on)
                    HiddenKinds.Remove(type);
                else
                    HiddenKinds.Add(type);
                RebuildMarkers();
                ShowPeople();
            };
            _legend.AddChild(box);
        }
        foreach (var (name, colour) in _collisionLayer.Legend(Colouring))
            _legend.AddChild(new Button { Text = name, Icon = Swatch(colour), Flat = true, FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Ignore });
    }

    private static ImageTexture Swatch(Color colour)
    {
        var image = Image.CreateEmpty(12, 12, false, Image.Format.Rgba8);
        image.Fill(colour);
        return ImageTexture.CreateFromImage(image);
    }

    // ---- The grid and framing -------------------------------------------------------------------

    private static string CellName((int Row, int Column) cell) => $"{cell.Row}_{cell.Column}";

    private void AddGridCell(ChunkRecord chunk, Vector3 origin)
    {
        var size = _set!.CellSize;
        var y = _collisionLayer.Bounds(chunk)?.GetCenter().Y ?? origin.Y;
        var mesh = new ImmediateMesh();
        mesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip, LineMaterial);
        mesh.SurfaceSetColor(new Color(0.5f, 0.69f, 1, 0.6f));
        foreach (var (x, z) in new[] { (0f, 0f), (size, 0f), (size, size), (0f, size), (0f, 0f) })
            mesh.SurfaceAddVertex(new Vector3(origin.X + x, y, origin.Z + z));
        mesh.SurfaceEnd();
        // Named for its cell, so it can be taken out with it.
        var cell = new Node3D { Name = CellName((chunk.Row, chunk.Column)) };
        _gridNode.AddChild(cell);
        cell.AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        cell.AddChild(new Label3D
        {
            Text = chunk.Name,
            Position = new Vector3(origin.X + size / 2, y, origin.Z + size / 2),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FixedSize = true,
            PixelSize = 0.0012f,
            FontSize = 28,
            OutlineSize = 8,
            NoDepthTest = true,
            Modulate = new Color(0.75f, 0.85f, 1),
        });
    }

    /// <summary>
    /// Frames chunks by their collision, cut to their cells, since one chunk has a stray box far
    /// away. Interiors are small rooms in large cells.
    /// </summary>
    private void FrameCells(IEnumerable<ChunkRecord> chunks)
    {
        var set = _set!;
        Aabb? box = null;
        foreach (var chunk in chunks)
        {
            var origin = set.Origin(chunk.Row, chunk.Column).ToGodot();
            var cell = new Aabb(new Vector3(origin.X, -1e6f, origin.Z), new Vector3(set.CellSize, 2e6f, set.CellSize));
            var part = _collisionLayer.Bounds(chunk) is { } bounds && bounds.Intersection(cell) is { Size: { X: > 0, Z: > 0 } } inside
                ? inside
                : new Aabb(new Vector3(origin.X, 0, origin.Z), new Vector3(set.CellSize, 0, set.CellSize));
            box = box is { } b ? b.Merge(part) : part;
        }
        if (box is not { } framed)
            return;
        // Far enough to see the whole set from well outside it.
        _orbit.Far = Mathf.Max(10000, (_chunkOfId.Values.Select(c => Math.Max(c.Row, c.Column)).DefaultIfEmpty(0).Max() + 1) * set.CellSize * 4);
        _orbit.Pitch = -0.85f;
        _orbit.Yaw = 0.35f;
        _orbit.Frame(_camera, framed.GetCenter(), Mathf.Max(framed.Size.Length() / 2, 5) * 0.6f);
    }

    /// <summary>The line under the view: what's under the cursor, or else what's loaded.</summary>
    private void SetStatus(string? summary = null, string? hover = null)
    {
        _summary = summary ?? _summary;
        _hover = hover ?? _hover;
        _status.Text = _hover.Length > 0 ? _hover : _summary;
    }

    private CollisionLayer.Hit? Cast(Vector2 point, bool isSeen = false) =>
        _collisionLayer.Cast(_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point), isSeen);

    private void ShowHover(Vector2 point)
    {
        if (!_chooses && DotAt(point) is var (ring, _))
        {
            SetStatus(hover: $"{MapEdits.Words(_catalog!, ring.Reach)} · drag to change it");
            return;
        }
        if (!_chooses && At(point) is { } marked)
        {
            SetStatus(hover: $"{_catalog!.Describe(marked.Object)} · {marked.Id}{(_picks.Contains(marked.Id) ? "" : " · click to pick")}");
            return;
        }
        if (Cast(point) is not { } hit)
        {
            SetStatus(hover: "");
            return;
        }
        var t = hit.Triangle;
        var local = hit.Point - _set!.Origin(hit.Chunk.Row, hit.Chunk.Column).ToGodot();
        var flags = t.Flags & (CollisionFlags.Passable | CollisionFlags.SeeThrough);
        SetStatus(hover:
            (hit.Solid is { } solid ? $"{hit.Chunk.Name} · {MapEdits.NameOf(_catalog!, solid)} · {(hit.IsBack ? "the back of a face, which doesn't block" : "blocks the way")}"
                : $"{hit.Chunk.Name} · {SurfaceNames.Of(t.Surface)} · {CollisionLayer.RoleName((int)t.Role)}") +
            (flags != 0 ? $" · {flags}" : "") +
            $" · ({hit.Point.X:F1}, {hit.Point.Y:F1}, {hit.Point.Z:F1}), in the chunk ({local.X:F1}, {local.Y:F1}, {local.Z:F1})");
    }

    /// <summary>Puts the view over a place in a chunk, as near as an object there would be framed (<c>--at</c>).</summary>
    public void LookAt(RecordId chunk, Vector3 local)
    {
        if (_set is not { } set || _chunkOfId.GetValueOrDefault(chunk) is not { } at)
            return;
        _orbit.Pitch = -0.6f;
        _orbit.Frame(_camera, set.Origin(at.Row, at.Column).ToGodot() + local, 8);
    }

    /// <summary>
    /// Puts the view at the picked camera object's reference point, aimed where the player stands to
    /// trigger it. A camera object that tracks aims at the player, 1.05 above his sphere's centre.
    /// </summary>
    public void LookThrough()
    {
        if (_selected is not { Object: CameraObject { ReferencePoint: { } id } camera } marked || _objects.GetValueOrDefault(id) is not { } point)
            return;
        // The middle of the triangles, raised to the player's sphere's centre and his camera's height.
        var target = _collisionLayer.TriggerCentre(marked.Chunk, camera.Index) is { } floor
            ? floor + new Vector3(0, 0.5f + 1.05f, 0)
            : marked.Position;
        var look = point.Position - target;
        if (look.LengthSquared() < 1e-6f)
            return;
        _orbit.Target = target;
        _orbit.Distance = look.Length();
        look /= _orbit.Distance;
        _orbit.Pitch = Mathf.Asin(Mathf.Clamp(-look.Y, -1, 1));
        _orbit.Yaw = Mathf.Atan2(look.X, look.Z);
        _orbit.Apply(_camera);
    }

    /// <summary>The loot window open on a container, if any.</summary>
    public BarterWindowPanel? LootWindow => _lootWindow is { } window && IsInstanceValid(window)
        ? window.GetChildren().OfType<ScrollContainer>().FirstOrDefault()?.GetChildren().OfType<BarterWindowPanel>().FirstOrDefault()
        : null;

    /// <summary>
    /// Opens the container picked in the loot window against the editor's game (<c>--roll</c>): a source's
    /// reagent at the party's harvest share, or its loot table rolled, or its gold, and the item it always
    /// holds. Its flags stay as they are, so it can be opened again.
    /// </summary>
    public void Roll()
    {
        if (_selected?.Object is not ContainerObject record || _game is not { } game || _catalog is not { } catalog)
            return;
        var container = new HBHT.Core.Items.Container(record, catalog.Plugins.Get<ContainerKindRecord>(record.Kind));
        var party = game.Game.Party;
        var (pile, gold) = container.Kind.Harvest is not null
            ? (container.Reagent(Containers.HarvestShare(party, _random), game.Game.Items), 0)
            : container.Contents(game.Game.Items, id => catalog.Plugins.Get<LootRecord>(id), _random);
        if (pile.Stacks.Count == 0)
        {
            // loot_func: with no items, the gold alone, and a message rather than the window.
            party.Gold += (uint)gold;
            _opened.Text = gold > 0 ? $"It held {gold:N0} gold alone, which is the party's now." : "It held nothing.";
            _opened.Visible = true;
            return;
        }
        _opened.Text = "";
        if (_lootWindow is { } old && IsInstanceValid(old))
            old.QueueFree();
        var window = _lootWindow = new Window { Title = $"Loot: {catalog.Describe(record)}", Size = new Vector2I(720, 720), Transient = true };
        window.CloseRequested += window.QueueFree;
        var scroll = new ScrollContainer();
        scroll.SetAnchorsPreset(LayoutPreset.FullRect);
        var panel = BarterWindowPanel.ForLoot(catalog.Plugins, game, pile, gold, catalog.Describe(record));
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(panel);
        window.AddChild(scroll);
        AddChild(window);
        window.PopupCentered();
    }

    /// <summary>Every record ID the fields name.</summary>
    private static IEnumerable<RecordId> Links(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => Links(p.Value)),
        JsonArray a => a.SelectMany(Links),
        JsonValue v when v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id) => [id],
        _ => [],
    };
}
