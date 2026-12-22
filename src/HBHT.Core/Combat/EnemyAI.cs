using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>What the AI wants to do with its turn (the AI record's <c>+4</c> and <c>+7</c>).</summary>
public enum AiKind : byte
{
    /// <summary>Fight in melee.</summary>
    Melee = 0,

    /// <summary>Fight at range.</summary>
    Ranged = 1,

    /// <summary>Cast first.</summary>
    Caster = 2,
}

/// <summary>The AI record's flags (<c>+9</c>).</summary>
[Flags]
public enum AiFlags : byte
{
    None = 0,

    /// <summary>It's fleeing (<c>EnemyAI.IsFleeing</c>, <c>0x8005B9AC</c>, on the hostile side).</summary>
    Fleeing = 1 << 0,

    /// <summary>A morale check is due: a weakness hit, or a spell that shook it (<c>EnemyAI.MayCheckMorale</c>).</summary>
    CheckDue = 1 << 1,

    /// <summary>Two more morale (<c>EnemyAI.Morale</c>); nothing in the original sets it.</summary>
    Steady = 1 << 2,

    /// <summary>The AI plays its turns: every record has it from the start (<c>TurnOrder.BeginTurn</c> tests it).</summary>
    Plays = 1 << 3,

    /// <summary>A weakness hit it, which costs it 2 morale from then on; never cleared.</summary>
    HitLately = 1 << 4,
}

/// <summary>
/// A combatant's AI record (<c>+0x44</c>, 0x1C bytes, <c>EnemyAI.Init</c>, <c>0x8005BA7C</c>): every enemy's, and Sholeh's when
/// she comes from the enemy list. What it holds, docs/systems/combat-ai.md's "The record" has; <see cref="Battle"/>'s AI plays it, by
/// the AI rules it names (<see cref="Rules"/>, docs/systems/combat-ai.md#the-ai-record).
/// </summary>
public sealed class EnemyAI
{
    /// <summary>The action slots: the entity's five spells, then its armor's, its shield's and its weapon's (<c>+0x0A</c>).</summary>
    public const int ActionSlots = 8;

    private EnemyAI(Combatant combatant, AiRecord rules) => (Combatant, Rules) = (combatant, rules);

    /// <summary>The AI it plays by (docs/systems/combat-ai.md#the-ai-record): its entity's, or the combat record's.</summary>
    public AiRecord Rules { get; }

    /// <summary>
    /// Whether it plays by the original's rules whatever the Battle AI setting (<see cref="Battle.AiMode"/>): the bot's party, so that what's
    /// measured of the enemies' play doesn't change the party's with it (docs/systems/battle-balance.md).
    /// </summary>
    public bool KeepsToOriginal { get; internal set; }

    /// <summary>Whose record it is (<c>+0x14</c>).</summary>
    public Combatant Combatant { get; }

    /// <summary>
    /// The spare weapon (<c>+0x00</c>): its AI's spare slot's (<see cref="ArmsRule.Spare"/>), 1.0's the entity's first weapon, kept when
    /// it wields its third; what <c>EnemyAI.SwapWeapon</c> trades the held one for.
    /// </summary>
    public ItemInstance? Spare { get; internal set; }

    /// <summary>What it fights as (<c>+4</c>): by its weapon and spells at first, then what it last wanted (<see cref="Wanted"/>).</summary>
    public AiKind Kind { get; internal set; }

    /// <summary>What its style wants this turn (<c>+7</c>); unlike <see cref="Kind"/>, a weapon swap is due.</summary>
    public AiKind Wanted { get; internal set; }

    /// <summary>Its target's slot, or −1 (<c>+5</c>).</summary>
    public int Target { get; internal set; } = -1;

    /// <summary>Its morale (<c>+6</c>), the entity's: its AI's fearless morale or more never flees. Spells that shake it lower it.</summary>
    public int Morale { get; internal set; }

    /// <summary>Its attack style, 1.0's 0–10 (<c>+8</c>, <c>EnemyAI.StyleTable</c>, <c>0x800E0B80</c>).</summary>
    public AiStyle Style { get; internal set; }

    /// <summary>Its flags (<c>+9</c>).</summary>
    public AiFlags Flags { get; internal set; } = AiFlags.Plays;

    /// <summary>The spells of its action slots (<c>+0x0A</c>–<c>+0x11</c>), null for an empty one; the casters' styles read them.</summary>
    public RecordId?[] Slots { get; } = new RecordId?[ActionSlots];

    /// <summary>The next corner of its path to walk (<c>+0x12</c>), or −1.</summary>
    public int PathPlace { get; internal set; } = -1;

    /// <summary>Its path's length (<c>+0x13</c>).</summary>
    public int PathLength { get; internal set; }

    /// <summary>A flight's turns left (<c>+0x18</c>).</summary>
    public int FlightLeft { get; internal set; }

    /// <summary>What it carries in mind from turn to turn under the enhanced AI (docs/systems/combat-minds.md); the original's never reads it.</summary>
    public Mind Mind { get; } = new();

    /// <summary>Whether it's fleeing (<c>EnemyAI.IsFleeing</c>, <c>0x8005B9AC</c>): on the hostile side, with the flag.</summary>
    public bool IsFleeing => Combatant.Hostile && Flags.HasFlag(AiFlags.Fleeing);

    /// <summary>Whether any action slot holds a spell.</summary>
    public bool HasSpells => Slots.Any(s => s is not null);

    /// <summary>
    /// The record for a combatant (<c>EnemyAI.Init</c>, <c>0x8005BA7C</c>): the spare weapon, the morale, the action slots from its
    /// spells and its armor's, shield's and weapon's, and its style: its entity's own if it names one, else the first row of its AI's
    /// style table that holds for its weapon, its spells and its wits, taken as another if its entity restyles it (docs/systems/combat-ai.md#the-ai-record). What it
    /// fights as is a caster with no weapon or with spells, else by its weapon's range.
    /// </summary>
    /// <param name="spare">The weapon its AI keeps to swap to (<see cref="ArmsRule.Spare"/>).</param>
    /// <param name="closeRange">Whether a weapon strikes in melee too (<c>Weapon.AllowsMelee</c>).</param>
    /// <param name="rules">The AI it plays by.</param>
    /// <param name="combat">Its entity's combat traits, which may name its style or restyle it.</param>
    public static EnemyAI Init(Combatant c, ItemInstance? spare, Func<WeaponStats, bool> closeRange, AiRecord rules, EntityCombat? combat)
    {
        var ai = new EnemyAI(c, rules) { Spare = spare, Morale = (sbyte)c.Sheet.Sheet.Morale };
        var sheet = c.Sheet;
        for (var i = 0; i < 5; i++)
            ai.Slots[i] = i < sheet.Spells.Count ? sheet.Spells[i].Spell.Id : null;
        ai.Slots[5] = SpellOf(sheet.Equipment.Armor);
        ai.Slots[6] = SpellOf(sheet.Equipment.Shield);
        var clever = rules.Styles.Clever is var rule && Stat.TryOf(rule.Stat) is { } stat && sheet.Stats.Base(stat) >= rule.Least;
        var (wields, nearAndFar) = (AiWeapon.None, false);
        if (sheet.Equipment.Weapon?.Item.Weapon is { } weapon)
        {
            ai.Slots[7] = SpellOf(sheet.Equipment.Weapon);
            wields = weapon.Range == 0 ? AiWeapon.Melee : AiWeapon.Ranged;
            nearAndFar = wields == AiWeapon.Ranged && closeRange(weapon);
        }
        var spells = ai.HasSpells;
        ai.Kind = wields == AiWeapon.None || spells ? AiKind.Caster : wields == AiWeapon.Melee ? AiKind.Melee : AiKind.Ranged;
        ai.Style = combat?.Style ?? Restyled(StyleFor(rules.Styles.Table, wields, spells, clever, nearAndFar), combat);
        ai.Wanted = ai.Kind;
        return ai;

        // An item's spell (its +0x10 list): what it casts when used, not what it casts when it strikes or is worn.
        static RecordId? SpellOf(ItemInstance? item) => item?.Item.Bonuses.Spell?.Spell;
    }

    /// <summary>The style of the first row of <paramref name="table"/> whose conditions all hold; validation leaves none without one.</summary>
    internal static AiStyle StyleFor(IReadOnlyList<StyleRow> table, AiWeapon weapon, bool spells, bool clever, bool nearAndFar) =>
        table.FirstOrDefault(r => r.Matches(weapon, spells, clever, nearAndFar))?.Style ?? AiStyle.Brute;

    /// <summary>A style as its entity takes it (<see cref="EntityCombat.Restyle"/>).</summary>
    private static AiStyle Restyled(AiStyle style, EntityCombat? combat) =>
        combat?.Restyle?.FirstOrDefault(s => s.From == style) is { } swap ? swap.To : style;

    /// <summary>Forgets its target and its path (<c>EnemyAI.ClearTarget</c>, <c>0x8005B998</c>).</summary>
    public void ClearTarget()
    {
        Target = -1;
        PathPlace = -1;
        PathLength = 0;
        Mind.Plan = null;
    }
}
