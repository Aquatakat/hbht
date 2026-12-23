using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

// The map, for someone who can't see it.
internal sealed partial class ModTool
{
    // Alaron's run (docs/systems/movement.md).
    private const float RunsASecond = 3.6f;

    /// <summary>The flag that's never clear, which a gate that says nothing names.</summary>
    private static readonly RecordId AlwaysSet = RecordId.Decimal(RecordTypes.Flag, 1);

    private readonly Dictionary<RecordId, Footing> _footings = [];

    /// <summary>A place in a map set, as its coordinates and as its chunk's.</summary>
    /// <param name="HasHeight">Whether the height was given, rather than left to the ground.</param>
    private sealed record Spot(MapSetRecord Set, Vector3 At, bool HasHeight, RecordId? Object);

    private Footing Ground(MapSetRecord set) => _footings.TryGetValue(set.Id, out var footing) ? footing : _footings[set.Id] = new Footing(Plugins, set);

    /// <summary>Reads a place: a map object, or a chunk and a position in it, in one word or two.</summary>
    private Spot PlaceOf(ModArgs args) => PlaceOf(args.Need("a place, such as I08 17,77"), args);

    private Spot PlaceOf(string text, ModArgs args)
    {
        if (text.Contains(' ', StringComparison.Ordinal))
            return PlaceOf(text[..text.IndexOf(' ', StringComparison.Ordinal)], new ModArgs([text[(text.IndexOf(' ', StringComparison.Ordinal) + 1)..].Replace(" ", ",", StringComparison.Ordinal).Replace(",,", ",", StringComparison.Ordinal)]));
        if (RecordId.TryParse(text, out var id) && id.Type == RecordTypes.MapObject)
        {
            var of = Plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(id))?.Object(id) ?? throw new ModEditException(Missing(id));
            var (its, set) = ChunkOf(ChunkRecord.ChunkOf(id));
            return new Spot(set, set.Origin(its.Row, its.Column) + of.Position, true, id);
        }
        var (chunk, mapSet) = ChunkOf(id == default ? ShortChunk(text) : id);
        var typed = args.Need($"where in {chunk.Name}, such as 17,77");
        var numbers = typed.Trim('[', ']', '(', ')').Split([',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(n => float.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : throw new ModEditException($"{typed} isn't a place in a chunk: it's 17,77, or with a height, 17,-20.7,77.")).ToList();
        if (numbers.Count is not (2 or 3))
            throw new ModEditException($"{typed} isn't a place in a chunk: it's 17,77, or with a height, 17,-20.7,77.");
        return new Spot(mapSet, mapSet.Origin(chunk.Row, chunk.Column) + new Vector3(numbers[0], numbers.Count == 3 ? numbers[1] : 0, numbers[^1]), numbers.Count == 3, null);
    }

    private static bool IsNumbers(string text) => text.Contains(',', StringComparison.Ordinal)
        && text.Trim('[', ']', '(', ')').Split(',').All(n => float.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out _));

    /// <summary>A chunk by less than its ID: the Overworld's by its name, another map set's by its number too.</summary>
    private static RecordId ShortChunk(string text) => RecordId.TryParse($"{RecordId.BaseNamespace}:{RecordTypes.Chunk}/{(text.Contains('/', StringComparison.Ordinal) ? text : "0/" + text)}", out var id) ? id
        : throw new ModEditException($"{text} isn't a chunk, such as I08, 8/C05 or aidyn:chunk/8/C05.");

    private (ChunkRecord Chunk, MapSetRecord Set) ChunkOf(RecordId id) => ChunkPlace.Of(Plugins, id) is { } place ? (place.Chunk, place.Set)
        : throw new ModEditException(id.Type != RecordTypes.Chunk ? $"{id} isn't a chunk or a map object, which places go by." : $"There's no chunk {id}. mod find --type chunk lists them.");

    private static string Place(Vector3 at) => string.Create(CultureInfo.InvariantCulture, $"[{MathF.Round(at.X, 2)}, {MathF.Round(at.Y, 2)}, {MathF.Round(at.Z, 2)}]");

    private static JsonArray Numbers(Vector3 at) => [MathF.Round(at.X, 2), MathF.Round(at.Y, 2), MathF.Round(at.Z, 2)];

    private string Where(Footing ground, Vector3 at) => ground.ChunkAt(at) is var (chunk, local) ? $"{chunk.Id} {Place(local)}" : $"nowhere: {ground.Set.Label} has no chunk there";

    // ---- What's around ---------------------------------------------------------------------------------------------------

