using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Staging;

/// <summary>What the game is that a cut-scene's played over.</summary>
/// <param name="Game">The game as it's saved. What's played is a copy, so nothing that happens changes it.</param>
/// <param name="Checks">What a skill check comes to, for those that aren't to be rolled.</param>
/// <param name="Movement">How the actors move, a setting of the player's.</param>
public sealed record StageGiven(PluginSet Plugins, SaveGame Game, IReadOnlyDictionary<RecordId, int> Checks, MovementMode Movement = MovementMode.Original);

/// <summary>
/// A cut-scene played with nothing drawn on its real stage, over a copy of a game, a tick at a time, and filmed (<see cref="StageFilm"/>). It's the game's own (<see cref="CutScene"/>), staged as
/// <see cref="GameSession"/> stages it, without the trek before and after. It's led along a <see cref="StageRoute"/>, each line read at a set pace, or once it's handed over, played by whoever presses.
/// </summary>
public sealed class StageRun
{
    /// <summary>How fast lines are read: 20 letters a second, after three quarters of a second to look.</summary>
    public const int TicksToLook = 45, TicksPerLetter = 3;

    /// <summary>The longest a film goes on, in ticks: twenty minutes. A scene that goes round for ever is cut there.</summary>
    public const int Most = 20 * 3600;

    private readonly Dictionary<CutSceneActor, IActorMotion> _motions = [];
    private readonly HashSet<(RecordId, int)> _taken = [];
    private readonly IReadOnlyDictionary<RecordId, int> _checks;
    private readonly Queue<StageStep> _main, _beside;
    private readonly HashSet<StageStep.Answer> _joined = [];
    private readonly HashSet<ScriptTrack> _tracks = [];
    private (ScriptLine? Line, bool IsAlone) _page;
    private readonly List<string> _told = [];
    private readonly StageFeet _feet;
    private int _read;
    private bool _isInTick, _isChoosing, _hasEnded, _hasCamera;
    private (RecordId Script, int Node) _node;
    // The node that the script itself, by this, and each side track is at.
    private readonly Dictionary<object, NodeReached> _at = [];

    /// <param name="particles">Where the rain falls and the stage's emitters are, or null for none.</param>
    public StageRun(StageGiven given, StageStart start, StageRoute route, ParticleHead? particles = null)
    {
        var plugins = given.Plugins;
        _checks = given.Checks;
        (_main, _beside) = (new(route.Main), new(route.Beside));
        Game = GameState.Load(plugins, given.Game);
        Join(route);
        var script = plugins.TryGet<ScriptRecord>(start.Script) ?? throw new InvalidDataException($"There's no script {start.Script}.");
        Zone = StageScene.Set(Game, start, particles);
        var stage = CutSceneStage.For(plugins, start.Stage, Zone.World)!;
        Film = new StageFilm(start, stage, route);
        _feet = new StageFeet(Film, Zone.World);
        _node = (script.Id, 0);
        Scene = new CutScene(Game, script, start.Start, stage, new Heard(this)) { Movement = given.Movement };
        Zone.Camera = Scene.Camera;
        Scene.Runner.Reached = Reached;
        Scene.Runner.Answers = Answer;
        Scene.Start();
        After();
        MakeMotions();
    }

    public GameState Game { get; }

    public CutScene Scene { get; }

    public ZoneEngine Zone { get; }

    public StageFilm Film { get; }

    /// <summary>What the game said to each condition, whatever it came to.</summary>
    public Dictionary<(RecordId Script, int Node, int? Ran), int> Said { get; } = [];

    public bool IsOver { get; private set; }

    /// <summary>What there's to be left of it is the player's: no line's read by itself any more.</summary>
    public bool IsPlayed { get; set; }

    /// <summary>What an actor's doing, which the views draw it by.</summary>
    public IActorMotion? MotionOf(CutSceneActor actor) => _motions.GetValueOrDefault(actor);

