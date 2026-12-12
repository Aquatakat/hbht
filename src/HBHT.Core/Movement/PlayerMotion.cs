using System.Numerics;
using HBHT.Core.Physics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Movement;

/// <summary>The controls that move the player for one tick.</summary>
/// <param name="Stick">The movement stick, each axis −1 to 1, up and right positive.</param>
/// <param name="Sneak">Z held: sneak instead of walking or running.</param>
/// <param name="Held">
/// Something else has the stick, as the trek camera's orbit does with R held: he stands, and neither turns nor reads it.
/// </param>
public readonly record struct MoveInput(Vector2 Stick, bool Sneak = false, bool Held = false);

/// <summary>Plays an actor's animations and reports how far their root moves.</summary>
public interface IRootMotion
{
    /// <summary>
    /// Advances the animation one tick toward <paramref name="request"/> and returns how far its
    /// root moved forward (<c>Borg7Header.unk2c</c>, negated as the game does). That's nothing on
    /// a tick that enters a state or the two after it.
    /// </summary>
    float Tick(int request);
}

/// <summary>
/// The player walking about (<c>Actor::Move</c>, which combat also uses, and the player loop in
/// <c>PlayerData.cpp</c>): the stick drives his <see cref="Body"/>, a sphere of radius 0.5 in the base game that his
/// animations move. Walking and running speeds are his animations' root motion, about 1.26 and
/// 3.6 units a second. What only the player does is here: the stick read along where the camera
/// looks, sneaking, the turn a conversation asks of him, keeping to the ground on plain collision,
/// and finding he has fallen out of the world, which trek rescues him from (<see cref="Trek.TrekLoop"/>).
/// </summary>
public sealed class PlayerMotion
{
    /// <summary>
    /// The player's sphere's radius in trek in the base game, and wherever his body doesn't say otherwise (<see cref="RadiusFor"/>):
    /// the original makes his body with it, not with his entity's (<see cref="EntityBody.Radius"/>, 0.7 for Alaron), which he has in a
    /// battle or a cut-scene. The base game's ways through are made for it, and <see cref="Reach"/> and the playthrough bot walk by it.
    /// </summary>
    public const float Radius = EntityBody.DefaultTrekRadius;

    /// <summary>
    /// The player's sphere's radius in a map set, in the party leader's body: the body's (<see cref="EntityBody.TrekRadius"/>), held up
    /// to the set's floor if it has one (<see cref="MapSetRecord.MinPlayerRadius"/>, docs/systems/movement.md).
    /// </summary>
    public static float RadiusFor(EntityBody? body, MapSetRecord set) => Math.Max(body?.TrekRadius ?? Radius, set.MinPlayerRadius ?? 0);

    /// <summary>Gives his sphere another radius, his feet staying where they are.</summary>
    public void Resize(float radius)
    {
        if (radius == Sphere.Radius)
            return;
        Sphere.Position.Y += radius - Sphere.Radius;
        Sphere.Radius = radius;
    }

    /// <summary>Falling faster than this a tick, he has fallen out of the world (<c>ConfirmPlayerWithinZone</c>, <c>0x8000c078</c>).</summary>
    public const float FallLimit = 0.3f;

    /// <summary>Below this height, he has fallen out of the world (<c>ConfirmPlayerWithinZone</c>).</summary>
    public const float Floor = -50;

    /// <summary>
    /// Falling faster than this a tick, he can't steer and his animation doesn't move him: the falling rule of a body that
    /// falls straight, as the base game's leader's does (<see cref="Body.Falling"/>, <see cref="Body.Falls"/>).
    /// </summary>
    public const float Falling = Body.Falling;

    /// <inheritdoc cref="Body.PinnedTicks"/>
    public const int PinnedTicks = Body.PinnedTicks;

    /// <inheritdoc cref="Body.Pinned"/>
    public int Pinned => Body.Pinned;

    /// <summary>
    /// Counts the ticks to the end of a 30 fps frame (<see cref="Cadence.FrameTicks"/>), on which <c>ProcessPlayers</c>, once a
    /// frame, moves and collides him.
    /// </summary>
    private readonly FrameGate _frame = new(Cadence.FrameTicks);

    /// <summary>How far his animation's root has moved him forward over the frame so far, which moves him as it ends.</summary>
    private float _frameForward;

    /// <summary>The fraction of a tick of gravity and velocity carried to the next frame, at a <see cref="Pace"/> other than 1.</summary>
    private float _physicsTicks;

