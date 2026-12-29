namespace HBHT.Plugins.Music;

/// <summary>A sample of a module's that's played, as an instrument of the sequence.</summary>
public sealed record PlayedSample(XmInstrument Instrument, XmSample Sample);

/// <summary>A module played out.</summary>
/// <param name="Samples">What its notes play, in the order that <see cref="TrackTick.Instrument"/> counts them.</param>
/// <param name="LeftOut">Effects it uses that aren't played, as a tracker writes them.</param>
public sealed record PlayedSong(SongTicks Song, IReadOnlyList<PlayedSample> Samples, IReadOnlyList<string> LeftOut);

/// <summary>
/// Plays a module's rows, effects and envelopes out to what every track is at on each tick, which is all that the game's player takes (docs/systems/audio.md#music-from-a-tracker).
/// It follows FastTracker II, as OpenMPT does for an XM.
/// </summary>
public sealed class XmPlayer
{
    private const int MostTicks = 30 * 60 * 50;
    private readonly XmFile _file;
    private readonly Channel[] _channels;
    private readonly List<PlayedSample> _samples = [];
    private readonly SortedSet<string> _leftOut = [];
    private int _global = 64, _speed;

    private XmPlayer(XmFile file)
    {
        _file = file;
        _speed = Math.Clamp(file.Speed, 1, 31);
        _channels = [.. Enumerable.Range(0, file.Channels).Select(_ => new Channel())];
    }

    public static PlayedSong Play(XmFile file) => new XmPlayer(file).Play();

    private sealed class Channel
    {
        public XmInstrument? Instrument;
        public XmSample? Sample;
        public int Index;
        public double Period, Target;
        public int Volume, Pan = 128, Fade = 65536;
        public bool KeyOn, WasOn, Starts;
        public int VolumeAt, PanAt, Offset;
        public int Vibrato, VibratoSpeed, VibratoDepth, VibratoShape, Tremolo, TremoloSpeed, TremoloDepth, TremoloShape, AutoAt;
        public int UpBy, DownBy, GlideBy, SlideBy, FineUp, FineDown, ExtraUp, ExtraDown, FineVolumeUp, FineVolumeDown, GlobalBy, PanBy, RetrigBy, TremorBy, OffsetBy, RetrigAt, TremorAt;
        public int LoopRow, LoopsLeft;
        public byte Note, LastInstrument;
        public double Bend;
        public int VolumeBend;
        public bool IsHushed;
        public TrackTick Last;
    }

    private PlayedSong Play()
    {
        var ticks = new List<TrackTick[]>();
        var tempos = new Dictionary<int, byte>();
        var tempo = Math.Clamp(_file.Tempo, 32, 255);
        if (tempo != 125)
            tempos[0] = (byte)tempo;
        var seen = new Dictionary<(int Order, int Row), int>();
        var (order, row, loopTick) = (0, 0, 0);
        while (true)
        {
            if (order >= _file.Orders.Count)
                (order, row) = (_file.Restart < _file.Orders.Count ? _file.Restart : 0, 0);
            if (seen.TryGetValue((order, row), out loopTick))
                break;
            seen[(order, row)] = ticks.Count;
            var cells = PatternOf(order) is { } pattern && row < pattern.Length ? pattern[row] : new XmCell[_file.Channels];
            var rows = PatternOf(order)?.Length ?? 64;

            int? jump = null, into = null, back = null;
            var delay = 0;
            for (var c = 0; c < cells.Length; c++)
            {
                var (e, p, ch) = (cells[c].Effect, cells[c].Parameter, _channels[c]);
                switch (e)
                {
                    case 0x0B:
                        (jump, into) = (p, into ?? 0);
                        break;
                    case 0x0D:
                        into = (p >> 4) * 10 + (p & 15);
                        break;
                    case 0x0E when p >> 4 == 6:
                        if ((p & 15) == 0)
                            ch.LoopRow = row;
                        else if (ch.LoopsLeft == 0 || --ch.LoopsLeft > 0)
                        {
                            if (ch.LoopsLeft == 0)
                                ch.LoopsLeft = p & 15;
                            back = ch.LoopRow;
                        }
                        break;
                    case 0x0E when p >> 4 == 14:
                        delay = p & 15;
                        break;
                    case 0x0F when p is > 0 and < 32:
                        _speed = p;
                        break;
                    case 0x0F when p >= 32:
                        if (tempo != p)
                            tempos[ticks.Count] = p;
                        tempo = p;
                        break;
                }
            }
            for (var tick = 0; tick < _speed * (delay + 1); tick++)
            {
                for (var c = 0; c < cells.Length; c++)
                    Step(_channels[c], cells[c], tick % _speed, tick < _speed);
                ticks.Add([.. _channels.Select(Heard)]);
            }
            if (ticks.Count > MostTicks)
                throw new InvalidDataException("It goes on for more than half an hour. Look for a pattern loop (E6x) that never ends.");

            if (back is { } to)
            {
                for (var r = to; r <= row; r++)
                    seen.Remove((order, r));
                row = to;
            }
            else if (jump is not null || into is not null)
            {
                (order, row) = (jump ?? order + 1, into ?? 0);
                if (order < _file.Orders.Count && row >= (PatternOf(order)?.Length ?? 64))
                    row = 0;
            }
            else if (++row >= rows)
                (order, row) = (order + 1, 0);
        }
        return new PlayedSong(new SongTicks(_file.Channels, ticks, tempos, loopTick), _samples, [.. _leftOut]);
    }

