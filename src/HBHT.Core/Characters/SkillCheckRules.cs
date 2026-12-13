using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Characters;

/// <summary>What the engine asks a skill check for (<see cref="SkillChecks"/>, docs/systems/characters.md#skill-checks).</summary>
public enum CheckUse
{
    Script,
    Lock,
    Trap,
    Harvest,
    SecretDoor,
    Craft,
    Ambush,
    Barter,
    Appraise,
}

/// <summary>
/// The skill checks (docs/systems/characters.md#skill-checks): the step table a margin goes through (<see cref="ProgressionRecord.Steps"/>, <c>gSkillCheck</c>), and
/// each skill's checks (<see cref="SkillRecord.Checks"/>), made as their records say: who makes one, the total they make it with,
/// the d100, and the Stamina it costs.
/// </summary>
/// <remarks>
/// A mod's own skill isn't one a character holds (the 24 slots, docs/systems/characters.md#the-records), so only the original's skills and weapon skills are
/// checked; a mod can change their checks, or move a use from one to another.
/// </remarks>
public sealed class SkillCheckRules(IReadOnlyList<SkillRecord> skills, IReadOnlyList<int> steps)
{
    /// <summary>The least margin of each step, from step 1.</summary>
    public IReadOnlyList<int> Steps { get; } = steps;

    /// <summary>
    /// A margin's step (<c>Party.SkillCheckStep</c>, <c>0x80008654</c>): the last whose least margin it reaches, read from the top;
    /// 1 below them all. 1.0's has 21, 1 below 26 up to 21 from 266.
    /// </summary>
    public int Step(short margin)
    {
        var step = Steps.Count;
        while (step > 0)
        {
            step--;
            if (margin >= Steps[step])
                break;
        }
        return step + 1;
    }

    /// <summary>A skill's check for <paramref name="use"/>, or null if it has none.</summary>
    public SkillCheck? Of(SkillId skill, CheckUse use) =>
        skill.Slot >= 0 && skill.Slot < skills.Count && skills[skill.Slot].Checks is { } checks ? use switch
        {
            CheckUse.Script => checks.Script,
            CheckUse.Lock => checks.Lock,
            CheckUse.Trap => checks.Trap,
            CheckUse.Harvest => checks.Harvest,
            CheckUse.SecretDoor => checks.SecretDoor,
            CheckUse.Craft => checks.Craft,
            CheckUse.Ambush => checks.Ambush,
            CheckUse.Barter => checks.Barter,
            CheckUse.Appraise => checks.Appraise,
            _ => null,
        } : null;

    /// <summary>A skill's checks, or null if it has none.</summary>
    public SkillChecks? Of(SkillId skill) => skill.Slot >= 0 && skill.Slot < skills.Count ? skills[skill.Slot].Checks : null;

    /// <summary>The first skill, in slot order, with a check for <paramref name="use"/>, and the check; null if none has one.</summary>
    public (SkillId Skill, SkillCheck Check)? For(CheckUse use)
    {
        for (var slot = 0; slot < skills.Count; slot++)
        {
            if (Of(new SkillId(slot), use) is { } check)
                return (new SkillId(slot), check);
        }
        return null;
    }

    /// <summary>The party's check for <paramref name="use"/>, by the first skill with one (<see cref="For"/>); 0 if none has one.</summary>
    public int Check(Party party, CheckUse use, IRandom random) =>
        For(use) is var (skill, check) ? Check(party, skill, check, random) : 0;

    /// <summary>
    /// The party's check of a skill: whoever <see cref="SkillCheck.Who"/> names makes it (<see cref="Maker"/>), and pays its Stamina;
    /// 0 with no one. A <see cref="SkillCheck.SecondRoll"/> may roll it again.
    /// </summary>
    public int Check(Party party, SkillId skill, SkillCheck check, IRandom random)
    {
        var step = Once(party, skill, check, random);
        if (check.SecondRoll is { } second)
            return step < second.From ? second.Below : Once(party, skill, check, random);
        return step;
    }

    private int Once(Party party, SkillId skill, SkillCheck check, IRandom random)
    {
        if (check.Who == SkillCheckWho.Party)
            return Roll(PartyTotal(party, skill, check), check, random);
        if (Maker(party, skill, check) is { } member)
            return Check(member, skill, check, random);
        // Party::SecretLock rolls against the best total even with no one to have it: 0, after a draw.
        return check.Who == SkillCheckWho.Best ? Roll(0, check, random) : 0;
    }

