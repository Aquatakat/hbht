using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu's model with made-up values in it, for the editor to show the menu over (docs/systems/menus.md#seen-in-the-editor). It steps, comes and goes, and has a cursor to move, as the game's do.
/// </summary>
/// <param name="values">Every value its kind has, by name (<see cref="MenuModels"/>).</param>
/// <param name="lists">Every list, by name, each row with its values.</param>
/// <param name="moves">What the moving values among those are so many ticks in, or null for a kind with none.</param>
/// <param name="map">The minimap, for a kind that has one.</param>
public sealed class MenuSample(MenuKind kind, IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> lists,
    Func<string, int, float>? moves = null, IMinimap? map = null) : IMenuModel
{
    /// <summary>How many ticks it stays gone before it comes back, as it's replayed.</summary>
    public const int Rest = 20;

    /// <summary>More rows than any made-up list has.</summary>
    public const int MostRows = 10_000;

    private readonly Dictionary<string, int> _cursors = [];
    private IReadOnlyDictionary<string, object?> _values = values;
    private IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> _lists = lists;
    private Func<string, int, float>? _moves = moves;
    // The tick it had wholly faded out at, as it's replayed.
    private int? _goneAt;
    private bool _comesBack;
    // How long what moves by itself has.
    private int _moved;

    public MenuKind Kind => kind;

    /// <summary>Whether what moves by itself does.</summary>
    public bool Moves => _moves is not null;

    /// <summary>Whether that's held where it is.</summary>
    public bool IsHeld { get; set; }

    /// <summary>Holds what moves by itself as it was to begin with, for a picture that's the same each time.</summary>
    public void HoldAtStart() => (IsHeld, _moved) = (true, 0);

    public IMinimap? Map { get; private set; } = map;

    public float Moving(string name) => _moves?.Invoke(name, _moved) ?? throw new ArgumentException($"Nothing called {name} moves.", nameof(name));

    public int Ticks { get; private set; }

    public bool Shown { get; private set; } = true;

    public int ShownFrom { get; private set; }

    public int StartedFrom { get; private set; }

    public int Version { get; private set; } = 1;

    public object? Value(string name) => MenuModels.Of(kind).Value(name) is { IsMoving: true } ? Moving(name) : _values[name];

    public int Rows(string list) => _lists[list].Count;

    public int Cursor(string list) => _cursors.GetValueOrDefault(list);

    public object? Value(string list, int row, string name) => _lists[list][row][name];

    /// <summary>Puts a list's cursor on a row, as pointing at it does in the game, where it has one.</summary>
    public void PointAt(string list, int row)
    {
        if (MenuModels.Of(kind).List(list) is not { HasCursor: true } || row < 0 || row >= Rows(list) || Cursor(list) == row)
            return;
        _cursors[list] = row;
        Version++;
    }

    /// <summary>Puts the cursor of its first list that has one on a row, counted from 0, or as near as there is. Whether it has one.</summary>
    public bool PointAt(int row)
    {
        if (MenuModels.Of(kind).Lists.FirstOrDefault(l => l.HasCursor && Rows(l.Name) > 0) is not { } list)
            return false;
        PointAt(list.Name, Math.Clamp(row, 0, Rows(list.Name) - 1));
        return true;
    }

    /// <summary>Has it be another of its kind from now on, so that what its menu glides does.</summary>
    public void Become(MenuSample other)
    {
        (_values, _lists, _moves, Map, _moved) = (other._values, other._lists, other._moves, other.Map, 0);
        _cursors.Clear();
        Version++;
    }

    /// <summary>Has it go, and come back once it's gone.</summary>
    public void Replay()
    {
        if (Shown)
            (Shown, ShownFrom) = (false, Ticks);
        (_comesBack, _goneAt) = (true, null);
    }

    /// <summary>A 60 Hz tick.</summary>
    /// <param name="isFading">Whether its menu is still coming or going.</param>
    public void Step(bool isFading)
    {
        Ticks++;
        if (!IsHeld)
            _moved++;
        if (!_comesBack || isFading)
            return;
        _goneAt ??= Ticks;
        if (Ticks - _goneAt < Rest)
            return;
        (_comesBack, Shown, ShownFrom, StartedFrom) = (false, true, Ticks, Ticks);
        _cursors.Clear();
        Version++;
    }
}

