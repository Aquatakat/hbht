using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What fields, types and kinds are called in words, made from what they're called in the JSON, so that a new one needs nothing here.</summary>
public static partial class FieldWords
{
    private static readonly ConcurrentDictionary<string, string> Labels = new(StringComparer.Ordinal);

    /// <summary>The few that their JSON names would leave unclear or spell wrong. The rest are their names, split into words.</summary>
    private static readonly Dictionary<string, string> Named = new(StringComparer.Ordinal)
    {
        ["id"] = "ID", ["ai"] = "AI", ["aiSpread"] = "AI spread", ["on"] = "On event", ["handler"] = "Function",
        ["mapobject"] = "map object", ["mapset"] = "map set", ["cameramove"] = "camera move", ["weaponskill"] = "weapon skill", ["containerkind"] = "container kind", ["newgame"] = "new game", ["menustyle"] = "menu style", ["menulook"] = "menu look",
        ["blocks"] = "Blocks the way", ["stateflags"] = "state flags", ["lua"] = "Lua file", ["who"] = "place in the party", ["worldmap"] = "world map", ["r"] = "Red", ["g"] = "Green", ["b"] = "Blue", ["a"] = "Solid",
        ["lineOfAction"] = "180° line",
    };

    /// <summary>A field's name as a label: "Stop reach" for <c>stopReach</c>.</summary>
    public static string Label(string name) => Labels.GetOrAdd(name, static n => Capital(Named.GetValueOrDefault(n) ?? Split(n)));

    /// <summary>A field's name as a label, by what it's a field of: a trigger is on an event, and an effect or a sound on someone. An op's ticks are shown in seconds.</summary>
    public static string Label(Type? holder, string name) => name == "on" && (holder == typeof(ShotEffect) || holder == typeof(CinematicSound)) ? "On whom"
        : name == "ticks" && typeof(ScriptOp).IsAssignableFrom(holder) ? "Seconds" : Label(name);

    /// <summary>A record type as a person calls it: "weapon skill" for <c>weaponskill</c>.</summary>
    public static string TypeName(string type) => Named.GetValueOrDefault(type) ?? type;

    /// <summary>An enum's member as a person reads it: "Melee caster" for <c>MeleeCaster</c>.</summary>
    public static string Member(string member) => Capital(Split(member));

    private static string Split(string name) => Humps().Replace(name, static m => $" {m.Value.ToLowerInvariant()}");

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>A name that starts with a capital as it goes in a sentence.</summary>
    internal static string Mid(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    [GeneratedRegex("(?<=[a-z0-9])[A-Z]")]
    private static partial Regex Humps();

    public static string A(string what) => ("aeiou".Contains(what[0], StringComparison.Ordinal) ? "an " : "a ") + what;

    /// <summary>Several of a type by what one's called: "entities" for "entity".</summary>
    public static string Many(string what) => what switch
    {
        "journal" => "journal entries",
        "loot" or "ai" or "AI" => what,
        _ when what.EndsWith('y') && what.Length > 1 && !"aeiou".Contains(what[^2], StringComparison.Ordinal) => what[..^1] + "ies",
        _ when what.EndsWith('s') || what.EndsWith("ch", StringComparison.Ordinal) => what.EndsWith("gs", StringComparison.Ordinal) ? what : what + "es",
        _ => what + "s",
    };

    /// <summary>The types a link may name: "a scene or an actor".</summary>
    public static string Either(IReadOnlyList<string> types) => types.Count == 1 ? A(TypeName(types[0]))
        : string.Join(", ", types.Take(types.Count - 1).Select(t => A(TypeName(t)))) + " or " + A(TypeName(types[^1]));

    /// <summary>The types a link may name, in a few words for a button: "scene or actor".</summary>
    public static string Names(IReadOnlyList<string> types) => types.Count switch
    {
        0 or > 3 => "record",
        1 => TypeName(types[0]),
        _ => string.Join(", ", types.Take(types.Count - 1).Select(TypeName)) + " or " + TypeName(types[^1]),
    };

    /// <summary>
    /// A description for someone making a mod: without what only this project's own readers want of it, the original's addresses and command numbers and the docs'
    /// places, which stand in brackets.
    /// </summary>
    public static string? Plain(string? description)
    {
        if (description is null)
            return null;
        string was;
        do
        {
            was = description;
            description = Asides().Replace(description, "");
        }
        while (description != was);
        return Spaces().Replace(description, "$1").Trim();
    }

    // An aside with an address, a doc or an ADR in it, or nothing but the original's numbers or its name for something.
    [GeneratedRegex(@"\s*\((?:[^()]*(?:0x[0-9A-Fa-f]{2,}|docs/|ADR \d|[Rr]oadmap|Borg\d|_func|dialoug)[^()]*|[\d–, ]+(?:and \d+)?(?:[,:][^()]*)?|\w+(?:\.\w+)+(?:, \w+(?:\.\w+)+)*)\)")]
    private static partial Regex Asides();

    [GeneratedRegex(@"\s+([.,;:])")]
    private static partial Regex Spaces();

    /// <summary>A description's first sentence, for a list.</summary>
    public static string First(string? description)
    {
        if (Plain(description) is not { } plain)
            return "";
        var end = plain.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? plain : plain[..(end + 1)];
    }

    /// <summary>What one of an object's kinds is called: "Set flag" for the op <c>flag.set</c>, "Npc" for a map object's <c>npc</c>.</summary>
    public static string KindName(Type type, string discriminator) => type == typeof(ScriptOp) ? OpWords.Name(discriminator)
        : type == typeof(Effect) ? OpWords.EffectName(discriminator)
        : type == typeof(MapObject) ? MapObjectKinds.Name(discriminator) : Label(discriminator);
}
