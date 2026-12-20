using System.Globalization;
using System.Text;
using HBHT.Plugins;
using HBHT.Plugins.Records;

/// <summary>
/// A flag's entry in the quest index, as text: what sets, clears and reads it, with each script's
/// nearest line and where it's started from, and each trigger's event.
/// </summary>
internal sealed class FlagReport
{
    private readonly PluginSet _plugins;
    private readonly PluginCatalog _catalog;
    private readonly QuestIndex _index;

    public FlagReport(PluginSet plugins, QuestIndex index) : this(PluginCatalog.Build(plugins), index)
    {
    }

    public FlagReport(PluginCatalog catalog, QuestIndex index)
    {
        (_catalog, _index) = (catalog, index);
        var plugins = _plugins = catalog.Plugins;
        Flags = [.. plugins.InOrder(plugins.All<FlagRecord>(RecordTypes.Flag), f => f.Id)];
        Journal = [.. plugins.InOrder(plugins.All<JournalRecord>(RecordTypes.Journal), j => j.Id)];
    }

    /// <summary>Every flag, the base game's by number, then each mod's.</summary>
    public IReadOnlyList<FlagRecord> Flags { get; }

    /// <summary>Every journal entry, the base game's by number, then each mod's.</summary>
    private IReadOnlyList<JournalRecord> Journal { get; }

    /// <summary>A base record's number, or a mod's whole ID, whose key is a name.</summary>
    private static string Number(RecordId id) => id.Namespace == RecordId.BaseNamespace ? id.Key : id.ToString();

    public string Describe(RecordId id)
    {
        var s = new StringBuilder();
        var number = Number(id);
        if (_plugins.TryGet<FlagRecord>(id) is not { } flag)
        {
            return $"Flag {number}: no flag. No plugin has it" + (id.Namespace == RecordId.BaseNamespace
                ? ": the base game has a record only for a flag something names, and nothing in 1.0's data or code names this one." : ".");
        }
        if (flag.Formula is { } formula)
            s.AppendLine(CultureInfo.InvariantCulture, $"Flag {number}: derived, {formula.Describe()}{(formula.Inputs.Count > 0 ? "; inputs " : "")}{string.Join(", ", formula.Inputs.Select(Number))}");
        else
            s.AppendLine(CultureInfo.InvariantCulture, $"Flag {number}: plain, starts {(flag.Initial ? "set" : "clear")}");
        if (flag.Label is { } label)
            s.AppendLine(label);

        if (flag.Journal is { } listed && Journal.FirstOrDefault(j => j.Id == listed) is { } entry)
            s.AppendLine(CultureInfo.InvariantCulture, $"Journal {Number(entry.Id)}, listed while set, and its new-entry notice: {entry.Text.Trim()}");

        var uses = _index.UsesOf(id);
        var writes = uses.Where(u => u.Access != FlagAccess.Read).ToList();
        if (flag.Formula is null || writes.Count > 0)
            Section("Set or cleared by", writes);
        Section("Read by", uses.Where(u => u.Access == FlagAccess.Read));
        return s.ToString();

        void Section(string title, IEnumerable<FlagUse> list)
        {
            var items = list.ToList();
            s.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{title}: {(items.Count == 0 ? "nothing known" : "")}");
            foreach (var use in items)
            {
                s.Append("  ").Append(use.Role);
                if (use.Access == FlagAccess.Clear)
                    s.Append(" (clears)");
                if (use.Inverted)
                    s.Append(" (while clear)");
                s.Append(": ").AppendLine(Where(use.By, use.At));
            }
        }
    }

    /// <summary>A record that uses a flag, as text. For a script, <paramref name="node"/> names the node.</summary>
    private string Where(RecordId by, int? node = null)
    {
        switch (by.Type)
        {
            case RecordTypes.Script when _plugins.TryGet<ScriptRecord>(by) is { } script:
                var where = $"{by} ({script.Mode}){(node is { } n ? $" node {n}" : "")}";
                if (node is { } at && LineNear(script, at) is { Length: > 0 } text)
                    where += $" near \"{Shorten(text)}\"";
                return where + StartedFrom(by);
            case RecordTypes.MapObject:
                return Object(by);
            case RecordTypes.Flag:
                return $"derived flag {Number(by)}";
            default:
                var summary = _catalog.Find(by)?.Summary;
                return (string.IsNullOrEmpty(summary) ? by.ToString() : $"{by} ({summary})") + (by.Type == RecordTypes.Cinematic ? StartedFrom(by) : "");
        }
    }

    private string StartedFrom(RecordId script)
    {
        var starters = _index.StartersOf(script);
        if (starters.Count == 0)
            return ", started by code or nothing";
        return ", started from " + string.Join("; ", starters.Take(3).Select(s => s.By.Type == RecordTypes.Script ? s.By.ToString() : Where(s.By)))
            + (starters.Count > 3 ? $" and {starters.Count - 3} more" : "");
    }

    /// <summary>A map object as text: what it is, where its chunk sits, and its index.</summary>
    private string Object(RecordId mapObject) => $"{_catalog.Describe(mapObject)} (object {ChunkRecord.KeyOf(mapObject)})";

    /// <summary>The node's own text, or the nearest text on the way to it.</summary>
    private static string LineNear(ScriptRecord script, int node)
    {
        var seen = new HashSet<int>();
        var queue = new Queue<int>([node]);
        while (queue.TryDequeue(out var i))
        {
            if (!seen.Add(i) || script.NodeAt(i) is not { } at)
                continue;
            if (at.Text.Length > 0)
                return at.Text;
            foreach (var parent in script.Nodes.Where(n => n.Links?.Contains(i) == true))
                queue.Enqueue(parent.Index);
        }
        return "";
    }

    private static string Shorten(string text)
    {
        text = text.ReplaceLineEndings(" ");
        return text.Length <= 60 ? text : text[..57] + "...";
    }
}
