using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using CharacterParty = HBHT.Core.Characters.Party;

namespace HBHT.Core.Tests;

/// <summary>
/// Skill checks as the skill records say (docs/systems/characters.md#skill-checks): who makes one, the total, the Stamina and when it's paid, and the engine asking
/// the skill that has a use, so a mod can change a check or move it to another skill.
/// </summary>
public sealed class SkillCheckTests
{
    private static readonly RecordId Intelligence = RecordIds.Stat(0);

    /// <summary>The original's rules with <paramref name="edit"/> made to each skill's checks, by slot.</summary>
    private static CharacterRules RulesWith(Func<int, SkillChecks?, SkillChecks?> edit, int[]? steps = null)
    {
        var rules = Characters.Rules;
        return new CharacterRules(rules.Stats, [.. rules.Skills.Select((s, i) => s with { Checks = edit(i, s.Checks) })],
            rules.Progression with { Steps = steps ?? rules.Progression.Steps })
        {
            Magic = rules.Magic,
            Schools = rules.Schools,
            Elements = rules.Elements,
        };
    }

    private static Character Member(CharacterRules rules, int n, SkillLevels skills, int intelligence = 18, int stamina = 30) =>
        Character.Create((Characters.Alaron() with { Id = RecordId.Hex(RecordTypes.Entity, 0x3100 + n) })
            .WithAttributes(new Attributes(intelligence, 12, 15, 15, 15, stamina)).WithSkills(skills), rules, _ => Characters.Fireball);

    private static CharacterParty PartyOf(CharacterRules rules, params Character[] members)
    {
        var party = new CharacterParty(ItemData.Catalog()) { Rules = rules };
        foreach (var member in members)
            Assert.True(party.Add(member));
        return party;
    }

    /// <summary>
    /// A mod's lock levels (docs/systems/characters.md#skill-checks): with a reach of 12, a thief whose gear takes Thief to 12 picks a lock of 11, which 1.0's
    /// 10 puts beyond anyone, and the lines' bands are its own, "a little" under 1 past and "definitely" under 2.
    /// </summary>
    [Fact]
    public void AModsLockLevelsSayHowFarAPickerReaches()
    {
        var rules = RulesWith((slot, checks) => slot == 8 ? checks! with { LockLevels = new LockLevels(12, 1, 2) } : checks);
        var master = Member(rules, 0, new SkillLevels(Thief: 10));
        master.Skills.Modify(Skill.Thief, 2);
        Assert.Equal(LockResult.Picked, Containers.PickLock(PartyOf(rules, master), 11));
        Assert.Equal(LockResult.FarBeyond, Containers.PickLock(PartyOf(rules, master), 12));

        var party = PartyOf(rules, Member(rules, 0, new SkillLevels(Thief: 9)));
        Assert.Equal(LockResult.JustBeyond, Containers.PickLock(party, 9));
        Assert.Equal(LockResult.Beyond, Containers.PickLock(party, 10));
        Assert.Equal(LockResult.FarBeyond, Containers.PickLock(party, 11));
    }

    [Fact]
    public void AModMovesLockpickingToAnotherSkill()
    {
        // Thief's lock check goes to Mechanic, with a Stamina of 4 less the level, at least 2, and its levels with it.
        var rules = RulesWith((slot, checks) => slot switch
        {
            8 => checks! with { Lock = null, LockLevels = null },
            4 => checks! with { Lock = new SkillCheck(Stamina: new SkillStamina(4, Least: 2)), LockLevels = new LockLevels(10, 3, 6) },
            _ => checks,
        });
        var thief = Member(rules, 0, new SkillLevels(Thief: 9));
        var mechanic = Member(rules, 1, new SkillLevels(Mechanic: 5), stamina: 10);
        var party = PartyOf(rules, thief, mechanic);

        Assert.Equal(LockResult.JustBeyond, Containers.PickLock(party, 5));
        Assert.Equal(LockResult.Picked, Containers.PickLock(party, 4));
        Assert.Equal(8, mechanic.Stats.Modified(Stat.Stamina));
        Assert.Equal(30, thief.Stats.Modified(Stat.Stamina));
    }

    [Fact]
    public void WithNoSkillCheckedForAUseNoOneDoesIt()
    {
        var rules = RulesWith((_, checks) => checks is null ? null : checks with { Lock = null, Trap = null, Harvest = null, Ambush = null, Script = null });
        var party = PartyOf(rules, Member(rules, 0, new SkillLevels(Mechanic: 9, Ranger: 9, Thief: 9)));

        Assert.Equal(LockResult.NoOne, Containers.PickLock(party, 1));
        Assert.False(Containers.Disarm(party, 1, new ScriptedRandom()));
        Assert.Equal(0f, Containers.HarvestShare(party, new ScriptedRandom()));
        Assert.Null(Battle.AmbushRoll(party, new ScriptedRandom()));
        Assert.Equal(0, party.SkillCheck(Skill.Thief, new ScriptedRandom()));
    }

