using System.Numerics;
using HBHT.Core.Physics;
using HBHT.Core.Rng;
using HBHT.Plugins.Records;

namespace HBHT.Core.Movement;

/// <summary>
/// A body moving through the world (the original's <c>playerData</c>, stepped by <c>ProcessPlayers</c>): a
/// sphere that its actor's animations move. The player's is one, which <see cref="PlayerMotion"/> drives with
/// the stick; a wanderer or a cut-scene's actor is steered toward a goal or turned to a heading instead
/// (<c>Actor::SetAiDest</c>, <c>SetFacing</c>, <c>MoveTo</c>), through <see cref="Step"/>.
/// </summary>
/// <remarks>
/// The original steers a body with a controller of its own: <c>MoveTo</c> puts the stick toward the goal
/// through the camera's turn, and <c>Actor::Move</c> reads it back through the same turn, so the
/// camera cancels out. A body walks at half tilt and runs at 0.95, and turns 20° a frame on the
/// move as the player does, and 10° where it stands. Positions are in the world's coordinates; the original keeps each body's in its own
/// chunk's, and keeps it 0.05 inside that chunk (<see cref="Bounds"/>).
/// </remarks>
public sealed class Body
{
    /// <summary>
    /// Animation requests (<c>ani_type</c>). <see cref="Talk"/> is what a script's speaker is asked for as a press moves its
    /// box on (<see cref="Scripts.SpeakerTalk"/>). <see cref="Dying"/> is the one request a body's stick doesn't take back
    /// (<see cref="StandUnlessDying"/>), and the one whose animation it holds at its end (<see cref="Mortal"/>).
    /// <see cref="OpenContainer"/> and <see cref="UseTeleporter"/> are the player's as A uses a container or a teleporter
    /// (<see cref="PlayerMotion.Latched"/>).
    /// </summary>
    public const int Idle = 0, Walk = 2, Run = 3, Talk = 4, Dying = 9, OpenContainer = 11, UseTeleporter = 19, Sneak = 25;

    /// <summary>A body's gravity, a tick² (about 10.8 m/s²).</summary>
    public const float Gravity = 0.003f;

    /// <summary>The push down a frame onto plain collision, which keeps velocity (surfaces 1 and 2): <c>0x800cdb48</c>, 0.03.</summary>
    private const float PressDown = 0.03f;

    /// <summary>
    /// Falling at or faster than this a tick, a body that falls straight (<see cref="FallsStraight"/>) can't steer and its animation
    /// doesn't move it (<c>ProcessPlayers</c>, <c>0x800132f4</c>: <c>0x800cdb60</c>, −0.048), and its velocity across the ground is
    /// zeroed.
    /// </summary>
    public const float Falling = -0.048f;

    /// <summary>
    /// The ticks a body may be falling by its velocity without dropping before it steers again (<see cref="Pinned"/>), the port's:
    /// about a quarter of a second, counted a frame at a time.
    /// </summary>
    public const int PinnedTicks = 15;

    /// <summary>Less than this lower than where <see cref="Pinned"/>'s count began, it hasn't dropped.</summary>
    private const float PinnedDrop = 0.05f;

    /// <summary>
    /// How far a body turns toward the stick each frame (<c>Actor::Move</c>): 20°. The decomp reads 2°; the ROM's
    /// constant is 0x3EB2B7FE, 20° in radians. Allies in combat turn 10°.
    /// </summary>
    public const float TurnPerFrame = 20 * MathF.PI / 180;

    /// <summary>The stick's tilt at or below which <c>Actor::Move</c> doesn't read it.</summary>
    public const float Deadzone = 0.05f;

    /// <summary>The stick's tilt from which a body runs rather than walks.</summary>
    public const float RunTilt = 0.8f;

    /// <summary>
    /// How far from the camera's aim bodies move and animate, in trek and in cut-scenes (<c>PlayerHandler.float_0x68</c>);
    /// combat's is 128. Those farther off stand still.
    /// </summary>
    public const float StepDistance = 30;

    /// <summary>How far a body must come nearer its goal since the last frame's test for the stick to follow it again (<c>0x800cdcc8</c>).</summary>
    private const float Nearer = 0.01f;

    /// <summary>
    /// How far a body turns each frame where it stands (<c>MoveTo</c>'s 0x3E32B7FE): 10°, half what
    /// it turns while walking or running.
    /// </summary>
    public const float FaceTurnPerFrame = 10 * MathF.PI / 180;

    /// <summary>How far inside its chunk's edges a body is kept.</summary>
    public const float EdgeMargin = 0.05f;

    private float _pace;
    /// <summary>The goal's distance at its nearest so far (<c>aiDestDist</c>).</summary>
    private float _nearest;
    /// <summary>Ticks it hasn't come nearer its goal (<c>aiTravelTime</c>), a frame's at a time.</summary>
    private int _stalled;
    /// <summary>Ticks until the steering toward the goal next tests it, once a frame (<see cref="Cadence.FrameTicks"/>).</summary>
    private int _untilSteer;

    /// <param name="position">Its sphere's centre.</param>
    /// <param name="radius">Its sphere's radius, which <paramref name="scale"/> doesn't change for the world's collision.</param>
    public Body(Vector3 position, float radius, float scale = 1)
    {
        Sphere = new CollisionSphere { Radius = radius, Gravity = new Vector3(0, -Gravity, 0), Position = position };
        Scale = scale;
    }

    public CollisionSphere Sphere { get; }

    /// <summary>
    /// How much bigger than its actor's model it's drawn, how much farther its animations move it,
    /// and how much bigger its sphere is when bodies push each other. The player's is the party leader's.
    /// </summary>
    public float Scale { get; internal set; }

    /// <summary>How many times its model's own size its head is drawn (<see cref="EntityBody.HeadScale"/>), and <see cref="HeldScale"/> whatever it holds.</summary>
    public float HeadScale { get; set; } = 1;