    private void Near(ModArgs args)
    {
        var spot = PlaceOf(args);
        var (within, most, types) = (args.Number("within", 25), args.Number("most", 40), args.Many("type"));
        var kinds = FieldType.Of(typeof(MapObject)).Kinds.Select(k => k.Discriminator).ToList();
        foreach (var type in types.Where(t => !kinds.Contains(t)))
            throw new ModEditException($"There's no kind of map object called {type}.{TypedPath.Likely(type, kinds)}");
        var set = spot.Set;
        if (ChunkPlaceOf(set, spot.At) is not { } here)
            throw new ModEditException($"{set.Label} has no chunk there.");
        // The marks that cut-scenes put their cameras and actors at: hundreds, and nothing anyone sees.
        const string Marks = "referencePoint";
        var marks = 0;
        var found = new List<(float Far, Vector3 From, ChunkRecord Chunk, MapObject Object, JsonNode Json)>();
        foreach (var chunk in Plugins.ChunksIn(set.Id).Where(c => Math.Abs(c.Row - here.Row) <= 1 + within / set.CellSize && Math.Abs(c.Column - here.Column) <= 1 + within / set.CellSize))
        {
            var json = (Plugins.GetJson(chunk.Id)?["objects"] as JsonArray ?? []).ToDictionary(o => Key(o), o => o!);
            foreach (var o in chunk.Objects)
            {
                var id = chunk.ObjectId(o);
                var from = set.Origin(chunk.Row, chunk.Column) + o.Position - spot.At;
                var far = new Vector2(from.X, from.Z).Length();
                if (far > within || id == spot.Object || json.GetValueOrDefault(ChunkRecord.KeyOf(id)) is not { } its)
                    continue;
                var kind = its["type"]?.ToString();
                if (kind == Marks && types.Count == 0)
                    marks++;
                else if (types.Count == 0 || types.Contains(kind))
                    found.Add((far, from, chunk, o, its));
            }
        }
        if (!_json)
            _out.WriteLine($"{(spot.Object is { } of ? $"{NameOf(of)}, at " : "")}{here.Id} {(spot.At - set.Origin(here.Row, here.Column) is var local && spot.HasHeight ? Place(local) : string.Create(CultureInfo.InvariantCulture, $"{local.X:0.##},{local.Z:0.##}"))}. Within {within}, with how far across and along each is:");
        foreach (var (far, from, chunk, o, its) in found.OrderBy(f => f.Far).Take(most))
        {
            var id = chunk.ObjectId(o);
            var words = Words.Of(its, FieldType.Of(typeof(MapObject)));
            if (_json)
                Json([new JsonObject { ["id"] = id.ToString(), ["what"] = words, ["distance"] = MathF.Round(far, 2), ["position"] = Numbers(o.Position) }]);
            else
                _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {far,5:0.0}  ({from.X:+0.0;-0.0;0}, {from.Z:+0.0;-0.0;0})  {id,-32}  {words}  {Place(o.Position)}{(o.Visible is { } gate && (gate.Flag, gate.Inverted) != (AlwaysSet, false) ? $", {Words.Of(its["visible"], FieldType.Of(typeof(FlagGate)))}" : "")}"));
        }
        More(found.Count, Math.Min(most, found.Count), "name a --type, or a smaller --within");
        if (found.Count == 0 && !_json)
            _out.WriteLine("  nothing");
        if (marks > 0 && !_json)
            _out.WriteLine($"And {marks} reference points, which cut-scenes go by: --type {Marks} has them.");

        static string Key(JsonNode? o) => RecordSchema.Find(typeof(ChunkRecord), "objects")!.Keyed!.KeyOf(o) ?? "";
    }

    private ChunkRecord? ChunkPlaceOf(MapSetRecord set, Vector3 at) => Plugins.ChunksIn(set.Id).FirstOrDefault(c => at - set.Origin(c.Row, c.Column) is var local && local.X >= 0 && local.Z >= 0 && local.X < set.CellSize && local.Z < set.CellSize);

    // ---- The ground ------------------------------------------------------------------------------------------------------

    private void Ground(ModArgs args)
    {
        var spot = PlaceOf(args);
        var ground = Ground(spot.Set);
        if (ground.ChunkAt(spot.At) is null)
            throw new ModEditException($"{spot.Set.Label} has no chunk there.");
        var stand = ground.Under(spot.At, spot.HasHeight ? spot.At.Y : null);
        var at = stand.Floors.Count == 0 ? (Vector3?)null : spot.At with { Y = (stand.Feet is { } f ? stand.Floors.MinBy(l => MathF.Abs(l.Height - f.Y)) : stand.Floors[0])!.Height };
        if (_json)
        {
            var place = at is { } there ? ground.ChunkAt(there) : null;
            Json([new JsonObject
            {
                ["chunk"] = place?.Chunk.Id.ToString(), ["position"] = place is { } p ? Numbers(p.Local) : null, ["stands"] = stand.Holds,
                ["floors"] = new JsonArray([.. stand.Floors.Select(l => (JsonNode)MathF.Round(l.Height, 2))]),
            }]);
            return;
        }
        if (at is not { } floor)
        {
            _out.WriteLine($"{Where(ground, spot.At)} has no ground under it.");
            return;
        }
        _out.WriteLine($"{Where(ground, floor)} is on the ground{(stand.Floors.MinBy(l => MathF.Abs(l.Height - floor.Y)) is { Slope: > 2 } slope ? string.Create(CultureInfo.InvariantCulture, $", which slopes {slope.Slope:0}°") : "")}.");
        _out.WriteLine(stand.Feet is null ? "Nobody can be set down there: a body is too wide for it."
            : stand.Holds ? "Someone can stand there."
            : stand.Rests is { } rests ? $"Nobody stays there: someone put there ends up at {Where(ground, rests)}."
            : "Nobody stays there: someone put there slides off or falls.");
        if (stand.Floors.Count > 1)
            _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"There are floors at {string.Join(", ", stand.Floors.Select(l => l.Height.ToString("0.##", CultureInfo.InvariantCulture)))}: give a height for another than this."));
    }

    /// <summary>Where a way turns: what's left of it when each stretch that keeps within a distance of a straight line is one.</summary>
    private static List<Vector3> Corners(IReadOnlyList<Vector3> way, float within)
    {
        var (from, to) = (way[0], way[^1]);
        var along = new Vector2(to.X - from.X, to.Z - from.Z);
        var length = along.Length();
        var (most, at) = (within, -1);
        for (var i = 1; i < way.Count - 1; i++)
        {
            var off = new Vector2(way[i].X - from.X, way[i].Z - from.Z);
            var part = length == 0 ? 0 : Math.Clamp(Vector2.Dot(off, along) / (length * length), 0, 1);
            if (Vector2.Distance(off, along * part) is var far && far > most)
                (most, at) = (far, i);
        }
        return at < 0 ? [] : [.. Corners([.. way.Take(at + 1)], within), way[at], .. Corners([.. way.Skip(at)], within)];
    }

    private void WalkWay(ModArgs args)
    {
        var text = args.Need("a place, such as I08 17,77");
        var from = PlaceOf(text, args);
        // A second place that's numbers alone is in the first's chunk.
        var second = args.Need("where to, such as I08 27,87, or 27,87 in the same chunk");
        var chunk = from.Object is { } of ? ChunkRecord.ChunkOf(of).ToString() : text.Split(' ')[0];
        var to = PlaceOf(IsNumbers(second) ? $"{chunk} {second}" : second, args);
        if (from.Set.Id != to.Set.Id)
            throw new ModEditException($"{from.Set.Label} and {to.Set.Label} are two map sets, with a door or a road between them: near --type teleporter finds one.");
        var ground = Ground(from.Set);
        var (a, b) = (Feet(from), Feet(to));
        var straight = Vector3.Distance(a, b);
        var walk = ground.Between(a, b);
        if (_json)
        {
            Json([new JsonObject { ["walks"] = walk is not null, ["length"] = walk is null ? null : MathF.Round(walk.Length), ["straight"] = MathF.Round(straight) }]);
            return;
        }
        if (walk is null)
        {
            _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"No way was found on foot, {straight:0} as the crow flies. It looked up to 60 to either side of the straight line."));
            return;
        }
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"It's {walk.Length:0} on foot, {straight:0} as the crow flies. He runs it in about {walk.Length / RunsASecond:0} seconds."));
        var (by, last) = (new List<string>(), walk.Way[0]);
        foreach (var at in walk.Way.Where(w => Vector3.Distance(w, walk.Way[^1]) > 20))
        {
            if (Vector3.Distance(at, last) >= 40)
            {
                by.Add(Where(ground, at));
                last = at;
            }
        }
        if (by.Count > 0)
            _out.WriteLine($"By way of {string.Join(", ", by.Take(12))}.");
        if (args.Has("corners"))
        {
            var corners = Corners(walk.Way, 0.5f);
            _out.WriteLine(corners.Count == 0 ? "It's straight all the way." : $"It turns at {string.Join(", ", corners.Select(c => Where(ground, c)))}.");
        }

        Vector3 Feet(Spot spot) => ground.Under(spot.At, spot.HasHeight ? spot.At.Y : null).Feet ?? throw new ModEditException($"{Where(ground, spot.At)} has no ground to stand on.");
    }
}
