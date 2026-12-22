using System.Globalization;
using System.Text;
using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Balance;

/// <summary>What a group of fights came to: each number the mean of the fights' means.</summary>
/// <param name="Taken">The party's lost hit points, and <paramref name="TakenShare"/> of what it began with.</param>
/// <param name="Dealt">The enemies', and <paramref name="DealtShare"/> of what those who came had.</param>
/// <param name="Reprieves">The enemies' idle turns a battle, and <paramref name="Idle"/> the share of a battle's turns that were, which no long battle outweighs.</param>
public sealed record FightMeasures(int Fights, int Battles, Estimate Won, Estimate Lost, Estimate Stalemate, Estimate Taken, Estimate TakenShare,
    Estimate Dealt, Estimate DealtShare, Estimate Downed, Estimate Rounds, Estimate EnemyTurns, Estimate Reprieves, Estimate Idle, Estimate Seconds,
    Estimate PartyIdle);

/// <summary>What a group of enemies' turns came to: shares of its turns, and of its idle ones.</summary>
/// <param name="Avoidable">Of the idle turns, those a real way round would have made something of.</param>
/// <param name="AvoidableFor">Of each reason's turns, the same.</param>
/// <param name="Runs">Of the idle turns, the share in runs of 1, 2, 3, 4 to 5 and 6 or more by the same enemy.</param>
/// <param name="DamagePerTurn">The party's hit points a turn took, over every turn.</param>
/// <param name="Nearest">Of the attacks and casts at the party with two or more to choose from, those at the nearest; the like for the others.</param>
/// <param name="ByChance">What each of those shares would be at random.</param>
public sealed record TurnMeasures(int Turns, Estimate Idle, Estimate Acted, IReadOnlyDictionary<TurnOutcome, Estimate> Outcomes,
    IReadOnlyDictionary<IdleReason, Estimate> Reasons, Estimate Avoidable, IReadOnlyDictionary<IdleReason, double> AvoidableFor,
    IReadOnlyList<double> Runs, double DamagePerTurn, double Nearest, double Weakest, double LastHurter, double ByChance);

/// <summary>One variant and policy, measured whole and by group.</summary>
public sealed record CellReport(string Variant, string Policy, FightMeasures All, TurnMeasures Turns,
    IReadOnlyDictionary<string, FightMeasures> FightsBy, IReadOnlyDictionary<string, TurnMeasures> TurnsBy, int SeedsForWins, int SeedsForDamage);

/// <summary>The second variant less the first, over the same fights and seeds.</summary>
/// <param name="TakenChange">The change in the damage taken, as a share of the first's.</param>
public sealed record Comparison(string Before, string After, string Policy, string Group, Estimate Won, Estimate TakenShare, Estimate TakenChange,
    Estimate DealtChange, Estimate Downed, Estimate Rounds, Estimate Idle, Estimate Reprieves);

/// <summary>A balance run's results, as numbers (<see cref="ToJson"/>) and for people (<see cref="ToText"/>).</summary>
public sealed class BalanceReport
{
    /// <summary>The changes the tool says the seeds for: 5 points of the win rate, and 5% of the damage taken.</summary>
    public const double WinChange = 0.05, DamageChange = 0.05;

    private readonly PluginSet _plugins;
    private readonly BalancePlan _plan;
    private readonly IReadOnlyList<BalanceCell> _cells;

    public BalanceReport(PluginSet plugins, BalancePlan plan, IReadOnlyList<BalanceCell> cells)
    {
        (_plugins, _plan, _cells) = (plugins, plan, cells);
        Cells = [.. cells.Select(Report)];
        Comparisons = [.. from policy in plan.Policies
                          let before = cells.First(c => c.Policy == policy && c.Variant == plan.VariantNames[0])
                          from after in cells.Where(c => c.Policy == policy).Skip(1)
                          from comparison in Compare(before, after)
                          select comparison];
    }

    public IReadOnlyList<CellReport> Cells { get; }

    public IReadOnlyList<Comparison> Comparisons { get; }

    /// <summary>Intelligence in bands, by the base stat.</summary>
    public static string Band(int intelligence) => intelligence switch
    {
        < 5 => "int 0-4",
        < 10 => "int 5-9",
        < 15 => "int 10-14",
        < 20 => "int 15-19",
        _ => "int 20+",
    };

