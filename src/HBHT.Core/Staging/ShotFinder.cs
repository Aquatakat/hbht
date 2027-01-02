using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>Someone on a stage at the moment that a line is shown, as a shot is found by them.</summary>
/// <param name="Actor">Their place in the film.</param>
/// <param name="Centre">Their sphere's centre, and <paramref name="Radius"/> its radius as they're drawn.</param>
/// <param name="Height">How tall they're drawn.</param>
/// <param name="Aim">How the script aims a camera at them by name, or null for someone who's walking as the line's come to, whom it can only aim at a spot for.</param>
public sealed record StagePerson(int Actor, RecordId Entity, Vector3 Eyes, Vector3 Centre, float Radius, float Height, Vector2 Heading, ShotAim? Aim)
{
    /// <summary>How much larger than someone of a usual height they are, which the distances go by.</summary>
    internal float Size => Math.Clamp(Height / 1.8f, 0.5f, 4);

    internal Vector3 Feet => Centre - new Vector3(0, Radius, 0);

    /// <summary>The middle of their head, which a camera that goes round them keeps to (<see cref="Scripts.CutSceneActor.Head"/>).</summary>
    internal Vector3 Middle => Eyes - new Vector3(Heading.X, 0, Heading.Y) * Scripts.CutSceneActor.EyeForward;

    internal ShotSubject Head => new(Eyes, 0.24f * Size);
}

/// <summary>How much of whom a shot has, from close to wide.</summary>
public enum ShotSize
{
    /// <summary>One face.</summary>
    Close,
    /// <summary>One, from about the waist up.</summary>
    Medium,
    /// <summary>One, over another's shoulder.</summary>
    Shoulder,
    /// <summary>One, from head to foot.</summary>
    Full,
    /// <summary>Everyone who's to be in it, as near as holds them.</summary>
    Together,
    /// <summary>Everyone, with what's round them.</summary>
    Wide,
}

/// <summary>Where a shot is seen from, for what it's called.</summary>
public enum ShotAngle
{
    Level,
    Side,
    Above,
    Below,
}

/// <summary>A shot that fits a line.</summary>
/// <param name="Over">Over whose shoulder it is, by their place in the film.</param>
/// <param name="IsCrossing">Whether it's over the 180° line, where one holds.</param>
public sealed record FoundShot(ShotSize Size, ShotAngle Angle, Vector3 Eye, ShotAim Aim, int? Over = null, bool IsCrossing = false)
{
    /// <summary>How it moves, or null for one that's still. <see cref="Eye"/> is then where it's nearest, or halfway.</summary>
    public ShotMotion? Motion { get; init; }
}

/// <summary>How whoever picks a shot would have them all be.</summary>
/// <param name="Pitch">How far above the level they're seen from, in degrees, or null for level, high and low ones together.</param>
/// <param name="Far">How many times as far off as they'd be.</param>
public sealed record ShotWish(float? Pitch = null, float Far = 1);

/// <summary>
/// Finds the shots that a line could have (docs/systems/editor.md#the-shots-a-line-could-have): close-ups, shots over a shoulder, and ones with everyone in them, each tried against the stage, so that
/// what's offered has nothing in the way of a face, and no face behind the conversation box.
/// </summary>
/// <param name="drawn">What the stage's chunks draw, or null for its collision alone. It's only to be asked by one thread at a time.</param>
/// <param name="hasBox">Whether the conversation box is up, which faces are then kept above.</param>
public sealed class ShotFinder(IReadOnlyList<StagePerson> people, CollisionWorld world, VisibleWorld? drawn, bool hasBox)
{
    /// <summary>The most of one size that are offered.</summary>
    private const int Most = 8;

    private static readonly DialogueTuning Tuning = DialogueTuning.Default;

    private readonly Lens _lens = new(Tuning.FieldOfView, 4f / 3, Tuning.Margin) { Floor = hasBox ? Tuning.Floor : Tuning.Margin };

    /// <summary>The whole of the widest screen that's usual, for who mustn't be seen anywhere on it.</summary>
    private static readonly Lens Widest = new(Tuning.FieldOfView, 16f / 9, 1);

