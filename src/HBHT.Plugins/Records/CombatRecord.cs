namespace HBHT.Plugins.Records;

/// <summary>
/// What combat keeps of content, there being one, <c>aidyn:combat/0</c>: the enemy a roll that comes to none fights, the arena a
/// script's battle takes by default, rounds, fields, enemy counts and rewards, the game over, the menus' words and the Shadow's rules. What's about one entity,
/// item or battle is on it (<see cref="EntityCombat"/>, <see cref="WeaponStats"/>, <see cref="ItemRecord"/>, and a battle's own rules,
/// <see cref="BattleRules"/>, on the script, npc or encounter that starts it). docs/systems/combat.md says where each is in the original.
/// </summary>
/// <param name="Fallback">The enemy a party's roll fights when it comes to none (<c>BattleSetup.FillEnemies</c>): a Skeleton.</param>
/// <param name="DefaultArena">
/// The Battle arena a script's battle takes when it names none, and a battle whose terrain chooses none before any other battle has
/// chosen one: the original's arena 0 (<c>Zones.ArenaChunks</c>, <c>0x800DCA74</c>), Battlefields A01.
/// </param>
/// <param name="LootGoldMultiplier">
/// What the gold a loot table rolls is multiplied by (<see cref="LootRecord.GoldMin"/>): 2, as a container doubles its roll
/// (<c>get_chest_loot</c>, a shift left by one) and a battle the sum of its chests' (<c>Combat.AddChestLoot</c>, <c>0x8005E0F0</c>).
/// </param>
/// <param name="GameOver">
/// What a lost battle plays (<c>Combat.StartGameOverScript</c>, <c>0x8001F860</c>): a script object's script, from it. With none, a lost
/// battle ends the game at once.
/// </param>
/// <param name="Text">
/// The combat menus' and Sense Aura's words, which the code keeps rather than a string table.
/// </param>
/// <param name="Round">Who has turns in a round, and the time one takes (docs/systems/combat.md#a-turn).</param>
/// <param name="Field">A combatant's field and reach (docs/systems/combat.md#a-turn).</param>
/// <param name="Enemies">How many enemies a battle has, and how many are on the field (docs/systems/combat.md#a-turn).</param>
/// <param name="Rewards">Who a won battle pays and for what (docs/systems/combat.md#a-turn).</param>
/// <param name="Improvement">
/// A weapon skill's chance to rise as it's used, by its modified level: each blow, shot and throw (<c>Combatant.GainSkillExperience</c>,
/// <c>0x80062650</c>). 1.0's: (8 − the level)² points under 6, else 5, half for a miss, a tenth of them on a d100.
/// </param>
/// <param name="Shadow">The Shadow's rules in any battle it's in (<c>gamecombat.cpp</c>'s Shadow functions). With none, no battle has them.</param>
/// <param name="Hitting">
/// How a blow lands (docs/systems/combat-actions.md#an-attack): each attack's chance, critical roll and damage, the shield's defence and protection. A battle needs
/// them; the base plugin's are 1.0's.
/// </param>
/// <param name="Ai">
/// The AI every combatant it plays plays by (docs/systems/combat-ai.md#the-ai-record), unless its entity names its own (<see cref="EntityCombat.Ai"/>): the base
/// plugin's <c>aidyn:ai/0</c>, 1.0's. Who leads the enemies and the arenas' flee points are this one's alone. A battle needs it.
/// </param>
/// <param name="Spawns">The arenas' convention for where combatants start (docs/systems/combat.md#the-arenas). A battle needs it.</param>
/// <param name="Fleeing">Whether the party may flee by where the battle comes from (docs/systems/combat.md#in-and-out). A battle needs it.</param>
/// <param name="Loses">
/// Whose death loses a battle: the party's leader's (<c>TurnOrder.Advance</c>, <c>0x8006AC4C</c>), 1.0's, or only everyone's. Either way a
/// loss that ends the game heals the leader before the game over script (<c>Combat.StartGameOverScript</c>, <c>0x8001F860</c>).
/// </param>
/// <param name="Visuals">What a battle draws that's no one record's (docs/systems/combat-actions.md#what-the-bodies-hold). A battle needs them.</param>
/// <param name="FlaskSkill">
/// The weapon skill a flask's throw trains by <paramref name="Improvement"/>, at its modified level (<c>Combatant.ThrowFlask</c>,
/// <c>0x80065600</c>): Thrown, <c>aidyn:weaponskill/9</c>. A rule for every flask, so it's here beside the throw's chance
/// (<see cref="Hitting.Thrown"/>) rather than on each. With none, a throw trains nothing.
/// </param>
public sealed record CombatRecord(
    RecordId Id,
    [property: RefersTo(RecordTypes.Entity)] RecordId Fallback,
    [property: RefersTo(RecordTypes.Chunk)] RecordId DefaultArena,
    int LootGoldMultiplier,
    CombatText Text,
    RoundRules Round,
    FieldRules Field,
    EnemyCounts Enemies,
    BattleRewards Rewards,
    UseImprovement Improvement,
    GameOverScene? GameOver = null,
    ShadowRule? Shadow = null,
    Hitting? Hitting = null,
    [property: RefersTo(RecordTypes.Ai)] RecordId? Ai = null,
    SpawnRules? Spawns = null,
    BattleFleeing? Fleeing = null,
    BattleLoss Loses = BattleLoss.Leader,
    CombatVisuals? Visuals = null,
    [property: RefersTo(RecordTypes.WeaponSkill)] RecordId? FlaskSkill = null);

