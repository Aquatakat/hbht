using HBHT.Plugins.Records;

namespace HBHT.Plugins;

// What the Party tab's menus show, and those in its place and over it (docs/systems/menus.md#the-party-tabs-menus).
public static partial class MenuModels
{
    /// <summary>The member shown, whose values start with this.</summary>
    public const string Member = "member.";

    /// <summary>What's known of the member shown, each after <see cref="Member"/>, and of every one in <see cref="Party"/> but for how often it has changed.</summary>
    public const string MemberAspect = "aspect", MemberSchool = "school", MemberLevel = "level", MemberPlace = "place", MemberChanges = "changes";

    /// <summary>What someone wears, by the slot: <c>worn.weapon</c>, its picture, and <c>worn.weapon.name</c>.</summary>
    public const string Worn = "worn.", WornName = ".name", WornChanges = ".changes";

    /// <summary>What the slots are called, in the order of the core's <c>EquipmentSlot</c>.</summary>
    public static IReadOnlyList<string> Slots => SlotNames.All;

    // In a class of its own, as the models are made of it, whichever file comes first.
    private static class SlotNames
    {
        internal static readonly string[] All =
            ["weapon", "gloves", "ring1", "helmet", "amulet", "cloak", "armor", "belt", "boots", "shield", "wand", "ring2", "scroll1", "scroll2", "scroll3"];
    }

    /// <summary>What all of these windows know besides.</summary>
    /// <summary>What each of the pause menu's tabs has, told by that menu's <c>screen.veil</c>.</summary>
    private static MenuValueInfo Veiled => new(Veil, MenuValueKind.Measure, "How far the tab has faded into its paper as it's beside the one that's open, from 0 to 1. The pause menu's own menu says how far that is.", IsMoving: true);

    public const string InBattle = "battle", Mouse = "mouse", Veil = "veil", WindowOpacity = "window.opacity";

    /// <summary>Which of the member's lists is open, and a number that goes up or down as the next or the last one opens.</summary>
    public const string ShownList = "list", ShownListNumber = "list.number";

    /// <summary>The member's lists, and what's in them.</summary>
    public const string Stats = "stats", Skills = "skills", Spells = "spells", Experience = "experience";

    public const string RowName = "name", RowIcon = "icon", RowNumber = "number", ItemCount = "count", ItemWearer = "wearer", ItemWearerName = "wearer.name", ItemPrice = "price", RowValue = "value", RowChange = "change",
        RowRaised = "raised", RowLowered = "lowered", SpellRank = "rank", SpellAspect = "aspect", SpellSchool = "school", RowText = "text", RowLabel = "label";

    /// <summary>What there is to say of the row the cursor is on, whose names start with this in the windows, and with nothing in the details.</summary>
    public const string About = "about.";

    public const string AboutName = "name", AboutIcon = "icon", Lines = "lines", Needs = "needs", Totals = "totals", LineWraps = "wraps", LineIndented = "indented", LineSubject = "subject", LineTotal = "total";

    /// <summary>The loot's window's and a shop's.</summary>
    public const string Pile = "pile", Shop = "shop", Using = "using", Summary = "summary", Found = "found", Price = "price";

    /// <summary>A trainer's, and what a battle came to.</summary>
    public const string TaughtSkills = "taught.skills", TaughtSpells = "taught.spells", CostExperience = "cost.experience", CostGold = "cost.gold", CostRemaining = "cost.remaining", Earned = "earned", Levelled = "levelled";

    /// <summary>A skill's popup's, and the help's.</summary>
    public const string CraftingTitle = "title", CraftingTask = "task", CraftingRows = "rows", RowPortrait = "portrait", RowHealth = "health", HintText = "text";

    /// <summary>What they can ask for besides A and B.</summary>
    public const string ShowsMember = "member", ListNext = "list.next", ListPrevious = "list.previous", Appraise = "appraise";

    private static MenuCommandInfo[] Common =>
    [
        new(ShowsMember, "Shows the member of the party whose row it's in, where the window changes members.", MenuCommandTakes.Row, Party),
        new(TabNext, "Goes to the next tab, as R does."),
        new(TabPrevious, "Goes to the tab before, as Z does."),
    ];

    private static MenuCommandInfo[] Steps => [new(ListNext, "Opens the next list, as the stick's left does."), new(ListPrevious, "Opens the list before, as the stick's right does.")];

