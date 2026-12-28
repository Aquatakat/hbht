using HBHT.Core.Cinematics;
using HBHT.Core.Movement;
using Godot;

namespace HBHT.Editor;

// The cast from outside (docs/systems/editor.md#moving-them-from-outside): the marks of whoever's chosen as handles with the way between them, moved over the ground, raised and turned.
public sealed partial class ShotOutside
{
    // How far from a mark its dot for turning is, in the place, and how far someone's ring is about them.
    private const float Reach = 0.75f, Room = 0.3f;

    internal static readonly Color CastColour = new(0.6f, 0.95f, 0.75f), CarryColour = new(0.55f, 0.85f, 1);

    private enum By { Ground, Lift, Turn }

    /// <summary>A mark that's held, with those that go with it.</summary>
    private sealed class CastHold(ShotCastHandle held, ShotCastMove move, By by, Vector2 pressed, Vector2 offset)
    {
        public ShotCastHandle Held => held;
        public ShotCastMove Move => move;
        public By By => by;
        public Vector2 Pressed { get; } = pressed;
        public Vector2 Offset => offset;
        public bool IsMoving { get; set; }
        public Vector2 Last { get; set; } = pressed;
        public System.Numerics.Vector2? Way { get; set; }
    }

    private IReadOnlyList<string> _chosen = [];
    private (string Who, int Tick)? _mark;
    private CastHold? _castHold, _castNudged;

    /// <summary>The ground about a place in the shot's map set, or null where it has none.</summary>
    public Func<System.Numerics.Vector3, MapGround?> GroundOf { get; set; } = _ => null;

    /// <summary>What else is moved with someone's mark.</summary>
    public Func<string, int, IReadOnlyList<(string Who, int Tick)>> MovedWith { get; set; } = (_, _) => [];

    /// <summary>One of the cast was clicked, and whether they're to be chosen with whoever is already.</summary>
    public event Action<string, bool>? PersonPicked;

    /// <summary>A mark was picked, and the same.</summary>
    public event Action<string, int, bool>? MarkPicked;

    /// <summary>Marks are held somewhere else, by the shot's own coordinates, or with null, aren't any more.</summary>
    public event Action<IReadOnlyList<ShotPut>?>? CastHeld;

    public event Action<IReadOnlyList<ShotPut>>? CastMoved;

    /// <summary>A mark is being turned, or with null, isn't any more.</summary>
    public event Action<ShotTurn?>? CastTurning;

    public event Action<ShotTurn>? CastTurned;

    /// <summary>Where on the ground whoever's chosen would be sent.</summary>
    public System.Numerics.Vector3? Spot
    {
        get;
        set
        {
            field = value;
            _over.QueueRedraw();
        }
    }

    /// <summary>Has the marks of some of the cast be there to take hold of, one of them picked.</summary>
    public void Choose(IReadOnlyList<string> who, (string Who, int Tick)? mark)
    {
        if (mark == _mark && who.SequenceEqual(_chosen))
            return;
        // What the keys have moved is done with once something else is chosen.
        if (_castNudged is { } nudged && (nudged.Held.Who, nudged.Held.Tick) != mark)
            FinishNudging();
        (_chosen, _mark) = ([.. who], mark);
        _over.QueueRedraw();
    }

    private ShotCastHandle? PickedMark => _mark is var (who, tick) ? _diagram?.Of(who).Handles.FirstOrDefault(h => h.Tick == tick) : null;

    private ShotCastHandle? MarkAt(Vector2 point) => _diagram?.CastAt(new System.Numerics.Vector2(point.X, point.Y), Seen, _chosen, _mark, _tick);

    private bool StandsOnFoot(string who) => _of?.Play.Cast.FirstOrDefault(a => a.Key == who)?.OnFoot == true;

    /// <summary>The way a mark has them face, or where it doesn't say, the way they do.</summary>
    private System.Numerics.Vector2 FacingOf(ShotCastHandle mark) => mark.Facing ?? _of!.Play.Cast.First(a => a.Key == mark.Who).At(mark.Tick).Heading;

