using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Sets how much there is of each shape key of a scene's meshes, which only a mod's own models have (docs/formats/animation.md#shape-keys). Godot bends a mesh by them before its bones do and before its material's own vertex code runs. What
/// there is of each is the core's to say; a scene without any costs nothing.
/// </summary>
public sealed class ShapedMeshes
{
    private readonly (MeshInstance3D Mesh, int Index)[][] _meshes;
    private readonly float[] _shown;

    private ShapedMeshes((MeshInstance3D, int)[][] meshes)
    {
        _meshes = meshes;
        _shown = new float[meshes.Length];
        Array.Fill(_shown, float.NaN);
    }

    /// <summary>Those of an instance of a scene, by its shape keys, or null for a scene with none.</summary>
    public static ShapedMeshes? For(Node root, IReadOnlyList<FaceShape>? shapes)
    {
        if (shapes is not { Count: > 0 })
            return null;
        var meshes = Nodes.FindAll<MeshInstance3D>(root).ToLookup(m => m.Name.ToString());
        return new ShapedMeshes([.. shapes.Select(s => s.Meshes.SelectMany(m => meshes[m.Node].Take(1).Where(mesh => mesh.GetBlendShapeCount() > m.Index).Select(mesh => (mesh, m.Index))).ToArray())]);
    }

    /// <summary>Has as much of each as there's to be. What hasn't changed is left be.</summary>
    public void Set(ReadOnlySpan<float> weights)
    {
        for (var i = 0; i < _shown.Length; i++)
        {
            if (_shown[i] == weights[i])
                continue;
            _shown[i] = weights[i];
            foreach (var (mesh, index) in _meshes[i])
                mesh.SetBlendShapeValue(index, weights[i]);
        }
    }
}
