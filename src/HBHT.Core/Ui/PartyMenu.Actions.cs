using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>What A does on the Party tab, and the popups it opens (<c>DollMenuLists::AFunc</c>).</summary>
/// <remarks>
/// <para>
/// <b>The inventory</b> (<c>WidgetInvShop::AFunc</c>): A on a worn item takes it off, into the inventory;
/// on a carried one, the member shown drinks a potion, reads a scroll, or equips anything else, putting
/// back what it replaces. What can't be done says why in a message.
/// </para>
/// <para>
/// <b>The skills</b> (<c>WidgetSkillInfo::AFunc</c>, in trek only): A on the Alchemist, Mechanic or Healer
/// opens their popup. A on a spell or a stat does nothing.
/// </para>
/// <para>
/// A popup takes every press while it's open, as the original's widget handler gives them to the top
/// widget: the stick moves its cursor, A chooses, B closes it, and the member and list can't change. A
/// message closes with A, B or C-down; one a crafting popup shows closes that popup too, so each opening
/// does one task.
/// </para>
/// <para>
/// A crafting popup and C-down's details fade in as they open and out as they close (<see cref="PopupFade"/>), and
/// while either fades, no press reaches it or the tab under it, as the original's handler gives them to the top widget
/// only once it's open. The details take the presses while they show, and do nothing with them.
/// </para>
/// </remarks>
public sealed partial class PartyMenu
{
    /// <summary>The stream skill checks and potions draw from.</summary>
    public IRandom Random { get; set; } = new Lcg();

    /// <summary>The recipes the Alchemist and Mechanic offer, in order.</summary>
    public IReadOnlyList<RecipeRecord> Recipes { get; init; } = [];

    /// <summary>Says that an item was used, or is to be, to the triggers on that (<see cref="Events.GameEvents.ItemUsed"/>), with where what they say goes. Whether there's any for it.</summary>
    public Func<RecordId, Action<string>, bool>? ItemUsed { get; set; }

    /// <summary>The message and C-down's details, which take the presses ahead of the tab and the crafting popup.</summary>
    public MenuOverlay Overlay { get; } = new();

    /// <summary>A message over everything, which A, B or C-down closes.</summary>
    public MenuMessage? Message => Overlay.Message;

    /// <summary>A skill's popup, under any message, kept while it fades out.</summary>
    public CraftingMenu? Crafting { get; private set; }

    /// <summary>The skill's popup that was up last, which its menu has still to fade out.</summary>
    public CraftingMenu? LastCrafting { get; private set; }

    /// <summary>C-down's details, over the tab or the crafting popup.</summary>
    public DetailsPane DetailsPane => Overlay.Details;

    /// <summary>Whether a popup or the details are taking the presses, fading or not.</summary>
    public bool HasPopup => Overlay.HasPopup || Crafting is not null;

    /// <summary>The crafting popup, if it's open and nothing over it takes the presses.</summary>
    private CraftingMenu? OpenCraftingPopup => Crafting is { Fade.IsOpen: true } crafting && !DetailsPane.Showing ? crafting : null;

    /// <summary>
    /// C-down pressed: shows the details of the cursor's row, or of the crafting popup's recipe, unless a popup is
    /// fading or the details already show. A message closes first (<see cref="CloseMessage"/>).
    /// </summary>
    public void PressDetails() =>
        Overlay.PressDetails(Message is null && (Crafting is null || OpenCraftingPopup is not null) ? Details() : null);

    /// <summary>C-down let go: the details fade out once they're open.</summary>
    public void ReleaseDetails() => Overlay.ReleaseDetails();

    /// <summary>Steps the crafting popup's and the details' fades by a tick, dropping the popup once it's gone.</summary>
    private void StepPopups()
    {
        if (Crafting is { } crafting)
        {
            crafting.Fade.Advance();
            if (crafting.Fade.IsGone)
                (Crafting, LastCrafting) = (null, crafting);
        }
        Overlay.Step();
    }

    /// <summary>A: closes a message, chooses in a popup, or uses the cursor's row.</summary>
    public void Accept()
    {
        if (Message is not null)
            CloseResult();
        else if (DetailsPane.Showing)
            return;
        else if (Crafting is not null)
        {
            if (OpenCraftingPopup is { } crafting)
                Choose(crafting);
        }
        else if (List == PartyList.Inventory && Inventory.Current is { } item)
            Use(item);
        else if (List == PartyList.Skills && Skills.Current is { } skill)
            OpenCrafting(skill.Skill);
    }

    /// <summary>
    /// B: closes the message, or fades the popup out (<c>MenuPopup.OnB</c>, <c>0x80055e10</c>). False if there's none and
    /// the details don't show, so B closes the menu.
    /// </summary>
    public bool Back()
    {
        if (Message is not null)
            CloseResult();
        else if (OpenCraftingPopup is { } crafting)
            Close(crafting);
        else if (Crafting is null && !DetailsPane.Showing)
            return false;
        return true;
    }

