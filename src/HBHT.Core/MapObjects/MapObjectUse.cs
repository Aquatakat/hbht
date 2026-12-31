using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Flags;
using HBHT.Core.Items;
using HBHT.Core.Physics;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.MapObjects;

/// <summary>What using map objects asks of the runtime or the editor showing the world.</summary>
public interface IMapObjectHost
{
    /// <summary>
    /// Goes through a teleporter, in the chunk <paramref name="from"/>: the fade, then the player arriving
    /// (<c>set_teleport_pointer</c>, then <c>TeleportPlayer</c>; see <see cref="TeleportArrival"/>).
    /// </summary>
    void Teleport(LoadedMap from, TeleporterObject teleporter);

    /// <summary>
    /// Opens the loot window on what a container held (<c>build_loot_menu</c>). The gold, which it shows,
    /// is already the party's.
    /// </summary>
    void OpenLoot(ItemPile loot, int gold);

    /// <summary>Starts a script object's script (<c>dialouge_vobject_func</c>).</summary>
    void StartScript(LoadedMap map, ScriptObject script);

    /// <summary>
    /// A pressed on an npc's or encounter's body (<c>monsterpary_func</c>): a talker's conversation starts
    /// (<see cref="Trek.Conversation"/>), and a hunter's battle. Does nothing by default.
    /// </summary>
    void Talk(LoadedMap map, PartyObject party) { }

    /// <summary>Asks an actor a scene object places for an animation (<c>Borg7_SetAnimation</c>).</summary>
    void Animate(LoadedMap map, SceneObject actor, int request);

    /// <summary>A scene object's look or presence changed: a container opened, destroyed or taken.</summary>
    void Changed(LoadedMap map, SceneObject scene);

    /// <summary>A one-shot sound plays.</summary>
    void Sound(Audio.OneShot sound);

    /// <summary>A trapped container goes off where it stands, in the world: its fires, burst and lights (<see cref="Particles.Explosion"/>).</summary>
    void Explode(Vector3 at) { }
}

/// <summary>
/// Using map objects in trek (<c>objectJumpTables.cpp</c>, <c>voxObjects2.cpp</c>, <c>voxelProcess.cpp</c>,
/// <c>lockpick.cpp</c>, <c>trapmenu.cpp</c>): what A reaches and does, what walking into a tangible object
/// or onto a trigger triangle does, and the popups each shows. Only the chunk the player is in counts, as
/// the original keeps only its objects at hand.
/// </summary>
/// <remarks>
/// <para>
/// Each step that needs the player's say shows a popup and waits: a secret door found, a trap's menu, a
/// lock picked, a trap's damage. Closing the popup of a secret door, a disarmed trap or a picked lock uses
/// the object again, so the next step follows; so does closing a door's trap's damage, which then opens it.
/// </para>
/// <para>
/// Npcs and encounters, which A also reaches, are the wanderers' (<see cref="Trek.TrekLoop.UseNearest"/> adds the body A reaches). Camera
/// objects take the camera (<see cref="Camera"/>).
/// </para>
/// </remarks>
public sealed partial class MapObjectUse(GameState game, MenuText text, IMapObjectHost host) : IMenuClock
{
    /// <summary>How many objects A weighs at once (<c>obj_ref_func</c>'s list).</summary>
    public const int MaxCandidates = 16;

    /// <summary>How long a container's opening sound and a trap's explosion play, in ticks.</summary>
    public const int ContainerSoundTicks = 180, ExplosionTicks = 240;

    private Action? _onClose;
    private Action<int>? _onChoose;

    /// <summary>The collision whose toggles triggers change, keyed by <see cref="LoadedMap.Key"/>.</summary>
    public CollisionWorld? World { get; set; }

    /// <summary>The popup over the world, if one is up: from when it's made, fading in, to the press that closes it.</summary>
    public TrekPopup? Popup { get; private set; }

    /// <summary>
    /// A popup fading out after the press that closed it. It's only drawn: what waited on it ran at the press, and trek runs
    /// on, taking presses, as in 1.0, where the press's callback clears <c>Popups.Message</c> (<c>0x800D8160</c>) as it starts
    /// the fade (<c>Popups.OnNoticeClosed</c>, <c>0x8001152C</c>).
    /// </summary>
    public TrekPopup? Leaving { get; private set; }

