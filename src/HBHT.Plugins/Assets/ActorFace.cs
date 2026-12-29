using HBHT.Plugins.Records;

namespace HBHT.Plugins.Assets;

/// <summary>What an expression is made of on a model: how much more of each of its shape keys, by <see cref="SceneFace.Shapes"/>' order, and poses of its face's bones, laid over whatever it's doing.</summary>
public sealed record FaceMake(IReadOnlyList<(int Shape, float More)> Shapes, IReadOnlyList<FacePose> Poses);

/// <summary>
/// The face of an actor (docs/formats/actors.md#expressions): which expressions it has and what each is made of, by the names of its model's shape keys and poses, and by what its record says over that.
/// </summary>
/// <param name="Scene">Its model's, without what mods' animations do with it.</param>
public sealed record ActorFace(SceneFace Scene, IReadOnlyDictionary<RecordId, FaceMake> Expressions)
{
    /// <summary>An actor's, or null for one with neither shape keys nor poses, as all of the game's are.</summary>
    public static ActorFace? For(PluginSet plugins, ActorRecord actor)
    {
        if (SceneJoints.For(plugins, actor.Scene)?.Face is not { } scene)
            return null;
        var names = scene.Shapes.Select(s => s.Name).ToList();
        var made = Records.Expressions.Of([.. Records.Expressions.In(plugins)], names, [.. scene.Poses.Select(p => p.Name)])
            .ToDictionary(e => e.Expression, e => new FaceMake([.. e.Shapes.Select(s => (names.IndexOf(s), 1f))], [.. e.Poses.Select(p => scene.Poses.First(o => o.Name == p))]));
        foreach (var said in actor.Expressions ?? [])
        {
            var make = new FaceMake([.. (said.Shapes ?? new Dictionary<string, float>()).Select(s => (names.IndexOf(s.Key), s.Value)).Where(s => s.Item1 >= 0)], [.. scene.Poses.Where(p => p.Name == said.Pose)]);
            if (make.Shapes.Count > 0 || make.Poses.Count > 0)
                made[said.Expression] = make;
            else
                made.Remove(said.Expression);
        }
        return new ActorFace(scene, made);
    }

    /// <summary>What to say of an expression that someone is told to have and whose model hasn't got it, or null where it has, or isn't there to be asked.</summary>
    /// <param name="who">An entity, or an actor by itself.</param>
    internal static string? Lacks(PluginSet plugins, RecordId who, RecordId expression)
    {
        var actor = who.Type == RecordTypes.Actor ? who : plugins.TryGet<DbRecord>(who)?.Body?.Actor;
        if (actor is not { } id || plugins.TryGet<ActorRecord>(id) is not { } its || plugins.FindAsset(its.Scene, "glb") is null || For(plugins, its) is var face && face?.Expressions.ContainsKey(expression) == true)
            return null;
        var called = All(plugins).ToDictionary(e => e.Id, e => e.Label);
        var has = face?.Expressions.Keys.Select(e => called.GetValueOrDefault(e, e.ToString())).ToList() ?? [];
        return $"{plugins.TryGet<DbRecord>(who)?.Name ?? who.ToString()}'s face stays as it is: their model has no {called.GetValueOrDefault(expression, expression.ToString())}. "
            + (has.Count > 0 ? $"It has {string.Join(", ", has)}." : id.Namespace == RecordId.BaseNamespace ? "The game's own models have painted faces." : "A shape key or a pose of its face named for one gives it that.");
    }

    private static IEnumerable<(RecordId Id, string Label)> All(PluginSet plugins) => Records.Expressions.In(plugins);
}
