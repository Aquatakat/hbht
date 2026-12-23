using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What in a script won't play as whoever wrote it may think, said on its cards (docs/systems/editor.md#conversations). None of it is a problem to the loader, which would keep the game from starting: the
/// rest of the script plays all the same.
/// </summary>
public static class ScriptNotes
{
    /// <summary>How many choices the game has room for under a line.</summary>
    public const int MostChoices = 8;

    /// <summary>The notes on a script's nodes, by their keys.</summary>
    /// <param name="plugins">What has the game's font.</param>
    public static IEnumerable<(string Key, string Says)> Of(ScriptGraph graph, PluginSet plugins)
    {
        var offersAgain = (string?)graph.Json["mode"] is "Backdrop" or "Help";
        foreach (var step in graph.Steps)
        {
            if (step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case && step.Text.Length == 0)
                yield return (step.Key, "The game stops here, as choices go under something that's said: write its text.");
            if (step.Kind == ScriptNodeKind.Menu)
            {
                if (step.Links.Count > MostChoices)
                    yield return (step.Key, $"The game has room for {MostChoices} choices, so the {(step.Links.Count == MostChoices + 1 ? "last isn't" : $"last {step.Links.Count - MostChoices} aren't")} there until others are taken.");
                if (step.Links.Any(l => graph[l] is { Text.Length: 0 }))
                    yield return (step.Key, "One of its choices says nothing, so there's an empty line for it.");
                if (OnlyComesBack(graph, step))
                    yield return (step.Key, "None of its choices leads on to the next in turn: one with nowhere to go on to comes back here for the others. Have the one that's to go on go to the node that goes in turn.");
                if (!offersAgain && !Ends(graph, step))
                    yield return (step.Key, "Once each choice is taken there's nowhere to go, and the talk breaks off: have one end it, or lead on.");
            }
            if (step is { Kind: ScriptNodeKind.InTurn, Then: { } then } && step.Links.Contains(then))
                yield return (step.Key, "One of those it goes to is also what it goes on to after them, so those after that one are never come to.");
            if (!graph.IsCalled && AboutSomeone(step))
                yield return (step.Key, "Nothing runs this script yet, so it's about no one, and what's said or done by whoever it's about is passed over: have another script run it.");
            foreach (var says in OfTracks(graph, step))
                yield return (step.Key, says);
            if (GameText.Unshown(plugins, step.Text) is { } unshown)
                yield return (step.Key, unshown);
        }
    }

    /// <summary>What of a node's side tracks, and of the camera's going round, won't play as it may be meant to (docs/systems/scripts.md#tracks).</summary>
    private static IEnumerable<string> OfTracks(ScriptGraph graph, ScriptStep step)
    {
        foreach (var op in step.Setup)
        {
            if ((string?)op["op"] == "camera.goRound" && op["loops"]?.ToString() != "true" && step.Text.Length > 0)
                yield return "A does nothing until the camera has gone round. To have the player read on under it, have it go on and on, or start a side track that has it go round.";
        }
        var starts = step.Setup.Where(op => (string?)op["op"] == "track.start").ToList();
        if (starts.Count > 0 && graph.Into(step.Key).Any(f => graph[f.From]!.Kind == ScriptNodeKind.Menu))
            yield return "It starts its side track as the choices show, not as this one's taken: for that, start it from the line after.";
        foreach (var (track, node, loops) in step.Starts)
        {
            if (loops && graph[node] is not null && !WaitsInside(graph, node))
                yield return $"The track “{track}” goes round and round and waits for nothing in it, so it does all it does again each tick.";
        }
        if (graph.IsCalled || (string?)graph.Json["mode"] != "Cutscene")
            yield break;
        // What another script starts or gives isn't known from here.
        var isAlone = !graph.Steps.Any(s => s.Calls is not null || s.Setup.Any(op => (string?)op["op"] == "track.start" && op["script"] is not null));
        var started = graph.Steps.SelectMany(s => s.Setup).Where(op => (string?)op["op"] == "track.start").Select(op => op["track"]?.ToString()).ToHashSet();
        foreach (var name in step.Setup.Where(op => (string?)op["op"] == "track.stop").Append(step.Does == "track.wait" ? step.Effect! : null).Select(op => op?["track"]?.ToString()))
        {
            if (isAlone && name is { Length: > 0 } && !started.Contains(name))
                yield return $"Nothing here starts a track called “{name}”, so this does nothing.";
        }
        if (isAlone && step.Does == "track.wait" && step.Effect!["signal"]?.ToString() is { Length: > 0 } signal
            && !graph.Steps.Any(s => s.Setup.Any(op => (string?)op["op"] == "track.signal" && op["signal"]?.ToString() == signal)))
            yield return $"Nothing here gives the signal “{signal}”, so nothing is waited for.";
    }

