using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>A composed shot written out for Blender and its camera's move brought back (docs/systems/cinematics.md#a-move-from-blender), over NA 1.0's import.</summary>
public sealed class ShotMoveTests(Na10Import fixture)
{
    private static readonly RecordId Hut = RecordId.Parse("aidyn:chunk/6/E03"), Shot = RecordId.Parse("cam:shot/hut"), Crane = RecordId.Parse("cam:cameramove/crane");

    private const int Last = 240;

    /// <summary>A shot in the hut of a guard who walks and then talks, with the party's leader and a companion there may be, and a camera with a cut, a lean and a lens.</summary>
    private ModSession Session()
    {
        var s = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("cam", "Cam", "1.0.0", ["aidyn"]));
        s.Create(Shot);
        s.SetJson(Shot, $$"""
            { "id": "{{Shot}}", "place": { "chunk": "{{Hut}}" },
              "cast": [
                { "key": "guard", "entity": "aidyn:entity/0x0206", "path": [ { "tick": 0, "position": [4.6, 0, 8] }, { "tick": 120, "position": [4.4, 0, 6.2] } ], "cues": [ { "tick": 140, "request": "aidyn:request/4", "mode": "Repeated" } ] },
                { "key": "leader", "entity": "hbht:who/leader", "path": [ { "tick": 0, "position": [3.2, 0, 4.8], "facing": [0, 0, 1] } ] },
                { "key": "friend", "entity": "hbht:who/companion/1", "path": [ { "tick": 0, "position": [5, 0, 4] } ] } ],
              "camera": { "path": [ { "tick": 1, "position": [2, 2, 2], "aimAt": "guard" }, { "tick": 150, "position": [6, 1.2, 4], "fov": 25, "roll": 12 }, { "tick": 200, "position": [3, 1, 9], "aim": [4, 1, 6], "cut": true } ] } }
            """);
        return s;
    }

    private static ShotPlay Play(ModSession s) => s.Plugins.Get<ShotRecord>(Shot) is var record ? new ShotPlay(s.Plugins, new ShotStage(s.Plugins, GameState.NewGame(s.Plugins).Save(), record), record) : null!;

    private static byte[] Out(ModSession s, int last = Last) => ShotOut.Write(s.Plugins, Play(s), last, key => key);

    /// <summary>Its camera, brought back with nothing done to it, is on every tick where the keys had it, cut and all, whatever they were.</summary>
    [Fact]
    public void WhatsWrittenOutComesBackAsItWas()
    {
        var s = Session();
        var by = Play(s);
        var was = Enumerable.Range(1, Last).Select(by.ViewAt).ToList();
        var read = CameraMoveReader.Read(Out(s));
        Assert.Equal(Shot, read.Shot);
        new ShotEdits(s, Shot).Bring(Crane, read, Last);
        var play = Play(s);
        Assert.Equal((1, Last), (play.MoveStart, play.Move!.Length));
        foreach (var tick in Enumerable.Range(1, Last))
        {
            Assert.True(ShotSight.IsLike(was[tick - 1], play.ViewAt(tick)), $"{tick}: {was[tick - 1]} was seen, and {play.ViewAt(tick)} is");
            Assert.Equal(tick == 200, play.CutsAt(tick));
        }
        Assert.True(s.CheckRest().Report.IsClean, s.CheckRest().Report.Describe());
    }

    /// <summary>Any tick gone straight to, in any order, is what playing to it shows; before the move it waits, and after it it rests; and the cast do what they did.</summary>
    [Theory]
    [InlineData(1, 240)]
    [InlineData(61, 80)]
    [InlineData(-40, 120)]
    [InlineData(200, 240)]
    public void AnyTickIsWhatPlayingToItShows(int start, int length)
    {
        var s = Session();
        var still = Play(s);
        var edits = new ShotEdits(s, Shot);
        edits.Bring(Crane, new ReadMove(CameraMove.Write(1, [.. Enumerable.Range(0, length).Select(i => new CameraSample(new Vector3(0.01f * i, 2, 5), Quaternion.CreateFromYawPitchRoll(0.01f * i, -0.3f, 0.002f * i), 40 + 0.05f * i))]), Shot, ""), Last);
        edits.StartMove(start);
        var played = Play(s);
        var seen = Enumerable.Range(0, Last + 1).Select(t => played.ViewAt(t)).ToList();
        foreach (var tick in Enumerable.Range(0, Last + 1).OrderBy(t => t * 7919 % 241))
        {
            var fresh = tick % 40 == 0 ? Play(s) : played;
            Assert.Equal(seen[tick], fresh.ViewAt(tick));
            var at = Math.Clamp(tick - start, 0, length - 1);
            Assert.True(Vector3.Distance(new Vector3(0.01f * at, 2, 5) + played.Stage.Origin, seen[tick].Eye) < 1e-3f, $"{tick}");
            Assert.Equal(40 + 0.05f * at, seen[tick].Fov, 0.001f);
            Assert.Equal(still.Cast[0].At(tick), played.Cast[0].At(tick));
        }
    }

    /// <summary>The place is under the shot's name, with everyone who's there where they are and moving, and the file is never taken for a model.</summary>
    [Fact]
    public void ItHasThePlaceAndThePeople()
    {
        var s = Session();
        var glb = Out(s);
        var file = new BlenderFile(glb);
        Assert.Equal(Shot.ToString(), (string?)file.Nodes[(int)file.Json["scenes"]![0]!["nodes"]![0]!]!["name"]);
        JsonNode[] Under(string name) => [.. file.Node(name)["children"]!.AsArray().Select(c => file.Nodes[(int)c!]!)];
        Assert.Equal(["guard", "leader"], Under("cast").Select(n => (string)n["name"]!));
        Assert.NotEmpty(Under("place"));
        Assert.All(file.Json["meshes"]!.AsArray(), m => Assert.StartsWith(ShotModel.Mesh, (string?)m!["name"], StringComparison.Ordinal));
        // The guard goes as far as he walks.
        Near(new(4.6f, 0, 8), At("guard", 0));
        Near(new(4.4f, 0, 6.2f), At("guard", Last - 1));
        Assert.True(CameraMoveReader.IsOfShot(glb));

        // Written out again once it goes by a move, that's the move it has.
        new ShotEdits(s, Shot).Bring(Crane, new ReadMove(CameraMove.Write(1, [new CameraSample(new Vector3(1, 2, 3), Quaternion.Identity, 50)]), Shot, ""), Last);
        Near(new(1, 2, 3), CameraMove.Read(CameraMoveReader.Read(Out(s)).File).At(77).Place);

        static void Near(Vector3 a, Vector3 b) => Assert.True(Vector3.Distance(a, b) < 0.02f, $"{a} and {b}");

        Vector3 At(string who, int sample)
        {
            using var read = GlbReader.Parse(glb);
            var animation = read.Root.GetProperty("animations")[0];
            var node = file.Nodes.IndexOf(file.Node(who));
            var channel = animation.GetProperty("channels").EnumerateArray().First(c => c.GetProperty("target").TryGetProperty("node", out var n) && n.GetInt32() == node && c.GetProperty("target").GetProperty("path").GetString() == "translation");
            var values = read.Floats(animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()].GetProperty("output").GetInt32());
            return new(values[3 * sample], values[3 * sample + 1], values[3 * sample + 2]);
        }
    }
}
