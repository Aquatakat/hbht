using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What a <see cref="MapReach"/> is of.</summary>
public enum MapReachKind
{
    /// <summary>How near the player has to be, for whatever it is to be used, set off, seen by or heard.</summary>
    Near,
    /// <summary>How far an encounter goes after the player.</summary>
    Hunts,
    /// <summary>How far someone goes from a wander node.</summary>
    Wanders,
}

/// <summary>How far something on a map reaches: a distance from where it is, which one of its fields has.</summary>
/// <param name="Of">The map object whose field it is.</param>
/// <param name="Field">The field.</param>
/// <param name="Value">What the field has.</param>
/// <param name="Least">The least it may be made by hand.</param>
/// <param name="Past">What's added to the field to come to how far it reaches: the distance from their goal at which a wanderer stops.</param>
public sealed record MapReach(RecordId Of, MapReachKind Kind, string Field, float Value, float Least = 0.1f, float Past = 0)
{
    /// <summary>How far it reaches, all told.</summary>
    public float Far => Value + Past;

    /// <summary>The same with its field so that it reaches so far, to the tenth, or to the whole number.</summary>
    public MapReach To(float far, bool isWhole = false) =>
        this with { Value = MathF.Max(Least, (float)(Math.Round(far, isWhole ? 0 : 1) - Math.Round(Past, 2))) };
}

// How far things reach, and where a new game starts.
public static partial class MapEdits
{
    /// <summary>
    /// How far a thing reaches, or null for one that doesn't: scenery, whose radius is how far off it's drawn, a node that people only turn to, and what nothing finds by where the player is
    /// (<see cref="MapObject.Unlisted"/>), whatever its radius says.
    /// </summary>
    public static MapReach? ReachOf(RecordId id, MapObject o) => o switch
    {
        { Unlisted: true } or SceneObject or ReferencePointObject or OpeningObject => null,
        PartyObject party => party.Hunts ? new MapReach(id, MapReachKind.Hunts, "radius", party.Radius) : null,
        WanderNodeObject node => (node.Flags & WanderFlags.Move) != 0 ? new MapReach(id, MapReachKind.Wanders, "scatter", node.Scatter, 0, node.WanderRadius) : null,
        ContainerObject container => new MapReach(id, MapReachKind.Near, "reach", container.Reach),
        _ => new MapReach(id, MapReachKind.Near, "radius", o.Radius),
    };

    /// <summary>How far something reaches, in words: "Goblin goes after the player as far as 12.5 from here".</summary>
    public static string Words(PluginCatalog catalog, MapReach reach)
    {
        var far = Math.Round(reach.Far, 2).ToString("0.##", CultureInfo.InvariantCulture);
        var name = Capital(NameOf(catalog, reach.Of));
        return reach.Kind switch
        {
            MapReachKind.Hunts => $"{name} goes after the player as far as {far} from here",
            MapReachKind.Wanders => $"Whoever comes to this node goes as far as {far} from it",
            _ => ChunkRecord.Find(catalog.Plugins, reach.Of) switch
            {
                LightObject => $"{name} lights whoever is within {far}",
                SoundObject => $"{name} is heard within {far}",
                ContainerObject => $"{name} can be opened from {far} away",
                _ => $"{name} reaches {far}",
            },
        };
    }

    /// <summary>Has something reach as far as is said, as one step.</summary>
    public static SessionChange SetReach(ModSession session, MapReach reach)
    {
        NeedsMod(session);
        var name = NameOf(session.Catalog, reach.Of);
        var what = reach.Kind switch { MapReachKind.Hunts => $"Change how far {name} hunts", MapReachKind.Wanders => $"Change how far they go from {name}", _ => $"Change how far {name} reaches" };
        return session.Edit(what, mod => mod.Change(ChunkRecord.ChunkOf(reach.Of), json =>
        {
            var path = PathOf(reach.Of);
            if (path.In(json) is not JsonObject o || ChunkRecord.Find(session.Plugins, reach.Of) is not { } now || ReachOf(reach.Of, now) is not { } was)
                throw new ModEditException($"There's no {reach.Of} any more.");
            // The cells that list one of the original's are those about how far it reached. Further off the game wouldn't look for it, and without them it goes by the distance alone.
            if (reach.Value > was.Value && o["cells"] is not null)
                FormEdits.Set(json, Chunk, path.Field("cells"), null);
            FormEdits.Set(json, Chunk, path.Field(reach.Field), Math.Round((double)reach.Value, 2));
        }));
    }

    // ---- The cells that list it ----------------------------------------------------------------------------------------------

    /// <summary>The field that has how far an object is found from by the cells that list it: a container's <c>reach</c>, and another's <c>radius</c>.</summary>
    private static string ReachField(JsonObject o) => o["type"]?.ToString() == "container" ? "reach" : "radius";

