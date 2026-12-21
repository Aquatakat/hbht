using HBHT.Core.Combat;
using HBHT.Core.Flags;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;
using HBHT.Plugins;

namespace HBHT.Core.Scripts;

/// <summary>What a script needs from where it was started (<c>dialoug_func</c>'s arguments).</summary>
/// <param name="Marks">
/// The number the script's marks count from: a script object's <see cref="ScriptObject.Marks"/>, or 0 for a talker. The stage's
/// reference point whose <see cref="ReferencePointObject.Mark"/> is this plus the op's is the one meant.
/// </param>
/// <param name="MapObject">The map object that started it, which remembers skill checks and random lines. None when the engine starts it.</param>
public sealed record ScriptStart(int Marks = 0, RecordId? MapObject = null);

/// <summary>A line of text a script shows, as a line or a choice.</summary>
/// <param name="Node">The node it comes from, which choosing it leaves.</param>
/// <param name="Speaker">Who says it, for the portrait: its node's <see cref="ScriptNode.Speaker"/>.</param>
/// <param name="Text">
/// With <see cref="ScriptRunner.PlayerToken"/> replaced by the first party member's name as it stood
/// when the page was made. A page's line has its leading spaces trimmed, as the original trims
/// them; choices keep theirs.
/// </param>
public sealed record ScriptLine(int Node, RecordId? Speaker, string Text);

/// <summary>
/// What a script shows: a line, and choices under it if it's a menu. When the first choice has the
/// same speaker as the line, a conversation shows the line alone first, then the choices under
/// Alaron's portrait (<c>DialougeClass::Setup</c>); choosing is the same.
/// </summary>
public sealed record ScriptPage(ScriptLine Line, IReadOnlyList<ScriptLine> Choices);

public enum ScriptStatus
{
    /// <summary>A page is up: <see cref="ScriptRunner.Continue"/> or <see cref="ScriptRunner.Choose"/>.</summary>
    Showing,
    /// <summary>Waiting on the runtime, which calls <see cref="ScriptRunner.Resume"/>, or on a timer.</summary>
    Waiting,
    Ended,
}

/// <summary>What a script is waiting for.</summary>
public enum ScriptWait
{
    /// <summary>An actor walking or running (<see cref="MoveCue"/>).</summary>
    Move,
    /// <summary>An animation (<see cref="AnimateCue"/>).</summary>
    Animation,
    /// <summary>A number of ticks, which <see cref="ScriptRunner.Step"/> counts down.</summary>
    Timer,
    /// <summary>The scripted camera finishing its move.</summary>
    Camera,
    /// <summary>
    /// The player pressing A: a random line is showing, or a cut-scene's animation with no actor has the last
    /// line showing again.
    /// </summary>
    Player,
}

public enum ScriptEndKind
{
    Ended,
    /// <summary>The keeper's shop opens.</summary>
    Shop,
    /// <summary>A battle starts (<see cref="ScriptEnding.Battle"/>).</summary>
    Battle,
    /// <summary>The trainer's training opens.</summary>
    Train,
    /// <summary>The party was healed (<see cref="ScriptOp.PartyCampHeal"/>).</summary>
    Camp,
}

/// <summary>
/// Stands in for the game where a script reads or changes it: a tool that walks a script's ways (the playthrough's planner) answers
/// each condition as the way it's exploring has it, and takes each state-changing effect (<see cref="ScriptOps.ChangesState"/>) rather
/// than the game. The runner walks as it always does.
/// </summary>
public interface IScriptProbe
{
    /// <summary>The value of node <paramref name="node"/>'s condition, in place of the game's.</summary>
    int Condition(int node, ScriptOp.Check check);

    /// <summary>Node <paramref name="node"/>'s effect, taken in place of the game; true where it worked.</summary>
    bool Effect(int node, ScriptOp op);
}

/// <summary>How a script ended, for the runtime to carry on from.</summary>
/// <param name="Speaker">
/// The keeper of a shop or the trainer the op names, or else the speaker of the last line shown. In a conversation with
/// someone who wanders, the original has them keep the shop or train instead (<c>set_shopkeep</c>), and for a battle, their party.
/// </param>
/// <param name="HealHours">The hours a camp heal took (<see cref="ScriptOp.PartyCampHeal.Hours"/>), or 0 without one.</param>
/// <param name="Camp">Whether the script is a camp (<see cref="ScriptRecord.Rests"/>), whose hours pass too (<see cref="RestHours"/>).</param>
/// <param name="PartnerJoined">
/// A member joined during a conversation, so the one talking leaves the map rather than going back
/// to wandering (<c>DialougeAddPartyMember</c>).
/// </param>
/// <param name="Fault">
/// Why the script stopped where the original crashes or reads past its nodes. The runner ends it
/// instead, as <see cref="ScriptOp.ScriptEnd"/> would.
/// </param>
/// <param name="Battle">The battle it starts (<c>encounterDat_func</c>), as the script has it, before where it starts is known.</param>
public sealed record ScriptEnding(ScriptEndKind Kind, RecordId? Speaker, BattleSetup? Battle, int HealHours, bool Camp, bool PartnerJoined,
    string? Fault = null)
{
    /// <summary>The hours that pass on the clock as it ends: a camp heal's, and a camp's if it's one.</summary>
    public int RestHours(CampingRecord camping) => HealHours + (Camp ? camping.Hours : 0);
}