    /// <summary>Plays a tick, after a press where a line's been read. False once it's over.</summary>
    public bool Step()
    {
        if (IsOver)
            return false;
        if (!IsPlayed)
            Read();
        Tick();
        return !IsOver;
    }

    /// <summary>The player's press, which goes where the game's does, or is dropped as the game drops it. Whether it was taken.</summary>
    public bool Press(MenuAction action)
    {
        if (IsOver || !Scene.Accepts || Scene.Page is not { } page)
            return false;
        var moves = action == MenuAction.Accept && !Scene.Box.ShowsLineBeforeChoices;
        _isChoosing = moves && DialogueBox.PicksChoice(Scene.Runner);
        if (moves)
        {
            Note(StageEventKind.Read);
            if (_isChoosing)
            {
                var chosen = page.Choices[Math.Min(Scene.Box.Highlight, page.Choices.Count - 1)];
                _taken.Add((chosen.Called ?? Scene.Runner.Script.Id, chosen.Node));
                Film.Steps.Add(new StageStep.Choice(Scene.Runner.Playing.Id, page.Line.Node, chosen.Node));
            }
        }
        var isTaken = Send(action);
        _isChoosing = false;
        After();
        return isTaken;
    }

    /// <summary>Has the cursor go to a choice and takes it, as a number key does.</summary>
    public bool Choose(int choice)
    {
        if (!Scene.Accepts || Scene.Page is not { } page || choice >= page.Choices.Count)
            return false;
        if (Scene.Box.ShowsLineBeforeChoices)
            Press(MenuAction.Accept);
        while (Scene.Box.Highlight != choice && Scene.Accepts)
            Send(Scene.Box.Highlight < choice ? MenuAction.Down : MenuAction.Up);
        return Press(MenuAction.Accept);
    }

    /// <summary>Told of each press as it's made, before the tick that it's for.</summary>
    public Action<MenuAction>? Pressed { get; set; }

    private bool Send(MenuAction action)
    {
        Pressed?.Invoke(action);
        return Scene.Press(action);
    }

    private void Tick()
    {
        _isInTick = true;
        Scene.Tick(Zone, Zone.Sky.Drawn, MotionOf);
        Zone.Sky.Step();
        After();
        _isInTick = false;
        MakeMotions();
        var actors = Scene.Actors;
        var bodies = new StageBody[actors.Count];
        for (var i = 0; i < bodies.Length; i++)
        {
            var actor = actors[i];
            var machine = (_motions.GetValueOrDefault(actor) as ActorMotion)?.Machine;
            bodies[i] = new StageBody(actor.Body.Sphere.Position, actor.Body.Heading, machine?.State ?? -1, machine?.Clock ?? 1, actor.Hidden, actor.Body.Steered, actor.Held, actor.SentBy?.Name, actor.Alpha, actor.HeldScale, actor.Gaze, actor.Shows.Now, actor.Age);
        }
        for (var i = Film.Actors.Count; i < bodies.Length; i++)
            Film.Actors.Add(new StageActor(actors[i].Entity, actors[i].Look, actors[i].Body.Sphere.Radius, Scene.IsLeader(actors[i])));
        Film.Frames.Add(new StageFrame(Scene.Camera.Position, Scene.Camera.Aim, Scene.Fade.Brightness, _hasCamera, Scene.Page, Scene.Cameras.RoundWhat, bodies));
        _feet.Step();
        if (Scene.Over || Film.Frames.Count >= Most)
            IsOver = Film.IsWhole = true;
    }

    private void MakeMotions()
    {
        foreach (var actor in Scene.Actors)
        {
            if (!_motions.ContainsKey(actor))
                _motions[actor] = Game.Plugins.TryGet<ActorRecord>(actor.Look.Actor) is { } record && ActorMotion.AsDrawn(Game.Plugins, record, Game.Random.Animation) is { } motion ? motion : IActorMotion.Still;
        }
    }

    // ---- Reading it ----------------------------------------------------------------------------------------------------------

