using System.Numerics;

namespace HBHT.Core.Actors;

/// <summary>Something a head is told to do, from a tick on.</summary>
/// <param name="Tick">The tick it begins to.</param>
/// <param name="Ticks">How many it takes to come to it, or 0 for at once.</param>
/// <param name="At">Where it's to look on a tick, in its scene's space, or null for no place in particular.</param>
/// <param name="By">How far besides: from the way it looks at that, or from where the animation has it.</param>
public sealed record HeadLook(int Tick, int Ticks, Func<int, Vector3?>? At, HeadTurn By)
{
    /// <summary>Whether it's told to look at nothing, and be as its animation has it again.</summary>
    public bool IsStop => At is null && By == HeadTurn.Ahead;
}

/// <summary>
/// What a head has been told to do so far. Which way it is on a tick comes of the ticks alone, and not of what it was on the one before, so that a composed shot is the same on a tick whichever was shown before it. One look eases
/// into the next even where that one was still being come to, and what's looked at is followed all along.
/// </summary>
public static class HeadLooks
{
    /// <summary>How long a head takes to come to something where nobody says, in ticks: a third of a second.</summary>
    public const int UsualTicks = 20;

    /// <summary>Which way a head is on a tick, or null for as its animation has it.</summary>
    /// <param name="looks">What it's told, in the order of their ticks.</param>
    public static HeadTurn? At(IReadOnlyList<HeadLook> looks, int tick, HeadRig rig, HeadStand stand)
    {
        var from = looks.Count - 1;
        while (from >= 0 && tick < looks[from].Tick + looks[from].Ticks)
            from--;
        // Nothing has been come to, or a stop was the last that was, and nothing's begun since.
        if ((from < 0 || looks[from].IsStop) && (from + 1 >= looks.Count || looks[from + 1].Tick > tick))
            return null;
        var turn = from < 0 ? stand.Own : Goal(looks[from], tick, rig, stand);
        for (var i = from + 1; i < looks.Count && looks[i].Tick <= tick; i++)
        {
            var share = (float)(tick - looks[i].Tick) / Math.Max(1, looks[i].Ticks);
            turn = HeadTurn.Mix(turn, Goal(looks[i], tick, rig, stand), (1 - MathF.Cos(share * MathF.PI)) / 2);
        }
        return turn;
    }

    /// <summary>What a look comes to: where it's to be once it has been come to, as things are on a tick.</summary>
    public static HeadTurn Goal(HeadLook look, int tick, HeadRig rig, HeadStand stand)
    {
        if (look.IsStop)
            return stand.Own;
        var to = look.At?.Invoke(tick) is { } place ? rig.Toward(stand, place) : stand.Own;
        return look.By == HeadTurn.Ahead ? to : rig.Within(stand, to + look.By);
    }
}
