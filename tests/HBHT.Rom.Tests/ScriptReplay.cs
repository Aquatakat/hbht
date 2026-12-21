using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A gesture of the script page at random on a script, which is played before it and after it with the same answers and the same choices (<see cref="ScriptPageTests"/>).</summary>
internal static class ScriptReplay
{
    /// <summary>What an added line says, and the flag that an added op names, so that what's added can be told from the rest.</summary>
    private const string New = "@@", Added = "flag/365";

    /// <summary>How much of a play is compared, as some go round for ever.</summary>
    private const int Most = 80;

    /// <summary>The gesture a seed stands for, with where the two plays part, or null where they don't. Null for one that's refused, or that there's nothing to do it to.</summary>
    public static (string What, string? Difference)? Gesture(PluginSet set, GameState game, IReadOnlyList<RecordId> ids, int seed)
    {
        var random = new Random(seed);
        var id = ids[random.Next(ids.Count)];
        var before = (JsonObject)set.GetJson(id)!.DeepClone();
        before.Remove("done");
        // Each says which it is, and what says nothing still does.
        foreach (var node in ((JsonArray)before["nodes"]!).OfType<JsonObject>().Where(n => (string?)n["text"] is { Length: > 0 }))
            node["text"] = $"n{node["index"]}";
        var graph = new ScriptGraph(before);
        var step = graph.Steps[random.Next(graph.Steps.Count)];
        var (after, names, slot) = ((JsonObject)before.DeepClone(), new ScriptNames("aidyn", isOwn: true), random.Next(Math.Max(1, step.Links.Count)));
        var (key, says, does) = (step.Key, $"n{step.Key}", step is { Effect: not null, Ends: false });
        var what = new[] { "AddAfter", "AddBefore", "AddTest", "AddChoice", "AddEffect", "AddOn", "TurnToCase", "Remove" }[random.Next(8)];
        // What's done as a choice is offered is done later with a line before it, what a line did before what it says once there are choices under it, and a node that does something is taken out with that.
        if (what == "AddOn" && step.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case && graph[step.Links[slot]]!.Setup.Count > 0
            || what is "AddChoice" or "TurnToCase" && does && step.Setup.Count > 0
            || what == "Remove" && (step.Kind != ScriptNodeKind.Line || does || step.Setup.Count > 0 || step.Selects is not null || graph.CardOf(key)!.IsChoice))
            return null;
        try
        {
            _ = what switch
            {
                "AddAfter" => ScriptEdits.AddAfter(after, key, names, New),
                "AddBefore" => ScriptEdits.AddBefore(after, key, names, New),
                "AddTest" => ScriptEdits.AddTest(after, key, Op("check.flag"), names).Test,
                "AddChoice" => ScriptEdits.AddChoice(after, key, names, New),
                "AddEffect" => ScriptEdits.AddEffect(after, key, Op("flag.set"), names),
                "AddOn" => ScriptEdits.AddOn(after, key, slot, names, New),
                "TurnToCase" => ScriptEdits.TurnToCase(after, key, Op("check.flag"), names),
                _ => ScriptEdits.Remove(after, key),
            };
        }
        catch (ModEditException)
        {
            return null;
        }

        var (was, now) = (Read(before), Read(after));
        var card = graph.CardOf(key)!;
        var near = (card.Under ?? card).Head.Key;
        // From the start, and from near it, so that it's come to.
        foreach (var from in new[] { ScriptGraph.Start, near, near })
        {
            var over = from == ScriptGraph.Start ? null : graph.MenusTo(from) is { Count: 1 } menus ? menus.First() : "";
            if (over == "" || what == "Remove" && from == key)
                continue;
            var tape = new Tape(new Random(random.Next()), TakesPlace: what is "AddBefore" or "AddOn");
            var told = Play(was, game, tape, from, over);
            tape.Rewind();
            var tells = Play(now, game, tape, from, over);
            var most = told.Count >= Most || tells.Count >= Most ? Math.Min(told.Count(IsOld), tells.Count(IsOld)) : Most;
            if (what is "AddChoice" or "TurnToCase")
            {
                // A line that's come to again has no choice left by then.
                (told, tells) = (UpToAgain(told), UpToAgain(tells));
                if (does)
                    (told, tells) = ([.. told.Where(t => t != says)], [.. tells.Where(t => t != says)]);
            }
            (told, tells) = ([.. told.Where(IsOld).Take(most)], [.. tells.Where(IsOld).Take(most)]);
            // Where a script had nowhere to go, it may have somewhere now.
            if (told.LastOrDefault()?.Contains("has no link", StringComparison.Ordinal) == true)
                (told, tells) = (told[..^1], [.. tells.Take(told.Count - 1)]);
            if (told.SequenceEqual(tells))
                continue;
            var at = told.Zip(tells).TakeWhile(t => t.First == t.Second).Count();
            return (what, $"{id}, node {key} from {from}, at {at}: {Part(told)}, and then {Part(tells)}");

            string Part(List<string> of) => string.Join(' ', of.Skip(Math.Max(0, at - 2)).Take(4));
        }
        return (what, null);

        bool IsOld(string said) => said != New && !(what == "Remove" && said == says);

        List<string> UpToAgain(List<string> of) => of.FindIndex(of.IndexOf(says) + 1, t => t == says) is > 0 and var again && of.IndexOf(says) >= 0 ? of[..again] : of;
    }

