using System.Numerics;
using HBHT.Core;
using HBHT.Core.Chunks;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Import;
using HBHT.Rom.Maps;

namespace HBHT.Rom.Tests;

/// <summary>
/// The objects a chunk's grid cells list (docs/formats/maps.md#the-grid-in-the-base-plugin): each object carries the cells that list it, for the kinds
/// something weighs by them, and every reader of the grid finds at every cell what it found in the original's lists; a mod's object
/// that says nothing of cells is found by its own position and radius.
/// </summary>
public sealed class ObjectGridTests(Na10Import fixture)
{
    private const float PlayerRadius = 0.6f;

    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>
    /// Every reader of the grid, with the objects it can act on of a cell's list, in the list's order: what each does with the rest is
    /// nothing, so a list that gives the same of these gives the same game.
    /// </summary>
    private static readonly (string Reader, Func<MapObject, bool> ActsOn)[] Readers =
    [
        // MapObjectUse.Reach: InReach is false for any other kind, and it takes the first MaxCandidates that pass, so order counts.
        ("Reach", o => !o.Tangible && o is ContainerObject or TeleporterObject or TripwireObject or ScriptObject or SavePointObject),
        // MapObjectUse.Touch and Touches: tangible objects within their radius; only these three do anything, and the first
        // teleporter or script object ends the walk.
        ("Touch", o => o.Tangible && o is TeleporterObject or TripwireObject or ScriptObject),
        // MapObjectUse.TouchCameras and CameraReaches.
        ("Cameras", o => o is CameraObject),
        // WorldLights.ForBody.
        ("Lights", o => o is LightObject),
        // Pilot.Triggers and WorldGraph.TreadOf ask whether any cell lists a script object (ChunkRecord.Lists), checked below.
        ("Scripts", o => o is ScriptObject),
    ];

    [Fact]
    public void EveryReaderFindsInEveryCellWhatTheOriginalsListsGive()
    {
        var archive = Borg.BorgArchive.Open(TestRoms.Get(RomVersionId.Na10));
        var cellsOf = new Dictionary<RecordId, IReadOnlyList<IReadOnlyList<int>>>();
        var checkedCells = 0;
        var differ = new List<string>();
        foreach (var chunk in Data.ChunkRecords)
        {
            var collision = chunk.Collision!.Value;
            if (!cellsOf.TryGetValue(collision, out var original))
                cellsOf[collision] = original = MapImporter.OriginalCells(Borg9Map.Parse(archive.Read(Convert.ToInt32(collision.Key, 16))));
            var grid = chunk.Grid!;
            Assert.Equal(grid.Columns * grid.Rows, original.Count);
            for (var cell = 0; cell < original.Count; cell++)
            {
                // A point in the middle of the cell, which ListedAt finds the cell of as the game does.
                var point = new Vector3(grid.Origin.X + (cell % grid.Columns + 0.5f) * grid.CellSize.X, 0,
                    grid.Origin.Y + (cell / grid.Columns + 0.5f) * grid.CellSize.Y);
                Assert.Equal(cell, grid.CellAt(point));
                var now = chunk.ListedAt(point).Select(i => chunk.Object(i)!).ToList();
                var then = original[cell].Select(i => chunk.Object(i)!).ToList();
                foreach (var (reader, actsOn) in Readers)
                {
                    if (!now.Where(actsOn).Select(o => o.Index).SequenceEqual(then.Where(actsOn).Select(o => o.Index)))
                        differ.Add($"{chunk.Id} cell {cell}: {reader}");
                }
                checkedCells++;
            }
            // Off the grid, the first cell's.
            Assert.Equal(chunk.ListedAt(new Vector3(grid.Origin.X - 100, 0, grid.Origin.Y - 100)), chunk.ListedAt(
                new Vector3(grid.Origin.X + grid.CellSize.X / 2, 0, grid.Origin.Y + grid.CellSize.Y / 2)));
            // Listed in some cell, as the pilot and the world graph ask.
            var anywhere = original.SelectMany(c => c).ToHashSet();
            foreach (var o in chunk.Objects.Where(o => o is ScriptObject or CameraObject or ContainerObject))
                Assert.Equal(anywhere.Contains(o.Index), chunk.Lists(o));
        }
        Assert.Empty(differ);
        Assert.Equal(629, Data.ChunkRecords.Count);
        Assert.True(checkedCells > 40_000, $"{checkedCells} cells");
    }

