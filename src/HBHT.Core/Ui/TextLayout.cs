using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// A glyph placed on the original's 320 × 240 screen: a piece of its font's sheet, drawn at
/// <see cref="X"/>, <see cref="Y"/> and scaled by the text's scale. An outline's, or one of a font's that's at another size (<see cref="FontFace.Scale"/>), is the piece of its place in the line that shows, as wide as it
/// moves the pen and as tall as a character.
/// </summary>
/// <param name="SourceX">Where the piece starts on the sheet, in texels, or in the glyph's own place.</param>
/// <param name="Width">The piece's size on the sheet, in texels.</param>
/// <param name="Color">What the sheet's texels are multiplied by.</param>
/// <param name="Face">Which of <see cref="TextLayout.Faces"/> it's from.</param>
/// <param name="Glyph">Which of its font's glyphs it is, where it isn't a piece of the sheet.</param>
/// <param name="Shift">
/// How far right of <see cref="X"/> it would be if it could stand within a pixel, for a screen that has pixels finer than the menus': a word's letters are spread
/// evenly over the room it takes in whole ones.
/// </param>
/// <param name="HasOwnColor">Whether its colour is its own, but for how solid it is, and not the text's: a controller button's.</param>
public readonly record struct PlacedGlyph(int X, int Y, int SourceX, int SourceY, int Width, int Height, Rgba Color, int Face = 0, int Glyph = 0, float Shift = 0, bool HasOwnColor = false);

/// <summary>A rectangle on the 320 × 240 screen, right and bottom exclusive, as the original's widgets bound what they draw.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom);

/// <summary>Printed text: its glyphs, and how tall its lines are all together.</summary>
public sealed record TextRun(IReadOnlyList<PlacedGlyph> Glyphs, int Height)
{
    /// <summary>What stands among them that's no character, where it's laid out.</summary>
    public IReadOnlyList<PlacedInset> Insets { get; init; } = [];
}

/// <summary>Something in a text that isn't one of its font's characters, as a button's picture is, by its size.</summary>
public readonly record struct TextInset(int Width, int Height);

/// <summary>Where one is, by its place in what the layout was given (<see cref="TextLayout.With"/>).</summary>
public readonly record struct PlacedInset(int Inset, int X, int Y);

/// <summary>
/// Lays text out in a font as the original's font engine does (<c>Font::PrintMain</c>,
/// <c>GetHeightScaled</c>, <c>GetWidthScaled</c>).
/// </summary>
/// <remarks>
/// Text wraps only at spaces. After a space, if the next word would end past the right edge, the
/// line breaks and the space is dropped. A space at the start of a line takes no room, and a word
/// longer than the line runs past the edge. Lines are the cell's height plus 2 apart. Characters
/// the font has no glyph for are skipped, and so are control characters but the newline, which
/// the original reads garbage for. A mod's font may be an outline, whose characters are laid out alike by their widths in whole pixels, and may have
/// another fill in what it hasn't got, whose lines are in the middle of its own (docs/formats/text.md#a-mods-own-font).
/// </remarks>
public sealed class TextLayout
{
    // Whether its letters' true widths aren't whole, so that a word's are spread over the room it takes.
    private readonly bool _spreads;
    private IReadOnlyList<TextInset> _insets = [];

    /// <summary>The character that stands for a layout's first inset. The next are those after it, which Unicode keeps from being anyone's.</summary>
    private const char FirstInset = '\uFDD0';

    /// <summary>The most insets a layout has.</summary>
    public const int MostInsets = 32;

    /// <summary>The character that a layout given insets has one stand for.</summary>
    public static char Inset(int inset) => (char)(FirstInset + inset);

    /// <summary>
    /// This layout with insets: each is a letter of its word, in the middle of the line. One that's taller than the letters has lines as much further apart.
    /// </summary>
    public TextLayout With(IReadOnlyList<TextInset> insets) => new(Faces) { _insets = insets };

    private TextInset? InsetOf(char c) => c >= FirstInset && c - FirstInset < _insets.Count ? _insets[c - FirstInset] : null;

    /// <summary>How much further apart lines are for the insets.</summary>
    private int Extra(float scaleY)
    {
        var most = 0;
        for (var i = 0; i < _insets.Count; i++)
            most = Math.Max(most, _insets[i].Height);
        return Math.Max(0, most - (int)(Faces[0].Height * scaleY));
    }

    /// <param name="faces">What its characters are drawn from, each filling in for those before it (<see cref="PluginSet.Faces"/>). Lines are as far apart as the first's.</param>
    public TextLayout(IReadOnlyList<FontFace> faces)
    {
        Faces = faces is { Count: > 0 } ? faces : throw new ArgumentException("There's nothing to draw the font's characters from.");
        _spreads = faces.Any(f => f.Outline is not null || f.Scale != 1);
    }

