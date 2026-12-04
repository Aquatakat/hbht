using System.Globalization;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// Every number the enhanced battle camera works by (<see cref="EnhancedCamera"/>), each settable by name from the command line
/// (<c>--battle-camera enhanced,Name=value,…</c>, <see cref="Parse"/>). Angles are in degrees, distances in units, accelerations a second
/// squared, times in ticks.
/// </summary>
public sealed record CameraTuning
{
    public static CameraTuning Default { get; } = new();

    // ---- The lens

    /// <summary>The vertical field of view a shot is judged by: the runtime camera's.</summary>
    public float FieldOfView { get; init; } = 45;

    /// <summary>The narrowest screen judged for, its width over its height.</summary>
    public float Aspect { get; init; } = 4f / 3;

    /// <summary>The share of the half-width and half-height a subject must sit within.</summary>
    public float FrameMargin { get; init; } = 0.85f;

    /// <summary>
    /// The share of the half-height below the middle a subject must sit within: above the conversation box, whose top is two thirds of the
    /// way down, so no one is framed under it.
    /// </summary>
    public float FrameFloor { get; init; } = 0.55f;

    // ---- Motion

    /// <summary>The cap on the aim's acceleration, and its deceleration (units a second squared). Speed isn't capped.</summary>
    public float AimAcceleration { get; init; } = 12;

    /// <summary>
    /// The cap on how fast the view's turn and pitch speed up and slow down (degrees a second squared): quick enough that a new shot's
    /// angle comes in with its place, rather than the view orbiting on once it's there.
    /// </summary>
    public float TurnAcceleration { get; init; } = 200;

    /// <summary>
    /// The cap on how fast its distance from the aim speeds up and slows down, by proportion: its logarithm's acceleration, a second squared.
    /// 1.5 takes a zoom from 7 out to 30 (or back) in about two seconds, at the same pace close in as far out.
    /// </summary>
    public float ZoomAcceleration { get; init; } = 1.5f;

    /// <summary>How quickly the last of a move closes, a second's share: a gentle landing rather than a wobble round the goal.</summary>
    public float Settle { get; init; } = 2.5f;

    /// <summary>The same for the turn and pitch, quicker, so the last of a turn doesn't trail in after the aim has landed.</summary>
    public float TurnSettle { get; init; } = 4;

    /// <summary>
    /// The same for the distance, gentler: how fast it closes on its goal by proportion, near it. It bounds how far a zoom carries on once its
    /// goal turns round, as when the next turn asks for a wide shot while the camera is still closing in.
    /// </summary>
    public float ZoomSettle { get; init; } = 1.5f;

    /// <summary>How far a goal may move in a tick and be followed at its own speed; further, it jumped.</summary>
    public float GoalJump { get; init; } = 1;

    /// <summary>
    /// The most a shot over the shoulder orbits a second, turned straight away along with the way from the character to the target as
    /// they go round it, degrees: as the shot is carried with the character, so the view doesn't trail them. Faster, it catches up after.
    /// </summary>
    public float CarryTurn { get; init; } = 90;

    /// <summary>
    /// How long the player's turn's goal takes to glide onto a shot found anew (a new framing, target or distance), seconds: 95% of the way
    /// (<see cref="Cameras.ShotGlide"/>). Every change of framing in their turn takes about this long, easing in and out, and the camera rides
    /// the glide.
    /// </summary>
    public float GlideTime { get; init; } = 1;

    /// <summary>
    /// What the caps are times while the camera rides the glide in the player's turn: the glide's own course is what keeps the motion
    /// smooth, and the caps only keep a jump far across it from whipping.
    /// </summary>
    public float GlidePace { get; init; } = 3;

    /// <summary>
    /// While gliding, how quickly the turn the shot's carried by (the orbit's and a new framing's easing) follows them, seconds: its speed
    /// follows theirs as a critically damped spring this long, so the view starts and stops turning without a kick.
    /// </summary>
    public float TurnSmoothing { get; init; } = 0.12f;

    /// <summary>
    /// How slowly the shot over the shoulder comes in to stand nearer, seconds: the time over which what's left of the way in falls by e. It
    /// draws back at once to hold what it must, so the view doesn't pump in and out as the bodies shift about.
    /// </summary>
    public float ZoomInTime { get; init; } = 1;

    /// <summary>
    /// Over the shoulder, the speed across the ground, units a second, above which the character counts as walking and the shot doesn't
    /// close in on them (<see cref="ZoomInTime"/>): it closes once they stand (the user's note 706, Nov 22).
    /// </summary>
    public float WalkHoldsZoom { get; init; } = 0.3f;

    /// <summary>
    /// Over the shoulder, how much farther, times, the framing may ask to stand before the shot draws back, while everything it holds is
    /// still on the screen where it stands: so a walk setting off or stopping doesn't pump the distance (the user's note 706, Nov 22).
    /// </summary>
    public float ShoulderSlack { get; init; } = 1.2f;

    /// <summary>
    /// The nearest the eye stands to the body a spell's aim or a volley's hit is about, units: about 28% of the screen's height (the user's
    /// note 4123, Nov 22, on Brenna framed 5.2 from the eye for an Endurance cast: "could be zoomed out a tad").
    /// </summary>
    public float AboutLeast { get; init; } = 7.5f;

    /// <summary>
    /// Entering a blow's aim, the least turn the view makes toward the shot over the attacker's shoulder at the body under the cursor,
    /// degrees, and the highest it frames them from: entering always shows a quick move, the only sign the choosing began (the user's
    /// 992, Nov 28), and the nearest one that holds them both.
    /// </summary>
    public float AimEntryTurn { get; init; } = 10;

    /// <inheritdoc cref="AimEntryTurn"/>
    public float AimEntryPitchMost { get; init; } = 40;

    /// <summary>
    /// Entering a blow's aim, how much higher than the view the nearest shot may stand, degrees (a target seen over the attacker's
    /// shoulder), and by how many degrees of move the way round toward the shoulder shot is preferred to the other.
    /// </summary>
    public float AimEntryRise { get; init; } = 12;

    /// <inheritdoc cref="AimEntryRise"/>
    public float AimEntryPrefer { get; init; } = 5;

    /// <summary>
    /// Where the view is already within <see cref="AimEntryTurn"/> of the shoulder, entering leans in instead: the aim this far toward the
    /// middle of the attacker and the body under the cursor, units, and the distance this share nearer, eased over
    /// <see cref="BlowLeanTicks"/> ticks. A quarter of the way and 8% nearer, the lean of Nov 22 (note 8717), was too little to see.
    /// </summary>
    public float AimLeanAim { get; init; } = 0.5f;

    /// <inheritdoc cref="AimLeanAim"/>
    public float AimLeanClose { get; init; } = 0.12f;

    /// <inheritdoc cref="AimLeanAim"/>
    public int BlowLeanTicks { get; init; } = 20;

    /// <summary>
    /// How smoothly the camera follows whom it's carried with, seconds: the time of a critically damped spring drawing the point it
    /// follows after their body (<see cref="Cameras.FollowPoint"/>), so their stride, a step a frame, and a root stopping and pushing off,
    /// doesn't jolt the view. It trails a walker by twice this times their speed and settles as they stop, never past them. 0 follows the
    /// body exactly.
    /// </summary>
    public float FollowSmoothing { get; init; } = 0.15f;

    /// <summary>Further than this from the body it follows, the point is put on it, not drawn: a body put somewhere.</summary>
    public float FollowReach { get; init; } = 6;

    /// <summary>
    /// The furthest the shot over the shoulder turns by itself from straight behind a character who walks, degrees, the way they head:
    /// its orbit and a new framing bring the camera round to their side at most, never in front of them. Walking toward it themselves,
    /// it's left where it is, as a third person's camera is.
    /// </summary>
    public float MostAcross { get; init; } = 90;

    /// <summary>
    /// A move into an aim, about one, or back from one is a pan, not a cut: <see cref="PanTicks"/> ticks, and
    /// <see cref="PanTicksPerUnit"/> more for each unit the aim travels, no more than <see cref="PanMostTicks"/>, eased in and out. The
    /// player sees where on the field they're aiming.
    /// </summary>
    public int PanTicks { get; init; } = 20;

    public float PanTicksPerUnit { get; init; } = 0.5f;

    public int PanMostTicks { get; init; } = 40;

    /// <summary>
    /// The fastest a pan turns or tilts at its peak, degrees a second: one turning further takes longer than its travel asks for, so a
    /// whip round into an aim is quick and plainly meant, never a snap (the user's 4769, Nov 28: 175° in 20 ticks peaked at 980°/s).
    /// </summary>
    public float PanTurnMost { get; init; } = 250;

    /// <summary>
    /// An AI's walk, or its flight, is shown from near where it ends: the eye moves with the walker by this share of the way they walk,
    /// no more than <see cref="WalkPanMost"/> units, and turns after them, so the view turns to face them and whom they act on as they
    /// come rather than tracking alongside.
    /// </summary>
    public float WalkPan { get; init; } = 0.3f;

    /// <inheritdoc cref="WalkPan"/>
    public float WalkPanMost { get; init; } = 8;

    /// <summary>
    /// The yaws an AI's walk's end is tried from, degrees turned from straight ahead of the walker (they come at the eye); its pitches are
    /// <see cref="PlannedPitches"/>.
    /// </summary>
    public float[] WalkYaws { get; init; } = [40, -40, 60, -60, 80, -80, 100, -100];

    /// <summary>
    /// How far either side along an AI's walk its rail's points are averaged over, units, rounding its corners: the way its shot rides
    /// (<see cref="EnhancedCamera"/>).
    /// </summary>
    public float WalkRound { get; init; } = 1.5f;

    /// <summary>
    /// How smoothly an AI's walk's shot goes along its rail after the walker, seconds: how far along they are is tracked, place and speed,
    /// as a critically damped pair this long, which doesn't trail a steady walker, so their stride's unevenness doesn't shake it.
    /// </summary>
    public float WalkSmoothing { get; init; } = 0.3f;

    /// <summary>The aim's cap times this while the player aims, so the reticle stays near the middle of the screen as it moves.</summary>
    public float AimingAcceleration { get; init; } = 6;


    /// <summary>
    /// While its aim has far to go, the camera stands back at least this times the way left, so a move across the field is a swoop that
    /// keeps both ends in view rather than a close pan over the ground between; it comes down as it arrives. 0 for none, the default: a
    /// long move is cut instead (<see cref="CutDistance"/>, <see cref="CutTurn"/>).
    /// </summary>
    public float TravelZoom { get; init; }

    /// <summary>The nearest the eye comes to what it aims at.</summary>
    public float NearestDistance { get; init; } = 3;

    /// <summary>A goal whose aim is further than this from the camera's is cut to rather than moved to: a move across the field.</summary>
    public float CutDistance { get; init; } = 30;

    /// <summary>A goal turned further than this from the camera's yaw, degrees, is cut to as well: a swing round to the other side.</summary>
    public float CutTurn { get; init; } = 120;

    /// <summary>
    /// A goal pitched further than this from the camera's, degrees, is cut to: into or out of an aim's or an area's view from above, which
    /// moved to under the caps spends seconds looking at the ground between.
    /// </summary>
    public float CutPitch { get; init; } = 35;

    /// <summary>
    /// A player's turn opens on the character's own shot over the shoulder, found afresh, cut to unless its aim is nearer than this to the
    /// shot shown and it's turned less than <see cref="EnterCutTurn"/> degrees, where it's glided to: a cut of a few degrees reads as a
    /// glitch, and a move a long way from the last turn's shot swept the eye past them.
    /// </summary>
    public float EnterCutDistance { get; init; } = 8;

    /// <inheritdoc cref="EnterCutDistance"/>
    public float EnterCutTurn { get; init; } = 30;

    /// <summary>
    /// A turn of the player's come back to (from a menu or an aim) keeps the shot shown only where it's the same character's shot over the
    /// shoulder already: turned less than this many degrees from the one found afresh, its aim within <see cref="EnterKeepAim"/> and its
    /// distance within the share <see cref="EnterKeepZoom"/>. A turn's first opening never keeps the shot shown: the user's 16272 (Nov 23),
    /// Alaron's turn opened on a watching stop from across the field, kept because it served.
    /// </summary>
    public float EnterKeepTurn { get; init; } = 8;

