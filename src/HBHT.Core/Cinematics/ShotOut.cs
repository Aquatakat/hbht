using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// Writes a composed shot out for an artist's program to move its camera in (docs/systems/cinematics.md#a-move-from-blender): everything in the place that the shot draws, the cast going through it as they do there, and the
/// camera as it goes now, in the shot's own coordinates.
/// </summary>
public static class ShotOut
{
    /// <summary>A shot as a binary glTF. It holds the game's models, so it's for the author's own computer and never for a mod.</summary>
    /// <param name="last">The tick of its last picture.</param>
    /// <param name="nameOf">What one of the cast is called, by their key.</param>
    public static byte[] Write(PluginSet plugins, ShotPlay play, int last, Func<string, string> nameOf)
    {
        var (stage, made) = (play.Stage, new ShotModel(plugins, play.Shot.Id));
        if (stage.Zone is { } zone)
        {
            foreach (var (chunk, map) in zone.Chunks.All.OrderBy(c => c.Chunk.Row).ThenBy(c => c.Chunk.Column))
            {
                var corner = zone.Chunks.Origin(chunk) - stage.Origin;
                foreach (var scene in chunk.AllScenes)
                    Put(chunk.Name, scene, corner, Quaternion.Identity, Vector3.One);
                foreach (var o in map.Record.Objects.OfType<SceneObject>())
                {
                    // At its nearest, as a shot draws it.
                    if (map.IsActive(o.Index) && o.Models.Count > 0)
                        Put($"{chunk.Name} object {o.Index}", map.Nearest(o).Model, corner + o.Position, o.Orientation(), o.Scale);
                }
            }
        }
        else if (stage.Scene is { } scene)
        {
            Put("scene", scene, Vector3.Zero, Quaternion.Identity, Vector3.One);
        }

        foreach (var actor in play.Cast.Where(a => a.IsThere))
        {
            var record = actor.Look is { } look ? plugins.TryGet<ActorRecord>(look.Actor) : null;
            if ((record?.Scene ?? actor.Scene) is not { } model || plugins.SceneFile(model) is not { } file)
                continue;
            made.Move(nameOf(actor.Key), file, actor.Scale, record?.RootTransform, [.. Enumerable.Range(1, last).Select(t => Posed(actor.At(t), actor.GazeAt(t), actor.FingersAt(t)))],
                record?.Head is { } head && plugins.SceneFile(head.Scene) is { } on ? (on, head.Locator) : null, actor.Rig?.Head.Nodes, actor.Rig?.Head.Eyes);

            ShotModelPose Posed(ShotPose p, Gaze? gaze, IReadOnlyList<GripLayer>? fingers) => new(p.Feet - stage.Origin, MathF.Atan2(p.Heading.X, p.Heading.Y),
                record is null ? p.Animation : p.State >= 0 ? record.StateAt(p.State)?.Animation : null, Math.Max(0, p.Clock - 1), gaze?.Head is { } to ? actor.Rig!.Move(p.State, p.Clock, to) : null, EyeOf(p, gaze, 0), EyeOf(p, gaze, 1), fingers);

            Matrix4x4? EyeOf(ShotPose p, Gaze? gaze, int eye) => gaze is { } to && to.Eye(eye) != default && actor.Rig!.Stand(p.State, p.Clock) is { } stand ? HeadRig.EyeMove(stand, to.Head, eye, to.Eye(eye)) : null;
        }
        return made.Bytes([.. Enumerable.Range(1, last).Select(play.ViewAt).Select(v => new CameraSample(v.Eye - stage.Origin, v.Turn, v.Fov))], 1);

        void Put(string name, RecordId model, Vector3 at, Quaternion turn, Vector3 scale)
        {
            var actor = model.Type == RecordTypes.Actor ? plugins.TryGet<ActorRecord>(model) : null;
            if ((model.Type == RecordTypes.Actor ? actor?.Scene : model) is { } scene && plugins.SceneFile(scene) is { } file)
                made.Put(name, file, at, turn, scale, actor?.StateAt(actor.InitialState)?.Animation);
        }
    }
}
