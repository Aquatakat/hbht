using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The turn's hold: what has the picture while the player has the stick and none of the follow camera and the aim takes it
// (docs/battle-camera-design.md, section 4).
public sealed partial class EnhancedCamera
{
    /// <summary>
    /// A tick the player has the stick and neither the follow camera nor the aim has the picture (section 4): a party member's turn
    /// opening, held on the opening's pose (<paramref name="opener"/>) from the tick it opens through the tick the character first moves
    /// or turns, cut to or kept as the opening says; a menu, holding the pose shown; the player's hand on the camera (R or its stick), the
    /// original's shot as it is; a throw's free cursor and an area placed, their aims (<see cref="ShotFinder.Aimed"/>,
    /// <see cref="ShotFinder.Placed"/>), panned to. Anything else holds the pose shown. Its speeds are capped by who has the stick
    /// (<see cref="Mode"/>), as the driver's and the follow camera's are by theirs.
    /// </summary>
    /// <param name="original">The original's camera, which the player's hand takes over.</param>
    /// <param name="watched">No turn of the player's is open in the composer (its first turn's, scheduled without opening): its caps are the watch's.</param>
    internal void Hold(CameraScene scene, DrawnCamera original, bool watched, Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?> opener)
    {
        _scene = scene;
        var t = Tuning;
        if (!ReferenceEquals(_world, scene.World) || _finder is null)
        {
            _world = scene.World;
            _finder = new ShotFinder(new SightLines(_world), t);
        }
        _finder.Tuning = t;
        _finder.Field = scene.Field;
        var sight = _finder.Sight;
        sight.Radius = t.SightRadius;
        sight.BodyScale = t.BodyOcclusion;
        sight.Bodies.Clear();
        foreach (var b in scene.Bodies)
        {
            if (!b.Freed)
                sight.Bodies.Add(b.Sphere);
        }
        // The point the character is followed by, which carries the view on the opening's first ticks.
        if (scene.Current is { } followed)
        {
            var body = scene.Centre(followed);
            if (_followOf != followed || Vector3.Distance(body, _follow.At) > t.FollowReach)
            {
                _follow.Reset(body);
                _followOf = followed;
            }
            else
            {
                _follow.Step(body, t.FollowSmoothing);
            }
        }
        else
        {
            _followOf = null;
        }
        (_directed, Watched) = (true, watched);
        // The watch's caps on the turn where nobody's turn is open in the composer, judged before aiming takes the camera from the hand.
        var watchCaps = Mode == ViewMode.Watch;
        var originalShot = Shot.Of(original.Position, original.Aim, _motion?.Current.Yaw ?? Shot.YawOf(original.LookXZ));
        _from = _motion?.Current.Yaw ?? originalShot.Yaw;
        var fresh = scene.Current != _turnOf;
        if (fresh)
        {
            _turnOf = scene.Current;
            TurnEnded();
        }
        // The player's turn begun, or come back to from a menu or an aim: the one tick of it that may cut.
        var entering = scene.State == CombatState.Turn && (fresh || _stateWas != CombatState.Turn);
        _stateWas = scene.State;
        Entering = entering;
        // Aiming takes the camera back from the player's hand.
        if (scene.State is CombatState.TargetAttack or CombatState.TargetSpell or CombatState.TargetThrown or CombatState.PlaceArea)
            Released = false;

        var aimed = _aiming;
        _aiming = null;
        _cutNow = false;
        _turnBy = 0;
        var intent = Intent;
        (intent.Behind, intent.Framing, intent.FramingTo, intent.EyeRail, intent.Along) = (null, null, null, null, null);
        intent.Rail.Clear();
        var kindWas = Kind;
        Opened = null;
        var subjects = new List<ShotSubject>();
        var goal = HeldGoal(originalShot, aimed, opener, subjects);
        if (_motion is null)
        {
            // Nothing has made the mover (an intro whose push found no opening): it starts on the goal, the opening's pose where there
            // is one, as the driver's first plan starts it.
            Start(scene, goal);
        }

        var served = false;
        var keptTurn = false;
        var openerDecides = false;
        if (fresh)
            _openFresh = true;
        // A turn of the player's opening: the opening's pose, cut to or kept as the opening says.
        if (entering && !Released && _motion is { } shownAt)
        {
            var headed = Headed(shownAt);
            var opening = _openFresh;
            _openFresh = false;
            if (opening && scene.Current is { } opensFor && opener(opensFor, headed, shownAt.Current) is { } chosen)
            {
                goal = chosen.Pose;
                (_cutNow, openerDecides) = (!chosen.Keep, true);
                (_opened, _opening) = (true, (scene.Centre(opensFor), scene.Heading(opensFor)));
                _stood = (0, scene.Centre(opensFor), null);
                if (chosen.Keep)
                    (served, keptTurn) = (true, true);
            }
            Opened = new TurnOpening(goal, headed, kindWas, opening, served);
        }
        Steady = false;
        HeldOff = false;
        if (!Released)
            goal = goal with { Pitch = Math.Clamp(goal.Pitch, Rad(-60), Rad(89)), Distance = MathF.Max(goal.Distance, t.NearestDistance) };
        Planned = goal;

        var caps = t.Caps;
        var player = scene.Current is { } who && !scene.Controlled(who) ? who : null;
        Walking = !Released && _aiming is null && scene.State == CombatState.Turn && player is not null;
        Watching = false;
        (_driftRate, _driftAngle, _driftPlanned, _driftGoal, _driftPush, _movePush, MoveShown) = (0, 0, null, null, 0, 0, null);
        Goal = goal;
        // Whether the character is out of the shot shown as their turn opens, which cuts.
        var edge = 0f;
        if (!Released && scene.State == CombatState.Turn && player is { } me && _motion is { } shown)
        {
            var (x, y, depth) = ShotFraming.OnScreen(shown.Current, scene.Centre(me), t.Lens);
            edge = depth <= 0 ? float.PositiveInfinity : MathF.Max(MathF.Abs(x), MathF.Abs(y));
        }
        var lost = edge > 1;
        Quick = Released || _aiming is not null;
        var motion = _motion!;
        Cap(motion, goal, caps, watchCaps);
        // The opening's first ticks, before the shot stood in is held, ride with the point the character is followed by.
        var (carriedBy, turnedBy) = (Vector3.Zero, 0f);
        if (Walking && !_standHeld && _followOf is { } walker && walker == _scene.Current)
        {
            carriedBy = _follow.Moved;
            if (!_glided)
                (_turnRate, _turnRateSpeed) = (0, 0);
            Smooth(ref _turnRate, ref _turnRateSpeed, _turnBy, 1 / MathF.Max(t.TurnSmoothing, 1e-3f));
            turnedBy = _turnRate;
            motion.Carry(carriedBy);
            if (turnedBy != 0)
                motion.Turn(turnedBy);
        }

        // The view's turn evened over about half a second: the way it has been turning.
        _recentTurn += (motion.Speeds.Yaw - _recentTurn) / 30;
        var now = motion.Current;
        var travel = Vector3.Distance(goal.Aim, now.Aim);
        var turn = MathF.Max(now.Pitch, goal.Pitch) < Rad(75) ? MathF.Abs(Shot.Wrap(goal.Yaw - now.Yaw)) : 0;
        var tilt = MathF.Abs(goal.Pitch - now.Pitch);
        // Never while the player walks the character: the stick's way would turn under them.
        var mayCut = !Released && (!Walking || entering);
        var cut = _cutNow || !openerDecides && (mayCut && (travel > t.CutDistance || turn > Rad(t.CutTurn) || tilt > Rad(t.CutPitch))
            || entering && !Released && !keptTurn && (lost || !served && (travel > t.EnterCutDistance || turn > Rad(t.EnterCutTurn)))
            // A turn opening on a shot back the other way from a camera still turning is cut to rather than turned back to.
            || entering && Mode is ViewMode.Watch or ViewMode.Control && turn > Rad(8) && Shot.Wrap(goal.Yaw - now.Yaw) * _recentTurn < 0
                && MathF.Abs(_recentTurn) > Rad(1));
        // Into an aim, about one, or back from one to the turn, the move is a pan, not a cut, so the player sees where they're aiming.
        var (aimingNow, wasAiming) = (_aiming is not null, aimed is not null);
        if (Released || _cutNow || _pan is { } p && p.State != _scene.State)
            _pan = null;
        if (_pan is null && !Released && !_cutNow
            && (aimingNow && (wasAiming ? cut : travel > 1 || turn > Rad(10) || tilt > Rad(10)) || wasAiming && entering && cut))
        {
            // Long enough for its travel, and for its turn and tilt to peak no faster than PanTurnMost: smootherstep peaks at 1.875
            // times its mean.
            var byTravel = Math.Clamp((int)MathF.Round(t.PanTicks + travel * t.PanTicksPerUnit), t.PanTicks, Math.Max(t.PanTicks, t.PanMostTicks));
            var byTurn = (int)MathF.Ceiling(1.875f * 60 * MathF.Max(turn, tilt) * 180 / MathF.PI / MathF.Max(t.PanTurnMost, 1));
            var (yawSpeed, pitchSpeed, zoomSpeed) = motion.Speeds;
            _pan = (_scene.State, now, 0, Math.Max(byTravel, byTurn), (motion.AimSpeed, yawSpeed, pitchSpeed, zoomSpeed));
        }
        Quick |= _pan is not null;
        if (_pan is { } pan)
        {
            // Eased in and out (smootherstep), setting off at the speed the camera had, and moved with the speed it gives.
            var done = pan.Done + 1;
            var s = (float)done / pan.Ticks;
            var panned = Blend(pan.From, goal, s * s * s * (s * (6 * s - 15) + 10));
            var lead = s * (1 + s * s * (-6 + s * (8 - 3 * s))) * pan.Ticks / 60f;
            var v0 = pan.Speed;
            motion.PanTo(new Shot(panned.Aim + v0.Aim * lead, Shot.Wrap(panned.Yaw + v0.Yaw * lead), panned.Pitch + v0.Pitch * lead,
                panned.Distance * MathF.Exp(v0.Distance * lead)));
            _pan = done >= pan.Ticks ? null : pan with { Done = done };
        }
        else if (cut)
        {
            motion.Cut(goal);
            Camera.Cut();
            Cuts++;
        }
        else if (Released)
        {
            // The player's hand on the camera: the original's shot as it is, which eases itself (its leash and its orbit's turn).
            motion.Cut(goal);
        }
        else if (Walking && !_standHeld)
        {
            // The opening's first ticks: glided onto, from a camera still moving.
            _glide.Time = t.GlideTime;
            if (_glided)
            {
                _glide.Carry(carriedBy);
                _glide.Turn(turnedBy);
            }
            else
            {
                var (yawSpeed, pitchSpeed, zoomSpeed) = motion.Speeds;
                _glide.Reset(motion.Current, (motion.AimSpeed, yawSpeed, pitchSpeed, zoomSpeed), motion.Rest, goal);
            }
            _glide.Step(goal);
            motion.Step(_glide.Current, _glide.Speeds, _glide.Landing);
        }
        else
        {
            motion.Step(t.TravelZoom > 0 && travel * t.TravelZoom > goal.Distance ? goal with { Distance = travel * t.TravelZoom } : goal);
        }
        HitCut = false;
        _glided = Walking && !_standHeld && _pan is null && !cut;
        if (cut && Walking)
        {
            _glide.Time = t.GlideTime;
            _glide.Reset(goal, default);
            _glided = true;
        }
        var placed = motion.Current;
        Place(placed);

        intent.Subjects.Clear();
        intent.Subjects.AddRange(subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens) = (goal, placed, Kind, t.Lens);
        (intent.Turn, intent.Target, intent.Follow) = (_scene.Current, null, FollowAt);
        (intent.Vantage, intent.Field) = (null, _finder.Field);
        intent.Move = Kind;
    }

