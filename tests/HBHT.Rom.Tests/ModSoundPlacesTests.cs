using System.Numerics;
using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Calendar;
using HBHT.Core.Chunks;
using HBHT.Core.Controls;
using HBHT.Core.MapObjects;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// A mod's own horn in each place that names a sound, over NA 1.0's data (docs/systems/audio.md#where-a-mods-own-is-heard has the table of them): that what the game does there has the engine play it. Each is heard by its pitch, which nothing of
/// the game's has for so long.
/// </summary>
public sealed class ModSoundPlacesTests(Na10Import fixture) : IDisposable
{
    private const int Rate = 44100;
    private const double Pitch = 1111;

    private static readonly RecordId Horn = RecordId.Parse("horns:sequence/horn");

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>The base game with a mod of these records, and the horn, or with it in place of one of the game's own sequences.</summary>
    private PluginSet Load(string records, string at = "horns/sequence/horn")
    {
        var own = at.StartsWith("horns/", StringComparison.Ordinal) ? """{ "id": "horns:sequence/horn", "label": "Horn", "recording": { "volume": 2 } }""" : "";
        var mod = _temp.Mod("horns", $"[{string.Join(", ", new[] { own, records }.Where(r => r.Length > 0))}]");
        var file = Path.Combine(mod, "assets", $"{at}.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, TestSound.Wav(Rate, 1, Rate * 3, TestSound.Tone(Pitch, Rate, 0.9)));
        return PluginSet.Load([fixture.Data.Dir, mod]);
    }

    private static bool IsHeard(GameAudio audio)
    {
        var frames = new short[2 * Rate / 4];
        audio.Render(frames);
        audio.Render(frames);
        return TestSound.Strength([.. Enumerable.Range(0, frames.Length / 2).Select(i => (frames[i * 2] + frames[i * 2 + 1]) / 65536.0)], Pitch, Rate) > 0.01;
    }

    private static GameAudio Audio(PluginSet set) => new(new SoundBank(set), Rate);

    private sealed class Host : NullTrekHost, IPauseMenuHost
    {
        public List<OneShot> Sounds { get; } = [];

        void IPauseMenuHost.Cue(PauseMenuCue cue)
        {
            if (cue is MenuSoundCue sound)
                Sounds.Add(sound.Sound);
        }

        string? IPauseMenuHost.Save(string path) => null;
    }

    private static (GameSession Session, Host Host, GameAudio Audio) Start(PluginSet plugins, int mapSet = 0, string chunk = "I08", float x = 16, float z = 62)
    {
        var (game, host, set) = (GameState.NewGame(plugins), new Host(), plugins.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, mapSet)));
        var zone = new ZoneEngine(game, new ChunkStreamer(plugins, game, new CollisionWorld(), set, new VisibleWorld()));
        var session = GameSession.Start(game, host, zone, GameStart.OfNewGame(plugins) with { Set = set, Chunk = chunk, Local = new Vector3(x, 10, z) }, menuHost: host);
        return (session, host, session.Zone.Audio);
    }

    private static void Tick(GameSession session, int times = 3)
    {
        for (var i = 0; i < times; i++)
            session.Tick(SessionSettings.Original, () => new PlayerInput(Vector2.Zero), false, _ => null);
    }

    // ---- Music -------------------------------------------------------------------------------------------------------------------------

    /// <summary>A map set's, which a battle's arena is one of, and a chunk's own.</summary>
    [Theory]
    [InlineData("""{ "patch": "aidyn:mapset/11", "music": ["horns:sequence/horn"] }, { "patch": "aidyn:chunk/11/K01", "music": null }""", 11, "K01", 8.3f, 8.4f)]
    [InlineData("""{ "patch": "aidyn:chunk/0/I08", "music": "horns:sequence/horn" }""", 0, "I08", 16f, 62f)]
    [InlineData("""{ "patch": "aidyn:mapset/16", "music": ["horns:sequence/horn"] }""", 16, "K01", 8f, 8f)]
    public void AMapsAndABattlesMusic(string patch, int mapSet, string chunk, float x, float z)
    {
        var set = Load(patch);
        if (mapSet == 16)
            chunk = set.All<ChunkRecord>("chunk").First(c => c.Id.Key.StartsWith("16/", StringComparison.Ordinal) && c.Music is null).Id.Key[3..];
        var (session, _, audio) = Start(set, mapSet, chunk, x, z);
        Tick(session, 120);
        Assert.Equal(Horn, audio.MusicPlaying);
        Assert.True(IsHeard(audio));
        // It goes round, over its three seconds.
        audio.Render(new short[2 * Rate * 7]);
        Assert.True(IsHeard(audio));
    }

    [Fact]
    public void TheTitlesAndTheCredits()
    {
        var set = Load("""{ "patch": "aidyn:sounds/0", "titleMusic": "horns:sequence/horn", "creditsMusic": "horns:sequence/horn" }""");
        var (session, _, audio) = Start(set);
        session.OpenMenu();
        session.MenuClosed(PauseExit.Credits);
        Tick(session);
        Assert.True(IsHeard(audio));
        session.Credits!.Roll.Skip();
        Tick(session);
        IsHeard(audio);
        Assert.False(IsHeard(audio));

        (session, _, audio) = Start(set);
        session.ShowTitle(cards: true, skippable: false);
        Tick(session);
        Assert.Equal(Horn, audio.MusicPlaying);
        Assert.True(IsHeard(audio));
    }

    /// <summary>A file by the name of one of the game's, with no record at all, is what's heard wherever that was.</summary>
    [Fact]
    public void AFileInPlaceOfOneOfTheGames()
    {
        var title = fixture.Data.Set.Singleton<SoundsRecord>()!.TitleMusic;
        var (session, _, audio) = Start(Load("", $"aidyn/sequence/{title.Key}"));
        session.ShowTitle(cards: true, skippable: false);
        Tick(session);
        Assert.Equal(title, audio.MusicPlaying);
        Assert.True(IsHeard(audio));
    }

    /// <summary>A cinematic's shot, by the call that the game's layer and the timeline both make (<see cref="GameAudio.StartMidway"/>). Its sounds are in Core.Tests.</summary>
    [Fact]
    public void ACinematicsMusic()
    {
        var set = Load("");
        var audio = Audio(set);
        audio.StartMidway(Horn, GameAudio.Volume(1), 0x80, 600);
        Assert.True(IsHeard(audio));
    }

    // ---- Sounds ------------------------------------------------------------------------------------------------------------------------

    /// <summary>One in a place, once or over and over, louder the nearer it is.</summary>
    [Theory]
    [InlineData(SoundFlags.None)]
    [InlineData(SoundFlags.Loop)]
    [InlineData(SoundFlags.Loop | SoundFlags.Music | SoundFlags.NoFalloff)]
    [InlineData(SoundFlags.Repeat)]
    public void ASoundInAPlace(SoundFlags flags)
    {
        var set = Load("");
        var (audio, game) = (Audio(set), GameState.NewGame(set));
        var sounds = new MapSounds(audio, new Lcg(), _ => true);
        var sound = new SoundObject(0, Vector3.Zero, 10, null, Horn, 1, 6000, 6000, flags);
        sounds.Load(LoadedMap.Activate(TestChunk.Of(Ids.Chunk(0, "A01"), [sound]), Worlds.Chunk(), game.Flags, game.Memory, Kinds.Container, game.Party, new Lcg()));
        for (var i = 0; i < 90; i++)
            sounds.Step(new Vector3(1, 0, 0), new Vector3(0, 3, 6), new Vector3(1, 0, 0));
        Assert.True(IsHeard(audio));
        for (var i = 0; i < 200; i++)
            sounds.Step(new Vector3(30, 0, 0), new Vector3(30, 3, 6), new Vector3(30, 0, 0));
        IsHeard(audio);
        Assert.False(IsHeard(audio));
    }

    [Fact]
    public void WhatAScriptATriggerOrARewardPlays()
    {
        var set = Load("""{ "patch": "aidyn:sounds/0", "experience": "horns:sequence/horn", "goldGained": "horns:sequence/horn", "goldPaid": "horns:sequence/horn" }""");
        foreach (var cue in new[] { new SoundCue(ScriptSound.Named, Horn), new SoundCue(ScriptSound.Experience), new SoundCue(ScriptSound.GoldGained), new SoundCue(ScriptSound.GoldPaid) })
            HeardAsAOneShot(set, ScriptSounds.For(set.Singleton<SoundsRecord>()!, cue)!.Value);
    }

    private static void HeardAsAOneShot(PluginSet set, OneShot sound)
    {
        var audio = Audio(set);
        audio.Play(sound);
        for (var i = 0; i < sound.Delay + 10; i++)
            audio.Step();
        Assert.True(IsHeard(audio), $"{sound}");
    }

    [Fact]
    public void AContainerAndItsTrap()
    {
        var set = Load("""{ "patch": "aidyn:containerkind/0", "sound": "horns:sequence/horn" }, { "patch": "aidyn:sounds/0", "explosions": ["horns:sequence/horn"] }""");
        Assert.Equal(Horn, set.Get<ContainerKindRecord>(RecordId.Decimal(RecordTypes.ContainerKind, 0)).Sound);
        HeardAsAOneShot(set, new OneShot(set.Get<ContainerKindRecord>(RecordId.Decimal(RecordTypes.ContainerKind, 0)).Sound!.Value, 180));
        HeardAsAOneShot(set, new OneShot(set.Singleton<SoundsRecord>()!.Explosions[0], 240));
    }

    [Fact]
    public void TheMenus()
    {
        var names = new[] { "cursor", "pageCursor", "accept", "back", "tabBack", "tabForward", "member", "levelUp", "cheatAccepted", "cheatRejected" };
        var set = Load($$"""{ "patch": "aidyn:sounds/0", "menu": { {{string.Join(", ", names.Select(n => $"\"{n}\": \"horns:sequence/horn\""))}} } }""");
        var (session, host, _) = Start(set, 0, "G14", 40, 40);
        Tick(session);
        session.Press(MenuAction.Start);
        for (var i = 0; i < 100 && !session.Menu.Taking; i++)
            Tick(session, 1);
        session.Press(MenuAction.TabNext);
        for (var i = 0; i < 100 && session.Menu.Sliding; i++)
            Tick(session, 1);
        session.Press(MenuAction.Down);
        // The scroll's, the tab's and the cursor's.
        Assert.Equal(3, host.Sounds.Count);
        Assert.All(host.Sounds, s => Assert.Equal(Horn, s.Sequence));
        HeardAsAOneShot(set, host.Sounds[0]);
    }

    [Fact]
    public void TheWeather()
    {
        var set = Load("""{ "patch": "aidyn:sounds/0", "rain": "horns:sequence/horn", "thunder": [{ "sound": "horns:sequence/horn", "ticks": 30 }] }""");
        var (session, _, _) = Start(set);
        var (audio, weather) = (Audio(set), session.Game.Weather);
        var sounds = new WeatherSounds(audio, set.Singleton<SoundsRecord>()!);
        weather.Force(WeatherKind.Precipitation, Precipitation.Rain, 1);
        weather.Draw(skyDrawn: true);
        sounds.Step(weather);
        Assert.True(IsHeard(audio));
        sounds.StopRain();
        IsHeard(audio);
        Assert.False(IsHeard(audio));
        sounds.Thunder(0);
        audio.Step();
        Assert.True(IsHeard(audio));
    }

    /// <summary>A step, a voice, a weapon's swing and a spell's cast, each from where the body is.</summary>
    [Fact]
    public void WhatABodyDoes()
    {
        var set = Load("");
        var kind = RecordId.Decimal(RecordTypes.Footsteps, 1);
        SoundKey Key(int request, params RecordId[] sounds) => new(0, RecordIds.Request(request), sounds);
        var steps = new FootstepsRecord(kind, 1, [.. Enumerable.Range(0, 26).Select(_ => new FootstepSurface(null, Key(2, Horn), null))]);
        foreach (var (what, request, profile, act) in new (string, int, BodySounds, Action<BodyAudio>)[]
        {
            ("a step", 2, new BodySounds(kind, []), _ => { }), ("a voice", 7, new BodySounds(null, [Key(7, Horn)]), _ => { }), ("a weapon", 12, new BodySounds(null, [Key(12)]), b => b.Weapon = [Horn]), ("a cast", 5, new BodySounds(null, []), b => b.Cast = Horn),
        })
        {
            var audio = Audio(set);
            var (keys, body) = (new AudioKeys(audio, _ => steps, new Lcg()), new BodyAudio());
            act(body);
            keys.Process(body, profile, request, 1, 20, Vector3.Zero, 4, new Vector3(0, 0, 5), Vector3.Zero);
            Assert.True(IsHeard(audio), what);
        }
    }
}