    [Fact]
    public void OnlyTheKindsSomethingWeighsCarryCellsAndSeventyFiveOfThemAreListedNowhere()
    {
        var objects = Data.ChunkRecords.SelectMany(c => c.Objects).ToList();
        Assert.All(objects.Where(o => !MapImporter.Listed(o)), o => Assert.True(o.Cells is null && !o.Unlisted));
        Assert.All(objects.Where(MapImporter.Listed), o => Assert.True(o.Cells is { Count: > 0 } != o.Unlisted));
        var unlisted = objects.Where(o => o.Unlisted).GroupBy(o => o.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<string, int> { ["CameraObject"] = 62, ["ScriptObject"] = 12, ["ContainerObject"] = 1 }, unlisted);
        Assert.Equal(52_681, objects.Sum(o => o.Cells?.Count ?? 0));
    }

    // A mod's objects in a base chunk.

    private static readonly RecordId I08 = RecordId.Parse("aidyn:chunk/0/I08");

    /// <summary>A spot in I08 where A reaches nothing and walking sets nothing off, in the base game: the middle of a grid cell.</summary>
    private Vector3 QuietSpot()
    {
        var chunk = Data.Set.Get<ChunkRecord>(I08);
        var grid = chunk.Grid!;
        var play = NewGame(Data.Set);
        var map = Load(play, chunk);
        for (var cell = 0; cell < grid.Columns * grid.Rows; cell++)
        {
            var at = new Vector3(grid.Origin.X + (cell % grid.Columns + 0.5f) * grid.CellSize.X, -20.7f,
                grid.Origin.Y + (cell / grid.Columns + 0.5f) * grid.CellSize.Y);
            if (chunk.Objects.All(o => o is not (ContainerObject or TeleporterObject or TripwireObject or ScriptObject or SavePointObject)
                || Vector3.Distance(o.Position, at) > 25))
            {
                Assert.Null(play.Use.Reach(map, at, Vector2.UnitX, PlayerRadius));
                return at;
            }
        }
        throw new InvalidOperationException("No quiet spot in I08.");
    }

    private static string Mod(string id, Vector3 at, params string[] objects) => $$"""
        [ { "patch": "aidyn:chunk/0/I08", "objects": [ {{string.Join(", ", objects)}} ] } ]
        """;

    private static string V(Vector3 v) => $"[{v.X}, {v.Y}, {v.Z}]";

