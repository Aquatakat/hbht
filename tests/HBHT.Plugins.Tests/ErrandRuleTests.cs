using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>What a wander node's errand can have in it (docs/systems/wanderers.md#errands).</summary>
public sealed class ErrandRuleTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The problems with an errand of these ops, each by which op it's with.</summary>
    private List<(string Path, string Message)> Problems(string ops) => [.. _temp.Aidyn(("chunk.json", $$"""
        { "id": "aidyn:chunk/0/K11", "mapSet": "aidyn:mapset/0", "row": 10, "column": 10, "terrain": "aidyn:terrain/0", "objects": [
          { "type": "wanderNode", "index": 0, "position": [1, 0, 1], "wanderRadius": 1, "wait": 10, "flags": "Move", "next": ["aidyn:mapobject/0/K11/0"], "errand": [{{ops}}] } ] }
        """)).ValidateHeld().Problems.Where(p => p.Path.Contains("errand", StringComparison.Ordinal) && !p.Message.Contains("exist", StringComparison.Ordinal)).Select(p => (p.Path, p.Message))];

    [Fact]
    public void WhoeverComesCanDoTheseThings() => Assert.Empty(Problems("""
        { "op": "actor.face", "entity": "hbht:who/subject", "mark": 3 }, { "op": "actor.animate", "entity": "hbht:who/subject", "request": "aidyn:request/4", "continues": true },
        { "op": "actor.hold", "entity": "hbht:who/subject", "item": "aidyn:item/0x0900", "scale": 0.6 }, { "op": "actor.putAway", "entity": "hbht:who/subject" }, { "op": "script.wait", "ticks": 60 },
        { "op": "sound.play", "sound": "aidyn:sequence/0x0644" }, { "op": "flag.set", "flag": "aidyn:flag/5" }, { "op": "flag.clear", "flag": "aidyn:flag/5" }, { "op": "world.regate" }
        """));

    [Theory]
    [InlineData("""{ "op": "actor.walkTo", "entity": "hbht:who/subject", "mark": 3 }""", "actor.walkTo can't run in an errand. Whoever comes to a node can turn (actor.face)")]
    [InlineData("""{ "op": "party.addExperience", "amount": 5 }""", "party.addExperience can't run in an errand.")]
    [InlineData("""{ "op": "party.addGold", "amount": 5 }""", "party.addGold can't run in an errand.")]
    [InlineData("""{ "op": "check.flag", "flag": "aidyn:flag/5" }""", "check.flag can't run in an errand.")]
    [InlineData("""{ "op": "lua", "file": "aidyn:a.lua", "handler": "go" }""", "lua can't run in an errand.")]
    [InlineData("""{ "op": "actor.putAway", "entity": "aidyn:entity/0x020E" }""", "An errand is done by whoever comes to the node, hbht:who/subject, and not by aidyn:entity/0x020E.")]
    [InlineData("""{ "op": "actor.fade", "entity": "hbht:who/subject", "ticks": 60 }""", "actor.fade can't run in an errand.")]
    [InlineData("""{ "op": "actor.hold", "entity": "hbht:who/subject", "item": "aidyn:item/0x0900", "scale": 0 }""", "What's held is more than 0 times its own size.")]
    [InlineData("""{ "op": "script.wait", "ticks": -1 }""", "A wait is 0 ticks or more.")]
    public void AnythingElseIsRefusedInWords(string op, string says)
    {
        var problems = Problems($$"""{ "op": "script.wait", "ticks": 1 }, {{op}}""");
        var problem = problems.FirstOrDefault(p => p.Message.StartsWith(says, StringComparison.Ordinal));
        Assert.True(problem.Path is not null, string.Join("\n", problems));
        Assert.Equal("objects[0].errand[1]", problem.Path);
    }

    [Fact]
    public void ANodesErrandSetsAndClearsItsFlags()
    {
        var set = _temp.Aidyn(("chunk.json", """
            { "id": "aidyn:chunk/0/K11", "mapSet": "aidyn:mapset/0", "row": 10, "column": 10, "terrain": "aidyn:terrain/0", "objects": [
              { "type": "wanderNode", "index": 0, "position": [1, 0, 1], "wanderRadius": 1, "wait": 10, "flags": "Move", "next": [], "errand": [{ "op": "flag.clear", "flag": "aidyn:flag/5" }] },
              { "type": "wanderNode", "index": 1, "position": [1, 0, 1], "wanderRadius": 1, "wait": 10, "flags": "Move", "next": [], "errand": [{ "op": "flag.set", "flag": "aidyn:flag/5" }] } ] }
            """), ("flags.json", """[{ "id": "aidyn:flag/5", "label": "Lit" }]"""));
        var uses = QuestIndex.Build(set).UsesOf(Flag(5));
        Assert.Equal([("aidyn:mapobject/0/K11/0", FlagAccess.Clear), ("aidyn:mapobject/0/K11/1", FlagAccess.Set)], uses.Where(u => u.Role == FlagRole.Errand).Select(u => (u.By.ToString(), u.Access)).Order());
    }
}