/// <summary>Something a kind of menu may have to show, for its author to see it with.</summary>
/// <param name="Key">What a command calls it: <c>long-line</c>.</param>
/// <param name="Label">What the editor does.</param>
/// <param name="Make">Its values, over the plugins that have the pictures.</param>
public sealed record MenuSituation(string Key, string Label, Func<PluginSet, MenuSample> Make);

/// <summary>What each kind of menu is shown with in the editor, the first of them unless another's picked. A new kind's go here.</summary>
public static class MenuSituations
{
    private static readonly string[] Answers =
    [
        "I'm looking for the old mill.",
        "Is it always this quiet here?",
        "Someone at the inn told me that you know the hills better than anyone, and that you might take us over them before the snow comes.",
        "What have you got there?",
        "Have you seen anyone else on the road today?",
        "Tell me about the tower.",
        "We could use another hand.",
        "I have to go.",
    ];

    private const string Short = "Mind the third step. It's loose.", Long = "They say the lake was a valley once, with a village in it and a road through to the coast. My grandmother swore that on a still night "
        + "you could hear the bell. I never have. But I don't fish the north end after dark, and I'd not take it kindly if you laughed. Go and stand there yourself, some evening when there's no wind, and then "
        + "come back and tell me what you heard.";

    private static readonly MenuSituation[] Conversation =
    [
        new("choices", "A line with choices", p => Talk(p, Short, 3)),
        new("short-line", "A short line", p => Talk(p, Short)),
        new("long-line", "A long line", p => Talk(p, Long)),
        new("choices-alone", "Choices alone, after the line", p => Talk(p, Short, 3, isAlone: true)),
        new("most-choices", "The most choices", p => Talk(p, Short, Answers.Length)),
        new("no-portrait", "Someone with no portrait", p => Talk(p, Short, name: "Ferrywoman", hasPortrait: false)),
        new("long-name", "A long name", p => Talk(p, Short, name: "Theodosia Marchbanks of the Lower Meadows")),
        new("sign", "A sign, which no one says", p => Talk(p, "TO THE FERRY\nRing twice, and wait.", name: "", hasPortrait: false)),
    ];

    private static readonly MenuSituation[] TrekHud =
    [
        new("day", "By day, with the portraits up", p => Trek(p)),
        new("night", "By night", p => Trek(p, hour: 1.5f)),
        new("dusk", "At dusk", p => Trek(p, hour: 21.4f)),
        new("portraits-down", "The portraits down", p => Trek(p, isRaised: false)),
        new("minimap", "The minimap, whole", p => Trek(p, hasMap: true)),
        new("minimap-small", "The minimap, small", p => Trek(p, hasMap: true, isRaised: false)),
        new("cave", "In a cave", p => Trek(p, isCave: true)),
        new("party-of-one", "A party of one", p => Trek(p, party: 1)),
        new("party-of-four", "A party of four", p => Trek(p, party: 4)),
        new("hurt", "Someone hurt", p => Trek(p, health: [0.2f])),
        new("dead", "Someone dead", p => Trek(p, health: [1, 0])),
    ];

