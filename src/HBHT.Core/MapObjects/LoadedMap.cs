using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Flags;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Core.Scenes;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.MapObjects;

/// <summary>How a container's model shows (<c>replace_container_voxel</c>): as placed, opened, or destroyed.</summary>
public enum ContainerLook
{
    Closed,
    Opened,
    Destroyed,
}

/// <summary>
/// A teleporter as it stands while its chunk is loaded: its lock, trap and secret, which its flags clear
/// as the chunk loads (<c>TP_lock_secret_check</c>), and picking, disarming and finding clear until then.
/// </summary>
public sealed class Teleporter(TeleporterObject record)
{
    /// <summary>The lock's level, or 0 once it's open.</summary>
    public int LockLevel { get; internal set; } = record.LockLevel;

    /// <summary>The trap's level, or 0 once it's disarmed or gone off.</summary>
    public int TrapLevel { get; internal set; } = record.TrapLevel;

    /// <summary>The skill a secret door needs before it's there, or 0 once found.</summary>
    public int SecretLevel { get; internal set; } = record.SecretLevel;
}

/// <summary>What gating a chunk's objects again changed (<see cref="LoadedMap.GateAgain"/>).</summary>
/// <param name="Came">The objects now active, but for containers' models.</param>
/// <param name="Went">The objects no longer active, but for containers' models.</param>
/// <param name="Scenery">The scene objects to be drawn otherwise: come, gone, or a container's model showing it opened, destroyed or whole again.</param>
public sealed record GateChanges(IReadOnlyList<MapObject> Came, IReadOnlyList<MapObject> Went, IReadOnlyList<SceneObject> Scenery)
{
    public bool Any => Came.Count + Went.Count + Scenery.Count > 0;
}

/// <summary>
/// A chunk's map objects as the zone engine holds them while the chunk is loaded (a <c>Borg9Data</c>):
/// which are active, its containers' and teleporters' locks and traps, and how containers' models show.
/// Loading a chunk activates its objects by the flags (<see cref="Activate"/>); what using them changes
/// lasts until the chunk is loaded again, and a mod's script can gate them again while it is (<see cref="GateAgain"/>).
/// </summary>
public sealed class LoadedMap
{
    /// <summary>How far <see cref="Linked"/> follows links, as <c>GetVoxelObjectFromLink</c> does.</summary>
    public const int MaxLinks = 51;

    private readonly Dictionary<int, MapObject> _objects;
    private readonly HashSet<int> _active = [];
    private readonly Dictionary<int, Container> _containers = [];
    private readonly Dictionary<int, Teleporter> _teleporters = [];
    private readonly Dictionary<int, ContainerLook> _looks = [];
    private readonly Dictionary<int, CameraMove> _cameraMoves = [];
    /// <summary>What each object's flags said as it was last gated (<see cref="GatesOf"/>), which gating again weighs what they say now against.</summary>
    private readonly Dictionary<int, Gates> _gates = [];
    /// <summary>The flags as they're stored, for noting an object's gates without bringing the network up to date.</summary>
    private Func<RecordId, bool>? _stored;

    private LoadedMap(ChunkRecord record, ChunkKey key)
    {
        Record = record;
        Key = key;
        _objects = record.Objects.ToDictionary(o => o.Index);
    }

    public ChunkRecord Record { get; }

    /// <summary>The chunk it is, which its collision and drawn surfaces are under in the world.</summary>
    public ChunkKey Key { get; }

    /// <summary>Where the chunk's origin is in the world, which its objects' positions are relative to.</summary>
    public Vector3 Origin { get; private init; }

    /// <summary>
    /// The best Ranger's share of what herb, spice and gem sources give, rolled as the chunk's objects
    /// are activated (<c>set_ranger_float</c>).
    /// </summary>
    public float HarvestShare { get; private set; }

    public MapObject? this[int index] => _objects.GetValueOrDefault(index);

    /// <summary>Its object a map object's ID names, by its key (a number or a plugin's name), or null if the ID names another chunk or none.</summary>
    public MapObject? this[RecordId id] => Record.PositionOf(id) is { } position ? this[position] : null;

