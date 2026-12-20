using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Items;

/// <summary>What a shop asks and pays a party, as <see cref="Shop"/> works it out, for the editor's page of one. It opens the shop, so whoever barters pays for it: give it a copy of the party.</summary>
public sealed class ShopPrices
{
    private readonly Shop _shop;
    private readonly int _least;

    public ShopPrices(ShopRecord record, EntityRecord keeper, Party party, ItemCatalog items)
    {
        var stamina = party.Members.Select(m => m.Stats.Modified(Stat.Stamina)).ToList();
        // An item that isn't there has no price, and takes nothing from the others.
        (_shop, _least) = (Shop.Open(record with { Stock = [.. record.Stock.Where(s => items.TryGet(s.Item) is not null)] }, keeper, party, items), items.Rules.LeastSale);
        Barterer = party.Members.Where((m, i) => stamina[i] != m.Stats.Modified(Stat.Stamina)).FirstOrDefault();
        Keeper = Shop.KeepersLevel(keeper, Skill.Merchant);
        (Buying, Selling) = (1 + _shop.Barter, (1 - _shop.Barter) * items.Rules.SellShare);
    }

    /// <summary>Who barters for the party, or null where no one does, so that it counts as having no Merchant at all.</summary>
    public Character? Barterer { get; }

    /// <summary>The keeper's Merchant.</summary>
    public int Keeper { get; }

    /// <summary>What the party pays, and is paid, for each gold of a price.</summary>
    public float Buying { get; }

    public float Selling { get; }

    /// <summary>What the shop asks for an item it sells, and pays for one of the party's, or null for one it won't take.</summary>
    public (int Asks, int? Pays)? Of(RecordId item)
    {
        if (_shop.Stock.Stacks.FirstOrDefault(s => s.Item.Id == item) is not { } stack)
            return null;
        var pays = _shop.SellPrice(new ItemInstance(stack.Item));
        return (_shop.BuyPrice(stack.Instance), pays < _least ? null : pays);
    }

    /// <summary>Whom the prices are for and what they come of, in a sentence or two.</summary>
    public string Words(string party) => string.Create(CultureInfo.InvariantCulture,
        $"For {party}, {(Barterer is { } who ? $"where {who.Name} barters with Merchant {who.Skills.Modified(Skill.Merchant)}" : "where no one can barter")}, against the keeper's Merchant of {Keeper}, it asks a price × {Buying:0.##}, and pays it × {Selling:0.##}.");
}
