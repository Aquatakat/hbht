using System.Numerics;

namespace HBHT.Core.Combat;

/// <summary>
/// Whether one shot can hold beats that play at once (Start Early): the question the composer asks before it lets two actions'
/// results overlap, and before it opens a turn the player plays while an earlier result still plays. The director answers it with
/// the shots it can take (<see cref="BattleDirector"/>); <see cref="SpreadFraming"/> is a simple one for tests.
/// </summary>
/// <remarks>
/// The composer asks only about beats of different actions: an action's own beats play as its parts have them (a Fireball's targets
/// all at once, <see cref="DrawnAction.Parts"/>). It asks on the drawn tick a beat would join others already playing, with each subject where it would be drawn then, so an
/// answer may not depend on what's drawn now; and while it searches for an action's start it asks for every delay it tries, so an
/// answer should be quick, and the same for the same question.
/// </remarks>
public interface IBeatFraming
{
    /// <summary>
    /// Whether one shot can hold every one of <paramref name="beats"/>, each playing on drawn tick <paramref name="drawn"/>, and, if
    /// <paramref name="turn"/> isn't null, the combatant of a turn the player plays standing there, whose turn's camera would have to
    /// keep them in shot as it opens.
    /// </summary>
    bool CanHold(int drawn, IReadOnlyList<FramedBeat> beats, Vector3? turn);

    /// <summary>
    /// The drawn ticks the camera needs, beyond the outcome hold, between the result <paramref name="from"/> striking and another action's
    /// <paramref name="to"/> striking, to fly from the one to the other while the player watches: 0 where one shot features both. Each is
    /// as the recording has it as it strikes. Asked for every start the composer tries, so quick and the same for the same question.
    /// </summary>
    int Travel(FramedBeat from, FramedBeat to);
}

/// <summary>A beat as a shot would hold it on a drawn tick: the tick of its own it's drawn at then, and where its bodies are drawn.</summary>
/// <param name="Beat">The beat.</param>
/// <param name="Tick">The tick of the recording it's drawn at, from its strike (<see cref="Beat.From"/>) to its end.</param>
/// <param name="Subject">Where the body it lands on is drawn: its sphere's centre, as the recording had it at <paramref name="Tick"/>.</param>
/// <param name="Source">Where its action's combatant is drawn then, or null for none or one not on the field.</param>
public readonly record struct FramedBeat(Beat Beat, int Tick, Vector3 Subject, Vector3? Source);

/// <summary>
/// A simple framing for tests (Start Early): beats share a shot if their subjects, and the player's combatant if a turn is
/// asked about, all lie within <see cref="Spread"/> of one another across the ground. The sources aren't held: a ranged attacker can
/// be far from what it hits.
/// </summary>
public sealed class SpreadFraming(float spread = SpreadFraming.DefaultSpread) : IBeatFraming
{
    /// <summary>How far apart, across the ground, its shot holds subjects by default: about a dozen bodies' widths.</summary>
    public const float DefaultSpread = 6;

    /// <summary>How far apart, across the ground, the bodies one shot holds may be.</summary>
    public float Spread { get; } = spread;

    public bool CanHold(int drawn, IReadOnlyList<FramedBeat> beats, Vector3? turn)
    {
        var points = new List<Vector2>(beats.Count + 1);
        foreach (var b in beats)
            points.Add(new Vector2(b.Subject.X, b.Subject.Z));
        if (turn is { } t)
            points.Add(new Vector2(t.X, t.Z));
        for (var i = 0; i < points.Count; i++)
        {
            for (var j = i + 1; j < points.Count; j++)
            {
                if (Vector2.Distance(points[i], points[j]) > Spread)
                    return false;
            }
        }
        return true;
    }

    /// <summary>It has no camera to fly: no travel.</summary>
    public int Travel(FramedBeat from, FramedBeat to) => 0;
}
