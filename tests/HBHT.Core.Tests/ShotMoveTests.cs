using System.Numerics;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A composed shot whose camera goes by a move from Blender, on the timeline (docs/systems/editor.md#a-move-from-blender): bringing one in and a newer one after it, its bar, moving it, and going back to keys.</summary>
public sealed class ShotMoveTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Pier = RecordId.Parse("aidyn:shot/7"), Bare = RecordId.Parse("aidyn:shot/8"), Crane = RecordId.Parse("mm:cameramove/crane");

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [ { "shot": "aidyn:shot/7", "length": 303 }, { "shot": "aidyn:shot/8", "length": 103 } ] },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "scene": "aidyn:scene/0x0001" }, "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aim": [0, 1, 0] }, { "tick": 60, "position": [4, 2, 9] } ] } },
          { "id": "aidyn:shot/8", "label": "Bare", "place": { "scene": "aidyn:scene/0x0001" }, "camera": { "path": [ { "tick": 1, "fov": 30 } ] } }
        ]
        """;

    public ShotMoveTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    /// <summary>A move along a line, looking the way it goes, leaning and closing in.</summary>
    private static ReadMove Line(int begins, int length, float speed = 0.1f) => new(CameraMove.Write(begins, [.. Enumerable.Range(0, length).Select(i =>
        new CameraSample(new Vector3(0, 2, -speed * i), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.001f * i), 60 - 0.1f * i))]), null, "It's a line.");

    private static ShotCamera Camera(ModSession s, RecordId? shot = null) => s.Plugins.Get<ShotRecord>(shot ?? Pier).Camera;

    private static CinematicLanes Lanes(ModSession s, int at = 0)
    {
        var timeline = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(Reel), "Brian");
        var shot = s.Plugins.Get<ShotRecord>(timeline.Cinematic.Shots[at].Shot!.Value);
        var lanes = new CinematicLanes();
        lanes.SetWidth(1000);
        lanes.Show(timeline, new ShotKeys(shot, at, timeline.Shots[at].Drawn, _ => true, shot.Camera.Move is { } move ? CameraMove.For(s.Plugins, move) : null));
        return lanes;
    }

    private static readonly CinematicPick Bar = CinematicPick.MoveOf(0);

    [Fact]
    public void BringingOneInIsOneStepWithItsFile()
    {
        var s = Session();
        var was = s.Plugins.GetJson(Pier)!.ToJsonString();
        var says = new ShotEdits(s, Pier).Bring(Crane, Line(1, 300), 300);
        Assert.Equal(["It's a line.", "The camera's 2 keys are kept, and gone by again once the move is taken out."], says);
        Assert.Equal((Crane, null, 2), (Camera(s).Move, Camera(s).MoveStart, Camera(s).Path.Count));
        Assert.Equal(300, CameraMove.For(s.Plugins, Crane)!.Length);
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(Pier)!.ToJsonString());
        Assert.Null(CameraMove.For(s.Plugins, Crane));
        s.Redo();
        Assert.Equal(300, CameraMove.For(s.Plugins, Crane)!.Length);
    }

    /// <summary>A newer file under the same name is what the shot goes by at once, begun where the older one was put, and undoing it has the older one again.</summary>
    [Fact]
    public void ANewerOneTakesItsPlace()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        edits.Bring(Crane, Line(1, 100), 300);
        edits.StartMove(41);
        Assert.Equal(["It's a line.", "The camera waits where it begins for 0.67 s, and the camera stays where it ends for the last 2.67 s."], edits.Bring(Crane, Line(7, 100, 0.5f), 300));
        Assert.Equal((41, 7), (Camera(s).MoveStart, CameraMove.For(s.Plugins, Crane)!.Begins));
        Assert.Equal(-0.5f, CameraMove.For(s.Plugins, Crane)!.At(1).Place.Z);
        s.Undo();
        Assert.Equal(-0.1f, CameraMove.For(s.Plugins, Crane)!.At(1).Place.Z);
        // Another one is another file, and begins when it says it does.
        Assert.Contains("It's in place of mm:cameramove/crane, which is still in the mod.", edits.Bring(RecordId.Parse("mm:cameramove/pan"), Line(1, 300), 300));
        Assert.Null(Camera(s).MoveStart);
        Assert.NotNull(CameraMove.For(s.Plugins, Crane));
        // One from the middle of a longer film begins with the shot.
        Assert.Contains(edits.Bring(Crane, Line(900, 300), 300), t => t.Contains("begins with the shot instead", StringComparison.Ordinal));
        Assert.Equal(1, Camera(s).MoveStart);
    }

    [Theory]
    [InlineData(1, 300, 300, null)]
    [InlineData(1, 302, 300, null)]
    [InlineData(1, 360, 300, "Its last 1.0 s aren't seen, as the shot is over.")]
    [InlineData(61, 120, 300, "The camera waits where it begins for 1.0 s, and the camera stays where it ends for the last 2.0 s.")]
    [InlineData(-59, 360, 300, "Its first 1.0 s aren't seen.")]
    [InlineData(1, 1, 300, "The camera stands still for the last 4.98 s.")]
    public void HowItGoesWithItsShotIsSaid(int start, int length, int last, string? says) => Assert.Equal(says, ShotEdits.Fits(start, length, last));

    [Fact]
    public void ItsLaneIsOneBarThatIsDraggedAndDrawnAsLongAsItLasts()
    {
        var s = Session();
        var edits = new ShotEdits(s, Pier);
        edits.Bring(Crane, Line(1, 100), 300);
        var lanes = Lanes(s);
        Assert.Empty(lanes.Camera!.Marks);
        Assert.Equal((Crane, 1, 100, 100), (lanes.Camera.Move!.Id, lanes.Camera.Move.Start, lanes.Camera.Move.Length, lanes.Camera.Move.End));
        var (x, y, width, height) = lanes.PlaceOf(lanes.BarOf(Bar)!.Value);
        Assert.Equal(100 * lanes.Zoom, width, lanes.Zoom * 1.5);
        Assert.Equal(Bar, lanes.At(x + width / 2, y + height / 2).Bar?.Pick);

        int Drag(int by)
        {
            var drag = new CinematicDrag(lanes, lanes.At(x + width / 2, y + height / 2, Bar), x + width / 2, 0);
            drag.To(lanes, x + width / 2 + (float)(by * lanes.Zoom), false);
            return drag.KeyTick;
        }

        Assert.Equal(51, Drag(50));
        // It may come in part-way, and always has something of it seen.
        Assert.Equal(-49, Drag(-50));
        Assert.InRange(Drag(-900), -99, -97);
        Assert.Equal(300, Drag(900));
        edits.StartMove(51);
        Assert.Equal(51, Lanes(s).Camera!.Move!.Start);
        s.Undo();
        Assert.Equal(1, Lanes(s).Camera!.Move!.Start);
    }

    [Fact]
    public void BackToKeysHasThoseThatWereThereOrMakesAFew()
    {
        var s = Session();
        var was = s.Plugins.GetJson(Pier)!.ToJsonString();
        var edits = new ShotEdits(s, Pier);
        edits.Bring(Crane, Line(1, 300), 300);
        Assert.Equal(0, edits.BackToKeys());
        Assert.Equal(was, s.Plugins.GetJson(Pier)!.ToJsonString());
        Assert.NotNull(CameraMove.For(s.Plugins, Crane));
        s.Undo();
        Assert.Equal(Crane, Camera(s).Move);

        // Where the keys there are don't say enough to go by, some are made, on the move's way.
        var bare = new ShotEdits(s, Bare);
        bare.Bring(Crane, Line(1, 101), 100);
        Assert.Equal(5, bare.BackToKeys());
        Assert.Equal([1, 26, 51, 76, 101], Camera(s, Bare).Path.Select(k => k.Tick).Order());
        var key = Camera(s, Bare).Path.Single(k => k.Tick == 51);
        Assert.Equal((new Vector3(0, 2, -5), 55f, true), (key.Position!.Value, key.Fov, key.Easing == ShotEasing.None));
        Assert.Equal(0.05f * 180 / MathF.PI, MathF.Abs(key.Roll ?? 0), 0.02f);
        s.Undo();
        Assert.Equal((Crane, 1), (Camera(s, Bare).Move, Camera(s, Bare).Path.Count));
        Assert.Throws<ModEditException>(() => new ShotEdits(Session(), Pier).BackToKeys());
    }
}
