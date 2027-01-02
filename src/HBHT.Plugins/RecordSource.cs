using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// Where a mod's record or patch is written (<see cref="PluginSet.Sources"/>): an object in one of its files. The base plugin's aren't kept,
/// as nothing edits them.
/// </summary>
/// <param name="File">From the plugin's folder, with forward slashes: <c>records/quest.json</c>.</param>
/// <param name="Index">The object's place in the file's array, from 0, or null where the file is the object alone.</param>
/// <param name="IsPatch">Whether it patches the record rather than defines it.</param>
/// <param name="Paths">The setter paths it set (<see cref="FieldConflict.Path"/>): a new record's fields, or what the patch touched.</param>
public sealed record RecordSource(Plugin Plugin, string File, int? Index, bool IsPatch, IReadOnlyList<string> Paths)
{
    public string FullPath => Path.Combine(Plugin.Directory, File);

    /// <summary>What the object says, as it was merged.</summary>
    internal JsonObject? Says { get; init; }
}

/// <summary>Finds the lines that files' objects start on, reading each file once. Only a problem asks for one, so a clean load never does.</summary>
internal sealed class SourceLines
{
    private readonly Dictionary<(string Directory, string File), (int Root, List<int> Elements)> _files = [];

    /// <summary>The line, from 1, where the object at <paramref name="index"/> of a file's array starts, or with none the file's one object; null if it can't be found.</summary>
    public int? Of(Plugin plugin, string file, int? index)
    {
        if (!_files.TryGetValue((plugin.Directory, file), out var lines))
            _files[(plugin.Directory, file)] = lines = Read(plugin, file);
        if (index is { } i)
            return i < lines.Elements.Count ? lines.Elements[i] : null;
        return lines.Root > 0 ? lines.Root : null;
    }

    private static (int Root, List<int> Elements) Read(Plugin plugin, string file)
    {
        var root = 0;
        var elements = new List<int>();
        try
        {
            var bytes = plugin.ReadJson(file).Span;
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var (line, counted) = (1, 0);
            while (reader.Read())
            {
                if (reader.CurrentDepth > 1 || reader.TokenType is JsonTokenType.EndArray or JsonTokenType.EndObject or JsonTokenType.PropertyName)
                    continue;
                var start = (int)reader.TokenStartIndex;
                line += bytes[counted..start].Count((byte)'\n');
                counted = start;
                if (reader.CurrentDepth == 0)
                    root = line;
                else
                    elements.Add(line);
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // What was found before it stands.
        }
        return (root, elements);
    }
}

/// <summary>
/// What loading left out, as far as it can tell, so that a problem that only follows from it, such as a reference to a record it skipped,
/// is counted rather than listed beside its cause (docs/systems/plugins.md#when-a-mod-is-broken).
/// </summary>
internal sealed partial class LostRecords
{
    /// <summary>A copy, for a plugin loaded over what these were lost from.</summary>
    public LostRecords Copy()
    {
        var copy = new LostRecords();
        copy._broken.UnionWith(_broken);
        copy._missing.UnionWith(_missing);
        copy._off.UnionWith(_off);
        copy._cycle.UnionWith(_cycle);
        copy._records.UnionWith(_records);
        copy._misspelt.UnionWith(_misspelt);
        copy._elements.UnionWith(_elements);
        return copy;
    }

    /// <summary>Whether two loads lost the same.</summary>
    public bool Same(LostRecords other) => _broken.SetEquals(other._broken) && _missing.SetEquals(other._missing) && _cycle.SetEquals(other._cycle)
        && _records.SetEquals(other._records) && _misspelt.SetEquals(other._misspelt) && _elements.SetEquals(other._elements);

    private readonly HashSet<string> _broken = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);
    private readonly HashSet<string> _off = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cycle = new(StringComparer.Ordinal);
    private readonly HashSet<RecordId> _records = [];
    // Records whose IDs don't parse, by namespace and key: the type is what's most often misspelt, and a reference elsewhere may have it right.
    private readonly HashSet<(string Namespace, string Key)> _misspelt = [];
    private readonly HashSet<(RecordId? Record, string Key)> _elements = [];

