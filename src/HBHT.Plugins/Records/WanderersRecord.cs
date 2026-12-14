namespace HBHT.Plugins.Records;

/// <summary>
/// How trek's wanderers notice the player, hunt him and give up (docs/systems/wanderers.md#wandering-noticing-and-chasing), <c>aidyn:wanderers/0</c> the base game's, which every npc
/// and encounter plays by unless it names its own (<see cref="PartyObject.Wanderers"/>). Whether one hunts at all is its own
/// (<see cref="PartyObject.Hunts"/>). The original's are in <c>Wanderer.Tick</c> (<c>0x8000F6A4</c>) and its sneak value
/// (<c>WanderRules.SneakFor</c>, <c>0x8000EC20</c>); docs/systems/wanderers.md says how each is read.
/// </summary>
/// <param name="Notice">How far a hunter notices the player, by what he's doing.</param>
/// <param name="Sneak">What the party's skill at hiding leaves of the ranges it hides from.</param>
/// <param name="Chase">How a chase goes: how near a hunter runs, how near it ambushes, and how it gives up.</param>
/// <param name="Face">
/// How near the player, across all three axes and strictly, a wanderer that doesn't hunt stops and turns to face him (the float at
/// <c>0x800CD9BC</c>): 3.
/// </param>
public sealed record WanderersRecord(
    RecordId Id,
    NoticeRules Notice,
    SneakRule Sneak,
    ChaseRules Chase,
    [property: KeepZero] float Face)
{
    /// <summary>What a wanderer plays by when it names none: <c>aidyn:wanderers/0</c>.</summary>
    public static RecordId Default { get; } = RecordId.Decimal(RecordTypes.Wanderers, 0);
}

/// <summary>
/// How far a hunter notices the player. Its perception p is its entity's (<see cref="EntityRecord.Perception"/>), or the base of
/// <paramref name="Stat"/> on its entity's sheet. It measures from a point <paramref name="Ahead"/> × p ahead of its body to the player,
/// across all three axes. Within <paramref name="Watch"/> × p it sets its ranges, once, from its walking range
/// p × (1 − the fog × <paramref name="Fog"/>), and past it they're cleared; a chase ends past <paramref name="Lose"/> × the walking
/// range. All in single precision.
/// </summary>
/// <param name="Ahead">How far ahead of its body it looks from, in perceptions: 0.3 (a double at <c>0x800CD988</c> in 1.0).</param>
/// <param name="Watch">How far it watches, in perceptions: 2 (<c>0x8000F7FC</c>'s <c>add.s</c>).</param>
/// <param name="Fog">How much of its walking range the thickest fog takes away: 0.75 (a double at <c>0x800CD990</c>).</param>
/// <param name="Ranges">
/// Its range for each request the player asks for, as a share of the walking range: walking 1, running 1.5 (<c>0x800CD9A0</c>) and
/// sneaking 0.6 (<c>0x800CD9A8</c>) by what the party's Stealth leaves.
/// </param>
/// <param name="Otherwise">Its range while he asks for anything else, standing among it: 0.55 (<c>0x800CD9B0</c>), by what Stealth leaves.</param>
/// <param name="Lose">How far past its walking range a chase ends, as a share of it: 2 (<c>0x8000F980</c>'s <c>add.d</c>).</param>
/// <param name="Stat">The stat whose base on its entity's sheet is its perception, or null for the entity's own perception; an entity with no sheet notices at its own.</param>
public sealed record NoticeRules(
    float Ahead,
    float Watch,
    float Fog,
    [property: KeyedList(nameof(NoticeRange.Request))] IReadOnlyList<NoticeRange> Ranges,
    NoticeShare Otherwise,
    float Lose,
    [property: RefersTo(RecordTypes.Stat)] RecordId? Stat = null);

/// <summary>A hunter's range while the player asks for a request, as a share of its walking range.</summary>
/// <param name="Request">What he asks for (<c>aidyn:request/n</c>).</param>
/// <param name="Times">The share of the walking range.</param>
/// <param name="Sneak">Whether it's also times what the party's skill at hiding leaves (<see cref="SneakRule"/>), after the share.</param>
public sealed record NoticeRange([property: RefersTo(RecordTypes.Request)] RecordId Request, float Times, bool Sneak = false);

/// <summary>A hunter's range while the player asks for a request no row names.</summary>
/// <param name="Times">The share of the walking range.</param>
/// <param name="Sneak">Whether it's also times what the party's skill at hiding leaves, after the share.</param>
public sealed record NoticeShare(float Times, bool Sneak = false);

/// <summary>
/// What the party's skill at hiding leaves of the ranges it hides from: 1 − min(the best modified <paramref name="Skill"/> in the party ÷
/// <paramref name="Full"/>, 1) × <paramref name="Most"/>, in single precision, or 0 with no party (<c>WanderRules.SneakFor</c>).
/// </summary>
/// <param name="Skill">The skill that hides the party: Stealth (<c>aidyn:skill/7</c>).</param>
/// <param name="Full">The level that hides as much as it can: 10 (<c>0x800CD950</c>).</param>
/// <param name="Most">The most it takes away: 0.8 (<c>0x800CD980</c>, the argument <c>Wanderer.Tick</c> passes).</param>
public sealed record SneakRule([property: RefersTo(RecordTypes.Skill, RecordTypes.WeaponSkill)] RecordId Skill, float Full, float Most);

/// <summary>How a chase goes.</summary>
/// <param name="Within">How near the player a chasing hunter runs: 2 (<c>0x8000FC18</c>'s immediate).</param>
/// <param name="Ambush">How near him, across all three axes and strictly, it ambushes him with nothing between them: 7 (<c>0x800CD9C0</c>).</param>
/// <param name="Beyond">
/// How far past its leash its body must be for the chase to end when both it and the player are beyond the leash: 2 (<c>0x800CD9B8</c>).
/// </param>
/// <param name="Stands">Ticks it stands where it gave up, both beyond the leash, before it goes back to its node: 300 (<c>0x8000FA44</c>).</param>
/// <param name="Sight">What's nothing between them, for the ambush.</param>
public sealed record ChaseRules(float Within, float Ambush, float Beyond, int Stands, AmbushSight Sight);

/// <summary>
/// The ambush's line of sight (<c>Wanderer.Tick</c>, <c>0x8000FC54</c>–<c>0x8000FD0C</c> in 1.0): a sphere of <paramref name="Radius"/> swept
/// from <paramref name="Above"/> above the hunter's body's centre to as far above the player's, which nothing in the world may stop, and
/// only while those two points are under <paramref name="Height"/> apart in height, in single precision. The sweep is the engine's.
/// </summary>
/// <param name="Above">How far above each centre the line runs: 1 (<c>0x800CD9C4</c>).</param>
/// <param name="Radius">The sphere's radius: 0.5 (<c>0x8000FCFC</c>'s immediate).</param>
/// <param name="Height">How far apart in height the two may be, strictly: 3 (<c>0x800CD9C8</c>, and <c>0x800CD9CC</c> for the player above).</param>
public sealed record AmbushSight(float Above, float Radius, float Height);
