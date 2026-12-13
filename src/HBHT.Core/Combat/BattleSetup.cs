using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>Where a battle comes from.</summary>
public enum BattleSource
{
    /// <summary>A wandering encounter caught the party in trek (<c>WanderTick</c>).</summary>
    Wanderer,

    /// <summary>The player used an encounter, which fights (<c>monsterpary_func</c>).</summary>
    Encounter,

    /// <summary>The party was ambushed as it camped (<c>Party::CampAmbushCheck</c>, trek state 2 after the camp, <c>0x80004ac0</c>).</summary>
    Camp,

    /// <summary>A script's battle op (<c>encounterDat_func</c>), in a conversation or a cut-scene.</summary>
    Script,
}

/// <summary>
/// What a battle needs to start, the same from each place one starts: a wanderer catching the party, an npc or encounter used,
/// a camp ambush and a script. Combat (M3) fills in the rest as it builds the battle: how many of each enemy come between
/// their minimum and maximum, a camp ambush's enemies from the camp encounters by the terrain and the party's level, the
/// arena by the chunk, the bosses' flags by the enemies' records (in the first four slots), and the flee rules
/// (<see cref="CanFlee"/>), all in <c>docs/formats/code-tables.md#combat</c>.
/// </summary>
/// <param name="Source">Where it comes from.</param>
/// <param name="Place">The chunk it starts in: where the player stands, or a cut-scene's stage.</param>
/// <param name="Terrain">That chunk's terrain, by which a camp ambush's enemies and the arena are chosen.</param>
/// <param name="Party">
/// The party fought (<c>aidyn:mapobject/…</c>): the encounter that caught the party or was used, or the npc talking in a
/// conversation whose script starts the battle, as the original fights the talker's party instead.
/// </param>
/// <param name="Enemies">
/// Who fights: an npc's or encounter's kinds of enemy, each with how many always come and how many can, or a script's
/// <see cref="ScriptOp.BattleAddEnemy"/>s in order, one each, or a camp ambush's two kinds.
/// </param>
/// <param name="Arena">A script's arena, a chunk of the Battle arenas (<see cref="ScriptOp.BattleArena"/>), or null to choose by the terrain.</param>
/// <param name="Ambush">Whether the enemies came at the party: a wanderer catching it, or a camp ambush.</param>
/// <param name="CutScene">
/// Whether a script's battle is a cut-scene's, rather than a conversation's, which the combat record's fleeing tells apart
/// (<see cref="CanFleeBy"/>).
/// </param>
/// <param name="EncounterFlag">
/// The battle's encounter flag: an encounter's used flag, which winning sets; an npc's <see cref="NpcObject.BattleFlag"/>, which
/// winning sets too; or a script's <see cref="ScriptRecord.BattleFlag"/>, which a win doesn't set. The original keys a battle's own rules
/// by it, which the port reads from the battle's source (<see cref="Rules"/>).
/// </param>
/// <param name="CollisionByte">
/// How the battle was come to, for its spawns (<see cref="SpawnRules.Approaches"/>): a script's <see cref="ScriptOp.BattleCollisionByte"/>,
/// or whether the player used an encounter in front of it or behind (<see cref="SpawnRules.Facing"/>, <see cref="SpawnRules.Behind"/>).
/// An ambush takes <see cref="SpawnRules.Ambush"/>'s whatever this is.
/// </param>
/// <param name="AniByte">
/// The player's pace, for the spawns' set (<see cref="SpawnRules.Sets"/>): a script's <see cref="ScriptOp.BattleAnimationByte"/>, or what a
/// hunter noticed him doing (<see cref="SpawnRules.Paces"/>); 0 standing, talking or camped.
/// </param>
public sealed record BattleSetup(
    BattleSource Source,
    RecordId? Place,
    RecordId? Terrain,
    RecordId? Party,
    IReadOnlyList<PartyEnemy> Enemies,
    RecordId? Arena,
    bool Ambush,
    bool CutScene,
    RecordId? EncounterFlag,
    int CollisionByte = 0,
    int AniByte = 0)
{
    /// <summary>A party's least and most enemies (<see cref="PartyObject.FewestFighters"/>, <see cref="PartyObject.MostFighters"/>).</summary>
    public (int Min, int Max) Size { get; init; } = (0, Battle.MaxEnemies);

    /// <summary>
    /// A battle with a party (<paramref name="id"/>, <c>aidyn:mapobject/…</c>): its enemies, its encounter flag
    /// (<see cref="PartyObject.EncounterFlag"/>), and its own rules.
    /// </summary>
    public static BattleSetup WithParty(BattleSource source, RecordId id, PartyObject party, RecordId? place, RecordId? terrain, bool ambush) =>
        new(source, place, terrain, id, party.Fighters, null, ambush, CutScene: false, party.EncounterFlag)
        {
            Size = (party.FewestFighters, party.MostFighters),
            BonusLoot = party.BonusLoot,
            PartyGate = party.Enabled,
            Rules = party.BattleRules,
        };

    /// <summary>
    /// The battle's own rules (docs/systems/combat.md#a-battles-own-rules), which the original keys by its encounter flag: its script's
    /// (<see cref="ScriptRecord.BattleRules"/>), or its party's (<see cref="PartyObject.BattleRules"/>). With none, the battle's source and
    /// its enemies say whether the party can flee, and losing ends the game.
    /// </summary>
    public BattleRules? Rules { get; init; }

    /// <summary>
    /// A camp ambush where the party camped (<c>CampEncounters.Load</c>, <c>0x800096DC</c>): no loot of its own and no flag; its enemies the terrain's (<see cref="TerrainRecord.Ambushes"/>) at the tier of the party's average level, dead
    /// members counted (<see cref="CampAmbushers"/>), rolled as an npc's or encounter's with its least and most the two kinds' summed.
    /// </summary>
    public static BattleSetup CampAmbush(RecordId? place, RecordId? terrain, PluginSet plugins, Characters.Party party)
    {
        var enemies = CampAmbushers(terrain is { } t ? plugins.TryGet<TerrainRecord>(t) : null, plugins, party);
        return new(BattleSource.Camp, place, terrain, null, enemies, null, Ambush: true, CutScene: false, null)
        {
            Size = (enemies.Sum(e => e.Min), enemies.Sum(e => e.Max)),
        };
    }

    /// <summary>
    /// Who ambushes a camp on this terrain: its <see cref="TerrainRecord.Ambushes"/> at the party's tier, or the last tier
    /// it has; none where it has no ambushes, as terrain 27, which camping isn't ambushed on (<see cref="Trek.TrekLoop.Camp"/>).
    /// </summary>
    public static IReadOnlyList<PartyEnemy> CampAmbushers(TerrainRecord? terrain, PluginSet plugins, Characters.Party party) =>
        terrain?.Ambushes is { Count: > 0 } tiers ? tiers[Math.Min(AmbushTier(plugins, party.AverageLevel), tiers.Count - 1)].Enemies : [];

    /// <summary>
    /// The camp ambush's tier for the party's average level: 0 up to the camping record's first level (5), then one more past
    /// each of the others (10, 15 and 20).
    /// </summary>
    public static int AmbushTier(PluginSet plugins, int level) =>
        plugins.Singleton<CampingRecord>().AmbushLevels.Count(l => level > l);

    /// <summary>
    /// What the npc or encounter carries besides its enemies' chests (<c>0x800D9470</c>): a loot table rolled as a chest with no
    /// enemy, or one item. A script's battle and a camp ambush have none; the original keeps the last monster party's for a
    /// script's battle, which the port doesn't, the user's choice.
    /// </summary>
    public RecordId? BonusLoot { get; init; }

    /// <summary>
    /// The npc or encounter's own gate, its flag A (<see cref="MapObject.Enabled"/>; <c>0x800D9482</c> and <c>0x800D9484</c>, which
    /// <c>BattleSetup.FromMonsterParty</c> copies from the object's <c>+0x1C</c> and <c>+0x14</c>), which must still hold for a win to
    /// remember it when its encounter flag can't be set.
    /// </summary>
    public FlagGate? PartyGate { get; init; }

    /// <summary>
    /// A script's battle (<c>encounterDat_func</c>, <c>0x80050804</c>): its enemies one each, its arena (none when it sets none, which
    /// takes the combat record's <see cref="CombatRecord.DefaultArena"/>, the original's 0, rather than the terrain's) and bytes, whether
    /// it's a cut-scene's, and its battle flag and rules.
    /// </summary>
    public static BattleSetup Scripted(IEnumerable<RecordId> enemies, RecordId? arena, int collisionByte, int aniByte, bool cutScene, RecordId? flag,
        BattleRules? rules = null) =>
        new(BattleSource.Script, null, null, null, [.. enemies.Select(e => new PartyEnemy(e, 1, 1))], arena, Ambush: false, cutScene, flag,
            collisionByte, aniByte) { Rules = rules };

    /// <summary>
    /// Whether the party may flee by where the battle comes from (<see cref="CombatRecord.Fleeing"/>), before the enemies on the field and
    /// the battle's own rules have their say: a hunter's catching it, an npc or encounter used or talked into a fight, a camp ambush, a
    /// conversation's script or a cut-scene's.
    /// </summary>
    public bool CanFleeBy(BattleFleeing fleeing) => Source switch
    {
        BattleSource.Wanderer => fleeing.Caught,
        BattleSource.Camp => fleeing.Camp,
        BattleSource.Script when Party is null => CutScene ? fleeing.CutScene : fleeing.Conversation,
        _ => fleeing.Used,
    };

    /// <summary>
    /// The script's battle in a conversation with someone who wanders: the original fights their party instead, under its flag C
    /// (<c>0x80051A4C</c>, as <c>Conversation.End</c> ends it in a battle). It fills the setup block again from
    /// the party (<c>BattleSetup.FromMonsterParty</c>) over what the script's battle op wrote (<c>0x80050804</c>): the arena by
    /// the terrain (<see cref="ChooseArena"/>), not the script's, which no such script sets; the collision byte face to face
    /// (<paramref name="facing"/>, <see cref="SpawnRules.Facing"/>, 1.0's 0) and the pace 0; and fleeing as a party's.
    /// </summary>
    public BattleSetup Against(RecordId id, PartyObject party, int facing) =>
        this with
        {
            Party = id, Enemies = party.Fighters, EncounterFlag = party.EncounterFlag, Size = (party.FewestFighters, party.MostFighters),
            BonusLoot = party.BonusLoot, PartyGate = party.Enabled, Arena = null, CollisionByte = facing, AniByte = 0, CutScene = false,
            Rules = party.BattleRules,
        };

    /// <summary>
    /// The enemy list, at most the combat record's most (<see cref="EnemyCounts.Most"/>, 1.0's 12): an npc's or encounter's or a camp ambush's rolled (<see cref="FillEnemies"/>), or a script's as
    /// it gave them.
    /// </summary>
    /// <param name="party">The party, whose level the roll trims by.</param>
    /// <param name="level">An entity's level, by its record.</param>
    /// <param name="rules">The combat record: how many come (<see cref="EnemyCounts"/>), and whom a roll come to none fights (<see cref="CombatRecord.Fallback"/>).</param>
    public IReadOnlyList<RecordId> EnemyList(Characters.Party party, Func<RecordId, int> level, IRandom random, CombatRecord rules) =>
        Party is not null || Source == BattleSource.Camp ? FillEnemies(party, level, random, rules)
        : [.. Enemies.SelectMany(e => Enumerable.Repeat(e.Entity, e.Min)).Take(rules.Enemies.Most)];

    /// <summary>
    /// An npc's or encounter's enemies (<c>BattleSetup.FillEnemies</c>, <c>0x80009374</c>): first each kind's least, in the kinds'
    /// order (<c>BattleSetup.SureKinds</c>, <c>0x80008EC8</c>); then, unless that reached the party's most, for each kind
    /// whose most is above its least, a roll of 0 to the difference more, in order (<c>BattleSetup.ChooseKinds</c>,
    /// <c>0x800090A4</c>), stopping at the party's most or the combat record's (1.0's 12), and none at all if it comes to fewer than the party's least.
    /// Then, where the party's level is below the enemies' average, each kind loses a share by how far below
    /// (<c>BattleSetup.TrimByLevel</c>, <c>0x800088E4</c>); and a list come to nothing is the fallback alone, the
    /// combat record's Skeleton (<c>EntityList[0xBB]</c>).
    /// </summary>
    public IReadOnlyList<RecordId> FillEnemies(Characters.Party party, Func<RecordId, int> level, IRandom random, CombatRecord rules)
    {
        var (least, most) = Size;
        var room = rules.Enemies.Most;
        var list = new List<RecordId>();
        foreach (var kind in Enemies)
        {
            for (var i = 0; i < kind.Min; i++)
            {
                list.Add(kind.Entity);
                if (list.Count >= most || list.Count >= room)
                    goto Sure;
            }
        }
    Sure:
        // Sure ones that reached the most come to the most (ChooseKinds returns it, not the count): past it only for a most of 0,
        // which leaves the fallback.
        if (list.Count > most)
            list.RemoveRange(most, list.Count - most);
        // Twelve sure ones under the party's most would have the original write a thirteenth; no party has so many.
        if (list.Count < most && list.Count < room)
        {
            foreach (var kind in Enemies)
            {
                if (kind.Min >= kind.Max)
                    continue;
                var extra = random.Range(0, kind.Max - kind.Min);
                for (var i = 0; i < extra; i++)
                {
                    list.Add(kind.Entity);
                    if (list.Count >= most || list.Count >= room)
                        goto Trim;
                }
            }
            if (list.Count < least)
                list.Clear();
        }
    Trim:
        TrimByLevel(list, party, level, rules.Enemies.Trim);
        return list.Count == 0 ? [rules.Fallback] : list;
    }

    /// <summary>
    /// <c>BattleSetup.TrimByLevel</c>: where the party's average level is below the enemies', each kind in order loses
    /// a share of its count, truncated, from the front of the list: <paramref name="trim"/>'s by the party's level × its length over the
    /// enemies' (<see cref="EnemyCounts.Trim"/>, 1.0's 0.3, 0.2 or 0.1 by thirds). As
    /// the original's scan, an entry that moves up into a removed one's place is passed over.
    /// </summary>
    private void TrimByLevel(List<RecordId> list, Characters.Party party, Func<RecordId, int> level, IReadOnlyList<float> trim)
    {
        if (list.Count == 0 || party.Count == 0 || trim.Count == 0)
            return;
        var partyLevel = (byte)party.AverageLevel;
        var enemyLevel = list.Sum(level) / list.Count;
        if (enemyLevel == 0 || partyLevel >= enemyLevel)
            return;
        var share = trim[(int)(partyLevel * (float)trim.Count / enemyLevel)];
        foreach (var kind in Enemies)
        {
            var remove = (int)(list.Count(e => e == kind.Entity) * share);
            for (var j = 0; j < list.Count && remove > 0; j++)
            {
                if (list[j] != kind.Entity)
                    continue;
                list.RemoveAt(j);
                remove--;
            }
        }
    }

    /// <summary>
    /// The arena by the terrain of the chunk the battle starts in (<c>BattleSetup.ChooseArena</c>, <c>0x80008698</c>), from
    /// the terrain's record (<see cref="TerrainRecord.Arenas"/>): one of its group by a roll over it, or with two groups, a d2 first, 1
    /// for the first. The roll over a group's places is the original's over its range of arena numbers. Null where the terrain chooses
    /// none, which keeps the last battle's.
    /// </summary>
    public RecordId? ChooseArena(PluginSet plugins, IRandom random)
    {
        // A script's own battle (not one against the npc talking) takes arena 0 when it names none (encounterDat_func).
        if (Source == BattleSource.Script && Party is null)
            return plugins.Singleton<CombatRecord>().DefaultArena;
        if (Terrain is not { } terrain || plugins.TryGet<TerrainRecord>(terrain)?.Arenas is not { Count: > 0 } arenas)
            return null;
        var group = arenas.Count > 1 && random.RollD(1, 2) != 1 ? arenas[1] : arenas[0];
        return group.Count == 0 ? null : group[random.Range(0, group.Count - 1)];
    }
}
