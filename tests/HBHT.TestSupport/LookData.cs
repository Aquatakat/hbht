using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>
/// 1.0's trek look as the importer writes it: a trapped container's explosion (docs/systems/map-objects.md#containers) and where rain and
/// snow fall and how big and how faded they are (docs/systems/weather.md#rain-and-snow), for the records tests make by hand.
/// <c>TrekLookParityTests</c> holds these copies to the import.
/// </summary>
public static class LookData
{
    /// <summary>1.0's explosion, with the base plugin's texture, Borg1 1.</summary>
    public static ExplosionRecord Explosion { get; } = new(
        RecordId.Decimal(RecordTypes.Explosion, 0),
        RecordId.Hex(RecordTypes.Texture, 1),
        new SprungTrap(Die: 4, ModerateFrom: 3, VeryFrom: 6),
        new ExplosionFire(Ticks: 600, Growth: 1,
            new ExplosionLight(Radius: 5, LightKind.Random, Period: 45, new Rgba(0x60, 0, 0, 0), new Rgba(0xFF, 0xFF, 0, 0))),
        new ThrownFires(Count: 3, Ticks: 60, Growth: 0.35f, Out: 0.036f, Up: 0.12f),
        new ExplosionFlames(Ticks: 120, PerFrame: 2, Scale: 0.1f, Spread: 0.05f, Rise: 0.4f, Drift: 0.0025f, Lift: 6e-5f,
            Color: new FloatColor(1, 1, 0, 1), Fade: new FloatColor(0.5f, 0, 0, 0), Warmth: new FloatColor(0.2f, 0.1f, 0, 0)),
        new ExplosionBurst(Count: 75, Ticks: 420, Scale: 0.25f, Slowest: 0.04f, Fastest: 0.06f, Gravity: 6f / 7000,
            Color: new FloatColor(0.35f, 0.3f, 0.25f, 1),
            new ExplosionLight(Radius: 10, LightKind.Alternate, Period: 240, new Rgba(0xFF, 0x80, 0, 0), default), LightTicks: 120));

    /// <summary>How many ticks 1.0's sky takes to change.</summary>
    public const int SkyChange = 600;

    /// <summary>Where 1.0's rain and snow fall about the camera.</summary>
    public static PrecipitationArea Area { get; } = new(Spread: 20, Nearest: 0.01f, Ahead: 5, Above: 7, AboveLess: 2, Start: 7, Splashes: 0.5f);

    /// <summary>A look with 1.0's sizes and fades, which rain and snow share.</summary>
    public static PrecipitationLook Look(RecordId drop, RecordId splash, FloatColor color, bool splashes, double fall, double fallPerIntensity,
        float interval, float intervalPerIntensity, float life, float lifePerIntensity, int splashesSooner) =>
        new(drop, splash, color, splashes, fall, fallPerIntensity, interval, intervalPerIntensity, life, lifePerIntensity, splashesSooner,
            Scale: 0.25f, Fade: 0.75, SplashLift: 0.05f, SplashGrowth: 3, SplashLife: 120, SplashFade: 1f / 120, SplashShrink: 1f / 120);
}
