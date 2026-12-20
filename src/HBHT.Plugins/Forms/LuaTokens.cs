using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace HBHT.Plugins.Forms;

public enum LuaTokenKind
{
    Name,
    Keyword,
    Number,
    /// <summary>In quotes, or in long brackets.</summary>
    String,
    Symbol,
    Comment,
    /// <summary>A character Lua has no use for.</summary>
    Unknown,
}

/// <summary>A word, a string or a sign of a Lua file, by where it is in the text.</summary>
/// <param name="Value">A name's, a keyword's or a sign's text, and what a string holds, its escapes read.</param>
/// <param name="IsOpen">Whether a string or a comment is never closed: one in quotes goes to its line's end then, and a long one to the file's.</param>
public readonly record struct LuaToken(LuaTokenKind Kind, int Start, int End, string Value, bool IsOpen = false)
{
    public bool Is(string text) => Kind is LuaTokenKind.Keyword or LuaTokenKind.Symbol && Value == text;

    /// <summary>Whether a string or a comment is in long brackets, over as many lines as it likes.</summary>
    public bool IsLong { get; init; }
}

/// <summary>Takes a Lua file apart into words (<see cref="LuaToken"/>), whatever state it's in, half typed or not.</summary>
public static class LuaTokens
{
    /// <summary>Lua 5.2's words, which can't be names.</summary>
    public static FrozenSet<string> Keywords { get; } = new[]
    {
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly string[] Symbols = ["...", "..", "==", "~=", "<=", ">=", "::", "+", "-", "*", "/", "%", "^", "#", "<", ">", "=", "(", ")", "{", "}", "[", "]", ";", ":", ",", "."];

    private static bool StartsName(char c) => char.IsAsciiLetter(c) || c == '_';

    public static bool IsNameLetter(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    public static List<LuaToken> Of(string text)
    {
        var tokens = new List<LuaToken>();
        // A first line that starts with # is for a Unix shell, which Lua passes over.
        var at = text.StartsWith('#') ? LineEnd(text, 0) : 0;
        while (at < text.Length)
        {
            if (char.IsWhiteSpace(text[at]))
            {
                at++;
                continue;
            }
            var token = Next(text, at);
            tokens.Add(token);
            at = token.End;
        }
        return tokens;
    }

    private static LuaToken Next(string text, int at)
    {
        var c = text[at];
        if (StartsName(c))
        {
            var end = at + 1;
            while (end < text.Length && IsNameLetter(text[end]))
                end++;
            var word = text[at..end];
            return new LuaToken(Keywords.Contains(word) ? LuaTokenKind.Keyword : LuaTokenKind.Name, at, end, word);
        }
        if (c == '-' && At(text, at + 1) == '-')
        {
            if (At(text, at + 2) == '[' && Long(text, at + 2) is { } block)
                return new LuaToken(LuaTokenKind.Comment, at, block.End, block.Value, block.IsOpen) { IsLong = true };
            var end = LineEnd(text, at);
            return new LuaToken(LuaTokenKind.Comment, at, end, text[(at + 2)..end]);
        }
        if (c == '[' && Long(text, at) is { } held)
            return new LuaToken(LuaTokenKind.String, at, held.End, held.Value, held.IsOpen) { IsLong = true };
        if (c is '"' or '\'')
            return Quoted(text, at);
        if (char.IsAsciiDigit(c) || c == '.' && char.IsAsciiDigit(At(text, at + 1)))
        {
            var end = at + 1;
            var isHex = c == '0' && At(text, at + 1) is 'x' or 'X';
            while (end < text.Length && (IsNameLetter(text[end]) || text[end] == '.' && At(text, end + 1) != '.' || text[end] is '+' or '-' && (isHex ? text[end - 1] is 'p' or 'P' : text[end - 1] is 'e' or 'E')))
                end++;
            return new LuaToken(LuaTokenKind.Number, at, end, text[at..end]);
        }
        foreach (var symbol in Symbols)
        {
            if (string.CompareOrdinal(text, at, symbol, 0, symbol.Length) == 0)
                return new LuaToken(LuaTokenKind.Symbol, at, at + symbol.Length, symbol);
        }
        return new LuaToken(LuaTokenKind.Unknown, at, at + 1, c.ToString());
    }

    private static char At(string text, int at) => at < text.Length ? text[at] : '\0';

    private static int LineEnd(string text, int at) => text.AsSpan(at).IndexOfAny('\r', '\n') is >= 0 and var end ? at + end : text.Length;

    /// <summary>What long brackets that open here hold, <c>[[…]]</c> or <c>[=[…]=]</c>, or null where none open.</summary>
    private static (int End, string Value, bool IsOpen)? Long(string text, int at)
    {
        var level = at + 1;
        while (At(text, level) == '=')
            level++;
        if (At(text, level) != '[')
            return null;
        var close = "]" + new string('=', level - at - 1) + "]";
        var end = text.IndexOf(close, level + 1, StringComparison.Ordinal);
        return end < 0 ? (text.Length, text[(level + 1)..], true) : (end + close.Length, text[(level + 1)..end], false);
    }

    private static LuaToken Quoted(string text, int at)
    {
        var (quote, value, end) = (text[at], new StringBuilder(), at + 1);
        while (end < text.Length && text[end] != quote)
        {
            var c = text[end];
            if (c is '\r' or '\n')
                return new LuaToken(LuaTokenKind.String, at, end, value.ToString(), IsOpen: true);
            if (c != '\\' || end + 1 >= text.Length)
            {
                value.Append(c);
                end++;
                continue;
            }
            var escaped = text[end + 1];
            end += 2;
            switch (escaped)
            {
                case 'n' or '\n':
                    value.Append('\n');
                    break;
                case '\r':
                    value.Append('\n');
                    end += At(text, end) == '\n' ? 1 : 0;
                    break;
                case 't':
                    value.Append('\t');
                    break;
                case 'r':
                    value.Append('\r');
                    break;
                case 'a' or 'b' or 'f' or 'v':
                    value.Append(escaped switch { 'a' => '\a', 'b' => '\b', 'f' => '\f', _ => '\v' });
                    break;
                case 'x' when end + 2 <= text.Length && int.TryParse(text.AsSpan(end, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex):
                    value.Append((char)hex);
                    end += 2;
                    break;
                case 'z':
                    while (end < text.Length && char.IsWhiteSpace(text[end]))
                        end++;
                    break;
                case >= '0' and <= '9':
                    var digits = end - 1;
                    while (end < digits + 3 && char.IsAsciiDigit(At(text, end)))
                        end++;
                    value.Append((char)int.Parse(text.AsSpan(digits, end - digits), CultureInfo.InvariantCulture));
                    break;
                default:
                    value.Append(escaped);
                    break;
            }
        }
        return end < text.Length ? new LuaToken(LuaTokenKind.String, at, end + 1, value.ToString()) : new LuaToken(LuaTokenKind.String, at, end, value.ToString(), IsOpen: true);
    }
}