    private static readonly MenuSituation[] Popup =
    [
        new("message", "A message", _ => Pop("There's nothing in it.")),
        new("long-message", "A long message", _ => Pop("The well is dry. Someone has let a rope down it, and at the foot of that there's a lantern, still warm.")),
        new("question", "A question", _ => Pop("Do you want to climb down?", room: 180, answers: 2)),
        new("long-question", "A long question", _ => Pop("The rope is old, and it's a long way to the foot of the well. Do you want to climb down all the same?", room: 180, answers: 2)),
        new("most-answers", "A question with many answers", _ => Pop("Who goes first?", room: 180, answers: Answers.Length)),
        new("damage", "What a trap did", _ => Pop("The rope broke!\nMaren took 12 points of damage.", isDamage: true)),
        new("most-damage", "What a trap did to four", _ => Pop("The rope broke!\nMaren took 12 points of damage.\nTheodosia took 9 points of damage.\nWill took 7 points of damage.\nOdo took 15 points of damage.", isDamage: true)),
        new("made", "How making something went", _ => Pop("You've plaited a fine new rope.", about: PopupAbout.Making)),
        new("must-take", "What must be taken", _ => Pop("There's something here that you can't leave behind.", MenuMessage.MustTakeWidth, about: PopupAbout.MustTake)),
        new("menu-question", "A question in the pause menu", _ => Pop("Do you want to leave the rest of the rope?", answers: 2, about: PopupAbout.Question)),
        new("warning", "A question that says what would be lost", _ => Pop("The rope will be gone.", answers: 3, about: PopupAbout.Warning)),
        new("save-question", "The save screen's question", _ => Pop("Is this the one to save over?", answers: 2, about: PopupAbout.Save)),
        new("amount", "How many to sell or drop", _ => Pop("How many of the lanterns do you want to sell?", 160, answers: 5, about: PopupAbout.Amount)),
    ];

    private static readonly IReadOnlyList<MenuSituation> Theatre =
    [
        new("some-seen", "Some that have been seen", _ => Films(4, seen: 2)),
        new("none-seen", "None that has been seen", _ => Films(4, seen: 0)),
        new("one", "Only one", _ => Films(1, seen: 1)),
        new("many", "More than there's room for", _ => Films(24, seen: 20)),
    ];

    private static readonly string[] Titles = ["The Lantern", "The Well", "Over the Hills Before the Snow", "The Old Mill", "What the Lake Took"];

    private static MenuSample Films(int count, int seen) => new(MenuKind.Theatre, new Dictionary<string, object?>(), new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
    {
        [MenuModels.Films] = [.. Enumerable.Range(0, count).Select(i => new Dictionary<string, object?>
        {
            [MenuModels.FilmText] = i >= seen ? TheatreRow.Dashes : i < Titles.Length ? Titles[i] : $"{Titles[i % Titles.Length]}, part {i / Titles.Length + 1}",
            [MenuModels.FilmSeen] = i < seen,
            [MenuModels.FilmNumber] = i + 1,
        })],
    });

    private static MenuSample Pop(string text, int room = MenuMessage.MaxWidth, int answers = 0, bool isDamage = false, PopupAbout about = PopupAbout.Anything) => new(MenuKind.Popup, new Dictionary<string, object?>
    {
        [MenuModels.PopupText] = text,
        [MenuModels.PopupLines] = text.Split('\n').Length,
        [MenuModels.PopupRoom] = isDamage ? MenuRecord.Furthest : room,
        [MenuModels.PopupDamage] = isDamage,
        [MenuModels.PopupSubject] = (isDamage ? PopupAbout.Trap : about).ToString(),
    }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
    {
        [MenuModels.Choices] = [.. Answers.Take(answers).Select((a, i) => new Dictionary<string, object?> { [MenuModels.ChoiceText] = a, [MenuModels.ChoiceNumber] = i + 1 })],
    });

    public static IReadOnlyList<MenuSituation> Of(MenuKind kind) => kind switch
    {
        MenuKind.Conversation => Conversation,
        MenuKind.TrekHud => TrekHud,
        MenuKind.Popup => Popup,
        MenuKind.Theatre => Theatre,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of menu has nothing made up to show."),
    };

    public static MenuSituation? Find(MenuKind kind, string key) => Of(kind).FirstOrDefault(s => s.Key == key);

    /// <summary>The first situation that a menu draws something of a look's in while a style is picked, or the first of all where it does in none.</summary>
    public static MenuSituation With(PluginSet plugins, MenuRecord menu, RecordId look, MenuStyleRecord? style = null)
    {
        foreach (var situation in Of(menu.Kind))
        {
            var run = new MenuRun(plugins, situation.Make(plugins), menu, style);
            run.Update();
            if (run.Pieces.Any(p => p.Look?.Id == look))
                return situation;
        }
        return Of(menu.Kind)[0];
    }

