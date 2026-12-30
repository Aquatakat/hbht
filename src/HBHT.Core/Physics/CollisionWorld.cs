using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Physics;

/// <summary>
/// The collision of the loaded chunks, in world coordinates, with a grid to find the triangles near
/// a point. The original keeps one grid per chunk (<c>CollideSection</c>) and only collides with the
/// chunk the player is in; this one spans every loaded chunk, so nothing changes at a border.
/// </summary>
public sealed class CollisionWorld
{
    private readonly TriangleGrid<Triangle> _grid = new();

    /// <summary>
    /// A collision triangle with its unit normal, which faces out of its front, and the key of the
    /// part it's in, which names the map a trigger triangle's <see cref="Target"/> is an object of. One that's
    /// <c>Placed</c> is a scene object's (<see cref="Place"/>) and not the chunk's own.
    /// </summary>
    internal readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, int Surface, CollisionFlags Flags,
        CollisionRole Role, int Target, ChunkKey Part, bool Placed = false) : IGridTriangle
    {
        public Vector3 this[int i] => i switch { 0 => A, 1 => B, _ => C };
        public bool Has(CollisionFlags flag) => (Flags & flag) != 0;
    }

    public int Count => _grid.Count;

    /// <summary>
    /// Adds a chunk's triangles, moved by <paramref name="offset"/>, under a key to remove them by.
    /// Triangles with no area are left out: they can't be hit, and their normals are meaningless.
    /// </summary>
    public void Add(ChunkKey key, IEnumerable<CollisionTriangle> triangles, Vector3 offset)
    {
        var list = new List<Triangle>();
        AddTo(list, key, triangles, offset, isPlaced: false);
        _own.Remove(key);
        _grid.Add(key, list);
    }

    /// <summary>How many triangles of a part are the chunk's own, for each with scene objects' after them.</summary>
    private readonly Dictionary<ChunkKey, int> _own = [];

    /// <summary>Whether any part has scene objects' triangles, which none has without a mod.</summary>
    internal bool HasPlaced => _own.Count > 0;

    /// <summary>
    /// Has a chunk's scene objects that block the way (<see cref="Plugins.Records.SceneObject.Blocks"/>) in its part after its own triangles,
    /// in place of any put there before. The chunk's own stay as they are now, with what <see cref="ChangeToggles"/> did to them.
    /// </summary>
    public void Place(ChunkKey key, IEnumerable<CollisionTriangle> triangles, Vector3 offset)
    {
        var now = _grid.Triangles(key) ?? [];
        var own = _own.GetValueOrDefault(key, now.Length);
        var list = new List<Triangle>(now[..own]);
        AddTo(list, key, triangles, offset, isPlaced: true);
        if (list.Count == own && own == now.Length)
            return;
        if (list.Count == own)
            _own.Remove(key);
        else
            _own[key] = own;
        _grid.Add(key, list);
    }

    private static void AddTo(List<Triangle> list, ChunkKey key, IEnumerable<CollisionTriangle> triangles, Vector3 offset, bool isPlaced)
    {
        foreach (var t in triangles)
        {
            // The original's normals are (B − A) × (C − A), normalised; the importer doesn't keep them.
            var normal = Vector3.Cross(t.B - t.A, t.C - t.A);
            if (normal.Length() < 1e-6f)
                continue;
            list.Add(new Triangle(t.A + offset, t.B + offset, t.C + offset, Vector3.Normalize(normal), t.Surface, t.Flags, t.Role, t.Target, key, isPlaced));
        }
    }

    public bool Remove(ChunkKey key)
    {
        _own.Remove(key);
        return _grid.Remove(key);
    }

    /// <summary>Every triangle's corners, part by part.</summary>
    public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Corners() => _grid.All().Select(t => (t.A, t.B, t.C));

    /// <summary>Removes every part, as changing map set does.</summary>
    public void Clear()
    {
        _own.Clear();
        _grid.Clear();
    }

    /// <summary>How near a corner of another part's triangle has to be to a toggle's for it to be the toggle's copy.</summary>
    public const float CopyTolerance = 0.01f;

    /// <summary>
    /// Changes the flags of a part's toggles with id <paramref name="toggle"/>: ANDs them with
    /// <paramref name="keep"/>, then ORs in <paramref name="add"/>, as a <c>ChangeCollision</c> trigger
    /// does (<c>MapObjectUse.Trigger</c>, <c>0x80010bc4</c>). They stay so until the part is added again. Returns how many
    /// of the part's toggles changed.
    /// </summary>
    /// <remarks>
    /// The other loaded parts' copies of each toggle change with it: their triangles with the same corners
    /// (<see cref="CopyTolerance"/>), where chunks overlap. The original collides only with the chunk the player is in, whose
    /// toggles the trigger changes, so a neighbour's copy never stops him; the port collides with every loaded chunk, and
    /// O24's plain copy of the Jundar gate in P24 kept it shut. A copy is changed on every call, changed toggle or not, so one
    /// whose chunk loaded after the toggle did follows it the next time the trigger goes off.
    /// </remarks>
    public int ChangeToggles(ChunkKey key, int toggle, int keep, int add)
    {
        if (_grid.Triangles(key) is not { } triangles)
            return 0;
        var changed = 0;
        var copies = _copies ??= [];
        for (var i = 0; i < triangles.Length; i++)
        {
            var t = triangles[i];
            if (t.Role != CollisionRole.Toggle || t.Target != toggle)
                continue;
            _grid.Copies(key, t, CopyTolerance, copies);
            foreach (var (others, j) in copies)
                others[j] = others[j] with { Flags = (CollisionFlags)(((int)others[j].Flags & keep) | add) };
            var flags = (CollisionFlags)(((int)t.Flags & keep) | add);
            if (flags == t.Flags)
                continue;
            triangles[i] = t with { Flags = flags };
            changed++;
        }
        return changed;
    }

    private List<(Triangle[] Triangles, int Index)>? _copies;

    /// <summary>
    /// The triangles that may touch the box from <paramref name="min"/> to <paramref name="max"/> in
    /// X and Z, each once, in a fixed order: of every part, or of the one added under <paramref name="only"/>.
    /// </summary>
    internal void Near(float minX, float minZ, float maxX, float maxZ, List<Triangle> into, ChunkKey? only = null) =>
        _grid.Near(minX, minZ, maxX, maxZ, into, only);

    /// <summary>
    /// The triangles that may lie within <paramref name="widen"/> of a segment in X and Z, in no order that's behaviour
    /// (<see cref="TriangleGrid{T}.Along"/>).
    /// </summary>
    internal void Along(Vector2 from, Vector2 to, float widen, List<Triangle> into) => _grid.Along(from, to, widen, into);
}
