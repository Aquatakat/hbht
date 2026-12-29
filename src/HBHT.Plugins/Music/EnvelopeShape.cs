namespace HBHT.Plugins.Music;

/// <summary>
/// An envelope that an instrument's notes were made with, worked out from them. A tick's volume is <c>note volume × envelope / 16</c>, rounded down, with both from 0 to 64, so each tick of each note leaves the envelope a few
/// values that it can have been, and notes that agree on some have one envelope. Its pan is as FastTracker II has it, around the note's own.
/// </summary>
/// <param name="valuesFor">The least and the most that an envelope can have been for a tick to be heard as it is, at a note's own volume or pan. The least is over the most where it can't.</param>
internal sealed class EnvelopeShape(Func<byte, int, (int Low, int High)> valuesFor)
{
    public const int Most = 64;
    private readonly List<(int Low, int High)> _ticks = [];

    public static EnvelopeShape OfVolume() => new((heard, volume) =>
        ((heard * 16 + volume - 1) / volume, heard == 255 ? Most : Math.Min(((heard + 1) * 16 - 1) / volume, Most)));

    public static EnvelopeShape OfPan() => new((heard, pan) =>
    {
        var (low, high) = (Most + 1, -1);
        for (var value = 0; value <= Most; value++)
            if (PanAt(pan, value) == heard)
                (low, high) = (Math.Min(low, value), value);
        return (low, high);
    });

    /// <summary>Where a note is heard from, of its own pan and what its envelope's at.</summary>
    public static int PanAt(int pan, int envelope) => Math.Clamp(pan + (envelope - 32) * (128 - Math.Abs(pan - 128)) / 32, 0, 255);

    /// <summary>Whether a note can be of this envelope at a volume or a pan, and if so narrows the envelope down by it.</summary>
    /// <param name="most">How many of its ticks to go by.</param>
    public bool Take(ReadOnlySpan<byte> heard, int level, int most = int.MaxValue)
    {
        if (!CanTake(heard, level, most))
            return false;
        for (var i = 0; i < Math.Min(heard.Length, most); i++)
        {
            var (low, high) = valuesFor(heard[i], level);
            if (i < _ticks.Count)
                _ticks[i] = (Math.Max(low, _ticks[i].Low), Math.Min(high, _ticks[i].High));
            else
                _ticks.Add((low, high));
        }
        return true;
    }

    public bool CanTake(ReadOnlySpan<byte> heard, int level, int most = int.MaxValue)
    {
        for (var i = 0; i < Math.Min(heard.Length, most); i++)
        {
            var (low, high) = valuesFor(heard[i], level);
            if (low > high || i < _ticks.Count && Math.Max(low, _ticks[i].Low) > Math.Min(high, _ticks[i].High))
                return false;
        }
        return true;
    }

    /// <summary>
    /// The volume a note was likeliest played at and its envelope, by it alone: the one whose envelope goes through all of it with the fewest points, and of those the quietest, or null where there's no envelope for it at any.
    /// </summary>
    public static (int Volume, EnvelopeShape Shape)? Likeliest(byte[] heard)
    {
        (int Volume, EnvelopeShape Shape)? best = null;
        var fewest = int.MaxValue;
        for (var volume = 1; volume <= Most; volume++)
            if (OfVolume() is var shape && shape.Take(heard, volume))
            {
                var points = shape._ticks.TrueForAll(t => t.High == Most) ? 0 : Points([.. shape._ticks])?.Count ?? int.MaxValue;
                if (best is null || points < fewest)
                    (best, fewest) = ((volume, shape), points);
            }
        return best;
    }

    /// <summary>One that comes near to a note which no envelope is quite right for.</summary>
    public static EnvelopeShape Near(byte[] heard, int volume)
    {
        var shape = OfVolume();
        foreach (var tick in heard)
            shape._ticks.Add(Math.Min((tick * 16 + volume - 1) / volume, Most) is var value ? (value, value) : default);
        return shape;
    }

    /// <summary>Whether a note of a volume envelope, let go at a tick, dies away as it's heard to by an instrument's fade.</summary>
    public static bool FadesTo(XmEnvelope? envelope, ReadOnlySpan<byte> heard, int volume, int letGo, int fadeOut)
    {
        var fade = 65536L;
        for (var i = letGo + 1; i < heard.Length; i++)
        {
            fade = Math.Max(fade - fadeOut * 2, 0);
            if (heard[i] != Math.Min(volume * (envelope?.At(i) ?? Most) * fade >> 20, 255))
                return false;
        }
        return true;
    }