    private XmCell[][]? PatternOf(int order) => _file.Orders[order] is var p && p < _file.Patterns.Count ? _file.Patterns[p] : null;

    private void Step(Channel ch, XmCell cell, int tick, bool isFirst)
    {
        (ch.Starts, ch.Offset, ch.Bend, ch.VolumeBend, ch.IsHushed) = (false, 0, 0, 0, false);
        var delayedTo = cell.Effect == 0x0E && cell.Parameter >> 4 == 13 ? cell.Parameter & 15 : 0;
        if (tick == delayedTo && isFirst)
            Begin(ch, cell);
        VolumeColumn(ch, cell, tick, tick == delayedTo && isFirst);
        Effect(ch, cell, tick, isFirst);
        Swing(ch);
        Envelopes(ch);
    }

    private void Begin(Channel ch, XmCell cell)
    {
        var glides = cell.Effect is 3 or 5 || cell.Volume >> 4 == 15;
        if (cell.Instrument > 0)
            ch.LastInstrument = cell.Instrument;
        if (cell.Note == XmCell.KeyOff)
            LetGo(ch);
        else if (cell.Note is > 0 and < XmCell.KeyOff)
        {
            if (glides && ch.Sample is { } its && ch.Period > 0)
                ch.Target = PeriodOf(cell.Note, its);
            else
                Trigger(ch, cell.Note);
        }
        if (cell.Instrument > 0 && cell.Note != XmCell.KeyOff && ch.Sample is { } sample)
        {
            (ch.Volume, ch.Pan) = (sample.Volume, sample.Pan);
            Restart(ch);
        }
    }

    private void Trigger(Channel ch, byte note)
    {
        ch.Note = note;
        ch.Instrument = ch.LastInstrument > 0 && ch.LastInstrument <= _file.Instruments.Count ? _file.Instruments[ch.LastInstrument - 1] : null;
        var key = ch.Instrument?.Keys is { } keys && note <= keys.Length ? keys[note - 1] : 0;
        ch.Sample = ch.Instrument is { } i && key < i.Samples.Count && i.Samples[key].Pcm.Length > 0 ? i.Samples[key] : null;
        if (ch.Sample is not { } sample)
        {
            // An instrument with no sample is silent, and stops what was there.
            ch.Volume = 0;
            return;
        }
        ch.Index = _samples.FindIndex(s => ReferenceEquals(s.Sample, sample));
        if (ch.Index < 0)
        {
            ch.Index = _samples.Count;
            _samples.Add(new PlayedSample(ch.Instrument!, sample));
            if (ch.Index > 255)
                throw new InvalidDataException("It plays more than 256 samples, which is as many as a sequence can have.");
        }
        ch.Period = ch.Target = PeriodOf(note, sample);
        ch.Starts = true;
        if (ch.VibratoShape < 4)
            ch.Vibrato = 0;
        if (ch.TremoloShape < 4)
            ch.Tremolo = 0;
    }

    private static void Restart(Channel ch) =>
        (ch.KeyOn, ch.Fade, ch.VolumeAt, ch.PanAt, ch.AutoAt, ch.RetrigAt, ch.TremorAt) = (true, 65536, -1, -1, 0, 0, 0);

    private static void LetGo(Channel ch)
    {
        ch.KeyOn = false;
        if (ch.Instrument?.Volume is null)
            ch.Volume = 0;
    }

