using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>Part of a line of details: text in a colour, or an image.</summary>
public abstract record DetailPiece;

public sealed record DetailText(string Text, Rgba Color) : DetailPiece;

/// <summary>An image, at its own size or squared to <paramref name="Size"/>.</summary>
public sealed record DetailImage(RecordId Image, int? Size = null) : DetailPiece;

/// <summary>
/// A line of C-down's details: pieces from the left, indented or not, and pieces against the right
/// edge. <paramref name="Wrap"/> text wraps at the details' width.
/// </summary>
public sealed record DetailLine(IReadOnlyList<DetailPiece> Left, IReadOnlyList<DetailPiece> Right, bool Indent = false, bool Wrap = false);

/// <summary>
/// What C-down's details show (<c>WidgetItemDetail</c>): a heading with an icon, lines, and lines the
/// original pins near the bottom of its parchment, which <see cref="FooterTop"/> or
/// <see cref="FooterBottom"/> place in its 320 × 240 frame.
/// </summary>
/// <param name="Icon">The heading's icon, beside <paramref name="Title"/>, both absent for a stat or skill.</param>
public sealed record MenuDetails(
    RecordId? Icon,
    string? Title,
    IReadOnlyList<DetailLine> Lines,
    IReadOnlyList<DetailLine> Footer,
    int? FooterTop = null,
    int? FooterBottom = null);

/// <summary>Builds C-down's details for the Party tab's rows, as <c>WidgetItemDetail</c>'s constructors do.</summary>
public static class MenuDetailsBuilder
{
    /// <summary>The colour of every line, as the lists' rows are (<c>COLOR_RED1</c>).</summary>
    public static readonly Rgba TextColor = new(130, 80, 80, 255);

    /// <summary>A gain and a loss (<c>(+n)</c> and <c>(n)</c>) in the stats and skills lists and the armor's totals.</summary>
    public static readonly Rgba Gain = new(0, 128, 0, 255), Loss = new(128, 0, 0, 255);

    /// <summary>
    /// Where the original pins a spell's or scroll's Wizard rank and reagent, and where armor's totals
    /// end, in its 320 × 240 frame.
    /// </summary>
    public const int WizardTop = 187, TotalsBottom = 213;

    /// <summary>
    /// An item's details, or null for one the original shows none for: key items, and other items
    /// without a description, among them the maps (<c>WidgetInvShop::CDownFunc</c>).
    /// </summary>
    /// <param name="wearer">The member shown, whose totals armor's details compare with.</param>
    public static MenuDetails? Item(ItemInstance instance, Character? wearer, MenuText text, Func<RecordId, SpellRecord?> spells, ItemCatalog? items)
    {
        var item = instance.Item;
        if (item.Weapon is { } weapon)
            return Weapon(instance, weapon, text, spells, wearer);
        if (item.IsArmor)
            return Armor(instance, item.Record, text, spells, wearer);
        if (item.Kind is ItemKind.Key)
            return null;
        if (item.Kind is ItemKind.Potion or ItemKind.Scroll or ItemKind.Misc)
        {
            if (item.Record.Description is not { } description)
                return null;
            var footer = new List<DetailLine>();
            if (item.Kind == ItemKind.Scroll && item.Bonuses.Spell is { } scroll && spells(scroll.Spell) is { } spell)
                footer.Add(Line(Format(text[MenuText.MinWizard], spell.Wizard)));
            return new MenuDetails(item.Icon, item.Name, [Wrapped(description)], footer, FooterTop: footer.Count > 0 ? WizardTop : null);
        }
        return Gear(instance, text, spells, wearer);
    }

    /// <summary>A stat's description (<c>WidgetItemDetail(u16)</c>).</summary>
    public static MenuDetails Stat(StatRecord stat) => new(null, null, [Wrapped(stat.Description ?? "")], []);

    /// <summary>A skill's, weapon skill's or the shield's description.</summary>
    public static MenuDetails Skill(SkillRecord skill) => new(null, null, [Wrapped(skill.Description ?? "")], []);

    /// <summary>
    /// A spell's details: its symbol and name, what it does, and pinned below, the Wizard rank it needs
    /// and the reagent it uses (<c>WidgetItemDetail(SpellInstance*)</c>).
    /// </summary>
    public static MenuDetails Spell(SpellRecord spell, MenuText text, ItemCatalog? items)
    {
        var footer = new List<DetailLine>();
        if (spell.Wizard != 0)
            footer.Add(Line(Format(text[MenuText.MinWizard], spell.Wizard)));
        if (Reagent(spell.Reagent, items) is { } reagent)
        {
            footer.Add(new DetailLine([new DetailText(text[MenuText.Requires], TextColor), new DetailImage(reagent.Icon, Size: ReagentIcon),
                new DetailText(reagent.Name, TextColor)], []));
        }
        return new MenuDetails(spell.Icon, spell.Name, spell.Description is { } d ? [Wrapped(d)] : [], footer,
            FooterTop: footer.Count > 0 ? WizardTop : null);
    }

    /// <summary>The reagent's icon is squared to a line's height less 2.</summary>
    public const int ReagentIcon = 9;

