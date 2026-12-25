using System.Numerics;
using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Core.Particles;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Rom.Tests;

/// <summary>What burns, bursts and falls in composed shots over NA 1.0's import (docs/systems/cinematics.md#particles-by-the-tick), by the tick.</summary>
public sealed class ShotParticlePlayTests(Na10Import fixture)
{
    private static readonly RecordId Ship = Of("aidyn:chunk/6/E01"), Hut = Of("aidyn:chunk/6/E03"), Fire = Of("aidyn:explosion/0"), Flames = Of("aidyn:actor/0x1C55"), Charming = Of("aidyn:actor/0x1B79"),
        FireElemental = Of("aidyn:entity/0x026C");

    private static readonly Vector3 Deck = new(22, 4.7f, 50);

    private PluginSet Plugins => fixture.Data.Set;

    private static RecordId Of(string id) => RecordId.Parse(id);

    private SaveGame NewGame() => GameState.NewGame(Plugins).Save();

    private ShotPlay Play(ShotRecord shot, SaveGame? game = null, float density = 2) => new(Plugins, new ShotStage(Plugins, game ?? NewGame(), shot) { RainDensity = density }, shot);

    private static ShotCamera Still => new([new ShotCameraKey(0, new Vector3(18.5f, 7, 41), Aim: Deck)]);

    private static ShotRecord Shot(ShotWeather? weather = null, ShotWeatherChanges? changes = null, params ShotEffect[] effects) =>
        new(Of("mymod:shot/storm"), new ShotPlace(Ship, Weather: weather), [], Still, Effects: effects, Weather: changes);

    private static ShotMember Someone(string key, RecordId who, params ShotPathKey[] path) => new(key, path, who);

    /// <summary>All that's to be seen on a tick of what this is about, exactly.</summary>
    private static string Look(ShotPlay play, int tick)
    {
        play.Show(tick);
        var zone = play.Stage.Zone!;
        var lights = zone.Lights.Dynamic.Lit.Select(l => $"{l.Position} {l.Phase} {l.Radius}");
        return $"{string.Join("\n", play.Particles.Runs.Select(r => $"{r.TicksSinceFrame} {string.Join(" ", r.Sprites)}"))}\n{string.Join("\n", lights)}\n{string.Join("\n", play.Particles.Effects.Select(e => e.PoseAt(tick)))}\n"
            + $"{zone.Sky.FogTime} {zone.Sky.Flash} {zone.Sky.Colors} {string.Join(" ", zone.Sky.Clouds.Positions)}";
    }

    private static int Drops(ShotPlay play, int tick)
    {
        play.Show(tick);
        return play.Particles.Runs.Last().Sprites.Count;
    }

    /// <summary>A storm that comes on and turns to snow, seen by a camera that goes on and cuts, with a fire, a burst that begins again, a spell on someone who walks, and someone who burns.</summary>
    private static ShotRecord Everything() => new(Of("mymod:shot/storm"), new ShotPlace(Ship, Hour: 21),
        [Someone("fire", FireElemental, new ShotPathKey(0, new Vector3(24, 4.7f, 53)), new ShotPathKey(300, new Vector3(21, 4.7f, 50))), Someone("leader", Ids.Alaron, new ShotPathKey(0, new Vector3(20, 4.7f, 50)))],
        new ShotCamera([new ShotCameraKey(0, new Vector3(18.5f, 7, 41), Aim: Deck), new ShotCameraKey(200, new Vector3(16, 7, 45)), new ShotCameraKey(251, new Vector3(25, 7, 45), AimAt: "fire", Cut: true)]),
        Effects:
        [
            new ShotEffect("hearth", Fire, -40, 400, ShotEffectPart.Fire, Deck), new ShotEffect("bang", Fire, 71, Position: Deck, Scale: 0.5f), new ShotEffect("again", Fire, 10, 500, ShotEffectPart.Burst, Deck),
            new ShotEffect("spell", Flames, 33, 300, On: "fire", Toward: "leader"),
        ],
        Weather: new ShotWeatherChanges(
            [new ShotWeatherKey(20, ShotWeather.Clear), new ShotWeatherKey(150, ShotWeather.Rain, 0.8f, Wind: 0.8f, WindToward: Vector3.UnitX, Gusts: 1), new ShotWeatherKey(320, ShotWeather.Snow)],
            [new ShotLightning(120), new ShotLightning(125)]));

