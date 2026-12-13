using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// What a skill is checked for (docs/systems/characters.md#skill-checks): each a <see cref="SkillCheck"/>, named by what the engine asks it for. The engine asks the
/// first skill that has one, in slot order (skills, then weapon skills); a recipe's craft check is its own skill's.
/// </summary>
/// <param name="Script">
/// The party's check that a script's <c>check.skill</c> (and a trigger's) reads, 0 to 21 (<c>Party::SkillCheck</c>,
/// <c>dialougSkillCheck</c>). None, and the check is 0: 1.0's Stealth check is a stub.
/// </param>
/// <param name="Lock">
/// Who picks a lock and the Stamina it costs (<c>Party::Lockpicking</c>, <c>0x80078100</c>). Nothing is rolled: the lock opens when the picker's
/// level, counted up to <see cref="LockLevels.Most"/>, less 1 reaches its level. It needs <paramref name="LockLevels"/> beside it.
/// </param>
/// <param name="Trap">Who disarms a trap, what they roll and its Stamina (<c>Party::DisarmSkill</c>); the step must reach the trap's level.</param>
/// <param name="Harvest">
/// The share of a herb, spice or gem source the party takes (<c>Party::HarvestSkill</c>): the total times d100 ÷ 100, held to 0–1, in
/// single precision. Nothing's step is read.
/// </param>
/// <param name="SecretDoor">The search for a secret door (<c>Party::SecretLock</c>); the step must reach the door's level.</param>
/// <param name="Craft">
/// A recipe of this skill (<see cref="RecipeRecord.Skill"/>): the member the menu picked rolls it, and the step must reach the
/// recipe's (<c>Party::CraftPotion</c>, <c>Party::CraftArmor</c>).
/// </param>
/// <param name="Ambush">
/// The battle's ambush roll (<c>Party.BattleAmbushRoll</c>, <c>0x80076C60</c>): its step moves the party's spawns; with no one to
/// roll, the spawns stay as an ambush has them.
/// </param>
/// <param name="Barter">
/// Who barters as a shop opens, and the Stamina it costs (<c>Party::Barter</c>): nothing is rolled. Their level is set against the
/// shopkeeper's in the same skill; with no one, or without the Stamina, the party's counts as 0.
/// </param>
/// <param name="Appraise">
/// Who judges a shop's prices, and the total they judge by (<c>Party::ApraisePrice</c>, <see cref="InventoryRecord.Appraisal"/>).
/// Nothing is rolled or paid.
/// </param>
/// <param name="LockLevels">How far the <paramref name="Lock"/> check's picker reaches, and how far beyond them a lock is said to be.</param>
public sealed record SkillChecks(
    SkillCheck? Script = null,
    SkillCheck? Lock = null,
    SkillCheck? Trap = null,
    SkillCheck? Harvest = null,
    SkillCheck? SecretDoor = null,
    SkillCheck? Craft = null,
    SkillCheck? Ambush = null,
    SkillCheck? Barter = null,
    SkillCheck? Appraise = null,
    LockLevels? LockLevels = null);

/// <summary>
/// How far a lock's picker reaches (<c>Party::Lockpicking</c>, <c>0x80078100</c>, docs/systems/characters.md#skill-checks), beside the lock check. A lock is
/// beyond the picker by its level less theirs, as a signed byte, 0 for a lock at their level; the line says how far.
/// </summary>
/// <param name="Most">
/// The level a picker's skill is counted up to, and the lock's level that's far beyond anyone, whoever picks it: 1.0's 10 (<c>0x80078158</c>,
/// <c>0x80078194</c>).
/// </param>
/// <param name="ALittle">A lock fewer levels than this beyond the picker is "a little" beyond them: 3 (<c>0x800781C8</c>).</param>
/// <param name="Definitely">Fewer than this, "definitely"; this or more, "far": 6 (<c>0x800781D0</c>).</param>
public sealed record LockLevels(int Most, int ALittle, int Definitely);