    private static MenuDetails Weapon(ItemInstance instance, WeaponStats weapon, MenuText text, Func<RecordId, SpellRecord?> spells,
        Character? wearer)
    {
        var lines = new List<DetailLine> { Pair(text[MenuText.Skill], SkillName(wearer, weapon.WeaponSkill)) };
        AspectLine(lines, instance.Item.Bonuses.Aspect, text, wearer);
        if (instance.Item.RequiredStrength != 0)
            lines.Add(Pair(text[MenuText.MinStrength], Num(instance.Item.RequiredStrength)));
        if (instance.Item.RequiredIntelligence != 0)
            lines.Add(Pair(text[MenuText.MinIntelligence], Num(instance.Item.RequiredIntelligence)));
        OtherRequirements(lines, instance.Item, text, wearer);
        lines.Add(Pair(text[MenuText.BaseHit], Num(weapon.Hit)));
        lines.Add(Pair(text[MenuText.Damage], Num(weapon.Damage)));
        Bonuses(lines, instance, text, spells, wearer);
        return new MenuDetails(instance.Item.Icon, instance.Item.Name, lines, []);
    }

    private static MenuDetails Armor(ItemInstance instance, ItemRecord armor, MenuText text, Func<RecordId, SpellRecord?> spells,
        Character? wearer)
    {
        var lines = new List<DetailLine>();
        var bonuses = instance.Item.Bonuses;
        AspectLine(lines, bonuses.Aspect, text, wearer);
        lines.Add(Pair(text[MenuText.Protection], Num(armor.Protection)));
        if (armor.Kind == ItemKind.Shield)
            lines.Add(Pair(text[MenuText.Defense], Num(armor.Defense)));
        // Armor's Dexterity and Stealth have lines of their own, as the original's fields did.
        lines.Add(Pair(text[MenuText.Dexterity], Plus(bonuses.Stat(DexterityStat))));
        // The decomp labels Stealth with the armor's name.
        lines.Add(Pair(text[MenuText.Stealth], Plus(bonuses.Skills?.GetValueOrDefault(StealthSkill) ?? 0)));
        Bonuses(lines, instance, text, spells, wearer, shown: [DexterityStat, StealthSkill]);

        var footer = new List<DetailLine>();
        if (wearer is not null)
        {
            var equipment = wearer.Equipment;
            var protection = equipment.ArmorProtection;
            var withIt = protection;
            if (armor.Kind == ItemKind.Body || equipment.CanCarryShield)
            {
                var replaced = armor.Kind == ItemKind.Body ? equipment.Armor : equipment.Shield;
                withIt = protection - (replaced?.Item.Protection ?? 0) + armor.Protection;
            }
            var defense = equipment.ShieldDefense;
            var defenseWithIt = armor.Kind == ItemKind.Shield && equipment.CanCarryShield ? armor.Defense : defense;
            footer.Add(Total(text[MenuText.TotalProtection], protection, withIt));
            footer.Add(Total(text[MenuText.TotalDefense], defense, defenseWithIt));
        }
        return new MenuDetails(instance.Item.Icon, instance.Item.Name, lines, footer, FooterBottom: footer.Count > 0 ? TotalsBottom : null);
    }

    /// <summary>
    /// Worn gear (<c>WidgetItemDetail(GearInstance*)</c>). The original prints the required Strength
    /// under "Min. Intelligence" and the Intelligence under "Min. Strength"; these are the right way round.
    /// </summary>
    private static MenuDetails Gear(ItemInstance instance, MenuText text, Func<RecordId, SpellRecord?> spells, Character? wearer)
    {
        var item = instance.Item;
        var lines = new List<DetailLine>();
        AspectLine(lines, item.Bonuses.Aspect, text, wearer);
        lines.Add(Pair(text[MenuText.MinIntelligence], Num(item.RequiredIntelligence)));
        if (item.RequiredStrength != 0)
            lines.Add(Pair(text[MenuText.MinStrength], Num(item.RequiredStrength)));
        OtherRequirements(lines, item, text, wearer);
        lines.Add(Pair(text[MenuText.Damage], PlusNonzero(item.Damage)));
        lines.Add(Pair(text[MenuText.Protection], PlusNonzero(item.Protection)));
        Bonuses(lines, instance, text, spells, wearer, charges: item.Bonuses.Spell?.SpendsCharges == true);
        return new MenuDetails(item.Icon, item.Name, lines, []);
    }

    /// <summary>
    /// The stats an item requires besides Strength and Intelligence, a mod's among them, in "Min. Strength"'s words with the stat's
    /// own name: the refusal to equip it is the general one, so this is where the player sees why.
    /// </summary>
    private static void OtherRequirements(List<DetailLine> lines, Item item, MenuText text, Character? wearer)
    {
        foreach (var (stat, least) in item.Record.Requirements ?? Empty)
        {
            if (stat == StrengthStat || stat == IntelligenceStat)
                continue;
            var (label, strength, name) = (text[MenuText.MinStrength], NameOf(StrengthStat, wearer), NameOf(stat, wearer));
            lines.Add(Pair(strength.Length > 0 && label.Contains(strength, StringComparison.OrdinalIgnoreCase)
                ? label.Replace(strength, name, StringComparison.OrdinalIgnoreCase) : name, Num(least)));
        }
    }

