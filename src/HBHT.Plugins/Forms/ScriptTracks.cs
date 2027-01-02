using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Where a script's side tracks are stopped (docs/systems/scripts.md#tracks), and the gesture that has one stop at a line (docs/systems/editor.md#conversations).</summary>
public static class ScriptTracks
{
    private static string? Op(JsonObject op) => (string?)op["op"];

    private static string? NameOf(JsonObject op) => op["track"]?.ToString();

    private static bool Starts(JsonObject op, string head) => Op(op) == "track.start" && op["node"]?.ToString() == head;

    private static IEnumerable<ScriptStep> Starters(ScriptGraph graph, string head) => graph.Steps.Where(s => s.Starts.Any(t => t.Node == head));

    /// <summary>
    /// The nodes where a side track is stopped: the first on each way on from where it's started that stop it by its name, before another takes that, and any of another side track that do where the name
    /// is its alone.
    /// </summary>
    /// <param name="track">The track's first card.</param>
    public static IReadOnlyList<string> StopsOf(ScriptGraph graph, ScriptCard track)
    {
        if (track.Track is not { Name: var name })
            return [];
        var (head, found, seen) = (track.Head.Key, new List<string>(), new HashSet<string>());
        var next = new Queue<string>();
        foreach (var starter in Starters(graph, head))
        {
            seen.Add(starter.Key);
            foreach (var on in starter.Goes)
                next.Enqueue(on);
        }
        while (next.TryDequeue(out var key))
        {
            if (!seen.Add(key) || graph[key] is not { } step)
                continue;
            var over = step.Setup.FirstOrDefault(op => NameOf(op) == name && (Op(op) == "track.stop" || Op(op) == "track.start" && !Starts(op, head)));
            if (over is null)
            {
                foreach (var on in step.Goes)
                    next.Enqueue(on);
            }
            else if (Op(over) == "track.stop")
            {
                found.Add(key);
            }
        }
        if (!IsShared(graph, name, head))
            found.AddRange(graph.Steps.Where(s => !seen.Contains(s.Key) && graph.CardOf(s.Key)?.InTrack is { } other && other != track && s.Setup.Any(op => Op(op) == "track.stop" && NameOf(op) == name)).Select(s => s.Key));
        return found;
    }

    private static bool IsShared(ScriptGraph graph, string name, string head) => graph.Steps.SelectMany(s => s.Setup).Any(op => Op(op) == "track.start" && NameOf(op) == name && !Starts(op, head));

    /// <summary>
    /// Has a side track stop as a node is reached, in place of the one where it did. One with more than that, as where the talk parts, keeps them. A track that shares its name gets one of its own, or
    /// the stop might be another's.
    /// </summary>
    /// <param name="head">The track's first node.</param>
    public static void StopAt(JsonObject script, string head, string key)
    {
        var graph = new ScriptGraph(script);
        if (graph.CardOf(head) is not { Track: { Name: var name } } track || graph[key] is null)
            throw new ModEditException("It isn't there any more.");
        var card = graph.CardOf(key)!;
        if (card.InTrack == track)
            throw new ModEditException("That's in the side track itself, which ends after its last step. Drop it on a line of the main script.");
        if (Starters(graph, head).Any(s => s.Key == key || graph.CardOf(s.Key) == card && PlaceIn(card, key) < PlaceIn(card, s.Key)))
            throw new ModEditException("The side track hasn't started by that line. Drop it on a later one.");
        var was = StopsOf(graph, track);
        if (was.Contains(key))
            return;
        // What another of the name goes by too stays as it is.
        var mine = was.Where(w => !graph.Cards.Any(c => c != track && c.Track?.Name == name && StopsOf(graph, c).Contains(w))).ToList();
        if (mine is [var only] && was.Count == 1)
        {
            RemoveStops(script, only, name);
            mine.Clear();
        }
        if (IsShared(graph, name, head))
        {
            var own = ScriptEdits.FreeTrack(script, name.TrimEnd([.. "0123456789"]) is { Length: > 0 } stem ? stem : "beside");
            foreach (var op in Setups(script).SelectMany(s => s.Ops).Where(op => Starts(op, head)))
                op["track"] = own;
            foreach (var op in Setups(script).Where(s => mine.Contains(s.Key)).SelectMany(s => s.Ops).Where(op => Op(op) == "track.stop" && NameOf(op) == name))
                op["track"] = own;
            name = own;
        }
        ScriptEdits.StopTrack(script, key, name);
    }

    private static int PlaceIn(ScriptCard card, string key) => card.Steps.ToList().FindIndex(s => s.Key == key);

    private static IEnumerable<(string Key, List<JsonObject> Ops)> Setups(JsonObject script) => (script["nodes"] as JsonArray ?? []).OfType<JsonObject>().Select(n => (n["index"]?.ToString() ?? "", (n["setup"] as JsonArray ?? []).OfType<JsonObject>().ToList()));

    private static void RemoveStops(JsonObject script, string key, string name)
    {
        var setup = new ScriptGraph(script)[key]!.Setup;
        for (var i = setup.Count - 1; i >= 0; i--)
        {
            if (Op(setup[i]) == "track.stop" && NameOf(setup[i]) == name)
            {
                ScriptEdits.RemoveSetup(script, key, i);
                return;
            }
        }
    }

    /// <summary>What a script calls the side tracks it starts.</summary>
    internal static HashSet<string> Names(JsonObject script) => [.. Setups(script).SelectMany(s => s.Ops).Where(op => Op(op) == "track.start").Select(NameOf).OfType<string>()];

    /// <summary>Takes out the stops of side tracks that the script started and doesn't any more.</summary>
    /// <param name="were">What it started (<see cref="Names"/>).</param>
    internal static void RemoveStrayStops(JsonObject script, IEnumerable<string> were)
    {
        var gone = were.Except(Names(script)).ToList();
        foreach (var name in gone)
        foreach (var (key, ops) in Setups(script).ToList())
        {
            if (ops.Any(op => Op(op) == "track.stop" && NameOf(op) == name))
                RemoveSilently(script, key, name);
        }
    }

    // Without a node going that's left with nothing, as what takes a track out is still at work on them.
    private static void RemoveSilently(JsonObject script, string key, string name)
    {
        var node = (script["nodes"] as JsonArray ?? []).OfType<JsonObject>().First(n => n["index"]?.ToString() == key);
        var left = ((JsonArray)node["setup"]!).Where(op => op is not JsonObject o || Op(o) != "track.stop" || NameOf(o) != name).Select(op => op?.DeepClone()).ToArray();
        FormEdits.Set(node, FieldType.Of(typeof(ScriptNode)), FieldPath.Root.Field("setup"), left.Length > 0 ? new JsonArray(left) : null);
    }
}