    /// <summary>
    /// The envelope with the fewest points that goes through all of it, or null where it does nothing all the way. It goes round a part of it where that takes fewer than 12. Where none does, it's as near as they come, and
    /// <paramref name="off"/> says by how much in 64ths.
    /// </summary>
    /// <param name="nothing">The value that does nothing.</param>
    public XmEnvelope? Fit(int nothing, out int off)
    {
        off = 0;
        if (_ticks.TrueForAll(t => t.Low <= nothing && nothing <= t.High))
            return null;
        if (Points([.. _ticks]) is { } whole)
            return new XmEnvelope(whole);
        if (Round() is { } round)
            return round;
        for (off = 1; ; off *= 2)
        {
            var slack = off;
            if (Points([.. _ticks.Select(t => (Math.Max(t.Low - slack, 0), Math.Min(t.High + slack, Most)))]) is { } points)
                return new XmEnvelope(points);
        }
    }

    // One that goes round: to a start, and then what's from it to an end over and over.
    private XmEnvelope? Round()
    {
        var tried = 0;
        for (var length = 2; length <= _ticks.Count / 2 && tried < 20; length++)
        {
            // It goes round from the first tick after which each is as the one a round later.
            var start = _ticks.Count - length;
            while (start > 0 && Meet(_ticks[start - 1], _ticks[start - 1 + length]) is not null)
                start--;
            if (start + length * 2 > _ticks.Count)
                continue;
            var once = _ticks.Take(start + length).ToArray();
            var isOne = true;
            for (var i = start + length; i < _ticks.Count && isOne; i++)
            {
                var at = start + (i - start) % length;
                if (Meet(once[at], _ticks[i]) is { } both)
                    once[at] = both;
                else
                    isOne = false;
            }
            if (!isOne)
                continue;
            tried++;
            // What's at its end is never heard, as it's at its start by then.
            var into = start == 0 ? [] : Points(once[..(start + 1)], isToEnd: true);
            var round = Points([.. once[start..], (0, Most)], isToEnd: true);
            if (into is null || round is null || start > 0 && into[^1].Item2 != round[0].Item2)
                continue;
            var points = into.Concat(round.Skip(start > 0 ? 1 : 0).Select(p => (p.Item1 + start, p.Item2))).ToList();
            if (points.Count <= XmFile.MostPoints)
                return new XmEnvelope(points, Loop: (Math.Max(into.Count - 1, 0), points.Count - 1));
        }
        return null;

        static (int, int)? Meet((int Low, int High) a, (int Low, int High) b) =>
            (Math.Max(a.Low, b.Low), Math.Min(a.High, b.High)) is var (low, high) && low <= high ? (low, high) : null;
    }

    private static List<(int, int)>? Points((int Low, int High)[] ticks, bool isToEnd = false)
    {
        // The furthest that each number of points can come, breadth first, and where each came from.
        var from = new Dictionary<(int Tick, int Value), (int, int)?>();
        var edge = new List<(int Tick, int Value)>();
        for (var y = ticks[0].Low; y <= ticks[0].High; y++)
        {
            from[(0, y)] = null;
            edge.Add((0, y));
        }
        for (var n = 1; n <= XmFile.MostPoints; n++)
        {
            foreach (var end in edge)
                if (isToEnd ? end.Tick == ticks.Length - 1 : Holds(ticks, end))
                {
                    var points = new List<(int, int)>();
                    for ((int, int)? p = end; p is { } its; p = from[its])
                        points.Insert(0, its);
                    if (points.Count == 1 && !isToEnd)
                        points.Add((end.Tick + 1, end.Value));
                    return points;
                }
            var next = new List<(int Tick, int Value)>();
            foreach (var start in edge)
                foreach (var end in Reach(ticks, start))
                    if (from.TryAdd(end, start))
                        next.Add(end);
            edge = [.. next.OrderByDescending(p => p.Tick).Take(60)];
        }
        return null;
    }

    private static bool Holds((int Low, int High)[] ticks, (int Tick, int Value) at)
    {
        for (var i = at.Tick; i < ticks.Length; i++)
            if (at.Value < ticks[i].Low || at.Value > ticks[i].High)
                return false;
        return true;
    }

    // Every point that a line from one comes to through all that's between.
    private static IEnumerable<(int Tick, int Value)> Reach((int Low, int High)[] ticks, (int Tick, int Value) start)
    {
        var (least, most) = (double.MinValue, double.MaxValue);
        for (var x = start.Tick + 1; x < ticks.Length; x++)
        {
            double by = x - start.Tick;
            // What's on the way is rounded towards the start, so a line may be up to a whole one past it.
            least = Math.Max(least, (ticks[x].Low - start.Value - (ticks[x].Low <= start.Value ? 1 : 0)) / by);
            most = Math.Min(most, (ticks[x].High - start.Value + (ticks[x].High >= start.Value ? 1 : 0)) / by);
            if (least > most)
                yield break;
            for (var y = ticks[x].Low; y <= ticks[x].High; y++)
            {
                var isThrough = true;
                for (var i = start.Tick + 1; i < x && isThrough; i++)
                    isThrough = XmEnvelope.Between(start, (x, y), i) is var value && value >= ticks[i].Low && value <= ticks[i].High;
                if (isThrough)
                    yield return (x, y);
            }
        }
    }
}
