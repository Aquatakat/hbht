using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Balance;
using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using static HBHT.Rom.Tests.TestBattles;

namespace HBHT.Rom.Tests;

/// <summary>
/// The enhanced AI's minds in real battles (docs/systems/combat-minds.md): what may never happen however the levers are set. The kinds of
/// enemy and what moves them are <c>MindTests</c>'.
/// </summary>
public sealed class BattleMindsTests(Na10Import fixture, ITestOutputHelper output)
{
    private PluginSet Set => fixture.Data.Set;

    private static PartyEnemy[] Enemies(params int[] entities) => [.. entities.Select(e => new PartyEnemy(RecordId.Hex(RecordTypes.Entity, e), 1, 1))];

    /// <summary>Every decision as it's taken, in words.</summary>
    private sealed class Listener(Battle battle) : IBattleWatch
    {
        public List<string> Said { get; } = [];

        void IBattleWatch.Thought(Thought t) => Said.Add(
            $"{t.Who.Slot} {t.Resolve:F4} {t.Knows} {t.Chosen.Kind} {t.Chosen.Target} {t.Chosen.Place} {t.Chosen.Score:F4} {t.Chosen.Spell?.Name} seed {battle.Game.Random.Combat.Seed}");
    }

    [Fact]
    public void WhatAPartyCarriesAndKnowsIsNothingToAnEnemyThatHasntSeenIt()
    {
        // The same party twice, once with every spell and an armful of flasks and potions, standing there till it falls.
        List<string> Told(bool armed)
        {
            var built = InArena(Set, 3, Enemies(0x21C, 0x21B, 0x24F, 0x245, 0x21A, 0x26E));
            built.Battle.AiMode = BattleAi.Enhanced;
            if (armed)
            {
                foreach (var c in built.Battle.Combatants.Where(c => c.Party))
                {
                    foreach (var spell in Set.All<SpellRecord>("spell").Where(s => c.Sheet.FindSpell(s.Id) is null))
                        c.Sheet.LearnSpell(spell, 9);
                }
                foreach (var potion in Set.All<ItemRecord>("item").Where(i => i.Kind == ItemKind.Potion))
                    built.Game.Party.Inventory.Add(potion.Id, 9);
            }
            // Its own friend Sholeh is played by a mind too, and knows what she can cast.
            var watch = new Listener(built.Battle);
            built.Battle.Watch = watch;
            var zone = Zone(built);
            for (var i = 0; i < 60_000 && !built.Battle.Over && watch.Said.Count < 60; i++)
            {
                if (built.Battle is { State: CombatState.Turn, Fade.Fading: false } battle && battle.Lines.Hold is null && battle.Current is { Controlled: false })
                    battle.Skip();
                built.Battle.Tick(zone);
            }
            return watch.Said;
        }

        var bare = Told(false);
        Assert.True(bare.Count > 20);
        Assert.Equal(bare, Told(true));
    }

    /// <summary>One enemy's turn held back by choice, or not.</summary>
    private sealed record Turn(int Round, Combatant Who, PlanKind Kind, HeldReason? Reason, bool Engaged, bool Boss);

    /// <summary>Listens for what the guards say never happens.</summary>
    private sealed class Guard(Battle battle) : IBattleWatch
    {
        private readonly Dictionary<Combatant, int> _running = [];
        private readonly HashSet<Combatant> _held = [];
        private int _round = -1, _began;
        private Thought? _now;

        public List<Turn> Turns { get; } = [];
        public List<string> Broken { get; } = [];
        public List<int> HeldTicks { get; } = [];
        public int Ticks { get; set; }

        void IBattleWatch.TurnBegan(Combatant c) => (_now, _began) = (null, Ticks);

