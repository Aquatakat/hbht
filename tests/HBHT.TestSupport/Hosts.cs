using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.TestSupport;

/// <summary>Records the cues a script sends.</summary>
public sealed class CueLog : IScriptHost
{
    public List<ScriptCue> Seen { get; } = [];

    public void Cue(ScriptCue cue) => Seen.Add(cue);
}

/// <summary>A map-object host that writes down everything it was asked, in order, for a test to look at.</summary>
public sealed class RecordingMapObjectHost : IMapObjectHost
{
    public List<TeleporterObject> Teleports { get; } = [];
    public List<(ItemPile Loot, int Gold)> Loots { get; } = [];
    public List<ScriptObject> Scripts { get; } = [];
    public List<PartyObject> Talks { get; } = [];
    public List<(SceneObject Actor, int Request)> Animations { get; } = [];
    public List<SceneObject> Changes { get; } = [];
    public List<OneShot> Sounds { get; } = [];

    /// <summary>Nothing was teleported, looted, started, animated, changed or played (a talk doesn't count).</summary>
    public bool Idle => Teleports.Count + Loots.Count + Scripts.Count + Animations.Count + Changes.Count + Sounds.Count == 0;

    public void Teleport(LoadedMap from, TeleporterObject teleporter) => Teleports.Add(teleporter);

    public void OpenLoot(ItemPile loot, int gold) => Loots.Add((loot, gold));

    public void StartScript(LoadedMap map, ScriptObject script) => Scripts.Add(script);

    public void Talk(LoadedMap map, PartyObject party) => Talks.Add(party);

    public void Animate(LoadedMap map, SceneObject actor, int request) => Animations.Add((actor, request));

    public void Changed(LoadedMap map, SceneObject scene) => Changes.Add(scene);

    public void Sound(OneShot sound) => Sounds.Add(sound);
}

/// <summary>A new game with a <see cref="MapObjectUse"/> over it and a host that writes down what it was asked.</summary>
public sealed record MapObjectPlay(GameState Game, RecordingMapObjectHost Host, MapObjectUse Use)
{
    public static MapObjectPlay NewGame(PluginSet set)
    {
        var game = GameState.NewGame(set);
        var host = new RecordingMapObjectHost();
        return new MapObjectPlay(game, host, new MapObjectUse(game, MenuText.From(set), host));
    }

    /// <summary>The chunk as it loads, with a generator of its own so what's used afterwards rolls the same.</summary>
    public LoadedMap Load(ChunkRecord map) =>
        LoadedMap.Activate(map, Worlds.Chunk(), Game.Flags, Game.Memory, Kinds.Container, Game.Party, new Lcg());
}
