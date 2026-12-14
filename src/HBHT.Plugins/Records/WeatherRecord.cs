namespace HBHT.Plugins.Records;

/// <summary>
/// How the weather changes (<c>aidyn:weather/0</c>, the only one): literals in the original's roll and its wind
/// (<c>Weather.Roll</c>, <c>0x8007bdb0</c> in 1.0, and <c>Weather.DriftWind</c>, <c>0x8007baa0</c>). What each terrain
/// adds to the chance of precipitation, how hard it falls there and whether it's snow are on the terrain records
/// (<see cref="TerrainRecord.Precipitation"/>).
/// </summary>
/// <remarks>
/// The weather may change whenever the part of the day changes, and whenever the player enters a chunk of another
/// terrain. Each time, a d100 over <paramref name="KeepAtMost"/> clears the weather and tries for precipitation: a
/// second d100 at most the season's chance plus the terrain's brings it. A third d100 under
/// <paramref name="FallBelow"/> makes it rain (or snow), and otherwise it's fog. Every d100 is 1 to 100, so with the
/// base game's 75 and 70, a quarter of the chances change the weather, and precipitation is rain or snow 69% of the
/// time and fog 31%.
/// </remarks>
/// <param name="Seasons">Each season's chance of precipitation in percent, by season.</param>
/// <param name="KeepAtMost">A d100 at most this keeps the weather as it is.</param>
/// <param name="FallBelow">Precipitation falls (as rain or snow) on a d100 under this, and is fog otherwise.</param>
/// <param name="IntensitySpread">Rain or snow falls at the terrain's scale give or take up to this, at least 0.</param>
/// <param name="FallFog">The fog that comes with rain or snow: a share from the first to the second.</param>
/// <param name="Fog">The fog of a foggy spell of weather: a share from the first to the second.</param>
/// <param name="WindChance">
/// The chance, each frame of the clock, that the wind turns, and separately that its speed changes, as a fraction from 0 to 1: the
/// original's float (0.05), which × 100 isn't a whole percent in single precision.
/// </param>
/// <param name="WindTurn">How far the wind's direction can move in X and Z when it turns, before it's normalised.</param>
/// <param name="WindRise">How far it can move in Y: more often down than up.</param>
/// <param name="WindGust">How far its speed can change, a tick's distance either way.</param>
/// <param name="WindMaxSpeed">Its fastest, a tick's distance.</param>
/// <param name="FallRate">How fast rain or snow sets in and dies away, a share of full a tick.</param>
/// <param name="FogRate">How fast the fog thickens and thins toward the weather's, a share a tick.</param>
/// <param name="LightningFrames">Lightning can strike once in this many frames of the sky.</param>
/// <param name="LightningShare">Then it strikes on a share from 0 to 1 under this times the storm.</param>
/// <param name="RainSky">
/// The sky gradient rain and snow bring in place of the terrain's (sky 2, a literal in <c>ProcessWeather</c>,
/// <c>0x8001e7c0</c> in 1.0), or none to keep the terrain's.
/// </param>
/// <param name="SkyChange">
/// How many ticks the sky takes to change: to the rain sky and back, and to a terrain's as the player enters its chunk. 600
/// (the float <c>ProcessWeather</c> and <c>LoadGameBorgScenes</c>, <c>0x8000b540</c>, give <c>SetBackgroundType</c>, <c>0x8001dea8</c>).
/// At 0 it changes at once.
/// </param>
/// <param name="Area">Where rain and snow fall about the camera: literals in <c>ProcessWeather</c> and its spawns.</param>
/// <param name="Rain">How rain is drawn: literals in <c>ProcessWeather</c> (<c>0x8001e7c0</c>). None draws none.</param>
/// <param name="Snow">How snow is drawn.</param>
public sealed record WeatherRecord(
    RecordId Id,
    IReadOnlyList<int> Seasons,
    int KeepAtMost,
    int FallBelow,
    float IntensitySpread,
    WeatherRange FallFog,
    WeatherRange Fog,
    float WindChance,
    float WindTurn,
    WeatherRange WindRise,
    float WindGust,
    float WindMaxSpeed,
    float FallRate,
    float FogRate,
    int LightningFrames,
    float LightningShare,
    int SkyChange,
    PrecipitationArea Area,
    [property: RefersTo(RecordTypes.Image)] RecordId? RainSky = null,
    PrecipitationLook? Rain = null,
    PrecipitationLook? Snow = null);

/// <summary>A value the weather draws evenly from <paramref name="Min"/> to <paramref name="Max"/>.</summary>
/// <param name="Min">The least it draws.</param>
/// <param name="Max">The most it draws.</param>
public sealed record WeatherRange([property: KeepZero] float Min, [property: KeepZero] float Max);

