using System.Globalization;

namespace HBHT.Core.Cameras;

/// <summary>
/// The enhanced trek camera's numbers (<see cref="EnhancedTrekCamera"/>), in one place to tune them. Lengths are units, angles
/// degrees, times seconds; speeds are a second's, and accelerations a second squared's.
/// </summary>
/// <param name="OutdoorLength">The boom's length outdoors: the original's 5.</param>
/// <param name="OutdoorPitch">Its pitch outdoors: the original's 15°.</param>
/// <param name="InteriorLength">Its length where the chunk under him doesn't draw the sky.</param>
/// <param name="InteriorPitch">Its pitch there.</param>
/// <param name="PlaceLengthSpeed">The fastest the boom's length moves to a new place's (an interior's, sneaking's), units a second.</param>
/// <param name="PlaceLengthAccel">How fast that may change, units a second squared.</param>
/// <param name="PlaceLengthJerk">How fast that change may itself change, units a second cubed.</param>
/// <param name="PlacePitchSpeed">The fastest the place's pitch moves to a new place's, degrees a second.</param>
/// <param name="PlacePitchAccel">How fast that may change, degrees a second squared.</param>
/// <param name="PlacePitchJerk">How fast that change may itself change, degrees a second cubed.</param>
/// <param name="PlaceEase">How long the length's and pitch's speeds take to fade most of the way (63%) onto the speed asked of them as they move to a new place's, seconds; their landing onto it is four times as long.</param>
/// <param name="Height">How far above the player's sphere's centre the pivot is: the original's aim, 1.05.</param>
/// <param name="Radius">The camera's sphere, which the spring arm sweeps.</param>
/// <param name="Margin">How far short of a wall the arm stops, past the sphere.</param>
/// <param name="ArmOut">The fastest the arm grows back once the wall is gone, and the fastest close quarters let go. A wall it didn't see coming takes it in at once.</param>
/// <param name="ArmAccel">How fast that may change.</param>
/// <param name="ArmJerk">How fast the arm's change of speed may itself change going out, a second cubed.</param>
/// <param name="ArmFade">How long the arm's speed takes to fade most of the way (63%) onto the speed asked of it going out, seconds; its landing is four times as long.</param>
/// <param name="ArmIn">The fastest the arm comes in ahead of a wall it sees coming; the backstop for one it doesn't is at once.</param>
/// <param name="ArmInAccel">How fast that may change.</param>
/// <param name="ArmInJerk">How fast the arm's change of speed may itself change coming in, a second cubed.</param>
/// <param name="ArmInFade">How long the arm's speed takes to fade most of the way (63%) onto the speed asked of it coming in, seconds; its landing is four times as long.</param>
/// <param name="ArmLookahead">How far ahead the arm looks for the room it will need, seconds of the yaw's turn and his travel.</param>
/// <param name="ArmTurnLookahead">How far ahead, in seconds, the arm looks along the yaw's turn (his travel takes ArmLookahead).</param>
/// <param name="WhiskerSpread">How far round either side of the yaw's goal its whiskers sample the room; 0 turns them off.</param>
/// <param name="WhiskerEase">How long the whiskers' push takes to ease most of the way (63%) to a new value.</param>
/// <param name="WhiskerTurnFull">How far the whiskers' push must be, degrees, for it to move the yaw whole as he stands or presses into a wall (a share of it below).</param>
/// <param name="CloseLift">How far the pivot rises above his head with the draw at nothing; less by how far into close quarters it is.</param>
/// <param name="ClosePitch">How much the pitch rises with the draw at nothing, less in the same way, no higher than the way ahead allows.</param>
/// <param name="AheadSight">How far ahead of him, at head height, the way ahead is kept in frame: the pitch is capped for it.</param>
/// <param name="LensHeight">The runtime's lens's height in degrees.</param>
/// <param name="SightMargin">How far inside the lens's top edge the way ahead is kept.</param>
/// <param name="FadeFrom">How near the camera may come to his head with his model whole.</param>
/// <param name="FadeGone">How near, with his model gone.</param>
/// <param name="OpenTurnAccel">How fast the follow's turn may change at a shallow angle.</param>
/// <param name="TightTurn">The swing's peak rate: the fastest it swings round, an unchosen view behind him or with no room to back off into.</param>
/// <param name="TightTurnAccel">How fast that turn may change: the swing's ease in.</param>
/// <param name="TightTurnJerk">How fast that turn's acceleration may change, degrees a second cubed, blended in as the tight swing takes hold.</param>
/// <param name="UrgentTurnAccel">How fast an urgent turn may change: urgency raises the follow's speed toward <see cref="TurnMost"/>, and its rates toward these.</param>
/// <param name="UrgentFrom">How far off the goal must be, degrees, for urgency to be judged at all.</param>
/// <param name="UrgentTurnJerk">How fast that turn's acceleration may change, blended in by urgency: quick enough that an urgent turn still gets round the wall.</param>
/// <param name="UrgentProbe">How far round toward the goal the room is sampled to see whether turning would keep the boom.</param>
/// <param name="UrgentRise">How long urgency takes to rise most of the way (63%): quick, since an urgent turn is no faster than the follow's most (rule 2) and has to begin sooner to turn first (rule 10).</param>
/// <param name="UrgentFall">How long it takes to fall.</param>
/// <param name="PitchSpeed">The fastest the pitch moves on its own.</param>
/// <param name="PitchAccel">How fast that may change.</param>
/// <param name="PitchJerk">How fast the pitch's change of speed may itself change, degrees a second cubed.</param>
/// <param name="PitchFade">How long the pitch's speed takes to fade most of the way (63%) onto the speed asked of it, seconds; its landing is four times as long.</param>
/// <param name="MovingSpeed">How fast he must travel for the yaw to trail him: slower, it holds.</param>
/// <param name="RestSpeed">How slow the yaw must turn, degrees a second, to be at rest: a stop hands over to standing once it has been for StandWait, and a turn's way round prefers the way the yaw is turning unless it is.</param>
/// <param name="InputWait">How long after the player last turned the camera the automatic yaw and pitch wait.</param>
/// <param name="StickTurn">Degrees a 30 fps frame the camera turns with the stick full over: the original's orbit's 3.</param>
/// <param name="StickPitch">Degrees a frame it pitches with the stick full up or down.</param>
/// <param name="LowestPitch">The lowest pitch the player can turn it to.</param>
/// <param name="HighestPitch">The highest pitch, the player's or close quarters'.</param>
/// <param name="PivotSpeed">The fastest it closes, units a second.</param>
/// <param name="PivotTime">How long its smoothed approach takes to go 90% of the way.</param>
/// <param name="PivotAccel">How fast its speed may change, units a second².</param>
/// <param name="UnchosenSwing">How far off behind his travel a view he didn't choose must be, as he sets off, to swing behind at the tight rate.</param>
/// <param name="SwingDone">How near behind him a swing must come, degrees, to be done; its rate fades in from here.</param>
/// <param name="SwingFull">How far off a swing's goal must be, degrees, for it to go at <see cref="TightTurn"/> and its rates whole.</param>
/// <param name="SwingOwn">How far his travel must turn from where a swing was going, degrees, for the turn to be his own: a trail from there.</param>
/// <param name="TightFrom">How far off the yaw's goal must be, degrees, for the lack of room to begin blending the tight swing's rates in.</param>
/// <param name="TightFull">How far off, degrees, for the lack of room to blend them in whole.</param>
/// <param name="ArrivalShortfall">How far short of the place's length an arrival's arm may be and still count as reaching it.</param>
/// <param name="ArrivalStep">How far round from behind him each angle an arrival tries is from the last.</param>
/// <param name="ArrivalShortest">The share of the length below which no angle will do and the arrival is lifted behind him.</param>
/// <param name="CloseFloor">The shortest arm a close arrival frame, against a wall, may have; the draw under which close quarters begin (the lift and the raised pitch), so such a frame isn't lifted; and the room under which a whisker counts as shut.</param>
/// <param name="RearBand">How far round from behind him the arrival's rear band reaches.</param>
/// <param name="SideBand">How far its side band reaches; the front band is the rest.</param>
/// <param name="LeanBound">The most all the yaw's leans together add to its goal (slices 2 and 3: the path's bend, the nudges).</param>
/// <param name="BendRays">How many level sweeps the path's bend fans ahead of his travel (<see cref="PathBendLean"/>).</param>
/// <param name="BendSpread">How far either side of his travel the fan reaches.</param>
/// <param name="BendReach">How long each sweep is.</param>
/// <param name="BendRadius">The sweeps' sphere.</param>
/// <param name="BendNear">How free straight ahead may be for the bend's lean to be whole; open to the full reach, it's none.</param>
/// <param name="BendGain">The lean's share of the open heading's angle off his travel.</param>
/// <param name="BendBound">The most the bend leans the yaw's goal.</param>
/// <param name="BendEase">How long the bend's lean takes to ease most of the way (63%) to a new value.</param>
/// <param name="BendRate">The fastest the bend's lean changes, its speed eased by <see cref="BendAccel"/>.</param>
/// <param name="SlopeShare">The share of the ground's slope ahead the pitch follows: down a little going downhill.</param>
/// <param name="SlopeAhead">How far ahead of him the ground's slope is measured.</param>
/// <param name="SlopeBound">The most the slope moves the pitch's goal.</param>
/// <param name="SlopeEase">How long that takes to ease most of the way.</param>
/// <param name="NudgeBound">The most the nudges lean the yaw's goal (<see cref="NudgeLean"/>).</param>
/// <param name="NudgeReach">How far the use button's choice is asked for, and where its nudge fades to nothing.</param>
/// <param name="HunterReach">Where a hunter's nudge fades to nothing.</param>
/// <param name="HunterShare">The share of its lean a hunter's nudge gives: the stick being the camera's, a whole one drew a walker holding forward toward it.</param>
/// <param name="NudgeEase">How long a nudge takes to ease most of the way.</param>
/// <param name="NudgeRate">The fastest a nudge changes.</param>
/// <param name="SneakLength">How much longer the boom is, sneaking past a hunter (<see cref="SneakFraming"/>).</param>
/// <param name="SneakPitch">How much higher its pitch is.</param>
/// <param name="SneakTurnAccel">How fast the yaw's swing to the hunter's far side may change; its speed is the follow's most, <see cref="TurnMost"/>.</param>
/// <param name="SneakTurnJerk">How fast that swing's acceleration may change, blended in by sneaking's weight.</param>
/// <param name="SneakIn">How long sneaking's framing takes to take hold.</param>
/// <param name="SneakOut">How long it takes to let go.</param>
/// <param name="BoomLimits">What limits the boom and the camera's place: "furniture", the default (collision's limits, but the boom passes a bare collision wall lower than the lens with ground beyond it: a table's box), "collision" (the collision's walls, from either side, and the drawn world), or "drawn" (the drawn world's solid surfaces alone, the camera kept over floor by the collision): a trial, off by default.</param>
/// <param name="FurnitureClear">Under the furniture rule, how far below the lens a bare wall's top must be for the boom to pass it.</param>
/// <param name="WedgeWidth">How far either side of behind his travel the walking wedge may put the yaw's goal where the boom behind him is cut and a yaw within it keeps the length; 0 turns it off.</param>
/// <param name="WedgeStep">How far apart the wedge's yaws are sampled before its opening's edge is found finely.</param>
/// <param name="WedgeMargin">How far inside the opening, past its edge, the wedge's goal is kept.</param>
/// <param name="WedgeLoss">The share of the boom's length behind him that must be lost (now or over the look ahead) for the wedge to begin acting; it's whole 0.2 further.</param>
/// <param name="WedgeEase">How long the wedge's push takes to ease most of the way (63%) out toward a goal further round.</param>
/// <param name="WedgeRelease">How long it takes to ease back home, or across.</param>
/// <param name="TurnFrom">How far the yaw's goal must be off the yaw, while he walks, for a large turn (turning back on himself) to be planned; 0 turns planning off.</param>
/// <param name="TurnDone">How near the goal the yaw must come for the large turn to end.</param>
/// <param name="TurnBias">How much the shorter arc, and the side already being turned through, each count in choosing the way round, as a share of the length added to the arc's least room.</param>
/// <param name="HalfTurn">How far off a turn's goal must be, degrees, for either way round to be as long: from here its way round is the way the yaw is already turning.</param>
/// <param name="TurnFurthest">The furthest round a turn's kept way may take the view, degrees: past it, the short way. Also the furthest a settle behind the way he faces carries on.</param>
/// <param name="TurnArmIn">The fastest the arm tucks in over a planned turn's arc, units a second.</param>
/// <param name="TurnArmAccel">How fast that may change.</param>
/// <param name="TurnArmJerk">How fast the tuck's change of speed may itself change, units a second cubed.</param>
/// <param name="TurnArmFade">How long the tuck's speed takes to fade most of the way (63%) onto the speed asked of it, seconds.</param>
/// <param name="TurnArmLead">How long before the narrowest part of a planned turn the arm should have tucked in, seconds, which the turn waits for.</param>
/// <param name="TurnSlowest">The slowest a planned turn is held to while it waits for the arm, degrees a second.</param>
/// <param name="SneakSwitch">The share of the held hunter's distance another must be within to be framed instead.</param>
/// <param name="WayFacingFull">The speed, units a second, at and above which the way he goes is all his travel; below it the way leans to his facing by how far short he falls, all facing when he gets nowhere (the battle's follow camera: a body blocked or sliding along another goes off where the stick points). 0, trek's, is all travel.</param>
/// <param name="WayEase">How long the way he goes, which the yaw's goal is behind and the look leads toward, takes to ease most of the way to his travel.</param>
/// <param name="RunMemory">How long his steps count toward how far he has really gone lately.</param>
/// <param name="RunFull">How far he must have gone lately for the yaw to come round behind him at its full rate; a step on the spot hardly turns it.</param>
/// <param name="TiltShare">The share of the slope he's on that the look tilts by, apart from the boom: up going uphill, and down only where the way ahead is closed in (a stairwell).</param>
/// <param name="TiltDown">The most it tilts down, going downhill.</param>
/// <param name="TiltUp">The most it tilts up, going uphill.</param>
/// <param name="TiltEase">How long the tilt, and the climb it reads, take to ease most of the way.</param>
/// <param name="TurnDead">How far off forward he may go (the angle between his way and the view) with the view not turning after him at all.</param>
/// <param name="TurnFull">How far off forward for the view to turn at its fastest.</param>
/// <param name="TurnMost">The fastest the view comes round behind the way he goes.</param>
/// <param name="TurnAccel">How fast the follow's turn may change at a wide angle; at a shallow one, OpenTurnAccel.</param>
/// <param name="TurnPower">The curve between: 1 a straight line from TurnDead to TurnFull, more keeping shallow angles slow for longer.</param>
/// <param name="LeanFollow">How fast the view comes round to a lean, a second's share of it: the leans are eased already, and the follow's curve would leave a small one unanswered.</param>
/// <param name="ReachNear">The reach: how many seconds along his path ahead it goes as soon as he moves (<see cref="EnhancedTrekCamera.Reach"/>).</param>
/// <param name="ReachGrow">How many more seconds it goes for each second he has held his course.</param>
/// <param name="ReachArc">The furthest round his path's arc it goes, degrees of his turn.</param>
/// <param name="ReachTurnEase">How long his way's turn rate takes to ease most of the way (63%).</param>
/// <param name="ReachSteadyEase">How long the slow average of his turn rate, which a held turn is steady against, takes to ease most of the way.</param>
/// <param name="ReachSteadyBand">How far, degrees a second, his turn rate may be from its slow average with his course still steady; twice as far, it falls.</param>
/// <param name="ReachSteadyFall">How fast steadiness falls when his course changes, or he stops, seconds a second at a full change.</param>
/// <param name="ReachSteadyMost">The most steadiness counts, seconds.</param>
/// <param name="ReachRise">How long the reach takes to grow 90% of the way, from rest; also how quickly a wall pulls it in.</param>
/// <param name="ReachIn">How long it takes to come in 90% of the way, from rest, while he moves: as he begins a turn or his course changes.</param>
/// <param name="ReachHome">How long it takes to come home 90% of the way, from rest: as he stops, slowly and gently.</param>
/// <param name="ReachShare">The look's pan: this share of the angle, seen from the eye, between him and the reach point.</param>
/// <param name="ReachPanMost">The most the look is panned, degrees off the boom's own.</param>
/// <param name="ReachPanTurn">The fastest the pan changes, degrees a second.</param>
/// <param name="ReachPanAccel">How fast the pan's speed may change, degrees a second squared.</param>
/// <param name="ReachLength">How much longer the boom is at the pan's most: it draws out to catch more of where he's going.</param>
/// <param name="ReachBack">After the stick lets go, the fastest the look turns back against the way it was turning, degrees a second.</param>
/// <param name="ReachLeanFull">How large a lean (degrees) takes the pan away wholly, by a smoothstep: the lean shows where the way goes, and the pan toward his trajectory would pull the look off it.</param>
/// <param name="StandRoom">The share of its arm the boom must keep all along its way round for the standing settle to go.</param>
/// <param name="StandClear">How much further than <see cref="FadeFrom"/> from his head the boom must keep all along a settle's way.</param>
/// <param name="StopTurning">How fast the yaw must be turning as he stops, degrees a second, for it to carry on behind the way he faces: slower, it comes to rest.</param>
/// <param name="StopBrake">How fast a view still turning as the stick lets go slows to rest where it doesn't settle behind the way he faces, degrees a second squared.</param>
/// <param name="StopFade">How long a view still turning as the stick lets go takes to fade most of the way (63%) to rest once its speed is low, seconds: the last of a turn fades out rather than stopping dead.</param>
/// <param name="ArmConfirm">How long a dip of the arm's look ahead must last to draw the arm in, seconds; the backstop for a wall at the camera is at once.</param>
/// <param name="DescendShare">The share of a slope he's going down that the boom's pitch is lowered by, where the way ahead is open: the camera rests lower toward the slope behind him and looks out over it.</param>
/// <param name="DescendMost">The most it's lowered.</param>
/// <param name="GroundClear">How far over the ground behind him a lowered boom keeps the camera.</param>
/// <param name="TiltNear">How far the way ahead may be open for a descent to tilt the look down wholly (a stairwell).</param>
/// <param name="TiltFar">How far open for it not to tilt down at all, and the boom to lower wholly instead.</param>
/// <param name="NudgeFrame">How far off the middle of the view a thing may be with no nudge toward it: it's in the frame already. The nudge is whole from twice as far.</param>
/// <param name="StandWait">How long he must stand before the view settles behind the way he faces.</param>
/// <param name="StandFrom">How far round from behind the way he faces the camera must be for it to settle there as he stands: nearer, the view shows what he faces already.</param>
/// <param name="StandTurn">The fastest it turns settling there.</param>
/// <param name="StandAccel">How fast a settle from rest behind the way he faces may quicken, degrees a second squared: it eases in.</param>
/// <param name="ReachPanDead">The reach's angle (degrees, from the eye, between him and the point) under which the look isn't panned at all: a point the frame already holds close to him draws nothing, so small corrections on a straight road leave the look still.</param>
/// <param name="ReachPanFull">The reach's angle from which the pan is the whole of <see cref="ReachShare"/> of it; between the two its share grows by a smoothstep, so the pan's curve is convex like the follow's.</param>
/// <param name="ReachPanTime">The pan's critically damped approach to its goal, seconds to 90%: it eases in and out, its speed and change still within <see cref="ReachPanTurn"/> and <see cref="ReachPanAccel"/>.</param>
/// <param name="BendAccel">How fast the bend's lean's speed may change, degrees a second squared, so it eases in and out of its ramps.</param>
/// <param name="TurnHeldBrake">How fast the follow's turn may slow while the stick is held, degrees a second squared (or as fast as it may quicken, where that is more); once it lets go, <see cref="StopBrake"/>.</param>
/// <param name="TurnJerk">How fast the yaw's acceleration may change, degrees a second cubed: it eases into and out of each change of speed. The tight swing, urgency and sneaking blend in their own.</param>
/// <param name="TurnFade">How long the yaw's speed takes to fade most of the way (63%) onto a lower speed asked of it while it trails him, seconds: slowing eases out, and its landing onto the goal is four times as long.</param>
/// <param name="SwingFade">The same for a swing, an unchosen view's or one with no room to back off into: a longer tail onto its goal.</param>
/// <param name="StandFade">The same for a settle behind the way he faces as he stands: the longest tail.</param>
/// <param name="SightReach">The sight lean (<c>EnhancedTrekCamera.Sight.cs</c>) acts only with the reach further than this, units.</param>
/// <param name="SightBend">And only in a sustained bend: his slow turn rate past this, degrees a second.</param>
/// <param name="SightWait">How long the reach's point must have been hidden from the eye before the lean grows, seconds: a trunk or a post passing doesn't start it.</param>
/// <param name="SightStep">The step, degrees, of the scan round him to the outside of the bend for a place the point is seen from.</param>
/// <param name="SightScan">How far round the scan goes, degrees beyond the lean now.</param>
/// <param name="SightInside">While the point would still be seen from this many degrees further in, the lean comes back.</param>
/// <param name="SightRate">The fastest the sight lean changes, degrees a second.</param>
/// <param name="SightAccel">How fast its speed changes, degrees a second squared.</param>
/// <param name="SightBound">The most the sight lean moves the yaw's goal, degrees.</param>
/// <param name="SightTurn">The most the sight lean adds to the follow's rate over what the rest of its error asks, degrees a second. The curve sees the whole error, so in a steady bend the eye goes out by as much as it leans; this keeps a sight lean on top of a held stick and a pan from asking for the curve's wide-angle rates.</param>
/// <param name="ReachPivot">The share of the way to the reach's point the pivot is set ahead of him, so the camera follows a point along where he's going, coming home to his feet as the reach does: a battle's follow camera's (the user's design of Nov 28, docs/systems/battle-camera.md section 3). 0 in trek, whose pivot is above his head.</param>
/// <param name="ReachPanWalking">Whether the look pans toward the reach only while the stick walks him, coming home once he stops: a
/// battle's follow camera's, whose pivot already leads to the reach, where the pan catching up once the boom slowed turned the view on 11
/// degrees past a stop and back (docs/systems/battle-camera.md section 11). False in trek.</param>
/// <param name="DestinationTime">The yaw's goal follows the bearing to a destination rather than coming round behind his eased way: the
/// point this many seconds of his speed ahead along his way, leaning on into his arc, seen from him, its pull scaled by how straight
/// his course has been and how far off the point is (<c>EnhancedTrekCamera.Destination</c>), so a circle or a jink hardly moves the
/// view and a run or a steady arc brings it round. A battle's follow camera's (rule 20, docs/systems/battle-camera.md section 11). 0, off: trek's goal, behind his way.</param>
/// <param name="DestinationSpan">How long his course remembers his steps, seconds: its straightness, the steps summed against their
/// lengths, both fading over this, is 1/sqrt(1 + (turn rate x span)^2) on a held arc.</param>
/// <param name="DestinationCircle">The course's straightness at or under which the destination pulls nothing.</param>
/// <param name="DestinationStraight">And at or over which it pulls whole, a smoothstep between.</param>
/// <param name="DestinationNear">How far off the destination is, units, from which it pulls whole: nearer, as at the edge of his range, less.</param>
/// <param name="DestinationLean">The most the destination leans the goal into his arc off behind his way, degrees.</param>
/// <param name="DestinationBend">The share of how far his way has come round off his course that the destination leans on into his arc.</param>
/// <param name="DestinationForget">What standing fades his course over as well, seconds, so a walk begun outweighs the last course sooner. 0, nothing more.</param>
/// <param name="LensTurn">Walking at the lens on a destination pulling whole, the fastest the view comes round, degrees a second, over
/// <see cref="TurnMost"/>: a share of it as the goal is off from <see cref="LensFrom"/> to <see cref="TurnFrom"/>. 0, off.</param>
/// <param name="LensFrom">How far off the goal is, degrees, from which <see cref="LensTurn"/> begins to take hold.</param>
/// <param name="ReachInRange">Whether the reach's point (and so the pivot's lead and the look's pan) is kept inside the range he can
/// still walk (<c>EnhancedTrekCamera.Range</c>): a battle's follow camera's. False in trek.</param>
/// <param name="Tucks">Whether a turn whose way round loses room tucks the arm in along it and waits for it. False, the arm keeps its ordinary rates.</param>
/// <param name="TightByRoom">Whether a trail far off with little room about it turns at the swing's quicker rates. False, only a swing does.</param>
/// <param name="RoundByRoom">Whether a turn's way round weighs the room along each way. False, always the shorter way, or near a half turn the way it's turning.</param>
public sealed record TrekCameraTuning(
    float OutdoorLength = 5,
    float OutdoorPitch = 15,
    float InteriorLength = 3.5f,
    float InteriorPitch = 20,
    float PlaceLengthSpeed = 3,
    float PlaceLengthAccel = 4,
    float PlaceLengthJerk = 40,
    float PlacePitchSpeed = 10,
    float PlacePitchAccel = 20,
    float PlacePitchJerk = 200,
    float PlaceEase = 0.19f,
    float Height = 1.05f,
    float Radius = 0.25f,
    float Margin = 0.05f,
    float ArmOut = 2.5f,
    float ArmAccel = 5,
    float ArmJerk = 20,
    float ArmFade = 0.12f,
    float ArmIn = 12,
    float ArmInAccel = 80,
    float ArmInJerk = 3000,
    float ArmInFade = 0.04f,
    float ArmLookahead = 0.6f,
    float ArmTurnLookahead = 0.5f,
    float WhiskerSpread = 120,
    float WhiskerEase = 0.6f,
    float WhiskerTurnFull = 20,
    float CloseLift = 1.6f,
    float ClosePitch = 25,
    float AheadSight = 8,
    float LensHeight = 45,
    float SightMargin = 4,
    float FadeFrom = 1.2f,
    float FadeGone = 0.5f,
    float OpenTurnAccel = 90,
    float TightTurn = 90,
    float TightTurnAccel = 240,
    float TightTurnJerk = 2400,
    float UrgentTurnAccel = 600,
    float UrgentTurnJerk = 3500,
    float UrgentFrom = 5,
    float UrgentProbe = 60,
    float UrgentRise = 0.05f,
    float UrgentFall = 0.5f,
    float PitchSpeed = 30,
    float PitchAccel = 120,
    float PitchJerk = 600,
    float PitchFade = 0.1f,
    float MovingSpeed = 0.5f,
    float RestSpeed = 1,
    float InputWait = 2,
    float StickTurn = 3,
    float StickPitch = 1.5f,
    float LowestPitch = -10,
    float HighestPitch = 70,
    float PivotSpeed = 8,
    float PivotTime = 0.3f,
    float PivotAccel = 30,
    float UnchosenSwing = 90,
    float SwingDone = 10,
    float SwingFull = 40,
    float SwingOwn = 90,
    float TightFrom = 20,
    float TightFull = 90,
    float ArrivalShortfall = 0.15f,
    float ArrivalStep = 20,
    float ArrivalShortest = 0.35f,
    float CloseFloor = 2,
    float RearBand = 60,
    float SideBand = 110,
    float LeanBound = 40,
    float BendRays = 13,
    float BendSpread = 75,
    float BendReach = 12,
    float BendRadius = 0.2f,
    float BendNear = 4,
    float BendGain = 1,
    float BendBound = 35,
    float BendEase = 0.7f,
    float BendRate = 20,
    float SlopeShare = 0.5f,
    float SlopeAhead = 2.5f,
    float SlopeBound = 5,
    float SlopeEase = 0.6f,
    float NudgeBound = 12,
    float NudgeReach = 8,
    float HunterReach = 15,
    float HunterShare = 0.3f,
    float NudgeEase = 0.5f,
    float NudgeRate = 12,
    float SneakLength = 1,
    float SneakPitch = 5,
    float SneakTurnAccel = 720,
    float SneakTurnJerk = 3500,
    float SneakIn = 0.4f,
    float SneakOut = 0.8f,
    float SneakSwitch = 0.8f,
    string BoomLimits = "furniture",
    float FurnitureClear = 0.4f,
    float WedgeWidth = 40,
    float WedgeStep = 5,
    float WedgeMargin = 6,
    float WedgeLoss = 0.35f,
    float WedgeEase = 0.3f,
    float WedgeRelease = 0.8f,
    float TurnFrom = 100,
    float TurnDone = 20,
    float TurnBias = 0.15f,
    float HalfTurn = 150,
    float TurnFurthest = 200,
    float TurnArmIn = 3,
    float TurnArmAccel = 12,
    float TurnArmJerk = 60,
    float TurnArmFade = 0.1f,
    float TurnArmLead = 0.15f,
    float TurnSlowest = 40,
    float WayEase = 0.22f,
    float WayFacingFull = 0,
    float RunMemory = 0.7f,
    float RunFull = 0.8f,
    float TiltShare = 0.5f,
    float TiltDown = 14,
    float TiltUp = 8,
    float TiltEase = 0.4f,
    float TurnDead = 4,
    float TurnFull = 45,
    float TurnMost = 90,
    float TurnAccel = 200,
    float TurnPower = 1.8f,
    float LeanFollow = 1.5f,
    float ReachNear = 0.4f,
    float ReachGrow = 0.6f,
    float ReachArc = 90,
    float ReachTurnEase = 0.25f,
    float ReachSteadyEase = 1,
    float ReachSteadyBand = 15,
    float ReachSteadyFall = 4,
    float ReachSteadyMost = 3,
    float ReachRise = 0.5f,
    float ReachIn = 0.8f,
    float ReachHome = 2,
    float ReachShare = 0.4f,
    float ReachPanMost = 16,
    float ReachPanTurn = 30,
    float ReachPanAccel = 60,
    float ReachLength = 1.5f,
    float ReachBack = 5,
    float ReachLeanFull = 5,
    float DescendShare = 0.4f,
    float DescendMost = 8,
    float GroundClear = 0.6f,
    float TiltNear = 4,
    float TiltFar = 10,
    float NudgeFrame = 20,
    float StandWait = 0.3f,
    float StandFrom = 25,
    float StandTurn = 60,
    float StandAccel = 120,
    float StandRoom = 0.7f,
    float StandClear = 0.3f,
    float StopTurning = 15,
    float StopBrake = 180,
    float StopFade = 0.15f,
    float ArmConfirm = 0.1f,
    float ReachPanDead = 10,
    float ReachPanFull = 30,
    float ReachPanTime = 0.5f,
    float BendAccel = 80,
    float TurnHeldBrake = 200,
    float TurnJerk = 1500,
    float TurnFade = 0.08f,
    float SwingFade = 0.2f,
    float StandFade = 0.3f,
    float SightReach = 3,
    float SightBend = 8,
    float SightWait = 0.45f,
    float SightStep = 5,
    float SightScan = 60,
    float SightInside = 9,
    float SightRate = 10,
    float SightAccel = 30,
    float SightBound = 30,
    float SightTurn = 25,
    float ReachPivot = 0,
    bool ReachPanWalking = false,
    float DestinationTime = 0,
    float DestinationSpan = 3,
    float DestinationCircle = 0.4f,
    float DestinationStraight = 0.85f,
    float DestinationNear = 1.5f,
    float DestinationLean = 15,
    float DestinationBend = 0.5f,
    float DestinationForget = 0.5f,
    float LensTurn = 0,
    float LensFrom = 60,
    bool ReachInRange = false,
    bool Tucks = true,
    bool TightByRoom = true,
    bool RoundByRoom = true)
{
    public static TrekCameraTuning Default { get; } = new();

    /// <summary>
    /// These numbers with some set by name, <c>Name=value</c> joined by commas, as <c>--trek-camera enhanced,TurnMost=90</c> gives
    /// them: any member of the record, found by reflection, so a new member needs no change here.
    /// </summary>
    public TrekCameraTuning Parse(string settings)
    {
        var tuning = this with { };
        foreach (var part in settings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
                throw new FormatException($"'{part}' isn't Name=value.");
            var (name, value) = (part[..eq].Trim(), part[(eq + 1)..].Trim());
            var property = typeof(TrekCameraTuning).GetProperties().FirstOrDefault(p => p.CanWrite && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"The trek camera has no setting '{name}'.");
            object parsed = property.PropertyType == typeof(int) ? int.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(float) ? float.Parse(value, CultureInfo.InvariantCulture)
                : property.PropertyType == typeof(bool) ? bool.Parse(value)
                : property.PropertyType == typeof(float[]) ? value.Split(';').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()
                : property.PropertyType == typeof(string) ? value
                : throw new FormatException($"'{name}' can't be set.");
            property.SetValue(tuning, parsed);
        }
        return tuning;
    }
}
