using System.Numerics;
using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Calendar;
using HBHT.Core.Characters;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The calendar, a new game's time and weather, rests, the intro cards, the help menu and the thunder (docs/systems/weather.md#the-calendar,
/// camping.md, ui.md#the-title-screen), as the importer writes them, against the port's code for them before they came out of it, which
/// this keeps a copy of.
/// </summary>
public sealed class TimeRuleParityTests(Na10Import fixture)
{
    private const uint Hour = 60 * 60 * 60, Day = 24 * Hour, Week = 7 * Day, Season = 56 * Day, Year = 6 * Season;

    private PluginSet Set => fixture.Data.Set;

    /// <summary><c>CalendarDate.PartOfDay</c> as it was.</summary>
    private static PartOfDay OldPartOfDay(int hour) => hour switch
    {
        < 6 => PartOfDay.Night,
        < 9 => PartOfDay.Morning,
        < 12 => PartOfDay.Midday,
        < 18 => PartOfDay.Afternoon,
        < 21 => PartOfDay.Evening,
        _ => PartOfDay.Night,
    };

    /// <summary><c>GameClock.MoonPhase</c> as it was.</summary>
    private static (int Phase, bool Waxing) OldMoonPhase(uint time)
    {
        var week = (int)(time % Season / Week);
        var day = (int)(time % Week / Day);
        var afternoon = time % Day / Hour >= 12;
        var phase = (day + (week & 3) * 7) switch
        {
            < 3 => 3,
            >= 14 and <= 16 => 0,
            (>= 3 and <= 7) or >= 23 => 2,
            8 => afternoon ? 1 : 2,
            22 => afternoon ? 2 : 1,
            _ => 1,
        };
        return (phase, (week & 3) >> 1 == 0);
    }

    /// <summary>Every hour of the year, from its first tick to its last.</summary>
    [Fact]
    public void EveryHourOfTheYearReadsAsItDid()
    {
        var clock = new GameClock(Set.Singleton<CalendarRecord>());
        Assert.Equal((Week, Season, Year, 72), (clock.Week, clock.Season, clock.Year, clock.Speed));
        for (var hour = 0u; hour < Year / Hour; hour++)
        {
            foreach (var time in new[] { hour * Hour, hour * Hour + Hour - 1 })
            {
                clock.Time = time;
                var (week, day) = ((int)(time % Season / Week), (int)(time % Week / Day));
                var part = OldPartOfDay((int)(time % Day / Hour));
                Assert.Equal(new CalendarDate((int)(time / Season), week, day, (int)(time % Day / Hour), part), clock.Date);
                Assert.Equal(OldMoonPhase(time), clock.Moon);
                Assert.Equal([OldMoonPhase(time).Phase, (int)part, week * 7 + day, (int)(time / Season), day, week],
                    new[] { WorldValue.MoonPhase, WorldValue.PartOfDay, WorldValue.DayOfSeason, WorldValue.Season, WorldValue.DayOfWeek, WorldValue.Week }.Select(clock.Number));
                clock.Step(7);
                Assert.Equal((time + 7 * 72) % Year, clock.Time);
            }
        }
    }

    [Fact]
    public void TheHandMadeCalendarTheCoresTestsPlayByIsTheImports()
    {
        var (made, imported) = (Calendars.Base, Set.Singleton<CalendarRecord>());
        Assert.Equal((made.TimeScale, made.DaysPerWeek, made.WeeksPerSeason, made.Seasons.Count, made.PartsOfDay, made.Moon.Days),
            (imported.TimeScale, imported.DaysPerWeek, imported.WeeksPerSeason, imported.Seasons.Count, imported.PartsOfDay, imported.Moon.Days));
        Assert.Equal(made.Moon.Turns, imported.Moon.Turns);
        var start = Set.Singleton<NewGameRecord>();
        Assert.Equal(Calendars.NewGameWind, start.Wind);
        Assert.Equal(Calendars.NewGame().Time, Calendars.On(start.Date.Season, start.Date.Week, start.Date.Day, start.Date.Hour).Time);
    }

    /// <summary>Every day's season name and square on the World tab (<c>WorldMenu</c> as it was: Common line 147 on, two a season of 28 days each).</summary>
    [Fact]
    public void TheWorldTabNamesAndPlacesEveryDayAsItDid()
    {
        HashSet<int> oneLeft = [4, 8, 9, 11, 12, 13, 14, 15, 16, 17, 18, 21, 23, 26, 28, 29];
        var common = Set.All<StringsRecord>(RecordTypes.Strings).Single(s => s.Key == "Common").Lines;
        var font = new TextLayout(Set.Get<FontRecord>(RecordId.Decimal(RecordTypes.Font, 0)));
        var game = GameState.NewGame(Set);
        for (var day = 0u; day < Year / Day; day++)
        {
            game.Clock.Time = day * Day;
            var (season, dayOfSeason) = ((int)(day / 56), (int)(day % 56));
            var cell = dayOfSeason % 28 + 3;
            var menu = new WorldMenu(Set, game, font, null, outdoors: false);
            Assert.Equal(common[147 + season * 2 + (dayOfSeason >= 28 ? 1 : 0)], menu.SeasonName);
            Assert.Equal((160 + 14 * (cell % 7) - (oneLeft.Contains(cell) ? 1 : 2), 65 + 14 * (cell / 7)), menu.Today);
        }
    }

