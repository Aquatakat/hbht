using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Editing;

/// <summary>A value of a JSON file, with where its text is.</summary>
internal sealed class JsonSpan
{
    public required JsonTokenType Kind { get; init; }

    /// <summary>Where its text starts and ends, in bytes of the file.</summary>
    public required int Start { get; init; }
    public int End { get; set; }

    /// <summary>An object's fields or a list's elements.</summary>
    public List<JsonMember> Members { get; } = [];

    /// <summary>
    /// Reads a file's value, past a byte order mark, comments and trailing commas. A file that isn't JSON is a <see cref="JsonException"/>.
    /// </summary>
    public static JsonSpan Read(byte[] text)
    {
        var start = Mark(text);
        var reader = new Utf8JsonReader(text.AsSpan(start), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var open = new Stack<JsonSpan>();
        (string Name, int Start)? name = null;
        JsonSpan? root = null;
        while (reader.Read())
        {
            var at = start + (int)reader.TokenStartIndex;
            var end = start + (int)reader.BytesConsumed;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    name = (reader.GetString()!, at);
                    break;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    open.Pop().End = end;
                    break;
                default:
                    var value = new JsonSpan { Kind = reader.TokenType, Start = at, End = end };
                    if (open.TryPeek(out var holder))
                        holder.Members.Add(new JsonMember(name?.Name, name?.Start ?? at, value));
                    name = null;
                    root ??= value;
                    if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        open.Push(value);
                    break;
            }
        }
        return root!;
    }

    /// <summary>The length of a file's byte order mark: 3, or 0 without one.</summary>
    public static int Mark(ReadOnlySpan<byte> text) => text.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;

    /// <summary>Whether a file has a comment anywhere.</summary>
    public static bool HasComment(byte[] text)
    {
        var reader = new Utf8JsonReader(text.AsSpan(Mark(text)), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.Comment)
                return true;
        }
        return false;
    }
}

/// <summary>A field of an object, with its name, or an element of a list, without one.</summary>
/// <param name="Start">Where its text starts: a field's name, an element's value.</param>
internal readonly record struct JsonMember(string? Name, int Start, JsonSpan Value)
{
    public int End => Value.End;
}

/// <summary>How a mod's files are laid out: the line ending, and what a level is indented by.</summary>
internal sealed record JsonStyle(string NewLine, string Indent)
{
    /// <summary>A file's: the line ending of its first line and the indent of the first field or element on a line of its own, where it has them.</summary>
    public static JsonStyle Of(byte[] text, JsonStyle otherwise)
    {
        var line = Array.IndexOf(text, (byte)'\n');
        var newLine = line < 0 ? otherwise.NewLine : line > 0 && text[line - 1] == '\r' ? "\r\n" : "\n";
        JsonSpan root;
        try
        {
            root = JsonSpan.Read(text);
        }
        catch (JsonException)
        {
            return otherwise with { NewLine = newLine };
        }
        foreach (var holder in new[] { root }.Concat(root.Members.Select(m => m.Value)))
        {
            var outer = JsonRewriter.LineIndent(text, holder.Start);
            foreach (var member in holder.Members)
            {
                if (JsonRewriter.StartsLine(text, member.Start) && JsonRewriter.LineIndent(text, member.Start) is var inner
                    && inner.Length > outer.Length && inner.StartsWith(outer, StringComparison.Ordinal))
                    return new JsonStyle(newLine, inner[outer.Length..]);
            }
        }
        return otherwise with { NewLine = newLine };
    }
}

/// <summary>
/// New JSON text, laid out as the sample mod's files are (mods/sample): what's short is on one line, and the rest has a line for each
/// field or element.
/// </summary>
internal static class JsonLayout
{
    /// <summary>The longest line something is kept on, its longest string aside, as that would be as long on a line of its own.</summary>
    public const int Width = 120;

    /// <summary>A value on one line.</summary>
    public static string OneLine(JsonNode? node) => node switch
    {
        JsonObject { Count: 0 } => "{}",
        JsonArray { Count: 0 } => "[]",
        JsonObject o => "{ " + string.Join(", ", o.Select(f => $"{Name(f.Key)}: {OneLine(f.Value)}")) + " }",
        JsonArray a => "[" + string.Join(", ", a.Select(OneLine)) + "]",
        null => "null",
        _ => node.ToJsonString(PluginJson.Options),
    };

