namespace HBHT.Plugins.Assets;

/// <summary>What's learnt of a recording by hearing all of it: how loud it is, how long it's silent for first, and its shape, for drawing.</summary>
/// <param name="Loudness">In LUFS, or negative infinity for silence.</param>
/// <param name="Peak">The furthest a sample is from nothing, 1 being full scale.</param>
/// <param name="SilentFor">How many seconds there are before anything's heard.</param>
/// <param name="Shape">The least and the most that its samples come to over each stretch of it, a pair for each.</param>
public sealed record RecordingMeasure(double Loudness, float Peak, double SilentFor, IReadOnlyList<(float Least, float Most)> Shape)
{
    // What's quieter is taken for silence: a thousandth of full scale.
    private const float Silent = 0.001f;

    /// <summary>The furthest that a sound's loudest moment may be over its loudness before it goes by the moment, in dB, so that the crack of a whip isn't brought up till it's cut off at the top.</summary>
    private const double MostCrest = 25;

    /// <summary>Whether there's nothing in it to be heard.</summary>
    public bool IsSilent => Peak < Silent;

    /// <summary>The loudness that the game goes by in playing it, to a tenth.</summary>
    public double PlayedBy => Math.Round(Math.Clamp(Math.Max(Loudness, 20 * Math.Log10(Peak) - MostCrest), -70, 20), 1);

    /// <summary>Hears a recording through, which for a song of three minutes takes about a second. One that's spoiled part-way is an <see cref="InvalidDataException"/>.</summary>
    /// <param name="parts">How many stretches its shape is to be of.</param>
    public static RecordingMeasure Of(RecordingFile file, int parts = 0, CancellationToken stop = default)
    {
        using var reader = file.Open();
        var (loudness, samples) = (new Loudness(file.Rate, file.Channels), new float[8192 * file.Channels]);
        var shape = new (float Least, float Most)[parts];
        var (at, first) = (0L, -1L);
        while (at < file.Frames && reader.Read(samples) is > 0 and var had)
        {
            stop.ThrowIfCancellationRequested();
            var heard = samples.AsSpan(0, had * file.Channels);
            loudness.Add(heard);
            for (var i = 0; i < heard.Length && (first < 0 || parts > 0); i++)
            {
                var frame = at + i / file.Channels;
                if (first < 0 && Math.Abs(heard[i]) >= Silent)
                    first = frame;
                if (parts > 0)
                {
                    ref var part = ref shape[Math.Min(parts - 1, (int)(frame * parts / file.Frames))];
                    part = (Math.Min(part.Least, heard[i]), Math.Max(part.Most, heard[i]));
                }
            }
            at += had;
        }
        // The last block or so of a file may be left out of it by what wrote it. More than that is gone.
        if (at < file.Frames - file.Rate / 4)
            throw new InvalidDataException($"It says it's {file.Seconds:0.#} seconds long, and only {(double)at / file.Rate:0.#} can be read. Export or copy it again.");
        return new RecordingMeasure(loudness.Measure(), loudness.Peak, first < 0 ? file.Seconds : (double)first / file.Rate, shape);
    }
}