    public float HeldScale { get; set; } = 1;

    /// <summary>Gives it the sizes of how it looks: as it's made, and again as they change under it (<see cref="Characters.Sizes"/>).</summary>
    internal void Fit(EntityBody look) => (Scale, HeadScale, HeldScale) = (look.Scale, look.HeadScale ?? 1, look.HeldScale ?? 1);

    /// <summary>What a jump gives its velocity, a tick: up, and along its heading (<c>Body.ApplyInput</c>, <c>0x80014FEC</c>: 0.084, a double at <c>0x800CDC58</c>, and 0.06).</summary>
    private const float JumpUp = 0.084f, JumpOn = 0.06f;

    /// <summary>Has it jump, if it stands on something. Whether it did (docs/systems/movement.md#jumping).</summary>
    internal bool Jump()
    {
        if (!(_movement == MovementMode.Modern ? Modern.OnGround : StandsOnGround))
            return false;
        if (_movement == MovementMode.Modern)
            Modern.Lift();
        Sphere.Velocity += new Vector3(Heading.X * JumpOn, JumpUp, Heading.Y * JumpOn);
        return true;
    }

    /// <summary>Its sphere's radius at its scale (<c>scaleRad</c>).</summary>
    public float ScaledRadius => Sphere.Radius * Scale;

    /// <summary>The way it faces, in X and Z. The original keeps the opposite, <c>facing</c>.</summary>
    public Vector2 Heading { get; set; } = DefaultHeading;

    /// <summary>The way a body faces until something turns it.</summary>
    public static Vector2 DefaultHeading { get; } = Vector2.Normalize(new Vector2(-1, -1));

    /// <summary>
    /// Whether it falls straight (the body's <c>+0x70B</c>), as its entity's body says (<see cref="EntityBody.FallsStraight"/>), or the
    /// party leader's for the player's. Falling at <see cref="Falling"/> or faster, it's neither steered nor moved by its animation, and
    /// its velocity across the ground is zeroed (<see cref="Falls"/>). The original sets it as a body takes its actor, 1 for Alaron's and
    /// 0 for any other (<c>Bodies.LoadActor</c>, <c>0x800147E8</c>), and nowhere else, so it holds for a combatant, a cut-scene's actor
    /// or a wanderer as it does for the player in trek, wherever it falls from.
    /// </summary>
    public bool FallsStraight { get; set; }

    /// <summary>The animation it's asked for (<c>ani_type</c>).</summary>
    public int Request { get; set; }

    /// <summary>
    /// The request its actor last entered a state for (the body's <c>+0x18</c>), which combat waits on: back to 0 once a one-shot
    /// animation, a swing, a hit or a fall, has played and the actor has gone back to idling. Combat keeps it, and so does
    /// <see cref="Mortal"/> for the bodies that step through it.
    /// </summary>
    public int Playing { get; set; }

    /// <summary>
    /// The area of the world it's kept in, in X and Z: its chunk, less <see cref="EdgeMargin"/>. Null
    /// for none.
    /// </summary>
    public (Vector2 Min, Vector2 Max)? Bounds { get; set; }

    /// <summary>
    /// The field it's held in, or null for none (<c>Body.SetGoal</c>, <c>0x80015BD4</c>: the centre at <c>+0x274</c>, the
    /// radius at <c>+0x280</c>, and flag 4): a combatant's field of influence, a sphere about where it stood as its turn
    /// began (<see cref="KeepInField"/>).
    /// </summary>
    public (Vector3 Centre, float Radius)? Field { get; set; }

    /// <summary>
    /// How many animation ticks it plays per tick, which scales its speed with its steps. 1 is the
    /// original's; the brisk pace setting plays the player quicker, in trek and in a battle's turns (ADR 0018).
    /// </summary>
    public float Pace { get; set; } = 1;

    /// <summary>Whether something steers it (<c>ACTOR_2</c>): only then does it read its stick.</summary>
    public bool Steered { get; private set; }

    /// <summary>Whether it's heading for <see cref="Goal"/> (<c>ACTOR_CANMOVE</c>).</summary>
    public bool Moving { get; private set; }

    /// <summary>Whether it's turning to <see cref="TurnTo"/> (<c>ACTOR_CANROTATE</c>).</summary>
    public bool Turning { get; private set; }

    /// <summary>Whether it walks to its goal rather than running (<c>ACTOR_WALKONLY</c>).</summary>
    public bool Walks { get; private set; }

    /// <summary>
    /// Held where it is by something else, such as the conversation it's in (<c>ACTOR_40</c>): its
    /// wanderer doesn't move it on.
    /// </summary>
    public bool Held { get; set; }

    /// <summary>Where it's heading, in X and Z (<c>aiDest</c>).</summary>
    public Vector2 Goal { get; private set; }

    /// <summary>How near <see cref="Goal"/> it stops (<c>wanderRadius</c>).</summary>
    public float GoalRadius { get; private set; }

    /// <summary>The heading it's turning to (<c>unk26c</c>, which the original keeps reversed).</summary>
    public Vector2 TurnTo { get; private set; }

    /// <summary>Its stick, in the world's X and Z rather than the camera's: the way it wants to go, and how far tilted.</summary>
    public Vector2 Stick { get; private set; }

    /// <summary>
    /// Whether its next <see cref="Face"/> turns it at once (<c>ACTOR_1000</c>, which a cut-scene's
    /// <c>CreateActor</c> sets): the facing is written, the flag cleared, and its goal kept.
    /// </summary>
    public bool SnapNextFace { get; set; }

    /// <summary>
    /// After how many ticks of coming no nearer its goal it gives up and is put there
    /// (<c>Actor::MoveTo</c>, <c>FUN_80019b08</c>): 300 in a cut-scene, 30 in combat. Null for trek,
    /// where it keeps trying.
    /// </summary>
    public int? GiveUpTicks { get; set; }

