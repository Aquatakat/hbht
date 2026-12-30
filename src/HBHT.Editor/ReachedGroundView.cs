using HBHT.Core.Movement;
using Godot;

namespace HBHT.Editor;

/// <summary>Draws the ground where standing has something reach the player (<see cref="ReachedGround"/>): coloured more toward the edge of it, with a line at the edge, and clear about its middle.</summary>
internal static class ReachedGroundView
{
    private const string Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, shadows_disabled, skip_vertex_transform;
        uniform vec4 colour : source_color;
        uniform vec3 about;
        uniform float range;
        uniform bool is_flat;
        uniform bool is_cut;
        varying vec3 middle;
        void vertex() {
            // Where the middle of the player's sphere is, for one who stands here.
            middle = VERTEX + vec3(0.0, UV.x, 0.0);
            // Pulled a little toward the camera, so it lies over the scenery.
            VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz * 0.997;
        }
        void fragment() {
            vec3 by = middle - about;
            float far = is_flat ? length(by.xz) : length(by);
            // Before anything is thrown away, as its neighbours are needed for it.
            float pixel = max(fwidth(far), 1e-5);
            if (far > range) discard;
            float fill = 0.2 * smoothstep(0.3, 1.0, far / range);
            float line = 1.0 - smoothstep(1.0, 2.5, (range - far) / pixel);
            ALBEDO = colour.rgb;
            ALPHA = is_cut ? 0.7 : max(fill, 0.7 * line);
        }
        """;

    private static readonly Shader Shader = new() { Code = Code };

    /// <summary>The ground as a mesh, or null where there's none about it.</summary>
    public static MeshInstance3D? Make(ReachedGround ground, Color colour)
    {
        if (ground.Floors.Count == 0)
            return null;
        var mesh = new ArrayMesh();
        Add(mesh, Mesh.PrimitiveType.Triangles, [.. ground.Floors.SelectMany(f => new[] { f.A.ToGodot(), f.B.ToGodot(), f.C.ToGodot() })], [.. ground.Floors.SelectMany(f => Enumerable.Repeat(new Vector2(f.Lift, 0), 3))]);
        mesh.SurfaceSetMaterial(0, MaterialFor(ground, colour, isCut: false));
        if (ground.Cuts.Count > 0)
        {
            Add(mesh, Mesh.PrimitiveType.Lines, [.. ground.Cuts.SelectMany(c => new[] { c.A.ToGodot(), c.B.ToGodot() })], [.. ground.Cuts.SelectMany(c => Enumerable.Repeat(new Vector2(c.Lift, 0), 2))]);
            mesh.SurfaceSetMaterial(1, MaterialFor(ground, colour, isCut: true));
        }
        return new MeshInstance3D { Name = "ReachedGround", Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private static void Add(ArrayMesh mesh, Mesh.PrimitiveType type, Vector3[] corners, Vector2[] lifts)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners;
        arrays[(int)Mesh.ArrayType.TexUV] = lifts;
        mesh.AddSurfaceFromArrays(type, arrays);
    }

    private static ShaderMaterial MaterialFor(ReachedGround ground, Color colour, bool isCut)
    {
        var material = new ShaderMaterial { Shader = Shader, RenderPriority = 1 };
        material.SetShaderParameter("colour", colour);
        material.SetShaderParameter("about", ground.About.ToGodot());
        material.SetShaderParameter("range", ground.Range);
        material.SetShaderParameter("is_flat", ground.IsFlat);
        material.SetShaderParameter("is_cut", isCut);
        return material;
    }
}
