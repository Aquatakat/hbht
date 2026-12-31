using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// What a view draws on with the shared <see cref="UiPainter"/>: its own canvas item, and over that as many more as its boxes ask for.
/// A canvas item has one material for all that's drawn on it, so each box, whose numbers are its material's, is on one of its own, as is a picture with a style, and
/// what's drawn after it on another, all in the order they're drawn in. A view that uses one draws nothing by its own methods, which
/// would come out under its boxes.
/// </summary>
/// <remarks>
/// The view's modulate and clip reach the items, as those of a child's do, but not its self-modulate: a view fades by <see cref="Opacity"/>.
/// They're drawn under the view's own children. They start again each time the view draws, are kept from one drawing to the next, and
/// go as the view leaves the tree, which draws it again if it comes back.
/// </remarks>
public sealed class UiCanvas
{
    // Under the view's children, which are drawn in order from 0.
    private const int FirstIndex = -4096;

    private readonly CanvasItem _view;
    private readonly List<Rid> _items = [];
    private readonly List<BoxMaterial> _boxes = [];
    private int _itemsUsed, _boxesUsed;
    private Rid _item;
    private bool _isBoxes;
    private Transform2D _transform = Transform2D.Identity;
    private Rect2? _cut;

    public UiCanvas(CanvasItem view)
    {
        _view = view;
        // It's told of a drawing before the view draws, and before what's added to the event after it.
        view.Draw += Start;
        view.TreeExiting += Free;
    }

    /// <summary>
    /// How opaque what's drawn is, from 0 to 1, times each colour's own alpha: a page of the System tab fading in or out (<c>Widget.SetAlpha</c>
    /// on the page), or a popup, its box and its text alike.
    /// </summary>
    public float Opacity { get; set; } = 1;

    // What the screen is, looked up at most once a drawing: whether it has pixels of its own, finer than the menus', and where on them what's drawn is.
    private bool _isKnown, _isNative;
    private Transform2D _onScreen;

    /// <summary>Whether it's on a screen at the output's own pixels (<see cref="UiScreen.IsNative"/>) rather than the menus'.</summary>
    internal bool IsNative
    {
        get
        {
            if (!_isKnown)
            {
                (_isKnown, _isNative) = (true, _view.GetViewport() is SubViewport { Size2DOverrideStretch: true });
                _onScreen = _isNative ? _view.GetViewportTransform() * _view.GetGlobalTransform() : Transform2D.Identity;
            }
            return _isNative;
        }
    }

    /// <summary>How many of the screen's pixels one of the menus' takes.</summary>
    internal Vector2 Scale => IsNative ? _onScreen.Scale : Vector2.One;

    /// <summary>The nearest point to one that's at the corner of a pixel of a native screen's, unless what's drawn is turned.</summary>
    internal Vector2 OnPixel(Vector2 point)
    {
        var there = _onScreen * _transform;
        return IsNative && there.X.Y == 0 && there.Y.X == 0 ? there.AffineInverse() * (there * point).Round() : point;
    }

    /// <summary>A colour as it's drawn, its alpha times <see cref="Opacity"/>.</summary>
    public Color Tint(Rgba c) => UiPainter.Color8(c) with { A = c.A / 255f * Opacity };

    /// <summary>Has what's drawn from here on be from a corner, turned about it.</summary>
    public void SetTransform(Vector2 corner, float angle = 0)
    {
        _transform = new Transform2D(angle, corner);
        if (!_isBoxes)
            RenderingServer.CanvasItemAddSetTransform(_item, _transform);
    }

    /// <summary>Has all that's drawn from here on be cut to a rectangle of the view's, whatever way it's turned, or no longer.</summary>
    internal void Cut(Rect2? to)
    {
        if (to == _cut)
            return;
        _cut = to;
        Next(null);
    }

    /// <summary>A plain rectangle.</summary>
    public void Fill(Rect2 rect, Color color) => RenderingServer.CanvasItemAddRect(Item, rect, color);