    /// <summary>What wearing it adds: its stats, its skills, an enchantment, a spell and its charges, and its resistances.</summary>
    /// <param name="shown">Stats and skills with lines of their own already: armor's Dexterity and Stealth.</param>
    private static void Bonuses(List<DetailLine> lines, ItemInstance instance, MenuText text, Func<RecordId, SpellRecord?> spells,
        Character? wearer, bool charges = false, RecordId[]? shown = null)
    {
        var bonuses = instance.Item.Bonuses;
        // What its battery holds now.
        if (bonuses.Battery is { } battery)
            lines.Add(Pair(text[MenuText.SpellBattery], Plus(instance.Battery ?? battery)));
        foreach (var (stat, amount) in bonuses.Stats ?? Empty)
        {
            if (shown?.Contains(stat) != true)
                lines.Add(Pair(NameOf(stat, wearer), Plus(amount)));
        }
        foreach (var (skill, amount) in bonuses.Skills ?? Empty)
        {
            if (shown?.Contains(skill) != true)
                lines.Add(Pair(SkillName(wearer, skill), Plus(amount)));
        }
        if (bonuses.Enchantment is { } magic)
        {
            lines.Add(Line(text[MenuText.Magic]));
            lines.Add(Line(spells(magic.Spell)?.Name ?? magic.Spell.ToString(), indent: true));
        }
        if (bonuses.Spell is { } spell)
        {
            lines.Add(Line(text[MenuText.Spell]));
            lines.Add(Line(spells(spell.Spell)?.Name ?? spell.Spell.ToString(), indent: true));
            if (charges && (instance.Charges ?? spell.Charges) is var left and not 0)
                lines.Add(Pair(text[MenuText.Charges], Num(left)));
        }
        foreach (var (element, damage) in bonuses.Resistances ?? Resisting)
        {
            lines.Add(Line(text[MenuText.Resists]));
            lines.Add(new DetailLine([new DetailText(wearer?.Rules.Elements.GetValueOrDefault(element)?.Name ?? element.Key, TextColor)],
                [new DetailText(((1 - damage) * 100).ToString("0", CultureInfo.InvariantCulture), TextColor)], Indent: true));
        }
    }

    private static void AspectLine(List<DetailLine> lines, RecordId? aspect, MenuText text, Character? wearer)
    {
        if (wearer is not null && MenuImages.AspectIcon(wearer.Rules, aspect) is { } icon)
            lines.Add(new DetailLine([new DetailText(text[MenuText.Aspect], TextColor)], [new DetailImage(icon)]));
    }

    private static DetailLine Total(string label, int now, int withIt) =>
        new([new DetailText(label, TextColor)],
            [new DetailText(Num(now), TextColor), new DetailText($"({Num(withIt)})", withIt > now ? Gain : withIt < now ? Loss : TextColor)]);

    private static (RecordId Icon, string Name)? Reagent(RecordId? reagent, ItemCatalog? items) =>
        reagent is { } i && items?.TryGet(i) is { } item ? (item.Icon, item.Name) : null;

    private static readonly Dictionary<RecordId, int> Empty = [];

    private static readonly Dictionary<RecordId, float> Resisting = [];

    private static readonly RecordId StrengthStat = Characters.Stat.Strength.Record, IntelligenceStat = Characters.Stat.Intelligence.Record,
        DexterityStat = Characters.Stat.Dexterity.Record, StealthSkill = ((SkillId)Characters.Skill.Stealth).Record;

    private static string SkillName(Character? character, RecordId skill) =>
        SkillId.TryOf(skill) is { } id ? character?.Rules.TryGet(id)?.Name ?? id.ToString() : skill.Key;

    private static string NameOf(RecordId stat, Character? character) =>
        Characters.Stat.TryOf(stat) is { } s ? character?.Rules.TryGet(s)?.Name ?? s.ToString() : stat.Key;

    private static DetailLine Line(string text, bool indent = false) => new([new DetailText(text, TextColor)], [], indent);

    private static DetailLine Wrapped(string text) => new([new DetailText(text, TextColor)], [], Wrap: true);

    private static DetailLine Pair(string left, string? right) =>
        new([new DetailText(left, TextColor)], right is null ? [] : [new DetailText(right, TextColor)]);

    /// <summary>A bonus: "(+n)" above 0, else "(n)" (<c>PrintPlus</c>).</summary>
    private static string Plus(int value) => value > 0 ? $"(+{Num(value)})" : $"({Num(value)})";

    /// <summary>"(+n)" unless 0 (<c>PrintPlus2</c>), so a negative reads "(+-n)" as the original's does.</summary>
    private static string PlusNonzero(int value) => value != 0 ? $"(+{Num(value)})" : $"({Num(value)})";

    private static string Format(string format, int value) => format.Replace("%d", Num(value), StringComparison.Ordinal);

    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
}
