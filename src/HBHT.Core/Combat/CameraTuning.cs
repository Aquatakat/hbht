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
    /// Entering a blow's aim, the least turn the view makes toward the shot over the attacker's shoulder at the body under the cursor,
    /// degrees, and the highest it frames them from: entering always shows a quick move, the only sign the choosing began (the user's
    /// 992, Nov 28), and the nearest one that holds them both.
    /// </summary>
    public float AimEntryTurn { get; init; } = 10;

    /// <summary>
    /// Where the view is already within <see cref="AimEntryTurn"/> of the shoulder, entering leans in instead: the aim this far toward the
    /// middle of the attacker and the body under the cursor, units, and the distance this share nearer, eased over
    /// <see cref="BlowLeanTicks"/> ticks. A quarter of the way and 8% nearer, the lean of Nov 22 (note 8717), was too little to see.
    /// </summary>
    public float AimLeanAim { get; init; } = 0.5f;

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

    // ---- An AI's turn: one shot, planned

    /// <summary>Pitches tried for an AI's turn, degrees.</summary>
    public float[] PlannedPitches { get; init; } = [12, 20, 30, 40];

    // ---- The player's targets

    /// <summary>Half the cone, about the way the character points (or walks), an enemy must be in to be a target.</summary>
    public float ConeAngle { get; init; } = 20;

    /// <summary>
    /// The farthest across the ground an enemy may be to be a target. Farther, no shot over the shoulder holds both within
    /// <see cref="MaxDistance"/>, and the camera follows behind the character as the original's does.
    /// </summary>
    public float TargetRange { get; init; } = 30;

    /// <summary>
    /// Ticks the target held stays it once it has left its cone or its range, unless the player turns back to it: a stick held across
    /// the edge doesn't flick the camera between it and nothing.
    /// </summary>
    public int LoseHold { get; init; } = 45;

    /// <summary>
    /// How far from the way to the target held near the character may head and keep it, degrees: round it, not away from it. Walking past
    /// it or away, it's let go as one out of its cone is (<see cref="LoseHold"/>), and the shot stops orbiting it.
    /// </summary>
    public float HoldNearAngle { get; init; } = 110;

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

    // ---- An arrow, a throw or a spell at someone further off: loosed, then the hit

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

    /// <summary>The fastest a swing onto a new framing turns, degrees a second (<see cref="SwingTime"/>).</summary>
    public float FramingTurn { get; init; } = 60;

    /// <summary>Turns tried from straight over the character's shoulder at the target (or from the view now, with none), degrees.</summary>
    public float[] Yaws { get; init; } = [0, 15, -15, 30, -30, 50, -50, 80, -80, 120, -120];

    /// <summary>
    /// The turns tried in the player's turn and its aim at a blow: no further round than over the shoulder, so the character is seen from
    /// behind, never from the side or the front, however the pack stands.
    /// </summary>
    public float[] ShoulderYaws { get; init; } = [0, 15, -15, 30, -30, 45, -45];

    /// <summary>Under Start Early's director, the fastest the shot over the shoulder turns while the character walks, degrees a second.</summary>
    public float WalkTurnMost { get; init; } = 38;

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
    /// A shot over the shoulder aims this share of the way from the character to whom they head for, but no further than
    /// <see cref="AimLeadMost"/>: the character in the lower part of the screen, what's ahead above them.
    /// </summary>
    public float AimLead { get; init; } = 0.35f;

    /// <inheritdoc cref="AimLead"/>
    public float AimLeadMost { get; init; } = 3;

    /// <summary>
    /// Taken off for each radian of pitch from the one liked best. A radian of it costs less than a subject hidden
    /// (<see cref="OcclusionPenalty"/>), so a shot goes high only where no lower one sees the target.
    /// </summary>
    public float PitchCost { get; init; } = 1.2f;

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

    /// <summary>The caps on the camera's motion.</summary>
    // ---- Start Early's director (BattleDirector, BeatShots)

    /// <summary>
    /// How far ahead a beat to come is held, as a share over the time the aim takes to cross to it at its cap: a beat is in the goal from
    /// <c>PlanSlack × 2√(d / AimAcceleration)</c> seconds before it strikes, plus <see cref="PlanMargin"/>, so the camera arrives as it lands.
    /// </summary>
    public float PlanSlack { get; init; } = 1.3f;

    /// <summary>The ticks a beat to come is held before it strikes beyond its crossing (<see cref="PlanSlack"/>).</summary>
    public int PlanMargin { get; init; } = 20;

    /// <summary>The farthest the eye stands from the beats one shot holds (<see cref="BeatShots"/>): wide shots are welcome.</summary>
    public float BeatDistance { get; init; } = 40;

    /// <summary>The pitches a shot holding several beats is tried at, low across the field first, up to near enough straight down.</summary>
    public float[] BeatPitches { get; init; } = [20, 35, 50, 65, 80];

    /// <summary>The step, degrees, of the yaws all the way round that a shot holding several beats is tried at.</summary>
    public float BeatYawStep { get; init; } = 30;

    /// <summary>What an action's combatant counts for beside the result it deals, in a shot holding beats: shown where it fits.</summary>
    public float SourceWeight { get; init; } = 0.5f;

    /// <summary>The radius a turn's combatant is held by when the composer asks whether its turn can open on a beat.</summary>
    public float TurnRadius { get; init; } = 0.6f;

    /// <summary>What a body walking in the drawing, outside the action led with, counts for in a shot: shown where it fits.</summary>
    public float WalkerWeight { get; init; } = 0.5f;

    /// <summary>
    /// How many times its zoom's caps the director's shot draws back by, to hold what else is happening (a result, a walker): the view widens
    /// quicker than it closes in.
    /// </summary>
    public float DrawBackPace { get; init; } = 3;

    /// <summary>The least weight a subject has for a shot to have to hold it to serve (<see cref="ShotFinder.Serves"/>).</summary>
    public float ServeWeight { get; init; } = 0.5f;

    /// <summary>
    /// The watch's drift (docs/systems/cameras.md, "The watch"): while the player only watches, the shot orbits its aim at this many
    /// degrees a second, so the camera is never at rest unless the player has the stick (the user's "slowly rotate around that", Nov 22).
    /// </summary>
    public float WatchTurn { get; init; } = 5;

    /// <summary>
    /// The watch's push in (<see cref="WatchMoveKind.Push"/>): a share of the distance a second, at 7.5 enough to move the eye past the
    /// at-rest measure's 0.3 units a second with <see cref="WatchPushTurn"/>; and the most it pushes in, after which it orbits.
    /// </summary>
    public float WatchPushRate { get; init; } = 0.06f;

    /// <inheritdoc cref="WatchPushRate"/>
    public float WatchPushDeep { get; init; } = 0.18f;

    /// <summary>The slight turn a push in carries, degrees a second, so it isn't a zoom alone.</summary>
    public float WatchPushTurn { get; init; } = 3;

    /// <summary>A pan's turn with walkers, degrees a second: the aim following the walk is most of the motion.</summary>
    public float WatchPanTurn { get; init; } = 2;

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

    /// <summary>
    /// The least distance, units, the watch camera's eye keeps from a drawn solid surface (rule 21): nearer, a pose isn't allowed
    /// (<see cref="CameraArena.EyeFault"/>), and a take, path or bridge that would carry the eye there isn't drawn. 0 turns it off.
    /// </summary>
    public float TakeClearance { get; init; } = 1;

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
    /// A result with no line (no source, or the struck its own: a potion drunk, a spell on oneself), which the angle term can't price:
    /// this a degree that the bearing from the struck to the eye is past <see cref="TakeFaceBand"/> off the way it faces as it lands
    /// (the user, of a potion watched from behind: a positive effect seen from the front). 0 turns it off.
    /// </summary>
    public float TakeFace { get; init; } = 1;

    /// <summary>How far off the struck's front the eye may be before <see cref="TakeFace"/> is paid, degrees.</summary>
    public float TakeFaceBand { get; init; } = 60;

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
    public float[] TakePitches { get; init; } = [8, 14, 20];

    /// <summary>The random yaws among a take's base poses, each at a random pitch from <see cref="TakeRandomLow"/> to <see cref="TakeRandomHigh"/> degrees.</summary>
    public int TakeRandom { get; init; } = 8;

    /// <inheritdoc cref="TakeRandom"/>
    public float TakeRandomLow { get; init; } = 6;

    /// <inheritdoc cref="TakeRandom"/>
    public float TakeRandomHigh { get; init; } = 30;

    /// <summary>Each base pose is tried at the nearest distance that fits and at this many times it.</summary>
    public float TakeWider { get; init; } = 1.25f;

    /// <summary>
    /// Near first (section 7): a group's candidates are made from base poses within this many degrees of yaw of the plan's start pose for
    /// the group beginning at the plan's first moment, and within <see cref="TakeNearLater"/> for the rest; the random yaws are drawn
    /// inside it. The rest of the grid is made only for a group whose near candidates leave a strike's target or its attacker unseen
    /// (rules 3 and 12). 180 or more makes every pose at once.
    /// </summary>
    public float TakeNear { get; init; } = 15;

    /// <inheritdoc cref="TakeNear"/>
    public float TakeNearLater { get; init; } = 90;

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

    /// <summary>A path between takes that carries the eye within <see cref="TakeClearance"/> of what's drawn, or under it (rule 21): a cut's worth, so
    /// gliding through scenery is never cheaper than cutting past it.</summary>
    public float ChainScenery { get; init; } = 400;

    /// <summary>
    /// A cut priced by what it lands on (rule 7, <see cref="CameraChain.CutCost"/>): one that <see cref="CameraChain.Widens"/> the shot
    /// it leaves costs <see cref="ChainCut"/> times this. 1 prices it as a cut to a like angle, the baseline before slice 14.
    /// </summary>
    public float ChainCutWider { get; init; } = 0.375f;

    /// <summary>A cut landing on what reads as the turn's opening (<see cref="CameraChain.ReadsAsOpening"/>) costs this more than
    /// <see cref="ChainCut"/>, wider or not, so the chain cuts there only where nothing else will do. 0 is the baseline before slice 14.</summary>
    public float ChainCutOpening { get; init; } = 400;

    /// <summary>What reads as the opening (<see cref="CameraChain.ReadsAsOpening"/>): a party member within this share of the margins
    /// of the middle, across and up.</summary>
    public float ChainOpeningMiddle { get; init; } = 0.25f;

    /// <summary>What reads as the opening: the eye within this ratio either way of <see cref="PlannerOpenDistance"/> from the party member.</summary>
    public float ChainOpeningNear { get; init; } = 1.4f;

    /// <summary>What reads as the opening: the pitch within this many degrees of <see cref="PlannerOpenPitch"/>, 2° to 30°, the user's "low-medium
    /// angle" (the chain's pitches run to <see cref="TakePitchMost"/> 45). At 10 a cut 23° down onto Brenna from behind her (`200758` 14235) passed.</summary>
    public float ChainOpeningPitch { get; init; } = 18;

    /// <summary>
    /// Thinning a group's candidates before the path: its cheapest this many, every one from the present pose, and the cheapest at each
    /// <see cref="ChainBin"/> degrees of yaw and each pitch, by the yaw it's reached at and by the yaw it's left at.
    /// </summary>
    public int ChainKeepBest { get; init; } = 8;

    /// <inheritdoc cref="ChainKeepBest"/>
    public float ChainBin { get; init; } = 45;

    /// <summary>How many of the cheapest <see cref="ChainKeepBest"/>'s thinning keeps in each bin.</summary>
    public int ChainBinKeep { get; init; } = 1;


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
    /// 1: a plan keeps every sight test it makes (<see cref="CameraArena.Memo"/>), and one asked again is answered from there.
    /// 0, as before: each asked is made again. The chain found is the same either way.
    /// </summary>
    public int PlannerSightMemo { get; init; } = 1;

    /// <summary>
    /// 1: a candidate judged with sight first has every strike's target tested, which alone can refuse it, so one refused spends no sight
    /// on its attackers and other subjects; the rest are answered from <see cref="PlannerSightMemo"/>'s memo after. 0, as before: each
    /// instant judged whole in turn. The chain found is the same either way.
    /// </summary>
    public int PlannerRefuseFirst { get; init; } = 1;

    /// <summary>
    /// The view the player's turn left (rule 10): a plan's first take whose aim stays within <see cref="PlannerLeftoverWithin"/> units of
    /// the pose the sequence began from and which begins within <see cref="PlannerLeftoverYaw"/> degrees of its yaw is still that view,
    /// which a replan or extension doesn't keep: it plans everything the timeline holds from the mover (section 10). A first plan covers
    /// the horizon, but one begun before the timeline was complete is replanned behind the take it's travelling to, which is often that
    /// view: over the ten tapes searched at once it leaves 4 attackers hidden where 7 are without it. 0: the view kept as any take.
    /// </summary>
    public float PlannerLeftoverWithin { get; init; } = 0.5f;

    /// <inheritdoc cref="PlannerLeftoverWithin"/>
    public float PlannerLeftoverYaw { get; init; } = 10;

    /// <summary>
    /// 1: a plan's start remembers only the ways the watching camera moved (the driver's plan, or the aim's pan it rides), not the
    /// follow camera's in the player's turn nor the hold slowing onto rest after it (rule 10). 0: every way the camera moved, as on Nov 29.
    /// </summary>
    public int PlannerMemoryWatched { get; init; } = 1;

    /// <summary>How much farther than the pose drawn a take the net cuts to must be, as a ratio of its distance, to count as wider: a
    /// pull-back that reads as one, not the similar angle rule 7 avoids. <see cref="TakeWider"/> is the candidates' own step, a separate number.</summary>
    public float PlannerCutWider { get; init; } = 1.25f;

    /// <summary>
    /// A plan hurried (not done when it's due) judges each group with sight, cheapest first, until it has this many alive, and finds its
    /// path among those judged, never among a whole group judged only cheaply (whose every pair with the next group's would be priced: 80
    /// to 119 thousand transitions). 24 was ChainKeepBest once; 6 and 12 left attackers hidden on the tapes that 24
    /// shows.
    /// </summary>
    public int PlannerCappedTake { get; init; } = 24;

    /// <summary>
    /// A plan from the mover is due this many ticks before the camera must be in its first strike's take, and hurried if it isn't done
    /// by then, so a slow machine still lands a take for every strike with time to travel to the first (section 10).
    /// </summary>
    public int PlannerFirstLead { get; init; } = 15;

    /// <summary>A plan from the mover is due at most this many ticks after it's begun: the camera holds its pose till then (rule 4).</summary>
    public int PlannerFirstMost { get; init; } = 30;

    /// <summary>A plan from the mover is never due sooner than this many ticks after it's begun unless the camera must be in its first
    /// strike's take sooner: a machine that searches a plan in full in a few ticks isn't hurried.</summary>
    public int PlannerFirstLeast { get; init; } = 8;

    /// <summary>
    /// Where a plan's search runs (docs/battle-camera-design.md, section 10). 1, as played: on a worker thread, against where the bodies
    /// are drawn and an arena of its own frozen on the tick it's begun; the main thread finishes it and puts it in place on the first tick
    /// it finds the search done, never waiting on it. 2 (or any other): the same path run at once on the main thread, its search to the
    /// end on the tick it's begun: the limit of an infinitely fast worker, the same every run, for tests and replays. A tape's header
    /// from before the worker says 0, which replays at once.
    /// </summary>
    public int PlannerThread { get; init; } = 1;

    /// <summary>The driver's orbit where the timeline holds nothing to show, degrees a second, so the camera is never at rest (rule 4).</summary>
    public float PlannerIdleTurn { get; init; } = 3;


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

    /// <summary>
    /// A battle whose first turn is a party member's (docs/battle-camera-design.md, section 11): its intro starts this share of the opening
    /// shot's distance farther back along the opening's own line and pushes in, landing softly (rule 19) on the opening's pose as the turn
    /// opens, so the turn opens on it with no cut. Where the eye that far back is refused, it starts less far back, then as far nearer
    /// (a pull out onto it); with none allowed, on the pose itself.
    /// </summary>
    public float PlannerIntroPush { get; init; } = 0.1f;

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

    /// <summary>
    /// How far out from the middle of the frame a stop's shot holds a result's subject, a share of the half-height (and so of the
    /// half-width): side-on, the source at the frame's edge left the subject outside the middle 0.6 of its width.
    /// </summary>
    public float StopCentre { get; init; } = 0.45f;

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
    /// The keep middle (docs/systems/cameras.md, "Keeping a stop's shot"): a shot serves a result's stop as it is while every featured
    /// subject (weighing 1 or more) stands within this of the frame's half-width times the lens's margin, as <see cref="StopCentre"/> is
    /// read; <see cref="StopCentre"/> plus 0.15. The churn's yardstick (the tests' GoalSteps) asks the same question.
    /// </summary>
    public float StopKeepMiddle { get; init; } = 0.6f;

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
            // The new camera's old switch, which command lines and tapes from before it was the only camera still give.
            if (string.Equals(name, "Planner", StringComparison.OrdinalIgnoreCase))
                continue;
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
