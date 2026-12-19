using System.Text.Json;
using HBHT.Plugins;

namespace HBHT.Editor.Tests;

/// <summary>Which tab a record opens in, and what moving, splitting, tearing off and closing tabs makes of the layout (docs/systems/editor.md#the-workspace).</summary>
public sealed class WorkspaceLayoutTests
{
    private readonly WorkspaceLayout _layout = new();

    /// <summary>
    /// The layout in a line: windows apart by <c>/</c>, a split's children in brackets, <c>[a | b]</c> side by side and <c>[a - b]</c> one above another, a group's
    /// tabs by their flags' numbers, the one in front starred, and the reusable one with a question mark.
    /// </summary>
    private string Shape => string.Join(" / ", _layout.Windows.Select(w => Of(w.Root)));

    private static string Of(LayoutNode node) => node switch
    {
        LayoutSplit split => $"[{string.Join(split.IsStacked ? " - " : " | ", split.Children.Select(Of))}]",
        TabGroup group => group.Tabs.Count == 0 ? "none" : string.Join(' ', group.Tabs.Select(t => $"{t.Record.Key}{(t.IsKept ? "" : "?")}{(group.Front == t ? "*" : "")}")),
        _ => "?",
    };

    private LayoutTab Kept(int flag, LayoutTab? from = null) => _layout.Open(Flag(flag), OpenIn.Kept, from);

    /// <summary>Two tabs in the main window's one group.</summary>
    private (LayoutTab One, LayoutTab Two) Two() => (Kept(1), Kept(2));

    // ---- Opening ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void BrowsingGoesOnInOneTabUntilItsKept()
    {
        Assert.Null(_layout.ActiveTab);
        var tab = _layout.Open(Flag(1));
        Assert.Same(tab, _layout.Open(Flag(2)));
        Assert.Equal("2?*", Shape);
        _layout.Keep(tab);
        _layout.Open(Flag(3));
        _layout.Open(Flag(4));
        Assert.Equal("2 4?*", Shape);
        // One open already comes to the front, and the next goes on where browsing was.
        Assert.Same(tab, _layout.Open(Flag(2)));
        Assert.Equal("2* 4?", Shape);
        _layout.Open(Flag(5));
        Assert.Equal("2 5?*", Shape);
        Assert.Equal(Flag(5), _layout.ActiveTab!.Record);
    }

    [Fact]
    public void ANewTabGoesAfterTheOneInFront()
    {
        var (one, _) = Two();
        _layout.Front(one);
        _layout.Open(Flag(3));
        Assert.Equal("1 3?* 2", Shape);
    }

    [Fact]
    public void BesideIsTheNextGroupOrANewOne()
    {
        var one = Kept(1);
        var two = _layout.Open(Flag(2), OpenIn.Beside, one);
        Assert.Equal("[1* | 2*]", Shape);
        // The next goes there too, whichever side it's opened from.
        _layout.Open(Flag(3), OpenIn.Beside, one);
        Assert.Equal("[1* | 2 3*]", Shape);
        _layout.Open(Flag(4), OpenIn.Beside, two);
        Assert.Equal("[1 4* | 2 3*]", Shape);
        // One that's open behind what it's opened from moves beside it; one in sight stays.
        _layout.Open(Flag(1), OpenIn.Beside, _layout.Find(Flag(4)));
        Assert.Equal("[4* | 2 3 1*]", Shape);
        _layout.Open(Flag(4), OpenIn.Beside, one);
        Assert.Equal("[4* | 2 3 1*]", Shape);
        // With nothing open there's nothing to be beside.
        _layout.Clear();
        _layout.Open(Flag(1), OpenIn.Beside);
        Assert.Equal("1*", Shape);
    }

    [Fact]
    public void ALinkOpensInTheWindowItsIn()
    {
        var (one, two) = Two();
        _layout.Open(Flag(9));
        _layout.TearOff(two);
        Assert.Equal("1 9?* / 2*", Shape);
        _layout.Open(Flag(3), from: two);
        Assert.Equal("1 9?* / 2 3?*", Shape);
        Assert.False(_layout.ActiveWindow.IsMain);
        // From the list it's the main window's, whichever was used last.
        _layout.Open(Flag(4));
        Assert.Equal("1 4?* / 2 3?*", Shape);
        Assert.True(_layout.ActiveWindow.IsMain);
        // One open in the other window comes to the front there.
        _layout.Open(Flag(2), from: one);
        Assert.Equal("1 4?* / 2* 3?", Shape);
        Assert.False(_layout.ActiveWindow.IsMain);
    }

