using HBHT.Core.Characters;
using HBHT.Core.Magic;
using HBHT.Core.Physics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// What the tests make battles and targets with, outside the states: a battle of combatants already made (Of), a combatant made
// again from another sheet (Recast), and a target marked by hand (TargetSet.Mark). Play never reaches them.
public sealed partial class Battle
{
    /// <summary>
    /// A battle of combatants already made, for tests of the rules that read only its sides, setup, arena and combat record
    /// (<paramref name="rules"/>): no game, grid, camera or turn yet.
    /// </summary>
    internal static Battle Of(BattleSetup setup, CombatRecord rules, Arena? arena, int partySize, int enemiesOnField, IReadOnlyList<Combatant?> slots)
    {
        var battle = new Battle(null!, setup, arena!, new CollisionWorld(), [])
        {
            PartySize = partySize, EnemiesOnField = enemiesOnField, _rules = rules, CanFlee = setup.CanFleeBy(rules.Fleeing),
        };
        for (var i = 0; i < slots.Count; i++)
            battle._slots[i] = slots[i];
        battle.Gui = Ui.CombatGui.For(battle);
        return battle;
    }

    /// <summary>
    /// For tests: the combatant at <paramref name="slot"/> made again from another sheet where it stands (<c>Combatant.Init</c> on a
    /// new entity), keeping its body, cell, turn's start, direction, footprint and flags, with the new entity's look (the heights the attack's sight reads); armed, with its first spell selected, its
    /// action from its weapon and a new AI record, as an enemy is made. Its field radius is worked out again.
    /// </summary>
    internal Combatant Recast(int slot, Character sheet)
    {
        var old = _slots[slot]!;
        var spare = ArmFromList(sheet, Game.Items, AiFor(sheet.Record).Arms);
        var c = new Combatant(slot, sheet, sheet.Record.Body ?? old.Look, old.Body, old.Flags)
        {
            MagicHost = this,
            Cell = old.Cell,
            TurnStart = old.TurnStart,
            Direction = old.Direction,
            Facing = old.Facing,
            ReadFrom = old.ReadFrom,
            Footprint = old.Footprint,
            Party = old.Party,
            Sounds = sheet.Record.Sounds,
        };
        c.SetDefaultAction(_rules, AllowsMelee);
        if (sheet.Spells.Count > 0)
            c.Spell = new SpellChoice(SpellSourceKind.Known);
        _slots[slot] = c;
        GiveAi(c, spare);
        c.UpdateRadius(this);
        return c;
    }
}

public sealed partial class TargetSet
{
    /// <summary>Marks a slot as a candidate, and selected, by hand, for tests.</summary>
    internal void Mark(int slot, bool selected)
    {
        if (!_candidate[slot])
            Candidates++;
        _candidate[slot] = true;
        Most = Math.Max(Most, Selected + (selected ? 1 : 0));
        if (selected)
            Select(slot);
    }
}
