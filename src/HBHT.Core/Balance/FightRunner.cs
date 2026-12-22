using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Balance;

/// <summary>How a measured battle ended.</summary>
public enum FightEnd
{
    Won,
    Lost,

    /// <summary>Nobody's hit points changed for three minutes, or it went on for half an hour, as the bot's stalemates (<see cref="Playthrough.BattlePilot"/>).</summary>
    Stalemate,
}

/// <summary>One battle's result.</summary>
/// <param name="PartyHp">The party's hit points as it began.</param>
/// <param name="EnemyHp">The hit points of every enemy who came onto the field, as they came.</param>
/// <param name="Enemies">How many the battle had, reserves included.</param>
public sealed record FightResult(FightEnd End, int Rounds, int Ticks, int Taken, int Dealt, int PartyHp, int EnemyHp, int Downed, int Members,
    int Enemies, int PartyTurns, int PartyIdle, IReadOnlyList<EnemyTurn> Turns);

/// <summary>
/// Plays a fight (<see cref="Fight"/>) from its save, with no session, menus or drawing: the battle and its arena alone, as
/// <see cref="GameSession.BeginBattle"/> sets them up. The same fight, seed, policy and settings always play the same battle, and a fight's
/// seed gives the same arena, enemies and places whatever the settings and the policy.
/// </summary>
public static class FightRunner
{
    /// <param name="save">The fight's save, parsed: each battle has a game of its own from it.</param>
    /// <param name="rested">
    /// The party starts with all its hit points and Stamina, dead members left dead, rather than as the bot came to the fight.
    /// </param>
    /// <param name="watch">Whether its turns are written down, which a test turns off to show nothing else changes.</param>
    /// <param name="end">Called with the battle once it's over.</param>
    /// <param name="begin">Called with the battle before its first tick, such as to tell it (<see cref="BattleTale"/>).</param>
    public static FightResult Play(PluginSet plugins, SaveGame save, FightSetup setup, uint seed, IPartyPolicy policy, SessionSettings settings,
        bool rested = true, bool watch = true, Action<Battle>? end = null, Action<Battle>? begin = null)
    {
        var game = GameState.Load(plugins, save);
        if (rested)
        {
            foreach (var member in game.Party.Members.Where(m => !m.IsDead))
                member.Heal(member.MaxHp);
        }
        Seed(game.Random, seed);
        var battleSetup = setup.ToSetup();
        var number = battleSetup.Arena ?? battleSetup.ChooseArena(plugins, game.Random.Combat) ?? plugins.Singleton<CombatRecord>().DefaultArena;
        var arena = Arena.For(plugins, number) ?? throw new InvalidDataException($"The arena {number} is in no plugin.");
        var chunks = new ChunkStreamer(plugins, game, new CollisionWorld(), plugins.Get<MapSetRecord>(Arena.MapSet));
        chunks.Update(arena.Origin + Battle.ZonePoint);
        var battle = Battle.Begin(game, battleSetup, arena, chunks.World);
        battle.Play(settings);
        var zone = new ZoneEngine(game, chunks) { Camera = battle.Camera };
        var members = battle.Combatants.Count(c => c.Party);
        policy.Begin(battle);
        var recorder = watch ? new TurnRecorder(battle) : null;
        begin?.Invoke(battle);
        var ticks = 0;
        var (hp, quiet) = (-1, 0);
        var stalemate = false;
        while (!battle.Over && !stalemate)
        {
            var input = policy.Tick(battle);
            battle.Tick(zone, () => input);
            recorder?.Tick();
            ticks++;
            var now = battle.Combatants.Sum(c => c.Sheet.Hp);
            (hp, quiet) = now == hp ? (hp, quiet + 1) : (now, 0);
            stalemate = quiet > QuietTicks || ticks > MostTicks;
        }
        if (stalemate)
            recorder?.DropWait();
        end?.Invoke(battle);
        var fightEnd = stalemate ? FightEnd.Stalemate : battle.Outcome == BattleOutcome.Won ? FightEnd.Won : FightEnd.Lost;
        return new FightResult(fightEnd, battle.Round, ticks, recorder?.Taken ?? 0, recorder?.Dealt ?? 0, recorder?.PartyHp ?? 0,
            recorder?.EnemyHp ?? 0, battle.Combatants.Count(c => c.Party && c.Sheet.IsDead), members, battle.Enemies.Count,
            recorder?.PartyTurns ?? 0, recorder?.PartyIdle ?? 0, recorder?.Turns ?? []);
    }

    private const int QuietTicks = 60 * 60 * 3, MostTicks = 60 * 60 * 30;

    /// <summary>Every stream from the one seed, each its own.</summary>
    private static void Seed(RandomStreams random, uint seed)
    {
        var mix = new Lcg(seed * 2_654_435_761 + 1);
        foreach (var stream in (IRandom[])[random.Combat, random.Loot, random.World, random.Wander, random.Cosmetic, random.Twinkle, random.Lua, random.Animation, random.Sort])
        {
            var value = (uint)mix.Range(1, int.MaxValue - 1);
            if (stream is Lcg lcg)
                lcg.Seed = value;
        }
    }
}
