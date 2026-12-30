using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// A font record's own characters as text is measured by them, from its picture or its outline: which glyph each draws and how wide it is. A text's font is one
/// or more, each filling in for those before it (<see cref="PluginSet.Faces"/>).
/// </summary>
public sealed class FontFace
{
    /// <summary>How much further apart lines are than a character is tall.</summary>
    public const int LineGap = 2;

    private FontFace(FontRecord record, FontSheet? sheet, FontOutline? outline, OutlineFont? file, string? path)
    {
        (Record, Sheet, Outline, File, Path) = (record, sheet, outline, file, path);
        Height = sheet?.CellHeight ?? Math.Max(outline!.LineHeight - LineGap, 1);
        if (outline is not null)
            Baseline = outline.Baseline ?? BaselineOf(file!, outline.Size, Height);
    }

    public FontRecord Record { get; }

    /// <summary>Its picture, for a font that's drawn from one, and none for an outline's.</summary>
    public FontSheet? Sheet { get; }

    public FontOutline? Outline { get; }

    /// <summary>What an outline's file has.</summary>
    public OutlineFont? File { get; }

    /// <summary>Where an outline's file is.</summary>
    public string? Path { get; }

    /// <summary>How tall a character's place is, in the menus' pixels.</summary>
    public int Height { get; }

    /// <summary>How far under the top of its place an outline's letters stand.</summary>
    public int Baseline { get; }

    /// <summary>A record's own characters, or null where it has nothing that can be drawn.</summary>
    /// <param name="find">Finds an outline's file.</param>
    public static FontFace? Of(FontRecord font, Func<RecordId, string?>? find = null)
    {
        if (font.Sheet is { } sheet)
            return new FontFace(font, sheet, null, null, null);
        return font.Outline is { } outline && find?.Invoke(outline.File) is { } path && OutlineFont.Load(path) is { } file ? new FontFace(font, null, outline, file, path) : null;
    }

    /// <summary>Whether a text in these draws a character: it leaves out those that none of them has anything for, and takes no room for them.</summary>
    public static bool Draws(IReadOnlyList<FontFace> faces, char c)
    {
        foreach (var face in faces)
        {
            if (face.GlyphOf(c) is not null)
                return true;
        }
        return false;
    }

    /// <summary>The glyph a character draws, or null if it has none for it.</summary>
    public int? GlyphOf(char c) => Sheet is { } sheet ? sheet.GlyphOf(c) : Outline!.Without?.Contains(c) == true ? null : File!.GlyphOf(c);

    /// <summary>How far a glyph moves the pen, in whole pixels.</summary>
    public int WidthOf(int glyph) => Sheet is { } sheet ? sheet.Widths[glyph] : (int)((2L * File!.WidthOf(glyph) * Outline!.Size + File.Em) / (2 * File.Em));

    /// <summary>How far a glyph would move the pen if it could stop within a pixel.</summary>
    public float TrueWidthOf(int glyph) => Sheet is { } sheet ? sheet.Widths[glyph] : (float)File!.WidthOf(glyph) * Outline!.Size / File.Em;

    /// <summary>Where an outline's letters stand in a place so tall where the record doesn't say: with as much room over the tallest as under the lowest.</summary>
    public static int BaselineOf(OutlineFont file, int size, int height) =>
        (int)MathF.Round((height + (float)(file.Ascent - file.Descent) * size / file.Em) / 2, MidpointRounding.AwayFromZero);

    /// <summary>The largest size at which an outline's characters are about as tall as a place.</summary>
    public static int SizeFor(OutlineFont file, int height) => Math.Max((int)MathF.Round((float)height * file.Em / (file.Ascent + file.Descent), MidpointRounding.AwayFromZero), 1);
}