    /// <summary>A menu with only a look in it, for one that no menu uses: its box, a portrait as it has pictures, and in its colour a line and rows with a cursor. Null for one with nothing to show yet.</summary>
    public static MenuRecord? PlainOf(MenuLookRecord look)
    {
        var elements = new Dictionary<string, MenuElement> { ["plain"] = new(At: new(0.5f, 0.5f), Width: MenuSize.Pixels(200), Stack: MenuStack.Column, Gap: 14) };
        if (look.Box is not null || look.Slices is not null)
            elements["box"] = new("plain", Width: MenuSize.Fill, Height: MenuSize.Pixels(56), Look: look.Id);
        if (look.Picture is not null)
        {
            elements["picture"] = new("plain", Width: MenuSize.Pixels(64), Height: MenuSize.Pixels(64), Look: look.Id,
                Image: new MenuValue<RecordId>(MenuModels.SpeakerPortrait, MenuImages.NoPortrait));
        }
        if (look.Color is not null)
        {
            elements["line"] = new("plain", 1, Width: MenuSize.Fill, Look: look.Id, Text: $"{{{MenuModels.Line}}}", Wrap: true);
            elements["rows"] = new("plain", 2, Width: MenuSize.Fill, Stack: MenuStack.Column, Gap: 4, Rows: new MenuRows(MenuModels.Choices, "choice"));
            elements["row"] = new("rows", Width: MenuSize.Fill, Look: look.Id, Text: $"{{choice.{MenuModels.ChoiceText}}}", Wrap: true);
        }
        return elements.Count == 1 ? null : new MenuRecord(RecordId.Named(RecordTypes.Menu, "plain"), MenuKind.Conversation, MenuResolution.Lines, elements);
    }

