using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Audio;

/// <summary>What a body's sounds keep between ticks: the request it latched, the surface last walked on and its two slots.</summary>
public sealed class BodyAudio
{
    /// <summary>The request its animation started with, latched on the animation's first frame (body <c>+0x16</c>).</summary>
    public int Request { get; internal set; }

    /// <summary>The collision surface last touched that has footsteps of its own, 3 or more (body <c>+0x102</c>).</summary>
    public int Surface { get; internal set; }

    /// <summary>
    /// The spell its next cast plays (body <c>+0x72A</c> and <c>+0x72C</c>, <c>Player.SetCastSound</c>, <c>0x80065BFC</c>): played on
    /// the first tick its request is the cast's (5), then cleared. Only combat sets it.
    /// </summary>
    public RecordId? Cast { get; set; }

    /// <summary>
    /// What its wielded weapon plays for a key that names no sound of its own (<c>AudioKeys.WeaponSound</c>, <c>0x800876E8</c>): only
    /// in combat, and none for a weapon without a model.
    /// </summary>
    public IReadOnlyList<RecordId>? Weapon { get; set; }

    internal readonly SoundHandle[] Slots = new SoundHandle[2];
    internal int Slot;
}

/// <summary>
/// Bodies' footsteps and voices (<c>audiokey.cpp</c>, <c>AudioKeys.ProcessPlayer</c>, 1.0 <c>0x80053560</c>): each tick,
/// after a body's animation has stepped, the key that its request and frame reach plays, heard within 30 of what the
/// camera looks at (docs/systems/audio.md). <paramref name="footsteps"/> finds a body's footsteps record by its ID, or none.
/// </summary>
public sealed class AudioKeys(ISoundOutput audio, Func<RecordId, FootstepsRecord?> footsteps, IRandom random)
{
    /// <summary>Bodies' sounds over a plugin set's footsteps records.</summary>
    public AudioKeys(ISoundOutput audio, PluginSet plugins, IRandom random)
        : this(audio, id => plugins.TryGet<FootstepsRecord>(id), random)
    {
    }

    private readonly Dictionary<RecordId, FootstepsRecord?> _footsteps = [];

    /// <summary>
    /// What the bodies' sounds play through: the game's audio, or something that takes them in its place, as a battle's recording will
    /// (Start Early). Every call a body's key makes goes through it, and none reads back how far the mixer has got.
    /// </summary>
    public ISoundOutput Output { get; set; } = audio;

    /// <summary>
    /// How far from what the camera looks at a body is heard: the port's one fall to nothing, the user's fix of the
    /// original's two (<c>Audio.VolumeAndPan</c>'s 15, which wraps loud again to 30; <see cref="VolumeAndPan"/>).
    /// </summary>
    public const float Hearing = 30;

    /// <summary>How far a body's pan swings to the full side (<c>Audio.VolumeAndPan</c>'s 15).</summary>
    public const float PanReach = 15;

    /// <summary>How far from what the camera looks at bodies are stepped at all (<c>Players+0x68</c>).</summary>
    public const float Reach = 50;

    /// <summary>1.0's number for an animation's whole length (<c>0x800D205C</c>), a key's <see cref="SoundKey.At"/> of 1.</summary>
    public const float WholeFrac = SoundKey.Whole;

    /// <summary>The camera's eye, which sounds pan from, set before bodies step.</summary>
    public Vector3 Eye { get; set; }

    /// <summary>What the camera looks at, which bodies are heard from (<c>Camera.Listener+0xC</c>).</summary>
    public Vector3 Aim { get; set; }

    /// <summary>
    /// A body's animation that plays its sounds as it steps: each step of the animation is a tick of
    /// <c>ProcessPlayers</c>' loop.
    /// </summary>
    public IRootMotion Sounding(IRootMotion animation, BodyAudio body, BodySounds? profile, CollisionSphere sphere) =>
        animation is IActorMotion actor ? Sounding(actor, body, profile, sphere) : animation;

    /// <inheritdoc cref="Sounding(IRootMotion, BodyAudio, BodySounds?, CollisionSphere)"/>
    public IActorMotion Sounding(IActorMotion animation, BodyAudio body, BodySounds? profile, CollisionSphere sphere) =>
        new SoundingMotion(this, animation, body, profile, sphere);

    /// <summary>
    /// A body's tick, after its animation stepped (<c>ProcessPlayers</c>, <c>AudioKeys.ProcessPlayer</c>).
    /// </summary>
    /// <param name="body">What the body's sounds keep.</param>
    /// <param name="profile">Its entity's sounds, or null for none.</param>
    /// <param name="request">The request its animation was stepped toward.</param>
    /// <param name="frame">Its animation's frame after the step, from 1 (<see cref="Actors.ActorStateMachine.Clock"/>).</param>
    /// <param name="length">Its animation's length in frames.</param>
    /// <param name="surface">The surface its sphere touches, 0 if none.</param>
    /// <param name="of">The animation, for where in it its feet come down, if it says.</param>
    public void Process(BodyAudio body, BodySounds? profile, int request, int frame, int length, Vector3 position, int surface,
        Vector3 eye, Vector3 aim, IActorMotion? of = null)
    {
        Keying = body;
        try
        {
            Keys(body, profile, request, frame, length, position, surface, eye, aim, of);
        }
        finally
        {
            Keying = null;
        }
    }

    /// <summary>
    /// The body whose keys are being processed, while they are: what a recording of a battle tells each sound's owner by (Start Early).
    /// </summary>
    public BodyAudio? Keying { get; private set; }

