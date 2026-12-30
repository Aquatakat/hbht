using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>The Party tab's lists, in the order the stick steps through them (<c>DollMenuLists::InitMenu</c>).</summary>
public enum PartyList
{
    Inventory,
    Spells,
    Skills,
    Stats,
}

/// <summary>
/// The pause menu's Party tab (<c>WidgetDollMenu</c>): the member shown, with their portrait, hit
/// points, level and the party's gold, what they wear on the silhouette, and one of four lists with
/// a cursor, whose row C-down describes. Layouts place it; the model is the same for each, and for
/// the menu's reuses in barter and training.
/// </summary>
/// <remarks>
/// C-left and C-right change the member (<c>CHorizontal</c>), and the stick changes the list
/// (<c>DollMenuLists::LRToggle</c>). Changing either keeps each list's cursor, as the original
/// rebuilds the lists in place. Both are animated (<c>PartyMenu.Motion.cs</c>), and the details and the skills'
/// popups fade (<see cref="PopupFade"/>).
/// </remarks>
public sealed partial class PartyMenu : IPartyWindow
{
    /// <summary>The lists' bounds in the 320 × 240 frame (<c>DollMenuLists</c>): at (160, 101) and bounded to x 300 and y 205.</summary>
    public static readonly ScreenRect ClassicList = new(160, 101, 300, 205);

    /// <summary>
    /// How many stats show at once: the original's six, with the experience lines in the rest of the list's bounds
    /// (<see cref="ExperienceTop"/>). A mod's stats scroll in the same six rows.
    /// </summary>
    public const int StatsShown = 6;

    private const int StatsPitch = 11, RowsPitch = 13;

    /// <summary>A list's place and its rows' pitch: 11 for the stats, 13 for the rest, so the stats show 6 rows and the others 8.</summary>
    public static ListLayout Layout(PartyList list) => list == PartyList.Stats
        ? new(ClassicList with { Bottom = ClassicList.Top + StatsShown * StatsPitch }, StatsPitch)
        : new(ClassicList, RowsPitch);

    /// <summary>Where the first experience line goes, 4 under the stats' rows.</summary>
    public static int ExperienceTop => Layout(PartyList.Stats).Bounds.Bottom + 4;

    /// <summary>The colour of a row, and of the header's numbers (<c>COLOR_RED1</c>).</summary>
    public static readonly Rgba TextColor = MenuDetailsBuilder.TextColor;

    /// <summary>What the cursor's row pulses toward (<c>COLOR_PURPLE1</c>), from <see cref="HighlightFrom"/>, over <see cref="MenuPulse.Frames"/>.</summary>
    public static readonly Rgba HighlightColor = new(151, 141, 191, 255);

    /// <summary>The colour the cursor's row pulses from (<c>COLOR_BROWN2</c>).</summary>
    public static readonly Rgba HighlightFrom = new(68, 42, 34, 255);

    private readonly MenuText _text;
    private readonly Func<RecordId, SpellRecord?> _spells;
    private readonly Func<RecordId, RecordId?> _portraits;
    private readonly MenuPulse _pulse = new();
    private readonly FrameGate _frame = new(Cadence.MenuFrameTicks);

    /// <param name="portraits">Each entity's portrait.</param>
    public PartyMenu(Party party, MenuText text, Func<RecordId, SpellRecord?> spells, Func<RecordId, RecordId?> portraits, int member = 0)
    {
        Party = party;
        _text = text;
        _spells = spells;
        _portraits = portraits;
        Member = Math.Clamp(member, 0, Party.MaxSize - 1);
        // The original steps back to a slot with a member (DollMenu::InitMenu).
        while (Member > 0 && party.Slots.ElementAtOrDefault(Member) is null)
            Member--;
        Inventory = Layout(PartyList.Inventory).List<InventoryRow>([]);
        Stats = Layout(PartyList.Stats).List<StatRow>([]);
        Skills = Layout(PartyList.Skills).List<SkillRow>([]);
        Spells = Layout(PartyList.Spells).List<SpellRow>([]);
        Refresh();
    }

