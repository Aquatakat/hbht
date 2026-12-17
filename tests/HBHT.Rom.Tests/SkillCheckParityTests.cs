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
/// The skill checks the base plugin's records carry (docs/systems/characters.md#skill-checks) against the port's code for them before they came out of it, kept here
/// as <see cref="Original"/>: every skill's party check, the secret door's search, locks, traps, the harvest, the battle's ambush roll
/// and crafting, over parties of every size from the recruitable members, with their skills, attributes and Stamina varied and some
/// of them dead, and many seeds.
/// </summary>
public sealed class SkillCheckParityTests(Na10Import fixture)
{
    private const int Parties = 300;

    private PluginSet Set => fixture.Data.Set;

    [Fact]
    public void TheImportedStepTableIs1Point0s()
    {
        var rules = CharacterRules.From(Set);
        Assert.Equal(Original.Steps, Set.Singleton<ProgressionRecord>().Steps);
        for (var margin = -400; margin <= 400; margin++)
            Assert.Equal(Original.Step((short)margin), rules.Checks.Step((short)margin));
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

    [Fact]
    public void EverySkillsPartyCheckGivesWhat1Point0sCodeGives()
    {
        var seen = Enum.GetValues<Skill>().ToDictionary(s => s, _ => new HashSet<int>());
        foreach (var (seed, items) in States())
        {
            var party = Build(seed, items);
            foreach (var skill in Enum.GetValues<Skill>())
            {
                for (var roll = 0; roll < 4; roll++)
                {
                    var stream = seed * 31 + roll;
                    var expected = Original.Script(party, skill, new Lcg((uint)stream));
                    Assert.True(expected == party.SkillCheck(skill, new Lcg((uint)stream)), $"{skill}, party {seed}, stream {stream}");
                    seen[skill].Add(expected);
                }
            }
        }
        // The spread gives each check several steps, but Stealth's stub, always 0, and Ranger's, always 1: 1.0 takes its total of at
        // least 80 from the roll, which leaves 20 at most.
        Assert.Equal([0], seen[Skill.Stealth]);
        Assert.Equal([1], seen[Skill.Ranger]);
        Assert.All(seen.Where(s => s.Key is not (Skill.Stealth or Skill.Ranger)), s => Assert.True(s.Value.Count >= 3, $"{s.Key}: {string.Join(", ", s.Value)}"));
    }

    [Fact]
    public void TheActivitiesChecksGiveWhat1Point0sCodeGives()
    {
        var outcomes = new HashSet<string>();
        foreach (var (seed, items) in States())
        {
            var stream = (uint)(seed * 7 + 3);

            Assert.Equal(Original.SecretSearch(Build(seed, items), new Lcg(stream)), Build(seed, items).SecretSearch(new Lcg(stream)));
            Assert.Equal(Original.HarvestShare(Build(seed, items), new Lcg(stream)), Containers.HarvestShare(Build(seed, items), new Lcg(stream)));

            for (var level = 0; level <= 11; level++)
            {
                var (before, after) = (Build(seed, items), Build(seed, items));
                Assert.Equal(Original.PickLock(before, level), Containers.PickLock(after, level));
                AssertSameStamina(before, after);

                (before, after) = (Build(seed, items), Build(seed, items));
                Assert.Equal(Original.Disarm(before, level, new Lcg(stream)), Containers.Disarm(after, level, new Lcg(stream)));
                AssertSameStamina(before, after);
                Assert.Equal(Original.Disarm(Build(seed, items), level, new Lcg(stream)), Containers.WouldDisarm(Build(seed, items), level, new Lcg(stream)));
            }

            var (ambushed, ported) = (Build(seed, items), Build(seed, items));
            var ambush = Original.AmbushRoll(ambushed, new Lcg(stream));
            Assert.Equal(ambush, Battle.AmbushRoll(ported, new Lcg(stream)) ?? Original.NoOneRolls);
            AssertSameStamina(ambushed, ported);
            outcomes.Add($"ambush {Math.Min(ambush, 3)}");
            outcomes.Add($"lock {Original.PickLock(Build(seed, items), 3)}");
            outcomes.Add($"trap {Original.Disarm(Build(seed, items), 2, new Lcg(stream))}");
            outcomes.Add($"door {Math.Min(Original.SecretSearch(Build(seed, items), new Lcg(stream)), 2)}");
        }
        // Every way each can come out came out.
        Assert.Superset(new HashSet<string>
        {
            "ambush 0", "ambush 1", "ambush 2", "ambush 3", "lock Picked", "lock NoOne", "lock JustBeyond", "lock TooTired",
            "trap True", "trap False", "door 0", "door 1", "door 2",
        }, outcomes);
    }

    [Fact]
    public void CraftingsChecksGiveWhat1Point0sCodeGives()
    {
        var recipes = Set.All<RecipeRecord>(RecordTypes.Recipe).ToList();
        var outcomes = new HashSet<string>();
        foreach (var (seed, items) in States().Where(s => s.Seed % 5 != 0))
        {
            foreach (var recipe in recipes)
            {
                var stream = (uint)(seed * 13 + recipe.Level);
                var (before, after) = (Build(seed, items), Build(seed, items));
                foreach (var ingredient in recipe.Ingredients)
                {
                    before.Inventory.Add(ingredient.Item, ingredient.Count);
                    after.Inventory.Add(ingredient.Item, ingredient.Count);
                }
                var (member, ported) = (before.Members.First(), after.Members.First());
                var expected = recipe.Skill == Ids.MechanicSkill
                    ? Original.MakeArmor(member, recipe, new Lcg(stream))
                    : Original.Brew(member, recipe, new Lcg(stream));
                Assert.Equal(expected, Crafting.Make(after, ported, recipe, new Lcg(stream)));
                AssertSameStamina(before, after);
                outcomes.Add($"{(recipe.Skill == Ids.MechanicSkill ? "armor" : "potion")} {expected}");
            }
        }
        Assert.Superset(new HashSet<string> { "potion Made", "potion Failed", "potion TooLow", "armor Made", "armor Failed" }, outcomes);
    }

    private static void AssertSameStamina(Party expected, Party actual) =>
        Assert.Equal(expected.Members.Select(m => (m.Stats.Modified(Stat.Stamina), m.Stats.Modified(Stat.Endurance))),
            actual.Members.Select(m => (m.Stats.Modified(Stat.Stamina), m.Stats.Modified(Stat.Endurance))));

    private IEnumerable<(int Seed, ItemCatalog Items)> States()
    {
        var items = ItemCatalog.From(Set);
        return Enumerable.Range(0, Parties).Select(seed => (seed, items));
    }

    /// <summary>
    /// The party <paramref name="seed"/> makes, the same each time: 0 to 4 of the recruitable members, each with skills and attributes
    /// moved up or down, Stamina spent, and now and then dead.
    /// </summary>
    private Party Build(int seed, ItemCatalog items)
    {
        var rules = CharacterRules.From(Set);
        var members = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null).OrderBy(e => e.Id.ToString(), StringComparer.Ordinal).ToList();
        var random = new Random(seed);
        var party = new Party(items) { Rules = rules };
        var size = seed % 5;
        foreach (var record in members.OrderBy(_ => random.Next()).Take(size))
        {
            var member = Character.Create(record, rules, Set.Get<SpellRecord>, items: items);
            foreach (var skill in Enum.GetValues<Skill>())
                member.Skills.Modify(skill, random.Next(-2, 11));
            foreach (var stat in new[] { Stat.Intelligence, Stat.Dexterity, Stat.Willpower })
                member.Stats.ChangeModified(stat, random.Next(-8, 15));
            member.Stats.ChangeCurrent(Stat.Stamina, -random.Next(0, member.Stats.Modified(Stat.Stamina) + 1));
            if (random.Next(6) == 0)
            {
                foreach (var stat in new[] { Stat.Endurance, Stat.Stamina, Stat.Level })
                    member.Stats.ChangeCurrent(stat, -member.Stats.Modified(stat));
            }
            party.Add(member);
        }
        return party;
    }

