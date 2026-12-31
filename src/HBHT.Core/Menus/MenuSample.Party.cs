using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Core.Ui;

namespace HBHT.Core.Menus;

// What the Party tab's menus are shown with (docs/systems/menus.md#the-party-tabs-menus).
public static partial class MenuSituations
{
    private static readonly MenuSituation[] PartyTab =
    [
        new("inventory", "The inventory", p => Window(p, MenuKind.Party)),
        new("stats", "The stats", p => Window(p, MenuKind.Party, list: PartyList.Stats)),
        new("skills", "The skills", p => Window(p, MenuKind.Party, list: PartyList.Skills)),
        new("spells", "The spells", p => Window(p, MenuKind.Party, list: PartyList.Spells)),
        new("long-list", "More than there's room for", p => Window(p, MenuKind.Party, rows: 24)),
        new("nothing", "Nothing in the inventory", p => Window(p, MenuKind.Party, rows: 0)),
        new("alone", "A party of one", p => Window(p, MenuKind.Party, party: 1)),
        new("paused-battle", "In a battle", p => Window(p, MenuKind.Party, isBattle: true)),
        new("no-mouse", "With no mouse in use", p => Window(p, MenuKind.Party, hasMouse: false)),
    ];

    private static readonly MenuSituation[] Barter =
    [
        new("loot", "What was found", p => Window(p, MenuKind.Barter)),
        new("buying", "Buying in a shop", p => Window(p, MenuKind.Barter, isShop: true)),
        new("selling", "Selling in a shop", p => Window(p, MenuKind.Barter, isShop: true, isUsingPile: false)),
        new("long-list", "More than there's room for", p => Window(p, MenuKind.Barter, rows: 24, isShop: true)),
        new("nothing", "Nothing in either", p => Window(p, MenuKind.Barter, rows: 0)),
    ];

    private static readonly MenuSituation[] Training =
    [
        new("skills", "A trainer of skills", p => Window(p, MenuKind.Training, list: PartyList.Skills)),
        new("spells", "A trainer of spells", p => Window(p, MenuKind.Training, list: PartyList.Spells)),
        new("long-list", "More than there's room for", p => Window(p, MenuKind.Training, list: PartyList.Spells, rows: 24)),
    ];

    private static readonly MenuSituation[] Spoils =
    [
        new("stats", "The stats", p => Window(p, MenuKind.Spoils, list: PartyList.Stats)),
        new("skills", "The skills", p => Window(p, MenuKind.Spoils, list: PartyList.Skills)),
        new("spells", "The spells", p => Window(p, MenuKind.Spoils, list: PartyList.Spells)),
        new("no-level", "With no one a level up", p => Window(p, MenuKind.Spoils, list: PartyList.Stats, levelled: 0)),
        new("four-levels", "With four of them a level up", p => Window(p, MenuKind.Spoils, list: PartyList.Stats, levelled: 4)),
    ];

    private static readonly MenuSituation[] Details =
    [
        new("sword", "Something to wield", p => Telling(p, SomeItem(p, 0), "Lantern-keeper's Sword", lines: [Line("Damage:", "12"), Line("Strength:", "9"), Line("Stamina", "+2", isRaised: true)])),
        new("armor", "Something to wear", p => Telling(p, SomeItem(p, 1), "Ferryman's Coat", lines: [Line("Defense:", "7"), Line("Weight:", "4")], totals: [Line("Total defense:", "9 ", "(12)", isRaised: true), Line("Total weight:", "3 ", "(7)", isLowered: true)])),
        new("spell", "A spell", p => Telling(p, SomeSpell(p, 0), "Lantern Light", lines: [Line("Cost:", "3"), Wrapped("Has a light go before whoever it's cast on, for as long as they're out of doors.")], needs: [Line("Wizard:", "2"), Line("Needs", icon: SomeItem(p, 2), subject: "Spice")])),
        new("text-alone", "Only a few words", p => Telling(p, null, "", lines: [Wrapped("How well they get about without being heard.")])),
    ];

    private static readonly MenuSituation[] Crafting =
    [
        new("potions", "Potions to brew", p => Choosing(p, CraftingTask.Potions, "Brew", 14)),
        new("pieces", "Armor to make", p => Choosing(p, CraftingTask.Armor, "Make Armor", 5)),
        new("actions", "What a skill can do", p => Choosing(p, CraftingTask.Actions, "Healer", 3)),
        new("members", "Whom to do it to", p => Choosing(p, CraftingTask.Members, "Heal", 4)),
        new("which-stat", "Which stat to restore", p => Choosing(p, CraftingTask.Stats, "Restore", 6)),
    ];

