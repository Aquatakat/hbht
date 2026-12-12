using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What containers, shops and what an item holds ask of their fields (docs/systems/items.md): a container of a kind there is, a source
/// that gives an item and doesn't stay, a battery in place of a bonus to Stamina, an item that only goes if its charges are spent, a
/// barterer and an appraiser who is a member of the party, and numbers the windows can work with.
/// </summary>
internal static class TradeRules
{
    /// <summary>The Stamina stat, which an item holds in its battery rather than raises.</summary>
    private static readonly RecordId Stamina = RecordId.Decimal(RecordTypes.Stat, 5);

    /// <summary>The most a battery holds, or a spell's charges: the core keeps the one as a signed byte and the other as a byte.</summary>
    private const int MostBattery = sbyte.MaxValue, MostCharges = byte.MaxValue;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        ChunkRecord chunk => chunk.Objects.OfType<ContainerObject>()
            .SelectMany(c => Named($"objects[{c.Index}].kind", c.Kind, RecordTypes.ContainerKind, "a container kind", set)),
        ContainerKindRecord kind => Kind(kind, set),
        ItemRecord { Bonuses: { } bonuses } => Bonuses(bonuses),
        InventoryRecord inventory => Inventory(inventory),
        ExplosionRecord explosion => Trap(explosion.Trap),
        SkillRecord { Checks: { } checks } => [.. Made("barter", checks.Barter), .. Made("appraise", checks.Appraise)],
        _ => [],
    };

    private static IEnumerable<(string, string)> Kind(ContainerKindRecord kind, PluginSet set)
    {
        if (kind.Harvest is not { } harvest)
            yield break;
        foreach (var problem in Named("harvest", harvest, RecordTypes.Item, "an item", set))
            yield return problem;
        if (kind.Stays)
            yield return ("stays", "A source is gone once it's harvested, so it can't stay.");
    }

    private static IEnumerable<(string, string)> Bonuses(ItemBonuses bonuses)
    {
        if (bonuses.Stats?.ContainsKey(Stamina) == true)
            yield return ("bonuses.stats", "An item doesn't raise Stamina: what it holds for spells is its battery.");
        if (bonuses.Battery is < 1 or > MostBattery)
            yield return ("bonuses.battery", $"A battery holds 1 to {MostBattery} Stamina; leave it out for none.");
        if (bonuses.Spell is not { } spell)
            yield break;
        if (spell.Charges is < 1 or > MostCharges)
            yield return ("bonuses.spell.charges", $"A spell with no charges is never cast: it has 1 to {MostCharges}.");
        if (spell is { GoneWhenSpent: true, SpendsCharges: false })
            yield return ("bonuses.spell.goneWhenSpent", "An item goes with its last charge only if casting spends them (spendsCharges).");
    }

    private static IEnumerable<(string, string)> Inventory(InventoryRecord inventory)
    {
        if (inventory.LeastSale < 0)
            yield return ("leastSale", "The least an item sells for isn't below 0 gold.");
        if (inventory.Appraisal is null)
            yield return ("appraisal", "A shop's prices are judged by the appraisal.");
    }

    private static IEnumerable<(string, string)> Trap(SprungTrap? trap)
    {
        if (trap is not { Die: >= 1 })
            yield return ("trap.die", "A trap hurts by its level × a die, which has a side at least.");
        if (trap is not null && trap.ModerateFrom > trap.VeryFrom)
            yield return ("trap.veryFrom", "A trap is very dangerous from a level no lower than it's moderately so.");
    }

    // The engine asks who makes it, so it needs a member.
    private static IEnumerable<(string, string)> Made(string use, SkillCheck? check)
    {
        if (check is { Who: SkillCheckWho.Party or SkillCheckWho.Chosen })
            yield return ($"checks.{use}.who", $"A member makes it, the MostSkilled, the Able or the Best: {check.Who} names no one.");
    }

    private static IEnumerable<(string, string)> Named(string at, RecordId named, string type, string what, PluginSet set)
    {
        if (named.Type != type)
            yield return (at, $"{named} isn't {what}.");
        else if (!set.Contains(named))
            yield return (at, $"There's no {named} in any plugin.");
    }
}
