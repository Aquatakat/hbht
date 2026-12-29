using System.Collections.Frozen;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Records;

/// <summary>
/// An expression that a mod adds to those there are (<see cref="Expressions"/>), <c>mymod:expression/smirk</c>, which a model has by a shape key or an animation of its name (docs/formats/actors.md#expressions).
/// </summary>
/// <param name="Label">What it's called, and what a model's shape key or animation for it is: <c>smirk</c>.</param>
public sealed record ExpressionRecord(RecordId Id, string Label);

/// <summary>
/// The expressions that any mod's model may have and any scene ask for, in the engine's own namespace with no record: <c>hbht:expression/smile</c> (docs/formats/actors.md#expressions). They're few, so that one mod's scenes suit
/// another's people; a mod adds its own as records (<see cref="ExpressionRecord"/>).
/// </summary>
public static class Expressions
{
    // Each by its key, what it's told by for whoever picks it, and the other words that artists and programs call it by.
    private static readonly (string Key, string Means, string[] Also)[] Known =
    [
        ("smile", "Pleased: a mouth that turns up.", ["smiling", "happy", "joy"]),
        ("frown", "Displeased or doubtful: a mouth that turns down, or a drawn brow.", ["frowning"]),
        ("angry", "Angry: the brows down and the mouth hard.", ["anger", "mad"]),
        ("sad", "Sad: the brows up in the middle and the mouth down.", ["sadness", "sorrow"]),
        ("surprised", "Surprised: the brows up and the eyes and mouth open.", ["surprise", "shocked"]),
        ("afraid", "Afraid: the eyes wide and the mouth drawn back.", ["fear", "scared", "fearful"]),
        ("blink", "The eyes shut. The model blinks by it, by itself, and someone who's told to have it keeps them shut.", ["eyes closed", "eye closed", "eyes close", "eye close", "eyes shut", "eye shut", "close eyes", "shut eyes"]),
    ];

    /// <summary>What the IDs' keys may be, in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<string> Keys { get; } = [.. Known.Select(k => k.Key)];

    /// <summary>Every one there is but for mods'.</summary>
    public static IReadOnlyList<RecordId> All { get; } = [.. Keys.Select(k => RecordId.Parse($"{RecordId.EngineNamespace}:{RecordTypes.Expression}/{k}"))];

    /// <summary>The eyes shut, which a model blinks by.</summary>
    public static RecordId Blink { get; } = All[^1];

    private static readonly FrozenDictionary<RecordId, (string Means, string[] Also)> ById = Known.Zip(All).ToFrozenDictionary(k => k.Second, k => (k.First.Means, k.First.Also));

    /// <summary>Whether an ID is one of these, rather than a mod's record's.</summary>
    public static bool Is(RecordId id) => id.Type == RecordTypes.Expression && id.Namespace == RecordId.EngineNamespace;

    /// <summary>What one looks like, for whoever picks it.</summary>
    public static string Means(RecordId expression) => ById[expression].Means;

    /// <summary>What one of these is called.</summary>
    public static string NameOf(RecordId expression) => expression.Key;

    /// <summary>All there are with some mods, each with what it's called, the engine's first.</summary>
    public static IEnumerable<(RecordId Id, string Label)> In(PluginSet plugins) => All.Select(i => (i, NameOf(i))).Concat(plugins.All<ExpressionRecord>(RecordTypes.Expression).Select(e => (e.Id, e.Label)));

    // ---- By name -----------------------------------------------------------------------------------------------------------

    // Which side of a face a name is of, what part of one, and what programs put about it.
    private static readonly HashSet<string> Sides = ["l", "r", "left", "right"], Parts = ["mouth", "mth", "eye", "eyes", "brow", "brows", "eyebrow", "eyebrows"],
        Fluff = ["face", "facial", "expression", "expressions", "expr", "fcl", "all", "vrc", "key", "shape", "action", "armature", "pose"];

    /// <summary>Whether a name says that it's of a face, whatever expression it is.</summary>
    internal static bool SaysFace(string name) => ModelWords.Of(name).Any(w => w is "face" or "facial" or "expression" or "expr");

    /// <summary>
    /// Which of some names make an expression, by the words in them: the one that's just its name; or else those of the two sides, <c>smile.L</c> and <c>smile.R</c>; or else those of a part of the face, <c>mouthSmileLeft</c>.
    /// Its own name goes before another word for it, so that a model with both a smile and a joy keeps them apart. None where nothing is.
    /// </summary>
    internal static IReadOnlyList<string> Named(RecordId expression, string label, IEnumerable<string> names)
    {
        var all = names.Select(n => (Name: n, Words: ModelWords.Of(n))).ToList();
        foreach (var called in new[] { label }.Concat(ById.TryGetValue(expression, out var known) ? known.Also : []))
        {
            var words = ModelWords.Of(called);
            if (words.Count == 0)
                continue;
            var found = all.Select(n => (n.Name, IsSided: n.Words.Any(Sides.Contains), Part: PartIn(n.Words, words))).Where(n => n.Part is not null).ToList();
            foreach (var tier in new[] { found.Where(f => f.Part == false), found.Where(f => f.Part == true) })
            {
                if (tier.Where(f => !f.IsSided).Select(f => f.Name).FirstOrDefault() is { } whole)
                    return [whole];
                if (tier.Any())
                    return [.. tier.Select(f => f.Name)];
            }
        }
        return [];

        // Whether it's of a part of the face alone, or null for another thing altogether.
        static bool? PartIn(List<string> name, List<string> words)
        {
            // Of "face.left" the side is what's left.
            var rest = name.Where(w => !Sides.Contains(w) || words.Contains(w)).ToList();
            var own = rest.Where(w => !Fluff.Contains(w) || words.Contains(w)).ToList();
            return own.SequenceEqual(words) ? false : own.Where(w => !Parts.Contains(w)).SequenceEqual(words) ? true : null;
        }
    }

    /// <summary>The expressions that a model has, by the names of its shape keys and of its poses, without what its actor's record says.</summary>
    internal static IEnumerable<(RecordId Expression, IReadOnlyList<string> Shapes, IReadOnlyList<string> Poses)> Of(IReadOnlyList<(RecordId Id, string Label)> expressions, IReadOnlyList<string> shapes, IReadOnlyList<string> poses)
    {
        foreach (var (id, label) in expressions)
        {
            var (shape, pose) = (Named(id, label, shapes), Named(id, label, poses));
            if (shape.Count > 0 || pose.Count > 0)
                yield return (id, shape, pose);
        }
    }
}
