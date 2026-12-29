using System.Numerics;
using HBHT.Core.Lights;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

public class LightTests
{
    private static readonly Rgba Red = new(255, 0, 0, 255), Blue = new(0, 0, 255, 255), White = new(200, 200, 200, 255);

    private static PointLight Light(LightKind kind, int period, Rgba? from = null, Rgba? to = null) =>
        new(Vector3.Zero, 5, kind, period, from ?? Red, to ?? Blue);

    [Fact]
    public void AMapLightSitsAtItsChunksOriginPlusItsPosition()
    {
        var o = new LightObject(0, new Vector3(1, 2, 3), 5, null, Red, Blue, LightKind.Static, 0, true, true);
        var light = PointLight.For(o, new Vector3(100, 0, 200));
        Assert.Equal(new Vector3(101, 2, 203), light.Position);
        Assert.True(light.Occludable);
        Assert.True(light.FacesCamera);
    }

    [Fact]
    public void BlendTruncatesTowardTheFirstColour()
    {
        // 255 + (0 − 255) × 0.5 = 127.5, truncated toward zero from the first: 255 − 127 = 128.
        Assert.Equal(new Rgba(128, 0, 127, 255), PointLight.Blend(Red, Blue, 0.5f));
        Assert.Equal(Blue, PointLight.Blend(Red, Blue, 2));
        Assert.Equal(Red, PointLight.Blend(Red, Blue, -1));
    }

    [Fact]
    public void StaticStaysAtItsFirstColour()
    {
        var light = Light(LightKind.Static, 0);
        light.Step(2, new ScriptedRandom());
        Assert.Equal(Red, light.Working);
    }

    [Fact]
    public void AlternateFadesOverSpeedTimes30TicksThenTurnsBack()
    {
        var light = Light(LightKind.Alternate, 60);
        for (var i = 0; i < 15; i++)
            light.Step(1, new ScriptedRandom());
        Assert.Equal(0.5f, light.Phase, 4);
        Assert.Equal(new Rgba(128, 0, 127, 255), light.Working);
        // Past the end, the colours change places, so it fades back from blue.
        for (var i = 0; i < 18; i++)
            light.Step(1, new ScriptedRandom());
        Assert.Equal(0.1f, light.Phase, 3);
        Assert.True(light.Working.B > 200 && light.Working.R < 50);
    }

    [Fact]
    public void SineCyclesOverSpeedTimes60TicksFromHalfWay()
    {
        var light = Light(LightKind.Sine, 30);
        // A cycle is 30 ticks, 12° a tick. Half a cycle in, sin 180° = 0: half way again.
        for (var i = 0; i < 15; i++)
            light.Step(1, new ScriptedRandom());
        Assert.Equal(180, light.Phase, 2);
        Assert.Equal(new Rgba(128, 0, 127, 255), light.Working);
        light = Light(LightKind.Sine, 30);
        light.Step(7, new ScriptedRandom());
        light.Step(1, new ScriptedRandom());
        Assert.Equal(96, light.Phase, 2);
        Assert.InRange(light.Working.B, 253, 255);
    }

    [Fact]
    public void RandomDriftsTowardItsTargetAndDrawsAnotherOnReachingIt()
    {
        var light = Light(LightKind.Random, 60);
        // Starting on its target (0), the first step reaches it and draws the next: half way.
        light.Step(1, new ScriptedRandom(0x8000_0000));
        Assert.Equal(0, light.Phase);
        Assert.Equal(0.5f, light.Target);
        light.Step(6, new ScriptedRandom());
        Assert.Equal(0.1f, light.Phase, 4);
    }

    [Fact]
    public void AFullSceneReplacesItsDimmestLightButNeverTheSun()
    {
        var scene = new SceneLights(SceneLights.ActorMax);
        scene.Add(new Rgba(1, 1, 1, 0), Vector3.UnitY);
        scene.Kept = 1;
        scene.Add(new Rgba(50, 0, 0, 0), Vector3.UnitX);
        // Brighter than the 50: it takes its place. Dimmer than what's there: dropped.
        scene.Add(new Rgba(0, 60, 0, 0), Vector3.UnitZ);
        scene.Add(new Rgba(0, 0, 40, 0), -Vector3.UnitZ);
        var lights = scene.After(scene.Kept);
        Assert.Equal([new DirectionalLight(new Vector3(0, 60, 0) / 255, Vector3.UnitZ)], lights);
    }

    [Fact]
    public void FalloffIsLinearToTheRadiusAndTheLightShinesFromWhereItIs()
    {
        var lights = new WorldLights(new ScriptedRandom()) { Sun = false };
        lights.BeginFrame(1);
        var light = new PointLight(new Vector3(0, 0, 4), 5, LightKind.Static, 0, White, White);
        var scene = new SceneLights(SceneLights.BodyMax);
        lights.AddNear(scene, Vector3.Zero, [(light, true)]);
        // 4 of 5 away: a fifth of its colour, truncated.
        Assert.Equal([new DirectionalLight(new Vector3(40) / 255, Vector3.UnitZ)], scene.After(0));

        var far = new SceneLights(SceneLights.BodyMax);
        lights.AddNear(far, new Vector3(0, 0, -1), [(light, true)]);
        lights.AddNear(far, Vector3.Zero, [(light, false)]);
        Assert.Equal(0, far.Count);
    }

    [Fact]
    public void ALightThatFacesTheCameraShinesFromTheEye()
    {
        var lights = new WorldLights(new ScriptedRandom()) { Eye = new Vector3(-10, 0, 0) };
        lights.BeginFrame(1);
        var scene = new SceneLights(SceneLights.BodyMax);
        lights.AddNear(scene, Vector3.Zero, [(new PointLight(new Vector3(0, 0, 1), 5, LightKind.Static, 0, White, White, facesCamera: true), true)]);
        Assert.Equal(-Vector3.UnitX, scene.After(0)[0].Toward);
    }