    /// <summary>
    /// The port's checks as they were in code before the records carried them (<c>Party.SkillCheck</c>, <c>SecretSearch</c>,
    /// <c>Containers.PickLock</c>, <c>Disarm</c>, <c>HarvestShare</c>, <c>Battle.AmbushRoll</c>, <c>Crafting.Brew</c> and
    /// <c>MakeArmor</c>), each ported from 1.0's machine code.
    /// </summary>
    private static class Original
    {
        public static readonly int[] Steps = [0, 26, 46, 62, 81, 96, 111, 122, 133, 144, 155, 166, 177, 188, 199, 210, 221, 232, 243, 255, 266];

        public static int Step(short value)
        {
            var step = 21;
            while (step > 0)
            {
                step--;
                if (value >= Steps[step])
                    break;
            }
            return step + 1;
        }

        public static int Script(Party party, Skill skill, IRandom random) => skill switch
        {
            Skill.Alchemist => Against(party, Skill.Alchemist, random, m => m.Stats.Modified(Stat.Intelligence) * 3 + m.Skills.Modified(Skill.Alchemist) * 6),
            Skill.Diplomat => Pooled(party, Skill.Diplomat, 10, 50, random) is var first && first < 3 ? 2 : Pooled(party, Skill.Diplomat, 10, 50, random),
            Skill.Healer => Against(party, Skill.Healer, random, m => m.Stats.Modified(Stat.Intelligence) * 3 + m.Skills.Modified(Skill.Healer) * 10),
            Skill.Loremaster => Pooled(party, Skill.Loremaster, 6, 0, random),
            Skill.Mechanic => Against(party, Skill.Mechanic, random,
                m => (m.Skills.Modified(Skill.Mechanic) * 5 + m.Stats.Modified(Stat.Intelligence) + m.Stats.Modified(Stat.Dexterity)) * 2),
            Skill.Merchant => Merchant(party, random),
            Skill.Ranger => Step((short)(random.RollD(1, 100) - ((byte)(party.MostSkilled(Skill.Ranger)?.Skills.Modified(Skill.Ranger) ?? 0) * 10 + 80))),
            Skill.Stealth => 0,
            Skill.Thief => Against(party, Skill.Thief, random, m => m.Stats.Modified(Stat.Intelligence) * 4 + m.Skills.Modified(Skill.Thief) * 10),
            Skill.Troubadour => Troubadour(party, random),
            Skill.Warrior => Against(party, Skill.Warrior, random,
                m => m.Stats.Modified(Stat.Intelligence) + m.Skills.Modified(Skill.Warrior) * 7 + m.Stats.Modified(Stat.Stamina)),
            Skill.Wizard => Against(party, Skill.Wizard, random, m => (m.Skills.Modified(Skill.Wizard) * 5 + m.Stats.Modified(Stat.Intelligence)) * 2),
            _ => 0,
        };