    /// <summary>How many enemies a battle has, in bands: 4 is the most on the field, so more come as reserves.</summary>
    public static string Crowd(int enemies) => enemies switch
    {
        1 => "1 enemy",
        2 => "2 enemies",
        3 or 4 => "3-4 enemies",
        _ => "5+ enemies",
    };

    // ---- Fights ----

    private CellReport Report(BalanceCell cell)
    {
        var all = Indices().ToList();
        var fightsBy = new Dictionary<string, FightMeasures>();
        foreach (var stage in Enum.GetValues<FightStage>())
            Add(fightsBy, stage.ToString().ToLowerInvariant(), Measure(cell, all.Where(i => _plan.Fights[i].Stage == stage)));
        // A fight whose enemies are rolled is in the band of its usual count.
        foreach (var crowd in all.GroupBy(i => Crowd((int)Math.Round(cell.Fights[i].Average(r => r.Enemies)))).OrderBy(g => g.Key))
            Add(fightsBy, crowd.Key, Measure(cell, crowd));
        var battles = cell.Fights.SelectMany((f, i) => f.Select(r => (Stage: _plan.Fights[i].Stage, Result: r))).ToList();
        var turnsBy = new Dictionary<string, TurnMeasures> { };
        foreach (var stage in Enum.GetValues<FightStage>())
            Add(turnsBy, stage.ToString().ToLowerInvariant(), Measure(battles.Where(b => b.Stage == stage).Select(b => b.Result.Turns)));
        foreach (var crowd in battles.GroupBy(b => Crowd(b.Result.Enemies)).OrderBy(g => g.Key))
            Add(turnsBy, crowd.Key, Measure(crowd.Select(b => b.Result.Turns)));
        var turns = cell.Battles.Select(b => b.Turns).ToList();
        foreach (var style in Enum.GetValues<AiStyle>())
            Add(turnsBy, $"style {(int)style} {style}", Measure(turns.Select(t => (IReadOnlyList<EnemyTurn>)[.. t.Where(x => x.Style == style)])));
        foreach (var band in turns.SelectMany(t => t).Select(t => Band(t.Intelligence)).Distinct().OrderBy(b => int.Parse(new string([.. b.Skip(4).TakeWhile(char.IsDigit)]), CultureInfo.InvariantCulture)))
            Add(turnsBy, band, Measure(turns.Select(t => (IReadOnlyList<EnemyTurn>)[.. t.Where(x => Band(x.Intelligence) == band)])));
        foreach (var entity in turns.SelectMany(t => t).GroupBy(t => t.Entity).OrderByDescending(g => g.Count()).Select(g => g.Key))
            Add(turnsBy, $"entity {NameOf(entity)}", Measure(turns.Select(t => (IReadOnlyList<EnemyTurn>)[.. t.Where(x => x.Entity == entity)])));
        var damage = Values(cell, all, r => Share(r.Taken, r.PartyHp)).ToList();
        return new CellReport(cell.Variant, cell.Policy, Measure(cell, all)!, Measure(turns)!, fightsBy, turnsBy,
            Estimate.SeedsFor(Values(cell, all, Won), WinChange), Estimate.SeedsFor(damage, DamageChange * Estimate.OfFights(damage).Value));
    }

    private IEnumerable<int> Indices() => Enumerable.Range(0, _plan.Fights.Count);

    /// <summary>An entity's name, with its key where another in the set shares it.</summary>
    private string NameOf(RecordId entity) => $"{_plugins.TryGet<EntityRecord>(entity)?.Name ?? "?"} ({entity.Key})";

    private static void Add<T>(Dictionary<string, T> to, string key, T? measures) where T : class
    {
        if (measures is not null)
            to[key] = measures;
    }

    private static IEnumerable<IReadOnlyList<double>> Values(BalanceCell cell, IEnumerable<int> fights, Func<FightResult, double> value) =>
        fights.Select(i => (IReadOnlyList<double>)[.. cell.Fights[i].Select(value)]);

    private static double Won(FightResult r) => r.End == FightEnd.Won ? 1 : 0;

