using System.Numerics;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Chunks;

/// <summary>
/// Keeps the 3×3 chunks around a point loaded, as the original's zone engine does (<c>ZoneDatMtx</c>):
/// each chunk's collision, which goes into the <see cref="CollisionWorld"/> under its <see cref="ChunkKey"/>
/// (its map set, row and column), and its map objects as they stand while it's loaded (<see cref="LoadedMap"/>).
/// Trek gives a chunk's npcs and encounters their bodies as it loads (<see cref="Loaded"/>); the runtime builds its
/// scenery. Given a <see cref="VisibleWorld"/>, it keeps the solid surfaces the chunks draw there too,
/// under the same keys, which rain and snow land on (<see cref="ChunkSurfaces"/>).
/// </summary>
/// <remarks>Rows run along X and columns along Z, and a chunk's coordinates start at its corner.</remarks>
public sealed class ChunkStreamer
{
    private readonly PluginSet _plugins;
    private readonly GameState _game;
    private readonly ChunkIndex _index;
    /// <summary>The map set's chunks as they are, read as they're first wanted (docs/systems/plugins.md#lazy-loading); null for a cell with none.</summary>
    private readonly Dictionary<ChunkKey, ChunkRecord?> _own = [];
    /// <summary>The loaded chunks as they were drawn as they loaded (<see cref="ChunkRecord.Drawn"/>).</summary>
    private readonly Dictionary<ChunkKey, ChunkRecord> _chunks = [];
    private readonly Dictionary<ChunkKey, LoadedMap> _maps = [];
    private readonly ChunkSurfaces? _surfaces;
    private readonly SolidObjects _solids;
    /// <summary>What's in each chunk's collision for its scene objects, for the chunks with any.</summary>
    private readonly Dictionary<ChunkKey, List<(SceneObject Object, RecordId Scene, bool Made)>> _placed = [];
    /// <summary>Where the way is open in the world, for the loaded chunks with any openings there.</summary>
    private readonly Dictionary<ChunkKey, OpeningBox[]> _openings = [];
    /// <summary>The scene objects that came where the player stands, which can be walked through until he's out of them.</summary>
    private readonly List<(LoadedMap Map, SceneObject Object)> _waiting = [];

    public ChunkStreamer(PluginSet plugins, GameState game, CollisionWorld world, MapSetRecord set, VisibleWorld? visible = null)
    {
        _plugins = plugins;
        _game = game;
        _index = ChunkIndex.For(plugins);
        _solids = new SolidObjects(plugins);
        World = world;
        Visible = visible;
        if (visible is not null)
            _surfaces = new ChunkSurfaces(plugins);
        MapSet = set;
        Change(set);
    }

    public MapSetRecord MapSet { get; private set; }

    /// <summary>The loaded chunks' collision.</summary>
    public CollisionWorld World { get; }

    /// <summary>The solid surfaces the loaded chunks draw, if it keeps them.</summary>
    public VisibleWorld? Visible { get; }

    /// <summary>A chunk has loaded: its collision is in the world and its objects are activated.</summary>
    public event Action<ChunkRecord, LoadedMap>? Loaded;

    /// <summary>A chunk is going: its collision and objects go after this.</summary>
    public event Action<ChunkRecord, LoadedMap>? Unloading;

    /// <summary>The chunk the 3×3 was last loaded around.</summary>
    public ChunkKey Centre { get; private set; }

    /// <summary>The point the 3×3 was last loaded around (<see cref="Update"/>).</summary>
    public Vector3 Focus { get; private set; }

    /// <summary>The loaded chunks and their map objects.</summary>
    public IEnumerable<(ChunkRecord Chunk, LoadedMap Map)> All => _maps.Select(m => (_chunks[m.Key], m.Value));

    /// <summary>The chunk a point is in.</summary>
    public ChunkKey CellAt(Vector3 position) =>
        new(MapSet.Id, (int)MathF.Floor(position.X / MapSet.CellSize), (int)MathF.Floor(position.Z / MapSet.CellSize));

    /// <summary>The chunk a point is in, as it was drawn if it's loaded.</summary>
    public ChunkRecord? ChunkAt(Vector3 position) => Drawn(CellAt(position));

    /// <summary>A chunk of the map set by its name, such as <c>I08</c> (<see cref="ChunkRecord.NameOf"/>), as it was drawn if it's loaded.</summary>
    public ChunkRecord? Find(string name) => ChunkRecord.CellOf(name) is { } cell ? Drawn(new ChunkKey(MapSet.Id, cell.Row, cell.Column)) : null;