    /// <summary>Any tick gone straight to is what it is once every tick before it has been played, whatever was shown before.</summary>
    [Fact]
    public void AnyTickIsWhatPlayingToItShows()
    {
        const int Length = 400;
        var played = Play(Everything());
        var ticks = Enumerable.Range(0, Length).Select(t => Look(played, t)).ToList();
        Assert.Equal(Length, ticks.Distinct().Count());
        var scrubbed = Play(Everything());
        foreach (var tick in new Random(3).GetItems(Enumerable.Range(0, Length).ToArray(), 80))
            Assert.Equal(ticks[tick], Look(scrubbed, tick));
        foreach (var tick in new[] { 1, 72, 251, 252, Length - 1 })
            Assert.Equal(ticks[tick], Look(Play(Everything()), tick));
    }

    /// <summary>An edit shows what the shot made afresh does, on whichever tick it was at, and so does taking it back; what it doesn't touch is as it was.</summary>
    [Fact]
    public void WhatsEditedIsAsIfMadeAfresh()
    {
        var shot = Everything();
        ShotRecord[] edits =
        [
            shot with { Camera = shot.Camera with { Path = [shot.Camera.Path[0], shot.Camera.Path[1] with { Position = new Vector3(10, 9, 45) }, shot.Camera.Path[2]] } },
            shot with { Camera = shot.Camera with { Path = [.. shot.Camera.Path.SkipLast(1), shot.Camera.Path[2] with { Tick = 180 }] } },
            shot with { Weather = shot.Weather! with { Path = [.. shot.Weather.Path.SkipLast(1)] } },
            shot with { Weather = null },
            shot with { Effects = [shot.Effects![0], shot.Effects[1] with { Tick = 100 }] },
            shot with { Cast = [shot.Cast[0] with { Path = [shot.Cast[0].Path[0]] }, shot.Cast[1]] },
        ];
        var play = Play(shot);
        foreach (var tick in new[] { 390, 190 })
        {
            var was = Look(play, tick);
            foreach (var edit in edits)
            {
                play = play.With(Plugins, edit);
                Assert.Equal(Look(Play(edit), tick), Look(play, tick));
                play = play.With(Plugins, shot);
                Assert.Equal(was, Look(play, tick));
            }
        }
    }

    /// <summary>Rain that's fallen since before the shot is there in the first picture and after a cut, one that comes on begins from nothing, and one that stops leaves what's in the air to come down.</summary>
    [Fact]
    public void RainComesAndGoes()
    {
        var falling = Play(Shot(ShotWeather.Rain));
        var full = Drops(falling, 1);
        Assert.InRange(full, 40, 400);
        Assert.InRange(Drops(falling, 300), full * 0.6f, full * 1.6f);
        var cut = Play(Shot(ShotWeather.Rain) with { Camera = new ShotCamera([.. Still.Path, new ShotCameraKey(101, new Vector3(30, 7, 70), Aim: new Vector3(22, 5, 60), Cut: true)]) });
        Assert.InRange(Drops(cut, 101), full * 0.4f, full * 1.6f);

        var coming = Play(Shot(changes: new ShotWeatherChanges([new ShotWeatherKey(60, ShotWeather.Clear), new ShotWeatherKey(300, ShotWeather.Rain), new ShotWeatherKey(500, ShotWeather.Clear)])));
        Assert.Equal(0, Drops(coming, 60));
        Assert.InRange(Drops(coming, 200), 1, Drops(coming, 330) - 1);
        Assert.InRange(Drops(coming, 520), 1, Drops(coming, 330) - 1);
        Assert.Equal(0, Drops(coming, 900));
        // The sky goes with it, and the fog. The ship's under the one it rains from whatever the weather, so it's by the road that it's to be seen.
        coming = Play(coming.Shot with { Place = new ShotPlace(Of("aidyn:chunk/0/I08")) });
        coming.Show(60);
        var (clear, fog) = (coming.Stage.Zone!.Sky.Colors, coming.Stage.Zone.Sky.FogTime);
        coming.Show(180);
        var half = coming.Stage.Zone.Sky.Colors;
        coming.Show(300);
        Assert.Equal(3, new[] { clear, half, coming.Stage.Zone.Sky.Colors }.Distinct().Count());
        Assert.True(fog == 0 && coming.Stage.Zone.Sky.FogTime > 0);
        // How many there are is the player's to say.
        Assert.True(Drops(Play(Shot(ShotWeather.Rain), density: 8), 1) > full * 2);
    }

