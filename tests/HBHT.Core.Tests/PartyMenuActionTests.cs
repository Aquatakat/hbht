using HBHT.Core.Characters;
using CharacterParty = HBHT.Core.Characters.Party;
using HBHT.Core.Items;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.MenuSteps;

namespace HBHT.Core.Tests;

/// <summary>Potions, flasks and the inventory record's messages for them, for the potion and Party tab tests.</summary>
internal static class PotionData
{
    public static ItemRecord Of(BasePotion potion) =>
        ItemData.NewItem(0, ItemKind.Potion) with
        {
            Id = PotionId(potion),
            Name = potion.ToString(),
            Description = $"{potion} potion.",
            Effects = MagicData.Potion(potion).Effects,
            Duration = MagicData.Potion(potion).Duration,
            Use = MagicData.Use(potion),
            KeptAfterBattle = potion == BasePotion.Stealth,
        };

    public static readonly InventoryMessages Messages = new("Not now.", "Not in trek.", "Only the lighthouse.");

    public static ItemCatalog Catalog(params ItemRecord[] more) => ItemData.CatalogWith(TradeData.Rules() with { Messages = Messages },
        [TradeData.Spice, TradeData.Herb, TradeData.Gem, TradeData.Hide, TradeData.Leather, .. Enum.GetValues<BasePotion>().Select(Of), .. more]);

    /// <summary>A member called <paramref name="name"/>, with the given skills and a distinct entity.</summary>
    public static Character Member(string name, int n = 0, SkillLevels? skills = null, int intelligence = 18, int stamina = 30,
        int strength = 15) => ItemData.Alaron(e => (e with { Id = RecordId.Hex(RecordTypes.Entity, 0x0300 + n), Name = name })
            .WithLevel(1)
            .WithAttributes(new Attributes(intelligence, 12, 15, 15, strength, stamina))
            .WithSkills(skills ?? new SkillLevels()));
}

public class PotionTests
{
    /// <summary>A tick of play on the base calendar's clock.</summary>
    private const uint Tick = 72;

    private static (CharacterParty Party, Character Member) Setup(params BasePotion[] carried)
    {
        // A skill that can't be learnt can't be raised, so these start at 0.
        var member = PotionData.Member("Alaron", skills: new SkillLevels(Loremaster: 0, Diplomat: 0, Stealth: 0));
        var party = TradeData.PartyOf(PotionData.Catalog(), null, member);
        foreach (var potion in carried)
            party.Inventory.Add(PotionId(potion));
        return (party, member);
    }

    private static Item Item(CharacterParty party, BasePotion potion) => party.Inventory.Catalog[PotionId(potion)];

    [Fact]
    public void APotionIsAFlaskWhenItsRecordSaysItsThrown()
    {
        var catalog = PotionData.Catalog();
        Assert.Equal(RecordId.Hex(RecordTypes.Item, 0x1004), PotionId(BasePotion.Healing));
        Assert.True(Potions.IsFlask(catalog[PotionId(BasePotion.AcidFlask)]));
        Assert.False(Potions.IsFlask(catalog[PotionId(BasePotion.Healing)]));
        Assert.Equal(PotionUse.None, Potions.Use(catalog[TradeData.Herb.Id]));
        Assert.False(Potions.IsFlask(catalog[TradeData.Herb.Id]));
    }

    /// <summary>Where a potion is drunk is its record's: one kept for battles isn't drunk in trek, and one with no use nowhere.</summary>
    [Fact]
    public void APotionIsDrunkOnlyWhereItsRecordSays()
    {
        var tonic = PotionData.Of(BasePotion.Healing) with { Id = RecordId.Parse("testmod:item/tonic"), Use = PotionUse.DrinkInBattle };
        var inert = PotionData.Of(BasePotion.Healing) with { Id = RecordId.Parse("testmod:item/inert"), Use = null };
        var member = PotionData.Member("Alaron");
        var party = TradeData.PartyOf(PotionData.Catalog(tonic, inert), null, member);
        party.Inventory.Add(tonic.Id);
        party.Inventory.Add(inert.Id);
        member.TakeDamage(5);
        var (t, i) = (party.Inventory.Catalog[tonic.Id], party.Inventory.Catalog[inert.Id]);

        Assert.Equal(DrinkResult.NotInTrek, Potions.Drink(party, member, t, new ScriptedRandom()));
        Assert.Equal(DrinkResult.Drunk, Potions.CanDrink(member, t, inBattle: true));
        Assert.Equal((DrinkResult.NotInTrek, DrinkResult.NotInTrek), (Potions.CanDrink(member, i), Potions.CanDrink(member, i, inBattle: true)));
        Assert.Equal((1, 1), (party.Inventory.Count(tonic.Id), party.Inventory.Count(inert.Id)));
    }

    /// <summary>A healing potion at full health would do nothing, so it isn't drunk.</summary>
    [Fact]
    public void AHealingPotionAtFullHealthIsNotDrunk()
    {
        var (party, member) = Setup(BasePotion.Healing);

        Assert.Equal(DrinkResult.NotNow, Potions.Drink(party, member, Item(party, BasePotion.Healing), new ScriptedRandom()));
        Assert.Equal(1, party.Inventory.Count(PotionId(BasePotion.Healing)));
    }