    /// <summary>The dot before the mark that's picked, which turns it.</summary>
    private Vector2? TurnDot => PickedMark is { } mark && FacingOf(mark) is var way && Seen(mark.At + new System.Numerics.Vector3(way.X, 0, way.Y) * Reach) is { } on ? new Vector2(on.X, on.Y) : null;

    /// <summary>The dot over it, which raises what isn't on foot.</summary>
    private Vector2? CastTip => PickedMark is { } mark && !StandsOnFoot(mark.Who) && Seen(mark.At) is { } on ? new Vector2(on.X, on.Y - Tall) : null;

    private ShotCastMove? MoveOf(ShotCastHandle held)
    {
        if (_of is null || _diagram is not { } diagram)
            return null;
        List<ShotCastHandle> marks = [held, .. MovedWith(held.Who, held.Tick).Select(m => diagram.Of(m.Who).Handles.FirstOrDefault(h => h.Tick == m.Tick)).OfType<ShotCastHandle>()];
        MapGround? ground = null;
        foreach (var mark in marks)
            ground = GroundOf(mark.At);
        return new ShotCastMove(ground, marks, StandsOnFoot);
    }

    /// <summary>Takes hold of the mark that's picked. Whether it was pressed.</summary>
    private bool TakeMark(Vector2 point)
    {
        if (PickedMark is not { } held)
            return false;
        var by = TurnDot is { } dot && dot.DistanceTo(point) < Grasp - 3 ? By.Turn : CastTip is { } tip && tip.DistanceTo(point) < Grasp ? By.Lift : MarkAt(point) is { } at && (at.Who, at.Tick) == (held.Who, held.Tick) ? By.Ground : (By?)null;
        if (by is not { } how || !CanChange() || MoveOf(held) is not { } move)
            return false;
        var on = Seen(held.At) is { } seen ? new Vector2(seen.X, seen.Y) : point;
        _castHold = new CastHold(held, move, how, point, point - on);
        return true;
    }

    private void DragMark(CastHold hold, InputEventMouseMotion motion)
    {
        var point = motion.Position;
        if (!hold.IsMoving && point.DistanceTo(hold.Pressed) < Slack)
            return;
        hold.IsMoving = true;
        if (hold.By == By.Turn)
        {
            var level = new Plane(Vector3.Up, hold.Held.At.Y);
            if (level.IntersectsRay(_camera.ProjectRayOrigin(point), _camera.ProjectRayNormal(point)) is { } to && ShotCastMove.Turned(hold.Held.At, to.ToNumerics(), motion.CtrlPressed ? 15 : 0) is { } way)
            {
                hold.Way = way;
                CastTurning?.Invoke(new ShotTurn(hold.Held.Who, hold.Held.Tick, way));
            }
            return;
        }
        if (hold.By == By.Lift || Input.IsKeyPressed(Key.Z))
            hold.Move.Lift((hold.Last.Y - point.Y) * PerPixel(hold.Move.Foot.ToGodot()));
        else
            hold.Move.Point(_camera.ProjectRayOrigin(point - hold.Offset).ToNumerics(), _camera.ProjectRayNormal(point - hold.Offset).ToNumerics());
        hold.Last = point;
        ShowHeld(hold);
    }

    private void ShowHeld(CastHold hold)
    {
        CastHeld?.Invoke(hold.Move.Puts(_of!.Play.Stage.Origin));
        if (hold.Move.Held is { } why)
            Said?.Invoke(why);
    }

    /// <summary>Something to say of what's held.</summary>
    public event Action<string>? Said;

    private void LetGo(CastHold hold)
    {
        if (hold.By == By.Turn)
        {
            if (hold.Way is { } way)
                CastTurned?.Invoke(new ShotTurn(hold.Held.Who, hold.Held.Tick, way));
            else
                CastTurning?.Invoke(null);
        }
        else if (hold.Move.HasMoved)
            CastMoved?.Invoke(hold.Move.Puts(_of!.Play.Stage.Origin));
        else
            CastHeld?.Invoke(null);
        _over.QueueRedraw();
    }

