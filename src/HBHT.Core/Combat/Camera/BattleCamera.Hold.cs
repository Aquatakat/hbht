using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

// The turn's hold (docs/systems/battle-camera.md, sections 4 and 13): the picture while the player has the stick and neither the aim nor
// the follow camera has it.
public sealed partial class BattleCamera
{
    /// <summary>How the mover gets onto the pose a situation holds.</summary>
    private enum Onto
    {
        /// <summary>Moved toward under the caps.</summary>
        Step,

        /// <summary>A hard cut, counted.</summary>
        Cut,

        /// <summary>A pan (<see cref="ShotPan"/>), then under the caps.</summary>
        Pan,

        /// <summary>Put on it as it is, the pose easing itself: the original's camera under the hand.</summary>
        AsIs,
    }

    /// <summary>What the hold shows.</summary>
    private enum Held
    {
        Still,
        Hand,
        Reticle,
        Opening,
    }

    /// <summary>
    /// A turn's opening (section 11): the pose it holds (the opener's, or the pose shown where it found none), and where the character
    /// stood and faced as it was taken. <see cref="Moved"/> once they first move or turn.
    /// </summary>
    private sealed class TurnOpened(Shot pose, bool found, Vector3 at, Vector2 heading)
    {
        public Shot Pose => pose;
        public bool Found => found;
        public Vector3 At => at;
        public Vector2 Heading => heading;
        public bool Moved { get; set; }
    }

    private Combatant? _turnOf;

    /// <summary>The turn's opening, from its first tick in <see cref="CombatState.Turn"/> till the turn ends.</summary>
    private TurnOpened? _opening;

    /// <summary>A reticle aim open: its state, its aimer and the yaw it took as it opened, fixed while it's open so the stick's way doesn't turn under the hand (rule 1).</summary>
    private (CombatState State, Combatant Who, float Yaw)? _reticle;

    /// <summary>A pan under way: the state it's for, the pan and its ticks done.</summary>
    private (CombatState For, ShotPan Pan, int Done)? _pan;

    /// <summary>What the hold showed last.</summary>
    private Held? _held;

    /// <summary>The pose shown, held while the hold shows nothing of its own.</summary>
    private Shot _still;

    /// <summary>Where the hold left the mover: moved since, another owner had the picture between.</summary>
    private Shot? _left;

    /// <summary>The scene this tick reads.</summary>
    private CameraScene _scene = null!;

    /// <summary>Whose turn the hold last saw: its own till the driver has the picture.</summary>
    public Combatant? TurnOf => _turnOf;

    /// <summary>Whether the turn's opening holds: from the tick it opens through the tick the character first moves or turns.</summary>
    public bool Opening => _opening is { Moved: false };

    /// <summary>The turn's opening shown this tick (the turn's first, or one shown again after an aim or a menu), for the plan report.</summary>
    public TurnOpening? Opened { get; private set; }

    /// <summary>Whether the player's hand is on the camera (R or its stick): the original's camera has it till they aim or the turn ends.</summary>
    public bool Released { get; private set; }

    /// <summary>The spawn the turn's opening looked to with no enemy on the field (<see cref="CameraDriver.OpeningReserve"/>), for <see cref="Kind"/>.</summary>
    internal Func<string?>? OpeningReserve { get; set; }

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

    /// <summary>
    /// A tick the player has the stick and neither the follow camera nor the aim has the picture (section 4). Each situation says what
    /// pose it holds and how the mover gets onto it: the player's hand on the camera, the original's shot as it is; a throw's free cursor
    /// or an area placed, the reticle's aim, panned into; a party member's turn opening, its one pose, cut to or kept as the opener says
    /// and held through the tick the character first moves or turns; a menu, nobody's turn or anything else, the pose shown.
    /// </summary>
    /// <param name="original">The original's camera, which the player's hand takes over.</param>
    /// <param name="opener">The turn's opening shot (<see cref="CameraDriver.Opening"/>), from the shot the view is headed for and the one shown.</param>
    internal void Hold(CameraScene scene, DrawnCamera original, Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?> opener)
    {
        _scene = scene;
        var finder = See(scene.World);
        Sight(finder);
        var originalShot = Shot.Of(original.Position, original.Aim, _motion?.Current.Yaw ?? Shot.YawOf(original.LookXZ));
        // Nothing has made the mover (an intro whose push found no opening): it starts on the original's shot.
        Start(scene, originalShot);
        if (scene.Current != _turnOf)
            TurnBegun(scene.Current);
        if (_motion!.Current != _left)
            (_held, _pan) = (null, null);
        // Aiming takes the camera back from the player's hand.
        if (scene.State is CombatState.TargetAttack or CombatState.TargetSpell or CombatState.TargetThrown or CombatState.PlaceArea)
            Released = false;

        var kindWas = Kind;
        Opened = null;
        var subjects = new List<ShotSubject>();
        var (pose, onto, held) = Released ? Hand(originalShot)
            : scene.Current is not { } who ? Still("held, nobody's turn")
            : scene.State switch
            {
                CombatState.TargetThrown => Reticle(who, subjects),
                CombatState.PlaceArea when scene.Facts.AreaMarker is not null => Reticle(who, subjects),
                CombatState.Turn => OpeningHeld(who, opener, kindWas, subjects),
                CombatState.MenuSpells or CombatState.MenuItems or CombatState.TroubadourPrompt or CombatState.Pause => Still("held while the player chooses"),
                _ => Still("held"),
            };
        if (held != Held.Reticle)
            _reticle = null;
        _held = held;
        Move(pose, onto, held == Held.Reticle);
        _left = _motion.Current;
        (Goal, Watching) = (pose, false);
        Shown(pose, Kind, subjects);
        (Intent.Turn, Intent.Field) = (scene.Current, finder.Field);
    }

