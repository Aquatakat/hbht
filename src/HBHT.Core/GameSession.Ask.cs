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
            // Letting go of the button that holds it up is what chooses there.
            MenuModels.Accept when menu == MenuKind.BattleMenu => Press(Battle!.Menu!.Items ? MenuAction.AppraiseRelease : MenuAction.DetailsRelease),
            MenuModels.Accept => Press(MenuAction.Accept),
            MenuModels.Back => Press(MenuAction.Back),
            MenuModels.TabPrevious => Press(MenuAction.TabPrevious),
            MenuModels.TabNext => Press(MenuAction.TabNext),
            MenuModels.SavePrevious => Press(MenuAction.Left),
            MenuModels.SaveNext => Press(MenuAction.Right),
            MenuModels.ShowSave => Pointing(Pointed.Save, number),
            MenuModels.Choose => Pointing(Pointed.Row, number),
            // What it's set to is only a choice's to step, and A has it go on.
            MenuModels.StepValue => Press(number < MenuCommandInfo.Whole / 2 && SystemUp?.Options?.Rows.Current?.Kind == OptionKind.Choice ? MenuAction.Left : MenuAction.Accept),
            MenuModels.SetVolume => Pointing(Pointed.Volume, (int)MathF.Round(number * HBHT.Core.Settings.MaxVolume / (float)MenuCommandInfo.Whole)),
            MenuModels.ShowsMember => ShowNthMember(number) ? PressOutcome.Taken : PressOutcome.Ignored,
            // Where the cursor is put isn't a press, so it makes no sound.
            MenuModels.ReadEntry => Menu.World.Journal!.Point(number) ? PressOutcome.Taken : PressOutcome.Ignored,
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
        MenuKind.System => Has(SystemPage.List),
        MenuKind.Options => Has(SystemPage.Options),
        MenuKind.Saves => Has(SystemPage.Saves),
        MenuKind.Naming => Has(SystemPage.Rename),
        MenuKind.Title => Mode == GameMode.Title && Title!.Menu is null,
        MenuKind.BattleMenu => Mode == GameMode.Combat && Battle?.Menu is { Empty: null },
        MenuKind.World => OnWorld && Menu.World.Journal is null,
        MenuKind.Journal => OnWorld && Menu.World.Journal is { Closing: false },
        MenuKind.Backdrop => Mode == GameMode.Backdrop && Backdrop is { Closing: false },
        _ => false,
    };

    /// <summary>Whether a page of the System tab is what's up, wherever that is, with nothing over it.</summary>
    private bool Has(SystemPage page) => SystemUp is { Popup: null } its && its.Page == page && (Mode != GameMode.Menu || Menu.Tab == PauseTab.System);

    private PressOutcome Pointing(Pointed on, int at) => Point(on, at) ? PressOutcome.Taken : PressOutcome.Ignored;

    private bool OnWorld => Mode == GameMode.Menu && Menu is { Tab: PauseTab.World, World.Message: null };
}
