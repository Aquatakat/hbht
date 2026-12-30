using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Moving what's picked by hand: dragged along the ground, lifted, turned, nudged by the keys. Only what's picked moves, what isn't the mod's only once the author says so, and nothing is written until it's
// let go of: until then only what's drawn has moved.
public partial class MapSetView
{
    // How far the mouse goes before a press is a drag, so that a click never moves anything.
    private const float Slack = 6;

    // How near the mouse has to be to a handle, in pixels.
    private const float Grasp = 12;

    private enum By { Ground, Arrow, Knob }

    /// <summary>What's being moved, by the mouse or the keys.</summary>
    private sealed class Hold(IReadOnlyList<RecordId> all, MapDrag drag)
    {
        /// <summary>What's moved, with what goes with it, the one that's held first.</summary>
        public IReadOnlyList<RecordId> All => all;
        public MapDrag Drag => drag;
        public By By { get; init; }
        public Vector2 Pressed { get; init; }
        /// <summary>From where it stands, as it's seen, to where it was taken hold of.</summary>
        public Vector2 Offset { get; init; }
        /// <summary>Whether the mouse has gone far enough to mean it.</summary>
        public bool IsMoving { get; set; }
        public Vector2 Last { get; set; }
        public float Turn { get; set; }
        /// <summary>What's done to it, for the step's name.</summary>
        public bool WentAcross { get; set; }
    }

    private readonly Dictionary<RecordId, (Vector3 At, float Turn)> _live = [];
    private readonly Node3D _overlay = new() { Name = "Overlay" };
    private Hold? _hold;
    private Hold? _nudged;
    private double _sinceNudge;
    private bool _overlayIsOld;
    private (Transform3D, Vector2) _overlayFrom;
    private Vector2 _pressedAt;
    private bool _isPressed;
    // What something that crossed into another chunk is called there, and was called, for what undoing brings back.
    private readonly Dictionary<RecordId, RecordId> _counterparts = [];

    /// <summary>Something to say along the bottom of the window.</summary>
    public event Action<string>? Said;

    /// <summary>What an object is called now, where it's gone into another chunk or undoing has brought it back, or null where that isn't it.</summary>
    public RecordId? NowCalled(RecordId id)
    {
        for (var (now, steps) = (id, 0); steps < 8 && _counterparts.TryGetValue(now, out var other); now = other, steps++)
        {
            if (MapObjects.Json(Session!.Plugins, other) is not null)
                return other;
        }
        return null;
    }

    /// <summary>Goes on with the one that's picked under the ID it has now, looking where it did.</summary>
    public void GoOnAs(RecordId now)
    {
        _keepsView = true;
        Picked?.Invoke(now);
        _keepsView = false;
    }

    // ---- May it be moved -------------------------------------------------------------------------------------------------

    private string? Mod => Session?.Mod?.Id;

    /// <summary>Whether something picked isn't the mod's to move until the author says so: the base game's and other mods', but for what this one has moved already.</summary>
    private bool IsLocked(RecordId id) => !MapEdits.IsOwn(Mod, id) && !_taken.Contains(id) && !(Session is { Mod: not null } session && MapEdits.IsMoved(session, id));

    /// <summary>Why what's picked can't be moved as it is, or null where it can.</summary>
    private string? WhyStill() => Session?.Mod is null ? "Open a mod, or make one, to move things."
        : _picks.FirstOrDefault(IsLocked) is { Type: not null } locked && _picks.Any(IsLocked) ? $"{MapEdits.Capital(MapEdits.NameOf(_catalog!, locked))} is {MapEdits.OwnerOf(_catalog!, locked)}'s: press M, or Move it, to have this mod move it." : null;

    /// <summary>The author means to move what's picked, whosever it is.</summary>
    private void Take()
    {
        if (Session?.Mod is null)
        {
            Said?.Invoke(WhyStill()!);
            return;
        }
        if (_picks.Where(IsLocked).ToList() is not { Count: > 0 } locked)
            return;
        _taken.UnionWith(locked);
        Said?.Invoke($"{MapEdits.Capital(MapEdits.NameOf(_catalog!, locked))} can be moved now, as a change this mod makes. Picking something else leaves it as it is.");
        _overlayIsOld = true;
        ShowPlace();
    }

