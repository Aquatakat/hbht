using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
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

    /// <summary>Has one of the engine's own pictures, such as a save's, be what's in a file, or nothing for null. Its ID is another one's when the file is.</summary>
    public void Know(RecordId image, string? file)
    {
        if (!_textures.ContainsKey(image))
            _textures[image] = file is null ? null : Png.Texture(file);
    }

    /// <summary>Lets go of one of those, which is read again if it's shown again.</summary>
    public void Forget(RecordId image)
    {
        if (_textures.Remove(image, out var texture))
            texture?.Dispose();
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
            EdgeFeather.Apply(bytes, width, height, left, top, right, bottom, BoxStyle.Popup.Ramp!);
            feathered = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, bytes));
        }
        return _feathered[(image, left, top, right, bottom)] = feathered;
    }
}