    [Fact]
    public void AModsObjectAddedToABaseChunkIsFoundByItsPositionAndTwoModsCanEachAddOne()
    {
        var at = QuietSpot();
        using var temp = new TempPlugins();
        // One mod adds a chest and a tangible script object beside it; another, a door a little way off. Neither says anything of cells.
        var chest = at + new Vector3(1.5f, 0, 0);
        var talk = at + new Vector3(0, 0, -6);
        var door = at + new Vector3(-4, 0, 3);
        var a = temp.Add("chests", ["aidyn"], ("chunk.json", Mod("chests", at,
            $$"""{ "type": "container", "index": "chests:chest", "position": {{V(chest)}}, "radius": 10, "kind": "aidyn:containerkind/0", "gold": 5, "reach": 2 }""",
            $$"""{ "type": "script", "index": "chests:talk", "position": {{V(talk)}}, "radius": 2, "tangible": true, "plays": "aidyn:script/0x0391", "stage": "aidyn:chunk/0/I08", "marks": 256, "label": "ModTalk" }""")));
        var b = temp.Add("doors", ["aidyn"], ("chunk.json", Mod("doors", at,
            $$"""{ "type": "teleporter", "index": "doors:door", "position": {{V(door)}}, "radius": 3, "arrival": "aidyn:mapobject/0/P17/162", "label": "ModDoor" }""")));
        var set = PluginSet.Load([Data.Dir, a, b]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var chunk = set.Get<ChunkRecord>(I08);
        Assert.Equal(473, chunk.Objects.Count);
        var base_ = Data.Set.Get<ChunkRecord>(I08);
        // The base's objects are found where they were.
        Assert.All(base_.Objects, o => Assert.Equal(o.Cells, chunk.Object(o.Index)!.Cells));

        var play = NewGame(set);
        var map = Load(play, chunk);
        // Read, their positions follow the base's 470, by load order then name: chests:chest, chests:talk, doors:door.
        Assert.Equal(470, play.Use.Reach(map, at, Vector2.UnitX, PlayerRadius)?.Index);
        Assert.Equal(472, play.Use.Reach(map, door + new Vector3(1, 0, 0), -Vector2.UnitX, PlayerRadius)?.Index);
        // Out of their reach, neither is.
        Assert.Null(play.Use.Reach(map, door + new Vector3(10, 0, 10), Vector2.UnitX, PlayerRadius));
        // Walking into the script object starts it, from whatever cell it's in.
        play.Use.Touch(map, talk + new Vector3(0.5f, 0, 0));
        Assert.Equal(471, Assert.Single(play.Host.Scripts).Index);
        Assert.True(play.Use.Touches(map, talk, chunk.Object(471)!));
        Assert.True(chunk.Lists(chunk.Object(471)!));
    }

    [Fact]
    public void AModsObjectThatSaysItsCellsIsFoundOnlyThere()
    {
        var at = QuietSpot();
        var grid = Data.Set.Get<ChunkRecord>(I08).Grid!;
        using var temp = new TempPlugins();
        var other = grid.CellAt(at) == 0 ? 1 : 0;
        var mod = temp.Add("listed", ["aidyn"], ("chunk.json", Mod("listed", at,
            $$"""{ "type": "container", "index": "listed:here", "position": {{V(at)}}, "radius": 10, "kind": "aidyn:containerkind/0", "gold": 5, "reach": 2, "cells": [{{other}}] }""",
            $$"""{ "type": "container", "index": "listed:nowhere", "position": {{V(at)}}, "radius": 10, "kind": "aidyn:containerkind/0", "gold": 5, "reach": 2, "unlisted": true }""")));
        var set = PluginSet.Load([Data.Dir, mod]);
        Assert.Empty(set.Validate(unread: false).Problems);
        var play = NewGame(set);
        var map = Load(play, set.Get<ChunkRecord>(I08));
        Assert.Null(play.Use.Reach(map, at, Vector2.UnitX, PlayerRadius));
    }

    private sealed class Host : IMapObjectHost
    {
        public List<ScriptObject> Scripts { get; } = [];

        public void Teleport(LoadedMap from, TeleporterObject teleporter) { }

        public void OpenLoot(ItemPile loot, int gold) { }

        public void StartScript(LoadedMap map, ScriptObject dialogue) => Scripts.Add(dialogue);

        public void Animate(LoadedMap map, SceneObject actor, int request) { }

        public void Changed(LoadedMap map, SceneObject scene) { }

        public void Sound(HBHT.Core.Audio.OneShot sound) { }
    }

    private sealed record Play(GameState Game, Host Host, MapObjectUse Use);

    private static Play NewGame(PluginSet set)
    {
        var game = GameState.NewGame(set);
        var host = new Host();
        return new Play(game, host, new MapObjectUse(game, MenuText.From(set), host));
    }

    private static LoadedMap Load(Play play, ChunkRecord map) =>
        LoadedMap.Activate(map, Worlds.Chunk(), play.Game.Flags, play.Game.Memory, Kinds.Container, play.Game.Party, new Lcg());
}