    /// <summary>A new turn, or the hold back after the driver: the hand let go, and the opening, the aim and any pan forgotten.</summary>
    private void TurnBegun(Combatant? who)
    {
        _turnOf = who;
        Released = false;
        (_opening, _reticle, _pan, _held) = (null, null, null, null);
    }

    /// <summary>The finder's field and the bodies across its sight lines, as drawn this tick.</summary>
    private void Sight(ShotFinder finder)
    {
        var t = Tuning;
        finder.Tuning = t;
        finder.Field = _scene.Field;
        var sight = finder.Sight;
        sight.Radius = t.SightRadius;
        sight.BodyScale = t.BodyOcclusion;
        sight.Bodies.Clear();
        foreach (var b in _scene.Bodies)
        {
            if (!b.Freed)
                sight.Bodies.Add(b.Sphere);
        }
    }

    /// <summary>
    /// The pose shown held: where the mover comes to rest as the hold begins holding it, so a camera still moving brakes onto it rather
    /// than going past and coming back.
    /// </summary>
    private (Shot, Onto, Held) Still(string kind)
    {
        Kind = kind;
        if (_held != Held.Still)
            _still = Headed(_motion!);
        return (_still, Onto.Step, Held.Still);
    }

    /// <summary>The player's hand on the camera: the original's shot as it is, which eases itself (its leash and its orbit's turn).</summary>
    private (Shot, Onto, Held) Hand(Shot originalShot)
    {
        Kind = "the original's, the player's hand on it";
        return (originalShot, Onto.AsIs, Held.Hand);
    }

    /// <summary>
    /// The turn's opening (section 11, rule 17): on its first tick the opener's one pose, cut to unless the opener keeps the shot shown;
    /// then that pose, held as it is through the tick the character first moves or turns, the follow camera taking the next. Shown again
    /// after an aim or a menu moved the view, it's panned back to. Where the opener found no pose, the pose shown as the turn opened.
    /// </summary>
    private (Shot, Onto, Held) OpeningHeld(Combatant who, Func<Combatant, Shot, Shot, (Shot Pose, bool Keep)?> opener, string kindWas, List<ShotSubject> subjects)
    {
        var t = Tuning;
        var motion = _motion!;
        subjects.Add(_scene.Sphere(who));
        var at = _scene.Centre(who);
        var heading = _scene.Heading(who);
        var onto = Onto.Step;
        if (_opening is null)
        {
            // Where the view was headed is under its last owner's caps still, the watch's where the driver had it: the view last had.
            var headed = Headed(motion);
            var chosen = opener(who, headed, motion.Current);
            _opening = new TurnOpened(chosen?.Pose ?? headed, chosen is not null, at, heading);
            Opened = new TurnOpening(_opening.Pose, headed, kindWas, true, chosen is { Keep: true });
            if (chosen is { Keep: false })
                onto = Onto.Cut;
        }
        else if (_opening.Moved)
        {
            return Still("held, the turn's opening over");
        }
        else
        {
            if (_held != Held.Opening)
            {
                Opened = new TurnOpening(_opening.Pose, Headed(motion), kindWas, false, false);
                onto = Onto.Pan;
            }
            // The tick the character first moves or turns is still the opening's; the follow camera takes the next.
            _opening.Moved = Flat(at - _opening.At) > t.OpeningStirDistance || Vector2.Dot(heading, _opening.Heading) < MathF.Cos(Rad(t.OpeningStirTurn));
        }
        Kind = !_opening.Found ? "held, the turn's opening found no pose"
            : _opening.Moved ? "the turn's opening, held as the character moves"
            : OpeningReserve?.Invoke() is { } reserve ? $"the turn's opening, no enemy on the field, looking to {reserve}, where a reserve will stand"
            : "the turn's opening";
        return (_opening.Pose, onto, Held.Opening);
    }

