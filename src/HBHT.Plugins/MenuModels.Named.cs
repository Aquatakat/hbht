using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What menus know by a record's ID, and no model declares: a player's setting, and a flag (docs/systems/menus.md#a-players-switches).</content>
public static partial class MenuModels
{
    /// <summary>What a name starts with that's a setting's, <c>setting.my_mod:hints</c>, and a flag's, <c>flag.my_mod:took_job</c>.</summary>
    public const string SettingPrefix = "setting.", FlagPrefix = "flag.";

    /// <summary>Whether a name is one of these.</summary>
    public static bool IsNamed(string name) => name.StartsWith(SettingPrefix, StringComparison.Ordinal) || name.StartsWith(FlagPrefix, StringComparison.Ordinal);

    /// <summary>The record that such a name is for, or null for what isn't one.</summary>
    public static RecordId? NamedBy(string name)
    {
        var type = name.StartsWith(SettingPrefix, StringComparison.Ordinal) ? RecordTypes.Setting : name.StartsWith(FlagPrefix, StringComparison.Ordinal) ? RecordTypes.Flag : null;
        if (type is null)
            return null;
        var id = name[(name.IndexOf('.') + 1)..];
        return id.IndexOf(':') is > 0 and var colon && RecordId.TryParse($"{id[..colon]}:{type}/{id[(colon + 1)..]}", out var its) ? its : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![a-z0-9_.])(?:setting|flag)\.[a-z0-9_]+:[a-z0-9_]+")]
    private static partial System.Text.RegularExpressions.Regex Named();

    /// <summary>Every setting and flag that a text names so, a bind, words with values in them or a Lua file among them.</summary>
    public static IEnumerable<RecordId> NamedIn(string text) => text.Contains(FlagPrefix, StringComparison.Ordinal) || text.Contains(SettingPrefix, StringComparison.Ordinal) ? Named().Matches(text).Select(m => NamedBy(m.Value)).OfType<RecordId>() : [];

    /// <summary>What a menu calls a setting or a flag.</summary>
    public static string NameOf(RecordId id) => $"{(id.Type == RecordTypes.Setting ? SettingPrefix : FlagPrefix)}{id.Namespace}:{id.Key}";

    /// <summary>Whether a kind of menu knows the game's flags: those that are there while it's played, which are the ones that mods add to, and mods' own.</summary>
    public static bool KnowsFlags(MenuKind kind) => kind == MenuKind.Custom || Huds.Contains(kind);

    /// <summary>The kinds that are there while the game's played, and that others can be shown alongside (<see cref="GameRecord.Alongside"/>).</summary>
    public static IReadOnlyList<MenuKind> Huds { get; } = [MenuKind.TrekHud, MenuKind.Battle];

    /// <summary>A setting or a flag as a value of a menu's, or null where there isn't one, or the kind of menu doesn't know it.</summary>
    public static MenuValueInfo? NamedValue(PluginSet set, MenuKind kind, string name)
    {
        if (NamedBy(name) is not { } id)
            return null;
        if (id.Type == RecordTypes.Flag)
            return KnowsFlags(kind) && set.TryGet<FlagRecord>(id) is not null ? new(name, MenuValueKind.Flag, "") : null;
        return set.TryGet<SettingRecord>(id) is not { } setting ? null : setting.IsSwitch() ? new(name, MenuValueKind.Flag, "") { IsSetting = true }
            : new(name, MenuValueKind.Choice, "", Names: [.. setting.Choices().Select(c => c.Key)]) { IsSetting = true };
    }
}
