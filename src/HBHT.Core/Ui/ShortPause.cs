using HBHT.Core.Audio;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What the short pause is up over, which says its rows.</summary>
public enum ShortPauseOver
{
    /// <summary>A battle drawn off the player's turn: Options and Quit Game.</summary>
    Battle,

    /// <summary>A cinematic: Skip, Options and Quit Game.</summary>
    Cinematic,

    /// <summary>The ending's credits: Skip, Options and Quit Game.</summary>
    Credits,

    /// <summary>A cut-scene: Options and Quit Game.</summary>
    CutScene,

    /// <summary>A conversation or a sign in trek's box, trek held under it: Options and Quit Game, as over a cut-scene.</summary>
    Conversation,
}

/// <summary>
/// The short pause, the port's (the user's choice): Start where the full pause menu has nothing to offer, in a battle drawn off the
/// player's turn, in a cinematic, the ending's credits and a cut-scene, brings up the title's menu (<see cref="SystemMenu"/> drawn as the title's, on its
/// feathered black box under the "Menu" title art) with only what can be done there, over the world darkened as the pause menu darkens
/// it (<see cref="WorldTint"/>), with no scroll. While it's up the session steps
/// nothing under it (<see cref="GameSession.ShortPause"/>). A chooses; B and Start close it on the list, and B steps back from a page
/// as it does in the System tab. Options opens the options as the pause menu's do; Quit Game asks the pause menu's question.
/// </summary>
public sealed class ShortPause
{
    private readonly Action<OneShot> _sound;
    private readonly MenuSounds _sounds;

    /// <param name="over">What it's up over.</param>
    /// <param name="menu">Makes its list from its rows (<see cref="Rows"/>).</param>
    /// <param name="sounds">The menu's sounds.</param>
    /// <param name="sound">Plays one.</param>
    public ShortPause(ShortPauseOver over, Func<IReadOnlyList<SystemItem>, SystemMenu> menu, MenuSounds sounds, Action<OneShot> sound)
    {
        Over = over;
        _sounds = sounds;
        _sound = sound;
        Menu = menu(Rows(over));
        Menu.FadeIn();
    }

    /// <summary>Its rows over each: Skip only over a cinematic and the ending's credits, its cursor starting there, so Start then A still skips.</summary>
    public static IReadOnlyList<SystemItem> Rows(ShortPauseOver over) => over is ShortPauseOver.Cinematic or ShortPauseOver.Credits
        ? [SystemItem.Skip, SystemItem.Options, SystemItem.Quit]
        : [SystemItem.Options, SystemItem.Quit];

    public ShortPauseOver Over { get; }

    public SystemMenu Menu { get; }

    /// <summary>The world's brightness behind it, 255 down to <see cref="WorldTint.Dark"/>, as each channel's multiplier.</summary>
    public byte Tint { get; private set; } = 255;

    /// <summary>How it ended, once: closed, Skip, or Quit Game's answer. Null while it's up.</summary>
    public PauseExit? Ended { get; private set; }

    /// <summary>
    /// Whether it's leaving: closed or Skip chosen, the list fading out by the title's 20 a tick as the world brightens back by 10 a
    /// tick, 128 to 255 in 13 ticks, as the full pause menu's world brightens as it leaves (<c>PauseMenu.DarkenStep</c>,
    /// <c>0x8004847c</c>). What's under it stays held till it has (<see cref="Left"/>), as trek waits for the full menu's, and it
    /// takes no press meanwhile. Quit Game's answers leave at once, as the full menu's do.
    /// </summary>
    public bool Leaving => Ended is { Code: not (PauseExitCode.Quit or PauseExitCode.ToTitle) } && !Left;

    /// <summary>Whether it has left: the world back at full brightness after it was closed.</summary>
    public bool Left { get; private set; }

    /// <summary>How many ticks it has been stepped, which its menu goes by (<see cref="Menus.ShortPauseModel"/>).</summary>
    public int Ticks { get; private set; }