/// <summary>
/// Runs a script (Borg13) against the flags and the game state: the original's walk over its nodes
/// (<c>DialogNode.cpp</c>) and the callbacks that carry out its ops (<c>dialogue.cpp</c>), checked
/// against the debug build's machine code. The ops are the plugin's typed ones (docs/systems/scripts.md#the-format).
/// </summary>
/// <remarks>
/// <para>
/// A node is left when the player moves on from it, and leaving runs its effect. Where the walk
/// can go on without the player, as through an If or a line with no text, it does so at once.
/// </para>
/// <para>
/// Where the original crashes (a menu or case with no text, leaving a menu, a thirteenth enemy)
/// or reads past its nodes (a line with no link and no menu to go back to, as node 24 of script
/// 1040 is), the runner ends the script and says why in <see cref="ScriptEnding.Fault"/>.
/// </para>
/// <para>
/// Ops a node can't run where they are (a trigger's own, one this build doesn't know) do nothing; validation reports them. A <c>lua</c> op
/// runs its handler on the game's Lua host (docs/systems/lua.md) and carries out what it asks as the node's own ops; with no host, as for a
/// tool walking a script's ways, it does nothing.
/// </para>
/// </remarks>
public sealed class ScriptRunner
{
    /// <summary>What a script's text says where the first party member's name goes (<c>HBHT.Rom</c>'s <c>DialogueText.Player</c>).</summary>
    public const string PlayerToken = "{player}";

    /// <summary>What a cinematic's caption says where that name goes in capitals.</summary>
    public const string PlayerCapitalsToken = "{PLAYER}";

    /// <summary>A text with the player's name where it says so (<see cref="PlayerToken"/>), and in capitals where it says that (<see cref="PlayerCapitalsToken"/>).</summary>
    public static string Named(string text, string name) =>
        text.Replace(PlayerToken, name, StringComparison.Ordinal).Replace(PlayerCapitalsToken, name.ToUpperInvariant(), StringComparison.Ordinal);

    private const int MaxLines = 9;

    /// <summary>Steps through nodes without the player before the runner gives up on a loop.</summary>
    private const int MaxSteps = 10_000;

    private readonly ScriptRecord _script;
    private readonly FlagNetwork _flags;
    private readonly IScriptWorld _world;
    private readonly IScriptHost _host;
    private readonly IRandom _random;
    private readonly Func<RecordId, ScriptRecord?> _scripts;
    private readonly ScriptStart _start;
    /// <summary>The condition ops and the effect ops that change the game's state, which triggers run too.</summary>
    private readonly ScriptOps _ops;
    /// <summary>The first check of each skill, which is kept for the rest of the script (dialougeInstance's skill levels).</summary>
    private readonly Dictionary<RecordId, int> _checks = [];
    private readonly IScriptProbe? _probe;
    private readonly Lua.LuaHost? _lua;

    // The original's dialougeInstance.
    private readonly bool[] _visited;
    private readonly List<ScriptLine> _lines = new(MaxLines);
    private readonly List<RecordId> _enemies = [];
    /// <summary>The script's actors spawned so far, which actor ops can move (<c>ActorAndID::pPlayer</c>).</summary>
    private readonly HashSet<RecordId> _spawned = [];
    /// <summary>The speaker of the last line shown.</summary>
    private RecordId? _speaker;
    private int _cameraTime = 60;
    private int _approach, _pace;
    /// <summary>The battle's arena, if a <see cref="ScriptOp.BattleArena"/> named one.</summary>
    private RecordId? _battlefield;
    /// <summary>A case's value, when fewer than two of its links matched (<c>unk10e</c>).</summary>
    private int? _pendingCase;
    /// <summary>The menu or case a line with no link goes back to (<c>unk116</c>).</summary>
    private int? _lastMenu;
    /// <summary>The node whose effect is waiting, which is left when it's done (<c>unk110</c>).</summary>
    private int? _waitingNode;
    private ScriptWait? _wait;
    private int _timer;
    /// <summary>What was showing before the last move, which stays up while the script waits for A.</summary>
    private ScriptPage? _previous;
    private bool _partnerJoined;
    private bool _started;

