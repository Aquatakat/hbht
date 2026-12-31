using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What the Party tab's windows are told by whoever shows them: how far their tab has faded, how solid the window is, and whether the mouse is used.</summary>
public sealed class PartySurround
{
    /// <summary>How far the tab has faded into its paper as it's beside the one that's open, from 0 to 1.</summary>
    public float Veil { get; set; }

    /// <summary>How solid what's in the window is, from 0 to 1 (<see cref="PauseMenu.WindowAlpha"/>).</summary>
    public float Opacity { get; set; } = 1;

    /// <summary>Whether the mouse is being used, so that what only it needs shows.</summary>
    public bool HasMouse { get; set; }
}

/// <summary>
/// What the Party tab's windows show (docs/systems/menus.md#the-party-tabs-menus): the tab itself, the loot's window and shops, training, and what a battle came to. All of them know the member shown, the rest of the
/// party and what there is to say of the row that the cursor is on, and each its own lists.
/// </summary>
public abstract class PartyWindowModel : IMenuModel
{
    private static readonly Dictionary<string, (EquipmentSlot Slot, string What)> Slots = MenuModels.Slots.Index().SelectMany(s => new[] { "", MenuModels.WornName, MenuModels.WornChanges }
        .Select(w => (Name: MenuModels.Worn + s.Item + w, Value: ((EquipmentSlot)s.Index, w)))).ToDictionary(s => s.Name, s => s.Value);

    private readonly PartySurround _around;
    private (int, int, int, int, bool, bool, uint, int, int)? _seen;
    private int _version;
    // What's said of the row the cursor is on, as of a version.
    private (int Version, DetailsRows? Rows) _about = (-1, null);

    protected PartyWindowModel(IPartyWindow window, PartySurround around) => (Window, _around) = (window, around);

    /// <summary>The window it's of.</summary>
    public IPartyWindow Window { get; }

    protected PartyMenu Menu => Window.Menu;

    public abstract MenuKind Kind { get; }

    public int Ticks => Window.Overlay.Clock.Ticks;

    // It's there for as long as the pause menu shows the window, whose place another's takes.
    public bool Shown => true;

    public int ShownFrom => 0;

    // The original's cursors pulse from the window's opening on, whatever row they go to.
    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            var now = (Menu.Member, Menu.Refreshes, Menu.ListNumber, Menu.NumberChanges, Window.HasPopup, _around.HasMouse, Menu.Party.Gold, Cursors(), Names());
            if (_seen != now)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    /// <summary>Another number for each way that the window's cursors can be, and what else of its own shows.</summary>
    protected abstract int Cursors();

    // Alaron's can be another without the tab's rows being made again.
    private int Names()
    {
        var names = new HashCode();
        for (var i = 0; i < Menu.Party.Slots.Count; i++)
            names.Add(Menu.Party.Slots[i]?.Name);
        return names.ToHashCode();
    }

    public object? Value(string name)
    {
        if (name.StartsWith(MenuModels.Member, StringComparison.Ordinal))
            return OfShown(name[MenuModels.Member.Length..]);
        return name switch
        {
            MenuModels.Gold => (int)Math.Min(Menu.Party.Gold, int.MaxValue),
            MenuModels.InBattle => Menu.Party.InBattle,
            MenuModels.Mouse => _around.HasMouse && !Window.HasPopup,
            MenuModels.ShownList => Menu.List.ToString(),
            MenuModels.ShownListNumber => Menu.ListNumber,
            MenuModels.About + MenuModels.AboutName => About.Details?.Title ?? "",
            MenuModels.About + MenuModels.AboutIcon => About.Details?.Icon,
            _ => Own(name),
        };
    }

    /// <summary>A value that's only this window's.</summary>
    protected virtual object? Own(string name) => throw new ArgumentException($"{Kind} has nothing called {name}.", nameof(name));

    public float Moving(string name) => name switch
    {
        MenuModels.Veil => _around.Veil,
        MenuModels.WindowOpacity => _around.Opacity,
        _ => throw new ArgumentException($"Nothing called {name} moves.", nameof(name)),
    };

