using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>Something settled on the way to a line of a cut-scene, by the node where it is.</summary>
public abstract record StageStep(RecordId Script, int Node)
{
    /// <summary>What a node's condition comes to.</summary>
    public sealed record Answer(RecordId Script, int Node, ScriptOp Asks, int Value) : StageStep(Script, Node);

    /// <summary>The choice that's taken, by its node.</summary>
    public sealed record Choice(RecordId Script, int Node, int Taken) : StageStep(Script, Node);
}

/// <summary>
/// The way from a cut-scene's start to one of its lines (docs/systems/editor.md#which-way-led-here): the choices taken and what each condition comes to. A side track's line has the way to the
/// line that starts the track, and the track's own.
/// </summary>
/// <param name="Main">On the way through the script itself, in order.</param>
/// <param name="Beside">On the way through the side tracks that lead there.</param>
public sealed record StageRoute(IReadOnlyList<StageStep> Main, IReadOnlyList<StageStep> Beside)
{
    /// <summary>Whichever way the game as it is goes, with the first choice each time that hasn't been taken.</summary>
    public static readonly StageRoute Natural = new([], []);

    /// <summary>Whether another goes the same way.</summary>
    public bool Equals(StageRoute? other) => other is not null && Main.SequenceEqual(other.Main) && Beside.SequenceEqual(other.Beside);

    public override int GetHashCode() => HashCode.Combine(Main.Count, Beside.Count);
}

/// <summary>
/// Finds the way to a line that supposes the least: over the nodes as they lead to one another, through the scripts that are run on the way, with what the game says to each condition for nothing and
/// anything else for much. What's found is a plan. <see cref="StageRun"/> leads the real script along it.
/// </summary>
/// <param name="says">What the game says to a node's condition, with whoever it means by a place, or null for one about no one.</param>
internal sealed class StageRoutes(GameState game, StageStart start, Func<RecordId, int, ScriptOp?, int> says)
{
    // A supposition is worth any length of talk. A choice that was taken before, on the way that's shown now, is taken again unless it leads elsewhere.
    private const double Supposing = 10_000, Choosing = 2, ChoosingAgain = 0.1;
    private const int MostStates = 200_000, MostTracks = 4;

    private readonly Dictionary<(RecordId, int), int> _taken = [];

    /// <summary>The way that's preferred where several lead there.</summary>
    public StageRoute Like
    {
        init
        {
            foreach (var choice in value.Main.OfType<StageStep.Choice>())
                _taken[(choice.Script, choice.Node)] = choice.Taken;
        }
    }

    /// <summary>A script on the way, and the node whose call it is of the one before.</summary>
    private sealed class Frame(At? by, ScriptRecord script, ScriptCast cast)
    {
        public At? By => by;
        public ScriptRecord Script => script;
        public ScriptCast Cast => cast;
    }

    private readonly record struct At(Frame Frame, int Node, Middle? In, bool HasLeft);

    /// <summary>
    /// What a script is in the middle of, as <see cref="ScriptFrame.Back"/> has it: a menu or a case that was shown, or an in-turn node that isn't through, and what's under it. A menu is kept only
    /// where it can be gone back to, on top or under an in-turn node, as otherwise each way through a talk's menus would be a place of its own.
    /// </summary>
    private sealed record Middle(int Node, int Gone, bool IsInTurn, Middle? Under)
    {
        /// <summary>A node is come to, or come back to, which leaves whatever was begun since it was last.</summary>
        public static Middle ComeTo(Middle? now, int node, bool isInTurn)
        {
            for (var at = now; at is not null; at = at.Under)
            {
                if (at.Node == node)
                    return at;
            }
            return new Middle(node, 0, isInTurn, now is { IsInTurn: false } && !isInTurn ? now.Under : now);
        }

        /// <summary>A node is reached, which an in-turn node may go on to after its last, and is through then.</summary>
        public static Middle? Pass(Middle? now, ScriptRecord script, int node)
        {
            var left = now;
            for (var at = now; at is not null; at = at.Under)
            {
                if (at.IsInTurn && at.Node != node && script.NodeAt(at.Node)?.Then == node)
                    left = at.Under;
            }
            return left;
        }
    }

    /// <summary>The way there, or null where nothing leads there.</summary>
    public StageRoute? Find(RecordId script, int node) => Script(start.Script) is { } root && Find(root, script, node, 0) is var (main, beside, _) ? new StageRoute(main, beside) : null;

