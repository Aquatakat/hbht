using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The scripted fights the camera's tests play (docs/systems/battle-camera.md, section 15): the wolves', the bandits' and the rats',
/// by the dwelling player and the splitting one, and the players who circle and pause in their turns.
/// </summary>
public sealed partial class StartEarlyTests
{
    /// <summary>The five scripted fights (<see cref="ChurnPlay"/>).</summary>
    private static readonly string[] ScriptedFights = ["wolves", "bandits", "rats", "wolves split", "bandits split"];

    /// <summary>The user's fight of Nov 22: four Wolves against story save A's party in arena 3, under Start Early.</summary>
    private Run Wolves(Action<Run> player, Action<Run>? begun = null)
    {
        PartyEnemy Wolf() => new(RecordId.Hex(RecordTypes.Entity, 0x0279), 1, 1);
        return Play(host => InArena(Set, 3, [Wolf(), Wolf(), Wolf(), Wolf()], host), CombatTurns.StartEarly, player, begun: begun);
    }

    /// <summary>The user's fight (Human Bandits and their Boss in arena 3, four on the field and four reserves) under Start Early.</summary>
    private Run Bandits(Action<Run> player, Action<Run>? begun = null)
    {
        PartyEnemy Bandit() => new(RecordId.Hex(RecordTypes.Entity, 0x021B), 1, 1);
        var boss = new PartyEnemy(RecordId.Hex(RecordTypes.Entity, 0x021C), 1, 1);
        return Play(host => Plain(Set, host, [Bandit(), Bandit(), Bandit(), boss, Bandit(), Bandit(), Bandit(), Bandit()]), CombatTurns.StartEarly,
            player, begun: begun);
    }

