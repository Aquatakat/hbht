using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A time that an animation takes someone in a composed shot over the ground.</summary>
/// <param name="From">The tick it begins, which is its cue's.</param>
/// <param name="To">The last tick that it takes them anywhere, or the shot's last.</param>
/// <param name="Way">Where their feet are, on each of those.</param>
/// <param name="Goes">How far ahead of them it has taken them by then, or behind them for less than nothing.</param>
/// <param name="BreaksOff">Whether it stops them on the way somewhere, and <paramref name="HoldsUp"/> whether they'd somewhere to go while it goes on.</param>
public sealed record ShotCarry(int From, int To, IReadOnlyList<Vector3> Way, float Goes, bool BreaksOff, bool HoldsUp);

// Animations that carry whoever plays them (docs/systems/cinematics.md#carried-by-an-animation).
public sealed partial class ShotActor
{
    /// <summary>How far from where it begins an animation has to end to be going somewhere, at the actor's own size: the game's gestures and nearly all its blows come back nearer than that.</summary>
    private const float Somewhere = 0.1f;

    /// <summary>As far as anything's played to find where someone goes: five minutes.</summary>
    private const int Furthest = 5 * 60 * Cadence.TicksPerSecond;

    private sealed class Carrying
    {
        public required ShotCue Cue { get; init; }
        public required int From { get; init; }
        public int To { get; set; }

        /// <summary>Where the root was on the last tick, along the way it goes.</summary>
        public required float Root { get; set; }

        /// <summary>How far it took them on this tick, how far since where they started from or were put, and how far in all.</summary>
        public float Step { get; set; }
        public float Gone { get; set; }
        public float Total { get; set; }
        public Vector3 Start { get; set; }
        public Vector2 Way { get; set; }
        public List<Vector3> Feet { get; } = [];

        /// <summary>The ticks that it's been played through on.</summary>
        public List<int> Ends { get; } = [];
        public bool IsOver { get; set; }
        public bool BreaksOff { get; set; }
        public bool HoldsUp { get; set; }
    }

    /// <summary>A way that was walked, as far as it was.</summary>
    private sealed record Trod(int From, int Goal, int To, float Length, int Rests);

    private readonly List<Carrying> _carried = [];
    private readonly List<Trod> _trod = [];
    private Carrying? _carrying;
    private ShotCue? _begun;

    // On foot: whether they aren't where their keys have them, where they are, since when, and the leg they walk on from there.
    private bool _isOff;
    private Vector3 _stood;
    private int _free;
    private int? _onward;

    // Since when they've stood, and the way they came.
    private (int Since, Vector2 Way)? _came;

    // In the air: how far off their way they are, where that is without it, and how it goes.
    private Vector2 _off, _wayInTheAir;
    private Vector3 _inTheAir;

    private bool? _mayBeCarried;

    /// <summary>Whether any of their cues carries them. Where they are is known without playing anything if none does.</summary>
    private bool MayBeCarried => _mayBeCarried ??= _motion is not null && (Member.Cues ?? []).Any(c => GoesBy(c) is not null);

    // ---- What an animation does ----------------------------------------------------------------------------------------

    private IReadOnlyList<Vector3>? RootOf(int state) =>
        _motion!.Machine.Actor.StateAt(state) is { } s && _motion.Clips.Clip(s.Animation) is { Root: { Count: > 1 } root } clip ? root.Count > clip.Length ? [.. root.Take(clip.Length)] : root : null;

    private float RootAt(int state, int clock) => _motion!.Machine.Actor.StateAt(state) is { } s && _motion.Clips.Clip(s.Animation)?.Root is { Count: > 0 } root ? root[Math.Clamp(clock, 1, root.Count) - 1].Z : 0;

    private bool Carries(ShotCue cue, int state)
    {
        if (cue.Carries == ShotCarries.Never || cue.Request is not { } request || RootOf(state) is not { Count: > 0 } root)
            return false;
        if (cue.Carries == ShotCarries.Always)
            return root.Any(p => MathF.Abs(p.Z - root[0].Z) > 1e-3f);
        return Requests.Number(request) is not (Body.Walk or Body.Run or Body.Sneak) && MathF.Abs(root[^1].Z - root[0].Z) >= Somewhere;
    }

