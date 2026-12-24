using System.Runtime.CompilerServices;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// Which models hang from a hand (<see cref="ItemRecord.Hangs"/>). It's asked of the model, as a body holds one of those and not an item (1.0's attachment records have a Borg5), and so two items with one model both hang if either does.
/// </summary>
public static class HangingItems
{
    private static readonly ConditionalWeakTable<PluginSet, HashSet<RecordId>> Sets = [];

    public static bool Hangs(PluginSet plugins, RecordId model) => Sets.GetValue(plugins, static p => [.. p.All<ItemRecord>(RecordTypes.Item).Where(i => i.Hangs).Select(i => i.Model).OfType<RecordId>()]).Contains(model);
}
