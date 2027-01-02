using HBHT.Core.Physics;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A cut-scene's stage from outside at a frame of its film (docs/systems/editor.md#a-cut-scene-on-its-stage): who's there, the script's marks with what they're for, the camera with what it sees, and
/// where they all go in the line. It's flown round as the map page is.
/// </summary>
public partial class StageOutside : SubViewportContainer
{
    private static readonly Color SpotColour = new(0.6f, 0.9f, 0.65f), SidesColour = new(1, 0.55f, 0.75f), CameraColour = new(1, 0.82f, 0.35f), WalkColour = new(0.55f, 0.85f, 1), BesideColour = new(0.8f, 0.68f, 1), MarkColour = new(0.75f, 0.78f, 0.82f), Shadow = new(0, 0, 0, 0.75f);

    private readonly SubViewport _viewport = new() { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
    // As the script's camera has it, so that what's seen here is what a shot from here would be.
    private readonly Camera3D _camera = new() { Fov = StageScreen.Fov };
    private readonly Orbit _orbit = new() { Yaw = 0.6f, Pitch = -0.6f, Near = 0.05f, Far = 2000 };
    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _where = new() { MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(8, 5) };
    private readonly Label _at = new() { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private StageWorld? _world;
    private StageScene? _scene;
    private StageFilm? _film;
    private StageDiagram? _diagram;
    private PluginCatalog? _catalog;
    private int _frame;
    private bool _isPlaced;

    public StageOutside()
    {
        Stretch = true;
        ClipContents = true;
        FocusMode = FocusModeEnum.All;
        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.125f, 0.133f, 0.165f) },
        });
        // Or what's drawn over it goes by where the camera was, as it's seen on its way there.
        _viewport.PhysicsInterpolationMode = _camera.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _viewport.AddChild(_camera);
        AddChild(_viewport);
        _over.SetAnchorsPreset(LayoutPreset.FullRect);
        _over.Draw += DrawOver;
        // Beside the viewport's picture, not in it, so that it's drawn at the screen's own sharpness.
        AddChild(_over);
        foreach (var label in new[] { _where, _at })
        {
            label.AddThemeConstantOverride("outline_size", 6);
            label.AddThemeColorOverride("font_outline_color", Shadow);
            AddChild(label);
        }
        _orbit.PointUnder = Under;
    }

    /// <summary>Whether it's a small picture in the corner of the other, which is only looked at, and a click brings it forward.</summary>
    public bool IsSmall
    {
        get;
        set
        {
            field = value;
            _where.Visible = !value;
            _at.Visible = false;
            MouseDefaultCursorShape = value ? CursorShape.PointingHand : CursorShape.Arrow;
            _over.QueueRedraw();
        }
    }

    /// <summary>It was clicked while it was small.</summary>
    public event Action? Wanted;

    /// <summary>A key that it has no use for.</summary>
    public event Action<InputEventKey>? KeyPressed;

    /// <summary>The camera it's seen by.</summary>
    public Camera3D Camera => _camera;

    /// <summary>The spot that was picked for the scene, in the map set, or null for none: where to look with nobody there.</summary>
    public Vector3? Spot { get; set; }

    /// <summary>What's drawn over the stage, for what's under the mouse.</summary>
    public StageDiagram? Diagram => _diagram;

    /// <summary>Stands on another stage. The old one is freed.</summary>
    public void Stand(StageScene scene, StageWorld world)
    {
        _world?.QueueFree();
        var isOther = _scene?.Start.Stage != scene.Start.Stage;
        (_scene, _world, _meshes, _drawn) = (scene, world, null, null);
        _faces.Clear();
        _standings.Clear();
        _viewport.AddChild(world);
        if (isOther)
            (_isPlaced, _film) = (false, null);
        _ = BackgroundTask.Report(SeeAsync(scene));
    }

    // What the stage draws, for which marks are behind it, once that's been read. Till then all are drawn as if in the open.
    private VisibleWorld? _drawn;

    private async Task SeeAsync(StageScene scene)
    {
        var drawn = await Task.Run(() => scene.Drawn);
        if (!IsInstanceValid(this) || _scene != scene)
            return;
        _drawn = drawn;
        _over.QueueRedraw();
    }

    /// <summary>Whether someone brought in at a place would have ground under them.</summary>
    public bool HasGround(System.Numerics.Vector3 at) => _scene?.HasGround(at) != false;

    /// <summary>Whether the stage's ground or walls are in front of a place, as it's seen from here.</summary>
    private bool IsBehind(Vector3 at) => _drawn?.Hides(_camera.GlobalPosition.ToNumerics(), at.ToNumerics()) == true;

    /// <summary>What's drawn for something that's behind the ground or a wall: the same, darker.</summary>
    /// <param name="by">How much of its light it keeps: words keep more, to be read.</param>
    private static Color Behind(Color colour, float by = 0.35f) => new(colour.R * by, colour.G * by, colour.B * by, Math.Max(colour.A, 0.85f));

    // How each mark stands to the ground, by where it was as that was looked at.
    private readonly Dictionary<RecordId, (Vector3 At, float? Floor, bool HasGround)> _standings = [];

    private (float? Floor, bool HasGround) StandingOf(RecordId point, Vector3 at)
    {
        if (!_standings.TryGetValue(point, out var known) || known.At != at)
            _standings[point] = known = (at, _scene!.FloorBy(at.ToNumerics()), _scene.HasGround(at.ToNumerics()));
        return (known.Floor, known.HasGround);
    }

    /// <summary>Shows a frame.</summary>
    /// <param name="follows">Whether the view goes along when what matters in the line is out of its sight. It isn't moved otherwise, as it's the author's.</param>
    public void Show(PluginCatalog catalog, StageFilm film, int frame, StageDiagram? diagram, bool follows)
    {
        (_catalog, _film, _frame, _diagram) = (catalog, film, frame, diagram);
        // It's been played with what was moved where it was put.
        if (_left is { } left && left.Film != film)
            PutBack();
        _where.Text = ChunkPlace.Of(catalog.Plugins, film.Stage.Chunk.Id)?.ToString() ?? "";
        _world?.Show(film, frame);
        if (follows)
            Follow();
        _over.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree())
            return;
        _world?.Draw(_camera, Size.X / Math.Max(1, Size.Y), delta);
        Fly(delta);
        StepMoving(delta);
    }

    // ---- Looking about ---------------------------------------------------------------------------------------------------------

    /// <summary>What the line is about: everyone there, the camera and what it's aimed at.</summary>
    private List<Vector3> Points()
    {
        if (_film is not { } film || _frame >= film.Frames.Count)
            return [];
        var frame = film.Frames[_frame];
        var points = frame.Bodies.Select(b => b.Position.ToGodot()).ToList();
        if (frame.HasCamera)
        {
            points.Add(frame.Eye.ToGodot());
            // What it's aimed at may be far off, as a sky is.
            if (System.Numerics.Vector3.Distance(frame.Eye, frame.Aim) < 30)
                points.Add(frame.Aim.ToGodot());
        }
        points.AddRange(_diagram?.Marks.Where(m => m.Here.Count > 0).Select(m => m.Position.ToGodot()) ?? []);
        points.AddRange(_diagram?.Ways.SelectMany(w => new[] { w.Points[0], w.Points[^1] }).Select(p => p.ToGodot()) ?? []);
        // Whoever stands a long way off, as those who wait their turn do, isn't what it's about.
        if (frame.HasCamera)
            points.RemoveAll(p => p.DistanceTo(frame.Eye.ToGodot()) > 40);
        return points;
    }

    /// <summary>Goes along if anything of the line's is out of sight, or all of it is far off, without turning.</summary>
    private void Follow()
    {
        var points = Points();
        if (points.Count == 0)
        {
            if (!_isPlaced)
                LookAtSpot();
            return;
        }
        var size = Size;
        var isSeen = _isPlaced && points.TrueForAll(p => IsHere(p) || !_camera.IsPositionBehind(p) && new Rect2(size * 0.04f, size * 0.92f).HasPoint(_camera.UnprojectPosition(p)));
        if (isSeen)
        {
            var on = points.Where(p => !IsHere(p)).Select(_camera.UnprojectPosition).ToList();
            if (on.Count < 2 || Math.Max(on.Max(p => p.X) - on.Min(p => p.X), on.Max(p => p.Y) - on.Min(p => p.Y)) > size.Y * 0.3f)
                return;
        }
        if (!_isPlaced && _film!.Frames[_frame] is { HasCamera: true } frame)
        {
            // From behind the camera and over it, so that left is left in both.
            var look = (frame.Aim - frame.Eye).ToGodot();
            (_orbit.Yaw, _orbit.Pitch) = (Mathf.Atan2(-look.X, -look.Z) + 0.35f, -0.65f);
        }
        _isPlaced = true;
        Frame();

        // The scene's camera, where the view is through it.
        bool IsHere(Vector3 at) => at.DistanceTo(_camera.Position) < 0.8f;
    }

    /// <summary>Lets go of where it's looked at from, so that the next frame shown is looked at afresh.</summary>
    public void Forget() => _isPlaced = false;

    /// <summary>Looks down at where the scene's to be, with nobody there yet, from a side that nothing's in front of.</summary>
    public void LookAtSpot()
    {
        if (_scene is not { } scene)
            return;
        const float Far = 11;
        var at = (Spot ?? scene.Middle().ToGodot()) + new Vector3(0, 1, 0);
        _orbit.Pitch = -0.5f;
        var yaw = _orbit.Yaw;
        foreach (var turn in Turns)
        {
            _orbit.Yaw = yaw + turn.Yaw;
            (_orbit.Target, _orbit.Distance) = (at, Far);
            _orbit.Apply(_camera);
            // By the collision, as the view may be asked for before what's drawn is known.
            if (Seen(at, _camera.Position))
                break;
        }
        _isPlaced = true;
        _over.QueueRedraw();

        bool Seen(Vector3 from, Vector3 to) => !SpherePhysics.SweepNearest(scene.Zone.World, from.ToNumerics(), to.ToNumerics(), 0.1f, false, -1, out _, out _);
    }

    // How far to turn, and how steeply to look, to see past a tree or a wall, the least first.
    private static readonly (float Yaw, float Pitch)[] Turns = [(0, 0), (0, -0.35f), (0.6f, 0), (-0.6f, 0), (1.2f, 0), (-1.2f, 0), (0.6f, -0.35f), (-0.6f, -0.35f), (1.9f, 0), (-1.9f, 0), (2.6f, 0), (-2.6f, 0), (3.14f, 0)];

    /// <summary>Has all that the line's about in view, from the first way round that has no scenery in front of the people and the camera, or the least.</summary>
    public void Frame()
    {
        var points = Points();
        if (points.Count == 0)
            LookAtSpot();
        Frame(points);
        if (_world is null || _film is not { } film || points.Count == 0)
            return;
        var frame = film.Frames[_frame];
        // Their chests, as feet are often in the grass.
        var seen = frame.Bodies.Select(b => b.Position.ToGodot() + Vector3.Up).Where(b => points.Exists(p => p.DistanceTo(b) < 1.5f)).ToList();
        if (frame.HasCamera)
            seen.Add(frame.Eye.ToGodot());
        var (yaw, pitch) = (_orbit.Yaw, _orbit.Pitch);
        var best = (Hidden: int.MaxValue, Yaw: yaw, Pitch: pitch);
        foreach (var turn in Turns)
        {
            (_orbit.Yaw, _orbit.Pitch) = (yaw + turn.Yaw, Mathf.Clamp(pitch + turn.Pitch, -1.4f, 1.55f));
            _orbit.Apply(_camera);
            // Flat trees turn to whoever looks.
            Billboards.Face(_world.Scenery.BillboardFacings, _camera.Position);
            var hidden = seen.Count(p => IsHidden(_camera.Position, p));
            if (hidden < best.Hidden)
                best = (hidden, _orbit.Yaw, _orbit.Pitch);
            if (hidden == 0)
                break;
        }
        (_orbit.Yaw, _orbit.Pitch) = (best.Yaw, best.Pitch);
        _orbit.Apply(_camera);
        _over.QueueRedraw();
    }

    // The stage's meshes, and their triangles as they're first asked for.
    private List<MeshInstance3D>? _meshes;
    private readonly Dictionary<Rid, (Vector3[] Corners, bool IsOneSided)> _faces = [];

    /// <summary>Whether there's scenery between two places, seen from the first.</summary>
    private bool IsHidden(Vector3 from, Vector3 to)
    {
        _meshes ??= Nodes.FindAll<MeshInstance3D>(_world!.Scenery);
        foreach (var instance in _meshes)
        {
            if (instance.Mesh is not { } shape || !instance.IsVisibleInTree())
                continue;
            var inverse = instance.GlobalTransform.AffineInverse();
            var (start, along) = (inverse * from, inverse.Basis * (to - from));
            if (!instance.GetAabb().Grow(0.02f).IntersectsSegment(start, start + along))
                continue;
            if (!_faces.TryGetValue(shape.GetRid(), out var faces))
                _faces[shape.GetRid()] = faces = (shape.GetFaces(), Enumerable.Range(0, shape.GetSurfaceCount()).All(i => N64Material.IsOneSided(instance.GetActiveMaterial(i))));
            var corners = faces.Corners;
            for (var i = 0; i + 2 < corners.Length; i += 3)
            {
                var (a, b, c) = (corners[i], corners[i + 1], corners[i + 2]);
                // A wall from behind isn't drawn, and so hides nothing.
                if (CollisionLayer.RayTriangle(start, along, a, b, c) is > 0 and < 0.98f && !(faces.IsOneSided && (a - c).Cross(a - b).Dot(along) > 0))
                    return true;
            }
        }
        return false;
    }

    private void Frame(List<Vector3> points)
    {
        if (points.Count == 0)
            return;
        var box = points.Aggregate(new Aabb(points[0], Vector3.Zero), (b, p) => b.Expand(p));
        _orbit.Frame(_camera, box.GetCenter(), Math.Max(2.5f, box.Size.Length() / 2 * 0.95f));
        _over.QueueRedraw();
    }

    private Vector3? Under(Vector2 point)
    {
        if (_scene is null)
            return null;
        var from = _camera.ProjectRayOrigin(point).ToNumerics();
        return SpherePhysics.SweepNearest(_scene.Zone.World, from, from + _camera.ProjectRayNormal(point).ToNumerics() * 500, 0.02f, false, -1, out var at, out _) ? at.ToGodot() : null;
    }

    private void Fly(double delta)
    {
        if (!HasFocus() || IsSmall || !GetWindow().HasFocus() || Input.IsKeyPressed(Key.Ctrl))
            return;
        float Held(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
        var move = FreeFly.Direction(_camera.GlobalBasis, Held(Key.D) - Held(Key.A), Held(Key.E) - Held(Key.Q), Held(Key.S) - Held(Key.W));
        if (move == Vector3.Zero)
            return;
        _orbit.Fly(_camera, move.Normalized() * Mathf.Clamp(_orbit.Distance, 3, 200) * (Input.IsKeyPressed(Key.Shift) ? 3 : 1) * (float)delta);
        _over.QueueRedraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } key)
        {
            if (key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E && !key.CtrlPressed)
                AcceptEvent();
            else if (!IsSmall && TakeKey(key))
                AcceptEvent();
            else
                KeyPressed?.Invoke(key);
            return;
        }
        if (IsSmall)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Wanted?.Invoke();
                AcceptEvent();
            }
            return;
        }
        if (e is InputEventMouseMotion { ButtonMask: 0 } motion)
            Hover(motion.Position);
        if (TakeMouse(e))
        {
            AcceptEvent();
            return;
        }
        if (!_orbit.Handle(e, _camera))
            return;
        _over.QueueRedraw();
        AcceptEvent();
    }

    // ---- What's drawn over it --------------------------------------------------------------------------------------------------

    /// <summary>Says what a mark under the mouse is for.</summary>
    private void Hover(Vector2 at)
    {
        var near = MarkAt(at);
        _at.Visible = near is not null;
        if (near is null)
            return;
        var uses = near.Uses.GroupBy(u => (u.Use, u.Who)).Select(g => $"{UseOf(g.First())}{(g.Count() > 1 ? $", {g.Count()} times" : "")}");
        _at.Text = $"Mark {near.Mark}\n{string.Join('\n', uses)}";
        _at.ResetSize();
        var size = _at.GetCombinedMinimumSize();
        _at.Position = new Vector2(Math.Min(at.X + 14, Size.X - size.X - 4), Math.Min(at.Y + 10, Size.Y - size.Y - 4));
    }

    private DiagramMark? MarkAt(Vector2 at, float within = Grasp) => _diagram?.Marks.Where(m => !_camera.IsPositionBehind(m.Position.ToGodot())).Select(m => (Mark: m, Off: _camera.UnprojectPosition(m.Position.ToGodot() + By(m.Object)).DistanceTo(at)))
        .Where(m => m.Off < within).OrderBy(m => m.Off).Select(m => m.Mark).FirstOrDefault();

    private string UseOf(NamedMark mark)
    {
        var who = mark.Who is { } id && _catalog is not null ? RecordNames.Of(_catalog, id) : "";
        return mark.Use switch
        {
            MarkUse.Camera => "the camera",
            MarkUse.Aim => "the camera looks here",
            MarkUse.Middle => "the camera goes round it",
            MarkUse.Spawn => $"{who} comes in",
            MarkUse.Walk => $"{who} goes here",
            MarkUse.Look => $"{who} looks here",
            _ => $"{who} faces it",
        };
    }

    private void DrawOver()
    {
        if (_film is not { } film || _frame >= film.Frames.Count || _scene is null)
            return;
        var frame = film.Frames[_frame];
        var (font, small) = (GetThemeDefaultFont(), IsSmall);
        var labels = new List<Rect2>();
        foreach (var way in _diagram?.Ways ?? [])
            Way([.. way.Points.Select(p => p.ToGodot() + (way.Actor is null ? Vector3.Zero : new Vector3(0, 0.05f, 0)))], way.Track is not null ? BesideColour : way.Actor is null ? CameraColour : WalkColour, small ? 1.5f : 2.5f);
        if (_diagram?.Sides is { } sides)
            Sides(sides, small);
        if (frame.HasCamera)
        {
            if (frame.Middle is { } middle)
                Circle(frame.Eye.ToGodot(), middle.ToGodot(), small);
            // Seen through itself it's the view's own edges.
            var by = ShotBy();
            if (small || frame.Eye.ToGodot().DistanceTo(_camera.GlobalPosition) > 0.3f)
                Eye(frame.Eye.ToGodot() + by.Eye, frame.Aim.ToGodot() + by.Aim, small);
        }
        if (small)
            return;
        if (Spot is { } spot && _diagram is null or { Marks.Count: 0 } && !_camera.IsPositionBehind(spot))
        {
            Ring(spot, SpotColour);
            Say(_camera.UnprojectPosition(spot) + new Vector2(12, 4), "The scene is here", SpotColour, 13, true);
        }
        DrawTools();
        // The line's own marks first, as what's said later gives way.
        foreach (var mark in (_diagram?.Marks ?? []).OrderBy(m => m.Here.Count == 0))
        {
            var at = mark.Position.ToGodot() + By(mark.Object);
            if (_camera.IsPositionBehind(at))
                continue;
            var on = _camera.UnprojectPosition(at);
            if (!new Rect2(Vector2.Zero, Size).Grow(20).HasPoint(on))
                continue;
            var isHere = mark.Here.Count > 0;
            var isCamera = (isHere ? mark.Here : mark.Uses).All(u => u.Use is MarkUse.Camera or MarkUse.Aim or MarkUse.Middle);
            var colour = isCamera ? CameraColour : WalkColour;
            if (!isHere)
                colour = MarkColour with { A = 0.65f };
            var (floor, hasGround) = StandingOf(mark.Object, at);
            // Whoever comes in here falls out of the world.
            var isLost = !hasGround && mark.Uses.Any(u => u.Use == MarkUse.Spawn);
            if (isLost)
                colour = Wrong;
            // People's marks are often a little in the ground, which is as good as on it.
            var isBehind = IsBehind(at + new Vector3(0, 0.2f, 0));
            Stem(at, floor, colour, isHere);
            var words = isBehind ? Behind(colour, 0.65f) : colour;
            var r = isHere ? 5 : 3.5f;
            Vector2[] shape = isCamera ? [on + new Vector2(0, -r * 1.3f), on + new Vector2(r * 1.3f, 0), on + new Vector2(0, r * 1.3f), on + new Vector2(-r * 1.3f, 0)] : [on + new Vector2(-r, -r), on + new Vector2(r, -r), on + new Vector2(r, r), on + new Vector2(-r, r)];
            _over.DrawColoredPolygon([.. shape.Select(p => on + (p - on) * 1.45f)], Shadow with { A = 0.75f * colour.A });
            _over.DrawColoredPolygon(shape, isBehind ? Behind(colour) : colour);
            if (isBehind)
                _over.DrawPolyline([.. shape, shape[0]], words, 1.5f, true);
            var says = isHere ? $"{mark.Mark}  {string.Join(", ", mark.Here.Select(UseOf).Distinct())}" : mark.Mark.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Say(on + new Vector2(9, 4), isLost ? $"{says}: no ground{(mark.Here.Any(u => u.Use == MarkUse.Spawn) ? "" : $" for {string.Join(" or ", mark.Uses.Where(u => u is { Use: MarkUse.Spawn, Who: not null }).Select(u => RecordNames.Of(_catalog!, u.Who!.Value)).Distinct())}")}" : says, words, isHere ? 14 : 11, !isHere && !isLost);
        }
        for (var i = 0; i < frame.Bodies.Length; i++)
        {
            var actor = film.Actors[i];
            var head = frame.Bodies[i].Position.ToGodot() + new Vector3(0, actor.Look.Height * actor.Look.Scale - actor.Radius + 0.15f, 0) + (_world?.ShiftOf(i).ToGodot() ?? Vector3.Zero);
            if (_camera.IsPositionBehind(head))
                continue;
            var name = RecordNames.Of(_catalog!, actor.Entity);
            Say(_camera.UnprojectPosition(head) - new Vector2(font.GetStringSize(name, fontSize: 13).X / 2, 0), name, Colors.White, 13, false);
        }

        void Say(Vector2 at, string text, Color colour, int size, bool givesWay)
        {
            var wide = font.GetStringSize(text, fontSize: size);
            var place = new Rect2(at - new Vector2(0, wide.Y * 0.75f), wide);
            for (var tries = 0; tries < 6 && labels.Exists(l => l.Intersects(place)); tries++)
            {
                if (givesWay)
                    return;
                place.Position += new Vector2(0, wide.Y * 0.8f);
            }
            labels.Add(place);
            at = place.Position + new Vector2(0, wide.Y * 0.75f);
            _over.DrawStringOutline(font, at, text, fontSize: size, size: 5, modulate: Shadow with { A = Shadow.A * colour.A });
            _over.DrawString(font, at, text, fontSize: size, modulate: colour);
        }
    }

    /// <summary>A line from a mark down to the ground, or up to it from below, with a ring where it meets that, so that how high it is can be seen. None for one that's on the ground.</summary>
    private void Stem(Vector3 at, float? floor, Color colour, bool isHere)
    {
        // One on a line of the camera's own is as high as a head at least, and one for people as high as they're put.
        const float On = 0.35f, Wide = 0.16f;
        if (floor is not { } height || Math.Abs(at.Y - height) < On)
            return;
        var foot = at with { Y = height };
        var soft = colour with { A = isHere ? 0.6f : 0.28f };
        Line(at, foot, soft, isHere ? 1.5f : 1);
        const int Parts = 10;
        for (var i = 0; i < Parts; i++)
            Line(foot + new Vector3(Wide, 0, 0).Rotated(Vector3.Up, Mathf.Tau * i / Parts), foot + new Vector3(Wide, 0, 0).Rotated(Vector3.Up, Mathf.Tau * (i + 1) / Parts), soft, isHere ? 1.5f : 1);
    }

    /// <summary>The camera, as what it sees at 4:3, and a line to what it's aimed at.</summary>
    private void Eye(Vector3 eye, Vector3 aim, bool small)
    {
        var look = aim - eye;
        if (look.LengthSquared() < 1e-6f)
            return;
        var forward = look.Normalized();
        var right = forward.Cross(Math.Abs(forward.Y) > 0.999f ? Vector3.Forward : Vector3.Up).Normalized();
        var up = right.Cross(forward);
        // As far as what it's aimed at, within reason, so that what's in the picture is inside it.
        var far = Mathf.Clamp(look.Length(), 1.2f, 6);
        var (high, wide) = (Mathf.Tan(Mathf.DegToRad(22.5f)) * far, Mathf.Tan(Mathf.DegToRad(22.5f)) * far * 4 / 3);
        Vector3[] corners = [eye + forward * far + right * wide + up * high, eye + forward * far - right * wide + up * high, eye + forward * far - right * wide - up * high, eye + forward * far + right * wide - up * high];
        var soft = CameraColour with { A = 0.75f };
        for (var i = 0; i < 4; i++)
        {
            Line(eye, corners[i], soft, 1.5f);
            Line(corners[i], corners[(i + 1) % 4], soft, 1.5f);
        }
        // Which way is up.
        Line(corners[0].Lerp(corners[1], 0.35f), corners[0].Lerp(corners[1], 0.5f) + up * high * 0.25f, soft, 1.5f);
        Line(corners[0].Lerp(corners[1], 0.65f), corners[0].Lerp(corners[1], 0.5f) + up * high * 0.25f, soft, 1.5f);
        Line(eye, aim, CameraColour with { A = 0.4f }, 1);
        Dot(eye, small ? 3.5f : 6, IsBehind(eye) ? Behind(CameraColour) : CameraColour);
        if (look.Length() < 60)
            Dot(aim, small ? 2 : 3.5f, IsBehind(aim) ? Behind(CameraColour) : CameraColour);
    }

    private void Circle(Vector3 eye, Vector3 middle, bool small)
    {
        var off = new Vector3(eye.X - middle.X, 0, eye.Z - middle.Z);
        var at = new Vector3(middle.X, eye.Y, middle.Z);
        const int Parts = 48;
        for (var i = 0; i < Parts; i += 2)
            Line(at + off.Rotated(Vector3.Up, Mathf.Tau * i / Parts), at + off.Rotated(Vector3.Up, Mathf.Tau * (i + 1) / Parts), CameraColour with { A = 0.7f }, small ? 1 : 2);
        Line(at, middle, CameraColour with { A = 0.35f }, 1);
    }

    private void Way(Vector3[] points, Color colour, float width)
    {
        for (var i = 1; i < points.Length; i++)
            Line(points[i - 1], points[i], colour, width);
        // An arrow's head at the end, by where it came from a little before.
        var back = points.Length - 2;
        while (back > 0 && points[back].DistanceTo(points[^1]) < 0.3f)
            back--;
        if (_camera.IsPositionBehind(points[^1]) || _camera.IsPositionBehind(points[back]))
            return;
        var (tip, from) = (_camera.UnprojectPosition(points[^1]), _camera.UnprojectPosition(points[back]));
        if (tip.DistanceTo(from) < 1)
            return;
        var along = (tip - from).Normalized() * width * 4;
        var side = new Vector2(-along.Y, along.X) * 0.55f;
        _over.DrawColoredPolygon([tip + along * 0.4f, tip - along + side, tip - along - side], colour);
    }

    private void Dot(Vector3 at, float r, Color colour)
    {
        if (_camera.IsPositionBehind(at))
            return;
        var on = _camera.UnprojectPosition(at);
        _over.DrawCircle(on, r + 1.5f, Shadow);
        _over.DrawCircle(on, r, colour);
    }

    /// <summary>The 180° line, on past the two it goes through, with strokes to the side that's the camera's.</summary>
    private void Sides(ShotSides sides, bool small)
    {
        const float Past = 2.5f, Apart = 0.8f, Stroke = 0.35f;
        var (left, right, side) = (sides.Left.ToGodot() + new Vector3(0, 0.05f, 0), sides.Right.ToGodot() + new Vector3(0, 0.05f, 0), sides.Side.ToGodot());
        if (side == Vector3.Zero)
            return;
        var along = (right - left).Normalized();
        var (from, length) = (left - along * Past, left.DistanceTo(right) + Past * 2);
        Line(from, from + along * length, SidesColour, small ? 1 : 2);
        for (var i = Apart / 2; i < length && !small; i += Apart)
            Line(from + along * i, from + along * i + side * Stroke, SidesColour with { A = 0.6f }, 1.5f);
    }

    /// <summary>A line of the stage's, cut where it goes behind the view.</summary>
    private void Line(Vector3 from, Vector3 to, Color colour, float width)
    {
        var plane = new Plane(-_camera.GlobalBasis.Z, _camera.GlobalPosition - _camera.GlobalBasis.Z * 0.06f);
        var (a, b) = (plane.DistanceTo(from), plane.DistanceTo(to));
        if (a < 0 && b < 0)
            return;
        if (a < 0)
            from = from.Lerp(to, a / (a - b));
        else if (b < 0)
            to = to.Lerp(from, b / (b - a));
        _over.DrawLine(_camera.UnprojectPosition(from), _camera.UnprojectPosition(to), colour, width, true);
    }
}
