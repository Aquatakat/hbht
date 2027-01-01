using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// How big an effect is at a cast's level: <c>flat + perLevel × level</c>, truncated (ADR 0020). The level is the cast's
/// effective level: the lower of the spell's level and the caster's Wizard, an item's own level, or a potion's, 0.
/// </summary>
/// <param name="Flat">The part that doesn't depend on the level.</param>
/// <param name="PerLevel">What each level adds before truncation; may be a fraction.</param>
public sealed record Magnitude(int Flat = 0, float PerLevel = 0)
{
    public int At(int level) => Flat + (int)(PerLevel * level);

    public static Magnitude Fixed(int amount) => new(amount);

    public static Magnitude Per(float perLevel) => new(0, perLevel);
}

/// <summary>Dice: <c>Count</c>d<c>Sides</c>, plus <c>Flat</c>.</summary>
/// <param name="Count">How many dice.</param>
/// <param name="Sides">How many sides each has.</param>
/// <param name="Flat">Added to the total.</param>
public sealed record Dice(int Count, int Sides = 6, int Flat = 0);

/// <summary>Whom an effect is for, when a spell can be cast at either side (Wind's two faces).</summary>
public enum EffectFor
{
    /// <summary>Whoever the spell takes.</summary>
    Any,
    /// <summary>A target on the caster's side, or the caster.</summary>
    Allies,
    /// <summary>A target on the other side.</summary>
    Opponents,
}

/// <summary>
/// How long a spell's or potion's effects last, one timer for all of them, as the original keeps one a spell (<c>EffectRecord</c>,
/// <c>+0x08</c>). A record with none leaves nothing on its target: its effects happen once. Timers run in the game clock's ticks:
/// a combat round takes off 600 (<see cref="MagicRecord.RoundTicks"/>), trek the clock's.
/// </summary>
/// <param name="PerLevel">Ticks for each level of the cast: 1800 for a spell.</param>
/// <param name="Flat">Ticks whatever the level: 648,000 for a potion, 3 hours of game time.</param>
/// <param name="EndsWithBattle">It lasts until the battle ends, never running down: Wraith Touch.</param>
public sealed record EffectDuration(int PerLevel = 0, uint Flat = 0, bool EndsWithBattle = false)
{
    public uint At(int level) => EndsWithBattle ? uint.MaxValue : Flat + (uint)(PerLevel * level);
}

/// <summary>
/// One effect of a spell, a potion or an enchantment (ADR 0020): a type the core implements, with its parameters. A record lists
/// them in <c>effects</c>, each written with its <c>type</c>. Any spell, potion or flask may carry any type, which lands the same
/// way whatever carries it (docs/systems/magic.md#how-effects-land). A type no build knows loads as a plain <see cref="Effect"/>, which does nothing and is
/// reported.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", IgnoreUnrecognizedTypeDiscriminators = true)]
[JsonDerivedType(typeof(StatEffect), "stat")]
[JsonDerivedType(typeof(SkillEffect), "skill")]
[JsonDerivedType(typeof(ProtectionEffect), "protection")]
[JsonDerivedType(typeof(WardEffect), "ward")]
[JsonDerivedType(typeof(AspectEffect), "aspect")]
[JsonDerivedType(typeof(DamageEffect), "damage")]
[JsonDerivedType(typeof(DamagePerRoundEffect), "damagePerRound")]
[JsonDerivedType(typeof(PoisonEffect), "poison")]
[JsonDerivedType(typeof(HealPerRoundEffect), "healPerRound")]
[JsonDerivedType(typeof(HealEffect), "heal")]
[JsonDerivedType(typeof(ImmobiliseEffect), "immobilise")]
[JsonDerivedType(typeof(CharmEffect), "charm")]
[JsonDerivedType(typeof(FieldRadiusEffect), "fieldRadius")]
[JsonDerivedType(typeof(MoraleEffect), "morale")]
[JsonDerivedType(typeof(StaminaEffect), "stamina")]
[JsonDerivedType(typeof(WeatherEffect), "weather")]
[JsonDerivedType(typeof(CureEffect), "cure")]
[JsonDerivedType(typeof(DispelEffect), "dispel")]
[JsonDerivedType(typeof(PartOfDayEffect), "partOfDay")]
[JsonDerivedType(typeof(CheatDeathEffect), "cheatDeath")]
[JsonDerivedType(typeof(ReflectEffect), "reflect")]
[JsonDerivedType(typeof(DrainStatEffect), "drainStat")]
[JsonDerivedType(typeof(BanishEffect), "banish")]
[JsonDerivedType(typeof(FleeEffect), "flee")]
[JsonDerivedType(typeof(TeleportEffect), "teleport")]
[JsonDerivedType(typeof(SenseAuraEffect), "senseAura")]
[JsonDerivedType(typeof(RevealPhaseEffect), "revealPhase")]
[JsonDerivedType(typeof(BlastEffect), "blast")]
[JsonDerivedType(typeof(CorrodeEffect), "corrode")]
[JsonDerivedType(typeof(RestoreStatEffect), "restoreStat")]
[JsonDerivedType(typeof(PerformanceEffect), "performance")]
[JsonDerivedType(typeof(LuaEffect), "lua")]
public record Effect
{
    /// <summary>Whom it's for, when the spell can take either side.</summary>
    [JsonPropertyOrder(1)]
    public EffectFor For { get; init; }