    /// <summary>It lands on the deck and splashes there; a strong wind carries it along, and it still comes down in the picture; under a roof there's none.</summary>
    [Fact]
    public void RainFallsOnThePlaceAndGoesWithTheWind()
    {
        ShotPlay Of(float? wind) => Play(Shot(ShotWeather.Rain, wind is null ? null : new ShotWeatherChanges([new ShotWeatherKey(0, Wind: wind, WindToward: Vector3.UnitX)])), density: 8);
        var (usual, still, strong) = (Of(null), Of(0), Of(1));
        foreach (var play in new[] { usual, still, strong })
        {
            play.Show(300);
            var origin = play.Stage.Origin;
            var splashes = play.Particles.Runs.Last().Sprites.Where(s => s.Orientation is not null).ToList();
            Assert.True(splashes.Count > 5);
            Assert.True(splashes.Count(s => Vector2.Distance(new Vector2(s.Position.X - origin.X, s.Position.Z - origin.Z), new Vector2(Deck.X, Deck.Z)) < 22) > splashes.Count / 2);
        }
        static Vector3 Goes(ShotPlay play) => play.Particles.Runs.Last().Sprites.Where(s => s.Orientation is null).Select(s => s.Position - s.Previous).Aggregate(Vector3.Zero, (a, b) => a + b);
        Assert.Equal(0, Goes(still).X, 1e-2f);
        Assert.True(Goes(strong).X > 10 * Goes(usual).X);

        var inside = new ShotRecord(Shot().Id, new ShotPlace(Hut, Weather: ShotWeather.Rain), [], new ShotCamera([new ShotCameraKey(0, new Vector3(2, 2, 2), Aim: new Vector3(4, 1, 6))]));
        var hut = Play(inside);
        hut.Show(100);
        Assert.Empty(hut.Particles.Runs);
    }

    /// <summary>Lightning is white for a frame of the game's and no longer, and a scene that's by itself has none of the weather.</summary>
    [Fact]
    public void LightningStrikesWhereItsSaidTo()
    {
        var play = Play(Shot(changes: new ShotWeatherChanges([], [new ShotLightning(50), new ShotLightning(55)])));
        Assert.Equal([50, 51, 55, 56], Enumerable.Range(0, 100).Where(t =>
        {
            play.Show(t);
            return play.Stage.Zone!.Sky.Flash;
        }));
        var alone = Play(new ShotRecord(Shot().Id, new ShotPlace(Scene: Of("aidyn:scene/0x2218")), [], Still, Effects: [new ShotEffect("a", Fire, 0, Position: Vector3.Zero)], Weather: Everything().Weather));
        alone.Show(200);
        Assert.NotEmpty(alone.Particles.Effects[0].Sprites);
        Assert.Single(alone.Particles.Runs);
    }