    /// <summary>Healing heals a share of the maximum from 15% to 25%, truncated, and Curing 40% to 60%.</summary>
    [Fact]
    public void HealingAndCuringHealAShareOfTheMaximumHitPoints()
    {
        var (party, member) = Setup(BasePotion.Healing, BasePotion.Curing);
        member.TakeDamage(1000);
        Assert.Equal(0, member.Hp);
        var max = member.MaxHp;

        Assert.Equal(DrinkResult.Drunk, Potions.Drink(party, member, Item(party, BasePotion.Healing), new ScriptedRandom(RandomFor.Range(15, 25, 20))));
        Assert.Equal((int)(0.2f * max), member.Hp);
        Assert.False(party.Inventory.Has(PotionId(BasePotion.Healing)));

        var before = member.Hp;
        Potions.Drink(party, member, Item(party, BasePotion.Curing), new ScriptedRandom(RandomFor.Range(40, 60, 40)));
        Assert.Equal(before + (int)(0.4f * max), member.Hp);
    }

    /// <summary>The Stamina potion works only below Stamina's base, the machine code's test, and restores it.</summary>
    [Fact]
    public void TheStaminaPotionWorksOnlyBelowStaminasBaseAndRestoresIt()
    {
        var (party, member) = Setup(BasePotion.Stamina);
        Assert.Equal(DrinkResult.NotNow, Potions.Drink(party, member, Item(party, BasePotion.Stamina), new ScriptedRandom()));

        member.DrainStamina(5);
        Assert.Equal(DrinkResult.Drunk, Potions.Drink(party, member, Item(party, BasePotion.Stamina), new ScriptedRandom()));
        Assert.Equal(member.Stats.Base(Stat.Stamina), member.Stats.Modified(Stat.Stamina));
    }

    /// <summary>Flasks and the left-out potions can't be drunk outside combat; the Antidote and Restore need effects combat brings.</summary>
    [Theory]
    [InlineData(BasePotion.FireFlask, DrinkResult.NotInTrek)]
    [InlineData(BasePotion.AcidFlask, DrinkResult.NotInTrek)]
    [InlineData(BasePotion.Jumping, DrinkResult.NotInTrek)]
    [InlineData(BasePotion.Aspect, DrinkResult.NotInTrek)]
    [InlineData(BasePotion.Antidote, DrinkResult.NotNow)]
    [InlineData(BasePotion.Restore, DrinkResult.NotNow)]
    public void SomePotionsCantBeDrunkInTrek(BasePotion potion, DrinkResult expected)
    {
        var (party, member) = Setup(potion);

        Assert.Equal(expected, Potions.Drink(party, member, Item(party, potion), new ScriptedRandom()));
        Assert.True(party.Inventory.Has(PotionId(potion)));
    }

    /// <summary>
    /// Strength adds 10 to the base for 3 hours of game time, which trek runs through in 9,000 ticks of play.
    /// One already working can't be drunk again. It ends on the tick after it runs down, taking the 10 off.
    /// </summary>
    [Fact]
    public void AStrengthPotionRaisesTheBaseForThreeHoursOfGameTime()
    {
        var (party, member) = Setup(BasePotion.Strength, BasePotion.Strength);
        var strength = member.Stats.Base(Stat.Strength);

        Assert.Equal(DrinkResult.Drunk, Potions.Drink(party, member, Item(party, BasePotion.Strength), new ScriptedRandom()));
        Assert.Equal(strength + 10, member.Stats.Base(Stat.Strength));
        Assert.Equal(strength + 10, member.Stats.Modified(Stat.Strength));
        Assert.Equal(DrinkResult.NotNow, Potions.Drink(party, member, Item(party, BasePotion.Strength), new ScriptedRandom()));

        member.AgeEffects(8999 * Tick);
        Assert.Equal(Tick, member.PotionEffects.Single().Timer);
        member.AgeEffects(Tick);
        Assert.Equal(0u, member.PotionEffects.Single().Timer);
        Assert.Equal(strength + 10, member.Stats.Base(Stat.Strength));
        member.AgeEffects(Tick);
        Assert.Empty(member.PotionEffects);
        Assert.Equal(strength, member.Stats.Base(Stat.Strength));
    }

    /// <summary>Clarity, Charisma and Stealth add 3 to Loremaster, Diplomat and Stealth while they work.</summary>
    [Fact]
    public void SkillPotionsAddThreeToTheirSkillWhileTheyWork()
    {
        var (party, member) = Setup(BasePotion.Clarity, BasePotion.Charisma, BasePotion.Stealth);
        var before = new[] { Skill.Loremaster, Skill.Diplomat, Skill.Stealth }.Select(s => member.Skills.RawModified(s)).ToArray();

        foreach (var potion in new[] { BasePotion.Clarity, BasePotion.Charisma, BasePotion.Stealth })
            Assert.Equal(DrinkResult.Drunk, Potions.Drink(party, member, Item(party, potion), new ScriptedRandom()));
        Assert.Equal(before.Select(b => b + 3), new[] { Skill.Loremaster, Skill.Diplomat, Skill.Stealth }.Select(s => member.Skills.RawModified(s)));

        member.AgeEffects(9000 * Tick);
        member.AgeEffects(Tick);
        Assert.Equal(before, new[] { Skill.Loremaster, Skill.Diplomat, Skill.Stealth }.Select(s => member.Skills.RawModified(s)));
    }