    private object? OfShown(string name) =>
        name == MenuModels.MemberChanges ? Menu.NumberChanges
        : Slots.TryGetValue(name, out var worn) && worn.What == MenuModels.WornChanges ? Menu.SlotChanges(worn.Slot)
        : Of(Menu.Shown, Menu.Member, name);

    /// <summary>Something of a member's, by what both the shown one's values and the party's rows call it.</summary>
    private object? Of(Character? who, int slot, string name)
    {
        if (Slots.TryGetValue(name, out var worn))
            return worn.What == MenuModels.WornName ? PartyMenu.Worn(worn.Slot, who)?.Item.Name ?? "" : Menu.WornIcon(worn.Slot, who);
        return name switch
        {
            MenuModels.MemberName => who?.Name ?? "",
            MenuModels.MemberPortrait => who is null ? null : Menu.Portrait(who.Entity),
            MenuModels.MemberNumber => slot + 1,
            MenuModels.MemberAspect => who?.Rules.AspectIcon(who.Aspect),
            MenuModels.MemberSchool => who?.Rules.SchoolIcon(who.School),
            MenuModels.MemberLevel => who?.Level ?? 0,
            MenuModels.MemberHealth => who is { MaxHp: > 0 } ? (float)who.Hp / who.MaxHp : 0f,
            MenuModels.MemberHealthNow => who?.Hp ?? 0,
            MenuModels.MemberHealthMost => who?.MaxHp ?? 0,
            MenuModels.MemberDead => who is { Hp: <= 0 },
            _ => throw new ArgumentException($"A member of the party has nothing called {name}.", nameof(name)),
        };
    }

    /// <summary>What there is to say of the row that the cursor is on, worked out only for a menu that asks.</summary>
    private DetailsRows About
    {
        get
        {
            if (_about.Version != _version || _about.Rows is null)
                _about = (_version, new DetailsRows(Window.Details()));
            return _about.Rows!;
        }
    }

    public int Rows(string list) => list switch
    {
        MenuModels.Party => Menu.Party.Slots.Count(m => m is not null),
        MenuModels.Items => Menu.Inventory.Rows.Count,
        MenuModels.Stats => Menu.Stats.Rows.Count,
        MenuModels.Skills => Menu.Skills.Rows.Count,
        MenuModels.Spells => Menu.Spells.Rows.Count,
        MenuModels.Experience => Menu.Experience is null ? 0 : 3,
        _ => list.StartsWith(MenuModels.About, StringComparison.Ordinal) ? About.Of(list[MenuModels.About.Length..]).Count : OwnRows(list),
    };

    protected virtual int OwnRows(string list) => throw new ArgumentException($"{Kind} has no list called {list}.", nameof(list));

    public virtual int Cursor(string list) => list switch
    {
        MenuModels.Items => Menu.Inventory.Cursor,
        MenuModels.Stats => Menu.Stats.Cursor,
        MenuModels.Skills => Menu.Skills.Cursor,
        MenuModels.Spells => Menu.Spells.Cursor,
        _ => 0,
    };

    public virtual bool IsUsed(string list) => true;

    public object? Value(string list, int row, string name) => list switch
    {
        MenuModels.Party => OfParty(row, name),
        MenuModels.Items => OfItem(Menu.Inventory.Rows[row], row, name),
        MenuModels.Stats => Menu.Stats.Rows[row] is var stat && name == MenuModels.RowName ? stat.Name : OfNumber(stat.Value, stat.Change, row, name),
        MenuModels.Skills => OfSkill(Menu.Skills.Rows[row], row, name),
        MenuModels.Spells => OfSpell(Menu.Spells.Rows[row], row, name),
        MenuModels.Experience => OfExperience(Menu.Experience!, row, name == MenuModels.RowLabel),
        _ => list.StartsWith(MenuModels.About, StringComparison.Ordinal) ? DetailsRows.Of(About.Of(list[MenuModels.About.Length..])[row], name) : Own(list, row, name),
    };

    protected virtual object? Own(string list, int row, string name) => throw new ArgumentException($"{Kind} has no list called {list}.", nameof(list));