    /// <summary>What's on someone goes where they go, turned as they are, and isn't there where they aren't; what's by itself stays; and a cut takes it with them.</summary>
    [Fact]
    public void AnEffectIsOnWhomItsSaidToBe()
    {
        var shot = Shot(effects: [new ShotEffect("on", Fire, 0, 600, ShotEffectPart.Fire, new Vector3(0, 1, 0.5f), "walker"), new ShotEffect("nobody", Flames, 0, 600, On: "third"), new ShotEffect("by", Fire, 0, 600, ShotEffectPart.Fire, Deck)]) with
        {
            Cast =
            [
                Someone("walker", Ids.Alaron, new ShotPathKey(0, new Vector3(20, 4.7f, 48)), new ShotPathKey(200, new Vector3(20, 4.7f, 54)), new ShotPathKey(300, new Vector3(23, 4.7f, 50), Vector3.UnitX, Cut: true)),
                Someone("third", Of("hbht:who/companion/3"), new ShotPathKey(0, Deck)),
            ],
        };
        var play = Play(shot);
        foreach (var tick in new[] { 1, 60, 150, 201, 300, 400 })
        {
            play.Show(tick);
            var (on, nobody, by) = (play.Particles.Effects[0], play.Particles.Effects[1], play.Particles.Effects[2]);
            var pose = play.Cast[0].At(tick);
            var at = pose.Feet + new Vector3(pose.Heading.X * 0.5f, 1, pose.Heading.Y * 0.5f);
            Assert.True(Vector3.Distance(at, on.PlaceAt(tick).At) < 1e-3f);
            Assert.Equal(play.Stage.Origin + Deck, by.PlaceAt(tick).At);
            Assert.True(!nobody.IsThere && nobody.Sprites.Count == 0 && nobody.PoseAt(tick) is null);
            // The newest flame is by them.
            if (tick > 1)
                Assert.InRange(on.Sprites.Min(s => Vector3.Distance(s.Position, at)), 0, 1.2f);
            Assert.Equal(2, play.Stage.Zone!.Lights.Dynamic.Count);
        }
        Assert.True(Vector3.Distance(play.Cast[0].At(299).Feet, play.Cast[0].At(300).Feet) > 3);
    }

    /// <summary>What's over sooner than it's to be begins again till then, what's cut short dies away, and with no length it plays once.</summary>
    [Fact]
    public void AnEffectGoesOnForAsLongAsItsSaidTo()
    {
        var play = Play(Shot(effects: [new ShotEffect("once", Charming, 10, Position: Deck), new ShotEffect("over", Charming, 10, 900, Position: Deck), new ShotEffect("cut", Fire, 10, 60, ShotEffectPart.Fire, Deck)]));
        var (once, over, cut) = (play.Particles.Effects[0], play.Particles.Effects[1], play.Particles.Effects[2]);
        Assert.InRange(once.Own, 100, 500);
        Assert.Equal((10 + once.Own, 910, 70), (once.End, over.End, cut.End));
        play.Show(9);
        Assert.All(play.Particles.Effects, e => Assert.Empty(e.Sprites));
        play.Show(60);
        Assert.All(play.Particles.Effects, e => Assert.NotEmpty(e.Sprites));
        play.Show(75);
        Assert.NotEmpty(cut.Sprites);
        Assert.Empty(play.Stage.Zone!.Lights.Dynamic.Lit);
        play.Show(800);
        Assert.True(once.Sprites.Count == 0 && once.PoseAt(800) is null && cut.Sprites.Count == 0 && over.Sprites.Count > 0);
        Assert.Equal((800 - 10) % over.Own + 1, over.PoseAt(800)!.Value.Clock);
        play.Show(1800);
        Assert.Empty(over.Sprites);
    }

    /// <summary>Half the size is half as far from where it is, in everything.</summary>
    [Fact]
    public void AnEffectIsAsLargeAsItsSaidToBe()
    {
        foreach (var effect in new[] { new ShotEffect("a", Fire, 0, 200, ShotEffectPart.Fire, Deck), new ShotEffect("a", Fire, 0, Part: ShotEffectPart.Burst, Position: Deck) })
        {
            var (whole, half) = (Play(Shot(effects: [effect])), Play(Shot(effects: [effect with { Scale = 0.5f }])));
            foreach (var tick in new[] { 5, 30 })
            {
                whole.Show(tick);
                half.Show(tick);
                var at = whole.Stage.Origin + Deck;
                foreach (var (a, b) in whole.Particles.Effects[0].Sprites.Zip(half.Particles.Effects[0].Sprites))
                    Assert.True(Vector3.Distance((a.Position - at) / 2, b.Position - at) < 0.01f && Vector2.Distance(a.Size / 2, b.Size) < 0.001f);
            }
        }
    }