    /// <summary>Every effect's <c>type</c>, as a record writes it, by its class.</summary>
    private static readonly Dictionary<Type, string> TypeNames = typeof(Effect).GetCustomAttributes(typeof(JsonDerivedTypeAttribute), false)
        .Cast<JsonDerivedTypeAttribute>().ToDictionary(a => a.DerivedType, a => (string)a.TypeDiscriminator!);

    /// <summary>The types an effect can be, as records write them.</summary>
    public static IReadOnlyCollection<string> Types => TypeNames.Values;

    /// <summary>An effect's <c>type</c>, as a record writes it; null for one no build knows.</summary>
    public static string? TypeOf(Effect effect) => TypeNames.GetValueOrDefault(effect.GetType());
}

/// <summary>
/// The effects that don't work in a battle while the entity that says so is in it (<see cref="EntityCombat.Bars"/>), whoever they're
/// from: a barred effect of a potion, a flask or a spell doesn't land, a spell that has one fails once it's cast, and a skill's action
/// that has one is refused. 1.0's Shadow bars healing (<c>Entity.HealPercent</c>, <c>0x800715DC</c>) and Teleportation
/// (<c>Combatant.ResistRoll</c>, <c>0x80064298</c>). What already lasts on someone goes on.
/// </summary>
/// <param name="Effects">The effects' types, as records write them: <c>heal</c>, <c>teleport</c>.</param>
/// <param name="Says">What the battle says of a skill's action it refuses; with none, that it failed.</param>
public sealed record EffectBar([property: OneOf("effect")] IReadOnlyList<string> Effects, string? Says = null);

/// <summary>
/// Changes a stat's base and modified values while it lasts (<c>Entity.AddStat</c>, <c>CharStats::AddModdedMagic</c>), so
/// Endurance's changes the maximum hit points too. It can't take Endurance, or the Level while Endurance is 0, below 1, nor
/// change a dead character's. The ten stat spells (2 a level) and the Strength and Dexterity potions (10).
/// </summary>
/// <param name="Stat">One of <c>aidyn:stat/0</c>–<c>6</c>.</param>
/// <param name="Amount">What it adds to the stat at the cast's level; negative lowers it.</param>
public sealed record StatEffect([property: RefersTo(RecordTypes.Stat)] RecordId Stat, Magnitude Amount) : Effect;

/// <summary>Changes a skill's modified level while it lasts. The Stealth spell (6 a level) and the Clarity, Charisma and Stealth potions (3).</summary>
/// <param name="Skill">One of <c>aidyn:skill/0</c>–<c>11</c>.</param>
/// <param name="Amount">What it adds to the skill at the cast's level; negative lowers it.</param>
public sealed record SkillEffect([property: RefersTo(RecordTypes.Skill)] RecordId Skill, Magnitude Amount) : Effect;

/// <summary>
/// Changes protection (the sheet's, <c>entity+0x14</c>'s <c>+2</c>) while it lasts. The shields (2 a level), the Defence potion (15)
/// and the Acid flask's corrosion, which <see cref="CorrodeEffect"/> sizes.
/// </summary>
/// <param name="Amount">What it adds to protection at the cast's level; negative lowers it.</param>
/// <param name="Leaves">
/// What stays when it ends. The original's Spirit and Starlight Shield take off only a level of the two they put on
/// (<c>0x800707EC</c>), so each cast leaves a level of protection for good; the user kept it.
/// </param>
public sealed record ProtectionEffect(Magnitude Amount, Magnitude? Leaves = null) : Effect;

