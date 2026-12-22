using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// How the combat AI plays (docs/systems/combat-ai.md#the-ai-record), <c>aidyn:ai/0</c> the base game's: which style each combatant takes, what its scores weigh,
/// its morale and when it flees, who leads the enemies, how near a flee point or a target is near enough, and which of an entity's
/// weapons it wields. The combat record names the one every combatant plays by (<see cref="CombatRecord.Ai"/>), and an entity may
/// name its own (<see cref="EntityCombat.Ai"/>). The styles' behaviour stays the engine's. docs/systems/combat-ai.md says where each
/// is in the original.
/// </summary>
/// <param name="Styles">Which style a combatant takes by its weapon, its spells and its wits (<c>EnemyAI.Init</c>, <c>0x8005BA7C</c>).</param>
/// <param name="Scores">The weights the styles score cells and spells by.</param>
/// <param name="Morale">Its morale's terms, its bounds, when a check is called for, the morale that never flees and the roll it flees by.</param>
/// <param name="Leader">
/// Who leads the enemies (<c>Combat.CreateEnemyCombatants</c>), read from the combat record's AI only: who leads is the battle's.
/// </param>
/// <param name="Flight">How a flight goes: its turns, and how near a flee point is near enough.</param>
/// <param name="Approach">
/// How far past touching a target the AI walks straight at it when it has no path (<c>EnemyAI.ApproachTarget</c>, the float at
/// <c>0x800D2488</c>): 2.25.
/// </param>
/// <param name="Arms">Which of an entity's weapons it wields in battle, and which it keeps to swap to.</param>
/// <param name="Danger">
/// How far apart the party's blast spells make the enemies keep, read from the combat record's AI only, as the party's danger is the
/// battle's. Its flasks' is their items' (<see cref="ItemRecord.AiSpread"/>).
/// </param>
/// <param name="Mind">
/// How it thinks under the Enhanced battle AI (docs/systems/combat-minds.md#the-levers), which the original has nothing of: left out, by the port's defaults.
/// </param>
public sealed record AiRecord(
    RecordId Id,
    AiStyles Styles,
    AiScoring Scores,
    MoraleRules Morale,
    LeaderRule Leader,
    FlightRules Flight,
    float Approach,
    ArmsRule Arms,
    PartyDanger Danger,
    MindRules? Mind = null);

/// <summary>
/// The AI's attack styles, each its own engine code, by 1.0's numbers (<c>EnemyAI.StyleTable</c>, <c>0x800E0B80</c>, a function every
/// 8 bytes). The casters' styles score their spells first and fall back to a weapon's style.
/// </summary>
public enum AiStyle
{
    /// <summary>0: the nearest opponent (<c>EnemyAI.Style0</c>): rats and dull fighters.</summary>
    Brute,
    /// <summary>1: each opponent's best cell to attack from (<c>Style1</c>): clever fighters.</summary>
    Clever,
    /// <summary>2: the nearest cell to attack from, with the other weapon if none (<c>Style2</c>): dull archers.</summary>
    Shooter,
    /// <summary>3: in melee only with an opponent in reach, else a cell to shoot from out of the opponents' reach (<c>Style3</c>): clever archers.</summary>
    Archer,
    /// <summary>4: as <see cref="Clever"/> (<c>Style4</c>): a ranged weapon that strikes in melee too.</summary>
    Skirmisher,
    /// <summary>5: spells, then as <see cref="Brute"/>: no weapon.</summary>
    Caster,
    /// <summary>6: spells, then its attack cells, wanting melee: a melee weapon and spells.</summary>
    MeleeCaster,
    /// <summary>7: spells, then as <see cref="Archer"/>: a ranged weapon and spells.</summary>
    ArcherCaster,
    /// <summary>8: spells, then as <see cref="Skirmisher"/>: a ranged weapon that strikes in melee too, and spells.</summary>
    SkirmisherCaster,
    /// <summary>9: spells, then its attack cells or the opponents, wanting melee: 1.0's bosses with a melee weapon.</summary>
    MeleeBoss,
    /// <summary>10: spells, then as <see cref="Archer"/> with the farthest cell to fall back on: 1.0's bosses with a ranged weapon.</summary>
    ArcherBoss,
}