    /// <summary>A character holds seven potions' effects at most, and a dead one's don't run down.</summary>
    [Fact]
    public void ACharacterHoldsSevenEffectsAndADeadOnesDontRunDown()
    {
        var member = PotionData.Member("Alaron");
        foreach (var potion in Enumerable.Repeat(BasePotion.Defence, 9))
            member.ApplyPotionEffect(PotionId(potion), 0, 100);
        Assert.Equal(MagicData.Record.PotionEffects, member.PotionEffects.Count);

        member.TakeDamage(1000);
        member.AgeEffects(1000 * Tick);
        Assert.All(member.PotionEffects, p => Assert.Equal(100u, p.Timer));
    }
}

public class PartyMenuActionTests
{
    private static readonly ItemRecord Sword = ItemData.NewWeapon(1, WeaponClass.Sword);
    private static readonly ItemRecord Heavy = ItemData.NewWeapon(2, WeaponClass.Sword, strength: 40);
    private static readonly ItemRecord Staff = ItemData.NewWeapon(3, WeaponClass.Sword, isFixed: true);
    private static readonly SpellRecord Fireball = Characters.Fireball;
    private static readonly ItemRecord Scroll = ItemData.NewItem(10, ItemKind.Scroll, bonuses: ItemData.CastsSpell(Fireball.Id));
    private static readonly ItemRecord Rock = ItemData.NewItem(11);

    /// <summary>Line n of the common strings is "n" and its conversions, so a message shows which line it is and what filled it.</summary>
    private static readonly MenuText Text = new([.. Enumerable.Range(0, 600).Select(i => $"{i}|%s|%s|%d")]);

    private static PartyMenu Menu(CharacterParty party, params RecipeRecord[] recipes) =>
        new(party, Text, id => id == Fireball.Id ? Fireball : null, _ => null) { Recipes = recipes, Random = new ScriptedRandom() };

    private static (CharacterParty Party, Character Member) Setup(SkillLevels? skills = null, params Character[] others)
    {
        var member = PotionData.Member("Alaron", 0, skills);
        var party = TradeData.PartyOf(PotionData.Catalog(Sword, Heavy, Staff, Scroll, Rock), null, [member, .. others]);
        return (party, member);
    }

    private static void PointAt(PartyMenu menu, Func<InventoryRow, bool> row) =>
        menu.Point(menu.Inventory.Rows.Select((r, i) => (r, i)).First(e => row(e.r)).i);