    /// <summary>A new game's clock, wind and first weather, and what they draw, over 2,000 seeds that bring every kind of weather.</summary>
    [Fact]
    public void ANewGameStartsWhenAndInTheWeatherItDid()
    {
        var game = GameState.NewGame(Set);
        Assert.Equal(6 * Week + 2 * Day + 12 * Hour, game.Clock.Time);

        var (start, rules) = (Set.Singleton<NewGameRecord>(), Set.Singleton<WeatherRecord>());
        var terrain0 = RecordId.Decimal(RecordTypes.Terrain, 0);
        var seen = new HashSet<(WeatherKind, Precipitation)>();
        for (var seed = 0u; seed < 2000; seed++)
        {
            // Weather.NewGame as it was: the world at the first part of the day, so that noon rolls in World.Update.
            var old = new Weather(rules, Vector3.Normalize(new Vector3(1, -0.1f, 1)) * (15f / 648)) { PartOfDay = PartOfDay.Morning, Terrain = terrain0 };
            var (oldWorld, oldCosmetic) = (new Lcg(seed), new Lcg(seed + 7919));
            old.Frame(PartOfDay.Afternoon, 0, Set.Get<TerrainRecord>(terrain0), oldWorld, oldCosmetic);

            var weather = new Weather(rules, start.Wind);
            var (world, cosmetic) = (new Lcg(seed), new Lcg(seed + 7919));
            weather.NewGame(game.Clock, start.FirstWeather, Set.Get<TerrainRecord>(start.FirstWeather!.Value), world, cosmetic);

            Assert.Equal((old.Kind, old.Precipitation, old.Intensity, old.Fog, old.Storm, old.Wind, old.PartOfDay, old.Terrain),
                (weather.Kind, weather.Precipitation, weather.Intensity, weather.Fog, weather.Storm, weather.Wind, weather.PartOfDay, weather.Terrain));
            Assert.Equal((oldWorld.Seed, oldCosmetic.Seed), (world.Seed, cosmetic.Seed));
            seen.Add((weather.Kind, weather.Precipitation));
        }
        Assert.Equal(3, seen.Count);
    }

    /// <summary>Every camp heal heals fully and takes 8 hours, a camp adds 8, and effects run down by the same 24,000 ticks of play.</summary>
    [Fact]
    public void RestsTakeTheHoursTheyDid()
    {
        var camping = Set.Singleton<CampingRecord>();
        Assert.Equal(24000 * 72, camping.Hours * (int)Hour);
        Assert.Equal(0.5f, camping.Heal);
        var scripts = Set.All<ScriptRecord>(RecordTypes.Script).ToList();
        var heals = scripts.SelectMany(s => s.Nodes).Select(n => n.Effect).OfType<ScriptOp.PartyCampHeal>().ToList();
        Assert.NotEmpty(heals);
        Assert.All(heals, h => Assert.Equal((1f, 8), (h.Heal, h.Hours)));
        foreach (var rest in new[] { false, true })
        {
            Assert.Equal(rest ? 8 : 0, new ScriptEnding(ScriptEndKind.Ended, null, null, 0, rest, false).RestHours(camping));
            Assert.Equal(rest ? 16 : 8, new ScriptEnding(ScriptEndKind.Camp, null, null, heals[0].Hours, rest, false).RestHours(camping));
        }

        // A potion with a tick over 8 hours left is still working after a camp, and one with 8 hours has run down, as after the 24,000 ticks.
        foreach (var (left, after) in new[] { (8 * Hour + 1, 1u), (8 * Hour, 0u), (8 * Hour - 1, 0u) })
        {
            var game = GameState.NewGame(Set);
            var alaron = game.Party.Members.Single();
            alaron.ApplyPotionEffect(Ids.PotionId(BasePotion.Strength), 0, left);
            ((IScriptWorld)game).CampHeal(heals[0].Heal, heals[0].Hours);
            Assert.Equal(after, alaron.PotionEffects.Single().Timer);
        }
    }

