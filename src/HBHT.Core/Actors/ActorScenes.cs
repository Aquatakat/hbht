using System.Runtime.CompilerServices;
using HBHT.Plugins;
using HBHT.Plugins.Assets;

namespace HBHT.Core.Actors;

/// <summary>
/// The actors' scenes the core plays without a view, read once for a plugin set (<see cref="SceneAsset"/>), and kept as long as
/// the set is. Safe across threads.
/// </summary>
public sealed class ActorScenes
{
    private static readonly ConditionalWeakTable<PluginSet, ActorScenes> Sets = [];

    private readonly PluginSet _plugins;
    private readonly Dictionary<RecordId, SceneAsset?> _scenes = [];

    private ActorScenes(PluginSet plugins) => _plugins = plugins;

    /// <summary>The scenes of <paramref name="plugins"/>.</summary>
    public static ActorScenes Of(PluginSet plugins) => Sets.GetValue(plugins, p => new ActorScenes(p));

    /// <summary>A scene's asset, or null if no plugin has it.</summary>
    public SceneAsset? Get(RecordId scene)
    {
        lock (_scenes)
        {
            if (_scenes.TryGetValue(scene, out var found))
                return found;
            return _scenes[scene] = _plugins.FindAsset(scene, "glb") is { } path ? SceneAsset.Parse(File.ReadAllBytes(path)) : null;
        }
    }
}
