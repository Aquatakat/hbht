using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Items;

/// <summary>What buying, selling, taking or dropping did.</summary>
public enum TradeResult
{
    Done,
    /// <summary>The party's gold is less than the price.</summary>
    CantAfford,
    /// <summary>The party's stack of it is full.</summary>
    StackFull,
    /// <summary>The inventory has no general slot for a new stack.</summary>
    InventoryFull,
    /// <summary>The shopkeeper won't buy it: it would sell for less than <see cref="InventoryRecord.LeastSale"/>.</summary>
    Refused,
    /// <summary>There's none of it to sell, take or drop.</summary>
    NoneLeft,
}

/// <summary>
/// A shop's barter window (<c>InitShop</c>, <c>WidgetBarter</c>, <c>WidgetInvShop</c>). It sells its stock
/// without end, at prices the Merchant skill moves both ways, and buys what the party carries.
/// </summary>
/// <remarks>
/// Opening it sets the barter factor once (<c>Party::Barter</c>): the shopkeeper's level less the party's, times
/// <see cref="InventoryRecord.MerchantStep"/>, in the skill with a <see cref="SkillChecks.Barter"/> check, 1.0's Merchant. The party's is
/// its barterer's (1.0's the living member with the highest modified Merchant above 0, the later on a tie), who pays the check's Stamina
/// (15 less their level); with no one, or if they can't pay it, it counts as 0. Buying costs the stock's price × (1 + factor)
/// and selling pays the item's price × (1 − factor) × <see cref="InventoryRecord.SellShare"/>, each in
/// single precision and cut to whole gold (<c>WidgetInvShop::GetGoldPrice</c>, <c>0x800357A0</c>). 1.0 keeps the stock's price
/// and both of these to 16 bits, so a price past 65,535 lost 65,536; the port keeps them whole, the user's choice.
/// </remarks>
public sealed class Shop
{
    private readonly Party _party;
    private readonly ItemCatalog _items;

    private Shop(ShopRecord record, ItemPile stock, float barter, Party party, ItemCatalog items)
    {
        Record = record;
        Stock = stock;
        Barter = barter;
        _party = party;
        _items = items;
    }

    public ShopRecord Record { get; }

    /// <summary>The party it was opened for.</summary>
    public Party Party => _party;

    /// <summary>What it sells, each stack's instance at the shop's price.</summary>
    public ItemPile Stock { get; }

    /// <summary>The barter factor (<c>gBarterFloat</c>): above 0 the shopkeeper has the better of it.</summary>
    public float Barter { get; }

    /// <summary>
    /// Opens a shop (<c>InitShop</c>): stocks it, and sets the barter factor, which may cost a member
    /// Stamina.
    /// </summary>
    /// <param name="shopkeeper">Whose shop: their record's level in the skill bartered by counts, as the ROM has it.</param>
    public static Shop Open(ShopRecord record, EntityRecord shopkeeper, Party party, ItemCatalog items)
    {
        var stock = new ItemPile(items);
        foreach (var slot in record.Stock)
        {
            if (!stock.Add(slot.Item))
                continue;
            // A slot listing an item already stocked multiplies that stack's price again.
            if (slot.PriceMultiplier != 1 && stock.Find(PartyInventory.Replace(items, items[slot.Item]).Id) is { } stack)
            {
                float price = stack.Instance.Price;
                stack.Instance.Price = WholeGold(price * slot.PriceMultiplier);
            }
        }
        return new Shop(record, stock, BarterFactor(party, shopkeeper, items.Rules.MerchantStep), party, items);
    }

    /// <summary>The barter factor, taking its Stamina from the member who barters (<c>Party::Barter</c>). With no skill to barter by, 0.</summary>
    public static float BarterFactor(Party party, EntityRecord shopkeeper, float step)
    {
        if (party.Checks?.For(CheckUse.Barter) is not var (skill, check))
            return 0;
        var keeper = KeepersLevel(shopkeeper, skill);
        if (SkillCheckRules.Maker(party, skill, check) is { } barterer)
        {
            var level = barterer.Skills.Modified(skill);
            var cost = check.Stamina?.Cost(level) ?? 0;
            if (cost <= barterer.Stats.Modified(Stat.Stamina))
            {
                barterer.DrainStamina(cost);
                return (keeper - level) * step;
            }
        }
        return keeper * step;
    }