    [Fact]
    public void TheTitlesCardsFlyThroughsHelpAndThunderAreWhatTheCodeNamed()
    {
        var title = Set.Singleton<TitleRecord>();
        static RecordId Image(int borg8) => RecordId.Hex(RecordTypes.Image, borg8);
        var copyright = Set.All<StringsRecord>(RecordTypes.Strings).Single(s => s.Key == "Copyright");
        Assert.Equal(12, copyright.Lines.Count);
        Assert.Equal(5, title.Cards.Count);
        Assert.Equal(new ImageCard(30, Image(0x3758)), title.Cards[0]);
        var legal = Assert.IsType<TextCard>(title.Cards[1]);
        Assert.Equal((120, copyright.Id), (legal.Hold, legal.Strings));
        Assert.Equal([1, 3, 7], legal.GapsAfter!);
        Assert.Equal(new SceneCard(120, RecordId.Hex(RecordTypes.Scene, 0x25A8), Image(0x00FA), 2, 40, 15), title.Cards[2]);
        Assert.Equal(new ImageCard(120, Image(0x0101)), title.Cards[3]);
        Assert.Equal(new ImageCard(120, Image(0x00DE)), title.Cards[4]);
        Assert.Equal(775, new IntroCards(title.Cards, skippable: false).Ticks);
        // Every card's pictures and scene are the importer's.
        Assert.All(new[] { 0x3758, 0x00FA, 0x0101, 0x00DE }, i => Assert.NotNull(Set.FindAsset(Image(i), "png")));
        Assert.NotNull(Set.FindAsset(RecordId.Hex(RecordTypes.Scene, 0x25A8), "glb"));
        Assert.All(title.Flycams, f => Assert.Equal(RecordId.Decimal(RecordTypes.MapSet, 0), Set.Get<ChunkRecord>(f.Chunk).MapSet));

        Assert.Equal(Ids.Script(0x054B), Set.Singleton<GameRecord>().Help);
        Assert.Equal([(0x071C, 240), (0x071D, 360), (0x071E, 420), (0x071F, 360)],
            Set.Singleton<SoundsRecord>().Thunder.Select(t => (Convert.ToInt32(t.Sound.Key[2..], 16), t.Ticks)));
    }

    /// <summary>
    /// A mod's: a year of two seasons of ten-day halves under a moon of 20 days, a longer night and a clock twice as fast; a new game on a
    /// winter's midnight in still, clear air; a camp of 6 hours; no intro cards; and one thunder.
    /// </summary>
    [Fact]
    public void AModsYearAndTitlePlay()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("mymod", ["aidyn"], ("time.json", """
            [
              { "patch": "aidyn:calendar/0", "timeScale": 144, "daysPerWeek": 5, "weeksPerSeason": 4,
                "seasons": [{ "first": "SUMMER", "second": "LATE SUMMER" }, { "first": "WINTER", "second": "LATE WINTER" }],
                "partsOfDay": { "morning": 8, "evening": 16, "night": 18 },
                "moon": { "days": 20, "turns": [{ "day": 5, "phase": 3, "waxing": false }, { "day": 15, "phase": 0, "waxing": true }] } },
              { "patch": "aidyn:weather/0", "seasons": [10, 90] },
              { "patch": "aidyn:newgame/0", "date": { "season": 1, "week": 2, "day": 1, "hour": 0 }, "wind": [0, 0, 0], "firstWeather": null },
              { "patch": "aidyn:camping/0", "hours": 6 },
              { "patch": "aidyn:title/0", "cards": [] },
              { "patch": "aidyn:sounds/0", "thunder": [{ "sound": "aidyn:sequence/0x071C", "ticks": 100 }] }
            ]
            """))]);
        Assert.Empty(set.Validate(unread: false).Problems);

        for (var i = 0; i < 50; i++)
            Assert.Equal((WeatherKind.Clear, null), (GameState.NewGame(set).Weather.Kind, GameState.NewGame(set).Weather.Terrain));
        var game = GameState.NewGame(set);
        Assert.Equal(new CalendarDate(1, 2, 1, 0, PartOfDay.Night), game.Clock.Date);
        // Day 31 of the year is day 11 of the moon's cycle.
        Assert.Equal((3, false), game.Clock.Moon);
        var font = new TextLayout(set.Get<FontRecord>(RecordId.Decimal(RecordTypes.Font, 0)));
        Assert.Equal("LATE WINTER", new WorldMenu(set, game, font, null, outdoors: false).SeasonName);
        game.Lapse(game.Camping.Hours + 1);
        Assert.Equal(PartOfDay.Night, game.Clock.Date.PartOfDay);
        game.Clock.Step((int)(Hour / 144));
        Assert.Equal((8, PartOfDay.Morning), (game.Clock.Date.Hour, game.Clock.Date.PartOfDay));
        // 9 days on, the year begins again under the moon the last turn left.
        game.Lapse(9 * 24);
        Assert.Equal((0, 0, 0, (0, true)), (game.Clock.Date.Season, game.Clock.Date.Week, game.Clock.Date.DayOfWeek, game.Clock.Moon));

        var title = new TitleScreen(game, () => throw new InvalidOperationException(), _ => { }, cards: true, skippable: false, place: 0);
        Assert.Equal((TitlePhase.Title, null), (title.Phase, title.Cards));

        var weather = new Weather(set.Singleton<WeatherRecord>());
        weather.Force(WeatherKind.Precipitation, Precipitation.Rain, 1);
        var struck = 0;
        for (var i = 0; i < 4000; i++)
        {
            weather.SkyFrame(true, game.Sounds.Thunder.Count, game.Random.Cosmetic);
            if (weather.Flash)
                Assert.Equal((0, ++struck > 0), (weather.Thunder, true));
        }
        Assert.True(struck > 0);
        weather.Force(WeatherKind.Precipitation, Precipitation.Rain, 1);
        for (var i = 0; i < 400; i++)
        {
            weather.SkyFrame(true, 0, game.Random.Cosmetic);
            Assert.Null(weather.Thunder);
        }
    }
}
