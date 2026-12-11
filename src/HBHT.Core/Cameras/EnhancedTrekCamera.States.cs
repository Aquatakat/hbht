using System.Numerics;
using HBHT.Core.Physics;

namespace HBHT.Core.Cameras;

/// <summary>
/// What has the enhanced trek camera's yaw (docs/systems/trek-camera.md section 3). Each is entered in one place
/// (<c>Enter</c>) and supplies the yaw's goal and limits to its one motion.
/// </summary>
public enum TrekCameraState
{
    /// <summary>The view holds where it is until he walks: one he didn't choose (an arrival, a view taken up, an authored shot let go), or one he set (rules 4, 12, 13, 21).</summary>
    Hold,
    /// <summary>The player is turning the camera, or the wait after his last turn hasn't passed (rule 4). Nothing automatic moves the yaw.</summary>
    Hand,
    /// <summary>The stick walks him: behind where he's going (rules 6, 7, 9, 10).</summary>
    Trail,
    /// <summary>A view he didn't choose returning to the normal camera in one calm swing as he sets off (rule 12).</summary>
    Swing,
    /// <summary>He has stopped: the view stops with him, once, carried on behind the way he faces where it was already turning there (rule 8).</summary>
    Stop,
    /// <summary>He stands a while: the view comes round behind the way he faces if it has the room to (rules 14, 15).</summary>
    Stand,
}

public sealed partial class EnhancedTrekCamera
{
    private TrekCameraState _state;

    /// <summary>What has the yaw (<see cref="TrekCameraState"/>).</summary>
    public TrekCameraState State => _state;

    /// <summary>Hold's: whether the view held is one he didn't choose, which swings behind as he sets off.</summary>
    private bool _unchosen;

    /// <summary>Swing's: the goal as it began, which his travel turning far from makes the turn his own.</summary>
    private float _swingFrom;

    /// <summary>Stop's and Stand's: whether the view settles behind the way he faces (a Stop's carried on, a Stand's from rest), decided as each is entered.</summary>
    private bool _settle;

    /// <summary>Stop's: the limits a settle carried on lands under, fixed on its first tick.</summary>
    private EasedLimits? _carry;

    /// <summary>How long the yaw has been at rest, seconds: a Stop hands over to a Stand after <see cref="TrekCameraTuning.StandWait"/> of it.</summary>
    private float _atRest;

    /// <summary>Where his travel last put the yaw's goal, radians, and the leans then, degrees: Stop's and Stand's goal; a settle's, behind the way he faced as it began.</summary>
    private float _travelGoal, _travelLean;

    /// <summary>The way round of a turn under way: ±1, or 0 for none (the short way).</summary>
    private int _round;

    /// <summary>Whether a turn's arm tucks in along its way round (Trail only): not yet decided, tucked, or not this turn.</summary>
    private enum Tuck { Undecided, On, Off }

    private Tuck _tuck;

    /// <summary>The tucked turn's arm goal (the least room along what's left of its arc) and how far round, radians, that narrowest part is.</summary>
    private float _turnPlan, _turnAt;

    /// <summary>The tucked turn's arm goal, for the rig.</summary>
    public float TurnPlan => _turnPlan;

    /// <summary>Whether a turn is tucked (the arm tucking in over its arc), for the rig: ±1 its way round, 0 none.</summary>
    public int TurnPlanned => _tuck == Tuck.On ? _round : 0;

    /// <summary>How far a settle carried on from his stop has yet to turn the boom, radians; 0 with none. The look's pan comes home in step with it.</summary>
    private float _carried;

    /// <summary>How far the boom's yaw turned this tick, radians.</summary>
    private float _turned;

    /// <summary>How far the tight swing's rates were blended in last tick, 0 to 1.</summary>
    private float _tight;

    /// <summary>
    /// What had the yaw last tick, for the log: the state's index (bits 0 to 3), a tucked turn (16), a settle or a carry (32), the
    /// wedge engaged (64), the whiskers pushing (128), urgency over 0.05 (256), sneaking (512). A change in it is the camera changing hands.
    /// </summary>
    public int Hands { get; private set; }

