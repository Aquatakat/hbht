using System.Numerics;
using HBHT.Core;
using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>What composed shots over NA 1.0's import are heard to do by themselves (docs/systems/cinematics.md#what-a-composed-shot-is-heard-to-do), by the tick.</summary>
public sealed class ShotSoundsPlayTests(Na10Import fixture)
{
    private static readonly RecordId Ship = Of("aidyn:chunk/6/E01"), Hut = Of("aidyn:chunk/6/E03"), Wilds = Of("aidyn:chunk/0/I08"), Fire = Of("aidyn:explosion/0"), Flames = Of("aidyn:actor/0x1C55");

    private static readonly Vector3 Deck = new(22, 4.7f, 50);

    private PluginSet Plugins => fixture.Data.Set;

    private static RecordId Of(string id) => RecordId.Parse(id);

    private static ShotCamera Still => new([new ShotCameraKey(0, new Vector3(22, 6.5f, 42), Aim: Deck)]);

    private static readonly ShotSilence PlaceIsSilent = new(Place: true);

    private static ShotRecord Shot(RecordId place, ShotSilence? silent = null, ShotCamera? camera = null, float hour = 12, ShotWeatherChanges? weather = null, IReadOnlyList<ShotEffect>? effects = null, params ShotMember[] cast) =>
        new(Of("mymod:shot/heard"), new ShotPlace(place, Hour: hour), cast, camera ?? Still, Effects: effects, Weather: weather, Silent: silent);

    private ShotPlay Play(ShotRecord shot) => new(Plugins, new ShotStage(Plugins, GameState.NewGame(Plugins).Save(), shot), shot);

    /// <summary>A cinematic of composed shots, and what's heard of it.</summary>
    private (CinematicTimeline Clock, CinematicSounds Sounds, Func<int, ShotPlay?> PlayOf) Film(params (ShotRecord Shot, int Length, int Dissolve)[] shots)
    {
        var plays = shots.Select(s => Play(s.Shot)).ToArray();
        var film = new CinematicRecord(Of("mymod:cinematic/film"), "Film", [.. shots.Select(s => new CinematicShot(null, null, s.Length, null, 0, 0, [], [], Shot: s.Shot.Id, Dissolve: s.Dissolve))], Ids.Flag(1));
        var clock = new CinematicTimeline(film, "Alaron");
        return (clock, new CinematicSounds(Plugins, clock, CinematicSounds.LengthsOf(new SoundBank(Plugins))), i => plays[i]);
    }

    private List<ShotHeard> Heard(ShotRecord shot, int last, ShotHeardOf of) => [.. Play(shot).Sounds.Once(last, last).Where(h => h.Of == of).OrderBy(h => h.Tick)];

    private static ShotMember Walker(Vector3 from, Vector3 to, bool isSilent = false) => new("leader", [new ShotPathKey(1, from), new ShotPathKey(300, to)], Ids.Alaron, Silent: isSilent);

    // ---- Rain and thunder ------------------------------------------------------------------------------------------------------------

    private static ShotRecord Storm(RecordId place, ShotSilence? silent = null) => Shot(place, silent, hour: 21, weather: new ShotWeatherChanges(
        [new ShotWeatherKey(1, ShotWeather.Clear), new ShotWeatherKey(100, ShotWeather.Rain, 0.4f), new ShotWeatherKey(200, ShotWeather.Rain, 3), new ShotWeatherKey(300, ShotWeather.Snow)],
        [new ShotLightning(50), new ShotLightning(60), new ShotLightning(150, 0), new ShotLightning(260, 300)]));

    /// <summary>It's as loud as the game's rain is, by how hard the weather's keys have it fall, and past the game's hardest there's more of it.</summary>
    [Fact]
    public void RainIsAsLoudAsItFalls()
    {
        var (_, sounds, playOf) = Film((Storm(Ship, PlaceIsSilent), 360, 0));
        // The shot's tick is one more than the cinematic's.
        List<CinematicHeard> Rain(int tick) => [.. sounds.At(tick - 1, playOf).Where(h => h.Id.Of == CinematicSoundOf.Rain)];
        Assert.Empty(Rain(1));
        var light = Assert.Single(Rain(100));
        Assert.Equal((Plugins.Singleton<SoundsRecord>().Rain, true, 0f), (light.Sound, light.Loops, light.Pan));
        Assert.Equal(0.6f, light.Loudness, 0.01f);
        // On the way it's as hard as it's seen to fall.
        foreach (var tick in new[] { 30, 50, 80, 110 })
            Assert.Equal(Math.Min(1, playOf(0)!.Air.At(tick).Hard * 1.5f), Rain(tick)[0].Loudness, 0.01f);
        Assert.True(Rain(50)[0].Loudness < light.Loudness);
        Assert.Equal([1f, 1f, 1f], Rain(200).Select(r => MathF.Round(r.Loudness, 2)));
        // Three of it at once are three parts of the loop.
        Assert.Equal(3, Rain(200).Select(r => r.Into).Distinct().Count());
        // Snow falls in silence, as the game's does.
        Assert.Empty(Rain(320));
    }