    /// <summary>How far ahead one of their cues takes them, once through, or back for less than nothing; or null for one that they play where they stand.</summary>
    public float? GoesBy(ShotCue cue) => _motion is not null && cue.Request is { } request && _motion.Machine.Actor.StateFor(Requests.Number(request)) is { } state && Carries(cue, state) && RootOf(state) is { } root
        ? (root[^1].Z - root[0].Z) * Scale : null;

    // ---- Being carried ---------------------------------------------------------------------------------------------------

    /// <summary>What carries them on a tick, once their cue has been played to it, moved on by as much as its root went; or null for nothing.</summary>
    private Carrying? Carried(int tick, bool performs)
    {
        if (!performs)
            return _carrying = null;
        var (state, clock) = (_motion!.State, _motion.Frame);
        if (_begun != _cue)
        {
            _begun = _cue;
            _carrying = Carries(_cue!, state) ? new Carrying { Cue = _cue!, From = tick, Root = RootAt(state, clock) } : null;
        }
        else if (_carrying is { IsOver: true })
        {
            _carrying = null;
        }
        else if (_carrying is { } goes)
        {
            // As it begins again its root is back where it began, and they aren't.
            var root = RootAt(state, clock);
            goes.Step = clock == 1 ? 0 : (root - goes.Root) * Scale;
            (goes.Root, goes.Gone, goes.Total) = (root, goes.Gone + goes.Step, goes.Total + goes.Step);
        }
        if (_carrying is { } now && clock >= _motion.StateLength)
        {
            now.Ends.Add(tick);
            now.IsOver = now.Cue.Mode == ShotCueMode.Held;
        }
        return _carrying;
    }

    /// <summary>Whether they've somewhere to walk to on a tick, by their keys.</summary>
    private bool IsDue(int tick) => _onFoot && IsWalked(_places.FindLastIndex(k => k.Tick <= tick));

    private (Vector3 Feet, Walk? Walk) OverTheGround(int tick, bool cut, Carrying? by)
    {
        if (by is not null && by.From < tick)
        {
            // A mark whose time comes meanwhile is let go by, but one that has them there at once does.
            var put = _places.Find(k => k.Cut && k.Tick == tick);
            var at = put is not null ? _origin + put.Position!.Value : new Vector3(by.Start.X + by.Way.X * by.Gone, _feet.Y, by.Start.Z + by.Way.Y * by.Gone);
            return (Grounded(at, put is not null, cut), null);
        }
        return _isOff && Onward(tick, cut) is { } onward ? onward : Trodden(tick, cut);
    }

    /// <summary>Where someone is who was carried off their way: where they were left, or on their way from there to the next mark that's somewhere else. Null once they're where their keys have them again.</summary>
    private (Vector3 Feet, Walk? Walk)? Onward(int tick, bool cut)
    {
        var leg = _places.FindLastIndex(k => k.Tick <= tick);
        if (_onward is { } was && was != leg || leg >= 0 && _places[leg] is { Cut: true } put && put.Tick == tick)
        {
            (_isOff, _onward) = (false, null);
            return null;
        }
        if (!IsWalked(leg))
            return (Grounded(_stood with { Y = _feet.Y }, false, cut), null);
        _onward = leg;
        var (to, start, end) = (_origin + _places[leg + 1].Position!.Value, Math.Max(_free, _places[leg].Tick), _places[leg + 1].Tick);
        var length = new Vector2(to.X - _stood.X, to.Z - _stood.Z).Length();
        if (length < Stride)
            return (Grounded(Vector3.Lerp(_stood, to, (float)(tick - start) / (end - start)) with { Y = _feet.Y }, false, cut), null);
        var after = 0f;
        for (var next = leg + 1; IsWalked(next); next++)
            after += Length(next);
        var (at, walk) = Along(_stood, to, length, start, end, tick, setsOff: true, Stops(leg), after);
        return (Grounded(at with { Y = _feet.Y }, false, cut), walk);
    }