/// <summary>Adds to the target's resist roll against one school's spells while it lasts (<c>Combatant.ResistBonusFromEffects</c>). The four vs. spells, 6 a level.</summary>
/// <param name="School">The school (<c>aidyn:school/n</c>) whose spells the target resists better.</param>
/// <param name="Amount">What it adds to the resist roll at the cast's level.</param>
public sealed record WardEffect([property: RefersTo(RecordTypes.School)] RecordId School, Magnitude Amount) : Effect;

/// <summary>
/// The target is of another aspect while it lasts, for whatever goes by it: how it fights and casts by the time of day and the moon, its morale, what it can put on, and the icon the
/// menus show. The base game has none, and the bugfix mod's Aspect Potion does.
/// </summary>
/// <param name="Becomes">Which aspect (<c>aidyn:aspect/n</c>) each becomes. One that isn't here stays as it is.</param>
public sealed record AspectEffect([property: RefersTo(RecordTypes.Aspect)] IReadOnlyDictionary<RecordId, RecordId> Becomes) : Effect;

/// <summary>
/// Damage, once: (the cast's margin + <see cref="DiceCount"/>) d6, times the target's resistances to the spell
/// (<c>Combatant.SpellDamage</c>). The spell's school and aspect always meet resistances; these elements add to them.
/// </summary>
/// <param name="DiceCount">How many dice over the margin: the damage byte (Lightning's 2), or a level each (Fireball's).</param>
/// <param name="Elements">Elements the damage also has, which the target's resistances to them multiply by (<c>aidyn:element/n</c>).</param>
public sealed record DamageEffect(Magnitude DiceCount, [property: RefersTo(RecordTypes.Element)] IReadOnlyList<RecordId> Elements) : Effect;

/// <summary>Damage each round while it lasts, no more than the target's hit points (<c>Entity.AgeEffects</c>). Immolation and Acid Bolt 1d6, Web of Starlight 2d6.</summary>
/// <param name="Dice">What it rolls each round.</param>
public sealed record DamagePerRoundEffect(Dice Dice) : Effect;

/// <summary>Takes Endurance each round while it lasts, up to what it has, and not while hit points are below it. Poison, half a level.</summary>
/// <param name="Amount">How much Endurance it takes each round at the cast's level.</param>
public sealed record PoisonEffect(Magnitude Amount) : Effect;

/// <summary>
/// Heals <paramref name="Amount"/> at the level and <paramref name="PerMargin"/> times the cast's margin each round while it lasts, and
/// each time trek ages it; by day only if <see cref="DayOnly"/>. Photosynthesis, and the Ring of Healing worn: the margin.
/// </summary>
/// <param name="DayOnly">It heals only while it's day.</param>
/// <param name="Amount">What it heals at the cast's level, or none for just the margin's.</param>
/// <param name="PerMargin">Hit points for each point of the cast's margin after the resist step; a potion's margin is 0, an enchantment's its level.</param>
public sealed record HealPerRoundEffect(bool DayOnly = false, Magnitude? Amount = null,
    int PerMargin = 0) : Effect;

/// <summary>
/// Heals once: a share of the maximum hit points, drawn whole from <c>Low</c>–<c>High</c> percent (<c>Entity::HealByPotion</c>), the
/// Healing and Curing potions; or with <see cref="Amount"/>, that many hit points at the level, the Healer's Lay On Hands (5 + 2 a
/// level of Healer) and Heal With Herbs (4 a step of its check). Nothing where healing is barred (the Shadow's battle).
/// </summary>
/// <param name="Low">The least share of maximum hit points it heals, in percent.</param>
/// <param name="High">The most share of maximum hit points it heals, in percent.</param>
/// <param name="Amount">Hit points it heals at the cast's level, in place of the share. Null for the share.</param>
public sealed record HealEffect(
    int Low = 0,
    int High = 0,
    Magnitude? Amount = null) : Effect;

/// <summary>
/// The target can't act while it lasts, and counts toward the most enemies disabled at once (<see cref="MagicRecord.MostDisabled"/>).
/// Wall of Bones, Frozen Doom, Web of Starlight.
/// </summary>
/// <param name="Escape">
/// Each round the target escapes, ending the effect, when a d100 is under this times its Strength (Web of Starlight's 2), or
/// never with 0.
/// </param>
/// <param name="Immune">Entities it never holds: the Shadow.</param>
public sealed record ImmobiliseEffect(int Escape = 0, [property: RefersTo(RecordTypes.Entity)] IReadOnlyList<RecordId>? Immune = null) : Effect;