    private static MenuValueInfo ListOpen(string what) => new(ShownList, MenuValueKind.Choice, what, Names: ["Inventory", "Spells", "Skills", "Stats"]);

    private static MenuValueInfo ListNumber => new(ShownListNumber, MenuValueKind.Number, "A number that goes up as the next list opens, and down as the one before does, for a change that slides to know which way to go.");

    /// <summary>What someone is, in the values of the member shown and in the party's rows.</summary>
    private static IEnumerable<MenuValueInfo> Someone(string prefix) =>
    [
        new(prefix + MemberName, MenuValueKind.Text, "Their name."),
        new(prefix + MemberPortrait, MenuValueKind.Image, "Their portrait, or none."),
        new(prefix + MemberNumber, MenuValueKind.Number, "Which place in the party they're in, from 1."),
        new(prefix + MemberAspect, MenuValueKind.Image, "Their aspect's icon, the sun's or the moon's."),
        new(prefix + MemberSchool, MenuValueKind.Image, "Their school of magic's icon, or none."),
        new(prefix + MemberLevel, MenuValueKind.Number, "Their level."),
        new(prefix + MemberHealth, MenuValueKind.Measure, "How much of their health they have, from 0 to 1."),
        new(prefix + MemberHealthNow, MenuValueKind.Number, "Their hit points."),
        new(prefix + MemberHealthMost, MenuValueKind.Number, "The most hit points they can have."),
        new(prefix + MemberDead, MenuValueKind.Flag, "Whether they're dead."),
        .. Slots.SelectMany(s => new MenuValueInfo[]
        {
            new($"{prefix}{Worn}{s}", MenuValueKind.Image, $"What they wear in the {s} slot, or none."),
            new($"{prefix}{Worn}{s}{WornName}", MenuValueKind.Text, "What that's called, or nothing."),
        }),
    ];

    /// <summary>What every one of the windows knows: the member shown, the party and the row the cursor is on.</summary>
    private static MenuValueInfo[] Header =>
    [
        .. Someone(Member),
        new(Member + MemberChanges, MenuValueKind.Number, "How many times their numbers have changed over: to another member's, or as a potion, an item, a skill or training may have changed them. It's for a change to go by, as the numbers may come out the same."),
        .. Slots.Select(s => new MenuValueInfo($"{Member}{Worn}{s}{WornChanges}", MenuValueKind.Number, "How many times that slot has changed so that it shows: as something was put on or taken off, or for a member who wears something there where the last wore nothing, or the other way round.")),
        new(Gold, MenuValueKind.Number, "The party's gold."),
        new(InBattle, MenuValueKind.Flag, "Whether a battle is paused."),
        new(Mouse, MenuValueKind.Flag, "Whether the mouse is being used, with nothing up over the window, so that there's a use for arrows to click."),
        Veiled,
        new(WindowOpacity, MenuValueKind.Measure, "How solid what's in the window is, from 0 to 1, which only what a battle came to and the loot after it are ever less than 1: one goes and the other comes, with the member shown staying.", IsMoving: true),
        new(About + AboutName, MenuValueKind.Text, "The name of what the row that the cursor is on is for, or nothing for a skill or a stat."),
        new(About + AboutIcon, MenuValueKind.Image, "Its icon, or none."),
    ];

    private static MenuListInfo[] HeaderLists =>
    [
        new(Party, "The party's members, in their places.", HasCursor: false,
        [
            .. Someone(""),
            new(MemberPlace, MenuValueKind.Number, "How far round the party from the member shown they are: 0 is that member."),
        ], Key: MemberNumber),
        .. Details(About),
    ];

