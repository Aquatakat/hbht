using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using HBHT.Plugins.Assets;

namespace HBHT.Plugins.Records;

/// <summary>
/// A way of holding something that a mod adds to the engine's own few (<see cref="Grips"/>, docs/formats/actors.md#grips): an item is held by it, and a model with fingers has a pose of them for it.
/// </summary>
/// <param name="Label">What it's called, for tools, and what an animation of a model's fingers is named by: <c>Grip Two Fingers</c> for "two fingers".</param>
/// <param name="Near">The grip that a model with no pose for this one takes in its place. With none, it's a closed hand's.</param>
public sealed record GripRecord(RecordId Id, string Label, [property: RefersTo(RecordTypes.Grip)] RecordId? Near = null);

/// <summary>
/// The ways of holding things that the engine has itself, each an ID in its own namespace with no record, <c>hbht:grip/hilt</c>, and which of them something is held by.
/// </summary>
public static class Grips
{
    /// <summary>What the IDs' keys may be, in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["hilt", "haft", "dagger", "bow", "shield", "handle", "closed"];

    /// <summary>Every one there is.</summary>
    public static IReadOnlyList<RecordId> All { get; } = [.. Keys.Select(k => RecordId.Parse($"{RecordId.EngineNamespace}:{RecordTypes.Grip}/{k}"))];

    public static RecordId Hilt => All[0];
    public static RecordId Haft => All[1];
    public static RecordId Dagger => All[2];
    public static RecordId Bow => All[3];
    public static RecordId Shield => All[4];
    public static RecordId Handle => All[5];
    public static RecordId Closed => All[6];

    // Of the game's own weapons: what's at least this much below the hand is a shaft held along its length, and what's no longer than this in all, and thrusts or is thrown, a dagger.
    private const float Shaft = 0.59f, Short = 0.7f;

    private static readonly ConditionalWeakTable<PluginSet, Models> Sets = [];

    /// <summary>Whether an ID is one of the engine's own, rather than a mod's.</summary>
    public static bool Is(RecordId id) => id.Type == RecordTypes.Grip && id.Namespace == RecordId.EngineNamespace;

    /// <summary>What one of the engine's is called.</summary>
    public static string NameOf(RecordId grip) => $"{char.ToUpperInvariant(grip.Key[0])}{grip.Key[1..]}";

    /// <summary>What one of the engine's is for, for whoever picks it.</summary>
    public static string Means(RecordId grip) => grip.Key switch
    {
        "hilt" => "One hand round a sword's hilt, or the handle of an axe or a mace.",
        "haft" => "A hand round a staff or a spear, along its length.",
        "dagger" => "One hand round a short blade's handle.",
        "bow" => "The left hand, round a bow.",
        "shield" => "The left hand, on the handle behind a shield.",
        "handle" => "Something that hangs from the fingers, as a bucket or a lantern does.",
        _ => "A closed hand, for anything else.",
    };

    /// <summary>What a grip is called in a sentence: a mod's by its label.</summary>
    public static string LabelOf(PluginSet plugins, RecordId grip) => Is(grip) ? grip.Key : plugins.TryGet<GripRecord>(grip)?.Label ?? grip.Key;

    /// <summary>The grip and those that do for it where a model has no pose for it, the nearest first.</summary>
    public static IReadOnlyList<RecordId> InTurn(PluginSet plugins, RecordId grip)
    {
        var all = new List<RecordId>();
        for (RecordId? at = grip; at is { } now && !all.Contains(now); at = Is(now) ? Next(now) : plugins.TryGet<GripRecord>(now)?.Near ?? Closed)
            all.Add(now);
        return all;

        // A closed hand is made up only where there's not even a hilt's.
        static RecordId Next(RecordId grip) => grip == Bow ? Haft : grip == Shield ? Handle : grip == Hilt || grip == Handle ? Closed : Hilt;
    }

    /// <summary>
    /// How a model is held, by the item it's of (<see cref="ItemRecord.Grip"/>), or where that doesn't say, by what the item is and how the model lies about the hand. What's no item's, an arrow or a flask, is in a closed hand. It's asked
    /// of the model, as a body holds one of those and not an item, so of two items with one model the first that says is gone by.
    /// </summary>
    public static RecordId For(PluginSet plugins, RecordId model) => Sets.GetValue(plugins, static p => new Models(p)).Of(model);

    private sealed class Models(PluginSet plugins)
    {
        private readonly ILookup<RecordId, ItemRecord> _items = plugins.All<ItemRecord>(RecordTypes.Item).Where(i => i.Model is not null).ToLookup(i => i.Model!.Value);
        private readonly ConcurrentDictionary<RecordId, RecordId> _known = new();

        public RecordId Of(RecordId model) => _known.GetOrAdd(model, m => _items[m].Select(i => i.Grip).FirstOrDefault(g => g is not null) ?? (_items[m].FirstOrDefault() is { } item ? Usual(item) : Closed));

        private RecordId Usual(ItemRecord item)
        {
            if (item.Hangs)
                return Handle;
            if (item.Kind == ItemKind.Shield)
                return Shield;
            if (item.Weapon is not { } weapon)
                return Closed;
            // What sends another thing flying is a bow.
            if (weapon.Missile?.Scene is not null)
                return Bow;
            var corners = SceneMesh.For(plugins, item.Model!.Value).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
            if (corners.Count == 0)
                return Hilt;
            var (low, high) = (corners.Min(c => c.Y), corners.Max(c => c.Y));
            return -low >= Shaft ? Haft : high - low <= Short && Requests.Number(weapon.Request) is ModelWords.Thrust or ModelWords.Throw ? Dagger : Hilt;
        }
    }
}