    public static string Name(string name) => JsonValue.Create(name).ToJsonString(PluginJson.Options);

    /// <summary>A value on one line where that's short, starting <paramref name="column"/> characters in, else over lines (<see cref="Lines"/>).</summary>
    public static string Fit(JsonNode? node, JsonStyle style, string indent, int column)
    {
        var line = OneLine(node);
        return node is not (JsonObject { Count: > 0 } or JsonArray { Count: > 0 }) || Fits(node, line, column) ? line : Lines(node, style, indent);
    }

    /// <summary>A field or element for each line, at one level in from <paramref name="indent"/>, which the line the value starts on has.</summary>
    public static string Lines(JsonNode node, JsonStyle style, string indent)
    {
        if (node is not (JsonObject { Count: > 0 } or JsonArray { Count: > 0 }))
            return OneLine(node);
        var inner = indent + style.Indent;
        var members = new List<string>();
        if (node is JsonObject o)
        {
            foreach (var (name, value) in o)
                members.Add($"{Name(name)}: {Fit(value, style, inner, inner.Length + name.Length + 4)}");
        }
        else
        {
            // A list's objects are laid out alike: most of them short, all are.
            var elements = (JsonArray)node;
            var lines = elements.Select(OneLine).ToList();
            var alike = elements.Count > 1 && elements.All(e => e is JsonObject)
                && elements.Where((e, i) => Fits(e, lines[i], inner.Length)).Count() * 2 > elements.Count
                && elements.Where((e, i) => Fits(e, lines[i], inner.Length - Width)).Count() == elements.Count;
            members.AddRange(elements.Select((e, i) => alike ? lines[i] : Fit(e, style, inner, inner.Length)));
        }
        var (open, close) = node is JsonObject ? ('{', '}') : ('[', ']');
        return open + string.Concat(members.Select((m, i) => style.NewLine + inner + m + (i < members.Count - 1 ? "," : ""))) + style.NewLine + indent + close;
    }

    /// <summary>Whether a value's one line is short enough. A list of numbers always is.</summary>
    public static bool Fits(JsonNode? node, string line, int column) =>
        node is JsonArray a && a.All(e => e is JsonValue v && v.GetValueKind() == JsonValueKind.Number)
            || column + line.Length - Longest(node) <= Width;

    private static int Longest(JsonNode? node) => node switch
    {
        JsonObject o => o.Select(f => Longest(f.Value)).DefaultIfEmpty().Max(),
        JsonArray a => a.Select(Longest).DefaultIfEmpty().Max(),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.ToJsonString(PluginJson.Options).Length,
        _ => 0,
    };
}

/// <summary>
/// Makes a JSON file's text say something else by changing only the text of what differs (docs/systems/mod-writer.md#the-authors-text): everything
/// between and around it, comments and spacing among it, stays byte for byte.
/// </summary>
internal sealed class JsonRewriter(byte[] text, JsonStyle style)
{
    private readonly List<(int At, int Length, string Text)> _changes = [];

    /// <summary>The file with its changes made.</summary>
    public byte[] Result()
    {
        var result = new MemoryStream(text.Length + 256);
        var at = 0;
        // What's put in at a place goes before what's taken out from there.
        foreach (var (start, length, put) in _changes.OrderBy(c => c.At).ThenBy(c => c.Length))
        {
            if (start > at)
            {
                result.Write(text, at, start - at);
                at = start;
            }
            result.Write(Encoding.UTF8.GetBytes(put));
            at = Math.Max(at, start + length);
        }
        result.Write(text, at, text.Length - at);
        return result.ToArray();
    }

    private void Change(int at, int end, string put) => _changes.Add((at, end - at, put));