/// <summary>
/// Which style a combatant takes: the first row of <paramref name="Table"/> whose conditions all hold, a condition left out holding
/// whatever. Validation refuses a table some combatant would find no row in.
/// </summary>
/// <param name="Clever">What makes a combatant clever.</param>
/// <param name="Table">The rows, in order.</param>
public sealed record AiStyles(CleverRule Clever, IReadOnlyList<StyleRow> Table);

/// <summary>A combatant is clever with a base <paramref name="Stat"/> of <paramref name="Least"/> or more: 1.0's Intelligence 15.</summary>
/// <param name="Stat">The base stat (<c>aidyn:stat/n</c>) that's tested.</param>
/// <param name="Least">The least base value of it that makes a combatant clever.</param>
public sealed record CleverRule([property: RefersTo(RecordTypes.Stat)] RecordId Stat, int Least);

/// <summary>A row of the style table: <paramref name="Style"/> for a combatant its conditions all hold for.</summary>
/// <param name="Style">The style a combatant that matches takes.</param>
/// <param name="Weapon">What it wields: none, a weapon with no range, or one with range.</param>
/// <param name="Spells">Whether it has a spell to cast: its own five, or its armor's, shield's or weapon's.</param>
/// <param name="Clever">Whether it's clever (<see cref="AiStyles.Clever"/>).</param>
/// <param name="NearAndFar">Whether it wields a weapon with range that strikes in melee too (<c>Weapon.AllowsMelee</c>).</param>
/// <remarks>A condition left out holds either way.</remarks>
public sealed record StyleRow(AiStyle Style, AiWeapon? Weapon = null, Need? Spells = null, Need? Clever = null, Need? NearAndFar = null)
{
    /// <summary>Whether a combatant with these meets every condition of the row.</summary>
    public bool Matches(AiWeapon weapon, bool spells, bool clever, bool nearAndFar) =>
        (Weapon ?? weapon) == weapon && Spells.Holds(spells) && Clever.Holds(clever) && NearAndFar.Holds(nearAndFar);
}

/// <summary>What a condition asks of a yes-or-no fact; left out, either holds.</summary>
public enum Need
{
    /// <summary>It holds only where the fact is so.</summary>
    Required,
    /// <summary>It holds only where the fact isn't so.</summary>
    Forbidden,
}

/// <summary>Reading a <see cref="Need"/>.</summary>
public static class Needs
{
    /// <summary>Whether a condition, or none, holds for a fact.</summary>
    public static bool Holds(this Need? need, bool fact) => need switch
    {
        Need.Required => fact,
        Need.Forbidden => !fact,
        _ => true,
    };
}

/// <summary>What a combatant wields, as the style table asks.</summary>
public enum AiWeapon
{
    /// <summary>No weapon.</summary>
    None,
    /// <summary>A weapon with no range.</summary>
    Melee,
    /// <summary>A weapon with range.</summary>
    Ranged,
}

/// <summary>An entity's style taken as another (<see cref="EntityCombat.Restyle"/>): 1.0's bosses take 9 and 10 for 6, 7 and 8.</summary>
/// <param name="From">The style the entity would take.</param>
/// <param name="To">The style it takes instead.</param>
public sealed record StyleSwap(AiStyle From, AiStyle To);

/// <summary>
/// The weights the styles score by, each added as 1.0 adds its own, a byte at a time where 1.0's are.
/// </summary>
/// <param name="OwnCell">A cell to attack an opponent from that's the combatant's own (<c>EnemyAI.ScoreAttackCells</c>, <c>0x80058C7C</c>): 25.</param>
/// <param name="Flanking">One on the opponent's flank or behind it (<c>Combatant.IsFlanking</c>, <c>0x8006167C</c>): 20.</param>
/// <param name="Above">One above the opponent: 50.</param>
/// <param name="Hurt">At most, the more the opponent is hurt, its lost share of its hit points times this, truncated: 15.</param>
/// <param name="RangedTarget">An opponent that wields a weapon with range: 10.</param>
/// <param name="Ally">
/// Each ally within the party's area danger of a cell (<c>EnemyAI.AreaDanger</c>, <c>0x80058A48</c>): added to an opponent's distance,
/// taken off a cell's score, which goes to 0 once it's below: 5.
/// </param>
/// <param name="SpellTarget">Each target a spell catches past the first (<c>EnemyAI.ScoreSpellCells</c>, <c>0x800581C8</c>): 10.</param>
/// <param name="SpellLevel">Each level of the spell known, added to its value: 1.</param>
public sealed record AiScoring(int OwnCell, int Flanking, int Above, int Hurt, int RangedTarget, int Ally, int SpellTarget, int SpellLevel);