/// <summary>
/// What a battle draws that's no one record's (docs/systems/combat-actions.md#what-the-bodies-hold, docs/systems/combat.md#the-combat-struct):
/// the assets the code names, by their IDs, and where a body holds what it holds.
/// </summary>
/// <param name="Flask">
/// What a flask or a potion in hand is, and what a thrown flask flies as (<c>Combatant.EquipVisuals</c>, <c>0x80066AEC</c>, and
/// <c>Combatant.LoadWeaponScene</c>, <c>0x80066CF8</c>): <c>aidyn:scene/0x34C5</c>, whichever it is.
/// </param>
/// <param name="Notes">The Troubadour's notes over a performer's head (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>): <c>aidyn:scene/0x1ABB</c>.</param>
/// <param name="NotesRaise">How far the notes are raised in the world's Y after they're placed at the head (<c>RenderPlayers</c>, <c>0x80013DCC</c>, slot 2 alone): 1.</param>
/// <param name="Ring">The teardrop of the ring round a combatant's field (<c>CombatMarkers.Init</c>, <c>0x800854A8</c>): <c>aidyn:scene/0x0794</c>.</param>
/// <param name="Aim">The cylinder at a spell's, an area's or a flask's aim (<c>Combat.DrawTargetCounts</c>, <c>0x80021448</c>): <c>aidyn:scene/0x0797</c>.</param>
/// <param name="Digits">
/// The textures of the digits 0 to 9 the numbers over heads are made of (<c>CombatStatIndicator</c>, its table at <c>0x800E31C0</c>,
/// which its code fills): 16 × 16 and drawn upside down, 1.0's <c>aidyn:texture/</c> 22, 17, 21, 20, 15, 14, 19, 18, 13 and 16.
/// </param>
/// <param name="Locators">The locators of a body's actor that what it holds goes to.</param>
/// <param name="NoBody">
/// The body of an entity with a sheet and none of its own (<c>EntityDB::GetBorg7</c>'s defaults): the bat, <c>aidyn:actor/0x2D4A</c>, a
/// radius of 0.55, at scale and height 1. Every base entity has a body, so only a mod's can want it.
/// </param>
public sealed record CombatVisuals(
    [property: RefersTo(RecordTypes.Scene)] RecordId Flask,
    [property: RefersTo(RecordTypes.Scene)] RecordId Notes,
    float NotesRaise,
    [property: RefersTo(RecordTypes.Scene)] RecordId Ring,
    [property: RefersTo(RecordTypes.Scene)] RecordId Aim,
    [property: RefersTo(RecordTypes.Texture)] IReadOnlyList<RecordId> Digits,
    HeldLocators Locators,
    EntityBody NoBody);

