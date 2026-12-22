using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Magic;
using HBHT.Core.Playthrough;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins.Records;

namespace HBHT.Core.Balance;

/// <summary>Who plays the party in a measured fight. A policy knows nothing of what plays the enemies, so it's the same whatever does.</summary>
public interface IPartyPolicy
{
    void Begin(Battle battle)
    {
    }

    /// <summary>Before each tick: its presses are made on the battle, and the stick returned.</summary>
    PlayerInput Tick(Battle battle) => default;
}

/// <summary>The policies, by the names the tool takes.</summary>
public static class PartyPolicies
{
    public static IReadOnlyDictionary<string, Func<IPartyPolicy>> All { get; } = new Dictionary<string, Func<IPartyPolicy>>
    {
        ["ai"] = () => new AiParty(),
        ["player"] = () => new SensibleParty(),
    };
}

/// <summary>The party played by the original's AI, as the playthrough bot plays it (<see cref="BattlePilot.HandToAi"/>): it fails to act as the enemies do.</summary>
public sealed class AiParty : IPartyPolicy
{
    public void Begin(Battle battle) => BattlePilot.HandToAi(battle, castsBlasts: false);
}

/// <summary>
/// A simple, sensible player, by a player's own stick and presses and so by a player's rules (the field, reagents, potions from the
/// inventory): it drinks when it's badly hurt and heals a hurt ally in reach, casts a damaging spell that beats its weapon, strikes the
/// weakest it can get to by a real way round, and otherwise closes in on the nearest. It never flees, places an area, throws a flask or
/// changes a weapon, and doesn't look for a flank or keep out of anyone's reach, so it's no expert.
/// </summary>
public sealed class SensibleParty : IPartyPolicy
{
    /// <summary>The share of its hit points a member drinks under, an ally's it heals under, and its own it casts above, as a cast's Stamina is hit points.</summary>
    private const float DrinksUnder = 0.35f, HealsUnder = 0.5f, CastsAbove = 0.5f;

    /// <summary>How much of its hit points a walked cell is worth in choosing whom to strike.</summary>
    private const float WalkWeight = 0.5f;

    /// <summary>How many ticks a walk may come no nearer its next cell before it's stuck, how often a turn looks for another way, and a turn's walk's most.</summary>
    private const int StuckTicks = 30, Tries = 3, MostTicks = 900;

    /// <summary>The estimates' dice, the policy's own, so what it weighs never moves the battle's streams.</summary>
    private readonly Lcg _dice = new(1);

    private Combatant? _current;
    private readonly HashSet<int> _avoid = [];
    private List<(int X, int Z)>? _way;
    private int _next, _still, _ticks, _tries;
    private float _best;
    private bool _settle, _chosen;

    /// <summary>Whom it's walking to strike, or −1 as it closes in.</summary>
    private int _target;

    public PlayerInput Tick(Battle battle)
    {
        if (battle.Aura is not null)
            battle.DismissAura();
        if (battle.State != CombatState.Turn || battle.Current is not { Controlled: false } c)
        {
            _current = null;
            return default;
        }
        if (battle.Fade.Fading || battle.Lines.Hold is not null)
            return default;
        // The stick is read against a fixed look, not the camera's.
        battle.SteerBy = Vector2.UnitY;
        if (_current != c)
        {
            // Nothing is taken until the stick is seen centred, which the last member's walk may have left pushed: the next tick acts.
            _current = c;
            _avoid.Clear();
            (_way, _settle, _ticks, _tries, _chosen) = (null, false, 0, 0, false);
        }
        else if (!_chosen)
        {
            _chosen = true;
            if (!Help(battle, c) && !Cast(battle, c))
                Plan(battle, c);
        }
        else if (_settle)
        {
            // The stick was let go a tick ago, which an attack needs.
            if (!Help(battle, c) && !Cast(battle, c) && !StrikeWeakest(battle, c))
                battle.Skip();
        }
        else if (_way is not null)
        {
            return Walk(battle, c);
        }
        return default;
    }