    // ---- The mouse -------------------------------------------------------------------------------------------------------

    private void OnViewInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true } key:
                if (TakeKey(key))
                    _container.AcceptEvent();
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
                _container.GrabFocus();
                FinishNudging();
                (_pressedAt, _isPressed) = (press.Position, true);
                if (_placing is null && HandleAt(press.Position) is null && PullAt(press.Position) is { } side)
                    _pull = side;
                else if (_placing is null && HandleAt(press.Position) is null && DotAt(press.Position) is var (ring, dot))
                    _stretch = new Stretch(ring, press.Position, dot.Y, Across(ring, dot.Y, press.Position)?.Length() ?? ring.Reach.Far);
                else if (_placing is null && (HandleAt(press.Position) ?? (IsOnPicked(press.Position) ? By.Ground : null)) is { } by)
                {
                    if (WhyStill() is { } why)
                        _whyStill = why;
                    else
                        _hold = Begin(by, press.Position);
                }
                if (press.DoubleClick && _hold is null && _stretch is null && _pull is null && Cast(press.Position) is { } hit)
                {
                    _orbit.Distance = _camera.GlobalPosition.DistanceTo(hit.Point);
                    _orbit.Target = hit.Point;
                    _orbit.Apply(_camera);
                    _isPressed = false;
                }
                return;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right or MouseButton.Middle } press:
                _container.GrabFocus();
                _pressedAt = press.Position;
                break;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Right } release when release.Position.DistanceTo(_pressedAt) < Slack && _hold is null && _stretch is null && _pull is null:
                ShowMenu(release.Position);
                return;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release:
                Release(release);
                return;
            case InputEventMouseMotion motion:
                _pointer = motion.Position;
                if (_hold is { } hold)
                {
                    Drag(hold, motion.Position);
                    return;
                }
                if (_pull is { } pull)
                {
                    Drag(pull, motion.Position);
                    return;
                }
                if (_stretch is { } stretch)
                {
                    Drag(stretch, motion.Position);
                    return;
                }
                if ((motion.ButtonMask & MouseButtonMask.Left) != 0)
                {
                    // Only a press on the view turns it, and not until it's more than a click.
                    if (!_isPressed || motion.Position.DistanceTo(_pressedAt) < Slack && !_isTurning)
                        return;
                    if (!_isTurning && _whyStill is { } still)
                        Said?.Invoke(still);
                    (_isTurning, _whyStill) = (true, null);
                }
                break;
        }
        _orbit.Handle(e, _camera);
    }

    private bool _isTurning;
    private string? _whyStill;

    private void Release(InputEventMouseButton release)
    {
        var (wasPressed, wasTurning, hold, stretch, pull) = (_isPressed, _isTurning, _hold, _stretch, _pull);
        (_isPressed, _isTurning, _whyStill, _hold, _stretch, _pull) = (false, false, null, null, null, null);
        if (pull is not null)
        {
            if (pull.IsMoving)
                Commit(pull);
            return;
        }
        if (stretch is not null)
        {
            // A click on its dot is no click on what's behind it.
            if (stretch.IsMoving)
                Commit(stretch);
            return;
        }
        if (hold is { IsMoving: true })
        {
            Commit(hold);
            return;
        }
        if (!wasPressed || wasTurning)
            return;
        if (_chooses)
        {
            if (SpotAt(release.Position) is { } spot)
                Choose(spot.Chunk.Id, spot.In.At);
            return;
        }
        if (_placing is not null)
        {
            PlaceAt(release.Position);
            return;
        }
        Pick(At(release.Position)?.Id, release.ShiftPressed || release.CtrlPressed);
    }

    private bool IsOnPicked(Vector2 point) => _picks.Count > 0 && At(point) is { } at && _picks.Contains(at.Id);

    /// <summary>The handle of what's picked at a point, if it has them.</summary>
    private By? HandleAt(Vector2 point)
    {
        if (_selected is null || WhyStill() is not null)
            return null;
        return IsAt(_tip) ? By.Arrow : _knob is { } knob && IsAt(knob) ? By.Knob : null;

        bool IsAt(Vector3 at) => !_camera.IsPositionBehind(at) && _camera.UnprojectPosition(at).DistanceTo(point) < Grasp;
    }

    /// <summary>Takes hold of what's picked, with what goes with it.</summary>
    private Hold? Begin(By by, Vector2 at = default)
    {
        if (_selected is not { } primary || _catalog is not { } catalog)
            return null;
        var held = by == By.Ground && _isPressed && At(at) is { } pressed && _picks.Contains(pressed.Id) ? pressed : primary;
        var all = MapEdits.With(catalog.Plugins, [held.Id, .. _picks]).Where(_objects.ContainsKey).ToList();
        // The ground that's in sight is what's pointed at.
        foreach (var chunk in _chunkOfId.Values)
        {
            var middle = _set!.Origin(chunk) + new System.Numerics.Vector3(_set.CellSize, 0, _set.CellSize) / 2;
            if (new Vector2(middle.X, middle.Z).DistanceTo(new Vector2(held.Position.X, held.Position.Z)) < Math.Max(300, 2 * _set.CellSize))
                Ground.Add(chunk);
        }
        var drag = new MapDrag(Ground, [.. all.Select(id => _objects[id]).Select(m => new Dragged(m.Position.ToNumerics(), m.Object is PartyObject or WanderNodeObject,
            _standing.GetValueOrDefault(m.Id) is { IsGrounded: true } person ? person.Feet.Y : null, MapEdits.Stays(catalog, Mod, m.Id, all)))], all.ToHashSet());
        return new Hold(all, drag) { By = by, Pressed = at, Last = at, Offset = at - _camera.UnprojectPosition(drag.Foot.ToGodot()) };
    }

    private void Drag(Hold hold, Vector2 point)
    {
        if (!hold.IsMoving)
        {
            if (point.DistanceTo(hold.Pressed) < Slack)
                return;
            hold.IsMoving = true;
            StartLive(hold);
        }
        var (foot, drag) = (hold.Drag.Foot.ToGodot(), hold.Drag);
        // Z held lifts, as it does in the Creation Kit, whatever it was taken hold of by.
        if (hold.By == By.Arrow || hold.By == By.Ground && Input.IsKeyPressed(Key.Z))
        {
            drag.Lift((hold.Last.Y - point.Y) * UnitsAPixel(foot) / Math.Max(0.35f, Mathf.Cos(_orbit.Pitch)));
        }
        else if (hold.By == By.Knob)
        {
            var (from, way) = (_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point));
            if (new Plane(Vector3.Up, foot.Y).IntersectsRay(from, way) is { } at && new Vector2(at.X - foot.X, at.Z - foot.Z) is var to && to.Length() > 0.01f)
            {
                var turn = Mathf.Atan2(to.X, to.Y) - HeadingOf(_selected!);
                // With Ctrl, by fifteens.
                hold.Turn = Input.IsKeyPressed(Key.Ctrl) ? Mathf.Snapped(turn, Mathf.Pi / 12) : turn;
            }
        }
        else
        {
            var seen = point - hold.Offset;
            hold.WentAcross |= drag.Point(_camera.ProjectRayOrigin(seen).ToNumerics(), _camera.ProjectRayNormal(seen).ToNumerics());
        }
        hold.Last = point;
        ShowLive(hold);
    }

    private float UnitsAPixel(Vector3 at) => 2 * Mathf.Max(0.1f, (at - _camera.GlobalPosition).Dot(-_camera.GlobalBasis.Z)) * Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) / Math.Max(1, _container.Size.Y);

    // ---- The keys --------------------------------------------------------------------------------------------------------

    /// <summary>Does what a key is for here. Returns whether it's for anything.</summary>
    private bool TakeKey(InputEventKey key)
    {
        if (_hold is { IsMoving: true } || _stretch is { IsMoving: true } || _pull is { IsMoving: true })
        {
            // Nothing else while something's held, such as undoing the step before.
            if (key.Keycode == Key.Escape)
                LetGo();
            return key.Keycode != Key.Z || key.CtrlPressed;
        }
        // Only the way about is left.
        if (_chooses && !(key.CtrlPressed && key.Keycode == Key.G) && key.Keycode != Key.Backspace)
            return false;
        if (key.CtrlPressed && !key.AltPressed)
        {
            switch (key.Keycode)
            {
                case Key.D when _picks.Count > 0:
                    MakeAnother();
                    return true;
                case Key.C when _picks.Count > 0:
                    CopyPicked(cuts: false);
                    return true;
                case Key.X when _picks.Count > 0:
                    CopyPicked(cuts: true);
                    return true;
                case Key.V:
                    Paste(_lastPointer);
                    return true;
                case Key.G:
                    OfferPlaces();
                    return true;
                default:
                    return false;
            }
        }
        if (key.AltPressed)
            return false;
        switch (key.Keycode)
        {
            case Key.Escape when _placing is not null:
                StopPlacing();
                return true;
            case Key.Escape when _nudged is not null:
                LetGo();
                return true;
            case Key.Escape when _picks.Count > 0:
                Pick(null);
                return true;
            case Key.Backspace:
                LookBack();
                return true;
            case Key.P when !key.Echo:
                PlayAt(_lastPointer);
                return true;
        }
        if (_selected is not { } selected)
            return false;
        var far = key.ShiftPressed ? 1f : 0.1f;
        switch (key.Keycode)
        {
            case Key.M:
                Take();
                return true;
            case Key.C when !key.Echo:
                RememberView();
                Frame(selected);
                return true;
            case Key.Delete:
                TakeOut();
                return true;
            case Key.F:
                return Nudge(d => d.Drop());
            case Key.Up:
                return Nudge(d => Across(d, 0, -far));
            case Key.Down:
                return Nudge(d => Across(d, 0, far));
            case Key.Left:
                return Nudge(d => Across(d, -far, 0));
            case Key.Right:
                return Nudge(d => Across(d, far, 0));
            case Key.Pageup when key.ShiftPressed:
                return Nudge(d => d.NextFloor(up: true));
            case Key.Pagedown when key.ShiftPressed:
                return Nudge(d => d.NextFloor(up: false));
            case Key.Pageup:
                return Nudge(d => d.Lift(0.1f));
            case Key.Pagedown:
                return Nudge(d => d.Lift(-0.1f));
            case Key.Comma:
                return Nudge(_ => { }, Mathf.DegToRad(key.ShiftPressed ? 1 : 15));
            case Key.Period:
                return Nudge(_ => { }, -Mathf.DegToRad(key.ShiftPressed ? 1 : 15));
            default:
                return false;
        }

        // The way the map's axes go that's nearest to the way it's looked at: up is away from whoever looks.
        void Across(MapDrag drag, float right, float back)
        {
            var quarter = Mathf.Snapped(_orbit.Yaw, Mathf.Pi / 2);
            var by = new Vector3(right, 0, back).Rotated(Vector3.Up, quarter);
            drag.Across(by.X, by.Z);
            _nudged!.WentAcross = true;
        }
    }

    /// <summary>Moves what's picked a little. It's one step with the nudges before it, written once the keys have rested.</summary>
    private bool Nudge(Action<MapDrag> nudge, float turn = 0)
    {
        if (WhyStill() is { } why)
        {
            Said?.Invoke(why);
            return true;
        }
        if (_nudged is null)
        {
            if (Begin(By.Ground) is not { } begun)
                return true;
            (_nudged = begun).IsMoving = true;
            StartLive(_nudged);
        }
        nudge(_nudged.Drag);
        _nudged.Turn += turn;
        _sinceNudge = 0;
        ShowLive(_nudged);
        return true;
    }

    /// <summary>Writes what the keys have moved, as before anything that goes by what the records are.</summary>
    public void FinishNudging()
    {
        if (_nudged is not { } nudged)
            return;
        _nudged = null;
        Commit(nudged);
    }

    private void StepMoving(double delta)
    {
        const double Rests = 0.6;
        if (_nudged is not null && (_sinceNudge += delta) > Rests)
            FinishNudging();
        if (_pointer is { } pointer)
            _lastPointer = pointer;
        if (_overlayIsOld || _selected is not null && _overlayFrom != Looks())
            DrawOverlay();
    }

    /// <summary>
    /// How the view is seen: from where, and where on it a point to the side falls, which goes by its size. The camera goes by the size
    /// the view had for a while after the page is laid out, so the container's own doesn't say.
    /// </summary>
    private (Transform3D From, Vector2 Aside) Looks() => (_camera.GlobalTransform, _camera.UnprojectPosition(_camera.GlobalTransform * new Vector3(0.3f, 0.2f, -1)));

    private Vector2 _lastPointer;

    // ---- While it moves --------------------------------------------------------------------------------------------------

    private void StartLive(Hold hold)
    {
        foreach (var id in hold.All)
            _live[id] = (_objects[id].Position, 0);
        // Their markers go along with them.
        RebuildMarkers();
    }

    /// <summary>Draws what's being moved where it is by now, and says where that is.</summary>
    private void ShowLive(Hold hold)
    {
        for (var i = 0; i < hold.All.Count; i++)
        {
            _live[hold.All[i]] = (hold.Drag.Places[i].ToGodot(), hold.Turn);
            DrawAt(hold.All[i]);
        }
        Outline();
        ShowPlace();
        SetStatus(hover: hold.Drag.Held ?? SaysWhere(hold));
    }

    private string SaysWhere(Hold hold)
    {
        var at = hold.Drag.Places[0];
        var chunk = Ground.ChunkAt(at);
        var local = at - (chunk is null ? default : _set!.Origin(chunk));
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{MapEdits.NameOf(_catalog!, _picks)} · {_set!.Label} {chunk?.Name} ({local.X:0.0}, {local.Y:0.0}, {local.Z:0.0}) · Escape puts it back");
    }

    /// <summary>Draws a thing where it's being moved to, or where its record has it.</summary>
    private void DrawAt(RecordId id)
    {
        if (_objects.GetValueOrDefault(id) is not { } marked)
            return;
        var (at, turn) = _live.TryGetValue(id, out var live) ? live : (marked.Position, 0);
        if (_standing.GetValueOrDefault(id) is { } person)
            SetDown(person, at, HeadingOf(marked) + turn);
        if (marked.Object is not SceneObject scene || _placed.GetValueOrDefault(id) is not { } placed)
            return;
        var q = (scene with { Rotation = MapEdits.Turned(scene.Rotation, turn) }).Orientation();
        _boxes.Remove(placed);
        placed.Node.Transform = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)) * Basis.FromScale(scene.Scale.ToGodot()), at - _set!.Origin(marked.Chunk).ToGodot());
        _collisionLayer.Carry(id, placed.Node.Transform);
        // Its billboards are turned in the world's space, and have to be moved there.
        _facedChunks = -1;
    }

    /// <summary>Puts what's being moved back where its record has it.</summary>
    private void LetGo()
    {
        if (_stretch is not null || _pull is not null)
        {
            (_stretch, _pull, _isPressed) = (null, null, false);
            Outline();
            SetStatus(hover: "");
        }
        var ids = _live.Keys.ToList();
        // The button is still down, and letting go of it is no click.
        _isPressed &= _hold is null;
        (_hold, _nudged) = (null, null);
        _live.Clear();
        if (ids.Count == 0)
            return;
        foreach (var id in ids)
            DrawAt(id);
        RebuildMarkers();
        Outline();
        ShowPlace();
        SetStatus(hover: "");
    }

    /// <summary>Goes on with what's being moved after an edit that came meanwhile, as from a file changed outside: it's where it's held, whatever its record says now. One that's gone is let go of.</summary>
    private void KeepHold()
    {
        if (_stretch is { } stretch && !_objects.ContainsKey(stretch.Ring.Reach.Of) || _pull is { } pull && !_objects.ContainsKey(pull.Of.Id))
            LetGo();
        if ((_hold is { IsMoving: true } ? _hold : _nudged) is not { } hold)
            return;
        if (!hold.All.All(_objects.ContainsKey))
        {
            LetGo();
            Said?.Invoke("What was being moved isn't there any more.");
            return;
        }
        foreach (var id in hold.All)
            DrawAt(id);
    }

    /// <summary>Writes where what was moved is now, as one step.</summary>
    private void Commit(Hold hold)
    {
        var places = hold.All.Where(_live.ContainsKey).ToDictionary(id => id, id => new MapPlace(_live[id].At.ToNumerics(), _live[id].Turn));
        var what = !hold.Drag.HasMoved && hold.Turn != 0 ? "Turn" : hold.WentAcross ? "Move" : "Lift";
        if (Session is not { } session || !hold.Drag.HasMoved && hold.Turn == 0)
        {
            LetGo();
            return;
        }
        var picks = _picks.ToList();
        _live.Clear();
        try
        {
            var moved = MapEdits.Move(session, places, what);
            var isHeld = hold.Drag.Held;
            if (moved.Now.Count > 0)
            {
                foreach (var (was, now) in moved.Now)
                    (_counterparts[was], _counterparts[now]) = (now, was);
                _picks.Clear();
                _picks.AddRange(picks.Select(p => moved.Now.GetValueOrDefault(p, p)));
                var lead = _picks[^1];
                GoOnAs(lead);
                Said?.Invoke($"{moved.Change.What}: it's in {RecordNames.Of(session.Catalog, ChunkRecord.ChunkOf(lead))} now, and whatever the mod has that names it follows. A save or another mod that does, by the old ID, won't find it.{(moved.Lost is { } lost ? $" {lost}" : "")}");
            }
            else
            {
                Said?.Invoke(isHeld ?? $"{moved.Change.What}.");
            }
            // Where nothing was written, as it came back to where it was, nothing has been drawn again.
            foreach (var id in places.Keys)
                DrawAt(id);
            RebuildMarkers();
            Outline();
            ShowPlace();
        }
        catch (ModEditException e)
        {
            foreach (var id in places.Keys)
                DrawAt(id);
            RebuildMarkers();
            Outline();
            ShowPlace();
            Said?.Invoke(e.Message);
        }
    }

    // ---- Its handles -----------------------------------------------------------------------------------------------------

    // Where what's picked is taken hold of to lift it and to turn it, as last drawn.
    private Vector3 _tip;
    private Vector3? _knob;

    /// <summary>Where a thing is seen to be: where it's being moved to, where the game sets someone down, or its place.</summary>
    private Vector3 PlaceOf(Marked marked) => _standing.GetValueOrDefault(marked.Id) is { } person ? person.Feet : _live.TryGetValue(marked.Id, out var live) ? live.At : marked.Position;

    /// <summary>The part of a thing that has a way to face, itself or a container's look, or null for none.</summary>
    private Marked? Facing(Marked marked) => MapEdits.With(_catalog!.Plugins, marked.Id).Select(_objects.GetValueOrDefault).FirstOrDefault(m => m is not null && MapEdits.Turns(m.Object));

    private float HeadingOf(Marked marked) => Facing(marked)?.Object switch
    {
        SceneObject scene => scene.Rotation is { X: 0, Z: 0 } ? scene.Rotation.Y : System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, scene.Orientation()) is var z ? Mathf.Atan2(z.X, z.Z) : 0,
        OpeningObject opening => opening.Rotation?.Y ?? 0,
        ReferencePointObject { Facing: { } way } => Mathf.Atan2(way.X, way.Z),
        PartyObject { Faces: { } way } => Mathf.Atan2(way.X, way.Y),
        PartyObject => Mathf.Atan2(PartyObject.FirstFacing.X, PartyObject.FirstFacing.Z),
        _ => 0,
    };

    /// <summary>Draws what's picked as it is now: a box about it, its marker, and for the last of it, where it stands with the handles to lift and turn it, as big on the screen from near as from far.</summary>
    private void DrawOverlay()
    {
        (_overlayIsOld, _overlayFrom, _knob) = (false, Looks(), null);
        foreach (var child in _overlay.GetChildren())
            child.QueueFree();
        var lines = new Lines();
        foreach (var id in _picks.Concat(_live.Keys.Except(_picks)))
        {
            if (_objects.GetValueOrDefault(id) is not { } marked)
                continue;
            var isLast = marked == _selected;
            var colour = IsLocked(id) ? Locked : Loose;
            var meshes = MapEdits.With(_catalog!.Plugins, id).SelectMany(i => _standing.GetValueOrDefault(i) is { Node: not null } person ? person.Meshes
                : _placed.GetValueOrDefault(i)?.Levels.FirstOrDefault(l => l is { Alpha: > 0 })?.Meshes ?? []).ToArray();
            if (_picks.Contains(id))
            {
                // Someone has their marker and the circle they stand in.
                if (marked.Object is not PartyObject && BoxOf(meshes) is { } box)
                    lines.Box(Transform3D.Identity, box, colour);
                if (Opening(marked) is { } opening)
                {
                    var (size, turn) = (opening.Size.ToGodot().Abs(), SceneObject.OrientationOf(opening.Rotation ?? default));
                    lines.Box(new Transform3D(new Basis(Vector3.Up, _live.TryGetValue(id, out var held) ? held.Turn : 0) * new Basis(new Quaternion(turn.X, turn.Y, turn.Z, turn.W)), PlaceOf(marked)),
                        new Aabb(new Vector3(-size.X / 2, 0, -size.Z / 2), size), colour);
                }
                _overlay.AddChild(Points([MarkerOf(marked)], isLast ? Colors.White : colour, isLast ? 18 : 15, 0.98f, over: 2));
            }
            _overlay.AddChild(Points([MarkerOf(marked)], MapObjects.KindOf(marked.Object).Colour, 12, 0.97f, over: 3));
            if (isLast)
                DrawHandles(marked, Opening(marked) is { } its ? BoxOf(its, PlaceOf(marked)) : BoxOf(meshes), lines);
        }
        DrawSides(lines);
        DrawDots(lines);
        _overlay.AddChild(lines.Make());
    }

    private void DrawHandles(Marked marked, Aabb? box, Lines lines)
    {
        var (at, locked) = (PlaceOf(marked), WhyStill() is not null);
        var big = UnitsAPixel(at) * 46;
        var (colour, width) = (locked ? Locked : _placeIsWrong ? Wrong : Loose, Math.Max(big * 0.6f, box is { } b ? Math.Min(Math.Max(b.Size.X, b.Size.Z) * 0.6f, big * 3) : 0));
        // Down to the ground it's over.
        var floor = Ground.FloorUnder(at.ToNumerics(), NotUnder(marked)) ?? at.Y;
        var foot = at with { Y = floor + 0.04f };
        lines.Circle(foot, width, Vector3.Right, Vector3.Back, colour);
        if (Math.Abs(at.Y - floor) > 0.05f)
            lines.Line(at, foot, colour);
        var heading = HeadingOf(marked) + (_live.TryGetValue(marked.Id, out var live) ? live.Turn : 0);
        var ahead = new Vector3(Mathf.Sin(heading), 0, Mathf.Cos(heading));
        if (locked)
        {
            // Without the handle, still which way someone faces.
            if (marked.Object is PartyObject)
                lines.Line(foot, foot + ahead * (width + big * 0.5f), colour);
            _tip = at;
            return;
        }
        var top = Math.Max(box?.End.Y ?? at.Y, at.Y);
        _tip = MarkerOf(marked) with { Y = Math.Max(top, MarkerOf(marked).Y) + big };
        lines.Line(_tip with { Y = _tip.Y - big * 0.7f }, _tip, colour);
        _overlay.AddChild(Points([_tip], colour, 13, 0.96f, over: 3));
        if (Facing(marked) is null)
            return;
        _knob = foot + ahead * (width + big * 0.5f);
        lines.Line(foot, _knob.Value, colour);
        _overlay.AddChild(Points([_knob.Value], colour, 13, 0.96f, over: 3));
    }

    private static Aabb? BoxOf(GeometryInstance3D[] meshes)
    {
        Aabb? all = null;
        foreach (var mesh in meshes.Where(m => IsInstanceValid(m) && m.IsInsideTree()))
        {
            var box = mesh.GlobalTransform * mesh.GetAabb();
            all = all is { } a ? a.Merge(box) : box;
        }
        return all;
    }
}
