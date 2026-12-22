using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Balance;

/// <summary>What an enemy's turn came to.</summary>
public enum TurnOutcome
{
    /// <summary>It struck or shot.</summary>
    Attacked,

    /// <summary>It cast at the party.</summary>
    CastAtParty,

    /// <summary>It cast at itself or its own side.</summary>
    CastAtOwn,

    /// <summary>It changed weapons, which takes the turn.</summary>
    ChangedWeapon,

    /// <summary>It fled, or left the field.</summary>
    Fled,

    /// <summary>It moved and did nothing else.</summary>
    WalkedOnly,

    /// <summary>It did nothing where it stood.</summary>
    Rested,

    /// <summary>It was passed over, held by a spell or with none left of a stat acting needs.</summary>
    Held,
}

/// <summary>Why a turn that only walked or rested came to nothing.</summary>
public enum IdleReason
{
    /// <summary>It acted, or did what isn't idling.</summary>
    None,

    /// <summary>The path finder found no way to its goal, and it stayed.</summary>
    NoPath,

    /// <summary>With no path it walked straight at a target close by, and still couldn't act.</summary>
    StraightWalkFailed,

    /// <summary>Its path's first cell was taken or too steep.</summary>
    FirstCornerBlocked,

    /// <summary>Its walk was cut short at a cell taken or too steep.</summary>
    LegBlocked,

    /// <summary>Its field ended before its goal.</summary>
    FieldTooSmall,

    /// <summary>Its body was held up, and it gave the walk up.</summary>
    WalkGivenUp,

    /// <summary>It walked its whole way, and had nothing in reach at the end of it.</summary>
    ArrivedNothingInReach,

    /// <summary>It stayed where it stood, which was its goal, with nothing in reach.</summary>
    StoodNothingInReach,

    /// <summary>It had a target it could neither strike nor cast at.</summary>
    CannotActOnTarget,

    /// <summary>An opponent held it to its spot, and it had nothing to do there.</summary>
    Engaged,

    /// <summary>Its turn ended before it could act, such as by dying in it.</summary>
    CutShort,

    /// <summary>It went toward someone too far off to get at in one turn (the enhanced AI's).</summary>
    OutOfReach,

    /// <summary>It held back by choice (<see cref="HeldReason"/>, docs/systems/combat-minds.md#held-turns), hurt or having seen a friend fall.</summary>
    Shaken,

    /// <summary>By choice, at the edge of its opponents' reach.</summary>
    Wary,

    /// <summary>By choice, behind the friends who had whoever it was after.</summary>
    NoRoom,

    /// <summary>By choice, unable to pick between two.</summary>
    Dithers,

    /// <summary>By choice, alone, to go back to its friends.</summary>
    Regroups,

    /// <summary>By choice, waiting for a shot it dared.</summary>
    Bides,

    /// <summary>Staggered at grips by a heavy blow or its leader's fall.</summary>
    Reels,
}

/// <summary>One turn of an enemy's.</summary>
/// <param name="Slot">Who, by the place in the battle, for runs of idle turns.</param>
/// <param name="CouldAct">Of an idle turn: a real way round led to a cell it could have struck or cast from (<see cref="FieldPaths.CouldAct"/>).</param>
/// <param name="Damage">What it took off the party's hit points.</param>
/// <param name="Opponents">How many it could choose among when it attacked, and whether it chose the nearest, the weakest, and the last to have hurt it (null when none had).</param>
public sealed record EnemyTurn(int Slot, RecordId Entity, AiStyle Style, int Intelligence, TurnOutcome Outcome, IdleReason Reason, bool Walked,
    bool CouldAct, int Damage, int Opponents, bool Nearest, bool Weakest, bool? LastHurter)
{
    /// <summary>Whether it was a reprieve: a turn the enemy had and did nothing with.</summary>
    public bool Idle => Outcome is TurnOutcome.WalkedOnly or TurnOutcome.Rested;
}

/// <summary>
/// Writes down a battle's turns and hit points (docs/systems/battle-balance.md#what-it-measures). It only reads the battle
/// (<see cref="IBattleWatch"/>); <see cref="Tick"/> is to be called after each tick, as hit points come off when a blow lands.
/// </summary>
internal sealed class TurnRecorder : IBattleWatch
{
    /// <summary>How far a body has gone from where its turn began, in cells, before it counts as having walked.</summary>
    private const float WalkedCells = 0.5f;

