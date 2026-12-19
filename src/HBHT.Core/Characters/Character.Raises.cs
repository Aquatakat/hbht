using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Characters;

// What the character.* ops raise on a sheet (docs/systems/characters.md#what-raises-a-sheet).
public sealed partial class Character
{
    /// <summary>
    /// Raises a stat, a skill, a spell or protection for good (<see cref="ScriptOp.CharacterRaise"/>), by what the op says or to it, up to the
    /// thing's cap; what's at its cap, or there already, stays. Whose sheet it is, and whether the op may run, are the caller's.
    /// </summary>
    /// <param name="spells">The spell records, for one it's taught.</param>
    /// <returns>What's wrong with the op, so that it did nothing, or null.</returns>
    public string? Raise(ScriptOp.CharacterRaise op, Func<RecordId, SpellRecord?> spells)
    {
        if (op is not ({ By: >= 1 and <= 255, To: null } or { By: null, To: >= 1 and <= 255 }))
            return $"{op.Name} needs a by or a to, not both, from 1 to 255";
        int By(int now) => op.By ?? op.To!.Value - now;
        switch (op)
        {
            case ScriptOp.CharacterRaiseStat raise:
                if (Stat.TryOf(raise.Stat) is not { } stat || Rules.IndexOf(stat) < 0)
                    return $"{raise.Stat} isn't a stat";
                if (By(Stats.Base(stat)) is var points and > 0 && !Stats.IsCapped(stat))
                    Stats.Train(stat, points);
                return null;
            case ScriptOp.CharacterRaiseSkill raise:
                if (SkillId.TryOf(raise.Skill) is not { } skill || Rules.IndexOf(skill) < 0)
                    return $"{raise.Skill} isn't a skill";
                // CharacterSkills.Train takes a signed byte, as the original's does.
                if (By(Skills.Base(skill)) is var levels and > 0 && !Skills.IsCapped(skill))
                    Skills.Train(skill, Math.Min(levels, sbyte.MaxValue));
                return null;
            case ScriptOp.CharacterRaiseSpell raise:
                var most = Rules.Training.SpellMaxLevel;
                if (FindSpell(raise.Spell) is { } known)
                {
                    if (By(known.Level) is var more and > 0 && known.Level < most)
                        known.Level = Math.Min(known.Level + more, most);
                    return null;
                }
                if (spells(raise.Spell) is not { } spell)
                    return $"{raise.Spell} isn't a spell";
                LearnSpell(spell, Math.Min(By(0), most));
                return null;
            case ScriptOp.CharacterRaiseProtection:
                if (By(Protection) is var points2 and > 0)
                    Protection = Math.Min(Protection + points2, byte.MaxValue);
                return null;
            default:
                return $"{op.Name} isn't a raise this build knows";
        }
    }

    /// <summary>
    /// The sheet's numbers (stats, skills, spells, protection) as they stand, which change apart from this one's: what a Lua handler reads its
    /// own raises from before they're carried out. It wears nothing and is under no effect.
    /// </summary>
    internal Character NumbersCopy() =>
        new(Record, null, Rules, Stats.Copy(), Skills.Copy(), [.. _spells.Select(s => new LearnedSpell(s.Spell, s.Level))])
        {
            Protection = Protection,
            Damage = Damage,
        };
}
