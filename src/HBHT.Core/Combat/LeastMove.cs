using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// The least move that serves (docs/systems/cameras.md, the restructure's principle 4): from a view, the yaw turned either way in 5°
/// steps and the pitch raised in 4° steps, the shot each gives tried in order of the move's size, the least that serves taken. The
/// size of a move is its turn plus its change of pitch, radians (<see cref="Size"/>). A melee aim's entry (<c>EnhancedCamera.BlowAim</c>)
/// and the keeper's unblocking rung (<c>BattleDirector</c>'s ladder) both search by it; it's the seed of the restructure's solver (step 7).
/// </summary>
public static class LeastMove
{
    /// <summary>The steps it searches by: 5° of yaw, 4° of rise.</summary>
    public static readonly float YawStep = 5 * MathF.PI / 180, RiseStep = 4 * MathF.PI / 180;

    /// <summary>A move's size: the turn plus the change of pitch, radians.</summary>
    public static float Size(Shot from, Shot to) => MathF.Abs(Shot.Wrap(to.Yaw - from.Yaw)) + MathF.Abs(to.Pitch - from.Pitch);

    /// <summary>
    /// The least move from <paramref name="yaw"/> and <paramref name="viewPitch"/> that <paramref name="serves"/>: turned by
    /// <paramref name="least"/> to <paramref name="most"/> either way, from the way <paramref name="toward"/> first (1 or -1), at
    /// <paramref name="pitch"/> raised by up to <paramref name="rise"/> and no higher than <paramref name="pitchMost"/>; the way toward
    /// preferred by <paramref name="prefer"/>. Only moves smaller than <paramref name="bound"/> are taken. Null where none serves.
    /// </summary>
    /// <param name="shape">The shot at a yaw and pitch.</param>
    public static (Shot Shot, float Cost)? Search(float yaw, float viewPitch, float pitch, float least, float most, float rise, float pitchMost,
        Func<float, float, Shot> shape, Func<Shot, bool> serves, int toward = 1, float prefer = 0, float bound = float.PositiveInfinity)
    {
        (Shot, float)? found = null;
        var best = bound;
        for (var by = least; by <= most + 1e-4f && by < best + prefer; by += YawStep)
        {
            foreach (var way in (int[])[toward, -toward])
            {
                if (by == 0 && way != toward)
                    continue;
                for (var up = 0f; up <= rise + 1e-4f; up += RiseStep)
                {
                    var p = MathF.Min(pitch + up, pitchMost);
                    var cost = by + MathF.Abs(p - viewPitch) + (way == toward ? -prefer : 0);
                    if (cost >= best)
                        continue;
                    var k = shape(Shot.Wrap(yaw + way * by), p);
                    if (serves(k))
                        (found, best) = ((k, cost), cost);
                }
            }
        }
        return found;
    }
}