    /// <summary>C-down or C-up on the message: closes it alone (<c>TextPopup.Close</c>, <c>0x80044C5C</c>), a crafting list under it staying. True if there was one.</summary>
    public bool CloseMessage() => Overlay.CloseMessage();

    /// <summary>
    /// A or B on the message: closes it, and fades out the crafting popup under it if it showed its result, as B on the list
    /// would (<c>MenuPopup.OnResultClosed</c>, <c>0x80055C50</c>).
    /// </summary>
    private void CloseResult()
    {
        if (Message is { FromCrafting: true } && Overlay.MessageOpen && Crafting is { } crafting)
            Close(crafting);
        Overlay.CloseMessage();
    }

    private void Close(CraftingMenu crafting)
    {
        if (crafting.Fade.IsUp)
            crafting.Life.ClosedFrom = Overlay.Clock.Ticks;
        crafting.Fade.Close();
    }

    // A plugin older than the messages in code has none, and says nothing.
    private void Say(string? text, bool fromCrafting = false)
    {
        if (text is not null)
            Overlay.Say(new MenuMessage(text, fromCrafting ? PopupAbout.Making : PopupAbout.Anything));
    }

    private string Format(int line, params object[] args) => _text.Format(line, args);

    private InventoryMessages? Messages => Party.Inventory.Catalog.Rules.Messages;

    // WidgetInvShop::AFunc. Whatever it does that isn't refused with a message, PartyMenu.InventoryA (0x80035fa0) ends
    // at 0x80036694 by crossfading the silhouette's changed slots and the header's numbers (PartyMenu.EquipmentChange,
    // HealthGoldChange): a potion drunk, a scroll read whatever it says, an item put on or taken off, a flask taken in hand.
    private void Use(InventoryRow row)
    {
        if (Shown is not { } member)
            return;
        var slots = WornIcons;
        if (Use(member, row))
            ChangeHeader(slots, isOther: false);
    }

    // A on the row: whether it did something. What a battle allows is the battle's (Battle.Refuses, Battle.HoldFlask), and what the member
    // and the item allow the party's and the item's; here is only which of them A asks, and what it says when they refuse.
    private bool Use(Character member, InventoryRow row)
    {
        if (row.Wearer is { } slot)
            return TakeOff(row, slot);
        switch (row.Item.Kind)
        {
            case ItemKind.Potion when Party.Battle is { } battle:
                var held = battle.HoldFlask(member, row.Item);
                if (held != EquipRefusal.None)
                    return Refused(held, member, row);
                Refresh();
                return true;
            case ItemKind.Potion:
                var drink = Potions.Drink(Party, member, row.Item, Random);
                Say(drink switch
                {
                    DrinkResult.NotNow => Messages?.PotionNotNow,
                    DrinkResult.NotInTrek => Messages?.PotionNotInTrek,
                    _ => null,
                });
                Refresh();
                if (drink == DrinkResult.Drunk)
                    ItemUsed?.Invoke(row.Item.Id, text => Say(text));
                return drink == DrinkResult.Drunk;
            case ItemKind.Scroll when !Party.InBattle:
                Read(member, row.Item);
                Refresh();
                ItemUsed?.Invoke(row.Item.Id, text => Say(text));
                return true;
            case ItemKind.Misc or ItemKind.Key when !Party.InBattle && ItemUsed?.Invoke(row.Item.Id, text => Say(text)) == true:
                // What can't be worn has a use where a mod gives it one.
                Refresh();
                return true;
            default:
                // A scroll too in a battle (Party.EquipScroll, 0x80075A58): worn in a gear slot, its spell on C-up, no turn spent.
                return Equip(member, row);
        }
    }

    // Taking off: the Archmage Staff stays with its wielder, and an item the inventory has no room for
    // stays on without a word, as the original's does. False only for what's refused, as the original's no room
    // still ends with the header's crossfade.
    private bool TakeOff(InventoryRow row, int slot)
    {
        if (Party.Slots.ElementAtOrDefault(slot) is not { } wearer)
            return false;
        switch (Party.TakeOff(wearer, row.Instance))
        {
            case EquipRefusal.Fixed:
                Say(Format(MenuText.PowerfulMagic, row.Item.Name, wearer.Name));
                return false;
            case EquipRefusal.NotTheirTurn:
                Say(_text[MenuText.NotTheirTurnToRemove]);
                return false;
            case EquipRefusal.NotInBattle:
                Say(_text[MenuText.NotInCombat]);
                return false;
        }
        Refresh();
        return true;
    }

