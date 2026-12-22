using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

// Reserves joining at a round's end (Combat.SpawnReserves, 0x8005D914). docs/systems/combat.md#a-turn has the original's (Reserves).
public sealed partial class Battle
{
    /// <summary>Whether a reserve fled as it arrived this round (<c>+0x543C</c>), which the turn's change holds the battle for.</summary>
    private bool _reinforcementsFled;

    /// <summary>Whether the enemies' leader has gone (<c>+0x0C</c>), its slot taken by a reserve.</summary>
    public bool LeaderGone { get; private set; }

    /// <summary>
    /// The reserves come in (<c>Combat.SpawnReserves</c>, <c>0x8005D914</c>, at a round's end): each enemy slot whose combatant is
    /// dead or gone, or that's empty, takes the list's next, at its slot's own spawn of set 0 (<see cref="ChooseSpawn"/>), with a body
    /// set down, its radius and field, its portrait, and the newcomer's flag, which its first turn's "joins the battle" clears. The
    /// leader's slot taken, the leader's gone. The counts aren't changed: the next turn's count finds the newcomers.
    /// </summary>
    /// <remarks>
    /// A reserve may flee as it arrives (<see cref="ReserveFleesOnArrival"/>): it's passed over, its slot left as it was until the next
    /// round, its small portrait marked, and the next turn's change holds the battle on "Enemy reinforcements flee".
    /// </remarks>
    internal void SpawnReserves()
    {
        if (InPlay <= PartySize || !ReserveWaits)
            return;
        _reinforcementsFled = false;
        for (var slot = PartySize; slot < InPlay && ReserveWaits; slot++)
        {
            var entity = Enemies[NextReserve];
            if (_slots[slot] is { } old)
            {
                if (!old.Sheet.IsDead && !old.Gone)
                    continue;
                // EnemyAI.ReserveFleesOnArrival: it doesn't come, its slot is left as it is, and the battle will hold on its line.
                if (Game.Plugins.TryGet<EntityRecord>(entity) is { } record && ReserveFleesOnArrival(record))
                {
                    NextReserve++;
                    _fled.Add(entity);
                    Gui.MarkReserveFled(entity);
                    _reinforcementsFled = true;
                    continue;
                }
                if (!LeaderGone && slot == LeaderSlot)
                    LeaderGone = true;
            }
            NextReserve++;
            // Unlike the enemies on the field at the start, a bystander or an entity with no sheet isn't checked for here: the base
            // game's lists hold none, so only a mod's could bring one in as a reserve, and 1.0's SpawnReserves wasn't read for it.
            if (RecruitEnemy(entity) is not var (sheet, spare, seeks))
                continue;
            var look = sheet.Record.Body ?? Visuals.NoBody;
            var (cell, direction) = ChooseSpawn(Footprint(look), slot - PartySize, look);
            var newcomer = Make(slot, sheet, hostile: true, party: false, cell, direction);
            GiveAi(newcomer, spare);
            Deeds.Taken(slot);
            newcomer.Ai?.Mind.Joins(_turnsTaken);
            newcomer.Seeks = seeks;
            newcomer.Flags |= CombatantFlags.Newcomer;
            newcomer.Joining = true;
            // Combat.CreateBody: its radius, its field and its portrait.
            newcomer.UpdateRadius(this);
            newcomer.PlaceField(this);
            Gui.Assign(entity, slot, enemy: true);
        }
    }

    /// <summary>
    /// Where the next reserves will stand, as far as the battle knows without drawing a number or changing anything: the spawn of set 0
    /// of each slot <see cref="SpawnReserves"/> would fill (empty, or its combatant dead or gone), in order, as many as there are reserves
    /// to come, with the cell's point on the floor the spawn names (the enemies' side, the party's in an ambush, as <see cref="Spawn"/>
    /// names it). For the camera's opening (docs/systems/battle-camera.md, section 11): <see cref="ChooseSpawn"/>'s fallback to another
    /// set where the point is taken, and a reserve fleeing as it arrives, aren't foreseen. Empty with none to come.
    /// </summary>
    public IReadOnlyList<(string Name, Vector3 At)> ReserveSpawns()
    {
        var list = new List<(string, Vector3)>();
        if (InPlay <= PartySize || !ReserveWaits)
            return list;
        var left = Math.Min(Enemies.Count, MaxEnemies) - NextReserve;
        for (var slot = PartySize; slot < InPlay && list.Count < left; slot++)
        {
            if (_slots[slot] is { } old && !old.Sheet.IsDead && !old.Gone)
                continue;
            var name = SpawnPoint(Approach.Ambush, Spawns.Reserves[0], slot - PartySize);
            if (Arena.Point(name) is not { } point)
                continue;
            var cell = CellOf(point);
            list.Add((name, Origin + new Vector3(cell.X, point.Position.Y, cell.Y)));
        }
        return list;
    }

    /// <summary>
    /// Where a reserve comes in (<c>Combat.ChooseSpawn</c>, <c>0x8005D748</c>, through <c>Combat.SpawnPosition</c>, one draw for its
    /// direction): its slot's letter of the reserves' set (<see cref="SpawnRules.Reserves"/>, 1.0's 0), on the enemies' side (the party's in an
    /// ambush); if that's taken on the grid or a body stands too near (<c>0x8005D474</c>: within its radius and the newcomer's), the first
    /// free and clear of each of the reserves' sets in turn (1.0's 0–4), its side's letters a–d first, then the other side's
    /// (<c>0x8005D5B0</c>). The cell is the point's, truncated.
    /// </summary>
    /// <remarks>
    /// The original tries the <c>bad</c> letters first whatever the ambush, so its ambush's reserves come in beside the party; the
    /// port tries the enemies' own side first, the user's choice.
    /// </remarks>
    private (Vector2 Cell, int Direction) ChooseSpawn(int footprint, int letter, EntityBody look)
    {
        var (name, point, direction) = Spawn(party: false, reserve: true, letter, null, Game.Random.Combat);
        if (point is null)
            _problems.Add($"{Arena.Chunk.Id} has no spawn {name}, where the original stops (FindReferencePointName).");
        var cell = CellOf(point);
        var reach = look.Radius * look.Scale;
        if (!Grid.IsOccupied((int)cell.X, (int)cell.Y, footprint) && Clear(cell, reach))
            return (cell, direction);
        // The enemies' own side first: the party's word in an ambush, else theirs.
        var partyWord = Approach.Ambush;
        foreach (var set in Spawns.Reserves)
        {
            foreach (var good in (ReadOnlySpan<bool>)[partyWord, !partyWord])
            {
                for (var l = 0; l < OnField; l++)
                {
                    if (Arena.Point(SpawnPoint(good, set, l)) is not { } at)
                        continue;
                    var p = new Vector2(at.Position.X, at.Position.Z);
                    if (!Grid.IsOccupied(ArenaGrid.CellOf(p.X), ArenaGrid.CellOf(p.Y), footprint) && Clear(p, reach))
                        return (CellOf(at), direction);
                }
            }
        }
        return (cell, direction);

        bool Clear(Vector2 at, float radius) => Combatants.All(c =>
            c.Freed || Vector2.Distance(new Vector2(c.Body.Sphere.Position.X - Origin.X, c.Body.Sphere.Position.Z - Origin.Z), at) > c.Body.ScaledRadius + radius);
    }
}