    /// <inheritdoc cref="EnterKeepTurn"/>
    public float EnterKeepAim { get; init; } = 1.5f;

    /// <inheritdoc cref="EnterKeepTurn"/>
    public float EnterKeepZoom { get; init; } = 1.2f;

    /// <summary>How far beyond the battlefield's grid a director's shot may put its eye: the walls and cliffs round it are scenery without collision.</summary>
    public float FieldMargin { get; init; } = 1;

    /// <summary>How far above the ground the eye is kept.</summary>
    public float FloorClearance { get; init; } = 1;

    // ---- Sight lines

    /// <summary>The sphere a sight line is swept with against the arena's collision.</summary>
    public float SightRadius { get; init; } = 0.1f;

    /// <summary>A body across a sight line hides what's behind it, taken as this times its radius; 0 for bodies hiding nothing.</summary>
    public float BodyOcclusion { get; init; } = 1.2f;

    /// <summary>
    /// The new camera's sight test (<see cref="CameraArena.Showing"/>, docs/battle-camera-design.md section 8): a body is seen when at
    /// least this share of its sight points show (rule 3, "most of the struck body showing"): 4 of 7.
    /// </summary>
    public float SightShowsLeast { get; init; } = 0.55f;

    /// <summary>In the new camera's sight test, a body across a sight line is an upright capsule this times its radius across.</summary>
    public float SightBodyWidth { get; init; } = 1;

    /// <summary>
    /// What one of the new camera's sight tests counts toward <see cref="CameraArena.SightTests"/>, the planner's work: its seven sight
    /// points' sweeps cost about this many of the old test's, which a unit of <see cref="PlannerSightWork"/> was measured by.
    /// </summary>
    public int SightTestCount { get; init; } = 2;

    /// <summary>
    /// 1 for the graded sight test and the clutter by size (Nov 29's rules 3 and 18); 0 for the test before them (a body seen while
    /// neither the arena nor another body at <see cref="BodyOcclusion"/> crosses the line to its middle or its top) and a flat
    /// <see cref="TakeBystander"/> a body in frame, kept to measure the change against.
    /// </summary>
    public int SightGraded { get; init; } = 1;

    /// <summary>
    /// Taken off a shot's score, times a subject's weight, for each subject it holds but can't see. A body is seen while its upper half is:
    /// the sight lines to its middle and its top are both clear (<see cref="SightLines.Hidden"/>), its legs hidden or not.
    /// </summary>
    public float OcclusionPenalty { get; init; } = 2;

    // ---- Events: the original's shots, kept clear

    /// <summary>Ticks between looks at whether the shot's subjects are hidden, and at a better framing.</summary>
    public int DecideEvery { get; init; } = 15;

    /// <summary>Turns from the original's shot tried when it hides a subject, degrees.</summary>
    public float[] EventYaws { get; init; } = [25, -25, 50, -50, 80, -80, 120, -120, 180];

    /// <summary>Raises of its pitch tried with each, degrees.</summary>
    public float[] EventPitches { get; init; } = [0, 15, 30];

    /// <summary>Times its distance tried with each.</summary>
    public float[] EventScales { get; init; } = [1, 1.3f];

    /// <summary>Looks in a row the original's shot must be clear before the camera goes back to it.</summary>
    public int ClearChecks { get; init; } = 3;

    // ---- An AI's turn: one shot, planned

    /// <summary>The step between the yaws tried for an AI's turn, all the way round, degrees.</summary>
    public float PlannedYawStep { get; init; } = 15;

    /// <summary>Pitches tried for an AI's turn, degrees.</summary>
    public float[] PlannedPitches { get; init; } = [12, 20, 30, 40];

    /// <summary>The pitch liked best for an AI's turn, degrees.</summary>
    public float PlannedPitch { get; init; } = 20;

    /// <summary>
    /// Taken off for each radian an AI's turn's shot is turned from the next player's turn's likely shot (over that character's shoulder at
    /// its nearest enemy), beside <see cref="TurnCost"/> for the turn from the shot now: the way that disrupts both least.
    /// </summary>
    public float NextTurnCost { get; init; } = 0.4f;

    // ---- The player's targets

    /// <summary>Half the cone, about the way the character points (or walks), an enemy must be in to be a target.</summary>
    public float ConeAngle { get; init; } = 20;

    /// <summary>Half the cone the target held stays in, wider, so the stick's wobble doesn't drop it.</summary>
    public float ConeHold { get; init; } = 45;

    /// <summary>
    /// The farthest across the ground an enemy may be to be a target. Farther, no shot over the shoulder holds both within
    /// <see cref="MaxDistance"/>, and the camera follows behind the character as the original's does.
    /// </summary>
    public float TargetRange { get; init; } = 30;

    /// <summary>The farthest the target held may be and stay it, further, so walking at the edge of the range doesn't flick it.</summary>
    public float TargetRangeHold { get; init; } = 38;

    /// <summary>
    /// Ticks the target held stays it once it has left its cone or its range, unless the player turns back to it: a stick held across
    /// the edge doesn't flick the camera between it and nothing.
    /// </summary>
    public int LoseHold { get; init; } = 45;

    /// <summary>
    /// How many ticks a target let go is still shot over the shoulder at, with none in its place: so heading past one toward another goes
    /// straight from one to the other, not through the trailing shot between them.
    /// </summary>
    public int TrailAfter { get; init; } = 30;

    /// <summary>
    /// The target held stays it while it's within this across the ground and the character doesn't head away from it by more than
    /// <see cref="HoldNearAngle"/>: running round a pack for a backstab keeps the camera on it.
    /// </summary>
    public float HoldNear { get; init; } = 10;

    /// <summary>
    /// How far from the way to the target held near the character may head and keep it, degrees: round it, not away from it. Walking past
    /// it or away, it's let go as one out of its cone is (<see cref="LoseHold"/>), and the shot stops orbiting it.
    /// </summary>
    public float HoldNearAngle { get; init; } = 110;

    /// <summary>Enemies within this of the target, across the ground, are framed with it: a pack is shown whole, centred.</summary>
    public float ClusterRadius { get; init; } = 8;

    /// <summary>
    /// The pack is framed only while the target is within this of the character; further, the shot looks at its middle but holds only the
    /// target, small beyond the character, rather than drawing back to hold them all.
    /// </summary>
    public float PackRange { get; init; } = 14;

    /// <summary>The weight of the target's pack, each, beside the character's and the target's 1.</summary>
    public float ClusterWeight { get; init; } = 0.5f;

    /// <summary>
    /// Over how much of <see cref="ClusterRadius"/> (from the target) and <see cref="PackRange"/> (from the character) a body fades into the
    /// pack and out of it, units: so it comes into the framing and the aim's lead bit by bit, not all at once.
    /// </summary>
    public float PackFade { get; init; } = 3;

    /// <summary>
    /// Taken off a shot, up to this, for framing two who deal with each other, a party member and their enemy, the other way round from
    /// how the battle's vantage sees them (<see cref="ScreenSide"/>, <see cref="Vantage"/>).
    /// </summary>
    public float SideCost { get; init; } = 1.5f;

    /// <summary>
    /// How far right of their enemy a party member is framed on the right before it costs nothing, as a share of the lens's half-width
    /// (on the left, as far left): over the shoulder, off to their side.
    /// </summary>
    public float SideAcross { get; init; } = 0.3f;

    /// <summary>
    /// How much how near the cone's middle an enemy is counts, <c>1 − (angle/ConeAngle)²</c> times this, beside how near it is
    /// (<see cref="NearScale"/>): within the cone, the nearer is likelier.
    /// </summary>
    public float AngleWeight { get; init; } = 0.5f;

    /// <summary>How fast a target's worth falls with its distance: nearer is likelier.</summary>
    public float NearScale { get; init; } = 6;

    /// <summary>
    /// How much likelier another enemy must be than the target held to take its place. Within <see cref="StrikeRange"/>, how much nearer,
    /// units.
    /// </summary>
    public float TargetMargin { get; init; } = 0.5f;

    /// <summary>
    /// Ticks in a row another enemy must be that much likelier to take the target's place, or, with none held, the likeliest to be taken:
    /// this many for one within <see cref="TargetQuickRange"/>, rising to <see cref="TargetHoldFar"/> for one at <see cref="TargetRange"/>.
    /// So a new target near is taken quickly, one across the field only once the player has headed for it a while.
    /// </summary>
    public int TargetHold { get; init; } = 15;

    /// <inheritdoc cref="TargetHold"/>
    public int TargetHoldFar { get; init; } = 90;

    /// <inheritdoc cref="TargetHold"/>
    public float TargetQuickRange { get; init; } = 10;

    /// <summary>
    /// Within this of the character across the ground, an enemy is a target by how near it is alone, wherever in front of them it is (not
    /// headed away from by more than <see cref="HoldNearAngle"/>): among a pack within reach, whom the camera looks at hardly matters, and
    /// the shot over the shoulder doesn't orbit it (<see cref="ShoulderNear"/>).
    /// </summary>
    public float StrikeRange { get; init; } = 5;

    // ---- The vantage: the side every shot is taken from

    /// <summary>
    /// How far the battle's vantage stands off the line between the party's middle and the enemies', times the line's length, and the
    /// least it stands off it (<see cref="Vantage"/>).
    /// </summary>
    public float VantageReach { get; init; } = 0.6f;

    /// <inheritdoc cref="VantageReach"/>
    public float VantageNearest { get; init; } = 10;

    /// <summary>
    /// The vantage is placed again once the line between the party and the enemies has turned this far, degrees, from the one it was
    /// placed for, as well as when a reserve comes onto the field, or the line's middle or length has moved by more than half the reach
    /// it was placed with.
    /// </summary>
    public float VantageTurn { get; init; } = 60;

    // ---- An arrow, a throw or a spell at someone further off: loosed, then the hit

    /// <summary>An action at someone further than this from the one who acts is shown as two shots: the loosing, then the hit.</summary>
    public float ReleaseDistance { get; init; } = 6;

    /// <summary>The share of its way an arrow, a throw or a flask has flown when the camera cuts to its target.</summary>
    public float HitAt { get; init; } = 0.5f;

    /// <summary>Ticks after a spell's visual starts at its caster's strike that the camera cuts to its target.</summary>
    public int ReleaseBeat { get; init; } = 10;

    /// <summary>
    /// The fewest ticks the loosing is shown before the cut to the hit, unless the blow lands first: a spell's visual may start early in its
    /// caster's cast, and cut to so soon the loosing was gone before it was seen.
    /// </summary>
    public int LoosingTicks { get; init; } = 45;

    /// <summary>
    /// How far the hit's shot is turned from looking along the way the missile came, degrees, toward the vantage's side: the target seen
    /// three-quarters on, the missile coming in from the side the loosing was shot from.
    /// </summary>
    public float HitTurn { get; init; } = 35;

    // ---- Framing the character and the target: over the shoulder

    /// <summary>Pitches tried, degrees: low first, over the shoulder. None from high above, which loses the third person's feel.</summary>
    public float[] Pitches { get; init; } = [4, 8, 12, 18, 24, 30];

    /// <summary>
    /// The shot over the shoulder doesn't orbit a target within <see cref="StrikeRange"/> (<see cref="CarryTurn"/>), and orbits one further
    /// only as far as it's beyond that, in full this much beyond: near, the way over their shoulder at it means little, and would swing
    /// round as they step about it.
    /// </summary>
    public float ShoulderNear { get; init; } = 3;

    /// <summary>
    /// How long a new framing takes to swing onto, seconds, its turn, pitch and distance easing in and out along the smoothest way there (a
    /// minimum-jerk curve): over the shoulder, found only once the character or the target has left the one held, and, with no enemy
    /// ahead, a view cleared of what hides the character. Longer for a swing so far round it would turn faster than
    /// <see cref="FramingTurn"/>.
    /// </summary>
    public float SwingTime { get; init; } = 2;

    /// <summary>
    /// How many ticks in a row the framing held over the shoulder may hide the character or the target before it's found again: a body
    /// passing between them for a moment doesn't swing the view. One out of the frame is found again at once.
    /// </summary>
    public int HiddenPatience { get; init; } = 45;

