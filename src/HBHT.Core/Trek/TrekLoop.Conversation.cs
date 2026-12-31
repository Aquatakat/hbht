using System.Numerics;
using HBHT.Core.Cameras;
using HBHT.Core.Combat;
using HBHT.Core.MapObjects;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

// Running a script in trek: a conversation, a sign, a backdrop or the help menu, the presses that move it on, and its end.
public sealed partial class TrekLoop
{
    /// <summary>The last script a script object asked to start that trek can't run yet, such as a backdrop.</summary>
    private RecordId? _lastScript;
    /// <summary>The main font, which a backdrop's page is laid out in.</summary>
    private TextLayout? _font;

    /// <summary>A conversation's camera: the original's framing, or the enhanced conversation camera (<see cref="Conversation.Direct"/>).</summary>
    public CameraStyle DialogueCamera { get; set; }

    /// <summary>The conversation camera's numbers, or null for its defaults.</summary>
    public DialogueTuning? DialogueTuning { get; set; }

    /// <summary>How many conversations the enhanced camera has directed this session, and the last, whose opening the next doesn't repeat: its variety's history, cosmetic.</summary>
    private int _conversations;
    private DialogueCamera? _lastDirector;

    /// <summary>Whether the HUD is up and steps: not while a conversation or sign shows (<c>diaClass->menu</c>).</summary>
    public bool HudShown => Conversation is null;

    /// <summary>Whether the HUD is to be seen: while it's up, and as it stands under a backdrop's page.</summary>
    public bool HudSeen => HudShown || Conversation is { ShowsBackdrop: true };

    /// <summary>The conversation or sign showing, if any.</summary>
    public Conversation? Conversation { get; private set; }

    /// <summary>
    /// The box a conversation or a sign shows its pages in, and whose cursor its presses move (<see cref="Press"/>): kept
    /// here, and drawn by whoever presents trek, by its menu (docs/systems/menus.md).
    /// </summary>
    public DialogueBox Box { get; }

    /// <summary>
    /// A backdrop's or the help menu's page over the world, from its opening until it has faded out (<c>Backdrop.Start</c>): the
    /// world is held still under it, as under the pause menu, and its presses turn the page (<see cref="Press"/>).
    /// </summary>
    public BackdropPage? Backdrop { get; private set; }

    /// <summary>B in trek: raises or lowers the portraits, but not through a fade, a popup or a conversation (<c>Actor::Move</c>). Whether it did.</summary>
    public bool PressB()
    {
        if (TeleportFade.Fading || CutSceneFade.Fading || Cued is not null || Use.Popup is not null || Conversation is not null)
            return false;
        Hud.PressB();
        return true;
    }

    /// <summary>
    /// A press in trek, to what's up, highest first: a backdrop's page, a map object's popup, a conversation, else trek itself,
    /// where Start opens the pause menu, A uses the map object the player reaches (<c>obj_ref_func</c>) and B raises or lowers
    /// the portraits. Trek's input is dead while it fades into or out of a cut-scene (<see cref="Cued"/>, <see cref="CutSceneFade"/>);
    /// Start waits for a teleport to end, and A for its fade. The session opens the menu (<see cref="PressOutcome.MenuOpened"/>).
    /// </summary>
    /// <param name="frozen">Whether the player and the world stand still, as while the runtime's free camera flies: then A and B do nothing.</param>
    public PressOutcome Press(MenuAction action, bool frozen = false)
    {
        if (Backdrop is { } page)
            return Browse(page, action);
        if (Use.Popup is not null)
            return Use.Press(action) ? PressOutcome.Taken : PressOutcome.Ignored;
        if (Conversation is { } conversation)
            return Converse(conversation, action);
        var dead = Cued is not null || CutSceneFade.Fading;
        switch (action)
        {
            case MenuAction.Start:
                return dead || Teleporting || _using is not null ? PressOutcome.Ignored : PressOutcome.MenuOpened;
            case MenuAction.Accept:
                if (dead || frozen || TeleportFade.Fading || _using is not null)
                    return PressOutcome.Ignored;
                return UseNearest() ? PressOutcome.Used : PressOutcome.Ignored;
            case MenuAction.Back:
                return !frozen && PressB() ? PressOutcome.Taken : PressOutcome.Ignored;
            default:
                return PressOutcome.Ignored;
        }
    }

