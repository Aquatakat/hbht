using HBHT.Core.Characters;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>
/// A round's turns (<c>Combat.Current</c>'s <c>+0x30</c>, <c>TurnOrder</c>, <c>turn.cpp</c>): the combatants' slots in the
/// order they act, and the turn now. <see cref="Build"/> ports <c>TurnOrder.Build</c>.
/// </summary>
public sealed class TurnOrder
{
    private readonly List<int> _turns = [];

    /// <summary>The round's turns, as combatants' slots (<c>+0x38</c>).</summary>
    public IReadOnlyList<int> Turns => _turns;

    /// <summary>The turn now (<c>+0x31</c>).</summary>
    public int Now { get; internal set; }

    /// <summary>Whose turn comes after this one in the round, by slot, of those who can take one as things stand. Null for the round's last, as the next one's order isn't drawn yet.</summary>
    public int? Next(Battle battle)
    {
        for (var i = Now + 1; i < _turns.Count; i++)
        {
            if (battle.Slots[_turns[i]] is { Active: true, Gone: false, Sheet.IsDead: false })
                return _turns[i];
        }
        return null;
    }

    /// <summary>The alternation toggle (<c>+0x34</c>): a band with an alternate (1.0's 18–24 and 30–34) takes it while it's set.</summary>
    public bool Toggle { get; internal set; }

    /// <summary>
    /// The turns a round a <b>base</b> <paramref name="value"/> of <paramref name="stat"/> gives (<c>Combatant.TurnsPerRound</c>,
    /// <c>0x8005F4D0</c>), by the last of the stat's bands it reaches (<see cref="StatRecord.Turns"/>, docs/systems/combat.md#a-turn); none under the first.
    /// 1.0's are Dexterity's: none at 0, 1 below 18, 1 or 2 by the toggle to 24, 2 to 29, 2 or 3 by the toggle to 34, and 3 from 35.
    /// The base is capped, as the original's (<c>Stats.Base</c>, <c>0x8007B4D0</c>), at 30 in the data, so 35 isn't reached.
    /// </summary>
    public static int TurnsPerRound(StatRecord stat, int value, bool toggle) =>
        stat.Turns?.LastOrDefault(b => b.From <= value) is not { } band ? 0 : toggle ? band.Alternate ?? band.Turns : band.Turns;

    /// <summary>
    /// Builds the round's turns (<c>TurnOrder.Build</c>, <c>0x8006A16C</c>): of the combatants alive and in play, counting
    /// those able to act, each that can act has its turns a round, by the stat the combat record names
    /// (<see cref="RoundRules.TurnsBy"/>). Every last turn comes first (1.0's third), then the one before it, down to
    /// every first, each group in random order: a slot drawn from all of them (<c>Rng.Range</c>) until each of the group's
    /// is drawn, drawing again on one not in it. Before them, with the toggle set, one turn for each with none.
    /// </summary>
    public void Build(Battle battle, IRandom random)
    {
        var n = battle.InPlay;
        var by = Stat.TryOf(battle.Rules.Round.TurnsBy);
        var turns = new int[n];
        var none = new bool[n];
        int all = 0, party = 0, enemies = 0, most = 0;
        for (var i = 0; i < n; i++)
        {
            if (battle.Slots[i] is not { } c || c.Sheet.IsDead || c.Flags.HasFlag(CombatantFlags.Gone))
                continue;
            all++;
            if (i < battle.PartySize)
                party++;
            else
                enemies++;
            if (!c.Active)
                continue;
            turns[i] = by is { } stat ? TurnsPerRound(c.Sheet.Rules[stat], c.Sheet.Stats.Base(stat), Toggle) : 0;
            most = Math.Max(most, turns[i]);
            none[i] = turns[i] == 0 && Toggle;
        }
        battle.ActiveCounts = (all, party, enemies);
        _turns.Clear();
        Draw(none);
        for (var turn = most; turn > 0; turn--)
            Draw([.. turns.Select(t => t >= turn)]);
        Now = 0;

        void Draw(bool[] group)
        {
            for (var left = group.Count(t => t); left > 0;)
            {
                var i = random.Range(0, n - 1);
                if (!group[i])
                    continue;
                _turns.Add(i);
                group[i] = false;
                left--;
            }
        }
    }

    /// <summary>The combatant whose turn it is, or null with none.</summary>
    public Combatant? Current(Battle battle) => Now < _turns.Count ? battle.Slots[_turns[Now]] : null;
}
