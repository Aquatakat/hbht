using System.Globalization;
using System.Numerics;
using HBHT.Core.Cameras;

namespace HBHT.Core.Combat;

/// <summary>
/// The battle camera under Camera: Enhanced (docs/systems/battle-camera.md, section 4): the one mover (<see cref="CappedMotion"/>) and the
/// camera shown, which the driver, the follow camera and the aim each put on the pose they show, so the next owner goes on from there
/// with no jump; and the turn's hold (<see cref="Hold"/>, BattleCamera.Hold.cs), which has the picture the rest of the time the player has
/// the stick. The shot it shows is the battle's camera while the player plays a turn (<see cref="CombatCamera.Hand"/>), so the stick and
/// the aim are read against what the player sees. It only reads the drawing and draws no random numbers.
/// </summary>
public sealed partial class BattleCamera
{
    private CappedMotion? _motion;
    private ShotFinder? _finder;
    private Physics.CollisionWorld? _world;

    /// <summary>The ground last found under the eye shown, and where.</summary>
    private (Vector2 At, float Y)? _ground;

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

    /// <summary>Whether the driver has the picture.</summary>
    public bool Watching { get; private set; }

    /// <summary>What has the picture, in words.</summary>
    public string Kind { get; private set; } = "";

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
    /// The battle's first shot (docs/systems/battle-camera.md, sections 10 and 11): the mover is made on <paramref name="first"/> and cut
    /// to, with the arena's sight for placing the eye over the ground. Nothing where the mover is already made.
    /// </summary>
    internal void Start(CameraScene scene, Shot first)
    {
        if (_motion is not null)
            return;
        See(scene.World);
        _motion = new CappedMotion(first, Tuning.Caps);
        Camera.Cut();
    }

    /// <summary>The arena's sight for <paramref name="world"/>, made anew where the arena changed.</summary>
    private ShotFinder See(Physics.CollisionWorld? world)
    {
        if (!ReferenceEquals(_world, world) || _finder is null)
        {
            _world = world;
            _finder = new ShotFinder(new SightLines(_world), Tuning);
        }
        return _finder;
    }

    /// <summary>
    /// The driver (<see cref="CameraDriver"/>) has the picture this tick, having stepped <see cref="Motion"/> toward
    /// <paramref name="goal"/>: the shot is placed, a cut counted, and the intent filled from the driver's take. No turn of the player's is
    /// open while it does, so the next is a fresh one.
    /// </summary>
    internal void Driven(Shot goal, bool cut, CameraDriver driver)
    {
        if (_motion is null)
            return;
        if (cut)
        {
            Camera.Cut();
            Cuts++;
        }
        (Goal, Watching) = (goal, true);
        Shown(goal, driver.Line, driver.Subjects);
        Intent.Moved = (driver.Line, 0);
        _turnOf = null;
    }

    /// <summary>
    /// The aim's camera (<see cref="BattleAim"/>), or the intro's push, has the picture this tick, the mover on <paramref name="shown"/>:
    /// placed and the intent filled. None of the turn's own state is stepped, so the turn it opened goes on when the aim gives the picture
    /// back. Aiming takes the camera from the player's hand.
    /// </summary>
    internal void Aimed(Shot shown, string line, IEnumerable<ShotSubject> subjects)
    {
        if (_motion is null)
            return;
        Released = false;
        Goal = shown;
        Shown(shown, line, subjects);
        Intent.Moved = (line, 0);
    }

    /// <summary>The mover's pose placed as the camera shown, and the intent filled: <paramref name="line"/> has the picture, moving toward <paramref name="goal"/>.</summary>
    private void Shown(Shot goal, string line, IEnumerable<ShotSubject> subjects)
    {
        var shown = _motion!.Current;
        Kind = line;
        Place(shown);
        var intent = Intent;
        intent.Subjects.Clear();
        intent.Subjects.AddRange(subjects);
        (intent.Goal, intent.Shown, intent.Kind, intent.Lens, intent.Move) = (goal, shown, line, Tuning.Lens, line);
    }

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

    private static float Rad(float degrees) => degrees * MathF.PI / 180;

    private static float Deg(float radians) => radians * 180 / MathF.PI;
}