    /// <summary>
    /// Whether the screen is fading (<c>screenFadeMode</c>): while it's steered, it's asked to stand, unless it's dying, and
    /// its stick isn't read, though its steering, and so its giving up, carries on (<c>Actor::Move</c>).
    /// </summary>
    public bool Faded { get; set; }

    /// <summary>
    /// Whether it has died and holds its death's last frame (the body's <c>+0x77C</c>): set by <see cref="Mortal"/>'s steps once its
    /// actor has entered a state for <see cref="Dying"/> and the request has gone, and never cleared, as the original clears it only as
    /// a body is made (<c>Player.Reset</c>, <c>0x80011C90</c>). Combat keeps its own (<c>Combatant.Fallen</c>).
    /// </summary>
    public bool DeathHeld { get; private set; }

    /// <summary>
    /// Sets off for a point (<c>Actor::SetAiDest</c>), stopping within <paramref name="radius"/> of it,
    /// walking or running. It forgets any turn.
    /// </summary>
    public void GoTo(Vector2 goal, float radius, bool walk)
    {
        Stop();
        Steered = Moving = true;
        Walks = walk;
        Goal = goal;
        GoalRadius = radius;
        _nearest = 1000;
        _stalled = 0;
        _untilSteer = 0;
    }

    /// <summary>
    /// Adds a point to walk to (<c>SetPlayerMoveToQueue</c>, <c>0x800157C8</c>: a ring of 16, from which <c>Body.NextPathStep</c>,
    /// <c>0x80015890</c>, starts the next as each is reached): at once if it isn't heading anywhere, running, and stopping within
    /// <paramref name="radius"/>. The AI's walks in combat queue the corners of a path this way.
    /// </summary>
    public void Queue(Vector2 goal, float radius)
    {
        _queue.Enqueue((goal, radius));
        if (!Moving)
            NextPathStep();
    }

    /// <summary>Whether it walks to the points queued rather than running: the port's, for an actor with no run.</summary>
    public bool WalksPath { get; set; }

    /// <summary>
    /// Whether the points queued are a way to keep to, the port's (<see cref="Combat.ArenaPaths"/>), rather than corners to come to: it
    /// steers at the next point whether or not it's coming nearer, and runs on from one it has run past the side of
    /// (<see cref="Passed"/>). So a turn it takes wide, or a body that brushes it aside, only bends its way, where the original's rule
    /// has it hold the way it last came nearer by and run off along it.
    /// </summary>
    public bool KeepsToPath { get; set; }

    /// <summary>How far to the side of a point it may run by it and still have passed it.</summary>
    private const float PassesWithin = 1;

    /// <summary>Whether it has run past the point it's heading for: it's beyond it, on the way to the next, and near.</summary>
    private bool Passed(Vector2 toGoal) =>
        KeepsToPath && _queue.TryPeek(out var next) && toGoal.LengthSquared() < PassesWithin * PassesWithin && Vector2.Dot(toGoal, next.Goal - Goal) < 0;

    /// <summary>The points still to walk to after <see cref="Goal"/>.</summary>
    public IReadOnlyCollection<(Vector2 Goal, float Radius)> Queued => _queue;

    /// <summary>Forgets where it's heading and every point queued after (<c>Body.ClearPath</c>, <c>0x80015850</c>).</summary>
    public void ClearPath()
    {
        _queue.Clear();
        Moving = false;
    }

    private readonly Queue<(Vector2 Goal, float Radius)> _queue = new();

    /// <summary>Starts the next queued point, if there's one (<c>Body.NextPathStep</c>).</summary>
    private void NextPathStep()
    {
        if (_queue.TryDequeue(out var next))
            GoTo(next.Goal, next.Radius, walk: WalksPath);
    }

    /// <summary>
    /// Whether giving up (<see cref="GiveUpTicks"/>) leaves it where it is rather than putting it at its goal: in combat, where
    /// <c>Body.StepTowardGoal</c> (<c>0x800159C8</c>) clears its path instead, and says so (<see cref="GaveUp"/>).
    /// </summary>
    public bool StaysWhenStalled { get; set; }

    /// <summary>Whether it gave up its goal where it stood (<see cref="StaysWhenStalled"/>), for whoever sent it; they clear it.</summary>
    public bool GaveUp { get; set; }

    /// <summary>Turns to face a way where it stands (<c>Actor::SetFacing</c>), forgetting any goal.</summary>
    /// <param name="heading">The way to face, which needn't be a unit vector.</param>
    public void Face(Vector2 heading)
    {
        if (SnapNextFace)
        {
            SnapNextFace = false;
            Heading = Normalize(heading);
            return;
        }
        Stop();
        Steered = Turning = true;
        TurnTo = Normalize(heading);
    }

    /// <summary>
    /// Forgets its goal and turn, and lets go of its stick (<c>Actor::ResetMoveQueue</c>, and the flags
    /// <c>0x800156e8</c> clears). It's still steered until its next step, which asks for standing
    /// (request 0), as <c>MoveTo</c> and <c>Actor::Move</c> do in the original; otherwise it would go on
    /// playing the walk or run it was last asked for, and its root motion would carry it on.
    /// </summary>
    public void Stop()
    {
        Stick = default;
        Moving = Turning = Walks = false;
    }

    /// <summary>
    /// The area of a chunk a body is kept in: the chunk whose coordinates start at <paramref name="origin"/>, less
    /// <see cref="EdgeMargin"/> each side.
    /// </summary>
    public static (Vector2 Min, Vector2 Max) ChunkBounds(Vector3 origin, float cellSize)
    {
        var start = new Vector2(origin.X, origin.Z);
        return (start + new Vector2(EdgeMargin), start + new Vector2(cellSize - EdgeMargin));
    }