/// <summary>
/// A check of a skill (docs/systems/characters.md#skill-checks): who in the party makes it, the total they make it with, and the Stamina it costs. The total is
/// the skill's level × <see cref="PerLevel"/>, each of <see cref="Stats"/> × its weight, and <see cref="Plus"/>, as 16 bits. The
/// check rolls a d100: below the total, the margin (the total less the roll) goes through the progression's step table
/// (<see cref="ProgressionRecord.Steps"/>) to a step of 1 to 21; at or above it, the check fails, 0.
/// </summary>
/// <param name="Who">Who makes it.</param>
/// <param name="Living">Only the living count.</param>
/// <param name="PerLevel">What each level of the skill adds to the total.</param>
/// <param name="Stats">What each point of a stat adds, by stat; the modified values.</param>
/// <param name="Plus">What's added to the total.</param>
/// <param name="Summed">
/// With <see cref="SkillCheckWho.Party"/>, the skill's level is everyone's summed, rather than the best (<c>Party::SkillCheck</c>'s
/// Loremaster and Diplomat).
/// </param>
/// <param name="Inverted">
/// The step is the roll's less the total, and never fails: a high total gives a low step. 1.0's party checks of most skills work so,
/// which the base plugin keeps.
/// </param>
/// <param name="PassesAtTotal">A roll equal to the total passes too, at a margin of 0 (1.0's Perform, <c>Combatant.StartTroubadour</c>).</param>
/// <param name="NeedsSkill">No one makes it whose level is 0: the check is 0 (1.0's Troubadour).</param>
/// <param name="Forgotten">
/// A script's check: the map object that started the script doesn't remember it, so each run rolls again (1.0's Troubadour,
/// <c>dialougSkillCheck</c>).
/// </param>
/// <param name="Stamina">What it costs, and when; none, and it's free.</param>
/// <param name="SecondRoll">A first roll can lead to a second, which counts in its place.</param>
public sealed record SkillCheck(
    SkillCheckWho Who = SkillCheckWho.MostSkilled,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Living = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int PerLevel = 0,
    IReadOnlyDictionary<RecordId, int>? Stats = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Plus = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Summed = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Inverted = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PassesAtTotal = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NeedsSkill = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Forgotten = false,
    SkillStamina? Stamina = null,
    SkillCheckSecondRoll? SecondRoll = null);

/// <summary>Who in the party makes a check.</summary>
public enum SkillCheckWho
{
    /// <summary>The member with the highest modified level in the skill, the later on a tie, dead or not (<c>Party::GetMostSkilledMember</c>); none in an empty party.</summary>
    MostSkilled,
    /// <summary>
    /// The member with the highest modified level above 0, the first on a tie, who has the Stamina the check costs at that level
    /// (<c>Party::DisarmSkill</c>, <c>Party.BattleAmbushRoll</c>); none if no one has.
    /// </summary>
    Able,
    /// <summary>The member whose total is the highest (<c>Party::SecretLock</c>).</summary>
    Best,
    /// <summary>
    /// The party together: each stat its best value, the skill its best level, or everyone's summed (<see cref="SkillCheck.Summed"/>),
    /// each as a byte. No one pays Stamina.
    /// </summary>
    Party,
    /// <summary>The member the menu picked: a craft check's, and a skill action's (docs/systems/characters.md#skill-actions). Asked of the party, no one makes it.</summary>
    Chosen,
}

/// <summary>
/// What a check costs in Stamina: <see cref="From"/> less the skill's level × <see cref="PerLevel"/>, at least <see cref="Least"/>.
/// Who can't pay it fails.
/// </summary>
/// <param name="Paid">When it's paid.</param>
public sealed record SkillStamina(
    int From,
    int Least = 0,
    int PerLevel = 1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] StaminaPaid Paid = StaminaPaid.OnPass)
{
    /// <summary>What it costs at <paramref name="level"/>.</summary>
    public int Cost(int level) => Math.Max(From - PerLevel * level, Least);
}

/// <summary>When a check's Stamina is paid.</summary>
public enum StaminaPaid
{
    /// <summary>Once the roll passes: then, without the Stamina, the check fails after all (<c>Party::DisarmDamage</c>).</summary>
    OnPass,
    /// <summary>Before the roll: without it, nothing is rolled (<c>Party::HerbHeal</c>).</summary>
    First,
}

/// <summary>
/// A first roll whose step reaches <see cref="From"/> is rolled again, and the second counts; under it, the check gives
/// <see cref="Below"/> (1.0's Diplomat: 3 and 2).
/// </summary>
public sealed record SkillCheckSecondRoll(int From, int Below);
