using System.Numerics;
using System.Text.RegularExpressions;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// docs/modding.md's woman at the well, as it has her, played over NA 1.0's import in Gwernia's village (docs/systems/wanderers.md#errands), with a bucket and a filling of it made here. She goes up, fills
/// it and comes down, whatever the player does.
/// </summary>
public sealed partial class ErrandPlayTests : IDisposable
{
    private const int FillTicks = 61;

    private static readonly RecordId Bucket = RecordId.Parse("village_life:scene/bucket"), Full = RecordId.Parse("village_life:scene/full_bucket");

    private readonly TempPlugins _temp = new();
    private readonly PluginSet _set;

    public ErrandPlayTests(Na10Import fixture)
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("### A woman at the well", StringComparison.Ordinal);
        var blocks = JsonBlock().Matches(guide[from..guide.IndexOf("\n### ", from + 5, StringComparison.Ordinal)]).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(3, blocks.Count);
        var mod = _temp.Add("village_life", ["aidyn"], ("goodwife.json", blocks[0]), ("m07.json", blocks[1]), ("evening.json", blocks[2]));
        Put("scene", "bucket", TestArt.Hut());
        Put("scene", "full_bucket", TestArt.Hut());
        // One arm out and back, in a second: what matters here is only how long it takes.
        var plugins = fixture.Data.Set;
        var file = new BlenderFile(AnimatedModel.Write(plugins, RecordId.Parse("aidyn:actor/0x279C"), _ => "")).Without();
        file.Animate("Fill", [("transform 8", "rotation", [0, 0.5f, 1], [0, 0, -0.6f, 0.8f, 0, 0, 0, 1, 0, 0, -0.6f, 0.8f])]);
        Put("animation", "fill", AnimationReader.Read(file.Save(), null, s => SceneJoints.For(plugins, s)).Clip);
        _set = PluginSet.Load([fixture.Data.Dir, mod]);

        void Put(string type, string name, byte[] bytes)
        {
            var path = Path.Combine(mod, "assets", "village_life", type, name + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }
    }

    public void Dispose() => _temp.Dispose();

    [GeneratedRegex(@"```json\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex JsonBlock();

    private sealed class Host(PluginSet plugins) : NullTrekHost
    {
        private readonly Dictionary<Wanderer, ActorMotion> _motions = [];

        public ActorMotion Of(Wanderer wanderer) => _motions.TryGetValue(wanderer, out var motion) ? motion
            : _motions[wanderer] = ActorMotion.AsDrawn(plugins, plugins.Get<ActorRecord>(wanderer.Look.Actor), new Lcg(), wanderer.Pose)!;

        public override IRootMotion Motion(Wanderer wanderer) => Of(wanderer);
    }

    private Host _host = null!;
    private Wanderer _woman = null!;

    /// <summary>Trek in the village with the player out of her way, near enough that she goes about her round.</summary>
    private TrekLoop Start()
    {
        var game = GameState.NewGame(_set);
        var mapSet = _set.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, 0));
        var streamer = new ChunkStreamer(_set, game, new CollisionWorld(), mapSet, new VisibleWorld());
        var start = GameStart.OfNewGame(_set) with { Set = mapSet, Chunk = "M07", Local = new Vector3(58, -24, 37) };
        var trek = GameSession.Start(game, _host = new Host(_set), new ZoneEngine(game, streamer), start).Trek;
        trek.Peaceful = true;
        _woman = trek.Wanderers.All.Single(w => w.Party.Entity.Key == "goodwife");
        return trek;
    }

    /// <summary>Plays on until something is so, and says how many ticks that took.</summary>
    private int Until(TrekLoop trek, Func<bool> done, int most = 6000)
    {
        for (var tick = 0; tick < most; tick++)
        {
            if (done())
                return tick;
            trek.Tick(() => new PlayerInput(Vector2.Zero));
        }
        Assert.Fail($"It never came to that: she's at {_woman.Body.Sphere.Position - _woman.Map.Origin} with {_woman.Held}, going to {ChunkRecord.KeyOf(_woman.Map.Record.ObjectId(_woman.Node!))}.");
        return most;
    }

    private bool IsBy(float x, float z) => Vector2.Distance(new Vector2(_woman.Body.Sphere.Position.X - _woman.Map.Origin.X, _woman.Body.Sphere.Position.Z - _woman.Map.Origin.Z), new Vector2(x, z)) < 1.5f;

    private bool IsFilling => _host.Of(_woman).StateLength == FillTicks;

    [Fact]
    public void TheGuidesWomanGoesUpToTheWellFillsHerBucketAndComesDown()
    {
        var report = _set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        var trek = Start();
        // She's there with it in her hand from the first.
        Assert.Equal(Bucket, _woman.Held);
        for (var round = 0; round < 2; round++)
        {
            Until(trek, () =>
            {
                Assert.Equal(Bucket, _woman.Held);
                return IsFilling;
            });
            Assert.True(IsBy(72.3f, 46.6f));
            Assert.True(Vector2.Dot(_woman.Body.Heading, Vector2.Normalize(new Vector2(74 - 72.3f, 48.5f - 46.6f))) > 0.9f);
            Assert.InRange(Until(trek, () => _woman.Held == Full), FillTicks - 2, FillTicks + 2);
            Until(trek, () =>
            {
                Assert.True(_woman.Held == Full || IsBy(44, 45));
                return _woman.Held is null;
            });
            // With empty hands at her door for the four seconds its errand waits.
            Assert.InRange(Until(trek, () => _woman.Held == Bucket), 238, 243);
        }
    }

    [Fact]
    public void TalkedToAsSheFillsItSheAnswersAndFillsItAgain()
    {
        var trek = Start();
        Until(trek, () => IsFilling);
        Until(trek, () => _host.Of(_woman).Frame == 20);
        ((IMapObjectHost)trek).Talk(_woman.Map, _woman.Party);
        Assert.StartsWith("Up the hill", trek.Conversation?.Runner.Page?.Line.Text, StringComparison.Ordinal);
        for (var tick = 0; tick < 300; tick++)
            trek.Tick(() => new PlayerInput(Vector2.Zero));
        Assert.Equal((Bucket, false), (_woman.Held, IsFilling));
        trek.Press(MenuAction.Accept);
        Until(trek, () => trek.Conversation is null, 10);
        Until(trek, () => IsFilling, 200);
        Assert.Equal(Bucket, _woman.Held);
        Assert.InRange(Until(trek, () => _woman.Held == Full), FillTicks - 2, FillTicks + 2);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(17, false)]
    [InlineData(18, true)]
    [InlineData(23, true)]
    public void TheGuidesEveningIsFromSixToSix(int hour, bool isSet)
    {
        var game = GameState.NewGame(_set);
        game.Clock.SetTimeOfDay(hour + 0.5f);
        Assert.Equal(isSet, game.Flags.Get(RecordId.Parse("village_life:flag/evening")));
    }
}