    private (IReadOnlyList<StageStep> Main, IReadOnlyList<StageStep> Beside, double Cost)? Find(ScriptRecord root, RecordId script, int node, int depth)
    {
        var cast = ScriptCast.Of(game, start.Start.About);
        if (Way(new Frame(null, root, cast), 0, script, node) is var (steps, cost))
            return (steps, [], cost);
        if (depth == MostTracks)
            return null;
        // A side track's, so the way is to where the track's started, and the track's own from there.
        (IReadOnlyList<StageStep> Main, IReadOnlyList<StageStep> Beside, double Cost)? best = null;
        foreach (var (by, at, track) in Tracks(root))
        {
            if ((track.Script is { } other ? Script(other) : by) is not { } of || Way(new Frame(null, of, track.Script is null ? cast : cast.About(track.About)), track.Script is null ? track.Node ?? 0 : 0, script, node) is not var (own, more))
                continue;
            if (Find(root, by.Id, at, depth + 1) is var (main, beside, first) && (best is null || first + more < best.Value.Cost))
                best = (main, [.. beside, .. own], first + more);
        }
        return best;
    }

    /// <summary>Everywhere a side track's started, in the scripts that can be come to.</summary>
    private List<(ScriptRecord By, int Node, ScriptOp.TrackStart Track)> Tracks(ScriptRecord root)
    {
        var (all, scripts) = (new List<(ScriptRecord, int, ScriptOp.TrackStart)>(), new List<ScriptRecord> { root });
        for (var i = 0; i < scripts.Count; i++)
        {
            foreach (var node in scripts[i].Nodes)
            {
                foreach (var op in node.Ops)
                {
                    if (op is ScriptOp.TrackStart track)
                        all.Add((scripts[i], node.Index, track));
                    if (op switch { ScriptOp.TrackStart t => t.Script, ScriptOp.ScriptCall c => c.Script, _ => null } is { } other && !scripts.Exists(s => s.Id == other) && Script(other) is { } more)
                        scripts.Add(more);
                }
            }
        }
        return all;
    }

    private ScriptRecord? Script(RecordId id) => StageStart.Read(game.Plugins, id);

