using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

public sealed partial class Combatant
{
    /// <summary>
    /// The field's radius a modified <paramref name="value"/> of <paramref name="stat"/> gives alone (<c>UpdateRadius</c>'s first part):
    /// how many of the stat's field thresholds it's above (<see cref="StatRecord.Field"/>, docs/systems/combat.md#a-turn). 1.0's are Dexterity's: 0 at 0, 3
    /// for 1–3, 4 for 4–7, up to 13 for 37–38 and 14 above, which the cap takes back to 13.
    /// </summary>
    public static int RadiusFor(StatRecord stat, int value)
    {
        var field = stat.Field ?? [];
        var radius = 0;
        while (radius < field.Count && field[radius] < value)
            radius++;
        return radius;
    }

    /// <summary>
    /// Works out its field's radius (<c>Combatant.UpdateRadius</c>, <c>0x8005F29C</c>), by the combat record's field rules
    /// (<see cref="FieldRules"/>, docs/systems/combat.md#a-turn), whose numbers here are 1.0's: its modified Dexterity's band;
    /// then each timed effect in its slot's order, Haste adding its level and Stellar Gravity taking its level away, to
    /// no less than 1; then 1 at most while an opponent is within reach (<see cref="CombatantFlags.Engaged"/>, set or
    /// cleared here, which also stops a performance), or while performing, and 1 within an aura (<see cref="EntityCombat.Aura"/>, the Shadow's); 13 at most; and 0 for
    /// those who never move (Pochanargat).
    /// </summary>
    public void UpdateRadius(Battle battle)
    {
        var rules = battle.Rules.Field;
        var radius = Stat.TryOf(rules.By) is { } by ? RadiusFor(Sheet.Rules[by], Sheet.Stats.Modified(by)) : 0;
        radius = RadiusWithEffects(radius);
        Flags &= ~CombatantFlags.Engaged;
        if (!battle.FreeOfOpponents(this))
        {
            Flags |= CombatantFlags.Engaged;
            radius = Math.Min(radius, rules.Held);
            if (Performing)
                StopPerforming(battle);
        }
        else if (Performing)
        {
            radius = Math.Min(radius, rules.Held);
        }
        else if (battle.NearAura(this))
        {
            battle.CaughtInAura(this);
            radius = rules.Held;
        }
        radius = Math.Min(radius, rules.Most);
        if (battle.Rooted(Entity))
            radius = 0;
        Radius = radius;
    }

    /// <summary>
    /// Ends a performance (<c>Combatant.StopPerforming</c>, <c>0x80066100</c>): the flag cleared and the battle's Troubadour bonus gone
    /// (<c>+0x13</c>). The notes over its head go with it.
    /// </summary>
    internal void StopPerforming(Battle? battle)
    {
        Flags &= ~CombatantFlags.Performing;
        DropNotes();
        if (battle is not null)
        {
            battle.TroubadourBonus = 0;
            battle.Performance = null;
            battle.PerformanceText = null;
        }
    }

    /// <summary>
    /// Whether <paramref name="other"/> is within reach (<c>Combatant.IsWithinReach</c>, <c>0x8006011C</c>): both read
    /// from their bodies first, then the distance across the ground is at most each body's larger radius, scaled or
    /// not, summed, and the combat record's <see cref="FieldRules.Reach"/>.
    /// </summary>
    public bool IsWithinReach(Battle battle, Combatant other)
    {
        // A body gone from the field (Combat.Bodies emptied) is in no one's reach.
        if (Freed || other.Freed)
            return false;
        SyncFromBody(battle);
        other.SyncFromBody(battle);
        return Vector2.Distance(Cell, other.Cell) <= Reach(other, battle.Rules);
    }

    /// <summary>How far apart it and <paramref name="other"/> are within reach of each other (<see cref="IsWithinReach"/>), centre to centre.</summary>
    internal float Reach(Combatant other, CombatRecord rules)
    {
        return BodyReach(this) + BodyReach(other) + rules.Field.Reach;

        static float BodyReach(Combatant c) => Math.Max(c.Body.ScaledRadius, c.Body.Sphere.Radius);
    }

