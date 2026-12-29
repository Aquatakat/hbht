using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Audio;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.AudioData;

namespace HBHT.Core.Tests;

public class AudioKeysTests
{
    private static readonly RecordId Step = RecordId.Hex(RecordTypes.Sequence, 1), Ouch = RecordId.Hex(RecordTypes.Sequence, 2);

    private const int Walk = 2, Hurt = 7, Grass = 4;

    private static FootstepsRecord Sounds()
    {
        var surfaces = Enumerable.Range(0, 26)
            .Select(s => new FootstepSurface(null, s == Grass ? new SoundKey(1, RecordIds.Request(Walk), [Step]) : null, null)).ToList();
        return new FootstepsRecord(Kind, 0.5f, surfaces);
    }

    private static (AudioKeys Keys, GameAudio Audio) Make()
    {
        var bank = AudioData.Bank();
        bank.Add(Step, LongNote());
        bank.Add(Ouch, LongNote());
        var audio = new GameAudio(bank, 44100);
        return (new AudioKeys(audio, id => id == Kind ? Sounds() : null, new Lcg()), audio);
    }

    private static readonly RecordId Kind = RecordId.Decimal(RecordTypes.Footsteps, 1);

    private static readonly BodySounds Profile = new(Kind, [new SoundKey(0.5, RecordIds.Request(Hurt), [Ouch])]);

    private static bool Heard(GameAudio audio)
    {
        var frames = new short[2 * 441];
        audio.Render(frames);
        return frames.Any(f => f != 0);
    }

