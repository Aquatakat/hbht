using System.Collections.Concurrent;
using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>
/// The collision of a model that a chunk places and that blocks the way (<see cref="SceneObject.Blocks"/>): a scene's triangles as
/// collision triangles, in the scene's coordinates and then where an object places them.
/// </summary>
/// <remarks>
/// Each face is solid from its front alone, as a chunk's collision is, whether or not its material is drawn from both sides: with a back
/// as well, a body touching a wall is near enough behind its back to be pushed through (docs/systems/movement.md).
/// </remarks>
public static class SolidShape
{
    /// <summary>What each triangle does besides its edges and corners: it's reported as it's walked on, as every triangle the game loads is.</summary>
    private const CollisionFlags Plain = CollisionFlags.Callback;

    /// <summary>
    /// A model's shape, from its scene's faces. A model's own faces count where they're drawn solid: leaves, glass and light are passed
    /// through. Every face of a shape made to be walked into (<paramref name="made"/>) counts, however it's drawn.
    /// </summary>
    public static CollisionTriangle[] For(PluginSet plugins, RecordId scene, bool made) => Of(SceneMesh.For(plugins, scene), made);

    // The last read of each file, as the editor asks again at every edit.
    private static readonly ConcurrentDictionary<(string Path, bool Made), (ModelFile File, CollisionTriangle[] Shape)> Kept = new();

    /// <summary>A scene's file as it is now, or null where no plugin has one or it's gone.</summary>
    public static ModelFile? FileOf(PluginSet plugins, RecordId scene) =>
        plugins.FindAsset(scene, "glb") is { } path && new FileInfo(path) is { Exists: true } file ? new ModelFile(path, file.Length, file.LastWriteTimeUtc) : null;

    /// <summary>A model's shape as <see cref="For"/> has it, for the editor: read again only once its file has changed, and with nothing in it where the file can't be read.</summary>
    public static IReadOnlyList<CollisionTriangle> Of(ModelFile? file, bool made)
    {
        if (file is not { } its)
            return [];
        if (Kept.TryGetValue((its.Path, made), out var kept) && kept.File == its)
            return kept.Shape;
        CollisionTriangle[] shape;
        try
        {
            shape = Of(SceneMesh.Read(OrdinaryModel.ReadFile(its.Path)), made);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // It's being written, or was swapped for one that can't be drawn. It's read again next time.
            return [];
        }
        Kept[(its.Path, made)] = (its, shape);
        return shape;
    }

    public static CollisionTriangle[] Of(IEnumerable<SceneTriangle> triangles, bool made)
    {
        var solid = new List<CollisionTriangle>();
        // An edge or a corner is collided with once, by the first triangle that has it, as in the original's files (CollisionFlags.EdgeAB).
        var corners = new HashSet<(int, int, int)>();
        var edges = new HashSet<((int, int, int), (int, int, int))>();
        foreach (var t in triangles)
        {
            if (!made && t.Blend != SurfaceBlend.Opaque)
                continue;
            var (a, b, c) = t.Mirrored ? (t.A, t.C, t.B) : (t.A, t.B, t.C);
            // The collision world leaves these out, so they can't be the ones to have an edge.
            if (Vector3.Cross(b - a, c - a).Length() < 1e-6f)
                continue;
            var flags = Plain;
            var (p, q, r) = (Spot(a), Spot(b), Spot(c));
            Take(corners.Add(p), CollisionFlags.VertexA);
            Take(corners.Add(q), CollisionFlags.VertexB);
            Take(corners.Add(r), CollisionFlags.VertexC);
            Take(edges.Add(Between(p, q)), CollisionFlags.EdgeAB);
            Take(edges.Add(Between(q, r)), CollisionFlags.EdgeBC);
            Take(edges.Add(Between(r, p)), CollisionFlags.EdgeCA);
            solid.Add(new CollisionTriangle(a, b, c, 0, CollisionRole.Normal, flags));

            void Take(bool isFirst, CollisionFlags flag) => flags |= isFirst ? flag : 0;
        }
        return [.. solid];
    }

    /// <summary>A shape where an object places it, in its chunk's coordinates, its faces still facing out where the object's scale mirrors it.</summary>
    public static IEnumerable<CollisionTriangle> Placed(this IEnumerable<CollisionTriangle> shape, SceneObject o)
    {
        var place = o.Place();
        var mirrors = place.GetDeterminant() < 0;
        foreach (var t in shape)
        {
            var (a, b, c) = (Vector3.Transform(t.A, place), Vector3.Transform(t.B, place), Vector3.Transform(t.C, place));
            yield return mirrors ? t with { A = a, B = c, C = b, Flags = Mirrored(t.Flags) } : t with { A = a, B = b, C = c };
        }
    }

    // The flags of a triangle whose B and C change places.
    private static CollisionFlags Mirrored(CollisionFlags flags)
    {
        const CollisionFlags Moved = CollisionFlags.EdgeAB | CollisionFlags.EdgeCA | CollisionFlags.VertexB | CollisionFlags.VertexC;
        return flags & ~Moved
            | (flags.HasFlag(CollisionFlags.EdgeAB) ? CollisionFlags.EdgeCA : 0)
            | (flags.HasFlag(CollisionFlags.EdgeCA) ? CollisionFlags.EdgeAB : 0)
            | (flags.HasFlag(CollisionFlags.VertexB) ? CollisionFlags.VertexC : 0)
            | (flags.HasFlag(CollisionFlags.VertexC) ? CollisionFlags.VertexB : 0);
    }

    // Corners this near are one: a modelling program writes a corner once for each face that has it.
    internal static (int, int, int) Spot(Vector3 at) => ((int)MathF.Round(at.X * 1024), (int)MathF.Round(at.Y * 1024), (int)MathF.Round(at.Z * 1024));

    internal static ((int, int, int), (int, int, int)) Between((int, int, int) a, (int, int, int) b) => a.CompareTo(b) <= 0 ? (a, b) : (b, a);
}

/// <summary>A model's file as it was when it was looked at, so that a change to it can be told.</summary>
public readonly record struct ModelFile(string Path, long Size, DateTime Written);
