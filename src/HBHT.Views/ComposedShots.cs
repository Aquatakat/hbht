using HBHT.Core.Cinematics;
using HBHT.Core.Sky;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Makes composed shots ready for a cinematic (docs/systems/cinematics.md#composed-shots), each on another thread from when it's asked for, so that it's there by its cut. One that isn't yet is waited for.
/// </summary>
public sealed class ComposedShots(Func<PluginSet> now, Models models, bool isSmoothed) : IDisposable
{
    private readonly Texture2D? _shadow = now().FindAsset(RecordId.Hex(RecordTypes.Texture, 0x0003), "png") is { } png ? Png.Texture(png) : null;
    private readonly Dictionary<RecordId, Task<ShotWorld?>> _making = [];

    /// <summary>The game the shots are shown in, whose party and flags they have, as it's copied for each.</summary>
    public required Func<SaveGame> Game { get; set; }

    /// <summary>How the sky places its clouds, sun, moon and stars.</summary>
    public SkyPlacement Placement { get; set; }

    /// <summary>How many times the original's drops its rain and snow have, as the player has it. The editor's is what a new player has.</summary>
    public float RainDensity { get; set; } = Core.Enhancements.Enhanced.PrecipitationDensity;

    /// <summary>Whether a shot that's been asked for is made.</summary>
    public bool IsMade(RecordId shot) => _making.TryGetValue(shot, out var made) && made.IsCompleted;

    /// <summary>When a shot is made, which it's asked for if it hasn't been.</summary>
    public Task Making(RecordId shot)
    {
        Prepare(shot);
        return _making[shot];
    }

    /// <summary>Starts making a shot, if it isn't being made.</summary>
    public void Prepare(RecordId shot)
    {
        if (_making.ContainsKey(shot))
            return;
        var (plugins, game, placement, density) = (now(), Game(), Placement, RainDensity);
        _making[shot] = Task.Run(() => Make(plugins, shot, game, placement, density));
    }

    private ShotWorld? Make(PluginSet plugins, RecordId id, SaveGame game, SkyPlacement placement, float density)
    {
        try
        {
            if (plugins.TryGet<ShotRecord>(id) is not { } shot)
                return null;
            var stage = new ShotStage(plugins, game, shot) { RainDensity = density };
            stage.Zone?.Sky.Placement = placement;
            return new ShotWorld(plugins, models, new ShotPlay(plugins, stage, shot), _shadow, isSmoothed);
        }
        catch (InvalidDataException e)
        {
            // Told where records' problems are, too.
            GD.PushWarning($"{id} can't be shown: {e.Message}");
            return null;
        }
    }

    /// <summary>A shot to show, which is waited for if it isn't made yet; or null for one that can't be.</summary>
    public ComposedView? Take(RecordId shot)
    {
        Prepare(shot);
        _making.Remove(shot, out var making);
        while (!making!.IsCompleted)
        {
            // Some of what makes it waits for the renderer, which answers on this thread.
            RenderingServer.ForceSync();
        }
        if (making.GetAwaiter().GetResult() is { } world)
            return new ComposedView(now(), world, isSmoothed);
        // It isn't tried again till what it's made from has changed.
        _making[shot] = making;
        return null;
    }

    /// <summary>Lets go of what was asked for and not taken, now or as soon as it's made.</summary>
    public void Clear()
    {
        _leaving.AddRange(_making.Values);
        _making.Clear();
        _leaving.RemoveAll(m =>
        {
            if (!m.IsCompleted)
                return false;
            if (m.IsCompletedSuccessfully)
                m.Result?.Free();
            return true;
        });
    }

    private readonly List<Task<ShotWorld?>> _leaving = [];

    /// <summary>Lets go of everything, having waited for what's being made, as Godot frees what that uses once the tree has gone.</summary>
    public void Dispose()
    {
        while (_leaving.Concat(_making.Values).Any(m => !m.IsCompleted))
            RenderingServer.ForceSync();
        Clear();
    }
}
