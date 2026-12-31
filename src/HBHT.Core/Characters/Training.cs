using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Characters;

/// <summary>
/// Someone who teaches: their skills and spells, as their entity record has them
/// (<c>init_skill_trainer</c>). A trainer teaches a skill or spell up to their own level of it. One with no sheet teaches
/// from the sheet of the entity it trains as (<see cref="EntityRecord.TrainsAs"/>), a mod's.
/// </summary>
public sealed class Trainer
{
    private Trainer(RecordId entity, CharacterSkills skills, IReadOnlyList<(SpellRecord Spell, int Level)> spells, bool free)
    {
        Entity = entity;
        Skills = skills;
        Spells = spells;
        Free = free;
    }

    public RecordId Entity { get; }

    /// <summary>Their skills, whose capped base levels are what they teach up to.</summary>
    public CharacterSkills Skills { get; }

    /// <summary>The spells they teach, up to these levels.</summary>
    public IReadOnlyList<(SpellRecord Spell, int Level)> Spells { get; }

    /// <summary>They charge no gold (<see cref="EntityRecord.TrainsFree"/>).</summary>
    public bool Free { get; }

    /// <summary>An entity with a sheet as a trainer, teaching from its own.</summary>
    public static Trainer From(EntityRecord entity, CharacterRules rules, Func<RecordId, SpellRecord> spells) =>
        From(entity, entity.CharacterSheet, rules, spells);

    /// <summary>
    /// <paramref name="keeper"/> as a trainer, teaching from <paramref name="sheet"/>'s skills and spells; who they are and whether they
    /// charge are the keeper's (<c>Trainer.From</c>, 0x80050a70).
    /// </summary>
    public static Trainer From(EntityRecord keeper, EntitySheet sheet, CharacterRules rules, Func<RecordId, SpellRecord> spells) => new(
        keeper.Id,
        new CharacterSkills(rules, [.. rules.Skills.Select(s => sheet.SkillLevel(s.Id) ?? s.Starts)]),
        [.. sheet.Spells.Select(s => (spells(s.Key), (int)(byte)s.Value))],
        keeper.TrainsFree);

    /// <summary>
    /// <paramref name="keeper"/> as a trainer, or null if it has nothing to teach from: no sheet of its own and none it trains as, as
    /// Fyrsil, the one sheetless entity a script trains with.
    /// </summary>
    public static Trainer? Of(EntityRecord keeper, CharacterRules rules, PluginSet plugins) =>
        SheetOf(keeper, plugins) is { } sheet ? From(keeper, sheet, rules, plugins.Get<SpellRecord>) : null;

    /// <summary>The sheet <paramref name="keeper"/> teaches from: its own, else that of the entity it trains as.</summary>
    public static EntitySheet? SheetOf(EntityRecord keeper, PluginSet plugins) =>
        keeper.Sheet ?? (keeper.TrainsAs is { } other ? plugins.TryGet<EntityRecord>(other)?.Sheet : null);

    /// <summary>What they teach, in the skill screen's order: the skills, weapon skills and shield they're above level 0 in.</summary>
    public IEnumerable<SkillId> SkillsOffered => Skills.Learnt;
}

/// <summary>Why training was refused, with the message the original shows.</summary>
public enum TrainingRefusal
{
    None,
    /// <summary>The character can never learn it ("SkillTrainCant"), or can't learn spells at all.</summary>
    CantLearn,
    /// <summary>The trainer knows it no better ("SkillTrainCantTeach").</summary>
    TrainerKnowsNoMore,
    /// <summary>It's at its most ("SkillTrainMax", "StatTrainMax").</summary>
    AtMost,
    /// <summary>The spell needs a higher Wizard skill.</summary>
    WizardTooLow,
    /// <summary>The spell is of another school.</summary>
    WrongSchool,
    /// <summary>Not enough experience, or at a trainer, gold. The original shows the prices.</summary>
    CantAfford,
}

/// <summary>A training price, or why it's refused (the <c>Confirm</c> of each training screen).</summary>
/// <param name="Exp">What it costs in experience.</param>
/// <param name="Gold">What it costs the party in gold. Always 0 after a battle.</param>
public readonly record struct TrainingQuote(TrainingRefusal Refusal, uint Exp, uint Gold)
{
    public bool Allowed => Refusal == TrainingRefusal.None;
}

/// <summary>
/// Spending experience on a character (<c>WidgetStatTrain</c>, <c>WidgetSkillTrain</c>,
/// <c>WidgetSpellTrain</c>). After a battle, with no trainer, a character raises its attributes,
/// the skills it's above level 0 in and the spells it knows, for experience alone. At a trainer, it
/// raises what the trainer teaches, up to the trainer's level, for less experience and gold, and
/// can learn new spells; attributes aren't offered.
/// </summary>
public static class Training
{
    /// <summary>What the skill screen lists: the trainer's skills, or the character's own above level 0.</summary>
    public static IEnumerable<SkillId> SkillsOffered(Character student, Trainer? trainer) =>
        trainer?.SkillsOffered ?? student.Skills.Learnt;