    /// <param name="scripts">Finds another script, for <see cref="ScriptOp.ScriptRandomLine"/>.</param>
    /// <param name="random">The stream skill rolls and random lines draw from.</param>
    /// <param name="randomSkillChecks">While this flag is set, skill checks roll 0–21 (<see cref="StateFlagsRecord.RandomSkillChecks"/>).</param>
    /// <param name="probe">Answers the conditions and takes the state-changing effects in the game's place, for a tool that walks a script's ways.</param>
    /// <param name="lua">Runs the script's <c>lua</c> ops (<see cref="GameState.Lua"/>); without one they do nothing.</param>
    public ScriptRunner(ScriptRecord script, FlagNetwork flags, IScriptWorld world, IScriptHost host, IRandom random,
        Func<RecordId, ScriptRecord?> scripts, ScriptStart? start = null, RecordId? randomSkillChecks = null, IScriptProbe? probe = null,
        Lua.LuaHost? lua = null)
    {
        _probe = probe;
        _lua = probe is null ? lua : null;
        _script = script;
        _flags = flags;
        _world = world;
        _host = host;
        _random = random;
        _scripts = scripts;
        _start = start ?? new ScriptStart();
        _ops = new ScriptOps(flags, world, random, randomSkillChecks, host, _checks, _start.MapObject);
        // Node i at position i; a node a plugin removed leaves its position empty (docs/systems/plugins.md#adding-to-a-conversation).
        _visited = new bool[script.Positions];
    }

    public ScriptRecord Script => _script;

    public ScriptStatus Status => Ending is not null ? ScriptStatus.Ended
        : _wait is null or ScriptWait.Player ? ScriptStatus.Showing
        : ScriptStatus.Waiting;

    /// <summary>What the script is waiting for, if anything.</summary>
    public ScriptWait? Wait => Ending is null ? _wait : null;

    /// <summary>What's on screen while <see cref="Status"/> is <see cref="ScriptStatus.Showing"/>.</summary>
    public ScriptPage? Page
    {
        get
        {
            if (Status != ScriptStatus.Showing)
                return null;
            if (_lines.Count == 0)
                return _wait == ScriptWait.Player ? _previous : null;
            var line = _lines[0];
            return new ScriptPage(line with { Text = line.Text.TrimStart(' ') }, _lines.Skip(1).ToList());
        }
    }

    /// <summary>Set once the script has ended.</summary>
    public ScriptEnding? Ending { get; private set; }

    /// <summary>The speaker of the last line shown: a menu's last choice, a random line's asker.</summary>
    public RecordId? Speaker => _speaker;

    /// <summary>Where it starts from, and the map object that started it.</summary>
    public ScriptStart Origin => _start;

    /// <summary>Whether a node has been taken, which hides it as a choice.</summary>
    public bool Visited(int node) => _visited[node];

    /// <summary>Reaches node 0 and walks on until the script shows something, waits or ends (<c>DialogNode_func</c>).</summary>
    public void Start()
    {
        if (_started)
            throw new InvalidOperationException("The script has already started.");
        _started = true;
        Act(() => Begin(0));
    }

    /// <summary>
    /// Reaches a node as <see cref="Start"/> does node 0, for a tool that plays a script from anywhere in it.
    /// </summary>
    /// <param name="visited">The nodes taken already, whose choices aren't offered again.</param>
    /// <param name="lastMenu">The menu or case that a line with no link goes back to.</param>
    public void StartAt(int node, IEnumerable<int>? visited = null, int? lastMenu = null)
    {
        if (_started)
            throw new InvalidOperationException("The script has already started.");
        _ = Node(node);
        _started = true;
        foreach (var taken in visited ?? [])
            _visited[taken] = true;
        _lastMenu = lastMenu;
        Act(() => Begin(node));
    }

