using HBHT.Core.Actors;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Mods' edits to a real actor of NA 1.0's base plugin, merged by the loader and played through the state machine: Brenna's
/// (<c>0x29E3</c>), whose idle (state 0) has a branch for each of thirteen requests, then idle's own, then any. Request 11 is none of them.
/// </summary>
public sealed class ActorModTests(Na10Import fixture) : IDisposable
{
    private static readonly RecordId Brenna = RecordId.Parse("aidyn:actor/0x29E3");
    private static readonly RecordId Wave = RecordId.Parse("aidyn:animation/0x29C9");
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A mod that adds a state, <c>&lt;mod&gt;:wave</c>, which goes back to idle, and a branch to it from idle for request 11, tried first.</summary>
    private static string AddsWave(string mod) => $$"""
        { "patch": "aidyn:actor/0x29E3", "states": [
          { "index": "{{mod}}:wave", "animation": "aidyn:animation/0x29C9", "branches": [{ "chance": 100, "state": 0 }] },
          { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/11", "chance": 100, "interrupts": true, "state": "{{mod}}:wave" }] } }
        ] }
        """;

    private PluginSet Load(params (string Mod, string Json)[] mods) =>
        PluginSet.Load([fixture.Data.Dir, .. mods.Select(m => _temp.Add(m.Mod, ["aidyn"], ("mod.json", m.Json)))]);

    private static ActorStateMachine Machine(ActorRecord actor) => new(actor, _ => 4, new Lcg(0));

    [Fact]
    public void AModChangesOneStatesAnimation()
    {
        var set = Load(("swap", """{ "patch": "aidyn:actor/0x29E3", "states": [{ "index": 17, "animation": "aidyn:animation/0x29C9" }] }"""));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var base_ = fixture.Data.Set.Get<ActorRecord>(Brenna);
        var modded = set.Get<ActorRecord>(Brenna);

        Assert.Equal(Wave, modded.StateAt(17)!.Animation);
        Assert.Equal(base_.StateAt(17)!.Branches, modded.StateAt(17)!.Branches);
        Assert.Equal(base_.States.Count, modded.States.Count);
        Assert.All(base_.States.Where(s => s.Index != 17), s => Assert.Equal(s.Animation, modded.StateAt(s.Index)!.Animation));
    }

    [Fact]
    public void AModAddsAStateAndABranchToItFromABaseState()
    {
        var set = Load(("wave", AddsWave("wave")));
        Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
        var base_ = fixture.Data.Set.Get<ActorRecord>(Brenna);
        var actor = set.Get<ActorRecord>(Brenna);

        // The mod's state takes the position after the base's last; idle's other branches are as they were, after the mod's.
        Assert.Equal(base_.Positions + 1, actor.Positions);
        var wave = actor.StateAt(base_.Positions)!;
        Assert.Equal(Wave, wave.Animation);
        Assert.Equal(base_.StateAt(0)!.Branches, actor.StateAt(0)!.Branches.Skip(1));

        var machine = Machine(actor);
        machine.Request = 11;
        Assert.True(machine.Tick());
        Assert.Equal(wave.Index, machine.State);
        machine.Request = 0;
        while (!machine.Tick())
        {
        }
        Assert.Equal(0, machine.State);
    }

    [Fact]
    public void TwoModsEachAddAStateToTheSameActorInEitherLoadOrder()
    {
        var count = fixture.Data.Set.Get<ActorRecord>(Brenna).Positions;
        foreach (var mods in new[] { new[] { "amod", "bmod" }, ["bmod", "amod"] })
        {
            // PluginSet.Load takes the folders in the load order given; each mod's state is placed in it.
            var set = Load([.. mods.Select(m => (m, AddsWave(m)))]);
            Assert.True(set.ValidateHeld(unread: false).IsClean, set.ValidateHeld(unread: false).Describe());
            var actor = set.Get<ActorRecord>(Brenna);
            Assert.Equal(count + 2, actor.Positions);

            // Idle's first two branches are the earlier mod's, then the later's (prepends at one place go in load order), each to its
            // own state; the earlier's is the one request 11 takes.
            var branches = actor.StateAt(0)!.Branches;
            Assert.Equal([count, count + 1], branches.Take(2).Select(b => b.State));
            Assert.All(branches.Take(2), b => Assert.Equal(Wave, actor.StateAt(b.State)!.Animation));
            var machine = Machine(actor);
            machine.Request = 11;
            machine.Tick();
            Assert.Equal(count, machine.State);
        }
    }

    [Fact]
    public void ABranchToAStateThatIsntThereIsAProblemOfTheModThatWroteIt()
    {
        var set = Load(("lost", """
            { "patch": "aidyn:actor/0x29E3", "states": [
              { "index": 0, "branches": { "$prepend": [{ "request": "aidyn:request/11", "chance": 100, "state": "lost:nowhere" }] } },
              { "index": 1, "branches": { "$append": [{ "chance": 100, "state": 99 }] } }
            ] }
            """));
        var problems = set.ValidateHeld(unread: false).Problems;
        Assert.Equal(2, problems.Count);
        Assert.All(problems, p => Assert.Equal(("lost", Brenna), (p.Plugin, p.Record)));
        Assert.Contains(problems, p => p.Message.Contains("states[lost:nowhere]", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Message.Contains("states[99]", StringComparison.Ordinal));
    }
}