    /// <param name="random">The stream skill checks and potions draw from; a fresh one if none.</param>
    public static PartyMenu From(PluginSet plugins, Party party, int member = 0, IRandom? random = null) => new(party, MenuText.From(plugins),
        id => plugins.TryGet<SpellRecord>(id), id => plugins.TryGet<EntityRecord>(id)?.Portrait, member)
    {
        Recipes = [.. plugins.InOrder(plugins.All<RecipeRecord>(RecordTypes.Recipe), r => r.Id)],
        Random = random ?? new Lcg(),
    };

    public Party Party { get; }

    /// <summary>The tab is its own header and lists.</summary>
    PartyMenu IPartyWindow.Menu => this;

    bool IPartyWindow.ChangesMember => true;

    /// <summary>The stick's left shows the next list and its right the one before (<see cref="ChangeList"/>).</summary>
    void IPartyWindow.Sideways(int direction) => ChangeList(-direction);

    /// <summary>The party slot of the member shown (<c>gPartyPicker</c>).</summary>
    public int Member { get; private set; }

    public Character? Shown => Party.Slots.ElementAtOrDefault(Member);

    public MenuText Text => _text;

    /// <summary>The list shown, or being slid to.</summary>
    public PartyList List => ListAt(Strip.Page);

    public MenuList<InventoryRow> Inventory { get; }

    public MenuList<StatRow> Stats { get; }

    public MenuList<SkillRow> Skills { get; }

    public MenuList<SpellRow> Spells { get; }

    /// <summary>The lines under the stats list.</summary>
    public ExperienceLines? Experience { get; private set; }

    /// <summary>The party's slots with a member, from the one shown round, as the header's portraits go.</summary>
    public IReadOnlyList<int> PortraitOrder =>
    [
        .. Enumerable.Range(0, Party.MaxSize).Select(i => (Member + i) % Party.MaxSize).Where(i => Party.Slots.ElementAtOrDefault(i) is not null),
    ];

    /// <summary>An entity's portrait.</summary>
    public RecordId? Portrait(RecordId entity) => _portraits(entity);

    /// <summary>The share of the bar the member's hit points fill, of <paramref name="width"/> (<c>WidgetHealthGold</c>).</summary>
    public int HealthBar(int width) => HealthBar(Shown, width);

    /// <summary>The share of the bar a member's hit points fill.</summary>
    public static int HealthBar(Character? member, int width) => member is null ? 0 : HealthBar(member.Hp, member.MaxHp, width);

    /// <summary>The share of the bar <paramref name="hp"/> of <paramref name="maxHp"/> fills: hp ÷ max × width in single precision, truncated.</summary>
    public static int HealthBar(int hp, int maxHp, int width) => maxHp > 0 ? (int)((float)hp / maxHp * width) : 0;

    /// <summary>What a slot of the silhouette shows: the worn item's icon, or the slot's own image of what it takes.</summary>
    public RecordId SlotImage(EquipmentSlot slot) => ShownIcon(slot) ?? MenuImages.EmptySlots[(int)slot];

    /// <summary>
    /// The icon a slot of the silhouette shows for the member shown: what it wears, but in a battle the weapon's slot shows the flask
    /// or potion its combatant holds in hand (<c>DollEquipmentMenu::GetEntityItemId</c>'s weapon slot, <c>0x8003E66C</c>, which
    /// gives the Fire Flask's icon, <c>0x1000</c>, for any held; the port gives the held one's own, the same in the base game).
    /// </summary>
    private RecordId? ShownIcon(EquipmentSlot slot) =>
        slot == EquipmentSlot.Weapon && Shown is { } member && Party.Battle?.InHand(member) is { } held ? held.Icon : Worn(slot)?.Item.Icon;

    /// <summary>What the member shown wears in a slot.</summary>
    public ItemInstance? Worn(EquipmentSlot slot) => Worn(slot, Shown);

