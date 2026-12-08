using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// The battle camera under Camera: Enhanced (docs/systems/battle-camera.md, section 4): the one mover (<see cref="CappedMotion"/>) and the
/// camera shown, which the driver, the follow camera and the aim each put on the pose they show, so the next owner goes on from there
/// with no jump; and the turn's hold (<see cref="Hold"/>), which has the picture the rest of the time the player has the stick. The shot
/// it shows is the battle's camera while the player plays a turn (<see cref="CombatCamera.Hand"/>), so the stick and the aim are read
/// against what the player sees. It only reads the drawing and draws no random numbers.
/// </summary>
public sealed class BattleCamera
{
    private CappedMotion? _motion;
    private ShotFinder? _finder;
    private Physics.CollisionWorld? _world;

    /// <summary>What an area's aim holds: its ring.</summary>
    private readonly List<ShotSubject> _subjects = [];

    private Combatant? _turnOf;

    /// <summary>Whose turn it last opened: the turn's hold's, till the driver has the picture.</summary>
    public Combatant? TurnOf => _turnOf;

    private CombatState? _stateWas;

    /// <summary>The state an aim began in, its aimer and the yaw it took, so the aim's yaw holds while it's open.</summary>
    private (CombatState State, Combatant Who, float Yaw)? _aiming;

    /// <summary>The opening's pose is cut to this tick.</summary>
    private bool _cutNow;

    /// <summary>The point the character is followed by, which carries the view on the opening's first ticks.</summary>
    private readonly FollowPoint _follow = new();

    private Combatant? _followOf;

    /// <summary>A pan into an aim, about one, or back from one: the state it's for, where it set off, its ticks, and the speeds it had.</summary>
    private (CombatState State, Shot From, int Done, int Ticks, (Vector3 Aim, float Yaw, float Pitch, float Distance) Speed)? _pan;

    /// <summary>The glide the opening's first ticks ride.</summary>
    private readonly ShotGlide _glide = new();

    private bool _glided;
    private float _turnRate, _turnRateSpeed;

    /// <summary>Whether the turn's opening has been taken, and where the character stood and faced as it was, till they first move or turn.</summary>
    private bool _opened;

    private (Vector3 At, Vector2 Heading)? _opening;

    /// <summary>A turn's first opening is still to be cut to or kept.</summary>
    private bool _openFresh;

    /// <summary>The opening's pose stood in: the ticks stood, where, and the pose held from the second tick on.</summary>
    private (int Ticks, Vector3 At, Shot? Shot) _stood;

    /// <summary>Whether the pose stood in is held this tick, moved onto under the caps rather than glided.</summary>
    private bool _standHeld;

    /// <summary>The view's yaw speed evened over about half a second, radians a second (a turn's opening cut against a turning view).</summary>
    private float _recentTurn;

    /// <summary>The ground last found under the eye shown, and where.</summary>
    private (Vector2 At, float Y)? _ground;

    /// <summary>The yaw shown as this tick began.</summary>
    private float _from;

    /// <summary>The scene this tick reads.</summary>
    private CameraScene _scene = null!;

    /// <summary>The turn's opening this tick (the turn's first, or one come back to from a menu), for the plan report.</summary>
    public TurnOpening? Opened { get; private set; }

    /// <summary>Whether the player's turn opens this tick: its first, or come back to from a menu.</summary>
    public bool Entering { get; private set; }

    /// <summary>The camera shown.</summary>
    public FollowCamera Camera { get; } = new(default, Vector2.UnitY) { Mode = CameraMode.Interior };

    /// <summary>What it means to show, for F3 and the log.</summary>
    public CameraIntent Intent { get; } = new();

    public CameraTuning Tuning { get; set; } = CameraTuning.Default;

    /// <summary>The mover, made on the battle's first shot.</summary>
    public CappedMotion? Motion => _motion;

    /// <summary>The arena's sight and its shots, made with the mover.</summary>
    public ShotFinder? Finder => _finder;

    /// <summary>The goal the camera moves toward this tick.</summary>
    public Shot Goal { get; private set; }

    /// <summary>The goal as planned this tick (the same as <see cref="Goal"/>).</summary>
    public Shot Planned { get; private set; }

    /// <summary>
    /// Who has the stick, for the turn hold's caps: the player's hand on the camera, a turn of theirs open in the composer (Control), or
    /// none (Watch, the driver's; a battle's first turn is scheduled without opening). Null before the director has said.
    /// </summary>
    public ViewMode? Mode => _directed ? Released ? ViewMode.Hand : Watched ? ViewMode.Watch : ViewMode.Control : null;