    /// <summary>The colour moves on once a frame, and each thing it reaches takes it by its own distance and the fade once, whichever is lit first.</summary>
    [Fact]
    public void EachThingALightReachesIsLitByItsOwnDistance()
    {
        var lights = new WorldLights(new ScriptedRandom()) { Fade = 0.5f };
        var light = new PointLight(Vector3.Zero, 10, LightKind.Static, 0, White, White);
        lights.BeginFrame(1);
        var near = new SceneLights(SceneLights.BodyMax);
        lights.AddNear(near, new Vector3(0, 0, 5), [(light, true)]);
        var far = new SceneLights(SceneLights.BodyMax);
        lights.AddNear(far, new Vector3(0, 0, 9), [(light, true)]);
        // 200 × 0.5 = 100, then × 0.5 = 50; the second its own 200 × 0.1 = 20, then 10.
        Assert.Equal(new Vector3(50) / 255, near.After(0)[0].Colour);
        Assert.Equal(new Vector3(10) / 255, far.After(0)[0].Colour);
    }

    [Fact]
    public void EveryBodyGetsTheLightsItsGridCellLists()
    {
        var near = new LightObject(1, new Vector3(2, 1, 2), 5, null, White, White, LightKind.Static, 0, false) { Cells = [0] };
        var unlisted = new LightObject(2, new Vector3(3, 1, 2), 5, null, White, White, LightKind.Static, 0, false) { Unlisted = true };
        var grid = new ObjectGrid(Vector2.Zero, new Vector2(10, 10), 1, 1);
        var record = TestChunk.Of(Chunk(0, "A01"), [near, unlisted], grid);
        var map = LoadedMap.Activate(record, Worlds.Chunk(0), ItemData.Flags(), new MapObjectMemory(BattleData.Memory), Kinds.Container, ItemData.NewParty(), new Lcg(), new Vector3(100, 0, 0));
        var lights = new WorldLights(new Lcg()) { Sun = true };
        lights.Load(map);
        lights.BeginFrame(1);
        var body = new Vector3(102, 1, 0);
        var first = Assert.Single(lights.ForBody(body, map));
        // Another in the same frame, nearer, is lit the more for it.
        var nearer = Assert.Single(lights.ForBody(new Vector3(102, 1, 1.5f), map));
        Assert.True(nearer.Colour.X > first.Colour.X);
        // An actor gets every light of its chunk, but with the sun only room for one.
        lights.BeginFrame(1);
        Assert.Single(lights.ForActor(body, map));
        lights.Sun = false;
        lights.BeginFrame(1);
        Assert.Equal(2, lights.ForActor(body, map).Count);

        lights.Dynamic.Explosion(body, LookData.Explosion);
        lights.BeginFrame(1);
        Assert.True(lights.ForBody(body, map).Count > 1);
    }

    // Bodies.SetLights: the moon, while it's up, comes after the sun, cyan by the body's tint level, and black at level 0 yet keeping
    // its room, so the explosion's five lights leave two of the four for the rest.
    [Fact]
    public void TheMoonUpTakesARoomAfterTheSunCyanByTheBodysTint()
    {
        var lights = new WorldLights(new Lcg()) { Sun = true, Moon = Vector3.Normalize(new Vector3(0, 1, 1)) };
        var body = new Vector3(0, 1, 0);
        lights.Dynamic.Explosion(body, LookData.Explosion);
        lights.BeginFrame(1);

        var black = lights.ForBody(body, null);
        Assert.Equal(3, black.Count);
        Assert.Equal(Vector3.Zero, black[0].Colour);

        lights.BeginFrame(1);
        var tinted = lights.ForBody(body, null, tint: 1);
        // g = trunc(200 × the moon's height × the fade × the level).
        var g = (int)(200 * MathF.Sqrt(0.5f)) / 255f;
        Assert.Equal(new Vector3(0, g, g), tinted[0].Colour);
        Assert.Equal(lights.Moon, tinted[0].Toward);

        lights.Moon = null;
        lights.BeginFrame(1);
        Assert.Equal(3, lights.ForBody(body, null).Count);
    }

    [Fact]
    public void DynamicLightsGoOutAtTheEndOfTheirLivesAndANewOneTakesTheSlotNumberedByTheCount()
    {
        var dynamic = new DynamicLights();
        dynamic.Explosion(Vector3.Zero, LookData.Explosion);
        Assert.Equal(5, dynamic.Count);
        dynamic.Step(60);
        // The three short fires are out; the long fire and the burst are lit.
        Assert.Equal(2, dynamic.Count);
        var next = dynamic.Add(10, Vector3.One, 1, LightKind.Static, 0, White, White);
        // It goes in slot 2, which was free; one more would go in slot 3, also free, while slot 4 holds the burst.
        Assert.Equal(3, dynamic.Lit.Count());
        dynamic.Step(60);
        // The burst and the new light are out.
        Assert.Equal(1, dynamic.Count);
        Assert.DoesNotContain(next, dynamic.Lit);
        dynamic.Step(480);
        Assert.Equal(0, dynamic.Count);
    }

    [Fact]
    public void TheBurstFadesFromOrangeToNothingOverItsLife()
    {
        var burst = new DynamicLights();
        burst.Explosion(Vector3.Zero, LookData.Explosion);
        var light = burst.Lit.Last();
        for (var i = 0; i < 119; i++)
            light.Step(1, new ScriptedRandom());
        Assert.True(light.Working.R < 5 && light.Working.G < 3);
    }
}