    /// <summary>Where what flies, or is an actor by itself, is: on its way, and as far off that as it's been carried, which it makes up for by the next key that has it somewhere else.</summary>
    private (Vector3 Feet, Walk? Walk) InTheAir(int tick, Carrying? by)
    {
        var at = _place.IsEmpty ? _origin : _place.At(tick);
        (_wayInTheAir, _inTheAir) = (new Vector2(at.X - _inTheAir.X, at.Z - _inTheAir.Z), at);
        var key = _places.FindLastIndex(k => k.Tick <= tick);
        var isOn = key >= 0 && _places[key].Tick == tick;
        if (isOn && _places[key].Cut)
            _off = default;
        else if (by is not null)
            _off += by.Way * by.Step;
        else if (isOn && Goes(key - 1))
            _off = default;
        else if (Goes(key) && _places[key + 1].Tick - tick is var left)
            _off *= left / (left + 1f);
        return (at + new Vector3(_off.X, 0, _off.Y), null);

        bool Goes(int leg) => leg >= 0 && leg + 1 < _places.Count && !_places[leg + 1].Cut && Vector3.Distance(_places[leg].Position!.Value, _places[leg + 1].Position!.Value) > 1e-4f;
    }

    /// <summary>Keeps what's to be known of a tick for those after it, once where they are and how they face on it are.</summary>
    private void Follow(int tick, bool cut, Walk? walk)
    {
        if (!MayBeCarried)
            return;
        if (walk is not null)
        {
            _came = (tick + 1, walk.Way);
            if (_trod is not [.., var last] || (last.From, last.Goal) != (walk.From, walk.To))
                _trod.Add(new Trod(walk.From, walk.To, walk.To, walk.Length, (walk.SetsOff ? 1 : 0) + (walk.Stops ? 1 : 0)));
        }
        if (_carrying is not { } by)
            return;
        if (by.From == tick)
        {
            _carried.Add(by);
            (by.Start, by.Way, by.BreaksOff) = (_feet, _heading, walk is { Gone: > 0 });
            if (walk is not null)
                _trod[^1] = _trod[^1] with { To = tick, Length = walk.Gone, Rests = walk.SetsOff ? 1 : 0 };
            (_isOff, _onward) = (true, null);
        }
        else if (cut)
        {
            // It goes on from there, the way they face there.
            (by.Start, by.Way, by.Gone) = (_feet, _heading, 0);
        }
        by.HoldsUp |= IsDue(tick);
        by.To = tick;
        by.Feet.Add(_feet);
        (_stood, _free) = (_feet, tick);
    }

    /// <summary>Whether they're being carried with somewhere to walk to, once it's over.</summary>
    private bool IsHeldUp(int tick) => _onFoot && _carrying is { } by && by.From < tick && IsDue(tick);

    /// <summary>The way they face then: not yet the way they'll go, but as they did, or as a key since says.</summary>
    private Vector2 HeldUp(int tick) =>
        _ways.LastOrDefault(k => k.Tick <= tick && k.Tick >= (_came?.Since ?? int.MinValue)) is { Facing: { } way } ? Vector2.Normalize(new Vector2(way.X, way.Z)) : _heading;

    // ---- For whoever asks where they go ------------------------------------------------------------------------------------

    private IReadOnlyList<ShotWalk> WalksPlayed()
    {
        if (_places.Count == 0)
            return [];
        At(Math.Min(_places[^1].Tick, Furthest));
        return [.. _trod.Where(t => t.To > t.From && t.Length > 0).Select(t => new ShotWalk(t.From, t.To, t.Length, t.Rests, Paces.Walk, Paces.Run) { Goal = t.Goal })];
    }

    /// <summary>When their animations carry them, by the end of the shot, in order.</summary>
    /// <param name="last">The tick of the shot's last picture.</param>
    public IReadOnlyList<ShotCarry> Carries(int last)
    {
        if (!MayBeCarried)
            return [];
        At(Math.Min(last, Furthest));
        return [.. _carried.Where(c => c.From <= last).Select(c => new ShotCarry(c.From, Math.Min(c.To, last), [.. c.Feet.Take(last - c.From + 1)], c.Total, c.BreaksOff, c.HoldsUp))];
    }