    /// <summary>
    /// Goes on from where another runner is, for a tool whose script has been changed as it played: what was showing is shown as it now reads, or what it was waiting for is waited for still, with the
    /// choices that were taken, the checks made, the enemies gathered and the actors spawned. What was done as the node was reached isn't done again.
    /// </summary>
    /// <param name="was">One that hasn't ended.</param>
    /// <param name="now">Where a node of its script is in this one's, or null for one that's gone.</param>
    /// <returns>Whether the node it was at is still there. Where it isn't, this one hasn't started.</returns>
    public bool GoOnFrom(ScriptRunner was, Func<int, int?> now)
    {
        if (_started)
            throw new InvalidOperationException("The script has already started.");
        if (was.Ending is not null || (was._waitingNode ?? was._lines.FirstOrDefault()?.Node) is not { } at || now(at) is not { } node)
            return false;
        _started = true;
        for (var n = 0; n < was._visited.Length; n++)
        {
            if (was._visited[n] && now(n) is { } taken)
                _visited[taken] = true;
        }
        _lastMenu = was._lastMenu is { } menu ? now(menu) : null;
        foreach (var (skill, value) in was._checks)
            _checks[skill] = value;
        _enemies.AddRange(was._enemies);
        _spawned.UnionWith(was._spawned);
        (_speaker, _cameraTime, _approach, _pace, _battlefield, _partnerJoined) = (was._speaker, was._cameraTime, was._approach, was._pace, was._battlefield, was._partnerJoined);
        if (was._waitingNode is null)
        {
            Act(() => Begin(node, again: true));
            return true;
        }
        ScriptLine Now(ScriptLine line) => line with { Node = now(line.Node) ?? node };
        (_waitingNode, _wait, _timer) = (node, was._wait, was._timer);
        _previous = was._previous is { } page ? new ScriptPage(Now(page.Line), [.. page.Choices.Select(Now)]) : null;
        _lines.AddRange(was._lines.Select(Now));
        return true;
    }

    /// <summary>The menu or case that a line with no link would go back to, or null for none yet.</summary>
    public int? LastMenu => _lastMenu;

    /// <summary>The node whose effect it's waiting on, or null where it isn't waiting.</summary>
    public int? WaitingNode => _waitingNode;

    /// <summary>The player moves on from the line on screen (A). Menus need <see cref="Choose"/>.</summary>
    public void Continue()
    {
        if (Status != ScriptStatus.Showing)
            throw new InvalidOperationException($"The script isn't showing a page ({Status}).");
        if (Page is { Choices.Count: > 0 } && _waitingNode is null)
            throw new InvalidOperationException("The page has choices; choose one.");
        var node = _waitingNode ?? _lines[0].Node;
        Act(() => Advance(node));
    }

    /// <summary>The player takes one of the page's choices.</summary>
    public void Choose(int choice)
    {
        if (Page is not { } page || choice < 0 || choice >= page.Choices.Count)
            throw new ArgumentOutOfRangeException(nameof(choice), $"The page has {Page?.Choices.Count ?? 0} choices.");
        var node = _waitingNode ?? page.Choices[choice].Node;
        Act(() => Advance(node));
    }

    /// <summary>The runtime has finished what the script is waiting for (<c>DialougeClass::m8004f264</c>).</summary>
    public void Resume()
    {
        if (Status != ScriptStatus.Waiting || _waitingNode is not { } node)
            throw new InvalidOperationException($"The script isn't waiting ({Status}).");
        Act(() => Advance(node));
    }

    /// <summary>Counts down a <see cref="ScriptWait.Timer"/> wait, and moves on when it runs out (<c>FUN_80058b30</c>).</summary>
    public void Step(int ticks)
    {
        if (Wait != ScriptWait.Timer)
            return;
        if (ticks < _timer)
        {
            _timer -= ticks;
            return;
        }
        _timer = 0;
        Resume();
    }

    /// <summary>
    /// Ends the script at once, as <see cref="ScriptOp.ScriptEnd"/> does: the debug build's B.
    /// 1.0 has no skip: the decomp's R + A + Z + B isn't in it (<c>cutScene_control_func</c> at
    /// <c>0x80051378</c> only tests B, which does nothing).
    /// </summary>
    public void Skip()
    {
        if (Ending is null)
            End(ScriptEndKind.Ended);
    }

    /// <summary>
    /// Moves the script on (<c>FUN_800b6cb8</c>): clears the page, then does <paramref name="move"/>.
    /// Afterwards the script has to show something, wait or have ended; if not, the original would
    /// be left with nothing on screen.
    /// </summary>
    private void Act(Action move)
    {
        _previous = Page;
        _lines.Clear();
        _wait = null;
        move();
        if (Ending is null && _wait is null && _lines.Count == 0)
            Fault("Nothing to show: the original would be left with no text on screen.");
    }

    private ScriptNode Node(int index) => _script.NodeAt(index) ??
        throw new InvalidDataException($"{_script.Id} has no node {index}.");

    private static IReadOnlyList<int> Links(ScriptNode node) => node.Links ?? [];

    private static int? Link(ScriptNode node, int i) => node.Links is { } links && i < links.Count ? links[i] : null;

    /// <summary>Whether a choice can be offered: not yet taken, or the script lets choices be taken again.</summary>
    private bool Takeable(int node) => !_visited[node] || _script.Mode is ScriptMode.Backdrop or ScriptMode.Help;