        private static int Against(Party party, Skill skill, IRandom random, Func<Character, int> bonus)
        {
            if (party.MostSkilled(skill) is not { } member)
                return 0;
            var total = (ushort)bonus(member);
            return Step((short)(random.RollD(1, 100) - total));
        }

        private static int Pooled(Party party, Skill skill, int perLevel, int extra, IRandom random)
        {
            byte intelligence = 0, levels = 0;
            foreach (var member in party.Members.Where(m => !m.IsDead))
            {
                intelligence = Math.Max(intelligence, (byte)member.Stats.Modified(Stat.Intelligence));
                levels = (byte)(levels + member.Skills.Modified(skill));
            }
            var total = (ushort)(intelligence * 3 + levels * perLevel + extra);
            var roll = random.RollD(1, 100);
            return roll < total ? Step((short)(total - roll)) : 0;
        }

        private static int Merchant(Party party, IRandom random)
        {
            var intelligence = (byte)party.BestStat(Stat.Intelligence);
            var level = (byte)(party.MostSkilled(Skill.Merchant)?.Skills.Modified(Skill.Merchant) ?? 0);
            return Step((short)(random.RollD(1, 100) - (ushort)(intelligence * 3 + level * 10)));
        }

        private static int Troubadour(Party party, IRandom random)
        {
            if (party.MostSkilled(Skill.Troubadour) is not { } member || member.Skills.Modified(Skill.Troubadour) == 0)
                return 0;
            var total = (ushort)(member.Skills.Modified(Skill.Troubadour) + member.Stats.Modified(Stat.Dexterity) * 3);
            var roll = random.RollD(1, 100);
            return roll < total ? (byte)Step((short)(total - roll)) : 0;
        }

        public static int SecretSearch(Party party, IRandom random)
        {
            var best = party.Members.Select(m => m.Stats.Modified(Stat.Intelligence) * 3 + m.Skills.Modified(Skill.Ranger) * 10).DefaultIfEmpty().Max();
            var roll = random.RollD(1, 100);
            return roll < best ? Step((short)(best - roll)) : 0;
        }