    /// <summary>A layout in a font with a sheet, by itself.</summary>
    public TextLayout(FontRecord font) : this(FontFace.Of(font) is { } face ? [face] : [])
    {
    }

    /// <summary>What the font's characters are drawn from, itself first.</summary>
    public IReadOnlyList<FontFace> Faces { get; }

    /// <summary>The layout of a font by its record.</summary>
    public static TextLayout Of(PluginSet plugins, RecordId font) => new(plugins.Faces(font));

    /// <summary>The layout of a font so many times its size (<see cref="FontFace.At"/>).</summary>
    public static TextLayout Of(PluginSet plugins, RecordId font, float scale) => scale == 1 ? Of(plugins, font) : new([.. plugins.Faces(font).Select(f => f.At(scale))]);

    /// <summary>The layout of the main font, which the game record names (<see cref="GameRecord.MainFont"/>).</summary>
    public static TextLayout Main(PluginSet plugins) => Of(plugins, plugins.Singleton<GameRecord>().MainFont);

    /// <summary>How far apart lines are.</summary>
    public int LineHeight(float scaleY = 1) => (int)(Faces[0].Height * scaleY + Faces[0].Gap) + Extra(scaleY);

    /// <summary>The glyph a character draws, or none if it isn't drawn (<see cref="FontFace.GlyphOf"/>).</summary>
    public int? Glyph(char c) => Find(c)?.Glyph;

    private (int Face, int Glyph)? Find(char c)
    {
        for (var i = 0; i < Faces.Count; i++)
        {
            if (Faces[i].GlyphOf(c) is { } glyph)
                return (i, glyph);
        }
        return null;
    }

    /// <summary>How far a character moves the pen (<c>GetCharWidthScaled</c>).</summary>
    public int Advance(char c, float scaleX = 1) => InsetOf(c) is { } inset ? inset.Width : Find(c) is var (face, glyph) ? (int)(Faces[face].WidthOf(glyph) * scaleX) : 0;

    /// <summary>How wide text is on one line, newlines ignored (<c>GetWidthScaled</c>).</summary>
    public int Width(string text, float scaleX = 1)
    {
        var width = 0;
        foreach (var c in text)
            width += Advance(c, scaleX);
        return width;
    }

    /// <summary>
    /// How tall text is when it starts at <paramref name="x"/> and wraps at <paramref name="right"/>
    /// (<c>GetHeightScaled</c>): its lines times the line height, or 0 if it's empty or has no room.
    /// </summary>
    public int Height(string text, int x, int right, float scaleX = 1, float scaleY = 1) =>
        text.Length == 0 || right <= x ? 0 : Walk(text, x, 0, right, scaleX, scaleY, null) + LineHeight(scaleY);

    /// <summary>What a name cut short ends with (<see cref="Fit"/>).</summary>
    private const string Cut = "...";

    /// <summary>
    /// A name as it fits on one line in <paramref name="width"/>: whole, or cut short to end in "...". The original's lists print a
    /// name too long for its column over the next row; only a mod's names and two of the base game's are.
    /// </summary>
    public string Fit(string text, int width)
    {
        if (Width(text) <= width)
            return text;
        var end = text.Length;
        while (end > 0 && Width(text[..end].TrimEnd() + Cut) > width)
            end--;
        return text[..end].TrimEnd() + Cut;
    }

    /// <summary>
    /// Prints text from <paramref name="x"/>, <paramref name="y"/>, wrapping at the right edge of
    /// <paramref name="bounds"/> and drawing only what's inside them (<c>Font::PrintMain</c>).
    /// </summary>
    /// <param name="color">The text's colour. Controller buttons have their own, with this alpha.</param>
    public TextRun Print(string text, int x, int y, ScreenRect bounds, Rgba color, float scaleX = 1, float scaleY = 1)
    {
        if (bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top)
            return new TextRun([], 0);
        var glyphs = new List<PlacedGlyph>(text.Length);
        List<PlacedInset>? insets = null;
        var lastLine = Walk(text, x, y, bounds.Right, scaleX, scaleY, (c, glyph, penX, penY, shift) =>
        {
            if (Clip(glyph, penX, penY, bounds, scaleX, scaleY) is { } placed)
                {
                var button = ButtonColor(c, Faces[glyph.Face]);
                glyphs.Add(placed with { Color = button is { } own ? own with { A = color.A } : color, Shift = shift, HasOwnColor = button is not null });
            }
        }, (inset, penX, penY) => (insets ??= []).Add(new(inset, penX, penY + (int)Math.Floor((Faces[0].Height * scaleY - _insets[inset].Height) / 2))));
        return new TextRun(glyphs, lastLine + LineHeight(scaleY) - y) { Insets = insets ?? [] };
    }

