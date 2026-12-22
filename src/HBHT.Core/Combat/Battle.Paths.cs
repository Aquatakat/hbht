using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>Whose rules the AI plays by, the enemies' and Sholeh's: the original's, or the port's own (docs/systems/combat-paths.md).</summary>
public enum BattleAi
{
    Original,
    Enhanced,
}

// The enhanced AI's walks: over the arena's real floor and round real bodies (ArenaPaths), in place of the grid's (EnemyAI.Act and
// WalkPath). Where it goes is still its style's choice. docs/systems/combat-paths.md.
public sealed partial class Battle
{
    /// <summary>
    /// How the AI plays, which the Battle AI setting gives. Read as each of the AI's turns begins, so one changed in a battle takes effect
    /// at the next, and a walk that has begun ends as it began.
    /// </summary>
    public BattleAi AiMode { get; set; }

    /// <summary>
    /// The ticks an enhanced walk goes without coming nearer its next point before it's given up, over the original's 30: a slow gait
    /// stands still that long between steps, and nothing but a body that moved in the way should ever stop it.
    /// </summary>
    private const int EnhancedGiveUpTicks = 60;

    /// <summary>The ticks the original's walks do (<c>Body.StepTowardGoal</c>).</summary>
    private const int OriginalGiveUpTicks = 30;

    /// <summary>How far inside its field a leg ends, so the field's edge never holds the body from it.</summary>
    private const float FieldRoom = 0.15f;

    /// <summary>How far inside its reach of a target a walk to it ends.</summary>
    private const float ReachRoom = 0.3f;

    /// <summary>A walk shorter than this isn't one, and a longer one isn't where it must first turn round, which takes it as much room.</summary>
    private const float LeastWalk = 0.5f, LeastAway = 1;

    /// <summary>How near its way's points a body comes before it runs on to the next, and to the last before it stops.</summary>
    private const float PassWithin = 0.35f, StopWithin = 0.2f;

    /// <summary>The way ahead a body first runs to when it must turn round to set off, so it has room to.</summary>
    private const float TurningRoom = 1.2f;

    private ArenaPaths? _paths;

    /// <summary>The arena's path finder, made as it's first asked for.</summary>
    internal ArenaPaths Paths => _paths ??= new ArenaPaths(ArenaFloor.For(World, Origin, ChunkKey.Of(Arena.Chunk)));

    /// <summary>Whether the walk going on is an enhanced one, which no stuck timer cuts short: only its body's giving up does.</summary>
    private bool _onWay;

    /// <summary>Has a body walk as the enhanced AI's do or as the original's, the walk that's beginning.</summary>
    private void SetWalk(Body body, bool onWay)
    {
        _onWay = body.KeepsToPath = onWay;
        body.GiveUpTicks = onWay ? EnhancedGiveUpTicks : OriginalGiveUpTicks;
        body.WalksPath = false;
    }

    /// <summary>
    /// A combatant as the path finder has it: where its body is, and round everyone else on the field, one
    /// still running out its last step or stepping back from a blow where that takes it, and a friend not yet where it means to be there too.
    /// </summary>
    /// <param name="cost">What the ground costs it beyond its length (<see cref="Walker.Cost"/>).</param>
    internal Walker WalkerFor(Combatant c, Func<Vector2, float>? cost = null)
    {
        var bodies = new List<Standing>();
        foreach (var other in _fading.Concat(Combatants.Where(b => !b.Freed)))
        {
            if (other == c)
                continue;
            var at = Local(other.Body.Sphere.Position);
            bodies.Add(new Standing(at, other.Body.ScaledRadius));
            // Its last step's, or the way back from its blow's lunge.
            if (other.Body.EntryRequest != Body.Idle && other.Actor is { RootLeft: > 0.05f or < -0.05f } actor)
            {
                var on = other.Body.Heading * (actor.RootLeft * other.Body.Scale);
                bodies.Add(new Standing(at + on / 2, other.Body.ScaledRadius));
                bodies.Add(new Standing(at + on, other.Body.ScaledRadius));
            }
            if (!other.Freed && Vector2.Distance(at, other.Cell) > ArenaFloor.Step)
                bodies.Add(new Standing(other.Cell, other.Body.ScaledRadius));
        }
        return new Walker(Local(c.Body.Sphere.Position), c.Body.Sphere.Radius, c.Body.ScaledRadius, bodies, cost);
    }

    /// <summary>
    /// The enhanced AI's turn once it has chosen where to go, in place of <see cref="Act"/> and <see cref="WalkPath"/>: it runs as far
    /// along the way there as its field lets it, and acts from where that ends; or with nowhere to go, acts where it stands.
    /// </summary>
    private void WalkOrAct(EnemyAI ai, int x, int z)
    {
        var c = ai.Combatant;
        if (WayFor(ai, x, z) is { } way && Leg(c, way) is { Points.Count: > 1 } leg
            && leg.Length >= (SetsOffAway(c, leg) ? LeastAway : LeastWalk))
            StartWay(c, leg);
        else if (ai.IsFleeing)
            FleeAdvance(ai);
        else
            Execute(ai);
    }

