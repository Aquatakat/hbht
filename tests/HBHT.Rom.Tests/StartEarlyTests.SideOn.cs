using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Trek;

namespace HBHT.Rom.Tests;

/// <summary>
/// Rule 20's follow camera under a side-on walk (docs/systems/battle-camera.md, section 11; the player's notes of Dec 1 on tape
/// 2026-12-01_200839): with the camera at his side and the stick held across the view, the view begins to come round behind him, a
/// little, within the walk's cap and one way only, even after a couple of jinks have bent his course.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>The view's signed turn over the hold's first <paramref name="ticks"/>, degrees.</summary>
    private static float TurnBy(Held h, int ticks) => h.Yaw.Take(ticks).Sum() / 60;

    /// <summary>The radius of his path over the hold, by three points along it: its start, middle and end.</summary>
    private static float Radius(Held h)
    {
        if (h.At is not { Count: > 20 } at)
            return float.NaN;
        var (a, b, c) = (at[0], at[at.Count / 2], at[^1]);
        var cross = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
        return cross < 1e-4f ? float.PositiveInfinity : Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(a, c) / (2 * cross);
    }

    /// <summary>The hold's tick by which the view has turned 2°, or -1.</summary>
    private static int Begins(Held h)
    {
        var sum = 0f;
        for (var i = 0; i < h.Yaw.Count; i++)
            if (MathF.Abs(sum += h.Yaw[i] / 60) >= 2)
                return i;
        return -1;
    }

    private static string Measures(Held h)
    {
        var abs = h.Yaw.Select(MathF.Abs).OrderBy(v => v).ToList();
        return $"{h.Name}: turn at 0.5/1/2/3 s {TurnBy(h, 30):F1}/{TurnBy(h, 60):F1}/{TurnBy(h, 120):F1}/{TurnBy(h, 180):F1}°, peak {h.YawMost:F1}°/s, "
            + $"median {(abs.Count == 0 ? 0 : abs[abs.Count / 2]):F1}°/s, radius {Radius(h):F1}, ticks {h.Yaw.Count}, 2° turned by tick {Begins(h)}, flips {h.YawFlips}";
    }

    [Fact]
    public void ASideOnWalkBringsTheViewRoundALittle()
    {
        var output = TestContext.Current.TestOutputHelper;
        // Two quick jinks, the stick 60° off forward one way then the other for a tenth of a second each, before the side-on hold.
        Func<Run, int, Vector2, Vector2, Func<PlayerInput>> jinksThen(float degrees) => (run, k, s, w) =>
            k <= 75 ? Stick(k <= 15 ? -60 : k <= 30 ? 35 : k <= 45 ? 70 : k <= 60 ? 110 : -145)(run, k, s, w) : Stick(degrees)(run, k, s, w);
        Hold[] holds =
        [
            new("side-on", 180, Stick(90)),
            new("side-on after jinks", 240, jinksThen(-110)),
            new("110° off forward", 150, Stick(110)),
        ];
        var held = HoldTheStick(this, holds);
        foreach (var h in held)
            output?.WriteLine(Measures(h));
        Assert.Equal(holds.Length, held.Count);
        var by = held.ToDictionary(h => h.Name);
        var walk = by["side-on after jinks"] is var j ? j with { Name = "its side-on walk", Yaw = j.Yaw.Skip(75).ToList(), At = j.At?.Skip(75).ToList() } : null!;
        var most = CameraTuning.Default.WalkTurnMost + 1;
        // Each side-on walk turns the view one way, within the walk's cap.
        foreach (var h in new[] { by["side-on"], by["110° off forward"], walk })
            Assert.True(h.YawFlips == 0 && h.YawMost <= most, Measures(h));
        // From standing, side-on or 110° off forward, the view comes round from its first third of a second, as before.
        Assert.True(Begins(by["side-on"]) <= 25 && Begins(by["110° off forward"]) <= 25, $"{Measures(by["side-on"])}; {Measures(by["110° off forward"])}");
        // After a wander that came near full circle (note 1's 1200 to 1275), the side-on walk's course still remembers it, and the view
        // used to sit still for most of a second: 2° turned by its 52nd tick and 5° by a second, 57° in all, under a FollowDestinationCircle
        // of 0.4. At 0.35 the view's turn before the walk fades out and the walk's fades in: 2° by its 51st tick and 5.9° by a second,
        // 57° in all.
        Assert.True(Begins(walk) is >= 0 and <= 51 && MathF.Abs(TurnBy(walk, 60)) >= 5.5f, Measures(walk));
    }
}
