using System.Globalization;

namespace HBHT.Core.Cinematics;

/// <summary>How the time someone's way is given goes with how fast they walk and run (<see cref="ShotWalk"/>).</summary>
public enum ShotPace
{
    /// <summary>It's their own walk or run, or near enough.</summary>
    Own,

    /// <summary>They'd have to go slower than they walk.</summary>
    Slow,

    /// <summary>It's faster than they walk and slower than they run.</summary>
    Between,

    /// <summary>They'd have to go faster than they run.</summary>
    Fast,
}

/// <summary>A way that someone in a composed shot goes on foot, from one of their marks to the next (docs/systems/editor.md#a-composed-shots-cast).</summary>
/// <param name="From">The tick they set off, and <paramref name="To"/> the one they're there.</param>
/// <param name="Length">How far it is, across the ground.</param>
/// <param name="Rests">At how many of its ends they stand, 0 to 2, where setting off and stopping take a little of the time.</param>
/// <param name="Walk">How far they walk in a second at their own pace, and <paramref name="Run"/> run; 0 for what they can't.</param>
public sealed record ShotWalk(int From, int To, float Length, int Rests, float Walk, float Run)
{
    // How much slower or faster than their own a pace is still as good as that, as their steps are only a little longer or shorter for it.
    private const float Slower = 0.72f, Faster = 1.4f;

    /// <summary>How far they go in a second, once they're under way.</summary>
    public float Pace => Length / Math.Max(1, To - From - Rests * Math.Min(ShotActor.Ease, (To - From) / 4) / 2f) * Cadence.TicksPerSecond;

    /// <summary>Whether they run it, as whichever is nearer.</summary>
    public bool IsRun => Run > 0 && !(Walk > 0 && Pace * Pace <= Walk * Run);

    public ShotPace Fit
    {
        get
        {
            var pace = Pace;
            if (Walk <= 0 && Run <= 0 || Suits(Walk) || Suits(Run))
                return ShotPace.Own;
            return Walk > 0 && pace > Walk && Run > 0 && pace < Run ? ShotPace.Between : pace < (Walk > 0 ? Walk : Run) ? ShotPace.Slow : ShotPace.Fast;

            bool Suits(float own) => own > 0 && pace >= own * Slower && pace <= own * Faster;
        }
    }

    /// <summary>How many ticks it takes them at a pace a second.</summary>
    public int TicksAt(float pace) => TicksFor(Length, pace, Rests);

    /// <summary>How many ticks a way takes at a pace a second, with setting off and stopping.</summary>
    public static int TicksFor(float length, float pace, int rests)
    {
        var steady = length / pace * Cadence.TicksPerSecond;
        // Each takes twice as long as at full pace, for a while or for a quarter of the way if that's less.
        var ticks = steady + rests * ShotActor.Ease / 2f;
        return Math.Max(1, (int)MathF.Round(ticks >= 4 * ShotActor.Ease ? ticks : steady / (1 - rests / 8f)));
    }

    /// <summary>What to say of it: how far and how fast, and where that's neither their walk nor their run, how long those take.</summary>
    /// <param name="name">Whose it is.</param>
    public string Says(string name)
    {
        var way = string.Create(CultureInfo.InvariantCulture, $"{Length:0.#} in {CinematicTimeline.Seconds(To - From)}");
        if (Walk <= 0 && Run <= 0)
            return $"{way}.";
        if (Fit == ShotPace.Own)
            return $"{name} {(IsRun ? "runs" : "walks")} it, {way}.";
        var is_ = Fit switch { ShotPace.Slow => $"slower than {name} {(Walk > 0 ? "walks" : "runs")}", ShotPace.Fast => $"faster than {name} {(Run > 0 ? "runs" : "walks")}", _ => $"between {name}'s walk and run" };
        var own = string.Join(" and ", new[] { Walk > 0 ? $"a walk takes {CinematicTimeline.Seconds(TicksAt(Walk))}" : null, Run > 0 ? $"a run {(Walk > 0 ? "" : "takes ")}{CinematicTimeline.Seconds(TicksAt(Run))}" : null }.OfType<string>());
        return $"{way} is {is_}: {own}.";
    }
}
