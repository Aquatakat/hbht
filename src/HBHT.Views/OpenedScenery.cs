using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Leaves out of what a chunk draws what's inside the openings that hide it (<see cref="Plugins.Records.OpeningObject.Hides"/>,
/// docs/systems/plugins.md#openings): the meshes any goes through are swapped for ones of what's left of their triangles, and swapped
/// back as it goes. The nodes stay, with their materials, which are by surface, so a surface with nothing left keeps its place.
/// </summary>
internal sealed class OpenedScenery
{
    private readonly Dictionary<MeshInstance3D, ArrayMesh> _whole = [];

    /// <summary>Cuts the boxes out of a copy of a scene. Its billboards and what's on an armature are left whole. On any thread, as the scene's made on.</summary>
    /// <param name="at">Where it is in its chunk.</param>
    /// <param name="boxes">In the chunk's coordinates.</param>
    public void Cut(Node3D scene, Transform3D at, IReadOnlyList<OpeningBox> boxes)
    {
        if (boxes.Count == 0)
            return;
        if (scene is MeshInstance3D { Skin: null, Mesh: ArrayMesh mesh } instance && Cut(mesh, at, boxes) is { } cut)
        {
            _whole.TryAdd(instance, mesh);
            instance.Mesh = cut;
        }
        foreach (var child in scene.GetChildren())
        {
            if (child is Node3D { TopLevel: false } inner)
                Cut(inner, at * inner.Transform, boxes);
        }
    }

    /// <summary>Puts every mesh back whole.</summary>
    public void Mend()
    {
        foreach (var (instance, mesh) in _whole)
        {
            // One that's been put out or opened is gone.
            if (GodotObject.IsInstanceValid(instance))
                instance.Mesh = mesh;
        }
        _whole.Clear();
    }

    private static ArrayMesh? Cut(ArrayMesh mesh, Transform3D at, IReadOnlyList<OpeningBox> boxes)
    {
        var bounds = at * mesh.GetAabb();
        if (mesh.GetBlendShapeCount() > 0 || !boxes.Any(b => b.Bounds() is var (least, most) && bounds.Intersects(new Aabb(least.ToGodot(), (most - least).ToGodot()))))
            return null;
        var (isCut, made) = (false, new ArrayMesh());
        for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            var arrays = mesh.SurfaceGetArrays(surface);
            var primitive = mesh.SurfaceGetPrimitiveType(surface);
            if (primitive == Mesh.PrimitiveType.Triangles && Cut(arrays, at, boxes) is { } left)
                (isCut, arrays) = (true, left);
            made.AddSurfaceFromArrays(primitive, arrays);
            made.SurfaceSetMaterial(surface, mesh.SurfaceGetMaterial(surface));
        }
        return isCut ? made : null;
    }

    /// <summary>A surface's arrays with the boxes cut out, or null where none goes through it.</summary>
    private static Godot.Collections.Array? Cut(Godot.Collections.Array arrays, Transform3D at, IReadOnlyList<OpeningBox> boxes)
    {
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] corners = arrays[(int)Mesh.ArrayType.Index].AsInt32Array() is { Length: > 0 } index ? index : [.. Enumerable.Range(0, points.Length)];
        var placed = points.Select(p => (at * p).ToNumerics()).ToArray();
        var left = new List<int>();
        // Each corner the cut made, by how much it has of each of its triangle's own.
        var added = new List<(int A, int B, int C, System.Numerics.Vector3 Share)>();
        var isCut = false;
        for (var i = 0; i + 2 < corners.Length; i += 3)
        {
            var (a, b, c) = (corners[i], corners[i + 1], corners[i + 2]);
            if (OpeningBox.CutDrawn(placed[a], placed[b], placed[c], boxes) is not { } pieces)
            {
                left.AddRange([a, b, c]);
                continue;
            }
            isCut = true;
            foreach (var piece in pieces)
            {
                foreach (var corner in new[] { piece.A, piece.B, piece.C })
                {
                    left.Add(points.Length + added.Count);
                    added.Add((a, b, c, OpeningBox.Share(corner, placed[a], placed[b], placed[c])));
                }
            }
        }
        if (!isCut)
            return null;
        // Nothing's left: a triangle with no size, as a surface can't be empty.
        if (left.Count == 0)
            left.AddRange([0, 0, 0]);
        var made = new Godot.Collections.Array();
        made.Resize((int)Mesh.ArrayType.Max);
        T[] With<[MustBeVariant] T>(T[] own, Func<T, T, T, System.Numerics.Vector3, T> mix) => [.. own, .. added.Select(p => mix(own[p.A], own[p.B], own[p.C], p.Share))];
        made[(int)Mesh.ArrayType.Vertex] = With(points, (a, b, c, s) => a * s.X + b * s.Y + c * s.Z);
        if (arrays[(int)Mesh.ArrayType.Normal].AsVector3Array() is { Length: > 0 } normals)
            made[(int)Mesh.ArrayType.Normal] = With(normals, (a, b, c, s) => (a * s.X + b * s.Y + c * s.Z).Normalized());
        if (arrays[(int)Mesh.ArrayType.Color].AsColorArray() is { Length: > 0 } colours)
            made[(int)Mesh.ArrayType.Color] = With(colours, (a, b, c, s) => a * s.X + b * s.Y + c * s.Z);
        foreach (var uv in new[] { Mesh.ArrayType.TexUV, Mesh.ArrayType.TexUV2 })
        {
            if (arrays[(int)uv].AsVector2Array() is { Length: > 0 } its)
                made[(int)uv] = With(its, (a, b, c, s) => a * s.X + b * s.Y + c * s.Z);
        }
        made[(int)Mesh.ArrayType.Index] = left.ToArray();
        return made;
    }
}