    /// <param name="position">His sphere's centre.</param>
    /// <param name="radius">His sphere's radius: <see cref="RadiusFor"/> his body and where he is.</param>
    public PlayerMotion(Vector3 position, Vector2 heading, float radius = Radius)
    {
        // It falls straight, as the base game's leader's does, until the session gives it the leader's (GameSession.KeepPlayerBody).
        Body = new Body(position, radius) { Heading = Vector2.Normalize(heading), FallsStraight = true };
        Body.AfterTick = PlayOnce;
    }

    /// <summary>His body, the first that <c>ProcessPlayers</c> steps.</summary>
    public Body Body { get; }

    /// <summary>
    /// How he moves: <see cref="MovementMode.Original"/>, 1.0's, or <see cref="MovementMode.Modern"/>, the port's, which trek
    /// sets each tick from the Movement setting (<see cref="SessionSettings.Movement"/>).
    /// </summary>
    public MovementMode Movement
    {
        get => Body.Movement;
        set
        {
            if (value == Body.Movement)
                return;
            Body.Movement = value;
        }
    }

    /// <summary>What Modern movement takes for ground and wall, and the party leader's body's steps.</summary>
    public ModernRules Rules
    {
        get => Body.Rules;
        set => Body.Rules = value;
    }

    public CollisionSphere Sphere => Body.Sphere;

    /// <summary>Whether he stood on the ground on the last step: touching something that faces up, or under Modern movement, on its ground.</summary>
    public bool Grounded => Movement == MovementMode.Modern
        ? Body.Modern.OnGround
        : Sphere.Touching && Sphere.ContactNormal.Y > 0.5f && Sphere.Velocity.Y > -0.048f;

    /// <summary>
    /// Whether he fell out of the world on the last step (<c>ConfirmPlayerWithinZone</c>): faster than <see cref="FallLimit"/> a
    /// tick, or below <see cref="Floor"/>. He's stopped, and it's trek's to put him somewhere (<see cref="Trek.TrekLoop"/>).
    /// </summary>
    public bool FellOut { get; private set; }

    /// <summary>
    /// The way he faces, in X and Z. The original keeps the opposite, <c>facing</c>, which is why
    /// the camera's goal is along it.
    /// </summary>
    public Vector2 Heading
    {
        get => Body.Heading;
        set => Body.Heading = value;
    }

    /// <summary>The animation he's asked for.</summary>
    public int Request => Body.Request;

    /// <summary>
    /// The heading he's turning to where he stands (<c>Actor::SetFacing</c>, as a conversation
    /// turns him to the one he talks to), or null. He turns 10° a frame, as other bodies do, and
    /// the stick cancels it.
    /// </summary>
    public Vector2? TurnTo { get; private set; }

    /// <summary>
    /// An animation asked for in place of standing, for the next tick only, as a conversation asks
    /// for his talking (request 4). Turning, or the stick, overrides it, as <c>Actor::Move</c> does.
    /// </summary>
    public int? Asked { get; set; }

    /// <summary>
    /// An animation asked for in place of standing until trek takes the controls again, as using a container (request 11) or a
    /// teleporter (19) asks: the original writes it over the body's request after reading the controls (<c>MapObjectUse.Reach</c>,
    /// <c>0x80004A58</c>), and it holds while the use keeps trek from reading them. It plays once, the port's, the user's choice: it
    /// goes on the last frame of the state his actor entered for it, where the original's loops while a popup is up.
    /// <see cref="Asked"/> comes first.
    /// </summary>
    public int? Latched
    {
        get => _latched;
        set => (_latched, _latchedEntered) = (value, false);
    }

    private int? _latched;

    /// <summary>Whether his actor has entered a state under <see cref="Latched"/>.</summary>
    private bool _latchedEntered;

    /// <summary>Turns him to face <paramref name="heading"/> where he stands (<c>Actor::SetFacing</c>).</summary>
    public void Face(Vector2 heading) =>
        TurnTo = heading.LengthSquared() > SpherePhysics.Epsilon * SpherePhysics.Epsilon ? Vector2.Normalize(heading) : null;

    /// <summary>How many animation ticks he plays per tick (<see cref="Body.Pace"/>).</summary>
    public float Pace
    {
        get => Body.Pace;
        set => Body.Pace = value;
    }

    /// <summary>Where his feet are: the sphere's bottom.</summary>
    public Vector3 Feet => Sphere.Position - new Vector3(0, Sphere.Radius, 0);