    /// <summary>
    /// Moves the pen through the text, calling <paramref name="draw"/> for each glyph, and returns the
    /// last line's top.
    /// </summary>
    private int Walk(string text, int x, int y, int right, float scaleX, float scaleY, Action<char, (int Face, int Glyph), int, int, float>? draw,
        Action<int, int, int>? drawInset = null)
    {
        var lineHeight = LineHeight(scaleY);
        // What a line is taller by is over and under its letters.
        var over = (Extra(scaleY) + 1) / 2;
        var penX = x;
        // The word that the pen is in: where it begins, how far its letters would have gone by now, and how much of that they're to go.
        var (word, within, share) = (x, 0f, 1f);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n')
            {
                y += lineHeight;
                penX = x;
            }
            else if (InsetOf(c) is { } inset)
            {
                drawInset?.Invoke(c - FirstInset, penX, y + over);
                penX += inset.Width;
                // The letters after it are spread among themselves.
                if (draw is not null && _spreads)
                    (word, within, share) = (penX, 0, Share(text, i + 1));
            }
            else if (Find(c) is not { } glyph)
            {
            }
            else if (c != ' ')
            {
                if (draw is not null && _spreads && (i == 0 || text[i - 1] is ' ' or '\n'))
                    (word, within, share) = (penX, 0, Share(text, i));
                draw?.Invoke(c, glyph, penX, y + over, _spreads ? word + within * share * scaleX - penX : 0);
                penX += Advance(c, scaleX);
                within += Faces[glyph.Face].TrueWidthOf(glyph.Glyph);
            }
            else if (penX != x)
            {
                penX += Advance(c, scaleX);
                var end = penX;
                for (var j = i + 1; j < text.Length && text[j] is not ' ' and not '\n'; j++)
                    end += Advance(text[j], scaleX);
                if (right < end)
                {
                    y += lineHeight;
                    penX = x;
                }
            }
        }
        return y;
    }

    /// <summary>How much of the width of a word's letters, as they'd be with nothing rounded, it takes in whole pixels.</summary>
    private float Share(string text, int start)
    {
        var (whole, exact) = (0, 0f);
        for (var i = start; i < text.Length && text[i] is not ' ' and not '\n' && InsetOf(text[i]) is null; i++)
        {
            if (Find(text[i]) is not var (face, glyph))
                continue;
            whole += Faces[face].WidthOf(glyph);
            exact += Faces[face].TrueWidthOf(glyph);
        }
        return exact > 0 ? whole / exact : 1;
    }

    /// <summary>
    /// The part of a glyph inside the bounds. The original tests against the unscaled cell, and
    /// scales only how much it cuts off.
    /// </summary>
    private PlacedGlyph? Clip((int Face, int Glyph) of, int x, int y, ScreenRect bounds, float scaleX, float scaleY)
    {
        var (face, glyph) = (Faces[of.Face], of.Glyph);
        var width = face.WidthOf(glyph);
        var height = face.Height;
        y += (Faces[0].Height - height) / 2;
        if (y + height <= bounds.Top || bounds.Bottom <= y)
            return null;

        var left = x < bounds.Left ? (int)((bounds.Left - x) / scaleX) : 0;
        var cutRight = bounds.Right < x + width ? (int)((x + width - bounds.Right) / scaleX) : 0;
        var top = y < bounds.Top ? (int)((bounds.Top - y) / scaleY) : 0;
        var cutBottom = bounds.Bottom < y + height ? (int)((y + height - bounds.Bottom) / scaleY) : 0;
        if (left >= width - cutRight || top >= height - cutBottom)
            return null;

        var isSheets = face is { Sheet: not null, Scale: 1 };
        var (sourceX, sourceY) = isSheets && face.Sheet is { } sheet ? (glyph / sheet.Rows * sheet.CellWidth, glyph % sheet.Rows * sheet.CellHeight) : (0, 0);
        return new PlacedGlyph(x + left, y + top, sourceX + left, sourceY + top, width - cutRight - left, height - cutBottom - top, default, of.Face, isSheets ? 0 : glyph);
    }

    private static Rgba? ButtonColor(char c, FontFace face) =>
        c > '~' && face.Sheet?.ButtonColors?.TryGetValue(c.ToString(), out var button) == true ? button : null;
}
