using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What time, the title and what else the engine starts ask of their fields: a calendar the clock and the World tab can hold
/// (docs/systems/weather.md#the-calendar), a new game's date on it (docs/systems/saves.md), a camp that takes time
/// (docs/systems/camping.md), intro cards that can be drawn and fly-throughs over one map set (docs/systems/ui.md#the-title-screen), a help
/// script, thunder that's heard (docs/systems/weather.md#lightning-and-thunder), rain and snow the particles can hold
/// (docs/systems/weather.md#rain-and-snow), a trapped container's explosion whose fires and lights go out
/// (docs/systems/map-objects.md#containers), and a backdrop's page with a picture to draw
/// (docs/systems/ui.md#books-and-the-help-menu).
/// </summary>
internal static class WorldRules
{
    /// <summary>The clock's ticks in a day, which it keeps in 32 bits with the year.</summary>
    private const uint Hour = 60 * 60 * 60, Day = 24 * Hour;

    /// <summary>The most days a season has: the World tab's calendar is painted with 28 for each half.</summary>
    private const int MostSeasonDays = 56;

    /// <summary>The most days a year has, which the clock holds in 32 bits.</summary>
    private const int MostYearDays = (int)(uint.MaxValue / Day);

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        CalendarRecord calendar => Calendar(calendar, set),
        NewGameRecord start => NewGame(start, set),
        CampingRecord { Hours: < 0 } => [("hours", "A camp doesn't take less than no time.")],
        TitleRecord title => Title(title, set),
        GameRecord game => Named("help", game.Help, RecordTypes.Script, "a script", set),
        SoundsRecord sounds => Thunder(sounds, set),
        WeatherRecord weather => Weather(weather),
        ExplosionRecord explosion => Explosion(explosion),
        ScriptRecord script => script.Nodes.Where(n => n.Effect is ScriptOp.PartyCampHeal).SelectMany(n => CampHeal(n)).Concat(Backdrop(script, set)),
        BackdropRecord { Picture: var picture } when picture.Type != RecordTypes.Image => [("picture", $"{picture} isn't an image.")],
        _ => [],
    };

    private static IEnumerable<(string, string)> Calendar(CalendarRecord calendar, PluginSet set)
    {
        if (calendar.Speed is < 1 or > (int)Hour)
            yield return ("speed", $"The clock runs at least as fast as play, and no faster than an hour a tick: 1 to {Hour}.");
        if (calendar.DaysPerWeek < 1)
            yield return ("daysPerWeek", "A week has a day at least.");
        if (calendar.WeeksPerSeason < 1)
            yield return ("weeksPerSeason", "A season has a week at least.");
        var season = (long)calendar.DaysPerWeek * calendar.WeeksPerSeason;
        if (season > MostSeasonDays)
            yield return ("weeksPerSeason", $"A season of {season} days doesn't fit the World tab's calendar, which is painted with {MostSeasonDays}.");
        if (calendar.Seasons.Count == 0)
            yield return ("seasons", "A year has a season at least.");
        else if (season is > 0 and <= MostSeasonDays && season * calendar.Seasons.Count > MostYearDays)
            yield return ("seasons", $"The clock holds a year of {MostYearDays} days at most, and this one has {season * calendar.Seasons.Count}.");
        if (set.TrySingleton<WeatherRecord>()?.Seasons is { } chances && chances.Count != calendar.Seasons.Count)
            yield return ("seasons", $"The weather record has {chances.Count} seasons' chances of rain, and the year {calendar.Seasons.Count} seasons: each needs one.");

        var parts = calendar.PartsOfDay;
        int[] hours = [parts.Morning, parts.Midday, parts.Afternoon, parts.Evening, parts.Night];
        if (hours[0] < 0 || hours[^1] > 23 || hours.Zip(hours.Skip(1)).Any(h => h.First >= h.Second))
            yield return ("partsOfDay", "The parts of the day begin one after another, morning to night, at hours from 0 to 23.");

        var moon = calendar.Moon;
        if (moon.Turns.Count == 0)
            yield return ("moon.turns", "The moon has a phase: its cycle needs a turn at least.");
        for (var i = 0; i < moon.Turns.Count; i++)
        {
            var turn = moon.Turns[i];
            if (turn.Phase is < 0 or >= AspectRecord.MoonPhases)
                yield return ($"moon.turns[{i}].phase", $"The moon's phases are 0 new to {AspectRecord.MoonPhases - 1} full.");
            if (turn.Day < 0 || turn.Day >= moon.Days || turn.Hour is < 0 or > 23)
                yield return ($"moon.turns[{i}].day", $"A turn is at an hour from 0 to 23 of a day of the cycle, 0 to {moon.Days - 1}.");
            if (i > 0 && (turn.Day, turn.Hour).CompareTo((moon.Turns[i - 1].Day, moon.Turns[i - 1].Hour)) <= 0)
                yield return ($"moon.turns[{i}].day", "The moon's turns are in order, each after the last.");
        }
    }

    private static IEnumerable<(string, string)> NewGame(NewGameRecord start, PluginSet set)
    {
        if (start.FirstWeather is { } terrain)
        {
            foreach (var problem in Named("firstWeather", terrain, RecordTypes.Terrain, "a terrain", set))
                yield return problem;
        }
        if (!float.IsFinite(start.Wind.LengthSquared()))
            yield return ("wind", "The wind is three numbers, a tick's distance.");
        if (set.TrySingleton<CalendarRecord>() is not { } calendar)
            yield break;
        var date = start.Date;
        if (date.Season < 0 || date.Season >= calendar.Seasons.Count)
            yield return ("date.season", $"The year has seasons 0 to {calendar.Seasons.Count - 1}.");
        if (date.Week < 0 || date.Week >= calendar.WeeksPerSeason)
            yield return ("date.week", $"A season has weeks 0 to {calendar.WeeksPerSeason - 1}.");
        if (date.Day < 0 || date.Day >= calendar.DaysPerWeek)
            yield return ("date.day", $"A week has days 0 to {calendar.DaysPerWeek - 1}.");
        if (date.Hour is < 0 or > 23)
            yield return ("date.hour", "A day has hours 0 to 23.");
    }

    private static IEnumerable<(string, string)> Title(TitleRecord title, PluginSet set)
    {
        for (var i = 0; i < title.Cards.Count; i++)
        {
            var (card, at) = (title.Cards[i], $"cards[{i}]");
            if (card.Hold < 1)
                yield return ($"{at}.hold", "A card holds for a tick at least.");
            switch (card)
            {
                case ImageCard { Image: var image } when image.Type != RecordTypes.Image:
                    yield return ($"{at}.image", $"{image} isn't an image.");
                    break;
                case TextCard text:
                    foreach (var problem in Named($"{at}.strings", text.Strings, RecordTypes.Strings, "a string table", set))
                        yield return problem;
                    break;
                case SceneCard scene:
                    if (scene.Scene.Type != RecordTypes.Scene)
                        yield return ($"{at}.scene", $"{scene.Scene} isn't a scene.");
                    if (scene.Caption is { } caption && caption.Type != RecordTypes.Image)
                        yield return ($"{at}.caption", $"{caption} isn't an image.");
                    // Straight over the origin, looking down has no way up.
                    if (scene.Distance <= 0)
                        yield return ($"{at}.distance", "The camera goes round its scene from further out than 0.");
                    break;
            }
        }
        for (var i = 0; i < title.Flycams.Count; i++)
        {
            var flycam = title.Flycams[i];
            foreach (var problem in Named($"flycams[{i}].chunk", flycam.Chunk, RecordTypes.Chunk, "a chunk", set))
                yield return problem;
            // The origin may be a cell of the map set that has no chunk.
            if (set.TryGet<ChunkRecord>(flycam.Chunk)?.MapSet is { } over
                && (set.TryGet<ChunkRecord>(flycam.Origin)?.MapSet ?? ChunkRecord.PlaceOf(flycam.Origin)?.MapSet) != over)
                yield return ($"flycams[{i}].origin", $"The animation's coordinates are from a chunk of {over}, the map set it flies over.");
        }
    }

    private static IEnumerable<(string, string)> Thunder(SoundsRecord sounds, PluginSet set)
    {
        for (var i = 0; i < sounds.Thunder.Count; i++)
        {
            var (thunder, at) = (sounds.Thunder[i], $"thunder[{i}]");
            foreach (var problem in Named($"{at}.sound", thunder.Sound, RecordTypes.Sequence, "a sequence", set))
                yield return problem;
            if (thunder.Ticks < 1)
                yield return ($"{at}.ticks", "A sound that's let play no ticks isn't heard.");
        }
    }

    /// <summary>A backdrop's or the help menu's page is dressed by a backdrop record, which no other script's is.</summary>
    private static IEnumerable<(string, string)> Backdrop(ScriptRecord script, PluginSet set)
    {
        var shows = script.Mode is ScriptMode.Backdrop or ScriptMode.Help;
        if (script.Backdrop is { } backdrop)
            return shows
                ? Named("backdrop", backdrop, RecordTypes.Backdrop, "a backdrop", set)
                : [("backdrop", "Only a backdrop or the help menu shows its text on a backdrop's page.")];
        return shows ? [("backdrop", "A backdrop or the help menu shows its text on a backdrop's page: it names a backdrop record.")] : [];
    }

    private static IEnumerable<(string, string)> Weather(WeatherRecord weather)
    {
        if (weather.SkyChange < 0)
            yield return ("skyChange", "A change of sky takes no less than no time: 0 changes it at once.");
        if (weather.Area is { } area && (area.Nearest < 0 || area.Spread < area.Nearest))
            yield return ("area.spread", "Drops fall from the nearest, at least 0, to the spread from their centre.");
        foreach (var (look, at) in new[] { (weather.Rain, "rain"), (weather.Snow, "snow") })
        {
            if (look is { SplashLife: < 1 or > MostParticleTicks })
                yield return ($"{at}.splashLife", $"A particle lives 1 to {MostParticleTicks} ticks.");
        }
    }

    private static IEnumerable<(string, string)> Explosion(ExplosionRecord explosion)
    {
        // Each fire's light lasts as long as it burns, and a light of 0 ticks never goes out; every emitter's modifiers are particles.
        if (explosion.Fire is { Ticks: < 1 or > MostParticleTicks })
            yield return ("fire.ticks", $"A fire burns 1 to {MostParticleTicks} ticks.");
        if (explosion.Thrown is { Ticks: < 1 or > MostParticleTicks })
            yield return ("thrown.ticks", $"A fire burns 1 to {MostParticleTicks} ticks.");
        if (explosion.Thrown is { Count: < 0 })
            yield return ("thrown.count", "No fewer than no fires are thrown.");
        if (explosion.Flames is { Ticks: < 1 or > MostParticleTicks })
            yield return ("flames.ticks", $"A particle lives 1 to {MostParticleTicks} ticks.");
        if (explosion.Flames is { PerFrame: < 1 })
            yield return ("flames.perFrame", "A fire makes a flame a frame at least.");
        // The burst fades over its life less one.
        if (explosion.Burst is { Ticks: < 2 or > MostParticleTicks })
            yield return ("burst.ticks", $"The burst's particles live 2 to {MostParticleTicks} ticks: they fade over their life less one.");
        if (explosion.Burst is { Count: < 0 })
            yield return ("burst.count", "No fewer than no particles burst.");
        if (explosion.Burst is { LightTicks: < 1 })
            yield return ("burst.lightTicks", "The burst's light lasts a tick at least: a light of 0 never goes out.");
        foreach (var (light, at) in new[] { (explosion.Fire?.Light, "fire.light"), (explosion.Burst?.Light, "burst.light") })
        {
            if (light is { Radius: < 0 })
                yield return ($"{at}.radius", "A light's radius isn't below 0.");
            if (light is { Kind: not LightKind.Static, Speed: <= 0 })
                yield return ($"{at}.speed", "A light that changes changes at a speed above 0.");
        }
    }

    /// <summary>The longest a particle lives: its life is 16 bits, signed.</summary>
    private const int MostParticleTicks = short.MaxValue;

    private static IEnumerable<(string, string)> CampHeal(ScriptNode node)
    {
        var (heal, at) = ((ScriptOp.PartyCampHeal)node.Effect!, $"nodes[{node.Index}].effect");
        if (heal.Heal is not (>= 0 and <= 1))
            yield return ($"{at}.heal", "A camp heal restores a share of the most, 0 to 1.");
        if (heal.Hours < 0)
            yield return ($"{at}.hours", "A camp heal doesn't take less than no time.");
    }

    private static IEnumerable<(string, string)> Named(string at, RecordId named, string type, string what, PluginSet set)
    {
        if (named.Type != type)
            yield return (at, $"{named} isn't {what}.");
        else if (!set.Contains(named))
            yield return (at, $"There's no {named} in any plugin.");
    }
}