    /// <summary>Makes a value <paramref name="want"/>, from what it says now, <paramref name="old"/>.</summary>
    /// <param name="inLine">Whether what holds it is on one line, so that it's to be too.</param>
    public void Value(JsonSpan span, JsonNode? old, JsonNode? want, bool inLine = false)
    {
        if (RecordJson.Identical(old, want))
            return;
        if (span.Kind == JsonTokenType.StartObject && want is JsonObject fields)
        {
            var was = (JsonObject)old!;
            var plan = new List<Planned>();
            var names = span.Members.Select((m, i) => (m.Name, i)).ToDictionary(m => m.Name!, m => m.i, StringComparer.Ordinal);
            foreach (var m in span.Members.Select((m, i) => (Member: m, Index: i)).Where(m => fields.ContainsKey(m.Member.Name!)))
                plan.Add(new Planned(m.Index, m.Member.Name, was[m.Member.Name!], fields[m.Member.Name!]));
            // A new field goes after the one it follows in what's wanted.
            var after = 0;
            foreach (var (name, value) in fields)
            {
                if (names.TryGetValue(name, out var index))
                    after = plan.FindIndex(p => p.Old == index) + 1;
                else
                    plan.Insert(after++, new Planned(-1, name, null, value));
            }
            Members(span, plan, want, inLine);
        }
        else if (span.Kind == JsonTokenType.StartArray && want is JsonArray elements)
        {
            Members(span, Elements(span, (JsonArray)old!, elements), want, inLine);
        }
        else
        {
            Whole(span, want, inLine);
        }
    }

    /// <summary>A field or element as it's to be: one that's there, or with <paramref name="Old"/> -1, a new one.</summary>
    /// <param name="Moved">For an element that's elsewhere in the list now, its text, comments and all.</param>
    internal readonly record struct Planned(int Old, string? Name, JsonNode? Was, JsonNode? Want, string? Moved = null);

    private List<Planned> Elements(JsonSpan span, JsonArray old, JsonArray want)
    {
        var (was, now) = (old.Select(RecordJson.Exact).ToList(), want.Select(RecordJson.Exact).ToList());
        var same = 0;
        while (same < was.Count && same < now.Count && was[same] == now[same])
            same++;
        var tail = 0;
        while (tail < was.Count - same && tail < now.Count - same && was[^(tail + 1)] == now[^(tail + 1)])
            tail++;
        var plan = Enumerable.Range(0, same).Select(i => new Planned(i, null, old[i], want[i])).ToList();
        var (left, right) = (was.Count - same - tail, now.Count - same - tail);
        var matches = Alignment.Of(left, right, (i, j) => was[same + i] == now[same + j] ? 100 : 49 * RecordJson.Likeness(old[same + i], want[same + j]))
            ?? [.. Enumerable.Range(0, Math.Min(left, right)).Select(i => (i, i))];
        var byNew = matches.ToDictionary(m => m.New, m => m.Old);
        var leaving = Enumerable.Range(same, left).Except(byNew.Values.Select(i => same + i)).ToList();
        for (var j = 0; j < right; j++)
        {
            if (byNew.TryGetValue(j, out var i))
            {
                plan.Add(new Planned(same + i, null, old[same + i], want[same + j]));
                continue;
            }
            string? text = null;
            if (leaving.FindIndex(l => was[l] == now[same + j]) is var moved and >= 0)
            {
                text = TextOf(span.Members[leaving[moved]].Value);
                leaving.RemoveAt(moved);
            }
            plan.Add(new Planned(-1, null, null, want[same + j], text));
        }
        plan.AddRange(Enumerable.Range(0, tail).Reverse().Select(k => new Planned(was.Count - 1 - k, null, old[^(k + 1)], want[^(k + 1)])));
        return plan;
    }

    private void Whole(JsonSpan span, JsonNode? want, bool inLine)
    {
        var indent = LineIndent(text, span.Start);
        Change(span.Start, span.End, inLine ? JsonLayout.OneLine(want) : JsonLayout.Fit(want, style, indent, Column(span.Start)));
    }

