using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Lights;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scenes;
using HBHT.Core.Sky;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// Trek's look by the base plugin's records against 1.0's code: a trapped container's explosion (docs/systems/map-objects.md#containers),
/// rain and snow (docs/systems/weather.md#rain-and-snow) and the sky's change, and the core's tests' hand-made copies of them.
/// </summary>
public sealed class TrekLookTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private ExplosionRecord Explosion => Set.Singleton<ExplosionRecord>();

    private WeatherRecord Weather => Set.Singleton<WeatherRecord>();

    [Fact]
    public void TheImportedLookIs1Point0sAndMatchesTheRomsNumbers()
    {
        // The core's tests' hand-made copies are the import's.
        static string Json(object o) => JsonSerializer.Serialize(o, PluginJson.Options);
        Assert.Equal(Json(LookData.Explosion), Json(Explosion));
        Assert.Equal(LookData.Area, Weather.Area);
        Assert.Equal(LookData.SkyChange, Weather.SkyChange);
        foreach (var look in new[] { Weather.Rain!, Weather.Snow! })
            Assert.Equal(Json(LookData.Look(look.Drop, look.Splash, look.Color, look.Splashes, look.Fall, look.FallPerIntensity, look.Interval,
                look.IntervalPerIntensity, look.Life, look.LifePerIntensity, look.SplashesSooner)), Json(look));
        Assert.True(Set.Validate().IsClean);

        var rom = TestRoms.Get(RomVersionId.Na10);
        float Single(uint address) => Be.F32(CodeSegment.At(rom, address), 0);
        double Double(uint address) => System.Buffers.Binary.BinaryPrimitives.ReadDoubleBigEndian(CodeSegment.At(rom, address));
        uint Word(uint address) => Be.U32(CodeSegment.At(rom, address), 0);
        // A float an instruction pair builds: lui's top half, and ori's bottom half when there is one.
        float Immediate(uint lui, uint? ori = null) =>
            BitConverter.Int32BitsToSingle((int)((Word(lui) & 0xFFFF) << 16 | (ori is { } o ? Word(o) & 0xFFFF : 0)));
        // addiu rt, $zero, n.
        int Small(uint addiu) => (short)(Word(addiu) & 0xFFFF);

        // Containers.Explode (0x8000ffe4): the fire that stays, the thrown fires and the burst's arguments.
        var e = Explosion;
        Assert.Equal((Small(0x8000fff0), Immediate(0x8001000c)), (e.Fire.Ticks, e.Fire.Growth));
        Assert.Equal(0x28420003u, Word(0x80010074)); // slti v0, v0, 3: three thrown.
        Assert.Equal((3, Small(0x80010060), Immediate(0x80010058, 0x8001005c)), (e.Thrown.Count, e.Thrown.Ticks, e.Thrown.Growth));
        Assert.Equal((Small(0x800100cc), Small(0x80010088)), (e.Burst.Count, e.Burst.Ticks));
        Assert.Equal((Single(0x800cda10), Single(0x800cda14), -Single(0x800cda18)), (e.Burst.Slowest, e.Burst.Fastest, e.Burst.Gravity));
        Assert.Equal(new FloatColor(Single(0x800cda00), Single(0x800cda04), Single(0x800cda08), Single(0x800cda0c)), e.Burst.Color);
        // Explosion.Fire (0x800174f8): the flames it asks Explosion.MakeFire for, the thrown fire's leaving and every fire's light.
        var f = e.Flames;
        Assert.Equal((Small(0x800175f0), -Small(0x800175ec)), (f.Ticks, f.PerFrame));
        Assert.Equal((Immediate(0x800175a0, 0x800175a4), Immediate(0x800175a8, 0x800175ac), Immediate(0x800175b0, 0x800175b4)), (f.Spread, f.Rise, f.Drift));
        Assert.Equal(new FloatColor(Single(0x800cdd50), Single(0x800cdd50), 0, Single(0x800cdd50)), f.Color);
        Assert.Equal(new FloatColor(Immediate(0x80017560), 0, 0, 0), f.Fade);
        Assert.Equal(new FloatColor(Immediate(0x8001757c, 0x80017580), Immediate(0x80017584, 0x80017588), 0, 0), f.Warmth);
        Assert.Equal(Immediate(0x80017400, 0x80017404), f.Lift); // Explosion.MakeFire
        Assert.Equal(Single(0x800cdd3c), f.Scale); // Explosion.SpawnFlame
        Assert.Equal((Immediate(0x80017648, 0x8001764c), Immediate(0x8001765c, 0x80017660)), (e.Thrown.Out, e.Thrown.Up));
        var light = e.Fire.Light;
        Assert.Equal((Immediate(0x8001767c), (LightKind)Small(0x8001769c), Single(0x800cdd58)), (light.Radius, light.Kind, light.Period / 60f));
        Assert.Equal((new Rgba((byte)Small(0x80017688), 0, 0, 0), new Rgba((byte)Small(0x80017690), (byte)Small(0x80017690), 0, 0)), (light.From, light.To));
        // Explosion.Burst (0x80016c00): its scale and its light.
        Assert.Equal(Single(0x800cdd24), e.Burst.Scale);
        var burst = e.Burst.Light;
        Assert.Equal((Small(0x80016e14), Immediate(0x80016e18), Single(0x800cdd28)), (e.Burst.LightTicks, burst.Radius, burst.Period / 60f));
        Assert.Equal((LightKind)Small(0x80016e24), burst.Kind);
        Assert.Equal((new Rgba((byte)Small(0x80016ddc), (byte)Small(0x80016de4), 0, 0), default(Rgba)), (burst.From, burst.To));

        // ProcessWeather (0x8001e7c0) and its spawns: where the drops fall, the sizes and fades, and the sky's change.
        var area = Weather.Area;
        Assert.Equal((Single(0x800ce0e4), Single(0x800ce0e8), Single(0x800ce0f0), Single(0x800ce0ec), Single(0x800ce0cc)),
            (area.Spread, area.Ahead, area.Above, area.AboveLess, area.Start));
        Assert.Equal((Immediate(0x8001e498, 0x8001e49c), Immediate(0x8001e2c0, 0x8001e2c4)), (area.Nearest, area.Nearest));
        Assert.Equal(Single(0x800ce098), area.Splashes);
        foreach (var look in new[] { Weather.Rain!, Weather.Snow! })
        {
            Assert.Equal((Single(0x800ce0b0), Single(0x800ce0a0)), (look.Scale, look.Scale));
            Assert.Equal(-Double(0x800ce0c0), look.Fade);
            Assert.Equal(-Double(0x800ce0a8), look.Fade);
            // WeatherParticles.MakeSplash (0x8001e04c).
            Assert.Equal((Immediate(0x8001e058, 0x8001e05c), Immediate(0x8001e0ec), Small(0x8001e120)), (look.SplashLift, look.SplashGrowth, look.SplashLife));
            Assert.Equal(-Immediate(0x8001e108, 0x8001e10c), look.SplashFade);
            Assert.Equal(-Single(0x800ce0c8), look.SplashShrink);
        }
        foreach (var lui in new uint[] { 0x8001e87c, 0x8001e904, 0x8001e954, 0x8000b540 })
            Assert.Equal((float)Weather.SkyChange, Immediate(lui));
    }
}