    /// <summary>
    /// Whether it moves and animates this tick (<c>ProcessPlayers</c>): only within <paramref name="distance"/> of the
    /// camera's aim, <see cref="StepDistance"/> in trek and cut-scenes.
    /// </summary>
    public bool Near(Vector3 aim, float distance = StepDistance) => Vector3.Distance(Sphere.Position, aim) <= distance;

    /// <summary>
    /// How it moves: <see cref="MovementMode.Original"/>, 1.0's, or <see cref="MovementMode.Modern"/>, the port's (<see cref="ModernMotion"/>),
    /// which the Movement setting gives every body (<see cref="SessionSettings.Movement"/>).
    /// </summary>
    public MovementMode Movement
    {
        get => _movement;
        set
        {
            if (value == _movement)
                return;
            if (value == MovementMode.Modern)
                Modern.Begin(StandsOnGround);
            _movement = value;
            _frameForward = 0;
            Pinned = 0;
        }
    }

    private MovementMode _movement;

    /// <summary>Whether it stood on the ground on its last collision: touching something that faces up, and not falling faster than <see cref="Falling"/>.</summary>
    internal bool StandsOnGround => Sphere.Touching && Sphere.ContactNormal.Y > 0.5f && Sphere.Velocity.Y > Falling;

    /// <summary>What Modern movement takes for ground and wall, and its own steps (<see cref="ModernRules.For"/>).</summary>
    public ModernRules Rules { get; set; } = ModernRules.Default;

    /// <summary>Its Modern movement's state, made as it's first moved so.</summary>
    internal ModernMotion Modern => _modern ??= new ModernMotion(this);

    private ModernMotion? _modern;

    /// <summary>Counts the ticks to the end of a 30 fps frame, on which <c>ProcessPlayers</c> moves and collides it, once a frame.</summary>
    private readonly FrameGate _frame = new(Cadence.FrameTicks);

    /// <summary>How far its animation's root has moved it forward over the frame so far, which moves it as the frame ends.</summary>
    private float _frameForward;

    /// <summary>
    /// One 60 Hz tick of a body the stick doesn't drive (<c>ProcessPlayers</c>, for a body other than Alaron): its steering and its
    /// stick, and its animation, every tick; and once a frame, on the tick that ends a 30 fps frame, the frame's ticks of gravity
    /// and velocity and one collision, the ground rule (<see cref="KeepHeight"/>), a push down on plain collision, the falling rule
    /// (<see cref="Falls"/>), those two for a body of Alaron's actor alone, and the frame's root motion (<c>0x80012784</c>), as the player's (<see cref="PlayerMotion.Step"/>). Under <see cref="MovementMode.Modern"/> movement it moves every tick instead.
    /// Bodies push each other after (<see cref="Crowd"/>).
    /// </summary>
    public void Step(CollisionWorld world, IRootMotion animation)
    {
        if (Steered)
        {
            Steer(world);
            if (Faded)
                StandUnlessDying();
            else
                Control();
        }

        if (_movement == MovementMode.Modern)
        {
            Modern.Step(world, animation, _driven);
        }
        else
        {
            StepOriginal(world, animation, physicsPace: null);
        }
        _driven = false;
        KeepInField();
    }

    /// <summary>The fraction of a tick of gravity and velocity carried to the next frame, at a physics pace other than 1.</summary>
    private float _physicsTicks;

    /// <summary>
    /// One tick of <see cref="MovementMode.Original"/> movement (<c>ProcessPlayers</c>): its animation every tick, and on the tick
    /// that ends a 30 fps frame, in this order, the frame's ticks of gravity and velocity and one collision
    /// (<c>ProcessCollisionSphere</c>, <c>0x80012e84</c>), the ground rule (<see cref="KeepHeight"/>), the push down on plain
    /// collision, the falling rule (<see cref="Falls"/>), and last the frame's root motion, which the next frame's collision clips.
    /// </summary>
    /// <param name="physicsPace">
    /// Null for the original's two ticks of gravity and velocity a frame. The player's (<see cref="PlayerMotion.Step"/>) runs them
    /// at his <see cref="Pace"/>, the port's, the user's choice: at a faster pace the frame's fall still balances his climb up a
    /// steep plain face where it does at the original's.
    /// </param>
    /// <returns>Whether a frame ended, and it moved.</returns>
    internal bool StepOriginal(CollisionWorld world, IRootMotion animation, float? physicsPace)
    {
        _frameForward += Animate(animation);
        if (!_frame.Tick())
            return false;
        var forward = _frameForward;
        _frameForward = 0;

        var ticks = Cadence.FrameTicks;
        if (physicsPace is { } pace)
        {
            _physicsTicks += Cadence.FrameTicks * pace;
            ticks = Math.Max(1, (int)_physicsTicks);
            _physicsTicks = Math.Max(0, _physicsTicks - ticks);
        }
        var height = Sphere.Position.Y;
        SpherePhysics.Step(world, Sphere, ticks);
        // On plain collision, which keeps velocity, don't slide down when there's ground just below, and press down onto it.
        KeepHeight(world, height);
        Press();
        // Falling: no steering, unless it has been held where it is for a while, falling by its velocity alone.
        if (!Falls(height))
            Advance(forward);
        return true;
    }

    /// <summary>Whether a stick drove it since its last step (<see cref="Drive"/>), which alone stops short and turns fast setting off.</summary>
    private bool _driven;

    /// <summary>The way to turn as it sets off from standing under Modern movement (<see cref="ModernRules.SetOffTurn"/>), or null for its usual.</summary>
    internal float? SetOffTurn => _movement == MovementMode.Modern && Modern.SettingOff ? Rules.SetOffTurn : null;

