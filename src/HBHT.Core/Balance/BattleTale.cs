using System.Globalization;
using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins;

namespace HBHT.Core.Balance;

/// <summary>
/// Tells one battle turn by turn (docs/systems/battle-balance.md#a-battle-told): the log's lines as the player had them, and under each
/// turn of an enemy with a mind what it knew, the best of what it weighed, its resolve, what it did and why. For judging whether a
/// player could tell why it did it. It passes all it hears on to the watcher that was there before it.
/// </summary>
public sealed class BattleTale : IBattleWatch
{
    /// <summary>How many of the plans it weighed are told.</summary>
    private const int Told = 3;

    private readonly Battle _battle;
    private readonly IBattleWatch? _next;
    private readonly List<string> _lines = [];
    private int _round = -1, _said;
    private Vector2 _from;
    private Combatant? _turn;

    public BattleTale(Battle battle)
    {
        (_battle, _next) = (battle, battle.Watch);
        battle.Watch = this;
        if (battle.Current is { } first)
            Begin(first);
    }

    /// <summary>What there is to tell so far.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            Say();
            return _lines;
        }
    }

    public void TurnBegan(Combatant c)
    {
        _next?.TurnBegan(c);
        Say();
        Begin(c);
    }

    private void Begin(Combatant c)
    {
        if (_battle.Round != _round)
        {
            _round = _battle.Round;
            _lines.Add($"Round {_round}");
            foreach (var o in _battle.Combatants.Where(o => !o.Sheet.IsDead && !o.Freed))
            {
                _lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"    {(o.Hostile ? "enemy" : "party")} {Name(o)} {o.Sheet.Hp}/{o.Sheet.MaxHp} at {At(Here(o))}{(o.Engaged ? " engaged" : "")}{(o.Active ? "" : " held")}"));
            }
        }
        (_turn, _from) = (c, Here(c));
        _lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {Name(c)}, {c.Sheet.Hp}/{c.Sheet.MaxHp}, at {At(_from)}{(c.Engaged ? ", engaged" : "")}"));
    }

    public void TurnPassed(Combatant c)
    {
        _next?.TurnPassed(c);
        Say();
        _lines.Add($"  {Name(c)} is held, and passed over");
    }

    public void Chose(Combatant c, (int X, int Z) goal) => _next?.Chose(c, goal);

    public void Noted(Combatant c, TurnNote note) => _next?.Noted(c, note);

    public void Thought(Thought thought)
    {
        _next?.Thought(thought);
        Say();
        _lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"      knows {thought.Knows}; wits {thought.Temper.Wits:F2}, might {thought.Temper.Might:F2}, resolve {thought.Resolve:F2}{(thought.Why.Length > 0 ? $" ({thought.Why})" : "")}"));
        foreach (var plan in thought.Plans.Take(Told))
            _lines.Add($"      weighs {Of(plan)}");
        _lines.Add($"      -> {Of(thought.Chosen)}");
    }

    public void Acting(Combatant c, Combatant target, RecordId? spell)
    {
        _next?.Acting(c, target, spell);
        Say();
        _lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"      {(spell is null ? "acts on" : "casts at")} {Name(target)} from {Vector2.Distance(c.Cell, target.Cell):F1} away"));
    }

    public void TurnEnding(Combatant c)
    {
        _next?.TurnEnding(c);
        Say();
        if (c == _turn && Vector2.Distance(Here(c), _from) is > 0.5f and var gone)
            _lines.Add(string.Create(CultureInfo.InvariantCulture, $"      ends {gone:F1} from where it stood, at {At(Here(c))}"));
    }

    /// <summary>The log's lines since the last, as the box showed them.</summary>
    private void Say()
    {
        for (; _said < _battle.Lines.History.Count; _said++)
            _lines.Add($"      \"{_battle.Lines.History[_said].Replace('\n', ' ').Trim()}\"");
    }

    private string Of(Plan plan)
    {
        var target = plan.Target >= 0 ? _battle.Slots[plan.Target] : null;
        var what = plan.Kind switch
        {
            PlanKind.Hold => $"hold back, {plan.Reason}, looking at",
            PlanKind.Cast => $"cast {plan.Spell?.Name} at",
            PlanKind.Strike when plan.Behind => "strike from behind",
            _ => plan.Kind.ToString().ToLowerInvariant(),
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{what} {(target is null ? "no one" : Name(target))} from {At(plan.Place.At)}: worth {plan.Score:F2}, asks {plan.Asks:F2}");
    }

    private Vector2 Here(Combatant c)
    {
        var at = c.Body.Sphere.Position - _battle.Origin;
        return new Vector2(at.X, at.Z);
    }

    private static string At(Vector2 at) => string.Create(CultureInfo.InvariantCulture, $"({at.X:F0},{at.Y:F0})");

    private static string Name(Combatant c) => $"{c.Sheet.Name}#{c.Slot}";
}