    /// <summary>
    /// A shopkeeper's level in the skill bartered by, 0 for one without it or with no sheet. 1.0 takes the byte that says they haven't
    /// it, 255, for their level; every one of its shopkeepers has Merchant.
    /// </summary>
    public static int KeepersLevel(EntityRecord shopkeeper, SkillId skill) => shopkeeper.Sheet?.SkillLevel(skill.Record) ?? 0;

    /// <summary>What the party pays for one of a stack of the stock.</summary>
    public int BuyPrice(ItemInstance item)
    {
        float price = item.Price;
        var cost = Barter * price;
        cost += price;
        return WholeGold(cost);
    }

    /// <summary>What the shopkeeper pays for one of the party's.</summary>
    public int SellPrice(ItemInstance item)
    {
        float price = item.Price;
        var share = 1f - Barter;
        var paid = price * share;
        paid *= _items.Rules.SellShare;
        return WholeGold(paid);
    }

    /// <summary>Whether the shopkeeper buys an item at all: not one that would sell for less than <see cref="InventoryRecord.LeastSale"/>.</summary>
    public bool Buys(ItemInstance item) => SellPrice(item) >= _items.Rules.LeastSale;

    /// <summary>A price in whole gold, and never below 0: a shopkeeper far past the party's barterer would pay less than nothing.</summary>
    private static int WholeGold(float price) => (int)Math.Max(price, 0f);

    /// <summary>Buys one of an item from the stock (<c>WidgetBarter::AFunc</c>).</summary>
    public TradeResult Buy(RecordId item)
    {
        if (Stock.Find(item) is not { } stack)
            return TradeResult.NoneLeft;
        var price = BuyPrice(stack.Instance);
        if (_party.Gold < price)
            return TradeResult.CantAfford;
        if (_party.Inventory.Count(item) >= _items.Rules.StackLimit)
            return TradeResult.StackFull;
        if (!_party.Inventory.Add(item))
            return TradeResult.InventoryFull;
        _party.Gold -= (uint)price;
        return TradeResult.Done;
    }

    /// <summary>
    /// Sells some of what the party carries (<c>DollBarterConfirm</c>), at most what it holds (the menu
    /// offers <see cref="Quantities"/>): equipped items must be taken off first. The stock doesn't take them.
    /// </summary>
    public TradeResult Sell(RecordId item, int quantity)
    {
        if (_party.Inventory.Find(item) is not { } stack)
            return TradeResult.NoneLeft;
        if (quantity <= 0 || !Buys(stack.Instance))
            return TradeResult.Refused;
        var price = SellPrice(stack.Instance);
        quantity = Math.Min(quantity, stack.Quantity);
        _party.Inventory.Take(item, quantity);
        _party.Gold += (uint)(price * quantity);
        return TradeResult.Done;
    }

    /// <summary>
    /// What the party can see of a price (<c>Party::ApraisePrice</c>), 0 to 6, from "This is highway
    /// robbery!" to the best of the Common table's lines from 384 (counting from 0). The total of whoever makes the
    /// <see cref="SkillChecks.Appraise"/> check (1.0's the best of Intelligence + Merchant × 6, dead or not) goes through the inventory's
    /// <see cref="Appraisal"/>, a curve, into how well they judge the item's worth.
    /// </summary>
    public int Appraise(ItemInstance item)
    {
        var rules = _items.Rules.Appraisal;
        var total = _party.Checks?.For(CheckUse.Appraise) is var (skill, check) && SkillCheckRules.Maker(_party, skill, check) is { } appraiser
            ? SkillCheckRules.Total(appraiser, skill, check) : 0;
        // Single precision, in 1.0's order. 1.0 also holds it to 125 once it's divided by 100, which nothing reaches.
        float judge = total * total * rules.Squared;
        judge += total * rules.PerPoint;
        judge += rules.Plus;
        judge /= 100f;
        judge = Math.Max(judge, 0f);
        float worth = item.Item.Price;
        worth *= judge;
        worth *= rules.Times;
        worth /= BuyPrice(item);
        var index = Rounding.HalfAwayToByte((double)worth);
        return Math.Min((int)index, MostAppraised);
    }

