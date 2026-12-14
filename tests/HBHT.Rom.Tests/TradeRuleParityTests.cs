using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Flags;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// Shops, containers, traps, batteries and charges (docs/systems/items.md), as the importer writes them, against the port's code for them
/// before they came out of it, which this keeps a copy of.
/// </summary>
public sealed class TradeRuleParityTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private Party NewParty(ItemCatalog items, params RecordId[] members)
    {
        var rules = CharacterRules.From(Set);
        var party = new Party(items);
        foreach (var member in members)
            Assert.True(party.Add(Character.Create(Set.Get<EntityRecord>(member), rules, Set.Get<SpellRecord>, items: items)));
        return party;
    }

    private static readonly RecordId[] Four = [Alaron, Entity(0x0240), Entity(0x0241), Entity(0x0242)];

    /// <summary><c>Shop.BarterFactor</c> as it was, taking its Stamina.</summary>
    private static float OldBarterFactor(Party party, int shopkeeperMerchant, float step)
    {
        Character? barterer = null;
        var best = 0;
        foreach (var member in party.Members.Where(m => !m.IsDead))
        {
            var level = member.Skills.Modified(Skill.Merchant);
            if (level != 0 && level >= best)
                (barterer, best) = (member, level);
        }
        if (barterer is not null)
        {
            var cost = (short)(15 - best);
            if (cost <= barterer.Stats.Modified(Stat.Stamina))
            {
                barterer.DrainStamina(cost);
                return ((byte)shopkeeperMerchant - best) * step;
            }
        }
        return (byte)shopkeeperMerchant * step;
    }

    /// <summary><c>Shop.Appraise</c> as it was.</summary>
    private static int OldAppraise(Party party, ItemInstance item, int asked)
    {
        var best = (ushort)party.Members.Select(m => (ushort)(m.Stats.Modified(Stat.Intelligence) + m.Skills.Modified(Skill.Merchant) * 6))
            .DefaultIfEmpty().Max();
        float judge = best * best * -0.0186603f;
        judge += best * 2.366025f;
        judge += 50f;
        judge /= 100f;
        judge = Math.Clamp(judge, 0f, 125f);
        float worth = item.Item.Price;
        worth *= judge;
        worth *= 3f;
        worth /= asked;
        return Math.Min((int)HBHT.Core.Rounding.HalfAwayToByte((double)worth), 6);
    }

    /// <summary>The party's Merchant, Intelligence, Stamina and dead at random, in every shop, asked of both.</summary>
    [Fact]
    public void EveryShopBartersAppraisesAndBuysAsItDid()
    {
        var items = ItemCatalog.From(Set);
        var random = new Random(1);
        var keepers = Set.All<ShopRecord>(RecordTypes.Shop).Select(s => (Shop: s, Keeper: Set.Get<EntityRecord>(s.Shopkeeper))).ToList();
        Assert.All(keepers, k => Assert.InRange(k.Keeper.Sheet!.SkillLevel(RecordIds.Skill(5)) ?? -1, 0, 10));
        var judged = new HashSet<int>();
        var paid = 0;
        for (var i = 0; i < 400; i++)
        {
            var (record, keeper) = keepers[i % keepers.Count];
            Party Made(int seed)
            {
                var party = NewParty(items, Four);
                var roll = new Random(seed);
                foreach (var member in party.Members)
                {
                    member.Skills.Modify(Skill.Merchant, roll.Next(0, 16) - member.Skills.Modified(Skill.Merchant));
                    member.Stats.ChangeModified(Stat.Intelligence, roll.Next(0, 41) - member.Stats.Modified(Stat.Intelligence));
                    member.Stats.ChangeCurrent(Stat.Stamina, roll.Next(0, 20) - member.Stats.Modified(Stat.Stamina));
                    if (roll.Next(4) == 0)
                        member.TakeDamage(1000);
                }
                return party;
            }
            var seed = random.Next();
            var (before, after) = (Made(seed), Made(seed));

            var old = OldBarterFactor(before, keeper.Sheet!.SkillLevel(RecordIds.Skill(5)) ?? 0xFF, 0.05f);
            var shop = Shop.Open(record, keeper, after, items);

            Assert.Equal(old, shop.Barter);
            Assert.Equal(before.Members.Select(m => m.Stats.Modified(Stat.Stamina)), after.Members.Select(m => m.Stats.Modified(Stat.Stamina)));
            paid += Made(seed).Members.Sum(m => m.Stats.Modified(Stat.Stamina)) - after.Members.Sum(m => m.Stats.Modified(Stat.Stamina));
            foreach (var stack in shop.Stock.Stacks)
            {
                var line = OldAppraise(before, stack.Instance, shop.BuyPrice(stack.Instance));
                Assert.Equal(line, shop.Appraise(stack.Instance));
                judged.Add(line);
            }
            foreach (var item in items.All)
            {
                after.Inventory.Clear();
                after.Inventory.Add(item.Id);
                var held = after.Inventory.Stacks.Single().Instance;
                Assert.Equal(shop.SellPrice(held) <= 1, shop.Sell(held.Id, 1) == TradeResult.Refused);
            }
        }
        Assert.True(paid > 0);
        Assert.True(judged.Count >= 5, string.Join(", ", judged));

        var window = LootWindow.Showing(new ItemPile(items), 0, NewParty(items, Alaron), items);
        Assert.All(items.All, i => Assert.Equal((int)(i.Price * 0.5f) > 1, window.Droppable(new ItemInstance(i))));
    }

    /// <summary>The containers' kinds, by what the code did with each number.</summary>
    [Fact]
    public void TheContainerKindsAreWhatTheCodeDidByTheirNumber()
    {
        var rules = Set.Singleton<InventoryRecord>();
        var sounds = AudioTables.Read(TestRoms.Get(RomVersionId.Na10)).Containers;
        var kinds = Set.All<ContainerKindRecord>(RecordTypes.ContainerKind).OrderBy(k => int.Parse(k.Id.Key)).ToList();
        Assert.Equal(8, kinds.Count);
        for (var n = 0; n < 8; n++)
        {
            Assert.Equal(n < 4, kinds[n].Stays);
            Assert.Equal(n switch { 4 => rules.Herb, 5 => rules.Spice, 6 => rules.Gemstone, _ => null }, kinds[n].Harvest);
            Assert.Equal(n < 4 ? RecordId.Hex(RecordTypes.Sequence, sounds[n]) : null, kinds[n].Sound);
        }
    }

    /// <summary>
    /// Every container is there by its flags, set and clear in every way, as it was, but a loose item already taken: 1.0 shows it again,
    /// and the port doesn't.
    /// </summary>
    [Fact]
    public void EveryContainerIsThereWhenItWasButALooseItemTaken()
    {
        var shownAgain = new HashSet<string>();
        foreach (var chunk in fixture.Data.ChunkRecords)
        {
            foreach (var o in chunk.Objects.OfType<ContainerObject>())
            {
                var flags = new[] { o.Visible?.Flag, o.Enabled?.Flag, o.Opened, o.Exploded }.OfType<RecordId>().Distinct().ToList();
                for (var bits = 0; bits < 1 << flags.Count; bits++)
                {
                    bool IsSet(RecordId f) => flags.IndexOf(f) is >= 0 and var i && (bits >> i & 1) != 0;
                    var (opened, exploded) = (o.Opened is { } a && IsSet(a), o.Exploded is { } b && IsSet(b));
                    var chest = int.Parse(o.Kind.Key) < 4;
                    var was = chest ? !opened && !exploded
                        : (o.Visible is not { } v || IsSet(v.Flag) != v.Inverted) && (o.Enabled is not { } e || IsSet(e.Flag) != e.Inverted);
                    if (was && !chest && opened)
                    {
                        Assert.False(MapObjectPresence.There(o, IsSet));
                        // Its gates say it's there and nothing says they go with the opened flag: what was seen again for certain.
                        if (o.Used is null)
                            shownAgain.Add(Set.Get<ItemRecord>(o.Item!.Value).Name);
                        continue;
                    }
                    Assert.Equal(was, MapObjectPresence.There(o, IsSet));
                }
            }
        }
        Assert.Equal(["Amaranth", "Ehud's Staff", "Hockey Stick", "Lighthouse Scroll", "Lightreaver"], shownAgain.Order(StringComparer.Ordinal));
    }

    /// <summary>The Lighthouse Scroll, under Port Saiid, taken: its chunk loaded again has neither it nor its model.</summary>
    [Fact]
    public void TheLighthouseScrollIsntThereOnceItsTaken()
    {
        var game = StorySaves.Game(Set, 'A');
        var chunk = fixture.Data.Chunk(Chunk(2, "E01"));
        var scroll = chunk.Objects.OfType<ContainerObject>().Single(o => o.Index == 7);
        LoadedMap Load() => LoadedMap.Activate(chunk, Worlds.Chunk(), game.Flags, game.Memory, Set.Get<ContainerKindRecord>, game.Party, new Lcg());

        game.Flags.Set(scroll.Opened!.Value, false);
        var before = Load();
        var model = before.Linked<SceneObject>(scroll)!;
        Assert.Equal((true, true), (before.IsActive(scroll.Index), before.IsActive(model.Index)));

        game.Flags.Set(scroll.Opened.Value, true);
        var after = Load();
        Assert.Equal((false, false), (after.IsActive(scroll.Index), after.IsActive(model.Index)));
    }

    [Fact]
    public void ATrapHurtsAndIsCalledWhatItWas()
    {
        var trap = Set.Singleton<ExplosionRecord>().Trap;
        Assert.Equal((4, 3, 6), (trap.Die, trap.ModerateFrom, trap.VeryFrom));
        var items = ItemCatalog.From(Set);
        for (var seed = 0u; seed < 200; seed++)
        {
            var level = (int)(seed % 10) + 1;
            var (party, old) = (NewParty(items, Four), new Lcg(seed));
            var random = new Lcg(seed);
            var expected = party.Members.Select(_ => level * old.RollD(1, 4) < 2 ? 1 : (short)(level * old.RollD(1, 4))).ToList();
            var left = party.Members.Zip(expected, (m, d) => Math.Max(m.Stats.Modified(Stat.Endurance) - d, 1)).ToList();
            Assert.Equal(expected, Containers.TrapDamage(party, level, trap, random).Select(h => h.Damage));
            Assert.Equal(left, party.Members.Select(m => m.Stats.Modified(Stat.Endurance)));
            Assert.Equal(old.Seed, random.Seed);
        }
    }

    /// <summary>A wand's or scroll's spell, and no other item's, spends its charges and goes with the last; Stamina is a battery's alone.</summary>
    [Fact]
    public void ChargesAndBatteriesAreTheirItemsAsTheirKindAndStatWere()
    {
        var db = HBHT.Rom.Db.GameDb.Read(TestRoms.Get(RomVersionId.Na10));
        var batteries = db.Weapons.Select(w => (w.Id, w.Bonuses)).Concat(db.Armor.Select(a => (a.Id, a.Bonuses))).Concat(db.Gear.Select(g => (g.Id, g.Bonuses)))
            .Where(x => x.Bonuses.Stat == 5).ToDictionary(x => TestRoms.ItemId(x.Id.Value), x => x.Bonuses.StatBonus);
        Assert.Equal(12, batteries.Count);
        foreach (var item in Set.All<ItemRecord>(RecordTypes.Item))
        {
            Assert.Equal(batteries.TryGetValue(item.Id, out var holds) ? holds : null, item.Bonuses?.Battery);
            Assert.False(item.Bonuses?.Stats?.ContainsKey(RecordIds.Stat(5)) == true);
            var spent = item.Kind is ItemKind.Wand or ItemKind.Scroll;
            if (item.Bonuses?.Spell is { } spell)
                Assert.Equal((spent, spent), (spell.SpendsCharges, spell.GoneWhenSpent));
        }
    }

    private static readonly RecordId Fireball = RecordId.Hex(RecordTypes.Spell, 0x0305);

    /// <summary>
    /// In a battle: a wand of two charges casts twice and is gone as that turn ends; a belt casts without end; and a mod's sword spends
    /// its charges too, one staying in hand on empty and one gone, as their fields say.
    /// </summary>
    [Fact]
    public void AnItemsSpellSpendsItsChargesAndGoesAsItsFieldsSay()
    {
        using var temp = new TempPlugins();
        static string Item(string id, string kind, string spell, string more = "") => $$"""
            { "id": "mymod:item/{{id}}", "name": "{{id}}", "icon": "aidyn:image/0x35DC", "price": 10, "kind": "{{kind}}", {{more}}
              "bonuses": { "spell": { "spell": "{{Fireball}}", "level": 1, {{spell}} } } }
            """;
        const string Spent = "\"charges\": 2, \"spendsCharges\": true", Gone = Spent + ", \"goneWhenSpent\": true";
        const string Sword = "\"weapon\": { \"weaponSkill\": \"aidyn:weaponskill/8\", \"damage\": 5, \"range\": 3, \"hit\": 0, \"request\": \"aidyn:request/16\" },";
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("mymod", ["aidyn"], ("items.json",
            $"[{Item("wand", "Wand", Gone)}, {Item("belt", "Belt", "\"charges\": 2")}, {Item("keeps", "Weapon", Spent, Sword)}, {Item("goes", "Weapon", Gone, Sword)}]"))]);
        Assert.Empty(set.Validate(unread: false).Problems);

        Assert.Equal((0, false), Cast("wand", new SpellChoice(SpellSourceKind.Gear, 0)));
        Assert.Equal((2, true), Cast("belt", new SpellChoice(SpellSourceKind.Gear, 0)));
        Assert.Equal((0, true), Cast("keeps", new SpellChoice(SpellSourceKind.Weapon)));
        Assert.Equal((0, false), Cast("goes", new SpellChoice(SpellSourceKind.Weapon)));

        (int? Charges, bool Worn) Cast(string id, SpellChoice choice)
        {
            var (battle, game, _) = TestBattles.Plain(set);
            var caster = battle.Slots[0]!;
            var rat = battle.Combatants.First(c => c.Hostile);
            var equipment = caster.Sheet.Equipment;
            foreach (var worn in equipment.All.ToList())
                equipment.Remove(worn);
            var item = new ItemInstance(game.Party.Inventory.Catalog[RecordId.Parse($"mymod:item/{id}")]);
            equipment.Restore(item, gearSlot: 0);
            for (var cast = 0; cast < 2; cast++)
            {
                caster.Spell = choice;
                rat.Sheet.Stats.ChangeCurrent(Stat.Endurance, 100);
                var outcome = Assert.Single(battle.Cast(caster, caster.CurrentSpell(game.Rules.Magic)!, [rat]));
                Assert.NotEqual(CastResult.NotCast, outcome.Result);
                battle.EndTurn(caster);
                if (cast == 0)
                    Assert.Contains(item, equipment.All);
            }
            return (item.Charges, equipment.All.Contains(item));
        }
    }

    /// <summary>
    /// A mod's: a mushroom ring that rings as it's picked, a cabinet that stays and plays nothing, a locked loose item that's still there
    /// after a failed pick, and haggling by the Diplomat.
    /// </summary>
    [Fact]
    public void AModsContainerKindsAndHagglerPlay()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([fixture.Data.Dir, temp.Add("mymod", ["aidyn"], ("kinds.json", """
            [
              { "id": "mymod:containerkind/ring", "name": "Mushroom ring", "harvest": "aidyn:item/0x0124", "sound": "aidyn:sequence/0x072D" },
              { "id": "mymod:containerkind/cabinet", "name": "Cabinet", "stays": true },
              { "patch": "aidyn:skill/5", "checks": { "barter": null, "appraise": null } },
              { "patch": "aidyn:skill/1", "checks": { "barter": { "who": "Best", "perLevel": 1, "stamina": { "flat": 2 } } } }
            ]
            """))]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var items = ItemCatalog.From(set);
        var flags = FlagNetwork.Load(set);

        var ring = set.Get<ContainerKindRecord>(RecordId.Parse("mymod:containerkind/ring"));
        var pile = new Container(new ContainerObject(0, Vector3.Zero, 1, null, ring.Id, null, null, 0, 0, null, 6, null), ring).Harvest(0.5f, flags, items);
        Assert.Equal((RecordIds.Item(0x0124), 3), (pile.Stacks.Single().Item.Id, pile.Stacks.Single().Quantity));

        var rules = CharacterRules.From(set);
        var party = new Party(items, flags);
        party.Add(Character.Create(set.Get<EntityRecord>(Alaron), rules, set.Get<SpellRecord>, items: items));
        var alaron = party.Members.Single();
        alaron.Skills.Modify(Skill.Diplomat, 4 - alaron.Skills.Modified(Skill.Diplomat));
        var stamina = alaron.Stats.Modified(Stat.Stamina);
        var record = set.All<ShopRecord>(RecordTypes.Shop)[0];
        var keeper = set.Get<EntityRecord>(record.Shopkeeper);
        var shop = Shop.Open(record, keeper, party, items);
        Assert.Equal(((keeper.Sheet!.SkillLevel(RecordIds.Skill(1)) ?? 0) - 4) * 0.05f, shop.Barter);
        Assert.Equal(stamina, alaron.Stats.Modified(Stat.Stamina));
    }
}
