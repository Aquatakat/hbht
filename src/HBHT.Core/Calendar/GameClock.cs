using HBHT.Plugins.Records;

namespace HBHT.Core.Calendar;

/// <summary>A time as the calendar gives it (<c>World::GetCalendarDate</c>).</summary>
/// <param name="Season">0–5.</param>
/// <param name="Week">The week of the season, 0–7.</param>
/// <param name="DayOfWeek">0–6.</param>
/// <param name="PartOfDay">
/// The part of the day by the hour (<c>World.UpdatePartOfDay</c>, <c>0x8007bd3c</c> in 1.0), which a spell that turns day to night
/// doesn't move (<see cref="Weather.LockPartOfDay"/>).
/// </param>
public readonly record struct CalendarDate(int Season, int Week, int DayOfWeek, int Hour, PartOfDay PartOfDay);

/// <summary>
/// The in-game time (<c>TerrainStruct.InGameTime</c>), in 60ths of an in-game second, by the calendar record
/// (docs/systems/weather.md#the-calendar). In trek it runs 72 times as fast as real time, so a day lasts 20 minutes. It wraps at a year of
/// six 56-day seasons.
/// </summary>
public sealed class GameClock(CalendarRecord calendar)
{
    public const int TicksPerSecond = Cadence.TicksPerSecond;
    public const uint Hour = 60 * 60 * TicksPerSecond;
    public const uint Day = 24 * Hour;

    public CalendarRecord Calendar => calendar;

    /// <summary>A week, a season and a year of the calendar, in the clock's ticks.</summary>
    public uint Week { get; } = (uint)calendar.DaysPerWeek * Day;
    public uint Season { get; } = (uint)(calendar.WeeksPerSeason * calendar.DaysPerWeek) * Day;
    public uint Year { get; } = (uint)(calendar.Seasons.Count * calendar.WeeksPerSeason * calendar.DaysPerWeek) * Day;

    /// <summary>In-game ticks a tick of play (<c>World.Init</c>): 72.</summary>
    public int Speed => calendar.TimeScale;

    public uint Time { get; set; }

    /// <summary>Sets the clock to a date on the calendar, on the hour (<c>World.SetDate</c>, <c>0x8007b914</c>).</summary>
    public void SetDate(StartDate date) =>
        Time = (uint)date.Season * Season + (uint)date.Week * Week + (uint)date.Day * Day + (uint)date.Hour * Hour;

    /// <summary>The fraction of the day gone, from midnight (<c>World::get_timeofDay_float</c>).</summary>
    public float TimeOfDay => (float)(Time % Day) / Day;

    public CalendarDate Date
    {
        get
        {
            var hour = (int)(Time % Day / Hour);
            var season = Time % Season;
            return new((int)(Time / Season), (int)(season / Week), (int)(season % Week / Day), hour, PartAt(hour));
        }
    }

    /// <summary>The day of the season, from 0.</summary>
    public int DayOfSeason => (int)(Time % Season / Day);

    /// <summary>The days in each half of a season, which the calendar has a page for; the first has an odd one over.</summary>
    public int DaysPerHalf => (calendar.WeeksPerSeason * calendar.DaysPerWeek + 1) / 2;

    /// <summary>The name of the season's half that it is, as THE EARTH SEASON or LATE EARTH SEASON.</summary>
    public string SeasonName => calendar.Seasons[(int)(Time / Season) % calendar.Seasons.Count] is var name && DayOfSeason >= DaysPerHalf ? name.Second : name.First;

    private PartOfDay PartAt(int hour)
    {
        var from = calendar.PartsOfDay;
        return hour < from.Morning ? PartOfDay.Night
            : hour < from.Midday ? PartOfDay.Morning
            : hour < from.Afternoon ? PartOfDay.Midday
            : hour < from.Evening ? PartOfDay.Afternoon
            : hour < from.Night ? PartOfDay.Evening
            : PartOfDay.Night;
    }

    /// <summary>One of the calendar's numbers, as content reads it (<see cref="ScriptOp.CheckWorld"/>); 0 for the weather's.</summary>
    public int Number(WorldValue value) => value switch
    {
        WorldValue.MoonPhase => Moon.Phase,
        WorldValue.PartOfDay => (int)Date.PartOfDay,
        WorldValue.DayOfSeason => DayOfSeason,
        WorldValue.Season => Date.Season,
        WorldValue.DayOfWeek => Date.DayOfWeek,
        WorldValue.Week => Date.Week,
        _ => 0,
    };