    private void Keys(BodyAudio body, BodySounds? profile, int request, int frame, int length, Vector3 position, int surface,
        Vector3 eye, Vector3 aim, IActorMotion? of)
    {
        if (frame == 1)
            body.Request = request;
        if (surface >= 3)
            body.Surface = surface;
        if (Vector3.Distance(position, aim) > Reach)
            return;
        var (volume, pan) = VolumeAndPan(position, eye, aim);
        if (volume == 0 || profile is null)
            return;

        if (Footsteps(profile) is { } kind && kind.Surfaces.ElementAtOrDefault(body.Surface) is { } steps)
        {
            var stepVolume = (byte)(int)(volume * (double)kind.Loudness);
            if (stepVolume != 0)
            {
                foreach (var key in steps.Keys)
                {
                    if (Steps(key, body.Request, frame, length, of))
                        Play(body, key.Sounds, stepVolume, pan);
                }
            }
        }

        foreach (var key in profile.Keys)
        {
            if (!Reached(key, body.Request, frame, length))
                continue;
            // A key with no sounds of its own plays the weapon's, which only combat has (AudioKeys.WeaponSound); with none, nothing.
            var choices = key.Sounds.Count > 0 ? key.Sounds : body.Weapon;
            if (choices is { Count: > 0 })
                Play(body, choices, volume, pan);
            break;
        }

        // AudioKeys.PlaySpellCast (0x800534BC): the cast's sound on the first tick the body's latched request is the cast's.
        if (body.Cast is { } cast && body.Request == EntityBody.CastRequest)
        {
            Play(body, [cast], volume, pan);
            body.Cast = null;
        }
    }


    private FootstepsRecord? Footsteps(BodySounds profile)
    {
        if (profile.Footsteps is not { } id)
            return null;
        if (!_footsteps.TryGetValue(id, out var kind))
            _footsteps[id] = kind = footsteps(id);
        return kind;
    }

    private sealed class SoundingMotion(AudioKeys keys, IActorMotion animation, BodyAudio body, BodySounds? profile, CollisionSphere sphere)
        : IActorMotion
    {
        public int StateLength => animation.StateLength;

        public int Frame => animation.Frame;

        public int State => animation.State;

        public bool Entered => animation.Entered;

        public void Restart() => animation.Restart();

        public float Tick(int request)
        {
            var forward = animation.Tick(request);
            keys.Process(body, profile, request, animation.Frame, animation.StateLength, sphere.Position,
                sphere.Touching ? sphere.Surface : 0, keys.Eye, keys.Aim, animation);
            return forward;
        }

        public IReadOnlyList<float>? StepsIn(int request) => animation.StepsIn(request);
    }

    /// <summary>Whether a key fires: its request's animation at its frame, at least the first.</summary>
    public static bool Reached(SoundKey key, int request, int frame, int length)
    {
        if (Requests.Number(key.Request) != request)
            return false;
        var target = (ushort)(int)(key.Frac / WholeFrac * length);
        return frame == (target == 0 ? 1 : target);
    }

    /// <summary>Whether a footstep's key fires: where the actor's own feet come down, if it says (<see cref="IActorMotion.StepsIn"/>), else where the key does.</summary>
    internal static bool Steps(SoundKey key, int request, int frame, int length, IActorMotion? of) => Requests.Number(key.Request) == request && of?.StepsIn(request) is { } falls
        ? falls.Any(f => AnimationShare.Tick(f, length) == frame) : Reached(key, request, frame, length);

    /// <summary>
    /// A body's loudness and pan (<c>Audio.VolumeAndPan</c>, 1.0 <c>0x8004EB90</c>), as bytes. The original's loudness falls
    /// to nothing at 15 from what the camera looks at and, unclamped, wraps loud again to 30, its pan wrapping with it; the
    /// port's, the user's fix, falls once, from full to nothing at <see cref="Hearing"/>, 30, about as far as the original's
    /// is heard, and its pan is the original's to 15 and full past it.
    /// </summary>
    public static (byte Volume, byte Pan) VolumeAndPan(Vector3 position, Vector3 eye, Vector3 aim)
    {
        var distance = Vector3.Distance(position, aim);
        var loudness = MathF.Max(AudioLevels.Loudness(distance, Hearing), 0);
        var pan = AudioLevels.Pan(position, eye, aim, MathF.Max(AudioLevels.Loudness(distance, PanReach), 0));
        return (AudioLevels.LoudnessByte(loudness), AudioLevels.PanByte(pan));
    }

    /// <summary>
    /// <c>AllocPlayerAudio</c> (1.0 <c>0x80012610</c>): one of the sounds at random, in the slot after the last, stopping
    /// what played there, once, at the sound volume, where the body is now.
    /// </summary>
    private void Play(BodyAudio body, IReadOnlyList<RecordId> choices, byte volume, byte pan) => Play(body, choices[(int)random.Below((uint)choices.Count)], volume, pan);

    private void Play(BodyAudio body, RecordId sequence, byte volume, byte pan, int durationMs = -1)
    {
        var scaled = (byte)(int)(volume * Output.SoundVolume);
        body.Slot ^= 1;
        Output.Stop(body.Slots[body.Slot]);
        body.Slots[body.Slot] = scaled == 0 ? default : Output.Start(sequence, scaled, pan, loop: false, durationMs);
    }

    /// <summary>
    /// Plays a sound that something someone does makes, the port's own (docs/systems/wanderers.md#errands): from where they are, as loud and as far to the side as their voice would be, for the five seconds
    /// a script's lasts, or a mod's file to its end.
    /// </summary>
    public void Sound(BodyAudio body, RecordId sequence, Vector3 position)
    {
        var (volume, pan) = VolumeAndPan(position, Eye, Aim);
        Play(body, sequence, volume, pan, Output is GameAudio game && game.IsRecording(sequence) ? -1 : ErrandMs);
    }

    private const int ErrandMs = 5000;
}