    // ---- Choosing ----

    /// <summary>Strikes at once, sets off, or lets the turn go.</summary>
    private void Plan(Battle battle, Combatant c)
    {
        (_way, _target) = (null, -1);
        // Once walking, it's still held to the field about where the turn began.
        var field = new FieldPaths(battle, c, At(battle, c), null, _avoid);
        float radius = c.Radius;
        var inField = field.Reached.Where(r => Vector2.Distance(c.TurnStart, new Vector2(r.X, r.Z)) <= radius).ToList();
        var opponents = FieldPaths.Opponents(battle, c).ToList();
        (int X, int Z, float Score, Combatant T)? best = null;
        foreach (var t in opponents)
        {
            if (battle.TargetsA.IsCandidate(t.Slot) && (best is null || t.Sheet.Hp < best.Value.Score))
                best = (field.Start.X, field.Start.Z, t.Sheet.Hp, t);
        }
        foreach (var t in opponents)
        {
            // The nearest cell to strike each from.
            foreach (var (x, z, cost) in inField)
            {
                if (best is { } b && t.Sheet.Hp + cost * WalkWeight >= b.Score)
                    break;
                if ((x, z) == field.Start || !field.CouldAttack(x, z, t, 0.3f))
                    continue;
                best = (x, z, t.Sheet.Hp + cost * WalkWeight, t);
                break;
            }
        }
        if (best is { } chosen)
        {
            if ((chosen.X, chosen.Z) == field.Start)
            {
                _settle = !Strike(battle, chosen.T.Slot);
                return;
            }
            _target = chosen.T.Slot;
            SetOff(field.WayTo(chosen.X, chosen.Z));
            return;
        }
        // No one this turn: toward the nearest cell of the whole arena to strike someone from, as far as the field goes; or with no way
        // at all, the cell nearest anyone.
        List<(int X, int Z)>? way = null;
        foreach (var (x, z, _) in field.Reached)
        {
            if (opponents.Any(t => field.CouldAttack(x, z, t, 0.3f)))
            {
                way = field.WayTo(x, z);
                break;
            }
        }
        // Some of the arenas' grids stop short of where bodies stand (docs/systems/battle-balance.md#limits), so with no way over the grid it
        // goes straight at the nearest, as far as its body will.
        if (way is null && opponents.Count > 0 && _tries == 0)
        {
            var (at, to) = (At(battle, c), opponents.MinBy(t => Vector2.Distance(t.Cell, c.Cell))!);
            var toward = to.Cell - at;
            _target = to.Slot;
            way = [.. Enumerable.Range(1, Math.Max(1, (int)toward.Length())).Select(i => at + Vector2.Normalize(toward) * i)
                .Select(p => ((int)MathF.Round(p.X), (int)MathF.Round(p.Y)))];
        }
        var leg = way?.TakeWhile(p => Vector2.Distance(c.TurnStart, new Vector2(p.X, p.Z)) <= radius).ToList();
        if (leg is not { Count: > 0 })
        {
            _settle = true;
            return;
        }
        SetOff(leg);
    }

    private void SetOff(List<(int X, int Z)> way) => (_way, _next, _still, _best) = (way, 0, 0, float.MaxValue);

    /// <summary>Its body's place in the arena's cells.</summary>
    private static Vector2 At(Battle battle, Combatant c)
    {
        var at = c.Body.Sphere.Position - battle.Origin;
        return new Vector2(at.X, at.Z);
    }

    // ---- Walking ----

