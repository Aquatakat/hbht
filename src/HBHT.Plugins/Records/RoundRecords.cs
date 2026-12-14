namespace HBHT.Plugins.Records;

/// <summary>
/// What a round is made of (docs/systems/combat.md#a-turn), on the combat record (<see cref="CombatRecord.Round"/>): who has turns in it, and the time one
/// takes.
/// </summary>
/// <param name="TurnsBy">
/// The stat whose <b>base</b> gives a combatant its turns a round, by its record's <see cref="StatRecord.Turns"/>
/// (<c>Combatant.TurnsPerRound</c>, <c>0x8005F4D0</c>): Dexterity.
/// </param>
/// <param name="Acting">
/// The stats a combatant needs some of, modified, to act at all (<c>Combatant.UpdateActive</c>, <c>0x8006615C</c>): Intelligence,
/// Willpower, Dexterity and Strength.
/// </param>
/// <param name="ClockTicks">The game ticks a turn moves the clock on (<c>World.AdvanceTurn</c>, <c>0x8007C01C</c>): 600, ten in-game seconds.</param>
public sealed record RoundRules([property: RefersTo(RecordTypes.Stat)] RecordId TurnsBy, [property: RefersTo(RecordTypes.Stat)] IReadOnlyList<RecordId> Acting, int ClockTicks);

/// <summary>
/// One of a stat's bands of turns a round: from a value of <paramref name="From"/> up to the next band's, <paramref name="Turns"/> a
/// round, or in every other round <paramref name="Alternate"/> if it's given.
/// </summary>
/// <param name="From">The least value of the stat in this band.</param>
/// <param name="Turns">How many turns a round it gives.</param>
/// <param name="Alternate">If given, every other round gives this many turns instead.</param>
public sealed record TurnBand([property: KeepZero] int From, int Turns, int? Alternate = null);

/// <summary>
/// A combatant's field, how far it may walk in its turn, and how near is in reach (docs/systems/combat.md#a-turn), on the combat record
/// (<see cref="CombatRecord.Field"/>).
/// </summary>
/// <param name="By">
/// The stat whose <b>modified</b> value gives the field's radius in cells, by its record's <see cref="StatRecord.Field"/>
/// (<c>Combatant.UpdateRadius</c>, <c>0x8005F29C</c>): Dexterity.
/// </param>
/// <param name="Most">The radius's most, after the effects that change it: 13.</param>
/// <param name="Held">
/// The radius while an opponent is in reach or it performs, if it's more, and near the Shadow, whatever it is: 1.
/// </param>
/// <param name="Reach">How much farther than their bodies' radii two combatants reach each other (<c>0x800D2810</c>): 0.75.</param>
/// <param name="ShootBeyond">
/// A ranged weapon that doesn't strike in melee too shoots at a target more than this many whole cells away
/// (<c>Combatant.CanReachWithWeapon</c>): 2.
/// </param>
public sealed record FieldRules([property: RefersTo(RecordTypes.Stat)] RecordId By, int Most, int Held, float Reach, int ShootBeyond);

/// <summary>How many enemies a battle has (docs/systems/combat.md#a-turn), on the combat record (<see cref="CombatRecord.Enemies"/>).</summary>
/// <param name="Most">The most an enemy list comes to (<c>BattleSetup.FillEnemies</c>, <c>0x80009374</c>): 12, which is all there's room for.</param>
/// <param name="OnField">
/// The most on the field at once, the rest coming as reserves; a boss's flag is set by its place among the list's first so many
/// (<c>Combat.SetKillFlags</c>). 4, which is all there are spawns for.
/// </param>
/// <param name="Trim">
/// The share of each kind a party below the enemies' level is spared (<c>BattleSetup.TrimByLevel</c>, over the floats at
/// <c>0x800CD470</c>), by the party's level over the enemies' average in as many equal parts as there are: 0.3 under a third, 0.2
/// under two thirds and 0.1 above. Empty, and none is spared.
/// </param>
public sealed record EnemyCounts(int Most, int OnField, IReadOnlyList<float> Trim);

/// <summary>
/// Who a won battle pays and for what (<c>Combat.TallyRewards</c>, <c>0x8005E2AC</c>; docs/systems/combat.md#a-turn), on the combat record
/// (<see cref="CombatRecord.Rewards"/>). What each enemy is worth is its own (<see cref="EntitySheet.Experience"/>,
/// <see cref="LootRecord"/>), and the gold's multiplier <see cref="CombatRecord.LootGoldMultiplier"/>.
/// </summary>
/// <param name="Shared">
/// The living members share the experience evenly, the remainder lost; 1.0's false gives each of them the whole of it.
/// </param>
/// <param name="PaysWhenFled">Whether an enemy that fled, on the field or as it arrived, gives its experience and its chest as one killed does: 1.0's does.</param>
public sealed record BattleRewards(bool Shared, bool PaysWhenFled);

/// <summary>
/// A chance to learn by using a skill or a spell (docs/systems/combat.md#a-turn): points by the level it's at, fewer for a failure, and a d100 at or under
/// a share of them raises it by one. 1.0 has the one shape three times: a weapon skill's (<see cref="CombatRecord.Improvement"/>), a
/// performance's (<see cref="PerformanceEffect.Improvement"/>) and a spell's (<see cref="MagicRecord.Improvement"/>).
/// </summary>
/// <param name="Pivot">Under <paramref name="Below"/>, the points are (<paramref name="Pivot"/> − the level)².</param>
/// <param name="Below">The level from which the points are <paramref name="Above"/> whatever it is.</param>
/// <param name="Above">The points at <paramref name="Below"/> and up.</param>
/// <param name="Failed">What a miss or a failed cast multiplies the points by, truncated: a half.</param>
/// <param name="Share">What the points are multiplied by, truncated, for the d100 to come at or under: a tenth.</param>
public sealed record UseImprovement([property: KeepZero] int Pivot, int Below, int Above, float Failed, float Share)
{
    /// <summary>What a d100 must come at or under to raise something at <paramref name="level"/>.</summary>
    public int Chance(int level, bool made)
    {
        var points = level < Below ? (Pivot - level) * (Pivot - level) : Above;
        if (!made)
            points = (int)(points * Failed);
        return (int)(points * Share);
    }
}