    /// <summary>
    /// A member's check of a skill: the Stamina first, if it's paid first, then the roll against their total
    /// (<see cref="Total"/>), then the Stamina, if it's paid on a pass; a member who can't pay it fails, 0.
    /// </summary>
    public int Check(Character member, SkillId skill, SkillCheck check, IRandom random)
    {
        var cost = check.Stamina?.Cost(member.Skills.Modified(skill)) ?? 0;
        if (check.Stamina is { Paid: StaminaPaid.First })
        {
            if (member.Stats.Modified(Stat.Stamina) < cost)
                return 0;
            member.DrainStamina(cost);
        }
        var step = Roll(Total(member, skill, check), check, random);
        if (step != 0 && check.Stamina is { Paid: StaminaPaid.OnPass })
        {
            if (cost > member.Stats.Modified(Stat.Stamina))
                return 0;
            member.DrainStamina(cost);
        }
        return step;
    }

    /// <summary>
    /// A d100 against a total, as 16 bits: below it, the step of what's left; at or over it, 0, or at it with
    /// <see cref="SkillCheck.PassesAtTotal"/> the step of 0. An inverted check's step is the roll's less the total, which never fails.
    /// </summary>
    public int Roll(int total, SkillCheck check, IRandom random)
    {
        var against = (ushort)total;
        var roll = random.RollD(1, 100);
        if (check.Inverted)
            return Step((short)(roll - against));
        return roll < against || check.PassesAtTotal && roll == against ? Step((short)(against - roll)) : 0;
    }

    /// <summary>A member's total: the skill's modified level × its weight, each stat's modified value × its, and the rest, as 16 bits.</summary>
    public static int Total(Character member, SkillId skill, SkillCheck check)
    {
        var total = check.PerLevel * member.Skills.Modified(skill) + check.Plus;
        foreach (var (stat, weight) in check.Stats ?? Empty)
            total += weight * (StatId.TryFromRecord(stat) is { } s ? member.Stats.Modified(s) : 0);
        return (ushort)total;
    }

    /// <summary>
    /// The party's total together (<see cref="SkillCheckWho.Party"/>): the skill's best level among those who count, or their levels
    /// summed, and each stat's best value, each as a byte (<c>Party::SkillCheck</c>'s Loremaster, Diplomat, Merchant and Ranger).
    /// </summary>
    public static int PartyTotal(Party party, SkillId skill, SkillCheck check)
    {
        var members = Counted(party, check).ToList();
        var levels = members.Select(m => m.Skills.Modified(skill));
        var level = (byte)(check.Summed ? levels.Sum() : levels.Prepend(0).Max());
        var total = check.PerLevel * level + check.Plus;
        foreach (var (stat, weight) in check.Stats ?? Empty)
            total += weight * (StatId.TryFromRecord(stat) is { } s ? (byte)members.Select(m => m.Stats.Modified(s)).Prepend(0).Max() : 0);
        return (ushort)total;
    }

    /// <summary>Who makes a check of a skill, or null for no one (and for <see cref="SkillCheckWho.Party"/> and <see cref="SkillCheckWho.Chosen"/>).</summary>
    public static Character? Maker(Party party, SkillId skill, SkillCheck check)
    {
        Character? maker = null;
        switch (check.Who)
        {
            case SkillCheckWho.MostSkilled:
            {
                // Party::GetMostSkilledMember: the later on a tie, and one at 0 still counts.
                var best = 0;
                foreach (var member in Counted(party, check))
                {
                    var level = member.Skills.Modified(skill);
                    if (level >= best)
                        (maker, best) = (member, level);
                }
                return check.NeedsSkill && best == 0 ? null : maker;
            }
            case SkillCheckWho.Able:
            {
                // Above 0, the first on a tie, with the Stamina it costs at their level.
                var best = 0;
                foreach (var member in Counted(party, check))
                {
                    var level = member.Skills.Modified(skill);
                    if (best < level && (check.Stamina?.Cost(level) ?? 0) <= member.Stats.Modified(Stat.Stamina))
                        (maker, best) = (member, level);
                }
                return maker;
            }
            case SkillCheckWho.Best:
            {
                var best = 0;
                foreach (var member in Counted(party, check))
                {
                    var total = Total(member, skill, check);
                    if (maker is null || total > best)
                        (maker, best) = (member, total);
                }
                return check.NeedsSkill && maker is not null && maker.Skills.Modified(skill) == 0 ? null : maker;
            }
            default:
                return null;
        }
    }

    private static IEnumerable<Character> Counted(Party party, SkillCheck check) =>
        check.Living ? party.Members.Where(m => !m.IsDead) : party.Members;

    private static readonly IReadOnlyDictionary<HBHT.Plugins.RecordId, int> Empty = new Dictionary<HBHT.Plugins.RecordId, int>();
}
