using HBHT.Core.Actors;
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
/// <param name="About">Whom the script is about (<see cref="Who.Subject"/>), for a tool that plays by itself one that others run. No one in the game.</param>
/// <param name="IsCalled">Whether it's such a script, which ends where it would go back to the one that runs it rather than being at fault there.</param>
public sealed record ScriptStart(int Marks = 0, RecordId? MapObject = null, RecordId? About = null, bool IsCalled = false);

/// <summary>A line of text a script shows, as a line or a choice.</summary>
/// <param name="Node">The node it comes from, which choosing it leaves.</param>
/// <param name="Speaker">Who says it, for the portrait: its node's <see cref="ScriptNode.Speaker"/>, or who has the place that names.</param>
/// <param name="Text">
/// With <see cref="ScriptRunner.PlayerToken"/> replaced by the first party member's name as it stood
/// when the page was made. A page's line has its leading spaces trimmed, as the original trims
/// them; choices keep theirs.
/// </param>
public sealed record ScriptLine(int Node, RecordId? Speaker, string Text)
{
    /// <summary>The script its <see cref="Node"/> is of, where that's one the runner's script runs (<see cref="ScriptOp.ScriptCall"/>), or null where it's the runner's own.</summary>
    public RecordId? Called { get; init; }
}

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
    /// <summary>A side track, or a signal (<see cref="ScriptOp.TrackWait"/>), which the runner itself sees to.</summary>
    Track,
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
    /// <summary>The value of a condition of node <paramref name="node"/> of <paramref name="script"/>, in place of the game's, with entities where it names places.</summary>
    /// <param name="script">The runner's script, or one it runs.</param>
    int Condition(ScriptRecord script, int node, ScriptOp.Check check);

    /// <summary>Node <paramref name="node"/>'s effect, taken in place of the game; true where it worked.</summary>
    bool Effect(int node, ScriptOp op);
}

/// <summary>A node a script has come to, for a tool that follows it (<see cref="ScriptRunner.Reached"/>).</summary>
/// <param name="Track">The side track that has, or null for the script itself.</param>
/// <param name="Script">The script the node is of: the runner's, or one it runs.</param>
/// <param name="Marks">What that script's marks count from.</param>
/// <param name="IsOffered">Whether it's only shown among a menu's or a case's choices. One that's then taken is reached.</param>
/// <param name="Cast">Who has the places it names someone by.</param>
public readonly record struct NodeReached(ScriptTrack? Track, RecordId Script, int Node, int Marks, bool IsOffered, ScriptCast Cast);

