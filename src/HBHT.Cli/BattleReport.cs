using System.Diagnostics;
using System.Globalization;
using HBHT.Core.Balance;
using HBHT.Core.Headless;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

/// <summary>
/// <c>hbht-cli battle</c>: how hard the game's battles are (docs/systems/battle-balance.md): the fights the playthrough bot meets on its
/// way to the ending, kept with the party as it stood, and each played over and over headless.
/// </summary>
internal static class BattleReport
{
    public const string Usage = """
          hbht-cli battle fights [--out <dir>]   plays the bot to the ending (about ten minutes), keeps every battle it
                                               meets, with the party as it stood, and chooses 60 to measure; default dir: out/battle-balance/fights
          hbht-cli battle choose <dir>           chooses again among the fights already met there
          hbht-cli battle balance [--fights <dir>] [--seeds <n>] [--first-seed <n>] [--variant <name>]... [--party <policy>]...
                                  [--only <text>] [--as-cued] [--threads <n>] [--out <dir>]
                                               plays those fights over and over headless and says who wins, the damage each
                                               way and what the enemies' turns come to; with two variants, how the second
                                               differs. Seeds are 40 a fight unless said.
                                               Variants: original, smoother, enhanced. Policies: ai, player
          hbht-cli battle tell <fight> [--fights <dir>] [--seed <n>] [--variant <name>] [--party <policy>] [--as-cued]
                                               plays one battle of a fight and tells it turn by turn: the log's lines, and what
                                               each enemy knew, weighed, dared and did. Enhanced and player unless said
        """;

    private const string DefaultFights = "out/battle-balance/fights";