    /// <summary>A shot to be tried.</summary>
    /// <param name="Shows">Whose faces have to be seen.</param>
    /// <param name="Cost">How far it is from the best of its size.</param>
    private sealed record Try(FoundShot Shot, Shot View, StagePerson[] Shows, float Cost);

    /// <summary>Everyone who's to be seen on the stage as a line is shown.</summary>
    /// <param name="targets">Whom a camera can be aimed at there by name (<see cref="StageShot.Targets"/>).</param>
    public static IReadOnlyList<StagePerson> People(StageFilm film, StageSpan span, IReadOnlyList<ShotAim> targets)
    {
        if (span.Moment >= film.Frames.Count)
            return [];
        var people = new List<StagePerson>();
        foreach (var (i, body) in film.Frames[span.Moment].Bodies.Index())
        {
            if (body.Alpha == 0)
                continue;
            var who = film.Actors[i];
            var eyes = film.EyesOf(i, span.Moment);
            // Of two who are one entity, the script means the one that was brought in last.
            var aim = targets.FirstOrDefault(t => t.And is null && t.Entity == who.Entity && Vector3.Distance(t.At, eyes) < 0.5f);
            people.Add(new StagePerson(i, who.Entity, eyes, body.Position, who.Radius * who.Look.Scale, who.Look.Height * who.Look.Scale, body.Heading, aim));
        }
        return people;
    }

    /// <summary>The shots, from close to wide, the best of each size first.</summary>
    /// <param name="framed">Who may be in a shot, by their places in the film. All of them are in those of everyone, and anyone else is in none.</param>
    /// <param name="focus">Whom it's about, of those.</param>
    /// <param name="sides">The 180° line that holds, or null for none.</param>
    /// <param name="crosses">Whether shots over that are offered too, after those that aren't.</param>
    /// <param name="wish">How high and how far off they're to be, or null for as is best.</param>
    /// <param name="atSpot">Whether they're aimed at the spot where whoever it's about is, rather than at them, so that it's the same wherever they are as the line begins.</param>
    /// <param name="move">What they're to do, for <paramref name="ticks"/>. Each then fits all the way.</param>
    public IReadOnlyList<FoundShot> Find(IReadOnlyCollection<int> framed, IReadOnlyCollection<int> focus, ShotSides? sides = null, bool crosses = false, ShotMove move = ShotMove.Still, int ticks = 480, ShotWish? wish = null, bool atSpot = false)
    {
        var all = people.Where(p => framed.Contains(p.Actor)).ToList();
        var about = all.Where(p => focus.Contains(p.Actor)).ToList();
        if (about.Count == 0)
            return [];
        var without = people.Except(all).ToList();
        wish ??= new ShotWish();
        IEnumerable<Try> tries = about is [var one] ? Alone(one, wish).Concat(all.Where(p => p != one).SelectMany(p => OverShoulder(one, p, wish))) : [];
        if (all.Count > 1)
            tries = tries.Concat(Together(all, about, wish));
        if (atSpot)
            tries = tries.Select(t => t with { Shot = t.Shot with { Aim = ShotAim.Spot(t.Shot.Aim.At) } });
        if (move != ShotMove.Still)
        {
            // What the camera keeps to is the heads of those it's aimed at, as the game has it, and a spot is itself.
            tries = tries.SelectMany(t => ShotMotion.Of(move, t.View, t.Shot.Aim.Who is null ? t.Shot.Aim.At : about.Aggregate(Vector3.Zero, (sum, p) => sum + p.Middle) / about.Count, ticks)
                .Select((m, n) => t with { Shot = t.Shot with { Motion = m }, Cost = t.Cost + n * 0.01f }));
        }
        if (sides is { } line)
            tries = tries.Select(t => Views(t).Any(v => line.IsCrossedBy(v.Eye)) ? t with { Shot = t.Shot with { IsCrossing = true } } : t);
        return
        [
            .. tries.GroupBy(t => t.Shot.Size).OrderBy(g => g.Key)
                .SelectMany(g => Best(g.Where(t => !t.Shot.IsCrossing), without).Concat(crosses ? Best(g.Where(t => t.Shot.IsCrossing), without) : [])),
        ];
    }