/// <summary>The target fights for the other side while it lasts, and counts toward <see cref="MagicRecord.MostDisabled"/>. Charming and the three Controls.</summary>
public sealed record CharmEffect : Effect;

/// <summary>Changes the field's radius while it lasts, at least 1 and at most 13 (<c>Combatant.UpdateRadius</c>). Haste (a level) and Stellar Gravity (less a level).</summary>
/// <param name="Amount">What it adds to the field's radius at the cast's level, in cells; negative shrinks it.</param>
public sealed record FieldRadiusEffect(Magnitude Amount) : Effect;

/// <summary>Changes an enemy's morale while it lasts, by no more than it has. Aura of Death and Solar Wrath (less a level).</summary>
/// <param name="Amount">What it takes off the enemy's morale at the cast's level; negative adds.</param>
public sealed record MoraleEffect(Magnitude Amount) : Effect;

/// <summary>
/// Moves Stamina, once. A loss takes no more than the target has; a gain restores up to its base, or with
/// <see cref="RestoresFully"/> all the way. Tap Stamina's two halves (2 a level), the Stamina potion.
/// </summary>
/// <param name="Amount">How much Stamina it moves at the cast's level; negative takes it.</param>
/// <param name="RestoresFully">A gain restores all the way to the base, not just up to it by <paramref name="Amount"/>.</param>
/// <param name="TargetsCaster">It's for the caster, not the target: Tap Stamina's gain. The caster gets the spell's record too.</param>
/// <param name="RaisesMaximum">
/// It raises the base and modified Stamina, uncapped, and nothing takes it back: Wind on an ally, as the original does
/// (<c>Entity.AddStaminaEffect</c>, <c>0x80072158</c>); the user kept it.
/// </param>
public sealed record StaminaEffect(Magnitude Amount, bool RestoresFully = false, bool TargetsCaster = false, bool RaisesMaximum = false) : Effect;

/// <summary>
/// Combat's class of bad weather (<c>World+4</c>: 0 none, 1 fog, 2 storm), which a throw's chance reads. Wind on an ally holds it
/// at none while it lasts, lifting the drawn fog too, and lets the weather's own back as it ends, the user's choice: its description
/// says it dispels fog. 1.0's sets it to fog as it ends and does nothing while it lasts (<c>AtEnd</c> 1, no <c>During</c>).
/// </summary>
/// <param name="During">The class while the effect lasts, or none to leave the weather's; at 0 the drawn fog lifts.</param>
/// <param name="AtEnd">The class the battle is set to as the effect ends, or none to go back to the weather's.</param>
public sealed record WeatherEffect(int? During = null, int? AtEnd = null) : Effect;

/// <summary>
/// Ends the target's effects of the named spells, once. Remove Poison and the Antidote (Poison), Restore (the six weakening spells)
/// and the Stamina potion (Exhaustion).
/// </summary>
/// <param name="Spells">The spells (<c>aidyn:spell/n</c>) whose effects it ends.</param>
/// <param name="BeatsMargin">Only those cast with a lower margin than this cast's: Remove Poison.</param>
public sealed record CureEffect([property: RefersTo(RecordTypes.Spell)] IReadOnlyList<RecordId> Spells, bool BeatsMargin = false) : Effect;

/// <summary>
/// Ends every effect of one school on the target, once, if the cast's margin times their number reaches the sum of their margins
/// (<c>Battle.Dispel</c>). A school whose record is <see cref="SchoolRecord.Undispellable"/> (the unschooled) takes nothing off, which is the port's rule: 1.0's dispels each name one of the other schools. The four dispels.
/// </summary>
/// <param name="School">The school (<c>aidyn:school/n</c>) whose effects it ends.</param>
public sealed record DispelEffect([property: RefersTo(RecordTypes.School)] RecordId School) : Effect;