    /// <summary>A key of the keyboard for the mark that's picked. Whether it was.</summary>
    private bool TakeCastKey(InputEventKey key)
    {
        if (PickedMark is not { } held)
            return false;
        var by = key.ShiftPressed ? 1 : 0.1f;
        var way = (-_camera.GlobalBasis.Z).ToNumerics();
        Action<ShotCastMove>? nudge = key.Keycode switch
        {
            Key.Left or Key.Right => m => m.Across(way, key.Keycode == Key.Right ? by : -by, 0),
            Key.Up or Key.Down => m => m.Across(way, 0, key.Keycode == Key.Up ? by : -by),
            Key.Pageup or Key.Pagedown => m =>
            {
                if (m.Walks)
                    m.NextFloor(key.Keycode == Key.Pageup);
                else
                    m.Lift(key.Keycode == Key.Pageup ? by : -by);
            },
            _ => null,
        };
        if (nudge is null)
            return false;
        if (!CanChange())
            return true;
        if (_castNudged is null)
        {
            if (MoveOf(held) is not { } move)
                return true;
            _castNudged = new CastHold(held, move, By.Ground, default, default) { IsMoving = true };
        }
        nudge(_castNudged.Move);
        _sinceNudge = 0;
        ShowHeld(_castNudged);
        return true;
    }

    /// <summary>Lets go of a mark that's held, leaving it where it was. Whether there was one.</summary>
    private bool PutMarkBack()
    {
        var held = _castHold is { IsMoving: true } ? _castHold : _castNudged;
        (_castHold, _castNudged) = (null, null);
        if (held is null)
            return false;
        if (held.By == By.Turn)
            CastTurning?.Invoke(null);
        else
            CastHeld?.Invoke(null);
        return true;
    }

    /// <summary>Picks what of the cast is at a point. Whether anything was, or a key of the camera's is nearer.</summary>
    private bool PickCast(Vector2 point, bool adds)
    {
        var key = HandleAt(point);
        if (MarkAt(point) is { } mark && (key is null || Off(mark.At) <= Off(key.At)))
        {
            MarkPicked?.Invoke(mark.Who, mark.Tick, adds);
            return true;
        }
        if (key is not null || _of is null || ShotPane.WhoIsAt(_of, _camera, _tick, point) is not { } person)
            return false;
        PersonPicked?.Invoke(person.Key, adds);
        return true;

        float Off(System.Numerics.Vector3 at) => Seen(at) is { } on ? new Vector2(on.X, on.Y).DistanceTo(point) : float.MaxValue;
    }

    /// <summary>Where a mark is on the screen, or a dot of the one that's picked, for whoever drives the editor.</summary>
    internal Vector2? ScreenOfMark(string? who, int tick, string dot = "") => (dot switch
    {
        "turn" => TurnDot,
        "lift" => CastTip,
        _ => (who is null ? PickedMark : _diagram?.Of(who).Handles.FirstOrDefault(h => h.Tick == tick)) is { } mark && Seen(mark.At) is { } on ? new Vector2(on.X, on.Y) : null,
    }) is { } at ? GlobalPosition + at : null;

    /// <summary>The way something they do carries them: dashed, with an arrow at where it leaves them and a ring about it.</summary>
    private static void DrawCarry(OverPlace over, ShotCarry carry, bool small)
    {
        const float Dash = 0.09f;
        var up = Vector3.Up * 0.035f;
        var (from, end) = (carry.Way[0].ToGodot() + up, carry.Way[^1].ToGodot() + up);
        var (along, start) = (0f, from);
        for (var i = 1; i < carry.Way.Count; i++)
        {
            var to = carry.Way[i].ToGodot() + up;
            var before = along;
            along += start.DistanceTo(to);
            // A line for every other length of it.
            if ((int)(before / Dash) % 2 == 0)
                over.Line(start, to, CarryColour, small ? 1.5f : 3);
            start = to;
        }
        if (small || along < 0.05f)
            return;
        over.Ring(end, Room * 0.6f, CarryColour, 1.5f);
        // As it came to its end.
        var last = Enumerable.Range(1, carry.Way.Count - 1).Select(i => carry.Way[^(i + 1)].ToGodot() + up).FirstOrDefault(p => p.DistanceTo(end) > 0.02f, from);
        var way = (end - last) with { Y = 0 };
        if (way.Length() < 1e-4f)
            return;
        way = way.Normalized() * 0.12f;
        var side = way.Cross(Vector3.Up);
        over.Line(end, end - way + side, CarryColour, 3);
        over.Line(end, end - way - side, CarryColour, 3);
    }

