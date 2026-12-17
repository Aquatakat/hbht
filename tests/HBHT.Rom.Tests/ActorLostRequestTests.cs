using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A one-shot request that arrives on the tick its state ends: the original's <c>ActorStateMachine.Tick</c> (<c>0x80096570</c>) tests the end
/// first, so an <c>any</c> branch listed before the request's own wins and the request is marked seen and never plays; battle bodies keep it
/// (<see cref="ActorStateMachine.KeepsLostRequests"/>, <c>docs/formats/actors.md</c>).
/// </summary>
public sealed class ActorLostRequestTests(Na10Import fixture, ITestOutputHelper output)
{
    private PluginSet Plugins => fixture.Data.Set;

    private static readonly RecordId Brenna = RecordId.Hex(RecordTypes.Actor, 0x29E3);

    /// <summary>The battle's one-shot requests whose animations are attacks, casts and drinks: 5 and 12 to 18.</summary>
    private static readonly int[] OneShots = [5, 12, 13, 14, 15, 16, 17, 18];

    /// <summary>Every roll 0, so the first branch that matches is the one taken.</summary>
    private sealed class FirstBranch : IRandom
    {
        public uint Next() => 0;
    }

    private int Length(ActorRecord actor, int state) => ActorMotion.AsDrawn(Plugins, actor, new FirstBranch())!.Machine.Length(state);

    private ActorStateMachine Machine(ActorRecord actor, int state, int clock, bool keeps)
    {
        var lengths = ActorMotion.AsDrawn(Plugins, actor, new FirstBranch())!.Machine;
        var machine = new ActorStateMachine(actor, lengths.Length, new FirstBranch()) { KeepsLostRequests = keeps };
        machine.Enter(state);
        for (var i = 1; i < clock; i++)
            machine.Tick();
        Assert.Equal((state, clock), (machine.State, machine.Clock));
        return machine;
    }

    /// <summary>Asks for <paramref name="request"/> through two ticks from the state's last: the states entered.</summary>
    private List<int> AskedAtEnd(ActorRecord actor, int state, int request, bool keeps)
    {
        var machine = Machine(actor, state, Length(actor, state), keeps);
        var entered = new List<int>();
        for (var i = 0; i < 2; i++)
        {
            machine.Request = request;
            if (machine.Tick())
                entered.Add(machine.State);
        }
        return entered;
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(10)]
    public void BrennasSettleStatesDropAnAttackOnTheirLastTickAsTheOriginalDoesAndTheBattleKeepsIt(int state)
    {
        var actor = Plugins.Get<ActorRecord>(Brenna);
        // The state ends on the first tick of the request: any -> 0 is listed before 13 -> 22, and idle then reads 13 as unchanged.
        Assert.DoesNotContain(22, AskedAtEnd(actor, state, 13, keeps: false));
        Assert.Equal([0, 22], AskedAtEnd(actor, state, 13, keeps: true));
        // Once: asked on through further ticks it doesn't play again.
        var machine = Machine(actor, state, Length(actor, state), keeps: true);
        var plays = 0;
        for (var i = 0; i < 6; i++)
        {
            machine.Request = 13;
            plays += machine.Tick() && machine.State == 22 ? 1 : 0;
        }
        Assert.Equal(1, plays);
    }

    /// <summary>
    /// Over every actor of an entity that fights, every state and each one-shot request: where an <c>any</c> is listed before the request's
    /// own branch, arriving on the state's last tick the original drops it, and with the option the interrupt of the state the any leads to
    /// plays within two ticks, into the state the request leads to a tick before the end. Its census is the docs'.
    /// </summary>
    [Fact]
    public void EveryTieOfAFightersActorIsKeptByTheOption()
    {
        var actors = Plugins.All<EntityRecord>(RecordTypes.Entity)
            .Where(e => e.Sheet is not null && e.Body is not null).Select(e => e.Body!.Actor).Distinct().OrderBy(a => a.ToString())
            .Select(id => Plugins.TryGet<ActorRecord>(id)).Where(a => a is not null && ActorMotion.AsDrawn(Plugins, a, new FirstBranch()) is not null).ToList();
        int ties = 0, withInterrupt = 0, sameState = 0, endsOnAny = 0;
        var tied = new HashSet<RecordId>();
        foreach (var actor in actors)
        {
            for (var state = 0; state < actor!.States.Count; state++)
            {
                if (Length(actor, state) < 2)
                    continue;
                foreach (var request in OneShots)
                {
                    var branches = actor.States[state].Branches;
                    if (!branches.Any(b => b.Number == request))
                        continue;
                    if (branches.First(b => b.Number == request || b.Number == ActorStateMachine.AnyRequest).Number != ActorStateMachine.AnyRequest)
                        continue;
                    ties++;
                    tied.Add(actor.Id);
                    // One tick before the end, the request would interrupt into a state, if its branch does.
                    var early = Machine(actor, state, Length(actor, state) - 1, keeps: false);
                    early.Request = request;
                    var interrupts = early.Tick() ? early.State : -1;
                    var off = AskedAtEnd(actor, state, request, keeps: false);
                    var on = AskedAtEnd(actor, state, request, keeps: true);
                    // The original enters the any's state and nothing more: the request is marked seen and reads unchanged there.
                    Assert.Single(off);
                    if (actor.States[off[0]].Branches.Any(b => b.Number == request && b.Interrupts))
                    {
                        withInterrupt++;
                        Assert.Equal(2, on.Count);
                        Assert.Equal(off[0], on[0]);
                        if (on[1] == interrupts)
                            sameState++;
                    }
                    else
                    {
                        Assert.Single(on);
                    }
                    if (interrupts >= 0)
                        endsOnAny++;
                }
            }
        }
        output.WriteLine($"CENSUS {actors.Count} fighters' actors; {ties} ties (state, request) in {tied.Count} actors; of them {endsOnAny} would have "
            + $"interrupted a tick earlier; the option plays {withInterrupt} (the state the any leads to has an interrupt for it), {sameState} of them into the very state "
            + "the request leads to a tick before the end");
        // The census: 6 of the 95 actors, all 196 ties kept, each into the state the request leads to a tick before the end.
        Assert.Equal((196, 196, 196, 6), (ties, withInterrupt, sameState, tied.Count));
    }
}