    /// <summary>Whoever burns in the game does in a shot, from its first picture, and nobody else does.</summary>
    [Fact]
    public void WhoeverBurnsDoesInAShot()
    {
        var play = Play(Shot() with { Cast = [Someone("fire", FireElemental, new ShotPathKey(0, Deck)), Someone("leader", Ids.Alaron, new ShotPathKey(0, Deck + Vector3.UnitX))] });
        play.Show(1);
        var run = Assert.Single(play.Particles.Runs);
        Assert.True(run.Sprites.Count > 5);
        Assert.All(run.Sprites, s => Assert.InRange(Vector3.Distance(s.Position, play.Cast[0].At(1).Feet), 0, 6));
        play.Show(500);
        Assert.True(run.Sprites.Count > 5);
    }

    /// <summary>Playing a shot leaves the game it's shown over as it was: its dice, its weather and its particles.</summary>
    [Fact]
    public void TheGameIsLeftAsItWas()
    {
        var game = GameState.NewGame(Plugins);
        var pool = new ParticleHead();
        var before = (SaveFile.Serialize(game.Save()), game.Weather.Wind, game.Random.Cosmetic.Seed, game.Random.World.Seed, game.Random.Twinkle.Seed, game.Random.Wander.Seed, ((HBHT.Core.Rng.Lcg)pool.Random).Seed);
        var play = Play(Everything(), game.Save());
        for (var tick = 0; tick < 400; tick += 3)
            play.Show(tick);
        Assert.Equal(before, (SaveFile.Serialize(game.Save()), game.Weather.Wind, game.Random.Cosmetic.Seed, game.Random.World.Seed, game.Random.Twinkle.Seed, game.Random.Wander.Seed, ((HBHT.Core.Rng.Lcg)pool.Random).Seed));
        Assert.Equal(0, pool.EmittersInUse);
    }

    /// <summary>Two shots that are shown at once, as in a dissolve, are each as they are alone.</summary>
    [Fact]
    public void TwoAtOnceAreEachTheirOwn()
    {
        var clear = Shot(effects: [new ShotEffect("hearth", Fire, 0, 400, ShotEffectPart.Fire, Deck)]);
        var alone = Play(Everything());
        var (a, b) = (Play(Everything()), Play(clear));
        for (var tick = 100; tick < 200; tick += 7)
        {
            var want = Look(alone, tick);
            Look(b, tick - 90);
            Assert.Equal(want, Look(a, tick));
            Assert.False(b.Stage.Zone!.Sky.Flash);
        }
    }

    /// <summary>All that the game has to put in a shot, spells, potions and explosions, shows something in it, by itself as well as on someone.</summary>
    [Fact]
    public void EveryEffectOfTheGamesShows()
    {
        var seen = 0;
        Parallel.ForEach(ShotEffects.Of(Plugins).Where(c => c.Effect.Namespace == "aidyn"), choice =>
        {
            foreach (var on in new[] { null, "leader" })
            {
                var play = Play(Shot(effects: [new ShotEffect("a", choice.Effect, 0, 300, choice.Part, on is null ? Deck : null, on)]) with { Cast = [Someone("leader", Ids.Alaron, new ShotPathKey(0, Deck))] });
                Assert.True(Enumerable.Range(0, 60).Any(t =>
                {
                    play.Show(t * 5);
                    return play.Particles.Effects[0].Sprites.Count > 0 || play.Particles.Effects[0].PoseAt(t * 5) is not null;
                }), $"{choice.Name} {on}");
                Interlocked.Increment(ref seen);
            }
        });
        Assert.InRange(seen, 100, 400);
    }

    /// <summary>When an effect is over is known without its shot being played, for its bar: the same as playing it has it.</summary>
    [Fact]
    public void WhenAnEffectIsOverIsKnown()
    {
        var times = new ShotEffectTimes(Plugins);
        Parallel.ForEach(ShotEffects.Of(Plugins).SelectMany(c => new int?[] { null, 77 }.Select(l => new ShotEffect("a", c.Effect, 5, l, c.Part, Deck))).Chunk(8), some =>
        {
            foreach (var burst in Play(Shot(effects: [.. some.Select((e, i) => e with { Key = $"{i}" })])).Particles.Effects)
            {
                lock (times)
                    Assert.Equal(burst.End, times.EndOf(Plugins, burst.Effect));
                Assert.True(burst.End > 5);
            }
        });
    }

