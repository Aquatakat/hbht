using HBHT.Core.Movement;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

// What's done to the scene by hand from outside (docs/systems/editor.md#changing-it-there): the shot that the view would be, and people and marks taken hold of. As on the map, a drag moves only what's
// picked already, only what's drawn moves till it's let go, and what's done then is whoever listens'.
public partial class StageOutside
{
    // As the map has them (MapSetView).
    private const float Slack = 6, Grasp = 14;
    private const double Rests = 0.6;

    private static readonly Color Loose = new(0.3f, 0.95f, 0.4f), Locked = new(1, 0.72f, 0.2f), Wrong = new(1, 0.36f, 0.3f);

    private sealed class Hold(StageHandle held, MapDrag drag, Vector2 pressed, Vector2 offset, bool lifts)
    {
        public StageHandle Held => held;
        public MapDrag Drag => drag;
        public Vector2 Pressed { get; } = pressed;
        /// <summary>From where it stands, as it's seen, to where it was taken hold of.</summary>
        public Vector2 Offset => offset;
        /// <summary>By the dot over it.</summary>
        public bool Lifts => lifts;
        public bool IsMoving { get; set; }
        public Vector2 Last { get; set; } = pressed;
        public Vector3 By => (drag.Places[0] - held.At).ToGodot();
    }

    private StageHandles? _tools;
    // What's picked, by whose place in the film or by the script's number for the mark, as what it is is another once anything's changed.
    private (int? Actor, int? Mark)? _picked;
    private StageHandle? _handle;
    // Marks that aren't the mod's, which the author said to move.
    private readonly HashSet<RecordId> _taken = [];
    private Hold? _hold, _nudged;
    private double _sinceNudge;
    // What's been let go of, which stays where it was put till the scene has been played with it there.
    private (Hold Of, StageFilm? Film)? _left;
    private Vector2? _pressedAt;
    private bool _isTurning;
    private string? _whyStill;

    /// <summary>Something was moved by hand, and where to.</summary>
    public event Action<StageHandle, System.Numerics.Vector3>? Moved;

    /// <summary>Something to say along the bottom of the window.</summary>
    public event Action<string>? Said;

    /// <summary>What the view would do to the line, and what's to be said of what's picked or held, with its colour where it's not the usual, for under the picture: over it they'd lie on whoever is being moved.</summary>
    public event Action<string, string, Color?>? Told;

    /// <summary>The ground of the stage's map set, for what's dragged over it.</summary>
    public Func<MapGround?> Ground { get; set; } = () => null;

    /// <summary>Why nothing can be changed, in words, or null where it can be.</summary>
    public string? WhyNot { get; set; }

    /// <summary>What can be done to the line that's shown, or null while there's nothing to do it to, as while it's played.</summary>
    public StageHandles? Tools
    {
        get => _tools;
        set
        {
            if (_tools == value)
                return;
            // What it was held by isn't there any more.
            PutBack();
            if (_tools is not null && value is not null && _tools.Key != value.Key && _picked is { Mark: not null })
                _picked = null;
            _tools = value;
            Resolve();
            _over.QueueRedraw();
        }
    }

    private void Resolve()
    {
        if (_tools is null)
            return;
        _handle = _picked switch { { Actor: { } actor } => _film is not null && actor < _film.Frames[_frame].Bodies.Length ? _tools.Actor(actor, _frame) : null, { Mark: { } mark } => _tools.Mark(mark), _ => null };
        if (_handle is null)
            _picked = null;
    }

    /// <summary>What the view would have the camera aimed at.</summary>
    /// <param name="spot">Whether it's to be the spot, whoever is there.</param>
    public ShotAim Aim(bool spot = false)
    {
        var (from, way) = (_camera.GlobalPosition, -_camera.GlobalBasis.Z);
        return StageShot.Of(from.ToNumerics(), way.ToNumerics(), spot || _tools is null ? [] : _tools.Targets, Under(Size / 2) is { } hit ? from.DistanceTo(hit) : null);
    }

