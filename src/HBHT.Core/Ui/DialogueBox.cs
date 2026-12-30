using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What A did on a page of a script (<see cref="DialogueBox.Accept"/>).</summary>
public enum DialogueAccept
{
    /// <summary>It brought up the choices behind a line that showed alone first. The script hasn't moved.</summary>
    ShowedChoices,
    /// <summary>The script took a choice, so there's a new page, or none.</summary>
    Chose,
    /// <summary>The script moved on from a line.</summary>
    Continued,
}

/// <summary>
/// What a conversation's box shows: a script's page, whether its line is up or its choices, and which of those the cursor is on. It's for conversations
/// and the other modes that draw no backdrop; backdrops and the help menu use a full-screen image. What it looks like is a menu's
/// (docs/systems/menus.md), which reads it (<see cref="Menus.ConversationModel"/>) and never changes it.
/// </summary>
/// <remarks>
/// When a page's first choice has the line's speaker, the line shows alone first, and A brings up the choices alone under
/// the player's portrait (<c>DialougeClass::Setup</c>).
/// </remarks>
/// <param name="player">The player's entity as a page is shown, who has the choices that are up alone: the party's leader (1.0's <c>IDEntInd(Alaron)</c>).</param>
public sealed class DialogueBox(Func<RecordId?> player)
{
    private bool _choicesAlone;

    /// <summary>The box the game's conversations and cut-scenes show their pages in.</summary>
    public static DialogueBox For(GameState game) => new(() => game.Leader);

    /// <summary>The page, or none before the first. A box that's gone keeps its last, to fade out on.</summary>
    public ScriptPage? Page { get; private set; }

    /// <summary>Whether the box is up: from <see cref="Show"/> to <see cref="Hide"/>. Presses reach it from then, whether or not it has faded in, so pressing through a conversation loses none.</summary>
    public bool Shown { get; private set; }

    /// <summary>Who has the choices that are up alone, as of the page.</summary>
    public RecordId? Player { get; private set; }

    /// <summary>Whether the page's line is up: until its choices are, alone.</summary>
    public bool LineShown => Page is not null && !_choicesAlone;

    /// <summary>The choices that are up, which A takes one of: none while the line shows alone before them.</summary>
    public IReadOnlyList<ScriptLine> Choices => Page is { } page && !ShowsLineBeforeChoices ? page.Choices : [];

    /// <summary>Who is shown: the line's speaker, or the player once only the choices are up. None if the line has no speaker.</summary>
    public RecordId? Speaker => _choicesAlone ? Player : Page?.Line.Speaker;

    /// <summary>The choice the cursor is on.</summary>
    public int Highlight { get; private set; }

    /// <summary>Whether A moves the box on by itself, bringing up the choices, rather than the script.</summary>
    public bool ShowsLineBeforeChoices => Page is { Choices.Count: > 0 } page && !_choicesAlone && page.Choices[0].Speaker == page.Line.Speaker;

    /// <summary>How many ticks the box has been stepped, whether or not it's up.</summary>
    public int Ticks { get; private set; }

    /// <summary>The tick the box last came up or went (<see cref="Ticks"/>).</summary>
    public int ShownFrom { get; private set; }

    /// <summary>The tick its page came up (<see cref="Ticks"/>).</summary>
    public int PageFrom { get; private set; }

    /// <summary>Goes up with every change to what it shows, from 0 before the first page.</summary>
    public int Version { get; private set; }

    /// <summary>Shows a new page, with the cursor on its first choice.</summary>
    public void Show(ScriptPage page)
    {
        if (!Shown)
            (Shown, ShownFrom) = (true, Ticks);
        (Page, Player, _choicesAlone, Highlight, PageFrom) = (page, player(), false, 0, Ticks);
        Version++;
    }

    /// <summary>Brings up the choices under a line that showed alone first.</summary>
    public void ShowChoices()
    {
        if (!ShowsLineBeforeChoices)
            throw new InvalidOperationException("The page has no choices waiting behind its line.");
        (_choicesAlone, Player) = (true, player());
        Version++;
    }

    /// <summary>
    /// Whether A takes one of the page's choices rather than moving the script on: the page has choices and the script
    /// isn't waiting for A, which a random line or an animation with no actor does with only its line up.
    /// </summary>
    public static bool PicksChoice(ScriptRunner runner) => runner.Page is { Choices.Count: > 0 } && runner.Wait != ScriptWait.Player;

    /// <summary>
    /// A on the page the script shows: brings up the choices behind a line that showed alone first, else takes the
    /// cursor's choice (<see cref="PicksChoice"/>) or moves the script on.
    /// </summary>
    /// <param name="runner">The script, showing a page.</param>
    /// <param name="press">What moves the script on, as a mode takes the press: a conversation's or a cut-scene's, which ask the speaker to talk. None runs it as it is.</param>
    public DialogueAccept Accept(ScriptRunner runner, Action<Action>? press = null)
    {
        if (!ShowsLineBeforeChoices)
            return Advance(runner, Highlight, press);
        (press ?? Run)(ShowChoices);
        return DialogueAccept.ShowedChoices;
    }

    /// <summary>
    /// A on a page that has no line to show alone first, as a backdrop's or the help menu's: takes the choice
    /// <paramref name="choice"/> if the page has choices to take (<see cref="PicksChoice"/>), else moves the script on.
    /// </summary>
    /// <param name="choice">Which choice to take: where the cursor is, or for the help menu's B, the last.</param>
    /// <param name="press">As in <see cref="Accept"/>.</param>
    public static DialogueAccept Advance(ScriptRunner runner, int choice, Action<Action>? press = null)
    {
        press ??= Run;
        if (!PicksChoice(runner))
        {
            press(runner.Continue);
            return DialogueAccept.Continued;
        }
        press(() => runner.Choose(choice));
        return DialogueAccept.Chose;
    }

    private static void Run(Action advance) => advance();

    /// <summary>Moves the cursor, which stops at the first and last choice.</summary>
    public void MoveCursor(int by)
    {
        if (Choices.Count == 0)
            return;
        Highlight = Math.Clamp(Highlight + by, 0, Choices.Count - 1);
        Version++;
    }

    /// <summary>Takes the box down. Its menu fades out on the page it showed, and the next <see cref="Show"/> has it fade in from where it is.</summary>
    public void Hide()
    {
        if (Shown)
            (Shown, ShownFrom) = (false, Ticks);
    }

    /// <summary>A 60 Hz tick, which the box's menu fades and pulses by.</summary>
    public void Step() => Ticks++;
}