    /// <summary>What's dragged from outside is said as the record has it: from the shot's own start, or from whom it's on as they're turned.</summary>
    [Fact]
    public void WhereItsPutIsWhereItIs()
    {
        var shot = Shot(effects: [new ShotEffect("by", Fire, 0, Position: Deck), new ShotEffect("on", Fire, 0, On: "leader")]) with { Cast = [Someone("leader", Ids.Alaron, new ShotPathKey(0, Deck, new Vector3(1, 0, 0.4f)))] };
        var to = Play(shot).Stage.Origin + Deck + new Vector3(1, 2, -0.7f);
        foreach (var i in new[] { 0, 1 })
        {
            var moved = shot.Effects![i] with { Position = Play(shot).Particles.Effects[i].PositionFor(to, 40) };
            Assert.True(Vector3.Distance(to, Play(shot with { Effects = [moved] }).Particles.Effects[0].PlaceAt(40).At) < 1e-3f);
        }
    }

    /// <summary>docs/modding.md's fire, storm and smoke, as it has them: a mod's own emitters among them.</summary>
    [Fact]
    public void TheGuidesFireAndStormAreRight()
    {
        using var temp = new TempPlugins();
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var at = guide.IndexOf("### Fire, weather and lightning", StringComparison.Ordinal);
        string Next(string fence)
        {
            var from = guide.IndexOf(fence, at, StringComparison.Ordinal) + fence.Length;
            at = guide.IndexOf("```", from, StringComparison.Ordinal);
            return guide[from..at];
        }
        var more = Next("```jsonc\n");
        at += 3;
        var smoke = Next("```json\n");
        var mod = temp.Add("gate", ["aidyn"], ("smoke.json", smoke), ("shot.json", $$"""
            [ { "id": "gate:flag/seen", "label": "Seen it" }, { "id": "gate:cinematic/it", "name": "It", "done": "gate:flag/seen", "shots": [ { "shot": "gate:shot/it", "length": 420 } ] },
              { "id": "gate:shot/it", "place": { "chunk": "aidyn:chunk/0/I08", "weather": "Fog" }, "cast": [ { "key": "brenna", "entity": "aidyn:entity/0x0243", "path": [ { "tick": 0, "position": [17.4, -20, 77] } ] } ],
                "camera": { "path": [ { "tick": 0, "position": [14, -18.2, 74], "aimAt": "brenna" } ] }, {{more}} } ]
            """));
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        Assert.Equal("", set.ValidateHeld(unread: false) is { IsClean: false } report ? report.Describe() : "");
        var own = Assert.Single(ShotEffects.Of(set), c => c.Kind == ShotEffects.Own);
        Assert.Equal(("smoke", Of("gate:emitters/smoke")), (own.Name, own.Effect));
        var shot = set.Get<ShotRecord>(Of("gate:shot/it"));
        var play = new ShotPlay(set, new ShotStage(set, GameState.NewGame(set).Save(), shot) { RainDensity = 2 }, shot);
        play.Show(1);
        var chimney = play.Particles.Effects.Single(e => e.Effect.Key == "chimney");
        Assert.InRange(chimney.Sprites.Count, 25, 45);
        // They rise about two units in their four seconds.
        Assert.InRange(chimney.Sprites.Max(s => s.Position.Y) - chimney.PlaceAt(1).At.Y, 1.5f, 2.8f);
        Assert.NotEmpty(play.Particles.Effects.Single(e => e.Effect.Key == "camp").Sprites);
        play.Show(330);
        Assert.True(play.Stage.Zone!.Sky.Flash);
        Assert.Equal((HBHT.Core.Calendar.Precipitation.Rain, 3f), (play.Air.At(330).Falls, play.Air.At(330).Hard));
        play.Show(230);
        Assert.NotEmpty(play.Particles.Effects.Single(e => e.Effect.Key == "spell").Sprites);
    }
}
