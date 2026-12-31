using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>The System tab's: its list, the options, the saves and the name entry, the title and the short pause (docs/systems/menus.md#system).</content>
public static partial class MenuModels
{
    /// <summary>What all of the System tab's pages show: where they're up, and which one is.</summary>
    public const string Where = "where", Page = "page";

    /// <summary>The list's.</summary>
    public const string Version = "version", ItemIs = "item", ItemText = "text", ItemNumber = "number";

    /// <summary>The options'.</summary>
    public const string OptionMessage = "message", OptionHint = "hint", Options = "rows", OptionIs = "setting", OptionSort = "kind", OptionText = "text", OptionValue = "value", OptionValues = "values",
        OptionShare = "share", OptionHeading = "heading", OptionHeadingNext = "heading.next", OptionGap = "gap", OptionWaits = "waiting", OptionNumber = "number", Choose = "choose", StepValue = "step",
        SetVolume = "volume";

    /// <summary>The save and load screens'.</summary>
    public const string Saving = "saving", SaveSlotShown = "slot", SavesTurned = "turned", SaveCount = "count", Asking = "asking", ShownSave = "save", SaveThere = "there", SaveName = "name", SaveHours = "hours", SavePicture = "picture",
        SavePortrait = "portrait", SaveNumber = "number", Saves = "saves", Actions = "actions", ActionIs = "action", ActionText = "text", ActionNumber = "number", SavePrevious = "previous", SaveNext = "next",
        ShowSave = "show", SaveBefore = "before", SaveAfter = "after";

    /// <summary>The name entry's.</summary>
    public const string EnteredName = "name", NameRoom = "most", NamePulse = "pulse", NameLetters = "letters", LetterText = "text", LetterThere = "there", LetterSpace = "space", LetterNumber = "number",
        NameKeys = "keys", KeyText = "text", KeyDoes = "does", KeyRow = "row", KeyColumn = "column", KeyNumber = "number";

    /// <summary>The title's and the short pause's.</summary>
    public const string TitleLogo = "logo", TitlePressStart = "press_start", TitleMenu = "menu", PauseHere = "here";

    /// <summary>How many portraits a save has.</summary>
    public const int SavePortraits = 4;

    /// <summary>What a save's portrait is called, from 1: <c>portrait.1</c>.</summary>
    public static string PortraitOf(int place) => $"{SavePortrait}.{place}";

    private static MenuValueInfo Place => new(Where, MenuValueKind.Choice, "Where it's up: Trek or Battle, on the pause menu's paper; Title, on the title screen; or ShortPause, over a cinematic, a cut-scene, a conversation or a battle that's going on.",
        Names: Enum.GetNames<SystemPlace>());

    /// <summary>What there is to say of a save, the one that's shown or each in the list.</summary>
    /// <param name="its">What comes before each name.</param>
    private static IEnumerable<MenuValueInfo> OfSave(string its = "") =>
    [
        new(its + SaveThere, MenuValueKind.Flag, "Whether it's a save. If not, it's a new one still to be made, as the save screen has first, and has a name and no more."),
        new(its + SaveName, MenuValueKind.Text, "The name of whoever leads the party, or what the save is called."),
        new(its + SaveHours, MenuValueKind.Text, "How long it was played for: Hours: 18:04:28."),
        new(its + SavePicture, MenuValueKind.Image, "Its picture of the game as it was saved, or none."),
        .. Enumerable.Range(1, SavePortraits).Select(i => new MenuValueInfo(its + PortraitOf(i), MenuValueKind.Image, $"The portrait of number {i} of its party, or none.")),
    ];

