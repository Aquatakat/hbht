using HBHT.Core.Chunks;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A map set's collision, a mesh per chunk, coloured by surface or by role and drawn see-through
/// over the scenery, and which triangle is under the cursor. The scene objects that block the way have a mesh and a colour of their own.
/// </summary>
public sealed class CollisionLayer
{
    public enum Colouring { Off, Surface, Role }

    private static readonly Color[] SurfaceColours =
    [
        .. new[]
        {
            "#777777", "#b0b0b8", "#ff4d4d", "#ffffff", "#5cb85c", "#e8d18a", "#7a5c3a", "#ff8c1a", "#6b6b8f",
            "#b07a45", "#8f5a2e", "#9aa4ad", "#76828c", "#56606a", "#3d8bff",
        }.Select(html => Color.FromHtml(html)),
    ];

    private static readonly string[] RoleNames = ["Normal", "Toggle", "Trigger", "Expansion Pak only"];
    private static readonly Color[] RoleColours = [.. new[] { "#6f7480", "#ff9f43", "#ff4dd2", "#ffe14d" }.Select(html => Color.FromHtml(html))];

    private static readonly Shader Shader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, blend_mix, skip_vertex_transform;
            varying vec3 world_normal;
            void vertex() {
                world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                // Pulled a little toward the camera, so it lies over the scenery it traces.
                VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz * 0.998;
            }
            void fragment() {
                float light = 0.6 + 0.4 * abs(dot(world_normal, normalize(vec3(0.4, 1.0, 0.3))));
                ALBEDO = COLOR.rgb * light;
                ALPHA = 0.75;
            }
            """,
    };

    /// <summary>The colour of the scene objects that block the way, which is none of the surfaces' or roles'.</summary>
    private static readonly Color SolidColour = Color.FromHtml("#b45cff");

    // A face blocks from its front alone, so its back is drawn nearly black.
    private static readonly Shader SolidShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, blend_mix, depth_draw_always, skip_vertex_transform;
            varying vec3 world_normal;
            varying vec3 seen_normal;
            void vertex() {
                world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                seen_normal = (MODELVIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
                VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz * 0.998;
            }
            void fragment() {
                float light = 0.6 + 0.4 * abs(dot(world_normal, normalize(vec3(0.4, 1.0, 0.3))));
                ALBEDO = COLOR.rgb * (dot(seen_normal, VERTEX) < 0.0 ? light : 0.12);
                ALPHA = 0.75;
            }
            """,
    };

    private readonly ShaderMaterial _solidMaterial = new() { Shader = SolidShader };
    private readonly Dictionary<RecordId, Solid> _solids = [];

    /// <summary>A scene object that blocks the way, its triangles as a chunk's are, and its chunk's origin.</summary>
    private sealed record Solid(SolidObject Of, Chunk Shape, Vector3 Origin);

    private readonly ShaderMaterial _material = new() { Shader = Shader };
    private readonly Dictionary<(int Row, int Column), Chunk> _chunks = [];

    /// <summary>A chunk's triangles, in the map set's coordinates.</summary>
    private sealed class Chunk(ChunkRecord entry, CollisionTriangle[] triangles, Vector3[] corners, Aabb bounds, MeshInstance3D? mesh)
    {
        /// <summary>The triangles as they are with no opening in them, where one cuts them.</summary>
        public CollisionTriangle[]? Whole { get; init; }
        public ChunkRecord Entry { get; set; } = entry;
        public CollisionTriangle[] Triangles { get; } = triangles;
        public Vector3[] Corners { get; } = corners;
        public Aabb Bounds { get; } = bounds;
        public MeshInstance3D? Mesh { get; } = mesh;
    }

    /// <summary>A triangle a ray meets.</summary>
    /// <param name="Solid">The scene object whose it is, or null for the chunk's own.</param>
    /// <param name="IsBack">Whether it's met from behind, where it doesn't block.</param>
    public readonly record struct Hit(ChunkRecord Chunk, CollisionTriangle Triangle, Vector3 Point, float Distance, RecordId? Solid, bool IsBack);

    public Node3D Node { get; } = new() { Name = "Collision" };

    public int Triangles => _chunks.Values.Sum(c => c.Triangles.Length) + _solids.Values.Sum(s => s.Shape.Triangles.Length);

    public void Clear()
    {
        foreach (var chunk in _chunks.Values)
            chunk.Mesh?.QueueFree();
        _chunks.Clear();
        foreach (var solid in _solids.Values)
            solid.Shape.Mesh?.QueueFree();
        _solids.Clear();
        _openings = [];
    }

    /// <summary>Takes a chunk's collision out.</summary>
    public void Remove(ChunkRecord chunk)
    {
        if (_chunks.Remove((chunk.Row, chunk.Column), out var loaded))
            loaded.Mesh?.QueueFree();
        Place(chunk, [], default);
    }

    /// <summary>Has a chunk's scene objects that block the way as an edit left them. Those that are as they were stay.</summary>
    /// <returns>Whether any came, went or changed.</returns>
    public bool Place(ChunkRecord chunk, IReadOnlyList<SolidObject> solids, Vector3 origin)
    {
        var changed = false;
        foreach (var (id, was) in _solids.Where(s => s.Value.Shape.Entry.Id == chunk.Id).ToList())
        {
            if (solids.FirstOrDefault(s => s.Id == id) is { } now && now.IsLike(was.Of) && was.Origin == origin)
            {
                was.Shape.Entry = chunk;
                continue;
            }
            was.Shape.Mesh?.QueueFree();
            _solids.Remove(id);
            changed = true;
        }
        foreach (var solid in solids.Where(s => !_solids.ContainsKey(s.Id)))
        {
            var shape = Make(chunk, [.. solid.Triangles()], origin, _solidMaterial);
            Draw(shape, _ => SolidColour);
            _solids[solid.Id] = new Solid(solid, shape, origin);
            changed = true;
        }
        return changed;
    }

    private IReadOnlyList<OpeningBox> _openings = [];

    /// <summary>Has the way open through the chunks' collision inside these boxes, in the map set's coordinates, in place of any before. Returns whether that changed any chunk.</summary>
    public bool Open(IReadOnlyList<OpeningBox> openings, MapSetRecord set, Colouring colouring, bool pak)
    {
        if (openings.SequenceEqual(_openings))
            return false;
        _openings = openings;
        var changed = false;
        foreach (var (key, chunk) in _chunks.ToList())
            changed |= Cut(key, chunk, set.Origin(chunk.Entry), colouring, pak);
        return changed;
    }

    private bool Cut((int Row, int Column) key, Chunk chunk, System.Numerics.Vector3 origin, Colouring colouring, bool pak)
    {
        OpeningBox[] boxes = [.. _openings.Select(o => o.Moved(-origin))];
        var whole = chunk.Whole ?? chunk.Triangles;
        var seams = new OpeningBox.Seams();
        var isCut = false;
        var left = new List<CollisionTriangle>();
        foreach (var t in whole)
        {
            if (OpeningBox.Cut(t, boxes, seams) is { } pieces)
            {
                isCut = true;
                left.AddRange(pieces);
            }
            else
            {
                left.Add(t);
            }
        }
        if (!isCut && chunk.Whole is null)
            return false;
        chunk.Mesh?.QueueFree();
        Colour(_chunks[key] = Make(chunk.Entry, left, origin.ToGodot(), _material, isCut ? whole : null), colouring, pak);
        return true;
    }

    /// <summary>Shows the collision of the scene objects that are shown, and hides the rest's.</summary>
    public void ShowSolids(Func<SceneObject, bool> isShown)
    {
        foreach (var solid in _solids.Values)
        {
            if (solid.Shape.Mesh is { } mesh)
                mesh.Visible = isShown(solid.Of.Object);
        }
    }

    /// <summary>Draws a scene object's collision where the object is being moved to.</summary>
    /// <param name="at">Where the object is in its chunk.</param>
    public void Carry(RecordId id, Transform3D at)
    {
        if (_solids.GetValueOrDefault(id) is not { Shape.Mesh: { } mesh } solid)
            return;
        var o = solid.Of.Object;
        var q = o.Orientation();
        var was = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)) * Basis.FromScale(o.Scale.ToGodot()), o.Position.ToGodot());
        if (was.Basis.Determinant() != 0)
            mesh.Transform = new Transform3D(Basis.Identity, solid.Origin) * at * was.AffineInverse() * new Transform3D(Basis.Identity, -solid.Origin);
    }

    /// <summary>The collision in a chunk's cell, its own as it was, is the chunk's as an edit left it.</summary>
    public void Follow(ChunkRecord chunk)
    {
        if (_chunks.TryGetValue((chunk.Row, chunk.Column), out var loaded))
            loaded.Entry = chunk;
    }

    public bool Contains(ChunkRecord chunk) => _chunks.ContainsKey((chunk.Row, chunk.Column));

    /// <summary>The chunk's collision bounds, in the map set's coordinates, if it has any.</summary>
    public Aabb? Bounds(ChunkRecord chunk) =>
        _chunks.TryGetValue((chunk.Row, chunk.Column), out var c) && c.Triangles.Length > 0 ? c.Bounds : null;

    /// <summary>
    /// The middle of the trigger triangles in a chunk that run its object <paramref name="target"/>, in
    /// the map set's coordinates, or null if none do or the chunk isn't loaded.
    /// </summary>
    public Vector3? TriggerCentre(ChunkRecord entry, int target)
    {
        if (!_chunks.TryGetValue((entry.Row, entry.Column), out var chunk))
            return null;
        var sum = Vector3.Zero;
        var count = 0;
        for (var i = 0; i < chunk.Triangles.Length; i++)
        {
            if (chunk.Triangles[i].Role != CollisionRole.Trigger || chunk.Triangles[i].Target != target)
                continue;
            sum += chunk.Corners[3 * i] + chunk.Corners[3 * i + 1] + chunk.Corners[3 * i + 2];
            count += 3;
        }
        return count > 0 ? sum / count : null;
    }

    /// <summary>Adds a chunk's collision, read from its map's asset, at its origin.</summary>
    public void Add(ChunkRecord entry, IReadOnlyList<CollisionTriangle> triangles, Vector3 origin, Colouring colouring, bool pak)
    {
        var key = (entry.Row, entry.Column);
        var chunk = _chunks[key] = Make(entry, triangles, origin, _material);
        if (_openings.Count == 0 || !Cut(key, chunk, origin.ToNumerics(), colouring, pak))
            Colour(chunk, colouring, pak);
    }

    private Chunk Make(ChunkRecord entry, IReadOnlyList<CollisionTriangle> triangles, Vector3 origin, Material material, CollisionTriangle[]? whole = null)
    {
        var corners = new Vector3[triangles.Count * 3];
        for (var i = 0; i < triangles.Count; i++)
        {
            corners[3 * i] = triangles[i].A.ToGodot() + origin;
            corners[3 * i + 1] = triangles[i].B.ToGodot() + origin;
            corners[3 * i + 2] = triangles[i].C.ToGodot() + origin;
        }
        var bounds = new Aabb(corners.Length > 0 ? corners[0] : origin, Vector3.Zero);
        foreach (var corner in corners)
            bounds = bounds.Expand(corner);
        MeshInstance3D? mesh = null;
        if (corners.Length > 0)
        {
            mesh = new MeshInstance3D { Name = entry.Name, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            Node.AddChild(mesh);
        }
        return new Chunk(entry, [.. triangles], corners, bounds, mesh) { Whole = whole };
    }

    /// <summary>Colours every chunk's triangles, dimming the Expansion Pak's when it's out, as the game makes them passable.</summary>
    public void Recolour(Colouring colouring, bool pak)
    {
        Node.Visible = colouring != Colouring.Off;
        foreach (var chunk in _chunks.Values)
            Colour(chunk, colouring, pak);
    }

    /// <summary>The surfaces or roles the loaded triangles have, with their names and colours, for the legend.</summary>
    public IEnumerable<(string Name, Color Colour)> Legend(Colouring colouring)
    {
        if (colouring == Colouring.Off)
            return [];
        var used = _chunks.Values.SelectMany(c => c.Triangles).Select(t => colouring == Colouring.Role ? (int)t.Role : t.Surface).Distinct().Order();
        var own = used.Select(v => colouring == Colouring.Role ? (RoleName(v), RoleColours[v]) : (SurfaceNames.Of(v), SurfaceColour(v)));
        return _solids.Count > 0 ? own.Append(("Solid models", SolidColour)) : own;
    }

    public static string RoleName(int role) => role >= 0 && role < RoleNames.Length ? RoleNames[role] : $"Role {role}";

    /// <summary>The nearest triangle along a ray.</summary>
    /// <param name="isSeen">Only one that faces the ray's start, and isn't see-through: the back of a cliff or a ceiling isn't drawn, so what's behind it is what's seen.</param>
    public Hit? Cast(Vector3 from, Vector3 direction, bool isSeen = false)
    {
        Hit? best = null;
        foreach (var (chunk, solid) in _chunks.Values.Select(c => (c, (RecordId?)null)).Concat(_solids.Where(s => s.Value.Shape.Mesh is { Visible: true }).Select(s => (s.Value.Shape, (RecordId?)s.Key))))
        {
            if (chunk.Triangles.Length == 0 || !Meets(chunk.Bounds.Grow(0.01f), from, direction))
                continue;
            for (var i = 0; i < chunk.Triangles.Length; i++)
            {
                var isBack = (chunk.Corners[3 * i + 1] - chunk.Corners[3 * i]).Cross(chunk.Corners[3 * i + 2] - chunk.Corners[3 * i]).Dot(direction) > 0;
                if (isSeen && (isBack || chunk.Triangles[i].Flags.HasFlag(CollisionFlags.SeeThrough)))
                    continue;
                var distance = RayTriangle(from, direction, chunk.Corners[3 * i], chunk.Corners[3 * i + 1], chunk.Corners[3 * i + 2]);
                if (distance is { } d && (best is null || d < best.Value.Distance))
                    best = new Hit(chunk.Entry, chunk.Triangles[i], from + direction * d, d, solid, isBack);
            }
        }
        return best;
    }

    private static Color SurfaceColour(int surface) =>
        surface >= 0 && surface < SurfaceColours.Length ? SurfaceColours[surface] : Color.FromHsv(surface * 0.13f % 1, 0.7f, 0.85f);

    private static void Colour(Chunk chunk, Colouring colouring, bool pak) => Draw(chunk, t =>
    {
        var colour = colouring == Colouring.Role ? RoleColours[Math.Clamp((int)t.Role, 0, RoleColours.Length - 1)] : SurfaceColour(t.Surface);
        return t.Role == CollisionRole.ExpansionPak && !pak ? colour.Darkened(0.8f) : colour;
    });

    private static void Draw(Chunk chunk, Func<CollisionTriangle, Color> colourOf)
    {
        if (chunk.Mesh is null)
            return;
        var colours = new Color[chunk.Corners.Length];
        var normals = new Vector3[chunk.Corners.Length];
        for (var i = 0; i < chunk.Triangles.Length; i++)
        {
            var colour = colourOf(chunk.Triangles[i]);
            var (a, b, c) = (chunk.Corners[3 * i], chunk.Corners[3 * i + 1], chunk.Corners[3 * i + 2]);
            var normal = (b - a).Cross(c - a).Normalized();
            for (var k = 0; k < 3; k++)
            {
                colours[3 * i + k] = colour;
                normals[3 * i + k] = normal;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = chunk.Corners;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        chunk.Mesh.Mesh = mesh;
    }

    /// <summary>Whether a ray meets a box, by the slabs.</summary>
    internal static bool Meets(Aabb box, Vector3 from, Vector3 direction)
    {
        var (near, far) = (0f, float.MaxValue);
        for (var axis = 0; axis < 3; axis++)
        {
            var (o, d, min, max) = (from[axis], direction[axis], box.Position[axis], box.End[axis]);
            if (Math.Abs(d) < 1e-12f)
            {
                if (o < min || o > max)
                    return false;
                continue;
            }
            var (t1, t2) = ((min - o) / d, (max - o) / d);
            near = Math.Max(near, Math.Min(t1, t2));
            far = Math.Min(far, Math.Max(t1, t2));
            if (near > far)
                return false;
        }
        return true;
    }

    /// <summary>Möller–Trumbore: how far along the ray it meets the triangle, from either side.</summary>
    internal static float? RayTriangle(Vector3 from, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var p = direction.Cross(ac);
        var det = ab.Dot(p);
        if (Math.Abs(det) < 1e-9f)
            return null;
        var inverse = 1 / det;
        var s = from - a;
        var u = s.Dot(p) * inverse;
        if (u is < 0 or > 1)
            return null;
        var q = s.Cross(ab);
        var v = direction.Dot(q) * inverse;
        if (v < 0 || u + v > 1)
            return null;
        var t = ac.Dot(q) * inverse;
        return t > 0 ? t : null;
    }
}
