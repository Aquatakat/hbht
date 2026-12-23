using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// A line's text as it's typed: what a keyboard has no key for, the pictures of the controller's buttons, is a word in braces, as the player's name is in the records. What's typed is turned
/// into the record's characters (docs/formats/text.md), and back.
/// </summary>
public static class ScriptText
{
    /// <summary>What can be put in a text, as it's typed, with what it stands for.</summary>
    public static IReadOnlyList<(string Typed, string Says, char? Is)> Marks { get; } =
    [
        ("{player}", "The name of whoever leads the party", null),
        .. Who.Tokens.Select(t => (t.Token, $"The name of {FieldWords.Mid(Who.NameOf(t.Who))}", (char?)null)),
        ("{A}", "The A button", '\u007F'), ("{B}", "The B button", '\u0080'), ("{C-left}", "The C-left button", '\u0081'), ("{C-right}", "The C-right button", '\u0082'),
        ("{C-up}", "The C-up button", '\u0083'), ("{C-down}", "The C-down button", '\u0084'), ("{Start}", "The Start button", '\u0085'), ("{D-pad}", "The D-pad", '\u0086'),
        ("{Z}", "The Z trigger", '\u0087'), ("{L}", "The L shoulder button", '\u0088'), ("{R}", "The R shoulder button", '\u0089'),
    ];

    /// <summary>A text without what stands for someone's name in it.</summary>
    public static string WithoutNames(string text) => text.Contains('{', StringComparison.Ordinal) ? Marks.Where(m => m.Is is null).Aggregate(text, (t, m) => t.Replace(m.Typed, "", StringComparison.Ordinal)) : text;

    /// <summary>A record's text as it's typed.</summary>
    public static string Typed(string text) => text.Any(c => c is >= '\u007F' and <= '\u0089') ? Marks.Where(m => m.Is is not null).Aggregate(text, (t, m) => t.Replace(m.Is!.Value.ToString(), m.Typed, StringComparison.Ordinal)) : text;

    /// <summary>What's typed as the record has it, in what the game's font has (<see cref="GameText.Plain"/>).</summary>
    public static string Read(string typed) => GameText.Plain(typed.Contains('{', StringComparison.Ordinal) ? Marks.Where(m => m.Is is not null).Aggregate(typed, (t, m) => t.Replace(m.Typed, m.Is!.Value.ToString(), StringComparison.Ordinal)) : typed);
}
