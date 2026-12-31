using System.Text.RegularExpressions;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What a mod's setting asks of its record (docs/systems/menus.md#a-players-switches), and what the game asks of the menus it has alongside its own.</summary>
internal static partial class SettingRules
{
    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex KeyName();

    /// <summary>The keys that the game has its own uses for while it's being made, which a control can't have. They're the core's <c>Binding.Reserved</c>, which a test holds these to.</summary>
    internal static readonly IReadOnlyList<string> Kept = ["key.f3", "key.f5", "key.f6", "key.f7", "key.f8", "key.f9", "key.f10", "key.f11"];

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        SettingRecord setting => OfSetting(setting),
        GameRecord game => OfAlongside(game, set),
        _ => [],
    };

    private static IEnumerable<(string, string)> OfSetting(SettingRecord setting)
    {
        if (string.IsNullOrWhiteSpace(setting.Name))
            yield return ("name", "The player knows a setting by its name, so it needs one.");
        if (setting.Values is { } values)
        {
            if (values.Count is < 2 or > SettingRecord.MostValues)
                yield return ("values", $"A setting can be from 2 to {SettingRecord.MostValues} things, and this has {values.Count}. With no values at all it's on or off.");
            for (var i = 0; i < values.Count; i++)
            {
                if (values[i] is not { } its)
                    continue;
                if (its.Key is null || !KeyName().IsMatch(its.Key))
                    yield return ($"values[{i}].key", $"\"{its.Key}\" can't be what one of these is called: it's small letters, digits and _.");
                else if (values.Take(i).Any(v => v?.Key == its.Key))
                    yield return ($"values[{i}].key", $"There are two called {its.Key}.");
                if (string.IsNullOrWhiteSpace(its.Name))
                    yield return ($"values[{i}].name", "The player reads this, so it needs a name.");
            }
        }
        if (setting.Start is { } start && !setting.Choices().Any(c => c?.Key == start))
            yield return ("start", $"It can't be \"{start}\".{Forms.TypedPath.Likely(start, [.. setting.Choices().Select(c => c?.Key).OfType<string>()])}");
        if (setting.Control is not { } control)
            yield break;
        if (control.Key is { } key && WrongKey(key, isPad: false) is { } wrong)
            yield return ("control.key", wrong);
        if (control.Button is { } button && WrongKey(button, isPad: true) is { } other)
            yield return ("control.button", other);
    }

    private static string? WrongKey(string name, bool isPad)
    {
        if (MenuButtonNames.Problem(name) is { } problem)
            return problem;
        if (name.StartsWith("pad.", StringComparison.Ordinal) != isPad)
            return isPad ? $"{name} isn't a controller's: that goes in key." : $"{name} is a controller's: that goes in button.";
        if (name is "mouse.move" or "pad.left_stick" or "pad.right_stick" or "pad.dpad" or "key.wasd" or "key.arrows")
            return $"{name} is no one button: name one that can be pressed.";
        return Kept.Contains(name) ? $"{name} is kept for the program's own use." : null;
    }

    private static IEnumerable<(string, string)> OfAlongside(GameRecord game, PluginSet set)
    {
        foreach (var (id, _) in game.Alongside ?? new Dictionary<RecordId, MenuAlongside>())
        {
            if (set.TryGet<MenuRecord>(id) is not { } menu)
                continue;
            if (!MenuModels.Huds.Contains(menu.Kind))
                yield return ($"alongside.{id}", $"{id} is {(Enum.IsDefined(menu.Kind) ? MenuModels.Of(menu.Kind).What : "a menu of no kind there is")}, and only a HUD can be alongside the game's: a menu whose kind is {string.Join(" or ", MenuModels.Huds)}.");
            else if (game.Menus?.GetValueOrDefault(menu.Kind) == id)
                yield return ($"alongside.{id}", $"{id} is the one that the game uses already.");
        }
    }
}
