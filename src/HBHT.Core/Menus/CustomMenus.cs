using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// The menus of mods' own that are up, one over another, and those that wait to be (docs/systems/menus.md#a-menu-of-a-mods-own). The ops <c>menu.open</c>, <c>menu.close</c> and
/// <c>menu.set</c> change them from wherever they run, and <see cref="GameSession"/> brings one up when trek has nothing else to show. Never saved.
/// </summary>
public sealed class CustomMenus(PluginSet plugins)
{
    /// <summary>What a menu calls the button that a press is of, or null for one that it can give no use.</summary>
    public static MenuOwnButton? ButtonOf(MenuAction action) => action switch
    {
        MenuAction.Accept => MenuOwnButton.Accept,
        MenuAction.Details => MenuOwnButton.Details,
        MenuAction.Appraise => MenuOwnButton.Appraise,
        MenuAction.Left => MenuOwnButton.Left,
        MenuAction.Right => MenuOwnButton.Right,
        MenuAction.TabPrevious => MenuOwnButton.TabPrevious,
        MenuAction.TabNext => MenuOwnButton.TabNext,
        _ => null,
    };

    /// <summary>The most menus that are up at once, that wait, and that one thing the player does brings up.</summary>
    public const int MostOver = 4, MostWaiting = 8, MostAtOnce = 16;

    private readonly List<CustomMenu> _up = [], _waiting = [], _leaving = [];
    private int _opened;

    /// <summary>Those that are up, the lowest first.</summary>
    public IReadOnlyList<CustomMenu> Up => _up;

    /// <summary>Those that have closed, for as long as they may take to fade out.</summary>
    public IReadOnlyList<CustomMenu> Leaving => _leaving;

    /// <summary>The one that takes the player's buttons, or null.</summary>
    public CustomMenu? Top => _up.Count > 0 ? _up[^1] : null;

    /// <summary>Whether one waits for trek to have nothing up.</summary>
    public bool IsWaiting => _waiting.Count > 0;

    /// <summary>Whether the game stands still under one that's up.</summary>
    public bool IsHeld
    {
        get
        {
            foreach (var menu in _up)
            {
                if (menu.Holds)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Where what can't be done is said.</summary>
    internal Action<string>? Warn { get; set; }

    /// <summary>What's done as one comes up, which runs its own ops, for the session. While that or a command runs, one that's opened comes up at once, over it.</summary>
    internal Action<CustomMenu>? CameUp { get; set; }

    /// <summary>Told of one that's closed by the player or an op, and not by something else taking the screen.</summary>
    internal Action<CustomMenu>? Went { get; set; }

    /// <summary>Whether a menu's ops are being run.</summary>
    internal bool IsRunning { get; set; }

    /// <summary>The menu that <c>menu.set</c> and <c>menu.close</c> are about: the one that was opened last.</summary>
    public CustomMenu? Current => _waiting.Count > 0 ? _waiting[^1] : Top;

    /// <summary>Carries out one of the menus' ops. Whether it could be, having said why where it couldn't.</summary>
    internal bool Do(ScriptOp op)
    {
        var why = op switch
        {
            ScriptOp.MenuOpen open => Open(open),
            ScriptOp.MenuClose => Close() ? null : "no menu is up to close",
            ScriptOp.MenuSet set => Current is { } menu ? menu.Set(set) : $"no menu is up to have a {set.Value}",
            _ => "it's no op of a menu's",
        };
        if (why is not null)
            Warn?.Invoke($"{op.Name}{(op is ScriptOp.MenuOpen { Menu: var id } ? $" of {id}" : "")}: {why}{(why.EndsWith('.') ? "" : ".")} It's passed over.");
        return why is null;
    }

    private string? Open(ScriptOp.MenuOpen open)
    {
        if (open.Menu.Type != RecordTypes.Menu || plugins.TryGet<MenuRecord>(open.Menu) is not { } record)
            return "no plugin has that menu";
        if (record.Kind != MenuKind.Custom)
            return $"it's {MenuModels.Of(record.Kind).What}, and what opens is a menu whose kind is {MenuKind.Custom}";
        // One that brings itself up again and again is stopped, and the player's next press is another matter.
        if (++_opened > MostAtOnce)
            return $"{MostAtOnce} menus have come up at once already";
        var menu = new CustomMenu(record);
        foreach (var (name, given) in open.Values ?? new Dictionary<string, MenuGiven>())
        {
            if (menu.Set(new ScriptOp.MenuSet(name, given)) is { } wrong)
                Warn?.Invoke($"{open.Name} of {open.Menu}: {wrong} The menu opens without it.");
        }
        if (IsRunning)
        {
            if (_up.Count >= MostOver)
                return $"{MostOver} menus are up, one over another, which is the most";
            BringUp(menu);
            return null;
        }
        // The same menu asked for twice before it can come up is the one, as it was asked for last.
        _waiting.RemoveAll(w => w.Record.Id == record.Id);
        if (_waiting.Count >= MostWaiting)
            return $"{MostWaiting} menus are waiting to come up";
        _waiting.Add(menu);
        return null;
    }

    private void BringUp(CustomMenu menu)
    {
        _up.Add(menu);
        CameUp?.Invoke(menu);
    }

    /// <summary>The first of those that wait comes up. Whether there was one.</summary>
    internal bool ComeUp()
    {
        if (_waiting.Count == 0)
            return false;
        var next = _waiting[0];
        _waiting.RemoveAt(0);
        BringUp(next);
        return true;
    }

    private bool Close()
    {
        if (_waiting.Count > 0)
        {
            _waiting.RemoveAt(_waiting.Count - 1);
            return true;
        }
        if (Top is not { } top)
            return false;
        Close(top);
        return true;
    }

    /// <summary>Closes one that's up, whatever is over it.</summary>
    /// <param name="isTaken">Whether that's as something else takes the screen.</param>
    internal void Close(CustomMenu menu, bool isTaken = false)
    {
        if (!_up.Remove(menu))
            return;
        menu.Close();
        if (!isTaken)
            Went?.Invoke(menu);
        _leaving.Add(menu);
        if (_leaving.Count > MostOver)
            _leaving.RemoveAt(0);
    }

    /// <summary>Closes all that are up, as something else takes the screen.</summary>
    internal void CloseAll()
    {
        while (Top is { } top)
            Close(top, isTaken: true);
    }

    /// <summary>A tick of those that are up and those that are going.</summary>
    /// <param name="held">Which way the player holds of up and down, for the one on top: 1 is down, −1 up and 0 neither.</param>
    internal void Step(int held)
    {
        _opened = 0;
        foreach (var menu in _up)
            menu.Step(menu == Top ? held : 0);
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            var menu = _leaving[i];
            menu.Step(0);
            if (menu.Clock.Ticks - menu.ClosedFrom > LongestFade(menu.Record.FadeOut) + MenuTransition.Longest)
                _leaving.RemoveAt(i);
        }
    }

    /// <summary>The most ticks that a menu can take to go. Only what shows it knows how many it does where that goes by a value, and lets go of it once it has.</summary>
    private static int LongestFade(MenuValue<int>? fade) => fade is { Bind: not null, Stops: null } ? MenuRecord.Longest : Math.Clamp(fade.All().DefaultIfEmpty().Max(), 0, MenuRecord.Longest);

    /// <summary>What the player does next may bring up as many again.</summary>
    internal void Begin() => _opened = 0;
}
