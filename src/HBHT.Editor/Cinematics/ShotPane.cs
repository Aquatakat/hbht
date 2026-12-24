using HBHT.Core.Cinematics;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The picture over a cinematic's timeline, and for a composed shot, its place from outside beside it, one large and the other small in its corner (docs/systems/editor.md#a-composed-shots-camera). A composed shot's picture can
/// be let go of and flown (<see cref="ShotFlight"/>), to set its camera from. It shows and tells of what's done to it; <see cref="TimelineView"/> does it.
/// </summary>
public sealed partial class ShotPane : Control
{
    // How much of the width and height the small one has.
    private const float Small = 0.34f;

    // One frame in so many is the small picture's, where the place has what's flat, which can face only one of them at a time.
    private const int Shares = 4;

    private static readonly Color CameraColour = new(1, 0.82f, 0.35f);

    private readonly Control _through = new() { MouseFilter = MouseFilterEnum.Stop, FocusMode = FocusModeEnum.All, ClipContents = true };
    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Panel _edge = new() { MouseFilter = MouseFilterEnum.Ignore };
    private CinematicScreen? _screen;
    private ComposedView? _of;
    // How far the mouse goes before a press turns the view.
    private const float Slack = 4;

    private bool _isOutside, _isTurning;
    private float _moved;
    private int _tick, _frame;

