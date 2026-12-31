using HBHT.Plugins;
using HBHT.Core.Menus;
using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins.Records;

namespace HBHT.Core.Headless;

/// <summary>
/// The host replaying a segment of a recording (<see cref="SessionTape"/>, docs/systems/cameras.md): in place of its policies, each tick
/// carries out what the runtime asked between ticks, in its order, ticks with the settings and the reads the runtime's tick had, and
/// streams trek's chunks only where and when the runtime did. Everything else is the host's own, which carries out the session's endings
/// as the runtime's <c>Game.Tick</c> does. Where the replay asks the session differently from the tape (a press comes to something else,
/// the session reads the controls more or fewer times), it's said in <see cref="TapeProblems"/>.
/// </summary>
public sealed partial class HeadlessHost
{
    private TapeState? _tape;

    private sealed class TapeState(SessionSettings settings, int format)
    {
        public SessionSettings Settings = settings;
        public readonly int Format = format;
        public int Reads;
        public readonly List<string> Problems = [];

        /// <summary>What has been said once of the battles' drawing, and isn't said again each tick.</summary>
        public bool SaidByClock, SaidCutShort, SaidNoBattle, SaidSearchesParted;
    }

    /// <summary>
    /// A host to replay a segment on: <paramref name="game"/>, the segment's start loaded (<see cref="GameState.Load"/>), its session started
    /// where the header says with the settings it played by. The pause menu lists saves from <paramref name="savesFolder"/>, a copy, as a
    /// save made in the replay writes there.
    /// </summary>
    /// <param name="retune">What's made of the tape's settings before they're played by (<see cref="TapeRetune"/>).</param>
    /// <param name="samePath">Trek's stick turned by the tape's camera's look (<see cref="TapeSamePath"/>).</param>
    /// <param name="searches">
    /// The tape's plans searched on the worker as they landed (<see cref="SessionTape.Searches"/>), which a replay under
    /// <see cref="Combat.CameraTuning.PlannerThread"/> 1 lands by; needed where the header says it carries them.
    /// </param>
    /// <param name="recording">A recording the replay writes as it plays, as the runtime would have: a re-record.</param>
    public static HeadlessHost ReplayTape(GameState game, TapeHeader header, string? savesFolder,
        Func<SessionSettings, SessionSettings>? retune = null, bool samePath = false, IReadOnlyDictionary<int, TapedSearch>? searches = null,
        SessionRecording? recording = null)
    {
        var playing = retune?.Invoke(header.Playing) ?? header.Playing;
        var host = new HeadlessHost(game.Plugins, new HeadlessOptions(playing, SavesFolder: savesFolder))
        {
            Battles = TapedBattles.Instance,
            _tape = new TapeState(playing, header.Format),
            TapeRetune = retune,
            TapeSamePath = samePath,
            _tapeSteers = header.SteersTaped,
            Recording = recording,
        };
        // The worker's plans: landed as they were where the tape carries them and the replay plays under the worker too; a tape recorded
        // under the worker that carries none (a tape from before the worker, whose header names none, or a damaged one) has each searched
        // and landed at once, which is said. Replayed under any other PlannerThread, each is searched at once; a tape recorded at once and
        // replayed under the worker runs the worker, whose landings then fall where this machine's timing puts them.
        var thread = (playing.CameraTuning ?? Combat.CameraTuning.Default).PlannerThread;
        if (thread == 1 && WorkerLive)
        {
            // The worker runs whatever the tape carries, its landings where this machine's timing puts them.
        }
        else if (thread == 1 && header.SearchesTaped)
            host._tapeSearches = searches ?? throw new ArgumentException("The tape carries the worker's landings: give them (SessionTape.Searches).", nameof(searches));
        else if (thread == 1 && (header.Playing.CameraTuning ?? Combat.CameraTuning.Default).PlannerThread == 1)
        {
            host._searchesAtOnce = true;
            host._tape.Problems.Add("the tape carries no landings of plans searched on the worker (PlannerThread 1): each is searched and landed at once, so if it was played under the worker its camera isn't what was played.");
        }
        host.StartSession(game, header.Start.For(game.Plugins), opening: false);
        return host;
    }

