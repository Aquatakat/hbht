using System.Numerics;
using HBHT.Plugins;

namespace HBHT.Core.Movement;

/// <summary>Something that's dragged over a map set (<see cref="MapDrag"/>).</summary>
/// <param name="At">Where it is in the map set.</param>
/// <param name="Stands">Whether it's someone, or where they go, whom the game sets down whatever height they're given: one that was placed off its ground comes to it as it's dragged.</param>
/// <param name="Feet">The floor it's on, where that isn't the one under it: someone's whom the game sets down on another.</param>
/// <param name="Stays">Why it can't leave its chunk, in words, or null where it can.</param>
/// <param name="Edge">How far inside its chunk's edges it stays then: a hair, as a place on the edge is the next chunk's, or whatever the game keeps it by.</param>
public sealed record Dragged(Vector3 At, bool Stands = false, float? Feet = null, string? Stays = null, float Edge = 0.01f);

/// <summary>
/// Things being dragged along the ground of a map set, or nudged, or lifted off it: the one that's held goes where it's pointed at (<see cref="MapGround.Pointed"/>), and the rest as far, each on its own
/// floor and as high over it as it was. It knows nothing of records, and changes nothing but <see cref="Places"/>.
/// </summary>
public sealed class MapDrag
{
    private readonly MapGround _ground;
    private readonly Thing[] _things;
    private readonly IReadOnlySet<RecordId>? _but;

    private sealed class Thing
    {
        public required Dragged Was { get; init; }
        /// <summary>Where it is on its floor, or under all of them, where it is.</summary>
        public Vector3 Foot { get; set; }
        /// <summary>How far over its foot it is.</summary>
        public float Over { get; set; }
        /// <summary>The chunk it can't leave, from corner to corner, with where it was if that's outside it.</summary>
        public (Vector2 Least, Vector2 Most)? Within { get; init; }
        public Vector3 At => Foot with { Y = Foot.Y + Over };
    }

    /// <param name="things">What's dragged, the one that's held first.</param>
    /// <param name="but">The map objects among them, which are no ground for one another as they go: a hut that blocks the way isn't dragged onto its own roof.</param>
    public MapDrag(MapGround ground, IReadOnlyList<Dragged> things, IReadOnlySet<RecordId>? but = null)
    {
        (_ground, _but) = (ground, but);
        _things = [.. things.Select(Start)];
        Foot = _things[0].Foot;
    }

    private Thing Start(Dragged d)
    {
        _ground.AddAbout(d.At);
        var floor = d.Feet ?? _ground.FloorUnder(d.At, _but);
        var stands = d.Stands;
        // Someone who stands on what goes with them, as on a platform, stays as high over the ground as that is.
        if (stands && _but is not null && _ground.FloorUnder(d.At with { Y = floor ?? d.At.Y }) is { } on && _ground.FloorUnder(d.At with { Y = on }, _but) is { } under && on - under > 0.01f)
            (d, floor, stands) = (d with { At = d.At with { Y = on } }, under, false);
        (Vector2, Vector2)? within = null;
        if (d.Stays is not null && _ground.ChunkAt(d.At) is { } chunk)
        {
            var corner = _ground.Set.Origin(chunk.Row, chunk.Column);
            var (least, most) = (new Vector2(corner.X + d.Edge, corner.Z + d.Edge), new Vector2(corner.X + _ground.Set.CellSize - d.Edge, corner.Z + _ground.Set.CellSize - d.Edge));
            within = (least, most);
        }
        return new Thing { Was = d, Foot = d.At with { Y = floor ?? d.At.Y }, Over = floor is { } f && !stands ? d.At.Y - f : 0, Within = within };
    }

    /// <summary>Where the one that's held is on its floor, which is what's to be kept under the pointer.</summary>
    public Vector3 Foot { get; private set; }

    /// <summary>Where each is now, in the map set.</summary>
    public IReadOnlyList<Vector3> Places => [.. _things.Select(t => t.At)];

    /// <summary>How far over its floor the one that's held is.</summary>
    public float Over => _things[0].Over;

    /// <summary>Why it isn't where it's pointed at, in words, or null where it is.</summary>
    public string? Held { get; private set; }

    /// <summary>Whether anything has moved.</summary>
    public bool HasMoved { get; private set; }

