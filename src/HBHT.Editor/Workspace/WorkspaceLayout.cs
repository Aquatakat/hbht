using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Editor;

/// <summary>A tab: the record it shows, and whether it stays when another is opened.</summary>
public sealed class LayoutTab
{
    internal LayoutTab(int id, RecordId record) => (Id, Home, Record) = (id, record, record);

    public int Id { get; }

    /// <summary>The record it was opened for, which it's found by too, while an object is picked on its map.</summary>
    public RecordId Home { get; internal set; }

    /// <summary>The record it shows.</summary>
    public RecordId Record { get; internal set; }

    /// <summary>Whether it stays. One that doesn't is its window's reusable tab, in which the next record opens.</summary>
    public bool IsKept { get; internal set; }

    public TabGroup Group { get; internal set; } = null!;

    /// <summary>When it was last in front, for what comes to the front as another closes.</summary>
    internal long Seen { get; set; }

    public override string ToString() => $"{Record}{(IsKept ? "" : "?")}";
}

/// <summary>A place in a window: a <see cref="TabGroup"/>, or a <see cref="LayoutSplit"/> of several.</summary>
public abstract class LayoutNode
{
    /// <summary>The split it's in, or null for what fills its window.</summary>
    public LayoutSplit? Parent { get; internal set; }

    /// <summary>The groups in it, from the top left.</summary>
    public abstract IEnumerable<TabGroup> Groups { get; }

    internal LayoutWindow? OfWindow { get; set; }

    public LayoutWindow Window => Parent?.Window ?? OfWindow!;
}

/// <summary>A row of tabs and the one in front. Only the main window's last group may have none.</summary>
public sealed class TabGroup : LayoutNode
{
    internal List<LayoutTab> All { get; } = [];

    public IReadOnlyList<LayoutTab> Tabs => All;

    public LayoutTab? Front { get; internal set; }

    public override IEnumerable<TabGroup> Groups => [this];
}

/// <summary>Two or more places side by side, or one above another, each with its share of the room. None of them is a split the same way.</summary>
public sealed class LayoutSplit : LayoutNode
{
    internal LayoutSplit(bool isStacked) => IsStacked = isStacked;

    /// <summary>Whether they're one above another.</summary>
    public bool IsStacked { get; }

    internal List<LayoutNode> Nodes { get; } = [];

    internal List<double> Parts { get; } = [];

    public IReadOnlyList<LayoutNode> Children => Nodes;

    /// <summary>Each child's share of the room, against the others'.</summary>
    public IReadOnlyList<double> Shares => Parts;

    public override IEnumerable<TabGroup> Groups => Nodes.SelectMany(n => n.Groups);
}

/// <summary>A window with places for tabs: the main one, which is always there, or one torn off, which goes with its last tab.</summary>
public sealed class LayoutWindow
{
    internal LayoutWindow(bool isMain) => IsMain = isMain;

    public bool IsMain { get; }

    public LayoutNode Root { get; internal set; } = null!;

    /// <summary>The group last used in it.</summary>
    public TabGroup Active { get; internal set; } = null!;

    public IEnumerable<LayoutTab> Tabs => Root.Groups.SelectMany(g => g.Tabs);

    /// <summary>The tab the next record opens in, or null where each stays.</summary>
    public LayoutTab? Reusable => Tabs.FirstOrDefault(t => !t.IsKept);
}

/// <summary>Where opening a record puts it, if no tab has it yet.</summary>
public enum OpenIn
{
    /// <summary>The window's reusable tab, in place of what that shows.</summary>
    Reusable,
    /// <summary>A tab of its own, which stays.</summary>
    Kept,
    /// <summary>A tab of its own in the group beside, which is made if there's none.</summary>
    Beside,
}

public enum Side
{
    Left, Right, Top, Bottom,
}

/// <summary>
/// Which records are open in which tabs, and how the tabs are laid out: windows, each a tree of splits with groups of tabs at its ends
/// (docs/systems/editor.md#the-workspace). It knows nothing of how they're drawn: <see cref="Workspace"/> makes Godot's windows and controls match it after each
/// change.
/// </summary>
public sealed class WorkspaceLayout
{
    private readonly List<LayoutWindow> _windows = [];
    private int _ids;
    private long _clock;