    /// <summary>What's under the middle of the view, on the ground or whatever else there is, or null for nothing.</summary>
    public Vector3? Middle => Under(Size / 2);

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
        _over.QueueRedraw();
    }

    /// <summary>Picks a mark, by the script's number for it.</summary>
    public void PickMark(int mark)
    {
        _picked = (null, mark);
        Resolve();
        _over.QueueRedraw();
    }

    /// <summary>Lets go of what was moved, where whoever was told of it left it as it was.</summary>
    public void PutBack()
    {
        (_hold, _nudged, _left) = (null, null, null);
        ShowLive();
    }

    /// <summary>Where something is on the screen, for whoever drives the editor: someone by name, a mark by its number, or the dot over what's picked.</summary>
    public Vector2? ScreenOf(string what)
    {
        if (what == "dot")
            return Tip is { } tip ? GlobalPosition + tip : null;
        if (_film is null)
            return null;
        Vector3? at = int.TryParse(what, out var mark) ? _diagram?.Marks.FirstOrDefault(m => m.Mark == mark)?.Position.ToGodot() : null;
        for (var i = 0; at is null && i < _film.Frames[_frame].Bodies.Length; i++)
        {
            if (RecordNames.Of(_catalog!, _film.Actors[i].Entity).Equals(what, StringComparison.OrdinalIgnoreCase))
                at = _film.Frames[_frame].Bodies[i].Position.ToGodot() + new Vector3(0, 0.6f, 0);
        }
        return at is { } there ? GlobalPosition + _camera.UnprojectPosition(there) : null;
    }

    /// <summary>The corner of the chunk that it's staged in.</summary>
    internal Vector3 Origin => _film!.Stage.Origin.ToGodot();

    /// <summary>Where a place of the stage's chunk is on the screen.</summary>
    public Vector2 ScreenOf(Vector3 local) => GlobalPosition + _camera.UnprojectPosition(Origin + local);

    // ---- The mouse -------------------------------------------------------------------------------------------------------------

    /// <summary>Whoever or whatever is under a point: a mark where it's right on its sign, then a body, as from far off people stand all over their marks' signs, and then a mark that's near enough.</summary>
    private (int? Actor, int? Mark)? At(Vector2 point)
    {
        if (_film is not { } film || _frame >= film.Frames.Count)
            return null;
        if (MarkAt(point, 5) is { } on)
            return (null, on.Mark);
        if (BodyAt(film, point) is { } body)
            return (body, null);
        return MarkAt(point) is { } mark ? (null, mark.Mark) : null;
    }

    private int? BodyAt(StageFilm film, Vector2 point)
    {
        var frame = film.Frames[_frame];
        (int Actor, float Far)? best = null;
        for (var i = 0; i < frame.Bodies.Length; i++)
        {
            var (feet, head) = BodyOf(film, frame, i);
            if (_camera.IsPositionBehind(feet) || _camera.IsPositionBehind(head))
                continue;
            var (a, b) = (_camera.UnprojectPosition(feet), _camera.UnprojectPosition(head));
            var wide = Math.Max(8, a.DistanceTo(b) * 0.2f);
            var far = _camera.GlobalPosition.DistanceTo(feet);
            if (Geometry2D.GetClosestPointToSegment(point, a, b).DistanceTo(point) < wide && (best is null || far < best.Value.Far))
                best = (i, far);
        }
        return best?.Actor;
    }

    private static (Vector3 Feet, Vector3 Head) BodyOf(StageFilm film, StageFrame frame, int actor)
    {
        var (who, feet) = (film.Actors[actor], frame.Bodies[actor].Position.ToGodot() - new Vector3(0, film.Actors[actor].Radius, 0));
        return (feet, feet + new Vector3(0, who.Look.Height * who.Look.Scale, 0));
    }

    /// <summary>Why what's picked can't be moved as it is, or null where it can.</summary>
    private string? WhyStill(StageHandle held) => WhyNot ?? (_tools!.IsLocked(held) && !_taken.Contains(held.Point)
        ? $"{(held.Actor is null ? held.Name : $"The mark that {held.Name} is at")} isn't this mod's: press M to have the mod move it." : null);

    /// <summary>The dot over what's picked, which lifts it, on the screen. None for what only people go by.</summary>
    private Vector2? Tip
    {
        get
        {
            if (_handle is not { Stands: false } held || _camera.IsPositionBehind(held.At.ToGodot()))
                return null;
            return _camera.UnprojectPosition(held.At.ToGodot() + By(held.Point)) - new Vector2(0, 46);
        }
    }

    /// <summary>What an event of the mouse does to what's on the stage. Whether it's done with.</summary>
    private bool TakeMouse(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
                FinishNudging();
                (_pressedAt, _isTurning, _whyStill) = (press.Position, false, null);
                if (press.DoubleClick && _film is { } seen && _frame < seen.Frames.Count && BodyAt(seen, press.Position) is { } actor)
                {
                    // To look someone in the eyes is to have the camera aim at them.
                    _pressedAt = null;
                    LookFrom(_camera.GlobalPosition, seen.EyesOf(actor, _frame).ToGodot());
                    return true;
                }
                if (_handle is not { } held || _tools is null)
                    return true;
                var lifts = Tip is { } tip && tip.DistanceTo(press.Position) < Grasp;
                if (!lifts && (At(press.Position) is not { } at || at != _picked))
                    return true;
                if (WhyStill(held) is { } why)
                    _whyStill = why;
                else
                    _hold = Begin(held, press.Position, lifts);
                return true;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Left) != 0:
                if (_hold is { } hold)
                {
                    Drag(hold, motion.Position);
                    return true;
                }
                if (_pressedAt is not { } pressed || !_isTurning && motion.Position.DistanceTo(pressed) < Slack)
                    return true;
                if (!_isTurning && _whyStill is { } still)
                    Said?.Invoke(still);
                _isTurning = true;
                return false;
            case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release:
                var (wasPressed, wasTurning, let) = (_pressedAt is not null, _isTurning, _hold);
                (_pressedAt, _isTurning, _hold) = (null, false, null);
                if (let is { IsMoving: true })
                    LetGo(let);
                else if (wasPressed && !wasTurning)
                    Pick(At(release.Position));
                return true;
            default:
                return false;
        }
    }

    private void Pick((int? Actor, int? Mark)? what)
    {
        _picked = what;
        Resolve();
        if (what is { Actor: { } actor } && _handle is null && _tools is not null)
            Said?.Invoke($"{RecordNames.Of(_catalog!, _film!.Actors[actor].Entity)} is there by no mark that can be moved.");
        _over.QueueRedraw();
    }

    private Hold? Begin(StageHandle held, Vector2 at, bool lifts)
    {
        if (Ground() is not { } ground)
            return null;
        var drag = _tools!.Drag(ground, held);
        return new Hold(held, drag, at, at - _camera.UnprojectPosition(drag.Foot.ToGodot()), lifts);
    }

    private void Drag(Hold hold, Vector2 point)
    {
        if (!hold.IsMoving)
        {
            if (point.DistanceTo(hold.Pressed) < Slack)
                return;
            hold.IsMoving = true;
        }
        if (hold.Lifts || !hold.Held.Stands && Input.IsKeyPressed(Key.Z))
        {
            var deep = (hold.Drag.Foot.ToGodot() - _camera.GlobalPosition).Dot(-_camera.GlobalBasis.Z);
            var perPixel = 2 * Mathf.Max(0.1f, deep) * Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) / Math.Max(1, Size.Y);
            hold.Drag.Lift((hold.Last.Y - point.Y) * perPixel / Math.Max(0.35f, Mathf.Cos(_orbit.Pitch)));
        }
        else
        {
            var seen = point - hold.Offset;
            hold.Drag.Point(_camera.ProjectRayOrigin(seen).ToNumerics(), _camera.ProjectRayNormal(seen).ToNumerics());
        }
        hold.Last = point;
        ShowLive();
    }

    private void LetGo(Hold hold)
    {
        if (!hold.Drag.HasMoved)
        {
            ShowLive();
            return;
        }
        _left = (hold, _film);
        ShowLive();
        Moved?.Invoke(hold.Held, hold.Drag.Places[0]);
    }

    // ---- The keys --------------------------------------------------------------------------------------------------------------

    /// <summary>Does what a key is for here. Whether it's for anything.</summary>
    private bool TakeKey(InputEventKey key)
    {
        if (_hold is { IsMoving: true })
        {
            // Nothing else while something's held, such as undoing the step before.
            if (key.Keycode == Key.Escape)
            {
                (_hold, _pressedAt) = (null, null);
                ShowLive();
            }
            return true;
        }
        if (key.CtrlPressed || key.AltPressed)
        {
            FinishNudging();
            return false;
        }
        if (key.Keycode == Key.C && !key.Echo && _film?.Frames[_frame] is { HasCamera: true } frame)
        {
            LookFrom(frame.Eye.ToGodot(), frame.Aim.ToGodot());
            return true;
        }
        if (_handle is not { } held)
            return false;
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_nudged is not null)
                    PutBack();
                else
                    Pick(null);
                return true;
            case Key.M:
                if (WhyNot is not null)
                    Said?.Invoke(WhyNot);
                else if (_taken.Add(held.Point))
                    Said?.Invoke($"{held.Name} can be moved now, as a change this mod makes.");
                _over.QueueRedraw();
                return true;
            case Key.F:
                return Nudge(held, d => d.Drop());
            case Key.Pageup or Key.Pagedown:
                return Nudge(held, d => d.Lift((key.Keycode == Key.Pageup ? 1 : -1) * (key.ShiftPressed ? 1 : 0.1f)));
            default:
                return false;
        }
    }

    /// <summary>Lifts what's picked a little, as one step with the nudges before it, once the keys have rested.</summary>
    private bool Nudge(StageHandle held, Action<MapDrag> nudge)
    {
        var why = _tools is null ? "It's still being worked out." : WhyStill(held) ?? (held.Stands ? "The game sets people down on the ground, whatever height their mark has." : null);
        if (why is not null)
        {
            Said?.Invoke(why);
            return true;
        }
        if ((_nudged ??= Begin(held, default, false)) is not { } nudged)
            return true;
        nudged.IsMoving = true;
        nudge(nudged.Drag);
        _sinceNudge = 0;
        ShowLive();
        return true;
    }

    /// <summary>Has done what the keys have, as before anything that goes by what the records are.</summary>
    public void FinishNudging()
    {
        if (_nudged is not { } nudged)
            return;
        _nudged = null;
        LetGo(nudged);
    }

    private void StepMoving(double delta)
    {
        if (_isShifted != Input.IsKeyPressed(Key.Shift))
        {
            _isShifted = !_isShifted;
            _over.QueueRedraw();
        }
        if (_nudged is not null && (_sinceNudge += delta) > Rests)
            FinishNudging();
    }

    // ---- While it moves --------------------------------------------------------------------------------------------------------

    private Hold? Live => _hold is { IsMoving: true } ? _hold : _nudged ?? _left?.Of;

    /// <summary>How far a mark is from where the film has it.</summary>
    private Vector3 By(RecordId point) => Live is { } live && live.Held.Point == point ? live.By : Vector3.Zero;

    /// <summary>How far the camera and its aim are, where the mark that's held is what they go by.</summary>
    private (Vector3 Eye, Vector3 Aim) ShotBy()
    {
        if (Live is not { } live || _diagram?.Marks.FirstOrDefault(m => m.Object == live.Held.Point) is not { } mark)
            return default;
        var frame = _film!.Frames[_frame];
        bool Is(System.Numerics.Vector3 at) => System.Numerics.Vector3.Distance(at, mark.Position) < 0.05f;
        return (Is(frame.Eye) ? live.By : Vector3.Zero, Is(frame.Aim) ? live.By : Vector3.Zero);
    }

    /// <summary>Draws what's being moved where it is by now.</summary>
    private void ShowLive()
    {
        _over.QueueRedraw();
        if (_world is null || _film is not { } film || _frame >= film.Frames.Count)
            return;
        Dictionary<int, System.Numerics.Vector3>? by = null;
        if (Live is { } live && _tools is { } tools)
        {
            // Everyone who's there by it, or the one that's held.
            by = Enumerable.Range(0, film.Frames[_frame].Bodies.Length).Where(i => live.Held.Actor is { } one ? i == one : tools.Actor(i, _frame)?.Point == live.Held.Point).ToDictionary(i => i, _ => live.By.ToNumerics());
            _shifted = by.Count > 0;
        }
        else if (_shifted && Live is null)
        {
            _shifted = false;
        }
        else
        {
            return;
        }
        _world.Shift(by);
        _world.Show(film, _frame);
    }

    private bool _shifted, _isShifted;

    // ---- What's drawn of it ---------------------------------------------------------------------------------------------------

    /// <summary>What's picked, the shot that the view would be, and what each would come to, in words.</summary>
    private void DrawTools()
    {
        if (_tools is null && _left is null)
            return;
        var (aims, holds, says) = ("", "", (Color?)null);
        if (_handle is { } held)
        {
            var why = Live?.Drag.Held;
            var still = _tools is not null ? WhyStill(held) : null;
            var colour = why is not null ? Wrong : still is not null ? Locked : Loose;
            var at = held.At.ToGodot() + By(held.Point);
            Ring(at, colour);
            if (held.Actor is { } actor && _film is { } film && actor < film.Frames[_frame].Bodies.Length)
                Ring(BodyOf(film, film.Frames[_frame], actor).Feet + (_shifted ? Live?.By ?? Vector3.Zero : Vector3.Zero), colour);
            if (Tip is { } tip)
            {
                _over.DrawLine(tip, tip + new Vector2(0, 40), colour, 2, true);
                _over.DrawCircle(tip, 6.5f, Shadow);
                _over.DrawCircle(tip, 5, colour);
            }
            var local = at.ToNumerics() - _film!.Stage.Origin;
            // Why it won't go comes first, as where it is can be seen.
            holds = why ?? still ?? FormattableString.Invariant($"{held.Name}: {local.X:0.0}, {local.Y:0.0}, {local.Z:0.0}. ")
                + (_hold is { IsMoving: true } ? "Escape puts it back." : held.Stands ? "Drag to move." : "Drag to move, or its dot to lift.");
            says = why is not null ? Wrong : still is not null ? Locked : null;
        }
        else
        {
            holds = _film is { } shown && _frame < shown.Frames.Count && shown.Frames[_frame].Bodies.Length == 0 && _diagram is { Marks.Count: 0 } && _tools is { } empty
                ? $"Nobody's here yet. Under Setup, add “{OpWords.Name("actor.spawn")}”, at mark {empty.NextMark}." : "Click, then drag, to move. Double-click looks at someone.";
        }
        if (_hold is null && _tools is { } tools)
        {
            if (WhyNot is { } not)
            {
                (aims, holds) = (not, "");
            }
            else
            {
                var aim = Aim(Input.IsKeyPressed(Key.Shift));
                DrawShot(aim, tools.Plan.Way);
                aims = Says(tools.Plan, aim);
            }
        }
        // While it's worked out, and while something's held, what it said stays.
        Tell(aims.Length > 0 ? aims : _told.Aim, holds, says);
    }

    private (string Aim, string Held, Color? Colour) _told = ("", "", null);

    private void Tell(string aim, string held, Color? colour)
    {
        if (_told == (aim, held, colour))
            return;
        _told = (aim, held, colour);
        Told?.Invoke(aim, held, colour);
    }

    /// <summary>What the view would do to a line, in words: what it's aimed at, and what of the line's changes where that isn't its camera's cut.</summary>
    private string Says(ShotPlan plan, ShotAim aim)
    {
        var way = plan.Way switch { ShotWay.Round => "It goes round from here", ShotWay.Added => $"New camera, {Says(aim)}", ShotWay.Move => $"It moves here, {Says(aim)}", _ => Capital(Says(aim)) };
        // Another line's comes first, or it would be what a narrow pane cuts off.
        return _tools is { } tools && plan.Line != tools.Key ? $"{(tools.Edits.IsChoice(tools.Key) ? "The line with the choices" : "The step before")}: {char.ToLowerInvariant(way[0])}{way[1..]}" : way;
    }

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>What a camera is aimed at, in words.</summary>
    public string Says(ShotAim aim) => aim is not { Who: { } who } ? "aimed at this spot" : aim.And is { } and ? $"aimed between {NameOf(who)} and {NameOf(and)}" : $"aimed at {NameOf(aim.Entity ?? who)} wherever they're put";

    private string NameOf(RecordId who) => RecordNames.Of(_catalog!, who);

    /// <summary>The middle of the view, and where the shot's edges would be, where being aimed at someone turns it a little.</summary>
    private void DrawShot(ShotAim aim, ShotWay way)
    {
        var (middle, colour) = (Size / 2, CameraColour with { A = 0.9f });
        foreach (var side in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
        {
            _over.DrawLine(middle + side * 5, middle + side * 13, Shadow, 4, true);
            _over.DrawLine(middle + side * 5, middle + side * 13, colour, 2, true);
        }
        if (aim.Who is null || way == ShotWay.Round)
            return;
        var eye = _camera.GlobalPosition;
        var at = _camera.UnprojectPosition(aim.At.ToGodot());
        _over.DrawArc(at, 9, 0, Mathf.Tau, 24, colour, 2, true);
        if (at.DistanceTo(middle) < 4)
            return;
        var forward = (aim.At.ToGodot() - eye).Normalized();
        var right = forward.Cross(Vector3.Up).Normalized();
        var up = right.Cross(forward);
        var high = Mathf.Tan(Mathf.DegToRad(_camera.Fov / 2)) * 5;
        var wide = high * Size.X / Math.Max(1, Size.Y);
        Vector3[] corners = [eye + forward * 5 + right * wide + up * high, eye + forward * 5 - right * wide + up * high, eye + forward * 5 - right * wide - up * high, eye + forward * 5 + right * wide - up * high];
        for (var i = 0; i < 4; i++)
            Line(corners[i], corners[(i + 1) % 4], CameraColour with { A = 0.7f }, 2);
    }

    private void Ring(Vector3 at, Color colour)
    {
        const int Parts = 28;
        for (var i = 0; i < Parts; i++)
            Line(at + new Vector3(0.45f, 0.03f, 0).Rotated(Vector3.Up, Mathf.Tau * i / Parts), at + new Vector3(0.45f, 0.03f, 0).Rotated(Vector3.Up, Mathf.Tau * (i + 1) / Parts), colour, 2.5f);
    }
}
