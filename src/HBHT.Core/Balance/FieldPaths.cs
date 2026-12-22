using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins.Records;

namespace HBHT.Core.Balance;

/// <summary>
/// Real ways over a battle's grid from where a combatant stands or stood: every cell it could walk to, by the shortest way round what's
/// taken, and what it could strike or cast at from there. The original's path finder is a greedy step that a pocket stops
/// (<see cref="ArenaGrid.FindPath"/>); this one searches. It only reads the battle: it goes by cells, not bodies, so a way over free cells
/// may still be too tight for the body, and a body may be stopped short.
/// </summary>
internal sealed class FieldPaths
{
    private const int Side = ArenaGrid.Side;

    private static readonly float Diagonal = MathF.Sqrt(2);

    private readonly Battle _battle;
    private readonly Combatant _walker;
    private readonly Vector2 _at;
    private readonly bool[] _blocked = new bool[Side * Side];
    private readonly float[] _cost = new float[Side * Side];
    private readonly int[] _from = new int[Side * Side];
    private readonly List<int> _reached = [];

    /// <param name="start">Where it walks from, in the arena's cells.</param>
    /// <param name="radius">How far from the start its field lets it, or null for anywhere.</param>
    /// <param name="avoid">Cells it isn't to use, as its body stuck there.</param>
    public FieldPaths(Battle battle, Combatant walker, Vector2 start, float? radius, IReadOnlySet<int>? avoid = null)
    {
        (_battle, _walker, _at) = (battle, walker, start);
        var grid = battle.Grid;
        Array.Fill(_cost, float.PositiveInfinity);
        for (var x = 0; x < grid.Width; x++)
        {
            for (var z = 0; z < grid.Depth; z++)
                _blocked[x * Side + z] = (grid[x, z] & ArenaGrid.Taken) != 0;
        }
        // Its own footprint, where it stands now and where it started, isn't in its way; the other bodies are.
        Mark(walker.Cell, walker.Footprint, false);
        Mark(start, walker.Footprint, false);
        foreach (var other in battle.Combatants)
        {
            if (other != walker && !other.Sheet.IsDead && !other.Gone && !other.Freed)
                Mark(other.Cell, other.Footprint, true);
        }
        foreach (var cell in avoid ?? (IReadOnlySet<int>)new HashSet<int>())
            _blocked[cell] = true;
        var (sx, sz) = (ArenaGrid.CellOf(start.X), ArenaGrid.CellOf(start.Y));
        Start = (sx, sz);
        if (!grid.Inside(sx, sz))
            return;
        Flood(sx * Side + sz, start, radius);
    }

    public (int X, int Z) Start { get; }

    /// <summary>The cells it can get to, the nearest first.</summary>
    public IEnumerable<(int X, int Z, float Cost)> Reached => _reached.Select(i => (i / Side, i % Side, _cost[i]));

    /// <summary>The cells from the start to a cell reached, the start left out.</summary>
    public List<(int X, int Z)> WayTo(int x, int z)
    {
        var way = new List<(int X, int Z)>();
        for (var i = x * Side + z; i >= 0 && (i / Side, i % Side) != Start; i = _from[i])
            way.Add((i / Side, i % Side));
        way.Reverse();
        return way;
    }

    public static int Index(int x, int z) => x * Side + z;

    private void Mark(Vector2 at, int footprint, bool taken)
    {
        var (x, z) = (ArenaGrid.CellOf(at.X), ArenaGrid.CellOf(at.Y));
        for (var i = x; i < x + footprint; i++)
        {
            for (var j = z; j < z + footprint; j++)
            {
                if (_battle.Grid.Inside(i, j))
                    _blocked[i * Side + j] = taken;
            }
        }
    }

    private bool Free(int x, int z)
    {
        for (var i = x; i < x + _walker.Footprint; i++)
        {
            for (var j = z; j < z + _walker.Footprint; j++)
            {
                if (!_battle.Grid.Inside(i, j) || _blocked[i * Side + j])
                    return false;
            }
        }
        return true;
    }

    private void Flood(int start, Vector2 centre, float? radius)
    {
        var queue = new PriorityQueue<int, (float, int)>();
        var done = new bool[Side * Side];
        _cost[start] = 0;
        _from[start] = -1;
        queue.Enqueue(start, (0, start));
        while (queue.TryDequeue(out var at, out _))
        {
            if (done[at])
                continue;
            done[at] = true;
            _reached.Add(at);
            var (x, z) = (at / Side, at % Side);
            foreach (var (dx, dz) in ArenaGrid.Steps)
            {
                var (nx, nz) = (x + dx, z + dz);
                if (!Free(nx, nz) || !_battle.Grid.IsGentle(x, z, nx, nz))
                    continue;
                var diagonal = dx != 0 && dz != 0;
                // A corner isn't cut: the body is as wide as its cell.
                if (diagonal && (!Free(x + dx, z) || !Free(x, z + dz)))
                    continue;
                if (radius is { } r && Vector2.Distance(centre, new Vector2(nx, nz)) > r)
                    continue;
                var next = nx * Side + nz;
                var cost = _cost[at] + (diagonal ? Diagonal : 1);
                if (cost >= _cost[next])
                    continue;
                _cost[next] = cost;
                _from[next] = at;
                queue.Enqueue(next, (cost, next));
            }
        }
    }