        public static LockResult PickLock(Party party, int level)
        {
            if (party.MostSkilled(Skill.Thief) is not { } thief)
                return LockResult.NoOne;
            if (level >= 10)
                return LockResult.FarBeyond;
            var skill = Math.Min(thief.Skills.Modified(Skill.Thief), 10);
            if (skill - 1 < level)
            {
                var past = (sbyte)(level - skill);
                return past < 3 ? LockResult.JustBeyond : past < 6 ? LockResult.Beyond : LockResult.FarBeyond;
            }
            var cost = Math.Max(10 - skill, 1);
            if (thief.Stats.Modified(Stat.Stamina) < cost)
                return LockResult.TooTired;
            thief.Stats.ChangeCurrent(Stat.Stamina, -cost);
            return LockResult.Picked;
        }

        public static bool Disarm(Party party, int level, IRandom random)
        {
            Character? mechanic = null;
            var best = 0;
            foreach (var member in party.Members)
            {
                var skill = member.Skills.Modified(Skill.Mechanic);
                if (best < skill && Math.Max(10 - skill, 1) <= member.Stats.Modified(Stat.Stamina))
                    (mechanic, best) = (member, skill);
            }
            if (mechanic is null)
                return false;
            var step = CheckAndPay(mechanic, mechanic.Stats.Modified(Stat.Intelligence) * 4 + best * 10, Math.Max(10 - best, 1), random);
            return level == 0 || step != 0 && step >= level;
        }

        public static float HarvestShare(Party party, IRandom random)
        {
            if (party.MostSkilled(Skill.Ranger) is not { } ranger)
                return 0;
            float skill = ranger.Stats.Modified(Stat.Intelligence) + ranger.Skills.Modified(Skill.Ranger) * 7;
            float roll = random.RollD(1, 100);
            skill *= roll / 100f;
            return skill > 1f ? 1f : skill < 0f ? 0f : skill;
        }

        /// <summary>1.0's roll with no one to make it, which moves no set; the port's is none.</summary>
        public const int NoOneRolls = 2;

        public static int AmbushRoll(Party party, IRandom random)
        {
            Character? ranger = null;
            var best = 0;
            foreach (var member in party.Members)
            {
                var skill = member.Skills.Modified(Skill.Ranger);
                if (best < skill && member.Stats.Modified(Stat.Stamina) >= Math.Max(1, 5 - skill))
                    (best, ranger) = (skill, member);
            }
            if (ranger is null)
                return NoOneRolls;
            var target = (ushort)(ranger.Stats.Modified(Stat.Intelligence) * 3 + best * 10);
            var roll = random.RollD(1, 100);
            if (roll >= target)
                return 0;
            var step = Step((short)(target - roll));
            var cost = Math.Max(1, 5 - best);
            if (ranger.Stats.Modified(Stat.Stamina) < cost)
                return 0;
            ranger.DrainStamina(cost);
            return step;
        }

        // The ingredients are there and the stack has room.
        public static CraftResult Brew(Character member, RecipeRecord recipe, IRandom random)
        {
            if (member.Skills.Modified(Skill.Alchemist) < recipe.Level)
                return CraftResult.TooLow;
            var total = (ushort)(member.Stats.Modified(Stat.Intelligence) * 3 + member.Skills.Modified(Skill.Alchemist) * 6);
            var roll = random.RollD(1, 100);
            return roll >= total || Step((short)(total - roll)) < recipe.Step ? CraftResult.Failed : CraftResult.Made;
        }

        public static CraftResult MakeArmor(Character member, RecipeRecord recipe, IRandom random)
        {
            var mechanic = member.Skills.Modified(Skill.Mechanic);
            var bonus = ((mechanic * 5 + member.Stats.Modified(Stat.Intelligence) + member.Stats.Modified(Stat.Dexterity)) & 0x7FFF) * 2;
            var step = CheckAndPay(member, bonus, Math.Max(5 - mechanic, 1), random);
            return step < recipe.Step ? CraftResult.Failed : CraftResult.Made;
        }

        private static int CheckAndPay(Character member, int bonus, int cost, IRandom random)
        {
            var total = (ushort)bonus;
            var roll = random.RollD(1, 100);
            if (roll >= total)
                return 0;
            var step = Step((short)(total - roll));
            if (cost > member.Stats.Modified(Stat.Stamina))
                return 0;
            member.DrainStamina(cost);
            return step;
        }
    }
}