    [GeneratedRegex("\"id\"\\s*:\\s*\"([^\"\\\\\\s]+)\"")]
    private static partial Regex IdField();

    [GeneratedRegex("\"index\"\\s*:\\s*\"([a-z0-9_]+:[A-Za-z0-9_]+)\"")]
    private static partial Regex NameField();

    /// <summary>A plugin that's installed but can't be opened, by its folder's name.</summary>
    public void AddBroken(string plugin) => _broken.Add(plugin);

    /// <summary>The same plugin by the ID its <c>plugin.json</c> seems to give.</summary>
    public void AddManifest(string text)
    {
        if (IdField().Match(text) is { Success: true } id)
            _broken.Add(id.Groups[1].Value);
    }

    /// <summary>A mod the player turned off (<see cref="Installed.ModChoices"/>).</summary>
    public void AddOff(string plugin) => _off.Add(plugin);

    public bool IsOff(string plugin) => _off.Contains(plugin);

    /// <summary>A plugin another needs, which isn't there.</summary>
    public void AddMissing(string plugin) => _missing.Add(plugin);

    /// <summary>Plugins that each load after the others, so that one loads before what it needs.</summary>
    public void AddCycle(IEnumerable<string> plugins) => _cycle.UnionWith(plugins);

    public void Add(RecordId record) => _records.Add(record);

    /// <summary>An element that a patch to a record would have added to a keyed list.</summary>
    public void AddElement(RecordId record, string key) => _elements.Add((record, key));

    /// <summary>A record by the ID its file gives it, which may not parse.</summary>
    public void AddUnparsed(string id)
    {
        if (RecordId.TryParse(id, out var parsed))
            _records.Add(parsed);
        else if (id.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon && id.IndexOf('/', colon) is > 0 and var slash)
            _misspelt.Add((id[..colon], id[(slash + 1)..]));
    }

    /// <summary>What a file that doesn't parse seems to hold: the records it defines, and the names of the elements its patches add.</summary>
    public void AddText(string text)
    {
        foreach (Match id in IdField().Matches(text))
            AddUnparsed(id.Groups[1].Value);
        foreach (Match name in NameField().Matches(text))
            _elements.Add((null, name.Groups[1].Value));
    }

    /// <summary>Whether a plugin is installed but couldn't be opened.</summary>
    public bool IsBroken(string plugin) => _broken.Contains(plugin);

    /// <summary>Whether two plugins are in a cycle, so that either may load without the other.</summary>
    public bool InCycle(string plugin, string other) => _cycle.Contains(plugin) && _cycle.Contains(other);

    /// <summary>Whether a record, map object or asset that no plugin has is one that loading left out.</summary>
    public bool Has(RecordId id)
    {
        if (IsLost(id.Namespace) || _records.Contains(id) || _misspelt.Contains((id.Namespace, id.Key)))
            return true;
        if (id.Type != RecordTypes.MapObject)
            return false;
        var chunk = ChunkRecord.ChunkOf(id);
        return Has(chunk) || HasElement(chunk, ChunkRecord.KeyOf(id));
    }

    /// <summary>Whether an element that isn't in a record's keyed list is one that loading left out.</summary>
    public bool HasElement(RecordId record, string key) => _elements.Contains((record, key)) || _elements.Contains((null, key))
        || PositionalLists.IsName(key, out var plugin) && IsLost(plugin);

    /// <summary>
    /// Whether a setter path is in an element a plugin named that loading left out, such as <c>objects[mymod:door].arrival</c>. One under a
    /// number isn't taken for it, as two mods may each have used the number.
    /// </summary>
    public bool HasElementAt(RecordId record, string path)
    {
        var open = path.IndexOf('[', StringComparison.Ordinal);
        var close = open < 0 ? -1 : path.IndexOf(']', open);
        return close > 0 && path[(open + 1)..close] is var key && PositionalLists.IsName(key, out _) && HasElement(record, key);
    }

    // The base game is always there: a broken folder that calls itself by its ID takes nothing with it.
    private bool IsLost(string plugin) => plugin != RecordId.BaseNamespace && (_broken.Contains(plugin) || _missing.Contains(plugin));
}