    /// <summary>
    /// One 60 Hz tick. The stick and his animation are read every tick, and the rest is <c>ProcessPlayers</c>'s once a frame, on
    /// the tick that ends a 30 fps frame, in its order: the frame's ticks of gravity and velocity, then one collision
    /// (<c>ProcessCollisionSphere</c>, <c>0x80012e84</c>), the ground rule, plain collision's push, the falling rule, and last the
    /// frame's root motion (<c>0x80013330</c>), which the next frame's collision clips. Against plain collision, which keeps his
    /// velocity, a frame's fall carries him back down a steep face as it would in 1.0; collided every tick, he walked up faces of
    /// normal Y 0.5 or so and out of the world (docs/systems/movement.md). Under <see cref="MovementMode.Modern"/> movement, he
    /// moves every tick instead (<see cref="ModernMotion"/>).
    /// </summary>
    /// <param name="look">The way the camera looks across the ground, which up on the stick moves him.</param>
    public void Step(CollisionWorld world, MoveInput input, Vector2 look, IRootMotion animation)
    {
        Control(input, look);
        if (Movement == MovementMode.Modern)
        {
            Body.Modern.Step(world, animation, driven: true);
            FellOut = Sphere.Velocity.Y < -FallLimit || Sphere.Position.Y < Floor;
            if (FellOut)
            {
                Sphere.Velocity = Vector3.Zero;
                Body.Modern.Lift();
            }
            return;
        }
        _frameForward += Body.Animate(animation);
        if (!_frame.Tick())
            return;
        var forward = _frameForward;
        _frameForward = 0;

        // At a faster pace his gravity and velocity run as fast as his steps, the port's, the user's choice: the frame's fall
        // still balances his climb up a steep plain face where it does at the original's pace.
        _physicsTicks += Cadence.FrameTicks * Pace;
        var ticks = Math.Max(1, (int)_physicsTicks);
        _physicsTicks = Math.Max(0, _physicsTicks - ticks);
        var height = Sphere.Position.Y;
        SpherePhysics.Step(world, Sphere, ticks);
        // On plain collision, which keeps velocity, don't slide down when there's ground just below.
        Body.KeepHeight(world, height);
        // And press down onto it.
        Body.Press();

        // Falling: no steering, unless he has been held where he is for a while, falling by his velocity alone.
        if (!Body.Falls(height))
            Body.Advance(forward);
        FellOut = Sphere.Velocity.Y < -FallLimit || Sphere.Position.Y < Floor;
        if (FellOut)
            Sphere.Velocity = Vector3.Zero;
    }

    /// <summary>
    /// Lets <see cref="Latched"/> go on the last frame of the state his actor entered for it, so the state that follows is
    /// standing's. An animation that isn't an actor's holds it. It's read after each of his actor's ticks
    /// (<see cref="Body.AfterTick"/>), since at a faster pace a tick of the game can play two: read after the pair, the entry or the
    /// last frame in the first of them was missed, the latch never went, and his animation for a door looped with the controls dead.
    /// </summary>
    private void PlayOnce(Actors.IActorMotion actor)
    {
        if (Latched is not { } latched)
            return;
        if (actor.Entered && Body.EntryRequest == latched)
            _latchedEntered = true;
        if (!_latchedEntered || actor.Frame < actor.StateLength)
            return;
        Latched = null;
        // The rest of this tick's animation stands, as the next tick's would.
        if (Body.Request == latched)
            Body.Request = Body.Idle;
    }

    /// <summary>
    /// Cuts short the animation <see cref="Latched"/> asked for: he stands at once, his actor back in its initial state, as he
    /// comes through a door (<see cref="Trek.TrekLoop"/>).
    /// </summary>
    public void Stand(IRootMotion animation)
    {
        Latched = null;
        if (animation is not Actors.IActorMotion actor)
            return;
        actor.Restart();
        Body.Restarted();
    }

    /// <summary>Reads the controls (<c>Actor::Move</c>, the trek parts).</summary>
    private void Control(MoveInput input, Vector2 look)
    {
        Body.Request = Asked ?? Latched ?? Body.Idle;
        Asked = null;
        if (input.Held)
            return;

        var tilt = input.Stick.Length();
        if (tilt <= Body.Deadzone)
        {
            if (TurnTo is { } to)
            {
                Body.Request = Body.Idle;
                if (Body.TurnToward(to))
                    TurnTo = null;
            }
            return;
        }
        TurnTo = null;
        // Up on the stick is the way the camera looks, and right is to its right.
        var wanted = Vector2.Normalize(Facing.Rotate(new Vector2(-input.Stick.X, input.Stick.Y), look.X, look.Y));
        Body.Go(tilt, wanted, input.Sneak, Body.SetOffTurn);
    }
}
