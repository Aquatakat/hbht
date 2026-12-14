namespace HBHT.Plugins.Records;

/// <summary>
/// How time goes (<c>aidyn:calendar/0</c>, the only one; docs/systems/weather.md#the-calendar): the clock's speed, the weeks and seasons, when each part of the
/// day begins and the moon's phases. An hour is 60 minutes and a day 24 hours whatever it says: the sky and the sundial are made for them.
/// </summary>
/// <param name="TimeScale">
/// How many times as fast as play the clock runs in trek: 72, so a day lasts 20 minutes (<c>World.Init</c>, <c>0x8007B7A0</c>). What spells,
/// potions and camping last is in the clock's own hours.
/// </param>
/// <param name="DaysPerWeek">7 (<c>World.GetDate</c>, <c>0x8007BA30</c>).</param>
/// <param name="WeeksPerSeason">
/// 8. A season is no longer than the 56 days the World tab's calendar is painted with, 28 to each half.
/// </param>
/// <param name="Seasons">The year's seasons in order, whose chances of rain are the weather record's (<see cref="WeatherRecord.Seasons"/>).</param>
/// <param name="PartsOfDay">When each part of the day begins.</param>
/// <param name="Moon">The moon's phases.</param>
public sealed record CalendarRecord(
    RecordId Id,
    int TimeScale,
    int DaysPerWeek,
    int WeeksPerSeason,
    IReadOnlyList<SeasonNames> Seasons,
    DayHours PartsOfDay,
    MoonCycle Moon);

/// <summary>What the World tab calls a season (<c>0x8004078C</c>, the Common strings from line 147).</summary>
/// <param name="First">In its first half: THE EARTH SEASON.</param>
/// <param name="Second">In its second: LATE EARTH SEASON.</param>
public sealed record SeasonNames(string First, string Second);

/// <summary>
/// The hour each part of the day begins (<c>World.UpdatePartOfDay</c>, <c>0x8007BD3C</c>), from 0 to 23, each after the last: 6, 9, 12, 18
/// and 21. Night runs on to the next morning.
/// </summary>
/// <param name="Morning">The hour morning begins.</param>
/// <param name="Midday">The hour midday begins.</param>
/// <param name="Afternoon">The hour afternoon begins.</param>
/// <param name="Evening">The hour evening begins.</param>
/// <param name="Night">The hour night begins.</param>
public sealed record DayHours(int Morning, int Midday, int Afternoon, int Evening, int Night);

/// <summary>The moon's phases (<c>World.UpdateMoonPhase</c>, <c>0x8007BC70</c>), over and over from the first day of the year.</summary>
/// <param name="Days">How long it takes to go round: 28.</param>
/// <param name="Turns">When it changes, in order. Before the first it's as the last left it.</param>
public sealed record MoonCycle(int Days, IReadOnlyList<MoonTurn> Turns);

/// <summary>The moon changes.</summary>
/// <param name="Day">The day of its cycle, from 0.</param>
/// <param name="Phase">What to: 0 new, 1 crescent, 2 quarter or 3 full, which is what scripts' checks and an aspect's factors read.</param>
/// <param name="Waxing">Which crescent or quarter is drawn: the waxing one or the waning.</param>
/// <param name="Hour">The hour of that day: 0, but noon for two of 1.0's.</param>
public sealed record MoonTurn([property: KeepZero] int Day, [property: KeepZero] int Phase, bool Waxing, [property: KeepZero] int Hour = 0);

/// <summary>The part of the day that content sees (<c>TerrainStruct.partOfDay</c>): five, which aspects' factors, flags and the weather count on, from the hours the calendar's <see cref="DayHours"/> gives (docs/systems/weather.md#the-calendar).</summary>
public enum PartOfDay
{
    /// <summary>From 6:00, as the base calendar has it (<see cref="DayHours"/>).</summary>
    Morning,
    /// <summary>From 9:00.</summary>
    Midday,
    /// <summary>From 12:00.</summary>
    Afternoon,
    /// <summary>From 18:00.</summary>
    Evening,
    /// <summary>From 21:00 to 6:00.</summary>
    Night,
}
