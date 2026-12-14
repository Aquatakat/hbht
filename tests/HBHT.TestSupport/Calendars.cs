using System.Numerics;
using HBHT.Core.Calendar;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>The base game's calendar, clock and new game's wind (docs/systems/weather.md#the-calendar), for rules tests make by hand.</summary>
public static class Calendars
{
    /// <summary>72 ticks a tick, 7-day weeks, 56-day seasons, six a year, the parts of the day from 6, 9, 12, 18 and 21 and a 28-day moon.</summary>
    public static readonly CalendarRecord Base = new(RecordId.Decimal(RecordTypes.Calendar, 0), TimeScale: 72, DaysPerWeek: 7, WeeksPerSeason: 8,
        [.. Enumerable.Range(0, 6).Select(s => new SeasonNames($"SEASON {s}", $"LATE SEASON {s}"))], new DayHours(6, 9, 12, 18, 21),
        new MoonCycle(28, [new(0, 3, true), new(3, 2, true), new(8, 1, true, 12), new(14, 0, false), new(17, 1, false), new(22, 2, false, 12)]));

    /// <summary>A new game's wind: (1, −0.1, 1) normalised, at 15/648 a tick.</summary>
    public static readonly Vector3 NewGameWind = Vector3.Normalize(new Vector3(1, -0.1f, 1)) * (15f / 648);

    /// <summary>A clock by the base calendar, at <paramref name="time"/>.</summary>
    public static GameClock Clock(uint time = 0) => new(Base) { Time = time };

    /// <summary>A new game's clock: noon on day 2 of week 6 of the first season.</summary>
    public static GameClock NewGame() => On(0, 6, 2, 12);

    /// <summary>A clock by the base calendar on a date, on the hour.</summary>
    public static GameClock On(int season, int week, int day, int hour)
    {
        var clock = Clock();
        clock.SetDate(new StartDate(season, week, day, hour));
        return clock;
    }
}