    /// <summary>What's said of an item, a spell, a skill or a stat, line by line.</summary>
    private static IEnumerable<MenuListInfo> Details(string prefix)
    {
        MenuValueInfo[] line =
        [
            new(RowText, MenuValueKind.Text, "What it says, at the left."),
            new(LineWraps, MenuValueKind.Flag, "Whether that's a description, which goes on under itself."),
            new(LineIndented, MenuValueKind.Flag, "Whether it's about the line above, and so is set in."),
            new(RowIcon, MenuValueKind.Image, "A small picture after what it says, of the reagent a spell takes, or none."),
            new(LineSubject, MenuValueKind.Text, "What that's of, or nothing."),
            new(RowValue, MenuValueKind.Text, "The number or the word at the right, or nothing."),
            new(LineTotal, MenuValueKind.Text, "What that would be with the armor or the shield on, or nothing."),
            new(RowRaised, MenuValueKind.Flag, "Whether that's more than it is now."),
            new(RowLowered, MenuValueKind.Flag, "Whether it's less."),
            new(SpellAspect, MenuValueKind.Image, "The icon of an aspect at the right, or none."),
        ];
        yield return new(prefix + Lines, "What there is to say of it, line by line.", HasCursor: false, line);
        yield return new(prefix + Needs, "What a spell or a scroll needs: a rank of Wizard, and a reagent.", HasCursor: false, line);
        yield return new(prefix + Totals, "What the member's armor and shield come to together, and what they would with this one.", HasCursor: false, line);
    }

    private static MenuListInfo ItemsOf(string name, string what) => new(name, what, HasCursor: true,
    [
        new(RowName, MenuValueKind.Text, "What it's called."),
        new(RowIcon, MenuValueKind.Image, "Its icon."),
        new(ItemCount, MenuValueKind.Number, "How many there are, or 0 for a shop's stock, which never runs out."),
        new(ItemWearer, MenuValueKind.Image, "The portrait of whoever wears it, or none."),
        new(ItemWearerName, MenuValueKind.Text, "Their name, or nothing."),
        new(ItemPrice, MenuValueKind.Number, "In a shop, what one costs or brings. Otherwise 0."),
        new(RowNumber, MenuValueKind.Number, "Which row it is, from 1."),
    ]);

    private static MenuListInfo SkillsOf(string name, string what) => new(name, what, HasCursor: true,
    [
        new(RowName, MenuValueKind.Text, "The skill's name."),
        new(RowIcon, MenuValueKind.Image, "Its icon. The weapons' and the shield's have none."),
        .. Values("Their level of it, by itself."),
    ]);

    private static MenuListInfo SpellsOf(string name, string what) => new(name, what, HasCursor: true,
    [
        new(RowName, MenuValueKind.Text, "The spell's name."),
        new(RowIcon, MenuValueKind.Image, "Its icon."),
        new(SpellRank, MenuValueKind.Number, "Their rank of it."),
        new(SpellAspect, MenuValueKind.Image, "The icon of the aspect that whoever it's cast on needs, or none."),
        new(SpellSchool, MenuValueKind.Image, "Its school's icon."),
        new(RowNumber, MenuValueKind.Number, "Which row it is, from 1."),
    ]);

    private static MenuListInfo StatsList => new(Stats, "The member's stats, but for the level.", HasCursor: true, [new(RowName, MenuValueKind.Text, "The stat's name."), .. Values("What it is by itself.")]);

    private static IEnumerable<MenuValueInfo> Values(string what) =>
    [
        new(RowValue, MenuValueKind.Number, what),
        new(RowChange, MenuValueKind.Number, "How much gear and spells add to it, below 0 for how much they take."),
        new(RowRaised, MenuValueKind.Flag, "Whether they add to it."),
        new(RowLowered, MenuValueKind.Flag, "Whether they take from it."),
        new(RowNumber, MenuValueKind.Number, "Which row it is, from 1."),
    ];

    private static MenuListInfo ExperienceList => new(Experience, "The member's experience, in three lines: what there is to spend, all of it, and what the next level needs.", HasCursor: false,
        [new(RowLabel, MenuValueKind.Text, "What the line is about."), new(RowValue, MenuValueKind.Text, "How much, or the game's word for the last level.")]);

    private static MenuCommandInfo[] Answers(string accept, string back) => [new(Accept, accept), new(Back, back)];

