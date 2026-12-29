using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// An actor's state machine, as the original ticks it (<c>Borg7_TickAnimation</c>): each 60 Hz
/// tick advances the clock, and at the end of the state's animation, or when the request changes,
/// the state's branches are rolled for. The runtime and the editor both step actors with this.
/// </summary>
/// <remarks>
/// Requests include 0 idle, 2 walk, 3 run and 25 sneak (<see cref="ActorBranch.Request"/> 255 is
/// any). The rolls are <c>Range(0, 99)</c> on a stream of the game's generator that's the actor
/// animations' own; nothing in the rules depends on them. The original has two, shared by every
/// actor, which start at 0 and are never seeded or saved: one for bodies (<c>0x800e69c0</c>, which
/// <see cref="Tick"/> rolls on, the port's <see cref="RandomStreams.Animation"/>), and one for map
/// actors and the pause menu's scroll (<c>0x800e69c4</c>, <c>ActorStateMachine.Advance</c>'s). The
/// runtime steps those by the rendered frame, so each has a stream of its own, from 0, that the
/// order frames take them in can't change.
/// </remarks>
public sealed class ActorStateMachine
{
    /// <summary>The request a branch takes for any request.</summary>
    public const int AnyRequest = 255;

    private readonly ActorRecord _actor;
    private readonly Func<int, int> _length;
    private readonly IRandom _rolls;
    private int _lastRequest, _settle;

    /// <param name="length">A state's animation length in ticks: one loop of it.</param>
    /// <param name="rolls">The stream its branches roll on.</param>
    public ActorStateMachine(ActorRecord actor, Func<int, int> length, IRandom rolls)
    {
        _actor = actor;
        _length = length;
        _rolls = rolls;
        Enter(actor.InitialState);
    }

    public ActorRecord Actor => _actor;

    /// <summary>The state playing.</summary>
    public int State { get; private set; }

    /// <summary>The state's animation time, from 1 when it's entered.</summary>
    public int Clock { get; private set; } = 1;

    /// <summary>The animation the actor is asked for.</summary>
    public int Request { get; set; }

    /// <summary>
    /// The port's departure for battle bodies, off by default: a request that changes on the tick its state ends, and loses it to
    /// a branch that isn't its own (an <c>any</c> listed before it, or none), isn't marked seen, so the next tick it still reads
    /// as changed and its interrupt branch fires from the new state. The original marks it seen (<c>0x800966f4</c>) and the
    /// request never plays (<c>docs/formats/actors.md</c>).
    /// </summary>
    public bool KeepsLostRequests { get; set; }

    /// <summary>Whether the last tick left the request unmarked under <see cref="KeepsLostRequests"/>, which a body's one-shot request is held a tick for.</summary>
    public bool Deferred { get; private set; }

    /// <summary>
    /// Whether the root's motion on the last tick moves the actor. The original moves nothing on a
    /// tick that enters a state, as the root jumps back to its start, or on the two ticks after.
    /// </summary>
    public bool RootMoves { get; private set; }

    /// <summary>The state's animation length in ticks.</summary>
    public int Length(int state) => Math.Max(1, _length(state));

    /// <summary>Starts a state from its first tick, as a branch does, or from <paramref name="clock"/>, up to its last.</summary>
    public void Enter(int state, int clock = 1)
    {
        if (_actor.StateAt(state) is null)
            throw new ArgumentOutOfRangeException(nameof(state), state, $"{_actor.Id} has no state at {state}.");
        State = state;
        Clock = clock == 1 ? 1 : Math.Clamp(clock, 1, Length(state));
    }

    /// <summary>
    /// Enters the state <paramref name="request"/> leads to from this one at <paramref name="clock"/>, as if it had
    /// played up to there. It's the port's, for animations made to run on from one another, such as the pause menu's
    /// scroll's; the original only enters a state at its start.
    /// </summary>
    public void Join(int request, int clock)
    {
        var branch = _actor.StateAt(State)!.Branches.FirstOrDefault(b => b.Number == request)
            ?? throw new ArgumentException($"{_actor.Id}'s state {State} has no branch for request {request}.", nameof(request));
        Enter(branch.State, clock);
    }

    /// <summary>Advances a tick. Returns whether it entered a state, by a branch or by restarting.</summary>
    public bool Tick()
    {
        var entered = Advance();
        RootMoves = !entered && _settle == 0;
        if (entered)
            _settle = 2;
        else if (_settle > 0)
            _settle--;
        return entered;
    }

    /// <summary>
    /// Advances a tick within a stretch of the state it's in, going back to its start from its end, whatever is asked for and with nothing rolled: the port's own, for someone in a pose. Returns
    /// whether it went back.
    /// </summary>
    public bool TickWithin(int from, int to)
    {
        _lastRequest = Taken;
        RootMoves = false;
        if (Clock < to)
        {
            Clock++;
            return false;
        }
        Clock = from;
        return true;
    }

    /// <summary>
    /// The request the state takes this tick (<c>ActorStateMachine.SetRequest</c>, <c>0x80096530</c>): the one asked for if the
    /// state has a branch for it exactly (any request's 255 doesn't count), otherwise none, idle (the actor's default,
    /// <c>+0x10</c>, which <c>ActorStateMachine.Tick</c> puts back after every tick).
    /// </summary>
    public int Taken => _actor.StateAt(State)!.Branches.Any(b => b.Number == Request) ? Request : 0;

    private bool Advance()
    {
        var request = Taken;
        var changed = request != _lastRequest;
        var seen = _lastRequest;
        _lastRequest = request;
        Deferred = false;
        if (Clock >= Length(State))
        {
            var taken = Roll(b => b.Number == request || b.Number == AnyRequest);
            Enter(taken?.State ?? State);
            if (KeepsLostRequests && changed && request != 0 && taken?.Number != request)
            {
                _lastRequest = seen;
                Deferred = true;
            }
            return true;
        }
        // A new request can cut the animation short through a branch that interrupts. Either way,
        // the original doesn't advance the animation on the tick the request changes, so the tick after
        // a state is entered for a request it has no branch for doesn't advance it either.
        if (changed)
        {
            if (Roll(b => b.Number == request && b.Interrupts) is not { } branch)
                return false;
            Enter(branch.State);
            return true;
        }
        Clock++;
        return false;
    }

    /// <summary>Rolls 0–99 (<c>Range(0, 99)</c>) and walks the branches in order, subtracting each match's chance.</summary>
    private ActorBranch? Roll(Func<ActorBranch, bool> matches)
    {
        var roll = _rolls.Range(0, 99);
        foreach (var branch in _actor.StateAt(State)!.Branches)
        {
            if (matches(branch) && (roll -= branch.Chance) < 1)
                return branch;
        }
        return null;
    }
}
