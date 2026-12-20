namespace HBHT.Plugins.Forms;

/// <summary>What a Lua file's editor does by itself as keys are pressed: a new line's place and the <c>end</c> that goes with what's opened, a closing word's place, and putting lines in a comment.</summary>
public static class LuaTyping
{
    /// <summary>How far in each step goes: as the file's first line that goes in does, or two spaces.</summary>
    public static string StepOf(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var blank = line[..^line.TrimStart(' ', '\t').Length];
            if (blank.Length > 0 && blank.Length < line.TrimEnd().Length && !line.AsSpan(blank.Length).StartsWith("--"))
                return blank[0] == '\t' ? "\t" : blank.Length > 8 ? "  " : blank;
        }
        return "  ";
    }

    private static string BlankAt(LuaSource source, int at)
    {
        var (start, end) = (source.LineStart(at), source.LineStart(at));
        while (end < source.Text.Length && source.Text[end] is ' ' or '\t')
            end++;
        return source.Text[start..end];
    }

    /// <summary>
    /// What Enter writes at a place: a new line as far in as this one, or a step further after what opens a block, whose <c>end</c> goes under it where the file lacks one.
    /// </summary>
    /// <returns>What's written, and how far into that the caret goes.</returns>
    public static (string Inserts, int Caret) Enter(string text, int at)
    {
        var source = LuaSource.Of(text);
        var blank = BlankAt(source, at);
        // In the line's own blank, what's after goes down as it is.
        if (at <= source.LineStart(at) + blank.Length)
            return ("\n" + text[source.LineStart(at)..at], at - source.LineStart(at) + 1);
        var last = source.All.LastOrDefault(t => t.End <= at);
        var isInside = source.All.Any(t => t.Start < at && t.End > at);
        if (isInside || last.Start < source.LineStart(at) || !Opens(source, last, out var closer))
            return ("\n" + blank, blank.Length + 1);
        var inner = "\n" + blank + StepOf(text);
        // What closes a bracket goes on a line of its own.
        if (last.Value is "{" or "(" && at < text.Length && text[at] == (last.Value == "{" ? '}' : ')'))
            return ($"{inner}\n{blank}", inner.Length);
        var rest = text.AsSpan(at);
        var isLast = (rest.IndexOf('\n') is >= 0 and var end ? rest[..end] : rest).IsWhiteSpace();
        return closer.Length > 0 && isLast && Lacks(source, closer) ? ($"{inner}\n{blank}{closer}", inner.Length) : (inner, inner.Length);
    }

    /// <summary>Whether a word opens a block for the line after it, and what closes that: nothing to write for one that's closed by what's there already, such as an else's.</summary>
    private static bool Opens(LuaSource source, LuaToken last, out string closer)
    {
        closer = last.Value switch { "then" or "do" => "end", "repeat" => "until", _ => "" };
        if (last.Kind == LuaTokenKind.Keyword && last.Value is "then" or "do" or "else" or "repeat" || last.Is("{") || last.Is("("))
            return last.Kind is LuaTokenKind.Keyword or LuaTokenKind.Symbol;
        if (!last.Is(")") || !source.Functions.Any(f => f.BodyAt == last.End))
            return false;
        closer = "end";
        return true;
    }

    /// <summary>Whether there's more opened in the file than its closing words close.</summary>
    private static bool Lacks(LuaSource source, string closer)
    {
        if (closer == "until")
            return source.Tokens.Count(t => t.Is("repeat")) > source.Tokens.Count(t => t.Is("until"));
        // A loop's do is the loop's own.
        var opened = source.Tokens.Count(t => t.Is("function") || t.Is("if") || t.Is("do"));
        return opened > source.Tokens.Count(t => t.Is("end"));
    }

    /// <summary>
    /// How far in a line that starts with a closing word is to be, that of the line it closes, as the word's last letter is typed; null for any other, which stays where it is.
    /// </summary>
    /// <param name="at">Where the word ends.</param>
    public static string? Closing(string text, int at)
    {
        var source = LuaSource.Of(text);
        var word = source.Tokens.LastOrDefault(t => t.End == at);
        if (!(word.Is("end") || word.Is("else") || word.Is("elseif") || word.Is("until") || word.Is("}")) || source.LineStart(at) + BlankAt(source, at).Length != word.Start)
            return null;
        var open = new Stack<LuaToken>();
        var loop = false;
        foreach (var token in source.Tokens.TakeWhile(t => t.Start < word.Start))
        {
            if (token.Is("do") && loop)
            {
                loop = false;
                continue;
            }
            if (token.Is("for") || token.Is("while"))
                loop = true;
            if (token.Is("function") || token.Is("if") || token.Is("for") || token.Is("while") || token.Is("do") || token.Is("repeat") || token.Is("{"))
                open.Push(token);
            else if (token.Is("end") || token.Is("until") || token.Is("}"))
                open.TryPop(out _);
        }
        return open.TryPeek(out var closes) ? BlankAt(source, closes.Start) : null;
    }

    /// <summary>Puts lines in a comment, or takes them out where they all are in one. Lines with nothing in them are left alone.</summary>
    public static IReadOnlyList<string> Comment(IReadOnlyList<string> lines)
    {
        var said = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (said.Count == 0)
            return lines;
        if (said.TrueForAll(l => l.TrimStart().StartsWith("--", StringComparison.Ordinal)))
        {
            return [.. lines.Select(l =>
            {
                var at = l.IndexOf("--", StringComparison.Ordinal);
                return string.IsNullOrWhiteSpace(l) ? l : l[..at] + (l.AsSpan(at + 2).StartsWith(" ") ? l[(at + 3)..] : l[(at + 2)..]);
            })];
        }
        var into = said.Min(l => l.Length - l.TrimStart().Length);
        return [.. lines.Select(l => string.IsNullOrWhiteSpace(l) ? l : $"{l[..into]}-- {l[into..]}")];
    }
}
