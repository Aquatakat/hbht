using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>The two that a 180° line goes through, and which side of it is the camera's: the one that <paramref name="Left"/> is on the left of the picture from.</summary>
/// <param name="Left">Where the one on the left is, in the map set, and <paramref name="Right"/> the one on the right.</param>
public readonly record struct ShotSides(Vector3 Left, Vector3 Right)
{
    /// <summary>Which way the camera's side is from the line, one long, or none for two who are on top of each other.</summary>
    public Vector3 Side => new Vector3(Left.Z - Right.Z, 0, Right.X - Left.X) is var side && side.Length() > 0.05f ? Vector3.Normalize(side) : Vector3.Zero;

    /// <summary>Whether a camera there would be over the line, so that the two change places in the picture. One that's on it isn't.</summary>
    public bool IsCrossedBy(Vector3 eye) => Vector3.Dot(eye - Left, Side) < -0.1f;
}

/// <summary>The 180° line that holds at a line of a cut-scene (<see cref="ScriptNode.LineOfAction"/>), with whoever the places in the party are.</summary>
/// <param name="Script">The script that says so, and <paramref name="Node"/> the node of it.</param>
public sealed record StageSides(RecordId Left, RecordId Right, RecordId Script, int Node)
{
    /// <summary>What holds at a node as a film comes to it: what it says itself, or else the last on the way there that said. Null for none.</summary>
    /// <param name="hasOwn">Whether what it says itself counts.</param>
    public static StageSides? At(PluginSet plugins, StageFilm film, StageSpan span, RecordId script, int node, bool hasOwn = true)
    {
        StageSides? holds = null;
        foreach (var e in film.Events.ToList())
        {
            if (e.First > span.Last)
                break;
            // What's on another side track is beside the way here.
            if (e.Track is not null && e.Track != span.Track || e.Kind is StageEventKind.Read or StageEventKind.Ended || e.Kind == StageEventKind.Offered && (e.Script != script || e.Node != node))
                continue;
            var isHere = e.Script == script && e.Node == node;
            if ((hasOwn || !isHere) && StageStart.Read(plugins, e.Script)?.NodeAt(e.Node)?.LineOfAction is { } line)
                holds = line is { Off: false, Left: { } left, Right: { } right } ? new StageSides(e.Cast?.At(left) ?? left, e.Cast?.At(right) ?? right, e.Script, e.Node) : null;
            if (isHere)
                break;
        }
        return holds;
    }

    /// <summary>Where the two are, or null where either isn't there.</summary>
    public ShotSides? Of(IReadOnlyList<StagePerson> people) => people.LastOrDefault(p => p.Entity == Left) is { } left && people.LastOrDefault(p => p.Entity == Right) is { } right ? new ShotSides(left.Eyes, right.Eyes) : null;
}
