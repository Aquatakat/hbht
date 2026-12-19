using System.Numerics;
using HBHT.Core.Audio;
using HBHT.Core.MapObjects;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.AudioData;

namespace HBHT.Core.Tests;

public class MapSoundsTests
{
    private static readonly RecordId Tune = RecordId.Hex(RecordTypes.Sequence, 1), Song = RecordId.Hex(RecordTypes.Sequence, 2);

    private static GameAudio Audio()
    {
        var bank = AudioData.Bank();
        bank.Add(Tune, LongNote());
        bank.Add(Song, LongNote());
        return new GameAudio(bank, 44100);
    }

    private static SoundObject Sound(int index, SoundFlags flags, RecordId? sequence = null, int minWait = 0, int maxWait = 0) =>
        new(index, new Vector3(0, 0, 0), 10, null, sequence ?? Tune, 1, minWait, maxWait, flags);

    private static LoadedMap Map(ChunkKey key, params SoundObject[] sounds) =>
        LoadedMap.Activate(TestChunk.Of(Chunk(0, "A01"), sounds), key, ItemData.Flags(), new MapObjectMemory(BattleData.Memory), Kinds.Container, ItemData.NewParty(), new Lcg());

    private static readonly Vector3 Eye = new(0, 5, 20);

    [Fact]
    public void ASoundPlaysWithinItsRadiusOfThePlayerAndStopsOutsideIt()
    {
        var audio = Audio();
        var sounds = new MapSounds(audio, new Lcg(), _ => true);
        sounds.Load(Map(Worlds.Chunk(0), Sound(0, SoundFlags.None)));
        sounds.Step(new Vector3(20, 0, 0), Eye, new Vector3(20, 0, 0));
        Assert.Equal(0, sounds.Playing);

        sounds.Step(new Vector3(5, 0, 0), Eye, new Vector3(5, 0, 0));
        Assert.Equal(1, sounds.Playing);

        // Its fade was its loudness, half at 5 of 10, which falls 1/90 a tick before it stops.
        for (var i = 0; i < 40; i++)
            sounds.Step(new Vector3(20, 0, 0), Eye, new Vector3(20, 0, 0));
        Assert.Equal(1, sounds.Playing);
        for (var i = 0; i < 10; i++)
            sounds.Step(new Vector3(20, 0, 0), Eye, new Vector3(20, 0, 0));
        Assert.Equal(0, sounds.Playing);
    }

    [Fact]
    public void ASoundWhoseFlagsDontHoldWaitsUntilTheyDo()
    {
        var audio = Audio();
        var there = false;
        var sounds = new MapSounds(audio, new Lcg(), _ => there);
        sounds.Load(Map(Worlds.Chunk(0), Sound(0, SoundFlags.NoFalloff)));
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(0, sounds.Playing);
        there = true;
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);
    }

    [Fact]
    public void ASoundStoppedAsItsChunkIsGatedAgainStaysQuietTillItsFlagsHold()
    {
        var audio = Audio();
        var there = true;
        var sounds = new MapSounds(audio, new Lcg(), _ => there);
        var (gone, kept) = (Sound(0, SoundFlags.Loop), Sound(1, SoundFlags.Loop));
        var map = Map(Worlds.Chunk(0), gone, kept);
        sounds.Load(map);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(2, sounds.Playing);
        there = false;
        sounds.Stop(map, gone);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        // 1.0 weighs a sound's flags only as it starts, so the other plays on.
        Assert.Equal(1, sounds.Playing);
        there = true;
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(2, sounds.Playing);
    }

    [Fact]
    public void ARepeatingSoundStartsAtOnceAndAgainAfterItsWait()
    {
        var audio = Audio();
        var sounds = new MapSounds(audio, new Lcg(), _ => true);
        sounds.Load(Map(Worlds.Chunk(0), Sound(0, SoundFlags.Repeat, minWait: 60, maxWait: 60)));
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);
        // A second's wait, in ticks; then it's cut and started again.
        for (var i = 0; i < 60; i++)
            sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);
    }

    [Fact]
    public void MusicPlaysOnIntoTheNextChunkThatHasTheSame()
    {
        var audio = Audio();
        var sounds = new MapSounds(audio, new Lcg(), _ => true);
        var first = Map(Worlds.Chunk(0), Sound(0, SoundFlags.Music | SoundFlags.Loop | SoundFlags.NoFalloff, Song));
        sounds.Load(first);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);

        sounds.Unload(first);
        sounds.Load(Map(Worlds.Chunk(1), Sound(0, SoundFlags.Music | SoundFlags.Loop | SoundFlags.NoFalloff, Song)));
        for (var i = 0; i < 5; i++)
            sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);
    }

    [Fact]
    public void MusicNoChunkTakesUpStopsAfterTwoTicks()
    {
        var audio = Audio();
        var sounds = new MapSounds(audio, new Lcg(), _ => true);
        var first = Map(Worlds.Chunk(0), Sound(0, SoundFlags.Music | SoundFlags.Loop | SoundFlags.NoFalloff, Song));
        sounds.Load(first);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        sounds.Unload(first);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(1, sounds.Playing);
        sounds.Step(Vector3.Zero, Eye, Vector3.Zero);
        Assert.Equal(0, sounds.Playing);
    }

    [Fact]
    public void ASoundToTheCamerasRightPansRight()
    {
        // Looking along −Z, +X is to the right.
        Assert.True(AudioLevels.Pan(new Vector3(5, 0, 0), new Vector3(0, 0, 10), Vector3.Zero, 0) > 0);
        Assert.True(AudioLevels.Pan(new Vector3(-5, 0, 0), new Vector3(0, 0, 10), Vector3.Zero, 0) < 0);
    }
}
