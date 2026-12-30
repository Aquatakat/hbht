using System.Numerics;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's openings in NA 1.0's Overworld (docs/systems/plugins.md#openings): through an unseen barrier in I08 that H08's collision has a
/// copy of, one that's always there and one that comes with a flag as <c>world.regate</c> asks.
/// </summary>
public sealed class OpeningPlayTests : IDisposable
{
    private const float X = 3, Y = -20.7f, Z = 41;
    private static readonly RecordId Flag = RecordId.Parse("ways:flag/open");

    private readonly TempPlugins _temp = new();
    private readonly Na10Import _fixture;

    public OpeningPlayTests(Na10Import fixture) => _fixture = fixture;

    public void Dispose() => _temp.Dispose();

    private PluginSet Set(string more) => PluginSet.Load([_fixture.Data.Dir, _temp.Add("ways", ["aidyn"],
        ("flags.json", """[ { "id": "ways:flag/open", "label": "The way is open" } ]"""),
        ("i08.json", FormattableString.Invariant($$"""
            { "patch": "aidyn:chunk/0/I08", "objects": [ { "type": "opening", "index": "ways:gap", "position": [{{X}}, {{Y}}, {{Z}}], "size": [3, 4, 3]{{more}} } ] }
            """)))]);

    private static (TrekLoop Trek, GameState Game) Start(PluginSet set)
    {
        var game = GameState.NewGame(set);
        var mapSet = set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var start = GameStart.OfNewGame(set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(40, Y + 1, 79.5f) };
        var trek = GameSession.Start(game, new NullTrekHost(), new ZoneEngine(game, streamer), start).Trek;
        trek.Peaceful = true;
        Tick(trek);
        return (trek, game);
    }

    private static void Tick(TrekLoop trek)
    {
        for (var i = 0; i < 5; i++)
            trek.Tick(() => new PlayerInput(Vector2.Zero));
    }

    /// <summary>Whether something's in the way at chest height, going through the barrier so far from the opening's middle.</summary>
    private static bool Blocks(TrekLoop trek, float beside = 0)
    {
        var at = trek.Chunks.Origin(trek.Chunks.Find("I08")!) + new Vector3(X, Y + 1.2f, Z + beside);
        return SpherePhysics.Blocked(trek.Chunks.World, at + new Vector3(1.4f, 0, 0), at - new Vector3(1.4f, 0, 0), 0.1f);
    }

    [Fact]
    public void AnOpeningGoesThroughABarrierAndItsNeighboursCopy()
    {
        var set = Set("");
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        var (whole, _) = Start(_fixture.Data.Set);
        Assert.False(whole.Chunks.World.HasOpenings);
        Assert.True(Blocks(whole));
        var (trek, _) = Start(set);
        Assert.False(Blocks(trek));
        Assert.True(Blocks(trek, 3));

        // As far from it as unloads the chunk and back, it's as it was.
        var count = trek.Chunks.World.Count;
        var home = trek.Player.Sphere.Position;
        trek.Chunks.Update(home + new Vector3(400, 0, 0));
        Assert.False(trek.Chunks.World.HasOpenings);
        trek.Chunks.Update(home);
        Assert.Equal(count, trek.Chunks.World.Count);
        Assert.False(Blocks(trek));

        // The editor's ground has it open too.
        var ground = new MapGround(set, set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0)));
        ground.AddAbout(home);
        Assert.True(ground.World.HasOpenings);
        Assert.NotEmpty(ground.Follow(_fixture.Data.Set));
        Assert.False(ground.World.HasOpenings);
    }

    /// <summary>The wall of J08's ruined house is gone from what's drawn while the opening that hides it is there, and one that doesn't hide it leaves it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWallIsHiddenAsTheFlagIsSet(bool hides)
    {
        var set = PluginSet.Load([_fixture.Data.Dir, _temp.Add("ways", ["aidyn"],
            ("flags.json", """[ { "id": "ways:flag/open", "label": "The way is open" } ]"""),
            ("j08.json", $$"""
                { "patch": "aidyn:chunk/0/J08", "objects": [ { "type": "opening", "index": "ways:door", "position": [58, -19.17, 8.9], "size": [2, 3, 2],
                  "hides": {{(hides ? "true" : "false")}}, "visible": { "flag": "ways:flag/open" } } ] }
                """))]);
        var game = GameState.NewGame(set);
        var mapSet = set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var j08 = set.Get<ChunkRecord>(ChunkRecord.IdOf(0, 10, 8));
        var origin = mapSet.Origin(j08);
        streamer.Update(origin + new Vector3(58, -19, 12));
        var reopened = 0;
        streamer.Reopened += () => reopened++;
        // Through the wall at chest height, from outside.
        bool Seen() => streamer.Visible!.Hides(origin + new Vector3(58.3f, -17.8f, 6), origin + new Vector3(58.3f, -17.8f, 11))
            || streamer.Visible!.Hides(origin + new Vector3(58.3f, -17.8f, 11), origin + new Vector3(58.3f, -17.8f, 6));
        Assert.True(Seen());
        foreach (var isOpen in new[] { true, false })
        {
            game.Flags.Set(Flag, isOpen);
            streamer.GateAgain();
            Assert.Equal(!(isOpen && hides), Seen());
            Assert.Equal(isOpen && hides ? 1 : 0, streamer.Undrawn(j08).Count);
            // The chunk beside it, whose scenes may reach over, isn't drawn there either.
            Assert.Equal(streamer.Undrawn(j08).Count, streamer.Undrawn(set.Get<ChunkRecord>(ChunkRecord.IdOf(0, 9, 8))).Count);
        }
        Assert.Equal(hides ? 2 : 0, reopened);
    }

    [Fact]
    public void OneWithAFlagOpensAsTheFlagIsSet()
    {
        var (trek, game) = Start(Set(""", "visible": { "flag": "ways:flag/open" }"""));
        var count = trek.Chunks.World.Count;
        foreach (var isOpen in new[] { true, false, true })
        {
            Assert.Equal(isOpen, Blocks(trek));
            game.Flags.Set(Flag, isOpen);
            ((HBHT.Core.Scripts.IScriptWorld)game).Regate();
            Tick(trek);
            Assert.False(game.RegateAsked);
            Assert.Equal(!isOpen, Blocks(trek));
        }
        Assert.NotEqual(count, trek.Chunks.World.Count);
    }
}
