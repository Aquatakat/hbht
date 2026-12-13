using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What aspects, schools and elements ask of their fields and of what names them (docs/systems/magic.md#the-records): an aspect, school or element a plugin
/// has where one is named (an entity's schools it learns among them), factors that aren't below 0, and a moon's table of a factor a phase. And what effects ask
/// (docs/systems/magic.md#the-effect-vocabulary): a heal that heals, a corrosion that lasts, a burst that reaches, Teleportation placed and
/// its caster's alone, a placed area with a radius, a part of the day held with the sky at an hour of the day, and bars on types there are.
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
            .. Targeting(spell), .. Effects("effects", spell.Effects, spell.Duration),
        ],
        EntityRecord entity =>
        [
            .. Named("sheet.aspect", entity.Sheet?.Aspect, RecordTypes.Aspect, "an aspect", set), .. Bars(entity.Combat?.Bars),
            .. (entity.Sheet?.Learns ?? []).SelectMany((s, i) => Named($"sheet.learns[{i}]", s, RecordTypes.School, "a school", set)),
        ],
        ItemRecord item => [.. Named("bonuses.aspect", item.Bonuses?.Aspect, RecordTypes.Aspect, "an aspect", set), .. Effects("effects", item.Effects, item.Duration)],
        SkillRecord { Actions: { } actions } => actions.SelectMany(a => Effects($"actions[{a.Key}].effects", a.Effects, null)),
        MagicRecord magic => [.. Factors("chance.byPartOfDay", magic.Chance.ByPartOfDay), .. Numbers(magic)],
        _ => [],
    };

    private static IEnumerable<(string, string)> Numbers(MagicRecord magic)
    {
        if (magic.Cost is null || magic.Cost.Least < 0)
            yield return ("cost", "A cast's cost is a share of its level off the spell's Stamina, at least 0.");
        if (magic.LevelsPerTarget < 1)
            yield return ("levelsPerTarget", "A by-level spell takes a target for each 1 level or more.");
        if (magic.PotionMargin is < 0 or > 255)
            yield return ("potionMargin", "A margin is from 0 to 255.");
    }

    private static IEnumerable<(string, string)> Targeting(SpellRecord spell)
    {
        var targeting = spell.Targeting;
        if (targeting.Placed && targeting.Radius is null)
            yield return ("targeting.radius", "A placed area needs a radius, in cells at the cast's level.");
        if (!targeting.Placed && targeting.Radius is not null)
            yield return ("targeting.radius", "Only a placed area has a radius: another spell's reach is its range.");
        if (spell.Effects?.Any(e => e is TeleportEffect) == true && targeting is not { Placed: true, Count: SpellTargetCount.Self })
            yield return ("targeting", "A teleport moves its caster to the point placed: its spell is placed, and its count is Self.");
    }

    private static IEnumerable<(string, string)> Effects(string path, IReadOnlyList<Effect>? effects, EffectDuration? duration)
    {
        for (var i = 0; i < effects?.Count; i++)
        {
            var at = $"{path}[{i}]";
            switch (effects[i])
            {
                case HealPerRoundEffect heal when !Heals(heal.Amount, heal.PerMargin):
                    yield return (at, "A heal each round has an amount, or hit points a point of the margin (perMargin), and neither below 0.");
                    break;
                case CheatDeathEffect cheat when !Heals(cheat.Amount, cheat.PerMargin):
                    yield return (at, "A cheated death heals an amount, or hit points a point of the margin (perMargin), and neither below 0.");
                    break;
                case BlastEffect { Reach: < 0 } or CorrodeEffect { Reach: < 0 }:
                    yield return ($"{at}.reach", "A reach isn't below 0 cells.");
                    break;
                case CorrodeEffect when duration is null:
                    yield return (at, "A corrosion lasts as long as its record's duration, and this has none.");
                    break;
                case PartOfDayEffect { SkyHour: not (>= 0 and <= 24) }:
                    yield return ($"{at}.skyHour", "The sky eases to an hour of the day, from 0 to 24.");
                    break;
                case PartOfDayEffect { Part: not (>= PartOfDay.Morning and <= PartOfDay.Night) }:
                    yield return ($"{at}.part", "A day has five parts, Morning to Night.");
                    break;
            }
        }

        static bool Heals(Magnitude? amount, int perMargin) => perMargin >= 0 && amount is null or { Flat: >= 0, PerLevel: >= 0 }
            && (perMargin > 0 || amount is { Flat: > 0 } or { PerLevel: > 0 });
    }

    private static IEnumerable<(string, string)> Bars(EffectBar? bars)
    {
        for (var i = 0; i < bars?.Effects.Count; i++)
        {
            if (!Effect.Types.Contains(bars.Effects[i]))
                yield return ($"combat.bars.effects[{i}]", $"There's no effect of the type {bars.Effects[i]}: it's one of {string.Join(", ", Effect.Types)}.");
        }
    }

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