    /// <summary>For measuring (env <c>HBHT_REPLAY_WORKER</c>): a replay under PlannerThread 1 runs the worker even where the tape carries landings.</summary>
    private static readonly bool WorkerLive = Environment.GetEnvironmentVariable("HBHT_REPLAY_WORKER") is not null;

    private IReadOnlyDictionary<int, TapedSearch>? _tapeSearches;
    private bool _searchesAtOnce, _tapeSteers;

    /// <summary>Where the replay asked the session differently from the tape, each with its tick.</summary>
    public IReadOnlyList<string> TapeProblems => _tape?.Problems ?? [];

    /// <summary>The player's notes and marks as the replay passes them, with the tick they follow.</summary>
    public event Action<long, TapeEvent>? TapeNoted;

    /// <summary>One tick of the tape. Null once the game has ended, or the tape loaded a save.</summary>
    public SessionStep? StepTape(TapeTick tick)
    {
        var tape = _tape ?? throw new InvalidOperationException("This host isn't replaying a tape.");
        tape.Reads = 0;
        var step = Step(tick);
        TurnedList();
        if (step is not null && tape.Reads != tick.Reads.Count)
            tape.Problems.Add($"{tick.Tick}: the session read the controls {tape.Reads} times, where the tape has {tick.Reads.Count}.");
        if (step is not null)
            CheckBudgets(tape, tick);
        // The battle camera's plans beginning on other ticks than the tape's landings were kept for: said once, as a problem, so a plain
        // replay that parts there doesn't pass for one that matched.
        if (!tape.SaidSearchesParted && Session.Searches.Parted is { } parted)
        {
            tape.SaidSearchesParted = true;
            tape.Problems.Add($"{tick.Tick}: {parted}.");
        }
        return step;
    }

    /// <summary>
    /// What the tick's battle's budgets came to against the tape's (<see cref="TapeBattle"/>), each trouble said once: a tape that
    /// doesn't have them, so the clock decided (a recording from before they were kept, <see cref="TapeHeader.BattlesTaped"/>); work that
    /// ended before the budget was spent as played; and a battle's tick on the tape where the replay has none, or the other way.
    /// </summary>
    private void CheckBudgets(TapeState tape, TapeTick tick)
    {
        var spent = Session.BattleBudgets;
        if (tick.Battle is not { } taped)
        {
            if (spent is { ByClock: true } && !tape.SaidByClock)
            {
                tape.SaidByClock = true;
                tape.Problems.Add($"{tick.Tick}: a battle under Combat Turns: Start Early is run ahead and scheduled by this machine's clock from here: "
                    + (tape.Format < TapeHeader.BattlesTaped
                        ? $"the tape is format {tape.Format}, recorded before what the budgets came to was kept (format {TapeHeader.BattlesTaped}), so the replay "
                            + "parts from it, and what it shows of the battle isn't what was played."
                        : "the tape has no battle's tick here, so the replay parts from it."));
            }
            else if (spent is not null && tape.Format >= TapeHeader.BattlesTaped && !tape.SaidNoBattle)
            {
                tape.SaidNoBattle = true;
                tape.Problems.Add($"{tick.Tick}: a battle's drawing ticked, where the tape has no battle's tick.");
            }
            return;
        }
        if (spent is not { } came)
        {
            if (!tape.SaidNoBattle)
            {
                tape.SaidNoBattle = true;
                tape.Problems.Add($"{tick.Tick}: the tape has a battle's tick, where no battle's drawing ticked.");
            }
            return;
        }
        if ((came.Ahead != taped.Ahead || came.Search != taped.Search) && !tape.SaidCutShort)
        {
            tape.SaidCutShort = true;
            var which = new List<string>();
            if (came.Ahead != taped.Ahead)
                which.Add($"running ahead was cut short at its step {taped.Ahead}");
            if (came.Search != taped.Search)
                which.Add($"the search for a start at its step {taped.Search}");
            tape.Problems.Add($"{tick.Tick}: the battle's work ended before the step its budget was spent on as played ({string.Join(", and ", which)}): "
                + "the battle has parted from the tape's.");
        }
    }

