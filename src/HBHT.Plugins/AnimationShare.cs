using System.Globalization;

namespace HBHT.Plugins;

/// <summary>
/// A place in an animation as a share of its length, 0 its start and 1 its end, as records say one: when a blow lands (<see cref="Records.EntityBody.Strike"/>), and where a pose starts and stops
/// (<see cref="Records.NpcPose"/>). A share suits every model, whose animations of one kind differ in length.
/// </summary>
public static class AnimationShare
{
    /// <summary>The tick of an animation that a share is, from 1 to its length, as a battle tells the tick a blow lands on.</summary>
    public static int Tick(float share, int length) => Math.Clamp((int)(length * share), 1, Math.Max(1, length));

    /// <summary>The share with the fewest decimals that's a tick of an animation: what a hand on a scrubber means.</summary>
    public static float Of(int tick, int length)
    {
        if (tick <= 1 || length <= 1)
            return 0;
        for (var decimals = 2; decimals < 6; decimals++)
        {
            var one = Math.Pow(10, decimals);
            // The first of so many decimals that isn't short of the tick, which may be past it where the ticks are closer together.
            var share = float.Parse((Math.Ceiling((double)tick / length * one - 1e-9) / one).ToString("0.######", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (share <= 1 && Tick(share, length) == tick)
                return share;
        }
        return Math.Min(1, MathF.BitIncrement((float)tick / length));
    }
}
