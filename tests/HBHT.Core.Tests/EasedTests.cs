using HBHT.Core.Cameras;

namespace HBHT.Core.Tests;

/// <summary>The one way a channel of the enhanced trek camera moves (<see cref="Eased"/>): bounded, fading in and out, landing once.</summary>
public class EasedTests
{
    private const float Tick = 1f / 60;

    /// <summary>The yaw's limits trailing a wide stick, the arm's going out and coming in, and the pitch's: the shapes the camera uses.</summary>
    public static TheoryData<float, float, float, float, float> Limits => new()
    {
        { 90, 200, 200, 1500, 0.15f },
        { 2.5f, 5, 5, 60, 0.1f },
        { 12, 80, 80, 1600, 0.05f },
        { 30, 120, 120, 1200, 0.1f },
    };

    /// <summary>What a run of ticks did: the most its speed, acceleration and jerk were, and how far past its goal it went.</summary>
    private readonly record struct Run(float Speed, float Accel, float Brake, float Jerk, float Past, float Rest);

    private static Run Drive(ref Eased g, int ticks, Func<int, float> goal, Func<int, EasedLimits> limits)
    {
        float speed = 0, accel = 0, brake = 0, jerk = 0, past = 0;
        var rest = float.NaN;
        for (var i = 0; i < ticks; i++)
        {
            var (v, a) = (g.V, g.A);
            var to = goal(i);
            var side = MathF.Sign(to - g.X);
            g.Step(to, limits(i));
            speed = MathF.Max(speed, MathF.Abs(g.V));
            var change = (MathF.Abs(g.V) - MathF.Abs(v)) / Tick;
            accel = MathF.Max(accel, change);
            brake = MathF.Max(brake, -change);
            jerk = MathF.Max(jerk, MathF.Abs(g.A - a) / Tick);
            if (side != 0)
                past = MathF.Max(past, side * (g.X - to));
            if (float.IsNaN(rest) && MathF.Abs(g.V) < 1e-3f * limits(i).Speed && MathF.Abs(g.X - to) < 1e-3f * MathF.Max(1, MathF.Abs(to)))
                rest = (i + 1) * Tick;
        }
        return new Run(speed, accel, brake, jerk, past, rest);
    }

    [Theory]
    [MemberData(nameof(Limits))]
    public void AStepIsReachedWithinItsLimitsAndNeverPassed(float speed, float accel, float brake, float jerk, float fade)
    {
        var limits = new EasedLimits(speed, accel, brake, jerk, fade);
        // From a twentieth of a second's travel to four seconds' of it: a nudge, a move that never reaches its speed, a long one.
        foreach (var far in new[] { 0.05f, 0.3f, 1, 4 })
        {
            var goal = speed * far;
            var g = new Eased(0);
            var run = Drive(ref g, 1200, _ => goal, _ => limits);
            Assert.True(run.Speed <= speed * 1.001f, $"{goal}: its speed {run.Speed} is over {speed}");
            Assert.True(run.Accel <= accel * 1.001f + jerk * Tick, $"{goal}: it quickened by {run.Accel}, over {accel}");
            Assert.True(run.Brake <= brake * 1.001f + jerk * Tick, $"{goal}: it slowed by {run.Brake}, over {brake}");
            Assert.True(run.Jerk <= jerk * 1.001f, $"{goal}: its acceleration changed by {run.Jerk} a second, over {jerk}");
            Assert.True(run.Past <= 1e-3f * goal, $"{goal}: it went {run.Past} past its goal");
            Assert.False(float.IsNaN(run.Rest), $"{goal}: it never came to rest on its goal");
        }
    }

    [Fact]
    public void ItFadesInAndFadesOut()
    {
        var limits = new EasedLimits(90, 200, 200, 1500, 0.15f);
        var g = new Eased(0);
        var speeds = new List<float>();
        for (var i = 0; i < 600; i++)
        {
            g.Step(150, limits);
            speeds.Add(g.V);
        }
        // In: the first tick's speed is a jerk's worth, not an accel's.
        Assert.True(speeds[0] <= 1500 * Tick * Tick * 1.01f);
        // Out: over its last ten degrees a second it slows by a small share of the brake, where a ramp runs at the brake into a stop.
        var last = speeds.FindLastIndex(v => v > 10);
        var slowing = (speeds[last] - speeds[last + 6]) / (6 * Tick);
        Assert.InRange(slowing, 1, 60);
        Assert.True(speeds[^1] < 0.05f);
        Assert.Equal(150, g.X, 0.1f);
    }

    [Fact]
    public void ALimitThatDropsSlowsItAtTheBrakeNeverAtOnce()
    {
        var limits = new EasedLimits(90, 200, 200, 1500, 0.15f);
        var g = new Eased(0);
        var run = Drive(ref g, 60, _ => 1000, _ => limits);
        Assert.Equal(90, g.V, 0.5f);
        var before = g.V;
        g.Step(1000, limits with { Speed = 10 });
        // The tick the limit falls, the speed has hardly changed.
        Assert.True(before - g.V <= 1500 * Tick * Tick * 1.01f);
        run = Drive(ref g, 120, _ => 1000, _ => limits with { Speed = 10 });
        Assert.True(run.Brake <= 200 * 1.001f + 1500 * Tick);
        Assert.True(run.Jerk <= 1500 * 1.001f);
        Assert.Equal(10, g.V, 0.5f);
    }