    [Fact]
    public void ThunderComesAfterItsLightning()
    {
        var claps = Heard(Storm(Ship), 350, ShotHeardOf.Thunder);
        // The second stroke's only a flicker of the first.
        Assert.Equal([50 + ShotSounds.ThunderTicks, 150, 560], claps.Select(c => c.Tick));
        Assert.All(claps, c => Assert.Contains(Plugins.Singleton<SoundsRecord>().Thunder, t => t.Sound == c.Sound && t.Ticks == c.Until - c.Tick));
        // Further off, it's softer.
        Assert.Equal(1, claps[1].Loudness);
        Assert.Equal(0.5f, claps[2].Loudness, 0.01f);
        // One that's late is heard over the next shot, though this one's gone.
        var (clock, sounds, playOf) = Film((Storm(Ship, PlaceIsSilent), 353, 0), (Shot(Hut, PlaceIsSilent), 400, 0));
        Assert.True(clock.Shots[1].First < 559);
        Assert.Contains(sounds.At(570, playOf), h => h.Id.Heard == ShotHeardOf.Thunder);
        Assert.DoesNotContain(sounds.At(558, playOf), h => h.Id.Heard == ShotHeardOf.Thunder);
    }

    /// <summary>Under a roof there's no sky for it to fall from.</summary>
    [Fact]
    public void NoStormIsHeardWhereThereIsNoSky()
    {
        Assert.False(Play(Shot(Hut)).Stage.Zone!.Sky.Drawn);
        Assert.Empty(Heard(Storm(Hut), 350, ShotHeardOf.Thunder));
        Assert.Equal(0, Play(Storm(Hut)).Sounds.RainAt(200));
    }

    // ---- The cast ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Someone who walks across the ship's planks and then the wilds makes the sounds that those grounds have for their feet, one for each foot that comes down.</summary>
    [Fact]
    public void StepsAreTheGroundsTheyreOn()
    {
        var feet = Plugins.Get<FootstepsRecord>(Plugins.Get<DbRecord>(Ids.Alaron).Sounds!.Footsteps!.Value);
        List<ShotHeard> On(ShotRecord shot, Vector3 at, out int ground)
        {
            var play = Play(shot);
            ground = play.Stage.SurfaceAt(play.Stage.Origin + at);
            return [.. play.Sounds.Once(320, 320).Where(h => h.Of == ShotHeardOf.Steps)];
        }

        var wood = On(Shot(Ship, cast: Walker(new Vector3(18, 4.7f, 50), new Vector3(24, 4.7f, 50))), Deck, out var planks);
        Assert.Equal(9, planks);
        Assert.InRange(wood.Count, 8, 14);
        Assert.All(wood, s => Assert.Contains(s.Sound, feet.Surfaces[planks].Walk!.Sounds));
        // One foot after the other.
        Assert.All(wood.Zip(wood.Skip(1)), p => Assert.InRange(p.Second.Tick - p.First.Tick, 15, 40));
        var wild = On(Shot(Wilds, camera: new ShotCamera([new ShotCameraKey(0, new Vector3(14, -18, 74), Aim: new Vector3(20, -19, 79))]), cast: Walker(new Vector3(18, -20, 78), new Vector3(23, -20, 78))), new Vector3(20, -20, 78), out var ground);
        Assert.NotEqual(planks, ground);
        Assert.NotEmpty(wild);
        Assert.All(wild, s => Assert.Contains(s.Sound, feet.Surfaces.SelectMany(f => f.Walk?.Sounds ?? [])));
        Assert.All(wild, s => Assert.DoesNotContain(s.Sound, feet.Surfaces[planks].Walk!.Sounds));
    }

