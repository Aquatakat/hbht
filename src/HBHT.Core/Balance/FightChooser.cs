using System.Globalization;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Balance;

/// <summary>
/// Chooses the fights worth measuring from all those the bot met (docs/systems/battle-balance.md#the-fights): it adds an encounter for each
/// kind of enemy the bot never met, leaves out the fights that say nothing, and takes a spread of the rest. The same fights and plugins
/// always give the same choice.
/// </summary>
public static class FightChooser
{
    /// <summary>The seeds a fight is tried with by each policy, to see whether its party can win it at all.</summary>
    public const int TrialSeeds = 8;

    /// <summary>
    /// An encounter of the base data for each entity that fights in one and that the bot never fought: the party is as it was at the bot's fight
    /// nearest to it on the same map set, the later of two as near, or at the last of all for a map set it never fought on.
    /// </summary>
    public static IReadOnlyList<Fight> Unmet(PluginSet plugins, IReadOnlyList<Fight> met)
    {
        var known = met.SelectMany(f => f.Setup.Enemies).Select(e => e.Entity).ToHashSet();
        var at = met.Select(f => f.Setup.Place is { } p ? plugins.TryGet<ChunkRecord>(p) : null).ToList();
        var added = new List<Fight>();
        foreach (var chunk in plugins.All<ChunkRecord>("chunk").OrderBy(c => c.Id.Key, StringComparer.Ordinal))
        {
            foreach (var party in chunk.Objects.OfType<PartyObject>())
            {
                // Those who'd only fight by a conversation's choice are townsfolk, not a fight the game has.
                if (party is not EncounterObject || !party.Fighters.Any(e => !known.Contains(e.Entity) && Fights(plugins, e.Entity)))
                    continue;
                known.UnionWith(party.Fighters.Select(e => e.Entity));
                var near = Enumerable.Range(0, met.Count).Where(i => at[i]?.MapSet == chunk.MapSet)
                    .OrderBy(i => Math.Max(Math.Abs(at[i]!.Row - chunk.Row), Math.Abs(at[i]!.Column - chunk.Column))).ThenByDescending(i => i)
                    .Select(i => met[i]).FirstOrDefault() ?? met[^1];
                var id = chunk.ObjectId(party);
                var setup = BattleSetup.WithParty(BattleSource.Wanderer, id, party, chunk.Id, chunk.Terrain, ambush: false);
                added.Add(near with
                {
                    Id = string.Create(CultureInfo.InvariantCulture, $"{met.Count + added.Count + 1:000} {id.Key}"),
                    Setup = FightSetup.Of(setup), LeftOut = null,
                });
            }
        }
        return added;
    }

    private static bool Fights(PluginSet plugins, RecordId entity) => plugins.TryGet<EntityRecord>(entity)?.Sheet is not null;

    /// <summary>How much farther through the run each try of <see cref="Stronger"/> takes a party from, as shares of the run's fights; the last is its end.</summary>
    public static IReadOnlyList<float> Later { get; } = [0.1f, 0.2f, 0.4f, 1];

    /// <summary>
    /// A fight nobody won, with the party the bot had later in its run: it walks into places a player would come back to, and hardly trains. The
    /// fight's stage is then the later party's.
    /// </summary>
    /// <param name="by">How much later, of <see cref="Later"/>.</param>
    public static Fight Stronger(IReadOnlyList<Fight> met, Fight fight, float by)
    {
        var from = Enumerable.Range(0, met.Count).Last(i => met[i].Tick <= fight.Tick);
        var party = met[Math.Min(met.Count - 1, from + (int)(met.Count * by))];
        return fight with { Save = party.Save, Stage = party.Stage, Level = party.Level, Members = party.Members, PartyOf = party.Id };
    }

    /// <summary>
    /// The fights with why each left out is (<see cref="Fight.LeftOut"/>): <paramref name="most"/> are taken, as many of each stage, one after another, each the
    /// one that adds the most of what the taken ones have least of: its enemies' kinds and styles, how many there are, whether they were
    /// upon the party, and a result that isn't certain, which can change either way.
    /// </summary>
    /// <param name="trial">Each fight's results over a few seeds, by both policies.</param>
    public static IReadOnlyList<Fight> Choose(IReadOnlyList<Fight> fights, IReadOnlyList<IReadOnlyList<FightResult>> trial, int most)
    {
        var why = fights.Select(f => f.LeftOut).ToList();
        var places = new HashSet<(FightStage, RecordId)>();
        for (var i = 0; i < fights.Count; i++)
        {
            if (why[i] is null && fights[i].Setup.Party is { } party && !places.Add((fights[i].Stage, party)))
                why[i] = "the same encounter again";
            else if (why[i] is null && trial[i].All(r => r.End != FightEnd.Won))
                why[i] = "never won, even by the party of the run's end";
        }
        var features = fights.Select((f, i) => Features(f, trial[i])).ToList();
        var counts = new Dictionary<string, int>();
        var taken = new HashSet<int>();
        var each = Enum.GetValues<FightStage>().Length;
        for (var n = 0; n < most; n++)
        {
            var stage = (FightStage)(n % each);
            var best = Enumerable.Range(0, fights.Count).Where(i => why[i] is null && !taken.Contains(i) && fights[i].Stage == stage)
                .Select(i => (Index: i, Worth: features[i].Sum(x => 1.0 / (1 + counts.GetValueOrDefault(x))) / Math.Sqrt(features[i].Count)))
                .OrderByDescending(x => x.Worth).ThenBy(x => x.Index).Select(x => (int?)x.Index).FirstOrDefault();
            if (best is not { } index)
                continue;
            taken.Add(index);
            foreach (var feature in features[index])
                counts[feature] = counts.GetValueOrDefault(feature) + 1;
        }
        return [.. fights.Select((f, i) => f with { LeftOut = why[i] ?? (taken.Contains(i) ? null : "like others that are in") })];
    }

    private static HashSet<string> Features(Fight fight, IReadOnlyList<FightResult> trial)
    {
        var found = new HashSet<string>
        {
            $"{fight.Stage} {BalanceReport.Crowd((int)Math.Round(trial.Average(r => r.Enemies)))}",
            fight.Setup.Ambush ? "ambush" : "met",
        };
        foreach (var turn in trial.SelectMany(r => r.Turns))
        {
            found.Add(turn.Entity.ToString());
            found.Add($"{turn.Style}");
        }
        var won = trial.Average(r => r.End == FightEnd.Won ? 1.0 : 0);
        if (won is > 0.1 and < 0.9)
            found.Add($"{fight.Stage} open");
        return found;
    }
}
