using System.Collections.Concurrent;
using System.Numerics;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Audio;

/// <summary>
/// One play of a <see cref="Recording"/>: its samples read as they're wanted, round its loop if it goes on, and brought to the engine's rate. What's read is the loop unrolled, so the join is only the next sample to it. Its volume and pan
/// are worked out as a sequence's are: a mono one is a track in the middle, and a stereo one two, one at each side.
/// </summary>
internal sealed class RecordingVoice : IDisposable
{
    // How much is read at a time, in its own samples.
    private const int Block = 2048;

    private readonly Recording _of;
    private readonly bool _loops;
    private readonly double _step;
    private readonly Kernel? _kernel;
    private readonly int _before, _after;
    private readonly float[] _left, _right, _read;
    private readonly int _glide, _dies;
    private RecordingReader? _reader;
    private int _next, _had, _over = int.MaxValue;
    private double _at;

    // By channel of it, how much goes to each side, and where that's gliding to.
    private Vector4 _gains, _steps;
    private int _ramp;

    public RecordingVoice(Recording of, bool loops, int rate, byte volume, byte pan)
    {
        (_of, _loops, _step) = (of, loops, (double)of.Rate / rate);
        // At the same rate its samples are played as they are.
        _kernel = of.Rate == rate ? null : Kernel.For(_step);
        (_before, _after) = _kernel is { } kernel ? (kernel.Half - 1, kernel.Half) : (0, 0);
        _left = new float[_before + _after + 1 + Block];
        _right = of.Channels == 2 ? new float[_left.Length] : _left;
        _read = new float[Block * of.Channels];
        (_glide, _dies) = (Math.Max(1, rate / 60), Math.Max(1, rate / 200));
        Put(0);
        Set(volume, pan);
        // It begins as it was made to begin.
        (_gains, _ramp) = (_gains + _steps * _ramp, 0);
    }

    /// <summary>Whether it's stopped, and is only dying away, over a few thousandths of a second so as not to click.</summary>
    public bool IsDying { get; private set; }

    /// <summary>Whether it stands still, unheard, as through a pause.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Whether there's no more of it to be heard.</summary>
    public bool IsOver => _at >= _over || IsDying && _ramp == 0;

