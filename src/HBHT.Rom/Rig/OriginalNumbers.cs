using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Rig;

/// <summary>
/// The numbers 1.0 keeps in runs of flags (<see cref="EngineNumbers.Written"/>) as its own calendar works them out
/// (<c>StateFlags.SetTime</c>, <c>0x8001fdec</c>), for a save written for it: a note's flags hold them, and loading one gates the first
/// chunks by them (<c>LoadGameBorgScenes</c>, <c>0x8000b05c</c>, which builds the player's cell before <c>World.SetTerrain</c> writes them).
/// The constants are 1.0's, not the calendar record's, as a mod's calendar isn't what reads the note.
/// </summary>
internal static class OriginalNumbers
{
    private const uint Hour = 60 * 60 * 60, Day = 24 * Hour, Week = 7 * Day, Season = 8 * Week;

    /// <summary>The flags set for a time on the clock, what falls (0 none, 1 rain, 2 snow) and the terrain's number.</summary>
    public static IEnumerable<int> Flags(uint time, int precipitation, int terrain)
    {
        var hour = (int)(time % Day / Hour);
        var day = (int)(time % Week / Day);
        var week = (int)(time % Season / Week);
        return
        [
            .. Bits(EngineNumbers.MoonPhase, MoonPhase(week % 4 * 7 + day, hour)),
            .. Bits(EngineNumbers.PartOfDay, PartOfDay(hour)),
            .. Bits(EngineNumbers.DayOfSeason, week * 7 + day),
            .. Bits(EngineNumbers.Season, (int)(time / Season)),
            .. Bits(EngineNumbers.DayOfWeek, day),
            .. Bits(EngineNumbers.Week, week),
            .. Bits(EngineNumbers.Precipitation, precipitation),
            .. Bits(EngineNumbers.Terrain, terrain),
        ];
    }

    /// <summary>Morning 0, midday 1, afternoon 2, evening 3 and night 4 (<c>World.UpdatePartOfDay</c>, <c>0x8007bd3c</c>).</summary>
    private static int PartOfDay(int hour) => hour switch { < 6 => 4, < 9 => 0, < 12 => 1, < 18 => 2, < 21 => 3, _ => 4 };

    /// <summary>New 0, crescent 1, quarter 2 and full 3, by the day of 28 and for two of them the hour (<c>World.UpdateMoonPhase</c>, <c>0x8007bc70</c>).</summary>
    private static int MoonPhase(int day, int hour) => day switch
    {
        < 3 => 3,
        < 8 => 2,
        8 => hour < 12 ? 2 : 1,
        < 14 => 1,
        < 17 => 0,
        < 22 => 1,
        22 => hour < 12 ? 1 : 2,
        _ => 2,
    };

    /// <summary>A number in its run, the lowest bit first, what doesn't fit dropped (<c>FlagNetwork.SetBits</c>, <c>0x8001fbd0</c>).</summary>
    private static IEnumerable<int> Bits(EngineNumber number, int value) =>
        Enumerable.Range(0, number.Bits).Where(i => (value >> i & 1) != 0).Select(i => number.First + i);
}