/// <summary>Something a script asks of the game, for a tool that answers in its place (<see cref="ScriptRunner.Answers"/>).</summary>
/// <param name="Script">The script the node is of.</param>
/// <param name="Ran">For what stops a call (<see cref="ScriptOp.ScriptCall.StopWhen"/>), how many of its scripts have been run by then; null for a node's condition.</param>
/// <param name="Op">What's asked, as it's written.</param>
/// <param name="Value">What the game says.</param>
public readonly record struct ScriptAsked(RecordId Script, int Node, int? Ran, ScriptOp Op, int Value);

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
/// <para>
/// A script can run others (<see cref="ScriptOp.ScriptCall"/>, docs/systems/scripts.md#calling-a-script), each in a <see cref="ScriptFrame"/> of its own over the one that called it, and names
/// those in the party by their places as they were when it started (<see cref="ScriptCast"/>).
/// </para>
/// <para>
/// A cut-scene can have parts of itself, or others, run beside it (<see cref="ScriptOp.TrackStart"/>, docs/systems/scripts.md#tracks), each a <see cref="ScriptTrack"/> with a runner of its own that walks
/// as this one does and shares what the scene has gathered. They move in the order they were started, after the script itself, and whatever moves one sees to those that wait for it before it's done.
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

    /// <summary>How many scripts can be in one another, the first among them: far more than any needs, so one that runs itself comes to it.</summary>
    public const int MaxFrames = 16;

    /// <summary>How many side tracks can run at once.</summary>
    public const int MaxTracks = 8;

    /// <summary>The longest the script itself waits for a side track or a signal, in ticks: two minutes, with nothing for the player to do.</summary>
    public const int MaxTrackWait = 7200;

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
    private readonly Dictionary<RecordId, int> _checks;
    private readonly IScriptProbe? _probe;
    private readonly Lua.LuaHost? _lua;

    /// <summary>The script's own frame, and over it those of the scripts being run, the last of them playing.</summary>
    private readonly List<ScriptFrame> _frames = [];
    /// <summary>A step into a script that's called, or out of one, which the walk takes next (<see cref="Walk"/>).</summary>
    private Turn _turn;
    /// <summary>The nodes walked since the player, or the runtime, last moved the script on.</summary>
    private int _steps;

    private enum Turn { None, Call, Return }

    // The original's dialougeInstance.
    private readonly List<ScriptLine> _lines = new(MaxLines);
    private readonly List<RecordId> _enemies = [];
    /// <summary>The script's actors spawned so far, which actor ops can move (<c>ActorAndID::pPlayer</c>).</summary>
    private readonly HashSet<RecordId> _spawned;
    /// <summary>The speaker of the last line shown.</summary>
    private RecordId? _speaker;
    private int _cameraTime = 60;
    private int _approach, _pace;
    /// <summary>The battle's arena, if a <see cref="ScriptOp.BattleArena"/> named one.</summary>
    private RecordId? _battlefield;
    /// <summary>The node whose effect is waiting, which is left when it's done (<c>unk110</c>).</summary>
    private int? _waitingNode;
    private ScriptWait? _wait;
    private int _timer;
    /// <summary>What was showing before the last move, which stays up while the script waits for A.</summary>
    private ScriptPage? _previous;
    private bool _partnerJoined;
    private bool _started;

    // ---- Side tracks. A track's runner has the script's for its main, which has them all.
    private readonly ScriptRunner? _main;
    private readonly ScriptTrack? _track;
    private readonly List<ScriptTrack> _tracks = [];
    /// <summary>The latest track of each name, done or not.</summary>
    private readonly Dictionary<string, ScriptTrack> _named = [];
    private readonly HashSet<string> _signals = [];
    private readonly List<string> _problems = [];
    /// <summary>What a <see cref="ScriptWait.Track"/> is for: a signal, or a track with the rounds it had made; with neither, for nothing any more.</summary>
    private (string? Signal, ScriptTrack? Track, int Rounds) _awaits;
    private int _awaited;
    /// <summary>How many times the walk has been moved on.</summary>
    private int _moves;

    /// <param name="scripts">Finds another script, for <see cref="ScriptOp.ScriptRandomLine"/> and <see cref="ScriptOp.ScriptCall"/>.</param>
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
        (_checks, _spawned) = ([], []);
        _ops = new ScriptOps(flags, world, random, randomSkillChecks, host, _checks, _start.MapObject);
        _frames.Add(new ScriptFrame(script, ScriptCast.Of(world, _start.About), _start.Marks));
    }

    /// <summary>A side track's walk, over what the script has gathered. Its camera's time starts as it is where the track was started, and is its own.</summary>
    private ScriptRunner(ScriptRunner main, ScriptTrack track, ScriptFrame frame, int cameraTime)
    {
        (_main, _track) = (main, track);
        (_script, _flags, _world, _random, _scripts, _start, _ops, _lua) = (main._script, main._flags, main._world, main._random, main._scripts, main._start, main._ops, main._lua);
        (_checks, _spawned, _cameraTime) = (main._checks, main._spawned, cameraTime);
        _host = new Beside(main._host, track);
        _frames.Add(frame);
    }

    private sealed class Beside(IScriptHost host, ScriptTrack track) : IScriptHost
    {
        public void Cue(ScriptCue cue) => host.Cue(cue with { Track = track });
    }

    /// <summary>The script it was made for, whatever others that runs.</summary>
    public ScriptRecord Script => _script;

    /// <summary>The script that's playing: <see cref="Script"/>, or one it runs.</summary>
    public ScriptRecord Playing => Now.Script;

    /// <summary>The scripts it's in: its own first, then each that the one before runs, the last of them playing.</summary>
    public IReadOnlyList<ScriptFrame> Frames => _frames;

    private ScriptFrame Now => _frames[^1];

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

    /// <summary>The side tracks that are running, in the order they were started.</summary>
    public IReadOnlyList<ScriptTrack> Tracks => _tracks;

    /// <summary>Hears of each node as it's come to, a side track's too, before what it sets up is done, for a tool that says where a script has got to.</summary>
    public Action<NodeReached>? Reached { get; set; }

    /// <summary>
    /// Has the last word on a node's condition, and on what stops a call, for a tool that leads a script somewhere: given what's asked and what the game says to it, what it comes to.
    /// </summary>
    public Func<ScriptAsked, int>? Answers { get; set; }

    private void Tell(int node, bool isOffered = false) => (_main ?? this).Reached?.Invoke(new NodeReached(_track, Playing.Id, node, Now.Marks, isOffered, Now.Cast));

    /// <summary>What went wrong beside the script, which went on without it.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Whether a node of the script's own has been taken, which hides it as a choice.</summary>
    public bool Visited(int node) => _frames[0].Visited(node);

    /// <summary>Reaches node 0 and walks on until the script shows something, waits or ends (<c>DialogNode_func</c>).</summary>
    public void Start()
    {
        if (_started)
            throw new InvalidOperationException("The script has already started.");
        _started = true;
        Act(() => Walk(Begin(0)));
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
            Now.Visit(taken);
        Now.LastMenu = lastMenu;
        Act(() => Walk(Begin(node)));
    }

    /// <summary>
    /// Goes on from where another runner is, for a tool whose script has been changed as it played: what was showing is shown as it now reads, or what it was waiting for is waited for still, with the
    /// choices that were taken, the checks made, the enemies gathered, the actors spawned and the party's places as they were. What was done as the node was reached isn't done again. A script
    /// that it was running goes on where it was, unless that has changed as well.
    /// </summary>
    /// <param name="was">One that hasn't ended.</param>
    /// <param name="now">Where a node of its script is in this one's, or null for one that's gone.</param>
    /// <returns>Whether the node it was at is still there. Where it isn't, this one hasn't started.</returns>
    public bool GoOnFrom(ScriptRunner was, Func<int, int?> now)
    {
        if (_started)
            throw new InvalidOperationException("The script has already started.");
        if (was.Ending is not null || (was._waitingNode ?? was._lines.FirstOrDefault()?.Node) is not { } at)
            return false;
        var frames = new List<ScriptFrame>();
        foreach (var from in was._frames)
        {
            var isOwn = frames.Count == 0;
            // Only the script's own nodes are known to have moved.
            if ((isOwn ? _script : _scripts(from.Script.Id)) is not { } script || !isOwn && script.Positions != from.Script.Positions)
                return false;
            var calling = from.Calling is { } calls ? Place(calls, isOwn) : null;
            if (from.Calling is not null && calling is null)
                return false;
            var frame = new ScriptFrame(script, from.Cast, from.Marks) { Calling = calling };
            frame.GoOnFrom(from, n => Place(n, isOwn));
            frames.Add(frame);
        }
        if (Place(at, frames.Count == 1) is not { } node)
            return false;
        _started = true;
        _frames.Clear();
        _frames.AddRange(frames);
        foreach (var (skill, value) in was._checks)
            _checks[skill] = value;
        _enemies.AddRange(was._enemies);
        _spawned.UnionWith(was._spawned);
        (_speaker, _cameraTime, _approach, _pace, _battlefield, _partnerJoined) = (was._speaker, was._cameraTime, was._approach, was._pace, was._battlefield, was._partnerJoined);
        // Side tracks go no further, and nothing waits for them.
        _signals.UnionWith(was._signals);
        if (was._waitingNode is null)
        {
            Act(() => Walk(Begin(node, again: true)));
            return true;
        }
        (_waitingNode, _wait, _timer) = (node, was._wait, was._timer);
        _previous = was._previous is { } page ? new ScriptPage(Moved(page.Line), [.. page.Choices.Select(Moved)]) : null;
        _lines.AddRange(was._lines.Select(Moved));
        return true;

        int? Place(int n, bool isOwn) => isOwn ? now(n) : n;
        ScriptLine Moved(ScriptLine line) => line with { Node = Place(line.Node, line.Called is null) ?? node };
    }

    /// <summary>The menu or case that a line with no link would go back to, in the script that's playing, or null for none yet.</summary>
    public int? LastMenu => Now.LastMenu;

    /// <summary>The node of the script that's playing whose effect it's waiting on, or null where it isn't waiting.</summary>
    public int? WaitingNode => _waitingNode;

    /// <summary>The player moves on from the line on screen (A). Menus need <see cref="Choose"/>.</summary>
    public void Continue()
    {
        if (Status != ScriptStatus.Showing)
            throw new InvalidOperationException($"The script isn't showing a page ({Status}).");
        if (Page is { Choices.Count: > 0 } && _waitingNode is null)
            throw new InvalidOperationException("The page has choices; choose one.");
        var node = _waitingNode ?? _lines[0].Node;
        Act(() => Walk(node));
    }

    /// <summary>The player takes one of the page's choices.</summary>
    public void Choose(int choice)
    {
        if (Page is not { } page || choice < 0 || choice >= page.Choices.Count)
            throw new ArgumentOutOfRangeException(nameof(choice), $"The page has {Page?.Choices.Count ?? 0} choices.");
        var node = _waitingNode ?? page.Choices[choice].Node;
        if (_waitingNode is null)
            Tell(node);
        Act(() => Walk(node));
    }

    /// <summary>The runtime has finished what the script is waiting for (<c>DialougeClass::m8004f264</c>).</summary>
    public void Resume()
    {
        if (Status != ScriptStatus.Waiting || _waitingNode is not { } node)
            throw new InvalidOperationException($"The script isn't waiting ({Status}).");
        Act(() => Walk(node));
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
    /// Ends the script at once, with whatever others it's running, as <see cref="ScriptOp.ScriptEnd"/> does: the debug build's B.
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
        var script = _main ?? this;
        script._steps = 0;
        MoveOn(move);
        script.SeeToTracks();
    }

    private void MoveOn(Action move)
    {
        _moves++;
        _previous = Page;
        _lines.Clear();
        _wait = null;
        move();
        if (Ending is null && _wait is null && _lines.Count == 0)
            Fault("Nothing to show: the original would be left with no text on screen.");
    }

    /// <summary>A node of the script that's playing.</summary>
    private ScriptNode Node(int index) => Playing.NodeAt(index) ??
        throw new InvalidDataException($"{Playing.Id} has no node {index}.");

    private static IReadOnlyList<int> Links(ScriptNode node) => node.Links ?? [];

    private static int? Link(ScriptNode node, int i) => node.Links is { } links && i < links.Count ? links[i] : null;

    /// <summary>Whether a choice can be taken: not yet, or the script lets choices be taken again.</summary>
    private bool Takeable(int node) => !Now.Visited(node) || _script.Mode is ScriptMode.Backdrop or ScriptMode.Help;

    /// <summary>The links of a case that a value selects, taken or not. One whose line is no one's (<see cref="IsUnsaid"/>) isn't among them unless there's no other.</summary>
    private List<int> Selected(ScriptNode @case, int value)
    {
        var all = Links(@case).Where(l => Node(l).Selects?.Holds(value) == true).ToList();
        return all.Exists(l => !IsUnsaid(l)) ? all.FindAll(l => !IsUnsaid(l)) : all;
    }

    private bool Stopped => Ending is not null || _waitingNode is not null || _turn != Turn.None;

    /// <summary>Whether a node's line isn't said, as whoever says it, or someone it names, is a place that no one has (<see cref="Who"/>).</summary>
    private bool IsUnsaid(int node) => Node(node) is var n && (n.Speaker is { } speaker && Now.Cast.At(speaker) is null || Now.Cast.NamesNoOne(n.Text));

    /// <summary>What a line says: nothing where no one's there to say it, or to be named in it.</summary>
    private string Says(int node) => Node(node).Text is { Length: > 0 } text && !IsUnsaid(node) ? text : "";

    /// <summary>
    /// Adds a line under its node's speaker (<c>FUN_800b6b54</c>), the player's name in place of
    /// <see cref="PlayerToken"/> and others' where it says so (<see cref="Who.Tokens"/>). The original has room for nine.
    /// </summary>
    private void Push(int node, string text)
    {
        if (_lines.Count < MaxLines)
        {
            if (_world.PlayerName is { } name)
                text = Named(text, name);
            _speaker = Node(node).Speaker is { } speaker ? Now.Cast.At(speaker) : null;
            _lines.Add(new ScriptLine(node, _speaker, Now.Cast.Named(text)) { Called = _frames.Count > 1 ? Playing.Id : null });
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
        if (_script.Mode == ScriptMode.Conversation && Node(node).Effect?.With(Now.Cast.Places) is ScriptOp.ActorAnimate animate)
            _host.Cue(new AnimateCue(animate.Entity, Requests.Number(animate.Request)));
    }

    /// <summary>The start: a node, node 0 in the game, is reached, and shown or walked through (<c>DialogNode_func</c>).</summary>
    /// <param name="again">Whether it was reached already and is only to be shown (<see cref="GoOnFrom"/>).</param>
    /// <returns>The node to walk on from (<see cref="Walk"/>), or null where something shows.</returns>
    private int? Begin(int at, bool again = false)
    {
        if (SpeaksBeside(at))
            return null;
        if (!again)
        {
            Tell(at);
            Now.Visit(at);
            Setup(at);
        }
        switch (Node(at).Kind)
        {
            case ScriptNodeKind.Line:
                if (Says(at).Length == 0)
                    return at;
                if (again)
                    Push(at, Node(at).Text);
                else
                    Show(at);
                return null;
            case ScriptNodeKind.If:
                return Branch(at);
            case ScriptNodeKind.Case:
                Now.LastMenu = at;
                ShowCase(at, setUp: true, again);
                return null;
            default:
                Now.LastMenu = at;
                ShowMenu(at, setUp: true, again);
                return null;
        }
    }

    /// <summary>
    /// Reaches a node that the walk has come to, and shows it. False where it says nothing, to be walked through. A test, or a case with one match, that goes to a menu or a case is a mod's alone: no
    /// base script has one, and 1.0 shows only its text there and crashes as that's left. Here it's as a line that goes to one.
    /// </summary>
    private bool Reach(int node)
    {
        if (SpeaksBeside(node))
            return true;
        Tell(node);
        switch (Node(node).Kind)
        {
            case ScriptNodeKind.Menu:
                Now.LastMenu = node;
                ShowMenu(node, setUp: false);
                return true;
            case ScriptNodeKind.Case:
                Now.LastMenu = node;
                ShowCase(node, setUp: false);
                return true;
        }
        Setup(node);
        if (Says(node).Length == 0)
            return false;
        Show(node);
        return true;
    }

    /// <summary>Walks on from a node, into the scripts it runs and out of them again, until something shows, the script waits, or it ends.</summary>
    /// <param name="from">The node, or null where something shows already.</param>
    private void Walk(int? from)
    {
        var hasLeft = false;
        while (true)
        {
            if (from is { } node)
                Advance(node, hasLeft);
            if (Ending is not null)
                return;
            // A step into a script or out of one starts the walk again from there rather than within, so that a run of them takes no stack.
            switch (_turn)
            {
                case Turn.Call:
                    (_turn, hasLeft) = (Turn.None, false);
                    from = Begin(0);
                    break;
                case Turn.Return:
                    _turn = Turn.None;
                    SetDone(Playing);
                    _frames.RemoveAt(_frames.Count - 1);
                    (from, hasLeft) = (Now.Calling, true);
                    // On to the next that the same line runs, if there is one.
                    if (from is { } caller && Node(caller).Effect?.With(Now.Cast.Places) is ScriptOp.ScriptCall call)
                        CallNext(caller, call);
                    if (_turn == Turn.Call)
                        from = null;
                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>
    /// Leaves a node and walks on until something shows, the script waits, it ends, or it comes to go into another or out of it
    /// (<c>dialogNode_func_2</c>). The original recurses where this loops.
    /// </summary>
    /// <param name="hasLeft">Whether its effect has run already: a call, which has now come back.</param>
    private void Advance(int node, bool hasLeft)
    {
        for (; ; hasLeft = false)
        {
            if ((_main ?? this)._steps++ >= MaxSteps)
            {
                Fault(TooManySteps(node));
                return;
            }
            if (!hasLeft && Leave(node))
                return;
            Now.Visit(node);

            if (Now.PendingCase is { } value)
            {
                int? next = null;
                foreach (var link in Selected(Node(node), value))
                {
                    if (Takeable(link))
                    {
                        next = link;
                        break;
                    }
                }
                if (next is { } chosen)
                {
                    Now.PendingCase = null;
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
                    if ((Link(current, 0) ?? Now.LastMenu) is not { } next)
                    {
                        Stop($"Node {node} has no link and there's no menu to go back to: the original reads past the script's nodes.");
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

    /// <summary>There's nowhere to go on or back to: a script that's run goes back to the one that runs it, whose own choices are never gone back to from here, and a side track is done.</summary>
    /// <param name="fault">What's wrong where the script is neither.</param>
    private void Stop(string fault)
    {
        if (_frames.Count > 1)
            _turn = Turn.Return;
        else if (_start.IsCalled || _main is not null)
            End(ScriptEndKind.Ended);
        else
            Fault(fault);
    }

    /// <summary>
    /// Runs a node's effect as it's left, unless it's the node that was waiting, whose effect has
    /// run (<c>FUN_800b59b8</c>). True when the walk stops here: the effect waits, or the script has ended.
    /// </summary>
    private bool Leave(int node)
    {
        // A track that its own node has stopped.
        if (_main is not null && Ending is not null)
            return true;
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
        return Ending is not null || _turn != Turn.None;
    }

    /// <summary>
    /// An If: exactly 1 takes the first link, anything else the second. The target is reached
    /// (<see cref="Reach"/>), and returned where it says nothing, to walk through. With no such link, which every base one has, it does as a line with none.
    /// </summary>
    private int? Branch(int node)
    {
        var value = Condition(node);
        var holds = Node(node).Condition is ScriptOp.Check asks ? asks.Holds(value) : value == 1;
        var next = Link(Node(node), holds ? 0 : 1) ?? Now.LastMenu;
        if (next is not { } target)
        {
            Stop($"If node {node} has no link to take, and there's no menu to go back to.");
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
            if (Takeable(link) && !IsUnsaid(link))
            {
                if (!again)
                {
                    Tell(link, isOffered: true);
                    Setup(link);
                }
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
        var selected = Selected(@case, value);
        if (selected.Count < 2)
        {
            Now.PendingCase = value;
            return;
        }
        foreach (var link in selected)
        {
            if (Takeable(link))
            {
                if (!again)
                {
                    Tell(link, isOffered: true);
                    Setup(link);
                }
                Push(link, Node(link).Text);
            }
        }
    }

    /// <summary>
    /// Runs a node's setup ops as it's reached (<c>Dialoug_commands</c>), in order. 1.0 runs the ones that set something up
    /// for later (the camera's time, the battle's enemies and bytes, the choices reset) in a pass before the cameras and
    /// actors, and the importer writes them first. One about a place that no one has does nothing (<see cref="ScriptOp.With"/>).
    /// </summary>
    private void Setup(int node)
    {
        if (Node(node).Setup is not { } ops)
            return;
        foreach (var named in ops)
        {
            var op = named.With(Now.Cast.Places);
            if (_main is not null && op is not null && !op.RunsBeside(OpUse.Setup))
            {
                Fault($"Node {node} has {op.Name}, which only the script itself can run, not a side track.");
                return;
            }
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
                    Now.Forget();
                    break;
                case ScriptOp.CameraCutTo cut:
                    _host.Cue(new CameraCue(CameraShot.CutTo, Mark(cut.Mark), cut.Entity, 1));
                    break;
                case ScriptOp.CameraLookAt look:
                    _host.Cue(new CameraCue(CameraShot.LookAt, Mark(look.Mark), look.Entity, 1, And: look.And, Face: look.Face));
                    break;
                case ScriptOp.CameraTurnTo turn:
                    _host.Cue(new CameraCue(CameraShot.TurnTo, Mark(turn.Mark), turn.Entity, turn.Ticks ?? _cameraTime, turn.Steady, turn.And, turn.Face));
                    break;
                case ScriptOp.CameraMoveTo move:
                    _host.Cue(new CameraCue(CameraShot.MoveTo, Mark(move.Mark), move.Entity, move.Ticks ?? _cameraTime));
                    break;
                case ScriptOp.CameraGoRound round when _script.Mode == ScriptMode.Cutscene:
                    _host.Cue(new GoRoundCue(Mark(round.Mark), round.Entity, round.And, round.Degrees, round.Ticks ?? _cameraTime, round.Distance, round.Height, round.Steady, round.Loops));
                    break;
                case ScriptOp.TrackStart start:
                    StartTrack(node, start);
                    break;
                case ScriptOp.TrackStop stop:
                    (_main ?? this).StopTrack(stop.Track);
                    break;
                case ScriptOp.TrackSignal signal:
                    (_main ?? this)._signals.Add(signal.Signal);
                    break;
                case ScriptOp.CameraFollow follow:
                    _host.Cue(new CameraCue(CameraShot.Follow, null, follow.Entity, _cameraTime));
                    break;
                case ScriptOp.ActorFace face:
                    _host.Cue(new FaceCue(face.Entity, Mark(face.Mark)));
                    break;
                case ScriptOp.ActorFade fade when _script.Mode == ScriptMode.Cutscene:
                    _host.Cue(new FadeCue(fade.Entity, fade.Alpha, fade.Ticks));
                    break;
                case ScriptOp.ActorLook look when _script.Mode == ScriptMode.Cutscene:
                    _host.Cue(new LookCue(look.Entity, look.At, Mark(look.Mark), new HeadTurn(look.Turn, look.Nod, look.Tilt), look.Ticks ?? HeadLooks.UsualTicks, look.EyesOnly));
                    break;
                case ScriptOp.ActorExpress express when _script.Mode is ScriptMode.Cutscene or ScriptMode.Conversation:
                    _host.Cue(new ExpressCue(express.Entity, express.Expression, express.Strength ?? 1, express.Ticks ?? ExpressionCues.UsualTicks));
                    break;
                case ScriptOp.ActorSpawn spawn:
                    // Whoever has a place in the party can be brought in without being listed, as who that is isn't known.
                    if (named.NamedByPlace is not null || IsActor(spawn.Entity))
                        _spawned.Add(spawn.Entity);
                    _host.Cue(new SpawnCue(spawn.Entity, Mark(spawn.Mark)));
                    break;
                case ScriptOp.Lua lua:
                    RunLua(lua, OpUse.Setup, node);
                    break;
            }
        }
    }

    /// <summary>A mark of the stage: the script's, counted from the number it was started with, or where it's called from its caller's and what the call adds.</summary>
    private int Mark(int mark) => (mark + Now.Marks) & 0xFFFF;

    private int? Mark(int? mark) => mark is { } m ? Mark(m) : null;

    /// <summary>
    /// Evaluates a node's condition, or 0 if it has none (<c>DialogEvalCallback</c>, <see cref="ScriptOps.Condition"/>):
    /// a skill check's first result is kept for the rest of the script, and the map object that started it remembers it.
    /// </summary>
    private int Condition(int node) => Ask(node, Node(node).Condition);

    /// <param name="ran">For what stops a call, how many of its scripts have been run (<see cref="ScriptAsked.Ran"/>).</param>
    private int Ask(int node, ScriptOp? asked, int? ran = null)
    {
        var op = asked?.With(Now.Cast.Places);
        var value = op switch
        {
            ScriptOp.Check check when _probe is not null => _probe.Condition(Playing, node, check),
            ScriptOp.Lua lua => RunLua(lua, OpUse.Condition, node),
            ScriptOp.Check check => _ops.Condition(check),
            _ => 0,
        };
        return (_main ?? this).Answers is { } answers && asked is not null ? answers(new ScriptAsked(Playing.Id, node, ran, asked, value)) : value;
    }

    /// <summary>
    /// Runs a <c>lua</c> op's handler (docs/systems/lua.md) and carries out the ops it asked for as the node's own, in order: here only those
    /// that change the game's state can be asked for. Its value, as a condition.
    /// </summary>
    private int RunLua(ScriptOp.Lua lua, OpUse place, int node)
    {
        if (_lua is null)
            return 0;
        var result = _lua.Run(lua, new Lua.LuaCall(place, Script: Playing.Id, Node: node), _world);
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
        // One about a place that no one has does nothing, and waits for nothing.
        if (Node(node).Effect?.With(Now.Cast.Places) is not { } op)
            return;
        if (_main is not null && !op.RunsBeside(OpUse.Effect))
        {
            Fault($"Node {node} has {op.Name}, which only the script itself can run, not a side track.");
            return;
        }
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
            case ScriptOp.ScriptEnd when _frames.Count > 1:
                _turn = Turn.Return;
                break;
            case ScriptOp.ScriptEnd:
                End(ScriptEndKind.Ended);
                break;
            case ScriptOp.ScriptCall call:
                if (Node(node).Kind != ScriptNodeKind.Line)
                {
                    Fault($"Node {node} runs another script, which only a line can.");
                    break;
                }
                Now.Ran = 0;
                CallNext(node, call);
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
                    if (Node(node).Kind == ScriptNodeKind.Line && Says(node).Length == 0)
                        _host.Cue(new AnimateCue(animate.Entity, Requests.Number(animate.Request)));
                    break;
                }
                // A side track has no A to wait for, so the stage says who isn't there.
                var actor = _main is not null || _spawned.Contains(animate.Entity) ? animate.Entity : (RecordId?)null;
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
            case ScriptOp.ScriptRandomLine when IsUnsaid(node):
                break;
            case ScriptOp.ScriptRandomLine random:
                WaitOn(node, ScriptWait.Player);
                RandomLine(node, random);
                break;
            case ScriptOp.ActorHold hold:
                _host.Cue(new HoldCue(hold.Entity, hold.Item, hold.Scale ?? 1));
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
            // A tool that walks a script's ways starts none.
            case ScriptOp.TrackWait wait when _script.Mode == ScriptMode.Cutscene && _probe is null:
                _awaits = wait.Signal is { } signal ? (signal, null, 0) : (_main ?? this)._named.GetValueOrDefault(wait.Track ?? "") is { } track && track != _track ? (null, track, track.Rounds) : default;
                _awaited = 0;
                WaitOn(node, ScriptWait.Track);
                break;
        }
    }

    private void WaitOn(int node, ScriptWait wait)
    {
        _waitingNode = node;
        _wait = wait;
    }

    private bool IsActor(RecordId entity) => _main?.IsActor(entity) == true || _frames.Exists(f => f.Script.Entities?.Contains(entity) == true);

    /// <summary>
    /// Goes into the next of the scripts that a node runs as it's left (docs/systems/scripts.md#calling-a-script): the walk goes on at its start (<see cref="Walk"/>), and comes back here once it ends or has
    /// nowhere to go. After the last, or once what stops them holds, the walk goes on from this node.
    /// </summary>
    private void CallNext(int node, ScriptOp.ScriptCall call)
    {
        if (Now.Ran >= call.Scripts.Count || call.StopWhen is ScriptOp.Check stop && stop.Holds(Ask(node, stop, Now.Ran)))
        {
            Now.Calling = null;
            return;
        }
        var id = call.Scripts[Now.Ran];
        if (_scripts(id) is not { } script)
            Fault($"Node {node} runs {id}, which isn't loaded.");
        else if (!ScriptRecord.CanCall(Playing.Mode, script.Mode))
            Fault($"Node {node} runs {id}, a {script.Mode}, which a {Playing.Mode} can't.");
        else if (script.NodeAt(0) is null)
            Fault($"Node {node} runs {id}, which has no node 0 to start at.");
        else if (_frames.Count == MaxFrames)
            Fault($"Node {node} runs {id}, with {MaxFrames} scripts in one another already, as where one runs itself.");
        else
        {
            Now.Calling = node;
            Now.Ran++;
            _frames.Add(new ScriptFrame(script, Now.Cast.About(call.About ?? Now.Cast.Subject), Now.Marks + call.Marks));
            _turn = Turn.Call;
        }
    }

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
    /// <c>FUN_80059c70</c>): cut-scenes, backdrops and the help menu set their done flag. What ends it in a script it runs, a shop, a battle or a fault, ends them all, the inmost first, and a
    /// battle is by the rules of the script that starts it.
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
                _script.Mode == ScriptMode.Cutscene, Playing.Won ?? _script.Won, Playing.BattleRules ?? _script.BattleRules);
        }
        if (fault is not null && _frames.Count > 1)
            fault = $"In {Playing.Id}: {fault}";
        Ending = new ScriptEnding(kind, keeper ?? _speaker, battle, hours, _script.Rests, _partnerJoined, fault);
        _waitingNode = null;
        _wait = null;
        // What a side track runs says nothing in the game, not even that it's been.
        if (_main is not null)
            return;
        foreach (var track in _tracks)
            track.IsDone = true;
        _tracks.Clear();
        for (var i = _frames.Count - 1; i >= 0; i--)
            SetDone(_frames[i].Script);
    }

    private void SetDone(ScriptRecord script)
    {
        if (_main is not null)
            return;
        // A probe sees to its own script's.
        if (script.Done is { } done && !(script != _script && _probe?.Effect(-1, new ScriptOp.FlagSet(done)) == true))
            _flags.TrySet(done, true);
    }

    private void Fault(string why) => End(ScriptEndKind.Ended, why);

    // ---- Side tracks (docs/systems/scripts.md#tracks) --------------------------------------------------------------------

    /// <summary>A side track that comes to a node that says something, which is a fault: there's one box, and the player's A is the script's own.</summary>
    private bool SpeaksBeside(int node)
    {
        if (_main is null || Node(node) is { Kind: ScriptNodeKind.If } or { Kind: ScriptNodeKind.Line, Text.Length: 0 })
            return false;
        Fault($"Node {node} says something, which only the script itself can, not a side track.");
        return true;
    }

    /// <summary>Starts a side track, which begins once the move that started it is done (<see cref="SeeToTracks"/>).</summary>
    private void StartTrack(int node, ScriptOp.TrackStart start)
    {
        // Only a cut-scene has a stage for one, and a tool that walks a script's ways has no use for what changes nothing.
        if (_script.Mode != ScriptMode.Cutscene || _probe is not null)
            return;
        var main = _main ?? this;
        var (script, at) = start.Script is { } other ? (_scripts(other), 0) : (Playing, start.Node ?? -1);
        var id = start.Script ?? Playing.Id;
        if (main._named.GetValueOrDefault(start.Track) is { IsDone: false } there && there.Script == id && there.Node == at)
            return;
        main.StopTrack(start.Track);
        var why = script is null ? $"{id} isn't loaded"
            : script.Mode != ScriptMode.Cutscene ? $"{id} is a {script.Mode}, and only a cut-scene can run beside one"
            : script.NodeAt(at) is null ? $"{id} has no node {at}"
            : main._tracks.Count >= MaxTracks ? $"{MaxTracks} are running already"
            : null;
        if (why is not null)
        {
            main._problems.Add($"In {Playing.Id}: node {node} can't start the track {start.Track}: {why}.");
            return;
        }
        // As they are now, for every round of it.
        var (cast, marks, time) = (start.Script is null ? Now.Cast : Now.Cast.About(start.About ?? Now.Cast.Subject), Now.Marks + (start.Script is null ? 0 : start.Marks), _cameraTime);
        var track = new ScriptTrack(start.Track, id, at, start.Loops, t => new ScriptRunner(main, t, new ScriptFrame(script!, cast, marks), time));
        main._named[start.Track] = track;
        main._tracks.Add(track);
    }

    /// <summary>Stops a track where it is, and what it left going even where it's done.</summary>
    private void StopTrack(string name)
    {
        if (!_named.Remove(name, out var track))
            return;
        track.IsDone = true;
        _tracks.Remove(track);
        track.Runner.End(ScriptEndKind.Ended);
        _host.Cue(new TrackStopCue(track));
    }

    /// <summary>
    /// After anything has moved: begins the tracks that were started, in their order, and moves on whatever was waiting for what's now come about, until nothing more follows. All the nodes walked on the
    /// way count together, so that lines that keep setting one another off come to a fault.
    /// </summary>
    private void SeeToTracks()
    {
        for (var moved = _tracks.Count > 0 || _wait == ScriptWait.Track; moved && Ending is null;)
        {
            moved = false;
            foreach (var track in _tracks.ToArray())
            {
                var runner = track.Runner;
                if (track.IsDone || track.Rests)
                    continue;
                if (runner._started ? runner.IsMet(this) : runner.Ending is null)
                {
                    moved = true;
                    if (runner._started)
                        runner.MoveOn(() => runner.Walk(runner._waitingNode));
                    else
                        runner.BeginBeside(track.Node);
                }
                if (track.IsDone || runner.Ending is not { } ending)
                    continue;
                moved = true;
                if (ending.Fault is { } fault)
                    _problems.Add($"The track {track.Name} stopped. {fault}");
                track.CameRound();
                if (track.IsDone)
                    _tracks.Remove(track);
            }
            if (Ending is not null || _wait != ScriptWait.Track)
                continue;
            if (!moved && !IsMet(this) && _tracks.TrueForAll(t => !t.Rests && t.Runner._wait == ScriptWait.Track))
                LetGo("nothing that's running can bring it about");
            if (!moved && IsMet(this))
            {
                moved = true;
                MoveOn(() => Walk(_waitingNode));
            }
        }
    }

    private void BeginBeside(int node)
    {
        _started = true;
        // Tracks that start one another do it as they begin, before any node's left.
        if (_main!._steps++ >= MaxSteps)
            Fault(TooManySteps(node));
        else
            MoveOn(() => Walk(Begin(node)));
    }

    private static string TooManySteps(int node) => $"Walked {MaxSteps} nodes without showing anything, from node {node}.";

    /// <summary>Whether it waits for a track or a signal that needn't be waited for any more.</summary>
    private bool IsMet(ScriptRunner main) => _wait == ScriptWait.Track
        && (_awaits.Signal is { } signal ? main._signals.Contains(signal) : _awaits.Track is not { IsDone: false } track || track.Rounds > _awaits.Rounds);

    /// <summary>The script goes on without what it was waiting for, as the player would be left with nothing to do.</summary>
    private void LetGo(string why)
    {
        _problems.Add($"In {Playing.Id}: node {_waitingNode} waits for {(_awaits.Signal is { } signal ? $"the signal {signal}" : $"the track {_awaits.Track?.Name}")}, and {why}. It went on.");
        _awaits = default;
    }

    /// <summary>A tick for the side tracks' rounds, and for how long the script waits for one. Their waits are the stage's to end, by their own runners.</summary>
    public void TickTracks()
    {
        if (Ending is not null)
            return;
        var rested = false;
        foreach (var track in _tracks)
        {
            rested |= track.Rests;
            track.Rests = false;
        }
        var isLong = _wait == ScriptWait.Track && ++_awaited > MaxTrackWait;
        if (isLong)
            LetGo($"it hasn't come about in {MaxTrackWait / 3600} minutes");
        if (!rested && !isLong)
            return;
        _steps = 0;
        SeeToTracks();
    }

    /// <summary>
    /// For a tool that plays a script with no stage: lets time pass, each side track finishing the one thing it's waiting for, or going round again. Whether any did.
    /// </summary>
    public bool PassBeside()
    {
        var moved = false;
        foreach (var track in _tracks.ToArray())
        {
            if (track.IsDone)
                continue;
            moved |= track.Rests || track.Runner is { Status: ScriptStatus.Waiting, _wait: not ScriptWait.Track };
            if (track.Runner is { Status: ScriptStatus.Waiting, _wait: not ScriptWait.Track } runner)
                runner.FinishWait();
        }
        TickTracks();
        return moved;
    }

    /// <summary>For a tool that plays a script with no stage: what it's waiting for is done. For a side track or a signal, the tracks are played on until it is.</summary>
    public void FinishWait()
    {
        if (_wait == ScriptWait.Timer)
        {
            Step(int.MaxValue);
            return;
        }
        if (_wait == ScriptWait.Track)
        {
            var moves = _moves;
            for (var passes = 0; passes < MaxSteps && PassBeside(); passes++)
            {
                if (_moves != moves)
                    return;
            }
        }
        if (Status == ScriptStatus.Waiting)
            Resume();
    }
}