    /// <summary>The fastest a swing onto a new framing turns, degrees a second (<see cref="SwingTime"/>).</summary>
    public float FramingTurn { get; init; } = 60;

    /// <summary>Turns tried from straight over the character's shoulder at the target (or from the view now, with none), degrees.</summary>
    public float[] Yaws { get; init; } = [0, 15, -15, 30, -30, 50, -50, 80, -80, 120, -120];

    /// <summary>
    /// The turns tried in the player's turn and its aim at a blow: no further round than over the shoulder, so the character is seen from
    /// behind, never from the side or the front, however the pack stands.
    /// </summary>
    public float[] ShoulderYaws { get; init; } = [0, 15, -15, 30, -30, 45, -45];

    /// <summary>
    /// Under Start Early's director, the lowest the shot over the shoulder stands in a turn the player plays, degrees: walking, it fell to
    /// 6°, the arena's wall and sky filling the frame (the user's note 2857, Nov 23). The low angle they liked is the watch's.
    /// </summary>
    public float ShoulderLeast { get; init; } = 10;

    /// <summary>Under Start Early's director, the fastest the shot over the shoulder turns while the character walks, degrees a second.</summary>
    public float WalkTurnMost { get; init; } = 38;

    /// <summary>
    /// Under Start Early's director, how far out from the middle of the frame the pack or target a resting shot over the shoulder is named
    /// for may sit, a share of the half-width: past it the shot turns toward it, or is on the character alone.
    /// </summary>
    public float ShoulderPackWithin { get; init; } = 0.7f;

    /// <summary>The most the resting shot over the shoulder turns about its aim to bring its pack within <see cref="ShoulderPackWithin"/>, degrees.</summary>
    public float ShoulderPackTurn { get; init; } = 45;

    /// <summary>The fastest the director's own shots change pitch in a turn the player plays, outside cuts, degrees a second.</summary>
    public float ControlPitchRate { get; init; } = 20;

    /// <summary>The pitch liked best, degrees: over the shoulder.</summary>
    public float PreferredPitch { get; init; } = 12;

    /// <summary>
    /// A turn the player walks keeps one height (<c>EnhancedCamera.Height</c>): its pitch eases at no more than this many degrees a
    /// second, to no more than <see cref="TurnRise"/> above <see cref="PreferredPitch"/> however high the framing would go (its opening's
    /// too), and the shot over the shoulder holds no farther than <see cref="TurnReach"/> times the opening's distance.
    /// </summary>
    public float TurnPitchRate { get; init; } = 10;

    /// <inheritdoc cref="TurnPitchRate"/>
    public float TurnRise { get; init; } = 6;

    /// <inheritdoc cref="TurnPitchRate"/>
    public float TurnReach { get; init; } = 1.3f;

    /// <summary>The nearest and farthest a framed shot goes from its aim.</summary>
    public float MinDistance { get; init; } = 6;

    /// <inheritdoc cref="MinDistance"/>
    public float MaxDistance { get; init; } = 35;

    /// <summary>
    /// The farthest a shot over the shoulder goes from its aim, which is near the character: the character stays large, the target
    /// small beyond them if it's far off.
    /// </summary>
    public float ShoulderDistance { get; init; } = 14;

    /// <summary>
    /// A shot over the shoulder aims this share of the way from the character to whom they head for, but no further than
    /// <see cref="AimLeadMost"/>: the character in the lower part of the screen, what's ahead above them.
    /// </summary>
    public float AimLead { get; init; } = 0.35f;

    /// <inheritdoc cref="AimLead"/>
    public float AimLeadMost { get; init; } = 3;

    /// <summary>
    /// With no enemy ahead, how far ahead of the character the aim leads, as how long from now: where the point that follows them will be
    /// then, seconds, no further than <see cref="AimLeadMost"/>. So it's on them standing, a little ahead walking and more running.
    /// </summary>
    public float LeadTime { get; init; } = 0.6f;

    /// <summary>
    /// How far, degrees, the way a slowing character goes may turn from the lead the aim rests at before it follows the new way: slowing
    /// the same way, the lead rests where it got to, so the view doesn't ease back as they stop.
    /// </summary>
    public float LeadRestAngle { get; init; } = 45;

    /// <summary>The least lead, units, a turn about or across takes the aim's lead from where it rests: below it, a stop's last drift.</summary>
    public float LeadRestTurned { get; init; } = 0.3f;

    /// <summary>
    /// How slowly the aim's lead from the character changes in their turn, seconds: it follows where it's wanted (toward the pack over the
    /// shoulder, the way they go with no enemy ahead) as a critically damped spring this long, so it neither jumps nor swings.
    /// </summary>
    public float LeadSmoothing { get; init; } = 0.25f;

    /// <summary>Taken off for each radian a framing turns the view from where it is.</summary>
    public float TurnCost { get; init; } = 0.4f;

    /// <summary>
    /// Taken off for each radian of pitch from the one liked best. A radian of it costs less than a subject hidden
    /// (<see cref="OcclusionPenalty"/>), so a shot goes high only where no lower one sees the target.
    /// </summary>
    public float PitchCost { get; init; } = 1.2f;

    /// <summary>Taken off for each unit of distance.</summary>
    public float DistanceCost { get; init; } = 0.01f;

    /// <summary>Taken off for each radian the eye is turned from straight behind the character, looking at the target.</summary>
    public float ShoulderCost { get; init; } = 0.8f;

    /// <summary>How much better another framing must score to replace the one held.</summary>
    public float SwitchMargin { get; init; } = 0.3f;

    // ---- Aiming

    /// <summary>The pitch a ranged aim looks down from, degrees.</summary>
    public float AimPitch { get; init; } = 55;

    /// <summary>The pitch an area spell's placement looks down from, degrees: near enough straight down, with the screen's up still the stick's.</summary>
    public float TopDownPitch { get; init; } = 80;

    /// <summary>How far an aiming shot stands from the reticle, which it keeps in the middle of the screen; further only to hold its ring.</summary>
    public float AimDistance { get; init; } = 20;

    /// <summary>
    /// The share of the half-height below the middle an area's ring may come down to as it's placed, as near as holds it: to the
    /// conversation box's top (<see cref="FrameFloor"/> is above it), so the ring fills the screen above the box.
    /// </summary>
    public float AreaFloor { get; init; } = 0.64f;

    /// <summary>
    /// The weight of a spell's reach, a point of its ring beyond its targets, as the spell is aimed at targets (state 10): some of the ring is
    /// shown where it can be, beside all of the targets and the caster.
    /// </summary>
    public float ReachWeight { get; init; } = 0.5f;

    /// <summary>
    /// The most the reach may draw an aimed spell's shot back, times the distance holding the caster and the targets alone: a wider
    /// spell's ring, far beyond its targets, isn't shown, so they aren't small and at the screen's edge.
    /// </summary>
    public float ReachStretch { get; init; } = 1.4f;

    /// <summary>The caps on the camera's motion.</summary>
    // ---- Start Early's director (BattleDirector, BeatShots)

    /// <summary>
    /// How far ahead a beat to come is held, as a share over the time the aim takes to cross to it at its cap: a beat is in the goal from
    /// <c>PlanSlack × 2√(d / AimAcceleration)</c> seconds before it strikes, plus <see cref="PlanMargin"/>, so the camera arrives as it lands.
    /// </summary>
    public float PlanSlack { get; init; } = 1.3f;

    /// <summary>The ticks a beat to come is held before it strikes beyond its crossing (<see cref="PlanSlack"/>).</summary>
    public int PlanMargin { get; init; } = 20;

    /// <summary>The most ticks ahead a beat to come is held: four seconds.</summary>
    public int PlanMost { get; init; } = 240;

    /// <summary>
    /// The most ticks ahead a result already scheduled is gathered into a stop's subject (<see cref="BattleDirector.WatchStop.Later"/>):
    /// ten seconds. Which results belong to a stop looks this far; which beats are near enough to act on stays within <see cref="PlanMost"/>.
    /// </summary>
    public int StopLifeMost { get; init; } = 600;

    /// <summary>
    /// The ticks before a beat strikes from which, if the shot shown still doesn't hold it, the director cuts to one that does, so no result
    /// is ever off the screen. The planned move usually lands first.
    /// </summary>
    public int BeatCutAhead { get; init; } = 10;

    /// <summary>The farthest the eye stands from the beats one shot holds (<see cref="BeatShots"/>): wide shots are welcome.</summary>
    public float BeatDistance { get; init; } = 40;

    /// <summary>The pitches a shot holding several beats is tried at, low across the field first, up to near enough straight down.</summary>
    public float[] BeatPitches { get; init; } = [20, 35, 50, 65, 80];

    /// <summary>The step, degrees, of the yaws all the way round that a shot holding several beats is tried at.</summary>
    public float BeatYawStep { get; init; } = 30;

    /// <summary>The pitch a shot holding several beats is liked best at.</summary>
    public float BeatPitch { get; init; } = 30;

    /// <summary>What an action's combatant counts for beside the result it deals, in a shot holding beats: shown where it fits.</summary>
    public float SourceWeight { get; init; } = 0.5f;

    /// <summary>The radius a turn's combatant is held by when the composer asks whether its turn can open on a beat.</summary>
    public float TurnRadius { get; init; } = 0.6f;

    /// <summary>The ticks after a body walking in the drawing stops that it's still held on the screen, so where its walk ended is seen.</summary>
    public int WalkerAfter { get; init; } = 30;

    /// <summary>What a body walking in the drawing, outside the action led with, counts for in a shot: shown where it fits.</summary>
    public float WalkerWeight { get; init; } = 0.5f;

    /// <summary>How far across the ground a body drawn moves in a drawn tick to count as walking: more than the crowd's nudges.</summary>
    public float WalkerStep { get; init; } = 0.02f;

    /// <summary>
    /// How many times its zoom's caps the director's shot draws back by, to hold what else is happening (a result, a walker): the view widens
    /// quicker than it closes in.
    /// </summary>
    public float DrawBackPace { get; init; } = 3;

    /// <summary>How far a body walks from where it set off before it's held on the screen: a step about isn't a walk.</summary>
    public float WalkerLeast { get; init; } = 0.5f;

    /// <summary>The farthest a walker's walk's end is from it for the end to be held besides it from the start.</summary>
    public float WalkerEndReach { get; init; } = 40;

    /// <summary>How far ahead, seconds, a walker is held besides where it is, its end too far: the camera trails a goal that moves.</summary>
    public float WalkerLead { get; init; } = 0.75f;

    /// <summary>How long, seconds, a walker's speed is evened over, its stride being uneven.</summary>
    public float WalkerSmoothing { get; init; } = 0.15f;

    /// <summary>The least weight a subject has for a shot to have to hold it to serve (<see cref="ShotFinder.Serves"/>).</summary>
    public float ServeWeight { get; init; } = 0.5f;

    /// <summary>
    /// How many times as far from its main subjects as a shot of them from its own way round would stand a shot shown may be and still
    /// serve (<see cref="ShotFinder.Serves"/>): everything on the screen but small doesn't.
    /// </summary>
    public float ServeStretch { get; init; } = 1.5f;

    /// <summary>
    /// How many ticks in a row the character stands still in their turn before the shot is held as it is, while it still holds them and
    /// their target: standing still means a still camera. Long enough to pass over the stride's pauses.
    /// </summary>
    public int StandTicks { get; init; } = 8;

    /// <summary>
    /// How far a walker's walk must go, units across the ground, to be worth drawing back for, unless holding it is cheap
    /// (<see cref="WalkerCheap"/>).
    /// </summary>
    public float WalkerWorth { get; init; } = 3;

    /// <summary>A walker held where that draws the goal back by no more than this many times its distance, whether it matters or not.</summary>
    public float WalkerCheap { get; init; } = 1.4f;

    /// <summary>
    /// How near a party member a hostile walker's walk ends, or a party member's ends near an enemy, for it to matter, and so be worth a
    /// draw-back of up to <see cref="WalkerMost"/>.
    /// </summary>
    public float WalkerMatters { get; init; } = 8;

    /// <summary>The most a draw-back for walkers alone widens the goal by, times its distance.</summary>
    public float WalkerMost { get; init; } = 2.5f;

    /// <summary>The fewest ticks a draw-back for walkers is kept once taken, before it eases back in at <see cref="ZoomInTime"/>'s pace.</summary>
    public int WalkerKeep { get; init; } = 150;

