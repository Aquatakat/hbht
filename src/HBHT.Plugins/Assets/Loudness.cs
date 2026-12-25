namespace HBHT.Plugins.Assets;

/// <summary>
/// How loud something sounds, by the measure that broadcasters and streaming services go by (ITU-R BS.1770-4, in LUFS): weighted as an ear hears it, and over what isn't near silence. A sound of less than 0.4 seconds is measured as though
/// silence followed.
/// </summary>
public sealed class Loudness
{
    private const double Offset = -0.691, Quietest = -70, Beneath = -10;

    private readonly int _channels, _hop;
    private readonly Filter[] _shelf, _high;
    private readonly List<double> _hops = [];
    private double _sum;
    private int _in;

    public Loudness(int rate, int channels)
    {
        (_channels, _hop) = (channels, rate / 10);
        (_shelf, _high) = ([.. Enumerable.Range(0, channels).Select(_ => Filter.Shelf(rate))], [.. Enumerable.Range(0, channels).Select(_ => Filter.High(rate))]);
    }

    /// <summary>The furthest a sample is from nothing, 1 being full scale.</summary>
    public float Peak { get; private set; }

    /// <summary>Takes in what comes next, a sample of each channel's in turn.</summary>
    public void Add(ReadOnlySpan<float> samples)
    {
        for (var i = 0; i + _channels <= samples.Length; i += _channels)
        {
            for (var c = 0; c < _channels; c++)
            {
                var sample = samples[i + c];
                Peak = Math.Max(Peak, Math.Abs(sample));
                var heard = _high[c].Next(_shelf[c].Next(sample));
                _sum += heard * heard;
            }
            if (++_in < _hop)
                continue;
            _hops.Add(_sum);
            (_sum, _in) = (0, 0);
        }
    }

    /// <summary>How loud what's been taken in is, in LUFS, or negative infinity for silence.</summary>
    public double Measure()
    {
        const int Hops = 4;
        List<double> hops = _in > 0 || _hops.Count == 0 ? [.. _hops, _sum] : [.. _hops];
        while (hops.Count < Hops)
            hops.Add(0);
        var blocks = Enumerable.Range(0, hops.Count - Hops + 1).Select(i => (hops[i] + hops[i + 1] + hops[i + 2] + hops[i + 3]) / (Hops * (double)_hop)).Where(p => Of(p) > Quietest).ToList();
        if (blocks.Count == 0)
            return double.NegativeInfinity;
        var gate = Of(blocks.Average()) + Beneath;
        return Of(blocks.Where(p => Of(p) > gate).Average());
    }

    private static double Of(double power) => Offset + 10 * Math.Log10(power);

    private sealed class Filter(double b0, double b1, double b2, double a1, double a2)
    {
        private double _x1, _x2, _y1, _y2;

        public double Next(double x)
        {
            var y = b0 * x + b1 * _x1 + b2 * _x2 - a1 * _y1 - a2 * _y2;
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }

        // The standard gives these at 48,000 Hz alone. They're worked out from what they were made of, so that any rate is measured the same.
        public static Filter Shelf(int rate)
        {
            const double Q = 0.7071752369554196;
            var k = Math.Tan(Math.PI * 1681.974450955533 / rate);
            var high = Math.Pow(10, 3.999843853973347 / 20);
            var band = Math.Pow(high, 0.4996667741545416);
            var a0 = 1 + k / Q + k * k;
            return new Filter((high + band * k / Q + k * k) / a0, 2 * (k * k - high) / a0, (high - band * k / Q + k * k) / a0, 2 * (k * k - 1) / a0, (1 - k / Q + k * k) / a0);
        }

        public static Filter High(int rate)
        {
            const double Q = 0.5003270373238773;
            var k = Math.Tan(Math.PI * 38.13547087602444 / rate);
            var a0 = 1 + k / Q + k * k;
            return new Filter(1, -2, 1, 2 * (k * k - 1) / a0, (1 - k / Q + k * k) / a0);
        }
    }
}
