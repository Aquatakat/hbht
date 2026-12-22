using HBHT.Core.Balance;

namespace HBHT.Core.Tests;

public class EstimateTests
{
    [Fact]
    public void FightsCountAlikeAndOnlyTheirSeedsAreChance()
    {
        // Means 1 and 5; variances 2 over 2 seeds and 0: √(2/2) over 2 fights.
        var e = Estimate.OfFights([[0, 2], [5, 5, 5, 5]]);
        Assert.Equal(3, e.Value, 9);
        Assert.Equal(0.5, e.Error, 9);
    }

    [Fact]
    public void SeedsForAChange()
    {
        // One fight of variance 1/3: 2.8² × 2 × (1/3) / 0.5² = 20.9.
        Assert.Equal(21, Estimate.SeedsFor([[0, 1, 0, 1]], 0.5));
    }

    [Fact]
    public void AShareGoesByItsBattles()
    {
        var e = Estimate.Share([(1, 2), (3, 6)]);
        Assert.Equal((0.5, 0), (e.Value, e.Error));
        e = Estimate.Share([(0, 5), (5, 5)]);
        Assert.Equal(0.5, e.Value, 9);
        Assert.Equal(Math.Sqrt(12.5) / 10, e.Error, 9);
    }
}
