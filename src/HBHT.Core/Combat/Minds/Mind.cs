using System.Globalization;
using System.Numerics;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Combat;

/// <summary>Why a combatant holds back by choice (docs/systems/combat-minds.md#held-turns).</summary>
public enum HeldReason
{
    /// <summary>It has been hurt, or has seen a friend fall, and gives ground.</summary>
    Shaken,

    /// <summary>It stops at the edge of its opponents' reach.</summary>
    Wary,

    /// <summary>Its friends are round whoever it's after, and it waits behind them.</summary>
    NoRoom,

    /// <summary>A dull one can't choose between two.</summary>
    Dithers,

    /// <summary>It's alone, and goes back to its friends.</summary>
    Regroups,

    /// <summary>An archer or a caster has no shot it dares, and waits for one.</summary>
    Bides,

    /// <summary>At grips, a heavy blow or its leader's fall has staggered it, and its turn is gone.</summary>
    Reels,
}

public enum PlanKind
{
    Strike,
    Shoot,
    Cast,

    /// <summary>It takes its other weapon in hand, which spends the turn.</summary>
    Swap,

    /// <summary>It goes toward someone it can't get at this turn.</summary>
    Approach,

    /// <summary>It holds back by choice.</summary>
    Hold,

    /// <summary>It can do nothing.</summary>
    Nothing,
}

/// <summary>Something a combatant could do with its turn, and what it makes of it.</summary>
/// <param name="Target">Whom to, by slot, or −1.</param>
/// <param name="Place">Where from.</param>
/// <param name="Score">What it's worth to it: the harm it does less what it invites, in lives.</param>
/// <param name="Asks">The resolve it asks.</param>
public sealed record Plan(PlanKind Kind, int Target, Spot Place, float Score, float Asks = 0)
{
    public SpellMeans? Spell { get; init; }

    /// <summary>A placed spell's middle.</summary>
    public Vector2 Centre { get; init; }

    /// <summary>An approach's walk, already cut to the turn's.</summary>
    public Way? Leg { get; init; }

    public HeldReason? Reason { get; init; }

    /// <summary>Where one that holds back looks, one after another.</summary>
    public IReadOnlyList<Vector2> Looks { get; init; } = [];

    /// <summary>From behind its target.</summary>
    public bool Behind { get; init; }
}

/// <summary>One decision as it was come to, for telling (docs/systems/battle-balance.md#a-battle-told).</summary>
/// <param name="Knows">What it knows of its foes, in words.</param>
/// <param name="Why">What moved its resolve since its last turn, in words.</param>
/// <param name="Plans">The best of what it weighed, the best first.</param>
/// <param name="Chosen">What it does.</param>
public sealed record Thought(Combatant Who, Temper Temper, float Resolve, string Knows, string Why, IReadOnlyList<Plan> Plans, Plan Chosen);

/// <summary>
/// One combatant's mind under the Enhanced battle AI (docs/systems/combat-minds.md): what it carries from turn to turn, and how it
/// decides. It's given a <see cref="MindScene"/> and nothing else, so what it does can only come from what's there.
/// </summary>
public sealed class Mind
{
    /// <summary>How far a foe it knows nothing of is taken to walk and still strike.</summary>
    public const float Stride = 7;

    /// <summary>The share of its own life a stranger's blow is guessed to take.</summary>
    private const float StrangersBlow = 0.15f;

    /// <summary>What felling someone is worth beyond the harm.</summary>
    private const float Finish = 0.35f;

    /// <summary>A plan worth less than this share of the best isn't one to fall back on.</summary>
    private const float Settles = 0.4f;

    /// <summary>How much of the harm that holding back would lay it open to a plan isn't asked for.</summary>
    private const float Spares = 0.5f;

    /// <summary>
    /// The most ground one that holds back gives, in units: enough to see, and little enough that whoever drove it back gets something for it.
    /// A side that keeps running from a party is no reprieve but a chase.
    /// </summary>
    private const float GivesGround = 2.5f;

    /// <summary>What a boss's resolve has over another's, and the share of what a plan asks that it asks of a boss: it seldom holds back.</summary>
    private const float BossResolve = 0.4f, BossAsks = 0.35f;

    /// <summary>What it has lost and won of its resolve: 0 is as it came.</summary>
    public float Heart { get; private set; }

    /// <summary>How many turns running it has held back by choice.</summary>
    public int Holding { get; private set; }

    /// <summary>The battle's turn it last took.</summary>
    public int LastTurn { get; private set; } = -1;

    /// <summary>It joins at the battle's <paramref name="turn"/>: what came before is no news to it.</summary>
    internal void Joins(int turn) => LastTurn = turn;

    /// <summary>What it's about, between its walk and what it walks to do.</summary>
    internal Plan? Plan { get; set; }

    private bool _spent, _shot, _awed, _dithered, _swapped, _hadCompany, _reeled;

    /// <summary>The heaviest blow since its last turn, as a share of its life, and whose; and who felled its leader since, or −1.</summary>
    private (float Share, int By) _blow;
    private int _bereft;

