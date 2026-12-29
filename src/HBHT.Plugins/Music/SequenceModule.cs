using System.Globalization;

namespace HBHT.Plugins.Music;

/// <summary>An instrument of a sequence, to be written in a module: its name there, by which it's known again, its sample and its loop.</summary>
public sealed record ModuleSample(string Name, short[] Pcm, int? LoopStart, int? LoopEnd);

/// <param name="Says">What was made of it, a sentence each.</param>
public sealed record WrittenModule(XmFile File, IReadOnlyList<string> Says);

/// <summary>
/// Writes one of the game's sequences as a module that a tracker opens (docs/systems/audio.md#music-from-a-tracker). A sequence is every tick of a song with its effects worked out, so the rows, the volume of each note and
/// the envelope of each instrument are worked back from it.
/// </summary>
public static class SequenceModule
{
    private const int RowsInPattern = 64;

    private sealed record Note(int Track, int Start, int End, TrackTick At, byte[] Heard, byte[] Pans, int[] Rates)
    {
        public int Semitone;
        public sbyte Fine;
        public int Volume;
        public EnvelopeShape? Shape, PanShape;
        public int Pan;
        public (byte Type, byte Depth, byte Rate) Vibrato;

        /// <summary>The tick it's let go on, from its start, and how fast its instrument fades then.</summary>
        public int? LetGo;
        public int FadeOut;
        public int Instrument;
    }