    private static readonly MenuSituation[] Hint = [new("words", "A few words", _ => new MenuSample(MenuKind.Hint, new Dictionary<string, object?> { [MenuModels.HintText] = "What you've found may be of more use to someone else. Press C-left or C-right to see what they have." }, Lists()))];

    private static readonly string[] Goods =
        ["Lantern", "Coil of Rope", "Lantern-keeper's Sword", "Spice", "Ferryman's Coat", "Bell", "Theodosia's Very Long and Very Old Walking Stick", "Dried Fish", "Oilskin", "Mill Key"];

    private static readonly string[] Knacks = ["Rowing", "Lamp Lighting", "Telling the Weather by the Colour of the Hills", "Bell Ringing", "Mending", "Milling", "Fishing"];

    private static Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> Lists() => [];

    private static List<RecordId> Icons(PluginSet plugins, string type) =>
        [.. plugins.IdsOf(type).Select(i => RecordId.TryParse(plugins.PeekString(i, "icon"), out var icon) ? icon : (RecordId?)null).OfType<RecordId>().Distinct().Take(40)];

    private static RecordId? Nth(List<RecordId> of, int n) => of.Count == 0 ? null : of[n % of.Count];

    private static RecordId? SomeItem(PluginSet plugins, int n) => Nth(Icons(plugins, RecordTypes.Item), n);

    private static RecordId? SomeSpell(PluginSet plugins, int n) => Nth(Icons(plugins, RecordTypes.Spell), n);

