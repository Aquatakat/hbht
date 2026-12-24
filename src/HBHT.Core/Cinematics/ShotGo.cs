using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>How someone's sent to a place.</summary>
public enum ShotGoWay
{
    /// <summary>They set off on the tick, and are there as soon as their own walk takes them.</summary>
    SetOff,

    /// <summary>They're there by the tick, having set off as late as their own walk lets them.</summary>
    ThereBy,

    /// <summary>They're there at once on the tick, and were where they were till then.</summary>
    AtOnce,
}

/// <summary>What sending one of a composed shot's cast somewhere would do to their path.</summary>
/// <param name="Tick">The tick it's done at.</param>
/// <param name="Keys">The keys to put in, each a tick and a place. One that's there on its tick has its place changed.</param>
/// <param name="Gone">The ticks of the keys that go, as where they were going by them is another place now.</param>
/// <param name="Mark">The tick of the key that has them there.</param>
/// <param name="Walk">The way they'd walk, or null for none.</param>
/// <param name="Last">The tick of the shot's last picture.</param>
public sealed record ShotGoPlan(string Who, ShotGoWay Way, int Tick, IReadOnlyList<ShotPathKey> Keys, IReadOnlyList<int> Gone, int Mark, ShotWalk? Walk, int Last)
{
    /// <summary>Whether it changes anything.</summary>
    public bool IsChange { get; init; } = true;

    /// <summary>The tick they can set off on, where that's later, as something they do carries them till then.</summary>
    public int? Leaves { get; init; }

    /// <summary>Why they can't be there by then, in words after their name, or null where they can.</summary>
    public string? Cant { get; init; }

    /// <summary>Whether it's where they are from the start, or till they first go anywhere.</summary>
    public bool IsStart { get; init; }

    /// <summary>What it would do, in words.</summary>
    /// <param name="name">What they're called.</param>
    public string Says(string name)
    {
        if (Cant is not null)
            return $"{name} {Cant}";
        if (!IsChange)
            return Mark > Tick ? $"{name} is on the way there already" : $"{name} is there already";
        var at = CinematicTimeline.Seconds(Tick);
        var instead = Gone.Count > 0 ? ", in place of where they were going" : "";
        if (IsStart)
            return $"{name} is there from the start";
        if (Way == ShotGoWay.AtOnce)
            return $"{name} is there at once at {at}, and where they were till then";
        if (Way == ShotGoWay.SetOff && Leaves is { } leaves)
            return $"{name} sets off at {CinematicTimeline.Seconds(leaves)}, once what carries them is over, and is {(Mark > Last ? "still on the way as the shot ends" : $"there at {CinematicTimeline.Seconds(Mark)}")}{instead}";
        if (Way == ShotGoWay.SetOff)
            return Mark > Last ? $"{name} sets off at {at}{instead}, and is still on the way as the shot ends" : $"{name} sets off at {at} and is there at {CinematicTimeline.Seconds(Mark)}{instead}";
        return Walk is null ? $"{name} is there by {at}" : $"{name} is there by {at}, setting off at {CinematicTimeline.Seconds(Math.Max(0, Walk.From))}{(Walk.Fit == ShotPace.Own ? "" : $": {Walk.Says(name).TrimEnd('.')}")}";
    }
}

/// <summary>Sending someone in a composed shot to a place that's seen, or putting them there (docs/systems/editor.md#sending-them-somewhere).</summary>
public static class ShotGo
{
    // How fast someone goes whose own pace can't be known, as a man walks, and how fast what flies or is a thing does, a second.
    private const float Usual = 1.4f, Glide = 2;

    // The least anyone goes: less isn't walked.
    private const float Stir = 0.05f;

