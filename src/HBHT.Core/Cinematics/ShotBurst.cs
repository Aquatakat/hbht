using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Combat;
using HBHT.Core.Lights;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Where an effect's own actor is on a tick, and how it's posed.</summary>
/// <param name="State">The state its scene is posed by, or −1 for one that nothing moves.</param>
/// <param name="Clock">How far into it, from 1.</param>
public readonly record struct ShotEffectPose(Vector3 Position, float Turn, float Scale, int State, int Clock);

/// <summary>
/// An effect that's put in a composed shot (docs/systems/cinematics.md#effects): a spell's or a flask's actor with what burns on it, an explosion, or emitters by themselves, at a place or on one of the cast, over and over for as long
/// as it's said to go on.
/// </summary>
public sealed class ShotBurst : ShotRun, IParticleAnchor
{
    /// <summary>The furthest before the shot that one is played from, a minute.</summary>
    public const int Earliest = -60 * Cadence.TicksPerSecond;

    // As long as anything's life may be, which is a short.
    private const int Longest = 30000;

    // How high up someone their head and their middle are, for what's to come from there where they've no such place, or there's no one.
    private const float HeadHigh = 1.6f, MiddleHigh = 0.9f;
    private const int HeadLocator = 3;

    private readonly Vector3 _origin;
    private readonly ShotActor? _on, _toward;
    private readonly float _scale;
    private readonly ExplosionRecord? _explosion;
    private readonly EmittersRecord? _emitters;
    private readonly int _state = -1;
    private readonly int? _end;
    private readonly List<Light> _lights = [];

    // The emitters of the fire that stays, and those thrown out, by slot.
    private int _fire = -1;
    private readonly List<int> _thrown = [];
    private int _now;

    /// <summary>A light that it gives, from one tick and till another.</summary>
    private sealed class Light(int from, int to, ExplosionLight look, float scale, int? thrown)
    {
        private readonly Lcg _drift = new();
        private PointLight? _light;
        private int _at;

        public int? Thrown => thrown;

        public bool IsLit(int tick) => tick >= from && tick < to;

        public PointLight At(int tick, Vector3 position)
        {
            if (_light is null || from + _at > tick)
            {
                (_light, _at) = (new PointLight(position, look.Radius * scale, look.Kind, look.Period, look.From, look.To), 0);
                _drift.Seed = (uint)(from + (thrown ?? -1) * 7919 + 104729);
            }
            for (; from + _at < tick; _at++)
                _light.Step(1, _drift);
            _light.Position = position;
            return _light;
        }
    }