    [Fact]
    public void AGoalThatJumpsToTheOtherSideTurnsItBackWithinTheBrake()
    {
        var limits = new EasedLimits(90, 200, 200, 1500, 0.15f);
        var g = new Eased(0);
        Drive(ref g, 60, _ => 150, _ => limits);
        var run = Drive(ref g, 900, _ => -150, _ => limits);
        Assert.True(run.Brake <= 200 * 1.001f + 1500 * Tick);
        Assert.True(run.Jerk <= 1500 * 1.001f);
        Assert.Equal(-150, g.X, 0.1f);
        Assert.True(MathF.Abs(g.V) < 0.05f);
    }

    [Fact]
    public void ABrakeIsntCarriedIntoARise()
    {
        // An arm rushing in under its quick limits, handed a goal further out and its slow ones: it stops as hard as it was
        // allowed to come in, and then goes out no faster than it's allowed to go out.
        var (inward, outward) = (new EasedLimits(12, 80, 80, 3000, 0.04f), new EasedLimits(2.5f, 5, 5, 20, 0.12f));
        var g = new Eased(4);
        for (var i = 0; i < 12; i++)
            g.Step(1, inward);
        Assert.True(g.V < -6);
        float fastest = 0, quickened = 0;
        for (var i = 0; i < 300; i++)
        {
            var v = g.V;
            g.Step(5, g.V < 0 ? inward : outward);
            fastest = MathF.Max(fastest, g.V);
            if (v >= 0)
                quickened = MathF.Max(quickened, (g.V - v) / Tick);
        }
        Assert.True(fastest <= 2.5f * 1.01f + 80 * Tick, $"it went out at {fastest}");
        Assert.True(quickened <= 5 * 1.01f, $"it quickened outward by {quickened}");
        Assert.Equal(5, g.X, 0.05f);
    }

    [Fact]
    public void AskedForNoSpeedItComesToRestOnce()
    {
        var limits = new EasedLimits(90, 200, 180, 1500, 0.15f);
        var g = new Eased(0) { V = 80 };
        var speeds = new List<float>();
        for (var i = 0; i < 180; i++)
        {
            g.StepSpeed(0, limits);
            speeds.Add(g.V);
        }
        // Its speed only falls, never turning back, and the fall itself eases off toward the end.
        for (var i = 1; i < speeds.Count; i++)
            Assert.True(speeds[i] <= speeds[i - 1] + 1e-4f && speeds[i] >= -1e-3f);
        Assert.True(speeds[^1] < 0.01f);
        // About what the brake alone would take, and the fade's tail more: it doesn't coast.
        Assert.InRange(g.X, 80f * 80 / (2 * 180), 80f * 80 / (2 * 180) + 80 * 0.3f);
    }

    [Fact]
    public void LedByItsGoalsSpeedItRidesAGoalThatGlides()
    {
        var limits = new EasedLimits(30, 120, 120, 1200, 0.1f);
        // A goal that eases 12 across and stops, as the pitch's does when close quarters let go: led, it's on the goal throughout;
        // unled, it trails by what its landing asks for that speed.
        static float Goal(int i) => 12 * Math.Clamp(i / 90f, 0, 1) * Math.Clamp(i / 90f, 0, 1) * (3 - 2 * Math.Clamp(i / 90f, 0, 1));
        var (led, unled) = (new Eased(0), new Eased(0));
        float ledOff = 0, unledOff = 0;
        for (var i = 1; i < 240; i++)
        {
            led.Step(Goal(i), limits, (Goal(i) - Goal(i - 1)) / Tick);
            unled.Step(Goal(i), limits);
            ledOff = MathF.Max(ledOff, MathF.Abs(Goal(i) - led.X));
            unledOff = MathF.Max(unledOff, MathF.Abs(Goal(i) - unled.X));
        }
        // Led, it's off by what its fade lets the goal's slowing get ahead; unled, by what its landing asks for the goal's speed.
        Assert.True(ledOff < 1, $"led, it was {ledOff} off its goal");
        Assert.True(unledOff > 3 * ledOff, $"unled it was {unledOff} off, led {ledOff}");
        Assert.Equal(12, led.X, 0.05f);
        Assert.True(MathF.Abs(led.V) < 0.05f);
    }

    [Fact]
    public void AGoalThatMovesIsFollowedWithoutAStep()
    {
        var limits = new EasedLimits(30, 120, 120, 1200, 0.1f);
        var g = new Eased(0);
        // A goal that ramps, stops and jumps: what the pitch is given as close quarters come and go.
        float Goal(int i) => i < 60 ? i * 0.2f : i < 120 ? 12 : 4;
        var run = Drive(ref g, 400, Goal, _ => limits);
        Assert.True(run.Jerk <= 1200 * 1.001f);
        Assert.True(run.Speed <= 30 * 1.001f);
        Assert.Equal(4, g.X, 0.05f);
    }
}
