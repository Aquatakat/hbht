using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What a skill's lock levels and its actions' words ask (docs/systems/characters.md#skill-checks, docs/systems/characters.md#skill-actions): levels beside
/// a lock check, and none without one, none below 0; and the lines an action says, each it needs and none it never says, with no
/// placeholder the engine has nothing for there (<see cref="ActionText"/>).
/// </summary>
internal static class SkillUseRules
{
    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record is SkillRecord skill
        ? [.. Locks(skill.Checks), .. (skill.Actions ?? []).SelectMany(Text)]
        : [];

    private static IEnumerable<(string, string)> Locks(SkillChecks? checks)
    {
        if (checks?.Lock is not null && checks.LockLevels is null)
            yield return ("checks.lockLevels", "A lock check needs its lockLevels beside it: how far its picker reaches and how far beyond them a lock is.");
        if (checks?.Lock is null && checks?.LockLevels is not null)
            yield return ("checks.lockLevels", "Lock levels go beside a lock check, and this skill has none.");
        if (checks?.LockLevels is { } levels && (levels.Most < 0 || levels.ALittle < 0 || levels.Definitely < 0))
            yield return ("checks.lockLevels", "A lock's levels aren't below 0.");
    }

    // The lines an action says, by what it is: each with whether it says it, whether it may leave it out, and the placeholders it may hold.
    private static IEnumerable<(string, string)> Text(SkillAction action)
    {
        var at = $"actions[{action.Key}].text";
        var text = action.Text ?? new ActionText();
        var lines = new List<(string Name, string? Line, bool Says, bool Optional, string[] May)>();
        string[] crafted = [ActionText.User, ActionText.Product];
        var craft = action.Craft is not null;
        var potions = action.Craft == CraftManner.Potion;
        var performance = action.Effects?.OfType<PerformanceEffect>().Any() == true;
        var chooses = action.Effects?.OfType<RestoreStatEffect>().Any(r => r.Stats.Count > 1) == true;
        string[] people = chooses ? [ActionText.User, ActionText.Target, ActionText.Stat] : [ActionText.User, ActionText.Target];
        // A performance is the battle's alone, whatever its places say (which SkillActionRules refuses otherwise).
        var menu = !craft && !performance && action.Places.HasFlag(SkillActionPlaces.Menu);
        var battle = !craft && (performance || action.Places.HasFlag(SkillActionPlaces.Battle));
        string[] fighting = performance ? [ActionText.User] : [ActionText.User, ActionText.Target];
        lines.Add(("done", text.Done, craft || menu, false, craft ? crafted : [.. people, ActionText.Amount]));
        lines.Add(("notNeeded", text.NotNeeded, menu, false, people));
        lines.Add(("failed", text.Failed, craft || menu, false, craft ? crafted : people));
        lines.Add(("missing", text.Missing, potions, false, crafted));
        lines.Add(("flask.done", text.Flask?.Done, potions, true, crafted));
        lines.Add(("flask.failed", text.Flask?.Failed, potions, true, crafted));
        lines.Add(("flask.missing", text.Flask?.Missing, potions, true, crafted));
        lines.Add(("none", text.None, craft, true, [ActionText.User]));
        lines.Add(("battleDone", text.BattleDone, battle, false, fighting));
        lines.Add(("battleFailed", text.BattleFailed, battle, false, fighting));
        lines.Add(("tooWeak", text.TooWeak, performance, false, [ActionText.User]));
        lines.Add(("alreadyPerforming", text.AlreadyPerforming, performance, false, [ActionText.User, ActionText.Performer]));
        lines.Add(("continues", text.Continues, performance, false, [ActionText.User]));
        foreach (var (name, line, says, optional, may) in lines)
        {
            if (line is null)
            {
                if (says && !optional)
                    yield return ($"{at}.{name}", $"It needs its {name} line: it says one, for what it is and where it's offered.");
                continue;
            }
            if (!says)
            {
                yield return ($"{at}.{name}", $"It never says a {name} line, for what it is and where it's offered.");
                continue;
            }
            foreach (var placeholder in ActionText.Placeholders(line).Distinct().Where(p => !may.Contains(p)))
                yield return ($"{at}.{name}", $"Nothing fills {placeholder} there: its line may hold {string.Join(", ", may)}.");
        }
    }
}