/// <summary>
/// Holds the battle's part of the day at <paramref name="Part"/> while it lasts, ending everyone's effects that hold another part (<c>Entity.SetLight</c>,
/// <c>0x80071BDC</c>): Darkness night (<c>0x80071CAC</c>) and Light midday (<c>0x80071CB0</c>). The AI casts it only when the part it brings is against
/// other aspects than the part now (docs/systems/magic.md#the-ais-values).
/// </summary>
/// <param name="Part">The part of the day it holds.</param>
/// <param name="SkyHour">
/// The hour the sky eases to as it's cast, 0 to 24, ahead of the hour now or back (<c>World.SetTimeOfDayGoal</c> from <c>CombatSpellFx.Start</c>):
/// Darkness's 24, the coming midnight (1.0 at <c>0x8008C604</c>), and Light's 12, noon (0.5 at <c>0x8008C624</c>).
/// </param>
public sealed record PartOfDayEffect(PartOfDay Part, [property: KeepZero] float SkyHour) : Effect;

/// <summary>
/// When a hit would kill the target, it heals <paramref name="Amount"/> at the level and <paramref name="PerMargin"/> times the cast's
/// margin instead, and the effect ends. Cheat Death: twice the margin.
/// </summary>
/// <param name="Amount">What it heals at the cast's level, or none for just the margin's.</param>
/// <param name="PerMargin">Hit points for each point of the cast's margin after the resist step; a potion's margin is 0, an enchantment's its level.</param>
public sealed record CheatDeathEffect(Magnitude? Amount = null,
    int PerMargin = 0) : Effect;

/// <summary>Adds to the target's counter, which a resist roll spends to turn a spell away (<c>Combatant</c> <c>+0x28</c>). Mirror, 3 a level.</summary>
/// <param name="Amount">What it adds to the counter at the cast's level.</param>
public sealed record ReflectEffect(Magnitude Amount) : Effect;

/// <summary>Takes one of <see cref="Stats"/>, drawn, by <see cref="Dice"/> from its base and modified values while it lasts. Wraith Touch: Intelligence, Willpower, Dexterity or Strength by 2d6.</summary>
/// <param name="Stats">The stats (<c>aidyn:stat/n</c>) it draws one from.</param>
/// <param name="Dice">How much it takes.</param>
public sealed record DrainStatEffect([property: RefersTo(RecordTypes.Stat)] IReadOnlyList<RecordId> Stats, Dice Dice) : Effect;

/// <summary>Damage of (the cast's margin + the target's hit points) d6, once: Banishing.</summary>
public sealed record BanishEffect : Effect;

/// <summary>The target leaves the battle as one who flees, if the battle allows fleeing. Escape.</summary>
public sealed record FleeEffect : Effect;

/// <summary>The caster moves to the placed point, if no one stands there. Teleportation.</summary>
public sealed record TeleportEffect : Effect;

/// <summary>
/// Shows the target's name and details (<c>Entity.SenseAura</c>, <c>0x80070070</c>), each from the cast's level given, or never with
/// none. Sense Aura: 1, 3, 5, 7 and 9, in this order.
/// </summary>
/// <param name="Rank">Whether it leads the enemies or follows.</param>
/// <param name="HitPoints">Its maximum hit points.</param>
/// <param name="Level">Its Level.</param>
/// <param name="Resistances">Its first two resistances.</param>
/// <param name="Protection">Its protection.</param>
public sealed record SenseAuraEffect(int? Rank = null, int? HitPoints = null, int? Level = null, int? Resistances = null, int? Protection = null) : Effect;

/// <summary>Shows the moon's or the sun's phase on the HUD. Detect Moon Phase and Detect Sun Phase.</summary>
/// <param name="Solar">It shows the sun's phase; otherwise the moon's.</param>
public sealed record RevealPhaseEffect(bool Solar) : Effect;

/// <summary>What a burst is divided by, by how far off a combatant is in cells (<c>Combatant.FlaskExplosion</c>, <c>0x800652F8</c>).</summary>
public enum BurstFalloff
{
    /// <summary>The distance squared, at least 1: 1.0's, which keeps it in a byte, so from 16 cells it wraps.</summary>
    Square,
    /// <summary>The distance, in whole cells, at least 1.</summary>
    Distance,
    /// <summary>Nothing: everyone it reaches takes it whole.</summary>
    None,
}

/// <summary>
/// A blast, once (<c>Combatant.FlaskDamage</c>, <c>FlaskExplosion</c>): the dice, then each combatant takes its share of them by its
/// distance from where it bursts, from hit points, or from Stamina with <see cref="HitsStamina"/>. A flask's bursts where it lands, with
/// the dice its throw rolled; a spell's or a drunk potion's about its target, rolled as it lands. The four flasks, by the square.
/// </summary>
/// <param name="Dice">What the blast rolls.</param>
/// <param name="HitsStamina">It hurts Stamina rather than hit points.</param>
/// <param name="Falloff">What the dice are divided by for each; one whose share is under 1 takes nothing.</param>
/// <param name="Reach">How many cells off it reaches at most; with none, as far as a share is 1.</param>
public sealed record BlastEffect(Dice Dice, bool HitsStamina = false, BurstFalloff Falloff = BurstFalloff.Square, int? Reach = null) : Effect;