    [Fact]
    public void AChunkAndItsObjectsShareATab()
    {
        var set = RecordId.Parse("aidyn:mapset/0");
        var map = _layout.Open(set, OpenIn.Kept);
        // Picked on the map set's map, an object shows in its tab, which is still the map set's.
        _layout.Pick(map, MapObject(0, "I08", 3));
        Assert.Same(map, _layout.Open(set));
        Assert.Equal(set, map.Record);

        var chunk = _layout.Open(Chunk(0, "I08"), OpenIn.Kept);
        Assert.Same(chunk, _layout.Open(MapObject(0, "I08", 3)));
        Assert.Equal(MapObject(0, "I08", 3), chunk.Record);
        Assert.Same(chunk, _layout.Open(Chunk(0, "I08")));
        // Another chunk's is another's.
        Assert.NotSame(chunk, _layout.Open(MapObject(0, "I09", 3)));
        // The tab that shows a record comes before one that was opened for it.
        _layout.Pick(map, MapObject(0, "K08", 1));
        var other = _layout.Open(MapObject(0, "K08", 1), OpenIn.Kept);
        Assert.Same(map, other);
        Assert.Null(_layout.Find(Flag(1)));
    }

    // ---- Moving ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void ATabMovesAlongItsGroupAndToOthers()
    {
        var (one, two) = Two();
        var three = Kept(3);
        _layout.Move(one, one.Group, 3);
        Assert.Equal("2 3 1*", Shape);
        _layout.Move(one, one.Group, 1);
        Assert.Equal("2 1* 3", Shape);
        _layout.Move(one, one.Group, 1);
        Assert.Equal("2 1* 3", Shape);
        _layout.Move(one, one.Group, 2);
        Assert.Equal("2 1* 3", Shape);

        Assert.True(_layout.Split(three, three.Group, Side.Right));
        Assert.Equal("[2 1* | 3*]", Shape);
        _layout.Move(two, three.Group, 0);
        Assert.Equal("[1* | 2* 3]", Shape);
        Assert.Same(two, _layout.ActiveTab);
        // The last one out takes the group with it.
        _layout.Move(one, two.Group);
        Assert.Equal("2 3 1*", Shape);

        // Dragging the reusable one keeps it.
        var reusable = _layout.Open(Flag(4));
        _layout.Move(reusable, reusable.Group, 0);
        Assert.Equal("4* 2 3 1", Shape);
    }

    [Fact]
    public void AGroupSplitsAnyWay()
    {
        var (one, two) = Two();
        // One alone has nothing to split from.
        var alone = new WorkspaceLayout();
        var only = alone.Open(Flag(1));
        Assert.False(alone.Split(only, only.Group, Side.Left));
        Assert.False(only.IsKept);

        _layout.Split(two, one.Group, Side.Left);
        Assert.Equal("[2* | 1*]", Shape);
        var three = Kept(3, one);
        _layout.Split(three, two.Group, Side.Bottom);
        Assert.Equal("[[2* - 3*] | 1*]", Shape);
        // The same way again goes in the same split, with half the room of the one it's beside.
        var four = Kept(4, one);
        _layout.Split(four, one.Group, Side.Right);
        Assert.Equal("[[2* - 3*] | 1* | 4*]", Shape);
        var split = Assert.IsType<LayoutSplit>(_layout.Main.Root);
        Assert.Equal([0.5, 0.25, 0.25], split.Shares);
        _layout.SetShares(split, [1, 2, 1]);
        // As it closes its neighbour takes its room.
        _layout.Close(one);
        Assert.Equal("[[2* - 3*] | 4*]", Shape);
        Assert.Equal([3.0, 1.0], split.Shares);
        _layout.Close(four);
        Assert.Equal("[2* - 3*]", Shape);
        _layout.Split(two, three.Group, Side.Bottom);
        Assert.Equal("[3* - 2*]", Shape);
    }

