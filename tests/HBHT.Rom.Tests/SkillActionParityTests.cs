using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// The skills' actions the base plugin's records carry (docs/systems/characters.md#skill-actions) against the port's code for them before they came out of it, kept
/// here as <see cref="Original"/>: the Healer's Lay On Hands, Heal With Herbs and Restore in the Party tab and in a battle (barred or
/// not), the battle's skill rows, the Troubadour's Perform and its scaling of chances, and which recipes a crafting skill offers and
/// how it makes them, over parties of every size from the recruitable members, with their skills, attributes, Stamina and hurts
/// varied and some of them dead, and many seeds.
/// </summary>
public sealed class SkillActionParityTests(Na10Import fixture)
{
    private const int Parties = 300;

    private PluginSet Set => fixture.Data.Set;

    private SkillActionChoice Action(Skill skill, string key) =>
        new(skill, Set.Get<SkillRecord>(((SkillId)skill).Record)!.Actions!.Single(a => a.Key == key));

    [Fact]
    public void TheHealersTasksDoWhat1Point0sCodeDid()
    {
        var (lay, herbs, restore) = (Action(Skill.Healer, "layOnHands"), Action(Skill.Healer, "healWithHerbs"), Action(Skill.Healer, "restore"));
        var outcomes = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var size = Build(seed).Members.Count();
            for (var user = 0; user < size; user++)
            {
                for (var target = 0; target < size; target++)
                {
                    var stream = (uint)(seed * 101 + user * 7 + target);
                    foreach (var barred in new[] { false, true })
                    {
                        Compare($"lay {seed} {user}>{target} {barred}", seed, user, target, stream,
                            (p, u, t, r) => Original.LayOnHands(u, t, barred),
                            (p, u, t, r) => SkillActions.Use(p, u, lay, t, r, barred: barred), outcomes, "lay");
                        Compare($"herbs {seed} {user}>{target} {barred}", seed, user, target, stream,
                            (p, u, t, r) => Original.HerbHeal(p, u, t, r, barred),
                            (p, u, t, r) => SkillActions.Use(p, u, herbs, t, r, barred: barred), outcomes, "herbs");
                    }
                    foreach (var stat in Original.RestoreOrder)
                    {
                        Compare($"restore {seed} {user}>{target} {stat}", seed, user, target, stream,
                            (p, u, t, r) => Original.Restore(p, u, t, stat, r),
                            (p, u, t, r) => SkillActions.Use(p, u, restore, t, r, stat), outcomes, "restore");
                    }
                }
            }
        }
        // Every way each can come out came out.
        Assert.Superset(new HashSet<string>
        {
            "lay Healed", "lay AlreadyWell", "lay Failed", "lay Barred",
            "herbs Healed", "herbs AlreadyWell", "herbs Failed", "herbs Missing", "herbs Barred",
            "restore Healed", "restore AlreadyWell", "restore Failed", "restore Missing",
        }, outcomes);
    }

    // Two copies of party seed, one for the old code and one for the records, each the user using the action at the target: the same
    // result, the same hit points, stats and herbs after, and the same draws taken.
    private void Compare(string what, int seed, int user, int target, uint stream, Func<Party, Character, Character, IRandom, HealResult> original,
        Func<Party, Character, Character, IRandom, HealResult> ported, HashSet<string> outcomes, string name)
    {
        var (before, after) = (Build(seed), Build(seed));
        var (r1, r2) = (new Lcg(stream), new Lcg(stream));
        var expected = original(before, before.Members.ElementAt(user), before.Members.ElementAt(target), r1);
        var actual = ported(after, after.Members.ElementAt(user), after.Members.ElementAt(target), r2);
        Assert.True(expected == actual, $"{what}: {expected} against {actual}");
        Assert.Equal(State(before), State(after));
        Assert.Equal(r1.Seed, r2.Seed);
        outcomes.Add($"{name} {expected.Outcome}");
    }

    [Fact]
    public void TheBattlesSkillRowsAreThe1Point0Rows()
    {
        var rom = TestRoms.Get(RomVersionId.Na10);
        var words = (Lay: MenuTables.Text(rom, CodeTable.CombatLayOnHands), Herbs: MenuTables.Text(rom, CodeTable.CombatHealWithHerbs),
            Perform: MenuTables.Text(rom, CodeTable.CombatPerform));
        var seen = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var party = Build(seed);
            foreach (var member in party.Members)
            {
                var expected = Original.SkillRows(member, party.Inventory, words);
                var actual = SkillActions.InBattle(member, party.Inventory)
                    .Select(c => (c.Action.BattleName ?? c.Action.Name, c.Action.Icon ?? member.Rules[c.Skill].Icon)).ToList();
                Assert.Equal(expected, actual);
                seen.Add(string.Join(", ", expected.Select(e => e.Text)));
            }
        }
        Assert.Superset(new HashSet<string> { "", words.Lay, words.Herbs, words.Perform, $"{words.Lay}, {words.Herbs}, {words.Perform}" }, seen);
    }

    [Fact]
    public void PerformsRollAndCostAreThe1Point0s()
    {
        var perform = Action(Skill.Troubadour, "perform");
        var performance = perform.Action.Effects!.OfType<PerformanceEffect>().Single();
        Assert.Equal((3, 1), (performance.Stamina, performance.StaminaPerRound));
        var bonuses = new HashSet<int>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var size = Build(seed).Members.Count();
            for (var m = 0; m < size; m++)
            {
                for (var roll = 0; roll < 3; roll++)
                {
                    var stream = (uint)(seed * 13 + m * 3 + roll);
                    var (before, after) = (Build(seed), Build(seed));
                    var (r1, r2) = (new Lcg(stream), new Lcg(stream));
                    var expected = Original.StartTroubadour(before.Members.ElementAt(m), r1);
                    var member = after.Members.ElementAt(m);
                    var step = SkillActions.Attempt(member, perform, r2);
                    if (step != 0)
                        member.DrainStamina(performance.Stamina);
                    Assert.Equal(expected, step == 0 ? 0 : step < 2 ? 1 : step);
                    Assert.Equal(State(before), State(after));
                    Assert.Equal(r1.Seed, r2.Seed);
                    bonuses.Add(expected);
                }
            }
        }
        Assert.Contains(0, bonuses);
        Assert.Contains(1, bonuses);
        Assert.True(bonuses.Count >= 5, string.Join(", ", bonuses));
    }

    [Fact]
    public void APerformanceScalesChancesAs1Point0s()
    {
        var performance = Action(Skill.Troubadour, "perform").Action.Effects!.OfType<PerformanceEffect>().Single();
        for (var chance = -300; chance <= 600; chance++)
        {
            for (var bonus = 0; bonus <= 300; bonus += bonus < 30 ? 1 : 37)
            {
                foreach (var hostile in new[] { false, true })
                    Assert.Equal(Original.TroubadourScale((short)chance, bonus, hostile), Casting.TroubadourScale((short)chance, bonus, hostile, performance));
            }
        }
    }

    [Fact]
    public void CraftingOffersAndMakesWhat1Point0sCodeDid()
    {
        var recipes = Set.All<RecipeRecord>(RecordTypes.Recipe).ToList();
        var outcomes = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var random = new Random(seed);
            // A few of each recipe's ingredients, or none.
            void Stock(Party party)
            {
                var stock = new Random(seed);
                foreach (var item in recipes.SelectMany(r => r.Ingredients).Select(i => i.Item).Distinct().OrderBy(i => i.ToString(), StringComparer.Ordinal))
                {
                    if (stock.Next(3) != 0)
                        party.Inventory.Add(item, stock.Next(1, 4));
                }
            }
            var size = Build(seed).Members.Count();
            for (var m = 0; m < size; m++)
            {
                var (before, after) = (Build(seed), Build(seed));
                Stock(before);
                Stock(after);
                Assert.Equal(Original.Offered(before, before.Members.ElementAt(m), recipes), Crafting.Offered(after, after.Members.ElementAt(m), recipes));
                foreach (var recipe in recipes)
                {
                    var stream = (uint)(seed * 17 + m * 5 + recipe.Level);
                    (before, after) = (Build(seed), Build(seed));
                    Stock(before);
                    Stock(after);
                    var expected = Original.Make(before, before.Members.ElementAt(m), recipe, new Lcg(stream));
                    Assert.Equal(expected, Crafting.Make(after, after.Members.ElementAt(m), recipe, new Lcg(stream)));
                    Assert.Equal(State(before), State(after));
                    outcomes.Add($"{(recipe.Skill == Crafting.Mechanic ? "armor" : "potion")} {expected}");
                }
            }
        }
        Assert.Superset(new HashSet<string>
        {
            "potion Made", "potion Failed", "potion TooLow", "potion MissingIngredients", "armor Made", "armor Failed", "armor MissingIngredients",
        }, outcomes);
    }

    // What the comparisons hold the same: every member's hit points and stats, and the party's items.
    private static string State(Party party) =>
        string.Join("; ", party.Members.Select(m => $"{m.Hp} {string.Join(",", Enum.GetValues<Stat>().Select(s => $"{m.Stats.Base(s)}/{m.Stats.Modified(s)}"))}"))
        + " | " + string.Join(",", party.Inventory.Stacks.Select(s => $"{s.Item.Id}x{s.Quantity}"));

    /// <summary>
    /// The party <paramref name="seed"/> makes, the same each time: 0 to 4 of the recruitable members, each with skills and attributes
    /// moved up or down, Stamina spent, hurt by damage and in its attributes, now and then dead, and a herb or two now and then.
    /// </summary>
    private Party Build(int seed)
    {
        var items = ItemCatalog.From(Set);
        var rules = CharacterRules.From(Set);
        var members = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null).OrderBy(e => e.Id.ToString(), StringComparer.Ordinal).ToList();
        var random = new Random(seed);
        var party = new Party(items) { Rules = rules };
        var size = 1 + seed % 4;
        foreach (var record in members.OrderBy(_ => random.Next()).Take(size))
        {
            var member = Character.Create(record, rules, Set.Get<SpellRecord>, items: items);
            foreach (var skill in Enum.GetValues<Skill>())
                member.Skills.Modify(skill, random.Next(-2, 11));
            foreach (var stat in new[] { Stat.Intelligence, Stat.Dexterity, Stat.Willpower })
                member.Stats.ChangeModified(stat, random.Next(-8, 15));
            member.Stats.ChangeCurrent(Stat.Stamina, -random.Next(0, member.Stats.Modified(Stat.Stamina) + 1));
            if (random.Next(3) != 0)
                member.TakeDamage(random.Next(1, 40));
            foreach (var stat in Original.RestoreOrder.Where(_ => random.Next(3) == 0))
                member.Stats.ChangeCurrent(stat, -random.Next(1, 6));
            if (random.Next(8) == 0)
            {
                foreach (var stat in new[] { Stat.Endurance, Stat.Stamina, Stat.Level })
                    member.Stats.ChangeCurrent(stat, -member.Stats.Modified(stat));
            }
            party.Add(member);
        }
        if (random.Next(4) != 0)
            party.Inventory.Add(items.Rules.Herb, random.Next(1, 3));
        return party;
    }

    /// <summary>
    /// The port's skill actions as they were in code before the records carried them (<c>Crafting.LayOnHands</c>, <c>HerbHeal</c>,
    /// <c>Restore</c>, <c>Offered</c>, <c>Make</c>, <c>Brew</c> and <c>MakeArmor</c>; <c>Battle.SpellRows</c>' skill rows and
    /// <c>StartTroubadour</c>'s roll; <c>Casting.TroubadourScale</c>), each ported from 1.0's machine code.
    /// </summary>
    private static class Original
    {
        public static readonly IReadOnlyList<Stat> RestoreOrder =
            [Stat.Intelligence, Stat.Willpower, Stat.Dexterity, Stat.Endurance, Stat.Strength, Stat.Stamina];

        private static readonly RecordId Alchemist = ((SkillId)Skill.Alchemist).Record, Mechanic = ((SkillId)Skill.Mechanic).Record;

        public static HealResult LayOnHands(Character healer, Character target, bool barred)
        {
            var before = target.Hp;
            if (before == target.MaxHp)
                return new(HealOutcome.AlreadyWell);
            if (barred)
                return new(HealOutcome.Barred);
            if (healer.Stats.Modified(Stat.Stamina) < 3)
                return new(HealOutcome.Failed);
            healer.DrainStamina(3);
            target.Heal((ushort)(healer.Skills.Modified(Skill.Healer) * 2 + 5));
            var healed = (short)(target.Hp - before);
            return healed > 0 ? new(HealOutcome.Healed, healed) : new(HealOutcome.Failed);
        }

        public static HealResult HerbHeal(Party party, Character healer, Character target, IRandom random, bool barred)
        {
            var level = healer.Skills.Modified(Skill.Healer);
            var cost = (short)Math.Max(5 - level, 1);
            var before = target.Hp;
            if (before == target.MaxHp)
                return new(HealOutcome.AlreadyWell);
            if (!TakeHerb(party))
                return new(HealOutcome.Missing);
            if (healer.Stats.Modified(Stat.Stamina) < cost)
                return new(HealOutcome.Failed);
            if (barred)
                return new(HealOutcome.Barred);
            healer.DrainStamina(cost);
            var total = (short)(healer.Stats.Modified(Stat.Intelligence) * 4 + level * 11);
            var roll = (short)random.RollD(1, 100);
            if (roll >= total)
                return new(HealOutcome.Failed);
            target.Heal((ushort)(healer.Rules.Checks.Step((short)(total - roll)) * 4));
            var healed = (short)(target.Hp - before);
            return healed != 0 ? new(HealOutcome.Healed, healed) : new(HealOutcome.Failed);
        }

        public static HealResult Restore(Party party, Character healer, Character target, Stat stat, IRandom random)
        {
            if (!target.Stats.IsHurt(stat))
                return new(HealOutcome.AlreadyWell);
            var level = healer.Skills.Modified(Skill.Healer);
            var cost = (short)Math.Max(15 - level, 0);
            if (!TakeHerb(party))
                return new(HealOutcome.Missing);
            if (healer.Stats.Modified(Stat.Stamina) < cost)
                return new(HealOutcome.Failed);
            healer.DrainStamina(cost);
            var total = (short)(healer.Stats.Modified(Stat.Intelligence) * 2 + level * 5);
            var roll = random.RollD(1, 100);
            if (roll >= total)
                return new(HealOutcome.Failed);
            var amount = (short)(healer.Rules.Checks.Step((short)(total - roll)) * 2);
            var before = target.Stats.Modified(stat);
            if (target.Stats.Base(stat) < before + amount)
                amount = (short)(target.Stats.Base(stat) - before);
            target.Stats.ChangeCurrent(stat, (sbyte)amount);
            var restored = target.Stats.Modified(stat) - before;
            return restored > 0 ? new(HealOutcome.Healed, restored) : new(HealOutcome.Failed);
        }

        private static bool TakeHerb(Party party) => party.Inventory.Take(party.Inventory.Catalog.Rules.Herb);

        // Battle.SpellRows' skill rows, the combat text's words and CombatMenu's icons.
        public static List<(string Text, RecordId? Icon)> SkillRows(Character sheet, PartyInventory inventory, (string Lay, string Herbs, string Perform) text)
        {
            var rows = new List<(string, RecordId?)>();
            var healer = sheet.Skills.Modified(Skill.Healer);
            var stamina = sheet.Stats.Modified(Stat.Stamina);
            if (healer != 0 && stamina >= Math.Max(1, 11 - healer))
                rows.Add((text.Lay, RecordId.Hex(RecordTypes.Image, 0x0185)));
            if (healer != 0 && inventory.Has(inventory.Catalog.Rules.Herb) && stamina >= Math.Max(1, 5 - healer))
                rows.Add((text.Herbs, RecordId.Hex(RecordTypes.Image, 0x0185)));
            if (sheet.Skills.Modified(Skill.Troubadour) != 0)
                rows.Add((text.Perform, RecordId.Hex(RecordTypes.Image, 0x018C)));
            return rows;
        }

        // Battle.StartTroubadour past its tests of a performance going and no Stamina: the bonus, or 0 for a failure.
        public static int StartTroubadour(Character sheet, IRandom random)
        {
            var skill = sheet.Skills.Modified(Skill.Troubadour);
            var chance = (short)((skill * 5 + sheet.Stats.Modified(Stat.Intelligence)) * 2);
            var roll = (short)random.RollD(1, 100);
            if (chance < roll)
                return 0;
            var step = sheet.Rules.Checks.Step((short)(chance - roll));
            sheet.DrainStamina(3);
            return step < 2 ? 1 : step;
        }

        public static int TroubadourScale(short chance, int troubadour, bool hostile)
        {
            if ((byte)troubadour == 0)
                return chance;
            var share = (byte)troubadour * 0.01f;
            var factor = hostile ? 0.95f - share : share + 1.05f;
            return (short)(int)(chance * factor);
        }

        public static IEnumerable<RecipeRecord> Offered(Party party, Character member, IEnumerable<RecipeRecord> recipes) => recipes.Where(r =>
            r.Skill == Alchemist ? r.Level <= member.Skills.Modified(Skill.Alchemist)
            : r.Skill == Mechanic && r.Level <= member.Skills.Base(Skill.Mechanic) && r.Ingredients.All(i => party.Inventory.Has(i.Item)));

        public static CraftResult Make(Party party, Character member, RecipeRecord recipe, IRandom random) =>
            recipe.Skill == Mechanic ? MakeArmor(party, member, recipe, random) : Brew(party, member, recipe, random);

        private static CraftResult Brew(Party party, Character member, RecipeRecord recipe, IRandom random)
        {
            var inventory = party.Inventory;
            if (recipe.Ingredients.Any(i => inventory.Count(i.Item) < i.Count))
                return CraftResult.MissingIngredients;
            if (inventory.Count(recipe.Product) >= inventory.Catalog.Rules.StackLimit)
                return CraftResult.StackFull;
            foreach (var ingredient in recipe.Ingredients)
                inventory.Take(ingredient.Item, ingredient.Count);
            if (SkillId.TryFromRecord(recipe.Skill) is not { } skill || member.Skills.Modified(skill) < recipe.Level)
                return CraftResult.TooLow;
            var step = CraftCheck(member, skill, random);
            if (step == 0 || step < recipe.Step)
                return CraftResult.Failed;
            return inventory.Add(recipe.Product) ? CraftResult.Made : CraftResult.Failed;
        }

        private static CraftResult MakeArmor(Party party, Character member, RecipeRecord recipe, IRandom random)
        {
            var inventory = party.Inventory;
            var step = SkillId.TryFromRecord(recipe.Skill) is { } skill ? CraftCheck(member, skill, random) : 0;
            var hide = recipe.Ingredients[0].Item;
            if (!inventory.Has(hide))
                return CraftResult.MissingIngredients;
            inventory.Take(hide);
            if (step < recipe.Step)
                return CraftResult.Failed;
            inventory.Add(recipe.Product);
            return CraftResult.Made;
        }

        private static int CraftCheck(Character member, SkillId skill, IRandom random) =>
            member.Rules.Checks is var checks && checks.Of(skill, CheckUse.Craft) is { } check ? checks.Check(member, skill, check, random) : 0;
    }
}