    private static MenuSample Window(PluginSet plugins, MenuKind kind, PartyList list = PartyList.Inventory, int rows = 7, int party = 4, bool isBattle = false, bool isShop = false, bool isUsingPile = true, bool hasMouse = true,
        int levelled = 1)
    {
        var player = plugins.TrySingleton<NewGameRecord>()?.Leader;
        List<RecordId?> who = [player, .. plugins.IdsOf(RecordTypes.Entity).Where(e => e != player && PortraitOf(plugins, e) is not null).DistinctBy(e => PortraitOf(plugins, e)).Take(party - 1)];
        var (icons, schools, aspects, skills, spells) =
            (Icons(plugins, RecordTypes.Item), Icons(plugins, RecordTypes.School), Icons(plugins, RecordTypes.Aspect), Icons(plugins, RecordTypes.Skill), Icons(plugins, RecordTypes.Spell));
        var members = Enumerable.Range(0, party).Select(i => Someone(i, who.ElementAtOrDefault(i))).ToList();

        var values = members[0].ToDictionary(v => MenuModels.Member + v.Key, v => v.Value);
        values[MenuModels.Member + MenuModels.MemberChanges] = 0;
        foreach (var slot in MenuModels.Slots)
            values[$"{MenuModels.Member}{MenuModels.Worn}{slot}{MenuModels.WornChanges}"] = 0;
        (values[MenuModels.Gold], values[MenuModels.InBattle], values[MenuModels.Mouse]) = (1250, isBattle, hasMouse);
        (values[MenuModels.ShownList], values[MenuModels.ShownListNumber]) = (list.ToString(), (int)list);
        var item = kind == MenuKind.Party && list == PartyList.Inventory || kind == MenuKind.Barter;
        // What's in the pile starts further on.
        var first = kind == MenuKind.Barter && isUsingPile ? 3 : 0;
        values[MenuModels.About + MenuModels.AboutName] = item && rows > 0 ? Goods[first] : "";
        values[MenuModels.About + MenuModels.AboutIcon] = item && rows > 0 ? Nth(icons, first) : null;
        (values[MenuModels.Shop], values[MenuModels.Using], values[MenuModels.Found], values[MenuModels.Price]) = (isShop, isUsingPile ? "Pile" : "Items", isShop ? 0 : 45, isShop && rows > 0 ? 20 : 0);
        values[MenuModels.Summary] = !isShop ? "Gold: 45" : rows > 0 ? "Value: 20" : " ";
        (values[MenuModels.CostExperience], values[MenuModels.CostRemaining], values[MenuModels.CostGold]) = ("XP Cost: 340", "XP Remaining: 1200", "Gold Cost: 75");
        values[MenuModels.Earned] = "Each of the party has earned 340 experience.";

        var lists = Lists();
        lists[MenuModels.Party] = [.. members.Select((m, i) => new Dictionary<string, object?>(m) { [MenuModels.MemberPlace] = i })];
        foreach (var (name, lines) in new[] { (MenuModels.Lines, new[] { Line("Damage:", "12"), Line("Strength:", "9") }), (MenuModels.Needs, []), (MenuModels.Totals, []) })
            lists[MenuModels.About + name] = lines;
        lists[MenuModels.Items] = Many(i => Item(i, i < 2 ? who.ElementAtOrDefault(i) : null, 1 + i % 4));
        lists[MenuModels.Pile] = Many(i => Item(i + 3, null, isShop ? 0 : 1 + i % 3));
        lists[MenuModels.Skills] = Many(i => Numbered(i, Knacks[i % Knacks.Length], Nth(skills, i)));
        lists[MenuModels.TaughtSkills] = Many(i => Numbered(i, Knacks[(i + 3) % Knacks.Length], Nth(skills, i + 3), change: 0));
        lists[MenuModels.Spells] = Many(i => Spell(i));
        lists[MenuModels.TaughtSpells] = Many(i => Spell(i + 2) is var spell && spell.Remove(MenuModels.RowNumber) ? new(spell) { [MenuModels.RowNumber] = i + 1 } : spell);
        lists[MenuModels.Stats] = [.. new[] { "Intelligence", "Willpower", "Dexterity", "Endurance", "Strength", "Stamina" }.Select((s, i) => Numbered(i, s, null))];
        lists[MenuModels.Experience] = [.. new[] { ("XP Remaining:", "1200"), ("Total XP:", "4800"), ("Next Level:", "650") }.Select(l => new Dictionary<string, object?> { [MenuModels.RowLabel] = l.Item1, [MenuModels.RowValue] = l.Item2 })];
        lists[MenuModels.Levelled] = [.. members.Take(levelled).Select(m => new Dictionary<string, object?> { [MenuModels.RowText] = $"{m[MenuModels.MemberName]} has gained a level!" })];
        return new MenuSample(kind, values, lists, (name, _) => name == MenuModels.WindowOpacity ? 1 : 0) { Beside = kind != MenuKind.Barter ? null : isUsingPile ? MenuModels.Items : MenuModels.Pile };

        List<IReadOnlyDictionary<string, object?>> Many(Func<int, Dictionary<string, object?>> make) => [.. Enumerable.Range(0, rows).Select(make)];

        string NameOf(RecordId? id) => (id is { } entity ? plugins.PeekString(entity, "name") : null) ?? "Someone";

        Dictionary<string, object?> Someone(int place, RecordId? id)
        {
            var most = 40 - 6 * place;
            var now = most - 9 * place;
            var its = new Dictionary<string, object?>
            {
                [MenuModels.MemberName] = NameOf(id),
                [MenuModels.MemberPortrait] = id is { } shown ? PortraitOf(plugins, shown) : null,
                [MenuModels.MemberNumber] = place + 1,
                [MenuModels.MemberAspect] = Nth(aspects, place),
                [MenuModels.MemberSchool] = Nth(schools, place),
                [MenuModels.MemberLevel] = 6 - place,
                [MenuModels.MemberHealth] = (float)now / most,
                [MenuModels.MemberHealthNow] = now,
                [MenuModels.MemberHealthMost] = most,
                [MenuModels.MemberDead] = false,
            };
            foreach (var (i, slot) in MenuModels.Slots.Index())
            {
                var isWorn = icons.Count > 0 && (i + place) % 3 == 0;
                its[MenuModels.Worn + slot] = isWorn ? Nth(icons, i) : null;
                its[MenuModels.Worn + slot + MenuModels.WornName] = isWorn ? Goods[i % Goods.Length] : "";
            }
            return its;
        }

        Dictionary<string, object?> Item(int i, RecordId? wearer, int count) => new()
        {
            [MenuModels.RowName] = Goods[i % Goods.Length],
            [MenuModels.RowIcon] = Nth(icons, i),
            [MenuModels.ItemCount] = count,
            [MenuModels.ItemWearer] = wearer is { } id ? PortraitOf(plugins, id) : null,
            [MenuModels.ItemWearerName] = wearer is null ? "" : NameOf(wearer),
            [MenuModels.ItemPrice] = isShop ? 20 + 15 * i : 0,
            [MenuModels.RowNumber] = i % Math.Max(rows, 1) + 1,
        };

        Dictionary<string, object?> Spell(int i) => new()
        {
            [MenuModels.RowName] = i % 5 == 3 ? "A Bell Heard from Under the Lake on a Still Night" : $"Lantern Light {i + 1}",
            [MenuModels.RowIcon] = Nth(spells, i),
            [MenuModels.SpellRank] = 1 + i % 10,
            [MenuModels.SpellAspect] = i % 3 == 0 ? Nth(aspects, i) : null,
            [MenuModels.SpellSchool] = Nth(schools, i),
            [MenuModels.RowNumber] = i + 1,
        };
    }

