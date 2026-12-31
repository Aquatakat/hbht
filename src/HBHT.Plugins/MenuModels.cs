using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>What sort of thing a value of a menu's model is.</summary>
public enum MenuValueKind
{
    /// <summary>Words, which a text shows.</summary>
    Text,
    /// <summary>Something that's so or not, which a gate goes by.</summary>
    Flag,
    /// <summary>A picture, or none.</summary>
    Image,
    /// <summary>A whole number, which a text shows.</summary>
    Number,
    /// <summary>A number that needn't be whole, such as a share or an angle. No text shows it, but a size, a place or a colour can go by it.</summary>
    Measure,
}

/// <summary>A value a menu's model has.</summary>
/// <param name="Name">What a menu calls it: <c>speaker.name</c>.</param>
/// <param name="Description">What it is, for a mod's author.</param>
/// <param name="IsMoving">
/// Whether it changes all the time, and so is read as the menu is drawn, which isn't laid out again for it. Only what's drawn without laying out can go by it (<see cref="MenuModels.TakesMoving"/>).
/// </param>
public sealed record MenuValueInfo(string Name, MenuValueKind Kind, string Description, bool IsMoving = false)
{
    /// <summary>Whether it's where one of the menu's own tracks is (<see cref="MenuRecord.Tracks"/>), and not the model's.</summary>
    public bool IsTrack { get; init; }

    /// <summary>Whether a number can go by it, by stops or as it is: a number, or a flag, which is 0 or 1.</summary>
    public bool IsNumeric => Kind is MenuValueKind.Number or MenuValueKind.Measure or MenuValueKind.Flag;
}

/// <summary>A list a menu's model has.</summary>
/// <param name="HasCursor">Whether one of its rows is the one chosen, which pointing at a row changes and a click takes.</param>
/// <param name="Values">What each row has. In a menu they come after what the element calls a row: <c>choice.text</c>.</param>
public sealed record MenuListInfo(string Name, string Description, bool HasCursor, IReadOnlyList<MenuValueInfo> Values);

/// <summary>
/// What a kind of menu can show (docs/systems/menus.md#models): all that the core tells a menu, by name. It's declared here alone, for what checks a menu, its schema, the editor,
/// the docs and the core, which fills it in.
/// </summary>
/// <param name="What">What a menu of the kind is, in a few words.</param>
/// <param name="HasMap">Whether an element can show the minimap (<see cref="MenuElement.Map"/>).</param>
public sealed record MenuModel(MenuKind Kind, string What, IReadOnlyList<MenuValueInfo> Values, IReadOnlyList<MenuListInfo> Lists, bool HasMap = false)
{
    public MenuValueInfo? Value(string name) => Values.FirstOrDefault(v => v.Name == name);

    public MenuListInfo? List(string name) => Lists.FirstOrDefault(l => l.Name == name);
}

/// <summary>Every kind of menu's model.</summary>
public static class MenuModels
{
    /// <summary>The conversation's names, as the core fills them in.</summary>
    public const string Line = "line", Speaking = "speaking", SpeakerName = "speaker.name", SpeakerPortrait = "speaker.portrait", Choices = "choices", ChoiceText = "text", ChoiceNumber = "number";

    /// <summary>The trek HUD's.</summary>
    public const string Raised = "raised", Outdoors = "outdoors", Sky = "sky", Minimap = "minimap", Heading = "heading", HeadingNorth = "heading.north", HeadingEast = "heading.east",
        HeadingSouth = "heading.south", HeadingWest = "heading.west", Hour = "time.hour", Time = "time", Date = "date", MoonPhase = "moon.phase", MoonWaxing = "moon.waxing", MoonPicture = "moon.picture",
        Gold = "gold", Party = "party", MemberThere = "there", MemberName = "name", MemberPortrait = "portrait", MemberHealth = "health", MemberHealthNow = "health.now",
        MemberHealthMost = "health.most", MemberDead = "dead", MemberNumber = "number";

    /// <summary>A popup's, with <see cref="Choices"/>.</summary>
    public const string PopupText = "text", PopupLines = "lines", PopupRoom = "room", PopupDamage = "damage";

    /// <summary>The pause menu's.</summary>
    public const string PauseShown = "shown", Tab = "tab", TabPosition = "tab.position", TabSystem = "tabs.system", TabParty = "tabs.party", TabWorld = "tabs.world", TabAlone = "tabs.alone",
        FramePosition = "frame.position", Dark = "dark", Journal = "journal";

