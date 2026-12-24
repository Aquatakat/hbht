using System.Numerics;
using HBHT.Core.Movement;

namespace HBHT.Core.Cinematics;

/// <summary>
/// Marks of a composed shot's cast being moved about its place, the one that's held and any others with it as far as it goes (docs/systems/editor.md#moving-them-from-outside): over the ground as on the map
/// (<see cref="MapDrag"/>), each on its own floor. What flies or is a thing can be raised too. In a scene by itself, which has no ground, they go level.
/// </summary>
public sealed class ShotCastMove
{
    private readonly MapDrag? _drag;
    private readonly ShotKeyMove _level;
    private readonly bool _walks;

    /// <param name="ground">The ground of the shot's map set, or null in a scene by itself.</param>
    /// <param name="marks">What's moved, the one that's held first.</param>
    /// <param name="onFoot">Whether each is of someone on foot.</param>
    public ShotCastMove(MapGround? ground, IReadOnlyList<ShotCastHandle> marks, Func<string, bool> onFoot)
    {
        Marks = marks;
        _walks = marks.Any(m => onFoot(m.Who));
        _level = new ShotKeyMove(marks[0].At);
        if (ground is not null)
            _drag = new MapDrag(ground, [.. marks.Select(m => new Dragged(m.At, onFoot(m.Who)))]);
    }

    /// <summary>What's moved, as it was.</summary>
    public IReadOnlyList<ShotCastHandle> Marks { get; }

    /// <summary>Where each is now, in the map set.</summary>
    public IReadOnlyList<Vector3> Places => _drag?.Places ?? [.. Marks.Select(m => m.At + _level.At - Marks[0].At)];

    /// <summary>What's to be kept under the mouse: where the one that's held is on its floor.</summary>
    public Vector3 Foot => _drag?.Foot ?? _level.At;

    public bool HasMoved => _drag?.HasMoved ?? _level.HasMoved;

    /// <summary>Why it isn't where it's pointed at, in words, or null where it is.</summary>
    public string? Held { get; private set; }

    /// <summary>Whether any of them stands on the ground, so that they're raised only from a floor to the next.</summary>
    public bool Walks => _walks && _drag is not null;

    /// <summary>Puts the one that's held where a line from the eye meets the ground.</summary>
    public void Point(Vector3 eye, Vector3 way)
    {
        if (_drag is null)
            _level.Point(eye, way);
        else
            _drag.Point(eye, way);
        Held = _drag?.Held;
    }

    /// <summary>Moves them level, to the right and ahead as someone looking that way has them.</summary>
    public void Across(Vector3 way, float right, float ahead)
    {
        if (_drag is null)
        {
            _level.Across(way, right, ahead);
            return;
        }
        var by = new ShotKeyMove(default);
        by.Across(way, right, ahead);
        _drag.Across(by.At.X, by.At.Z);
        Held = _drag.Held;
    }

    /// <summary>Raises them, or lowers them for less than nothing. People on foot stay on the ground.</summary>
    public void Lift(float by)
    {
        if (Walks)
            Held = "People on foot stay on the ground. Page Up and Page Down take them to another floor.";
        else if (_drag is null)
            _level.Lift(by);
        else
            _drag.Lift(by);
    }

    /// <summary>Takes them to the floor above, or below.</summary>
    public void NextFloor(bool up)
    {
        _drag?.NextFloor(up);
        Held = _drag?.Held;
    }

    /// <summary>Where each is put, as an edit has it.</summary>
    /// <param name="origin">Where the shot's coordinates start.</param>
    public IReadOnlyList<ShotPut> Puts(Vector3 origin)
    {
        var puts = Marks.Zip(Places, (m, at) => (Mark: m, Put: new ShotPut(m.Who, m.Tick, at - m.Off - origin))).ToList();
        // One that has them stay in the place another does says the same place after, though they've been carried between the two.
        return [.. puts.Select(p => p.Mark.Off == default || puts.Find(o => o.Mark.Off == default && (o.Mark.Who, o.Mark.Said) == (p.Mark.Who, p.Mark.Said)).Mark is not { } like ? p.Put
            : p.Put with { To = puts.Find(o => o.Mark == like).Put.To })];
    }

    /// <summary>The way to face for a handle that's turned to a place, or null for one it's at.</summary>
    /// <param name="step">To the nearest of so many degrees, or 0 for just that way.</param>
    public static Vector2? Turned(Vector3 at, Vector3 to, float step = 0)
    {
        var way = new Vector2(to.X - at.X, to.Z - at.Z);
        if (way.Length() < 1e-3f)
            return null;
        return step <= 0 ? Vector2.Normalize(way) : Turned(Vector2.UnitY, MathF.Round(MathF.Atan2(way.X, way.Y) * 180 / MathF.PI / step) * step);
    }

    /// <summary>A way turned by degrees, to the left as someone facing it has it.</summary>
    public static Vector2 Turned(Vector2 way, float degrees)
    {
        var angle = MathF.Atan2(way.X, way.Y) + degrees * MathF.PI / 180;
        return new Vector2(MathF.Sin(angle), MathF.Cos(angle));
    }
}
