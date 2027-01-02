using System.Globalization;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's wrong with a script's side tracks and the ops that only a cut-scene has a stage for (docs/systems/scripts.md#tracks).</summary>
internal static class TrackRules
{
    /// <summary>The problems with a script, each with the field it's about.</summary>
    public static IEnumerable<(string Path, string Message)> Of(ScriptRecord script, PluginSet set)
    {
        var walked = new HashSet<(RecordId Script, int Node)>();
        foreach (var node in script.Nodes)
        {
            for (var i = 0; i < (node.Setup?.Count ?? 0); i++)
            {
                var at = $"{PathOf(node)}.setup[{i}]";
                foreach (var problem in OpRules(script, node.Setup![i], set))
                    yield return (at, problem);
                if (script.Mode != ScriptMode.Cutscene || node.Setup[i] is not ScriptOp.TrackStart start)
                    continue;
                foreach (var (of, wrong, problem) in Beside(script, start, set, walked))
                    yield return of == script ? (PathOf(wrong), $"The track “{start.Track}” comes here, and {problem}") : (at, $"It comes to node {NameOf(wrong)} of {of.Id}, and {problem}");
            }
            if (node.Effect is { } effect)
            {
                foreach (var problem in OpRules(script, effect, set))
                    yield return ($"{PathOf(node)}.effect", problem);
            }
        }
    }

    private static string NameOf(ScriptNode node) => PositionalLists.NameOf(node) ?? node.Index.ToString(CultureInfo.InvariantCulture);

    private static string PathOf(ScriptNode node) => $"nodes[{NameOf(node)}]";

    private static IEnumerable<string> OpRules(ScriptRecord script, ScriptOp op, PluginSet set)
    {
        if (script.Mode != ScriptMode.Cutscene)
        {
            if (op is ScriptOp.TrackStart or ScriptOp.TrackStop or ScriptOp.TrackSignal or ScriptOp.TrackWait)
                yield return $"Only a cut-scene has side tracks: a {RecordRules.Named(script.Mode)} plays with the world going on round it and has no stage. One that a cut-scene runs is played over the cut-scene's tracks.";
            else if (op is ScriptOp.CameraGoRound or ScriptOp.CameraAim { And: not null })
                yield return $"Only a cut-scene's camera can {(op is ScriptOp.CameraGoRound ? "go round something" : "be aimed at two")}: a {RecordRules.Named(script.Mode)}'s is the game's own.";
            else if (op is ScriptOp.CameraAim { Face: true })
                yield return $"Only a cut-scene's camera can be aimed at a face: a {RecordRules.Named(script.Mode)}'s is the game's own.";
            else if (op is ScriptOp.ActorFade)
                yield return $"Only a cut-scene can fade someone: a {RecordRules.Named(script.Mode)} brings no one in, and whoever's about is the world's.";
            else if (op is ScriptOp.ActorLook)
                yield return $"Only a cut-scene can have someone look at something: a {RecordRules.Named(script.Mode)} brings no one in, and whoever's about is the world's.";
            if (op is not ScriptOp.ActorExpress)
                yield break;
        }
        switch (op)
        {
            case ScriptOp.ActorExpress { Strength: < 0 or > 1 or float.NaN }:
                yield return ScriptOp.ActorExpress.NoStrength;
                break;
            case ScriptOp.ActorExpress { Ticks: < 0 }:
                yield return ScriptOp.ActorExpress.NoTime;
                break;
            case ScriptOp.ActorLook { EyesOnly: true, Tilt: not 0 }:
                yield return ScriptOp.ActorLook.NoTilt;
                break;
            case ScriptOp.CameraAim { And: not null, Entity: null }:
                yield return "It's the middle of two actors that the camera can be aimed at, so with an and it needs an entity.";
                break;
            case ScriptOp.CameraAim { Face: true, Entity: null }:
                yield return "It's an actor's face that the camera can be aimed at, so with a face it needs an entity.";
                break;
            case ScriptOp.ActorFade { Ticks: < 0 }:
                yield return "A fade takes 0 ticks or more.";
                break;
            case ScriptOp.ActorLook { At: not null, Mark: not null }:
                yield return "It's an actor or a mark that they look at: one of the two.";
                break;
            case ScriptOp.ActorLook { Ticks: < 0 }:
                yield return "Coming to look at something takes 0 ticks or more.";
                break;
            case ScriptOp.BodySize { Problem: { } problem }:
                yield return problem;
                break;
            case ScriptOp.ActorHold { Scale: <= 0 }:
                yield return ScriptOp.ActorHold.NoSize;
                break;
            case ScriptOp.CameraGoRound { Ticks: < 1 }:
                yield return "Going round takes a tick or more.";
                break;
            case ScriptOp.CameraGoRound { Distance: <= 0 }:
                yield return "The camera goes round at a distance of more than 0.";
                break;
            case ScriptOp.TrackStart { Track.Length: 0 } or ScriptOp.TrackStop { Track.Length: 0 }:
                yield return "A track has a name, to wait for it or stop it by.";
                break;
            case ScriptOp.TrackStart start when start.Node is null == start.Script is null:
                yield return "A track runs nodes from a node of this script, or another script: one of the two.";
                break;
            case ScriptOp.TrackStart { Node: not null } start when start.About is not null || start.Marks != 0:
                yield return "Whom it's about and what its marks count from are another script's to be told: nodes of this one have this one's.";
                break;
            case ScriptOp.TrackStart { Script: { Type: RecordTypes.Script } id } when set.TryGet<ScriptRecord>(id) is { Mode: not ScriptMode.Cutscene and var mode }:
                yield return $"Only a cut-scene can run beside one, and {id} is a {RecordRules.Named(mode)}.";
                break;
            case ScriptOp.TrackSignal { Signal.Length: 0 }:
                yield return "A signal has a name, to be waited for by.";
                break;
            case ScriptOp.TrackWait wait when string.IsNullOrEmpty(wait.Track) == string.IsNullOrEmpty(wait.Signal):
                yield return "It waits for a track or for a signal: one of the two.";
                break;
        }
    }

    /// <summary>What a track comes to that only the script itself can do, each node told of once.</summary>
    private static List<(ScriptRecord Of, ScriptNode Node, string Problem)> Beside(ScriptRecord script, ScriptOp.TrackStart start, PluginSet set, HashSet<(RecordId, int)> walked)
    {
        var found = new List<(ScriptRecord, ScriptNode, string)>();
        var next = new Stack<(ScriptRecord Script, int Node)>();
        if (start.Node is { } from)
            next.Push((script, from));
        else
            Runs(start.Script);
        while (next.TryPop(out var at))
        {
            if (!walked.Add((at.Script.Id, at.Node)) || at.Script.NodeAt(at.Node) is not { } node)
                continue;
            if (node.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case || node.Text.Length > 0)
                found.Add((at.Script, node, $"a side track says nothing and asks nothing: the box is the main line's. Have it end before, with script.end or with nowhere to go on to."));
            var ops = (node.Setup ?? []).Select(o => (Op: o, Place: OpUse.Setup)).Concat(node.Effect is { } effect ? [(effect, OpUse.Effect)] : []);
            foreach (var (op, _) in ops.Where(o => o.Op.Use != OpUse.None && !o.Op.RunsBeside(o.Place)))
                found.Add((at.Script, node, $"{op.Name} is the main line's to run: a side track only stages the scene, as how far it's got goes by how fast the player reads."));
            foreach (var called in node.Effect is ScriptOp.ScriptCall call ? call.Scripts : [])
                Runs(called);
            if (node.Effect is ScriptOp.ScriptEnd)
                continue;
            foreach (var link in node.Links ?? [])
                next.Push((at.Script, link));
        }
        return found;

        void Runs(RecordId? id)
        {
            if (id is { Type: RecordTypes.Script } other && set.TryGet<ScriptRecord>(other) is { } runs)
                next.Push((runs, 0));
        }
    }
}
