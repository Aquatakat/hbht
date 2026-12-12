using HBHT.Core.Characters;
using HBHT.Core.Flags;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Shops, containers and recipes run against the records imported from 1.0.</summary>
public sealed class TradeImportTests(Na10Import fixture)
{
    private PluginSet Set => fixture.Data.Set;

    private Party NewParty(ItemCatalog items, FlagNetwork flags)
    {
        var rules = CharacterRules.From(Set);
        var party = new Party(items, flags);
        party.Add(Character.Create(Set.Get<EntityRecord>(RecordId.Hex(RecordTypes.Entity, 0x023F)), rules, Set.Get<SpellRecord>, items: items));
        return party;
    }

    [Fact]
    public void EveryShopOpensWithItsStockAtItsPrices()
    {
        var items = ItemCatalog.From(Set);
        var flags = FlagNetwork.Load(Set);

        foreach (var record in Set.All<ShopRecord>(RecordTypes.Shop))
        {
            var shopkeeper = Set.Get<EntityRecord>(record.Shopkeeper);
            var shop = Shop.Open(record, shopkeeper, NewParty(items, flags), items);
            Assert.Equal(record.Stock.Select(s => s.Item).Distinct().Count(), shop.Stock.Stacks.Count);
            foreach (var slot in record.Stock.Where(s => record.Stock.Count(o => o.Item == s.Item) == 1))
                Assert.Equal((int)(items[slot.Item].Price * slot.PriceMultiplier), shop.Stock.Find(slot.Item)!.Instance.Price);
            // Alaron starts with no Merchant, so the shopkeeper's level sets the factor alone.
            Assert.Equal(shopkeeper.CharacterSheet.Skills[RecordIds.Skill(5)] * items.Rules.MerchantStep, shop.Barter);
        }
    }

    /// <summary>
    /// The four stocks whose price 1.0 wraps at 65,536, whole: what they ask of a party whose best Merchant is 0 and 10. No better
    /// haggler pays more anywhere.
    /// </summary>
    [Fact]
    public void ThePricesPast65535AreWholeAndHagglingOnlyBringsAPriceDown()
    {
        var items = ItemCatalog.From(Set);
        var flags = FlagNetwork.Load(Set);
        var past = new List<(int Shop, string Item, int Worst, int Best)>();

        foreach (var record in Set.All<ShopRecord>(RecordTypes.Shop))
        {
            var prices = Enumerable.Range(0, 11).Select(merchant =>
            {
                var party = NewParty(items, flags);
                party.Members.First().Skills.Modify(new SkillId((int)Skill.Merchant), merchant);
                var shop = Shop.Open(record, Set.Get<EntityRecord>(record.Shopkeeper), party, items);
                return shop.Stock.Stacks.Select(s => (s.Item, Price: shop.BuyPrice(s.Instance))).ToList();
            }).ToList();
            for (var i = 0; i < prices[0].Count; i++)
            {
                for (var merchant = 1; merchant <= 10; merchant++)
                    Assert.True(prices[merchant][i].Price <= prices[merchant - 1][i].Price, $"{record.Id} {prices[0][i].Item.Name} at {merchant}");
                if (prices[0][i].Price > ushort.MaxValue)
                    past.Add((int.Parse(record.Id.Key), prices[0][i].Item.Name, prices[0][i].Price, prices[10][i].Price));
            }
        }

        Assert.Equal(
            [
                (56, "Bow of Accuracy", 78000, 48000), (60, "Sapphire Gem", 75000, 50000),
                (63, "Boots of Speed", 175000, 112500), (67, "Bow of Accuracy", 140000, 90000),
            ],
            past.OrderBy(p => p.Shop));
    }

    [Fact]
    public void EveryLootTableRollsRealItemsAndGoldInItsBounds()
    {
        var items = ItemCatalog.From(Set);
        var random = new Lcg();

        foreach (var loot in Set.All<LootRecord>(RecordTypes.Loot))
        {
            for (var i = 0; i < 20; i++)
            {
                var roll = Containers.Roll(loot, items.Rules, items.LootGoldMultiplier, random);
                Assert.InRange(roll.Gold, loot.GoldMin * 2, loot.GoldMax * 2);
                Assert.All(roll.Items, x => Assert.NotNull(items.TryGet(x.Item)));
            }
        }
    }

    [Fact]
    public void EveryContainerOpensOrHarvests()
    {
        var items = ItemCatalog.From(Set);
        var flags = FlagNetwork.Load(Set);
        var random = new Lcg();

        var containers = fixture.Data.Objects.Values.OfType<ContainerObject>().ToList();
        Assert.NotEmpty(containers);
        foreach (var record in containers)
        {
            var container = new Container(record, Set.Get<ContainerKindRecord>(record.Kind));
            if (container.Next(flags) == ContainerStep.Harvest)
                Assert.InRange(container.Harvest(1f, flags, items).Stacks.Single().Quantity, 1, 255);
            else
                container.Open(flags, items, Set.Get<LootRecord>, random);
        }
    }

    [Fact]
    public void AlaronIsOfferedTheRecipesHisSkillsReach()
    {
        var items = ItemCatalog.From(Set);
        var party = NewParty(items, FlagNetwork.Load(Set));
        var alaron = party.Members.Single();
        var recipes = Set.All<RecipeRecord>(RecordTypes.Recipe).OrderBy(r => int.Parse(r.Id.Key)).ToList();

        var offered = Crafting.Offered(party, alaron, recipes).ToList();
        Assert.Equal(recipes.Where(r => r.Skill == Crafting.Alchemist && r.Level <= alaron.Skills.Modified(Skill.Alchemist)), offered);
        // Hides make the Mechanic's recipes offered, to a member whose base Mechanic reaches them.
        party.Inventory.Add(RecordId.Hex(RecordTypes.Item, 0x0123));
        Assert.Equal(alaron.Skills.Base(Skill.Mechanic) >= 1, Crafting.Offered(party, alaron, recipes).Any(r => r.Skill == Crafting.Mechanic));
    }

    [Fact]
    public void AlaronStartsWieldingHisWeaponAndWearingHisArmor()
    {
        var items = ItemCatalog.From(Set);
        var entity = Set.Get<EntityRecord>(RecordId.Hex(RecordTypes.Entity, 0x023F));
        var alaron = NewParty(items, FlagNetwork.Load(Set)).Members.Single();

        Assert.Equal(entity.CharacterSheet.Armor, alaron.Equipment.Armor?.Id);
        Assert.Equal(entity.CharacterSheet.Weapons.Slots.OfType<RecordId>().First(), alaron.Equipment.Weapon?.Id);
    }
}