    /// <summary>Whether no turn of the player's is open in the composer.</summary>
    public bool Watched { get; private set; }

    private bool _directed;

    /// <summary>The director says whether a turn of the player's is open (<see cref="Watched"/>).</summary>
    public void Direct(bool watched) => (_directed, Watched) = (true, watched);

    /// <summary>Whether the driver has the picture.</summary>
    public bool Watching { get; private set; }

    /// <summary>Whether the player's hand is on the camera (R or its stick): the original's camera has it till they aim or the turn ends.</summary>
    public bool Released { get; private set; }

    /// <summary>Whether the turn's hold quickens the caps this tick: the hand, or an aim.</summary>
    public bool Quick { get; private set; }

    /// <summary>Whether the player has the character in their turn this tick.</summary>
    public bool Walking { get; private set; }

    /// <summary>Whether the turn's opening holds: from the tick it opens till the character first moves or turns.</summary>
    public bool Opening => _opened && _opening is not null;

    /// <summary>What has the picture, in words.</summary>
    public string Kind { get; private set; } = "";

    /// <summary>The spawn the turn's opening looked to with no enemy on the field (<see cref="CameraDriver.OpeningReserve"/>), for <see cref="Kind"/>.</summary>
    internal Func<string?>? OpeningReserve { get; set; }

    /// <summary>How often it has cut rather than moved.</summary>
    public int Cuts { get; private set; }

    /// <summary>F3's line.</summary>
    public string Status
    {
        get
        {
            if (_motion is not { } m)
                return "camera: not yet started";
            var s = m.Current;
            return string.Create(CultureInfo.InvariantCulture,
                $"camera: {Kind}{(Released ? ", yours" : "")}; yaw {Deg(s.Yaw):F0} pitch {Deg(s.Pitch):F0} distance {s.Distance:F1}, aim speed {m.AimSpeed.Length():F1}, cuts {Cuts}");
        }
    }

    /// <summary>
    /// The player turns the camera in their turn: it lets go, and the original's camera takes over from the shot shown until they aim or
    /// the turn ends, its leash swooping it in as it pulls.
    /// </summary>
    internal void TakeHand(FollowCamera original)
    {
        if (Released || _motion is null)
            return;
        Released = true;
        original.TakeOver(Camera.Position, Camera.Aim, Camera.LookXZ);
    }

    /// <summary>A turn ends: the hand let go, the opening and the aim forgotten.</summary>
    private void TurnEnded()
    {
        Released = false;
        _aiming = null;
        _opened = false;
        _opening = null;
        _glided = false;
    }

    /// <summary>
    /// The battle's first shot (docs/systems/battle-camera.md, sections 10 and 11): the mover is made on <paramref name="first"/> and cut
    /// to, with the arena's sight for placing the eye over the ground. Nothing where the mover is already made.
    /// </summary>
    internal void Start(CameraScene scene, Shot first)
    {
        if (_motion is not null)
            return;
        if (!ReferenceEquals(_world, scene.World) || _finder is null)
        {
            _world = scene.World;
            _finder = new ShotFinder(new SightLines(_world), Tuning);
        }
        _motion = new CappedMotion(first, Tuning.Caps);
        Camera.Cut();
    }

    /// <summary>
    /// The driver (<see cref="CameraDriver"/>) has the picture this tick, having stepped <see cref="Motion"/> toward
    /// <paramref name="goal"/>: the shot is placed, a cut counted, and the intent filled from the driver's take.
    /// </summary>
    internal void Driven(Shot goal, bool cut, CameraDriver driver)
    {
        if (_motion is not { } m)
            return;
        if (cut)
        {
            Camera.Cut();
            Cuts++;
        }
        (Goal, Planned, Watching) = (goal, goal, true);
        Kind = driver.Line;
        Place(m.Current);
        var intent = Intent;
        intent.Subjects.Clear();
        intent.Subjects.AddRange(driver.Subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens, intent.Move) = (goal, m.Current, Kind, Tuning.Lens, driver.Line);
        intent.Moved = (driver.Line, 0);
        // The turn that opens next judges its cut from the driven camera: the view's turn evened over half a second, and no turn of the
        // player's open while the driver has the picture (so the next is a fresh one).
        _recentTurn += (m.Speeds.Yaw - _recentTurn) / 30;
        (_turnOf, _stateWas) = (null, null);
    }