    private object? OfParty(int row, string name)
    {
        var slot = -1;
        for (var left = row; left >= 0; left--)
        {
            do
                slot++;
            while (Menu.Party.Slots[slot] is null);
        }
        if (name != MenuModels.MemberPlace)
            return Of(Menu.Party.Slots[slot], slot, name);
        var place = 0;
        for (var at = Menu.Member; at != slot; at = (at + 1) % Menu.Party.Slots.Count)
            place += Menu.Party.Slots[at] is null ? 0 : 1;
        return place;
    }

    protected object? OfItem(InventoryRow item, int row, string name) => name switch
    {
        MenuModels.RowName => item.Item.Name,
        MenuModels.RowIcon => item.Item.Icon,
        MenuModels.ItemCount => item.Quantity,
        MenuModels.ItemWearer => item.Wearer is { } wearer && Menu.Party.Slots[wearer] is { } who ? Menu.Portrait(who.Entity) : null,
        MenuModels.ItemWearerName => item.Wearer is { } wearer ? Menu.Party.Slots[wearer]?.Name ?? "" : "",
        MenuModels.ItemPrice => PriceOf(item),
        MenuModels.RowNumber => row + 1,
        _ => throw NoValue(name),
    };

    protected virtual int PriceOf(InventoryRow item) => 0;

    protected static object? OfSkill(SkillRow skill, int row, string name) => name switch
    {
        MenuModels.RowName => skill.Name,
        MenuModels.RowIcon => skill.Icon,
        _ => OfNumber(skill.Value, skill.Change, row, name),
    };

    protected static object? OfSpell(SpellRow spell, int row, string name) => name switch
    {
        MenuModels.RowName => spell.Name,
        MenuModels.RowIcon => spell.Symbol,
        MenuModels.SpellRank => spell.Rank,
        MenuModels.SpellAspect => spell.Aspect,
        MenuModels.SpellSchool => spell.School,
        MenuModels.RowNumber => row + 1,
        _ => throw NoValue(name),
    };

    private static object? OfNumber(int value, int change, int row, string name) => name switch
    {
        MenuModels.RowValue => value,
        MenuModels.RowChange => change,
        MenuModels.RowRaised => change > 0,
        MenuModels.RowLowered => change < 0,
        MenuModels.RowNumber => row + 1,
        _ => throw NoValue(name),
    };

    private static string OfExperience(ExperienceLines lines, int row, bool isLabel) => row switch
    {
        0 => isLabel ? lines.RemainingLabel : lines.Remaining,
        1 => isLabel ? lines.TotalLabel : lines.Total,
        _ => isLabel ? lines.NextLevelLabel : lines.NextLevel,
    };

    protected static ArgumentException NoValue(string name) => new($"A row has nothing called {name}.", nameof(name));

    /// <summary>The button that a command does what that does, or null for one that isn't any's.</summary>
    public static MenuAction? ActionOf(string command) => command switch
    {
        MenuModels.ListNext => MenuAction.Left,
        MenuModels.ListPrevious => MenuAction.Right,
        MenuModels.TabNext => MenuAction.TabNext,
        MenuModels.TabPrevious => MenuAction.TabPrevious,
        MenuModels.Appraise => MenuAction.Appraise,
        _ => null,
    };

    /// <summary>Which kind of menu has the presses, with a window up: the window's own, or that of what's over it.</summary>
    public static MenuKind OnTop(IPartyWindow window) => window switch
    {
        { Overlay.Help: not null } => MenuKind.Hint,
        { DetailsPane.Showing: true } => MenuKind.Details,
        { Menu.Crafting: not null } => MenuKind.Crafting,
        PartyMenu => MenuKind.Party,
        BarterMenu => MenuKind.Barter,
        TrainingMenu => MenuKind.Training,
        _ => MenuKind.Spoils,
    };

    /// <summary>The model of whichever window it is.</summary>
    public static PartyWindowModel Of(IPartyWindow window, PartySurround around) => window switch
    {
        PartyMenu => new PartyModel(window, around),
        BarterMenu barter => new BarterModel(barter, around),
        TrainingMenu training => new TrainingModel(training, around),
        PostBattleMenu spoils => new SpoilsModel(spoils, around),
        _ => throw new NotSupportedException($"There's no kind of menu for a {window.GetType().Name}."),
    };
}

