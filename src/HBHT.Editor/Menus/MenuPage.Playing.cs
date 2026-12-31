using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <content>Trying the menu in its Preview (docs/systems/editor.md#a-menus-page): its presses worked, its own Lua run, and what it shows made something else.</content>
public partial class MenuPage
{
    private readonly CheckButton _play = new() { Text = "Use it", TooltipText = "Clicks press what's on the menu, as in the game, and what the game would be asked for is said. Otherwise a click picks an element.", FocusMode = FocusModeEnum.None };
    private readonly CheckButton _changes = new() { Text = "Values", TooltipText = "Have the menu show something else than what's made up for it: its values, the flags it goes by, and the player's switches. It's only for a look, and changes nothing of the mod.", FocusMode = FocusModeEnum.None };
    private readonly Button _lua = new() { FocusMode = FocusModeEnum.None };
    private readonly Button _along = new() { Text = "Show it alongside", TooltipText = "The game shows this HUD with its own, and with other mods'. This names it in the game record's alongside, aidyn:game/0.", FocusMode = FocusModeEnum.None };
    private readonly Button _open = new() { Text = "Open it in the game", TooltipText = "Starts the game with the mod as it is now, saved or not, from where the editor's game stands, with this menu up.", FocusMode = FocusModeEnum.None };
    private readonly MenuValues _values = new() { Visible = false };
    // What was last asked for or gone wrong, which stays until something else is done.
    private string? _heard;

    internal MenuValues Values => _values;

    private void ListenToPlaying()
    {
        foreach (var control in new Control[] { _open, _along, _play, _changes, _lua })
            _bar.AddChild(control);
        _play.Toggled += on =>
        {
            Pick(null);
            (Preview.IsPlayed, _heard) = (on, null);
            Say();
        };
        _open.Pressed += () => Tab.PlayMenu(_record!.Value);
        _along.Pressed += () => Do(() => new RecordForm(State.Session, Game).AddEntry(FieldPath.Root.Field("alongside"), _record!.Value.ToString()));
        _changes.Toggled += on => _values.Visible = on && _menu is not null;
        _values.Changed += () =>
        {
            if (IsInsideTree())
                _ = RefillAsync();
        };
        Preview.Asked += (command, number) => Hear(MenuMadeUp.WordsOf(_menu!, command, number));
        _lua.Pressed += () =>
        {
            if (_menu?.Lua is { } lua && LuaFiles.IdOf(lua.File) is { } file && State.Catalog.Find(file) is not null)
                Tab.Open(file);
            else
                Do(() => Tab.Open(MenuLuaUses.Begin(State.Session, _record!.Value)));
        };
    }

    private bool _isRefilling;

    /// <summary>Has the list of elements say again which are there, once the menu and its Lua have gone by what was changed.</summary>
    private async Task RefillAsync()
    {
        if (_isRefilling)
            return;
        _isRefilling = true;
        await ToSignal(GetTree().CreateTimer(0.1), Godot.Timer.SignalName.Timeout);
        _isRefilling = false;
        Fill();
    }

    private void Hear(string text)
    {
        _heard = text;
        Say();
    }

    /// <summary>Has the menu shown with what's been said of its values, before it's drawn.</summary>
    private void ShowPlaying()
    {
        var canTry = IsMenu && _menu is not null;
        (_play.Visible, _changes.Visible, _values.Visible) = (canTry, canTry, canTry && _changes.ButtonPressed);
        var game = State.Plugins.TrySingleton<GameRecord>();
        _along.Visible = canTry && State.Session.Mod is not null && MenuModels.Huds.Contains(_menu!.Kind) && game?.Menus?.GetValueOrDefault(_menu.Kind) != _record && game?.Alongside?.ContainsKey(_record!.Value) != true;
        _open.Visible = canTry && _menu!.Kind == MenuKind.Custom;
        // Nothing of the game's is of these kinds, for one to be used in its place.
        _use.Visible &= _menu is { Kind: not (MenuKind.Custom or MenuKind.Part) };
        _use.Visible &= game?.Alongside?.ContainsKey(_record!.Value) != true;
        var hasFile = _menu?.Lua is { } lua && LuaFiles.IdOf(lua.File) is { } file && State.Catalog.Find(file) is not null;
        _lua.Visible = canTry && _menu!.Kind != MenuKind.Part && (hasFile || _menu.Lua is null && _fields.CanChange);
        (_lua.Text, _lua.TooltipText) = hasFile ? ("Its Lua", "Open the menu's own Lua, which its Preview runs") : ("+ Lua", "Give the menu Lua of its own, which draws with it: what's folded open, what's moving, a text put together");
        Preview.Tie(text => Callable.From(() => Hear(text)).CallDeferred(), () => _values.Settings, State.Plugins);
        if (canTry && _sample is not null)
            _values.Show(State.Plugins, _menu!, _sample);
    }

    /// <summary>Has it show something else than its situation does (<c>--set</c>), as <c>name=value</c> with commas between. Whether all of it could be.</summary>
    public bool Set(string values)
    {
        var could = true;
        foreach (var part in values.Split(','))
        {
            var (name, words) = (part.Split('=')[0].Trim(), part[(part.IndexOf('=') + 1)..].Trim());
            could &= _menu is not null && MenuMadeUp.Of(State.Plugins, _menu).FirstOrDefault(v => v.Name == name) is { } value && MenuMadeUp.TryRead(State.Plugins, value, words, out var to) && _values.Say(name, to);
        }
        _values.Fill();
        return could;
    }

    /// <summary>Has clicks press what's on the menu.</summary>
    internal void Play() => _play.ButtonPressed = true;

    /// <summary>Works the menu by a click on an element of it. Whether there's one there that can be pressed.</summary>
    public bool Press(string element, int row = 0)
    {
        if (Preview.Places.FirstOrDefault(p => p.Element == element && (p.Row == row || p.Row < 0)) is not { } place)
            return false;
        Preview.Press(new Vector2((place.Box.Left + place.Box.Right) / 2f, (place.Box.Top + place.Box.Bottom) / 2f));
        return true;
    }
}