    private static int Line(PartyMenu menu) => int.Parse(menu.Message!.Text.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void ACarriedWeaponIsEquippedAndAWornOneTakenOff()
    {
        var (party, member) = Setup();
        party.Inventory.Add(Sword.Id);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();
        Assert.Equal(Sword.Id, member.Equipment.Weapon?.Id);
        Assert.Null(menu.Message);
        Assert.Contains(menu.Inventory.Rows, r => r.Item.Id == Sword.Id && r.Wearer == 0);

        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();
        Assert.Null(member.Equipment.Weapon);
        Assert.Contains(menu.Inventory.Rows, r => r.Item.Id == Sword.Id && r.Wearer is null);
    }

    /// <summary>In a battle's pause the skills' popups don't open, as the user saw 1.0's Healer popup stay shut: Restore is trek's alone.</summary>
    [Fact]
    public void TheHealerPopupDoesNotOpenInABattle()
    {
        var (party, member) = Setup(new SkillLevels(Healer: 2));
        var menu = Menu(party);
        InBattle(party, member);

        OpenSkill(menu, Skill.Healer);
        Assert.Null(menu.Crafting);
    }

    /// <summary>A battle with the member in it, as the party's from the battle's start till it's left.</summary>
    private static Core.Combat.Combatant InBattle(CharacterParty party, Character member)
    {
        var fighter = new Core.Combat.Combatant(0, member, new EntityBody(RecordId.Hex(RecordTypes.Actor, 0x2D4A), 0.7f, 1, 1),
            new Core.Movement.Body(System.Numerics.Vector3.Zero, 0.7f), Core.Combat.CombatantFlags.Active);
        party.Battle = BattleFixtures.Create(1, 0, fighter);
        return fighter;
    }

    /// <summary>
    /// What a battle keeps from the Party tab it keeps from anyone who asks, not only from a menu that lists it: crafting, the Healer's
    /// actions, a potion drunk, a scroll read, and anything put on or taken off outside the turn's pause.
    /// </summary>
    [Fact]
    public void ABattleRefusesThePartyTabsActionsToWhoeverAsks()
    {
        var (party, member) = Setup(new SkillLevels(Healer: 2, Alchemist: 5));
        var healing = party.Inventory.Catalog[PotionId(BasePotion.Healing)];
        foreach (var item in new[] { Sword.Id, Scroll.Id, healing.Id })
            party.Inventory.Add(item);
        Assert.Equal(EquipRefusal.None, party.Equip(member, Sword.Id));
        member.TakeDamage(5);
        var hp = member.Hp;
        InBattle(party, member);

        Assert.Equal(EquipRefusal.NotTheirTurn, party.Equip(member, Scroll.Id));
        Assert.Equal(EquipRefusal.NotTheirTurn, party.TakeOff(member, member.Equipment.Weapon!));
        Assert.Equal(EquipRefusal.NotTheirTurn, party.Battle!.HoldFlask(member, healing));
        Assert.Equal(DrinkResult.NotInTrek, Potions.Drink(party, member, healing, new ScriptedRandom()));
        Assert.Equal(ScrollResult.InBattle, party.ReadScroll(member, Scroll.Id, _ => Fireball));
        Assert.Empty(SkillActions.InMenu(party, member, Skill.Healer));
        var restore = new SkillActionChoice(Skill.Healer, SkillActions.InMenu(member.Rules, Skill.Healer)[^1]);
        Assert.Equal(HealOutcome.NotAllowed, SkillActions.Use(party, member, restore, member, new ScriptedRandom()).Outcome);
        var recipe = TradeData.Recipe(1, Ids.AlchemistSkill, healing.Id, 1, 0);
        Assert.Equal(CraftResult.InBattle, Crafting.Make(party, member, recipe, new ScriptedRandom()));

        Assert.Equal((hp, Sword.Id), (member.Hp, member.Equipment.Weapon!.Id));
        Assert.True(party.Inventory.Has(healing.Id) && party.Inventory.Has(Scroll.Id));
        party.Battle = null;
        Assert.Equal(DrinkResult.Drunk, Potions.CanDrink(member, healing));
        Assert.NotEmpty(SkillActions.InMenu(party, member, Skill.Healer));
    }

    /// <summary>Whom the Healer's list leaves out, the action itself refuses: the dead, and the user for Lay On Hands.</summary>
    [Fact]
    public void AHealersActionRefusesWhomItsListLeavesOut()
    {
        var dead = PotionData.Member("Brenna", 1);
        var (party, member) = Setup(new SkillLevels(Healer: 2), dead);
        member.TakeDamage(5);
        dead.TakeDamage(1000);
        Assert.True(dead.IsDead);
        var lay = new SkillActionChoice(Skill.Healer, SkillActions.InMenu(member.Rules, Skill.Healer)[0]);
        Assert.Equal(ActionTarget.OtherAlly, lay.Action.Target);
        var stamina = member.Stats.Modified(Stat.Stamina);

        Assert.Equal(HealOutcome.NotAllowed, SkillActions.Use(party, member, lay, member, new ScriptedRandom()).Outcome);
        Assert.Equal(HealOutcome.NotAllowed, SkillActions.Use(party, member, lay, dead, new ScriptedRandom()).Outcome);
        Assert.Equal(stamina, member.Stats.Modified(Stat.Stamina));
        Assert.True(dead.IsDead);
    }

    /// <summary>Armor past the member's level is refused with nothing used, as the Mechanic's list leaves it out.</summary>
    [Fact]
    public void ArmorPastTheMembersLevelIsRefused()
    {
        var (party, member) = Setup(new SkillLevels(Mechanic: 1));
        var stamina = member.Stats.Modified(Stat.Stamina);
        var recipe = TradeData.Recipe(1, Ids.MechanicSkill, Rock.Id, 2, 0);
        Assert.Empty(Crafting.Offered(party, member, [recipe]));
        Assert.Equal(CraftResult.TooLow, Crafting.Make(party, member, recipe, new ScriptedRandom()));
        Assert.Equal(stamina, member.Stats.Modified(Stat.Stamina));
        Assert.False(party.Inventory.Has(Rock.Id));
    }

    /// <summary>In a battle, the silhouette's weapon slot shows the flask a member holds in hand, as 1.0's does, while the weapon is still worn.</summary>
    [Fact]
    public void AFlaskHeldInABattleShowsInTheWeaponSlot()
    {
        var (party, member) = Setup();
        party.Inventory.Add(Sword.Id);
        var menu = Menu(party);
        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();
        var flask = party.Inventory.Catalog[PotionId(BasePotion.FireFlask)];
        var fighter = InBattle(party, member);
        var sword = party.Inventory.Catalog[Sword.Id].Icon;
        Assert.Equal(sword, menu.SlotImage(EquipmentSlot.Weapon));

        (fighter.Action, fighter.Potion) = (Core.Combat.CombatAction.Flask, flask);
        Assert.Equal(flask.Icon, menu.SlotImage(EquipmentSlot.Weapon));
        Assert.Equal(flask.Icon, menu.WornIcons[(int)EquipmentSlot.Weapon]);
        Assert.Equal(Sword.Id, member.Equipment.Weapon?.Id);
    }

    /// <summary>Equipping from a stack leaves the cursor on what's left of it.</summary>
    [Fact]
    public void EquippingFromAStackLeavesTheCursorOnTheStack()
    {
        var (party, _) = Setup();
        party.Inventory.Add(Sword.Id, 2);
        party.Inventory.Add(Rock.Id);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();

        Assert.Equal((Sword.Id, (int?)null, 1), (menu.Inventory.Current!.Item.Id, menu.Inventory.Current.Wearer, menu.Inventory.Current.Quantity));
    }

    [Fact]
    public void AnItemTheMemberCantEquipSaysWhyAndStaysCarried()
    {
        var (party, member) = Setup();
        party.Inventory.Add(Heavy.Id);
        party.Inventory.Add(Rock.Id);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Heavy.Id);
        menu.Accept();
        Assert.Equal(MenuText.NeedsStrength, Line(menu));
        Assert.Null(member.Equipment.Weapon);

        MenuFades.Settle(menu.Overlay, menu.Step);
        menu.Accept();
        MenuFades.Settle(menu.Overlay, menu.Step);
        PointAt(menu, r => r.Item.Id == Rock.Id);
        menu.Accept();
        Assert.Equal(MenuText.CantEquip, Line(menu));
    }

    /// <summary>The Archmage Staff can't be taken off: its message names it and its wielder.</summary>
    [Fact]
    public void TheStaffCantBeTakenOffAndSaysWhoCanControlIt()
    {
        var (party, member) = Setup();
        party.Inventory.Add(Staff.Id);
        Assert.Equal(EquipRefusal.None, party.Equip(member, Staff.Id));
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Staff.Id);
        menu.Accept();