    private void PlayEvents(GameSession session, TapeTick tick)
    {
        var tape = _tape!;
        foreach (var e in tick.Events)
        {
            Recording?.Event(e);
            switch (e.Kind)
            {
                case TapeEventKind.Press:
                    var outcome = session.Press(Enum.Parse<MenuAction>(e.Text!), e.Flag);
                    if (e.Outcome is { } was && outcome.ToString() != was)
                        tape.Problems.Add($"{tick.Tick}: {e.Text} came to {outcome}, where it came to {was} as played.");
                    break;
                case TapeEventKind.ShowMember:
                    session.ShowMember(e.Number);
                    break;
                case TapeEventKind.ShowNthMember:
                    session.ShowNthMember(e.Number);
                    break;
                case TapeEventKind.ShowTitle:
                    session.ShowTitle(e.Flag, e.Flag2, e.Number);
                    break;
                case TapeEventKind.StartNewGame:
                    session.StartNewGame();
                    break;
                case TapeEventKind.NotePlace:
                    session.NotePlace();
                    break;
                case TapeEventKind.Stream:
                    session.Trek.Chunks.Update(SessionTape.ReadPoint(e.Text!));
                    break;
                case TapeEventKind.Point:
                    var parts = e.Text!.Split('/', 2);
                    if (!Enum.TryParse<Pointed>(parts[0], ignoreCase: true, out var on) || !(on == Pointed.BattleScroll ? Wheel(e.Number) : session.Point(on, e.Number, parts.ElementAtOrDefault(1))))
                        tape.Problems.Add($"{tick.Tick}: the mouse pointed at {e.Text} {e.Number}, which isn't up.");
                    break;
                // A click on one of the journal's entries, on a tape from when it had a cursor to put there.
                case TapeEventKind.Ask when e.Text == "journal/read":
                    break;
                case TapeEventKind.Ask:
                    if (e.Text!.Split('/') is not [var menu, var command] || !Enum.TryParse<MenuKind>(menu, ignoreCase: true, out var kind))
                        tape.Problems.Add($"{tick.Tick}: a menu asked for {e.Text}, which there's no such menu for.");
                    else if (session.Ask(kind, command, e.Number).ToString() is var came && e.Outcome is { } then && came != then)
                        tape.Problems.Add($"{tick.Tick}: {e.Text} came to {came}, where it came to {then} as played.");
                    break;
                case TapeEventKind.Hold:
                    session.Hold(Enum.Parse<MenuAction>(e.Text!), e.Flag);
                    break;
                case TapeEventKind.LetGo:
                    session.LetGo(Enum.Parse<MenuAction>(e.Text!));
                    break;
                case TapeEventKind.Bind:
                    if (!session.Bind(e.Text!))
                        tape.Problems.Add($"{tick.Tick}: {e.Text} was bound with no prompt up.");
                    break;
                case TapeEventKind.Name:
                    if ((session.Title is { NameEntryOpen: true } title ? title.Menu : session.Menu.NameEntryOpen ? session.Menu.System : null) is { } names)
                        _ = e.Text switch
                        {
                            "rubout" => names.RubOutName(),
                            "confirm" => names.ConfirmName(),
                            "cancel" => names.CancelName(),
                            _ => names.TypeName(e.Text![0]),
                        };
                    else
                        tape.Problems.Add($"{tick.Tick}: a name was typed with no name entry open.");
                    break;
                case TapeEventKind.Note:
                    TapeNoted?.Invoke(tick.Tick, e);
                    break;
                case TapeEventKind.Unreplayable:
                    tape.Problems.Add($"{tick.Tick}: the runtime did what a replay can't: {e.Text}.");
                    break;
            }
        }
    }

    /// <summary>
    /// The wheel over the battle's held menu on a tape from before the view kept where its list is (<see cref="Pointed.BattleScroll"/>): the list is turned as the game's view would, and the cursor goes along. Whether
    /// there's one up.
    /// </summary>
    private bool Wheel(int rows)
    {
        if (TurnedList() is not { } list)
            return false;
        if (list.Turn(MenuModels.HeldRows, rows, out var carried) && carried is var (_, row))
            Session.Battle!.Menu!.Point(row);
        return true;
    }

