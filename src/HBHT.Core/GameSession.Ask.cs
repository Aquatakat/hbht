using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core;

public sealed partial class GameSession
{
    /// <summary>
    /// What an element of a menu asks for as it's pressed (<see cref="MenuElement.Press"/>, docs/systems/menus.md#what-a-menu-asks-for): one of the commands its kind's model
    /// declares. It's done only while that kind of menu is up and would take the player's buttons, whoever asks, so a mod's menu can't have the game do what a controller couldn't then.
    /// </summary>
    /// <param name="number">The row, or a share in thousandths (<see cref="MenuCommandInfo.Whole"/>), or 0 for a command that takes nothing.</param>
    /// <returns>What it came to, <see cref="PressOutcome.Ignored"/> for what's refused.</returns>
    public PressOutcome Ask(MenuKind menu, string command, int number = 0)
    {
        if (!Takes(menu) || MenuModels.Of(menu).Command(command) is not { } its)
            return PressOutcome.Ignored;
        var isOne = its.Takes switch { MenuCommandTakes.Row => number >= 0, MenuCommandTakes.Share => number is >= 0 and <= MenuCommandInfo.Whole, _ => number == 0 };
        if (!isOne)
            return PressOutcome.Ignored;
        return command switch
        {
            MenuModels.Accept => Press(MenuAction.Accept),
            MenuModels.Back => Press(MenuAction.Back),
            MenuModels.ShowsMember => ShowNthMember(number) ? PressOutcome.Taken : PressOutcome.Ignored,
            _ when PartyWindowModel.ActionOf(command) is { } action => Press(action),
            _ => PressOutcome.Ignored,
        };
    }

    /// <summary>Whether a kind of menu is what the player's buttons go to.</summary>
    private bool Takes(MenuKind menu) => menu switch
    {
        MenuKind.Conversation => Mode is GameMode.Conversation or GameMode.CutScene,
        MenuKind.Popup => Mode == GameMode.Popup || (Mode == GameMode.Menu ? Menu.Popup : SystemUp?.Popup) is not null,
        MenuKind.Party or MenuKind.Barter or MenuKind.Training or MenuKind.Spoils or MenuKind.Details or MenuKind.Crafting or MenuKind.Hint =>
            Mode == GameMode.Menu && Menu is { Tab: PauseTab.Party, Popup: null, Window: var window } && PartyWindowModel.OnTop(window) == menu,
        MenuKind.Theatre => Mode == GameMode.Menu && Menu is { Tab: PauseTab.System, System: { Page: SystemPage.Theatre, Popup: null } },
        _ => false,
    };
}