        Assert.Equal($"{MenuText.PowerfulMagic}|{Staff.Name}|Alaron|", menu.Message!.Text);
        Assert.Equal(Staff.Id, member.Equipment.Weapon?.Id);
    }

    /// <summary>
    /// A potion that would do nothing says so with the inventory record's message. While it shows, the
    /// cursor, the member and the list don't move, and B closes it rather than the menu.
    /// </summary>
    [Fact]
    public void AMessageTakesThePressesUntilItsClosed()
    {
        var other = PotionData.Member("Brenna", 1);
        var (party, _) = Setup(null, other);
        party.Inventory.Add(PotionId(BasePotion.Healing));
        party.Inventory.Add(Rock.Id);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == PotionId(BasePotion.Healing));
        menu.Accept();
        Assert.Equal(PotionData.Messages.PotionNotNow, menu.Message!.Text);

        var cursor = menu.Inventory.Cursor;
        menu.MoveCursor(1);
        menu.ChangeMember(1);
        menu.ChangeList(1);
        Assert.Equal((cursor, 0, PartyList.Inventory), (menu.Inventory.Cursor, menu.Member, menu.List));

        MenuFades.Settle(menu.Overlay, menu.Step);
        Assert.True(menu.Back());
        MenuFades.Settle(menu.Overlay, menu.Step);
        Assert.Null(menu.Message);
        Assert.False(menu.Back());
    }

    [Fact]
    public void ADrunkPotionIsUsedUpAndAFlaskSaysItsForCombat()
    {
        var (party, member) = Setup();
        party.Inventory.Add(PotionId(BasePotion.Strength));
        party.Inventory.Add(PotionId(BasePotion.FireFlask));
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == PotionId(BasePotion.Strength));
        menu.Accept();
        Assert.Null(menu.Message);
        Assert.True(member.HasEffect(PotionId(BasePotion.Strength)));
        Assert.DoesNotContain(menu.Inventory.Rows, r => r.Item.Id == PotionId(BasePotion.Strength));

        PointAt(menu, r => r.Item.Id == PotionId(BasePotion.FireFlask));
        menu.Accept();
        Assert.Equal(PotionData.Messages.PotionNotInTrek, menu.Message!.Text);
    }

    /// <summary>
    /// A healing potion drunk from the Party tab changes the header as a member change does (PartyMenu.InventoryA ends with
    /// PartyMenu.HealthGoldChange): the hit points, their maximum and the level crossfade from what they were, and the bar
    /// tweens to the new share, over 15 frames on the menu's curve, finishing a frame later. The portraits stay, and no
    /// member change starts until it has finished.
    /// </summary>
    [Fact]
    public void ADrunkHealingPotionCrossfadesTheHitPointsAndTweensTheBar()
    {
        var (party, member) = Setup(null, PotionData.Member("Brenna", 1));
        party.Inventory.Add(PotionId(BasePotion.Healing));
        member.TakeDamage(1000);
        var menu = Menu(party);
        menu.Random = new ScriptedRandom(RandomFor.Range(15, 25, 20));
        var before = new HeaderNumbers(0, member.MaxHp, member.Level);
        Assert.Equal(before, menu.Numbers);

        PointAt(menu, r => r.Item.Id == PotionId(BasePotion.Healing));
        menu.Accept();
        Assert.Equal((int)(0.2f * member.MaxHp), member.Hp);
        Assert.Equal(before, Assert.Single(menu.NumbersChange.Past).From);
        Assert.False(menu.MemberChange.Moving);
        Assert.True(menu.Changing);

        const int width = 80;
        var to = menu.HealthBar(width);
        Assert.True(to > 0);
        for (var frame = 0; frame <= PartyMenu.MemberFrames; frame++)
        {
            var change = MenuTween.Ease(frame, PartyMenu.MemberFrames);
            Assert.Equal(change, menu.NumbersChange.Now);
            Assert.Equal(MenuTween.Value(0, to, change), (int)menu.NumbersChange.Blend(to, was => was.Bar(width)));
            Frames(menu, 1);
        }
        Assert.False(menu.NumbersChange.Moving);
        Assert.Equal(1, menu.NumbersChange.Now);
        Assert.False(menu.Changing);
        menu.ChangeMember(1);
        Assert.Equal(1, menu.Member);
    }

    /// <summary>A potion refused with a message leaves the header as it is.</summary>
    [Fact]
    public void ARefusedPotionLeavesTheHeaderStill()
    {
        var (party, _) = Setup();
        party.Inventory.Add(PotionId(BasePotion.Healing));
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == PotionId(BasePotion.Healing));
        menu.Accept();

        Assert.Equal(PotionData.Messages.PotionNotNow, menu.Message!.Text);
        Assert.False(menu.NumbersChange.Moving);
        Assert.False(menu.SlotsChange.Moving);
        Assert.False(menu.Changing);
    }

    /// <summary>
    /// Putting an item on or taking it off crossfades the silhouette from what it wore, and the header's numbers with it
    /// (PartyMenu.EquipmentChange and HealthGoldChange); the staff that stays changes nothing.
    /// </summary>
    [Fact]
    public void EquippingCrossfadesTheSilhouetteAndTheNumbers()
    {
        var (party, member) = Setup();
        party.Inventory.Add(Sword.Id);
        party.Inventory.Add(Staff.Id);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();
        Assert.Equal([(null, 1f), (Sword.Icon, 0f)], menu.SlotShares(EquipmentSlot.Weapon));
        Assert.Equal(Sword.Icon, menu.Worn(EquipmentSlot.Weapon)!.Item.Icon);
        Assert.Equal([(null, 1f)], menu.SlotShares(EquipmentSlot.Helmet));
        Assert.Equal(menu.Numbers, Assert.Single(menu.NumbersChange.Past).From);
        Assert.Equal(0, menu.SlotsChange.Now);

        Frames(menu, PartyMenu.MemberFrames + 1);
        Assert.False(menu.SlotsChange.Moving);
        PointAt(menu, r => r.Item.Id == Sword.Id);
        menu.Accept();
        Assert.Equal([(Sword.Icon, 1f), (null, 0f)], menu.SlotShares(EquipmentSlot.Weapon));
        Assert.Null(menu.Worn(EquipmentSlot.Weapon));

        Frames(menu, PartyMenu.MemberFrames + 1);
        Assert.Equal(EquipRefusal.None, party.Equip(member, Staff.Id));
        menu.Refresh();
        PointAt(menu, r => r.Item.Id == Staff.Id);
        menu.Accept();
        Assert.NotNull(menu.Message);
        Assert.False(menu.SlotsChange.Moving);
        Assert.False(menu.NumbersChange.Moving);
    }

    /// <summary>Reading a scroll teaches its spell and says so, naming the reader and the spell; reading it again says they know it.</summary>
    [Fact]
    public void ReadingAScrollTeachesItsSpellAndSaysSo()
    {
        var (party, member) = Setup(new SkillLevels(Wizard: 3));
        party.Inventory.Add(Scroll.Id, 2);
        var menu = Menu(party);

        PointAt(menu, r => r.Item.Id == Scroll.Id);
        menu.Accept();
        Assert.Equal($"{MenuText.Learned}|Alaron|{Fireball.Name}|", menu.Message!.Text);
        Assert.NotNull(member.FindSpell(Fireball.Id));

        MenuFades.Settle(menu.Overlay, menu.Step);
        menu.Accept();
        MenuFades.Settle(menu.Overlay, menu.Step);
        PointAt(menu, r => r.Item.Id == Scroll.Id);
        menu.Accept();
        Assert.Equal(MenuText.AlreadyKnows, Line(menu));
    }

    private static readonly RecipeRecord Strength = TradeData.Recipe(0, Ids.AlchemistSkill, PotionId(BasePotion.Strength), 1, 0,
        new Ingredient(TradeData.Herb.Id, 1));

    private static readonly RecipeRecord Fire = TradeData.Recipe(1, Ids.AlchemistSkill, PotionId(BasePotion.FireFlask), 3, 0,
        new Ingredient(TradeData.Spice.Id, 1));

    private static readonly RecipeRecord Armor = TradeData.Recipe(2, Ids.MechanicSkill, TradeData.Leather.Id, 1, 0,
        new Ingredient(TradeData.Hide.Id, 1));

    private static void OpenSkill(PartyMenu menu, Skill skill)
    {
        menu.ShowList(PartyList.Skills);
        menu.Point(menu.Skills.Rows.Select((r, i) => (r, i)).First(e => e.r.Skill == skill).i);
        menu.Accept();
        Fade(menu);
    }

    /// <summary>Steps the menu the five ticks a popup takes to fade fully in, or out from open (<see cref="PopupFade"/>).</summary>
    private static void Fade(PartyMenu menu)
    {
        for (var i = 0; i < 5; i++)
            menu.Step();
    }

    /// <summary>
    /// A on the Alchemist lists the recipes their level reaches by their potion's name; C-down shows the potion.
    /// Brewing says how it went, and closing that closes the popup too.
    /// </summary>
    [Fact]
    public void TheAlchemistBrewsFromAPopupOfRecipes()
    {
        var (party, member) = Setup(new SkillLevels(Alchemist: 2));
        party.Inventory.Add(TradeData.Herb.Id);
        var menu = Menu(party, Strength, Fire);
        menu.Random = new ScriptedRandom(RandomFor.D(100, 1));

        OpenSkill(menu, Skill.Alchemist);
        var crafting = Assert.IsType<CraftingMenu>(menu.Crafting);
        Assert.Equal((CraftingTask.Potions, $"{MenuText.Alchemy}|%s|%s|%d"), (crafting.Task, crafting.Title));
        Assert.Equal(["Strength"], crafting.Rows.Rows.Select(r => r.Text));
        Assert.Equal("Strength", menu.Details()!.Title);

        menu.Accept();
        Assert.Equal(456, Line(menu));
        Assert.Equal(1, party.Inventory.Count(PotionId(BasePotion.Strength)));
        Assert.Contains(menu.Inventory.Rows, r => r.Item.Id == PotionId(BasePotion.Strength));

        MenuFades.Settle(menu.Overlay, menu.Step);
        menu.Accept();
        Assert.True(menu.HasPopup);
        Fade(menu);
        Assert.False(menu.HasPopup);
    }

    /// <summary>A flask's recipe uses the flask lines: here, that the party lacks its reagents.</summary>
    [Fact]
    public void AFlasksRecipeSaysFlask()
    {
        var (party, _) = Setup(new SkillLevels(Alchemist: 3));
        var menu = Menu(party, Fire);

        OpenSkill(menu, Skill.Alchemist);
        menu.Accept();

        Assert.Equal(460, Line(menu));
    }

    /// <summary>Without a hide for any recipe the Mechanic's level reaches, A says so and opens nothing.</summary>
    [Fact]
    public void TheMechanicWithoutAHideSaysSo()
    {
        var (party, _) = Setup(new SkillLevels(Mechanic: 2));
        var menu = Menu(party, Armor);

        OpenSkill(menu, Skill.Mechanic);

        Assert.Equal(461, Line(menu));
        Assert.Null(menu.Crafting);
        MenuFades.Settle(menu.Overlay, menu.Step);
        menu.Accept();
        MenuFades.Settle(menu.Overlay, menu.Step);
        Assert.False(menu.HasPopup);
    }

    [Fact]
    public void TheMechanicMakesArmorFromAHide()
    {
        var (party, _) = Setup(new SkillLevels(Mechanic: 2));
        party.Inventory.Add(TradeData.Hide.Id);
        var menu = Menu(party, Armor);
        menu.Random = new ScriptedRandom(RandomFor.D(100, 1));

        OpenSkill(menu, Skill.Mechanic);
        Assert.Equal([TradeData.Leather.Name], menu.Crafting!.Rows.Rows.Select(r => r.Text));
        menu.Accept();

        Assert.Equal(464, Line(menu));
        Assert.True(party.Inventory.Has(TradeData.Leather.Id));
    }

    /// <summary>
    /// The Healer's popup offers three tasks. Laying on hands lists the living members but the Healer, with
    /// their health, and says how much it healed.
    /// </summary>
    [Fact]
    public void TheHealerLaysHandsOnAnotherLivingMember()
    {
        var brenna = PotionData.Member("Brenna", 1);
        var dead = TradeData.Dead(PotionData.Member("Rheda", 2));
        var (party, healer) = Setup(new SkillLevels(Healer: 2), brenna, dead);
        brenna.TakeDamage(10);
        var menu = Menu(party);

        OpenSkill(menu, Skill.Healer);
        Assert.Equal([MenuText.LayOnHands, MenuText.HealWithHerbs, MenuText.Restore],
            menu.Crafting!.Rows.Rows.Select(r => int.Parse(r.Text.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture)));

        menu.Accept();
        Fade(menu);
        var targets = menu.Crafting!;
        Assert.Equal(CraftingTask.Members, targets.Task);
        Assert.Equal(["Brenna"], targets.Rows.Rows.Select(r => r.Text));
        Assert.Equal($"{MenuText.Health}|{brenna.Hp}|{brenna.MaxHp}|", targets.Rows.Rows[0].Health);

        var hp = brenna.Hp;
        var header = menu.Numbers;
        menu.Accept();
        Assert.Equal($"440|Alaron|Brenna|{brenna.Hp - hp}", menu.Message!.Text);
        // The result crossfades the header, the Healer's, from before the Stamina it cost (MenuPopup.ShowResult).
        Assert.Equal(header, Assert.Single(menu.NumbersChange.Past).From);
        Assert.NotEqual(header, menu.Numbers);
        Assert.Equal(hp + 2 * 2 + 5, brenna.Hp);
        Assert.Equal(healer.Stats.Base(Stat.Stamina) - 3, healer.Stats.Modified(Stat.Stamina));

        MenuFades.Settle(menu.Overlay, menu.Step);
        menu.Accept();
        Fade(menu);
        Assert.False(menu.HasPopup);
    }

    /// <summary>
    /// Restoring lists the six attributes for the member chosen; one that isn't hurt is at its maximum. Each list is
    /// built in the same popup, which stays open and whole, so the next takes presses at once (<c>Healer.ClearList</c>).
    /// </summary>
    [Fact]
    public void RestoringAnAttributeThatIsntHurtSaysItsAtMax()
    {
        var (party, _) = Setup(new SkillLevels(Healer: 2));
        party.Inventory.Add(TradeData.Herb.Id);
        var menu = Menu(party);

        OpenSkill(menu, Skill.Healer);
        var fade = menu.Crafting!.Fade;
        menu.Point(2);
        menu.Accept();
        Assert.Equal(CraftingTask.Members, menu.Crafting!.Task);
        Assert.Equal(["Alaron"], menu.Crafting.Rows.Rows.Select(r => r.Text));
        Assert.Same(fade, menu.Crafting.Fade);
        Assert.Equal((PopupFadeState.Open, 255), (fade.State, fade.Alpha));

        menu.Accept();
        Assert.Equal(CraftingTask.Stats, menu.Crafting!.Task);
        Assert.Same(fade, menu.Crafting.Fade);
        Assert.Equal(new[] { Stat.Intelligence, Stat.Willpower, Stat.Dexterity, Stat.Endurance, Stat.Strength, Stat.Stamina }.Select(s => s.ToString()),
            menu.Crafting.Rows.Rows.Select(r => r.Text));

        menu.Accept();
        Assert.Equal($"470|Alaron|Intelligence|", menu.Message!.Text);
        Assert.True(party.Inventory.Has(TradeData.Herb.Id));
    }

    /// <summary>B fades a popup out at any depth, and the stick moves its cursor rather than the list's.</summary>
    [Fact]
    public void BClosesAPopupAndTheStickMovesItsCursor()
    {
        var (party, _) = Setup(new SkillLevels(Healer: 2));
        var menu = Menu(party);
        OpenSkill(menu, Skill.Healer);
        var listCursor = menu.Skills.Cursor;

        menu.MoveCursor(1);
        Assert.Equal((1, listCursor), (menu.Crafting!.Rows.Cursor, menu.Skills.Cursor));
        menu.ChangeList(1);
        Assert.Equal(PartyList.Skills, menu.List);

        Assert.True(menu.Back());
        Assert.NotNull(menu.Crafting);
        Fade(menu);
        Assert.Null(menu.Crafting);
    }

    /// <summary>A on a spell or a stat does nothing.</summary>
    [Fact]
    public void AOnAStatDoesNothing()
    {
        var (party, member) = Setup();
        var menu = Menu(party);
        menu.ShowList(PartyList.Stats);
        var hp = member.Hp;

        menu.Accept();

        Assert.False(menu.HasPopup);
        Assert.Equal(hp, member.Hp);
    }

    /// <summary>
    /// While a popup fades in, no press reaches it or the tab: the stick, A and B do nothing, and B doesn't close the
    /// menu. Once it's open it takes them; B fades it out, and while it does, nothing reaches it or the tab either.
    /// </summary>
    [Fact]
    public void APopupTakesNoPressesWhileItFades()
    {
        var (party, _) = Setup(new SkillLevels(Healer: 2));
        var menu = Menu(party);
        menu.ShowList(PartyList.Skills);
        menu.Point(menu.Skills.Rows.Select((r, i) => (r, i)).First(e => e.r.Skill == Skill.Healer).i);
        menu.Accept();
        var popup = menu.Crafting!;
        var listCursor = menu.Skills.Cursor;

        for (var i = 0; i < 4; i++)
        {
            menu.Step();
            menu.MoveCursor(1);
            menu.Accept();
            Assert.True(menu.Back());
            menu.ChangeList(1);
            Assert.Equal((0, listCursor, PartyList.Skills, PopupFadeState.Opening), (popup.Rows.Cursor, menu.Skills.Cursor, menu.List, popup.Fade.State));
            Assert.Same(popup, menu.Crafting);
        }
        menu.Step();
        Assert.True(popup.Fade.IsOpen);
        menu.MoveCursor(1);
        Assert.Equal(1, popup.Rows.Cursor);

        Assert.True(menu.Back());
        menu.Step();
        menu.MoveCursor(1);
        menu.Accept();
        Assert.True(menu.Back());
        Assert.Equal((1, PopupFadeState.Closing, 195), (popup.Rows.Cursor, popup.Fade.State, popup.Fade.Alpha));
        for (var i = 0; i < 4; i++)
            menu.Step();
        Assert.Null(menu.Crafting);
        Assert.False(menu.HasPopup);
    }

    /// <summary>
    /// C-down tapped and let go at once still fades the details fully in, and then straight out; while they show, the
    /// tab takes no presses, and B doesn't close the menu.
    /// </summary>
    [Fact]
    public void AQuickTapOfCDownFadesTheDetailsInThenOut()
    {
        var (party, _) = Setup();
        var menu = Menu(party);
        menu.ShowList(PartyList.Stats);
        var cursor = menu.Stats.Cursor;

        menu.PressDetails();
        menu.ReleaseDetails();
        var alphas = new List<int>();
        while (menu.DetailsPane.Showing)
        {
            menu.Step();
            alphas.Add(menu.DetailsPane.Alpha);
            if (!menu.DetailsPane.Showing)
                break;
            menu.MoveCursor(1);
            Assert.True(menu.Back());
        }

        Assert.Equal([60, 120, 180, 240, 255, 195, 135, 75, 15, 0], alphas);
        Assert.Equal(cursor, menu.Stats.Cursor);
        Assert.False(menu.Back());
    }

    /// <summary>Held, the details stay open; let go, they fade out. Pressing again while they fade doesn't reopen them.</summary>
    [Fact]
    public void TheDetailsStayWhileCDownIsHeld()
    {
        var (party, _) = Setup();
        var menu = Menu(party);
        menu.ShowList(PartyList.Stats);

        menu.PressDetails();
        for (var i = 0; i < 20; i++)
            menu.Step();
        Assert.Equal((PopupFadeState.Open, 255), (menu.DetailsPane.Fade!.State, menu.DetailsPane.Alpha));

        // Let go, they start out on the next update, and fade from the one after.
        menu.ReleaseDetails();
        menu.Step();
        Assert.Equal((PopupFadeState.Closing, 255), (menu.DetailsPane.Fade!.State, menu.DetailsPane.Alpha));
        menu.Step();
        Assert.Equal(195, menu.DetailsPane.Alpha);
        menu.PressDetails();
        for (var i = 0; i < 4; i++)
            menu.Step();
        Assert.False(menu.DetailsPane.Showing);
    }

    /// <summary>C-down shows nothing over a popup that's still fading in.</summary>
    [Fact]
    public void TheDetailsWaitForThePopupToOpen()
    {
        var (party, _) = Setup(new SkillLevels(Alchemist: 2));
        party.Inventory.Add(TradeData.Herb.Id);
        var menu = Menu(party, Strength);
        menu.ShowList(PartyList.Skills);
        menu.Point(menu.Skills.Rows.Select((r, i) => (r, i)).First(e => e.r.Skill == Skill.Alchemist).i);
        menu.Accept();

        menu.PressDetails();
        Assert.False(menu.DetailsPane.Showing);
        menu.ReleaseDetails();
        Fade(menu);
        menu.PressDetails();
        Assert.True(menu.DetailsPane.Showing);
    }
}