    /// <summary>How many ticks the popups have been stepped, whether or not one is up, which their menus fade and pulse by.</summary>
    public int Ticks { get; private set; }

    /// <summary>
    /// The map object whose trap's menu is <see cref="Popup"/>, and the trap's level, while it's up: what its Disarm would try, which the
    /// playthrough bot weighs against the roll the menu holds still (<see cref="Items.Containers.WouldDisarm"/>).
    /// </summary>
    public (RecordId Object, int Level)? Trap { get; private set; }

    /// <summary>Steps the popup up and the one fading out by a 60 Hz tick, dropping the second once it's gone.</summary>
    public void Step()
    {
        Ticks++;
        Popup?.Step();
        Leaving?.Step();
        if (Leaving?.IsGone == true)
            Leaving = null;
    }

    private FlagNetwork Flags => game.Flags;

    private Party Party => game.Party;

    private bool Holds(FlagGate? gate) => gate is null || Flags.Holds(gate);

    // MapObjects.WriteUsed (0x80011760): each of a map object's writes brings the flags up to date at once, with a flag in the
    // slot or not.
    private void Write(FlagWrite? used) => Flags.TrySetAndProcess(used?.Flag, used is not { Clear: true });

    // A, B and the stick on a popup.

    /// <summary>
    /// A press while a popup is up, which takes every button: A closes a message or chooses, B closes, and up and down
    /// move a choice's cursor. Whether the press did anything.
    /// </summary>
    public bool Press(MenuAction action)
    {
        if (Popup is null)
            return false;
        // Fading in, it takes no press, and nothing under it does either.
        if (!Popup.IsOpen)
            return false;
        switch (action)
        {
            case MenuAction.Accept:
                Accept();
                return true;
            case MenuAction.Back:
                Back();
                return true;
            case MenuAction.Up or MenuAction.Down:
                MoveCursor(action.Vertical());
                return true;
            default:
                return false;
        }
    }

    /// <summary>A: closes a message, or chooses the cursor's option.</summary>
    public void Accept()
    {
        if (Popup is not { } popup)
            return;
        if (popup.Kind == TrekPopupKind.Choice)
        {
            var choose = _onChoose;
            Close();
            choose?.Invoke(popup.Choices.Cursor);
        }
        else
        {
            var then = _onClose;
            Close();
            then?.Invoke();
        }
    }

    /// <summary>B: closes a message as A does, or a choice without choosing.</summary>
    public void Back()
    {
        if (Popup is { Kind: TrekPopupKind.Choice })
            Close();
        else
            Accept();
    }

    /// <summary>Moves a choice's cursor.</summary>
    public void MoveCursor(int by) => Popup?.Choices.Move(by);

    /// <summary>Says something in trek's message box (<c>TrekTextPopup</c>), which A or B closes.</summary>
    public void Tell(string text) => Show(TrekPopup.Message(text));

    private void Close()
    {
        if (Popup is { } popup)
        {
            popup.Close(Ticks);
            Leaving = popup;
        }
        Popup = null;
        Trap = null;
        _onClose = null;
        _onChoose = null;
    }

    private void Show(TrekPopup popup, Action? then = null)
    {
        (popup.Clock, popup.ShownFrom) = (this, Ticks);
        Popup = popup;
        Trap = null;
        _onClose = then;
        _onChoose = null;
    }

    // What A reaches.