    /// <summary>
    /// The one place a state is entered, with what it decides as it is. A turn's way round ends with any change but a Swing's to a
    /// Trail (the swing's turn goes on as his own); a Stop and a Stand decide their settle here and never again.
    /// </summary>
    private void Enter(TrekCameraState state, bool unchosen = false, CollisionWorld? world = null, VisibleWorld? visible = null, Vector2 heading = default)
    {
        var from = _state;
        _state = state;
        _carry = null;
        _settle = false;
        if (!(from == TrekCameraState.Swing && state == TrekCameraState.Trail))
            (_round, _tuck) = (0, Tuck.Undecided);
        _unchosen = state == TrekCameraState.Hold && unchosen;
        if (state is not (TrekCameraState.Stop or TrekCameraState.Stand) || world is null || heading.LengthSquared() < 1e-8f)
            return;
        var t = Tuning;
        var round = Wrap(MathF.Atan2(-heading.Y, -heading.X) - _yaw);
        if (state == TrekCameraState.Stop)
        {
            // Only a view still turning carries on, and only the way it's turning, which near a half turn is either way round; turning
            // away from behind the way he faces, it stops (rule 8: once, and only slowing).
            if (MathF.Abs(_yawSpeed) <= t.StopTurning * Degree)
                return;
            if (MathF.Sign(round) != MathF.Sign(_yawSpeed))
                round = MathF.Abs(round) > t.HalfTurn * Degree ? round - MathF.Sign(round) * 2 * MathF.PI : 0;
        }
        else
        {
            // A settle from rest is a new motion of the look, not the stop's: the look's rule for the stop lets go of it.
            _released = false;
        }
        // Behind the way he faces, more than StandFrom round, and only where the boom keeps its room all along that way (rule 15).
        _settle = MathF.Abs(round) > t.StandFrom * Degree && MathF.Abs(round) <= t.TurnFurthest * Degree
            && LeastAlong(world, visible, round >= 0 ? 1 : -1, MathF.Abs(round)) >= MathF.Max(t.FadeFrom + t.StandClear, t.StandRoom * _arm);
        // Its goal is behind the way he faces now, fixed: turning on the spot with the stick (his travel not yet over MovingSpeed)
        // doesn't move it.
        if (_settle)
            (_round, _travelGoal, _travelLean) = (round >= 0 ? 1 : -1, _yaw + round, 0);
    }

