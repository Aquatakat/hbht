using System.Numerics;
using HBHT.Plugins;

namespace HBHT.Core.Combat;

public enum DeedKind
{
    Struck,
    Shot,
    Threw,
    Cast,
    Helped,
}

/// <summary>Something someone did to someone in the battle, in plain sight, with the number that showed over their head.</summary>
/// <param name="Turn">Which turn of the battle's it was.</param>
/// <param name="Harm">The hit points it took.</param>
/// <param name="Share">The share of a whole life that was, as the bar fell.</param>
/// <param name="Hostile">It was done to the other side.</param>
/// <param name="TargetSide">Which side it was done to (<see cref="Combatant.Hostile"/>).</param>
/// <param name="Distance">How far apart they stood.</param>
/// <param name="Several">It caught more than one.</param>
/// <param name="School">The spell's school, for a cast.</param>
/// <param name="Near">Who was near enough to see it for themselves, by slot, a bit each.</param>
public sealed record Deed(int Turn, int Actor, int Target, DeedKind Kind, int Harm, float Share, bool Felled, bool FelledLeader, bool Hostile, bool TargetSide, float Distance, bool Several,
    RecordId? School, int Near)
{
    /// <summary>Whether it was done from out of the target's reach.</summary>
    public bool Afar => Kind != DeedKind.Struck && Distance > 3;

    /// <summary>A spell or a flask that frightens at first sight.</summary>
    public bool Great => Hostile && Kind is DeedKind.Cast or DeedKind.Threw && (Several || Share >= 1f / 3);

    public bool SeenBy(int slot) => (Near >> slot & 1) != 0;
}

/// <summary>
/// The battle's deeds as they're done (docs/systems/combat-minds.md#what-it-knows), which every mind remembers its own part of. They're
/// kept under either AI, so one switched to in a battle has eyes; they draw nothing and change nothing.
/// </summary>
public sealed class Deeds
{
    private readonly List<Deed> _all = [];

    public IReadOnlyList<Deed> All => _all;

    public void Add(Deed deed)
    {
        // A second target in one turn: both, and any before them, were caught by the one spell or flask.
        if (deed.Kind is DeedKind.Cast or DeedKind.Threw)
        {
            for (var i = _all.Count - 1; i >= 0 && _all[i].Turn == deed.Turn; i--)
            {
                if (_all[i].Actor != deed.Actor || _all[i].Kind != deed.Kind || _all[i].Target == deed.Target || _all[i].Hostile != deed.Hostile)
                    continue;
                _all[i] = _all[i] with { Several = true };
                deed = deed with { Several = true };
            }
        }
        _all.Add(deed);
    }

    /// <summary>A reserve has taken a fallen one's slot: what the fallen did and had done to it is no word on the newcomer.</summary>
    public void Taken(int slot)
    {
        for (var i = 0; i < _all.Count; i++)
        {
            var d = _all[i];
            if (d.Actor == slot || d.Target == slot || d.SeenBy(slot))
                _all[i] = d with { Actor = d.Actor == slot ? -1 : d.Actor, Target = d.Target == slot ? -1 : d.Target, Near = d.Near & ~(1 << slot) };
        }
    }
}

/// <summary>
/// What one combatant knows of the others' doings: a dull one what was done to it and by it, one of middling wits what it was near enough to
/// see too, a clever one all its side has seen.
/// </summary>
public sealed class Knowledge
{
    private readonly int _me;
    private readonly bool _dull;
    private readonly List<Deed> _known = [];

    /// <param name="since">The turn it last took: what was done after it is new to it.</param>
    public Knowledge(Deeds deeds, int me, Temper temper, int since)
    {
        (_me, _dull) = (me, temper.Dull);
        foreach (var d in deeds.All)
        {
            if (d.Target == me || d.Actor == me || temper.Clever || !_dull && d.SeenBy(me))
                _known.Add(d);
            // Someone falling beside it, or its leader, the dullest sees. What it did itself, it did in that last turn.
            if ((d.Turn > since || d.Turn == since && d.Actor == me) && (d.Target == me || d.Actor == me || d.SeenBy(me) || d.FelledLeader || temper.Clever))
                News.Add(d);
        }
    }