    private bool Selects(int node, int value) => Node(node).Selects?.Holds(value) == true;

    private bool Stopped => Ending is not null || _waitingNode is not null;

    /// <summary>
    /// Adds a line under its node's speaker (<c>FUN_800b6b54</c>), the player's name in place of
    /// <see cref="PlayerToken"/>. The original has room for nine.
    /// </summary>
    private void Push(int node, string text)
    {
        if (_lines.Count < MaxLines)
        {
            if (_world.PlayerName is { } name)
                text = Named(text, name);
            _speaker = Node(node).Speaker;
            _lines.Add(new ScriptLine(node, _speaker, text));
        }
    }

    /// <summary>
    /// Shows a line node's text as the page's line. In a conversation, a line whose effect is
    /// <see cref="ScriptOp.ActorAnimate"/> asks its actor, the speaker the box shows, for the request as it shows,
    /// in place of the talk (<see cref="AnimateCue"/>). That's the port's fix: 1.0 animates no one there (<see cref="Effect"/>).
    /// </summary>
    private void Show(int node)
    {
        Push(node, Node(node).Text);
        if (_script.Mode == ScriptMode.Conversation && Node(node).Effect is ScriptOp.ActorAnimate animate)
            _host.Cue(new AnimateCue(animate.Entity, Requests.Number(animate.Request)));
    }

    /// <summary>The start: a node, node 0 in the game, is reached, and shown or walked through (<c>DialogNode_func</c>).</summary>
    /// <param name="again">Whether it was reached already and is only to be shown (<see cref="GoOnFrom"/>).</param>
    private void Begin(int at, bool again = false)
    {
        if (!again)
        {
            _visited[at] = true;
            Setup(at);
        }
        var start = Node(at);
        switch (start.Kind)
        {
            case ScriptNodeKind.Line:
                if (start.Text.Length == 0)
                    Advance(at);
                else if (again)
                    Push(at, start.Text);
                else
                    Show(at);
                break;
            case ScriptNodeKind.If:
                if (Branch(at) is { } through)
                    Advance(through);
                break;
            case ScriptNodeKind.Case:
                _lastMenu = at;
                ShowCase(at, setUp: true, again);
                break;
            case ScriptNodeKind.Menu:
                _lastMenu = at;
                ShowMenu(at, setUp: true, again);
                break;
        }
    }

    /// <summary>
    /// Reaches a node that the walk has come to, and shows it. False where it says nothing, to be walked through. A test, or a case with one match, that goes to a menu or a case is a mod's alone: no
    /// base script has one, and 1.0 shows only its text there and crashes as that's left. Here it's as a line that goes to one.
    /// </summary>
    private bool Reach(int node)
    {
        switch (Node(node).Kind)
        {
            case ScriptNodeKind.Menu:
                _lastMenu = node;
                ShowMenu(node, setUp: false);
                return true;
            case ScriptNodeKind.Case:
                _lastMenu = node;
                ShowCase(node, setUp: false);
                return true;
        }
        Setup(node);
        if (Node(node).Text.Length == 0)
            return false;
        Show(node);
        return true;
    }

    /// <summary>
    /// Leaves a node and walks on until something shows, the script waits, or it ends
    /// (<c>dialogNode_func_2</c>). The original recurses where this loops.
    /// </summary>
    private void Advance(int node)
    {
        for (var steps = 0; ; steps++)
        {
            if (steps == MaxSteps)
            {
                Fault($"Walked {MaxSteps} nodes without showing anything, from node {node}.");
                return;
            }
            if (Leave(node))
                return;
            _visited[node] = true;

            if (_pendingCase is { } value)
            {
                int? next = null;
                foreach (var link in Links(Node(node)))
                {
                    if (Selects(link, value) && Takeable(link))
                    {
                        next = link;
                        break;
                    }
                }
                if (next is { } chosen)
                {
                    _pendingCase = null;
                    if (Reach(chosen))
                        return;
                    node = chosen;
                    continue;
                }
            }

            var current = Node(node);
            switch (current.Kind)
            {
                case ScriptNodeKind.If:
                    if (Branch(node) is { } through)
                    {
                        node = through;
                        continue;
                    }
                    return;
                case ScriptNodeKind.Line:
                    if ((Link(current, 0) ?? _lastMenu) is not { } next)
                    {
                        Fault($"Node {node} has no link and there's no menu to go back to: the original reads past the script's nodes.");
                        return;
                    }
                    if (Reach(next))
                        return;
                    node = next;
                    continue;
                default:
                    Fault($"Node {node} is a {current.Kind}, which can't be left: the original crashes (\"Invalid node to evaluate\").");
                    return;
            }
        }
    }