    /// <summary>Drags the one that's held to where a line from the eye meets the ground. Returns whether it went anywhere.</summary>
    public bool Point(Vector3 eye, Vector3 way)
    {
        if (_ground.Pointed(Foot, eye, way, _but) is { } at)
            return To(at);
        Held = "There's no ground there.";
        return false;
    }

    /// <summary>Moves it so far across, following its floor.</summary>
    public bool Across(float x, float z)
    {
        var (height, _) = _ground.Follow(Foot, Foot.X + x, Foot.Z + z, _but);
        return To(new Vector3(Foot.X + x, height, Foot.Z + z));
    }

    /// <summary>Puts the foot of the one that's held at a place, and the rest as far from where they were.</summary>
    private bool To(Vector3 at)
    {
        Held = null;
        var by = new Vector2(at.X - Foot.X, at.Z - Foot.Z);
        var whole = by;
        foreach (var t in _things)
        {
            if (t.Within is not var (least, most))
                continue;
            var foot = new Vector2(t.Foot.X, t.Foot.Z);
            // One that began outside its chunk isn't pulled into it, but goes no further out.
            by = Vector2.Clamp(by, Vector2.Min(least - foot, Vector2.Zero), Vector2.Max(most - foot, Vector2.Zero));
            if (by != whole)
                Held ??= t.Was.Stays;
        }
        var feet = new Vector3[_things.Length];
        for (var i = 0; i < feet.Length; i++)
        {
            var from = _things[i].Foot;
            var (x, z) = (from.X + by.X, from.Z + by.Y);
            feet[i] = i == 0 && by == whole ? at : new Vector3(x, _ground.Follow(from, x, z, _but).Height, z);
            if (_ground.ChunkAt(feet[i]) is null && _ground.ChunkAt(from) is not null)
            {
                Held = "No chunk is there, so nothing can be.";
                return false;
            }
        }
        if (by == Vector2.Zero && feet[0].Y == Foot.Y)
            return false;
        for (var i = 0; i < feet.Length; i++)
        {
            _things[i].Foot = feet[i];
            _ground.AddAbout(feet[i]);
        }
        (Foot, HasMoved) = (_things[0].Foot, true);
        return true;
    }

    /// <summary>Lifts them all off their floors, or with less than nothing, lowers them.</summary>
    public void Lift(float by)
    {
        if (by == 0)
            return;
        foreach (var t in _things)
            t.Over += by;
        HasMoved = true;
    }

    /// <summary>Sets them all down on the floor they're over.</summary>
    public void Drop()
    {
        foreach (var t in _things.Where(t => t.Over != 0 || t.Was.At.Y != t.Foot.Y))
        {
            t.Over = 0;
            HasMoved = true;
        }
    }

    /// <summary>Takes them to the next floor above, or below, where there's one. Returns whether there was.</summary>
    public bool NextFloor(bool up)
    {
        var floors = _ground.HeightsAt(Foot, _but).Where(h => up ? h > Foot.Y + MapGround.Apart : h < Foot.Y - MapGround.Apart).ToList();
        if (floors.Count == 0)
        {
            Held = up ? "There's no floor above it." : "There's no floor below it.";
            return false;
        }
        var by = (up ? floors.Min() : floors.Max()) - Foot.Y;
        foreach (var t in _things)
            t.Foot = t.Foot with { Y = t.Foot.Y + by };
        (Foot, HasMoved, Held) = (_things[0].Foot, true, null);
        return true;
    }

    /// <summary>Puts the one that's held exactly there, height and all, and the rest as far from where they were.</summary>
    public bool Place(Vector3 at)
    {
        var over = at.Y;
        // Across first, at the height it's to have, so that it comes to the floor there that's nearest that.
        Foot = _things[0].Foot;
        var floor = _ground.HeightsAt(at, _but).Where(h => h <= over + MapGround.Apart).Select(h => (float?)h).Max() ?? _ground.Follow(Foot, at.X, at.Z, _but).Height;
        if ((at.X != Foot.X || at.Z != Foot.Z || floor != Foot.Y) && !To(at with { Y = floor }) && Held is not null)
            return false;
        Lift(over - _things[0].At.Y);
        return Held is null;
    }
}