    /// <summary>They're heard from the camera: on the side they're seen on, and the louder the nearer.</summary>
    [Fact]
    public void StepsAreHeardFromTheCamera()
    {
        var walk = Walker(new Vector3(18, 4.7f, 50), new Vector3(26, 4.7f, 50));
        var play = Play(Shot(Ship, cast: walk));
        var steps = play.Sounds.Once(320, 320).Where(h => h.Of == ShotHeardOf.Steps).ToList();
        foreach (var step in steps)
        {
            // Where they are across the picture, by the way the camera looks.
            var (view, at) = (play.ViewAt(step.Tick), play.Cast[0].At(step.Tick).Feet);
            var right = Vector3.Normalize(Vector3.Cross(view.Aim - view.Eye, Vector3.UnitY));
            var across = Vector3.Dot(at - view.Eye, right);
            if (Math.Abs(across) > 0.5f)
                Assert.Equal(Math.Sign(across), Math.Sign(step.Pan));
        }
        Assert.True(steps[0].Pan * steps[^1].Pan < 0);
        var far = Heard(Shot(Ship, camera: new ShotCamera([new ShotCameraKey(0, new Vector3(22, 6.5f, 24), Aim: Deck)]), cast: walk), 320, ShotHeardOf.Steps);
        Assert.Equal(steps.Select(s => s.Tick), far.Select(s => s.Tick));
        Assert.All(steps.Zip(far), p => Assert.True(p.Second.Loudness < p.First.Loudness * 0.75f && p.Second.Loudness > 0));
    }

    /// <summary>A blow that lands on them has their voice, as in a battle, and a swing the sound of what they hold.</summary>
    [Fact]
    public void VoicesAndWeaponsComeWithWhatTheyDo()
    {
        var sword = Plugins.All<ItemRecord>(RecordTypes.Item).First(i => i.Weapon is { Sounds.Count: > 0 } w && w.Request == Of("aidyn:request/12"));
        var who = new ShotMember("leader", [new ShotPathKey(0, Deck)], Ids.Alaron, Cues: [new ShotCue(60, Of("aidyn:request/7")), new ShotCue(160, Of("aidyn:request/12"))], Holds: [new ShotHold(0, sword.Id)]);
        var heard = Heard(Shot(Ship, cast: who), 300, ShotHeardOf.Voice);
        var hit = Plugins.Get<DbRecord>(Ids.Alaron).Sounds!.Keys.Single(k => k.Request == Of("aidyn:request/7"));
        Assert.Equal(2, heard.Count);
        Assert.InRange(heard[0].Tick, 60, 110);
        Assert.Contains(heard[0].Sound, hit.Sounds);
        Assert.InRange(heard[1].Tick, 160, 260);
        Assert.Contains(heard[1].Sound, sword.Weapon!.Sounds!);
    }

    /// <summary>What they're heard to do is no part of how they move.</summary>
    [Fact]
    public void SilentTheyMoveJustAsTheyDid()
    {
        var walk = Walker(new Vector3(18, 4.7f, 50), new Vector3(26, 4.7f, 50));
        var (heard, silent) = (Play(Shot(Ship, cast: walk)), Play(Shot(Ship, cast: walk with { Silent = true })));
        Assert.Empty(silent.Sounds.Once(320, 320));
        _ = heard.Sounds.Once(320, 320).ToList();
        for (var tick = 0; tick < 320; tick += 7)
            Assert.Equal(silent.Cast[0].At(tick), heard.Cast[0].At(tick));
    }

    // ---- Its effects and its place -------------------------------------------------------------------------------------------------------

    [Fact]
    public void ExplosionsAndSpellsAreHeardAndAFireIsnt()
    {
        var spell = Plugins.All<SpellRecord>(RecordTypes.Spell).First(s => s.Presentation?.Sound is not null && (s.Presentation.Caster == Flames || s.Presentation.Target == Flames));
        var heard = Heard(Shot(Ship, effects: [new ShotEffect("bang", Fire, 70, Position: Deck), new ShotEffect("hearth", Fire, 20, 200, ShotEffectPart.Fire, Deck), new ShotEffect("spell", Flames, 120, Position: Deck)]), 300, ShotHeardOf.Effect);
        Assert.Equal([70, 120], heard.Select(h => h.Tick));
        Assert.Contains(heard[0].Sound, Plugins.Singleton<SoundsRecord>().Explosions);
        Assert.Contains(heard[1].Sound, Plugins.All<SpellRecord>(RecordTypes.Spell).Where(s => s.Presentation?.Caster == Flames || s.Presentation?.Target == Flames).Select(s => (RecordId)s.Presentation!.Sound!));
        Assert.NotNull(spell);
    }

