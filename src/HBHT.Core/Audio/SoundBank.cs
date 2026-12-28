using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Audio;

/// <summary>
/// The sequences played so far, loaded from the plugins as they're first asked for and kept, with the samples they
/// share. A sequence no plugin has, or whose assets are missing, plays nothing.
/// </summary>
public sealed class SoundBank(PluginSet plugins)
{
    private readonly Dictionary<RecordId, Sequence?> _sequences = [];
    private readonly Dictionary<RecordId, short[]> _samples = [];

    /// <summary>A sequence that couldn't be loaded, and why: for the log.</summary>
    public event Action<RecordId, string>? Missing;

    /// <summary>Puts a sequence made in code in place of the plugins' own, as tests do.</summary>
    public void Add(RecordId id, Sequence sequence) => _sequences[id] = sequence;

    /// <summary>
    /// Plays a moment of a mod's own files to nobody, one of each kind, on another thread, so that what's done once for them all is done before the first is asked for: a tenth of a second, most of it the decoder's code being made
    /// ready. With no such files it does nothing.
    /// </summary>
    /// <param name="rate">The rate they'll be mixed at.</param>
    public Task WarmAsync(int rate)
    {
        var files = plugins.Recordings().Select(r => r.Path).ToList();
        return files.Count == 0 ? Task.CompletedTask : Task.Run(() =>
        {
            var done = new HashSet<(bool, int, int)>();
            foreach (var path in files)
            {
                try
                {
                    var file = RecordingFile.Read(path);
                    if (!done.Add((file.IsWav, file.Rate, file.Channels)))
                        continue;
                    var engine = new AudioEngine(rate);
                    var handle = engine.Play(Sequence.Of(new Recording(file)));
                    var heard = new short[1024];
                    engine.Render(heard);
                    engine.Advance(handle, file.Seconds / 2);
                    engine.Render(heard);
                    engine.StopAll();
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    // It's said as it's asked for.
                }
            }
        });
    }

    public Sequence? Get(RecordId id)
    {
        if (_sequences.TryGetValue(id, out var sequence))
            return sequence;
        try
        {
            sequence = plugins.TryGet<SequenceRecord>(id) is null ? null : Sequence.Load(plugins, id, _samples);
            if (sequence is null)
                Missing?.Invoke(id, "no plugin has it");
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Missing?.Invoke(id, e.Message);
        }
        return _sequences[id] = sequence;
    }
}
