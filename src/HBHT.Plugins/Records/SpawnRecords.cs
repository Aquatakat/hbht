namespace HBHT.Plugins.Records;

/// <summary>
/// The arenas' convention for where combatants start (docs/systems/combat.md#the-arenas), on the combat record (<see cref="CombatRecord.Spawns"/>):
/// how a spawn's reference point is named, which set each side takes by the player's pace and how the battle was come to, the reserves'
/// sets, and which way each side faces. The engine keeps how a spawn is chosen (<c>Combat.SpawnPosition</c>, <c>0x8005C294</c>;
/// <c>Combat.ChooseSpawn</c>, <c>0x8005D748</c>); a mod's arena that follows the convention names its points the same way.
/// </summary>
/// <param name="KeyTemplate">
/// A spawn's key, with <c>{side}</c>, <c>{set}</c> and <c>{letter}</c> for the side's word, the set's number and the letter, <c>a</c> for
/// the first place: 1.0's <c>%s%u%c</c>, the combat strings' <c>0xDC</c>, as <c>{side}{set}{letter}</c>.
/// </param>
/// <param name="Party">The party's side's word: <c>good</c>, the combat strings' <c>0xF4</c>. In an ambush the party takes <paramref name="Enemies"/>' instead.</param>
/// <param name="Enemies">The enemies' side's word: <c>bad</c>, the combat strings' <c>0xF8</c>.</param>
/// <param name="Sets">
/// The set both sides start in, by the pace byte (<c>EncounterDat.aniByte</c>): 4 − the byte, so <c>[4, 3, 2, 1]</c> for standing, sneaking,
/// walking and running. A battle talked into, a camp ambush and a script's that sets no byte are at pace 0.
/// </param>
/// <param name="Paces">
/// The pace a hunter that notices the player notes by what he's doing (<c>Wanderer.Tick</c>, <c>0x8000FAD4</c>–<c>0x8000FB78</c>), by the
/// animation request (<c>aidyn:request/n</c>): running 3, walking 2, sneaking 1; any other is pace 0.
/// </param>
/// <param name="Reserves">
/// The reserves' sets: a reserve comes in at its letter of the first (set 0), and where that's taken, at the first free point of each in
/// turn (<c>Combat.FindFreeSpawn</c>, <c>0x8005D5B0</c>, sets 0–4).
/// </param>
/// <param name="Approaches">
/// What each approach (how the battle was come to: 1.0's setup byte at <c>0x800D947E</c>, <c>EncounterDat.collisionByte</c>) does, by its number: which way each side faces, and whether it's an ambush, where
/// the sides swap words and the Ranger's roll moves the party's set. 1.0's 0 has the enemies face 5–7, its 1 and 2 face 1–3, and its 2 is
/// the ambush. A byte with none plays as <paramref name="Behind"/>'s, as 1.0's above 2 do.
/// </param>
/// <param name="Facing">The byte a battle starts with when the player uses an encounter in front of it, within 60° of its heading, or talks a fight out of its npc: 0.</param>
/// <param name="Behind">The byte when he uses one from elsewhere: 1.</param>
/// <param name="Ambush">The byte of an ambush, a hunter catching the player or a camp's: 2.</param>
/// <param name="RangerShifts">
/// How the party's set moves in an ambush by the Ranger's roll (<c>Party.BattleAmbushRoll</c>, <c>0x80076C60</c>), by the roll: 0 two sets on,
/// 1 one, 2 and 3 none, 4 and up (the last) one back; held within the least and most of <paramref name="Sets"/>. With no one to roll, none.
/// </param>
public sealed record SpawnRules(
    string KeyTemplate,
    string Party,
    string Enemies,
    IReadOnlyList<int> Sets,
    [property: RefersTo(RecordTypes.Request)] IReadOnlyDictionary<RecordId, int> Paces,
    IReadOnlyList<int> Reserves,
    IReadOnlyList<Approach> Approaches,
    [property: KeepZero] int Facing,
    [property: KeepZero] int Behind,
    int Ambush,
    IReadOnlyList<int> RangerShifts)
{
    /// <summary>A spawn's key: <see cref="KeyTemplate"/> with the side's word, the set and the letter (0 is <c>a</c>).</summary>
    public string PointName(bool party, int set, int letter) =>
        KeyTemplate.Replace("{side}", party ? Party : Enemies, StringComparison.Ordinal)
            .Replace("{set}", set.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{letter}", ((char)('a' + letter)).ToString(), StringComparison.Ordinal);

    /// <summary>What a collision byte does: its approach, or <see cref="Behind"/>'s for one with none.</summary>
    public Approach ApproachOf(int approach) =>
        approach >= 0 && approach < Approaches.Count ? Approaches[approach] : Approaches[Behind];

    /// <summary>The set a pace starts in: its <see cref="Sets"/>, or the first's for a pace with none.</summary>
    public int SetOf(int pace) => pace >= 0 && pace < Sets.Count ? Sets[pace] : Sets[0];

    /// <summary>The pace a hunter notes of the player doing <paramref name="request"/>.</summary>
    public int PaceOf(int request) => Paces.GetValueOrDefault(RecordId.Decimal(RecordTypes.Request, request));

    /// <summary>The party's set in an ambush, <paramref name="set"/> moved by the Ranger's <paramref name="roll"/> (none with no roll).</summary>
    public int Shifted(int set, int? roll)
    {
        if (roll is not { } r || RangerShifts.Count == 0)
            return set;
        var shift = RangerShifts[Math.Clamp(r, 0, RangerShifts.Count - 1)];
        return shift == 0 ? set : Math.Clamp(set + shift, Sets.Min(), Sets.Max());
    }

    /// <summary>Every set a spawn can be in: the reserves', then the paces' not among them.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<int> AllSets => [.. Reserves.Concat(Sets).Distinct()];
}

/// <summary>
/// What a collision byte does to a battle's spawns (<see cref="SpawnRules.Approaches"/>): each side's directions, drawn from
/// <c>Battle.Directions</c>' 0–7, north round to north-west, and whether it's an ambush.
/// </summary>
/// <param name="Party">The directions the party faces: 1–3.</param>
/// <param name="Enemies">The directions the enemies face: 5–7 for 1.0's byte 0, else 1–3.</param>
/// <param name="Ambush">The sides swap words, and the Ranger's roll moves the party's set (1.0's byte 2).</param>
public sealed record Approach(DirectionRange Party, DirectionRange Enemies, bool Ambush = false);

/// <summary>The directions a combatant may face, one drawn from <paramref name="From"/> to <paramref name="To"/> (<c>Rng.Range</c>).</summary>
/// <param name="From">The first direction.</param>
/// <param name="To">The last direction.</param>
public sealed record DirectionRange([property: KeepZero] int From, [property: KeepZero] int To);

/// <summary>
/// Whether the party may flee a battle by where it comes from (<c>BattleSetup.FromMonsterParty</c>, <c>CampEncounters.Load</c>,
/// <c>encounterDat_func</c>), on the combat record (<see cref="CombatRecord.Fleeing"/>), before the enemies on the field
/// (<see cref="EntityCombat.Flee"/>) and the battle's own rules (<see cref="BattleRules.Flee"/>) have their say.
/// </summary>
/// <param name="Caught">A hunter caught the party: 1.0's allows it.</param>
/// <param name="Used">The player used an encounter, or talked a fight out of an npc, which fights its party: allows it.</param>
/// <param name="Camp">A camp ambush: forbids it.</param>
/// <param name="Conversation">A conversation's script: allows it.</param>
/// <param name="CutScene">A cut-scene's script: forbids it.</param>
public sealed record BattleFleeing(bool Caught, bool Used, bool Camp, bool Conversation, bool CutScene);

/// <summary>Whose death loses a battle (<see cref="CombatRecord.Loses"/>).</summary>
public enum BattleLoss
{
    /// <summary>
    /// The party's leader's, as the next turn comes (<c>TurnOrder.Advance</c>, <c>0x8006AC4C</c>), or every member's: 1.0's.
    /// </summary>
    Leader,

    /// <summary>Only every member's: a member who's down, the leader too, leaves the rest to fight on.</summary>
    Everyone,
}
