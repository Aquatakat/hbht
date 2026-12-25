using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// A composed shot's place from outside, at the playhead (docs/systems/editor.md#the-shot-from-outside): the cast where they are, the camera with what it sees and the way it goes, and its keys as handles to take hold of. It's
/// flown round as a cut-scene's stage is. It looks on the same place as the shot's own picture does, so it costs no second one.
/// </summary>
public sealed partial class ShotOutside : SubViewportContainer
{
    // As the stage's view and the map have them.
    private const float Slack = 6, Grasp = 14, Tall = 46;
    private const double Rests = 0.6;

    private static readonly Color CameraColour = new(1, 0.82f, 0.35f), Loose = new(0.3f, 0.95f, 0.4f), Wrong = new(1, 0.45f, 0.4f), KeyColour = new(0.55f, 0.76f, 1);

    private readonly SubViewport _viewport = new() { Msaa3D = Godot.Viewport.Msaa.Msaa4X, HandleInputLocally = false };
    private readonly Camera3D _camera = new()
    {
        Fov = ShotPlay.UsualFov, Near = 0.05f, Far = 2000,
        // Its own, as the place's has the shot's sky, which is only drawn for the shot.
        Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.125f, 0.133f, 0.165f) },
    };
    private readonly Orbit _orbit = new() { Yaw = 0.6f, Pitch = -0.6f, Near = 0.05f, Far = 2000 };
    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore };
    private ComposedView? _of;
    private ShotDiagram? _diagram;
    private ShotView _view;
    private int _tick;
    private (RecordId Id, ShotPlace Place)? _shown;
    private Vector2? _pressedAt;
    private bool _isTurning, _isPlaced;
    private Hold? _hold, _nudged;
    private double _sinceNudge;

    private sealed class Hold(ShotHandle held, Vector2 pressed, Vector2 offset, bool lifts)
    {
        public ShotHandle Held { get; } = held;
        public ShotKeyMove Move { get; } = new(held.At);
        public Vector2 Pressed { get; } = pressed;
        /// <summary>From where it is, as it's seen, to where it was taken hold of.</summary>
        public Vector2 Offset => offset;
        public bool Lifts => lifts;
        public bool IsMoving { get; set; }
        public Vector2 Last { get; set; } = pressed;
    }

    public ShotOutside()
    {
        (Stretch, ClipContents, FocusMode) = (true, true, FocusModeEnum.All);
        _viewport.PhysicsInterpolationMode = _camera.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _viewport.AddChild(_camera);
        AddChild(_viewport);
        _over.SetAnchorsPreset(LayoutPreset.FullRect);
        _over.Draw += DrawOver;
        AddChild(_over);
        _orbit.PointUnder = Under;
        FocusEntered += _over.QueueRedraw;
        FocusExited += () =>
        {
            FinishNudging();
            _over.QueueRedraw();
        };
    }

    public SubViewport Picture => _viewport;

    public Camera3D Camera => _camera;

    /// <summary>Whether it's a small picture in the corner of the other, which is only looked at, and a click brings it forward.</summary>
    public bool IsSmall
    {
        get;
        set
        {
            field = value;
            MouseDefaultCursorShape = value ? CursorShape.PointingHand : CursorShape.Arrow;
            _over.QueueRedraw();
        }
    }

    /// <summary>The tick of the key that's picked, or null.</summary>
    public int? Picked
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>What the shot's picture is framed to.</summary>
    public float Aspect { get; set; } = 4 / 3f;

    /// <summary>What one of the cast is called, by their key.</summary>
    public Func<string, string> NameOf { get; set; } = key => key;

    /// <summary>Whether the keys can be moved; where not, that's said.</summary>
    public Func<bool> CanChange { get; set; } = () => true;

    /// <summary>It was clicked while it was small.</summary>
    public event Action? Wanted;

    /// <summary>A key of the camera's was picked, or with null, none.</summary>
    public event Action<int?>? KeyPicked;

    /// <summary>A key is held somewhere else, in the map set, or with null, isn't any more.</summary>
    public event Action<int, System.Numerics.Vector3?>? Held;

    /// <summary>A key was put somewhere else.</summary>
    public event Action<int, System.Numerics.Vector3>? Moved;

    /// <summary>The view is another.</summary>
    public event Action? Flown;

    /// <summary>A key of the keyboard that it has no use for. Whether whoever listens had.</summary>
    public Func<InputEventKey, bool>? KeyPressed { get; set; }

    /// <summary>Whether a key's being moved.</summary>
    public bool IsMoving => _hold is { IsMoving: true } || _castHold is { IsMoving: true } || _effectHold is { IsMoving: true } || _nudged is not null || _castNudged is not null || _effectNudged is not null;

    /// <summary>Looks on a shot at a tick, or with null, on nothing.</summary>
    /// <param name="view">What its camera sees there.</param>
    public void Show(ComposedView? of, ShotDiagram? diagram, ShotView view, int tick)
    {
        if (_of != of)
        {
            _of = of;
            _viewport.World3D = of?.Viewport.FindWorld3D();
        }
        (_diagram, _view, _tick) = (diagram, view, tick);
        // Another shot is looked at from where the last was only if its camera's in sight from there.
        if (of is not null && _shown is var (id, place) && (!of.Play.Shot.Place.Equals(place) || of.Play.Shot.Id != id && (Seen(view.Eye) is not { } on || !new Rect2(Vector2.Zero, Size).HasPoint(new Vector2(on.X, on.Y)))))
            _isPlaced = false;
        if (of is not null)
            _shown = (of.Play.Shot.Id, of.Play.Shot.Place);
        if (!_isPlaced && of is not null && Size.X > 1)
            Frame();
        _over.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _of is null)
            return;
        Fly(delta);
        if ((_nudged is not null || _castNudged is not null || _effectNudged is not null) && (_sinceNudge += delta) > Rests)
            FinishNudging();
    }

    // ---- Looking about --------------------------------------------------------------------------------------------------------------

    // How far to turn, and how steeply to look, to see past what's in the way, the least first.
    private static readonly (float Yaw, float Pitch)[] Turns = [(0, 0), (0, -0.35f), (0.6f, 0), (-0.6f, 0), (1.2f, 0), (-1.2f, 0), (0.6f, -0.35f), (-0.6f, -0.35f), (1.9f, 0), (-1.9f, 0), (2.6f, 0), (-2.6f, 0), (3.14f, 0)];

    /// <summary>Has the camera, its keys and the cast in view, from behind it and over it, and round from there where that's behind something.</summary>
    public void Frame()
    {
        if (_of is null)
            return;
        var stage = _of.Play.Stage;
        var points = _of.Play.Cast.Where(a => a.IsThere).Select(a => a.AimAt(_tick).ToGodot()).Where(p => p.DistanceTo(_view.Eye.ToGodot()) < 40).ToList();
        points.Add(_view.Eye.ToGodot());
        points.AddRange(_diagram?.Handles.Select(h => h.At.ToGodot()) ?? []);
        var look = (_view.Aim - _view.Eye).ToGodot();
        points.Add(_view.Eye.ToGodot() + look.Normalized() * Math.Min(look.Length(), 4));
        var box = points.Aggregate(new Aabb(points[0], Vector3.Zero), (b, p) => b.Expand(p));
        var (yaw, pitch) = (Mathf.Atan2(-look.X, -look.Z) + 0.35f, -0.65f);
        var best = (Hidden: int.MaxValue, Yaw: yaw, Pitch: pitch);
        foreach (var turn in Turns)
        {
            (_orbit.Yaw, _orbit.Pitch) = (yaw + turn.Yaw, pitch + turn.Pitch);
            _orbit.Frame(_camera, box.GetCenter(), Math.Max(2.2f, box.Size.Length() / 2));
            var from = _camera.Position.ToNumerics();
            var hidden = points.Count(p => stage.HitFrom(from, p.ToNumerics() - from) is { } hit && hit < from.DistanceTo(p) - 0.4f);
            if (hidden < best.Hidden)
                best = (hidden, _orbit.Yaw, _orbit.Pitch);
            if (hidden == 0)
                break;
        }
        (_orbit.Yaw, _orbit.Pitch) = (best.Yaw, best.Pitch);
        _orbit.Apply(_camera);
        _isPlaced = true;
        Moves();
    }

    /// <summary>Looks from a place at another.</summary>
    public void LookFrom(Vector3 eye, Vector3 at)
    {
        var way = at - eye;
        if (way.LengthSquared() < 1e-6f)
            return;
        (_orbit.Target, _orbit.Distance) = (at, way.Length());
        (_orbit.Yaw, _orbit.Pitch) = (Mathf.Atan2(-way.X, -way.Z), Mathf.Clamp(Mathf.Asin(way.Y / way.Length()), -1.55f, 1.55f));
        _orbit.Apply(_camera);
        _isPlaced = true;
        Moves();
    }

    private void Moves()
    {
        _over.QueueRedraw();
        Flown?.Invoke();
    }

    private Vector3? Under(Vector2 point)
    {
        var (from, way) = (_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point));
        return _of?.Play.Stage.HitFrom(from.ToNumerics(), way.ToNumerics()) is { } far ? from + way * far : null;
    }

    private void Fly(double delta)
    {
        if (!HasFocus() || IsSmall || !GetWindow().HasFocus() || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            return;
        float Held(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
        var move = FreeFly.Direction(_camera.GlobalBasis, Held(Key.D) - Held(Key.A), Held(Key.E) - Held(Key.Q), Held(Key.S) - Held(Key.W));
        if (move == Vector3.Zero)
            return;
        _orbit.Fly(_camera, move.Normalized() * Mathf.Clamp(_orbit.Distance, 3, 200) * (Input.IsKeyPressed(Key.Shift) ? 3 : 1) * (float)delta);
        Moves();
    }

    // ---- The mouse and the keys -------------------------------------------------------------------------------------------------------

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } key)
        {
            if (key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E && !key.CtrlPressed || !IsSmall && TakeKey(key) || KeyPressed?.Invoke(key) == true)
                AcceptEvent();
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
        if (TakeMouse(e))
        {
            AcceptEvent();
            return;
        }
        if (!_orbit.Handle(e, _camera))
            return;
        Moves();
        AcceptEvent();
    }

    private ShotHandle? PickedHandle => Picked is { } tick ? _diagram?.Handles.FirstOrDefault(h => h.Tick == tick) : null;

    private System.Numerics.Vector2? Seen(System.Numerics.Vector3 at) => _camera.IsPositionBehind(at.ToGodot()) ? null : _camera.UnprojectPosition(at.ToGodot()) is var on ? new System.Numerics.Vector2(on.X, on.Y) : null;

    private ShotHandle? HandleAt(Vector2 point) => _diagram?.At(new System.Numerics.Vector2(point.X, point.Y), Seen, Picked, _tick);

    /// <summary>The dot over the key that's picked, which raises it.</summary>
    private Vector2? Tip => PickedHandle is { } held && Seen(PlaceOf(held)) is { } on ? new Vector2(on.X, on.Y - Tall) : null;

    private Hold? Live => _hold is { IsMoving: true } ? _hold : _nudged;

    /// <summary>Where a key is, or while it's moved, where to.</summary>
    private System.Numerics.Vector3 PlaceOf(ShotHandle handle) => Live is { } live && live.Held.Tick == handle.Tick ? live.Move.At : handle.At;

    private bool TakeMouse(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
                FinishNudging();
                (_pressedAt, _isTurning) = (press.Position, false);
                if (TakeEffect(press.Position) || TakeMark(press.Position))
                    return true;
                // As on the map, only what's picked already is dragged.
                if (PickedHandle is not { } held)
                    return true;
                var lifts = Tip is { } tip && tip.DistanceTo(press.Position) < Grasp;
                if (!lifts && HandleAt(press.Position)?.Tick != held.Tick || !CanChange())
                    return true;
                var on = Seen(held.At)!.Value;
                _hold = new Hold(held, press.Position, press.Position - new Vector2(on.X, on.Y), lifts);
                return true;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Left) != 0:
                if (_castHold is { } mark)
                {
                    DragMark(mark, motion);
                    return true;
                }
                if (_effectHold is { } effect)
                {
                    DragEffect(effect, motion.Position);
                    return true;
                }
                if (_hold is { } hold)
                {
                    Drag(hold, motion.Position);
                    return true;
                }
                if (_pressedAt is not { } pressed || !_isTurning && motion.Position.DistanceTo(pressed) < Slack)
                    return true;
                _isTurning = true;
                return false;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release:
                var (wasPressed, wasTurning, let) = (_pressedAt is not null, _isTurning, _hold);
                var (letMark, letEffect) = (_castHold, _effectHold);
                (_pressedAt, _isTurning, _hold, _castHold, _effectHold) = (null, false, null, null, null);
                if (letMark is { IsMoving: true })
                    LetGo(letMark);
                else if (letEffect is { IsMoving: true })
                    LetGo(letEffect);
                else if (let is { IsMoving: true })
                    LetGo(let);
                else if (wasPressed && !wasTurning && !PickEffect(release.Position) && !PickCast(release.Position, release.ShiftPressed || release.CtrlPressed))
                    KeyPicked?.Invoke(HandleAt(release.Position)?.Tick);
                return true;
            default:
                return false;
        }
    }

    private void Drag(Hold hold, Vector2 point)
    {
        if (!hold.IsMoving)
        {
            if (point.DistanceTo(hold.Pressed) < Slack)
                return;
            hold.IsMoving = true;
        }
        if (hold.Lifts || Input.IsKeyPressed(Key.Z))
        {
            hold.Move.Lift((hold.Last.Y - point.Y) * PerPixel(hold.Move.At.ToGodot()));
        }
        else
        {
            var seen = point - hold.Offset;
            hold.Move.Point(_camera.ProjectRayOrigin(seen).ToNumerics(), _camera.ProjectRayNormal(seen).ToNumerics());
        }
        hold.Last = point;
        Held?.Invoke(hold.Held.Tick, hold.Move.At);
    }

    /// <summary>How much higher somewhere is for each pixel it's further up.</summary>
    private float PerPixel(Vector3 at)
    {
        var deep = (at - _camera.GlobalPosition).Dot(-_camera.GlobalBasis.Z);
        return 2 * Mathf.Max(0.1f, deep) * Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) / Math.Max(1, Size.Y) / Math.Max(0.35f, Mathf.Cos(_orbit.Pitch));
    }

    private void LetGo(Hold hold)
    {
        if (hold.Move.HasMoved)
            Moved?.Invoke(hold.Held.Tick, hold.Move.At);
        else
            Held?.Invoke(hold.Held.Tick, null);
        _over.QueueRedraw();
    }

    /// <summary>Lets go of what's held, leaving it where it was.</summary>
    public void PutBack()
    {
        var held = Live;
        (_hold, _nudged, _pressedAt) = (null, null, null);
        if (held is not null)
            Held?.Invoke(held.Held.Tick, null);
        PutMarkBack();
        PutEffectBack();
    }

    private bool TakeKey(InputEventKey key)
    {
        if (_hold is { IsMoving: true } || _castHold is { IsMoving: true } || _effectHold is { IsMoving: true })
        {
            // Nothing else while something's held, such as undoing the step before.
            if (key.Keycode == Key.Escape)
                PutBack();
            return true;
        }
        if (key.CtrlPressed || key.AltPressed)
        {
            FinishNudging();
            return false;
        }
        if (key.Keycode == Key.C && !key.Echo)
        {
            LookFrom(_view.Eye.ToGodot(), _view.Aim.ToGodot());
            return true;
        }
        if (_castNudged is not null && key.Keycode == Key.Escape)
            return PutMarkBack();
        if (_effectNudged is not null && key.Keycode == Key.Escape)
            return PutEffectBack();
        if (TakeEffectKey(key))
            return true;
        if (TakeCastKey(key))
            return true;
        if (PickedHandle is not { } held)
            return false;
        var by = key.ShiftPressed ? 1 : 0.1f;
        var way = (-_camera.GlobalBasis.Z).ToNumerics();
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_nudged is not null)
                    PutBack();
                else
                    KeyPicked?.Invoke(null);
                return true;
            case Key.Pageup or Key.Pagedown:
                return Nudge(held, m => m.Lift(key.Keycode == Key.Pageup ? by : -by));
            case Key.Left or Key.Right:
                return Nudge(held, m => m.Across(way, key.Keycode == Key.Right ? by : -by, 0));
            case Key.Up or Key.Down:
                return Nudge(held, m => m.Across(way, 0, key.Keycode == Key.Up ? by : -by));
            default:
                return false;
        }
    }

    /// <summary>Moves the key that's picked a little, as one step with the nudges before it, once the keys have rested.</summary>
    private bool Nudge(ShotHandle held, Action<ShotKeyMove> nudge)
    {
        if (!CanChange())
            return true;
        _nudged ??= new Hold(held, default, default, false) { IsMoving = true };
        nudge(_nudged.Move);
        _sinceNudge = 0;
        Held?.Invoke(held.Tick, _nudged.Move.At);
        return true;
    }

    /// <summary>Has done what the keys have, as before anything that goes by what the records are.</summary>
    public void FinishNudging()
    {
        if (_castNudged is { } mark)
        {
            _castNudged = null;
            LetGo(mark);
        }
        if (_effectNudged is { } effect)
        {
            _effectNudged = null;
            LetGo(effect);
        }
        if (_nudged is not { } nudged)
            return;
        _nudged = null;
        LetGo(nudged);
    }

    /// <summary>Where a key's handle is on the screen, or the dot over the one that's picked, for whoever drives the editor.</summary>
    internal Vector2? ScreenOf(int? tick) => (tick is null ? Tip : _diagram?.Handles.FirstOrDefault(h => h.Tick == tick) is { } handle && Seen(handle.At) is { } on ? new Vector2(on.X, on.Y) : null) is { } at ? GlobalPosition + at : null;

    // ---- What's drawn over it ---------------------------------------------------------------------------------------------------------

    private void DrawOver()
    {
        if (_of is null || _diagram is not { } diagram)
            return;
        var over = new OverPlace(_over, _camera);
        var small = IsSmall;
        foreach (var way in diagram.Ways)
        {
            for (var i = 1; i < way.Count; i++)
                over.Line(way[i - 1].ToGodot(), way[i].ToGodot(), CameraColour with { A = 0.8f }, small ? 1.5f : 2.5f);
        }
        var (eye, aim) = (_view.Eye.ToGodot(), _view.Aim.ToGodot());
        // Seen through itself it's the view's own edges.
        if (small || eye.DistanceTo(_camera.GlobalPosition) > 0.3f)
        {
            over.Sight(eye, OverPlace.Turned(eye, aim, _view.Roll), _view.Fov, Aspect, Mathf.Clamp(eye.DistanceTo(aim), 0.8f, 6), CameraColour with { A = 0.75f }, 1.5f);
            over.Line(eye, aim, CameraColour with { A = 0.4f }, 1);
            over.Dot(eye, small ? 3.5f : 6, CameraColour);
            if (eye.DistanceTo(aim) < 60)
                over.Dot(aim, small ? 2 : 3.5f, CameraColour);
        }
        foreach (var handle in diagram.Handles.OrderBy(h => h.Tick == Picked))
        {
            var place = PlaceOf(handle).ToGodot();
            var isPicked = handle.Tick == Picked;
            var colour = handle.Fault != ShotKeyFault.None ? Wrong : isPicked ? Loose : KeyColour;
            if (small)
            {
                over.Dot(place, 2.5f, colour);
                continue;
            }
            // How high it is, as that can't be seen of what's in the air.
            if (isPicked && _of.Play.Stage.HitFrom(place.ToNumerics(), -System.Numerics.Vector3.UnitY) is { } under)
            {
                over.Line(place, place + Vector3.Down * under, colour with { A = 0.6f }, 1.5f);
                over.Ring(place + Vector3.Down * (under - 0.02f), 0.2f, colour with { A = 0.6f }, 1.5f);
            }
            if (over.Seen(place) is not { } on || !new Rect2(Vector2.Zero, Size).Grow(20).HasPoint(on))
                continue;
            DrawKey(on, handle.Way, colour);
            over.Say(on + new Vector2(11, 4), CinematicTimeline.Seconds(handle.Tick), colour, isPicked ? 14 : 12);
            if (isPicked && Tip is { } tip)
            {
                _over.DrawLine(tip, tip + new Vector2(0, Tall - 8), colour, 2, true);
                _over.DrawCircle(tip, 6.5f, OverPlace.Shadow);
                _over.DrawCircle(tip, 5, colour);
            }
        }
        DrawEffects(over);
        DrawCast(over, diagram);
        if (small)
            return;
        foreach (var actor in _of.Play.Cast.Where(a => a.IsThere))
        {
            var name = NameOf(actor.Key);
            if (over.Seen(actor.AimAt(_tick).ToGodot() + new Vector3(0, 0.3f, 0)) is { } head)
                over.Say(head - new Vector2(GetThemeDefaultFont().GetStringSize(name, fontSize: 13).X / 2, 0), name, _chosen.Contains(actor.Key) ? CastColour : Colors.White, 13);
        }
        if (HasFocus())
            OverPlace.Cross(_over, Size / 2, CameraColour with { A = 0.5f });
    }

    /// <summary>A key's mark: a diamond, a square for a cut, and a triangle for one that's come to steadily, as in its lane.</summary>
    private void DrawKey(Vector2 on, ShotKeyWay way, Color colour)
    {
        _over.DrawColoredPolygon(TimelineCanvas.KeyShape(on, way, 8.5f), OverPlace.Shadow);
        _over.DrawColoredPolygon(TimelineCanvas.KeyShape(on, way, 6), colour);
    }
}

internal static class PlaceExtensions
{
    public static float DistanceTo(this System.Numerics.Vector3 from, Vector3 to) => System.Numerics.Vector3.Distance(from, to.ToNumerics());
}
