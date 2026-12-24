using System.Numerics;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A composed shot's camera's shakes (docs/systems/cinematics.md#a-camera-that-shakes): how far they turn it on each tick, and what's done to them on the timeline. What's seen of one, and what isn't, is in Rom.Tests.</summary>
public sealed class ShotShakeTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Pier = RecordId.Parse("aidyn:shot/7");

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [ { "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0002", "length": 101, "near": 0.1, "far": 30 }, { "shot": "aidyn:shot/7", "length": 303 } ] },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "scene": "aidyn:scene/0x0001" },
            "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aim": [0, 0, 0] } ], "shakes": [ { "tick": 50, "length": 100, "strength": 2 }, { "tick": 200, "length": 60, "strength": 4, "speed": 0.5 } ] } }
        ]
        """;

    public ShotShakeTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    // ---- How far it turns -----------------------------------------------------------------------------------------------------

    /// <summary>It's none on the ticks beside it, most of it is in its middle, it comes in quicker than it dies away, and it never turns further than its strength.</summary>
    [Theory]
    [InlineData(90, 2.5f, 4f)]
    [InlineData(450, 4f, 0.2f)]
    [InlineData(600, 0.6f, 0.4f)]
    [InlineData(1, 3f, 2f)]
    public void ItComesInAndDiesAway(int length, float strength, float speed)
    {
        var shake = new ShotShake(10, length, strength, speed);
        var share = Enumerable.Range(10, length).Select(t => ShotShaking.ShareAt(shake, t)).ToList();
        Assert.Equal([0, 0], new[] { 9, 10 + length }.Select(t => ShotShaking.ShareAt(shake, t)));
        Assert.All(share, s => Assert.InRange(s, float.Epsilon, 1));
        var (comes, goes) = ShotShaking.Ends(length);
        Assert.True(goes >= comes);
        Assert.Equal(share[..comes].Order(), share[..comes]);
        Assert.Equal(share[^goes..].OrderDescending(), share[^goes..]);

        var turns = Enumerable.Range(0, length + 20).Select(t => ShotShaking.At([shake], t)).ToList();
        Assert.All(turns[..10].Concat(turns[(10 + length)..]), t => Assert.Equal(Vector3.Zero, t));
        // The way it looks, and how far it leans.
        Assert.All(turns, t => Assert.InRange(new Vector2(t.X, t.Y).Length(), 0, strength));
        Assert.All(turns, t => Assert.InRange(Math.Abs(t.Z), 0, strength / 2));
        if (length > 60)
            Assert.True(turns.Max(t => new Vector2(t.X, t.Y).Length()) > strength * 0.6f);
    }

    /// <summary>It goes from side to side about as often as it says, and between two ticks never jumps.</summary>
    [Theory]
    [InlineData(0.2f)]
    [InlineData(2f)]
    [InlineData(4f)]
    public void ItSwingsAndDoesntJump(float speed)
    {
        var shake = new ShotShake(1, 1200, 10, speed);
        var up = Enumerable.Range(1, 1200).Select(t => ShotShaking.At([shake], t).X).ToList();
        // Over once each way for a swing there and back. The tremble may take it over the middle a few times more.
        var crossings = up.Zip(up.Skip(1)).Count(p => p.First * p.Second < 0);
        Assert.InRange(crossings, 20 * speed * 2 * 0.8f, 20 * speed * 2 * 1.6f + 2);
        Assert.All(up.Zip(up.Skip(1)), p => Assert.InRange(Math.Abs(p.First - p.Second), 0, 10 * speed * 0.12f + 0.4f));
    }

    /// <summary>The same numbers always, on any machine: a change to them changes every mod's shakes.</summary>
    [Fact]
    public void ItsTheSameEverywhere()
    {
        var shake = new ShotShake(0, 120, 3, 2);
        Assert.Equal(Enumerable.Range(0, 120).Select(t => ShotShaking.At([shake], t)), Enumerable.Range(0, 120).Reverse().Select(t => ShotShaking.At([shake], t)).Reverse());
        // Put elsewhere it's the same shake.
        Assert.Equal(ShotShaking.At([shake], 47), ShotShaking.At([shake with { Tick = 500 }], 547));
        var at = ShotShaking.At([shake], 47);
        Assert.Equal((KnownX, KnownY, KnownZ), (MathF.Round(at.X, 3), MathF.Round(at.Y, 3), MathF.Round(at.Z, 3)));
        // Two at once add up.
        Assert.Equal(at * 2, ShotShaking.At([shake, shake], 47));
        Assert.Equal(Vector3.Zero, ShotShaking.At(null, 5));
    }

    private const float KnownX = -1.854f, KnownY = -1.165f, KnownZ = 0.76f;

    // ---- On the timeline -----------------------------------------------------------------------------------------------------------

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static string Says(ModSession s) => string.Join(' ', (s.Plugins.Get<ShotRecord>(Pier).Camera.Shakes ?? []).OrderBy(x => x.Tick).Select(x => $"{x.Tick}+{x.Length}:{x.Strength}{(x.Speed is { } speed ? $"x{speed}" : "")}"));

    private static void IsOneStep(ModSession s, string then, Action<ShotEdits> edit)
    {
        var (was, steps) = (s.Plugins.GetJson(Pier)!.ToJsonString(), 0);
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit(new ShotEdits(s, Pier));
        s.Changed -= Count;
        Assert.Equal((1, then), (steps, Says(s)));
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(Pier)!.ToJsonString());
    }

    [Fact]
    public void EachEditIsOneStep()
    {
        var s = Session();
        Assert.Equal("50+100:2 200+60:4x0.5", Says(s));
        IsOneStep(s, "-29+450:0.6x0.4 50+100:2 200+60:4x0.5", e => Assert.Equal(-29, e.AddShake(new ShotShake(-29, 450, 0.6f, 0.4f))));
        IsOneStep(s, "50+100:2 51+90:1 200+60:4x0.5", e => Assert.Equal(51, e.AddShake(new ShotShake(50, 90, 1))));
        IsOneStep(s, "200+60:4x0.5 210+30:2", e => e.TimeShake(50, 210, 30));
        IsOneStep(s, "50+100:4x0.2 200+60:4x0.5", e => e.SetShake(50, 4, 0.2f));
        IsOneStep(s, "50+100:2 200+60:4", e => e.SetShake(200, 4, null));
        IsOneStep(s, "50+100:2.3 200+60:4x0.5", e => e.StepShake(50, 1));
        IsOneStep(s, "50+100:1.7 200+60:4x0.5", e => e.StepShake(50, -1));
        IsOneStep(s, "50+100:2 120+100:2 200+60:4x0.5", e => e.CopyShake(50, 120));
        IsOneStep(s, "200+60:4x0.5", e => e.RemoveShake(50));
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).TimeShake(50, 200, 10));
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).RemoveShake(51));

        new ShotEdits(s, Pier).RemoveShake(50);
        new ShotEdits(s, Pier).RemoveShake(200);
        Assert.False(s.Plugins.GetJson(Pier)!["camera"]!.AsObject().ContainsKey("shakes"));
        Assert.Equal(1, new ShotEdits(s, Pier).AddShake(new ShotShake(1, 30, 1)));
    }

    /// <summary>Weaker and weaker comes to the weakest, and each step on the way is one.</summary>
    [Fact]
    public void AStepIsAlwaysOne()
    {
        var s = Session();
        float Strength() => s.Plugins.Get<ShotRecord>(Pier).Camera.Shakes![0].Strength;
        for (var (was, i) = (Strength(), 0); i < 60 && was > 0.1f; (was, i) = (Strength(), i + 1))
        {
            new ShotEdits(s, Pier).StepShake(50, -1);
            Assert.True(Strength() < was);
        }
        Assert.Equal(0.1f, Strength());
        for (var (was, i) = (Strength(), 0); i < 90 && was < 30; (was, i) = (Strength(), i + 1))
        {
            new ShotEdits(s, Pier).StepShake(50, 1);
            Assert.True(Strength() > was);
        }
        Assert.Equal(30, Strength());
    }

    /// <summary>A view that's set again leaves them be.</summary>
    [Fact]
    public void SettingTheCameraKeepsThem()
    {
        var camera = Session().Plugins.Get<ShotRecord>(Pier).Camera;
        Assert.Same(camera.Shakes, new ShotKeyPlan(20, null, Vector3.One, null, null, null, null, false, default).Of(camera).Shakes);
    }

    private static CinematicLanes Lanes(ModSession s)
    {
        var timeline = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(Reel), "Brian");
        var lanes = new CinematicLanes();
        lanes.SetWidth(1200);
        lanes.Show(timeline, new ShotKeys(s.Plugins.Get<ShotRecord>(Pier), 1, timeline.Shots[1].Drawn, _ => true));
        return lanes;
    }

    [Fact]
    public void ItsBarIsMovedAndStretched()
    {
        var s = Session();
        new ShotEdits(s, Pier).AddShake(new ShotShake(-29, 60, 1));
        new ShotEdits(s, Pier).AddShake(new ShotShake(400, 60, 1));
        var lanes = Lanes(s);
        // The first shot has 98 pictures, and the tick after them.
        CinematicBar Bar(int tick) => lanes.BarOf(new CinematicPick(CinematicLane.Shakes, 1, tick))!.Value;
        Assert.Equal((99 + 49, 99 + 149), (Bar(50).First, Bar(50).End));
        Assert.Equal((99, 99 + 30), (Bar(-29).First, Bar(-29).End));
        Assert.Equal([CinematicFault.None, CinematicFault.Never], new[] { -29, 400 }.Select(t => Bar(t).Fault));

        var (x, y, width, height) = lanes.PlaceOf(Bar(50));
        Assert.Equal([CinematicPart.Start, CinematicPart.Body, CinematicPart.End], new[] { 0.005f, 0.5f, 0.995f }.Select(at => lanes.At(x + width * at, y + height / 2).Part));

        (int, int) Dragged(int tick, CinematicPart part, int by)
        {
            var drag = new CinematicDrag(lanes, new CinematicHit(CinematicLane.Shakes, part, Bar(tick), 0), lanes.X(300), 0);
            drag.To(lanes, lanes.X(300 + by), false);
            Assert.Equal(by != 0, drag.IsChange);
            return (drag.KeyTick, drag.Length);
        }
        Assert.Equal((70, 100), Dragged(50, CinematicPart.Body, 20));
        Assert.Equal((-49, 100), Dragged(50, CinematicPart.Body, -99));
        Assert.Equal((-98, 100), Dragged(50, CinematicPart.Body, -290));
        Assert.Equal((300, 100), Dragged(50, CinematicPart.Body, 290));
        // Another begins there.
        Assert.Equal((199, 100), Dragged(50, CinematicPart.Body, 150));
        Assert.Equal((60, 90), Dragged(50, CinematicPart.Start, 10));
        Assert.Equal((149, 1), Dragged(50, CinematicPart.Start, 290));
        Assert.Equal((50, 130), Dragged(50, CinematicPart.End, 30));
        Assert.Equal((50, 1), Dragged(50, CinematicPart.End, -290));
        // One that's begun before the shot is over no sooner than its first picture.
        Assert.Equal((-29, 31), Dragged(-29, CinematicPart.End, -200));
        Assert.Equal((-19, 60), Dragged(-29, CinematicPart.Body, 10));
        Assert.Equal((50, 100), Dragged(50, CinematicPart.Body, 0));
    }
}
