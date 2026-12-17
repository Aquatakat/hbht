using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a stat's or skill's record asks of where a sheet starts (docs/systems/characters.md#a-mods-own-stats-and-skills): a sheet that leaves it out
/// starts at its <c>starts</c>, which must be a value training could reach, from 0 to its base cap; and the stats a cast and a resist roll weigh.
/// </summary>
internal static class SheetRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        StatRecord { Starts: { } starts } stat when starts < 0 || starts > stat.BaseCap =>
            [("starts", $"A sheet that leaves the stat out starts at 0 to its base cap, {stat.BaseCap}; {starts} isn't.")],
        SkillRecord { Starts: { } starts } skill when starts < 0 || starts > skill.BaseCap =>
            [("starts", $"A sheet that leaves the skill out starts at 0 to its base cap, {skill.BaseCap}; {starts} isn't. Leave it out for one that can't be learnt.")],
        _ => [],
    };
}
