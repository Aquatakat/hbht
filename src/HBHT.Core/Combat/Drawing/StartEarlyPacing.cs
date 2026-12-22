namespace HBHT.Core.Combat;

/// <summary>
/// Start Early's pacing (<see cref="BattleComposer"/>): how long a beat lasts at least and at most, and how much room the player's
/// combatant is kept from a body still walking in the drawing before its turn takes the stick.
/// </summary>
public sealed record StartEarlyPacing
{
    /// <summary>The fewest ticks a beat lasts, so a result shows long enough to be seen: half a second.</summary>
    public int BeatLeast { get; init; } = 30;

    /// <summary>The most ticks a beat lasts, however long its reaction: three seconds.</summary>
    public int BeatMost { get; init; } = 180;

    /// <summary>
    /// The outcome hold, the user's choice: the drawn ticks a result is held on the screen once it strikes, a second. Two actions' results
    /// strike at least this far apart, a player's turn opens no sooner after the last result before it, and the director keeps the shot
    /// that showed it strike.
    /// </summary>
    public int OutcomeHold { get; init; } = 60;

    /// <summary>
    /// The fewest drawn ticks a turn held back has its line in the log, three quarters of a second, against the next turn's beginning,
    /// which otherwise comes a tick or two behind it: nothing else says why the turn did nothing.
    /// </summary>
    public int LineLeast { get; init; } = 45;

    /// <summary>
    /// How many drawn ticks past an earlier action's result's hold the composer still asks the framing for the camera's travel from it
    /// (<see cref="IBeatFraming.Travel"/>): no less than the longest travel the framing answers (the director's
    /// <see cref="CameraTuning.TravelMost"/>, 150).
    /// </summary>
    public int TravelReach { get; init; } = 240;

    /// <summary>
    /// How wide an arc about its caster, in degrees, the targets of a spell cast at several at once may spread over and still be faced:
    /// the caster turns to the middle of them. Spread wider, they surround the caster, who casts as they stood
    /// (<see cref="BattleComposer"/>), the user's choice.
    /// </summary>
    public float CastArc { get; init; } = 120;

    /// <summary>How many ticks a beat waits for its body's actor to leave its idle loop before it counts as having no reaction.</summary>
    public int ReactionWait { get; init; } = 12;

    /// <summary>
    /// The room kept between where the player's combatant could have got to and a body still walking in the drawing, beyond both
    /// their radii, as a multiple of the walking body's radius: the bigger the body, the wider its berth.
    /// </summary>
    public float Buffer { get; init; } = 1;

    /// <summary>How many drawn ticks ahead a body's walk is followed for the player's reach, at most.</summary>
    public int ReachTicks { get; init; } = 1200;
}
