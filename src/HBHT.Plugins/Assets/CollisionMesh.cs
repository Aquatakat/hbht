using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>
/// What a collision triangle does besides block (<c>borg9_phys.flags</c>), as the ROM stores them: the
/// Borg9 reader parses them into this and the importer writes them unchanged. The game sets
/// <see cref="Callback"/> on every triangle it loads.
/// </summary>
[Flags]
public enum CollisionFlags
{
    None = 0,
    /// <summary>
    /// Things pass through it, and only its callbacks run. A trigger
    /// (<see cref="Records.ChangeCollisionAction"/>) can set this on a toggle to open the way.
    /// </summary>
    Passable = 0x1,
    /// <summary>Whatever touches it takes on its surface's speed property (gravity and drag). Never set.</summary>
    TakesSpeed = 0x2,
    /// <summary>
    /// Spheres collide with the edge from A to B as well as the face. Each edge and corner has its bit on the first triangle that has
    /// it and no other, so it's tested once: the bits don't mark which are exposed.
    /// </summary>
    EdgeAB = 0x4,
    /// <summary>The edge from C to A.</summary>
    EdgeCA = 0x8,
    /// <summary>The edge from B to C.</summary>
    EdgeBC = 0x10,
    /// <summary>Spheres collide with the corner at A.</summary>
    VertexA = 0x20,
    VertexB = 0x40,
    VertexC = 0x80,
    /// <summary>Recompute the normal each time. Never set.</summary>
    RecomputeNormal = 0x100,
    /// <summary>Line-of-sight tests ignore it, so the camera passes through: the camera, combat markers and light occlusion. Invisible walls.</summary>
    SeeThrough = 0x200,
    /// <summary>Report touches to the zone engine, which sets footstep sounds and runs the <see cref="CollisionRole.Trigger"/>'s object.</summary>
    Callback = 0x1000,
    /// <summary>Touch it with no extra margin. Never set.</summary>
    NoMargin = 0x2000,
}

/// <summary>
/// What a collision triangle is for. In the ROM it's the top four bits of <c>borg9_phys.GroundType</c>,
/// 0x1000 for a toggle, 0x2000 for a trigger and 0x4000 for an Expansion Pak triangle.
/// </summary>
public enum CollisionRole
{
    Normal,
    /// <summary>A trigger can make it passable.</summary>
    Toggle,
    /// <summary>Walking on it runs a map object: a camera, teleporter or script object.</summary>
    Trigger,
    /// <summary>Only there with the Expansion Pak, which the runtime always has. Without it, the game makes it passable.</summary>
    ExpansionPak,
}

/// <summary>A collision triangle, counter-clockwise seen from the front.</summary>
/// <param name="Surface">
/// The physics and footstep material, numbered as the original's surfaces: 0 Default, 1 blocks
/// the player and the camera, 2 blocks only the player, then Snow, Grass, Sand and so on.
/// </param>
/// <param name="Target">
/// For a <see cref="CollisionRole.Trigger"/>, the number in its map of the object it runs (read for a chunk,
/// <see cref="CollisionMesh.For(PluginSet, ChunkRecord)"/>, its position, which a name in the file's <see cref="CollisionMesh.TargetsExtra"/> gives); for a
/// <see cref="CollisionRole.Toggle"/>, the id its triggers name. Otherwise 0.
/// </param>
public readonly record struct CollisionTriangle(Vector3 A, Vector3 B, Vector3 C, int Surface, CollisionRole Role, CollisionFlags Flags, int Target = 0);

/// <summary>
/// Reads a map's collision asset: a glTF mesh whose triangles don't share vertices, each vertex
/// carrying its triangle's surface, role, flags and target as floats (<see cref="SurfaceAttribute"/> and the others).
/// </summary>
public static class CollisionMesh
{
    /// <summary>The vertex attributes the exporter (<c>CollisionGltf</c>) writes, per vertex of a triangle and the same on its three: <see cref="CollisionTriangle.Surface"/>.</summary>
    public const string SurfaceAttribute = "_SURFACE";
    /// <summary><see cref="CollisionTriangle.Role"/>, as a <see cref="CollisionRole"/>'s number.</summary>
    public const string RoleAttribute = "_ROLE";
    /// <summary><see cref="CollisionTriangle.Flags"/>.</summary>
    public const string FlagsAttribute = "_FLAGS";
    /// <summary><see cref="CollisionTriangle.Target"/>; a file without it has none.</summary>
    public const string TargetAttribute = "_TARGET";