    // Whether it was put on.
    private bool Equip(Character member, InventoryRow row)
    {
        var refusal = Party.Equip(member, row.Item.Id);
        if (refusal != EquipRefusal.None)
            return Refused(refusal, member, row);
        Refresh();
        // The cursor stays where it was, or on what's left of the stack it equipped from.
        if (Inventory.Rows.Select((r, i) => (r, i)).FirstOrDefault(e => e.r.Wearer is null && e.r.Item == row.Item) is { r: not null } left)
            Inventory.Point(left.i);
        return true;
    }

    // Party::GetEquipError's messages (equip_error_labels). Too many rings, no gear slot free, or no room for
    // what it replaces give the general one, as GetEquipError3 and the item kinds' functions return 1, and so do body armor and a shield
    // in a battle. False, as nothing was done.
    private bool Refused(EquipRefusal refusal, Character member, InventoryRow row)
    {
        Say(refusal switch
        {
            EquipRefusal.WrongAspect => _text[MenuText.WrongAspect],
            EquipRefusal.NeedsStrength => _text[MenuText.NeedsStrength],
            EquipRefusal.NeedsIntelligence => _text[MenuText.NeedsIntelligence],
            EquipRefusal.NotTheirTurn => _text[MenuText.NotTheirTurnToEquip],
            EquipRefusal.DrunkInBattle => _text[MenuText.PotionFromCUp],
            // The port's refusal: the original lets the staff be replaced, and it vanishes.
            EquipRefusal.Fixed when member.Equipment.Weapon is { } staff => Format(MenuText.PowerfulMagic, staff.Item.Name, member.Name),
            _ => _text[MenuText.CantEquip],
        });
        return false;
    }

    // Party::UseScroll, which says how it went whatever happens.
    private void Read(Character member, Item scroll)
    {
        var result = Party.ReadScroll(member, scroll.Id, id => _spells(id) ?? throw new KeyNotFoundException($"No spell {id}."));
        Say(result switch
        {
            ScrollResult.Learned => Format(MenuText.Learned, member.Name, scroll.Bonuses.Spell is { } s ? _spells(s.Spell)?.Name ?? "" : ""),
            ScrollResult.NotAWizard => _text[MenuText.OnlyWizards],
            ScrollResult.NoSpell => Messages?.ScrollNoSpell,
            ScrollResult.AlreadyKnown => Format(MenuText.AlreadyKnows, member.Name),
            ScrollResult.NeedsWizard => _text[MenuText.NeedsWizardRank],
            _ => _text[MenuText.WrongSchool],
        });
    }

    // get_crafting_menu, from the skill's records (docs/systems/characters.md#skill-actions): a skill with one action in the Party tab opens it, one with more a popup of
    // them under its ActionsTitle (the Healer's three tasks); a skill with none, as every one in a battle, does nothing.
    private void OpenCrafting(SkillId skill)
    {
        if (Shown is not { } member)
            return;
        var actions = SkillActions.InMenu(Party, member, skill);
        if (actions.Count == 1)
        {
            Open(member, new SkillActionChoice(skill, actions[0]), Member, null);
        }
        else if (actions.Count > 1)
        {
            var record = member.Rules[skill];
            Crafting = new CraftingMenu(CraftingTask.Actions, record.ActionsTitle ?? record.Name,
                [.. actions.Select(a => new CraftingRow(a.Name, Action: a))], Member, life: Opens()) { Skill = skill };
        }
    }

    // An action taken up: a craft's recipes (WidgetPotionCraft, WidgetArmorCraft), or with none offered what its text's None says (the
    // Mechanic's makeArmorMenu); else whom to use it at. From the popup of a skill's actions, in the same popup (life).
    private void Open(Character member, SkillActionChoice choice, int user, PopupLife? life)
    {
        var action = choice.Action;
        if (action.Craft is not { } manner)
        {
            Crafting = Targets(user, choice, life);
            return;
        }
        var rows = RecipeRows(member, choice.Skill.Record);
        if (rows.Count == 0 && action.Text?.None is { } none)
            Say(ActionText.Fill(none, user: member.Name));
        else
            Crafting = new CraftingMenu(manner == CraftManner.Armor ? CraftingTask.Armor : CraftingTask.Potions, action.Name, rows, user, life: life ?? Opens())
                { Action = choice };
    }

    private PopupLife Opens() => new(Overlay.Clock.Ticks);

    // WidgetPotionCraft and WidgetArmorCraft list each recipe offered by its product's name.
    private List<CraftingRow> RecipeRows(Character member, RecordId skill) =>
    [
        .. Items.Crafting.Offered(Party, member, Recipes.Where(r => r.Skill == skill))
            .Select(r => new CraftingRow(Party.Inventory.Catalog.TryGet(r.Product)?.Name ?? r.Product.ToString(), Recipe: r)),
    ];