    /// <summary>The list's and its box's alpha as a whole, 0 to 255: 255 while it's up, falling by 20 a tick as it leaves.</summary>
    public byte Alpha { get; private set; } = 255;

    /// <summary>Whether a direction held repeats: once its list has faded in.</summary>
    public bool Repeats => Ended is null && !Menu.Fading;

    /// <summary>
    /// A tick: the world darkens by 10 a tick to 128 as it comes up (13 ticks, as the full menu's opening darkens) while the list fades in,
    /// and the menu pulses; a volume held steps. Leaving, the world brightens back and the list fades out.
    /// </summary>
    public void Step(Func<MenuAction, bool> held)
    {
        Ticks++;
        if (Ended is not null)
        {
            Tint = WorldTint.Brighter(Tint);
            Alpha = (byte)WidgetFade.Out(Alpha, 20);
            Left = Tint == 255;
            return;
        }
        Tint = WorldTint.Darker(Tint);
        if (!Menu.Fading && Menu.OnVolume && Ended is null)
        {
            var by = (held(MenuAction.Right) ? 1 : 0) - (held(MenuAction.Left) ? 1 : 0);
            if (by != 0)
                Menu.Sideways(by);
        }
        Menu.Step();
    }

    /// <summary>
    /// A press, once its page has faded in (as the title's list takes none before): A chooses, B goes back a step or closes it from the
    /// list, and Start closes it from the list (it opened it) or is B elsewhere, or the name entry's. Whether it was taken.
    /// </summary>
    public bool Press(MenuAction action)
    {
        if (Ended is not null)
            return true;
        if (Menu.Fading)
            return action != MenuAction.None;
        Sound(action);
        switch (action)
        {
            case MenuAction.Accept:
                if (Menu.Accept() is { } exit)
                    Ended = exit;
                break;
            case MenuAction.Back:
                if (!Menu.Back())
                    Ended = PauseExit.Close;
                break;
            case MenuAction.Start:
                if (Menu.OnList)
                    Ended = PauseExit.Close;
                else
                    Menu.Start();
                break;
            case MenuAction.Left or MenuAction.Right:
                if (!Menu.OnVolume)
                    Menu.Sideways(action.Horizontal());
                break;
            case MenuAction.Up or MenuAction.Down:
                Menu.MoveCursor(action.Vertical());
                break;
            case MenuAction.Appraise:
                return Menu.Clear();
            default:
                return false;
        }
        return true;
    }

    /// <summary>A direction held repeats (<see cref="StickRepeat"/>, while <see cref="Repeats"/>): the cursor moves on, or an option.</summary>
    public void Repeat(MenuAction direction)
    {
        if (!Repeats || !direction.IsDirection())
            return;
        var by = direction is MenuAction.Up or MenuAction.Left ? -1 : 1;
        if (direction is MenuAction.Up or MenuAction.Down)
        {
            Sound(direction);
            Menu.MoveCursor(by);
        }
        else if (!Menu.OnVolume)
        {
            Menu.Sideways(by);
        }
    }

    /// <summary>The title menu's sounds: the cursor for up and down, A for A, B for B and for Start closing it, the page cursor sideways.</summary>
    private void Sound(MenuAction action)
    {
        switch (action)
        {
            case MenuAction.Up or MenuAction.Down:
                _sound(new OneShot(_sounds.Cursor, OneShot.ShortTicks));
                break;
            case MenuAction.Accept:
                _sound(new OneShot(_sounds.Accept, OneShot.MenuTicks));
                break;
            case MenuAction.Back or MenuAction.Start:
                _sound(new OneShot(_sounds.Back, OneShot.MenuTicks));
                break;
            case MenuAction.Left or MenuAction.Right when !Menu.OnVolume:
                _sound(new OneShot(_sounds.PageCursor, OneShot.ShortTicks));
                break;
        }
    }
}
