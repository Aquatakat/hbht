using Lua;

namespace HBHT.Core.Lua;

/// <summary>
/// Lua 5.2's patterns (<c>lstrlib.c</c>'s matcher), ported so that every step is charged to the handler's budget: the interpreter's own
/// <c>string.find</c>, <c>match</c>, <c>gmatch</c> and <c>gsub</c> run in one C# call, where its instruction count can't reach, and a
/// pattern that backtracks (<c>('a*'):rep(40)..'b'</c>) or a quadratic one over a long string ran on without end. The semantics are
/// 5.2's, over the string's UTF-16 code units as the interpreter counts them, with the C locale's character classes: a letter is A–Z or
/// a–z, whatever the system's language.
/// </summary>
internal sealed class LuaPattern
{
    /// <summary>How many captures a pattern can have (<c>LUA_MAXCAPTURES</c>).</summary>
    private const int MaxCaptures = 32;

    /// <summary>How deep the matcher recurses before it calls the pattern too complex (<c>MAXCCALLS</c>).</summary>
    private const int MaxDepth = 200;

    private const int Unfinished = -1, Position = -2;
    private const char Escape = '%';

    private readonly string _source;
    private readonly string _pattern;
    private readonly Action<long> _charge;
    private readonly int[] _start = new int[MaxCaptures];
    private readonly int[] _length = new int[MaxCaptures];
    private int _depth = MaxDepth;

    /// <param name="charge">Takes the steps a match makes from the handler's budget, and throws once it's spent.</param>
    public LuaPattern(string source, string pattern, Action<long> charge)
    {
        _source = source;
        _pattern = pattern;
        _charge = charge;
    }

    /// <summary>How many captures the last match made.</summary>
    public int Level { get; private set; }

    /// <summary>A malformed pattern or a bad capture, which the caller raises as a Lua error.</summary>
    public sealed class PatternException(string message) : Exception(message);

    /// <summary>Where the pattern from <paramref name="p"/> matches at <paramref name="s"/>, ending, or −1 if it doesn't.</summary>
    public int Match(int s, int p)
    {
        Level = 0;
        _depth = MaxDepth;
        return Do(s, p);
    }

    private int Do(int s, int p)
    {
        if (_depth-- == 0)
            throw new PatternException("pattern too complex");
        _charge(1);
        while (true)
        {
            if (p == _pattern.Length)
                break;
            switch (_pattern[p])
            {
                case '(':
                    s = p + 1 < _pattern.Length && _pattern[p + 1] == ')' ? StartCapture(s, p + 2, Position) : StartCapture(s, p + 1, Unfinished);
                    goto done;
                case ')':
                    s = EndCapture(s, p + 1);
                    goto done;
                case '$' when p + 1 == _pattern.Length:
                    s = s == _source.Length ? s : -1;
                    goto done;
                case Escape when p + 1 < _pattern.Length && _pattern[p + 1] == 'b':
                    s = MatchBalance(s, p + 2);
                    if (s != -1)
                    {
                        p += 4;
                        continue;
                    }
                    goto done;
                case Escape when p + 1 < _pattern.Length && _pattern[p + 1] == 'f':
                {
                    p += 2;
                    if (p >= _pattern.Length || _pattern[p] != '[')
                        throw new PatternException("missing '[' after '%f' in pattern");
                    var ep = ClassEnd(p);
                    var previous = s == 0 ? '\0' : _source[s - 1];
                    var current = s < _source.Length ? _source[s] : '\0';
                    if (!MatchBracketClass(previous, p, ep - 1) && MatchBracketClass(current, p, ep - 1))
                    {
                        p = ep;
                        continue;
                    }
                    s = -1;
                    goto done;
                }
                case Escape when p + 1 < _pattern.Length && char.IsAsciiDigit(_pattern[p + 1]):
                    s = MatchCapture(s, _pattern[p + 1]);
                    if (s != -1)
                    {
                        p += 2;
                        continue;
                    }
                    goto done;
            }
            {
                var ep = ClassEnd(p);
                var next = ep < _pattern.Length ? _pattern[ep] : '\0';
                if (!SingleMatch(s, p, ep))
                {
                    if (next is '*' or '?' or '-')
                    {
                        p = ep + 1;
                        continue;
                    }
                    s = -1;
                    goto done;
                }
                switch (next)
                {
                    case '?':
                    {
                        var result = Do(s + 1, ep + 1);
                        if (result != -1)
                        {
                            s = result;
                            goto done;
                        }
                        p = ep + 1;
                        continue;
                    }
                    case '+':
                        s = MaxExpand(s + 1, p, ep);
                        goto done;
                    case '*':
                        s = MaxExpand(s, p, ep);
                        goto done;
                    case '-':
                        s = MinExpand(s, p, ep);
                        goto done;
                    default:
                        s++;
                        p = ep;
                        continue;
                }
            }
        }
        done:
        _depth++;
        return s;
    }

    private int MaxExpand(int s, int p, int ep)
    {
        var i = 0;
        while (SingleMatch(s + i, p, ep))
        {
            _charge(1);
            i++;
        }
        while (i >= 0)
        {
            var result = Do(s + i, ep + 1);
            if (result != -1)
                return result;
            i--;
        }
        return -1;
    }

    private int MinExpand(int s, int p, int ep)
    {
        while (true)
        {
            var result = Do(s, ep + 1);
            if (result != -1)
                return result;
            if (!SingleMatch(s, p, ep))
                return -1;
            s++;
        }
    }

    private int StartCapture(int s, int p, int what)
    {
        if (Level >= MaxCaptures)
            throw new PatternException("too many captures");
        _start[Level] = s;
        _length[Level] = what;
        Level++;
        var result = Do(s, p);
        if (result == -1)
            Level--;
        return result;
    }