    /// <summary>The ship creaks and the water's heard about it, and the wilds have their birds by day alone.</summary>
    [Fact]
    public void APlaceIsHeardAsItsMapHasIt()
    {
        var (_, sounds, playOf) = Film((Shot(Ship), 1800, 0));
        var heard = Enumerable.Range(0, 1700).SelectMany(t => sounds.At(t, playOf)).ToList();
        Assert.All(heard, h => Assert.Equal(CinematicSoundOf.Place, h.Id.Of));
        Assert.Contains(heard, h => h.Loops);
        var now = heard.Where(h => !h.Loops).GroupBy(h => h.Id).ToList();
        Assert.NotEmpty(now);
        // Each that comes now and then is heard from its beginning.
        Assert.All(now, n => Assert.Equal(0, n.First().Into));

        var camera = new ShotCamera([new ShotCameraKey(0, new Vector3(14, -18, 74), Aim: new Vector3(20, -19, 79))]);
        HashSet<RecordId> At(float hour) => [.. Play(Shot(Wilds, hour: hour, camera: camera)).Sounds.PlaceAt(1).Select(p => p.Its.Sound)];
        Assert.NotEmpty(At(12).Except(At(1)));
    }

    // ---- All of it ---------------------------------------------------------------------------------------------------------------------

    private static ShotRecord Everything(ShotSilence? silent = null) => Storm(Ship, silent) with
    {
        Cast = [Walker(new Vector3(18, 4.7f, 50), new Vector3(26, 4.7f, 50)) with { Cues = [new ShotCue(310, Of("aidyn:request/7"))] }],
        Effects = [new ShotEffect("bang", Fire, 70, Position: Deck)],
    };

    [Fact]
    public void EachCanBeSilentByItself()
    {
        static HashSet<string> Kinds(ShotPlay play) => [.. play.Sounds.Once(355, 355).Where(h => h.Loudness > 0).Select(h => h.Of.ToString()), .. Enumerable.Range(1, 350).Any(t => play.Sounds.RainAt(t) > 0) ? ["Rain"] : Array.Empty<string>(), .. play.Sounds.PlaceAt(1).Any() ? ["Place"] : Array.Empty<string>()];
        var all = Kinds(Play(Everything()));
        Assert.Equal(["Effect", "Place", "Rain", "Steps", "Thunder", "Voice"], all.Order());
        foreach (var (silent, gone) in new (ShotSilence, string)[] { (new(Rain: true), "Rain"), (new(Thunder: true), "Thunder"), (new(Steps: true), "Steps"), (new(Voices: true), "Voice"), (new(Effects: true), "Effect"), (new(Place: true), "Place") })
            Assert.Equal(all.Where(k => k != gone).Order(), Kinds(Play(Everything(silent))).Order());
    }

    /// <summary>Any tick that's gone straight to is heard as it is once all before it have been played, and it's the same each time.</summary>
    [Fact]
    public void AnyTickIsHeardAsPlayingToItHasIt()
    {
        var (_, sounds, playOf) = Film((Everything(), 360, 0), (Shot(Hut), 200, 60));
        var played = Enumerable.Range(0, 480).Select(t => sounds.At(t, playOf).ToHashSet()).ToList();
        var (_, again, ofAgain) = Film((Everything(), 360, 0), (Shot(Hut), 200, 60));
        foreach (var tick in new[] { 479, 3, 330, 310, 120, 75, 400, 0 })
            Assert.Equal(played[tick].OrderBy(h => h.ToString()), again.At(tick, ofAgain).OrderBy(h => h.ToString()));
    }

