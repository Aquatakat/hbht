using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>A menu's lists that scroll, each by the element that draws it, and what the menu asks of them as it's laid out (<see cref="MenuModel.OfLists"/>).</summary>
/// <param name="from">Where its lists are to be to begin with, or null for at their cursors.</param>
internal sealed class MenuScrollers(IReadOnlyList<MenuScrolled>? from = null)
{
    private readonly Dictionary<MenuPlan.Part, MenuScroller> _all = [];
    private readonly List<(string Name, bool Said)> _asked = [];
    private int _layout;

    /// <summary>Starts another layout, which may be gone through twice.</summary>
    public void Next() => _layout++;

    /// <summary>Has every list start from its first row again, as the menu has begun again on something else.</summary>
    public void Restart()
    {
        foreach (var (_, its) in _all)
            its.Restart();
    }

    /// <summary>Starts going through a layout.</summary>
    public void Begin() => _asked.Clear();

    /// <summary>The one for an element, and whether it wasn't there in the last layout.</summary>
    public MenuScroller For(MenuPlan.Part part, string list, out bool isNew)
    {
        if (!_all.TryGetValue(part, out var its) || its.List != list)
        {
            _all[part] = its = new MenuScroller(list, part.Element.Scroll!, part.Element.Ease, part.Element.Clip);
            if (from?.FirstOrDefault(f => f.Element == part.Name && f.List == list) is { Element: not null } there)
                its.StayAt(there);
        }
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

    /// <summary>Where its lists are, or are going, each by a row of its own that's to stay where it is.</summary>
    /// <param name="row">Which row that is in a list that has it in sight, or else the first there is.</param>
    public IReadOnlyList<MenuScrolled> At(int row) => _layout == 0 ? from ?? [] : [.. _all.Where(s => s.Value.LaidIn == _layout && s.Value.Count > 0).Select(s => s.Value.Now(s.Key.Name, row))];

    /// <summary>Whether the layout went by something that has turned out otherwise, now that its lists are as tall as they are.</summary>
    public bool IsOtherwise => _asked.Exists(a => a.Said != Now(a.Name));

    /// <summary>Has a list's view stay where it is while the cursor is on a row. Another element that shows the list and hasn't the row in sight goes to it, but where none that scrolls has, it was pointed at somewhere else, and they all stay.</summary>
    public void Hold(string list, int row)
    {
        var isElsewhere = !_all.Values.Any(HasIt);
        foreach (var its in _all.Values)
        {
            if (its.List == list && (isElsewhere || HasIt(its)))
                its.HoldAt(row);
        }

        bool HasIt(MenuScroller its) => its.List == list && its.LaidIn == _layout && row >= its.Shown.First && row < its.Shown.First + its.Shown.Count;
    }
}
