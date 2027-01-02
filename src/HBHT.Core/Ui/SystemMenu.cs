using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>A page of the System tab, and what the stick, A, B and the mouse do on it.</summary>
public interface ISystemPage
{
    SystemPage Kind { get; }

    /// <summary>The stick's up and down.</summary>
    void MoveCursor(int by);

    /// <summary>The stick's left and right: steps an option, the save shown, or the name entry's key.</summary>
    void Sideways(int by);

    /// <summary>A, and how the menu ends if it closes for it, or null if it stays open.</summary>
    PauseExit? Accept();

    /// <summary>B: back a step, or false on the list, so the caller closes the menu.</summary>
    bool Back();

    /// <summary>Puts the cursor on a row, as hovering does.</summary>
    void Point(int row);
}

/// <summary>
/// The pause menu's System tab (<c>WidgetOptionsMenu</c>): a list of Load Game, Save Game, Options, Theater, Credits
/// and Help under the title "Menu", and the screens they open (<see cref="ISystemPage"/>). B on the list closes the menu;
/// in a screen, it goes back to the list.
/// </summary>
/// <remarks>
/// <para>
/// In trek every row shows but Flee; in combat (<c>OptionsMenu.OptionsMenu</c>'s branch for game mode 3) it lists only
/// Options, and Flee while the party can flee from a turn's pause, which returns <see cref="PauseExit.Flee"/>. Credits closes the menu and plays the credits (<c>pauseMenuSelectCallBack</c>'s row 9999,
/// exit code 5), which <see cref="Accept"/> returns as <see cref="PauseExit.Credits"/>. Theater opens the Theatre's page
/// (<c>OptionsMenu.ShowTheatre</c>, <c>0x8003fe34</c>), where A on a seen cinematic closes the menu and plays it
/// (<see cref="PauseExit.Theatre"/>, exit code 2). Help closes the menu and starts the help menu's script
/// (<c>pauseMenuSelectCallBack</c>, <c>0x800403ac</c> in 1.0; <see cref="PauseExit.Help"/>, exit code 3).
/// </para>
/// <para>
/// The cursor starts on the first row each time the tab is built, as the original rebuilds it at each opening.
/// </para>
/// <para>
/// Quit Game is the port's, as the user asked: a console game needs none, but a game in a full screen does. On the
/// title it quits at once, there being nothing to lose. In the pause menu it asks, in the save screen's box (<see cref="MenuChoice"/>),
/// whether to quit to the desktop or return to the title, or to cancel, as B does too; above the choices it says that unsaved progress
/// will be lost, unless the game was saved from this opening of the menu and nothing has changed since (<see cref="PauseMenu.Unsaved"/>).
/// </para>
/// <para>
/// Each page is a menu that's a record (docs/systems/menu-models.md#system), which crossfades with the one before (<c>OptionsMenu.Step</c>, <c>0x8003f81c</c>): 60 of 255 a tick in the pause menu, and 20 on the
/// title and the short pause, which take no press until it's over (<see cref="Fading"/>).
/// </para>
/// </remarks>
public sealed partial class SystemMenu
{
    /// <summary>The quit box's choices, and what it says above them while there's progress to lose.</summary>
    public const string QuitToDesktop = "Quit to Desktop", ReturnToTitle = "Return to Title", Unsaved = "Unsaved progress will be lost.";

    /// <summary>What the Renderer's box says above its choices, as the user wrote it.</summary>
    public const string RendererQuestion = "Changing the renderer requires a restart, which will happen automatically.";

    /// <summary>The Renderer's box's choice to stay on the renderer running.</summary>
    public static string Remain(Renderer renderer) => $"Remain on {renderer.Name()}";

    /// <summary>The Renderer's box's choice to change to another renderer.</summary>
    public static string ChangeTo(Renderer renderer) => $"Change to {renderer.Name()}";

    /// <summary>
    /// What the box says as the game comes back from the restart: that it runs on the renderer asked for, or that Godot couldn't start
    /// it and started another (Compatibility, where Vulkan and Direct3D 12 won't start).
    /// </summary>
    public static string Restarted(Renderer asked, Renderer running) => asked == running
        ? $"Renderer changed to {asked.Name()}."
        : $"Renderer failed to change to {asked.Name()} and is on {running.Name()}.";

