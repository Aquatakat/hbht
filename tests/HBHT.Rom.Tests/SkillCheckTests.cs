using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The skill checks the base plugin's records carry (docs/systems/characters.md#skill-checks): 1.0's step table, and which skill each use checks.
/// </summary>
public sealed class SkillCheckTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    [Fact]
    public void TheImportedStepTableIs1Point0s()
    {
        Assert.Equal([0, 26, 46, 62, 81, 96, 111, 122, 133, 144, 155, 166, 177, 188, 199, 210, 221, 232, 243, 255, 266],
            Set.Singleton<ProgressionRecord>().Steps);
    }

    [Fact]
    public void EachUseIsOneSkillsAndOnlyTroubadoursScriptCheckIsForgotten()
    {
        var rules = CharacterRules.From(Set);
        Assert.Equal(
            [(CheckUse.Lock, Skill.Thief), (CheckUse.Trap, Skill.Mechanic), (CheckUse.Harvest, Skill.Ranger), (CheckUse.SecretDoor, Skill.Ranger),
                (CheckUse.Ambush, Skill.Ranger)],
            new[] { CheckUse.Lock, CheckUse.Trap, CheckUse.Harvest, CheckUse.SecretDoor, CheckUse.Ambush }.Select(u => (u, rules.Checks.For(u)!.Value.Skill.Skill)));
        Assert.Equal([Skill.Alchemist, Skill.Mechanic],
            Enum.GetValues<Skill>().Where(s => rules.Checks.Of(s, CheckUse.Craft) is not null));
        Assert.Equal([Skill.Stealth], Enum.GetValues<Skill>().Where(s => rules.Checks.Of(s, CheckUse.Script) is null));
        // Each use but the script's and crafting's is one skill's.
        foreach (var use in new[] { CheckUse.Lock, CheckUse.Trap, CheckUse.Harvest, CheckUse.SecretDoor, CheckUse.Ambush })
            Assert.Single(SkillId.Original, s => rules.Checks.Of(s, use) is not null);

        IScriptWorld world = GameState.NewGame(Set);
        Assert.Equal([((SkillId)Skill.Troubadour).Record], Enumerable.Range(0, 12).Select(s => RecordId.Decimal(RecordTypes.Skill, s)).Where(s => !world.RemembersSkillCheck(s)));
        Assert.Equal(RecordId.Decimal(RecordTypes.Skill, 6), Set.Singleton<CampingRecord>().Skill);
    }
}