    /// <summary>
    /// A tick of the yaw: the state's entries and exits, its goal (behind where he's going, sections 3 and 4 of the doc) with the
    /// room's and the look's additions, and one step of the yaw's <see cref="Eased"/> under the state's limits.
    /// </summary>
    private void StepYaw(CollisionWorld world, VisibleWorld? visible, Vector3 player, Vector2 heading, bool auto)
    {
        var t = Tuning;
        var from = _yaw;
        var going = _travel.Length() > t.MovingSpeed;
        // He walks: the stick moves him and his travel is over MovingSpeed. He stands from the tick the stick lets go, or, the stick
        // held, once his travel has died away (pressed into a wall).
        var walking = _stick && going;
        _atRest = MathF.Abs(_yawSpeed) < t.RestSpeed * Degree ? _atRest + Tick : 0;

        if (!auto)
        {
            if (_state != TrekCameraState.Hand)
                Enter(TrekCameraState.Hand);
        }
        else
        {
            switch (_state)
            {
                case TrekCameraState.Hand:
                    // The wait is up: the view is one he set, held till he walks (rule 4).
                    Enter(TrekCameraState.Hold);
                    break;
                case TrekCameraState.Trail or TrekCameraState.Swing when !walking:
                    Enter(TrekCameraState.Stop, world: world, visible: visible, heading: heading);
                    break;
                case TrekCameraState.Stop or TrekCameraState.Stand when walking:
                    Enter(TrekCameraState.Trail);
                    break;
                case TrekCameraState.Stop when _atRest > t.StandWait:
                    Enter(TrekCameraState.Stand, world: world, visible: visible, heading: heading);
                    break;
            }
        }

        // The goal, as an error off the yaw, radians, before what the room and the look add.
        var settling = _state is TrekCameraState.Stop or TrekCameraState.Stand && _settle;
        var trailing = _state is TrekCameraState.Trail or TrekCameraState.Swing || _state == TrekCameraState.Hold && walking
            || _state is TrekCameraState.Stop or TrekCameraState.Stand && going && !settling;
        var off = 0f;
        var lean = 0f;
        (Coming, DestinationPull) = (0, 0);
        if (settling)
        {
            // Behind the way he faced as the state was entered, the way round decided then.
            off = KeepRound(Wrap(_travelGoal - _yaw), choose: false);
        }
        else if (trailing)
        {
            // Behind the way he goes. Not on into his turn by how fast he's turning: the stick being the camera's, a view that turns
            // for his turning keeps him turning, and a walker holding forward curved on past a bend. With the destination on, the
            // goal stays where it was once the stick lets go: standing is still.
            if (_state is TrekCameraState.Stop or TrekCameraState.Stand && t.DestinationTime > 0)
            {
                off = Wrap(_travelGoal - _yaw);
            }
            else
            {
                var way = _way.LengthSquared() > 1e-6f ? _way : _travel;
                var (aim, pull) = Destination(player, MathF.Atan2(-way.Y, -way.X));
                var d = Wrap(aim - _yaw);
                if (_state == TrekCameraState.Hold)
                {
                    // He sets off from a held view: one he didn't choose, far off behind where he's going, swings (rule 12).
                    if (_unchosen && MathF.Abs(pull * d) > t.UnchosenSwing * Degree)
                    {
                        Enter(TrekCameraState.Swing);
                        _round = ChooseRound(world, visible, d);
                        _swingFrom = _yaw + pull * d;
                    }
                    else
                    {
                        Enter(TrekCameraState.Trail);
                    }
                }
                // Sneaking, the goal is the hunter's far side, not a turn of his: no way round is chosen or kept for it.
                if (Sneak.Weight > 0)
                    (_round, _tuck) = (0, Tuck.Undecided);
                else if (_state is TrekCameraState.Trail or TrekCameraState.Swing)
                    d = KeepRound(d, choose: _state == TrekCameraState.Trail, world, visible);
                off = pull * d;
            }
            // The leans: the path's bend and the nudges move the goal.
            foreach (var l in Leans)
                lean += Math.Clamp(l.Lean(player, _travel, Yaw), -l.Bound, l.Bound);
            lean = Math.Clamp(lean, -t.LeanBound, t.LeanBound) * (1 - Sneak.Weight);
            (_travelGoal, _travelLean) = (_yaw + off, lean);
        }
        else if (_state is TrekCameraState.Stop or TrekCameraState.Stand)
        {
            // Standing: where his travel last put the goal, leans and all.
            off = Wrap(_travelGoal - _yaw);
            lean = _travelLean;
        }
        _leanNow = lean;

        // Round him toward the outside of a bend while the lens can't see the reach's point (Sight.cs).
        var sight = StepSight(world, _state is TrekCameraState.Trail or TrekCameraState.Swing);
        // Behind him only where behind has room: whiskers about the goal push it, smoothly, toward the nearer open side.
        var ideal = _yaw + off;
        var aimed = _state is not (TrekCameraState.Hand or TrekCameraState.Hold);
        // Walking, where the boom behind his travel is cut and a yaw within the wedge either side keeps it: there instead.
        var striding = Math.Clamp((_travel.Length() - t.MovingSpeed) / MathF.Max(t.MovingSpeed, 1e-3f), 0, 1);
        var wedge = StepWedge(world, visible, ideal, striding, _state == TrekCameraState.Trail && _tuck != Tuck.On && Sneak.Weight <= 0);
        var e = off + (StepWhiskers(world, visible, ideal, aimed) + wedge + lean + sight) * Degree;
        WedgeOff = MathF.Abs(Wrap(_yaw - ideal)) / Degree;
        // Sneaking past a hunter: toward his far side from it, the short way, as quickly as its weight allows (rule 19). Not in his hand.
        var sneak = auto ? Sneak.Weight : 0;
        if (sneak > 0)
            e = Wrap(e + sneak * Wrap(Sneak.Yaw(player) - (_yaw + e)));
        YawOff = MathF.Abs(e) / Degree;
        YawGoal = Wrap(_yaw + e) / Degree;
        _lastE = e;

        if (_state == TrekCameraState.Swing)
        {
            // Within a few degrees of behind him, the swing is done; his travel turned far from where it was going, the turn is his own.
            if (MathF.Abs(e) < t.SwingDone * Degree || MathF.Abs(Wrap(ideal - _swingFrom)) > t.SwingOwn * Degree)
                Enter(TrekCameraState.Trail);
        }
        if (_state == TrekCameraState.Trail)
            StepTuck(world, visible, e, sneak);

        var limits = YawLimits(world, visible, e, sight, lean, sneak, striding);
        TurnCap = limits.Speed / Degree;
        _carried = 0;
        switch (_state)
        {
            case TrekCameraState.Stop when _settle:
            {
                // Carried on toward behind the way he faces, slowing evenly into it from the speed it had as he stopped: never quicker.
                var left = MathF.Sign(e) == MathF.Sign(_yawSpeed) ? MathF.Abs(e) : 0;
                _carry ??= EasedLimits.Landing(_yawSpeed, left, t.TurnFade, t.TurnJerk);
                _carried = left;
                _yawMotion.StepBy(e, _carry.Value);
                break;
            }
            case TrekCameraState.Stop or TrekCameraState.Hand or TrekCameraState.Hold:
                // No goal: it comes to rest, once (rule 8), or stays there; sneaking alone moves it, by its weight.
                _yawMotion.StepBy(e, limits with { Fade = Lerp(t.StopFade, limits.Fade, sneak) });
                break;
            default:
                _yawMotion.StepBy(e, limits);
                break;
        }
        _yaw = Wrap(_yaw);
        _turned = Wrap(_yaw - from);
        Hands = (int)_state | (_tuck == Tuck.On ? 16 : 0) | (settling ? 32 : 0) | (WedgeEngaged ? 64 : 0) | (MathF.Abs(_whisker) > 1 ? 128 : 0)
            | (Urgency > 0.05f ? 256 : 0) | (sneak > 0 ? 512 : 0);
    }