    /// <summary>
    /// The aim's camera (<see cref="BattleAim"/>), or the intro's push, has the picture this tick, the mover on <paramref name="shown"/>:
    /// placed and the intent filled. None of the turn's own state is stepped, so the turn it opened goes on when the aim gives the picture
    /// back. Aiming takes the camera from the player's hand.
    /// </summary>
    internal void Aimed(Shot shown, string line, IEnumerable<ShotSubject> subjects)
    {
        if (_motion is not { } m)
            return;
        Released = false;
        (Goal, Planned) = (shown, shown);
        Kind = line;
        Place(m.Current);
        var intent = Intent;
        intent.Subjects.Clear();
        intent.Subjects.AddRange(subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens, intent.Move) = (shown, m.Current, Kind, Tuning.Lens, line);
        intent.Moved = (line, 0);
        _recentTurn += (m.Speeds.Yaw - _recentTurn) / 30;
    }

    /// <summary>
    /// A tick the player has the stick and neither the follow camera nor the aim has the picture (section 4): a party member's turn
    /// opening, held on the opening's pose (<paramref name="opener"/>) from the tick it opens through the tick the character first moves
    /// or turns, cut to or kept as the opening says; a menu, holding the pose shown; the player's hand on the camera (R or its stick), the
    /// original's shot as it is; a throw's free cursor and an area placed, their aims (<see cref="ShotFinder.Aimed"/>,
    /// <see cref="ShotFinder.Placed"/>), panned to. Anything else holds the pose shown. Its speeds are capped by who has the stick
    /// (<see cref="Mode"/>).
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
        Direct(watched);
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
        // The player's turn begun, or come back to from a menu: the one tick of it that may cut.
        var entering = scene.State == CombatState.Turn && (fresh || _stateWas != CombatState.Turn);
        _stateWas = scene.State;
        Entering = entering;
        // Aiming takes the camera back from the player's hand.
        if (scene.State is CombatState.TargetAttack or CombatState.TargetSpell or CombatState.TargetThrown or CombatState.PlaceArea)
            Released = false;

        var aimed = _aiming;
        _aiming = null;
        _cutNow = false;
        var intent = Intent;
        var kindWas = Kind;
        Opened = null;
        var subjects = new List<ShotSubject>();
        var goal = HeldGoal(originalShot, aimed, opener, subjects);
        // Nothing has made the mover (an intro whose push found no opening): it starts on the goal, the opening's pose where there is one.
        if (_motion is null)
            Start(scene, goal);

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
        if (!Released)
            goal = goal with { Pitch = Math.Clamp(goal.Pitch, Rad(-60), Rad(89)), Distance = MathF.Max(goal.Distance, t.NearestDistance) };
        Planned = goal;

        var player = scene.Current is { } who && !scene.Controlled(who) ? who : null;
        Walking = !Released && _aiming is null && scene.State == CombatState.Turn && player is not null;
        Watching = false;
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
        Cap(motion, goal, t.Caps, watchCaps);
        // The opening's first ticks, before the pose stood in is held, ride with the point the character is followed by.
        var (carriedBy, turnedBy) = (Vector3.Zero, 0f);
        if (Walking && !_standHeld && _followOf is { } walker && walker == _scene.Current)
        {
            carriedBy = _follow.Moved;
            if (!_glided)
                (_turnRate, _turnRateSpeed) = (0, 0);
            Smooth(ref _turnRate, ref _turnRateSpeed, 0, 1 / MathF.Max(t.TurnSmoothing, 1e-3f));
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
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens, intent.Move) = (goal, placed, Kind, t.Lens, Kind);
        (intent.Turn, intent.Follow, intent.Field) = (_scene.Current, _followOf is null ? null : _follow.At, _finder.Field);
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

    /// <summary>Whether a turn at <paramref name="speed"/> must already brake to stop within <paramref name="left"/> under <paramref name="cap"/>.</summary>
    private static bool Braking(float speed, float left, float cap) =>
        speed * left < 0 || speed * speed / (2 * MathF.Max(cap, 1e-4f)) > MathF.Abs(left) * 0.9f && MathF.Abs(speed) > Rad(2);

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
                return _finder!.Aimed(reticle, 1, AimYaw(current, aimed), Rad(t.AimPitch));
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
    /// turns, the pose stood in from its second tick on moved onto under the caps rather than glided. Where the opening found no pose,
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
        Kind = OpeningReserve?.Invoke() is { } reserve ? $"the turn's opening, no enemy on the field, looking to {reserve}, where a reserve will stand" : "the turn's opening";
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

    /// <summary>The yaw the view had as the aim began, now the aim's.</summary>
    private float AimYaw(Combatant c, (CombatState State, Combatant Who, float Yaw)? aimed)
    {
        var yaw = aimed is { } a && a.State == _scene.State && a.Who == c ? a.Yaw : _from;
        _aiming = (_scene.State, c, yaw);
        return yaw;
    }