    /// <summary>What it would do to send someone to a spot.</summary>
    /// <param name="tick">One of the shot's pictures, from 1.</param>
    /// <param name="spot">Where on the ground, in the map set. What isn't on foot goes as high over it as it is over where it is.</param>
    /// <param name="last">The tick of the shot's last picture.</param>
    public static ShotGoPlan PlanOf(ShotPlay play, string who, int tick, Vector3 spot, ShotGoWay way, int last)
    {
        var actor = play.Cast.First(a => a.Key == who);
        var (origin, places) = (play.Stage.Origin, actor.Member.Path.Where(k => k.Position is not null).OrderBy(k => k.Tick).ToList());
        var here = Local(actor.At(tick).Feet);
        if (!actor.OnFoot)
            spot.Y = play.Stage.GroundAt(here + origin) is { } ground ? spot.Y + Math.Max(0, here.Y + origin.Y - ground) : here.Y + origin.Y;
        var to = Local(spot);
        // A key at the start is as good as one on the first picture.
        var on = places.FirstOrDefault(k => k.Tick == tick) ?? (tick == 1 ? places.FirstOrDefault(k => k.Tick == 0) : null);
        var before = places.LastOrDefault(k => k.Tick < tick && k != on);
        var next = places.FirstOrDefault(k => k.Tick > tick);
        var isGoing = next is { Cut: false } && (on ?? before) is { } from && Far(from.Position!.Value, next.Position!.Value) >= Stir;
        var (walk, run) = actor.Paces;
        var own = walk > 0 ? walk : run > 0 ? run : Usual;

        if (way != ShotGoWay.SetOff && before is null)
        {
            // Nothing's before it, so it's where they are till they go anywhere.
            var first = on ?? places.FirstOrDefault();
            return Plan([new ShotPathKey(first?.Tick ?? tick, to)], [], first?.Tick ?? tick, null) with { IsStart = true, IsChange = first is null || Vector3.Distance(first.Position!.Value, to) > 1e-3f };
        }
        if (way == ShotGoWay.AtOnce)
        {
            var at = on?.Tick ?? tick;
            List<ShotPathKey> keys = [new ShotPathKey(at, to, Cut: true)];
            // What they were on the way to comes after the cut, so they go as far as they'd have come.
            if (on is null && isGoing && tick - 1 > before!.Tick)
                keys.InsertRange(0, actor.KeysTill(tick - 1, before));
            return Plan(keys, [], at, null) with { IsChange = on is null || !on.Cut || Vector3.Distance(on.Position!.Value, to) > 1e-3f };
        }
        if (way == ShotGoWay.ThereBy)
        {
            var at = on?.Tick ?? tick;
            // They'll have been carried from there by whatever does that till then, and can't set off before it's over.
            var carries = actor.Carries(at).Where(c => c.To > before!.Tick && c.From < at).ToList();
            var stood = Local(carries.Exists(c => c.From < before!.Tick) ? actor.FreeAt(before!.Tick).Feet : actor.PlaceOf(before!)) is var kept && Far(kept, before!.Position!.Value) < 1e-3f ? before.Position.Value : kept;
            foreach (var carry in carries.Where(c => c.From >= before.Tick))
                stood += carry.Way[^1] - carry.Way[0];
            var free = carries.Count == 0 ? before!.Tick : actor.FreeAt(carries[^1].From).Tick;
            if (actor.OnFoot && carries.Count > 0 && free >= at)
                return Plan([], [], at, null) with { IsChange = false, Cant = $"can't be there by {CinematicTimeline.Seconds(at)}: what they do carries them till {CinematicTimeline.Seconds(free)}" };
            var length = Far(stood, to);
            var stops = next is null || next.Cut || Far(to, next.Position!.Value) < Stir;
            List<ShotPathKey> keys = [new ShotPathKey(at, to)];
            var setsOff = Math.Max(before!.Tick, free);
            if (actor.OnFoot && on is null && length >= Stir)
            {
                // They stand till they've to go. Where there's no time for that, they go from where they last were at once.
                var late = Math.Max(at - ShotWalk.TicksFor(length, own, stops ? 2 : 1), carries.Count > 0 ? free : int.MinValue);
                if (late > before.Tick + 1)
                {
                    keys.Insert(0, new ShotPathKey(late, before.Position));
                    setsOff = late;
                }
            }
            var isFresh = setsOff != before.Tick || !actor.Walks.Any(w => w.To == before.Tick) || before.Cut;
            return Plan(keys, [], at, actor.OnFoot && length >= Stir ? new ShotWalk(setsOff, at, length, (isFresh ? 1 : 0) + (stops ? 1 : 0), walk, run) : null)
                with { IsChange = on is null || on.Cut || Vector3.Distance(on.Position!.Value, to) > 1e-3f };
        }

        // From where they are, whatever they were about to do.
        var (leaves, set) = actor.FreeAt(tick);
        here = Local(set);
        if (Far(here, to) < Stir && Math.Abs(here.Y - to.Y) < Stir)
            return Plan([], [], tick, null) with { IsChange = false };
        var gone = isGoing ? new List<int> { next!.Tick } : [];
        if (before is null && on is null && next is not null)
            gone = [next.Tick];
        var fresh = leaves > tick || (on is not null ? !actor.Walks.Any(w => w.To == on.Tick) : !isGoing);
        int Arrives(bool stops) => leaves + (actor.OnFoot ? ShotWalk.TicksFor(Far(here, to), own, (fresh ? 1 : 0) + (stops ? 1 : 0)) : Math.Clamp((int)(Vector3.Distance(here, to) / Glide * Cadence.TicksPerSecond), 30, 600));
        var there = Arrives(stops: true);
        ShotPathKey? After() => places.FirstOrDefault(k => k.Tick > there && !gone.Contains(k.Tick));
        if (After() is { Cut: false } then && Far(to, then.Position!.Value) >= Stir)
            there = Arrives(stops: false);
        gone.AddRange(places.Select(k => k.Tick).Where(t => t > tick && t <= there && !gone.Contains(t)));
        var ends = After() is not { Cut: false } later || Far(to, later.Position!.Value) < Stir;
        List<ShotPathKey> way_ = on is not null ? [] : before is null ? [new ShotPathKey(tick, here)] : actor.KeysTill(tick, before);
        way_.Add(new ShotPathKey(there, to));
        // It's what they do as it is.
        if (on is not null && gone is [var only] && only == there && places.First(k => k.Tick == only) is { Cut: false } same && Vector3.Distance(same.Position!.Value, to) < 1e-3f)
            return Plan([], [], there, null) with { IsChange = false };
        return Plan(way_, gone, there, actor.OnFoot ? new ShotWalk(leaves > tick ? leaves : on?.Tick ?? tick, there, Far(here, to), (fresh ? 1 : 0) + (ends ? 1 : 0), walk, run) : null) with { Leaves = leaves > tick ? leaves : null };

        Vector3 Local(Vector3 at) => ShotSight.Round(at - origin);
        ShotGoPlan Plan(IReadOnlyList<ShotPathKey> keys, IReadOnlyList<int> goes, int mark, ShotWalk? walked) => new(who, way, tick, keys, goes, mark, walked, last);
        static float Far(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
    }

    /// <summary>What it would do to send several there: the first to the spot, and the rest as they stand about them.</summary>
    public static IReadOnlyList<ShotGoPlan> PlanOf(ShotPlay play, IReadOnlyList<string> whos, int tick, Vector3 spot, ShotGoWay way, int last)
    {
        var there = whos.Where(w => play.Cast.Any(a => a.Key == w)).Select(w => (Who: w, At: play.Cast.First(a => a.Key == w).At(tick).Feet)).ToList();
        return [.. there.Select(t =>
        {
            var at = spot + new Vector3(t.At.X - there[0].At.X, 0, t.At.Z - there[0].At.Z);
            return PlanOf(play, t.Who, tick, t.Who == there[0].Who ? spot : at with { Y = play.Stage.GroundAt(at) ?? at.Y }, way, last);
        })];
    }

    /// <summary>
    /// Where on the ground a view is looked at, or a point of it is: what's there, or at a wall, the floor before it. Null where there's no ground there. A scene by itself has none, so there it's level with a height.
    /// </summary>
    /// <param name="way">Which way, of any length.</param>
    /// <param name="level">The height, in the map set.</param>
    public static Vector3? SpotOf(ShotStage stage, Vector3 eye, Vector3 way, float level)
    {
        const float Furthest = 200, Beside = 0.5f, On = 0.15f;
        way = Vector3.Normalize(way);
        if (stage.Zone is null)
        {
            var far = (level - eye.Y) / way.Y;
            return float.IsFinite(far) && far is > 0 and < Furthest ? eye + way * far : eye + way * 4 is var ahead ? ahead with { Y = level } : null;
        }
        if (stage.HitFrom(eye, way) is not { } hit || hit > Furthest)
            return null;
        var at = eye + way * hit;
        if (stage.GroundAt(at) is { } ground && MathF.Abs(ground - at.Y) < On)
            return at with { Y = ground };
        // Before it, by as much as someone needs to stand.
        var flat = new Vector2(way.X, way.Z);
        if (flat.Length() > 0.05f)
        {
            flat = Vector2.Normalize(flat) * Math.Min(Beside, hit);
            at -= new Vector3(flat.X, 0, flat.Y);
        }
        return stage.HitFrom(at, -Vector3.UnitY) is { } down && stage.GroundAt(at - Vector3.UnitY * down) is { } floor ? at with { Y = floor } : null;
    }

    /// <summary>The spot, or where someone of the cast stands there, one beside it, so that people who are put in one after another don't stand in each other.</summary>
    /// <param name="eye">Where it's looked at from, which has them side by side.</param>
    public static Vector3 ClearOf(ShotPlay play, int tick, Vector3 spot, Vector3 eye)
    {
        const float Room = 0.7f, Step = 0.9f;
        var feet = play.Cast.Where(a => a.IsThere).Select(a => a.At(tick).Feet).ToList();
        var way = new Vector2(spot.X - eye.X, spot.Z - eye.Z);
        var right = way.Length() < 1e-3f ? Vector3.UnitX : Vector3.Normalize(new Vector3(-way.Y, 0, way.X));
        for (var i = 0; i < 12; i++)
        {
            var at = spot + right * (Step * ((i + 1) / 2) * (i % 2 == 0 ? 1 : -1));
            var ground = play.Stage.GroundAt(at);
            if (play.Stage.Zone is not null && (ground is null || MathF.Abs(ground.Value - spot.Y) > 0.5f))
                continue;
            at.Y = ground ?? at.Y;
            if (feet.TrueForAll(f => Vector3.Distance(f, at) >= Room))
                return at;
        }
        return spot;
    }
}