    /// <summary>
    /// What the yaw may do this tick, a goal <paramref name="e"/> radians off, by the state: the follow's curve of how far off it is
    /// (rule 6), raised by what may raise it (a lean answered as it is, a run at the lens, a swing, urgency, sneaking), scaled by how far
    /// he's really going (rule 7) and held down by what may hold it (the sight lean's bound, a settle's
    /// <see cref="TrekCameraTuning.StandTurn"/>, a tucked turn waiting for the arm), and never over <see cref="TrekCameraTuning.TurnMost"/>
    /// (rule 2); how fast it may quicken, by how wide, tight and urgent; the held brake while he walks, or
    /// <see cref="TrekCameraTuning.StopBrake"/> as he stands. The tight swing, urgency and sneaking blend their own limits in by their
    /// weights, the jerk among them, so a change of situation is a change of limits and never of the motion's shape.
    /// </summary>
    private EasedLimits YawLimits(CollisionWorld world, VisibleWorld? visible, float e, float sight, float lean, float sneak, float striding)
    {
        var t = Tuning;
        var walks = _state is TrekCameraState.Trail or TrekCameraState.Swing;
        // With no goal of its own (his hand, a held view, a stop not carried on) only sneaking moves it.
        var still = _state is TrekCameraState.Hand or TrekCameraState.Hold || _state == TrekCameraState.Stop && !_settle;
        // The swing's quicker rates where it lacks room and has far to go; a swing's, whatever the room.
        var tight = walks ? (1 - Room) * Math.Clamp((MathF.Abs(e) / Degree - t.TightFrom) / MathF.Max(t.TightFull - t.TightFrom, 1e-3f), 0, 1) : 0;
        var swing = _state == TrekCameraState.Swing
            ? Math.Clamp((MathF.Abs(e) / Degree - t.SwingDone) / MathF.Max(t.SwingFull - t.SwingDone, 1e-3f), 0, 1) : 0;
        _tight = tight = MathF.Max(tight, swing);

        // How fast: the follow's curve of how far off it is, which with the stick the camera's is how far off forward he's holding
        // it. The curve sees the whole error, so in a steady bend the sight lean moves the eye out by as much as it leans; but it
        // turns no faster than the rest of the error asks plus SightTurn, so a sight lean on top of a held stick and a pan never asks
        // the curve for its wide-angle rates.
        var curved = e - sight * Degree;
        var lens = LensMost(e, Follow(e));
        var most = lens;
        if (sight != 0)
            most = MathF.Min(most, Follow(curved) + t.SightTurn * Degree);
        most = MathF.Max(most, swing * t.TightTurn * Degree);
        // A lean is answered as it is, eased already: by the curve alone a small one would turn the view hardly at all.
        if (lean * e > 0)
            most = MathF.Max(most, t.LeanFollow * MathF.Abs(lean) * Degree);
        var keen = Smooth((MathF.Abs(curved) / Degree - 10) / 50);
        var accel = Lerp(Lerp(t.OpenTurnAccel, t.TurnAccel, keen), t.TightTurnAccel, tight) * Degree;
        var jerk = Lerp(t.TurnJerk, t.TightTurnJerk, tight) * Degree;
        most = MathF.Max(most, sneak * t.TurnMost * Degree);
        accel = MathF.Max(accel, sneak * t.SneakTurnAccel * Degree);
        jerk = MathF.Max(jerk, sneak * t.SneakTurnJerk * Degree);
        // Turn first, shorten second (rule 10): where the boom is about to lose much of its length and turning toward the goal keeps
        // it, the follow quickens to get there first. Only as he trails, his turn not tucked.
        var trails = _state == TrekCameraState.Trail;
        StepUrgency(world, visible, e, trails && _tuck != Tuck.On ? striding : 0, !Waiting);
        if (trails)
        {
            most = Lerp(most, MathF.Max(most, t.TurnMost * Degree), Urgency);
            accel = Lerp(accel, MathF.Max(accel, t.UrgentTurnAccel * Degree), Urgency);
            jerk = Lerp(jerk, MathF.Max(jerk, t.UrgentTurnJerk * Degree), Urgency);
        }

        // Only as far as he's really going: a jitter against a wall turns it hardly at all, and as he stops it slows. Standing, only the
        // whiskers' push moves it (his back to a wall); a settle behind the way he faces goes whole, at StandTurn at most.
        var pushed = Math.Clamp(MathF.Abs(_whisker) / MathF.Max(t.WhiskerTurnFull, 1e-3f), 0, 1);
        var going = still ? 0 : !walks && !_stick ? pushed : MathF.Max(Conviction, pushed);
        // How long a tail it lands with: a swing's is longer than the trail's, a settle's the longest.
        var fade = Lerp(t.TurnFade, t.SwingFade, tight);
        if (!walks && _settle)
        {
            going = 1;
            most = MathF.Min(most, t.StandTurn * Degree);
            fade = t.StandFade;
            if (_state == TrekCameraState.Stand)
                accel = MathF.Min(accel, t.StandAccel * Degree);
        }
        most = MathF.Max(most * going, sneak * t.TurnMost * Degree);
        // A tucked turn waits for the arm: no faster than lets it tuck in, at its moderate rate, before the narrowest part.
        if (_tuck == Tuck.On && _arm > _turnPlan + 0.05f)
        {
            var tuck = (_arm - _turnPlan) / MathF.Max(t.TurnArmIn, 0.1f) + t.TurnArmLead;
            most = MathF.Min(most, MathF.Max(t.TurnSlowest * Degree, _turnAt / tuck));
        }
        // Never faster than TurnMost (rule 2), but for a run at the lens's own allowance where that's set (a battle's).
        most = MathF.Min(most, MathF.Max(t.TurnMost * Degree, lens));
        // It brakes no harder than it quickens while he walks; otherwise it stops with him.
        var brake = !walks ? t.StopBrake * Degree : MathF.Max(accel, t.TurnHeldBrake * Degree);
        return new EasedLimits(most, accel, brake, jerk, fade);
    }