    /// <summary>
    /// The mover's caps by who has the stick: quicker aiming, the glide's pace on the turn, the zoom out quicker than in, and while
    /// watching (<paramref name="watchCaps"/>) the turn's acceleration and speed capped as the watch's are.
    /// </summary>
    private void Cap(CappedMotion motion, Shot goal, MotionCaps caps, bool watchCaps)
    {
        var t = Tuning;
        motion.Caps = _aiming is not null ? caps with { Aim = caps.Aim * t.AimingAcceleration, Settle = caps.Settle * MathF.Sqrt(t.AimingAcceleration) }
            : Walking ? new MotionCaps(caps.Aim * t.GlidePace, caps.Turn * t.GlidePace, caps.Zoom * t.GlidePace, caps.Settle * MathF.Sqrt(t.GlidePace),
                caps.TurnSettle * MathF.Sqrt(t.GlidePace), caps.ZoomSettle * MathF.Sqrt(t.GlidePace))
            : caps;
        // Widening quicker than it closes in, and braking as quickly as it widened.
        if (!Released && _aiming is null && goal.Distance > motion.Current.Distance * 1.05f)
            motion.Caps = motion.Caps with { Zoom = motion.Caps.Zoom * t.DrawBackPace, ZoomSettle = motion.Caps.ZoomSettle * MathF.Sqrt(t.DrawBackPace) };
        else if (!Released && _aiming is null && motion.Speeds.Distance > 0 && goal.Distance < motion.Current.Distance)
            motion.Caps = motion.Caps with
            {
                Zoom = MathF.Max(motion.Caps.Zoom, MathF.Min(motion.Caps.Zoom * t.DrawBackPace, motion.Speeds.Distance * 60)),
                ZoomSettle = motion.Caps.ZoomSettle * MathF.Sqrt(t.DrawBackPace),
            };
        // The cap is on setting off, not on braking.
        _turnCapped = watchCaps;
        if (watchCaps && !Walking && _aiming is null && t.StopTurnAcceleration < motion.Caps.Turn
            && !Braking(motion.Speeds.Yaw, Shot.Wrap(goal.Yaw - motion.Current.Yaw), Rad(t.StopTurnAcceleration))
            && !Braking(motion.Speeds.Pitch, goal.Pitch - motion.Current.Pitch, Rad(t.StopTurnAcceleration)))
            motion.Caps = motion.Caps with { Turn = t.StopTurnAcceleration, TurnSettle = motion.Caps.TurnSettle * MathF.Sqrt(t.StopTurnAcceleration / MathF.Max(motion.Caps.Turn, 1e-3f)) };
        motion.TurnSpeedMost = watchCaps && !Walking && _aiming is null ? Rad(t.StopTurnSpeed)
            : Mode == ViewMode.Control && _aiming is null ? Rad(t.WalkTurnMost) : float.PositiveInfinity;
        motion.PitchSpeedMost = Mode is ViewMode.Watch or ViewMode.Control && _aiming is null ? Rad(t.ControlPitchRate) : float.PositiveInfinity;
        motion.GoalJump = t.GoalJump;
        motion.MostFollowed = (0, 0);
        motion.NearestDistance = MathF.Min(t.NearestDistance, goal.Distance);
        motion.CarryEased = Mode is ViewMode.Watch or ViewMode.Control;
    }