    private readonly PluginSet _plugins;
    private readonly MenuText _text;
    private readonly string _savesFolder;
    private readonly Func<string, IReadOnlyList<SaveSlot>>? _listSaves;
    private readonly Func<RecordId, bool> _isSet;
    private readonly Func<ScreenInfo> _screen;
    private readonly Func<bool> _unsaved;
    private readonly bool _renderer;
    private ISystemPage _page;

    /// <summary>The renderers the Renderer's box offers, in its choices' order: the one running, then the others.</summary>
    private Renderer[] _renderers = [];

    private SystemMenu(PluginSet plugins, Settings settings, Party party, string savesFolder, IReadOnlyList<SystemItem> rows, SystemPlace where,
        bool renderer, Func<string, IReadOnlyList<SaveSlot>>? listSaves, Func<RecordId, bool>? isSet, Func<ScreenInfo>? screen, Func<bool>? unsaved)
    {
        Where = where;
        _isSet = isSet ?? (_ => false);
        _screen = screen ?? (() => ScreenInfo.Default);
        _unsaved = unsaved ?? (() => true);
        _renderer = renderer;
        _plugins = plugins;
        _text = MenuText.From(plugins);
        Settings = settings;
        Party = party;
        _savesFolder = savesFolder;
        _listSaves = listSaves;
        Items = new MenuList<SystemItem>(rows);
        Overlay = new MenuOverlay(Clock);
        _page = new ListPage(this);
    }

    /// <summary>
    /// The pause menu's tab in trek: every row but Flee and the title's. <paramref name="party"/> is the party, whose Alaron the options
    /// menu renames; <paramref name="savesFolder"/> is where the save and load screens find saves; <paramref name="isSet"/> says whether a
    /// flag is set, for the Theatre's cinematics (none are, by default); <paramref name="screen"/> is the screen the game is on as the
    /// options open, for the Video page (<see cref="ScreenInfo.Default"/> by default); <paramref name="unsaved"/> says whether quitting
    /// would lose progress, which the quit box warns of (always, by default).
    /// </summary>
    public static SystemMenu ForTrek(PluginSet plugins, Settings settings, Party party, string savesFolder,
        Func<string, IReadOnlyList<SaveSlot>>? listSaves = null, Func<RecordId, bool>? isSet = null, Func<ScreenInfo>? screen = null,
        Func<bool>? unsaved = null) =>
        new(plugins, settings, party, savesFolder,
            [SystemItem.LoadGame, SystemItem.SaveGame, SystemItem.Options, SystemItem.Theater, SystemItem.Credits, SystemItem.Help, SystemItem.Quit],
            SystemPlace.Trek, renderer: true, listSaves, isSet, screen, unsaved);

    /// <summary>
    /// The pause menu's tab in combat (<c>OptionsMenu.OptionsMenu</c>'s branch for game mode 3): Options alone, and Flee with it while the
    /// party can flee (<see cref="Combat.Battle.CanFlee"/>). No Renderer: a change of renderer restarts the game from a save, which a
    /// battle can't be.
    /// </summary>
    public static SystemMenu ForCombat(PluginSet plugins, Settings settings, Party party, string savesFolder, bool canFlee,
        Func<string, IReadOnlyList<SaveSlot>>? listSaves = null, Func<RecordId, bool>? isSet = null, Func<ScreenInfo>? screen = null,
        Func<bool>? unsaved = null) =>
        new(plugins, settings, party, savesFolder,
            canFlee ? [SystemItem.Options, SystemItem.Flee, SystemItem.Quit] : [SystemItem.Options, SystemItem.Quit],
            SystemPlace.Battle, renderer: false, listSaves, isSet, screen, unsaved);