    [Fact]
    public void ASplitLeftInOneItsWayGoesIntoIt()
    {
        var (one, two) = Two();
        var (three, four) = (Kept(3), Kept(4));
        _layout.Split(two, one.Group, Side.Right);
        _layout.Split(three, two.Group, Side.Bottom);
        _layout.Split(four, three.Group, Side.Right);
        Assert.Equal("[1* | [2* - [3* | 4*]]]", Shape);
        _layout.Close(two);
        Assert.Equal("[1* | 3* | 4*]", Shape);
        Assert.Equal([0.5, 0.25, 0.25], Assert.IsType<LayoutSplit>(_layout.Main.Root).Shares);
    }

    [Fact]
    public void ATabTearsOffIntoAWindowThatGoesWithItsLast()
    {
        var (one, two) = Two();
        var window = _layout.TearOff(two);
        Assert.Equal("1* / 2*", Shape);
        Assert.Same(window, _layout.ActiveWindow);
        // Alone in its window it's there already.
        Assert.Same(window, _layout.TearOff(two));
        _layout.Move(one, two.Group, 0);
        Assert.Equal("none / 1* 2", Shape);
        // The main one stays, with nothing in it.
        _layout.Split(one, two.Group, Side.Top);
        Assert.Equal("none / [1* - 2*]", Shape);
        _layout.Close(window.Tabs);
        Assert.Equal("none", Shape);
        Assert.Same(_layout.Main, _layout.ActiveWindow);
    }

    // ---- Closing and going round -----------------------------------------------------------------------------------------

    [Fact]
    public void ClosingShowsTheOneSeenBefore()
    {
        var (one, _) = Two();
        var three = Kept(3);
        _layout.Front(one);
        _layout.Front(three);
        _layout.Close(three);
        Assert.Equal("1* 2", Shape);
        // Closing one behind leaves what's in front.
        _layout.Close(_layout.Find(Flag(2))!);
        Assert.Equal("1*", Shape);
        _layout.Close(one);
        Assert.Equal("none", Shape);
        Assert.Null(_layout.ActiveTab);
        _layout.Next(1);
        _layout.NextGroup(1);
    }

    [Fact]
    public void NextGoesRoundTheGroupAndTheGroups()
    {
        Two();
        Kept(3);
        _layout.Next(1);
        Assert.Equal("1* 2 3", Shape);
        _layout.Next(-1);
        Assert.Equal("1 2 3*", Shape);
        _layout.Open(Flag(4), OpenIn.Beside);
        _layout.NextGroup(1);
        Assert.Equal(Flag(3), _layout.ActiveTab!.Record);
        _layout.NextGroup(-1);
        Assert.Equal(Flag(4), _layout.ActiveTab!.Record);
    }

    // ---- Keeping it ------------------------------------------------------------------------------------------------------

    private static SavedWorkspace Written(SavedWorkspace saved) => JsonSerializer.Deserialize<SavedWorkspace>(JsonSerializer.Serialize(saved))!;

    [Fact]
    public void ALayoutComesBackAsItWas()
    {
        Assert.Null(_layout.Save(_ => null));
        var (one, two) = Two();
        _layout.Split(two, one.Group, Side.Bottom);
        _layout.SetShares((LayoutSplit)_layout.Main.Root, [3, 1]);
        _layout.TearOff(Kept(3, one));
        _layout.Open(Flag(4), from: one);
        Assert.Equal("[1 4?* - 2*] / 3*", Shape);
        var saved = Written(_layout.Save(_ => [10, 20, 300, 400])!);

        var again = new WorkspaceLayout();
        again.Open(Flag(9));
        var places = new List<int[]?>();
        again.Restore(saved, _ => true, (_, at) => places.Add(at));
        Assert.Equal("[1 4?* - 2*] / 3*", string.Join(" / ", again.Windows.Select(w => Of(w.Root))));
        Assert.Equal([3.0, 1.0], ((LayoutSplit)again.Main.Root).Shares);
        Assert.Equal([null, [10, 20, 300, 400]], places);
        Assert.Equal(Flag(4), again.ActiveTab!.Record);
        Holds(again);

        // Records that have gone are left out, with the places that had only them.
        again.Restore(saved, id => id != Flag(2) && id != Flag(3) && id != Flag(4), (_, _) => { });
        Assert.Equal("1*", string.Join(" / ", again.Windows.Select(w => Of(w.Root))));
        Holds(again);
        again.Restore(new SavedWorkspace([null, new SavedWindow(null), new SavedWindow(new SavedPlace()), new SavedWindow(new SavedPlace { Tabs = [null, new SavedTab("nonsense", true)] })]),
            _ => true, (_, _) => { });
        Assert.Empty(again.Tabs);
        Holds(again);
    }