        void IBattleWatch.Thought(Thought t)
        {
            _now = t;
            if (battle.Round != _round)
            {
                _round = battle.Round;
                _held.Clear();
            }
            var held = t.Chosen.Kind == PlanKind.Hold;
            Turns.Add(new Turn(_round, t.Who, t.Chosen.Kind, t.Chosen.Reason, t.Who.Engaged, t.Who.Sheet.Record.Combat?.Restyle is { Count: > 0 }));
            _running[t.Who] = held ? _running.GetValueOrDefault(t.Who) + 1 : 0;
            if (_running[t.Who] > 2)
                Broken.Add($"{t.Who.Sheet.Name} held back three turns running");
            var reels = t.Chosen.Reason == HeldReason.Reels;
            if (reels && _running[t.Who] > 1)
                Broken.Add($"{t.Who.Sheet.Name} reeled with its turn before held back too");
            if (reels && !t.Who.Engaged)
                Broken.Add($"{t.Who.Sheet.Name} reeled with nobody at it");
            if (held && !reels && t.Who.Engaged)
                Broken.Add($"{t.Who.Sheet.Name} held back at grips");
            if (!held)
                return;
            _held.Add(t.Who);
            // The last of them may still be staggered by a blow, which is no choice.
            if (!reels && battle.Combatants.Where(c => c.Hostile == t.Who.Hostile && !c.Gone && !c.Sheet.IsDead && c.Active).All(_held.Contains))
                Broken.Add($"round {_round}: the whole side held back");
        }

        void IBattleWatch.TurnEnding(Combatant c)
        {
            if (_now is not { Chosen.Kind: PlanKind.Hold } t || t.Who != c)
                return;
            HeldTicks.Add(Ticks - _began);
            if (battle.Lines.History[^1] is var said && (!said.StartsWith(c.Sheet.Name, StringComparison.Ordinal) || said.EndsWith("begins action", StringComparison.Ordinal)))
                Broken.Add($"{c.Sheet.Name} held back with no word: {said}");
        }
    }

    private static readonly (string Name, int[] Enemies)[] Mixes =
    [
        ("rats", [0x26E, 0x26E, 0x26E, 0x26E, 0x26E, 0x26E]), ("bandits", [0x21C, 0x21B, 0x24F, 0x25B, 0x21B, 0x24F]), ("goblins", [0x215, 0x215, 0x215, 0x215]),
        ("casters", [0x24B, 0x245, 0x210, 0x210]), ("wraiths", [0x265, 0x265, 0x265]), ("archers", [0x253, 0x253, 0x24F, 0x24F]), ("bears", [0x27A, 0x21A]), ("one", [0x265]),
    ];

    [Fact]
    public void TheGuardsHoldInManyBattles()
    {
        var set = Set;
        var save = SaveFile.Parse(SaveFile.Serialize(StorySaves.Game(set, 'A').Save()), set);
        var guards = new ConcurrentBag<(string Name, Guard Guard)>();
        Parallel.ForEach(from mix in Mixes from arena in new[] { 3, 5, 9, 14 } from policy in PartyPolicies.All.Keys select (mix, arena, policy), job =>
        {
            var enemies = job.mix.Enemies.Select(e => new PartyEnemy(RecordId.Hex(RecordTypes.Entity, e), 1, 1)).ToList();
            var setup = new FightSetup(BattleSource.Wanderer, null, null, null, enemies, Battlefield.Chunk(job.arena), Ambush: false, CutScene: false, EncounterFlag: null,
                Approach: 0, Pace: 2, enemies.Count, enemies.Count, null);
            Guard? guard = null;
            var party = new Counting(PartyPolicies.All[job.policy](), () => guard!.Ticks++);
            FightRunner.Play(set, save, setup, (uint)job.arena, party, SessionSettings.Original with { BattleAi = BattleAi.Enhanced }, watch: false,
                begin: b => b.Watch = guard = new Guard(b));
            guards.Add((job.mix.Name, guard!));
        });
        var turns = guards.SelectMany(g => g.Guard.Turns).Where(t => t.Who.Hostile).ToList();
        foreach (var g in turns.GroupBy(t => t.Reason?.ToString() ?? t.Kind.ToString()).OrderByDescending(g => g.Count()))
            output.WriteLine($"{g.Key} {100.0 * g.Count() / turns.Count:F1}%");
        Assert.Empty(guards.SelectMany(g => g.Guard.Broken.Select(b => $"{g.Name}: {b}")));

        // Each way of holding back comes up, and none of them is most of it.
        var held = turns.Where(t => t.Kind == PlanKind.Hold).ToList();
        Assert.InRange((double)held.Count / turns.Count, 0.08, 0.4);
        Assert.Equal(Enum.GetValues<HeldReason>().Length, held.Select(t => t.Reason).Distinct().Count());
        // A boss seldom does.
        var bosses = turns.Where(t => t.Boss).ToList();
        Assert.True(bosses.Count > 10);
        Assert.InRange((double)bosses.Count(t => t.Kind == PlanKind.Hold) / bosses.Count, 0, 0.15);
        // It's soon over: a walk no longer than another's, and a moment's standing.
        var ticks = guards.SelectMany(g => g.Guard.HeldTicks).Order().ToList();
        output.WriteLine($"held turns take {ticks[ticks.Count / 2]} ticks at the middle, {ticks[^1]} at the most");
        Assert.True(ticks[ticks.Count / 2] < 180);
    }