    /// <summary>
    /// The player as they play: looks a moment as each turn opens, walks forward, stops, then attacks as <see cref="Attacking"/> does. So
    /// the camera's move onto each turn's shot, and its ride with a walker, are drawn before the turn is over.
    /// </summary>
    private static void Dwelling(Run run)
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
        if (battle.State == CombatState.Turn && run.TurnTicks < 150)
        {
            if (++run.TurnTicks is > 75 and <= 125)
                run.Input = Steering(run, NearestEnemyWay);
            return;
        }
        Attacking(run);
    }

    /// <summary>
    /// The player who splits the party as the user's wolves' fight was split (Alaron fighting one wolf alone 7 to 11 from the others):
    /// the first three party members to act walk off to the left, the right and back toward the lens (the stick is the camera's) for
    /// <paramref name="ticks"/> ticks of each of their first <paramref name="turns"/> turns, then attack as <see cref="Attacking"/>
    /// does; everyone else, and they after, play as <see cref="Dwelling"/>.
    /// </summary>
    private static Action<Run> Splitting(int turns = 2, int ticks = 240)
    {
        var walkers = new List<Combatant>();
        var counts = new Dictionary<Combatant, int>();
        Combatant? turnOf = null;
        var walked = 0;
        return run =>
        {
            var battle = run.Battle;
            if (battle.Current is { } c && c != turnOf)
            {
                turnOf = c;
                walked = 0;
                if (walkers.Count < Walkers() && !c.Hostile && !walkers.Contains(c))
                    walkers.Add(c);
                counts[c] = counts.GetValueOrDefault(c) + 1;
            }
            var side = turnOf is null ? -1 : walkers.IndexOf(turnOf);
            if (side < 0 || counts[turnOf!] > turns)
            {
                Dwelling(run);
                return;
            }
            run.Input = null;
            if (run.Acting.Turn != battle.Current)
                run.Acting = (battle.Current, false);
            if (!battle.Fade.Fading && battle.State == CombatState.Turn && walked < ticks + 20)
            {
                if (++walked > 20)
                    // Off to the left of the way to the nearest enemy, to its right, or away from it.
                    run.Input = Steering(run, b => NearestEnemyWay(b) is { } w
                        ? side switch { 0 => new System.Numerics.Vector2(-w.Y, w.X), 1 => new(w.Y, -w.X), _ => -w } : null);
                return;
            }
            Attacking(run);
        };
    }

    private static int Turns() => int.Parse(Environment.GetEnvironmentVariable("SPLIT_TURNS") ?? "3");

    private static int Ticks() => int.Parse(Environment.GetEnvironmentVariable("SPLIT_TICKS") ?? "300");

    private static int Walkers() => int.Parse(Environment.GetEnvironmentVariable("SPLIT_WALKERS") ?? "2");

    /// <summary>
    /// The five scripted fights: the dwelling player's wolves', bandits' and rats', and
    /// the splitting player's wolves' and bandits'. The wolves' split members walk off for 200 ticks, not the bandits' 300: walked off for
    /// 300, the wolves' fight made no result across the field from the one before it; for 200 it makes two.
    /// </summary>
    private (Func<Action<Run>, Action<Run>, Run> Play, Action<Run>? Player) ChurnPlay(string name) => name switch
    {
        "wolves" => ((p, b) => Wolves(p, b), null),
        "bandits" => ((p, b) => Bandits(p, b), null),
        "rats" => ((p, b) => Play(host => Plain(Set, host), CombatTurns.StartEarly, p, begun: b), null),
        "wolves split" => ((p, b) => Wolves(p, b), Splitting(Turns(), 200)),
        "bandits split" => ((p, b) => Bandits(p, b), Splitting(Turns(), Ticks())),
        _ => throw new ArgumentException(name),
    };

    /// <summary>
    /// The player walking about near the enemies as the user did in the goblins' fight (Nov 25, note 11200): forward a moment, then round
    /// in a wide circle, the stick turning steadily (camera-relative, so the walk turns toward the pack and away from it), then attacks.
    /// </summary>
    private static Action<Run> Circling(int turns)
    {
        var circled = 0;
        return run => Circle(run, ref circled, turns);
    }

    private static void Circle(Run run, ref int circled, int turns)
    {
        var battle = run.Battle;
        run.Input = null;
        if (battle.Fade.Fading)
            return;
        if (run.Acting.Turn != battle.Current)
        {
            run.Acting = (battle.Current, false);
            run.TurnTicks = 0;
            circled++;
        }
        if (circled <= turns && battle.State == CombatState.Turn && run.TurnTicks < 400)
        {
            var tick = ++run.TurnTicks;
            if (tick > 40)
                run.Input = Steering(run, b => Prowl(b, tick));
            return;
        }
        Attacking(run);
    }

    /// <summary>
    /// The stick for <paramref name="tick"/> of a prowl round the nearest enemy: in to within 4 of it, round it, away from it from 260, and
    /// back toward it from 330: a way in the world, which <see cref="Steering"/> turns into the stick.
    /// </summary>
    private static Vector2? Prowl(Battle battle, int tick)
    {
        if (NearestEnemyWay(battle) is not { } to || to.Length() < 1e-3f)
            return null;
        var way = Vector2.Normalize(to);
        return tick >= 330 ? way : tick >= 260 ? -way : to.Length() > 4 ? way : new Vector2(-way.Y, way.X);
    }

    /// <summary>
    /// The player as in the user's note 921 (Nov 26): stands a second as the turn opens, then walks a steady line, stands a second and a half, and walks on, the same way in the
    /// world (<paramref name="elsewhere"/>: off at 90° from it instead), then attacks. The way is set as the turn's walk begins: 60° off
    /// the way to the nearest enemy, toward the pack and past it.
    /// </summary>
    private static Action<Run> Pausing(bool elsewhere, List<(int From, int Stand, int Resume, int End)> marks)
    {
        var counted = 0;
        Vector2? way = null;
        return run =>
        {
            var battle = run.Battle;
            run.Input = null;
            if (battle.Fade.Fading)
                return;
            if (run.Acting.Turn != battle.Current)
            {
                run.Acting = (battle.Current, false);
                (run.TurnTicks, way) = (0, null);
                counted++;
            }
            if (counted <= 8 && battle.State == CombatState.Turn && run.TurnTicks < 360)
            {
                var tick = ++run.TurnTicks;
                if (tick == 60 && NearestEnemyWay(battle) is { } to && to.Length() > 1e-3f)
                {
                    // 60° off the way to it: past the pack, which stands off to the side of the shot over the shoulder.
                    var w = Vector2.Normalize(to);
                    way = Vector2.Normalize(w + 1.7f * new Vector2(-w.Y, w.X));
                    marks.Add((run.Drawn, run.Drawn + 90, run.Drawn + 180, run.Drawn + 270));
                }
                if (way is { } go && tick is > 60 and <= 150 or > 240 and <= 330)
                {
                    var g = tick > 240 && elsewhere ? new Vector2(-go.Y, go.X) : go;
                    run.Input = Steering(run, _ => g, 0.7f);
                }
                return;
            }
            Attacking(run);
        };
    }
}
