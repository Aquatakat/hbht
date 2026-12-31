using HBHT.Core.Menus;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Some of a menu's pieces that follow one another, on nodes of their own, for a menu that can't all be drawn on one (<see cref="MenuView"/>): those that fade as one picture, and those that go over or under one
/// of the game's own screens.
/// </summary>
/// <remarks>What's drawn is on children of its, as a canvas item that's a group shows what's in it and nothing of its own.</remarks>
internal sealed partial class MenuSheet : Control
{
    private readonly MenuView _menu;
    // In order: a page, then a frame with a screen in it and the page that's over that, for each.
    private readonly List<Page> _pages = [];
    private readonly List<Control> _frames = [];
    private bool _isOne;
    // How solid its pieces are drawn, but for their own.
    private float _within = 1;

    public MenuSheet(MenuView menu)
    {
        _menu = menu;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddPage();
    }

    private void AddPage()
    {
        var page = new Page(this);
        _pages.Add(page);
        AddChild(page);
    }

    /// <summary>Has it draw some of the menu's pieces, all of one group's or of none.</summary>
    public void Take(int from, int to, MenuGroup? group)
    {
        var opacity = group is null ? 1 : _menu.Menu.Opacity * group.Opacity;
        Visible = opacity > 0;
        // Godot gives an empty group a rectangle to be drawn by, which is white once it isn't one.
        RenderingServer.CanvasItemClear(GetCanvasItem());
        // Drawn as one only while it's seen through, as a picture of the whole screen's isn't had for nothing.
        // One in what's already being drawn so can't be another: Godot has a single picture to draw them all on, and shows it white.
        var isOne = opacity is > 0 and < 1 && !_menu.IsInOne;
        _within = group is null ? _menu.Menu.Opacity : isOne ? 1 : opacity;
        if (isOne != _isOne)
        {
            _isOne = isOne;
            RenderingServer.CanvasItemSetCanvasGroupMode(GetCanvasItem(), isOne ? RenderingServer.CanvasGroupMode.Transparent : RenderingServer.CanvasGroupMode.Disabled, fitEmpty: true);
        }
        SelfModulate = new Color(1, 1, 1, isOne ? opacity : 1);
        var used = 0;
        for (var i = from; i < to; i++)
        {
            if (_menu.HostedIn(i) is not { } screen)
                continue;
            if (used == _frames.Count)
            {
                var made = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
                _frames.Add(made);
                AddChild(made);
                AddPage();
            }
            _pages[used].Take(from, i + 1);
            _menu.Place(screen, i, _frames[used++], _within, isOne || _menu.IsInOne);
            from = i + 1;
        }
        _pages[used].Take(from, to);
        for (var i = used; i < _frames.Count; i++)
        {
            _frames[i].Visible = false;
            _pages[i + 1].Take(to, to);
        }
    }

    private sealed partial class Page : Control
    {
        private readonly MenuSheet _sheet;
        private readonly UiCanvas _on;
        private int _from, _to;

        public Page(MenuSheet sheet)
        {
            (_sheet, _on) = (sheet, new UiCanvas(this));
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.FullRect);
        }

        public void Take(int from, int to)
        {
            (_from, _to) = (from, to);
            QueueRedraw();
        }

        public override void _Draw() => _sheet._menu.DrawPieces(_on, _from, _to, _sheet._within);
    }
}
