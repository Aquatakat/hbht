using System.Numerics;
using HBHT.Core.Lights;
using HBHT.Core.Particles;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>
/// Something of a composed shot that's made of particles, on any tick (docs/systems/cinematics.md#particles-by-the-tick): the rain, what burns on one of the cast, or an effect. Particles can't be worked out from a tick, so each run
/// has a pool and dice of its own, is played frame by frame from its beginning, and is kept as it stood every so often, to be gone back to. So any tick is as playing to it has it, and an edit to one changes no other.
/// </summary>
public abstract class ShotRun
{
    /// <summary>How many frames apart it's kept as it stood: no tick that's been played to is further than that from one that's kept.</summary>
    private const int Every = 60;

    private readonly List<(ParticleHead.Memory Pool, object? Own)> _kept = [];
    private int _frame = -1, _tick = int.MinValue;

    private protected ShotRun(int first, uint seed, CollisionWorld? world, int capacity = 0)
    {
        First = first;
        Head = new ParticleHead(new Lcg(seed), capacity: capacity) { World = world };
    }

    /// <summary>The tick its first frame is on.</summary>
    public int First { get; }

    private protected ParticleHead Head { get; }

    /// <summary>What's drawn of it on the tick it's shown at, as the game's own pool has it.</summary>
    public IReadOnlyList<ParticleSprite> Sprites => _tick < First ? [] : Head.Sprites;

    /// <summary>The ticks since the frame that was drawn, for moving the sprites on between two.</summary>
    public int TicksSinceFrame => _tick < First ? 0 : (_tick - First) % Cadence.FrameTicks;

    /// <summary>How many of its emitters are in use, those among them that only wait for what's in the air.</summary>
    public int Emitters => _tick < First ? 0 : Head.EmittersInUse;

    /// <summary>How far from where they are its sprites are to be drawn: whom they're on is by a cut elsewhere, between two frames.</summary>
    public Vector3 Moved => TicksSinceFrame == 0 ? Vector3.Zero : JumpAt(_tick);

    /// <summary>How far a cut takes what it's on, on a tick.</summary>
    private protected virtual Vector3 JumpAt(int tick) => Vector3.Zero;

    /// <summary>Whether it's all about, as rain is, rather than somewhere.</summary>
    public virtual bool IsAllAbout => false;

    /// <summary>Has it as it is on a tick.</summary>
    internal void Show(int tick)
    {
        _tick = tick;
        if (tick < First)
            return;
        var frame = (tick - First) / Cadence.FrameTicks;
        if (frame < _frame || frame / Every > _frame / Every && _frame >= 0)
        {
            var at = Math.Min(frame / Every, _kept.Count - 1);
            if (frame < _frame || at > _frame / Every)
            {
                Head.Recall(_kept[at].Pool);
                Recall(_kept[at].Own);
                _frame = at * Every - 1;
            }
        }
        while (_frame < frame)
        {
            _frame++;
            if (_frame == _kept.Count * Every)
                _kept.Add((Head.Remember(), Remember()));
            var on = First + _frame * Cadence.FrameTicks;
            // What's in the air goes with whom it's on, as if it had been there all along.
            if (_frame > 0 && JumpAt(on - 1) + JumpAt(on) is var jump && jump != Vector3.Zero)
                Head.Shift(jump);
            Play(on);
        }
    }

    /// <summary>Forgets what it has played from a frame on, as something's otherwise there now.</summary>
    private protected void Forget(int frame)
    {
        if (frame > _frame)
            return;
        // What's kept is as it stood before its frame, so the last that's of use is the one at or before this.
        var kept = Math.Min(_kept.Count, frame / Every + 1);
        _kept.RemoveRange(kept, _kept.Count - kept);
        Head.Recall(_kept[^1].Pool);
        Recall(_kept[^1].Own);
        _frame = (kept - 1) * Every - 1;
    }

    /// <summary>The last frame that it has played to, or −1.</summary>
    private protected int Frame => _frame;

    /// <summary>Plays the frame that's on a tick.</summary>
    private protected abstract void Play(int tick);

    /// <summary>What it keeps for itself beside the pool, as it stands.</summary>
    private protected virtual object? Remember() => null;

    private protected virtual void Recall(object? own)
    {
    }
}

/// <summary>What burns on an actor, as its scene's emitters have it, each started as the actor's animations start it.</summary>
internal sealed class ShotBurning : ShotRun, IParticleAnchor
{
    private readonly EmittersRecord _emitters;
    private readonly Func<int, int, IEnumerable<int>> _startsIn;
    private readonly Func<int, int, Matrix4x4?> _locator;
    private readonly ActorParticles _particles;
    private int _now;

    private ShotBurning(EmittersRecord emitters, int first, uint seed, CollisionWorld? world, byte alpha, Func<int, int, IEnumerable<int>> startsIn, Func<int, int, Matrix4x4?> locator)
        : base(first, seed, world)
    {
        (_emitters, _startsIn, _locator) = (emitters, startsIn, locator);
        _particles = new ActorParticles(Head, _emitters, this) { Alpha = alpha };
    }

    /// <summary>One of the cast's. What they've been doing since before the shot has been burning since then.</summary>
    public static ShotBurning Of(ShotActor actor, CollisionWorld? world) =>
        new(actor.Emitters!, actor.First - Lead(actor.Emitters!), actor.Seed + 1, world, actor.Look!.Alpha, actor.StartsIn, actor.Locator) { Actor = actor };

    /// <summary>An actor's that the map places.</summary>
    public static ShotBurning Of(ActorTape tape, EmittersRecord emitters, Matrix4x4 at, uint seed, CollisionWorld? world) =>
        new(emitters, 0, seed, world, 0xFF, (after, by) => tape.StartsIn(after < 0 ? -1 : after, by), (tick, locator) => tape.Locator(tick, locator) * at);

    public ShotActor? Actor { get; private init; }

    private protected override Vector3 JumpAt(int tick) => Actor?.JumpAt(tick) ?? Vector3.Zero;

    /// <summary>As long as anything it starts is still to be seen.</summary>
    private static int Lead(EmittersRecord emitters) => Math.Min(600, emitters.Emitters.Max(e => e.Delay + e.Lifetime + e.ParticleLifetime)) / Cadence.FrameTicks * Cadence.FrameTicks;

    private protected override void Play(int tick)
    {
        _now = tick;
        foreach (var request in _startsIn(tick - Cadence.FrameTicks, tick))
            _particles.Entered(request);
        Head.Frame(Cadence.FrameTicks);
    }

    public bool Alive => true;

    public bool TryLocator(ParticleLocator locator, out Matrix4x4 world)
    {
        var at = locator.Scene == 0 ? _locator(_now, locator.Index) : null;
        world = at ?? default;
        return at is not null;
    }
}