    // The decision going on.
    private MindScene _s = null!;
    private Dictionary<int, float> _threat = [];
    private readonly List<string> _why = [];
    private float _resolve;

    private MindSelf Self => _s.Self;
    private MindRules Rules => _s.Rules;
    private float Wits => _s.Temper.Wits;
    private IEnumerable<Seen> Foes => _s.Others.Where(o => o.Foe);
    private IEnumerable<Seen> Friends => _s.Others.Where(o => !o.Foe);
    private Spot Here => _s.Places[0];

    /// <summary>Its resolve now, as its last decision had it.</summary>
    public float Resolve => _resolve;

    /// <summary>Decides a turn, the battle's <paramref name="turn"/>.</summary>
    public (Plan Chosen, IReadOnlyList<Plan> Weighed, string Why) Decide(MindScene scene, int turn)
    {
        _s = scene;
        _why.Clear();
        _threat = Foes.ToDictionary(f => f.Slot, Threat);
        _resolve = Steady();
        var plans = Weigh();
        var chosen = Dare(plans);
        LastTurn = turn;
        Holding = chosen.Kind == PlanKind.Hold ? Holding + 1 : 0;
        _reeled = chosen.Reason == HeldReason.Reels;
        _dithered = chosen.Reason == HeldReason.Dithers;
        _swapped = chosen.Kind == PlanKind.Swap;
        _shot = chosen.Kind == PlanKind.Shoot;
        _spent = chosen.Spell?.Use == SpellUse.Harm;
        return (chosen, plans, string.Join(", ", _why));
    }

    // ---- Resolve ----

    /// <summary>
    /// Its resolve as its turn comes: its morale's, what it has lost and won since, and who's beside it. The fearless lose none.
    /// </summary>
    private float Steady()
    {
        var hurt = 0f;
        (_blow, _bereft) = ((0, -1), -1);
        foreach (var d in _s.Knows.Hurts)
        {
            hurt += d.Harm;
            if ((float)d.Harm / Self.Life > _blow.Share)
                _blow = ((float)d.Harm / Self.Life, d.Actor);
        }
        if (hurt > 0)
            Move(-Rules.Hurt * (1.4f - 0.8f * _s.Temper.Might) * hurt / Self.Life, "hurt");
        else
            Heart *= 1 - Rules.Recovery;
        if (Holding > 0 && (hurt == 0 || _reeled))
            Move(Rules.Gathers, "gathers itself");
        foreach (var d in _s.Knows.News)
        {
            if (d.Actor == Self.Slot && d is { Hostile: true, Harm: > 0 })
                Move(d.Felled ? 2 * Rules.Success : Rules.Success, d.Felled ? "felled one" : "landed a blow");
            else if (d.Felled && d.Target != Self.Slot && d.TargetSide == Self.Side)
            {
                if (d.FelledLeader)
                    _bereft = d.Actor;
                Move(-(d.FelledLeader ? Rules.LeaderFelled : d.SeenBy(Self.Slot) ? Rules.FriendFelled : 0), d.FelledLeader ? "its leader fell" : "a friend fell");
            }
            if (d.Great && d.TargetSide == Self.Side && !_awed && (d.Target == Self.Slot || d.SeenBy(Self.Slot)))
            {
                _awed = true;
                Move(-Rules.GreatSpell, "a great spell");
            }
        }
        if (Self.Fearless)
            Heart = Math.Max(0, Heart);
        Heart = Math.Clamp(Heart, -1, 0.3f);

        var beside = Friends.Where(f => Vector2.Distance(f.At, Self.At) <= Rules.Near).ToList();
        var company = Math.Min(3, beside.Count + beside.Count(f => f.Leads));
        _hadCompany |= company > 0;
        var alone = company == 0 && _hadCompany && !Self.Fearless;
        if (alone)
            _why.Add("alone");
        return Rules.Resolve + Rules.ResolvePerMorale * Math.Clamp(Self.Morale, 0, 12) + 0.2f * (_s.Temper.Might - 0.5f) + Heart
            + (alone ? -2 : company) * Rules.Company + (Self.Boss ? BossResolve : 0);
    }

    private void Move(float by, string why)
    {
        if (by == 0 || by < 0 && Self.Fearless)
            return;
        Heart += by;
        _why.Add(string.Create(CultureInfo.InvariantCulture, $"{why} {by:+0.00;-0.00}"));
    }

    // ---- What there is to fear ----

    /// <summary>
    /// The share of its own life a foe's turn is likely to take: by what's in its hand until it has seen it at work. A dull one doesn't
    /// look ahead, and fears a stranger half as much.
    /// </summary>
    private float Threat(Seen foe)
    {
        var guess = StrangersBlow * Self.Life * (0.6f + 0.1f * Math.Clamp(foe.Weapon?.Damage ?? 0, 0, 8)) * (_s.Temper.Dull ? 0.5f : 1);
        return _s.Knows.HarmBy(foe.Slot, guess) / Self.Life;
    }

