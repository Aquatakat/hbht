using System.Numerics;
using System.Text.Json;
using HBHT.Plugins;

namespace HBHT.Editor;

/// <summary>A place on the map that a cut-scene is written for, before anything there starts it.</summary>
/// <param name="At">In the chunk.</param>
/// <param name="IsFresh">Whether it was picked since the mod was opened, so that it's what the author means to see, whatever starts the scene elsewhere.</param>
public readonly record struct StageSpot(RecordId Chunk, Vector3 At, bool IsFresh = true);

/// <summary>
/// The spots that a mod's cut-scenes were given (docs/systems/editor.md#a-scene-with-no-place-yet). They're kept beside the mod's tabs and not in the mod, as they're only where the author looks: the game goes by what
/// starts a scene.
/// </summary>
/// <param name="file">Where they're kept, or null for as long as this is.</param>
public sealed class StageSpots(string? file)
{
    private Dictionary<string, StageSpot>? _all;

    private Dictionary<string, StageSpot> All => _all ??= Read();

    public StageSpot? this[RecordId script]
    {
        get => All.TryGetValue(script.ToString(), out var spot) ? spot : null;
        set
        {
            if (value is { } spot)
                All[script.ToString()] = spot;
            else if (!All.Remove(script.ToString()))
                return;
            Write();
        }
    }

    /// <summary>Has the spots go on with scripts and chunks that have been renamed.</summary>
    /// <param name="now">What each is called now, or null for one that's called what it was.</param>
    public void Rename(Func<RecordId, RecordId?> now)
    {
        var renamed = All.ToDictionary(s => RecordId.TryParse(s.Key, out var script) && now(script) is { } id ? id.ToString() : s.Key, s => now(s.Value.Chunk) is { } chunk ? s.Value with { Chunk = chunk } : s.Value);
        if (renamed.Count == All.Count && renamed.All(s => All.TryGetValue(s.Key, out var was) && was == s.Value))
            return;
        _all = renamed;
        Write();
    }

    // As the file has one: its chunk, and where in it.
    private sealed record Kept(string Chunk, float[] At);

    private static readonly JsonSerializerOptions Format = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private Dictionary<string, StageSpot> Read()
    {
        try
        {
            if (file is not null && File.Exists(file) && JsonSerializer.Deserialize<Dictionary<string, Kept>>(File.ReadAllText(file), Format) is { } kept)
            {
                return kept.Where(k => k.Value is { At.Length: 3 } && RecordId.TryParse(k.Value.Chunk, out _))
                    .ToDictionary(k => k.Key, k => new StageSpot(RecordId.Parse(k.Value.Chunk), new Vector3(k.Value.At), IsFresh: false));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // It's only where a scene was looked at, which can be picked again.
        }
        return [];
    }

    private void Write()
    {
        if (file is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(All.ToDictionary(s => s.Key, s => new Kept(s.Value.Chunk.ToString(), [s.Value.At.X, s.Value.At.Y, s.Value.At.Z])), Format));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // As above.
        }
    }
}