    /// <param name="name">What whoever says it is called, or null for the name of someone in the game.</param>
    /// <param name="isAlone">Whether the player has read the line, and has the choices up alone.</param>
    private static MenuSample Talk(PluginSet plugins, string line, int choices = 0, string? name = null, bool hasPortrait = true, bool isAlone = false)
    {
        var player = plugins.TrySingleton<NewGameRecord>()?.Leader;
        var who = isAlone ? player : SomeoneBut(plugins, player);
        return new MenuSample(MenuKind.Conversation, new Dictionary<string, object?>
        {
            [MenuModels.Line] = line,
            [MenuModels.Speaking] = !isAlone,
            [MenuModels.SpeakerName] = name ?? (who is { } id ? plugins.PeekString(id, "name") : null) ?? "Someone",
            [MenuModels.SpeakerPortrait] = hasPortrait && who is { } shown ? PortraitOf(plugins, shown) : null,
        }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Choices] = [.. Answers.Take(choices).Select((text, i) => new Dictionary<string, object?> { [MenuModels.ChoiceText] = text, [MenuModels.ChoiceNumber] = i + 1 })],
        });
    }

    /// <summary>How long a turn of the camera takes, and an hour of the day, where they go by themselves: slow enough to follow, and soon enough to be seen to move.</summary>
    private const int TurnTicks = 16 * Cadence.TicksPerSecond, HourTicks = 6 * Cadence.TicksPerSecond;

    /// <param name="health">How much of theirs the party has, in order, and all of it past the last.</param>
    private static MenuSample Trek(PluginSet plugins, float hour = 10, bool isRaised = true, bool hasMap = false, bool isCave = false, int party = 3, float[]? health = null)
    {
        var map = hasMap ? SampleMap.Of(plugins) : null;
        var player = plugins.TrySingleton<NewGameRecord>()?.Leader;
        List<RecordId?> who = [player, .. plugins.IdsOf(RecordTypes.Entity).Where(e => e != player && PortraitOf(plugins, e) is not null).DistinctBy(e => PortraitOf(plugins, e)).Take(party - 1)];
        var whole = (int)hour;
        return new MenuSample(MenuKind.TrekHud, new Dictionary<string, object?>
        {
            [MenuModels.Raised] = isRaised,
            [MenuModels.Outdoors] = !isCave && map is null,
            [MenuModels.Sky] = !isCave,
            [MenuModels.Minimap] = map is not null,
            [MenuModels.Time] = $"{whole:00}:{(int)((hour - whole) * 60):00}",
            [MenuModels.Date] = plugins.TrySingleton<CalendarRecord>()?.Seasons is [var season, ..] ? season.First : "",
            [MenuModels.MoonPhase] = 2,
            [MenuModels.MoonWaxing] = true,
            [MenuModels.MoonPicture] = TrekHudModel.PictureOf((2, true)),
            [MenuModels.Gold] = 1250,
        }, new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>
        {
            [MenuModels.Party] = [.. Enumerable.Range(0, Characters.Party.MaxSize).Select(i => Member(i, i < party ? who.ElementAtOrDefault(i) : null, health is not null && i < health.Length ? health[i] : 1))],
        }, Moving, map);

        // The time's text stays, as a menu isn't laid out again for what moves.
        float Moving(string name, int ticks)
        {
            // Not from due north, so that the letters are seen not to stand still.
            var heading = (30 + ticks * 360f / TurnTicks) % 360;
            var (east, north) = MathF.SinCos(heading * (MathF.PI / 180));
            return name switch
            {
                MenuModels.Hour => (hour + (float)ticks / HourTicks) % 24,
                MenuModels.Heading => heading,
                MenuModels.HeadingNorth => north,
                MenuModels.HeadingEast => east,
                MenuModels.HeadingSouth => -north,
                _ => -east,
            };
        }

        IReadOnlyDictionary<string, object?> Member(int place, RecordId? id, float share)
        {
            var isThere = place < party;
            var most = isThere ? 40 - 6 * place : 0;
            var now = (int)MathF.Ceiling(most * share);
            return new Dictionary<string, object?>
            {
                [MenuModels.MemberThere] = isThere,
                [MenuModels.MemberName] = isThere ? (id is { } entity ? plugins.PeekString(entity, "name") : null) ?? "Someone" : "",
                [MenuModels.MemberPortrait] = id is { } shown ? PortraitOf(plugins, shown) : null,
                [MenuModels.MemberHealth] = most > 0 ? (float)now / most : 0f,
                [MenuModels.MemberHealthNow] = now,
                [MenuModels.MemberHealthMost] = most,
                [MenuModels.MemberDead] = isThere && now == 0,
                [MenuModels.MemberNumber] = place + 1,
            };
        }
    }

    /// <summary>The largest minimap there is, with the player halfway along its largest part, all of which has been seen.</summary>
    private sealed record SampleMap(MapSetRecord Set, int? Section) : IMinimap
    {
        public bool IsSeen(int section) => true;

        public static SampleMap? Of(PluginSet plugins)
        {
            if (plugins.All<MapSetRecord>(RecordTypes.MapSet).Where(s => s.Minimap is { Sections.Count: > 0 }).MaxBy(s => s.Minimap!.Sections.Count) is not { } set)
                return null;
            var part = set.Minimap!.Sections.Index().GroupBy(s => s.Item.Group).MaxBy(g => g.Count())!.ToList();
            return new(set, part[part.Count / 2].Index);
        }
    }

    /// <summary>The first with a portrait who isn't the player.</summary>
    private static RecordId? SomeoneBut(PluginSet plugins, RecordId? player) => plugins.IdsOf(RecordTypes.Entity).Where(e => e != player && PortraitOf(plugins, e) is not null).Cast<RecordId?>().FirstOrDefault();

    private static RecordId? PortraitOf(PluginSet plugins, RecordId entity) => RecordId.TryParse(plugins.PeekString(entity, "portrait"), out var portrait) ? portrait : null;
}