    /// <summary>The harm it would lay itself open to at a place, in lives, by the end of the round: whoever could get at it there.</summary>
    private float Open(Vector2 at)
    {
        var sum = 0f;
        foreach (var foe in Foes)
        {
            if (foe.Held)
                continue;
            var distance = Vector2.Distance(at, foe.At);
            var near = foe.Reach + 0.2f;
            // Someone at grips with another isn't free to come.
            var far = near + (foe.Engaged ? 1 : Stride);
            var share = distance <= near ? 1 : distance <= far ? 0.6f : 0;
            var shoots = Math.Max(foe.Weapon is { Range: > 0 } w ? w.Range : 0, _s.Knows.ReachOf(foe.Slot));
            if (distance <= shoots)
                share = Math.Max(share, 0.5f);
            sum += share * _threat[foe.Slot];
        }
        // Once it has seen several caught at once, the wiser keep apart.
        if (Wits > 0.3f && _s.Knows.AnyBlasts(Self.Side))
            sum += Wits * 0.06f * Friends.Count(f => Vector2.Distance(f.At, at) < 3.5f);
        return sum;
    }

    // ---- What there is to do ----

    /// <summary>
    /// How it's drawn to a foe, beyond what its blow would do: the dull to whoever's nearest and last hurt them, the clever to whoever
    /// matters most, the weak to someone who already has their hands full.
    /// </summary>
    private float Pull(Seen foe)
    {
        var (w, knows) = (Wits, _s.Knows);
        var pull = (_nearest - Vector2.Distance(foe.At, Self.At)) * (0.025f * (1 - w) + 0.004f);
        if (_hurters.Contains(foe.Slot) || knows.LastHurter == foe.Slot)
            pull += 0.2f * (1 - 0.7f * w);
        pull += w * 0.4f * Math.Min(_threat[foe.Slot], 0.5f);
        if (_s.Temper.Clever)
            pull += knows.Heals(foe.Slot) ? 0.12f : knows.Blasts(foe.Slot) ? 0.1f : knows.Casts(foe.Slot) ? 0.06f : 0;
        var others = Math.Min(2, Round(foe));
        pull += others * (0.12f * (1 - _s.Temper.Might) + 0.03f * w);
        pull += ((float)_s.Chance.Below(1000) / 500 - 1) * Rules.Blur * (1 - w);
        return pull;
    }

    private Dictionary<int, float> _pull = [];
    private HashSet<int> _hurters = [];

    /// <summary>What a blow of <paramref name="harm"/> hit points at <paramref name="chance"/> does to a foe, in lives.</summary>
    private float Blow(Seen foe, float chance, float harm, bool learns = true)
    {
        // What it has learned of them: whether its blows land, and how the bar falls.
        if (learns && !_s.Temper.Dull && _s.Knows.TriesAt(foe.Slot) is { Tried: > 0 } tries)
        {
            chance = (2 * chance + tries.Landed) / (2 + tries.Tried);
            harm = (2 * harm + tries.Harm) / (2 + tries.Landed);
        }
        var life = _s.Knows.LifeOf(foe.Slot) ?? 20 + 4 * Self.Level;
        var left = Math.Max(1, foe.Health * life);
        var finish = Math.Clamp(1.5f - left / Math.Max(1, harm), 0, 1) * (0.25f + 0.75f * Wits);
        return Math.Clamp(chance, 0, 1) * (Math.Min(harm, left) / life + Finish * finish);
    }

    private List<Plan> Weigh()
    {
        _hurters = [.. _s.Knows.Hurts.Select(d => d.Actor)];
        _nearest = Foes.Select(f => Vector2.Distance(f.At, Self.At)).DefaultIfEmpty(0).Min();
        _pull = Foes.ToDictionary(f => f.Slot, Pull);
        _open = [.. _s.Places.Select(p => Open(p.At))];
        _least = _open.Where((_, i) => _s.Places[i].Walk <= GivesGround).Min();
        var plans = new List<Plan>();
        foreach (var foe in Foes)
        {
            if (Self.Strikes && Strike(foe) is { } strike)
                plans.Add(strike);
            if (Self.Shoots && Shoot(foe) is { } shoot)
                plans.Add(shoot);
        }
        foreach (var spell in _s.Spells)
            Cast(spell, plans);
        if (Swap() is { } swap)
            plans.Add(swap);
        if (!plans.Any(p => p.Kind is PlanKind.Strike or PlanKind.Shoot || p is { Kind: PlanKind.Cast, Score: > 0.05f }))
            Approach(plans);
        plans.Sort((a, b) => b.Score.CompareTo(a.Score));
        return [.. plans.Select(p => p with { Asks = Asked(p.Asks) * (Self.Boss ? BossAsks : 1) })];
    }

    private float[] _open = [];

    /// <summary>The least harm it could lay itself open to by holding back.</summary>
    private float _least;

