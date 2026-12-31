using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>Where an element is, whether or not it draws anything.</summary>
/// <param name="Row">Which row of a list it's in, or −1.</param>
/// <param name="Box">In the menus' pixels.</param>
/// <param name="IsSeen">Whether anything of it would show: not at an opacity of 0, its own or that of what it's in.</param>
public sealed record MenuPlace(string Element, int Row, ScreenRect Box, bool IsSeen)
{
    /// <summary>What it's wherever that goes, or null for where it's laid out, and whether that's its own.</summary>
    internal MenuMover? Mover { get; init; }
    internal bool MovesItself { get; init; }

    /// <summary>What it's cut off by as its list scrolls, or by the edges of what it's in where those can move, or null.</summary>
    internal MenuClip? Cut { get; init; }

    /// <summary>How far from where that's laid out what it's in is drawn, as a list that has scrolled has its rows elsewhere, right and down.</summary>
    public (float X, float Y) Carried => (MovesItself ? Mover?.Above : Mover) is { } by ? (by.Dx, by.Dy) : (0, 0);

    /// <summary>What of it is in sight, whatever it's cut off by, or null for nothing.</summary>
    public ScreenRect? InSight => Cut?.Now is not { } cut ? Box : MenuRect.Of(Box).Within(cut) is { Width: > 0, Height: > 0 } its ? new((int)MathF.Round(its.Left), (int)MathF.Round(its.Top), (int)MathF.Round(its.Right), (int)MathF.Round(its.Bottom)) : null;

    /// <summary>Whether a point is on it where it can be seen, whatever it's cut off by.</summary>
    internal bool IsAt(float x, float y) => x >= Box.Left && x < Box.Right && y >= Box.Top && y < Box.Bottom && (Cut?.Now is not { } cut || x >= cut.Left && x < cut.Right && y >= cut.Top && y < cut.Bottom);

    /// <summary>The same in a menu that has this one's on a screen (<see cref="MenuScreen"/>), of what's in sight there, or null for nothing.</summary>
    /// <param name="holder">The element that the screen is in, whose name comes before this one's.</param>
    /// <param name="scale">How many of that menu's units one of this one's is, from the corner at (<paramref name="left"/>, <paramref name="top"/>).</param>
    /// <param name="cut">What the screen is cut off by.</param>
    public MenuPlace? On(string holder, float left, float top, float scale, MenuRect cut)
    {
        if (InSight is not { } its)
            return null;
        var box = new MenuRect(left + its.Left * scale, top + its.Top * scale, left + its.Right * scale, top + its.Bottom * scale).Within(cut);
        return box is { Width: >= 0, Height: >= 0 } ? new($"{holder}.{Element}", Row, new((int)MathF.Round(box.Left), (int)MathF.Round(box.Top), (int)MathF.Round(box.Right), (int)MathF.Round(box.Bottom)), IsSeen) : null;
    }

    /// <summary>The room it's placed in, as it's laid out: what it's in, within its padding, or the row of a list.</summary>
    internal ScreenRect Room { get; init; }
}

/// <summary>An element in the list of a menu's.</summary>
/// <param name="Depth">How many it's in.</param>
/// <param name="IsLost">Whether it's in nothing that's on the screen: its parent isn't there, or is in it in its turn. The menu is refused for it.</param>
public sealed record MenuOutlineRow(string Name, MenuElement Element, int Depth, bool IsLost);

/// <summary>A menu's elements as a list to read, for the editor (docs/systems/editor.md#a-menus-page).</summary>
public static class MenuOutline
{
    /// <summary>Every element under what it's in, in the order they're drawn, and then any that are in nothing.</summary>
    public static IReadOnlyList<MenuOutlineRow> Of(MenuRecord menu)
    {
        var under = menu.Elements.ToLookup(e => e.Value.Parent ?? "", StringComparer.Ordinal);
        var rows = new List<MenuOutlineRow>();
        var there = new HashSet<string>(StringComparer.Ordinal);
        In("", 0);
        foreach (var (name, element) in InOrder(menu.Elements.Where(e => !there.Contains(e.Key))))
            rows.Add(new MenuOutlineRow(name, element, 0, true));
        return rows;

        void In(string parent, int depth)
        {
            foreach (var (name, element) in InOrder(under[parent]))
            {
                // One called nothing would be in itself.
                if (name.Length == 0 || !there.Add(name))
                    continue;
                rows.Add(new MenuOutlineRow(name, element, depth, false));
                In(name, depth + 1);
            }
        }
    }