/// <summary>
/// A corrosion, bursting with any blast: a strength drawn, and each combatant whose share of it by its distance is 1 or more has its
/// protection changed by <paramref name="Amount"/> at that share, as at a cast's level, for the record's duration, instead of taking the
/// blast's share. The Acid flask: a point off for each.
/// </summary>
/// <param name="Strength">The strength: by the square, 1.0's falloff, it's the furthest squared distance it reaches.</param>
/// <param name="Amount">How much protection each combatant in reach loses at its share, as at a cast's level.</param>
/// <param name="Falloff">What the strength is divided by for each.</param>
/// <param name="Reach">How many cells off it reaches at most; with none, as far as a share is 1.</param>
public sealed record CorrodeEffect(Dice Strength, Magnitude Amount, BurstFalloff Falloff = BurstFalloff.Square, int? Reach = null) : Effect;

/// <summary>
/// Raises a stat that damage has lowered below its base back toward it, once, by the magnitude at the level, never past the base
/// (<c>Party::HealingFunc2</c>). The stat is one of <see cref="Stats"/>: a skill's action asks which, in this order; with one, it's
/// that. The Healer's Restore: 2 a step of its check, Intelligence, Willpower, Dexterity, Endurance, Strength or Stamina.
/// </summary>
/// <param name="Amount">How much it raises the stat at the cast's level.</param>
/// <param name="Stats">The stats (<c>aidyn:stat/n</c>) it can restore, in the order a skill's action asks.</param>
public sealed record RestoreStatEffect(Magnitude Amount, [property: RefersTo(RecordTypes.Stat)] IReadOnlyList<RecordId> Stats) : Effect;

/// <summary>
/// A performance through the battle (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>), a battle action's on its user alone: one
/// at a time in the battle, the performer paying <see cref="Stamina"/> as it starts (from Endurance what Stamina lacks) and
/// <see cref="StaminaPerRound"/> at each round's end, stopping with none; while it lasts every chance to hit, throw or cast is scaled,
/// its side's by <see cref="Allies"/> and the other's by <see cref="Opponents"/>, at the level (its check's step, at least 1). It
/// stops as the performer acts, changes weapon or action, is engaged, hurt or dies. The Troubadour's Perform: 3 Stamina and 1 a
/// round, × (1.05 + 0.01 a step) and × (0.95 − 0.01 a step). Anywhere else it does nothing. Performed or failed, its skill may rise by
/// <see cref="Improvement"/> (<c>Combatant.GainSmallExperience</c>, <c>0x8006620C</c>: (8 − the level)² points under 6, else 8), and with
/// none it doesn't, nor is anything rolled.
/// </summary>
/// <param name="Allies">What its side's chances are scaled by.</param>
/// <param name="Opponents">What the other side's chances are scaled by.</param>
/// <param name="Stamina">The Stamina the performer pays as it starts.</param>
/// <param name="StaminaPerRound">The Stamina the performer pays at each round's end.</param>
/// <param name="Improvement">How its skill may rise, or null for never.</param>
public sealed record PerformanceEffect(ChanceScale Allies, ChanceScale Opponents, int Stamina = 0, int StaminaPerRound = 0,
    UseImprovement? Improvement = null) : Effect;

/// <summary>Reserved for Phase 5's scripts (ADR 0008): a handler called with the cast. It does nothing until then, and loading reports it.</summary>
/// <param name="Script">The Lua file.</param>
/// <param name="Handler">The function in it.</param>
public sealed record LuaEffect(string Script, string Handler) : Effect;

/// <summary>Who a spell may be cast at, beyond its side and requirement: Banishing and Control Elem the elementals, Charming no Chaos.</summary>
/// <param name="Entities">Only these.</param>
/// <param name="NotCategories">None of these categories.</param>
public sealed record TargetFilter([property: RefersTo(RecordTypes.Entity)] IReadOnlyList<RecordId>? Entities = null, IReadOnlyList<EntityCategory>? NotCategories = null);