    /// <summary>
    /// What a plan asks of its resolve, all told: a share of the most that anything could, so the worst of them asks about what the
    /// steadiest have, and being hurt or heartened always counts.
    /// </summary>
    private static float Asked(float dread) => 1 - MathF.Exp(-Math.Max(0, dread));
    private float _nearest;

    /// <summary>What a life's worth of harm it lays itself open to asks of it: a dull one hardly thinks of it, and a strong one makes less of it.</summary>
    private float Dread => Rules.Exposure * (0.25f + 0.75f * Wits) * (1.3f - 0.6f * _s.Temper.Might);

    /// <param name="cast">A cast wants a steadier mind than a blow: with someone at it, it asks as much as anywhere.</param>
    /// <param name="aims">A shot or a cast wants a steady hand, which the walk before it unsettles.</param>
    private float Asks(int place, Seen? target, bool cast = false, bool aims = false)
    {
        if (Self.Engaged && !cast)
            return 0;
        // Holding back lays it open too, so what that would is half forgiven: someone in the thick of it already has less to lose by a blow.
        var asks = (_open[place] - Spares * _least) * Dread;
        if (target is not null)
            asks *= (1 - 0.3f * (1 - target.Health)) * (target.Held ? 0.6f : 1);
        return asks + (aims ? Rules.Unsteady * Unsettled(place) : 0) + (cast && _spent ? Rules.Spent : 0);
    }

    /// <summary>How far a place's walk unsettles its aim: from 0, where it stands, to 1, a whole stride away.</summary>
    private float Unsettled(int place) => _s.Places[place].Walk / Math.Max(1, Self.Stride);

    /// <summary>The best of the places that <paramref name="fits"/>, with a clear line from it: the few best looked from, best first.</summary>
    private (int Place, float Worth)? Best(Func<int, float?> fits, Func<int, bool> sees, int looks = 4)
    {
        Span<(int Place, float Worth)> top = stackalloc (int, float)[looks];
        var n = 0;
        for (var i = 0; i < _s.Places.Count; i++)
        {
            if (fits(i) is not { } worth || n == looks && worth <= top[n - 1].Worth)
                continue;
            var at = n < looks ? n++ : n - 1;
            for (; at > 0 && top[at - 1].Worth < worth; at--)
                top[at] = top[at - 1];
            top[at] = (i, worth);
        }
        for (var i = 0; i < n; i++)
        {
            if (sees(top[i].Place))
                return top[i];
        }
        return null;
    }

    /// <summary>What a place costs it: the harm it invites there, as far as it thinks of that, and the walk.</summary>
    private float Costs(int place) => _open[place] * Rules.Caution * Wits + _s.Places[place].Walk * (0.012f - 0.008f * Wits);

    private Plan? Strike(Seen foe)
    {
        var front = Blow(foe, _s.Ground.Chance(foe, false, false, 1), _s.Ground.Blow(false, false));
        var behind = Wits > 0.2f ? Blow(foe, _s.Ground.Chance(foe, false, true, 1), _s.Ground.Blow(false, true)) : front;
        if (Best(i =>
            {
                var distance = Vector2.Distance(_s.Places[i].At, foe.At);
                if (distance > foe.Reach - (i == 0 ? 0.01f : 0.3f))
                    return null;
                return (Behind(_s.Places[i].At, foe) ? front + (behind - front + 0.04f) * Math.Min(1, 1.5f * Wits) : front) - Costs(i);
            }, i => _s.Ground.Sees(_s.Places[i].At, foe.Slot, false), looks: 16) is not var (place, worth))
            return null;
        var asks = Asks(place, foe) + (Self.Engaged ? 0 : Rules.Crowd * Round(foe) + Rules.Unsteady * (1 - _s.Temper.Might) * Unsettled(place));
        return new Plan(PlanKind.Strike, foe.Slot, _s.Places[place], worth + _pull[foe.Slot], asks) { Behind = Behind(_s.Places[place].At, foe) };
    }

    /// <summary>How many of its friends are at a foe already.</summary>
    private int Round(Seen foe) => Friends.Count(f => !f.Held && Vector2.Distance(f.At, foe.At) <= f.Size + foe.Size + 1.5f);

    private static bool Behind(Vector2 at, Seen foe) => Vector2.Dot(SafeNormalize.Of(foe.At - at, Vector2.Zero), foe.Facing) >= 0.75f;

    private Plan? Shoot(Seen foe)
    {
        var near = Self.Strikes ? foe.Reach : 4;
        if (Best(i =>
            {
                var at = _s.Places[i].At;
                var distance = Vector2.Distance(at, foe.At);
                if (distance < near || distance > Self.Range)
                    return null;
                if (!Self.Strikes)
                {
                    foreach (var other in Foes)
                    {
                        if (!other.Held && Vector2.Distance(at, other.At) <= other.Reach + 0.2f)
                            return null;
                    }
                }
                return Blow(foe, _s.Ground.Chance(foe, true, false, distance), _s.Ground.Blow(true, false)) - Costs(i) - 0.05f * Unsettled(i);
            }, i => _s.Ground.Sees(_s.Places[i].At, foe.Slot, false)) is not var (place, worth))
            return null;
        // A shot into its friends' fight asks for more than joining it does, and a long one wants its time on the turn after another.
        var again = _shot ? Rules.Spent * Vector2.Distance(_s.Places[place].At, foe.At) / Self.Range : 0;
        return new Plan(PlanKind.Shoot, foe.Slot, _s.Places[place], worth + _pull[foe.Slot], Asks(place, foe, aims: true) + 2 * Rules.Crowd * Round(foe) + again);
    }