    public WorkspaceLayout()
    {
        Main = new LayoutWindow(isMain: true);
        var group = new TabGroup();
        Fill(Main, group);
        Main.Active = group;
        _windows.Add(Main);
        ActiveWindow = Main;
    }

    /// <summary>The main window first, then those torn off, oldest first.</summary>
    public IReadOnlyList<LayoutWindow> Windows => _windows;

    public LayoutWindow Main { get; }

    /// <summary>The window last used.</summary>
    public LayoutWindow ActiveWindow { get; private set; }

    public TabGroup ActiveGroup => ActiveWindow.Active;

    /// <summary>The tab that commands are about, or null with none open.</summary>
    public LayoutTab? ActiveTab => ActiveGroup.Front;

    public IEnumerable<LayoutTab> Tabs => _windows.SelectMany(w => w.Tabs);

    // ---- Opening ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Opens a record and brings its tab to the front: the tab that has it already, wherever that is, else where <paramref name="how"/> says.
    /// </summary>
    /// <param name="from">The tab it's opened from, by a link, whose window and group it goes by; null for the main window's.</param>
    public LayoutTab Open(RecordId record, OpenIn how = OpenIn.Reusable, LayoutTab? from = null)
    {
        var group = from?.Group ?? Main.Active;
        if (Find(record, from) is { } open)
        {
            open.Record = record;
            if (how != OpenIn.Reusable)
                open.IsKept = true;
            // Beside is where it was asked for, so it goes there if it would cover what it was opened from.
            if (how == OpenIn.Beside && open != from && open.Group == group && group.Front != open)
                PutBeside(open, group);
            Front(open);
            return open;
        }
        if (how == OpenIn.Reusable && group.Window.Reusable is { } reusable)
        {
            (reusable.Home, reusable.Record) = (record, record);
            Front(reusable);
            return reusable;
        }
        var tab = new LayoutTab(++_ids, record) { IsKept = how != OpenIn.Reusable };
        if (how == OpenIn.Beside && group.Tabs.Count > 0)
        {
            PutBeside(tab, group);
        }
        else
        {
            // After the one in front, where the eye is.
            Insert(tab, group, group.Front is { } front ? group.All.IndexOf(front) + 1 : 0);
        }
        Front(tab);
        return tab;
    }

    /// <summary>
    /// The tab that has a record open, the likeliest first: one that shows it, then one opened for it, then one with the same chunk's map, as a chunk and its
    /// objects share one. Of several, <paramref name="from"/>, one in sight, or the last seen.
    /// </summary>
    public LayoutTab? Find(RecordId record, LayoutTab? from = null) => Tabs
        .Select(t => (Tab: t, Rank: t.Record == record ? 0 : t.Home == record ? 1 : Place(t.Record) == Place(record) ? 2 : 3))
        .Where(t => t.Rank < 3).OrderBy(t => t.Rank).ThenBy(t => t.Tab == from ? 0 : 1).ThenBy(t => t.Tab.Group.Front == t.Tab ? 0 : 1).ThenByDescending(t => t.Tab.Seen)
        .FirstOrDefault().Tab;

    private static RecordId Place(RecordId id) => id.Type == RecordTypes.MapObject ? ChunkRecord.ChunkOf(id) : id;

    /// <summary>Shows another record in a tab, as an object picked on its map. It stays the tab of what it was opened for.</summary>
    public void Pick(LayoutTab tab, RecordId record) => tab.Record = record;

    /// <summary>Has the tabs go on with what's called something else now, as a record that's renamed is.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now)
    {
        foreach (var tab in Tabs)
            (tab.Home, tab.Record) = (now(tab.Home) ?? tab.Home, now(tab.Record) ?? tab.Record);
    }

    /// <summary>Makes a tab stay, as it's double-clicked, edited or moved.</summary>
    public void Keep(LayoutTab tab) => tab.IsKept = true;

    /// <summary>Brings a tab to the front of its group, and makes that the active one.</summary>
    public void Front(LayoutTab tab)
    {
        tab.Group.Front = tab;
        tab.Seen = ++_clock;
        Activate(tab.Group);
    }