/// <summary>
/// The locators of a body's actor that what it holds goes to (<c>Body.AttachmentDefaultLocators</c>, <c>0x800CDC0C</c>, read from the ROM;
/// and <c>Combatant.EquipVisuals</c>, <c>0x80066AEC</c>, for a bow).
/// </summary>
/// <param name="Hand">The weapon, the arrow or the flask: 0.</param>
/// <param name="Arm">The shield: 2.</param>
/// <param name="Bow">
/// A bow, held in place of the shield, its arrow in <paramref name="Hand"/>: 1. A body whose bow hand is the other
/// (<see cref="EntityBody.BowHand"/>) holds the bow at <paramref name="Hand"/> and the arrow here.
/// </param>
/// <param name="Head">The Troubadour's notes: 3.</param>
public sealed record HeldLocators([property: KeepZero] int Hand, [property: KeepZero] int Arm, [property: KeepZero] int Bow, [property: KeepZero] int Head);

/// <summary>
/// The Shadow's rules, in any battle it's in (<c>Combat.ShadowSlot</c>, <c>0x800D94CC</c>, set as its combatant is made): ADR 0008's
/// layer 3, a feature on the entity with its item. docs/hardcoded-content.md's "The Shadow" has the original's.
/// </summary>
/// <param name="Entity">The Shadow.</param>
/// <param name="Item">What the party carries for it to merge rather than vanish: the Horn of Kynon.</param>
/// <param name="Merges">Whom it merges with: Alaron.</param>
/// <param name="Radius">
/// How far its aura reaches, and within which a combatant's field is held to 1 (<c>Combat.NearShadow</c>, <c>0x80023F34</c>) and the
/// AI's paths are cut (<c>EnemyAI.ShadowSmoothPath</c>, <c>0x8005A734</c>): 10.
/// </param>
/// <param name="VanishRounds">
/// Round ends its aura works without the item; at the next it vanishes (<c>Combat.ShadowAura</c>, <c>0x80023AD0</c>): 4.
/// </param>
/// <param name="MergeReach">What its body's and the merger's radii are lengthened by for them to touch, and merge.</param>
/// <param name="Dexterity">Its base Dexterity as it's made while the party carries the item, which gives it the turns to reach him.</param>
/// <param name="Boost">What the merger gains.</param>
/// <param name="Harms">Whom its aura hurts (<c>Combat.ShadowAura</c>): all but those of chaos. With none, everyone.</param>
public sealed record ShadowRule([property: RefersTo(RecordTypes.Entity)] RecordId Entity, [property: RefersTo(RecordTypes.Item)] RecordId Item, [property: RefersTo(RecordTypes.Entity)] RecordId Merges, float Radius, int VanishRounds, float MergeReach,
    int Dexterity, ShadowBoost Boost, TargetFilter? Harms = null);

/// <summary>
/// What merging with the Shadow gives (<c>Combat.ShadowMergeBoost</c>): <paramref name="Stats"/> added to the merger's base,
/// <paramref name="Protection"/> to its protection; for each skill the Shadow has, the merger's raised by the difference, or by
/// <paramref name="Least"/> if that isn't positive; each of the Shadow's spells learned, or raised the same way to at most
/// <paramref name="SpellCap"/>; then <paramref name="Merged"/> set.
/// </summary>
/// <param name="Stats">The stats it adds to the merger's base.</param>
/// <param name="Protection">What it adds to the merger's protection.</param>
/// <param name="Least">The least it raises a skill or spell by.</param>
/// <param name="SpellCap">The most a spell is raised to.</param>
/// <param name="Merged">Set once it's done.</param>
public sealed record ShadowBoost(IReadOnlyList<StatGain> Stats, int Protection, int Least, int SpellCap, [property: RefersTo(RecordTypes.Flag)] RecordId Merged);

/// <summary>A stat (<c>aidyn:stat/n</c>) raised by so much.</summary>
/// <param name="Stat">The stat.</param>
/// <param name="Amount">How much it's raised by.</param>
public sealed record StatGain([property: RefersTo(RecordTypes.Stat)] RecordId Stat, int Amount);

/// <summary>
/// The game over: the script of the script object <paramref name="ScriptObject"/> (the Dreamscape's), started from it as a cut-scene. The
/// original names the script and starts it from the first script object in the Dreamscape's map that plays it, which the importer finds.
/// </summary>
/// <param name="ScriptObject">The script object the game-over script is started from.</param>
public sealed record GameOverScene([property: RefersTo(RecordTypes.MapObject)] RecordId ScriptObject);