    /// <summary>
    /// The buttons in a conversation (<c>run_dialougemode_funcs2</c>): A moves it on, bringing up the choices behind a line that
    /// showed alone or taking the cursor's choice (<see cref="DialogueBox.Accept"/>), and up and down move the cursor. Start does
    /// nothing. Nothing reaches it while the script runs or waits.
    /// </summary>
    private PressOutcome Converse(Conversation conversation, MenuAction action)
    {
        var runner = conversation.Runner;
        if (runner.Status != ScriptStatus.Showing || runner.Page is null)
            return PressOutcome.Ignored;
        switch (action)
        {
            case MenuAction.Accept:
                if (Box.Accept(runner, conversation.Press) != DialogueAccept.ShowedChoices)
                    Refresh();
                else
                    _host.ConversationChanged();
                return PressOutcome.Taken;
            case MenuAction.Up or MenuAction.Down:
                Box.MoveCursor(action.Vertical());
                _host.ConversationChanged();
                return PressOutcome.Taken;
            default:
                return PressOutcome.Ignored;
        }
    }

    /// <summary>
    /// The buttons on a backdrop's or the help menu's page: A takes the cursor's choice, or with none moves on, and up and down
    /// move the cursor. In the help menu, B takes the last choice, Exit Help or back, or with none moves on as A does: only a
    /// help script's page gets a B (<c>Dialogue.ShowNode</c>, 0x80047714, by its start mode, 4) and it returns the last row,
    /// else the text, which carries the node's link (<c>Dialogue.OnBHelp</c>, 0x80048354). A page fading out takes nothing.
    /// </summary>
    private PressOutcome Browse(BackdropPage page, MenuAction action)
    {
        if (page.Closing || Conversation?.Runner is not { Status: ScriptStatus.Showing, Page: { } shown } runner)
            return PressOutcome.Ignored;
        var back = action == MenuAction.Back && runner.Script.Mode == ScriptMode.Help;
        if (action == MenuAction.Accept || back)
        {
            DialogueBox.Advance(runner, back ? shown.Choices.Count - 1 : page.Highlight);
            Refresh();
            return PressOutcome.Taken;
        }
        if (action is MenuAction.Up or MenuAction.Down)
        {
            page.MoveCursor(action.Vertical());
            _host.ConversationChanged();
            return PressOutcome.Taken;
        }
        return PressOutcome.Ignored;
    }

    /// <summary>
    /// A tick of the backdrop's page, whatever runs over it: its fade and its cursor's pulse; once it has faded out after its
    /// script ended, it's gone and the game goes on.
    /// </summary>
    public void StepBackdrop()
    {
        if (Backdrop is not { } page)
            return;
        page.Step();
        if (page.Closed)
            Backdrop = null;
    }

