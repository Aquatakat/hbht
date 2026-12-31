using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// Where a menu's tracks are, and those of the parts it holds, and the transition that sends them somewhere, by the tick (docs/systems/menus.md#tracks). For the pause menu it's the core's, which says by it
/// when presses are taken and when the menu has closed, whatever its style and whatever draws it; any other menu's is its <see cref="MenuRun"/>'s. It always gets there: a transition that the menu hasn't got takes
/// no time, and none takes more than <see cref="MenuTransition.Longest"/>.
/// </summary>
public sealed class MenuTracks
{
    private readonly Dictionary<string, Line> _lines = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, MenuTransition> _transitions;
    private readonly List<Line> _going = [];
    private readonly List<Line> _round = [];
    private bool _isClosing;

    /// <summary>The transitions of a menu that comes up and goes in one way.</summary>
    internal static string[] Opening { get; } = ["opening"];
    internal static string[] Closing { get; } = ["closing"];

    /// <param name="menu">The menu, or null for none, whose tracks are none and whose transitions take no time.</param>
    public MenuTracks(PluginSet plugins, MenuRecord? menu)
    {
        _transitions = menu?.Transitions ?? new Dictionary<string, MenuTransition>();
        if (menu is null)
            return;
        var left = MenuRecord.MostInAll;
        Add(menu, "", []);
        _round.AddRange(_lines.Values.Where(l => l.Round > 0));

        // Whatever the style is, so that a menu opens in as long in all of them.
        void Add(MenuRecord of, string prefix, List<RecordId> within)
        {
            foreach (var (name, track) in of.Tracks ?? new Dictionary<string, MenuTrack>())
            {
                if (track is { Stops.Count: > 0 } or { Round: > 0 })
                    _lines[prefix + name] = new Line(track);
            }
            foreach (var (name, element) in of.Elements ?? new Dictionary<string, MenuElement>())
            {
                if (--left > 0 && within.Count < MenuRecord.MostDeep && element.Menu is { Type: RecordTypes.Menu } id && id != of.Id && !within.Contains(id)
                    && plugins.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part } part)
                    Add(part, $"{prefix}{name}.", [.. within, of.Id]);
            }
        }
    }

    /// <summary>The transition it's in or was in last, by its name, or null for one that the menu hasn't got.</summary>
    public string? Transition { get; private set; }

    /// <summary>How many ticks ago that began.</summary>
    public int Ticks { get; private set; }

    /// <summary>Whether everything the transition moves is where it's going.</summary>
    public bool HasArrived => _going.TrueForAll(l => l.Position == l.Goal && l.Wait <= 0);

    /// <summary>Whether presses are taken, by the transition it's in: never while it's closing.</summary>
    public bool Takes => !_isClosing && (Transition is not null && _transitions[Transition].Input is { } input ? Ticks >= Math.Min(input, MenuTransition.Longest) : HasArrived);

    /// <summary>Whether the menu comes up while the world darkens, or goes while it brightens, by the transition it's in.</summary>
    public bool IsMeanwhile => Transition is not null && _transitions[Transition].Meanwhile;

    /// <summary>Whether there's any track that goes anywhere.</summary>
    public bool IsMoving => !HasArrived;

    /// <summary>Begins the first of some transitions that the menu has. With none of them, it's done already, wherever its tracks are.</summary>
    public void Begin(bool isClosing, params ReadOnlySpan<string> names)
    {
        (_isClosing, Transition, Ticks) = (isClosing, null, 0);
        _going.Clear();
        foreach (var name in names)
        {
            if (_transitions.GetValueOrDefault(name) is not { } its)
                continue;
            Transition = name;
            foreach (var move in its.Moves ?? [])
            {
                if (move?.Track is { } track && _lines.TryGetValue(track, out var line) && line.Go(move) && !_going.Contains(line))
                    _going.Add(line);
            }
            return;
        }
    }

    /// <summary>Puts those that go round by themselves where they are so many ticks after the menu came up.</summary>
    internal void GoRound(int ticks)
    {
        foreach (var line in _round)
            line.GoRound(ticks);
    }

    /// <summary>Whether any goes round by itself, and so is never still.</summary>
    internal bool HasRound => _round.Count > 0;

    /// <summary>A tick of it.</summary>
    public void Step()
    {
        Ticks++;
        foreach (var line in _lines.Values)
            line.Step(isOver: Ticks >= MenuTransition.Longest);
    }

    /// <summary>Whether there's a track by a name, that of the elements whose parts it's in before it: <c>scroll.unroll</c>.</summary>
    public bool Has(string track) => _lines.ContainsKey(track);

    /// <summary>Where a track is, or 0 for one there isn't.</summary>
    public float Position(string track) => _lines.TryGetValue(track, out var line) ? line.Position : 0;

    /// <summary>The stop a track is going to or is at, or null for none yet.</summary>
    public string? Toward(string track) => _lines.GetValueOrDefault(track)?.To;

    /// <summary>The animation that a scene on a track plays where that is, and which of its frames, or null where it plays none.</summary>
    /// <param name="most">A stop that it goes no further along than, or null.</param>
    public (MenuTrackPiece Piece, float Frame)? Plays(string track, string? most) => _lines.GetValueOrDefault(track)?.Plays(most);

    /// <summary>How long a track stays at each end as it's swept.</summary>
    private const int SweepRest = 45;

    /// <summary>Puts every track somewhere for a part that's looked at by itself, which nothing sends along.</summary>
    /// <param name="ticks">How far into going from its first stop to its last and back, over and over, or null for at the last.</param>
    internal void Sweep(int? ticks)
    {
        foreach (var line in _lines.Values)
        {
            if (line.Round > 0)
                continue;
            var (first, last) = line.Ends;
            var span = last.Value - first.Value;
            var into = ticks % (2 * (span + SweepRest)) ?? span;
            var isBack = into >= span + SweepRest;
            line.Put(isBack ? Math.Max(first.Value, last.Value - (into - span - SweepRest)) : Math.Min(last.Value, first.Value + into), isBack ? first.Key : last.Key, isBack);
        }
    }

    private sealed class Line
    {
        private readonly MenuTrack _track;
        private readonly IReadOnlyList<MenuTrackPiece> _out, _back;
        private bool _isBack;

        public Line(MenuTrack track)
        {
            (_track, Round) = (track, Math.Min(track.Round ?? 0, MenuRecord.Longest));
            Position = Goal = Round > 0 ? 0 : track.Stops!.Values.Min();
            _out = [.. (track.Out ?? []).OrderBy(p => p.At)];
            _back = [.. (track.Back ?? []).OrderBy(p => p.At)];
        }

        /// <summary>How many ticks it goes round in, or 0 for one that's sent along.</summary>
        public int Round { get; }

        public void GoRound(int ticks) => Position = Goal = Math.Max(ticks, 0) % Round;

        public float Position { get; private set; }
        public float Goal { get; private set; }
        public string? To { get; private set; }
        public int Wait { get; private set; }

        /// <summary>Sends it somewhere. False for a stop that it hasn't got, which only a menu that's refused asks for.</summary>
        public bool Go(MenuMove move)
        {
            if (Round > 0 || move.To is null || !_track.Stops!.TryGetValue(move.To, out var to))
                return false;
            if (move.From is { } from && _track.Stops.TryGetValue(from, out var start))
                Position = start;
            (Goal, To, Wait) = (to, move.To, Math.Clamp(move.Wait, 0, MenuTransition.Longest));
            _isBack = Goal < Position;
            return true;
        }

        public void Step(bool isOver)
        {
            if (isOver)
                (Position, Wait) = (Goal, 0);
            else if (Wait > 0)
                Wait--;
            else
                Position = _isBack ? Math.Max(Position - 1, Goal) : Math.Min(Position + 1, Goal);
        }

        /// <summary>Its least stop and its furthest.</summary>
        public (KeyValuePair<string, int> First, KeyValuePair<string, int> Last) Ends => (_track.Stops!.MinBy(s => s.Value), _track.Stops!.MaxBy(s => s.Value));

        public void Put(float at, string toward, bool isBack) => (Position, Goal, To, Wait, _isBack) = (at, at, toward, 0, isBack);

        public (MenuTrackPiece, float)? Plays(string? most)
        {
            var at = most is not null && _track.Stops?.TryGetValue(most, out var end) == true ? Math.Min(Position, end) : Position;
            if (_isBack && _back.Count > 0)
            {
                // A closing's animations go on from the highest place down.
                var falling = _back[^1];
                for (var i = _back.Count - 1; i >= 0 && _back[i].At >= at; i--)
                    falling = _back[i];
                return (falling, falling.From + Math.Max(0, falling.At - at));
            }
            if (_out.Count == 0)
                return null;
            var rising = _out[0];
            foreach (var piece in _out)
            {
                if (piece.At <= at)
                    rising = piece;
            }
            return (rising, rising.From + Math.Max(0, at - rising.At));
        }
    }
}