    public ShotPane()
    {
        (ClipContents, MouseFilter) = (true, MouseFilterEnum.Ignore);
        AddChild(_through);
        AddChild(Outside);
        _edge.AddThemeStyleboxOverride("panel", new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(0, 0, 0, 0.8f), BorderWidthBottom = 2, BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2 });
        AddChild(_edge);
        _over.SetAnchorsPreset(LayoutPreset.FullRect);
        _over.Draw += DrawOver;
        _through.AddChild(_over);
        _through.GuiInput += OnThrough;
        _through.FocusEntered += _over.QueueRedraw;
        _through.FocusExited += _over.QueueRedraw;
        Outside.Wanted += Swap;
        Resized += Arrange;
        // After what's in the picture, which turns what's flat to its own camera.
        ProcessPriority = 10;
        Arrange();
    }

    /// <summary>The shot from outside.</summary>
    public ShotOutside Outside { get; } = new();

    /// <summary>The picture's view as it's flown, or null while it's the shot's own camera's.</summary>
    public ShotFlight? Flight { get; private set; }

    /// <summary>Whether the view from outside is the large one.</summary>
    public bool IsOutside => _isOutside && _of is not null;

    /// <summary>The view is another, by hand.</summary>
    public event Action? Flown;

    /// <summary>The two views have changed places.</summary>
    public event Action? Swapped;

    /// <summary>One of the cast was clicked in the picture, and whether they're to be chosen with whoever is already.</summary>
    public event Action<string, bool>? PersonPicked;

    /// <summary>Where on the ground whoever's chosen would be sent, in the map set, or null for nowhere.</summary>
    public System.Numerics.Vector3? Spot
    {
        get;
        set
        {
            if (field == value)
                return;
            field = Outside.Spot = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>A key of the keyboard that it has no use for. Whether whoever listens had.</summary>
    public Func<InputEventKey, bool>? KeyPressed { get; set; }

    /// <summary>What setting the camera from the view would have it aimed at.</summary>
    public ShotAimed Aimed
    {
        get;
        set
        {
            field = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>Has a screen for its picture. The last is freed.</summary>
    public void Use(CinematicScreen screen)
    {
        _screen?.QueueFree();
        (_screen, _of) = (screen, null);
        Outside.Show(null, null, default, 0);
        screen.SetAnchorsPreset(LayoutPreset.FullRect);
        _through.AddChild(screen);
        _through.MoveChild(screen, 0);
        Arrange();
    }

    /// <summary>What's shown now: a composed shot at a tick, or with null, nothing that has a camera to set.</summary>
    public void Show(ComposedView? of, ShotDiagram? diagram, ShotView view, int tick)
    {
        var isOther = _of is null != of is null;
        if (_of != of && _of is not null && IsInstanceValid(_of))
            Leave(_of);
        (_of, _tick) = (of, tick);
        if (isOther)
            Arrange();
        Outside.Aspect = _screen?.Aspect ?? Outside.Aspect;
        Outside.Show(of, diagram, view, tick);
        _over.QueueRedraw();
    }

    // Its picture is drawn each frame again, and what's flat in it is its own camera's.
    private static void Leave(ComposedView view)
    {
        view.Onlooker = null;
        view.Viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible;
    }

    /// <summary>What setting the camera now would set it to, which is the large view, on a tick of a shot.</summary>
    public ShotView? ViewOf(ShotPlay play, int tick)
    {
        if (!_isOutside)
            return Flight?.View ?? play.ViewAt(tick);
        var eye = Outside.Camera.GlobalPosition;
        return new ShotView(eye.ToNumerics(), (eye - Outside.Camera.GlobalBasis.Z * 10).ToNumerics(), Outside.Camera.Fov, 0);
    }

    /// <summary>Has the picture go back to the shot's own camera.</summary>
    /// <param name="isTold">Whether whoever listens is to show it again, which whoever is showing it does anyway.</param>
    public void Return(bool isTold = true)
    {
        _isTurning = false;
        if (Flight is null)
            return;
        Flight = null;
        if (isTold)
            Flown?.Invoke();
    }

    /// <summary>Has the picture be flown from where the camera is, if it isn't already.</summary>
    public ShotFlight? LetGo() => _of is null ? null : Flight ??= new ShotFlight(_of.Play.ViewAt(_tick));

    /// <summary>Has the picture be flown from a view, for whoever drives the editor.</summary>
    internal void FlyFrom(ShotView view)
    {
        Flight = new ShotFlight(view);
        Flown?.Invoke();
    }

    /// <summary>Does something to the picture's view.</summary>
    public void Fly(Action<ShotFlight> by)
    {
        if (LetGo() is not { } flight)
            return;
        by(flight);
        Flown?.Invoke();
    }

    /// <summary>The keys are the large view's.</summary>
    public void Take() => (IsOutside ? Outside : _through).GrabFocus();

    /// <summary>Whether the keys are either view's.</summary>
    public bool HasKeys => _through.HasFocus() || Outside.HasFocus();

    public void Swap()
    {
        if (_of is null)
            return;
        var had = HasKeys;
        _isOutside = !_isOutside;
        Arrange();
        if (had)
            Take();
        Swapped?.Invoke();
    }

    private void Arrange()
    {
        var (big, small) = IsOutside ? ((Control)Outside, _through) : (_through, Outside);
        (big.Position, big.Size) = (Vector2.Zero, Size);
        var size = (Size * Small).Round();
        (small.Position, small.Size) = (new Vector2(Size.X - size.X - 6, 6), size);
        (_edge.Position, _edge.Size) = (small.Position - Vector2.One, size + new Vector2(2, 2));
        big.Visible = true;
        small.Visible = _edge.Visible = _of is not null;
        MoveChild(small, 1);
        MoveChild(_edge, 2);
        Outside.IsSmall = !IsOutside;
        _through.MouseDefaultCursorShape = IsOutside ? CursorShape.PointingHand : CursorShape.Arrow;
        _over.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || _of is not { } of || !IsInstanceValid(of))
            return;
        Share(of);
        if (IsOutside || !_through.HasFocus() || !GetWindow().HasFocus() || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            return;
        static float Held(Key key) => Input.IsKeyPressed(key) ? 1 : 0;
        var held = new ShotFlying(Held(Key.D) - Held(Key.A), Held(Key.E) - Held(Key.Q), Held(Key.W) - Held(Key.S), Held(Key.L) - Held(Key.J), Held(Key.I) - Held(Key.K), Held(Key.X) - Held(Key.Z), Held(Key.T) - Held(Key.R), Input.IsKeyPressed(Key.Shift));
        if (!held.IsStill)
            Fly(f => f.Step(held, (float)Math.Min(delta, 0.1)));
    }

    /// <summary>
    /// Has both views drawn. They look on one place, where what's flat, as many trees are, is turned to whoever looks, and it can be turned to only one of them in a frame; so where there's any, the small one has a frame in a
    /// few to itself.
    /// </summary>
    private void Share(ComposedView of)
    {
        var (mine, other) = IsOutside ? (Outside.Picture, of.Viewport) : (of.Viewport, Outside.Picture);
        var isSmalls = of.World.HasFlat && ++_frame % Shares == 0;
        of.Onlooker = IsOutside != isSmalls ? Outside.Camera : null;
        if (of.World.HasFlat)
            of.Face();
        mine.RenderTargetUpdateMode = isSmalls ? SubViewport.UpdateMode.Disabled : SubViewport.UpdateMode.WhenVisible;
        other.RenderTargetUpdateMode = !of.World.HasFlat || isSmalls ? SubViewport.UpdateMode.WhenVisible : SubViewport.UpdateMode.Disabled;
    }

    // ---- Flying the picture -----------------------------------------------------------------------------------------------------------

    /// <summary>Where a point of this pane is in the shot's own picture, which has black about it.</summary>
    private Vector2 InPicture(Vector2 point) => _through.GlobalPosition + point - _of!.GlobalPosition;

    private void OnThrough(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } key)
        {
            var isFlying = !IsOutside && _of is not null && !key.CtrlPressed && !key.AltPressed;
            if (isFlying && key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E or Key.I or Key.J or Key.K or Key.L or Key.Z or Key.X or Key.R or Key.T)
                _through.AcceptEvent();
            else if (isFlying && Flight is not null && key.Keycode is Key.C or Key.Escape)
            {
                Return();
                _through.AcceptEvent();
            }
            else if (KeyPressed?.Invoke(key) == true)
                _through.AcceptEvent();
            return;
        }
        if (_of is null)
            return;
        if (IsOutside)
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Swap();
                _through.AcceptEvent();
            }
            return;
        }
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, DoubleClick: true, ButtonIndex: MouseButton.Left } twice:
                // To look someone in the eyes is to have the camera aim at them.
                if (WhoIsAt(_of, _of.Camera, _tick, InPicture(twice.Position)) is { } who)
                    Fly(f => f.LookAt(who.AimAt(_tick)));
                _isTurning = false;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle } press:
                // A click that turns nothing is on whoever's there.
                if (press is { Pressed: false, ButtonIndex: MouseButton.Left } && _isTurning && _moved < Slack && WhoIsAt(_of, _of.Camera, _tick, InPicture(press.Position)) is { } person)
                    PersonPicked?.Invoke(person.Key, press.ShiftPressed || press.CtrlPressed);
                (_isTurning, _moved) = (press.Pressed, 0);
                break;
            case InputEventMouseMotion motion when _isTurning && motion.ButtonMask != 0:
                var (x, y) = (motion.Relative.X, motion.Relative.Y);
                // Not till it's gone far enough to be meant.
                if ((_moved += motion.Relative.Length()) < Slack)
                    break;
                Fly(f =>
                {
                    if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
                        f.Pan(x, y);
                    else if (motion.CtrlPressed)
                        f.Look(x, y);
                    else
                        f.Orbit(x, y);
                });
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                var isUp = wheel.ButtonIndex == MouseButton.WheelUp;
                Fly(f =>
                {
                    if (wheel.CtrlPressed)
                        f.Widen(isUp ? -0.5f : 0.5f);
                    else if (wheel.ShiftPressed)
                        f.Lean(isUp ? -1 : 1);
                    else
                    {
                        var ray = _of.Camera.ProjectRayNormal(InPicture(wheel.Position)).ToNumerics();
                        f.Dolly(ray, _of.Play.Stage.HitFrom(f.View.Eye, ray), isUp ? 0.2f : -0.25f);
                    }
                });
                break;
            default:
                return;
        }
        _through.AcceptEvent();
    }

    /// <summary>Whether someone's to be seen well in the large view: all of them in it, not from far, and behind nothing.</summary>
    public bool IsInSight(string who)
    {
        if (_of is not { } of || of.Play.Cast.FirstOrDefault(a => a.Key == who) is not { IsThere: true } actor)
            return false;
        var (camera, size) = IsOutside ? (Outside.Camera, Outside.Size) : (of.Camera, of.Size);
        var (feet, eyes) = (actor.At(_tick).Feet, actor.AimAt(_tick));
        var frame = new Rect2(Vector2.Zero, size);
        foreach (var at in new[] { feet, eyes })
        {
            if (camera.IsPositionBehind(at.ToGodot()) || !frame.HasPoint(camera.UnprojectPosition(at.ToGodot())))
                return false;
        }
        var eye = camera.GlobalPosition.ToNumerics();
        var chest = System.Numerics.Vector3.Lerp(feet, eyes, 0.7f);
        return camera.UnprojectPosition(feet.ToGodot()).DistanceTo(camera.UnprojectPosition(eyes.ToGodot())) > size.Y * 0.2f && !(of.Play.Stage.HitFrom(eye, chest - eye) < System.Numerics.Vector3.Distance(eye, chest) - 0.2f);
    }

    /// <summary>The one of a shot's cast who's at a point of a view, the nearest of several, or null.</summary>
    internal static ShotActor? WhoIsAt(ComposedView of, Camera3D camera, int tick, Vector2 point)
    {
        return of.Play.Cast.Where(a => a.IsThere).Select(a =>
        {
            var (feet, eyes) = (a.At(tick).Feet.ToGodot(), a.AimAt(tick).ToGodot());
            if (camera.IsPositionBehind(feet) || camera.IsPositionBehind(eyes))
                return (Actor: a, IsAt: false, Far: 0f);
            var (foot, head) = (camera.UnprojectPosition(feet), camera.UnprojectPosition(eyes));
            head += (head - foot) * 0.1f;
            return (Actor: a, IsAt: Geometry2D.GetClosestPointToSegment(point, foot, head).DistanceTo(point) < Math.Max(10, foot.DistanceTo(head) * 0.2f), Far: camera.GlobalPosition.DistanceTo(feet));
        }).Where(a => a.IsAt).OrderBy(a => a.Far).Select(a => a.Actor).FirstOrDefault();
    }

    // ---- What's over it ------------------------------------------------------------------------------------------------------------------

    /// <summary>While the picture's flown: its middle, whom it would be aimed at, and the shot's edges where aiming at them turns it a little from the view.</summary>
    private void DrawOver()
    {
        if (_of is not { } of || !IsInstanceValid(of) || IsOutside || Flight is null)
            return;
        var frame = new Rect2(of.GlobalPosition - _through.GlobalPosition, of.Size);
        var camera = of.Camera;
        if (Spot is { } spot)
        {
            _over.DrawSetTransform(frame.Position);
            new OverPlace(_over, camera).Ring(spot.ToGodot() + Vector3.Up * 0.02f, 0.3f, ShotOutside.CastColour, 2);
            _over.DrawSetTransform(Vector2.Zero);
        }
        _over.DrawRect(frame.Grow(-1), CameraColour, false, 2);
        OverPlace.Cross(_over, frame.GetCenter(), CameraColour with { A = 0.9f });
        if (Aimed.Who is null || camera.IsPositionBehind(Aimed.At.ToGodot()))
            return;
        var at = frame.Position + camera.UnprojectPosition(Aimed.At.ToGodot());
        _over.DrawArc(at, 9, 0, Mathf.Tau, 24, CameraColour, 2, true);
        if (at.DistanceTo(frame.GetCenter()) < 4)
            return;
        var view = Flight.View;
        var turned = OverPlace.Turned(view.Eye.ToGodot(), Aimed.At.ToGodot(), view.Roll);
        var high = Mathf.Tan(Mathf.DegToRad(view.Fov / 2));
        var wide = high * of.Size.X / Math.Max(1, of.Size.Y);
        var corners = new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) }.Select(c => view.Eye.ToGodot() - turned.Z + turned.X * wide * c.X + turned.Y * high * c.Y).ToList();
        if (corners.Exists(camera.IsPositionBehind))
            return;
        for (var i = 0; i < 4; i++)
            _over.DrawLine(frame.Position + camera.UnprojectPosition(corners[i]), frame.Position + camera.UnprojectPosition(corners[(i + 1) % 4]), CameraColour with { A = 0.7f }, 2, true);
    }

    /// <summary>Where one of the cast is in the large view on the screen, for whoever drives the editor.</summary>
    internal Vector2? ScreenOf(string who)
    {
        if (_of?.Play.Cast.FirstOrDefault(a => a.Key == who) is not { IsThere: true } actor)
            return null;
        var at = actor.At(_tick).Feet.ToGodot().Lerp(actor.AimAt(_tick).ToGodot(), 0.6f);
        return IsOutside ? Outside.GlobalPosition + Outside.Camera.UnprojectPosition(at) : _of.GlobalPosition + _of.Camera.UnprojectPosition(at);
    }

    /// <summary>Where the middle of the shot's picture is on the screen, for whoever drives the editor.</summary>
    internal Vector2 Middle => _of is { } of && !IsOutside ? of.GlobalPosition + of.Size / 2 : Outside.GlobalPosition + Outside.Size / 2;
}