    /// <summary>A policy that counts the ticks.</summary>
    private sealed class Counting(IPartyPolicy party, Action tick) : IPartyPolicy
    {
        public void Begin(Battle battle) => party.Begin(battle);

        public Core.Controls.PlayerInput Tick(Battle battle)
        {
            tick();
            return party.Tick(battle);
        }
    }

    [Fact]
    public void OneShotFromAfarIsntLeftStandingInTheShootersSight()
    {
        // Alaron and Sholeh with bows, all played by minds of their own: whoever they hit from afar comes at them, answers, or ends out of the
        // sight of the one who hit it.
        var (stood, shot) = (0, 0);
        foreach (var (arena, enemies) in from arena in new[] { 3, 5, 9, 14, 17, 24 }
                 from enemies in new int[][] { [0x21A, 0x21A, 0x21A, 0x21A, 0x215, 0x215], [0x215, 0x215, 0x215, 0x215, 0x215, 0x215], [0x27A, 0x27A, 0x21A, 0x21A] } select (arena, enemies))
        {
            var built = InArena(Set, arena, Enemies(enemies));
            built.Battle.AiMode = BattleAi.Enhanced;
            foreach (var c in built.Battle.Combatants.Where(c => !c.Hostile).ToList())
            {
                built.Battle.PlayByAi(c);
                if (c.Sheet.Name is not ("Alaron" or "Sholeh"))
                    continue;
                c.Sheet.Equipment.RemoveWeapon();
                _ = Set.All<ItemRecord>(RecordTypes.Item).Where(i => i.Weapon is { Range: > 0, Missile.Scene: not null })
                    .FirstOrDefault(i => c.Sheet.Equipment.EquipWeapon(new Core.Items.ItemInstance(built.Game.Party.Inventory.Catalog[i.Id])) == Core.Items.EquipRefusal.None);
                c.SetDefaultAction(built.Battle.Rules, built.Battle.AllowsMelee);
            }
            built.Battle.Watch = new Shot(built.Battle, () => shot++, () => stood++);
            var zone = Zone(built);
            for (var i = 0; i < 12_000 && !built.Battle.Over; i++)
                built.Battle.Tick(zone);
        }
        output.WriteLine($"{shot} turns by one hurt from afar, {stood} of them left standing in sight");
        Assert.True(shot > 10);
        Assert.Equal(0, stood);
    }

    private sealed class Shot(Battle battle, Action shot, Action stood) : IBattleWatch
    {
        private readonly Dictionary<Combatant, int> _known = [];
        private Thought? _now;
        private int _shooter = -1;