    /// <summary>
    /// <paramref name="d"/> (wrapped) the way round the turn under way keeps: chosen once, as a goal more than
    /// <see cref="TrekCameraTuning.TurnFrom"/> off first asks for it (with <paramref name="choose"/>), and kept until the view is within
    /// <see cref="TrekCameraTuning.TurnDone"/> of it, or the goal has moved so far that way would take more than
    /// <see cref="TrekCameraTuning.TurnFurthest"/> round: then the short way, kept in its turn.
    /// </summary>
    private float KeepRound(float d, bool choose, CollisionWorld? world = null, VisibleWorld? visible = null)
    {
        var t = Tuning;
        if (_round == 0 && choose && world is not null && MathF.Abs(d) > t.TurnFrom * Degree)
            (_round, _tuck) = (ChooseRound(world, visible, d), Tuck.Undecided);
        if (_round == 0)
            return d;
        var kept = _round > 0 && d < 0 ? d + 2 * MathF.PI : _round < 0 && d > 0 ? d - 2 * MathF.PI : d;
        if (MathF.Abs(kept) > t.TurnFurthest * Degree)
        {
            (_round, _tuck) = (d >= 0 ? 1 : -1, Tuck.Undecided);
            return d;
        }
        if (MathF.Abs(kept) < t.TurnDone * Degree)
            (_round, _tuck) = (0, Tuck.Undecided);
        return kept;
    }