    public static int Run(PluginSet plugins, string[] args)
    {
        try
        {
            return args switch
            {
                // The choosing alone, over fights already met.
                ["choose", var dir] => Rechoose(plugins, dir),
                ["fights"] => Collect(plugins, DefaultFights),
                ["fights", "--out", var dir] => Collect(plugins, dir),
                ["balance", .. var rest] => Balance(plugins, rest),
                ["tell", var fight, .. var rest] => Tell(plugins, fight, rest),
                _ => throw new ArgumentException(Usage),
            };
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    private static int Collect(PluginSet plugins, string folder)
    {
        var host = HeadlessHost.NewGame(plugins);
        var run = new Playthrough(host, QuestModel.Build(plugins), new WorldGraph(plugins), Goal.Parse("ending"),
            RunOptions.Default with { Saves = Path.Combine(folder, "saves") }) { Progress = Console.WriteLine };
        var collector = new FightCollector(run.Battles, folder);
        host.Battles = collector;
        var report = run.Run();
        var met = collector.ToSet();
        met.Write(FightSet.MetFileName);
        var set = Choose(plugins, met);
        set.Write();
        report.Write(Path.Combine(folder, "run"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{set.Fights.Count} fights, {set.Fights.Count(f => f.LeftOut is null)} of them to measure, in {Path.GetFullPath(folder)}; the ending was {(report.Summary?.Reached == true ? "reached" : $"not reached: {report.Summary?.Why}")}"));
        return report.Summary?.Reached == true ? 0 : 2;
    }

    private static int Rechoose(PluginSet plugins, string folder)
    {
        Choose(plugins, FightSet.Read(folder, FightSet.MetFileName)).Write();
        return 0;
    }

    private const int Measured = 60;

    /// <summary>The set with the unmet encounters and what's left out, after each fight is tried by both policies.</summary>
    private static FightSet Choose(PluginSet plugins, FightSet met)
    {
        List<Fight> all = [.. met.Fights, .. FightChooser.Unmet(plugins, met.Fights)];
        var trial = Try(all);
        foreach (var by in FightChooser.Later)
        {
            var lost = Enumerable.Range(0, all.Count).Where(i => all[i].LeftOut is null && trial[i].All(r => r.End != FightEnd.Won)).ToList();
            if (lost.Count == 0)
                break;
            foreach (var i in lost)
                all[i] = FightChooser.Stronger(met.Fights, all[i], by);
            foreach (var (i, results) in lost.Zip(Try([.. lost.Select(i => all[i])])))
                trial[i] = results;
        }
        return new FightSet(met.Folder, FightChooser.Choose(all, trial, Measured));

        List<IReadOnlyList<FightResult>> Try(IReadOnlyList<Fight> fights)
        {
            Console.WriteLine($"Trying {fights.Count} fights");
            var plan = new BalancePlan(fights, FightChooser.TrialSeeds, [.. PartyPolicies.All.Keys], ["original"], Threads);
            var cells = BalanceRun.Play(plugins, met, plan);
            return [.. fights.Select((_, i) => (IReadOnlyList<FightResult>)[.. cells.SelectMany(c => c.Fights[i])])];
        }
    }

    private static int Tell(PluginSet plugins, string name, string[] args)
    {
        var (folder, seed, variant, policy, rested) = (DefaultFights, 1u, "enhanced", "player", true);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--fights" when i + 1 < args.Length:
                    folder = args[++i];
                    break;
                case "--seed" when i + 1 < args.Length && uint.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var n):
                    (seed, i) = (n, i + 1);
                    break;
                case "--variant" when i + 1 < args.Length && Variants.All.ContainsKey(args[i + 1]):
                    variant = args[++i];
                    break;
                case "--party" when i + 1 < args.Length && PartyPolicies.All.ContainsKey(args[i + 1]):
                    policy = args[++i];
                    break;
                case "--as-cued":
                    rested = false;
                    break;
                default:
                    throw new ArgumentException(Usage);
            }
        }
        FightSet set;
        try
        {
            set = FightSet.Read(folder);
        }
        catch (FileNotFoundException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        if (set.Fights.FirstOrDefault(f => f.Id.Contains(name, StringComparison.OrdinalIgnoreCase)) is not { } fight)
        {
            Console.Error.WriteLine($"No fight in {folder} is called {name}.");
            return 1;
        }
        BattleTale? tale = null;
        var result = FightRunner.Play(plugins, SaveFile.Parse(set.SaveOf(fight), plugins), fight.Setup, seed, PartyPolicies.All[policy](), Variants.All[variant],
            rested, begin: battle => tale = new BattleTale(battle));
        Console.WriteLine($"{fight.Id}, seed {seed}, {variant}, the party by {policy}");
        foreach (var line in tale!.Lines)
            Console.WriteLine(line);
        Console.WriteLine($"{result.End} in {result.Rounds} rounds: the party took {result.Taken} of its {result.PartyHp}, and dealt {result.Dealt} of {result.EnemyHp}");
        return 0;
    }

    /// <summary>A few of the machine's threads are left for whoever's at it.</summary>
    private static int Threads => Math.Max(1, Environment.ProcessorCount - 4);

    private static int Balance(PluginSet plugins, string[] args)
    {
        var (folder, seeds, firstSeed, only, rested) = (DefaultFights, 40, 1u, (string?)null, true);
        var threads = Threads;
        string? output = null;
        List<string> variants = [], policies = [];
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--fights" when i + 1 < args.Length:
                    folder = args[++i];
                    break;
                case "--seeds" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0:
                    (seeds, i) = (n, i + 1);
                    break;
                case "--first-seed" when i + 1 < args.Length && uint.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var first):
                    (firstSeed, i) = (first, i + 1);
                    break;
                case "--threads" when i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var t) && t > 0:
                    (threads, i) = (t, i + 1);
                    break;
                case "--variant" when i + 1 < args.Length && Variants.All.ContainsKey(args[i + 1]):
                    variants.Add(args[++i]);
                    break;
                case "--party" when i + 1 < args.Length && PartyPolicies.All.ContainsKey(args[i + 1]):
                    policies.Add(args[++i]);
                    break;
                case "--only" when i + 1 < args.Length:
                    only = args[++i];
                    break;
                case "--as-cued":
                    rested = false;
                    break;
                case "--out" when i + 1 < args.Length:
                    output = args[++i];
                    break;
                default:
                    throw new ArgumentException(Usage);
            }
        }
        FightSet set;
        try
        {
            set = FightSet.Read(folder);
        }
        catch (FileNotFoundException e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
        var fights = set.Fights.Where(f => f.LeftOut is null && (only is null || f.Id.Contains(only, StringComparison.OrdinalIgnoreCase))).ToList();
        if (fights.Count == 0)
        {
            Console.Error.WriteLine($"No fight in {folder} is called {only}.");
            return 1;
        }
        var plan = new BalancePlan(fights, seeds, policies.Count > 0 ? policies : [.. PartyPolicies.All.Keys],
            variants.Count > 0 ? variants : ["original"], threads, firstSeed, rested);
        var clock = Stopwatch.StartNew();
        var report = new HBHT.Core.Balance.BalanceReport(plugins, plan, BalanceRun.Play(plugins, set, plan, Console.Error.WriteLine));
        var text = report.ToText();
        Console.Write(text);
        Console.WriteLine();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{clock.Elapsed.TotalSeconds:F0} s on {threads} threads"));
        if (output is not null)
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.txt"), text);
            File.WriteAllText(Path.Combine(output, "results.json"), report.ToJson());
            File.WriteAllText(Path.Combine(output, "battles.csv"), report.ToCsv());
            Console.WriteLine($"Written to {Path.GetFullPath(output)}: report.txt, results.json and battles.csv");
        }
        return 0;
    }
}
