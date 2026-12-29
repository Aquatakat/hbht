namespace HBHT.Plugins.Music;

/// <summary>How two songs differ to the ear, by the ticks of each track: a track counts while it's sounding, at what the player keeps of its volume.</summary>
/// <param name="Sounding">The ticks that the first sounds on.</param>
/// <param name="Notes">Those on which a note starts in one alone.</param>
public readonly record struct SongCompare(int Sounding, int Notes, int Pitches, int Volumes, int Pans)
{
    public bool IsSame => Notes + Pitches + Volumes + Pans == 0;

    public static SongCompare Of(SongTicks one, SongTicks other)
    {
        var (sounding, notes, pitches, volumes, pans) = (0, 0, 0, 0, 0);
        for (var t = 0; t < one.Tracks; t++)
        {
            var has = false;
            for (var i = 0; i < one.Ticks.Count; i++)
            {
                var a = one.Ticks[i][t];
                var b = i < other.Ticks.Count && t < other.Tracks ? other.Ticks[i][t] : default;
                has |= a.Note;
                notes += a.Note != b.Note ? 1 : 0;
                if (!has)
                    continue;
                var level = (int)Math.Sqrt(a.Volume);
                volumes += level != (int)Math.Sqrt(b.Volume) ? 1 : 0;
                if (level == 0)
                    continue;
                sounding++;
                pitches += SequenceStream.Word(a.Hz) != SequenceStream.Word(b.Hz) ? 1 : 0;
                pans += a.Pan != b.Pan ? 1 : 0;
            }
        }
        return new SongCompare(sounding, notes, pitches, volumes, pans);
    }
}