    /// <summary>
    /// What a skill's next level costs, whether or not it's allowed: the one price, which the training screens show and
    /// <see cref="QuoteSkill"/> asks. A skill that can never be learnt reads as level −1, so it costs nothing.
    /// </summary>
    public static (uint Exp, uint Gold) Price(Character student, SkillId skill, Trainer? trainer) =>
        Price(student.Skills.TrainingCost(skill), student.Skills.RawBase(skill), trainer, student.Rules);

    /// <summary>What a spell's next level costs, or learning it, whether or not it's allowed (<see cref="Price(Character, SkillId, Trainer?)"/>).</summary>
    public static (uint Exp, uint Gold) Price(Character student, SpellRecord spell, Trainer? trainer) =>
        student.FindSpell(spell.Id) is { } known
            ? Price(CharacterRules.TrainingCost(known.Level, spell.TrainingCost), known.Level, trainer, student.Rules)
            : Price(spell.TrainingCost, 0, trainer, student.Rules);

    // A trainer takes less experience, the price going through single precision, as the original's does, and gold, unless they're free.
    private static (uint Exp, uint Gold) Price(int exp, int level, Trainer? trainer, CharacterRules rules) =>
        ((uint)((float)(uint)exp * (trainer is null ? 1f : rules.Training.TrainerExp)),
            trainer is null or { Free: true } || level < 0 ? 0 : (uint)rules.GoldPrice(level));

    /// <summary>Whether a skill's level is as high as training takes it.</summary>
    public static bool AtMost(Character student, SkillId skill) => student.Skills.IsCapped(skill);

    /// <summary>Whether a spell's level is as high as training takes it.</summary>
    public static bool AtMost(Character student, SpellRecord spell) =>
        student.FindSpell(spell.Id) is { } known && known.Level >= student.Rules.Training.SpellMaxLevel;

    /// <summary>
    /// What a training window shows that a skill's next level costs, whether or not it's allowed: its price, with no experience for one that's as high as training takes it, which the windows call MAX, though 1.0
    /// has the gold there still (<c>GetPrices</c>, <c>0x80032088</c>; <c>PartyMenu.CostLines</c>, <c>0x800317E0</c>).
    /// </summary>
    public static (uint? Exp, uint Gold) Shown(Character student, SkillId skill, Trainer? trainer) =>
        Price(student, skill, trainer) is var (exp, gold) && AtMost(student, skill) ? (null, gold) : (exp, gold);

    /// <summary>What one shows that a spell's next level costs, or learning it.</summary>
    public static (uint? Exp, uint Gold) Shown(Character student, SpellRecord spell, Trainer? trainer) =>
        Price(student, spell, trainer) is var (exp, gold) && AtMost(student, spell) ? (null, gold) : (exp, gold);

    /// <summary>What one shows that an attribute's next point costs.</summary>
    public static (uint? Exp, uint Gold) Shown(Character student, Stat stat) =>
        QuoteStat(student, stat) is { Refusal: not (TrainingRefusal.AtMost or TrainingRefusal.CantLearn) } quote ? (quote.Exp, 0) : (null, 0);

    /// <summary>
    /// What raising a skill a level costs, or why it's refused (<c>WidgetSkillTrain::Confirm</c>). After a battle a skill at level 0 is
    /// refused, as only a trainer teaches it: 1.0 has it by its list alone (<see cref="SkillsOffered"/>).
    /// </summary>
    /// <param name="gold">The party's gold.</param>
    public static TrainingQuote QuoteSkill(Character student, SkillId skill, Trainer? trainer, uint gold)
    {
        var level = student.Skills.Base(skill);
        var (expPrice, goldPrice) = Price(student, skill, trainer);
        // After a battle, the original passes 255 as the teacher's level.
        var teaches = trainer?.Skills.Base(skill) ?? 255;
        if (level == CharacterSkills.CantLearn || (trainer is null && level == 0))
            return new(TrainingRefusal.CantLearn, expPrice, goldPrice);
        if (teaches <= level)
            return new(TrainingRefusal.TrainerKnowsNoMore, expPrice, goldPrice);
        if (AtMost(student, skill))
            return new(TrainingRefusal.AtMost, expPrice, goldPrice);
        return Afford(student, trainer, expPrice, goldPrice, gold);
    }

    /// <summary>
    /// Raises a skill a level if the quote allows, taking the experience and gold
    /// (<c>WidgetSkillTrain::Purchase</c>). Returns the quote.
    /// </summary>
    /// <remarks>
    /// When a skill goes from 0 to 1, what's worn adds its bonus to it, since equipping skipped a skill at 0
    /// (<see cref="Character.TrainSkill"/>). 1.0 does so only for the 12 skills, not a weapon's or the shield's, which nothing of its gear adds to.
    /// </remarks>
    public static TrainingQuote TrainSkill(Character student, SkillId skill, Trainer? trainer, ref uint gold)
    {
        var quote = QuoteSkill(student, skill, trainer, gold);
        if (!quote.Allowed)
            return quote;
        var before = student.Skills.Base(skill);
        student.TrainSkill(skill, 1);
        if (student.Skills.Base(skill) == before)
            return quote;
        student.SpendableExp -= quote.Exp;
        gold -= quote.Gold;
        return quote;
    }