    /// <summary>Reads the page that's up for as long as it takes to, and then goes on, by the route's choice where it has one.</summary>
    private void Read()
    {
        if (!Scene.Accepts || Scene.Page is not { } page)
        {
            _page = default;
            return;
        }
        var key = (page.Line, Scene.Box.ShowsLineBeforeChoices);
        if (_page != key)
            (_page, _read) = (key, 0);
        var picks = DialogueBox.PicksChoice(Scene.Runner) && !Scene.Box.ShowsLineBeforeChoices;
        if (++_read <= TicksToLook + TicksPerLetter * (picks ? page.Choices.Sum(c => c.Text.Length) : page.Line.Text.Length))
            return;
        if (!picks)
        {
            Press(MenuAction.Accept);
            return;
        }
        var choice = Choice(page);
        if (Scene.Box.Highlight != choice)
        {
            Send(Scene.Box.Highlight < choice ? MenuAction.Down : MenuAction.Up);
            return;
        }
        if (_main.TryPeek(out var step) && step is StageStep.Choice taken && taken.Node == page.Line.Node)
            _main.Dequeue();
        Press(MenuAction.Accept);
    }

    /// <summary>The route's choice, or the first that hasn't been taken.</summary>
    private int Choice(ScriptPage page)
    {
        if (_main.TryPeek(out var step) && step is StageStep.Choice way && way.Node == page.Line.Node && way.Script == Scene.Runner.Playing.Id)
        {
            for (var i = 0; i < page.Choices.Count; i++)
            {
                if (page.Choices[i].Node == way.Taken)
                    return i;
            }
        }
        for (var i = 0; i < page.Choices.Count; i++)
        {
            if (!_taken.Contains((page.Choices[i].Called ?? Scene.Runner.Script.Id, page.Choices[i].Node)))
                return i;
        }
        return page.Choices.Count - 1;
    }

    /// <summary>What a condition comes to, or what stops a call: as the route has it, or as the game says.</summary>
    private int Answer(ScriptAsked asked)
    {
        var (script, node, ran, asks, said) = asked;
        var value = asks is ScriptOp.CheckSkill skill && _checks.TryGetValue(skill.Skill, out var isFixed) ? isFixed : said;
        Said[(script, node, ran)] = value;
        foreach (var steps in new[] { _main, _beside })
        {
            if (!steps.TryPeek(out var step) || step is not StageStep.Answer answer || answer.Script != script || answer.Node != node || answer.Ran != ran)
                continue;
            steps.Dequeue();
            // A test holds or it doesn't, and one value that does is as good as another.
            if (Goes(asked, value) != Goes(asked, answer.Value) || _joined.Contains(answer))
            {
                value = answer.Value;
                Film.Supposed.Add(new StageStep.Answer(script, node, asks, value, ran));
            }
            break;
        }
        Film.Steps.Add(new StageStep.Answer(script, node, asks, value, ran));
        return value;
    }

    private string Goes(ScriptAsked asked, int value) => asked is { Ran: not null, Op: ScriptOp.Check stop } ? stop.Holds(value) ? "1" : "0"
        : Game.Plugins.TryGet<ScriptRecord>(asked.Script) is { } record && record.NodeAt(asked.Node) is { Kind: ScriptNodeKind.Case } @case
        ? string.Join(',', (@case.Links ?? []).Where(l => record.NodeAt(l)?.Selects?.Holds(value) == true)) : (asked.Op is ScriptOp.Check test ? test.Holds(value) : value == 1) ? "1" : "0";

    private static readonly RecordId[] Places = [Who.Leader, Who.Companion1, Who.Companion2, Who.Companion3];

