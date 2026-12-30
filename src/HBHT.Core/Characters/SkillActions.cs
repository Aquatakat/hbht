using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.Magic;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Characters;

/// <summary>How a skill's action at someone went (docs/systems/characters.md#skill-actions; <c>Party::PrintHeal</c>, <c>HerbHeal</c>, <c>HealingFunc2</c>).</summary>
public enum HealOutcome
{
    /// <summary>It was done: the target gained <see cref="HealResult.Amount"/>.</summary>
    Healed,
    /// <summary>Its effects would do nothing: the target's hit points are full, or the stat isn't hurt. Nothing is used.</summary>
    AlreadyWell,
    /// <summary>The user lacked the Stamina, or the check failed, or it healed nothing. What it uses is used up all the same.</summary>
    Failed,
    /// <summary>Something it uses (the Healer's herb) isn't in the inventory.</summary>
    Missing,
    /// <summary>
    /// Healing is barred in a battle with the Shadow (Common line 437, "The Shadow's presence prevents all healing."): once what it
    /// uses is taken and its check's Stamina found, before its own Stamina, so Lay On Hands is refused before its cost and Heal With
    /// Herbs after its herb is used up.
    /// </summary>
    Barred,
    /// <summary>It isn't used here, or not at them (<see cref="SkillActions.InMenu"/>, <see cref="SkillActions.Treats"/>). Nothing is used.</summary>
    NotAllowed,
}

public readonly record struct HealResult(HealOutcome Outcome, int Amount = 0);

/// <summary>A skill's action as a member takes it up: the skill, and the action (<see cref="SkillRecord.Actions"/>, docs/systems/characters.md#skill-actions).</summary>
public readonly record struct SkillActionChoice(SkillId Skill, SkillAction Action);

/// <summary>
/// What skills let a member do (docs/systems/characters.md#skill-actions), carried out from their records: which are offered in the battle's skill list and the Party
/// tab, whom they're for, and using one at someone, its items, Stamina, check and effects in 1.0's order. Crafting's recipes are
/// <see cref="Crafting"/>'s; a performance's battle is <see cref="Battle"/>'s.
/// </summary>
/// <remarks>
/// A mod's own skill offers its actions as the original's do (docs/systems/characters.md#a-mods-own-stats-and-skills); a mod can change any skill's, or give
/// one another's.
/// </remarks>
public static class SkillActions
{
    /// <summary>
    /// The battle's skill rows for a member (<c>CombatMenu.BuildSpellsMenu</c>, <c>0x80088B58</c>; <c>Entity.CanLayOnHands</c>
    /// <c>0x80071ED0</c>, <c>CanHealWithHerbs</c> <c>0x80071F38</c>): each skill's battle actions in the menus' order (<see cref="CharacterRules.SkillsShown"/>), for a skill whose
    /// modified level isn't 0, with what it uses in the party's inventory and the Stamina it's offered at.
    /// </summary>
    public static IEnumerable<SkillActionChoice> InBattle(Character member, PartyInventory inventory)
    {
        foreach (var skill in member.Rules.SkillsShown)
        {
            var level = member.Skills.Modified(skill);
            if (level == 0 || member.Rules[skill].Actions is not { } actions)
                continue;
            foreach (var action in actions)
            {
                if (!action.Places.HasFlag(SkillActionPlaces.Battle) || !HasUses(action, inventory))
                    continue;
                if (action.Offered is { } offered && member.Stats.Modified(Stat.Stamina) < offered.Cost(level))
                    continue;
                yield return new(skill, action);
            }
        }
    }

    /// <summary>
    /// A skill's actions a party may take up from the Party tab now: <see cref="InMenu(CharacterRules, SkillId)"/>'s in trek, and none in
    /// a battle, where 1.0's Healer popup stays shut, so what only it offers, Restore, is trek's alone.
    /// </summary>
    public static IReadOnlyList<SkillAction> InMenu(Party party, Character user, SkillId skill) =>
        [.. InMenu(user.Rules, skill).Where(a => InMenu(party, a))];

    private static bool InMenu(Party party, SkillAction action) => !party.InBattle && action.Places.HasFlag(SkillActionPlaces.Menu);

    /// <summary>
    /// Whether a member may use an action at another, or at themselves: at the living, and not at the user for one that's for others (Lay
    /// On Hands; <c>WidgetMenuHealer::LayOnHands</c>, <c>HealWithHerbs</c>).
    /// </summary>
    public static bool Treats(SkillAction action, Character user, Character target) =>
        !target.IsDead && (target != user || action.Target != ActionTarget.OtherAlly);

    /// <summary>A skill's actions in the Party tab's popup, in their order (<c>get_crafting_menu</c>).</summary>
    public static IReadOnlyList<SkillAction> InMenu(CharacterRules rules, SkillId skill) =>
        [.. (rules[skill].Actions ?? []).Where(a => a.Places.HasFlag(SkillActionPlaces.Menu))];

    /// <summary>The manner a skill crafts its recipes in, by its first action that crafts; null if it crafts nothing.</summary>
    public static CraftManner? Craft(CharacterRules rules, SkillId skill) => rules[skill].Actions?.FirstOrDefault(a => a.Craft is not null)?.Craft;

    /// <summary>Whether an action heals.</summary>
    public static bool Heals(SkillAction action) => action.Effects?.Any(e => e is HealEffect) == true;