    [Fact]
    public void AKeyFiresOnTheFrameItsFracReachesForTheRequestLatchedOnTheFirstFrame()
    {
        // Half of a 20-frame animation is frame 10.
        Assert.False(AudioKeys.Reached(new SoundKey(0.5, RecordIds.Request(Hurt), []), Hurt, 9, 20));
        Assert.True(AudioKeys.Reached(new SoundKey(0.5, RecordIds.Request(Hurt), []), Hurt, 10, 20));
        Assert.False(AudioKeys.Reached(new SoundKey(0.5, RecordIds.Request(Hurt), []), Walk, 10, 20));
        // A frac of 0 is the first frame, and the whole is the last.
        Assert.True(AudioKeys.Reached(new SoundKey(0, RecordIds.Request(Hurt), []), Hurt, 1, 20));
        Assert.True(AudioKeys.Reached(new SoundKey(1, RecordIds.Request(Hurt), []), Hurt, 20, 20));

        var (keys, audio) = Make();
        var body = new BodyAudio();
        // The request changed mid-animation, so it isn't latched until the animation starts again.
        keys.Process(body, Profile, Hurt, 10, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.False(Heard(audio));
        keys.Process(body, Profile, Hurt, 1, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        keys.Process(body, Profile, Hurt, 10, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.True(Heard(audio));
    }

    /// <summary>An actor that says where in its walk its feet come down is heard there, each of them, and not where the key says.</summary>
    [Fact]
    public void AnActorsOwnStepsAreHeardWhereTheyFall()
    {
        var key = new SoundKey(1, RecordIds.Request(Walk), [Step]);
        int[] Heard(IActorMotion? of, int request = Walk) => [.. Enumerable.Range(1, 20).Where(f => AudioKeys.Steps(key, request, f, 20, of))];
        Assert.Equal([20], Heard(null));
        Assert.Equal([20], Heard(new Stepping(null)));
        Assert.Equal(2, Heard(new Stepping([0.25f, 0.75f])).Length);
        Assert.Empty(Heard(new Stepping([0.25f, 0.75f]), Hurt));
        Assert.Empty(Heard(new Stepping([])));
    }

    private sealed class Stepping(IReadOnlyList<float>? steps) : IActorMotion
    {
        public int StateLength => 20;

        public int Frame => 1;

        public int State => 0;

        public bool Entered => false;

        public void Restart()
        {
        }

        public float Tick(int request) => 0;

        public IReadOnlyList<float>? StepsIn(int request) => steps;
    }

    // AudioKeys.PlaySpellCast (0x800534BC): the spell Player.SetCastSound named plays on the first tick the body's request is the
    // cast's, then is forgotten.
    [Fact]
    public void ACastsSoundPlaysOnceAsTheCastersRequestIsTheCasts()
    {
        var (keys, audio) = Make();
        var body = new BodyAudio { Cast = Ouch };

        keys.Process(body, Profile, Walk, 3, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.False(Heard(audio));
        Assert.Equal(Ouch, body.Cast);
        // AudioKeys.PlaySpellCast compares the latched request (+0x16), which takes the cast's on the cast's first frame.
        keys.Process(body, Profile, EntityBody.CastRequest, 4, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.False(Heard(audio));
        keys.Process(body, Profile, EntityBody.CastRequest, 1, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.True(Heard(audio));
        Assert.Null(body.Cast);
    }

    // AudioKeys.PlayEntityKey: a key with no sounds of its own plays the weapon's (AudioKeys.WeaponSound), and with none, nothing,
    // and no later key either.
    [Fact]
    public void AnErrandsSoundIsHeardFromWhereItsMadeForFiveSecondsAndNotFromAfar()
    {
        var (keys, audio) = Make();
        (keys.Eye, keys.Aim) = (new Vector3(0, 0, 5), Vector3.Zero);
        keys.Sound(new BodyAudio(), Ouch, new Vector3(0, 0, -500));
        Assert.False(Heard(audio));
        keys.Sound(new BodyAudio(), Ouch, Vector3.Zero);
        Assert.True(Heard(audio));
        audio.Render(new short[2 * 44100 * 6]);
        Assert.False(Heard(audio));
    }

    [Fact]
    public void AKeyWithNoSoundsPlaysTheWeaponsAndWithoutAWeaponNothing()
    {
        var swing = new BodySounds(Kind, [new SoundKey(0, RecordIds.Request(12), []), new SoundKey(0, RecordIds.Request(12), [Step])]);
        var (keys, audio) = Make();
        var body = new BodyAudio();
        keys.Process(body, swing, 12, 1, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.False(Heard(audio));

        body.Weapon = [Ouch];
        keys.Process(body, swing, 12, 1, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.True(Heard(audio));
    }

    [Fact]
    public void FootstepsGoByTheLastSurfaceWithStepsOfItsOwn()
    {
        var (keys, audio) = Make();
        var body = new BodyAudio();
        keys.Process(body, Profile, Walk, 1, 20, Vector3.Zero, Grass, new Vector3(0, 0, 5), Vector3.Zero);
        // A wall (surface 1) and leaving the ground (0) keep the grass.
        keys.Process(body, Profile, Walk, 19, 20, Vector3.Zero, 1, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.Equal(Grass, body.Surface);
        Assert.False(Heard(audio));
        keys.Process(body, Profile, Walk, 20, 20, Vector3.Zero, 0, new Vector3(0, 0, 5), Vector3.Zero);
        Assert.True(Heard(audio));
    }

    [Fact]
    public void LoudnessFallsOnceToNothingAt30()
    {
        // The original's falls to nothing at 15 and wraps loud again to 30, (int)(−1/3 × 255)'s low byte 171 at 20; the
        // port's, the user's fix, falls once across the 30.
        Assert.Equal(255, AudioKeys.VolumeAndPan(Vector3.Zero, new Vector3(0, 0, 5), Vector3.Zero).Volume);
        Assert.Equal(127, AudioKeys.VolumeAndPan(new Vector3(0, 0, -15), new Vector3(0, 0, 5), Vector3.Zero).Volume);
        // A third in single precision is a hair under, so it truncates to 84.
        Assert.Equal(84, AudioKeys.VolumeAndPan(new Vector3(0, 0, -20), new Vector3(0, 0, 5), Vector3.Zero).Volume);
        Assert.Equal(0, AudioKeys.VolumeAndPan(new Vector3(0, 0, -30), new Vector3(0, 0, 5), Vector3.Zero).Volume);
        Assert.Equal(0, AudioKeys.VolumeAndPan(new Vector3(0, 0, -40), new Vector3(0, 0, 5), Vector3.Zero).Volume);
    }

    [Fact]
    public void PanIsTheOriginalsTo15AndFullPastIt()
    {
        // Straight right of the camera, which looks along −z from (0, 0, 5) at the origin: the pan swings by distance / 15.
        var eye = new Vector3(0, 0, 5);
        Assert.Equal(AudioLevels.PanByte(AudioLevels.Pan(new Vector3(6, 0, 5), eye, Vector3.Zero, AudioLevels.Loudness(Vector3.Distance(new Vector3(6, 0, 5), Vector3.Zero), 15))),
            AudioKeys.VolumeAndPan(new Vector3(6, 0, 5), eye, Vector3.Zero).Pan);
        // Past 15 the original's wraps to the other side; the port's stays at the full side.
        var right = AudioKeys.VolumeAndPan(new Vector3(25, 0, 5), eye, Vector3.Zero).Pan;
        var left = AudioKeys.VolumeAndPan(new Vector3(-25, 0, 5), eye, Vector3.Zero).Pan;
        Assert.True(right > 127 && left < 127, $"{right} and {left}");
        Assert.InRange(left, 254 - right, 256 - right);
    }
}