    private void DrawCast(OverPlace over, ShotDiagram diagram)
    {
        var small = IsSmall;
        if (Spot is { } spot && !small)
            over.Ring(spot.ToGodot() + Vector3.Up * 0.02f, Room, CastColour with { A = 0.9f }, 2);
        // Of several, only what would be moved is told by its time, as there's no room for more.
        var told = _chosen.Count > 1 && _mark is var (held, on_) ? MovedWith(held, on_).Append((held, on_)).ToHashSet() : null;
        foreach (var who in _chosen)
        {
            var (handles, ways) = diagram.Of(who);
            foreach (var way in ways)
            {
                for (var i = 1; i < way.Count; i++)
                    over.Line(way[i - 1].ToGodot() + Vector3.Up * 0.03f, way[i].ToGodot() + Vector3.Up * 0.03f, CastColour with { A = 0.85f }, small ? 1.5f : 2.5f);
            }
            foreach (var carry in diagram.CarriesOf(who))
                DrawCarry(over, carry, small);
            foreach (var handle in handles.OrderBy(h => (h.Who, h.Tick) == _mark))
            {
                var isPicked = (handle.Who, handle.Tick) == _mark;
                var (place, colour) = (handle.At.ToGodot(), handle.IsPast ? Wrong : isPicked ? Loose : CastColour);
                if (small)
                {
                    over.Dot(place, 2.5f, colour);
                    continue;
                }
                if (isPicked)
                    over.Ring(place + Vector3.Up * 0.02f, Room, colour, 2);
                // How high it is, of what's in the air.
                if (isPicked && !StandsOnFoot(who) && _of!.Play.Stage.HitFrom(handle.At + new System.Numerics.Vector3(0, 0.05f, 0), -System.Numerics.Vector3.UnitY) is { } under && under > 0.1f)
                    over.Line(place, place + Vector3.Down * (under - 0.05f), colour with { A = 0.6f }, 1.5f);
                if (isPicked || handle.Facing is not null)
                {
                    var way = FacingOf(handle);
                    var tip = place + new Vector3(way.X, 0, way.Y) * (isPicked ? Reach : Room * 1.6f);
                    over.Line(place, tip, colour with { A = handle.Facing is null ? 0.45f : 0.9f }, 2);
                    if (isPicked)
                        over.Dot(tip, 5, colour);
                }
                if (over.Seen(place) is not { } on || !new Rect2(Vector2.Zero, Size).Grow(20).HasPoint(on))
                    continue;
                DrawKey(on, handle.IsCut ? ShotKeyWay.Cut : ShotKeyWay.Eased, colour);
                if (told?.Contains((handle.Who, handle.Tick)) != false)
                    over.Say(on + new Vector2(11, 14), _chosen.Count > 1 ? $"{CinematicTimeline.Seconds(handle.Tick)} {NameOf(who)}" : CinematicTimeline.Seconds(handle.Tick), colour, isPicked ? 14 : 12);
                if (isPicked && CastTip is { } top)
                {
                    _over.DrawLine(top, top + new Vector2(0, Tall - 8), colour, 2, true);
                    _over.DrawCircle(top, 6.5f, OverPlace.Shadow);
                    _over.DrawCircle(top, 5, colour);
                }
            }
        }
    }
}
