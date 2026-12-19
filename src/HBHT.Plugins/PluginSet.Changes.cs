using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What working something out looked at in a plugin set, so that it need be worked out again only once one of those has changed
/// (docs/systems/plugins.md#after-an-edit). The set's own members note it, so a new rule is followed without saying what it reads.
/// </summary>
internal sealed class SetReads
{
    [ThreadStatic]
    private static SetReads? _now;

    /// <summary>What's being noted on this thread, or null for nothing, as ever but in <see cref="Note{T}"/>.</summary>
    public static SetReads? Now => _now;

    /// <summary>The records looked into.</summary>
    public HashSet<RecordId> Read { get; } = [];

    /// <summary>The records, map objects and assets asked after, which only their coming and going changes.</summary>
    public HashSet<RecordId> Named { get; } = [];

    /// <summary>The types whose records were gone through.</summary>
    public HashSet<string> Types { get; } = [];

    /// <summary>The Lua files asked for, as an op names them.</summary>
    public HashSet<string> Lua { get; } = [];

    /// <summary>The records and assets whose line in the catalog was looked at, for a view (<see cref="CatalogReads"/>).</summary>
    public HashSet<RecordId> Entries { get; } = [];

    /// <summary>The records asked after what names them, for a view.</summary>
    public HashSet<RecordId> Referred { get; } = [];

    /// <summary>Whether it went through every record or asset.</summary>
    public bool Everything { get; private set; }

    public void NoteEverything() => Everything = true;

    /// <summary>Does something, noting all it looks at on this thread.</summary>
    public T Note<T>(Func<T> work)
    {
        var outer = _now;
        _now = this;
        try
        {
            return work();
        }
        finally
        {
            _now = outer;
        }
    }
}

/// <summary>What a mod's edits changed between two sets with it over the same plugins (<see cref="PluginSet.Since"/>).</summary>
/// <param name="Records">The records the mod says something else of, those it adds and takes away among them.</param>
/// <param name="Named">The records, map objects and assets that came or went, an asset that takes the place of another plugin's among them.</param>
/// <param name="Lua">The Lua files whose text differs, as an op names them.</param>
/// <param name="Lost">Whether loading left something else out, which says which problems only follow from that.</param>
internal sealed record SetChange(IReadOnlySet<RecordId> Records, IReadOnlySet<RecordId> Named, IReadOnlySet<string> Lua, bool Lost)
{
    private readonly HashSet<string> _types = [.. Records.Select(r => r.Type)];

    /// <summary>Whether what was worked out from these may come out otherwise now.</summary>
    public bool Affects(SetReads reads) => reads.Everything && (Records.Count > 0 || Named.Count > 0)
        || Records.Count > 0 && (reads.Read.Overlaps(Records) || reads.Types.Overlaps(_types))
        || Named.Count > 0 && reads.Named.Overlaps(Named)
        || Lua.Count > 0 && reads.Lua.Overlaps(Lua);
}

public sealed partial class PluginSet
{
    private static readonly RecordSchema.KeyedList MapObjectKey = RecordSchema.Properties(typeof(ChunkRecord))["objects"].Keyed!;

    /// <summary>What the last plugin's edits changed since <paramref name="before"/>, a set with it over the same plugins (<see cref="With"/>), or null for a set over others.</summary>
    internal SetChange? Since(PluginSet before)
    {
        if (_below is null || _below != before._below || Plugins[^1].Manifest.Id != before.Plugins[^1].Manifest.Id)
            return null;
        var records = _records.Keys.Union(before._records.Keys).Where(id => !SaysTheSame(before, id)).ToHashSet();
        var named = records.Where(id => HasRecord(id) != before.HasRecord(id)).ToHashSet();
        foreach (var chunk in records.Where(id => id.Type == RecordTypes.Chunk))
        {
            var (now, was) = (Objects(Json(chunk)), Objects(before.Json(chunk)));
            now.SymmetricExceptWith(was);
            foreach (var key in now)
            {
                if (RecordId.TryParse($"{chunk.Namespace}:{RecordTypes.MapObject}/{chunk.Key}/{key}", out var id))
                    named.Add(id);
            }
        }
        // One that takes the place of another's is there either way, but it's another file.
        named.UnionWith(AssetIds.Except(before.AssetIds).Concat(before.AssetIds.Except(AssetIds)));
        return new SetChange(records, named, LuaSince(before), !_lost.Same(before._lost));

        static HashSet<string> Objects(JsonObject? chunk) =>
            chunk?["objects"] is JsonArray objects ? [.. objects.Select(MapObjectKey.KeyOf).OfType<string>()] : [];
    }

    /// <summary>
    /// Takes over the records the edits didn't change, as they were read, so that one that's the same is the same object, which is how a view
    /// tells what it needn't draw again. For a set nothing has been asked of yet.
    /// </summary>
    internal void Adopt(PluginSet before, SetChange change)
    {
        foreach (var id in _records.Keys.Where(id => !change.Records.Contains(id) && before._records.ContainsKey(id)))
            _records[id] = before._records[id];
        foreach (var ((id, type), record) in before._typed)
        {
            if (_records.ContainsKey(id) && !change.Records.Contains(id))
                _typed[(id, type)] = record;
        }
    }

