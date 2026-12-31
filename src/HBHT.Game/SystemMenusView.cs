using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Game;

/// <summary>
/// The System tab's menus (docs/systems/menus.md#the-system-tab), one over another as one of the game's screens: its list with what's under it all, the Theatre, the options, the save and load screens and the name
/// entry. The pause menu, the title and the short pause each have one.
/// </summary>
/// <remarks>
/// <b>No mod can lock the player out.</b> The cursor goes through all of the list's rows and the options', whichever of them a menu shows, so where it's on one that a mod's menu leaves out, the game's own menu takes that
/// one's place until it's on one that the mod's has. It's the views' alone, and no tape has it.
/// </remarks>
internal sealed class SystemMenusView
{
    /// <summary>One of the menus whose rows all have to be reached.</summary>
    private sealed class Whole(PluginSet plugins, MenuView view, string list, ButtonPrompts prompts)
    {
        private MenuView? _own;
        private bool _hasNone;

        /// <summary>Puts the menu that has the cursor's row in sight.</summary>
        public void Show(MenuTab tab)
        {
            // The list has no rows under its own pages, and goes as what it was, as one that's on its way out does.
            var isUp = view.Model.Shown && view.Model is not SystemModel { System.Page: not SystemPage.List };
            var isThere = !isUp || view.Has(list, view.Model.Cursor(list));
            if (!isThere && _own is null && !_hasNone)
            {
                if (view.Menu.Menu is { } its && plugins.MenuInBase(RecordId.Named(RecordTypes.Menu, its.Kind.ToString().ToLowerInvariant())) is { } own)
                    tab.Add(_own = new MenuView(plugins, view.Model, own, view.Menu.Picked, prompts: prompts), view);
                else
                    _hasNone = true;
            }
            if (_own is null)
                return;
            if (isUp)
                (view.Visible, _own.Visible) = (isThere, !isThere);
            _own.Model = view.Model;
        }
    }

    private readonly MenuView _list, _theatre, _options, _saves, _naming;
    private readonly Whole[] _wholes;

    public SystemMenusView(PluginSet plugins, ButtonPrompts prompts)
    {
        _list = new MenuView(plugins, SystemModel.None, prompts: prompts);
        _theatre = new MenuView(plugins, TheatreModel.None, prompts: prompts);
        _options = new MenuView(plugins, OptionsModel.None, prompts: prompts);
        _saves = new MenuView(plugins, SavesModel.None, prompts: prompts);
        _naming = new MenuView(plugins, NamingModel.None, prompts: prompts);
        Tab = new MenuTab(null, (_list, _ => Pointed.Row), (_theatre, _ => Pointed.Row), (_options, _ => Pointed.Row), (_saves, list => list == MenuModels.Saves ? Pointed.Save : Pointed.Row),
            (_naming, list => list == MenuModels.NameKeys ? Pointed.Key : Pointed.Row)) { Wheel = Turn };
        _wholes = [new(plugins, _list, MenuModels.Items, prompts), new(plugins, _options, MenuModels.Options, prompts)];
    }

    /// <summary>The screen, for a menu to hold.</summary>
    public MenuTab Tab { get; }

    /// <summary>Shows the menu as the core has it, or none.</summary>
    /// <param name="position">How far the pause menu's tabs have gone from it, or null where there are none.</param>
    public void Show(SystemMenu? menu, Func<float>? position = null)
    {
        if (menu is null)
        {
            (_list.Model, _theatre.Model, _options.Model, _saves.Model, _naming.Model) = (SystemModel.None, TheatreModel.None, OptionsModel.None, SavesModel.None, NamingModel.None);
        }
        else
        {
            if (((SystemModel)_list.Model).System != menu)
            {
                Show(null);
                _list.Model = new SystemModel(menu, position);
            }
            if (menu.Theatre is { } theatre && ((TheatreModel)_theatre.Model).Theatre != theatre)
                _theatre.Model = new TheatreModel(theatre);
            if (menu.Options is { } options && ((OptionsModel)_options.Model).Options != options)
                _options.Model = new OptionsModel(options, menu.Where);
            if (menu.Saves is { } saves && ((SavesModel)_saves.Model).Saves != saves)
                _saves.Model = new SavesModel(saves, menu.Where);
            if (menu.Rename is { } naming && ((NamingModel)_naming.Model).Entry != naming)
                _naming.Model = new NamingModel(naming, menu.Where);
        }
        foreach (var whole in _wholes)
            whole.Show(Tab);
        Tab.Catch();
    }

    /// <summary>The wheel, wherever it isn't over a list that scrolls: it turns the saves, and an options page.</summary>
    private bool Turn(MenuView view, int notches)
    {
        if (view.Model is SavesModel { Saves: { } saves })
        {
            UiPointer.Point(Pointed.Save, saves.Slot + notches);
            return true;
        }
        return view.Model is OptionsModel && view.Turn(MenuModels.Options, notches, out _);
    }
}