/// <summary>Who resists a spell (<c>Combatant.IsResistable</c>).</summary>
public enum Resisted
{
    /// <summary>No one: a buff, a dispel, Teleportation.</summary>
    Never,
    /// <summary>Every target: a spell at enemies, or a placed area such as Fireball.</summary>
    Always,
    /// <summary>A target on the other side: Wind.</summary>
    Opponents,
}

/// <summary>
/// Casting's numbers, which combat's rules take (<c>aidyn:magic/0</c>, ADR 0020): the cast's chance, the resist roll, a round's
/// ageing, and the rest.
/// </summary>
/// <param name="Casting">The chance to cast (<c>Combatant.CastChance</c>, <c>0x80063CA0</c>).</param>
/// <param name="Resist">The resist roll (<c>Combatant.ResistRoll</c>, <c>0x80064298</c>).</param>
/// <param name="RoundTicks">What a combat round takes off a timer (<c>EffectRecord.Age</c>).</param>
/// <param name="MostDisabled">
/// The most enemies charmed or held at once while reserves are still to come: a cast by the party's side past it fails
/// (<c>Combatant.CheckDisableLimit</c>, <c>0x80063A00</c>).
/// </param>
/// <param name="Improvement">
/// A known spell's chance to rise a level as it's cast, by its own level (<c>Combatant.ResolveCastRoll</c>, docs/systems/combat.md#a-turn): (5 − the level)²
/// points under 4, else 3, half for a failed cast, a tenth of them (<c>0x800D29F0</c>) on a d100.
/// </param>
/// <param name="MaxLevel">A spell's highest level.</param>
/// <param name="Cost">What a cast costs in Stamina, off the spell's own (<see cref="SpellRecord.Stamina"/>).</param>
/// <param name="LevelsPerTarget">
/// A by-level spell takes a target for each so many of the cast's levels, rounded up (<c>Combatant.SpellTargetCount</c>,
/// <c>0x80060818</c>): 2.
/// </param>
/// <param name="PotionMargin">
/// The margin a potion's or flask's effects land at, a byte, which a dispel and a cure that beats margins weigh: 255, as the original's
/// Antidote adds its Remove Poison. A lasting one's record keeps 0, as the original's potion record has no margin.
/// </param>
/// <param name="SpellEffects">A character's room for spells' effects (<c>entity+0x34</c>, 15).</param>
/// <param name="PotionEffects">A character's room for potions' effects (<c>entity+0x38</c>, 7).</param>
/// <param name="Refused">
/// The actor a refused or failed cast plays at its caster, whatever the spell (<c>CombatSpellFx.AddVisual</c>'s role 3,
/// <c>0x8008B8D8</c>).
/// </param>
/// <param name="Resisted">The actor a resisted cast plays at its target (role 4, <c>0x8008B8E0</c>).</param>
public sealed record MagicRecord(
    RecordId Id,
    CastChance Casting,
    ResistRoll Resist,
    int RoundTicks,
    int MostDisabled,
    UseImprovement Improvement,
    int MaxLevel,
    CastCost Cost,
    int LevelsPerTarget,
    int PotionMargin,
    int SpellEffects = 15,
    int PotionEffects = 7,
    [property: RefersTo(RecordTypes.Actor)] RecordId? Refused = null,
    [property: RefersTo(RecordTypes.Actor)] RecordId? Resisted = null);