    /// <summary>The other weapon taken in hand, for what it could do with it: worth part of that, as it spends the turn.</summary>
    private Plan? Swap()
    {
        if (_swapped || !Self.SpareStrikes && !Self.SpareShoots)
            return null;
        var best = 0f;
        var target = -1;
        foreach (var foe in Foes)
        {
            var distance = Vector2.Distance(foe.At, Self.At);
            var at = distance <= foe.Reach;
            // At grips, a blade for a bow; and with everyone far off, the bow for the blade.
            if (Self.SpareStrikes ? !at : at || distance < foe.Reach + Stride || distance > Self.SpareRange || Self.Engaged)
                continue;
            var worth = 0.5f * Blow(foe, _s.Ground.Chance(foe, Self.SpareShoots, false, distance), 0.12f * Self.Life, learns: false) + 0.05f;
            if (worth > best)
                (best, target) = (worth, foe.Slot);
        }
        return target < 0 ? null : new Plan(PlanKind.Swap, target, Here, best);
    }

    // ---- Spells ----

    private void Cast(SpellMeans spell, List<Plan> plans)
    {
        if (spell.Use is SpellUse.Harm or SpellUse.Bind or SpellUse.Hinder)
        {
            if (spell.Placed)
                Blast(spell, plans);
            else
                AtFoes(spell, plans);
        }
        else
        {
            ForFriends(spell, plans);
        }
    }

    /// <summary>What a spell does to one foe, in lives.</summary>
    private float Worth(SpellMeans spell, Seen foe) => spell.Use switch
    {
        SpellUse.Harm => Blow(foe, spell.Chance * 0.75f, spell.Strength, learns: false),
        SpellUse.Bind => foe.Held ? 0 : Rules.Craft * spell.Chance * 0.65f * (0.2f + Math.Min(0.4f, _threat[foe.Slot]) + 0.15f * foe.Health),
        _ => Rules.Craft * spell.Chance * 0.65f * 0.2f / (1 + _s.Knows.OwnCasts(spell.School, foe.Slot)),
    };

    private void AtFoes(SpellMeans spell, List<Plan> plans)
    {
        var takes = Foes.Where(f => _s.Ground.Takes(spell, f.Slot)).ToList();
        foreach (var foe in takes)
        {
            var worth = Worth(spell, foe);
            if (worth <= 0 || Best(i =>
                {
                    var at = _s.Places[i].At;
                    if (Vector2.Distance(at, foe.At) > spell.Reach + foe.Size - (i == 0 ? 0.01f : 0.3f))
                        return null;
                    // The others it takes as well, in reach from there.
                    var more = 0f;
                    for (var k = 0; k < takes.Count && spell.Targets > 1; k++)
                    {
                        if (takes[k] != foe && Vector2.Distance(at, takes[k].At) <= spell.Reach + takes[k].Size)
                            more += Worth(spell, takes[k]);
                    }
                    return worth + Math.Min(more, (spell.Targets - 1) * worth) - Costs(i);
                }, i => _s.Ground.Sees(_s.Places[i].At, foe.Slot, true), looks: 3) is not var (place, score))
                continue;
            plans.Add(new Plan(PlanKind.Cast, foe.Slot, _s.Places[place], score + _pull[foe.Slot] - spell.Cost * 1.2f, Asks(place, foe, cast: true, aims: true)) { Spell = spell });
        }
    }

    /// <summary>A placed spell, about whichever foe or two together leaves the most of them in it and the fewest of its own.</summary>
    private void Blast(SpellMeans spell, List<Plan> plans)
    {
        var foes = Foes.Where(f => _s.Ground.Takes(spell, f.Slot)).ToList();
        (Vector2 Centre, float Worth, Seen Foe, int Place)? best = null;
        for (var i = 0; i < foes.Count; i++)
        {
            for (var k = i; k < foes.Count; k++)
            {
                var centre = Vector2.Round((foes[i].At + foes[k].At) / 2);
                var worth = foes.Where(f => In(f, centre)).Sum(f => Worth(spell, f)) - Friends.Where(f => In(f, centre)).Sum(_ => 0.35f);
                if (worth <= (best?.Worth ?? 0) || Best(p =>
                    {
                        var distance = Vector2.Distance(_s.Places[p].At, centre);
                        return distance > spell.Reach || distance <= spell.Radius + Self.Size + 0.3f ? null : -Costs(p);
                    }, _ => true, looks: 1) is not var (place, _))
                    continue;
                best = (centre, worth, foes[i], place);
            }
        }
        if (best is var (at, value, foe, from))
        {
            plans.Add(new Plan(PlanKind.Cast, foe.Slot, _s.Places[from], value - Costs(from) + _pull[foe.Slot] - spell.Cost * 1.2f, Asks(from, foe, cast: true, aims: true))
            {
                Spell = spell, Centre = at,
            });
        }

        bool In(Seen who, Vector2 centre) => Vector2.Distance(who.At, centre) <= spell.Radius + who.Size;
    }