/// <summary>The Party tab's.</summary>
public sealed class PartyModel(IPartyWindow window, PartySurround around) : PartyWindowModel(window, around)
{
    public override MenuKind Kind => MenuKind.Party;

    protected override int Cursors() => HashCode.Combine(Menu.Inventory.Cursor, Menu.Stats.Cursor, Menu.Skills.Cursor, Menu.Spells.Cursor);
}

/// <summary>The loot's window's and a shop's.</summary>
public sealed class BarterModel(BarterMenu barter, PartySurround around) : PartyWindowModel(barter, around)
{
    public override MenuKind Kind => MenuKind.Barter;

    protected override int Cursors() => HashCode.Combine(Menu.Inventory.Cursor, barter.Pile.Cursor, barter.OnPile, barter.Pile.Rows.Count);

    protected override object? Own(string name) => name switch
    {
        MenuModels.Shop => barter.Shop is not null,
        MenuModels.Using => barter.OnPile ? "Pile" : "Items",
        MenuModels.Summary => barter.PileLine,
        MenuModels.Found => barter.Loot?.Gold ?? 0,
        MenuModels.Price => barter.Price,
        _ => base.Own(name),
    };

    protected override int OwnRows(string list) => list == MenuModels.Pile ? barter.Pile.Rows.Count : base.OwnRows(list);

    public override int Cursor(string list) => list == MenuModels.Pile ? barter.Pile.Cursor : base.Cursor(list);

    // The other one's row is as plain as the rest, though it's kept in sight.
    public override bool IsUsed(string list) => list == MenuModels.Pile ? barter.OnPile : !barter.OnPile;

    protected override object? Own(string list, int row, string name) =>
        list != MenuModels.Pile ? base.Own(list, row, name) : name == MenuModels.ItemPrice ? barter.PriceOf(barter.Pile.Rows[row], isStock: true) : OfItem(barter.Pile.Rows[row], row, name);

    protected override int PriceOf(InventoryRow item) => barter.PriceOf(item, isStock: false);
}

/// <summary>A trainer's.</summary>
public sealed class TrainingModel(TrainingMenu training, PartySurround around) : PartyWindowModel(training, around)
{
    public override MenuKind Kind => MenuKind.Training;

    protected override int Cursors() => HashCode.Combine(training.Skills.Cursor, training.Spells.Cursor, Menu.Skills.Cursor, Menu.Spells.Cursor, training.Followed);

    protected override object? Own(string name) => name switch
    {
        MenuModels.CostExperience => training.PriceLines[0],
        MenuModels.CostRemaining => training.PriceLines[1],
        MenuModels.CostGold => training.PriceLines[2],
        _ => base.Own(name),
    };

    protected override int OwnRows(string list) => list switch
    {
        MenuModels.TaughtSkills => training.Skills.Rows.Count,
        MenuModels.TaughtSpells => training.Spells.Rows.Count,
        _ => base.OwnRows(list),
    };

    public override int Cursor(string list) => list switch
    {
        MenuModels.TaughtSkills => training.Skills.Cursor,
        MenuModels.TaughtSpells => training.Spells.Cursor,
        _ => base.Cursor(list),
    };

    // The member's is as plain as the rest where they haven't what the trainer's is on (WidgetMenuSpells::SetHighlight).
    public override bool IsUsed(string list) => list is MenuModels.TaughtSkills or MenuModels.TaughtSpells || training.Followed;

    protected override object? Own(string list, int row, string name) => list switch
    {
        MenuModels.TaughtSkills => OfSkill(training.Skills.Rows[row], row, name),
        MenuModels.TaughtSpells => OfSpell(training.Spells.Rows[row], row, name),
        _ => base.Own(list, row, name),
    };
}

/// <summary>What a battle came to.</summary>
public sealed class SpoilsModel(PostBattleMenu spoils, PartySurround around) : PartyWindowModel(spoils, around)
{
    public override MenuKind Kind => MenuKind.Spoils;

