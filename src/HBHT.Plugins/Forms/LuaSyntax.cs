using System.Globalization;
using System.Text.RegularExpressions;
using Lua;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What keeps a Lua file from compiling, as the interpreter that the game has finds it, in a writer's words and where it's to be put right. The interpreter stops at the first thing it can't take,
/// so there's one at a time, and often it's some way past what's wrong: an <c>if</c> with no <c>end</c> comes out as a function with none.
/// </summary>
public static partial class LuaSyntax
{
    /// <summary>What's wrong, or null for a file that compiles.</summary>
    public static (int Start, int End, string Message)? Wrong(LuaSource source)
    {
        string said;
        try
        {
            LuaFiles.Compile(source.Text, "file");
            return null;
        }
        catch (Exception e) when (e is LuaCompileException or LuaParseException)
        {
            said = LuaFiles.Message(e);
        }
        if (Said().Match(said) is not { Success: true } message)
            return (source.Text.Length, source.Text.Length, said);
        var (line, what) = (int.Parse(message.Groups[1].Value, CultureInfo.InvariantCulture), message.Groups[2].Value);
        var near = message.Groups[3].Value;
        var at = Near(source, line, near);
        var word = at is { } there ? Shown(there) : "the end of the file";
        var here = at is { } token ? (token.Start, token.End) : EndOf(source);

        if (at is { } foreign && Foreign(source, foreign) is { } other)
            return (here.Item1, here.Item2, other);
        if (Closing().Match(what) is { Success: true } closing)
        {
            var (closer, opener, on) = (closing.Groups[1].Value, closing.Groups[2].Value, closing.Groups[3].Success ? int.Parse(closing.Groups[3].Value, CultureInfo.InvariantCulture) : line);
            if (closer is "end" or "until")
                return Unclosed(source, opener, on, closer);
            var open = source.Tokens.LastOrDefault(t => t.Is(opener) && source.LineOf(t.Start) == on && t.Start < here.Item1);
            return (open.Value is null ? here : on == line ? here : (open.Start, open.End)) is var (start, end)
                ? (start, end, $"This {opener} isn't closed: there's to be a {closer} before {word}{(on == line ? "" : $" on line {line}")}.") : default;
        }
        if (Expected().Match(what) is { Success: true } expected)
        {
            var wanted = expected.Groups[1].Value;
            return (here.Item1, here.Item2, (wanted, at?.Value) switch
            {
                ("then" or "do", "=") => "A single = sets something. To ask whether two things are the same, write ==.",
                ("end", _) when IsAfterReturn(source, here.Item1) => "Nothing can come after a return but the end of what it's in.",
                ("end", _) => $"There's to be an end before {word}.",
                _ => $"There's to be {(wanted is "until" or "in" ? "an" : "a")} {wanted} here, before {word}.",
            });
        }
        return (here.Item1, here.Item2, what switch
        {
            "unfinished string" => $"This text isn't closed: it needs another {Quote(source, line, ref here)} at its end.",
            "unfinished long string" => "This long text is never closed, with ]].",
            "unfinished long comment" => "This long comment is never closed, with ]].",
            "<name> expected" or "<name> or '...' expected" => at is { Kind: LuaTokenKind.Keyword } ? $"{word} is a word of Lua's, so nothing can be called that." : $"There's to be a name here, before {word}.",
            "<eof> expected" when at?.Kind == LuaTokenKind.Keyword => $"This {word} is one too many: everything above it is closed.",
            "<eof> expected" => "Nothing can come after the file's return.",
            "function arguments expected" => "A : calls something a text or a table can do, so there's to be a ( after its name. For a field, write a dot.",
            "malformed number" => "This isn't a number.",
            "invalid escape sequence" => $"{near.Trim('\'')} means nothing in a text. For a \\ itself, write \\\\.",
            "cannot use '...' outside a vararg function" => "There's only a ... to use in a function whose arguments end in one.",
            "unexpected symbol" when at is { Value: ")" or "]" or "}" } closer && IsExtra(source, closer) => $"This {word} closes nothing.",
            "unexpected symbol" => at is null ? "The file ends where there's still something to come." : $"There's something missing before {word}: a value was to come here.",
            "syntax error" when at?.Is("==") == true => "This asks whether two things are the same and does nothing with it. To set something, write a single =.",
            "syntax error" => "This isn't something to do: a line calls a function, with its brackets, or sets something with =.",
            _ when what.Contains("not inside a loop", StringComparison.Ordinal) => "There's no loop here to break out of.",
            _ when what.Contains("no visible label", StringComparison.Ordinal) => "There's no such place here for a goto to go to.",
            _ => $"{char.ToUpperInvariant(what[0])}{what[1..]}{(near.Length == 0 ? "" : $", near {word}")}.",
        });
    }

    // sample/lua/a.lua:3: what's wrong near 'word'
    [GeneratedRegex(@"^.*?:(\d+): (.*?)(?: near (.+))?$", RegexOptions.Singleline)]
    private static partial Regex Said();

    [GeneratedRegex(@"^'(.+?)' expected \(to close '(.+?)' at line (\d+)\)$")]
    private static partial Regex Closing();

    [GeneratedRegex(@"^'(.+?)' expected$")]
    private static partial Regex Expected();

    /// <summary>Whether everything a closing bracket could close is closed already.</summary>
    private static bool IsExtra(LuaSource source, LuaToken closer)
    {
        if (closer.Value is not (")" or "]" or "}"))
            return false;
        var opener = closer.Value switch { ")" => "(", "]" => "[", _ => "{" };
        return source.Tokens.Count(t => t.Start < closer.Start && t.Is(opener)) <= source.Tokens.Count(t => t.Start < closer.Start && t.Is(closer.Value));
    }

