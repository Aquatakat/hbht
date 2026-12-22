using System.Diagnostics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Balance;

/// <summary>
/// The settings a balance run can play the same fights under, by the names the tool takes. A new one, such as another enemy AI, is a line here
/// over <see cref="SessionSettings"/>, which <see cref="Combat.Battle.Play"/> hands a battle.
/// </summary>
public static class Variants
{
    public static IReadOnlyDictionary<string, SessionSettings> All { get; } = new Dictionary<string, SessionSettings>
    {
        ["original"] = SessionSettings.Original,
        ["smoother"] = SessionSettings.Original with { Movement = MovementMode.Modern },
        ["enhanced"] = SessionSettings.Original with { BattleAi = Combat.BattleAi.Enhanced },
    };
}

/// <summary>What's to be played: every fight, for each of <paramref name="Seeds"/> seeds, by each policy, under each variant.</summary>
/// <param name="Seeds">How many seeds a fight has: 1 to this.</param>
/// <param name="FirstSeed">The first of them, for a second run on seeds the first didn't have.</param>
/// <param name="Rested">Whether the party starts each fight rested (<see cref="FightRunner"/>).</param>
public sealed record BalancePlan(IReadOnlyList<Fight> Fights, int Seeds, IReadOnlyList<string> Policies, IReadOnlyList<string> VariantNames,
    int Threads, uint FirstSeed = 1, bool Rested = true);

/// <summary>One variant and policy's battles: a fight's results by its place in the plan, then by seed.</summary>
public sealed record BalanceCell(string Variant, string Policy, IReadOnlyList<IReadOnlyList<FightResult>> Fights)
{
    public IEnumerable<FightResult> Battles => Fights.SelectMany(f => f);
}

/// <summary>
/// Plays a plan's battles on threads of their own, sharing the plugins alone. The results don't depend on how many threads there are or on the
/// order they take the battles in: each battle has its own game, seeded by its own seed.
/// </summary>
public static class BalanceRun
{
    public static IReadOnlyList<BalanceCell> Play(PluginSet plugins, FightSet set, BalancePlan plan, Action<string>? progress = null)
    {
        var saves = plan.Fights.Select(set.SaveOf).ToList();
        var cells = (from variant in plan.VariantNames from policy in plan.Policies select (variant, policy)).ToList();
        var results = cells.Select(_ => plan.Fights.Select(_ => new FightResult[plan.Seeds]).ToArray()).ToArray();
        var total = cells.Count * plan.Fights.Count * plan.Seeds;
        var (next, done) = (-1, 0);
        Exception? failed = null;
        var clock = Stopwatch.StartNew();
        var threads = Enumerable.Range(0, Math.Clamp(plan.Threads, 1, Math.Max(1, total))).Select(i => new Thread(() =>
        {
            var parsed = new Dictionary<int, SaveGame>();
            while (failed is null && Interlocked.Increment(ref next) is var n && n < total)
            {
                // Seed by seed over the fights, so a long fight's battles are spread over the threads.
                var (seed, rest) = (n / (cells.Count * plan.Fights.Count), n % (cells.Count * plan.Fights.Count));
                var (fight, cell) = (rest / cells.Count, rest % cells.Count);
                try
                {
                    if (!parsed.TryGetValue(fight, out var save))
                        parsed[fight] = save = SaveFile.Parse(saves[fight], plugins);
                    results[cell][fight][seed] = FightRunner.Play(plugins, save, plan.Fights[fight].Setup, plan.FirstSeed + (uint)seed,
                        PartyPolicies.All[cells[cell].policy](), Variants.All[cells[cell].variant], plan.Rested);
                }
                catch (Exception e)
                {
                    failed = new InvalidOperationException(
                        $"{plan.Fights[fight].Id}, seed {plan.FirstSeed + seed}, {cells[cell].policy}, {cells[cell].variant}: {e.Message}", e);
                }
                var count = Interlocked.Increment(ref done);
                if (count % Math.Max(1, total / 20) == 0)
                    progress?.Invoke($"{count} of {total} battles, {clock.Elapsed.TotalSeconds:F0} s");
            }
        }, 16 << 20) { Name = $"balance {i}" }).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        if (failed is not null)
            throw failed;
        return [.. cells.Select((c, i) => new BalanceCell(c.variant, c.policy, results[i]))];
    }
}