    private static double Share(int part, int whole) => whole == 0 ? 0 : (double)part / whole;

    private static int IdleTurns(FightResult r) => r.Turns.Count(t => t.Idle);

    private static double IdleShare(FightResult r) => Share(IdleTurns(r), r.Turns.Count);

    private static FightMeasures? Measure(BalanceCell cell, IEnumerable<int> which)
    {
        var fights = which.ToList();
        if (fights.Count == 0)
            return null;
        Estimate Of(Func<FightResult, double> value) => Estimate.OfFights(Values(cell, fights, value));
        return new FightMeasures(fights.Count, fights.Sum(i => cell.Fights[i].Count), Of(Won), Of(r => r.End == FightEnd.Lost ? 1 : 0),
            Of(r => r.End == FightEnd.Stalemate ? 1 : 0), Of(r => r.Taken), Of(r => Share(r.Taken, r.PartyHp)), Of(r => r.Dealt),
            Of(r => Share(r.Dealt, r.EnemyHp)), Of(r => r.Downed), Of(r => r.Rounds), Of(r => r.Turns.Count), Of(r => IdleTurns(r)), Of(IdleShare),
            Of(r => r.Ticks / 60.0), Of(r => Share(r.PartyIdle, r.PartyTurns)));
    }

    // ---- Turns ----

    /// <param name="battles">Each battle's turns of the group, a battle with none among them too.</param>
    private static TurnMeasures? Measure(IEnumerable<IReadOnlyList<EnemyTurn>> battles)
    {
        var each = battles.Where(b => b.Count > 0).ToList();
        var turns = each.SelectMany(b => b).ToList();
        if (turns.Count == 0)
            return null;
        Estimate Of(Func<EnemyTurn, bool> part, Func<EnemyTurn, bool>? whole = null) =>
            Estimate.Share([.. each.Select(b => (b.Count(t => (whole?.Invoke(t) ?? true) && part(t)), whole is null ? b.Count : b.Count(whole)))]);
        var chosen = turns.Where(t => t.Opponents > 1 && t.Outcome is TurnOutcome.Attacked or TurnOutcome.CastAtParty).Where(t => t.Opponents > 1).ToList();
        var hurt = chosen.Where(t => t.LastHurter is not null).ToList();
        var runs = new double[5];
        foreach (var run in each.SelectMany(b => b.GroupBy(t => t.Slot)).SelectMany(Runs))
            runs[run switch { <= 3 => run - 1, <= 5 => 3, _ => 4 }] += run;
        var idle = Math.Max(1, runs.Sum());
        return new TurnMeasures(turns.Count, Of(t => t.Idle), Of(t => t.Outcome <= TurnOutcome.CastAtOwn),
            Enum.GetValues<TurnOutcome>().ToDictionary(o => o, o => Of(t => t.Outcome == o)),
            Enum.GetValues<IdleReason>().Where(r => r != IdleReason.None).ToDictionary(r => r, r => Of(t => t.Reason == r, t => t.Idle)),
            Of(t => t.CouldAct, t => t.Idle),
            turns.Where(t => t.Idle).GroupBy(t => t.Reason).ToDictionary(g => g.Key, g => g.Average(t => t.CouldAct ? 1.0 : 0)),
            [.. runs.Select(r => r / idle)], turns.Average(t => (double)t.Damage),
            Average(chosen, t => t.Nearest), Average(chosen, t => t.Weakest), Average(hurt, t => t.LastHurter == true),
            chosen.Count == 0 ? 0 : chosen.Average(t => 1.0 / t.Opponents));
    }

    private static double Average(List<EnemyTurn> turns, Func<EnemyTurn, bool> part) => turns.Count == 0 ? 0 : turns.Average(t => part(t) ? 1.0 : 0);

    private static IEnumerable<int> Runs(IEnumerable<EnemyTurn> turns)
    {
        var run = 0;
        foreach (var turn in turns)
        {
            if (turn.Idle)
            {
                run++;
                continue;
            }
            if (run > 0)
                yield return run;
            run = 0;
        }
        if (run > 0)
            yield return run;
    }

    // ---- Comparing ----

