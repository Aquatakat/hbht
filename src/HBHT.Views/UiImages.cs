using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>UI images from the plugins, as textures, loaded once each.</summary>
public sealed class UiImages(PluginSet plugins)
{
    private readonly Dictionary<RecordId, Texture2D?> _textures = [];

    /// <summary>A UI image, or null if no plugin has it.</summary>
    public Texture2D? Get(RecordId image)
    {
        if (_textures.TryGetValue(image, out var texture))
            return texture;
        texture = Png.Texture(plugins, image);
        if (texture is null)
            GD.PushWarning($"No asset for {image}.");
        return _textures[image] = texture;
    }

    /// <summary>How large an image is drawn, in the original's pixels (<see cref="PluginSet.ImageSize"/>).</summary>
    private Vector2I Drawn(RecordId image) => plugins.ImageSize(image) is var (width, height) ? new Vector2I(width, height) : Vector2I.Zero;

    /// <summary>An image's pixels, as many as it's drawn at, for what's worked out over them, or null if no plugin has it.</summary>
    private Image? Pixels(RecordId image)
    {
        if (Get(image)?.GetImage() is not { } data)
            return null;
        data.Convert(Image.Format.Rgba8);
        if (Drawn(image) is var drawn && drawn != data.GetSize() && drawn != Vector2I.Zero)
            data.Resize(drawn.X, drawn.Y, Image.Interpolation.Lanczos);
        return data;
    }

    // Keyed by the patches list too (by reference: each view passes one static list), so one image patched two ways is two textures.
    private readonly Dictionary<(RecordId, IReadOnlyList<PlainImage.Patch>), Texture2D?> _plain = [];

    /// <summary>
    /// An image with what's painted into it covered by plain parchment from elsewhere in it (<see cref="PlainImage"/>),
    /// made the first time it's asked for, or null if no plugin has the image.
    /// </summary>
    public Texture2D? Plain(RecordId image, IReadOnlyList<PlainImage.Patch> patches)
    {
        if (_plain.TryGetValue((image, patches), out var plain))
            return plain;
        if (Pixels(image) is { } data)
        {
            var (width, height) = (data.GetWidth(), data.GetHeight());
            var bytes = data.GetData();
            PlainImage.Apply(bytes, width, height, patches);
            plain = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, bytes));
        }
        return _plain[(image, patches)] = plain;
    }

    private readonly Dictionary<(RecordId, int, int, int, int), Texture2D?> _feathered = [];

    /// <summary>
    /// An image faded out at its edges with round corners, by the feathered boxes' own ramp (<see cref="EdgeFeather"/>),
    /// made the first time it's asked for, or null if no plugin has the image.
    /// </summary>
    public Texture2D? Feathered(RecordId image, int left, int top, int right, int bottom)
    {
        if (_feathered.TryGetValue((image, left, top, right, bottom), out var feathered))
            return feathered;
        if (Pixels(image) is { } data)
        {
            var (width, height) = (data.GetWidth(), data.GetHeight());
            var bytes = data.GetData();
            EdgeFeather.Apply(bytes, width, height, left, top, right, bottom, EdgeRamp());
            feathered = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, bytes));
        }
        return _feathered[(image, left, top, right, bottom)] = feathered;
    }

    /// <summary>
    /// The feathered boxes' ramp from the edge in, a value a pixel from 0 to 1: the left gradient's top row, over the
    /// band's alpha, 136, which its last pixels reach.
    /// </summary>
    private float[] EdgeRamp()
    {
        if (Pixels(MenuImages.PopupEdges[2]) is not { } data)
            return [1];
        var full = data.GetPixel(data.GetWidth() - 1, 0).A;
        return [.. Enumerable.Range(0, data.GetWidth()).Select(x => Math.Min(1, data.GetPixel(x, 0).A / full))];
    }

    /// <summary>
    /// A band feathered by each piece at its own size, as a message's box is (<c>IntroMenu_ShadowBG</c>):
    /// the gradients' thickness is their images' height above and below and width beside.
    /// </summary>
    public FeatheredPanel Around(ScreenRect band)
    {
        int Height(RecordId image) => Get(image) is { } t ? t.GetHeight() : 0;
        int Width(RecordId image) => Get(image) is { } t ? t.GetWidth() : 0;
        return new FeatheredPanel(band, Height(MenuImages.PopupEdges[0]), Height(MenuImages.PopupEdges[1]), Width(MenuImages.PopupEdges[2]), Width(MenuImages.PopupEdges[3]));
    }

    /// <summary>Draws a feathered panel in black, as the original's popups are drawn, each piece scaled to fit, at an alpha.</summary>
    public void DrawPanel(CanvasItem canvas, FeatheredPanel panel, float alpha = 1)
    {
        var tint = new Color(0, 0, 0, alpha);
        var b = panel.Band;
        var (left, top, right, bottom) = ((float)b.Left, (float)b.Top, (float)b.Right, (float)b.Bottom);
        Piece(MenuImages.PopupBand, new Rect2(left, top, right - left, bottom - top));
        Piece(MenuImages.PopupEdges[0], new Rect2(left, top - panel.Top, right - left, panel.Top));
        Piece(MenuImages.PopupEdges[1], new Rect2(left, bottom, right - left, panel.Bottom));
        Piece(MenuImages.PopupEdges[2], new Rect2(left - panel.Left, top, panel.Left, bottom - top));
        Piece(MenuImages.PopupEdges[3], new Rect2(right, top, panel.Right, bottom - top));
        Piece(MenuImages.PopupCorners[0], new Rect2(left - panel.Left, top - panel.Top, panel.Left, panel.Top));
        Piece(MenuImages.PopupCorners[1], new Rect2(right, top - panel.Top, panel.Right, panel.Top));
        Piece(MenuImages.PopupCorners[2], new Rect2(right, bottom, panel.Right, panel.Bottom));
        Piece(MenuImages.PopupCorners[3], new Rect2(left - panel.Left, bottom, panel.Left, panel.Bottom));

        void Piece(RecordId image, Rect2 rect)
        {
            if (rect.Size.X > 0 && rect.Size.Y > 0 && Get(image) is { } texture)
                canvas.DrawTextureRect(texture, rect, false, tint);
        }
    }
}