    /// <summary>A spell for its own side, cast from where it stands or as near as it can to them, if there's a use for it now.</summary>
    private void ForFriends(SpellMeans spell, List<Plan> plans)
    {
        var fight = Foes.Any(f => Friends.Select(o => o.At).Append(Self.At).Any(at => Vector2.Distance(at, f.At) < 14));
        var each = spell.Use switch
        {
            SpellUse.Shield when fight => 0.16f,
            SpellUse.Rouse when fight => 0.12f,
            SpellUse.Ward when _s.Knows.Seen(spell.School, Self.Side) => 0.16f,
            SpellUse.Mend => 0.25f,
            SpellUse.Lift when spell.Needed => 0.25f,
            SpellUse.Light when spell.Needed => 0.12f,
            _ => 0,
        } * (spell.Use is SpellUse.Shield or SpellUse.Rouse or SpellUse.Ward ? Rules.Craft : 1) * spell.Chance / (1 + _s.Knows.OwnCasts(spell.School));
        if (each == 0)
            return;
        var (sum, n, target) = (0f, 0, -1);
        if (_s.Ground.Takes(spell, Self.Slot) || spell.Placed)
            (sum, n, target) = (Need((float)Self.Hp / Self.Life), 1, Self.Slot);
        foreach (var friend in spell.SelfOnly ? [] : Friends)
        {
            if (n >= spell.Targets)
                break;
            if (!_s.Ground.Takes(spell, friend.Slot) || Vector2.Distance(friend.At, Self.At) > Math.Max(spell.Reach, spell.Radius) + friend.Size
                || !_s.Ground.Sees(Self.At, friend.Slot, true))
                continue;
            (sum, n) = (sum + Need(friend.Health), n + 1);
            if (target < 0)
                target = friend.Slot;
        }
        if (target >= 0 && sum > 0)
            plans.Add(new Plan(PlanKind.Cast, target, Here, sum - spell.Cost * 1.2f, 0) { Spell = spell, Centre = Self.At });

        float Need(float health) => spell.Use == SpellUse.Mend ? each * (1 - health) : each;
    }

    // ---- Toward someone it can't get at yet ----

    private void Approach(List<Plan> plans)
    {
        var blow = Self.Strikes || Self.Shoots;
        var tried = 0;
        foreach (var foe in Foes.OrderByDescending(f => _pull[f.Slot]))
        {
            if (++tried > 2)
                break;
            var spell = _s.Spells.Where(s => s.Use == SpellUse.Harm && _s.Ground.Takes(s, foe.Slot)).Select(s => s.Reach + foe.Size - 0.5f).DefaultIfEmpty(0).Max();
            // One who can strike comes to blows; a caster or an archer only as near as it needs.
            var within = Self.Strikes && !(_s.Temper.Clever && spell > 0) ? foe.Reach - 0.3f : Math.Max(foe.Reach - 0.3f, Math.Max(spell, Self.Shoots ? Self.Range * 0.8f : 0));
            var lead = _s.Ground.Toward(foe.Slot, within);
            if (lead.Leg is not { } leg)
                continue;
            var turns = 1 + lead.Left / Math.Max(1, Self.Stride);
            var worth = (blow || spell > 0 ? 0.12f : 0.03f) / turns;
            var asks = Self.Engaged ? 0 : (Open(leg.End) - Spares * _least) * Dread;
            plans.Add(new Plan(PlanKind.Approach, foe.Slot, new Spot(-1, leg.End, leg.Length), worth + _pull[foe.Slot] * 0.2f, asks) { Leg = leg });
            if (lead.Arrives)
                break;
        }
    }

    // ---- Daring ----

    /// <summary>
    /// The best plan its resolve covers. One at grips fights on whatever its resolve; one whose best it doesn't dare takes the next it
    /// does, if that's worth having, or holds back; and where it can't hold back (the guards, or nowhere better to stand), it does what it
    /// dares, or its best.
    /// </summary>
    private Plan Dare(List<Plan> plans)
    {
        var acts = plans.Where(p => p.Score > 0 || p.Kind is PlanKind.Strike or PlanKind.Shoot).ToList();
        var best = acts.Count > 0 ? acts[0] : plans.FirstOrDefault();
        if (Reels() is { } reels)
            return reels;
        if (Torn(best) is { } torn)
            return torn;
        if (best is null && Self.Engaged && Nearest() is { } at)
            return new Plan(PlanKind.Nothing, at.Slot, Here, 0) { Reason = HeldReason.NoRoom, Looks = [at.At] };
        if (best is null)
            return NoRoom() ?? new Plan(PlanKind.Nothing, -1, Here, 0) { Looks = Nearest() is { } near ? [near.At] : [] };
        if (best.Kind == PlanKind.Approach && NoRoom() is { } waits)
            return waits;
        foreach (var plan in acts.Count > 0 ? acts : plans)
        {
            if (plan != best && plan.Score < Settles * best.Score)
                break;
            if (plan.Asks <= _resolve)
                return plan;
        }
        return Hold(best) ?? acts.FirstOrDefault(p => p.Asks <= _resolve) ?? best;
    }

