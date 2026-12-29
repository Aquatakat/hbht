using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>What a script does with a mark.</summary>
public enum MarkUse
{
    /// <summary>The camera is put there, or moves there.</summary>
    Camera,
    /// <summary>The camera looks there.</summary>
    Aim,
    /// <summary>The camera goes round it.</summary>
    Middle,
    /// <summary>Someone comes in there.</summary>
    Spawn,
    /// <summary>Someone walks or runs there.</summary>
    Walk,
    /// <summary>Someone turns to it.</summary>
    Face,
    /// <summary>Someone looks at it, turning only their head.</summary>
    Look,
}

/// <summary>A mark that one of a script's nodes names, as it's written, before what the marks count from.</summary>
/// <param name="Who">Whom it's for, by a place or by name, or null for the camera.</param>
public readonly record struct NamedMark(int Node, int Mark, MarkUse Use, RecordId? Who);

/// <summary>The marks that a script names, and what for.</summary>
public static class StageMarks
{
    /// <summary>Every one, in the order of the nodes.</summary>
    public static IEnumerable<NamedMark> Of(ScriptRecord script) => script.Nodes.SelectMany(Of);

    public static IEnumerable<NamedMark> Of(ScriptNode node) => node.Ops.Select(op => (NamedMark?)(op switch
    {
        ScriptOp.CameraCutTo { Mark: { } mark } => new(node.Index, mark, MarkUse.Camera, null),
        ScriptOp.CameraMoveTo { Mark: { } mark } => new(node.Index, mark, MarkUse.Camera, null),
        ScriptOp.CameraGoRound { Mark: { } mark } => new(node.Index, mark, MarkUse.Middle, null),
        ScriptOp.CameraMove { Mark: { } mark } => new(node.Index, mark, MarkUse.Aim, null),
        ScriptOp.ActorSpawn spawn => new(node.Index, spawn.Mark, MarkUse.Spawn, spawn.Entity),
        ScriptOp.ActorWalkTo walk => new(node.Index, walk.Mark, MarkUse.Walk, walk.Entity),
        ScriptOp.ActorRunTo run => new(node.Index, run.Mark, MarkUse.Walk, run.Entity),
        ScriptOp.ActorFace face => new(node.Index, face.Mark, MarkUse.Face, face.Entity),
        ScriptOp.ActorLook { Mark: { } mark } look => new(node.Index, mark, MarkUse.Look, look.Entity),
        _ => null,
    })).OfType<NamedMark>();

    /// <summary>A stage's reference points by their marks, the first of each, as the game looks them up.</summary>
    public static IReadOnlyDictionary<int, ReferencePointObject> On(PluginSet plugins, RecordId stage)
    {
        var points = new Dictionary<int, ReferencePointObject>();
        foreach (var point in plugins.TryGet<ChunkRecord>(stage)?.Objects.OfType<ReferencePointObject>() ?? [])
        {
            if (point.Mark is { } mark)
                points.TryAdd(mark, point);
        }
        return points;
    }

    /// <summary>The marks that a script names and its stage hasn't.</summary>
    public static IReadOnlyList<NamedMark> Missing(PluginSet plugins, ScriptRecord script, StageStart start)
    {
        var points = On(plugins, start.Stage);
        return [.. Of(script).Where(m => !points.ContainsKey((m.Mark + start.Start.Marks) & 0xFFFF))];
    }
}
