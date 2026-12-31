using HBHT.Core.Menus;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Some of a menu's pieces that follow one another, on a node of their own, for a menu that can't all be drawn on one (<see cref="MenuView"/>): those that fade as one picture, or that go over something that's a node
/// itself.
/// </summary>
/// <remarks>What's drawn is on a child of its, as a canvas item that's a group shows what's in it and nothing of its own.</remarks>
internal sealed partial class MenuSheet : Control
{
    private readonly MenuView _menu;
    private readonly Page _page;
    private int _from, _to;
    private MenuGroup? _group;
    private bool _isOne;

    public MenuSheet(MenuView menu)
    {
        _menu = menu;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_page = new Page(this));
    }

    /// <summary>Has it draw some of the menu's pieces, all of one group's or of none.</summary>
    public void Take(int from, int to, MenuGroup? group)
    {
        (_from, _to, _group) = (from, to, group);
        var opacity = group is null ? 1 : _menu.Menu.Opacity * group.Opacity;
        Visible = opacity > 0;
        // Drawn as one only while it's seen through, as a picture of the whole screen's isn't had for nothing.
        var isOne = opacity is > 0 and < 1;
        if (isOne != _isOne)
        {
            _isOne = isOne;
            RenderingServer.CanvasItemSetCanvasGroupMode(GetCanvasItem(), isOne ? RenderingServer.CanvasGroupMode.Transparent : RenderingServer.CanvasGroupMode.Disabled, fitEmpty: true);
        }
        SelfModulate = new Color(1, 1, 1, isOne ? opacity : 1);
        _page.QueueRedraw();
    }

    private sealed partial class Page : Control
    {
        private readonly MenuSheet _sheet;
        private readonly UiCanvas _on;

        public Page(MenuSheet sheet)
        {
            (_sheet, _on) = (sheet, new UiCanvas(this));
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.FullRect);
        }

        public override void _Draw() => _sheet._menu.DrawPieces(_on, _sheet._from, _sheet._to, _sheet._group is null ? _sheet._menu.Menu.Opacity : 1);
    }
}