    /// <summary>
    /// The object A uses (<c>obj_ref_func</c>): of the objects the grid cell the player is in lists (off the
    /// grid, the first cell's; see <see cref="ChunkRecord.ListedAt"/>), those active, not tangible and within
    /// reach by each type's test, after the body A reaches, if any; the one alone, or else the best by
    /// nearness and by facing: (farthest − its distance) / farthest + (1 + the cosine of its bearing off
    /// the heading) / 2, the later on a tie. Null if none.
    /// </summary>
    /// <param name="at">The player's centre, in the chunk's coordinates.</param>
    /// <param name="heading">The way the player faces, in X and Z.</param>
    /// <param name="radius">The player's radius, which a container's reach adds.</param>
    /// <param name="body">
    /// The npc or encounter whose body A reaches (see <see cref="Trek.Wanderers.Reaches"/>), where its body is in
    /// the chunk's coordinates, and how far across the ground, which it's weighed by.
    /// </param>
    /// <param name="farther">
    /// Not A's: every object of the chunk within this distance that A would use if it reached that far (its kind's test
    /// passing but for the distance), weighed alike. The enhanced trek camera's nudge asks it, so it and A agree.
    /// </param>
    public MapObject? Reach(LoadedMap map, Vector3 at, Vector2 heading, float radius, (PartyObject Party, Vector3 At, float Distance)? body = null,
        float? farther = null)
    {
        // A reach past the grid's weighs all the chunk's objects.
        var listed = farther is null ? map.Record.ListedAt(at).Select(i => map[i]).OfType<MapObject>() : map.Objects;
        var candidates = new List<(MapObject Object, Vector3 At, float Distance)>();
        if (body is var (party, bodyAt, bodyDistance))
            candidates.Add((party, bodyAt, bodyDistance));
        candidates.AddRange(listed.Where(o => !o.Tangible && map.IsActive(o.Index) && InReach(map, o, at, radius, farther))
            .Take(MaxCandidates - candidates.Count).Select(o => (o, o.Position, Vector3.Distance(o.Position, at))));
        if (candidates.Count <= 1)
            return candidates.Count == 0 ? null : candidates[0].Object;
        var farthest = candidates.Max(c => c.Distance);
        MapObject? best = null;
        var bestScore = 0f;
        var player = new Vector2(at.X, at.Z);
        foreach (var (o, position, distance) in candidates)
        {
            // The original keeps the way the player faces reversed, and the bearing from the object.
            var bearing = new Vector2(position.X, position.Z) - player;
            bearing = SafeNormalize.Of(bearing);
            var score = (farthest - distance) / farthest + (Vector2.Dot(bearing, heading) + 1) * 0.5f;
            if (bestScore <= score)
                (best, bestScore) = (o, score);
        }
        return best;
    }

    /// <summary>
    /// How near the middle of a player of <paramref name="playerRadius"/> must be to a map object to use it with A
    /// (<c>gVoxelProxFuncs</c>): a container's reach past the player's sphere, another's radius; null for a kind A doesn't use
    /// this way (npcs and encounters are the wanderers', <see cref="Trek.Wanderers.Reaches"/>).
    /// </summary>
    public static float? UseRange(MapObject o, float playerRadius) => o switch
    {
        ContainerObject c => c.Reach + playerRadius,
        TeleporterObject or TripwireObject or ScriptObject or SavePointObject => o.Radius,
        _ => null,
    };

    // gVoxelProxFuncs.
    private bool InReach(LoadedMap map, MapObject o, Vector3 at, float radius, float? farther)
    {
        if (UseRange(o, radius) is not { } reach || Vector3.Distance(o.Position, at) > (farther ?? reach))
            return false;
        return o switch
        {
            ContainerObject => map.Container(o.Index)!.Usable(Flags),
            SavePointObject => true,
            _ => Holds(o.Enabled),
        };
    }

    /// <summary>Uses an object, as A does (<c>gVoxelUseFuncs</c>).</summary>
    public void Use(LoadedMap map, MapObject o)
    {
        switch (o)
        {
            case ContainerObject container:
                Loot(map, container);
                break;
            case TeleporterObject teleporter:
                UseTeleporter(map, teleporter);
                break;
            case ScriptObject script:
                host.StartScript(map, script);
                break;
            case TripwireObject tripwire:
                Trip(map, tripwire);
                break;
            case PartyObject party:
                host.Talk(map, party);
                break;
        }
    }

    // Walking into objects and onto trigger triangles.

    /// <summary>
    /// What walking within a tangible object's radius does, each tick (<c>ProcessVoxelObjects</c>, <c>0x80083838</c>): of the
    /// objects the grid cell under the player lists (<c>0x800838a4</c>), as A's reach takes them, an active tangible
    /// teleporter whose <see cref="MapObject.Enabled"/> holds takes the player through, skipping its secret, trap and lock; a
    /// trigger goes off; a script object starts its script. A popup doesn't stop the world: triggers still go off under one, but a
    /// teleporter waits for it to close (<c>MapObjects.CanStart</c>, <c>0x80010d08</c>), and so does a script object.
    /// </summary>
    /// <remarks>
    /// The 11 script objects that trigger triangles name are listed in no cell, so walking near them never starts them, only
    /// treading on their triangles (<see cref="Tread"/>): the camp south of Gwernia castle (M08's object 1, radius 200)
    /// waits for the player to leave over one of its 11 triangles, after the journal's popup.
    /// </remarks>
    public void Touch(LoadedMap map, Vector3 at)
    {
        TouchCameras(map, at);
        var listed = map.Record.ListedAt(at).Select(i => map[i]).OfType<MapObject>();
        foreach (var o in listed)
        {
            if (!Reaches(Flags, map, at, o))
                continue;
            if (Popup is not null && o is not TripwireObject)
                continue;
            switch (o)
            {
                case TeleporterObject teleporter:
                    host.Teleport(map, teleporter);
                    return;
                case TripwireObject tripwire:
                    Trip(map, tripwire);
                    break;
                case ScriptObject script:
                    host.StartScript(map, script);
                    return;
            }
        }
    }