    private IEnumerable<Comparison> Compare(BalanceCell before, BalanceCell after)
    {
        yield return Compare(before, after, "all", [.. Indices()]);
        foreach (var stage in Enum.GetValues<FightStage>())
        {
            if (Indices().Where(i => _plan.Fights[i].Stage == stage).ToList() is { Count: > 0 } fights)
                yield return Compare(before, after, stage.ToString().ToLowerInvariant(), fights);
        }
    }

    private static Comparison Compare(BalanceCell before, BalanceCell after, string group, IReadOnlyList<int> fights)
    {
        Estimate Of(Func<FightResult, double> value) => Estimate.OfFights(fights.Select(i =>
            (IReadOnlyList<double>)[.. before.Fights[i].Zip(after.Fights[i], (a, b) => value(b) - value(a))]));
        // A change over the first's mean, which is known far better than the change is.
        Estimate Relative(Func<FightResult, double> value)
        {
            var mean = Estimate.OfFights(Values(before, fights, value)).Value;
            var change = Of(value);
            return mean == 0 ? default : new(change.Value / mean, change.Error / mean);
        }
        return new Comparison(before.Variant, after.Variant, before.Policy, group, Of(Won), Of(r => Share(r.Taken, r.PartyHp)),
            Relative(r => Share(r.Taken, r.PartyHp)), Relative(r => Share(r.Dealt, r.EnemyHp)), Of(r => r.Downed), Of(r => r.Rounds),
            Of(IdleShare), Of(r => IdleTurns(r)));
    }

    // ---- Out ----

    public string ToJson() => JsonSerializer.Serialize(new
    {
        _plan.Seeds, _plan.FirstSeed, _plan.Rested, Policies = _plan.Policies, Variants = _plan.VariantNames,
        Fights = _plan.Fights.Select((f, i) => new
        {
            f.Id, f.Stage, f.Level, f.Members,
            Results = _cells.Select(c => new { c.Variant, c.Policy, Measures = Measure(c, [i]), Turns = Measure(c.Fights[i].Select(r => r.Turns)) }),
        }),
        Cells, Comparisons,
    }, PluginJson.Options);

    /// <summary>A line a battle, for questions the report doesn't answer.</summary>
    public string ToCsv()
    {
        var text = new StringBuilder("variant,policy,fight,stage,seed,end,rounds,ticks,taken,dealt,partyHp,enemyHp,downed,members,enemies,enemyTurns,idleTurns,avoidableIdle,partyTurns,partyIdle\n");
        foreach (var cell in _cells)
        {
            for (var i = 0; i < cell.Fights.Count; i++)
            {
                for (var s = 0; s < cell.Fights[i].Count; s++)
                {
                    var r = cell.Fights[i][s];
                    text.Append(CultureInfo.InvariantCulture, $"{cell.Variant},{cell.Policy},{_plan.Fights[i].Id},{_plan.Fights[i].Stage},{_plan.FirstSeed + s},{r.End},{r.Rounds},{r.Ticks},{r.Taken},{r.Dealt},{r.PartyHp},{r.EnemyHp},{r.Downed},{r.Members},{r.Enemies},{r.Turns.Count},{IdleTurns(r)},{r.Turns.Count(t => t.Idle && t.CouldAct)},{r.PartyTurns},{r.PartyIdle}\n");
                }
            }
        }
        return text.ToString();
    }

