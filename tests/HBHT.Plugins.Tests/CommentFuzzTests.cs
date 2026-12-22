using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Tests;

/// <summary>
/// An author's comments in a list of the mod's, however it's laid out, as its elements are moved, taken out, changed and added (docs/systems/mod-writer.md#the-authors-text). Each comment
/// has its own words, and whose it is is read off the text before and after by the rule's words rather than the writer's code. The seeds are fixed; set <c>HBHT_FUZZ</c> to a number of
/// rounds to run that many instead.
/// </summary>
public sealed partial class CommentFuzzTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public CommentFuzzTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", """{ "id": "aidyn:flag/1" }"""));
        _temp.AddRaw(BasePlugin.Folder, TempPlugins.Manifest("aidyn"));
    }

    public void Dispose() => _temp.Dispose();

    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("HBHT_FUZZ"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 3000;

    [Fact]
    public void EveryCommentStaysWithWhatItsAbout()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, Rounds, seed =>
        {
            try
            {
                Round(seed);
            }
            catch (Exception e)
            {
                failures.Add($"Seed {seed}: {e}");
            }
        });
        Assert.True(failures.IsEmpty, string.Join("\n\n", failures.OrderBy(f => f.Length).Take(4)) + $"\n\n{failures.Count} failed.");
    }

    /// <summary>A list of the mod's own: its record without the list, the list's name, an element by its number, and what tells one from another.</summary>
    /// <param name="IsKeyed">Whether an element is told by its key, so that one that's moved and changed is still known.</param>
    private sealed record Kind(string Id, string Fields, string List, Func<int, string> Element, Func<JsonNode, string> Key, bool IsKeyed);

    private static readonly Kind[] Kinds =
    [
        new("mm:spell/s", "\"name\": \"S\"", "effects", n => $$"""{ "type": "lua", "script": "mm", "handler": "h{{n}}" }""", e => (string)e["handler"]!, false),
        new("mm:script/s", "\"number\": 0, \"mode\": \"Conversation\"", "nodes", n => $$"""{ "index": {{n}}, "kind": "Line", "text": "Well, // {{n}}?" }""", e => e["index"]!.ToJsonString(), true),
        new("mm:chunk/s", "\"mapSet\": \"aidyn:mapset/0\"", "shows", n => $"\"mm:chunk/e{n}\"", e => (string)e!, false),
    ];

    private void Round(int seed)
    {
        var random = new Random(seed);
        var kind = Kinds[random.Next(Kinds.Length)];
        var id = RecordId.Parse(kind.Id);
        var next = random.Next(1, 6);
        var newLine = random.Next(3) == 0 ? "\r\n" : "\n";
        var text = $"[{newLine}  {{ \"id\": \"{kind.Id}\", {kind.Fields},{newLine}    \"{kind.List}\": {new Author(random, newLine).List([.. Enumerable.Range(0, next).Select(kind.Element)])} }}{newLine}]{newLine}";
        var name = $"round{seed}";
        var folder = _temp.Add(name, ["aidyn"], ("a.json", text));
        // Its folder is named for its round, so that they go side by side, and it's in a folder of its own to be called mm.
        var directory = Path.Combine(folder, "in", "mm");
        Directory.CreateDirectory(Path.Combine(directory, "records"));
        File.WriteAllText(Path.Combine(directory, "plugin.json"), TempPlugins.Manifest("mm", "aidyn"));
        File.WriteAllText(Path.Combine(directory, "records", "a.json"), text);
        var mod = ModProject.Open(directory, [Path.Combine(_temp.Root, BasePlugin.Folder)]);
        for (var step = 0; step < 5; step++)
        {
            var was = Read(text, kind);
            var record = mod.GetJson(id)!;
            var list = record[kind.List] as JsonArray ?? [];
            record[kind.List] = list;
            var said = Edit(list, kind, random, ref next);
            mod.Set(id, record);
            var now = Encoding.UTF8.GetString(mod.Snapshot().Files!["records/a.json"]);
            // An empty list is no field, and what was in it goes with it.
            if (list.Count > 0)
                Hold(was, Read(now, kind), said, text, now);
            text = now;
        }
    }

    private static string Edit(JsonArray list, Kind kind, Random random, ref int next)
    {
        var said = new List<string>();
        // Where nothing but likeness tells one from another, one taken out as another is put in, or changed as others move, may be taken for it.
        var what = random.Next(4);
        for (var edits = random.Next(1, 4); edits > 0; edits--)
        {
            switch (kind.IsKeyed ? random.Next(4) : what)
            {
                case 0 when list.Count > 1:
                    var from = random.Next(list.Count);
                    var moved = list[from]!.DeepClone();
                    list.RemoveAt(from);
                    var to = random.Next(list.Count + 1);
                    list.Insert(to, moved);
                    said.Add($"move {kind.Key(moved)} from {from} to {to}");
                    break;
                case 1 when list.Count > 0:
                    said.Add($"take out {kind.Key(list[^1]!)}");
                    var at = random.Next(list.Count);
                    said[^1] = $"take out {kind.Key(list[at]!)}";
                    list.RemoveAt(at);
                    break;
                case 2:
                    list.Insert(random.Next(list.Count + 1), JsonNode.Parse(kind.Element(next)));
                    said.Add($"add {next++}");
                    break;
                case 3 when list.Count > 0 && list[random.Next(list.Count)] is JsonObject o:
                    o[kind.IsKeyed ? "text" : "script"] = $"new {random.Next(100)}";
                    said.Add($"change {kind.Key(o)}");
                    break;
            }
        }
        return string.Join(", ", said);
    }

    // ---- What must hold --------------------------------------------------------------------------------------------------

    private enum Place { Above, Beside, In }

    /// <param name="Of">The element it's about, by its key, or null for the list.</param>
    private sealed record Comment(string Words, string? Of, Place Place);

    private static void Hold((List<string> Elements, List<Comment> Comments) was, (List<string> Elements, List<Comment> Comments) now, string said, string before, string after)
    {
        void Check(bool holds, string what) => Assert.True(holds, $"{what}, after: {said}\n{before}\nbecame\n{after}");
        foreach (var words in now.Comments.GroupBy(c => c.Words).Where(g => g.Count() > 1))
            Check(false, $"{words.Key} is there twice");
        Check(now.Comments.All(c => was.Comments.Any(w => w.Words == c.Words)), "a comment has other words");
        foreach (var comment in was.Comments)
        {
            var there = now.Comments.Find(c => c.Words == comment.Words);
            if (comment.Of is null || now.Elements.Contains(comment.Of))
                Check(there == comment, $"{comment} is {there?.ToString() ?? "gone"}");
            else if (comment.Place == Place.Above)
                Check(there is not null, $"{comment} is gone with what's taken out");
            else
                Check(there is null, $"{comment} is left behind as {there}");
        }
        // Several about one element are in the order they were.
        foreach (var of in was.Comments.Where(c => c.Of is not null && now.Elements.Contains(c.Of)).GroupBy(c => c.Of))
            Check(of.SequenceEqual(now.Comments.Where(c => c.Of == of.Key && of.Contains(c))), $"those about {of.Key} are in another order");
    }

    /// <summary>
    /// The list in a file's text, by what's said of whose a comment is: beside an element to the end of its line, or up to its comma; right above it or before it on its line; and the
    /// list's on the line that opens it, above a blank line, or after the last.
    /// </summary>
    private static (List<string> Elements, List<Comment> Comments) Read(string text, Kind kind)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true });
        while (reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals(kind.List))
        {
            if (!reader.Read())
                return ([], []);
        }
        while (reader.TokenType != JsonTokenType.StartArray)
            reader.Read();
        var (depth, open) = (reader.CurrentDepth, (int)reader.BytesConsumed);
        // The text of the list with every element an E and every comment a C, whatever's in them.
        var bare = new StringBuilder();
        var (elements, comments) = (new List<string>(), new List<Comment>());
        var words = new List<string>();
        var copied = open;
        void Skip(int start, int end, char mark)
        {
            bare.Append(Encoding.UTF8.GetString(bytes, copied, start - copied)).Append(mark);
            copied = end;
        }
        while (reader.Read() && reader.CurrentDepth > depth)
        {
            var start = (int)reader.TokenStartIndex;
            if (reader.TokenType == JsonTokenType.Comment)
            {
                // The reader's end of one to the end of its line may be past that.
                words.Add(Encoding.UTF8.GetString(bytes, start, (int)reader.BytesConsumed - start).TrimEnd('\r', '\n'));
                Skip(start, start + Encoding.UTF8.GetByteCount(words[^1]), 'C');
                continue;
            }
            reader.Skip();
            var end = (int)reader.BytesConsumed;
            elements.Add(kind.Key(JsonNode.Parse(bytes.AsSpan(start, end - start), documentOptions: PluginJson.DocumentOptions)!));
            foreach (Match inside in Words().Matches(Encoding.UTF8.GetString(bytes, start, end - start)))
                comments.Add(new Comment(inside.Value, elements[^1], Place.In));
            Skip(start, end, 'E');
        }
        bare.Append(Encoding.UTF8.GetString(bytes, copied, (int)reader.TokenStartIndex - copied));

        var list = bare.ToString().ReplaceLineEndings("\n");
        var (element, comment) = (-1, 0);
        for (var i = 0; i < list.Length; i++)
        {
            if (list[i] == 'E')
                element++;
            if (list[i] != 'C')
                continue;
            var (before, rest) = (list[..i], list[(i + 1)..]);
            var said = words[comment++];
            var isLast = element == elements.Count - 1;
            comments.Add(Beside().IsMatch(before) && (isLast ? RestOfLine() : RestOfLineOrComma()).IsMatch(rest)
                    || element >= 0 && (!isLast || rest.Contains(',', StringComparison.Ordinal)) && before[before.LastIndexOf('E')..] is var since && !since.Contains(',', StringComparison.Ordinal)
                ? new Comment(said, elements[element], Place.Beside)
                : Opens().IsMatch(before) && LineEnds().IsMatch(rest) || !Above().IsMatch(rest)
                ? new Comment(said, null, Place.Above)
                : new Comment(said, elements[element + 1], Place.Above));
        }
        return (elements, comments);
    }

    [GeneratedRegex(@"/\*#\d+.*?\*/|//#\d+[^\r\n]*")]
    private static partial Regex Words();

    // On an element's line, or its comma's, where that's on another.
    [GeneratedRegex(@"E([C \n]*,)?[C ]*$")]
    private static partial Regex Beside();

    [GeneratedRegex(@"^[C ]*(,[C ]*)?(\n|$)")]
    private static partial Regex RestOfLine();

    [GeneratedRegex(@"^[C ]*(,[C ]*)?(\n|$)|^[C ]*,")]
    private static partial Regex RestOfLineOrComma();

    [GeneratedRegex(@"^[C ]*$")]
    private static partial Regex Opens();

    [GeneratedRegex(@"^[C ]*\n")]
    private static partial Regex LineEnds();

    // Right above an element, or before it on its line, with no blank line between.
    [GeneratedRegex(@"^([C ]*\n(?! *\n))*[C ]*E")]
    private static partial Regex Above();

    // ---- The author ------------------------------------------------------------------------------------------------------

    /// <summary>Writes lists as people do, and some as nobody would.</summary>
    private sealed class Author(Random random, string newLine)
    {
        private int _comments;

        private bool Now(int oneIn) => random.Next(oneIn) == 0;

        private string Block() => Now(8) ? $"/*#{_comments++} two,{newLine}      lines ] */" : $"/*#{_comments++} \"a\": [1, */";

        private string Line() => $"//#{_comments++} it's }} \"so, {newLine}";

        public string List(IReadOnlyList<string> elements)
        {
            var text = new StringBuilder("[");
            const string indent = "      ";
            // Mostly one or the other: a line for each, or all on one.
            var apart = random.Next(5) switch { 0 => 100, 1 => 2, _ => 1 };
            var fresh = Now(apart);
            if (fresh)
                text.Append(Now(4) ? " " + (Now(2) ? Block() + newLine : Line()) : newLine);
            for (var i = 0; i < elements.Count; i++)
            {
                if (fresh)
                {
                    if (Now(6))
                        text.Append(newLine);
                    for (; Now(7);)
                        text.Append(indent).Append(Line()).Append(Now(2) ? "" : indent + Line()).Append(newLine);
                    for (; Now(3);)
                        text.Append(indent).Append(Now(3) ? Block() + (Now(2) ? newLine : "") : Line());
                    text.Append(indent);
                }
                else if (i > 0)
                {
                    text.Append(' ');
                }
                if (Now(8))
                    text.Append(Block()).Append(' ');
                text.Append(elements[i][0] == '{' && Now(4) ? "{ " + (Now(3) ? Line() + indent : Block()) + elements[i][1..] : elements[i]);
                if (Now(10))
                    text.Append(' ').Append(Now(4) ? Line() + indent : Block());
                var isLast = i == elements.Count - 1;
                if (!isLast || Now(4))
                    text.Append(',');
                fresh = Now(apart);
                if (fresh)
                    text.Append(Now(3) ? " " + (Now(3) ? Block() + newLine : Line()) : newLine);
                if (isLast && fresh && Now(4))
                    text.Append(indent).Append(Line());
            }
            return text.Append(fresh ? "    ]" : "]").ToString();
        }
    }
}
