namespace HBHT.Plugins;

/// <summary>
/// Something wrong with a plugin, and where to fix it: a <see cref="LoadProblem"/>, for what loading left out, or a
/// <see cref="RecordProblem"/>, for what <see cref="PluginSet.Validate"/> found in a record that loaded.
/// </summary>
/// <param name="Plugin">The ID of the plugin at fault, or where its manifest can't be read, its folder's name.</param>
public abstract record PluginProblem(string Plugin, string Message)
{
    /// <summary>The file to fix, from its plugin's folder, such as <c>records/quest.json</c>; null for a base record, whose files aren't kept.</summary>
    public string? File { get; init; }

    /// <summary>The line in <see cref="File"/>, from 1, where the mistake is, or where the object that holds it starts; null where it isn't known.</summary>
    public int? Line { get; init; }

    /// <summary>The record it's about, or null for one about a file or the plugin itself.</summary>
    public abstract RecordId? About { get; }

    /// <summary><see cref="File"/> and <see cref="Line"/> as <c>records/quest.json:12</c>, or nothing with no file.</summary>
    public string Where => File is null ? "" : Line is { } line ? $"{File}:{line}" : File;

    /// <summary><see cref="Where"/> as a line of the report starts.</summary>
    private protected string Start => File is null ? "" : Where + ": ";
}

/// <summary>
/// What loading left out of the set, and why (docs/systems/plugins.md#when-a-mod-is-broken): a plugin, a file, or one object of a file,
/// a record or a patch.
/// </summary>
/// <param name="Record">The record the object defines or patches, or null where there's none or its ID doesn't parse.</param>
/// <param name="Path">For a patch, the setter path at fault (<see cref="FieldConflict.Path"/>); <paramref name="Message"/> names it too.</param>
public sealed record LoadProblem(string Plugin, string Message, RecordId? Record = null, string Path = "") : PluginProblem(Plugin, Message)
{
    public override RecordId? About => Record;

    public override string ToString() => $"{Start}{(Record is { } record ? $"{record}: " : "")}{Message}";
}

/// <summary>
/// A problem <see cref="PluginSet.Validate"/> found in a record: what's wrong, where (a setter path, <see cref="FieldConflict.Path"/>,
/// or the whole record), the plugin that last set that, which is where to fix it, and what kind of problem it is.
/// </summary>
public sealed record RecordProblem(RecordId Record, string Path, string Plugin, string Message, ProblemKind Kind = ProblemKind.Read)
    : PluginProblem(Plugin, Message)
{
    public override RecordId? About => Record;

    public override string ToString() => $"{Start}{Record}{(Path.Length > 0 ? " " + Path : "")}: {Message}";
}

/// <summary>What kind of problem <see cref="PluginSet.Validate"/> found in a record.</summary>
public enum ProblemKind
{
    /// <summary>The record can't be read as its type: a field it lacks, a kind no discriminator names, a missing field, two elements of one key.</summary>
    Read,
    /// <summary>An ID of a type its field doesn't refer to (<see cref="RefersToAttribute"/>).</summary>
    Reference,
    /// <summary>An ID of a type its field refers to, which no plugin has.</summary>
    Dangling,
    /// <summary>Fields that can't go together, or a value the core can't play (<c>PluginSet.Rules</c> and the rule classes), or a cell two chunks claim.</summary>
    Rule,
}

/// <summary>
/// What's wrong with a plugin set: what loading left out (<see cref="PluginSet.LoadProblems"/>) and what <see cref="PluginSet.Validate"/>
/// found in the records that loaded.
/// </summary>
/// <param name="problems">The records' problems, in record ID order.</param>
/// <param name="load">What loading left out, in load order.</param>
/// <param name="following">How many more problems follow from what loading left out, such as a reference to a record it skipped, and so aren't listed.</param>
public sealed class ValidationReport(IReadOnlyList<RecordProblem> problems, IReadOnlyList<LoadProblem>? load = null, int following = 0)
{
    /// <summary>The records' problems alone, in record ID order. A set that was loaded with mistakes in it has <see cref="Load"/> too.</summary>
    public IReadOnlyList<RecordProblem> Problems { get; } = problems;

    /// <summary>What loading left out: empty for a set loaded by anything but <see cref="PluginSet.LoadWithProblems(IEnumerable{string})"/> and <see cref="PluginSet.LoadInstalledWithProblems"/>.</summary>
    public IReadOnlyList<LoadProblem> Load { get; } = load ?? [];

    /// <summary>How many more problems only follow from <see cref="Load"/>'s, so they'd go as those are fixed. They're counted rather than listed.</summary>
    public int Following { get; } = following;

    /// <summary>Every problem, what loading left out first, as what's in the records may follow from it.</summary>
    public IEnumerable<PluginProblem> All => Load.Concat<PluginProblem>(Problems);

    public int Count => Load.Count + Problems.Count;

    public bool IsClean => Count == 0;

    /// <summary><see cref="Following"/> in words, or null with none.</summary>
    public string? DescribeFollowing() => Following == 0 ? null
        : $"{Following} more only {(Following == 1 ? "follows" : "follow")} from what couldn't be loaded.";

    /// <summary>
    /// The report worded for the player, as <see cref="BasePlugin.Diagnose"/> words an import's: a line per problem under its
    /// plugin, up to <paramref name="limit"/> of them, and how many more there are.
    /// </summary>
    public string Describe(int limit = int.MaxValue)
    {
        if (IsClean)
            return "Every record reads.";
        var lines = new List<string> { $"{Count} {(Count == 1 ? "problem" : "problems")} in the plugins. Fix or remove the plugin:" };
        var shown = 0;
        foreach (var byPlugin in All.GroupBy(p => p.Plugin))
        {
            if (shown >= limit)
                break;
            lines.Add($"{byPlugin.Key}:");
            foreach (var problem in byPlugin)
            {
                if (shown++ >= limit)
                    break;
                lines.Add("  " + problem);
            }
        }
        if (Count > limit)
            lines.Add($"  … and {Count - limit} more.");
        if (DescribeFollowing() is { } following)
            lines.Add(following);
        return string.Join('\n', lines);
    }

    public override string ToString() => Describe();
}