    /// <summary>
    /// The title's menu (<c>IntroMenu</c>): New Game, Load Game, Options and Quit Game, its pages
    /// crossfading 20 a tick (<c>IntroMenu.Step</c>, <c>0x80042d0c</c>). Its options have no Rename Character, and its load screen loads.
    /// </summary>
    public static SystemMenu ForTitle(PluginSet plugins, Settings settings, Party party, string savesFolder,
        Func<string, IReadOnlyList<SaveSlot>>? listSaves = null, Func<RecordId, bool>? isSet = null, Func<ScreenInfo>? screen = null,
        Func<bool>? unsaved = null) =>
        new(plugins, settings, party, savesFolder, [SystemItem.NewGame, SystemItem.LoadGame, SystemItem.Options, SystemItem.Quit],
            SystemPlace.Title, renderer: true, listSaves, isSet, screen, unsaved);

    /// <summary>
    /// The short pause's list (<see cref="ShortPause"/>): <paramref name="rows"/>, drawn as the title's is, on its feathered box, while its options and its Quit Game are the pause menu's, in the game. No Renderer: a restart
    /// needs a save, which a battle, a cut-scene or a cinematic can't be.
    /// </summary>
    public static SystemMenu ForShortPause(PluginSet plugins, Settings settings, Party party, string savesFolder, IReadOnlyList<SystemItem> rows,
        Func<string, IReadOnlyList<SaveSlot>>? listSaves = null, Func<RecordId, bool>? isSet = null, Func<ScreenInfo>? screen = null,
        Func<bool>? unsaved = null) =>
        new(plugins, settings, party, savesFolder, rows, SystemPlace.ShortPause, renderer: false, listSaves, isSet, screen, unsaved);

    /// <summary>
    /// The title's line under its list, dimmed, saying which release this is ("HBHT beta 4"), or null for none. Not a row: the cursor
    /// passes over it.
    /// </summary>
    public string? Version { get; set; }

    /// <summary>
    /// The title's: the name of a newer release ("beta 5") once the program has found one, else null. The menu adds Update under its
    /// version as it's found, which can be after the menu is up (<see cref="UpdateTo"/>).
    /// </summary>
    public Func<string?>? NewerRelease { get; set; }

    /// <summary>The newer release Update offers, once it's in the list.</summary>
    public string? UpdateTo { get; private set; }

    /// <summary>Adds Update to the title's list as a newer release is found.</summary>
    private void OfferUpdate()
    {
        if (!Title || UpdateTo is not null || NewerRelease?.Invoke() is not { Length: > 0 } name)
            return;
        UpdateTo = name;
        Items.Rows = [.. Items.Rows, SystemItem.Update];
    }

    /// <summary>Adds Mods to the title's list, above Quit Game, for a program that has a page for them (<see cref="ITitleHost.HasModsPage"/>).</summary>
    public void OfferMods()
    {
        if (Title && !Items.Rows.Contains(SystemItem.Mods))
            Items.Rows = [.. Items.Rows.TakeWhile(r => r != SystemItem.Quit), SystemItem.Mods, .. Items.Rows.SkipWhile(r => r != SystemItem.Quit)];
    }

    public Settings Settings { get; }

    /// <summary>Where it's up.</summary>
    public SystemPlace Where { get; }

    /// <summary>Whether it's the title's menu, which starts a new game or loads one.</summary>
    public bool Title => Where == SystemPlace.Title;

    /// <summary>How many ticks a page's crossfade takes: 5 of 60 in the pause menu, and 13 of 20 on the title and the short pause (<c>IntroMenu.Step</c>, <c>0x80042d0c</c>).</summary>
    private int FadeTicks => Where is SystemPlace.Title or SystemPlace.ShortPause ? 13 : 5;

    /// <summary>
    /// Whether a name confirmed in the name entry is a cheat code, having carried it out, its text, if any, to the message given
    /// (<c>Cheats.Check</c>, <c>0x8003E940</c>, from <c>InputMenu.OnA</c> and <c>OnStart</c>): a code isn't taken as the name, which
    /// is put back as it was, and the entry stays open. None takes every name.
    /// </summary>
    public Func<string, Action<string>, bool>? Cheat { get; set; }

    /// <summary>
    /// The title's New Game, once its name is confirmed, or its Quit Game: how the menu ends (<see cref="PauseExit.NewGame"/>,
    /// <see cref="PauseExit.Quit"/>). Null until then.
    /// </summary>
    public PauseExit? Ended { get; private set; }