    /// <summary>
    /// Whether standing at <paramref name="at"/> (in the map's own space) touches a tangible object, as <see cref="Touch"/> weighs it: the
    /// grid cell there lists it (every object, in a map without a grid), it's active, he's within its radius, and its
    /// <see cref="MapObject.Enabled"/> holds. The playthrough bot's pilot asks it, to know a tripwire has gone off.
    /// </summary>
    public bool Touches(LoadedMap map, Vector3 at, MapObject o) => Touches(Flags, map, at, o);

    /// <summary>As the other, by a game's flags, with no trek being played.</summary>
    public static bool Touches(FlagNetwork flags, LoadedMap map, Vector3 at, MapObject o) =>
        map.Record.ListedAt(at).Contains(o.Index) && Reaches(flags, map, at, o);

    private static bool Reaches(FlagNetwork flags, LoadedMap map, Vector3 at, MapObject o) =>
        o.Tangible && map.IsActive(o.Index) && Vector3.Distance(o.Position, at) <= o.Radius && (o.Enabled is null || flags.Holds(o.Enabled));

    /// <summary>
    /// What touching a trigger triangle does (<c>check_trigger</c>, <c>0x8000a3ec</c>), if the object it names is active: a
    /// camera takes the camera for the next second (<see cref="StepCameras"/>); a teleporter takes the
    /// player through at once, whatever its gates; a script object starts its script if its <see cref="MapObject.Enabled"/>
    /// holds, however far it is: the gate's distance test is skipped (<c>0x8001141c</c> with 0, <c>0x8000a52c</c>).
    /// </summary>
    public void Tread(LoadedMap map, int index, Vector3 at)
    {
        if (map.IsActive(index) && map[index] is CameraObject camera)
        {
            TreadCamera(map, camera);
            return;
        }
        if (Popup is not null || !map.IsActive(index) || map[index] is not { } o)
            return;
        switch (o)
        {
            case TeleporterObject teleporter:
                host.Teleport(map, teleporter);
                break;
            case ScriptObject script when Holds(o.Enabled):
                host.StartScript(map, script);
                break;
        }
    }

    // Tripwires.

    /// <summary>
    /// A tripwire going off (<c>trigger_vobject_func</c>): it sets its flag, asks its actor for an
    /// animation, or changes its map's toggles' collision; then it writes its <see cref="MapObject.Used"/>.
    /// </summary>
    public void Trip(LoadedMap map, TripwireObject tripwire)
    {
        switch (tripwire.Does)
        {
            case SetFlagAction set:
                // Brought up to date at once, so a journal entry it adds is told on the next tick, as the camp south of
                // Gwernia castle's is as the player reaches it.
                Flags.TrySetAndProcess(set.Flag, true);
                break;
            case AnimateAction animate when map.Linked<SceneObject>(tripwire) is { } actor:
                host.Animate(map, actor, Requests.Number(animate.Request));
                break;
            case ChangeCollisionAction change:
                World?.ChangeToggles(map.Key, change.Toggle, change.KeepFlags, change.AddFlags);
                break;
        }
        Write(tripwire.Used);
    }

    // Teleporters.

    // teleporter_func: a secret door is found first, then its trap and its lock, and then the player goes through.
    private void UseTeleporter(LoadedMap map, TeleporterObject o)
    {
        var teleporter = map.Teleporter(o.Index)!;
        if (o.Found is { } secret && !Flags.IsSet(secret))
        {
            // secret_door_func: closing the message tries the door again.
            teleporter.SecretLevel = 0;
            Flags.TrySetAndProcess(secret, true);
            Show(TrekPopup.Message(text[MenuText.SecretDoor]), () => UseTeleporter(map, o));
        }
        else if (teleporter.TrapLevel != 0 && !(o.TrapDisarmed is { } trap && Flags.IsSet(trap)))
        {
            TrapMenu(map, o, teleporter.TrapLevel);
        }
        else if (teleporter.LockLevel != 0 && !(o.Unlocked is { } locked && Flags.IsSet(locked)))
        {
            PickLock(map, o, teleporter.LockLevel);
        }
        else
        {
            host.Teleport(map, o);
        }
    }