    public IEnumerable<MapObject> Objects => Record.Objects;

    /// <summary>Whether an object is active: there, and for one that can be used, not used up (<c>VOXEL_Active</c>).</summary>
    public bool IsActive(int index) => _active.Contains(index);

    private void SetActive(int index, bool active)
    {
        if (active)
            _active.Add(index);
        else
            _active.Remove(index);
    }

    /// <summary>
    /// Makes an object active or not as play uses it: a container opened, gathered or blown up, or its model hidden with it. What its
    /// flags say now, which using it may have written, is what gating again weighs a later change against (<see cref="GateAgain"/>), but for
    /// whether a container whose model stays is there, which is still for gating again to see.
    /// </summary>
    internal void SetActiveInPlay(int index, bool active)
    {
        SetActive(index, active);
        if (_stored is null || !_gates.TryGetValue(index, out var was) || this[index] is not { } o)
            return;
        var now = GatesOf(o, _stored);
        _gates[index] = Container(index) is { Kind.Stays: true } ? now & ~Gates.There | was & Gates.There : now;
    }

    /// <summary>A container's lock and trap, or null if the object isn't one.</summary>
    public Container? Container(int index) => _containers.GetValueOrDefault(index);

    /// <summary>A teleporter's lock, trap and secret, or null if the object isn't one.</summary>
    public Teleporter? Teleporter(int index) => _teleporters.GetValueOrDefault(index);

    /// <summary>
    /// A camera object's move, which keeps where it's got to while the chunk is loaded, to its
    /// reference point in the world (<c>FindReferncePoint</c>), or above the player without one.
    /// </summary>
    public CameraMove CameraMove(CameraObject camera)
    {
        if (!_cameraMoves.TryGetValue(camera.Index, out var move))
        {
            var point = camera.ReferencePoint is { } id && this[id] is ReferencePointObject reference
                ? Origin + reference.Position
                : (Vector3?)null;
            _cameraMoves[camera.Index] = move = new CameraMove(camera.Flags, point, new Vector3(camera.Pitch, camera.Distance, camera.Ticks));
        }
        return move;
    }

    /// <summary>Which of its models a container's scene object shows.</summary>
    public ContainerLook Look(int sceneIndex) => _looks.GetValueOrDefault(sceneIndex);

    internal void SetLook(int sceneIndex, ContainerLook look) => _looks[sceneIndex] = look;

    /// <summary>What a scene object's nearest level shows: its own model, or a container's opened or destroyed one.</summary>
    public SceneModel Nearest(SceneObject o) => Nearest(o, Look(o.Index));

    /// <summary>What a scene object's nearest level shows with a container's look.</summary>
    public static SceneModel Nearest(SceneObject o, ContainerLook look) => look switch
    {
        ContainerLook.Opened => o.Nearest(opened: true, destroyed: false),
        ContainerLook.Destroyed => o.Nearest(opened: false, destroyed: true),
        _ => o.Models[0],
    };

    /// <summary>
    /// The object of type <typeparamref name="T"/> an object works with, following links from object to
    /// object (<c>GetVoxelObjectFromLink</c>, checked in 1.0's code): a container's model, or the actor a
    /// trigger animates. An object with no link is its own. Null where the chain ends elsewhere, which the
    /// original crashes on.
    /// </summary>
    public T? Linked<T>(MapObject from) where T : MapObject => Follow<T>(Record, from);

    private static T? Follow<T>(ChunkRecord record, MapObject from) where T : MapObject
    {
        var o = from;
        for (var i = 0; i < MaxLinks && o.Link is { } link; i++)
        {
            if (record.Object(link) is not { } next)
                return null;
            o = next;
            if (o is T found)
                return found;
        }
        return o as T;
    }