    /// <summary>The hold's goal this tick (<see cref="Hold"/>), and what it holds.</summary>
    private Shot HeldGoal(Shot originalShot, (CombatState, Combatant, float)? aimed, Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?> opener,
        List<ShotSubject> subjects)
    {
        var shown = _motion is { } m ? m.Current : originalShot;
        if (_scene.Current is not { } current)
        {
            Kind = "held, nobody's turn";
            return shown;
        }
        if (Released)
        {
            Kind = "the original's, the player's hand on it";
            return originalShot;
        }
        var t = Tuning;
        switch (_scene.State)
        {
            case CombatState.PlaceArea when _scene.Facts.AreaMarker is { } marker:
                Kind = "placing an area, from above";
                var area = AreaShot(current, aimed, marker);
                subjects.AddRange(_subjects);
                return area;
            case CombatState.TargetThrown:
                Kind = "aiming a throw";
                var reticle = Ground(_scene.Facts.ThrownAim, current);
                subjects.Add(new ShotSubject(reticle, 1));
                return Aimed(current, aimed, reticle, 1, Rad(t.AimPitch));
            case CombatState.Turn:
                subjects.Add(_scene.Sphere(current));
                return TurnHeld(current, shown, opener);
            case CombatState.MenuSpells or CombatState.MenuItems or CombatState.TroubadourPrompt or CombatState.Pause:
                // The player choosing: the view holds where it is.
                Kind = "held while the player chooses";
                return shown;
        }
        Kind = "held";
        return shown;
    }