    /// <summary>The best few of a size that fit, each unlike the others.</summary>
    private List<FoundShot> Best(IEnumerable<Try> tries, IReadOnlyList<StagePerson> without)
    {
        var best = new List<Try>();
        foreach (var next in tries.OrderBy(t => t.Cost + Untidy(t)))
        {
            if (best.Exists(b => IsLike(b, next)) || !Fits(next, without))
                continue;
            best.Add(next);
            if (best.Count == Most)
                break;
        }
        return [.. best.Select(b => b.Shot)];
    }

    /// <summary>What a shot costs for having people at its very edge, half in it.</summary>
    private float Untidy(Try shot) => 0.7f * people.Count(p => !shot.Shows.Contains(p) && p.Actor != shot.Shot.Over && ShotFraming.OnScreen(shot.View, p.Eyes, Widest) is var (x, y, depth) && depth > 0 && Math.Abs(x) is > 0.8f and < 1.25f && Math.Abs(y) < 1);

    /// <summary>Whether two shots are much the same: of the same thing, from about the same way and about as far off.</summary>
    private static bool IsLike(Try one, Try other)
    {
        const float Turn = 22, Far = 1.3f;
        var apart = Vector3.Dot(one.View.Forward, other.View.Forward);
        var (near, far) = (Math.Min(one.View.Distance, other.View.Distance), Math.Max(one.View.Distance, other.View.Distance));
        return one.Shot.Over == other.Shot.Over && one.Shot.Angle == other.Shot.Angle && apart > MathF.Cos(Degrees.ToRadians(Turn)) && far / Math.Max(near, 0.1f) < Far;
    }

    // ---- What's tried --------------------------------------------------------------------------------------------------------

    private static ShotAim AimAt(StagePerson who) => who.Aim ?? ShotAim.Spot(who.Eyes);

    /// <summary>A view of a place from some way round it, as far off as is given.</summary>
    /// <param name="front">Which way is 0 degrees round, from the place.</param>
    private static Shot From(Vector3 at, Vector2 front, float round, float pitch, float distance)
    {
        var (s, c) = MathF.SinCos(Degrees.ToRadians(round));
        var back = new Vector2(front.X * c - front.Y * s, front.X * s + front.Y * c);
        var (up, flat) = MathF.SinCos(Degrees.ToRadians(pitch));
        return Shot.Of(at + new Vector3(back.X * flat, up, back.Y * flat) * distance, at);
    }

    private static ShotAngle AngleOf(float round, float pitch) => pitch > 14 ? ShotAngle.Above : pitch < -8 ? ShotAngle.Below : Math.Abs(round) is > 70 and < 110 ? ShotAngle.Side : ShotAngle.Level;

    private static IEnumerable<Try> Alone(StagePerson who, ShotWish wish)
    {
        var aim = AimAt(who);
        foreach (var (size, distance) in new[] { (ShotSize.Close, 1.25f), (ShotSize.Medium, 2.2f), (ShotSize.Full, 5) })
        foreach (var pitch in wish.Pitch is { } one ? [one] : new[] { 3f, 20, -14 })
        foreach (var round in new[] { 30f, -30, 55, -55, 5, 85, -85 })
        {
            var view = From(aim.At, who.Heading, round, pitch, distance * who.Size * wish.Far);
            // Three quarters from the front is how a face is best seen.
            yield return new Try(new FoundShot(size, AngleOf(round, pitch), view.Eye, aim), view, [who], Math.Abs(Math.Abs(round) - 30) / 30 + (pitch == 3 || wish.Pitch is not null ? 0 : 1.4f));
        }
    }