    /// <summary>
    /// How the model of a container whose kind stays (<see cref="ContainerKindRecord.Stays"/>) shows (<c>exploding_container_check</c>):
    /// opened if its opened flag is set or it's remembered as emptied, else destroyed if its exploded flag is set, else as placed. Null for
    /// any other, whose model shows only while it is there. What <see cref="Activate"/> does and the editor's map view does by its game's flags.
    /// </summary>
    /// <param name="map">The map the container is in, which the memory keys it by.</param>
    public static ContainerLook? LookOf(RecordId map, ContainerObject o, ContainerKindRecord kind, Func<RecordId, bool> isSet, MapObjectMemory memory)
    {
        if (!kind.Stays)
            return null;
        if (o.Opened is { } opened && isSet(opened) || Remembered(memory, map, o))
            return ContainerLook.Opened;
        return o.Exploded is { } exploded && isSet(exploded) ? ContainerLook.Destroyed : ContainerLook.Closed;
    }

    /// <summary>
    /// The model each scene object a container links to shows, by the scene object's index, for the containers whose look isn't as
    /// placed (<see cref="LookOf"/>): the choice <see cref="Activate"/> makes as a chunk loads, without activating anything.
    /// </summary>
    /// <param name="kinds">The container kinds, which its containers name.</param>
    public static IReadOnlyDictionary<int, ContainerLook> Looks(ChunkRecord record, Func<RecordId, bool> isSet, MapObjectMemory memory,
        Func<RecordId, ContainerKindRecord> kinds)
    {
        var looks = new Dictionary<int, ContainerLook>();
        foreach (var container in record.Objects.OfType<ContainerObject>())
        {
            if (LookOf(record.Id, container, kinds(container.Kind), isSet, memory) is { } look and not ContainerLook.Closed
                && Follow<SceneObject>(record, container) is { } scene)
                looks[scene.Index] = look;
        }
        return looks;
    }

    /// <summary>
    /// A chunk's objects as it loads (<c>VoxelObjects_Activate</c>, the original's <c>gVoxelFuncs2</c>):
    /// each is active if it's there by its flags (<see cref="MapObjectPresence"/>) and not only for a
    /// console without the Expansion Pak, with these rules besides.
    /// <list type="bullet">
    /// <item>A container needs its <see cref="MapObject.Visible"/> and <see cref="MapObject.Enabled"/> to hold, and not to be opened,
    /// remembered as emptied, or destroyed. The model of one whose kind stays (<see cref="ContainerKindRecord.Stays"/>) is there while
    /// the two hold, and shows it opened or destroyed; any other's is there only while it is.</item>
    /// <item>A teleporter's lock and trap are gone while their flags are set, and a secret door that
    /// needs a skill is there only once found, or if the party's search reaches its level.</item>
    /// <item>A scene object remembered as put out (<see cref="PutOut"/>) isn't there (<c>0x80017af8</c> in 1.0
    /// looks every scene object up in the chart).</item>
    /// </list>
    /// </summary>
    /// <param name="kinds">The container kinds, which its containers name.</param>
    public static LoadedMap Activate(ChunkRecord record, ChunkKey key, FlagNetwork flags, MapObjectMemory memory,
        Func<RecordId, ContainerKindRecord> kinds, Characters.Party party, IRandom random, Vector3 origin = default)
    {
        var map = Activate(record, key, flags.IsSet, memory, kinds, (party, random), origin);
        // As stored: activating them has read what it goes by, and reading more here could bring the network up to date sooner.
        map._stored = flags.IsSetAsStored;
        foreach (var o in record.Objects)
            map._gates[o.Index] = GatesOf(o, map._stored);
        return map;
    }

    /// <summary>
    /// A chunk's objects as <see cref="Activate"/> would find them, for drawing its scenery alone, as the Draw Distance setting's
    /// Extended does beyond the 3×3 (<see cref="Chunks.SceneryRing"/>): its scene objects there by their flags and not remembered
    /// as put out, and its containers' models opened or destroyed, by the same rules. It changes nothing in the game: the flags are
    /// read as they're stored (<see cref="FlagNetwork.IsSetAsStored"/>), nothing is rolled, so there's no Ranger's share, and a
    /// secret door that needs a skill and isn't found isn't there. Nothing that plays may use what it returns.
    /// </summary>
    public static LoadedMap Scenery(ChunkRecord record, ChunkKey key, FlagNetwork flags, MapObjectMemory memory,
        Func<RecordId, ContainerKindRecord> kinds, Vector3 origin = default) =>
        Activate(record, key, flags.IsSetAsStored, memory, kinds, rolls: null, origin);

