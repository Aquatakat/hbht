namespace HBHT.Plugins.Records;

/// <summary>
/// A font: the letters, figures and marks text is drawn with. The game record names the two the menus are written in
/// (<see cref="GameRecord.MainFont"/>, <see cref="GameRecord.SlimFont"/>), the base game's <c>aidyn:font/0</c> and <c>aidyn:font/1</c>.
/// </summary>
/// <param name="Label">What it's called, for tools.</param>
/// <param name="Sheet">Its characters as a picture of them. A font has this or an outline, and not both.</param>
/// <param name="Outline">Its characters as the outlines of a TTF or an OTF. A font has this or a sheet, and not both.</param>
/// <param name="Fallback">
/// The font that draws the characters this one has nothing for, such as the controller's buttons, which only <c>aidyn:font/0</c> has. With none
/// they're left out.
/// </param>
public sealed record FontRecord(RecordId Id, string? Label = null, FontSheet? Sheet = null, FontOutline? Outline = null,
    [property: RefersTo(RecordTypes.Font)] RecordId? Fallback = null);

/// <summary>A font's characters as outlines, from a TTF or an OTF (docs/formats/text.md#a-font-from-a-ttf-or-an-otf).</summary>
/// <param name="File">The TTF or OTF.</param>
/// <param name="Size">
/// How large it's drawn, in the menus' pixels, as a font's size is given anywhere: its capitals are about seven tenths of it. A font made of pixels has a size it was drawn
/// for, often 8 or 16, and is clean only at that.
/// </param>
/// <param name="LineHeight">How far apart lines of text are, in the menus' pixels. The game's fonts' are 11, which the menus' lists are laid out for.</param>
/// <param name="Baseline">How far under the top of its line a letter stands, in the menus' pixels. With none it's put in the middle, by how tall the font says it is. The game's fonts' is 7.</param>
/// <param name="Smooth">Whether its edges are smoothed on the menus' own pixels. Off, each pixel is either the letter or not, as in the game's fonts. A menu drawn at the screen's own resolution is always smooth.</param>
/// <param name="Without">
/// Characters it isn't to draw, for the <c>fallback</c> to. The game's fonts have signs in place of <c>&lt;&gt;|^_\`~</c>, a skull and a heart among them, that the menus use.
/// </param>
public sealed record FontOutline(
    [property: RefersTo(RecordTypes.Typeface)] RecordId File,
    int Size,
    int LineHeight,
    int? Baseline = null,
    bool Smooth = false,
    string? Without = null)
{
    /// <summary>The largest a size or a line's height may be.</summary>
    public const int Most = 100;
}

/// <summary>
/// A font's characters as a picture: a sheet of cells, one a glyph, with how wide each glyph is and which character draws which
/// (<c>font_face</c>, <c>Font::SetupBorg8</c>, <c>struct_unk_.textIndexies</c>).
/// </summary>
/// <remarks>
/// The sheet is <see cref="Columns"/> × <see cref="Rows"/> cells, filled a column at a time: glyph
/// <c>g</c> is the cell in column <c>g / Rows</c> and row <c>g % Rows</c>. A glyph is drawn from its
/// cell's left edge, <see cref="Widths"/> wide and a whole cell tall, and the next character starts
/// where it ends. The original measures the widths from the sheet as it loads it; the importer
/// measures them the same way, so a mod that redraws the sheet sets them too.
/// </remarks>
/// <param name="Image">The picture: white glyphs, with nothing behind them. The text's colour multiplies it, alpha too.</param>
/// <param name="Rows">How many cells high the sheet is.</param>
/// <param name="Columns">How many cells wide the sheet is.</param>
/// <param name="CellWidth">A cell's width in pixels.</param>
/// <param name="CellHeight">A cell's height in pixels, which a glyph's is. Lines of text are this and 2 more apart.</param>
/// <param name="Widths">Each glyph's width in pixels, in order: down the first column of cells, then the next. At most a cell's.</param>
/// <param name="Glyphs">
/// Which glyph each character draws, counted from 0, keyed by the character. A character that isn't here isn't
/// drawn and takes no room, as <c>#</c>, <c>[</c> and <c>]</c> in the original.
/// </param>
/// <param name="ButtonColors">
/// The characters drawn in their own colour in place of the text's, which are the controller
/// buttons (<c>extraFontColors</c>). The text's alpha still applies.
/// </param>
public sealed record FontSheet(
    [property: RefersTo(RecordTypes.Image)] RecordId Image,
    int Rows,
    int Columns,
    int CellWidth,
    int CellHeight,
    IReadOnlyList<int> Widths,
    IReadOnlyDictionary<string, int> Glyphs,
    IReadOnlyDictionary<string, Rgba>? ButtonColors = null)
{
    /// <summary>The glyph a character draws, or null if it isn't drawn. A glyph with no width isn't drawn either, nor a control character.</summary>
    public int? GlyphOf(char c) => c >= ' ' && Glyphs.TryGetValue(c.ToString(), out var glyph) && glyph >= 0 && glyph < Widths.Count ? glyph : null;
}

/// <summary>
/// One of the game's string tables (<c>RomString::Load</c>), numbered in the order they sit in the ROM,
/// such as <c>aidyn:strings/5</c>, the menus' text. The engine reads its own tables by their IDs (<see cref="Common"/>, <see cref="Combat"/>)
/// and picks lines by position, so a mod changes what they say by patching them, and a table of its own is read only where a record names it.
/// </summary>
/// <remarks>
/// Lines hold <c>\n</c> as a newline and <c>\xHH</c> as that character, as the game turns them when it
/// loads the table. <c>%s</c> and <c>%d</c> are for the engine to fill in.
/// </remarks>
/// <param name="Key">What the table is for, such as <c>Common</c>: a label, which nothing finds it by.</param>
/// <param name="Lines">The table's lines, by position.</param>
public sealed record StringsRecord(RecordId Id, string Key, IReadOnlyList<string> Lines)
{
    /// <summary>The menus' and the rest of the UI's text.</summary>
    public static readonly RecordId Common = RecordId.Decimal(RecordTypes.Strings, 5);

    /// <summary>The battle's text.</summary>
    public static readonly RecordId Combat = RecordId.Decimal(RecordTypes.Strings, 8);
}