    private static Dictionary<string, object?> Numbered(int i, string name, RecordId? icon, int? change = null)
    {
        var by = change ?? (i % 3) switch { 1 => 2, 2 => -1, _ => 0 };
        return new()
        {
            [MenuModels.RowName] = name,
            [MenuModels.RowIcon] = icon,
            [MenuModels.RowValue] = 3 + 4 * i % 11,
            [MenuModels.RowChange] = by,
            [MenuModels.RowRaised] = by > 0,
            [MenuModels.RowLowered] = by < 0,
            [MenuModels.RowNumber] = i + 1,
        };
    }

    private static Dictionary<string, object?> Line(string text, string value = "", string total = "", bool isRaised = false, bool isLowered = false, RecordId? icon = null, string subject = "", bool wraps = false) => new()
    {
        [MenuModels.RowText] = text,
        [MenuModels.LineWraps] = wraps,
        [MenuModels.LineIndented] = false,
        [MenuModels.RowIcon] = icon,
        [MenuModels.LineSubject] = subject,
        [MenuModels.RowValue] = value,
        [MenuModels.LineTotal] = total,
        [MenuModels.RowRaised] = isRaised,
        [MenuModels.RowLowered] = isLowered,
        [MenuModels.SpellAspect] = null,
    };

    private static Dictionary<string, object?> Wrapped(string text) => Line(text, wraps: true);

    private static MenuSample Telling(PluginSet plugins, RecordId? icon, string name, Dictionary<string, object?>[] lines, Dictionary<string, object?>[]? needs = null, Dictionary<string, object?>[]? totals = null)
    {
        var lists = Lists();
        (lists[MenuModels.Lines], lists[MenuModels.Needs], lists[MenuModels.Totals]) = (lines, needs ?? [], totals ?? []);
        return new MenuSample(MenuKind.Details, new Dictionary<string, object?> { [MenuModels.AboutName] = name, [MenuModels.AboutIcon] = icon }, lists);
    }

    private static MenuSample Choosing(PluginSet plugins, CraftingTask task, string title, int count)
    {
        var icons = Icons(plugins, RecordTypes.Item);
        var portraits = plugins.IdsOf(RecordTypes.Entity).Select(e => PortraitOf(plugins, e)).OfType<RecordId>().Distinct().Take(count).ToList();
        var lists = Lists();
        lists[MenuModels.CraftingRows] = [.. Enumerable.Range(0, count).Select(i => new Dictionary<string, object?>
        {
            [MenuModels.RowText] = task switch { CraftingTask.Members => new[] { "Maren", "Theodosia", "Will", "Odo" }[i % 4], CraftingTask.Actions or CraftingTask.Stats => Knacks[i % Knacks.Length], _ => Goods[i % Goods.Length] },
            [MenuModels.RowIcon] = task is CraftingTask.Potions or CraftingTask.Armor ? Nth(icons, i) : null,
            [MenuModels.RowPortrait] = task == CraftingTask.Members ? Nth(portraits, i) : null,
            [MenuModels.RowHealth] = task == CraftingTask.Members ? $"{31 - 6 * i} / 40" : "",
            [MenuModels.RowNumber] = i + 1,
        })];
        return new MenuSample(MenuKind.Crafting, new Dictionary<string, object?> { [MenuModels.CraftingTitle] = title, [MenuModels.CraftingTask] = task.ToString() }, lists);
    }
}