    /// <summary>
    /// Brings the conversation up to date after a tick or a press: what a script waits for that trek can't
    /// do (a camera, an actor walking or animating) is taken as done, its page is shown, in the box or on a
    /// backdrop's page (<see cref="Box"/>, <see cref="Backdrop"/>), and an ended conversation ends, a backdrop's page fading out.
    /// </summary>
    public void Refresh()
    {
        if (Conversation is not { } conversation)
            return;
        var runner = conversation.Runner;
        while (runner.Status == ScriptStatus.Waiting && runner.Wait != ScriptWait.Timer)
        {
            _host.Log($"{runner.Script.Id} waits for {runner.Wait}, which a conversation can't show; going on.");
            runner.Resume();
        }
        if (conversation.Ended)
        {
            conversation.End(Wanderers, Camera);
            Conversation = null;
            // The enhanced conversation camera's shots end in a cut back to the view trek had before the talk: a camera
            // object that moves only its aim, left to track him from the last shot's place a unit over his shoulder, spun
            // the view round him as he walked off, and the trek camera takes up again where it was.
            if (conversation.Director is not null && _beforeTalk is var (position, aim))
            {
                Camera.PlaceAt(position);
                Camera.AimAt(aim);
                Camera.Orient();
                Camera.Cut();
            }
            _beforeTalk = null;
            Box.Hide();
            Backdrop?.Close();
            if (conversation.RebuildsTrek)
                Rebuild();
            _host.ConversationChanged();
            var ending = conversation.Runner.Ending!;
            if (ending.Fault is { } fault)
                _host.Warn($"{conversation.Runner.Script.Id}: {fault}");
            var talker = conversation.With is { } with ? (with.Map.Record.ObjectId(with.Party), with.Party) : default((RecordId, PartyObject)?);
            CarryOut(Transition.AfterScript(Game, ending, conversation.Keeper, Here(), talker));
            return;
        }
        if (conversation.ShowsBackdrop)
        {
            // Backdrop.Start: the page opens over the world, in its picture's style, as the script starts; a page still fading out is replaced.
            if (Backdrop is null or { Closing: true })
                Backdrop = new BackdropPage(_font ??= TextLayout.Main(Game.Plugins),
                    BackdropStyle.For(Game.Plugins, runner.Script.Backdrop));
            if (runner is { Status: ScriptStatus.Showing, Page: { } backdropPage })
                Backdrop.Show(backdropPage);
        }
        if (!conversation.ShowsBackdrop && runner is { Status: ScriptStatus.Showing, Page: { } page })
            Box.Show(page);
        else
            Box.Hide();
        _host.ConversationChanged();
    }

    /// <summary>
    /// How a hunter used by A starts its battle (<c>EncounterDat.collisionByte</c>, which <c>IMapObjectHost.Talk</c> writes at
    /// <c>0x80010AA8</c>–<c>0x80010B74</c>): the arenas' convention's <see cref="SpawnRules.Front"/> (1.0's 0) with the player nearer than its
    /// distance d from the party's body to the point d ahead of the body, a cone of 60° either side of its heading on the level; else
    /// <see cref="SpawnRules.Behind"/> (1.0's 1), which turns the enemies away.
    /// </summary>
    public static int TalkByte(SpawnRules spawns, Vector3 party, Vector2 heading, Vector3 player)
    {
        var distance = Vector3.Distance(party, player);
        var ahead = party + Vector3.Normalize(new Vector3(heading.X, 0, heading.Y)) * distance;
        return Vector3.Distance(ahead, player) < distance ? spawns.Front : spawns.Behind;
    }

    /// <summary>
    /// What a talker's cut-scene starts (<c>monsterpary_func</c>): the script from mark 0 staged in the chunk the player stands in, as
    /// 1.0 does; or with the npc's <see cref="NpcObject.MarksFrom"/>, from that script object's marks and on its stage, the port's fix, chosen
    /// by the user, for the cut-scenes 1.0 crashes on that way (docs/systems/scripts.md). What the script remembers is the npc's.
    /// </summary>
    public static CutSceneLaunch TalkerLaunch(PluginSet plugins, ScriptRecord script, NpcObject npc, RecordId npcId, RecordId playerChunk) =>
        npc.MarksFrom is { } stage && ChunkRecord.Find(plugins, stage) is ScriptObject { Stage: { } chunk } staged
            ? new CutSceneLaunch(script, new ScriptStart(staged.Marks, npcId), chunk)
            : new CutSceneLaunch(script, new ScriptStart(0, npcId), playerChunk);