    private readonly Battle _battle;
    private readonly Dictionary<Combatant, int> _hp = [];
    private readonly Dictionary<Combatant, Combatant> _lastHurter = [];
    private readonly HashSet<TurnNote> _notes = [];

    /// <summary>The turn being taken. It stays after its end until the next begins, as its damage may land on the same tick.</summary>
    private Combatant? _turn;

    private bool _closed = true, _fleeing, _engaged, _acted, _couldAct, _nearest, _weakest;
    private TurnOutcome _outcome;
    private Vector2 _start;
    private bool? _lastHurt;
    private int _opponents;

    /// <summary>Where the turn being taken is in <see cref="Turns"/>, or −1.</summary>
    private int _row = -1;

    public TurnRecorder(Battle battle)
    {
        _battle = battle;
        battle.Watch = this;
        Tick();
        if (battle.Current is { } first)
            TurnBegan(first);
    }

    public List<EnemyTurn> Turns { get; } = [];

    /// <summary>The party's turns, and those it did nothing with.</summary>
    public int PartyTurns { get; private set; }

    public int PartyIdle { get; private set; }

    /// <summary>Hit points the party and the enemies lost to something other than the Stamina their own acts cost.</summary>
    public int Taken { get; private set; }

    public int Dealt { get; private set; }

    /// <summary>The hit points of everyone who came, as they came.</summary>
    public int PartyHp { get; private set; }

    public int EnemyHp { get; private set; }

    /// <summary>How many turns there were when anyone's hit points last changed.</summary>
    private int _turnsAtChange;

    /// <summary>Drops the turns since anyone was last hurt: a stalemate's, which are the wait to call it one and not play.</summary>
    public void DropWait() => Turns.RemoveRange(_turnsAtChange, Turns.Count - _turnsAtChange);

    public void Tick()
    {
        foreach (var c in _battle.Combatants)
        {
            var hp = c.Sheet.Hp;
            if (!_hp.TryGetValue(c, out var was))
            {
                _hp[c] = hp;
                if (c.Party)
                    PartyHp += hp;
                else if (c.Hostile)
                    EnemyHp += hp;
                continue;
            }
            if (hp == was)
                continue;
            (_hp[c], _turnsAtChange) = (hp, Turns.Count);
            var lost = was - hp;
            // Stamina is hit points, so what an act costs comes off the one acting: that isn't damage.
            if (lost < 0 || c == _turn && _acted)
                continue;
            if (c.Party)
            {
                Taken += lost;
                if (_row >= 0)
                    Turns[_row] = Turns[_row] with { Damage = Turns[_row].Damage + lost };
            }
            else if (c.Hostile)
            {
                Dealt += lost;
            }
            if (_turn is { } by && by.Hostile != c.Hostile)
                _lastHurter[c] = by;
        }
    }

    public void TurnBegan(Combatant c)
    {
        _turn = c;
        _closed = false;
        _notes.Clear();
        (_acted, _couldAct, _nearest, _weakest, _lastHurt, _opponents) = (false, false, false, false, null, 0);
        (_fleeing, _engaged, _start) = (c.Fleeing, c.Engaged, c.TurnStart);
        _row = -1;
        if (!IsEnemy(c))
            return;
        _couldAct = !_fleeing && new FieldPaths(_battle, c, c.Cell, c.Radius).CouldAct();
        _row = Turns.Count;
        Turns.Add(Row(c, TurnOutcome.Rested, IdleReason.CutShort, walked: false));
    }

    public void TurnPassed(Combatant c)
    {
        if (!IsEnemy(c))
            return;
        (_couldAct, _nearest, _weakest, _lastHurt, _opponents) = (false, false, false, null, 0);
        Turns.Add(Row(c, TurnOutcome.Held, IdleReason.None, walked: false));
    }

    public void Noted(Combatant c, TurnNote note)
    {
        if (c == _turn && !_closed)
            _notes.Add(note);
    }