    private static LoadedMap Activate(ChunkRecord record, ChunkKey key, Func<RecordId, bool> isSet, MapObjectMemory memory,
        Func<RecordId, ContainerKindRecord> kinds, (Characters.Party Party, IRandom Random)? rolls, Vector3 origin)
    {
        var map = new LoadedMap(record, key) { Origin = origin };
        if (rolls is var (party, random))
            map.HarvestShare = Containers.HarvestShare(party, random);

        foreach (var o in record.Objects)
        {
            var active = o switch
            {
                ContainerObject container => map.ActivateContainer(container, kinds(container.Kind), isSet, memory),
                TeleporterObject teleporter => map.ActivateTeleporter(teleporter, isSet, rolls),
                SceneObject scene => MapObjectPresence.There(o, isSet) && !map.Remembered(memory, scene),
                _ => MapObjectPresence.There(o, isSet),
            };
            map.SetActive(o.Index, active);
        }

        foreach (var container in record.Objects.OfType<ContainerObject>())
        {
            if (map.Linked<SceneObject>(container) is { } scene)
                map.ShowModel(container, scene.Index, isSet);
        }
        return map;
    }

    /// <summary>
    /// Gates the scene objects no container links to again by the flags, as the pause menu closes, so that what changed there shows, and
    /// keeps those remembered as put out out. The port's: 1.0 keeps a chunk it has loaded as it is (docs/systems/map-objects.md#gating-again).
    /// Returns whether any came or went.
    /// </summary>
    public bool Regate(FlagNetwork flags, MapObjectMemory memory)
    {
        var models = ContainerModels();
        var changed = false;
        foreach (var scene in Record.Objects.OfType<SceneObject>())
        {
            if (models.Contains(scene.Index))
                continue;
            var gates = GatesOf(scene, flags.IsSet);
            if (_stored is not null)
                _gates[scene.Index] = gates;
            var there = gates != 0 && !Remembered(memory, scene);
            if (there == IsActive(scene.Index))
                continue;
            SetActive(scene.Index, there);
            changed = true;
        }
        return changed;
    }

    /// <summary>The scene objects a container links to, whose being there is the container's.</summary>
    private HashSet<int> ContainerModels() =>
        Record.Objects.OfType<ContainerObject>().Select(c => Linked<SceneObject>(c)?.Index).OfType<int>().ToHashSet();

    /// <summary>What the flags say of an object, which activating it goes by.</summary>
    [Flags]
    private enum Gates : byte
    {
        None = 0,
        /// <summary>Its gates hold (<see cref="MapObjectPresence"/>), for a container whether or not it's been opened.</summary>
        There = 1,
        /// <summary>A container's opened flag is set, or a secret door's found flag.</summary>
        Opened = 2,
        /// <summary>A container's exploded flag is set.</summary>
        Exploded = 4,
    }

    private static Gates GatesOf(MapObject o, Func<RecordId, bool> isSet)
    {
        bool Set(RecordId? flag) => flag is { } f && isSet(f);
        return o switch
        {
            ContainerObject c => (MapObjectPresence.Allowed(c, isSet) ? Gates.There : 0) | (Set(c.Opened) ? Gates.Opened : 0)
                | (Set(c.Exploded) ? Gates.Exploded : 0),
            TeleporterObject t => (MapObjectPresence.There(t, isSet) ? Gates.There : 0) | (Set(t.Found) ? Gates.Opened : 0),
            _ => MapObjectPresence.There(o, isSet) ? Gates.There : 0,
        };
    }