    /// <summary>Elements of one parent as they're drawn and stacked: by their order, then by name.</summary>
    internal static IEnumerable<KeyValuePair<string, MenuElement>> InOrder(IEnumerable<KeyValuePair<string, MenuElement>> elements) =>
        elements.OrderBy(e => e.Value.Order).ThenBy(e => e.Key, StringComparer.Ordinal);

    /// <summary>What an element is, in a few words: what it draws, and what it does with what's in it.</summary>
    public static string WordsOf(MenuElement element, PluginSet plugins)
    {
        var words = new List<string>();
        if (element.Rows is { } rows)
            words.Add($"a list: {rows.Bind}");
        else if (element.Stack is { } stack)
            words.Add(stack == MenuStack.Row ? "side by side" : "one under another");
        if (element.Look.All().Any(l => l.Type == RecordTypes.MenuLook && plugins.TryGet<MenuLookRecord>(l) is { Box: not null } or { Slices: not null } or { Chosen.Box: not null }))
            words.Add("a box");
        if (element.Image is not null)
            words.Add("a picture");
        if (element.Menu is { } part)
            words.Add($"the part {(part.Type == RecordTypes.Menu && plugins.TryGet<MenuRecord>(part) is { Label: { Length: > 0 } label } ? label : part)}");
        if (element.Scene is { } scene)
            words.Add($"the scene {scene.Of}");
        if (element.Screen is { } screen)
            words.Add($"the game's {screen.Show} screen");
        if (element.Slot)
            words.Add("the slot");
        if (element.Clip is not null)
            words.Add("cuts off what's in it");
        if (element.Group)
            words.Add("fades as one");
        if (element.Map is not null)
            words.Add("the minimap");
        if (element.Text is { } text)
            words.Add(text.ReplaceLineEndings(" "));
        if (element.Scroll is not null)
            words.Add("scrolls");
        if (element.Change is { } change)
            words.Add($"{(change.How == MenuChangeHow.Slide ? "slides" : "fades")} as {string.Join(" or ", change.On)} changes");
        if (element.Press is { } press)
            words.Add($"asks for {press}");
        return string.Join(" · ", words);
    }
}

/// <summary>Which element a click on a menu is for. A click where the last one was goes to what's behind it. An element that holds a part is before what's in that, which another menu has.</summary>
public sealed class MenuPicker
{
    // How far apart two clicks in one place are, in the menus' pixels.
    private const float Near = 2;

    private (float X, float Y)? _last;

    /// <summary>The element under a point, or null for none. What's seen comes first, the last drawn before what it's over, and then what's there and isn't seen.</summary>
    /// <param name="picked">The element that's picked now.</param>
    public MenuPlace? At(IReadOnlyList<MenuPlace> places, float x, float y, string? picked)
    {
        var isAgain = _last is { } last && Math.Abs(last.X - x) <= Near && Math.Abs(last.Y - y) <= Near;
        // Where the first was, so that many small steps aren't all one place.
        if (!isAgain)
            _last = (x, y);
        var under = places.Where(p => p.IsAt(x, y)).Reverse().OrderByDescending(p => p.IsSeen).DistinctBy(p => p.Element).ToList();
        if (under.Count == 0)
            return null;
        for (var i = 0; i < under.Count; i++)
        {
            // From the outermost of those that hold it in, so that each comes to be before the next.
            for (var dot = under[i].Element.IndexOf('.'); dot > 0; dot = under[i].Element.IndexOf('.', dot + 1))
            {
                if (under.FindIndex(i + 1, p => p.Element.Length == dot && under[i].Element.StartsWith(p.Element, StringComparison.Ordinal)) is > 0 and var holder)
                {
                    var its = under[holder];
                    under.RemoveAt(holder);
                    under.Insert(i++, its);
                }
            }
        }
        return under[isAgain ? (under.FindIndex(p => p.Element == picked) + 1) % under.Count : 0];
    }
}