    /// <summary>One over another's shoulder, from either side of them.</summary>
    private static IEnumerable<Try> OverShoulder(StagePerson who, StagePerson over, ShotWish wish)
    {
        var way = new Vector2(over.Eyes.X - who.Eyes.X, over.Eyes.Z - who.Eyes.Z);
        if (way.Length() is < 0.6f or > 14)
            yield break;
        way = Vector2.Normalize(way);
        var aim = AimAt(who);
        foreach (var side in new[] { 1, -1 })
        foreach (var (n, (back, across, rise)) in new[] { (Tuning.SnugShoulderBack, Tuning.SnugShoulderSide, Tuning.SnugShoulderRise), (Tuning.TightShoulderBack, Tuning.TightShoulderSide, Tuning.TightShoulderRise),
            (Tuning.ShoulderBack, Tuning.ShoulderSide, Tuning.ShoulderRise), (Tuning.TightShoulderBack * 0.6f, Tuning.TightShoulderSide * 1.3f, Tuning.TightShoulderRise) }.Index())
        {
            var aside = new Vector2(-way.Y, way.X) * side;
            var eye = over.Eyes + new Vector3(way.X * back + aside.X * across, rise, way.Y * back + aside.Y * across) * over.Size * wish.Far;
            if (wish.Pitch is { } pitch)
            {
                // As far from the face as it was, and the same way round.
                var (up, flat) = MathF.SinCos(Degrees.ToRadians(pitch));
                var off = eye - aim.At;
                var level = Vector2.Normalize(new Vector2(off.X, off.Z));
                eye = aim.At + new Vector3(level.X * flat, up, level.Y * flat) * off.Length();
            }
            // Another who has their back turned is still looked at, last.
            var behind = Vector2.Dot(who.Heading, way) < -0.2f ? 3 : 0;
            yield return new Try(new FoundShot(ShotSize.Shoulder, AngleOf(0, wish.Pitch ?? 0), eye, aim, over.Actor), Shot.Of(eye, aim.At), [who], n * 0.5f + behind);
        }
    }