        void IBattleWatch.Thought(Thought t)
        {
            _now = t;
            _shooter = battle.Deeds.All.Skip(_known.GetValueOrDefault(t.Who)).LastOrDefault(d => d.Target == t.Who.Slot && d is { Hostile: true, Harm: > 0, Afar: true })?.Actor ?? -1;
            _known[t.Who] = battle.Deeds.All.Count;
            if (_shooter >= 0 && t.Who.Hostile)
                shot();
        }

        void IBattleWatch.TurnEnding(Combatant c)
        {
            // One staggered at grips stays where it is, whoever else can see it.
            if (_now is not { Chosen: { Kind: PlanKind.Hold, Reason: not HeldReason.Reels } } || _now.Who != c || _shooter < 0 || battle.Slots[_shooter] is not { Sheet.IsDead: false } by)
                return;
            static Vector3 Head(Combatant o) => o.Body.Sphere.Position with { Y = o.Body.Sphere.Position.Y - o.Body.ScaledRadius + o.Tall };
            if (battle.HasSight(Head(by), Head(c), by.Slot, c.Slot))
                stood();
        }
    }

    [Fact]
    public void NobodyBeyondItsTargetIsInAMindsWay()
    {
        // 1.0's line runs on past its ends, so a friend beyond the target stops a blow (docs/systems/combat-minds.md#traps).
        var built = InArena(Set, 3, Enemies(0x21A, 0x21A, 0x215, 0x215));
        var (battle, zone) = (built.Battle, Zone(built));
        battle.AiMode = BattleAi.Enhanced;
        foreach (var c in battle.Combatants.Where(c => !c.Hostile).ToList())
            battle.PlayByAi(c);
        for (var i = 0; i < 6000 && battle.Current is not { Hostile: true }; i++)
            battle.Tick(zone);
        var looker = Assert.IsType<Combatant>(battle.Current);
        // Round whoever has nobody near, so it's them alone that stand past the line's end or in it.
        var others = battle.Combatants.Where(c => c != looker && !c.Gone && c.Active).ToList();
        var at = others.MaxBy(c => others.Where(o => o != c).Min(o => Vector3.Distance(o.Body.Sphere.Position, c.Body.Sphere.Position)))!.Body.Sphere.Position;
        var around = Enumerable.Range(0, 16).Select(i => new Vector3(MathF.Cos(i * MathF.PI / 8), 0, MathF.Sin(i * MathF.PI / 8))).ToList();
        bool Sees(float from, float to, Vector3 way) => battle.HasSight(at + from * way, at + to * way, looker.Slot, -1);

        Assert.Contains(around, way => Sees(-4, -1.5f, way));
        Assert.DoesNotContain(around, way => Sees(-1.5f, 1.5f, way));
        battle.AiMode = BattleAi.Original;
        Assert.DoesNotContain(around, way => Sees(-4, -1.5f, way));
    }

    [Fact]
    public void ADecisionIsQuick()
    {
        var times = new List<double>();
        foreach (var (_, enemies) in Mixes)
        {
            var built = InArena(Set, 3, Enemies(enemies));
            built.Battle.AiMode = BattleAi.Enhanced;
            foreach (var c in built.Battle.Combatants.Where(c => !c.Hostile).ToList())
                built.Battle.PlayByAi(c);
            var watch = new Listener(built.Battle);
            built.Battle.Watch = watch;
            var zone = Zone(built);
            for (var i = 0; i < 12_000 && !built.Battle.Over; i++)
            {
                var (said, began) = (watch.Said.Count, Stopwatch.GetTimestamp());
                built.Battle.Tick(zone);
                if (watch.Said.Count > said)
                    times.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
        }
        times.Sort();
        output.WriteLine($"{times.Count} decisions: {times[times.Count / 2]:F1} ms at the middle, {times[times.Count * 95 / 100]:F1} at the 95th, {times[^1]:F1} at the most");
        // Generous, as a debug build on a busy machine is several times the game's.
        Assert.True(times[times.Count / 2] < 40);
    }
}