    private static JsonObject Op(string op) => new() { ["op"] = op, ["flag"] = $"aidyn:{Added}" };

    private static ScriptRecord Read(JsonObject script) => JsonSerializer.Deserialize<ScriptRecord>(script.ToJsonString(), PluginJson.Options)!;

    /// <summary>Plays a script to its end, or for as long as is compared: what's said, chosen, asked of the runtime and done to the game, and how it ended.</summary>
    /// <param name="over">The menu that what's played goes back to, or null to play it from its start.</param>
    private static List<string> Play(ScriptRecord script, GameState game, Tape tape, string from, string? over)
    {
        var log = new List<string>();
        var runner = new ScriptRunner(script, game.Flags, game, new Host(log), new Lcg(1), _ => null, probe: new Probe(script, tape, log));
        if (over is null)
            runner.Start();
        else
            runner.StartAt(int.Parse(from, CultureInfo.InvariantCulture), lastMenu: int.Parse(over, CultureInfo.InvariantCulture));
        while (runner.Ending is null && log.Count < Most)
        {
            if (runner.Wait == ScriptWait.Timer)
                runner.Step(int.MaxValue);
            else if (runner.Status == ScriptStatus.Waiting)
                runner.Resume();
            else if (runner.Wait == ScriptWait.Player)
                runner.Continue();
            else
            {
                var page = runner.Page!;
                log.Add(page.Line.Text);
                if (page.Choices.Count == 0)
                {
                    runner.Continue();
                    continue;
                }
                var pick = tape.Pick([.. page.Choices.Select(c => c.Text)]);
                log.Add(page.Choices[pick].Text);
                runner.Choose(pick);
            }
        }
        if (runner.Ending is { } ending)
            log.Add($"= {ending.Kind} {(ending.Fault is { } fault ? string.Concat(fault.Where(c => !char.IsAsciiDigit(c))) : "")}");
        return log;
    }

    private sealed class Host(List<string> log) : IScriptHost
    {
        public void Cue(ScriptCue cue) => log.Add(cue.ToString());
    }

    /// <summary>Answers a script's tests from the tape, an added one that it doesn't hold, and writes down what's done.</summary>
    private sealed class Probe(ScriptRecord script, Tape tape, List<string> log) : IScriptProbe
    {
        public int Condition(int node, ScriptOp.Check check)
        {
            var asks = check.ToString();
            var at = script.NodeAt(node)!;
            return asks.Contains(Added, StringComparison.Ordinal) ? 0 : tape.Answer(asks, at.Kind == ScriptNodeKind.Case ? [.. at.Links!.Select(l => script.NodeAt(l)!.Selects?.Min ?? 0)] : [0, 1]);
        }

        public bool Effect(int node, ScriptOp op)
        {
            if (op.ToString() is var done && !done.Contains(Added, StringComparison.Ordinal))
                log.Add(done);
            return true;
        }
    }

    /// <summary>What a play's tests were answered and what was chosen, at random the first time and the same the next.</summary>
    /// <param name="TakesPlace">Whether an added line that's offered is in place of the choice that's to be taken, and leads to it.</param>
    private sealed record Tape(Random Random, bool TakesPlace)
    {
        private readonly Dictionary<(string Asks, int Time), int> _answers = [];
        private readonly Dictionary<string, int> _asked = [];
        private readonly List<string> _picks = [];
        private int _at;
        private bool _isSecond;

        public void Rewind()
        {
            _asked.Clear();
            _isSecond = true;
        }

        public int Answer(string asks, int[] any)
        {
            var time = _asked[asks] = _asked.GetValueOrDefault(asks) + 1;
            return _isSecond ? _answers.GetValueOrDefault((asks, time)) : _answers[(asks, time)] = any[Random.Next(any.Length)];
        }

        public int Pick(List<string> choices)
        {
            if (!_isSecond)
            {
                _picks.Add(choices[Random.Next(choices.Count)]);
                return choices.IndexOf(_picks[^1]);
            }
            if (_picks.ElementAtOrDefault(_at) is { } pick && choices.IndexOf(pick) is >= 0 and var there)
            {
                _at++;
                return there;
            }
            if (TakesPlace)
                _at++;
            return Math.Max(0, choices.IndexOf(New));
        }
    }
}