/// <summary>
/// A combatant's morale and its flight (<c>EnemyAI.Morale</c>, <c>0x80056FA8</c>; <c>EnemyAI.CheckFlee</c>, <c>0x800572AC</c>;
/// <c>EnemyAI.ReserveFleesOnArrival</c>, <c>0x80056E18</c>): the entity's own morale and each row whose condition holds, held to
/// <paramref name="Least"/>–<paramref name="Most"/>; it flees when that's under <paramref name="Roll"/>.
/// </summary>
/// <param name="Rows">What moves an AI's morale, worked out for its own check and the leader's.</param>
/// <param name="Arriving">What moves a reserve's as it arrives, before it's on the field.</param>
/// <param name="Least">The least a combatant's morale is held to.</param>
/// <param name="Most">The most a combatant's morale is held to.</param>
/// <param name="Fearless">An entity's morale at which it never checks: 12.</param>
/// <param name="Roll">The dice its morale is rolled against, on the combat stream: 2d6.</param>
/// <param name="Checks">
/// When a check is called for as its turn begins (<c>EnemyAI.MayCheckMorale</c>, <c>0x8005722C</c>): when any of these holds. 1.0's: a check
/// due, no Stamina, or no more than half the enemies that began able unless it's fleeing already.
/// </param>
public sealed record MoraleRules(IReadOnlyList<MoraleRow> Rows, IReadOnlyList<MoraleRow> Arriving, int Least, int Most, int Fearless,
    MoraleRoll Roll, IReadOnlyList<MoraleCheck> Checks);

/// <summary>
/// A time a morale check is called for: every condition of <paramref name="When"/> holds, and none of <paramref name="Unless"/>. With
/// none in <paramref name="When"/>, it's always called for but for <paramref name="Unless"/>.
/// </summary>
/// <param name="When">The conditions that must all hold.</param>
/// <param name="Unless">Conditions of which none may hold. Null for none.</param>
public sealed record MoraleCheck(IReadOnlyList<MoraleCondition> When, IReadOnlyList<MoraleCondition>? Unless = null);

/// <summary>
/// A term of morale: <paramref name="Change"/> while <paramref name="When"/> holds. Their order doesn't matter: they're added in whole
/// numbers.
/// </summary>
/// <param name="When">The condition it hangs on.</param>
/// <param name="Change">What it adds to morale while the condition holds; negative lowers it.</param>
/// <param name="Own">Only in a combatant's own check, not when the leader's is worked out for another's.</param>
/// <param name="Least">For <see cref="MoraleCondition.LeaderMorale"/>, the leader's least morale it holds at.</param>
/// <param name="Most">For <see cref="MoraleCondition.LeaderMorale"/>, the leader's most.</param>
public sealed record MoraleRow(
    MoraleCondition When,
    int Change,
    bool Own = false,
    int? Least = null,
    int? Most = null);

/// <summary>What a morale row asks.</summary>
public enum MoraleCondition
{
    /// <summary>Its aspect is against the time (<see cref="AspectRecord.Opposed"/>): Lunar by day, Solar at night.</summary>
    AspectOpposed,
    /// <summary>A weakness has hit it this battle.</summary>
    HitByWeakness,
    /// <summary>It has no Stamina.</summary>
    Exhausted,
    /// <summary>Strictly fewer than half the enemies that began on the field are able.</summary>
    EnemiesUnderHalf,
    /// <summary>A harmful effect is on it.</summary>
    Afflicted,
    /// <summary>Strictly fewer than half the party is able.</summary>
    PartyUnderHalf,
    /// <summary>Its target has no Stamina, unless the spell it has selected is one for its own side.</summary>
    TargetExhausted,
    /// <summary>Its steady flag, which nothing in 1.0 sets.</summary>
    Steady,
    /// <summary>The leader has gone, or can't act.</summary>
    LeaderGone,
    /// <summary>The leader's morale, as last worked out, is from the row's least to its most, read as a byte.</summary>
    LeaderMorale,
    /// <summary>It's night.</summary>
    Night,
    /// <summary>It isn't night.</summary>
    Day,
    /// <summary>
    /// A check is due: a weakness has hit it, or a spell has shaken it, since its morale was last worked out, which clears it. Only a
    /// check asks it (<see cref="MoraleRules.Checks"/>).
    /// </summary>
    CheckDue,
    /// <summary>It's fleeing.</summary>
    Fleeing,
    /// <summary>No more than half the enemies that began on the field are able, the half rounded down.</summary>
    EnemiesHalfOrFewer,
}