    /// <summary>
    /// What a member wears in a slot (<c>DollEquipmentMenu::GetEntityItemId</c>): a gear slot takes the first,
    /// second or third piece of its kind in the gear's order.
    /// </summary>
    public static ItemInstance? Worn(EquipmentSlot slot, Character? member)
    {
        if (member?.Equipment is not { } equipment)
            return null;
        return slot switch
        {
            EquipmentSlot.Weapon => equipment.Weapon,
            EquipmentSlot.Armor => equipment.Armor,
            EquipmentSlot.Shield => equipment.Shield,
            EquipmentSlot.Gloves => Nth(ItemKind.Gloves, 0),
            EquipmentSlot.Ring1 => Nth(ItemKind.Ring, 0),
            EquipmentSlot.Ring2 => Nth(ItemKind.Ring, 1),
            EquipmentSlot.Helmet => Nth(ItemKind.Helmet, 0),
            EquipmentSlot.Amulet => Nth(ItemKind.Amulet, 0),
            EquipmentSlot.Cloak => Nth(ItemKind.Cloak, 0),
            EquipmentSlot.Belt => Nth(ItemKind.Belt, 0),
            EquipmentSlot.Boots => Nth(ItemKind.Boots, 0),
            EquipmentSlot.Wand => Nth(ItemKind.Wand, 0),
            EquipmentSlot.Scroll1 => Nth(ItemKind.Scroll, 0),
            EquipmentSlot.Scroll2 => Nth(ItemKind.Scroll, 1),
            EquipmentSlot.Scroll3 => Nth(ItemKind.Scroll, 2),
            _ => null,
        };

        ItemInstance? Nth(ItemKind kind, int n) => equipment.Gear.OfType<ItemInstance>().Where(i => i.Item.Kind == kind).ElementAtOrDefault(n);
    }

    /// <summary>
    /// Shows the next member, or with a negative step the one before: C-left shows the next and C-right the one before
    /// (<c>PartyMenu.OnCLeft</c> at <c>0x8003e1c8</c>, <c>OnCRight</c> <c>0x8003e1f4</c>). While the header or
    /// the lists are still changing the original does nothing (<c>PartyMenu.CanChange</c>, <c>0x800304b4</c>); the port changes over
    /// from what's shown, the user's choice.
    /// </summary>
    public void ChangeMember(int by)
    {
        if (HasPopup)
            return;
        var order = Enumerable.Range(0, Party.MaxSize).Where(i => Party.Slots.ElementAtOrDefault(i) is not null).ToList();
        if (order.Count < 2)
            return;
        var at = order.IndexOf(Member);
        StartMemberChange();
        Member = order[((at + by) % order.Count + order.Count) % order.Count];
        Refresh();
    }

    /// <summary>
    /// Shows the next list, or with a negative step the one before: the stick's left shows the next, sliding the lists
    /// right, and its right the one before, sliding them left (<c>PartyMenu.ListsOnLeft</c> at <c>0x800319f0</c>,
    /// <c>ListsOnRight</c> <c>0x80031a10</c>). Pressed again while they slide, where the original does nothing, they slide on to
    /// the next, the user's choice.
    /// </summary>
    public void ChangeList(int by)
    {
        if (!HasPopup)
            Strip.Move(by);
    }

    /// <summary>Shows a list at once.</summary>
    /// <param name="among">The lists the window has, in the order the stick steps through them, where it hasn't all four.</param>
    public void ShowList(PartyList list, IReadOnlyList<PartyList>? among = null)
    {
        _lists = among ?? _lists;
        Strip.Show(_lists.TakeWhile(l => l != list).Count());
    }

    /// <summary>Moves the cursor of the popup, or of the list showing.</summary>
    public void MoveCursor(int by)
    {
        if (Message is not null || DetailsPane.Showing)
            return;
        if (Crafting is { } crafting)
        {
            if (crafting.Fade.IsOpen)
                crafting.Rows.Move(by);
            return;
        }
        switch (List)
        {
            case PartyList.Inventory: Inventory.Move(by); break;
            case PartyList.Stats: Stats.Move(by); break;
            case PartyList.Skills: Skills.Move(by); break;
            default: Spells.Move(by); break;
        }
    }

