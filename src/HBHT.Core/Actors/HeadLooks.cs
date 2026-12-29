using System.Numerics;

namespace HBHT.Core.Actors;

/// <summary>Something a head is told to do, from a tick on.</summary>
/// <param name="Tick">The tick it begins to.</param>
/// <param name="Ticks">How many it takes to come to it, or 0 for at once.</param>
/// <param name="At">Where it's to look on a tick, in its scene's space, or null for no place in particular.</param>
/// <param name="By">How far besides: from the way it looks at that, or from where the animation has it.</param>
/// <param name="EyesOnly">Whether it's for the eyes alone, and the head goes on as it was told before.</param>
public sealed record HeadLook(int Tick, int Ticks, Func<int, Vector3?>? At, HeadTurn By, bool EyesOnly = false)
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
            turn = HeadTurn.Mix(turn, Goal(looks[i], tick, rig, stand), Eased((float)(tick - looks[i].Tick) / Math.Max(1, looks[i].Ticks)));
        }
        return turn;
    }

    /// <summary>A share of the way that sets off slowly and arrives slowly.</summary>
    internal static float Eased(float share) => (1 - MathF.Cos(share * MathF.PI)) / 2;

    // ---- The eyes ----------------------------------------------------------------------------------------------------------

    /// <summary>How long eyes take to come to something, in ticks, however long the head does: a tenth of a second.</summary>
    public const int EyeTicks = 6;

    /// <summary>
    /// What a look has the eyes do. They go where the head's to look, ahead of it, so they're back in the middle as it arrives, but for what's past where the head goes. One that's for them alone and at nothing has them go with the
    /// head again.
    /// </summary>
    /// <param name="head">What the head was told last, or null for nothing.</param>
    public static HeadLook ForEyes(HeadLook look, HeadLook? head)
    {
        var its = look is { EyesOnly: true, IsStop: true } ? (head ?? new HeadLook(0, 0, null, HeadTurn.Ahead)) with { Tick = look.Tick } : look;
        return its with { Ticks = Math.Min(look.Ticks, EyeTicks) };
    }

    /// <summary>Which way someone looks on a tick, with the eyes where their model has any that turn, or null for as their animation has it.</summary>
    /// <param name="heads">What the head's told, and <paramref name="eyes"/> what the eyes are (<see cref="ForEyes"/>), each in the order of their ticks.</param>
    public static Gaze? At(IReadOnlyList<HeadLook> heads, IReadOnlyList<HeadLook> eyes, int tick, HeadRig rig, HeadStand stand)
    {
        var head = At(heads, tick, rig, stand);
        return (rig.HasEyes ? new Gaze(head, Eye(0), Eye(1)) : new Gaze(head)).OrNone;

        EyeTurn Eye(int which)
        {
            var from = eyes.Count - 1;
            while (from >= 0 && tick < eyes[from].Tick + eyes[from].Ticks)
                from--;
            var turn = from < 0 ? default : Goal(eyes[from]);
            for (var i = from + 1; i < eyes.Count && eyes[i].Tick <= tick; i++)
                turn = EyeTurn.Mix(turn, Goal(eyes[i]), Eased((float)(tick - eyes[i].Tick) / Math.Max(1, eyes[i].Ticks)));
            return turn;

            EyeTurn Goal(HeadLook look)
            {
                if (look.At is not null)
                {
                    // Whoever isn't there isn't looked at.
                    if (look.At(tick) is not { } place)
                        return default;
                    var to = rig.EyeToward(stand, head, which, place);
                    return look.EyesOnly ? rig.EyesWithin(new EyeTurn(to.Turn + look.By.Turn, to.Nod + look.By.Nod)) : to;
                }
                if (look.EyesOnly)
                    return rig.EyesWithin(new EyeTurn(look.By.Turn, look.By.Nod));
                var (goal, now) = (HeadLooks.Goal(look, tick, rig, stand), head ?? stand.Own);
                return rig.EyesWithin(new EyeTurn(goal.Turn - now.Turn, goal.Nod - now.Nod));
            }
        }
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