    // ---- At random -------------------------------------------------------------------------------------------------------

    [Fact]
    public void WhateverIsDoneTheLayoutHoldsTogether()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var (random, layout) = (new Random(seed), new WorkspaceLayout());
            for (var step = 0; step < 120; step++)
            {
                var tabs = layout.Tabs.ToList();
                var tab = tabs.Count == 0 ? null : tabs[random.Next(tabs.Count)];
                var group = layout.Windows.SelectMany(w => w.Root.Groups).OrderBy(_ => random.Next()).First();
                var count = tabs.Count;
                switch (random.Next(tab is null ? 1 : 12))
                {
                    case 0 or 1 or 2:
                        var opened = layout.Open(Flag(random.Next(12)), (OpenIn)random.Next(3), random.Next(2) == 0 ? null : tab);
                        Assert.Same(opened, layout.ActiveTab);
                        break;
                    case 3:
                        layout.Move(tab!, group, random.Next(-1, 6));
                        Assert.Equal(count, layout.Tabs.Count());
                        break;
                    case 4 or 5:
                        layout.Split(tab!, group, (Side)random.Next(4));
                        Assert.Equal(count, layout.Tabs.Count());
                        break;
                    case 6:
                        Assert.Contains(layout.TearOff(tab!), layout.Windows);
                        Assert.Equal(count, layout.Tabs.Count());
                        break;
                    case 7 or 8:
                        layout.Close(tab!);
                        Assert.Equal(count - 1, layout.Tabs.Count());
                        break;
                    case 9:
                        layout.Next(random.Next(-2, 3));
                        layout.NextGroup(random.Next(-2, 3));
                        break;
                    case 10:
                        layout.Keep(tab!);
                        break;
                    default:
                        var other = new WorkspaceLayout();
                        other.Restore(Written(layout.Save(_ => null)!), _ => true, (_, _) => { });
                        Assert.Equal(layout.Windows.Where(w => w.Tabs.Any()).Select(w => Of(w.Root)), other.Windows.Where(w => w.Tabs.Any()).Select(w => Of(w.Root)));
                        Holds(other);
                        break;
                }
                Holds(layout);
            }
        }
    }

    private static void Holds(WorkspaceLayout layout)
    {
        Assert.Same(layout.Main, layout.Windows[0]);
        Assert.Contains(layout.ActiveWindow, layout.Windows);
        Assert.Equal(layout.Tabs.Count(), layout.Tabs.Distinct().Count());
        foreach (var window in layout.Windows)
        {
            Assert.Null(window.Root.Parent);
            Assert.Contains(window.Active, window.Root.Groups);
            Assert.True(window.Tabs.Count(t => !t.IsKept) <= 1);
            Assert.True(window.IsMain || window.Tabs.Any());
            Assert.True(window.Root is TabGroup || window.Root.Groups.All(g => g.Tabs.Count > 0));
            Node(window.Root, window);
        }

        static void Node(LayoutNode node, LayoutWindow window)
        {
            Assert.Same(window, node.Window);
            if (node is TabGroup group)
            {
                Assert.Equal(group.Tabs.Count > 0, group.Front is not null && group.Tabs.Contains(group.Front));
                Assert.All(group.Tabs, t => Assert.Same(group, t.Group));
                return;
            }
            var split = (LayoutSplit)node;
            Assert.True(split.Children.Count >= 2);
            Assert.Equal(split.Children.Count, split.Shares.Count);
            Assert.All(split.Shares, s => Assert.True(s > 0));
            foreach (var child in split.Children)
            {
                Assert.Same(split, child.Parent);
                Assert.False(child is LayoutSplit inner && inner.IsStacked == split.IsStacked);
                Node(child, window);
            }
        }
    }
}
