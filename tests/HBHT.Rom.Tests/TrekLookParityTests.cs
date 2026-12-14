using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Chunks;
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
/// Trek's look by the base plugin's records against the port's code for it before it came out of it, kept here: a trapped
/// container's explosion (docs/systems/map-objects.md#containers) by the explosion record against <see cref="OldExplosion"/>, rain and
/// snow by the weather record's area and looks (docs/systems/weather.md#rain-and-snow) against <see cref="OldWeatherParticles"/>, and
/// the sky's change by the weather record's <c>skyChange</c> against the 600 it was: every particle, emitter and light compared to the
/// bit, tick by tick. And the records' numbers against 1.0's code.
/// </summary>
public sealed class TrekLookParityTests(Na10Import fixture)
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

    [Fact]
    public void ExplosionsAreTheOldCodesToTheBit()
    {
        var look = Explosion;
        var random = new Random(5101);
        var seen = new HashSet<string>();
        for (var run = 0; run < 60; run++)
        {
            // Some pools too small for all five emitters or all their particles, and some lights already lit.
            var (particles, emitters) = run % 4 == 3 ? (random.Next(20, 120), random.Next(1, 5)) : (ParticleHead.DefaultMaxParticles, ParticleHead.MaxEmitters);
            var seed = random.Next();
            var (now, old) = (new ParticleHead(new Lcg((uint)run), particles, emitterCapacity: emitters), new ParticleHead(new Lcg((uint)run), particles, emitterCapacity: emitters));
            var world = Worlds.Ledge(random.Next(-3, 4), 1);
            (now.World, old.World) = (world, world);
            var (nowLights, oldLights) = (new DynamicLights(), new DynamicLights());
            var lit = run % 5 == 4 ? random.Next(1, 16) : 0;
            for (var i = 0; i < lit; i++)
            {
                nowLights.Add(100 + i, Vector3.Zero, 3, LightKind.Static, 1, default, default);
                oldLights.Add(100 + i, Vector3.Zero, 3, LightKind.Static, 1, default, default);
            }
            var at = new Vector3(random.Next(-6, 7) + random.NextSingle(), random.Next(0, 3) * 0.5f, random.Next(-6, 7) + random.NextSingle());
            var withPool = run % 7 != 6;
            HBHT.Core.Particles.Explosion.Start(at, nowLights, withPool ? now : null, look);
            OldExplosion.Start(at, oldLights, withPool ? old : null, look.Texture);
            var (nowFlicker, oldFlicker) = (new Lcg((uint)seed), new Lcg((uint)seed));
            for (var tick = 0; tick < 720; tick++)
            {
                Same(old, now, $"run {run} tick {tick}");
                SameLights(oldLights, nowLights, $"run {run} tick {tick}");
                now.Step();
                old.Step();
                nowLights.Step(1);
                oldLights.Step(1);
                foreach (var light in nowLights.Lit)
                    light.Step(1, nowFlicker);
                foreach (var light in oldLights.Lit)
                    light.Step(1, oldFlicker);
            }
            seen.Add($"pool {withPool} emitters {now.EmittersInUse > 0}");
            seen.Add($"room {particles < ParticleHead.DefaultMaxParticles || emitters < 5}");
        }
        Assert.Contains("pool False emitters False", seen);
        Assert.Contains("room True", seen);
        Assert.Contains("room False", seen);
    }

    [Fact]
    public void RainAndSnowAreTheOldCodesToTheBit()
    {
        var rules = Weather;
        var random = new Random(5102);
        var world = new VisibleWorld();
        world.Add(Worlds.Chunk(0), Worlds.Floor(0, -100, 100, -100, 100).Drawn(), Vector3.Zero);
        world.Add(Worlds.Chunk(1), Worlds.Floor(2, 0, 12, 0, 12).Drawn(), Vector3.Zero);
        world.Add(Worlds.Chunk(2), Worlds.Wall(-4, 5).Drawn(), Vector3.Zero);
        world.Add(Worlds.Chunk(3), Worlds.Floor(1, -20, -8, -20, -8).Drawn(absorbs: true), Vector3.Zero);
        var seen = new HashSet<string>();
        for (var run = 0; run < 24; run++)
        {
            var (nowHead, oldHead) = (new ParticleHead(new Lcg((uint)run), capacity: WeatherParticles.PoolCapacity),
                new ParticleHead(new Lcg((uint)run), capacity: WeatherParticles.PoolCapacity));
            var aim = new Vector3(random.Next(-10, 11), random.Next(0, 4), random.Next(-10, 11));
            var look = Vector2.UnitY;
            var fills = run % 3 == 0;
            var density = new[] { 1, 2.5f, 8, 1.5f }[run % 4];
            var now = new WeatherParticles(nowHead, rules, new Lcg((uint)run + 99), () => aim, () => look, () => world) { FillsAir = fills, Density = density };
            var old = new OldWeatherParticles(oldHead, rules, new Lcg((uint)run + 99), () => aim, () => look, () => world) { FillsAir = fills, Density = density };
            var (nowWeather, oldWeather) = (new Weather(rules), new Weather(rules));
            var falling = run % 2 == 0 ? Precipitation.Rain : Precipitation.Snow;
            var intensity = random.NextSingle();
            nowWeather.Force(WeatherKind.Precipitation, falling, intensity);
            oldWeather.Force(WeatherKind.Precipitation, falling, intensity);
            for (var tick = 0; tick < 1500; tick++)
            {
                if (random.Next(400) == 0)
                {
                    // The weather changes: harder, softer, to the other or to nothing.
                    var next = random.Next(5) switch { 0 => Precipitation.None, 1 => Precipitation.Snow, _ => Precipitation.Rain };
                    var how = random.NextSingle();
                    var kind = next == Precipitation.None ? WeatherKind.Fog : WeatherKind.Precipitation;
                    nowWeather.Force(kind, next, how);
                    oldWeather.Force(kind, next, how);
                }
                var wind = new Vector3(random.NextSingle() - 0.5f, (random.NextSingle() - 0.8f) * 0.1f, random.NextSingle() - 0.5f) * 0.05f;
                (nowWeather.Wind, oldWeather.Wind) = (wind, wind);
                aim += new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 0.3f;
                var turn = random.NextSingle() * 0.1f;
                look = Vector2.Normalize(new Vector2(look.X * MathF.Cos(turn) - look.Y * MathF.Sin(turn), look.X * MathF.Sin(turn) + look.Y * MathF.Cos(turn)));
                var sky = random.Next(300) != 0;
                if (random.Next(500) == 0)
                {
                    nowWeather.Forget(now);
                    oldWeather.Forget(old);
                }
                nowWeather.Draw(sky, emitters: now);
                oldWeather.Draw(sky, emitters: old);
                nowHead.Step();
                oldHead.Step();
                Same(oldHead, nowHead, $"run {run} tick {tick}");
                Assert.Equal((old.DropsMade, old.DropSplashes, old.OwnSplashes), (now.DropsMade, now.DropSplashes, now.OwnSplashes));
                seen.Add($"{nowWeather.Falling} drawn {now.Drops is not null}");
            }
            seen.Add($"splashes {now.DropSplashes > 0} own {now.OwnSplashes > 0}");
        }
        foreach (var expected in new[] { "Rain drawn True", "Snow drawn True", "None drawn False", "splashes True own True", "splashes True own False" })
            Assert.Contains(expected, seen);
    }

    [Fact]
    public void TheSkyChangesAsTheOldCodesSixHundredTicksDid()
    {
        var state = new SkyState(Weather.SkyChange);
        var (day, rain) = (new SkyGradient(new byte[SkyGradient.Columns * SkyGradient.Rows * 4]), new SkyGradient(new byte[SkyGradient.Columns * SkyGradient.Rows * 4]));
        state.Choose(day, drawn: true);
        var random = new Random(5103);
        var (change, changing, current, next) = (0f, false, day, day);
        for (var tick = 0; tick < 20000; tick++)
        {
            if (random.Next(500) == 0)
            {
                // A choice, as the weather or a chunk makes one: the old code's, by its 600.
                var to = random.Next(2) == 0 ? day : rain;
                state.Choose(to, drawn: true);
                (change, changing) = (0, false);
                if (to != current)
                    (next, changing) = (to, true);
            }
            var ticks = random.Next(1, 4);
            state.Step(ticks);
            if (changing)
            {
                change += ticks / (float)600;
                if (change >= 1)
                    (current, change, changing) = (next, 0, false);
            }
            Assert.Equal((BitConverter.SingleToInt32Bits(change), changing, current), (BitConverter.SingleToInt32Bits(state.Change), state.Changing, state.Current));
        }
    }

    private static void Same(ParticleHead old, ParticleHead now, string at)
    {
        Assert.True(Snapshot(old).SequenceEqual(Snapshot(now)), $"{at}: the particles differ");
        Assert.True(old.Sprites.SequenceEqual(now.Sprites), $"{at}: the sprites differ");
    }

    private static List<int> Snapshot(ParticleHead head)
    {
        var bits = new List<int>();
        void F(float f) => bits.Add(BitConverter.SingleToInt32Bits(f));
        void V(Vector3 v) { F(v.X); F(v.Y); F(v.Z); }
        void V4(Vector4 v) { F(v.X); F(v.Y); F(v.Z); F(v.W); }
        for (var id = 0; id < head.Capacity; id++)
        {
            ref var p = ref head[id];
            bits.AddRange([p.Life, p.Target, p.Next, p.Previous, (int)p.Flags]);
            V(p.Position);
            V(p.Velocity);
            F(p.Scale.X);
            F(p.Scale.Y);
            V4(p.Color);
            V4(p.Vector);
            F(p.Orientation.X);
            F(p.Orientation.Y);
            F(p.Orientation.Z);
            F(p.Orientation.W);
            V4(p.Data);
        }
        foreach (var e in head.Emitters)
        {
            bits.AddRange([(int)e.Flags, e.Life, e.Delay, e.Interval, e.Counter, e.SpawnTicks, e.Head, e.Texture?.GetHashCode() ?? 0]);
            F(e.Floor);
            V(e.Position);
            V(e.TargetPosition);
            V(e.Direction);
            if (e.Sphere is { } s)
            {
                F(s.Radius);
                V(s.Position);
                V(s.Velocity);
                V(s.Gravity);
            }
        }
        return bits;
    }

    private static void SameLights(DynamicLights old, DynamicLights now, string at)
    {
        static string Of(PointLight l) =>
            $"{l.Position} {l.Radius} {l.Kind} {l.Speed} {l.Working} {BitConverter.SingleToInt32Bits(l.Phase)} {BitConverter.SingleToInt32Bits(l.Target)}";
        Assert.Equal(old.Count, now.Count);
        Assert.True(old.Lit.Select(Of).SequenceEqual(now.Lit.Select(Of)), $"{at}: the lights differ");
    }

    /// <summary>The lights the old explosion asked <see cref="DynamicLights"/> for, before they came out onto the explosion record.</summary>
    private static class OldLights
    {
        public static void Explosion(DynamicLights lights, Vector3 at)
        {
            FireLight(lights, at, 600);
            for (var i = 0; i < 3; i++)
                FireLight(lights, at, 60);
            BurstLight(lights, at);
        }

        public static PointLight? FireLight(DynamicLights lights, Vector3 at, int ticks) =>
            lights.Add(ticks, at, 5, LightKind.Random, 45, new Rgba(0x60, 0, 0, 0), new Rgba(0xFF, 0xFF, 0, 0));

        public static PointLight? BurstLight(DynamicLights lights, Vector3 at) => lights.Add(120, at, 10, LightKind.Alternate, 240, new Rgba(0xFF, 0x80, 0, 0), default);
    }

    // The port's explosion and rain and snow before docs/systems/map-objects.md#containers and docs/systems/weather.md#rain-and-snow, as they were.

    private static class OldExplosion
    {
        public const int FireTicks = 600, ThrownTicks = 60, Thrown = 3;

        public const float FireGrowth = 1, ThrownGrowth = 0.35f;

        public const int FlameTicks = 120, FlamesAFrame = 2;

        public const float FlameScale = 0.1f;

        public const float FlameSpread = 0.05f;

        public const float FlameRise = 0.4f, FlameDrift = 0.0025f;

        public const float FlameLift = 6e-5f;

        public static readonly Vector4 FlameColor = new(1, 1, 0, 1), FlameFade = new(0.5f, 0, 0, 0);

        public static readonly Vector4 FlameWarmth = new(0.2f, 0.1f, 0, 0);

        public const float ThrownRadius = 0.25f, ThrownGravity = 0.006f;

        public const float ThrownOut = 0.036f, ThrownUp = 0.12f;

        public const int BurstCount = 75, BurstTicks = 420;

        public const float BurstScale = 0.25f;

        public const float BurstSlowest = 0.04f, BurstFastest = 0.06f;

        public const float BurstGravity = 0.000857142857f;

        public static readonly Vector4 BurstColor = new(0.35f, 0.3f, 0.25f, 1);

        public static void Start(Vector3 at, DynamicLights lights, ParticleHead? particles, RecordId? texture)
        {
            if (particles is null)
            {
                OldLights.Explosion(lights, at);
                return;
            }
            Fire(particles, lights, at, FireGrowth, FireTicks, thrown: false, texture);
            for (var i = 0; i < Thrown; i++)
                Fire(particles, lights, at, ThrownGrowth, ThrownTicks, thrown: true, texture);
            Burst(particles, lights, at, texture);
        }

        public static Emitter? Fire(ParticleHead head, DynamicLights lights, Vector3 at, float growth, int ticks, bool thrown, RecordId? texture)
        {
            var fire = new Flames();
            if (head.AllocEmitter(ticks, texture, -FlamesAFrame, spawn: fire.Spawn) is not { } e)
                return null;
            e.Position = at;
            ref var h = ref head[e.Head];
            h.Flags |= ParticleFlags.AddVelocity;
            h.Vector = new Vector4(0, FlameLift, 0, 1);
            var grow = head.AllocModifier(e, ticks);
            head[grow].Flags |= ParticleFlags.AddScale;
            var g = growth / FlameTicks;
            head[grow].Vector = new Vector4(g, g, g, 0);
            var fade = head.AllocModifier(e, ticks);
            head[fade].Flags |= ParticleFlags.AddColor;
            head[fade].Vector = (FlameColor - FlameFade) * (float)(-1.0 / FlameTicks);
            if (thrown)
            {
                e.Flags |= EmitterFlags.Moves;
                var away = ParticleHead.Direction2(head.Random, ThrownOut);
                e.Sphere = new CollisionSphere
                {
                    Radius = ThrownRadius,
                    Gravity = new Vector3(0, -ThrownGravity, 0),
                    Position = at,
                    Velocity = new Vector3(away.X, ThrownUp, away.Y),
                };
            }
            fire.Light = OldLights.FireLight(lights, at, ticks);
            fire.Lights = lights;
            return e;
        }

        public static Emitter? Burst(ParticleHead head, DynamicLights lights, Vector3 at, RecordId? texture)
        {
            if (head.AllocEmitter(BurstTicks, texture, 0) is not { } e)
                return null;
            e.Position = at;
            e.Floor = at.Y;
            e.Flags |= EmitterFlags.Bounces;
            ref var h = ref head[e.Head];
            h.Flags |= ParticleFlags.AddVelocity;
            h.Vector = new Vector4(0, -BurstGravity, 0, 1);
            var fade = head.AllocModifier(e, BurstTicks);
            head[fade].Flags |= ParticleFlags.AddColor;
            head[fade].Vector = -BurstColor * (1f / (BurstTicks - 1));
            for (var i = 0; i < BurstCount; i++)
            {
                var id = head.AllocParticle(e, BurstTicks);
                ref var p = ref head[id];
                p.Scale = new Vector2(BurstScale, BurstScale);
                p.Position = at;
                p.Color = BurstColor;
                p.Velocity = head.Direction(head.FloatRange(BurstSlowest, BurstFastest));
            }
            OldLights.BurstLight(lights, at);
            return e;
        }

        private sealed class Flames
        {
            public PointLight? Light;
            public DynamicLights? Lights;

            public void Spawn(ParticleHead head, Emitter e)
            {
                var id = head.AllocParticle(e, FlameTicks);
                ref var p = ref head[id];
                p.Scale = new Vector2(FlameScale, FlameScale);
                var from = e.Flags.HasFlag(EmitterFlags.Moves) && e.Sphere is { } sphere ? sphere.Position : e.Position;
                if (Light is not null)
                {
                    if (Lights!.IsLit(Light))
                        Light.Position = from;
                    else
                        Light = null;
                }
                var random = head.Random;
                var spread = ParticleHead.Direction2(random, random.Float(FlameSpread));
                p.Position = from + new Vector3(spread.X, 0, spread.Y);
                var drift = ParticleHead.Direction2(random, random.Float(FlameDrift));
                var rise = random.Float(FlameRise / FlameTicks);
                p.Velocity = new Vector3(drift.X, rise, drift.Y);
                p.Color = FlameColor;
                p.Vector = new Vector4(random.Float(FlameWarmth.X / FlameTicks), random.Float(FlameWarmth.Y / FlameTicks),
                    random.Float(FlameWarmth.Z / FlameTicks), random.Float(FlameWarmth.W / FlameTicks));
                p.Target = p.Id;
                p.Flags |= ParticleFlags.AddColor;
            }
        }
    }

    private sealed class OldWeatherParticles : IPrecipitationEmitters
    {

        public const float Spread = 20;

        public const float Ahead = 5;

        public const float Above = 7, AboveLess = 2;

        public const int StartLife = 60, KeptLife = 300;

        public const float DropScale = 0.25f;

        public const float NearestSpawn = 0.01f;

        public const float SplashSlope = 0.5f;

        public const double Fade = 0.75;

        public const float NowhereY = -1000, FarSquared = 100000;

        public const float LandingReach = 5;

        public const float SplashLift = 0.05f;

        public const float SplashGrowth = 3;

        public const int SplashLife = 120;

        public const float SplashShrink = -1f / 120;

        public const float AmbientShare = 0.5f, AmbientReach = 50;

        public const float SplashCap = 1.5f;

        public const int OriginalPool = ParticleHead.DefaultMaxParticles;

        public const int MaxDensity = 8;

        public const int PoolCapacity = OriginalPool * MaxDensity;

        private readonly ParticleHead _head;
        private readonly IRandom _random;
        private readonly WeatherRecord _rules;
        private readonly Func<Vector3> _aim;
        private readonly Func<Vector2> _look;
        private readonly Func<VisibleWorld?> _world;
        private readonly Func<ChunkKey?> _part;
        private readonly List<Pair> _pairs = [];
        private float _density = 1;

        public OldWeatherParticles(ParticleHead head, WeatherRecord rules, IRandom random, Func<Vector3> aim, Func<Vector2> look,
            Func<VisibleWorld?> world, Func<ChunkKey?>? part = null)
        {
            _head = head;
            _rules = rules;
            _random = random;
            _aim = aim;
            _look = look;
            _world = world;
            _part = part ?? (() => null);
        }

        public float Density
        {
            get => _density;
            set
            {
                _density = Math.Max(value, 0);
                _head.MaxParticles = (int)(OriginalPool * Math.Max(_density, 1));
            }
        }

        public long DropsMade { get; private set; }

        public long DropSplashes { get; private set; }

        public long OwnSplashes { get; private set; }

        public float SplashShare => _density > SplashCap ? SplashCap / _density : 1;

        public Emitter? Drops => Current?.Drops;

        public Emitter? Splashes => Current?.Splashes;

        private Pair? Current { get; set; }

        public bool Make(Precipitation falling)
        {
            if (Look(_rules, falling) is not { } look)
            {
                Current = null;
                return true;
            }
            Current = Make(look);
            return Current is not null;
        }

        public void Steer(Precipitation falling, float intensity, Vector3 wind)
        {
            if (Current is not { } pair || !pair.Ours())
                return;
            var look = _look();
            pair.Spread = Spread;
            pair.Offset = new Vector3(look.X * Ahead, Above - (intensity - AboveLess), look.Y * Ahead);
            var rules = pair.Look;
            ref var head = ref _head[pair.Drops.Head];
            var y = (float)(wind.Y - ((double)intensity * rules.FallPerIntensity + rules.Fall));
            head.Vector = new Vector4(wind.X, y, wind.Z, head.Vector.W);
            var interval = (short)(int)(rules.Interval + intensity * rules.IntervalPerIntensity);
            pair.Drops.Interval = interval;
            pair.Life = (short)(int)(rules.Life + intensity * rules.LifePerIntensity);
            if (rules.Splashes && pair.Splashes is { } splashes)
                splashes.Interval = (short)(interval - rules.SplashesSooner);
        }

        public bool FillsAir { get; set; } = true;

        public void FillAir()
        {
            if (!FillsAir || Current is not { } pair || !pair.Ours())
                return;
            var splashes = pair.OwnsSplashes() ? pair.Splashes : null;
            for (var ticks = 0; ticks < pair.Life; ticks += Cadence.FrameTicks)
            {
                Keep();
                _head.Frame(Cadence.FrameTicks, e => e == pair.Drops || e == splashes);
            }
            Keep();
        }

        public void Keep()
        {
            if (Current is not { } pair || !pair.Ours())
                return;
            pair.Drops.Life = KeptLife;
            pair.Splashes?.Life = KeptLife;
        }

        public void Forget() => Current = null;

        public void Free()
        {
            if (Current is { } pair)
            {
                if (pair.OwnsSplashes())
                    _head.Free(pair.Splashes!);
                if (pair.Ours())
                    _head.Free(pair.Drops);
            }
            Current = null;
        }

        public void Clear()
        {
            foreach (var pair in _pairs)
            {
                if (pair.OwnsSplashes())
                    _head.Free(pair.Splashes!);
                if (pair.Ours())
                    _head.Free(pair.Drops);
            }
            _pairs.Clear();
            Current = null;
        }

        private static PrecipitationLook? Look(WeatherRecord rules, Precipitation falling) => falling switch
        {
            Precipitation.Rain => rules.Rain,
            Precipitation.Snow => rules.Snow,
            _ => null,
        };

        private Pair? Make(PrecipitationLook look)
        {
            _pairs.RemoveAll(p => !p.Ours());
            var pair = new Pair(this, look);
            if (_head.AllocEmitter(StartLife, look.Splash, 0, spawn: look.Splashes ? pair.SpawnSplashes : null) is not { } splashes)
                return null;
            splashes.SpawnTicks = Cadence.PrecipitationFrameTicks;
            ref var a = ref _head[splashes.Head];
            a.Vector = new Vector4(SplashShrink, SplashShrink, SplashShrink, 0);
            a.Flags |= ParticleFlags.AddScale;
            if (_head.AllocEmitter(StartLife, look.Drop, 0, spawn: pair.SpawnDrops, step: pair.Land) is not { } drops)
            {
                _head.Free(splashes);
                return null;
            }
            drops.SpawnTicks = Cadence.PrecipitationFrameTicks;
            _head[drops.Head].Flags |= ParticleFlags.AddPosition;
            (pair.Drops, pair.Splashes) = (drops, splashes);
            _pairs.Add(pair);
            return pair;
        }

        private sealed class Pair
        {
            private readonly OldWeatherParticles _owner;
            private float _dropCarry, _splashCarry, _landCarry;

            public Pair(OldWeatherParticles owner, PrecipitationLook look)
            {
                _owner = owner;
                Look = look;
                Color = new Vector4(look.Color.R, look.Color.G, look.Color.B, look.Color.A);
                SpawnDrops = (_, _) => Spawn(ref _dropCarry, _owner._density, SpawnDrop);
                SpawnSplashes = (_, _) => Spawn(ref _splashCarry, Math.Min(_owner._density, SplashCap), SpawnSplash);
                Land = DropStep;
            }

            public PrecipitationLook Look { get; }

            public Emitter Drops = null!;

            public Emitter? Splashes;

            public Vector3 Offset = new(0, Above, 0);

            public Vector4 Color;

            public float Spread = OldWeatherParticles.Spread;

            public short Life;

            public readonly EmitterCallback SpawnDrops, SpawnSplashes;
            public readonly ParticleCallback Land;

            public bool Ours() => Drops is not null && Drops.InUse && Drops.Spawn == SpawnDrops;

            public bool OwnsSplashes() => Splashes is { InUse: true } a && a.Step is null && (a.Spawn is null || a.Spawn == SpawnSplashes) && Ours();

            private ParticleHead Head => _owner._head;

            private static void Spawn(ref float carry, float density, Action one)
            {
                carry += density;
                for (; carry >= 1; carry--)
                    one();
            }

            private void SpawnDrop()
            {
                var head = Head;
                var id = head.AllocParticle(Drops, Life);
                ref var p = ref head[id];
                p.Scale = new Vector2(DropScale, DropScale);
                var reach = _owner._random.Between(NearestSpawn, Spread);
                var d = ParticleHead.Direction2(_owner._random, reach);
                var aim = _owner._aim();
                p.Position = new Vector3(aim.X + Offset.X + d.X, aim.Y + Offset.Y, aim.Z + Offset.Z + d.Y);
                var fall = head[Drops.Head].Vector;
                var end = new Vector3(fall.X, fall.Y, fall.Z) * Life + p.Position;
                p.Data = _owner._world() is { } world && world.Raycast(p.Position, end, out var hit, out _, out _, _owner._part())
                    ? new Vector4(hit, FarSquared)
                    : new Vector4(0, NowhereY, 0, FarSquared);
                p.Color = Color;
                p.Flags |= ParticleFlags.AddColor;
                p.Vector = p.Color * (float)(-Fade / Life);
                _owner.DropsMade++;
            }

            private void DropStep(ParticleHead head, Emitter e, ref Particle p)
            {
                var d = p.Position - new Vector3(p.Data.X, p.Data.Y, p.Data.Z);
                var squared = d.X * d.X + d.Y * d.Y + d.Z * d.Z;
                if (squared < p.Data.W)
                {
                    p.Data.W = squared;
                    return;
                }
                var fall = head[e.Head].Vector;
                var way = new Vector3(fall.X, fall.Y, fall.Z);
                way = SafeNormalize.Of(way, -Vector3.UnitY);
                if (_owner._world() is not { } world
                    || !world.Raycast(p.Position - way * LandingReach, p.Position + way * LandingReach, out var point, out var normal, out var absorbs, _owner._part())
                    || Splashes is not { } splashes)
                    return;
                if (absorbs || normal.Y < SplashSlope)
                {
                    head.FreeParticle(p.Id);
                    return;
                }
                _landCarry += _owner.SplashShare;
                if (_landCarry < 1)
                {
                    head.FreeParticle(p.Id);
                    return;
                }
                _landCarry--;
                if (!head.MoveParticle(p.Id, splashes))
                    return;
                MakeSplash(ref p, point, normal);
                _owner.DropSplashes++;
            }

            private void SpawnSplash()
            {
                var head = Head;
                var reach = _owner._random.Between(NearestSpawn, Spread * AmbientShare);
                var d = ParticleHead.Direction2(_owner._random, reach);
                var aim = _owner._aim();
                var x = aim.X + Offset.X + d.X;
                var y = aim.Y + Offset.Y;
                var z = aim.Z + Offset.Z + d.Y;
                if (_owner._world() is not { } world
                    || !world.Raycast(new Vector3(x, y + AmbientReach, z), new Vector3(x, y - AmbientReach, z), out var point, out var normal, out var absorbs, _owner._part())
                    || absorbs || normal.Y < SplashSlope)
                    return;
                var id = head.AllocParticle(Splashes!, SplashLife);
                ref var p = ref head[id];
                p.Scale = new Vector2(DropScale, DropScale);
                p.Color = Color;
                p.Flags |= ParticleFlags.AddColor;
                p.Vector = p.Color * (float)(-Fade / Life);
                MakeSplash(ref p, point, normal);
                _owner.OwnSplashes++;
            }

            private static void MakeSplash(ref Particle p, Vector3 point, Vector3 normal)
            {
                p.Flags |= ParticleFlags.OwnOrientation;
                p.Orientation = Quaternion.CreateFromRotationMatrix(Billboard.Align(0, normal with { X = normal.X + 1e-6f }));
                p.Position = point + normal * SplashLift;
                p.Scale *= SplashGrowth;
                p.Vector = p.Color * SplashShrink;
                p.Life = SplashLife;
            }
        }
    }
}