    /// <summary>
    /// Runs a node's effect as it's left, unless it's the node that was waiting, whose effect has
    /// run (<c>FUN_800b59b8</c>). True when the walk stops here: the effect waits, or the script has ended.
    /// </summary>
    private bool Leave(int node)
    {
        if (_waitingNode is null)
        {
            Effect(node);
            if (_waitingNode is not null)
                return true;
        }
        else
        {
            _waitingNode = null;
        }
        return Ending is not null;
    }

    /// <summary>
    /// An If: exactly 1 takes the first link, anything else the second. The target is reached
    /// (<see cref="Reach"/>), and returned where it says nothing, to walk through.
    /// </summary>
    private int? Branch(int node)
    {
        var next = Link(Node(node), Condition(node) == 1 ? 0 : 1);
        if (next is not { } target)
        {
            Fault($"If node {node} has no link to take.");
            return null;
        }
        return Reach(target) ? null : target;
    }

    /// <summary>Shows a menu's text and the choices not yet taken, each reached as it's added.</summary>
    /// <param name="setUp">Whether its setup has run.</param>
    /// <param name="again">Whether its effect and its choices' setup have too (<see cref="GoOnFrom"/>).</param>
    private void ShowMenu(int node, bool setUp, bool again = false)
    {
        var menu = Node(node);
        if (menu.Text.Length == 0)
        {
            Fault($"Menu node {node} has no text: the original crashes (\"Need text in top node of Tree\").");
            return;
        }
        if (!setUp)
            Setup(node);
        if (!again)
            Effect(node);
        if (Stopped)
            return;
        Push(node, menu.Text);
        foreach (var link in Links(menu))
        {
            if (Takeable(link))
            {
                if (!again)
                    Setup(link);
                Push(link, Node(link).Text);
            }
        }
    }

    /// <summary>
    /// Shows a case's text and evaluates it. With two or more matching links, those not yet taken
    /// are offered; otherwise the value waits for the player to move on, and the match is taken then.
    /// </summary>
    /// <param name="setUp">As in <see cref="ShowMenu"/>, and so is <paramref name="again"/>.</param>
    private void ShowCase(int node, bool setUp, bool again = false)
    {
        var @case = Node(node);
        if (@case.Text.Length == 0)
        {
            Fault($"Case node {node} has no text: the original crashes (\"Need text in top node of Case\").");
            return;
        }
        if (!setUp)
            Setup(node);
        if (!again)
            Effect(node);
        if (Stopped)
            return;
        Push(node, @case.Text);
        var value = Condition(node);
        // The match count ignores whether a link has been taken.
        if (Links(@case).Count(l => Selects(l, value)) < 2)
        {
            _pendingCase = value;
            return;
        }
        foreach (var link in Links(@case))
        {
            if (Selects(link, value) && Takeable(link))
            {
                if (!again)
                    Setup(link);
                Push(link, Node(link).Text);
            }
        }
    }

    /// <summary>
    /// Runs a node's setup ops as it's reached (<c>Dialoug_commands</c>), in order. 1.0 runs the ones that set something up
    /// for later (the camera's time, the battle's enemies and bytes, the choices reset) in a pass before the cameras and
    /// actors, and the importer writes them first.
    /// </summary>
    private void Setup(int node)
    {
        if (Node(node).Setup is not { } ops)
            return;
        foreach (var op in ops)
        {
            switch (op)
            {
                case ScriptOp.CameraTime time:
                    _cameraTime = time.Ticks;
                    break;
                case ScriptOp.BattleAddEnemy enemy:
                    if (_enemies.Count == Combat.Battle.MaxEnemies)
                    {
                        Fault($"Node {node} adds a thirteenth enemy: the original crashes (\"Too many monsters\").");
                        return;
                    }
                    _enemies.Add(enemy.Entity);
                    break;
                case ScriptOp.BattleApproach approach:
                    _approach = approach.Approach & 0xFF;
                    break;
                case ScriptOp.BattleArena arena:
                    _battlefield = arena.Arena;
                    break;
                case ScriptOp.BattlePace pace:
                    _pace = pace.Pace & 0xFF;
                    break;
                case ScriptOp.ScriptResetChoices:
                    Array.Clear(_visited);
                    break;
                case ScriptOp.CameraCutTo cut:
                    _host.Cue(new CameraCue(CameraShot.CutTo, Mark(cut.Mark), cut.Entity, 1));
                    break;
                case ScriptOp.CameraLookAt look:
                    _host.Cue(new CameraCue(CameraShot.LookAt, Mark(look.Mark), look.Entity, 1));
                    break;
                case ScriptOp.CameraTurnTo turn:
                    _host.Cue(new CameraCue(CameraShot.TurnTo, Mark(turn.Mark), turn.Entity, turn.Ticks ?? _cameraTime, turn.Steady));
                    break;
                case ScriptOp.CameraMoveTo move:
                    _host.Cue(new CameraCue(CameraShot.MoveTo, Mark(move.Mark), move.Entity, move.Ticks ?? _cameraTime));
                    break;
                case ScriptOp.CameraFollow follow:
                    _host.Cue(new CameraCue(CameraShot.Follow, null, follow.Entity, _cameraTime));
                    break;
                case ScriptOp.ActorFace face:
                    _host.Cue(new FaceCue(face.Entity, Mark(face.Mark)));
                    break;
                case ScriptOp.ActorSpawn spawn:
                    if (IsActor(spawn.Entity))
                        _spawned.Add(spawn.Entity);
                    _host.Cue(new SpawnCue(spawn.Entity, Mark(spawn.Mark)));
                    break;
                case ScriptOp.Lua lua:
                    RunLua(lua, OpUse.Setup, node);
                    break;
            }
        }
    }

