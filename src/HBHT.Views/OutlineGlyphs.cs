using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>A glyph as it was drawn at a size: where it is in Godot's picture of the font's glyphs, and where that goes from the pen, in pixels.</summary>
internal readonly record struct GlyphInk(Rid Texture, Rect2 Source, Vector2 Offset);

/// <summary>
/// The glyphs of an outline font as pictures, each drawn once at each size it's asked for (docs/systems/ui.md#outline-fonts). Godot only draws them: which glyph a character
/// is and where it goes are the layout's, so that the core and the screen agree. It never looks for a character in the system's fonts.
/// </summary>
internal sealed class OutlineGlyphs(FontFace face)
{
    /// <summary>The largest a glyph is drawn. Past that, which is a 100-pixel font at three times the menus' size, it's enlarged.</summary>
    private const int MostPixels = 300;

    // How many sizes are kept. A window that's being resized asks for one after another.
    private const int MostSizes = 16;

    private readonly Look _menus = new(face, face.Outline!.Smooth), _native = new(face, true);

    /// <summary>A glyph at the menus' own pixels, at a scale of the font (<see cref="FontFace.Scale"/>), and how many of those it was drawn with to one.</summary>
    public GlyphInk AtMenus(float scale, int glyph, out Vector2 drawn)
    {
        var size = Size(scale);
        drawn = size == MostPixels ? Vector2.One * size / (face.Outline!.Size * scale) : Vector2.One;
        return _menus.Get(size, glyph);
    }

    private int Size(float scale) => Math.Clamp((int)MathF.Round(face.Outline!.Size * scale), 1, MostPixels);

    /// <summary>A glyph as it's drawn with so many of the screen's pixels to one of the menus', and how many it was drawn with.</summary>
    public GlyphInk At(Vector2 scale, float font, int glyph, out Vector2 drawn)
    {
        var size = Size(font * scale.Y);
        // Its size is whole, but it's drawn pixel for pixel, a hair larger or smaller, but for one past the largest.
        drawn = size == MostPixels ? Vector2.One * size / (face.Outline!.Size * font) : scale;
        return _native.Get(size, glyph);
    }

    /// <summary>The font with its edges smoothed, or not.</summary>
    private sealed class Look(FontFace face, bool smooth)
    {
        private readonly Dictionary<(int Size, int Glyph), GlyphInk> _inks = [];
        private readonly List<int> _sizes = [];
        private FontFile? _font;
        private Rid _rid;

        public GlyphInk Get(int size, int glyph) => _inks.TryGetValue((size, glyph), out var ink) ? ink : _inks[(size, glyph)] = Draw(size, glyph);

        private GlyphInk Draw(int size, int glyph)
        {
            if (_font is null)
            {
                _font = new FontFile
                {
                    Antialiasing = smooth ? TextServer.FontAntialiasing.Gray : TextServer.FontAntialiasing.None,
                    Hinting = smooth ? TextServer.Hinting.Light : TextServer.Hinting.Normal,
                    SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
                    AllowSystemFallback = false,
                    DisableEmbeddedBitmaps = true,
                    GenerateMipmaps = false,
                    Data = Read(face.Path!),
                };
                _rid = _font.GetRids()[0];
            }
            if (!_sizes.Contains(size))
            {
                if (_sizes.Count == MostSizes)
                    Forget(_sizes[0]);
                _sizes.Add(size);
            }
            var (text, at) = (TextServerManager.GetPrimaryInterface(), new Vector2I(size, 0));
            // The font may have no such outline after all, as a damaged file's may not: it's drawn as nothing.
            var texture = text.FontGetGlyphTextureRid(_rid, at, glyph);
            return texture.IsValid ? new GlyphInk(texture, text.FontGetGlyphUVRect(_rid, at, glyph), text.FontGetGlyphOffset(_rid, at, glyph)) : default;
        }

        private void Forget(int size)
        {
            _font!.RemoveSizeCache(0, new Vector2I(size, 0));
            _sizes.Remove(size);
            foreach (var key in _inks.Keys.Where(k => k.Size == size).ToList())
                _inks.Remove(key);
        }

        private static byte[] Read(string path)
        {
            try
            {
                return File.ReadAllBytes(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"{path} can't be read, so its text isn't drawn: {e.Message}");
                return [];
            }
        }
    }
}
