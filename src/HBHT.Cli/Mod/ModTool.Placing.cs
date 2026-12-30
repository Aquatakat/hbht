using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

// Placing on the map, by what the editor's map does it by (MapEdits).
internal sealed partial class ModTool
{
    private void Place(ModArgs args)
    {
        Opened();
        var what = args.Need("what to place: an entity, an item, a scene, or light, savePoint, referencePoint, wanderNode or opening");
        var (says, kind, fights, after) = (args.Get("says"), args.Get("in"), args.Has("fights"), args.Get("after"));
        if (after is not null && what != "wanderNode")
            throw new ModEditException("Only a wanderNode is placed --after another, for whoever goes on to it.");
        var at = OnGround(PlaceOf(args));
        var spot = SpotOf(at);
        RecordId made;
        if (RecordId.TryParse(what, out var id))
        {
            if (!Plugins.Contains(id) && Catalog.Find(id) is null)
                throw new ModEditException(Missing(id));
            made = id.Type switch
            {
                RecordTypes.Entity when fights => MapEdits.Enemy(Session, spot, id),
                RecordTypes.Entity => MapEdits.Person(Session, spot, id, says is not null ? Id(says) : SaysOf(id)),
                RecordTypes.Item or RecordTypes.Loot => MapEdits.Container(Session, spot, kind is null ? RecordId.Decimal(RecordTypes.ContainerKind, 0) : Id(kind), id),
                RecordTypes.ContainerKind => MapEdits.Container(Session, spot, id),
                RecordTypes.Scene or RecordTypes.Actor => MapEdits.Scenery(Session, spot, id),
                var type => MapEdits.Others.FirstOrDefault(o => o.Needs == type) is { Kind: { } other } ? MapEdits.Other(Session, spot, other, id)
                    : throw new ModEditException($"A map has no place for {FieldWords.A(FieldWords.TypeName(type))}."),
            };
        }
        else if (MapEdits.Others.FirstOrDefault(o => o.Kind == what) is { Kind: { } other, Needs: var needs })
        {
            made = after is not null ? MapEdits.GoOn(Session, spot, Id(after)) : needs is null ? MapEdits.Other(Session, spot, other) : throw new ModEditException($"A {other} is placed by the {FieldWords.TypeName(needs)} it needs: give that's ID.");
        }
        else
        {
            throw new ModEditException($"{what} isn't a record's ID, nor {string.Join(", ", MapEdits.Others.Where(o => o.Needs is null).Select(o => o.Kind))}.");
        }
        Did(made.ToString());
        foreach (var with in MapEdits.With(Plugins, made).Skip(1))
            Say($"With {with}.", matters: true);
        if (ChunkRecord.Find(Plugins, made) is SceneObject { Blocks: true })
            Say("It's solid. To let people walk through it, set its blocks to false.", matters: true);
    }

    /// <summary>Moves something on the map, with what goes with it.</summary>
    private void Put(ModArgs args)
    {
        Opened();
        var id = Id(args.Need("a map object's ID"));
        if (ChunkRecord.Find(Plugins, id) is not { } o)
            throw new ModEditException(Missing(id));
        var turn = args.Number("turn", 0) * MathF.PI / 180;
        if (turn != 0 && !MapEdits.With(Plugins, id).Any(i => MapEdits.Turns(ChunkRecord.Find(Plugins, i))))
            throw new ModEditException($"{MapEdits.Capital(MapEdits.NameOf(Catalog, id))} has no way to face.");
        var (from, set) = ChunkOf(ChunkRecord.ChunkOf(id));
        var was = set.Origin(from) + o.Position;
        var spot = args.Left > 0 ? OnGround(PlaceOf(args), MapEdits.With(Plugins, id).ToHashSet()) : new Spot(set, was, true, null);
        var all = MapEdits.With(Plugins, id);
        // The rest as far from it as they were.
        var moved = MapEdits.Move(Session, all.ToDictionary(i => i, i => new MapPlace(spot.At + (ChunkRecord.Find(Plugins, i)!.Position - o.Position), turn, spot.Set)), args.Left == 0 && spot.At == was ? "Turn" : "Move");
        Did();
        foreach (var (old, now) in moved.Now)
            Say($"{old} is {now} now, and what the mod has that names it follows.", matters: true);
        if (moved.Lost is { } lost)
            Say(lost, matters: true);
    }

    /// <summary>A place with the ground's height where none was given, and one given that isn't the ground's as it is.</summary>
    /// <param name="but">Map objects that aren't ground for it: itself, as it's moved.</param>
    private Spot OnGround(Spot spot, IReadOnlySet<RecordId>? but = null)
    {
        if (spot.HasHeight)
            return spot;
        var heights = new MapGround(Plugins, spot.Set).HeightsAt(spot.At, but);
        return heights.Count == 0 ? throw new ModEditException("There's no ground there.") : spot with { At = spot.At with { Y = heights.Max() }, HasHeight = true };
    }

    private MapSpot SpotOf(Spot spot) => MapEdits.ChunkAt(Plugins, spot.Set, spot.At) is { } chunk ? new MapSpot(chunk.Id, spot.At - spot.Set.Origin(chunk))
        : throw new ModEditException($"{spot.Set.Label} has no chunk there.");

    private RecordId SaysOf(RecordId who) => EntityTies.Of(Catalog, who) is { Conversations: [var first, ..] } ties && (ties.Own > 0 || ties.Conversations.Count == 1) ? first.Script
        : throw new ModEditException($"What does {RecordNames.Of(Catalog, who)} say? Give the conversation, --says sample:script/maren, or --fights for an enemy.");
}
