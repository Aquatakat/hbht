using System.Globalization;
using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Editor;

/// <summary>
/// Whether a place on a map is any good: whether a body stays there, and whether the player can walk to it from where he'd come, by the game's own steps (<see cref="Footing"/>). It's worked out on another
/// thread, as it takes from a moment to some seconds, one place at a time, and only the last that's asked about is answered.
/// </summary>
public sealed class MapCheck
{
    // Where he'd come from is looked for no further off than this, and from no more places than this.
    private const float Near = 130;
    private const int Most = 3;

    private Footing? _footing;
    private PluginSet? _of;
    private CancellationTokenSource _asked = new();
    private Task _last = Task.CompletedTask;

    /// <summary>What's found.</summary>
    public sealed record Found(string Text, bool IsWrong);

    /// <summary>Stops looking, as what was asked about is to be somewhere else.</summary>
    public void Forget()
    {
        _asked.Cancel();
        _asked = new CancellationTokenSource();
    }

    /// <summary>Looks at the place of a thing, or returns null for one nobody has to come to, or once something else is asked.</summary>
    public async Task<Found?> AskAsync(PluginCatalog catalog, MapSetRecord set, RecordId id, MapObject o, Vector3 at)
    {
        Forget();
        if (o is not (PartyObject or ContainerObject or TeleporterObject or ReferencePointObject { Mark: null } or SavePointObject or ScriptObject { Tangible: false }))
            return null;
        var asked = _asked.Token;
        var before = _last;
        var look = LookAsync();
        _last = look;
        var found = await look;
        return asked.IsCancellationRequested ? null : found;

        async Task<Found?> LookAsync()
        {
            // Not for each of several nudges, and never two at once.
            await Task.Delay(300);
            await before;
            return asked.IsCancellationRequested ? null : await Task.Run(() => Look(catalog, set, id, o, at, asked));
        }
    }

    private Found? Look(PluginCatalog catalog, MapSetRecord set, RecordId id, MapObject o, Vector3 at, CancellationToken asked)
    {
        try
        {
            if (_footing is null || _of != catalog.Plugins || _footing.Set.Id != set.Id)
                (_footing, _of) = (new Footing(catalog.Plugins, set), catalog.Plugins);
            var ground = _footing;
            var stand = ground.Under(at, at.Y);
            if (stand.Feet is not { } feet)
                return new Found("There's no ground there for anyone to stand on.", true);
            var stays = stand.Holds || o is ContainerObject or TeleporterObject ? "" : stand.Rests is { } rests
                ? string.Create(CultureInfo.InvariantCulture, $"Nobody stays there: they slide or are pushed {Vector2.Distance(new(rests.X, rests.Z), new(feet.X, feet.Z)):0.#} away. ") : "Nobody stays there: they slide off or fall. ";
            var tried = new List<string>();
            foreach (var (name, from, _) in Ways(catalog, set, id, at).OrderBy(w => w.IsGuess ? 1 : 0).ThenBy(w => Far(w.At, at)).Take(Most))
            {
                if (asked.IsCancellationRequested)
                    return null;
                if (ground.Under(from, from.Y).Feet is not { } start)
                    continue;
                if (ground.Between(start, feet, asked) is { } walk)
                    return new Found(string.Create(CultureInfo.InvariantCulture, $"{stays}The player can walk here from {name}, {walk.Length:0} away."), stays.Length > 0);
                tried.Add(name);
            }
            return tried.Count > 0 ? new Found($"{stays}No way here on foot was found from {string.Join(" or ", tried)}.", true) : stays.Length > 0 ? new Found(stays, true) : null;
        }
        catch (Exception e) when (e is InvalidDataException or KeyNotFoundException or InvalidOperationException)
        {
            // No game can be started over the mod as it is, which the problems say.
            return null;
        }
    }

    private static float Far(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    /// <summary>Where the player comes from thereabouts: where a new game starts, where doors lead, and for a guess, beside those whom the game has standing there for him to meet.</summary>
    private static IEnumerable<(string Name, Vector3 At, bool IsGuess)> Ways(PluginCatalog catalog, MapSetRecord set, RecordId but, Vector3 at)
    {
        var plugins = catalog.Plugins;
        if (MapPlaces.Start(plugins) is { } start && start.Set.Id == set.Id && Far(start.At, at) < Near)
            yield return ("where a new game starts", start.At, false);
        var (row, column) = ((int)MathF.Floor(at.X / set.CellSize), (int)MathF.Floor(at.Z / set.CellSize));
        for (var cell = 0; cell < 9; cell++)
        {
            if (plugins.ChunkAt(set.Id, row - 1 + cell / 3, column - 1 + cell % 3) is not { } chunk)
                continue;
            foreach (var o in chunk.Objects)
            {
                var (id, place) = (chunk.ObjectId(o), set.Origin(chunk) + o.Position);
                if (id == but || Far(place, at) > Near)
                    continue;
                if (o is ReferencePointObject && catalog.ReferencesTo(id).Any(r => r.Path.EndsWith("].arrival", StringComparison.Ordinal)))
                    yield return ("where a door comes out", place, false);
                else if (o is PartyObject && ChunkRecord.NumberOf(id) is not null)
                    yield return ($"where {MapEdits.NameOf(catalog, id)} is", place, true);
            }
        }
    }
}

/// <summary>Places on the maps to go to.</summary>
public static class MapPlaces
{
    /// <summary>Where a new game starts, or null where the plugins don't say.</summary>
    public static (MapSetRecord Set, RecordId Chunk, Vector3 At)? Start(PluginSet plugins) =>
        plugins.TrySingleton<NewGameRecord>() is { } game && ChunkPlace.Of(plugins, game.Chunk) is { } place
            ? (place.Set, game.Chunk, place.Set.Origin(place.Chunk) + new Vector3(game.Position.X, game.Height, game.Position.Y)) : null;
}