    /// <summary>
    /// The most degrees a goal turns from one tick to the next and still be the shot a draw-back for walkers was laid over; past it (or
    /// its distance or aim moved by more than a quarter of its distance) it's another shot, and the draw-back is let go.
    /// </summary>
    public float BackSameTurn { get; init; } = 20;

    /// <summary>
    /// The watch's drift (docs/systems/cameras.md, "The watch"): while the player only watches, the shot orbits its aim at this many
    /// degrees a second, so the camera is never at rest unless the player has the stick (the user's "slowly rotate around that", Nov 22).
    /// </summary>
    public float WatchTurn { get; init; } = 5;

    /// <summary>How quickly the drift's rate may change, degrees a second squared: its start, its stop and its turning round are eases.</summary>
    public float WatchEase { get; init; } = 12;

    /// <summary>How far ahead the drift looks, seconds, for the eye going where it would lose what it holds.</summary>
    public float WatchAhead { get; init; } = 0.5f;

    /// <summary>Every how many ticks it looks ahead: the sight lines cost too much to look every tick.</summary>
    public int WatchLook { get; init; } = 10;

    /// <summary>
    /// The farthest the drift turns a shot from the one planned, degrees: there it eases to rest, so a shot held long isn't carried round
    /// to an angle nobody chose.
    /// </summary>
    public float WatchMost { get; init; } = 90;

    /// <summary>
    /// Where the drift is blocked, how fast the shot pushes in instead, a share of its distance a second (at 0.05 it moved the eye
    /// under 0.3 units a second from a stop, which is at rest by the watch's own measure), and the most it
    /// pushes in: so the camera still moves while the player watches.
    /// </summary>
    public float WatchPush { get; init; } = 0.08f;

    /// <inheritdoc cref="WatchPush"/>
    public float WatchPushMost { get; init; } = 0.12f;

    /// <summary>
    /// The battle's intro, its first turn the player's: how much farther out than the turn's shot it starts, a share of the distance,
    /// pushing in along the turn's own line to arrive at it at rest as the turn opens (<see cref="EnhancedCamera"/>).
    /// </summary>
    public float IntroPush { get; init; } = 0.1f;

    /// <summary>
    /// Where the drift is blocked both ways round and its push in would lose what the shot holds, the most it draws out instead, at
    /// <see cref="WatchPush"/>'s pace, a share of its distance: a widening holds what it held, so it can go on longer than a push in.
    /// </summary>
    public float WatchPushOut { get; init; } = 0.4f;

    /// <summary>
    /// The watch's push in (<see cref="WatchMoveKind.Push"/>): a share of the distance a second, at 7.5 enough to move the eye past the
    /// at-rest measure's 0.3 units a second with <see cref="WatchPushTurn"/>; and the most it pushes in, after which it orbits.
    /// </summary>
    public float WatchPushRate { get; init; } = 0.06f;

    /// <inheritdoc cref="WatchPushRate"/>
    public float WatchPushDeep { get; init; } = 0.18f;

    /// <summary>The slight turn a push in carries, degrees a second, so it isn't a zoom alone.</summary>
    public float WatchPushTurn { get; init; } = 3;

    /// <summary>
    /// Drawn ticks before a turn of the player's opens (<see cref="BattleComposer.TurnOpensIn"/>) within which the watch sets off on no
    /// new shot of its own: the turn's cut would cut it short (the user's note 738).
    /// </summary>
    public int WatchQuiet { get; init; } = 0;

    /// <summary>
    /// The most drawn ticks the watch keeps quiet while the run-ahead is still looking for what comes next (<see cref="BattleComposer.Looking"/>),
    /// and after, while the turn of the player's it found waits to open: a long search doesn't freeze the watch's way.
    /// </summary>
    public int LookingMost { get; init; } = 60;

    /// <summary>
    /// The turn into a shot, degrees, past which its move carries the turn on; within it (and the view turning no faster than a drift),
    /// the move goes the other way from the last orbit.
    /// </summary>
    public float WatchArrival { get; init; } = 15;

    /// <summary>The farthest round, degrees, a walkers' stop is gone to: farther, the walk is filmed by the director's own shot.</summary>
    public float WalkersTurnMost { get; init; } = 60;

    /// <summary>
    /// A beat about to strike that the move under way will hold within this share of the lens's margins as it strikes isn't cut to while
    /// watching: the camera arrives in the hold instead.
    /// </summary>
    public float WatchCutMargin { get; init; } = 0.8f;

    /// <summary>
    /// While the player watches, how far the aim may have to go to one of the director's own shots before it's cut to rather than flown to,
    /// units (<see cref="CutDistance"/> otherwise): a reserve walking on 40 away was cut to.
    /// </summary>
    public float WatchCutDistance { get; init; } = 60;

    /// <summary>A pan's turn with walkers, degrees a second: the aim following the walk is most of the motion.</summary>
    public float WatchPanTurn { get; init; } = 2;

    /// <summary>
    /// A result's source within this of its subject, units, is a blow in a melee, which the watch orbits; farther, or none, the result
    /// lands on one body from afar, which it pushes in on.
    /// </summary>
    public float WatchMelee { get; init; } = 3.5f;

    /// <summary>
    /// An orbit's rate scales with the shot's distance over this, within <see cref="WatchOrbitScaleLeast"/> and
    /// <see cref="WatchOrbitScaleMost"/>: a close shot turns slower.
    /// </summary>
    public float WatchOrbitAt { get; init; } = 9;

    /// <summary>
    /// The least and the most an orbit's rate is scaled by its shot's distance (<see cref="WatchOrbitAt"/>). Two numbers and not a pair:
    /// a tape keeps the tuning as JSON, which wrote a pair as nothing, so every replay orbited at no rate where the game orbited.
    /// </summary>
    public float WatchOrbitScaleLeast { get; init; } = 0.75f;

    /// <inheritdoc cref="WatchOrbitScaleLeast"/>
    public float WatchOrbitScaleMost { get; init; } = 1.3f;

    /// <summary>
    /// The watch's stops: the ticks before a result strikes by which the camera is to have arrived at the stop featuring it, and how long a
    /// stop's shot is flown to ahead of that (<see cref="Flight"/>).
    /// </summary>
    public int WatchArrive { get; init; } = 30;

    /// <summary>How many ticks after a result strikes the camera may still arrive at its stop, where there wasn't time to arrive before.</summary>
    public int WatchLate { get; init; } = 20;

    /// <summary>
    /// While the player only watches, the ticks beyond the view's reach of B's changed shot within which a result's stop already known to
    /// come has the goal the camera has kept rather than B's shot set off toward (<c>BattleDirector.HoldOff</c>); 0 adopts B's shot as it
    /// changes, as before.
    /// </summary>
    public int HoldOffDwell { get; init; } = 60;

    /// <summary>
    /// The least change of B's shot, degrees round and units of aim, that is held off for a stop to come (<see cref="HoldOffDwell"/>): a
    /// smaller one is adopted as before, the move to it no greater than the stop's own from there. The churn's measure of a goal
    /// abandoned uses the same 10° and 2 units.
    /// </summary>
    public float HoldOffTurn { get; init; } = 10;

    public float HoldOffAim { get; init; } = 2;

    /// <summary>The most the composer delays a result for the camera's travel to it (<see cref="BeatShots.Travel"/>): two and a half seconds.</summary>
    public int TravelMost { get; init; } = 150;

    /// <summary>
    /// Two results share a stop where the bodies of both spread across the ground no more than this many times the wider of either alone
    /// (<see cref="BeatShots.SharesStop"/>): a pack on one party member is one stop.
    /// </summary>
    public float StopWiden { get; init; } = 1.35f;

    /// <summary>The spread across the ground, units, any result's bodies count as at least, when two are compared for one stop.</summary>
    public float StopNear { get; init; } = 4.5f;

    // ---- Moments (docs/battle-camera-design.md, section 6)

    /// <summary>
    /// An arc is close where its source stands within this many units of its target at the strike, and it walks less than
    /// <see cref="MomentWalk"/>. Also the spread, units, any arc's bodies count as at least when two are compared for one moment.
    /// </summary>
    public float MomentClose { get; init; } = 4.5f;

    /// <summary>An arc is an approach where its actor walks this many units or more.</summary>
    public float MomentWalk { get; init; } = 3f;

    /// <summary>An arc is far where its source stands more than this many units from its target at the strike, with a missile or spell flying.</summary>
    public float MomentFar { get; init; } = 11.5f;


    /// <summary>
    /// Two arcs are at one place where their bodies together spread across the ground no more than this many times the wider of either
    /// alone, each counted at least <see cref="MomentClose"/>: the test of <see cref="BeatShots.SharesStop"/>, with the same numbers.
    /// </summary>
    public float MomentWiden { get; init; } = 1.35f;

    /// <summary>An approach is walked at the body hostile to the walker nearest its end within this many units across the ground: a subject at weight 1.</summary>
    public float MomentWalkedAt { get; init; } = 8;

    // ---- The scorer and takes (docs/battle-camera-design.md, sections 7 and 8). Costs are degrees of turn.

    /// <summary>The eye nearer its aim than this, units, isn't allowed.</summary>
    public float TakeNearest { get; init; } = 3;

    /// <summary>A pitch above this, degrees, isn't allowed.</summary>
    public float TakePitchMost { get; init; } = 45;

    /// <summary>
    /// A pitch above <see cref="TakePitchLiked"/> degrees costs <see cref="TakePitchLow"/> a degree up to <see cref="TakePitchFrom"/>, and
    /// <see cref="TakePitchCost"/> a degree above that: 14° costs 2, 20° 8, 28° 40.
    /// </summary>
    public float TakePitchLiked { get; init; } = 12;

    /// <inheritdoc cref="TakePitchLiked"/>
    public float TakePitchLow { get; init; } = 1;

    /// <inheritdoc cref="TakePitchLiked"/>
    public float TakePitchFrom { get; init; } = 20;

    /// <inheritdoc cref="TakePitchFrom"/>
    public float TakePitchCost { get; init; } = 4;

    /// <summary>At a tick a pose is judged, each subject but a strike's target out of frame or hidden costs this times its weight.</summary>
    public float TakeSubjectUnseen { get; init; } = 60;

    /// <summary>
    /// At each strike, every body in frame that's neither its target nor its source costs this (the user's "negative scoring for shots that
    /// frame irrelevant actors", note 8449 of tape 2026-11-29_110041, turned on Nov 29 as a lever beside <see cref="TakeDistance"/>). At 2,
    /// over the five fights reversals 15 to 6 (on arrival 2 to 1) and bystanders in frame at strikes much as they were (medians 3, 3, 2, 1, 2 both; most 5, 6, 4, 4, 4 to 6, 5, 4, 4, 6), but cuts
    /// while watching 6 to 9, the bandits' 2 to 5, each the chain's own cut into a sequence's first take from the pose the last left; at 4
    /// cuts 12 and at 6 cuts 13. Tape 190122 largest turn between strikes 30° to 21°, its three notes kept; tape 110041's 8364 the dry chain
    /// 7.5 from Alaron at his strike (16.2 at 0).
    /// </summary>
    public float TakeBystander { get; init; } = 2;

    /// <summary>
    /// The share of the picture at which a body a strike isn't about costs <see cref="TakeBystander"/>, in proportion above and below
    /// (rule 18, <see cref="CameraScorer.Clutter"/>): a body 1.4 wide and 1.9 tall 9 units from the lens takes about 0.036.
    /// </summary>
    public float TakeBystanderShare { get; init; } = 0.035f;

    /// <summary>At a strike, what the struck body's hidden share costs, above <see cref="SightShowsLeast"/> (rule 3): all of it, this.</summary>
    public float TakeStruckHidden { get; init; } = 60;

    /// <summary>
    /// Rule 12, a strong rule: a strike's source (not a result on its own source) out of frame or under <see cref="SightShowsLeast"/>
    /// costs this, half a cut (<see cref="ChainCut"/>), so the chain turns a long way to show it and never cuts for it; above that, its
    /// hidden share costs <see cref="TakeStruckHidden"/> as the struck body's does. It's judged through the wind-up, on the strike's tick
    /// and <see cref="TakeWindUp"/> ticks before it across <see cref="ChainLead"/>, each sample its share of it.
    /// </summary>
    public float TakeAttackerUnseen { get; init; } = 200;