    // Containers.

    // loot_func.
    private void Loot(LoadedMap map, ContainerObject o)
    {
        var container = map.Container(o.Index)!;
        if (o.Opened is { } opened && Flags.IsSet(opened) || map.Remembered(game.Memory, o) || o.Exploded is { } exploded && Flags.IsSet(exploded))
        {
            map.SetActiveInPlay(o.Index, false);
            return;
        }
        if (container.Kind.Harvest is not null)
        {
            Harvest(map, o, container);
            return;
        }
        // 1.0 does this to a loose item before its trap and lock, which none of its has: a mod's left locked would be gone.
        if (!container.Kind.Stays && container is { TrapLevel: 0, LockLevel: 0 })
        {
            map.SetActiveInPlay(o.Index, false);
            Write(o.Used);
        }
        if (container.TrapLevel != 0)
            TrapMenu(map, o, container.TrapLevel);
        else if (container.LockLevel != 0)
            PickLock(map, o, container.LockLevel);
        else
            Open(map, o, container);
    }

    // get_loot_reagent: the source is used up, unless its gates still hold, when it's remembered for a while.
    private void Harvest(LoadedMap map, ContainerObject o, Container container)
    {
        var loot = container.Harvest(map.HarvestShare, Flags, game.Items);
        var scene = map.Linked<SceneObject>(o);
        var stays = MapObjectPresence.There(o, Flags.IsSet) && !map.Remembered(game.Memory, o);
        map.SetActiveInPlay(o.Index, stays);
        if (scene is not null)
        {
            map.SetActiveInPlay(scene.Index, stays);
            host.Changed(map, scene);
        }
        if (stays)
            game.Memory.Remember(new Memory(map.Record.ObjectId(o), MemoryKind.Opened), 0);
        if (container.Kind.Sound is { } harvested)
            host.Sound(new Audio.OneShot(harvested, ContainerSoundTicks));
        host.OpenLoot(loot, 0);
    }

    // loot_func's opening: its flags, its model or its own model hidden, its loot, and the gold or the loot window.
    private void Open(LoadedMap map, ContainerObject o, Container container)
    {
        var (loot, gold) = container.Open(Flags, game.Items, id => game.Plugins.Get<LootRecord>(id), game.Random.Loot);
        if (map.Linked<SceneObject>(o) is { } scene)
        {
            if (container.Kind.Stays)
                map.SetLook(scene.Index, ContainerLook.Opened);
            else
                map.SetActiveInPlay(scene.Index, false);
            host.Changed(map, scene);
        }
        // loot_func: by its kind.
        if (container.Kind.Sound is { } opens)
            host.Sound(new Audio.OneShot(opens, ContainerSoundTicks));
        map.SetActiveInPlay(o.Index, false);
        // Without an opened flag, it's remembered as emptied for a while.
        if (o.Opened is null && !(o.Exploded is { } exploded && Flags.IsSet(exploded)))
            game.Memory.Remember(new Memory(map.Record.ObjectId(o), MemoryKind.Opened), 0);
        Party.Gold += (uint)gold;
        if (loot.Stacks.Count == 0)
        {
            host.Sound(new Audio.OneShot(game.Sounds.GoldGained, Audio.OneShot.LongTicks));
            Show(TrekPopup.Message(text.Format(MenuText.PickedUpGold, gold)));
        }
        else
        {
            host.OpenLoot(loot, gold);
        }
    }

    // Traps.

    // How a trap hurts, a container's or a door's.
    private SprungTrap Sprung => game.Plugins.Singleton<ExplosionRecord>().Trap;

    // TrapMenu::InitMenu: how dangerous the trap is, then Disarm or Exit.
    private void TrapMenu(LoadedMap map, MapObject o, int level)
    {
        var danger = text[level < Sprung.ModerateFrom ? MenuText.TrapSlightly : level < Sprung.VeryFrom ? MenuText.TrapModerately : MenuText.TrapVery];
        Show(TrekPopup.Choice(MenuText.Fill(text[MenuText.TrapDanger], danger), 180, [text[MenuText.TrapDisarm], text[MenuText.TrapExit]]));
        Trap = (map.Record.ObjectId(o), level);
        _onChoose = choice =>
        {
            if (choice == 0)
                Disarm(map, o, level);
        };
    }