    /// <summary>Makes a group, and its window, the one commands are about.</summary>
    public void Activate(TabGroup group)
    {
        ActiveWindow = group.Window;
        ActiveWindow.Active = group;
    }

    // ---- Moving ----------------------------------------------------------------------------------------------------------

    /// <summary>Moves a tab into a group, before the one at <paramref name="at"/> now, or to its end. It stays from then on.</summary>
    public void Move(LayoutTab tab, TabGroup to, int at = int.MaxValue)
    {
        var from = tab.Group;
        at = Math.Clamp(at, 0, to.All.Count);
        if (from == to && from.All.IndexOf(tab) < at)
            at--;
        Take(tab);
        Insert(tab, to, at);
        if (from != to)
            Collapse(from);
        tab.IsKept = true;
        Front(tab);
    }

    /// <summary>Moves a tab into a group of its own on one side of another, taking half its room, or the whole of an empty one. Returns false where it's alone in that group already.</summary>
    public bool Split(LayoutTab tab, TabGroup at, Side side)
    {
        if (tab.Group == at && at.All.Count == 1)
            return false;
        if (at.All.Count == 0)
        {
            Move(tab, at);
            return true;
        }
        var from = tab.Group;
        var group = Beside(at, side);
        Take(tab);
        Insert(tab, group, 0);
        Collapse(from);
        tab.IsKept = true;
        Front(tab);
        return true;
    }

    /// <summary>Moves a tab into a window of its own, and returns that. One alone in a torn-off window stays there.</summary>
    public LayoutWindow TearOff(LayoutTab tab)
    {
        tab.IsKept = true;
        if (!tab.Group.Window.IsMain && tab.Group.Window.Tabs.Count() == 1)
        {
            Front(tab);
            return tab.Group.Window;
        }
        var from = tab.Group;
        var window = AddWindow(new TabGroup());
        Take(tab);
        Insert(tab, (TabGroup)window.Root, 0);
        Collapse(from);
        Front(tab);
        return window;
    }

    /// <summary>The tab <paramref name="by"/> places on in the active group, round its ends, brought to the front.</summary>
    public void Next(int by)
    {
        if (ActiveTab is { } tab)
            Front(Round(ActiveGroup.All, tab, by));
    }

    /// <summary>Makes the group <paramref name="by"/> places on in the active window the active one.</summary>
    public void NextGroup(int by) => Activate(Round([.. ActiveWindow.Root.Groups], ActiveGroup, by));

    private static T Round<T>(List<T> all, T at, int by) => all[((all.IndexOf(at) + by) % all.Count + all.Count) % all.Count];

    /// <summary>Gives a split's children other shares of its room.</summary>
    public void SetShares(LayoutSplit split, IReadOnlyList<double> shares)
    {
        if (shares.Count != split.Parts.Count)
            throw new ArgumentException($"A split of {split.Parts.Count} has as many shares, not {shares.Count}.", nameof(shares));
        for (var i = 0; i < shares.Count; i++)
            split.Parts[i] = Math.Max(shares[i], 0.01);
    }

    // ---- Closing ---------------------------------------------------------------------------------------------------------

    /// <summary>Closes a tab. The one last seen in its group comes to the front, or where it was the last of a torn-off window, that goes.</summary>
    public void Close(LayoutTab tab)
    {
        var group = tab.Group;
        Take(tab);
        Collapse(group);
    }

    /// <summary>Closes tabs, as a group's others.</summary>
    public void Close(IEnumerable<LayoutTab> tabs)
    {
        foreach (var tab in tabs.ToList())
            Close(tab);
    }

    /// <summary>Closes every tab, and every window but the main one.</summary>
    public void Clear() => Close(Tabs);

    // ---- The tree --------------------------------------------------------------------------------------------------------

    private void PutBeside(LayoutTab tab, TabGroup group)
    {
        var siblings = group.Parent is { } split ? split.Nodes : [group];
        var at = siblings.IndexOf(group);
        var beside = at + 1 < siblings.Count ? siblings[at + 1].Groups.First() : at > 0 ? siblings[at - 1].Groups.Last() : Beside(group, Side.Right);
        var from = tab.Group;
        if (from is not null)
            Take(tab);
        Insert(tab, beside, beside.Front is { } front ? beside.All.IndexOf(front) + 1 : 0);
        if (from is not null)
            Collapse(from);
    }

