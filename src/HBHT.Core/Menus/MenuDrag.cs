using System.Globalization;
using HBHT.Core.Ui;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What of an element is taken hold of.</summary>
public enum MenuGripKind
{
    /// <summary>All of it, to be moved by its x and y.</summary>
    Move,
    /// <summary>Its place among what's in its stack.</summary>
    Turn,
    /// <summary>A side, or two at a corner, to size it.</summary>
    Side,
    /// <summary>The inner edge of its padding, on one side.</summary>
    Padding,
    /// <summary>The outer edge of its margin, on one side.</summary>
    Margin,
    /// <summary>What's between two things in it, where it's a stack.</summary>
    Gap,
}

/// <summary>What of an element is taken hold of, and at which side or corner.</summary>
public readonly record struct MenuGrip(MenuGripKind Kind, MenuSide Sides = MenuSide.None);

/// <summary>
/// Something in a menu that's held: what's to become of the menu by where the pointer is (docs/systems/editor.md#editing-a-menu-by-sight). It goes by the menu as it was when it was taken hold of,
/// and by whole units.
/// </summary>
/// <param name="row">Which row of a list the element was taken hold of in, or −1.</param>
/// <param name="onlyStop">Whether of a place that goes by stops, only the one it's at moves.</param>
public sealed class MenuDrag(MenuSight sight, string name, int row, MenuGrip grip, float x, float y, bool onlyStop = false)
{
    private (int, int, bool, int)? _last;

    public string Element => name;

    public MenuGrip Grip => grip;

    /// <summary>What letting go now would do.</summary>
    public MenuTouch Touch { get; private set; } = new("", new Dictionary<string, MenuElement>());

    /// <summary>Whether letting go now would change anything.</summary>
    public bool IsChange => Touch.IsChange(sight.Menu);

    /// <summary>The lines it has been brought to.</summary>
    public IReadOnlyList<MenuGuide> Guides { get; private set; } = [];

    /// <summary>Where it goes in its stack, for one that takes another turn there.</summary>
    public MenuSlot? Slot { get; private set; }

    /// <summary>What it comes to, in a few words: "12 right, 4 up".</summary>
    public string Says { get; private set; } = "";

    /// <summary>The pointer is somewhere else. Whether that comes to anything else.</summary>
    /// <param name="snaps">Whether it's brought to the lines near it.</param>
    /// <param name="near">How near that is, in units.</param>
    /// <param name="carried">How far what it's in is drawn from where that's laid out (<see cref="MenuPlace.Carried"/>), which the points are by.</param>
    public bool To(float toX, float toY, bool snaps, float near = 0, (float X, float Y) carried = default)
    {
        if (grip.Kind == MenuGripKind.Turn)
        {
            var slot = sight.SlotAt(name, row, toX - carried.X, toY - carried.Y);
            if (Slot == slot)
                return false;
            Slot = slot;
            var put = slot is { IsHere: false } to ? sight.Put(name, row, sight.Menu.Elements[name].Parent, to.Before) : null;
            (Touch, Says) = (put?.Touch ?? new("", new Dictionary<string, MenuElement>()), put?.Says ?? $"{name} stays where it is.");
            return true;
        }
        var (across, down) = ((int)MathF.Round(toX - x), (int)MathF.Round(toY - y));
        var tenths = snaps ? (int)(near * 10) : 0;
        if (_last == (across, down, snaps, tenths))
            return false;
        _last = (across, down, snaps, tenths);
        switch (grip.Kind)
        {
            case MenuGripKind.Move or MenuGripKind.Side:
                var hold = sight.HoldOf(name, row);
                var isWhole = grip.Kind == MenuGripKind.Move;
                var sides = isWhole ? MenuSide.None : grip.Sides;
                // What can't go one way stays there, and is brought to nothing that way.
                if (sides == MenuSide.None)
                    (across, down) = (hold.Across is null ? across : 0, hold.Down is null ? down : 0);
                else
                    (across, down) = ((sides & (MenuSide.Left | MenuSide.Right)) != 0 && hold.Wide is null ? across : 0, (sides & (MenuSide.Top | MenuSide.Bottom)) != 0 && hold.Tall is null ? down : 0);
                Guides = [];
                if (snaps && sight.PlaceOf(name, row) is { Box: var box })
                {
                    var snap = sight.Snap(name, row, new ScreenRect(box.Left + (isWhole || (sides & MenuSide.Left) != 0 ? across : 0), box.Top + (isWhole || (sides & MenuSide.Top) != 0 ? down : 0),
                        box.Right + (isWhole || (sides & MenuSide.Right) != 0 ? across : 0), box.Bottom + (isWhole || (sides & MenuSide.Bottom) != 0 ? down : 0)), sides, near);
                    (across, down) = (hold is { Across: null } || !isWhole ? across + snap.Across : 0, hold is { Down: null } || !isWhole ? down + snap.Down : 0);
                    Guides = snap.Guides;
                }
                Touch = isWhole ? sight.Move(name, row, across, down, onlyStop) : sight.Size(name, row, sides, across, down);
                Says = isWhole ? Way(across, down) : "";
                break;
            case MenuGripKind.Gap:
                var isRow = sight.Menu.Elements[name].Stack == MenuStack.Row;
                Touch = sight.Room(name, MenuRoom.Gap, MenuSide.None, isRow ? across : down);
                Says = $"A gap of {Touch.Elements[name].Gap}";
                break;
            default:
                var isPadding = grip.Kind == MenuGripKind.Padding;
                var inward = grip.Sides switch { MenuSide.Left => across, MenuSide.Top => down, MenuSide.Right => -across, _ => -down };
                Touch = sight.Room(name, isPadding ? MenuRoom.Padding : MenuRoom.Margin, grip.Sides, isPadding ? inward : -inward);
                var now = (isPadding ? Touch.Elements[name].Padding : Touch.Elements[name].Margin) ?? default;
                var (side, amount) = grip.Sides switch { MenuSide.Left => ("left", now.Left), MenuSide.Top => ("top", now.Top), MenuSide.Right => ("right", now.Right), _ => ("bottom", now.Bottom) };
                Says = $"{(isPadding ? "Padding" : "Margin")} of {amount.ToString(CultureInfo.InvariantCulture)} at the {side}";
                break;
        }
        return true;
    }

    /// <summary>How far something has gone, in words: "12 right, 4 up", or nothing for nowhere.</summary>
    public static string Way(int across, int down) => string.Join(", ", new[]
    {
        across == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(across)} {(across > 0 ? "right" : "left")}"),
        down == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(down)} {(down > 0 ? "down" : "up")}"),
    }.OfType<string>());
}
