using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

// Changing how far what's picked reaches, by a dot on its ring: how near the player has to be, how far an encounter hunts, how far someone wanders from a node.
public partial class MapSetView
{
    /// <summary>How far something reaches, as it's drawn.</summary>
    /// <param name="About">What it's about, in the map set.</param>
    private sealed record ReachRing(MapReach Reach, Vector3 About, Color Colour);

    /// <summary>A ring whose dot is held.</summary>
    /// <param name="ring">As it was when it was taken hold of.</param>
    /// <param name="level">How high its dot was, which the mouse goes on pointing at the level of, whatever the ground does.</param>
    /// <param name="from">How far across from its middle the mouse was then.</param>
    private sealed class Stretch(ReachRing ring, Vector2 pressed, float level, float from)
    {
        public ReachRing Ring => ring;
        public Vector2 Pressed => pressed;
        public float Level => level;
        public float From => from;
        public bool IsMoving { get; set; }
        public MapReach Now { get; set; } = ring.Reach;
        /// <summary>The way from its middle to the mouse, which its dot keeps to.</summary>
        public Vector3? Way { get; set; }
    }

    // The rings that can be changed, and where the dots of those that have one are, as last drawn.
    private readonly List<ReachRing> _rings = [];
    private readonly List<(ReachRing Ring, Vector3 At)> _dots = [];
    private Stretch? _stretch;

    /// <summary>Where a ring is, a way from its middle: on the ground, where it's about how far someone goes.</summary>
    private Vector3 On(ReachRing ring, Vector3 way)
    {
        var at = ring.About + way * ring.Reach.Far;
        if (ring.Reach.Kind == MapReachKind.Near)
            return at;
        var middle = ring.About.ToNumerics();
        middle.Y = Ground.FloorUnder(middle) ?? middle.Y;
        return at with { Y = Ground.Follow(middle, at.X, at.Z).Height + 0.06f };
    }

    /// <summary>The dot at a point on the view, with its ring.</summary>
    private (ReachRing Ring, Vector3 At)? DotAt(Vector2 point) => _dots.Where(d => !_camera.IsPositionBehind(d.At) && _camera.UnprojectPosition(d.At).DistanceTo(point) < Grasp)
        .OrderBy(d => _camera.UnprojectPosition(d.At).DistanceTo(point)).Select(d => ((ReachRing, Vector3)?)d).FirstOrDefault();

    /// <summary>The way across from a ring's middle to where the mouse points on a level, or null where it points at none of that.</summary>
    private Vector3? Across(ReachRing ring, float level, Vector2 point) =>
        new Plane(Vector3.Up, level).IntersectsRay(_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point)) is { } at ? (at - ring.About) with { Y = 0 } : null;

    private void Drag(Stretch stretch, Vector2 point)
    {
        if (!stretch.IsMoving && point.DistanceTo(stretch.Pressed) < Slack)
            return;
        stretch.IsMoving = true;
        // Near the horizon a hair of the mouse is a mile.
        if (Across(stretch.Ring, stretch.Level, point) is not { } across || across.Length() is var far && far > 4 * _set!.CellSize)
            return;
        stretch.Now = stretch.Ring.Reach.To(stretch.Ring.Reach.Far + far - stretch.From, isWhole: Input.IsKeyPressed(Key.Ctrl));
        if (far > 0.01f)
            stretch.Way = across.Normalized();
        Outline();
        SetStatus(hover: $"{MapEdits.Words(_catalog!, stretch.Now)}{(stretch.Now is { Kind: MapReachKind.Wanders, Value: 0 } ? ", the least there is with its wander radius" : "")} · Escape puts it back");
    }

    /// <summary>Writes how far it reaches now, as one step.</summary>
    private void Commit(Stretch stretch)
    {
        if (Session is { } session && Math.Abs(stretch.Now.Value - stretch.Ring.Reach.Value) > 0.001f)
            Try(() => Said?.Invoke($"{MapEdits.SetReach(session, stretch.Now).What}: done. {MapEdits.Words(session.Catalog, stretch.Now)}."));
        Outline();
        ShowPlace();
        SetStatus(hover: "");
    }

    /// <summary>Draws the dots that the rings are taken hold of by, each to the side of its ring that's clear of the other handles and in sight.</summary>
    private void DrawDots(Lines lines)
    {
        _dots.Clear();
        if (_selected is null || _chooses || WhyStill() is not null)
            return;
        var right = (_camera.GlobalBasis.X with { Y = 0 }).Normalized();
        var sides = new[] { 0f, 180, 90, 270, 45, 135, 225, 315 }.Select(d => right.Rotated(Vector3.Up, Mathf.DegToRad(d))).ToList();
        var view = new Rect2(Vector2.Zero, _container.Size).Grow(-Grasp);
        foreach (var ring in _rings)
        {
            var isHeld = _stretch is { } s && s.Ring.Reach.Of == ring.Reach.Of;
            var at = isHeld && _stretch!.Way is { } way ? On(ring, way) : sides.Select(w => (Vector3?)On(ring, w)).FirstOrDefault(p => IsClear(ring, p!.Value));
            if (at is not { } dot)
                continue;
            _dots.Add((ring, dot));
            _overlay.AddChild(Points([dot], Colors.White, 14, 0.96f, over: 3));
            _overlay.AddChild(Points([dot], ring.Colour with { A = 1 }, 10, 0.95f, over: 4));
            if (isHeld)
                lines.Line(On(ring with { Reach = ring.Reach with { Value = 0, Past = 0 } }, Vector3.Zero), dot, ring.Colour);
        }

        // Not so near its middle, seen from far off, that it's over what's picked.
        bool IsClear(ReachRing ring, Vector3 at)
        {
            if (_camera.IsPositionBehind(at) || _camera.UnprojectPosition(at) is var seen && !view.HasPoint(seen))
                return false;
            return new[] { ring.About, _tip }.Concat(_knob is { } knob ? [knob] : []).Concat(_dots.Select(d => d.At))
                .All(o => _camera.IsPositionBehind(o) || _camera.UnprojectPosition(o).DistanceTo(seen) > 2 * Grasp);
        }
    }
}