    void IMapObjectHost.StartScript(LoadedMap map, ScriptObject dialogue)
    {
        // One script at a time (dialoug_func).
        if (Conversation is not null)
            return;
        var source = map.Record.ObjectId(dialogue);
        if (Game.Plugins.TryGet<ScriptRecord>(dialogue.Plays) is { Mode: ScriptMode.Sign or ScriptMode.Conversation } box)
        {
            // Script.Start (0x8004ff80) starts any script by its mode: the base game's one conversation here is a library book's.
            Conversation = Conversation.Show(Game, box, new ScriptStart(dialogue.Marks, source), _host, Player, PlayerShows);
            Refresh();
            return;
        }
        if (CutSceneLaunch.Of(Game.Plugins, dialogue, source) is { } launch)
        {
            Cue(launch);
            return;
        }
        if (Game.Plugins.TryGet<ScriptRecord>(dialogue.Plays) is { Mode: ScriptMode.Backdrop or ScriptMode.Help } backdrop)
        {
            ShowBackdrop(backdrop, new ScriptStart(dialogue.Marks, source));
            return;
        }
        // A tangible dialogue asks every tick, so say it once.
        if (_lastScript == dialogue.Plays)
            return;
        _lastScript = dialogue.Plays;
        _host.Transition(new Transition.Say($"{dialogue.Label} would start {dialogue.Plays}."));
    }

    /// <summary>
    /// Shows a backdrop or the help menu (<c>Backdrop.Start</c>, <c>0x80051904</c> in 1.0): its page over the world,
    /// which stops under it as under the pause menu, and trek is rebuilt once it ends (<see cref="Conversation.RebuildsTrek"/>).
    /// One script at a time.
    /// </summary>
    public void ShowBackdrop(ScriptRecord script, ScriptStart? start = null)
    {
        if (Conversation is not null)
            return;
        Conversation = Conversation.Show(Game, script, start ?? new ScriptStart(), _host, Player, PlayerShows);
        Refresh();
    }

    /// <summary>The camera's place and aim as the enhanced conversation camera took it, which it's given back at the end.</summary>
    private (Vector3 Position, Vector3 Aim)? _beforeTalk;

    void IMapObjectHost.Talk(LoadedMap map, PartyObject party)
    {
        if (Conversation is not null || Wanderers.Of(map, party) is not { } wanderer)
            return;
        if (party is not NpcObject npc)
        {
            if (Peaceful)
                return;
            CueBattle(Battle(BattleSource.Encounter, map, party, ambush: false)
                with { Approach = TalkByte(Combat.Battle.SpawnsOf(Game.Plugins.Singleton<CombatRecord>()), wanderer.Body.Sphere.Position,
                    wanderer.Body.Heading, Player.Sphere.Position) });
            return;
        }
        // A talker whose script is a cut-scene stages it in the chunk the player is in, from mark 0 (monsterpary_func), and holds
        // still as trek fades out; or, with a stage (the port's fix, NpcObject.MarksFrom), as that script object stages it.
        if (Game.Plugins.TryGet<ScriptRecord>(npc.Script) is { Mode: ScriptMode.Cutscene } cutscene)
        {
            if ((party.Flags & PartyFlags.Silent) != 0 || Chunks.ChunkAt(Player.Sphere.Position) is not { } chunk)
                return;
            wanderer.Calmed = true;
            wanderer.Body.Held = true;
            Cue(TalkerLaunch(Game.Plugins, cutscene, npc, map.Record.ObjectId(party), chunk.Id));
            Game.Flags.TrySetAndProcess(party.Used?.Flag, true);
            return;
        }
        Conversation = Conversation.TalkTo(Game, wanderer, _host, Player, PlayerShows);
        if (DialogueCamera == CameraStyle.Enhanced && Conversation is not null)
        {
            _beforeTalk = (Camera.Position, Camera.Aim);
            Conversation.Direct(DialogueTuning, _conversations++, _lastDirector?.Opening);
            _lastDirector = Conversation.Director ?? _lastDirector;
        }
        Refresh();
    }
}