    // What's in the volume column. A note that's delayed takes a volume as it starts.
    private void VolumeColumn(Channel ch, XmCell cell, int tick, bool isStart)
    {
        var (kind, by) = (cell.Volume >> 4, cell.Volume & 15);
        if (cell.Volume is >= 0x10 and <= 0x50)
        {
            if (isStart)
                ch.Volume = cell.Volume - 0x10;
            return;
        }
        switch (kind)
        {
            case 0x6 when tick > 0:
                ch.Volume -= by;
                break;
            case 0x7 when tick > 0:
                ch.Volume += by;
                break;
            case 0x8 when isStart:
                ch.Volume -= by;
                break;
            case 0x9 when isStart:
                ch.Volume += by;
                break;
            case 0xA when isStart:
                ch.VibratoSpeed = by > 0 ? by : ch.VibratoSpeed;
                break;
            case 0xB:
                if (isStart && by > 0)
                    ch.VibratoDepth = by;
                Vibrate(ch, tick);
                break;
            case 0xC when isStart:
                ch.Pan = by * 0x11;
                break;
            case 0xD when tick > 0:
                ch.Pan -= by;
                break;
            case 0xE when tick > 0:
                ch.Pan += by;
                break;
            case 0xF:
                if (isStart && by > 0)
                    ch.GlideBy = by << 4;
                if (tick > 0)
                    Glide(ch);
                break;
        }
        ch.Volume = Math.Clamp(ch.Volume, 0, 64);
        ch.Pan = Math.Clamp(ch.Pan, 0, 255);
    }

    private void Effect(Channel ch, XmCell cell, int tick, bool isFirst)
    {
        var (p, x, y) = (cell.Parameter, cell.Parameter >> 4, cell.Parameter & 15);
        var isStart = tick == 0 && isFirst;
        static void Keep(ref int memory, int value) => memory = value != 0 ? value : memory;
        switch (cell.Effect)
        {
            case 0x00 when p != 0:
                if (tick > 0 && (_speed - tick) % 3 is var step and > 0)
                    ch.Bend = Up(ch, step == 1 ? x : y) - ch.Period;
                break;
            case 0x01:
                Keep(ref ch.UpBy, isStart ? p : 0);
                if (tick > 0)
                    ch.Period -= ch.UpBy * 4;
                break;
            case 0x02:
                Keep(ref ch.DownBy, isStart ? p : 0);
                if (tick > 0)
                    ch.Period += ch.DownBy * 4;
                break;
            case 0x03:
                Keep(ref ch.GlideBy, isStart ? p : 0);
                if (tick > 0)
                    Glide(ch);
                break;
            case 0x04:
                if (isStart)
                {
                    Keep(ref ch.VibratoSpeed, x);
                    Keep(ref ch.VibratoDepth, y);
                }
                Vibrate(ch, tick);
                break;
            case 0x05 or 0x06 or 0x0A:
                Keep(ref ch.SlideBy, isStart ? p : 0);
                if (tick > 0)
                    ch.Volume += Slide(ch.SlideBy);
                if (cell.Effect == 5 && tick > 0)
                    Glide(ch);
                if (cell.Effect == 6)
                    Vibrate(ch, tick);
                break;
            case 0x07:
                if (isStart)
                {
                    Keep(ref ch.TremoloSpeed, x);
                    Keep(ref ch.TremoloDepth, y);
                }
                ch.VolumeBend = (int)(Wave(ch.TremoloShape, ch.Tremolo) * ch.TremoloDepth * 4);
                if (tick > 0)
                    ch.Tremolo = ch.Tremolo + ch.TremoloSpeed & 63;
                break;
            case 0x08 when isStart:
                ch.Pan = p;
                break;
            case 0x09 when ch.Starts:
                Keep(ref ch.OffsetBy, p);
                ch.Offset = ch.OffsetBy;
                break;
            case 0x0C when isStart:
                ch.Volume = p;
                break;
            case 0x0E:
                Extended(ch, x, y, tick, isStart);
                break;
            case 0x10 when isStart:
                _global = Math.Min((int)p, 64);
                break;
            case 0x11:
                Keep(ref ch.GlobalBy, isStart ? p : 0);
                if (tick > 0)
                    _global = Math.Clamp(_global + Slide(ch.GlobalBy), 0, 64);
                break;
            case 0x14 when tick == p && isFirst:
                LetGo(ch);
                break;
            case 0x15 when isStart:
                (ch.VolumeAt, ch.PanAt) = (p - 1, p - 1);
                break;
            case 0x19:
                Keep(ref ch.PanBy, isStart ? p : 0);
                if (tick > 0)
                    ch.Pan += Slide(ch.PanBy);
                break;
            case 0x1B:
                if (isStart)
                    ch.RetrigBy = (x != 0 ? x << 4 : ch.RetrigBy & 0xF0) | (y != 0 ? y : ch.RetrigBy & 15);
                if (tick > 0 && (ch.RetrigBy & 15) is var every and > 0 && ++ch.RetrigAt >= every)
                {
                    ch.RetrigAt = 0;
                    Again(ch);
                    ch.Volume = (ch.RetrigBy >> 4) switch
                    {
                        >= 1 and <= 5 and var n => ch.Volume - (1 << n - 1),
                        6 => ch.Volume * 2 / 3,
                        7 => ch.Volume / 2,
                        >= 9 and <= 13 and var n => ch.Volume + (1 << n - 9),
                        14 => ch.Volume * 3 / 2,
                        15 => ch.Volume * 2,
                        _ => ch.Volume,
                    };
                }
                break;
            case 0x1D:
                Keep(ref ch.TremorBy, isStart ? p : 0);
                var (on, off) = ((ch.TremorBy >> 4) + 1, (ch.TremorBy & 15) + 1);
                ch.IsHushed = ch.TremorAt++ % (on + off) >= on;
                break;
            case 0x21 when isStart && x == 1:
                Keep(ref ch.ExtraUp, y);
                ch.Period -= ch.ExtraUp;
                break;
            case 0x21 when isStart && x == 2:
                Keep(ref ch.ExtraDown, y);
                ch.Period += ch.ExtraDown;
                break;
            // These are the song's, and are seen to a row at a time.
            case 0x0B or 0x0D or 0x0F:
                break;
            case > 0x0F and not (0x10 or 0x11 or 0x14 or 0x15 or 0x19 or 0x1B or 0x1D or 0x21):
                _leftOut.Add(cell.Effect < 36 ? $"{(char)('A' + cell.Effect - 10)}{p:X2}" : $"\\{p:X2}");
                break;
        }
        ch.Volume = Math.Clamp(ch.Volume, 0, 64);
        ch.Pan = Math.Clamp(ch.Pan, 0, 255);
        if (ch.Period != 0)
            ch.Period = Math.Clamp(ch.Period, 1, 31999);
    }