    /// <summary>Advances by <paramref name="ticks"/> of play (<c>World::IncGameTime</c>).</summary>
    public void Step(int ticks = 1) => Time = (uint)((Time + (ulong)ticks * (uint)Speed) % Year);

    /// <summary>Sets the time of day, keeping the date.</summary>
    public void SetTimeOfDay(float hours) => Time = Time - Time % Day + (uint)(hours % 24 * Hour);

    /// <summary>
    /// What's added to the time of day the sky shows (<c>world+0x28</c>), as a fraction of a day: Darkness and Light move it so the
    /// sky, the sun and the moon show midnight or noon while they last. The rules' part of the day doesn't read it. Not saved: only a
    /// battle moves it, and its end puts it back.
    /// </summary>
    public float ShownOffset { get; private set; }

    private float _offsetGoal, _offsetRate;

    /// <summary>
    /// The time of day the sky, the sun and the moon show (<c>World.TimeOfDay</c>, <c>0x8007C2C4</c>): the clock's and
    /// <see cref="ShownOffset"/>, wrapped into the day.
    /// </summary>
    public float ShownTimeOfDay
    {
        get
        {
            var t = TimeOfDay + ShownOffset;
            return t - MathF.Floor(t);
        }
    }

    /// <summary>
    /// The sky's time of day eased to <paramref name="timeOfDay"/> over <paramref name="ticks"/> (<c>World.SetTimeOfDayGoal</c>,
    /// <c>0x8007C450</c>): the offset's goal is taken from the clock now, so it then moves on with the clock.
    /// </summary>
    public void ShowTimeOfDay(float timeOfDay, float ticks)
    {
        _offsetGoal = timeOfDay - TimeOfDay;
        _offsetRate = (_offsetGoal - ShownOffset) / ticks;
    }

    /// <summary>The offset eased back to none over <paramref name="ticks"/> (<c>World.ClearTimeOffset</c>, <c>0x8007C5B8</c>).</summary>
    public void ReleaseShownTime(float ticks)
    {
        _offsetGoal = 0;
        _offsetRate = (0 - ShownOffset) / ticks;
    }

    /// <summary>The offset moved toward its goal by its rate (<c>World.StepTimeOffset</c>, <c>0x8007C3B8</c>), stopping there.</summary>
    public void StepShownOffset(int ticks = 1)
    {
        if (_offsetRate == 0)
            return;
        ShownOffset += _offsetRate * ticks;
        if (_offsetRate > 0 ? ShownOffset >= _offsetGoal : ShownOffset <= _offsetGoal)
            (ShownOffset, _offsetRate) = (_offsetGoal, 0);
    }

    /// <summary>The offset gone at once.</summary>
    public void ClearShownOffset() => (ShownOffset, _offsetGoal, _offsetRate) = (0, 0, 0);

    // The sun and the moon, which the calendar moves: the sky draws them and lights by them, and the moon's phase is a flag.

    /// <summary>
    /// The sun's first angle, in degrees (<c>gSunObjP-&gt;pos.x</c>, <c>Skyobjects::UpdateSun</c>): the time of day × 360° − 90°,
    /// so −90 at midnight, 0 at 06:00, 90 at noon and 180 at 18:00.
    /// </summary>
    public static float SunHeight(float timeOfDay) => timeOfDay * 360 - 90;

    /// <summary>
    /// The moon's first angle, in degrees (<c>Skyobjects::UpdateMoon</c>): twice (the time of day × 360° + 90°), wrapped into a
    /// turn, so it goes round twice a day.
    /// </summary>
    public static float MoonHeight(float timeOfDay)
    {
        var height = (timeOfDay * 360 + 90) * 2;
        while (height > 360)
            height -= 360;
        return height;
    }

    /// <summary>
    /// The moon's phase now (<c>World.UpdateMoonPhase</c>, <c>0x8007bc70</c>): 0 new, 1 crescent, 2 quarter and 3 full, and whether the
    /// crescent or quarter drawn is the waxing one, by the last of the calendar's turns (<see cref="MoonCycle"/>).
    /// </summary>
    public (int Phase, bool Waxing) Moon
    {
        get
        {
            var moon = calendar.Moon;
            var day = (int)(Time / Day % (uint)moon.Days);
            var hour = (int)(Time % Day / Hour);
            var last = moon.Turns[^1];
            // Asked for at every frame, so with no enumerator made.
            for (var i = 0; i < moon.Turns.Count; i++)
            {
                var turn = moon.Turns[i];
                if (turn.Day > day || turn.Day == day && turn.Hour > hour)
                    break;
                last = turn;
            }
            return (last.Phase, last.Waxing);
        }
    }
}