    /// <summary>The cheapest way from a node to another, of its own script or of one that's run on the way.</summary>
    private (IReadOnlyList<StageStep> Steps, double Cost)? Way(Frame root, int from, RecordId script, int node)
    {
        var frames = new Dictionary<(At, RecordId), Frame>();
        var first = new At(root, from, null, false);
        var came = new Dictionary<At, (At? From, StageStep[] Steps)> { [first] = (null, []) };
        var costs = new Dictionary<At, double> { [first] = 0 };
        var ahead = new PriorityQueue<At, (double, int)>([(first, (0, 0))]);
        var (done, order) = (new HashSet<At>(), 0);
        while (ahead.TryDequeue(out var at, out _) && done.Count < MostStates)
        {
            if (!done.Add(at))
                continue;
            if (!at.HasLeft && at.Node == node && at.Frame.Script.Id == script)
                return (Steps(at), costs[at]);
            foreach (var (next, cost, steps) in Next(at))
            {
                var to = next.HasLeft ? next : next with { In = Middle.Pass(next.In, next.Frame.Script, next.Node) };
                var total = costs[at] + cost + 1;
                if (to.Frame.Script.NodeAt(to.Node) is null || costs.TryGetValue(to, out var had) && had <= total)
                    continue;
                costs[to] = total;
                came[to] = (at, steps);
                ahead.Enqueue(to, (total, ++order));
            }
        }
        return null;

        List<StageStep> Steps(At at)
        {
            var all = new List<StageStep[]>();
            for (At? on = at; on is { } here; on = came[here].From)
                all.Add(came[here].Steps);
            all.Reverse();
            return [.. all.SelectMany(s => s)];
        }

        // Where a node leads to: as ScriptRunner walks, which has the last word as it's played.
        IEnumerable<(At To, double Cost, StageStep[] Steps)> Next(At at)
        {
            var (frame, record) = (at.Frame, at.Frame.Script.NodeAt(at.Node)!);
            var links = record.Links ?? [];
            switch (record.Kind)
            {
                case ScriptNodeKind.If:
                    var holds = record.Condition is null ? 0 : Says(frame, record);
                    for (var i = 0; i < 2; i++)
                    {
                        // What isn't asked can't be supposed otherwise.
                        if ((record.Condition is not null || i == 1) && After(at, i < links.Count ? links[i] : null) is { } way)
                            yield return (way, holds == 1 == (i == 0) ? 0 : Supposing, record.Condition is { } asks ? [new StageStep.Answer(frame.Script.Id, at.Node, asks, holds == 1 == (i == 0) ? holds : i == 0 ? 1 : 0)] : []);
                    }
                    yield break;
                case ScriptNodeKind.InTurn:
                    var turn = Middle.ComeTo(at.In, at.Node, true);
                    if (turn.Gone < links.Count)
                        yield return (at with { Node = links[turn.Gone], In = turn with { Gone = turn.Gone + 1 } }, 0, []);
                    else if (After(at with { In = turn.Under }, record.Then) is { } on)
                        yield return (on, 0, []);
                    yield break;
                case ScriptNodeKind.Menu:
                    if (record.Effect is ScriptOp.ScriptEnd)
                        yield break;
                    for (var i = 0; i < links.Count; i++)
                    {
                        if (frame.Script.NodeAt(links[i]) is { } choice && (choice.Speaker is not { } who || frame.Cast.At(who) is not null) && !frame.Cast.NamesNoOne(choice.Text))
                            yield return (at with { Node = links[i], In = Middle.ComeTo(at.In, at.Node, false) }, Chosen(frame, at.Node, links[i], i), [new StageStep.Choice(frame.Script.Id, at.Node, links[i])]);
                    }
                    yield break;
                case ScriptNodeKind.Case:
                    var value = Says(frame, record);
                    for (var i = 0; i < links.Count; i++)
                    {
                        if (frame.Script.NodeAt(links[i])?.Selects is not { } range || record.Condition is not { } asks)
                            continue;
                        var to = range.Holds(value) ? value : range.Min;
                        var several = links.Count(l => frame.Script.NodeAt(l)?.Selects?.Holds(to) == true) > 1;
                        var answer = new StageStep.Answer(frame.Script.Id, at.Node, asks, to);
                        yield return (at with { Node = links[i], In = Middle.ComeTo(at.In, at.Node, false) }, (to == value ? 0 : Supposing) + (several ? Chosen(frame, at.Node, links[i], i) : 0), several ? [answer, new StageStep.Choice(frame.Script.Id, at.Node, links[i])] : [answer]);
                    }
                    yield break;
            }
            if (!at.HasLeft && record.Effect?.With(frame.Cast.Places) is { } effect)
            {
                switch (effect)
                {
                    case ScriptOp.ScriptEnd when frame.By is not null:
                        yield return Back(at);
                        yield break;
                    case ScriptOp.ScriptEnd or ScriptOp.ShopOpen or ScriptOp.BattleStart or ScriptOp.TrainingOpen or ScriptOp.PartyCampHeal:
                        yield break;
                    case ScriptOp.ScriptCall call when Into(at, call.Script, call.About ?? frame.Cast.Subject) is { } into:
                        yield return (into, 0, []);
                        yield break;
                }
            }
            if (After(at, links.Count > 0 ? links[0] : null) is { } after)
                yield return (after, 0, []);
        }

        // On to a node, or with none, back to what it's in the middle of, or else to the caller. Null where it's done.
        At? After(At at, int? to) => (to ?? at.In?.Node) is { } next ? at with { Node = next, HasLeft = false } : at.Frame.By is not null ? Back(at).Item1 : null;

        // The caller goes on from its call.
        (At, double, StageStep[]) Back(At at) => (at.Frame.By!.Value with { HasLeft = true }, 0, []);

        At? Into(At at, RecordId id, RecordId? about)
        {
            if (Script(id) is not { } called)
                return null;
            var depth = 0;
            for (var f = at.Frame; f is not null; f = f.By?.Frame)
                depth++;
            if (depth >= ScriptRunner.MaxFrames)
                return null;
            if (!frames.TryGetValue((at, id), out var frame))
                frames[(at, id)] = frame = new Frame(at, called, at.Frame.Cast.About(about));
            return new At(frame, 0, null, false);
        }
    }

    private double Chosen(Frame frame, int menu, int choice, int slot) => _taken.TryGetValue((frame.Script.Id, menu), out var taken) && taken == choice ? ChoosingAgain : Choosing + slot * 0.25;

    private int Says(Frame frame, ScriptNode node) => node.Condition is { } asks ? says(frame.Script.Id, node.Index, asks.With(frame.Cast.Places)) : 0;
}
