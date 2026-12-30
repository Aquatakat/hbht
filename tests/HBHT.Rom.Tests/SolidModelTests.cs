using System.Numerics;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.Physics;
using HBHT.Core.Trek;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's huts in NA 1.0's Overworld that block the way (docs/systems/plugins.md#solid-models): one always there, one with a shape of its
/// own, and one that comes with a flag as <c>world.regate</c> asks.
/// </summary>
public sealed class SolidModelTests : IDisposable
{
    private const float X = 40, Y = -20.7f, Z = 79.5f;
    private static readonly RecordId Flag = RecordId.Parse("huts:flag/built");

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public SolidModelTests(Na10Import fixture)
    {
        static string Hut(string name, float x, float z, string more) => FormattableString.Invariant($$"""
            { "type": "scene", "index": "huts:{{name}}", "position": [{{x}}, {{Y}}, {{z}}], "radius": 60, "models": [{ "model": "huts:scene/hut", "drawDistance": 60 }],
              "rotation": [0, 0, 0], "scale": [1, 1, 1], "tint": [0, 0, 0, 0], "flags": "Solid", {{more}} }
            """);
        var dir = _temp.Add("huts", ["aidyn"], ("flags.json", """[ { "id": "huts:flag/built", "label": "The hut is built" } ]"""),
            ("i08.json", $$"""
            { "patch": "aidyn:chunk/0/I08", "objects": [
              {{Hut("standing", X + 8, Z, "\"blocks\": true")}},
              {{Hut("shaped", X - 8, Z, "\"blocks\": true, \"shape\": \"huts:scene/box\"")}},
              { "type": "scene", "index": "huts:unseen", "position": [{{X - 8}}, {{Y}}, {{Z - 9}}], "radius": 60, "models": [], "rotation": [0, 0, 0], "scale": [1, 1, 1], "tint": [0, 0, 0, 0], "flags": "Solid", "blocks": true, "shape": "huts:scene/box" },
              {{Hut("drawn", X, Z - 9, "\"visible\": null")}},
              {{Hut("built", X, Z, "\"blocks\": true, \"visible\": { \"flag\": \"huts:flag/built\" }")}} ] }
            """));
        var scenes = Directory.CreateDirectory(Path.Combine(dir, "assets", "huts", "scene")).FullName;
        File.WriteAllBytes(Path.Combine(scenes, "hut.glb"), TestArt.Hut());
        // Of see-through walls and no roof: every face of a shape counts.
        File.WriteAllBytes(Path.Combine(scenes, "box.glb"), TestArt.Hut(json =>
        {
            json["nodes"]![0]!.AsObject().Remove("children");
            json["materials"]![0]!["alphaMode"] = "BLEND";
        }));
        _set = PluginSet.Load([fixture.Data.Dir, dir]);
    }

    public void Dispose() => _temp.Dispose();

    private (TrekLoop Trek, GameState Game) Start(float x, float z)
    {
        var game = GameState.NewGame(_set);
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var start = GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "I08", Local = new Vector3(x, Y + 1, z) };
        var trek = GameSession.Start(game, new NullTrekHost(), new ZoneEngine(game, streamer), start).Trek;
        trek.Peaceful = true;
        Tick(trek, 5);
        return (trek, game);
    }

    private static void Tick(TrekLoop trek, int ticks = 1)
    {
        for (var i = 0; i < ticks; i++)
            trek.Tick(() => new PlayerInput(Vector2.Zero));
    }

    private static int Count(TrekLoop trek) => trek.Chunks.World.Count;

    /// <summary>Whether something's in the way at knee height across a hut's middle at a place in the chunk.</summary>
    private static bool Blocks(TrekLoop trek, float x, float z)
    {
        var at = trek.Chunks.Origin(trek.Chunks.Find("I08")!) + new Vector3(x, Y + 1, z);
        return SpherePhysics.Blocked(trek.Chunks.World, at - new Vector3(4, 0, 0), at + new Vector3(4, 0, 0), 0.1f);
    }

    [Fact]
    public void AModsHutBlocksAndOneThatDoesntIsWalkedThrough()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        var (trek, _) = Start(X, Z);
        Assert.True(Blocks(trek, X + 8, Z));
        Assert.True(Blocks(trek, X - 8, Z));
        // A shape with no model isn't seen, and blocks.
        Assert.True(Blocks(trek, X - 8, Z - 9));
        var (_, map) = trek.Chunks.All.First(c => c.Chunk.Name == "I08");
        Assert.True(map.Nearest(map.Objects.OfType<SceneObject>().Single(o => o is { Blocks: true, Models.Count: 0 })).Empty);
        Assert.False(Blocks(trek, X, Z - 9));
        Assert.False(Blocks(trek, X, Z));
    }

    [Fact]
    public void OneBuiltRoundThePlayerBlocksOnceHesOutOfIt()
    {
        var (trek, game) = Start(X, Z);
        var before = Count(trek);
        game.Flags.Set(Flag, true);
        ((HBHT.Core.Scripts.IScriptWorld)game).Regate();
        Tick(trek, 30);
        Assert.True(trek.Chunks.Settling);
        Assert.Equal(before, Count(trek));
        trek.Player.Sphere.Position += new Vector3(0, 0, 4);
        Tick(trek, 2);
        Assert.False(trek.Chunks.Settling);
        Assert.Equal(before + 12, Count(trek));
        Assert.True(Blocks(trek, X, Z));

        // And away from him it comes and goes at once.
        game.Flags.Set(Flag, false);
        ((HBHT.Core.Scripts.IScriptWorld)game).Regate();
        Tick(trek, 2);
        Assert.Equal(before, Count(trek));
        game.Flags.Set(Flag, true);
        ((HBHT.Core.Scripts.IScriptWorld)game).Regate();
        Tick(trek, 2);
        Assert.Equal(before + 12, Count(trek));
    }
}