    /// <summary>Whether the pages are still crossfading, which the title's menu takes no presses through (<c>IntroMenu.Input</c>, <c>0x80043e44</c>).</summary>
    public bool Fading => _fading > 0;

    /// <summary>How many ticks the crossfade has left.</summary>
    private int _fading;

    public Party Party { get; }

    public MenuList<SystemItem> Items { get; }

    public SystemPage Page => _page.Kind;

    public OptionsMenu? Options { get; private set; }

    /// <summary>The window changed: the options' Video page, if it's open, lists what the screen allows now.</summary>
    public void ScreenChanged() => Options?.Refresh(_screen());

    public SaveMenu? Saves { get; private set; }

    public NameEntry? Rename { get; private set; }

    public TheatreMenu? Theatre { get; private set; }

    /// <summary>The ticks of <see cref="Clock"/> that its list was last come to at, and that the menu itself came up at, which was long since where it was there at once.</summary>
    public int ListFrom { get; private set; }
    public int ShownFrom { get; private set; } = -LongSince;

    /// <summary>Longer ago than any menu takes to come up.</summary>
    internal const int LongSince = 2 * MenuRecord.Longest;

    /// <summary>Whether the cursor is on a volume, which the stick steps every tick it's held (<see cref="OptionsMenu.OnVolume"/>).</summary>
    public bool OnVolume => Page == SystemPage.Options && Options!.OnVolume;

    /// <summary>Whether the list is showing with no box over it, which is the only time the tab can be left.</summary>
    public bool OnList => Page == SystemPage.List && Quitting is null;

    /// <summary>The quit box over the list, which takes every press until it's answered or B closes it.</summary>
    public MenuOverlay Overlay { get; }

    /// <summary>What the menus that are records over it go by, which its pages' own are too, as they're gone before what was on them has faded.</summary>
    public MenuClock Clock { get; } = new();

    /// <summary>The message or the question that's up, over whatever page, for its menu.</summary>
    public IPopup? Popup => Overlay.Popup ?? Saves?.Overlay.Popup;

    /// <summary>Quit Game's question: where to go, and a warning if there's unsaved progress. Null while it isn't up.</summary>
    public MenuChoice? Quitting => Overlay.Choice;

    /// <summary>A row's text: common lines, but Credits, which the code spells out, and Quit Game, the port's.</summary>
    public string Label(SystemItem item) => item switch
    {
        SystemItem.LoadGame => _text[160],
        SystemItem.SaveGame => _text[377],
        SystemItem.Options => _text[161],
        SystemItem.Theater => _text[162],
        SystemItem.Credits => "Credits",
        SystemItem.Help => _text[173],
        SystemItem.Flee => _text[378],
        SystemItem.NewGame => _text[159],
        SystemItem.Quit => "Quit Game",
        SystemItem.Skip => "Skip",
        SystemItem.Update => $"Update to {UpdateTo}",
        SystemItem.Mods => "Mods",
        _ => throw new ArgumentOutOfRangeException(nameof(item)),
    };

    public void Step()
    {
        OfferUpdate();
        if (_fading > 0)
            _fading--;
        Clock.Step();
        Overlay.Step();
        Options?.Step();
        Saves?.Step();
    }

    /// <inheritdoc cref="ISystemPage.MoveCursor"/>
    public void MoveCursor(int by) => _page.MoveCursor(by);

    /// <inheritdoc cref="ISystemPage.Sideways"/>
    public void Sideways(int by) => _page.Sideways(by);

    /// <summary>A: what the page does with it, and how the menu ends if Credits, Help or a seen cinematic close it.</summary>
    public PauseExit? Accept() => _page.Accept();

    /// <summary>Start: in the name entry, goes to OK or confirms; on the title's list it's A (<c>IntroMenu.OnStart</c>); elsewhere it's B.</summary>
    public bool Start()
    {
        if (Title && Page == SystemPage.List)
        {
            Accept();
            return true;
        }
        if (Page != SystemPage.Rename)
            return Back();
        Rename!.Start();
        CloseRename();
        return true;
    }

    /// <inheritdoc cref="ISystemPage.Back"/>
    public bool Back() => _page.Back();

