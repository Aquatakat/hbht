using System.Globalization;
using System.Numerics;
using HBHT.Core.Staging;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>What a composed shot's camera is to be aimed at.</summary>
/// <param name="At">Where that is, in the map set.</param>
/// <param name="Who">Whom of the cast, by their key, whom it then follows; or null for the spot.</param>
public readonly record struct ShotAimed(Vector3 At, string? Who = null);

/// <summary>What the author would have a camera aimed at: whoever is in the middle of the view, which is the usual, someone, or the spot.</summary>
public readonly record struct ShotAimChoice(bool IsSpot = false, string? Who = null);

/// <summary>What setting a shot's camera on a tick would do to its keys: what a key there is to say, where null is left as it is.</summary>
/// <param name="Tick">The tick the key's to be at.</param>
/// <param name="Was">The tick of the key that it's a change to, or null for a new one. It's another only for one at the shot's start, which goes to its first picture.</param>
/// <param name="Position">Where the camera is, in the shot's coordinates, as <paramref name="Aim"/> is.</param>
/// <param name="AimAt">Whom it's aimed at, in place of a spot.</param>
/// <param name="Steady">Whether a new key is come to steadily, as it's put in a stretch that is.</param>
/// <param name="Shows">What the camera sees on the tick once it's done.</param>
public sealed record ShotKeyPlan(int Tick, int? Was, Vector3? Position, Vector3? Aim, string? AimAt, float? Fov, float? Roll, bool Steady, ShotView Shows)
{
    /// <summary>Whether it changes anything.</summary>
    public bool IsChange => Was is null || Position is not null || Aim is not null || AimAt is not null || Fov is not null || Roll is not null;

    /// <summary>Whether it's a new key that has the camera as it is already, and so holds it there.</summary>
    public bool IsHeld { get; init; }

    /// <summary>The camera with this done.</summary>
    public ShotCamera Of(ShotCamera camera)
    {
        var keys = camera.Path.ToList();
        var key = Was is { } was ? keys.First(k => k.Tick == was) : new ShotCameraKey(Tick, Easing: Steady ? ShotEasing.None : ShotEasing.Smooth);
        keys.Remove(key);
        keys.Add(key with
        {
            Tick = Tick,
            Position = Position ?? key.Position,
            Aim = Aim ?? (AimAt is null ? key.Aim : null),
            AimAt = AimAt ?? (Aim is null ? key.AimAt : null),
            Fov = Fov ?? key.Fov,
            Roll = Roll ?? key.Roll,
        });
        return camera with { Path = [.. keys.OrderBy(k => k.Tick)] };
    }

    /// <summary>What it would do, in words: "New key at 2.0 s: place, aimed at Oriana".</summary>
    /// <param name="nameOf">What one of the cast is called, by their key.</param>
    public string Says(Func<string, string> nameOf)
    {
        var at = string.Create(CultureInfo.InvariantCulture, $"{Tick / 60f:0.0#} s");
        if (!IsChange)
            return $"The key at {at} has this view already";
        var what = ShotKeys.Says(new ShotCameraKey(Tick, Position, Aim, AimAt, Fov, Roll), nameOf);
        return Was is null ? IsHeld ? $"New key at {at} that holds it as it is: {what}" : $"New key at {at}: {what}" : $"Changes the key at {at}: {what}";
    }
}

/// <summary>
/// Setting a composed shot's camera from a view of its place (docs/systems/editor.md#setting-it-from-the-view): what the view is aimed at, and what a key has to say for the shot to show just that on its tick.
/// </summary>
public static class ShotSight
{
    /// <summary>How near and how far a spot is that's looked at. With nothing there, it's as far as <see cref="Usual"/>.</summary>
    private const float Nearest = 0.5f, Furthest = 60, Usual = 12;

    // What's as good as the same: a place, a way to look as the sine of what's between them, and degrees.
    private const float SamePlace = 1e-3f, SameWay = 2e-4f, SameDegrees = 0.006f;

    /// <summary>What a view is aimed at.</summary>
    /// <param name="view">The view, whose aim is only which way it looks.</param>
    /// <param name="choice">What the author would have, or by default whoever is near its middle, and with no one there, the spot.</param>
    public static ShotAimed Aimed(ShotPlay play, int tick, ShotView view, ShotAimChoice choice = default)
    {
        if (choice.Who is { } who && play.Cast.FirstOrDefault(a => a.Key == who) is { } chosen)
            return new ShotAimed(chosen.AimAt(tick), who);
        var now = play.ViewAt(tick);
        var isNow = IsLike(now, view);
        // As it is already, whoever happens to be there.
        if (isNow && !choice.IsSpot && AimKeyAt(play, tick) is { AimAt: { } already } && play.Cast.FirstOrDefault(a => a.Key == already) is { } their && Vector3.Distance(their.AimAt(tick), now.Aim) < SamePlace)
            return new ShotAimed(now.Aim, already);
        if (isNow && (choice.IsSpot || AimKeyAt(play, tick)?.Aim is not null))
            return new ShotAimed(now.Aim);
        var way = Vector3.Normalize(view.Aim - view.Eye);
        if (!choice.IsSpot)
        {
            var there = play.Cast.Where(a => a.IsThere).ToList();
            if (StageShot.InMiddle(view.Eye, way, [.. there.Select(a => a.AimAt(tick))]) is >= 0 and var i)
                return new ShotAimed(there[i].AimAt(tick), there[i].Key);
        }
        return new ShotAimed(view.Eye + way * Math.Clamp(play.Stage.HitFrom(view.Eye, way) ?? Usual, Nearest, Furthest));
    }