    private void Extended(Channel ch, int x, int y, int tick, bool isStart)
    {
        static int Kept(ref int memory, int value) => memory = value != 0 ? value : memory;
        switch (x)
        {
            case 0x1 when isStart:
                ch.Period -= Kept(ref ch.FineUp, y) * 4;
                break;
            case 0x2 when isStart:
                ch.Period += Kept(ref ch.FineDown, y) * 4;
                break;
            case 0x4 when isStart:
                ch.VibratoShape = y;
                break;
            case 0x5 when ch.Starts && ch.Sample is { } sample:
                ch.Period = ch.Target = PeriodOf(ch.Note, sample with { FineTune = (sbyte)((y - 8) * 16) });
                break;
            case 0x7 when isStart:
                ch.TremoloShape = y;
                break;
            case 0x8 when isStart:
                ch.Pan = y * 0x11;
                break;
            case 0x9 when y > 0 && tick > 0 && tick % y == 0:
                Again(ch);
                break;
            case 0xA when isStart:
                ch.Volume += Kept(ref ch.FineVolumeUp, y);
                break;
            case 0xB when isStart:
                ch.Volume -= Kept(ref ch.FineVolumeDown, y);
                break;
            case 0xC when tick == y:
                ch.Volume = 0;
                break;
            case 0x3 when y != 0 && isStart:
                _leftOut.Add("E3x");
                break;
        }
    }

    private static void Again(Channel ch) => ch.Starts = ch.Sample is not null;

    private static int Slide(int by) => by >> 4 != 0 ? by >> 4 : -(by & 15);

    private static void Glide(Channel ch) =>
        ch.Period = ch.Period < ch.Target ? Math.Min(ch.Period + ch.GlideBy * 4, ch.Target) : Math.Max(ch.Period - ch.GlideBy * 4, ch.Target);

