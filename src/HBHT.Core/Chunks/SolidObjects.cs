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
            if (o is SceneObject { Blocks: true } scene && map.IsActive(o.Index) && ShapeOf(plugins, scene, scene.Models.Count > 0 ? map.Nearest(scene) : null) is { } shape)
                yield return (scene, shape.Scene, shape.Made);
        }
    }

    /// <summary>An object's collision where it stands, in its chunk's coordinates, showing the first of its models.</summary>
    public IEnumerable<CollisionTriangle> Of(SceneObject o) =>
        o.Blocks && ShapeOf(plugins, o, o.Models.FirstOrDefault()) is { } shape ? Placed(o, shape.Scene, shape.Made) : [];

    public IEnumerable<CollisionTriangle> Placed(SceneObject o, RecordId scene, bool made) =>
        _shapes.GetOrAdd((scene, made), s => SolidShape.For(plugins, s.Scene, s.Made)).Placed(o);

    /// <summary>Reads every shape a chunk could need, ahead of its loading.</summary>
    public void Warm(ChunkRecord chunk)
    {
        foreach (var o in chunk.Objects.OfType<SceneObject>().Where(o => o.Blocks))
        {
            foreach (var model in o.Models.Take(1).Append(o.Opened).Append(o.Destroyed))
            {
                if (ShapeOf(plugins, o, model) is { } shape)
                    _shapes.GetOrAdd(shape, s => SolidShape.For(plugins, s.Scene, s.Made));
            }
        }
    }

    /// <summary>
    /// The objects of a chunk that block the way, for the editor, each with its shape as its files are now and whether it's there with no flags set. A chunk with none costs a look through its objects.
    /// </summary>
    public static IEnumerable<SolidObject> AsPlaced(PluginSet plugins, ChunkRecord chunk)
    {
        foreach (var o in chunk.Objects)
        {
            if (o is not SceneObject { Blocks: true } scene || ShapeOf(plugins, scene, scene.Models.FirstOrDefault()) is not { } shape)
                continue;
            // A container's model is there while the container is.
            var isThere = MapObjectPresence.There(chunk.Objects.OfType<ContainerObject>().FirstOrDefault(c => c.Link is { } link && chunk.Object(link) == o) ?? o, _ => false);
            yield return new SolidObject(chunk.ObjectId(o), scene, shape.Made, SolidShape.FileOf(plugins, shape.Scene), isThere);
        }
    }

    // The shape its author made for it, whatever it shows; else what it shows, an actor as its scene stands before anything moves it.
    private static (RecordId Scene, bool Made)? ShapeOf(PluginSet plugins, SceneObject o, SceneModel? shown)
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

/// <summary>A scene object that blocks the way, as the editor has it.</summary>
/// <param name="Made">Whether its shape is one made for it (<see cref="SceneObject.Shape"/>), every face of which blocks.</param>
/// <param name="File">The file its shape is from, or null where there's none.</param>
/// <param name="IsThere">Whether it's there with no flags set.</param>
public sealed record SolidObject(RecordId Id, SceneObject Object, bool Made, ModelFile? File, bool IsThere)
{
    /// <summary>Whether it's solid in the same places as another.</summary>
    public bool IsLike(SolidObject other) => (Id, Made, File, IsThere, Object.Position, Object.Rotation, Object.Scale)
        == (other.Id, other.Made, other.File, other.IsThere, other.Object.Position, other.Object.Rotation, other.Object.Scale);

    /// <summary>Its collision, in its chunk's coordinates.</summary>
    public IEnumerable<CollisionTriangle> Triangles() => SolidShape.Of(File, Made).Placed(Object);
}
