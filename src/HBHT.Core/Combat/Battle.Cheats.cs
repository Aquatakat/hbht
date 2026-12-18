namespace HBHT.Core.Combat;

/// <summary>
/// A battle's cheats, not the original's: the runtime's debug keys and the playthrough bot end a battle at once with them.
/// </summary>
public sealed partial class Battle
{
    /// <summary>
    /// The runtime's debug key: every enemy on the field falls at once and no reserve comes, so the next turn's change wins the
    /// battle. Not the original's.
    /// </summary>
    public void Rout()
    {
        foreach (var enemy in Combatants.Where(c => c.Hostile && !c.Sheet.IsDead && !c.Freed).ToList())
            Fell(enemy);
        NextReserve = Enemies.Count;
    }

    /// <summary>
    /// The runtime's debug win, B held on a turn the player plays: the enemies are routed (<see cref="Rout"/>) and the turn
    /// ends, so its change wins the battle. Whether it was such a turn. Not the original's.
    /// </summary>
    /// <remarks>
    /// Not with an enemy no one can attack on the field (<see cref="Unbeatable"/>): the Shadow's battle ends in the merge or its vanishing, never a win, and felling it would skip both.
    /// </remarks>
    public bool ForceWin()
    {
        if (State != CombatState.Turn || Fade.Fading || Current is not { Controlled: false } current || Unbeatable is not null)
            return false;
        Rout();
        EndTurn(current);
        return true;
    }

    /// <summary>The runtime's debug key: the whole party falls at once, so the next turn's change loses the battle. Not the original's.</summary>
    public void Collapse()
    {
        foreach (var member in Combatants.Where(c => !c.Hostile && !c.Sheet.IsDead && !c.Freed).ToList())
            Fell(member);
    }

    private void Fell(Combatant c)
    {
        // However many Cheat Deaths it has (Lugash has one).
        while (!c.Sheet.IsDead)
            c.Sheet.TakeDamage(c.Sheet.Hp, c);
        Death(c);
        FreeBody(c);
    }
}