    /// <inheritdoc cref="TakeAttackerUnseen"/>
    public int TakeWindUp { get; init; } = 2;

    /// <summary>
    /// At a strike, the target away from the middle costs up to <see cref="TakeOffMiddle"/>, growing from <see cref="TakeMiddle"/> of the
    /// lens's margins to their edge. It began at 30, which with travel at 3 a unit had the chain hold a struck party member at the
    /// back of a wider shot rather than go to them (rule 11; the user's note 5140 on tape 2026-11-28_190122).
    /// </summary>
    public float TakeOffMiddle { get; init; } = 60;

    /// <inheritdoc cref="TakeOffMiddle"/>
    public float TakeMiddle { get; init; } = 0.45f;

    /// <summary>A walk's last <see cref="TakeWalkWindow"/> drawn ticks: the share of them its walker is out of frame costs up to this.</summary>
    public float TakeWalkUnseen { get; init; } = 40;

    /// <inheritdoc cref="TakeWalkUnseen"/>
    public int TakeWalkWindow { get; init; } = 120;

    /// <summary>
    /// The view's angle round from the source-target line against the one the arc's reach asks for (side-on at <see cref="MomentClose"/>
    /// or less, along the line with the source behind the target at <see cref="MomentFar"/> or more): this a degree.
    /// </summary>
    public float TakeAngle { get; init; } = 0.3f;

    /// <summary>
    /// Distance beyond the nearest that fits the subjects (never under <see cref="StopLeast"/>), a doubling; at a strike, the nearest that
    /// fits that strike's target and source, paid at each strike. It was 10: at 10 a take over Alaron's strike and Abrecan's, aimed between
    /// them 11.8 back, still beat going to each in turn on tape 190122 (note 5140); at 20 the chain goes to each.
    /// </summary>
    public float TakeDistance { get; init; } = 30;

    /// <summary>
    /// 1: at a strike, <see cref="TakeDistance"/> measures the eye from the strike's own bodies against the nearest that holds them
    /// aimed at them. 0 brings back the measure before Nov 29's rule 11, from the pose's own aim, for measuring against.
    /// </summary>
    public int TakeDistanceFromStruck { get; init; } = 1;

    /// <summary>The most a take turns in all, degrees: a longer one turns slower, down to <see cref="TakeRateLeast"/> degrees a second.</summary>
    public float TakeSweepMost { get; init; } = 45;

    /// <inheritdoc cref="TakeSweepMost"/>
    public float TakeRateLeast { get; init; } = 1;

    /// <summary>The least span of a take, drawn ticks: its end is at least this after its start, however soon its moment ends.</summary>
    public int TakeLeast { get; init; } = 60;

    /// <summary>The evenly spaced yaws among a take's base poses.</summary>
    public int TakeYaws { get; init; } = 12;

    /// <summary>The pitches, degrees, each yaw that isn't random is tried at.</summary>
    public float[] TakePitches { get; init; } = [8, 14, 20, 28];

    /// <summary>The random yaws among a take's base poses, each at a random pitch from <see cref="TakeRandomLow"/> to <see cref="TakeRandomHigh"/> degrees.</summary>
    public int TakeRandom { get; init; } = 8;

    /// <inheritdoc cref="TakeRandom"/>
    public float TakeRandomLow { get; init; } = 6;

    /// <inheritdoc cref="TakeRandom"/>
    public float TakeRandomHigh { get; init; } = 30;

    /// <summary>Each base pose is tried at the nearest distance that fits and at this many times it.</summary>
    public float TakeWider { get; init; } = 1.25f;

    /// <summary>
    /// A truck's aim ends on the base aim as its walk ends, and starts back along the walk by the lesser of this share of the walk
    /// still to go and <see cref="TakeTruckBackMost"/> units.
    /// </summary>
    public float TakeTruckBack { get; init; } = 0.3f;

    /// <inheritdoc cref="TakeTruckBack"/>
    public float TakeTruckBackMost { get; init; } = 8;

    /// <summary>
    /// 1: a walk whose walker strikes at the end of it is walked at whom he strikes, and where he strikes from more than
    /// <see cref="MomentClose"/> apart a moment's takes include a close-in (<see cref="TakeMove.CloseInLeft"/>), from the two framed where
    /// they stand as the take begins to the two framed at the strike, arriving as the walk ends. 0 brings back the takes before Dec 1's
    /// note 858 (the nearest hostile to the walk's end walked at, no close-in), for measuring against.
    /// </summary>
    public int TakeWalkFramings { get; init; } = 1;

    // ---- The chain (docs/battle-camera-design.md, section 9): the transition from one take to the next, in degrees of turn.

    /// <summary>The most consecutive moments one take of a chain covers.</summary>
    public int ChainGroupMost { get; init; } = 3;

    /// <summary>The transition's turn, a degree of yaw from one take's pose as it's left to the next's as it's reached.</summary>
    public float ChainTurn { get; init; } = 1;

    /// <summary>
    /// The transition's travel, a unit the aim moves. It began at 3: a slide of the aim at a steady yaw is what the user liked between
    /// two results at two places (<see cref="TakeOffMiddle"/>), and the time it needs is priced apart.
    /// </summary>
    public float ChainTravel { get; init; } = 1;

    /// <summary>
    /// A pair of bodies both takes hold (in frame in both poses, at least <see cref="ChainSidesApart"/> of the screen's half-width apart
    /// across it in both) swapping their order across the screen (rule 15): once a transition.
    /// </summary>
    public float ChainSides { get; init; } = 45;

    /// <inheritdoc cref="ChainSides"/>
    public float ChainSidesApart { get; init; } = 0.1f;

    /// <summary>The same kind of move, the same way, as the take before (rule 14).</summary>
    public float ChainSameMove { get; init; } = 20;

    /// <summary>
    /// A transition arriving against the move of the take it arrives into, its turn or its aim's slide (the aim's past
    /// <see cref="ChainAgainstAimLeast"/>): the pan arrives and the picture comes back, which rule 9 forbids, so a strong rule's price
    /// (section 9). Once a transition, where it turns more than <see cref="ChainAgainstLeast"/>.
    /// </summary>
    public float ChainAgainstInto { get; init; } = 200;

    /// <inheritdoc cref="ChainAgainstInto"/>
    public float ChainAgainstAimLeast { get; init; } = 0.25f;

    /// <summary>A transition turning against the move of the take it leaves: a slow move that a pan then leaves the other way, a new move
    /// beginning, which the eye minds less than a pan arriving and coming back.</summary>
    public float ChainAgainstFrom { get; init; } = 20;

    /// <inheritdoc cref="ChainAgainstInto"/>
    public float ChainAgainstLeast { get; init; } = 2;

    /// <summary>
    /// The chain's start with no move to run on remembers the way the camera last moved, its yaw and its aim, for this many drawn ticks
    /// after it last did, as a viewer still reads it as one motion (<see cref="ChainStart.Last"/>); turning back against it more than
    /// <see cref="ChainStartAgainstLeast"/> degrees, or arriving into a take turning back, costs <see cref="ChainAgainstInto"/> (rule 9).
    /// </summary>
    public int ChainStartMemory { get; init; } = 30;

    /// <inheritdoc cref="ChainStartMemory"/>
    public float ChainStartAgainstLeast { get; init; } = 0.5f;

    /// <summary>The pitch's speed in a transition, degrees a second, beside the yaw's rest-to-rest time and the aim's flight.</summary>
    public float ChainPitchSpeed { get; init; } = 15;

    /// <summary>The camera arrives in a take this many drawn ticks before its first strike.</summary>
    public int ChainLead { get; init; } = 30;

    /// <summary>A transition short of time by up to <see cref="ChainShortMost"/> drawn ticks costs this a second short.</summary>
    public float ChainShort { get; init; } = 120;

    /// <inheritdoc cref="ChainShort"/>
    public int ChainShortMost { get; init; } = 60;

    /// <summary>
    /// Rule 19, a watched move lands softly (docs/battle-camera-design.md, section 9's "the path"): 1, the path between two takes is
    /// quick off the mark and spends most of its time slowing, its slowing tapering to nothing as a tail under the next take's own move,
    /// from time the camera has to spare; 0, the even glide, exactly as before.
    /// </summary>
    public int Float { get; init; } = 1;

    /// <summary>By the tick a take is due, what's left of each axis's change is no more than this share of it.</summary>
    public float FloatShare { get; init; } = 0.1f;

    /// <summary>The share of a soft move spent speeding up (the peak's place), at most <see cref="FloatRiseMost"/> seconds.</summary>
    public float FloatRise { get; init; } = 0.3f;

    /// <inheritdoc cref="FloatRise"/>
    public float FloatRiseMost { get; init; } = 0.75f;

    /// <summary>The longest a soft move's tail runs past the tick the chain has it arrive, seconds.</summary>
    public float FloatTailMost { get; init; } = 2;

    /// <summary>What's left of the tail at a strike: the yaw's and the pitch's, degrees, and the aim's (and the eye's along the distance), units.</summary>
    public float FloatStrikeTurn { get; init; } = 1.5f;

    /// <inheritdoc cref="FloatStrikeTurn"/>
    public float FloatStrikeAim { get; init; } = 0.3f;

    /// <summary>Where the camera would wait in the take it's leaving for the next's span to begin, it leaves up to this share of the
    /// time the move needs sooner, so the move has longer.</summary>
    public float FloatEarly { get; init; } = 0.5f;

    /// <summary>A transition short of time by more than <see cref="ChainShortMost"/> is a cut, which costs this (rule 7).</summary>
    public float ChainCut { get; init; } = 400;

    /// <summary>
    /// Thinning a group's candidates before the path: its cheapest this many, every one from the present pose, and the cheapest at each
    /// <see cref="ChainBin"/> degrees of yaw and each pitch, by the yaw it's reached at and by the yaw it's left at.
    /// </summary>
    public int ChainKeepBest { get; init; } = 24;

    /// <inheritdoc cref="ChainKeepBest"/>
    public float ChainBin { get; init; } = 15;

    /// <summary>How many of the cheapest <see cref="ChainKeepBest"/>'s thinning keeps in each bin.</summary>
    public int ChainBinKeep { get; init; } = 1;

    /// <summary>
    /// The battle camera's slice 5 (docs/battle-camera-design.md, section 10): 1, the chain drives the picture while the player watches
    /// (<see cref="CameraDriver"/>); 0, the present camera does. The player's turn, aiming and the hand are the present camera's either way.
    /// </summary>
    public int Planner { get; init; }

    // The follow camera (docs/battle-camera-design.md, section 11; BattleFollow), under Planner 1: trek's camera in a party member's turn
    // before an action is chosen. Its boom keeps the opening shot's length and pitch (FollowLength and FollowPitch only where there's none);
    // the rest is trek's tuning with these in place of its own. Set once from the old follow shot's range and the walk's yaw limit, for
    // the user to adjust from play.

    /// <summary>The boom's length where the turn has no opening shot to keep, units (trek's 5; the old follow shot 6 to 14).</summary>
    public float FollowLength { get; init; } = 9;

    /// <summary>The boom's pitch where the turn has no opening shot to keep, degrees (trek's 15; the old follow shot at most 18).</summary>
    public float FollowPitch { get; init; } = 14;

    /// <summary>The fastest the view comes round behind the way the character goes, degrees a second: under <see cref="WalkTurnMost"/> (trek's 90).</summary>
    public float FollowTurnMost { get; init; } = 34;

    /// <summary>The look's lead of the boom toward where they're going, at most, degrees (trek's 16).</summary>
    public float FollowReachPan { get; init; } = 12;

    /// <summary>The share of the way to the reach's point the follow camera's pivot is set ahead of the character (trek's 0): the follow point.</summary>
    public float FollowReachPivot { get; init; } = 0.4f;

    /// <summary>How long the pivot takes to close on its place, seconds (trek's 0.3): it trailed a walking character by most of a unit.</summary>
    public float FollowPivotTime { get; init; } = 0.2f;

    /// <summary>How long the way the character goes is eased over for the yaw's goal, seconds (trek's 0.22): a body sliding along another as the stick turns swung trek's goal 50° and back with the facing steady.</summary>
    public float FollowWayEase { get; init; } = 0.5f;

