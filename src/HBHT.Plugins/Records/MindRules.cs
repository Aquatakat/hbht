namespace HBHT.Plugins.Records;

/// <summary>
/// How a combatant thinks under the Enhanced battle AI (docs/systems/combat-minds.md#the-levers), an AI record's optional
/// <see cref="AiRecord.Mind"/>: the port's own numbers, which the original has nothing of and the importer writes nothing for. Left out,
/// or with fields left out, they're the defaults here. Harm is counted in lives: 1 is all of someone's hit points. Resolve and what a
/// plan asks of it are on one scale, where 1 is as steady as an ordinary enemy gets.
/// </summary>
/// <param name="Dull">The base Intelligence at and below which a combatant is as dull as they come.</param>
/// <param name="Clever">The base Intelligence at and above which it's as clever as they come.</param>
/// <param name="Resolve">The resolve of one with no morale at all.</param>
/// <param name="ResolvePerMorale">What each point of its morale adds to that.</param>
/// <param name="Exposure">What a plan asks of its resolve for each life's worth of harm it lays it open to: higher, and enemies hold back more.</param>
/// <param name="Unsteady">What a shot or a cast asks of its resolve besides, after a whole stride's walk, and a blow the less the stronger it is: higher, and one made to move more often only takes its aim.</param>
/// <param name="Crowd">What a blow at someone asks besides for each friend already at them, and a shot twice over: higher, and fewer go for the same one at once.</param>
/// <param name="Spent">What a harmful spell asks besides on the turn after another, and a shot after another by the share of its range it is: higher, and casters and far-off archers more often draw breath between them.</param>
/// <param name="Recovery">The share of the resolve it has lost or gained that a turn no one hurt it in puts right.</param>
/// <param name="Gathers">The resolve a turn held back gives it, if nobody hurt it meanwhile: higher, and one that held back comes on the sooner.</param>
/// <param name="Heavy">The share of its life a single blow takes at least to be a heavy one, which can stagger it at grips.</param>
/// <param name="Reel">What a heavy blow asks of its resolve to fight on through at grips, for each life's worth of harm, the more the weaker it is; its leader's fall asks it as a blow of <paramref name="LeaderFelled"/> would. Higher, and more reel.</param>
/// <param name="Hurt">The resolve a blow takes for each life's worth of harm.</param>
/// <param name="FriendFelled">The resolve a friend felled nearby takes.</param>
/// <param name="LeaderFelled">The resolve the leader felled takes, from all of its side.</param>
/// <param name="GreatSpell">The resolve the first sight of a great spell takes: one that catches several, or does a third of a life.</param>
/// <param name="Success">The resolve a blow of its own that lands gives; felling someone gives twice that.</param>
/// <param name="Company">The resolve each friend nearby gives, up to three; the leader counts twice.</param>
/// <param name="Near">How near a friend is nearby, in cells.</param>
/// <param name="Craft">What binding, weakening, shielding and warding are worth to a caster beside doing harm: higher, and it more often casts those than strikes or blasts.</param>
/// <param name="Caution">How much the cleverest weighs harm it lays itself open to against harm it does.</param>
/// <param name="Blur">How far out the dullest's judgement of a target may be.</param>
/// <param name="Torn">How near two targets must be in a dull one's eyes for it to be unable to choose.</param>
/// <param name="MostHeld">The most turns running it holds back by choice.</param>
/// <param name="Lines">What the battle's log says of a turn held back.</param>
public sealed record MindRules(
    int Dull = 8,
    int Clever = 22,
    float Resolve = 0,
    float ResolvePerMorale = 0.07f,
    float Exposure = 18,
    float Unsteady = 2.5f,
    float Crowd = 0.6f,
    float Spent = 3,
    float Recovery = 0.35f,
    float Gathers = 0.2f,
    float Heavy = 0.17f,
    float Reel = 4,
    float Hurt = 1.6f,
    float FriendFelled = 0.25f,
    float LeaderFelled = 0.45f,
    float GreatSpell = 0.25f,
    float Success = 0.05f,
    float Company = 0.08f,
    float Near = 8,
    float Craft = 7,
    float Caution = 0.6f,
    float Blur = 0.05f,
    float Torn = 0.1f,
    int MostHeld = 2,
    MindLines? Lines = null)
{
    /// <summary>The lines, the port's where the record has none.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public MindLines Says => Lines ?? new MindLines();
}

/// <summary>
/// What the battle's log says as a combatant holds back by choice (docs/systems/combat-minds.md#held-turns), <c>{name}</c> its name: the
/// port's own words, since the original has no such turns.
/// </summary>
/// <param name="Shaken">It has been hurt or has seen a friend fall, and gives ground.</param>
/// <param name="Wary">It stops at the edge of its opponents' reach.</param>
/// <param name="NoRoom">Its friends are round whoever it's after, and it waits behind them.</param>
/// <param name="Dithers">A dull one can't choose between two.</param>
/// <param name="Regroups">It's alone, and goes back to its friends.</param>
/// <param name="Bides">An archer or a caster has no shot it dares, and takes its aim for the next.</param>
/// <param name="Reels">At grips, a heavy blow or its leader's fall has staggered it.</param>
public sealed record MindLines(
    string Shaken = "{name} shrinks back",
    string Wary = "{name} hangs back warily",
    string NoRoom = "{name} waits for an opening",
    string Dithers = "{name} hesitates",
    string Regroups = "{name} falls back to regroup",
    string Bides = "{name} watches and waits",
    string Reels = "{name} reels");
