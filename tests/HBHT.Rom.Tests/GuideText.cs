using System.Text.RegularExpressions;

namespace HBHT.Rom.Tests;

/// <summary>The modders' guides, docs/modding.md and docs/modding-menus.md, whose examples the tests load as they have them.</summary>
internal static partial class GuideText
{
    /// <summary>What's under a heading of either guide, up to the next heading.</summary>
    public static string Section(string heading)
    {
        var found = new[] { "modding.md", "modding-menus.md" }.SelectMany(f => Heading().Split(Whole(f)).Where(s => s.StartsWith(heading + "\n", StringComparison.Ordinal))).ToList();
        return Assert.Single(found)[(heading.Length + 1)..];
    }

    public static string Whole(string file) => File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", file)).ReplaceLineEndings("\n");

    /// <summary>An example under a heading, by its place among those there in its language, from 0.</summary>
    public static string Example(string heading, int number = 0, string language = "jsonc") => Examples(Section(heading), language)[number];

    public static List<string> Examples(string text, string language = "jsonc") =>
        [.. Block().Matches(text).Where(m => m.Groups[1].Value == language).Select(m => m.Groups[2].Value)];

    // A # in an example begins no heading, as only a comment in a shell's could, and none has one.
    [GeneratedRegex("^#+ ", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("```(\\w*)\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Block();
}