    public static WrittenModule Make(string name, SongTicks song, IReadOnlyList<ModuleSample> samples)
    {
        var says = new List<string>();
        var notes = Notes(song);
        var speed = SpeedOf(notes);
        foreach (var note in notes)
            (note.Semitone, note.Fine) = Pitch(note.At.Hz);
        foreach (var its in notes.GroupBy(n => n.At.Instrument))
        {
            Shape([.. its]);
            Release([.. its], speed);
            foreach (var alike in its.Where(n => n.Shape is null && n.Heard.Max() > 0).GroupBy(n => Convert.ToHexString(n.Heard)))
            {
                var volume = (alike.First().Heard.Max() + 3) / 4;
                var near = EnvelopeShape.Near(alike.First().Heard, volume);
                foreach (var note in alike)
                    (note.Shape, note.Volume) = (near, volume);
            }
            ShapePans([.. its]);
            Waver([.. its]);
        }
        var (instruments, off) = Instruments(notes, samples);
        if (off > 0)
            says.Add($"{off} of its instruments fade in a way that a tracker's 12 points only come near to.");

        // The rows, and what goes in them.
        var count = (song.Ticks.Count + speed - 1) / speed;
        var rows = Enumerable.Range(0, count).Select(_ => new XmCell[song.Tracks]).ToArray();
        foreach (var note in notes)
        {
            var (row, late) = (note.Start / speed, note.Start % speed);
            var its = instruments[note.Instrument - 1].Samples[0];
            var cell = new XmCell((byte)(note.Semitone - its.RelativeNote + 49), (byte)note.Instrument, note.Volume == its.Volume ? (byte)0 : (byte)(0x10 + note.Volume), 0, 0);
            if (late > 0)
                cell = cell with { Effect = 0x0E, Parameter = (byte)(0xD0 | late) };
            else if (note.At.Offset > 0)
                cell = cell with { Effect = 0x09, Parameter = note.At.Offset };
            else if (note.Pan != its.Pan)
                cell = cell with { Effect = 0x08, Parameter = (byte)note.Pan };
            rows[row][note.Track] = cell;
            if (note.LetGo is { } after)
                rows[(note.Start + after) / speed][note.Track] = new XmCell(XmCell.KeyOff, 0, 0, 0, 0);
        }
        var silent = Silent(song, notes, rows, speed, instruments.Count + 1);
        if (silent > 0)
        {
            instruments.Add(new XmInstrument("silent in the game", []));
            says.Add($"{silent} of its tracks have notes that the game never plays, as they've no instrument. They're there, on instrument {instruments.Count:X2}: give them another to hear them.");
        }
        Pans(song, notes, rows, speed);

        var tempo = song.Tempos.GetValueOrDefault(0, (byte)125);
        foreach (var (tick, beats) in song.Tempos.Where(t => t.Key > 0))
            Put(rows[tick / speed], 0x0F, beats);
        if (song.Ticks.Count % speed is > 0 and var rest)
            Put(rows[^1], 0x0F, (byte)rest);
        if (song.LoopTick > 0 && song.LoopTick / speed is var loop)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"It goes back to row {loop % RowsInPattern} of its pattern {loop / RowsInPattern}, and in the module to the beginning: put a Bxx at the end, if you want it."));

        // Patterns that are the same are one, which the order plays again.
        var patterns = new List<XmCell[][]>();
        var orders = new List<byte>();
        foreach (var pattern in rows.Chunk(RowsInPattern))
        {
            var same = patterns.FindIndex(p => p.Length == pattern.Length && p.Zip(pattern).All(r => r.First.AsSpan().SequenceEqual(r.Second)));
            if (same < 0)
            {
                same = patterns.Count;
                patterns.Add(pattern);
            }
            orders.Add((byte)same);
        }
        var file = new XmFile(name, song.Tracks, orders, 0, patterns, instruments, speed, tempo);
        var heard = SongCompare.Of(song, XmPlayer.Play(file).Song);
        if (heard.Notes > 0)
            says.Add($"{heard.Notes} of its notes are left out, or start a little off, as they're several to a row.");
        if (heard.Pitches > 0)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"Its slides and wavering in pitch are left out, on {Math.Ceiling(100.0 * heard.Pitches / heard.Sounding):0}% of what's heard."));
        if (heard.Volumes > 0)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"The volume is a little off on {Math.Ceiling(100.0 * heard.Volumes / heard.Sounding):0}% of what's heard."));
        if (heard.Pans > 0)
            says.Add(string.Create(CultureInfo.InvariantCulture, $"Where it's heard from is a little off on {Math.Ceiling(100.0 * heard.Pans / heard.Sounding):0}% of what's heard."));
        return new WrittenModule(file, says);
    }

    private static List<Note> Notes(SongTicks song)
    {
        var notes = new List<Note>();
        for (var t = 0; t < song.Tracks; t++)
        {
            var starts = Enumerable.Range(0, song.Ticks.Count).Where(i => song.Ticks[i][t].Note).ToList();
            for (var n = 0; n < starts.Count; n++)
            {
                var (start, end) = (starts[n], n + 1 < starts.Count ? starts[n + 1] : song.Ticks.Count);
                notes.Add(new Note(t, start, end, song.Ticks[start][t], Over(s => s.Volume), Over(s => s.Pan), Over(s => s.Hz)));
                T[] Over<T>(Func<TrackTick, T> of) => [.. Enumerable.Range(start, end - start).Select(i => of(song.Ticks[i][t]))];
            }
        }
        return [.. notes.OrderBy(n => n.Start).ThenBy(n => n.Track)];
    }

    // A tracker's row is as many ticks as nearly all of the notes start on a multiple of. One of 12 or more is as well a 6 with rows between.
    private static int SpeedOf(List<Note> notes)
    {
        if (notes.Count == 0)
            return 6;
        var speed = Enumerable.Range(1, 31).Where(s => notes.Count(n => n.Start % s == 0) >= notes.Count * 0.9).Max();
        while (speed >= 10 && speed % 2 == 0)
            speed /= 2;
        // A note may be put off by 15 ticks at most.
        return speed < 3 ? 3 : Math.Min(speed, 16);
    }

    private static (int Semitone, sbyte Fine) Pitch(int hz)
    {
        if (hz <= 0)
            return (-48, 0);
        // A pitch is rounded down by up to 7 Hz, so it's the nearest of a tuning's steps that would be.
        var steps = (int)Math.Round(Math.Log2(hz / 8363.0) * 12 * 64);
        for (var by = -1; by <= 1; by++)
            if (SequenceStream.Word((int)(8363 * Math.Pow(2, (steps + by) / 768.0) + 1e-6)) == SequenceStream.Word(hz) && (steps + by) % 64 == 0)
                steps += by;
        var semitone = (int)Math.Floor((steps + 32) / 64.0);
        return (semitone, (sbyte)((steps - semitone * 64) * 2));
    }

    // The envelopes of one instrument's notes. What most of them do comes first, so that it's what's odd that gets one of its own.
    private static void Shape(List<Note> notes)
    {
        var shapes = new List<EnvelopeShape>();
        foreach (var alike in Alike(notes, n => n.Heard))
        {
            var heard = alike[0].Heard;
            if (heard.Max() == 0)
                continue;
            var found = Enumerable.Range(1, 64).Select(v => (Volume: v, Shape: shapes.Find(s => s.CanTake(heard, v)))).FirstOrDefault(f => f.Shape is not null);
            if (found.Shape is null)
            {
                // One with none has been let go part-way, or something else was done to it.
                if (EnvelopeShape.Likeliest(heard) is not { } likeliest)
                    continue;
                found = likeliest;
                shapes.Add(likeliest.Shape);
            }
            found.Shape!.Take(heard, found.Volume);
            foreach (var note in alike)
                (note.Shape, note.Volume) = (found.Shape, found.Volume);
        }
        foreach (var note in notes.Where(n => n.Heard.Max() == 0))
            note.Shape = shapes.FirstOrDefault();
    }

    private static IEnumerable<List<Note>> Alike(List<Note> notes, Func<Note, byte[]> by) =>
        notes.GroupBy(n => Convert.ToHexString(by(n))).Select(g => g.ToList()).OrderByDescending(g => g.Count).ThenByDescending(g => by(g[0]).Length);

    /// <summary>
    /// Notes that leave their instrument's envelope part-way were let go there, on a row, and fade from then on at the instrument's speed. That's one for all of them, so it's the one that has the most of them right.
    /// </summary>
    private static void Release(List<Note> notes, int speed)
    {
        var groups = notes.Where(n => n.Heard.Max() > 0).GroupBy(n => n.Shape).OrderByDescending(g => g.Count()).ToList();
        if (groups.Count < 2 || groups.Find(g => g.Key is not null)?.Key is not { } main || main.Fit(EnvelopeShape.Most, out var off) is var envelope && off > 0)
            return;
        var odd = groups.Where(g => g.Key != main).SelectMany(g => Alike([.. g], n => n.Heard)).Where(a => a[0].Heard.Max() > 0).ToList();
        var ways = new List<(int FadeOut, List<Note> Notes, int Volume, int LetGo)>();
        foreach (var alike in odd)
        {
            var (heard, start) = (alike[0].Heard, alike[0].Start);
            var found = new HashSet<int>();
            for (var volume = 1; volume <= 64; volume++)
                for (var at = speed - start % speed; at < heard.Length && main.CanTake(heard, volume, at + 1); at += speed)
                    for (var fadeOut = 1; fadeOut < 4096; fadeOut++)
                        if (!found.Contains(fadeOut) && EnvelopeShape.FadesTo(envelope, heard, volume, at, fadeOut))
                        {
                            found.Add(fadeOut);
                            ways.Add((fadeOut, alike, volume, at));
                        }
        }
        // Of those as good, the roundest number is the likeliest that someone put in.
        if (ways.GroupBy(w => w.FadeOut).OrderByDescending(g => g.Sum(w => w.Notes.Count)).ThenByDescending(g => int.TrailingZeroCount(g.Key)).ThenBy(g => g.Key).FirstOrDefault() is not { } best)
            return;
        foreach (var way in best)
            foreach (var note in way.Notes)
                // The same notes may start at another place in a row.
                if ((note.Start + way.LetGo) % speed == 0)
                    (note.Shape, note.Volume, note.LetGo) = (main, way.Volume, way.LetGo);
        foreach (var note in notes.Where(n => n.Shape == main))
            note.FadeOut = best.Key;
    }

    // Pans that move as a note's held are an envelope's, where one with 12 points can have made them, and otherwise the track's.
    private static void ShapePans(List<Note> notes)
    {
        foreach (var note in notes)
            note.Pan = note.At.Pan;
        var moving = notes.Where(n => n.Pans.Distinct().Count() > 1).ToList();
        var shapes = new List<(EnvelopeShape Shape, List<(Note Note, int Pan)> Notes)>();
        foreach (var alike in Alike(moving, n => n.Pans))
            Put(alike);
        shapes.RemoveAll(s => s.Shape.Fit(32, out var off) is null || off > 0);
        // One that's too short to have moved is of the envelope that the rest are, if it begins as it does.
        foreach (var alike in Alike([.. notes.Except(moving)], n => n.Pans))
            Put(alike, isNew: false);
        foreach (var (shape, its) in shapes)
            foreach (var (note, pan) in its)
                (note.PanShape, note.Pan) = (shape, pan);

        void Put(List<Note> alike, bool isNew = true)
        {
            var pans = alike[0].Pans;
            foreach (var pan in Enumerable.Range(0, 256).OrderBy(p => Math.Abs(p - 128)))
            {
                var at = shapes.FindIndex(s => s.Shape.CanTake(pans, pan));
                if (at < 0)
                    continue;
                shapes[at].Shape.Take(pans, pan);
                shapes[at].Notes.AddRange(alike.Select(n => (n, pan)));
                return;
            }
            if (!isNew)
                return;
            foreach (var pan in Enumerable.Range(0, 256).OrderBy(p => Math.Abs(p - 128)))
                if (EnvelopeShape.OfPan() is var shape && shape.Take(pans, pan))
                {
                    shapes.Add((shape, [.. alike.Select(n => (n, pan))]));
                    return;
                }
        }
    }

    // A pitch that swings from the start of every note as one wave does is the instrument's own vibrato.
    private static void Waver(List<Note> notes)
    {
        if (notes.Where(n => n.Rates.Length > 3 && n.Rates.Distinct().Count() > 2).MaxBy(n => n.Rates.Length) is not { } longest)
            return;
        foreach (byte type in new byte[] { 0, 1, 2, 3 })
            for (var depth = 1; depth <= 64; depth++)
                for (var rate = 1; rate <= 128; rate++)
                    if (Swings(longest, (type, (byte)depth, (byte)rate)))
                    {
                        foreach (var note in notes.Where(n => Swings(n, (type, (byte)depth, (byte)rate))))
                            note.Vibrato = (type, (byte)depth, (byte)rate);
                        return;
                    }

        static bool Swings(Note note, (byte Type, byte Depth, byte Rate) by)
        {
            var period = 4608 - note.Semitone * 64 - note.Fine / 2.0;
            for (var i = 0; i < note.Rates.Length; i++)
                if (note.Heard[i] > 0 && SequenceStream.Word(XmPlayer.HzOf(period - XmPlayer.SwingAt(by.Type, 0, by.Depth, by.Rate, i), isLinear: true)) != SequenceStream.Word(note.Rates[i]))
                    return false;
            return true;
        }
    }

    private static (List<XmInstrument> Instruments, int Off) Instruments(List<Note> notes, IReadOnlyList<ModuleSample> samples)
    {
        var made = new List<XmInstrument>();
        var off = 0;
        foreach (var its in notes.GroupBy(n => (n.At.Instrument, n.Shape, n.PanShape, n.Vibrato, n.Fine)).OrderBy(g => g.Key.Instrument).ThenByDescending(g => g.Count()))
        {
            var from = samples[its.Key.Instrument];
            var by = 0;
            var envelope = its.Key.Shape?.Fit(EnvelopeShape.Most, out by);
            var fadeOut = its.Any(n => n.LetGo is not null) ? its.Max(n => n.FadeOut) : 0;
            // With no envelope, a note that's let go stops at once and doesn't fade.
            if (fadeOut > 0)
                envelope ??= new XmEnvelope([(0, EnvelopeShape.Most), (1, EnvelopeShape.Most)]);
            off += by > 0 ? 1 : 0;
            var high = its.Max(n => n.Semitone);
            // A pattern's notes stop at B-7, 46 over C-4.
            var over = high > 46 ? high - 46 : 0;
            over = (over + 11) / 12 * 12;
            var end = Math.Min(from.LoopEnd ?? 0, from.Pcm.Length);
            var loops = from.LoopStart is { } s && s < end;
            made.Add(new XmInstrument(from.Name, [
                new XmSample(from.Name, from.Pcm, loops ? XmLoop.Forward : XmLoop.None, loops ? from.LoopStart!.Value : 0, loops ? end : 0,
                    (byte)its.CountBy(n => n.Volume).MaxBy(c => c.Value).Key, its.CountBy(n => (byte)n.Pan).MaxBy(c => c.Value).Key, its.Key.Fine, (sbyte)over),
            ], envelope, its.Key.PanShape?.Fit(32, out _), fadeOut, VibratoType: its.Key.Vibrato.Type, VibratoDepth: its.Key.Vibrato.Depth, VibratoRate: its.Key.Vibrato.Rate));
            foreach (var note in its)
                note.Instrument = made.Count;
        }
        if (made.Count > 127)
            throw new InvalidDataException($"Its notes fade in {made.Count} different ways, and a module has at most 128 instruments, so it can't be written as one.");
        return (made, off);
    }

    // Notes that are only pitches: a track that sounds nothing before its first note, if it has one.
    private static int Silent(SongTicks song, List<Note> notes, XmCell[][] rows, int speed, int instrument)
    {
        var tracks = 0;
        for (var t = 0; t < song.Tracks; t++)
        {
            var end = notes.Find(n => n.Track == t)?.Start ?? song.Ticks.Count;
            TrackTick was = default;
            var has = false;
            for (var i = 0; i < end; i++)
            {
                var now = song.Ticks[i][t];
                if (now.Volume > 0 && now.Hz > 0 && (was.Volume == 0 || now.Hz != was.Hz) && i % speed == 0)
                {
                    rows[i / speed][t] = new XmCell((byte)Math.Clamp(Pitch(now.Hz).Semitone + 49, 1, 96), (byte)instrument, 0, 0, 0);
                    has = true;
                }
                else if (now.Volume == 0 && was.Volume > 0 && rows[i / speed][t].Note == 0)
                    rows[i / speed][t] = new XmCell(XmCell.KeyOff, 0, 0, 0, 0);
                was = now;
            }
            tracks += has ? 1 : 0;
        }
        return tracks;
    }

    // Where a note's moved from one side to the other as it's held.
    private static void Pans(SongTicks song, List<Note> notes, XmCell[][] rows, int speed)
    {
        foreach (var note in notes.Where(n => n.PanShape is null))
        {
            var pan = note.At.Pan;
            for (var i = (note.Start / speed + 1) * speed; i < note.End; i += speed)
                if (song.Ticks[i][note.Track].Pan is var now && now != pan && rows[i / speed][note.Track] is { Effect: 0, Parameter: 0 } cell)
                {
                    rows[i / speed][note.Track] = cell with { Effect = 0x08, Parameter = now };
                    pan = now;
                }
        }
    }

    // Something of the whole song's, in whichever track has room.
    private static void Put(XmCell[] row, byte effect, byte parameter)
    {
        var at = Array.FindIndex(row, c => c is { Effect: 0, Parameter: 0 });
        if (at < 0)
            at = row.Length - 1;
        row[at] = row[at] with { Effect = effect, Parameter = parameter };
    }
}