    /// <summary>
    /// What raising an attribute a point costs, or why it's refused (<c>WidgetStatTrain::Confirm</c>).
    /// Only after a battle, and never the level.
    /// </summary>
    public static TrainingQuote QuoteStat(Character student, Stat stat)
    {
        if (student.Stats.TrainingCost(stat) is not { } cost)
            return new(TrainingRefusal.CantLearn, 0, 0);
        var price = (uint)cost;
        if (student.Stats.IsCapped(stat))
            return new(TrainingRefusal.AtMost, price, 0);
        return student.SpendableExp < price ? new(TrainingRefusal.CantAfford, price, 0) : new(TrainingRefusal.None, price, 0);
    }

    /// <summary>Raises an attribute a point if the quote allows (<c>WidgetStatTrain::Purchase</c>).</summary>
    public static TrainingQuote TrainStat(Character student, Stat stat)
    {
        var quote = QuoteStat(student, stat);
        if (!quote.Allowed)
            return quote;
        var before = student.Stats.TrainedCapped(stat);
        student.Stats.Train(stat, 1);
        if (student.Stats.TrainedCapped(stat) != before)
            student.SpendableExp -= quote.Exp;
        return quote;
    }

    /// <summary>What the spell screen lists: the trainer's spells, or the character's own.</summary>
    public static IEnumerable<SpellRecord> SpellsOffered(Character student, Trainer? trainer) =>
        trainer?.Spells.Select(s => s.Spell) ?? student.Spells.Select(s => s.Spell);

    /// <summary>
    /// What learning a spell, or raising one a level, costs, or why it's refused
    /// (<c>WidgetSpellTrain::Confirm</c>). A spell the character doesn't know can only come from a trainer.
    /// </summary>
    public static TrainingQuote QuoteSpell(Character student, SpellRecord spell, Trainer? trainer, uint gold)
    {
        var wizard = student.Skills.Base(Skill.Wizard);
        if (wizard == CharacterSkills.CantLearn)
            return new(TrainingRefusal.CantLearn, 0, 0);
        if (student.FindSpell(spell.Id) is { } known)
        {
            // After a battle, the original passes 255 as the teacher's level.
            var teaches = trainer is null ? 255 : trainer.Spells.FirstOrDefault(s => s.Spell.Id == spell.Id).Level;
            if (teaches <= known.Level)
                return new(TrainingRefusal.TrainerKnowsNoMore, 0, 0);
            if (AtMost(student, spell))
                return new(TrainingRefusal.AtMost, 0, 0);
        }
        else
        {
            if (trainer is null)
                return new(TrainingRefusal.CantLearn, 0, 0);
            switch (student.CanLearn(spell))
            {
                case SpellLearnability.WizardTooLow:
                    return new(TrainingRefusal.WizardTooLow, 0, 0);
                case SpellLearnability.WrongSchool:
                    return new(TrainingRefusal.WrongSchool, 0, 0);
            }
            // 1.0 has this by its list alone, the trainer's own spells (SpellsOffered).
            if (trainer.Spells.All(s => s.Spell.Id != spell.Id))
                return new(TrainingRefusal.TrainerKnowsNoMore, 0, 0);
        }
        var (expPrice, goldPrice) = Price(student, spell, trainer);
        return Afford(student, trainer, expPrice, goldPrice, gold);
    }

    /// <summary>
    /// Learns a spell at level 1, or raises one a level, if the quote allows
    /// (<c>WidgetSpellTrain::Purchase</c>). Returns the quote; <paramref name="learnt"/> says whether
    /// the spell is new, which the original follows with its first-spell help (flag 3611).
    /// </summary>
    public static TrainingQuote TrainSpell(Character student, SpellRecord spell, Trainer? trainer, ref uint gold, out bool learnt)
    {
        learnt = false;
        var quote = QuoteSpell(student, spell, trainer, gold);
        if (!quote.Allowed)
            return quote;
        if (student.FindSpell(spell.Id) is { } known)
        {
            known.Level++;
        }
        else
        {
            student.LearnSpell(spell);
            learnt = true;
        }
        student.SpendableExp -= quote.Exp;
        gold -= quote.Gold;
        return quote;
    }

    private static TrainingQuote Afford(Character student, Trainer? trainer, uint exp, uint gold, uint partyGold)
    {
        if (student.SpendableExp < exp || (trainer is not null && partyGold < gold))
            return new(TrainingRefusal.CantAfford, exp, gold);
        return new(TrainingRefusal.None, exp, gold);
    }
}