    private static MenuModel SystemModel => new(MenuKind.System, "the System tab's list",
    [
        Place,
        new(Page, MenuValueKind.Choice, "What's up: List, the list itself; or one of the menus over it, which are Options, Saves, Rename and Theatre.", Names: Enum.GetNames<SystemPage>()),
        new(Version, MenuValueKind.Text, "Which release of HBHT it is, on the title. Empty anywhere else."),
        new(TabPosition, MenuValueKind.Measure, "How far the pause menu's tabs have gone from this one: 0 is here, and 1 is on the Party tab.", IsMoving: true),
    ],
    [
        new(Items, "What there is to choose.", HasCursor: true,
        [
            new(ItemIs, MenuValueKind.Choice, "Which it is.", Names: Enum.GetNames<SystemItem>()),
            new(ItemText, MenuValueKind.Text, "What it's called."),
            new(ItemNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
    ], Commands:
    [
        new(Accept, "Does what the row that the cursor is on is for."),
        new(Back, "Closes the pause menu, or the short pause. On the title it does nothing."),
        new(TabPrevious, "Goes to the tab on the left."),
        new(TabNext, "Goes to the tab on the right."),
    ]);

    private static MenuModel OptionsModel => new(MenuKind.Options, "the options",
    [
        Place,
        new(Page, MenuValueKind.Choice, "Which page is up: Main, the first, which has the way to the others; Audio, Video, Enhancements, Controls or Mods, which has the settings of mods' own.", Names: Enum.GetNames<OptionsPage>()),
        new(OptionMessage, MenuValueKind.Text, "What a change to the controls came to, for a while after it. Empty the rest of the time."),
        new(OptionHint, MenuValueKind.Text, "What clears the control that the cursor is on. Empty on anything else, and while one waits for a button."),
    ],
    [
        new(Options, "The page's rows.", HasCursor: true,
        [
            new(OptionIs, MenuValueKind.Choice, "Which option it is, whatever it's called. All that's bound to a button is Control, and every setting of a mod's is ModSetting.", Names: Enum.GetNames<OptionSetting>()),
            new(OptionSort, MenuValueKind.Choice, "What sort of row it is: Volume; Choice, one of a few; Link, the way to something; Binding, a control's buttons; or Command, something that's done at once.",
                Names: Enum.GetNames<OptionKind>()),
            new(OptionText, MenuValueKind.Text, "What it's called."),
            new(OptionValue, MenuValueKind.Text, "What it's set to, or which buttons a control has. For the one that waits for a button, that it does, and for how long."),
            new(OptionValues, MenuValueKind.Text, "All that it can be set to, each on a line of its own."),
            new(OptionShare, MenuValueKind.Measure, "How loud a volume is, from 0 to 1."),
            new(OptionHeading, MenuValueKind.Text, "What it and those after it are for, on the first of them. Empty on the rest."),
            new(OptionHeadingNext, MenuValueKind.Text, "The heading of the row after it, for a menu that has headings at the foot of the row before."),
            new(OptionGap, MenuValueKind.Flag, "Whether it's the last of its sort, so that the row after it is set off from it."),
            new(OptionWaits, MenuValueKind.Flag, "Whether it's a control that's waiting for a button."),
            new(OptionNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
    ], Commands:
    [
        new(Accept, "Does what the row that the cursor is on is for: goes where it leads, sets it to the next that it can be, or waits for a button."),
        new(Back, "Goes back to the first page, or from that one to the list."),
        new(Choose, "Puts the cursor on the row, and does no more.", MenuCommandTakes.Row, Options),
        new(StepValue, "Sets the row that the cursor is on to what's before it, pressed on the left half, or to what's after it.", MenuCommandTakes.Share),
        new(SetVolume, "Sets the volume that the cursor is on, as loud as it's pressed far along.", MenuCommandTakes.Share),
    ]);

    private static MenuModel SavesModel => new(MenuKind.Saves, "the save and load screens",
    [
        Place,
        new(Saving, MenuValueKind.Flag, "Whether it's to save the game. If not, it's to load one."),
        new(SaveCount, MenuValueKind.Number, "How many there are, a new one still to be made among them."),
        new(SaveSlotShown, MenuValueKind.Number, "Which is shown, from 1, or 0 with none."),
        new(SavesTurned, MenuValueKind.Number, "How far the player has turned through them since the screen came up: more for each one on, and less for each back. A game that's saved or deleted leaves it, so what slides by it doesn't then."),
        new(SaveBefore, MenuValueKind.Flag, "Whether there's one before the one that's shown."),
        new(SaveAfter, MenuValueKind.Flag, "Whether there's one after it."),
        new(Asking, MenuValueKind.Flag, "Whether there's a question over it."),
        .. OfSave(ShownSave + "."),
    ],
    [
        new(Saves, "Every save, the newest first. The cursor is on the one that's shown, which is what the actions are for.", HasCursor: true,
            [.. OfSave(), new(SaveNumber, MenuValueKind.Number, "Which it is, from 1.")]),
        new(Actions, "What can be done with the one that's shown.", HasCursor: true,
        [
            new(ActionIs, MenuValueKind.Choice, "Which it is.", Names: Enum.GetNames<SaveAction>()),
            new(ActionText, MenuValueKind.Text, "What it's called."),
            new(ActionNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
    ], Commands:
    [
        new(Accept, "Does the action that the cursor is on. The game asks before it saves over a game or deletes one."),
        new(Back, "Goes back to the list."),
        new(SavePrevious, "Shows the save before."),
        new(SaveNext, "Shows the save after."),
        new(ShowSave, "Shows the save that's pressed.", MenuCommandTakes.Row, Saves),
    ]);

    private static MenuModel NamingModel => new(MenuKind.Naming, "the name entry",
    [
        Place,
        new(EnteredName, MenuValueKind.Text, "The name as it stands, with the letter that the cursor is on at its end."),
        new(NameRoom, MenuValueKind.Number, "The most letters it can have."),
        new(NamePulse, MenuValueKind.Measure, "From 0 to 1 and back, over and over, for what's to brighten and darken with the letter that's being chosen.", IsMoving: true),
    ],
    [
        // Its cursor isn't one that pointing moves, which the game refuses.
        new(NameLetters, "The name's letters, and where the next goes. The cursor is on the one being chosen. Pointing at one does nothing.", HasCursor: true,
        [
            new(LetterText, MenuValueKind.Text, "The letter, or nothing where the next goes."),
            new(LetterThere, MenuValueKind.Flag, "Whether there's one yet."),
            new(LetterSpace, MenuValueKind.Flag, "Whether it's a space, which no text by itself has any width for."),
            new(LetterNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
        new(NameKeys, "The keys to choose from.", HasCursor: true,
        [
            new(KeyText, MenuValueKind.Text, "What it writes, or for the last three the sign that the font has for what they do."),
            new(KeyDoes, MenuValueKind.Choice, "What it does: Letter, writes what it says; RubOut, rubs out the last; Cancel, leaves the name as it was; and Ok, takes it.", Names: Enum.GetNames<NameKey>()),
            new(KeyRow, MenuValueKind.Number, "Which row it's in, from 0, as up and down go. The game record's nameColumns says how many are in one."),
            new(KeyColumn, MenuValueKind.Number, "How far along its row it is, from 0."),
            new(KeyNumber, MenuValueKind.Number, "Which it is, from 1."),
        ]),
    ], Commands:
    [
        new(Accept, "Takes the key that the cursor is on."),
        new(Back, "Leaves the name as it was."),
    ]);

    private static MenuModel TitleModel => new(MenuKind.Title, "the title screen",
    [
        new(TitleLogo, MenuValueKind.Measure, "How much of the logo there is, from 0 to 1, as it comes and as the menu comes in its place.", IsMoving: true),
        new(TitlePressStart, MenuValueKind.Flag, "Whether Press Start is on, as it goes on and off until the menu comes up."),
        new(TitleMenu, MenuValueKind.Flag, "Whether the menu is up."),
    ], [], Commands: [new(Accept, "Brings the menu up, once the logo is there.")]);

    private static MenuModel ShortPauseModel => new(MenuKind.ShortPause, "the short pause",
    [
        new(Dark, MenuValueKind.Measure, "How far the world behind it has darkened, from 0 to 1.", IsMoving: true),
        new(PauseHere, MenuValueKind.Measure, "How much of its menu there is: 1, and on to 0 as it goes.", IsMoving: true),
    ], []);
}