    /// <summary>
    /// Takes out, changes and adds an object's fields or a list's elements, in the order of <paramref name="plan"/>, where those that stay keep
    /// theirs. A comment on the line of one that's taken out goes with it; one above it stays, as it may be about more.
    /// </summary>
    private void Members(JsonSpan holder, IReadOnlyList<Planned> plan, JsonNode want, bool inLine)
    {
        var members = holder.Members;
        var kept = plan.Where(p => p.Old >= 0).ToDictionary(p => p.Old);
        if (kept.Count == 0 && !Enumerable.Range(0, members.Count + 1).Any(i => HasComment(GapStart(holder, i), GapEnd(holder, i))) || !inLine && Outgrows(holder, want))
        {
            Whole(holder, want, inLine);
            return;
        }
        Members(holder, plan);
    }

    /// <summary>Takes out, changes and adds a file's objects, in a file that's a list of them.</summary>
    public void File(JsonSpan root, IReadOnlyList<Planned> plan)
    {
        _file = root;
        Members(root, plan);
    }

    // The list a file is, whose objects are each laid out by their own length, where another list's are laid out alike.
    private JsonSpan? _file;

    private void Members(JsonSpan holder, IReadOnlyList<Planned> plan)
    {
        var members = holder.Members;
        var kept = plan.Where(p => p.Old >= 0).ToDictionary(p => p.Old);
        var oneLine = text.AsSpan(holder.Start, holder.End - holder.Start).IndexOfAny((byte)'\n', (byte)'\r') < 0;
        foreach (var p in kept.Values)
            Value(members[p.Old].Value, p.Was, p.Want, oneLine);

        var trailing = members.Count > 0 && Comma(holder, members.Count - 1) >= 0;
        var lastKept = kept.Count == 0 ? -1 : kept.Keys.Max();
        for (var i = 0; i < members.Count; i++)
        {
            if (!kept.ContainsKey(i))
                Remove(holder, i, tail: i > lastKept);
        }
        if (lastKept >= 0 && lastKept < members.Count - 1 && plan[^1].Old == lastKept && !trailing)
            Change(Comma(holder, lastKept), Comma(holder, lastKept) + 1, "");

        for (var at = 0; at < plan.Count;)
        {
            if (plan[at].Old >= 0)
            {
                at++;
                continue;
            }
            var from = at;
            while (at < plan.Count && plan[at].Old < 0)
                at++;
            Insert(holder, from == 0 ? -1 : plan[from - 1].Old, [.. plan.Skip(from).Take(at - from)], last: at == plan.Count, trailing);
        }
    }

    /// <summary>Makes a file of one object a list of it and another, the object's own text as it was.</summary>
    /// <summary>
    /// Whether what's short enough for its one line no longer will be, as a conversation that starts as one line of talk: it's then laid out over lines, as it would be if it were new. What its
    /// author wrote longer than that on one line stays on it.
    /// </summary>
    private bool Outgrows(JsonSpan holder, JsonNode want)
    {
        var written = text.AsSpan(holder.Start, holder.End - holder.Start);
        // A comment in it would be lost.
        if (written.IndexOfAny((byte)'\n', (byte)'\r') >= 0 || written.IndexOf("/*"u8) >= 0 || holder.Members.Count == 0)
            return false;
        var column = Column(holder.Start);
        return !JsonLayout.Fits(want, JsonLayout.OneLine(want), column)
            && JsonNode.Parse(written, documentOptions: PluginJson.ModDocumentOptions) is { } was && JsonLayout.Fits(was, Encoding.UTF8.GetString(written), column);
    }

    public void Wrap(JsonSpan root, JsonObject added)
    {
        Change(root.Start, root.Start, "[" + style.NewLine);
        Change(root.End, root.End, "," + style.NewLine + style.Indent + JsonLayout.Fit(added, style, style.Indent, style.Indent.Length) + style.NewLine + "]");
    }