    /// <summary>
    /// The file's root extras: the objects some trigger triangles' <see cref="TargetAttribute"/> numbers stand for, by name, such as
    /// <c>{ "targets": { "1000": "mymod:shrine" } }</c>: how a plugin's collision names an object a plugin named in a chunk
    /// (docs/formats/maps.md#a-mods-objects-in-a-base-chunk). A number it doesn't list is the chunk's object of that number. The base's have none.
    /// </summary>
    public const string TargetsExtra = "targets";

    /// <summary>
    /// A chunk's collision (<see cref="ChunkRecord.Collision"/>), or none, with each trigger triangle's target the position of the object it
    /// names in that chunk as it's read: a number in the file's <see cref="TargetsExtra"/> by its name, -1 for a name the chunk lacks.
    /// </summary>
    public static IReadOnlyList<CollisionTriangle> For(PluginSet plugins, ChunkRecord chunk)
    {
        if (chunk.Collision is not { } asset || plugins.FindAsset(asset, "glb") is not { } path)
            return [];
        var triangles = Read(File.ReadAllBytes(path), out var names);
        if (names is null)
            return triangles;
        var resolved = new CollisionTriangle[triangles.Count];
        for (var i = 0; i < resolved.Length; i++)
        {
            var t = triangles[i];
            resolved[i] = t.Role == CollisionRole.Trigger && names.TryGetValue(t.Target, out var name)
                ? t with { Target = chunk.PositionOf(ChunkRecord.ObjectId(chunk.Id, name)) ?? -1 }
                : t;
        }
        return resolved;
    }

    /// <summary>A map's collision, from the plugin that provides its asset, or none if no plugin has one.</summary>
    public static IReadOnlyList<CollisionTriangle> For(PluginSet plugins, RecordId map) =>
        plugins.FindAsset(map, "glb") is { } path ? Read(File.ReadAllBytes(path)) : [];

    public static IReadOnlyList<CollisionTriangle> Read(byte[] glb) => Read(glb, out _);

    /// <summary>The triangles, and the names the file's <see cref="TargetsExtra"/> gives some targets, or null for none.</summary>
    public static IReadOnlyList<CollisionTriangle> Read(byte[] glb, out IReadOnlyDictionary<int, string>? names)
    {
        using var file = GlbReader.Parse(glb);
        var root = file.Root;
        names = null;
        if (root.TryGetProperty("extras", out var extras) && extras.ValueKind == System.Text.Json.JsonValueKind.Object
            && extras.TryGetProperty(TargetsExtra, out var table) && table.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            var named = new Dictionary<int, string>();
            foreach (var entry in table.EnumerateObject())
            {
                if (int.TryParse(entry.Name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
                    && entry.Value.ValueKind == System.Text.Json.JsonValueKind.String && PositionalLists.IsName(entry.Value.GetString()!, out _))
                    named[number] = entry.Value.GetString()!;
            }
            names = named.Count > 0 ? named : null;
        }

        var triangles = new List<CollisionTriangle>();
        if (!root.TryGetProperty("meshes", out var meshes))
            return triangles;
        foreach (var mesh in meshes.EnumerateArray())
        {
            foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
            {
                var attributes = primitive.GetProperty("attributes");
                var positions = file.Floats(attributes.GetProperty("POSITION").GetInt32());
                var surfaces = file.Floats(attributes.GetProperty(SurfaceAttribute).GetInt32());
                var roles = file.Floats(attributes.GetProperty(RoleAttribute).GetInt32());
                var flags = file.Floats(attributes.GetProperty(FlagsAttribute).GetInt32());
                var targets = attributes.TryGetProperty(TargetAttribute, out var target) ? file.Floats(target.GetInt32()) : null;
                for (var v = 0; v + 2 < surfaces.Length; v += 3)
                {
                    triangles.Add(new CollisionTriangle(
                        Position(positions, v), Position(positions, v + 1), Position(positions, v + 2),
                        (int)surfaces[v], (CollisionRole)(int)roles[v], (CollisionFlags)(int)flags[v], targets is null ? 0 : (int)targets[v]));
                }
            }
        }
        return triangles;
    }

    private static Vector3 Position(float[] p, int v) => new(p[3 * v], p[3 * v + 1], p[3 * v + 2]);
}