    /// <summary>The last of the lines an appraisal picks.</summary>
    private const int MostAppraised = 6;

    /// <summary>The quantities the sell or drop menu offers for a stack: 1, 5, 10 and 20 below what's held, then all (<c>DollBarterConfirm</c>).</summary>
    public static IReadOnlyList<int> Quantities(int held) =>
        held == 1 ? [1] : [.. new[] { 1, 5, 10, 20 }.Where(q => q < held), held];
}

/// <summary>
/// The loot window (<c>WidgetBarter</c> for loot): a container's or beaten party's items, which the party
/// takes a stack at a time. Its gold is the party's as it opens (<c>build_loot_menu</c>).
/// </summary>
public sealed class LootWindow
{
    private readonly Party _party;
    private readonly ItemCatalog _items;

    private LootWindow(ItemPile loot, int gold, Party party, ItemCatalog items)
    {
        Loot = loot;
        Gold = gold;
        _party = party;
        _items = items;
    }

    public ItemPile Loot { get; }

    /// <summary>The gold it had, already given.</summary>
    public int Gold { get; }

    /// <summary>Opens the window, giving the party the gold.</summary>
    public static LootWindow Open(ItemPile loot, int gold, Party party, ItemCatalog items)
    {
        party.Gold += (uint)gold;
        return Showing(loot, gold, party, items);
    }

    /// <summary>Opens the window on gold the party already has, as a container gives it before the window opens.</summary>
    public static LootWindow Showing(ItemPile loot, int gold, Party party, ItemCatalog items) =>
        new(loot, gold, party, items);

    /// <summary>Takes a whole stack, or as many as the party's stack has room for (<c>WidgetBarter::AFunc</c>).</summary>
    public TradeResult Take(RecordId item)
    {
        if (Loot.Find(item) is not { } stack)
            return TradeResult.NoneLeft;
        var held = _party.Inventory.Count(item);
        if (held >= _items.Rules.StackLimit)
            return TradeResult.StackFull;
        var quantity = Math.Min(stack.Quantity, _items.Rules.StackLimit - held);
        if (!_party.Inventory.Add(item, quantity, stack.Instance))
            return TradeResult.InventoryFull;
        Loot.Take(item, quantity);
        return TradeResult.Done;
    }

    /// <summary>
    /// Drops some of what the party carries, which is lost: the loot doesn't take it. An item worth less than
    /// <see cref="InventoryRecord.LeastSale"/> can't be dropped.
    /// </summary>
    public TradeResult Drop(RecordId item, int quantity)
    {
        if (_party.Inventory.Find(item) is not { } stack)
            return TradeResult.NoneLeft;
        if (quantity <= 0 || !Droppable(stack.Instance))
            return TradeResult.Refused;
        _party.Inventory.Take(item, quantity);
        return TradeResult.Done;
    }

    /// <summary>
    /// Whether an item can be dropped: it must be worth the least a shop pays (<see cref="InventoryRecord.LeastSale"/>), worked as the
    /// shop's selling price with no barter (<c>WidgetInvShop::GetGoldPrice</c>).
    /// </summary>
    public bool Droppable(ItemInstance item) => (int)(item.Price * _items.Rules.SellShare) >= _items.Rules.LeastSale;

    /// <summary>Whether the window can close with items left: not while it holds one that must be taken.</summary>
    public bool CanLeave => Loot.CanLeave;

    /// <summary>Whether the party has left what was in it, which is lost.</summary>
    public bool Left { get; private set; }

    /// <summary>The party leaves what's left, and the window closes. False, and it stays, while there's one that must be taken.</summary>
    public bool Leave() => Left = CanLeave;
}