    /// <summary>The canvas item to draw on next.</summary>
    internal Rid Item
    {
        get
        {
            if (_isBoxes)
                Next(null);
            return _item;
        }
    }

    /// <summary>Draws a box by the box shader (<see cref="BoxMaterial"/>).</summary>
    internal void Box(BoxStyle style, Rect2 rect, BoxSides feather, float alpha, Rect2? clip = null)
    {
        // The shader goes by where a pixel is, so what isn't drawn is only cut off.
        var reach = BoxMaterial.Reach(rect, feather);
        if (clip is { } cut && !(reach = reach.Intersection(cut)).HasArea())
            return;
        RenderingServer.CanvasItemAddRect(Shaped(BoxLook.Of(style), BoxShape.Of(style, rect.Position.X, rect.Position.Y, rect.End.X, rect.End.Y, feather)), reach, new Color(1, 1, 1, alpha));
    }

    /// <summary>A canvas item to draw one picture on, whose edges are cut by the box shader as a style has them.</summary>
    /// <param name="rect">Where the whole picture goes, whatever of it is drawn.</param>
    internal Rid Picture(PictureStyle style, Rect2 rect) => Shaped(BoxLook.Of(style), BoxShape.Of(style, rect.Position.X, rect.Position.Y, rect.End.X, rect.End.Y));

    // What a viewport over nothing has is times its own alpha already.
    private static readonly CanvasItemMaterial Premultiplied = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };

    /// <summary>Draws a viewport's picture, which is clear where nothing is, as solid as <see cref="Opacity"/>.</summary>
    /// <param name="clip">What it's cut to, or null.</param>
    internal void Port(Texture2D texture, Rect2 rect, Rect2? clip)
    {
        var seen = clip is { } cut ? rect.Intersection(cut) : rect;
        if (!seen.HasArea())
            return;
        Next(null);
        RenderingServer.CanvasItemSetMaterial(_item, Premultiplied.GetRid());
        var pixels = texture.GetSize() / rect.Size;
        RenderingServer.CanvasItemAddTextureRectRegion(_item, seen, texture.GetRid(), new Rect2((seen.Position - rect.Position) * pixels, seen.Size * pixels), new Color(Opacity, Opacity, Opacity, Opacity));
        Next(null);
    }

    /// <summary>A canvas item with the box shader's material, for one box or picture.</summary>
    private Rid Shaped(in BoxLook look, in BoxShape shape)
    {
        if (_boxesUsed == _boxes.Count)
            _boxes.Add(new BoxMaterial());
        var box = _boxes[_boxesUsed++];
        box.Set(look, shape, 1 / Scale.Y);
        Next(box);
        return _item;
    }

    private void Start()
    {
        for (var i = 0; i < _itemsUsed; i++)
            RenderingServer.CanvasItemClear(_items[i]);
        (_itemsUsed, _boxesUsed, _isBoxes, _isKnown) = (0, 0, false, false);
        (_item, _transform, _cut) = (_view.GetCanvasItem(), Transform2D.Identity, null);
    }

    private void Next(BoxMaterial? box)
    {
        if (_itemsUsed == _items.Count)
        {
            var made = RenderingServer.CanvasItemCreate();
            RenderingServer.CanvasItemSetParent(made, _view.GetCanvasItem());
            RenderingServer.CanvasItemSetDrawIndex(made, FirstIndex + _items.Count);
            _items.Add(made);
        }
        _item = _items[_itemsUsed++];
        _isBoxes = box is not null;
        RenderingServer.CanvasItemSetMaterial(_item, box?.Rid ?? default);
        // An item cuts what's on it to its own rectangle, which is given to it here.
        RenderingServer.CanvasItemSetClip(_item, _cut is not null);
        RenderingServer.CanvasItemSetCustomRect(_item, _cut is not null, _cut ?? default);
        RenderingServer.CanvasItemAddSetTransform(_item, _transform);
    }

    private void Free()
    {
        foreach (var item in _items)
            RenderingServer.FreeRid(item);
        _items.Clear();
        (_itemsUsed, _boxesUsed, _isBoxes) = (0, 0, false);
    }
}
