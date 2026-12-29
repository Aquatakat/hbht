namespace HBHT.Plugins.Music;

/// <summary>What a track is at on one tick of a song, and whether a note starts there.</summary>
/// <param name="Note">A note starts.</param>
/// <param name="Hz">The rate its sample is played at, before the original's wrap at 16 bits.</param>
/// <param name="Volume">0 to 255, of which the player keeps the square root.</param>
/// <param name="Pan">0 left to 255 right.</param>
/// <param name="Instrument">Its place among the sequence's instruments.</param>
/// <param name="Offset">Where in its sample a note starts, in 256ths.</param>
public readonly record struct TrackTick(bool Note, int Hz, byte Volume, byte Pan, byte Instrument, byte Offset = 0);

/// <summary>A song as the game's player steps it: every track at every tick (docs/formats/audio.md#the-event-stream).</summary>
/// <param name="Tempos">The tempo from a tick on, in tracker beats a minute: 125 until the first.</param>
public sealed record SongTicks(int Tracks, IReadOnlyList<TrackTick[]> Ticks, IReadOnlyDictionary<int, byte> Tempos, int LoopTick = 0);

/// <summary>Reads and writes a sequence's event stream, the <c>.dcm</c> asset (docs/formats/audio.md#the-event-stream).</summary>
public static class SequenceStream
{
    private static readonly int[] PitchBase = [0, 0x4000, 0xC000, 0x1C000];

    /// <summary>The highest rate a pitch can say.</summary>
    public const int MostHz = 0x1C000 + (0x3FFF << 3);

    public static SongTicks Read(ReadOnlySpan<byte> stream, int tracks, int loopPosition = 0)
    {
        var now = new TrackTick[tracks];
        var waits = new int[tracks];
        var ticks = new List<TrackTick[]>();
        var tempos = new Dictionary<int, byte>();
        var (at, loop) = (0, 0);
        while (at < stream.Length)
        {
            if (at == loopPosition)
                loop = ticks.Count;
            for (var t = 0; t < tracks; t++)
            {
                now[t] = now[t] with { Note = false, Offset = 0 };
                if (waits[t] > 0)
                {
                    waits[t]--;
                    continue;
                }
                var b = Next(stream, ref at);
                if ((b & 0x80) != 0)
                {
                    waits[t] = (b & 0x7F) + 1;
                    continue;
                }
                if ((b & 0x40) != 0)
                    now[t] = now[t] with { Hz = Hz(Next(stream, ref at) | Next(stream, ref at) << 8) };
                if ((b & 0x20) != 0)
                    now[t] = now[t] with { Volume = Next(stream, ref at) };
                if ((b & 0x10) != 0)
                    now[t] = now[t] with { Pan = Next(stream, ref at) };
                if ((b & 0x08) != 0)
                    now[t] = now[t] with { Instrument = Next(stream, ref at) };
                if ((b & 0x04) != 0)
                    now[t] = now[t] with { Offset = Next(stream, ref at) };
                if ((b & 0x01) != 0)
                {
                    var e = Next(stream, ref at);
                    if ((e & 0x80) != 0)
                        now[t] = now[t] with { Volume = 0 };
                    if ((e & 0x40) != 0)
                        tempos[ticks.Count] = Next(stream, ref at);
                    if ((e & 0x20) != 0)
                        at++;
                }
                now[t] = now[t] with { Note = (b & 0x02) != 0 };
            }
            ticks.Add([.. now]);
        }
        return new SongTicks(tracks, ticks, tempos, loop);
    }

    /// <summary>Writes a song as the game's own are written: every track says all of itself on the first tick, and what changes after. It does so where the song goes back to as well.</summary>
    public static (byte[] Stream, int LoopPosition) Write(SongTicks song)
    {
        var stream = new List<byte>();
        var loopPosition = 0;
        for (var i = 0; i < song.Ticks.Count; i++)
        {
            var isWhole = i == 0 || i == song.LoopTick;
            if (i == song.LoopTick)
                loopPosition = stream.Count;
            for (var t = 0; t < song.Tracks; t++)
            {
                var now = song.Ticks[i][t];
                var was = i == 0 ? default : song.Ticks[i - 1][t];
                byte? tempo = t > 0 ? null : song.Tempos.TryGetValue(i, out var its) ? its : isWhole && i > 0 ? TempoAt(song, i) : null;
                var flags = (now.Note ? 0x02 : 0)
                    | (isWhole || Word(now.Hz) != Word(was.Hz) ? 0x40 : 0)
                    | (isWhole || now.Volume != was.Volume ? 0x20 : 0)
                    | (isWhole || now.Pan != was.Pan ? 0x10 : 0)
                    | (isWhole || now.Instrument != was.Instrument ? 0x08 : 0)
                    | (now.Offset != 0 ? 0x04 : 0)
                    | (tempo is not null ? 0x01 : 0);
                stream.Add((byte)flags);
                if ((flags & 0x40) != 0)
                {
                    var word = Word(now.Hz);
                    stream.Add((byte)word);
                    stream.Add((byte)(word >> 8));
                }
                if ((flags & 0x20) != 0)
                    stream.Add(now.Volume);
                if ((flags & 0x10) != 0)
                    stream.Add(now.Pan);
                if ((flags & 0x08) != 0)
                    stream.Add(now.Instrument);
                if ((flags & 0x04) != 0)
                    stream.Add(now.Offset);
                if (tempo is { } beats)
                {
                    stream.Add(0x40);
                    stream.Add(beats);
                }
            }
        }
        return ([.. stream], loopPosition);
    }

    /// <summary>How many notes of a song are heard at a pitch over 65,535 Hz, which the original's player wraps round to a low one.</summary>
    public static int HighNotes(ReadOnlySpan<byte> stream, int tracks)
    {
        var count = 0;
        var isPlaying = new bool[tracks];
        var isCounted = new bool[tracks];
        foreach (var tick in Read(stream, tracks).Ticks)
            for (var t = 0; t < tracks; t++)
            {
                if (tick[t].Note)
                    (isPlaying[t], isCounted[t]) = (true, false);
                if (!isPlaying[t] || isCounted[t] || tick[t].Hz <= ModuleSong.MostKept || tick[t].Volume == 0)
                    continue;
                isCounted[t] = true;
                count++;
            }
        return count;
    }

    private static byte TempoAt(SongTicks song, int tick) =>
        song.Tempos.Where(t => t.Key <= tick).OrderBy(t => t.Key).Select(t => t.Value).LastOrDefault((byte)125);

    /// <summary>The rate a stream's pitch says, before the original keeps its low 16 bits.</summary>
    public static int Hz(int word) => PitchBase[word >> 14] + ((word & 0x3FFF) << (word >> 14));

    /// <summary>The pitch that says a rate, or the nearest below.</summary>
    public static int Word(int hz)
    {
        hz = Math.Clamp(hz, 0, MostHz);
        var shift = 3;
        while (hz < PitchBase[shift])
            shift--;
        return shift << 14 | (hz - PitchBase[shift]) >> shift;
    }

    private static byte Next(ReadOnlySpan<byte> stream, ref int at) =>
        at < stream.Length ? stream[at++] : throw new InvalidDataException("The notes end in the middle of a row.");
}
