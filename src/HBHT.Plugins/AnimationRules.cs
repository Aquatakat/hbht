using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What's asked of a mod's own animation where a record plays it: that the scene it's played on has the joints it moves (docs/formats/animation.md#a-mods-animations).</summary>
internal static class AnimationRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        ActorRecord actor => actor.States.SelectMany(s => Misfit($"states[{PositionalLists.NameOf(s) ?? s.Index.ToString(System.Globalization.CultureInfo.InvariantCulture)}].animation", actor.Scene, s.Animation, set))
            .Concat((actor.Grips ?? []).SelectMany(g => Misfit($"grips[{g.Grip}].animation", actor.Scene, g.Animation, set))),
        CinematicRecord cinematic => cinematic.Shots.SelectMany((s, i) => s is { Scene: { } scene, Animation: { } animation } ? Misfit($"shots[{i}].animation", scene, animation, set) : []),
        ShotRecord shot => shot.Cast.Where(m => m.Model is { Type: RecordTypes.Scene })
            .SelectMany(m => (m.Cues ?? []).Where(c => c.Animation is not null).SelectMany(c => Misfit($"cast[{m.Key}].cues[{c.Tick.ToString(System.Globalization.CultureInfo.InvariantCulture)}].animation", m.Model!.Value, c.Animation!.Value, set))),
        TitleRecord title => title.Flycams.SelectMany((f, i) => Misfit($"flycams[{i}].animation", f.Scene, f.Animation, set)),
        _ => [],
    };

    private static IEnumerable<(string, string)> Misfit(string path, RecordId scene, RecordId animation, PluginSet set)
    {
        // One that isn't there, or a scene that isn't, is a problem of its own.
        if (animation.Namespace == RecordId.BaseNamespace || ModClip.For(set, animation) is not { } clip || SceneJoints.For(set, scene) is not { } joints || clip.Misfit(joints, scene) is not { } why)
            yield break;
        yield return (path, $"{animation} doesn't fit. {why}");
    }
}
