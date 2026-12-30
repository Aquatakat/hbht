using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>The ground where standing has something on the map reach the player (<see cref="ReachedGround"/>, docs/systems/editor.md#the-ground-they-reach).</summary>
public sealed class ReachedGroundTests : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly MapGround _ground;
    private readonly ChunkRecord _chunk;

    // A01 over X and Z from 100 to 200, level at 0, with a bridge 8 up, and a slope beside it. Its grid is of 10 by 10 cells, and the first tripwire is listed only in those from X 40 to 60, Z 40 to 50.
    public ReachedGroundTests()
    {
        var plugins = _temp.Aidyn(
            ("mapsets.json", """[{ "id": "aidyn:mapset/0", "label": "Overworld", "cellSize": 100 }]"""),
            ("chunks.json", """
                [{ "id": "aidyn:chunk/0/A01", "mapSet": "aidyn:mapset/0", "row": 1, "column": 1, "terrain": "aidyn:terrain/1",
                  "grid": { "origin": [0, 0], "cellSize": [10, 10], "columns": 10, "rows": 10 },
                  "objects": [
                    { "type": "tripwire", "index": 0, "position": [50, 0, 50], "radius": 4, "cells": [44, 45] },
                    { "type": "tripwire", "index": 1, "position": [50, 0, 50], "radius": 4 },
                    { "type": "container", "index": 2, "position": [50, 0, 50], "radius": 1, "reach": 2 },
                    { "type": "light", "index": 3, "position": [50, 0, 50], "radius": 4 }
                  ] }]
                """));
        var set = plugins.Get<MapSetRecord>(RecordId.Parse("aidyn:mapset/0"));
        _chunk = plugins.ChunkAt(set.Id, 1, 1)!;
        _ground = new MapGround(plugins, set);
        _ground.Add(_chunk, [.. Worlds.Floor(0, 0, 80, 0, 100), .. Worlds.Floor(8, 0, 80, 45, 55), Worlds.Triangle(new(80, 0, 0), new(80, 0, 100), new(100, 20, 100)), Worlds.Triangle(new(80, 0, 0), new(100, 20, 100), new(100, 20, 0))]);
    }

    public void Dispose() => _temp.Dispose();

    private ReachedGround? Near(int index, float reach, Vector3? at = null, bool byCells = true) => ReachedGround.Near(_ground, _chunk, _chunk.Object(index)!, at ?? new(150, 0, 150), reach, byCells);

    /// <summary>Whether the overlay is coloured at a spot, as the shader has it.</summary>
    private static bool Has(ReachedGround ground, Vector3 at) => ground.Floors.Any(f =>
    {
        float Side(Vector3 a, Vector3 b) => (b.X - a.X) * (at.Z - a.Z) - (b.Z - a.Z) * (at.X - a.X);
        var (x, y, z) = (Side(f.A, f.B), Side(f.B, f.C), Side(f.C, f.A));
        var plane = Plane.CreateFromVertices(f.A, f.B, f.C);
        var by = at + new Vector3(0, f.Lift, 0) - ground.About;
        return (x >= 0 && y >= 0 && z >= 0 || x <= 0 && y <= 0 && z <= 0) && MathF.Abs(Plane.DotCoordinate(plane, at)) < 0.01f
            && (ground.IsFlat ? new Vector2(by.X, by.Z).Length() : by.Length()) <= ground.Range;
    });

    [Fact]
    public void ItsMeasuredToThePlayersMiddle()
    {
        // 0.5 over the ground, so a ball of 4 comes to 3.97 across it, and one whose middle is 4.4 up, which is clear of the ground, still sets it off.
        var reached = Near(1, 4)!;
        Assert.True(Has(reached, new(153.95f, 0, 150)));
        Assert.False(Has(reached, new(153.99f, 0, 150)));
        Assert.True(Has(Near(1, 4, new(150, 4.4f, 150))!, new(150, 0, 150)));
        Assert.False(Has(Near(1, 4, new(150, 4.6f, 150))!, new(150, 0, 150)));
    }

    [Fact]
    public void AContainersHasThePlayersSizeToo()
    {
        var reached = Near(2, 2)!;
        Assert.Equal(2.5f, reached.Range);
        Assert.True(Has(reached, new(152.4f, 0, 150)));
    }

    [Fact]
    public void EveryFloorWithinItIsReached()
    {
        var reached = Near(1, 6, new(150, 4, 150))!;
        Assert.True(Has(reached, new(150, 0, 150)));
        Assert.True(Has(reached, new(150, 8, 150)));
        Assert.False(Has(Near(1, 4)!, new(150, 8, 150)));
    }

    [Fact]
    public void OnASlopeHisMiddleIsHigherOverTheSpot() => Assert.All(Near(1, 4, new(190, 10, 120))!.Floors.Where(f => f.A.X > 180.1f), f => Assert.Equal(0.5f * MathF.Sqrt(2), f.Lift, 0.001f));

    [Fact]
    public void ItsCutToTheCellsThatListIt()
    {
        var reached = Near(0, 4)!;
        Assert.True(Has(reached, new(147, 0, 149)));
        Assert.True(Has(reached, new(153, 0, 149)));
        Assert.False(Has(reached, new(150, 0, 151)));
        // The cut is along Z 50, all the way across, on the ground and on the bridge over it.
        Assert.NotEmpty(reached.Cuts);
        Assert.All(reached.Cuts, c => Assert.True(c.A.Z == 150 && c.B.Z == 150));
        Assert.Equal(8, reached.Cuts.Where(c => c.A.Y == 0).Sum(c => Vector3.Distance(c.A, c.B)), 0.01);
        // Once it's moved or reaches further, it's looked for all about.
        var moved = Near(0, 4, byCells: false)!;
        Assert.True(Has(moved, new(150, 0, 151)));
        Assert.Empty(moved.Cuts);
    }

    [Fact]
    public void ItEndsWithItsChunk()
    {
        var reached = Near(1, 4, new(150, 0, 102))!;
        Assert.All(reached.Floors, f => Assert.True(MathF.Min(f.A.Z, MathF.Min(f.B.Z, f.C.Z)) >= 100));
        Assert.All(reached.Cuts, c => Assert.True(c.A.Z == 100 && c.B.Z == 100));
        Assert.NotEmpty(reached.Cuts);
    }

    [Fact]
    public void WhatIsntByWhereThePlayerStandsHasNone() => Assert.Null(Near(3, 4));

    [Fact]
    public void AcrossTheGroundHeightIsNothing()
    {
        var reached = ReachedGround.Across(_ground, new(150, 0, 150), 6);
        Assert.True(Has(reached, new(155.9f, 0, 150)));
        Assert.True(Has(reached, new(150, 8, 150)));
        Assert.False(Has(reached, new(156.1f, 0, 150)));
    }
}