    /// <summary>The list showing, or the crafting popup's while it's up.</summary>
    public IScrollingList Working => Crafting is { } crafting ? crafting.Rows : List switch
    {
        PartyList.Inventory => Inventory,
        PartyList.Stats => Stats,
        PartyList.Skills => Skills,
        _ => Spells,
    };

    /// <summary>Puts the cursor of the popup, or of the list showing, on a row.</summary>
    public void Point(int row)
    {
        if (Message is not null || DetailsPane.Showing)
            return;
        if (Crafting is { } crafting)
        {
            if (crafting.Fade.IsOpen)
                crafting.Rows.Point(row);
            return;
        }
        switch (List)
        {
            case PartyList.Inventory: Inventory.Point(row); break;
            case PartyList.Stats: Stats.Point(row); break;
            case PartyList.Skills: Skills.Point(row); break;
            default: Spells.Point(row); break;
        }
    }

    /// <summary>What C-down shows for the cursor's row, or a crafting popup's recipe's product, or null if it shows nothing.</summary>
    public MenuDetails? Details()
    {
        if (Shown is not { } shown)
            return null;
        if (Crafting is { } crafting)
        {
            // WidgetPotionCraft::CDownFunc and WidgetArmorCraft::CDownFunc; the Healer's popup has none.
            return crafting.Rows.Current?.Recipe is { } recipe && Party.Inventory.Catalog.TryGet(recipe.Product) is { } product
                ? MenuDetailsBuilder.Item(new ItemInstance(product), shown, _text, _spells, Party.Inventory.Catalog)
                : null;
        }
        return List switch
        {
            PartyList.Inventory when Inventory.Current is { } row =>
                MenuDetailsBuilder.Item(row.Instance, shown, _text, _spells, Party.Inventory.Catalog),
            PartyList.Stats when Stats.Current is { } row => MenuDetailsBuilder.Stat(shown.Rules[row.Stat]),
            PartyList.Skills when Skills.Current is { } row => MenuDetailsBuilder.Skill(shown.Rules[row.Skill]),
            PartyList.Spells when Spells.Current is { } row => MenuDetailsBuilder.Spell(row.Spell.Spell, _text, Party.Inventory.Catalog),
            _ => null,
        };
    }

    /// <summary>What C-down shows for an item, for the member shown.</summary>
    public MenuDetails? ItemDetails(ItemInstance item) =>
        Shown is { } shown ? MenuDetailsBuilder.Item(item, shown, _text, _spells, Party.Inventory.Catalog) : null;

    /// <summary>Rebuilds the rows from the party, as a member change or anything that changes the party does.</summary>
    public void Refresh()
    {
        Inventory.Replace(PartyMenuRows.Inventory(Party, Member), resetPastEnd: false);
        if (Shown is { } shown)
        {
            Stats.Replace(PartyMenuRows.Stats(shown), resetPastEnd: false);
            Skills.Replace(PartyMenuRows.Skills(shown), resetPastEnd: true);
            Spells.Replace(PartyMenuRows.Spells(shown), resetPastEnd: true);
            Experience = PartyMenuRows.Experience(shown, _text);
        }
    }

    /// <summary>
    /// Steps the cursor's pulse, the member's and list's changes, and the popup's and details' fades, by a tick. The
    /// fades step once a menu update, a tick (<see cref="PopupFade"/>). The pulse steps twice a frame, as each
    /// of the original's lists steps its scroll menu twice (<c>PartyMenu.ListBaseStep</c>, <c>0x80030888</c>, ends by
    /// stepping the list's children, and the list's own step steps them again, as at <c>0x80035770</c>): 19 frames a
    /// cycle, 3.2 a second, twice the other menus'.
    /// </summary>
    public void Step()
    {
        _pulse.Step();
        _pulse.Step();
        StepPopups();
        if (_frame.Tick())
            StepMotion();
    }

    /// <summary>
    /// The cursor's row's colour now: from <see cref="HighlightFrom"/> toward <see cref="HighlightColor"/>
    /// by whole steps, a 20th of the way rounded toward zero per frame (<c>WidgetFastScrollMenu::Tick</c>).
    /// </summary>
    public Rgba HighlightNow => _pulse.Now(HighlightFrom, HighlightColor);
}
