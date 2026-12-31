using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>
/// The IDs that a rename changes, each with its new one (docs/systems/mod-writer.md#renaming), and how to find them in a record's JSON and in a Lua file. A chunk's new name is in its map objects' IDs
/// too. All of them change at once, so that one can take the name another had.
/// </summary>
public sealed class NewIds
{
    private readonly Dictionary<RecordId, RecordId> _ids;
    // What is found in a text: whole IDs, and what the IDs of a renamed chunk's objects begin with.
    private readonly Dictionary<string, string> _whole = new(StringComparer.Ordinal), _begins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _called = new(StringComparer.Ordinal);
    private readonly Regex _any;

    public NewIds(IReadOnlyDictionary<RecordId, RecordId> ids)
    {
        _ids = new(ids);
        foreach (var (was, now) in ids)
        {
            _whole[was.ToString()] = now.ToString();
            // What a menu calls it.
            if (was.Type is RecordTypes.Flag or RecordTypes.Setting)
                _whole[MenuModels.NameOf(was)] = _called[MenuModels.NameOf(was)] = MenuModels.NameOf(now);
            if (was.Type == RecordTypes.Chunk)
                _begins[ObjectsOf(was)] = ObjectsOf(now);
        }
        // Not within a longer name, and not where a format puts more after it, "mymod:flag/met%d".
        var whole = $@"(?:{string.Join('|', _whole.Keys.Select(Regex.Escape))})(?![A-Za-z0-9_%]|[/:][A-Za-z0-9_])";
        _any = new Regex($"(?<![A-Za-z0-9_])(?:{string.Join('|', _begins.Keys.Select(Regex.Escape).Prepend(whole))})", RegexOptions.CultureInvariant);
    }

    private static string ObjectsOf(RecordId chunk) => $"{chunk.Namespace}:{RecordTypes.MapObject}/{chunk.Key}/";

    /// <summary>Each record that has another ID, with that.</summary>
    public IReadOnlyDictionary<RecordId, RecordId> All => _ids;

    /// <summary>The IDs as they're found in a text: the whole ones, and what those of a chunk's objects begin with.</summary>
    internal IEnumerable<string> Texts => _whole.Keys.Concat(_begins.Keys);

    /// <summary>What a record, or an object of a chunk, is called now, or null for one with the ID it had.</summary>
    public RecordId? For(RecordId id) => _ids.TryGetValue(id, out var now) ? now
        : id.Type == RecordTypes.MapObject && _begins.Count > 0 && For(id.ToString()) is { } text ? RecordId.Parse(text) : null;

    /// <summary>The new ID for a text that's a whole one, or null.</summary>
    public string? For(string text)
    {
        if (_whole.TryGetValue(text, out var now))
            return now;
        foreach (var (was, begins) in _begins)
        {
            if (text.StartsWith(was, StringComparison.Ordinal) && RecordId.TryParse(text, out _))
                return begins + text[was.Length..];
        }
        return null;
    }

    /// <summary>The same with each ID's new one and its old one the other way about, as undoing does.</summary>
    public NewIds Back() => new(_ids.ToDictionary(i => i.Value, i => i.Key));

    /// <summary>These, and then others, as where a step renames one record twice.</summary>
    internal NewIds Then(NewIds next)
    {
        var both = _ids.ToDictionary(i => i.Key, i => next.For(i.Value) ?? i.Value);
        foreach (var (was, now) in next._ids)
        {
            if (!_ids.ContainsValue(was))
                both[was] = now;
        }
        return new NewIds(both);
    }

    // ---- In a text -------------------------------------------------------------------------------------------------------

    /// <summary>Whether any of the IDs are in a text of any kind.</summary>
    internal bool AreIn(string text) => _any.IsMatch(text);

    /// <summary>Where the IDs are in a text of any kind.</summary>
    internal IEnumerable<int> In(string text) => _any.Matches(text).Select(m => m.Index);

    /// <summary>A text of any kind with every ID in it changed.</summary>
    public string InText(string text) => _any.Replace(text, m => _whole.GetValueOrDefault(m.Value) ?? _begins[m.Value]);

    /// <summary>
    /// A Lua file with the IDs in its strings and comments changed, but not one that the file adds to, <c>"mymod:flag/met" .. n</c>: what that comes to is another record's ID, or none
    /// (<see cref="PutTogether"/>).
    /// </summary>
    public string InLua(string source)
    {
        if (!_any.IsMatch(source))
            return source;
        var added = AddedTo(LuaTokens.Of(source)).ToList();
        return _any.Replace(source, m => _begins.TryGetValue(m.Value, out var begins) ? begins : added.Any(t => t.Start < m.Index && t.End == m.Index + m.Length + 1) ? m.Value : _whole[m.Value]);
    }

    /// <summary>The strings in quotes that have something put after them.</summary>
    private static IEnumerable<LuaToken> AddedTo(IReadOnlyList<LuaToken> tokens)
    {
        var words = tokens.Where(t => t.Kind != LuaTokenKind.Comment).ToList();
        return words.Where((t, i) => t is { Kind: LuaTokenKind.String, IsOpen: false } && i + 1 < words.Count && words[i + 1].Is(".."));
    }

