using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Putting things on the map, from its menus or by a record dropped on it.
public partial class MapSetView
{
    /// <summary>Something that's to be put where the next click is.</summary>
    private sealed record Placing(string Name, Action<Spot> Put);

    /// <summary>A place on the ground that was pointed at.</summary>
    /// <param name="At">In the map set.</param>
    private sealed record Spot(ChunkRecord Chunk, System.Numerics.Vector3 At, MapSpot In);

    private readonly MenuButton _add = new()
    {
        Text = "Add…", Flat = false, TooltipText = "Puts something on the map: pick what, then click where. A right-click on the map has the same, and an entity, an item or a scene can be dragged onto it.",
    };
    private readonly DropPlace _drops = new() { MouseFilter = MouseFilterEnum.Ignore };
    private Placing? _placing;

    private enum Item
    {
        Person, Enemy, Scenery, Door, OtherFirst = 10, ContainerFirst = 40,
        // What's done to what's there, from here on.
        Another = 100, Copy, Cut, Paste, TakeOut, Take, PutBack, SetDown, Frame, Pick, Play, GoOn, Start, StartBack,
    }

    private void MakeAdding(Container bar)
    {
        bar.AddChild(_add);
        var menu = _add.GetPopup();
        _add.AboutToPopup += () =>
        {
            menu.Clear(true);
            FillAdding(menu);
        };
        menu.IdPressed += id => Add((Item)id, null);
        // Over the view while something's dragged: a viewport's container hands a drop on to what's in the viewport, which is no control.
        _container.AddChild(_drops);
        _drops.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _drops.Takes = (at, id) =>
        {
            if (TakesRecord(id) is not null)
                return false;
            SetStatus(hover: Cast(at, isSeen: true) is { } hit ? $"Let go to put {RecordNames.Of(_catalog!, id)} here, in {hit.Chunk.Name}." : "There's no ground there.");
            return true;
        };
        _drops.Dropped += DropAt;
    }

    // ---- Where -----------------------------------------------------------------------------------------------------------

    /// <summary>The place on the ground that's seen at a point on the view, or null where there's none, or no chunk, which is said.</summary>
    private Spot? SpotAt(Vector2 point)
    {
        if (_set is not { } set || Cast(point, isSeen: true) is not { } seen)
        {
            Said?.Invoke("There's no ground there to put anything on.");
            return null;
        }
        // What's in front is what's meant, and if that's a wall, the ground at its foot.
        var (eye, way, hit) = (_camera.ProjectRayOrigin(point).ToNumerics(), _camera.ProjectRayNormal(point).ToNumerics(), seen.Point.ToNumerics());
        Ground.AddAbout(hit);
        var at = Ground.Pointed(hit, eye, way) ?? hit with { Y = Ground.FloorUnder(hit) ?? hit.Y };
        if (MapEdits.ChunkAt(_catalog!.Plugins, set, at) is { } chunk)
            return new Spot(chunk, at, new MapSpot(chunk.Id, at - set.Origin(chunk)));
        Said?.Invoke("No chunk is there, so nothing can be.");
        return null;
    }

    /// <summary>Puts something where it's clicked next, or at a place that's pointed at already.</summary>
    private void Place(Placing placing, Spot? spot)
    {
        if (spot is { } there)
        {
            placing.Put(there);
            return;
        }
        _placing = placing;
        _container.MouseDefaultCursorShape = CursorShape.Cross;
        _container.GrabFocus();
        Said?.Invoke($"Click on the ground where {placing.Name} goes. Escape leaves it.");
    }

    private void PlaceAt(Vector2 point)
    {
        if (_placing is not { } placing || SpotAt(point) is not { } spot)
            return;
        StopPlacing();
        placing.Put(spot);
    }

    private void StopPlacing()
    {
        _placing = null;
        _container.MouseDefaultCursorShape = CursorShape.Arrow;
        Said?.Invoke("");
    }

    // ---- What ------------------------------------------------------------------------------------------------------------

    private List<ContainerKindRecord> ContainerKinds => [.. _catalog!.Plugins.All<ContainerKindRecord>(RecordTypes.ContainerKind)];

    private void FillAdding(PopupMenu menu)
    {
        menu.AddItem("Someone to talk to…", (int)Item.Person);
        menu.AddItem("Someone to fight…", (int)Item.Enemy);
        var containers = new PopupMenu();
        foreach (var (i, kind) in ContainerKinds.Index())
            containers.AddItem(kind.Name, (int)Item.ContainerFirst + i);
        containers.IdPressed += id => menu.EmitSignal(PopupMenu.SignalName.IdPressed, id);
        menu.AddSubmenuNodeItem("Container", containers);
        menu.AddItem("Scenery…", (int)Item.Scenery);
        menu.AddItem("Door and where it leads", (int)Item.Door);
        foreach (var (i, other) in MapEdits.Others.Index())
            menu.AddItem(other.Needs is null ? other.Name : $"{other.Name}…", (int)Item.OtherFirst + i);
    }

