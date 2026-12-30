using System.Text.Json.Nodes;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Picking what's on the map, by the thing itself or its marker, and showing what's picked.
public partial class MapSetView
{
    private static readonly Color Loose = new(0.3f, 0.95f, 0.4f), Locked = new(1, 0.72f, 0.2f), Wrong = new(1, 0.36f, 0.3f), Range = new(0.5f, 0.9f, 0.4f, 0.8f), Leash = new(1, 0.3f, 0.3f, 0.7f);

    // What's picked, the last of them last, which is the one the panel is about and the tab's record.
    private readonly List<RecordId> _picks = [];
    // What the base game's or another mod's that's picked may be moved, as the author said so.
    private readonly HashSet<RecordId> _taken = [];
    // Each mesh's triangles, as they're first asked for.
    private readonly Dictionary<Rid, Vector3[]> _faces = [];

    private Marked? _selected => _picks.Count > 0 ? _objects.GetValueOrDefault(_picks[^1]) : null;

    // ---- What's under the mouse ------------------------------------------------------------------------------------------

    /// <summary>The thing at a point on the view: by its marker, else whoever or whatever is seen there. A container's look is the container.</summary>
    private Marked? At(Vector2 point)
    {
        if ((MarkerAt(point) ?? BodyAt(point)) is not { } marked)
            return null;
        // A home node is at the feet of whoever it's the home of, and goes with them. By itself it's picked from their Home.
        if (marked.Object is WanderNodeObject && marked.Chunk.Objects.OfType<PartyObject>().FirstOrDefault(p => p.Home == marked.Id && System.Numerics.Vector3.Distance(p.Position, marked.Object.Position) < 1) is { } party)
            return MapEdits.With(_catalog!.Plugins, marked.Chunk.ObjectId(party)).Contains(marked.Id) ? _objects.GetValueOrDefault(marked.Chunk.ObjectId(party)) ?? marked : marked;
        return _objects.GetValueOrDefault(MapEdits.ThingOf(_catalog!.Plugins, marked.Id)) ?? marked;
    }

    /// <summary>The object whose marker is nearest a point on the view, within a marker's reach.</summary>
    private Marked? MarkerAt(Vector2 point)
    {
        if (!_markers.ButtonPressed)
            return null;
        Marked? best = null;
        var bestScore = float.MaxValue;
        foreach (var marked in _shown)
        {
            var at = MarkerOf(marked);
            if (_camera.IsPositionBehind(at))
                continue;
            var pixels = _camera.UnprojectPosition(at).DistanceTo(point);
            if (pixels > MarkerPixels * 0.8f)
                continue;
            // Nearer the cursor first, then nearer the camera.
            var score = MathF.Round(pixels) * 1e6f + _camera.GlobalPosition.DistanceTo(at);
            if (score < bestScore)
                (best, bestScore) = (marked, score);
        }
        return best;
    }

    /// <summary>The person or the scene object that's seen at a point: the nearest whose triangles the line from the eye meets, and that no ground or wall is in front of.</summary>
    private Marked? BodyAt(Vector2 point)
    {
        var (from, way) = (_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point));
        // What's drawn over the ground a little, as grass is, is in front of it.
        var nearest = _terrain.ButtonPressed && Cast(point, isSeen: true) is { } ground ? ground.Distance + 0.5f : float.MaxValue;
        RecordId? best = null;
        foreach (var (id, person) in _standing)
        {
            if (person.Node is { Visible: true })
                Try(id, person.Meshes);
        }
        if (_scenery.ButtonPressed)
        {
            foreach (var (id, placed) in _placed)
            {
                // From further off than this a thing is a few pixels, and it's by its marker that it's picked.
                const float Furthest = 400;
                var at = (placed.Origin + placed.Object.Position).ToGodot();
                if (at.DistanceSquaredTo(from) > Furthest * Furthest || !_live.ContainsKey(id) && !CollisionLayer.Meets(BoxAt(id, placed), from, way))
                    continue;
                if (placed.Node.Visible && placed.Levels.FirstOrDefault(l => l is { Alpha: > 0 }) is { } level)
                    Try(id, level.Meshes);
            }
        }
        return best is { } found ? _objects.GetValueOrDefault(found) : null;