    /// <summary>Where a Lua file seems to put one of the IDs together, by its first part, each with that part: a string that something is put after, or that ends or goes on to a format in the middle of an ID.</summary>
    internal IEnumerable<(int At, string Part)> PutTogether(string source)
    {
        var tokens = LuaTokens.Of(source);
        var added = AddedTo(tokens).Select(t => t.Start).ToHashSet();
        foreach (var token in tokens.Where(t => t.Kind == LuaTokenKind.String))
        {
            foreach (var text in Texts)
            {
                var from = text[..(text.IndexOf(':', StringComparison.Ordinal) + 1)];
                if (token.Value.LastIndexOf(from, StringComparison.Ordinal) is not (>= 0 and var at) || at > 0 && LuaTokens.IsNameLetter(token.Value[at - 1]))
                    continue;
                var format = token.Value.IndexOf('%', at);
                var part = token.Value[at..(format < 0 ? token.Value.Length : format)];
                // The base game's namespace alone may be the start of anything.
                if (text.StartsWith(part, StringComparison.Ordinal) && (part.Length > from.Length || !from.StartsWith(RecordId.BaseNamespace, StringComparison.Ordinal)) && (format >= 0 || added.Contains(token.Start) || part[^1] is '/' or ':' or '_'))
                {
                    yield return (token.Start, part);
                    break;
                }
            }
        }
    }

    // ---- In a record -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Has a value of a record's JSON, or of a patch's, name what it names by the new IDs, a map's keys among them, and returns whether any changed. What a field says in words, a label or a line of talk, isn't
    /// a reference, whatever is in it. A map's texts may be: a Lua op's <c>args</c> are.
    /// </summary>
    /// <param name="type">What the value is, or null where that isn't known.</param>
    internal bool Rename(JsonNode? node, FieldType? type) => (_called.Count > 0 && type?.Type == typeof(MenuRecord) && Called(node)) | Named(node, type);

    /// <summary>What a menu shows or goes by of a flag or a setting, in its texts too.</summary>
    private bool Called(JsonNode? node)
    {
        var changed = false;
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o.ToList())
                {
                    if (Text(value) is not { } text)
                        changed |= Called(value);
                    else if (InCalled(text) is { } now)
                        (o[name], changed) = (now, true);
                }
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (Text(a[i]) is not { } text)
                        changed |= Called(a[i]);
                    else if (InCalled(text) is { } now)
                        (a[i], changed) = (now, true);
                }
                break;
        }
        return changed;
    }

    private string? InCalled(string text) => _called.Keys.Any(k => text.Contains(k, StringComparison.Ordinal)) && _any.Replace(text, m => _called.GetValueOrDefault(m.Value, m.Value)) is var now && now != text ? now : null;

    private bool Named(JsonNode? node, FieldType? type)
    {
        var changed = false;
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o.ToList())
                {
                    var of = TypeOf(o, name, type);
                    if (Text(value) is { } text)
                    {
                        if (of?.Kind == FieldKind.Text && type?.Kind != FieldKind.Map || For(text) is not { } now)
                            continue;
                        o[name] = now;
                        changed = true;
                    }
                    else
                    {
                        changed |= Named(value, of);
                    }
                }
                if (o.Any(p => For(p.Key) is not null))
                {
                    var held = o.ToList();
                    o.Clear();
                    foreach (var (name, value) in held)
                    {
                        if (!o.TryAdd(For(name) ?? name, value))
                            throw new ModEditException($"One list names both {name} and {For(name) ?? name}, so they can't become one.");
                    }
                    changed = true;
                }
                break;
            case JsonArray a when type?.Element?.Kind != FieldKind.Text:
                for (var i = 0; i < a.Count; i++)
                {
                    if (Text(a[i]) is not { } text)
                    {
                        changed |= Named(a[i], type?.Element);
                    }
                    else if (For(text) is { } now)
                    {
                        a[i] = now;
                        changed = true;
                    }
                }
                break;
        }
        return changed;
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? text) ? text : null;

    /// <summary>What a field of an object holds. A list that's an object is a patch's operations on it, whose lists are of its elements.</summary>
    private static FieldType? TypeOf(JsonObject o, string name, FieldType? type) => type?.Kind switch
    {
        null => null,
        FieldKind.List => type,
        FieldKind.Map => type.Element,
        _ => (RecordSchema.Find(type.ConcreteOf(o), name) ?? type.Kinds.Select(k => RecordSchema.Find(k.Type, name)).FirstOrDefault(p => p is not null)) is { } property ? FieldType.Of(property) : null,
    };

    // ---- In a file -------------------------------------------------------------------------------------------------------

    /// <summary>A record file with the IDs changed that its objects have and name, and nothing else, and which of its objects that changed; null where none did.</summary>
    internal (byte[] Text, Dictionary<int, JsonObject?> Changes)? In(ModFile file)
    {
        // An escape may hide one, so a file with any is looked through.
        if (file.Error is not null || file.Text.AsSpan().IndexOf((byte)'\\') < 0 && !_any.IsMatch(Encoding.UTF8.GetString(file.Text)))
            return null;
        var (rewriter, changes) = (new JsonRewriter(file.Text, ModProject.DefaultStyle), new Dictionary<int, JsonObject?>());
        foreach (var (o, index) in file.Objects.Select((o, i) => (o, i)))
        {
            if (o.Json is null)
                continue;
            var now = (JsonObject)o.Json.DeepClone();
            if (!Rename(now, o.Id is { } id && RecordTypes.ClassOf(id.Type) is { } type ? FieldType.Of(type) : null))
                continue;
            rewriter.Words(o.Span, o.Json, now);
            changes[index] = now;
        }
        return changes.Count == 0 ? null : (rewriter.Result(), changes);
    }

    /// <summary>A step's new IDs so far, if any, and then others.</summary>
    internal static NewIds Joined(NewIds? first, NewIds then) => first is null ? then : first.Then(then);
}