    /// <summary>The speed, units a second, at which the way the yaw's goal follows is all the character's travel (trek's 0, always): slower, it leans to their facing, all facing when they get nowhere, as against a body the stick's way is the player's and the travel is noise (bandits split scripted 181 slowed from 4.6 to 0.7 against a body and swung the goal 80°).</summary>
    public float FollowWayFull { get; init; } = 4;

    /// <summary>The most the leans together turn the yaw's goal, degrees (trek's nudges' 12).</summary>
    public float FollowNudgeBound { get; init; } = 8;

    /// <summary>The pack's lean's share of its bearing off the character's travel (trek's hunter's 0.3).</summary>
    public float FollowPackShare { get; init; } = 0.3f;

    /// <summary>A walker's share, against the pack's (the user's "a tad stronger", Nov 28).</summary>
    public float FollowWalkerShare { get; init; } = 1.25f;

    /// <summary>How far a lean's target is felt, units: whole to half of it, nothing past it (trek's hunter's 15).</summary>
    public float FollowPackReach { get; init; } = 18;

    /// <summary>Either side of the character's travel an enemy may be to pick their pack, degrees.</summary>
    public float FollowPackCone { get; init; } = 45;

    /// <summary>How far from the enemy picked another may be to be in its pack, units.</summary>
    public float FollowPackRadius { get; init; } = 8;

    /// <summary>The share of the way from the pack's middle to the character the target is pulled, never past the pack's radius.</summary>
    public float FollowPackPull { get; init; } = 0.5f;

    /// <summary>How long an enemy that stopped walking is still leaned toward, seconds.</summary>
    public float FollowWalkerHold { get; init; } = 2.5f;

    // Rule 20 (section 11, "Where they're going"): the yaw's goal answers where the character is going, not every step. Set to 0, each
    // gives the camera of Nov 29 back: FollowDestination 0 the goal behind the eased way, FollowLensTurn 0 no quicker coming round,
    // FollowInRange 0 the reach's point free of the range.

    /// <summary>How far ahead along the character's way the destination the yaw's goal follows is, seconds of their speed (0, off: behind their eased way).</summary>
    public float FollowDestination { get; init; } = 1;

    /// <summary>How long the character's course remembers their steps, seconds: its straightness (the steps summed against their lengths) scales the destination's pull.</summary>
    public float FollowDestinationSpan { get; init; } = 1.5f;

    /// <summary>The arc's straightness (chord over length across the span) at or under which the destination pulls nothing: a 90°/s circle is 0.3, 60°/s 0.64.</summary>
    public float FollowDestinationCircle { get; init; } = 0.35f;

    /// <summary>The straightness from which it pulls whole: 45°/s is 0.79, 30°/s 0.90.</summary>
    public float FollowDestinationStraight { get; init; } = 0.85f;

    /// <summary>How far off the destination is, units, from which it pulls whole; nearer (the edge of the range), less.</summary>
    public float FollowDestinationNear { get; init; } = 1.5f;

    /// <summary>The most the destination leans the goal into the character's arc off behind the arc's direction, degrees.</summary>
    public float FollowDestinationLean { get; init; } = 15;

    /// <summary>The share of how far the character's way has come round off their course that the destination leans on into their arc.</summary>
    public float FollowDestinationBend { get; init; } = 0.5f;

    /// <summary>What standing fades the character's course over as well, seconds, so a walk begun outweighs the last course sooner (forgetting it at once, a circle's pauses each began a fresh run).</summary>
    public float FollowDestinationForget { get; init; } = 1;

    /// <summary>Run at the lens, the fastest the view comes round behind the character, degrees a second (rule 2: up to about 60); 0, off.</summary>
    public float FollowLensTurn { get; init; } = 60;

    /// <summary>How far off the goal is, degrees, from which <see cref="FollowLensTurn"/> eases in, whole by trek's TurnFrom (100).</summary>
    public float FollowLensFrom { get; init; } = 60;

    /// <summary>1: the point the camera follows ahead of the character stays inside the range they can still walk this turn; 0, it may leave it.</summary>
    public int FollowInRange { get; init; } = 1;

    /// <summary>Trek's camera tuning for the battle's follow camera: trek's own with the values above in place.</summary>
    public TrekCameraTuning FollowTrek() => TrekCameraTuning.Default with
    {
        OutdoorLength = FollowLength,
        OutdoorPitch = FollowPitch,
        InteriorLength = FollowLength,
        InteriorPitch = FollowPitch,
        // The pivot is the body's centre, which the opening shot aims at: nothing rises as the camera is taken up.
        Height = 0,
        TurnMost = FollowTurnMost,
        TightTurn = FollowTurnMost,
        UrgentTurn = FollowTurnMost,
        StandTurn = FollowTurnMost,
        ReachPanMost = FollowReachPan,
        ReachPivot = FollowReachPivot,
        ReachPanWalking = true,
        LeanHolds = true,
        PivotTime = FollowPivotTime,
        WayEase = FollowWayEase,
        WayFacingFull = FollowWayFull,
        NudgeBound = FollowNudgeBound,
        LeanBound = FollowNudgeBound,
        HunterReach = FollowPackReach,
        HunterShare = FollowPackShare,
        // Standing is still: the view doesn't come round behind the way the character faces once they stop (trek's settle).
        StandFrom = 360,
        DestinationTime = FollowDestination,
        DestinationSpan = FollowDestinationSpan,
        DestinationCircle = FollowDestinationCircle,
        DestinationStraight = FollowDestinationStraight,
        DestinationNear = FollowDestinationNear,
        DestinationLean = FollowDestinationLean,
        DestinationBend = FollowDestinationBend,
        DestinationForget = FollowDestinationForget,
        LensTurn = FollowLensTurn,
        LensFrom = FollowLensFrom,
        ReachInRange = FollowInRange != 0,
    };

    /// <summary>
    /// The most drawn ticks the driver keeps the aim's pose after the player commits before it plans, if the timeline isn't complete by
    /// then (section 10, "Beginning a sequence"): it's complete a median of 7 ticks later.
    /// </summary>
    public int PlannerWait { get; init; } = 12;

    /// <summary>
    /// The work the driver spends planning in one drawn tick (section 10, "A work budget"; <see cref="CameraChain.Planning"/>), counted so a
    /// replay plans the same on any machine: a unit is about a microsecond in a Debug build, so this is about 4.5 ms. 0: no limit, every
    /// plan made in the tick it's begun.
    /// </summary>
    public int PlannerBudget { get; init; } = 4500;

    /// <summary>The most work one plan may spend, past which it finds the path among the candidates it has judged so far. 0: no limit.</summary>
    public int PlannerMostWork { get; init; } = 600_000;

    /// <summary>The work counted a candidate judged cheaply (about 25 µs in Debug, the making of it with it).</summary>
    public int PlannerCheapWork { get; init; } = 25;

    /// <summary>
    /// 1: a plan keeps every sight test it makes (<see cref="CameraArena.Memo"/>), and one asked again is answered from there for no work.
    /// 0, as before: each asked is made again. The chain found is the same either way; only the work falls.
    /// </summary>
    public int PlannerSightMemo { get; init; } = 1;

    /// <summary>
    /// 1: a candidate judged with sight first has every strike's target tested, which alone can refuse it, so one refused spends no sight
    /// on its attackers and other subjects; the rest are answered from <see cref="PlannerSightMemo"/>'s memo after. 0, as before: each
    /// instant judged whole in turn. The chain found is the same either way.
    /// </summary>
    public int PlannerRefuseFirst { get; init; } = 1;

    /// <summary>The work counted a sight test (about 14 µs in Debug).</summary>
    public int PlannerSightWork { get; init; } = 14;

    /// <summary>The work counted a transition priced (about 1 µs in Debug).</summary>
    public int PlannerPriceWork { get; init; } = 1;

    /// <summary>The work counted a pair of candidates the path's search looks at.</summary>
    public int PlannerStepWork { get; init; } = 1;

    /// <summary>How many moments a sequence's first plan covers, the rest planned as it rides them (a first plan due in few ticks). 0: <see cref="PlannerHorizon"/>.</summary>
    public int PlannerFirstHorizon { get; init; } = 1;

    /// <summary>
    /// The view the player's turn left (rule 10): a plan's first take whose aim stays within <see cref="PlannerLeftoverAim"/> units of
    /// the pose the sequence began from and which begins within <see cref="PlannerLeftoverYaw"/> degrees of its yaw is still that view,
    /// which a replan or extension doesn't keep: it plans everything the timeline holds from the mover (section 10).
    /// Off (0) by default: on the four tapes of Nov 30 at 0.5 it fired on most sequences, and the plans from the mover it made landed
    /// 40 to 215 ticks late, after cuts and reversals the kept take hadn't had (section 10, "Replanning"); it waits on plans being cheaper.
    /// </summary>
    public float PlannerLeftoverAim { get; init; } = 0;

    /// <inheritdoc cref="PlannerLeftoverAim"/>
    public float PlannerLeftoverYaw { get; init; } = 10;

    /// <summary>
    /// 1: a plan's start remembers only the ways the watching camera moved (the driver's plan, or the aim's pan it rides), not the
    /// follow camera's in the player's turn nor the hold slowing onto rest after it (rule 10). 0: every way the camera moved, as on Nov 29.
    /// </summary>
    public int PlannerMemoryWatched { get; init; } = 1;

    /// <summary>
    /// How many times a found path that leaves a strike unseen from the pose the chain has as it falls (a blend, or a take reached late)
    /// is priced out and found again (<see cref="CameraChain.Planning.Finish"/>).
    /// </summary>
    public int PlannerPathRepairs { get; init; } = 8;

    /// <summary>The most candidates a repair's cut judges with sight, cheapest first, for one that sees its strike; outside the budget.</summary>
    public int PlannerCutTries { get; init; } = 200;

    /// <summary>
    /// How many moments past the takes held fixed the driver plans at once (section 10, "A work budget"), the rest planned as the takes
    /// are used up. 0: every moment.
    /// </summary>
    public int PlannerHorizon { get; init; } = 4;

    /// <summary>
    /// The fewest moments a replan behind takes held fixed (or an extension past the horizon) covers. It covers more, up to
    /// <see cref="PlannerHorizon"/>, only as their expected work (<see cref="PlannerMomentWork"/> a moment, or what plans so far have
    /// spent a moment) fits in the budget over the ticks till the last kept take may be left; the rest are planned as it's ridden.
    /// </summary>
    public int PlannerReplanHorizon { get; init; } = 1;

    /// <summary>The work a moment is expected to cost until the battle's plans have measured it (see <see cref="PlannerReplanHorizon"/>).</summary>
    public int PlannerMomentWork { get; init; } = 40_000;

    /// <summary>
    /// The most work any tick spends planning, ever. A plan not done on the tick it's needed (a replan as its last kept take may be left,
    /// a repair within the lead) is given up to this in that tick and is capped (<see cref="PlannerCappedTake"/>); one still not done goes
    /// on at this a tick. Twice <see cref="PlannerBudget"/>: a capped plan's path is no longer every pair of two whole groups, so a hurried
    /// plan is done in a few ticks at this, each costing at most twice an ordinary one. It was 25,000, which with whole groups metered
    /// out 80 to 119 thousand transitions over 7 to 10 ticks of 25 to 50 ms each: the hitch the player felt.
    /// </summary>
    public int PlannerHurryMost { get; init; } = 9_000;

    /// <summary>
    /// A capped plan (out of work, or hurried) judges each group with sight, cheapest first, until it has this many alive, and finds its
    /// path among those judged, as an uncapped one does, never among a whole group judged only cheaply (whose every pair with the next
    /// group's was priced: 80 to 119 thousand transitions). 24 is ChainKeepBest, what thinning keeps first; 6 and 12 left attackers
    /// hidden on the tapes that 24 shows.
    /// </summary>
    public int PlannerCappedTake { get; init; } = 24;