    /// <summary>A mark of the stage: the script's, counted from the number it was started with.</summary>
    private int Mark(int mark) => (mark + _start.Marks) & 0xFFFF;

    private int? Mark(int? mark) => mark is { } m ? Mark(m) : null;

    /// <summary>
    /// Evaluates a node's condition, or 0 if it has none (<c>DialogEvalCallback</c>, <see cref="ScriptOps.Condition"/>):
    /// a skill check's first result is kept for the rest of the script, and the map object that started it remembers it.
    /// </summary>
    private int Condition(int node) => Node(node).Condition switch
    {
        ScriptOp.Check check when _probe is not null => _probe.Condition(node, check),
        ScriptOp.Lua lua => RunLua(lua, OpUse.Condition, node),
        ScriptOp.Check check => _ops.Condition(check),
        _ => 0,
    };

    /// <summary>
    /// Runs a <c>lua</c> op's handler (docs/systems/lua.md) and carries out the ops it asked for as the node's own, in order: here only those
    /// that change the game's state can be asked for. Its value, as a condition.
    /// </summary>
    private int RunLua(ScriptOp.Lua lua, OpUse place, int node)
    {
        if (_lua is null)
            return 0;
        var result = _lua.Run(lua, new Lua.LuaCall(place, Script: _script.Id, Node: node), _world);
        foreach (var op in result.Ops)
        {
            if (ScriptOps.ChangesState(op) && _ops.Effect(op) && op is ScriptOp.PartyAddMember && _script.Mode == ScriptMode.Conversation)
                _partnerJoined = true;
        }
        return result.Value;
    }

    /// <summary>
    /// Runs a node's effect (<c>dialoug_func_c_check</c> and <c>DialogCallbackC</c>). Ops that take time mark the node as
    /// waiting, unless they say not to wait; ops that end the script end it.
    /// </summary>
    private void Effect(int node)
    {
        if (Node(node).Effect is not { } op)
            return;
        if (ScriptOps.ChangesState(op))
        {
            // A member joining a conversation leaves the map with the party.
            if ((_probe is not null ? _probe.Effect(node, op) : _ops.Effect(op)) && op is ScriptOp.PartyAddMember && _script.Mode == ScriptMode.Conversation)
                _partnerJoined = true;
            return;
        }
        switch (op)
        {
            case ScriptOp.Lua lua:
                RunLua(lua, OpUse.Effect, node);
                break;
            case ScriptOp.ScriptEnd:
                End(ScriptEndKind.Ended);
                break;
            case ScriptOp.ScreenDip:
                _host.Cue(new FadeOutCue());
                break;
            case ScriptOp.ActorWalkTo walk:
                if (!walk.Continues)
                    WaitOn(node, ScriptWait.Move);
                _host.Cue(new MoveCue(walk.Entity, Mark(walk.Mark), Run: false));
                break;
            case ScriptOp.ActorRunTo run:
                if (!run.Continues)
                    WaitOn(node, ScriptWait.Move);
                _host.Cue(new MoveCue(run.Entity, Mark(run.Mark), Run: true));
                break;
            case ScriptOp.ActorAnimate animate:
                // In a conversation the original looks the actor up from the page it has just cleared (FUN_800591e4), so
                // no one animates, and it waits for A with the line showing again. The port's fix plays it as the line
                // shows instead (Show), and leaves nothing to wait for. A line that says nothing, which no base conversation
                // animates, plays it as it's walked through, for what's shown next. Other scripts only animate actors
                // they've spawned (FUN_80059ae8).
                if (_script.Mode == ScriptMode.Conversation)
                {
                    if (Node(node) is { Kind: ScriptNodeKind.Line, Text.Length: 0 })
                        _host.Cue(new AnimateCue(animate.Entity, Requests.Number(animate.Request)));
                    break;
                }
                var actor = _spawned.Contains(animate.Entity) ? animate.Entity : (RecordId?)null;
                if (!animate.Continues)
                    WaitOn(node, actor is null ? ScriptWait.Player : ScriptWait.Animation);
                _host.Cue(new AnimateCue(actor, Requests.Number(animate.Request)));
                break;
            case ScriptOp.SoundPlay sound:
                _host.Cue(new SoundCue(ScriptSound.Named, sound.Sound));
                break;
            case ScriptOp.ShopOpen shop:
                End(ScriptEndKind.Shop, keeper: shop.Keeper);
                break;
            case ScriptOp.BattleStart:
                End(ScriptEndKind.Battle);
                break;
            case ScriptOp.TrainingOpen training:
                End(ScriptEndKind.Train, keeper: training.Trainer);
                break;
            case ScriptOp.ScriptRandomLine random:
                WaitOn(node, ScriptWait.Player);
                RandomLine(node, random);
                break;
            case ScriptOp.ActorHold hold:
                _host.Cue(new HoldCue(hold.Entity, hold.Item));
                break;
            case ScriptOp.ActorPutAway putAway:
                _host.Cue(new HoldCue(putAway.Entity, null));
                break;
            case ScriptOp.PartyCampHeal heal:
                _world.CampHeal(heal.Heal, heal.Hours);
                End(ScriptEndKind.Camp, hours: heal.Hours);
                break;
            case ScriptOp.ScriptWait wait:
                WaitOn(node, ScriptWait.Timer);
                _timer = wait.Ticks;
                break;
            case ScriptOp.CameraWait:
                WaitOn(node, ScriptWait.Camera);
                break;
        }
    }

