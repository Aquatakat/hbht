using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// Enemies who flee under Start Early (docs/systems/combat.md, "Start Early"): a fled portrait keeps its orange frame whatever tick the
/// slot's present body is drawn from, and a body that has left the battle fades out of the drawing, never popping out of it.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>
    /// The rats' fight routed: the morale of each rat on the field at the start at nothing and a check due each tick, so they flee as
    /// their turns come and the reserves, who keep their own, take their slots.
    /// </summary>
    private Run Routed(Action<Run> player, Action<Run> each)
    {
        HashSet<Combatant>? first = null;
        return Play(host => Plain(Set, host), CombatTurns.StartEarly, player, begun: run => run.Each = r =>
        {
            first ??= [.. r.Battle.Combatants.Where(c => c.Hostile)];
            foreach (var c in first.Where(c => c.Ai is not null))
            {
                c.Morale = 0;
                c.MoraleCheckDue = true;
            }
            each(r);
        });
    }

    [Fact]
    public void AFledPortraitKeepsItsOrangeFrameToTheBattlesEndReservesInItsSlotAndAll()
    {
        // The user's goblin scouts (Nov 26, notes 7084 and 7332): a fled scout's portrait, moved to a reserve's small frame, lost its
        // orange while the reserve that took its slot was drawn from a later tick than the screen's.
        var fled = new HashSet<int>();
        var lost = new List<string>();
        var (tick, reserveTook, apart) = (0, false, 0);
        Routed(Attacking, r =>
        {
            tick++;
            var g = r.Drawing.Frame.Gui;
            foreach (var p in g.Portraits)
            {
                // A fled one's portrait, out of play where it's drawn (the battle's own screen, run ahead, has it fled for good).
                if (p.Party || p.InPlay || !r.Battle.Gui.Portraits[p.Index].Fled)
                    continue;
                var at = -1;
                for (var i = 0; i < g.Frames.Count; i++)
                {
                    if (g.Frames[i].Sprite.X == p.X - 1 && g.Frames[i].Sprite.Y == p.Y - 1)
                        at = i;
                }
                if (at < 0)
                    continue;
                var orange = g.Frames[at].Sprite.Color == CombatGui.FledColor;
                if (orange)
                    fled.Add(p.Index);
                else if (fled.Contains(p.Index))
                    lost.Add($"tick {tick}: portrait {p.Index} at {p.X},{p.Y}, its frame {g.Frames[at].Sprite.Color}");
                if (p.Slot is { } slot && g.Portraits.Any(q => q.InPlay && q.Slot == slot) && fled.Contains(p.Index))
                {
                    reserveTook = true;
                    if (r.Battle.Slots[slot] is { } there && r.Drawing.Composer.DrawnTickOf(there) is { } t && t != r.Drawing.Composer.Slowest())
                        apart++;
                }
            }
        });
        TestContext.Current.TestOutputHelper?.WriteLine($"{fled.Count} fled portraits; a reserve took a fled one's slot: {reserveTook}, drawn from another tick than the screen's on {apart} ticks");
        Assert.NotEmpty(fled);
        Assert.True(apart > 0, "no reserve in a fled one's slot was drawn from another tick than the screen's");
        Assert.True(lost.Count == 0, string.Join("; ", lost.Take(10)));
    }

    [Fact]
    public void ABodyThatHasLeftTheBattleFadesOutOfTheDrawingAndNeverPops()
    {
        // The user's goblin scouts (Nov 26, note 8595): Brenna walked at a fleeing scout drawn 346 ticks behind the battle, which had let it
        // go; the bodies touching, the scout was brought on past its fade and vanished whole. Here each party member walks at the nearest
        // enemy drawn while it's fleeing or gone from the battle, then attacks: each walker set down near its prey as its turn opens.
        var popped = new List<string>();
        var shown = new Dictionary<Combatant, byte>();
        var tick = 0;
        var fledAway = new HashSet<Combatant>();
        Run? routed = null;
        void Walk(Run run)
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            if (run.Acting.Turn != battle.Current)
            {
                run.Acting = (battle.Current, false);
                run.TurnTicks = 0;
            }
            if (battle.State == CombatState.Turn && run.TurnTicks < 602 && battle.Current is { } me
                && run.Drawing.Frame.Bodies.Where(b => b.Combatant.Hostile && !b.Combatant.Sheet.IsDead && (b.Combatant.Freed || b.Combatant.Gone))
                    .OrderBy(b => Vector3.Distance(b.Centre, me.Body.Sphere.Position)).FirstOrDefault() is { Combatant: not null } prey)
            {
                run.TurnTicks++;
                // The flee points are far from where the rats meet the party: the turn opens with its walker set down 3 short of the
                // drawn body, the rest of the way walked.
                if (run.TurnTicks == 1 && Vector3.Distance(prey.Centre, me.Body.Sphere.Position) > 4)
                {
                    var away = me.Body.Sphere.Position - prey.Centre;
                    away.Y = 0;
                    var to3 = prey.Centre + Vector3.Normalize(away) * 3;
                    var placed = new Vector3(to3.X, me.Body.Sphere.Position.Y, to3.Z);
                    me.Body.Sphere.Position = placed;
                    if (me.Body.Field is { } field)
                        me.Body.Field = (placed, field.Radius);
                }
                var to = new Vector2(prey.Centre.X - me.Body.Sphere.Position.X, prey.Centre.Z - me.Body.Sphere.Position.Z);
                if (to.Length() > 0.5f && run.TurnTicks <= 600)
                {
                    run.Input = Steering(run, _ => to);
                }
                return;
            }
            Attacking(run);
        }
        // A leave drawn in full: from the first tick it's drawn freed to the first it isn't drawn, the fade's length (the user's
        // goblin scout of Nov 29, note 6005, walked into as it faded, was brought on past its leave and gone in 94).
        var leftAt = new Dictionary<Combatant, int>();
        var cut = new List<string>();
        routed = Routed(Walk, r =>
        {
            tick++;
            var bodies = r.Drawing.Frame.Bodies;
            foreach (var (c, alpha) in shown)
            {
                if (alpha == 255 && !bodies.Any(b => b.Combatant == c))
                    popped.Add($"tick {tick}: {c.Sheet.Name} in slot {c.Slot}");
                if (!bodies.Any(b => b.Combatant == c) && leftAt.Remove(c, out var from) && tick - from != Battle.FadeTicks)
                    cut.Add($"{c.Sheet.Name} in slot {c.Slot}: drawn {tick - from} ticks from its leave to gone");
            }
            foreach (var b in bodies)
            {
                if ((b.Standing & BodyState.Freed) == 0)
                    continue;
                leftAt.TryAdd(b.Combatant, tick);
                // A party member walked up against it as it faded.
                if (!b.Combatant.Sheet.IsDead && bodies.Any(o => o.Combatant.Party && (o.Standing & BodyState.Freed) == 0
                        && Vector3.Distance(o.Centre, b.Centre) < o.Combatant.Body.Sphere.Radius + b.Combatant.Body.Sphere.Radius))
                    fledAway.Add(b.Combatant);
            }
            shown.Clear();
            foreach (var b in bodies)
                shown[b.Combatant] = b.Alpha;
        });
        var composer = routed.Drawing.Composer;
        TestContext.Current.TestOutputHelper?.WriteLine($"{fledAway.Count} fleeing bodies walked up against; {composer.Resolved} bodies brought on by the last word, " +
            $"{composer.Departed} faded where drawn, over {routed.Watch!.FadedInPlace} drawn ticks");
        Assert.True(popped.Count == 0, string.Join("; ", popped.Take(10)));
        // One a jump carried past its leaving fades where it was drawn, and the host keeps its view till it has (the watch checks each
        // drawn tick): handed its going as the jump landed, the runtime freed the view, and the body went whole (the user's bear, Dec 4).
        Assert.True(routed.Watch!.FadedInPlace > 0, "no body faded where it was last drawn");
        Assert.True(fledAway.Count > 0, "no party member walked up against a fleeing body");
        Assert.True(cut.Count == 0, string.Join("; ", cut.Take(10)));
    }

    [Fact]
    public void ABodyDrawnFallingPlaysItsFallAndItsFadeThoughAWalkerClosesOnIt()
    {
        // The user's bear (Dec 4, tape 2026-12-04_195247 at 7350): Brenna killed it, and Abrecan's turn opened while its fall, some 380
        // ticks, still drew 144 behind the battle. He walked at the body, held off it while the battle had it, and through where it lay
        // once the battle had let it go; the last word then brought the body on past its leaving, 24 ticks short of its fall's end, and it
        // was gone. Here three bears, each at its last hit point, so the first blow fells it; each party member walks at the nearest
        // enemy drawn dead, set down 3 short of it as the turn opens, then attacks.
        var bear = RecordId.Hex(RecordTypes.Entity, 0x0268);
        void Walk(Run run)
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            if (run.Acting.Turn != battle.Current)
            {
                run.Acting = (battle.Current, false);
                run.TurnTicks = 0;
            }
            if (battle.State == CombatState.Turn && run.TurnTicks < 602 && battle.Current is { } me
                && run.Drawing.Frame.Bodies.Where(b => b.Combatant.Hostile && (b.Standing & BodyState.Dead) != 0 && !run.Drawing.Composer.Departing(b.Combatant))
                    .OrderBy(b => Vector3.Distance(b.Centre, me.Body.Sphere.Position)).FirstOrDefault() is { Combatant: not null } prey)
            {
                run.TurnTicks++;
                if (run.TurnTicks == 1 && Vector3.Distance(prey.Centre, me.Body.Sphere.Position) > 4)
                {
                    var away = me.Body.Sphere.Position - prey.Centre;
                    away.Y = 0;
                    var to3 = prey.Centre + Vector3.Normalize(away) * 3;
                    var placed = new Vector3(to3.X, me.Body.Sphere.Position.Y, to3.Z);
                    me.Body.Sphere.Position = placed;
                    if (me.Body.Field is { } field)
                        me.Body.Field = (placed, field.Radius);
                }
                var to = new Vector2(prey.Centre.X - me.Body.Sphere.Position.X, prey.Centre.Z - me.Body.Sphere.Position.Z);
                if (to.Length() > 0.5f && run.TurnTicks <= 600)
                    run.Input = Steering(run, _ => to);
                return;
            }
            // None drawn dead: toward the nearest enemy for 40 ticks, as Walking goes, and the attack.
            if (battle.State == CombatState.Turn && run.TurnTicks < 42)
            {
                if (++run.TurnTicks <= 40)
                    run.Input = Steering(run, NearestEnemyWay);
                return;
            }
            Attacking(run);
        }
        // Each body drawn dead and whole, its fall playing or over: the tick it was drawn from, and its pose.
        var falling = new Dictionary<Combatant, (int Tick, int State, int Clock)>();
        var leftAt = new Dictionary<Combatant, int>();
        var (stopped, cut) = (new List<string>(), new List<string>());
        var (tick, walkedInto, fell) = (0, 0, new HashSet<Combatant>());
        var run = Play(host =>
        {
            var built = Plain(Set, host, enemies: [new PartyEnemy(bear, 3, 3)]);
            foreach (var c in built.Battle.Combatants.Where(c => c.Hostile))
                c.Sheet.TakeDamage(c.Sheet.Hp - 1);
            return built;
        }, CombatTurns.StartEarly, Walk, begun: run => run.Each = r =>
        {
            tick++;
            var composer = r.Drawing.Composer;
            var bodies = r.Drawing.Frame.Bodies;
            // A body drawn dead and whole is drawn on from its own timeline, a tick at a time, till the battle's freeing of it is drawn:
            // never held where it was (BattleComposer.Departing), its fall stopped.
            foreach (var (c, was) in falling)
            {
                var now = bodies.FirstOrDefault(b => b.Combatant == c);
                if (now.Combatant is null || composer.Departing(c) || composer.DrawnTickOf(c) != was.Tick + 1)
                    stopped.Add($"tick {tick}: {c.Sheet.Name} in slot {c.Slot}, drawn from {was.Tick} in state {was.State} at {was.Clock}, is " +
                        (now.Combatant is null ? "gone" : composer.Departing(c) ? $"held there at alpha {now.Alpha}" : $"drawn from {composer.DrawnTickOf(c)}"));
            }
            falling.Clear();
            foreach (var (c, from) in leftAt.ToList())
            {
                if (!bodies.Any(b => b.Combatant == c) && leftAt.Remove(c) && tick - from != Battle.FadeTicks)
                    cut.Add($"{c.Sheet.Name} in slot {c.Slot}: drawn {tick - from} ticks from its leave to gone");
            }
            foreach (var b in bodies)
            {
                if ((b.Standing & BodyState.Dead) == 0)
                    continue;
                if ((b.Standing & BodyState.Freed) != 0)
                {
                    leftAt.TryAdd(b.Combatant, tick);
                    continue;
                }
                if (composer.DrawnTickOf(b.Combatant) is not { } t)
                    continue;
                falling[b.Combatant] = (t, b.ActorState, b.ActorClock);
                fell.Add(b.Combatant);
                // A party member drawn from another tick, into it.
                if (bodies.Any(o => o.Combatant.Party && composer.DrawnTickOf(o.Combatant) is { } other && other != t
                        && Vector3.Distance(o.Centre, b.Centre) < o.Combatant.Body.Sphere.Radius + b.Combatant.Body.Sphere.Radius - BattleComposer.Slack))
                    walkedInto++;
            }
        });
        TestContext.Current.TestOutputHelper?.WriteLine($"{fell.Count} bodies drawn falling, a party member drawn into one on {walkedInto} ticks; " +
            $"{run.Drawing.Composer.Resolved} bodies brought on by the last word, {run.Drawing.Composer.Departed} faded where drawn");
        Assert.True(stopped.Count == 0, string.Join("; ", stopped.Take(10)));
        Assert.True(cut.Count == 0, string.Join("; ", cut.Take(10)));
        Assert.True(walkedInto > 0, "no party member walked into a body drawn falling");
    }
}