/// <summary>Dice rolled and summed: <paramref name="DiceCount"/> d <paramref name="Sides"/>.</summary>
/// <param name="DiceCount">How many dice are rolled.</param>
/// <param name="Sides">How many sides each has.</param>
public sealed record MoraleRoll(int DiceCount, int Sides);

/// <summary>
/// Who leads the enemies: the first on the field, unless a later one has strictly more of the base <paramref name="Stat"/>
/// (1.0's Intelligence). Its morale moves the others' (<see cref="MoraleCondition.LeaderMorale"/>).
/// </summary>
/// <param name="Stat">The base stat (<c>aidyn:stat/n</c>) that decides it.</param>
public sealed record LeaderRule([property: RefersTo(RecordTypes.Stat)] RecordId Stat);

/// <summary>A flight (<c>EnemyAI.StartFleeing</c>, <c>0x8005B9E4</c>, and its walk).</summary>
/// <param name="Turns">The turns it lasts: it leaves on the last if it hasn't before: 4.</param>
/// <param name="LeaveWithin">How near a flee point it leaves the field (the floats at <c>0x800D2498</c> and <c>0x800D249C</c>): 1.5.</param>
/// <param name="WalkWithin">How near one it walks straight there when it has no path (<c>EnemyAI.FleeStep</c>, <c>0x800D2480</c>): 2.25.</param>
/// <param name="Points">
/// The flee points an arena may have, the first numbered 0 (<c>Combat.FindFleePoints</c>): 8. Read from the combat record's AI only, as the
/// arena's are the battle's.
/// </param>
/// <param name="KeyTemplate">
/// A flee point's reference point's key, with <c>{n}</c> for its number: 1.0's <c>flee%d</c>, the combat strings' <c>0xD8</c>, as
/// <c>flee{n}</c>. Read from the combat record's AI only.
/// </param>
public sealed record FlightRules(int Turns, float LeaveWithin, float WalkWithin, int Points, string KeyTemplate)
{
    /// <summary>Flee point <paramref name="n"/>'s key: <see cref="KeyTemplate"/> with its number.</summary>
    public string PointName(int n) => KeyTemplate.Replace("{n}", n.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>Every flee point's name, the first numbered 0.</summary>
    [JsonIgnore]
    public IEnumerable<string> PointNames => Enumerable.Range(0, Points).Select(PointName);
}

/// <summary>
/// How far apart the party's blast spells make the enemies keep (<c>Combat.CreatePartyCombatants</c>, <c>0x8005C7C8</c>, and
/// <c>CreateSholeh</c>, <c>0x8005CA60</c>, into <c>Combat+0x12</c>), which the AI's scores read (<see cref="AiScoring.Ally"/>,
/// <c>EnemyAI.AreaDanger</c>): the greatest of the flasks' the party holds (<see cref="ItemRecord.AiSpread"/>) and, for each blast spell a
/// living member knows, its radius at the member's casting level times <paramref name="BlastRadii"/>: 2.
/// </summary>
/// <param name="BlastRadii">What a blast spell's radius is multiplied by.</param>
public sealed record PartyDanger(int BlastRadii);

/// <summary>
/// Which of an entity's weapons (the entity's weapon slots, docs/systems/characters.md#the-records) a combatant from an enemy list wields: the first of <paramref name="Wields"/> it has
/// and can hold; and the <paramref name="Spare"/> slot's, which its AI swaps to, when it has a weapon in a slot listed before that one
/// too (or, the spare's slot unlisted, in any).
/// </summary>
/// <param name="Wields">The slots it tries, in order, for what it wields.</param>
/// <param name="Spare">The slot its AI swaps to, or null for none.</param>
public sealed record ArmsRule(IReadOnlyList<WeaponSlot> Wields, WeaponSlot? Spare = null);

/// <summary>An entity's weapon slots (<see cref="EntityWeapons"/>).</summary>
public enum WeaponSlot
{
    /// <summary>The first, what it wields as it joins the party.</summary>
    Joins,
    /// <summary>The second, a spare it carries.</summary>
    Spare,
    /// <summary>The third, what it wields as an enemy.</summary>
    Fights,
}