    /// <summary>What has been done since it last had a turn, that it saw or felt, and what it did in that turn.</summary>
    public List<Deed> News { get; } = [];

    /// <summary>All it goes by, the oldest first.</summary>
    public IReadOnlyList<Deed> Known => _known;

    /// <summary>The blows that hurt it since its last turn.</summary>
    public IEnumerable<Deed> Hurts => News.Where(d => d.Target == _me && d.Hostile && d.Harm > 0);

    /// <summary>Who last hurt it, or −1.</summary>
    public int LastHurter => _known.LastOrDefault(d => d.Target == _me && d.Hostile && d.Harm > 0)?.Actor ?? -1;

    /// <summary>
    /// The hit points someone's acts take, from what it knows of them and, before it knows anything, a guess: a dull one goes by the last
    /// that hurt it, anyone else by them all.
    /// </summary>
    public float HarmBy(int slot, float guess)
    {
        var (sum, n) = (guess, 1);
        foreach (var d in _known)
        {
            if (d.Actor != slot || !d.Hostile)
                continue;
            if (_dull && d.Harm > 0)
                (sum, n) = (d.Harm, 1);
            else if (!_dull)
                (sum, n) = (sum + d.Harm, n + 1);
        }
        return sum / n;
    }

    /// <summary>A whole life of someone's in hit points, from how far their bar fell for the number that showed; null before it has seen one.</summary>
    public float? LifeOf(int slot) => _known.LastOrDefault(d => d.Target == slot && d is { Harm: > 0, Share: > 0 }) is { } d ? d.Harm / d.Share : null;

    /// <summary>How its own blows at someone have gone.</summary>
    public (int Tried, int Landed, int Harm) TriesAt(int slot)
    {
        var (tried, landed, harm) = (0, 0, 0);
        foreach (var d in _known)
        {
            if (d.Actor == _me && d.Target == slot && d.Hostile && d.Kind is DeedKind.Struck or DeedKind.Shot)
                (tried, landed, harm) = (tried + 1, landed + (d.Harm > 0 ? 1 : 0), harm + d.Harm);
        }
        return (tried, landed, harm);
    }

    /// <summary>The farthest someone has been seen to hurt anyone from.</summary>
    public float ReachOf(int slot) => _known.Where(d => d.Actor == slot && d.Hostile && d.Afar).Select(d => d.Distance).DefaultIfEmpty(0).Max();

    /// <summary>Whether someone has been seen to catch several at once.</summary>
    public bool Blasts(int slot) => _known.Any(d => d.Actor == slot && d is { Hostile: true, Several: true });

    /// <summary>Whether anyone has been seen to catch several of a side at once.</summary>
    public bool AnyBlasts(bool side) => _known.Any(d => d is { Hostile: true, Several: true } && d.TargetSide == side);

    public bool Casts(int slot) => _known.Any(d => d.Actor == slot && d.Kind == DeedKind.Cast);

    public bool Heals(int slot) => _known.Any(d => d.Actor == slot && d.Kind == DeedKind.Helped);

    /// <summary>Whether anyone has been seen to cast from a school at a side.</summary>
    public bool Seen(RecordId school, bool side) => _known.Any(d => d.School == school && d.Hostile && d.TargetSide == side);

    /// <summary>How many times it has cast from a school at a foe.</summary>
    public int OwnCasts(RecordId school, int slot) => _known.Count(d => d.Actor == _me && d.Hostile && d.Target == slot && d.School == school);

    /// <summary>How many times it has cast from a school at its own side.</summary>
    public int OwnCasts(RecordId school) => _known.Count(d => d.Actor == _me && !d.Hostile && d.School == school);
}
