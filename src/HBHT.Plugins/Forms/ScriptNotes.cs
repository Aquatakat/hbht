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
                if (!offersAgain && !Ends(graph, step))
                    yield return (step.Key, "Once each choice is taken there's nowhere to go, and the talk breaks off: have one end it, or lead on.");
            }
            if (!graph.IsCalled && AboutSomeone(step))
                yield return (step.Key, "Nothing runs this script yet, so it's about no one, and what's said or done by whoever it's about is passed over: have another script run it, or make it someone's farewell.");
            if (GameText.Unshown(plugins, step.Text) is { } unshown)
                yield return (step.Key, unshown);
        }
    }

    private static bool AboutSomeone(ScriptStep step)
    {
        var who = Who.Subject.ToString();
        return step.Speaker == who || step.Text.Contains(Who.TokenOf(Who.Subject), StringComparison.Ordinal)
            || step.Setup.Append(step.Condition).Append(step.Effect).OfType<System.Text.Json.Nodes.JsonObject>().Any(op => op.Any(f => f.Value?.ToString() == who));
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
            var over = step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case ? step.Key : at.Menu;
            // With no link it's back to the last choices.
            foreach (var to in step is { Kind: ScriptNodeKind.Line, Links.Count: 0 } ? [over] : step.Goes)
                next.Push((to, over));
        }
        return false;
    }
}