    private bool NeedsMod()
    {
        if (Session?.Mod is not null)
            return false;
        Said?.Invoke("Open a mod, or make one, to put anything on the map.");
        return true;
    }

    /// <summary>Puts in what was picked from a menu, once what it can't do without is picked too.</summary>
    private void Add(Item item, Spot? spot)
    {
        if (NeedsMod())
            return;
        switch (item)
        {
            case Item.Person or Item.Enemy:
                AskRecord([RecordTypes.Entity], pick => PutSomeone(pick, spot, fights: item == Item.Enemy));
                break;
            case Item.Scenery:
                AskRecord([RecordTypes.Scene, RecordTypes.Actor], pick => PutRecord(pick.Id, spot));
                break;
            case Item.Door:
                Place(new Placing("the door", PutDoor), spot);
                break;
            case >= Item.ContainerFirst and < Item.Another:
                PutContainer(ContainerKinds[item - Item.ContainerFirst], null, spot);
                break;
            case >= Item.OtherFirst and < Item.ContainerFirst:
                var (kind, name, needs) = MapEdits.Others[item - Item.OtherFirst];
                if (needs is null)
                    PutOther(kind, name, null, spot);
                else
                    AskRecord([needs], pick => PutOther(kind, name, pick, spot));
                break;
        }
    }

    private void PutDoor(Spot at)
    {
        // Where it leads to is a little way toward whoever looks, on the ground there.
        var way = (_camera.GlobalBasis.Z with { Y = 0 }).Normalized().ToNumerics();
        var beside = at.At + way * 2.5f;
        beside.Y = Ground.Follow(at.At, beside.X, beside.Z).Height;
        Made(() => MapEdits.Door(Session!, at.In, beside - _set!.Origin(at.Chunk), way).Arrival,
            "Drag where it leads to its place, or cut it (Ctrl+X) and paste it in another map: the door goes on leading there.");
    }

    private void PutOther(string kind, string name, LinkPick? needs, Spot? spot) =>
        Place(new Placing($"the {FieldWords.Label(name).ToLowerInvariant()}", at => Made(() => MapEdits.Other(Session!, at.In, kind, needs))), spot);

    /// <summary>Asks where whoever is picked goes next, or whoever comes to the node that is: a click puts a node there, and picks it for the one after.</summary>
    private void PutNext()
    {
        if (NeedsMod() || _selected is not { } from)
            return;
        Place(new Placing("where they go next", at => Made(() => MapEdits.GoOn(Session!, at.In, from.Id), "They go there, and then on to where they went before. Its errand, in the form, is what they do there.")), null);
    }

    private void PutContainer(ContainerKindRecord kind, RecordId? holds, Spot? spot) =>
        Place(new Placing($"the {kind.Name.ToLowerInvariant()}", at => Made(() => MapEdits.Container(Session!, at.In, kind.Id, holds))), spot);

    /// <summary>Puts someone on the map: to fight, or to talk to, once there's what they say.</summary>
    private void PutSomeone(LinkPick who, Spot? spot, bool fights)
    {
        if (who.Name is { } title && !Try(() => Session!.Create(who.Id, who.From, title)))
            return;
        var name = RecordNames.Of(_catalog!, who.Id);
        Place(new Placing(name, at =>
        {
            if (fights)
                Made(() => MapEdits.Enemy(Session!, at.In, who.Id));
            else if (SaysOf(who.Id) is { } script)
                Made(() => MapEdits.Person(Session!, at.In, who.Id, script));
            else
                AskRecord([RecordTypes.Script], pick => Made(() => MapEdits.Person(Session!, at.In, who.Id, pick)), name, $"What does {name} say? Find a conversation, or name a new one");
        }), spot);
    }

    /// <summary>What someone says already: as an npc elsewhere, or in the one conversation of the mod's that they speak in. Null where that's not to be told.</summary>
    private RecordId? SaysOf(RecordId who)
    {
        var ties = EntityTies.Of(Session!.Catalog, who);
        return ties.Own > 0 ? ties.Conversations[0].Script : ties.Conversations.Select(c => c.Script).Where(s => s.Namespace == Mod).ToList() is [var only] ? only : null;
    }

    /// <summary>Why a record can't be put on a map, in words, or null where it can.</summary>
    public string? TakesRecord(RecordId id) => _set is null || _catalog is null ? "There's no map here."
        : Session?.Mod is null ? "Open a mod, or make one, to put anything on the map."
        : id.Type is RecordTypes.Entity or RecordTypes.Item or RecordTypes.Loot or RecordTypes.ContainerKind or RecordTypes.Scene or RecordTypes.Actor or RecordTypes.Sequence or RecordTypes.Flag or RecordTypes.Script ? null
        : $"A map has no place for {FieldWords.A(FieldWords.TypeName(id.Type))}.";

    /// <summary>Puts a record on the map as what it'd be there, where it's clicked next.</summary>
    public void Put(RecordId id)
    {
        if (TakesRecord(id) is { } why)
            Said?.Invoke(why);
        else
            PutRecord(id, null);
    }

