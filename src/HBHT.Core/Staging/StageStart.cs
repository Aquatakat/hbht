using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>
/// Where a cut-scene plays and what its marks count from (docs/systems/editor.md#a-cut-scene-on-its-stage): how something on the map starts it, or a stage picked to try it on.
/// </summary>
/// <param name="Script">The cut-scene that's started, which may run the one that's being looked at.</param>
/// <param name="Start">What it's started with.</param>
/// <param name="Stage">The chunk it's staged in.</param>
/// <param name="By">The script object or the npc that starts it, or null for none.</param>
public sealed record StageStart(RecordId Script, ScriptStart Start, RecordId Stage, RecordId? By)
{
    /// <summary>
    /// Everything that starts a script on a stage: the script objects and npcs that play it, then those of the cut-scenes that run it, as a script that others run has their stage and a moment of
    /// theirs. The one whose chunk has all the marks it names is first of its kind. None for a script that never has a stage, as a conversation that's only had in trek.
    /// </summary>
    public static IReadOnlyList<StageStart> Of(PluginCatalog catalog, RecordId script)
    {
        var (found, seen, ahead) = (new List<StageStart>(), new HashSet<RecordId> { script }, new Queue<RecordId>([script]));
        while (ahead.TryDequeue(out var id))
        {
            var references = catalog.ReferencesTo(id);
            if (Read(catalog.Plugins, id) is { Mode: ScriptMode.Cutscene } record)
                found.AddRange(references.Where(r => r.From.Type == RecordTypes.Chunk).Select(r => r.From).Distinct().SelectMany(c => InChunk(catalog.Plugins, record, c))
                    .DistinctBy(s => (s.Stage, s.Start.Marks)).OrderBy(s => StageMarks.Missing(catalog.Plugins, record, s).Count));
            foreach (var from in references.Where(r => r.From.Type == RecordTypes.Script).Select(r => r.From))
            {
                if (!seen.Contains(from) && Read(catalog.Plugins, from) is { Mode: ScriptMode.Cutscene } caller && Runs(caller, id) && seen.Add(from))
                    ahead.Enqueue(from);
            }
        }
        return found;
    }

    /// <summary>Whether a script runs another, as a call or a side track.</summary>
    private static bool Runs(ScriptRecord script, RecordId other) => script.Nodes.SelectMany(n => n.Ops).SelectMany(Runs).Contains(other);

    /// <summary>The scripts that an op runs, as a call or a side track.</summary>
    internal static IEnumerable<RecordId> Runs(ScriptOp op) => op switch
    {
        ScriptOp.ScriptCall call => call.Scripts,
        ScriptOp.TrackStart { Script: { } script } => [script],
        _ => [],
    };

    private static IEnumerable<StageStart> InChunk(PluginSet plugins, ScriptRecord script, RecordId id)
    {
        if (plugins.TryGet<ChunkRecord>(id) is not { } chunk)
            yield break;
        foreach (var o in chunk.Objects)
        {
            CutSceneLaunch? launch = o switch
            {
                ScriptObject plays when plays.Plays == script.Id => CutSceneLaunch.Of(script, plays, chunk.ObjectId(o)),
                NpcObject talks when talks.Script == script.Id => TrekLoop.TalkerLaunch(plugins, script, talks, chunk.ObjectId(o), id),
                _ => null,
            };
            if (launch is { } start)
                yield return new StageStart(script.Id, start.Start, start.Stage, chunk.ObjectId(o));
        }
    }

    /// <summary>Every cut-scene that's staged in a chunk, with what its marks count from there: what the things on the map start on it, and what those run.</summary>
    public static IReadOnlyList<(RecordId Script, int Marks)> On(PluginCatalog catalog, RecordId stage)
    {
        var plugins = catalog.Plugins;
        var found = new List<(RecordId Script, int Marks)>();
        // One that's started elsewhere names the chunk as its stage.
        foreach (var chunk in catalog.ReferencesTo(stage).Select(r => r.From).Where(f => f.Type == RecordTypes.Chunk).Append(stage).Distinct())
        {
            foreach (var script in plugins.TryGet<ChunkRecord>(chunk)?.Objects.Select(o => o switch { ScriptObject plays => (RecordId?)plays.Plays, NpcObject talks => talks.Script, _ => null }).OfType<RecordId>().Distinct() ?? [])
            {
                if (Read(plugins, script) is { Mode: ScriptMode.Cutscene } record)
                    found.AddRange(InChunk(plugins, record, chunk).Where(s => s.Stage == stage).Select(s => (script, s.Start.Marks)));
            }
        }
        found = [.. found.Distinct()];
        for (var i = 0; i < found.Count; i++)
        {
            foreach (var op in Read(plugins, found[i].Script)?.Nodes.SelectMany(n => n.Ops) ?? [])
            {
                foreach (var id in Runs(op))
                {
                    if ((id, found[i].Marks + (op switch { ScriptOp.ScriptCall call => call.Marks, ScriptOp.TrackStart track => track.Marks, _ => 0 })) is var next && !found.Contains(next) && found.Count < 1000)
                        found.Add(next);
                }
            }
        }
        return found;
    }

    /// <summary>For a cut-scene that nothing starts yet: the first of some chunks that has a mark it names, so that it can be tried there.</summary>
    public static StageStart? Guess(PluginSet plugins, ScriptRecord script, IEnumerable<RecordId> chunks)
    {
        var marks = StageMarks.Of(script).Select(m => m.Mark).ToHashSet();
        return script.Mode != ScriptMode.Cutscene ? null : chunks.Where(c => plugins.TryGet<ChunkRecord>(c)?.Objects.OfType<ReferencePointObject>().Any(p => p.Mark is { } mark && marks.Contains(mark)) == true)
            .Select(c => new StageStart(script.Id, new ScriptStart(), c, null)).MinBy(s => StageMarks.Missing(plugins, script, s).Count);
    }

    /// <summary>A script, or null for one that's not there or can't be read, as while it's half made.</summary>
    public static ScriptRecord? Read(PluginSet plugins, RecordId script)
    {
        try
        {
            return plugins.TryGet<ScriptRecord>(script);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            return null;
        }
    }
}
