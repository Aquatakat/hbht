using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Views;

namespace HBHT.Game;

/// <summary>
/// The popup that's up over the world, and under it the last one for as long as its menu takes to go: two runs of one menu (docs/systems/menus.md#the-popup). The core has it closed, and trek on its
/// way, from the press.
/// </summary>
internal sealed class PopupMenus(PluginSet plugins, ButtonPrompts prompts)
{
    public MenuView Leaving { get; } = new(plugins, PopupModel.None, prompts: prompts);

    public MenuView Up { get; } = new(plugins, PopupModel.None, prompts: prompts);

    public bool Visible
    {
        set => Leaving.Visible = Up.Visible = value;
    }

    /// <summary>Shows the popup that using map objects has up, if it's another.</summary>
    public void Show(MapObjectUse use)
    {
        var was = ((PopupModel)Up.Model).Popup;
        if (was == use.Popup)
            return;
        // One that another took the place of with no press is simply gone.
        if (was is { IsClosed: true })
            Leaving.TakeOver(Up);
        Up.Model = use.Popup is { } popup ? new PopupModel(use, popup) : PopupModel.None;
    }
}
