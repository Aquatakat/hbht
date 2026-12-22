using System.Collections.Concurrent;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Battle AI setting and the enhanced AI's walks (docs/systems/combat-paths.md), in battles over the real arenas that the AI plays both
/// sides of.
/// </summary>
public sealed class BattlePathsTests(Na10Import fixture, ITestOutputHelper output)
{
    private PluginSet Set => fixture.Data.Set;

    /// <summary>One of each arena there is: the map set's cells with a collision of their own, 15.</summary>
    private List<RecordId> Arenas() =>
        [.. ChunkIndex.For(Set).In(Arena.MapSet).DistinctBy(id => Arena.For(Set, id)!.Chunk.Collision)];

    private static PartyEnemy[] Enemies(params int[] entities) => [.. entities.Select(e => new PartyEnemy(RecordId.Hex(RecordTypes.Entity, e), 1, 1))];

    /// <summary>Small and many, a person's size, and the widest: ten Giant Rats, bandits with their Boss, and a Dracovern with its like.</summary>
    private static readonly (string Name, PartyEnemy[] Enemies)[] Crowds =
    [
        ("rats", Enemies([.. Enumerable.Repeat(0x26E, 10)])), ("bandits", Bandits), ("dracovern", Enemies(0x27A, 0x207, 0x207, 0x27A)),
    ];

    private static PartyEnemy[] Bandits => Enemies(0x21C, 0x21B, 0x24F, 0x25B, 0x21B, 0x24F);

    private Built Begin(RecordId arena, IReadOnlyList<PartyEnemy> enemies, BattleAi ai, MovementMode movement)
    {
        var built = InArena(Set, arena, enemies);
        built.Battle.AiMode = ai;
        built.Battle.Movement = movement;
        foreach (var c in built.Battle.Combatants.Where(c => !c.Hostile).ToList())
            built.Battle.PlayByAi(c);
        return built;
    }

    private static Vector2 At(Battle battle, Combatant c) =>
        new(c.Body.Sphere.Position.X - battle.Origin.X, c.Body.Sphere.Position.Z - battle.Origin.Z);

    /// <summary>A walk of the AI's: whose, from where, to where it was planned, and where it ended.</summary>
    private sealed record Walk(RecordId Arena, string Crowd, string Who, float Size, Vector2 From, Vector2 Planned, Vector2 Ended, int Tick)
    {
        public float Off => Vector2.Distance(Planned, Ended);
    }

    private List<Walk> Walks(BattleAi ai, MovementMode movement, int ticks)
    {
        var walks = new ConcurrentBag<Walk>();
        Parallel.ForEach(from arena in Arenas() from crowd in Crowds select (arena, crowd), job =>
        {
            var built = Begin(job.arena, job.crowd.Enemies, ai, movement);
            var (battle, zone) = (built.Battle, Zone(built));
            (Combatant Who, Vector2 From, Vector2 Planned, int Tick)? walk = null;
            for (var t = 0; t < ticks && !battle.Over; t++)
            {
                battle.Tick(zone);
                if (walk is null && battle.State == CombatState.Moving && battle.Current is { Ai: not null } c)
                    walk = (c, At(battle, c), c.Cell, t);
                else if (walk is { } w && (battle.State != CombatState.Moving || battle.Current != w.Who))
                {
                    // One who fell out of the world, which 1.0's movement lets a body do on a seam between two of the floor's triangles.
                    if (w.Who.Body.Sphere.Position.Y > -100)
                        walks.Add(new Walk(job.arena, job.crowd.Name, w.Who.Sheet.Name, w.Who.Body.ScaledRadius, w.From, w.Planned, At(battle, w.Who), w.Tick));
                    walk = null;
                }
            }
        });
        return [.. walks.OrderBy(w => w.Arena.ToString()).ThenBy(w => w.Crowd).ThenBy(w => w.Tick)];
    }

    [Fact]
    public void AnEnhancedWalkEndsWhereItWasPlannedInEveryArena()
    {
        _ = Set;
        const int ticks = 8_000;
        double Missed(BattleAi ai, MovementMode movement, out List<Walk> walks)
        {
            walks = Walks(ai, movement, ticks);
            var missed = walks.Where(w => w.Off > 1).ToList();
            output.WriteLine($"{ai} AI, {movement} movement: {walks.Count} walks, {missed.Count} ended more than a unit from where they were planned to");
            if (ai == BattleAi.Enhanced)
            {
                foreach (var w in missed)
                    output.WriteLine($"  {w}, off {w.Off:F1}");
            }
            return (double)missed.Count / walks.Count;
        }

        // The original's, for the measure of it.
        Assert.InRange(Missed(BattleAi.Original, MovementMode.Original, out _), 0.1, 0.5);
        foreach (var movement in new[] { MovementMode.Original, MovementMode.Modern })
        {
            Assert.InRange(Missed(BattleAi.Enhanced, movement, out var walks), 0, 0.003);
            Assert.Equal(Arenas().Count, walks.Select(w => w.Arena).Distinct().Count());
            Assert.Equal(Crowds.Length, walks.Select(w => w.Crowd).Distinct().Count());
        }
    }