        void Try(RecordId id, GeometryInstance3D[] meshes)
        {
            foreach (var mesh in meshes)
            {
                if (mesh is not MeshInstance3D { Mesh: { } shape } instance)
                    continue;
                // In the mesh's own space, where its box and triangles are.
                var inverse = instance.GlobalTransform.AffineInverse();
                var (start, along) = (inverse * from, inverse.Basis * way);
                if (!CollisionLayer.Meets(instance.GetAabb().Grow(0.02f), start, along))
                    continue;
                if (!_faces.TryGetValue(shape.GetRid(), out var faces))
                    _faces[shape.GetRid()] = faces = shape.GetFaces();
                for (var i = 0; i + 2 < faces.Length; i += 3)
                {
                    if (CollisionLayer.RayTriangle(start, along, faces[i], faces[i + 1], faces[i + 2]) is { } far && far < nearest)
                        (nearest, best) = (far, id);
                }
            }
        }
    }

    private bool _keepsView;

    // The boxes about scene objects where they stand, as they're first asked for: there are thousands, and asking Godot each time is slow.
    private readonly Dictionary<PlacedObject, Aabb> _boxes = [];

    private Aabb BoxAt(RecordId id, PlacedObject placed)
    {
        if (!_boxes.TryGetValue(placed, out var box))
            _boxes[placed] = box = (BoxOf(placed.Levels.FirstOrDefault(l => l is { Alpha: > 0 })?.Meshes ?? []) ?? new Aabb(PlaceOf(_objects[id]), Vector3.Zero)).Grow(0.05f);
        return box;
    }

    // ---- What's picked ---------------------------------------------------------------------------------------------------

    /// <summary>Picks a thing, alone or with those that are, or lets go of one that is.</summary>
    private void Pick(RecordId? id, bool adds = false)
    {
        FinishNudging();
        if (id is not { } picked)
        {
            if (_picks.Count == 0)
                return;
            _picks.Clear();
        }
        else if (!adds)
        {
            _picks.Clear();
            _picks.Add(picked);
        }
        else if (_picks.Remove(picked))
        {
            if (_picks.Count == 0)
                id = null;
            else
                id = _picks[^1];
        }
        else
        {
            _picks.Add(picked);
        }
        _taken.RemoveWhere(t => !_picks.Contains(t));
        Select();
        // Letting go of it all goes back to the tab's own record, which is no reason to look anywhere else.
        _keepsView = id is null;
        Picked?.Invoke(id);
        _keepsView = false;
    }

    /// <summary>What's picked follows the tab: to its record, where that's an object, with what else was picked with it.</summary>
    private void Follow(RecordId? record, Framing framing)
    {
        _picks.RemoveAll(p => !_objects.ContainsKey(p));
        if (record is null)
            _picks.Clear();
        else if (_objects.ContainsKey(record.Value) && !_picks.Contains(record.Value))
        {
            _picks.Clear();
            _picks.Add(record.Value);
        }
        _taken.RemoveWhere(t => !_picks.Contains(t));
        KeepHold();
        Select(framing);
    }

    private enum Framing { None, OutOfView, Always }

    /// <summary>Shows what's picked: on the map, and the last of it in the panel beside it.</summary>
    private void Select(Framing framing = Framing.None)
    {
        var marked = _selected;
        _panel.Visible = marked is not null;
        Outline();
        if (marked is null || _catalog is not { } catalog)
            return;
        var o = marked.Object;
        _open.Visible = o is ContainerObject && _game is not null;
        _lookThrough.Visible = o is CameraObject { ReferencePoint: not null } camera && (camera.Flags & CameraFlags.Position) != 0;
        (_opened.Text, _opened.Visible) = ("", false);
        var there = Shown(o) ? "" : " It isn't there with these switches.";
        _title.Text = $"{(_picks.Count > 1 ? $"{_picks.Count} picked, and this the last: " : "")}{catalog.Describe(o)}\n{_set!.Label} {marked.Chunk.Name} · {ChunkRecord.KeyOf(marked.Id)}{there}";
        ShowPlace();
        if (Session is { } session)
            _fields.Show(session, marked.Id);

        var outOfView = _camera.IsPositionBehind(marked.Position) ||
            !new Rect2(Vector2.Zero, _container.Size).HasPoint(_camera.UnprojectPosition(marked.Position)) ||
            _camera.GlobalPosition.DistanceTo(marked.Position) > 300;
        if (framing == Framing.Always || (framing == Framing.OutOfView && outOfView))
            Frame(marked);
    }

    /// <summary>Puts the view over a thing, near enough to see it well and what's about it.</summary>
    private void Frame(Marked marked)
    {
        _orbit.Pitch = -0.6f;
        _orbit.Frame(_camera, PlaceOf(marked), marked.Object is PartyObject or ContainerObject ? 6 : Mathf.Clamp(marked.Object.Radius * 1.5f, 8, 60));
    }

    // ---- Drawing it ------------------------------------------------------------------------------------------------------

    /// <summary>What's drawn of what's picked that stays put: what it works with, how far it reaches, and for someone how far they wander and hunt.</summary>
    private void Outline()
    {
        foreach (var child in _selection.GetChildren())
            child.QueueFree();
        _overlayIsOld = true;
        _rings.Clear();
        if (_selected is not { } marked || _catalog is not { } catalog)
            return;
        var (o, at, lines) = (marked.Object, PlaceOf(marked), new Lines());
        if (o is PartyObject party)
        {
            Ring(marked, isTheirs: true);
            // A node that others go by too is changed by picking it, as it's changed for them all.
            var theirs = MapEdits.With(catalog.Plugins, marked.Id);
            foreach (var node in NodesFrom(marked, party))
                Ring(node, theirs.Contains(node.Id));
        }
        else
        {
            Ring(marked, isTheirs: true);
        }
        // What it names in its chunk, and for a door, where it leads.
        var linked = Links(MapObjects.Json(catalog.Plugins, marked.Id)).Where(id => id.Type == RecordTypes.MapObject && id != marked.Id).Distinct().Select(_objects.GetValueOrDefault).OfType<Marked>().ToList();
        foreach (var other in linked)
            lines.Line(at, PlaceOf(other), new Color(1, 1, 1, 0.75f));
        if (linked.Count > 0)
            _selection.AddChild(Points([.. linked.Select(PlaceOf)], Colors.White, 8, 0.97f));
        _selection.AddChild(lines.Make());

        // How far it reaches: across the ground a broken circle on it, up and down as that goes, and otherwise a ball.
        void Ring(Marked of, bool isTheirs)
        {
            if (MapEdits.ReachOf(of.Id, of.Object) is not { } reach)
                return;
            if (_stretch is { IsMoving: true } held && held.Ring.Reach.Of == of.Id)
                reach = held.Now;
            var ring = new ReachRing(reach, PlaceOf(of), reach.Kind switch { MapReachKind.Hunts => Leash, MapReachKind.Wanders => Range, _ => new Color(MapObjects.KindOf(of.Object).Colour, 0.6f) });
            if (isTheirs)
                _rings.Add(ring);
            if (reach.Far <= 0)
                return;
            if (GroundReached(of, ring) is { } ground && ReachedGroundView.Make(ground, ring.Colour) is { } coloured)
                _selection.AddChild(coloured);
            if (reach.Kind == MapReachKind.Near)
            {
                lines.Circle(ring.About, reach.Far, Vector3.Right, Vector3.Back, ring.Colour);
                lines.Circle(ring.About, reach.Far, Vector3.Right, Vector3.Up, ring.Colour);
                lines.Circle(ring.About, reach.Far, Vector3.Up, Vector3.Back, ring.Colour);
                return;
            }
            const int Parts = 72;
            var places = Enumerable.Range(0, Parts + 1).Select(i => On(ring, new Vector3(MathF.Sin(MathF.Tau * i / Parts), 0, MathF.Cos(MathF.Tau * i / Parts)))).ToArray();
            for (var i = 0; i < Parts; i += 2)
                lines.Line(places[i], places[i + 1], ring.Colour);
        }
    }

    /// <summary>The ground where the player uses something or sets it off, or that an encounter hunts over, or null for what isn't by where someone stands.</summary>
    private ReachedGround? GroundReached(Marked of, ReachRing ring)
    {
        var about = ring.About.ToNumerics();
        if (ring.Reach.Kind == MapReachKind.Hunts)
            return ReachedGround.Across(Ground, about, ring.Reach.Far);
        if (ring.Reach.Kind != MapReachKind.Near)
            return null;
        // As it'll be once it's let go: moved across the ground or reaching further, it's no longer looked for by the cells it had.
        var isMoved = _live.ContainsKey(of.Id) && (ring.About - of.Position) is var by && new Vector2(by.X, by.Z).Length() > 0.005f;
        var isFurther = MapEdits.ReachOf(of.Id, of.Object) is { } was && ring.Reach.Value > was.Value;
        var chunk = isMoved && Ground.ChunkAt(about) is { } over ? over : of.Chunk;
        return ReachedGround.Near(Ground, chunk, of.Object, about, ring.Reach.Value, byCells: !isMoved && !isFurther);
    }

    /// <summary>The nodes someone goes between, their home first.</summary>
    private List<Marked> NodesFrom(Marked marked, PartyObject party)
    {
        var (nodes, next) = (new List<Marked>(), new Queue<RecordId>(party.Home is { } home ? [home] : []));
        while (next.TryDequeue(out var id))
        {
            if (nodes.Any(n => n.Id == id) || _objects.GetValueOrDefault(id) is not { Object: WanderNodeObject node } at)
                continue;
            nodes.Add(at);
            foreach (var n in node.Next)
                next.Enqueue(n);
        }
        return nodes;
    }

    /// <summary>Lines to draw over everything, as one mesh.</summary>
    private sealed class Lines
    {
        private readonly List<(Vector3 A, Vector3 B, Color Colour)> _lines = [];

        public void Line(Vector3 a, Vector3 b, Color colour) => _lines.Add((a, b, colour));

        public void Circle(Vector3 middle, float radius, Vector3 across, Vector3 along, Color colour, int parts = 48)
        {
            for (var i = 0; i < parts; i++)
                Line(At(i), At(i + 1), colour);

            Vector3 At(int i) => middle + (across * Mathf.Cos(Mathf.Tau * i / parts) + along * Mathf.Sin(Mathf.Tau * i / parts)) * radius;
        }

        /// <summary>The corners of a box, which show what's in it better than all its edges do.</summary>
        public void Box(Transform3D of, Aabb box, Color colour)
        {
            const float Share = 0.25f;
            for (var corner = 0; corner < 8; corner++)
            {
                var sides = new Vector3(corner & 1, corner >> 1 & 1, corner >> 2 & 1);
                var at = box.Position + box.Size * sides;
                foreach (var axis in new[] { Vector3.Right, Vector3.Up, Vector3.Back })
                    Line(of * at, of * (at + box.Size * axis * (Vector3.One - 2 * sides) * Share), colour);
            }
        }

        public MeshInstance3D Make()
        {
            var mesh = new ImmediateMesh();
            mesh.SurfaceBegin(Mesh.PrimitiveType.Lines, LineMaterial);
            // An empty surface can't be drawn.
            foreach (var (a, b, colour) in _lines.Count > 0 ? _lines : [(Vector3.Zero, Vector3.Zero, Colors.White)])
            {
                mesh.SurfaceSetColor(colour);
                mesh.SurfaceAddVertex(a);
                mesh.SurfaceSetColor(colour);
                mesh.SurfaceAddVertex(b);
            }
            mesh.SurfaceEnd();
            return new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        }
    }
}