    private void Choose(CraftingMenu crafting)
    {
        if (crafting.Rows.Current is not { } row || Party.Slots.ElementAtOrDefault(crafting.User) is not { } user)
            return;
        switch (crafting.Task)
        {
            case CraftingTask.Potions:
                Crafted(crafting.Action, user, row.Recipe!, Items.Crafting.Brew(Party, user, row.Recipe!, Random));
                break;
            case CraftingTask.Armor:
                Crafted(crafting.Action, user, row.Recipe!, Items.Crafting.MakeArmor(Party, user, row.Recipe!, Random));
                break;
            case CraftingTask.Actions when crafting.Skill is { } skill:
                Open(user, new SkillActionChoice(skill, row.Action!), crafting.User, crafting.Life);
                break;
            case CraftingTask.Members when crafting.Action is { } choice:
                var target = Party.Slots[row.Member!.Value]!;
                if (SkillActions.StatChoice(choice.Action) is [_, ..] stats)
                {
                    Crafting = new CraftingMenu(CraftingTask.Stats, choice.Action.Name,
                    [
                        .. stats.Select(Stat.TryOf).OfType<Stat>().Where(user.Rules.Has).Select(s => new CraftingRow(user.Rules[s].Name, Stat: s)),
                    ], crafting.User, row.Member, crafting.Life) { Action = choice };
                    break;
                }
                Healed(choice.Action.Text, user, target, SkillActions.Use(Party, user, choice, target, Random));
                break;
            case CraftingTask.Stats when crafting.Action is { } choice && Party.Slots.ElementAtOrDefault(crafting.Target ?? -1) is { } restored:
                var stat = row.Stat!.Value;
                Healed(choice.Action.Text, user, restored, SkillActions.Use(Party, user, choice, restored, Random, stat), row.Text);
                break;
        }
    }

    // A craft's result in its action's words (ActionText): made, or failed, or in the potions' manner (WidgetPotionCraft::AFunc) without the
    // ingredients, missing; a flask's from its flask lines, if it has them (1.0's 458-460). Armor's says failed for anything but made.
    private void Crafted(SkillActionChoice? choice, Character user, RecipeRecord recipe, CraftResult result)
    {
        var text = choice?.Action.Text;
        var product = Party.Inventory.Catalog.TryGet(recipe.Product);
        var flask = product is not null && Potions.IsFlask(product) ? text?.Flask : null;
        var line = result switch
        {
            CraftResult.Made => flask?.Done ?? text?.Done,
            CraftResult.MissingIngredients when choice?.Action.Craft == CraftManner.Potion => flask?.Missing ?? text?.Missing,
            _ => flask?.Failed ?? text?.Failed,
        };
        Result(line is null ? null : ActionText.Fill(line, user: user.Name, product: product?.Name ?? recipe.Product.ToString()));
    }

    // WidgetMenuHealer::LayOnHands and HealWithHerbs: the living members, but not the user for an action never at them (Lay On
    // Hands), in the same popup as the tasks, its title and list rebuilt in it (Healer.ShowLayOnHandsList, 0x800038e4, and
    // ShowHerbList and ShowRestoreMembers), so it neither fades nor stops taking presses.
    private CraftingMenu Targets(int user, SkillActionChoice choice, PopupLife? life)
    {
        var rows = new List<CraftingRow>();
        foreach (var (member, slot) in Party.Slots.Select((m, i) => (m, i)))
        {
            if (member is null || !SkillActions.Treats(choice.Action, Party.Slots[user]!, member))
                continue;
            rows.Add(new CraftingRow(member.Name, Member: slot, Health: Format(MenuText.Health, member.Hp, member.MaxHp)));
        }
        return new CraftingMenu(CraftingTask.Members, choice.Action.Name, rows, user, life: life ?? Opens()) { Action = choice };
    }

    // Party::PrintHeal, HerbHeal's and HealingFunc2's messages, in the action's words (ActionText): done, not needed, or failed, which
    // something it uses being missing says too. A restore names the stat chosen.
    private void Healed(ActionText? text, Character user, Character who, HealResult result, string? stat = null)
    {
        var line = result.Outcome switch
        {
            HealOutcome.Healed => text?.Done,
            HealOutcome.AlreadyWell => text?.NotNeeded,
            _ => text?.Failed,
        };
        Result(line is null ? null : ActionText.Fill(line, user: user.Name, target: who.Name, amount: result.Amount, stat: stat));
    }

    // WidgetCrafting::TextPopup: the result, and the menu brought up to date under it. Showing it (MenuPopup.ShowResult,
    // 0x80055ed4) crossfades the header's numbers (PartyMenu.HealthGoldChange), whoever
    // it healed and whatever it did, for the member whose skill it is, the member shown.
    private void Result(string? text)
    {
        Say(text, fromCrafting: true);
        Refresh();
        ChangeNumbers();
    }
}