    /// <summary>A battle as numbers: every combatant's place, cell and hit points each tick, with the combat stream's seed and the state.</summary>
    private static ulong Play(Built built, Action<Battle, int>? before = null)
    {
        var (battle, zone) = (built.Battle, Zone(built));
        var hash = 14695981039346656037UL;
        void Add(int v) => hash = (hash ^ (uint)v) * 1099511628211UL;
        var t = 0;
        for (; t < 120_000 && !battle.Over; t++)
        {
            before?.Invoke(battle, t);
            battle.Tick(zone);
            foreach (var c in battle.Combatants)
            {
                var at = c.Body.Sphere.Position;
                Add(BitConverter.SingleToInt32Bits(at.X));
                Add(BitConverter.SingleToInt32Bits(at.Z));
                Add(BitConverter.SingleToInt32Bits(c.Cell.X));
                Add(c.Sheet.Hp);
            }
            Add((int)built.Game.Random.Combat.Seed);
            Add((int)battle.State);
        }
        Assert.True(battle.Over, "the battle didn't end");
        return hash;
    }

    /// <summary>
    /// The bandits' fight in each arena under the original AI and movement, as it played before there was any other: to the tick, the
    /// place and the draw. A change to the rules or the content that's meant to change battles changes these; the enhanced AI never may.
    /// </summary>
    [Theory]
    [InlineData("A01", 0xF39E6EF56BF59779)]
    [InlineData("A11", 0xEC30AE84A88BD293)]
    [InlineData("C01", 0xBD5D021BCF84D515)]
    [InlineData("E11", 0x73DFE9B5EF798A68)]
    [InlineData("I11", 0x8F1A36D47A01D8A5)]
    [InlineData("K01", 0xAF00F2A03049A0AE)]
    [InlineData("M11", 0x04C518A33FF19070)]
    [InlineData("M19", 0x577E0CACF645660E)]
    public void TheOriginalAiPlaysAsItAlwaysDid(string arena, ulong expected)
    {
        var id = Arenas().Single(a => a.Key.EndsWith("/" + arena, StringComparison.Ordinal));

        Assert.Equal(expected, Play(Begin(id, Bandits, BattleAi.Original, MovementMode.Original)));
    }

    [Fact]
    public void ABattleIsPlayedTheSameTwiceByTheEnhancedAi()
    {
        var arena = Arenas()[0];

        var first = Play(Begin(arena, Bandits, BattleAi.Enhanced, MovementMode.Modern));

        Assert.Equal(first, Play(Begin(arena, Bandits, BattleAi.Enhanced, MovementMode.Modern)));
        Assert.NotEqual(first, Play(Begin(arena, Bandits, BattleAi.Original, MovementMode.Modern)));
    }

    [Fact]
    public void TheSettingChangedInTheMiddleOfAWalkLeavesTheWalkAsItBegan()
    {
        var built = Begin(Arenas()[0], Bandits, BattleAi.Enhanced, MovementMode.Original);
        var (whole, changed, off) = (0, 0, 0);
        Vector2? planned = null;

        // Changed twenty ticks into every walk, and so read by the next turn: a battle of turns by either, played to its end.
        Play(built, (battle, t) =>
        {
            if (battle.State != CombatState.Moving || battle.Current is not { Ai: not null } c)
            {
                if (planned is not null && battle.Current is { } walked && battle.State != CombatState.Moving)
                {
                    whole++;
                    if (Vector2.Distance(planned.Value, At(battle, walked)) > 1)
                        off++;
                }
                planned = null;
                changed = 0;
                return;
            }
            if (++changed == 1 && battle.AiMode == BattleAi.Enhanced)
                planned = c.Cell;
            if (changed == 20)
                battle.AiMode = battle.AiMode == BattleAi.Enhanced ? BattleAi.Original : BattleAi.Enhanced;
        });

        Assert.True(whole >= 5, $"only {whole} enhanced walks");
        Assert.Equal(0, off);
    }

    [Fact]
    public void EnemiesThatFleeGetAwayInEveryArena()
    {
        // The bandits all fleeing from the start, their opponents standing by: over a flee point no one can walk to (M11's third) and those
        // off the rules' grid (two arenas', which the original's leave from at once) too. Two arenas have none, and no one flees there.
        var stayed = new ConcurrentBag<string>();
        var arenas = Arenas().Where(a => Enumerable.Range(0, 10).Any(i => Arena.For(Set, a)!.Point($"flee{i}") is not null)).ToList();
        Assert.Equal(13, arenas.Count);
        Parallel.ForEach(arenas, arena =>
        {
            var built = InArena(Set, arena, Bandits);
            var (battle, zone) = (built.Battle, Zone(built));
            battle.AiMode = BattleAi.Enhanced;
            foreach (var c in battle.Combatants)
            {
                if (c.Hostile)
                {
                    // No check of its morale stops it.
                    (c.Ai!.Morale, c.Ai.FlightLeft) = (c.Ai.Rules.Morale.Fearless, c.Ai.Rules.Flight.Turns);
                    c.Ai.Flags |= AiFlags.Fleeing;
                }
            }
            var enemies = battle.Combatants.Where(c => c.Hostile).ToList();
            for (var t = 0; t < 40_000 && !battle.Over && enemies.Any(c => !c.Gone); t++)
            {
                if (battle.Current is { Controlled: false } && battle.State == CombatState.Turn && !battle.Fade.Fading)
                    battle.Skip();
                battle.Tick(zone);
            }
            foreach (var c in enemies.Where(c => !c.Gone))
                stayed.Add($"{arena}: {c.Sheet.Name} at {At(battle, c)}, {c.Ai!.FlightLeft} turns left");
        });
        Assert.Empty(stayed);
    }
}