/// <summary>
/// What a spell or potion shows and plays in a battle (<c>combatspellvisuals.cpp</c>, the role tables of <c>CombatSpellFx.AddVisual</c>):
/// actors that play their cast (request 5) once at the caster's and the target's feet, a scene that shows over the
/// target's head in turn with the battle's others while the effect lasts, and a spell's sound. Any may be missing. A potion's is its
/// own, not a spell's. See docs/systems/combat.md.
/// </summary>
/// <param name="Caster">A spell's actor at its caster (role 0, <c>CombatSpellFx.CasterActor</c>, <c>0x8008CB40</c>).</param>
/// <param name="Target">
/// A spell's actor at its target (role 1, <c>CombatSpellFx.TargetActor</c>, <c>0x8008CCE0</c>), or a potion's at the one who
/// drinks it or a flask's at each one its blast hurts (role 2, <c>CombatSpellFx.PotionActor</c>, <c>0x8008D038</c>).
/// </param>
/// <param name="HeadHigh">
/// The target's actor stands at the height of the target's entity rather than at its feet (<c>CombatSpellFx.TargetAtHead</c>,
/// <c>0x8008CCA8</c>): the charms, holds and drains.
/// </param>
/// <param name="Aura">
/// The scene shown at the target's locator 3 while the effect lasts (roles 5 and 6, <c>CombatSpellFx.AuraScene</c>,
/// <c>0x8008CE78</c>, and <c>PotionAura</c>, <c>0x8008D0FC</c>).
/// </param>
/// <param name="Sound">
/// A spell's: what the caster plays as its cast animation (request 5) starts, a refused cast's too (<c>Player.SetCastSound</c>,
/// <c>AudioKeys.PlaySpellCast</c>). Five spells have a sound and no actors. A potion has none in 1.0, and the port plays none for one.
/// </param>
public sealed record MagicPresentation(
    [property: RefersTo(RecordTypes.Actor)] RecordId? Caster = null,
    [property: RefersTo(RecordTypes.Actor)] RecordId? Target = null,
    bool HeadHigh = false,
    [property: RefersTo(RecordTypes.Scene)] RecordId? Aura = null,
    [property: RefersTo(RecordTypes.Sequence)] RecordId? Sound = null);

/// <summary>
/// The chance to cast: (each of <c>Stats</c>' modified value × its weight + each of <c>BaseStats</c>' base value × its weight + the cast's level ×
/// <c>Level</c>) × a factor, truncated, at least <c>Minimum</c>; 1.0's (Intelligence × 4 + the level × 6 + the caster's base Level), the
/// stats by record so a mod's counts (docs/systems/characters.md#a-mods-own-stats-and-skills). The factor is by the part of the day, unless the caster's aspect
/// has its own (<see cref="AspectRecord.Casting"/>, <see cref="AspectRecord.CastingByMoon"/>: Lunar's is by the moon). The roll against it is turned by <c>Critical</c> (docs/systems/combat-actions.md#an-attack), as a blow's: 1.0's Wizard, at
/// most a fifth of the chance.
/// </summary>
/// <param name="Stats">The weight of each stat's modified value (<c>aidyn:stat/n</c>).</param>
/// <param name="Level">The weight of the cast's level.</param>
/// <param name="Minimum">The least the chance is.</param>
/// <param name="ByPartOfDay">The factor the sum is multiplied by, by the part of the day.</param>
/// <param name="Critical">How the roll against it turns into a critical or a fumble, or null for none.</param>
/// <param name="BaseStats">The weight of each stat's base value (<c>aidyn:stat/n</c>).</param>
public sealed record CastChance([property: RefersTo(RecordTypes.Stat)] IReadOnlyDictionary<RecordId, int> Stats, int Level, int Minimum,
    DayFactors ByPartOfDay, CriticalRoll? Critical = null, [property: RefersTo(RecordTypes.Stat)] IReadOnlyDictionary<RecordId, int>? BaseStats = null);

/// <summary>
/// What a cast costs in Stamina (<c>0x80070EFC</c>): the spell's Stamina less <c>PerLevel</c> a level of the cast, at least <c>Least</c>.
/// 1.0's is a point a level, and 1.
/// </summary>
/// <param name="PerLevel">How much a level of the cast takes off the spell's Stamina.</param>
/// <param name="Least">The least a cast costs.</param>
public sealed record CastCost(int PerLevel, int Least);

/// <summary>
/// The resist roll's target: each of <c>Stats</c>' modified value × its weight + each of <c>BaseStats</c>' base value × its weight, plus wards;
/// 1.0's Willpower × 3 + Endurance + the base Level. A spell of an aspect's is times <c>SameAspect</c> or <c>OtherAspect</c> by the target's
/// aspect against the caster's.
/// </summary>
/// <param name="Stats">The weight of each stat's modified value (<c>aidyn:stat/n</c>).</param>
/// <param name="SameAspect">What the roll's target is multiplied by when the target has the caster's aspect, for a spell of an aspect.</param>
/// <param name="OtherAspect">What it's multiplied by when the target has another aspect.</param>
/// <param name="BaseStats">The weight of each stat's base value (<c>aidyn:stat/n</c>).</param>
public sealed record ResistRoll([property: RefersTo(RecordTypes.Stat)] IReadOnlyDictionary<RecordId, int> Stats, float SameAspect, float OtherAspect,
    [property: RefersTo(RecordTypes.Stat)] IReadOnlyDictionary<RecordId, int>? BaseStats = null);