    private PlayerInput Walk(Battle battle, Combatant c)
    {
        var way = _way!;
        var at = At(battle, c);
        _ticks++;
        // Set A is built again as the body moves: in reach of whom it's after, it stops.
        if (_target >= 0 && battle.TargetsA.IsCandidate(_target) || _ticks > MostTicks)
        {
            _settle = true;
            return default;
        }
        while (_next < way.Count && Vector2.Distance(at, new Vector2(way[_next].X, way[_next].Z)) < (_next == way.Count - 1 ? 0.2f : 0.6f))
            (_next, _still, _best) = (_next + 1, 0, float.MaxValue);
        if (_next >= way.Count)
        {
            _settle = true;
            return default;
        }
        var toward = new Vector2(way[_next].X, way[_next].Z) - at;
        var distance = toward.Length();
        if (distance < _best - 0.01f)
            (_best, _still) = (distance, 0);
        else if (++_still > StuckTicks)
        {
            // Held at its field's edge, it's as near as it can come.
            if (Vector2.Distance(at, c.TurnStart) > c.Radius - 0.75f)
            {
                _settle = true;
                return default;
            }
            // Something the grid doesn't show holds the body: another way, without that cell.
            _avoid.Add(FieldPaths.Index(way[_next].X, way[_next].Z));
            if (++_tries > Tries)
                _settle = true;
            else
                Plan(battle, c);
            return default;
        }
        var stick = Vector2.Normalize(toward) * (_next == way.Count - 1 && distance < 1 ? 0.6f : 1);
        return new PlayerInput(new Vector2(-stick.X, stick.Y));
    }

    // ---- Acting ----

    private static bool StrikeWeakest(Battle battle, Combatant c)
    {
        var weakest = FieldPaths.Opponents(battle, c).Where(t => battle.TargetsA.IsCandidate(t.Slot)).OrderBy(t => t.Sheet.Hp).FirstOrDefault();
        return weakest is not null && Strike(battle, weakest.Slot);
    }

    /// <summary>A, the cursor stepped to the target, and A. Whether it struck.</summary>
    private static bool Strike(Battle battle, int slot) => battle.Attack() && AimAt(battle, battle.TargetsA, slot);

    private static bool AimAt(Battle battle, TargetSet targets, int slot)
    {
        for (var i = 0; i < Battle.SlotCount && !targets.IsSelected(slot); i++)
        {
            if (!battle.StepTarget(1))
                break;
        }
        if (targets.IsSelected(slot) && battle.Confirm())
            return true;
        battle.Cancel();
        return false;
    }

    /// <summary>A held menu opened, its cursor moved to the row, and let go. Whether it was there.</summary>
    private static bool Choose(Battle battle, bool items, Func<CombatMenuRow, bool> pick)
    {
        if (!battle.OpenMenu(items))
            return false;
        var rows = battle.Menu!.Rows;
        for (var i = 0; i < rows.Count && !(battle.Menu.Current is { } row && pick(row)); i++)
            battle.MoveMenu(1);
        return battle.CloseMenu(items);
    }

    /// <summary>A potion drunk when badly hurt, or a hurt ally in reach healed.</summary>
    private static bool Help(Battle battle, Combatant c)
    {
        if (Share(c) < DrinksUnder && battle.ItemRows(c).FirstOrDefault(r => r.Potion?.Record.Effects?.Any(e => e is HealEffect) == true) is { Potion: { } potion }
            && Choose(battle, items: true, r => r.Potion?.Id == potion.Id))
        {
            if (battle.Confirm())
                return true;
            battle.Cancel();
        }
        var hurt = battle.Combatants.Where(t => t.Hostile == c.Hostile && !t.Sheet.IsDead && !t.Gone && Share(t) < HealsUnder).OrderBy(Share).ToList();
        if (hurt.Count == 0)
            return false;
        foreach (var row in battle.SpellRows(c))
        {
            if (row.Action is { } action && Characters.SkillActions.Heals(action.Action) && Choose(battle, items: false, r => r.Action == row.Action))
            {
                if (battle.State != CombatState.TargetAttack)
                    continue;
                foreach (var t in hurt)
                {
                    if (battle.TargetsA.IsCandidate(t.Slot))
                        return AimAt(battle, battle.TargetsA, t.Slot);
                }
                battle.Cancel();
            }
            else if (row.Choice == CombatMenuChoice.Spell && c.SpellOf(row.Spell, battle.Game.Rules.Magic) is { } source
                && source.Spell.Effects?.Any(e => e is HealEffect) == true && !source.Spell.Targeting.Placed && Affords(battle, c, source)
                && hurt.FirstOrDefault(t => battle.CanCast(c, source, t, c.Cell, c.Cell)) is { } ally)
            {
                if (CastAt(battle, row, ally.Slot))
                    return true;
            }
        }
        return false;
    }

