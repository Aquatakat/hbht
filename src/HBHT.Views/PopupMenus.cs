using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;

namespace HBHT.Views;

/// <summary>
/// The popup that's up, and under it the last one for as long as its menu takes to go: two runs of one menu (docs/systems/menus.md#the-popup). The core has it closed, and what's under it on its
/// way, from the press.
/// </summary>
/// <param name="prompts">Which buttons their texts show, or null for the keyboard's by default.</param>
public sealed class PopupMenus(PluginSet plugins, ButtonPrompts? prompts = null)
{
    public MenuView Leaving { get; } = new(plugins, PopupModel.None, prompts: prompts);

    public MenuView Up { get; } = new(plugins, PopupModel.None, prompts: prompts);

    /// <summary>The popup that's up, or null.</summary>
    public IPopup? Popup => ((PopupModel)Up.Model).Popup;

    public bool Visible
    {
        set => Leaving.Visible = Up.Visible = value;
    }

    /// <summary>Shows the popup that's up now, if it's another.</summary>
    public void Show(IPopup? popup)
    {
        var was = Popup;
        if (was == popup)
            return;
        // One that another took the place of with no press is simply gone.
        if (was is { IsClosed: true })
            Leaving.TakeOver(Up);
        Up.Model = popup is null ? PopupModel.None : new PopupModel(popup);
    }

    /// <summary>The answer the wheel steps a question's cursor to, whose answers don't scroll, or null for a message.</summary>
    public int? Stepped(int notches) => Popup is { IsClosed: false, Answers.Count: > 0 and var count } its ? ((its.Cursor + notches) % count + count) % count : null;
}
