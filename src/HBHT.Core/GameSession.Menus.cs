using HBHT.Core.Events;
using HBHT.Core.Lua;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core;

/// <content>The menus that mods make (docs/systems/menus.md#a-menu-of-a-mods-own): bringing one up over trek, the player's buttons to it, and what its commands do.</content>
public sealed partial class GameSession
{
    /// <summary>The menus of mods' own.</summary>
    public CustomMenus Menus => Game.Menus;

    /// <summary>What a menu's op has take over from trek, and which menu's, until the next tick.</summary>
    private (ScriptOp Op, string Asker)? _menusTakeOver;

    /// <summary>Has a menu of a mod's own come up as soon as trek has nothing else up, as the op <c>menu.open</c> does.</summary>
    public void BringUp(RecordId menu) => Menus.Do(new ScriptOp.MenuOpen(menu));

    private void ReadyMenus()
    {
        Menus.Warn = _host.Warn;
        Menus.CameUp = menu =>
        {
            if (menu.Record.Opens is { Count: > 0 } opens)
                Run(menu, null, null, opens, 0);
            Sound(menu.Record.Sounds?.Opens, m => m.TabBack, Audio.OneShot.MenuTicks);
        };
        Menus.Went = GoingSound;
    }

    private void GoingSound(CustomMenu menu) => Sound(menu.Record.Sounds?.Closes, m => m.Back, Audio.OneShot.MenuTicks);

    /// <summary>Plays one of a menu's sounds, or where it says nothing of that, the game's own menus'.</summary>
    private void Sound(MenuOwnSound? own, Func<MenuSounds, RecordId> pick, int ticks)
    {
        if ((own is null ? pick(Game.Sounds.Menu) : own.Sound) is { } sound)
            _menuHost.Cue(new MenuSoundCue(new Audio.OneShot(sound, ticks)));
    }

    private void CursorSound(CustomMenu menu) => Sound(menu.Record.Sounds?.Cursor, m => m.Cursor, Audio.OneShot.ShortTicks);

    /// <summary>Whether a menu that waits can come up: with trek running and nothing else up or about to be.</summary>
    private bool CanBringUp => Menus.IsWaiting && Mode == GameMode.Trek && TrekSettled && Trek.CuedBattle is null && _reopen is null && !_frozen;

    /// <summary>
    /// A tick of the mods' menus, before trek's: one that waits comes up, and those that are up go where something takes trek's place. Whether the world is held under one.
    /// </summary>
    private bool StepMenus()
    {
        if (Scene is not null || Battle is not null || Trek.Cued is not null || Trek.CuedBattle is not null)
            Menus.CloseAll();
        Menus.Step(Mode != GameMode.Custom ? 0 : Stick.Vertical);
        if (_menusTakeOver is { } next)
        {
            _menusTakeOver = null;
            Menus.CloseAll();
            TakeOver(next.Op, next.Asker);
            return true;
        }
        if (CanBringUp)
            Menus.ComeUp();
        return Menus.IsHeld;
    }

    /// <summary>The pause menu goes by itself where something done in it has a menu waiting, so that the player sees it.</summary>
    private void MakeWay()
    {
        if (Menus.IsWaiting && Mode == GameMode.Menu && Battle is null && PostBattle is null)
            Menu.MakeWay();
    }