    private static void Vibrate(Channel ch, int tick)
    {
        if (tick == 0)
            return;
        ch.Bend = -Wave(ch.VibratoShape, ch.Vibrato) * ch.VibratoDepth * 8;
        ch.Vibrato = ch.Vibrato + ch.VibratoSpeed & 63;
    }

    /// <summary>A wave of 64 steps, from −1 to 1: a sine, a ramp down or a square.</summary>
    private static double Wave(int shape, int at) => (shape & 3) switch
    {
        0 => Math.Sin(at * Math.PI / 32),
        1 => at < 32 ? -at / 32.0 : (64 - at) / 32.0,
        _ => at < 32 ? 1 : -1,
    };

    // The instrument's own vibrato.
    private static void Swing(Channel ch)
    {
        if (ch.Instrument is not { VibratoDepth: > 0 } its)
            return;
        ch.Bend -= SwingAt(its.VibratoType, its.VibratoSweep, its.VibratoDepth, its.VibratoRate, ch.AutoAt++);
    }

    /// <summary>How far an instrument's own vibrato has a note at a tick from its start, in 64ths of a semitone, up being over 0.</summary>
    public static double SwingAt(byte type, byte sweep, byte depth, byte rate, int tick)
    {
        var at = (tick * rate & 255) / 256.0;
        return Math.Floor(depth * (sweep == 0 ? 1 : Math.Min(1.0, (double)tick / sweep)) * (type switch
        {
            0 => Math.Sin(at * Math.Tau),
            1 => at < 0.5 ? 1 : -1,
            2 => 1 - (at + 0.5) % 1 * 2,
            _ => (at + 0.5) % 1 * 2 - 1,
        }) + 1e-9);
    }

    private static void Envelopes(Channel ch)
    {
        if (ch.Instrument is not { } its)
            return;
        ch.VolumeAt = Next(its.Volume, ch.VolumeAt, ch.KeyOn);
        ch.PanAt = Next(its.Pan, ch.PanAt, ch.KeyOn);
        // It's as loud as ever on the tick it's let go.
        if (ch.KeyOn)
            ch.WasOn = true;
        else if (ch.WasOn)
            ch.WasOn = false;
        else
            ch.Fade = Math.Max(ch.Fade - its.FadeOut * 2, 0);

        static int Next(XmEnvelope? envelope, int at, bool isKeyOn)
        {
            if (envelope is null)
                return at;
            if (isKeyOn && envelope.Sustain is { } sustain && at == envelope.Points[sustain].Tick)
                return at;
            at++;
            if (envelope.Loop is { } loop && at == envelope.Points[loop.End].Tick && (isKeyOn || envelope.Sustain != loop.End))
                at = envelope.Points[loop.Start].Tick;
            return at;
        }
    }

    private double PeriodOf(byte note, XmSample sample)
    {
        var over = note - 49 + sample.RelativeNote + sample.FineTune / 128.0;
        return _file.IsLinear ? 4608 - over * 64 : 1712 * Math.Pow(2, -over / 12);
    }

    private double Up(Channel ch, int semitones) => _file.IsLinear ? ch.Period - semitones * 64 : ch.Period * Math.Pow(2, -semitones / 12.0);

    // An epsilon keeps a whole semitone that comes out a hair low.
    private int HzOf(double period) => HzOf(period, _file.IsLinear);

    public static int HzOf(double period, bool isLinear) =>
        period <= 0 ? 0 : (int)Math.Min(8363 * (isLinear ? Math.Pow(2, (4608 - period) / 768) : 1712 / period) + 1e-6, SequenceStream.MostHz);

    private TrackTick Heard(Channel ch)
    {
        if (ch.Sample is null || ch.Instrument is not { } its)
            return ch.Last = ch.Last with { Note = false, Volume = 0, Offset = 0 };
        var envelope = its.Volume is { } v ? v.At(Math.Max(ch.VolumeAt, 0)) : 64;
        var volume = ch.IsHushed ? 0 : (long)Math.Clamp(ch.Volume + ch.VolumeBend, 0, 64) * envelope * _global * ch.Fade / (64L * 65536) >> 4;
        var pan = ch.Pan;
        if (its.Pan is { } p)
            pan = EnvelopeShape.PanAt(pan, p.At(Math.Max(ch.PanAt, 0)));
        return ch.Last = new TrackTick(ch.Starts, HzOf(ch.Period + ch.Bend), (byte)Math.Min(volume, 255), (byte)pan, (byte)ch.Index, (byte)ch.Offset);
    }
}