    /// <summary>
    /// The turn's opening held (section 11): the opening's pose from the tick the turn opens through the tick the character first moves or
    /// turns, the shot stood in from its second tick on moved onto under the caps rather than glided. Where the opening found no pose,
    /// the pose shown.
    /// </summary>
    private Shot TurnHeld(Combatant current, Shot shown, Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?> opener)
    {
        var holding = _opened && _opening is not null && _scene.State != CombatState.Intro;
        var me = _scene.Centre(current);
        var heading = _scene.Heading(current);
        if (!_opened)
            (_opened, _opening) = (true, (me, heading));
        else if (_opening is { } o && (Flat(me - o.At) > 0.05f || Vector2.Dot(heading, o.Heading) < MathF.Cos(Rad(2))))
            _opening = null;
        var pose = _opening is not null || holding
            ? opener(current, _motion is { } m ? Headed(m) : shown, _motion?.Current ?? shown)?.Pose
            : null;
        if (pose is not { } found)
        {
            Kind = "held, the turn's opening found no pose";
            _standHeld = true;
            return shown;
        }
        // The tick the character first moves or turns is still the hold's, nothing carried; the follow camera takes the next.
        if (holding && _opening is null)
        {
            Kind = "the turn's opening, held as the character moves";
            _standHeld = true;
            return found;
        }
        Kind = "the turn's opening";
        _standHeld = false;
        var still = Flat(me - _stood.At) < 0.05f;
        _stood = still ? _stood with { Ticks = _stood.Ticks + 1 } : (0, me, null);
        if (_stood.Ticks < 1)
            return found;
        if (_stood.Shot is { } held)
        {
            Kind += ", standing";
            _standHeld = true;
            return held;
        }
        _stood = _stood with { Shot = found };
        _glided = false;
        return found;
    }
}