    public void Acting(Combatant c, Combatant target, RecordId? spell)
    {
        if (c != _turn || _acted)
            return;
        _acted = true;
        var own = target.Hostile == c.Hostile;
        _outcome = own ? TurnOutcome.CastAtOwn : spell is null ? TurnOutcome.Attacked : TurnOutcome.CastAtParty;
        if (!IsEnemy(c))
            return;
        if (!own)
        {
            var opponents = FieldPaths.Opponents(_battle, c).ToList();
            _opponents = opponents.Count;
            _nearest = opponents.All(o => Vector2.Distance(o.Cell, c.Cell) >= Vector2.Distance(target.Cell, c.Cell) - 0.01f);
            _weakest = opponents.All(o => o.Sheet.Hp >= target.Sheet.Hp);
            _lastHurt = _lastHurter.TryGetValue(c, out var by) && opponents.Contains(by) ? by == target : null;
        }
        if (_row >= 0)
            Turns[_row] = Row(c, _outcome, IdleReason.None, Walked(c));
    }

    public void TurnEnding(Combatant c)
    {
        if (c != _turn || _closed)
            return;
        _closed = true;
        if (!IsEnemy(c))
        {
            if (c.Party)
            {
                PartyTurns++;
                PartyIdle += _acted ? 0 : 1;
            }
            return;
        }
        if (_row < 0 || _acted)
            return;
        var walked = Walked(c);
        var outcome = _notes.Contains(TurnNote.Left) || _fleeing || c.Fleeing ? TurnOutcome.Fled
            : _notes.Contains(TurnNote.ChangedWeapon) ? TurnOutcome.ChangedWeapon
            : walked ? TurnOutcome.WalkedOnly : TurnOutcome.Rested;
        Turns[_row] = Row(c, outcome, outcome is TurnOutcome.WalkedOnly or TurnOutcome.Rested ? Why(c, walked) : IdleReason.None, walked)
            with { Damage = Turns[_row].Damage };
    }

    /// <summary>The first thing that went wrong with the turn: a walk's before what its end led to.</summary>
    private IdleReason Why(Combatant c, bool walked)
    {
        if (c.Sheet.IsDead)
            return IdleReason.CutShort;
        // What it chose comes before what went wrong.
        foreach (var (note, reason) in Chosen)
        {
            if (_notes.Contains(note))
                return reason;
        }
        if (_engaged && !walked)
            return IdleReason.Engaged;
        if (_notes.Contains(TurnNote.StraightAtTarget))
            return IdleReason.StraightWalkFailed;
        if (_notes.Contains(TurnNote.NoPath))
            return IdleReason.NoPath;
        if (_notes.Contains(TurnNote.FirstCornerBlocked))
            return IdleReason.FirstCornerBlocked;
        if (_notes.Contains(TurnNote.WalkGivenUp))
            return IdleReason.WalkGivenUp;
        if (_notes.Contains(TurnNote.LegAtFieldEdge))
            return IdleReason.FieldTooSmall;
        if (_notes.Contains(TurnNote.LegBlocked))
            return IdleReason.LegBlocked;
        if (_notes.Contains(TurnNote.CannotActOnTarget))
            return IdleReason.CannotActOnTarget;
        if (_notes.Contains(TurnNote.NoTarget))
            return walked ? IdleReason.ArrivedNothingInReach : IdleReason.StoodNothingInReach;
        return IdleReason.CutShort;
    }

    private static readonly (TurnNote, IdleReason)[] Chosen =
    [
        (TurnNote.Shaken, IdleReason.Shaken), (TurnNote.Wary, IdleReason.Wary), (TurnNote.NoRoom, IdleReason.NoRoom), (TurnNote.Dithers, IdleReason.Dithers),
        (TurnNote.Regroups, IdleReason.Regroups), (TurnNote.Bides, IdleReason.Bides), (TurnNote.Reels, IdleReason.Reels), (TurnNote.Approached, IdleReason.OutOfReach),
    ];

    private static bool IsEnemy(Combatant c) => c.Hostile && !c.Party;

    private bool Walked(Combatant c)
    {
        var at = c.Body.Sphere.Position - _battle.Origin;
        return Vector2.Distance(new Vector2(at.X, at.Z), _start) > WalkedCells;
    }

    private EnemyTurn Row(Combatant c, TurnOutcome outcome, IdleReason reason, bool walked) => new(c.Slot, c.Entity, c.Ai?.Style ?? AiStyle.Brute,
        c.Sheet.Stats.Base(Characters.Stat.Intelligence), outcome, reason, walked, _couldAct, 0, _opponents, _nearest, _weakest, _lastHurt);
}