    /// <summary>
    /// Whether the walker could attack <paramref name="t"/> from a cell with what it holds, as <see cref="Battle.CanAttack(Combatant, Combatant)"/>
    /// has it where a body stands: in reach, or for a ranged weapon in range with no opponent in reach, and in sight.
    /// </summary>
    /// <param name="margin">How much nearer than its reach it's to be, as its body may stop a little off the cell.</param>
    public bool CouldAttack(int x, int z, Combatant t, float margin = 0)
    {
        var c = _walker;
        if (c.Sheet.Equipment.Weapon?.Item.Weapon is not { } weapon || t.Sheet.Record.Combat?.Untargetable == true)
            return false;
        // Where it stands it's off its cell's middle, which reach is fine enough to tell.
        var standing = (x, z) == Start;
        var from = standing ? _at : new Vector2(x, z);
        var field = _battle.Rules.Field;
        switch (c.Action)
        {
            case CombatAction.Melee when Vector2.Distance(from, t.Cell) > Reach(c, t) - margin:
                return false;
            case CombatAction.Ranged:
                var distance = (int)Vector2.Distance(from, t.Cell);
                if (distance <= field.ShootBeyond || distance > weapon.Range
                    || Opponents(_battle, c).Any(o => Vector2.Distance(from, o.Cell) <= Reach(c, o)))
                    return false;
                break;
            case CombatAction.MeleeOrRanged when (int)Vector2.Distance(from, t.Cell) > weapon.Range:
                return false;
            case CombatAction.None or CombatAction.Flask:
                return false;
        }
        var grid = _battle.Grid;
        if (grid.WalkClear(x, z, ArenaGrid.CellOf(t.Cell.X), ArenaGrid.CellOf(t.Cell.Y)))
            return true;
        var stands = c.Body.Sphere.Position;
        var head = standing ? stands with { Y = stands.Y - c.Body.ScaledRadius + c.Tall }
            : _battle.Origin + new Vector3(x, (grid[x, z] & ~ArenaGrid.Taken) / 2f + c.Tall, z);
        var at = t.Body.Sphere.Position;
        return _battle.HasSight(head, at with { Y = at.Y - t.Body.ScaledRadius + t.Tall }, c.Slot, t.Slot);
    }

    /// <summary>How near two bodies' centres are in each other's reach (<see cref="Combatant.IsWithinReach"/>), which reads no body.</summary>
    private float Reach(Combatant a, Combatant b) =>
        Math.Max(a.Body.ScaledRadius, a.Body.Sphere.Radius) + Math.Max(b.Body.ScaledRadius, b.Body.Sphere.Radius) + _battle.Rules.Field.Reach;

    /// <summary>
    /// Whether the walker, one the AI plays, could have struck or cast from anywhere it could walk to: whether a turn that came to nothing
    /// needn't have.
    /// </summary>
    public bool CouldAct()
    {
        var c = _walker;
        var opponents = Opponents(_battle, c).ToList();
        if (_reached.Any(i => opponents.Any(t => CouldAttack(i / Side, i % Side, t))))
            return true;
        if (c.Ai is not { } ai)
            return false;
        var everyone = _battle.Combatants.ToList();
        for (var slot = 0; slot < EnemyAI.ActionSlots; slot++)
        {
            if (ai.Slots[slot] is null || c.SpellOf(Battle.SlotChoice(slot), _battle.Game.Rules.Magic) is not { } source
                || source.Spell.Targeting is { Placed: true } or { Blast: true })
                continue;
            // From where it stands, then the far cells, whose reach is the most different.
            var targets = everyone.Where(t => Magic.SpellValues.Value(_battle.Game.Rules.Magic, source.Spell, c, [t], everyone, _battle.PartOfDay) > 0).ToList();
            if (_reached.Where((_, n) => n % 7 == 0).Any(i => targets.Any(t =>
                    _battle.CanCast(c, source, t, new Vector2(i / Side, i % Side), new Vector2(i / Side, i % Side)))))
                return true;
        }
        return false;
    }

    /// <summary>Those on the other side a combatant could act against.</summary>
    public static IEnumerable<Combatant> Opponents(Battle battle, Combatant c) =>
        battle.Combatants.Where(o => o.Hostile != c.Hostile && !o.Sheet.IsDead && !o.Gone && !o.Freed);
}
