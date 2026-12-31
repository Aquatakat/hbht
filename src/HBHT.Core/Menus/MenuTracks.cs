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
    private bool _isClosing;

    /// <param name="menu">The menu, or null for none, whose tracks are none and whose transitions take no time.</param>
    public MenuTracks(PluginSet plugins, MenuRecord? menu)
    {
        _transitions = menu?.Transitions ?? new Dictionary<string, MenuTransition>();
        if (menu is null)
            return;
        var left = MenuRecord.MostInAll;
        Add(menu, "", []);

        // Whatever the style is, so that a menu opens in as long in all of them.
        void Add(MenuRecord of, string prefix, List<RecordId> within)
        {
            foreach (var (name, track) in of.Tracks ?? new Dictionary<string, MenuTrack>())
            {
                if (track?.Stops is { Count: > 0 })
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
    public bool Takes => !_isClosing && (Transition is not null && _transitions[Transition].Input is { } input ? Ticks >= input : HasArrived);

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

    /// <summary>Puts a track at a place on it, as one that's looked at by itself is.</summary>
    internal void Put(string track, float at, string? toward)
    {
        if (_lines.TryGetValue(track, out var line))
            line.Put(at, toward);
    }

    private sealed class Line
    {
        private readonly MenuTrack _track;
        private readonly IReadOnlyList<MenuTrackPiece> _out, _back;
        private bool _isBack;

        public Line(MenuTrack track)
        {
            _track = track;
            Position = Goal = track.Stops.Values.Min();
            _out = [.. (track.Out ?? []).OrderBy(p => p.At)];
            _back = [.. (track.Back ?? []).OrderBy(p => p.At)];
        }

        public float Position { get; private set; }
        public float Goal { get; private set; }
        public string? To { get; private set; }
        public int Wait { get; private set; }

        /// <summary>Sends it somewhere. False for a stop that it hasn't got, which only a menu that's refused asks for.</summary>
        public bool Go(MenuMove move)
        {
            if (move.To is null || !_track.Stops.TryGetValue(move.To, out var to))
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

        public void Put(float at, string? toward)
        {
            _isBack = toward is not null && _track.Stops.TryGetValue(toward, out var to) && to < at;
            (Position, Goal, To, Wait) = (at, at, toward, 0);
        }

        public (MenuTrackPiece, float)? Plays(string? most)
        {
            var at = most is not null && _track.Stops.TryGetValue(most, out var end) ? Math.Min(Position, end) : Position;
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