    /// <summary>
    /// The stick of a body the player drives that isn't trek's player, a party member's in its turn in combat
    /// (<c>Body.ApplyInput</c>, <c>0x80014FEC</c>, trek's own stick handler): within the deadzone it stands; past it, up
    /// on the stick is the way the camera looks, and it walks, runs from 0.8, or sneaks with Z held, turning 10° a tick.
    /// <see cref="Step"/> moves it after.
    /// </summary>
    /// <param name="look">The way the camera looks across the ground.</param>
    public void Drive(MoveInput input, Vector2 look)
    {
        _driven = true;
        StandUnlessDying();
        if (input.Held)
            return;
        var tilt = input.Stick.Length();
        if (tilt <= Deadzone)
            return;
        Go(tilt, Vector2.Normalize(Facing.Rotate(new Vector2(-input.Stick.X, input.Stick.Y), look.X, look.Y)), input.Sneak, SetOffTurn);
    }

    /// <summary>
    /// Holds it in its <see cref="Field"/> once it has moved (<c>Body.ClampToGoal</c>, <c>0x80014518</c>, from
    /// <c>ProcessPlayers</c> after the world's collision and its animation's step, before bodies push each other): the
    /// distance from the centre is in 3D, and at the radius or past it, its X and Z are put back on the sphere along the
    /// way it's off, its height, velocity and heading left as they are. So on a slope it reaches a little less far
    /// across the ground, and at the edge it slides round as its stick pushes. A radius of 0 pins it to the centre.
    /// </summary>
    internal void KeepInField()
    {
        if (Field is not var (centre, radius))
            return;
        var off = Sphere.Position - centre;
        var length = off.Length();
        if (radius > length)
            return;
        if (length > 0)
            off /= length;
        Sphere.Position.X = centre.X + off.X * radius;
        Sphere.Position.Z = centre.Z + off.Z * radius;
    }

    /// <summary>
    /// After the world's collision, once a frame (<c>ProcessPlayers</c>, <c>0x80012784</c>): off the ground it has no surface, and
    /// on plain collision, which keeps velocity, it's pushed down onto it by 0.03 (<c>0x800cdb48</c>).
    /// </summary>
    internal void Press()
    {
        if (!Sphere.Touching)
            Sphere.Surface = 0;
        if (Sphere.Surface is 1 or 2)
            Sphere.Velocity.Y -= PressDown;
    }

    /// <summary>
    /// The ground rule, after the frame's collision (<c>ProcessPlayers</c>, <c>0x80012f40</c>–<c>0x80012fa4</c>, <c>0x800a4570</c>,
    /// <c>0x800cdb40</c>), for a body that <see cref="FallsStraight"/>: one on plain collision (surfaces 1 and 2) that ends lower than
    /// it began, with ground other than those within 0.05 below (a sweep of its sphere), is put back at the height it began at. Its
    /// velocity is kept.
    /// </summary>
    /// <param name="height">Its height before the frame's collision.</param>
    internal void KeepHeight(CollisionWorld world, float height)
    {
        if (FallsStraight && Sphere.Surface is 1 or 2 && SpherePhysics.Ground(world, Sphere.Position, Sphere.Radius, 0.05f)
            && Sphere.Position.Y < height)
            Sphere.Position.Y = height;
    }

    /// <summary>
    /// The ticks of the frames in a row a body that <see cref="FallsStraight"/> has been falling by its velocity
    /// (<see cref="Falling"/>) at a frame's end, yet stands, after each frame's collision, no more than <see cref="PinnedDrop"/> lower
    /// than as the count began. From <see cref="PinnedTicks"/> it steers and its animation moves it again, the port's, as the user
    /// chose to rescue rather than leave it stuck: against a leaning plain wall the ground rule, or a wall facing it, can hold it up
    /// while plain collision's push keeps its velocity falling, and 1.0 leaves it there with no way out. A real fall drops it at
    /// least 0.048 a tick, so it never counts past a frame.
    /// </summary>
    public int Pinned { get; private set; }

    /// <summary>Its height as <see cref="Pinned"/>'s count began.</summary>
    private float _pinnedFrom;

    /// <summary>
    /// The falling rule, at the end of a frame's collision and its push down, before the frame's root motion (<c>ProcessPlayers</c>,
    /// <c>0x800132f4</c>–<c>0x80013330</c>, for a body that <see cref="FallsStraight"/>): falling at <see cref="Falling"/> or faster,
    /// its velocity across the ground is zeroed (<c>0x80013310</c>) and the frame's root motion skipped. Returns whether it skipped it.
    /// Other bodies' animations move them however they fall. 1.0 also puts a body back where it last stood when it falls faster than
    /// <see cref="PlayerMotion.FallLimit"/> (<c>0x8001338c</c>), which the port leaves to trek's rescue (docs/systems/movement.md).
    /// </summary>
    /// <param name="height">Its height before the frame's collision, where <see cref="Pinned"/>'s count begins.</param>
    internal bool Falls(float height)
    {
        var falling = FallsStraight && Sphere.Velocity.Y <= Falling;
        if (!falling)
            Pinned = 0;
        else if (Pinned == 0)
            (Pinned, _pinnedFrom) = (Cadence.FrameTicks, height);
        else
            Pinned = Sphere.Position.Y > _pinnedFrom - PinnedDrop ? Pinned + Cadence.FrameTicks : 0;
        if (!falling || Pinned >= PinnedTicks)
            return false;
        Sphere.Velocity.X = Sphere.Velocity.Z = 0;
        return true;
    }