    /// <summary>
    /// What to have a key on a tick say for the shot to show a view there: only what's another than it is, as what a key leaves out goes on by those about it. A new one that would say nothing holds all of it as it is. A
    /// key that's there already goes on saying what it does.
    /// </summary>
    /// <param name="tick">One of the shot's pictures, from 1.</param>
    /// <param name="aimed">What it's aimed at, which is what it'll look at, wherever the view did.</param>
    public static ShotKeyPlan PlanOf(ShotPlay play, int tick, ShotView view, ShotAimed aimed)
    {
        var (path, origin, now) = (play.Shot.Camera.Path, play.Stage.Origin, play.ViewAt(tick));
        var key = ShotKeys.KeyAt(path, tick);
        var (place, spot) = (Round(view.Eye - origin), Round(aimed.At - origin));
        var (fov, roll) = (Degrees(view.Fov), Degrees(view.Roll));
        var (eye, aim) = (origin + place, aimed.Who is null ? origin + spot : aimed.At);
        var shows = new ShotView(eye, aim, fov, roll);

        var isMoved = Vector3.Distance(now.Eye, view.Eye) > SamePlace;
        var its = AimKeyAt(play, tick);
        var isAimed = aimed.Who is { } who ? its?.AimAt == who && Vector3.Distance(now.Aim, aimed.At) < SamePlace : its?.AimAt is null && IsSameWay(now.Aim - eye, aim - eye);
        var plan = new ShotKeyPlan(tick, key?.Tick, isMoved ? place : null, isAimed || aimed.Who is not null ? null : spot, isAimed ? null : aimed.Who,
            Math.Abs(now.Fov - fov) > SameDegrees ? fov : null, Math.Abs(now.Roll - roll) > SameDegrees ? roll : null, key is null && IsSteadyAt(play, tick), shows);
        var all = plan with { Position = place, Aim = aimed.Who is null ? spot : null, AimAt = aimed.Who, Fov = fov, Roll = roll };
        if (key is null && plan is { Position: null, Aim: null, AimAt: null, Fov: null, Roll: null })
        {
            plan = all with { IsHeld = true };
            // What nothing says is as it usually is anyway.
            if (path.All(k => k.Fov is null) && Math.Abs(fov - ShotPlay.UsualFov) < SameDegrees)
                plan = plan with { Fov = null };
            if (path.All(k => k.Roll is null) && Math.Abs(roll) < SameDegrees)
                plan = plan with { Roll = null };
        }
        if (!plan.IsChange)
            return plan;
        // One that was passed over and now isn't takes up what it says of the rest too.
        return IsLike(play.WithCamera(plan.Of(play.Shot.Camera)).ViewAt(tick), shows) ? plan : all;
    }

    /// <summary>Whether two views show the same.</summary>
    public static bool IsLike(ShotView a, ShotView b) => Vector3.Distance(a.Eye, b.Eye) <= SamePlace && IsSameWay(a.Aim - a.Eye, b.Aim - b.Eye) && Math.Abs(a.Fov - b.Fov) <= SameDegrees && Math.Abs(a.Roll - b.Roll) <= SameDegrees;

    private static bool IsSameWay(Vector3 a, Vector3 b) => Vector3.Dot(a, b) > 0 && Vector3.Cross(Vector3.Normalize(a), Vector3.Normalize(b)).Length() < SameWay;

    /// <summary>The key whose aim the camera has on a tick: the last that says any by then, or the first of all.</summary>
    private static ShotCameraKey? AimKeyAt(ShotPlay play, int tick)
    {
        var aims = play.Followed.Where(k => k.Aim is not null || k.AimAt is not null).ToList();
        return aims.LastOrDefault(k => k.Tick <= tick) ?? aims.FirstOrDefault();
    }

    private static bool IsSteadyAt(ShotPlay play, int tick) => play.Followed.Any(k => k.Tick < tick) && play.Followed.FirstOrDefault(k => k.Tick > tick) is { Easing: ShotEasing.None, Cut: false };

    /// <summary>A place as a record has it, to a tenth of a millimetre of a man's height or so.</summary>
    internal static Vector3 Round(Vector3 at) => new(Round(at.X), Round(at.Y), Round(at.Z));

    internal static float Round(float n) => (float)(Math.Round((double)n, 4) + 0.0);

    private static float Degrees(float n) => (float)(Math.Round((double)n, 2) + 0.0);
}