    /// <summary>What a shot makes itself is as much to be heard in a dissolve as it is to be seen, and nothing's heard twice where both have it.</summary>
    [Fact]
    public void ADissolveIsHeardAsItsSeen()
    {
        var steady = Storm(Ship, PlaceIsSilent) with { Weather = new ShotWeatherChanges([new ShotWeatherKey(1, ShotWeather.Rain, 0.5f)]) };
        var (clock, sounds, playOf) = Film((steady, 303, 0), (Shot(Hut, PlaceIsSilent), 303, 100));
        var from = clock.Shots[1].First;
        float Rain(int tick) => sounds.At(tick, playOf).Where(h => h.Id.Of == CinematicSoundOf.Rain).Sum(h => h.Loudness);
        Assert.Equal(0.75f, Rain(from - 1), 0.01f);
        // Half of its power at the middle: the engine's volume goes by the square.
        Assert.Equal(0.75f * MathF.Pow(0.5f, 0.25f), Rain(from + 50), 0.02f);
        Assert.Equal(0, Rain(from + 101));
        // From one to the other in the same rain it goes on as it was.
        var (_, both, ofBoth) = Film((steady, 303, 0), (steady, 303, 100), (steady, 303, 0));
        foreach (var tick in new[] { 10, from + 1, from + 50, from + 99, from + 150, from + 320 })
            Assert.Equal(0.75f, Assert.Single(both.At(tick, ofBoth), h => h.Id.Of == CinematicSoundOf.Rain).Loudness, 0.01f);
    }

    /// <summary>The storm as the engine plays it is louder the harder it falls, on both sides, never clips, and leaves nothing sounding once it's stopped.</summary>
    [Fact]
    public void RenderedItsAsItSays()
    {
        var (clock, sounds, playOf) = Film((Everything(PlaceIsSilent), 360, 0));
        var audio = new GameAudio(new SoundBank(Plugins), 44100);
        var (mixer, frames, all) = (new CinematicSoundMixer(audio), new short[2 * 735], new List<double>());
        for (var tick = 0; tick < clock.Length; tick++)
        {
            mixer.Hear(tick, sounds.At(tick, playOf));
            audio.Render(frames);
            Assert.DoesNotContain(frames, f => f is short.MaxValue or short.MinValue);
            all.Add(Math.Sqrt(frames.Average(f => (double)f * f)));
        }
        Assert.Equal(0, mixer.Playing);
        double Loud(int from) => all.Skip(from).Take(20).Average();
        Assert.True(Loud(20) < Loud(120) && Loud(120) < Loud(200));
        for (var i = 0; i < 5; i++)
            audio.Render(frames);
        Assert.All(frames, f => Assert.Equal(0, f));
    }

    /// <summary>The game's own four have their music and nothing else, so nothing here is even made for them.</summary>
    [Fact]
    public void TheGamesOwnHaveNothingButTheirMusic()
    {
        var films = Plugins.All<CinematicRecord>(RecordTypes.Cinematic).ToList();
        Assert.Equal(4, films.Count);
        Assert.All(films, f => Assert.False(CinematicSounds.HasAny(f)));
    }

    // ---- What there is to pick -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void EverySoundIsToBePickedOnceByANameOfItsOwn()
    {
        var choices = CinematicSoundChoices.Of(PluginCatalog.Build(Plugins), CinematicSounds.LengthsOf(new SoundBank(Plugins)));
        Assert.Equal(Plugins.IdsOf(RecordTypes.Sequence).OrderBy(i => i.Key), choices.Select(c => c.Sound).OrderBy(i => i.Key));
        Assert.Equal(choices.Count, choices.Select(c => c.Name).Distinct().Count());
        Assert.Equal(["Rain", "Thunder 1", "Thunder 2", "Thunder 3", "Thunder 4"], choices.Take(5).Select(c => c.Name));
        Assert.Equal(Plugins.Get<FootstepsRecord>(Of("aidyn:footsteps/2")).Surfaces[9].Walk!.Sounds.OrderBy(i => i.Key), choices.Where(c => c.Name.StartsWith("Step on wood ", StringComparison.Ordinal) && c.Name.Length == 14).Select(c => c.Sound).OrderBy(i => i.Key));
        Assert.Equal(Plugins.Singleton<SoundsRecord>().GoldGained, Assert.Single(choices, c => c.Name == "Gold is gained").Sound);
        Assert.Contains(choices, c => c.Name == "Chest opens");
        // Those that nothing is known to play are last.
        Assert.All(choices.SkipWhile(c => c.Kind != CinematicSoundChoices.Others), c => Assert.Equal(CinematicSoundChoices.Others, c.Kind));
        Assert.InRange(choices.Count(c => c.Kind == CinematicSoundChoices.Others), 1, 130);
    }
}