    /// <summary>
    /// At grips it fights on whatever its resolve, but a heavy blow since its last turn, or its leader's fall, asks for resolve to fight
    /// on through: with too little it stands there staggered, facing whoever did it. Never two turns running, and its leader's fall never
    /// staggers all of a side in one round; a blow does whomever it's dealt.
    /// </summary>
    private Plan? Reels()
    {
        if (!Self.Engaged || Self.Fearless || Holding > 0)
            return null;
        // What's heavy to a rat is nothing to a troll, and less to a boss.
        var heavy = Rules.Heavy * (0.5f + _s.Temper.Might) * (Self.Boss ? 1.5f : 1);
        var (blow, fall) = (_blow.Share >= heavy ? Rules.Reel * _blow.Share : 0, _bereft >= 0 && _s.MayHold ? Rules.Reel * Rules.LeaderFelled : 0);
        // And the strong stand on their strength when their heart is gone.
        var stands = Math.Max(_resolve, 0.5f * _s.Temper.Might);
        if (Asked(Math.Max(blow, fall) * (2.2f - 2 * _s.Temper.Might)) * (Self.Boss ? BossAsks : 1) <= stands || (Of(blow >= fall ? _blow.By : _bereft) ?? Nearest()) is not { } by)
            return null;
        return new Plan(PlanKind.Hold, by.Slot, Here, 0) { Reason = HeldReason.Reels, Looks = [by.At] };
    }

    private bool MayHold => _s.MayHold && !Self.Engaged && Holding < Rules.MostHeld;

    private Seen? Nearest() => Foes.MinBy(f => Vector2.Distance(f.At, Self.At));

    private Seen? Of(int slot) => Foes.FirstOrDefault(f => f.Slot == slot);

    /// <summary>
    /// A dull one can't choose between two that draw it as strongly, standing well apart, with neither at hand: it looks from one to the
    /// other. Never twice running, as it has made its mind up by then, nor when one of them has just hurt it.
    /// </summary>
    private Plan? Torn(Plan? best)
    {
        if (!_s.Temper.Dull || !MayHold || _dithered || _hurters.Count == 1 || best is null || best.Kind == PlanKind.Cast || best.Place.Way < 0 && best.Kind != PlanKind.Approach)
            return null;
        var two = Foes.OrderByDescending(f => _pull[f.Slot]).Take(2).ToList();
        if (two.Count < 2 || _pull[two[0].Slot] - _pull[two[1].Slot] > Rules.Torn)
            return null;
        var (a, b) = (two[0].At - Self.At, two[1].At - Self.At);
        if (Vector2.Dot(SafeNormalize.Of(a, Vector2.Zero), SafeNormalize.Of(b, Vector2.Zero)) > 0.7f || a.Length() > 14 || b.Length() > 14)
            return null;
        return new Plan(PlanKind.Hold, two[0].Slot, Here, 0) { Reason = HeldReason.Dithers, Looks = [two[1].At, two[0].At, two[1].At] };
    }

    /// <summary>Whoever it's after is near enough to have got at, but for its friends round them: it waits a step behind.</summary>
    private Plan? NoRoom(Seen? after = null)
    {
        if (!MayHold || !Self.Strikes || (after ?? Foes.MaxBy(f => _pull[f.Slot])) is not { } foe || Vector2.Distance(foe.At, Self.At) > foe.Reach + Self.Stride - 0.5f
            || Round(foe) < 1)
            return null;
        var want = foe.Reach + 1.5f;
        var place = Pick(i => -MathF.Abs(Vector2.Distance(_s.Places[i].At, foe.At) - want) - 0.1f * _s.Places[i].Walk - _open[i] * Wits);
        return Held(HeldReason.NoRoom, place, foe);
    }

    private Plan Held(HeldReason reason, int place, Seen foe) =>
        new(PlanKind.Hold, foe.Slot, _s.Places[place], 0) { Reason = reason, Looks = [foe.At] };

    private int Pick(Func<int, float> worth)
    {
        var (best, most) = (0, float.MinValue);
        for (var i = 0; i < _s.Places.Count; i++)
        {
            if (worth(i) is var w && w > most)
                (best, most) = (i, w);
        }
        return best;
    }