    private int EndCapture(int s, int p)
    {
        var l = CaptureToClose();
        _length[l] = s - _start[l];
        var result = Do(s, p);
        if (result == -1)
            _length[l] = Unfinished;
        return result;
    }

    private int CaptureToClose()
    {
        for (var level = Level - 1; level >= 0; level--)
        {
            if (_length[level] == Unfinished)
                return level;
        }
        throw new PatternException("invalid pattern capture");
    }

    private int MatchCapture(int s, char digit)
    {
        var l = digit - '1';
        if (l < 0 || l >= Level || _length[l] == Unfinished)
            throw new PatternException($"invalid capture index %{l + 1}");
        var length = _length[l];
        _charge(length);
        return _source.Length - s >= length && string.CompareOrdinal(_source, _start[l], _source, s, length) == 0 ? s + length : -1;
    }

    private int MatchBalance(int s, int p)
    {
        if (p + 1 >= _pattern.Length)
            throw new PatternException("malformed pattern (missing arguments to '%b')");
        if (s >= _source.Length || _source[s] != _pattern[p])
            return -1;
        var open = _pattern[p];
        var close = _pattern[p + 1];
        var count = 1;
        while (++s < _source.Length)
        {
            _charge(1);
            var c = _source[s];
            if (c == close)
            {
                if (--count == 0)
                    return s + 1;
            }
            else if (c == open)
            {
                count++;
            }
        }
        return -1;
    }

    /// <summary>Where the single-character class at <paramref name="p"/> ends.</summary>
    private int ClassEnd(int p)
    {
        var c = _pattern[p++];
        if (c == Escape)
        {
            if (p >= _pattern.Length)
                throw new PatternException("malformed pattern (ends with '%')");
            return p + 1;
        }
        if (c == '[')
        {
            if (p < _pattern.Length && _pattern[p] == '^')
                p++;
            // Look for a ']', the first one after the '[' being part of the set.
            do
            {
                if (p >= _pattern.Length)
                    throw new PatternException("malformed pattern (missing ']')");
                var at = _pattern[p++];
                if (at == Escape && p < _pattern.Length)
                    p++;
            }
            while (p >= _pattern.Length || _pattern[p] != ']');
            return p + 1;
        }
        return p;
    }

    private bool SingleMatch(int s, int p, int ep)
    {
        if (s >= _source.Length)
            return false;
        var c = _source[s];
        return _pattern[p] switch
        {
            '.' => true,
            Escape => MatchClass(c, _pattern[p + 1]),
            '[' => MatchBracketClass(c, p, ep - 1),
            var literal => literal == c,
        };
    }

    /// <summary>Whether <paramref name="c"/> is in the set from <paramref name="p"/> (its '[') to <paramref name="ec"/> (its ']').</summary>
    private bool MatchBracketClass(char c, int p, int ec)
    {
        var sig = true;
        if (_pattern[p + 1] == '^')
        {
            sig = false;
            p++;
        }
        while (++p < ec)
        {
            if (_pattern[p] == Escape)
            {
                p++;
                if (MatchClass(c, _pattern[p]))
                    return sig;
            }
            else if (_pattern[p + 1] == '-' && p + 2 < ec)
            {
                p += 2;
                if (_pattern[p - 2] <= c && c <= _pattern[p])
                    return sig;
            }
            else if (_pattern[p] == c)
            {
                return sig;
            }
        }
        return !sig;
    }

    /// <summary>A <c>%</c> class, by the C locale's <c>ctype</c>: only ASCII is a letter, a digit, a space or punctuation.</summary>
    internal static bool MatchClass(char c, char cl)
    {
        bool result;
        switch (char.ToLowerInvariant(cl))
        {
            case 'a': result = char.IsAsciiLetter(c); break;
            case 'c': result = c < 32 || c == 127; break;
            case 'd': result = char.IsAsciiDigit(c); break;
            case 'g': result = c is > ' ' and < (char)127; break;
            case 'l': result = char.IsAsciiLetterLower(c); break;
            case 'p': result = c is > ' ' and < (char)127 && !char.IsAsciiLetterOrDigit(c); break;
            case 's': result = c == ' ' || c is >= '\t' and <= '\r'; break;
            case 'u': result = char.IsAsciiLetterUpper(c); break;
            case 'w': result = char.IsAsciiLetterOrDigit(c); break;
            case 'x': result = char.IsAsciiHexDigit(c); break;
            case 'z': result = c == '\0'; break;
            default: return cl == c;
        }
        return char.IsAsciiLetterUpper(cl) ? !result : result;
    }

    /// <summary>
    /// Capture <paramref name="i"/> of the last match, over <paramref name="s"/> to <paramref name="e"/>: its text, or its position (from 1)
    /// for a <c>()</c>. With no captures, capture 0 is the whole match.
    /// </summary>
    public LuaValue Capture(int i, int s, int e)
    {
        if (i >= Level)
        {
            if (i == 0)
                return _source[s..e];
            throw new PatternException($"invalid capture index %{i + 1}");
        }
        var length = _length[i];
        if (length == Unfinished)
            throw new PatternException("unfinished capture");
        if (length == Position)
            return _start[i] + 1;
        return _source.Substring(_start[i], length);
    }

    /// <summary>How many values a match gives: its captures, or the whole match with none.</summary>
    public int Captures(bool wholeIfNone) => Level == 0 && wholeIfNone ? 1 : Level;

    /// <summary>Whether a pattern has none of the characters that make it more than plain text, so it can be looked for as it is.</summary>
    public static bool IsPlain(string pattern) => pattern.AsSpan().IndexOfAny("^$*+?.([%-") < 0;
}