    /// <summary>
    /// Plays its animation <see cref="Pace"/> ticks toward <see cref="Request"/>, carrying the fraction to the next
    /// tick, and returns how far their root moved it forward. The root moves the body only while it's asked for something, or
    /// its state was entered under a request (<c>ProcessPlayers</c>, <c>0x80013318</c>–<c>0x80013328</c>, the body's <c>+0x14</c> and
    /// <c>+0x1A</c>): a stop entered as it goes back to idle plays in place, however its root moves, as a run's stop that carries its
    /// root back to rest does.
    /// </summary>
    /// <param name="faster">
    /// How many times as fast it plays, at the same speed across the ground: its root motion is divided by it. Only Modern
    /// movement's stop asks for other than 1 (<see cref="ModernRules.StopPace"/>).
    /// </param>
    /// <param name="rate">
    /// The share of its pace it plays at, root and all, so it's that much slower across the ground with its feet still planted.
    /// Only Modern movement's climb asks for other than 1 (<see cref="ModernRules.Climb"/>).
    /// </param>
    internal float Animate(IRootMotion animation, float faster = 1, float rate = 1)
    {
        _pace += Pace * faster * rate;
        _played.Clear();
        var forward = 0f;
        for (; _pace >= 1; _pace--)
        {
            var moved = animation.Tick(Request);
            if (animation is Actors.IActorMotion actor)
            {
                if (actor.Entered)
                {
                    _entryRequest = Request;
                    MovingStates = Request == Idle ? 0 : MovingStates + 1;
                }
                _played.Add(new AnimationTick(actor.Entered, _entryRequest, actor.Frame, actor.StateLength));
                AfterTick?.Invoke(actor);
            }
            if (Request != Idle || _entryRequest != Idle)
                forward += moved;
        }
        return forward / faster;
    }

    /// <summary>
    /// What one of its actor's ticks played: whether it entered a state, the request that state was entered under, and its frame
    /// of its state's length.
    /// </summary>
    internal readonly record struct AnimationTick(bool Entered, int EntryRequest, int Frame, int StateLength);

    private readonly List<AnimationTick> _played = [];

    /// <summary>
    /// Its actor's ticks the last <see cref="Animate"/> played, in order: none, one, or more at a faster pace, whose entries and last
    /// frames the actor's state after them doesn't show.
    /// </summary>
    internal IReadOnlyList<AnimationTick> Played => _played;

    /// <summary>Called after each of its actor's ticks in <see cref="Animate"/>, which may change <see cref="Request"/> for the next.</summary>
    internal Action<Actors.IActorMotion>? AfterTick { get; set; }

    /// <summary>The request its animation's state was entered under (<c>+0x1A</c>), 0 as it's made.</summary>
    private int _entryRequest;

    /// <inheritdoc cref="_entryRequest"/>
    internal int EntryRequest => _entryRequest;

    /// <summary>Its actor has been put back in its initial state (<see cref="Actors.IActorMotion.Restart"/>), standing.</summary>
    internal void Restarted() => (_entryRequest, MovingStates) = (Idle, 0);

    /// <summary>
    /// How many states its actor has entered under a request other than standing since it last entered one standing: 1 in a walk's
    /// or run's start.
    /// </summary>
    internal int MovingStates { get; private set; }

    /// <summary>Whether it's asked to stand but still plays a state entered under another request, whose root still moves it.</summary>
    internal bool Stopping => Request == Idle && _entryRequest != Idle;

    /// <summary>
    /// Whether it's <see cref="Stopping"/> a step: a walk's, run's or sneak's. A talk is asked for a tick and plays out under
    /// standing too, but isn't a step, and under Modern movement played at the stop's pace (<see cref="ModernRules.StopPace"/>).
    /// </summary>
    internal bool StoppingStep => Stopping && _entryRequest is Walk or Run or Sneak;

    /// <summary>Moves it <paramref name="forward"/> along its heading, at its scale, and keeps it in its <see cref="Bounds"/>.</summary>
    internal void Advance(float forward)
    {
        Sphere.Position += new Vector3(Heading.X, 0, Heading.Y) * (forward * Scale);
        KeepInBounds();
    }

    /// <summary>Keeps it in its <see cref="Bounds"/>.</summary>
    internal void KeepInBounds()
    {
        if (Bounds is var (min, max))
        {
            Sphere.Position.X = Math.Clamp(Sphere.Position.X, min.X, max.X);
            Sphere.Position.Z = Math.Clamp(Sphere.Position.Z, min.Y, max.Y);
        }
    }

    /// <summary>
    /// Turns it toward <paramref name="to"/> where it stands, <see cref="FaceTurnPerFrame"/> a frame
    /// (<c>Actor::SetFacing</c>'s turn), and lands on it once there. Returns whether it has.
    /// </summary>
    internal bool TurnToward(Vector2 to)
    {
        Heading = Facing.Turn(Heading, to, Cadence.PerTick(FaceTurnPerFrame));
        if (!Facing.Arrived(Heading, to))
            return false;
        Heading = to;
        return true;
    }

    /// <summary>
    /// The stick read past its <see cref="Deadzone"/> (<c>Actor::Move</c>): it sneaks if asked, and otherwise walks
    /// under <see cref="RunTilt"/> and runs from it, turning toward <paramref name="way"/> <see cref="TurnPerFrame"/>
    /// a frame.
    /// </summary>
    /// <param name="tilt">How far the stick is tilted, 0 to 1.</param>
    /// <param name="way">The way the stick points, in the world's X and Z.</param>
    /// <param name="turn">How far it turns this tick, or null for <see cref="TurnPerFrame"/>'s tick.</param>
    internal void Go(float tilt, Vector2 way, bool sneak = false, float? turn = null)
    {
        Request = sneak ? Sneak : tilt >= RunTilt ? Run : Walk;
        Heading = Facing.Turn(Heading, way, turn ?? Cadence.PerTick(TurnPerFrame));
    }