    /// <summary>
    /// The field by which an object is somewhere the game doesn't look for it, or null where it does: it's been moved, or reaches further, and still has the <c>cells</c> that listed it as it was
    /// (docs/formats/maps.md#the-grid-in-the-base-plugin). Cells of its own that the mod gives it are as it means them.
    /// </summary>
    /// <param name="beneath">The object without the mod.</param>
    internal static string? PastItsCells(JsonObject now, JsonObject? beneath)
    {
        if (beneath?["cells"] is not JsonArray cells || !FieldText.Same(now["cells"], cells))
            return null;
        if (now["position"] is JsonArray { Count: 3 } at && beneath["position"] is JsonArray { Count: 3 } was && Vector(at) - Vector(was) is var by && (Math.Abs(by.X) >= 0.005f || Math.Abs(by.Z) >= 0.005f))
            return "position";
        var field = ReachField(now);
        return Reach(now) > Reach(beneath) ? field : null;

        // One that's left out has the record's own.
        float Reach(JsonObject o) => o[field] is { } value ? (float)value : field == "reach" ? 2 : 0;
    }

    /// <summary>The map object that a field of a chunk is the place or the reach of, or null for any other field.</summary>
    private static FieldPath? PlacedBy(JsonObject? chunk, FieldPath path)
    {
        for (var at = path; at.Parent is { } holder; at = holder)
        {
            if (holder.Parent?.Text == Objects.Text)
                return holder.In(chunk) is JsonObject o && (at.Name == "position" || at.Name == ReachField(o)) ? holder : null;
        }
        return null;
    }

    /// <summary>Has the game look for an object wherever it's near once a field that says where that is has been set, as <see cref="Move"/> and <see cref="SetReach"/> do.</summary>
    internal static void FollowCells(ModProject mod, RecordId chunk, FieldPath path)
    {
        if (chunk.Type == RecordTypes.Chunk && PlacedBy(mod.GetJson(chunk), path) is { } its && PastItsCells((JsonObject)its.In(mod.GetJson(chunk))!, its.In(mod.GetJsonBeneath(chunk)) as JsonObject) is not null)
            mod.Change(chunk, json => FormEdits.Set(json, Chunk, its.Field("cells"), null));
    }

    /// <summary>Gives an object back the cells it has without the mod once a field that says where it's near has been set back, if it's near no more than those say.</summary>
    internal static void PutCellsBack(ModProject mod, RecordId chunk, FieldPath path)
    {
        if (chunk.Type != RecordTypes.Chunk || PlacedBy(mod.GetJson(chunk), path) is not { } its || its.In(mod.GetJson(chunk)) is not JsonObject now || now["cells"] is not null
            || its.In(mod.GetJsonBeneath(chunk)) is not JsonObject { } beneath || beneath["cells"] is not { } cells)
            return;
        var again = (JsonObject)now.DeepClone();
        again["cells"] = cells.DeepClone();
        if (PastItsCells(again, beneath) is null)
            mod.Change(chunk, json => FormEdits.Set(json, Chunk, its.Field("cells"), cells));
    }

    // ---- Where a new game starts ---------------------------------------------------------------------------------------------

    private static readonly FieldType NewGame = FieldType.Of(typeof(NewGameRecord));
    private static readonly string[] Starting = ["chunk", "position"];

    private static RecordId StartOf(ModSession session) => session.Plugins.TrySingleton<NewGameRecord>()?.Id ?? throw new ModEditException("No plugin says how a new game starts.");

    /// <summary>Has a new game start at a place, as one step. The game sets the player down there on the highest floor, so whoever calls it says no if that's another.</summary>
    public static SessionChange StartAt(ModSession session, MapSpot spot)
    {
        NeedsMod(session);
        return session.Edit($"Have a new game start in {RecordNames.Of(session.Catalog, spot.Chunk)}", mod => mod.Change(StartOf(session), json =>
        {
            FormEdits.Set(json, NewGame, FieldPath.Root.Field("chunk"), spot.Chunk.ToString());
            FormEdits.Set(json, NewGame, FieldPath.Root.Field("position"), new JsonArray(Math.Round((double)spot.At.X, 2) + 0.0, Math.Round((double)spot.At.Z, 2) + 0.0));
        }));
    }

    /// <summary>Whether the mod has a new game start somewhere else than it does without it.</summary>
    public static bool StartIsMoved(ModSession session) => session.Mod is not null && session.Plugins.TrySingleton<NewGameRecord>() is { } start
        && session.ChangeTo(start.Id) is { Kind: ChangeKind.Changed } change && change.Fields.Any(f => Starting.Any(s => PluginSet.IsIn(f.Path, s)));

    /// <summary>Has a new game start where it does without the mod, as one step.</summary>
    public static SessionChange PutStartBack(ModSession session)
    {
        NeedsMod(session);
        var id = StartOf(session);
        return session.Edit("Put back where a new game starts", mod =>
        {
            var beneath = mod.GetJsonBeneath(id);
            mod.Change(id, json =>
            {
                foreach (var field in Starting)
                    FormEdits.Set(json, NewGame, FieldPath.Root.Field(field), beneath?[field]);
            });
        });
    }
}