    public void Set(byte volume, byte pan)
    {
        if (IsDying)
            return;
        // As the envelope mixer squares a sequence's.
        var level = volume / 255f * (volume / 255f) * _of.Gain;
        var to = _of.Channels == 2 ? new Vector4(Side(AudioEngine.FinalPan(pan, 0)), 0, 0) + Second(Side(AudioEngine.FinalPan(pan, 0xFF))) : new Vector4(Side(AudioEngine.FinalPan(pan, 0x80)), 0, 0);
        Glide(to * level, _glide);

        static Vector2 Side(byte pan)
        {
            var angle = Math.Clamp((pan - 1) / 253f, 0, 1) * MathF.PI / 2;
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        static Vector4 Second(Vector2 side) => new(0, 0, side.X, side.Y);
    }

    public void Die()
    {
        Glide(Vector4.Zero, _dies);
        IsDying = true;
    }

    private void Glide(Vector4 to, int over)
    {
        if (_ramp == 0 && to == _gains)
            return;
        (_steps, _ramp) = ((to - _gains) / over, over);
    }

    /// <summary>Goes on by so much of it, unheard.</summary>
    public void Skip(double seconds)
    {
        var frame = _played + (long)Math.Round(seconds * _of.Rate);
        if (!_loops && frame >= _of.Frames)
        {
            _over = 0;
            return;
        }
        Put(frame);
        if (frame > 0)
        {
            // From the middle of it, it comes in as a change of volume does.
            var to = _gains + _steps * _ramp;
            _gains = Vector4.Zero;
            Glide(to, _dies);
        }
    }

    // Which sample of the loop unrolled the place 0 of what's read is, less what's before it.
    private long _start;

    private long _played => _start + (long)_at;

    private void Put(long frame)
    {
        _next = _loops ? _of.Wrap(frame) : (int)frame;
        _start = frame - _before;
        (_had, _at, _over) = (_before, _before, int.MaxValue);
        _left.AsSpan(0, _before).Clear();
        _right.AsSpan(0, _before).Clear();
        _isPut = false;
    }

    // Whether what's read next is where the reader is.
    private bool _isPut;

    private void Fill()
    {
        // What's still wanted goes to the front.
        var gone = (int)_at - _before;
        if (gone > 0)
        {
            _left.AsSpan(gone, _had - gone).CopyTo(_left);
            if (_right != _left)
                _right.AsSpan(gone, _had - gone).CopyTo(_right);
            _had -= gone;
            _at -= gone;
            _start += gone;
            if (_over != int.MaxValue)
                _over -= gone;
        }
        while (_had < _left.Length)
        {
            var more = _over == int.MaxValue ? ReadOn(_left.Length - _had) : 0;
            if (more > 0)
            {
                _had += more;
                continue;
            }
            // Silence after it.
            if (_over == int.MaxValue)
                _over = _had;
            _left.AsSpan(_had).Clear();
            _right.AsSpan(_had).Clear();
            _had = _left.Length;
        }
    }

    private int ReadOn(int most)
    {
        try
        {
            for (var tries = 0; tries < 2; tries++)
            {
                var end = _loops ? _of.Loop.End : _of.Frames;
                if (_loops && _next >= end)
                    (_next, _isPut) = (_of.Loop.Start, false);
                if (_next >= end)
                    return 0;
                _reader ??= _of.Open();
                if (!_isPut)
                {
                    _reader.Seek(_next);
                    _isPut = true;
                }
                var into = _read.AsSpan(0, Math.Min(Math.Min(most, Block), end - _next) * _of.Channels);
                var had = _reader.Read(into);
                if (had == 0)
                {
                    // It's shorter than it said.
                    if (!_loops)
                        return 0;
                    _next = end;
                    continue;
                }
                if (_of.Channels == 1)
                    into[..had].CopyTo(_left.AsSpan(_had));
                else
                {
                    for (var i = 0; i < had; i++)
                        (_left[_had + i], _right[_had + i]) = (into[i * 2], into[i * 2 + 1]);
                }
                _next += had;
                return had;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // A file that was taken away, or that's spoiled part-way, is over there.
        }
        return 0;
    }

    public void Mix(ref float left, ref float right)
    {
        if (_at >= _over)
            return;
        var i = (int)_at;
        if (i + _after >= _had)
        {
            Fill();
            i = (int)_at;
            if (_at >= _over)
                return;
        }
        float l, r;
        if (_kernel is { } kernel)
        {
            l = kernel.Between(_left.AsSpan(i - _before), _at - i);
            r = _of.Channels == 2 ? kernel.Between(_right.AsSpan(i - _before), _at - i) : 0;
        }
        else
            (l, r) = (_left[i], _right[i]);
        if (_ramp > 0)
        {
            _gains += _steps;
            _ramp--;
        }
        // The engine mixes in 16 bits.
        left += (l * _gains.X + (_of.Channels == 2 ? r * _gains.Z : 0)) * 32768;
        right += (l * _gains.Y + (_of.Channels == 2 ? r * _gains.W : 0)) * 32768;
        _at += _step;
    }

    public void Dispose() => _reader?.Dispose();

    /// <summary>
    /// What a sample between two others is made of, for going from one rate to another: a windowed sinc, which keeps what both rates can hold and nothing that would come back as another pitch. It's worked out for
    /// <see cref="Places"/> places, and between two of them goes by both.
    /// </summary>
    private sealed class Kernel
    {
        private const int Places = 256, Crossings = 16;
        private const double Beta = 8;

        private static readonly ConcurrentDictionary<double, Kernel> Made = [];

        private readonly float[][] _weights = new float[Places + 1][];

        public int Half { get; }

        /// <param name="step">How many of the recording's samples there are to one of the engine's.</param>
        public static Kernel For(double step) => Made.GetOrAdd(step, s => new Kernel(s));

        private Kernel(double step)
        {
            // Going down, what's above the lower rate's half is taken out.
            var band = Math.Min(1, 1 / step);
            Half = (int)Math.Ceiling(Crossings / band);
            for (var place = 0; place <= Places; place++)
            {
                var weights = _weights[place] = new float[Half * 2];
                double sum = 0;
                for (var i = 0; i < weights.Length; i++)
                {
                    var x = i - (Half - 1) - (double)place / Places;
                    var within = x / Half;
                    var weight = Math.Abs(within) >= 1 ? 0 : band * Sinc(band * x) * Bessel(Beta * Math.Sqrt(1 - within * within));
                    weights[i] = (float)weight;
                    sum += weight;
                }
                for (var i = 0; i < weights.Length; i++)
                    weights[i] = (float)(weights[i] / sum);
            }
        }

        /// <summary>What there is <paramref name="between"/> 0 and 1 of the way from the sample at <see cref="Half"/> − 1 to the next.</summary>
        public float Between(ReadOnlySpan<float> samples, double between)
        {
            var place = (int)(between * Places);
            return float.Lerp(Dot(_weights[place], samples), Dot(_weights[place + 1], samples), (float)(between * Places - place));
        }

        private static float Dot(ReadOnlySpan<float> weights, ReadOnlySpan<float> samples)
        {
            var (sum, i) = (Vector<float>.Zero, 0);
            for (; i + Vector<float>.Count <= weights.Length; i += Vector<float>.Count)
                sum += new Vector<float>(weights[i..]) * new Vector<float>(samples[i..]);
            var all = Vector.Sum(sum);
            for (; i < weights.Length; i++)
                all += weights[i] * samples[i];
            return all;
        }

        private static double Sinc(double x) => Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);

        private static double Bessel(double x)
        {
            var (sum, term) = (1.0, 1.0);
            for (var n = 1; term > sum * 1e-12; n++)
            {
                term *= x / (2 * n) * (x / (2 * n));
                sum += term;
            }
            return sum;
        }
    }
}