    /// <summary>The map set's chunk in a cell, as it is, or null where it has none.</summary>
    public ChunkRecord? Chunk(ChunkKey cell)
    {
        if (cell.MapSet != MapSet.Id)
            return null;
        if (!_own.TryGetValue(cell, out var chunk))
            _own[cell] = chunk = _index.At(cell.MapSet, cell.Row, cell.Column) is { } id ? _plugins.TryGet<ChunkRecord>(id) : null;
        return chunk;
    }

    /// <summary>A chunk of the map set as it was drawn as it loaded, or as it is if it isn't loaded.</summary>
    private ChunkRecord? Drawn(ChunkKey cell) => _chunks.GetValueOrDefault(cell) ?? Chunk(cell);

    public Vector3 Origin(ChunkRecord chunk) => MapSet.Origin(chunk.Row, chunk.Column);

    /// <summary>A loaded chunk's map objects, by the key its collision is under.</summary>
    public LoadedMap? Map(ChunkKey key) => _maps.GetValueOrDefault(key);

    /// <summary>The map objects of the loaded chunk a point is in.</summary>
    public LoadedMap? MapAt(Vector3 position) => _maps.GetValueOrDefault(CellAt(position));

    /// <summary>The chunk a loaded map is.</summary>
    public ChunkRecord? ChunkOf(LoadedMap map) => _chunks.GetValueOrDefault(map.Key);

    /// <summary>
    /// Loads the chunks around <paramref name="position"/> and frees the rest, and loads again a chunk the flags now draw with other
    /// scenes (<see cref="ChunkRecord.Swap"/>), as the original does a cell whose scene isn't the one it was loaded with
    /// (<c>LoadGameBorgScenes</c>). Returns whether any changed.
    /// </summary>
    public bool Update(Vector3 position)
    {
        Focus = position;
        var centre = Centre = CellAt(position);
        // Kept from call to call, as it runs every frame: a set emptied lists what's added in the order it's added, as a new one does.
        var wanted = _wanted;
        wanted.Clear();
        for (var r = centre.Row - 1; r <= centre.Row + 1; r++)
        {
            for (var c = centre.Column - 1; c <= centre.Column + 1; c++)
            {
                var cell = centre with { Row = r, Column = c };
                if (Chunk(cell) is not null)
                    wanted.Add(cell);
            }
        }

        var going = _changing;
        going.Clear();
        foreach (var k in _maps.Keys)
        {
            if (!wanted.Contains(k) || Redrawn(k))
                going.Add(k);
        }
        var changed = going.Count > 0;
        foreach (var cell in going)
            Unload(cell);
        going.Clear();
        foreach (var k in wanted)
        {
            if (!_maps.ContainsKey(k))
                going.Add(k);
        }
        changed |= going.Count > 0;
        foreach (var cell in going)
            Load(Chunk(cell)!);
        return changed;
    }

    private readonly HashSet<ChunkKey> _wanted = [];
    private readonly List<ChunkKey> _changing = [];

    /// <summary>
    /// Reads what loading a chunk of the map set reads ahead of time, from any thread: the triangles of the surfaces it draws,
    /// if it keeps them, and of its scene objects that block the way. Nothing changes but when they're read, so a chunk loads the same whether it was prepared or not, and
    /// the runtime prepares the chunks the next crossing could load off the main thread
    /// (docs/adr/0025-chunks-load-off-the-main-thread.md).
    /// </summary>
    public void Prepare(ChunkRecord chunk)
    {
        _surfaces?.Warm(chunk);
        _solids.Warm(chunk);
    }

    /// <summary>Frees every loaded chunk and streams another map set's, as a teleport into it does.</summary>
    public void Change(MapSetRecord set)
    {
        Clear();
        MapSet = set;
        _own.Clear();
        _chunks.Clear();
    }

    /// <summary>Frees every loaded chunk.</summary>
    public void Clear()
    {
        foreach (var cell in _maps.Keys.ToList())
            Unload(cell);
    }

    /// <summary>
    /// Gates every object of the loaded chunks again by the flags (<see cref="LoadedMap.GateAgain"/>), for a script's or a trigger's
    /// <see cref="ScriptOp.WorldRegate"/>. The maps some object of which came, went or is drawn otherwise, with what did. A chunk the
    /// flags now draw with other scenes is <see cref="Update"/>'s, which loads it again whole.
    /// </summary>
    /// <param name="player">
    /// The player's sphere: a scene object that blocks the way and comes round him is seen at once and blocks once he's out of it
    /// (<see cref="Settle"/>). With none, they block at once, as when a chunk loads.
    /// </param>
    public IReadOnlyList<(LoadedMap Map, GateChanges Changes)> GateAgain(CollisionSphere? player = null)
    {
        var all = new List<(LoadedMap Map, GateChanges Changes)>();
        foreach (var map in _maps.Values)
        {
            var changes = map.GateAgain(_game.Flags, _game.Memory, _game.Party, _game.Random.World);
            if (!changes.Any)
                continue;
            all.Add((map, changes));
            if (player is not null)
            {
                foreach (var o in changes.Scenery)
                {
                    if (o.Blocks && map.IsActive(o.Index) && !_waiting.Contains((map, o)) && IsIn(player, map, o))
                        _waiting.Add((map, o));
                }
            }
            if (changes.Came.Concat(changes.Went).Any(o => o is OpeningObject))
                Open(map);
            if (changes.Scenery.Count > 0)
                Refresh(map);
        }
        if (HidingChunks.GetValue(_plugins, FindHiding).Count > 0)
        {
            foreach (var map in _maps.Values)
            {
                if (!Undrawn(_chunks[map.Key]).SequenceEqual(_undrawn.GetValueOrDefault(map.Key) ?? []))
                    Draw(map);
            }
            Reopened?.Invoke();
        }
        return all;
    }

