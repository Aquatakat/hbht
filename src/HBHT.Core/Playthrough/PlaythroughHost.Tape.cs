using System.Globalization;
using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Recording;
using HBHT.Core.Trek;
using HBHT.Core.Ui;

namespace HBHT.Core.Playthrough;

/// <summary>
/// The host replaying a segment of a recording (<see cref="SessionTape"/>, docs/systems/cameras.md): in place of its policies, each tick
/// carries out what the runtime asked between ticks, in its order, ticks with the settings and the reads the runtime's tick had, and
/// streams trek's chunks only where and when the runtime did. Everything else is the host's own, which carries out the session's endings
/// as the runtime's <c>Game.Tick</c> does. Where the replay asks the session differently from the tape (a press comes to something else,
/// the session reads the controls more or fewer times), it's said in <see cref="TapeProblems"/>.
/// </summary>
public sealed partial class PlaythroughHost
{
    private TapeState? _tape;

    private sealed class TapeState(SessionSettings settings)
    {
        public SessionSettings Settings = settings;
        public int Reads;
        public readonly List<string> Problems = [];
    }

    /// <summary>
    /// A host to replay a segment on: <paramref name="game"/>, the segment's start loaded (<see cref="GameState.Load"/>), its session started
    /// where the header says with the settings it played by. The pause menu lists saves from <paramref name="savesFolder"/>, a copy, as a
    /// save made in the replay writes there.
    /// </summary>
    /// <param name="retune">What's made of the tape's settings before they're played by (<see cref="TapeRetune"/>).</param>
    /// <param name="samePath">Trek's stick turned by the tape's camera's look (<see cref="TapeSamePath"/>).</param>
    public static PlaythroughHost ReplayTape(GameState game, TapeHeader header, string? savesFolder,
        Func<SessionSettings, SessionSettings>? retune = null, bool samePath = false)
    {
        var playing = retune?.Invoke(header.Playing) ?? header.Playing;
        var host = new PlaythroughHost(game.Plugins, new PlaythroughOptions(playing, SavesFolder: savesFolder))
        {
            Battles = TapedBattles.Instance,
            _tape = new TapeState(playing),
            TapeRetune = retune,
            TapeSamePath = samePath,
        };
        host.StartSession(game, header.Start.For(game.Plugins), opening: false);
        return host;
    }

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
        if (step is not null && tape.Reads != tick.Reads.Count)
            tape.Problems.Add($"{tick.Tick}: the session read the controls {tape.Reads} times, where the tape has {tick.Reads.Count}.");
        return step;
    }

    private void PlayEvents(GameSession session, TapeTick tick)
    {
        var tape = _tape!;
        foreach (var e in tick.Events)
        {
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
                    session.Trek.Chunks.Update(ParsePoint(e.Text!));
                    break;
                case TapeEventKind.Point:
                    Point(session, e.Text!, e.Number);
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

    /// <summary>The mouse's cursor on a row, as the runtime puts it (<c>Game.TalkPointer</c>, <c>Game.CombatPointer</c>).</summary>
    private void Point(GameSession session, string whose, int row)
    {
        switch (whose)
        {
            case "box":
                var box = session.Scene?.Box ?? session.Trek.Box;
                box.MoveCursor(row - box.Highlight);
                break;
            case "popup" when session.Trek.Use.Popup?.Question is { } question:
                question.Choices.Point(row);
                break;
            case "backdrop" when session.Backdrop is { } backdrop:
                backdrop.MoveCursor(row - backdrop.Highlight);
                break;
            case "battleMenu" when session.Battle?.Menu is { } menu:
                menu.Point(row);
                break;
            case "battleScroll" when session.Battle?.Menu is { } menu:
                menu.ScrollBy(row);
                break;
            default:
                _tape!.Problems.Add($"the mouse pointed at {whose} {row}, which isn't up.");
                break;
        }
    }

    /// <summary>A point as a tape writes it, "x,y,z", each to the bit.</summary>
    public static string WritePoint(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"{v.X:R},{v.Y:R},{v.Z:R}");

    private static Vector3 ParsePoint(string text)
    {
        var parts = text.Split(',');
        return new Vector3(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    private SessionSettings TapeSettings(TapeTick tick)
    {
        var tape = _tape!;
        if (tick.Settings is { } changed)
            tape.Settings = TapeRetune?.Invoke(changed) ?? changed;
        // The same path under another camera: trek's stick is turned by the look the player steered by, the camera drawn after the tick
        // as played, which is the one trek's step turned it by.
        if (TapeSamePath)
        {
            var look = new Vector2(tick.Check.Aim.X - tick.Check.Eye.X, tick.Check.Aim.Z - tick.Check.Eye.Z);
            Session.Trek.SteerBy = tick.Check.Mode == GameMode.Trek && look.LengthSquared() > 1e-8f ? Vector2.Normalize(look) : null;
        }
        return tape.Settings;
    }

    /// <summary>
    /// Replaying, trek's stick is turned by the look the tape's camera had rather than the replay's own, so under a camera changed since
    /// (or other numbers, <see cref="TapeRetune"/>) he walks the path he walked as played, and the cameras can be compared over it.
    /// </summary>
    public bool TapeSamePath { get; set; }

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

        public PlayerInput Tick(PlaythroughHost host, Battle battle) => new(Vector2.Zero);
    }
}
