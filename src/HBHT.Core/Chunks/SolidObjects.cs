using System.Collections.Concurrent;
using HBHT.Core.MapObjects;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Chunks;

/// <summary>
/// The collision of the scene objects that block the way (<see cref="SceneObject.Blocks"/>), which goes with their chunk's own. A scene is
/// read once, from any thread (<see cref="Warm"/>).
/// </summary>
public sealed class SolidObjects(PluginSet plugins)
{
    private readonly ConcurrentDictionary<(RecordId Scene, bool Made), CollisionTriangle[]> _shapes = new();

    /// <summary>The objects of a loaded chunk that block the way as it stands, each with the scene its shape is from.</summary>
    public IEnumerable<(SceneObject Object, RecordId Scene, bool Made)> In(LoadedMap map)
    {
        foreach (var o in map.Record.Objects)
        {
            if (o is SceneObject { Blocks: true } scene && map.IsActive(o.Index) && ShapeOf(scene, scene.Models.Count > 0 ? map.Nearest(scene) : null) is { } shape)
                yield return (scene, shape.Scene, shape.Made);
        }
    }

    /// <summary>An object's collision where it stands, in its chunk's coordinates, showing the first of its models.</summary>
    public IEnumerable<CollisionTriangle> Of(SceneObject o) =>
        o.Blocks && ShapeOf(o, o.Models.FirstOrDefault()) is { } shape ? Placed(o, shape.Scene, shape.Made) : [];

    public IEnumerable<CollisionTriangle> Placed(SceneObject o, RecordId scene, bool made) =>
        _shapes.GetOrAdd((scene, made), s => SolidShape.For(plugins, s.Scene, s.Made)).Placed(o);

    /// <summary>Reads every shape a chunk could need, ahead of its loading.</summary>
    public void Warm(ChunkRecord chunk)
    {
        foreach (var o in chunk.Objects.OfType<SceneObject>().Where(o => o.Blocks))
        {
            foreach (var model in o.Models.Take(1).Append(o.Opened).Append(o.Destroyed))
            {
                if (ShapeOf(o, model) is { } shape)
                    _shapes.GetOrAdd(shape, s => SolidShape.For(plugins, s.Scene, s.Made));
            }
        }
    }

    // The shape its author made for it, whatever it shows; else what it shows, an actor as its scene stands before anything moves it.
    private (RecordId Scene, bool Made)? ShapeOf(SceneObject o, SceneModel? shown)
    {
        if (o.Shape is { } own)
            return (own, true);
        if (shown is null || shown.Empty)
            return null;
        if (shown.Model.Type != RecordTypes.Actor)
            return (shown.Model, false);
        return plugins.TryGet<ActorRecord>(shown.Model) is { } actor ? (actor.Scene, false) : null;
    }
}