    private static string Shown(LuaToken token) => token.Kind == LuaTokenKind.String ? "this text" : token.Value;

    private static (int, int) EndOf(LuaSource source) => source.Tokens.Count > 0 ? (source.Tokens[^1].Start, source.Tokens[^1].End) : (0, source.Text.Length);

    /// <summary>The word a message is about, on its line or just before; null for the file's end.</summary>
    private static LuaToken? Near(LuaSource source, int line, string near)
    {
        if (near is "<eof>" or "")
            return near.Length > 0 ? null : source.Tokens.Cast<LuaToken?>().FirstOrDefault(t => source.LineOf(t!.Value.Start) == line);
        // It's quoted as it's written, with what led to it where it's a text.
        var word = near.Length > 2 && near[0] == '\'' && near[^1] == '\'' ? near[1..^1].Trim() : near;
        var on = source.Tokens.Where(t => source.LineOf(t.Start) == line).ToList();
        var same = on.Where(t => source.Text[t.Start..t.End] is var text && (text == word || t.Kind == LuaTokenKind.String && (t.IsOpen || text.StartsWith(word, StringComparison.Ordinal)))).ToList();
        // Only the line's known, so of several closing brackets it's the one that closes nothing, or comes where a value was to.
        if (same.Count > 1 && word is ")" or "]" or "}")
            same = [.. same.OrderBy(t => IsExtra(source, t) ? 0 : source.Tokens.LastOrDefault(b => b.End <= t.Start) is { Kind: LuaTokenKind.Symbol, Value: not (")" or "]" or "}" or "(" or "[" or "{" or "...") } ? 1 : 2).ThenBy(t => t.Start)];
        if (same.Count > 0)
            return same[0];
        return on.Where(t => source.Text[t.Start..t.End].Contains(word, StringComparison.Ordinal) || t.Kind == LuaTokenKind.Unknown).Concat(on.TakeLast(1)).Cast<LuaToken?>().FirstOrDefault();
    }

    private static string Quote(LuaSource source, int line, ref (int, int) here)
    {
        if (source.Tokens.FirstOrDefault(t => t is { Kind: LuaTokenKind.String, IsOpen: true, IsLong: false } && source.LineOf(t.Start) == line) is { Value: not null } open)
            here = (open.Start, open.End);
        return source.Text.Length > here.Item1 && source.Text[here.Item1] is '"' or '\'' ? source.Text[here.Item1].ToString() : "quote";
    }

    private static bool IsAfterReturn(LuaSource source, int at) =>
        source.Tokens.LastOrDefault(t => t.Start < at && t.Kind == LuaTokenKind.Keyword) is { Value: "return" };

    /// <summary>Which of the things that are open lacks its <c>end</c>: where one's under something its size doesn't match, it's the one above.</summary>
    private static (int, int, string) Unclosed(LuaSource source, string opener, int on, string closer)
    {
        var open = new Stack<LuaToken>();
        foreach (var token in source.Tokens)
        {
            if (token.Is("function") || token.Is("if") || token.Is("for") || token.Is("while") || token.Is("repeat") || token.Is("do") && !(open.TryPeek(out var loop) && (loop.Is("for") || loop.Is("while")) && IsItsDo(source, loop, token)))
            {
                open.Push(token);
                continue;
            }
            if (!token.Is("end") && !token.Is("until") || !open.TryPop(out var closes))
                continue;
            if (source.LineOf(closes.Start) != source.LineOf(token.Start) && Indent(source, closes.Start) > Indent(source, token.Start) && token.Start == source.LineStart(token.Start) + Indent(source, token.Start))
                return (closes.Start, closes.End, $"This {closes.Value} has no end of its own: the one on line {source.LineOf(token.Start)} goes with it, and leaves what that was for without.");
        }
        var found = open.Where(t => t.Value == opener && source.LineOf(t.Start) == on).Concat(open).FirstOrDefault();
        return found.Value is null ? (0, 0, $"There's a {opener} on line {on} with no {closer}.") : (found.Start, found.End, $"This {opener} has no {closer}.");
    }

    /// <summary>Whether a <c>do</c> is the one a loop starts with, with no other between.</summary>
    private static bool IsItsDo(LuaSource source, LuaToken loop, LuaToken token) => !source.Tokens.Any(t => t.Start > loop.Start && t.Start < token.Start && t.Is("do"));

    private static int Indent(LuaSource source, int at)
    {
        var start = source.LineStart(at);
        var n = 0;
        while (start + n < source.Text.Length && source.Text[start + n] is ' ' or '\t')
            n++;
        return n;
    }

    /// <summary>What to write for something other languages have, or null for what isn't such.</summary>
    private static string? Foreign(LuaSource source, LuaToken token)
    {
        var (before, after) = (token.Start > 0 ? source.Text[token.Start - 1] : ' ', token.End < source.Text.Length ? source.Text[token.End] : ' ');
        return token.Value switch
        {
            "!" => after == '=' ? "Lua has no !=. Where two things aren't the same it's ~=." : "Lua has no !. For what isn't so, write not.",
            "&" or "|" => $"Lua has no {token.Value}. Write {(token.Value == "&" ? "and" : "or")}.",
            "/" when before == '/' || after == '/' => "Lua has no //. To round down, write math.floor(a / b), and a comment starts with --.",
            "+" or "-" or "*" or "/" or ".." when after == '=' => $"Lua has no {token.Value}=. Say it whole: x = x {token.Value} 1.",
            "=" when before is '=' or '<' or '>' or '~' => "To compare, write ==, ~=, <= or >=, with nothing between.",
            _ when token.Kind == LuaTokenKind.Unknown => $"{token.Value} means nothing in Lua.",
            _ => null,
        };
    }
}
