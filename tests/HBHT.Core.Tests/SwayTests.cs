using System.Numerics;
using HBHT.Core.Actors;

namespace HBHT.Core.Tests;

/// <summary>How what hangs from a hand sways (docs/systems/items.md#what-hangs).</summary>
public sealed class SwayTests
{
    private static Vector3 Foot(Quaternion turn) => Vector3.Transform(-Vector3.UnitY, turn);

    [Fact]
    public void ItHangsStraightFromAHandThatKeepsStillOrGoesEvenly()
    {
        var sway = new Sway();
        for (var i = 0; i < 60; i++)
            Assert.Equal(Quaternion.Identity, sway.Step(new Vector3(3, i * 0.01f, 5)));
        var even = Quaternion.Identity;
        for (var i = 0; i < 600; i++)
            even = sway.Step(new Vector3(3 + i * 0.02f, 0, 5));
        Assert.InRange(Foot(even).Y, -1, -0.9999f);
    }

    [Fact]
    public void ItLagsAsTheHandSetsOffAndSwingsOnAsItStopsAndComesToRest()
    {
        var sway = new Sway();
        sway.Step(Vector3.Zero);
        Assert.True(Foot(sway.Step(new Vector3(0, 0, 0.03f))).Z < 0);
        var at = 0.03f;
        for (var i = 0; i < 600; i++)
            sway.Step(new Vector3(0, 0, at += 0.03f));
        Assert.True(Foot(sway.Step(new Vector3(0, 0, at))).Z > 0);
        for (var i = 0; i < 600; i++)
            sway.Step(new Vector3(0, 0, at));
        Assert.InRange(Foot(sway.Step(new Vector3(0, 0, at))).Y, -1, -0.99999f);
    }

    [Fact]
    public void ItNeverSwingsFarAndDoesntMindBeingPutElsewhere()
    {
        var sway = new Sway();
        for (var i = 0; i < 600; i++)
            Assert.True(Foot(sway.Step(new Vector3(0.4f * MathF.Sin(i * 0.15f), 0, 0))).Y <= -MathF.Cos(12.1f * MathF.PI / 180));
        Assert.Equal(Quaternion.Identity, sway.Step(new Vector3(50, 0, 0)));
    }
}