/// <summary>
/// How rain or snow is drawn: the particles of two emitters, one of drops that fall and one of the splashes they make
/// as they land, which <c>ProcessWeather</c> (<c>0x8001e7c0</c> in 1.0) makes and steers by how hard it falls, I, from
/// 0 to 1. Each value that changes with I is its value at 0 plus I times its <c>PerIntensity</c>.
/// </summary>
/// <param name="Drop">The drops' texture.</param>
/// <param name="Splash">The splashes' texture.</param>
/// <param name="Color">The drops' colour, from 0 to 1, alpha last, which they fade by <paramref name="Fade"/> of over their life.</param>
/// <param name="Splashes">Whether splashes also land of themselves, about the drops: rain's do.</param>
/// <param name="Fall">How far down the drops fall a tick, on top of the wind (doubles in the code).</param>
/// <param name="FallPerIntensity">What <paramref name="Fall"/> gains per unit of intensity.</param>
/// <param name="Interval">A drop every this many ticks, truncated to a whole number; at 0, once a frame, and under, more.</param>
/// <param name="IntervalPerIntensity">What <paramref name="Interval"/> gains per unit of intensity.</param>
/// <param name="Life">How many ticks a drop lives, truncated.</param>
/// <param name="LifePerIntensity">What <paramref name="Life"/> gains per unit of intensity.</param>
/// <param name="SplashesSooner">With <paramref name="Splashes"/>, how many ticks sooner than a drop a splash lands.</param>
/// <param name="Scale">A drop's scale: 0.25 (<c>0x800ce0b0</c>). Rain's own splashes start at it too (their 0.25 is <c>0x800ce0a0</c>).</param>
/// <param name="Fade">The share of its colour, alpha too, a drop fades by over its life (a double): 0.75 (<c>0x800ce0c0</c>), so to a quarter.</param>
/// <param name="SplashLift">How far along the ground's normal a splash lies: 0.05 (<c>WeatherParticles.MakeSplash</c>, <c>0x8001e04c</c>'s immediate).</param>
/// <param name="SplashGrowth">A splash's scale, times what it had as a drop: 3 (<c>MakeSplash</c>'s immediate), so 0.75.</param>
/// <param name="SplashLife">How many ticks a splash lives from when it lands: 120 (<c>MakeSplash</c>'s immediate).</param>
/// <param name="SplashFade">The share of its colour a splash fades by a tick: 1/120 (<c>MakeSplash</c>'s immediate), so to black over its life.</param>
/// <param name="SplashShrink">What the splashes' emitter takes off each one's scale a tick: 1/120 (<c>0x800ce0c8</c>), so 0.75 is nothing at 90.</param>
public sealed record PrecipitationLook(
    [property: RefersTo(RecordTypes.Texture)] RecordId Drop,
    [property: RefersTo(RecordTypes.Texture)] RecordId Splash,
    FloatColor Color,
    bool Splashes,
    double Fall,
    double FallPerIntensity,
    float Interval,
    float IntervalPerIntensity,
    float Life,
    float LifePerIntensity,
    int SplashesSooner,
    float Scale,
    double Fade,
    float SplashLift,
    float SplashGrowth,
    int SplashLife,
    float SplashFade,
    float SplashShrink);

/// <summary>
/// Where rain and snow fall about the camera's aim (<c>ProcessWeather</c>, <c>0x8001e7c0</c> in 1.0): the drops' emitter's centre, set
/// every frame <paramref name="Ahead"/> in front of the aim along the camera's level look and <paramref name="Above"/> − (I −
/// <paramref name="AboveLess"/>) above it, in single precision, where I is how hard it falls before the frame's change; and each drop
/// somewhere from <paramref name="Nearest"/> to <paramref name="Spread"/> from that centre across the ground.
/// </summary>
/// <param name="Spread">The farthest from the centre a drop falls: 20 (<c>0x800ce0e4</c>).</param>
/// <param name="Nearest">The nearest: 0.01 (the immediates in <c>WeatherParticles.SpawnDrop</c>, <c>0x8001e444</c>, and <c>SpawnSplash</c>, <c>0x8001e274</c>).</param>
/// <param name="Ahead">How far the centre is ahead of the aim: 5 (<c>0x800ce0e8</c>).</param>
/// <param name="Above">How high above the aim the centre is, before <paramref name="AboveLess"/>: 7 (<c>0x800ce0f0</c>).</param>
/// <param name="AboveLess">What's taken from I before it's taken from <paramref name="Above"/>: 2 (<c>0x800ce0ec</c>), so 9 − I.</param>
/// <param name="Start">How high above the aim the centre is as the pair is made, before a frame sets it: 7 (<c>0x800ce0cc</c>).</param>
/// <param name="Splashes">
/// Rain's own splashes (a look's <see cref="PrecipitationLook.Splashes"/>) land from <paramref name="Nearest"/> to this share of
/// <paramref name="Spread"/> from the centre: 0.5 (<c>0x800ce098</c>), so 10.
/// </param>
public sealed record PrecipitationArea(float Spread, float Nearest, float Ahead, float Above, float AboveLess, [property: KeepZero] float Start, float Splashes);

/// <summary>A colour from 0 to 1 a channel, as the original keeps it in floats.</summary>
/// <param name="R">Red, 0 to 1.</param>
/// <param name="G">Green, 0 to 1.</param>
/// <param name="B">Blue, 0 to 1.</param>
/// <param name="A">Alpha, 0 to 1.</param>
public sealed record FloatColor([property: KeepZero] float R, [property: KeepZero] float G, [property: KeepZero] float B, [property: KeepZero] float A);