/// <summary>
/// How a battle ended: what <c>battle.ended</c>'s <see cref="ScriptOp.CheckOutcome"/> asks, and what the core carries out after it
/// (<c>Combat.StateVictory</c>, <c>Combat.StateDefeat</c>, <c>Combat.Exit</c>).
/// </summary>
public enum BattleOutcome
{
    /// <summary>It hasn't.</summary>
    None,

    /// <summary>Won (state 12): the post-battle windows, then trek where it began.</summary>
    Won,

    /// <summary>Lost (state 13, then 21): the game over script.</summary>
    Lost,

    /// <summary>Lost, but not the game's end (<see cref="BattleRules.NonLethal"/>): trek the next morning.</summary>
    Spared,

    /// <summary>Fled (state 20): trek at the farthest breadcrumb.</summary>
    Fled,

    /// <summary>The Shadow vanished (states 29 and 30): trek where the battle began, with nothing won.</summary>
    Vanished,

    /// <summary>The Shadow merged with its merger (state 17): what follows is <c>battle.ended</c>'s triggers', its cinematic in the base game.</summary>
    Merged,
}

/// <summary>
/// A battle's own rules (docs/systems/combat.md#a-battles-own-rules), on what starts it: a script's <see cref="ScriptRecord.BattleRules"/>, an npc's or an encounter's
/// <see cref="PartyObject.BattleRules"/>. The original keys them by the battle's encounter flag (<c>Combat.ApplyFleeRuleByFlag</c>,
/// <c>0x800D26A0</c>; <c>Combat.NonLethal</c>, <c>0x800DA0DC</c>; <c>Combat.Exit</c>'s branch, <c>0x80023060</c>), which is the one
/// its source gives, so the importer puts them on each source of that flag: the Goblin Ambush's (978) on script <c>0x0365</c> and its
/// three npcs, Lugash's (5250) on script <c>0x04D1</c>, the Marquis's (3749) on his npc.
/// </summary>
/// <param name="Flee">
/// Whether the party can flee, with the last word over the bosses' (<c>Combat.ApplyFleeRuleByFlag</c>): the Goblin Ambush forbids it,
/// Lugash's and the Marquis's fights allow it. Null leaves it to the battle's source and its enemies.
/// </param>
/// <param name="NonLethal">
/// Losing isn't the game's end: the party's defeat line has <paramref name="SparedLine"/> over it, then after <paramref name="SparedFrames"/>
/// the screen fades, the encounter flag is set, the party fought is remembered, and the clock goes on to <paramref name="Wakes"/> the next
/// day (<c>Combat.StateDefeat</c>, <c>0x80022590</c>); then trek.
/// </param>
/// <param name="WinsQuietly">A win shows no victory line (<c>TurnOrder.Victory</c>).</param>
/// <param name="Speaker">Whose portrait the non-lethal defeat line shows: Alaron.</param>
/// <param name="HealsLeader">The party's first member is healed in full as the battle starts (<c>Combat.Init</c>, <c>0x80022D1C</c>).</param>
/// <param name="KeelOver">A member who keels over after so many hits rather than dying (<c>Combatant.ShadowFightTrick</c>, <c>0x80065DCC</c>).</param>
/// <param name="SparedLine">
/// A non-lethal loss's line, held for good under <paramref name="Speaker"/>'s portrait over the party's (<c>TurnOrder.Defeat</c>): the
/// Goblin Ambush's is the combat strings' <c>0x74</c>. With none, the party's line alone.
/// </param>
/// <param name="SparedFrames">
/// The frames a non-lethal loss holds the field before the screen fades (<c>Combat.StateDefeatWait</c>, <c>0x80022998</c>): 120, 1.0's,
/// unless it says.
/// </param>
/// <param name="Wakes">
/// The hour of the next day a non-lethal loss moves the clock on to, whatever the hour (<c>World.SetDate</c>, <c>0x8007B914</c>): the Goblin
/// Ambush's 6. With none, the clock stays where it is.
/// </param>
public sealed record BattleRules(bool? Flee = null, bool NonLethal = false, bool WinsQuietly = false, [property: RefersTo(RecordTypes.Entity)] RecordId? Speaker = null,
    bool HealsLeader = false, KeelOver? KeelOver = null, string? SparedLine = null, int SparedFrames = BattleRules.DefaultSparedFrames,
    int? Wakes = null)
{
    /// <summary>The frames a non-lethal loss holds when its rules don't say: 1.0's 120 (<c>Combat.StateDefeatWait</c>, <c>0x80022998</c>).</summary>
    public const int DefaultSparedFrames = 120;
}

