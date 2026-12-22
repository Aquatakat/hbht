using System.Text.Json;
using HBHT.Core.Combat;
using HBHT.Core.Headless;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Balance;

/// <summary>What a fight's battle starts from (<see cref="BattleSetup"/>), less what only its rewards read, as a fight set keeps it.</summary>
public sealed record FightSetup(
    BattleSource Source,
    RecordId? Place,
    RecordId? Terrain,
    RecordId? Party,
    IReadOnlyList<PartyEnemy> Enemies,
    RecordId? Arena,
    bool Ambush,
    bool CutScene,
    RecordId? EncounterFlag,
    int Approach,
    int Pace,
    int Fewest,
    int Most,
    BattleRules? Rules)
{
    public static FightSetup Of(BattleSetup s) => new(s.Source, s.Place, s.Terrain, s.Party, s.Enemies, s.Arena, s.Ambush, s.CutScene,
        s.EncounterFlag, s.Approach, s.Pace, s.Size.Min, s.Size.Max, s.Rules);

    public BattleSetup ToSetup() => new(Source, Place, Terrain, Party, Enemies ?? [], Arena, Ambush, CutScene, EncounterFlag, Approach, Pace)
    {
        Size = (Fewest, Most), Rules = Rules,
    };
}

/// <summary>How far through the game a fight comes, by when the bot's run met it.</summary>
public enum FightStage
{
    Early,
    Middle,
    Late,
}

/// <summary>
/// A fight to measure: a battle the playthrough bot met on its way to the ending, with the game as it stood when it was cued.
/// </summary>
/// <param name="Id">Its name in the set: its place in the run, and the encounter's or the script's.</param>
/// <param name="Save">The save as the battle was cued, a file beside the set.</param>
/// <param name="Tick">The run's tick.</param>
/// <param name="Level">The party's average level.</param>
/// <param name="Members">The party, for people to read.</param>
/// <param name="LeftOut">Why it isn't measured, or null.</param>
/// <param name="PartyOf">The later fight whose party it's fought with, where the bot came too weak to win (<see cref="FightChooser.Stronger"/>).</param>
public sealed record Fight(string Id, string Save, long Tick, FightStage Stage, int Level, string Members, FightSetup Setup, string? LeftOut = null,
    string? PartyOf = null);

/// <summary>
/// The fights a balance run plays (docs/systems/battle-balance.md#the-fights): <c>fights.json</c> and the saves beside it, made by
/// <see cref="FightCollector"/> from the bot's run. They hold what the ROM's data came to, so they stay out of the repository.
/// </summary>
public sealed class FightSet(string folder, IReadOnlyList<Fight> fights)
{
    /// <summary>The fights with those left out marked, and the bot's own alone, as it met them, which a choice is made from.</summary>
    public const string FileName = "fights.json", MetFileName = "met.json";

    public string Folder { get; } = folder;

    public IReadOnlyList<Fight> Fights { get; } = fights;

    public static FightSet Read(string folder, string file = FileName)
    {
        var path = Path.Combine(folder, file);
        if (!File.Exists(path))
            throw new FileNotFoundException($"There's no {file} in {Path.GetFullPath(folder)}: hbht-cli battle fights makes them.");
        return new FightSet(folder, JsonSerializer.Deserialize<List<Fight>>(File.ReadAllText(path), PluginJson.Options)
            ?? throw new InvalidDataException($"{path} holds no fights."));
    }

    public void Write(string file = FileName)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, file), JsonSerializer.Serialize(Fights, PluginJson.Options));
    }

    /// <summary>A fight's save, as it was written.</summary>
    public string SaveOf(Fight fight) => File.ReadAllText(Path.Combine(Folder, fight.Save));
}

/// <summary>
/// Keeps every battle a host cues, with the game's save as it was cued, while <paramref name="inner"/> plays them: put over the bot's
/// <see cref="BattlePilot"/> for its run to the ending, it gives the fights a player meets there and a party as strong as theirs. The
/// pilot's replay of a battle lost is the same setup cued again, and isn't kept twice.
/// </summary>
public sealed class FightCollector(IBattlePolicy inner, string folder) : IBattlePolicy
{
    private readonly List<Fight> _fights = [];
    private BattleSetup? _last;

    public IReadOnlyList<Fight> Fights => _fights;

    public void Cued(HeadlessHost host, BattleSetup setup)
    {
        if (!ReferenceEquals(setup, _last) && host.Session.NotePlace())
        {
            var number = _fights.Count + 1;
            var name = setup.Party?.Key ?? $"{setup.Source.ToString().ToLowerInvariant()}{(setup.EncounterFlag is { } flag ? $" {flag.Key}" : "")}";
            var file = $"fight-{number:000}.sav";
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, file), SaveFile.Serialize(host.Game.Save()));
            var party = host.Game.Party;
            _fights.Add(new Fight($"{number:000} {name}", file, host.Clock.Ticks, FightStage.Early,
                (int)Math.Round(party.Members.Average(m => m.Level)),
                string.Join(", ", party.Members.Select(m => $"{m.Name} {m.Level}")), FightSetup.Of(setup)));
        }
        _last = setup;
        inner.Cued(host, setup);
    }

    public void Begin(HeadlessHost host, Battle battle) => inner.Begin(host, battle);

    public Controls.PlayerInput Tick(HeadlessHost host, Battle battle) => inner.Tick(host, battle);

    public void End(HeadlessHost host, Battle battle)
    {
        // The Goblin Ambush, whose loss the story goes on from, and the Shadow's battle, which a merge ends and no blow can.
        if (battle.Unbeatable is not null || battle.Outcome == BattleOutcome.Spared)
            LeaveOut("the story means it to be lost, or no blow can win it");
        inner.End(host, battle);
    }

    private void LeaveOut(string why)
    {
        if (_fights.Count > 0)
            _fights[^1] = _fights[^1] with { LeftOut = why };
    }

    /// <summary>
    /// The fights as a set, each a third of the run's fights a <see cref="FightStage"/>: by its order, since levels rise with it and a
    /// fight's number says where in the story it is.
    /// </summary>
    public FightSet ToSet() => new(folder, [.. _fights.Select((f, i) => f with { Stage = (FightStage)Math.Min(2, i * 3 / _fights.Count) })]);
}