    /// <summary>The stats an action asks which of to restore, in its order; empty if it asks nothing (one stat, or none).</summary>
    public static IReadOnlyList<RecordId> StatChoice(SkillAction action) =>
        action.Effects?.OfType<RestoreStatEffect>().FirstOrDefault() is { Stats: { Count: > 1 } stats } ? stats : [];

    /// <summary>
    /// Whether an action's effects would do something for <paramref name="target"/>: a heal below full health, a restore with its
    /// stat hurt, any other (the battle's healing candidates, <c>Combatant.CanAttack</c>; <c>Party::PrintHeal</c>'s and
    /// <c>HealingFunc2</c>'s first tests).
    /// </summary>
    /// <param name="stat">The stat chosen to restore; none, and any of the restore's.</param>
    public static bool Needed(SkillAction action, Character target, Stat? stat = null) => (action.Effects ?? []).Any(e => e switch
    {
        HealEffect => target.Hp != target.MaxHp,
        RestoreStatEffect restore => stat is { } s
            ? target.Stats.IsHurt(s)
            : restore.Stats.Any(r => Stat.TryOf(r) is { } each && target.Stats.IsHurt(each)),
        _ => true,
    });

    /// <summary>
    /// A member uses an action at <paramref name="target"/>, in 1.0's order (<c>Party::PrintHeal</c>, <c>Party::HerbHeal</c>,
    /// <c>Party::HealingFunc2</c>, and in a battle <c>Party.LayOnHands</c> <c>0x80077778</c> and <c>Party.HealWithHerbs</c>
    /// <c>0x8007798C</c>): nothing done if it isn't <see cref="Needed"/>; what it uses taken, or nothing done without it; the check's
    /// Stamina, if paid first, found; barred, if an effect of it is; its own Stamina found and paid; the check made; and the
    /// effects landed at the check's step, or the skill's level without one. What it healed or restored. Out of a battle's own turns
    /// (<paramref name="on"/>) it's the Party tab's, which a battle has none of, at those it <see cref="Treats"/>.
    /// </summary>
    /// <param name="stat">The stat chosen to restore.</param>
    /// <param name="barred">Whether an effect of it is barred in the battle (<see cref="IMagicHost.Bars"/>; 1.0's, a heal in <c>Game.Mode</c> 2 with the Shadow in it).</param>
    /// <param name="on">The target's combatant and the battle, used in one.</param>
    public static HealResult Use(Party party, Character user, SkillActionChoice choice, Character target, IRandom random, Stat? stat = null,
        bool barred = false, (Combatant User, Combatant Target, IMagicHost Host)? on = null)
    {
        var (skill, action) = choice;
        if (on is null && (!InMenu(party, action) || !Treats(action, user, target)))
            return new(HealOutcome.NotAllowed);
        if (!Needed(action, target, stat))
            return new(HealOutcome.AlreadyWell);
        // What a heal gained is counted from before anything's paid, so a Healer healing themselves counts the Stamina it cost.
        var hp = target.Hp;
        if (action.Uses is { } uses)
        {
            if (!HasUses(action, party.Inventory))
                return new(HealOutcome.Missing);
            foreach (var use in uses)
                party.Inventory.Take(use.Item, use.Count);
        }
        var level = user.Skills.Modified(skill);
        if (action.Check is { Stamina: { Paid: StaminaPaid.First } first } && user.Stats.Modified(Stat.Stamina) < first.Cost(level))
            return new(HealOutcome.Failed);
        if (barred)
            return new(HealOutcome.Barred);
        if (action.Stamina is { } own)
        {
            var cost = own.Cost(level);
            if (user.Stats.Modified(Stat.Stamina) < cost)
                return new(HealOutcome.Failed);
            user.DrainStamina(cost);
        }
        if (action.Check is { } check)
        {
            level = user.Rules.Checks.Check(user, skill, check, random);
            if (level == 0)
                return new(HealOutcome.Failed);
        }
        var effects = action.Effects ?? [];
        var landing = new Landing(skill.Record, CharacterRules.Unschooled, level, level, new EffectTarget(user, on?.User, on?.Host),
            new EffectTarget(target, on?.Target, on?.Host), random) { Stat = stat };
        var result = EffectLanding.Land(effects, null, landing);
        if (!effects.Any(e => e is HealEffect or RestoreStatEffect))
            return new(HealOutcome.Healed);
        // Done if a heal changed the hit points, by what it cost too for a Healer at themselves (Party::HerbHeal tests the change, not a
        // gain), or a restore raised its stat.
        var healed = Heals(action) ? (short)(target.Hp - hp) : 0;
        return healed != 0 || result.Restored > 0 ? new(HealOutcome.Healed, healed + result.Restored) : new(HealOutcome.Failed);
    }

    /// <summary>
    /// The roll that starts a performance (<c>Combatant.StartTroubadour</c>, <c>0x800662F4</c>): the action's check, a pass's step the
    /// performance's level; or with no check, the skill's level. 0 if it fails.
    /// </summary>
    public static int Attempt(Character user, SkillActionChoice choice, IRandom random) => choice.Action.Check is { } check
        ? user.Rules.Checks.Check(user, choice.Skill, check, random)
        : user.Skills.Modified(choice.Skill);

    private static bool HasUses(SkillAction action, PartyInventory inventory) =>
        action.Uses?.All(u => inventory.Count(u.Item) >= u.Count) != false;
}
