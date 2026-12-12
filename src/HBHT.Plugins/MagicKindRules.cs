using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What aspects, schools and elements ask of their fields and of what names them (docs/systems/magic.md#the-records): an aspect, school or element a plugin
/// has where one is named, factors that aren't below 0, and a moon's table of a factor a phase.
/// </summary>
internal static class MagicKindRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        AspectRecord aspect => [.. Factors("fighting", aspect.Fighting), .. Factors("casting", aspect.Casting), .. Moon(aspect.CastingByMoon)],
        ElementRecord element =>
        [
            .. Named("school", element.School, RecordTypes.School, "a school", set), .. Named("aspect", element.Aspect, RecordTypes.Aspect, "an aspect", set),
            .. (element.Covers ?? []).SelectMany((e, i) => Named($"covers[{i}]", e, RecordTypes.Element, "an element", set)),
        ],
        SchoolRecord { Spellbook: { } book } => book.SelectMany((s, i) => Named($"spellbook[{i}]", s, RecordTypes.School, "a school", set)),
        SpellRecord spell =>
        [
            .. Named("aspect", spell.Aspect, RecordTypes.Aspect, "an aspect", set),
            .. Named("needsAspect", spell.NeedsAspect, RecordTypes.Aspect, "an aspect", set), .. Factors("byPartOfDay", spell.ByPartOfDay),
        ],
        EntityRecord { Sheet: { } sheet } => Named("sheet.aspect", sheet.Aspect, RecordTypes.Aspect, "an aspect", set),
        ItemRecord { Bonuses: { } bonuses } => Named("bonuses.aspect", bonuses.Aspect, RecordTypes.Aspect, "an aspect", set),
        MagicRecord magic => Factors("chance.byPartOfDay", magic.Chance.ByPartOfDay),
        _ => [],
    };

    private static IEnumerable<(string, string)> Named(string at, RecordId? id, string type, string what, PluginSet set)
    {
        if (id is not { } named)
            yield break;
        if (named.Type != type)
            yield return (at, $"{named} isn't {what}.");
        else if (!set.Contains(named))
            yield return (at, $"There's no {named} in any plugin.");
    }

    private static IEnumerable<(string, string)> Factors(string at, DayFactors? factors)
    {
        if (factors is { } f && !(f.Morning >= 0 && f.Midday >= 0 && f.Afternoon >= 0 && f.Evening >= 0 && f.Night >= 0))
            yield return (at, "A factor by the part of the day isn't below 0.");
    }

    private static IEnumerable<(string, string)> Moon(IReadOnlyList<float>? factors)
    {
        if (factors is null)
            yield break;
        if (factors.Count != AspectRecord.MoonPhases)
            yield return ("castingByMoon", $"The moon has {AspectRecord.MoonPhases} phases, 0 new to 3 full: it needs a factor for each.");
        if (factors.Any(f => !(f >= 0)))
            yield return ("castingByMoon", "A factor by the moon's phase isn't below 0.");
    }
}