    /// <summary>The menus' Appraise: on the options' Controls page, clears the binding under the cursor (<see cref="OptionsMenu.Clear"/>).</summary>
    public bool Clear() => Page == SystemPage.Options && Options!.Clear();

    /// <inheritdoc cref="ISystemPage.Point"/>
    public void Point(int row) => _page.Point(row);

    /// <summary>The question up over the page, which takes the presses: Quit Game's, the Renderer's, or the saves'.</summary>
    public MenuChoice? Question => Overlay.Choice ?? Saves?.Choice;

    /// <summary>
    /// The pointer on a part of the menu (<see cref="Pointed"/>): the question's choice while one is up, a row of the page, a key of the
    /// name entry, a save, or a place on a volume's bar. Whether it was there.
    /// </summary>
    public bool Point(Pointed on, int at)
    {
        if (Question is { } question)
        {
            if (on == Pointed.Choice)
                question.Choices.Point(at);
            return on == Pointed.Choice;
        }
        switch (on)
        {
            case Pointed.Row when Page != SystemPage.Rename:
                Point(at);
                return true;
            case Pointed.Key when Rename is { } entry && Overlay.Message is null:
                entry.Point(at);
                return true;
            case Pointed.Save when Page == SystemPage.Saves:
                Saves!.Shift(at - Saves.Slot);
                return true;
            case Pointed.View when Page == SystemPage.Options && Options!.Prompt is null:
                // Where a page was scrolled to, on a tape from before that was the view's alone (docs/systems/recordings.md). No cursor goes by it.
                return true;
            case Pointed.Volume when OnVolume:
                Options!.Change(at - Options.Rows.Current!.Value);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Puts Quit Game's question up, its cursor on Quit to Desktop, warning of progress to lose if there's any.
    /// </summary>
    private void AskQuit()
    {
        var unsaved = _unsaved();
        Overlay.Ask(MenuChoice.Question(unsaved ? Unsaved : "", [QuitToDesktop, ReturnToTitle, _text[SaveMenu.Cancel]], unsaved ? PopupAbout.Warning : PopupAbout.Question));
    }

    /// <summary>
    /// Puts the Renderer's question up, its cursor on staying on the renderer running, with a choice to change to each of the others,
    /// in the quit box's colours.
    /// </summary>
    private void AskRenderer()
    {
        var running = _screen().Renderer;
        _renderers = [running, .. RendererNames.All.Where(r => r != running)];
        Overlay.Ask(MenuChoice.Question(RendererQuestion, [.. _renderers.Select((r, i) => i == 0 ? Remain(r) : ChangeTo(r))], PopupAbout.Warning));
    }

    /// <summary>A on the Renderer's box: staying takes it down, and another renderer ends the menu to restart on it.</summary>
    private PauseExit? AnswerRenderer(int choice)
    {
        Overlay.CloseChoice();
        if (choice <= 0 || choice >= _renderers.Length)
            return null;
        var exit = PauseExit.Restart(_renderers[choice]);
        // The title's menu ends as its Quit Game does, at once.
        return Title ? Ended = exit : exit;
    }

    /// <summary>
    /// The game has come back from a change of renderer: the options open at the Video page's Renderer, with a box over them saying
    /// whether Godot started the renderer asked for (<see cref="Restarted"/>), which a press closes.
    /// </summary>
    public void ShowRestarted(Renderer asked, Renderer running)
    {
        Items.Point(Math.Max(0, Items.Rows.ToList().IndexOf(SystemItem.Options)));
        Options = MakeOptions(fades: false);
        Options.Show(Plugins.OptionsPage.Video, OptionsMenu.RendererRow);
        _page = new OptionsPage(this);
        (_fading, ShownFrom) = (0, Clock.Ticks - LongSince);
        Overlay.Say(Restarted(asked, running));
    }

    /// <summary>A on the quit box: the program ends or the title shows, or Cancel takes the box down.</summary>
    private PauseExit? AnswerQuit(int choice)
    {
        Overlay.CloseChoice();
        return choice switch
        {
            0 => PauseExit.Quit,
            1 => PauseExit.ToTitle,
            _ => null,
        };
    }

    /// <summary>
    /// Follows a screen that finished outside the tab's own presses: the name entry confirmed or cancelled from the
    /// keyboard, or the save screen done with what the runtime did for it.
    /// </summary>
    public void Settle()
    {
        CloseRename();
        if (Saves is { Closed: true })
            ToList();
    }

    /// <summary>
    /// Opens the Theatre's page afresh, its titles as the flags stand, as Theater does, fading in, and as the menu
    /// reopens after a cinematic the Theatre played (<c>Theatre.Reopen</c>, <c>0x800d955c</c>), at once.
    /// </summary>
    public void ShowTheatre(bool fade = true)
    {
        if (fade)
            FadeFrom();
        else
            _fading = 0;
        Theatre = new TheatreMenu(_plugins, _isSet, Clock, fade);
        _page = new TheatrePage(this);
    }

    /// <summary>
    /// Starts the page shown fading in from nothing, as the title's list does as Start brings it up over the logo
    /// (<c>IntroMenu.ShowList</c>, <c>0x80043598</c>).
    /// </summary>
    public void FadeIn() => (_fading, ShownFrom) = (FadeTicks, Clock.Ticks);

    private OptionsMenu MakeOptions(bool fades = true) => new(Settings, inGame: !Title, _screen(), _renderer, Menus.MenuStyles.For(_plugins), Clock, fades, Menus.ModSettings.For(_plugins));

    private NameEntry EnterName(string name, bool fades = true) => new(name, _plugins.TrySingleton<GameRecord>()?.NameColumns ?? NameEntry.DefaultColumns, Clock, fades);

    private void CloseRename()
    {
        if (Rename is not { Closed: true } rename)
            return;
        // Cheats.Check: a code puts the name back (strcpy of the one the entry opened on), and the entry goes on, on OK.
        if (rename.Chosen is { } typed && Cheat?.Invoke(typed, Overlay.Say) == true)
        {
            Rename = EnterName(rename.Was, fades: false);
            return;
        }
        if (Title)
        {
            // The title's New Game: OK starts the game with the name (IntroMenu.Confirm, 0x80043cfc, state 6), and B or the cancel key
            // goes back to the list.
            if (rename.Chosen is { } chosen)
            {
                Ended = PauseExit.NewGame(chosen);
                return;
            }
            ToList();
            rename.Close();
            Rename = null;
            return;
        }
        FadeFrom();
        if (rename.Chosen is { } name)
            Party.NameLeader(name);
        rename.Close();
        Rename = null;
        Options!.Return();
        _page = new OptionsPage(this);
    }

    // The keyboard in the name entry, before any key reaches the menu's actions: a printable key types its character, Backspace
    // rubs out, Enter confirms and Escape cancels. Each is true if the name entry was up to take it.

    /// <summary>Types a character into the name entry (<see cref="NameEntry.Type"/>). False with no entry up, or a character it has no key for.</summary>
    public bool TypeName(char c)
    {
        if (Rename is null || Ended is not null)
            return false;
        if (Overlay.Message is not null)
            return true;
        if (!Rename.Type(c))
            return false;
        Settle();
        return true;
    }

    /// <summary>Rubs the last letter out.</summary>
    public bool RubOutName() => NameKey(entry => entry.RubOut());

    /// <summary>Confirms the name, as OK does.</summary>
    public bool ConfirmName() => NameKey(entry => entry.Confirm());

    /// <summary>Cancels the name entry.</summary>
    public bool CancelName() => NameKey(entry => entry.Back());

    private bool NameKey(Action<NameEntry> act)
    {
        if (Rename is not { } entry || Ended is not null)
            return false;
        if (Overlay.Message is not null)
        {
            Overlay.Dismiss();
            return true;
        }
        act(entry);
        Settle();
        return true;
    }

    /// <summary>Starts the crossfade from the page shown to the next.</summary>
    private void FadeFrom() => _fading = FadeTicks;

    private void ToList()
    {
        FadeFrom();
        if (Page == SystemPage.Options)
            Options?.Leave();
        _page = new ListPage(this);
        Saves?.Leave();
        Saves = null;
        Theatre?.Close();
        Theatre = null;
        ListFrom = Clock.Ticks;
    }
}