    /// <summary>
    /// Points the stick at the goal, and turns (<c>Actor::MoveTo</c>). The stick follows the goal only
    /// while the body comes nearer than it's been; otherwise it keeps the last way, so a body that
    /// starts facing away walks a short curve. In trek, a body that can't get nearer keeps trying.
    /// Once within its radius, it stops; with nothing left to do, it lets go of its stick.
    /// </summary>
    /// <remarks>
    /// The original runs this once a frame (<c>Body.StepTowardGoal</c>, <c>0x800159c8</c>, from <c>ProcessPlayers</c>), and the
    /// port once a 30 fps frame (<see cref="Cadence"/>), from its first step after it sets off: the test against the goal, the stick
    /// it leaves for the frame, and the frame's ticks counted toward giving up (<c>+0x25c</c> += the frame's delta,
    /// <c>0x80015aa4</c>). So the body walks on to the end of the frame it comes within its radius in, and lets go of its stick
    /// as the next begins, which decides whether its walk's last step carries it on (<see cref="Animate"/>): Shamsuk's walk
    /// to his tower's point 9 (<c>aidyn:script/0x0494</c> node 44) ends half a unit short of it, not a whole one. Tested
    /// each tick, the 0.01 it must come nearer was a tick's, and a walk's slow start counted twice as much toward giving up.
    /// </remarks>
    private void Steer(CollisionWorld world)
    {
        var frame = --_untilSteer < 0;
        if (frame)
            _untilSteer = Cadence.FrameTicks - 1;
        var busy = false;
        if (!Moving)
        {
            // Arrived within the frame: the stick holds till the next.
            if (!frame && Stick != default)
                busy = true;
            else
                Stick = default;
        }
        else if (!frame)
        {
            busy = true;
        }
        else
        {
            busy = true;
            // Under Modern movement, from where its last move would have taken it had a wall not stopped it, as 1.0 steers by
            // where a frame's root motion left it, before the next frame's collision pushes it back out of what it ran into.
            var toGoal = Goal - (_movement == MovementMode.Modern ? Modern.Aim : new Vector2(Sphere.Position.X, Sphere.Position.Z));
            var distance = toGoal.Length();
            if (_nearest - distance > Nearer)
            {
                _nearest = distance;
                if (KeepsToPath)
                    _stalled = 0;
                Stick = Normalize(toGoal) * (Walks ? 0.5f : 0.95f);
            }
            else if (GiveUpTicks is { } most && (_stalled += Cadence.FrameTicks) >= most)
            {
                GiveUp(world);
                return;
            }
            else if (KeepsToPath)
            {
                Stick = Normalize(toGoal) * (Walks ? 0.5f : 0.95f);
            }
            if (distance < GoalRadius || Passed(toGoal))
            {
                Moving = false;
                NextPathStep();
            }
        }
        if (Turning)
        {
            busy = true;
            if (TurnToward(TurnTo))
                Turning = false;
        }
        // MoveTo drops ACTOR_2 with nothing left to do, after this step's Actor::Move.
        if (!busy)
            Steered = false;
    }

    /// <summary>
    /// Puts it at its goal, set down there, facing the way it was turning to if it was, and stops it
    /// (<c>0x80015c28</c>, the decomp's <c>FUN_80019b08</c>). The original's set-down tries again to the side on a
    /// miss; the port's doesn't here, having no random stream to draw from.
    /// </summary>
    private void GiveUp(CollisionWorld world)
    {
        if (StaysWhenStalled)
        {
            ClearPath();
            Stick = default;
            GaveUp = true;
            return;
        }
        Sphere.Position = SetDown(world, new Vector3(Goal.X, Sphere.Position.Y, Goal.Y), Sphere.Radius, null).Position;
        Sphere.Velocity = Vector3.Zero;
        if (Turning)
            Heading = TurnTo;
        Stop();
        PutAtGoal++;
    }

    /// <summary>
    /// How many times it has given up a walk and been put at its goal (<see cref="GiveUpTicks"/>), which shows as a pop: for the
    /// movement comparison (<see cref="MovementCompare"/>).
    /// </summary>
    public int PutAtGoal { get; private set; }

    /// <summary>The most sweeps from on high a set-down makes: the first, and four tries to the side.</summary>
    private const int SetDownTries = 5;

    /// <summary>
    /// Where a sphere at <paramref name="at"/> is set down on the ground (<c>Actor::CheckCollision</c>,
    /// <c>0x80011a64</c>, checked in 1.0's code). With <paramref name="near"/>, it first sweeps from 1 above that
    /// height to 1 below; otherwise, or missing, from a height of 100 to −100, whatever its own. It skips see-through
    /// triangles and rests on the first that faces it in the grid's order, 0.01 above it. Each sweep from on high
    /// that misses moves it a little to the side, by up to 0.25 each way with two draws from
    /// <paramref name="random"/>, and it tries again: four times, or three after a miss near the height. With no
    /// <paramref name="random"/> it doesn't. The original's callers pass one of two shapes: near a height
    /// (<c>(body, y, 1, 0)</c>, a teleport's arrival and a wanderer's spawn), or not (<c>(body, 0, 0, 0)</c>, a
    /// cut-scene's spawn, a body giving up its goal, combat's placing).
    /// </summary>
    /// <param name="near">The height to sweep about first (the original's mode 1), or null for none.</param>
    /// <returns>
    /// Where it rests and whether it found ground. Finding none, it's where its tries to the side left it, at its own
    /// height, as the original leaves the body.
    /// </returns>
    public static (Vector3 Position, bool Grounded) SetDown(CollisionWorld world, Vector3 at, float radius, IRandom? random, float? near = null)
    {
        var tries = 0;
        // Under a roof a mod made solid, as a hut's, its own height tells the floor from the roof.
        if (near is null && SpherePhysics.HasPlacedAt(world, at, radius) && Sweep(at with { Y = at.Y + 1 }, at with { Y = at.Y - 100 }) is { } under)
            return (under, true);
        if (near is { } y)
        {
            if (Sweep(at with { Y = y + 1 }, at with { Y = y - 1 }) is { } close)
                return (close, true);
            tries = 1;
        }
        for (; ; tries++)
        {
            if (Sweep(at with { Y = 100 }, at with { Y = -100 }) is { } ground)
                return (ground, true);
            if (tries >= SetDownTries - 1 || random is null)
                return (at, false);
            Nudge(ref at, random);
        }

        Vector3? Sweep(Vector3 from, Vector3 to) =>
            SpherePhysics.Sweep(world, from, to, radius, skipSeeThrough: true, out var hit, out var normal)
                ? new Vector3(hit.X + normal.X * radius, hit.Y + 0.01f + normal.Y * radius, hit.Z + normal.Z * radius)
                : null;
    }

