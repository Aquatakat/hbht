using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Where things go on a map as they're dragged, nudged and lifted, as a function of where the mouse points (docs/systems/editor.md#placing-on-the-map).</summary>
public sealed class MapDragTests : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly MapGround _ground;

    // Two chunks, A01 over X and Z from 100 to 200, and A02 over Z from 200 to 300. A01 is level to X 150, slopes up 10 to X 170 and is level from there to a little past its edge. A bridge 8 up crosses
    // the level part, there's a hole in it, and a flight of steps.
    public MapDragTests()
    {
        var plugins = _temp.Aidyn(
            ("mapsets.json", """[{ "id": "aidyn:mapset/0", "label": "Overworld", "cellSize": 100 }]"""),
            ("chunks.json", """
                [
                  { "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1", "objects": [] },
                  { "id": "aidyn:chunk/0/A02", "mapSet": "aidyn:mapset/0", "row": 1, "column": 2, "terrain": "aidyn:terrain/1", "objects": [] }
                ]
                """));
        var set = plugins.Get<MapSetRecord>(RecordId.Parse("aidyn:mapset/0"));
        _ground = new MapGround(plugins, set);
        List<CollisionTriangle> first =
        [
            .. Worlds.Floor(0, 0, 50, 0, 60), .. Worlds.Floor(0, 0, 20, 60, 70), .. Worlds.Floor(0, 26, 50, 60, 70), .. Worlds.Floor(0, 0, 50, 70, 100),
            Worlds.Triangle(new(50, 0, 0), new(50, 0, 100), new(70, 10, 100)), Worlds.Triangle(new(50, 0, 0), new(70, 10, 100), new(70, 10, 0)),
            .. Worlds.Floor(10, 70, 110, 0, 100),
            .. Worlds.Floor(8, 5, 45, 20, 30),
            .. Enumerable.Range(1, 6).SelectMany(i => Worlds.Floor(0.6f * i, 10 + 2 * i, 12 + 2 * i, 80, 95)),
        ];
        _ground.Add(plugins.ChunkAt(set.Id, 1, 1)!, first);
        _ground.Add(plugins.ChunkAt(set.Id, 1, 2)!, [.. Worlds.Floor(0, 0, 100, 0, 100)]);
    }

    public void Dispose() => _temp.Dispose();

    private static readonly Vector3 Eye = new(130, 60, 160);

    private MapDrag Drag(Vector3 from, string? stays = null) => new(_ground, [new Dragged(from, Stays: stays)]);

    /// <summary>Points at a place from the eye, a little at a time as a mouse goes, and says where the thing ends up.</summary>
    private static Vector3 To(MapDrag drag, Vector3 at, Vector3? eye = null, int moves = 1)
    {
        var (from, start) = (eye ?? Eye, drag.Foot);
        for (var i = 1; i <= moves; i++)
            drag.Point(from, Vector3.Lerp(start, at, i / (float)moves) - from);
        return drag.Places[0];
    }

    private static void Near(Vector3 expected, Vector3 actual) => Assert.True(Vector3.Distance(expected, actual) < 0.02f, $"{actual}, not {expected}");

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void ItGoesUpAndDownASlopeUnderTheMouse(int moves)
    {
        var drag = Drag(new(130, 0, 150));
        Near(new(160, 5, 150), To(drag, new(160, 5, 150), moves: moves));
        Near(new(180, 10, 140), To(drag, new(180, 10, 140), moves: moves));
        Near(new(148, 0, 150), To(drag, new(148, 0, 150), moves: moves));
        Assert.Null(drag.Held);
    }

    [Fact]
    public void ItGoesUpSteps()
    {
        var drag = Drag(new(109, 0, 185));
        Near(new(119, 2.4f, 185), To(drag, new(119, 2.4f, 185), moves: 10));
        Near(new(123, 3.6f, 190), To(drag, new(123, 3.6f, 190)));
    }

    /// <summary>The bridge is what's seen, and the ground under it is the floor that the thing is on.</summary>
    [Fact]
    public void UnderABridgeItStaysUnderIt()
    {
        var drag = Drag(new(125, 0, 112));
        Near(new(125, 0, 125), To(drag, new(125, 0, 125), moves: 20));
        Near(new(125, 0, 140), To(drag, new(125, 0, 140), moves: 20));
    }

    [Fact]
    public void OnABridgeItStaysOnItUntilItsPointedOffIt()
    {
        var drag = Drag(new(110, 8, 125));
        Near(new(140, 8, 125), To(drag, new(140, 8, 125), moves: 20));
        Near(new(140, 0, 150), To(drag, new(140, 0, 150)));
        // And now that it's under it, it stays there.
        var eye = new Vector3(130, 60, 125);
        To(drag, new(130, 8, 125), eye);
        Assert.Equal(0, drag.Places[0].Y, 0.01);
        Assert.True(drag.NextFloor(up: true));
        Near(new(130, 8, 125), drag.Places[0]);
        Assert.False(drag.NextFloor(up: true));
        Assert.NotNull(drag.Held);
    }

    [Fact]
    public void AHoleIsGoneOverAndNotInto()
    {
        var drag = Drag(new(115, 0, 165));
        Near(new(119, 0, 165), To(drag, new(119, 0, 165)));
        Near(new(119, 0, 165), To(drag, new(123, 0, 165)));
        Assert.Equal("There's no ground there.", drag.Held);
        Near(new(130, 0, 165), To(drag, new(130, 0, 165)));
        Assert.Null(drag.Held);
    }

    [Fact]
    public void ItGoesIntoTheNextChunkAndNotWhereNoneIs()
    {
        var drag = Drag(new(130, 0, 190));
        Near(new(130, 0, 230), To(drag, new(130, 0, 230), moves: 10));
        drag = Drag(new(190, 10, 150));
        // There's ground past the edge, and no chunk for anything to be in.
        Near(new(190, 10, 150), To(drag, new(205, 10, 150)));
        Assert.Contains("No chunk", drag.Held);
        To(drag, new(230, 10, 150));
        Near(new(190, 10, 150), drag.Places[0]);
    }

    /// <summary>One of the base game's goes along the edge of its chunk, and no further.</summary>
    [Fact]
    public void WhatStaysInItsChunkIsHeldAtItsEdge()
    {
        var drag = Drag(new(130, 0, 190), stays: "It's the base game's.");
        var at = To(drag, new(140, 0, 230), moves: 10);
        Assert.Equal("It's the base game's.", drag.Held);
        Assert.InRange(at.Z, 199.9f, 199.9999f);
        Assert.Equal(140, at.X, 0.02);
        Near(new(135, 0, 180), To(drag, new(135, 0, 180)));
        Assert.Null(drag.Held);
    }

    /// <summary>Each on its own floor, as high over it as it was: a lamp on a post goes up the slope with whoever is beside it.</summary>
    [Fact]
    public void SeveralGoTogether()
    {
        var drag = new MapDrag(_ground, [new Dragged(new(130, 1.8f, 150), Stands: true), new Dragged(new(140, 3, 150)), new Dragged(new(120, 0, 145))]);
        Near(new(130, 0, 150), drag.Foot);
        drag.Point(Eye, new Vector3(145, 0, 150) - Eye);
        Assert.Collection(drag.Places, p => Near(new(145, 0, 150), p), p => Near(new(155, 2.5f + 3, 150), p), p => Near(new(135, 0, 145), p));
        // None goes where there's no chunk, so none goes.
        var before = drag.Places;
        drag.Point(Eye, new Vector3(192, 10, 150) - Eye);
        Assert.Equal(before, drag.Places);
    }

    [Fact]
    public void ItsLiftedSetDownAndNudged()
    {
        var drag = Drag(new(130, 0, 150));
        Assert.False(drag.HasMoved);
        drag.Lift(2.5f);
        Near(new(130, 2.5f, 150), drag.Places[0]);
        drag.Across(30, 0);
        Near(new(160, 7.5f, 150), drag.Places[0]);
        drag.Drop();
        Near(new(160, 5, 150), drag.Places[0]);
        Assert.True(drag.Place(new(125, 8, 125)));
        Near(new(125, 8, 125), drag.Places[0]);
        Assert.Equal(0, drag.Over, 0.01);
        Assert.True(drag.Place(new(125, 6, 125)));
        Near(new(125, 6, 125), drag.Places[0]);
        Assert.Equal(6, drag.Over, 0.01);
        Assert.False(drag.Place(new(500, 6, 125)));
    }
}