    private static float Share(Combatant c) => (float)c.Sheet.Hp / Math.Max(1, c.Sheet.MaxHp);

    private static bool Affords(Battle battle, Combatant c, SpellSource source) =>
        Casting.Cost(source.Spell, Casting.Level(c.Sheet, source), battle.Game.Rules.Magic.Record.Cost) < c.Sheet.Stats.Modified(Characters.Stat.Stamina);

    /// <summary>The damaging spell that should do the most from where it stands, if that's more than its weapon should.</summary>
    private bool Cast(Battle battle, Combatant c)
    {
        if (Share(c) < CastsAbove || c.Sheet.Spells.Count == 0)
            return false;
        var opponents = FieldPaths.Opponents(battle, c).ToList();
        (float Worth, CombatMenuRow Row, Combatant T)? best = null;
        foreach (var row in battle.SpellRows(c))
        {
            if (row.Choice != CombatMenuChoice.Spell || c.SpellOf(row.Spell, battle.Game.Rules.Magic) is not { } source
                || source.Spell.Targeting is { Placed: true } or { Blast: true } or { Kind: SpellTargetType.Party }
                || source.Spell.Effects?.OfType<DamageEffect>().FirstOrDefault() is not { } damage || !Affords(battle, c, source))
                continue;
            var targets = opponents.Where(t => battle.CanCast(c, source, t, c.Cell, c.Cell)).OrderBy(t => t.Sheet.Hp).ToList();
            if (targets.Count == 0)
                continue;
            var worth = damage.DiceCount.At(Casting.Level(c.Sheet, source)) * 3.5f * Math.Min(targets.Count, battle.SpellTargetCount(c, source));
            if (best is null || worth > best.Value.Worth)
                best = (worth, row, targets[0]);
        }
        return best is { } spell && spell.Worth > opponents.Max(t => WeaponWorth(battle, c, t)) && CastAt(battle, spell.Row, spell.T.Slot);
    }

    private static bool CastAt(Battle battle, CombatMenuRow row, int slot)
    {
        if (!Choose(battle, items: false, r => r.Spell == row.Spell && r.Choice == row.Choice) || battle.State != CombatState.TargetSpell)
            return false;
        if (battle.TargetsB.Most < 2)
            return AimAt(battle, battle.TargetsB, slot);
        if (battle.TargetsB.Selected > 0 && battle.Confirm())
            return true;
        battle.Cancel();
        return false;
    }

    /// <summary>What a blow at a target should do: its chance times its dice's mean, over a few rolls of the policy's own.</summary>
    private float WeaponWorth(Battle battle, Combatant c, Combatant t)
    {
        if (c.Sheet.Equipment.Weapon?.Item.Weapon is not { } weapon)
            return 0;
        var attack = weapon.Range == 0 ? battle.Formulas.Rules.Melee : battle.Formulas.Rules.Ranged;
        if (attack.Damage is not { } formula)
            return 0;
        var distance = weapon.Range == 0 ? 1 : (int)Vector2.Distance(c.Cell, t.Cell);
        var chance = Math.Clamp(battle.Chance(attack, c, t, behind: false, distance), 0, 100);
        const int rolls = 6;
        var total = 0;
        for (var i = 0; i < rolls; i++)
            total += Math.Max(0, battle.Formulas.Damage(formula, battle.Scene(c, t, behind: false, distance), _dice));
        return chance / 100f * total / rolls;
    }
}
