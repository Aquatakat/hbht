using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A menu's lists that scroll, each by the element that draws it, and what the menu asks of them as it's laid out (<see cref="MenuModel.OfLists"/>).</summary>
internal sealed class MenuScrollers
{
    private readonly Dictionary<MenuPlan.Part, MenuScroller> _all = [];
    private readonly List<(string Name, bool Said)> _asked = [];
    private int _layout;

    /// <summary>Starts another layout, which may be gone through twice.</summary>
    public void Next() => _layout++;

    /// <summary>Starts going through a layout.</summary>
    public void Begin() => _asked.Clear();

    /// <summary>The one for an element, and whether it wasn't there in the last layout.</summary>
    public MenuScroller For(MenuPlan.Part part, string list, out bool isNew)
    {
        if (!_all.TryGetValue(part, out var its) || its.List != list)
            _all[part] = its = new MenuScroller(list, part.Element.Scroll!, part.Element.Ease);
        if (its.LaidIn != _layout)
            (its.IsNew, its.LaidIn) = (its.LaidIn != _layout - 1, _layout);
        isNew = its.IsNew;
        return its;
    }

    /// <summary>Whether a list that's there has more rows above those in sight, or below, in any element that shows it. False for one that doesn't scroll.</summary>
    /// <param name="name">What a menu calls that: <c>choices.above</c>.</param>
    public bool IsMore(string name)
    {
        var said = Now(name);
        _asked.Add((name, said));
        return said;
    }

    private bool Now(string name)
    {
        var dot = name.LastIndexOf('.');
        foreach (var (_, its) in _all)
        {
            if (its.LaidIn >= _layout - 1 && name.AsSpan(0, dot).SequenceEqual(its.List) && (name.AsSpan(dot + 1).SequenceEqual(MenuModels.Above) ? its.IsAbove : its.IsBelow))
                return true;
        }
        return false;
    }

    /// <summary>Whether the layout went by something that has turned out otherwise, now that its lists are as tall as they are.</summary>
    public bool IsOtherwise => _asked.Exists(a => a.Said != Now(a.Name));

    /// <summary>Has a list's view stay where it is while the cursor is on a row. Another element that shows the list and hasn't the row in sight goes to it.</summary>
    public void Hold(string list, int row)
    {
        foreach (var (_, its) in _all)
        {
            if (its.List == list && row >= its.Shown.First && row < its.Shown.First + its.Shown.Count)
                its.HoldAt(row);
        }
    }
}