    private static void Insert(LayoutTab tab, TabGroup group, int at)
    {
        group.All.Insert(at, tab);
        tab.Group = group;
        group.Front ??= tab;
    }

    private static void Take(LayoutTab tab)
    {
        var group = tab.Group;
        group.All.Remove(tab);
        if (group.Front == tab)
            group.Front = group.All.MaxBy(t => t.Seen);
    }

    /// <summary>An empty group on one side of another, with half its room.</summary>
    private static TabGroup Beside(TabGroup at, Side side)
    {
        var (stacked, after) = (side is Side.Top or Side.Bottom, side is Side.Right or Side.Bottom);
        var group = new TabGroup();
        if (at.Parent is not { } split || split.IsStacked != stacked)
        {
            split = new LayoutSplit(stacked);
            Replace(at, split);
            split.Nodes.Add(at);
            split.Parts.Add(1);
            at.Parent = split;
        }
        var i = split.Nodes.IndexOf(at);
        split.Parts[i] /= 2;
        split.Nodes.Insert(after ? i + 1 : i, group);
        split.Parts.Insert(i, split.Parts[i]);
        group.Parent = split;
        return group;
    }

    private static void Fill(LayoutWindow window, LayoutNode root)
    {
        (window.Root, root.Parent, root.OfWindow) = (root, null, window);
    }

    /// <summary>Puts another node where one is, with its share of the room.</summary>
    private static void Replace(LayoutNode node, LayoutNode with)
    {
        if (node.Parent is { } parent)
        {
            parent.Nodes[parent.Nodes.IndexOf(node)] = with;
            with.Parent = parent;
        }
        else
        {
            Fill(node.OfWindow!, with);
        }
        (node.Parent, node.OfWindow) = (null, null);
    }

    /// <summary>Takes a group out if it's left with no tabs, its room going to its neighbour, and its window with it if it was the last one there.</summary>
    private void Collapse(TabGroup group)
    {
        if (group.All.Count > 0)
            return;
        var window = group.Window;
        if (group.Parent is not { } split)
        {
            if (window.IsMain)
                return;
            _windows.Remove(window);
            if (ActiveWindow == window)
                ActiveWindow = _windows.MaxBy(LastSeen)!;
            return;
        }
        var i = split.Nodes.IndexOf(group);
        var part = split.Parts[i];
        split.Nodes.RemoveAt(i);
        split.Parts.RemoveAt(i);
        split.Parts[i > 0 ? i - 1 : 0] += part;
        if (split.Nodes is [var last])
        {
            if (last is LayoutSplit inner && split.Parent is { } outer)
            {
                // What's left is split the way that what's around it is, so it goes into that.
                var at = outer.Nodes.IndexOf(split);
                var room = outer.Parts[at] / inner.Parts.Sum();
                outer.Nodes.RemoveAt(at);
                outer.Parts.RemoveAt(at);
                outer.Nodes.InsertRange(at, inner.Nodes);
                outer.Parts.InsertRange(at, inner.Parts.Select(p => p * room));
                foreach (var node in inner.Nodes)
                    node.Parent = outer;
            }
            else
            {
                Replace(split, last);
            }
        }
        if (window.Active == group)
            window.Active = window.Root.Groups.MaxBy(g => g.Front?.Seen ?? 0)!;
    }

    private static long LastSeen(LayoutWindow window) => window.Tabs.Select(t => t.Seen).DefaultIfEmpty(0).Max();

    private LayoutWindow AddWindow(LayoutNode root)
    {
        var window = new LayoutWindow(isMain: false);
        Fill(window, root);
        window.Active = root.Groups.First();
        _windows.Add(window);
        return window;
    }

    // ---- Keeping it ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The layout as it's kept from one day to the next: the main window's tabs, and the others' with where <paramref name="placeOf"/> says each is. Null for none open.
    /// </summary>
    public SavedWorkspace? Save(Func<LayoutWindow, int[]?> placeOf) => !Tabs.Any() ? null
        : new SavedWorkspace([.. _windows.Select(w => new SavedWindow(Saved(w.Root), w.IsMain ? null : placeOf(w)))]);