    /// <summary>Everyone at once, from all round them.</summary>
    /// <param name="about">Whom it's aimed at, of them.</param>
    private IEnumerable<Try> Together(IReadOnlyList<StagePerson> all, IReadOnlyList<StagePerson> about, ShotWish wish)
    {
        var aim = about switch
        {
            [var one] => AimAt(one),
            [{ Aim: { } a }, { Aim: { } b }] => new ShotAim((a.At + b.At) / 2, a.Who, b.Who, a.Entity),
            _ => ShotAim.Spot(ShotFraming.Middle([.. about.Select(p => p.Head)])),
        };
        var size = all.Max(p => p.Size);
        List<ShotSubject> held = [.. all.Select(p => p.Head)];
        var shows = all.ToArray();
        foreach (var (kind, scale, nearest) in new[] { (ShotSize.Together, 1f, 2.6f), (ShotSize.Wide, 1.7f, 6.5f) })
        foreach (var pitch in wish.Pitch is { } set ? [set] : new[] { 5f, 22, -10 })
        for (var round = 0; round < 360; round += 15)
        {
            var way = From(aim.At, Vector2.UnitX, round, pitch, 1);
            var distance = Math.Max(ShotFraming.DistanceToHold(held, aim.At, way.Yaw, way.Pitch, _lens) * 1.02f, nearest * size);
            // One that has to be a long way off has nobody to be seen in it.
            if (distance > 30 * size)
                continue;
            var view = From(aim.At, Vector2.UnitX, round, pitch, distance * scale * wish.Far);
            // Faces turned to it, those it's about above all, and everyone apart from each other.
            var (turned, apart) = (0f, 1f);
            foreach (var p in all)
                turned += (1 - Facing(p, view.Eye)) * (about.Contains(p) ? 1 : 0.5f);
            for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++)
                apart = Math.Min(apart, Math.Abs(ShotFraming.OnScreen(view, all[i].Eyes, Widest).X - ShotFraming.OnScreen(view, all[j].Eyes, Widest).X));
            yield return new Try(new FoundShot(kind, AngleOf(0, pitch), view.Eye, aim), view, shows, turned / all.Count + Math.Max(0, 0.25f - apart) * 4 + (pitch == 5 || wish.Pitch is not null ? 0 : 0.6f));
        }
    }

    /// <summary>How far someone is turned to a place: 1 when they face it, and -1 with their back to it.</summary>
    private static float Facing(StagePerson who, Vector3 to) => new Vector2(to.X - who.Eyes.X, to.Z - who.Eyes.Z) is var way && way.LengthSquared() > 1e-6f ? Vector2.Dot(who.Heading, Vector2.Normalize(way)) : 0;

    // ---- Whether it fits ------------------------------------------------------------------------------------------------------

    /// <summary>What a shot looks like on its way: once for one that's still.</summary>
    private static IEnumerable<Shot> Views(Try shot)
    {
        const int Parts = 6;
        return shot.Shot.Motion is not { } motion ? [shot.View] : Enumerable.Range(0, Parts + 1).Select(i => motion.At(motion.Ticks * (float)i / Parts)).Select(v => Shot.Of(v.Eye, v.Aim));
    }

    private bool Fits(Try shot, IReadOnlyList<StagePerson> without) => Views(shot).All(v => Fits(shot, v, without));

    private bool Fits(Try shot, Shot view, IReadOnlyList<StagePerson> without)
    {
        var eye = view.Eye;
        foreach (var p in people)
        {
            if (FromAxis(p, eye) < Math.Max(p.Radius, 0.3f * p.Size) + 0.15f)
                return false;
        }
        // Nor is anyone to loom at the side of it, but for the one whose shoulder it's over.
        foreach (var p in people)
        {
            if (p.Actor != shot.Shot.Over && !shot.Shows.Contains(p) && Vector3.Distance(eye, p.Eyes) is var near && near < 1.7f * p.Size && near < view.Distance && Vector3.Dot(p.Eyes - eye, view.Forward) > 0)
                return false;
        }
        if (IsInSomething(eye))
            return false;
        foreach (var (i, who) in shot.Shows.Index())
        {
            if (!ShotFraming.Holds(view, who.Head with { Radius = who.Head.Radius * 0.8f }, _lens) || IsBlocked(eye, who.Eyes, i == 0 ? Tuning.EyeRadius : 0.05f)
                || people.Any(p => p != who && Hides(p, eye, who.Eyes, p.Actor == shot.Shot.Over ? 0.5f : 1)))
                return false;
        }
        foreach (var p in without)
        {
            var (x, y, depth) = ShotFraming.OnScreen(view, p.Eyes, Widest);
            if (depth > 0 && Math.Abs(x) < 1.05f && Math.Abs(y) < 1.05f && !IsBlocked(eye, p.Eyes, 0.02f))
                return false;
        }
        return true;
    }

    private bool IsBlocked(Vector3 eye, Vector3 at, float radius) => SpherePhysics.Blocked(world, at, eye, radius, skipSeeThrough: true) || SpherePhysics.Blocked(world, eye, at, 0.05f, skipSeeThrough: true)
        || drawn?.Raycast(at, eye, out _, out _, out _) == true;

    /// <summary>Whether a place is right against a wall, the ground or something that's drawn, which the camera would see into.</summary>
    private bool IsInSomething(Vector3 eye)
    {
        const float Clear = 0.25f;
        foreach (var way in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            var (from, to) = (eye - way * Clear, eye + way * Clear);
            if (drawn?.Raycast(from, to, out _, out _, out _) == true || SpherePhysics.Blocked(world, from, to, 0.02f, skipSeeThrough: true) || SpherePhysics.Blocked(world, to, from, 0.02f, skipSeeThrough: true))
                return true;
        }
        return false;
    }

    /// <summary>How far a place is from someone's upright, from their feet to their eyes.</summary>
    private static float FromAxis(StagePerson who, Vector3 at) => Vector3.Distance(at, at with { X = who.Centre.X, Z = who.Centre.Z, Y = Math.Clamp(at.Y, who.Feet.Y, Math.Max(who.Feet.Y, who.Eyes.Y)) });

    /// <summary>Whether someone stands across the line from the camera to a face.</summary>
    /// <param name="scale">How much of them counts.</param>
    private static bool Hides(StagePerson who, Vector3 eye, Vector3 face, float scale)
    {
        var line = face - eye;
        var flat = line.X * line.X + line.Z * line.Z;
        // Where the line comes nearest to their upright, seen from above.
        var along = flat < 1e-6f ? 0.5f : ((who.Centre.X - eye.X) * line.X + (who.Centre.Z - eye.Z) * line.Z) / flat;
        return along is > 0 and < 1 && FromAxis(who, eye + line * along) < Math.Max(who.Radius * 0.8f, 0.28f * who.Size) * scale;
    }
}
