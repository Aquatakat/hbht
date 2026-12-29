using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;

namespace HBHT.Core.Staging;

/// <summary>Someone in a cut-scene who isn't on the ground that they were meant to be on.</summary>
/// <param name="Actor">Who, by their place in the film.</param>
/// <param name="First">The frame that shows it first.</param>
/// <param name="By">What put them there, or sent them.</param>
/// <param name="Falls">Whether there's nothing under them, so that they fall out of the world. Else they were set down on another floor than their mark's.</param>
public readonly record struct StageMisplaced(int Actor, int First, StageSent By, bool Falls);

/// <summary>
/// Sees to it that everyone in a cut-scene has ground under them as it's filmed (docs/systems/editor.md#a-cut-scene-on-its-stage), and notes who hasn't. The game sets whoever comes in on the highest
/// floor over their mark, whatever height the mark has (<see cref="Body.SetDown"/>), so a mark's height alone is never wrong: what is, is a mark with no floor at all, one in a room with a roof that they're put on, and
/// a walk off the edge of what there is.
/// </summary>
internal sealed class StageFeet(StageFilm film, CollisionWorld world)
{
    // How far someone sinks before it's looked at whether there's anything under them, how near its mark a floor is the mark's, and how far over that they stand on another.
    private const float Sinks = 2, MarksOwn = 1, Another = 1.5f;

    // Where each last stood, and whether they're noted already.
    private readonly List<(float Stood, float Was, bool IsNoted)> _all = [];

    /// <summary>Looks at the frame that was filmed last.</summary>
    public void Step()
    {
        var at = film.Frames.Count - 1;
        var bodies = film.Frames[at].Bodies;
        for (var i = 0; i < bodies.Length; i++)
        {
            var place = bodies[i].Position;
            if (i == _all.Count)
            {
                _all.Add((place.Y, place.Y, ComesIn(i, place, at)));
                continue;
            }
            var (stood, was, isNoted) = _all[i];
            if (isNoted)
                continue;
            // Down a slope is a little a tick, and a fall's all in one go.
            stood = place.Y > was - 0.05f ? place.Y : stood;
            var falls = stood - place.Y > Sinks && !HasFloor(place);
            if (falls && film.SentTo(i, at) is { } sent)
                film.Misplaced.Add(new StageMisplaced(i, at, sent, true));
            _all[i] = (stood, place.Y, falls);
        }
    }

    private bool HasFloor(Vector3 under) => MapGround.FloorsAt(world, under).Exists(f => f.Height < under.Y);

    private bool ComesIn(int actor, Vector3 place, int at)
    {
        if (film.CameBy(actor) is not { } sent || film.Stage.PointAt(sent.Mark) is not { } mark)
            return false;
        var radius = film.Actors[actor].Radius;
        // It was set down already, so what's there is right under it. Where the set-down missed a floor that's there, as it can at a crease, it's seen whether they fall.
        var falls = !Body.SetDown(world, place, radius, null, place.Y).Grounded && MapGround.FloorsAt(world, place).Count == 0;
        var feet = place.Y - radius;
        if (!falls && (feet - mark.Y < Another || !MapGround.FloorsAt(world, mark).Exists(f => MathF.Abs(f.Height - mark.Y) < MarksOwn && f.Height < feet - MarksOwn)))
            return false;
        film.Misplaced.Add(new StageMisplaced(actor, at, sent, falls));
        return falls;
    }
}
