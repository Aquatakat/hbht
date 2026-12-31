using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Picks what a new menu begins with: something plain of its kind, or a copy of a menu there is, with what that is under it.</summary>
internal sealed partial class MenuBeginningPick : VBoxContainer
{
    private readonly OptionButton _pick = new() { FitToLongestItem = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.6f), CustomMinimumSize = new Vector2(380, 0) };
    private readonly IReadOnlyList<RecordId> _menus;

    /// <param name="copied">The menu to start on a copy of, or null.</param>
    public MenuBeginningPick(PluginCatalog catalog, RecordId? copied)
    {
        _menus = [.. catalog.Plugins.IdsOf(RecordTypes.Menu)];
        _pick.AddSeparator("Something plain");
        for (var i = 0; i < MenuBeginnings.All.Count; i++)
            _pick.AddItem(MenuBeginnings.All[i].Label, i);
        _pick.AddSeparator("A copy, to change");
        for (var i = 0; i < _menus.Count; i++)
            _pick.AddItem($"A copy of {RecordNames.Of(catalog, _menus[i])}", MenuBeginnings.All.Count + i);
        _pick.ItemSelected += _ => Say();
        _pick.Select(_pick.GetItemIndex(copied is { } menu && _menus.ToList().IndexOf(menu) is var at and >= 0 ? MenuBeginnings.All.Count + at : 0));
        AddChild(_pick);
        AddChild(_about);
        Say();
    }

    /// <summary>What it begins with, or null for a copy.</summary>
    public MenuBeginning? Beginning => _pick.GetSelectedId() < MenuBeginnings.All.Count ? MenuBeginnings.All[_pick.GetSelectedId()] : null;

    /// <summary>What it's a copy of, or null.</summary>
    public RecordId? Copied => _pick.GetSelectedId() is var i && i >= MenuBeginnings.All.Count ? _menus[i - MenuBeginnings.All.Count] : null;

    private void Say() => _about.Text = Beginning?.Description ?? "All that one has, in a menu of your mod's own. That one stays as it is.";
}