    internal ShotBurst(PluginSet plugins, PluginSet assets, ShotEffect effect, ShotActor? on, ShotActor? toward, Vector3 origin, CollisionWorld? world)
        : base(Math.Max(Earliest, effect.Tick), SeedOf(effect.Key), world)
    {
        (Effect, _on, _toward, _origin) = (effect, on, toward, origin);
        _scale = effect.Scale is { } scale and > 0 && float.IsFinite(scale) ? scale : 1;
        _end = effect.Length is { } length ? (int)Math.Min(int.MaxValue, (long)effect.Tick + Math.Max(1, length)) : null;
        switch (effect.Effect.Type)
        {
            case RecordTypes.Explosion:
                _explosion = plugins.TryGet<ExplosionRecord>(effect.Effect) is { } explosion ? Scaled(explosion, _scale) : null;
                break;
            case RecordTypes.Emitters:
                _emitters = plugins.TryGet<EmittersRecord>(effect.Effect) is { } emitters ? Scaled(emitters, _scale) : null;
                Own = OwnOf(_emitters);
                break;
            case RecordTypes.Actor when plugins.TryGet<ActorRecord>(effect.Effect) is { } actor:
                Actor = actor;
                _emitters = plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(actor.Scene)) is { } its ? Scaled(its, _scale) : null;
                if (ActorMotion.AsDrawn(assets, actor, new Lcg(0)) is { } motion && actor.StateFor(Battle.CastRequest) is { } state)
                {
                    (Motion, _state, Own) = (motion, state, motion.Machine.Length(state));
                }
                break;
        }
        if (_explosion is { } its2)
        {
            Own = OwnOf(effect, its2);
            var fire = Math.Min(Longest, _end - First ?? its2.Fire.Ticks);
            if (effect.Part != ShotEffectPart.Burst)
                _lights.Add(new Light(First, First + fire, its2.Fire.Light, _scale, null));
            if (effect.Part is null)
                _lights.AddRange(Enumerable.Range(0, its2.Thrown.Count).Select(i => new Light(First, First + its2.Thrown.Ticks, its2.Fire.Light, _scale, i)));
            if (effect.Part != ShotEffectPart.Fire)
            {
                for (var at = effect.Tick; at == effect.Tick || Repeats && at < _end; at += Math.Max(1, Own))
                    _lights.Add(new Light(at, Math.Min(_end ?? int.MaxValue, at + its2.Burst.LightTicks), its2.Burst.Light, _scale, null));
            }
        }
    }

    /// <summary>What it is.</summary>
    public ShotEffect Effect { get; }

    /// <summary>Its own actor, or null where it has none.</summary>
    public ActorRecord? Actor { get; }

    /// <summary>What its actor's animations are, for posing it by.</summary>
    public ActorMotion? Motion { get; }

    /// <summary>How many ticks it goes on for once through.</summary>
    public int Own { get; }

    /// <summary>Whether it's over by itself sooner than it's to be, and so begins again.</summary>
    private bool Repeats => _end is not null && Own > 0 && (_explosion is null || Effect.Part == ShotEffectPart.Burst);

    /// <summary>The ticks that it begins on: the one it's put on, and each that it begins again on.</summary>
    internal IEnumerable<int> Begins
    {
        get
        {
            for (var at = (long)Effect.Tick; at == Effect.Tick || Repeats && at < _end; at += Math.Max(1, Own))
                yield return (int)at;
        }
    }

    /// <summary>The tick from which no more of it comes: what's in the air may be seen for a while yet.</summary>
    public int End => EndOf(Effect, _explosion, Own);

    private static int EndOf(ShotEffect effect, ExplosionRecord? explosion, int own) =>
        effect.Length is { } length ? (int)Math.Min(int.MaxValue, (long)effect.Tick + Math.Max(1, length)) : effect.Tick + (explosion is not null && effect.Part is null ? Math.Max(explosion.Fire.Ticks, own) : own);

    /// <summary>The same of one that isn't played.</summary>
    /// <param name="ownOf">How many ticks an actor's effect goes on for, which its animation has to be read for.</param>
    internal static int EndOf(PluginSet plugins, ShotEffect effect, Func<ActorRecord, int> ownOf)
    {
        var explosion = effect.Effect.Type == RecordTypes.Explosion ? plugins.TryGet<ExplosionRecord>(effect.Effect) : null;
        return EndOf(effect, explosion, effect.Length is not null ? 0 : effect.Effect.Type switch
        {
            RecordTypes.Explosion => OwnOf(effect, explosion),
            RecordTypes.Emitters => OwnOf(plugins.TryGet<EmittersRecord>(effect.Effect)),
            RecordTypes.Actor when plugins.TryGet<ActorRecord>(effect.Effect) is { } actor => ownOf(actor),
            _ => 0,
        });
    }

    private static int OwnOf(ShotEffect effect, ExplosionRecord? explosion) => explosion is null ? 0 : effect.Part == ShotEffectPart.Fire ? explosion.Fire.Ticks : explosion.Burst.Ticks;

    private static int OwnOf(EmittersRecord? emitters) => emitters?.Emitters.Select(e => e.Delay + e.Lifetime).DefaultIfEmpty(0).Max() ?? 0;

    /// <summary>Whether whoever it's on is there, or it's on no one.</summary>
    public bool IsThere => _on?.IsThere ?? Effect.On is null;

    /// <summary>Whom it's on and goes to, which an effect is made again for where they are.</summary>
    internal bool IsOf(ShotEffect effect, ShotActor? on, ShotActor? toward) => Effect == effect && _on == on && _toward == toward;

    // By its key, so that it's the same whatever others there are; string's own hash is another in each run of the program.
    private static uint SeedOf(string? key) => (key ?? "").Aggregate(2166136261u, (hash, c) => (hash ^ c) * 16777619u);

    // ---- Where it is -----------------------------------------------------------------------------------------------------

    /// <summary>Where it is on a tick, in the map set, and the way it's turned.</summary>
    public (Vector3 At, float Turn) PlaceAt(int tick)
    {
        if (_on is not { } on)
            return (_origin + (Effect.Position ?? Vector3.Zero), 0);
        var pose = on.At(tick);
        var turn = MathF.Atan2(pose.Heading.X, pose.Heading.Y);
        return (pose.Feet + Vector3.Transform(Effect.Position ?? Vector3.Zero, Matrix4x4.CreateRotationY(turn)), turn);
    }

    /// <summary>What it says of where it is, to be at a place in the map set on a tick: from where the shot's coordinates start, or from whom it's on as they're turned.</summary>
    public Vector3 PositionFor(Vector3 place, int tick)
    {
        if (_on is not { } on)
            return place - _origin;
        var pose = on.At(tick);
        return Vector3.Transform(place - pose.Feet, Matrix4x4.CreateRotationY(-MathF.Atan2(pose.Heading.X, pose.Heading.Y)));
    }

    private protected override Vector3 JumpAt(int tick) => IsThere ? _on?.JumpAt(tick) ?? Vector3.Zero : Vector3.Zero;

    /// <summary>How its own actor is on a tick, or null while there's nothing of it to be seen.</summary>
    public ShotEffectPose? PoseAt(int tick)
    {
        if (Actor is null || !IsThere || tick < Effect.Tick || tick >= End && (_end is not null || Emitters == 0))
            return null;
        var (at, turn) = PlaceAt(tick);
        return new ShotEffectPose(at, turn, _scale, _state, ClockAt(tick));
    }

    /// <summary>How far into its animation it is, from 1, where it stays once it's through.</summary>
    private int ClockAt(int tick) => Own <= 0 ? 1 : Repeats ? (tick - Effect.Tick) % Own + 1 : Math.Clamp(tick - Effect.Tick + 1, 1, Own);

    public bool Alive => true;

    /// <summary>
    /// Where one of its emitters comes from: its own scene's place for it, or that of whom it's on, or of whom it goes to, as a spell's does. Where there's no such place it's about as high as it would be on someone.
    /// </summary>
    public bool TryLocator(ParticleLocator locator, out Matrix4x4 world)
    {
        var (at, turn) = PlaceAt(_now);
        world = Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(at);
        if (Actor is null)
        {
            // Emitters by themselves are where they're put, whichever place they'd have on a scene, and go where they're to.
            if (locator.Scene == 2 && _toward is { IsThere: true } to)
                world = Matrix4x4.CreateTranslation(to.AimAt(_now));
            return true;
        }
        if (locator.Scene == 0)
        {
            if (locator.Index is < 0 or >= SceneSkeleton.Locators || Motion?.LocatorAt(locator.Index, _state, ClockAt(_now)) is not { } own)
                return false;
            world = own * Matrix4x4.CreateScale(_scale) * world;
            return true;
        }
        var body = locator.Scene == 1 ? _on : _toward ?? _on;
        if (body is { IsThere: true } && body.Locator(_now, locator.Index) is { } its)
        {
            world = its;
            return true;
        }
        if (locator.Scene == 2 && _toward is { IsThere: true } other)
            world = Matrix4x4.CreateTranslation(other.At(_now).Feet);
        world = Matrix4x4.CreateTranslation(0, (locator.Index == HeadLocator ? HeadHigh : MiddleHigh) * _scale, 0) * world;
        return true;
    }

    // ---- Playing it ------------------------------------------------------------------------------------------------------

    private protected override void Play(int tick)
    {
        _now = tick;
        if (!IsThere)
            return;
        var since = tick - Effect.Tick;
        // The frame it begins on, or begins again: a frame has two ticks, and it may be either's.
        var into = Repeats ? since % Own : since;
        var begins = into >= 0 && into < Cadence.FrameTicks && (_end is not { } end || tick < end);
        if (begins)
            Begin(tick == First);
        if (_end is { } over && tick >= over && tick - over < Cadence.FrameTicks)
        {
            foreach (var e in Head.Emitters)
            {
                // Of a burst there's no more to come already, and what's flung out goes on falling.
                if (!e.InUse || e.Life <= 0)
                    continue;
                if (e.Delay > 0)
                    Head.Free(e);
                else if (e.Spawn is not null)
                    e.Life = 0;
            }
        }
        if (_fire >= 0 && Head.Emitters[_fire] is { InUse: true } fire)
            fire.Position = PlaceAt(tick).At;
        Head.Frame(Cadence.FrameTicks);
    }

    private void Begin(bool isFirst)
    {
        var (at, _) = PlaceAt(_now);
        if (_explosion is { } explosion)
        {
            // Its lights are worked out by themselves.
            var none = new DynamicLights();
            if (Effect.Part != ShotEffectPart.Burst && isFirst)
                _fire = Explosion.Fire(Head, none, at, explosion.Fire.Growth, Math.Min(Longest, _end - First ?? explosion.Fire.Ticks), null, explosion)?.Slot ?? -1;
            if (Effect.Part is null && isFirst)
            {
                for (var i = 0; i < explosion.Thrown.Count; i++)
                {
                    if (Explosion.Fire(Head, none, at, explosion.Thrown.Growth, explosion.Thrown.Ticks, explosion.Thrown, explosion) is not { } thrown)
                        continue;
                    thrown.Sphere!.Gravity *= _scale;
                    _thrown.Add(thrown.Slot);
                }
            }
            if (Effect.Part != ShotEffectPart.Fire)
                Explosion.Burst(Head, none, at, explosion);
            return;
        }
        foreach (var emitter in _emitters?.Emitters ?? [])
        {
            // An actor starts those that go with what it plays; those by themselves all start.
            if (Actor is not null && !(emitter.Flags.HasFlag(ParticleEmitterFlags.ActorRequest) && emitter.Request is { } r && Requests.Number(r) == Battle.CastRequest))
                continue;
            Head.Start(emitter, this);
        }
        // The game's bounce off height 0, which its battles are fought at: here it's the height the effect is at.
        foreach (var e in Head.Emitters)
        {
            if (e.InUse && e.Flags.HasFlag(EmitterFlags.Bounces))
                e.Floor = at.Y;
        }
    }

    private protected override object Remember() => (_fire, Thrown: _thrown.ToArray());

    private protected override void Recall(object? own)
    {
        (_fire, var thrown) = ((int, int[]))own!;
        _thrown.Clear();
        _thrown.AddRange(thrown);
    }

    /// <summary>The lights that it gives on a tick, which it has been shown at.</summary>
    internal IEnumerable<PointLight> LightsAt(int tick)
    {
        if (!IsThere)
            yield break;
        foreach (var light in _lights)
        {
            if (!light.IsLit(tick))
                continue;
            var at = PlaceAt(tick).At;
            if (light.Thrown is { } i)
            {
                if (i >= _thrown.Count || Head.Emitters[_thrown[i]].Sphere is not { } sphere)
                    continue;
                at = sphere.Position;
            }
            yield return light.At(tick, at);
        }
    }

    // ---- Its size --------------------------------------------------------------------------------------------------------

    private static ExplosionRecord Scaled(ExplosionRecord r, float by) => by == 1 ? r : r with
    {
        Fire = r.Fire with { Growth = r.Fire.Growth * by },
        Thrown = r.Thrown with { Growth = r.Thrown.Growth * by, Out = r.Thrown.Out * by, Up = r.Thrown.Up * by },
        Flames = r.Flames with { Scale = r.Flames.Scale * by, Spread = r.Flames.Spread * by, Rise = r.Flames.Rise * by, Drift = r.Flames.Drift * by, Lift = r.Flames.Lift * by },
        Burst = r.Burst with { Scale = r.Burst.Scale * by, Slowest = r.Burst.Slowest * by, Fastest = r.Burst.Fastest * by, Gravity = r.Burst.Gravity * by },
    };

    private static EmittersRecord Scaled(EmittersRecord r, float by) => by == 1 ? r : r with
    {
        Emitters = [.. r.Emitters.Select(e => e with
        {
            SpawnJitter = e.SpawnJitter * by,
            TargetJitter = e.TargetJitter * by,
            VelocityJitter = e.VelocityJitter * by,
            Speed = e.Speed * by,
            AccelerationScale = e.AccelerationScale * by,
            AccelerationChangeScale = e.AccelerationChangeScale * by,
            Acceleration2Scale = e.Acceleration2Scale * by,
            Acceleration2ChangeScale = e.Acceleration2ChangeScale * by,
            MinScale = e.MinScale * by,
            MaxScale = e.MaxScale * by,
            EndScale = e.EndScale * by,
        })],
    };
}
