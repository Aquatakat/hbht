using HBHT.Plugins.Records;
using HBHT.Plugins;

namespace HBHT.Core.Actors;

/// <summary>What's on a face at a moment (docs/formats/actors.md#expressions): how much of each expression there is, from 0 to 1. While one eases into another there are two or more.</summary>
public sealed class FaceMix(IReadOnlyList<(RecordId Expression, float Strength)> parts)
{
    public IReadOnlyList<(RecordId Expression, float Strength)> Parts { get; } = parts;

    /// <summary>How much of one there is.</summary>
    public float Of(RecordId expression)
    {
        foreach (var (its, strength) in Parts)
        {
            if (its == expression)
                return strength;
        }
        return 0;
    }
}

/// <summary>An expression that someone is told to have, from a tick on.</summary>
/// <param name="Ticks">How many ticks they take to come to it, or 0 for at once.</param>
/// <param name="Expression">The expression, or null for none.</param>
/// <param name="Strength">How much of it, from 0 to 1.</param>
public sealed record ExpressionCue(int Tick, int Ticks, RecordId? Expression, float Strength)
{
    /// <summary>What's on the face once it's been come to.</summary>
    internal FaceMix? Whole { get; } = Expression is { } its && Strength > 0 ? new FaceMix([(its, Strength)]) : null;
}

/// <summary>What a face has been told to show so far. As with a head's looks (<see cref="HeadLooks"/>), what's on it on a tick comes of the ticks alone.</summary>
public static class ExpressionCues
{
    /// <summary>How long a face takes to come to something where nobody says, in ticks: a quarter of a second.</summary>
    public const int UsualTicks = 15;

    /// <summary>What's on a face on a tick, or null for nothing.</summary>
    /// <param name="cues">What it's told, in the order of their ticks.</param>
    public static FaceMix? At(IReadOnlyList<ExpressionCue> cues, int tick)
    {
        var from = cues.Count - 1;
        while (from >= 0 && tick < cues[from].Tick + cues[from].Ticks)
            from--;
        var whole = from < 0 ? null : cues[from].Whole;
        if (from + 1 >= cues.Count || cues[from + 1].Tick > tick)
            return whole;
        var mix = whole?.Parts.ToList() ?? [];
        for (var i = from + 1; i < cues.Count && cues[i].Tick <= tick; i++)
        {
            var share = HeadLooks.Eased((float)(tick - cues[i].Tick) / Math.Max(1, cues[i].Ticks));
            mix = [.. mix.Select(m => (m.Expression, m.Strength * (1 - share)))];
            if (cues[i].Expression is not { } its)
                continue;
            var at = mix.FindIndex(m => m.Expression == its);
            if (at < 0)
                mix.Add((its, cues[i].Strength * share));
            else
                mix[at] = (its, mix[at].Strength + cues[i].Strength * share);
        }
        return mix.Any(m => m.Strength > 0) ? new FaceMix(mix) : null;
    }
}

/// <summary>What's on the face of someone who's told as things go: a cut-scene's actor, or whoever talks in trek.</summary>
public sealed class FaceShown
{
    private readonly List<ExpressionCue> _cues = [];
    private int _tick;

    /// <summary>What's on it now, or null for nothing.</summary>
    public FaceMix? Now { get; internal set; }

    /// <summary>Has it come to an expression from now on, or to none. The one it's already coming to goes on, as a menu's setup is run again each time the talk comes back to it.</summary>
    internal void Tell(RecordId? expression, float strength, int ticks)
    {
        var last = _cues.Count > 0 ? _cues[^1] : null;
        if (last is null ? expression is null : last.Expression == expression && (expression is null || last.Strength == strength))
            return;
        _cues.Add(new ExpressionCue(_tick, Math.Max(0, ticks), expression, strength));
    }

    internal void Step()
    {
        if (_cues.Count > 0)
        {
            Now = ExpressionCues.At(_cues, _tick);
            while (_cues.Count > 1 && _tick >= _cues[1].Tick + _cues[1].Ticks)
                _cues.RemoveAt(0);
            if (_cues is [{ Expression: null } none] && _tick >= none.Tick + none.Ticks)
                _cues.Clear();
        }
        _tick++;
    }
}

/// <summary>
/// When eyes blink by themselves: at uneven times, one every four seconds or so, which come of a number and the tick alone. The game's own random numbers are left as they are, so that a tape and a save play as they would have, and a
/// composed shot is the same on a tick whichever was shown before it.
/// </summary>
public static class Blinking
{
    private const int Every = 240, Shuts = 4, Shut = 2, Opens = 6, Whole = Shuts + Shut + Opens;

    /// <summary>How far shut they are on a tick, from 0 to 1.</summary>
    /// <param name="seed">Whose they are, so that no two people blink together.</param>
    public static float At(uint seed, int tick)
    {
        // Not all at the start of the same four seconds, either.
        var at = (long)tick + Mixed(seed, uint.MaxValue) % Every;
        var window = Math.DivRem(at, Every, out var into);
        if (into < 0)
            (window, into) = (window - 1, into + Every);
        var gone = (int)into - (int)(Mixed(seed, (uint)window) % (Every - Whole));
        return gone switch
        {
            < 0 or >= Whole => 0,
            < Shuts => (gone + 1f) / Shuts,
            < Shuts + Shut => 1,
            _ => 1 - (gone - Shuts - Shut + 1f) / (Opens + 1),
        };
    }

    /// <summary>A number for somebody, of what tells them from others.</summary>
    public static uint SeedOf(params ReadOnlySpan<int> of)
    {
        var seed = 0x9E3779B9u;
        foreach (var n in of)
            seed = Mixed(seed, (uint)n);
        return seed;
    }

    /// <summary>A number for somebody, by a name that tells them from others: the same each time the game is run.</summary>
    public static uint SeedOf(string name)
    {
        var seed = 0x811C9DC5u;
        foreach (var c in name)
            seed = (seed ^ c) * 0x01000193;
        return Mixed(seed, 0);
    }

    private static uint Mixed(uint a, uint b)
    {
        var x = ((ulong)a << 32 | b) + 0x9E3779B97F4A7C15;
        x = (x ^ x >> 30) * 0xBF58476D1CE4E5B9;
        x = (x ^ x >> 27) * 0x94D049BB133111EB;
        return (uint)(x ^ x >> 31);
    }
}
