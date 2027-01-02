using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>The pause menu's tabs, left to right (<c>PauseMenuSection</c>).</summary>
public enum PauseTab
{
    System,
    Party,
    World,
}

/// <summary>
/// The pause menu's exit codes (<c>PauseMenu.Exit</c>, <c>0x80048e64</c>, its jump table at <c>0x800d1240</c>): the code the
/// trek pause menu leaves as it rolls up, which sets trek's next state (<c>PauseMenu.NextTrekState</c>, <c>0x800df031</c>,
/// copied to <c>TrekLoop.State</c> as the slide ends, <c>0x8004898c</c>).
/// </summary>
public enum PauseExitCode
{
    /// <summary>B or Start, or a window of the Party tab done: trek runs on (state 3; the jump table's default, <c>0x80048f10</c>).</summary>
    Close = 0,

    /// <summary>Camp on the World tab where the terrain allows it (<c>WorldMenu.Camp</c>, stored at <c>0x80041080</c>): the party camps (trek state 0x11).</summary>
    Camp = 1,

    /// <summary>A seen cinematic on the Theatre's page (<c>Theatre.OnA</c>, <c>0x80044a8c</c>): it plays (trek states 0x16, 0x17).</summary>
    Theatre = 2,

    /// <summary>Help (<c>pauseMenuSelectCallBack</c>, <c>0x80040500</c>): the help menu's script starts (trek state 0x12).</summary>
    Help = 3,

    /// <summary>A save has loaded (<c>PauseMenu.OnLoaded</c>, <c>0x80048e18</c>): trek is freed and built again from it (trek state 4).</summary>
    Load = 4,

    /// <summary>Credits (row 9999, <c>0x80040524</c>): the credits play over trek held still (trek state 0x19).</summary>
    Credits = 5,

    /// <summary>
    /// Flee, on combat's System tab: the party leaves the battle for trek (combat's state 16). Combat's menu has an exit of
    /// its own, where this is 1; the port keeps one list of the menu's endings.
    /// </summary>
    Flee = 6,

    /// <summary>
    /// The title menu's New Game, its name confirmed (<c>IntroMenu.Confirm</c>, <c>0x80043cfc</c>, state 6): the title fades out and the
    /// game begins. The title's own; the port keeps one list of the System menu's endings.
    /// </summary>
    NewGame = 7,

    /// <summary>
    /// Quit Game's Quit to Desktop, or the title menu's Quit Game: the program ends. The port's own, which the original, on a console,
    /// has no need of.
    /// </summary>
    Quit = 8,

    /// <summary>Quit Game's Return to Title: this game ends, and the title shows over a new one, at its logo. The port's own.</summary>
    ToTitle = 9,

    /// <summary>
    /// The options' Renderer, another chosen: the game restarts on it and comes back where it was, from a save in trek, or to the
    /// title (<see cref="Transition.Restart"/>). The port's own.
    /// </summary>
    Restart = 10,

    /// <summary>The short pause's Skip, over a cinematic: the cinematic is skipped, as B skips it. The port's own.</summary>
    Skip = 11,

    /// <summary>The title menu's Update: the program updates itself to the newer release it found (docs/systems/updates.md). The port's own.</summary>
    Update = 12,

    /// <summary>The title menu's Mods, the port's: the program shows the mods page (docs/systems/mods.md#the-mods-page).</summary>
    Mods = 13,
}

/// <summary>
/// How the pause menu ended, which whoever runs the game carries on from (ADR 0019): the menu's step returns it once the
/// scroll has rolled up, as the original's menu leaves its exit code for trek (<see cref="PauseExitCode"/>).
/// </summary>
/// <param name="Cinematic">The cinematic the Theatre chose, for <see cref="PauseExitCode.Theatre"/>.</param>
/// <param name="SavePath">The save the load screen chose, for <see cref="PauseExitCode.Load"/>.</param>
/// <param name="Name">Alaron's name, for <see cref="PauseExitCode.NewGame"/>.</param>
/// <param name="Renderer">The renderer to restart on, for <see cref="PauseExitCode.Restart"/>.</param>
public sealed record PauseExit(PauseExitCode Code, CinematicRecord? Cinematic = null, string? SavePath = null, string? Name = null,
    Renderer? Renderer = null)
{
    public static readonly PauseExit Close = new(PauseExitCode.Close);

    public static readonly PauseExit Camp = new(PauseExitCode.Camp);

    public static readonly PauseExit Help = new(PauseExitCode.Help);

    public static readonly PauseExit Credits = new(PauseExitCode.Credits);

    public static readonly PauseExit Flee = new(PauseExitCode.Flee);

    public static readonly PauseExit Quit = new(PauseExitCode.Quit);

    public static readonly PauseExit ToTitle = new(PauseExitCode.ToTitle);

    public static readonly PauseExit Skip = new(PauseExitCode.Skip);

    public static readonly PauseExit Update = new(PauseExitCode.Update);

    /// <summary>The title menu's Mods.</summary>
    public static readonly PauseExit Mods = new(PauseExitCode.Mods);

    /// <summary>The Theatre chose <paramref name="cinematic"/>.</summary>
    public static PauseExit Theatre(CinematicRecord cinematic) => new(PauseExitCode.Theatre, cinematic);

    /// <summary>The load screen chose the save at <paramref name="path"/>.</summary>
    public static PauseExit LoadFrom(string path) => new(PauseExitCode.Load, SavePath: path);

    /// <summary>The title's name entry confirmed <paramref name="name"/> for a new game.</summary>
    public static PauseExit NewGame(string name) => new(PauseExitCode.NewGame, Name: name);

    /// <summary>The options' Renderer chose <paramref name="renderer"/>, to restart on.</summary>
    public static PauseExit Restart(Renderer renderer) => new(PauseExitCode.Restart, Renderer: renderer);
}