    private static IEnumerable<MenuModel> OfParty =>
    [
        new(MenuKind.Party, "the Party tab", [.. Header, ListOpen("Which list is open."), ListNumber],
        [
            .. HeaderLists, ItemsOf(Items, "What the party wears, the member shown's first, and what it carries."), SpellsOf(Spells, "The spells the member knows."),
            SkillsOf(Skills, "The skills the member has."), StatsList, ExperienceList,
        ], Commands: [.. Answers("Uses the row the cursor is on, as A does.", "Closes the pause menu, as B does."), .. Common, .. Steps]),
        new(MenuKind.Barter, "loot or a shop",
        [
            .. Header,
            new(Shop, MenuValueKind.Flag, "Whether it's a shop, and not what was found."),
            new(Using, MenuValueKind.Choice, "Which list the cursor works in: Pile, the loot or the shop's stock, or Items, the party's.", Names: ["Pile", "Items"]),
            new(Summary, MenuValueKind.Text, "The line under the pile, in the game's words: the gold that was found, or in a shop what the chosen row costs or brings."),
            new(Found, MenuValueKind.Number, "The gold that was found, or 0 in a shop."),
            new(Price, MenuValueKind.Number, "What the chosen row costs or brings in a shop, or 0."),
        ],
        [
            .. HeaderLists, ItemsOf(Pile, "What was found, or what the shop sells."), ItemsOf(Items, "What the party wears and carries."),
        ], Commands: [.. Answers("Takes, buys, drops or sells the chosen row, as A does.", "Leaves, as B does."), .. Common, new(Appraise, "Has the party judge a price in a shop, as C-up does.")]),
        new(MenuKind.Training, "training",
        [
            .. Header, ListOpen("Which lists are open: Skills or Spells."), ListNumber,
            new(CostExperience, MenuValueKind.Text, "What the row costs in experience, in the game's words."),
            new(CostRemaining, MenuValueKind.Text, "What the member has to spend."),
            new(CostGold, MenuValueKind.Text, "What it costs in gold, or a space from a trainer who asks for none."),
        ],
        [
            .. HeaderLists, SkillsOf(TaughtSkills, "The skills the trainer teaches."), SpellsOf(TaughtSpells, "The spells the trainer teaches."),
            SkillsOf(Skills, "The member's own, whose cursor is on the one that the trainer's is on."), SpellsOf(Spells, "The member's own, whose cursor is on the one that the trainer's is on."),
        ], Commands: [.. Answers("Asks to train the row the cursor is on, as A does.", "Leaves, as B does."), .. Common, .. Steps]),
        new(MenuKind.Spoils, "what a battle came to",
        [
            .. Header, ListOpen("Which list is open: Spells, Skills or Stats."), ListNumber,
            new(Earned, MenuValueKind.Text, "What experience each member earned, in the game's words."),
            new(CostExperience, MenuValueKind.Text, "What the row costs in experience, in the game's words."),
            new(CostRemaining, MenuValueKind.Text, "What the member has to spend."),
        ],
        [
            .. HeaderLists, new(Levelled, "Those who gained a level.", HasCursor: false, [new(RowText, MenuValueKind.Text, "That they did, in the game's words.")]),
            SpellsOf(Spells, "The spells the member knows."), SkillsOf(Skills, "The skills the member has."), StatsList, ExperienceList,
        ], Commands: [.. Answers("Asks to spend experience on the row the cursor is on, as A does.", "Goes on to the loot, as B does."), .. Common, .. Steps]),
        new(MenuKind.Details, "the details", [new(AboutName, MenuValueKind.Text, "The name of what they're about, or nothing for a skill or a stat."), new(AboutIcon, MenuValueKind.Image, "Its icon, or none.")],
            [.. Details("")]),
        new(MenuKind.Crafting, "a skill's popup",
        [
            new(CraftingTitle, MenuValueKind.Text, "What it's for: the skill's action."),
            new(CraftingTask, MenuValueKind.Choice, "What its rows are: Potions and Armor, recipes; Actions, what the skill can do; Members, whom to do it to; and Stats, which of theirs to restore.", Names: ["Potions", "Armor", "Actions", "Members", "Stats"]),
        ],
        [
            new(CraftingRows, "What there is to choose from.", HasCursor: true,
            [
                new(RowText, MenuValueKind.Text, "What it's called."),
                new(RowIcon, MenuValueKind.Image, "The icon of what a recipe makes, or none."),
                new(RowPortrait, MenuValueKind.Image, "A member's portrait, or none."),
                new(RowHealth, MenuValueKind.Text, "A member's health, in the game's words, or nothing."),
                new(RowNumber, MenuValueKind.Number, "Which it is, from 1."),
            ]),
        ], Commands: Answers("Takes the row that the cursor is on.", "Closes it.")),
        new(MenuKind.Hint, "the help", [new(HintText, MenuValueKind.Text, "What it says.")], [], Commands: Answers("Closes it.", "Closes it.")),
    ];
}
