namespace HBHT.Plugins.Tests;

public sealed class AnimationShareTests
{
    [Theory]
    [InlineData(0, 100, 1)]
    [InlineData(1, 100, 100)]
    [InlineData(0.38f, 101, 38)]
    [InlineData(0.5f, 1, 1)]
    public void AShareIsATick(float share, int length, int tick) => Assert.Equal(tick, AnimationShare.Tick(share, length));

    /// <summary>What's dialled in is the tick that was seen, whatever the animation's length, in as few decimals as tell it from its neighbours.</summary>
    [Fact]
    public void EveryTickHasAShareThatIsIt()
    {
        for (var length = 1; length <= 1500; length++)
        {
            for (var tick = 1; tick <= length; tick++)
            {
                var share = AnimationShare.Of(tick, length);
                Assert.InRange(share, 0, 1);
                Assert.Equal(tick, AnimationShare.Tick(share, length));
            }
        }
        Assert.Equal(0.38f, AnimationShare.Of(38, 101));
        Assert.Equal((0, 1), (AnimationShare.Of(1, 60), AnimationShare.Of(60, 60)));
    }
}