    /// <summary>Whoever the route supposes is in the party joins it, as they'd have a place in it then, and lines of their own. It's supposed once, at the first test that asks.</summary>
    private void Join(StageRoute route)
    {
        foreach (var answer in route.Main.Concat(route.Beside).OfType<StageStep.Answer>().Where(a => a.Value == 1))
        {
            if (answer.Asks is not ScriptOp.CheckMember asks || ((IScriptWorld)Game).InParty(asks.Entity) || Who.Is(asks.Entity) && Array.IndexOf(Places, asks.Entity) is >= 0 and var at && at < Game.Party.Count)
                continue;
            _joined.Add(answer);
            if (!Who.Is(asks.Entity) && !Game.Party.Contains(asks.Entity))
                Game.AddMember(asks.Entity);
            // Anyone will do for a place.
            else if (Who.Is(asks.Entity) && Array.IndexOf(Places, asks.Entity) is var place && place >= Game.Party.Count)
            {
                foreach (var one in Game.Plugins.All<EntityRecord>(RecordTypes.Entity).Where(e => e.Member is not null && !Game.Party.Contains(e.Id)).Take(place + 1 - Game.Party.Count).ToList())
                    Game.AddMember(one.Id);
            }
        }
    }

    // ---- Noting it -----------------------------------------------------------------------------------------------------------

    private int First => Film.Frames.Count + (_isInTick ? 1 : 0);

    private void Note(StageEventKind kind, string? track = null) => Film.Events.Add(new StageEvent(kind, Film.Frames.Count, First, track, _node.Script, _node.Node, 0));

    private void Reached(NodeReached node)
    {
        Told();
        _node = (node.Script, node.Node);
        Film.Events.Add(new StageEvent(node.IsOffered ? StageEventKind.Offered : _isChoosing ? StageEventKind.Chosen : StageEventKind.Came, Film.Frames.Count, First, node.Track?.Name, node.Script, node.Node, node.Marks, node.Cast));
        _at[(object?)node.Track ?? this] = node;
        _isChoosing = false;
    }

    /// <summary>After it has moved: what went wrong, the side tracks that are done, and its end.</summary>
    private void After()
    {
        Told();
        foreach (var track in Scene.Runner.Tracks)
            _tracks.Add(track);
        foreach (var track in _tracks.Where(t => t.IsDone).ToList())
        {
            _tracks.Remove(track);
            Note(StageEventKind.Ended, track.Name);
        }
        if (_hasEnded || Scene.Runner.Status != ScriptStatus.Ended)
            return;
        _hasEnded = true;
        Note(StageEventKind.Ended);
    }

    /// <summary>What has gone wrong since it was last asked is the last node's doing.</summary>
    private void Told()
    {
        var problems = Scene.Problems;
        if (problems.Count == _told.Count)
            return;
        // The runner's own come after the scene's, so what's new isn't always last.
        var isNew = problems.ToList();
        foreach (var told in _told)
            isNew.Remove(told);
        foreach (var problem in isNew)
            Film.Problems.Add(new StageProblem(_node.Script, _node.Node, problem));
        _told.AddRange(isNew);
    }

    private sealed class Heard(StageRun run) : IScriptHost
    {
        public void Cue(ScriptCue cue)
        {
            run._hasCamera |= cue is CameraCue { Shot: CameraShot.CutTo or CameraShot.MoveTo } or GoRoundCue;
            if (!run._at.TryGetValue((object?)cue.Track ?? run, out var at))
                return;
            var first = run.First;
            if (cue is SpawnCue spawn)
                run.Film.Sent.Add(new StageSent(spawn.Actor, true, first, at.Script, at.Node, spawn.Mark, at.Marks));
            else if (cue is MoveCue move)
                run.Film.Sent.Add(new StageSent(move.Actor, false, first, at.Script, at.Node, move.Mark, at.Marks));
            else if (cue is CameraCue { Shot: CameraShot.CutTo or CameraShot.MoveTo } placed)
                run.Film.Placed.Add(new StagePlaced(first, placed.Shot == CameraShot.CutTo ? first : first + placed.Ticks, cue.Track?.Name, at.Script, at.Node));
        }
    }
}