/// <summary>
/// A member held up in a battle with its own rules (<c>Combatant.ShadowFightTrick</c>, <c>0x80065DCC</c>, the Goblin Ambush's hold on
/// Alaron): each blow that would hurt <paramref name="Member"/> takes 1 hit point instead, and the <paramref name="Hits"/>th takes its
/// Strength to 0, so it can't act.
/// </summary>
/// <param name="Member">The member it holds up.</param>
/// <param name="Hits">Which blow takes its Strength to 0.</param>
public sealed record KeelOver([property: RefersTo(RecordTypes.Entity)] RecordId Member, int Hits);

/// <summary>
/// The combat menus' words and Sense Aura's, which 1.0 keeps as C strings in its code segment, not in a string table; the skills'
/// rows are their actions' (<see cref="SkillAction.Name"/>, docs/systems/characters.md#skill-actions). A Sense Aura line's numbers and element are
/// <c>{name}</c> placeholders (<see cref="SenseAuraText"/>), where the ROM has printf's.
/// </summary>
/// <param name="NoSpells">What C-down's list says when it has no spells or skills (<c>CombatMenu.OpenSpells</c>), <c>0x800D4858</c>.</param>
/// <param name="NoItems">What C-up's list says when it has no potions or item spells (<c>CombatMenu.OpenItems</c>), <c>0x800D4834</c>.</param>
/// <param name="Aura">Sense Aura's popup.</param>
public sealed record CombatText(
    string NoSpells,
    string NoItems,
    SenseAuraText Aura);

/// <summary>
/// The lines of Sense Aura's popup (<c>Entity.SenseAura</c>, <c>0x80070070</c>), a line more at each power over 0, 2, 4, 6 and 8
/// (<c>Entity.AppendResistanceLine</c>, <c>0x8006FFB0</c>, builds a resistance's).
/// </summary>
/// <param name="Follower">The line for a party member who isn't the leader, <c>0x800D3250</c>.</param>
/// <param name="Leader">The line for the party's leader, <c>0x800D325C</c>.</param>
/// <param name="HitPoints">The total hit points, at <c>{hitPoints}</c>, <c>0x800D3264</c>.</param>
/// <param name="Level">The level, at <c>{level}</c>, <c>0x800D3278</c>.</param>
/// <param name="Protection">The armor's total protection, at <c>{protection}</c>, <c>0x800D3284</c>.</param>
/// <param name="Immune">A resistance line, with the element's name at <c>{element}</c>, for a multiplier of 0 or less, <c>0x800D3214</c>.</param>
/// <param name="Resistant">A resistance line for a multiplier above 0 and below <paramref name="ResistantBelow"/>, <c>0x800D3224</c>.</param>
/// <param name="Vulnerable">A resistance line for a multiplier of <paramref name="ResistantBelow"/> or more, <c>0x800D3234</c>.</param>
/// <param name="ResistantBelow">
/// The float the resistance's multiplier (<c>Resistance.Damage</c>) is compared with (<c>0x800D3248</c>): 2.0. A line shows only for an
/// element the entity has a resistance entry for, by the element's name (<see cref="ElementRecord.Name"/>).
/// </param>
public sealed record SenseAuraText(
    string Follower,
    string Leader,
    string HitPoints,
    string Level,
    string Protection,
    string Immune,
    string Resistant,
    string Vulnerable,
    float ResistantBelow)
{
    /// <summary>The placeholders the lines are filled at.</summary>
    public const string HitPointsName = "{hitPoints}", LevelName = "{level}", ProtectionName = "{protection}", ElementName = "{element}";
}
