using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What a font asks of its fields together, so that its text can be drawn and measured (docs/formats/text.md#a-mods-own-font).</summary>
internal static class FontRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set)
    {
        if (record is not FontRecord font)
            yield break;
        for (var (at, seen) = (font.Fallback, new HashSet<RecordId> { font.Id }); at is { } next; at = set.TryGet<FontRecord>(next)?.Fallback)
        {
            if (seen.Add(next))
                continue;
            // Only what's in the ring: one that leads to it is right to.
            if (next == font.Id)
                yield return ("fallback", next == font.Fallback ? "A font can't fill in for itself." : $"{font.Fallback} comes back to this one for what it hasn't got, so neither fills in for the other.");
            break;
        }
        if (font is { Sheet: not null, Outline: not null })
        {
            yield return ("outline", "A font is drawn from its sheet or from an outline, not both: take one out.");
            yield break;
        }
        if (font.Outline is { } outline)
        {
            foreach (var problem in OfOutline(outline))
                yield return problem;
            yield break;
        }
        if (font.Sheet is not { } sheet)
        {
            yield return ("sheet", "A font needs a sheet, the picture its characters are drawn from, and where each is on it, or an outline: a TTF or an OTF.");
            yield break;
        }
        foreach (var (field, value) in new[] { ("rows", sheet.Rows), ("columns", sheet.Columns), ("cellWidth", sheet.CellWidth), ("cellHeight", sheet.CellHeight) })
        {
            if (value < 1)
                yield return ($"sheet.{field}", "It's at least 1.");
        }
        if (sheet is not { Rows: > 0, Columns: > 0, CellWidth: > 0, CellHeight: > 0 })
            yield break;

        long cells = (long)sheet.Rows * sheet.Columns, width = (long)sheet.Columns * sheet.CellWidth, height = (long)sheet.Rows * sheet.CellHeight;
        if (set.ImageSize(sheet.Image) is { Width: > 0 } size && (size.Width < width || size.Height < height))
            yield return ("sheet.image", $"The picture is {size.Width} × {size.Height} pixels, too small for its cells: {sheet.Columns} across by {sheet.Rows} down, each {sheet.CellWidth} × {sheet.CellHeight}, take {width} × {height}.");
        if (sheet.Widths.Count > cells)
            yield return ("sheet.widths", $"There are {sheet.Widths.Count} widths, and only {cells} cells for glyphs to be in.");
        for (var i = 0; i < sheet.Widths.Count; i++)
        {
            if (sheet.Widths[i] < 0 || sheet.Widths[i] > sheet.CellWidth)
                yield return ($"sheet.widths[{i}]", $"A glyph is from 0 to {sheet.CellWidth} pixels wide, as its cell is.");
        }

        if (sheet.Glyphs.Count == 0)
            yield return ("sheet.glyphs", "No character has a glyph, so nothing written in the font would show.");
        foreach (var (character, glyph) in sheet.Glyphs)
        {
            if (Unfit(character) is { } problem)
                yield return ($"sheet.glyphs.{character}", problem);
            else if (glyph < 0 || glyph >= sheet.Widths.Count)
                yield return ($"sheet.glyphs.{character}", $"{Named(character)} has glyph {glyph}, which isn't there: there are {sheet.Widths.Count} widths, so glyphs go from 0 to {sheet.Widths.Count - 1}.");
        }
        foreach (var character in sheet.ButtonColors?.Keys ?? [])
        {
            if (Unfit(character) is { } problem)
                yield return ($"sheet.buttonColors.{character}", problem);
            else if (character[0] <= '~')
                yield return ($"sheet.buttonColors.{character}", "Only a character past the plain keyboard's, as the controller's buttons are, has a colour of its own.");
        }
    }

    private static IEnumerable<(string, string)> OfOutline(FontOutline outline)
    {
        if (outline.Size is < 1 or > FontOutline.Most)
            yield return ("outline.size", $"It's from 1 to {FontOutline.Most} of the menus' pixels.");
        if (outline.LineHeight is <= FontFace.LineGap or > FontOutline.Most)
            yield return ("outline.lineHeight", $"It's from {FontFace.LineGap + 1} to {FontOutline.Most} of the menus' pixels.");
        if (outline.Baseline is < 0 or > FontOutline.Most)
            yield return ("outline.baseline", $"It's from 0 to {FontOutline.Most} of the menus' pixels.");
    }

    /// <summary>A character as it can be read: the controller's buttons, which nothing else shows, by their codes.</summary>
    private static string Named(string character) => char.IsControl(character[0]) ? $"\\u{(int)character[0]:X4}" : character;

    /// <summary>What's wrong with a character's key, or null. Text is read a UTF-16 unit at a time, so an emoji, say, which is two, can't have a glyph.</summary>
    private static string? Unfit(string character) => character switch
    {
        [var c] when c < ' ' => "A new line or another control character isn't drawn, so it has no glyph.",
        [var c] when !char.IsSurrogate(c) => null,
        [var high, var low] when char.IsSurrogatePair(high, low) => $"The game can't draw {character}: it's one of the characters, emoji among them, that text holds as two.",
        _ => "It's one character.",
    };
}
