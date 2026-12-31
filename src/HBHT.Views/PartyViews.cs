using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Views;

/// <summary>
/// The Party tab's menus (docs/systems/menus.md#the-party-tabs-menus), on one <see cref="MenuTab"/>: the window that's up, a skill's popup over it, the details over that and the help. The pause menu shows them, and so do the
/// editor's previews of loot, shops, training and the tab.
/// </summary>
public sealed class PartyViews
{
    private readonly PartySurround _around = new();
    private readonly Dictionary<MenuKind, MenuView> _windows;
    private readonly MenuView _crafting, _details, _hint;

    /// <param name="prompts">Which buttons their texts show.</param>
    public PartyViews(PluginSet plugins, ButtonPrompts? prompts = null)
    {
        _windows = new[] { MenuKind.Party, MenuKind.Barter, MenuKind.Training, MenuKind.Spoils }.ToDictionary(k => k, k => new MenuView(plugins, new NoModel(k), prompts: prompts));
        _crafting = new MenuView(plugins, CraftingModel.None, prompts: prompts);
        _details = new MenuView(plugins, DetailsModel.None, prompts: prompts);
        _hint = new MenuView(plugins, HintModel.None, prompts: prompts);
        Tab = new MenuTab(null, [.. _windows.Select(w => (w.Value, (Func<string, Pointed?>)(list => RowsOf(w.Key, list)))), (_crafting, _ => Pointed.Row), (_details, _ => null), (_hint, _ => null)])
        {
            Name = "Party tab", Veiled = veil => _around.Veil = veil,
        };
        // The largest of their pictures, whose first draw would halt the game as a tab is first gone from.
        var images = UiPainter.For(plugins).Images;
        foreach (var image in new[] { MenuImages.PartyTab, MenuImages.PartyTabPlain, MenuImages.Parchment, MenuImages.ParchmentShadow })
            images.Get(image);
    }

    /// <summary>What they're on.</summary>
    public MenuTab Tab { get; }

    /// <summary>The window that's up, or null for none.</summary>
    public IPartyWindow? Window { get; private set; }

    /// <summary>Shows a window as it is now, with what's over it, or none.</summary>
    /// <param name="opacity">How solid what's in it is, from 0 to 1.</param>
    public void Show(IPartyWindow? window, float opacity = 1)
    {
        (_around.Opacity, _around.HasMouse) = (opacity, UiPointer.InUse);
        if (!ReferenceEquals(Window, window))
        {
            Window = window;
            var model = window is null ? null : PartyWindowModel.Of(window, _around);
            foreach (var (kind, view) in _windows)
            {
                if (kind == model?.Kind)
                    view.Model = model;
                else if (view.Model is not NoModel)
                    view.Model = new NoModel(kind);
            }
            _crafting.Model = window is null ? CraftingModel.None : new CraftingModel(window.Menu);
            _details.Model = window is null ? DetailsModel.None : new DetailsModel(window.DetailsPane);
            _hint.Model = window is null ? HintModel.None : new HintModel(window.Overlay);
        }
        Tab.Catch();
    }

    // The pile's and the party's rows are told apart on a tape, as either may be pointed at. The rest are the rows of the one list that's worked in.
    private static Pointed? RowsOf(MenuKind window, string list) => (window, list) switch
    {
        (_, MenuModels.Pile) => Pointed.Pile,
        (MenuKind.Barter, MenuModels.Items) => Pointed.Carried,
        (MenuKind.Training, MenuModels.TaughtSkills or MenuModels.TaughtSpells) => Pointed.Row,
        (MenuKind.Party or MenuKind.Spoils, MenuModels.Items or MenuModels.Stats or MenuModels.Skills or MenuModels.Spells) => Pointed.Row,
        _ => null,
    };
}