    private void Insert(JsonSpan holder, int after, List<Planned> added, bool last, bool trailing)
    {
        var members = holder.Members;
        var comma = after >= 0 ? Comma(holder, after) : -1;
        var from = after < 0 ? holder.Start + 1 : comma >= 0 ? comma + 1 : members[after].End;
        var (lineEnds, end) = LineRest(from, GapEnd(holder, after + 1));
        var follows = after + 1 < members.Count;
        // Beside what it follows: on a line of its own where that has one, else on the same line.
        var ownLine = after < 0 ? lineEnds : follows ? lineEnds : StartsLine(text, members[after].Start);
        var model = after >= 0 && StartsLine(text, members[after].Start) ? after : members.FindIndex(m => StartsLine(text, m.Start));
        var indent = model >= 0 ? LineIndent(text, members[model].Start) : LineIndent(text, holder.Start) + (ownLine ? style.Indent : "");
        var siblings = members.Where(m => m.Value.Kind is JsonTokenType.StartObject or JsonTokenType.StartArray).ToList();
        var alike = holder != _file && holder.Kind == JsonTokenType.StartArray && siblings.Count > 0 && siblings.All(OnOneLine);

        string Text(Planned p)
        {
            if (p.Moved is not null)
                return p.Moved;
            var name = p.Name is null ? "" : JsonLayout.Name(p.Name) + ": ";
            var line = JsonLayout.OneLine(p.Want);
            if (ownLine ? alike && JsonLayout.Fits(p.Want, line, indent.Length - JsonLayout.Width) : after < 0 || OnOneLine(members[after]))
                return name + line;
            return name + JsonLayout.Fit(p.Want, style, indent, indent.Length + name.Length);
        }

        var put = new StringBuilder();
        for (var i = 0; i < added.Count; i++)
        {
            var separator = i == added.Count - 1 && last && !trailing ? "" : ",";
            if (ownLine)
                put.Append(style.NewLine).Append(indent).Append(Text(added[i])).Append(separator);
            else if (after < 0)
                put.Append(Text(added[i])).Append(separator.Length > 0 ? ", " : "");
            else
                put.Append(comma < 0 && i == 0 ? ", " : " ").Append(Text(added[i])).Append(separator);
        }
        if (ownLine)
        {
            if (after >= 0 && comma < 0)
                Change(members[after].End, members[after].End, ",");
            if (after < 0 && members.Count == 0)
            {
                // After the comments in an empty list.
                end = LineStart(holder.End - 1) is var line && line > end ? NewLineBefore(line) : end;
            }
            Change(lineEnds ? end : from, lineEnds ? end : from, put.ToString());
        }
        else if (after < 0)
        {
            var at = members.Count > 0 ? members[0].Start : holder.End - 1;
            Change(at, at, put + (members.Count == 0 ? " " : ""));
        }
        else
        {
            Change(from, from, put.ToString());
        }
    }

    private void Remove(JsonSpan holder, int index, bool tail)
    {
        var member = holder.Members[index];
        var comma = Comma(holder, index);
        var from = comma >= 0 ? comma + 1 : member.End;
        var gapEnd = GapEnd(holder, index + 1);
        var (lineEnds, end) = LineRest(from, gapEnd);
        if (StartsLine(text, member.Start) && (lineEnds || index == holder.Members.Count - 1))
        {
            var start = NewLineBefore(LineStart(member.Start));
            // What follows can't join a line that ends in a comment.
            if (!lineEnds && EndsLineComment(holder, index, start))
                start = member.Start;
            // Not two blank lines, nor one before the end, where it stood between them.
            if (lineEnds && IsBlankLine(start) && (IsBlankAfter(end) || NextLineStart(end) is var next && SkipSpaces(next) == holder.End - 1))
                start = NewLineBefore(LineStart(start));
            Change(start, lineEnds ? end : from, "");
            return;
        }
        if (tail)
        {
            var start = member.Start;
            while (start > holder.Start + 1 && text[start - 1] is (byte)' ' or (byte)'\t')
                start--;
            Change(start, lineEnds ? end : from, "");
        }
        else
        {
            Change(member.Start, lineEnds ? end : SkipSpaces(from), "");
        }
    }

    // ---- The text between members ----------------------------------------------------------------------------------------

    // Gap i is before member i, and the last one is before the closing bracket.
    private static int GapStart(JsonSpan holder, int i) => i == 0 ? holder.Start + 1 : holder.Members[i - 1].End;

    private static int GapEnd(JsonSpan holder, int i) => i < holder.Members.Count ? holder.Members[i].Start : holder.End - 1;

