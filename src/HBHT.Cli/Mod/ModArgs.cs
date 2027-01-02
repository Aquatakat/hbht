using System.Globalization;
using System.Text;
using HBHT.Plugins.Editing;

namespace HBHT.Cli.Mod;

/// <summary>A <c>mod</c> command's words: the ones in order, and its options, <c>--from x</c> or <c>--from=x</c>. An option no command asked for is refused, as it's a slip.</summary>
internal sealed class ModArgs
{
    /// <summary>The options that say nothing more.</summary>
    private static readonly HashSet<string> Switches = new(["json", "all", "plain", "text", "long", "dry", "remove", "window", "outside", "fights", "anyway", "new", "corners", "collision", "pad", "replace"], StringComparer.Ordinal);

    private readonly List<string> _words = [];
    private readonly Dictionary<string, string> _options = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private int _next;

    public ModArgs(IEnumerable<string> args)
    {
        var left = new Queue<string>(args);
        while (left.TryDequeue(out var word))
        {
            var name = word == "-m" ? "mod" : word.Length > 2 && word.StartsWith("--", StringComparison.Ordinal) ? word[2..] : null;
            if (name is null)
                _words.Add(word);
            else if (name.IndexOf('=', StringComparison.Ordinal) is > 0 and var at)
                _options[name[..at]] = name[(at + 1)..];
            else if (Switches.Contains(name))
                _options[name] = "";
            else
                _options[name] = left.TryDequeue(out var value) ? value : throw new ModEditException($"--{name} needs something after it.");
        }
    }

    public int Left => _words.Count - _next;

    /// <summary>The next word, or null with none left.</summary>
    public string? Next() => _next < _words.Count ? _words[_next++] : null;

    /// <summary>The next word, or a refusal that says what it's for.</summary>
    public string Need(string what) => Next() ?? throw new ModEditException($"It needs {what}.");

    public IReadOnlyList<string> Rest()
    {
        var rest = _words[_next..];
        _next = _words.Count;
        return rest;
    }

    public bool Has(string option)
    {
        _asked.Add(option);
        return _options.ContainsKey(option);
    }

    public string? Get(string option)
    {
        _asked.Add(option);
        return _options.GetValueOrDefault(option);
    }

    public int Number(string option, int otherwise) => Get(option) is not { } text ? otherwise
        : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new ModEditException($"--{option} is a whole number, not {text}.");

    /// <summary>Several, with commas between.</summary>
    public IReadOnlyList<string> Many(string option) => Get(option)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Refuses what's left that nothing asked for.</summary>
    public void Done()
    {
        if (_options.Keys.FirstOrDefault(o => !_asked.Contains(o)) is { } unknown)
            throw new ModEditException($"There's no --{unknown} here.{(_asked.Count == 0 ? "" : $" There's {string.Join(", ", _asked.Order(StringComparer.Ordinal).Select(a => "--" + a))}.")}");
        if (Left > 0)
            throw new ModEditException($"There's more than it takes: {string.Join(" ", _words[_next..])}. A value with spaces in it goes in quotes.");
    }

    /// <summary>
    /// A line of a script as a command line has it: words with spaces between, <c>"…"</c> with <c>\"</c>, <c>\\</c> and <c>\n</c> in it, <c>'…'</c> as it is, at a word's start or after its
    /// <c>=</c>, so that an apostrophe elsewhere is one; and JSON, which begins with <c>{</c> or <c>[</c> there and goes on to its end, over lines if need be.
    /// </summary>
    /// <returns>Each command's words, with the line it starts on from 1. Empty lines and those that begin with <c>#</c> are none.</returns>
    public static IEnumerable<(int Line, IReadOnlyList<string> Words)> Script(string text)
    {
        var (at, line) = (0, 1);
        while (at < text.Length)
        {
            var (words, word, started, from) = (new List<string>(), new StringBuilder(), false, line);
            for (; at < text.Length && text[at] != '\n'; at++)
            {
                var c = text[at];
                // A value starts with its word, or after the = of the field it's for.
                var starts = !started || word.ToString().IndexOf('=', StringComparison.Ordinal) == word.Length - 1;
                if (c is ' ' or '\t' or '\r')
                {
                    if (started)
                        words.Add(word.ToString());
                    word.Clear();
                    started = false;
                }
                else if (c == '#' && !started && words.Count == 0)
                {
                    while (at + 1 < text.Length && text[at + 1] != '\n')
                        at++;
                }
                else if (starts && c is ('"' or '\''))
                {
                    Quoted(c, word);
                    started = true;
                }
                else if (starts && c is ('{' or '['))
                {
                    Json(word);
                    started = true;
                }
                else
                {
                    word.Append(c);
                    started = true;
                }
            }
            if (started)
                words.Add(word.ToString());
            at++;
            line++;
            if (words.Count > 0)
                yield return (from, words);
        }

        void Quoted(char quote, StringBuilder word)
        {
            var from = line;
            for (at++; at < text.Length && text[at] != quote; at++)
            {
                if (text[at] == '\n')
                    line++;
                if (quote == '"' && text[at] == '\\' && at + 1 < text.Length)
                    word.Append(text[++at] switch { 'n' => '\n', 't' => '\t', var other => other });
                else if (text[at] != '\r')
                    word.Append(text[at]);
            }
            if (at >= text.Length)
                throw new ModEditException($"Line {from}: the {quote} has no other.");
        }

        void Json(StringBuilder word)
        {
            var (from, depth, quoted) = (line, 0, false);
            for (; at < text.Length; at++)
            {
                var c = text[at];
                word.Append(c);
                if (c == '\n')
                    line++;
                if (quoted && c == '\\' && at + 1 < text.Length)
                    word.Append(text[++at]);
                else if (c == '"')
                    quoted = !quoted;
                else if (!quoted && c is ('{' or '['))
                    depth++;
                else if (!quoted && c is ('}' or ']') && --depth == 0)
                    return;
            }
            throw new ModEditException($"Line {from}: what starts with {word.ToString()[..Math.Min(20, word.Length)]} has no end.");
        }
    }
}