    /// <summary>Whether scene objects are waiting for the player to be out of them before they block the way (<see cref="Settle"/>).</summary>
    public bool Settling => _waiting.Count > 0;

    /// <summary>Has the scene objects that came round the player block the way, each once he's out of it.</summary>
    public void Settle(CollisionSphere player)
    {
        for (var i = _waiting.Count - 1; i >= 0; i--)
        {
            var (map, o) = _waiting[i];
            var isThere = _maps.GetValueOrDefault(map.Key) == map && map.IsActive(o.Index);
            if (isThere && IsIn(player, map, o))
                continue;
            _waiting.RemoveAt(i);
            if (isThere)
                Place(map);
        }
    }

    // Within the box round it, so in a room of its he's in it until he has left by the way in.
    private bool IsIn(CollisionSphere player, LoadedMap map, SceneObject o)
    {
        var (least, most) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var (solid, scene, made) in _solids.In(map))
        {
            if (solid.Index != o.Index)
                continue;
            foreach (var t in _solids.Placed(solid, scene, made))
            {
                least = Vector3.Min(least, Vector3.Min(t.A, Vector3.Min(t.B, t.C)));
                most = Vector3.Max(most, Vector3.Max(t.A, Vector3.Max(t.B, t.C)));
            }
        }
        if (least.X > most.X)
            return false;
        var at = player.Position - Origin(_chunks[map.Key]);
        return Vector3.DistanceSquared(at, Vector3.Clamp(at, least, most)) < player.Radius * player.Radius;
    }

    /// <summary>Has a loaded chunk's scene objects that block the way in its collision, as they stand now.</summary>
    private void Place(LoadedMap map)
    {
        List<(SceneObject Object, RecordId Scene, bool Made)>? now = null;
        foreach (var solid in _solids.In(map))
        {
            if (!_waiting.Contains((map, solid.Object)))
                (now ??= []).Add(solid);
        }
        var before = _placed.GetValueOrDefault(map.Key);
        if (now is null ? before is null : before is not null && now.SequenceEqual(before))
            return;
        World.Place(map.Key, (now ?? []).SelectMany(s => _solids.Placed(s.Object, s.Scene, s.Made)), Origin(_chunks[map.Key]));
        if (now is null)
            _placed.Remove(map.Key);
        else
            _placed[map.Key] = now;
    }

    /// <summary>
    /// Takes a loaded chunk's scene objects again, after one came or went or a container's model changed: those that block the way,
    /// and its drawn surfaces (<see cref="Visible"/>).
    /// </summary>
    public void Refresh(LoadedMap map)
    {
        if (_maps.GetValueOrDefault(map.Key) != map)
            return;
        Place(map);
        Draw(map);
    }

    /// <summary>Has what a loaded chunk draws among what's drawn (<see cref="Visible"/>), as it stands now.</summary>
    private void Draw(LoadedMap map)
    {
        var chunk = _chunks[map.Key];
        var undrawn = Undrawn(chunk);
        if (undrawn.Count > 0)
            _undrawn[map.Key] = undrawn;
        else
            _undrawn.Remove(map.Key);
        Visible?.Add(map.Key, _surfaces!.For(chunk, map, undrawn), Origin(chunk));
    }

    private readonly Dictionary<ChunkKey, IReadOnlyList<OpeningBox>> _undrawn = [];

    /// <summary>
    /// Where a chunk of the map set isn't to be drawn, in its coordinates: in the openings that hide what's there
    /// (<see cref="OpeningObject.Hides"/>), its own and its neighbours', whose scenes reach over the border. A loaded chunk's are those
    /// there as it stands, and any other's go by the flags, read as they're stored, so that asking changes nothing.
    /// </summary>
    public IReadOnlyList<OpeningBox> Undrawn(ChunkRecord chunk)
    {
        var hiding = HidingChunks.GetValue(_plugins, FindHiding);
        if (hiding.Count == 0)
            return [];
        var own = Origin(chunk);
        return [.. hiding.Where(c => c.MapSet == chunk.MapSet && Math.Abs(c.Row - chunk.Row) <= 1 && Math.Abs(c.Column - chunk.Column) <= 1)
            .SelectMany(c => OpeningBox.In(c, o => o.Hides && (Map(ChunkKey.Of(c))?.IsActive(o.Index) ?? MapObjectPresence.There(o, _game.Flags.IsSetAsStored)))
                .Select(b => b.Moved(Origin(c) - own)))];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PluginSet, IReadOnlyList<ChunkRecord>> HidingChunks = [];

    // Only a mod has openings, and the chunks that mods touch are read already, so none of the base game's is read for this.
    private static IReadOnlyList<ChunkRecord> FindHiding(PluginSet plugins) =>
        [.. plugins.IdsOf(RecordTypes.Chunk).Where(id => plugins.IsModded(id) && ChunkIndex.For(plugins).CellOf(id) is not null)
            .Select(plugins.TryGet<ChunkRecord>).OfType<ChunkRecord>().Where(c => c.Objects.Any(o => o is OpeningObject { Hides: true })).OrderBy(c => c.Row).ThenBy(c => c.Column)];

    /// <summary>
    /// The loaded chunks' map objects were gated again and some mod's openings hide scenery, so where a chunk isn't drawn may have
    /// changed (<see cref="Undrawn"/>), one that isn't loaded here among them.
    /// </summary>
    public event Action? Reopened;

    /// <summary>
    /// Puts out what goes out once reached in the loaded chunks, Oriana's path lights (<see cref="LoadedMap.PutOut"/>),
    /// remembering each under the chunk the 3×3 is loaded around, as the original does under the player's.
    /// </summary>
    /// <returns>The objects put out, with their maps.</returns>
    public IReadOnlyList<(LoadedMap Map, SceneObject Object)> PutOut(in Scenes.SceneView view)
    {
        if (!_chunks.TryGetValue(Centre, out var centre))
            return [];
        List<(LoadedMap, SceneObject)>? putOut = null;
        foreach (var map in _maps.Values)
        {
            var before = putOut?.Count ?? 0;
            foreach (var o in map.PutOut(view, _game.Memory, centre.Id))
                (putOut ??= []).Add((map, o));
            if ((putOut?.Count ?? 0) > before)
                Refresh(map);
        }
        return putOut ?? [];
    }

    // The chunk's collision, and its objects activated by the flags as the original does as it loads
    // (VoxelObjects_Activate), with the scenes the flags draw it with (CheckToggleZoneScene).
    private void Load(ChunkRecord own)
    {
        var cell = ChunkKey.Of(own);
        var chunk = _chunks[cell] = own.Drawn(_game.Flags.Holds);
        var origin = Origin(chunk);
        if (CollisionMesh.For(_plugins, chunk) is { Count: > 0 } collision)
            World.Add(cell, collision, origin);
        var map = _maps[cell] = LoadedMap.Activate(chunk, cell, _game.Flags, _game.Memory, _game.Plugins.Get<ContainerKindRecord>, _game.Party, _game.Random.World, origin);
        Open(map);
        Place(map);
        Draw(map);
        Loaded?.Invoke(chunk, map);
    }

    /// <summary>Has the way open where a loaded chunk's openings are now, through its own collision and its neighbours'.</summary>
    private void Open(LoadedMap map)
    {
        var origin = Origin(_chunks[map.Key]);
        OpeningBox[] now = [.. OpeningBox.In(map.Record, o => map.IsActive(o.Index)).Select(b => b.Moved(origin))];
        if (now.Length > 0)
            _openings[map.Key] = now;
        else if (!_openings.Remove(map.Key))
            return;
        OpenAll();
    }

    // In the chunks' order and not the order they loaded in, as what's left of a wall is cut the same whichever way the player came.
    private void OpenAll() => World.Open([.. _openings.OrderBy(o => o.Key.Row).ThenBy(o => o.Key.Column).SelectMany(o => o.Value)]);

    /// <summary>Whether a loaded chunk's scenes aren't the ones the flags draw it with now. Only a chunk with a swap reads its flag.</summary>
    private bool Redrawn(ChunkKey cell) => Chunk(cell) is { Swap: not null } own && own.Drawn(_game.Flags.Holds) != _chunks[cell];

    private void Unload(ChunkKey cell)
    {
        Unloading?.Invoke(_chunks[cell], _maps[cell]);
        _maps.Remove(cell);
        _chunks.Remove(cell);
        World.Remove(cell);
        _placed.Remove(cell);
        _undrawn.Remove(cell);
        if (_openings.Remove(cell))
            OpenAll();
        _waiting.RemoveAll(w => w.Map.Key == cell);
        Visible?.Remove(cell);
    }
}