    protected override int Cursors() => HashCode.Combine(Menu.Stats.Cursor, Menu.Skills.Cursor, Menu.Spells.Cursor);

    protected override object? Own(string name) => name switch
    {
        MenuModels.Earned => spoils.Earned,
        MenuModels.CostExperience => spoils.CostLines[0],
        MenuModels.CostRemaining => spoils.CostLines[1],
        _ => base.Own(name),
    };

    protected override int OwnRows(string list) => list == MenuModels.Levelled ? spoils.Levelled.Count : base.OwnRows(list);

    protected override object? Own(string list, int row, string name) => list == MenuModels.Levelled ? spoils.Levelled[row] : base.Own(list, row, name);
}

/// <summary>What the core says of an item, a spell, a skill or a stat (<see cref="MenuDetails"/>), as the rows of the lists that a menu has for it.</summary>
internal sealed class DetailsRows(MenuDetails? details)
{
    public MenuDetails? Details => details;

    public IReadOnlyList<DetailLine> Of(string list) => details is null ? [] : list switch
    {
        MenuModels.Lines => details.Lines,
        // Only armor's are pinned by their foot (MenuDetailsBuilder).
        MenuModels.Needs => details.FooterBottom is null ? details.Footer : [],
        MenuModels.Totals => details.FooterBottom is null ? [] : details.Footer,
        _ => throw new ArgumentException($"There's no list called {list}.", nameof(list)),
    };

    public static object? Of(DetailLine line, string name) => name switch
    {
        MenuModels.RowText => Word(line.Left, 0)?.Text ?? "",
        MenuModels.LineWraps => line.Wrap,
        MenuModels.LineIndented => line.Indent,
        MenuModels.RowIcon => Picture(line.Left),
        MenuModels.LineSubject => Word(line.Left, 1)?.Text ?? "",
        MenuModels.RowValue => Word(line.Right, 0)?.Text ?? "",
        MenuModels.LineTotal => Word(line.Right, 1)?.Text ?? "",
        MenuModels.RowRaised => Word(line.Right, 1)?.Color == MenuDetailsBuilder.Gain,
        MenuModels.RowLowered => Word(line.Right, 1)?.Color == MenuDetailsBuilder.Loss,
        MenuModels.SpellAspect => Picture(line.Right),
        _ => throw new ArgumentException($"A line of the details has nothing called {name}.", nameof(name)),
    };

    private static DetailText? Word(IReadOnlyList<DetailPiece> pieces, int n) => pieces.OfType<DetailText>().ElementAtOrDefault(n);

    private static object? Picture(IReadOnlyList<DetailPiece> pieces) => pieces.OfType<DetailImage>().FirstOrDefault()?.Image;
}

/// <summary>The details over a window's, which are there still for their menu to fade out on (<see cref="DetailsPane"/>).</summary>
/// <param name="pane">The window's, or null for none, which shows nothing.</param>
public sealed class DetailsModel(DetailsPane? pane) : IMenuModel
{
    public static DetailsModel None { get; } = new(null);

    private (int Opening, DetailsRows Rows) _rows = (0, new DetailsRows(null));

    public DetailsPane? Pane => pane;

    public MenuKind Kind => MenuKind.Details;

    public int Ticks => pane?.Clock.Ticks ?? 0;

    public bool Shown => pane is { IsUp: true };

    public int ShownFrom => pane is null ? 0 : pane.IsUp ? pane.OpenedAt : pane.ClosedFrom;

    public int StartedFrom => pane?.OpenedAt ?? 0;

    public int Version => pane?.Openings ?? 0;

    private DetailsRows Rows()
    {
        if (_rows.Opening != Version)
            _rows = (Version, new DetailsRows(pane!.Said));
        return _rows.Rows;
    }

    public object? Value(string name) => name switch
    {
        MenuModels.AboutName => Rows().Details?.Title ?? "",
        MenuModels.AboutIcon => Rows().Details?.Icon,
        _ => throw new ArgumentException($"The details have nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => Rows().Of(list).Count;

    public int Cursor(string list) => 0;

    public object? Value(string list, int row, string name) => DetailsRows.Of(Rows().Of(list)[row], name);
}

/// <summary>A skill's popup over the Party tab, which is there still for its menu to fade out on (<see cref="CraftingMenu"/>).</summary>
/// <param name="menu">The tab's, or null for none, which shows nothing.</param>
public sealed class CraftingModel(PartyMenu? menu) : IMenuModel
{
    public static CraftingModel None { get; } = new(null);

