namespace HBHT.Core.Balance;

/// <summary>A measured number and its standard error.</summary>
public readonly record struct Estimate(double Value, double Error)
{
    /// <summary>How many standard errors wide each side of a 95% interval is.</summary>
    public const double Wide = 1.96;

    /// <summary>
    /// How many standard errors a difference must be to be seen four times in five by a test at 5%: 1.96 and 0.84.
    /// </summary>
    public const double Seen = 2.8;

    /// <summary>Whether zero is outside its 95% interval.</summary>
    public bool Clear => Math.Abs(Value) > Wide * Error;

    /// <summary>
    /// The mean over a fixed set of fights, each counting alike, of each one's mean over its seeds: the fights are the ones wanted, so only
    /// the seeds are chance, and the error is √(Σ var/n) over the number of fights.
    /// </summary>
    /// <param name="fights">Each fight's values, a seed each.</param>
    public static Estimate OfFights(IEnumerable<IReadOnlyList<double>> fights)
    {
        var (sum, error, count) = (0.0, 0.0, 0);
        foreach (var values in fights.Where(v => v.Count > 0))
        {
            sum += values.Average();
            error += Variance(values) / values.Count;
            count++;
        }
        return count == 0 ? default : new(sum / count, Math.Sqrt(error) / count);
    }

    /// <summary>The seeds a fight needs for a difference of <paramref name="change"/> between two variants, played apart, to be seen (<see cref="Seen"/>).</summary>
    public static int SeedsFor(IEnumerable<IReadOnlyList<double>> fights, double change)
    {
        var each = fights.Where(v => v.Count > 1).Select(Variance).ToList();
        return each.Count == 0 || change == 0 ? 0 : (int)Math.Ceiling(Seen * Seen * 2 * each.Sum() / ((double)each.Count * each.Count) / (change * change));
    }

    /// <summary>
    /// A share of turns, with the battle as what's drawn, since a battle's turns go together: the share of all the turns, and its error by
    /// how each battle's part strays from it.
    /// </summary>
    public static Estimate Share(IReadOnlyList<(int Part, int Whole)> battles)
    {
        var whole = battles.Sum(b => (double)b.Whole);
        if (whole == 0)
            return default;
        var share = battles.Sum(b => (double)b.Part) / whole;
        return new(share, Math.Sqrt(battles.Sum(b => Square(b.Part - share * b.Whole))) / whole);
    }

    private static double Square(double x) => x * x;

    private static double Variance(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
            return 0;
        var mean = values.Average();
        return values.Sum(v => Square(v - mean)) / (values.Count - 1);
    }
}