    /// <summary>
    /// The way to what the AI chose: to within reach of an opponent, near the side it chose if it chose one, or to a place. Null where it
    /// can't or needn't walk, and for a flight in an arena whose flee point is off the rules' grid (1.0's 12 and 13), where the original's
    /// leaves at once and so does this.
    /// </summary>
    private Way? WayFor(EnemyAI ai, int x, int z)
    {
        var c = ai.Combatant;
        if (c.Freed || c.Radius == 0 || Gait(c) is null)
            return null;
        var goal = new Vector2(x, z);
        if (ai.IsFleeing)
            return Grid.Inside(x, z) ? Paths.To(WalkerFor(c), goal) : null;
        // Its style found no one and nowhere (RunStyle's (0, 0)), which the original walks at.
        if (ai.Target < 0 && c.Seeks is null)
            return null;
        // Whoever stands at the goal, or whom it means to strike from there.
        var target = Combatants.FirstOrDefault(t => t.Hostile != c.Hostile && !t.Freed && !t.Sheet.IsDead && Cell8(t) == (x, z));
        var side = target is null ? goal : (Vector2?)null;
        if (target is null && ai.Target >= 0 && _slots[ai.Target] is { Freed: false } t && t.Hostile != c.Hostile
            && Vector2.Distance(goal, t.Cell) <= c.Reach(t, _rules) + 1)
            target = t;
        return target is null
            ? Paths.To(WalkerFor(c), goal)
            : Paths.ToReach(WalkerFor(c), Local(target.Body.Sphere.Position), c.Reach(target, _rules) - ReachRoom, side);
    }

    /// <summary>
    /// A turn's leg of a way: as far as the combatant's field about where its turn began holds it, a sphere as its body's is
    /// (<see cref="Movement.Body.KeepInField"/>), and to an aura's edge unless it's within one (<see cref="SmoothPathRoundAuras"/>).
    /// </summary>
    internal Way Leg(Combatant c, Way way)
    {
        var (centre, radius) = c.Body.Field is var (at, r) ? (Local(at), r) : (c.TurnStart, c.Radius);
        var leg = way.Within(centre, radius - FieldRoom);
        // Up or down a slope the sphere reaches less far across.
        var rise = HeightAt(leg.End) - HeightAt(centre);
        if (rise != 0 && MathF.Abs(rise) < radius)
            leg = way.Within(centre, MathF.Sqrt(radius * radius - rise * rise) - FieldRoom);
        if (c.Radius == 1)
            return leg;
        foreach (var bearer in Combatants)
        {
            if (AuraOf(bearer) is { } aura)
                leg = leg.Outside(bearer.Cell, aura.Radius);
        }
        return leg;
    }

    /// <summary>The floor's height at a place, or 0 with none.</summary>
    private float HeightAt(Vector2 at) =>
        Paths.Floor.Nearest(at) is >= 0 and var point && Paths.Floor[point].Height is var height && !float.IsNaN(height) ? height : 0;

    /// <summary>
    /// Sends a combatant along a leg: its body runs through its points, and it stands at its end at once, on the grid too, as the
    /// original's walks have it (<see cref="StartWalkTo"/>). State 5.
    /// </summary>
    private void StartWay(Combatant c, Way leg)
    {
        var body = c.Body;
        var points = leg.Points;
        StartWalk(c);
        SetWalk(body, onWay: true);
        SetOff(c);
        var last = points[^1] - points[^2];
        c.Facing = SafeNormalize.Of(last, c.Facing);
        c.Direction = ArenaGrid.DirectionTo(0, 0, (int)MathF.Round(c.Facing.X * 8), (int)MathF.Round(c.Facing.Y * 8));
        c.Flags = Vector2.Distance(c.TurnStart, leg.End) >= 3 ? c.Flags | CombatantFlags.Moved : c.Flags & ~CombatantFlags.Moved;
        // Facing away, it turns in its own width, and a first point nearer than that could never be come up to.
        var away = SetsOffAway(c, leg);
        for (var i = 1; i < points.Count; i++)
        {
            var end = i == points.Count - 1;
            if (!end && away && Vector2.Distance(points[0], points[i]) < TurningRoom)
                continue;
            body.Queue(new Vector2(Origin.X + points[i].X, Origin.Z + points[i].Y), end ? StopWithin : PassWithin);
        }
        var (x, z) = Cell8(c);
        Grid.Vacate(x, z, c.Footprint);
        c.Cell = leg.End;
        (x, z) = Cell8(c);
        Grid.Occupy(x, z, c.Footprint);
    }

    /// <summary>Whether a leg sets off well away from where its walker faces, by 60° or more.</summary>
    private static bool SetsOffAway(Combatant c, Way leg) =>
        Vector2.Dot(c.Body.Heading, SafeNormalize.Of(leg.Points[1] - leg.Points[0], c.Body.Heading)) < 0.5f;

    /// <summary>
    /// Readies a body to run: one in the middle of a fidget, which has no way out to a run until it has played, stands at once, as
    /// the original's would only after its walk was given up; and one whose actor has no run walks.
    /// </summary>
    private static void SetOff(Combatant c)
    {
        var gait = Gait(c);
        c.Body.WalksPath = gait == Body.Walk;
        if (c.Actor is not { } actor || gait is not { } request || Asks(actor, actor.Machine.State, request))
            return;
        actor.Restart();
        c.Body.Restarted();
    }

    /// <summary>What a combatant's actor is asked for to go somewhere: its run, or its walk where it has none, or null where it has neither.</summary>
    private static int? Gait(Combatant c)
    {
        if (c.Actor is not { } actor)
            return Body.Run;
        var idle = actor.Machine.Actor.InitialState;
        return Asks(actor, idle, Body.Run) ? Body.Run : Asks(actor, idle, Body.Walk) ? Body.Walk : null;
    }

    private static bool Asks(ActorMotion actor, int state, int request) =>
        actor.Machine.Actor.StateAt(state)?.Branches.Any(b => b.Number == request && b.State != state) == true;
}
