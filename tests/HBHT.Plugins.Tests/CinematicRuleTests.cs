using System.Text.Json;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>A shot's music and whether the last one's goes on (docs/systems/cinematics.md#music-across-cuts), as records, problems and the form have them.</summary>
public sealed class CinematicRuleTests : IDisposable
{
    private static readonly RecordId Film = RecordId.Parse("mymod:cinematic/film"), Tune = RecordId.Hex(RecordTypes.Sequence, 1);

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string Shot(string more) =>
        $$"""{ "scene": "aidyn:scene/0x0100", "animation": "aidyn:animation/0x0101", "length": 100, "near": 0.1, "far": 35{{more}} }""";

    private const string Music = ", \"music\": \"aidyn:sequence/0x0001\"", GoesOn = ", \"musicGoesOn\": true";

    /// <summary>The game and a mod with a cinematic of these shots, by their folders.</summary>
    private string[] Mod(params string[] shots) =>
    [
        _temp.Add("aidyn", null, ("base.json", """[{ "id": "aidyn:flag/3" }]""")),
        _temp.Mod("mymod", $$"""[{ "id": "mymod:cinematic/film", "done": "aidyn:flag/3", "shots": [{{string.Join(", ", shots)}}] }]"""),
    ];

    /// <summary>The problems with whether music goes on, without those of the assets these tests have none of.</summary>
    private static List<(string Path, string Message)> Problems(PluginSet set) =>
        [.. set.Validate().Problems.Where(p => p.Record == Film && p.Path.EndsWith("musicGoesOn", StringComparison.Ordinal)).Select(p => (p.Path, p.Message))];

    private PluginSet Load(params string[] shots) => PluginSet.LoadWithProblems(Mod(shots));

    [Fact]
    public void MusicMayStartGoOnOrBeAbsent()
    {
        var set = Load(Shot(Music), Shot(GoesOn), Shot(GoesOn), Shot(""), Shot(GoesOn));
        Assert.Empty(Problems(set));
        var shots = set.Get<CinematicRecord>(Film).Shots;
        Assert.Equal([(Tune, false), (null, true), (null, true), (null, false), (null, true)], shots.Select(s => (s.Music, s.MusicGoesOn)));
    }

    [Fact]
    public void MusicCantGoOnIntoTheFirstShot() =>
        Assert.Equal([("shots[0].musicGoesOn", "The first shot has none before it whose music could go on.")], Problems(Load(Shot(GoesOn), Shot(""))));

    [Fact]
    public void AShotCantBothStartMusicAndHaveTheLastGoOn() =>
        Assert.Equal([("shots[1].musicGoesOn", "A shot starts music of its own or has the last shot's go on, not both.")], Problems(Load(Shot(Music), Shot(Music + GoesOn))));

    [Fact]
    public void AShotWithMusicIsWrittenAsItWas()
    {
        var shot = new CinematicShot(RecordId.Hex(RecordTypes.Scene, 0x100), RecordId.Hex(RecordTypes.Animation, 0x101), 100, Tune, 0.1f, 35, [], []);
        var json = JsonSerializer.SerializeToNode(shot, PluginJson.Options)!.AsObject();

        Assert.Equal("aidyn:sequence/0x0001", (string?)json["music"]);
        Assert.False(json.ContainsKey("musicGoesOn"));
        Assert.False(JsonSerializer.SerializeToNode(shot with { Music = null }, PluginJson.Options)!.AsObject().ContainsKey("music"));
    }

    [Fact]
    public void TheFormTakesTheMusicAwayAndHasTheLastGoOn()
    {
        Mod(Shot(Music), Shot(Music));
        var session = ModSession.Open(_temp.Root, "mymod");
        var form = new RecordForm(session, Film);
        form.Set(Field("shots[1].music"), null);
        form.Write(Field("shots[1].musicGoesOn"), "true");

        var shot = session.Plugins.Get<CinematicRecord>(Film).Shots[1];
        Assert.Equal((null, true), (shot.Music, shot.MusicGoesOn));
        Assert.Equal("Music goes on", FieldWords.Label("musicGoesOn"));

        FieldPath Field(string path) => FieldPath.Find(path, form.Json!, form.Type.Type);
    }
}
