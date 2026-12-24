using System.Numerics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>What a camera is aimed at: someone, the middle of two, or a spot.</summary>
/// <param name="At">Where that is, in the map set.</param>
/// <param name="Who">Whom, as the script names them, or null for a spot.</param>
/// <param name="And">The other of two.</param>
/// <param name="Entity">Who <paramref name="Who"/> is, where that's a place in the party.</param>
public sealed record ShotAim(Vector3 At, RecordId? Who = null, RecordId? And = null, RecordId? Entity = null)
{
    public static ShotAim Spot(Vector3 at) => new(at);
}

/// <summary>
/// What a line's camera can be aimed at from somewhere (docs/systems/editor.md#changing-it-there): whoever is there, whom an aim goes with if they're moved, and otherwise the spot that's looked at.
/// </summary>
public static class StageShot
{
    /// <summary>How far past someone's eyes a view may look and still be looking at them, and how far off at a distance, in radians.</summary>
    private const float Beside = 0.3f, Off = 0.045f;

    // How far someone's eyes may go in a line, as they turn, before an aim at where they were as it began isn't an aim at them.
    private const float Stir = 0.4f;

    // How near and how far a spot is that's looked at. Whoever is over 30 from the aim stands still in the game, so it isn't put behind the scene.
    private const float Nearest = 3, Furthest = 12;

    /// <summary>
    /// Those that a line's camera can be aimed at by name: everyone who's there as it begins and stays where they are till it's shown, and the two that it's aimed between already. An aim is taken as the
    /// line is come to, so someone who walks in it is only looked at where they were.
    /// </summary>
    public static IReadOnlyList<ShotAim> Targets(StageFilm film, StageSpan span, ScriptRecord script, int node)
    {
        if (span.Moment >= film.Frames.Count)
            return [];
        var (first, shown, cast) = (film.Frames[span.First].Bodies, film.Frames[span.Moment].Bodies, film.CastAt(script.Id, node));
        var there = new Dictionary<RecordId, ShotAim>();
        for (var i = 0; i < Math.Min(first.Length, shown.Length); i++)
        {
            var entity = film.Actors[i].Entity;
            // The latest to come in is whom the script means.
            there.Remove(entity);
            var eyes = film.EyesOf(i, span.First);
            if (Vector3.Distance(eyes, film.EyesOf(i, span.Moment)) < Stir)
                there[entity] = new ShotAim(eyes, NameOf(script, entity), null, entity);
        }
        RecordId? Means(RecordId? named) => named is { } n ? cast is null ? n : cast.At(n) : null;
        var two = (script.NodeAt(node)?.Setup ?? []).OfType<ScriptOp.CameraAim>().LastOrDefault(o => o is ScriptOp.CameraLookAt or ScriptOp.CameraTurnTo);
        if (two is { Entity: { } who, And: { } and } && Means(who) is { } one && Means(and) is { } other && there.TryGetValue(one, out var a) && there.TryGetValue(other, out var b))
            return [.. there.Values, new ShotAim((a.At + b.At) / 2, who, and, one)];
        return [.. there.Values];

        // As the script calls them, by a place in the party if it does, so that it's still whoever has that.
        RecordId NameOf(ScriptRecord of, RecordId entity) => of.Nodes.SelectMany(n => n.Ops).OfType<ScriptOp.ActorSpawn>().Select(o => o.Entity)
            .Concat(StageMarks.Of(of).Select(m => m.Who).OfType<RecordId>()).Where(n => Means(n) == entity).Select(n => (RecordId?)n).FirstOrDefault() ?? entity;
    }

    /// <summary>What a view is of: the one of the targets that it looks at, or the spot.</summary>
    /// <param name="hit">How far along the view there's something, or null for nothing.</param>
    public static ShotAim Of(Vector3 eye, Vector3 way, IReadOnlyList<ShotAim> targets, float? hit)
    {
        way = Vector3.Normalize(way);
        return InMiddle(eye, way, [.. targets.Select(t => t.At)]) is >= 0 and var at ? targets[at] : ShotAim.Spot(eye + way * Math.Clamp(hit ?? Furthest, Nearest, Furthest));
    }

    /// <summary>Which of some places a view looks at, the one nearest its middle, or −1 for none.</summary>
    /// <param name="way">Which way it looks, one long.</param>
    internal static int InMiddle(Vector3 eye, Vector3 way, IReadOnlyList<Vector3> places)
    {
        var (best, least) = (-1, float.MaxValue);
        for (var i = 0; i < places.Count; i++)
        {
            var to = places[i] - eye;
            var along = Vector3.Dot(to, way);
            var off = (to - way * along).Length();
            if (along < 0.3f || off > Math.Max(Beside, along * Off) || off / along >= least)
                continue;
            (best, least) = (i, off / along);
        }
        return best;
    }
}