    /// <summary>Whether anything from a node on takes time.</summary>
    private static bool WaitsInside(ScriptGraph graph, string from)
    {
        var (seen, next) = (new HashSet<string>(), new Stack<string>([from]));
        while (next.TryPop(out var key))
        {
            if (!seen.Add(key) || graph[key] is not { } step)
                continue;
            if (step.Does is "script.wait" or "camera.wait" or "track.wait" or "script.call" || step.Does is "actor.walkTo" or "actor.runTo" or "actor.animate" && step.Effect!["continues"]?.ToString() != "true")
                return true;
            foreach (var to in step.Goes)
                next.Push(to);
        }
        return false;
    }

    private static bool AboutSomeone(ScriptStep step)
    {
        var who = Who.Subject.ToString();
        return step.Speaker == who || step.Text.Contains(Who.TokenOf(Who.Subject), StringComparison.Ordinal)
            || step.Setup.Append(step.Condition).Append(step.Effect).OfType<System.Text.Json.Nodes.JsonObject>().Any(op => op.Any(f => f.Value?.ToString() == who));
    }

    /// <summary>
    /// Whether a menu that's come to in turn has an answer that comes back to it and none that goes on to the next: with one that ends the script the others are likely meant to go on.
    /// </summary>
    private static bool OnlyComesBack(ScriptGraph graph, ScriptStep menu)
    {
        if (graph.MenuOver(graph.CardOf(menu.Key)!) is not { Kind: ScriptNodeKind.InTurn } over)
            return false;
        var (seen, next, comesBack) = (new HashSet<string> { menu.Key }, new Stack<string>(menu.Links), false);
        while (next.TryPop(out var key))
        {
            // What's after those gone to in turn is a way on too.
            if (key == over.Key || key == over.Then)
                return false;
            if (!seen.Add(key) || graph[key] is not { } step)
                continue;
            comesBack |= graph.CardOf(key) is { } card && card.Tail == step && card.Exits.Any(e => e.Goes == ScriptGoes.Back && e.To == menu.Key);
            foreach (var to in step.Goes)
                next.Push(to);
        }
        return comesBack;
    }

    /// <summary>Whether anything a menu leads to, by whatever way, ends the script, or has its choices offered again.</summary>
    private static bool Ends(ScriptGraph graph, ScriptStep menu)
    {
        var (seen, next) = (new HashSet<(string At, string Menu)>(), new Stack<(string At, string Menu)>([(menu.Key, menu.Key)]));
        while (next.TryPop(out var at))
        {
            if (!seen.Add(at) || graph[at.At] is not { } step)
                continue;
            if (step.Ends || step.Setup.Any(op => (string?)op["op"] == "script.resetChoices"))
                return true;
            var over = step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case or ScriptNodeKind.InTurn ? step.Key : at.Menu;
            // Through with its links and with nothing over it, it's done, or its own card says that it has nowhere to go.
            if (step is { Kind: ScriptNodeKind.InTurn, Then: null } && graph.MenuOver(graph.CardOf(step.Key)!) is null)
                return true;
            // With no link it's back to the last choices.
            foreach (var to in step is { Kind: ScriptNodeKind.Line, Links.Count: 0 } or { Kind: ScriptNodeKind.If, Links.Count: < 2 } ? [.. step.Links, over] : step.Goes)
                next.Push((to, over));
            if (step is { Kind: ScriptNodeKind.InTurn, Then: null })
                next.Push((graph.MenuOver(graph.CardOf(step.Key)!)!.Key, over));
        }
        return false;
    }
}