    /// <param name="entities">How many entities' lines to print, by their turns.</param>
    public string ToText(int entities = 12)
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.AppendLine(line.ToString(CultureInfo.InvariantCulture));
        Line($"{_plan.Fights.Count} fights, {_plan.Seeds} seeds each from {_plan.FirstSeed}, the party {(_plan.Rested ? "rested" : "as it came")}. After ± is the standard error.");
        foreach (var cell in Cells)
        {
            Line($"");
            Line($"== {cell.Variant}, the party played by \"{cell.Policy}\"");
            Line($"{"",-14}{"fights",7}{"won",14}{"stale",8}{"taken",14}{"dealt",8}{"downed",8}{"rounds",8}{"e.turns",9}{"e.idle",8}{"idle",13}{"p.idle",8}");
            foreach (var (name, m) in cell.FightsBy.Prepend(new("all", cell.All)))
            {
                Line($"{name,-14}{m.Fights,7}{Percent(m.Won),14}{m.Stalemate.Value,8:P1}{Percent(m.TakenShare),14}{m.DealtShare.Value,8:P0}{m.Downed.Value,8:F2}{m.Rounds.Value,8:F1}{m.EnemyTurns.Value,9:F1}{m.Reprieves.Value,8:F1}{Percent(m.Idle),13}{m.PartyIdle.Value,8:P0}");
            }
            Line($"Seeds a fight to see, between two variants: {WinChange * 100:F0} points of wins {cell.SeedsForWins}, {DamageChange:P0} of damage taken {cell.SeedsForDamage}.");
            Line($"");
            Line($"{"enemies' turns",-32}{"turns",8}{"idle",14}{"attack",8}{"cast",7}{"own",6}{"swap",6}{"fled",6}{"held",6}{"avoidable",11}{"dmg/turn",9}");
            var shown = 0;
            foreach (var (name, m) in cell.TurnsBy.Prepend(new("all", cell.Turns)))
            {
                if (name.StartsWith("entity", StringComparison.Ordinal) && ++shown > entities)
                    break;
                double Of(TurnOutcome o) => m.Outcomes[o].Value;
                Line($"{(name.Length > 31 ? name[..31] : name),-32}{m.Turns,8}{Percent(m.Idle),14}{Of(TurnOutcome.Attacked),8:P0}{Of(TurnOutcome.CastAtParty),7:P0}{Of(TurnOutcome.CastAtOwn),6:P0}{Of(TurnOutcome.ChangedWeapon),6:P0}{Of(TurnOutcome.Fled),6:P0}{Of(TurnOutcome.Held),6:P0}{m.Avoidable.Value,11:P0}{m.DamagePerTurn,9:F1}");
            }
            Line($"");
            Line($"Why the idle turns came to nothing, and how many of each a real way round would have made something of:");
            foreach (var (reason, share) in cell.Turns.Reasons.Where(r => r.Value.Value > 0).OrderByDescending(r => r.Value.Value))
                Line($"  {reason,-24}{Percent(share),14}{cell.Turns.AvoidableFor.GetValueOrDefault(reason),8:P0}");
            var runs = cell.Turns.Runs;
            Line($"Idle turns in runs of 1, 2, 3, 4-5, 6+: {runs[0]:P0}, {runs[1]:P0}, {runs[2]:P0}, {runs[3]:P0}, {runs[4]:P0}");
            Line($"Targets, with a choice: the nearest {cell.Turns.Nearest:P0}, the weakest {cell.Turns.Weakest:P0}, the last to hurt it {cell.Turns.LastHurter:P0}; at random {cell.Turns.ByChance:P0}");
        }
        foreach (var pair in Comparisons.GroupBy(c => (c.Before, c.After, c.Policy)))
        {
            Line($"");
            Line($"== {pair.Key.After} less {pair.Key.Before}, the party played by \"{pair.Key.Policy}\"; * where 0 is outside the 95% interval");
            Line($"{"",-8}{"won",18}{"damage taken",18}{"damage dealt",18}{"downed",16}{"rounds",16}{"idle share",18}{"idle turns",16}");
            foreach (var c in pair)
                Line($"{c.Group,-8}{Change(c.Won),18}{Change(c.TakenChange),18}{Change(c.DealtChange),18}{Plain(c.Downed),16}{Plain(c.Rounds),16}{Change(c.Idle),18}{Plain(c.Reprieves),16}");
        }
        return text.ToString();
    }

    private static string Percent(Estimate e) => string.Create(CultureInfo.InvariantCulture, $"{e.Value * 100:F1}±{e.Error * 100:F1}%");

    private static string Change(Estimate e) => string.Create(CultureInfo.InvariantCulture, $"{e.Value * 100:+0.0;-0.0;0.0}±{e.Error * 100:F1}%{(e.Clear ? "*" : " ")}");

    private static string Plain(Estimate e) => string.Create(CultureInfo.InvariantCulture, $"{e.Value:+0.00;-0.00;0.00}±{e.Error:F2}{(e.Clear ? "*" : " ")}");
}