    /// <summary>How much wider than its radius the runtime draws an aim's marker (<c>CombatNumbersView</c>).</summary>
    private const float MarkerRim = 0.2f;

    /// <summary>
    /// An area placed (state 11): from above, its centre in the middle of the screen, as near as holds the ring drawn round it with its
    /// near side down to the conversation box's top (<see cref="ShotFinder.Placed"/>), so the ring is as big as the screen allows
    /// whatever its size.
    /// </summary>
    private Shot AreaShot(Combatant c, (CombatState State, Combatant Who, float Yaw)? aimed, AimMarker marker)
    {
        var t = Tuning;
        var centre = Ground(marker.Centre, c);
        var yaw = AimYaw(c, aimed);
        var pitch = Rad(t.TopDownPitch);
        _subjects.Clear();
        const int points = 16;
        for (var i = 0; i < points; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / points);
            _subjects.Add(new ShotSubject(Ground(marker.Centre + new Vector2(cos, sin) * (marker.Radius + MarkerRim), c)));
        }
        return _finder!.Placed(centre, _subjects, yaw, pitch);
    }

    /// <summary>A point of the grid on the ground, at the caster's height where none is found.</summary>
    private Vector3 Ground(Vector2 cell, Combatant c)
    {
        var at = _scene.Origin + new Vector3(cell.X, 0, cell.Y);
        return new Vector3(at.X, Height(at.X, at.Z, _scene.Centre(c).Y), at.Z);
    }

    private float Height(float x, float z, float fallback) => _finder?.Sight.GroundAt(x, z, fallback + 30) ?? fallback;

    /// <summary>
    /// Puts the camera shown on <paramref name="shot"/>, its eye kept above the ground. Where the ground isn't found under it (a gap in the
    /// arena's collision a few tenths across), the ground last found within a unit of it stands in, so the eye doesn't drop for a tick.
    /// </summary>
    private void Place(Shot shot)
    {
        var eye = shot.Eye;
        var found = _finder!.Sight.GroundAt(eye.X, eye.Z, MathF.Max(eye.Y, shot.Aim.Y) + 30);
        if (found is { } y)
            _ground = (new Vector2(eye.X, eye.Z), y);
        else if (_ground is { } last && Vector2.Distance(last.At, new Vector2(eye.X, eye.Z)) <= 1)
            found = last.Y;
        if (found is { } ground && eye.Y < ground + Tuning.FloorClearance)
            eye.Y = ground + Tuning.FloorClearance;
        Camera.PlaceAt(eye);
        Camera.AimAt(shot.Aim);
        // The look from the yaw, not the eye, so a shot from above still turns the stick by the screen's up.
        Camera.LookXZ = shot.LookXZ;
    }

    /// <summary>The shot a camera is headed for: where it comes to rest if it's still moving, else where it is.</summary>
    private static Shot Headed(CappedMotion m) => m.Moving ? m.Rest : m.Current;

    /// <summary>A tick of a critically damped spring drawing <paramref name="x"/> after <paramref name="goal"/>, <paramref name="w"/> a second.</summary>
    private static void Smooth(ref float x, ref float v, float goal, float w)
    {
        const float tick = 1f / 60;
        var e = x - goal;
        var decay = MathF.Exp(-w * tick);
        var temp = (v + w * e) * tick;
        (x, v) = (goal + (e + temp) * decay, (v - w * temp) * decay);
    }

    private static Shot Blend(Shot from, Shot to, float s) =>
        new(Vector3.Lerp(from.Aim, to.Aim, s), Shot.Wrap(from.Yaw + Shot.Wrap(to.Yaw - from.Yaw) * s), from.Pitch + (to.Pitch - from.Pitch) * s,
            MathF.Exp(MathF.Log(from.Distance) + (MathF.Log(to.Distance) - MathF.Log(from.Distance)) * s));

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    private static float Rad(float degrees) => degrees * MathF.PI / 180;

    private static float Deg(float radians) => radians * 180 / MathF.PI;
}

/// <summary>A turn of the player's opening (<see cref="BattleCamera.Opened"/>).</summary>
/// <param name="Fresh">The opening's pose.</param>
/// <param name="Shown">The shot shown, where it was headed.</param>
/// <param name="ShownKind">What the shot shown was (<see cref="BattleCamera.Kind"/> the tick before).</param>
/// <param name="First">The turn's first opening, rather than one come back to from a menu.</param>
/// <param name="Kept">Whether the shot shown was kept.</param>
public readonly record struct TurnOpening(Shot Fresh, Shot Shown, string ShownKind, bool First, bool Kept);
