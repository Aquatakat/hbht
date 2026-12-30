using System.Globalization;
using System.Numerics;
using HBHT.Core.Chunks;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Scene objects that block the way as ground to place and drag things on (<see cref="MapGround"/>, docs/systems/editor.md#placing-on-the-map).</summary>
public sealed class SolidGroundTests : IDisposable
{
    private static readonly RecordId Set = RecordId.Parse("aidyn:mapset/0"), Hut = RecordId.Parse("aidyn:mapobject/0/A01/huts:hut");

    // The test hut on its back: its front wall is a level platform 2 up, over X -2 to 2 and Z -2.5 to 0 of its place.
    private const string OnItsBack = "[-1.5707963, 0, 0]", Upright = "[0, 0, 0]";
    private const float Top = 2;

    private readonly TempPlugins _temp = new();
    private readonly string _base;

    public SolidGroundTests() => _base = _temp.Add("aidyn", null,
        ("mapsets.json", """[{ "id": "aidyn:mapset/0", "label": "Overworld", "cellSize": 100 }]"""),
        ("flags.json", """[{ "id": "aidyn:flag/1", "label": "Built" }]"""),
        ("chunks.json", """[{ "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1", "objects": [] }]"""));

    public void Dispose() => _temp.Dispose();

    /// <summary>The plugins with a hut in the chunk, or none.</summary>
    private PluginSet With(string? at = "[50, 0, 50]", string rotation = OnItsBack, string scale = "[1, 1, 1]", string more = "\"blocks\": true", byte[]? model = null)
    {
        var hut = at is null ? "" : $$"""
            { "type": "scene", "index": "huts:hut", "position": {{at}}, "radius": 60, "models": [{ "model": "huts:scene/hut", "drawDistance": 60 }], "rotation": {{rotation}}, "scale": {{scale}}, "flags": "Solid", {{more}} }
            """;
        var mod = _temp.Mod("huts", $$"""[{ "patch": "aidyn:chunk/0/A01", "objects": [{{hut}}] }]""");
        var scenes = Directory.CreateDirectory(Path.Combine(mod, "assets", "huts", "scene")).FullName;
        Write("hut.glb", model ?? TestArt.Hut());
        Write("low.glb", TestArt.Hut(j => j["nodes"]![0]!["scale"] = new System.Text.Json.Nodes.JsonArray(1, 1, 0.5)));
        return PluginSet.Load([_base, mod]);

        // One that's the same stays the file it was.
        void Write(string name, byte[] file)
        {
            var path = Path.Combine(scenes, name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(file))
                File.WriteAllBytes(path, file);
        }
    }

    /// <summary>The chunk's ground is level at 0, and only given here: no file has it, so it's gone if the chunk is ever read again.</summary>
    private static MapGround Ground(PluginSet plugins)
    {
        var ground = new MapGround(plugins, plugins.Get<MapSetRecord>(Set));
        ground.Add(plugins.ChunkAt(Set, 1, 1)!, [.. Worlds.Floor(0, 0, 100, 0, 100)]);
        return ground;
    }

    private static float Highest(MapGround ground, float x = 150.3f, float z = 148.9f, IReadOnlySet<RecordId>? but = null) => ground.HeightsAt(new Vector3(x, 0, z), but).Max();

    private static void Near(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < 0.03f, $"{actual}, not {expected}");

    [Fact]
    public void ItsTopIsAFloorAndItsNotItsOwnGround()
    {
        var ground = Ground(With());
        Assert.Equal(Top, Highest(ground), 0.001);
        Assert.Equal(0, Highest(ground, z: 152), 0.001);
        Assert.Equal(0, Highest(ground, but: new HashSet<RecordId> { Hut }), 0.001);
        Assert.Equal(Top, ground.FloorUnder(new(150.3f, 5, 148.9f))!.Value, 0.001);
        Assert.Equal(0, ground.FloorUnder(new(150.3f, 5, 148.9f), new HashSet<RecordId> { Hut })!.Value, 0.001);
        Assert.Equal(0, ground.SlopeAt(new(150.3f, Top, 148.9f)), 0.1);
        // Where the game sets someone down who's placed on it.
        var (feet, grounded) = ground.Stands(new(150.3f, Top, 148.9f), new EntityBody(default, 0.5f, 1, 1.7f));
        Assert.True(grounded);
        Near(new(150.3f, Top, 148.9f), feet);
    }

    /// <summary>Each edit changes the ground as it changes the object, and the chunk's own collision isn't read again.</summary>
    [Fact]
    public void ItFollowsEveryEdit()
    {
        var ground = Ground(With());
        var key = new ChunkKey(Set, 1, 1);
        Assert.Empty(ground.Follow(With()));

        void Now(PluginSet plugins, float here, float there = 0)
        {
            Assert.Equal([key], ground.Follow(plugins));
            Assert.Equal(here, Highest(ground), 0.01);
            Assert.Equal(there, Highest(ground, 170.3f), 0.01);
            Assert.Equal(0, ground.HeightsAt(new(120, 0, 120)).Single(), 0.001);
            Assert.Empty(ground.Follow(plugins));
        }
        Now(With("[70, 0, 50]"), 0, Top);
        Now(With("[50, 0, 50]"), Top);
        Now(With(scale: "[1, 3, 3]"), 3 * Top);
        // Turned half round, its top is the back wall's, on the other side of it.
        Now(With(rotation: "[1.5707963, 0, 0]"), 0);
        Now(With(), Top);
        Now(With(more: "\"blocks\": false"), 0);
        Now(With(more: "\"blocks\": true, \"shape\": \"huts:scene/low\""), Top / 2);
        Now(With(), Top);
        Now(With(model: TestArt.Hut(j => j["nodes"]![0]!["scale"] = new System.Text.Json.Nodes.JsonArray(1, 1, 0.75))), Top * 0.75f);
        Now(With(null), 0);
    }

    [Fact]
    public void ItsThereIfItIsWithNoFlagsSet()
    {
        Assert.Equal(0, Highest(Ground(With(more: "\"blocks\": true, \"visible\": { \"flag\": \"aidyn:flag/1\" }"))), 0.001);
        Assert.Equal(Top, Highest(Ground(With(more: "\"blocks\": true, \"visible\": { \"flag\": \"aidyn:flag/1\", \"inverted\": true }"))), 0.001);
    }

    /// <summary>However it's moved, the hut stays on the ground and doesn't climb onto itself.</summary>
    [Theory]
    [InlineData(Upright)]
    [InlineData(OnItsBack)]
    public void AHutDraggedOverLevelGroundStaysOnIt(string rotation)
    {
        var ground = Ground(With(rotation: rotation));
        MapDrag Drag() => new(ground, [new Dragged(new(150, 0, 150))], new HashSet<RecordId> { Hut });
        var eye = new Vector3(150, 40, 170);
        var drag = Drag();
        for (var i = 0; i <= 60; i++)
        {
            var to = new Vector3(150 - 3 + i * 0.1f, 0, 150 - 3 + i * 0.1f);
            drag.Point(eye, to - eye);
            Near(to, drag.Places[0]);
        }
        drag = Drag();
        for (var i = 0; i < 40; i++)
        {
            drag.Across(0.1f, -0.1f);
            Assert.Equal(0, drag.Places[0].Y, 0.001);
        }
        drag = Drag();
        drag.Lift(3);
        drag.Drop();
        Near(new(150, 0, 150), drag.Places[0]);
        Assert.False(drag.NextFloor(up: true));
        Assert.True(drag.Place(new(150.5f, 1, 149)));
        Assert.Equal(1, drag.Over, 0.001);
    }

    [Fact]
    public void SomeoneIsDraggedOntoAPlatformAndARoofAndOffThem()
    {
        var ground = Ground(With());
        var eye = new Vector3(150, 40, 170);
        var drag = new MapDrag(ground, [new Dragged(new(140, 0, 150), Stands: true)], new HashSet<RecordId> { RecordId.Parse("aidyn:mapobject/0/A01/huts:someone") });
        drag.Point(eye, new Vector3(150.3f, Top, 148.9f) - eye);
        Near(new(150.3f, Top, 148.9f), drag.Places[0]);
        drag.Point(eye, new Vector3(156, 0, 155) - eye);
        Near(new(156, 0, 155), drag.Places[0]);

        ground.Follow(With(rotation: Upright));
        // There's room in it, so its ground is where they go, as in a house. Its roof is the next floor: 4 up at its middle, and 2.4 at 2.5 from there.
        drag.Point(eye, new Vector3(150, 0, 151) - eye);
        Near(new(150, 0, 151), drag.Places[0]);
        Assert.True(drag.NextFloor(up: true));
        Near(new(150, 3.36f, 151), drag.Places[0]);
    }

    /// <summary>Someone who stands on a platform that's dragged with them stays on it.</summary>
    [Fact]
    public void WhoeverStandsOnItGoesWithIt()
    {
        var ground = Ground(With());
        var drag = new MapDrag(ground, [new Dragged(new(150, 0, 150)), new Dragged(new(150.3f, Top, 148.9f), Stands: true, Feet: Top), new Dragged(new(140, 0, 150), Stands: true)],
            new HashSet<RecordId> { Hut, RecordId.Parse("aidyn:mapobject/0/A01/huts:a"), RecordId.Parse("aidyn:mapobject/0/A01/huts:b") });
        Assert.True(drag.Across(10, 5));
        Assert.Collection(drag.Places, p => Near(new(160, 0, 155), p), p => Near(new(160.3f, Top, 153.9f), p), p => Near(new(150, 0, 155), p));
    }
}
