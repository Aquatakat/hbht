using System.Runtime.CompilerServices;
using HBHT.Core.Controls;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// The settings that the plugins have for the player (<see cref="SettingRecord"/>, docs/systems/menus.md#a-players-switches), in the order the options list them. What each is set to is the player's
/// (<see cref="Settings.ModSettings"/>). Only what's drawn goes by one: nothing in the core's rules reads any, so none is on a tape.
/// </summary>
public sealed class ModSettings
{
    /// <summary>The settings of a mod's.</summary>
    /// <param name="Name">What the mod is called.</param>
    public sealed record Group(string Name, IReadOnlyList<SettingRecord> Settings);

    private static readonly ConditionalWeakTable<PluginSet, ModSettings> Known = [];

    private static IReadOnlyList<Group> In(PluginSet plugins)
    {
        var all = plugins.All<SettingRecord>().Where(s => !string.IsNullOrWhiteSpace(s.Name)).ToLookup(s => s.Id.Namespace);
        return [.. plugins.Plugins.Where(p => all.Contains(p.Manifest.Id)).Select(p => new Group(string.IsNullOrWhiteSpace(p.Manifest.Name) ? p.Manifest.Id : p.Manifest.Name,
            [.. all[p.Manifest.Id].OrderBy(s => s.Order ?? int.MaxValue).ThenBy(s => s.Id.Key, StringComparer.Ordinal)]))];
    }

    private ModSettings(IReadOnlyList<Group> groups)
    {
        Groups = groups;
        Controls = [.. Groups.SelectMany(g => g.Settings.Where(s => s.Control is not null).Select(s => new GameControl(MenuModels.NameOf(s.Id), s.Name, Situation.Trek, Situation.Trek, ControlKind.Button, null, null, false,
            Of(s.Control!.Key), Of(s.Control.Button)) { Under = g.Name }))];

        static string[] Of(string? button) => button is not null && Binding.Of(button) is { } binding && !Binding.Reserved.Contains(binding) ? [binding] : [];
    }

    /// <summary>What the plugins have.</summary>
    public static ModSettings For(PluginSet plugins) => Known.GetValue(plugins, p => new(In(p)));

    /// <summary>Made-up ones, for the options to be shown with.</summary>
    internal static ModSettings Of(IReadOnlyList<Group> groups) => new(groups);

    /// <summary>By the mod whose they are, in the order the mods are loaded. A plugin with none isn't there.</summary>
    public IReadOnlyList<Group> Groups { get; }

    /// <summary>The controls that step one, for the Controls page after the game's.</summary>
    public IReadOnlyList<GameControl> Controls { get; }

    /// <summary>The setting that a control steps, or null for a control of the game's.</summary>
    public SettingRecord? ByControl(string control) => Groups.SelectMany(g => g.Settings).FirstOrDefault(s => s.Control is not null && MenuModels.NameOf(s.Id) == control);

    /// <summary>Which of its choices a setting is at.</summary>
    public static int At(SettingRecord setting, Settings settings)
    {
        var choices = setting.Choices();
        var at = settings.ModSettings.TryGetValue(setting.Id.ToString(), out var key) ? IndexOf(key) : -1;
        return at >= 0 ? at : Math.Max(0, IndexOf(setting.Start));

        int IndexOf(string? of)
        {
            for (var i = 0; i < choices.Count; i++)
            {
                if (choices[i].Key == of)
                    return i;
            }
            return -1;
        }
    }

    /// <summary>Sets one to one of its choices, which whoever does it says with <see cref="Settings.Notify"/>.</summary>
    public static void Set(SettingRecord setting, Settings settings, int to)
    {
        var choices = setting.Choices();
        settings.ModSettings[setting.Id.ToString()] = choices[(to % choices.Count + choices.Count) % choices.Count].Key;
    }
}

/// <summary>What the player's switches are to a menu, which <see cref="MenuTies"/> has.</summary>
public sealed class PlayerSwitches(PluginSet plugins, Func<Settings> settings)
{
    /// <summary>Goes up whenever one may have come to be another.</summary>
    public int Version => settings().Revision;

    /// <summary>What a setting is to a menu: whether it's on, or the key of what it's set to. Null for one there isn't.</summary>
    public object? Value(RecordId id)
    {
        if (plugins.TryGet<SettingRecord>(id) is not { } setting)
            return null;
        var key = setting.Choices()[ModSettings.At(setting, settings())].Key;
        return setting.IsSwitch() ? key == SettingRecord.On : key;
    }

    /// <summary>What the options call that.</summary>
    public string? Name(RecordId id) => plugins.TryGet<SettingRecord>(id) is { } setting ? setting.Choices()[ModSettings.At(setting, settings())].Name : null;
}
