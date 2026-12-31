using System.Numerics;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Trek's HUD: the minimap's rules, checked against 1.0's code.</summary>
public class TrekHudTests
{
    /// <summary>Two groups: A01 has two pieces by height, B01 one, and C01 is the other group's.</summary>
    private static readonly MinimapPlan Plan = new(
        [
            new MinimapSection(1, 1, 1, RecordId.Hex(RecordTypes.Image, 1), 10, 10),
            new MinimapSection(1, 1, 1, RecordId.Hex(RecordTypes.Image, 2), 10, 30),
            new MinimapSection(2, 1, 1, RecordId.Hex(RecordTypes.Image, 3), 40, 10, Seen: true),
            new MinimapSection(3, 1, 2, RecordId.Hex(RecordTypes.Image, 4), 0, 0),
        ],
        [new MinimapRule(1, 1, 1, Bounds: [new MinimapBound(MinimapAxis.Y, Above: 4)])]);

    /// <summary>A map set that has the plan as its minimap (docs/formats/maps.md#chunks-in-the-base-plugin).</summary>
    private static readonly MapSetRecord PlanSet = new(RecordId.Decimal(RecordTypes.MapSet, 99), "Plan", 100, Minimap: Plan);

    [Fact]
    public void TheRulesChooseAPieceOrTheChunksFirst()
    {
        var flags = ItemData.Flags();
        Assert.Equal(1, Minimap.Select(Plan, 1, 1, new Vector3(0, 5, 0), flags));
        Assert.Equal(0, Minimap.Select(Plan, 1, 1, new Vector3(0, 4, 0), flags));
        Assert.Equal(2, Minimap.Select(Plan, 2, 1, default, flags));
        Assert.Null(Minimap.Select(Plan, 9, 9, default, flags));
    }

    [Fact]
    public void APieceIsSeenAsThePlayerComesIntoItWithNothingDrawingIt()
    {
        var seen = new MinimapSeen(PluginSet.Load([]));
        var rules = new Minimap(seen);
        rules.Enter(PlanSet);
        rules.Choose(1, 1, default, ItemData.Flags());
        Assert.True(rules.Showing && seen.IsSeen(PlanSet, 0));
        Assert.False(seen.IsSeen(PlanSet, 3));
        // No piece for the chunk: no minimap, the compass's place.
        rules.Choose(9, 9, default, ItemData.Flags());
        Assert.False(rules.Showing);
    }
}