    /// <summary>
    /// Where a plan's search runs (docs/battle-camera-design.md, section 10, "Planning on another thread"). 0: pumped on the main
    /// thread <see cref="PlannerBudget"/> work a tick, as ever. 1: on a worker thread, against where the bodies are drawn and an arena
    /// of its own frozen on the tick it's begun; the main thread finishes it and puts it in place on the first tick it finds the search
    /// done, never waiting on it. 2: the same path run at once on the main thread, its search to the end on the tick it's begun: the
    /// limit of an infinitely fast worker, the same every run, for tests and replays.
    /// </summary>
    public int PlannerThread { get; init; }

    /// <summary>
    /// The rail (docs/battle-camera-design.md, section 10): where the search is apart (<see cref="PlannerThread"/> 1 or 2), every plan, a
    /// sequence's first and a replan behind kept takes alike, covers what the timeline holds up to <see cref="PlannerRailHorizon"/>, in place of
    /// <see cref="PlannerFirstHorizon"/> and the budget's sizing of <see cref="PlannerReplanHorizon"/>. 0 gives those back. Under
    /// <see cref="PlannerThread"/> 0 it means nothing.
    /// </summary>
    public int PlannerRail { get; init; } = 1;

    /// <summary>
    /// The moments a plan on the rail covers (<see cref="PlannerRail"/>), in place of <see cref="PlannerHorizon"/>, which the pumped
    /// planner's sizing also reads. 4: at 3, over the ten tapes searched at once, one attacker more is hidden (5 for 4: `181708`'s 6434)
    /// for one reversal fewer; under the worker the two hide the same five (docs/battle-camera-design.md, section 10).
    /// </summary>
    public int PlannerRailHorizon { get; init; } = 4;

    /// <summary>
    /// The most work a plan on the rail may spend (<see cref="PlannerRail"/>), in place of <see cref="PlannerMostWork"/>, which was sized for
    /// a main thread metered a budget a tick and capped 22 of the rail's 326 plans over the ten tapes, two of them leaving attackers
    /// hidden that the uncapped plan shows. The most an uncapped plan of the rail spends there is 1.86 million; on the worker the clock is
    /// the real limit, a plan not done when it's due being hurried as ever.
    /// </summary>
    public int PlannerRailMostWork { get; init; } = 2_400_000;

    /// <summary>
    /// On the rail (<see cref="PlannerRail"/>), <see cref="PlannerLeftoverAim"/>'s place: a replan or an extension whose first take is still
    /// the view the turn left plans everything the timeline holds from the mover rather than keep it (rule 10). A first plan on the rail
    /// covers the whole, but one begun before the timeline was complete is replanned behind the take it's travelling to, which is often
    /// that view, so it isn't moot: over the ten tapes under PlannerThread 2 it leaves 4 attackers hidden where 7 are without it.
    /// </summary>
    public float PlannerRailLeftoverAim { get; init; } = 0.5f;

    /// <summary>The driver's orbit where the timeline holds nothing to show, degrees a second, so the camera is never at rest (rule 4).</summary>
    public float PlannerIdleTurn { get; init; } = 3;

    /// <summary>
    /// How far ahead, drawn ticks, the driver predicts its mover along the chain to the next strike to see whether the target is seen as
    /// it strikes (section 10's step 5), and repairs if not.
    /// </summary>
    public int PlannerLook { get; init; } = 180;

    /// <summary>
    /// A take held past its move's end runs on while its pose this many drawn ticks ahead passes the scorer's cheap judgement, judged as
    /// it ends and this often after; else it turns into the opposite move (section 10, "a take that runs long"). 0 runs it on unjudged.
    /// </summary>
    public int PlannerRunOnLook { get; init; } = 60;

    /// <summary>
    /// The opening shot (docs/battle-camera-design.md, section 11, rule 17; <see cref="CameraOpening"/>), under <see cref="Planner"/>: the
    /// eye's distance back from the character's centre, units, and its pitch, degrees. The follow camera's own pose, so taking it up as
    /// the character first moves re-places nothing. The user's start, Nov 29.
    /// </summary>
    public float PlannerOpenDistance { get; init; } = 8;

    /// <inheritdoc cref="PlannerOpenDistance"/>
    public float PlannerOpenPitch { get; init; } = 12;

    /// <summary>The opening shot looks within this many degrees either side of the bearing from the character to the nearest living enemy.</summary>
    public float PlannerOpenBand { get; init; } = 30;

    /// <summary>The yaws tried across <see cref="PlannerOpenBand"/>, edge to edge, besides the view last had's where it's inside.</summary>
    public int PlannerOpenBandYaws { get; init; } = 7;

    /// <summary>
    /// Where inside <see cref="PlannerOpenBand"/> the opening shot would rather look, degrees off the nearest enemy's bearing on either side:
    /// over the character's shoulder, the enemy just beside them in the picture (straight down the line their own body hides a near one).
    /// </summary>
    public float PlannerOpenShoulder { get; init; } = 12;

    /// <summary>The opening shot's cost a degree off <see cref="PlannerOpenShoulder"/> inside the band, either way.</summary>
    public float PlannerOpenShoulderCost { get; init; } = 0.1f;

    /// <summary>
    /// The nearer distances, units, the opening shot comes in to at the same yaws, in order, where no pose in the band at
    /// <see cref="PlannerOpenDistance"/> is allowed (the eye off the field or under the ground, the character hidden), as a spring arm would.
    /// </summary>
    public float[] PlannerOpenNearer { get; init; } = [6.5f, 5, 4, 3];

    /// <summary>
    /// Seeing the character outranks the band: a pose past <see cref="PlannerOpenBand"/>'s edge costs this a degree past it, and one
    /// nearer than <see cref="PlannerOpenDistance"/> <see cref="PlannerOpenNearerCost"/> a unit, so the view turns 20° past the band
    /// before it comes 1.5 units nearer.
    /// </summary>
    public float PlannerOpenOutside { get; init; } = 1;

    /// <inheritdoc cref="PlannerOpenOutside"/>
    public float PlannerOpenNearerCost { get; init; } = 20;

    /// <summary>The opening shot's cost where the nearest enemy is out of frame or behind a body (terrain costs nothing).</summary>
    public float PlannerOpenNearestHidden { get; init; } = 4;

    /// <summary>
    /// The opening shot's cost for each other enemy out of frame, times <see cref="PlannerOpenNear"/> / (<see cref="PlannerOpenNear"/> + its
    /// distance from the character), so the nearer count more.
    /// </summary>
    public float PlannerOpenOthers { get; init; } = 1;

    /// <summary>The distance, units, at which another enemy out of the opening shot's frame costs half <see cref="PlannerOpenOthers"/>.</summary>
    public float PlannerOpenNear { get; init; } = 8;

    /// <summary>The opening shot's cost a degree of yaw from the view the player last had: 30° costs 0.6, under one enemy out of frame.</summary>
    public float PlannerOpenTurnCost { get; init; } = 0.02f;

    /// <summary>
    /// The opening keeps the pose shown rather than cutting only where it's that shot to within what the eye can't tell: yaw within this
    /// many degrees, aim and distance within <see cref="PlannerOpenSameAim"/> and <see cref="PlannerOpenSameDistance"/> units, pitch within
    /// <see cref="PlannerOpenSamePitch"/> degrees.
    /// </summary>
    public float PlannerOpenSameYaw { get; init; } = 10;

    /// <inheritdoc cref="PlannerOpenSameYaw"/>
    public float PlannerOpenSameAim { get; init; } = 1;

    /// <inheritdoc cref="PlannerOpenSameYaw"/>
    public float PlannerOpenSameDistance { get; init; } = 1;

    /// <inheritdoc cref="PlannerOpenSameYaw"/>
    public float PlannerOpenSamePitch { get; init; } = 4;

    /// <summary>The aim's cost (<see cref="BattleAim"/>) for looking from the other side of the line from the character to the target than the view last had.</summary>
    public float PlannerOpenSide { get; init; } = 45;

    // The aim (docs/battle-camera-design.md, section 12, BattleAim): one pose a target, chosen as the menu opens and fixed till it closes.

    /// <summary>The aim's view round from straight behind the attacker at their target: the band wanted, degrees, either side.</summary>
    public float PlannerAimRoundLeast { get; init; } = 45;

    /// <summary><see cref="PlannerAimRoundLeast"/>'s other end.</summary>
    public float PlannerAimRoundMost { get; init; } = 90;

    /// <summary>The round liked best inside the band, degrees.</summary>
    public float PlannerAimRoundBest { get; init; } = 67;

    /// <summary>
    /// A far pair's band and best round (section 12): with attacker and target <see cref="MomentFar"/> or more apart, the band wanted is
    /// this least to <see cref="PlannerAimFarMost"/>, best at <see cref="PlannerAimFarBest"/>, near the line with the attacker nearer the
    /// lens; at <see cref="MomentClose"/> or less, the blow's (<see cref="PlannerAimRoundLeast"/> to <see cref="PlannerAimRoundMost"/>);
    /// each end in proportion between. Not 0: straight down the line the attacker hides the target (note 4032 of tape 190122).
    /// </summary>
    public float PlannerAimFarLeast { get; init; } = 10;

    /// <summary><see cref="PlannerAimFarLeast"/>'s other end.</summary>
    public float PlannerAimFarMost { get; init; } = 35;

    /// <summary>
    /// How far a far pair's aim leans from the middle of the two toward the one aiming, a share of the way, in proportion as the band
    /// goes: the one aiming stands nearer the lens, so the shot needn't stand as far back to hold both.
    /// </summary>
    public float PlannerAimFarLean { get; init; } = 0.5f;

    /// <summary>
    /// Whether the new aim takes a throw's targeting (a bow drawn, a thrown weapon, a flask), whose cursor is free on the ground under the
    /// stick: 0, the old camera aims it, as it does the area reticle; 1, the pose of the body the cursor sits on, panned to as the cursor
    /// reaches it. Built and off: the stick is camera-relative, so a pan while the player steers turns its meaning, and nothing has
    /// exercised it. The user's to decide (docs/battle-camera-design.md, section 12).
    /// </summary>
    public int PlannerAimThrown { get; init; }

    /// <summary>A far pair's round liked best, degrees.</summary>
    public float PlannerAimFarBest { get; init; } = 20;

    /// <summary>The aim's cost a degree of round from <see cref="PlannerAimRoundBest"/> inside the band.</summary>
    public float PlannerAimRound { get; init; } = 0.5f;

    /// <summary>The aim's cost a degree of round outside the band (poses are made from 25° to 115° round).</summary>
    public float PlannerAimOutside { get; init; } = 4;

    /// <summary>The move into the aim wanted for the body the cursor starts on, from the view the player had: degrees, its least.</summary>
    public float PlannerAimEntryLeast { get; init; } = 30;

    /// <summary><see cref="PlannerAimEntryLeast"/>'s other end.</summary>
    public float PlannerAimEntryMost { get; init; } = 50;

    /// <summary>The aim's cost a degree of the entry's move outside its band, for the body the cursor starts on.</summary>
    public float PlannerAimEntry { get; init; } = 1.5f;

    /// <summary>The farthest an aim's pose stands, units.</summary>
    public float PlannerAimFarthest { get; init; } = 14;

    /// <summary>The aim's pitches, degrees.</summary>
    public float[] PlannerAimPitches { get; init; } = [8, 12, 16, 20];

    /// <summary>The aim's rounds either side made, at this step, degrees, from 25° to 115°.</summary>
    public float PlannerAimStep { get; init; } = 5;

    /// <summary>
    /// The aim's distances, units: those that hold attacker and target, no farther than <see cref="PlannerAimFarthest"/>; the nearest
    /// that holds them (never under <see cref="TakeNearest"/>) where none does.
    /// </summary>
    public float[] PlannerAimDistances { get; init; } = [6, 8, 10, 12];

    /// <summary>
    /// A short pan between an aim's poses, ticks a degree of yaw or pitch (0.9, the 125°/s peak the pans first had): the length before
    /// <see cref="PlannerAimPanMost"/> eases it.
    /// </summary>
    public float PlannerAimPanPerDegree { get; init; } = 0.9f;

    /// <summary>
    /// The longest a pan inside the menu takes, ticks, however far it turns (rule 5: two-thirds of a second at most); the length from
    /// <see cref="PlannerAimPanPerDegree"/>, <see cref="PlannerAimPanTicks"/> and <see cref="PlannerAimPanPerUnit"/> is eased under it.
    /// </summary>
    public float PlannerAimPanMost { get; init; } = 40;

