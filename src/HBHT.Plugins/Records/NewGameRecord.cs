using System.Numerics;

namespace HBHT.Plugins.Records;

/// <summary>
/// How a new game starts (<c>aidyn:newgame/0</c>, the only one): where the player arrives, who the party is, when it is and what the weather's like.
/// </summary>
/// <param name="Chunk">
/// The chunk the player arrives in: the Overworld's portal 0, I08, which a new game hands <c>Zones.SetMapSet</c>
/// (<c>0x80026264</c>, row 9 and column 8 at <c>0x80026374</c>) from the title screen (<c>Title.Leave</c>, <c>0x80055718</c>).
/// </param>
/// <param name="Position">Where in the chunk, x and z: (16, 62), the code's floats at <c>0x800ce7d8</c> and <c>0x800ce7dc</c>.</param>
/// <param name="Height">
/// The height the player's body is made at, 10, before it's set down by a sweep from on high (<c>InitGameTrek</c>'s
/// <c>AllocPlayer</c>, the literal at <c>0x80021018</c>).
/// </param>
/// <param name="Leader">
/// Who the party starts with and is led by (<c>init_DBs</c>): Alaron. The party's leader is who the player is (ADR 0049), so
/// this says who a new game is about: whom the name entry names, by their own name until then, and whose body, sounds and
/// portrait are the player's. The player's body is the leader's actor (<see cref="EntityBody.Actor"/>), which for Alaron is the
/// literal the title screen gives it (<c>0x25F9</c> at <c>0x800557c0</c>). It needs a sheet and a body.
/// </param>
/// <param name="Gold">The party's gold (<c>init_DBs</c>).</param>
/// <param name="Date">When it starts: noon on day 2 of week 6 of the first season (<c>InitGameGlobals</c>'s calendar).</param>
/// <param name="Wind">
/// The wind it starts with, a tick's distance, which drifts from there by the weather record: (1, −0.1, 1) normalised, at a tenth of the
/// most (<c>World.Init</c>, <c>0x8007B7A0</c>). A save without weather has it too.
/// </param>
/// <param name="FirstWeather">
/// The terrain by whose chances the weather rolls once as the game starts, before the first chunk's is entered, which rolls again if it's
/// another: 0 (<c>World.Init</c>, then <c>World.SetDate</c>, <c>0x8007B914</c>). None starts it clear, until the part of the day or the
/// terrain changes.
/// </param>
public sealed record NewGameRecord(
    RecordId Id,
    [property: RefersTo(RecordTypes.Chunk)] RecordId Chunk,
    Vector2 Position,
    float Height,
    [property: RefersTo(RecordTypes.Entity)] RecordId Leader,
    uint Gold,
    StartDate Date,
    Vector3 Wind,
    [property: RefersTo(RecordTypes.Terrain)] RecordId? FirstWeather = null);

/// <summary>A date and hour on the calendar (<see cref="CalendarRecord"/>), each counted from 0.</summary>
/// <param name="Season">The season of the year.</param>
/// <param name="Week">The week of the season.</param>
/// <param name="Day">The day of the week.</param>
/// <param name="Hour">The hour of the day.</param>
public sealed record StartDate([property: KeepZero] int Season, [property: KeepZero] int Week, [property: KeepZero] int Day, [property: KeepZero] int Hour);
