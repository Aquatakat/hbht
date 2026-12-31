using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu's model with made-up values in it, for the editor to show the menu over (docs/systems/menus.md#seen-in-the-editor). It steps, comes and goes, and has a cursor to move, as the game's do.
/// </summary>
/// <param name="values">Every value its kind has, by name (<see cref="MenuModels"/>).</param>
/// <param name="lists">Every list, by name, each row with its values.</param>
public sealed class MenuSample(MenuKind kind, IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> lists) : IMenuModel
{
    /// <summary>How many ticks it stays gone before it comes back, as it's replayed.</summary>
    public const int Rest = 20;

    private readonly Dictionary<string, int> _cursors = [];
    // The tick it had wholly faded out at, as it's replayed.
    private int? _goneAt;
    private bool _comesBack;

    public MenuKind Kind => kind;

    public int Ticks { get; private set; }

    public bool Shown { get; private set; } = true;

    public int ShownFrom { get; private set; }

    public int StartedFrom { get; private set; }

    public int Version { get; private set; } = 1;

    public object? Value(string name) => values[name];

    public int Rows(string list) => lists[list].Count;

    public int Cursor(string list) => _cursors.GetValueOrDefault(list);

    public object? Value(string list, int row, string name) => lists[list][row][name];

    /// <summary>Puts a list's cursor on a row, as pointing at it does in the game, where it has one.</summary>
    public void PointAt(string list, int row)
    {
        if (MenuModels.Of(kind).List(list) is not { HasCursor: true } || row < 0 || row >= Rows(list) || Cursor(list) == row)
            return;
        _cursors[list] = row;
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

    public static IReadOnlyList<MenuSituation> Of(MenuKind kind) => kind switch
    {
        MenuKind.Conversation => Conversation,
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

    /// <summary>The first with a portrait who isn't the player.</summary>
    private static RecordId? SomeoneBut(PluginSet plugins, RecordId? player) => plugins.IdsOf(RecordTypes.Entity).Where(e => e != player && PortraitOf(plugins, e) is not null).Cast<RecordId?>().FirstOrDefault();

    private static RecordId? PortraitOf(PluginSet plugins, RecordId entity) => RecordId.TryParse(plugins.PeekString(entity, "portrait"), out var portrait) ? portrait : null;
}