    private IReadOnlyList<IReadOnlyList<Vector3>> WaysPlayed(int last)
    {
        const int Apart = 6;
        if (_onFoot)
            return [.. Walks.Select(w => (IReadOnlyList<Vector3>)[.. Enumerable.Range(w.From, w.To - w.From + 1).Where(t => (t - w.From) % Apart == 0 || t == w.To).Select(t => At(t).Feet)])];
        var (ways, way) = (new List<IReadOnlyList<Vector3>>(), new List<Vector3>());
        var carries = Carries(last);
        for (var tick = _places.Count > 0 ? _places[0].Tick : 0; _places.Count > 0 && tick <= Math.Min(_places[^1].Tick, Furthest); tick++)
        {
            if (Member.Path.Any(k => k.Cut && k.Tick == tick) || carries.Any(c => c.From < tick && tick <= c.To))
                End();
            if (way.Count == 0 || tick % Apart == 0 || _places.Exists(k => k.Tick == tick) || carries.Any(c => c.From == tick))
                way.Add(At(tick).Feet);
        }
        End();
        return ways;

        void End()
        {
            if (way.Count > 1 && way.Exists(p => Vector3.Distance(p, way[0]) > 0.01f))
                ways.Add(way);
            way = [];
        }
    }

    /// <summary>When someone who's to go somewhere from a tick can set off, and where from: on it, or once what carries them then is over.</summary>
    internal (int Tick, Vector3 Feet) FreeAt(int tick)
    {
        var at = At(tick).Feet;
        if (_carried.FindLast(c => c.From <= tick && tick <= c.To) is not { } by)
            return (tick, at);
        for (var to = tick; to < tick + Furthest && by.To >= to && !by.Ends.Exists(e => e >= tick); to++)
            At(to + 1);
        var free = by.Ends.Exists(e => e >= tick) ? by.Ends.Find(e => e >= tick) : by.To;
        return (free, At(free).Feet);
    }

    /// <summary>
    /// Where a key that says a place has them, in the map set: there, but for one that only says that they stay in the place that the one before it had them in. Someone who's been carried from there stays where they were left.
    /// </summary>
    internal Vector3 PlaceOf(ShotPathKey key)
    {
        var at = _origin + key.Position!.Value;
        if (_onFoot)
            at.Y = _ground(at) ?? at.Y;
        var i = _places.FindIndex(k => k.Tick == key.Tick);
        return MayBeCarried && i > 0 && !key.Cut && key.Tick <= Furthest && Vector3.Distance(_places[i - 1].Position!.Value, key.Position.Value) < Stride ? FreeAt(key.Tick).Feet : at;
    }

    /// <summary>
    /// The keys that have what they do till a tick be as it is, whatever they're to do from then on: where they are on the way somewhere, on the tick and as anything carried them off from there; and for someone who stands, that they
    /// stay in the place the key before has them in, from which they'll have been carried as before.
    /// </summary>
    /// <param name="before">The last key before it that says a place.</param>
    internal List<ShotPathKey> KeysTill(int tick, ShotPathKey before)
    {
        if (!_onFoot)
        {
            At(tick);
            return [new ShotPathKey(tick, Local(_place.At(tick)))];
        }
        if (!MayBeCarried)
            return [new ShotPathKey(tick, Local(At(tick).Feet))];
        var keys = new List<ShotPathKey>();
        foreach (var walk in Walks.Where(w => w.To < w.Goal && w.From >= before.Tick && w.To <= tick && w.To - 1 > before.Tick))
            keys.Add(new ShotPathKey(walk.To - 1, Local(At(walk.To - 1).Feet)));
        keys.Add(new ShotPathKey(tick, Walks.Any(w => w.From < tick && tick < w.To) ? Local(At(tick).Feet) : keys.Count > 0 ? keys[^1].Position : before.Position));
        return keys;

        Vector3 Local(Vector3 at) => ShotSight.Round(at - _origin);
    }
}