    private void WaitOn(int node, ScriptWait wait)
    {
        _waitingNode = node;
        _wait = wait;
    }

    private bool IsActor(RecordId entity) => _script.Entities?.Contains(entity) == true;

    /// <summary>
    /// Shows a line of another script, chosen by a roll of 0–100 that the map object remembers
    /// (<c>FUN_800b6e4c</c>). The roll picks among the script's nodes, its first counted
    /// <see cref="ScriptOp.ScriptRandomLine.FirstLineWeight"/> times: 1.0 counts an empty node a script ends with, and shows
    /// node 0's text for it. The line shows under the asking node's speaker, and the node waits for the player.
    /// </summary>
    private void RandomLine(int node, ScriptOp.ScriptRandomLine op)
    {
        if (_scripts(op.Script) is not { } other)
        {
            Fault($"Node {node} shows a random line of {op.Script}, which isn't loaded.");
            return;
        }
        var roll = _random.Range(0, 100);
        if (_start.MapObject is { } source)
        {
            var memory = new Memory(source, MemoryKind.RandomLine);
            if (_world.TryRecall(memory, out var recalled))
                roll = recalled;
            else
                _world.Remember(memory, roll);
        }
        if (other.Nodes.Count == 0)
            return;
        var count = other.Nodes.Count + Math.Max(op.FirstLineWeight ?? 1, 1) - 1;
        var fraction = roll / 100f;
        var index = fraction == 1f ? count - 1 : (byte)(int)(fraction / (1f / count));
        _lines.Clear();
        // Pushed as the asking node's line, so under its speaker.
        Push(node, other.Nodes[index < other.Nodes.Count ? index : 0].Text);
    }

    /// <summary>
    /// Ends the script (<c>DialogCallbackC</c>'s ends, then the mode's end, such as
    /// <c>FUN_80059c70</c>): cut-scenes, backdrops and the help menu set their done flag.
    /// </summary>
    /// <param name="keeper">Who keeps the shop or trains, by the op.</param>
    /// <param name="hours">How long a camp heal took.</param>
    private void End(ScriptEndKind kind, string? fault = null, RecordId? keeper = null, int hours = 0)
    {
        if (Ending is not null)
            return;
        BattleSetup? battle = null;
        if (kind == ScriptEndKind.Battle)
        {
            battle = BattleSetup.Scripted(_enemies, _battlefield, _approach, _pace,
                _script.Mode == ScriptMode.Cutscene, _script.Won, _script.BattleRules);
        }
        Ending = new ScriptEnding(kind, keeper ?? _speaker, battle, hours, _script.Rests, _partnerJoined, fault);
        _waitingNode = null;
        _wait = null;
        if (_script.Done is { } done)
            _flags.TrySet(done, true);
    }

    private void Fault(string why) => End(ScriptEndKind.Ended, why);
}