    private (CraftingMenu? Its, int Cursor) _seen;
    private int _version;

    private CraftingMenu? Its => menu?.Crafting ?? menu?.LastCrafting;

    public MenuKind Kind => MenuKind.Crafting;

    public int Ticks => menu?.Overlay.Clock.Ticks ?? 0;

    public bool Shown => menu?.Crafting is { Fade.IsUp: true };

    public int ShownFrom => Its is not { Life: var life } ? 0 : Shown ? life.OpenedAt : life.ClosedFrom;

    // Its cursor pulses with the tab's, as the original's do.
    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            var now = (Its, Its?.Rows.Cursor ?? 0);
            if (_seen != now)
                (_seen, _version) = (now, _version + 1);
            return _version;
        }
    }

    public object? Value(string name) => name switch
    {
        MenuModels.CraftingTitle => Its?.Title ?? "",
        MenuModels.CraftingTask => (Its?.Task ?? CraftingTask.Potions).ToString(),
        _ => throw new ArgumentException($"A skill's popup has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list == MenuModels.CraftingRows ? Its?.Rows.Rows.Count ?? 0 : throw new ArgumentException($"A skill's popup has no list called {list}.", nameof(list));

    public int Cursor(string list) => Its?.Rows.Cursor ?? 0;

    public object? Value(string list, int row, string name)
    {
        var its = Its!.Rows.Rows[row];
        return name switch
        {
            MenuModels.RowText => its.Text,
            MenuModels.RowIcon => its.Recipe is { } recipe ? menu!.Party.Inventory.Catalog.TryGet(recipe.Product)?.Icon : null,
            MenuModels.RowPortrait => its.Member is { } slot && menu!.Party.Slots.ElementAtOrDefault(slot) is { } who ? menu.Portrait(who.Entity) : null,
            MenuModels.RowHealth => its.Health ?? "",
            MenuModels.RowNumber => row + 1,
            _ => throw new ArgumentException($"A row has nothing called {name}.", nameof(name)),
        };
    }
}

/// <summary>The help over a window (<see cref="MenuOverlay.Help"/>).</summary>
/// <param name="overlay">The window's popups, or null for none, which shows nothing.</param>
public sealed class HintModel(MenuOverlay? overlay) : IMenuModel
{
    public static HintModel None { get; } = new(null);

    private (string? Text, bool WasUp, int From) _seen;

    public MenuKind Kind => MenuKind.Hint;

    public int Ticks => overlay?.Clock.Ticks ?? 0;

    public bool Shown => overlay?.Help is not null;

    public int ShownFrom
    {
        get
        {
            if (Shown != _seen.WasUp)
                _seen = (overlay!.Help ?? _seen.Text, Shown, Ticks);
            return _seen.From;
        }
    }

    public int StartedFrom => 0;

    public int Version => overlay?.Helps ?? 0;

    public object? Value(string name) => name == MenuModels.HintText ? overlay?.Help ?? _seen.Text ?? "" : throw new ArgumentException($"The help has nothing called {name}.", nameof(name));

    public int Rows(string list) => throw new ArgumentException($"The help has no list called {list}.", nameof(list));

    public int Cursor(string list) => Rows(list);

    public object? Value(string list, int row, string name) => Rows(list);
}

/// <summary>A kind of menu with nothing up, for its view to have meanwhile.</summary>
public sealed class NoModel(MenuKind kind) : IMenuModel
{
    public MenuKind Kind => kind;
    public int Ticks => 0;
    public bool Shown => false;
    public int ShownFrom => 0;
    public int StartedFrom => 0;
    public int Version => 0;

    public object? Value(string name) => throw new InvalidOperationException("There's nothing up to ask.");
    public int Rows(string list) => 0;
    public int Cursor(string list) => 0;
    public object? Value(string list, int row, string name) => Value(name);
}