    /// <summary>
    /// Gates every object again by the flags, for a script's or a trigger's <see cref="ScriptOp.WorldRegate"/>: one whose flags say
    /// otherwise than when it was last gated becomes what loading the chunk would make of it (<see cref="Activate"/>), and the rest are
    /// left as they stand, used up, unlocked or put out, with nothing rolled again for them. The Ranger's share stays the one
    /// rolled as the chunk loaded. The bodies of npcs and encounters, sounds and what's drawn are for the caller to bring into line with what's returned.
    /// </summary>
    public GateChanges GateAgain(FlagNetwork flags, MapObjectMemory memory, Characters.Party party, IRandom random)
    {
        var models = ContainerModels();
        var touched = new HashSet<int>();
        var came = new List<MapObject>();
        var went = new List<MapObject>();
        var scenery = new List<SceneObject>();
        foreach (var o in Record.Objects)
        {
            if (models.Contains(o.Index))
                continue;
            var was = _gates.GetValueOrDefault(o.Index);
            var now = GatesOf(o, flags.IsSet);
            if (now == was)
                continue;
            _gates[o.Index] = now;
            var active = IsActive(o.Index);
            var there = (now & Gates.There) != 0;
            switch (o)
            {
                case ContainerObject container:
                    var model = Linked<SceneObject>(container)?.Index;
                    var before = model is { } m ? (IsActive(m), Look(m)) : default;
                    if (model is { } own)
                        _looks.Remove(own);
                    SetActive(o.Index, ActivateContainer(container, Container(o.Index)!.Kind, flags.IsSet, memory));
                    if (model is { } shown)
                    {
                        SetModels(shown, flags.IsSet);
                        if (before != (IsActive(shown), Look(shown)) && touched.Add(shown))
                            scenery.Add((SceneObject)_objects[shown]);
                    }
                    break;
                case TeleporterObject teleporter when !there || (was & Gates.There) == 0:
                    SetActive(o.Index, ActivateTeleporter(teleporter, flags.IsSet, (party, random)));
                    break;
                case TeleporterObject when (now & Gates.Opened) != 0:
                    // A secret door told of rather than found: there, its lock and trap as they stand.
                    Teleporter(o.Index)!.SecretLevel = 0;
                    SetActive(o.Index, true);
                    break;
                case TeleporterObject:
                    break;
                case SceneObject scene:
                    SetActive(o.Index, there && !Remembered(memory, scene));
                    if (IsActive(o.Index) != active)
                        scenery.Add(scene);
                    break;
                default:
                    SetActive(o.Index, there);
                    break;
            }
            if (IsActive(o.Index) != active)
                (active ? went : came).Add(o);
        }
        return new GateChanges(came, went, scenery);
    }

    /// <summary>Whether a container's model is there, by the containers that link to it, the last in the chunk having the say, as it loads.</summary>
    private void SetModels(int scene, Func<RecordId, bool> isSet)
    {
        foreach (var container in Record.Objects.OfType<ContainerObject>())
        {
            if (Linked<SceneObject>(container)?.Index == scene)
                ShowModel(container, scene, isSet);
        }
    }

    // render_container: a chest's model is there whether it's opened or not; a herb source's while the source is.
    private void ShowModel(ContainerObject container, int scene, Func<RecordId, bool> isSet) =>
        SetActive(scene, IsActive(container.Index) || Container(container.Index)!.Kind.Stays && MapObjectPresence.Allowed(container, isSet));

    /// <summary>Whether a scene object is remembered as put out.</summary>
    public bool Remembered(MapObjectMemory memory, SceneObject scene) =>
        memory.Find(new Memory(Record.ObjectId(scene), MemoryKind.PutOut)) is not null;

    /// <summary>
    /// The distances what goes out once reached is put out by (<see cref="PutOut"/>): the original's, whatever the Draw distance
    /// and Model detail settings, the user's choice. Putting a light out is the game's behaviour, which a save keeps, not how far
    /// the scenery draws, so the settings don't scale it (docs/systems/rendering.md#draw-distance), and it isn't a setting the
    /// session is handed (<see cref="SessionSettings"/>).
    /// </summary>
    public static readonly ObjectDistance PutOutDistances = ObjectDistance.Original;