    /// <summary>
    /// The one chooser of a turn's way round, <paramref name="d"/> off: the shorter way, or near a half turn
    /// (<see cref="TrekCameraTuning.HalfTurn"/>) the way it's already turning; whole along it (the place's length all the way, but for
    /// <see cref="TrekCameraTuning.ArrivalShortfall"/>), that's the way, an ordinary turn. Otherwise the way whose least room along its
    /// arc, plus <see cref="TrekCameraTuning.TurnBias"/> of the length each for being the shorter and for being the way it's turning, is
    /// greater: where the boom would close up along one way and the other keeps more room, the other.
    /// </summary>
    private int ChooseRound(CollisionWorld world, VisibleWorld? visible, float d)
    {
        var t = Tuning;
        var shorter = d >= 0 ? 1 : -1;
        var turning = MathF.Abs(_yawSpeed) > t.RestSpeed * Degree ? MathF.Sign(_yawSpeed) : 0;
        var first = MathF.Abs(d) > t.HalfTurn * Degree && turning != 0 ? turning : shorter;
        var want = _length * (1 - t.ArrivalShortfall);
        var (near, _) = Arc(world, visible, first, Span(d, first));
        if (near >= want)
            return first;
        var (far, _) = Arc(world, visible, -first, Span(d, -first));
        float Score(int side, float least) => least + t.TurnBias * _length * ((side == shorter ? 1 : 0) + (side == turning ? 1 : 0));
        return Score(first, near) >= Score(-first, far) ? first : -first;
    }

    /// <summary>How far round, radians, a goal <paramref name="d"/> off is that way round (<paramref name="side"/>, ±1).</summary>
    private static float Span(float d, int side) =>
        side > 0 ? (d >= 0 ? d : d + 2 * MathF.PI) : (d <= 0 ? -d : 2 * MathF.PI - d);

    /// <summary>
    /// The tuck (Trail only; rule 10). A turn more than <see cref="TrekCameraTuning.TurnFrom"/> off whose way round isn't whole is tucked:
    /// the arm rides the least room along what's left of its arc (<see cref="Fit"/>) and the yaw waits for it. Not where the look ahead
    /// along his travel already sees a nearer wall than that least (tucking can't help: not this turn), nor while he sneaks. Every
    /// other tick the room along what's left of the arc is read again.
    /// </summary>
    private void StepTuck(CollisionWorld world, VisibleWorld? visible, float e, float sneak)
    {
        var t = Tuning;
        if (_round == 0 || t.TurnFrom <= 0)
            return;
        if (sneak > 0)
        {
            if (_tuck == Tuck.On)
                _tuck = Tuck.Undecided;
            return;
        }
        var span = Span(e, _round);
        if (_tuck == Tuck.Undecided)
        {
            if (MathF.Abs(e) <= t.TurnFrom * Degree)
                return;
            var (least, at) = Arc(world, visible, _round, span);
            _tuck = least >= _length * (1 - t.ArrivalShortfall) || EnvelopeLast < least - 0.05f ? Tuck.Off : Tuck.On;
            (_turnPlan, _turnAt) = (least, at);
            return;
        }
        if (_tuck == Tuck.On && Ticks % 2 == 0)
            (_turnPlan, _turnAt) = Arc(world, visible, _round, span);
    }

    /// <summary>
    /// The room along an arc of <paramref name="span"/> radians <paramref name="side"/> round from the yaw: the least of eight samples
    /// at the place's pitch, from the pivot now and from where it's going, and how far round that least is.
    /// </summary>
    private (float Least, float At) Arc(CollisionWorld world, VisibleWorld? visible, int side, float span)
    {
        var ahead = PivotAhead(world);
        var (yaw, pivot) = (_yaw, _pivot);
        var (least, at) = (float.MaxValue, 0f);
        for (var k = 1; k <= 8; k++)
        {
            _yaw = yaw + side * span * k / 8;
            var room = Free(world, visible, DirectionAt(_basePitch), _length);
            if (ahead.LengthSquared() > 1e-4f)
            {
                _pivot = pivot + ahead;
                room = MathF.Min(room, Free(world, visible, DirectionAt(_basePitch), _length));
                _pivot = pivot;
            }
            if (room < least)
                (least, at) = (room, span * k / 8);
        }
        _yaw = yaw;
        return (least, at);
    }
}
