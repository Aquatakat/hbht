using System.Reflection;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The last of magic's and the skills' content as the importer writes it (docs/systems/characters.md#training, #skill-checks, #skill-actions;
/// docs/systems/magic.md#the-effect-vocabulary): who may learn a spell, the part of the day Darkness and Light hold and when the AI casts them,
/// the lock's levels, and what the skills' actions say in the Party tab and the battle, against the port's code for them before they came
/// out of it, which this keeps a copy of. The lock itself is <see cref="SkillCheckParityTests"/>', which plays it against the old code.
/// </summary>
public sealed class MagicAndSkillParityTests(Na10Import fixture)
{
    private const int Parties = 120;

    private PluginSet Set => fixture.Data.Set;

    private IReadOnlyList<string> Common => Set.All<StringsRecord>(RecordTypes.Strings).Single(s => s.Name == "Common").Lines;

    private IReadOnlyList<string> CombatStrings => Set.All<StringsRecord>(RecordTypes.Strings).Single(s => s.Name == "Combat").Lines;

    private SkillActionChoice Action(Skill skill, string key) =>
        new(skill, Set.Get<SkillRecord>(((SkillId)skill).Record)!.Actions!.Single(a => a.Key == key));

    // ---- The code as it was ----

    /// <summary><c>Character.CanLearn</c> as it was.</summary>
    private static SpellLearnability OldCanLearn(Character c, SpellRecord spell)
    {
        if (c.Skills.Base(Skill.Wizard) < spell.Wizard)
            return SpellLearnability.WizardTooLow;
        if (!c.Rules.LearnsEverySchool(c.School) && spell.School != CharacterRules.Unschooled && c.School != spell.School)
            return SpellLearnability.WrongSchool;
        return SpellLearnability.Learnable;
    }

    // The Common lines PartyMenu read (MenuText's HealFailed, AlreadyAtMaxHealth, HealsBy, RestoredBy, StatAtMax, the potions' and flasks'
    // failed, made and components, armor's failed and made, and NoArmorComponents), and the combat strings' offsets Battle read.
    private const int HealFailed = 438, AlreadyAtMaxHealth = 439, HealsBy = 440, RestoredBy = 446, StatAtMax = 470, PotionFailed = 455,
        PotionMade = 456, PotionComponents = 457, FlaskFailed = 458, FlaskMade = 459, FlaskComponents = 460, NoArmorComponents = 461,
        ArmorFailed = 463, ArmorMade = 464;

    private const int HealsLine = 0x10, HealingFailsLine = 0x1C, PerformingLine = 0xC0, TooWeakLine = 0xC4, FailsToPerformLine = 0xC8,
        PerformsLine = 0xCC, KeepsPerforming = 0xD0;

    /// <summary><c>PartyMenu.Healed</c> and the Restore's lines in <c>Choose</c> as they were.</summary>
    private string OldHealed(Character healer, Character who, HealResult result, string? stat) => stat is null
        ? result.Outcome switch
        {
            HealOutcome.Healed => MenuText.Fill(Common[HealsBy], healer.Name, who.Name, result.Amount),
            HealOutcome.AlreadyWell => MenuText.Fill(Common[AlreadyAtMaxHealth], who.Name),
            _ => MenuText.Fill(Common[HealFailed], healer.Name),
        }
        : result.Outcome switch
        {
            HealOutcome.Healed => MenuText.Fill(Common[RestoredBy], who.Name, stat, result.Amount),
            HealOutcome.AlreadyWell => MenuText.Fill(Common[StatAtMax], who.Name, stat),
            _ => MenuText.Fill(Common[HealFailed], healer.Name),
        };

    /// <summary><c>PartyMenu.Brew</c>'s line as it was.</summary>
    private string OldBrewed(CraftResult result, bool flask) => Common[result switch
    {
        CraftResult.MissingIngredients => flask ? FlaskComponents : PotionComponents,
        CraftResult.Made => flask ? FlaskMade : PotionMade,
        _ => flask ? FlaskFailed : PotionFailed,
    }];

    /// <summary><c>Battle.Format</c> as it was: each <c>%s</c> in turn.</summary>
    private static string OldFormat(string line, params string[] values)
    {
        foreach (var value in values)
        {
            var at = line.IndexOf("%s", StringComparison.Ordinal);
            if (at < 0)
                break;
            line = string.Concat(line.AsSpan(0, at), value, line.AsSpan(at + 2));
        }
        return line;
    }

    private string OldCombat(int offset, params string[] values) => OldFormat(CombatStrings[offset / 4], values);

    // ---- Learning ----

    [Fact]
    public void EveryEntityLearnsTheSpellsItDid()
    {
        var rules = CharacterRules.From(Set);
        var spells = Set.All<SpellRecord>(RecordTypes.Spell).ToList();
        var seen = new HashSet<SpellLearnability>();
        foreach (var entity in Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Sheet is not null))
        {
            Assert.Null(entity.Sheet!.Learns);
            var character = Character.Create(entity, rules, Set.Get<SpellRecord>);
            foreach (var wizard in new[] { 0, 3, 10 })
            {
                if (character.Skills.CanLearn(Skill.Wizard) && character.Skills.Base(Skill.Wizard) < wizard)
                    character.Skills.Train(Skill.Wizard, wizard - character.Skills.Base(Skill.Wizard));
                foreach (var spell in spells)
                {
                    var expected = OldCanLearn(character, spell);
                    Assert.True(expected == character.CanLearn(spell), $"{entity.Name} and {spell.Name}: {expected}");
                    seen.Add(expected);
                }
            }
        }
        Assert.Equal(Enum.GetValues<SpellLearnability>().ToHashSet(), seen);
    }

    // ---- Darkness and Light ----

    [Fact]
    public void DarknessAndLightHoldTheOldPartsAndTheAiCastsThemWhenItDid()
    {
        var rules = CharacterRules.From(Set);
        PartOfDayEffect Hold(int spell) => Set.Get<SpellRecord>(RecordId.Hex(RecordTypes.Spell, spell))!.Effects!.OfType<PartOfDayEffect>().Single();
        // The old effect's Night, and what the code made of it: the part held (EffectRules), the sky (SpellFx) and the AI's test (SpellValues).
        foreach (var (effect, night) in new[] { (Hold(0x0316), true), (Hold(0x032D), false) })
        {
            Assert.Equal(night ? PartOfDay.Night : PartOfDay.Midday, effect.Part);
            Assert.Equal(night ? 1.0f : 0.5f, effect.SkyHour / 24f);
            foreach (var now in Enum.GetValues<PartOfDay>())
                Assert.Equal((now == PartOfDay.Night) != night, SpellValues.ChangesAspects(rules, now, effect.Part));
        }
        // Each takes the other's records off, and not its own.
        Assert.NotEqual(Hold(0x0316).Part, Hold(0x032D).Part);
    }

    // ---- Locks ----

    [Fact]
    public void TheLocksLevelsAreTheOldConstants()
    {
        var thief = Set.Get<SkillRecord>(((SkillId)Skill.Thief).Record)!;
        Assert.NotNull(thief.Checks!.Lock);
        // Containers.MostLock, and PickLock's 3 and 6.
        Assert.Equal(new LockLevels(10, 3, 6), thief.Checks.LockLevels);
        Assert.All(Set.All<SkillRecord>(RecordTypes.Skill).Where(s => s.Id != thief.Id), s => Assert.Null(s.Checks?.LockLevels));
    }

    // ---- The Party tab's lines ----

    [Fact]
    public void TheHealersTasksSayWhatTheySaid()
    {
        var tasks = new[] { "layOnHands", "healWithHerbs", "restore" };
        var said = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var size = Build(seed).Members.Count();
            for (var user = 0; user < size; user++)
            {
                if (!Build(seed).Members.ElementAt(user).Skills.CanLearn(Skill.Healer))
                    continue;
                foreach (var (task, row) in tasks.Select((t, i) => (t, i)))
                {
                    var choice = Action(Skill.Healer, task);
                    var stats = SkillActions.StatChoice(choice.Action);
                    for (var target = 0; target < size; target++)
                    {
                        if (choice.Action.Target == ActionTarget.OtherAlly && target == user || Build(seed).Members.ElementAt(target).IsDead)
                            continue;
                        foreach (var stat in stats.Count > 0 ? Enumerable.Range(0, stats.Count).Select(i => (int?)i) : [null])
                        {
                            var stream = (uint)(seed * 977 + user * 31 + target * 7 + row * 3 + (stat ?? 0));
                            // The old: the action on a twin party, its line by the old code.
                            var twin = Build(seed);
                            var (healer, who) = (twin.Members.ElementAt(user), twin.Members.ElementAt(target));
                            var restored = stat is { } s ? StatId.FromRecord(stats[s]) : (Stat?)null;
                            var result = SkillActions.Use(twin, healer, choice, who, new Lcg(stream), restored);
                            var expected = OldHealed(healer, who, result, restored is { } r ? healer.Rules[r].Name : null);

                            // The new: through the Party tab.
                            var party = Build(seed);
                            var menu = PartyMenu.From(Set, party, user, new Lcg(stream));
                            OpenSkill(menu, Skill.Healer);
                            menu.Crafting!.Rows.Point(row);
                            menu.Accept();
                            Fade(menu);
                            var targets = menu.Crafting!;
                            targets.Rows.Point(targets.Rows.Rows.Select((t, i) => (t, i)).First(e => e.t.Member == target).i);
                            menu.Accept();
                            if (stat is { } chosen)
                            {
                                menu.Crafting!.Rows.Point(chosen);
                                menu.Accept();
                            }
                            Assert.True(expected == menu.Message?.Text, $"{task} {seed} {user}>{target} {stat}: \"{expected}\" against \"{menu.Message?.Text}\"");
                            said.Add($"{task} {result.Outcome}");
                        }
                    }
                }
            }
        }
        Assert.Superset(new HashSet<string>
        {
            "layOnHands Healed", "layOnHands AlreadyWell", "layOnHands Failed", "healWithHerbs Healed", "healWithHerbs AlreadyWell",
            "healWithHerbs Missing", "restore Healed", "restore AlreadyWell", "restore Failed",
        }, said);
    }

    [Fact]
    public void CraftingSaysWhatItSaid()
    {
        var items = ItemCatalog.From(Set);
        var recipes = Set.All<RecipeRecord>(RecordTypes.Recipe).ToList();
        var said = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, Parties))
        {
            var size = Build(seed).Members.Count();
            for (var user = 0; user < size; user++)
            {
                foreach (var skill in new[] { Skill.Alchemist, Skill.Mechanic })
                {
                    if (!Build(seed).Members.ElementAt(user).Skills.CanLearn(skill))
                        continue;
                    var menu = PartyMenu.From(Set, Build(seed), user, new Lcg((uint)seed));
                    OpenSkill(menu, skill);
                    if (menu.Crafting is not { } crafting)
                    {
                        // Nothing to make: the Mechanic's line.
                        Assert.Equal(Skill.Mechanic, skill);
                        Assert.Equal(Common[NoArmorComponents], menu.Message?.Text);
                        said.Add("none");
                        continue;
                    }
                    for (var row = 0; row < crafting.Rows.Rows.Count; row++)
                    {
                        var stream = (uint)(seed * 389 + user * 17 + row);
                        var twin = Build(seed);
                        var recipe = crafting.Rows.Rows[row].Recipe!;
                        var flask = Potions.IsFlask(items[recipe.Product]);
                        var result = skill == Skill.Alchemist
                            ? Crafting.Brew(twin, twin.Members.ElementAt(user), recipe, new Lcg(stream))
                            : Crafting.MakeArmor(twin, twin.Members.ElementAt(user), recipe, new Lcg(stream));
                        var expected = skill == Skill.Alchemist ? OldBrewed(result, flask) : Common[result == CraftResult.Made ? ArmorMade : ArmorFailed];

                        var made = PartyMenu.From(Set, Build(seed), user, new Lcg(stream));
                        OpenSkill(made, skill);
                        made.Crafting!.Rows.Point(row);
                        made.Accept();
                        Assert.True(expected == made.Message?.Text, $"{skill} {seed} {user} {recipe.Id}: \"{expected}\" against \"{made.Message?.Text}\"");
                        said.Add($"{skill} {(flask ? "flask" : "")} {result}");
                    }
                }
            }
        }
        Assert.Superset(new HashSet<string>
        {
            "none", "Alchemist  Made", "Alchemist  Failed", "Alchemist  MissingIngredients", "Alchemist flask Made", "Alchemist flask Failed",
            "Alchemist flask MissingIngredients", "Alchemist  StackFull", "Mechanic  Made", "Mechanic  Failed",
        }, said);
    }

    // ---- The battle's lines ----

    [Fact]
    public void TheHealerInABattleSaysWhatItSaid()
    {
        var said = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, 40))
        {
            foreach (var task in new[] { "layOnHands", "healWithHerbs" })
            {
                var built = TestBattles.Plain(Set, seed: TestBattles.Seed + (uint)seed);
                var battle = built.Battle;
                var party = Enumerable.Range(0, 4).Select(i => battle.Slots[i]).OfType<Combatant>().ToList();
                var random = new Random(seed);
                var (a, t) = (party[random.Next(party.Count)], party[random.Next(party.Count)]);
                if (random.Next(3) != 0)
                    t.Sheet.TakeDamage(random.Next(1, 30));
                if (random.Next(2) == 0)
                    built.Game.Party.Inventory.Add(ItemCatalog.From(Set).Rules.Herb, 1);
                a.Sheet.Stats.ChangeCurrent(Stat.Stamina, -random.Next(0, a.Sheet.Stats.Modified(Stat.Stamina) + 1));
                a.SkillAction = Action(Skill.Healer, task);
                var before = t.Sheet.Hp;
                battle.ResolveHealer(a, t);
                var healed = t.Sheet.Hp > before;
                var expected = healed ? OldCombat(HealsLine, a.Sheet.Name, t.Sheet.Name) : OldCombat(HealingFailsLine, a.Sheet.Name);
                Assert.Equal(expected, battle.Lines.Shown);
                said.Add($"{task} {healed}");
            }
        }
        Assert.Superset(new HashSet<string> { "layOnHands True", "layOnHands False", "healWithHerbs True", "healWithHerbs False" }, said);
    }

    [Fact]
    public void APerformanceSaysWhatItSaid()
    {
        var prompted = typeof(Battle).GetField("_prompted", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var keeps = typeof(Battle).GetMethod("KeepsPerforming", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var perform = Action(Skill.Troubadour, "perform");
        var said = new HashSet<string>();
        foreach (var seed in Enumerable.Range(0, 40))
        {
            foreach (var start in new[] { "busy", "busyNoOne", "tired", "roll" })
            {
                var setup = start;
                var battle = TestBattles.Plain(Set, seed: TestBattles.Seed + (uint)seed).Battle;
                var party = Enumerable.Range(0, 4).Select(i => battle.Slots[i]).OfType<Combatant>().ToList();
                var c = party[seed % party.Count];
                var other = party[(seed + 1) % party.Count];
                prompted.SetValue(battle, perform);
                string expected;
                switch (setup)
                {
                    case "busy":
                        battle.TroubadourBonus = 3;
                        other.Flags |= CombatantFlags.Performing;
                        expected = OldCombat(PerformingLine, other.Sheet.Name);
                        break;
                    case "busyNoOne":
                        battle.TroubadourBonus = 3;
                        expected = OldCombat(FailsToPerformLine, c.Sheet.Name);
                        break;
                    case "tired":
                        c.Sheet.Stats.ChangeCurrent(Stat.Stamina, -c.Sheet.Stats.Modified(Stat.Stamina));
                        expected = OldCombat(TooWeakLine, c.Sheet.Name);
                        break;
                    default:
                        expected = "";
                        break;
                }
                battle.StartTroubadour(c);
                if (setup == "roll")
                {
                    expected = OldCombat(c.Performing ? PerformsLine : FailsToPerformLine, c.Sheet.Name);
                    if (c.Performing)
                    {
                        // The performer's turns after: Battle.Line's every %s.
                        Assert.Equal(CombatStrings[KeepsPerforming / 4].Replace("%s", c.Sheet.Name, StringComparison.Ordinal),
                            (string?)keeps.Invoke(battle, [c]));
                    }
                    setup = c.Performing ? "performs" : "fails";
                }
                Assert.Equal(expected, battle.Lines.Shown);
                Assert.Equal(expected, battle.Lines.Queued);
                said.Add(setup);
            }
        }
        Assert.Superset(new HashSet<string> { "busy", "busyNoOne", "tired", "performs", "fails" }, said);
    }

    // ---- The parties ----

    // A party of 1 to 4 of the recruitable members, their skills, stats, Stamina and hurts varied, some dead, with herbs, ingredients for
    // the recipes and sometimes a full stack of a potion.
    private Party Build(int seed)
    {
        var items = ItemCatalog.From(Set);
        var rules = CharacterRules.From(Set);
        var members = Set.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null).OrderBy(e => e.Id.ToString(), StringComparer.Ordinal).ToList();
        var random = new Random(seed);
        var party = new Party(items) { Rules = rules };
        foreach (var record in members.OrderBy(_ => random.Next()).Take(1 + seed % 4))
        {
            var member = Character.Create(record, rules, Set.Get<SpellRecord>, items: items);
            foreach (var skill in new[] { Skill.Healer, Skill.Alchemist, Skill.Mechanic })
            {
                if (member.Skills.CanLearn(skill))
                    member.Skills.Train(skill, random.Next(1, 9));
                member.Skills.Modify(skill, random.Next(-2, 4));
            }
            foreach (var stat in new[] { Stat.Intelligence, Stat.Dexterity, Stat.Willpower })
                member.Stats.ChangeModified(stat, random.Next(-8, 15));
            member.Stats.ChangeCurrent(Stat.Stamina, -random.Next(0, member.Stats.Modified(Stat.Stamina) + 1));
            if (random.Next(3) != 0)
                member.TakeDamage(random.Next(1, 40));
            foreach (var stat in new[] { Stat.Intelligence, Stat.Willpower, Stat.Dexterity, Stat.Endurance, Stat.Strength }.Where(_ => random.Next(3) == 0))
                member.Stats.ChangeCurrent(stat, -random.Next(1, 6));
            if (random.Next(10) == 0)
            {
                foreach (var stat in new[] { Stat.Endurance, Stat.Stamina, Stat.Level })
                    member.Stats.ChangeCurrent(stat, -member.Stats.Modified(stat));
            }
            party.Add(member);
        }
        if (random.Next(4) != 0)
            party.Inventory.Add(items.Rules.Herb, random.Next(1, 3));
        foreach (var recipe in Set.All<RecipeRecord>(RecordTypes.Recipe).Where(_ => random.Next(3) == 0))
        {
            foreach (var ingredient in recipe.Ingredients.Where(_ => random.Next(5) != 0))
                party.Inventory.Add(ingredient.Item, ingredient.Count);
            if (random.Next(12) == 0)
                party.Inventory.Add(recipe.Product, items.Rules.StackLimit);
        }
        return party;
    }

    private static void OpenSkill(PartyMenu menu, Skill skill)
    {
        menu.ShowList(PartyList.Skills);
        menu.Point(menu.Skills.Rows.Select((r, i) => (r, i)).First(e => e.r.Skill == skill).i);
        menu.Accept();
        Fade(menu);
    }

    private static void Fade(PartyMenu menu)
    {
        for (var i = 0; i < 5; i++)
            menu.Step();
    }
}