    /// <summary>
    /// Where its body was as its <see cref="Cell"/> was last read from it, in the world's coordinates; setting it takes the cell as
    /// what was read there.
    /// </summary>
    internal Vector3 ReadFrom
    {
        get => _readFrom;
        set
        {
            _readFrom = value;
            _readCell = Cell;
        }
    }

    private Vector3 _readFrom;

    /// <summary>The cell read from the body at <see cref="ReadFrom"/>, which a read again gives back while the body hasn't moved.</summary>
    private Vector2 _readCell;

    /// <summary>
    /// Reads where its body is (<c>Combatant.SyncFromBody</c>, <c>0x80067074</c>): its footprint leaves the grid, its
    /// <see cref="Cell"/> is the body's X and Z as they are, and its footprint takes the grid where it is now.
    /// </summary>
    /// <remarks>
    /// The original keeps a body in the arena chunk's own coordinates, and the port in the world's, so taking the chunk's
    /// origin off loses a little; a body that hasn't moved since it was last read gives the cell read then, its spawn's exactly.
    /// </remarks>
    public void SyncFromBody(Battle battle)
    {
        battle.Grid.Vacate(ArenaGrid.CellOf(Cell.X), ArenaGrid.CellOf(Cell.Y), Footprint);
        if (Body.Sphere.Position != _readFrom)
        {
            _readFrom = Body.Sphere.Position;
            var at = _readFrom - battle.Origin;
            _readCell = new Vector2(at.X, at.Z);
        }
        // A cell set since (the AI's leg, or a place it tries) gives way to the body's.
        Cell = _readCell;
        battle.Grid.Occupy(ArenaGrid.CellOf(Cell.X), ArenaGrid.CellOf(Cell.Y), Footprint);
    }

    /// <summary>
    /// After the stick has driven its body in its turn (<c>Combatant.UpdateFromBody</c>, <c>0x8005F784</c>): it reads the
    /// body (<see cref="SyncFromBody"/>), the battle's aims follow it (<see cref="Battle.FocusOn"/>), and its facing is the body's; if either has
    /// changed, it counts a move, and its fourth sets <see cref="CombatantFlags.Moved"/>, and the target sets are built
    /// again.
    /// </summary>
    public void UpdateFromBody(Battle battle)
    {
        var (cell, facing) = (Cell, Facing);
        SyncFromBody(battle);
        battle.FocusOn(this);
        Facing = Body.Heading;
        if (Cell == cell && Facing == facing)
            return;
        if (Moves < 3)
            Moves++;
        else
            Flags |= CombatantFlags.Moved;
        battle.RebuildTargets(this);
    }

    /// <summary>Its place as its turn begins (<c>Combatant.SaveStartPosition</c>, <c>0x8005F770</c>).</summary>
    public void SaveStartPosition() => TurnStart = Cell;

    /// <summary>
    /// Whether it can act (<c>Combatant.UpdateActive</c>, <c>0x8006615C</c>): not with none left of a stat acting needs
    /// (<see cref="RoundRules.Acting"/>: Intelligence, Willpower, Dexterity and Strength), nor held by an immobilising effect (<see cref="IsImmobilised"/>).
    /// </summary>
    public void UpdateActive(Battle battle)
    {
        var able = !IsImmobilised && battle.Rules.Round.Acting.All(s => Stat.TryOf(s) is not { } stat || Sheet.Stats.Modified(stat) != 0);
        Flags = able ? Flags | CombatantFlags.Active : Flags & ~CombatantFlags.Active;
    }

    /// <summary>
    /// Its field about where it stands, its radius across (<c>Combatant.PlaceRingAndBody</c>, <c>0x8006627C</c>): the
    /// body's <see cref="Movement.Body.Field"/>, centred at its X and Z and the body's height now.
    /// </summary>
    public void PlaceField(Battle battle)
    {
        var centre = battle.Origin + new Vector3(Cell.X, 0, Cell.Y);
        Body.Field = (centre with { Y = Body.Sphere.Position.Y }, Radius);
    }
}