    /// <summary>
    /// A reticle aim: a throw's free cursor (state 18, <see cref="ShotFinder.Aimed"/>) or an area placed (state 11, <see cref="AreaShot"/>),
    /// the reticle in the middle of the screen at the yaw the view had as the aim opened, panned into.
    /// </summary>
    private (Shot, Onto, Held) Reticle(Combatant who, List<ShotSubject> subjects)
    {
        var t = Tuning;
        var state = _scene.State;
        var opens = _reticle is not { } r || r.State != state || r.Who != who;
        if (opens)
            _reticle = (state, who, _motion!.Current.Yaw);
        var yaw = _reticle!.Value.Yaw;
        Shot pose;
        if (state == CombatState.TargetThrown)
        {
            Kind = "aiming a throw";
            var reticle = Ground(_scene.Facts.ThrownAim, who);
            subjects.Add(new ShotSubject(reticle, 1));
            pose = _finder!.Aimed(reticle, 1, yaw, Rad(t.AimPitch));
        }
        else
        {
            Kind = "placing an area, from above";
            pose = AreaShot(who, yaw, _scene.Facts.AreaMarker!.Value, subjects);
        }
        return (pose, opens ? Onto.Pan : Onto.Step, Held.Reticle);
    }

    /// <summary>
    /// Moves the mover onto <paramref name="pose"/> as the situation says. A pan goes on, toward the pose as it moves, while the state it's
    /// for holds; otherwise the mover is stepped under the caps (<see cref="Cap"/>).
    /// </summary>
    private void Move(Shot pose, Onto onto, bool reticle)
    {
        var motion = _motion!;
        if (onto is Onto.Cut or Onto.AsIs || _pan is { } p && p.For != _scene.State)
            _pan = null;
        switch (onto)
        {
            case Onto.Cut:
                motion.Cut(pose);
                Camera.Cut();
                Cuts++;
                return;
            case Onto.AsIs:
                motion.Cut(pose);
                return;
            case Onto.Pan:
                _pan = (_scene.State, ShotPan.Of(motion, pose, Tuning), 0);
                break;
        }
        if (_pan is { } pan)
        {
            var done = pan.Done + 1;
            _pan = pan.Pan.Show(motion, done, pose) ? null : pan with { Done = done };
            return;
        }
        Cap(motion, reticle);
        motion.NearestDistance = MathF.Min(Tuning.NearestDistance, pose.Distance);
        motion.Step(pose);
    }

    /// <summary>
    /// The mover's caps: following a reticle, the aim's cap <see cref="CameraTuning.AimingAcceleration"/> times as high, so it stays near
    /// the middle of the screen; else the plain caps with the turn's speed at <see cref="CameraTuning.WalkTurnMost"/> and the pitch's at
    /// <see cref="CameraTuning.ControlPitchRate"/>.
    /// </summary>
    private void Cap(CappedMotion motion, bool reticle)
    {
        var t = Tuning;
        var caps = t.Caps;
        motion.Caps = reticle ? caps with { Aim = caps.Aim * t.AimingAcceleration, Settle = caps.Settle * MathF.Sqrt(t.AimingAcceleration) } : caps;
        motion.TurnSpeedMost = reticle ? float.PositiveInfinity : Rad(t.WalkTurnMost);
        motion.PitchSpeedMost = reticle ? float.PositiveInfinity : Rad(t.ControlPitchRate);
    }

    /// <summary>How much wider than its radius the runtime draws an aim's marker (<c>CombatNumbersView</c>).</summary>
    private const float MarkerRim = 0.2f;

    /// <summary>
    /// An area placed (state 11): from above, its centre in the middle of the screen, as near as holds the ring drawn round it with its
    /// near side down to the conversation box's top (<see cref="ShotFinder.Placed"/>), so the ring is as big as the screen allows
    /// whatever its size.
    /// </summary>
    private Shot AreaShot(Combatant c, float yaw, AimMarker marker, List<ShotSubject> ring)
    {
        var centre = Ground(marker.Centre, c);
        const int points = 16;
        for (var i = 0; i < points; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / points);
            ring.Add(new ShotSubject(Ground(marker.Centre + new Vector2(cos, sin) * (marker.Radius + MarkerRim), c)));
        }
        return _finder!.Placed(centre, ring, yaw, Rad(Tuning.TopDownPitch));
    }

    /// <summary>A point of the grid on the ground, at the caster's height where none is found.</summary>
    private Vector3 Ground(Vector2 cell, Combatant c)
    {
        var at = _scene.Origin + new Vector3(cell.X, 0, cell.Y);
        return new Vector3(at.X, _finder!.Sight.GroundAt(at.X, at.Z, _scene.Centre(c).Y + 30) ?? _scene.Centre(c).Y, at.Z);
    }

    /// <summary>The shot a camera is headed for: where it comes to rest if it's still moving, else where it is.</summary>
    private static Shot Headed(CappedMotion m) => m.Moving ? m.Rest : m.Current;

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}

/// <summary>A turn of the player's opening (<see cref="BattleCamera.Opened"/>).</summary>
/// <param name="Fresh">The opening's pose.</param>
/// <param name="Shown">The shot shown, where it was headed.</param>
/// <param name="ShownKind">What the shot shown was (<see cref="BattleCamera.Kind"/> the tick before).</param>
/// <param name="First">The turn's first opening, rather than one shown again after an aim or a menu.</param>
/// <param name="Kept">Whether the shot shown was kept.</param>
public readonly record struct TurnOpening(Shot Fresh, Shot Shown, string ShownKind, bool First, bool Kept);
