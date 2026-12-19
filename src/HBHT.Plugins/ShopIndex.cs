using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// Each shopkeeper's shop (docs/systems/items.md#shops). A script opens the shop of whoever is speaking, so a keeper runs one: where two
/// shops claim a keeper, the one claimed by the earlier plugin is theirs, and the later claim is a validation problem (<see cref="Clashes"/>).
/// A mod changes what a keeper sells by patching their shop.
/// </summary>
public sealed class ShopIndex
{
    private static readonly ConditionalWeakTable<PluginSet, ShopIndex> Cache = [];

    private readonly Dictionary<RecordId, RecordId> _shops = [];
    private readonly List<(RecordId Shop, RecordId Keeper)> _clashes = [];

    private ShopIndex(PluginSet plugins)
    {
        var claims = new List<(RecordId Shop, RecordId Keeper)>();
        foreach (var id in plugins.IdsOf(RecordTypes.Shop))
        {
            if (plugins.GetJson(id)?["shopkeeper"] is JsonValue value && value.TryGetValue(out string? text) && RecordId.TryParse(text, out var keeper))
                claims.Add((id, keeper));
        }
        // By whoever last said whose the shop is: a patch that gives a base shop to another keeper claims them as it loads.
        foreach (var (shop, keeper) in plugins.InOrder(claims, c => c.Shop)
            .OrderBy(c => plugins.Setters(c.Shop, "shopkeeper") is [.., var last] ? plugins.LoadIndex(last) : int.MaxValue))
        {
            if (!_shops.TryAdd(keeper, shop))
                _clashes.Add((shop, keeper));
        }
    }

    /// <summary>The index of a plugin set's shops, made once. A set doesn't change after it loads.</summary>
    public static ShopIndex For(PluginSet plugins)
    {
        SetReads.Now?.Types.Add(RecordTypes.Shop);
        return plugins.Below is { } below && !plugins.Touched.Any(id => id.Type == RecordTypes.Shop) ? For(below) : Cache.GetValue(plugins, p => new ShopIndex(p));
    }

    /// <summary>The shop a keeper runs, or null for none.</summary>
    public RecordId? Of(RecordId keeper) => _shops.TryGetValue(keeper, out var shop) ? shop : null;

    /// <summary>The shops whose keeper already runs an earlier one, with the keeper and the one they run.</summary>
    public IEnumerable<(RecordId Shop, RecordId Keeper, RecordId Runs)> Clashes => _clashes.Select(c => (c.Shop, c.Keeper, _shops[c.Keeper]));
}

/// <summary>Finding a keeper's shop (<see cref="ShopIndex"/>).</summary>
public static class ShopLookup
{
    /// <summary>The shop a keeper runs, read, or null for none.</summary>
    public static ShopRecord? ShopOf(this PluginSet plugins, RecordId keeper) =>
        ShopIndex.For(plugins).Of(keeper) is { } id ? plugins.TryGet<ShopRecord>(id) : null;
}