    /// <summary>The game's own screens that a menu can hold (<see cref="MenuScreen"/>), which are all the pause menu's, with what each is.</summary>
    public static IReadOnlyList<(string Name, string Description)> Screens { get; } =
    [
        ("system", "The System tab."),
        ("party", "The Party tab, and what's in its place: loot, a shop, training, and what a battle came to."),
        ("world", "The World tab."),
        ("journal", "The journal, which comes up over the rest."),
    ];

    /// <summary>The properties of an element that a moving value can be in, as they're worked out as the menu is drawn, by their paths' first words.</summary>
    public static IReadOnlyList<string> TakesMoving { get; } = ["opacity", "tint", "shift", "orbit", "turn", "clip", "scene", "screen"];

    public static IReadOnlyList<MenuModel> All { get; } =
    [
        new(MenuKind.Conversation, "the conversation box",
        [
            new(Line, MenuValueKind.Text, "The line being said, which stays here while its choices are up alone."),
            new(Speaking, MenuValueKind.Flag, "Whether the line is up. It isn't while the choices are up alone, once the player has read a line said by whoever has the choices."),
            new(SpeakerName, MenuValueKind.Text, "The name of whoever is shown: who says the line, or the player's while the choices are up alone. Empty for a line no one says."),
            new(SpeakerPortrait, MenuValueKind.Image, "Their portrait, or none for someone without one."),
        ],
        [
            new(Choices, "The choices that can be taken now, none while a line is up by itself.", HasCursor: true,
            [
                new(ChoiceText, MenuValueKind.Text, "What the choice says."),
                new(ChoiceNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ]),
        new(MenuKind.TrekHud, "the trek HUD",
        [
            new(Raised, MenuValueKind.Flag, "Whether the party's portraits are up, and the minimap whole. B raises and lowers them, and walking lowers them."),
            new(Outdoors, MenuValueKind.Flag, "Whether the player is under an open sky, where there's a compass."),
            new(Sky, MenuValueKind.Flag, "Whether the sun and the moon can be told, which they can't in a cave."),
            new(Minimap, MenuValueKind.Flag, "Whether there's a piece of the minimap for where the player is."),
            new(Heading, MenuValueKind.Measure, "Which way the camera looks, in degrees clockwise from north, from 0 to 360.", IsMoving: true),
            new(HeadingNorth, MenuValueKind.Measure, "How far north the camera looks: 1 is north, 0 is east or west, and -1 south.", IsMoving: true),
            new(HeadingEast, MenuValueKind.Measure, "How far east it looks, from -1 to 1.", IsMoving: true),
            new(HeadingSouth, MenuValueKind.Measure, "How far south it looks, from -1 to 1.", IsMoving: true),
            new(HeadingWest, MenuValueKind.Measure, "How far west it looks, from -1 to 1.", IsMoving: true),
            new(Hour, MenuValueKind.Measure, "The hour of the day, from 0 to 24, in thirtieths: 6.5 is half past six in the morning.", IsMoving: true),
            new(Time, MenuValueKind.Text, "The time of day, by a clock of 24 hours: 06:30."),
            new(Date, MenuValueKind.Text, "The half of the season it is, as the World tab has it."),
            new(MoonPhase, MenuValueKind.Number, "The moon's phase: 0 is new, 1 a crescent, 2 a quarter and 3 full."),
            new(MoonWaxing, MenuValueKind.Flag, "Whether a crescent or a quarter is on its way to full."),
            new(MoonPicture, MenuValueKind.Image, "The game's picture of the moon as it is."),
            new(Gold, MenuValueKind.Number, "The party's gold."),
        ],
        [
            new(Party, "The party's four places, those with no one in them too.", HasCursor: false,
            [
                new(MemberThere, MenuValueKind.Flag, "Whether there's someone in it. If not, the rest is empty or 0."),
                new(MemberName, MenuValueKind.Text, "Their name."),
                new(MemberPortrait, MenuValueKind.Image, "Their portrait, or none."),
                new(MemberHealth, MenuValueKind.Measure, "How much of their health they have, from 0 to 1."),
                new(MemberHealthNow, MenuValueKind.Number, "Their hit points."),
                new(MemberHealthMost, MenuValueKind.Number, "The most hit points they can have."),
                new(MemberDead, MenuValueKind.Flag, "Whether they're dead."),
                new(MemberNumber, MenuValueKind.Number, "Which place it is, from 1."),
            ]),
        ], HasMap: true),
        new(MenuKind.Popup, "a popup",
        [
            new(PopupText, MenuValueKind.Text, "What it says or asks."),
            new(PopupLines, MenuValueKind.Number, "How many lines that has, before any is too long for its room."),
            new(PopupRoom, MenuValueKind.Number, "The widest that the game wants the text to be, in pixels of a screen of the original's: 150 for most, 180 for a question and 4096 for as wide as it is."),
            new(PopupDamage, MenuValueKind.Flag, "Whether it says what a trap did, with a line for each it hurt."),
        ],
        [
            new(Choices, "The answers to a question, none in a message.", HasCursor: true,
            [
                new(ChoiceText, MenuValueKind.Text, "What the answer says."),
                new(ChoiceNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ]),
        new(MenuKind.Pause, "the pause menu",
        [
            new(PauseShown, MenuValueKind.Flag, "Whether the menu itself is there: once the world has darkened, and until it has gone and the world brightens."),
            new(Tab, MenuValueKind.Number, "Which tab is open, or being gone to: 0 is System, 1 is Party and 2 is World."),
            new(TabPosition, MenuValueKind.Measure, "Where the tabs are, counted as tab is: 0.5 is halfway from System to Party.", IsMoving: true),
            new(TabSystem, MenuValueKind.Flag, "Whether there's a System tab."),
            new(TabParty, MenuValueKind.Flag, "Whether there's a Party tab, which is loot, a shop, training or what a battle came to as well."),
            new(TabWorld, MenuValueKind.Flag, "Whether there's a World tab, which there isn't in a battle."),
            new(TabAlone, MenuValueKind.Flag, "Whether the tab that's open is the only one."),
            new(FramePosition, MenuValueKind.Measure, "Where something round the tabs is, which is tab.position, or 1 where there's a tab alone, whichever that is.", IsMoving: true),
            new(Dark, MenuValueKind.Measure, "How far the world behind it has darkened, from 0 to 1.", IsMoving: true),
            new(Journal, MenuValueKind.Measure, "How far the World tab's journal has come up over the rest, from 0 to 1.", IsMoving: true),
        ], []),
        new(MenuKind.Part, "a part", [], []),
    ];

    /// <summary>The transitions that a kind of menu has, by the names the game begins them by.</summary>
    public static IReadOnlyList<string> TransitionsOf(MenuKind kind) => kind switch
    {
        MenuKind.Part => [],
        MenuKind.Pause => ["opening", "opening_system", "opening_party", "opening_world", "opening_alone", "closing", "closing_system", "closing_party", "closing_world", "closing_alone"],
        _ => ["opening", "closing"],
    };

    /// <summary>A kind's model.</summary>
    public static MenuModel Of(MenuKind kind) => All.First(m => m.Kind == kind);

    /// <summary>The kinds that the game shows a menu of, which its record names one for: all but parts, which others hold.</summary>
    public static IEnumerable<MenuModel> Used => All.Where(m => m.Kind != MenuKind.Part);

    /// <summary>What's known in a menu: what its kind's model has, in a part what it's told, and where its own tracks are.</summary>
    public static MenuModel For(MenuRecord menu)
    {
        var model = Of(menu.Kind);
        if (menu is { Kind: MenuKind.Part, Parameters.Count: > 0 })
            model = model with { Values = [.. model.Values, .. menu.Parameters.Where(p => p.Value is not null).Select(p => new MenuValueInfo(p.Key, p.Value.Kind, p.Value.Label ?? "", p.Value.Moves))] };
        return menu.Tracks is not { Count: > 0 } tracks ? model
            : model with { Values = [.. model.Values, .. tracks.Keys.Select(t => new MenuValueInfo(t, MenuValueKind.Measure, "Where one of the menu's tracks is.", IsMoving: true) { IsTrack = true })] };
    }
}

/// <summary>A piece of a menu's text: words as they are, or the name of what stands there.</summary>
public readonly record struct MenuTextPart(string Text, bool IsName);

/// <summary>A menu's text with names in braces in it: <c>"{choice.number}. {choice.text}"</c>.</summary>
public static class MenuTemplate
{
    /// <summary>The text's pieces, in order. What a name stands for is never looked through in its turn, so a line with a brace in it is just that.</summary>
    /// <param name="problem">What's wrong with its braces, or null.</param>
    public static IReadOnlyList<MenuTextPart> Parts(string text, out string? problem)
    {
        var parts = new List<MenuTextPart>();
        problem = null;
        for (var at = 0; at < text.Length;)
        {
            var open = text.IndexOfAny(['{', '}'], at);
            if (open < 0 || text[open] == '}' || text.IndexOf('}', open) is not (> 0 and var close))
            {
                if (open >= 0)
                    problem = text[open] == '{' ? "A { has no } after it." : "A } has no { before it.";
                parts.Add(new(text[at..], false));
                break;
            }
            if (open > at)
                parts.Add(new(text[at..open], false));
            parts.Add(new(text[(open + 1)..close], true));
            at = close + 1;
        }
        return parts;
    }
}
