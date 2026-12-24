using System.Numerics;

namespace HBHT.Core.Cinematics;

/// <summary>A key of a track: what it comes to by a tick, which may itself move, as someone who's looked at does.</summary>
/// <param name="Cut">It's there at once, and nothing leads up to it.</param>
/// <param name="Steady">It comes to it from the key before in a straight line at a steady speed.</param>
public readonly record struct TrackKey(int Tick, Func<int, Vector3> Value, bool Cut = false, bool Steady = false)
{
    public TrackKey(int tick, Vector3 value, bool cut = false, bool steady = false) : this(tick, _ => value, cut, steady)
    {
    }
}

/// <summary>
/// Something of a composed shot by its keys (docs/systems/cinematics.md#composed-shots): what it is on any tick, worked out from the keys about it alone. Between two keys it goes by a cubic curve, through every key, from
/// rest at the first of a run to rest at the last, and no faster at a key than three times the slower of what it does on either side, so it never swings past one. A cut ends one run and starts the next.
/// </summary>
public sealed class ShotTrack
{
    private readonly List<TrackKey> _keys;

    /// <param name="keys">Its keys, in the order of their ticks.</param>
    /// <param name="cuts">The ticks on which there's a cut that no key of its own says: it stays as it was there, and goes on to its next key from that tick.</param>
    public ShotTrack(IEnumerable<TrackKey> keys, IEnumerable<int>? cuts = null)
    {
        _keys = [.. keys];
        foreach (var cut in cuts ?? [])
        {
            var after = _keys.FindIndex(k => k.Tick >= cut);
            if (after > 0 && _keys[after].Tick != cut)
                _keys.Insert(after, _keys[after - 1] with { Tick = cut, Cut = true });
        }
    }

    public bool IsEmpty => _keys.Count == 0;

    public Vector3 At(int tick)
    {
        var next = _keys.FindIndex(k => k.Tick > tick);
        if (next == 0)
            return _keys[0].Value(tick);
        var i = next < 0 ? _keys.Count - 1 : next - 1;
        if (next < 0 || _keys[next].Cut)
            return _keys[i].Value(tick);
        var (from, to) = (_keys[i], _keys[next]);
        var (a, b) = (from.Value(tick), to.Value(tick));
        float length = to.Tick - from.Tick;
        var u = (tick - from.Tick) / length;
        if (to.Steady)
            return Vector3.Lerp(a, b, u);
        var (m0, m1) = (Slope(i, tick) * length, Slope(next, tick) * length);
        var (u2, u3) = (u * u, u * u * u);
        return a * (2 * u3 - 3 * u2 + 1) + m0 * (u3 - 2 * u2 + u) + b * (3 * u2 - 2 * u3) + m1 * (u3 - u2);
    }

    /// <summary>How fast it goes through a key, a tick.</summary>
    private Vector3 Slope(int i, int tick)
    {
        if (i == 0 || i == _keys.Count - 1 || _keys[i].Cut || _keys[i + 1].Cut)
            return Vector3.Zero;
        var at = _keys[i].Value(tick);
        var (before, after) = (_keys[i - 1].Value(tick), _keys[i + 1].Value(tick));
        var (come, go) = ((at - before) / (_keys[i].Tick - _keys[i - 1].Tick), (after - at) / (_keys[i + 1].Tick - _keys[i].Tick));
        // Out of a straight run or into one, at that run's own speed.
        if (_keys[i].Steady)
            return _keys[i + 1].Steady ? Vector3.Zero : come;
        if (_keys[i + 1].Steady)
            return go;
        var slope = (after - before) / (_keys[i + 1].Tick - _keys[i - 1].Tick);
        var most = 3 * MathF.Min(come.Length(), go.Length());
        return slope.Length() <= most ? slope : most < 1e-9f ? Vector3.Zero : slope * (most / slope.Length());
    }
}