    private static SavedPlace Saved(LayoutNode node) => node switch
    {
        LayoutSplit split => new SavedPlace { Stacked = split.IsStacked, Shares = [.. split.Parts.Select(p => Math.Round(p, 4))], Places = [.. split.Nodes.Select(Saved)] },
        TabGroup group => new SavedPlace { Tabs = [.. group.All.Select(t => new SavedTab(t.Record.ToString(), t.IsKept))], Front = group.Front is { } front ? group.All.IndexOf(front) : null },
        _ => throw new ArgumentException("A place is a split or a group.", nameof(node)),
    };

    /// <summary>
    /// Opens what was open, in place of what is, leaving out records that aren't there any more and anything that can't be read of it. <paramref name="placed"/> is told
    /// where each window torn off was.
    /// </summary>
    public void Restore(SavedWorkspace saved, Func<RecordId, bool> isThere, Action<LayoutWindow, int[]?> placed)
    {
        Clear();
        foreach (var (window, i) in (saved.Windows ?? []).Select((w, i) => (w, i)))
        {
            if (window?.Place is null || Read(window.Place) is not { } root)
                continue;
            LayoutWindow into;
            if (i == 0)
            {
                Fill(into = Main, root);
                into.Active = root.Groups.First();
            }
            else
            {
                into = AddWindow(root);
            }
            // One reusable tab to a window, whatever the file says.
            foreach (var tab in into.Tabs.Where(t => !t.IsKept).Skip(1))
                tab.IsKept = true;
            placed(into, window.At);
        }
        Activate(Main.Active);

        LayoutNode? Read(SavedPlace place)
        {
            if (place.Tabs is { } tabs)
            {
                var group = new TabGroup();
                LayoutTab? front = null;
                foreach (var (tab, i) in tabs.Select((t, i) => (t, i)))
                {
                    if (tab is null || !RecordId.TryParse(tab.Record, out var id) || !isThere(id))
                        continue;
                    var read = new LayoutTab(++_ids, id) { IsKept = tab.Kept, Seen = ++_clock };
                    Insert(read, group, group.All.Count);
                    if (i == place.Front)
                        front = read;
                }
                if (front is not null)
                {
                    group.Front = front;
                    front.Seen = ++_clock;
                }
                return group.All.Count > 0 ? group : null;
            }
            var split = new LayoutSplit(place.Stacked);
            foreach (var (child, i) in (place.Places ?? []).Select((p, i) => (p, i)))
            {
                if (child is null || Read(child) is not { } node)
                    continue;
                var share = i < place.Shares?.Count && place.Shares[i] > 0 ? place.Shares[i] : 1;
                // As a file changed by hand might have it.
                if (node is LayoutSplit same && same.IsStacked == split.IsStacked)
                {
                    var sum = same.Parts.Sum();
                    split.Nodes.AddRange(same.Nodes);
                    split.Parts.AddRange(same.Parts.Select(p => p / sum * share));
                }
                else
                {
                    split.Nodes.Add(node);
                    split.Parts.Add(share);
                }
            }
            foreach (var node in split.Nodes)
                node.Parent = split;
            switch (split.Nodes)
            {
                case []:
                    return null;
                case [var only]:
                    only.Parent = null;
                    return only;
                default:
                    return split;
            }
        }
    }
}

/// <summary>A workspace's layout, as it's written to a file.</summary>
public sealed record SavedWorkspace(IReadOnlyList<SavedWindow?>? Windows);

/// <param name="At">Where a window torn off was: its left, top, width and height.</param>
public sealed record SavedWindow(SavedPlace? Place, int[]? At = null);

/// <summary>A group, which has <see cref="Tabs"/>, or a split, which has <see cref="Places"/>.</summary>
public sealed record SavedPlace
{
    public IReadOnlyList<SavedTab?>? Tabs { get; init; }
    public int? Front { get; init; }
    public bool Stacked { get; init; }
    public IReadOnlyList<double>? Shares { get; init; }
    public IReadOnlyList<SavedPlace?>? Places { get; init; }
}

public sealed record SavedTab(string? Record, bool Kept);
