using HBHT.Core.Menus;
using HBHT.Plugins;

namespace HBHT.Core.Ui;

/// <content>The mods' own settings (docs/systems/menus.md#a-players-switches), on a page that's there only where a mod has any.</content>
public sealed partial class OptionsMenu
{
    /// <summary>The first page's way to it.</summary>
    public const string ModsRow = "Mods";

    private readonly ModSettings? _mods;

    private List<OptionRow> ModRows() =>
    [
        .. (_mods?.Groups ?? []).SelectMany(g => g.Settings.Select((s, i) => new OptionRow(OptionSetting.ModSetting, s.Name, OptionKind.Choice, () => ModSettings.At(s, Settings), v => ModSettings.Set(s, Settings, v),
            [.. s.Choices().Select(c => c.Name)], Heading: i == 0 ? g.Name : null))),
    ];
}
