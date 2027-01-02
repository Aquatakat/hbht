using System.Globalization;
using System.Text.Json.Nodes;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What a script's default camera move time (<see cref="Records.ScriptOp.CameraTime"/>) may be as each of its nodes is come to, by every way there is to it: for a move that says no time of its own, whose
/// card says what that comes to.
/// </summary>
public sealed class ScriptCameraTimes
{
    /// <summary>What it is until a script sets one.</summary>
    internal const int First = 60;

    // A time that another script leaves it at, which can't be told from here.
    private const int Unknown = -1;

    private readonly Dictionary<string, HashSet<int>> _at = [];

    /// <param name="isBegunByOthers">Whether another script runs it, or has it as a side track, and so hands it the time it begins with.</param>
    /// <param name="setsTime">Whether a script that a line runs may leave the time at another.</param>
    public ScriptCameraTimes(ScriptGraph graph, bool isBegunByOthers, Func<string, bool> setsTime)
    {
        // A line that leads nowhere goes back to the choices it came by.
        var back = graph.Steps.Where(s => s.Goes.Count == 0 && !s.Ends && graph.CardOf(s.Key)?.InTrack is null)
            .ToDictionary(s => s.Key, s => graph.MenusTo(s.Key).SelectMany(m => graph[m]!.Goes).Distinct().ToList());
        var next = new Queue<string>();
        Come(ScriptGraph.Start, [isBegunByOthers ? Unknown : First]);
        while (next.TryDequeue(out var key))
        {
            var step = graph[key]!;
            var now = _at[key].ToHashSet();
            foreach (var op in step.Setup)
            {
                if (Sets(op) is { } ticks)
                    now = [ticks];
                else if ((string?)op["op"] == "track.start" && op["node"]?.ToString() is { } track)
                    Come(track, now);
            }
            if (step.Calls.Any(setsTime))
                now = [Unknown];
            foreach (var to in back.GetValueOrDefault(key) ?? step.Goes)
                Come(to, now);
        }

        void Come(string key, HashSet<int> times)
        {
            if (graph[key] is null)
                return;
            var isNew = !_at.TryGetValue(key, out var at);
            if (isNew)
                _at[key] = at = [];
            var count = at!.Count;
            at.UnionWith(times);
            if (isNew || at.Count != count)
                next.Enqueue(key);
        }
    }

    internal static int? Sets(JsonObject op) => (string?)op["op"] == "camera.time" && int.TryParse(op["ticks"]?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) ? ticks : null;

    /// <summary>The times it may be at an op of a node's setup, the shortest first. None where that can't be told: another script says, or nothing leads there.</summary>
    public IReadOnlyList<int> At(ScriptStep step, int op)
    {
        for (var i = Math.Min(op, step.Setup.Count) - 1; i >= 0; i--)
        {
            if (Sets(step.Setup[i]) is { } ticks)
                return [ticks];
        }
        return _at.TryGetValue(step.Key, out var times) && !times.Contains(Unknown) ? [.. times.Order()] : [];
    }
}