    /// <summary>
    /// A press to the menu that's on top: up and down move the cursor in its list, left and right go to another list, B does its <c>back</c> or closes it, Start closes it whatever it says, and the
    /// rest do the commands that name them.
    /// </summary>
    private PressOutcome PressMenus(MenuAction action)
    {
        var menu = Menus.Top!;
        Menus.Begin();
        switch (action)
        {
            case MenuAction.Up or MenuAction.Down:
                if (menu.Move(action.Vertical()))
                    CursorSound(menu);
                return PressOutcome.Taken;
            case MenuAction.Start:
                Menus.Close(menu);
                return PressOutcome.Taken;
            case MenuAction.Back:
                if (menu.Record.Commands?.GetValueOrDefault(MenuModels.Back) is not { } back)
                    Menus.Close(menu);
                // B is the way out, so one that can't do what it means to closes.
                else if (Run(menu, MenuModels.Back, back.If, back.Do, 0).IsWrong)
                    Menus.Close(menu);
                else if (!menu.IsClosed)
                    GoingSound(menu);
                return PressOutcome.Taken;
        }
        var button = CustomMenus.ButtonOf(action);
        if (button is null)
            return PressOutcome.Ignored;
        foreach (var (name, its) in menu.Record.Commands ?? new Dictionary<string, MenuOwnCommand>())
        {
            if (its?.Button != button)
                continue;
            return its.Takes == MenuCommandTakes.Row ? AskMenus(name, menu.CursorOf(its.List ?? "")) : AskMenus(name, 0);
        }
        if (action.IsDirection() && menu.MoveAcross(action.Horizontal()))
            CursorSound(menu);
        return action.IsDirection() ? PressOutcome.Taken : PressOutcome.Ignored;
    }

    /// <summary>One of the commands of the menu that's on top.</summary>
    /// <param name="number">The row, or a share in thousandths.</param>
    private PressOutcome AskMenus(string command, int number)
    {
        var menu = Menus.Top!;
        if (menu.Model.Command(command) is not { } its || !IsOne(its, number) || its.Takes == MenuCommandTakes.Row && number >= menu.RowsOf(its.List ?? ""))
            return PressOutcome.Ignored;
        Menus.Begin();
        if (command == MenuModels.Close)
            Menus.Close(menu);
        else if (menu.Record.Commands?.GetValueOrDefault(command) is { } does)
        {
            var (isMet, isWrong) = Run(menu, command, does.If, does.Do, number);
            if (isMet && !isWrong)
                Sound(menu.Record.Sounds?.Choice, m => m.Accept, Audio.OneShot.MenuTicks);
            else
                Sound(menu.Record.Sounds?.Refused, m => m.CheatRejected, Audio.OneShot.MenuTicks);
        }
        return PressOutcome.Taken;
    }

    private static bool IsOne(MenuCommandInfo its, int number) => its.Takes switch
    {
        MenuCommandTakes.Row => number >= 0,
        MenuCommandTakes.Share => number is >= 0 and <= MenuCommandInfo.Whole,
        _ => number == 0,
    };

    /// <summary>Runs a menu's ops as a trigger's, up to one that takes over from trek, which closes every menu. Whether the conditions held, and whether something in them couldn't be done.</summary>
    /// <param name="command">The command, or null for what the menu does as it comes up.</param>
    private (bool IsMet, bool IsWrong) Run(CustomMenu menu, string? command, IReadOnlyList<ScriptOp>? conditions, IReadOnlyList<ScriptOp>? ops, int number)
    {
        var (was, isWrong, isMet) = (Menus.IsRunning, false, false);
        var (warned, name) = (Menus.Warn, $"{menu.Record.Id} {command ?? "opens"}");
        Menus.IsRunning = true;
        // What the menus' ops can't do is said to them, and counts as wrong here.
        Menus.Warn = text =>
        {
            isWrong = true;
            _host.Warn($"{name}: {text}");
        };
        try
        {
            var info = command is null ? null : menu.Model.Command(command);
            var call = new LuaCall(OpUse.Trigger)
            {
                Menu = menu, Command = command, Row = info is { Takes: MenuCommandTakes.Row } ? number : null, List = info?.List,
                Share = info is { Takes: MenuCommandTakes.Share } ? number / (float)MenuCommandInfo.Whole : null,
            };
            var done = Triggers.Do(Game, name, conditions, ops ?? [], call, _host.Warn, _relay, Trek.Use.Tell);
            (isMet, isWrong) = (done.IsMet, isWrong || done.IsWrong);
            // It's carried out as the next tick begins, as a trigger's is in one.
            if (done.TakeOver is { } takesOver)
                _menusTakeOver ??= (takesOver, name);
        }
        finally
        {
            (Menus.IsRunning, Menus.Warn) = (was, warned);
        }
        return (isMet, isWrong);
    }
}
