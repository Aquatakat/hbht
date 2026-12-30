using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Text for the game's font, which has the letters, figures and marks of a plain keyboard and draws nothing for any other character.</summary>
public static class GameText
{
    /// <summary>Text with the marks that word processors and phones put in as the font has them: curly quotes, dashes, the ellipsis and the spaces that don't break.</summary>
    public static string Plain(string text)
    {
        if (System.Text.Ascii.IsValid(text))
            return text;
        var plain = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            _ = c switch
            {
                '\u2018' or '\u2019' or '\u201A' or '\u201B' or '\u2032' => plain.Append('\''),
                '\u201C' or '\u201D' or '\u201E' or '\u201F' or '\u2033' => plain.Append('"'),
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2212' => plain.Append('-'),
                '\u2014' or '\u2015' => plain.Append("--"),
                '\u2026' => plain.Append("..."),
                '\u00A0' or '\u2009' or '\u202F' => plain.Append(' '),
                _ => plain.Append(c),
            };
        }
        return plain.ToString();
    }

    /// <summary>What the game leaves out of a text as its font has nothing for it, in words, or null where it shows it all.</summary>
    public static string? Unshown(PluginSet plugins, string text)
    {
        if (System.Text.Ascii.IsValid(text) || plugins.TrySingleton<GameRecord>() is not { } game || plugins.TryGet<FontRecord>(game.MainFont) is not { Sheet: not null } font)
            return null;
        var missing = text.Where(c => c >= ' ' && !font.Has(c)).Distinct().ToList();
        return missing.Count == 0 ? null : $"The game's font has no {string.Join(", ", missing)}, so {(missing.Count == 1 ? "it's" : "they're")} left out.";
    }
}