    /// <summary>The aim's pan at its quickest, ticks, and a tick more a unit the aim travels.</summary>
    public int PlannerAimPanTicks { get; init; } = 12;

    /// <summary><see cref="PlannerAimPanTicks"/> a unit of aim travelled.</summary>
    public float PlannerAimPanPerUnit { get; init; } = 2;

    /// <summary>
    /// The nearest a stop's shot stands, units: a result and its source at about 28% of the screen's height, where the finder's
    /// <see cref="MinDistance"/> (6) had them at 36% (the user's note 4123, Nov 22: "could be zoomed out a tad").
    /// </summary>
    public float StopLeast { get; init; } = 7.5f;

    /// <summary>
    /// The aim's acceleration cap while the watch flies between stops, units a second squared: a flight of 7 units takes about 1.2 s and
    /// one of 11 about 1.5 s (<see cref="Flight"/>), where the turn's cap (<see cref="AimAcceleration"/>, 12) took about 2.
    /// </summary>
    public float TravelAcceleration { get; init; } = 20;

    /// <summary>The most a travel between stops stands the camera back by, times the stop's distance: the user's "short gentle zoom out".</summary>
    public float TravelRise { get; init; } = 1.3f;

    /// <summary>The farthest the travel's rise stands the camera back, units.</summary>
    public float TravelFar { get; init; } = 13;

    /// <summary>How much the travel's rise grows for each unit the aim has left to go, till <see cref="TravelRise"/>.</summary>
    public float TravelRisePer { get; init; } = 0.03f;

    /// <summary>How quickly the rise comes in, times its whole a second, so it's an ease in the goal, not a step.</summary>
    public float TravelRiseRate { get; init; } = 0.6f;

    /// <summary>
    /// The pitches a watch stop's shot is tried at, degrees below level (<see cref="BeatShots.FindStop"/>): low first, about where the
    /// control turns' shots sit, so beginning and ending a watch isn't a climb and a descent (the user's notes 1716, 2588 and 4643, Nov 23).
    /// </summary>
    public float[] StopPitches { get; init; } = [10, 14, 18, 22, 28, 35, 45, 60, 80];

    /// <summary>
    /// The pitches an AI's turn and walk are planned at while the player watches, in place of <see cref="PlannedPitches"/>: the shot
    /// between the watch's stops sits as low as they do, so a stop taking over isn't a dip.
    /// </summary>
    public float[] WatchPlannedPitches { get; init; } = [10, 14, 18, 24, 30, 40];

    /// <summary>The highest a stop's shot is tried first, degrees: higher only where nothing this low holds the stop within <see cref="StopFar"/>.</summary>
    public float StopHigh { get; init; } = 28;

    /// <summary>The pitch a stop's shot is liked best at, degrees.</summary>
    public float StopPitch { get; init; } = 14;

    /// <summary>The yaw step a stop's shot is tried at, degrees: finer than <see cref="BeatYawStep"/>, so side-on is found near enough.</summary>
    public float StopYawStep { get; init; } = 15;

    /// <summary>
    /// How far out from the middle of the frame a stop's shot holds a result's subject, a share of the half-height (and so of the
    /// half-width): side-on, the source at the frame's edge left the subject outside the middle 0.6 of its width.
    /// </summary>
    public float StopCentre { get; init; } = 0.45f;

    /// <summary>The farthest a stop's shot stands where any shot within it holds and sees the stop; past it only where none does.</summary>
    public float StopFar { get; init; } = 11.5f;

    /// <summary>
    /// What a stop's shot pays for each radian of pitch from <see cref="StopPitch"/>: 8 degrees higher costs as much as turning about
    /// 80 degrees round (<see cref="TurnCost"/>), so it goes round before going up.
    /// </summary>
    public float StopPitchCost { get; init; } = 4;

    /// <summary>What a stop's shot pays for each unit it stands back past <see cref="StopLeast"/>.</summary>
    public float StopDistanceCost { get; init; } = 0.08f;

    /// <summary>
    /// What a stop's shot pays for not setting its bodies side by side: times one less the sine of the angle between the view and the
    /// line through its widest two (a result's source and target, or a walk's start and end). Side-on is worth a turn of about 140°.
    /// </summary>
    public float StopSideCost { get; init; } = 1;

    /// <summary>
    /// A result stop whose source stands past <see cref="StopFar"/> from its subjects is shot from their far side, the source in the frame
    /// beyond them (<c>BeatShots.FindStop</c>): each far source in the frame and seen is worth this much, against a turn's
    /// <see cref="TurnCost"/> a radian, so the side that shows the most of them is taken. One at least must show.
    /// </summary>
    public float StopDepthCost { get; init; } = 3;

    /// <summary>
    /// The cap on the turn's and pitch's acceleration while a stop is featured, degrees a second squared, where the turn's own is
    /// <see cref="TurnAcceleration"/> (200): a turn of 45° to a stop peaks at about 52°/s and takes about 1.7 s, where under 200 it
    /// peaked at 95°/s (the walk plan's swing the user noted at 738 is that kind).
    /// </summary>
    public float StopTurnAcceleration { get; init; } = 60;

    /// <summary>
    /// The fastest the watch turns about its aim to a stop, degrees a second (<see cref="CappedMotion.TurnSpeedMost"/>): it accelerates
    /// under <see cref="StopTurnAcceleration"/>, cruises at this and brakes, so a stop 100° round takes about 3.2 s rather than whipping
    /// round at 76°/s. <see cref="BeatShots.FindStop"/> prices the time by the same numbers.
    /// </summary>
    public float StopTurnSpeed { get; init; } = 42;

    /// <summary>
    /// How much more a stop's shot pays for each radian it turns against the camera's present turn than with it (times
    /// <see cref="TurnCost"/>): the view keeps going the way it goes where a shot that way serves about as well.
    /// </summary>
    public float StopAgainst { get; init; } = 2;

    /// <summary>
    /// What a stop's shot pays for each second its turn (under <see cref="StopTurnAcceleration"/>) or its pitch change (at
    /// <see cref="StopPitchRate"/>) would take past the time before its first result strikes.
    /// </summary>
    public float StopRushCost { get; init; } = 0.6f;

    /// <summary>What a stop's shot pays besides when its turn can't be done before its first result strikes at all.</summary>
    public float StopLateCost { get; init; } = 2;

    /// <summary>The fastest a stop's goal changes pitch, degrees a second, from the camera's pitch as the stop took it to the stop's own.</summary>
    public float StopPitchRate { get; init; } = 15;

    /// <summary>
    /// Seconds the view's pitch trails a stop's goal easing at <see cref="StopPitchRate"/> (the capped motion following a goal that moves),
    /// which a stop's shot is priced with: its pitch reached that long after the goal's (<see cref="BeatShots.FindStop"/>).
    /// </summary>
    public float StopPitchLag { get; init; } = 0.4f;

    /// <summary>
    /// How much wider than drawn the bodies are taken where a watch's cut for a beat about to strike chooses its shot, so the shot cut to
    /// still sees the beat as a body steps in before the strike; where nothing sees it with that room, the bodies as drawn.
    /// </summary>
    public float CutClearance { get; init; } = 1.25f;


    /// <summary>How smoothly a walkers' stop's mark follows the middle of the walkers, seconds (a <see cref="FollowPoint"/>'s).</summary>
    public float StopFollow { get; init; } = 0.6f;

    /// <summary>
    /// How far a walkers' stop's mark is drawn from the middle of all its bodies toward the body (or bodies) they close on, as a share:
    /// three walkers on one side would pull a plain middle their way and leave the one walked at on the frame's edge (the user's note 6107).
    /// </summary>
    public float WalkedAtPull { get; init; } = 0.5f;

    /// <summary>
    /// A result's stop whose mark is within this of the aim shown, held by the shot it has, keeps that shot and its move rather than
    /// finding a new one (the user's note 8191): units on the ground. Two is about a body's width either side, what attackers a unit or
    /// two apart move a pair's middle by, and well short of a flight's (<see cref="TravelAcceleration"/> crosses it in 0.6 s).
    /// </summary>
    public float StopKeepNear { get; init; } = 2;

    /// <summary>How softly a kept stop's aim eases to its new mark, seconds (a <see cref="FollowPoint"/>'s): slower than a walk's follow, so it floats.</summary>
    public float StopKeepFollow { get; init; } = 1.2f;

    /// <summary>Between stops, how far round from a result's last shot the view may be, degrees, for the next result there to keep it.</summary>
    public float StopKeepTurn { get; init; } = 12;

    /// <summary>
    /// The keep middle (docs/systems/cameras.md, "Keeping a stop's shot"): a shot serves a result's stop as it is while every featured
    /// subject (weighing 1 or more) stands within this of the frame's half-width times the lens's margin, as <see cref="StopCentre"/> is
    /// read; <see cref="StopCentre"/> plus 0.15. The churn's yardstick (the tests' GoalSteps) asks the same question.
    /// </summary>
    public float StopKeepMiddle { get; init; } = 0.6f;

    /// <summary>
    /// How long a result's stop is held past its action's end with nothing else to feature, drawn ticks: results at one place come about 50
    /// apart (the user's 7954–8000, where the camera relaxed out 6.9 to 7.4 between two).
    /// </summary>
    public int StopKeepGap { get; init; } = 60;

    /// <summary>
    /// The ticks the watch's flight takes to cross <paramref name="way"/> units under <see cref="TravelAcceleration"/>, starting and
    /// ending at rest (<c>2√(d / a)</c>): what a stop is set off for ahead of, and what the composer spaces results apart by.
    /// </summary>
    public int Flight(float way) => way <= 0 ? 0 : (int)MathF.Ceiling(2 * MathF.Sqrt(way / MathF.Max(TravelAcceleration, 1e-3f)) * 60);

    /// <summary>
    /// The ticks the aim takes to cross <paramref name="way"/> units under its cap, starting and ending at rest (<c>2√(d / a)</c>), by
    /// <see cref="PlanSlack"/>: what a beat to come is planned toward ahead of.
    /// </summary>
    public int Crossing(float way) => way <= 0 ? 0 : (int)MathF.Ceiling(PlanSlack * 2 * MathF.Sqrt(way / MathF.Max(AimAcceleration, 1e-3f)) * 60);

    public MotionCaps Caps => new(AimAcceleration, TurnAcceleration, ZoomAcceleration, Settle, TurnSettle, ZoomSettle);

    /// <summary>The lens shots are judged by.</summary>
    public Lens Lens => new(FieldOfView, Aspect, FrameMargin) { Floor = FrameFloor };

    /// <summary>
    /// These numbers with some set by name, as <c>AimAcceleration=20,ConeAngle=30</c>: any above, its name's case ignored. The lists
    /// (<see cref="Pitches"/>, <see cref="Yaws"/>, <see cref="ShoulderYaws"/>, <see cref="WalkYaws"/>, the event's and the planned's) take values joined with <c>;</c>.
    /// </summary>
    public CameraTuning Parse(string settings)
    {
        var tuning = this with { };
        foreach (var part in settings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
                throw new FormatException($"'{part}' isn't Name=value.");
            var name = part[..eq].Trim();
            var value = part[(eq + 1)..].Trim();
            var property = typeof(CameraTuning).GetProperties().FirstOrDefault(p => p.CanWrite && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"The camera has no setting '{name}'.");
            object parsed = property.PropertyType == typeof(int) ? int.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(float) ? float.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(float[]) ? value.Split(';').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()
                : throw new FormatException($"'{name}' can't be set.");
            property.SetValue(tuning, parsed);
        }
        return tuning;
    }

    /// <summary>Every setting that differs from the defaults, as <see cref="Parse"/> reads them.</summary>
    public override string ToString()
    {
        var changed = new List<string>();
        foreach (var p in typeof(CameraTuning).GetProperties())
        {
            if (!p.CanWrite)
                continue;
            var (mine, theirs) = (Text(p.GetValue(this)), Text(p.GetValue(Default)));
            if (mine != theirs)
                changed.Add($"{p.Name}={mine}");
        }
        return changed.Count == 0 ? "defaults" : string.Join(',', changed);

        static string Text(object? value) => value is float[] list
            ? string.Join(';', list.Select(v => v.ToString(CultureInfo.InvariantCulture)))
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }
}