    /// <summary>Puts a record that's let go of over the view where that is.</summary>
    /// <param name="point">In the view's own coordinates.</param>
    public void DropAt(Vector2 point, RecordId id)
    {
        SetStatus(hover: "");
        if (TakesRecord(id) is { } why)
            Said?.Invoke(why);
        else if (SpotAt(point) is { } spot)
            PutRecord(id, spot);
    }

    /// <summary>The map as it's seen, in its window, for a tab that's dragged over it.</summary>
    public Rect2 Seen => _container.GetGlobalRect();

    private void PutRecord(RecordId id, Spot? spot)
    {
        switch (id.Type)
        {
            case RecordTypes.Entity when _catalog!.Plugins.TryGet<EntityRecord>(id)?.Sheet is null || SaysOf(id) is not null:
                PutSomeone(id, spot, fights: false);
                break;
            case RecordTypes.Entity:
                Choose([("Someone to talk to", () => PutSomeone(id, spot, fights: false)), ("Someone to fight", () => PutSomeone(id, spot, fights: true))]);
                break;
            case RecordTypes.Item or RecordTypes.Loot:
                // A source gives a reagent of its own, whatever's put in it.
                Choose([.. ContainerKinds.Where(k => k.Harvest is null && (k.Stays || id.Type == RecordTypes.Item))
                    .Select(k => (k.Stays ? $"In a {k.Name.ToLowerInvariant()}" : "Lying there to be taken", (Action)(() => PutContainer(k, id, spot))))]);
                break;
            case RecordTypes.ContainerKind:
                PutContainer(_catalog!.Plugins.Get<ContainerKindRecord>(id), null, spot);
                break;
            case RecordTypes.Scene or RecordTypes.Actor:
                Place(new Placing(RecordNames.Of(_catalog!, id), at => Made(() => MapEdits.Scenery(Session!, at.In, id))), spot);
                break;
            default:
                var (kind, name, _) = MapEdits.Others.First(o => o.Needs == id.Type);
                PutOther(kind, name, id, spot);
                break;
        }
    }

    /// <summary>Makes something, picks it, and says so.</summary>
    private void Made(Func<RecordId> make, string? then = null)
    {
        RecordId made = default;
        if (!Try(() => made = make()))
            return;
        Pick(made);
        _container.GrabFocus();
        Said?.Invoke($"{Session!.Mod?.Undoable}: done. {then ?? "Drag it to move it."}");
    }

    /// <summary>Asks for a record something can't do without, there already or to be made.</summary>
    private void AskRecord(IReadOnlyList<string> types, Action<LinkPick> picked, string typed = "", string? hint = null)
    {
        if (Session is not { Mod: { } mod } session)
            return;
        var search = new LinkSearch(session.Catalog, types);
        var isModels = types.Contains(RecordTypes.Scene);
        var makes = isModels ? null : types.FirstOrDefault(t => RecordTypes.TryInfo(t) is { Class: not null, Singleton: false });
        Ask(new PickOffer(hint ?? $"Find {FieldWords.Either(types)} by name, text or ID", text =>
        {
            var found = search.Find(text, PickList.Most(text), out var count);
            return ([.. found.Select(c => new PickItem(c.Id.ToString(), c.Name, c.Detail, isModels ? c.Id : RecordNames.PictureOf(session.Catalog, c.Id)) { Use = c.Use })], count);
        }, id => picked(RecordId.Parse(id)))
        {
            IsPictures = isModels && types.All(AssetUses.IsFor),
            Make = makes is null ? null : RecordPicks.MakeOf(session, mod.Id, makes, _set!.Id, picked, why => Said?.Invoke(why)),
        }, _add, typed, isModels);
    }

    /// <summary>A few things to choose from, at the mouse.</summary>
    private void Choose(IReadOnlyList<(string Text, Action Do)> choices) => Callable.From(() =>
    {
        var menu = new PopupMenu();
        foreach (var (text, _) in choices)
            menu.AddItem(text);
        menu.IdPressed += i => Callable.From(choices[(int)i].Do).CallDeferred();
        Show(menu);
    }).CallDeferred();

    private void Show(PopupMenu menu)
    {
        menu.PopupHide += menu.QueueFree;
        AddChild(menu);
        menu.Popup(new Rect2I(DisplayServer.MouseGetPosition(), Vector2I.Zero));
    }
}

/// <summary>A place that takes records dragged to it.</summary>
public sealed partial class DropPlace : Control
{
    public Func<Vector2, RecordId, bool> Takes { get; set; } = (_, _) => false;

    public event Action<Vector2, RecordId>? Dropped;

    public override bool _CanDropData(Vector2 atPosition, Variant data) => RecordButton.RecordOf(data) is { } id && Takes(atPosition, id);

    public override void _DropData(Vector2 atPosition, Variant data)
    {
        if (RecordButton.RecordOf(data) is { } id)
            Dropped?.Invoke(atPosition, id);
    }
}
