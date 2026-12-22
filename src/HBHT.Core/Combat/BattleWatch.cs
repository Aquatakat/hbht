using HBHT.Plugins;

namespace HBHT.Core.Combat;

/// <summary>What the AI met in its turn, which says why a turn that came to nothing did (<see cref="IBattleWatch.Noted"/>).</summary>
public enum TurnNote
{
    /// <summary>Its path finder found no way to the goal.</summary>
    NoPath,

    /// <summary>With no path, it walks straight at a target close by.</summary>
    StraightAtTarget,

    /// <summary>It has a path and can't take its first step.</summary>
    FirstCornerBlocked,

    /// <summary>Its leg was cut short at a cell that's taken or too steep.</summary>
    LegBlocked,

    /// <summary>Its leg was cut short where its field ends.</summary>
    LegAtFieldEdge,

    /// <summary>Its body gave the walk up where it stood, held by something, or its timer ran out.</summary>
    WalkGivenUp,

    /// <summary>It spent the turn changing weapons.</summary>
    ChangedWeapon,

    /// <summary>From where it stood, neither its weapon nor its spell had a target.</summary>
    NoTarget,

    /// <summary>It had a target, and could neither strike it nor cast at it.</summary>
    CannotActOnTarget,

    /// <summary>It left the field, fleeing.</summary>
    Left,

    /// <summary>It set out toward someone too far off to get at this turn (the enhanced AI's).</summary>
    Approached,

    /// <summary>It held back by choice, a <see cref="HeldReason"/> each (docs/systems/combat-minds.md#held-turns).</summary>
    Shaken,
    Wary,
    NoRoom,
    Dithers,
    Regroups,
    Bides,
    Reels,
}

/// <summary>
/// Hears what a battle's turns come to, for measuring it (docs/systems/battle-balance.md): the turns as they begin, pass and end, what
/// the AI chose and met, and what was done to whom. It's only told: a battle with a watcher plays to the tick as one without, so a
/// watcher reads the battle and changes nothing, nor calls what does (<see cref="Combatant.SyncFromBody"/> and what reads bodies through it).
/// </summary>
public interface IBattleWatch
{
    /// <summary>A combatant's turn has begun. The battle's first turn began before anything could watch it.</summary>
    void TurnBegan(Combatant c)
    {
    }

    /// <summary>A living combatant's turn was passed over, as it can't act: held, or with none left of a stat acting needs.</summary>
    void TurnPassed(Combatant c)
    {
    }

    /// <summary>The AI has chosen where to go, and whom for (<see cref="EnemyAI.Target"/>).</summary>
    void Chose(Combatant c, (int X, int Z) goal)
    {
    }

    void Noted(Combatant c, TurnNote note)
    {
    }

    /// <summary>A mind has decided its turn, and how (the enhanced AI's).</summary>
    void Thought(Thought thought)
    {
    }

    /// <summary>A combatant is about to strike, shoot, throw at, heal or cast at <paramref name="target"/>: once a target.</summary>
    void Acting(Combatant c, Combatant target, RecordId? spell)
    {
    }

    /// <summary>A combatant's turn is over, before anything of it is put away.</summary>
    void TurnEnding(Combatant c)
    {
    }
}
