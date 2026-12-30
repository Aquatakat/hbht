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

    /// <summary>
    /// Makes a value <paramref name="want"/> where only its strings and its fields' names differ from <paramref name="old"/>, by those alone: a field that's called something else stays where it is, with its
    /// comments.
    /// </summary>
    public void Words(JsonSpan span, JsonNode? old, JsonNode? want)
    {
        switch (old, want)
        {
            case (JsonObject was, JsonObject now):
                foreach (var (member, (before, after)) in span.Members.Zip(was.Zip(now)))
                {
                    if (before.Key != after.Key)
                        Change(member.Start, NameEnd(member.Start), JsonLayout.Name(after.Key));
                    Words(member.Value, before.Value, after.Value);
                }
                break;
            case (JsonArray was, JsonArray now):
                foreach (var (member, (before, after)) in span.Members.Zip(was.Zip(now)))
                    Words(member.Value, before, after);
                break;
            case (JsonValue was, JsonValue now) when span.Kind == JsonTokenType.String && (string?)was != (string?)now:
                Change(span.Start, span.End, JsonLayout.OneLine(now));
                break;
        }
    }

    private int NameEnd(int start)
    {
        var at = start + 1;
        while (text[at] != '"')
            at += text[at] == '\\' ? 2 : 1;
        return at + 1;
    }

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
    /// <param name="From">For an element that's elsewhere in the list now, where: it takes its text along, with the comments that are its own.</param>
    internal readonly record struct Planned(int Old, string? Name, JsonNode? Was, JsonNode? Want, int From = -1);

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
        // One that's there still, only elsewhere, isn't made into another that's like it, or its comments would be about that.
        var (before, after) = (Count(was, left), Count(now, right));
        bool Stays(string element) => before.GetValueOrDefault(element) is > 0 and var n && after.GetValueOrDefault(element) >= n;
        bool WasThere(string element) => after.GetValueOrDefault(element) is > 0 and var n && before.GetValueOrDefault(element) >= n;
        var matches = Alignment.Of(left, right, (i, j) => was[same + i] == now[same + j] ? 100
                : Stays(was[same + i]) || WasThere(now[same + j]) ? 0
                // One that's only called something else keeps its text, though any that has kept its key goes first.
                : RecordJson.AreOneRenamed(old[same + i], want[same + j]) ? 1 : 49 * RecordJson.Likeness(old[same + i], want[same + j]))
            ?? [.. Enumerable.Range(0, Math.Min(left, right)).Select(i => (i, i))];
        var byNew = matches.ToDictionary(m => m.New, m => m.Old);
        // What's moved, first as it is, then changed too, which only its key can tell.
        var leaving = Enumerable.Range(same, left).Except(byNew.Values.Select(i => same + i)).ToList();
        var moved = new Dictionary<int, int>();
        foreach (var isIt in new Func<int, int, bool>[] { (l, j) => was[l] == now[same + j], (l, j) => RecordJson.HaveOneKey(old[l], want[same + j]) })
        {
            foreach (var j in Enumerable.Range(0, right).Where(j => !byNew.ContainsKey(j) && !moved.ContainsKey(j)))
            {
                if (leaving.FindIndex(l => isIt(l, j)) is >= 0 and var at)
                {
                    moved[j] = leaving[at];
                    leaving.RemoveAt(at);
                }
            }
        }
        for (var j = 0; j < right; j++)
        {
            if (byNew.TryGetValue(j, out var i))
                plan.Add(new Planned(same + i, null, old[same + i], want[same + j]));
            else if (moved.TryGetValue(j, out var from))
                plan.Add(new Planned(-1, null, old[from], want[same + j], from));
            else
                plan.Add(new Planned(-1, null, null, want[same + j]));
        }
        plan.AddRange(Enumerable.Range(0, tail).Reverse().Select(k => new Planned(was.Count - 1 - k, null, old[^(k + 1)], want[^(k + 1)])));
        return plan;

        Dictionary<string, int> Count(List<string> elements, int count) => elements.Skip(same).Take(count).GroupBy(e => e).ToDictionary(g => g.Key, g => g.Count());
    }

    private void Whole(JsonSpan span, JsonNode? want, bool inLine)
    {
        var indent = LineIndent(text, span.Start);
        Change(span.Start, span.End, inLine ? JsonLayout.OneLine(want) : JsonLayout.Fit(want, style, indent, Column(span.Start)));
    }

    /// <summary>
    /// Takes out, changes and adds an object's fields or a list's elements, in the order of <paramref name="plan"/>, where those that stay keep
    /// theirs. A comment on the line of one that's taken out goes with it; one above it stays, as it may be about more. One that's moved takes both along
    /// (<see cref="Lead"/>, <see cref="Beside"/>).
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
        var oneLine = OnOneLine(holder);
        foreach (var p in kept.Values)
            Value(members[p.Old].Value, p.Was, p.Want, oneLine);

        var trailing = members.Count > 0 && Comma(holder, members.Count - 1) >= 0;
        var lastKept = kept.Count == 0 ? -1 : kept.Keys.Max();
        var moved = plan.Where(p => p.From >= 0).Select(p => p.From).ToHashSet();
        for (var i = 0; i < members.Count; i++)
        {
            if (!kept.ContainsKey(i))
                Remove(holder, i, lastKept, moved.Contains(i));
        }
        // But for a comma on a line of its own, which may be all that has the comments after it on a line of that one's.
        if (lastKept >= 0 && lastKept < members.Count - 1 && plan[^1].Old == lastKept && !trailing && LinesIn(members[lastKept].End, Comma(holder, lastKept)) == 0)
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

    /// <summary>Makes a file of one object a list of it and another, the object's own text as it was.</summary>
    public void Wrap(JsonSpan root, JsonObject added)
    {
        Change(root.Start, root.Start, "[" + style.NewLine);
        Change(root.End, root.End, "," + style.NewLine + style.Indent + JsonLayout.Fit(added, style, style.Indent, style.Indent.Length) + style.NewLine + "]");
    }

    private void Insert(JsonSpan holder, int after, List<Planned> added, bool last, bool trailing)
    {
        var members = holder.Members;
        var comma = after >= 0 ? Comma(holder, after) : -1;
        var (lineEnds, end) = after >= 0 ? Beside(holder, after) : LineRest(holder.Start + 1, GapEnd(holder, 0));
        var follows = after + 1 < members.Count;
        // Beside what it follows: on a line of its own where that has one, or has a comment that would be taken for the new one's, else on the same line.
        var ownLine = after < 0 || follows ? lineEnds : StartsLine(text, members[after].Start) || Comments(comma >= 0 ? comma + 1 : members[after].End, end).Any(c => comma >= 0 || c.ToLineEnd);
        var model = after >= 0 && StartsLine(text, members[after].Start) ? after : members.FindIndex(m => StartsLine(text, m.Start));
        var indent = model >= 0 ? LineIndent(text, members[model].Start) : LineIndent(text, holder.Start) + (ownLine ? style.Indent : "");
        var siblings = members.Where(m => m.Value.Kind is JsonTokenType.StartObject or JsonTokenType.StartArray).ToList();
        var alike = holder != _file && holder.Kind == JsonTokenType.StartArray && siblings.Count > 0 && siblings.All(OnOneLine);

        string Text(Planned p)
        {
            var name = p.Name is null ? "" : JsonLayout.Name(p.Name) + ": ";
            var line = JsonLayout.OneLine(p.Want);
            if (ownLine ? alike && JsonLayout.Fits(p.Want, line, indent.Length - JsonLayout.Width) : after < 0 || OnOneLine(members[after]))
                return name + line;
            return name + JsonLayout.Fit(p.Want, style, indent, indent.Length + name.Length);
        }

        var put = new StringBuilder();
        // Whether what's put ends in a comment that takes the rest of its line, and whether it's at the start of a line.
        var (inComment, atLine) = (false, false);
        for (var i = 0; i < added.Count; i++)
        {
            var separator = i == added.Count - 1 && last && !trailing ? "" : ",";
            var (above, body) = ("", "");
            if (added[i].From >= 0)
                (above, body, inComment) = Moved(holder, added[i], separator, ownLine);
            else
                (body, inComment) = (Text(added[i]) + separator, false);
            if (!ownLine && i == 0 && after >= 0 && comma < 0)
                put.Append(',');
            // A comment above it is on a line of its own still, as it would be taken for the last one's at the end of that's.
            if (ownLine || above.AsSpan().ContainsAny('\n', '\r') && !atLine)
                put.Append(style.NewLine).Append(indent);
            else if (!atLine && (after >= 0 || i > 0))
                put.Append(' ');
            put.Append(above).Append(body);
            atLine = !ownLine && inComment;
            if (atLine)
                put.Append(style.NewLine).Append(indent);
        }
        if (ownLine)
        {
            if (after >= 0 && comma < 0)
                Change(members[after].End, members[after].End, ",");
            // What closes the list, on the line of its last element, isn't to join a comment.
            if (last && inComment && members.Count > 0 && !Beside(holder, members.Count - 1).LineEnds)
                put.Append(style.NewLine).Append(LineIndent(text, holder.Start));
            if (after < 0 && members.Count == 0)
            {
                // After the comments in an empty list.
                end = LineStart(holder.End - 1) is var line && line > end ? NewLineBefore(line) : end;
            }
            Change(end, end, put.ToString());
        }
        else if (after < 0)
        {
            var at = members.Count > 0 ? Lead(holder, 0) : holder.End - 1;
            Change(at, at, put + (atLine || last && members.Count > 0 ? "" : " "));
        }
        else
        {
            Change(end, end, put.ToString());
        }
    }

    /// <summary>
    /// The text of an element that's elsewhere in the list now, changed as it's to be: the comments above it, itself with the comments beside it and the comma, and whether it ends in
    /// a comment that takes the rest of the line.
    /// </summary>
    /// <param name="ownLine">Whether nothing else is to follow on its line. Something may otherwise, which a comment after the comma would be taken to be about.</param>
    private (string Above, string Body, bool InComment) Moved(JsonSpan holder, Planned p, string separator, bool ownLine)
    {
        var member = holder.Members[p.From];
        var rewriter = new JsonRewriter(text, style);
        rewriter.Value(member.Value, p.Was, p.Want, OnOneLine(holder));
        var changed = rewriter.Result();
        var value = Encoding.UTF8.GetString(changed, member.Start, member.End - member.Start + changed.Length - text.Length);

        var (above, comma, end) = (Lead(holder, p.From), Comma(holder, p.From), Beside(holder, p.From).End);
        if (comma < 0 || Comments(member.End, comma).Count == 0)
        {
            var from = comma < 0 ? member.End : comma + 1;
            var comments = Comments(from, end);
            var toLineEnd = comments.Count > 0 && comments[^1].ToLineEnd;
            var beside = comments.Count == 0 ? "" : Raw(from, comments[^1].End);
            // A comment that something can follow goes before the comma, where it's about this one whatever does.
            return (Raw(above, member.Start), toLineEnd || ownLine && comma >= 0 ? value + separator + beside : value + beside + separator, toLineEnd);
        }
        // Comments before the comma, which may be on a line of its own.
        var (first, then) = (Comments(member.End, comma), Comments(comma + 1, end));
        if (then.Count > 0)
        {
            var toLineEnd = then[^1].ToLineEnd;
            // On a line of its own the comma stays, even where it's the last, as it's all that has the comments after it on a line of this one's. Nothing else is to be on that either.
            if (LinesIn(member.End, comma) > 0)
                return (Raw(above, member.Start), value + Raw(member.End, then[^1].End), toLineEnd || !ownLine);
            var beside = Raw(comma + 1, then[^1].End);
            return (Raw(above, member.Start), value + Raw(member.End, comma) + (toLineEnd || ownLine ? separator + beside : beside + separator), toLineEnd);
        }
        return separator.Length == 0 ? (Raw(above, member.Start), value + Raw(member.End, first[^1].End), first[^1].ToLineEnd)
            : (Raw(above, member.Start), value + Raw(member.End, comma) + separator, false);
    }

    /// <summary>Takes a member out, with what's beside it, or where it <paramref name="moves"/>, what's above it too.</summary>
    /// <param name="lastKept">The last of the members that stays where it is, or -1 for none.</param>
    private void Remove(JsonSpan holder, int index, int lastKept, bool moves)
    {
        var member = holder.Members[index];
        var from = moves ? Lead(holder, index) : member.Start;
        var isLast = index == holder.Members.Count - 1;
        var (lineEnds, end) = Beside(holder, index);
        if (StartsLine(text, from) && (lineEnds || isLast))
        {
            var start = NewLineBefore(LineStart(from));
            // What closes the list can't join a line that ends in a comment.
            if (!lineEnds && Enumerable.Range(lastKept + 1, index - lastKept).Any(i => Comments(GapStart(holder, i), i == index ? start : GapEnd(holder, i)).Any(c => c.ToLineEnd)))
                start = from;
            // Not two blank lines, nor one before the end, where it stood between them.
            if (lineEnds && IsBlankLine(start) && (IsBlankAfter(end) || NextLineStart(end) is var next && SkipSpaces(next) == holder.End - 1))
                start = NewLineBefore(LineStart(start));
            Change(start, end, "");
            return;
        }
        if (index > lastKept)
        {
            var start = from;
            while (start > holder.Start + 1 && text[start - 1] is (byte)' ' or (byte)'\t')
                start--;
            Change(start, end, "");
        }
        else
        {
            Change(from, lineEnds ? end : SkipSpaces(end), "");
        }
    }

    // ---- The text between members ----------------------------------------------------------------------------------------

    // Gap i is before member i, and the last one is before the closing bracket.
    private static int GapStart(JsonSpan holder, int i) => i == 0 ? holder.Start + 1 : holder.Members[i - 1].End;

    private static int GapEnd(JsonSpan holder, int i) => i < holder.Members.Count ? holder.Members[i].Start : holder.End - 1;

    /// <summary>
    /// Where a member starts with the comments that are about it: those right above it, with no blank line between, or before it on its line. One above a blank line, or on the line that
    /// opens the list, is about what's there rather than the one member.
    /// </summary>
    private int Lead(JsonSpan holder, int member)
    {
        var from = member > 0 ? Beside(holder, member - 1).End : LineRest(holder.Start + 1, GapEnd(holder, 0)) is (true, var line) ? line : holder.Start + 1;
        var start = holder.Members[member].Start;
        foreach (var comment in Enumerable.Reverse(Comments(from, start)))
        {
            if (LinesIn(comment.End, start) > 1)
                break;
            start = comment.Start;
        }
        return start;
    }

    /// <summary>
    /// Where a member ends with its comma and the comments that are about it: those to the end of its line where nothing else is on it, and whether that's so. Before another member on the
    /// line, a comment after the comma is about that one.
    /// </summary>
    private (bool LineEnds, int End) Beside(JsonSpan holder, int member)
    {
        var comma = Comma(holder, member);
        var (from, limit) = (comma >= 0 ? comma + 1 : holder.Members[member].End, GapEnd(holder, member + 1));
        var (lineEnds, end) = LineRest(from, limit);
        return lineEnds ? (true, end) : (false, member == holder.Members.Count - 1 && Comments(from, limit) is [.., var comment] ? comment.End : from);
    }

    /// <summary>The comments between members, from one place to another.</summary>
    private List<(int Start, int End, bool ToLineEnd)> Comments(int from, int to)
    {
        var comments = new List<(int, int, bool)>();
        for (var at = from; at < to;)
        {
            if (text[at] != '/')
            {
                at++;
                continue;
            }
            comments.Add((at, CommentEnd(at), text[at + 1] == '/'));
            at = CommentEnd(at);
        }
        return comments;
    }

    /// <summary>How many lines end between two places.</summary>
    private int LinesIn(int from, int to)
    {
        var lines = 0;
        for (var at = from; at < to; at = text[at] is (byte)'\n' or (byte)'\r' ? NextLineStart(at) : at + 1)
            lines += text[at] is (byte)'\n' or (byte)'\r' ? 1 : 0;
        return lines;
    }

    private string Raw(int from, int to) => Encoding.UTF8.GetString(text, from, to - from);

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

    private bool OnOneLine(JsonMember member) => OnOneLine(member.Value);

    private bool OnOneLine(JsonSpan span) => text.AsSpan(span.Start, span.End - span.Start).IndexOfAny((byte)'\n', (byte)'\r') < 0;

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
