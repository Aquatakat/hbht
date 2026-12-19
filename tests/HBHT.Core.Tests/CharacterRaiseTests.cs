using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>What a <c>character.*</c> op does to a sheet (docs/systems/characters.md#what-raises-a-sheet): by so much or to it, up to the cap, never down.</summary>
public sealed class CharacterRaiseTests
{
    private static readonly RecordId Strength = RecordIds.Stat(4);

    private static Character Alaron() => Character.Create(Characters.Alaron(), Characters.Rules, _ => Characters.Fireball);

    private static string? Raise(Character c, ScriptOp.CharacterRaise op) => c.Raise(op, id => id == Characters.Fireball.Id ? Characters.Fireball : null);

    [Fact]
    public void AStatRisesInAllFourValuesByOrToUpToItsBaseCap()
    {
        var c = Alaron();
        var was = c.Stats.Trained(Stat.Strength);
        c.Stats.ChangeCurrent(Stat.Strength, -2);
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseStat(Strength) { By = 3 }));
        Assert.Equal((was + 3, was + 1, was + 3, was + 1),
            (c.Stats.Trained(Stat.Strength), c.Stats.Current(Stat.Strength), c.Stats.RawBase(Stat.Strength), c.Stats.RawModified(Stat.Strength)));
        // To what it's past already, nothing.
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseStat(Strength) { To = was }));
        Assert.Equal(was + 3, c.Stats.Trained(Stat.Strength));
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseStat(Strength) { To = was + 5 }));
        Assert.Equal(was + 5, c.Stats.Trained(Stat.Strength));
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseStat(Strength) { By = 255 }));
        Assert.Equal(c.Rules[Stat.Strength].BaseCap, c.Stats.Trained(Stat.Strength));
    }

    [Fact]
    public void ASkillRisesToItsCapAndOneThatCantBeLearntStaysSo()
    {
        var c = Character.Create(Characters.Alaron().WithSkills(new SkillLevels(Thief: 3, Wizard: null)), Characters.Rules, _ => Characters.Fireball);
        Assert.False(c.Skills.CanLearn(Skill.Wizard));
        c.Skills.Modify(Skill.Thief, 2);
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSkill(((SkillId)Skill.Thief).Record) { By = 4 }));
        Assert.Equal((7, 9), (c.Skills.Base(Skill.Thief), c.Skills.Modified(Skill.Thief)));
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSkill(((SkillId)Skill.Thief).Record) { By = 200 }));
        Assert.Equal((10, 12), (c.Skills.Base(Skill.Thief), c.Skills.Modified(Skill.Thief)));
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSkill(((SkillId)Skill.Wizard).Record) { To = 5 }));
        Assert.False(c.Skills.CanLearn(Skill.Wizard));
    }

    [Fact]
    public void ASkillRaisedFrom0GainsWhatsWornSoTakingItOffLeavesTheSkillWhole()
    {
        var c = ItemData.Alaron(e => e.WithSkills(new SkillLevels(Thief: 0)));
        var ring = ItemData.Inst(ItemData.NewItem(1, ItemKind.Ring, bonuses: ItemData.SkillGives(Skill.Thief, 3)));
        c.Equipment.EquipGear(ring);
        Assert.Equal(0, c.Skills.Modified(Skill.Thief));

        // A handler's copy reads it before the raise is carried out, and leaves the sheet alone.
        var raise = new ScriptOp.CharacterRaiseSkill(((SkillId)Skill.Thief).Record) { By = 4 };
        var copy = c.NumbersCopy();
        Assert.Null(Raise(copy, raise));
        Assert.Equal((4, 7, 0), (copy.Skills.Base(Skill.Thief), copy.Skills.Modified(Skill.Thief), c.Skills.Modified(Skill.Thief)));

        Assert.Null(Raise(c, raise));
        Assert.Equal((4, 7), (c.Skills.Base(Skill.Thief), c.Skills.Modified(Skill.Thief)));
        // Raised again, it isn't added again.
        Assert.Null(Raise(c, raise));
        Assert.Equal((8, 11), (c.Skills.Base(Skill.Thief), c.Skills.Modified(Skill.Thief)));
        c.Equipment.RemoveGear(0);
        Assert.Equal((8, 8), (c.Skills.Base(Skill.Thief), c.Skills.Modified(Skill.Thief)));
    }

    [Fact]
    public void ASpellIsTaughtFromLevel0AndRisesToTheMost()
    {
        var c = Alaron();
        Assert.Null(c.FindSpell(Characters.Fireball.Id));
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSpell(Characters.Fireball.Id) { By = 2 }));
        Assert.Equal(2, c.FindSpell(Characters.Fireball.Id)!.Level);
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSpell(Characters.Fireball.Id) { To = 1 }));
        Assert.Equal(2, c.FindSpell(Characters.Fireball.Id)!.Level);
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseSpell(Characters.Fireball.Id) { To = 12 }));
        Assert.Equal(c.Rules.Training.SpellMaxLevel, Assert.Single(c.Spells).Level);
        Assert.Contains("isn't a spell", Raise(c, new ScriptOp.CharacterRaiseSpell(RecordId.Hex(RecordTypes.Spell, 0x0999)) { By = 1 }), StringComparison.Ordinal);
    }

    [Fact]
    public void ProtectionRisesToAByte()
    {
        var c = Alaron();
        var was = c.Protection;
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseProtection { By = 5 }));
        Assert.Equal(was + 5, c.Protection);
        Assert.Null(Raise(c, new ScriptOp.CharacterRaiseProtection { By = 255 }));
        Assert.Equal(255, c.Protection);
    }

    [Fact]
    public void ARaiseNeedsOneOfByAndToAndACopyChangesApart()
    {
        var c = Alaron();
        foreach (var op in new ScriptOp.CharacterRaise[]
        {
            new ScriptOp.CharacterRaiseProtection(), new ScriptOp.CharacterRaiseProtection { By = 1, To = 1 }, new ScriptOp.CharacterRaiseProtection { By = 0 },
            new ScriptOp.CharacterRaiseStat(Strength) { To = 256 },
        })
            Assert.Contains("needs a by or a to", Raise(c, op), StringComparison.Ordinal);
        var (strength, protection, thief) = (c.Stats.Trained(Stat.Strength), c.Protection, c.Skills.Base(Skill.Thief));
        var copy = c.NumbersCopy();
        Raise(copy, new ScriptOp.CharacterRaiseStat(Strength) { By = 1 });
        Raise(copy, new ScriptOp.CharacterRaiseProtection { By = 1 });
        Raise(copy, new ScriptOp.CharacterRaiseSpell(Characters.Fireball.Id) { By = 1 });
        Raise(copy, new ScriptOp.CharacterRaiseSkill(((SkillId)Skill.Thief).Record) { By = 1 });
        Assert.Equal((strength, protection, thief, 0), (c.Stats.Trained(Stat.Strength), c.Protection, c.Skills.Base(Skill.Thief), c.Spells.Count));
        Assert.Equal((strength + 1, protection + 1, 1), (copy.Stats.Trained(Stat.Strength), copy.Protection, copy.Spells.Count));
    }
}
