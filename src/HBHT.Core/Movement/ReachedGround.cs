using System.Numerics;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Movement;

/// <summary>
/// The ground about something on a map where standing has it reach the player, for whoever lays things out (docs/systems/editor.md#the-ground-they-reach). It's all the floors that may be, cut to
/// where the game looks for the object at all. How far each spot is from the object is left to whoever draws it, by <see cref="Range"/>, as that's cheap to do for each pixel.
/// </summary>
/// <param name="About">What it's about, in the map set.</param>
/// <param name="Range">How far off the player's middle may be.</param>
/// <param name="IsFlat">Whether that's across the ground alone, whatever the height.</param>
/// <param name="Floors">The floors about it.</param>
/// <param name="Cuts">Where the floors go on but the game no longer looks for it, some of them out of range.</param>
public sealed record ReachedGround(Vector3 About, float Range, bool IsFlat, IReadOnlyList<ReachedGround.Floor> Floors, IReadOnlyList<ReachedGround.Cut> Cuts)
{
    /// <summary>A triangle of floor.</summary>
    /// <param name="Lift">How far over a spot on it the middle of the player's sphere is, resting on it with its middle over that spot: further on a slope than on the level.</param>
    public readonly record struct Floor(Vector3 A, Vector3 B, Vector3 C, float Lift);

    /// <summary>A piece of an edge that the floor is cut at.</summary>
    /// <param name="Lift">As the floor's.</param>
    public readonly record struct Cut(Vector3 A, Vector3 B, float Lift);

    /// <summary>
    /// Where the player uses or sets off an object, or null for a kind that isn't by where he is (<see cref="MapObjectUse.UseRange"/>). The game looks only for objects of the chunk he's in, and of
    /// those only for the ones its grid lists where he is (<see cref="ChunkRecord.ListedAt"/>).
    /// </summary>
    /// <param name="chunk">The chunk it's in, or would be.</param>
    /// <param name="about">Where it is in the map set.</param>
    /// <param name="reach">How far it reaches by its own field, a container's <c>reach</c> or another's <c>radius</c>, which may not be the record's yet.</param>
    /// <param name="byCells">Whether its <see cref="MapObject.Cells"/> still hold. Moving it, or having it reach further, clears them.</param>
    public static ReachedGround? Near(MapGround ground, ChunkRecord chunk, MapObject o, Vector3 about, float reach, bool byCells = true)
    {
        var radius = PlayerMotion.RadiusFor(null, ground.Set);
        if (MapObjectUse.UseRange(o, radius) is null)
            return null;
        var range = o is ContainerObject ? reach + radius : reach;
        var origin = ground.Set.Origin(chunk.Row, chunk.Column);
        var size = ground.Set.CellSize;
        // In the chunk's own space, as its grid is.
        var at = about - origin;
        var grid = byCells && o.Cells is not null ? chunk.Grid : null;
        var (xs, zs) = (Lines(at.X, grid?.Origin.X, grid?.CellSize.X, grid?.Columns), Lines(at.Z, grid?.Origin.Y, grid?.CellSize.Y, grid?.Rows));
        if (xs.Count < 2 || zs.Count < 2)
            return new ReachedGround(about, range, false, [], []);
        var isListed = new bool[xs.Count - 1, zs.Count - 1];
        for (var i = 0; i < xs.Count - 1; i++)
        {
            for (var j = 0; j < zs.Count - 1; j++)
                isListed[i, j] = grid is null || chunk.ListedAt(new Vector3((xs[i] + xs[i + 1]) / 2, 0, (zs[j] + zs[j + 1]) / 2)).Contains(o.Index);
        }

        var (floors, cuts) = (new List<Floor>(), new List<Cut>());
        ground.AddAbout(about);
        foreach (var t in ground.FloorsIn(new(about.X - range, about.Z - range), new(about.X + range, about.Z + range)))
        {
            var lift = radius / t.Normal.Y;
            var (a, b, c) = (t.A - origin, t.B - origin, t.C - origin);
            var (least, most) = (Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c)));
            for (var i = 0; i < xs.Count - 1; i++)
            {
                if (xs[i] >= most.X || xs[i + 1] <= least.X)
                    continue;
                for (var j = 0; j < zs.Count - 1; j++)
                {
                    if (!isListed[i, j] || zs[j] >= most.Z || zs[j + 1] <= least.Z)
                        continue;
                    var piece = Clip(Clip(Clip(Clip([a, b, c], 0, xs[i], 1), 0, xs[i + 1], -1), 2, zs[j], 1), 2, zs[j + 1], -1);
                    if (piece.Count < 3)
                        continue;
                    for (var k = 1; k < piece.Count - 1; k++)
                        floors.Add(new Floor(piece[0] + origin, piece[k] + origin, piece[k + 1] + origin, lift));
                    CutAt(piece, 0, xs[i], i > 0 ? !isListed[i - 1, j] : xs[i] > at.X - range, lift);
                    CutAt(piece, 0, xs[i + 1], i < xs.Count - 2 ? !isListed[i + 1, j] : xs[i + 1] < at.X + range, lift);
                    CutAt(piece, 2, zs[j], j > 0 ? !isListed[i, j - 1] : zs[j] > at.Z - range, lift);
                    CutAt(piece, 2, zs[j + 1], j < zs.Count - 2 ? !isListed[i, j + 1] : zs[j + 1] < at.Z + range, lift);
                }
            }
        }
        return new ReachedGround(about, range, false, floors, cuts);

        // Where the ground is cut along an axis: at the ends of the chunk or of how far it reaches, and between them at the grid's lines.
        List<float> Lines(float middle, float? first, float? cell, int? count)
        {
            var (from, to) = (MathF.Max(0, middle - range), MathF.Min(size, middle + range));
            if (from >= to)
                return [];
            var lines = new List<float> { from };
            for (var i = 0; i <= count; i++)
            {
                if (first!.Value + i * cell!.Value is var line && line > lines[^1] && line < to)
                    lines.Add(line);
            }
            lines.Add(to);
            return lines;
        }

        void CutAt(List<Vector3> piece, int axis, float line, bool isCut, float lift)
        {
            for (var k = 0; isCut && k < piece.Count; k++)
            {
                var (a, b) = (piece[k], piece[(k + 1) % piece.Count]);
                if (a[axis] == line && b[axis] == line)
                    cuts.Add(new Cut(a + origin, b + origin, lift));
            }
        }
    }

    /// <summary>The ground within a distance of a place across it, whatever the height, as an encounter's from where it stands.</summary>
    public static ReachedGround Across(MapGround ground, Vector3 about, float range)
    {
        ground.AddAbout(about);
        return new ReachedGround(about, range, true, [.. ground.FloorsIn(new(about.X - range, about.Z - range), new(about.X + range, about.Z + range)).Select(t => new Floor(t.A, t.B, t.C, 0))], []);
    }

    /// <summary>The part of a polygon to one side of a line across an axis (Sutherland–Hodgman). What's cut is exactly on the line.</summary>
    private static List<Vector3> Clip(List<Vector3> polygon, int axis, float line, int side)
    {
        var kept = new List<Vector3>(polygon.Count + 1);
        for (var i = 0; i < polygon.Count; i++)
        {
            var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Count]);
            var (from, to) = ((a[axis] - line) * side, (b[axis] - line) * side);
            if (from >= 0)
                kept.Add(a);
            if (from < 0 && to > 0 || from > 0 && to < 0)
            {
                var at = Vector3.Lerp(a, b, from / (from - to));
                at[axis] = line;
                kept.Add(at);
            }
        }
        return kept;
    }
}