    /// <summary>That menu as it's laid out, looked at on every tick so that it has gone after the cursor as the view had, or null for none.</summary>
    private MenuRun? TurnedList()
    {
        if (Session.Battle?.Menu is not { Empty: null } menu)
            return _turned = null;
        if ((_turned?.Model as BattleMenuModel)?.Menu != menu)
        {
            var model = new BattleMenuModel(new MenuClock());
            model.Show(menu);
            _turned = new MenuRun(Session.Game.Plugins, model);
        }
        _turned!.Update();
        return _turned;
    }

    private MenuRun? _turned;

    private SessionSettings TapeSettings(TapeTick tick)
    {
        var tape = _tape!;
        // A battle's budgets as they came to as played, in place of the clock. A tape without them leaves the clock to it, which
        // CheckBudgets says.
        Session.TapedBudgets = tick.Battle is { } battle ? new DrawnBudgets(battle.Ahead, battle.Search) : null;
        if (tick.Settings is { } changed)
            tape.Settings = TapeRetune?.Invoke(changed) ?? changed;
        // The same path under another camera: trek's stick is turned by the look the player steered by, the camera drawn after the tick
        // as played, which is the one trek's step turned it by.
        if (_tapeSteers)
        {
            // A tape recorded along another's path keeps the looks it steered by, to the bit.
            Session.Trek.SteerBy = tick.Steer;
            if (Session.Battle is { } steered)
                steered.SteerBy = tick.Battle?.Look;
        }
        else if (TapeSamePath)
        {
            var look = new Vector2(tick.Check.Aim.X - tick.Check.Eye.X, tick.Check.Aim.Z - tick.Check.Eye.Z);
            Session.Trek.SteerBy = tick.Check.Mode == GameMode.Trek && look.LengthSquared() > 1e-8f ? Vector2.Normalize(look) : null;
            // A battle's stick (the walk, an aim's or an area's cursor) is read against the camera shown as the tick begins, the one
            // drawn after the tick before: so the tape's check before this tick.
            // The tape keeps that look to the bit (TapeBattle.Look); an older tape only its camera, whose look is near it.
            if (Session.Battle is { } fight)
            {
                var drawn = _lastCheck is { } before ? new Vector2(before.Aim.X - before.Eye.X, before.Aim.Z - before.Eye.Z) : Vector2.Zero;
                fight.SteerBy = tick.Battle?.Look ?? (_lastCheck is { Mode: GameMode.Combat } && drawn.LengthSquared() > 1e-8f ? Vector2.Normalize(drawn) : null);
            }
        }
        _lastCheck = tick.Check;
        return tape.Settings;
    }

    /// <summary>
    /// Replaying, trek's stick is turned by the look the tape's camera had rather than the replay's own, so under a camera changed since
    /// (or other numbers, <see cref="TapeRetune"/>) he walks the path he walked as played, and the cameras can be compared over it.
    /// </summary>
    public bool TapeSamePath { get; set; }

    /// <summary>The tape's check of the tick before, whose camera a battle's stick was read against.</summary>
    private TapeCheck? _lastCheck;

    /// <summary>Replaying, what's made of the tape's settings before they're played by: another camera's numbers, to compare.</summary>
    public Func<SessionSettings, SessionSettings>? TapeRetune { get; set; }

    /// <summary>The tick's reads, one a call, in order; past the last, the last again.</summary>
    private Func<PlayerInput> TapeRead(TapeTick tick) => () =>
    {
        var n = _tape!.Reads++;
        return n < tick.Reads.Count ? tick.Reads[n] : tick.Reads.Count > 0 ? tick.Reads[^1] : new PlayerInput(Vector2.Zero);
    };

    /// <summary>A tape's battles are played by its reads and presses, so the policy does nothing.</summary>
    private sealed class TapedBattles : IBattlePolicy
    {
        public static readonly TapedBattles Instance = new();

        public PlayerInput Tick(HeadlessHost host, Battle battle) => new(Vector2.Zero);
    }
}