    /// <summary>
    /// How it holds back, by why: hurt or shaken, it gives a little ground; alone, it goes back to its friends; an archer or a caster
    /// waits for its shot; anyone else stops at the edge of their reach. Null where it can't: the guards, or it's cornered.
    /// </summary>
    private Plan? Hold(Plan best)
    {
        if (!MayHold || Nearest() is not { } nearest)
            return null;
        var from = Of(_hurters.LastOrDefault(-1)) ?? nearest;
        // Shot at from where it can't answer, it finds cover, or it goes for them: it never stands there to be shot again.
        var shot = _s.Knows.Hurts.LastOrDefault(d => d.Afar) is { } deed ? Of(deed.Actor) : null;
        var now = _open[0];
        if (shot is not null)
        {
            var cover = Best(i => _s.Places[i].Walk > 6 ? null : -_open[i] - 0.02f * _s.Places[i].Walk, i => !_s.Ground.SeenBy(shot.Slot, _s.Places[i].At), looks: 48);
            return cover is var (hidden, _) ? Held(HeldReason.Shaken, hidden, shot) : null;
        }
        if (best.Kind == PlanKind.Strike && Of(best.Target) is { } crowded && Round(crowded) > 0 && NoRoom(crowded) is { } waits)
            return waits;
        if (_hurters.Count > 0 || Heart < -0.12f)
        {
            var was = Vector2.Distance(Self.At, from.At);
            var back = Pick(i => _s.Places[i].Walk > GivesGround ? float.MinValue
                : 0.05f * Math.Min(GivesGround, Vector2.Distance(_s.Places[i].At, from.At) - was) - _open[i] - 0.004f * _s.Places[i].Walk);
            var gained = Vector2.Distance(_s.Places[back].At, from.At) - was;
            // Nowhere to give ground to: cornered, it fights.
            return gained < 1 && _open[back] > now - 0.05f && now > 0 ? null : Held(HeldReason.Shaken, back, from);
        }
        var aims = best.Kind is PlanKind.Shoot or PlanKind.Cast || Self is { Shoots: true, Strikes: false };
        if (aims && !Self.Strikes)
            return Bide();
        var friend = Friends.MinBy(f => Vector2.Distance(f.At, Self.At));
        if (friend is not null && Vector2.Distance(friend.At, Self.At) > Rules.Near)
        {
            // Never nearer a foe on the way, or it would be no falling back.
            float Clear(int i) => Foes.Min(f => Vector2.Distance(_s.Places[i].At, f.At));
            var clear = Clear(0);
            var home = Pick(i => Clear(i) < clear - 0.5f || _s.Places[i].Walk > 2 * GivesGround ? float.MinValue : -Vector2.Distance(_s.Places[i].At, friend.At) - 4 * _open[i]);
            if (Vector2.Distance(_s.Places[home].At, friend.At) < Vector2.Distance(Self.At, friend.At) - 1)
                return Held(HeldReason.Regroups, home, nearest);
        }
        if (aims)
            return Bide();
        // Up to the edge of their reach, or where it is already within it, sidling round toward someone's back.
        var edge = Math.Min(nearest.Reach + Stride + 0.5f, _nearest);
        var side = Pick(i => _s.Places[i].Walk > 6 ? float.MinValue
            : -0.1f * MathF.Abs(Vector2.Distance(_s.Places[i].At, nearest.At) - edge) - 0.5f * _open[i] - 0.03f * MathF.Abs(_s.Places[i].Walk - 2)
                + 0.05f * Vector2.Dot(SafeNormalize.Of(nearest.At - _s.Places[i].At, Vector2.Zero), nearest.Facing));
        return Held(HeldReason.Wary, side, nearest);

        // Where it means to shoot from, if it's safe there; else out of the way.
        Plan Bide() => Held(HeldReason.Bides, Pick(i =>
        {
            var there = _s.Places[i].Way == best.Place.Way;
            return _s.Places[i].Walk > GivesGround && !there ? float.MinValue : -_open[i] - (there ? 0 : 0.05f) - 0.01f * _s.Places[i].Walk;
        }), Of(best.Target) ?? nearest);
    }

    /// <summary>What it knows of its foes, in words, for the telling.</summary>
    public string Tells(MindScene scene)
    {
        var said = new List<string>();
        foreach (var foe in scene.Others.Where(o => o.Foe))
        {
            var words = new List<string>();
            if (scene.Knows.LastHurter == foe.Slot)
                words.Add("last hurt it");
            if (scene.Knows.Heals(foe.Slot))
                words.Add("heals");
            if (scene.Knows.Blasts(foe.Slot))
                words.Add("catches several");
            else if (scene.Knows.Casts(foe.Slot))
                words.Add("casts");
            if (words.Count > 0)
                said.Add(string.Create(CultureInfo.InvariantCulture, $"{foe.Name} {string.Join(", ", words)} (threat {_threat.GetValueOrDefault(foe.Slot):F2})"));
        }
        return said.Count == 0 ? "nothing of anyone" : string.Join("; ", said);
    }
}