    [Fact]
    public void AChecksWeightsAndPlusMakeItsTotal()
    {
        // A Thief check of Intelligence × 2 + Thief × 3 + 7, the right way round: 18 × 2 + 4 × 3 + 7 = 55; a roll of 20 leaves 35.
        var rules = RulesWith((slot, checks) => slot == 8
            ? checks! with { Script = new SkillCheck(PerLevel: 3, Stats: new Dictionary<RecordId, int> { [Intelligence] = 2 }, Plus: 7) }
            : checks);
        var party = PartyOf(rules, Member(rules, 0, new SkillLevels(Thief: 4)));

        Assert.Equal(rules.Checks.Step(35), party.SkillCheck(Skill.Thief, Characters.D100(20)));
        Assert.Equal(0, party.SkillCheck(Skill.Thief, Characters.D100(55)));
    }

    [Fact]
    public void StaminaPaidFirstIsPaidBeforeTheRollAndWithoutItNothingIsRolled()
    {
        var check = new SkillCheck(SkillCheckWho.Chosen, PerLevel: 10, Stamina: new SkillStamina(6, Paid: StaminaPaid.First));
        var rules = RulesWith((slot, checks) => slot == 2 ? checks! with { Craft = check } : checks);
        var healer = Member(rules, 0, new SkillLevels(Healer: 2), stamina: 4);

        // 6 − 2 = 4 is paid, then the roll fails all the same.
        Assert.Equal(0, rules.Checks.Check(healer, Skill.Healer, check, Characters.D100(100)));
        Assert.Equal(0, healer.Stats.Modified(Stat.Stamina));
        // Now there's none to pay, so nothing is drawn.
        Assert.Equal(0, rules.Checks.Check(healer, Skill.Healer, check, new ScriptedRandom()));
    }

    [Fact]
    public void TheAbleAreTheFirstHighestWhoCanPayAndTheLivingOnlyCountWhenTheCheckSaysSo()
    {
        var able = new SkillCheck(SkillCheckWho.Able, Stamina: new SkillStamina(10, Least: 1));
        var rules = Characters.Rules;
        var tired = Member(rules, 0, new SkillLevels(Ranger: 6), stamina: 3);
        var first = Member(rules, 1, new SkillLevels(Ranger: 5));
        var second = Member(rules, 2, new SkillLevels(Ranger: 5));
        var party = PartyOf(rules, tired, first, second);

        // The tired one has the most, but can't pay 10 − 6; of the two at 5, the first.
        Assert.Same(first, SkillCheckRules.Maker(party, Skill.Ranger, able));
        // The most skilled counts dead or not, unless the check is the living's; the later on a tie.
        Assert.Same(tired, SkillCheckRules.Maker(party, Skill.Ranger, new SkillCheck()));
        TradeData.Dead(tired);
        Assert.Same(tired, SkillCheckRules.Maker(party, Skill.Ranger, new SkillCheck()));
        Assert.Same(second, SkillCheckRules.Maker(party, Skill.Ranger, new SkillCheck(Living: true)));
    }

    [Fact]
    public void AnEmptyPartyWithTheGamesRulesStillRollsAPartyCheck()
    {
        // 1.0's Ranger check of an empty party: 0 × 10 + 80 taken from the roll, as the party together makes it.
        var party = PartyOf(Characters.Rules);

        Assert.Equal(1, party.SkillCheck(Skill.Ranger, Characters.D100(100)));
        Assert.Equal(0, party.SkillCheck(Skill.Alchemist, new ScriptedRandom()));
    }

    [Fact]
    public void TheStepTableIsTheProgressionsAndAModsCanBeShorter()
    {
        var rules = RulesWith((_, checks) => checks, steps: [0, 50, 100]);

        Assert.Equal(1, rules.Checks.Step(-5));
        Assert.Equal(1, rules.Checks.Step(49));
        Assert.Equal(2, rules.Checks.Step(50));
        Assert.Equal(3, rules.Checks.Step(1000));
    }

    [Fact]
    public void TheCampingRecordNamesTheSkillThatLowersTheAmbush()
    {
        var rules = Characters.Rules;
        var party = PartyOf(rules, Member(rules, 0, new SkillLevels(Ranger: 2, Thief: 6)));
        var camping = new CampingRecord(RecordId.Decimal(RecordTypes.Camping, 0), "", Ids.Flag(1), RecordIds.Skill(6), 15, 10, 0.0666667f,
            0.5f, 0, Ids.Flag(2), RecordId.Parse("aidyn:mapobject/0/I08/0"), [5]);

        Assert.Equal((int)((15 - 2) * 0.0666667f * 30f), Camping.AmbushChance(camping, 30, party));
        Assert.Equal((int)((15 - 6) * 0.0666667f * 30f), Camping.AmbushChance(camping with { Skill = RecordIds.Skill(8) }, 30, party));
        Assert.Equal((int)(15 * 0.0666667f * 30f), Camping.AmbushChance(camping with { Skill = RecordId.Parse("mymod:skill/0") }, 30, party));
    }
}