    /// <summary>
    /// Moves <paramref name="at"/> a little to the side before another sweep down, by up to 0.25 in X and Z, with two draws from
    /// <paramref name="random"/>, an angle and then a reach, as the original's set-downs do (<see cref="SetDown"/>,
    /// <see cref="Combat.CombatMarkers"/>).
    /// </summary>
    internal static void Nudge(ref Vector3 at, IRandom random)
    {
        var angle = random.Float(2 * MathF.PI);
        var reach = random.Float(0.25f);
        at.X += (MathF.Sin(angle) + 1) * 0.5f * reach;
        at.Z += (MathF.Cos(angle) + 1) * 0.5f * reach;
    }

    /// <summary>
    /// A sphere at <paramref name="at"/> rested on the topmost floor under it, found by sweeping a point down from on high
    /// rather than the sphere, so the bands where <see cref="SetDown"/> misses at a crease don't miss it; or null with no
    /// floor under it. The port's, for combat's placing once every try to the side has missed: 1.0 leaves the body where
    /// it was made, under the arena's floor, and it falls through the world (<c>docs/systems/movement.md</c>).
    /// </summary>
    public static Vector3? RestOnFloor(CollisionWorld world, Vector3 at, float radius) =>
        SpherePhysics.SweepNearest(world, at with { Y = 100 }, at with { Y = -100 }, PointRadius, skipSeeThrough: true, minUp: 0.5f,
            out var floor, out _)
            ? at with { Y = floor.Y + radius + 0.01f }
            : null;

    /// <summary>The radius <see cref="RestOnFloor"/> sweeps: a point's, whose band of misses at a crease is too thin to land in.</summary>
    private const float PointRadius = 0.001f;

    /// <summary>
    /// A body of <paramref name="look"/> made at <paramref name="at"/> and set down on the ground (<see cref="SetDown"/>), as
    /// the original's <c>CreateActor</c>, <c>AllocWanderer</c> and combat's <c>CreateBody</c> make one, with its entity's steps
    /// under Modern movement. Whoever spawns it sets the rest.
    /// </summary>
    public static Body Spawn(CollisionWorld world, Vector3 at, EntityBody look, IRandom? random, float? near = null)
    {
        var body = new Body(at, look.Radius, look.Scale) { Rules = ModernRules.Default.For(look), FallsStraight = look.FallsStraight };
        body.Fit(look);
        body.Sphere.Position = SetDown(world, at, look.Radius, random, near).Position;
        return body;
    }

    /// <summary>Reads the stick (<c>Actor::Move</c>, the trek parts): it walks under 80% tilt and runs above.</summary>
    private void Control()
    {
        StandUnlessDying();
        var tilt = Stick.Length();
        if (tilt <= Deadzone)
            return;
        Go(tilt, Stick);
    }

    /// <summary>
    /// The stick's first word on the request (<c>Body.ApplyInput</c>, <c>0x80014FEC</c>): stand, unless it's asked to die. So a death a
    /// script asks of an actor still turning where it stands, or one the screen's fade holds, is played; only a stick past the deadzone
    /// puts a walk, run or sneak over it.
    /// </summary>
    private void StandUnlessDying()
    {
        if (Request != Dying)
            Request = Idle;
    }

    /// <summary>
    /// Its animation as <c>ProcessPlayers</c> (<c>0x80013200</c>–<c>0x800132D4</c>) steps it outside combat, which keeps a death's last
    /// frame: once its actor has entered a state for <see cref="Dying"/> (<see cref="Playing"/>, the body's <c>+0x18</c>) and the
    /// request has gone, <see cref="DeathHeld"/> is set, and from then on the animation plays to the end of the state it's in and stops
    /// there, whatever it's asked for, its state machine no longer stepped. While it's still asked to die it stops there too, but a
    /// state reached at its end under the request plays first. The cut-scenes' actors step through it; combat holds its fallen itself
    /// (<c>Battle.AfterBodies</c>).
    /// </summary>
    /// <remarks>
    /// The original still checks the body's sound keys on a held tick, at the last frame; no profile has a death key there, so the
    /// port, which doesn't step the animation it's handed then, sounds the same.
    /// </remarks>
    public Actors.IActorMotion Mortal(Actors.IActorMotion animation) => new MortalMotion(this, animation);

    private sealed class MortalMotion(Body body, Actors.IActorMotion animation) : Actors.IActorMotion
    {
        public int StateLength => animation.StateLength;

        public int Frame => animation.Frame;

        public int State => animation.State;

        public bool Entered { get; private set; }

        public IReadOnlyList<float>? StepsIn(int request) => animation.StepsIn(request);

        public float Tick(int request)
        {
            var atEnd = animation.Frame >= animation.StateLength;
            if (body.Playing == Dying && request != Dying)
                body.DeathHeld = true;
            // A state its actor reaches at the end under the request is played, so a death asked for at an animation's end starts.
            var keeps = (request == Dying || body.DeathHeld) && atEnd && !(request == Dying && body.Playing != Dying);
            var moved = 0f;
            // Held, the original takes the tick as one that enters a state, as it's at the end: the body takes the request.
            if (keeps)
            {
                Entered = true;
            }
            else
            {
                moved = animation.Tick(request);
                Entered = animation.Entered;
            }
            if (Entered)
                body.Playing = request;
            return moved;
        }
    }

    private static Vector2 Normalize(Vector2 v) => SafeNormalize.Above(v, SpherePhysics.Epsilon * SpherePhysics.Epsilon, Vector2.UnitY);
}