    /// <summary>The comma after a member, outside any comment, or -1 for none.</summary>
    private int Comma(JsonSpan holder, int member)
    {
        for (int at = GapStart(holder, member + 1), end = GapEnd(holder, member + 1); at < end;)
        {
            if (text[at] == ',')
                return at;
            at = text[at] == '/' ? CommentEnd(at) : at + 1;
        }
        return -1;
    }

    private bool HasComment(int from, int to) => text.AsSpan(from, to - from).Contains((byte)'/');

    /// <summary>Where a comment that starts at <paramref name="at"/> ends: a line's before its line ending.</summary>
    private int CommentEnd(int at)
    {
        if (text[at + 1] == '*')
            return at + 2 + text.AsSpan(at + 2).IndexOf("*/"u8) + 2;
        var length = text.AsSpan(at).IndexOfAny((byte)'\n', (byte)'\r');
        return length < 0 ? text.Length : at + length;
    }

    /// <summary>Whether a comment to the end of its line, before a member, ends at <paramref name="end"/>.</summary>
    private bool EndsLineComment(JsonSpan holder, int member, int end)
    {
        for (var at = GapStart(holder, member); at < end;)
        {
            var next = text[at] == '/' ? CommentEnd(at) : at + 1;
            if (next == end && text[at] == '/' && text[at + 1] == '/')
                return true;
            at = next;
        }
        return false;
    }

    /// <summary>Whether nothing but comments follows on a line, and then where the line ends.</summary>
    private (bool LineEnds, int End) LineRest(int from, int limit)
    {
        for (var at = from; at < limit;)
        {
            if (text[at] is (byte)'\n' or (byte)'\r')
                return (true, at);
            if (text[at] is not ((byte)' ' or (byte)'\t' or (byte)'/'))
                return (false, at);
            at = text[at] == '/' ? CommentEnd(at) : at + 1;
        }
        return (false, limit);
    }

    private string TextOf(JsonSpan span) => Encoding.UTF8.GetString(text, span.Start, span.End - span.Start);

    private bool OnOneLine(JsonMember member) => text.AsSpan(member.Start, member.End - member.Start).IndexOfAny((byte)'\n', (byte)'\r') < 0;

    private int LineStart(int at) => LineStart(text, at);

    private static int LineStart(byte[] text, int at)
    {
        while (at > 0 && text[at - 1] is not ((byte)'\n' or (byte)'\r'))
            at--;
        return at == 0 ? JsonSpan.Mark(text) : at;
    }

    /// <summary>Where the line ending before a line starts.</summary>
    private int NewLineBefore(int lineStart) => lineStart >= 2 && text[lineStart - 1] == '\n' && text[lineStart - 2] == '\r' ? lineStart - 2 : Math.Max(lineStart - 1, 0);

    private int NextLineStart(int lineEnd) => lineEnd + 1 < text.Length && text[lineEnd] == '\r' && text[lineEnd + 1] == '\n' ? lineEnd + 2 : lineEnd + 1;

    private int SkipSpaces(int at)
    {
        while (at < text.Length && text[at] is (byte)' ' or (byte)'\t')
            at++;
        return at;
    }

    /// <summary>Whether the line that ends at <paramref name="lineEnd"/> is blank.</summary>
    private bool IsBlankLine(int lineEnd) => LineStart(lineEnd) is > 0 and var start && SkipSpaces(start) == lineEnd;

    private bool IsBlankAfter(int lineEnd) => SkipSpaces(NextLineStart(lineEnd)) is var at && at < text.Length && text[at] is (byte)'\n' or (byte)'\r';

    private int Column(int at) => at - LineStart(at);

    /// <summary>Whether nothing comes before a place on its line but spaces.</summary>
    public static bool StartsLine(byte[] text, int at)
    {
        for (var i = LineStart(text, at); i < at; i++)
        {
            if (text[i] is not ((byte)' ' or (byte)'\t'))
                return false;
        }
        return true;
    }

    /// <summary>The spaces that the line of a place starts with.</summary>
    public static string LineIndent(byte[] text, int at)
    {
        var start = LineStart(text, at);
        var end = start;
        while (end < text.Length && text[end] is (byte)' ' or (byte)'\t')
            end++;
        return Encoding.UTF8.GetString(text, start, end - start);
    }
}