    /// <summary>
    /// Puts out the active objects that go out once reached (<see cref="SceneObject.GoesOut"/>, Oriana's path
    /// lights) whose first level of detail the original draws from <paramref name="view"/> and whose second it
    /// doesn't: within 2 short of the first level's distance, 3 for the lights, and in view
    /// (<c>RenderVoxelScenes</c>, <c>0x8000cda0</c> in 1.0). Each stops being active, so it's gone from the next
    /// frame, without fading, and is remembered for its lifetime (<see cref="MemoryRules.PutOut"/>, 1.0's 16 map loads), which
    /// keeps it out whenever its chunk loads till then. Walking away doesn't bring it back.
    /// </summary>
    /// <remarks>
    /// It goes by the original's distances whatever the draw distance is set to (<see cref="PutOutDistances"/>), since it's
    /// the game's behaviour, not how far it draws. The original keys the memory under the chunk the player is in, with
    /// the object's index in its own map, wherever the object is (the call passes the zone engine's current
    /// map set, row and column with no offset, <c>0x11</c>). So a light in a neighbour, reached from across
    /// the chunk's edge, goes out until its chunk loads again, and the memory names the object at that index
    /// in the player's chunk, which stays out the next time that chunk loads if it's a scene object. Ported
    /// as it is. Of the 23 lights only one is within 3 of its chunk's edge, across the ground: object 48 of J08,
    /// 2.99 from J09, so it can hardly happen.
    /// </remarks>
    /// <param name="view">Where the original draws the scene objects from this frame.</param>
    /// <param name="centre">The map of the chunk the player is in.</param>
    /// <returns>The objects put out.</returns>
    public IReadOnlyList<SceneObject> PutOut(in SceneView view, MapObjectMemory memory, RecordId centre)
    {
        List<SceneObject>? putOut = null;
        Span<byte> alphas = stackalloc byte[2];
        foreach (var o in Record.Objects)
        {
            if (o is not SceneObject { GoesOut: true } scene || !IsActive(scene.Index))
                continue;
            SceneObjectFade.Alphas(scene, Origin, view, alphas, PutOutDistances);
            if (alphas[0] == 0 || alphas[1] != 0)
                continue;
            SetActive(scene.Index, false);
            memory.Remember(new Memory(ChunkRecord.ObjectId(centre, ChunkRecord.KeyOf(scene)), MemoryKind.PutOut), 0);
            (putOut ??= []).Add(scene);
        }
        return putOut ?? [];
    }

    /// <summary>Whether a container is remembered as emptied, which it is when it has no opened flag.</summary>
    public bool Remembered(MapObjectMemory memory, ContainerObject container) => Remembered(memory, Record.Id, container);

    private static bool Remembered(MapObjectMemory memory, RecordId map, MapObject o) =>
        memory.Find(new Memory(ChunkRecord.ObjectId(map, ChunkRecord.KeyOf(o)), MemoryKind.Opened)) is not null;

    // exploding_container_check.
    private bool ActivateContainer(ContainerObject o, ContainerKindRecord kind, Func<RecordId, bool> isSet, MapObjectMemory memory)
    {
        var container = _containers[o.Index] = new Container(o, kind);
        var scene = Linked<SceneObject>(o);
        if (LookOf(Record.Id, o, kind, isSet, memory) is not { } look)
            return MapObjectPresence.There(o, isSet) && !Remembered(memory, o);
        if (look == ContainerLook.Closed)
            return MapObjectPresence.There(o, isSet);
        if (scene is not null)
            SetLook(scene.Index, look);
        if (look == ContainerLook.Opened)
            container.Empty();
        return false;
    }

    // TP_lock_secret_check.
    private bool ActivateTeleporter(TeleporterObject o, Func<RecordId, bool> isSet, (Characters.Party Party, IRandom Random)? rolls)
    {
        var teleporter = _teleporters[o.Index] = new Teleporter(o);
        if (!MapObjectPresence.There(o, isSet))
            return false;
        if (teleporter.SecretLevel != 0)
        {
            if (o.Found is not { } secret || !isSet(secret))
            {
                if (rolls is not var (party, random) || party.SecretSearch(random) < teleporter.SecretLevel)
                    return false;
            }
            teleporter.SecretLevel = 0;
        }
        if (o.TrapDisarmed is { } trap && isSet(trap))
            teleporter.TrapLevel = 0;
        if (o.Unlocked is { } locked && isSet(locked))
            teleporter.LockLevel = 0;
        return true;
    }
}
