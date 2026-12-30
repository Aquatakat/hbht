using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Changing how big an opening is, by a dot in the middle of each side of its box and one on its top. The side across from the one that's pulled stays where it is.
public partial class MapSetView
{
    /// <summary>A side of an opening's box that's held.</summary>
    /// <param name="was">The opening as it was when it was taken hold of.</param>
    /// <param name="from">How far out from the side the mouse was then.</param>
    private sealed class Pull(Marked of, OpeningObject was, BoxSide side, Vector2 pressed, float from)
    {
        public Marked Of => of;
        public OpeningObject Was => was;
        public BoxSide Side => side;
        public Vector2 Pressed => pressed;
        public float From => from;
        public bool IsMoving { get; set; }
        /// <summary>As it is by now, once it's moving.</summary>
        public OpeningObject? Now { get; set; }
    }

    // Where the dots are, as last drawn.
    private readonly List<(BoxSide Side, Vector3 At)> _sides = [];
    private Pull? _pull;

    /// <summary>An opening as it's seen: as it's being made, or as its record has it.</summary>
    private OpeningObject? Opening(Marked marked) => _pull is { IsMoving: true } pull && pull.Of.Id == marked.Id ? pull.Now ?? pull.Was : marked.Object as OpeningObject;

    /// <summary>A box about an opening however it's turned, which its other handles go outside of.</summary>
    private static Aabb BoxOf(OpeningObject opening, Vector3 at)
    {
        var (size, wide) = (opening.Size.ToGodot().Abs(), new Vector2(opening.Size.X, opening.Size.Z).Length());
        return new Aabb(at - new Vector3(wide / 2, 0, wide / 2), new Vector3(wide, size.Y, wide));
    }

    /// <summary>Takes hold of the side whose dot is at a point on the view, if one is.</summary>
    private Pull? PullAt(Vector2 point)
    {
        if (_selected is not { Object: OpeningObject opening } marked || WhyStill() is not null)
            return null;
        var side = _sides.Where(s => !_camera.IsPositionBehind(s.At) && _camera.UnprojectPosition(s.At).DistanceTo(point) < Grasp)
            .OrderBy(s => _camera.UnprojectPosition(s.At).DistanceTo(point)).Select(s => (BoxSide?)s.Side).FirstOrDefault();
        return side is { } its ? new Pull(marked, opening, its, point, Out(marked, opening, its, point) ?? 0) : null;
    }

    /// <summary>How far out from a side the mouse points, or null where it's looked at from end on.</summary>
    private float? Out(Marked marked, OpeningObject opening, BoxSide side, Vector2 point)
    {
        var (at, way) = MapEdits.SideOf(opening, side);
        return MapEdits.Along(at + _set!.Origin(marked.Chunk), way, _camera.ProjectRayOrigin(point).ToNumerics(), _camera.ProjectRayNormal(point).ToNumerics());
    }

    private void Drag(Pull pull, Vector2 point)
    {
        if (!pull.IsMoving && point.DistanceTo(pull.Pressed) < Slack)
            return;
        pull.IsMoving = true;
        if (Out(pull.Of, pull.Was, pull.Side, point) is not { } far || Math.Abs(far - pull.From) > _set!.CellSize)
            return;
        pull.Now = MapEdits.Sized(pull.Was, pull.Side, far - pull.From, isWhole: Input.IsKeyPressed(Key.Ctrl));
        Outline();
        SetStatus(hover: $"{MapEdits.SizeWords(_catalog!, pull.Of.Id, pull.Now)} · Escape puts it back");
    }

    /// <summary>Writes how big it is now, as one step.</summary>
    private void Commit(Pull pull)
    {
        if (Session is { } session && pull.Now is { } now && now != pull.Was)
            Try(() => Said?.Invoke($"{MapEdits.SetSize(session, pull.Of.Id, now).What}: done. {MapEdits.SizeWords(session.Catalog, pull.Of.Id, now)}."));
        Outline();
        ShowPlace();
        SetStatus(hover: "");
    }

    /// <summary>Draws the dots that the sides of what's picked are pulled by. Seen from so far off that they'd be on one another, or on its other handles, there are none.</summary>
    private void DrawSides(Lines lines)
    {
        _sides.Clear();
        if (_selected is not { } marked || Opening(marked) is not { } opening || _chooses || _live.Count > 0 || WhyStill() is not null)
            return;
        var origin = _set!.Origin(marked.Chunk);
        var colour = MapObjects.KindOf(opening).Colour;
        foreach (var side in Enum.GetValues<BoxSide>())
        {
            var at = (MapEdits.SideOf(opening, side).At + origin).ToGodot();
            var isHeld = _pull is { IsMoving: true } pull && pull.Side == side;
            if (!isHeld && !IsClear(at))
                continue;
            _sides.Add((side, at));
            _overlay.AddChild(Points([at], Colors.White, 14, 0.96f, over: 3));
            _overlay.AddChild(Points([at], colour, 10, 0.95f, over: 4));
            if (isHeld)
                lines.Line((side == BoxSide.Top ? opening.Position + origin : MapEdits.SideOf(opening, Across(side)).At + origin).ToGodot(), at, colour);
        }

        bool IsClear(Vector3 at)
        {
            if (_camera.IsPositionBehind(at))
                return false;
            var seen = _camera.UnprojectPosition(at);
            // Among themselves they can be nearer, as the nearest to the mouse is the one that's meant.
            return new[] { _tip }.Concat(_knob is { } knob ? [knob] : []).All(o => IsPast(o, 2 * Grasp)) && _sides.All(s => IsPast(s.At, 1.3f * Grasp));

            bool IsPast(Vector3 o, float far) => _camera.IsPositionBehind(o) || _camera.UnprojectPosition(o).DistanceTo(seen) > far;
        }

        static BoxSide Across(BoxSide side) => side switch
        {
            BoxSide.Right => BoxSide.Left,
            BoxSide.Left => BoxSide.Right,
            BoxSide.Back => BoxSide.Front,
            _ => BoxSide.Back,
        };
    }
}