    // TrapMenu::AttemptDisarm, TrapDisarmed and TrapExploded.
    private void Disarm(LoadedMap map, MapObject o, int level)
    {
        IReadOnlyList<(Character Member, int Damage)>? hurt;
        var random = game.Random.World;
        if (o is ContainerObject container)
        {
            hurt = map.Container(o.Index)!.Disarm(Party, Flags, Sprung, random);
            if (hurt is not null)
            {
                // open_explosive_chest.
                if (map.Linked<SceneObject>(container) is { } scene)
                {
                    if (map.Container(o.Index)!.Kind.Stays)
                        map.SetLook(scene.Index, ContainerLook.Destroyed);
                    else
                        map.SetActiveInPlay(scene.Index, false);
                    host.Changed(map, scene);
                }
                map.SetActiveInPlay(o.Index, false);
                // Containers.Explode (0x8000ffe4): its fires and burst with their lights, then the sound.
                host.Explode(map.Origin + container.Position);
                // open_explosive_chest: one of four at random.
                if (game.Sounds is { Explosions.Count: > 0 } sounds)
                    host.Sound(new Audio.OneShot(sounds.Explosions[(int)Rng.RandomExtensions.Below(game.Random.Cosmetic, (uint)sounds.Explosions.Count)],
                        ExplosionTicks));
            }
        }
        else
        {
            var teleporter = map.Teleporter(o.Index)!;
            teleporter.TrapLevel = 0;
            hurt = Containers.Disarm(Party, level, random) ? null : Containers.TrapDamage(Party, level, Sprung, random);
        }

        if (hurt is null)
        {
            Show(TrekPopup.Message(text[MenuText.TrapDisarmed], 120), () => AfterTrap(map, o));
            return;
        }
        var lines = new List<string> { text[MenuText.TrapExploded] };
        lines.AddRange(hurt.Select(h => text.Format(MenuText.TrapDamage, h.Member.Name, h.Damage)));
        // A door's damage goes on through the door; a container's is the end of it.
        Show(TrekPopup.Damage(string.Join('\n', lines)), o is TeleporterObject ? () => AfterTrap(map, o) : null);
    }

    // TrapMenu::CloseMenu: a door's disarm flag is set, and the object is used again.
    private void AfterTrap(LoadedMap map, MapObject o)
    {
        if (o is TeleporterObject { Disarmed: { } disarmed })
            Flags.TrySet(disarmed, true);
        Use(map, o);
    }

    // Locks.

    // lockpicking_check: picked, it's unlocked, and closing the message uses it again; a door's picked flag is set then.
    private void PickLock(LoadedMap map, MapObject o, int level)
    {
        // Who the line names: the picker of the lock check's skill (1.0's Thief), as Containers.PickLock finds them.
        var thief = Party.Checks?.For(CheckUse.Lock) is var (skill, check) ? SkillCheckRules.Maker(Party, skill, check) : null;
        var result = o is ContainerObject ? map.Container(o.Index)!.PickLock(Party) : Containers.PickLock(Party, level);
        var message = result switch
        {
            LockResult.Picked => text.Format(MenuText.LockPicked, thief!.Name),
            LockResult.NoOne => text[MenuText.LockNoOne],
            LockResult.TooTired => text.Format(MenuText.LockTooTired, thief!.Name),
            LockResult.JustBeyond => text.Format(MenuText.LockBeyond, text[MenuText.LockALittle], thief!.Name),
            LockResult.Beyond => text.Format(MenuText.LockBeyond, text[MenuText.LockDefinitely], thief!.Name),
            _ => text.Format(MenuText.LockBeyond, text[MenuText.LockFar], thief!.Name),
        };
        if (result != LockResult.Picked)
        {
            Show(TrekPopup.Message(message));
            return;
        }
        if (map.Teleporter(o.Index) is { } teleporter)
            teleporter.LockLevel = 0;
        Show(TrekPopup.Message(message), () =>
        {
            if (o is TeleporterObject { Picked: { } picked })
                Flags.TrySet(picked, true);
            Use(map, o);
        });
    }
}