    /// <summary>
    /// Whether the last plugin says the same of a record in both sets, so that it comes out the same. Text for text, as the value 1.0 is the same as
    /// 1 but doesn't read as a whole number.
    /// </summary>
    private bool SaysTheSame(PluginSet before, RecordId id)
    {
        var (now, was) = (Own(this), Own(before));
        return now.Count == was.Count && now.Zip(was).All(p => p.First.IsPatch == p.Second.IsPatch
            && (FileOf(p.First) is { } text && ReferenceEquals(text, FileOf(p.Second)) && p.First.Index == p.Second.Index
                || p.First.Says!.ToJsonString() == p.Second.Says!.ToJsonString()));

        List<RecordSource> Own(PluginSet set) => [.. (set._sources.GetValueOrDefault(id) ?? []).Where(s => s.Plugin == set.Plugins[^1])];
        static byte[]? FileOf(RecordSource source) => source.Plugin.Files?.GetValueOrDefault(source.File);
    }

    private HashSet<string> LuaSince(PluginSet before)
    {
        var (now, was) = (Plugins[^1], before.Plugins[^1]);
        // A folder's files aren't kept, so what they were isn't known.
        if (now.Files is not { } files || was.Files is not { } old)
            return [.. LuaNames(now).Union(LuaNames(was))];
        return [.. files.Keys.Union(old.Keys).Where(f => f.StartsWith(LuaFiles.Folder + "/", StringComparison.Ordinal)
                && !(files.TryGetValue(f, out var a) && old.TryGetValue(f, out var b) && a.AsSpan().SequenceEqual(b)))
            .Select(f => Name(now, f))];

        static string Name(Plugin plugin, string file) => $"{plugin.Manifest.Id}:{file[(LuaFiles.Folder.Length + 1)..]}";

        static IEnumerable<string> LuaNames(Plugin plugin)
        {
            var folder = Path.Combine(plugin.Directory, LuaFiles.Folder);
            return plugin.Files is { } files ? files.Keys.Where(f => f.StartsWith(LuaFiles.Folder + "/", StringComparison.Ordinal)).Select(f => Name(plugin, f))
                : !Directory.Exists(folder) ? []
                : Directory.EnumerateFiles(folder, "*.lua", SearchOption.AllDirectories).Select(f => $"{plugin.Manifest.Id}:{Path.GetRelativePath(folder, f).Replace('\\', '/')}");
        }
    }

    /// <summary>
    /// <see cref="Validate"/> a part at a time: which records have been checked and what was found, carried from a set to the next as a mod is
    /// edited. An edit's records are checked again, and every other whose check looked at something the edit changed (<see cref="SetReads"/>), so once
    /// every record has been checked, each edit's report is the whole one's. Until then it says how many haven't.
    /// </summary>
    /// <remarks>Any thread may check records while another carries the checks on.</remarks>
    internal sealed class SetChecks(PluginSet set)
    {
        private readonly ConcurrentDictionary<RecordId, (RecordCheck Found, SetReads Reads)> _done = new();

        public PluginSet Set => set;

        /// <summary>How many records haven't been checked.</summary>
        public int Left => set.AllIds.Count(id => !_done.ContainsKey(id));

        /// <summary>
        /// The checks for the set after an edit: those it can't have affected. <paramref name="affected"/> are the records of the rest, which had
        /// been checked or are the edit's own.
        /// </summary>
        public SetChecks CarryTo(PluginSet next, SetChange change, out IReadOnlyList<RecordId> affected)
        {
            var carried = new SetChecks(next);
            var again = change.Records.Where(next.HasRecord).ToHashSet();
            foreach (var (id, check) in _done)
            {
                if (change.Records.Contains(id))
                    continue;
                // What was lost only says whether a problem is one or follows from another.
                if (change.Affects(check.Reads) || change.Lost && (check.Found.Problems.Count > 0 || check.Found.Following > 0))
                    again.Add(id);
                else
                    carried._done[id] = check;
            }
            affected = [.. again];
            return carried;
        }

        /// <summary>Checks these records, on as many threads as it takes.</summary>
        public void Check(IReadOnlyList<RecordId> records, CancellationToken cancel = default)
        {
            if (records.Count <= 4)
            {
                var targets = new ReferenceTargets(set);
                foreach (var id in records)
                    Check(id, targets);
                return;
            }
            Parallel.ForEach(records, new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
                () => new ReferenceTargets(set), (id, _, targets) =>
                {
                    Check(id, targets);
                    return targets;
                }, _ => { });
        }

        /// <summary>Checks every record that hasn't been.</summary>
        public void CheckRest(CancellationToken cancel = default) => Check([.. set.AllIds.Where(id => !_done.ContainsKey(id))], cancel);

        private void Check(RecordId id, ReferenceTargets targets)
        {
            var reads = new SetReads();
            var found = reads.Note(() => set.Check(id, targets));
            _done[id] = (found, reads);
        }

        /// <summary>What's been found, as <see cref="Validate"/> reports it.</summary>
        public ValidationReport Report() => set.Report(_done.Values.Select(d => d.Found));
    }
}
