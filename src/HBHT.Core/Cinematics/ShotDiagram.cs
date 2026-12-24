using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A key of a composed shot's camera that says where it is, to take hold of from outside.</summary>
/// <param name="At">Where, in the map set.</param>
public sealed record ShotHandle(int Tick, Vector3 At, ShotKeyWay Way, ShotKeyFault Fault);

/// <summary>A composed shot's camera seen from outside (docs/systems/editor.md#the-shot-from-outside): the way it goes and its keys as handles.</summary>
public sealed class ShotDiagram
{
    /// <summary>How near a handle's mark a point is on it, in pixels.</summary>
    public const float Grasp = 14;

    // As many places as a way is drawn by, at most.
    private const int Most = 240;

    /// <param name="keys">Its keys, of the same shot.</param>
    public ShotDiagram(ShotPlay play, ShotKeys keys)
    {
        Play = play;
        Handles = [.. keys.Marks.Where(m => m.Key.Position is not null).Select(m => new ShotHandle(m.Tick, play.Stage.Origin + m.Key.Position!.Value, m.Way, m.Fault))];
        var placed = play.Followed.Where(k => k.Position is not null).ToList();
        if (placed.Count < 2)
            return;
        var (first, last) = (Math.Max(1, placed[0].Tick), Math.Min(keys.Last, placed[^1].Tick));
        var step = Math.Max(1, (last - first) / Most);
        var cuts = play.Followed.Where(k => k.Cut).Select(k => k.Tick).ToHashSet();
        var marks = placed.Select(k => k.Tick).Concat(cuts).Concat(cuts.Select(c => c - 1)).ToHashSet();
        var ways = new List<IReadOnlyList<Vector3>>();
        var way = new List<Vector3>();
        for (var tick = first; tick <= last; tick++)
        {
            if (cuts.Contains(tick))
                End();
            if ((tick - first) % step == 0 || tick == last || marks.Contains(tick))
                way.Add(play.ViewAt(tick).Eye);
        }
        End();
        Ways = ways;

        void End()
        {
            if (way.Count > 1 && way.Exists(p => Vector3.Distance(p, way[0]) > 0.01f))
                ways.Add(way);
            way = [];
        }
    }

    public ShotPlay Play { get; }

    /// <summary>Its keys that say where it is, in the order of their ticks.</summary>
    public IReadOnlyList<ShotHandle> Handles { get; } = [];

    /// <summary>The way it goes, in the map set: one line from each cut to the next, for those it moves in.</summary>
    public IReadOnlyList<IReadOnlyList<Vector3>> Ways { get; } = [];

    /// <summary>The handle at a point of a view, or null. Of several in one place, the one that's picked already, and else the nearest to the tick that's shown.</summary>
    /// <param name="seen">Where a place is in the view, or null for one that isn't.</param>
    public ShotHandle? At(Vector2 point, Func<Vector3, Vector2?> seen, int? picked, int tick)
    {
        var near = Handles.Select(h => (Handle: h, Off: seen(h.At) is { } on ? Vector2.Distance(on, point) : float.MaxValue)).Where(h => h.Off <= Grasp).ToList();
        if (near.Count == 0)
            return null;
        var least = near.Min(h => h.Off);
        return near.Where(h => h.Off <= least + 2).Select(h => h.Handle).OrderBy(h => h.Tick != picked).ThenBy(h => Math.Abs(h.Tick - tick)).First();
    }
}

/// <summary>A key of a composed shot's camera being moved about its place, from outside: dragged level, at the height it's at, or raised.</summary>
/// <param name="from">Where it is, in the map set.</param>
public sealed class ShotKeyMove(Vector3 from)
{
    private Vector3 _by;

    public Vector3 At => from + _by;

    public bool HasMoved => _by.Length() > 1e-4f;

    /// <summary>Puts it where a line from the eye comes to its height. One that never does, or only far off, leaves it.</summary>
    /// <returns>Whether it went there.</returns>
    public bool Point(Vector3 eye, Vector3 way)
    {
        var along = (At.Y - eye.Y) / way.Y;
        if (!float.IsFinite(along) || along <= 0 || along * way.Length() > Math.Max(20, 4 * Vector3.Distance(eye, At)))
            return false;
        _by = ((eye + way * along) with { Y = At.Y }) - from;
        return true;
    }

    /// <summary>Moves it level, to the right and ahead as someone looking that way has them.</summary>
    public void Across(Vector3 way, float right, float ahead)
    {
        var level = new Vector2(way.X, way.Z);
        level = level.LengthSquared() < 1e-8f ? new Vector2(0, -1) : Vector2.Normalize(level);
        _by += new Vector3(level.X * ahead - level.Y * right, 0, level.Y * ahead + level.X * right);
    }

    public void Lift(float by) => _by += new Vector3(0, by, 0);
}
