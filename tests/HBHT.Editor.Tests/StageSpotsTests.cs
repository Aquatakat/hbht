using System.Numerics;
using HBHT.Editor;
using HBHT.Plugins;

namespace HBHT.Editor.Tests;

/// <summary>The spots that cut-scenes are tried at, kept beside a mod's tabs (<see cref="StageSpots"/>).</summary>
public class StageSpotsTests
{
    private static readonly RecordId Scene = RecordId.Parse("tale:script/meeting"), Chunk = RecordId.Parse("aidyn:chunk/0/I08");

    [Fact]
    public void ASpotIsThereAnotherDay()
    {
        using var temp = new TempPlugins();
        var file = Path.Combine(temp.Root, "editor", "tale-scenes.json");
        var spots = new StageSpots(file) { [Scene] = new StageSpot(Chunk, new Vector3(17, -20.7f, 77)) };
        Assert.True(spots[Scene]!.Value.IsFresh);
        // Then it's not what the author has just asked to see.
        Assert.Equal(new StageSpot(Chunk, new Vector3(17, -20.7f, 77), IsFresh: false), new StageSpots(file)[Scene]);
        new StageSpots(file)[Scene] = null;
        Assert.Null(new StageSpots(file)[Scene]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "tale:script/meeting": { "chunk": "nonsense", "at": [1, 2, 3] } }""")]
    [InlineData("""{ "tale:script/meeting": { "chunk": "aidyn:chunk/0/I08", "at": [1] } }""")]
    [InlineData("""{ "tale:script/meeting": { "chunk": "aidyn:chunk/0/I08" } }""")]
    [InlineData("""{ "tale:script/meeting": null }""")]
    public void AFileThatsNoGoodIsAsNone(string text)
    {
        using var temp = new TempPlugins();
        var file = Path.Combine(temp.Root, "tale-scenes.json");
        Directory.CreateDirectory(temp.Root);
        File.WriteAllText(file, text);
        var spots = new StageSpots(file);
        Assert.Null(spots[Scene]);
        spots[Scene] = new StageSpot(Chunk, Vector3.One);
        Assert.NotNull(new StageSpots(file)[Scene]);
    }

    [Fact]
    public void ASpotGoesOnWithWhatsRenamed()
    {
        using var temp = new TempPlugins();
        var file = Path.Combine(temp.Root, "tale-scenes.json");
        RecordId scene = RecordId.Parse("tale:script/parting"), chunk = RecordId.Parse("tale:chunk/isle"), rock = RecordId.Parse("tale:chunk/rock");
        var spots = new StageSpots(file) { [Scene] = new StageSpot(chunk, Vector3.One) };
        spots.Rename(id => id == Scene ? scene : id == chunk ? rock : null);
        Assert.Null(spots[Scene]);
        Assert.Equal(new StageSpot(rock, Vector3.One, IsFresh: false), new StageSpots(file)[scene]);
    }

    [Fact]
    public void WithNoFileItsForTheSession()
    {
        var spots = new StageSpots(null) { [Scene] = new StageSpot(Chunk, Vector3.One) };
        Assert.Equal(Chunk, spots[Scene]!.Value.Chunk);
    }
}
