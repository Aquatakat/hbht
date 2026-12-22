using Godot;
using HBHT.Plugins;

namespace HBHT.Views;

/// <summary>PNG files from the plugins' assets, as Godot images and textures.</summary>
public static class Png
{
    /// <summary>The image in a PNG file, or null if Godot can't read it.</summary>
    public static Image? Load(string path)
    {
        var image = new Image();
        return image.LoadPngFromBuffer(File.ReadAllBytes(path)) == Error.Ok ? image : null;
    }

    /// <summary>As <see cref="Load"/>, or null too for one that can't be read, as a mod's may have been changed since the plugins were checked.</summary>
    public static Image? TryLoad(string path)
    {
        try
        {
            return Load(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{path} can't be read: {e.Message}");
            return null;
        }
    }

    // How many pixels of an image's go across one that it's drawn at: about what a 4K screen shows, past which they'd only be skipped.
    private const int MostDetail = 10;

    /// <summary>
    /// An image of the plugins' as a texture whose size is what it's drawn at (<see cref="PluginSet.ImageSize"/>), as a mod's may have more pixels than its place in
    /// the menus, which are laid out by the images' sizes. Null if no plugin has it, or Godot can't read it.
    /// </summary>
    public static ImageTexture? Texture(PluginSet plugins, RecordId image)
    {
        if (plugins.FindAsset(image, "png") is not { } path || TryLoad(path) is not { } data)
            return null;
        var (width, height) = plugins.ImageSize(image);
        var drawn = new Vector2I(width, height);
        if (drawn == data.GetSize() || width == 0)
            return ImageTexture.CreateFromImage(data);
        if (data.GetWidth() > width * MostDetail || data.GetHeight() > height * MostDetail)
            data.Resize(Math.Min(data.GetWidth(), width * MostDetail), Math.Min(data.GetHeight(), height * MostDetail), Image.Interpolation.Lanczos);
        var texture = ImageTexture.CreateFromImage(data);
        texture.SetSizeOverride(drawn);
        return texture;
    }

    /// <summary>A texture of the image in a PNG file, or null if Godot can't read it.</summary>
    public static ImageTexture? Texture(string path) => TryLoad(path) is { } image ? ImageTexture.CreateFromImage(image) : null;
}
