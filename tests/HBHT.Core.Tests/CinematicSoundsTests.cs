using HBHT.Core.Audio;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.AudioData;

namespace HBHT.Core.Tests;

/// <summary>
/// The sounds that an author puts in a cinematic (docs/systems/cinematics.md#sounds): when each is heard and how loud, by the tick and in what the engine renders, and what's done to them on the timeline. What a composed shot is
/// heard to do by itself is in Rom.Tests.
/// </summary>
public sealed class CinematicSoundsTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Pier = RecordId.Parse("aidyn:shot/7"), Bell = RecordId.Hex(RecordTypes.Sequence, 1), Wind = RecordId.Hex(RecordTypes.Sequence, 2),
        Gone = RecordId.Hex(RecordTypes.Sequence, 9);

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [
            { "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0002", "length": 103, "near": 0.1, "far": 30, "sounds": [ { "sound": "aidyn:sequence/0x0001", "start": 10 }, { "sound": "aidyn:sequence/0x0002", "start": 40, "length": 200, "volume": 0.5 } ] },
            { "shot": "aidyn:shot/7", "length": 303, "sounds": [ { "sound": "aidyn:sequence/0x0001", "start": 20, "on": "ada", "position": [ 0, 1, 0 ] } ] } ] },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "scene": "aidyn:scene/0x0001" }, "cast": [ { "key": "ada", "entity": "aidyn:entity/0x0200", "path": [ { "tick": 0, "position": [ 0, 0, 0 ] } ] }, { "key": "bo", "entity": "aidyn:entity/0x0200", "path": [ { "tick": 0, "position": [ 1, 0, 0 ] } ] } ],
            "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aim": [0, 0, 0] } ] } }
        ]
        """;

    public CinematicSoundsTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    // ---- When each is heard ------------------------------------------------------------------------------------------------------

    private static CinematicShot Shot(int length, int dissolve = 0, params CinematicSound[] sounds) =>
        new(RecordId.Hex(RecordTypes.Scene, 1), RecordId.Hex(RecordTypes.Animation, 2), length, null, 0.1f, 35, [], [], Dissolve: dissolve, Sounds: sounds);

    private static CinematicTimeline Play(params CinematicShot[] shots) => new(new CinematicRecord(Reel, "Reel", shots, RecordId.Decimal(RecordTypes.Flag, 1)), "Brian");

    /// <summary>The bell is 50 ticks long, and the wind 80.</summary>
    private static int? Lengths(RecordId id) => id == Bell ? 50 : id == Wind ? 80 : null;

    private static CinematicSounds Sounds(CinematicTimeline timeline) => new(PluginSet.Load([]), timeline, Lengths);

    /// <summary>The ticks that a cinematic's first sound is heard on.</summary>
    private static List<int> Ticks(CinematicTimeline timeline, int shot = 0, int at = 0) =>
        [.. Enumerable.Range(-1, timeline.Length + 2).Where(t => Sounds(timeline).At(t, _ => null).Any(h => (h.Id.Shot, h.Id.At) == (shot, at)))];

    [Fact]
    public void OneIsHeardFromItsStartForAsLongAsItLasts()
    {
        // 97 pictures each, and a tick between them that draws none. A sound's start is as a caption's.
        var t = Play(Shot(100, 0, new CinematicSound(Bell, 10)), Shot(100, 0, new CinematicSound(Wind, 30, 20)));
        Assert.Equal(Enumerable.Range(t.TickAt(0, 10), 50), Ticks(t));
        Assert.Equal(Enumerable.Range(t.TickAt(1, 30), 20), Ticks(t, 1));
        // From part of the way in, it's as far in as it would be.
        var now = Assert.Single(Sounds(t).At(t.TickAt(0, 10) + 30, _ => null));
        Assert.Equal((Bell, 30, false, 1f, 0f), (now.Sound, now.Into, now.Loops, now.Loudness, now.Pan));
    }

    [Fact]
    public void ALongOneGoesRoundAndOnOverTheCutToTheEnd()
    {
        var t = Play(Shot(100, 0, new CinematicSound(Bell, 60, 1000)), Shot(100));
        var first = t.TickAt(0, 60);
        // Not over the ticks that the end takes, which draw nothing.
        Assert.Equal(Enumerable.Range(first, t.Shots[1].First + t.Shots[1].Drawn - first), Ticks(t));
        Assert.Equal((5, true), Sounds(t).At(first + 105, _ => null) is [var now] ? (now.Into, now.Loops) : default);
        Assert.Equal(CinematicFault.Cut, CinematicSounds.SpotsOf(t, Lengths)[0].Fault);
    }

    [Fact]
    public void OneAfterItsShotIsNeverHeardNorOneThereIsNoSoundFor()
    {
        var t = Play(Shot(100, 0, new CinematicSound(Bell, 98), new CinematicSound(Gone, 5)), Shot(100));
        Assert.Empty(Ticks(t));
        Assert.Empty(Ticks(t, 0, 1));
        Assert.Equal(CinematicFault.Never, CinematicSounds.SpotsOf(t, Lengths)[0].Fault);
        Assert.NotEmpty(Ticks(Play(Shot(100, 0, new CinematicSound(Bell, 97)), Shot(100))));
    }

    [Fact]
    public void ItComesInAndDiesAway()
    {
        var sound = new CinematicSound(Bell, 0, 40, 0.8f, 9, 19);
        var levels = Enumerable.Range(0, 40).Select(i => CinematicSounds.LevelOf(sound, i, 50)).ToList();
        Assert.Equal([0.08f, 0.4f, 0.8f, 0.8f, 0.76f, 0.04f], new[] { 0, 4, 9, 20, 21, 39 }.Select(i => MathF.Round(levels[i], 3)));
        // One that's cut short dies away over a tick or two, so that it doesn't click, and one that's over by itself is left as it is.
        Assert.True(CinematicSounds.LevelOf(new CinematicSound(Bell, 0, 40), 39, 50) < 0.5f);
        Assert.Equal(1, CinematicSounds.LevelOf(new CinematicSound(Bell, 0), 49, 50));
    }

    /// <summary>In a dissolve an author's sounds go on in full on both sides.</summary>
    [Fact]
    public void ADissolveLeavesThemAsTheyAre()
    {
        var t = Play(Shot(100, 0, new CinematicSound(Bell, 60)), Shot(100, 40, new CinematicSound(Wind, 0)));
        Assert.Equal(57, t.Shots[1].First);
        var both = Sounds(t).At(70, _ => null);
        Assert.Equal([(Bell, 1f), (Wind, 1f)], both.Select(h => (h.Sound, h.Loudness)));
    }

    /// <summary>The game's own cinematics, and any of a mod's from before there were sounds, have none to be heard.</summary>
    [Fact]
    public void OneWithNoneHasNothingToBeHeard()
    {
        Assert.False(CinematicSounds.HasAny(Play(Shot(100), Shot(100)).Cinematic));
        Assert.True(CinematicSounds.HasAny(Play(Shot(100), Shot(100, 0, new CinematicSound(Bell, 0))).Cinematic));
    }

    /// <summary>The game steps a player, and the editor has a clock: both are on the same tick all the way.</summary>
    [Fact]
    public void ThePlayersTickIsTheClocks()
    {
        var t = Play(Shot(20), Shot(60, 10), Shot(30), Shot(10, 3));
        var (player, tick) = (new CinematicPlayer(t.Cinematic, "Brian"), -1);
        for (var i = 0; i < t.Length; i++)
        {
            player.Step();
            Assert.Equal(i, tick = t.TickOf(player, tick));
        }
    }

    // ---- What's rendered ------------------------------------------------------------------------------------------------------------

    private static GameAudio Audio()
    {
        var bank = Bank();
        bank.Add(Bell, LongNote(200));
        bank.Add(Wind, LongNote(200));
        return new GameAudio(bank, 44100);
    }

    /// <summary>How loud each tick of a cinematic is on the left and on the right, as the engine renders it, from a tick on.</summary>
    private static List<(double Left, double Right)> Render(CinematicTimeline timeline, GameAudio audio, int from = 0, int? to = null)
    {
        var (sounds, mixer) = (new CinematicSounds(PluginSet.Load([]), timeline, CinematicSounds.LengthsOf(audio.Bank)), new CinematicSoundMixer(audio));
        var all = new List<(double, double)>();
        for (var tick = from; tick < (to ?? timeline.Length); tick++)
        {
            mixer.Hear(tick, sounds.At(tick, _ => null));
            all.Add(Tick(audio));
        }
        return all;
    }

    private static (double Left, double Right) Tick(GameAudio audio)
    {
        var frames = new short[2 * 735];
        audio.Render(frames);
        double Loud(int side) => Math.Sqrt(frames.Where((_, i) => i % 2 == side).Average(f => (double)f * f));
        return (Loud(0), Loud(1));
    }

    [Fact]
    public void ItsHeardWhenItsToBeAndNoLonger()
    {
        var t = Play(Shot(200, 0, new CinematicSound(Bell, 40, 60)));
        var heard = Render(t, Audio());
        var first = t.TickAt(0, 40);
        Assert.All(heard[..first], h => Assert.Equal(0, h.Left + h.Right));
        Assert.All(heard[(first + 1)..(first + 58)], h => Assert.True(h.Left > 100 && Math.Abs(h.Left - h.Right) < h.Left * 0.05));
        // What's still in the engine's buffer as it's stopped is over in a moment.
        Assert.All(heard[(first + 64)..], h => Assert.Equal(0, h.Left + h.Right));
    }

    /// <summary>The engine's volume goes by its square, as it does for all it plays, so half of a sound's loudness is a quarter of its height.</summary>
    [Fact]
    public void ItsAsLoudAsItSays()
    {
        double Loud(float? volume) => Render(Play(Shot(100, 0, new CinematicSound(Bell, 0, 90, volume))), Audio())[40].Left;
        var all = Loud(null);
        Assert.Equal(all, Loud(1));
        Assert.InRange(Loud(0.5f) / all, 0.23, 0.27);
        Assert.Equal(0, Loud(0));
    }

    [Fact]
    public void GoneStraightToItSoundsAsItDoesPlayedTo()
    {
        var t = Play(Shot(300, 0, new CinematicSound(Bell, 20, 250, FadeOut: 100)));
        var (played, gone) = (Render(t, Audio())[200..], Render(t, Audio(), 200));
        foreach (var (a, b) in played.Zip(gone).Skip(2).Take(40))
            Assert.InRange(b.Left, a.Left * 0.9 - 1, a.Left * 1.1 + 1);
    }

    [Fact]
    public void StoppedNothingIsLeftAndOnceMoreItsHeardOnce()
    {
        var t = Play(Shot(300, 0, new CinematicSound(Bell, 0, 280)));
        var audio = Audio();
        var (sounds, mixer) = (new CinematicSounds(PluginSet.Load([]), t, CinematicSounds.LengthsOf(audio.Bank)), new CinematicSoundMixer(audio));
        mixer.Hear(50, sounds.At(50, _ => null));
        var loud = Enumerable.Range(0, 5).Select(_ => Tick(audio).Left).Last();
        // Skipped, held or left.
        mixer.Stop();
        Assert.Equal(0, mixer.Playing);
        Assert.Equal(0, Enumerable.Range(0, 5).Select(_ => Tick(audio).Left).Last());
        mixer.Hear(50, sounds.At(50, _ => null));
        mixer.Hear(50, sounds.At(50, _ => null));
        Assert.Equal(1, mixer.Playing);
        Assert.InRange(Enumerable.Range(0, 5).Select(_ => Tick(audio).Left).Last(), loud * 0.95, loud * 1.05);
    }

    /// <summary>The game's pause holds all that the engine plays, and it goes on from there.</summary>
    [Fact]
    public void AGamesPauseHoldsThem()
    {
        var t = Play(Shot(300, 0, new CinematicSound(Bell, 0, 280)));
        var audio = Audio();
        var (sounds, mixer) = (new CinematicSounds(PluginSet.Load([]), t, CinematicSounds.LengthsOf(audio.Bank)), new CinematicSoundMixer(audio));
        for (var tick = 0; tick < 20; tick++)
        {
            mixer.Hear(tick, sounds.At(tick, _ => null));
            Tick(audio);
        }
        audio.Hold();
        Assert.Equal(0, Enumerable.Range(0, 10).Select(_ => Tick(audio).Left).Last());
        audio.Release();
        mixer.Hear(20, sounds.At(20, _ => null));
        Assert.True(Enumerable.Range(0, 5).Select(_ => Tick(audio).Left).Last() > 100);
    }

    /// <summary>A frame that shows two ticks or three loses none of a sound's beginning.</summary>
    [Fact]
    public void WhatBeganSinceTheLastFrameIsHeardFromItsBeginning()
    {
        var t = Play(Shot(100, 0, new CinematicSound(Bell, 12)));
        var (sounds, mixer) = (new CinematicSounds(PluginSet.Load([]), t, Lengths), new CinematicSoundMixer(Audio()));
        mixer.Hear(9, sounds.At(9, _ => null));
        Assert.Equal(0, mixer.Playing);
        mixer.Hear(13, sounds.At(13, _ => null));
        Assert.Equal(1, mixer.Playing);
    }

    // ---- On the timeline -----------------------------------------------------------------------------------------------------------

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static string Says(ModSession s) => string.Join(" | ", s.Plugins.Get<CinematicRecord>(Reel).Shots.Select(shot => string.Join(' ', (shot.Sounds ?? []).Select(x =>
        $"{x.Sound.Key[^1]}@{x.Start}{(x.Length is { } l ? $"+{l}" : "")}{(x.Volume is { } v ? FormattableString.Invariant($"x{v}") : "")}{(x.FadeIn + x.FadeOut > 0 ? $"/{x.FadeIn}/{x.FadeOut}" : "")}{(x.On is { } on ? $"~{on}" : "")}{(x.Position is not null ? "*" : "")}"))));

    private static CinematicPick Pick(int shot, int at) => new(CinematicLane.Sounds, shot, at);

    private static void IsOneStep(ModSession s, string then, Action<CinematicEdits> edit) => IsOneStep(s, then, () => edit(new CinematicEdits(s, Reel)));

    private static void IsOneStep(ModSession s, string then, Action edit)
    {
        var (was, steps) = (s.Plugins.GetJson(Reel)!.ToJsonString() + s.Plugins.GetJson(Pier)!.ToJsonString(), 0);
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit();
        s.Changed -= Count;
        Assert.Equal((1, then), (steps, Says(s)));
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(Reel)!.ToJsonString() + s.Plugins.GetJson(Pier)!.ToJsonString());
    }

    [Fact]
    public void EachEditIsOneStep()
    {
        var s = Session();
        const string Second = "1@20~ada*";
        Assert.Equal($"1@10 2@40+200x0.5 | {Second}", Says(s));
        IsOneStep(s, $"1@10 2@30 2@40+200x0.5 | {Second}", e => Assert.Equal(Pick(0, 1), e.AddSound(0, new CinematicSound(Wind, 30), "Wind")));
        IsOneStep(s, $"1@10 2@40+200x0.5 | 2@0+90x0.4/5/6 {Second}", e => Assert.Equal(Pick(1, 0), e.AddSound(1, new CinematicSound(Wind, 0, 90, 0.4f, 5, 6), "Wind")));
        IsOneStep(s, $"2@40+200x0.5 1@50 | {Second}", e => Assert.Equal(Pick(0, 1), e.Retime(Pick(0, 0), new CinematicTiming(0, 50, 0))));
        IsOneStep(s, $"1@10+70 2@40+200x0.5 | {Second}", e => e.Retime(Pick(0, 0), new CinematicTiming(0, 10, 70)));
        IsOneStep(s, $"1@10 2@40x0.5 | {Second}", e => e.Retime(Pick(0, 1), new CinematicTiming(0, 40, 0)));
        IsOneStep(s, $"1@10 2@40+200x0.6 | {Second}", e => e.SetVolume(Pick(0, 1), 0.6f));
        IsOneStep(s, $"1@10 2@40+200 | {Second}", e => e.SetVolume(Pick(0, 1), 1.4f));
        IsOneStep(s, $"1@10 1@40+200x0.5 | {Second}", e => e.ChangeSound(Pick(0, 1), Bell, "Bell", 200));
        IsOneStep(s, $"1@10 2@40+200x0.5/60/30 | {Second}", e => e.SetSoundFades(Pick(0, 1), 60, 30));
        IsOneStep(s, $"1@10 2@5+200x0.5 2@40+200x0.5 | {Second}".Replace("1@10 2@5+200x0.5", "2@5+200x0.5 1@10", StringComparison.Ordinal), e => Assert.Equal(Pick(0, 0), e.CopySound(Pick(0, 1), 0, 5)));
        IsOneStep(s, "1@10 2@40+200x0.5 | 1@20~bo", e => e.SetFrom(Pick(1, 0), "bo", null, "from Bo"));
        IsOneStep(s, "1@10 2@40+200x0.5 | 1@20*", e => e.SetFrom(Pick(1, 0), null, new System.Numerics.Vector3(1, 2, 3), "from a place"));
        IsOneStep(s, "1@10 2@40+200x0.5 | ", e => e.Remove(Pick(1, 0)));
        // In a shot of another place there's nobody it was on.
        IsOneStep(s, "1@10 1@15 2@40+200x0.5 | ", e => Assert.Equal(Pick(0, 1), e.Retime(Pick(1, 0), new CinematicTiming(0, 15, 0))));
        // With the shot it goes on being theirs.
        IsOneStep(s, $"1@10 2@40+200x0.5 | {Second} | {Second}", e => e.CopyShot(1));
        // What changes nothing is no step.
        new CinematicEdits(s, Reel).SetVolume(Pick(0, 1), 0.5f);
        new CinematicEdits(s, Reel).SetSoundFades(Pick(0, 0), 0, 0);
        Assert.Null(s.Undo());
        new CinematicEdits(s, Reel).Remove(Pick(1, 0));
        Assert.False(((System.Text.Json.Nodes.JsonObject)s.Plugins.GetJson(Reel)!["shots"]![1]!).ContainsKey("sounds"));
    }

    /// <summary>Once whoever it's heard from is gone, it's heard everywhere the same.</summary>
    [Fact]
    public void ItGoesWithWhoeverItsOn()
    {
        var s = Session();
        IsOneStep(s, "1@10 2@40+200x0.5 | 1@20", () => new ShotEdits(s, Pier).TakeOut(["ada"], (_, _) => default));
        IsOneStep(s, "1@10 2@40+200x0.5 | 1@20~ada*", () => new ShotEdits(s, Pier).TakeOut(["bo"], (_, _) => default));
    }

    [Fact]
    public void ItGoesOnBeingTheirsOnceTheyreCalledSomethingElse()
    {
        var s = Session();
        var (film, shot) = (RecordId.Parse("mm:cinematic/film"), RecordId.Parse("mm:shot/own"));
        s.Edit("Copy them", mod =>
        {
            var (a, b) = (s.Plugins.GetJson(Reel)!.DeepClone().AsObject(), s.Plugins.GetJson(Pier)!.DeepClone().AsObject());
            (a["id"], b["id"], a["shots"]![1]!["shot"]) = (film.ToString(), shot.ToString(), shot.ToString());
            mod.Set(shot, b);
            mod.Set(film, a);
        });
        new ShotEdits(s, shot).Rename("ada", "Eve");
        Assert.Equal("eve", s.Plugins.Get<CinematicRecord>(film).Shots[1].Sounds![0].On);
        // The other cinematic's is of another shot.
        Assert.Equal("ada", s.Plugins.Get<CinematicRecord>(Reel).Shots[1].Sounds![0].On);
        s.Undo();
        Assert.Equal(("ada", "ada"), (s.Plugins.Get<CinematicRecord>(film).Shots[1].Sounds![0].On, s.Plugins.Get<ShotRecord>(shot).Cast[0].Key));
    }

    [Fact]
    public void WhatAShotIsHeardToDoIsSilencedByAStepEach()
    {
        var s = Session();
        foreach (var kind in ShotHeardKind.All)
        {
            new ShotEdits(s, Pier).SetSilent(kind, true);
            Assert.True(kind.IsSilent(s.Plugins.Get<ShotRecord>(Pier).Silent!));
            Assert.Equal(1, ShotHeardKind.All.Count(k => k.IsSilent(s.Plugins.Get<ShotRecord>(Pier).Silent!)));
            new ShotEdits(s, Pier).SetSilent(kind, false);
            Assert.False(s.Plugins.GetJson(Pier)!.ContainsKey("silent"));
        }
        new ShotEdits(s, Pier).SetSilent("ada", true);
        Assert.True(s.Plugins.Get<ShotRecord>(Pier).Cast[0].Silent);
        s.Undo();
        Assert.False(s.Plugins.Get<ShotRecord>(Pier).Cast[0].Silent);
    }

    private static CinematicLanes Lanes(CinematicTimeline timeline)
    {
        var lanes = new CinematicLanes();
        lanes.SetWidth(1200);
        lanes.Show(timeline, sounds: CinematicSounds.SpotsOf(timeline, Lengths));
        return lanes;
    }

    [Fact]
    public void TheirLaneIsThereOnceTheresOne()
    {
        var (none, some) = (Lanes(Play(Shot(100))), Lanes(Play(Shot(300, 0, new CinematicSound(Bell, 0), new CinematicSound(Wind, 10), new CinematicSound(Bell, 60)))));
        Assert.Equal(0, none.HeightOf(CinematicLane.Sounds));
        Assert.Equal(none.TopOf(CinematicLane.Sounds), none.TopOf(CinematicLane.Music));
        // Two rows: the third comes once the first is over.
        Assert.Equal(2 * CinematicLanes.SoundHigh, some.HeightOf(CinematicLane.Sounds));
        Assert.Equal([0, 1, 0], Enumerable.Range(0, 3).Select(i => some.BarOf(Pick(0, i))!.Value.Row));
        Assert.Equal(some.TopOf(CinematicLane.Sounds) + some.HeightOf(CinematicLane.Sounds) + CinematicLanes.Gap, some.TopOf(CinematicLane.Music));
    }

    [Fact]
    public void ItsBarIsMovedAndStretched()
    {
        var t = Play(Shot(203, 0, new CinematicSound(Bell, 100), new CinematicSound(Wind, 20, 60)), Shot(203));
        var lanes = Lanes(t);
        var bar = lanes.BarOf(Pick(0, 0))!.Value;
        Assert.Equal((99, 149), (bar.First, bar.End));
        var (x, y, width, height) = lanes.PlaceOf(bar);
        Assert.Equal([CinematicPart.Start, CinematicPart.Body, CinematicPart.End], new[] { 0.01f, 0.5f, 0.99f }.Select(at => lanes.At(x + width * at, y + height / 2).Part));

        CinematicTiming Dragged(int at, CinematicPart part, int by)
        {
            var drag = new CinematicDrag(lanes, new CinematicHit(CinematicLane.Sounds, part, lanes.BarOf(Pick(0, at)), 0), lanes.X(300), 0);
            drag.To(lanes, lanes.X(300 + by), false);
            Assert.Equal(by != 0, drag.IsChange);
            return drag.Timing;
        }
        // Moved, one that plays once still does, and in the next shot it's that one's.
        Assert.Equal(new CinematicTiming(0, 110, 0), Dragged(0, CinematicPart.Body, 10));
        Assert.Equal(1, Dragged(0, CinematicPart.Body, 150).Shot);
        // By either end it goes on for so long.
        Assert.Equal(new CinematicTiming(0, 100, 80), Dragged(0, CinematicPart.End, 30));
        Assert.Equal(new CinematicTiming(0, 90, 60), Dragged(0, CinematicPart.Start, -10));
        Assert.Equal(new CinematicTiming(0, 20, 1), Dragged(1, CinematicPart.End, -200));
        Assert.Equal(new CinematicTiming(0, 100, 0), Dragged(0, CinematicPart.Body, 0));
    }
}
